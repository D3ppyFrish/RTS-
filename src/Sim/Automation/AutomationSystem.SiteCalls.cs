using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// A governed town's sites that nobody comes to. An automatic worker looks for work only when it has none, and one
/// gathering where trees or stone are plenty never runs out of it: a house laid while every worker gathers could
/// stand untouched for minutes, and for good in a town whose housing is full, which trains nobody new who would
/// build it. A governor lays one building at a time, so a governed town stopped growing there. So a governor also
/// sends a worker to the work it laid.
///
/// On each look of a governor (see <see cref="Govern"/>): when a site or an upgrade of the player's in its town wants a
/// builder and has none, none of the player's units is building anything, and none of their automatic workers that
/// build is idle (it would take the site at its next turn), the nearest of their automatic workers that is gathering
/// with empty hands goes to build it, if its priority list puts building before that gathering (see
/// <see cref="WorkPriorities.BuildsBefore"/>).
///
/// One worker, and only while nobody builds: a builder goes on from one site to the next by itself, so a wall laid
/// in forty stretches calls one worker, not forty, and the rest of the work is left to whoever comes free, as
/// before. Left at their work: workers the player holds, workers the player sent to their work themselves, who keep
/// at it until it is done (as for cover and staffing), and workers with a load, which would stay out of the stock
/// for as long as they built. Left alone too: a site workers gave up on for now (see <see cref="CheckLastJob"/>),
/// and one in danger with take cover on. A town with no governor is run by its player: its sites wait for a worker
/// to come free, as they did.
///
/// With nobody gathering, a worker at a farm or a quarry is called instead (found playtesting: a staffed town of 24
/// farmers and 6 at the quarry and carts ordered its castle keep, and the upgrade stood without a builder for good,
/// since a worker leaves a farm or a quarry only when called). A gatherer is still called first, so the farms and
/// quarries keep their workers while anyone gathers.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Workers governors called off their gathering to a site nobody was building, so far. Bookkeeping: it decides nothing.</summary>
    public int SiteCalls { get; private set; }

    /// <summary>The governor of the town round (cx, cz) sends a worker to a site there nobody is building, if there is one and a worker to send.</summary>
    private void CallBuilder(int p, int cx, int cz)
    {
        // Most looks no site or upgrade stands waiting in the town at all: that is found out before anything is counted.
        long tick = _sim.Tick, r2 = 4L * GovernFar * GovernFar;
        var all = Buildings.All;
        int first = -1;
        for (int k = 0; k < all.Count && first < 0; k++)
            if (all[k].Owner == p && all[k].WantsBuilders && !all[k].Planned && all[k].CentreDistance2(cx, cz) <= r2) first = k;
        if (first < 0) return;
        Refresh();
        if (p >= _stats.Count) return;
        var s = _stats[p];

        // The first that a worker would take if it were free (the oldest: buildings keep their order).
        Building? site = null;
        for (int k = first; k < all.Count && site == null; k++)
        {
            var b = all[k];
            if (b.Owner != p || !b.WantsBuilders || b.CentreDistance2(cx, cz) > r2 || _builders.GetValueOrDefault(b.Id) != 0) continue;
            if (Wants(b, s) == 0 && !Avoided(-(long)b.Id, tick) && !Unsafe(p, b)) site = b;
        }
        if (site == null) return;

        var u = U;
        int best = -1, other = -1;
        long bestD = long.MaxValue, otherD = long.MaxValue;
        for (int i = 0; i < u.Count; i++)
        {
            // The dead, the called to arms and those no order of the player's reaches (Simulation.OwnedUnits) are nobody's builders.
            if (u.Owner[i] != p || u.Hp[i] <= 0 || u.Rout[i] != 0 || u.Called[i] > 0 || u.Subdued[i] || u.Town[i] != 0 || u.Company[i] < 0
                || u.Aboard[i] != 0 || u.Penned[i] != 0 || u.RunStage[i] != 0) continue;
            if (u.Job[i] == UnitJob.Build) return; // someone is building: it comes on to this site by itself
            if (!u.Auto[i] || u.Held[i] || !IsWorker(i)) continue;
            ulong list = PrioritiesOf(i);
            if (Idle(i))
            {
                if (WorkPriorities.Has(list, WorkKind.Build)) return; // free: it takes the site at its next turn
                continue;
            }
            if (u.Job[i] is UnitJob.Farm or UnitJob.Quarry && u.CarryAmount[i] == 0 && !_braving.Contains(u.Id[i]))
            {
                // At a farm or a quarry: called only if nobody gathers (see above).
                var at = u.Job[i] == UnitJob.Farm ? WorkKind.Farm
                    : Buildings.Get(u.JobTarget[i]) is { Def.Works.Length: > 0 } q ? WorkPriorities.KindOf(q.Def.Works[0].Good) : WorkKind.Needed;
                if (!WorkPriorities.BuildsBefore(list, at)) continue;
                long od = site.CentreDistance2(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                if (od < otherD) (other, otherD) = (i, od);
                continue;
            }
            if (u.Job[i] != UnitJob.Gather || u.CarryAmount[i] > 0 || _braving.Contains(u.Id[i])) continue;
            var kind = Harvest.Yields(u.JobBlock[i], out var good) ? WorkPriorities.KindOf(good) : WorkKind.Needed;
            if (!WorkPriorities.BuildsBefore(list, kind)) continue;
            long d = site.CentreDistance2(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            if (d >= bestD) continue;
            best = i;
            bestD = d;
        }
        if (best < 0) best = other;
        if (best < 0) return;
        int id = u.Id[best];
        Issue(new WorkCommand(p, new[] { id }, site.Id));
        if (u.Job[best] != UnitJob.Build) return;
        _assigned[id] = new Assignment(tick, UnitJob.Build, site.Id, 0, 0, 0, BlockType.Air); // after the command, which forgets the last one
        SiteCalls++;
    }
}
