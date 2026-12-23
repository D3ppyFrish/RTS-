using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Automation;

/// <summary>
/// A governor lays roads (issue #301, more automation): once the player has the Roads tech, a governed town paves the
/// ways its workers, carts and caravans walk most, so a big empire gets its road network without the player drawing
/// each road by hand.
///
/// - **When**: every <see cref="RoadTicks"/>, once nothing else in the town is wanted that turn (no building to place,
///   no wall to lay, no upgrade ordered), with <see cref="RoadWorkers"/> workers and the Roads tech. One road at a time.
/// - **Which**, in this order: from the hall to each finished storehouse of the town, then from the town's nearest
///   storage (the hall or a storehouse) to each quarry, mine and smelter of the town, nearest first; then the
///   **link road** to the player's nearest other finished town hall within <see cref="LinkFar"/> columns, a straight
///   way from hall to hall laid a stretch of at most <see cref="RoadStretch"/> columns at a time (one road reaches
///   <see cref="EconomySystem.MaxRoad"/>), starting at the hall with the lower id, so the governors of both towns
///   lay the same road and never two. A stretch that would lay fewer than <see cref="RoadLeast"/> new blocks is
///   left (close by, or already paved).
/// - **Never** over one of the player's walls or towers (a gate is fine), a hazard, bog or quicksand, or a painted
///   homes, farms, industry or military zone of theirs (that ground is kept for the buildings the governor puts
///   there); such a stretch is passed over and the next tried. Water and buildings are stepped over, as a road
///   the player lays would, so a river leaves a gap in the road.
/// - **Spare stone only**: <see cref="RoadSpareStone"/> stone stays in hand after paying (1 a block). Without it
///   the governor waits for the stone rather than paving something further down the list.
///
/// Nothing is remembered: what is wanted is read off the ground each time, so a road cut or dug up is laid again.
/// It gives the same <see cref="RoadCommand"/> a player would. All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Ticks between a governor's looks at its roads: 20 seconds.</summary>
    public const int RoadTicks = 10 * GovernTicks;
    /// <summary>Workers the player has before a governor lays roads.</summary>
    public const int RoadWorkers = 8;
    /// <summary>Stone kept in hand after paying for a road.</summary>
    public const int RoadSpareStone = 100;
    /// <summary>A road that would lay fewer new blocks than this is not worth laying.</summary>
    public const int RoadLeast = 6;
    /// <summary>Town halls further apart than this (centre to centre, in columns) get no link road.</summary>
    public const int LinkFar = 192;
    /// <summary>The longest stretch of link road laid at once (a little short of one road's reach).</summary>
    public const int RoadStretch = EconomySystem.MaxRoad - 4;

    /// <summary>Lays the first road the governor's town wants (see the summary above). True if it laid one.</summary>
    private bool LayRoad(int p, Building hall, Stats s)
    {
        if (s.Workers < RoadWorkers || !Economy.CanLayRoads(p)) return false;
        int stone = s.Stock[(int)Good.Stone];
        foreach (var (x1, z1, x2, z2) in WantedRoads(p, hall))
        {
            int blocks = RoadBlocks(p, x1, z1, x2, z2);
            if (blocks < RoadLeast) continue;
            if (stone < blocks * EconomySystem.StonePerRoad + Math.Max(RoadSpareStone, Economy.Reserve(p, Good.Stone))) return false; // wait for the stone
            Issue(new RoadCommand(p, x1, z1, x2, z2));
            return true;
        }
        return false;
    }

    /// <summary>The roads the governor's town wants, in the order it lays them (see the summary above).</summary>
    public IEnumerable<(int X1, int Z1, int X2, int Z2)> WantedRoads(int p, Building hall)
    {
        var halls = new List<Building>();
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == BuildingKind.TownHall && b.Active) halls.Add(b);
        int me = halls.IndexOf(hall);
        if (me < 0) yield break;
        var (hx, hz) = Middle(hall);

        // The town's storehouses, then its quarries, mines and smelters, nearest the hall first.
        var stores = new List<Building> { hall };
        var work = new List<Building>();
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || !b.Active || b == hall) continue;
            if (b.Def.Kind is not (BuildingKind.Storehouse or BuildingKind.Quarry or BuildingKind.Smelter)) continue;
            var (bx, bz) = Middle(b);
            if (TownOf(halls, bx, bz) != me) continue;
            (b.Def.Kind == BuildingKind.Storehouse ? stores : work).Add(b);
        }
        Comparison<Building> nearest = (a, b) =>
        {
            int c = a.CentreDistance2(hx, hz).CompareTo(b.CentreDistance2(hx, hz));
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        };
        stores.Sort(nearest); // the hall stays first: it is nearest itself
        work.Sort(nearest);
        foreach (var b in stores)
            if (b != hall) yield return RoadBetween(hall, b);
        foreach (var b in work)
        {
            var (bx, bz) = Middle(b);
            Building from = hall;
            foreach (var st in stores)
                if (st.CentreDistance2(bx, bz) < from.CentreDistance2(bx, bz)) from = st;
            yield return RoadBetween(from, b);
        }

        // The link road to the nearest other town hall.
        Building? other = null;
        long best = 4L * LinkFar * LinkFar + 1; // CentreDistance2 is in half-columns
        foreach (var h in halls)
        {
            if (h == hall) continue;
            long d = h.CentreDistance2(hx, hz);
            if (d < best) (best, other) = (d, h);
        }
        if (other == null) yield break;
        var (a, z) = hall.Id < other.Id ? (hall, other) : (other, hall);
        foreach (var stretch in LinkStretches(a, z)) yield return stretch;
    }

    /// <summary>The link road between two halls, from the lower id's: stretches of at most <see cref="RoadStretch"/> columns, end to end.</summary>
    public static IEnumerable<(int X1, int Z1, int X2, int Z2)> LinkStretches(Building from, Building to)
    {
        var (x1, z1, x2, z2) = RoadBetween(from, to);
        int length = Math.Max(Math.Abs(x2 - x1), Math.Abs(z2 - z1));
        int n = Math.Max(1, (length + RoadStretch - 1) / RoadStretch);
        for (int k = 0; k < n; k++)
            yield return (x1 + (x2 - x1) * k / n, z1 + (z2 - z1) * k / n, x1 + (x2 - x1) * (k + 1) / n, z1 + (z2 - z1) * (k + 1) / n);
    }

    /// <summary>A road's ends between two buildings: the column just outside each, nearest the other's middle.</summary>
    public static (int X1, int Z1, int X2, int Z2) RoadBetween(Building a, Building b)
    {
        var (ax, az) = Middle(a);
        var (bx, bz) = Middle(b);
        int x1 = Math.Clamp(bx, a.X - 1, a.X + a.Def.SizeX), z1 = Math.Clamp(bz, a.Z - 1, a.Z + a.Def.SizeZ);
        int x2 = Math.Clamp(ax, b.X - 1, b.X + b.Def.SizeX), z2 = Math.Clamp(az, b.Z - 1, b.Z + b.Def.SizeZ);
        return (x1, z1, x2, z2);
    }

    private static (int X, int Z) Middle(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    /// <summary>
    /// The new road blocks a road from (x1, z1) to (x2, z2) would lay for the player, or 0 if the governor does not
    /// lay it: longer than one road reaches, or over one of the player's walls or towers, a hazard, bog or quicksand,
    /// or a painted homes, farms, industry or military zone of theirs.
    /// </summary>
    public int RoadBlocks(int p, int x1, int z1, int x2, int z2)
    {
        if (Math.Max(Math.Abs(x2 - x1), Math.Abs(z2 - z1)) >= EconomySystem.MaxRoad) return 0;
        var w = World;
        int blocks = 0;
        foreach (var (x, z) in EconomySystem.RoadLine(x1, z1, x2, z2))
        {
            if (Buildings.AtColumn(x, z) is { } on && on.Owner == p && on.Def.Kind is BuildingKind.Wall or BuildingKind.Tower) return 0;
            if (Economy.ZoneAt(p, x, z) is ZoneKind.Homes or ZoneKind.Farms or ZoneKind.Industry or ZoneKind.Military) return 0;
            if (!Economy.RoadGoesOn(x, z, out int y)) continue;
            if (HazardSystem.IsHazard(w, x, y, z) || w.Get(x, y - 1, z) is BlockType.Bog or BlockType.Quicksand) return 0;
            blocks++;
        }
        return blocks;
    }
}
