using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Issue #726: on seed 3 a governed town stayed a town hall from minute 20 to 30 while 24 of its 30 workers farmed and
/// its food climbed to 3,700. Its hall could not grow (a block of rubble lay beside it) and the report only said
/// "Watching"; and over a spread of seeds most governed towns piled up 4,000 to 8,000 food while the stone their next
/// hall waited on came in from three quarrymen. So: farms take no new workers while a governed town has food to spare,
/// a governor moves workers off a good it has piled up, a town saving for stone puts up more quarries, and a hall with
/// no room to grow says so.
/// </summary>
public class GovernorPlentyTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private static readonly int Staff = AutomationSystem.WorkerTarget(GovernorFocus.Growth);

    private static Building Place(Simulation sim, string def, int x, int z) =>
        sim.Economy.PlaceFinished(0, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    /// <summary>The player's units that are working at building b.</summary>
    private static int At(Simulation sim, Building b, UnitJob job)
    {
        var u = sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == 0 && u.Hp[i] > 0 && u.Job[i] == job && u.JobTarget[i] == b.Id) n++;
        return n;
    }

    private static Good? Gathers(Simulation sim, int id)
    {
        int i = sim.Units.IndexOf(id);
        return sim.Units.Job[i] == UnitJob.Gather && Harvest.Yields(sim.Units.JobBlock[i], out var g) ? g : null;
    }

    /// <summary>
    /// Player 0's hall at (20, 20) with Farming, a farm east of it, and <paramref name="workers"/> automatic workers
    /// beside the farm.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Farm, int[] Ids) FarmTown(int food, int workers, bool governed)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        foreach (var t in sim.Content.Techs) if (t.Id == "farming") sim.Economy.Grant(0, t);
        var hall = Place(sim, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Food] = food;
        var farm = Place(sim, "farm", 36, 20);
        var ids = Enumerable.Range(0, workers).Select(k => sim.SpawnUnit(0, "worker", 32 + k, 28)).ToArray();
        sim.Schedule(0, new AutomateCommand(0, ids, true));
        if (governed) sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        return (sim, hall, farm, ids);
    }

    [Fact]
    public void AGovernedTownWithFoodToSpareSendsNobodyToItsFarm()
    {
        var (sim, _, farm, _) = FarmTown(AutomationSystem.FarmPlenty + 500, 2, governed: true);
        sim.Run(10 * Tps);
        Assert.Equal(0, At(sim, farm, UnitJob.Farm));
    }

    [Fact]
    public void WithLessFoodOrWithoutAGovernorTheFarmIsWorked()
    {
        var (low, _, lowFarm, _) = FarmTown(AutomationSystem.FarmPlenty / 2, 2, governed: true);
        low.Run(10 * Tps);
        Assert.Equal(2, At(low, lowFarm, UnitJob.Farm));
        var (plain, _, plainFarm, _) = FarmTown(AutomationSystem.FarmPlenty + 500, 2, governed: false);
        plain.Run(10 * Tps);
        Assert.Equal(2, At(plain, plainFarm, UnitJob.Farm));
    }

    [Fact]
    public void AGovernorMovesFarmersOffAPileOfFoodToStone()
    {
        var (sim, hall, farm, ids) = FarmTown(AutomationSystem.FarmPlenty / 2, 2, governed: true);
        sim.Run(10 * Tps);
        Assert.Equal(2, At(sim, farm, UnitJob.Farm));
        // Food piles up past the glut, and there is bare stone to the south.
        hall.Stock[(int)Good.Food] = AutomationSystem.Glut + 500;
        TestWorlds.Box(sim.World, 20, Ground + 1, 40, 30, Ground + 1, 46, BlockType.Stone);
        for (int t = 0; t < 20 * Tps && ids.Count(id => Gathers(sim, id) == Good.Stone) < 2; t++) sim.Step();
        Assert.Equal(2, ids.Count(id => Gathers(sim, id) == Good.Stone));
        Assert.Equal(0, At(sim, farm, UnitJob.Farm));
        Assert.True(sim.Automation.GlutMoves >= 2);
    }

    [Fact]
    public void NobodyIsMovedOffAPileWhenNothingElseIsShort()
    {
        var (sim, hall, farm, _) = FarmTown(AutomationSystem.FarmPlenty / 2, 2, governed: true);
        sim.Run(10 * Tps);
        foreach (var g in new[] { Good.Wood, Good.Stone }) hall.Stock[(int)g] = AutomationSystem.Plenty;
        hall.Stock[(int)Good.Food] = AutomationSystem.Glut + 500;
        TestWorlds.Box(sim.World, 20, Ground + 1, 40, 30, Ground + 1, 46, BlockType.Stone);
        sim.Run(20 * Tps);
        Assert.Equal(2, At(sim, farm, UnitJob.Farm));
        Assert.Equal(0, sim.Automation.GlutMoves);
    }

    /// <summary>
    /// A staffed Growth town on a flat map, as in GovernorGrowthTests: a hall at (60, 60), a storehouse, three houses,
    /// a stone quarry, plenty of food and its workers held by a stop order.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Quarry, int[] Ids) StaffedTown(int wood, int stone)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 32, 128, Ground));
        var hall = Place(sim, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = 900; // under FarmPlenty and the glut: nothing piled up
        hall.Stock[(int)Good.Stone] = stone;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, "storehouse", cx + 20, cz - 2);
        for (int k = 0; k < 3; k++) Place(sim, "house", cx - 20 + 8 * k, cz - 22);
        var quarry = Place(sim, "quarry", cx - 22, cz + 4);
        var ids = new int[Staff];
        for (int k = 0; k < Staff; k++) ids[k] = sim.SpawnUnit(0, "worker", cx - 10 + k % 20, cz + 10 + k / 20);
        sim.Schedule(0, new StopCommand(0, ids));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        return (sim, hall, quarry, ids);
    }

    [Fact]
    public void ATownSavingForStoneWithItsQuarryFullPutsUpAnother()
    {
        var (sim, hall, quarry, ids) = StaffedTown(wood: 300, stone: 20);
        sim.Schedule(1, new WorkCommand(0, ids.Take(quarry.Def.WorkerSlots).ToArray(), quarry.Id));
        sim.Run(5 * Tps);
        Assert.Equal(quarry.Def.WorkerSlots, At(sim, quarry, UnitJob.Quarry));
        Assert.Equal(2, sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Id == "quarry"));
        Assert.Equal("quarry", sim.Automation.Report(hall.Id)?.Building?.Id);
    }

    [Fact]
    public void ATownSavingForStoneGetsASecondQuarryOnceItsFirstIsBuiltWorkedOrNot()
    {
        // Issue #51: the second goes up without waiting for the first to have all its quarrymen.
        var (sim, hall, quarry, _) = StaffedTown(wood: 300, stone: 20);
        sim.Run(5 * Tps);
        Assert.Equal(0, At(sim, quarry, UnitJob.Quarry));
        Assert.Equal(AutomationSystem.SavingQuarries, sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Id == "quarry"));
        Assert.Equal("quarry", sim.Automation.Report(hall.Id)?.Building?.Id);
    }

    [Fact]
    public void WithAFreePlaceAtItsQuarriesItPutsUpNoThird()
    {
        var (sim, hall, _, _) = StaffedTown(wood: 300, stone: 20);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, "quarry", cx - 22, cz + 12);
        sim.Run(5 * Tps);
        Assert.Equal(AutomationSystem.SavingQuarries, sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Id == "quarry"));
    }

    [Fact]
    public void WhileItsSecondQuarryIsGoingUpItPutsUpNoThird()
    {
        var (sim, hall, _, ids) = StaffedTown(wood: 300, stone: 20);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        sim.Schedule(0, new BuildCommand(0, new[] { ids[0] }, "quarry", cx - 22, cz + 12)); // 30 seconds to build
        sim.Run(5 * Tps);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Id == "quarry" && b.State == BuildingState.Site);
        Assert.Equal(2, sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Id == "quarry"));
    }

    [Fact]
    public void ATownWithTheStoneItIsSavingForPutsUpNoSecondQuarry()
    {
        var (sim, _, _, _) = StaffedTown(wood: 100, stone: 400); // short of wood for the great hall, not of stone
        sim.Run(5 * Tps);
        Assert.Equal(1, sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Id == "quarry"));
    }

    [Fact]
    public void AHallWithNoRoomToGrowSaysSo()
    {
        var (sim, hall, _, _) = StaffedTown(wood: 300, stone: 300);
        // Ground two high on the column the great hall would take at the hall's west side.
        int y = hall.Y;
        sim.World.Set(hall.X - 1, y, hall.Z + 3, BlockType.Stone);
        sim.World.Set(hall.X - 1, y + 1, hall.Z + 3, BlockType.Stone);
        Assert.Equal(PlaceResult.Blocked, sim.Economy.CanUpgrade(hall));
        sim.Run(5 * Tps);
        var r = sim.Automation.Report(hall.Id) ?? throw new Xunit.Sdk.XunitException("no report");
        Assert.Equal(GovernorTask.Cramped, r.Task);
        Assert.Equal("great_hall", r.Building?.Id);
        Assert.Null(hall.Upgrade);
        // Cleared, the hall grows.
        sim.World.Set(hall.X - 1, y + 1, hall.Z + 3, BlockType.Air);
        sim.World.Set(hall.X - 1, y, hall.Z + 3, BlockType.Air);
        sim.Run(5 * Tps);
        Assert.Equal("great_hall", hall.Upgrade?.Id);
    }
}
