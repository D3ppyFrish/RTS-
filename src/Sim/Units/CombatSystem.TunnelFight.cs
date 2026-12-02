using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Tunnel fighters (a <see cref="Content.TechEffectType.TunnelFight"/> tech, <c>dwarf_tunnel_fighters</c>;
/// see "Tunnel fighters" in docs/rules.md): a blow or shot (not a splash, not stopped by a shield) of a unit whose player
/// has it, standing underground (<see cref="FightsUnderground"/>: rock, earth or stonework over its head, not a tree), that lands on an enemy
/// unit deals the effect's <see cref="Content.TechEffect.Percent"/> more (see <see cref="TunnelFight(int, int, int)"/>).
/// Machines, carts, ships, units aboard and illusions gain nothing, nor do blows on buildings. Only where the striker
/// stands counts: a crossbowman in a tunnel mouth shooting out into the open gains it, one on the surface shooting down
/// into a pit does not. It is worked out from where the striker stands as the hit lands, so there is nothing to keep
/// from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Hits landed on units since the match began that struck harder for the Dwarves' Tunnel fighters.</summary>
    public long TunnelHits { get; private set; }

    /// <summary>Percent more unit i's hits on enemy units deal now for its owner's Tunnel fighters: 0 if it gains nothing.</summary>
    public int TunnelFightOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer) return 0;
        if (u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        int percent = _sim.Economy.TunnelFightPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return FightsUnderground(i) ? percent : 0;
    }

    /// <summary>True if unit i stands underground for Tunnel fighters: a solid block over its head that is not part of a tree.</summary>
    public bool FightsUnderground(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count) return false;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        var w = _sim.World;
        if (!w.InBounds(x, 0, z)) return false;
        // Over its head (it stands two blocks tall): rock, earth or stonework, not the leaves or trunk of a tree.
        for (int y = Math.Max(0, u.Y[i] + 2); y < w.SizeY; y++)
        {
            var b = w.Get(x, y, z);
            if (BlockInfo.IsSolid(b) && !BlockInfo.IsLeaves(b) && !BlockInfo.IsTrunk(b) && !BlockInfo.IsDuskTree(b)) return true;
        }
        return false;
    }

    /// <summary>The damage of unit i's hit on unit t after its owner's Tunnel fighters (see the top of this file).</summary>
    private int TunnelFight(int i, int t, int damage)
    {
        if (damage <= 0 || (uint)t >= (uint)U.Count || U.Owner[t] == U.Owner[i]) return damage;
        int percent = TunnelFightOf(i);
        if (percent <= 0) return damage;
        TunnelHits++;
        return damage * (100 + percent) / 100;
    }
}
