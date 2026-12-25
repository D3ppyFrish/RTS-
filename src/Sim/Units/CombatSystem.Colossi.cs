using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Colossi (see "Colossi" in docs/rules.md; <c>"colossus"</c> on a unit in data/units.json, <see cref="ColossusDef"/>): each
/// faction's one towering late unit, the showpiece of a late battle.
/// <list type="bullet">
/// <item><b>One of a kind</b> (<see cref="UnitDef.OneOfAKind"/>): a player has at most one living or in training.</item>
/// <item><b>Fights as a boss</b> (<see cref="UnitDef.Boss"/>, <c>CombatSystem.Bosses.cs</c>): its telegraphed moves show a
/// ring before they land, so the foe can step out, and a move with an opening leaves it cracked open for a moment, when it
/// takes more damage and a hero's finisher lands a crushing blow. It is a boss to the hero finishers, to the powers and to
/// the army's openings.</item>
/// <item><b>Unshaken</b>: it never breaks and runs, is never frightened by a sting, never sleeps, and the powers do not
/// throw it down. It can still be staggered (the Dwarves), which costs it the move it winds up.</item>
/// <item><b>Comes with a warning</b> (<see cref="Arrived"/>): every player is told when one comes into the world, and enemy
/// soldiers within <see cref="ColossusDef.ArriveRadius"/> are knocked off their feet by its first step.</item>
/// <item><b>Weak to something</b>: beside <see cref="UnitDef.WeakTo"/> (by the attacker's role), it takes
/// <see cref="ColossusDef.Brittle"/> percent more from a kind of blow (<see cref="Brittle"/>).</item>
/// <item><b>Feeds</b> (<see cref="ColossusDef.Feeds"/>; the Bone colossus): each death with life in it near it gives it
/// back a share of its hit points.</item>
/// <item><b>Hatches</b> (<see cref="ColossusDef.Spawn"/>; the Brood mother): every <see cref="ColossusDef.SpawnTicks"/> it
/// lives, <see cref="ColossusDef.SpawnCount"/> of its brood hatch round it, while fewer than <see cref="ColossusDef.SpawnMost"/>
/// it hatched live (<see cref="Hatch"/>).</item>
/// <item><b>Topples</b> (<see cref="Toppling"/>): when it dies it goes over, away from whoever struck it down, and
/// <see cref="ColossusDef.FallTicks"/> later lands across <see cref="ColossusDef.FallLength"/> columns, crushing and
/// knocking down everyone there, its own side too; then its crew (or its bones) get up out of it
/// (<see cref="ColossusDef.Crew"/>). Every player is told it fell.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Ticks those knocked down by a colossus's first step stay down.</summary>
    public const int ArriveDown = Tps;

    /// <summary>Ticks a toppled colossus is kept in <see cref="Topplings"/> after it landed (for drawing the dust).</summary>
    public const int ToppledTicks = 3 * Tps;

    /// <summary>A colossus coming into the world (for drawing its arrival; not part of the state).</summary>
    public readonly record struct ColossusArrival(long Tick, int Id, int Def, int Owner, Fix64 X, int Y, Fix64 Z, int Struck);

    /// <summary>
    /// A colossus going over: where it stood, the way it falls (a unit length (Dx, Dz)), and the tick it lands
    /// (<see cref="Lands"/>); <see cref="Struck"/> is how many it fell on, once it has.
    /// </summary>
    public sealed record Toppling(long Tick, int Id, int Def, int Owner, Fix64 X, int Y, Fix64 Z, Fix64 Dx, Fix64 Dz, long Lands)
    {
        public int Struck { get; internal set; }
    }

    // The colossi seen so far, by unit id (each arrives once).
    private readonly SortedSet<int> _colossi = new();
    private readonly List<ColossusArrival> _arrivals = new();
    private readonly List<Toppling> _topplings = new();
    private readonly List<int> _feeders = new();
    // Each hatching colossus's living brood, by its unit id (see Hatch).
    private readonly SortedDictionary<int, List<int>> _broods = new();

    /// <summary>Units hatched by colossi (<see cref="ColossusDef.Spawn"/>) since the match began.</summary>
    public long ColossusHatched { get; private set; }

    /// <summary>How many of the brood colossus i hatched are alive (see <see cref="ColossusDef.Spawn"/>).</summary>
    public int BroodOf(int i)
    {
        if ((uint)i >= (uint)U.Count || !_broods.TryGetValue(U.Id[i], out var brood)) return 0;
        int n = 0;
        foreach (int id in brood)
            if (U.IndexOf(id) is var k && k >= 0 && U.Hp[k] > 0) n++;
        return n;
    }

    /// <summary>The colossi that came into the world in the last <see cref="LandingTicks"/> ticks, oldest first.</summary>
    public IReadOnlyList<ColossusArrival> Arrivals => _arrivals;

    /// <summary>Colossi going over now or that landed in the last <see cref="ToppledTicks"/> ticks, oldest first.</summary>
    public IReadOnlyList<Toppling> Topplings => _topplings;

    /// <summary>Colossi that came into the world since the match began.</summary>
    public long ColossiArrived { get; private set; }
    /// <summary>Colossi that fell since the match began.</summary>
    public long ColossiFallen { get; private set; }
    /// <summary>Units fallen on by toppling colossi since the match began.</summary>
    public long ToppleHits { get; private set; }
    /// <summary>Hit points colossi got back from deaths near them (<see cref="ColossusDef.Feeds"/>) since the match began.</summary>
    public long ColossusFed { get; private set; }

    /// <summary>True if unit i is a living colossus.</summary>
    public bool IsColossus(int i) => (uint)i < (uint)U.Count && U.Hp[i] > 0 && Def(i).Colossus != null;

    /// <summary>The player's living colossus (an index), or -1.</summary>
    public int ColossusOf(int player)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Hp[i] > 0 && Def(i).Colossus != null) return i;
        return -1;
    }

    /// <summary>
    /// Colossus i is in the world: the first time it is seen, every player is told and the enemy soldiers round it are
    /// knocked off their feet (from <see cref="StepBosses"/>, which looks at every boss each tick).
    /// </summary>
    private void Arrived(int i, ColossusDef c)
    {
        var u = U;
        if (!_colossi.Add(u.Id[i])) return;
        int struck = 0;
        if (c.ArriveRadius > 0)
        {
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(c.ArriveRadius), MoveHeight, u.Owner[i], allies: false, _inRing);
            foreach (int j in _inRing)
            {
                if (Spared(j)) continue;
                var d = Def(j);
                if (d.Machine || d.IsBoat || d.OneOfAKind || IsBoss(j)) continue;
                u.Stunned[j] = Math.Max(u.Stunned[j], ArriveDown);
                u.Cooldown[j] = Math.Max(u.Cooldown[j], ArriveDown);
                struck++;
            }
        }
        ColossiArrived++;
        _arrivals.Add(new ColossusArrival(_sim.Tick, u.Id[i], u.Def[i], u.Owner[i], u.X[i], u.Y[i], u.Z[i], struck));
        _sim.Events.Colossus(i, fell: false);
    }

    /// <summary>Unit t's hit's damage after what it is brittle to: more from the kind of blow a colossus is weak to.</summary>
    private int Brittle(UnitDef attacker, int t, int damage)
    {
        if (damage <= 0 || Def(t).Colossus is not { } c) return damage;
        int more = c.Brittle[(int)attacker.Attack];
        return more > 0 ? damage * (100 + more) / 100 : damage;
    }

    /// <summary>
    /// Dead unit d (from <see cref="Resolve"/>): a colossus goes over, away from its killer (an index, or -1); any other
    /// death with life in it feeds the colossi near it that feed.
    /// </summary>
    private void ColossusDeath(int d, int killer)
    {
        var u = U;
        var def = Def(d);
        if (def.Colossus is { } c)
        {
            Fix64 dx = Fix64.Zero, dz = Fix64.Zero;
            if (killer >= 0)
            {
                dx = u.X[d] - u.X[killer];
                dz = u.Z[d] - u.Z[killer];
            }
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            if (len < Fix64.Half)
            {
                // Struck down from right under it, or by nobody: it goes over the way it faces from its id.
                (dx, dz) = (u.Id[d] & 3) switch { 0 => (Fix64.One, Fix64.Zero), 1 => (Fix64.Zero, Fix64.One), 2 => (-Fix64.One, Fix64.Zero), _ => (Fix64.Zero, -Fix64.One) };
                len = Fix64.One;
            }
            _topplings.Add(new Toppling(_sim.Tick, u.Id[d], u.Def[d], u.Owner[d], u.X[d], u.Y[d], u.Z[d], dx / len, dz / len,
                _sim.Tick + c.FallTicks));
            ColossiFallen++;
            _sim.Events.Colossus(d, fell: true);
            return;
        }
        if (_colossi.Count == 0 || !def.Bleeds || u.Illusion[d] > 0 || def.Machine || def.IsBoat) return;
        // Some life with it: the colossi that feed on death near it take a share.
        _feeders.Clear();
        foreach (int id in _colossi)
            if (u.IndexOf(id) is var k && k >= 0 && k != d && u.Hp[k] > 0 && Def(k).Colossus is { Feeds: > 0 } f
                && u.Owner[k] != u.Owner[d] && Within(k, d, Fix64.FromInt(f.FeedRadius))) _feeders.Add(k);
        foreach (int k in _feeders)
        {
            int max = _sim.MaxHpOf(k);
            int gain = Math.Min(max * Def(k).Colossus!.Feeds / 100, max - (u.Hp[k] - _pending[k]));
            if (gain <= 0) continue;
            u.Hp[k] = Math.Min(max, u.Hp[k] + gain);
            ColossusFed += gain;
        }
    }

    /// <summary>
    /// Each tick (after the bosses): the toppling colossi that hit the ground now crush whoever is under them and their crew
    /// gets up; the arrivals and topplings that are done with are forgotten, as are the colossi no longer in the world.
    /// </summary>
    private void StepColossi()
    {
        long tick = _sim.Tick;
        int old = 0;
        while (old < _arrivals.Count && _arrivals[old].Tick <= tick - LandingTicks) old++;
        _arrivals.RemoveRange(0, old);
        for (int k = 0; k < _topplings.Count; k++)
            if (_topplings[k].Lands == tick) Topple(_topplings[k]);
        if (_colossi.Count > 0) Hatch();
        _topplings.RemoveAll(t => t.Lands <= tick - ToppledTicks);
        if (tick % Tps == 0 && _colossi.Count > 0)
            _colossi.RemoveWhere(id => U.IndexOf(id) is var k && (k < 0 || U.Hp[k] <= 0));
        if (tick % Tps == 0 && _broods.Count > 0)
        {
            _gone.Clear();
            foreach (var (id, brood) in _broods)
            {
                brood.RemoveAll(b => U.IndexOf(b) is var k && (k < 0 || U.Hp[k] <= 0));
                if (brood.Count == 0 && !_colossi.Contains(id)) _gone.Add(id);
            }
            foreach (int id in _gone) _broods.Remove(id);
        }
    }

    private readonly List<int> _gone = new();

    /// <summary>
    /// Each colossus that hatches (<see cref="ColossusDef.Spawn"/>) and is due: its brood hatches round it, a column or two
    /// off on standing ground, while fewer than <see cref="ColossusDef.SpawnMost"/> of what it hatched live. Not aboard,
    /// nor while it is held asleep or underground.
    /// </summary>
    private void Hatch()
    {
        var u = U;
        long tick = _sim.Tick;
        foreach (int id in _colossi)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0 || Def(i).Colossus is not { Spawn: { } spawn } c || c.SpawnCount <= 0) continue;
            if ((tick + id) % c.SpawnTicks != 0 || u.Owner[i] >= Simulation.WildPlayer || u.Aboard[i] != 0) continue;
            if (!_broods.TryGetValue(id, out var brood)) _broods[id] = brood = new List<int>();
            brood.RemoveAll(b => u.IndexOf(b) is var k && (k < 0 || u.Hp[k] <= 0));
            int room = Math.Min(c.SpawnCount, c.SpawnMost - brood.Count);
            for (int n = 0; n < room; n++)
            {
                // Round it, a different side each time: east, west, south, north, then the corners.
                var (ox, oz) = ((n + (int)(tick / c.SpawnTicks)) & 7) switch
                {
                    0 => (2, 0), 1 => (-2, 0), 2 => (0, 2), 3 => (0, -2), 4 => (2, 2), 5 => (-2, -2), 6 => (2, -2), _ => (-2, 2),
                };
                int x = u.X[i].FloorToInt() + ox, z = u.Z[i].FloorToInt() + oz;
                if (x < 0 || z < 0 || x >= _sim.World.SizeX || z >= _sim.World.SizeZ) continue;
                var (sx, sz, sy) = _sim.StandingGoal(x, z, u.Y[i]);
                if (Math.Abs(sy - u.Y[i]) > 3) continue;
                int made = _sim.SpawnUnit(u.Owner[i], spawn.Id, sx, sz, sy);
                if (made < 0) continue;
                brood.Add(made);
                ColossusHatched++;
            }
        }
    }

    /// <summary>A toppling colossus lands: everyone along its line of fall is crushed and knocked down, then its crew gets up.</summary>
    private void Topple(Toppling t)
    {
        var u = U;
        var def = _sim.Content.Units[t.Def];
        var c = def.Colossus!;
        Fix64 length = Fix64.FromInt(c.FallLength), width = c.FallWidth;
        int struck = 0;
        for (int j = 0; j < u.Count; j++)
        {
            if (Spared(j) || Math.Abs(u.Y[j] - t.Y) > MoveHeight) continue;
            Fix64 rx = u.X[j] - t.X, rz = u.Z[j] - t.Z;
            Fix64 along = rx * t.Dx + rz * t.Dz;
            if (along < -Fix64.Half || along > length) continue;
            Fix64 across = Fix64.Abs(rx * t.Dz - rz * t.Dx);
            if (across > width) continue;
            var target = Def(j);
            int damage = Tender(j, Body.Damage(c.FallDamage, target.Body, BodyPart.Torso, AttackKind.Crush, Armour(j, BodyPart.Torso)));
            _pending[j] += damage;
            if (c.FallDown > 0 && !target.Machine && !target.IsBoat && !IsBoss(j))
            {
                u.Stunned[j] = Math.Max(u.Stunned[j], c.FallDown);
                u.Cooldown[j] = Math.Max(u.Cooldown[j], c.FallDown);
            }
            struck++;
        }
        t.Struck = struck;
        ToppleHits += struck;
        // The crew (or the bones) get up where it lies, along its length.
        if (c.Crew is { } crew && c.CrewCount > 0 && t.Owner < Simulation.WildPlayer)
            for (int n = 0; n < c.CrewCount; n++)
            {
                Fix64 at = Fix64.FromInt(1 + n * Math.Max(1, c.FallLength - 1) / Math.Max(1, c.CrewCount));
                Fix64 side = (n & 1) == 0 ? Fix64.One : -Fix64.One;
                int x = (t.X + t.Dx * at + t.Dz * side).FloorToInt(), z = (t.Z + t.Dz * at - t.Dx * side).FloorToInt();
                if (x < 0 || z < 0 || x >= _sim.World.SizeX || z >= _sim.World.SizeZ) continue;
                var (sx, sz, sy) = _sim.StandingGoal(x, z, t.Y);
                if (Math.Abs(sy - t.Y) > 3) continue;
                _sim.SpawnUnit(t.Owner, crew.Id, sx, sz, sy);
            }
    }

    private void HashColossi(Action<long> mix)
    {
        mix(_colossi.Count);
        foreach (int id in _colossi) mix(id);
        mix(_topplings.Count);
        foreach (var t in _topplings)
        {
            mix(t.Id);
            mix(t.Lands);
            mix(t.Dx.Raw);
            mix(t.Dz.Raw);
        }
        mix(ColossiArrived);
        mix(ColossusFed);
        mix(_broods.Count);
        foreach (var (id, brood) in _broods)
        {
            mix(id);
            mix(brood.Count);
            foreach (int b in brood) mix(b);
        }
    }
}
