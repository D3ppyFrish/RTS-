using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

public class SiegeTowerTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // units stand at 4
    private const int Foot = Ground + 1;
    private const int CliffX = 40; // a cliff from here east, 5 levels up: units stand at 9 on top
    private const int CliffTop = Ground + 1 + 5;
    private const int Z = 32;

    /// <summary>Flat ground with a cliff 5 levels high across the map from x = 40 east: nobody climbs it.</summary>
    private static Simulation Cliff()
    {
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        TestWorlds.Box(w, CliffX, Ground + 1, 0, 63, CliffTop - 1, 63, BlockType.Stone);
        return TestWorlds.Sim(w);
    }

    /// <summary>Flat ground with player 0's wooden wall (4 high) right across the map at x = 40, and no way round it.</summary>
    private static Simulation Walled()
    {
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        var sim = TestWorlds.Sim(w);
        for (int z = 1; z < 63; z++) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("wooden_wall"), 40, z));
        foreach (int z in new[] { 0, 63 }) TestWorlds.Box(w, 40, Ground + 1, z, 40, 12, z, BlockType.Bedrock);
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);
    private static int X(Simulation sim, int id) => sim.Units.X[Index(sim, id)].FloorToInt();
    private static int Y(Simulation sim, int id) => sim.Units.Y[Index(sim, id)];

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static int Rungs(Simulation sim, int x, int z) =>
        Enumerable.Range(0, sim.World.SizeY).Count(y => sim.World.Get(x, y, z) == BlockType.Ladder);

    /// <summary>Pushes a siege tower of the player's from x = 25 to x = 39, beside what stands at x = 40, and waits for its bridge.</summary>
    private static (int Tower, Ladder Bridge) Deploy(Simulation sim, int player)
    {
        int tower = sim.SpawnUnit(player, "siege_tower", 25, Z);
        sim.Schedule(sim.Tick, new MoveCommand(player, new[] { tower }, 39, Z));
        RunUntil(sim, () => sim.Economy.TowerLadder(tower) != null, 60 * Tps, "the tower to lower its bridge");
        return (tower, sim.Economy.TowerLadder(tower)!);
    }

    [Fact]
    public void ASiegeTowerIsAMachineFromTheSiegeWorkshopThatDoesNotFight()
    {
        var sim = Cliff();
        var def = sim.Content.Unit("siege_tower");
        Assert.True(def.SiegeTower);
        Assert.True(def.Machine);
        Assert.False(def.CanAttack);
        Assert.Equal(UnitRole.Siege, def.Role);
        Assert.Equal("siege_workshop", def.TrainedAt!.Id);
        Assert.True(def.Cover > 0, "arrows hardly hurt it");
    }

    [Fact]
    public void ASiegeTowerBesideACliffLowersItsBridgeAndUnitsClimbThroughIt()
    {
        var sim = Cliff();
        int spearman = sim.SpawnUnit(0, "spearman", 25, Z + 2);
        int tower = sim.SpawnUnit(0, "siege_tower", 25, Z);
        sim.Schedule(0, new MoveCommand(0, new[] { tower }, 39, Z));
        RunUntil(sim, () => X(sim, tower) == 39 && sim.Units.Order[Index(sim, tower)] == UnitOrder.Idle, 60 * Tps, "the tower to arrive");
        Assert.Equal(Foot, Y(sim, tower));

        // Standing beside the cliff, it lowers its bridge after TowerDeployTicks, with no builders and no wood.
        Assert.Null(sim.Economy.TowerLadder(tower));
        sim.Run(EconomySystem.TowerDeployTicks + 1);
        var bridge = sim.Economy.TowerLadder(tower);
        Assert.NotNull(bridge);
        Assert.True(bridge!.Done);
        Assert.Equal((39, Z, CliffX, Z, Foot, CliffTop), (bridge.X, bridge.Z, bridge.FaceX, bridge.FaceZ, bridge.Foot, bridge.Top));
        Assert.Equal(tower, bridge.Tower);
        Assert.Equal(5, Rungs(sim, 39, Z));
        Assert.Equal(0, sim.Economy.Player(0).Spent[(int)Good.Wood]);

        // A spearman climbs through it onto the cliff top, and back down.
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { spearman }, 50, Z));
        RunUntil(sim, () => X(sim, spearman) >= 50, 30 * Tps, "the spearman to climb the tower");
        Assert.Equal(CliffTop, Y(sim, spearman));
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { spearman }, 25, Z));
        RunUntil(sim, () => X(sim, spearman) <= 25, 30 * Tps, "the spearman to climb back down");
        Assert.Equal(Foot, Y(sim, spearman));
        // The tower stood fast while the spearman went through it.
        Assert.Same(bridge, sim.Economy.TowerLadder(tower));
        Assert.Equal(39, X(sim, tower));
    }

    [Fact]
    public void NobodyThrowsATowersBridgeDownButItComesUpWhenTheTowerMoves()
    {
        var sim = Walled();
        var (tower, bridge) = Deploy(sim, 1);
        Assert.Equal(4, Rungs(sim, 39, Z));

        // A defender alone on the wall top beside it, far longer than a ladder would last.
        int defender = sim.SpawnUnit(0, "worker", 40, Z - 1);
        Assert.Equal(bridge.Top, Y(sim, defender));
        sim.Run(EconomySystem.LadderPushTicks * 3);
        Assert.Same(bridge, sim.Economy.TowerLadder(tower));
        Assert.Equal(0, bridge.Push);

        // Sent on, the bridge comes up at once.
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { tower }, 30, Z));
        sim.Run(2);
        Assert.Null(sim.Economy.TowerLadder(tower));
        Assert.Empty(sim.Economy.Ladders);
        Assert.Equal(0, Rungs(sim, 39, Z));
        Assert.Equal(0, sim.Economy.TowerDeploying(tower));
    }

    [Fact]
    public void ATowerStoppedAColumnShortRollsUpToTheFace()
    {
        var sim = Walled();
        // Left standing a column short of the wall, a little off its line: it rolls the last step up and lowers its bridge.
        int tower = sim.SpawnUnit(1, "siege_tower", 38, Z + 1);
        Assert.True(sim.Economy.TowerStepTo(38, Foot, Z + 1, out int sx, out int sz));
        Assert.Equal((39, Z + 1), (sx, sz));
        RunUntil(sim, () => sim.Economy.TowerLadder(tower) != null, 20 * Tps, "the tower to roll up and lower its bridge");
        Assert.Equal(39, X(sim, tower));
        Assert.Equal(40, sim.Economy.TowerLadder(tower)!.FaceX);
        // Two columns short, it stays where it is.
        int far = sim.SpawnUnit(1, "siege_tower", 37, Z + 6);
        sim.Run(EconomySystem.TowerDeployTicks * 2);
        Assert.Null(sim.Economy.TowerLadder(far));
        Assert.Equal(37, X(sim, far));
    }

    [Fact]
    public void ABrokenTowerTakesItsBridgeWithIt()
    {
        var sim = Walled();
        var (tower, _) = Deploy(sim, 1);
        sim.Units.Remove(tower);
        sim.Run(2);
        Assert.Empty(sim.Economy.Ladders);
        Assert.Equal(0, Rungs(sim, 39, Z));
    }

    [Fact]
    public void ATowersBridgeFallsWhenTheTopItRestsOnIsGone()
    {
        var sim = Cliff();
        var (tower, _) = Deploy(sim, 0);
        sim.World.Set(CliffX, CliffTop - 1, Z, BlockType.Air);
        sim.Run(2);
        Assert.Null(sim.Economy.TowerLadder(tower));
        Assert.Equal(0, Rungs(sim, 39, Z));
    }

    [Fact]
    public void ATowerLowersItsBridgeOnlyBesideAFaceItReaches()
    {
        var sim = Cliff();
        // On open ground, or beside a face only a climb up or too high, it never lowers a bridge.
        TestWorlds.Box(sim.World, 20, Foot, Z, 20, Foot, Z, BlockType.Stone);
        TestWorlds.Box(sim.World, 20, Foot, Z + 10, 20, Foot + Walk.MaxLadder, Z + 10, BlockType.Stone);
        int[] towers =
        {
            sim.SpawnUnit(0, "siege_tower", 10, Z),
            sim.SpawnUnit(0, "siege_tower", 19, Z),
            sim.SpawnUnit(0, "siege_tower", 19, Z + 10),
        };
        sim.Run(EconomySystem.TowerDeployTicks * 2);
        Assert.All(towers, t => Assert.Null(sim.Economy.TowerLadder(t)));
        Assert.Empty(sim.Economy.Ladders);

        // It must stand still the whole time: walking past a face does not lower it.
        int walker = sim.SpawnUnit(0, "siege_tower", 39, 5);
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { walker }, 39, 60));
        sim.Run(EconomySystem.TowerDeployTicks * 2);
        Assert.Null(sim.Economy.TowerLadder(walker));

        // Of two faces, the higher.
        Assert.True(sim.Economy.TowerFace(39, Foot, Z, out int fx, out int fz, out int top));
        Assert.Equal((CliffX, Z, CliffTop), (fx, fz, top));
        TestWorlds.Box(sim.World, 39, Foot, Z + 1, 39, Foot + 6, Z + 1, BlockType.Stone);
        Assert.True(sim.Economy.TowerFace(39, Foot, Z, out fx, out fz, out top));
        Assert.Equal((39, Z + 1, Foot + 7), (fx, fz, top));
    }

    [Fact]
    public void ASiegeTowerMustBeAMachineThatDoesNotAttack()
    {
        var files = ContentTests.Files();
        const string tower = "\"siegeTower\": true, \"cover\": 75, \"machine\": true,";
        Assert.Contains(tower, files["units.json"]);
        files["units.json"] = files["units.json"].Replace(tower, "\"siegeTower\": true, \"cover\": 75, \"damage\": 5,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("unit 'siege_tower'") && m.Contains("siegeTower"));
    }

    [Fact]
    public void TheSameInputsGiveTheSameStateWithSiegeTowers()
    {
        ulong Run()
        {
            var sim = Walled();
            int tower = sim.SpawnUnit(1, "siege_tower", 25, Z);
            int spearman = sim.SpawnUnit(1, "spearman", 25, Z + 2);
            sim.Schedule(5, new MoveCommand(1, new[] { tower }, 39, Z));
            sim.Schedule(25 * Tps, new MoveCommand(1, new[] { spearman }, 40, Z));
            sim.Run(40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
