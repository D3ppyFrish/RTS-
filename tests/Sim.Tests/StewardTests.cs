using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The governor as a town steward: goods it keeps in reserve (<see cref="ReserveCommand"/>), what it reports it is
/// doing (<see cref="AutomationSystem.Report"/>), and a governed town putting back what it loses without rebuild orders.
/// </summary>
public class StewardTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));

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

    private static int Houses(Simulation sim) => sim.Buildings.All.Count(b => b.Owner == 0 && b.Def.Kind == BuildingKind.House && !b.Planned);

    /// <summary>Player 0's hall at (20, 20) with four workers and its housing all but full, so the governor wants a house.</summary>
    private static (Simulation Sim, Building Hall) NeedsAHouse(int wood = 300)
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = 300;
        hall.Stock[(int)Good.Stone] = 100;
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
        int housing = sim.Economy.Housing(0);
        for (int k = 4; k < housing - AutomationSystem.HouseHeadroom + 1; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 40 + k / 10);
        return (sim, hall);
    }

    [Fact]
    public void TheGovernorSpendsNothingItIsToldToKeepInReserveAndSaysSo()
    {
        var (sim, hall) = NeedsAHouse();
        sim.Schedule(0, new ReserveCommand(0, Good.Wood, 290)); // a house costs 30 wood: 300 leaves only 270
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(3 * AutomationSystem.GovernTicks);
        Assert.Equal(0, Houses(sim));
        var report = sim.Automation.Report(hall.Id);
        Assert.NotNull(report);
        Assert.Equal(GovernorTask.Saving, report!.Value.Task);
        Assert.Equal(BuildingKind.House, report.Value.Building!.Kind);
        Assert.Equal(Good.Wood, report.Value.Short);
        Assert.True(report.Value.Reserved, "it could pay but for the reserve");
        Assert.Equal(30 + 290 - sim.Economy.Stock(0, Good.Wood), report.Value.Need);

        // Letting go of the reserve: the house goes up, and the report says so.
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Wood, 0));
        sim.Run(AutomationSystem.GovernTicks + 1);
        Assert.Equal(1, Houses(sim));
        Assert.Equal(GovernorTask.Building, sim.Automation.Report(hall.Id)!.Value.Task);
        Assert.Equal(BuildingKind.House, sim.Automation.Report(hall.Id)!.Value.Building!.Kind);
    }

    [Fact]
    public void ShortOfGoodsWithoutAReserveTheReportIsNotBlamedOnIt()
    {
        var (sim, hall) = NeedsAHouse(wood: 10);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(AutomationSystem.GovernTicks + 1);
        var report = sim.Automation.Report(hall.Id)!.Value;
        Assert.Equal(GovernorTask.Saving, report.Task);
        Assert.False(report.Reserved);
        Assert.Equal(20, report.Need);
    }

    [Fact]
    public void AHallWithNoGovernorHasNoReport()
    {
        var (sim, hall) = NeedsAHouse();
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(AutomationSystem.GovernTicks + 1);
        Assert.NotNull(sim.Automation.Report(hall.Id));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Step();
        Assert.Null(sim.Automation.Report(hall.Id));
    }

    [Fact]
    public void ReservesAreClampedHashedAndReadBackFromAReplay()
    {
        var sim = Flat();
        Place(sim, 0, "town_hall", 20, 20);
        ulong before = sim.StateHash();
        sim.Schedule(0, new ReserveCommand(0, Good.Stone, 99999));
        sim.Schedule(0, new ReserveCommand(0, Good.Food, -5));
        sim.Step();
        Assert.Equal(ReserveCommand.Most, sim.Economy.Reserve(0, Good.Stone));
        Assert.Equal(0, sim.Economy.Reserve(0, Good.Food));
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Stone, 0));
        sim.Step();
        ulong none = sim.StateHash();
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Stone, 50));
        sim.Step();
        Assert.NotEqual(none, sim.StateHash());
        Assert.NotEqual(before, sim.StateHash());

        var log = CommandLog.UsualStart(42, 64, 16, 64);
        log.Add(10, new ReserveCommand(0, Good.IronOre, 120));
        var read = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), read.Commands.Select(c => c.Command));
    }

    [Fact]
    public void AutomaticCaravansKeepTheReserveToo()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 300;
        Assert.True(sim.Economy.CanSpare(0, Good.Wood, 50));
        sim.Schedule(0, new ReserveCommand(0, Good.Wood, 260));
        sim.Step();
        Assert.False(sim.Economy.CanSpare(0, Good.Wood, 50));
        Assert.True(sim.Economy.CanSpare(0, Good.Wood, 40));
    }

    /// <summary>
    /// Player 0's governed town with a house at (32, 20) and workers who only build, no rebuild orders, and four of
    /// player 1's spearmen sent to knock the house down.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building House, int[] Spears) Raided(bool governed)
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Food] = 300;
        hall.Stock[(int)Good.Stone] = 100;
        var house = Place(sim, 0, "house", 34, 20);
        sim.SpawnUnit(0, "worker", 24, 30);
        sim.SpawnUnit(0, "worker", 25, 30);
        var spears = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(1, "spearman", 34 + k, 28)).ToArray();
        sim.Schedule(0, new AutomateAllCommand(0, true));
        sim.Schedule(0, new DefaultPriorityCommand(0, WorkPriorities.Pack(WorkKind.Build)));
        if (governed) sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Schedule(0, new AttackBuildingCommand(1, spears, house.Id));
        return (sim, hall, house, spears);
    }

    private static Building? HouseAt(Simulation sim, int x, int z) =>
        sim.Buildings.All.FirstOrDefault(b => b.Owner == 0 && b.Def.Id == "house" && b.X == x && b.Z == z);

    [Fact]
    public void AGovernedTownPutsBackWhatItLosesWithoutRebuildOrders()
    {
        var (sim, hall, house, spears) = Raided(governed: true);
        Assert.False(sim.Economy.Rebuilds(0));
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 120 * Tps, "the house to fall");
        Assert.Contains(sim.Automation.Ruins, r => r.Owner == 0 && r.Def.Id == "house" && r.Hall == hall.Id);
        sim.Schedule(sim.Tick, new MoveCommand(1, spears, 60, 60));
        RunUntil(sim, () => HouseAt(sim, 34, 20) is { Active: true }, 4 * 60 * Tps, "the house to be put back");
        Assert.DoesNotContain(sim.Automation.Ruins, r => r.Owner == 0);
    }

    [Fact]
    public void AnUngovernedTownWithoutRebuildOrdersForgetsWhatItLost()
    {
        var (sim, _, house, _) = Raided(governed: false);
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 120 * Tps, "the house to fall");
        Assert.Empty(sim.Automation.Ruins);
    }

    [Fact]
    public void ARuinIsForgottenOnceItsTownLosesItsGovernor()
    {
        var (sim, hall, house, _) = Raided(governed: true);
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 120 * Tps, "the house to fall");
        Assert.NotEmpty(sim.Automation.Ruins);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Run(AutomationSystem.RebuildTicks + 1);
        Assert.Empty(sim.Automation.Ruins);
    }

    [Fact]
    public void RebuildOrdersOffKeepAGovernedTownsRuins()
    {
        var (sim, _, house, _) = Raided(governed: true);
        sim.Schedule(0, new RebuildCommand(0, true));
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 120 * Tps, "the house to fall");
        sim.Schedule(sim.Tick, new RebuildCommand(0, false));
        sim.Step();
        Assert.Contains(sim.Automation.Ruins, r => r.Owner == 0 && r.Def.Id == "house");
    }
}
