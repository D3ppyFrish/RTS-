using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Avenge the fallen (a <see cref="TechEffectType.Vengeance"/> tech, <c>dwarf_vengeance</c>; see "Avenge the
/// fallen" in docs/rules.md): when a unit of a player who has it falls (see <see cref="IsKin"/>: not a machine, a cart or
/// a ship, not an illusion, not aboard), every unit of theirs still standing within the effect's
/// <see cref="TechEffect.Radius"/> columns (and <see cref="MoraleHeight"/> levels) of where it fell, and also kin, swears
/// vengeance: for the effect's <see cref="TechEffect.Ticks"/> it strikes the effect's <see cref="TechEffect.Percent"/>
/// harder, blows and shots, on units and buildings alike (see <see cref="AttackOf"/>). Another death starts the time
/// again; two deaths do not add up. Allies' units do not swear it, and a player without the tech gains nothing.
/// </summary>
public sealed partial class CombatSystem
{
    private readonly List<int> _vengeanceNear = new();

    /// <summary>Times a unit swore vengeance for one of its kin falling near it since the match began (each unit each death counts).</summary>
    public long Avengings { get; private set; }

    /// <summary>Blows and shots landed on units since the match began by units striking harder for Avenge the fallen.</summary>
    public long VengefulBlows { get; private set; }

    /// <summary>True if unit i is kin for Avenge the fallen: a unit of a player (not wild) that is no machine, cart or ship, no illusion and not aboard.</summary>
    private bool IsKin(int i)
    {
        var u = U;
        if (u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat && !def.IsCart;
    }

    /// <summary>Unit d has just fallen: its kin round it swear vengeance (see the top of this file).</summary>
    private void Avenge(int d)
    {
        var u = U;
        if (!IsKin(d)) return;
        var e = _sim.Economy.Vengeance(u.Owner[d]);
        if (e == null) return;
        int owner = u.Owner[d];
        Near(u.X[d], u.Y[d], u.Z[d], Fix64.FromInt(e.Radius), MoraleHeight, owner, allies: true, _vengeanceNear);
        foreach (int j in _vengeanceNear)
        {
            if (j == d || u.Hp[j] <= 0 || u.Owner[j] != owner || !IsKin(j)) continue;
            u.AvengeMore[j] = u.Avenging[j] > 0 ? Math.Max(u.AvengeMore[j], e.Percent) : e.Percent;
            u.Avenging[j] = Math.Max(u.Avenging[j], e.Ticks);
            Avengings++;
        }
    }

    /// <summary>Vengeance cools: each tick one less, and once it runs out the unit strikes as ever.</summary>
    private void StepVengeance()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Avenging[i] <= 0) continue;
            if (--u.Avenging[i] == 0) u.AvengeMore[i] = 0;
        }
    }

    /// <summary>Percent harder unit i strikes now for Avenge the fallen, 0 if it has nobody to avenge.</summary>
    public int VengeanceOf(int i) => (uint)i < (uint)U.Count && U.Avenging[i] > 0 ? U.AvengeMore[i] : 0;

    /// <summary>Seconds' worth of ticks unit i still has to avenge its fallen kin, 0 if none.</summary>
    public int VengeanceLeft(int i) => (uint)i < (uint)U.Count ? U.Avenging[i] : 0;
}
