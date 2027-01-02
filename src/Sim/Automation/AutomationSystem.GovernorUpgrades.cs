using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// A governor upgrades its town's buildings (issue #445). The governor already leaves room for every building to
/// grow (see <see cref="LeavesRoomToGrow"/>); now it grows them too, so a governed town does not stay a village of
/// small houses with a plain hall until the player comes back to click each one:
///
/// - **When**: only once nothing else is wanted (no building waiting for goods, no wall still to lay), no site of
///   the player's in the town is going up, the player has <see cref="UpgradeWorkers"/> workers (or its housing is
///   full, so it could train no more: a town full in its homes zones would otherwise stall), and no other
///   building in the town (walls aside) is being upgraded: one upgrade at a time.
/// - **What**, in the focus's order (see <see cref="UpgradeOrder"/>), each while the town needs it:
///   the town hall (a great hall, a castle keep, then a citadel: always worth it); a house while fewer than
///   <see cref="UpgradeHouseHeadroom"/> places are free in the player's housing; a farm while every farm place is
///   worked and the town holds less than <see cref="FarmPlenty"/> food; a barracks under Army or Defence, or a Growth governor in On mode keeping its guard; a storehouse
///   (a warehouse cannot be captured or burned) under Defence, or once an enemy building is known; a smelter
///   while <see cref="UpgradeSmelterOre"/> iron ore waits in store. The building of a kind nearest the hall
///   goes first; one with no room to grow is passed over. A tier the player lacks the tech for waits, and so do
///   the top tiers (the citadel, the fortress) until there is cut stone to spare: a governor puts up no mason's yard.
/// - **Where**: in Zones mode the grown footprint must stay wholly in a zone of the building's kind (the hall
///   needs no zone); in any mode it never grows onto a keep-clear zone.
/// - **Spare goods only**, as for strengthening the wall (see <see cref="Spare"/>): it never saves up for an
///   upgrade, so houses, farms, soldiers and walls come first.
///
/// It gives the same <see cref="UpgradeCommand"/> a player would; the automatic workers build it.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Workers the player has before a governor upgrades buildings.</summary>
    public const int UpgradeWorkers = WallWorkers;
    /// <summary>A governor upgrades a house while fewer places than this are free in the player's housing.</summary>
    public const int UpgradeHouseHeadroom = 2 * HouseHeadroom;
    /// <summary>Iron ore in store before a governor upgrades a smelter to a foundry.</summary>
    public const int UpgradeSmelterOre = 2 * SmelterOre;

    /// <summary>The kinds of building a governor with that focus upgrades, in the order it looks at them.</summary>
    public static BuildingKind[] UpgradeOrder(GovernorFocus focus) => focus switch
    {
        GovernorFocus.Army => new[] { BuildingKind.Barracks, BuildingKind.TownHall, BuildingKind.House, BuildingKind.Farm, BuildingKind.Storehouse, BuildingKind.Smelter },
        GovernorFocus.Defence => new[] { BuildingKind.Storehouse, BuildingKind.Barracks, BuildingKind.TownHall, BuildingKind.House, BuildingKind.Farm, BuildingKind.Smelter },
        _ => new[] { BuildingKind.TownHall, BuildingKind.House, BuildingKind.Farm, BuildingKind.Smelter, BuildingKind.Storehouse, BuildingKind.Barracks },
    };

    /// <summary>Upgrades one building of the governor's town, the first wanted (see the summary above). True if it ordered one.</summary>
    private bool UpgradeTown(int p, Building hall, Stats s, GovernorFocus focus, GovernorMode mode, int cx, int cz)
    {
        // A town with no room left in its housing grows only by upgrading (no house fitted, or it would be going
        // up), so a full town does not wait for workers it cannot train.
        if (s.Workers < UpgradeWorkers && s.Population + s.Waiting < s.Housing) return false;
        if (UpgradeGoingUp(p, cx, cz)) return false; // one at a time
        if (NextUpgrade(p, hall, s, focus, mode, cx, cz, spareOnly: true) is not ({ } best, _)) return false;
        Issue(new UpgradeCommand(p, Array.Empty<int>(), best.Id, Stretch: false));
        return true;
    }

    /// <summary>True if a building in the town (walls aside) is being upgraded: one upgrade at a time.</summary>
    private bool UpgradeGoingUp(int p, int cx, int cz) => UpgradeUnderway(p, cx, cz) != null;

    /// <summary>The first building in the town (walls aside) being upgraded, or null.</summary>
    private Building? UpgradeUnderway(int p, int cx, int cz)
    {
        long r2 = 4L * GovernFar * GovernFar; // CentreDistance2 is in half-columns
        var all = Buildings.All;
        for (int k = 0; k < all.Count; k++)
        {
            var b = all[k];
            if (b.Owner == p && b.Upgrade != null && !b.Def.IsWall && b.CentreDistance2(cx, cz) <= r2) return b;
        }
        return null;
    }

    /// <summary>
    /// The town's next upgrade, the first wanted in the focus's order (see the summary above), and what it becomes;
    /// (null, null) if none. With <paramref name="spareOnly"/> only one paid for out of spare goods; without, one
    /// the player may build now or could once they have the goods (see AutomationSystem.GovernorGrowth.cs).
    /// </summary>
    private (Building? B, BuildingDef? To) NextUpgrade(int p, Building hall, Stats s, GovernorFocus focus, GovernorMode mode, int cx, int cz, bool spareOnly)
    {
        long r2 = 4L * GovernFar * GovernFar; // CentreDistance2 is in half-columns
        var all = Buildings.All;
        bool threat = NearestThreat(p, cx, cz) != null;
        foreach (var kind in UpgradeOrder(focus))
        {
            if (!UpgradeWanted(kind, s, focus, mode, threat)) continue;
            Building? best = null;
            BuildingDef? bestTo = null;
            long bestD = long.MaxValue;
            for (int k = 0; k < all.Count; k++)
            {
                var b = all[k];
                if (b.Owner != p || b.Def.Kind != kind || b.Def.Upgrade is not { } to || b.Def.IsWall) continue;
                if (kind == BuildingKind.TownHall && b != hall) continue; // each hall is its own governor's
                long d = b.CentreDistance2(cx, cz);
                if (d > r2 || d > bestD || d == bestD && best != null && b.Id > best.Id) continue;
                var can = Economy.CanUpgrade(b);
                if (spareOnly ? can != PlaceResult.Ok || !Spare(p, to.Cost) : can is not (PlaceResult.Ok or PlaceResult.CannotAfford)) continue;
                if (!GrowsWhereAllowed(p, b, to, mode)) continue;
                (best, bestTo, bestD) = (b, to, d);
            }
            if (best != null) return (best, bestTo);
        }
        return (null, null);
    }

    /// <summary>True if the town needs a building of that kind upgraded (see the summary above).</summary>
    private static bool UpgradeWanted(BuildingKind kind, Stats s, GovernorFocus focus, GovernorMode mode, bool threat) => kind switch
    {
        BuildingKind.TownHall => true,
        BuildingKind.House => s.Housing - (s.Population + s.Waiting) < UpgradeHouseHeadroom,
        BuildingKind.Farm => s.FarmSlots > 0 && s.FreeFarmSlots == 0 && s.Stock[(int)Good.Food] < FarmPlenty,
        BuildingKind.Barracks => focus is GovernorFocus.Army or GovernorFocus.Defence
            || focus == GovernorFocus.Growth && mode == GovernorMode.On && threat && s.Workers >= ThreatWorkers,
        BuildingKind.Storehouse => focus == GovernorFocus.Defence || threat,
        BuildingKind.Smelter => s.Stock[(int)Good.IronOre] >= UpgradeSmelterOre,
        _ => false,
    };

    /// <summary>
    /// True if the building may grow into <paramref name="to"/> where it stands under the governor's zones: never
    /// onto a keep-clear zone, and in Zones mode wholly inside a zone of its kind (a town hall needs none).
    /// </summary>
    private bool GrowsWhereAllowed(int p, Building b, BuildingDef to, GovernorMode mode)
    {
        var (x, z) = b.CornerOf(to);
        if (Economy.HasZone(p, ZoneKind.KeepClear) && OnKeepClear(p, to, x, z)) return false;
        if (mode != GovernorMode.Zones || b.Def.Kind == BuildingKind.TownHall) return true;
        return InZone(p, to, x, z, EconomySystem.ZoneFor(b.Def.Kind));
    }
}
