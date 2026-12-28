using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Gathering for the plan (issue #51, worker balance). An automatic worker picks what to gather only when it has nothing
/// to do, and one cutting a wood that never runs out always has something: a governor saving for a barracks short of
/// stone could wait for good while every worker of the town cut wood it had plenty of. So a governor that is saving up
/// (see <see cref="GovernorTask.Saving"/>) for a building short of a good its workers can gather (food, wood, stone,
/// iron ore, coal or gold) moves the town's gatherers over to it.
///
/// On each look while saving: when fewer than a third of the town's gatherers (at least <see cref="PlanGatherers"/>)
/// work that good, one more is moved, so the town shifts over a worker every look, not all at once. It is the
/// worker of the good with the most of the town's gatherers on it, the one nearest the hall among them: an automatic
/// worker gathering block by block (not at a quarry, a farm or a hunter's lodge) with empty hands, whose priority list
/// gathers what is needed and names no good of its own (a worker the player told to cut wood keeps cutting wood).
/// Food gatherers are left while the player has less than <see cref="PlanFoodSpare"/> food, and the last one always.
/// The worker goes to the nearest free quarry or mine that gives the good, else to the nearest block of it, as it
/// would have chosen itself. Left alone, as for calls to a site: workers the player holds, sent to work themselves,
/// taking cover or on their way to another town. Once the building is paid for they stay at the new good, and the
/// next shortfall moves them on again. The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Fewest of a town's gatherers a governor saving up wants on the good it is short of.</summary>
    public const int PlanGatherers = 2;
    /// <summary>Food the player keeps before a governor moves any food gatherer to another good.</summary>
    public const int PlanFoodSpare = 200;

    /// <summary>Workers governors moved to the good they were saving up for, so far. Bookkeeping: it decides nothing.</summary>
    public int PlanMoves { get; private set; }

    /// <summary>The governor of the hall, saving up for a building short of <paramref name="good"/>, moves a gatherer of its town over to it, if one is wanted there.</summary>
    private void GatherForPlan(int p, Building hall, Good good, int cx, int cz)
    {
        int want = GatherIndex(good);
        if (want < 0 || p >= _stats.Count) return;
        var s = _stats[p];
        var u = U;
        long r2 = 4L * GovernFar * GovernFar, tick = _sim.Tick;

        // The town's gatherers by good, and per good the one that may move nearest the hall.
        int kinds = Gatherable.Length, total = 0;
        Span<int> on = stackalloc int[kinds];
        Span<int> pick = stackalloc int[kinds];
        Span<long> pickD = stackalloc long[kinds];
        pick.Fill(-1);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || !IsWorker(i) || u.Illusion[i] != 0) continue;
            int k;
            if (u.Job[i] == UnitJob.Gather && Harvest.Yields(u.JobBlock[i], out var g)) k = GatherIndex(g);
            else if (u.Job[i] == UnitJob.Quarry && Buildings.Get(u.JobTarget[i]) is { } q && q.Def.Works.Length > 0) k = GatherIndex(q.Def.Works[0].Good);
            else continue;
            if (k < 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long d = hall.CentreDistance2(x, z);
            if (d > r2 || GoverningHall(p, x, z) != hall.Id) continue;
            total++;
            on[k]++;
            if (u.Job[i] != UnitJob.Gather || !u.Auto[i] || u.Held[i] || u.CarryAmount[i] > 0 || u.Called[i] > 0 || u.Rout[i] != 0
                || u.Aboard[i] != 0 || u.Order[i] != UnitOrder.Idle) continue;
            int id = u.Id[i];
            if (_braving.Contains(id) || _cover.ContainsKey(id) || _posting.ContainsKey(id) || !GathersAsNeeded(PrioritiesOf(i))) continue;
            if (pick[k] >= 0 && d >= pickD[k]) continue;
            pick[k] = i;
            pickD[k] = d;
        }
        if (on[want] >= Math.Max(PlanGatherers, (total + 2) / 3)) return;

        // From the good with the most gatherers on it that has one to spare.
        int from = -1;
        for (int k = 0; k < kinds; k++)
        {
            if (k == want || pick[k] < 0) continue;
            if (Gatherable[k].Good == Good.Food && (on[k] <= 1 || s.Stock[(int)Good.Food] < PlanFoodSpare)) continue;
            if (on[k] <= on[want] + 1) continue; // moving it would only leave that good shorter than this one
            if (from < 0 || on[k] > on[from]) from = k;
        }
        if (from < 0) return;
        int w = pick[from], me = u.Id[w];
        var ids = new[] { me };
        if (FreeQuarry(p, good, u.X[w].FloorToInt(), u.Z[w].FloorToInt(), tick) is { } quarry)
        {
            Issue(new WorkCommand(p, ids, quarry.Id));
            if (u.Job[w] != UnitJob.Quarry) return;
            _assigned[me] = new Assignment(tick, UnitJob.Quarry, quarry.Id, 0, 0, 0, BlockType.Air); // after the command, which forgets the last one
        }
        else
        {
            if (!FindGather(w, s, want, out int gx, out int gy, out int gz)) return;
            var block = World.Get(gx, gy, gz);
            Issue(new GatherCommand(p, ids, gx, gy, gz));
            if (u.Job[w] != UnitJob.Gather || u.JobX[w] != gx || u.JobZ[w] != gz) return;
            _assigned[me] = new Assignment(tick, UnitJob.Gather, 0, gx, gy, gz, block);
        }
        PlanMoves++;
        _dirty = true;
    }

    /// <summary>True if a worker with this list gathers what is needed and names no good of its own to gather.</summary>
    private static bool GathersAsNeeded(ulong list)
    {
        if (!WorkPriorities.Has(list, WorkKind.Needed)) return false;
        foreach (var kind in WorkPriorities.All)
            if (WorkPriorities.GoodOf(kind) != null && WorkPriorities.Has(list, kind)) return false;
        return true;
    }
}
