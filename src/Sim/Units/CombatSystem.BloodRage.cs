namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Blood rage (a <see cref="Content.TechEffectType.BloodRage"/> tech, <c>orc_blood_rage</c>; see "Blood rage"
/// in docs/rules.md): a unit of a player who has it, at or below the effect's percent of its hit points
/// (<see cref="Content.TechEffect.Amount"/>), flies into a rage and its blows and shots, on units and buildings alike,
/// deal the effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="AttackOf"/>). Healed above that line it
/// calms down. Machines and ships do not rage, nor do illusions or wild monsters. It is worked out from the unit's hit
/// points as they stand when it strikes, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows and shots landed on units since the match began by units in a blood rage.</summary>
    public long RagingBlows { get; private set; }

    /// <summary>Percent more unit i's blows deal now for its blood rage, 0 if it is not raging.</summary>
    public int RageOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        if (_sim.Economy.BloodRage(u.Owner[i]) is not { } rage) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat) return 0;
        return u.Hp[i] * 100 <= _sim.MaxHpOf(i) * rage.Amount ? rage.Percent : 0;
    }

    /// <summary>True if unit i is in a blood rage now (see <see cref="RageOf"/>).</summary>
    public bool Raging(int i) => RageOf(i) > 0;
}
