using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Gnawing jaws (a <see cref="Content.TechEffectType.Gnaw"/> tech, <c>deep_jaws</c>; see "Gnawing jaws" in
/// docs/rules.md): a blow struck close up by a unit of a player who has it at a building hostile to them lands the effect's
/// <see cref="Content.TechEffect.Percent"/> harder (see <see cref="Gnaw"/>, used in <c>Hit</c> after the blow's damage on
/// the building is worked out, before a curse or deep-hewn stone). Shots, blasts, machines, carts and ships gain nothing,
/// nor do wild monsters or illusions (whose blows come to nothing). Worked out as each blow lands, so there is nothing to
/// keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows on buildings since the match began that gnawing jaws made harder (the Deepfolk's Gnawing jaws).</summary>
    public long GnawedHits { get; private set; }

    /// <summary>Damage gnawing jaws have added to blows on buildings since the match began (the Deepfolk's Gnawing jaws).</summary>
    public long GnawedMore { get; private set; }

    /// <summary>Percent harder unit i's blows at building b land for its side's Gnawing jaws, 0 if they gain nothing.</summary>
    public int GnawOf(int i, Building b)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        if (!Hostile(u.Owner[i], b.Owner)) return 0;
        int percent = _sim.Economy.GnawPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (def.IsRanged || def.Blast || def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return percent;
    }

    /// <summary>The damage of unit i's blow at building b after its side's Gnawing jaws.</summary>
    private int Gnaw(int i, Building b, int damage)
    {
        int percent = GnawOf(i, b);
        if (percent <= 0) return damage;
        int more = damage * percent / 100;
        if (more <= 0) return damage;
        GnawedHits++;
        GnawedMore += more;
        return damage + more;
    }
}
