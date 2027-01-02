using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>Where a world event is in its life (see <see cref="WorldEventSystem"/>).</summary>
public enum WorldEventPhase : byte
{
    /// <summary>Announced: everyone knows what comes and where, and has until <see cref="WorldEvent.StartsAt"/> to get ready.</summary>
    Coming,
    /// <summary>It has come and lasts until <see cref="WorldEvent.EndsAt"/> (or sooner, once what it brought is used up).</summary>
    On,
    /// <summary>It is over.</summary>
    Over,
}

/// <summary>One world event, announced, come or over (see <see cref="WorldEventSystem.Past"/>).</summary>
public sealed class WorldEvent
{
    /// <summary>Position in <see cref="WorldEventSystem.Past"/>.</summary>
    public int Index { get; init; }
    public required WorldEventDef Def { get; init; }
    /// <summary>The tick it was announced.</summary>
    public long Tick { get; init; }
    /// <summary>The tick it comes.</summary>
    public long StartsAt { get; init; }
    /// <summary>The tick it is over at the latest.</summary>
    public long EndsAt { get; init; }
    /// <summary>The tick it was over, or -1.</summary>
    public long EndedAt { get; internal set; } = -1;
    public WorldEventPhase Phase { get; internal set; }
    /// <summary>
    /// Where it is: where the star falls, where the fair camps, the middle of the land a herd crosses; -1 for a blood moon,
    /// which is everywhere.
    /// </summary>
    public int X { get; init; } = -1;
    public int Y { get; init; } = -1;
    public int Z { get; init; } = -1;
    /// <summary>A migration: the edge of the map the herd comes in at, and the edge it leaves by.</summary>
    public int FromX { get; init; } = -1;
    public int FromZ { get; init; } = -1;
    public int ToX { get; init; } = -1;
    public int ToZ { get; init; } = -1;
    /// <summary>A starfall: the tick it lands (it is seen falling until then, see <see cref="WorldEventSystem.StarFallTicks"/>); -1 for any other.</summary>
    public long LandsAt => Def.Kind == WorldEventKind.Starfall ? StartsAt : -1;
    /// <summary>A starfall: true once it has landed.</summary>
    public bool Landed { get; internal set; }
    /// <summary>A starfall: the lode's blocks still in the ground; a migration: the herd still on the land; a fair: lots left; a wreck: goods left in its hold.</summary>
    public int Left { get; internal set; }
    /// <summary>A migration: beasts come onto the land so far (they come in bands, see <see cref="WorldEventSystem.BandSize"/>).</summary>
    public int Came { get; internal set; }
    /// <summary>A migration: beasts killed or beaten.</summary>
    public int Hunted { get; internal set; }
    /// <summary>A fair: lots left of each offer; a wreck: goods left of each good of its hoard.</summary>
    public int[] Stock { get; init; } = Array.Empty<int>();
    /// <summary>A wreck: goods each player's boats have hauled up from it.</summary>
    public int[] Salvaged { get; } = new int[Simulation.WildPlayer];
    /// <summary>A wreck: the players (bits by player) whose boats hauled at its last haul.</summary>
    public int Hauling { get; internal set; }
    /// <summary>A fair: lots each player has traded there.</summary>
    public int[] Traded { get; } = new int[Simulation.WildPlayer];
    /// <summary>A migration: the herd (ids), in the order they came.</summary>
    public IReadOnlyList<int> Herd => HerdIds;
    internal readonly List<int> HerdIds = new();
    internal readonly List<int> HerdStage = new(), HerdHp = new();
    /// <summary>A migration: true once every beast of the herd on the land is past the middle, on its way out.</summary>
    public bool HerdPastMiddle => HerdStage.TrueForAll(s => s >= 1);
    internal readonly List<long> HerdAngry = new();
    /// <summary>A starfall: the lode's blocks (where they were put), nearest the middle first.</summary>
    public IReadOnlyList<(int X, int Y, int Z, BlockType Block)> Lode => LodeBlocks;
    internal readonly List<(int X, int Y, int Z, BlockType Block)> LodeBlocks = new();

    /// <summary>A locust swarm: the cloud's middle, in 64ths of a block (see <c>WorldEventSystem.Locusts.cs</c>).</summary>
    public int Swarm64X { get; internal set; } = -1;
    public int Swarm64Z { get; internal set; } = -1;
    /// <summary>A locust swarm: the column under the cloud's middle.</summary>
    public int SwarmX => Swarm64X >> 6;
    public int SwarmZ => Swarm64Z >> 6;
    /// <summary>A locust swarm: what is left of it for fire to burn away (it grows as it feeds); 0 once burned away.</summary>
    public int Strength { get; internal set; }
    /// <summary>A locust swarm: the field (building id) it is making for or settled on, or -1.</summary>
    public int Target { get; internal set; } = -1;
    /// <summary>A locust swarm: the player whose field it last made for (told when it turns to a new player's), or -1.</summary>
    public int HeadedFor { get; internal set; } = -1;
    /// <summary>A locust swarm: ticks it has fed on its field so far (it is stripped at <see cref="WorldEventSystem.FeedTicks"/>).</summary>
    public int Feeding { get; internal set; }
    /// <summary>A locust swarm: fields it has stripped.</summary>
    public int Fields { get; internal set; }
    /// <summary>A locust swarm: berry bushes and saplings it has eaten.</summary>
    public int Bushes { get; internal set; }
    /// <summary>A locust swarm: seconds in a row it has had no field to make for.</summary>
    public int Lost { get; internal set; }
    /// <summary>A locust swarm: true while smoke or fire is driving it off.</summary>
    public bool Smoked { get; internal set; }
    /// <summary>A locust swarm: how it ended (see <see cref="SwarmEnd"/>), or <see cref="SwarmEnd.None"/> while it lasts.</summary>
    public SwarmEnd Outcome { get; internal set; }
    /// <summary>A locust swarm: its strength each player's fire has burned away.</summary>
    public int[] Burned { get; } = new int[Simulation.WildPlayer];

    /// <summary>True while it is on.</summary>
    public bool On => Phase == WorldEventPhase.On;
}

/// <summary>How a locust swarm ended (see <see cref="WorldEvent.Outcome"/>).</summary>
public enum SwarmEnd : byte
{
    None,
    /// <summary>Its time was up: it rose and flew on.</summary>
    Passed,
    /// <summary>Fire and smoke burned it away.</summary>
    Burned,
    /// <summary>It stripped its fill of fields and flew off gorged.</summary>
    Gorged,
    /// <summary>It found no field to settle on for a while and flew off hungry.</summary>
    Starved,
}

/// <summary>Why a trade at a travelling fair cannot be made now (see <see cref="WorldEventSystem.CheckFair"/>).</summary>
public enum FairResult : byte
{
    Ok,
    /// <summary>No fair is open.</summary>
    NoFair,
    /// <summary>The fair has no such offer, or none of it left.</summary>
    SoldOut,
    /// <summary>The player has no unit at the fair.</summary>
    NobodyThere,
    /// <summary>The player has not got what the fair wants for it.</summary>
    CannotPay,
}

/// <summary>
/// World events (<c>data/events.json</c>, <see cref="WorldEventDef"/>): rare happenings that change what every side wants
/// for a while, with world events on (<see cref="Simulation.WorldEvents"/>; not in Survival or a story mission). The first
/// is announced <see cref="FirstTicks"/> into the match (up to <see cref="JitterTicks"/> later, by the map's seed), each
/// next one <see cref="GapTicks"/> or so after the last is over, one at a time. Each is announced to every player still in
/// <see cref="WorldEventDef.WarnTicks"/> ahead, with where it will be; then it comes, lasts its
/// <see cref="WorldEventDef.Ticks"/> at the most, and ends cleanly. They are dealt in an order shuffled by the map's seed
/// and round again; one that cannot come now gives way to the next.
///
/// <para>To give every side a fair chance, a spot on the map (where a star falls, where a fair camps, the middle of the
/// land a herd crosses) is the open ground, of those tried, nearest to being equally far from every player's town hall
/// (<see cref="FairSpot"/>). What each kind does:</para>
/// <list type="bullet">
/// <item><b>A great starfall</b>: it lands on the marked spot when it comes, blasts a crater, hurts everyone in it, and
/// leaves its lode of ore in the crater's floor. Over once the lode is dug out or its time is up.</item>
/// <item><b>A great migration</b>: a herd of the event's beast comes in at one edge of the map and walks across through
/// the marked middle to the far edge, the line between the edges crossing the line between the first two players' town
/// halls. Each beast killed pays its bounty; hurt one and the herd near it turns on whoever did for a while
/// (<see cref="AngryTicks"/>). Beasts that reach the far edge leave the map, and those left when its time is up too.</item>
/// <item><b>A blood moon</b>: while it is on, wild monsters' blows deal <see cref="WorldEventDef.Percent"/> more
/// (<see cref="MonsterDamagePercent"/>), lairs' packs come out after intruders <see cref="WorldEventDef.Guard"/> further
/// (<see cref="GuardPercent"/>), and a lair cleared pays <see cref="WorldEventDef.Reward"/> more
/// (<see cref="RewardPercent"/>).</item>
/// <item><b>A travelling fair</b>: a camp on the marked spot; a player with any unit within its radius trades there, a lot
/// at a time (<see cref="FairTradeCommand"/>), from and into their storage nearest the fair, while its lots last. Over
/// when they are all gone or its time is up.</item>
/// <item><b>A treasure wreck</b>: a galleon founders out at sea (once someone has a dock); boats with a deck lying at it
/// haul its hoard up into their owner's storage while no warship hostile to them is near it (WorldEventSystem.Wreck.cs).
/// Over once its hold is empty or its time is up.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class WorldEventSystem
{
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>Ticks into the match that the first event is announced, at the earliest: 15 minutes.</summary>
    public const long FirstTicks = 15L * 60 * Tps;
    /// <summary>Ticks from one event's end to the next one's warning, at the least: 9 minutes.</summary>
    public const long GapTicks = 9L * 60 * Tps;
    /// <summary>Ticks an event may come later than that, by the map's seed: up to 3 minutes.</summary>
    public const long JitterTicks = 3L * 60 * Tps;
    /// <summary>Ticks a star is seen falling before it lands.</summary>
    public const int StarFallTicks = 3 * Tps;
    /// <summary>Ticks a hurt herd turns on its hunters before it walks on.</summary>
    public const int AngryTicks = 8 * Tps;
    /// <summary>Columns round a hurt beast that the herd turns with it.</summary>
    public const int AngryReach = 10;
    /// <summary>A migration's herd comes onto the land in bands of this many, one every <see cref="BandTicks"/>.</summary>
    public const int BandSize = 4;
    public const int BandTicks = 12 * Tps;
    /// <summary>Columns from a waypoint that a beast has reached it.</summary>
    public const int ArriveReach = 6;
    /// <summary>Nearest a spot comes to anyone's building or town (columns).</summary>
    public const int BuildingGap = 24;
    /// <summary>Columns by which a spot's distances to the players' town halls may differ and still count as equal.</summary>
    public const int FairSlack = 6;
    /// <summary>Columns each end of a herd's crossing is at least from the spot it passes through.</summary>
    public const int MinLeg = 24;
    /// <summary>Spots tried for an event's place.</summary>
    private const int Tries = 500;

    private readonly Simulation _sim;
    private readonly List<WorldEvent> _past = new();
    private readonly List<WorldEventDef> _order = new();
    private int _next;

    public WorldEventSystem(Simulation sim)
    {
        _sim = sim;
        _order.AddRange(sim.Content.WorldEvents);
        var rng = new DeterministicRandom(sim.Seed ^ 0x3E7E4751D0A1B2C3UL);
        for (int k = _order.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (_order[k], _order[j]) = (_order[j], _order[k]);
        }
        NextAt = FirstTicks + Jitter(0);
    }

    /// <summary>The events announced, come and over, in order.</summary>
    public IReadOnlyList<WorldEvent> Past => _past;

    /// <summary>The event announced or on now, or null.</summary>
    public WorldEvent? Current => _past.Count > 0 && _past[^1].Phase != WorldEventPhase.Over ? _past[^1] : null;

    /// <summary>The tick the next event is announced, with none announced or on now.</summary>
    public long NextAt { get; private set; }

    /// <summary>The events in the order they are dealt (shuffled by the map's seed).</summary>
    public IReadOnlyList<WorldEventDef> Order => _order;

    /// <summary>True if events come in this match: world events on, and not Survival or a story mission.</summary>
    public bool Coming => _sim.WorldEvents && _sim.Survival < 0 && _sim.Mission == null && !_sim.Match.Over;

    private long Jitter(int n) => (long)(DeterministicRandom.Hash(n, 0x3E, _sim.Seed ^ 0xE7E47UL) % (ulong)(JitterTicks + 1));

    public ulong ComputeHash()
    {
        ulong h = 0x3E7E475EC0FFEE11UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(NextAt); Mix(_next); Mix(_past.Count);
        foreach (var e in _past)
        {
            Mix(e.Def.Index); Mix(e.Tick); Mix(e.StartsAt); Mix(e.EndsAt); Mix(e.EndedAt); Mix((int)e.Phase);
            Mix(e.X); Mix(e.Z); Mix(e.Left); Mix(e.Hunted); Mix(e.Came); Mix(e.Landed ? 1 : 0);
            foreach (int s in e.Stock) Mix(s);
            foreach (int s in e.Salvaged) Mix(s);
            foreach (int id in e.HerdIds) Mix(id);
            foreach (long a in e.HerdAngry) Mix(a);
            Mix(e.Swarm64X); Mix(e.Swarm64Z); Mix(e.Strength); Mix(e.Target); Mix(e.Feeding); Mix(e.Fields); Mix(e.Bushes);
            Mix(e.Lost); Mix(e.HeadedFor); Mix(e.Smoked ? 1 : 0); Mix((int)e.Outcome);
            foreach (int b in e.Burned) Mix(b);
        }
        return h;
    }

    // --- The blood moon's rules ---------------------------------------------------------------------

    private WorldEventDef? BloodMoon => Current is { On: true, Def: { Kind: WorldEventKind.BloodMoon } d } ? d : null;

    /// <summary>Percent more that wild monsters' blows deal now (a blood moon), else 0.</summary>
    public int MonsterDamagePercent => BloodMoon?.Percent ?? 0;

    /// <summary>Percent further that lairs' packs come out after intruders now (a blood moon), else 0.</summary>
    public int GuardPercent => BloodMoon?.Guard ?? 0;

    /// <summary>Percent more that a lair cleared now pays (a blood moon), else 0.</summary>
    public int RewardPercent => BloodMoon?.Reward ?? 0;

    /// <summary>True while an event of the kind is on.</summary>
    public bool IsOn(WorldEventKind kind) => Current is { On: true } e && e.Def.Kind == kind;

    /// <summary>True while an event of the kind is announced or on.</summary>
    public bool Expected(WorldEventKind kind) => Current is { } e && e.Def.Kind == kind;

    // --- The clock ---------------------------------------------------------------------------------

    /// <summary>After the omens, before the fighting: the event now moves on, or the next is announced on time.</summary>
    internal void Step()
    {
        long t = _sim.Tick;
        var cur = Current;
        if (cur != null)
        {
            if (cur.Phase == WorldEventPhase.Coming && t >= cur.StartsAt) Begin(cur);
            if (cur.Phase == WorldEventPhase.On)
            {
                if (cur.Def.Kind == WorldEventKind.Migration) StepHerd(cur);
                if (cur.Def.Kind == WorldEventKind.Wreck && (t - cur.StartsAt) % HaulTicks == HaulTicks - 1) Haul(cur);
                if (cur.Def.Kind == WorldEventKind.Locusts) StepSwarm(cur);
                if ((t - cur.StartsAt) % Tps == 0) Count(cur);
                if (t >= cur.EndsAt || Done(cur)) End(cur);
            }
            return;
        }
        if (!Coming || _order.Count == 0) return;
        PrepareWalks(); // on the first tick: making megabytes at once late in a match is a stutter of its own
        if (t < NextAt)
        {
            WalkAhead(t);
            return;
        }
        for (int k = 0; k < _order.Count; k++)
        {
            var def = _order[_next];
            _next = (_next + 1) % _order.Count;
            if (Announce(def) != null) { _walked.Clear(); return; }
        }
        _walked.Clear();
        NextAt = t + GapTicks; // nothing could come: try again later
    }

    /// <summary>
    /// The event is announced now, whatever the clock (the clock calls it; so do test mode and screenshots), ending any
    /// event on now. Null if it cannot come: no ground for it.
    /// </summary>
    public WorldEvent? Announce(WorldEventDef def)
    {
        if (Current is { } cur) End(cur);
        long t = _sim.Tick;
        int warn = Math.Max(def.WarnTicks, def.Kind == WorldEventKind.Starfall ? StarFallTicks : 1);
        // Ground every side can walk to, or the event cannot come (it gives way to the next).
        _shared = null;
        // (A wreck lies out on the sea, which joins every coast: its fairness is by water, see Wreck.)
        if (def.Kind is not (WorldEventKind.BloodMoon or WorldEventKind.Wreck) && (_shared = SharedGround()) == null) return null;
        WorldEvent? e = def.Kind switch
        {
            WorldEventKind.Starfall => Spotted(def, warn, StarFits, 0x57A2FA11UL),
            WorldEventKind.Fair => Spotted(def, warn, FairFits, 0xFA1EUL),
            WorldEventKind.Migration => Crossing(def, warn),
            WorldEventKind.Wreck => SinkWreck(def, warn),
            WorldEventKind.Locusts => Spotted(def, warn, SwarmFits, 0x10C057UL),
            _ => new WorldEvent { Index = _past.Count, Def = def, Tick = t, StartsAt = t + warn, EndsAt = t + warn + def.Ticks },
        };
        _shared = null;
        if (e == null) return null;
        _past.Add(e);
        foreach (int p in Players()) _sim.Events.WorldEvent(p, GameEventKind.WorldEventComing, e, warn / Tps);
        return e;
    }

    /// <summary>The event with the id, or null.</summary>
    public WorldEventDef? Find(string id)
    {
        foreach (var d in _sim.Content.WorldEvents)
            if (d.Id == id) return d;
        return null;
    }

    private void Begin(WorldEvent e)
    {
        e.Phase = WorldEventPhase.On;
        switch (e.Def.Kind)
        {
            case WorldEventKind.Starfall: Land(e); break;
            case WorldEventKind.Migration: break; // its first band comes this tick (see StepHerd)
            case WorldEventKind.Fair: e.Left = Sum(e.Stock); break;
            case WorldEventKind.Locusts: Rise(e); break;
        }
        foreach (int p in Players()) _sim.Events.WorldEvent(p, GameEventKind.WorldEventBegan, e);
    }

    private void End(WorldEvent e)
    {
        if (e.Phase == WorldEventPhase.Over) return;
        e.Phase = WorldEventPhase.Over;
        e.EndedAt = _sim.Tick;
        if (e.Def.Kind == WorldEventKind.Migration) Leave(e, all: true);
        if (e.Def.Kind == WorldEventKind.Locusts && e.Outcome == SwarmEnd.None) e.Outcome = SwarmEnd.Passed;
        foreach (int p in Players()) _sim.Events.WorldEvent(p, GameEventKind.WorldEventEnded, e);
        NextAt = _sim.Tick + GapTicks + Jitter(_past.Count);
    }

    /// <summary>True once what it brought is used up: a lode dug out, a herd gone, a fair sold out.</summary>
    private static bool Done(WorldEvent e) => e.Def.Kind switch
    {
        WorldEventKind.Starfall => e.Landed && e.Left == 0,
        WorldEventKind.Migration => e.HerdIds.Count == 0 && e.Came >= e.Def.Count,
        WorldEventKind.Fair or WorldEventKind.Wreck => Sum(e.Stock) == 0,
        WorldEventKind.Locusts => e.Outcome != SwarmEnd.None,
        _ => false,
    };

    private void Count(WorldEvent e)
    {
        if (e.Def.Kind != WorldEventKind.Starfall || !e.Landed) return;
        int n = 0;
        foreach (var (x, y, z, b) in e.LodeBlocks)
            if (_sim.World.Get(x, y, z) == b) n++;
        e.Left = n;
    }

    private static int Sum(int[] a)
    {
        int s = 0;
        foreach (int v in a) s += v;
        return s;
    }

    // --- Places ------------------------------------------------------------------------------------

    private WorldEvent? Spotted(WorldEventDef def, int warn, Func<int, int, bool> fits, ulong salt)
    {
        var (found, x, y, z) = FairSpot(salt, fits);
        if (!found) return null;
        long t = _sim.Tick;
        var stock = new int[def.Offers.Length];
        for (int k = 0; k < stock.Length; k++) stock[k] = def.Offers[k].Lots;
        return new WorldEvent
        {
            Index = _past.Count, Def = def, Tick = t, StartsAt = t + warn, EndsAt = t + warn + def.Ticks, X = x, Y = y, Z = z,
            Stock = stock, Left = Sum(stock),
        };
    }

    /// <summary>
    /// Where each player still in stands for fairness: the middle of their first town hall, or their start with none.
    /// </summary>
    public List<(int X, int Z)> Seats()
    {
        var list = new List<(int X, int Z)>();
        foreach (int p in Players())
        {
            if (_sim.Economy.TownHall(p) is { } hall) list.Add((hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2));
            else
                foreach (var s in _sim.Map.Starts)
                    if (s.Player == p) { list.Add((s.X, s.Z)); break; }
        }
        return list;
    }

    /// <summary>
    /// Of spots drawn from the map's seed and the salt that fit, the one whose distances to the players' seats (see
    /// <see cref="Seats"/>) differ least, the nearer the middle of the map of two alike; its ground level (with
    /// <paramref name="afloat"/>, the level just over its water).
    /// </summary>
    public (bool Found, int X, int Y, int Z) FairSpot(ulong salt, Func<int, int, bool> fits, bool afloat = false)
    {
        var w = _sim.World;
        var seats = Seats();
        var rng = new DeterministicRandom(_sim.Seed ^ salt ^ (ulong)(_past.Count + 1) * 0xD1B54A32D192ED03UL);
        (bool, int, int, int) best = (false, -1, -1, -1);
        long bestScore = long.MaxValue;
        for (int t = 0; t < Tries; t++)
        {
            int x = rng.Range(0, w.SizeX), z = rng.Range(0, w.SizeZ);
            if (!fits(x, z)) continue;
            int y = afloat ? _sim.Boats.Surface(x, z) + 1 : Walk.GroundLevel(w, x, z);
            if (y < 0) continue;
            int lo = int.MaxValue, hi = 0;
            foreach (var (sx, sz) in seats)
            {
                int d = IntMath.Distance(x, z, sx, sz);
                lo = Math.Min(lo, d);
                hi = Math.Max(hi, d);
            }
            // Fairness first: a spread of a few columns is as good as none, then the nearer the middle the better.
            long spread = seats.Count > 1 ? Math.Max(0, hi - lo - FairSlack) : 0;
            long score = spread * 64 + IntMath.Distance(x, z, w.SizeX / 2, w.SizeZ / 2);
            if (score < bestScore) (bestScore, best) = (score, (true, x, y, z));
        }
        return best;
    }

    /// <summary>Nearest a spot comes to a start: 64 columns, less on a small map.</summary>
    private int StartGap => Math.Min(64, Math.Min(_sim.World.SizeX, _sim.World.SizeZ) / 6);

    /// <summary>Open dry ground away from the edge, the starts, every building and town, the heart and trees.</summary>
    private bool Open(int x, int z, int clear)
    {
        var w = _sim.World;
        int edge = Math.Min(24, Math.Min(w.SizeX, w.SizeZ) / 8);
        if (x < edge || z < edge || x >= w.SizeX - edge || z >= w.SizeZ - edge) return false;
        if (_shared != null && !_shared[z * w.SizeX + x]) return false;
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < StartGap) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) < BuildingGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (town.ColumnDistance(x, z) < BuildingGap) return false;
        if (_sim.Awakening && IntMath.Distance(x, z, _sim.DarkPower.HeartX, _sim.DarkPower.HeartZ) <= AwakeningSystem.HeartReach + 8) return false;
        int g = Walk.GroundLevel(w, x, z);
        if (g < 2 || w.Get(x, g - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Ice or BlockType.Bog or BlockType.Quicksand or BlockType.Crust)
            return false;
        for (int dz = -clear; dz <= clear; dz++)
        for (int dx = -clear; dx <= clear; dx++)
        {
            int cx = x + dx, cz = z + dz;
            int top = w.SurfaceHeight(cx, cz);
            if (top < 0) return false;
            var b = w.Get(cx, top, cz);
            if (BlockInfo.IsLeaves(b) || BlockInfo.IsTrunk(b) || BlockInfo.IsDuskTree(b)) return false;
            if (b is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand or BlockType.Crust) return false;
            // A pool lying on the ground (the swamp's): it would run into a crater, and nobody stands in it.
            if (w.Get(cx, top + 1, cz) is BlockType.Water or BlockType.Lava) return false;
            if (Math.Abs(top + 1 - g) > 3) return false; // fairly level
        }
        return true;
    }

    /// <summary>Columns of the event being placed that every player still in can walk to from their town; see <see cref="SharedGround"/>.</summary>
    private bool[]? _shared;

    /// <summary>Columns round a town its walk to the event starts from.</summary>
    private const int SeatReach = 14;

    /// <summary>
    /// The columns every player still in can walk to from their town (a river or a sea between them leaves none, until a
    /// bridge goes over it), so that no side's event is out of its reach; null if there are none.
    /// </summary>
    private bool[]? SharedGround()
    {
        var g = _sim.Walkable;
        var seats = Seats();
        if (seats.Count == 0) return null;
        int cols = g.SizeX * g.SizeZ;
        var count = new byte[cols];
        foreach (var seat in seats)
        {
            // The walk from this town made in the ticks just before (see WalkAhead), or one now (kept for the next
            // event tried this tick, should this one find no spot).
            ulong[]? reached = null;
            foreach (var (at, from, bits) in _walked)
                if (from == seat && _sim.Tick - at <= WalkAheadTicks) { reached = bits; break; }
            if (reached == null) _walked.Add((_sim.Tick, seat, reached = WalkFrom(seat, new ulong[(cols + 63) / 64])));
            for (int c = 0; c < cols; c++)
                if ((reached[c >> 6] & 1UL << c) != 0) count[c]++;
        }
        var shared = new bool[cols];
        bool any = false;
        for (int c = 0; c < cols; c++)
            if (count[c] == seats.Count) shared[c] = any = true;
        return any ? shared : null;
    }

    /// <summary>
    /// Most ticks before an event is due that the walks from the towns for its shared ground (see SharedGround) are made
    /// in: one town's a tick, so a match of many players never takes them all in one tick (issue #685).
    /// </summary>
    private const int WalkAheadTicks = 8;

    // The walks made ahead: the tick, the town's seat, and the columns reached (a bit each).
    private readonly List<(long Tick, (int X, int Z) Seat, ulong[] Columns)> _walked = new();

    /// <summary>How many walks for the next event's shared ground are made ahead so far (for the tests).</summary>
    public int WalkedAhead => _walked.Count;

    /// <summary>Forgets the walks made ahead, so the event's own tick walks afresh (for the tests).</summary>
    public void ForgetWalksAhead() => _walked.Clear();

    /// <summary>
    /// In the ticks just before the next event is due, one walk a tick from the towns of the players in, the last on the
    /// tick before: on a big map a walk over the whole map takes some 15 ms, so all of them at once made the tick the
    /// event came on a stutter. The ground is as it was a tick or a few before the event; the event still comes on time.
    /// </summary>
    private void WalkAhead(long t)
    {
        if (NextAt - t > WalkAheadTicks) return;
        var seats = Seats();
        int k = seats.Count - (int)(NextAt - t); // the seat whose walk is this tick's: the last on the tick before
        if (k < 0 || k >= seats.Count) return;
        if (k == 0) _walked.Clear();
        var g = _sim.Walkable;
        _walked.Add((t, seats[k], WalkFrom(seats[k], new ulong[(g.SizeX * g.SizeZ + 63) / 64])));
    }

    /// <summary>
    /// Every column a unit can walk to from the ground round a town's seat, as a bit for each column (z * width + x) in
    /// <paramref name="reached"/>, which it returns.
    /// </summary>
    private ulong[] WalkFrom((int X, int Z) seat, ulong[] reached)
    {
        var g = _sim.Walkable;
        var w = _sim.World;
        PrepareWalks();
        // A bit per node, small enough to stay in the processor's cache, and a stack of nodes to go on from: each node
        // goes on it once, and the order they are taken in changes nothing in what is reached.
        var seen = _seen!;
        var open = _open!;
        Array.Clear(seen);
        Span<int> offsets = stackalloc int[8];
        for (int d = 0; d < 8; d++) offsets[d] = g.StepOffset(d);
        int top = 0;
        for (int dz = -SeatReach; dz <= SeatReach; dz++)
        for (int dx = -SeatReach; dx <= SeatReach; dx++)
        {
            int x = seat.X + dx, z = seat.Z + dz;
            if (!w.InBounds(x, 0, z)) continue;
            int ground = Walk.GroundLevel(w, x, z);
            int n = g.NearestNode(x, z, ground);
            if (n < 0 || (seen[n >> 6] & 1UL << n) != 0 || Math.Abs(g.Level(n) - ground) > 2) continue;
            seen[n >> 6] |= 1UL << n;
            open[top++] = n;
        }
        while (top > 0)
        {
            int a = open[--top];
            int c = a >> WalkGraph.LevelBits;
            reached[c >> 6] |= 1UL << c;
            // Every step out of the node at once (WalkGraph.Step reads them one at a time).
            uint edges = g.Edges(a);
            int first = c << WalkGraph.LevelBits;
            for (int d = 0; edges != 0; d++, edges >>= 3)
            {
                if ((edges & 4) == 0) continue;
                int b = first + offsets[d] + (int)(edges & 3);
                if ((seen[b >> 6] & 1UL << b) != 0) continue;
                seen[b >> 6] |= 1UL << b;
                open[top++] = b;
            }
        }
        return reached;
    }

    // WalkFrom's nodes reached and stack, kept for the match: made on its first walk.
    private ulong[]? _seen;
    private int[]? _open;

    private void PrepareWalks()
    {
        var g = _sim.Walkable;
        if (_open?.Length == g.NodeCount) return;
        (_seen, _open) = (new ulong[(g.NodeCount + 63) / 64], new int[g.NodeCount]);
    }

    private bool StarFits(int x, int z) => Open(x, z, 7);

    private bool FairFits(int x, int z) => Open(x, z, 5);

    // --- A great starfall --------------------------------------------------------------------------

    /// <summary>
    /// The star lands: a crater of its radius, a block deep at its edge and deeper toward the middle; everyone within it
    /// hurt; its lode in the floor, the columns nearest the middle first, in up to three layers.
    /// </summary>
    private void Land(WorldEvent e)
    {
        e.Landed = true;
        var w = _sim.World;
        int r = e.Def.Radius;
        var floor = new List<(int D, int X, int Y, int Z)>();
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int x = e.X + dx, z = e.Z + dz;
            int d = IntMath.Distance(x, z, e.X, e.Z);
            if (d > r || !w.InBounds(x, 0, z)) continue;
            int g = Walk.GroundLevel(w, x, z);
            if (g < 2) continue;
            int depth = 1 + (r - d) / 2 + (d == 0 ? 1 : 0);
            int bottom = Math.Max(1, g - depth);
            for (int y = g + 2; y >= bottom; y--)
            {
                if (!w.InBounds(x, y, z) || _sim.Buildings.At(x, y, z) != null) continue;
                var b = w.Get(x, y, z);
                if (b != BlockType.Air && b != BlockType.Bedrock) w.Set(x, y, z, BlockType.Air);
            }
            floor.Add((d, x, bottom - 1, z));
        }
        floor.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        var blocks = new List<BlockType>();
        foreach (var g in e.Def.Lode)
        {
            var b = g.Good switch { Good.Gold => BlockType.GoldOre, Good.Crystal => BlockType.Crystal, _ => BlockType.IronOre };
            for (int k = 0; k < g.Amount; k++) blocks.Add(b);
        }
        int next = 0;
        for (int layer = 0; layer < 3 && next < blocks.Count && floor.Count > 0; layer++)
            foreach (var (_, x, y, z) in floor)
            {
                if (next >= blocks.Count) break;
                int fy = y - layer;
                if (fy < 1 || w.Get(x, fy, z) is BlockType.Air or BlockType.Bedrock) continue;
                w.Set(x, fy, z, blocks[next]);
                e.LodeBlocks.Add((x, fy, z, blocks[next]));
                next++;
            }
        e.Left = e.LodeBlocks.Count;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            if (IntMath.Distance(ux, uz, e.X, e.Z) > r + 1 || Math.Abs(u.Y[i] - e.Y) > r + 2) continue;
            _sim.Combat.Crush(i, e.Def.Damage);
        }
    }

    // --- A great migration -------------------------------------------------------------------------

    /// <summary>
    /// The herd's way: through the fairest spot (see <see cref="FairSpot"/>), across the line between the first two
    /// seats (or at a slant by the seed), from dry land near one edge of the map to dry land near the other.
    /// </summary>
    private WorldEvent? Crossing(WorldEventDef def, int warn)
    {
        if (def.Beast == null) return null;
        var w = _sim.World;
        var (found, mx, my, mz) = FairSpot(0x3E2DUL, (x, z) => Open(x, z, 2));
        if (!found) return null;
        var seats = Seats();
        int px, pz;
        if (seats.Count >= 2 && (seats[0].X != seats[1].X || seats[0].Z != seats[1].Z))
            (px, pz) = (-(seats[1].Z - seats[0].Z), seats[1].X - seats[0].X);
        else
            (px, pz) = ((int)(DeterministicRandom.Hash(_past.Count, 0x3E2E, _sim.Seed) % 200) - 100, 100);
        // Try the line across, then at an eighth of a turn either way, for dry land at both ends.
        foreach (var (ax, az) in new[] { (px, pz), (px - pz, pz + px), (px + pz, pz - px) })
        {
            var from = EdgeLand(mx, mz, -ax, -az);
            var to = EdgeLand(mx, mz, ax, az);
            if (from == null || to == null) continue;
            // A real crossing: half the map's side from end to end, each end well off the spot (which can lie off the
            // middle, on the line half-way between the towns, when the middle is forest).
            int a = IntMath.Distance(from.Value.X, from.Value.Z, mx, mz), b = IntMath.Distance(to.Value.X, to.Value.Z, mx, mz);
            if (a + b < Math.Min(w.SizeX, w.SizeZ) / 2 || Math.Min(a, b) < MinLeg) continue;
            // Neither end by anyone's town: the herd comes in from the wild for everyone alike.
            int away = Math.Min(w.SizeX, w.SizeZ) / 6;
            bool byTown = false;
            foreach (var (sx, sz) in seats)
                if (IntMath.Distance(from.Value.X, from.Value.Z, sx, sz) < away || IntMath.Distance(to.Value.X, to.Value.Z, sx, sz) < away) byTown = true;
            if (byTown) continue;
            long t = _sim.Tick;
            return new WorldEvent
            {
                Index = _past.Count, Def = def, Tick = t, StartsAt = t + warn, EndsAt = t + warn + def.Ticks, X = mx, Y = my, Z = mz,
                FromX = from.Value.X, FromZ = from.Value.Z, ToX = to.Value.X, ToZ = to.Value.Z,
            };
        }
        return null;
    }

    /// <summary>
    /// Walking from (mx, mz) along (dx, dz) to the map's edge (8 columns in), then back toward (mx, mz) until dry walkable
    /// ground: that column; null if there is none before the middle.
    /// </summary>
    private (int X, int Z)? EdgeLand(int mx, int mz, int dx, int dz)
    {
        var w = _sim.World;
        long len = IntMath.ISqrt((long)dx * dx + (long)dz * dz);
        if (len == 0) return null;
        const int inset = 8;
        int far = 0;
        for (int k = 1; k < w.SizeX + w.SizeZ; k++)
        {
            int x = mx + (int)(dx * k / len), z = mz + (int)(dz * k / len);
            if (x < inset || z < inset || x >= w.SizeX - inset || z >= w.SizeZ - inset) break;
            far = k;
        }
        for (int k = far; k > 0; k--)
        {
            int x = mx + (int)(dx * k / len), z = mz + (int)(dz * k / len);
            int g = Walk.GroundLevel(w, x, z);
            if (g < 2 || w.Get(x, g - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Ice) continue;
            if (_shared != null && !_shared[z * w.SizeX + x]) continue; // the herd walks it: ground joined to the towns
            return (x, z);
        }
        return null;
    }

    /// <summary>
    /// The next band of the herd comes in at its edge, in a loose bunch, holding its ground (it walks on until hurt).
    /// </summary>
    private void Spawn(WorldEvent e)
    {
        var w = _sim.World;
        var beast = e.Def.Beast!;
        int n = Math.Min(BandSize, e.Def.Count - e.Came);
        var band = new List<int>();
        e.Came += n; // whether or not there is room for them all
        for (int r = 0; r <= 6 && band.Count < n; r++)
        for (int dz = -r; dz <= r && band.Count < n; dz++)
        for (int dx = -r; dx <= r && band.Count < n; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r || ((dx + dz) & 1) != 0) continue;
            int x = e.FromX + dx, z = e.FromZ + dz;
            if (!w.InBounds(x, 0, z)) continue;
            int g = Walk.GroundLevel(w, x, z);
            if (g < 2 || w.Get(x, g - 1, z) is BlockType.Water or BlockType.Lava) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, beast.Id, x, z, g);
            if (id <= 0) continue;
            int i = _sim.Units.IndexOf(id);
            _sim.Units.Stance[i] = UnitStance.Hold;
            e.HerdIds.Add(id);
            band.Add(id);
            e.HerdStage.Add(0);
            e.HerdHp.Add(_sim.Units.Hp[i]);
            e.HerdAngry.Add(0);
        }
        e.Left = e.HerdIds.Count;
        if (band.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, band.ToArray(), e.X, e.Z));
    }

    /// <summary>
    /// The herd each tick: the dead and the beaten are counted off; a hurt beast and those near it turn on whoever hurt it;
    /// the rest walk on to the middle, then to the far edge, and leave the map there.
    /// </summary>
    private void StepHerd(WorldEvent e)
    {
        var u = _sim.Units;
        long t = _sim.Tick;
        if (e.Came < e.Def.Count && (t - e.StartsAt) % BandTicks == 0) Spawn(e);
        for (int k = e.HerdIds.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(e.HerdIds[k]);
            if (i < 0 || u.Hp[i] <= 0 || u.Owner[i] != Simulation.WildPlayer)
            {
                e.Hunted++;
                RemoveBeast(e, k);
            }
        }
        e.Left = e.HerdIds.Count;
        // Hurt ones turn the herd near them on whoever did it.
        for (int k = 0; k < e.HerdIds.Count; k++)
        {
            int i = u.IndexOf(e.HerdIds[k]);
            int hp = u.Hp[i];
            bool hurt = hp < e.HerdHp[k];
            e.HerdHp[k] = hp;
            if (!hurt) continue;
            int foe = Hunter(i);
            if (foe < 0) continue;
            var turn = new List<int>();
            for (int j = 0; j < e.HerdIds.Count; j++)
            {
                int b = u.IndexOf(e.HerdIds[j]);
                if (e.HerdAngry[j] > t && j != k) continue;
                if (IntMath.Distance(u.X[b].FloorToInt(), u.Z[b].FloorToInt(), u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > AngryReach) continue;
                u.Stance[b] = UnitStance.Aggressive;
                e.HerdAngry[j] = t + AngryTicks;
                turn.Add(e.HerdIds[j]);
            }
            if (turn.Count > 0) _sim.Issue(new AttackCommand(Simulation.WildPlayer, turn.ToArray(), u.Id[foe]));
        }
        if (t % Tps != 0) return;
        // The calm walk on, by stage: to the middle, then to the far edge; there they leave.
        var walk0 = new List<int>();
        var walk1 = new List<int>();
        for (int k = e.HerdIds.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(e.HerdIds[k]);
            if (e.HerdAngry[k] > t) continue;
            if (e.HerdAngry[k] != 0)
            {
                e.HerdAngry[k] = 0;
                u.Stance[i] = UnitStance.Hold;
                u.ClearCombat(i);
                u.Order[i] = UnitOrder.Idle;
            }
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (e.HerdStage[k] == 0 && IntMath.Distance(x, z, e.X, e.Z) <= ArriveReach) e.HerdStage[k] = 1;
            if (e.HerdStage[k] == 1 && IntMath.Distance(x, z, e.ToX, e.ToZ) <= ArriveReach)
            {
                u.RemoveAt(i);
                RemoveBeast(e, k);
                continue;
            }
            if (u.Order[i] != UnitOrder.Idle) continue;
            (e.HerdStage[k] == 0 ? walk0 : walk1).Add(e.HerdIds[k]);
        }
        e.Left = e.HerdIds.Count;
        if (walk0.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, walk0.ToArray(), e.X, e.Z));
        if (walk1.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, walk1.ToArray(), e.ToX, e.ToZ));
    }

    /// <summary>Who hurt beast i: the unit that hit it last tick, else the nearest unit of a player within 12 columns; -1.</summary>
    private int Hunter(int i)
    {
        var u = _sim.Units;
        int by = u.HitBy[i] != 0 ? u.IndexOf(u.HitBy[i]) : -1;
        if (by >= 0 && u.Hp[by] > 0 && u.Owner[by] < Simulation.WildPlayer) return by;
        int best = -1;
        long bestD = 12L * 12 + 1;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] >= Simulation.WildPlayer || u.Hp[j] <= 0 || u.Aboard[j] != 0) continue;
            long dx = (u.X[j] - u.X[i]).FloorToInt(), dz = (u.Z[j] - u.Z[i]).FloorToInt();
            long d = dx * dx + dz * dz;
            if (d < bestD) (bestD, best) = (d, j);
        }
        return best;
    }

    private static void RemoveBeast(WorldEvent e, int k)
    {
        e.HerdIds.RemoveAt(k);
        e.HerdStage.RemoveAt(k);
        e.HerdHp.RemoveAt(k);
        e.HerdAngry.RemoveAt(k);
    }

    /// <summary>The herd leaves the map: every beast of it still on the land.</summary>
    private void Leave(WorldEvent e, bool all)
    {
        var u = _sim.Units;
        for (int k = e.HerdIds.Count - 1; k >= 0; k--)
        {
            int i = u.IndexOf(e.HerdIds[k]);
            if (i >= 0 && u.Owner[i] == Simulation.WildPlayer) u.RemoveAt(i);
            if (all) RemoveBeast(e, k);
        }
        e.Left = e.HerdIds.Count;
    }

    // --- A travelling fair -------------------------------------------------------------------------

    /// <summary>The fair open now, or null.</summary>
    public WorldEvent? Fair => Current is { On: true } e && e.Def.Kind == WorldEventKind.Fair ? e : null;

    /// <summary>True if the player has a unit at the open fair (within its radius, on land).</summary>
    public bool AtFair(int player)
    {
        if (Fair is not { } f) return false;
        var u = _sim.Units;
        long r2 = (long)f.Def.Radius * f.Def.Radius;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            long dx = u.X[i].FloorToInt() - f.X, dz = u.Z[i].FloorToInt() - f.Z;
            if (dx * dx + dz * dz <= r2) return true;
        }
        return false;
    }

    /// <summary>Why the player cannot trade a lot of the offer at the fair now, or <see cref="FairResult.Ok"/>.</summary>
    public FairResult CheckFair(int player, int offer)
    {
        if (Fair is not { } f) return FairResult.NoFair;
        if ((uint)offer >= (uint)f.Stock.Length || f.Stock[offer] <= 0) return FairResult.SoldOut;
        if (player < 0 || player >= Simulation.WildPlayer || !AtFair(player)) return FairResult.NobodyThere;
        var give = f.Def.Offers[offer].Give;
        return _sim.Economy.Stock(player, give.Good) >= give.Amount ? FairResult.Ok : FairResult.CannotPay;
    }

    /// <summary>The player trades lots of an offer at the fair, one at a time while they can.</summary>
    internal void Apply(FairTradeCommand c)
    {
        int lots = Math.Clamp(c.Lots, 1, FairTradeCommand.MaxLots);
        for (int n = 0; n < lots; n++)
        {
            if (CheckFair(c.PlayerId, c.Offer) != FairResult.Ok) return;
            var f = Fair!;
            var o = f.Def.Offers[c.Offer];
            _sim.Economy.TakeNear(c.PlayerId, o.Give.Good, o.Give.Amount, f.X, f.Z);
            if (_sim.Economy.NearestStorage(c.PlayerId, f.X, f.Z) is { } store) store.Stock[(int)o.Get.Good] += o.Get.Amount;
            f.Stock[c.Offer]--;
            f.Traded[c.PlayerId]++;
            f.Left = Sum(f.Stock);
        }
    }

    // --- Helpers -----------------------------------------------------------------------------------

    /// <summary>The players told of events: those still in the match (with no match, everyone with a town hall).</summary>
    public List<int> Players()
    {
        var list = new List<int>();
        var match = _sim.Match;
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (match.Players.Count > 0 ? match.InPlay(p) : _sim.Economy.TownHall(p) != null) list.Add(p);
        return list;
    }
}
