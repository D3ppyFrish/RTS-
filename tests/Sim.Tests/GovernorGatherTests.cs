using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governor saving up for a building moves the town's gatherers over to the good it is short of
/// (AutomationSystem.GovernorGather.cs). An automatic worker cutting a wood that never runs out never picks again, so an
/// Army governor short of stone for its barracks waited while every worker cut wood.
/// </summary>
public class GovernorGatherTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    /// <summary>
    /// Player 0's hall at (20, 20) with wood and food but no stone, a wood just north-east of it and bare stone to the
    /// south-east; the workers are all cutting wood by the time this returns. Food is kept in reserve, so the hall
    /// trains nobody (a new worker would pick stone by itself).
    /// </summary>
    private static (Simulation Sim, Building Hall, int[] Workers) Town(int workers, ulong? list = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException("no room");
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Food] = 300;
        for (int x = 34; x <= 46; x += 3)
            for (int z = 20; z <= 32; z += 3) TestWorlds.Tree(sim.World, x, z, 6);
        var ids = new int[workers];
        for (int k = 0; k < workers; k++) ids[k] = sim.SpawnUnit(0, "worker", 27 + k, 36);
        if (list is { } l) sim.Schedule(sim.Tick, new PriorityCommand(0, ids, l));
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Food, ReserveCommand.Most));
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        sim.Run(3 * Tps);
        Assert.All(ids, id => Assert.Equal(Good.Wood, Gathers(sim, id)));
        // The stone comes after, so nobody picked it while looking for work.
        TestWorlds.Box(sim.World, 20, Ground + 1, 44, 30, Ground + 1, 50, BlockType.Stone);
        return (sim, hall, ids);
    }

    /// <summary>The good the worker is gathering, or null if it is not gathering.</summary>
    private static Good? Gathers(Simulation sim, int id)
    {
        int i = sim.Units.IndexOf(id);
        return sim.Units.Job[i] == UnitJob.Gather && Harvest.Yields(sim.Units.JobBlock[i], out var g) ? g : null;
    }

    private static int OnStone(Simulation sim, int[] ids) => ids.Count(id => Gathers(sim, id) == Good.Stone);

    [Fact]
    public void AGovernorSavingForABarracksSendsWoodcuttersForStone()
    {
        var (sim, hall, w) = Town(6);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Army));
        sim.Run(5 * Tps);
        var report = sim.Automation.Report(hall.Id);
        Assert.Equal(GovernorTask.Saving, report?.Task);
        Assert.Equal(Good.Stone, report?.Short);
        // A third of the six, one a look, then no more.
        for (int t = 0; t < 40 * Tps && OnStone(sim, w) < 2; t++) sim.Step();
        Assert.Equal(2, OnStone(sim, w));
        Assert.Equal(2, sim.Automation.PlanMoves);
        sim.Run(10 * Tps);
        Assert.Equal(2, sim.Automation.PlanMoves);
        // The stone comes in and the barracks goes up.
        for (int t = 0; t < 240 * Tps && !sim.Buildings.All.Any(b => b.Def.Kind == BuildingKind.Barracks); t++) sim.Step();
        Assert.Contains(sim.Buildings.All, b => b.Def.Kind == BuildingKind.Barracks);
    }

    [Fact]
    public void WithoutAGovernorTheWoodcuttersKeepCutting()
    {
        var (sim, _, w) = Town(6);
        sim.Run(30 * Tps);
        Assert.Equal(0, OnStone(sim, w));
        Assert.Equal(0, sim.Automation.PlanMoves);
    }

    [Fact]
    public void AWorkerToldToCutWoodKeepsCuttingWood()
    {
        var (sim, hall, w) = Town(6, WorkPriorities.Pack(WorkKind.Build, WorkKind.Wood, WorkKind.Needed));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Army));
        sim.Run(30 * Tps);
        Assert.Equal(0, OnStone(sim, w));
        Assert.Equal(0, sim.Automation.PlanMoves);
    }

    [Fact]
    public void FoodGatherersStayWhileFoodIsLow()
    {
        // Berry pickers only, with little food: none is moved off food for stone.
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException("no room");
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Food] = AutomationSystem.PlanFoodSpare / 2;
        TestWorlds.Box(sim.World, 34, Ground + 1, 20, 44, Ground + 1, 30, BlockType.BerryBush);
        var ids = new int[4];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(0, "worker", 30 + k, 26);
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Food, ReserveCommand.Most));
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        sim.Run(3 * Tps);
        TestWorlds.Box(sim.World, 20, Ground + 1, 44, 30, Ground + 1, 50, BlockType.Stone);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Army));
        sim.Run(20 * Tps);
        Assert.Equal(0, sim.Automation.PlanMoves);
        Assert.Equal(0, OnStone(sim, ids));
    }
}
