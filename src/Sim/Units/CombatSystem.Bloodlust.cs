using System;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Orcs' Bloodlust (a <see cref="TechEffectType.Bloodlust"/> tech, <c>orc_bloodlust</c>; see "Bloodlust" in
/// docs/rules.md): a unit of a player who has it that kills an enemy unit (by a blow, a shot, or bleeding out of a wound
/// it cut) moves the effect's <see cref="TechEffect.Percent"/> faster for the effect's <see cref="TechEffect.Ticks"/>
/// (see <see cref="BloodlustOf"/>, used in <c>UnitMovement.Steer</c>). Another kill starts the time again; kills do not
/// add up. Machines, carts, ships, illusions and units aboard a ship gain nothing, nor a killer that dies in the same
/// tick; an illusion or a wild monster (which an Orc beats and tames rather than kills) gives none.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Kills since the match began that sent their killer into a bloodlust.</summary>
    public long Bloodlusts { get; private set; }

    /// <summary>True if unit killer, of a player with Bloodlust, would fly into one for killing unit d (see the top of this file).</summary>
    private bool LustsFor(int d, int killer, out TechEffect? effect)
    {
        effect = null;
        var u = U;
        if ((uint)killer >= (uint)u.Count || (uint)d >= (uint)u.Count || killer == d) return false;
        int owner = u.Owner[killer];
        if (owner >= Simulation.WildPlayer || owner == u.Owner[d] || u.Hp[killer] <= 0) return false;
        if (u.Illusion[killer] > 0 || u.Illusion[d] > 0 || u.Aboard[killer] != 0 || _sim.Monsters.IsWild(d)) return false;
        effect = _sim.Economy.Bloodlust(owner);
        if (effect == null) return false;
        var def = Def(killer);
        return !def.Machine && !def.IsBoat && !def.IsCart;
    }

    /// <summary>Unit killer has just killed unit d: it flies into a bloodlust (see the top of this file).</summary>
    private void Lust(int d, int killer)
    {
        if (!LustsFor(d, killer, out var e)) return;
        var u = U;
        u.LustPace[killer] = u.Lusting[killer] > 0 ? Math.Max(u.LustPace[killer], e!.Percent) : e!.Percent;
        u.Lusting[killer] = Math.Max(u.Lusting[killer], e.Ticks);
        Bloodlusts++;
    }

    /// <summary>Bloodlust cools: each tick one less, and once it runs out the unit moves as ever.</summary>
    private void StepBloodlust()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Lusting[i] <= 0) continue;
            if (--u.Lusting[i] == 0) u.LustPace[i] = 0;
        }
    }

    /// <summary>Percent faster unit i moves now for its Bloodlust, 0 if it has none.</summary>
    public int BloodlustOf(int i) => (uint)i < (uint)U.Count && U.Lusting[i] > 0 && U.Hp[i] > 0 ? U.LustPace[i] : 0;

    /// <summary>Ticks left of unit i's Bloodlust, 0 if none.</summary>
    public int BloodlustLeft(int i) => (uint)i < (uint)U.Count ? U.Lusting[i] : 0;
}
