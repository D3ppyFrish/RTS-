using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// A governor strengthens the wall it lays (issue #423). Where the wall goes stays the player's choice (the
/// governor's focus and mode, the wall zones); how strong it gets is busywork the governor takes on:
///
/// - **Which walls**: the walls and gates on the governor's own lines only (see <see cref="GovernorWallLine"/>):
///   the ring round the town for a Defence governor, the side toward the nearest enemy building the player
///   knows of for any other governor in On mode, and the wall zones in Zones mode. Walls the player laid
///   anywhere else are left as they are.
/// - **When**: only once nothing else is wanted (no building waiting for goods), the player has
///   <see cref="WallWorkers"/> workers, and no column of those lines is still open to be laid.
/// - **How**: a tier at a time, every column of the lines to the next tier before any to the one after
///   (barriers to wooden walls, then wooden walls to stone), in the order of the lines (the side toward the
///   enemy first), with at most <see cref="StrengthenSites"/> sites of upgrade waiting at once (a column that
///   gets facings counts as three, for its two facings). A tier the player lacks the tech for waits.
/// - **Spare goods only**: a column is upgraded only if <see cref="StrengthenSpareWood"/> wood (and, when
///   the upgrade takes stone, <see cref="StrengthenSpareStone"/> stone) is left after paying. It never saves
///   up for this, so houses, farms and soldiers come first.
///
/// It gives the same <see cref="UpgradeCommand"/> (one column, not the stretch) a player would.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Most sites of upgrade on a governor's wall waiting for builders at once (a faced column counts as three).</summary>
    public const int StrengthenSites = 6;
    /// <summary>Wood a governor keeps in hand after paying for a wall upgrade.</summary>
    public const int StrengthenSpareWood = 100;
    /// <summary>Stone a governor keeps in hand after paying for a wall upgrade that takes stone.</summary>
    public const int StrengthenSpareStone = 60;

    /// <summary>
    /// The columns of the walls the governor of a hall at (cx, cz) lays, in the order it lays them (the side
    /// toward the enemy first): the whole ring for a Defence governor, the side toward the enemy for another
    /// governor in On mode (none while it knows of no enemy), each wall zone's line in Zones mode. Empty for
    /// a governor that lays no wall.
    /// </summary>
    private List<(int X, int Z)> GovernorWallLine(int p, GovernorFocus focus, GovernorMode mode, int cx, int cz)
    {
        var cols = new List<(int X, int Z)>();
        if (mode == GovernorMode.Zones)
        {
            foreach (var zone in Economy.Zones)
            {
                if (zone.Owner != p || zone.Kind != ZoneKind.Wall) continue;
                foreach (var (x, z) in zone.WallLine())
                    if (Economy.ZoneAt(p, x, z) == ZoneKind.Wall) cols.Add((x, z));
            }
            return cols;
        }
        if (focus != GovernorFocus.Defence && mode != GovernorMode.On) return cols;
        var threat = focus == GovernorFocus.Defence ? null : ThreatFacing(p, cx, cz);
        if (focus != GovernorFocus.Defence && threat == null) return cols;
        foreach (var side in WallSides(p, cx, cz))
        {
            if (threat != null && threat != (side.Dx, side.Dz)) continue;
            cols.AddRange(side.Columns);
        }
        return cols;
    }

    /// <summary>
    /// Upgrades the walls and gates on the governor's own lines a few columns at a time, a tier at a time, out
    /// of goods the player can spare (see the summary above). True if it ordered an upgrade.
    /// </summary>
    private bool StrengthenWall(int p, Stats s, GovernorFocus focus, GovernorMode mode, int cx, int cz)
    {
        if (s.Workers < WallWorkers) return false;
        var line = GovernorWallLine(p, focus, mode, cx, cz);
        if (line.Count == 0) return false;
        var wallDef = Unlocked(p, BuildingKind.Wall);
        var gateDef = Unlocked(p, BuildingKind.Gate);
        if (wallDef == null || gateDef == null) return false;
        var ownWall = _sim.FactionOf(p).Own(wallDef);
        var ownGate = _sim.FactionOf(p).Own(gateDef);

        // The wall is laid whole before it is strengthened, and what is going up counts against the open sites.
        var walls = new List<Building>(line.Count);
        int open = 0, going = int.MaxValue; // the lowest tier of a column already being upgraded
        foreach (var (x, z) in line)
        {
            var b = Buildings.AtColumn(x, z);
            if (b == null)
            {
                if (Open(p, ownWall, x, z) || Open(p, ownGate, x, z)) return false; // still to be laid
                continue;
            }
            if (b.Owner != p || !b.Def.IsWall || b.Def.FacingOf != null) continue;
            if (b.State != BuildingState.Active) return false; // still going up
            if (b.Upgrade != null)
            {
                open += b.Upgrade.Facing != null ? 3 : 1;
                going = Math.Min(going, b.Def.Tier);
                continue;
            }
            walls.Add(b);
        }
        // Facings going up beside the line are sites of the upgrades too.
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.FacingOf != null && b.WantsBuilders && NearLine(b, line)) open++;
        if (open >= StrengthenSites) return false;

        // The lowest tier still on the line goes up first: a column of a higher tier waits until all are there.
        int tier = int.MaxValue;
        foreach (var b in walls)
            if (b.Def.Upgrade != null) tier = Math.Min(tier, b.Def.Tier);
        if (tier == int.MaxValue) return false;
        if (going < tier) return false; // a lower tier still going up: the next waits for it

        bool ordered = false;
        foreach (var b in walls)
        {
            if (b.Def.Tier != tier || b.Def.Upgrade is not { } to) continue;
            int sites = to.Facing != null ? 3 : 1;
            if (open + sites > StrengthenSites) break;
            if (Economy.CanUpgrade(b) != PlaceResult.Ok || !Spare(p, to.Cost)) continue;
            Issue(new UpgradeCommand(p, Array.Empty<int>(), b.Id, Stretch: false));
            open += sites;
            ordered = true;
        }
        return ordered;
    }

    /// <summary>True if the player has the cost in store with <see cref="StrengthenSpareWood"/> wood (and, if it takes stone, <see cref="StrengthenSpareStone"/> stone) left after.</summary>
    private bool Spare(int p, GoodAmount[] cost)
    {
        var stock = Economy.Stockpile(p);
        foreach (var c in cost)
        {
            int keep = Math.Max(c.Good == Good.Stone ? StrengthenSpareStone : 0, Economy.Reserve(p, c.Good));
            if (stock[(int)c.Good] < c.Amount + keep) return false;
        }
        return stock[(int)Good.Wood] >= Price(cost, Good.Wood) + Math.Max(StrengthenSpareWood, Economy.Reserve(p, Good.Wood));
    }

    private static int Price(GoodAmount[] cost, Good good)
    {
        int n = 0;
        foreach (var c in cost)
            if (c.Good == good) n += c.Amount;
        return n;
    }

    /// <summary>True if the building stands next to a column of the line (a facing beside the wall).</summary>
    private static bool NearLine(Building b, List<(int X, int Z)> line)
    {
        foreach (var (x, z) in line)
            if (Math.Abs(b.X - x) <= 1 && Math.Abs(b.Z - z) <= 1) return true;
        return false;
    }
}
