namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Mischief (a <see cref="Content.TechEffectType.Mischief"/> tech, <c>fey_mischief</c>; see "Mischief" in
/// docs/rules.md): a blow of a unit whose player has it for that unit's type (<see cref="Economy.EconomySystem.MischiefOf"/>,
/// the sprites) that lands on an enemy unit (not a splash, not stopped by a shield) fighting another unit, one whose
/// <see cref="UnitStore.Target"/> is a living unit other than the striker, deals the effect's
/// <see cref="Content.TechEffect.Percent"/> more (see <see cref="Mischief(int, int, int)"/>). Shots, blows on buildings,
/// blows on a unit fighting the striker itself or nobody, and illusions gain nothing. It is worked out from the struck
/// unit's target as the blow lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows landed on units since the match began that struck harder for the Fey's Mischief.</summary>
    public long Mischiefs { get; private set; }

    /// <summary>Percent more unit i's blow on unit t deals for its owner's Mischief: 0 if it gains nothing.</summary>
    public int MischiefOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || (uint)t >= (uint)u.Count || i == t) return 0;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Owner[t] == u.Owner[i] || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        var def = Def(i);
        if (def.IsRanged) return 0;
        int percent = _sim.Economy.MischiefOf(u.Owner[i], def);
        if (percent <= 0 || u.Target[t] == 0 || u.Target[t] == u.Id[i]) return 0;
        int other = u.IndexOf(u.Target[t]);
        return other >= 0 && other != i && u.Hp[other] > 0 ? percent : 0;
    }

    /// <summary>The damage of unit i's blow on unit t after its owner's Mischief (see the top of this file).</summary>
    private int Mischief(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int percent = MischiefOf(i, t);
        if (percent <= 0) return damage;
        Mischiefs++;
        return damage * (100 + percent) / 100;
    }
}
