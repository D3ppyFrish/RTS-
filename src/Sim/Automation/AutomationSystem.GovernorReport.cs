using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>What a town governor is busy with, as its last look over the town found (see <see cref="GovernorReport"/>).</summary>
public enum GovernorTask
{
    /// <summary>Nothing wanted: the town has what its focus asks for.</summary>
    Watching,
    /// <summary>It placed a building, or one of the town's sites is still going up.</summary>
    Building,
    /// <summary>It wants a building but cannot pay for it yet (or only by spending what is kept in reserve).</summary>
    Saving,
    /// <summary>It is putting back a building the town lost (see AutomationSystem.Rebuild.cs).</summary>
    Rebuilding,
    /// <summary>It laid a side of the town's wall.</summary>
    Walling,
    /// <summary>It upgraded one of the town's buildings.</summary>
    Upgrading,
    /// <summary>It upgraded the town's wall.</summary>
    Strengthening,
    /// <summary>It laid a road.</summary>
    Paving,
    /// <summary>It is building one of the blueprints the player chose for it (see AutomationSystem.GovernorBlueprints.cs).</summary>
    Blueprint,
    /// <summary>
    /// The town cannot grow until the player does something only they can: research <see cref="GovernorReport.Tech"/>
    /// (farms need Farming while food is short; see AutomationSystem.GovernorFood.cs). <see cref="GovernorReport.Building"/>
    /// is what the tech opens.
    /// </summary>
    Waiting,
    /// <summary>
    /// Its workers are at its forester's lodge (<see cref="GovernorReport.Building"/>), planting the trees the town
    /// will cut, as the den in <see cref="GovernorReport.Den"/> keeps it from the woods (see AutomationSystem.GovernorWood.cs).
    /// </summary>
    Planting,
    /// <summary>
    /// The town is short of wood and the den in <see cref="GovernorReport.Den"/> keeps its workers from the woods, with
    /// no forester's lodge it can put up: only clearing the den helps.
    /// </summary>
    Blocked,
    /// <summary>
    /// The staffed town's hall cannot grow into its next tier (<see cref="GovernorReport.Building"/>): ground or a
    /// building is in the way beside it (issue #726), so the player has to clear it.
    /// </summary>
    Cramped,
}

/// <summary>
/// The governor's account of its last look over the town, for the town hall's panel (issue: town steward): what it is
/// doing, the building it concerns, and when saving up, the good it is short of, by how much, and whether that is only
/// because of the reserve the player keeps (see <see cref="ReserveCommand"/>). With the workers it has and wants.
/// Saving for a unit (the next worker) names it in <see cref="Unit"/> instead of a building; waiting on a tech names it
/// in <see cref="Tech"/>. A den that keeps the town's workers from the woods (see AutomationSystem.GovernorWood.cs) is in
/// <see cref="Den"/>, whatever the task.
/// Bookkeeping for the player to read: it decides nothing and is not part of the match's state.
/// </summary>
public readonly record struct GovernorReport(
    GovernorTask Task, BuildingDef? Building, Good Short, int Need, bool Reserved, int Workers, int WorkerTarget, long Tick, string? Blueprint = null,
    TechDef? Tech = null, UnitDef? Unit = null, Lair? Den = null);

public sealed partial class AutomationSystem
{
    // By hall id; only looked up, never walked, so its order cannot matter.
    private readonly Dictionary<int, GovernorReport> _reports = new();

    /// <summary>The governor's last report for the town hall, or null if it has no governor or has not looked yet.</summary>
    public GovernorReport? Report(int hall)
    {
        if (Buildings.Get(hall) is not { Governor: not GovernorFocus.None }) return null;
        return _reports.TryGetValue(hall, out var r) ? r : null;
    }

    /// <summary>Notes what the governor of the hall did on this look.</summary>
    private void Note(Building hall, Stats s, GovernorTask task, BuildingDef? def = null, string? blueprint = null,
        TechDef? tech = null, UnitDef? unit = null)
    {
        Good shortGood = default;
        int need = 0;
        bool reserved = false;
        if (task == GovernorTask.Saving && (def?.Cost ?? unit?.Cost) is { } cost) (shortGood, need, reserved) = Shortfall(hall.Owner, cost);
        _reports[hall.Id] = new GovernorReport(task, def, shortGood, need, reserved, s.Workers, WorkerTarget(hall.Governor), _sim.Tick, blueprint,
            tech, unit, DenBlockingWood(hall.Owner));
    }

    /// <summary>The first good of the cost the player is short of, keeping their reserve, how many more they need, and whether they have enough but for the reserve.</summary>
    private (Good Good, int Need, bool Reserved) Shortfall(int p, GoodAmount[] cost)
    {
        var stock = Economy.Stockpile(p);
        foreach (var c in cost)
        {
            int keep = Economy.Reserve(p, c.Good), have = stock[(int)c.Good];
            if (have < c.Amount + keep) return (c.Good, c.Amount + keep - have, have >= c.Amount);
        }
        return (default, 0, false);
    }

    /// <summary>The nearest site of the player's going up in the town of the hall at (cx, cz), or null.</summary>
    private BuildingDef? SiteGoingUp(int p, int cx, int cz)
    {
        long best = 4L * GovernFar * GovernFar;
        BuildingDef? def = null;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || b.State != BuildingState.Site) continue;
            long d = b.CentreDistance2(cx, cz);
            if (d <= best && (def == null || d < best)) { best = d; def = b.Def; }
        }
        return def;
    }

    /// <summary>The oldest ruin the hall's governor means to put back, or null.</summary>
    private Ruin? TownRuin(Building hall)
    {
        foreach (var r in _ruins)
            if (r.Owner == hall.Owner && (r.Hall == hall.Id || GoverningHall(r.Owner, r.X + r.Def.SizeX / 2, r.Z + r.Def.SizeZ / 2) == hall.Id))
                return r;
        return null;
    }
}
