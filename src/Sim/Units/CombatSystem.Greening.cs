using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// The wood answers the Elves' Wildwood queen (<see cref="UnitDef.Greening"/>; see "The wildwood queen" in docs/rules.md):
/// at each of her looks, every <see cref="GreeningDef.EveryTicks"/>, if she has stood still since the last one (the same
/// spot, kept in <see cref="UnitStore.RootX"/> and <see cref="UnitStore.RootZ"/> as a treant keeps where it took root)
/// on open ground, out of the water and not aboard, and fewer than <see cref="GreeningDef.Most"/> trees stand within
/// <see cref="GreeningDef.Radius"/> columns of her, a full-grown tree springs up on the nearest tree square there with
/// room for one (<see cref="SpellSystem.GrowTreeAt"/>: no building, unit, water or anything else in the way), at least
/// <see cref="GreeningClear"/> columns off so she is never hemmed in. Her people then stand in a wood, with all that their forest techs give them there; workers can fell the trees as
/// any others.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Most levels up or down from the queen's feet that a tree square's ground may lie for a tree to spring up there.</summary>
    private const int GreeningHeight = 3;

    /// <summary>Fewest columns from the queen to a tree square's middle for a tree to spring up there, so she and those by her are never hemmed in.</summary>
    private const int GreeningClear = 3;

    /// <summary>Trees that have sprung up round a standing Wildwood queen since the match began.</summary>
    public int TreesGreened { get; private set; }

    // Tree squares round a queen, nearest first: (distance squared, tie-break hash, x, z). Refilled at each look.
    private readonly List<(long D, uint H, int X, int Z)> _greenSquares = new();

    /// <summary>
    /// True if unit i is a hero the wood answers (<see cref="UnitDef.Greening"/>) and has stood still since its last look,
    /// so trees spring up round it (the unit panel says so).
    /// </summary>
    public bool Greening(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && Def(i).Greening != null && u.Hp[i] > 0 && u.X[i] == u.RootX[i] && u.Z[i] == u.RootZ[i]
            && u.Aboard[i] == 0 && !u.Subdued[i];
    }

    /// <summary>Each Wildwood queen due a look this tick looks (see the top of this file).</summary>
    private void Greenings()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (Def(i).Greening is not { } g || u.Hp[i] <= 0 || (_sim.Tick + u.Id[i]) % g.EveryTicks != 0) continue;
            bool still = Greening(i);
            u.RootX[i] = u.X[i];
            u.RootZ[i] = u.Z[i];
            if (still) Green(i, g);
        }
    }

    /// <summary>A tree springs up round standing queen i, if fewer than the most stand round her and a square has room.</summary>
    private void Green(int i, GreeningDef g)
    {
        var u = U;
        var w = _sim.World;
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt();
        if (!w.InBounds(x, y, z) || Walk.GroundLevel(w, x, z) != y || InWater(i)) return;
        int s = System.Math.Clamp(w.TreeScale, 1, Trees.MaxScale), r = g.Radius;
        long r2 = (long)r * r;
        int trees = 0;
        _greenSquares.Clear();
        for (int sz = Trees.Footprint(w, System.Math.Max(0, z - r), 0).X0; sz <= z + r; sz += s)
        for (int sx = Trees.Footprint(w, System.Math.Max(0, x - r), 0).X0; sx <= x + r; sx += s)
        {
            // Measured from her column to the middle of the square.
            long dx = 2L * sx + s - 1 - 2L * x, dz = 2L * sz + s - 1 - 2L * z;
            long d = dx * dx + dz * dz; // four times the distance squared
            if (d > 4 * r2 || !w.InBounds(sx, 1, sz)) continue;
            bool trunk = false;
            for (int dy = -GreeningHeight; dy <= GreeningHeight + 1 && !trunk; dy++)
                trunk = BlockInfo.IsTrunk(w.Get(sx, y + dy, sz));
            if (trunk)
            {
                if (++trees >= g.Most) return;
                continue;
            }
            if (d < 4L * GreeningClear * GreeningClear) continue; // never on her square, nor hemming her in
            if (System.Math.Abs(Walk.GroundLevel(w, sx, sz) - y) > GreeningHeight) continue;
            _greenSquares.Add((d, DeterministicRandom.Hash(sx, sz, _sim.Seed + 36), sx, sz));
        }
        _greenSquares.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.H != b.H ? a.H.CompareTo(b.H) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        foreach (var (_, _, sx, sz) in _greenSquares)
            if (_sim.Spells.GrowTreeAt(sx, sz))
            {
                TreesGreened++;
                return;
            }
    }
}
