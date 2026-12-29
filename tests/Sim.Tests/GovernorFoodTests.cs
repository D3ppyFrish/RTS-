using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governed town without Farming (issue #702, AutomationSystem.GovernorFood.cs): it used to stop growing once its
/// berries were picked, with its report saying all was well. Now it builds food that needs no tech, says plainly that it
/// waits for Farming, and, when the player lets it, researches Farming itself.
/// </summary>
public class GovernorFoodTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    /// <summary>
    /// Player 0's hall at (20, 20) on a flat map, with wood but little food, two houses' worth of room, and four idle
    /// workers; a pond west of the hall at columns 4..9 by 40..49 when <paramref name="pond"/>.
    /// </summary>
    private static (Simulation Sim, Building Hall) Town(bool pond, int food = 20, int wood = 400, int workers = 4)
    {
        var w = TestWorlds.Flat(128, 16, 128, Ground);
        if (pond)
            for (int z = 40; z < 50; z++)
            for (int x = 4; x < 10; x++)
            for (int y = Ground - 1; y <= Ground; y++)
                w.Set(x, y, z, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException("no room");
        sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 32, 20);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = food;
        for (int k = 0; k < workers; k++) sim.SpawnUnit(0, "worker", 24 + k, 30);
        return (sim, hall);
    }

    private static Building? Hut(Simulation sim, string def) =>
        sim.Buildings.All.FirstOrDefault(b => b.Owner == 0 && b.Def.Id == def && !b.Planned);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void WithoutFarmingAGovernorShortOfFoodBuildsAFishingHutByTheWater()
    {
        var (sim, hall) = Town(pond: true);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => Hut(sim, "fishing_hut") != null, AutomationSystem.FishLookTicks + 10 * Tps);
        var hut = Hut(sim, "fishing_hut");
        Assert.NotNull(hut);
        Assert.True(EconomySystem.BesideWater(sim.World, hut!.X, hut.Z, hut.X + hut.Def.SizeX - 1, hut.Z + hut.Def.SizeZ - 1, Ground + 1));
        Assert.Null(Hut(sim, "farm"));
    }

    [Fact]
    public void WithFarmingItBuildsAFarmAndNoHut()
    {
        var (sim, hall) = Town(pond: true);
        sim.Economy.Grant(0, sim.Content.Tech("farming"));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => Hut(sim, "farm") != null, 60 * Tps);
        Assert.NotNull(Hut(sim, "farm"));
        sim.Run(AutomationSystem.FishLookTicks);
        Assert.Null(Hut(sim, "fishing_hut"));
    }

    [Fact]
    public void AHerdItHasSeenNearTheTownGetsAHuntersLodge()
    {
        var (sim, hall) = Town(pond: false);
        var herd = sim.Monsters.Place(sim.Content.Unit("deer"), 50, 50)!;
        sim.Run(2); // the workers' sight reaches only so far: show the player the herd
        int scout = sim.SpawnUnit(0, "worker", 52, 52);
        sim.Run(2);
        sim.Units.Remove(scout);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => Hut(sim, "hunting_lodge") != null, 30 * Tps);
        var lodge = Hut(sim, "hunting_lodge");
        Assert.NotNull(lodge);
        Assert.True(lodge!.CentreDistance2(herd.X, herd.Z) <= 4L * lodge.Def.Hunts * lodge.Def.Hunts, "the lodge reaches the herd");
    }

    [Fact]
    public void ItsReportSaysItWaitsForFarming()
    {
        var (sim, hall) = Town(pond: false);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(5 * Tps);
        var r = sim.Automation.Report(hall.Id);
        Assert.Equal(GovernorTask.Waiting, r?.Task);
        Assert.Equal("farming", r?.Tech?.Id);
        Assert.Equal(BuildingKind.Farm, r?.Building?.Kind);
    }

    [Fact]
    public void WithFoodToSpareButNotForAWorkerItReportsSavingForTheWorker()
    {
        var (sim, hall) = Town(pond: false, food: 0);
        sim.Economy.Grant(0, sim.Content.Tech("farming"));
        // Farms enough for the town: food is short, but it has nothing to build for it, only a worker to save for.
        sim.Economy.PlaceFinished(0, sim.Content.Building("farm"), 40, 40);
        sim.Economy.PlaceFinished(0, sim.Content.Building("farm"), 50, 40);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(5 * Tps);
        var r = sim.Automation.Report(hall.Id);
        Assert.Equal(GovernorTask.Saving, r?.Task);
        Assert.Equal(UnitRole.Worker, r?.Unit?.Role);
        Assert.Equal(Good.Food, r?.Short);
        Assert.True(r?.Need > 0);
    }

    [Fact]
    public void GovernorsResearchFarmingOnlyWhenTheyMay()
    {
        var (sim, hall) = Town(pond: false);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(AutomationSystem.AdviceTicks * 2);
        Assert.Null(sim.Economy.Researching(0));
        Assert.False(sim.Economy.HasTech(0, sim.Content.Tech("farming")));

        sim.Schedule(sim.Tick, new GovernorResearchCommand(0, true));
        sim.Run(AutomationSystem.AdviceTicks * 2);
        Assert.True(sim.Economy.Researching(0)?.Id == "farming" || sim.Economy.HasTech(0, sim.Content.Tech("farming")));
        Assert.Equal(1, sim.Automation.GovernorResearched);
    }

    [Fact]
    public void GovernorsKeepTheReserveWhenTheyResearch()
    {
        var (sim, hall) = Town(pond: false, wood: 60);
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Schedule(sim.Tick, new GovernorResearchCommand(0, true));
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Wood, 50));
        sim.Run(AutomationSystem.AdviceTicks * 2);
        Assert.Null(sim.Economy.Researching(0));
    }

    [Fact]
    public void AnAutomatedStartLetsGovernorsResearchAndTheOrderIsLogged()
    {
        var (sim, _) = Town(pond: false);
        Assert.Contains(AutomationSystem.AutomatedStart(sim, 0), c => c is GovernorResearchCommand { On: true });
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 governor-research 0 on\n");
        Assert.Equal(new GovernorResearchCommand(0, true), log.Commands.Single().Command);
        Assert.Contains("governor-research 0 on", log.ToString());
    }
}
