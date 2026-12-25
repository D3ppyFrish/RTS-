using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What an elemental combo did (see <see cref="CombatSystem.Reactions"/>).</summary>
public enum ReactionKind : byte
{
    /// <summary>Lightning ran through the water from one unit to another.</summary>
    Conduct,
    /// <summary>A unit wading in water was frozen fast in an ice bridge.</summary>
    Freeze,
    /// <summary>A heavy blow shattered the ice round a frozen unit.</summary>
    Shatter,
    /// <summary>Fire melted ice.</summary>
    Melt,
}

/// <summary>
/// An elemental combo, for the game to draw: what it was, when, where it began and where it ended (the same spot but
/// for lightning running through the water, which goes from the struck to the jolted), and the unit it reached (0 for
/// none). Not part of the game state.
/// </summary>
public readonly record struct Reaction(long Tick, ReactionKind Kind, Fix64 FromX, int FromY, Fix64 FromZ, Fix64 ToX, int ToY, Fix64 ToZ, int Unit);

/// <summary>
/// Elemental combos (see "Elemental combos" in docs/rules.md): spells, weapons and the ground react, so a player can
/// set one up with another.
/// <list type="bullet">
/// <item><b>Lightning through water</b> (<see cref="Conduct"/>): a hit charged with lightning (<see cref="UnitDef.Lightning"/>:
/// the mages' blasts) that lands on a unit with its feet in water (<see cref="InWater"/>) runs through the water to every
/// other enemy of the striker's standing in water within <see cref="ConductRadius"/> columns, at
/// <see cref="ConductPercent"/>% of the hit as a splash (shields do not stop it), and jolts them all
/// (<see cref="JoltTicks"/>: they neither walk nor strike). A storm's bolt that strikes water or a unit in it
/// (<see cref="StrikeWater"/>) does the same to everyone in the water round it, by no one.</item>
/// <item><b>Frozen in the ice</b>: an ice bridge frozen over shallow water where the caster's enemies wade freezes them
/// fast in it (<see cref="SpellSystem"/>, <see cref="Freeze"/>) for <see cref="FreezeTicks"/> (<see cref="UnitStore.Frozen"/>):
/// they neither walk nor strike, as if asleep, but stay awake. Heroes, machines, ships and illusions are not frozen.</item>
/// <item><b>Shattered</b> (<see cref="Shatter"/>): a heavy blow (a crushing hit, or any blow of heavy infantry) that lands
/// on a frozen unit shatters the ice round it: it deals <see cref="ShatterPercent"/>% more and the unit is free.</item>
/// <item><b>Melted</b>: fire that lands within <see cref="MeltRadius"/> columns of an ice bridge (the siege engineer's fire
/// pots) melts its ice there at once (<see cref="SpellSystem.MeltAround"/>), so whoever is crossing on it falls into the
/// river, and the frozen go free.</item>
/// </list>
/// Battle sense, automation and the computer players look for these (<see cref="Combo"/>).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How far (columns) lightning runs through the water from the unit it struck.</summary>
    public const int ConductRadius = 5;
    /// <summary>Percent of the hit that the others in the water take.</summary>
    public const int ConductPercent = 60;
    /// <summary>Ticks a jolt of lightning holds a unit: it neither walks nor strikes (1 second).</summary>
    public const int JoltTicks = Simulation.TicksPerSecond;
    /// <summary>How far (columns) a storm's bolt that strikes water runs through it.</summary>
    public const int StrikeRadius = 6;
    /// <summary>What a storm's bolt running through the water deals to each unit in it.</summary>
    public const int StrikeDamage = 20;
    /// <summary>Ticks a unit frozen in an ice bridge stays frozen fast (6 seconds).</summary>
    public const int FreezeTicks = 6 * Simulation.TicksPerSecond;
    /// <summary>Percent more a heavy blow deals to a frozen unit as it shatters the ice.</summary>
    public const int ShatterPercent = 100;
    /// <summary>How far (columns) round where fire lands the ice of an ice bridge melts.</summary>
    public const int MeltRadius = 2;
    /// <summary>Weight (percent of the squared distance, see <see cref="TargetWeight"/>) of an enemy a unit can set off a combo on.</summary>
    public const int ComboWeight = 40;
    /// <summary>Ticks a combo is kept in <see cref="Reactions"/> for the game to draw.</summary>
    public const int ReactionTicks = 2 * Simulation.TicksPerSecond;

    private readonly List<Reaction> _reactions = new();
    private readonly List<int> _wet = new();

    /// <summary>The combos of the last <see cref="ReactionTicks"/> ticks, oldest first, for drawing.</summary>
    public IReadOnlyList<Reaction> Reactions => _reactions;

    /// <summary>Units jolted by lightning running through the water since the match began (each time counts).</summary>
    public long Conducted { get; private set; }
    /// <summary>Units frozen fast in an ice bridge since the match began.</summary>
    public long FrozenFast { get; private set; }
    /// <summary>Frozen units shattered free by a heavy blow since the match began.</summary>
    public long Shattered { get; private set; }
    /// <summary>Times fire melted the ice of an ice bridge since the match began.</summary>
    public long Melted { get; private set; }

    /// <summary>True if unit i is frozen fast in the ice now.</summary>
    public bool IsFrozen(int i) => (uint)i < (uint)U.Count && U.Frozen[i] > 0;

    /// <summary>True if unit t can be frozen at all: no hero, machine, ship or illusion, not aboard a ship, not dead.</summary>
    public bool Freezable(int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count) return false;
        var def = Def(t);
        return !def.Hero && !def.Machine && !def.IsBoat && u.Illusion[t] == 0 && u.Aboard[t] == 0 && u.Hp[t] > 0;
    }

    /// <summary>True if a hit of a unit of type <paramref name="def"/> is heavy enough to shatter ice: a crushing hit, or heavy infantry's.</summary>
    public static bool Shatters(UnitDef def) => def.Attack == AttackKind.Crush || def.Role == UnitRole.HeavyInfantry;

    /// <summary>
    /// True if unit i can set off a combo on enemy j now: its lightning on j in the water, its heavy blow on j frozen, or its
    /// fire on the ice j stands on. Battle sense counts such an enemy as nearer (<see cref="ComboWeight"/>), and the
    /// computer players' fighting goes for it as for one it is strong against.
    /// </summary>
    public bool Combo(int i, UnitDef def, int j)
    {
        var u = U;
        if ((uint)j >= (uint)u.Count) return false;
        if (def.Lightning && InWater(j)) return true;
        if (u.Frozen[j] > 0 && Shatters(def) && def.Splash <= Fix64.Zero) return true;
        return def.Ignites && OnIce(j);
    }

    /// <summary>True if unit j stands on ice.</summary>
    public bool OnIce(int j)
    {
        var u = U;
        return (uint)j < (uint)u.Count && u.Y[j] > 0 && World.Get(u.X[j].FloorToInt(), u.Y[j] - 1, u.Z[j].FloorToInt()) == BlockType.Ice;
    }

    /// <summary>
    /// Unit i's hit charged with lightning has landed on unit t: if t stands in water it runs through the water to the
    /// other enemies of i's in it within <see cref="ConductRadius"/> (see the top of this file). The damage it dealt them.
    /// </summary>
    private int Conduct(int i, UnitDef def, int t)
    {
        var u = U;
        if (!def.Lightning || !InWater(t)) return 0;
        Jolt(t);
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(ConductRadius), 1, u.Owner[i], allies: false, _wet);
        int dealt = 0;
        foreach (int j in _wet)
        {
            if (j == t || !InWater(j) || u.Aboard[j] != 0 || u.Hp[j] <= 0) continue;
            dealt += Wound(i, def, j, splash: true, percent: ConductPercent).Damage;
            Jolt(j);
            Conducted++;
            _reactions.Add(new Reaction(_sim.Tick, ReactionKind.Conduct, u.X[t], u.Y[t], u.Z[t], u.X[j], u.Y[j], u.Z[j], u.Id[j]));
        }
        return dealt;
    }

    /// <summary>
    /// A storm's bolt struck (x, y, z): if it struck water, or one of the units it hit stands in water, it runs through the
    /// water to everyone standing in it within <see cref="StrikeRadius"/> (by no one, like the bolt). Called by the
    /// lightning before <see cref="Step"/>; the units it jolted.
    /// </summary>
    internal int StrikeWater(int x, int y, int z)
    {
        var u = U;
        var w = World;
        bool wet = w.InBounds(x, y + 1, z) && (w.Get(x, y, z) == BlockType.Water || w.Get(x, y + 1, z) == BlockType.Water);
        for (int i = 0; i < u.Count && !wet; i++)
            if (u.Hp[i] > 0 && u.Aboard[i] == 0 && Math.Abs(u.X[i].FloorToInt() - x) <= 1 && Math.Abs(u.Z[i].FloorToInt() - z) <= 1 && InWater(i)) wet = true;
        if (!wet) return 0;
        Fix64 cx = Fix64.FromInt(x) + Fix64.Half, cz = Fix64.FromInt(z) + Fix64.Half, r = Fix64.FromInt(StrikeRadius);
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || !InWater(i) || Math.Abs(u.Y[i] - (y + 1)) > 2) continue;
            Fix64 dx = u.X[i] - cx, dz = u.Z[i] - cz;
            if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r || dx * dx + dz * dz > r * r) continue;
            // The ones right under the bolt have taken it already.
            if (Math.Abs(u.X[i].FloorToInt() - x) > 1 || Math.Abs(u.Z[i].FloorToInt() - z) > 1) Crush(i, StrikeDamage);
            Jolt(i);
            Conducted++;
            n++;
            _reactions.Add(new Reaction(_sim.Tick, ReactionKind.Conduct, cx, y + 1, cz, u.X[i], u.Y[i], u.Z[i], u.Id[i]));
        }
        return n;
    }

    /// <summary>Unit j is jolted: for <see cref="JoltTicks"/> it neither walks nor strikes (not heroes, machines, ships or illusions).</summary>
    private void Jolt(int j)
    {
        var u = U;
        if (!Staggerable(j)) return;
        u.Stunned[j] = Math.Max(u.Stunned[j], JoltTicks);
        u.Cooldown[j] = Math.Max(u.Cooldown[j], JoltTicks);
    }

    /// <summary>
    /// Unit t, wading where an ice bridge of <paramref name="owner"/>'s has just frozen, is frozen fast in it if it is that
    /// player's enemy and can be (see <see cref="Freezable"/>). Called by <see cref="SpellSystem"/>. True if it was frozen.
    /// </summary>
    internal bool Freeze(int owner, int t)
    {
        var u = U;
        if (!Hostile(owner, u.Owner[t]) || !Freezable(t)) return false;
        u.Frozen[t] = Math.Max(u.Frozen[t], FreezeTicks);
        u.Stunned[t] = Math.Max(u.Stunned[t], FreezeTicks);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], FreezeTicks);
        FrozenFast++;
        _reactions.Add(new Reaction(_sim.Tick, ReactionKind.Freeze, u.X[t], u.Y[t], u.Z[t], u.X[t], u.Y[t], u.Z[t], u.Id[t]));
        return true;
    }

    /// <summary>Unit t goes free of the ice: it can walk and strike again.</summary>
    private void Unfreeze(int t)
    {
        var u = U;
        u.Frozen[t] = 0;
        u.Stunned[t] = Math.Min(u.Stunned[t], 1);
        u.Cooldown[t] = Math.Min(u.Cooldown[t], 1);
    }

    /// <summary>
    /// Unit i's blow of <paramref name="damage"/> lands on unit t (not a splash): if t is frozen and the blow is heavy
    /// (<see cref="Shatters"/>), it shatters the ice, dealing <see cref="ShatterPercent"/>% more, and t is free.
    /// </summary>
    private int Shatter(int i, UnitDef def, int t, int damage)
    {
        var u = U;
        if (u.Frozen[t] <= 0 || !Shatters(def) || damage <= 0) return damage;
        Unfreeze(t);
        Shattered++;
        _reactions.Add(new Reaction(_sim.Tick, ReactionKind.Shatter, u.X[i], u.Y[i], u.Z[i], u.X[t], u.Y[t], u.Z[t], u.Id[t]));
        return damage * (100 + ShatterPercent) / 100;
    }

    /// <summary>Fire landed on (x, y, z): trees there catch (see <see cref="World.FireSystem.IgniteAround"/>) and ice melts.</summary>
    private void Kindle(int x, int y, int z, int owner)
    {
        _sim.Fire.IgniteAround(x, y, z, owner);
        Melt(x, y, z);
    }

    /// <summary>Fire landed on (x, y, z): the ice of any ice bridge within <see cref="MeltRadius"/> melts (see <see cref="SpellSystem.MeltAround"/>).</summary>
    private void Melt(int x, int y, int z)
    {
        if (_sim.Spells.IceBridges.Count == 0) return;
        if (_sim.Spells.MeltAround(x, y, z, MeltRadius) == 0) return;
        Melted++;
        Fix64 fx = Fix64.FromInt(x) + Fix64.Half, fz = Fix64.FromInt(z) + Fix64.Half;
        _reactions.Add(new Reaction(_sim.Tick, ReactionKind.Melt, fx, y, fz, fx, y, fz, 0));
    }

    /// <summary>
    /// The frozen stay fast, a tick less each tick, and go free when the time is up or the ice under them is gone; old
    /// combos are forgotten.
    /// </summary>
    private void StepFrozen()
    {
        var u = U;
        var w = World;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Frozen[i] <= 0) continue;
            bool held = u.Y[i] > 0 && w.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt()) == BlockType.Ice;
            if (!held || --u.Frozen[i] == 0) Unfreeze(i);
            else
            {
                u.Stunned[i] = Math.Max(u.Stunned[i], 2);
                u.Cooldown[i] = Math.Max(u.Cooldown[i], 2);
            }
        }
        int old = 0;
        while (old < _reactions.Count && _reactions[old].Tick <= _sim.Tick - ReactionTicks) old++;
        _reactions.RemoveRange(0, old);
    }

    private void HashElements(Action<long> mix)
    {
        mix(Conducted); mix(FrozenFast); mix(Shattered); mix(Melted);
    }
}
