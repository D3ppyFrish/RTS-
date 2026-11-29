using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Dwarves' Shoulder to shoulder (see "The Dwarves" in docs/rules.md): once a player has a
/// <see cref="TechEffectType.Stubborn"/> tech, a unit of theirs whose morale falls to <see cref="BreakMorale"/> does not
/// rout while at least the effect's <see cref="TechEffect.Amount"/> others of theirs stand within its
/// <see cref="TechEffect.Radius"/> columns (and <see cref="MoraleHeight"/> levels): kin that are not running themselves,
/// not aboard a ship, and no siege machine or boat. Its morale still falls, so once the line round it is cut down below
/// that it breaks at once, with whoever else is left.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>
    /// True if unit i holds firm: its owner has Shoulder to shoulder and enough of its kin stand by it now (see the note
    /// above). Asked for a unit about to break, once the tick's dead are gone and the grid is built anew.
    /// </summary>
    public bool HoldsFirm(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Owner[i] >= Simulation.WildPlayer || u.Aboard[i] != 0) return false;
        var e = _sim.Economy.Stubborn(u.Owner[i]);
        if (e == null || _cellsX == 0) return false;
        return Kin(i, Fix64.FromInt(e.Radius)) >= e.Amount;
    }

    /// <summary>
    /// How many of unit i's own side's units stand within <paramref name="radius"/> blocks and <see cref="MoraleHeight"/>
    /// levels of it, i itself not counted, nor units running, aboard a ship, siege machines or boats.
    /// </summary>
    private int Kin(int i, Fix64 radius)
    {
        var u = U;
        int owner = u.Owner[i], n = 0;
        if (owner >= _players) return 0;
        Fix64 x = u.X[i], z = u.Z[i], r2 = radius * radius;
        Cells(x, z, radius, out int x0, out int z0, out int x1, out int z1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
            for (int j = _head[(cz * _cellsX + cx) * _players + owner]; j >= 0; j = _next[j])
            {
                if (j == i || j >= u.Count || u.Owner[j] != owner || u.Rout[j] != 0 || u.Aboard[j] != 0) continue;
                if (System.Math.Abs(u.Y[j] - u.Y[i]) > MoraleHeight) continue;
                var d = Def(j);
                if (d.Machine || d.Role == UnitRole.Boat) continue;
                Fix64 dx = u.X[j] - x, dz = u.Z[j] - z;
                if (dx * dx + dz * dz <= r2) n++;
            }
        return n;
    }
}
