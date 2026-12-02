using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The Settlers' Camp followers (a <see cref="Content.TechEffectType.CampFollowers"/> tech, <c>settler_camp</c>; see
/// "Camp followers" in docs/rules.md): the cooks, washerwomen and surgeons who follow the carts. A unit whose player has
/// it, standing within the tech's radius in columns (and <see cref="MoraleHeight"/> levels) of one of that player's
/// living carts, counts as at home (<see cref="AtHome"/>): out of the fight it heals at the home rate and its wounds are
/// bound. Pack ponies, which run and never stop, carry no camp. Where the carts stand is gathered with the homes, once
/// each time the homes are looked at, in unit order.
/// </summary>
public sealed partial class CombatSystem
{
    // Where the camps stand: each living cart of a player with Camp followers, gathered with the homes.
    private readonly List<(int Owner, Fix64 X, int Y, Fix64 Z, int Radius)> _camps = new();

    /// <summary>Gathers where the players' carts stand, for those with Camp followers (from <see cref="AtHome"/>).</summary>
    private void GatherCamps()
    {
        _camps.Clear();
        bool any = false;
        for (int p = 0; p < _sim.Economy.PlayerCount && !any; p++) any = _sim.Economy.CampRadius(p) > 0;
        if (!any) return;
        var u = U;
        for (int c = 0; c < u.Count; c++)
        {
            if (u.Hp[c] <= 0 || !Def(c).IsCart) continue;
            int radius = _sim.Economy.CampRadius(u.Owner[c]);
            if (radius > 0) _camps.Add((u.Owner[c], u.X[c], u.Y[c], u.Z[c], radius));
        }
    }

    /// <summary>
    /// True if unit i stands in one of its owner's camps: within their Camp followers radius in columns (and
    /// <see cref="MoraleHeight"/> levels) of one of their living carts. A cart is in its own camp.
    /// </summary>
    public bool InCamp(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || _sim.Economy.CampRadius(u.Owner[i]) == 0) return false;
        _homesFound = false; // carts and buildings may have moved since the last look
        AtHome(i); // gathers the camps with the homes
        return InCampGathered(i);
    }

    private bool InCampGathered(int i)
    {
        var u = U;
        int owner = u.Owner[i];
        foreach (var c in _camps)
        {
            if (c.Owner != owner || Math.Abs(u.Y[i] - c.Y) > MoraleHeight) continue;
            Fix64 range = Fix64.FromInt(c.Radius), dx = u.X[i] - c.X, dz = u.Z[i] - c.Z;
            if (Fix64.Abs(dx) > range || Fix64.Abs(dz) > range) continue;
            if (dx * dx + dz * dz <= range * range) return true;
        }
        return false;
    }
}
