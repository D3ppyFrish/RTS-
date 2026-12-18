using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Town planning for the governor and for automatic houses and farms (issue #51: a smarter governor that does not
/// kneecap itself or get in the player's way). A spot found with room to grow (see <see cref="FindRoom"/>) must:
///
/// - leave every building room for <b>all</b> its upgrades (a house to a manor, a hall to a castle keep; see
///   <see cref="Grown"/>), with a street of <see cref="Lane"/> columns between grown buildings (a column next to a
///   farm, which is walked across, or a wall or tower, which join up tight);
/// - not be laid over a road (the player's own or anyone's): roads are left as they were laid;
/// - have level ground to grow onto: no house on a cliff's edge it can never grow past;
/// - keep the town open (see <see cref="KeepsTownOpen"/>): once every building has grown, the door of every building
///   that could be walked to from the town's other doors still can be, and so can the new building's own. A new
///   building never shuts in a door, a gate or a corner of the town.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>The street (columns) a planned building keeps from every other once both have grown; a column next to a wall or tower.</summary>
    public const int Lane = 2;

    /// <summary>How far (columns) beyond the search round a spot the town is looked over to keep it open.</summary>
    private const int PlanMargin = 16;

    /// <summary>True if the grown footprint (x0, z0)-(x1, z1) covers a column with a road on top.</summary>
    private bool OnRoad(int x0, int z0, int x1, int z1)
    {
        var w = World;
        for (int z = Math.Max(0, z0); z <= Math.Min(w.SizeZ - 1, z1); z++)
        for (int x = Math.Max(0, x0); x <= Math.Min(w.SizeX - 1, x1); x++)
        {
            int y = Walk.GroundLevel(w, x, z);
            if (y >= 1 && w.Get(x, y - 1, z) == BlockType.Road) return true;
        }
        return false;
    }

    /// <summary>
    /// True if the ground a building of <paramref name="def"/> with its corner at (x, z) grows onto, (x0, z0)-(x1, z1),
    /// is within a block of the level it stands at, as an upgrade that grows needs (see
    /// <see cref="EconomySystem.CanUpgrade"/>): not over a cliff's edge, up a slope or out over water.
    /// </summary>
    private bool EvenToGrow(BuildingDef def, int x, int z, int x0, int z0, int x1, int z1)
    {
        var w = World;
        int baseY = Walk.GroundLevel(w, x + def.SizeX / 2, z + def.SizeZ / 2);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        {
            if (cx >= x && cx < x + def.SizeX && cz >= z && cz < z + def.SizeZ) continue;
            int g = Walk.GroundLevel(w, cx, cz);
            if (g < baseY - 1 || g > baseY + 1) return false;
        }
        return true;
    }

    /// <summary>True if a building of this type stands in the way of walking (farms, walls' gates, lights and bridges do not).</summary>
    private static bool BlocksWalking(BuildingDef d) =>
        !d.Walkable && d.Kind is not (BuildingKind.Gate or BuildingKind.Light or BuildingKind.Bridge);

    /// <summary>True if a building of this type has a door the town must keep open.</summary>
    private static bool HasDoor(BuildingDef d) => BlocksWalking(d) && !d.IsRampart;

    /// <summary>The column in front of the door of a building of <paramref name="def"/> with its corner at (x, z), once grown.</summary>
    private static (int X, int Z) GrownDoor(BuildingDef def, int x, int z)
    {
        var (x0, _, x1, z1) = Grown(def, x, z);
        return (x0 + (x1 - x0 + 1) / 2, z1 + 1);
    }

    /// <summary>
    /// The ground round a search for room, as the town will be once every building has grown: which columns are
    /// in the way, how high each is, which part of the town each open column belongs to, and the doors of the
    /// town's main part (the part that holds the most doors).
    /// </summary>
    private sealed class TownPlan
    {
        public int X0, Z0, W, H;
        public int[] Level = Array.Empty<int>();
        public bool[] Blocked = Array.Empty<bool>();
        public int[] Part = Array.Empty<int>();
        public readonly List<int> TownDoors = new();
        public int[] Queue = Array.Empty<int>();
        public int[] Seen = Array.Empty<int>();
        public int Stamp;

        public bool Inside(int x, int z) => x >= X0 && z >= Z0 && x < X0 + W && z < Z0 + H;
        public int Cell(int x, int z) => x - X0 + (z - Z0) * W;
    }

    private TownPlan MakePlan(int cx, int cz, int radius)
    {
        var w = World;
        int half = radius + PlanMargin;
        var plan = new TownPlan
        {
            X0 = Math.Max(0, cx - half),
            Z0 = Math.Max(0, cz - half),
        };
        plan.W = Math.Min(w.SizeX, cx + half + 1) - plan.X0;
        plan.H = Math.Min(w.SizeZ, cz + half + 1) - plan.Z0;
        int n = Math.Max(0, plan.W * plan.H);
        plan.Level = new int[n];
        plan.Blocked = new bool[n];
        plan.Part = new int[n];
        plan.Queue = new int[n];
        plan.Seen = new int[n];
        for (int z = 0; z < plan.H; z++)
        for (int x = 0; x < plan.W; x++)
            plan.Level[x + z * plan.W] = Walk.GroundLevel(w, plan.X0 + x, plan.Z0 + z);

        var doors = new List<(int Cell, int Order)>();
        int order = 0;
        foreach (var b in Buildings.All)
        {
            if (!BlocksWalking(b.Def)) continue;
            var (x0, z0, x1, z1) = Grown(b.Def, b.X, b.Z);
            for (int z = Math.Max(z0, plan.Z0); z <= Math.Min(z1, plan.Z0 + plan.H - 1); z++)
            for (int x = Math.Max(x0, plan.X0); x <= Math.Min(x1, plan.X0 + plan.W - 1); x++)
                plan.Blocked[plan.Cell(x, z)] = true;
        }
        foreach (var b in Buildings.All)
        {
            if (!HasDoor(b.Def)) continue;
            var (dx, dz) = GrownDoor(b.Def, b.X, b.Z);
            if (plan.Inside(dx, dz)) doors.Add((plan.Cell(dx, dz), order++));
        }

        // Label each open part of the ground; the part with the most doors is the town (the earliest door's on a tie).
        int parts = 0;
        Array.Fill(plan.Part, -1);
        var count = new List<int>();
        var first = new List<int>();
        foreach (var (cell, o) in doors)
        {
            if (!Open(plan, cell)) continue;
            if (plan.Part[cell] < 0)
            {
                Flood(plan, cell, -1, -1, -1, -1, label: parts);
                count.Add(0);
                first.Add(o);
                parts++;
            }
            count[plan.Part[cell]]++;
        }
        int town = -1;
        for (int k = 0; k < parts; k++)
            if (town < 0 || count[k] > count[town] || count[k] == count[town] && first[k] < first[town]) town = k;
        foreach (var (cell, _) in doors)
            if (town >= 0 && Open(plan, cell) && plan.Part[cell] == town && !plan.TownDoors.Contains(cell)) plan.TownDoors.Add(cell);
        return plan;
    }

    private static bool Open(TownPlan plan, int cell) => !plan.Blocked[cell] && plan.Level[cell] >= 1;

    /// <summary>
    /// Floods the open ground from <paramref name="start"/>, treating the columns (bx0, bz0)-(bx1, bz1) as in the way
    /// too. Units step a block up or down at most. With a <paramref name="label"/>, marks each column reached with
    /// it; otherwise marks it seen this time round.
    /// </summary>
    private static void Flood(TownPlan plan, int start, int bx0, int bz0, int bx1, int bz1, int label = -1)
    {
        int head = 0, tail = 0, stamp = label < 0 ? ++plan.Stamp : 0;
        void Mark(int c)
        {
            if (label >= 0) plan.Part[c] = label;
            else plan.Seen[c] = stamp;
            plan.Queue[tail++] = c;
        }
        bool Marked(int c) => label >= 0 ? plan.Part[c] >= 0 : plan.Seen[c] == stamp;
        bool InWay(int c)
        {
            if (!Open(plan, c)) return true;
            int x = plan.X0 + c % plan.W, z = plan.Z0 + c / plan.W;
            return x >= bx0 && x <= bx1 && z >= bz0 && z <= bz1;
        }
        if (InWay(start)) return;
        Mark(start);
        while (head < tail)
        {
            int c = plan.Queue[head++];
            int x = c % plan.W, z = c / plan.W, level = plan.Level[c];
            for (int k = 0; k < 4; k++)
            {
                int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (nx < 0 || nz < 0 || nx >= plan.W || nz >= plan.H) continue;
                int nc = nx + nz * plan.W;
                if (Marked(nc) || InWay(nc) || Math.Abs(plan.Level[nc] - level) > 1) continue;
                Mark(nc);
            }
        }
    }

    /// <summary>
    /// True if a building of <paramref name="def"/> with its corner at (x, z) keeps the town open once everything has
    /// grown: its own door can be walked to from the town's doors, and every door of the town's main part can still
    /// be walked to from every other. <paramref name="plan"/> is made the first time it is needed.
    /// </summary>
    private bool KeepsTownOpen(BuildingDef def, int x, int z, int cx, int cz, int radius, ref TownPlan? plan)
    {
        if (!BlocksWalking(def)) return true;
        plan ??= MakePlan(cx, cz, radius);
        var (gx0, gz0, gx1, gz1) = Grown(def, x, z);
        if (!HasDoor(def))
        {
            // A tower has no door: it need only leave the town's doors joined up.
            if (plan.TownDoors.Count == 0) return true;
            int from = -1;
            foreach (var c in plan.TownDoors)
            {
                int tx = plan.X0 + c % plan.W, tz = plan.Z0 + c / plan.W;
                if (tx < gx0 || tx > gx1 || tz < gz0 || tz > gz1) { from = c; break; }
            }
            if (from < 0) return false;
            Flood(plan, from, gx0, gz0, gx1, gz1);
            return AllReached(plan, gx0, gz0, gx1, gz1);
        }
        var (dx, dz) = GrownDoor(def, x, z);
        if (!plan.Inside(dx, dz)) return false;
        int door = plan.Cell(dx, dz);
        Flood(plan, door, gx0, gz0, gx1, gz1);
        if (plan.Seen[door] != plan.Stamp) return false; // its own door is shut
        if (plan.TownDoors.Count == 0) return true;
        return AllReached(plan, gx0, gz0, gx1, gz1);
    }

    private static bool AllReached(TownPlan plan, int gx0, int gz0, int gx1, int gz1)
    {
        foreach (var c in plan.TownDoors)
            if (plan.Seen[c] != plan.Stamp) return false;
        return true;
    }
}
