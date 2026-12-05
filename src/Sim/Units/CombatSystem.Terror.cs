using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Terror from below (a <see cref="TechEffectType.Terror"/> tech, <c>deep_terror</c>; see "Terror from
/// below" in docs/rules.md): a unit of a player who has it that bursts up out of the ground (it had natural ground over
/// its head and now has not, as <see cref="StepBurst"/> finds; not an illusion, not aboard a ship) shakes every unit
/// hostile to its owner within the effect's <see cref="TechEffect.Radius"/> columns and <see cref="MoraleHeight"/>
/// levels of it: each loses the effect's <see cref="TechEffect.Amount"/> morale, landing with the tick's stings (see
/// <see cref="LandFear"/>, so a hero near them takes some of it out). However many of the hive come up at once, one unit
/// loses at most the effect's <see cref="TechEffect.Most"/> in one tick, so a wave of insects pouring out of a tunnel
/// does not break fresh troops on its own; a few deaths among them on top of it do. Monsters, heroes, machines and
/// ships are never frightened.
/// </summary>
public sealed partial class CombatSystem
{
    // Ids of the units that burst up out of the ground this tick (StepBurst), to frighten whom they come up among.
    private readonly List<int> _risen = new();
    private readonly List<int> _terrorNear = new();
    // The morale each unit is to lose to this tick's terror, and the most it can.
    private int[] _terror = Array.Empty<int>();
    private int[] _terrorMost = Array.Empty<int>();
    private readonly List<int> _terrified = new();

    /// <summary>Units of the hive's that came up out of the ground frightening at least one enemy since the match began.</summary>
    public long TerrorBursts { get; private set; }

    /// <summary>Enemy units that lost morale to the hive coming up out of the ground since the match began (once a tick each).</summary>
    public long Terrified { get; private set; }

    /// <summary>
    /// The Terror from below unit i frightens with if it bursts up out of the ground now (its owner's effect), or null:
    /// an illusion, a unit aboard a ship, a wild monster, or a player without the tech.
    /// </summary>
    public TechEffect? TerrorOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Illusion[i] > 0 || u.Aboard[i] != 0) return null;
        int owner = u.Owner[i];
        if (owner >= Simulation.WildPlayer || _sim.Monsters.IsWild(i)) return null;
        return _sim.Economy.Terror(owner);
    }

    /// <summary>
    /// The units that burst up out of the ground this tick frighten the enemies round them (see the top of this file).
    /// Called once the grid is built.
    /// </summary>
    private void StepTerror()
    {
        if (_risen.Count == 0) return;
        var u = U;
        if (_terror.Length < u.Capacity)
        {
            Array.Resize(ref _terror, u.Capacity);
            Array.Resize(ref _terrorMost, u.Capacity);
        }
        _terrified.Clear();
        foreach (int id in _risen)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0) continue;
            var terror = TerrorOf(i);
            if (terror == null) continue;
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(terror.Radius), MoraleHeight, u.Owner[i], allies: false, _terrorNear);
            bool any = false;
            foreach (int t in _terrorNear)
            {
                if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Illusion[t] > 0 || !Frightened(t)) continue;
                if (_terror[t] == 0) _terrified.Add(t);
                _terror[t] += terror.Amount;
                _terrorMost[t] = Math.Max(_terrorMost[t], terror.Most);
                any = true;
            }
            if (any) TerrorBursts++;
        }
        _risen.Clear();
        if (_terrified.Count == 0) return;
        if (_fear.Length < u.Capacity) Array.Resize(ref _fear, u.Capacity);
        foreach (int t in _terrified)
        {
            _fear[t] += Math.Min(_terror[t], _terrorMost[t]);
            _terror[t] = _terrorMost[t] = 0;
        }
        Terrified += _terrified.Count;
    }
}
