using System;
using System.Collections.Generic;

namespace Rts.Sim.World;

/// <summary>What a map editor's brush stroke does (see <see cref="MapEditor.Apply"/>).</summary>
public enum MapTool : byte
{
    /// <summary>Raise the ground: most in the brush's middle, less towards its rim.</summary>
    Raise,
    /// <summary>Lower the ground, the same way.</summary>
    Lower,
    /// <summary>Level the ground to one height (the height under the brush's middle when the stroke began).</summary>
    Level,
    /// <summary>Smooth the ground: each column moves towards the average of its neighbours.</summary>
    Smooth,
    /// <summary>Paint a biome, and its ground block on top.</summary>
    Paint,
    /// <summary>Fill low ground with water, up to the sea level.</summary>
    Flood,
    /// <summary>Take the water away.</summary>
    Drain,
    /// <summary>Plant trees of the biome, spaced like a forest.</summary>
    Plant,
    /// <summary>Cut every tree in the brush down to nothing.</summary>
    ClearTrees,
}

/// <summary>
/// The blocks, biomes and starts of a box of columns as they were before an edit, to put back (undo, see
/// <see cref="MapEditor.Capture"/> and <see cref="MapEditor.Restore"/>).
/// </summary>
public sealed class MapPatch
{
    internal int X0, Z0, Width, Depth;
    internal BlockType[] Blocks = Array.Empty<BlockType>();
    internal Biome[] Biomes = Array.Empty<Biome>();
    internal StartArea[] Starts = Array.Empty<StartArea>();

    /// <summary>Bytes this patch keeps (to bound an undo history).</summary>
    public long Bytes => Blocks.LongLength + Biomes.LongLength;
}

/// <summary>
/// The rules of the map editor (issue #389): the design doc's handmade maps. Every tool works on a
/// <see cref="RegionMap"/> before any match is played on it, with a round brush of columns, in integers and
/// without randomness beyond hashes of the column and the map's seed, so the same strokes always make the same map.
/// The ground of a column is its highest natural block under any tree (see <see cref="GroundHeight"/>): grass, soil,
/// sand, mud or stone; water lies over it, trees stand on it.
/// </summary>
public static class MapEditor
{
    /// <summary>The widest brush: a radius of this many columns.</summary>
    public const int MaxBrush = 24;

    /// <summary>A start's clearing: flat grass this many columns round the start (the town hall and the first camp fit).</summary>
    public const int StartClearing = 9;

    /// <summary>Starts closer together than this many columns are a problem (see <see cref="Problems"/>).</summary>
    public const int MinStartGap = 40;

    /// <summary>Open air the editor keeps over the ground, so trees and buildings fit under the top of the world.</summary>
    public const int Headroom = 16;

    /// <summary>The sea level of a map this tall: water stands up to this level (see <see cref="RegionGenerator.WaterLevel"/>).</summary>
    public static int WaterLevel(RegionMap map) => RegionGenerator.WaterLevel(map.World.SizeY);

    /// <summary>The highest the editor raises the ground on this map.</summary>
    public static int MaxGround(RegionMap map) => map.World.SizeY - 1 - Headroom;

    /// <summary>True for the blocks the editor treats as a tree's (trunks and crowns), which it clears off ground it changes.</summary>
    public static bool IsTree(BlockType b) => BlockInfo.IsTrunk(b) || BlockInfo.IsLeaves(b);

    /// <summary>
    /// The ground of column (x, z): its highest solid block that is not part of a tree or a berry bush, or 0 (the
    /// bedrock) if it has none.
    /// </summary>
    public static int GroundHeight(VoxelWorld w, int x, int z)
    {
        for (int y = w.SizeY - 1; y > 0; y--)
        {
            var b = w.Get(x, y, z);
            if (b == BlockType.Lava || BlockInfo.IsSolid(b) && !IsTree(b) && !BlockInfo.IsBush(b)) return y;
        }
        return 0;
    }

    /// <summary>The block a biome's ground has on top: sand by the water, mud in the swamp, gloom moss in the wilds, grass elsewhere.</summary>
    public static BlockType SurfaceOf(Biome biome) => biome switch
    {
        Biome.Ocean or Biome.Beach or Biome.River => BlockType.Sand,
        Biome.Swamp => BlockType.Mud,
        Biome.Wilds => BlockType.Gloom,
        _ => BlockType.Grass,
    };

    /// <summary>The block under a surface block, for its next two layers (as the generator lays them).</summary>
    private static BlockType Under(BlockType top) => top switch
    {
        BlockType.Sand => BlockType.Sand,
        BlockType.Mud => BlockType.Mud,
        BlockType.Stone => BlockType.Stone,
        _ => BlockType.Soil,
    };

    /// <summary>True for the natural earth the editor may repaint or rebuild: not ore, buildings, roads or bedrock.</summary>
    private static bool IsEarth(BlockType b) =>
        b is BlockType.Grass or BlockType.Soil or BlockType.Sand or BlockType.Mud or BlockType.Gloom or BlockType.Stone;

    /// <summary>The tree kind planted in a biome, for a roll of 0 to 99 (as the generator plants them).</summary>
    public static TreeKind TreeFor(Biome biome, int roll) =>
        biome == Biome.Wilds ? TreeKind.Gloom : RegionGenerator.KindFor(biome, roll);

    /// <summary>The columns of a brush of radius <paramref name="radius"/> round (cx, cz) that are on the map, with their distance from the middle squared.</summary>
    public static IEnumerable<(int X, int Z, int D2)> Brush(RegionMap map, int cx, int cz, int radius)
    {
        radius = Math.Clamp(radius, 0, MaxBrush);
        var w = map.World;
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            int x = cx + dx, z = cz + dz, d2 = dx * dx + dz * dz;
            if (d2 > radius * radius || x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) continue;
            yield return (x, z, d2);
        }
    }

    /// <summary>
    /// One dab of <paramref name="tool"/> with a brush of radius <paramref name="radius"/> round column (cx, cz).
    /// <paramref name="amount"/> is how many blocks Raise and Lower move the ground in the brush's middle, the height
    /// Level levels to, and the trees in a hundred columns Plant aims for; <paramref name="biome"/> is what Paint
    /// paints. Returns how many columns changed.
    /// </summary>
    public static int Apply(RegionMap map, MapTool tool, int cx, int cz, int radius, int amount = 2, Biome biome = Biome.Grassland) => tool switch
    {
        MapTool.Raise => Raise(map, cx, cz, radius, amount),
        MapTool.Lower => Raise(map, cx, cz, radius, -amount),
        MapTool.Level => Level(map, cx, cz, radius, amount),
        MapTool.Smooth => Smooth(map, cx, cz, radius),
        MapTool.Paint => Paint(map, cx, cz, radius, biome),
        MapTool.Flood => Flood(map, cx, cz, radius),
        MapTool.Drain => Drain(map, cx, cz, radius),
        MapTool.Plant => Plant(map, cx, cz, radius, amount),
        MapTool.ClearTrees => ClearTrees(map, cx, cz, radius),
        _ => 0,
    };

    /// <summary>
    /// How far a dab of strength <paramref name="amount"/> moves a column <paramref name="d2"/> (squared) from the
    /// brush's middle: the whole amount out to half the radius, then less towards the rim (the rim itself may not move,
    /// so a hill raised by holding the brush down gets sloping sides, not a cliff).
    /// </summary>
    public static int Falloff(int amount, int d2, int radius)
    {
        int d = ISqrt(d2), inner = radius / 2;
        if (d <= inner || amount == 0) return amount;
        int sign = Math.Sign(amount), a = Math.Abs(amount);
        int f = a * (radius + 1 - d) / (radius + 1 - inner);
        return sign * f;
    }

    private static int ISqrt(int n)
    {
        int r = 0;
        while ((r + 1) * (r + 1) <= n) r++;
        return r;
    }

    /// <summary>Raises the ground (lowers it, for a negative <paramref name="amount"/>), clearing trees off the columns it moves.</summary>
    public static int Raise(RegionMap map, int cx, int cz, int radius, int amount)
    {
        if (amount == 0) return 0;
        radius = Math.Clamp(radius, 0, MaxBrush);
        ClearTrees(map, cx, cz, radius);
        int changed = 0;
        foreach (var (x, z, d2) in Brush(map, cx, cz, radius))
        {
            int g = GroundHeight(map.World, x, z);
            if (SetGround(map, x, z, g + Falloff(amount, d2, radius))) changed++;
        }
        return changed;
    }

    /// <summary>Levels the ground to <paramref name="height"/> (kept between 1 and <see cref="MaxGround"/>).</summary>
    public static int Level(RegionMap map, int cx, int cz, int radius, int height)
    {
        radius = Math.Clamp(radius, 0, MaxBrush);
        ClearTrees(map, cx, cz, radius);
        int changed = 0;
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
            if (SetGround(map, x, z, height)) changed++;
        return changed;
    }

    /// <summary>Moves each column halfway to the average ground of the 5 by 5 columns round it (as they were before the dab).</summary>
    public static int Smooth(RegionMap map, int cx, int cz, int radius)
    {
        radius = Math.Clamp(radius, 0, MaxBrush);
        var w = map.World;
        var target = new List<(int X, int Z, int H)>();
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
        {
            int sum = 0, n = 0;
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int nx = x + dx, nz = z + dz;
                if (nx < 0 || nz < 0 || nx >= w.SizeX || nz >= w.SizeZ) continue;
                sum += GroundHeight(w, nx, nz);
                n++;
            }
            int g = GroundHeight(w, x, z);
            int avg = (sum * 2 + n) / (2 * n); // rounded
            int h = g + (avg - g) / 2;
            if (h == g && avg != g) h += Math.Sign(avg - g);
            if (h != g) target.Add((x, z, h));
        }
        if (target.Count == 0) return 0;
        ClearTrees(map, cx, cz, radius);
        int changed = 0;
        foreach (var (x, z, h) in target)
            if (SetGround(map, x, z, h)) changed++;
        return changed;
    }

    /// <summary>
    /// Sets column (x, z)'s ground to height <paramref name="h"/> (kept between 1 and <see cref="MaxGround"/>): new
    /// ground is the biome's surface block on top, two layers under it, and stone below; ground taken away leaves
    /// air, or water where water stood over the column. The top three layers are laid again only where they are earth,
    /// so ore, roads and ruins under them stay. False if the height did not change.
    /// </summary>
    public static bool SetGround(RegionMap map, int x, int z, int h)
    {
        var w = map.World;
        h = Math.Clamp(h, 1, MaxGround(map));
        int g = GroundHeight(w, x, z);
        if (h == g) return false;
        // Bare stone (the hills' crags) stays stone; any other ground gets its biome's top.
        var top = w.Get(x, g, z) == BlockType.Stone ? BlockType.Stone : SurfaceOf(map.BiomeAt(x, z));
        int waterTop = g;
        while (waterTop + 1 < w.SizeY && w.Get(x, waterTop + 1, z) == BlockType.Water) waterTop++;
        if (h > g)
        {
            for (int y = g + 1; y <= h; y++) w.Set(x, y, z, h - y == 0 ? top : h - y < 3 ? Under(top) : BlockType.Stone);
            // The old top is under the ground now: soil (or what lies under its kind) where it was grass or gloom.
            if (g > 0 && h - g < 3 && IsEarth(w.Get(x, g, z))) w.Set(x, g, z, Under(top));
            else if (g > 0 && w.Get(x, g, z) is BlockType.Grass or BlockType.Gloom) w.Set(x, g, z, BlockType.Soil);
        }
        else
        {
            for (int y = g; y > h; y--) w.Set(x, y, z, y <= waterTop && waterTop > g ? BlockType.Water : BlockType.Air);
            if (IsEarth(w.Get(x, h, z))) w.Set(x, h, z, top);
        }
        return true;
    }

    /// <summary>
    /// Paints <paramref name="biome"/> on the brush's columns: the biome map, and the ground's top block (with the two
    /// layers under it) where it is earth. A column already that biome with that ground is left as it is.
    /// </summary>
    public static int Paint(RegionMap map, int cx, int cz, int radius, Biome biome)
    {
        var w = map.World;
        var top = SurfaceOf(biome);
        int changed = 0;
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
        {
            int g = GroundHeight(w, x, z);
            bool any = false;
            if (map.BiomeAt(x, z) != biome) { map.SetBiome(x, z, biome); any = true; }
            if (g > 0 && IsEarth(w.Get(x, g, z)) && w.Get(x, g, z) != top)
            {
                w.Set(x, g, z, top);
                for (int y = g - 1; y >= g - 2 && y > 0; y--)
                    if (IsEarth(w.Get(x, y, z))) w.Set(x, y, z, Under(top));
                any = true;
            }
            if (any) changed++;
        }
        return changed;
    }

    /// <summary>Fills the open air over the brush's columns with water up to the sea level (see <see cref="WaterLevel"/>).</summary>
    public static int Flood(RegionMap map, int cx, int cz, int radius)
    {
        var w = map.World;
        int sea = WaterLevel(map), changed = 0;
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
        {
            bool any = false;
            for (int y = GroundHeight(w, x, z) + 1; y <= sea; y++)
                if (w.Get(x, y, z) == BlockType.Air || IsTree(w.Get(x, y, z))) { w.Set(x, y, z, BlockType.Water); any = true; }
            if (any) changed++;
        }
        return changed;
    }

    /// <summary>Takes every block of water out of the brush's columns.</summary>
    public static int Drain(RegionMap map, int cx, int cz, int radius)
    {
        var w = map.World;
        int changed = 0;
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
        {
            bool any = false;
            for (int y = 1; y < w.SizeY; y++)
                if (w.Get(x, y, z) == BlockType.Water) { w.Set(x, y, z, BlockType.Air); any = true; }
            if (any) changed++;
        }
        return changed;
    }

    /// <summary>
    /// Plants trees of each column's biome in the brush (see <see cref="TreeFor"/>): about <paramref name="per100"/> in
    /// every hundred columns, never closer than three trunks' widths to another trunk, only on dry grass, soil, mud or
    /// gloom moss with open air over it, and a bigger tree's trunk (see <see cref="VoxelWorld.TreeScale"/>) only on
    /// ground that is level under it. Which columns get one is a hash of the column and the map's seed. Returns how
    /// many trees were planted.
    /// </summary>
    public static int Plant(RegionMap map, int cx, int cz, int radius, int per100)
    {
        var w = map.World;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale), gap = 3 * s, sea = WaterLevel(map), planted = 0;
        per100 = Math.Clamp(per100, 1, 100);
        foreach (var (bx, bz, _) in Brush(map, cx, cz, radius))
        {
            var (x, z, _) = Trees.Footprint(w, bx, bz);
            if (x != bx || z != bz) continue; // one try for each trunk square
            uint h = DeterministicRandom.Hash(x, z, map.Seed + 389);
            if (h % 100 >= (uint)per100 * (uint)(s * s)) continue;
            int g = GroundHeight(w, x, z);
            if (g <= sea || g + 14 * s >= w.SizeY || !LevelUnder(w, x, z, s, g)) continue;
            if (TrunkNear(w, x, z, gap, g)) continue;
            var kind = TreeFor(map.BiomeAt(x, z), (int)(h >> 8 & 0x7F) % 100);
            if (Trees.Grow(w, x, g, z, 4 + (int)(h >> 16 & 1), (int)(h >> 17 & 3), kind, map.Seed)) planted++;
        }
        return planted;
    }

    /// <summary>True if every column of an s-square trunk at (x, z) is dry plantable ground at height g, with air over it.</summary>
    private static bool LevelUnder(VoxelWorld w, int x, int z, int s, int g)
    {
        for (int dz = 0; dz < s; dz++)
        for (int dx = 0; dx < s; dx++)
        {
            int px = x + dx, pz = z + dz;
            if (!w.InBounds(px, g + 1, pz)) return false;
            if (w.Get(px, g, pz) is not (BlockType.Grass or BlockType.Soil or BlockType.Mud or BlockType.Gloom)) return false;
            if (w.Get(px, g + 1, pz) != BlockType.Air) return false;
        }
        return true;
    }

    /// <summary>True if a trunk stands within <paramref name="gap"/> columns of (x, z), just over ground level g.</summary>
    private static bool TrunkNear(VoxelWorld w, int x, int z, int gap, int g)
    {
        for (int dz = -gap; dz <= gap; dz++)
        for (int dx = -gap; dx <= gap; dx++)
        {
            int nx = x + dx, nz = z + dz;
            if (nx < 0 || nz < 0 || nx >= w.SizeX || nz >= w.SizeZ) continue;
            for (int y = Math.Max(1, g - 3); y <= Math.Min(w.SizeY - 1, g + 4); y++)
                if (BlockInfo.IsTrunk(w.Get(nx, y, nz))) return true;
        }
        return false;
    }

    /// <summary>
    /// Clears the trees off the brush's columns: every trunk and crown block in them, then the leaves round the brush
    /// that no trunk is left to hold (none within three trunks' widths), so no crown is left hanging in the air.
    /// Berry bushes stay. Returns how many columns lost a block.
    /// </summary>
    public static int ClearTrees(RegionMap map, int cx, int cz, int radius)
    {
        var w = map.World;
        radius = Math.Clamp(radius, 0, MaxBrush);
        int changed = 0;
        foreach (var (x, z, _) in Brush(map, cx, cz, radius))
            if (ClearColumn(w, x, z)) changed++;
        if (changed == 0) return 0;
        // Leaves left round the brush with no trunk near them.
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale), reach = 3 * s, ring = radius + reach;
        int x0 = Math.Max(0, cx - ring - reach), x1 = Math.Min(w.SizeX - 1, cx + ring + reach);
        int z0 = Math.Max(0, cz - ring - reach), z1 = Math.Min(w.SizeZ - 1, cz + ring + reach);
        int width = x1 - x0 + 1, depth = z1 - z0 + 1;
        if (width <= 0 || depth <= 0) return changed;
        var trunk = new bool[width * depth];
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            for (int y = 1; y < w.SizeY; y++)
                if (BlockInfo.IsTrunk(w.Get(x, y, z))) { trunk[(z - z0) * width + x - x0] = true; break; }
        for (int z = Math.Max(0, cz - ring); z <= Math.Min(w.SizeZ - 1, cz + ring); z++)
        for (int x = Math.Max(0, cx - ring); x <= Math.Min(w.SizeX - 1, cx + ring); x++)
        {
            bool held = false;
            for (int dz = -reach; dz <= reach && !held; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                int nx = x + dx - x0, nz = z + dz - z0;
                if (nx >= 0 && nz >= 0 && nx < width && nz < depth && trunk[nz * width + nx]) { held = true; break; }
            }
            if (held) continue;
            bool any = false;
            for (int y = 1; y < w.SizeY; y++)
                if (BlockInfo.IsLeaves(w.Get(x, y, z))) { w.Set(x, y, z, BlockType.Air); any = true; }
            if (any) changed++;
        }
        return changed;
    }

    private static bool ClearColumn(VoxelWorld w, int x, int z)
    {
        bool any = false;
        for (int y = 1; y < w.SizeY; y++)
            if (IsTree(w.Get(x, y, z))) { w.Set(x, y, z, BlockType.Air); any = true; }
        return any;
    }

    /// <summary>
    /// Puts player <paramref name="player"/>'s start at column (x, z), in place of any start it had: a flat clearing of
    /// grass <see cref="StartClearing"/> columns round it, at the ground's height there, cleared of trees and water. False
    /// (and nothing changed) for a player outside 0 to <see cref="RegionGenerator.MaxStarts"/> - 1, a clearing that would
    /// not fit on the map, or ground at or under the sea level.
    /// </summary>
    public static bool PlaceStart(RegionMap map, int player, int x, int z)
    {
        var w = map.World;
        int r = StartClearing;
        if (player < 0 || player >= RegionGenerator.MaxStarts) return false;
        if (x - r - 1 < 0 || z - r - 1 < 0 || x + r + 1 >= w.SizeX || z + r + 1 >= w.SizeZ) return false;
        int g = Math.Min(GroundHeight(w, x, z), MaxGround(map));
        if (g <= WaterLevel(map)) return false;
        ClearTrees(map, x, z, r + 1);
        foreach (var (cx, cz, _) in Brush(map, x, z, r))
        {
            map.SetBiome(cx, cz, Biome.Grassland);
            for (int y = 1; y < w.SizeY; y++)
                if (w.Get(cx, y, cz) is BlockType.Water or BlockType.BerryBush or BlockType.Herb) w.Set(cx, y, cz, BlockType.Air);
            SetGround(map, cx, cz, g);
            for (int y = g; y >= g - 2 && y > 0; y--) w.Set(cx, y, cz, y == g ? BlockType.Grass : BlockType.Soil);
        }
        RemoveStart(map, player);
        int at = map.Starts.FindIndex(s => s.Player > player);
        var start = new StartArea(player, x, g, z);
        if (at < 0) map.Starts.Add(start); else map.Starts.Insert(at, start);
        return true;
    }

    /// <summary>Takes player <paramref name="player"/>'s start off the map (the ground stays as it is). False if it had none.</summary>
    public static bool RemoveStart(RegionMap map, int player) => map.Starts.RemoveAll(s => s.Player == player) > 0;

    /// <summary>
    /// What stops a match being played on this map, in words, or none: fewer than two starts, starts that do not run
    /// 0, 1, 2 and so on (every side of a match has the next start), a start not on dry ground, or two starts closer
    /// than <see cref="MinStartGap"/> columns.
    /// </summary>
    public static List<string> Problems(RegionMap map)
    {
        var problems = new List<string>();
        var w = map.World;
        if (map.Starts.Count < 2) problems.Add($"A map needs at least 2 starts; this one has {map.Starts.Count}.");
        for (int i = 0; i < map.Starts.Count; i++)
            if (map.Starts[i].Player != i)
            {
                problems.Add($"Player {i + 1} has no start, but player {map.Starts[i].Player + 1} has: the starts go 1, 2, 3 and so on.");
                break;
            }
        foreach (var s in map.Starts)
        {
            if (!w.InBounds(s.X, s.Y, s.Z) || !BlockInfo.CanStandOn(w.Get(s.X, s.Y, s.Z)) || w.Get(s.X, s.Y + 1, s.Z) != BlockType.Air)
                problems.Add($"Player {s.Player + 1}'s start is not on open dry ground: set it again.");
        }
        for (int i = 0; i < map.Starts.Count; i++)
        for (int j = i + 1; j < map.Starts.Count; j++)
        {
            var a = map.Starts[i];
            var b = map.Starts[j];
            if (Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Z - b.Z)) < MinStartGap)
                problems.Add($"Player {a.Player + 1}'s and player {b.Player + 1}'s starts are closer than {MinStartGap} columns.");
        }
        return problems;
    }

    /// <summary>
    /// A new, flat map: grassland a few blocks over the sea level everywhere, soil over stone over bedrock, with no
    /// starts. Trees grow at <paramref name="treeScale"/> (see <see cref="VoxelWorld.TreeScale"/>).
    /// </summary>
    public static RegionMap Flat(ulong seed, int sizeX, int sizeY, int sizeZ, int treeScale = RegionGenerator.DefaultTreeScale)
    {
        var world = new VoxelWorld(sizeX, sizeY, sizeZ) { TreeScale = Math.Clamp(treeScale, 1, Trees.MaxScale) };
        var map = new RegionMap(seed, world);
        int g = Math.Min(RegionGenerator.WaterLevel(sizeY) + 4, sizeY - 1 - Headroom);
        for (int z = 0; z < sizeZ; z++)
        for (int x = 0; x < sizeX; x++)
        {
            map.SetBiome(x, z, Biome.Grassland);
            for (int y = 0; y <= g; y++)
                world.Set(x, y, z, y == 0 ? BlockType.Bedrock : y == g ? BlockType.Grass : g - y < 3 ? BlockType.Soil : BlockType.Stone);
        }
        return map;
    }

    /// <summary>
    /// Every block and biome of the columns round (cx, cz) a brush of <paramref name="radius"/> can change (with the
    /// leaves round it that clearing trees may take), and the map's starts, to put back with <see cref="Restore"/>.
    /// </summary>
    public static MapPatch Capture(RegionMap map, int cx, int cz, int radius)
    {
        var w = map.World;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale);
        int reach = Math.Clamp(radius, 0, Math.Max(MaxBrush, StartClearing + 1)) + 3 * s + 1;
        int x0 = Math.Max(0, cx - reach), x1 = Math.Min(w.SizeX - 1, cx + reach);
        int z0 = Math.Max(0, cz - reach), z1 = Math.Min(w.SizeZ - 1, cz + reach);
        var patch = new MapPatch { X0 = x0, Z0 = z0, Width = Math.Max(0, x1 - x0 + 1), Depth = Math.Max(0, z1 - z0 + 1) };
        patch.Blocks = new BlockType[patch.Width * patch.Depth * w.SizeY];
        patch.Biomes = new Biome[patch.Width * patch.Depth];
        int i = 0;
        for (int z = 0; z < patch.Depth; z++)
        for (int x = 0; x < patch.Width; x++)
        {
            patch.Biomes[z * patch.Width + x] = map.BiomeAt(x0 + x, z0 + z);
            for (int y = 0; y < w.SizeY; y++) patch.Blocks[i++] = w.Get(x0 + x, y, z0 + z);
        }
        patch.Starts = map.Starts.ToArray();
        return patch;
    }

    /// <summary>Puts back what <see cref="Capture"/> kept: only blocks that differ are set, so unchanged chunks stay as they are.</summary>
    public static void Restore(RegionMap map, MapPatch patch)
    {
        var w = map.World;
        int i = 0;
        for (int z = 0; z < patch.Depth; z++)
        for (int x = 0; x < patch.Width; x++)
        {
            int px = patch.X0 + x, pz = patch.Z0 + z;
            var biome = patch.Biomes[z * patch.Width + x];
            if (map.BiomeAt(px, pz) != biome) map.SetBiome(px, pz, biome);
            for (int y = 0; y < w.SizeY; y++)
            {
                var b = patch.Blocks[i++];
                if (w.Get(px, y, pz) != b) w.Set(px, y, pz, b);
            }
        }
        map.Starts.Clear();
        map.Starts.AddRange(patch.Starts);
    }
}
