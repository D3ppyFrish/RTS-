using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Work camps (issue #51, a smarter governor): a governor watches where its town's workers gather. When at least
/// <see cref="CampWorkers"/> of them cut, dig or pick within <see cref="CampGroup"/> columns of each other, out at
/// least <see cref="CampFar"/> columns from the nearest storage, it puts a storehouse by them (within
/// <see cref="CampSlack"/> columns of the middle of their work), so they stop walking every load back to the hall.
/// Any focus, in Zones mode only where an industry zone has room there and in On mode anywhere but a keep-clear zone.
/// Only work within <see cref="GovernFar"/> columns of the hall counts, and the town has at most
/// <see cref="CampMost"/> storehouses in all. It comes after houses, farms and a quarry, and before what the focus
/// wants. The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Columns from the nearest storage at which a gatherer's work counts as far.</summary>
    public const int CampFar = 18;
    /// <summary>Far gatherers working together that a governor answers with a storehouse.</summary>
    public const int CampWorkers = 3;
    /// <summary>Columns within which far gatherers count as working together.</summary>
    public const int CampGroup = 12;
    /// <summary>How far (columns) from the middle of the far work a governor looks for room for its storehouse.</summary>
    public const int CampSlack = 8;
    /// <summary>Most storehouses (built or being built) within <see cref="GovernFar"/> of the hall before a governor puts up no more by far work.</summary>
    public const int CampMost = 4;

    /// <summary>
    /// The middle of the biggest group of the player's workers gathering far from storage within
    /// <see cref="GovernFar"/> of (cx, cz), and how many there are; null if no group has <see cref="CampWorkers"/>.
    /// A group is the gatherers within <see cref="CampGroup"/> columns of one of them; the first such worker (by
    /// its place in the unit store) wins a tie, so the choice is the same on every machine.
    /// </summary>
    public (int X, int Z, int Count)? FarWork(int p, int cx, int cz)
    {
        var u = U;
        var spots = new List<(int X, int Z)>();
        long reach = (long)GovernFar * GovernFar;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Job[i] != UnitJob.Gather || !IsWorker(i)) continue;
            int x = u.JobX[i], z = u.JobZ[i];
            long dx = x - cx, dz = z - cz;
            if (dx * dx + dz * dz > reach) continue;
            var store = Economy.NearestStorage(p, x, z);
            if (store != null && store.ColumnDistance(x, z) < CampFar) continue;
            spots.Add((x, z));
        }
        if (spots.Count < CampWorkers) return null;
        long group = (long)CampGroup * CampGroup;
        int best = -1, bestN = 0;
        long bestX = 0, bestZ = 0;
        for (int a = 0; a < spots.Count; a++)
        {
            int n = 0;
            long sx = 0, sz = 0;
            for (int b = 0; b < spots.Count; b++)
            {
                long dx = spots[b].X - spots[a].X, dz = spots[b].Z - spots[a].Z;
                if (dx * dx + dz * dz > group) continue;
                n++;
                sx += spots[b].X;
                sz += spots[b].Z;
            }
            if (n <= bestN) continue;
            best = a;
            bestN = n;
            bestX = sx;
            bestZ = sz;
        }
        if (best < 0 || bestN < CampWorkers) return null;
        return ((int)(bestX / bestN), (int)(bestZ / bestN), bestN);
    }

    /// <summary>The storehouse a governor wants by its town's far work, and where it goes; (null, ..) if none.</summary>
    private (BuildingDef? Def, int X, int Z) WantedCamp(int p, GovernorMode mode, int cx, int cz)
    {
        var def = Unlocked(p, BuildingKind.Storehouse);
        if (def == null || CountNear(p, BuildingKind.Storehouse, cx, cz, GovernFar) >= CampMost) return (null, 0, 0);
        if (FarWork(p, cx, cz) is not { } work) return (null, 0, 0);
        Func<int, int, bool>? ok;
        if (mode == GovernorMode.Zones)
        {
            if (!Economy.HasZone(p, ZoneKind.Industry)) return (null, 0, 0);
            ok = (bx, bz) => InZone(p, def, bx, bz, ZoneKind.Industry);
        }
        else ok = Economy.HasZone(p, ZoneKind.KeepClear) ? (bx, bz) => !OnKeepClear(p, def, bx, bz) : null;
        return FindRoom(p, def, work.X, work.Z, CampSlack, out int x, out int z, ok, growRoom: true, unpaid: true)
            ? (def, x, z) : (null, 0, 0);
    }
}
