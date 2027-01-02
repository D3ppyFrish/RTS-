using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a grand spell can or cannot be worked (see <see cref="GrandSpellSystem.CanCast(int, int, int)"/>).</summary>
public enum GrandSpellResult
{
    Ok,
    /// <summary>The player's faction has no grand spell, or the player is out.</summary>
    NoSpell,
    /// <summary>Too early in the match (<see cref="GrandSpellSystem.WakeTicks"/>).</summary>
    Asleep,
    /// <summary>Less mana than it costs.</summary>
    NoMana,
    /// <summary>The player's last one is still being channelled, or it is still waiting (<see cref="GrandSpellDef.WaitTicks"/>).</summary>
    Waiting,
    /// <summary>No caster of theirs that can lead the ritual (<see cref="GrandSpellSystem.CanLead"/>).</summary>
    NoCaster,
    /// <summary>The spot is off the map or (with fog of war) not in the player's sight now.</summary>
    NotSeen,
    /// <summary>No caster of theirs that can lead it is within <see cref="GrandSpellSystem.Reach"/> of the spot.</summary>
    TooFar,
}

/// <summary>
/// Grand spells (see "Grand spells" in docs/rules.md): every faction has one rare, very costly spell (<see cref="GrandSpellDef"/>,
/// <c>"grandSpell"</c> in <c>data/factions.json</c>), the thing to save mana for. Its player works it on a spot within
/// <see cref="Reach"/> of one of their casters (<see cref="GrandSpellCommand"/>): the mana goes at once, the nearest caster that
/// can lead it stands and channels it for the spell's <see cref="GrandSpellDef.ChannelTicks"/>, and everyone is warned and sees
/// a ring where it will land. If the caster is struck down, knocked flat, staggered, put to sleep, frozen or routed before then,
/// the ritual is broken and half the mana is lost; otherwise it lands, and the player waits its <see cref="GrandSpellDef.WaitTicks"/>
/// before working it again. Soldiers' battle sense goes for an enemy caster channelling one (<see cref="Exposed"/>), so the
/// counter to every grand spell is to cut its caster down in time.
/// <para>
/// Auto-cast (<see cref="GrandSpellAutoCommand"/>): the player's grand spell is worked by itself whenever it can be, on the best
/// spot a caster of theirs reaches (<see cref="BestSpot"/>), as computer players work theirs.
/// </para>
/// </summary>
public sealed class GrandSpellSystem
{
    /// <summary>Ticks into the match before any grand spell can be worked: 6 minutes. Settable for tests and test mode.</summary>
    public int WakeTicks { get; set; } = 6 * 60 * Simulation.TicksPerSecond;
    /// <summary>Columns from its caster a grand spell can be worked.</summary>
    public const int Reach = 24;
    /// <summary>Levels up or down from the spot it reaches.</summary>
    public const int Height = 6;
    /// <summary>Columns round where a meteor lands, or a troll bursts up, that it strikes.</summary>
    public const int BlastReach = 2;
    /// <summary>Ticks those a meteor or a troll strikes are knocked down.</summary>
    public const int DownTicks = 30;
    /// <summary>Ticks those a bolt strikes are jolted.</summary>
    public const int JoltTicks = 20;
    /// <summary>Columns a bolt runs on through the water to other enemies standing in it.</summary>
    public const int ConductReach = 5;
    /// <summary>Percent of a bolt those it runs on to take.</summary>
    public const int ConductPercent = 60;
    /// <summary>Ticks the acid eats at the armour of those under it after each second they stand there.</summary>
    public const int AcidTicks = 30;
    /// <summary>Percent more every hit on one eaten by the acid deals.</summary>
    public const int AcidPercent = 40;
    /// <summary>Columns round the spot the made (trolls, huntsmen) come out.</summary>
    public const int MadeReach = 4;
    /// <summary>Percent of the mana lost when a ritual is broken (the rest comes back).</summary>
    public const int BrokenLoss = 50;

    /// <summary>A grand spell being worked: whose, which, by whom, where, and when it lands and ends.</summary>
    public sealed class Ritual
    {
        public int Owner { get; internal set; }
        public GrandSpellKind Kind { get; internal set; }
        /// <summary>The id of the caster channelling it.</summary>
        public int Caster { get; internal set; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int Z { get; internal set; }
        public int Radius { get; internal set; }
        public long Started { get; internal set; }
        public long Lands { get; internal set; }
        public long Ends { get; internal set; }
        public bool Landed { get; internal set; }
        /// <summary>Its caster was cut down before it landed.</summary>
        public bool Broken { get; internal set; }
        /// <summary>What it did: enemies struck, held, marked, drained or put to flight, or units made.</summary>
        public int Count { get; internal set; }
        /// <summary>Where and when each meteor or bolt falls (planned when it lands; a bolt's spot is the struck's).</summary>
        public List<(long Tick, int X, int Y, int Z)> Strikes { get; } = new();
        /// <summary>The ids of the units it made (trolls, huntsmen, the risen).</summary>
        public List<int> Made { get; } = new();
        /// <summary>Unit ids the acid, the thorns or the reaping struck, for the game to draw it on them.</summary>
        public List<int> Struck { get; } = new();
        /// <summary>Where the caster stood.</summary>
        public int CasterX { get; internal set; }
        public int CasterY { get; internal set; }
        public int CasterZ { get; internal set; }
    }

    private readonly Simulation _sim;
    private readonly long[] _ready = new long[Simulation.WildPlayer];
    private readonly bool[] _auto = new bool[Simulation.WildPlayer];
    private readonly List<Ritual> _rituals = new();
    private readonly List<Ritual> _ended = new();
    // Enemies marked by a Mark of a Thousand Blades (by id): until when, and by whom.
    private readonly SortedDictionary<int, (long Until, int By)> _marked = new();

    public GrandSpellSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>Grand spells begun since the match began.</summary>
    public int Begun { get; private set; }
    /// <summary>Grand spells that landed.</summary>
    public int Landings { get; private set; }
    /// <summary>Grand spells broken before they landed.</summary>
    public int BrokenCount { get; private set; }
    /// <summary>Enemies struck, held, marked or drained by grand spells.</summary>
    public int Struck { get; private set; }
    /// <summary>Units grand spells made.</summary>
    public int Made { get; private set; }
    /// <summary>Mana spent on grand spells (what a broken one lost counted, what it gave back not).</summary>
    public long ManaSpent { get; private set; }

    /// <summary>Rituals being channelled or working now, oldest first.</summary>
    public IReadOnlyList<Ritual> Rituals => _rituals;
    /// <summary>Rituals that ended lately (for the game to draw them fading); not part of the state.</summary>
    public IReadOnlyList<Ritual> Ended => _ended;

    /// <summary>True while any ritual is being channelled or working, or a mark holds (hooks skip their work otherwise).</summary>
    public bool Any => _rituals.Count > 0 || _marked.Count > 0;

    /// <summary>True once a grand spell has been begun or auto-cast turned on (the state hash counts them from then).</summary>
    public bool Used
    {
        get
        {
            if (Begun > 0) return true;
            for (int p = 0; p < Simulation.WildPlayer; p++) if (_auto[p]) return true;
            return false;
        }
    }

    /// <summary>The player's faction's grand spell, or null.</summary>
    public GrandSpellDef? SpellOf(int player) =>
        (uint)player < Simulation.WildPlayer && _sim.Plays(player) ? _sim.FactionOf(player).GrandSpell : null;

    /// <summary>True if the player has their grand spell on auto-cast.</summary>
    public bool Auto(int player) => (uint)player < Simulation.WildPlayer && _auto[player];

    /// <summary>Ticks before the player can work their grand spell again (0 if they can).</summary>
    public int WaitLeft(int player) => (uint)player < Simulation.WildPlayer ? (int)Math.Max(0, _ready[player] - _sim.Tick) : 0;

    /// <summary>Lets the player work their grand spell again at once (test mode and tests).</summary>
    public void Ready(int player)
    {
        if ((uint)player < Simulation.WildPlayer) _ready[player] = 0;
    }

    /// <summary>The player's ritual being channelled or working, or null.</summary>
    public Ritual? RitualOf(int player)
    {
        foreach (var r in _rituals)
            if (r.Owner == player) return r;
        return null;
    }

    /// <summary>The ritual unit i is channelling now (not yet landed), or null.</summary>
    public Ritual? ChannelledBy(int i)
    {
        if (_rituals.Count == 0 || (uint)i >= (uint)U.Count) return null;
        int id = U.Id[i];
        foreach (var r in _rituals)
            if (!r.Landed && r.Caster == id) return r;
        return null;
    }

    /// <summary>True if unit i is channelling a grand spell now.</summary>
    public bool Channelling(int i) => ChannelledBy(i) != null;

    /// <summary>
    /// True if unit i can lead its player's grand spell: a caster (or one of the spell's <see cref="GrandSpellDef.Casters"/>), alive,
    /// not an illusion, aboard, asleep, frozen, routing, a prisoner, underground in a burrow, or already channelling.
    /// </summary>
    public bool CanLead(int i, GrandSpellDef spell)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer) return false;
        if (u.Illusion[i] > 0 || u.Aboard[i] != 0 || u.Asleep[i] > 0 || u.Frozen[i] > 0 || u.Rout[i] > 0 || u.Subdued[i]
            || u.Burrowed[i] || u.Delving[i] || u.Guise[i] != 0 || u.Company[i] != 0) return false;
        var d = _sim.Content.Units[u.Def[i]];
        if (d.Role != UnitRole.Caster && Array.IndexOf(spell.Casters, d.Id) < 0) return false;
        return !Channelling(i);
    }

    /// <summary>The player's caster that would lead the grand spell on (x, z): the nearest within <see cref="Reach"/>, or -1.</summary>
    public int CasterFor(int player, int x, int z)
    {
        if (SpellOf(player) is not { } spell) return -1;
        var u = U;
        int best = -1;
        long bestD = (long)Reach * Reach + 1;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || !CanLead(i, spell)) continue;
            long dx = u.X[i].FloorToInt() - x, dz = u.Z[i].FloorToInt() - z, d = dx * dx + dz * dz;
            if (d < bestD || d == bestD && best >= 0 && u.Id[i] < u.Id[best]) { bestD = d; best = i; }
        }
        return best;
    }

    /// <summary>True if the player has a caster of theirs that could lead their grand spell somewhere.</summary>
    public bool HasCaster(int player)
    {
        if (SpellOf(player) is not { } spell) return false;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && CanLead(i, spell)) return true;
        return false;
    }

    /// <summary>Whether the player can work their grand spell now (the spot aside), and if not why.</summary>
    public GrandSpellResult CanCast(int player)
    {
        var spell = SpellOf(player);
        if (spell == null || _sim.Match.Players.Count > 0 && !_sim.Match.InPlay(player)) return GrandSpellResult.NoSpell;
        if (_sim.Tick < WakeTicks) return GrandSpellResult.Asleep;
        if (RitualOf(player) is { Landed: false } || _sim.Tick < _ready[player]) return GrandSpellResult.Waiting;
        if (!_sim.Economy.HasMana(player, spell.Mana)) return GrandSpellResult.NoMana;
        if (!HasCaster(player)) return GrandSpellResult.NoCaster;
        return GrandSpellResult.Ok;
    }

    /// <summary>Whether the player can work their grand spell on column (x, z) now, and if not why.</summary>
    public GrandSpellResult CanCast(int player, int x, int z)
    {
        var r = CanCast(player);
        if (r != GrandSpellResult.Ok) return r;
        var w = _sim.World;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) return GrandSpellResult.NotSeen;
        if (_sim.Fog && !_sim.Vision.Sees(player, x, z)) return GrandSpellResult.NotSeen;
        if (CasterFor(player, x, z) < 0) return GrandSpellResult.TooFar;
        return GrandSpellResult.Ok;
    }

    internal void Apply(GrandSpellCommand c)
    {
        if (CanCast(c.PlayerId, c.X, c.Z) != GrandSpellResult.Ok) return;
        Begin(c.PlayerId, c.X, c.Z);
    }

    internal void Apply(GrandSpellAutoCommand c)
    {
        if ((uint)c.PlayerId < Simulation.WildPlayer) _auto[c.PlayerId] = c.On;
    }

    private void Begin(int player, int x, int z)
    {
        var spell = SpellOf(player)!;
        int i = CasterFor(player, x, z);
        if (i < 0) return;
        var u = U;
        int y = Walk.GroundLevel(_sim.World, x, z);
        if (y < 1) y = 1;
        _sim.Economy.SpendMana(player, spell.Mana);
        ManaSpent += spell.Mana;
        var r = new Ritual
        {
            Owner = player, Kind = spell.Kind, Caster = u.Id[i], X = x, Y = y, Z = z, Radius = spell.Radius, Started = _sim.Tick,
            Lands = _sim.Tick + Math.Max(1, spell.ChannelTicks),
            CasterX = u.X[i].FloorToInt(), CasterY = u.Y[i], CasterZ = u.Z[i].FloorToInt(),
        };
        r.Ends = r.Lands + Math.Max(1, spell.Ticks);
        _rituals.Add(r);
        Begun++;
        Hold(i);
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (_sim.Plays(p)) _sim.Events.GrandSpellComing(p, player, x, y, z, spell.Kind, spell.ChannelTicks);
    }

    /// <summary>The caster stands where it is and channels: no walking, no fighting, no work.</summary>
    private void Hold(int i)
    {
        var u = U;
        u.ClearFormation(i);
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
        u.ClearJob(i);
        u.ClearCombat(i);
        u.Stunned[i] = Math.Max(u.Stunned[i], 2);
    }

    /// <summary>
    /// True if the caster at index i can no longer channel: gone, struck down, knocked flat, staggered, asleep, frozen,
    /// routing, or snatched up into the air by a harpy's talons (CombatSystem.Talons.cs).
    /// </summary>
    private bool CutDown(int i)
    {
        var u = U;
        return i < 0 || u.Hp[i] <= 0 || u.Asleep[i] > 0 || u.Frozen[i] > 0 || u.Rout[i] > 0 || u.Aboard[i] != 0
            || u.Downed[i] > 0 || u.Staggered[i] > 0 || u.Subdued[i] || _sim.Combat.InTalons(i);
    }

    // --- Each tick ------------------------------------------------------------------------------

    /// <summary>Each tick, before the fighting: auto-cast, rituals channelled, broken or landing, storms and clouds working.</summary>
    public void Step()
    {
        long tick = _sim.Tick;
        if (tick % Simulation.TicksPerSecond == 0)
            for (int p = 0; p < Simulation.WildPlayer; p++)
                if (_auto[p] && CanCast(p) == GrandSpellResult.Ok && BestSpot(p, out int bx, out int bz)) Begin(p, bx, bz);
        _ended.RemoveAll(r => r.Ends < tick - 3 * Simulation.TicksPerSecond);
        for (int k = 0; k < _rituals.Count; k++)
        {
            var r = _rituals[k];
            if (!r.Landed)
            {
                int i = U.IndexOf(r.Caster);
                bool out_ = _sim.Match.Players.Count > 0 && !_sim.Match.InPlay(r.Owner);
                if (out_ || CutDown(i)) Break(r, out_);
                else if (tick >= r.Lands) Land(r);
                else Hold(i);
            }
            else if (tick < r.Ends) Work(r, tick);
        }
        for (int k = _rituals.Count - 1; k >= 0; k--)
            if (_rituals[k].Ends <= tick)
            {
                _ended.Add(_rituals[k]);
                _rituals.RemoveAt(k);
            }
        if (_marked.Count > 0)
        {
            List<int>? done = null;
            foreach (var (id, m) in _marked)
                if (m.Until <= tick || U.IndexOf(id) < 0) (done ??= new()).Add(id);
            if (done != null) foreach (int id in done) _marked.Remove(id);
        }
    }

    private void Break(Ritual r, bool callerOut)
    {
        var spell = SpellOf(r.Owner);
        r.Broken = true;
        r.Ends = _sim.Tick;
        BrokenCount++;
        if (callerOut || spell == null) return;
        int back = spell.Mana * (100 - BrokenLoss) / 100;
        _sim.Economy.Player(r.Owner).Mana += back;
        ManaSpent -= back;
        // A short wait, so a broken ritual is not begun again in the same breath.
        _ready[r.Owner] = Math.Max(_ready[r.Owner], _sim.Tick + 10 * Simulation.TicksPerSecond);
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (_sim.Plays(p)) _sim.Events.GrandSpellBroken(p, r.Owner, r.X, r.Y, r.Z, r.Kind);
    }

    // --- Landing --------------------------------------------------------------------------------

    private void Land(Ritual r)
    {
        var spell = SpellOf(r.Owner)!;
        r.Landed = true;
        Landings++;
        _ready[r.Owner] = _sim.Tick + spell.WaitTicks;
        switch (r.Kind)
        {
            case GrandSpellKind.Meteors: PlanFalls(r, spell); break;
            case GrandSpellKind.Storm: PlanFalls(r, spell); break;
            case GrandSpellKind.Beasts: MakeUnits(r, spell, burst: true); break;
            case GrandSpellKind.Hunt: MakeUnits(r, spell, burst: false); Quail(r, spell); break;
            case GrandSpellKind.Grasp: Grasp(r, spell); break;
            case GrandSpellKind.Mark: Mark(r, spell); break;
            case GrandSpellKind.Reaping: Reap(r, spell); break;
            case GrandSpellKind.Rune: CountOwn(r); break;
            case GrandSpellKind.Acid: break;
        }
        _sim.Events.GrandSpellLanded(r.Owner, r.X, r.Y, r.Z, r.Kind, r.Count);
    }

    /// <summary>The storms and clouds that go on once landed: meteors and bolts falling, acid and thorns each second.</summary>
    private void Work(Ritual r, long tick)
    {
        var spell = SpellOf(r.Owner);
        if (spell == null) return;
        switch (r.Kind)
        {
            case GrandSpellKind.Meteors:
                foreach (var s in r.Strikes) if (s.Tick == tick) Meteor(r, spell, s.X, s.Y, s.Z);
                break;
            case GrandSpellKind.Storm:
                for (int k = 0; k < r.Strikes.Count; k++)
                    if (r.Strikes[k].Tick == tick) r.Strikes[k] = Bolt(r, spell, k, tick);
                break;
            case GrandSpellKind.Acid when (tick - r.Lands) % Simulation.TicksPerSecond == 0:
                Acid(r, spell);
                break;
            case GrandSpellKind.Grasp when (tick - r.Lands) % Simulation.TicksPerSecond == 0 && tick > r.Lands:
                Thorns(r, spell);
                break;
        }
    }

    /// <summary>True if unit i stands within the ritual's ring (and its height).</summary>
    public bool Within(Ritual r, int i, int radius = -1)
    {
        var u = U;
        if (Math.Abs(u.Y[i] - r.Y) > Height) return false;
        int rad = radius < 0 ? r.Radius : radius;
        Fix64 dx = u.X[i] - (Fix64.FromInt(r.X) + Fix64.Half), dz = u.Z[i] - (Fix64.FromInt(r.Z) + Fix64.Half);
        Fix64 fr = Fix64.FromInt(rad);
        if (Fix64.Abs(dx) > fr || Fix64.Abs(dz) > fr) return false;
        return dx * dx + dz * dz <= fr * fr;
    }

    private bool Hostile(int a, int b) => a != b && _sim.Truces.Hostile(a, b);

    /// <summary>An enemy of the ritual's player a grand spell can strike: alive, not aboard a ship, not an illusion or a prisoner.</summary>
    private bool Foe(Ritual r, int t)
    {
        var u = U;
        return u.Hp[t] > 0 && Hostile(r.Owner, u.Owner[t]) && u.Aboard[t] == 0 && u.Illusion[t] == 0 && !u.Subdued[t]
            && !u.Delving[t] && u.Guise[t] == 0 && !_sim.Content.Units[u.Def[t]].IsBoat;
    }

    /// <summary>
    /// True if unit i is under a roof or underground (in a tunnel, a mine gallery, a cave): what falls from the sky (meteors,
    /// bolts, acid rain) does not reach it.
    /// </summary>
    private bool Sheltered(int i) =>
        VisionSystem.Covered(_sim.World, U.X[i].FloorToInt(), U.Y[i], U.Z[i].FloorToInt());

    /// <summary>A blow by no one, and the struck knocked down (not machines or bosses) away from (fx, fz).</summary>
    private void Strike(int t, int damage, int down, Fix64 fx, Fix64 fz)
    {
        var u = U;
        var d = _sim.Content.Units[u.Def[t]];
        if (down > 0 && !d.Machine && !d.IsBoat && !_sim.Combat.IsBoss(t)) _sim.Combat.KnockDown(t, down, fx, fz);
        if (damage > 0) _sim.Combat.Crush(t, damage);
        Struck++;
    }

    /// <summary>A spot in the ring by hash k: spread over it, the ground's level there.</summary>
    private (int X, int Y, int Z) SpotIn(Ritual r, int k)
    {
        var w = _sim.World;
        for (int tries = 0; tries < 8; tries++)
        {
            uint h = DeterministicRandom.Hash(r.X + k * 31 + tries * 7, r.Z - k * 17, _sim.Seed + 907 + (ulong)r.Started);
            int ang = (int)(h % 360);
            int dist = (int)((h >> 9) % (uint)Math.Max(1, r.Radius));
            // Integer cos and sin from a small table of the circle's eighths, turned by the remainder.
            var (cx, cz) = Circle(ang);
            int x = r.X + cx * dist / 1000, z = r.Z + cz * dist / 1000;
            if (!w.InBounds(x, 1, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 1 || Math.Abs(y - r.Y) > Height) continue;
            return (x, y, z);
        }
        return (r.X, r.Y, r.Z);
    }

    /// <summary>Thousandths of the cosine and sine of a whole number of degrees (a deterministic table, by tens, between).</summary>
    private static (int Cos, int Sin) Circle(int deg)
    {
        deg = ((deg % 360) + 360) % 360;
        int a = deg / 10, f = deg % 10;
        int c0 = CosTable[a % 36], c1 = CosTable[(a + 1) % 36], s0 = CosTable[(a + 27) % 36], s1 = CosTable[(a + 28) % 36];
        return (c0 + (c1 - c0) * f / 10, s0 + (s1 - s0) * f / 10);
    }

    private static readonly int[] CosTable =
    {
        1000, 985, 940, 866, 766, 643, 500, 342, 174, 0, -174, -342, -500, -643, -766, -866, -940, -985,
        -1000, -985, -940, -866, -766, -643, -500, -342, -174, 0, 174, 342, 500, 643, 766, 866, 940, 985,
    };

    /// <summary>Meteors and bolts: the spell's most of them, spread over its seconds, a meteor's spot planned now.</summary>
    private void PlanFalls(Ritual r, GrandSpellDef spell)
    {
        int n = Math.Max(1, spell.Most);
        int span = Math.Max(1, spell.Ticks - Simulation.TicksPerSecond);
        // The first falls a moment after it lands (a meteor takes a while to come down); the rest spread over the storm.
        for (int k = 0; k < n; k++)
        {
            long at = r.Lands + 6 + (long)span * k / n;
            if (r.Kind == GrandSpellKind.Meteors)
            {
                var (x, y, z) = k == 0 ? (r.X, r.Y, r.Z) : SpotIn(r, k);
                r.Strikes.Add((at, x, y, z));
            }
            else r.Strikes.Add((at, -1, -1, -1));
        }
    }

    /// <summary>A meteor lands at (x, y, z): enemies within <see cref="BlastReach"/> struck and thrown down, a crater blown.</summary>
    private void Meteor(Ritual r, GrandSpellDef spell, int x, int y, int z)
    {
        var u = U;
        Fix64 fx = Fix64.FromInt(x) + Fix64.Half, fz = Fix64.FromInt(z) + Fix64.Half;
        Fix64 r2 = Fix64.FromInt(BlastReach * BlastReach + BlastReach);
        var hit = new List<int>();
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || Math.Abs(u.Y[t] - y) > 3) continue;
            Fix64 dx = u.X[t] - fx, dz = u.Z[t] - fz;
            if (dx * dx + dz * dz <= r2 && !Sheltered(t)) hit.Add(t);
        }
        foreach (int t in hit) Strike(t, spell.Amount, DownTicks, fx, fz);
        r.Count += hit.Count;
        _sim.Combat.Crater(fx, y, fz, 1);
    }

    /// <summary>
    /// Bolt k strikes: an enemy in the ring (the struck by a hash among those there, not twice running if another stands
    /// there), jolted, and if it stands in water the bolt runs on to every other enemy in the water within <see cref="ConductReach"/>.
    /// </summary>
    private (long, int, int, int) Bolt(Ritual r, GrandSpellDef spell, int k, long tick)
    {
        var u = U;
        var foes = new List<int>();
        for (int t = 0; t < u.Count; t++)
            if (Foe(r, t) && Within(r, t) && !Sheltered(t)) foes.Add(t);
        if (foes.Count == 0)
        {
            var (sx, sy, sz) = SpotIn(r, k);
            return (tick, sx, sy, sz);
        }
        uint h = DeterministicRandom.Hash(k, (int)r.Started, _sim.Seed + 911);
        int pick = foes[(int)(h % (uint)foes.Count)];
        if (k > 0 && foes.Count > 1 && r.Strikes[k - 1].X == u.X[pick].FloorToInt() && r.Strikes[k - 1].Z == u.Z[pick].FloorToInt())
            pick = foes[(int)((h + 1) % (uint)foes.Count)];
        Fix64 px = u.X[pick], pz = u.Z[pick];
        Jolt(pick, spell.Amount);
        r.Count++;
        if (_sim.Combat.InWater(pick))
        {
            Fix64 c2 = Fix64.FromInt(ConductReach * ConductReach);
            foreach (int t in foes)
            {
                if (t == pick || !_sim.Combat.InWater(t)) continue;
                Fix64 dx = u.X[t] - px, dz = u.Z[t] - pz;
                if (dx * dx + dz * dz > c2) continue;
                Jolt(t, spell.Amount * ConductPercent / 100);
                r.Struck.Add(u.Id[t]);
                r.Count++;
            }
        }
        return (tick, px.FloorToInt(), u.Y[pick], pz.FloorToInt());
    }

    private void Jolt(int t, int damage)
    {
        var u = U;
        var d = _sim.Content.Units[u.Def[t]];
        if (!d.Machine && !d.Hero && !_sim.Combat.IsBoss(t)) u.Stunned[t] = Math.Max(u.Stunned[t], JoltTicks);
        _sim.Combat.Crush(t, damage);
        Struck++;
    }

    /// <summary>Each second of the acid cloud: every enemy under it takes the spell's amount and its armour is eaten.</summary>
    private void Acid(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || !Within(r, t) || Sheltered(t)) continue;
            _sim.Combat.Crush(t, spell.Amount);
            u.CorrodeMore[t] = u.Corroded[t] > 0 ? Math.Max(u.CorrodeMore[t], AcidPercent) : AcidPercent;
            u.Corroded[t] = Math.Max(u.Corroded[t], AcidTicks);
            if (!r.Struck.Contains(u.Id[t])) { r.Struck.Add(u.Id[t]); r.Count++; }
            Struck++;
        }
    }

    /// <summary>The old wood's grasp: every enemy on dry ground in the ring that roots can hold is held for the spell's time.</summary>
    private void Grasp(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        int ticks = Math.Max(1, spell.Ticks);
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || !Within(r, t) || !_sim.Combat.Staggerable(t) || _sim.Combat.InWater(t) || _sim.Combat.IsBoss(t)) continue;
            u.Entangled[t] = Math.Max(u.Entangled[t], ticks);
            u.EntangleFree[t] = Math.Max(u.EntangleFree[t], ticks);
            u.Stunned[t] = Math.Max(u.Stunned[t], ticks);
            r.Struck.Add(u.Id[t]);
            r.Count++;
            Struck++;
        }
    }

    /// <summary>Each second the roots hold: the held still in their grip take the spell's amount from the thorns.</summary>
    private void Thorns(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        foreach (int id in r.Struck)
        {
            int t = u.IndexOf(id);
            if (t < 0 || u.Hp[t] <= 0 || u.Entangled[t] <= 0) continue;
            _sim.Combat.Crush(t, spell.Amount);
        }
    }

    /// <summary>The mark of a thousand blades: every enemy in the ring marked for the spell's time.</summary>
    private void Mark(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || !Within(r, t)) continue;
            _marked[u.Id[t]] = (r.Lands + Math.Max(1, spell.Ticks), r.Owner);
            r.Struck.Add(u.Id[t]);
            r.Count++;
            Struck++;
        }
    }

    /// <summary>The rune: counts those of its own it covers as it is carved.</summary>
    private void CountOwn(Ritual r)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == r.Owner && u.Hp[i] > 0 && Within(r, i)) r.Count++;
    }

    /// <summary>The Wild Hunt: every enemy in the ring that can be frightened loses the spell's amount of morale.</summary>
    private void Quail(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || !Within(r, t)) continue;
            var d = _sim.Content.Units[u.Def[t]];
            if (d.Hero || d.Machine || d.Undead || _sim.Combat.IsBoss(t)) continue;
            u.Morale[t] = Math.Max(0, u.Morale[t] - spell.Amount);
        }
    }

    /// <summary>
    /// The spell's units come out round the spot (open ground a unit stands on, not water or a building; spread by a hash,
    /// nearest first) and fight for its time, then go. Trolls bursting up strike and throw down the enemies over them.
    /// </summary>
    private void MakeUnits(Ritual r, GrandSpellDef spell, bool burst)
    {
        if (spell.Unit == null || !_sim.Content.TryGetUnit(spell.Unit, out var def)) return;
        var w = _sim.World;
        var spots = new List<(long D, uint H, int X, int Z, int Y)>();
        for (int dz = -MadeReach; dz <= MadeReach; dz++)
        for (int dx = -MadeReach; dx <= MadeReach; dx++)
        {
            int x = r.X + dx, z = r.Z + dz;
            if (dx * dx + dz * dz > MadeReach * MadeReach || !w.InBounds(x, 1, z)) continue;
            if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y < 1 || Math.Abs(y - r.Y) > Height || w.Get(x, y, z) == BlockType.Water) continue;
            spots.Add((dx * dx + dz * dz, DeterministicRandom.Hash(x, z, _sim.Seed + 919), x, z, y));
        }
        spots.Sort((a, b) => a.H != b.H ? a.H.CompareTo(b.H) : a.D.CompareTo(b.D));
        for (int k = 0; k < spots.Count && r.Made.Count < Math.Max(1, spell.Most); k++)
        {
            var s = spots[k];
            int id = _sim.SpawnUnit(r.Owner, def.Id, s.X, s.Z, s.Y);
            if (id < 0) continue;
            _sim.Powers.Summon(id, r.Lands + spell.Ticks);
            r.Made.Add(id);
        }
        Made += r.Made.Count;
        r.Count += r.Made.Count;
        if (!burst || r.Made.Count == 0) return;
        var u = U;
        var hit = new List<(int T, int By)>();
        Fix64 b2 = Fix64.FromInt(BlastReach * BlastReach);
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t)) continue;
            foreach (int id in r.Made)
            {
                int i = u.IndexOf(id);
                Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
                if (Math.Abs(u.Y[i] - u.Y[t]) <= 2 && dx * dx + dz * dz <= b2) { hit.Add((t, i)); break; }
            }
        }
        foreach (var (t, i) in hit) Strike(t, spell.Amount, DownTicks, u.X[i], u.Z[i]);
    }

    /// <summary>
    /// The reaping: the life is torn out of every living enemy in the ring (the spell's amount; not the dead, machines or
    /// ships), mending the dead of its own there by as much; each it kills that is no hero rises as the spell's unit for its time.
    /// </summary>
    private void Reap(Ritual r, GrandSpellDef spell)
    {
        var u = U;
        var risen = new List<(int X, int Z, int Y)>();
        for (int t = 0; t < u.Count; t++)
        {
            if (!Foe(r, t) || !Within(r, t)) continue;
            var d = _sim.Content.Units[u.Def[t]];
            if (d.Undead || d.Machine) continue;
            if (u.Hp[t] <= spell.Amount && !d.Hero && !d.OneOfAKind && !_sim.Combat.IsBoss(t))
                risen.Add((u.X[t].FloorToInt(), u.Z[t].FloorToInt(), u.Y[t]));
            _sim.Combat.Crush(t, spell.Amount);
            r.Struck.Add(u.Id[t]);
            r.Count++;
            Struck++;
        }
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != r.Owner || u.Hp[i] <= 0 || !Within(r, i) || !_sim.Content.Units[u.Def[i]].Undead) continue;
            u.Hp[i] = Math.Min(_sim.MaxHpOf(i), u.Hp[i] + spell.Amount);
        }
        if (spell.Unit == null || !_sim.Content.TryGetUnit(spell.Unit, out var dead)) return;
        foreach (var (x, z, y) in risen)
        {
            if (r.Made.Count >= Math.Max(1, spell.Most)) break;
            int id = _sim.SpawnUnit(r.Owner, dead.Id, x, z, y);
            if (id < 0) continue;
            _sim.Powers.Summon(id, r.Lands + spell.Ticks);
            r.Made.Add(id);
            Made++;
        }
    }

    // --- In the fighting ------------------------------------------------------------------------

    /// <summary>True if unit t is marked for death by a Mark of a Thousand Blades of player <paramref name="by"/>'s now.</summary>
    public bool MarkedBy(int t, int by) =>
        _marked.Count > 0 && (uint)t < (uint)U.Count && _marked.TryGetValue(U.Id[t], out var m) && m.By == by && m.Until > _sim.Tick;

    /// <summary>True if unit t is marked for death now, by anyone.</summary>
    public bool Marked(int t) => _marked.Count > 0 && (uint)t < (uint)U.Count && _marked.TryGetValue(U.Id[t], out var m) && m.Until > _sim.Tick;

    /// <summary>Percent more unit i's hit on unit t deals by a grand spell: t marked for death by i's side.</summary>
    public int MarkMore(int i, int t)
    {
        if (_marked.Count == 0 || (uint)i >= (uint)U.Count) return 0;
        int by = U.Owner[i];
        return MarkedBy(t, by) ? SpellOf(by)?.Amount ?? 0 : 0;
    }

    /// <summary>Percent less unit t takes by a grand spell: under its side's Great Rune.</summary>
    public int Guard(int t)
    {
        if (_rituals.Count == 0 || (uint)t >= (uint)U.Count) return 0;
        int owner = U.Owner[t];
        foreach (var r in _rituals)
            if (r.Landed && r.Owner == owner && r.Kind == GrandSpellKind.Rune && Within(r, t)) return SpellOf(owner)?.Amount ?? 0;
        return 0;
    }

    /// <summary>
    /// True if enemy j is one unit i's battle sense goes for first by a grand spell: a caster of a rival's channelling one (cut it
    /// down and the spell is broken), or one marked for death by i's side.
    /// </summary>
    public bool Exposed(int i, int j)
    {
        if (!Any) return false;
        if (Channelling(j)) return true;
        return MarkedBy(j, U.Owner[i]);
    }

    // --- Where to work it -----------------------------------------------------------------------

    /// <summary>True if the grand spell helps its own side (the rune) rather than striking the enemy.</summary>
    public static bool Aids(GrandSpellKind kind) => kind == GrandSpellKind.Rune;

    /// <summary>Enemy fighters a grand spell that strikes wants within its reach before auto-cast works it.</summary>
    public const int StrikeLeast = 6;
    /// <summary>Fighters of its own and of the enemy's each the rune wants within its reach.</summary>
    public const int AidLeast = 4;

    /// <summary>A fighting unit (not a worker, cart or boat), alive, not aboard, not an illusion.</summary>
    private bool Fighter(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Illusion[i] > 0 || u.Subdued[i]) return false;
        var d = _sim.Content.Units[u.Def[i]];
        return d.Role != UnitRole.Worker && d.Role != UnitRole.Hauler && d.Role != UnitRole.Trader && !d.IsBoat;
    }

    /// <summary>
    /// The best spot the player sees, within <see cref="Reach"/> of a caster of theirs that can lead it, to work their grand
    /// spell on now, as auto-cast and computer players pick it: for one that strikes, the enemy fighter round which the most
    /// enemy fighters stand within its ring (at least <see cref="StrikeLeast"/>, or <paramref name="strikeLeast"/>); for the
    /// rune, its own fighter round which the most of its own and the enemy's stand (at least <see cref="AidLeast"/> of each, or
    /// <paramref name="aidLeast"/>). False if there is none worth it.
    /// </summary>
    public bool BestSpot(int player, out int x, out int z, int strikeLeast = 0, int aidLeast = 0)
    {
        x = z = -1;
        if (SpellOf(player) is not { } spell) return false;
        int strike = Math.Max(StrikeLeast, strikeLeast), aidAt = Math.Max(AidLeast, aidLeast);
        bool aid = Aids(spell.Kind);
        bool sky = spell.Kind is GrandSpellKind.Meteors or GrandSpellKind.Storm or GrandSpellKind.Acid;
        var u = U;
        var own = new List<int>();
        var foes = new List<int>();
        var leaders = new List<int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] == player && CanLead(i, spell)) leaders.Add(i);
            if (!Fighter(i)) continue;
            if (u.Owner[i] == player) own.Add(i);
            else if (Hostile(player, u.Owner[i]) && u.Owner[i] < Simulation.WildPlayer && (!_sim.Fog || _sim.Vision.SeesUnit(player, i))
                && !(sky && Sheltered(i))) foes.Add(i); // a storm from the sky is not worked on those under cover

        }
        if (foes.Count == 0 || leaders.Count == 0) return false;
        int reach = spell.Radius;
        Fix64 r2 = Fix64.FromInt(reach * reach);
        long lead2 = (long)Reach * Reach;
        int bestScore = 0, bestId = int.MaxValue;
        foreach (int c in aid ? own : foes)
        {
            int cx = u.X[c].FloorToInt(), cz = u.Z[c].FloorToInt();
            if (_sim.Fog && !_sim.Vision.Sees(player, cx, cz)) continue;
            bool led = false;
            foreach (int l in leaders)
            {
                long dx = u.X[l].FloorToInt() - cx, dz = u.Z[l].FloorToInt() - cz;
                if (dx * dx + dz * dz <= lead2) { led = true; break; }
            }
            if (!led) continue;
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
            }
            else
            {
                if (nFoe < strike) continue;
                score = nFoe;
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

    // --- Hash -----------------------------------------------------------------------------------

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        for (int p = 0; p < Simulation.WildPlayer; p++) { Mix(_ready[p]); Mix(_auto[p] ? 1 : 0); }
        Mix(_rituals.Count);
        foreach (var r in _rituals)
        {
            Mix(r.Owner); Mix((int)r.Kind); Mix(r.Caster); Mix(r.X); Mix(r.Y); Mix(r.Z); Mix(r.Lands); Mix(r.Ends);
            Mix(r.Landed ? 1 : 0); Mix(r.Count); Mix(r.Strikes.Count); Mix(r.Made.Count);
        }
        foreach (var (id, m) in _marked) { Mix(id); Mix(m.Until); Mix(m.By); }
        Mix(Begun); Mix(Landings); Mix(BrokenCount);
        return h;
    }
}
