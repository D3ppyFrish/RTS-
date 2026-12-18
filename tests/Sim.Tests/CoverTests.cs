using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Take cover (issue #439): automatic workers run from danger to a safe storage building, and go back once it is safe.</summary>
public class CoverTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>
    /// Player 0's town hall at (6, 6) and a farm at (44, 44) far off, with one automatic worker who only farms; with
    /// <paramref name="enemyAtFarm"/>, one of player 1's spearmen already standing by the farm on the hold stance.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Farm, int Worker) Town(bool enemyAtFarm = false,
        List<(long, Command)>? record = null, bool automation = true, List<(long Tick, Command Command)>? replay = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(72, 16, 72, Ground));
        var hall = Place(sim, 0, "town_hall", 6, 6);
        hall.Stock[(int)Good.Food] = 300;
        var farm = Place(sim, 0, "farm", 44, 44);
        int worker = sim.SpawnUnit(0, "worker", 40, 40);
        sim.Schedule(0, new DefaultPriorityCommand(0, WorkPriorities.Pack(WorkKind.Farm)));
        sim.Schedule(0, new AutomateAllCommand(0, true));
        if (enemyAtFarm) Raider(sim, 0, 47, 54);
        sim.Automation.Enabled = automation;
        sim.Automation.Record = record;
        if (replay != null)
            foreach (var (tick, cmd) in replay) sim.Schedule(tick, cmd);
        return (sim, hall, farm, worker);
    }

    /// <summary>One of player 1's spearmen at (x, z), holding its ground (it fights only what it can reach).</summary>
    private static int Raider(Simulation sim, long tick, int x, int z)
    {
        int id = sim.SpawnUnit(1, "spearman", x, z);
        sim.Schedule(tick, new StanceCommand(1, new[] { id }, UnitStance.Hold));
        return id;
    }

    private static int At(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static bool Farming(Simulation sim, int id) => sim.Units.Job[At(sim, id)] == UnitJob.Farm;

    private static bool Covering(Simulation sim, int id) => sim.Automation.TakingCover(id, out _);

    [Fact]
    public void AWorkerRunsToTheTownHallAndGoesBackOnceItIsSafe()
    {
        var (sim, hall, farm, worker) = Town();
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        int spear = Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);

        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        Assert.True(sim.Automation.TakingCover(worker, out int shelter));
        Assert.Equal(hall.Id, shelter);
        Assert.False(Farming(sim, worker));
        RunUntil(sim, () => hall.ColumnDistance(sim.Units.X[At(sim, worker)].FloorToInt(), sim.Units.Z[At(sim, worker)].FloorToInt()) <= 3,
            60 * Tps, "the worker to reach the hall");
        sim.Run(15 * Tps);
        Assert.True(Covering(sim, worker), "it stays under cover while the spearman is at the farm");
        Assert.False(Farming(sim, worker));

        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { spear }, 68, 6));
        RunUntil(sim, () => !Covering(sim, worker), 30 * Tps, "the all clear");
        Assert.False(sim.Units.Held[At(sim, worker)], "automation has it again");
        RunUntil(sim, () => Farming(sim, worker), 60 * Tps, "the worker to go back to the farm");
    }

    [Fact]
    public void NoWorkerIsSentToWorkWhereDangerIs()
    {
        var (sim, _, _, worker) = Town(enemyAtFarm: true);
        sim.Run(30 * Tps);
        Assert.False(Farming(sim, worker), "the farm has a spearman by it");
        Assert.Equal(UnitJob.None, sim.Units.Job[At(sim, worker)]);
    }

    [Fact]
    public void WithTakeCoverOffWorkersStayAtTheirWork()
    {
        var (sim, _, farm, worker) = Town();
        sim.Schedule(0, new TakeCoverCommand(0, false));
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Assert.False(sim.Automation.TakesCover(0));
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        sim.Run(5 * Tps);
        Assert.False(Covering(sim, worker));
        Assert.True(Farming(sim, worker));
    }

    [Fact]
    public void TakeCoverIsOnFromTheStartAndTurningItOffSendsWorkersBack()
    {
        var (sim, _, farm, worker) = Town();
        Assert.True(sim.Automation.TakesCover(0));
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        sim.Schedule(sim.Tick, new TakeCoverCommand(0, false));
        sim.Step();
        Assert.False(Covering(sim, worker));
        Assert.False(sim.Units.Held[At(sim, worker)]);
        RunUntil(sim, () => Farming(sim, worker), 60 * Tps, "the worker to go back to the farm");
    }

    [Fact]
    public void AnOrderOfThePlayersEndsTheCover()
    {
        var (sim, _, farm, worker) = Town();
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        sim.Schedule(sim.Tick, new WorkCommand(0, new[] { worker }, farm.Id));
        sim.Step();
        Assert.False(Covering(sim, worker));
        sim.Run(3 * Tps);
        Assert.False(Covering(sim, worker), "it does as it was told");
        Assert.Equal(UnitJob.Farm, sim.Units.Job[At(sim, worker)]);
    }

    [Fact]
    public void AWorkerThatRoutsUnderCoverIsNotLeftHeldAfterwards()
    {
        var (sim, _, farm, worker) = Town();
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        int spear = Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        Assert.True(sim.Units.Held[At(sim, worker)], "running to shelter");
        sim.Units.Rout[At(sim, worker)] = 2 * Tps; // it breaks and runs on its own, taking no orders
        RunUntil(sim, () => sim.Units.Rout[At(sim, worker)] == 0, 30 * Tps, "the rout to end");
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { spear }, 68, 6));
        RunUntil(sim, () => !Covering(sim, worker), 60 * Tps, "the all clear");
        Assert.False(sim.Units.Held[At(sim, worker)], "automation has it again (the governor check found such workers left idle)");
        RunUntil(sim, () => Farming(sim, worker), 90 * Tps, "the worker to go back to the farm");
    }

    [Fact]
    public void WithNowhereSafeAWorkerStays()
    {
        var (sim, hall, farm, worker) = Town();
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        Raider(sim, sim.Tick, hall.X + 2, hall.MaxZ + 4);
        sim.Run(3 * Tps);
        Assert.False(Covering(sim, worker), "the hall is no shelter with a spearman at it");
    }

    [Fact]
    public void AStorehouseOutOfHarmsWayIsAShelterToo()
    {
        var (sim, hall, farm, worker) = Town();
        var store = Place(sim, 0, "storehouse", 40, 8);
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        Raider(sim, sim.Tick, hall.X + 2, hall.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        Assert.True(sim.Automation.TakingCover(worker, out int shelter));
        Assert.Equal(store.Id, shelter);
    }

    [Fact]
    public void ReplayingWhatAutomationGaveEndsTheSame()
    {
        var given = new List<(long, Command)>();
        var (sim, _, farm, worker) = Town(record: given);
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        long came = sim.Tick;
        int spear = Raider(sim, came, farm.X + 3, farm.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        sim.Run(20 * Tps);
        long left = sim.Tick;
        sim.Schedule(left, new MoveCommand(1, new[] { spear }, 68, 6));
        RunUntil(sim, () => Farming(sim, worker), 90 * Tps, "the worker to go back to the farm");
        long end = sim.Tick + 5 * Tps;
        sim.Run((int)(end - sim.Tick));

        var replay = given.ToList();
        var (again, _, _, _) = Town(automation: false, replay: replay);
        again.Run((int)came);
        int spear2 = Raider(again, came, farm.X + 3, farm.MaxZ + 4);
        Assert.Equal(spear, spear2);
        again.Schedule(left, new MoveCommand(1, new[] { spear2 }, 68, 6));
        again.Run((int)(end - came));
        Assert.Equal(sim.StateHash(), again.StateHash());
    }

    [Fact]
    public void AfterAMinuteAWorkerGoesBackToOtherWorkWhileTheDangerStays()
    {
        var (sim, hall, farm, worker) = Town();
        var second = Place(sim, 0, "farm", 8, 24);
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        Assert.Equal(farm.Id, sim.Units.JobTarget[At(sim, worker)]);
        Raider(sim, sim.Tick, farm.X + 3, farm.MaxZ + 4);
        RunUntil(sim, () => Covering(sim, worker), 2 * Tps, "the worker to take cover");
        RunUntil(sim, () => !Covering(sim, worker), AutomationSystem.MaxCoverTicks + 5 * Tps, "the worker to give up waiting");
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm the other farm");
        Assert.Equal(second.Id, sim.Units.JobTarget[At(sim, worker)]);
        _ = hall;
    }

    [Fact]
    public void AWolfGoingAfterTheWorkerSendsItToCover()
    {
        var (sim, _, farm, worker) = Town();
        RunUntil(sim, () => Farming(sim, worker), 30 * Tps, "the worker to farm");
        int i = At(sim, worker);
        sim.SpawnUnit(Simulation.WildPlayer, "wolf", sim.Units.X[i].FloorToInt() + 3, sim.Units.Z[i].FloorToInt());
        RunUntil(sim, () => Covering(sim, worker), 5 * Tps, "the worker to run from the wolf");
        _ = farm;
    }

    [Fact]
    public void TakeCoverRoundTripsThroughTheLog()
    {
        var log = new CommandLog { Seed = 5, SizeX = 64, SizeY = 32, SizeZ = 64, Ticks = 100 };
        log.Add(3, new TakeCoverCommand(0, false));
        log.Add(9, new TakeCoverCommand(1, true));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, back.Commands);
    }
}
