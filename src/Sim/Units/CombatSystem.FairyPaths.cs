using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>Why units can or cannot take the fairy paths to a ring (see <see cref="CombatSystem.CheckFairyPath"/>).</summary>
public enum PathResult
{
    Ok,
    /// <summary>The player does not know the fairy paths (the Fey's Fairy paths tech).</summary>
    NoTech,
    /// <summary>The building is not a finished fairy ring of the player's.</summary>
    NotRing,
    /// <summary>None of the units stands by another finished fairy ring of the player's.</summary>
    NoneNear,
    /// <summary>The rings they stand by are resting.</summary>
    Resting,
    /// <summary>The player has too little mana for even one of them.</summary>
    NoMana,
    /// <summary>Nowhere to come out round the ring.</summary>
    NoGround,
}

/// <summary>
/// Fairy paths, the Fey's (see "The Fey" in docs/rules.md): with the tech for it (<see cref="TechEffectType.FairyPaths"/>),
/// the units of a <see cref="FairyPathCommand"/> standing within <see cref="FairyPathRules.Gather"/> columns of one of
/// their player's finished fairy rings that is ready step through it and come out round the ring the command names,
/// another finished one of the player's, at once and with no orders, within <see cref="FairyPathRules.Spread"/> columns
/// of its footprint. A ring takes up to <see cref="FairyPathRules.Carry"/> at a time, each for
/// <see cref="FairyPathRules.Mana"/> mana, and then rests <see cref="FairyPathRules.WaitTicks"/>
/// (<see cref="Building.PathWait"/>) before it takes more; the far ring does not rest, so several rings can send units
/// to one. Beaten, running, aboard, penned, burrowed and dead units, ships and siege engines do not go.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A crossing made lately: whose, from which ring's middle to which, how many went, and the ticks its marks still show.</summary>
    public readonly record struct FairyPathMark(int Owner, int FromX, int FromY, int FromZ, int ToX, int ToY, int ToZ, int Count, int Left);

    private readonly List<FairyPathMark> _paths = new();

    /// <summary>Crossings made lately, oldest first (for the game to draw).</summary>
    public IReadOnlyList<FairyPathMark> FairyPaths => _paths;

    /// <summary>Crossings (one ring to another) made since the match began.</summary>
    public long PathsTaken { get; private set; }

    /// <summary>Units taken along the fairy paths since the match began.</summary>
    public long UnitsPathed { get; private set; }

    /// <summary>True if building b is a finished fairy ring (a shrine that channels from nature).</summary>
    public static bool IsFinishedRing(Building? b) => b is { State: BuildingState.Active, Def.Nature: not null };

    /// <summary>True if unit i, by what it is and is doing, could take the fairy paths now (its player's tech and the rings aside).</summary>
    public bool CanTakePath(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Town[i] != 0 || u.Owner[i] >= Simulation.WildPlayer) return false;
        var def = Def(i);
        return !def.IsBoat && !def.Machine && !u.Burrowed[i] && u.Hp[i] > 0 && !u.Subdued[i] && u.Rout[i] == 0
            && u.Aboard[i] == 0 && u.Penned[i] == 0 && u.RunStage[i] == 0;
    }

    /// <summary>
    /// The finished fairy ring of the player's (not <paramref name="except"/>) unit i stands by, within the gather of its
    /// footprint and a few levels of it, the nearest (ties to the lowest id); null if none. Ready or resting.
    /// </summary>
    public Building? RingBy(int i, Building? except = null)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), gather = Rules.FairyPaths.Gather;
        Building? best = null;
        int bestD = int.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b == except || b.Owner != u.Owner[i] || !IsFinishedRing(b) || Math.Abs(u.Y[i] - b.Y) > 4) continue;
            int dx = Math.Max(0, Math.Max(b.X - x, x - b.MaxX)), dz = Math.Max(0, Math.Max(b.Z - z, z - b.MaxZ));
            int d = Math.Max(dx, dz);
            if (d > gather || d >= bestD) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>
    /// Who goes where: for each ready ring the units stand by, in id order, the units by it (in id order, up to the
    /// carry), while the player has the mana for each; and why not, if nobody goes.
    /// </summary>
    private PathResult PlanFairyPath(int player, List<int> units, Building? target, List<(Building From, List<int> Units)> plan)
    {
        plan.Clear();
        if (!_sim.Economy.HasFairyPaths(player)) return PathResult.NoTech;
        if (target == null || target.Owner != player || !IsFinishedRing(target)) return PathResult.NotRing;
        var rules = Rules.FairyPaths;
        var byRing = new SortedDictionary<int, (Building Ring, List<int> Units)>();
        bool near = false;
        var u = U;
        var sorted = new List<int>(units);
        sorted.Sort((a, b) => u.Id[a].CompareTo(u.Id[b]));
        foreach (int i in sorted)
        {
            if (u.Owner[i] != player || !CanTakePath(i) || RingBy(i, target) is not { } ring) continue;
            near = true;
            if (ring.PathWait > 0) continue;
            if (!byRing.TryGetValue(ring.Id, out var entry)) byRing[ring.Id] = entry = (ring, new List<int>());
            if (entry.Units.Count < rules.Carry) entry.Units.Add(i);
        }
        if (!near) return PathResult.NoneNear;
        if (byRing.Count == 0) return PathResult.Resting;
        int mana = _sim.Economy.Player(player).Mana;
        foreach (var (_, entry) in byRing)
        {
            var go = new List<int>();
            foreach (int i in entry.Units)
            {
                if (mana < rules.Mana) break;
                mana -= rules.Mana;
                go.Add(i);
            }
            if (go.Count > 0) plan.Add((entry.Ring, go));
        }
        if (plan.Count == 0) return PathResult.NoMana;
        return PathSpots(target).Count == 0 ? PathResult.NoGround : PathResult.Ok;
    }

    /// <summary>Whether the units (indexes) of the player can take the fairy paths to the building now, and if not why.</summary>
    public PathResult CheckFairyPath(int player, List<int> units, Building? target) =>
        PlanFairyPath(player, units, target, new List<(Building, List<int>)>());

    /// <summary>
    /// The spots round ring b units come out on: standing columns outside its footprint within the spread of it, a few
    /// levels from its own, the nearest to it first (ties in a fixed order).
    /// </summary>
    private List<(int D, int X, int Z, int Y)> PathSpots(Building b)
    {
        var w = _sim.World;
        int r = Rules.FairyPaths.Spread;
        var spots = new List<(int D, int X, int Z, int Y)>();
        for (int z = b.Z - r; z <= b.MaxZ + r; z++)
        for (int x = b.X - r; x <= b.MaxX + r; x++)
        {
            int dx = Math.Max(0, Math.Max(b.X - x, x - b.MaxX)), dz = Math.Max(0, Math.Max(b.Z - z, z - b.MaxZ));
            if (dx == 0 && dz == 0) continue;
            if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) continue;
            int y = StandAt(x, z);
            if (y < 0 || Math.Abs(y - b.Y) > 4) continue;
            spots.Add((Math.Max(dx, dz) * 100 + dx * dx + dz * dz, x, z, y));
        }
        spots.Sort();
        return spots;
    }

    /// <summary>The units take the fairy paths to the ring (see the top of this file).</summary>
    internal void Apply(FairyPathCommand c)
    {
        var target = _sim.Buildings.Get(c.Ring);
        var plan = new List<(Building From, List<int> Units)>();
        if (PlanFairyPath(c.PlayerId, _sim.OwnedUnits(c), target, plan) != PathResult.Ok) return;
        var spots = PathSpots(target!);
        var rules = Rules.FairyPaths;
        var u = U;
        int k = 0;
        int tx = target!.X + target.Def.SizeX / 2, tz = target.Z + target.Def.SizeZ / 2;
        foreach (var (from, go) in plan)
        {
            foreach (int i in go)
            {
                var s = spots[k++ % spots.Count];
                u.ClearFormation(i);
                u.ClearJob(i);
                u.ClearCombat(i);
                u.Order[i] = UnitOrder.Idle;
                u.Field[i] = 0;
                u.Blocked[i] = 0;
                u.X[i] = Fix64.FromInt(s.X) + Fix64.Half;
                u.Z[i] = Fix64.FromInt(s.Z) + Fix64.Half;
                u.Y[i] = s.Y;
            }
            _sim.Economy.SpendMana(c.PlayerId, rules.Mana * go.Count);
            from.PathWait = Math.Max(1, rules.WaitTicks);
            _paths.Add(new FairyPathMark(c.PlayerId, from.X + from.Def.SizeX / 2, from.Y, from.Z + from.Def.SizeZ / 2,
                tx, target.Y, tz, go.Count, StepShowTicks));
            PathsTaken++;
            UnitsPathed += go.Count;
        }
    }

    /// <summary>Each tick: the rings' rest counts down, and the marks of crossings made fade.</summary>
    private void StepFairyPaths()
    {
        for (int k = _paths.Count - 1; k >= 0; k--)
        {
            var p = _paths[k];
            if (p.Left <= 1) _paths.RemoveAt(k);
            else _paths[k] = p with { Left = p.Left - 1 };
        }
        foreach (var b in _sim.Buildings.All)
            if (b.PathWait > 0) b.PathWait--;
    }

    private void HashFairyPaths(Action<long> mix)
    {
        mix(_paths.Count);
        foreach (var p in _paths)
        {
            mix(p.Owner); mix(p.FromX); mix(p.FromY); mix(p.FromZ); mix(p.ToX); mix(p.ToY); mix(p.ToZ); mix(p.Count); mix(p.Left);
        }
        mix(PathsTaken);
        mix(UnitsPathed);
    }
}
