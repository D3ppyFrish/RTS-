using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Queued orders (Shift+right click, issue #378): each unit keeps a list of orders to carry out one after the
/// other, so a player can plan a route or a chain of attacks once. A unit starts its next order when it has
/// finished the one before: it has arrived, or what it attacked is gone. Any other order the unit is given
/// (a plain move, stop, a job, a patrol, joining an army) clears its queue. Queues are kept by unit id in a
/// sorted map, so they are walked in the same order on every machine.
/// </summary>
public sealed class OrderQueueSystem
{
    /// <summary>One order waiting in a unit's queue. Batch is the <see cref="QueueOrderCommand"/> it came from, Crowd how many units it was given to.</summary>
    public readonly record struct QueuedOrder(QueuedOrderKind Kind, int X, int Z, int Y, int Target, int Batch, int Crowd);

    private readonly Simulation _sim;
    private readonly SortedDictionary<int, List<QueuedOrder>> _queues = new();
    private readonly List<int> _scratch = new();
    private int _nextBatch = 1;

    internal OrderQueueSystem(Simulation sim) => _sim = sim;

    private UnitStore U => _sim.Units;

    /// <summary>The orders waiting in unit <paramref name="id"/>'s queue, first first (empty if none).</summary>
    public IReadOnlyList<QueuedOrder> Of(int id) =>
        _queues.TryGetValue(id, out var q) ? q : (IReadOnlyList<QueuedOrder>)System.Array.Empty<QueuedOrder>();

    /// <summary>How many units have orders waiting.</summary>
    public int Count => _queues.Count;

    /// <summary>
    /// Queues the order for each of the command's units. Those with nothing waiting and nothing to finish start
    /// it at once, together, as one ordinary order.
    /// </summary>
    internal void Apply(QueueOrderCommand c)
    {
        if (c.Kind is QueuedOrderKind.Move or QueuedOrderKind.AttackMove
            && (c.X < 0 || c.Z < 0 || c.X >= _sim.World.SizeX || c.Z >= _sim.World.SizeZ)) return;
        var units = _sim.OwnedUnits(c);
        units.RemoveAll(i => _sim.Content.Units[U.Def[i]].IsBoat); // ships sail on plain orders only
        if (units.Count == 0) return;
        var order = new QueuedOrder(c.Kind, c.X, c.Z, c.Y, c.Target, _nextBatch++, units.Count);
        var now = new List<int>();
        foreach (int i in units)
        {
            int id = U.Id[i];
            if (!_queues.ContainsKey(id) && !Busy(i)) now.Add(id);
            else
            {
                if (!_queues.TryGetValue(id, out var q)) _queues[id] = q = new List<QueuedOrder>();
                q.Add(order);
            }
        }
        if (now.Count > 0) Start(c.PlayerId, now, order);
    }

    /// <summary>
    /// Every order but a queued one, and those that only change how a unit fights or what it is (stance, shield
    /// wall, a spell of its own, evolving, automation), clears the queues of the units it is given to.
    /// </summary>
    internal void Note(UnitsCommand c)
    {
        if (c is QueueOrderCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand
            or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand
            or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand or EvolveCommand or MoltCommand or BloomCommand) return;
        if (_queues.Count == 0) return;
        foreach (int id in c.Units)
        {
            int i = U.IndexOf(id);
            if (i >= 0 && U.Owner[i] == c.PlayerId) _queues.Remove(id);
        }
    }

    /// <summary>
    /// Once a tick, before automation: every unit done with what it was doing starts the next order in its queue.
    /// Units that start the same queued order on the same tick start it together.
    /// </summary>
    internal void Step()
    {
        if (_queues.Count == 0) return;
        _scratch.Clear();
        _scratch.AddRange(_queues.Keys);
        // Batches popped this tick, in the order of their numbers, each with its owner, order and units.
        SortedDictionary<int, (int Owner, QueuedOrder Order, List<int> Ids)>? popped = null;
        foreach (int id in _scratch)
        {
            int i = U.IndexOf(id);
            if (i < 0)
            {
                _queues.Remove(id); // dead or gone
                continue;
            }
            if (!Free(i) || Busy(i)) continue;
            var q = _queues[id];
            var order = q[0];
            q.RemoveAt(0);
            if (q.Count == 0) _queues.Remove(id);
            popped ??= new();
            if (!popped.TryGetValue(order.Batch, out var batch))
                popped[order.Batch] = batch = (U.Owner[i], order, new List<int>());
            batch.Ids.Add(id);
        }
        if (popped == null) return;
        foreach (var (owner, order, ids) in popped.Values) Start(owner, ids, order);
    }

    /// <summary>
    /// Unit i is still carrying out a player's order: walking somewhere on a plain move, or on an attack or an
    /// attack-move. Endless orders (patrol, guard, explore, patrolling an area) and jobs never finish, so they do
    /// not count: a queued order takes over from them.
    /// </summary>
    private bool Busy(int i)
    {
        if (U.Job[i] != UnitJob.None) return false;
        if (U.Combat[i] is CombatOrder.Patrol or CombatOrder.Guard or CombatOrder.Explore or CombatOrder.PatrolArea) return false;
        return U.Order[i] == UnitOrder.Move || U.Combat[i] is CombatOrder.Attack or CombatOrder.AttackMove;
    }

    /// <summary>Unit i can take orders now (not broken and running, aboard a ship, penned, held by a town...).</summary>
    private bool Free(int i) => U.Rout[i] == 0 && !U.Subdued[i] && U.Town[i] == 0 && U.Aboard[i] == 0 && U.Penned[i] == 0 && U.RunStage[i] == 0;

    private void Start(int owner, List<int> ids, QueuedOrder o)
    {
        var units = ids.ToArray();
        UnitsCommand c = o.Kind switch
        {
            QueuedOrderKind.Move => new MoveCommand(owner, units, o.X, o.Z, o.Y),
            QueuedOrderKind.AttackMove => new AttackMoveCommand(owner, units, o.X, o.Z, o.Y),
            QueuedOrderKind.Attack => new AttackCommand(owner, units, o.Target),
            _ => new AttackBuildingCommand(owner, units, o.Target),
        };
        _sim.IssueQueued(c, o.Crowd);
    }

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(_nextBatch);
        foreach (var (id, q) in _queues)
        {
            Mix(id);
            Mix(q.Count);
            foreach (var o in q)
            {
                Mix((int)o.Kind); Mix(o.X); Mix(o.Z); Mix(o.Y); Mix(o.Target); Mix(o.Batch); Mix(o.Crowd);
            }
        }
        return h;
    }
}
