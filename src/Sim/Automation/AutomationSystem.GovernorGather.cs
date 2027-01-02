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
/// worker gathering block by block (not at a quarry or a hunter's lodge) with empty hands, whose priority list
/// gathers what is needed and names no good of its own (a worker the player told to cut wood keeps cutting wood).
/// While the town holds <see cref="FarmPlenty"/> food or more its farmers count as food gatherers and one may be
/// moved too (issue #726: on seed 3, 24 of 30 workers farmed while 3,700 food sat in store and the great hall waited on
/// stone); with less, a farm keeps its farmers.
/// Food gatherers are left while the player has less than <see cref="PlanFoodSpare"/> food, and the last one always.
/// The worker goes to the nearest free quarry or mine that gives the good, else to the nearest block of it, as it
/// would have chosen itself. Left alone, as for calls to a site: workers the player holds, sent to work themselves,
/// taking cover or on their way to another town. Once the building is paid for they stay at the new good, and the
/// next shortfall moves them on again. The numbers are first guesses for playtesting.
///
/// Piled-up goods (issue #726): playing a spread of seeds, most governed towns held 4,000 to 8,000 food and up to 2,000
/// wood by minute 30 while stone, the good the next hall waited on, stayed short, because a farmer never leaves its farm
/// and a worker cutting an endless wood never looks again. So when the governor is not saving, on each look it moves one
/// gatherer off a good the town holds <see cref="Glut"/> or more of to the good most needed, while that good is under
/// <see cref="Plenty"/> (see <see cref="EaseGlut"/>). Farms take no new workers while the town holds
/// <see cref="FarmPlenty"/> food, so the farmers moved off stay off until the food runs down.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Fewest of a town's gatherers a governor saving up wants on the good it is short of.</summary>
    public const int PlanGatherers = 2;
    /// <summary>Food the player keeps before a governor moves any food gatherer to another good.</summary>
    public const int PlanFoodSpare = 200;

    /// <summary>A good a governed town holds this much of has gatherers moved off it to a good it is short of (see <see cref="EaseGlut"/>).</summary>
    public const int Glut = 4 * Plenty;

    /// <summary>Workers governors moved to another good, so far. Bookkeeping: it decides nothing.</summary>
    public int PlanMoves { get; private set; }
    /// <summary>Of those, workers moved off a good the town had piled up (see <see cref="EaseGlut"/>). Bookkeeping: it decides nothing.</summary>
    public int GlutMoves { get; private set; }

    /// <summary>
    /// The governor of the hall, saving up for a building short of <paramref name="good"/>, moves a gatherer of its town
    /// over to it, if one is wanted there: up to a third of the town's gatherers, or <paramref name="most"/> if given.
    /// </summary>
    private void GatherForPlan(int p, Building hall, Good good, int cx, int cz, int most = int.MaxValue)
    {
        int want = GatherIndex(good);
        if (want < 0 || p >= _stats.Count) return;
        var s = _stats[p];
        int kinds = Gatherable.Length;
        Span<int> on = stackalloc int[kinds];
        Span<int> pick = stackalloc int[kinds];
        int total = TownGatherers(p, hall, s, on, pick);
        if (on[want] >= Math.Min(most, Math.Max(PlanGatherers, (total + 2) / 3))) return;

        // From the good with the most gatherers on it that has one to spare.
        int from = -1;
        for (int k = 0; k < kinds; k++)
        {
            if (k == want || pick[k] < 0) continue;
            if (Gatherable[k].Good == Good.Food && (on[k] <= 1 || s.Stock[(int)Good.Food] < PlanFoodSpare)) continue;
            if (on[k] <= on[want] + 1) continue; // moving it would only leave that good shorter than this one
            if (from < 0 || on[k] > on[from]) from = k;
        }
        if (from >= 0) MoveGatherer(p, s, pick[from], want);
    }

    /// <summary>
    /// When the town holds <see cref="Glut"/> or more of a good its workers gather while another good it could use is
    /// under <see cref="Plenty"/>, the governor moves one gatherer of the piled-up good (the most piled up, the worker
    /// nearest the hall) to the good most needed (see <see cref="Needs"/>). True if it moved one.
    /// </summary>
    private bool EaseGlut(int p, Building hall)
    {
        if (p >= _stats.Count) return false;
        var s = _stats[p];
        int kinds = Gatherable.Length;
        Span<int> on = stackalloc int[kinds];
        Span<int> pick = stackalloc int[kinds];
        TownGatherers(p, hall, s, on, pick);
        int from = -1;
        for (int k = 0; k < kinds; k++)
        {
            if (pick[k] < 0 || s.Stock[(int)Gatherable[k].Good] < Glut) continue;
            if (from < 0 || s.Stock[(int)Gatherable[k].Good] > s.Stock[(int)Gatherable[from].Good]) from = k;
        }
        if (from < 0) return false;
        // The goods under Plenty, most needed first: the first with a free quarry or a block in reach takes the worker.
        Span<long> need = stackalloc long[kinds];
        Needs(s, -1, need);
        Span<bool> tried = stackalloc bool[kinds];
        while (true)
        {
            int want = -1;
            for (int k = 0; k < kinds; k++)
                if (!tried[k] && need[k] > 0 && s.Stock[(int)Gatherable[k].Good] < Plenty && (want < 0 || need[k] > need[want])) want = k;
            if (want < 0) return false;
            tried[want] = true;
            if (!MoveGatherer(p, s, pick[from], want)) continue;
            GlutMoves++;
            return true;
        }
    }

    /// <summary>
    /// The hall's town's gatherers by good (index in <see cref="Gatherable"/>) into <paramref name="on"/>, and per good
    /// the one that may be moved nearest the hall into <paramref name="pick"/> (-1 for none; see the summary above for
    /// which may). Farmers count, and may be moved, only while the town has food to spare. Returns how many there are.
    /// </summary>
    private int TownGatherers(int p, Building hall, Stats s, Span<int> on, Span<int> pick)
    {
        var u = U;
        long r2 = 4L * GovernFar * GovernFar;
        int kinds = Gatherable.Length, total = 0, food = GatherIndex(Good.Food);
        bool spare = FoodToSpare(p, s);
        Span<long> pickD = stackalloc long[kinds];
        on.Clear();
        pick.Fill(-1);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || !IsWorker(i) || u.Illusion[i] != 0) continue;
            int k;
            if (u.Job[i] == UnitJob.Gather && Harvest.Yields(u.JobBlock[i], out var g)) k = GatherIndex(g);
            else if (u.Job[i] == UnitJob.Quarry && Buildings.Get(u.JobTarget[i]) is { } q && q.Def.Works.Length > 0) k = GatherIndex(q.Def.Works[0].Good);
            else if (u.Job[i] == UnitJob.Farm && spare) k = food; // farmers count only while they may move
            else continue;
            if (k < 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long d = hall.CentreDistance2(x, z);
            if (d > r2 || GoverningHall(p, x, z) != hall.Id) continue;
            total++;
            on[k]++;
            // A farmer may move too while the town has food to spare (issue #726); else only one gathering block by block.
            if (u.Job[i] is not (UnitJob.Gather or UnitJob.Farm) || !u.Auto[i] || u.Held[i] || u.CarryAmount[i] > 0 || u.Called[i] > 0 || u.Rout[i] != 0
                || u.Aboard[i] != 0 || u.Order[i] != UnitOrder.Idle) continue;
            int id = u.Id[i];
            if (_braving.Contains(id) || _cover.ContainsKey(id) || _posting.ContainsKey(id) || !GathersAsNeeded(PrioritiesOf(i))) continue;
            if (pick[k] >= 0 && d >= pickD[k]) continue;
            pick[k] = i;
            pickD[k] = d;
        }
        return total;
    }

    /// <summary>
    /// Sends worker w to gather the good at index <paramref name="want"/>: to the nearest free quarry or mine that gives
    /// it, else to the nearest block of it, as it would have chosen itself. False if there is neither.
    /// </summary>
    private bool MoveGatherer(int p, Stats s, int w, int want)
    {
        var u = U;
        long tick = _sim.Tick;
        var good = Gatherable[want].Good;
        int me = u.Id[w];
        var ids = new[] { me };
        if (FreeQuarry(p, good, u.X[w].FloorToInt(), u.Z[w].FloorToInt(), tick) is { } quarry)
        {
            Issue(new WorkCommand(p, ids, quarry.Id));
            if (u.Job[w] != UnitJob.Quarry) return false;
            _assigned[me] = new Assignment(tick, UnitJob.Quarry, quarry.Id, 0, 0, 0, BlockType.Air); // after the command, which forgets the last one
        }
        else
        {
            if (!FindGather(w, s, want, out int gx, out int gy, out int gz)) return false;
            var block = World.Get(gx, gy, gz);
            Issue(new GatherCommand(p, ids, gx, gy, gz));
            if (u.Job[w] != UnitJob.Gather || u.JobX[w] != gx || u.JobZ[w] != gz) return false;
            _assigned[me] = new Assignment(tick, UnitJob.Gather, 0, gx, gy, gz, block);
        }
        PlanMoves++;
        _dirty = true;
        return true;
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
