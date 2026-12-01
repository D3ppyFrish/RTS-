using System;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Settlers' Forced march (a <see cref="TechEffectType.ForcedMarch"/> tech, <c>settler_march</c>; see "Forced
/// march" in docs/rules.md). A unit of a player who has it, that fights (not a worker, caravan, cart, machine or ship),
/// can be pushed on a forced march once ready (<see cref="ForcedMarchCommand"/>), keeping whatever order it has:
/// <list type="bullet">
/// <item>for <see cref="MarchRules.Ticks"/> it walks <see cref="MarchRules.Speed"/> percent faster (<see cref="MarchOf"/>,
/// used in <c>UnitMovement.Steer</c>);</item>
/// <item>then for <see cref="MarchRules.WindedTicks"/> it is winded: it walks at <see cref="MarchRules.Pace"/> percent
/// of its pace (<see cref="WindedPace"/>) and its blows and shots deal <see cref="MarchRules.Blow"/> percent
/// (<see cref="WindedBlow"/>, used in <see cref="AttackOf"/>).</item>
/// </list>
/// It cannot be pushed again until <see cref="MarchRules.WaitTicks"/> have passed from the start of the march. A
/// march pushed too close to the enemy brings the army in winded, so it is for the long road, not the last stretch.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Forced marches set off since the match began (one for each unit pushed on one).</summary>
    public long ForcedMarches { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can be pushed on a forced march at all (ready or not).</summary>
    public bool CanForceMarch(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Town[i] != 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        if (!_sim.Economy.CanForceMarch(u.Owner[i])) return false;
        var def = Def(i);
        return TechEffect.Fights(def) && !def.Machine && !def.IsBoat;
    }

    /// <summary>
    /// True if unit i can set off on a forced march now: it can march, its last march is long enough ago, and it is not
    /// beaten, aboard a ship, kept in a pen or dead.
    /// </summary>
    public bool ReadyToMarch(int i)
    {
        var u = U;
        return CanForceMarch(i) && u.MarchWait[i] == 0 && !u.Subdued[i] && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>True if unit i is on a forced march now.</summary>
    public bool OnForcedMarch(int i) => (uint)i < (uint)U.Count && U.Marching[i] > 0;

    /// <summary>True if unit i is winded after a forced march now.</summary>
    public bool IsWinded(int i) => (uint)i < (uint)U.Count && U.Winded[i] > 0;

    /// <summary>Percent faster unit i walks now for its forced march, 0 if it is not on one.</summary>
    public int MarchOf(int i) => OnForcedMarch(i) ? Rules.March.Speed : 0;

    /// <summary>Percent of its pace unit i walks at now, winded after a forced march; 100 if it is not winded.</summary>
    public int WindedPace(int i) => IsWinded(i) ? Rules.March.Pace : 100;

    /// <summary>Unit i's attack as it lands, winded after a forced march: <see cref="MarchRules.Blow"/> percent, at least 1.</summary>
    private int WindedBlow(int i, int attack) =>
        attack > 0 && U.Winded[i] > 0 ? Math.Max(1, attack * Rules.March.Blow / 100) : attack;

    /// <summary>The player's ready units among the given ones set off on a forced march where they are.</summary>
    internal void Apply(ForcedMarchCommand c)
    {
        var u = U;
        var rules = Rules.March;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!ReadyToMarch(i)) continue;
            u.Marching[i] = Math.Max(1, rules.Ticks);
            u.Winded[i] = 0;
            u.MarchWait[i] = Math.Max(rules.WaitTicks, rules.Ticks + rules.WindedTicks);
            ForcedMarches++;
        }
    }

    /// <summary>Each tick, before the fighting: marches run on into windedness, and windedness and the wait wear off.</summary>
    private void StepMarch()
    {
        var u = U;
        int winded = Rules.March.WindedTicks;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.MarchWait[i] > 0) u.MarchWait[i]--;
            if (u.Winded[i] > 0) u.Winded[i]--;
            if (u.Marching[i] > 0 && --u.Marching[i] == 0) u.Winded[i] = winded;
        }
    }
}
