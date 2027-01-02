using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// The governor's modes (issue #326, <see cref="GovernorMode"/>):
///
/// - **Zones**: the governor builds only inside the zones the player painted (<see cref="ZoneCommand"/>), each
///   building wholly inside a zone of its kind (<see cref="EconomySystem.ZoneFor"/>): houses in homes, farms in
///   farms, barracks and towers in military, the rest in industry, out to <see cref="GovernFar"/> columns from
///   the hall. With no zone of the kind wanted, it builds nothing of that kind. It lays a wall along each wall
///   zone (see <see cref="LayWallZones"/>) and no ring wall of its own. A Defence governor puts its four
///   towers in military zones, each in turn the nearest it can get to the next corner.
/// - **On**: full control. Everything the governor wants goes up in the settlement if there is room, and
///   otherwise out to <see cref="GovernFar"/> columns. Beyond that it builds where a building is worth it: a
///   storehouse by the nearest ore beyond the settlement once the player has <see cref="StorehouseWorkers"/>
///   workers and no storage near it, a mine by that ore once a smelter is short of ore, and, once the player has
///   seen an enemy building and has <see cref="ThreatWorkers"/> workers, a listening post <see cref="OutpostRing"/> columns out toward it. Any focus walls
///   the side of the town toward that enemy (a Defence governor walls every side, as before), and a Growth
///   governor puts up a barracks and keeps <see cref="GrowthGuard"/> soldiers.
///
/// In both modes nothing is built on a keep-clear zone.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>How far (columns from the hall's middle) a governor builds in Zones mode, or in On mode beyond a full settlement.</summary>
    public const int GovernFar = 48;
    /// <summary>Columns from the hall's middle toward the nearest enemy building an On governor puts its listening post.</summary>
    public const int OutpostRing = 36;
    /// <summary>How far (columns) round its spot an outpost or a building by ore may stand.</summary>
    public const int OutpostSlack = 6;
    /// <summary>Ore with storage of the player's within this many columns has one near enough.</summary>
    public const int OreStoreReach = 12;
    /// <summary>Workers the player has before an On governor answers an enemy it knows of with an outpost, and a Growth governor with a barracks.</summary>
    public const int ThreatWorkers = WallWorkers;
    /// <summary>Soldiers an On Growth governor keeps once it knows of an enemy.</summary>
    public const int GrowthGuard = 6;

    /// <summary>
    /// Where a governor in that mode puts a building, nearest to having its middle on (tx, tz): within
    /// <paramref name="radius"/> columns of it, and in On mode with <paramref name="far"/>, out to
    /// <see cref="GovernFar"/> from the hall if there is no room nearer. In Zones mode anywhere wholly in a
    /// zone of its kind within <see cref="GovernFar"/> of the hall. Never on a keep-clear zone.
    /// </summary>
    private bool Spot(int p, BuildingDef def, Building hall, GovernorMode mode, int tx, int tz, int radius, out int x, out int z,
        Func<int, int, bool>? allowed = null, bool far = false)
    {
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        if (mode == GovernorMode.Zones)
        {
            x = z = -1;
            var kind = EconomySystem.ZoneFor(def.Kind);
            if (!Economy.HasZone(p, kind)) return false;
            return FindRoom(p, def, tx, tz, GovernFar + Math.Max(Math.Abs(tx - cx), Math.Abs(tz - cz)), out x, out z,
                (bx, bz) => (allowed == null || allowed(bx, bz)) && Within(def, bx, bz, cx, cz, GovernFar) && InZone(p, def, bx, bz, kind),
                growRoom: true, unpaid: true);
        }
        bool clear = Economy.HasZone(p, ZoneKind.KeepClear);
        Func<int, int, bool>? ok = clear ? (bx, bz) => (allowed == null || allowed(bx, bz)) && !OnKeepClear(p, def, bx, bz) : allowed;
        // A Defence governor keeps its tower corners free for the towers still to come (issue #51).
        if (hall.Governor == GovernorFocus.Defence && !def.IsTower && OpenTowerCorners(p, cx, cz) is { Count: > 0 } corners)
        {
            var inner = ok;
            int half = ((Wants(p, BuildingKind.Tower)?.SizeX ?? 3) + 1) / 2 + 1; // the tower and the column round it
            ok = (bx, bz) => (inner == null || inner(bx, bz)) && !OnTowerCorner(def, bx, bz, corners, half);
        }
        if (FindRoom(p, def, tx, tz, radius, out x, out z, ok, growRoom: true, unpaid: true)) return true;
        return far && mode == GovernorMode.On && FindRoom(p, def, cx, cz, GovernFar, out x, out z, ok, growRoom: true, unpaid: true);
    }

    /// <summary>The middles of the tower corners round the hall's middle (cx, cz) that have no tower of the player's yet.</summary>
    private List<(int X, int Z)> OpenTowerCorners(int p, int cx, int cz)
    {
        var open = new List<(int X, int Z)>();
        foreach (var (dx, dz) in TowerCorners)
        {
            int tx = cx + dx * TowerRing, tz = cz + dz * TowerRing;
            if (!HasNear(p, BuildingKind.Tower, tx, tz, TowerSlack + 1)) open.Add((tx, tz));
        }
        return open;
    }

    /// <summary>
    /// True if a building of <paramref name="def"/> with its corner at (x, z), once grown, would come within
    /// <paramref name="half"/> columns of the middle of one of the <paramref name="corners"/>.
    /// </summary>
    private static bool OnTowerCorner(BuildingDef def, int x, int z, List<(int X, int Z)> corners, int half)
    {
        var (x0, z0, x1, z1) = Grown(def, x, z);
        foreach (var (tx, tz) in corners)
            if (x0 <= tx + half && x1 >= tx - half && z0 <= tz + half && z1 >= tz - half) return true;
        return false;
    }

    /// <summary><see cref="Spot"/> round the hall's middle, in the settlement first.</summary>
    private bool Spot(int p, BuildingDef def, Building hall, GovernorMode mode, out int x, out int z, Func<int, int, bool>? allowed = null) =>
        Spot(p, def, hall, mode, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2, GovernRadius, out x, out z, allowed, far: true);

    private static bool Within(BuildingDef def, int x, int z, int cx, int cz, int r)
    {
        long dx = x + def.SizeX / 2 - cx, dz = z + def.SizeZ / 2 - cz;
        return dx * dx + dz * dz <= (long)r * r;
    }

    /// <summary>True if every column of the footprint with its corner at (x, z) is in a zone of the player's of that kind.</summary>
    private bool InZone(int p, BuildingDef def, int x, int z, ZoneKind kind)
    {
        int x1 = x + def.SizeX - 1, z1 = z + def.SizeZ - 1;
        if (Economy.ZoneAt(p, x, z) != kind || Economy.ZoneAt(p, x1, z1) != kind
            || Economy.ZoneAt(p, x1, z) != kind || Economy.ZoneAt(p, x, z1) != kind) return false;
        for (int bz = z; bz <= z1; bz++)
        for (int bx = x; bx <= x1; bx++)
            if (Economy.ZoneAt(p, bx, bz) != kind) return false;
        return true;
    }

    /// <summary>True if any column of the footprint with its corner at (x, z) is on a keep-clear zone of the player's.</summary>
    private bool OnKeepClear(int p, BuildingDef def, int x, int z)
    {
        for (int bz = z; bz < z + def.SizeZ; bz++)
        for (int bx = x; bx < x + def.SizeX; bx++)
            if (Economy.ZoneAt(p, bx, bz) == ZoneKind.KeepClear) return true;
        return false;
    }

    /// <summary>The player's buildings of that kind (built or being built) within <paramref name="radius"/> columns of (cx, cz).</summary>
    private int CountNear(int p, BuildingKind kind, int cx, int cz, int radius)
    {
        long r2 = 4L * radius * radius;
        int n = 0;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == kind && !b.Planned && b.CentreDistance2(cx, cz) <= r2) n++;
        return n;
    }

    /// <summary>What an On governor builds beyond what its focus wants: a storehouse and a mine by ore, an outpost toward the enemy.</summary>
    private (BuildingDef? Def, int X, int Z) WantedBeyond(int p, Building hall, Stats s, int cx, int cz)
    {
        int x, z;
        BuildingDef? def;
        (int X, int Z)? ore = null;
        bool oreLooked = false;
        (int X, int Z)? Ore()
        {
            if (!oreLooked) ore = OreSpot(cx, cz);
            oreLooked = true;
            return ore;
        }
        bool clear = Economy.HasZone(p, ZoneKind.KeepClear);

        if (s.Workers >= StorehouseWorkers && (def = Unlocked(p, BuildingKind.Storehouse)) != null && Ore() is { } o
            && !StorageNear(p, o.X, o.Z, OreStoreReach)
            && FindRoom(p, def, o.X, o.Z, OutpostSlack, out x, out z, clear ? (bx, bz) => !OnKeepClear(p, def, bx, bz) : null, growRoom: true, unpaid: true))
            return (def, x, z);

        if (WantedMine(p, hall, s, cx, cz, Ore) is { Def: not null } mine) return mine;

        if (s.Workers >= ThreatWorkers && NearestThreat(p, cx, cz) is { } enemy && (def = Unlocked(p, BuildingKind.ListeningPost)) != null)
        {
            int ex = enemy.X + enemy.Def.SizeX / 2 - cx, ez = enemy.Z + enemy.Def.SizeZ / 2 - cz;
            long d = IntMath.ISqrt((long)ex * ex + (long)ez * ez);
            if (d > OutpostRing + OutpostSlack)
            {
                int tx = cx + (int)(ex * OutpostRing / d), tz = cz + (int)(ez * OutpostRing / d);
                var post = def;
                if (!HasNear(p, BuildingKind.ListeningPost, tx, tz, 2 * OutpostSlack)
                    && FindRoom(p, post, tx, tz, OutpostSlack, out x, out z, clear ? (bx, bz) => !OnKeepClear(p, post, bx, bz) : null, growRoom: true, unpaid: true))
                    return (post, x, z);
            }
        }
        return (null, 0, 0);
    }

    /// <summary>
    /// A mine by the nearest ore beyond the settlement (else anywhere in it) while the player's smelter is short of
    /// ore and the town has none near, or (null, ..). <paramref name="ore"/> finds that ore, once.
    /// </summary>
    private (BuildingDef? Def, int X, int Z) WantedMine(int p, Building hall, Stats s, int cx, int cz, Func<(int X, int Z)?> ore)
    {
        if (!s.Smelter || s.Stock[(int)Good.IronOre] >= SmelterOre || QuarryFor(p, Good.IronOre) is not { } m
            || HasQuarryNear(p, Good.IronOre, cx, cz, GovernFar)) return (null, 0, 0);
        bool clear = Economy.HasZone(p, ZoneKind.KeepClear);
        if (ore() is { } mo && FindRoom(p, m, mo.X, mo.Z, OutpostSlack, out int x, out int z, clear ? (bx, bz) => !OnKeepClear(p, m, bx, bz) : null, growRoom: true, unpaid: true))
            return (m, x, z);
        if (Spot(p, m, hall, GovernorMode.On, out x, out z)) return (m, x, z);
        return (null, 0, 0);
    }

    /// <summary>True if the player has a town hall or storehouse (built or being built) within <paramref name="radius"/> columns of (x, z).</summary>
    private bool StorageNear(int p, int x, int z, int radius) =>
        HasNear(p, BuildingKind.Storehouse, x, z, radius) || HasNear(p, BuildingKind.TownHall, x, z, radius);

    /// <summary>
    /// The nearest column, ring by ring, beyond the settlement and within <see cref="GovernFar"/> columns of
    /// (cx, cz), with iron ore or coal at or just under its top: ore the workers can get at. Null if none.
    /// </summary>
    private (int X, int Z)? OreSpot(int cx, int cz)
    {
        var w = World;
        long near = (long)GovernRadius * GovernRadius, far = (long)GovernFar * GovernFar;
        for (int r = GovernRadius; r <= GovernFar; r++)
        {
            long best = long.MaxValue;
            (int, int)? found = null;
            for (int dz = -r; dz <= r; dz++)
            {
                int step = dz == -r || dz == r ? 1 : 2 * r;
                for (int dx = -r; dx <= r; dx += step)
                {
                    long d = (long)dx * dx + (long)dz * dz;
                    if (d <= near || d > far || d >= best) continue;
                    int x = cx + dx, z = cz + dz;
                    if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ || !OreAtTop(w, x, z)) continue;
                    best = d;
                    found = (x, z);
                }
            }
            if (found != null) return found;
        }
        return null;
    }

    private static bool OreAtTop(VoxelWorld w, int x, int z)
    {
        int seen = 0;
        for (int y = w.SizeY - 1; y >= 0 && seen < 3; y--)
        {
            var t = w.Get(x, y, z);
            if (t == BlockType.Air || BlockInfo.IsLeaves(t)) continue;
            if (t is BlockType.IronOre or BlockType.Coal) return true;
            if (t is BlockType.Water or BlockType.Lava) return false;
            seen++;
        }
        return false;
    }

    /// <summary>
    /// Zones mode: lays the first wall zone of the player's (oldest first) that has open columns, if the player
    /// can pay for all of them, and none while a wall site on a wall zone still wants builders. The wall runs
    /// along the zone's longer side through its middle (<see cref="Zone.WallLine"/>), on the columns still in a
    /// wall zone, with a gate <see cref="WallGate"/> wide in the middle of a line at least
    /// <see cref="WallGate"/> + 4 long. True if it laid something.
    /// </summary>
    private bool LayWallZones(int p)
    {
        if (!Economy.HasZone(p, ZoneKind.Wall)) return false;
        var wall = Unlocked(p, BuildingKind.Wall);
        var gate = Unlocked(p, BuildingKind.Gate);
        if (wall == null || gate == null) return false;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.IsWall && b.WantsBuilders && Economy.ZoneAt(p, b.X, b.Z) == ZoneKind.Wall) return false;
        var ownWall = _sim.FactionOf(p).Own(wall);
        var ownGate = _sim.FactionOf(p).Own(gate);
        foreach (var zone in Economy.Zones)
        {
            if (zone.Owner != p || zone.Kind != ZoneKind.Wall) continue;
            var line = zone.WallLine();
            int mid = line.Count / 2, h = WallGate / 2;
            bool gated = line.Count >= WallGate + 4;
            var isGate = new bool[line.Count];
            var use = new bool[line.Count];
            int gates = 0, walls = 0;
            for (int k = 0; k < line.Count; k++)
            {
                var (x, z) = line[k];
                if (Economy.ZoneAt(p, x, z) != ZoneKind.Wall) continue;
                use[k] = true;
                isGate[k] = gated && Math.Abs(k - mid) <= h;
                if (!Open(p, isGate[k] ? ownGate : ownWall, x, z)) continue;
                if (isGate[k]) gates++;
                else walls++;
            }
            if (gates + walls == 0) continue;
            if (!Economy.CanAffordKeeping(p, Times(ownWall.Cost, walls, ownGate.Cost, gates))) return false; // saves up for this zone
            // Gates first, then each run of wall columns.
            for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < line.Count;)
            {
                if (!use[k] || isGate[k] != (pass == 0)) { k++; continue; }
                int end = k;
                while (end + 1 < line.Count && use[end + 1] && isGate[end + 1] == isGate[k]) end++;
                Issue(new WallCommand(p, Array.Empty<int>(), pass == 0 ? gate.Id : wall.Id, line[k].X, line[k].Z, line[end].X, line[end].Z));
                k = end + 1;
            }
            Refresh();
            return true;
        }
        return false;
    }
}
