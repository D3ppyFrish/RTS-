using System;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Cut roads, Clan Kage's (see "Clan Kage" in docs/rules.md, the design doc's saboteurs who "cut supply roads"): a unit
/// whose player has the tech for it (<see cref="TechEffectType.CutRoads"/>, their kunoichi and shinobi) walks onto a road
/// (<see cref="CutRoadCommand"/>) and works <see cref="CutRoadRules.Ticks"/> there while no soldier hostile to it stands
/// within <see cref="CutRoadRules.Guard"/> columns. Then every road block within <see cref="CutRoadRules.Radius"/> columns
/// of it (a square, at about its level) is torn up into stone rubble: units walk over it at half pace instead of twice
/// it, and it has to be cleared (for its stone) before a road can be laid there again. The cutter then waits
/// <see cref="CutRoadRules.WaitTicks"/> before the next.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>Cuts made since the match began.</summary>
    public long RoadCuts { get; private set; }

    /// <summary>Road blocks torn up by cuts since the match began.</summary>
    public long RoadsCut { get; private set; }

    /// <summary>Levels above or below the cutter's road that a road block may lie at and still be torn up with it.</summary>
    public const int CutRoadLevels = 3;

    private CutRoadRules CutRoadRules => Content.Combat.CutRoads;

    /// <summary>True if unit i, of its type and its player's techs, can cut roads at all (ready or not).</summary>
    public bool CanCutRoads(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && CanCutRoads(U.Owner[i], Content.Units[U.Def[i]]);

    /// <summary>True if unit i can set out to cut a road now: it can at all, its last cut is long enough ago, and it is free to.</summary>
    public bool ReadyToCutRoads(int i) =>
        CanCutRoads(i) && U.CutWait[i] == 0 && U.Hp[i] > 0 && !U.Subdued[i] && U.Aboard[i] == 0 && U.Penned[i] == 0
        && U.Rout[i] == 0 && U.RunStage[i] == 0;

    /// <summary>
    /// The level a unit stands at on the road in column (x, z) nearest level <paramref name="nearY"/> (within
    /// <paramref name="range"/> levels): a road block with room to stand on it. -1 if there is none.
    /// </summary>
    public int RoadLevel(int x, int z, int nearY, int range)
    {
        var w = World;
        if (!w.InBounds(x, 0, z)) return -1;
        for (int d = 0; d <= range; d++)
        {
            int y = nearY + d;
            if (y >= 1 && y < w.SizeY && w.Get(x, y - 1, z) == BlockType.Road && Walk.CanStand(w, x, y, z)) return y;
            y = nearY - d;
            if (d > 0 && y >= 1 && y < w.SizeY && w.Get(x, y - 1, z) == BlockType.Road && Walk.CanStand(w, x, y, z)) return y;
        }
        return -1;
    }

    /// <summary>
    /// The road a cutter sent to column (x, z) cuts: that column's if it is road on top, else the nearest road column on
    /// top within a column of it (ties to the lowest z, then x). False if there is none.
    /// </summary>
    public bool FindRoad(int x, int z, out int rx, out int rz, out int ry)
    {
        var w = World;
        rx = rz = ry = -1;
        int best = int.MaxValue;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (!w.InBounds(cx, 0, cz)) continue;
            int d = dx * dx + dz * dz;
            if (d >= best) continue;
            int y = Walk.GroundLevel(w, cx, cz);
            if (y < 1 || w.Get(cx, y - 1, cz) != BlockType.Road) continue;
            (best, rx, rz, ry) = (d, cx, cz, y);
        }
        return best != int.MaxValue;
    }

    /// <summary>Road blocks a cut made standing at level y on column (x, z) would tear up.</summary>
    public int RoadsAround(int x, int z, int y)
    {
        int r = CutRoadRules.Radius, n = 0;
        for (int cz = z - r; cz <= z + r; cz++)
        for (int cx = x - r; cx <= x + r; cx++)
            if (RoadLevel(cx, cz, y, CutRoadLevels) >= 0) n++;
        return n;
    }

    internal void Apply(CutRoadCommand c)
    {
        if (!FindRoad(c.X, c.Z, out int rx, out int rz, out int ry)) return;
        foreach (int i in OwnedUnits(c))
        {
            if (!ReadyToCutRoads(i)) continue;
            StartJob(i, UnitJob.CutRoad, rx * World.SizeZ + rz);
            U.JobY[i] = ry;
        }
    }

    /// <summary>The road column unit i is cutting (see <see cref="UnitJob.CutRoad"/>), or false if it is on no cut.</summary>
    public bool CutOf(int i, out int x, out int z, out int y)
    {
        x = z = y = -1;
        if ((uint)i >= (uint)U.Count || U.Job[i] != UnitJob.CutRoad) return false;
        x = U.JobTarget[i] / World.SizeZ;
        z = U.JobTarget[i] % World.SizeZ;
        y = U.JobY[i];
        return true;
    }

    private void StepCutRoad(int i)
    {
        var u = U;
        if (!ReadyToCutRoads(i) || !CutOf(i, out int x, out int z, out int y) || RoadLevel(x, z, y, 0) < 0)
        {
            EndJob(i); // beaten or running, or the road is gone
            return;
        }
        bool there = u.X[i].FloorToInt() == x && u.Z[i].FloorToInt() == z && Math.Abs(u.Y[i] - y) <= Walk.MaxClimb;
        if (u.Phase[i] == JobPhase.ToWork)
        {
            switch (Approach(i, there))
            {
                case Travel.Arrived:
                    SetPhase(i, JobPhase.Working);
                    break;
                case Travel.NeedSpot:
                    _sim.SendUnit(i, x, z, y);
                    break;
                case Travel.Failed:
                    EndJob(i);
                    break;
            }
            return;
        }
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (CutWatched(i))
        {
            u.JobTimer[i] = 0; // the enemy is by it: it cannot work unseen
            return;
        }
        var rules = CutRoadRules;
        if (++u.JobTimer[i] < rules.Ticks) return;

        // Done: the road round it is torn up, and the cutter slips away to wait for the next.
        var w = World;
        int r = rules.Radius, n = 0;
        for (int cz = z - r; cz <= z + r; cz++)
        for (int cx = x - r; cx <= x + r; cx++)
        {
            int ly = RoadLevel(cx, cz, y, CutRoadLevels);
            if (ly < 0) continue;
            w.Set(cx, ly - 1, cz, BlockType.StoneRubble);
            n++;
        }
        RoadsCut += n;
        RoadCuts++;
        EndJob(i);
        u.CutWait[i] = Math.Max(1, rules.WaitTicks);
    }

    /// <summary>True if a soldier hostile to cutter i's side (not a wild one) stands within <see cref="CutRoadRules.Guard"/> columns of it.</summary>
    public bool CutWatched(int i)
    {
        int r = CutRoadRules.Guard, owner = U.Owner[i];
        int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
        for (int j = 0; j < U.Count; j++)
        {
            int o = U.Owner[j];
            if (o == owner || o >= Simulation.WildPlayer || U.Hp[j] <= 0 || !_sim.Truces.Hostile(owner, o)) continue;
            if (!TechEffect.Fights(Content.Units[U.Def[j]])) continue;
            if (Math.Abs(U.X[j].FloorToInt() - x) <= r && Math.Abs(U.Z[j].FloorToInt() - z) <= r && Math.Abs(U.Y[j] - U.Y[i]) <= 2 + r) return true;
        }
        return false;
    }

    /// <summary>Each tick: the cutters' wait counts down.</summary>
    private void StepCutWaits()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.CutWait[i] > 0) u.CutWait[i]--;
    }
}
