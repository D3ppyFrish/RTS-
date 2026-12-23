using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The shortcuts that keep big matches quick (issue: big battles running smoothly): they must give the same results
/// as the slow way, and the battle bench must replay.
/// </summary>
public class PerformanceTests
{
    private static int Slow(VoxelWorld w, int cx, int cz, BlockType type)
    {
        int n = 0;
        for (int y = 0; y < w.SizeY; y++)
        for (int z = cz * VoxelWorld.ChunkSize; z < (cz + 1) * VoxelWorld.ChunkSize && z < w.SizeZ; z++)
        for (int x = cx * VoxelWorld.ChunkSize; x < (cx + 1) * VoxelWorld.ChunkSize && x < w.SizeX; x++)
            if (w.Get(x, y, z) == type) n++;
        return n;
    }

    [Fact]
    public void BlockCountsByColumnOfChunksStayExactAsBlocksChange()
    {
        var w = new VoxelWorld(40, 24, 36);
        for (int x = 0; x < 40; x++)
        for (int z = 0; z < 36; z++)
        for (int y = 0; y < 4; y++) w.Set(x, y, z, BlockType.Stone);
        w.CountByColumn();
        Assert.Equal(16 * 16 * 4, w.CountInColumn(0, 0, BlockType.Stone));
        var rng = new DeterministicRandom(7);
        BlockType[] kinds = { BlockType.Air, BlockType.Wood, BlockType.Stone, BlockType.IronOre, BlockType.BerryBush };
        for (int k = 0; k < 4000; k++)
            w.Set(rng.Range(0, 40), rng.Range(0, 24), rng.Range(0, 36), kinds[rng.Range(0, kinds.Length)]);
        var copy = w.Clone();
        copy.Set(1, 10, 1, BlockType.GoldOre);
        foreach (var world in new[] { w, copy })
            for (int cz = 0; cz < world.ChunksZ; cz++)
            for (int cx = 0; cx < world.ChunksX; cx++)
                foreach (var type in new[] { BlockType.Wood, BlockType.Stone, BlockType.IronOre, BlockType.BerryBush, BlockType.GoldOre })
                    Assert.Equal(Slow(world, cx, cz, type), world.CountInColumn(cx, cz, type));
    }

    [Fact]
    public void ASimulationCountsItsWorldsBlocksFromTheStart()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(48, 24, 48));
        Assert.Equal(Slow(sim.World, 1, 1, BlockType.Grass), sim.World.CountInColumn(1, 1, BlockType.Grass));
    }

    [Fact]
    public void TheBattleBenchGivesTownsAndArmiesAndReplaysTheSame()
    {
        var log = BattleBench.Generate(5, 256, 64, 256, 200, out int buildings, out int army, out _, players: 2, soldiers: 12);
        Assert.True(log.TestMode);
        Assert.True(buildings > 6, $"only {buildings} buildings");
        Assert.True(army >= 12, $"only {army} soldiers");
        var replay = CommandLog.Parse(log.ToString());
        var a = MatchReplay.Run(replay, 100);
        var b = MatchReplay.Run(replay, 100);
        Assert.Equal(-1, MatchReplay.FirstMismatch(a, b));
    }
}
