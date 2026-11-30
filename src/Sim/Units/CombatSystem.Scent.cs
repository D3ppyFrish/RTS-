using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Blood in the water (a <see cref="Content.TechEffectType.BloodScent"/> tech, <c>reptile_blood_scent</c>;
/// see "Blood in the water" in docs/rules.md): an enemy unit that is bleeding (any bleeding wound,
/// <see cref="UnitStore.Bleeding"/>), within the effect's radius of a unit of the player's standing with its feet in the
/// water (<see cref="InWater"/>, not aboard a ship), is scented by the player. They see it through the fog of war, lying
/// hidden or not (<see cref="VisionSystem.SeesUnit"/>), and their units lying in wait in the water go after it as far as
/// they can see instead of only once it comes close (<see cref="Nearest"/>). Worked out once a tick, after the grid is
/// built, into a sorted list, so it is the same on every machine.
/// </summary>
public sealed partial class CombatSystem
{
    // Who scents whom this tick: unit id * 8 + player, ascending.
    private readonly List<long> _scented = new();

    /// <summary>Enemy units scented bleeding by a player since the match began (one count for each unit and player, each time it starts).</summary>
    public long Scentings { get; private set; }

    /// <summary>True if the player scents unit i, a bleeding enemy near their units in the water, this tick.</summary>
    public bool Scents(int player, int i)
    {
        if (_scented.Count == 0 || (uint)i >= (uint)U.Count || (uint)player >= Simulation.WildPlayer) return false;
        return _scented.BinarySearch((long)U.Id[i] * 8 + player) >= 0;
    }

    /// <summary>True if any player scents unit i this tick (the game shows its trail of blood).</summary>
    public bool Scented(int i)
    {
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (Scents(p, i)) return true;
        return false;
    }

    private readonly List<long> _scentWas = new();

    /// <summary>Each tick, once the grid is built: works out which bleeding enemies each player with the tech scents.</summary>
    private void StepScent()
    {
        _scentWas.Clear();
        _scentWas.AddRange(_scented);
        _scented.Clear();
        var u = U;
        int players = Math.Min(_players, Simulation.WildPlayer);
        Span<int> radius = stackalloc int[Simulation.WildPlayer];
        bool any = false;
        for (int p = 0; p < players; p++)
        {
            radius[p] = _sim.Economy.ScentRadius(p);
            any |= radius[p] > 0;
        }
        if (!any || _cellsX == 0) return;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Bleeding[j] == 0 || u.Hp[j] <= 0 || u.Aboard[j] != 0) continue;
            for (int p = 0; p < players; p++)
            {
                if (radius[p] <= 0 || u.Owner[j] == p || !Hostile(p, u.Owner[j])) continue;
                if (!NearWater(p, u.X[j], u.Z[j], Fix64.FromInt(radius[p]))) continue;
                long key = (long)u.Id[j] * 8 + p;
                _scented.Add(key);
                if (_scentWas.BinarySearch(key) < 0) Scentings++;
            }
        }
        _scented.Sort();
    }

    /// <summary>True if a unit of the player's stands with its feet in the water within <paramref name="r"/> columns of (x, z).</summary>
    private bool NearWater(int player, Fix64 x, Fix64 z, Fix64 r)
    {
        var u = U;
        Fix64 r2 = r * r;
        Cells(x, z, r, out int x0, out int z0, out int x1, out int z1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            for (int k = _head[(cz * _cellsX + cx) * _players + player]; k >= 0; k = _next[k])
            {
                if (k >= u.Count || u.Owner[k] != player || u.Aboard[k] != 0 || u.Hp[k] <= 0) continue;
                Fix64 dx = u.X[k] - x, dz = u.Z[k] - z;
                if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r || dx * dx + dz * dz > r2) continue;
                if (InWater(k)) return true;
            }
        return false;
    }

    private void HashScent(Action<long> mix)
    {
        mix(_scented.Count);
        foreach (long k in _scented) mix(k);
        mix(Scentings);
    }
}
