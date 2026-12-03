using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Ring dance (a <see cref="Content.TechEffectType.RingDance"/> tech, <c>fey_ring_dance</c>; see "Ring dance" in
/// docs/rules.md): a unit hostile to a player who has it (wild monsters too; not ships, and not units aboard one) that
/// stands within the effect's <see cref="Content.TechEffect.Radius"/> columns of the footprint of one of that player's
/// finished fairy rings, and within <see cref="DanceLevels"/> levels of it, is caught in the fey dance and walks at the
/// effect's <see cref="Content.TechEffect.Percent"/> of its pace (see <see cref="DanceOf"/>, used in
/// <c>UnitMovement.Steer</c>). Several rings do not add up: the slowest pace holds. It is worked out from where the unit
/// stands each tick, so there is nothing to keep from tick to tick; the dancing rings are gathered once a tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How many levels above or below a fairy ring a unit is still caught in its dance.</summary>
    public const int DanceLevels = 3;

    private long _danceTick = -1;
    private readonly List<Building> _dancing = new();

    /// <summary>The finished fairy rings whose owners have a Ring dance, gathered once a tick, in building order.</summary>
    private List<Building> DancingRings()
    {
        if (_danceTick == _sim.Tick) return _dancing;
        _danceTick = _sim.Tick;
        _dancing.Clear();
        foreach (var b in _sim.Buildings.All)
            if (IsFinishedRing(b) && _sim.Economy.RingDance(b.Owner) != null) _dancing.Add(b);
        return _dancing;
    }

    /// <summary>
    /// The percent of its pace unit i keeps now, caught in the dance of a rival's fairy ring (the slowest of the rings it
    /// stands by); 0 if it is caught in none.
    /// </summary>
    public int DanceOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Aboard[i] != 0) return 0;
        var rings = DancingRings();
        if (rings.Count == 0) return 0;
        if (Def(i).IsBoat) return 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
        int pace = 0;
        foreach (var b in rings)
        {
            if (!Hostile(b.Owner, u.Owner[i]) || Math.Abs(y - b.Y) > DanceLevels) continue;
            var dance = _sim.Economy.RingDance(b.Owner)!;
            int r = dance.Radius;
            if (x < b.X - r || x >= b.X + b.Def.SizeX + r || z < b.Z - r || z >= b.Z + b.Def.SizeZ + r) continue;
            if (pace == 0 || dance.Percent < pace) pace = dance.Percent;
        }
        return pace;
    }

    /// <summary>True if unit i is caught in a rival's ring dance now (see <see cref="DanceOf"/>).</summary>
    public bool Dancing(int i) => DanceOf(i) > 0;
}
