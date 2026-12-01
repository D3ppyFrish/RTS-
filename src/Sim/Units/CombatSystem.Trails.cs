using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Pheromone trails (a <see cref="Content.TechEffectType.Trails"/> tech, <c>deep_trails</c>; see "Pheromone
/// trails" in docs/rules.md): the hive follows its own scent. Each tick every unit of a player who has it (not a machine,
/// cart or ship, an illusion, or one aboard a ship or kept in a pen) scents the column it stands on (<see cref="StepTrails"/>).
/// A unit of theirs on a column another of theirs scented within the effect's <see cref="Content.TechEffect.Ticks"/> moves
/// the effect's <see cref="Content.TechEffect.Percent"/> faster (<see cref="TrailOf"/>, used in <c>UnitMovement.Steer</c>).
/// Its own scent does not hurry it, so a lone insect walks as it always did, but a swarm strung out along one road, or
/// following the burrower that dug the tunnel, comes on faster than it went. Scent is kept per column, whatever the level,
/// one map of the world's columns for each player who has the tech (made the first time it is needed).
/// </summary>
public sealed partial class CombatSystem
{
    // Per player (by index), per column (x + z * SizeX): the tick the column was last scented plus one (0: never), the
    // unit (by id) that scented it last, and the other unit that had scented it before that while it was still fresh (0: none).
    private readonly int[]?[] _trailTick = new int[Simulation.WildPlayer][];
    private readonly int[]?[] _trailBy = new int[Simulation.WildPlayer][];
    private readonly int[]?[] _trailPrev = new int[Simulation.WildPlayer][];

    /// <summary>Times since the match began that a column took the scent of a unit that had not scented it last.</summary>
    public long TrailsLaid { get; private set; }

    /// <summary>Lays each trail-leaving unit's scent on the column it stands on (see the top of this file).</summary>
    private void StepTrails()
    {
        var u = U;
        bool any = false;
        for (int p = 0; p < Simulation.WildPlayer && !any; p++) any = _sim.Economy.Trails(p) != null;
        if (!any) return;
        var world = _sim.World;
        int now = (int)_sim.Tick + 1;
        for (int i = 0; i < u.Count; i++)
        {
            if (!LeavesTrail(i, out var trails)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if ((uint)x >= (uint)world.SizeX || (uint)z >= (uint)world.SizeZ) continue;
            int p = u.Owner[i], c = x + z * world.SizeX, id = u.Id[i];
            var ticks = _trailTick[p] ??= new int[world.SizeX * world.SizeZ];
            var by = _trailBy[p] ??= new int[world.SizeX * world.SizeZ];
            var prev = _trailPrev[p] ??= new int[world.SizeX * world.SizeZ];
            bool fresh = ticks[c] != 0 && now - ticks[c] <= trails.Ticks;
            if (!fresh) { by[c] = 0; prev[c] = 0; }
            if (by[c] != id)
            {
                prev[c] = by[c];
                by[c] = id;
                TrailsLaid++;
            }
            ticks[c] = now;
        }
    }

    /// <summary>True if unit i leaves the scent of its side's Pheromone trails and follows it (see the top of this file).</summary>
    private bool LeavesTrail(int i, out Content.TechEffect trails)
    {
        var u = U;
        trails = null!;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        if (u.Aboard[i] != 0 || u.Penned[i] != 0) return false;
        if (_sim.Economy.Trails(u.Owner[i]) is not { } t) return false;
        var def = Def(i);
        if (def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return false;
        trails = t;
        return true;
    }

    /// <summary>
    /// Percent faster unit i moves now for its side's Pheromone trails: the effect's percent if another unit of its side
    /// scented the column it stands on within the effect's time, else 0.
    /// </summary>
    public int TrailOf(int i)
    {
        if (!LeavesTrail(i, out var trails)) return 0;
        var u = U;
        var world = _sim.World;
        int p = u.Owner[i];
        if (_trailTick[p] is not { } ticks) return 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if ((uint)x >= (uint)world.SizeX || (uint)z >= (uint)world.SizeZ) return 0;
        int c = x + z * world.SizeX, id = u.Id[i];
        if (ticks[c] == 0 || (int)_sim.Tick + 1 - ticks[c] > trails.Ticks) return 0;
        int by = _trailBy[p]![c], prev = _trailPrev[p]![c];
        return by != id || (prev != 0 && prev != id) ? trails.Percent : 0;
    }

    /// <summary>True if unit i follows its side's scent now (see <see cref="TrailOf"/>).</summary>
    public bool OnTrail(int i) => TrailOf(i) > 0;

    /// <summary>True if the player's scent on column (x, z) is fresh now: one of their units walked it within the trails' time.</summary>
    public bool Scented(int player, int x, int z)
    {
        if ((uint)player >= Simulation.WildPlayer || _sim.Economy.Trails(player) is not { } trails || _trailTick[player] is not { } ticks) return false;
        var world = _sim.World;
        if ((uint)x >= (uint)world.SizeX || (uint)z >= (uint)world.SizeZ) return false;
        int t = ticks[x + z * world.SizeX];
        return t != 0 && (int)_sim.Tick + 1 - t <= trails.Ticks;
    }

    private void HashTrails(Action<long> mix) => mix(TrailsLaid);
}
