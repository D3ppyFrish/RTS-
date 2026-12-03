using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Low in the water (a <see cref="TechEffectType.LowWater"/> tech, <c>reptile_low_water</c>; see "Low in
/// the water" in docs/rules.md): an amphibious unit of a player who has it, standing with its feet in the water
/// (<see cref="InWater"/>), takes the effect's <see cref="TechEffect.Percent"/> less from every hit of a ranged unit
/// (a shot, or a shot's splash), after armour, shields, runes and bark (see <see cref="LowWaterOf"/>, used in
/// <c>Wound</c>). Melee blows land as ever. Machines, ships, illusions, wild monsters and anyone aboard a ship gain
/// nothing. It is worked out from where the struck unit stands as the hit lands, so there is nothing to keep from tick
/// to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots on units since the match began that the water turned some of (the Reptilians' Low in the water).</summary>
    public long LowWaterHits { get; private set; }

    /// <summary>Hit points the water has turned since the match began (the Reptilians' Low in the water).</summary>
    public long LowWaterTurned { get; private set; }

    /// <summary>Percent less unit i takes from a shot now for its side's Low in the water, 0 if it gains nothing.</summary>
    public int LowWaterOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        int percent = _sim.Economy.LowWaterPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (!def.Amphibious || def.Machine || def.IsBoat) return 0;
        return InWater(i) ? percent : 0;
    }

    /// <summary>True if unit i lies low in the water now, shots on it dealing less (see <see cref="LowWaterOf"/>).</summary>
    public bool LowInWater(int i) => LowWaterOf(i) > 0;

    /// <summary>The damage of a hit by a unit of kind <paramref name="by"/> on unit t after t's Low in the water; a hit always deals 1.</summary>
    private int LowWater(UnitDef by, int t, int damage)
    {
        if (damage <= 1 || !by.IsRanged) return damage;
        int percent = LowWaterOf(t);
        if (percent <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - percent) / 100);
        if (left < damage)
        {
            LowWaterHits++;
            LowWaterTurned += damage - left;
        }
        return left;
    }
}
