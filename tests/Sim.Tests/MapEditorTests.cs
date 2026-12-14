using System;
using System.IO;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The map editor's rules (issue #389): brush tools, starts, the map check, saving, and matches on handmade maps.</summary>
public class MapEditorTests
{
    private static RegionMap Flat() => MapEditor.Flat(5, 96, 48, 96, treeScale: 1);

    private static int Ground(RegionMap map, int x, int z) => MapEditor.GroundHeight(map.World, x, z);

    [Fact]
    public void FlatMapIsGrassOverSoilOverStone()
    {
        var map = Flat();
        int g = MapEditor.WaterLevel(map) + 4;
        Assert.Equal(g, Ground(map, 10, 10));
        Assert.Equal(BlockType.Grass, map.World.Get(10, g, 10));
        Assert.Equal(BlockType.Soil, map.World.Get(10, g - 1, 10));
        Assert.Equal(BlockType.Stone, map.World.Get(10, g - 4, 10));
        Assert.Equal(BlockType.Bedrock, map.World.Get(10, 0, 10));
        Assert.Equal(Biome.Grassland, map.BiomeAt(50, 50));
        Assert.Empty(map.Starts);
    }

    [Fact]
    public void RaiseLiftsTheMiddleMostAndTheRimLess()
    {
        var map = Flat();
        int g = Ground(map, 48, 48);
        Assert.True(MapEditor.Apply(map, MapTool.Raise, 48, 48, 8, 4) > 0);
        Assert.Equal(g + 4, Ground(map, 48, 48));
        Assert.Equal(g + 4, Ground(map, 52, 48)); // within half the radius
        int slope = Ground(map, 55, 48) - g;
        Assert.InRange(slope, 1, 3);
        Assert.InRange(Ground(map, 56, 48) - g, 0, slope);
        Assert.Equal(g, Ground(map, 58, 48)); // outside the brush
        // The new ground has grass on top, soil under it and stone below; the old grass is buried as soil.
        Assert.Equal(BlockType.Grass, map.World.Get(48, g + 4, 48));
        Assert.Equal(BlockType.Soil, map.World.Get(48, g + 3, 48));
        Assert.Equal(BlockType.Stone, map.World.Get(48, g + 1, 48));
        Assert.Equal(BlockType.Soil, map.World.Get(48, g, 48));
    }

    [Fact]
    public void LowerDigsDownAndKeepsGrassOnTop()
    {
        var map = Flat();
        int g = Ground(map, 48, 48);
        MapEditor.Apply(map, MapTool.Lower, 48, 48, 4, 3);
        Assert.Equal(g - 3, Ground(map, 48, 48));
        Assert.Equal(BlockType.Grass, map.World.Get(48, g - 3, 48));
        Assert.Equal(BlockType.Air, map.World.Get(48, g, 48));
    }

    [Fact]
    public void GroundStaysBetweenBedrockAndTheHeadroom()
    {
        var map = Flat();
        for (int i = 0; i < 20; i++) MapEditor.Apply(map, MapTool.Raise, 30, 30, 0, 10);
        Assert.Equal(MapEditor.MaxGround(map), Ground(map, 30, 30));
        for (int i = 0; i < 20; i++) MapEditor.Apply(map, MapTool.Lower, 30, 30, 0, 10);
        Assert.Equal(1, Ground(map, 30, 30));
        Assert.Equal(BlockType.Bedrock, map.World.Get(30, 0, 30));
    }

    [Fact]
    public void LevelSetsEveryColumnToOneHeight()
    {
        var map = Flat();
        MapEditor.Apply(map, MapTool.Raise, 40, 40, 6, 5);
        MapEditor.Apply(map, MapTool.Level, 40, 40, 10, 20);
        for (int dx = -10; dx <= 10; dx++) Assert.Equal(20, Ground(map, 40 + dx, 40));
    }

    [Fact]
    public void SmoothEvensOutAStep()
    {
        var map = Flat();
        int g = Ground(map, 40, 40);
        MapEditor.Level(map, 40, 40, 0, g + 8); // a lone spire
        MapEditor.Apply(map, MapTool.Smooth, 40, 40, 3);
        int top = Ground(map, 40, 40);
        Assert.InRange(top, g + 1, g + 7);
        Assert.Equal(0, MapEditor.Apply(map, MapTool.Smooth, 70, 70, 3)); // flat ground stays as it is
    }

    [Fact]
    public void LoweringUnderWaterLetsTheWaterIn()
    {
        var map = Flat();
        int sea = MapEditor.WaterLevel(map);
        MapEditor.Level(map, 48, 48, 6, sea - 3);
        Assert.Equal(BlockType.Air, map.World.Get(48, sea, 48)); // a dry pit: nothing flooded it yet
        Assert.True(MapEditor.Apply(map, MapTool.Flood, 48, 48, 6) > 0);
        for (int y = sea - 2; y <= sea; y++) Assert.Equal(BlockType.Water, map.World.Get(48, y, 48));
        Assert.Equal(BlockType.Air, map.World.Get(48, sea + 1, 48));
        // Digging deeper under the water keeps it full; draining empties it.
        MapEditor.Apply(map, MapTool.Lower, 48, 48, 0, 2);
        Assert.Equal(BlockType.Water, map.World.Get(48, sea - 3, 48));
        MapEditor.Apply(map, MapTool.Drain, 48, 48, 6);
        Assert.Equal(BlockType.Air, map.World.Get(48, sea, 48));
        Assert.Equal(BlockType.Air, map.World.Get(48, sea - 3, 48));
    }

    [Fact]
    public void FloodLeavesHighGroundDry()
    {
        var map = Flat();
        Assert.Equal(0, MapEditor.Apply(map, MapTool.Flood, 48, 48, 6));
    }

    [Fact]
    public void PaintSetsTheBiomeAndItsGround()
    {
        var map = Flat();
        int g = Ground(map, 20, 20);
        MapEditor.Apply(map, MapTool.Paint, 20, 20, 3, biome: Biome.Swamp);
        Assert.Equal(Biome.Swamp, map.BiomeAt(20, 20));
        Assert.Equal(BlockType.Mud, map.World.Get(20, g, 20));
        Assert.Equal(BlockType.Mud, map.World.Get(20, g - 1, 20));
        MapEditor.Apply(map, MapTool.Paint, 20, 20, 3, biome: Biome.Wilds);
        Assert.Equal(BlockType.Gloom, map.World.Get(20, g, 20));
        MapEditor.Apply(map, MapTool.Paint, 20, 20, 3, biome: Biome.Beach);
        Assert.Equal(BlockType.Sand, map.World.Get(20, g, 20));
        Assert.Equal(Biome.Grassland, map.BiomeAt(25, 20));
        Assert.Equal(0, MapEditor.Apply(map, MapTool.Paint, 20, 20, 3, biome: Biome.Beach));
    }

    [Fact]
    public void PlantGrowsSpacedTreesOfTheBiomeAndTheSameOnesEachTime()
    {
        var a = Flat();
        var b = Flat();
        MapEditor.Apply(a, MapTool.Paint, 48, 48, 20, biome: Biome.Hills);
        MapEditor.Apply(b, MapTool.Paint, 48, 48, 20, biome: Biome.Hills);
        int planted = MapEditor.Apply(a, MapTool.Plant, 48, 48, 20, 10);
        Assert.True(planted >= 5, $"only {planted} trees");
        Assert.Equal(planted, MapEditor.Apply(b, MapTool.Plant, 48, 48, 20, 10));
        Assert.Equal(a.ComputeHash(), b.ComputeHash());
        // Hills grow pines, and no two trunks stand within three columns.
        var trunks = (from z in Enumerable.Range(0, 96) from x in Enumerable.Range(0, 96)
                      where BlockInfo.IsTrunk(a.World.Get(x, Ground(a, x, z) + 1, z)) select (x, z)).ToList();
        Assert.Equal(planted, trunks.Count);
        Assert.All(trunks, t => Assert.Equal(BlockType.PineWood, a.World.Get(t.x, Ground(a, t.x, t.z) + 1, t.z)));
        foreach (var p in trunks)
        foreach (var q in trunks)
            if (p != q) Assert.True(Math.Max(Math.Abs(p.x - q.x), Math.Abs(p.z - q.z)) > 3);
        // Planting again adds none where they already stand close.
        Assert.Equal(0, MapEditor.Apply(a, MapTool.Plant, 48, 48, 20, 10));
    }

    [Fact]
    public void ClearTreesTakesTrunksAndTheirCrowns()
    {
        var map = Flat();
        int g = Ground(map, 48, 48);
        Assert.True(Trees.Grow(map.World, 48, g, 48, 5, 0, TreeKind.Broadleaf, map.Seed));
        Assert.True(MapEditor.Apply(map, MapTool.ClearTrees, 48, 48, 0) > 0); // a brush of one column, on the trunk
        for (int z = 40; z <= 56; z++)
        for (int x = 40; x <= 56; x++)
        for (int y = g + 1; y < 48; y++)
            Assert.False(MapEditor.IsTree(map.World.Get(x, y, z)), $"tree block left at {x},{y},{z}");
    }

    [Fact]
    public void RaisingUnderATreeClearsIt()
    {
        var map = Flat();
        int g = Ground(map, 48, 48);
        Trees.Grow(map.World, 48, g, 48, 5, 0, TreeKind.Pine, map.Seed);
        MapEditor.Apply(map, MapTool.Raise, 48, 48, 2, 2);
        Assert.Equal(g + 2, Ground(map, 48, 48));
        Assert.Equal(BlockType.Air, map.World.Get(48, g + 3, 48));
    }

    [Fact]
    public void PlaceStartMakesAFlatGrassClearing()
    {
        var map = Flat();
        MapEditor.Apply(map, MapTool.Raise, 30, 30, 10, 3);
        MapEditor.Apply(map, MapTool.Paint, 30, 30, 10, biome: Biome.Swamp);
        int g = Ground(map, 30, 30);
        Assert.True(MapEditor.PlaceStart(map, 0, 30, 30));
        Assert.Equal(new StartArea(0, 30, g, 30), Assert.Single(map.Starts));
        foreach (var (x, z, _) in MapEditor.Brush(map, 30, 30, MapEditor.StartClearing))
        {
            Assert.Equal(g, Ground(map, x, z));
            Assert.Equal(BlockType.Grass, map.World.Get(x, g, z));
            Assert.Equal(Biome.Grassland, map.BiomeAt(x, z));
        }
        // Setting it again moves it; a start too near the edge, under water or for no player is refused.
        Assert.True(MapEditor.PlaceStart(map, 0, 60, 60));
        Assert.Equal((60, 60), (Assert.Single(map.Starts).X, map.Starts[0].Z));
        Assert.False(MapEditor.PlaceStart(map, 1, 3, 50));
        Assert.False(MapEditor.PlaceStart(map, -1, 50, 50));
        Assert.False(MapEditor.PlaceStart(map, RegionGenerator.MaxStarts, 50, 50));
        MapEditor.Level(map, 30, 70, 4, MapEditor.WaterLevel(map));
        Assert.False(MapEditor.PlaceStart(map, 1, 30, 70));
        Assert.True(MapEditor.RemoveStart(map, 0));
        Assert.Empty(map.Starts);
    }

    [Fact]
    public void StartsAreKeptInPlayerOrder()
    {
        var map = Flat();
        Assert.True(MapEditor.PlaceStart(map, 2, 20, 20));
        Assert.True(MapEditor.PlaceStart(map, 0, 75, 75));
        Assert.True(MapEditor.PlaceStart(map, 1, 20, 75));
        Assert.Equal(new[] { 0, 1, 2 }, map.Starts.Select(s => s.Player));
    }

    [Fact]
    public void ProblemsSayWhatStopsAMatch()
    {
        var map = Flat();
        Assert.Contains(MapEditor.Problems(map), p => p.Contains("at least 2 starts"));
        MapEditor.PlaceStart(map, 0, 20, 20);
        MapEditor.PlaceStart(map, 2, 75, 75);
        Assert.Contains(MapEditor.Problems(map), p => p.Contains("Player 2 has no start"));
        MapEditor.PlaceStart(map, 1, 40, 25);
        Assert.Contains(MapEditor.Problems(map), p => p.Contains("closer than"));
        MapEditor.PlaceStart(map, 1, 20, 75);
        Assert.Empty(MapEditor.Problems(map));
        // A start buried by raising the ground over it is no longer on open ground.
        MapEditor.Level(map, 20, 75, 0, map.Starts[1].Y + 3);
        Assert.Contains(MapEditor.Problems(map), p => p.Contains("Player 2's start"));
    }

    [Fact]
    public void UndoPutsBackBlocksBiomesAndStarts()
    {
        var map = Flat();
        MapEditor.PlaceStart(map, 0, 20, 20);
        var before = Bytes(map); // the saved map: undo may leave a chunk of air where there was none
        var patch = MapEditor.Capture(map, 48, 48, 10);
        MapEditor.Apply(map, MapTool.Raise, 48, 48, 10, 5);
        MapEditor.Apply(map, MapTool.Paint, 48, 48, 10, biome: Biome.Wilds);
        MapEditor.Apply(map, MapTool.Plant, 48, 48, 10, 20);
        MapEditor.RemoveStart(map, 0);
        Assert.NotEqual(before, Bytes(map));
        MapEditor.Restore(map, patch);
        Assert.Equal(before, Bytes(map));
    }

    [Fact]
    public void SavedMapsKeepTheirTreeSize()
    {
        var map = MapEditor.Flat(9, 64, 48, 64, treeScale: 2);
        var ms = new MemoryStream();
        map.Save(ms);
        ms.Position = 0;
        var loaded = RegionMap.Load(ms);
        Assert.Equal(2, loaded.World.TreeScale);
        Assert.Equal(map.ComputeHash(), loaded.ComputeHash());
    }

    /// <summary>A playable handmade map: two starts on a flat field with a lake and a wood between them.</summary>
    private static RegionMap Handmade()
    {
        var map = MapEditor.Flat(11, 128, 48, 128, treeScale: 1);
        MapEditor.Level(map, 64, 64, 12, MapEditor.WaterLevel(map) - 3);
        MapEditor.Flood(map, 64, 64, 12);
        MapEditor.Plant(map, 64, 30, 14, 12);
        Assert.True(MapEditor.PlaceStart(map, 0, 24, 64));
        Assert.True(MapEditor.PlaceStart(map, 1, 104, 64));
        Assert.Empty(MapEditor.Problems(map));
        return map;
    }

    private static byte[] Bytes(RegionMap map)
    {
        var ms = new MemoryStream();
        map.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void AMatchOnAHandmadeMapReplaysTheSame()
    {
        var bytes = Bytes(Handmade());
        ulong hash = RegionMap.Load(new MemoryStream(bytes)).ComputeHash();
        var old = CommandLog.MapLoader;
        CommandLog.MapLoader = name => name == "lake_field" ? RegionMap.Load(new MemoryStream(bytes)) : null;
        try
        {
            var log = CommandLog.UsualStart(11, 128, 48, 128, players: 2, mapName: "lake_field", mapHash: hash);
            log.Ticks = 300;
            var text = log.ToString();
            Assert.Contains($"map lake_field {hash:x16}", text);
            var copy = CommandLog.Parse(text);
            Assert.Equal(("lake_field", hash), (copy.MapName, copy.MapHash));

            var sim = copy.CreateSimulation();
            Assert.Equal(2, sim.Match.Players.Count);
            Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Id == "town_hall");
            var a = MatchReplay.Run(log, 100);
            var b = MatchReplay.Run(copy, 100);
            Assert.Equal(-1, MatchReplay.FirstMismatch(a, b));
        }
        finally { CommandLog.MapLoader = old; }
    }

    [Fact]
    public void AChangedOrMissingMapIsNotPlayedBack()
    {
        var map = Handmade();
        var log = CommandLog.UsualStart(11, 128, 48, 128, mapName: "lake_field", mapHash: map.ComputeHash() ^ 1);
        var old = CommandLog.MapLoader;
        try
        {
            var bytes = Bytes(map);
            CommandLog.MapLoader = _ => RegionMap.Load(new MemoryStream(bytes));
            Assert.Contains("changed", Assert.Throws<InvalidOperationException>(() => log.CreateSimulation()).Message);
            CommandLog.MapLoader = _ => null;
            Assert.Contains("not in the maps folder", Assert.Throws<InvalidOperationException>(() => log.CreateSimulation()).Message);
        }
        finally { CommandLog.MapLoader = old; }
        Assert.Throws<FormatException>(() => CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nmap ../x 00\n"));
        Assert.True(CommandLog.IsMapName("River_fork-2"));
        Assert.False(CommandLog.IsMapName("a b"));
    }
}
