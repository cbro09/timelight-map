// Copyright (C) 2026 TimeLight Map contributors
// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;

namespace TimeLightMap;

/// <summary>Separate markers in map pixels only. World positions, camera targets, FOV and movement
/// samples stay unchanged. A unit keeps its offset until a closer ring has space.</summary>
internal sealed class DotLayout
{
    // Two selected, injured leaders need up to 31 pixels between their centers.
    const int Cell = 32;
    public static float SquadRadius(float dot, bool hurt, bool selected) =>
        dot + (selected ? (hurt ? 8f : 5.5f) : hurt ? 4.1f : 0f);
    readonly record struct Dot(float X, float Y, float R, int Next);
    readonly record struct Box(float Left, float Top, float Right, float Bottom);
    readonly List<Dot> _dots = new(512);
    readonly List<Box> _boxes = new(112);
    int[] _head = Array.Empty<int>();
    int _cols;
    float _w, _h, _radius;
    Dictionary<long, int> _previous = new(512), _current = new(512);
    const int Rings = 10;
    static readonly (float X, float Y)[] Offsets = MakeOffsets();
    public int Shifted { get; private set; }

    static (float, float)[] MakeOffsets()
    {
        var values = new (float, float)[1 + 3 * Rings * (Rings + 1)];
        int k = 1;
        for (int r = 1; r <= Rings; r++)
            for (int i = 0; i < 6 * r; i++)
            {
                float a = MathF.Tau * i / (6 * r);
                values[k++] = (r * MathF.Cos(a), r * MathF.Sin(a));
            }
        return values;
    }

    public void Begin(float width, float height, float radius)
    {
        if (_w != width || _h != height || _radius != radius) Forget();
        (_w, _h, _radius) = (width, height, radius);
        _cols = 3 + (int)(width / Cell);
        int n = _cols * (3 + (int)(height / Cell));
        if (_head.Length < n) _head = new int[n];
        Array.Fill(_head, -1, 0, n);
        _dots.Clear();
        _boxes.Clear();
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        Shifted = 0;
    }

    public void Forget() { _previous.Clear(); _current.Clear(); }

    public void Block(float x0, float y0, float x1, float y1) => _boxes.Add(new(x0, y0, x1, y1));

    int Bin(float x, float y) => (1 + (int)(y / Cell)) * _cols + 1 + (int)(x / Cell);

    public void Occupy(float x, float y, float r)
    {
        int b = Bin(x, y);
        _dots.Add(new(x, y, r, _head[b]));
        _head[b] = _dots.Count - 1;
    }

    public bool Clear(float x, float y, float r, bool avoidText = true)
    {
        float edge = r + 3f;
        if (!(x >= edge && y >= edge && x <= _w - edge && y <= _h - edge)) return false;
        if (_radius > 0)
        {
            float dx = x - _w * .5f, dy = y - _h * .5f, limit = _radius - edge;
            if (limit < 0 || dx * dx + dy * dy > limit * limit) return false;
        }
        int b = Bin(x, y);
        for (int row = b - _cols; row <= b + _cols; row += _cols)
            for (int cell = row - 1; cell <= row + 1; cell++)
                for (int i = _head[cell]; i >= 0; i = _dots[i].Next)
                {
                    var d = _dots[i];
                    float dx = x - d.X, dy = y - d.Y, gap = r + d.R + 3f;
                    if (dx * dx + dy * dy < gap * gap) return false;
                }
        if (avoidText)
            foreach (var box in _boxes)
                if (x + edge > box.Left && y + edge > box.Top && x - edge < box.Right && y - edge < box.Bottom)
                    return false;
        return true;
    }

    public bool Place(long key, ref float x, ref float y, float r, int rings, bool avoidText = true)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y)) return false;
        float step = 2f * r + 4f;
        int seed = (int)((ulong)(key ^ (key >> 32)) % 6);
        _previous.TryGetValue(key, out int last);
        for (int ring = 0; ring <= Math.Min(rings, Rings); ring++)
        {
            int first = ring == 0 ? 0 : 1 + 3 * ring * (ring - 1);
            int count = Math.Max(1, 6 * ring);
            int start = last >= first && last < first + count ? last - first : seed * ring;
            for (int j = 0; j < count; j++)
            {
                int slot = first + (start + j) % count;
                var off = Offsets[slot];
                float px = x + off.X * step, py = y + off.Y * step;
                if (!Clear(px, py, r, avoidText)) continue;
                (x, y) = (px, py);
                Occupy(x, y, r);
                _current[key] = slot;
                if (slot != 0) Shifted++;
                return true;
            }
        }
        return false;
    }
}

/// <summary>Three independent dots per existing shape slot. Sort by tile before packing so
/// the shader need not inspect distant markers. Each nibble encodes one style, zero is unused.</summary>
internal sealed class CrowdDots
{
    public const int Kind = 10, PerShape = 3, MaxShapes = 128, Capacity = PerShape * MaxShapes;
    public static int Slots(int count) => (count + PerShape - 1) / PerShape;
    public const int Hostile = 1, Fighter = 2, Neutral = 3, Ally = 4, Group = 8;
    public struct Dot
    {
        public float X, Y;
        public int Style, Members;
        public double Dx, Dz;
    }

    public readonly Dot[] Items = new Dot[Capacity];
    public int Count { get; private set; }
    public int Grouped { get; private set; }
    readonly int[] _heads = new int[64], _next = new int[Capacity];
    readonly int[] _batch = new int[PerShape];
    public void Begin()
    {
        Count = Grouped = 0;
        Array.Fill(_heads, -1);
    }

    public void Add(float x, float y, int style, double dx, double dz, float w, float h)
    {
        int cell = Math.Clamp((int)(x * 8 / w), 0, 7) + 8 * Math.Clamp((int)(y * 8 / h), 0, 7);
        Items[Count] = new Dot { X = x, Y = y, Style = style, Members = 1, Dx = dx, Dz = dz };
        _next[Count] = _heads[cell];
        _heads[cell] = Count++;
    }

    public bool Merge(float x, float y, int style, float reach)
    {
        int best = -1;
        float nearest = reach * reach;
        for (int i = 0; i < Count; i++)
        {
            ref var d = ref Items[i];
            if (d.Style != style && !(style <= Fighter && d.Style <= Fighter)) continue;
            float dx = d.X - x, dy = d.Y - y, dist = dx * dx + dy * dy;
            if (dist < nearest) { best = i; nearest = dist; }
        }
        if (best < 0) return false;
        Items[best].Members++;
        Grouped++;
        return true;
    }

    public int Write(float[] shapes, int start)
    {
        int n = 0;
        for (int cell = 0; cell < _heads.Length; cell++)
            for (int i = _heads[cell]; i >= 0; i = _next[i])
            {
                _batch[n++] = i;
                if (n < PerShape) continue;
                Emit(shapes, start++, n);
                n = 0;
            }
        if (n > 0) Emit(shapes, start++, n);
        return start;
    }

    void Emit(float[] s, int index, int n)
    {
        int o = 8 * index, codes = 0;
        for (int k = 0; k < PerShape; k++)
        {
            // Pad the final batch with its first coordinate to keep its tile bounds tight.
            ref var d = ref Items[_batch[k < n ? k : 0]];
            s[o + (k == 2 ? 5 : 2 * k)] = d.X;
            s[o + (k == 2 ? 7 : 2 * k + 1)] = d.Y;
            if (k < n) codes |= (d.Style | (d.Members > 1 ? Group : 0)) << (4 * k);
        }
        s[o + 4] = Kind;
        s[o + 6] = codes;
    }
}
