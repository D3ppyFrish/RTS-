using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Acid blood (a <see cref="TechEffectType.AcidBlood"/> tech, <c>deep_acid_blood</c>; see "Acid blood" in
/// docs/rules.md): a fighting unit of a player who has it (not a worker, a machine, a cart or a ship, not an illusion, not
/// aboard a ship) that dies in a fight bursts. Every unit hostile to its owner within the effect's
/// <see cref="TechEffect.Radius"/> columns and <see cref="AcidBloodHeight"/> level of it, still standing, is splashed with
/// acid as a Corrosive spit shot splashes it: for the effect's <see cref="TechEffect.Ticks"/> every hit on it deals the
/// effect's <see cref="TechEffect.Percent"/> more (<see cref="Corroding"/>). A fresh splash starts the time again; two
/// acids do not add up, the stronger holds. So the front rank that dies on the enemy's spears leaves them raw for the
/// rank behind.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How many levels above or below a bursting unit its acid still splashes.</summary>
    public const int AcidBloodHeight = 1;

    private readonly List<int> _acidNear = new();

    /// <summary>Units of the hive's that burst splashing at least one enemy since the match began.</summary>
    public long AcidBursts { get; private set; }

    /// <summary>Enemy units splashed by a bursting unit since the match began (every splash counts).</summary>
    public long AcidBloodSplashes { get; private set; }

    /// <summary>
    /// The Acid blood unit d bursts with if it dies now (its owner's effect), or null if it bursts with nothing: a worker,
    /// a machine, a cart or a ship, an illusion, a wild monster, a unit aboard a ship, or a player without the tech.
    /// </summary>
    public TechEffect? AcidBloodOf(int d)
    {
        var u = U;
        if ((uint)d >= (uint)u.Count || u.Illusion[d] > 0 || u.Aboard[d] != 0) return null;
        int owner = u.Owner[d];
        if (owner >= Simulation.WildPlayer || _sim.Monsters.IsWild(d)) return null;
        var acid = _sim.Economy.AcidBlood(owner);
        if (acid == null) return null;
        var def = Def(d);
        if (def.Role == UnitRole.Worker || def.Machine || def.IsBoat || def.IsCart) return null;
        return acid;
    }

    /// <summary>Unit d has just died in a fight: it bursts, splashing the enemies round it (see the top of this file).</summary>
    private void BurstAcid(int d)
    {
        var acid = AcidBloodOf(d);
        if (acid == null) return;
        var u = U;
        Near(u.X[d], u.Y[d], u.Z[d], Fix64.FromInt(acid.Radius), AcidBloodHeight, u.Owner[d], allies: false, _acidNear);
        int splashed = 0;
        foreach (int t in _acidNear)
        {
            if (t == d || u.Hp[t] <= 0 || u.Aboard[t] != 0) continue;
            u.CorrodeMore[t] = u.Corroded[t] > 0 ? Math.Max(u.CorrodeMore[t], acid.Percent) : acid.Percent;
            u.Corroded[t] = Math.Max(u.Corroded[t], acid.Ticks);
            splashed++;
        }
        if (splashed == 0) return;
        AcidBursts++;
        AcidBloodSplashes += splashed;
    }
}
