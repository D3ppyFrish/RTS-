using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Optional automation, for players who want it: workers that find their own jobs, training that repeats,
/// soldiers that walk home when they are hurt, and town governors (see <c>AutomationSystem.Governor.cs</c>). It runs on every machine right after the tick's
/// commands, and it acts only by giving the same commands a player can give, applied as if the player had
/// given them just then. So it never does anything a player could not do by hand.
///
/// An automatic worker (<see cref="UnitStore.Auto"/>) with nothing to do takes the most useful job near
/// it. It first drops off what it carries. Then it goes down its priority list (see <see cref="WorkPriorities"/>),
/// which by default is the standard order: it helps build a site that is short of builders, works a
/// farm that has room, or supplies a smelter that has no hauler and something to smelt. Failing those, it
/// gathers the good the player needs most (see <see cref="FindGather"/>). A worker the player moves, stops
/// or sends to fight is left alone (<see cref="UnitStore.Held"/>) until it is given a job or made automatic
/// again. A player who makes all their workers automatic (<see cref="AutomateAllCommand"/>) also has
/// automation put up a house near their town hall when housing holds back training, and a farm when food
/// runs short and every farm is fully worked.
///
/// A building on repeat (<see cref="Building.Repeat"/>) queues each unit it finishes again, as soon as the
/// player can pay for it and still have a minute's food for everyone. A soldier on the retreat stance that
/// is hit while hurt walks back to its nearest town hall (see <see cref="UnitStance"/>). A unit whose
/// player has chosen a form for its type (<see cref="AutoEvolveCommand"/>) evolves into it as soon as it can.
///
/// A job that fails quickly (the worker could not get to it) is not given to anyone for a while, and the
/// worker that failed keeps away from the ground around it, since the rest of a pit or ledge it could not
/// get to is most likely out of its reach too. A worker that fails again and again is most likely stuck
/// (at the bottom of a pit, say): it waits longer after each failure instead of switching between idle and
/// working.
///
/// Which worker looks for work when, and the places it gave up on, are automation's own bookkeeping: they
/// only decide which commands it gives, so they are not part of the state hash.
/// </summary>
public sealed partial class AutomationSystem
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>How far (columns) an automatic worker looks for the good it needs most.</summary>
    public const int SearchRadius = 40;
    /// <summary>
    /// How far (columns) it looks when there is nothing to gather within <see cref="SearchRadius"/>: once
    /// the ground near town is cleared it walks further out rather than standing idle.
    /// </summary>
    public const int FarSearchRadius = 128;
    /// <summary>How many levels above and below its feet it looks.</summary>
    public const int SearchHeight = 12;
    /// <summary>Ticks a worker that found nothing to gather waits before it looks again.</summary>
    public const int RetryTicks = 10 * Tps;
    /// <summary>
    /// A job automation gave that ends sooner than this with its work untouched has failed (the place could
    /// not be reached, say); automation then sends nobody there for <see cref="AvoidTicks"/>.
    /// </summary>
    public const int QuickFailTicks = 15 * Tps;
    public const int AvoidTicks = 60 * Tps;
    /// <summary>
    /// Columns (each way) around a block a worker could not get to that it keeps away from for
    /// <see cref="AvoidTicks"/>.
    /// </summary>
    public const int AvoidRadius = 8;
    /// <summary>Most places one worker keeps away from at a time; a new one replaces the oldest.</summary>
    public const int MaxAvoidedAreas = 4;
    /// <summary>Longest a worker that keeps failing waits before it looks for something to gather again.</summary>
    public const int MaxBackOffTicks = 60 * Tps;
    /// <summary>A good the player has this much of is gathered only when no other good is wanted.</summary>
    public const int Plenty = 500;
    /// <summary>Food below which automatic workers favour food four to one: a worker's price.</summary>
    public const int FoodLow = 30;
    /// <summary>Food below which automation (and the governor) puts up another farm when every farm is fully worked.</summary>
    public const int FoodShort = 100;
    /// <summary>
    /// Food a governed town holds before its farms want no more workers, its farms are not upgraded, and a governor
    /// saving up may move its farmers to the good it is short of (see AutomationSystem.GovernorGather.cs).
    /// </summary>
    public const int FarmPlenty = 2 * Plenty;
    /// <summary>Most automatic workers on supply duty at one storage building at a time.</summary>
    public const int SupplyWorkers = 2;
    /// <summary>Ticks between a player's checks for a house or farm to build.</summary>
    public const int PlanTicks = 2 * Tps;
    /// <summary>How far (columns from the middle of the town hall) automation looks for room to build.</summary>
    public const int PlanRadius = 24;
    /// <summary>Ticks automation waits after finding no room before it looks for room again.</summary>
    public const int PlanRetryTicks = 30 * Tps;
    /// <summary>Columns kept clear in front of a door.</summary>
    public const int DoorClearance = 3;
    private const int CleanupTicks = 60 * Tps;

    /// <summary>The goods automatic workers gather, the blocks they come from, and each one's share of the gatherers.</summary>
    private static readonly (Good Good, BlockType Block, int Share)[] Gatherable =
    {
        (Good.Food, BlockType.BerryBush, 3), (Good.Wood, BlockType.Wood, 3), (Good.Stone, BlockType.Stone, 2),
        (Good.IronOre, BlockType.IronOre, 1), (Good.Coal, BlockType.Coal, 1), (Good.Gold, BlockType.GoldOre, 1),
    };

    private readonly Simulation _sim;

    // Per player, recomputed when something may have changed: goods, people and work.
    private readonly List<Stats> _stats = new();
    private bool _dirty = true;
    // Workers at each building (by id) on a build, farm, haul, supply or quarry job.
    private readonly Dictionary<int, int> _working = new();
    // Builders at each building (its id): those building it, not farming or hauling there, for a building that wants builders.
    private readonly Dictionary<int, int> _builders = new();

    // Bookkeeping (not hashed): when each worker (by id) may look for work again, the last job automation
    // gave it, places nobody is sent to until a tick, and when each player may look for room again.
    private readonly Dictionary<int, long> _retry = new();
    private readonly Dictionary<int, Assignment> _assigned = new();
    private readonly Dictionary<long, long> _avoid = new();
    // Per worker (by id): its quick failures in a row, and the ground it keeps away from.
    private readonly Dictionary<int, Misses> _misses = new();
    private readonly List<long> _planRetry = new();
    private readonly List<Candidate> _ring = new();

    public AutomationSystem(Simulation sim)
    {
        _sim = sim;
    }

    /// <summary>When false automation gives no commands (tests replay what it gave with it off).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>When set, every command automation gives is added here with its tick (tests).</summary>
    public List<(long Tick, Command Command)>? Record { get; set; }

    private UnitStore U => _sim.Units;
    private BuildingStore Buildings => _sim.Buildings;
    private EconomySystem Economy => _sim.Economy;
    private VoxelWorld World => _sim.World;

    private sealed class Stats
    {
        public readonly int[] Stock = new int[Goods.Count];
        /// <summary>Workers gathering each good (farmers count for food).</summary>
        public readonly int[] Gatherers = new int[Goods.Count];
        public int Population, Workers, Housing;
        /// <summary>Units waiting to be trained: queued, or owed to a queue on repeat.</summary>
        public int Waiting;
        public int FarmSlots, FreeFarmSlots;
        public bool Smelter, HouseSite, FarmSite;
        /// <summary>The player holds a city-state town whose mercenaries cost gold: gold is worth digging.</summary>
        public bool WantsGold;

        public void Clear()
        {
            Array.Clear(Stock);
            Array.Clear(Gatherers);
            Population = Workers = Housing = Waiting = FarmSlots = FreeFarmSlots = 0;
            Smelter = HouseSite = FarmSite = WantsGold = false;
        }
    }

    /// <summary>A job automation gave a worker: when, and where its work was.</summary>
    private readonly record struct Assignment(long Tick, UnitJob Job, int Building, int X, int Y, int Z, BlockType Block);

    private readonly record struct Candidate(int Kind, long D2, int X, int Y, int Z);

    /// <summary>A worker's quick failures in a row, and the ground around them it keeps away from until a tick.</summary>
    private sealed class Misses
    {
        public int InARow;
        public readonly List<(int X, int Z, long Until)> Areas = new();
    }

    // --- The tick ----------------------------------------------------------------------------------

    /// <summary>Gives this tick's automatic commands. Called after the tick's own commands, before anything moves.</summary>
    public void Step()
    {
        if (!Enabled) return;
        long tick = _sim.Tick;
        _dirty = true;
        StepRetreats();

        // Automatic workers with nothing to do look for work once a second, spread over the ticks.
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (!u.Auto[i] || u.Aboard[i] != 0 || (tick + u.Id[i]) % Tps != 0) continue;
            if (StepCover(i, tick) || StepPosting(i, tick) || u.Held[i] || !Idle(i) || _sim.Monsters.Coaxes(u.Id[i])) continue; // winning a beast over (MonsterSystem.Befriend.cs) // taking cover (AutomationSystem.Cover.cs), on its way to another town (.Staffing.cs)
            _braving.Remove(u.Id[i]); // what the player sent it to do is done
            int id = u.Id[i];
            CheckLastJob(id, tick);
            var job = FindJob(i, out var assignment);
            if (job == null) continue;
            Issue(job);
            if (assignment is { } a) _assigned[id] = a; // after the command, which forgets the last one
        }

        // Repeating training, once a second per building.
        var all = Buildings.All;
        for (int k = 0; k < all.Count; k++)
        {
            var b = all[k];
            if (b.Repeat && b.Owed.Count > 0 && (tick + b.Id) % Tps == 0) StepRepeat(b);
        }

        // Houses and farms, for players whose workers are all automatic.
        for (int p = 0; p < Economy.PlayerCount; p++)
            if ((tick + p * 7) % PlanTicks == 0 && Economy.AutoWorkers(p) && !Governed(p)) Plan(p);
        StepGovernors();
        StepStaffing();
        StepAdvice();
        StepMarketOrders();

        StepEvolution();
        StepRebuild();
        StepAutoCast(); // casters casting their spells on their own (AutomationSystem.AutoCast.cs)
        StepHeroRelics(); // heroes fetching dropped relics near them (AutomationSystem.Relics.cs)

        if (tick % CleanupTicks == 0) Cleanup();
    }

    /// <summary>Applies a command now, as the player could have, and keeps it for <see cref="Record"/>.</summary>
    private void Issue(Command c)
    {
        Record?.Add((_sim.Tick, c));
        _issuing = true;
        try { _sim.Issue(c); }
        finally { _issuing = false; }
        _dirty = true;
    }

    private bool IsWorker(int i) => _sim.Content.Units[U.Def[i]].Role == UnitRole.Worker;

    /// <summary>True for a cart (role <see cref="UnitRole.Hauler"/>, not a pack pony), whose only work is supply duty.</summary>
    private bool IsCart(int i) => _sim.Content.Units[U.Def[i]].IsCart;

    /// <summary>True for a caravan (role <see cref="UnitRole.Trader"/>): automatic or not, held or not, like a worker.</summary>
    private bool IsCaravan(int i) => _sim.Content.Units[U.Def[i]].IsTrader;

    /// <summary>True for a cart or a pack pony (role <see cref="UnitRole.Hauler"/>): automatic or not, held or not, like a worker.</summary>
    private bool IsHauler(int i) => _sim.Content.Units[U.Def[i]].IsHauler;

    /// <summary>A cart's priority list: supply duty and nothing else.</summary>
    private static readonly ulong CartPriorities = WorkPriorities.Pack(WorkKind.Supply);

    /// <summary>True if the worker has no job, order or fight, and is not running away.</summary>
    private bool Idle(int i) =>
        U.Job[i] == UnitJob.None && U.Order[i] == UnitOrder.Idle && U.Combat[i] == CombatOrder.Auto && U.Rout[i] == 0;

    // --- Commands ----------------------------------------------------------------------------------

    /// <summary>Makes the command's workers automatic, or not; switching one on also lets go of it if the player held it.</summary>
    internal void Apply(AutomateCommand c)
    {
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!IsWorker(i) && !IsHauler(i) && !IsCaravan(i)) continue;
            U.Auto[i] = c.On;
            if (c.On) LetGo(i);
        }
    }

    /// <summary>Makes all the player's workers automatic, and those they train from now on, or none of them.</summary>
    internal void Apply(AutomateAllCommand c)
    {
        if (!Economy.HasPlayer(c.PlayerId)) return;
        Economy.Player(c.PlayerId).AutoWorkers = c.On;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != c.PlayerId || !IsWorker(i) && !IsCaravan(i)) continue;
            u.Auto[i] = c.On;
            if (c.On) LetGo(i);
        }
    }

    /// <summary>Sets the priority list of the command's workers (see <see cref="WorkPriorities"/>).</summary>
    internal void Apply(PriorityCommand c)
    {
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!IsWorker(i)) continue;
            U.Priorities[i] = c.List;
            _retry.Remove(U.Id[i]); // what it may look for has changed: it looks at its next turn
        }
    }

    /// <summary>Sets the player's default priority list; <see cref="WorkPriorities.UseDefault"/> puts back the standard one.</summary>
    internal void Apply(DefaultPriorityCommand c)
    {
        if (!Economy.HasPlayer(c.PlayerId)) return;
        Economy.Player(c.PlayerId).DefaultPriorities = c.List == WorkPriorities.UseDefault ? WorkPriorities.Standard : c.List;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == c.PlayerId && u.Priorities[i] == WorkPriorities.UseDefault) _retry.Remove(u.Id[i]);
    }

    /// <summary>The priority list worker i goes by: its own, or else its player's default.</summary>
    public ulong PrioritiesOf(int i)
    {
        ulong own = U.Priorities[i];
        if (own != WorkPriorities.UseDefault) return own;
        return DefaultPriorities(U.Owner[i]);
    }

    /// <summary>The player's default priority list (the standard one until they set theirs). Changes nothing.</summary>
    public ulong DefaultPriorities(int player) =>
        player >= 0 && player < Economy.PlayerCount ? Economy.Player(player).DefaultPriorities : WorkPriorities.Standard;

    /// <summary>The player hands the worker (back) to automation: it looks for work at its next turn.</summary>
    private void LetGo(int i)
    {
        U.Held[i] = false;
        _retry.Remove(U.Id[i]);
        _cover.Remove(U.Id[i]);
        _posting.Remove(U.Id[i]);
        if (_misses.TryGetValue(U.Id[i], out var m)) m.InARow = 0;
    }

    /// <summary>
    /// Notes a command the units were given (by the player or by automation): a move, stop, fight, raid or
    /// tunnel holds a worker where the player wants it; a job lets automation take it over again when the
    /// job is done. Either way the job automation last gave it is over, and did not fail.
    /// </summary>
    internal void Note(UnitsCommand c)
    {
        bool held;
        switch (c)
        {
            case MoveCommand or AttackMoveCommand or FormationMoveCommand or StopCommand or AttackCommand or AttackBuildingCommand
                or CaptureCommand or BurnCommand or SabotageCommand or ClimbCommand or CutRoadCommand or TunnelCommand or UndermineCommand or SearchRuinCommand:
                held = true;
                break;
            case GatherCommand or WorkCommand or BuildCommand or DigAreaCommand or WallCommand or BridgeCommand or RepairCommand
                or TradeCommand or MarketCommand:
                held = false;
                break;
            default:
                return;
        }
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!IsWorker(i) && !IsHauler(i) && !IsCaravan(i)) continue;
            U.Held[i] = held;
            _assigned.Remove(U.Id[i]);
            if (!_sheltering) _cover.Remove(U.Id[i]); // an order ends its cover
            if (!_issuing) _posting.Remove(U.Id[i]); // and its walk to another town
            // Sent to work by the player: it keeps at that work whatever danger comes, until it is done.
            if (!_issuing && !held) _braving.Add(U.Id[i]);
            else _braving.Remove(U.Id[i]);
            // Moved out of where it was stuck, maybe: it no longer waits longer and longer.
            if (held && _misses.TryGetValue(U.Id[i], out var m)) m.InARow = 0;
        }
    }

    // --- Worker jobs -------------------------------------------------------------------------------

    /// <summary>
    /// The job for idle worker i, as a command, or null if there is nothing for it to do. Also says where
    /// the work is, to notice if the job fails.
    /// </summary>
    private Command? FindJob(int i, out Assignment? assignment)
    {
        assignment = null;
        Refresh();
        var u = U;
        int owner = u.Owner[i];
        var s = _stats[owner];
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        var me = new[] { u.Id[i] };
        long tick = _sim.Tick;

        // A caravan's work is trade: the route takes care of anything it carries.
        if (IsCaravan(i)) return CaravanJob(i, me);

        // What it carries goes to storage first.
        if (u.CarryAmount[i] > 0)
        {
            var store = Economy.NearestStorage(owner, x, z);
            return store != null ? new WorkCommand(owner, me, store.Id) : null;
        }
        if (Economy.IsPony(i)) return PonyJob(i, me);

        // The nearest building of each kind that needs a worker: a site short of builders (rank 0), a farm
        // with room (1), a smelter with no hauler (2), storage short under its supply rules (3), an orchard with
        // baskets of fruit and nobody to carry them (4).
        Span<int> nearest = stackalloc int[5];
        Span<long> nearestD = stackalloc long[5];
        nearest.Fill(-1);
        var all = Buildings.All;
        for (int k = 0; k < all.Count; k++)
        {
            var b = all[k];
            if (b.Owner != owner || Avoided(-(long)b.Id, tick)) continue;
            int rank = Wants(b, s);
            if (rank >= 0 && Unsafe(owner, b)) continue; // no worker is sent into danger (take cover)
            if (rank < 0) continue;
            long d = b.CentreDistance2(x, z);
            if (nearest[rank] >= 0 && d >= nearestD[rank]) continue;
            nearest[rank] = k;
            nearestD[rank] = d;
        }

        // Down the worker's priority list: the first kind of work there is some of. Looking for something
        // to gather is slow, so a worker that found nothing waits a while to look again (but takes a
        // building's work as soon as there is some).
        int id = u.Id[i];
        bool mayGather = !_retry.TryGetValue(id, out long at) || tick >= at;
        bool looked = false;
        Span<long> need = stackalloc long[Gatherable.Length];
        foreach (var kind in WorkPriorities.Unpack(IsCart(i) ? CartPriorities : PrioritiesOf(i)))
        {
            int rank = kind switch { WorkKind.Build => 0, WorkKind.Farm => 1, WorkKind.Smelt => 2, WorkKind.Supply => 3, _ => -1 };
            // Carrying an orchard's fruit in is farm work, after the farms; and a cart's, after its supply duty.
            if (rank == 1 && (IsCart(i) || nearest[1] < 0) || rank == 3 && IsCart(i) && nearest[3] < 0) rank = 4;
            if (rank >= 0)
            {
                if (nearest[rank] < 0)
                {
                    // No site wants a builder: clearing a ruin's rubble so it can be rebuilt is building work too.
                    if (rank == 0 && ClearRuin(i, out assignment) is { } clear) return clear;
                    continue;
                }
                var best = all[nearest[rank]];
                var job = rank switch { 0 => UnitJob.Build, 1 => UnitJob.Farm, 2 or 4 => UnitJob.Haul, _ => UnitJob.Supply };
                // Building work on a building that stands is taking it down (marked for salvage), or repairing it.
                if (rank == 0 && best.Salvaging && !best.WantsBuilders)
                {
                    assignment = new Assignment(tick, UnitJob.Salvage, best.Id, 0, 0, 0, BlockType.Air);
                    return new SalvageCommand(owner, me, best.Id);
                }
                if (rank == 0 && !best.WantsBuilders)
                {
                    assignment = new Assignment(tick, UnitJob.Repair, best.Id, 0, 0, 0, BlockType.Air);
                    return new RepairCommand(owner, me, best.Id);
                }
                assignment = new Assignment(tick, job, best.Id, 0, 0, 0, BlockType.Air);
                return new WorkCommand(owner, me, best.Id);
            }
            int only = kind == WorkKind.Needed ? -1 : GatherIndex(WorkPriorities.GoodOf(kind)!.Value);
            // The good wanted most comes from a quarry or mine with a free place, if the player has one.
            int top = Needs(s, only, need);
            if (top >= 0 && FreeQuarry(owner, Gatherable[top].Good, x, z, tick) is { } quarry)
            {
                assignment = new Assignment(tick, UnitJob.Quarry, quarry.Id, 0, 0, 0, BlockType.Air);
                return new WorkCommand(owner, me, quarry.Id);
            }
            if (!mayGather) continue;
            looked = true;
            if (!FindGather(i, s, only, out int gx, out int gy, out int gz)) continue;
            _retry.Remove(id);
            assignment = new Assignment(tick, UnitJob.Gather, 0, gx, gy, gz, World.Get(gx, gy, gz));
            return new GatherCommand(owner, me, gx, gy, gz);
        }
        if (looked) _retry[id] = tick + RetryTicks;
        return null;
    }

    /// <summary>True if the player's town is governed and holds <see cref="FarmPlenty"/> food or more.</summary>
    private bool FoodToSpare(int p, Stats s) => s.Stock[(int)Good.Food] >= FarmPlenty && Governed(p);

    /// <summary>The index in <see cref="Gatherable"/> of a good.</summary>
    private static int GatherIndex(Good good)
    {
        for (int k = 0; k < Gatherable.Length; k++)
            if (Gatherable[k].Good == good) return k;
        return -1;
    }

    /// <summary>
    /// How much building b wants another worker: 0 for a site short of builders (or a damaged building its owner can
    /// repair, with fewer than <see cref="MaxRepairers"/> at it and no enemy near: see <see cref="EconomySystem.WantsRepair"/>), 1 for a farm with room,
    /// 2 for a smelter with no hauler and something to smelt or carry away (a shrine with crystal to channel, a workshop with something to work while what it makes is short), 3 for storage short under its
    /// supply rules with fewer than <see cref="SupplyWorkers"/> on supply duty, 4 for an orchard with baskets of fruit
    /// waiting and nobody carrying them; -1 if it wants none.
    /// </summary>
    private int Wants(Building b, Stats s)
    {
        if (b.Planned) return -1; // not started: the player starts it
        int working = _working.GetValueOrDefault(b.Id);
        // A bridge's deck is built from beside it: not before there is ground or deck to stand on there.
        // Only its builders count: a farm being upgraded has its farmers at it too, who never build it.
        if (b.WantsBuilders) return _builders.GetValueOrDefault(b.Id) < MaxBuilders(b.Upgrade ?? b.Def) && (!b.Def.IsBridge || Economy.BridgeAccess(b, out _, out _, out _)) ? 0 : -1;
        // A building its owner marked for salvage is building work: taking it down.
        if (b.Salvaging && b.Active) return working < MaxBuilders(b.Def) ? 0 : -1;
        // A damaged building its owner can repair, with nobody hostile near it, is building work too.
        if (b.Damaged && working < MaxRepairers && Economy.WantsRepair(b)) return 0;
        if (b.Def.Storage) return b.HasSupply && working < SupplyWorkers && Economy.WantsSupply(b) ? 3 : -1;
        // A governed town with food to spare sends no more workers to its farms (issue #726: 24 of 30 workers farmed
        // while the stores held 3,700 food and the hall waited on stone).
        if (b.Def.Kind == BuildingKind.Farm) return working < b.Def.WorkerSlots && !FoodToSpare(b.Owner, s) ? 1 : -1;
        if (b.Def.Kind == BuildingKind.Orchard) return working < b.Def.WorkerSlots && EconomySystem.Baskets(b) > 0 ? 4 : -1;
        if (b.Def.Kind == BuildingKind.Shrine)
            return working < b.Def.WorkerSlots && b.Stock[(int)Good.Crystal] + s.Stock[(int)Good.Crystal] > 0 ? 2 : -1;
        if (b.Def.Kind == BuildingKind.Workshop)
            return working < b.Def.WorkerSlots && (b.Stock[(int)b.Def.Makes] > 0 || b.Stock[(int)b.Def.Takes] > 0
                || s.Stock[(int)b.Def.Takes] > 0 && s.Stock[(int)b.Def.Makes] < b.Def.Keep) ? 2 : -1;
        if (b.Def.Kind != BuildingKind.Smelter || working >= b.Def.WorkerSlots) return -1;
        bool inputs = b.Stock[(int)Good.IronOre] + s.Stock[(int)Good.IronOre] >= EconomySystem.OrePerIngot
                      && b.Stock[(int)Good.Coal] + s.Stock[(int)Good.Coal] >= EconomySystem.CoalPerIngot;
        return inputs || b.Stock[(int)Good.Iron] > 0 ? 2 : -1;
    }

    /// <summary>Most automatic workers sent to repair a damaged building at once.</summary>
    public const int MaxRepairers = 2;

    /// <summary>Most automatic workers sent to build a site: one, and one more for each half minute of work.</summary>
    public static int MaxBuilders(BuildingDef def) => 1 + def.BuildTicks / (30 * Tps);

    /// <summary>
    /// Each good's need (see <see cref="FindGather"/>), by index in <see cref="Gatherable"/>, into
    /// <paramref name="need"/> (0 for a good not wanted), and the index of the most needed; -1 if none is.
    /// </summary>
    private static int Needs(Stats s, int only, Span<long> need)
    {
        int top = -1;
        need.Clear();
        for (int k = 0; k < Gatherable.Length; k++)
        {
            var (good, _, share) = Gatherable[k];
            if (only >= 0 ? k != only : good is Good.IronOre or Good.Coal && !s.Smelter || good == Good.Gold && !s.WantsGold) continue;
            long n = share * 1000L / (s.Gatherers[(int)good] + 1);
            if (good == Good.Food && s.Stock[(int)Good.Food] < FoodLow)
                n *= 4;
            if (s.Stock[(int)good] >= Plenty) n /= 16;
            need[k] = Math.Max(1, n);
            if (top < 0 || need[k] > need[top]) top = k;
        }
        return top;
    }

    /// <summary>
    /// The nearest of the player's finished quarries and mines to (x, z) that gives <paramref name="good"/> and has a
    /// free place, or null. Gathering a good such a building gives is done there rather than block by block: it
    /// never runs out. A hunter's lodge counts only while it has game to spare in reach (more than
    /// <see cref="EconomySystem.HerdKeep"/>).
    /// </summary>
    private Building? FreeQuarry(int owner, Good good, int x, int z, long tick)
    {
        Building? best = null;
        long bestD = 0;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != owner || !b.Def.IsQuarry || !b.Active || !b.Def.Gives(good)) continue;
            if (_working.GetValueOrDefault(b.Id) >= b.Def.WorkerSlots || Avoided(-(long)b.Id, tick) || Unsafe(owner, b)) continue;
            // A hunter's lodge with no game to spare in reach: a worker sent there would only stand and wait.
            if (b.Def.Hunts > 0 && Economy.GameInReach(b) <= EconomySystem.HerdKeep) continue;
            long d = b.CentreDistance2(x, z);
            if (best != null && d >= bestD) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>
    /// The block for worker i to gather, if any: of the goods the player could use, the one with the most
    /// need, at its nearest block within <see cref="SearchRadius"/> columns and <see cref="SearchHeight"/>
    /// levels that no other worker has claimed and that a worker can stand next to (for a tree, the base
    /// of its trunk). With <paramref name="only"/> (an index in <see cref="Gatherable"/>) it looks for that
    /// good alone, smelter or not; with -1, for all of them by need. A good's need is its share of the gatherers (food and wood 3, stone 2, iron ore and
    /// coal 1, those two only with a smelter; gold 1, only while the player holds a town whose mercenaries cost gold) over its gatherers plus one; four times that for food when
    /// the player has less than <see cref="FoodLow"/>, and a sixteenth for a good they have
    /// <see cref="Plenty"/> of. The search goes out ring by ring and stops once the most needed good is found.
    /// If there is nothing to gather within <see cref="SearchRadius"/> it goes on out to
    /// <see cref="FarSearchRadius"/>, and takes the first ring with anything in it.
    /// </summary>
    private bool FindGather(int i, Stats s, int only, out int fx, out int fy, out int fz)
    {
        fx = fy = fz = -1;
        var u = U;
        int ux = u.X[i].FloorToInt(), uy = u.Y[i], uz = u.Z[i].FloorToInt();
        int kinds = Gatherable.Length;
        Span<long> need = stackalloc long[kinds];
        int top = Needs(s, only, need);
        if (top < 0) return false;

        Span<bool> have = stackalloc bool[kinds];
        Span<int> hx = stackalloc int[kinds];
        Span<int> hy = stackalloc int[kinds];
        Span<int> hz = stackalloc int[kinds];
        int wanted = 0;
        for (int k = 0; k < kinds; k++)
            if (need[k] > 0) wanted++;
        var w = World;
        long tick = _sim.Tick;
        _misses.TryGetValue(u.Id[i], out var misses);
        var rings = Economy.NatureRings(u.Owner[i]); // the Fey leave their fairy rings' trees standing
        bool any = false;
        // Columns of chunks with none of the kinds still looked for are passed over (the kinds looked for only grow
        // fewer as the search goes out, so a column found to have none stays so). A shortcut only: the same is found.
        _columnCall++;
        for (int r = 0; r <= FarSearchRadius && !have[top] && wanted > 0 && !(any && r > SearchRadius); r++)
        {
            _ring.Clear();
            for (int dz = -r; dz <= r; dz++)
            {
                int cz = uz + dz;
                if (cz < 0 || cz >= w.SizeZ) continue;
                int step = dz == -r || dz == r ? 1 : 2 * r;
                for (int dx = -r; dx <= r; dx += step)
                {
                    int cx = ux + dx;
                    if (cx < 0 || cx >= w.SizeX) continue;
                    if (!ColumnHas(w, cx >> 4, cz >> 4, need, have)) continue;
                    for (int y = Math.Max(1, uy - SearchHeight); y <= Math.Min(w.SizeY - 1, uy + SearchHeight); y++)
                    {
                        var found = w.Get(cx, y, cz);
                        int k = KindTable[(byte)found];
                        if (k < 0 || need[k] == 0 || have[k]) continue;
                        // A buried block (no open side) is never sent to (see CanSend): passed over here, before the
                        // sort, as most stone and ore within reach is underground. A shortcut only: the same is found.
                        if (!Harvest.Exposed(w, cx, y, cz, GatherBlock(k, found))) continue;
                        _ring.Add(new Candidate(k, (long)dx * dx + (long)dz * dz + 2L * (y - uy) * (y - uy), cx, y, cz));
                    }
                }
            }
            if (_ring.Count == 0) continue;
            _ring.Sort((a, b) => a.D2 != b.D2 ? a.D2.CompareTo(b.D2) : a.Y != b.Y ? b.Y.CompareTo(a.Y)
                : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
            foreach (var c in _ring)
            {
                if (have[c.Kind] || KeptAway(misses, c.X, c.Z, tick) || !CanSend(c, ux, uy, uz, tick)) continue;
                if (Unsafe(u.Owner[i], c.X, c.Y, c.Z)) continue; // not into danger (take cover)
                if (DenOnWay(u.Owner[i], ux, uz, c.X, c.Z) is { } den) // nor past a den (AutomationSystem.Dens.cs)
                {
                    if (Gatherable[c.Kind].Good == Good.Wood) NoteDenWood(u.Owner[i], den); // AutomationSystem.GovernorWood.cs
                    continue;
                }
                if (rings.Count > 0 && Gatherable[c.Kind].Block == BlockType.Wood && EconomySystem.Spared(rings, c.X, c.Z)) continue;
                have[c.Kind] = true;
                if (Gatherable[c.Kind].Good == Good.Wood) _woodFound[u.Owner[i]] = tick;
                (hx[c.Kind], hy[c.Kind], hz[c.Kind]) = (c.X, c.Y, c.Z);
                any = true;
                wanted--;
            }
        }

        int pick = -1;
        for (int k = 0; k < kinds; k++)
            if (have[k] && (pick < 0 || need[k] > need[pick])) pick = k;
        if (pick < 0) return false;
        (fx, fy, fz) = (hx[pick], hy[pick], hz[pick]);
        return true;
    }

    // FindGather's column-of-chunks check: per column, the search it was last checked in and what it found.
    private int[]? _columnSeen;
    private bool[]? _columnHas;
    private int _columnCall;

    /// <summary>The block types that give each kind in <see cref="Gatherable"/> (see <see cref="KindOf"/>).</summary>
    private static readonly BlockType[][] GatherBlocks = BuildGatherBlocks();

    private static BlockType[][] BuildGatherBlocks()
    {
        var lists = new System.Collections.Generic.List<BlockType>[Gatherable.Length];
        for (int k = 0; k < lists.Length; k++) lists[k] = new();
        for (int b = 1; b < 256; b++)
            if (KindOf((BlockType)b) is int k and >= 0) lists[k].Add((BlockType)b);
        return Array.ConvertAll(lists, l => l.ToArray());
    }

    /// <summary>True if the column of chunks (ccx, ccz) holds a block of a kind still looked for in this search.</summary>
    private bool ColumnHas(VoxelWorld w, int ccx, int ccz, Span<long> need, Span<bool> have)
    {
        int c = ccz * w.ChunksX + ccx;
        if (_columnSeen == null || _columnSeen.Length != w.ChunksX * w.ChunksZ)
        {
            _columnSeen = new int[w.ChunksX * w.ChunksZ];
            _columnHas = new bool[_columnSeen.Length];
        }
        if (_columnSeen[c] == _columnCall) return _columnHas![c];
        bool has = false;
        for (int k = 0; k < GatherBlocks.Length && !has; k++)
        {
            if (need[k] == 0 || have[k]) continue;
            foreach (var b in GatherBlocks[k])
                if (w.CountInColumn(ccx, ccz, b) > 0) { has = true; break; }
        }
        _columnSeen[c] = _columnCall;
        _columnHas![c] = has;
        return has;
    }

    /// <summary><see cref="KindOf"/> of every block type, looked up: the search reads a million blocks or more far out.</summary>
    private static readonly sbyte[] KindTable = BuildKindTable();

    private static sbyte[] BuildKindTable()
    {
        var table = new sbyte[256];
        for (int b = 0; b < 256; b++) table[b] = (sbyte)KindOf((BlockType)b);
        return table;
    }

    /// <summary>The index in <see cref="Gatherable"/> of the good a block gives, or -1.</summary>
    private static int KindOf(BlockType b)
    {
        if (BlockInfo.IsTrunk(b)) b = BlockType.Wood; // every tree is cut for wood
        if (b == BlockType.CharredWood) b = BlockType.Coal; // a forest fire's charred stumps are dug for charcoal
        for (int k = 0; k < Gatherable.Length; k++)
            if (Gatherable[k].Block == b) return k;
        return -1;
    }

    /// <summary>The block a worker gathers kind k from at a block of type found: the kind's own, or a charred stump, dug from beside or on top.</summary>
    private static BlockType GatherBlock(int k, BlockType found) => found == BlockType.CharredWood ? BlockType.CharredWood : Gatherable[k].Block;

    /// <summary>
    /// True if a worker at (ux, uy, uz) can be sent to gather candidate c: the base of a trunk if it is a
    /// tree, open to the air, not under a building, not claimed or given up on, and with somewhere to stand
    /// (for stone, ore and coal: beside it, somewhere it can walk out of again once the block is dug; a charred stump,
    /// which stands on the ground, from beside it or on top).
    /// </summary>
    private bool CanSend(Candidate c, int ux, int uy, int uz, long tick)
    {
        var w = World;
        var block = GatherBlock(c.Kind, w.Get(c.X, c.Y, c.Z));
        if (BlockInfo.IsTrunk(block) && BlockInfo.IsTrunk(w.Get(c.X, c.Y - 1, c.Z))) return false;
        if (!Harvest.Exposed(w, c.X, c.Y, c.Z, block) || Buildings.AtColumn(c.X, c.Z) != null) return false;
        if (Economy.Claimed(c.X, c.Y, c.Z) || Avoided(Harvest.Key(w, c.X, c.Y, c.Z), tick)) return false;
        var (baseY, topY) = Harvest.Span(w, c.X, c.Y, c.Z);
        bool quarry = Harvest.Quarried(block);
        return Harvest.WorkSpot(w, c.X, baseY, topY, c.Z, ux, uy, uz, out _, out _, out _, allowOnTop: !quarry, wayOut: quarry);
    }

    /// <summary>
    /// A worker automation gave a job to is idle again: if that happened soon after, with the work still
    /// there, the job failed. Nobody is sent there for a while, the worker keeps away from the ground around
    /// a block it could not get to, and from its second failure in a row it waits before it looks for
    /// something to gather again, twice as long each time (see <see cref="MaxBackOffTicks"/>). A job that
    /// did not fail starts the count of failures again.
    /// </summary>
    private void CheckLastJob(int id, long tick)
    {
        if (!_assigned.Remove(id, out var a)) return;
        bool untouched;
        long key;
        if (a.Job == UnitJob.Gather)
        {
            untouched = World.Get(a.X, a.Y, a.Z) == a.Block;
            key = Harvest.Key(World, a.X, a.Y, a.Z);
        }
        else
        {
            var b = Buildings.Get(a.Building);
            untouched = b != null && a.Job switch
            {
                UnitJob.Build => b.WantsBuilders,
                UnitJob.Repair => b.Damaged,
                UnitJob.Salvage => b.Salvaging,
                UnitJob.Supply => Economy.WantsSupply(b), // it left while there was still supply work there
                _ => b.Active,
            };
            key = -(long)a.Building;
        }
        if (tick - a.Tick >= QuickFailTicks || !untouched)
        {
            // It got to its work: the count starts again (the ground it keeps away from stays so).
            if (_misses.TryGetValue(id, out var fine)) fine.InARow = 0;
            return;
        }
        _avoid[key] = tick + AvoidTicks;
        if (!_misses.TryGetValue(id, out var m)) _misses[id] = m = new Misses();
        m.InARow++;
        if (a.Job == UnitJob.Gather)
        {
            if (m.Areas.Count >= MaxAvoidedAreas) m.Areas.RemoveAt(0);
            m.Areas.Add((a.X, a.Z, tick + AvoidTicks));
        }
        if (m.InARow >= 2)
            _retry[id] = tick + Math.Min(MaxBackOffTicks, (long)RetryTicks << Math.Min(m.InARow - 2, 8));
    }

    /// <summary>True if (x, z) is in ground the worker keeps away from (see <see cref="CheckLastJob"/>).</summary>
    private static bool KeptAway(Misses? m, int x, int z, long tick)
    {
        if (m == null) return false;
        foreach (var (ax, az, until) in m.Areas)
            if (tick < until && Math.Abs(x - ax) <= AvoidRadius && Math.Abs(z - az) <= AvoidRadius) return true;
        return false;
    }

    private bool Avoided(long key, long tick) => _avoid.TryGetValue(key, out long until) && tick < until;

    // --- Repeat ------------------------------------------------------------------------------------

    /// <summary>Queues the oldest unit the building is owed, once there is room in the queue and the player can pay and still eat.</summary>
    private void StepRepeat(Building b)
    {
        if (!b.Active || b.Queue.Count >= EconomySystem.MaxQueue) return;
        var def = _sim.Content.Units[b.Owed[0]];
        if (!Economy.Unlocked(b.Owner, def)) return;
        Refresh();
        var s = _stats[b.Owner];
        foreach (var c in def.Cost)
        {
            int left = s.Stock[(int)c.Good] - c.Amount;
            if (left < 0) return;
        }
        Issue(new TrainCommand(b.Owner, b.Id, def.Id));
    }

    // --- Houses and farms --------------------------------------------------------------------------

    /// <summary>
    /// For a player whose workers are all automatic: a house when the units waiting to be trained will not
    /// fit, or a farm when food is short and every farm is fully worked (up to a farm place for every third
    /// worker). One site of each at a time, near the town hall; automatic workers then build it.
    /// </summary>
    private void Plan(int p)
    {
        long tick = _sim.Tick;
        while (_planRetry.Count <= p) _planRetry.Add(0);
        if (tick < _planRetry[p]) return;
        var hall = Economy.TownHall(p);
        if (hall == null) return;
        Refresh();
        if (p >= _stats.Count) return;
        var s = _stats[p];
        BuildingDef? def = null;
        if (!s.HouseSite && s.Waiting > 0 && s.Population + s.Waiting >= s.Housing) def = Unlocked(p, BuildingKind.House);
        bool foodShort = s.Stock[(int)Good.Food] < FoodShort;
        if (def == null && !s.FarmSite && foodShort && s.FreeFarmSlots == 0 && s.FarmSlots < Math.Max(2, s.Workers / 3))
            def = Unlocked(p, BuildingKind.Farm);
        if (def == null || !Economy.CanAffordKeeping(p, def.Cost)) return;
        if (Room(p, def, hall, out int x, out int z)) Issue(new BuildCommand(p, Array.Empty<int>(), def.Id, x, z));
        else _planRetry[p] = tick + PlanRetryTicks;
    }

    /// <summary>The first building of that kind (in data order) the player may build, or null.</summary>
    private BuildingDef? Unlocked(int p, BuildingKind kind)
    {
        foreach (var d in _sim.Content.Buildings)
            if (d.Kind == kind && d.UpgradeOf == null && Economy.Unlocked(p, d)) return d;
        return null;
    }

    /// <summary>
    /// The nearest spot to the middle of the town hall, ring by ring out to <see cref="PlanRadius"/>, where
    /// the building fits without standing in front of a door or having its own door blocked, leaving every
    /// building room to grow through its upgrades (see <see cref="LeavesRoomToGrow"/>).
    /// </summary>
    private bool Room(int p, BuildingDef def, Building hall, out int bx, out int bz) =>
        FindRoom(p, def, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2, PlanRadius, out bx, out bz, growRoom: true);

    /// <summary>
    /// The corner of the building's footprint nearest to having its middle on column (cx, cz), ring by ring
    /// out to <paramref name="radius"/> columns, where the player can put it now (see
    /// <see cref="EconomySystem.CanPlace"/>) without it standing in front of a door or having its own door
    /// blocked. False if there is no such spot. Computer players place their buildings with this too, and
    /// can rule spots out with <paramref name="allowed"/> (given the footprint's corner). With
    /// <paramref name="growRoom"/>, only spots that leave every building room for all its upgrades count (see
    /// <see cref="LeavesRoomToGrow"/>). With <paramref name="unpaid"/>, a spot counts even if the player cannot pay
    /// for the building yet: a governor finds where its next building goes and then saves up for it.
    /// </summary>
    public bool FindRoom(int p, BuildingDef def, int cx, int cz, int radius, out int bx, out int bz, Func<int, int, bool>? allowed = null,
        bool growRoom = false, bool unpaid = false)
    {
        bx = bz = -1;
        TownPlan? plan = null;
        var ring = growRoom ? new List<(long D, int Order, int X, int Z)>() : null;
        for (int r = 1; r <= radius; r++)
        {
            long best = long.MaxValue;
            for (int dz = -r; dz <= r; dz++)
            {
                int step = dz == -r || dz == r ? 1 : 2 * r;
                for (int dx = -r; dx <= r; dx += step)
                {
                    long d = (long)dx * dx + (long)dz * dz;
                    if (ring == null && d >= best) continue;
                    int x = cx + dx - def.SizeX / 2, z = cz + dz - def.SizeZ / 2;
                    if (allowed != null && !allowed(x, z)) continue;
                    if (Economy.CanPlace(p, def, x, z, out _) is var fit && fit != PlaceResult.Ok && !(unpaid && fit == PlaceResult.CannotAfford) || BlocksDoor(def, x, z)) continue;
                    if (growRoom && !LeavesRoomToGrow(def, x, z)) continue;
                    if (ring != null)
                    {
                        ring.Add((d, ring.Count, x, z));
                        continue;
                    }
                    best = d;
                    (bx, bz) = (x, z);
                }
            }
            if (best != long.MaxValue) return true;
            if (ring == null || ring.Count == 0) continue;
            // With room to grow, the nearest spot that also keeps the town open (the costly check, so last).
            ring.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Order.CompareTo(b.Order));
            foreach (var c in ring)
                if (KeepsTownOpen(def, c.X, c.Z, cx, cz, radius, ref plan))
                {
                    (bx, bz) = (c.X, c.Z);
                    return true;
                }
            ring.Clear();
        }
        return false;
    }

    /// <summary>Most upgrade tiers followed when working out how big a building grows.</summary>
    private const int MaxTiers = 8;

    /// <summary>
    /// The columns a building of <paramref name="def"/> with its corner at (x, z) is planned to grow to: through
    /// every upgrade in the data (a town hall to a castle keep, a house to a manor; issue #51), so a planned town
    /// never stops a building from reaching its last tier. Each bigger tier grows from its middle, as
    /// <see cref="Building.CornerOf"/> does.
    /// </summary>
    public static (int X0, int Z0, int X1, int Z1) Grown(BuildingDef def, int x, int z)
    {
        var d = def;
        for (int k = 0; k < MaxTiers && d.Upgrade is { } to; k++)
        {
            x -= (to.SizeX - d.SizeX) / 2;
            z -= (to.SizeZ - d.SizeZ) / 2;
            d = to;
        }
        return (x, z, x + d.SizeX - 1, z + d.SizeZ - 1);
    }

    /// <summary>
    /// True if a building of <paramref name="def"/> with its corner at (x, z) leaves room for upgrades: once
    /// both have grown as <see cref="Grown"/> plans, it and each other building still keep a street of
    /// <see cref="Lane"/> columns between them where neither can be walked across nor is a wall or tower (else the
    /// column's gap an upgrade that grows needs, see <see cref="EconomySystem.CanUpgrade"/>), it is still on the map, it covers no road, and the
    /// ground it grows onto is level enough to build on (see <see cref="EvenToGrow"/>).
    /// </summary>
    private bool LeavesRoomToGrow(BuildingDef def, int x, int z)
    {
        var (x0, z0, x1, z1) = Grown(def, x, z);
        if (x0 < 1 || z0 < 1 || x1 > World.SizeX - 2 || z1 > World.SizeZ - 2) return false;
        foreach (var b in Buildings.All)
        {
            var (ox0, oz0, ox1, oz1) = Grown(b.Def, b.X, b.Z);
            int gap = BlocksWalking(def) && BlocksWalking(b.Def) && !def.IsRampart && !b.Def.IsRampart ? Lane : 1;
            if (Overlap(x0 - gap, z0 - gap, x1 + gap, z1 + gap, ox0, oz0, ox1, oz1)) return false;
        }
        return !OnRoad(x0, z0, x1, z1) && EvenToGrow(def, x, z, x0, z0, x1, z1);
    }

    /// <summary>True if a building with its corner at (x, z) would stand in front of a door, or have another building in front of its own.</summary>
    private bool BlocksDoor(BuildingDef def, int x, int z)
    {
        int x1 = x + def.SizeX - 1, z1 = z + def.SizeZ - 1;
        foreach (var b in Buildings.All)
        {
            if (!b.Def.Walkable && Overlap(x, z, x1, z1, b.X, b.MaxZ + 1, b.MaxX, b.MaxZ + DoorClearance)) return true;
            if (!def.Walkable && Overlap(b.X, b.Z, b.MaxX, b.MaxZ, x, z1 + 1, x1, z1 + DoorClearance)) return true;
        }
        return false;
    }

    private static bool Overlap(int ax0, int az0, int ax1, int az1, int bx0, int bz0, int bx1, int bz1) =>
        ax0 <= bx1 && ax1 >= bx0 && az0 <= bz1 && az1 >= bz0;

    // --- Retreat -----------------------------------------------------------------------------------

    /// <summary>
    /// Soldiers on the retreat stance that were hit last tick while hurt walk to their nearest town hall,
    /// unless they are near it or on their way already: one move order for each player and hall.
    /// </summary>
    private void StepRetreats()
    {
        var u = U;
        SortedDictionary<long, List<int>>? groups = null;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Stance[i] != UnitStance.Retreat || u.Aboard[i] != 0 || u.HitBy[i] == 0 || u.Rout[i] > 0 || !_sim.Combat.Hurt(i)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            var hall = NearestHall(u.Owner[i], x, z);
            if (hall == null || hall.ColumnDistance(x, z) <= CombatSystem.HomeRadius) continue;
            if (u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i)
                && hall.ColumnDistance(u.OrderX[i], u.OrderZ[i]) <= CombatSystem.HomeRadius)
                continue;
            groups ??= new SortedDictionary<long, List<int>>();
            long key = (long)u.Owner[i] << 32 | (uint)hall.Id;
            if (!groups.TryGetValue(key, out var ids)) groups[key] = ids = new List<int>();
            ids.Add(u.Id[i]);
        }
        if (groups == null) return;
        foreach (var (key, ids) in groups)
        {
            var hall = Buildings.Get((int)(key & 0xFFFFFFFFL))!;
            if (Economy.AccessSpot(hall, out int x, out int z, out int y))
                Issue(new MoveCommand((int)(key >> 32), ids.ToArray(), x, z, y));
        }
    }

    /// <summary>The player's finished town hall nearest to column (x, z) (ties to the lower id), or null.</summary>
    private Building? NearestHall(int player, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long d = b.CentreDistance2(x, z);
            if (d >= bestD) continue;
            best = b;
            bestD = d;
        }
        return best;
    }

    // --- Evolution ---------------------------------------------------------------------------------

    /// <summary>
    /// Once a second per unit: units whose player has chosen a form for their type take it as soon as they
    /// can, one evolve order for each player and form.
    /// </summary>
    private void StepEvolution()
    {
        var evolution = _sim.Evolution;
        if (!evolution.AnyAutoForms()) return;
        var u = U;
        long tick = _sim.Tick;
        SortedDictionary<long, List<int>>? groups = null;
        for (int i = 0; i < u.Count; i++)
        {
            if ((tick + u.Id[i]) % Tps != 0) continue;
            var form = evolution.AutoForm(u.Owner[i], _sim.Content.Units[u.Def[i]]);
            if (form == null || !evolution.CanEvolve(i, form)) continue;
            groups ??= new SortedDictionary<long, List<int>>();
            long key = (long)u.Owner[i] << 32 | (uint)form.Index;
            if (!groups.TryGetValue(key, out var ids)) groups[key] = ids = new List<int>();
            ids.Add(u.Id[i]);
        }
        if (groups == null) return;
        foreach (var (key, ids) in groups)
            Issue(new EvolveCommand((int)(key >> 32), ids.ToArray(), _sim.Content.Units[(int)(key & 0xFFFFFFFFL)].Id));
    }

    // --- Bookkeeping -------------------------------------------------------------------------------

    /// <summary>Recounts each player's goods, people and work, if anything may have changed since the last count.</summary>
    private void Refresh()
    {
        if (!_dirty) return;
        _dirty = false;
        var u = U;
        int players = 0;
        for (int i = 0; i < u.Count; i++) players = Math.Max(players, u.Owner[i] + 1);
        foreach (var b in Buildings.All) players = Math.Max(players, b.Owner + 1);
        while (_stats.Count < players) _stats.Add(new Stats());
        foreach (var s in _stats) s.Clear();
        _working.Clear();
        _builders.Clear();
        for (int i = 0; i < u.Count; i++)
        {
            var s = _stats[u.Owner[i]];
            if (u.Illusion[i] > 0) continue; // an illusion takes no housing and does no work (CombatSystem.Glamour.cs)
            s.Population++;
            if (IsCart(i))
            {
                // A cart on supply duty counts against the building's supply workers like a worker does.
                if (u.Job[i] is UnitJob.Supply or UnitJob.Haul) _working[u.JobTarget[i]] = _working.GetValueOrDefault(u.JobTarget[i]) + 1;
                continue;
            }
            if (!IsWorker(i)) continue;
            s.Workers++;
            if (u.Job[i] == UnitJob.Gather && Harvest.Yields(u.JobBlock[i], out var good)) s.Gatherers[(int)good]++;
            else if (u.Job[i] == UnitJob.Farm) s.Gatherers[(int)Good.Food]++;
            else if (u.Job[i] == UnitJob.Quarry && Buildings.Get(u.JobTarget[i]) is { } q)
            {
                foreach (var w in q.Def.Works) s.Gatherers[(int)w.Good]++;
                if (q.Def.Hunts > 0) s.Gatherers[(int)Good.Food]++;
            }
            if (u.Job[i] is UnitJob.Build or UnitJob.Farm or UnitJob.Haul or UnitJob.Supply or UnitJob.Quarry or UnitJob.Repair or UnitJob.Salvage)
                _working[u.JobTarget[i]] = _working.GetValueOrDefault(u.JobTarget[i]) + 1;
            if (u.Job[i] == UnitJob.Build) _builders[u.JobTarget[i]] = _builders.GetValueOrDefault(u.JobTarget[i]) + 1;
        }
        foreach (var b in Buildings.All)
        {
            var s = _stats[b.Owner];
            s.Waiting += b.Queue.Count + b.Owed.Count;
            if (b.State == BuildingState.Site)
            {
                if (b.Def.Kind == BuildingKind.House) s.HouseSite = true;
                if (b.Def.Kind == BuildingKind.Farm) s.FarmSite = true;
                continue;
            }
            if (b.Planned) continue;
            s.Housing += Economy.HousingOf(b);
            if (b.Def.Storage)
                for (int g = 0; g < Goods.Count; g++) s.Stock[g] += b.Stock[g];
            if (b.Def.Kind == BuildingKind.Farm)
            {
                s.FarmSlots += b.Def.WorkerSlots;
                s.FreeFarmSlots += Math.Max(0, b.Def.WorkerSlots - _working.GetValueOrDefault(b.Id));
            }
            if (b.Def.Kind == BuildingKind.Smelter) s.Smelter = true;
        }
        foreach (var town in _sim.Cities.Towns)
            if (town.Holder >= 0 && town.Holder < _stats.Count && Pays(town, Good.Gold)) _stats[town.Holder].WantsGold = true;
    }

    /// <summary>True if any of the town's mercenaries costs <paramref name="good"/>.</summary>
    private static bool Pays(CityState town, Good good)
    {
        foreach (var m in town.Def.Mercenaries)
            foreach (var c in m.Cost)
                if (c.Good == good) return true;
        return false;
    }

    /// <summary>Forgets workers that are gone and places that may be tried again.</summary>
    private void Cleanup()
    {
        long tick = _sim.Tick;
        var gone = new List<int>();
        foreach (int id in _retry.Keys)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in _assigned.Keys)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in _misses.Keys)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in _cover.Keys)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in _braving)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in _posting.Keys)
            if (!U.Exists(id)) gone.Add(id);
        foreach (int id in gone)
        {
            _retry.Remove(id);
            _assigned.Remove(id);
            _misses.Remove(id);
            _cover.Remove(id);
            _braving.Remove(id);
            _posting.Remove(id);
        }
        var expired = new List<long>();
        foreach (var (key, until) in _avoid)
            if (until <= tick) expired.Add(key);
        foreach (long key in expired) _avoid.Remove(key);
    }
}
