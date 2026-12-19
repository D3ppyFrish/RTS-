using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Scouts exploring on their own and patrolling an area, apart from the army (issue #320).</summary>
public class ScoutTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64, bool fog = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));
        sim.Fog = fog;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static (int X, int Z) At(Simulation sim, int id) =>
        (sim.Units.X[Index(sim, id)].FloorToInt(), sim.Units.Z[Index(sim, id)].FloorToInt());

    private static bool AllGridSeen(Simulation sim, int player)
    {
        for (int z = CombatSystem.ExploreGrid / 2; z < sim.World.SizeZ; z += CombatSystem.ExploreGrid)
        for (int x = CombatSystem.ExploreGrid / 2; x < sim.World.SizeX; x += CombatSystem.ExploreGrid)
            if (sim.Vision.At(player, x, z) == Sight.Unseen) return false;
        return true;
    }

    [Fact]
    public void AnExploringScoutWalksToUnseenGroundUntilItHasSeenTheMap()
    {
        var sim = Flat();
        int scout = sim.SpawnUnit(0, "pathfinder", 6, 6);
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        sim.Run(VisionSystem.UpdateTicks + 1);
        long seenAtStart = sim.Vision.SeenColumns(0);
        sim.Run(2 * Tps);
        int i = Index(sim, scout);
        Assert.Equal(CombatOrder.Explore, sim.Units.Combat[i]);
        Assert.Equal(UnitOrder.Move, sim.Units.Order[i]);

        for (int t = 0; t < 5 * 60 * Tps && sim.Units.Combat[Index(sim, scout)] == CombatOrder.Explore; t++) sim.Step();
        Assert.True(sim.Vision.SeenColumns(0) > seenAtStart * 4, $"saw {sim.Vision.SeenColumns(0)} columns, {seenAtStart} at the start");
        Assert.True(AllGridSeen(sim, 0));
        // Nothing left to see: it stands, back in the army.
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[Index(sim, scout)]);
        Assert.Equal(new[] { scout }, sim.Combat.ArmyUnits(0));
    }

    [Fact]
    public void AnExploringScoutKeepsAwayFromKnownDanger()
    {
        var sim = Flat(96);
        // An enemy tower the player has seen, from a lookout that stays put.
        var tower = sim.Economy.PlaceFinished(1, sim.Content.Building("watchtower"), 70, 47) ?? throw new InvalidOperationException("no room");
        int tx = tower.X + tower.Def.SizeX / 2, tz = tower.Z + tower.Def.SizeZ / 2;
        sim.SpawnUnit(0, "archer", 62, 48);
        int scout = sim.SpawnUnit(0, "pathfinder", 8, 8);
        sim.Run(VisionSystem.UpdateTicks + 1);
        Assert.NotEqual(Sight.Unseen, sim.Vision.At(0, tx, tz));
        sim.Schedule(sim.Tick, new ExploreCommand(0, new[] { scout }));
        var goals = new HashSet<(int, int)>();
        long reach2 = (long)CombatSystem.DangerReach * CombatSystem.DangerReach;
        for (int t = 0; t < 4 * 60 * Tps; t++)
        {
            sim.Step();
            int i = Index(sim, scout);
            if (sim.Units.Combat[i] != CombatOrder.Explore) break;
            int gx = sim.Units.DestX[i], gz = sim.Units.DestZ[i];
            if (gx < 0) continue;
            goals.Add((gx, gz));
            long d2 = (long)(gx - tx) * (gx - tx) + (long)(gz - tz) * (gz - tz);
            Assert.True(d2 > reach2, $"headed for ({gx}, {gz}), {Math.Sqrt(d2):0.0} columns from the enemy tower");
        }
        Assert.True(goals.Count > 10, $"only {goals.Count} goals");
    }

    [Fact]
    public void AnExploringScoutRunsFromWhatChasesItAndKeepsClearOfTheLairItFound()
    {
        // Wolves are faster than a pathfinder: before it ran, the pack hunted it down as it explored on past the den.
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 64, 3));
        sim.Fog = true;
        int scout = sim.SpawnUnit(0, "pathfinder", 6, 32);
        var wolves = sim.Monsters.Place(sim.Content.Unit("wolf"), 64, 8) ?? throw new InvalidOperationException("no lair");
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        long reach2 = (long)CombatSystem.DangerReach * CombatSystem.DangerReach;
        bool found = false;
        for (int t = 0; t < 90 * Tps; t++)
        {
            sim.Step();
            Assert.True(sim.Units.Exists(scout), $"the scout was killed at tick {sim.Tick}");
            int i = Index(sim, scout);
            found |= sim.Vision.At(0, wolves.X, wolves.Z) != Sight.Unseen;
            if (!found || sim.Units.Combat[i] != CombatOrder.Explore || sim.Units.DestX[i] < 0) continue;
            int gx = sim.Units.DestX[i], gz = sim.Units.DestZ[i];
            long d2 = (long)(gx - wolves.X) * (gx - wolves.X) + (long)(gz - wolves.Z) * (gz - wolves.Z);
            Assert.True(d2 > reach2, $"headed for ({gx}, {gz}), {Math.Sqrt(d2):0.0} columns from the wolves' den");
        }
        Assert.True(found);
    }

    [Fact]
    public void AnExploringScoutDoesNotStopToFight()
    {
        var sim = Flat(96);
        int scout = sim.SpawnUnit(0, "pathfinder", 8, 48);
        int foe = sim.SpawnUnit(1, "worker", 14, 48); // right by it; a soldier would cut it down
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        sim.Run(10 * Tps);
        Assert.True(sim.Units.Exists(foe));
        int i = Index(sim, scout);
        Assert.Equal(0, sim.Units.Target[i]);
        Assert.Equal(CombatOrder.Explore, sim.Units.Combat[i]);
    }

    [Fact]
    public void AnExploreGoalItCannotReachIsGivenUp()
    {
        // A pit of deep water in the middle of the map, too wide to see across from its shore.
        var w = TestWorlds.Flat(64, 16, 64, 3);
        TestWorlds.Box(w, 20, 1, 20, 44, 3, 44, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        sim.Fog = true;
        int scout = sim.SpawnUnit(0, "pathfinder", 4, 4);
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        for (int t = 0; t < 8 * 60 * Tps && sim.Units.Combat[Index(sim, scout)] == CombatOrder.Explore; t++) sim.Step();
        // It does not get stuck on the water: it ends its order once all it can get to is seen.
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[Index(sim, scout)]);
    }

    [Fact]
    public void WithoutFogThereIsNothingToExplore()
    {
        var sim = Flat(fog: false);
        int scout = sim.SpawnUnit(0, "pathfinder", 6, 6);
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        sim.Run(2);
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[Index(sim, scout)]);
    }

    [Fact]
    public void AScoutPatrollingAnAreaWalksRoundsOfIt()
    {
        var sim = Flat();
        int scout = sim.SpawnUnit(0, "pathfinder", 10, 10);
        sim.Schedule(0, new PatrolAreaCommand(0, new[] { scout }, 40, 40, 16, 16)); // corners either way round
        bool[] reached = new bool[4];
        var corners = new[] { (16, 16), (40, 16), (40, 40), (16, 40) };
        int laps = 0;
        bool wasNearFirst = false;
        for (int t = 0; t < 4 * 60 * Tps; t++)
        {
            sim.Step();
            var (x, z) = At(sim, scout);
            for (int k = 0; k < 4; k++)
                if (Math.Abs(x - corners[k].Item1) <= 2 && Math.Abs(z - corners[k].Item2) <= 2) reached[k] = true;
            bool nearFirst = Math.Abs(x - 16) <= 2 && Math.Abs(z - 16) <= 2;
            if (nearFirst && !wasNearFirst) laps++;
            wasNearFirst = nearFirst;
            // It keeps within the area (give or take its arrival).
            if (t > 10 * Tps) Assert.InRange(x, 13, 43);
        }
        Assert.All(reached, Assert.True);
        Assert.True(laps >= 2, $"only {laps} rounds");
        Assert.Equal(CombatOrder.PatrolArea, sim.Units.Combat[Index(sim, scout)]);
    }

    [Fact]
    public void AScoutPatrollingAnAreaFightsWhatItMeetsAndCarriesOn()
    {
        var sim = Flat();
        int scout = sim.SpawnUnit(0, "pathfinder", 16, 16);
        int foe = sim.SpawnUnit(1, "worker", 28, 17);
        sim.Schedule(0, new PatrolAreaCommand(0, new[] { scout }, 16, 16, 40, 40));
        for (int t = 0; t < 60 * Tps && sim.Units.Exists(foe); t++) sim.Step();
        Assert.False(sim.Units.Exists(foe));
        sim.Run(30 * Tps);
        Assert.Equal(CombatOrder.PatrolArea, sim.Units.Combat[Index(sim, scout)]);
        Assert.Equal(UnitOrder.Move, sim.Units.Order[Index(sim, scout)]);
    }

    [Fact]
    public void ScoutsAreSelectedApartFromTheArmyUntilGivenAnotherOrder()
    {
        var sim = Flat(fog: true);
        int a = sim.SpawnUnit(0, "pathfinder", 5, 5);
        int b = sim.SpawnUnit(0, "pathfinder", 6, 5);
        int c = sim.SpawnUnit(0, "spearman", 7, 5);
        int worker = sim.SpawnUnit(0, "worker", 8, 5);
        sim.Schedule(0, new ExploreCommand(0, new[] { a, worker })); // workers do not scout
        sim.Schedule(0, new PatrolAreaCommand(0, new[] { b }, 20, 20, 40, 40));
        sim.Step();
        Assert.Equal(new[] { a, b }, sim.Combat.Scouts(0));
        Assert.Equal(new[] { c }, sim.Combat.ArmyUnits(0));
        Assert.Empty(sim.Combat.Scouts(1));
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[Index(sim, worker)]);

        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { b }, 10, 10));
        sim.Step();
        Assert.Equal(new[] { a }, sim.Combat.Scouts(0));
        Assert.Equal(new[] { b, c }, sim.Combat.ArmyUnits(0));
    }

    [Fact]
    public void ScoutOrdersRoundTripThroughTheLogAndPlayTheSameTwice()
    {
        var log = new CommandLog();
        log.Add(0, new ExploreCommand(0, new[] { 1 }));
        log.Add(5, new PatrolAreaCommand(0, new[] { 2 }, 30, 30, 50, 44));
        var copy = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, copy.Commands);

        static ulong Play()
        {
            var sim = Flat(96);
            int a = sim.SpawnUnit(0, "pathfinder", 8, 8);
            int b = sim.SpawnUnit(0, "pathfinder", 9, 8);
            sim.SpawnUnit(1, "spearman", 60, 60);
            sim.Schedule(0, new ExploreCommand(0, new[] { a }));
            sim.Schedule(5, new PatrolAreaCommand(0, new[] { b }, 30, 30, 50, 44));
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
