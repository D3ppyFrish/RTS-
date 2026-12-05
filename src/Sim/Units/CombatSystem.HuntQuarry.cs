namespace Rts.Sim.Units;

/// <summary>
/// The Fey's quarry (a <see cref="Content.TechEffectType.HuntQuarry"/> tech, <c>fey_quarry</c>; see "The quarry" in
/// docs/rules.md): a blow of a unit whose player has it for that unit's type (<see cref="Economy.EconomySystem.HuntQuarryOf"/>,
/// the wild huntsmen) that lands on an enemy unit (not a splash, not stopped by a shield) at or below the effect's
/// <see cref="Content.TechEffect.Amount"/> percent of its hit points (as the blow lands, before it is dealt) deals the
/// effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="HuntQuarry(int, int, int)"/>). Shots, blows on
/// buildings and illusions gain nothing. It is worked out from the struck unit's hit points as the blow lands, so there is
/// nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows landed on wounded units since the match began that struck harder for the Fey's quarry.</summary>
    public long QuarryBlows { get; private set; }

    /// <summary>Percent more unit i's blow on unit t deals for its owner's quarry: 0 if it gains nothing.</summary>
    public int HuntQuarryOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || (uint)t >= (uint)u.Count || i == t) return 0;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Owner[t] == u.Owner[i] || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        if (u.Hp[t] <= 0 || u.Illusion[t] > 0) return 0;
        var def = Def(i);
        if (def.IsRanged) return 0;
        var (below, percent) = _sim.Economy.HuntQuarryOf(u.Owner[i], def);
        if (percent <= 0) return 0;
        return u.Hp[t] * 100 <= _sim.MaxHpOf(t) * below ? percent : 0;
    }

    /// <summary>The damage of unit i's blow on unit t after its owner's quarry (see the top of this file).</summary>
    private int HuntQuarry(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int percent = HuntQuarryOf(i, t);
        if (percent <= 0) return damage;
        QuarryBlows++;
        return damage * (100 + percent) / 100;
    }
}
