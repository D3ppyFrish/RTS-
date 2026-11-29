using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Swarm frenzy (a <see cref="TechEffectType.Swarm"/> tech, <c>deep_swarm</c>): the hive fights as one.
/// Each tick, before anyone strikes, every swarming unit (see <see cref="Economy.EconomySystem.Swarms"/>) counts the
/// other swarming units of its owner within the effect's radius (and <see cref="SwarmHeight"/> levels) that are fit to
/// fight: alive, not broken and running, not aboard a ship or kept in a pen, not an illusion. Its blows, on units and
/// buildings alike, deal the effect's percent more for each, up to its most (see <see cref="AttackOf"/>). One alone, or
/// one whose swarm was cut down round it, strikes as it always did; a dozen packed in a breach strike much harder.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How many levels above or below a swarming unit the others it counts may stand.</summary>
    public const int SwarmHeight = 2;

    // Percent more each unit (by index) strikes this tick for the swarm round it; only kept while anyone swarms.
    private int[] _frenzy = Array.Empty<int>();
    private bool _anyFrenzy;
    private readonly List<int> _kin = new();

    /// <summary>Blows landed on units since the match began by units in a swarm frenzy.</summary>
    public long FrenziedBlows { get; private set; }

    /// <summary>Works out each swarming unit's frenzy for this tick (see the top of this file). After the grid is built.</summary>
    private void StepSwarm()
    {
        var u = U;
        if (_frenzy.Length < u.Capacity) _frenzy = new int[u.Capacity];
        if (_anyFrenzy) Array.Clear(_frenzy);
        _anyFrenzy = false;
        bool any = false;
        for (int p = 0; p < Simulation.WildPlayer && !any; p++) any = _sim.Economy.SwarmRule(p).Percent > 0;
        if (!any) return;
        for (int i = 0; i < u.Count; i++)
        {
            if (!Swarming(i)) continue;
            var (percent, most, radius) = _sim.Economy.SwarmRule(u.Owner[i]);
            Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(radius), SwarmHeight, u.Owner[i], allies: true, _kin);
            int kin = 0;
            foreach (int j in _kin)
                if (j != i && Swarming(j)) kin++;
            if (kin == 0) continue;
            _frenzy[i] = Math.Min(most, kin * percent);
            _anyFrenzy = true;
        }
    }

    /// <summary>True if unit i swarms and is fit to count in a swarm (see the top of this file).</summary>
    private bool Swarming(int i)
    {
        var u = U;
        return u.Hp[i] > 0 && u.Rout[i] == 0 && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.Illusion[i] == 0
            && u.Owner[i] < Simulation.WildPlayer && _sim.Economy.Swarms(u.Owner[i], Def(i));
    }

    /// <summary>
    /// Percent more unit i's blows deal this tick for the swarm round it (Swarm frenzy), 0 if it is in none. Worked out
    /// at the start of the tick, from where the units stood then.
    /// </summary>
    public int FrenzyOf(int i) => _anyFrenzy && (uint)i < (uint)_frenzy.Length && i < U.Count ? _frenzy[i] : 0;
}
