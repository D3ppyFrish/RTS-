using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// The judgement shared by auto-cast (<see cref="AutomationSystem"/>) and the computer players' casters (AI/AiPlayer.Spells.cs,
/// AI/AiPlayer.Slumber.cs) on whether a spell would be wasted, so both read a fight the same way (see "Auto-cast" in
/// docs/rules.md):
/// <list type="bullet">
/// <item><b>Won</b>: the side's fighters round its casters outweigh the enemy fighters there <see cref="WonRatio"/> times
/// over (hit points times blows a second, so a few nearly beaten foes weigh little): the fight is won without magic, so
/// the mana is saved for the next one.</item>
/// <item><b>Engaged</b>: an enemy within <see cref="EngagedReach"/> columns of one of the side's fighters, or one of its
/// melee fighters is going at it: a sleep on it is woken by the next blow.</item>
/// <item><b>Screened</b>: at least half as many of the side's melee fighters as there are chargers stand by its shooters,
/// out toward the charge or between the two: they meet it, and a wall would only cut them off from the shooters behind.</item>
/// <item><b>On the line</b>: one of the side's melee fighters within <see cref="WallClear"/> columns of where a wall would rise:
/// it would shut them off from the rest of the side, or in with the enemy.</item>
/// </list>
/// All of it is plain integer arithmetic over unit indices in index order, so it is deterministic.
/// </summary>
public static class CastSense
{
    /// <summary>The side's strength round its casters must be at least this many times the enemy's for the fight to count as won.</summary>
    public const int WonRatio = 3;
    /// <summary>Columns (and <see cref="EngagedHeight"/> levels) from one of the side's fighters within which an enemy is in the fight.</summary>
    public const int EngagedReach = 3, EngagedHeight = 2;

    /// <summary>A fighter's weight in a fight: its hit points times the damage it deals a second.</summary>
    public static long Strength(Simulation sim, int i)
    {
        var def = sim.Content.Units[sim.Units.Def[i]];
        if (!def.CanAttack) return 0;
        return (long)Math.Max(0, sim.Units.Hp[i]) * def.Damage * Simulation.TicksPerSecond / Math.Max(1, def.AttackTicks);
    }

    /// <summary>The summed <see cref="Strength"/> of <paramref name="units"/>.</summary>
    public static long Strength(Simulation sim, List<int> units)
    {
        long s = 0;
        foreach (int i in units) s += Strength(sim, i);
        return s;
    }

    /// <summary>True if <paramref name="friends"/> outweigh <paramref name="enemies"/> <see cref="WonRatio"/> times over (and there are enemies).</summary>
    public static bool Won(Simulation sim, List<int> friends, List<int> enemies)
    {
        if (enemies.Count == 0) return false;
        long theirs = Strength(sim, enemies);
        return Strength(sim, friends) >= theirs * WonRatio;
    }

    /// <summary>True if a fighter (unit index) counts for a side in a fight: it can strike, and is no worker, trader, hauler or boat.</summary>
    public static bool Fighter(Simulation sim, int i)
    {
        var u = sim.Units;
        if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Subdued[i]) return false;
        var def = sim.Content.Units[u.Def[i]];
        return def.CanAttack && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);
    }

    /// <summary>True if enemy <paramref name="e"/> is in the fight with one of <paramref name="friends"/> (see the top of this class).</summary>
    public static bool Engaged(Simulation sim, int e, List<int> friends)
    {
        var u = sim.Units;
        int id = u.Id[e], ex = u.X[e].FloorToInt(), ez = u.Z[e].FloorToInt();
        long reach2 = (long)EngagedReach * EngagedReach;
        foreach (int f in friends)
        {
            if (u.Target[f] == id && !sim.Content.Units[u.Def[f]].IsRanged) return true; // a blade on its way to it
            if (Math.Abs(u.Y[f] - u.Y[e]) > EngagedHeight) continue;
            long dx = u.X[f].FloorToInt() - ex, dz = u.Z[f].FloorToInt() - ez;
            if (dx * dx + dz * dz <= reach2) return true;
        }
        return false;
    }

    /// <summary>
    /// How many of <paramref name="melee"/> stand by the shooters (their middle at sx, sz) or out toward the charge
    /// (its middle at cx, cz): within <paramref name="reach"/> columns of either, or between the two.
    /// </summary>
    public static int Screen(Simulation sim, List<int> melee, int sx, int sz, int cx, int cz, int reach)
    {
        var u = sim.Units;
        long gap2 = (long)(cx - sx) * (cx - sx) + (long)(cz - sz) * (cz - sz);
        long reach2 = (long)reach * reach;
        int n = 0;
        foreach (int m in melee)
        {
            int mx = u.X[m].FloorToInt(), mz = u.Z[m].FloorToInt();
            long ds = (long)(mx - sx) * (mx - sx) + (long)(mz - sz) * (mz - sz);
            long dc = (long)(mx - cx) * (mx - cx) + (long)(mz - cz) * (mz - cz);
            if (ds <= reach2 || dc <= reach2 || (ds < gap2 && dc < gap2)) n++;
        }
        return n;
    }

    /// <summary>Columns from a wall's line within which one of the side's own melee fighters makes it a wall among its own (its shooters it shelters may stand close).</summary>
    public const int WallClear = 2;

    /// <summary>
    /// How many of <paramref name="friends"/> stand within <see cref="WallClear"/> columns of the line (x1, z1)-(x2, z2),
    /// along x or along z: a wall raised there would shut them off from the rest or in with the enemy.
    /// </summary>
    public static int OnLine(Simulation sim, List<int> friends, int x1, int z1, int x2, int z2)
    {
        var u = sim.Units;
        int n = 0;
        foreach (int f in friends)
        {
            int fx = u.X[f].FloorToInt(), fz = u.Z[f].FloorToInt();
            int dx = fx < x1 ? x1 - fx : fx > x2 ? fx - x2 : 0;
            int dz = fz < z1 ? z1 - fz : fz > z2 ? fz - z2 : 0;
            if (dx <= WallClear && dz <= WallClear) n++;
        }
        return n;
    }

    /// <summary>True if <paramref name="screen"/> melee fighters are enough to meet <paramref name="chargers"/>: at least half as many.</summary>
    public static bool Screened(int screen, int chargers) => screen * 2 >= chargers;
}
