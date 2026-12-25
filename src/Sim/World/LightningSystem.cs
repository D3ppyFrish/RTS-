using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.World;

/// <summary>A bolt of lightning that came down (see <see cref="LightningSystem"/>): where it hit, and whether a lightning rod took it.</summary>
public readonly record struct Strike(long Tick, int X, int Y, int Z, bool Grounded);

/// <summary>
/// Lightning in a storm. With day, night and weather on (<see cref="Simulation.DayNight"/>), once a second while the
/// weather is a storm, each stretch of <see cref="AreaColumns"/> by <see cref="AreaColumns"/> columns of map has a
/// <see cref="StrikeChance"/> percent chance of a bolt. It aims at a column and comes down on the highest thing within
/// <see cref="Reach"/> columns of it (the top block of the tallest column: a tower, a tall tree, a hilltop), so what
/// stands tall draws it.
///
/// What it strikes:
/// <list type="bullet">
/// <item>a tree's trunk or crown catches fire (see <see cref="FireSystem"/>), storm or not;</item>
/// <item>a building takes <see cref="BuildingDamage"/>, by no one;</item>
/// <item>every unit within a column of the struck column standing on it or up to <see cref="UnitReach"/> levels
/// lower (on the tower's deck, at the tree's foot) loses <see cref="UnitDamage"/> hit points, by no one, as from
/// any hazard: armour does not help. A player's unit it kills is lost to the ground
/// (<see cref="GameEventKind.UnitLostToHazard"/>).</item>
/// </list>
///
/// A lightning rod (a building with <see cref="BuildingDef.Rod"/>, finished) draws to itself every bolt that aims
/// within that many columns of it: the bolt runs down the rod into the ground and harms nothing. The nearest rod
/// takes it.
///
/// The owners of what it struck hear of it (<see cref="GameEventKind.LightningStruck"/>). Whether and where a bolt
/// falls is a hash of the tick and the seed, the same on every machine and in a replay; the bolts struck are part of
/// the state hash. The numbers are first guesses for playtesting.
/// </summary>
public sealed class LightningSystem
{
    /// <summary>Columns along each side of a stretch of map that rolls for a bolt each second of a storm.</summary>
    public const int AreaColumns = 256;
    /// <summary>Percent a second that a bolt falls on each stretch of map in a storm.</summary>
    public const int StrikeChance = 12;
    /// <summary>Columns (either way) round where a bolt aims within which it finds the highest thing to strike.</summary>
    public const int Reach = 8;
    /// <summary>Hit points a unit struck loses.</summary>
    public const int UnitDamage = 40;
    /// <summary>Levels below the struck block's top that units are still struck at (a tower's deck, a tree's foot).</summary>
    public const int UnitReach = 8;
    /// <summary>Damage a building struck takes.</summary>
    public const int BuildingDamage = 80;
    /// <summary>Bolts remembered for the game to draw (see <see cref="Recent"/>).</summary>
    public const int Remembered = 16;
    /// <summary>Ticks after a bolt that a unit killed near it counts as killed by it (see <see cref="StruckNear"/>).</summary>
    public const int Afterward = 3 * Simulation.TicksPerSecond;

    private readonly Simulation _sim;
    private readonly List<Strike> _recent = new();
    private readonly SortedSet<int> _owners = new();

    public LightningSystem(Simulation sim)
    {
        _sim = sim;
    }

    /// <summary>Bolts that have come down since the match began.</summary>
    public int Struck { get; private set; }

    /// <summary>Bolts a lightning rod took since the match began.</summary>
    public int Grounded { get; private set; }

    /// <summary>The latest bolts, oldest first (for the game's flashes).</summary>
    public IReadOnlyList<Strike> Recent => _recent;

    /// <summary>True if a bolt came down within two columns of column (x, z) at most <see cref="Afterward"/> ticks before tick <paramref name="tick"/>.</summary>
    public bool StruckNear(int x, int z, long tick)
    {
        foreach (var s in _recent)
            if (s.Tick <= tick && tick - s.Tick <= Afterward && !s.Grounded && Math.Abs(s.X - x) <= 2 && Math.Abs(s.Z - z) <= 2)
                return true;
        return false;
    }

    /// <summary>Once a tick (with the hazards): on each second of a storm, bolts may fall.</summary>
    public void Step()
    {
        if (!_sim.DayNight || _sim.Conditions.Weather != Weather.Storm || _sim.Tick % Simulation.TicksPerSecond != 0) return;
        var w = _sim.World;
        int across = Math.Max(1, (w.SizeX + AreaColumns - 1) / AreaColumns), deep = Math.Max(1, (w.SizeZ + AreaColumns - 1) / AreaColumns);
        ulong seed = _sim.Seed ^ (ulong)_sim.Tick * 0xA0761D6478BD642FUL;
        for (int az = 0; az < deep; az++)
        for (int ax = 0; ax < across; ax++)
        {
            uint roll = DeterministicRandom.Hash(ax, az, seed);
            if (roll % 100 >= StrikeChance) continue;
            uint where = DeterministicRandom.Hash(ax * 7919 + 1, az * 104729 + 3, seed ^ 0xE7037ED1A0B428DBUL);
            int x = ax * AreaColumns + (int)(where % AreaColumns), z = az * AreaColumns + (int)(where / AreaColumns % AreaColumns);
            if (x >= w.SizeX || z >= w.SizeZ) continue;
            StrikeAt(x, z);
        }
    }

    /// <summary>
    /// A bolt aimed at column (x, z) comes down: on the nearest finished lightning rod that reaches it, or else on the
    /// highest block within <see cref="Reach"/> columns. What it struck, or null if there was nothing there.
    /// </summary>
    public Strike? StrikeAt(int x, int z)
    {
        var w = _sim.World;
        if (Rod(x, z) is { } rod)
        {
            var s = new Strike(_sim.Tick, rod.X, rod.Y + rod.Def.WallHeight - 1, rod.Z, true);
            Remember(s);
            Grounded++;
            return s;
        }
        int bx = -1, by = -1, bz = -1;
        for (int dz = -Reach; dz <= Reach; dz++)
        for (int dx = -Reach; dx <= Reach; dx++)
        {
            int cx = x + dx, cz = z + dz;
            if (cx < 0 || cz < 0 || cx >= w.SizeX || cz >= w.SizeZ) continue;
            int h = w.SurfaceHeight(cx, cz);
            // The highest wins; of equal ones, the nearest to where it aimed, then the first in order.
            if (h > by || h == by && dx * dx + dz * dz < (bx - x) * (bx - x) + (bz - z) * (bz - z))
            {
                bx = cx; by = h; bz = cz;
            }
        }
        if (by < 0) return null;
        var struck = new Strike(_sim.Tick, bx, by, bz, false);
        Remember(struck);
        Hit(bx, by, bz);
        return struck;
    }

    /// <summary>The nearest finished lightning rod whose reach takes in column (x, z) (the lowest id of equally near ones), or null.</summary>
    public Building? Rod(int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Rod <= 0 || b.State != BuildingState.Active) continue;
            long dx = b.X - x, dz = b.Z - z, d = dx * dx + dz * dz;
            if (d > (long)b.Def.Rod * b.Def.Rod || d > bestD || d == bestD && best != null && b.Id > best.Id) continue;
            best = b;
            bestD = d;
        }
        return best;
    }

    private void Hit(int x, int y, int z)
    {
        var w = _sim.World;
        _owners.Clear();
        if (FireSystem.CanBurn(w.Get(x, y, z))) _sim.Fire.Ignite(x, y, z, -1);
        if (_sim.Buildings.At(x, y, z) is { } b && b.State != BuildingState.Planned)
        {
            _sim.Events.LightningStruck(b.Owner, x, y, z, b.Id, b.Def.Index);
            _sim.Combat.StruckByLightning(b, BuildingDamage);
        }
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt(), uy = u.Y[i];
            if (Math.Abs(ux - x) > 1 || Math.Abs(uz - z) > 1 || uy > y + 1 || uy < y + 1 - UnitReach) continue;
            _sim.Combat.Crush(i, UnitDamage);
            if (UnitDamage >= u.Hp[i]) _sim.Events.UnitLostToHazard(u.Owner[i], u.Id[i], u.Def[i], ux, uy, uz);
            else if (_owners.Add(u.Owner[i])) _sim.Events.LightningStruck(u.Owner[i], ux, uy, uz, u.Id[i], -1);
        }
        // Struck water, or someone standing in it: the bolt runs through the water (see "Elemental combos" in docs/rules.md).
        _sim.Combat.StrikeWater(x, y, z);
    }

    /// <summary>A bolt called down on (x, y, z) by something else (Survival's Storm-caller): drawn and heard like any, harming nothing by itself.</summary>
    internal Strike Bolt(int x, int y, int z)
    {
        var s = new Strike(_sim.Tick, x, y, z, false);
        Remember(s);
        return s;
    }

    private void Remember(Strike s)
    {
        Struck++;
        _recent.Add(s);
        if (_recent.Count > Remembered) _recent.RemoveAt(0);
    }

    /// <summary>Hash of the bolts struck, for the state hash.</summary>
    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(Struck);
        Mix(Grounded);
        foreach (var s in _recent)
        {
            Mix(s.Tick); Mix(s.X); Mix(s.Y); Mix(s.Z);
        }
        return h;
    }
}
