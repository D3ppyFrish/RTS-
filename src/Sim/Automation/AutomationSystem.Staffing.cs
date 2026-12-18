using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Staffing the empire's towns: a player who governs more than one town has their workers shared out between them, so
/// a town founded far from home is worked by its own people instead of waiting for its hall to train them one by one.
///
/// Each governed town (a finished town hall with a governor, and what is within <see cref="GovernFar"/> columns of it,
/// as on the empire panel: see <see cref="Towns"/>) wants its focus's <see cref="WorkerTarget"/> workers. A town is
/// <em>short</em> by its target less the workers in it (a worker on its way to a town counts for that town).
///
/// <list type="bullet">
/// <item>Training: with two or more governed towns, the player's workers may grow to the sum of their targets, and each
/// governed hall trains only while its own town is short (counting the workers queued there). With one governed town
/// nothing changes: its hall trains up to its target, as before.</item>
/// <item>Sending: every <see cref="StaffTicks"/> the town short by the most (not one with danger by its hall, nor one
/// workers lately failed to reach) takes workers from the town short by the least, while the two differ by at least
/// <see cref="StaffGap"/>: half the difference, at most <see cref="StaffMoves"/> at a time. Only automatic workers
/// that gather or have nothing to do go (not builders, farmers, haulers or those on supply duty, nor ones held,
/// taking cover, called to arms or sent to work by the player), nearest the town that wants them first. Each
/// walks to the town's hall and, once within <see cref="GovernRadius"/> columns of it, looks for work there on its
/// own like any automatic worker, so it works the ground of its new town.</item>
/// <item>A worker that stops short of the town (it found no way there) or is still walking after
/// <see cref="PostTicks"/> looks for work where it is, and no worker is sent to that town for
/// <see cref="StaffBlockTicks"/>. One that meets danger on the way (with take cover on) stops and takes cover. Any
/// order of the player's to it ends its walk, and so does the town's hall losing its governor.</item>
/// </list>
///
/// It acts only through the commands a player could give (a move to the hall, then making the worker automatic again),
/// so replays carry it. Who is on the way where is automation's own bookkeeping, like taking cover. The numbers are
/// first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Ticks between a player's looks at how their workers are shared between their governed towns.</summary>
    public const int StaffTicks = 10 * Tps;
    /// <summary>Most workers sent to a town at one look.</summary>
    public const int StaffMoves = 4;
    /// <summary>Least difference between two towns' shortfalls for workers to be sent from one to the other.</summary>
    public const int StaffGap = 2;
    /// <summary>Longest a worker walks to its new town before it looks for work where it is.</summary>
    public const int PostTicks = 3 * 60 * Tps;
    /// <summary>Ticks no worker is sent to a town after one failed to get there.</summary>
    public const int StaffBlockTicks = 5 * 60 * Tps;

    /// <summary>A worker on its way to another town: the town's hall, and since when.</summary>
    private readonly record struct Posting(int Hall, long Since);

    // By worker id.
    private readonly Dictionary<int, Posting> _posting = new();
    // By hall id: no worker is sent to that town until the tick.
    private readonly Dictionary<int, long> _staffBlocked = new();

    /// <summary>True if the worker (by id) is on its way to work in another town; that town's hall id is in <paramref name="hall"/>.</summary>
    public bool OnWayToTown(int id, out int hall)
    {
        hall = _posting.TryGetValue(id, out var p) ? p.Hall : 0;
        return hall != 0;
    }

    /// <summary>The player's finished town halls, in id order.</summary>
    private List<Building> Halls(int p)
    {
        var halls = new List<Building>();
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == BuildingKind.TownHall && b.Active) halls.Add(b);
        halls.Sort((a, b) => a.Id.CompareTo(b.Id));
        return halls;
    }

    /// <summary>How many of the player's governed finished town halls there are.</summary>
    private int GovernedTowns(int p)
    {
        int n = 0;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == BuildingKind.TownHall && b.Active && b.Governor != GovernorFocus.None) n++;
        return n;
    }

    /// <summary>The player's workers in each of <paramref name="halls"/>' towns; one on its way to a town counts for that town.</summary>
    private int[] WorkersByTown(int p, List<Building> halls)
    {
        var count = new int[halls.Count];
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Illusion[i] != 0 || !IsWorker(i)) continue;
            int k = _posting.TryGetValue(u.Id[i], out var post) ? halls.FindIndex(h => h.Id == post.Hall) : -1;
            if (k < 0) k = TownOf(halls, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            if (k >= 0) count[k]++;
        }
        return count;
    }

    /// <summary>Workers queued at building b.</summary>
    private int WorkersQueuedAt(Building b)
    {
        int n = 0;
        foreach (int q in b.Queue)
            if (_sim.Content.Units[q].Role == UnitRole.Worker) n++;
        return n;
    }

    /// <summary>
    /// True if a governed hall should train a worker now (see above): with one governed town, while the player has fewer
    /// workers than its focus wants; with more, while they have fewer than all their governed towns want together and
    /// this hall's own town is short.
    /// </summary>
    private bool WantsWorker(Building hall, Stats s)
    {
        int p = hall.Owner;
        int have = s.Workers + WorkersQueued(p);
        if (GovernedTowns(p) <= 1) return have < WorkerTarget(hall.Governor);
        var halls = Halls(p);
        int target = 0;
        foreach (var h in halls) target += WorkerTarget(h.Governor);
        if (have >= target) return false;
        int k = halls.IndexOf(hall);
        return k >= 0 && WorkersByTown(p, halls)[k] + WorkersQueuedAt(hall) < WorkerTarget(hall.Governor);
    }

    /// <summary>Each player's look at their towns' workers, every <see cref="StaffTicks"/>.</summary>
    private void StepStaffing()
    {
        long tick = _sim.Tick;
        for (int p = 0; p < Economy.PlayerCount; p++)
            if ((tick + p * 13) % StaffTicks == 0 && GovernedTowns(p) >= 2) Staff(p, tick);
    }

    /// <summary>Sends workers from the player's governed town short by the least to the one short by the most (see above).</summary>
    private void Staff(int p, long tick)
    {
        var halls = Halls(p);
        var count = WorkersByTown(p, halls);
        int dst = -1, src = -1;
        long dstShort = 0, srcShort = 0;
        for (int k = 0; k < halls.Count; k++)
        {
            var h = halls[k];
            if (h.Governor == GovernorFocus.None) continue;
            long shortBy = WorkerTarget(h.Governor) - count[k];
            if (src < 0 || shortBy < srcShort) (src, srcShort) = (k, shortBy);
            bool blocked = _staffBlocked.TryGetValue(h.Id, out long until) && tick < until;
            if (blocked || Unsafe(p, h)) continue;
            if (dst < 0 || shortBy > dstShort) (dst, dstShort) = (k, shortBy);
        }
        if (dst < 0 || src < 0 || dst == src || dstShort - srcShort < StaffGap) return;
        int moves = (int)Math.Min(StaffMoves, (dstShort - srcShort) / 2);
        var to = halls[dst];
        if (!Economy.AccessSpot(to, out int sx, out int sz, out int sy)) return;

        // Its idle and gathering automatic workers that are free to go, nearest the town that wants them first.
        var u = U;
        var free = new List<(long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || !u.Auto[i] || u.Held[i] || !IsWorker(i) || u.Illusion[i] != 0 || u.Aboard[i] != 0
                || u.Called[i] > 0 || u.Rout[i] != 0 || u.Hp[i] <= 0) continue;
            int id = u.Id[i];
            if (_posting.ContainsKey(id) || _cover.ContainsKey(id) || _braving.Contains(id)) continue;
            if (u.Job[i] is not (UnitJob.None or UnitJob.Gather or UnitJob.Quarry) || u.Order[i] != UnitOrder.Idle) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (TownOf(halls, x, z) != src) continue;
            free.Add((to.CentreDistance2(x, z), id));
        }
        if (free.Count == 0) return;
        free.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Id.CompareTo(b.Id));
        var ids = new int[Math.Min(moves, free.Count)];
        for (int k = 0; k < ids.Length; k++) ids[k] = free[k].Id;
        Issue(new MoveCommand(p, ids, sx, sz, sy));
        // After the move, whose note forgets any posting.
        foreach (int id in ids) _posting[id] = new Posting(to.Id, tick);
    }

    /// <summary>
    /// Worker i's turn while it may be on its way to another town: once there (or stopped short, or out of time, or in
    /// danger) it is handed back to automation. True while it is still on its way (and so looks for no work this turn).
    /// </summary>
    private bool StepPosting(int i, long tick)
    {
        var u = U;
        int id = u.Id[i];
        if (!_posting.TryGetValue(id, out var post)) return false;
        int owner = u.Owner[i];
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt();
        var hall = Buildings.Get(post.Hall);
        bool gone = hall == null || hall.Owner != owner || !hall.Active || hall.Governor == GovernorFocus.None;
        if (!gone)
        {
            int cx = hall!.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
            bool there = InSettlement(x, z, cx, cz);
            bool late = tick - post.Since >= PostTicks;
            bool stopped = u.Order[i] != UnitOrder.Move;
            if (!there && !late && !stopped && !Unsafe(owner, x, y, z)) return true;
            // It could not get there: nobody is sent to that town for a while.
            if (!there && (late || stopped) && !Unsafe(owner, x, y, z)) _staffBlocked[hall.Id] = tick + StaffBlockTicks;
        }
        _posting.Remove(id);
        if (u.Order[i] == UnitOrder.Move) Issue(new StopCommand(owner, new[] { id }));
        // Handed back to automation the way a player would, so a replay of the commands ends the same.
        Issue(new AutomateCommand(owner, new[] { id }, true));
        return false;
    }
}
