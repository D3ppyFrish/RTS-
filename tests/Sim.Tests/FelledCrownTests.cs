using System;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Felling a tree takes its whole crown: no leaves are left hanging in the air, even where crowns of a close-grown
/// wood touched and the trees come down one after another (#312).
/// </summary>
public class FelledCrownTests
{
    private const int Ground = 3;

    private static readonly (int, int, int)[] Faces = { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };

    /// <summary>Leaves resting on nothing but other leaves: all leaves, less those joined (face to face) to a solid block.</summary>
    private static int LooseLeaves(VoxelWorld w)
    {
        var held = new System.Collections.Generic.HashSet<(int, int, int)>();
        var open = new System.Collections.Generic.Queue<(int X, int Y, int Z)>();
        for (int y = 0; y < w.SizeY; y++)
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
        {
            if (!BlockInfo.IsLeaves(w.Get(x, y, z))) continue;
            foreach (var (dx, dy, dz) in Faces)
            {
                if (!w.InBounds(x + dx, y + dy, z + dz)) continue;
                var b = w.Get(x + dx, y + dy, z + dz);
                if (BlockInfo.IsLeaves(b) || !BlockInfo.IsSolid(b)) continue;
                if (held.Add((x, y, z))) open.Enqueue((x, y, z));
                break;
            }
        }
        while (open.Count > 0)
        {
            var (x, y, z) = open.Dequeue();
            foreach (var (dx, dy, dz) in Faces)
                if (w.InBounds(x + dx, y + dy, z + dz) && BlockInfo.IsLeaves(w.Get(x + dx, y + dy, z + dz)) && held.Add((x + dx, y + dy, z + dz)))
                    open.Enqueue((x + dx, y + dy, z + dz));
        }
        return Leaves(w) - held.Count;
    }

    [Fact]
    public void ALeafPatchIsLooseOnlyWhenNothingSolidHoldsItUp()
    {
        var w = TestWorlds.Flat(16, 12, 16, Ground);
        w.Set(5, 6, 5, BlockType.Leaves); w.Set(6, 6, 5, BlockType.Leaves);
        Assert.True(Harvest.Loose(w, 5, 6, 5));
        w.Set(6, 5, 5, BlockType.Wood);
        Assert.False(Harvest.Loose(w, 5, 6, 5)); // a trunk under the far leaf holds both
        Assert.Equal(0, LooseLeaves(w));
    }

    private static int Leaves(VoxelWorld w)
    {
        int n = 0;
        for (int y = 0; y < w.SizeY; y++)
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
            if (BlockInfo.IsLeaves(w.Get(x, y, z))) n++;
        return n;
    }

    /// <summary>Fells the tree with a trunk in column (x, z), if there is one standing there.</summary>
    private static bool Fell(VoxelWorld w, int x, int z)
    {
        for (int y = 1; y < w.SizeY; y++)
        {
            if (!BlockInfo.IsTrunk(w.Get(x, y, z))) continue;
            var (b, t) = Harvest.Span(w, x, y, z);
            Harvest.FellTree(w, x, b, t, z);
            return true;
        }
        return false;
    }

    public static TheoryData<TreeKind, int> KindsAndScales()
    {
        var d = new TheoryData<TreeKind, int>();
        foreach (TreeKind k in Enum.GetValues<TreeKind>())
            for (int s = 1; s <= Trees.MaxScale; s++) d.Add(k, s);
        return d;
    }

    [Theory]
    [MemberData(nameof(KindsAndScales))]
    public void FellingAWoodOfCloseGrownTreesOneByOneNeverLeavesLeavesHanging(TreeKind kind, int scale)
    {
        // A tight grid of trees, crowns touching and overlapping, every crown shape, felled in a jumbled order.
        int step = 3 * scale, n = 4, size = 2 * 12 * scale + n * step;
        var w = TestWorlds.Flat(size, 20 * scale + 8, size, Ground);
        w.TreeScale = scale;
        var trunks = new System.Collections.Generic.List<(int X, int Z)>();
        for (int j = 0; j < n; j++)
        for (int i = 0; i < n; i++)
        {
            int x = 12 * scale + i * step, z = 12 * scale + j * step;
            if (Trees.Grow(w, x, Ground, z, Trees.UsualTrunk - 1 + (i + j) % 2, (i + 2 * j) % Trees.CrownShapes, kind, (ulong)(i * 7 + j)))
                trunks.Add((x, z));
        }
        Assert.Equal(n * n, trunks.Count);
        Assert.True(Leaves(w) > 0);
        for (int k = 0; k < trunks.Count; k++)
        {
            var (x, z) = trunks[k * 7 % trunks.Count]; // 7 and 16 share no factor: every tree once
            Assert.True(Fell(w, x, z));
            Assert.Equal(0, LooseLeaves(w));
        }
        Assert.Equal(0, Leaves(w)); // the ground is flat and every crown stood clear of it
    }

    [Theory]
    [InlineData(7)]
    [InlineData(1234)]
    public void FellingTreesOnAGeneratedMapLeavesNoLeavesHanging(ulong seed)
    {
        var w = RegionGenerator.Generate(seed, 160, 64, 160).World;
        int felled = 0;
        // Every other tree first, then the rest: the second ones' crowns touched the first ones'.
        for (int pass = 0; pass < 2; pass++)
        {
            for (int z = 0; z < w.SizeZ; z++)
            for (int x = 0; x < w.SizeX; x++)
            {
                var (x0, z0, s) = Trees.Footprint(w, x, z);
                if (x != x0 || z != z0 || (x / s + z / s) % 2 != pass) continue;
                if (Fell(w, x, z)) felled++;
            }
            Assert.Equal(0, LooseLeaves(w));
        }
        Assert.True(felled > 50);
    }
}
