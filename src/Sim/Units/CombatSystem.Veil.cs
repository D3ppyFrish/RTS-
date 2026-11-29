using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Forest veil (see "The Elves" in docs/rules.md): once a player has a <see cref="TechEffectType.Veil"/> tech,
/// a unit of theirs standing still (<see cref="StandsStill"/>) within the effect's radius of a tree trunk is hidden, as
/// Clan Kage's shinobi are (<see cref="Veiled"/>, through <see cref="Lurking"/> and <see cref="Hiding"/>). It goes after the
/// enemies it sees as any soldier does, and shows once it fights or moves; so elf archers left among the trees by a road
/// are seen only when they loose.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How many blocks up from its feet a tree trunk hides a unit standing by it.</summary>
    private const int VeilHeight = 3;

    /// <summary>
    /// True if unit i is veiled: its owner has Forest veil, and it stands still within the veil's radius of a tree trunk
    /// (a trunk block in a column that near, from its feet up to <see cref="VeilHeight"/> blocks). Siege machines and boats
    /// are never veiled. The rest (nothing to fight, not running, not aboard) is checked by <see cref="Lurking"/>.
    /// </summary>
    private bool Veiled(int i, UnitDef def)
    {
        var u = U;
        int r = _sim.Economy.VeilRadius(u.Owner[i]);
        if (r == 0 || def.Machine || def.Role == UnitRole.Boat || !StandsStill(i)) return false;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        // Asked for every enemy that looks this way: worked out once a tick for each unit where it stands.
        if (_veilIds.Length < u.Count)
        {
            System.Array.Resize(ref _veilIds, u.Count * 2);
            System.Array.Resize(ref _veilTicks, u.Count * 2);
            System.Array.Resize(ref _veilAt, u.Count * 2);
            System.Array.Resize(ref _veiled, u.Count * 2);
        }
        long at = ((long)x << 32) ^ ((long)u.Y[i] << 20) ^ (uint)z;
        if (_veilIds[i] == u.Id[i] && _veilTicks[i] == _sim.Tick && _veilAt[i] == at) return _veiled[i];
        bool v = ByTrunk(x, u.Y[i], z, r);
        _veilIds[i] = u.Id[i];
        _veilTicks[i] = _sim.Tick;
        _veilAt[i] = at;
        _veiled[i] = v;
        return v;
    }

    // Veiled worked out for unit index i at tick _veilTicks[i], for the unit _veilIds[i] standing at _veilAt[i]: the trees
    // round a unit are looked at once a tick. Every player's simulation fills it the same way, so it is not in the state hash.
    private int[] _veilIds = System.Array.Empty<int>();
    private long[] _veilTicks = System.Array.Empty<long>();
    private long[] _veilAt = System.Array.Empty<long>();
    private bool[] _veiled = System.Array.Empty<bool>();

    /// <summary>True if a tree trunk block stands within r columns of (x, z), from height y up to <see cref="VeilHeight"/> blocks.</summary>
    public bool ByTrunk(int x, int y, int z, int r)
    {
        var w = _sim.World;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        for (int dy = 0; dy < VeilHeight; dy++)
            if (BlockInfo.IsTrunk(w.Get(x + dx, y + dy, z + dz))) return true;
        return false;
    }
}
