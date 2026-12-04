using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Thick hides (a <see cref="TechEffectType.ThickHides"/> tech, <c>orc_thick_hides</c>; see "Thick hides" in
/// docs/rules.md): a unit of a player who has it takes the effect's <see cref="TechEffect.Percent"/> less from every hit
/// of a ranged unit (a shot, or a shot's splash), after armour, shields, runes and bark (see <see cref="ThickHidesOf"/>,
/// used in <c>Wound</c>). Melee blows land as ever. Machines, ships, illusions and wild monsters gain nothing. It is
/// worked out as the hit lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots on units since the match began that a thick hide turned some of (the Orcs' Thick hides).</summary>
    public long HideHits { get; private set; }

    /// <summary>Hit points thick hides have turned since the match began (the Orcs' Thick hides).</summary>
    public long HideTurned { get; private set; }

    /// <summary>Percent less unit i takes from a shot for its side's Thick hides, 0 if it gains nothing.</summary>
    public int ThickHidesOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        int percent = _sim.Economy.ThickHidesPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        return def.Machine || def.IsBoat ? 0 : percent;
    }

    /// <summary>The damage of a hit by a unit of kind <paramref name="by"/> on unit t after t's Thick hides; a hit always deals 1.</summary>
    private int ThickHides(UnitDef by, int t, int damage)
    {
        if (damage <= 1 || !by.IsRanged) return damage;
        int percent = ThickHidesOf(t);
        if (percent <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - percent) / 100);
        if (left < damage)
        {
            HideHits++;
            HideTurned += damage - left;
        }
        return left;
    }
}
