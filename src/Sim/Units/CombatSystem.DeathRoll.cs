namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Death roll (a <see cref="Content.TechEffectType.DeathRoll"/> tech, <c>reptile_death_roll</c>; see
/// "Death roll" in docs/rules.md): a melee blow of a unit of a player who has it, standing with its feet in the water
/// (<see cref="InWater"/>), that lands on an enemy unit in the water too which is not amphibious, seizes it and rolls it
/// under, and deals the effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="Rolled"/>). Shots, splash,
/// machines, ships and illusions do not roll, and nor does anyone on a ship or a ship itself. It is worked out from where
/// the two stand as the blow lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows landed since the match began by units rolling their foe under the water.</summary>
    public long DeathRolls { get; private set; }

    /// <summary>
    /// Percent more unit i's melee blow on unit t deals for its owner's Death roll: both in the water, t not amphibious; 0
    /// if it does not roll.
    /// </summary>
    public int RollOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || (uint)t >= (uint)u.Count || i == t) return 0;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0 || u.Aboard[t] != 0) return 0;
        int percent = _sim.Economy.DeathRollPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (def.IsRanged || def.Machine || def.IsBoat) return 0;
        var foe = Def(t);
        if (foe.Amphibious || foe.IsBoat || u.Owner[t] == u.Owner[i]) return 0;
        return InWater(i) && InWater(t) ? percent : 0;
    }

    /// <summary>True if unit i, a unit of a player with Death roll, could roll a foe under where it stands now.</summary>
    public bool CanRoll(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Owner[i] >= Simulation.WildPlayer || _sim.Economy.DeathRollPercent(u.Owner[i]) <= 0) return false;
        var def = Def(i);
        return !def.IsRanged && !def.Machine && !def.IsBoat && u.Aboard[i] == 0 && InWater(i);
    }

    /// <summary>Unit i's blow on unit t after its Death roll (see <see cref="RollOf"/>), counting it if it rolled.</summary>
    private int Rolled(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int roll = RollOf(i, t);
        if (roll <= 0) return damage;
        DeathRolls++;
        return damage * (100 + roll) / 100;
    }
}
