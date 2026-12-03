namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Barkskin (a <see cref="Content.TechEffectType.Barkskin"/> tech, <c>elf_barkskin</c>; see "Barkskin" in
/// docs/rules.md): a unit of a player who has it, within the effect's <see cref="Content.TechEffect.Radius"/> columns of a
/// tree trunk (<see cref="ByTrunk"/>), takes the effect's <see cref="Content.TechEffect.Percent"/> less from every hit
/// that lands on it, blow, shot or splash, after armour, shields and runes (see <see cref="BarkskinOf"/>, used in
/// <c>Wound</c>). Machines, carts and ships grow no bark, nor do illusions, wild monsters or units aboard a ship. It is
/// worked out from where the struck unit stands as the hit lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits on units since the match began that bark turned some of (the Elves' Barkskin).</summary>
    public long BarkHits { get; private set; }

    /// <summary>Hit points bark has turned since the match began (the Elves' Barkskin).</summary>
    public long BarkTurned { get; private set; }

    /// <summary>Percent less unit i takes from a hit now for its Barkskin, 0 if it is not by the trees or its side has none.</summary>
    public int BarkskinOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        if (_sim.Economy.Barkskin(u.Owner[i]) is not { } bark) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return ByTrunk(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), bark.Radius) ? bark.Percent : 0;
    }

    /// <summary>True if unit i is shielded by its bark now (see <see cref="BarkskinOf"/>).</summary>
    public bool Barked(int i) => BarkskinOf(i) > 0;

    /// <summary>The damage of a hit on unit t after its owner's Barkskin (see the top of this file); a hit always deals 1.</summary>
    private int Barkskin(int t, int damage)
    {
        if (damage <= 1) return damage;
        int bark = BarkskinOf(t);
        if (bark <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - bark) / 100);
        if (left < damage)
        {
            BarkHits++;
            BarkTurned += damage - left;
        }
        return left;
    }
}
