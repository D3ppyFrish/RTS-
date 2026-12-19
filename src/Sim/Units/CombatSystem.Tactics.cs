namespace Rts.Sim.Units;

/// <summary>
/// Fighting as a group (see "Fighting as a group" in docs/rules.md): a player's soldiers fighting on their own work
/// together rather than each taking its own nearest enemy.
/// <list type="bullet">
/// <item><b>Focus fire</b> (<see cref="FocusWeight"/> in <see cref="TargetWeight"/>): a ranged unit weighs an enemy
/// another ranged unit of its side is already shooting as nearer, so archers bring one enemy down at a time instead of
/// spreading their arrows over many. Who shoots whom is marked once a tick from the targets the tick starts with
/// (<see cref="MarkFocus"/>).</item>
/// <item><b>Flanking</b> (<see cref="FlankWeight"/>, <see cref="FlankGoal"/>): a fast melee unit (the cavalry role, not a
/// mounted archer) weighs the enemy's archers, casters and healers as nearer, and riding at one with an enemy melee
/// soldier standing in the way it rides round that soldier, <see cref="FlankSwing"/> columns out to the side, instead
/// of into the line. Once past the line it rides straight at its target again.</item>
/// </list>
/// All is worked out from the state of the tick, so there is nothing to keep but the marks.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy another ranged unit of the shooter's side is shooting.</summary>
    public const int FocusWeight = 50;

    /// <summary>Weight of an enemy archer, caster or healer for a flanker (a melee unit of the cavalry role).</summary>
    public const int FlankWeight = 50;

    /// <summary>How far (columns) to the side of an enemy soldier in its way a flanker rides round it.</summary>
    public const int FlankSwing = 4;

    /// <summary>How near (columns) the straight way to its target an enemy soldier has to stand to be in the way.</summary>
    public const int FlankLane = 2;

    /// <summary>A flanker nearer its target than this (columns) rides straight at it.</summary>
    public const int FlankNear = 4;

    // For each unit, the players (one bit each) whose ranged units are shooting it this tick.
    private long[] _focus = System.Array.Empty<long>();

    /// <summary>Marks, for each unit, which players' ranged units fighting on their own are shooting it (see the class notes).</summary>
    private void MarkFocus()
    {
        var u = U;
        if (_focus.Length < u.Capacity) _focus = new long[u.Capacity];
        System.Array.Clear(_focus, 0, u.Count);
        for (int k = 0; k < u.Count; k++)
        {
            if (u.Target[k] == 0 || u.Hp[k] <= 0 || u.Owner[k] >= 64 || !Sensible(k) || !Focuses(Def(k))) continue;
            int t = u.IndexOf(u.Target[k]);
            if (t >= 0) _focus[t] |= 1L << u.Owner[k];
        }
    }

    /// <summary>True if a unit of this kind focuses its fire: one of the ranged role (archers and the like; not casters, machines or ships).</summary>
    private static bool Focuses(UnitDef def) => def.Role == UnitRole.Ranged && def.IsRanged && !def.Machine && !def.IsBoat;

    /// <summary>True if ranged units of unit i's side were already shooting enemy j as the tick began.</summary>
    private bool Focused(int i, int j) => j < _focus.Length && U.Owner[i] < 64 && (_focus[j] & (1L << U.Owner[i])) != 0;

    /// <summary>True if a unit of this kind flanks: a melee unit of the cavalry role.</summary>
    private static bool Flanks(UnitDef def) => def.Role == UnitRole.Cavalry && !def.IsRanged && def.CanAttack && !def.IsBoat;

    /// <summary>
    /// Where flanker i riding at back-line enemy t goes instead of straight at it: <see cref="FlankSwing"/> columns to the
    /// side of the nearest enemy melee soldier standing within <see cref="FlankLane"/> columns of the straight way, on
    /// the side of the way that soldier does not stand on. False to ride straight at it.
    /// </summary>
    private bool FlankGoal(int i, int t, out int gx, out int gz)
    {
        var u = U;
        gx = gz = 0;
        var def = Def(i);
        if (!Sensible(i) || !Flanks(def) || !InBackLine(t) || u.Aboard[i] != 0) return false;
        Fix64 wx = u.X[t] - u.X[i], wz = u.Z[t] - u.Z[i];
        Fix64 len2 = wx * wx + wz * wz;
        if (len2 <= Fix64.FromInt(FlankNear * FlankNear)) return false;
        Fix64 len = Fix64.Sqrt(len2);
        Fix64 mx = (u.X[i] + u.X[t]) / 2, mz = (u.Z[i] + u.Z[t]) / 2;
        Near(mx, u.Y[i], mz, len / 2 + Fix64.FromInt(FlankLane), MeleeSearchHeight, u.Owner[i], allies: false, _near);
        int best = -1;
        Fix64 bestAlong = Fix64.MaxValue, bestSide = Fix64.Zero;
        foreach (int m in _near)
        {
            if (m == t || !InTheWay(m)) continue;
            Fix64 rx = u.X[m] - u.X[i], rz = u.Z[m] - u.Z[i];
            Fix64 along = (rx * wx + rz * wz) / len; // how far along the way it stands
            if (along <= Fix64.One || along >= len - Fix64.One) continue; // beside the flanker or past the target
            Fix64 side = (rx * wz - rz * wx) / len; // how far off the way, and on which side
            if (Fix64.Abs(side) > Fix64.FromInt(FlankLane)) continue;
            if (along < bestAlong || (along == bestAlong && u.Id[m] < u.Id[best]))
            {
                best = m;
                bestAlong = along;
                bestSide = side;
            }
        }
        if (best < 0) return false;
        // Round it on the other side of the way from where it stands (the flanker's left if it stands square in the way).
        Fix64 sign = bestSide > Fix64.Zero ? -Fix64.One : Fix64.One;
        Fix64 swing = Fix64.FromInt(FlankSwing) * sign - bestSide;
        // The side direction is the way turned a quarter: (wz, -wx) / len points the way a positive side does.
        Fix64 px = u.X[best] + wz * swing / len, pz = u.Z[best] - wx * swing / len;
        gx = px.FloorToInt();
        gz = pz.FloorToInt();
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) return false;
        return true;
    }

    /// <summary>True if enemy unit m stands in a flanker's way: a melee soldier still fighting, not a soft unit.</summary>
    private bool InTheWay(int m)
    {
        var u = U;
        if (u.Hp[m] <= 0 || u.Rout[m] > 0 || u.Subdued[m] || u.Aboard[m] != 0 || u.Illusion[m] != 0) return false;
        var d = Def(m);
        return d.CanAttack && !d.IsRanged && !d.BuildingsOnly && !d.Machine && !d.IsBoat && !InBackLine(m)
            && d.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler);
    }
}
