// TimeLight Map: an in-game 3D picture-in-picture map for MeitouClient.
// Copyright (C) 2026 TimeLight Map contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Numerics;
using HarmonyLib;
using Meitou.Game;
using Meitou.Game.Host.Input;

namespace TimeLightMap
{
    /// <summary>
    /// Mouse interaction on the minimap:
    /// - Hover + mouse wheel zooms the minimap in/out without zooming the main 3D camera.
    /// - Left-click and drag repositions the minimap when Corner is set to 'free' and not locked.
    /// </summary>
    internal static class MapInput
    {
        public static bool Dragging => _dragging;
        public static string Error;

        static bool _dragging, _dragMoved;
        static float _dragOffX, _dragOffY;
        static int _dragW, _dragH;

        public static void CancelDrag() => (_dragging, _dragMoved) = (false, false);

        public static void Tick(GameHost host)
        {
            if (_dragging && !CanKeepDragging(host?.Player)) CancelDrag();
        }

        static bool CanKeepDragging(PlayerInterface player) =>
            player != null && TopCam.On && TopCam.Corner == 0 && !TopCam.Locked && !TopCam.BigOn
            && !Embedding.EmbeddedMode && !player.TitleOpen && !player.ModalOpen && !player.UiEditing;

        public static void UiScrollPostfix(PlayerInterface __instance, Vector2 p, float steps, ref bool __result)
        {
            if (__result || !TopCam.WheelZoomOn || __instance == null) return;
            try
            {
                if (!float.IsFinite(steps) || MathF.Abs(steps) < 1e-4f) return;
                if (__instance.TitleOpen || __instance.ModalOpen || __instance.UiEditing) return;
                if (!TopCam.MapShown(out float mx, out float my, out float mw, out float mh)) return;
                if (!MapPrefs.HitTest(p.X, p.Y, mx, my, mw, mh, TopCam.Round)) return;
                if (__instance.UiVisible && __instance.ContainsUi(p)) return;
                TopCam.WheelZoom(steps);
                __result = true;
            }
            catch (Exception e)
            {
                Error = e.GetType().Name + ": " + e.Message;
                TopCam.WheelZoomOn = false;
                Log.Error("topcam: hover mouse wheel zoom switched off after an error: " + e);
            }
        }

        public static bool MouseDownPrefix(PlayerInterface __instance, MouseButton button, Vector2 p, ref bool __result)
        {
            if (button != MouseButton.Left) return true;
            try
            {
                if (_dragging) CancelDrag();
                if (!CanKeepDragging(__instance)) return true;
                if (!TopCam.MapShown(out float mx, out float my, out float mw, out float mh)) return true;
                if (!MapPrefs.HitTest(p.X, p.Y, mx, my, mw, mh, TopCam.Round)) return true;
                if (__instance.UiVisible && __instance.ContainsUi(p)) return true;
                _dragging = true;
                _dragMoved = false;
                _dragOffX = p.X - mx;
                _dragOffY = p.Y - my;
                _dragW = Math.Max(16, (int)MathF.Round(mw));
                _dragH = Math.Max(16, (int)MathF.Round(mh));
                TopCam.SetFreePos((int)MathF.Round(mx), (int)MathF.Round(my), _dragW, _dragH);
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                CancelDrag();
                Error = e.GetType().Name + ": " + e.Message;
                Log.Error("topcam: map drag MouseDown error: " + e);
                return true;
            }
        }

        public static bool MouseMovePrefix(PlayerInterface __instance, Vector2 p)
        {
            if (!_dragging) return true;
            try
            {
                if (!CanKeepDragging(__instance))
                {
                    CancelDrag();
                    return true;
                }
                int nx = (int)MathF.Round(p.X - _dragOffX);
                int ny = (int)MathF.Round(p.Y - _dragOffY);
                if (nx != TopCam.RectX || ny != TopCam.RectY) _dragMoved = true;
                TopCam.SetFreePos(nx, ny, _dragW, _dragH);
                return false;
            }
            catch (Exception e)
            {
                CancelDrag();
                Error = e.GetType().Name + ": " + e.Message;
                Log.Error("topcam: map drag MouseMove error: " + e);
                return true;
            }
        }

        public static bool MouseUpPrefix(PlayerInterface __instance, MouseButton button, Vector2 p)
        {
            if (!_dragging || button != MouseButton.Left) return true;
            try
            {
                int nx = (int)MathF.Round(p.X - _dragOffX);
                int ny = (int)MathF.Round(p.Y - _dragOffY);
                if (nx != TopCam.RectX || ny != TopCam.RectY) _dragMoved = true;
                TopCam.SetFreePos(nx, ny, _dragW, _dragH);
                bool moved = _dragMoved;
                CancelDrag();
                if (moved) MapOptions.SaveFreeRect(TopCam.Host, TopCam.RectX, TopCam.RectY, TopCam.RectW, TopCam.RectH);
                return false;
            }
            catch (Exception e)
            {
                CancelDrag();
                Error = e.GetType().Name + ": " + e.Message;
                Log.Error("topcam: map drag MouseUp error: " + e);
                return true;
            }
        }
    }

    /// <summary>Harmony patches for minimap drag and hover mouse wheel zoom on PlayerInterface.</summary>
    internal static class MapInputPatch
    {
        public static Action ApplyScroll(Harmony harmony) => () =>
        {
            var playerType = AccessTools.TypeByName("Meitou.Game.PlayerInterface")
                             ?? throw new MissingMemberException("Meitou.Game.PlayerInterface");
            var uiScroll = AccessTools.Method(playerType, "UiScroll", new[] { typeof(Vector2), typeof(float) })
                           ?? throw new MissingMethodException(playerType.FullName, "UiScroll");
            harmony.Patch(uiScroll, null, new HarmonyMethod(typeof(MapInput), nameof(MapInput.UiScrollPostfix)), null, null);
        };

        public static Action ApplyDrag(Harmony harmony) => () =>
        {
            var playerType = AccessTools.TypeByName("Meitou.Game.PlayerInterface")
                             ?? throw new MissingMemberException("Meitou.Game.PlayerInterface");
            var mouseDown = AccessTools.Method(playerType, "MouseDown", new[] { typeof(MouseButton), typeof(Vector2), typeof(bool), typeof(bool), typeof(bool) })
                            ?? throw new MissingMethodException(playerType.FullName, "MouseDown");
            var mouseMove = AccessTools.Method(playerType, "MouseMove", new[] { typeof(Vector2) })
                            ?? throw new MissingMethodException(playerType.FullName, "MouseMove");
            var mouseUp = AccessTools.Method(playerType, "MouseUp", new[] { typeof(MouseButton), typeof(Vector2), typeof(bool) })
                          ?? throw new MissingMethodException(playerType.FullName, "MouseUp");

            harmony.Patch(mouseDown, new HarmonyMethod(typeof(MapInput), nameof(MapInput.MouseDownPrefix)), null, null, null);
            harmony.Patch(mouseMove, new HarmonyMethod(typeof(MapInput), nameof(MapInput.MouseMovePrefix)), null, null, null);
            harmony.Patch(mouseUp, new HarmonyMethod(typeof(MapInput), nameof(MapInput.MouseUpPrefix)), null, null, null);
        };

        public static Action Apply(Harmony harmony) => () =>
        {
            ApplyScroll(harmony)();
            ApplyDrag(harmony)();
        };
    }
}
