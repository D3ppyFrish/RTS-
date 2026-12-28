using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// A wall that keeps enemies out (issue #651). A ring of barriers laid whole could still be walked into: where the
// ground outside a column is as high as the column's top but one (on a slope, or by a bank), a soldier steps up onto
// the stakes, walks along their tops and drops down inside. Rivals' armies then never found the town walled, and no
// siege was called for. Once its wall is laid all round, the computer player looks every so often whether a soldier
// outside could walk in without a gate of its own, and if so raises the columns of the wall a soldier can get onto a
// tier (barriers to wooden walls, those to stone), ahead of anything else it would spend on the wall, and saves for
// them. Its own units still come and go through its gates, which are never counted as a way in.
public sealed partial class AiPlayer
{
    /// <summary>How far (columns) outside the line of its wall it looks for ground an enemy could walk in from.</summary>
    public const int SealMargin = 8;

    /// <summary>
    /// The columns of its wall a soldier coming from outside could get onto and walk into the town from, the last time
    /// it looked (0 when it is shut, or before it has looked).
    /// </summary>
    public int WallLeaks { get; private set; }

    /// <summary>
    /// The walls and gates of its own on the line of the rectangle (x0, z0)-(x1, z1) that let a soldier from outside
    /// into the rectangle: ones a soldier coming from up to <see cref="SealMargin"/> columns outside can step up onto
    /// from off the line, when one coming that way can reach the ground inside, its own gates kept shut (not the rest
    /// of the stretch it could walk along from there: raised where they get on, the stretch is out of reach). Empty if nobody can walk in, or if
    /// the way in is a hole in the line or a building of someone else's on it (a wall is laid there in time, or it is
    /// not its to raise). In order along the line (by column), each once.
    /// </summary>
    public List<Building> RingLeaks(Simulation sim, int x0, int z0, int x1, int z1)
    {
        var leaks = new List<Building>();
        var g = sim.Walkable;
        int bx0 = Math.Max(0, x0 - SealMargin), bz0 = Math.Max(0, z0 - SealMargin);
        int bx1 = Math.Min(g.SizeX - 1, x1 + SealMargin), bz1 = Math.Min(g.SizeZ - 1, z1 + SealMargin);
        var seen = new HashSet<int>();
        var open = new Queue<int>();
        // Every standing place on the edge of the ground it looks at is where an enemy could come from.
        void Seed(int x, int z)
        {
            int first = g.NearestNode(x, z, -1);
            if (first < 0) return;
            for (int s = 0; s < WalkGraph.MaxLevels && g.Level(first + s) >= 0; s++)
                if (seen.Add(first + s)) open.Enqueue(first + s);
        }
        for (int x = bx0; x <= bx1; x++) { Seed(x, bz0); Seed(x, bz1); }
        for (int z = bz0 + 1; z < bz1; z++) { Seed(bx0, z); Seed(bx1, z); }
        bool inside = false;
        var outside = new List<int>();
        var line = new HashSet<int>();
        while (open.Count > 0)
        {
            int n = open.Dequeue();
            int cx = g.ColumnX(n), cz = g.ColumnZ(n);
            if (cx > x0 && cx < x1 && cz > z0 && cz < z1)
            {
                inside = true;
                continue; // in: how far it gets from there does not matter
            }
            if (cx >= x0 && cx <= x1 && cz >= z0 && cz <= z1) line.Add(n);
            else outside.Add(n);
            for (int d = 0; d < 8; d++)
            {
                int s = g.Step(n, d);
                if (s < 0 || seen.Contains(s)) continue;
                int sx = g.ColumnX(s), sz = g.ColumnZ(s);
                if (sx < bx0 || sx > bx1 || sz < bz0 || sz > bz1) continue;
                if (g.Gated(sx, sz) && sim.Buildings.GateOwner(sx, sz) == Player) continue; // its gates are shut to them
                seen.Add(s);
                open.Enqueue(s);
            }
        }
        if (!inside) return leaks;
        // Where they get up onto the line from outside: raised there, the stretch of wall they walked along is out of reach.
        var ids = new SortedSet<int>();
        foreach (int n in outside)
            for (int d = 0; d < 8; d++)
            {
                int s = g.Step(n, d);
                if (s < 0 || !line.Contains(s)) continue;
                var b = sim.Buildings.AtColumn(g.ColumnX(s), g.ColumnZ(s));
                if (b == null || b.Owner != Player || !b.Def.IsWall || b.Planned || g.Level(s) <= b.Y) continue; // a hole (or one the ground has not caught up with yet)
                if (ids.Add(b.Id)) leaks.Add(b);
            }
        leaks.Sort((a, b) => a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
        return leaks;
    }

    /// <summary>
    /// Hard: raises the columns of its wall that let enemies in (see <see cref="RingLeaks"/>) a tier, as many at a time as
    /// leave no more than <see cref="KeepOpenSites"/> of its wall being built, and keeps the price of the next in hand
    /// until it can pay. True while it has such a column to raise (or being raised), so the rest of the wall waits; false
    /// if its wall is shut, or what lets them in cannot be raised (no upgrade, or not the tech for it yet).
    /// </summary>
    private bool SealWall(Simulation sim, int x0, int z0, int x1, int z1, Action<Command> issue)
    {
        var leaks = RingLeaks(sim, x0, z0, x1, z1);
        WallLeaks = leaks.Count;
        if (leaks.Count == 0) return false;
        int open = OpenWallSites(sim), started = 0;
        bool pending = false;
        BuildingDef? becomes = null;
        var none = Array.Empty<int>();
        foreach (var b in leaks)
        {
            if (b.State != BuildingState.Active || b.Upgrade != null)
            {
                pending = true; // going up now
                continue;
            }
            if (b.Def.Upgrade is not { } to) continue;
            var result = sim.Economy.CanUpgrade(b);
            if (result is not (PlaceResult.Ok or PlaceResult.CannotAfford)) continue;
            pending = true;
            int sites = to.Facing != null ? 3 : 1;
            if (open + sites > KeepOpenSites) break;
            if (result != PlaceResult.Ok || !Affordable(sim, to.Cost))
            {
                SaveForWall(to.Cost);
                break;
            }
            issue(new UpgradeCommand(Player, none, b.Id, false));
            SaveForWall(to.Cost);
            becomes ??= to;
            open += sites;
            started++;
        }
        if (started > 0) Note(sim, $"raises {started} columns of its wall enemies could climb onto to {becomes!.Name.ToLowerInvariant()}");
        return pending;
    }
}
