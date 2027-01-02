using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// What a governor builds of stone and for the town's defence (issue #317):
///
/// - A quarry, for any focus, once the player has <see cref="QuarryWorkers"/> workers, has less than
///   <see cref="QuarryStone"/> stone in store and no quarry for stone in the settlement. It is placed like any
///   other building (see <see cref="Wanted"/>), and the automatic workers work it when stone is what they are
///   short of. While the town saves for an upgrade short of stone and every quarry it has is fully worked, it puts
///   up another, up to <see cref="GoalQuarries"/> and while all their places come to no more than a third of its workers (issue #726: on seed 9 a great hall took six and a half minutes to
///   save 106 stone with three quarrymen while fifteen farmers piled up food and no stone lay in reach).
/// - A wall with gates, for a Defence governor, once nothing else is wanted (its barracks and watchtowers are up)
///   and the player has <see cref="WallWorkers"/> workers. The wall runs along a square <see cref="WallRing"/>
///   columns out from the middle of the hall, just outside the settlement, so nothing the governor builds stands
///   in its way. It is laid a side at a time, the side toward the threat first: the side facing the nearest
///   enemy building the player has seen, then the sides facing the most dry land (see <see cref="SideLand"/>).
///   A side that is mostly water or off the map is left open: enemies on foot do not come that way. Each side
///   has a gate <see cref="WallGate"/> columns wide in its middle, laid before the wall. A side is laid when the
///   player can pay for all of it that is still open, and the next waits until no wall site on the ring is
///   still going up. Columns that later lose their wall are laid again the same way. The wall is laid as the
///   player's wall orders lay it: barriers (or the faction's own wall) on every free column of the line, which
///   the automatic workers build.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Workers the player has before a governor puts up a quarry.</summary>
    public const int QuarryWorkers = 8;
    /// <summary>A governor puts up a quarry when the player has less stone than this in store.</summary>
    public const int QuarryStone = 40;
    /// <summary>Most quarries for stone a governor puts up in a town saving for an upgrade short of stone.</summary>
    public const int GoalQuarries = 3;
    /// <summary>Quarries for stone a town saving for an upgrade short of stone puts up as soon as the last is built, worked or not (issue #51).</summary>
    public const int SavingQuarries = 2;
    /// <summary>Workers the player has before a Defence governor walls the town.</summary>
    public const int WallWorkers = 12;
    /// <summary>Columns (along each axis) from the hall's middle to a Defence governor's wall: just outside the settlement.</summary>
    public const int WallRing = GovernRadius + 4;
    /// <summary>Columns wide of the gate in the middle of each side of the wall.</summary>
    public const int WallGate = 3;
    /// <summary>Columns beyond each side of the wall a Defence governor looks at for dry land.</summary>
    public const int WallLook = 16;

    /// <summary>One side of a governor's wall: its columns in order along it, and the way it faces out.</summary>
    private readonly record struct WallSide(int Dx, int Dz, List<(int X, int Z)> Columns);

    private static readonly (int Dx, int Dz)[] WallFacings = { (0, -1), (0, 1), (-1, 0), (1, 0) };

    /// <summary>The first quarry (in data order) the player may build whose work gives <paramref name="good"/>, or null.</summary>
    private BuildingDef? QuarryFor(int p, Good good)
    {
        foreach (var d in _sim.Content.Buildings)
            if (d.IsQuarry && d.UpgradeOf == null && !d.Shore && Gives(d, good) && Economy.Unlocked(p, d)) return d;
        return null;
    }

    private static bool Gives(BuildingDef d, Good good)
    {
        foreach (var w in d.Works)
            if (w.Good == good && w.Amount > 0) return true;
        return false;
    }

    /// <summary>True if the player has a quarry (built or being built) giving that good within <paramref name="radius"/> columns of (cx, cz).</summary>
    private bool HasQuarryNear(int p, Good good, int cx, int cz, int radius)
    {
        long r2 = 4L * radius * radius;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.IsQuarry && !b.Planned && Gives(b.Def, good) && b.CentreDistance2(cx, cz) <= r2) return true;
        return false;
    }

    /// <summary>
    /// True if the settlement wants a quarry for stone (see the summary above). <paramref name="stoneWanted"/> is what its
    /// upgrade goal takes; <paramref name="stoneAhead"/> what its hall's next tier will take, for the first quarry only.
    /// </summary>
    private bool WantsQuarry(int p, Stats s, int cx, int cz, int stoneWanted = 0, int stoneAhead = 0)
    {
        int stone = s.Stock[(int)Good.Stone];
        if (s.Workers < QuarryWorkers || stone >= Math.Max(Math.Max(QuarryStone, stoneWanted), stoneAhead)) return false;
        int n = StoneQuarries(p, cx, cz, out bool free, out bool going, out int slots);
        if (n == 0) return true;
        // Another only while the town could staff it and still keep two thirds of its workers at other work. Up to
        // SavingQuarries once the last is built; more only once every one is fully worked.
        return stone < stoneWanted && !going && (n < SavingQuarries || !free) && n < GoalQuarries
            && slots + QuarrySlots(p) <= s.Workers / 3;
    }

    /// <summary>Places at the quarry for stone the player would build, or 0 if they can build none.</summary>
    private int QuarrySlots(int p) => QuarryFor(p, Good.Stone)?.WorkerSlots ?? 0;

    /// <summary>
    /// The player's quarries for stone (built or being built) in the settlement at (cx, cz), and whether any of them is
    /// still going up or has a free place, and whether any is still going up.
    /// </summary>
    private int StoneQuarries(int p, int cx, int cz, out bool free, out bool going, out int slots)
    {
        long r2 = 4L * GovernFar * GovernFar;
        int n = 0;
        free = going = false;
        slots = 0;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || !b.Def.IsQuarry || b.Planned || !Gives(b.Def, Good.Stone) || b.CentreDistance2(cx, cz) > r2) continue;
            n++;
            slots += b.Def.WorkerSlots;
            if (!b.Active) going = true;
            if (!b.Active || _working.GetValueOrDefault(b.Id) < b.Def.WorkerSlots) free = true;
        }
        return n;
    }

    /// <summary>
    /// A Defence governor's wall: lays the first side (toward the threat first) that has open columns, if the
    /// player can pay for them. True if it laid something.
    /// </summary>
    private bool LayWall(int p, Stats s, int cx, int cz, bool threatOnly = false)
    {
        if (s.Workers < WallWorkers) return false;
        var wall = Unlocked(p, BuildingKind.Wall);
        var gate = Unlocked(p, BuildingKind.Gate);
        if (wall == null || gate == null || WallSiteOnRing(p, cx, cz)) return false;
        var ownWall = _sim.FactionOf(p).Own(wall);
        var ownGate = _sim.FactionOf(p).Own(gate);
        var threat = threatOnly ? ThreatFacing(p, cx, cz) : null;
        foreach (var side in WallSides(p, cx, cz))
        {
            if (threatOnly && threat != (side.Dx, side.Dz)) continue;
            var cols = side.Columns;
            int mid = cols.Count / 2, h = WallGate / 2;
            int gates = 0, walls = 0;
            for (int k = 0; k < cols.Count; k++)
            {
                bool isGate = Math.Abs(k - mid) <= h;
                if (!Open(p, isGate ? ownGate : ownWall, cols[k].X, cols[k].Z)) continue;
                if (isGate) gates++;
                else walls++;
            }
            if (gates + walls == 0) continue;
            if (!Economy.CanAffordKeeping(p, Times(ownWall.Cost, walls, ownGate.Cost, gates))) return false; // saves up for this side
            var g0 = cols[Math.Max(0, mid - h)];
            var g1 = cols[Math.Min(cols.Count - 1, mid + h)];
            if (gates > 0) Issue(new WallCommand(p, Array.Empty<int>(), gate.Id, g0.X, g0.Z, g1.X, g1.Z));
            if (mid - h - 1 >= 0)
                Issue(new WallCommand(p, Array.Empty<int>(), wall.Id, cols[0].X, cols[0].Z, cols[mid - h - 1].X, cols[mid - h - 1].Z));
            if (mid + h + 1 < cols.Count)
                Issue(new WallCommand(p, Array.Empty<int>(), wall.Id, cols[mid + h + 1].X, cols[mid + h + 1].Z, cols[^1].X, cols[^1].Z));
            Refresh();
            return true;
        }
        return false;
    }

    /// <summary>True if a wall or gate of that kind could be laid on column (x, z) now, goods aside.</summary>
    private bool Open(int p, BuildingDef def, int x, int z)
    {
        if (Buildings.AtColumn(x, z) != null) return false;
        var r = Economy.CanPlace(p, def, x, z, out _);
        return r is PlaceResult.Ok or PlaceResult.CannotAfford;
    }

    /// <summary>The cost of <paramref name="n"/> of one and <paramref name="m"/> of another.</summary>
    private static GoodAmount[] Times(GoodAmount[] a, int n, GoodAmount[] b, int m)
    {
        var total = new int[Goods.Count];
        foreach (var c in a) total[(int)c.Good] += c.Amount * n;
        foreach (var c in b) total[(int)c.Good] += c.Amount * m;
        var list = new List<GoodAmount>();
        for (int g = 0; g < total.Length; g++)
            if (total[g] > 0) list.Add(new GoodAmount((Good)g, total[g]));
        return list.ToArray();
    }

    /// <summary>True if a wall or gate site of the player's (or one being upgraded) on the ring still wants builders.</summary>
    private bool WallSiteOnRing(int p, int cx, int cz)
    {
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.IsWall && b.WantsBuilders && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Z - cz)) == WallRing) return true;
        return false;
    }

    /// <summary>
    /// The sides of the wall round (cx, cz) that face land, cut to the map, in the order they are laid: the
    /// side facing the nearest enemy building the player has seen first, then by the most dry land beyond.
    /// </summary>
    private List<WallSide> WallSides(int p, int cx, int cz)
    {
        var w = World;
        var sides = new List<(WallSide Side, int Land)>();
        foreach (var (dx, dz) in WallFacings)
        {
            var cols = new List<(int X, int Z)>();
            int fixedAt = dx != 0 ? cx + dx * WallRing : cz + dz * WallRing;
            int size = dx != 0 ? w.SizeX : w.SizeZ, other = dx != 0 ? w.SizeZ : w.SizeX;
            if (fixedAt < 1 || fixedAt > size - 2) continue;
            // North and south run corner to corner; west and east fit between them.
            int lo = (dx != 0 ? cz : cx) - WallRing + (dx != 0 ? 1 : 0), hi = (dx != 0 ? cz : cx) + WallRing - (dx != 0 ? 1 : 0);
            lo = Math.Max(lo, 1);
            hi = Math.Min(hi, other - 2);
            int dry = 0;
            for (int k = lo; k <= hi; k++)
            {
                var c = dx != 0 ? (fixedAt, k) : (k, fixedAt);
                cols.Add(c);
                if (DryLand(w, c.Item1, c.Item2)) dry++;
            }
            if (cols.Count < WallGate + 2 || 2 * dry < cols.Count) continue; // mostly water: left open
            sides.Add((new WallSide(dx, dz, cols), SideLand(cx, cz, dx, dz)));
        }
        var threat = ThreatFacing(p, cx, cz);
        // A stable insertion sort: the threat's side first, then the most land.
        for (int i = 1; i < sides.Count; i++)
            for (int j = i; j > 0 && Before(sides[j], sides[j - 1], threat); j--)
                (sides[j], sides[j - 1]) = (sides[j - 1], sides[j]);
        var result = new List<WallSide>(sides.Count);
        foreach (var s in sides) result.Add(s.Side);
        return result;
    }

    private static bool Before((WallSide Side, int Land) a, (WallSide Side, int Land) b, (int Dx, int Dz)? threat)
    {
        bool ta = threat == (a.Side.Dx, a.Side.Dz), tb = threat == (b.Side.Dx, b.Side.Dz);
        if (ta != tb) return ta;
        return a.Land > b.Land;
    }

    /// <summary>Columns of dry land in the strip <see cref="WallLook"/> columns deep beyond that side of the wall.</summary>
    private int SideLand(int cx, int cz, int dx, int dz)
    {
        var w = World;
        int n = 0;
        for (int a = 1; a <= WallLook; a++)
        for (int k = -WallRing; k <= WallRing; k++)
        {
            int x = dx != 0 ? cx + dx * (WallRing + a) : cx + k;
            int z = dx != 0 ? cz + k : cz + dz * (WallRing + a);
            if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) continue;
            if (DryLand(w, x, z)) n++;
        }
        return n;
    }

    /// <summary>
    /// The way (one of <see cref="WallFacings"/>) from (cx, cz) to the nearest building of a player hostile to
    /// <paramref name="p"/> that <paramref name="p"/> has seen the ground of; null if they know of none.
    /// </summary>
    private (int Dx, int Dz)? ThreatFacing(int p, int cx, int cz)
    {
        var nearest = NearestThreat(p, cx, cz);
        if (nearest == null) return null;
        int ex = nearest.X + nearest.Def.SizeX / 2 - cx, ez = nearest.Z + nearest.Def.SizeZ / 2 - cz;
        return Math.Abs(ex) >= Math.Abs(ez) ? (Math.Sign(ex) == 0 ? 1 : Math.Sign(ex), 0) : (0, Math.Sign(ez));
    }

    /// <summary>The nearest building to (cx, cz) of a player hostile to <paramref name="p"/> whose ground <paramref name="p"/> has seen; null if none.</summary>
    private Building? NearestThreat(int p, int cx, int cz)
    {
        Building? nearest = null;
        long best = long.MaxValue;
        foreach (var b in Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Economy.PlayerCount || b.Owner == Simulation.WildPlayer || b.Planned || !_sim.Truces.Hostile(p, b.Owner)) continue;
            int bx = b.X + b.Def.SizeX / 2, bz = b.Z + b.Def.SizeZ / 2;
            if (_sim.Vision.At(p, bx, bz) == Sight.Unseen) continue;
            long d = (long)(bx - cx) * (bx - cx) + (long)(bz - cz) * (bz - cz);
            if (d >= best) continue;
            (nearest, best) = (b, d);
        }
        return nearest;
    }
}
