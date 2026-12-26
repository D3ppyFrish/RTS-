using System.Linq;
using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a kraken is doing (see <c>MonsterSystem.Kraken.cs</c>).</summary>
public enum KrakenState : byte
{
    /// <summary>Asleep in its deep until its first hunt.</summary>
    Slumber,
    /// <summary>Swimming after a player's boat under the water, where nothing reaches it.</summary>
    Hunting,
    /// <summary>Its arms breaking the surface in a ring round its prey: whatever is still in the ring when they close is gripped.</summary>
    Rising,
    /// <summary>Holding a boat fast in its arms, crushing it, until it drags it under or is beaten off.</summary>
    Gripping,
    /// <summary>Up at the surface lashing about after a miss or after being beaten off, before it dives.</summary>
    Thrashing,
    /// <summary>Gone under and swimming home to its deep.</summary>
    Diving,
    /// <summary>Lying in its deep between hunts, healing.</summary>
    Resting,
}

/// <summary>A kraken out at sea: its deep (a lair with <see cref="LairDef.Kraken"/>), the beast itself and its hunt.</summary>
public sealed class Kraken
{
    internal Kraken(Lair lair, int unit)
    {
        Lair = lair;
        Unit = unit;
    }

    /// <summary>Its deep: the lair whose reward, hoard and relic go to whoever kills it.</summary>
    public Lair Lair { get; }
    /// <summary>The kraken (a unit id).</summary>
    public int Unit { get; }
    /// <summary>What it is doing now.</summary>
    public KrakenState State { get; internal set; }
    /// <summary>The tick it began doing it.</summary>
    public long Since { get; internal set; }
    /// <summary>The tick it next sets out on a hunt (asleep or resting).</summary>
    public long NextHunt { get; internal set; }
    /// <summary>The tick the hunt out now gives up, or 0.</summary>
    public long HuntEnds { get; internal set; }
    /// <summary>The boat (a unit id) it hunts or rises round now, or 0.</summary>
    public int Prey { get; internal set; }
    /// <summary>The boat (a unit id) it holds now, or 0.</summary>
    public int Gripped { get; internal set; }
    /// <summary>The middle of the ring its arms rose in (blocks), while it rises, grips or thrashes.</summary>
    public Fix64 RiseX { get; internal set; }
    public Fix64 RiseZ { get; internal set; }
    /// <summary>Boats it has dragged under on this hunt, and in all.</summary>
    public int Dragged { get; internal set; }
    public int Sunk { get; internal set; }
    /// <summary>Times it was beaten off a boat it held, and times its prey got out of the ring.</summary>
    public int BeatenOff { get; internal set; }
    public int Missed { get; internal set; }
    /// <summary>Times its prey got out of the ring on the hunt out now: at <see cref="KrakenDef.Misses"/> it gives up.</summary>
    public int HuntMissed { get; internal set; }
    /// <summary>Times its free arms lashed a boat coming to the rescue.</summary>
    public int Lashes { get; internal set; }
    /// <summary>It has been killed: nothing more happens here.</summary>
    public bool Done { get; internal set; }
    /// <summary>It has once been hurt to its flee mark and gone home to heal: next time it fights to the death.</summary>
    public bool Fled { get; internal set; }
    /// <summary>Everyone has been told it is about to wake (before its first hunt).</summary>
    public bool Stirred { get; internal set; }
    // Its hit points as it broke the surface: what it has taken since counts towards beating it off.
    internal int HpAtRise;
    internal long NextLash;
    // The column it was last sent after, so the way over the water is not worked out again every second.
    internal int ChaseX = -1, ChaseZ = -1;
}

/// <summary>
/// The kraken (<see cref="LairDef.Kraken"/>; see "The kraken" under Monsters and taming in docs/rules.md): the deep sea's
/// monster, which hunts the players' boats.
/// <list type="bullet">
/// <item><b>Its deep</b> (<see cref="PlaceKrakens"/>): placed after everything else, a column of open sea (no river: it is
/// deep-draft, <see cref="UnitDef.Deep"/>) with <see cref="KrakenOpenWater"/> columns of water all round it, joined to at
/// least <see cref="KrakenMinSea"/> columns of deep water, <see cref="KrakenStartGap"/> from every start. A map with no such
/// sea has none. Its deep is not one of <see cref="Lairs"/>: no army or computer player walks to it.</item>
/// <item><b>Under the water</b> (<see cref="UnitStore.Delving"/>): asleep, hunting, diving and resting it is out of
/// everyone's reach, fights nobody and is drawn as a shadow and a wake.</item>
/// <item><b>The hunt</b>: from <see cref="KrakenDef.FirstTicks"/> (everyone with a boat or a dock warned
/// <see cref="KrakenWarnSeconds"/> before), it goes after the players' boat nearest it by deep water within
/// <see cref="KrakenDef.Range"/> of its deep; the boat's owner is told. Once within <see cref="KrakenDef.Radius"/> less one
/// of it, it <b>rises</b>: its arms break the surface in a ring of <see cref="KrakenDef.Radius"/> round the boat, and after
/// <see cref="KrakenDef.RiseTicks"/> they close on the boat still in the ring nearest its middle (the prey first). A boat
/// that got out is <b>missed</b>: the kraken thrashes at the surface for <see cref="KrakenDef.ThrashTicks"/>, then hunts
/// on.</item>
/// <item><b>The grip</b>: the boat is held fast (it does not sail), takes <see cref="KrakenDef.Crush"/> a second, and its
/// other enemy boats within <see cref="KrakenDef.LashReach"/> are lashed for <see cref="KrakenDef.Lash"/> every
/// <see cref="KrakenDef.LashTicks"/>. After <see cref="KrakenDef.GripTicks"/> it <b>drags the boat under</b> with whoever
/// is aboard, and half of what it carried goes on the deep's hoard. Then it dives and hunts on, until it has dragged
/// <see cref="KrakenDef.Hunger"/> boats under or the hunt has lasted <see cref="KrakenDef.GiveUpTicks"/>.</item>
/// <item><b>Fighting it</b>: up at the surface (rising, gripping, thrashing) it can be hit, and takes
/// <see cref="KrakenDef.OpenPercent"/> percent more from every hit. Dealt <see cref="KrakenDef.Break"/> since it rose, it lets
/// go and thrashes at the surface (<b>beaten off</b>), then dives and hunts on; the first time it is brought to
/// <see cref="KrakenDef.FleePercent"/> percent of its hit points it lets go and goes home at once (<see cref="Kraken.Fled"/>),
/// and after that it fights to the death. Home, it rests <see cref="KrakenDef.RestTicks"/>, healing <see cref="KrakenDef.Heal"/> a
/// second.</item>
/// <item><b>The prize</b>: whoever kills it takes the deep's reward and hoard (as any lair's, see <see cref="Clear"/>; it
/// cannot be tamed), and the relic it bears (<see cref="KrakenDef.Relic"/>) floats where it died.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from every start a kraken's deep lies at least.</summary>
    public const int KrakenStartGap = 110;
    /// <summary>Columns of water all round a kraken's deep, every way (it lies out in the open sea, not by a shore).</summary>
    public const int KrakenOpenWater = 6;
    /// <summary>The fewest columns of deep water joined to a kraken's deep.</summary>
    public const int KrakenMinSea = 3000;
    /// <summary>Seconds before its first hunt that everyone with a boat or a dock is warned.</summary>
    public const int KrakenWarnSeconds = 60;
    /// <summary>Columns from its deep within which a kraken going home is home.</summary>
    public const int KrakenHomeReach = 3;
    /// <summary>Seconds after it is placed in test mode that a kraken hunts.</summary>
    public const int KrakenRouseSeconds = 5;
    /// <summary>Columns from where it rises within which a player's units have to be for the player to hear it was beaten off.</summary>
    public const int KrakenTellRadius = 40;

    private readonly List<Kraken> _krakens = new();
    private readonly List<(int Boat, long Tick)> _draggedUnder = new();

    /// <summary>Every kraken, in the order they were placed.</summary>
    public IReadOnlyList<Kraken> Krakens => _krakens;

    // The deeps marked at match setup whose kraken is not in the world yet: the monster's index in ContentDb.WildMonsters,
    // the deep's column and the tick it may come (a minute before its first hunt, with the warning; it comes once a boat is
    // within its hunting range, see KrakensCome). Until then nothing of it is
    // in the world, so a match is played as it would be without it (no unit to shift the others' ids), as the skin hollows are.
    private readonly List<(int Monster, int X, int Z, long At)> _comingKrakens = new();

    /// <summary>The krakens' deeps marked at match setup that are not in the world yet: column and the tick it comes.</summary>
    public IEnumerable<(int X, int Z, long At)> ComingKrakens => _comingKrakens.Select(c => (c.X, c.Z, c.At));

    /// <summary>Boats krakens dragged under lately (the boat's unit id and the tick), oldest first, for the game to draw sinking.</summary>
    public IReadOnlyList<(int Boat, long Tick)> DraggedUnder => _draggedUnder;

    /// <summary>The kraken that is unit i, or null if it is not one.</summary>
    public Kraken? KrakenOf(int i)
    {
        if (_krakens.Count == 0 || (uint)i >= (uint)U.Count) return null;
        int id = U.Id[i];
        foreach (var k in _krakens)
            if (k.Unit == id && !k.Done) return k;
        return null;
    }

    /// <summary>The kraken holding boat i fast, or null if none is.</summary>
    public Kraken? GripOn(int i)
    {
        if (_krakens.Count == 0 || (uint)i >= (uint)U.Count) return null;
        int id = U.Id[i];
        foreach (var k in _krakens)
            if (!k.Done && k.State == KrakenState.Gripping && k.Gripped == id) return k;
        return null;
    }

    /// <summary>True if boat i is held fast in a kraken's arms (it does not sail).</summary>
    public bool Gripped(int i) => GripOn(i) != null;

    /// <summary>True if the kraken is up at the surface, where it can be hit (rising, gripping or thrashing).</summary>
    public static bool Surfaced(Kraken k) => k.State is KrakenState.Rising or KrakenState.Gripping or KrakenState.Thrashing;

    /// <summary>A hit's damage on unit t: more while it is a kraken up at the surface.</summary>
    internal int KrakenOpened(int t, int damage)
    {
        if (damage <= 0 || _krakens.Count == 0 || KrakenOf(t) is not { } k || !Surfaced(k)) return damage;
        return damage * (100 + k.Lair.Monster.Lair!.Kraken!.OpenPercent) / 100;
    }

    /// <summary>
    /// Match setup, after everything else: the krakens' deeps, for each monster with <see cref="LairDef.Kraken"/> in data
    /// order, <see cref="LairDef.Count"/> of them for each 512 by 512 blocks of map (<see cref="WildCount"/>), each on a column
    /// of open sea that <see cref="KrakenSite"/> takes. A map with no such sea has none. Returns the krakens placed. With
    /// <paramref name="later"/> (a match's setup) each deep is only marked, its kraken coming into the world no sooner than a
    /// minute before its first hunt and only once a boat is within its hunting range (<see cref="ComingKrakens"/>), so a match
    /// in which nobody sails its sea is the one it would be without it.
    /// </summary>
    public List<Kraken> PlaceKrakens(bool later = false)
    {
        var placed = new List<Kraken>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            if (monster.Lair!.Kraken == null) continue;
            int count = WildCount(monster.Lair.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x6B7A4E3DUL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < count; n++)
            for (int t = 0; t < 4 * WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (!KrakenSite(x, z)) continue;
                if (later)
                {
                    var def = monster.Lair.Kraken;
                    _comingKrakens.Add((k, x, z, Math.Max(1, def.FirstTicks - KrakenWarnSeconds * Simulation.TicksPerSecond)));
                }
                else if (PlaceKraken(monster, x, z) is { } kraken) placed.Add(kraken);
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// True if a kraken's deep can go at column (x, z): open sea (not river) with water a deep-draft boat floats on
    /// <see cref="KrakenOpenWater"/> columns every way, joined to at least <see cref="KrakenMinSea"/> columns of it, at least
    /// <see cref="KrakenStartGap"/> from every start and <see cref="WildGap"/> from every other kraken's deep.
    /// </summary>
    public bool KrakenSite(int x, int z)
    {
        var boats = _sim.Boats;
        if (!World.InBounds(x, 0, z) || !boats.Navigable(x, z) || boats.River(x, z)) return false;
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < KrakenStartGap) return false;
        foreach (var other in _krakens)
            if (IntMath.Distance(x, z, other.Lair.X, other.Lair.Z) < WildGap) return false;
        foreach (var c in _comingKrakens)
            if (IntMath.Distance(x, z, c.X, c.Z) < WildGap) return false;
        int y = boats.FloatLevel(x, z);
        for (int dz = -KrakenOpenWater; dz <= KrakenOpenWater; dz++)
        for (int dx = -KrakenOpenWater; dx <= KrakenOpenWater; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (!World.InBounds(cx, 0, cz) || !boats.Navigable(cx, cz) || boats.River(cx, cz) || boats.FloatLevel(cx, cz) != y) return false;
        }
        var ways = boats.WaysTo(x, z, deep: true);
        return ways != null && ways.CountUpTo(KrakenMinSea) >= KrakenMinSea;
    }

    /// <summary>A kraken of the monster in a deep at (x, z) (open water: see <see cref="KrakenSite"/>); null if it cannot go there.</summary>
    public Kraken? PlaceKraken(UnitDef monster, int x, int z)
    {
        if (monster.Lair?.Kraken is not { } def) throw new ArgumentException($"'{monster.Id}' keeps no deep", nameof(monster));
        if (!World.InBounds(x, 0, z) || !_sim.Boats.Navigable(x, z)) return null;
        int y = _sim.Boats.FloatLevel(x, z);
        int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, x, z);
        if (id <= 0) return null;
        var lair = new Lair(_nextId++, monster, x, y, z);
        lair.PackIds.Add(id);
        var kraken = new Kraken(lair, id) { State = KrakenState.Slumber, Since = _sim.Tick, NextHunt = Math.Max(_sim.Tick + Simulation.TicksPerSecond, def.FirstTicks) };
        int i = U.IndexOf(id);
        U.Delving[i] = true;
        if (def.Relic is { } relic)
        {
            U.Relic[i] = (short)(relic.Index + 1);
            U.Hp[i] += relic.Hp;
        }
        _krakens.Add(kraken);
        return kraken;
    }

    /// <summary>A kraken asleep or resting hunts <see cref="KrakenRouseSeconds"/> from now instead (test mode).</summary>
    public void RouseKraken(Kraken k)
    {
        if (k.Done || k.State is not (KrakenState.Slumber or KrakenState.Resting)) return;
        k.NextHunt = Math.Min(k.NextHunt, _sim.Tick + KrakenRouseSeconds * Simulation.TicksPerSecond);
        k.Stirred = true;
    }

    // The krakens whose tick has come rise from their deeps into the world (marked at setup: PlaceKrakens), each once a
    // boat sails within its hunting range: until then it sleeps on where nothing of it is in the world. One that comes
    // late warns everyone a minute before its first hunt all the same.
    private void KrakensCome(long tick)
    {
        if (tick % Simulation.TicksPerSecond != 0) return;
        for (int n = 0; n < _comingKrakens.Count; n++)
        {
            var (k, x, z, at) = _comingKrakens[n];
            var monster = _sim.Content.WildMonsters[k];
            if (tick < at || PreyNear(x, z, x, z, monster.Lair!.Kraken!.Range) < 0) continue;
            _comingKrakens.RemoveAt(n--);
            if (PlaceKraken(monster, x, z) is { } kraken)
                kraken.NextHunt = Math.Max(kraken.NextHunt, tick + KrakenWarnSeconds * Simulation.TicksPerSecond);
        }
    }

    // Each tick, for each kraken: its hunt, rise, grip and dive.
    private void StepKrakens()
    {
        var u = U;
        long tick = _sim.Tick;
        foreach (var k in _krakens)
        {
            if (k.Done) continue;
            int i = u.IndexOf(k.Unit);
            if (i < 0 || !IsWild(i) || u.Hp[i] <= 0)
            {
                // Killed: its deep is cleared (its reward and hoard to whoever killed it; the relic falls where it died).
                k.Done = true;
                k.Gripped = k.Prey = 0;
                k.Lair.PackIds.Clear();
                if (!k.Lair.Cleared) Clear(k.Lair);
                continue;
            }
            var def = k.Lair.Monster.Lair!.Kraken!;
            u.Delving[i] = !Surfaced(k);
            bool second = (tick + k.Unit) % Simulation.TicksPerSecond == 0;
            switch (k.State)
            {
                case KrakenState.Slumber or KrakenState.Resting: Lurk(k, def, i, second); break;
                case KrakenState.Hunting: if (second || k.Prey != 0) Stalk(k, def, i, second); break;
                case KrakenState.Rising: Rise(k, def, i); break;
                case KrakenState.Gripping: Grip(k, def, i, second); break;
                case KrakenState.Thrashing: Thrash(k, def, i); break;
                case KrakenState.Diving: if (second) GoHome(k, def, i); break;
            }
            u.Delving[i] = !Surfaced(k);
        }
        if (_draggedUnder.Count > 0 && tick - _draggedUnder[0].Tick > 30 * Simulation.TicksPerSecond) _draggedUnder.RemoveAt(0);
    }

    private void Become(Kraken k, KrakenState state)
    {
        k.State = state;
        k.Since = _sim.Tick;
    }

    // Asleep or resting in its deep: it heals, warns everyone before its first hunt, and sets out when the time comes.
    private void Lurk(Kraken k, KrakenDef def, int i, bool second)
    {
        if (!second) return;
        var u = U;
        long tick = _sim.Tick;
        if (k.State == KrakenState.Resting && def.Heal > 0) u.Hp[i] = Math.Min(_sim.MaxHpOf(i), u.Hp[i] + def.Heal);
        if (!k.Stirred && tick >= k.NextHunt - KrakenWarnSeconds * Simulation.TicksPerSecond)
        {
            k.Stirred = true;
            int seconds = (int)Math.Max(0, (k.NextHunt - tick) / Simulation.TicksPerSecond);
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (AtSea(p)) _sim.Events.Kraken(p, GameEventKind.KrakenStirs, k.Lair.X, k.Lair.Y, k.Lair.Z, k.Unit, k.Lair.Monster.Index, seconds);
        }
        if (tick < k.NextHunt) return;
        int prey = KrakenPrey(k, def, i);
        if (prey < 0)
        {
            k.NextHunt = tick + PreyWait * Simulation.TicksPerSecond / 3; // nothing afloat in reach: it looks again in a while
            return;
        }
        k.HuntEnds = tick + def.GiveUpTicks;
        k.Dragged = 0;
        k.HuntMissed = 0;
        Become(k, KrakenState.Hunting);
        Hunt(k, prey);
    }

    // True if the player has a boat or a dock: they are told the kraken is waking.
    private bool AtSea(int p)
    {
        var u = U;
        for (int j = 0; j < u.Count; j++)
            if (u.Owner[j] == p && u.Hp[j] > 0 && Def(j).IsBoat) return true;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == p && b.Def.Trains.Length > 0 && b.Def.Id == "dock") return true;
        return false;
    }

    // The kraken goes after boat j: its owner is told.
    private void Hunt(Kraken k, int j)
    {
        var u = U;
        int id = u.Id[j];
        if (k.Prey == id) return;
        k.Prey = id;
        k.ChaseX = k.ChaseZ = -1;
        _sim.Events.Kraken(u.Owner[j], GameEventKind.KrakenHunts, u.X[j].FloorToInt(), u.Y[j], u.Z[j].FloorToInt(), id, Def(u.IndexOf(k.Unit)).Index, Def(j).Index);
    }

    /// <summary>
    /// The players' boat kraken k (unit i) goes after: a hostile player's boat within its deep's range, one a deep-draft
    /// swimmer reaches, nearest it by water (ties to the lowest id); -1 if none.
    /// </summary>
    private int KrakenPrey(Kraken k, KrakenDef def, int i) =>
        PreyNear(k.Lair.X, k.Lair.Z, U.X[i].FloorToInt(), U.Z[i].FloorToInt(), def.Range);

    // The boat a kraken from (fx, fz) would go after: the player's boat within range columns of its deep at (lx, lz) it can
    // reach soonest over the deep water (lowest id on a tie); -1 if none.
    private int PreyNear(int lx, int lz, int fx, int fz, int range)
    {
        var u = U;
        var ways = _sim.Boats.WaysTo(fx, fz, deep: true);
        if (ways == null) return -1;
        int best = -1, bestD = int.MaxValue, sx = World.SizeX;
        long range2 = (long)range * range;
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p < 0 || p >= Simulation.WildPlayer || u.Hp[j] <= 0 || !Def(j).IsBoat || !_sim.Truces.Hostile(Simulation.WildPlayer, p)) continue;
            int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
            if (!World.InBounds(x, 0, z)) continue;
            if ((long)(x - lx) * (x - lx) + (long)(z - lz) * (z - lz) > range2) continue;
            int d = ways[z * sx + x];
            // A boat on the river or by the bank, one step off the deep water, is still in reach of its arms.
            if (d < 0) d = NearDeep(ways, x, z);
            if (d < 0 || d > bestD || (d == bestD && best >= 0 && u.Id[j] > u.Id[best])) continue;
            (best, bestD) = (j, d);
        }
        return best;
    }

    // The way over the deep water to within a column of (x, z), plus that step; -1 if there is none.
    private int NearDeep(Ways ways, int x, int z)
    {
        int best = -1, sx = World.SizeX;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if ((dx | dz) == 0 || !World.InBounds(cx, 0, cz)) continue;
            int d = ways[cz * sx + cx];
            if (d >= 0 && (best < 0 || d + 10 < best)) best = d + 10;
        }
        return best;
    }

    // Hunting under the water: after its prey (or a new one), rising once near enough; home once the hunt is over.
    private void Stalk(Kraken k, KrakenDef def, int i, bool second)
    {
        var u = U;
        long tick = _sim.Tick;
        if (Spent(k, def, i)) return;
        int j = k.Prey != 0 ? u.IndexOf(k.Prey) : -1;
        if (j >= 0 && (u.Hp[j] <= 0 || u.Owner[j] >= Simulation.WildPlayer || !_sim.Truces.Hostile(Simulation.WildPlayer, u.Owner[j]))) j = -1;
        if (second)
        {
            if (tick >= k.HuntEnds) { Dive(k); return; }
            // Each second it looks again: a nearer boat may have come by, or its prey got away up the river.
            int prey = KrakenPrey(k, def, i);
            if (prey < 0) { Dive(k); return; }
            if (prey != j && (j < 0 || Distance2(i, prey) < Distance2(i, j))) Hunt(k, j = prey);
            else if (j < 0) Hunt(k, j = prey);
        }
        if (j < 0) return;
        // Near enough: its arms break the surface round the boat.
        Fix64 reach = Fix64.FromInt(def.Radius - 1);
        if (Distance2(i, j) <= reach * reach)
        {
            u.Order[i] = UnitOrder.Idle;
            k.RiseX = u.X[j];
            k.RiseZ = u.Z[j];
            k.HpAtRise = u.Hp[i];
            Become(k, KrakenState.Rising);
            u.Delving[i] = false;
            int tenths = def.RiseTicks * 10 / Simulation.TicksPerSecond;
            foreach (int b in BoatsInRing(k, def))
                _sim.Events.Kraken(u.Owner[b], GameEventKind.KrakenRises, k.RiseX.FloorToInt(), u.Y[b], k.RiseZ.FloorToInt(), u.Id[b], Def(i).Index, tenths);
            return;
        }
        if (!second && u.Order[i] != UnitOrder.Idle) return;
        int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
        if (u.Order[i] == UnitOrder.Idle || Math.Abs(x - k.ChaseX) + Math.Abs(z - k.ChaseZ) >= 2)
        {
            (k.ChaseX, k.ChaseZ) = (x, z);
            _sim.Boats.Chase(i, x, z);
        }
    }

    // Distance squared between units a and b.
    private Fix64 Distance2(int a, int b)
    {
        Fix64 dx = U.X[a] - U.X[b], dz = U.Z[a] - U.Z[b];
        return dx * dx + dz * dz;
    }

    // The hostile players' boats within the ring the kraken rose in, nearest its middle first (ties by id).
    private List<int> BoatsInRing(Kraken k, KrakenDef def)
    {
        var u = U;
        var found = new List<(Fix64 D, int Id, int J)>();
        Fix64 r = Fix64.FromInt(def.Radius);
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p < 0 || p >= Simulation.WildPlayer || u.Hp[j] <= 0 || !Def(j).IsBoat || !_sim.Truces.Hostile(Simulation.WildPlayer, p)) continue;
            Fix64 dx = u.X[j] - k.RiseX, dz = u.Z[j] - k.RiseZ;
            if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r) continue;
            Fix64 d = dx * dx + dz * dz;
            if (d > r * r) continue;
            found.Add((d, u.Id[j], j));
        }
        found.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Id.CompareTo(b.Id));
        var list = new List<int>(found.Count);
        foreach (var f in found) list.Add(f.J);
        return list;
    }

    // Its arms rising: beaten off before they close, or closing on the boat still in the ring (the prey first), or a miss.
    private void Rise(Kraken k, KrakenDef def, int i)
    {
        var u = U;
        if (Spent(k, def, i)) return;
        if (k.HpAtRise - u.Hp[i] >= def.Break)
        {
            LetGo(k, i, 0);
            return;
        }
        if (_sim.Tick - k.Since < def.RiseTicks) return;
        var ring = BoatsInRing(k, def);
        int caught = -1;
        foreach (int b in ring)
            if (u.Id[b] == k.Prey) caught = b;
        if (caught < 0 && ring.Count > 0) caught = ring[0];
        if (caught < 0)
        {
            // Its prey got out of the ring in time: it thrashes at the surface, then hunts on.
            k.Missed++;
            k.HuntMissed++;
            Become(k, KrakenState.Thrashing);
            Tell(k, i, 1);
            return;
        }
        k.Gripped = u.Id[caught];
        k.Prey = k.Gripped;
        k.NextLash = _sim.Tick + def.LashTicks;
        Become(k, KrakenState.Gripping);
        // The boat is pulled in against it: it stops where it is, whatever it was doing.
        u.Order[caught] = UnitOrder.Idle;
        _sim.Events.Kraken(u.Owner[caught], GameEventKind.KrakenGrips, u.X[caught].FloorToInt(), u.Y[caught], u.Z[caught].FloorToInt(), k.Gripped, Def(i).Index, def.GripTicks / Simulation.TicksPerSecond);
    }

    // Holding a boat: crushing it, lashing its fellows, beaten off, or dragging it under at last.
    private void Grip(Kraken k, KrakenDef def, int i, bool second)
    {
        var u = U;
        long tick = _sim.Tick;
        int b = u.IndexOf(k.Gripped);
        if (b < 0 || u.Hp[b] <= 0 || !_sim.Truces.Hostile(Simulation.WildPlayer, u.Owner[b]))
        {
            // Crushed to pieces in its arms, or sunk by someone else: down it goes all the same.
            if (b >= 0 && u.Hp[b] <= 0 || b < 0) Drowned(k, def, i, -1);
            else LetGo(k, i, 0);
            return;
        }
        if (Spent(k, def, i)) return;
        if (k.HpAtRise - u.Hp[i] >= def.Break)
        {
            LetGo(k, i, 0);
            return;
        }
        u.Order[b] = UnitOrder.Idle;
        if (tick - k.Since >= def.GripTicks)
        {
            Drowned(k, def, i, b);
            return;
        }
        if (second && def.Crush > 0) _sim.Combat.Crush(b, def.Crush);
        if (tick >= k.NextLash)
        {
            k.NextLash = tick + def.LashTicks;
            Lash(k, def, i, b);
        }
    }

    // Its free arms lash the nearest other enemy boat within reach (those coming to the rescue).
    private void Lash(Kraken k, KrakenDef def, int i, int held)
    {
        var u = U;
        if (def.Lash <= 0) return;
        int best = -1;
        Fix64 bestD = Fix64.MaxValue, reach = Fix64.FromInt(def.LashReach);
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (j == held || p < 0 || p >= Simulation.WildPlayer || u.Hp[j] <= 0 || !Def(j).IsBoat || !_sim.Truces.Hostile(Simulation.WildPlayer, p)) continue;
            Fix64 d = Distance2(i, j);
            if (d > reach * reach || d > bestD || (d == bestD && best >= 0 && u.Id[j] > u.Id[best])) continue;
            (best, bestD) = (j, d);
        }
        if (best < 0) return;
        _sim.Combat.Crush(best, def.Lash);
        k.Lashes++;
    }

    // The boat goes under with whoever is aboard; half its cargo goes on the deep's hoard. Then the kraken dives and hunts on.
    private void Drowned(Kraken k, KrakenDef def, int i, int b)
    {
        var u = U;
        if (b >= 0)
        {
            if (u.CarryAmount[b] > 0) k.Lair.Hoard[(int)u.Carry[b]] += u.CarryAmount[b] / 2;
            _sim.Events.Kraken(u.Owner[b], GameEventKind.KrakenDragsDown, u.X[b].FloorToInt(), u.Y[b], u.Z[b].FloorToInt(), k.Gripped, Def(i).Index, Def(b).Index);
            _sim.Combat.Crush(b, Math.Max(1, u.Hp[b]) + 1000);
        }
        _draggedUnder.Add((k.Gripped, _sim.Tick));
        if (_draggedUnder.Count > 16) _draggedUnder.RemoveAt(0);
        k.Gripped = k.Prey = 0;
        k.Dragged++;
        k.Sunk++;
        if (k.Dragged >= def.Hunger || _sim.Tick >= k.HuntEnds) Dive(k);
        else Become(k, KrakenState.Hunting);
    }

    // Beaten off (0), its prey got away (1) or hurt too badly (2): the players with units near hear of it.
    private void Tell(Kraken k, int i, int how)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        Span<bool> told = stackalloc bool[Simulation.WildPlayer];
        long r2 = (long)KrakenTellRadius * KrakenTellRadius;
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p < 0 || p >= Simulation.WildPlayer || told[p] || u.Hp[j] <= 0) continue;
            long dx = u.X[j].FloorToInt() - x, dz = u.Z[j].FloorToInt() - z;
            if (dx * dx + dz * dz > r2) continue;
            told[p] = true;
            _sim.Events.Kraken(p, GameEventKind.KrakenBeatenOff, x, u.Y[i], z, k.Unit, Def(i).Index, how);
        }
    }

    // It lets go of what it holds and thrashes at the surface (still open to blows) before it dives and hunts on.
    private void LetGo(Kraken k, int i, int how)
    {
        k.Gripped = 0;
        k.BeatenOff++;
        Become(k, KrakenState.Thrashing);
        Tell(k, i, how);
    }

    // Hurt to its flee mark the first time: it lets go at once and goes home to heal. After that it fights to the death.
    private bool Spent(Kraken k, KrakenDef def, int i)
    {
        if (k.Fled || (long)U.Hp[i] * 100 > (long)_sim.MaxHpOf(i) * def.FleePercent) return false;
        k.Fled = true;
        bool held = k.State is KrakenState.Gripping or KrakenState.Rising;
        k.Gripped = 0;
        if (held) k.BeatenOff++;
        Tell(k, i, 2);
        Dive(k);
        return true;
    }

    // Thrashing at the surface: then it hunts on, or goes home if the hunt is over.
    private void Thrash(Kraken k, KrakenDef def, int i)
    {
        if (Spent(k, def, i)) return;
        if (_sim.Tick - k.Since < def.ThrashTicks) return;
        // Missed too often, it gives up: boats that keep slipping its arms are not worth the hunt (it used to rise
        // round the same fishing boat every few seconds for the whole hunt).
        if (_sim.Tick >= k.HuntEnds || k.HuntMissed >= def.Misses) Dive(k);
        else Become(k, KrakenState.Hunting);
    }

    // It goes under and swims home.
    private void Dive(Kraken k)
    {
        k.Prey = k.Gripped = 0;
        k.ChaseX = k.ChaseZ = -1;
        Become(k, KrakenState.Diving);
        int i = U.IndexOf(k.Unit);
        if (i >= 0)
        {
            U.Delving[i] = true;
            _sim.Boats.Steer(i, k.Lair.X, k.Lair.Z);
        }
    }

    // Swimming home: once there it rests and heals before its next hunt.
    private void GoHome(Kraken k, KrakenDef def, int i)
    {
        var u = U;
        int dx = u.X[i].FloorToInt() - k.Lair.X, dz = u.Z[i].FloorToInt() - k.Lair.Z;
        if (dx * dx + dz * dz <= KrakenHomeReach * KrakenHomeReach || u.Order[i] == UnitOrder.Idle && _sim.Tick - k.Since > 10 * Simulation.TicksPerSecond)
        {
            u.Order[i] = UnitOrder.Idle;
            k.NextHunt = _sim.Tick + def.RestTicks;
            Become(k, KrakenState.Resting);
            return;
        }
        if (u.Order[i] == UnitOrder.Idle) _sim.Boats.Steer(i, k.Lair.X, k.Lair.Z);
    }

    // Hash of the krakens (the beasts themselves are units and hash with them).
    private void HashComingKrakens(Action<long> mix)
    {
        mix(_comingKrakens.Count);
        foreach (var (k, x, z, at) in _comingKrakens) { mix(k); mix(x); mix(z); mix(at); }
    }

    private void HashKrakens(Action<long> mix)
    {
        mix(_krakens.Count);
        foreach (var k in _krakens)
        {
            mix(k.Lair.Id); mix(k.Lair.X); mix(k.Lair.Z); mix(k.Lair.Cleared ? 1 : 0); mix(k.Lair.ClearedBy); mix(k.Lair.LastBeatenBy);
            foreach (int n in k.Lair.Hoard) mix(n);
            mix(k.Unit); mix((int)k.State); mix(k.Since); mix(k.NextHunt); mix(k.HuntEnds); mix(k.Prey); mix(k.Gripped);
            mix(k.RiseX.Raw); mix(k.RiseZ.Raw); mix(k.Dragged); mix(k.Sunk); mix(k.BeatenOff); mix(k.Missed); mix(k.HuntMissed); mix(k.Done ? 1 : 0);
            mix(k.Stirred ? 1 : 0); mix(k.Fled ? 1 : 0); mix(k.HpAtRise); mix(k.NextLash); mix(k.ChaseX); mix(k.ChaseZ); mix(k.Lashes);
        }
        mix(_draggedUnder.Count);
        foreach (var (b, t) in _draggedUnder) { mix(b); mix(t); }
    }
}
