using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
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

    // The questions the building store's cells answer, asked the slow way: every building in id order.
    private static Building? SlowAtColumn(BuildingStore store, int x, int z) => store.All.FirstOrDefault(b => b.Covers(x, z));

    private static int SlowGateOwner(BuildingStore store, int x, int z) =>
        store.All.FirstOrDefault(b => b.Def.Kind == BuildingKind.Gate && b.Covers(x, z))?.Owner ?? -1;

    private static void AssertStoreAgrees(Simulation sim)
    {
        var store = sim.Buildings;
        for (int z = 0; z < sim.World.SizeZ; z++)
        for (int x = 0; x < sim.World.SizeX; x++)
        {
            Assert.Same(SlowAtColumn(store, x, z), store.AtColumn(x, z));
            Assert.Equal(SlowGateOwner(store, x, z), store.GateOwner(x, z));
        }
        var rng = new DeterministicRandom(11);
        var near = new List<Building>();
        for (int k = 0; k < 300; k++)
        {
            int x0 = rng.Range(0, sim.World.SizeX), z0 = rng.Range(0, sim.World.SizeZ);
            int x1 = x0 + rng.Range(0, 20), z1 = z0 + rng.Range(0, 20);
            store.Near(x0, z0, x1, z1, near);
            // In id order, each once, and every building whose claim touches the box among them.
            for (int i = 1; i < near.Count; i++) Assert.True(near[i - 1].Id < near[i].Id);
            foreach (var b in store.All)
            {
                var (bx0, bz0, bx1, bz1) = b.Claim;
                if (bx0 <= x1 && bx1 >= x0 && bz0 <= z1 && bz1 >= z0) Assert.Contains(b, near);
            }
        }
    }

    [Fact]
    public void TheBuildingStoreFindsTheBuildingOnAColumnAsAWalkThroughEveryBuildingWould()
    {
        // Six big towns of every kind of building, walls and gates among them, after a battle has knocked some down.
        var log = BattleBench.Generate(5, 256, 64, 256, 600, out int buildings, out _, out _, players: 3, soldiers: 12);
        Assert.True(buildings > 20, $"only {buildings} buildings");
        MatchReplay.Run(CommandLog.Parse(log.ToString()), 600, out var sim);
        AssertStoreAgrees(sim);
    }

    [Fact]
    public void ABuildingUpgradedBiggerIsFoundOnItsNewGroundAndItsClaimMeanwhile()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 24, 64, 3));
        sim.TestMode = true;
        var db = sim.Content;
        var store = sim.Economy.PlaceFinished(0, db.Building("storehouse"), 6, 6)!;
        store.Stock[(int)Good.Wood] = store.Stock[(int)Good.Stone] = 200;
        var house = sim.Economy.PlaceFinished(0, db.Building("house"), 30, 30)!;
        var gate = sim.Economy.PlaceFinished(1, db.Building("wooden_gate"), 12, 40)!;
        Assert.Equal(1, sim.Buildings.GateOwner(gate.X, gate.Z));
        int worker = sim.SpawnUnit(0, "worker", 28, 36);
        sim.Schedule(0, new UpgradeCommand(0, new[] { worker }, house.Id));
        sim.Step();
        Assert.NotNull(house.Upgrade);
        // The ground it grows onto is claimed: nothing may go up beside it there.
        var (cx0, cz0, cx1, cz1) = house.Claim;
        Assert.Contains(house, sim.Buildings.Near(cx1, cz1, cx1, cz1, new List<Building>()));
        Assert.Equal(PlaceResult.Crowded, sim.Economy.CanPlace(0, db.Building("house"), cx1 + 1, cz0 + 1, out _));
        AssertStoreAgrees(sim);
        for (int t = 0; t < 120 * Simulation.TicksPerSecond && house.Upgrade != null; t++) sim.Step();
        Assert.Null(house.Upgrade);
        Assert.Equal("large_house", house.Def.Id);
        Assert.Same(house, sim.Buildings.AtColumn(house.MaxX, house.MaxZ));
        Assert.Same(house, sim.Buildings.AtColumn(house.X, house.Z));
        AssertStoreAgrees(sim);
        // A plan called off is gone from its ground.
        sim.Schedule(sim.Tick, new PlanCommand(0, "house", 44, 44));
        sim.Step();
        var plan = sim.Buildings.AtColumn(45, 45);
        Assert.NotNull(plan);
        Assert.True(plan!.Planned);
        AssertStoreAgrees(sim);
        sim.Schedule(sim.Tick, new CancelPlanCommand(0, plan.Id));
        sim.Step();
        Assert.Null(sim.Buildings.AtColumn(45, 45));
        AssertStoreAgrees(sim);
    }

    [Fact]
    public void TimingComputerPlayersThinkingChangesNothing()
    {
        var timings = new List<AiTimings>();
        void Time(Simulation sim, IReadOnlyList<AiPlayer> ais)
        {
            if (timings.Count > 0) return;
            foreach (var ai in ais) timings.Add(ai.Timings = new AiTimings());
        }
        var timed = AiMatch.Play(3, 256, 64, 256, 1200, levels: new[] { AiLevel.Hard, AiLevel.Normal }, watch: Time);
        var plain = AiMatch.Play(3, 256, 64, 256, 1200, levels: new[] { AiLevel.Hard, AiLevel.Normal });
        Assert.Equal(plain.Log.ToString(), timed.Log.ToString());
        Assert.Equal(2, timings.Count);
        foreach (var t in timings)
        {
            Assert.True(t.Total > 0 && t.Slowest > 0 && t.SlowestPart.Length > 0);
            Assert.Contains("economy", t.Parts.Keys);
            Assert.Contains("army", t.Parts.Keys);
            Assert.Contains("army: look", t.Parts.Keys);
        }
    }

    [Fact]
    public void TheTopBoundOfAColumnHasOnlyAirAboveIt()
    {
        var w = new VoxelWorld(40, 70, 36);
        var rng = new DeterministicRandom(7);
        for (int k = 0; k < 400; k++)
            w.Set((int)(rng.NextULong() % 40), (int)(rng.NextULong() % 70), (int)(rng.NextULong() % 36), BlockType.Stone);
        w.Set(3, 69, 3, BlockType.Grass); // the very top
        w.Set(5, 33, 5, BlockType.Grass);
        w.Set(5, 33, 5, BlockType.Air); // its chunk stays, empty
        for (int z = 0; z < 36; z++)
        for (int x = 0; x < 40; x++)
        {
            int top = -1;
            for (int y = 0; y < 70; y++) if (w.Get(x, y, z) != BlockType.Air) top = y;
            int bound = w.TopBound(x, z);
            Assert.True(bound >= top && bound < 70, $"column {x},{z}: bound {bound}, top {top}");
        }
        Assert.Equal(-1, w.TopBound(-1, 0));
        Assert.Equal(69, w.TopBound(3, 3));
    }

    [Fact]
    public void TheWalkGraphFindsLevelsHighUpAndRightUnderTheTopOfTheWorld()
    {
        var w = new VoxelWorld(32, 48, 32);
        for (int z = 0; z < 32; z++)
        for (int x = 0; x < 32; x++)
            w.Set(x, 0, z, BlockType.Stone);
        w.Set(4, 40, 4, BlockType.Stone); // a ledge high up
        w.Set(6, 45, 6, BlockType.Stone); // one under the top: no headroom at 46 and 47 is the world's top
        var g = new Rts.Sim.Units.WalkGraph(w);
        Assert.True(g.Node(4, 4, 41) >= 0);
        Assert.True(g.Node(4, 4, 1) >= 0);
        Assert.True(g.Node(6, 6, 46) >= 0); // feet at 46, head at 47 (air), as before
        Assert.True(g.Node(9, 9, 1) >= 0);
    }
}
