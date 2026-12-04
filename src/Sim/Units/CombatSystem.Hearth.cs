using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Settlers' Hearth and home (a <see cref="Content.TechEffectType.Hearth"/> tech, <c>settler_hearth</c>; see
/// "Hearth and home" in docs/rules.md): a unit of a player who has it, within the effect's
/// <see cref="Content.TechEffect.Radius"/> columns of one of their finished town halls or houses (<see cref="ByHearth"/>),
/// takes the effect's <see cref="Content.TechEffect.Percent"/> less from every hit that lands on it, blow, shot or splash,
/// after armour, shields, runes and bark (see <see cref="HearthOf"/>, used in <c>Wound</c>). Machines, carts and ships
/// gain nothing, nor do illusions, wild monsters or units aboard a ship. It is worked out from where the struck unit
/// stands as the hit lands, so a house burnt down takes it away and nothing is kept from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits on units since the match began that hearth and home turned some of (the Settlers' Hearth and home).</summary>
    public long HearthHits { get; private set; }

    /// <summary>Hit points hearth and home has turned since the match began (the Settlers' Hearth and home).</summary>
    public long HearthTurned { get; private set; }

    /// <summary>Percent less unit i takes from a hit now for its Hearth and home, 0 if it is not by a home or its side has none.</summary>
    public int HearthOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        if (_sim.Economy.Hearth(u.Owner[i]) is not { } hearth) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return ByHearth(u.Owner[i], u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hearth.Radius) ? hearth.Percent : 0;
    }

    /// <summary>True if unit i is fighting by its hearth now (see <see cref="HearthOf"/>).</summary>
    public bool AtHearth(int i) => HearthOf(i) > 0;

    /// <summary>True if one of the player's finished town halls or houses stands within radius columns of column (x, z).</summary>
    public bool ByHearth(int player, int x, int z, int radius)
    {
        foreach (var b in Buildings.All)
            if (b.Owner == player && b.Active && b.Def.Kind is BuildingKind.TownHall or BuildingKind.House && b.ColumnDistance(x, z) <= radius)
                return true;
        return false;
    }

    /// <summary>The damage of a hit on unit t after its owner's Hearth and home (see the top of this file); a hit always deals 1.</summary>
    private int Hearth(int t, int damage)
    {
        if (damage <= 1) return damage;
        int hearth = HearthOf(t);
        if (hearth <= 0) return damage;
        int left = System.Math.Max(1, damage * (100 - hearth) / 100);
        if (left < damage)
        {
            HearthHits++;
            HearthTurned += damage - left;
        }
        return left;
    }
}
