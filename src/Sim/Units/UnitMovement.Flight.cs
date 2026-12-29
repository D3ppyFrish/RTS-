using System;

namespace Rts.Sim.Units;

/// <summary>
/// Flight (<see cref="UnitDef.Flight"/>, the harpies). A flyer takes no path: it flies straight at wherever its order
/// takes it, or at the unit it chases, over walls, water, cliffs and chasms alike, and it never falls. It flies
/// <see cref="FlightDef.Height"/> blocks over the highest ground under it and just ahead, out of reach of blows struck
/// hand to hand (see <see cref="CombatSystem.MeleeSearchHeight"/>), so only shots, spells and towers reach it up there.
/// It comes down to strike: within <see cref="SwoopRange"/> columns of the unit it is after, and ready to strike, it
/// dives at it, <see cref="DiveRate"/> level a tick, down to the level the unit stands on; once it has struck it stays
/// down for <see cref="FlightDef.LowTicks"/> (see <see cref="CombatSystem"/>), when soldiers by its prey can strike back,
/// then climbs away, a level every <see cref="ClimbTicks"/> ticks; rising ground ahead (<see cref="LookAhead"/>
/// columns) it climbs over in time, and ground rising under it lifts it at once. With nothing to do (no order and no target), or beaten, it comes
/// down and perches where it is; near a building it is battering it flies down to it.
/// </summary>
public sealed partial class UnitMovement
{
    /// <summary>Most levels a flyer drops in a tick, diving: a swoop from its flying height takes about a third of a second.</summary>
    public const int DiveRate = 1;
    /// <summary>Ticks a flyer takes to climb a level, beating its wings: back up to its flying height in about a second.</summary>
    public const int ClimbTicks = 3;
    /// <summary>Columns from the unit (or the building's footprint) a flyer is after, ready to strike, within which it dives at it.</summary>
    public static readonly Fix64 SwoopRange = Fix64.FromInt(4);
    /// <summary>Columns ahead (the way it flies) whose ground a flyer keeps its height over too, so it climbs before a cliff.</summary>
    public const int LookAhead = 6;

    /// <summary>One tick of a flyer: it heads straight where it is going, then climbs or comes down to the height it wants.</summary>
    private void Fly(UnitStore u, int i, UnitDef def)
    {
        if (u.Low[i] > 0) u.Low[i]--;
        Fix64 vx = _pushX[i], vz = _pushZ[i];
        if (u.Order[i] != UnitOrder.Idle && !u.Subdued[i]) SteerFlight(u, i, def, ref vx, ref vz);
        var w = _sim.World;
        if (vx != Fix64.Zero || vz != Fix64.Zero)
        {
            Fix64 nx = Fix64.Clamp(u.X[i] + vx, Fix64.Zero, Fix64.FromInt(w.SizeX) - Fix64.FromRatio(1, 64));
            Fix64 nz = Fix64.Clamp(u.Z[i] + vz, Fix64.Zero, Fix64.FromInt(w.SizeZ) - Fix64.FromRatio(1, 64));
            if (u.Order[i] != UnitOrder.Idle) u.Blocked[i] = 0;
            u.X[i] = nx;
            u.Z[i] = nz;
        }
        int want = FlightLevel(u, i, def, vx, vz);
        int y = u.Y[i];
        if (want < y) y = Math.Max(want, y - DiveRate);
        else if (want > y && (_sim.Tick + u.Id[i]) % ClimbTicks == 0) y++;
        // Never inside the ground: over a rise it is lifted at once.
        int floor = GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
        u.Y[i] = Math.Max(y, floor);
    }

    /// <summary>The level of the first air over column (x, z): over the ground, the water, a roof or a tree's crown.</summary>
    public int GroundUnder(int x, int z)
    {
        var w = _sim.World;
        if (!w.InBounds(x, 0, z)) return 1;
        for (int y = w.SizeY - 1; y >= 0; y--)
            if (w.Get(x, y, z) != BlockType.Air) return y + 1;
        return 1;
    }

    /// <summary>
    /// The level flyer i wants this tick: down at its prey's level as it swoops (and for a while after a blow), down on
    /// the ground with nothing to do or beside a building it batters, otherwise its flying height over the ground under it
    /// and ahead.
    /// </summary>
    private int FlightLevel(UnitStore u, int i, UnitDef def, Fix64 vx, Fix64 vz)
    {
        var w = _sim.World;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        int ground = GroundUnder(x, z);
        if (def.Flight!.Ground > 0 && _sim.Combat.Grounded(i)) return ground; // brought down (CombatSystem.Dragon.cs)
        int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (t >= 0)
        {
            Fix64 dx = Fix64.Abs(u.X[t] - u.X[i]), dz = Fix64.Abs(u.Z[t] - u.Z[i]);
            bool near = dx <= SwoopRange && dz <= SwoopRange;
            if (near && (u.Low[i] > 0 || u.Cooldown[i] == 0)) return Math.Min(w.SizeY - 2, Math.Max(1, u.Y[t]));
        }
        else if (u.Low[i] > 0) return ground;
        if (u.TargetBuilding[i] != 0 && _sim.Buildings.Get(u.TargetBuilding[i]) is { } b
            && b.ColumnDistance(x, z) <= SwoopRange.FloorToInt()) return Math.Max(ground, b.Y);
        if (u.Subdued[i] || (u.Order[i] == UnitOrder.Idle && t < 0)) return ground;
        // Cruising: over the highest of the ground here and a little way ahead.
        int top = ground;
        Fix64 len = Fix64.Abs(vx) + Fix64.Abs(vz);
        if (len > Fix64.Zero)
        {
            Fix64 sx = vx / len, sz = vz / len;
            for (int k = 1; k <= LookAhead; k++)
            {
                int ax = (u.X[i] + sx * k).FloorToInt(), az = (u.Z[i] + sz * k).FloorToInt();
                if (ax != x || az != z) top = Math.Max(top, GroundUnder(ax, az));
            }
        }
        // Carrying one off it climbs higher still, to drop it from a height (CombatSystem.Talons.cs).
        int rise = u.Clutch[i] != 0 && def.Flight!.Lift is { } lift ? lift.Rise : 0;
        return Math.Min(w.SizeY - 2, top + def.Flight!.Height + rise);
    }

    /// <summary>
    /// Flyer i's own velocity: straight at the unit it chases, or at its order's goal, at its full pace. Ends the order on
    /// arrival; a chase is ended by the combat system once its prey is in reach.
    /// </summary>
    private void SteerFlight(UnitStore u, int i, UnitDef def, ref Fix64 vx, ref Fix64 vz)
    {
        var speed = _sim.Economy.SpeedPerTick(u.Owner[i], def);
        if (def.Flight!.Ground > 0 && _sim.Combat.Grounded(i)) speed = speed * CombatSystem.GroundedPace / 100; // crawling, brought down
        if (u.Clutch[i] != 0 && def.Flight.Lift is { } lift) speed = speed * lift.Pace / 100; // laden with a soldier in its talons (CombatSystem.Talons.cs)
        bool chase = u.Order[i] == UnitOrder.Chase;
        Fix64 dx, dz;
        int t = chase && u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (t >= 0)
        {
            dx = u.X[t] - u.X[i];
            dz = u.Z[t] - u.Z[i];
        }
        else
        {
            dx = Fix64.FromInt(u.OrderX[i]) + Fix64.Half - u.X[i];
            dz = Fix64.FromInt(u.OrderZ[i]) + Fix64.Half - u.Z[i];
        }
        Fix64 dist = Fix64.Sqrt(dx * dx + dz * dz);
        if (chase)
        {
            if (dist <= ChaseStop) return;
            Fix64 go = Fix64.Min(speed, dist - ChaseStop);
            vx += dx * go / dist;
            vz += dz * go / dist;
            return;
        }
        if (dist <= u.ArriveRadius[i])
        {
            EndOrder(u, i);
            return;
        }
        Fix64 step = Fix64.Min(speed, dist);
        vx += dx * step / dist;
        vz += dz * step / dist;
    }

    /// <summary>True if unit i is a flyer up in the air: higher than blows struck hand to hand reach from the ground under it.</summary>
    public bool Aloft(int i)
    {
        var u = _sim.Units;
        if (!_sim.Content.Units[u.Def[i]].Flies) return false;
        return u.Y[i] - GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > CombatSystem.MeleeSearchHeight;
    }
}
