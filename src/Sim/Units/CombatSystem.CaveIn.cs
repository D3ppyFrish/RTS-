using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a roof can or cannot be brought down (see <see cref="CombatSystem.CanCaveIn(int, int, int)"/>).</summary>
public enum CaveInResult
{
    Ok,
    /// <summary>The unit cannot bring down roofs at all (not a sapper of a player with Bring down the roof).</summary>
    NoSapper,
    /// <summary>It brought one down too lately, or is beaten, running away, aboard a ship or in a pen.</summary>
    NotReady,
    /// <summary>The spot is off the map or further from the sapper than the range.</summary>
    TooFar,
    /// <summary>The sapper stands under the stretch it would bring down.</summary>
    TooClose,
    /// <summary>There is no tunnel or cave there with a roof low enough over it, at the sapper's level.</summary>
    NoRoof,
}

/// <summary>
/// Bring down the roof, the Dwarves' (see "Bring down the roof" in docs/rules.md): a sapper whose player has the tech for it
/// (<see cref="TechEffectType.CaveIn"/>) knocks the props out from under the roof of a tunnel or cave whose middle is up to
/// <see cref="CaveInRules.Range"/> columns off and more than <see cref="CaveInRules.Radius"/> from where it stands
/// (<see cref="CaveInCommand"/>). The floor is found at the sapper's own level, give or take 2. In every column within the
/// radius of the middle where that floor is open and natural ground (rock or earth, not a building, a tree or ice) hangs
/// over it no more than <see cref="CaveInRules.Reach"/> levels up, the <see cref="CaveInRules.Depth"/> blocks of it from
/// the roof up come away and fall (<see cref="PhysicsSystem.Release"/>): whoever they land on is crushed, as by any
/// falling ground, and the way is choked with rubble to be dug out again. The sapper waits
/// <see cref="CaveInRules.WaitTicks"/> before the next.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Roofs brought down since the match began.</summary>
    public long RoofsBrought { get; private set; }

    /// <summary>Blocks of roof brought down since the match began.</summary>
    public long RoofBlocks { get; private set; }

    /// <summary>True if unit i, of its type and its player's techs, can bring down roofs at all (ready or not).</summary>
    public bool CanBringDown(int i) =>
        (uint)i < (uint)U.Count && U.Town[i] == 0 && U.Owner[i] < Simulation.WildPlayer && U.Illusion[i] == 0
        && _sim.Economy.CanCaveIn(U.Owner[i], Def(i));

    /// <summary>
    /// True if unit i can bring a roof down now: it can at all, its last is long enough ago, and it is not beaten, running
    /// away, aboard a ship, in a pen or dead.
    /// </summary>
    public bool ReadyToCaveIn(int i)
    {
        var u = U;
        return CanBringDown(i) && u.CaveWait[i] == 0 && !u.Subdued[i] && u.Rout[i] == 0 && u.Aboard[i] == 0
            && u.Penned[i] == 0 && u.RunStage[i] == 0 && u.Hp[i] > 0;
    }

    /// <summary>
    /// Whether sapper i can bring down the roof round column (x, z) now, and if not why; the blocks that would come down in
    /// <paramref name="cells"/> (cleared first; may be null to only ask).
    /// </summary>
    public CaveInResult CanCaveIn(int i, int x, int z, List<(int X, int Y, int Z)>? cells)
    {
        cells?.Clear();
        var u = U;
        if (!CanBringDown(i)) return CaveInResult.NoSapper;
        if (!ReadyToCaveIn(i)) return CaveInResult.NotReady;
        var rules = Rules.CaveIn;
        var w = _sim.World;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        long dx = x - cx, dz = z - cz, d = dx * dx + dz * dz;
        if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ || d > (long)rules.Range * rules.Range) return CaveInResult.TooFar;
        if (d <= (long)rules.Radius * rules.Radius) return CaveInResult.TooClose;
        int floor = FloorNear(x, u.Y[i], z);
        if (floor < 0) return CaveInResult.NoRoof;
        int found = 0;
        for (int ox = -rules.Radius; ox <= rules.Radius; ox++)
        for (int oz = -rules.Radius; oz <= rules.Radius; oz++)
        {
            if (ox * ox + oz * oz > rules.Radius * rules.Radius) continue;
            int px = x + ox, pz = z + oz;
            if (!w.InBounds(px, floor, pz) || BlockInfo.IsSolid(w.Get(px, floor, pz))) continue;
            int roof = -1;
            for (int k = floor + 1; k <= floor + rules.Reach && k < w.SizeY; k++)
                if (BlockInfo.IsSolid(w.Get(px, k, pz))) { roof = k; break; }
            if (roof < 0 || !VisionSystem.Cover(w.Get(px, roof, pz))) continue;
            for (int k = roof; k < roof + rules.Depth && k < w.SizeY; k++)
            {
                var b = w.Get(px, k, pz);
                if (!VisionSystem.Cover(b) || b == BlockType.Bedrock) break;
                cells?.Add((px, k, pz));
                found++;
            }
        }
        return found > 0 ? CaveInResult.Ok : CaveInResult.NoRoof;
    }

    /// <summary>Whether sapper i can bring down the roof round column (x, z) now, and if not why.</summary>
    public CaveInResult CanCaveIn(int i, int x, int z) => CanCaveIn(i, x, z, null);

    /// <summary>
    /// The floor of a tunnel or cave in column (x, z) at level y or within 2 of it (the nearest first, lower before higher):
    /// the level whose block and the one over it are open, on solid ground, under cover. -1 if there is none.
    /// </summary>
    private int FloorNear(int x, int y, int z)
    {
        var w = _sim.World;
        foreach (int off in stackalloc[] { 0, -1, 1, -2, 2 })
        {
            int ly = y + off;
            if (ly < 1 || !w.InBounds(x, ly + 1, z)) continue;
            if (BlockInfo.IsSolid(w.Get(x, ly, z)) || BlockInfo.IsSolid(w.Get(x, ly + 1, z)) || !BlockInfo.IsSolid(w.Get(x, ly - 1, z))) continue;
            if (VisionSystem.Covered(w, x, ly, z)) return ly;
        }
        return -1;
    }

    private readonly List<(int X, int Y, int Z)> _roof = new();

    /// <summary>The ready sapper among the units nearest the spot, standing clear of it, brings down the roof there (see the top of this file).</summary>
    internal void Apply(CaveInCommand c)
    {
        var u = U;
        int sapper = -1;
        long best = long.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (CanCaveIn(i, c.X, c.Z) != CaveInResult.Ok) continue;
            long dx = u.X[i].FloorToInt() - c.X, dz = u.Z[i].FloorToInt() - c.Z, d = dx * dx + dz * dz;
            if (d < best || d == best && u.Id[i] < u.Id[sapper])
            {
                best = d;
                sapper = i;
            }
        }
        if (sapper < 0 || CanCaveIn(sapper, c.X, c.Z, _roof) != CaveInResult.Ok) return;
        _sim.Physics.Release(_roof, c.X, c.Z, 0);
        u.CaveWait[sapper] = Math.Max(1, Rules.CaveIn.WaitTicks);
        RoofsBrought++;
        RoofBlocks += _roof.Count;
        _roof.Clear();
    }

    /// <summary>Each tick: the sappers' wait counts down.</summary>
    private void StepCaveIns()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.CaveWait[i] > 0) u.CaveWait[i]--;
    }

    private void HashCaveIns(Action<long> mix)
    {
        mix(RoofsBrought);
        mix(RoofBlocks);
    }
}
