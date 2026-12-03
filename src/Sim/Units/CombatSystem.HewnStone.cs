namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Deep-hewn stone (a <see cref="Content.TechEffectType.HewnStone"/> tech, <c>dwarf_hewn_stone</c>; see
/// "Deep-hewn stone" in docs/rules.md): every hit on a building of a player who has it (blow, shot, blast, a felled tree,
/// fire or lightning, finished or still being built) deals the effect's <see cref="Content.TechEffect.Percent"/> less,
/// after a curse (see <see cref="HewnStone"/>, used in <c>HitBuildingFrom</c>). A hit always deals at least 1, so a
/// building cannot be made to stand for ever. Worked out as each hit lands, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits on buildings since the match began that deep-hewn stone turned some of (the Dwarves' Deep-hewn stone).</summary>
    public long StoneHits { get; private set; }

    /// <summary>Damage deep-hewn stone has turned since the match began (the Dwarves' Deep-hewn stone).</summary>
    public long StoneTurned { get; private set; }

    /// <summary>Percent less a hit on building b deals for its owner's Deep-hewn stone, 0 if they have none.</summary>
    public int HewnStoneOf(Economy.Building b) =>
        b.Owner >= 0 && b.Owner < Simulation.WildPlayer ? _sim.Economy.HewnStonePercent(b.Owner) : 0;

    /// <summary>The damage of a hit on building b after its owner's Deep-hewn stone (see the top of this file); at least 1.</summary>
    private int HewnStone(Economy.Building b, int damage)
    {
        if (damage <= 1) return damage;
        int stone = HewnStoneOf(b);
        if (stone <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - stone) / 100);
        if (left < damage)
        {
            StoneHits++;
            StoneTurned += damage - left;
        }
        return left;
    }
}
