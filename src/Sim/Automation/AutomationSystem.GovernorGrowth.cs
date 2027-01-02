using System;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// The town's next step (issue #51, build order). Playtesting a governed automatic start showed the order of the first
/// buildings was sound (houses, farms, a storehouse, more houses and farms as the town filled up) but that a town stopped
/// at its focus's worker target: by minute 9 it had its 30 workers and built nothing more for the rest of a 25-minute
/// match, its wood piling up to 2,000 and its stone stuck at 44. Upgrades were paid for out of spare goods only, the
/// great hall needs 150 stone, and a quarry was wanted only under 40 stone, so nobody ever dug any. So:
///
/// - **Saving for the next upgrade**: once the town is staffed (its hall wants no more workers, or it has no room for
///   them) and nothing else is wanted, the governor takes the town's next upgrade (the first wanted in the focus's
///   order: see <see cref="UpgradeOrder"/>; under Growth the hall first) as its goal. It upgrades as soon as the player
///   can pay keeping their reserves; until then its report says "Saving for great hall: 106 more stone" and its
///   gatherers are moved over to the good it is short of, as for a building. Only upgrades whose goods the town's
///   workers can gather themselves (or the player already holds) are saved for, so it never waits on cut stone it
///   cannot make. It is no saving for a building: soldiers still train meanwhile.
/// - **Stone for it**: a stone quarry is wanted while the town holds less stone than that upgrade takes, not only
///   while it holds less than <see cref="QuarryStone"/>. The first goes up before the town is staffed, once it has
///   <see cref="QuarryWorkers"/> workers and less stone than its hall's next tier takes (see <see cref="StoneAhead"/>),
///   and a second as soon as the first is built while the town saves (<see cref="SavingQuarries"/>), worked or not
///   (issue #51: playing twelve seeds, stone sat at 44 from minute 3 until the town was staffed near minute 9, and the
///   second quarry waited until the first had all three quarrymen, so most great halls went up between minutes 14 and 17).
/// - **The tech for it**: the next tier of the town hall that waits on a tech (Masonry, for the castle keep) is the
///   last thing a governor's research advice names (see <see cref="Recommend"/>), so a governor that may research gets it.
/// - **Iron for it** (found playtesting: a town with its great hall sat "Watching" for the rest of the match, its 30
///   workers piling up 5,000 food, because the castle keep takes 10 iron and nobody dug ore without a smelter, nor built
///   a smelter without ore): iron counts as a good the town can make once the player may build a smelter. While the
///   goal is short of iron the governor puts up a smelter if the town has none (see <see cref="WantsSmelterFor"/>), its
///   gatherers dig iron ore (a smelter makes ore worth gathering, see <see cref="Needs"/>), and the report says it is
///   saving for the goal. A smelter it cannot build yet is waited for: "Waiting for you to research Smelting".
/// - **Room for it** (issue #726: on seed 3 a hall stayed a town hall from minute 13 to 30, the report reading
///   "Watching", because one block of rubble from a road the enemy tore up lay beside it): rubble no longer keeps a
///   building from growing (it is cleared as the building grows over it), and a hall with no room to grow for any
///   other reason (a rise in the ground, a building beside it) says so: "No room to grow into a great hall".
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>True if the hall's governor wants no more workers for its town, or the player has no room for one.</summary>
    private bool Staffed(Building hall, Stats s) => !WantsWorker(hall, s) || !HasRoom(s);

    /// <summary>
    /// The upgrade the staffed town is working toward (see above), or (null, null): none while it wants workers, while
    /// another upgrade in the town is going up, or while it would take a good the town cannot gather and lacks.
    /// </summary>
    private (Building? B, BuildingDef? To) UpgradeGoal(int p, Building hall, Stats s, int cx, int cz)
    {
        if (!Staffed(hall, s) || UpgradeGoingUp(p, cx, cz)) return (null, null);
        var (b, to) = NextUpgrade(p, hall, s, hall.Governor, hall.GovernorMode, cx, cz, spareOnly: false);
        if (b == null || to == null) return (null, null);
        foreach (var c in to.Cost)
            if (GatherIndex(c.Good) < 0 && !(c.Good == Good.Iron && Unlocked(p, BuildingKind.Smelter) != null)
                && s.Stock[(int)c.Good] < c.Amount + Economy.Reserve(p, c.Good)) return (null, null);
        return (b, to);
    }

    /// <summary>
    /// True if the town's upgrade goal is short of iron and the town has no smelter of its own yet (built or going up):
    /// the governor then wants one (see <see cref="Wanted"/>).
    /// </summary>
    private bool WantsSmelterFor(int p, Building hall, Stats s, int cx, int cz)
    {
        if (HasNear(p, BuildingKind.Smelter, cx, cz, GovernFar)) return false;
        return UpgradeGoal(p, hall, s, cx, cz) is (_, { } to) && IronShort(p, s, to);
    }

    /// <summary>True if the player has less iron than the building takes, keeping their reserve.</summary>
    private bool IronShort(int p, Stats s, BuildingDef to)
    {
        foreach (var c in to.Cost)
            if (c.Good == Good.Iron && s.Stock[(int)Good.Iron] < c.Amount + Economy.Reserve(p, Good.Iron)) return true;
        return false;
    }

    /// <summary>Stone the town wants in store: what its upgrade goal takes, if it has one (for <see cref="WantsQuarry"/>).</summary>
    private int StoneWanted(int p, Building hall, Stats s, int cx, int cz)
    {
        if (UpgradeGoal(p, hall, s, cx, cz) is not (_, { } to)) return 0;
        int n = 0;
        foreach (var c in to.Cost)
            if (c.Good == Good.Stone) n += c.Amount + Economy.Reserve(p, Good.Stone);
        return n;
    }

    /// <summary>
    /// Stone the hall's next tier takes (with the reserve), if the player may build it: while the town is still filling
    /// up, its first quarry goes up for this, so stone is coming in by the time the town saves for the upgrade (issue #51).
    /// None while the hall is being upgraded: the goods just paid for it are not yet to be made up.
    /// </summary>
    private int StoneAhead(int p, Building hall)
    {
        if (hall.Upgrade != null || hall.Def.Upgrade is not { } next || !Economy.Unlocked(p, next)) return 0;
        int n = 0;
        foreach (var c in next.Cost)
            if (c.Good == Good.Stone) n += c.Amount + Economy.Reserve(p, Good.Stone);
        return n;
    }

    /// <summary>
    /// With nothing else to do, the staffed town works toward its next upgrade: orders it if the player can pay keeping
    /// their reserves, else notes that it is saving for it and moves a gatherer to the good it is short of; while an
    /// upgrade is going up it notes that. True if any of these.
    /// </summary>
    private bool GrowTown(int p, Building hall, Stats s, int cx, int cz)
    {
        // One going up already: the report says so, rather than "Watching".
        if (Staffed(hall, s) && UpgradeUnderway(p, cx, cz) is { Upgrade: { } growing })
        {
            Note(hall, s, GovernorTask.Upgrading, growing);
            return true;
        }
        if (UpgradeGoal(p, hall, s, cx, cz) is not ({ } b, { } to)) return WaitForSmelter(p, hall, s) || NoteCramped(p, hall, s, cx, cz);
        if (Economy.CanAffordKeeping(p, to.Cost))
        {
            Issue(new UpgradeCommand(p, Array.Empty<int>(), b.Id, Stretch: false));
            Refresh();
            Note(hall, s, GovernorTask.Upgrading, to);
            return true;
        }
        Note(hall, s, GovernorTask.Saving, to);
        // Iron is made of ore at the smelter: its gatherers dig the ore.
        if (Shortfall(p, to.Cost) is { Need: > 0 } shortOf) GatherForPlan(p, hall, shortOf.Good == Good.Iron ? Good.IronOre : shortOf.Good, cx, cz);
        return true;
    }

    /// <summary>
    /// When the staffed town's next upgrade takes iron the player lacks and they cannot build a smelter yet, notes that the
    /// town waits for the smelter's tech (rather than "Watching"). True if so.
    /// </summary>
    private bool WaitForSmelter(int p, Building hall, Stats s)
    {
        if (!Staffed(hall, s) || Unlocked(p, BuildingKind.Smelter) != null || Wants(p, BuildingKind.Smelter) is not { } smelter) return false;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        if (UpgradeGoingUp(p, cx, cz)) return false;
        var (b, to) = NextUpgrade(p, hall, s, hall.Governor, hall.GovernorMode, cx, cz, spareOnly: false);
        if (b == null || to == null || !IronShort(p, s, to)) return false;
        TechDef? tech = null;
        foreach (var want in smelter.Requires)
            if ((tech = FirstMissing(p, want)) != null) break;
        if (tech == null) return false;
        Note(hall, s, GovernorTask.Waiting, smelter, tech: tech);
        return true;
    }

    /// <summary>
    /// When the staffed town's hall has no room to grow into its next tier (ground or a building in the way beside it)
    /// and the town has nothing else to grow, notes that (rather than "Watching", issue #726). True if so.
    /// </summary>
    private bool NoteCramped(int p, Building hall, Stats s, int cx, int cz)
    {
        if (!Staffed(hall, s) || hall.Def.Upgrade is not { } next || !Economy.Unlocked(p, next) || UpgradeGoingUp(p, cx, cz)) return false;
        if (Economy.CanUpgrade(hall) != PlaceResult.Blocked) return false;
        Note(hall, s, GovernorTask.Cramped, next);
        return true;
    }

    /// <summary>The next tier of the player's main town hall, if it waits on a tech the player lacks; else null.</summary>
    private BuildingDef? LockedHallTier(int p) =>
        Economy.TownHall(p) is { Active: true, Def.Upgrade: { } to } && !Economy.Unlocked(p, to) ? to : null;
}
