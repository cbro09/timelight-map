// Console checks for dedicated-server Clans-mode viewer resolution (Cats, faction index, and standings).
using System;
using TimeLightMap;

static class ClansChecks
{
    public static void Run(Action<bool, string> Check)
    {
        // ---- Dedicated-server Clans: empty Seat 0 + Clan 1 + Clan 2 ----
        const long ghostSeat0Cats = 999_999;

        // Empty ghost Seat 0 (no local player / remote replica)
        Check(!ViewerState.ResolveCats(hasViewer: true, viewerFaction: 0, viewerExists: false, viewerMoney: 0,
            hasLocalPlayer: false, localPlayerMoney: 0, out long cats) && cats == 0,
            "clans: empty Seat 0 on replica hides Cats");

        // Empty ghost Seat 0 on listen host must NOT leak local world.Player.Money
        Check(!ViewerState.ResolveCats(hasViewer: true, viewerFaction: 0, viewerExists: false, viewerMoney: 0,
            hasLocalPlayer: true, localPlayerMoney: ghostSeat0Cats, out cats) && cats == 0,
            "clans: empty Seat 0 never leaks Seat 0 localPlayerMoney");

        // Ghost Seat 0 with non-zero reserved purse still hidden when Exists is false
        Check(!ViewerState.ResolveCats(hasViewer: true, viewerFaction: 0, viewerExists: false, viewerMoney: ghostSeat0Cats,
            hasLocalPlayer: true, localPlayerMoney: ghostSeat0Cats, out cats) && cats == 0,
            "clans: non-existent Seat 0 does not display reserved purse");

        // Clan 1 on remote replica (LocalWorld is null)
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 1, viewerExists: true, viewerMoney: 1250,
            hasLocalPlayer: false, localPlayerMoney: 0, out cats) && cats == 1250,
            "clans: Clan 1 replica reads its own SeatView.Money (1250)");
        Check(MapMath.FormatCats(cats) == "#E8B84BCATS #FFFFFF1,250",
            "clans: Clan 1 Cats text formats correctly");

        // Clan 1 on listen host (must ignore Seat 0 world.Player.Money)
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 1, viewerExists: true, viewerMoney: 1250,
            hasLocalPlayer: true, localPlayerMoney: ghostSeat0Cats, out cats) && cats == 1250,
            "clans: Clan 1 ignores Seat 0 world.Player.Money");

        // Clan 2 on remote replica and listen host
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 2, viewerExists: true, viewerMoney: 4800,
            hasLocalPlayer: false, localPlayerMoney: 0, out cats) && cats == 4800,
            "clans: Clan 2 replica reads its own SeatView.Money (4800)");
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 2, viewerExists: true, viewerMoney: 4800,
            hasLocalPlayer: true, localPlayerMoney: ghostSeat0Cats, out cats) && cats == 4800,
            "clans: Clan 2 ignores Seat 0 world.Player.Money");
        Check(MapMath.FormatCats(cats) == "#E8B84BCATS #FFFFFF4,800",
            "clans: Clan 2 Cats text formats correctly");

        // Broke Clan 1 (0 cats, clan exists) must still show CATS 0 rather than falling back
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 1, viewerExists: true, viewerMoney: 0,
            hasLocalPlayer: true, localPlayerMoney: ghostSeat0Cats, out cats) && cats == 0,
            "clans: broke Clan 1 shows 0 instead of falling back to Seat 0");
        Check(MapMath.FormatCats(cats) == "#E8B84BCATS #FFFFFF0",
            "clans: zero Cats text formats correctly");

        // Shared co-op (single shared faction 0, exists)
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 0, viewerExists: true, viewerMoney: 3300,
            hasLocalPlayer: false, localPlayerMoney: 0, out cats) && cats == 3300,
            "shared co-op: replica reads shared SeatView.Money");

        // ---- Single-player & legacy snapshot fallbacks ----
        // Single-player with active SeatView
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: 0, viewerExists: true, viewerMoney: 2642,
            hasLocalPlayer: true, localPlayerMoney: 2642, out cats) && cats == 2642,
            "single-player: reads SeatView.Money when present");

        // Single-player with SeatView.None (Faction == -1, Exists == false)
        Check(ViewerState.ResolveCats(hasViewer: true, viewerFaction: -1, viewerExists: false, viewerMoney: 0,
            hasLocalPlayer: true, localPlayerMoney: 2642, out cats) && cats == 2642,
            "single-player fallback: SeatView.None falls back to world.Player.Money");

        // Legacy snapshot without Viewer (hasViewer == false)
        Check(ViewerState.ResolveCats(hasViewer: false, viewerFaction: -1, viewerExists: false, viewerMoney: 0,
            hasLocalPlayer: true, localPlayerMoney: 750, out cats) && cats == 750,
            "legacy fallback: missing Viewer falls back to world.Player.Money");

        // Replica with SeatView.None and no local world
        Check(!ViewerState.ResolveCats(hasViewer: true, viewerFaction: -1, viewerExists: false, viewerMoney: 0,
            hasLocalPlayer: false, localPlayerMoney: 0, out cats) && cats == 0,
            "replica: SeatView.None with no LocalWorld hides Cats");

        // ---- Viewer faction index resolution ----
        Check(ViewerState.ResolveFaction(true, 1, fallbackPlayerFaction: 0) == 1,
            "clans: Clan 1 faction overrides Seat 0 PopData.PlayerFaction");
        Check(ViewerState.ResolveFaction(true, 2, fallbackPlayerFaction: 0) == 2,
            "clans: Clan 2 faction overrides Seat 0 PopData.PlayerFaction");
        Check(ViewerState.ResolveFaction(true, 0, fallbackPlayerFaction: 5) == 0,
            "clans: explicit Seat 0 viewer faction overrides fallback");
        Check(ViewerState.ResolveFaction(true, -1, fallbackPlayerFaction: 0) == 0,
            "single-player fallback: SeatView.None uses PopData.PlayerFaction");
        Check(ViewerState.ResolveFaction(false, -1, fallbackPlayerFaction: 3) == 3,
            "legacy fallback: missing Viewer uses PopData.PlayerFaction");

        // ---- Viewer standing resolution (snapshot.Standings wins over PopData.Relations) ----
        ViewerState.ResolveStanding(hasStanding: true, standingHostile: true, standingAlly: false,
            hasRelations: true, relHostile: false, relAlly: true, out bool hostile, out bool ally);
        Check(hostile && !ally, "clans: Clan 1 hostile standing overrides Seat 0 ally relation");

        ViewerState.ResolveStanding(hasStanding: true, standingHostile: false, standingAlly: true,
            hasRelations: true, relHostile: true, relAlly: false, out hostile, out ally);
        Check(!hostile && ally, "clans: Clan 2 ally standing overrides Seat 0 hostile relation");

        ViewerState.ResolveStanding(hasStanding: true, standingHostile: true, standingAlly: true,
            hasRelations: false, relHostile: false, relAlly: false, out hostile, out ally);
        Check(hostile && !ally, "standings: hostile takes precedence over ally");

        ViewerState.ResolveStanding(hasStanding: false, standingHostile: false, standingAlly: false,
            hasRelations: true, relHostile: true, relAlly: false, out hostile, out ally);
        Check(hostile && !ally, "fallback: relations hostile used when standing absent");

        ViewerState.ResolveStanding(hasStanding: false, standingHostile: false, standingAlly: false,
            hasRelations: true, relHostile: false, relAlly: true, out hostile, out ally);
        Check(!hostile && ally, "fallback: relations ally used when standing absent");

        ViewerState.ResolveStanding(hasStanding: false, standingHostile: false, standingAlly: false,
            hasRelations: false, relHostile: true, relAlly: true, out hostile, out ally);
        Check(!hostile && !ally, "neutral when neither standing nor relations available");
    }
}
