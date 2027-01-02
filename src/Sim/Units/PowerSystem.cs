using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a faction's power can or cannot be called down (see <see cref="PowerSystem.CanCall(int, int, int)"/>).</summary>
public enum PowerResult
{
    Ok,
    /// <summary>The player's faction has no power, or the player is out.</summary>
    NoPower,
    /// <summary>Too early in the match (<see cref="PowerSystem.WakeTicks"/>).</summary>
    Asleep,
    /// <summary>Not charged yet.</summary>
    NotCharged,
    /// <summary>The player's last one is still coming down or still working.</summary>
    Busy,
    /// <summary>The spot is off the map, or (with fog of war) not in the player's sight now.</summary>
    NotSeen,
}

/// <summary>
/// Faction powers (see "Faction powers" in docs/rules.md): every faction has one spectacular move (<see cref="PowerDef"/>,
/// <c>"power"</c> in <c>data/factions.json</c>), charged by playing the faction its own way: the Settlers by their soldiers'
/// deeds, the Orcs by kills and tamed beasts, the Deepfolk by hatching and losing brood, the Elves by their archers' shots,
/// the Dwarves by the blows they take (the grudges they bear), the Reptilians by fighting in the water, Clan Kage by honour,
/// the Fey by the mana they spend. Once it is full (<see cref="Full"/>) and the match is <see cref="WakeTicks"/> old, its
/// player calls it down on a spot they see (<see cref="PowerCommand"/>). Everyone is warned at once, and sees a ring where it
/// will land, for the power's <see cref="PowerDef.WarnTicks"/>; then it lands, and its charge starts again from nothing. A
/// power that finds nothing to work on where it lands (no trees, no soft ground) gives its charge back. Each power has a
/// counter, said where it lands below.
/// <para>
/// Auto-cast (<see cref="PowerAutoCommand"/>): the player's power is called down by itself, the moment it is charged, on the
/// best spot it sees (<see cref="BestSpot"/>), as computer players call theirs.
/// </para>
/// </summary>
public sealed class PowerSystem
{
    /// <summary>Charge points that fill a power.</summary>
    public const int Full = 1000;
    // Charge is kept in hundredths of a point, so that a rate per 100 hit points adds up exactly.
    private const long FullHundredths = Full * 100L;
    /// <summary>Ticks into the match before any power can be called: 8 minutes. Settable for tests and test mode.</summary>
    public int WakeTicks { get; set; } = 8 * 60 * Simulation.TicksPerSecond;

    /// <summary>The Hour of Legends: percent less its units take inside the banner's ring.</summary>
    public const int LegendsGuard = 25;
    /// <summary>The Hour of Legends: columns round the banner within which it can be torn down.</summary>
    public const int BannerReach = 3;
    /// <summary>The Beast-King's roar: an enemy within this many columns of a hero of its own side holds firm.</summary>
    public const int HeroSteadies = 8;
    /// <summary>The hive eruption: columns round each of the brood that its burst strikes.</summary>
    public const int BurstReach = 2;
    /// <summary>Ticks the struck are knocked down (the hive's burst, the swamp's rising): 1.5 seconds.</summary>
    public const int DownTicks = 30;
    /// <summary>Levels up or down from the spot a power reaches.</summary>
    public const int Height = 6;
    /// <summary>Columns of each chasm of Crack the Earth either side of the spot: the length of a group chasm of three.</summary>
    public const int CrackHalf = 8;

    /// <summary>A power called down: whose, which, where, and when it lands and ends.</summary>
    public sealed class Call
    {
        public int Owner { get; internal set; }
        public PowerKind Kind { get; internal set; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int Z { get; internal set; }
        public int Radius { get; internal set; }
        public long Called { get; internal set; }
        public long Lands { get; internal set; }
        public long Ends { get; internal set; }
        /// <summary>It has landed (and works until <see cref="Ends"/>).</summary>
        public bool Landed { get; internal set; }
        /// <summary>What it did when it landed: units struck, healed, put to sleep or made, columns flooded, chasms opened.</summary>
        public int Count { get; internal set; }
        /// <summary>The Hour of Legends' banner was torn down by the enemy.</summary>
        public bool TornDown { get; internal set; }
    }

    private readonly Simulation _sim;
    private readonly long[] _charge = new long[Simulation.WildPlayer];
    private readonly bool[] _auto = new bool[Simulation.WildPlayer];
    private readonly List<Call> _calls = new();
    // Units a power made (by id): when each goes back where it came from.
    private readonly SortedDictionary<int, long> _summoned = new();
    // Units blooded by the Beast-King's roar (by id): until when, and how much harder they strike.
    private readonly SortedDictionary<int, (long Until, int Percent)> _blooded = new();
    // The last few calls that ended, for the game to draw their last moments; not part of the state.
    private readonly List<Call> _ended = new();

    public PowerSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>Powers called down since the match began.</summary>
    public int Called { get; private set; }
    /// <summary>Powers that landed since the match began (a call whose caller went out before it landed does not).</summary>
    public int Landings { get; private set; }
    /// <summary>Units struck, put to flight, put to sleep or knocked down by powers.</summary>
    public int Struck { get; private set; }
    /// <summary>Units healed or rallied by powers.</summary>
    public int Aided { get; private set; }
    /// <summary>Units powers made (brood, treants).</summary>
    public int Made { get; private set; }
    /// <summary>Hour of Legends banners torn down.</summary>
    public int TornDown { get; private set; }

    /// <summary>Calls coming down or working now, oldest first.</summary>
    public IReadOnlyList<Call> Calls => _calls;

    /// <summary>Calls that ended lately (for the game to draw them fading).</summary>
    public IReadOnlyList<Call> Ended => _ended;

    /// <summary>True once any player has some charge or auto-cast on (the state hash counts powers from then).</summary>
    public bool Charging
    {
        get
        {
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (_charge[p] > 0 || _auto[p]) return true;
            return _summoned.Count > 0;
        }
    }

    /// <summary>True while any call is coming down or working (hooks skip their work otherwise).</summary>
    public bool Any => _calls.Count > 0 || _blooded.Count > 0;

    /// <summary>The player's faction's power, or null.</summary>
    public PowerDef? PowerOf(int player) =>
        (uint)player < Simulation.WildPlayer && _sim.Plays(player) ? _sim.FactionOf(player).Power : null;

    /// <summary>The player's charge, 0 to <see cref="Full"/>.</summary>
    public int Charge(int player) => (uint)player < Simulation.WildPlayer ? (int)(_charge[player] / 100) : 0;

    /// <summary>True if the player's power is charged.</summary>
    public bool Charged(int player) => Charge(player) >= Full;

    /// <summary>True if the player has their power on auto-cast.</summary>
    public bool Auto(int player) => (uint)player < Simulation.WildPlayer && _auto[player];

    /// <summary>The player's call coming down or working, or null.</summary>
    public Call? CallOf(int player)
    {
        foreach (var c in _calls)
            if (c.Owner == player) return c;
        return null;
    }

    /// <summary>True if unit i was made by a power and goes back when it ends.</summary>
    public bool Summoned(int i) => (uint)i < (uint)U.Count && _summoned.ContainsKey(U.Id[i]);

    /// <summary>Ticks left before summoned unit i goes back (0 if it is not one).</summary>
    public int SummonedLeft(int i) =>
        (uint)i < (uint)U.Count && _summoned.TryGetValue(U.Id[i], out long t) ? (int)Math.Max(0, t - _sim.Tick) : 0;

    /// <summary>Unit id was made by something else (a grand spell): it goes back as a power's made do, at <paramref name="until"/>.</summary>
    internal void Summon(int id, long until) => _summoned[id] = until;

    /// <summary>Fills the player's charge (test mode and tests).</summary>
    public void Fill(int player)
    {
        if ((uint)player < Simulation.WildPlayer) _charge[player] = FullHundredths;
    }

    /// <summary>Whether the player can call their power down now (the spot aside), and if not why.</summary>
    public PowerResult CanCall(int player)
    {
        if (PowerOf(player) == null || _sim.Match.Players.Count > 0 && !_sim.Match.InPlay(player)) return PowerResult.NoPower;
        if (_sim.Tick < WakeTicks) return PowerResult.Asleep;
        if (!Charged(player)) return PowerResult.NotCharged;
        if (CallOf(player) != null) return PowerResult.Busy;
        return PowerResult.Ok;
    }

    /// <summary>Whether the player can call their power down on column (x, z) now, and if not why.</summary>
    public PowerResult CanCall(int player, int x, int z)
    {
        var r = CanCall(player);
        if (r != PowerResult.Ok) return r;
        var w = _sim.World;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) return PowerResult.NotSeen;
        if (_sim.Fog && !_sim.Vision.Sees(player, x, z)) return PowerResult.NotSeen;
        return PowerResult.Ok;
    }

    // --- Charging -------------------------------------------------------------------------------

    private void Add(int player, long hundredths)
    {
        if (hundredths <= 0 || (uint)player >= Simulation.WildPlayer) return;
        _charge[player] = Math.Min(FullHundredths, _charge[player] + hundredths);
    }

    /// <summary>Unit i took <paramref name="damage"/> hit points off enemy unit t (from <c>CombatSystem.EarnValor</c>).</summary>
    internal void Dealt(int i, int t, int damage)
    {
        if (damage <= 0) return;
        var u = U;
        int a = u.Owner[i], v = u.Owner[t];
        if (a < Simulation.WildPlayer && !_summoned.ContainsKey(u.Id[i]) && PowerOf(a) is { } p)
        {
            long rate = p.PerDamage;
            if (p.PerRanged > 0 && _sim.Content.Units[u.Def[i]].IsRanged) rate += p.PerRanged;
            if (p.PerWater > 0 && _sim.Combat.InWater(i)) rate += p.PerWater;
            Add(a, rate * damage);
        }
        if (v < Simulation.WildPlayer && PowerOf(v) is { PerTaken: > 0 } q) Add(v, (long)q.PerTaken * damage);
    }

    /// <summary>Unit d was killed by unit <paramref name="killer"/> (an index; from <c>CombatSystem.Resolve</c>).</summary>
    internal void Killed(int d, int killer)
    {
        var u = U;
        int a = u.Owner[killer], v = u.Owner[d];
        if (a < Simulation.WildPlayer && !_summoned.ContainsKey(u.Id[killer]) && PowerOf(a) is { PerKill: > 0 } p) Add(a, p.PerKill * 100L);
        if (v < Simulation.WildPlayer && !_summoned.ContainsKey(u.Id[d]) && PowerOf(v) is { PerLoss: > 0 } q) Add(v, q.PerLoss * 100L);
    }

    /// <summary>The player's unit tamed a monster.</summary>
    internal void Tamed(int player)
    {
        if (PowerOf(player) is { PerTame: > 0 } p) Add(player, p.PerTame * 100L);
    }

    /// <summary>A unit of type <paramref name="def"/> was trained or hatched for the player (its mana counted as spent).</summary>
    internal void Trained(int player, UnitDef def)
    {
        if (PowerOf(player) is not { } p) return;
        Add(player, p.PerTrained * 100L + (long)p.PerMana * def.Mana);
    }

    /// <summary>The player spent mana on a spell.</summary>
    internal void ManaSpent(int player, int mana)
    {
        if (mana > 0 && PowerOf(player) is { PerMana: > 0 } p) Add(player, (long)p.PerMana * mana);
    }

    /// <summary>The player earned clan honour.</summary>
    internal void Honoured(int player, int honour)
    {
        if (honour > 0 && PowerOf(player) is { PerHonour: > 0 } p) Add(player, p.PerHonour * 100L * honour);
    }

    // --- Commands -------------------------------------------------------------------------------

    internal void Apply(PowerCommand c)
    {
        if (CanCall(c.PlayerId, c.X, c.Z) != PowerResult.Ok) return;
        CallDown(c.PlayerId, c.X, c.Z);
    }

    internal void Apply(PowerAutoCommand c)
    {
        if ((uint)c.PlayerId < Simulation.WildPlayer) _auto[c.PlayerId] = c.On;
    }

    private void CallDown(int player, int x, int z)
    {
        var def = PowerOf(player)!;
        var w = _sim.World;
        int y = Walk.GroundLevel(w, x, z);
        if (y < 1) y = 1;
        var call = new Call
        {
            Owner = player, Kind = def.Kind, X = x, Y = y, Z = z, Radius = def.Radius, Called = _sim.Tick,
            Lands = _sim.Tick + Math.Max(1, def.WarnTicks),
        };
        call.Ends = call.Lands + Math.Max(1, def.Ticks);
        _calls.Add(call);
        _charge[player] = 0;
        Called++;
        // Everyone is told, so the enemy can get out of the way or ready the counter.
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (_sim.Plays(p)) _sim.Events.PowerComing(p, player, x, y, z, def.Kind, def.WarnTicks);
    }

    // --- Each tick ------------------------------------------------------------------------------

    /// <summary>Each tick, before the fighting: auto-cast, calls landing, banners torn down, the made going back.</summary>
    public void Step()
    {
        long tick = _sim.Tick;
        if (tick % Simulation.TicksPerSecond == 0)
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (_auto[p] && CanCall(p) == PowerResult.Ok && BestSpot(p, out int bx, out int bz)) CallDown(p, bx, bz);
        _ended.RemoveAll(c => c.Ends < tick - 2 * Simulation.TicksPerSecond);
        for (int k = 0; k < _calls.Count; k++)
        {
            var c = _calls[k];
            if (!c.Landed && tick >= c.Lands)
            {
                if (_sim.Match.Players.Count > 0 && !_sim.Match.InPlay(c.Owner)) c.Ends = tick; // its caller is out
                else Land(c);
            }
            else if (c.Landed && c.Kind == PowerKind.Legends && tick % Simulation.TicksPerSecond == 0 && BannerTaken(c))
            {
                c.TornDown = true;
                c.Ends = tick;
                TornDown++;
                _sim.Events.PowerEnded(c.Owner, c.X, c.Y, c.Z, c.Kind);
            }
        }
        for (int k = _calls.Count - 1; k >= 0; k--)
            if (_calls[k].Ends <= tick)
            {
                _ended.Add(_calls[k]);
                _calls.RemoveAt(k);
            }
        if (_blooded.Count > 0)
        {
            List<int>? done = null;
            foreach (var (id, b) in _blooded)
                if (b.Until <= tick || U.IndexOf(id) < 0) (done ??= new()).Add(id);
            if (done != null) foreach (int id in done) _blooded.Remove(id);
        }
        if (_summoned.Count > 0) SendBack(tick);
    }

    /// <summary>The made whose time is up go back: the brood burrows home, a treant takes root as a tree where it stands.</summary>
    private void SendBack(long tick)
    {
        List<int>? gone = null;
        foreach (var (id, until) in _summoned)
        {
            int i = U.IndexOf(id);
            if (i < 0) (gone ??= new()).Add(id);
            else if (until <= tick)
            {
                (gone ??= new()).Add(id);
                var def = _sim.Content.Units[U.Def[i]];
                int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
                U.RemoveAt(i);
                if (def.FallsAsTree) _sim.Spells.GrowTreeAt(x, z);
            }
        }
        if (gone != null) foreach (int id in gone) _summoned.Remove(id);
    }

    // --- Landing --------------------------------------------------------------------------------

    private void Land(Call c)
    {
        var def = PowerOf(c.Owner)!;
        c.Landed = true;
        Landings++;
        bool did = c.Kind switch
        {
            PowerKind.Legends => Legends(c, def),
            PowerKind.Roar => Roar(c, def),
            PowerKind.Brood => Brood(c, def),
            PowerKind.Forest => Forest(c, def),
            PowerKind.Quake => Quake(c, def),
            PowerKind.Swamp => Swamp(c, def),
            PowerKind.Night => Night(c, def),
            PowerKind.Graves => Graves(c, def),
            _ => Dream(c, def),
        };
        if (!did)
        {
            // Nothing to work on there: the charge comes back.
            _charge[c.Owner] = FullHundredths;
            c.Ends = _sim.Tick;
        }
        _sim.Events.PowerLanded(c.Owner, c.X, c.Y, c.Z, c.Kind, c.Count, did);
    }

    /// <summary>True if unit i stands within the call's ring (and its height).</summary>
    public bool Within(Call c, int i, int radius = -1)
    {
        var u = U;
        if (Math.Abs(u.Y[i] - c.Y) > Height) return false;
        int r = radius < 0 ? c.Radius : radius;
        Fix64 dx = u.X[i] - (Fix64.FromInt(c.X) + Fix64.Half), dz = u.Z[i] - (Fix64.FromInt(c.Z) + Fix64.Half);
        Fix64 fr = Fix64.FromInt(r);
        if (Fix64.Abs(dx) > fr || Fix64.Abs(dz) > fr) return false;
        return dx * dx + dz * dz <= fr * fr;
    }

    private bool Hostile(int a, int b) => _sim.Truces.Hostile(a, b);

    /// <summary>A fighting unit (not a worker, cart or boat), alive and not aboard.</summary>
    private bool Fighter(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Illusion[i] > 0) return false;
        var d = _sim.Content.Units[u.Def[i]];
        return d.Role != UnitRole.Worker && d.Role != UnitRole.Hauler && !d.IsBoat;
    }

    /// <summary>The Hour of Legends: its units round the banner are healed and rallied (and strike harder there, see <see cref="AttackBoost"/>).</summary>
    private bool Legends(Call c, PowerDef def)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != c.Owner || u.Hp[i] <= 0 || !Within(c, i)) continue;
            int max = _sim.MaxHpOf(i);
            u.Hp[i] = Math.Min(max, u.Hp[i] + Math.Max(1, max * def.Amount / 100));
            u.Rout[i] = 0;
            u.Morale[i] = Math.Max(u.Morale[i], CombatSystem.MaxMorale);
            c.Count++;
            Aided++;
        }
        return true;
    }

    /// <summary>The banner is torn down: enemy fighters stand by it and none of its side does.</summary>
    private bool BannerTaken(Call c)
    {
        var u = U;
        bool foe = false;
        for (int i = 0; i < u.Count; i++)
        {
            if (!Fighter(i) || !Within(c, i, BannerReach)) continue;
            if (u.Owner[i] == c.Owner) return false;
            if (Hostile(c.Owner, u.Owner[i]) && u.Owner[i] < Simulation.WildPlayer) foe = true;
        }
        return foe;
    }

    /// <summary>The Beast-King's roar: enemies round it break and run, but near a hero of their own; the Orcs there are blooded.</summary>
    private bool Roar(Call c, PowerDef def)
    {
        var u = U;
        var heroes = new List<int>();
        for (int i = 0; i < u.Count; i++)
            if (u.Hp[i] > 0 && _sim.Content.Units[u.Def[i]].Hero) heroes.Add(i);
        var run = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !Within(c, i)) continue;
            if (u.Owner[i] == c.Owner)
            {
                if (Fighter(i)) _blooded[u.Id[i]] = (c.Lands + def.Ticks, def.Amount);
                continue;
            }
            if (!Hostile(c.Owner, u.Owner[i]) || !Fighter(i)) continue;
            var d = _sim.Content.Units[u.Def[i]];
            if (d.Hero || d.Machine || _sim.Combat.IsBoss(i)) continue;
            bool steadied = false;
            foreach (int h in heroes)
            {
                if (u.Owner[h] != u.Owner[i]) continue;
                Fix64 dx = u.X[h] - u.X[i], dz = u.Z[h] - u.Z[i];
                if (dx * dx + dz * dz <= Fix64.FromInt(HeroSteadies * HeroSteadies)) { steadied = true; break; }
            }
            if (!steadied) run.Add(i);
        }
        foreach (int i in run)
        {
            _sim.Combat.Terrify(i);
            c.Count++;
            Struck++;
        }
        return true;
    }

    /// <summary>The hive erupts: its brood bursts out of the soft ground round the spot, striking whoever stands over it.</summary>
    private bool Brood(Call c, PowerDef def)
    {
        if (def.Unit == null || !_sim.Content.TryGetUnit(def.Unit, out var brood)) return false;
        var w = _sim.World;
        var spots = new List<(long D, uint H, int X, int Z, int Y)>();
        for (int dz = -c.Radius; dz <= c.Radius; dz++)
        for (int dx = -c.Radius; dx <= c.Radius; dx++)
        {
            int x = c.X + dx, z = c.Z + dz;
            if (dx * dx + dz * dz > c.Radius * c.Radius || !w.InBounds(x, 1, z) || !_sim.Spells.SoftGround(x, z)) continue;
            if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 1 || Math.Abs(y - c.Y) > Height || w.Get(x, y, z) == BlockType.Water) continue;
            spots.Add((dx * dx + dz * dz, DeterministicRandom.Hash(x, z, _sim.Seed + 71), x, z, y));
        }
        if (spots.Count == 0) return false;
        // Spread out over the ground: every other spot by a hash, nearest first.
        spots.Sort((a, b) => a.H != b.H ? a.H.CompareTo(b.H) : a.D.CompareTo(b.D));
        var made = new List<int>();
        for (int k = 0; k < spots.Count && made.Count < Math.Max(1, def.Most); k++)
        {
            var s = spots[k];
            int id = _sim.SpawnUnit(c.Owner, brood.Id, s.X, s.Z, s.Y);
            if (id < 0) continue;
            _summoned[id] = c.Lands + def.Ticks;
            made.Add(id);
        }
        if (made.Count == 0) return false;
        Made += made.Count;
        c.Count = made.Count;
        // Each bursts out striking whoever stands over it: once each, however many burst under them.
        var u = U;
        var hit = new List<int>();
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || !Hostile(c.Owner, u.Owner[t]) || u.Aboard[t] != 0) continue;
            foreach (int id in made)
            {
                int i = u.IndexOf(id);
                Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
                if (Math.Abs(u.Y[i] - u.Y[t]) <= 2 && dx * dx + dz * dz <= Fix64.FromInt(BurstReach * BurstReach)) { hit.Add(t); break; }
            }
        }
        foreach (int t in hit) Strike(c, t, def.Amount, DownTicks);
        return true;
    }

    /// <summary>
    /// The dead walk: up to the power's most of its unit claw up out of the ground round the spot (any open ground a unit can
    /// stand on, not water or a building; spread out by a hash, nearest first) and fight until their time is up, when they
    /// crumble; and every enemy round it (but heroes, machines, ships and the dead) loses the power's amount of morale.
    /// </summary>
    private bool Graves(Call c, PowerDef def)
    {
        if (def.Unit == null || !_sim.Content.TryGetUnit(def.Unit, out var dead)) return false;
        var w = _sim.World;
        var spots = new List<(long D, uint H, int X, int Z, int Y)>();
        for (int dz = -c.Radius; dz <= c.Radius; dz++)
        for (int dx = -c.Radius; dx <= c.Radius; dx++)
        {
            int x = c.X + dx, z = c.Z + dz;
            if (dx * dx + dz * dz > c.Radius * c.Radius || !w.InBounds(x, 1, z)) continue;
            if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 1 || Math.Abs(y - c.Y) > Height || w.Get(x, y, z) == BlockType.Water) continue;
            spots.Add((dx * dx + dz * dz, DeterministicRandom.Hash(x, z, _sim.Seed + 73), x, z, y));
        }
        int made = 0;
        if (spots.Count > 0)
        {
            spots.Sort((a, b) => a.H != b.H ? a.H.CompareTo(b.H) : a.D.CompareTo(b.D));
            for (int k = 0; k < spots.Count && made < Math.Max(1, def.Most); k++)
            {
                var s = spots[k];
                int id = _sim.SpawnUnit(c.Owner, dead.Id, s.X, s.Z, s.Y);
                if (id < 0) continue;
                _summoned[id] = c.Lands + def.Ticks;
                made++;
            }
        }
        if (made == 0) return false;
        Made += made;
        c.Count = made;
        var u = U;
        Fix64 r2 = Fix64.FromInt(c.Radius * c.Radius);
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || !Hostile(c.Owner, u.Owner[t]) || u.Aboard[t] != 0) continue;
            var d = _sim.Content.Units[u.Def[t]];
            if (d.Hero || d.Machine || d.IsBoat || d.Undead) continue;
            Fix64 dx = u.X[t] - Fix64.FromInt(c.X), dz = u.Z[t] - Fix64.FromInt(c.Z);
            if (dx * dx + dz * dz > r2 || Math.Abs(u.Y[t] - c.Y) > Height) continue;
            u.Morale[t] = Math.Max(0, u.Morale[t] - def.Amount);
        }
        return true;
    }

    /// <summary>A blow by no one, and the struck knocked down (not machines, ships or bosses), away from where the power came down.</summary>
    private void Strike(Call c, int t, int damage, int down)
    {
        var u = U;
        var d = _sim.Content.Units[u.Def[t]];
        if (down > 0 && !d.Machine && !d.IsBoat && !_sim.Combat.IsBoss(t))
            _sim.Combat.KnockDown(t, down, Fix64.FromInt(c.X) + Fix64.Half, Fix64.FromInt(c.Z) + Fix64.Half);
        if (damage > 0) _sim.Combat.Crush(t, damage);
        Struck++;
    }

    /// <summary>The trees round the spot wake: a treant steps out beside each, the nearest first.</summary>
    private bool Forest(Call c, PowerDef def)
    {
        if (def.Unit == null || !_sim.Content.TryGetUnit(def.Unit, out var treant)) return false;
        var trees = TreesAround(c.X, c.Y, c.Z, c.Radius);
        var w = _sim.World;
        int made = 0;
        foreach (var (_, tx, tz, size, baseY) in trees)
        {
            if (made >= Math.Max(1, def.Most)) break;
            if (!StandBeside(tx, tz, size, baseY, out int sx, out int sz, out int sy)) continue;
            int id = _sim.SpawnUnit(c.Owner, treant.Id, sx, sz, sy);
            if (id < 0) continue;
            _summoned[id] = c.Lands + def.Ticks;
            made++;
        }
        if (made == 0) return false;
        Made += made;
        c.Count = made;
        return true;
    }

    /// <summary>
    /// The trees standing within <paramref name="radius"/> of (x, z) and near level y: each by the nearest first, its trunk's
    /// west and north column, its width and the level its trunk stands at.
    /// </summary>
    public List<(long D, int X, int Z, int Size, int Base)> TreesAround(int x, int y, int z, int radius)
    {
        var w = _sim.World;
        var seen = new SortedSet<long>();
        var trees = new List<(long D, int X, int Z, int Size, int Base)>();
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (dx * dx + dz * dz > radius * radius || !w.InBounds(cx, 1, cz)) continue;
            // A trunk's lowest block in the column, near the spot's level.
            int lo = Math.Max(1, y - Height), hi = Math.Min(w.SizeY - 2, y + Height + 8);
            int found = -1;
            for (int yy = lo; yy <= hi; yy++)
                if (BlockInfo.IsTrunk(w.Get(cx, yy, cz)) && !BlockInfo.IsTrunk(w.Get(cx, yy - 1, cz)) && BlockInfo.CanStandOn(w.Get(cx, yy - 1, cz)))
                {
                    found = yy;
                    break;
                }
            if (found < 0) continue;
            var (x0, z0, s) = Trees.Footprint(w, cx, cz);
            long key = ((long)z0 << 20) | (long)x0;
            if (!seen.Add(key)) continue;
            trees.Add((dx * dx + dz * dz, x0, z0, s, found));
        }
        trees.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
        return trees;
    }

    /// <summary>A spot to stand beside a tree's trunk (its west and north column and width), near the level it stands at.</summary>
    private bool StandBeside(int x0, int z0, int size, int baseY, out int sx, out int sz, out int sy)
    {
        var w = _sim.World;
        for (int r = 1; r <= 3; r++)
        for (int dz = -r; dz < size + r; dz++)
        for (int dx = -r; dx < size + r; dx++)
        {
            if (dx > -r && dx < size + r - 1 && dz > -r && dz < size + r - 1) continue; // only the ring r out
            int x = x0 + dx, z = z0 + dz;
            if (!w.InBounds(x, 1, z) || _sim.Buildings.AtColumn(x, z) != null) continue;
            for (int y = baseY - 1; y <= baseY + 1; y++)
                if (Walk.CanStand(w, x, y, z))
                {
                    (sx, sz, sy) = (x, z, y);
                    return true;
                }
        }
        sx = sz = sy = -1;
        return false;
    }

    /// <summary>Crack the earth: three chasms in a star through the spot, and everyone hostile round it thrown down.</summary>
    private bool Quake(Call c, PowerDef def)
    {
        int h = CrackHalf, d = CrackHalf * 7 / 10;
        var spells = _sim.Spells;
        int opened = 0;
        if (spells.OpenChasm(c.Owner, SpellSystem.MaxGroup, c.X - h, c.Z, c.X + h, c.Z)) opened++;
        if (spells.OpenChasm(c.Owner, 2, c.X - d, c.Z - d, c.X + d, c.Z + d)) opened++;
        if (spells.OpenChasm(c.Owner, 2, c.X - d, c.Z + d, c.X + d, c.Z - d)) opened++;
        var u = U;
        var thrown = new List<int>();
        for (int i = 0; i < u.Count; i++)
            if (u.Hp[i] > 0 && Hostile(c.Owner, u.Owner[i]) && u.Aboard[i] == 0 && Within(c, i)) thrown.Add(i);
        foreach (int i in thrown) Strike(c, i, 0, def.Ticks);
        c.Count = opened;
        c.Ends = _sim.Tick + 1;
        return opened > 0 || thrown.Count > 0;
    }

    /// <summary>The swamp rises: the soft ground round the spot floods, and the enemies standing in it are swept off their feet.</summary>
    private bool Swamp(Call c, PowerDef def)
    {
        var flooded = new HashSet<long>();
        if (!_sim.Spells.FloodArea(c.Owner, c.X, c.Z, c.Radius, def.Ticks, flooded)) return false;
        var u = U;
        var swept = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || !Hostile(c.Owner, u.Owner[i])) continue;
            if (flooded.Contains(((long)u.Z[i].FloorToInt() << 20) | (long)u.X[i].FloorToInt())) swept.Add(i);
        }
        foreach (int i in swept) Strike(c, i, def.Amount, DownTicks);
        c.Count = flooded.Count;
        return true;
    }

    /// <summary>The night of blades: a great pall of darkness over the spot (and the clan strikes harder in it, see <see cref="AttackBoost"/>).</summary>
    private bool Night(Call c, PowerDef def)
    {
        _sim.Combat.HangPall(c.Owner, c.X, c.Y, c.Z, def.Ticks, c.Radius);
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Hp[i] > 0 && Hostile(c.Owner, u.Owner[i]) && Within(c, i)) c.Count++;
        Struck += c.Count;
        return true;
    }

    /// <summary>The midsummer dream: every enemy round the spot that can sleep falls asleep.</summary>
    private bool Dream(Call c, PowerDef def)
    {
        var u = U;
        var combat = _sim.Combat;
        for (int i = 0; i < u.Count; i++)
        {
            if (!Hostile(c.Owner, u.Owner[i]) || !combat.Sleepable(i) || _sim.Combat.IsBoss(i) || !Within(c, i)) continue;
            u.Asleep[i] = Math.Max(u.Asleep[i], Math.Max(1, def.Ticks));
            c.Count++;
            Struck++;
        }
        c.Ends = _sim.Tick + 1;
        return true;
    }

    // --- In the fighting ------------------------------------------------------------------------

    /// <summary>
    /// Percent more unit i strikes for by a power: inside its side's Hour of Legends banner ring or Night of Blades pall, or
    /// blooded by its side's roar.
    /// </summary>
    public int AttackBoost(int i)
    {
        if (!Any || (uint)i >= (uint)U.Count) return 0;
        int best = 0;
        if (_blooded.TryGetValue(U.Id[i], out var b) && b.Until > _sim.Tick) best = b.Percent;
        int owner = U.Owner[i];
        foreach (var c in _calls)
        {
            if (!c.Landed || c.Owner != owner || c.Kind is not (PowerKind.Legends or PowerKind.Night)) continue;
            if (Within(c, i)) best = Math.Max(best, PowerOf(owner)?.Amount ?? 0);
        }
        return best;
    }

    /// <summary>Percent less unit t takes by a power: inside its side's Hour of Legends banner ring.</summary>
    public int Guard(int t)
    {
        if (_calls.Count == 0 || (uint)t >= (uint)U.Count) return 0;
        int owner = U.Owner[t];
        foreach (var c in _calls)
            if (c.Landed && c.Owner == owner && c.Kind == PowerKind.Legends && Within(c, t)) return LegendsGuard;
        return 0;
    }

    /// <summary>True if unit i is blooded by its side's roar now.</summary>
    public bool Blooded(int i) => (uint)i < (uint)U.Count && _blooded.TryGetValue(U.Id[i], out var b) && b.Until > _sim.Tick;

    // --- Where to call it -----------------------------------------------------------------------

    /// <summary>
    /// The best spot the player sees to call their power down on now, as auto-cast and computer players pick it: for a power
    /// that strikes the enemy, the enemy fighter round which the most enemy fighters stand within its reach (at least
    /// <see cref="StrikeLeast"/>), fewest of its own counting against; for one that aids its own (the banner, the dark), the
    /// spot of a fight: its own fighter round which the most of its own and the enemy's stand (at least
    /// <see cref="AidLeast"/> of each); for the forest, the fight with the most trees round it. False if there is none worth it.
    /// <paramref name="strikeLeast"/> and <paramref name="aidLeast"/>, when above 0, ask for a bigger fight than that.
    /// </summary>
    public bool BestSpot(int player, out int x, out int z, int strikeLeast = 0, int aidLeast = 0)
    {
        int strike = Math.Max(StrikeLeast, strikeLeast), aidAt = Math.Max(AidLeast, aidLeast);
        x = z = -1;
        if (PowerOf(player) is not { } def) return false;
        var u = U;
        bool aid = def.Kind is PowerKind.Legends or PowerKind.Night or PowerKind.Forest;
        bool spares = def.Kind is PowerKind.Quake or PowerKind.Swamp; // they catch their own too: count them against
        int reach = def.Kind == PowerKind.Quake ? CrackHalf : def.Kind == PowerKind.Brood ? def.Radius + BurstReach + 2 : def.Radius;
        var own = new List<int>();
        var foes = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (!Fighter(i) || u.Owner[i] >= Simulation.WildPlayer && !aid) continue;
            if (u.Owner[i] == player) own.Add(i);
            else if (Hostile(player, u.Owner[i]) && u.Owner[i] < Simulation.WildPlayer && (!_sim.Fog || _sim.Vision.SeesUnit(player, i))) foes.Add(i);
        }
        if (foes.Count == 0) return false;
        Fix64 r2 = Fix64.FromInt(reach * reach);
        int bestScore = 0, bestId = int.MaxValue;
        var centres = aid ? own : foes;
        foreach (int c in centres)
        {
            int cx = u.X[c].FloorToInt(), cz = u.Z[c].FloorToInt();
            if (_sim.Fog && !_sim.Vision.Sees(player, cx, cz)) continue;
            int nFoe = 0, nOwn = 0;
            foreach (int f in foes)
            {
                Fix64 dx = u.X[f] - u.X[c], dz = u.Z[f] - u.Z[c];
                if (Math.Abs(u.Y[f] - u.Y[c]) <= Height && dx * dx + dz * dz <= r2) nFoe++;
            }
            foreach (int o in own)
            {
                Fix64 dx = u.X[o] - u.X[c], dz = u.Z[o] - u.Z[c];
                if (Math.Abs(u.Y[o] - u.Y[c]) <= Height && dx * dx + dz * dz <= r2) nOwn++;
            }
            int score;
            if (aid)
            {
                if (nOwn < aidAt || nFoe < aidAt) continue;
                score = nOwn + nFoe;
                if (def.Kind == PowerKind.Forest)
                {
                    int trees = TreesAround(cx, u.Y[c], cz, def.Radius).Count;
                    if (trees < ForestLeast) continue;
                    score = score * Math.Min(trees, Math.Max(1, def.Most));
                }
            }
            else
            {
                if (nFoe < strike) continue;
                score = spares ? nFoe * 2 - nOwn * 3 : nFoe;
                if (score < strike) continue;
            }
            if (score > bestScore || score == bestScore && u.Id[c] < bestId)
            {
                bestScore = score;
                bestId = u.Id[c];
                x = cx;
                z = cz;
            }
        }
        return bestScore > 0;
    }

    /// <summary>Enemy fighters a power that strikes the enemy wants within its reach before it is worth calling.</summary>
    public const int StrikeLeast = 6;
    /// <summary>Fighters of its own and of the enemy's each that a power that aids its own wants within its reach.</summary>
    public const int AidLeast = 4;
    /// <summary>Trees Wake the Forest wants round the fight.</summary>
    public const int ForestLeast = 3;

    // --- Hash -----------------------------------------------------------------------------------

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        for (int p = 0; p < Simulation.WildPlayer; p++) { Mix(_charge[p]); Mix(_auto[p] ? 1 : 0); }
        Mix(_calls.Count);
        foreach (var c in _calls)
        {
            Mix(c.Owner); Mix((int)c.Kind); Mix(c.X); Mix(c.Y); Mix(c.Z); Mix(c.Lands); Mix(c.Ends); Mix(c.Landed ? 1 : 0); Mix(c.Count);
        }
        foreach (var (id, t) in _summoned) { Mix(id); Mix(t); }
        foreach (var (id, b) in _blooded) { Mix(id); Mix(b.Until); Mix(b.Percent); }
        Mix(Called); Mix(Landings);
        return h;
    }
}
