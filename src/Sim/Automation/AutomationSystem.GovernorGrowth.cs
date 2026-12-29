using System;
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
///   while it holds less than <see cref="QuarryStone"/>.
/// - **The tech for it**: the next tier of the town hall that waits on a tech (Masonry, for the castle keep) is the
///   last thing a governor's research advice names (see <see cref="Recommend"/>), so a governor that may research gets it.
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
            if (GatherIndex(c.Good) < 0 && s.Stock[(int)c.Good] < c.Amount + Economy.Reserve(p, c.Good)) return (null, null);
        return (b, to);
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
        if (UpgradeGoal(p, hall, s, cx, cz) is not ({ } b, { } to)) return false;
        if (Economy.CanAffordKeeping(p, to.Cost))
        {
            Issue(new UpgradeCommand(p, Array.Empty<int>(), b.Id, Stretch: false));
            Refresh();
            Note(hall, s, GovernorTask.Upgrading, to);
            return true;
        }
        Note(hall, s, GovernorTask.Saving, to);
        if (Shortfall(p, to.Cost) is { Need: > 0 } shortOf) GatherForPlan(p, hall, shortOf.Good, cx, cz);
        return true;
    }

    /// <summary>The next tier of the player's main town hall, if it waits on a tech the player lacks; else null.</summary>
    private BuildingDef? LockedHallTier(int p) =>
        Economy.TownHall(p) is { Active: true, Def.Upgrade: { } to } && !Economy.Unlocked(p, to) ? to : null;
}
