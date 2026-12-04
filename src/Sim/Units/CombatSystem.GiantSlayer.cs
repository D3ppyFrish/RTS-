namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Giant-slayers (a <see cref="Content.TechEffectType.GiantSlayer"/> tech, <c>dwarf_giant_slayers</c>; see
/// "Giant-slayers" in docs/rules.md): a blow or shot (not a splash, not stopped by a shield) of a unit whose player has it,
/// landing on an enemy unit whose kind has the effect's <see cref="Content.TechEffect.Amount"/> or more hit points
/// (<see cref="UnitDef.MaxHp"/>), deals the effect's <see cref="Content.TechEffect.Percent"/> more (see
/// <see cref="GiantSlayer(int, int, int)"/>). Machines and ships are not giants and strike as ever; illusions and wild
/// monsters gain nothing; blows on buildings are as ever. It is worked out from the two units' kinds as the hit lands,
/// so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits landed on big enemies since the match began that struck harder for the Dwarves' Giant-slayers.</summary>
    public long GiantSlayerHits { get; private set; }

    /// <summary>Percent more unit i's hits on big enemy units deal for its owner's Giant-slayers: 0 if it gains nothing.</summary>
    public int GiantSlayerOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return 0;
        if (_sim.Economy.GiantSlayer(u.Owner[i]) is not { } slayer) return 0;
        var def = Def(i);
        return def.Machine || def.IsBoat ? 0 : slayer.Percent;
    }

    /// <summary>True if unit t counts as a giant to the player's Giant-slayers (a big enough kind, not a machine or ship).</summary>
    public bool IsGiantTo(int player, int t)
    {
        var u = U;
        if ((uint)t >= (uint)u.Count || u.Hp[t] <= 0 || u.Owner[t] == player || u.Illusion[t] > 0) return false;
        if (_sim.Economy.GiantSlayer(player) is not { } slayer) return false;
        var def = Def(t);
        return !def.Machine && !def.IsBoat && def.MaxHp >= slayer.Amount;
    }

    /// <summary>Percent more unit i's hit on unit t deals now for Giant-slayers: t is an enemy big enough to be a giant.</summary>
    public int GiantSlayerOf(int i, int t)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count) return 0;
        int percent = GiantSlayerOf(i);
        return percent > 0 && IsGiantTo(u.Owner[i], t) ? percent : 0;
    }

    /// <summary>The damage of unit i's hit on unit t after its owner's Giant-slayers (see the top of this file).</summary>
    private int GiantSlayer(int i, int t, int damage)
    {
        if (damage <= 0) return damage;
        int percent = GiantSlayerOf(i, t);
        if (percent <= 0) return damage;
        GiantSlayerHits++;
        return damage * (100 + percent) / 100;
    }
}
