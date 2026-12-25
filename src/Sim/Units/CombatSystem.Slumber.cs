using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why an enchanted sleep can or cannot be cast (see <see cref="CombatSystem.CanCastSlumber(int, int, int)"/>).</summary>
public enum SleepResult
{
    Ok,
    /// <summary>The unit cannot cast a sleep at all (not an enchanter of the Fey's with Enchanted sleep).</summary>
    NoCaster,
    /// <summary>It cast too lately, or is asleep, beaten, running away, aboard a ship or in a pen.</summary>
    NotReady,
    /// <summary>Its player has too little mana.</summary>
    NoMana,
    /// <summary>The spot is off the map or further from the caster than the range.</summary>
    TooFar,
}

/// <summary>
/// Enchanted sleep, the Fey's (see "The Fey" in docs/rules.md): an enchanter whose player has the tech for it
/// (<see cref="TechEffectType.Slumber"/>) casts a sleep on a spot up to <see cref="SlumberRules.Range"/> columns off
/// (<see cref="SlumberCommand"/>), for <see cref="SlumberRules.Mana"/> mana. Up to <see cref="SlumberRules.Most"/> units
/// hostile to the caster's side within <see cref="SlumberRules.Radius"/> columns and <see cref="SlumberRules.Height"/>
/// levels of the spot, the nearest first, fall asleep for <see cref="SlumberRules.Ticks"/> (<see cref="UnitStore.Asleep"/>;
/// one already asleep sleeps on for the longer of the two). Heroes, ships, machines, illusions, units aboard a ship,
/// beaten or penned ones and units running in a stampede do not (<see cref="Sleepable"/>). A sleeper:
/// <list type="bullet">
/// <item>neither walks nor is shoved (<see cref="Rooted"/>), strikes nobody (<see cref="StepUnit"/>), heals nobody
/// (<see cref="StepHeals"/>) and does no work (<see cref="Economy.EconomySystem.Step"/>); its orders wait for it to wake;</item>
/// <item>does not break and run;</item>
/// <item>wakes as soon as anything hurts it: a blow, a shot, a splash, poison or bleeding (<see cref="Wake"/>, from
/// <see cref="Resolve"/>), so the Fey choose whom to strike first, or slip past while the rest sleep.</item>
/// </list>
/// The caster waits <see cref="SlumberRules.WaitTicks"/> (from the casting) before the next.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A sleep cast: whose it is, the spot (a column and level), and when it was cast (for the game to draw).</summary>
    public readonly record struct SleepCast(int Owner, int X, int Y, int Z, long Cast);

    // Sleeps cast lately, kept a few seconds for the game to draw, oldest first.
    private readonly List<SleepCast> _sleeps = new();

    /// <summary>Ticks a sleep cast is kept in <see cref="Sleeps"/> for the game to draw.</summary>
    public const int SleepShown = 2 * Simulation.TicksPerSecond;

    /// <summary>Sleeps cast in the last <see cref="SleepShown"/> ticks, oldest first (for the game to draw).</summary>
    public IReadOnlyList<SleepCast> Sleeps => _sleeps;

    /// <summary>Sleeps cast since the match began.</summary>
    public long SleepsCast { get; private set; }

    /// <summary>Units put to sleep since the match began.</summary>
    public long Slept { get; private set; }

    /// <summary>Sleepers woken by being hurt since the match began.</summary>
    public long Woken { get; private set; }

    /// <summary>True if unit i is asleep now.</summary>
    public bool IsAsleep(int i) => (uint)i < (uint)U.Count && U.Asleep[i] > 0;

    /// <summary>True if unit i, of its type and its player's techs, can cast a sleep at all (ready or not).</summary>
    public bool CanSlumber(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && U.Illusion[i] == 0
        && _sim.Economy.CanSlumber(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can cast a sleep now (mana aside): it can at all, its last casting is long enough ago, and it is not
    /// asleep, beaten, running away, aboard a ship, in a pen or dead.
    /// </summary>
    public bool ReadyToSlumber(int i)
    {
        var u = U;
        return CanSlumber(i) && u.SleepWait[i] == 0 && u.Asleep[i] == 0 && !u.Subdued[i] && u.Rout[i] == 0
            && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.RunStage[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// Whether caster i can cast a sleep on column (x, z) now, and if not why; the level the spot is at in
    /// <paramref name="y"/>: the ground there, or the caster's own level when the caster is under cover (underground).
    /// </summary>
    public SleepResult CanCastSlumber(int i, int x, int z, out int y)
    {
        y = -1;
        var u = U;
        if (!CanSlumber(i)) return SleepResult.NoCaster;
        if (!ReadyToSlumber(i)) return SleepResult.NotReady;
        var rules = Rules.Slumber;
        if (_sim.Economy.Player(u.Owner[i]).Mana < rules.Mana) return SleepResult.NoMana;
        var w = _sim.World;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        long dx = x - cx, dz = z - cz;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ || dx * dx + dz * dz > (long)rules.Range * rules.Range)
            return SleepResult.TooFar;
        int ground = Walk.GroundLevel(w, x, z);
        y = ground < 1 || VisionSystem.Covered(w, cx, u.Y[i], cz) ? u.Y[i] : ground;
        return SleepResult.Ok;
    }

    /// <summary>Whether caster i can cast a sleep on column (x, z) now, and if not why.</summary>
    public SleepResult CanCastSlumber(int i, int x, int z) => CanCastSlumber(i, x, z, out _);

    /// <summary>
    /// True if unit t could be put to sleep: no hero, ship, machine or illusion, and not aboard a ship, beaten, penned,
    /// running in a stampede or dead.
    /// </summary>
    public bool Sleepable(int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count) return false;
        var def = Def(t);
        return !def.OneOfAKind && !def.Machine && !def.IsBoat && u.Illusion[t] == 0 && u.Aboard[t] == 0 && !u.Subdued[t]
            && u.Penned[t] == 0 && u.RunStage[t] == 0 && u.Hp[t] > 0;
    }

    /// <summary>
    /// The units a sleep cast by <paramref name="owner"/> on (x, y, z) would put to sleep, the nearest the spot first (ties to
    /// the lowest id), at most <see cref="SlumberRules.Most"/> (see the top of this file).
    /// </summary>
    public List<int> SleepersAt(int owner, int x, int y, int z)
    {
        var u = U;
        var rules = Rules.Slumber;
        var found = new List<(Fix64 D, int Id, int I)>();
        Fix64 px = Fix64.FromInt(x) + Fix64.Half, pz = Fix64.FromInt(z) + Fix64.Half, r = Fix64.FromInt(rules.Radius);
        for (int t = 0; t < u.Count; t++)
        {
            if (!Hostile(owner, u.Owner[t]) || Math.Abs(u.Y[t] - y) > rules.Height || !Sleepable(t)) continue;
            Fix64 dx = u.X[t] - px, dz = u.Z[t] - pz;
            if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r) continue;
            Fix64 d = dx * dx + dz * dz;
            if (d > r * r) continue;
            found.Add((d, u.Id[t], t));
        }
        found.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Id.CompareTo(b.Id));
        var list = new List<int>();
        for (int k = 0; k < found.Count && k < rules.Most; k++) list.Add(found[k].I);
        return list;
    }

    /// <summary>The ready enchanter among the units nearest the spot casts a sleep there (see the top of this file).</summary>
    internal void Apply(SlumberCommand c)
    {
        var u = U;
        var rules = Rules.Slumber;
        int caster = -1;
        long best = long.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (CanCastSlumber(i, c.X, c.Z) != SleepResult.Ok) continue;
            long dx = u.X[i].FloorToInt() - c.X, dz = u.Z[i].FloorToInt() - c.Z, d = dx * dx + dz * dz;
            if (d < best || d == best && u.Id[i] < u.Id[caster])
            {
                best = d;
                caster = i;
            }
        }
        if (caster < 0 || CanCastSlumber(caster, c.X, c.Z, out int y) != SleepResult.Ok) return;
        foreach (int t in SleepersAt(c.PlayerId, c.X, y, c.Z)) FallAsleep(t, rules.Ticks);
        _sleeps.Add(new SleepCast(c.PlayerId, c.X, y, c.Z, _sim.Tick));
        _sim.Economy.SpendMana(c.PlayerId, rules.Mana);
        u.SleepWait[caster] = Math.Max(1, rules.WaitTicks);
        SleepsCast++;
    }

    /// <summary>Unit t falls asleep for the given ticks (or sleeps on, if it sleeps longer already); its orders wait for it.</summary>
    private void FallAsleep(int t, int ticks)
    {
        var u = U;
        if (u.Asleep[t] == 0)
        {
            Slept++;
        }
        u.Asleep[t] = Math.Max(u.Asleep[t], Math.Max(1, ticks));
    }

    /// <summary>Sleeper i is hurt: it wakes (from <see cref="Resolve"/>).</summary>
    private void Wake(int i)
    {
        U.Asleep[i] = 0;
        Woken++;
    }

    /// <summary>Each tick, before the fighting: sleepers sleep on a tick less, casters' waits count down, old casts are dropped.</summary>
    private void StepSlumber()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.SleepWait[i] > 0) u.SleepWait[i]--;
            if (u.Asleep[i] > 0) u.Asleep[i]--;
        }
        while (_sleeps.Count > 0 && _sim.Tick - _sleeps[0].Cast >= SleepShown) _sleeps.RemoveAt(0);
    }

    private void HashSlumber(Action<long> mix)
    {
        mix(_sleeps.Count);
        foreach (var s in _sleeps)
        {
            mix(s.Owner); mix(s.X); mix(s.Y); mix(s.Z); mix(s.Cast);
        }
        mix(SleepsCast);
        mix(Slept);
        mix(Woken);
    }
}
