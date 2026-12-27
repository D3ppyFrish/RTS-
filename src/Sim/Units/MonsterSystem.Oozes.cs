using System;
using System.Collections.Generic;
using System.Linq;

namespace Rts.Sim.Units;

/// <summary>
/// The oozes' pools (a lair whose monster is an ooze, <see cref="UnitDef.Ooze"/>: the great oozes of the swamps; how they
/// split, swallow and burn is in <c>CombatSystem.Oozes.cs</c>). A pool raids as the gnolls' war camps do
/// (<c>MonsterSystem.Raids.cs</c>), creeping slowly at the nearest storage and eating through whatever stands in the way.
/// It is placed last of all (<see cref="PlaceOozes"/>), so every other lair is where it was before oozes came, and only
/// marked then: the pool wells up in its swamp a raid's wait before its first raid (<see cref="ComingPools"/>), its great
/// oozes crawling out of it, so until then nothing of it is in the world to change how a match plays. The pieces
/// of an ooze that splits join its pool's pack, and its raid if it was on one (<see cref="Split"/>).
/// </summary>
public sealed partial class MonsterSystem
{
    // The pools marked at match setup that are not in the world yet: the wild monster (its index in ContentDb.WildMonsters),
    // the pool's column and the tick it wells up.
    private readonly List<(int Monster, int X, int Z, long At)> _pools = new();

    /// <summary>The ooze pools marked at match setup that are not in the world yet: (x, z) the pool's column and the tick it wells up.</summary>
    public IEnumerable<(int X, int Z, long At)> ComingPools => _pools.Select(p => (p.X, p.Z, p.At));

    // The pools whose tick has come well up with their pack (unless someone has built by one since: then it never comes).
    private void WellUp(long tick)
    {
        for (int n = 0; n < _pools.Count; n++)
        {
            var (k, x, z, at) = _pools[n];
            if (tick < at) continue;
            _pools.RemoveAt(n--);
            if (!BuiltBy(x, z)) Place(_sim.Content.WildMonsters[k], x, z);
        }
    }

    private void HashPools(Action<long> mix)
    {
        if (_pools.Count == 0) return;
        mix(_pools.Count);
        foreach (var (k, x, z, at) in _pools) { mix(k); mix(x); mix(z); mix(at); }
    }

    /// <summary>
    /// The ooze <paramref name="ooze"/> (an id, just dead) split into <paramref name="pieces"/> (ids): they join the pack of
    /// its lair, and the raid it was on.
    /// </summary>
    internal void Split(int ooze, List<int> pieces)
    {
        foreach (var lair in _lairs)
        {
            if (!lair.PackIds.Contains(ooze)) continue;
            lair.PackIds.AddRange(pieces);
            if (lair.RaiderIds.Contains(ooze)) lair.RaiderIds.AddRange(pieces);
            return;
        }
    }
}
