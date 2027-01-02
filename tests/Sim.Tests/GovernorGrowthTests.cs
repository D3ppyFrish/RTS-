using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Issue #51, build order (AutomationSystem.GovernorGrowth.cs): a staffed town saves for its next upgrade, digs the
/// stone for it and researches its tech, instead of standing still once it has its workers.
/// </summary>
public class GovernorGrowthTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private static readonly int Staff = AutomationSystem.WorkerTarget(GovernorFocus.Growth);

    private static Building Place(Simulation sim, string def, int x, int z) =>
        sim.Economy.PlaceFinished(0, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    /// <summary>
    /// Player 0's town on a flat map: a hall at (60, 60), a storehouse 20 columns off, three houses (so housing is
    /// not short), plenty of food, and <paramref name="workers"/> workers held by an order of the player's (so the
    /// stock stays as set), with a Growth governor in On mode. With <paramref name="quarry"/>, a finished stone quarry
    /// too, so none is wanted.
    /// </summary>
    private static (Simulation Sim, Building Hall) Town(int wood, int stone, int workers = -1, bool quarry = true, string hallDef = "town_hall")
    {
        if (workers < 0) workers = Staff;
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 32, 128, 3));
        var hall = Place(sim, hallDef, 60, 60);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = stone;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, "storehouse", cx + 20, cz - 2);
        for (int k = 0; k < 3; k++) Place(sim, "house", cx - 20 + 8 * k, cz - 22);
        if (quarry) Place(sim, "quarry", cx - 22, cz + 4);
        var ids = new int[workers];
        for (int k = 0; k < workers; k++) ids[k] = sim.SpawnUnit(0, "worker", cx - 10 + k % 20, cz + 10 + k / 20);
        sim.Schedule(0, new StopCommand(0, ids));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        return (sim, hall);
    }

    [Fact]
    public void AStaffedTownSavesForAGreatHallAndSaysSo()
    {
        var (sim, hall) = Town(wood: 300, stone: 20);
        // A second quarry too: with one, the town saving for stone puts up another first.
        Place(sim, "quarry", hall.X + hall.Def.SizeX / 2 - 22, hall.Z + hall.Def.SizeZ / 2 + 12);
        sim.Run(5 * Tps);
        var r = sim.Automation.Report(hall.Id) ?? throw new Xunit.Sdk.XunitException("no report");
        Assert.Equal(GovernorTask.Saving, r.Task);
        Assert.Equal("great_hall", r.Building?.Id);
        Assert.Equal(Good.Stone, r.Short);
        Assert.Equal(130, r.Need); // 150 stone, 20 in store
        Assert.Null(hall.Upgrade);
    }

    [Fact]
    public void ItUpgradesOnceItCanPayEvenWithoutGoodsToSpare()
    {
        // 200 wood is enough for the great hall's 150 but leaves less than the 100 an upgrade out of spare goods keeps.
        var (sim, hall) = Town(wood: 200, stone: 200);
        sim.Run(5 * Tps);
        Assert.Equal("great_hall", hall.Upgrade?.Id);
        Assert.Equal(GovernorTask.Upgrading, sim.Automation.Report(hall.Id)?.Task);
    }

    [Fact]
    public void ATownStillShortOfWorkersDoesNotSaveForIt()
    {
        var (sim, hall) = Town(wood: 300, stone: 20, workers: AutomationSystem.UpgradeWorkers);
        sim.Schedule(0, new ReserveCommand(0, Good.Food, ReserveCommand.Most)); // it trains nobody, and so stays short
        sim.Run(5 * Tps);
        Assert.NotEqual("great_hall", sim.Automation.Report(hall.Id)?.Building?.Id);
    }

    [Fact]
    public void AStaffedTownShortOfStoneForItsHallWantsAQuarry()
    {
        // 44 stone: more than a quarry used to be wanted under (40), far less than the great hall takes.
        var (sim, hall) = Town(wood: 300, stone: 44, quarry: false);
        sim.Run(5 * Tps);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.IsQuarry && b.Def.Works.Any(w => w.Good == Good.Stone));
        Assert.Equal("quarry", sim.Automation.Report(hall.Id)?.Building?.Id);
    }

    [Fact]
    public void ATownStillFillingUpPutsUpItsFirstQuarryForItsNextHall()
    {
        // Issue #51: stone for the great hall starts coming in before the town is staffed.
        var (sim, hall) = Town(wood: 300, stone: 44, workers: AutomationSystem.QuarryWorkers, quarry: false);
        sim.Schedule(0, new ReserveCommand(0, Good.Food, ReserveCommand.Most)); // it trains nobody, and so stays short
        sim.Run(5 * Tps);
        Assert.NotEqual(GovernorTask.Saving, sim.Automation.Report(hall.Id)?.Task);
        Assert.Single(sim.Buildings.All, b => b.Owner == 0 && b.Def.IsQuarry && b.Def.Works.Any(w => w.Good == Good.Stone));
    }

    [Fact]
    public void ATownStillFillingUpWithTheStoneForItsNextHallPutsUpNoQuarry()
    {
        var (sim, _) = Town(wood: 300, stone: 300, workers: AutomationSystem.QuarryWorkers, quarry: false);
        sim.Schedule(0, new ReserveCommand(0, Good.Food, ReserveCommand.Most));
        sim.Run(5 * Tps);
        Assert.DoesNotContain(sim.Buildings.All, b => b.Owner == 0 && b.Def.IsQuarry && b.Def.Works.Any(w => w.Good == Good.Stone));
    }

    [Fact]
    public void TheCastleKeepsTechIsRecommendedOnceTheHallIsGreat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 32, 128, 3));
        var hall = Place(sim, "great_hall", 60, 60);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        foreach (var t in sim.Content.Techs)
            if (t.Id is "farming" or "smelting") sim.Economy.Grant(0, t);
        sim.Run(1);
        var advice = sim.Automation.Recommend(0) ?? throw new Xunit.Sdk.XunitException("no advice");
        Assert.Equal("castle_keep", advice.Building?.Id);
        Assert.Contains(advice.Tech, sim.Content.Building("castle_keep").Requires.SelectMany(Path));

        System.Collections.Generic.IEnumerable<Rts.Sim.Content.TechDef> Path(Rts.Sim.Content.TechDef t) =>
            new[] { t }.Concat(t.Requires.SelectMany(Path));
    }

    [Fact]
    public void AFarmBeingUpgradedGetsABuilderThoughItsFarmersAreAtIt()
    {
        // Found playtesting: a farm's farmers counted as working at it, so its upgrade never got a builder and stood
        // half begun for good, holding up every upgrade after it.
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 32, 96, 3));
        foreach (var t in sim.Content.Techs) if (t.Id == "farming") sim.Economy.Grant(0, t);
        var hall = Place(sim, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 500;
        hall.Stock[(int)Good.Food] = 500;
        var farm = Place(sim, "farm", 40, 40);
        var ids = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "worker", 36 + k, 36)).ToArray();
        sim.Schedule(0, new AutomateCommand(0, ids, true));
        sim.Run(10 * Tps); // the farm's two places taken
        sim.Schedule(sim.Tick, new UpgradeCommand(0, Array.Empty<int>(), farm.Id, Stretch: false));
        for (int t = 0; t < 90 * Tps && farm.Def.Id != "large_farm"; t++) sim.Step();
        Assert.Equal("large_farm", farm.Def.Id);
    }

    [Fact]
    public void AGreatHallTownShortOfIronForItsKeepBuildsASmelter()
    {
        // Found playtesting: the castle keep takes 10 iron. With no smelter nobody dug ore, and with no ore none was
        // built, so a town with its great hall sat "Watching" for the rest of the match.
        var (sim, hall) = Town(wood: 300, stone: 400, hallDef: "great_hall");
        foreach (var t in sim.Content.Techs)
            if (t.Id is "farming" or "masonry" or "smelting") sim.Economy.Grant(0, t);
        sim.Run(5 * Tps);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Smelter);
        Assert.Equal("smelter", sim.Automation.Report(hall.Id)?.Building?.Id);
    }

    [Fact]
    public void WithASmelterItDigsOreForTheKeepsIron()
    {
        var (sim, hall) = Town(wood: 300, stone: 400, hallDef: "great_hall");
        foreach (var t in sim.Content.Techs)
            if (t.Id is "farming" or "masonry" or "smelting") sim.Economy.Grant(0, t);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, "smelter", cx + 4, cz + 20);
        sim.Run(5 * Tps);
        // A mine for the ore (the smelter's own rule), and no second smelter.
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.IsQuarry && b.Def.Gives(Good.IronOre));
        Assert.Single(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Smelter);
        sim.Run(30 * Tps);
        var r = sim.Automation.Report(hall.Id) ?? throw new Xunit.Sdk.XunitException("no report");
        Assert.True(r.Task is GovernorTask.Saving or GovernorTask.Building, $"{r.Task} {r.Building?.Id}");
        if (r.Task == GovernorTask.Saving) Assert.Equal(Good.Iron, r.Short);
    }

    [Fact]
    public void WithoutSmeltingItSaysItWaitsForIt()
    {
        var (sim, hall) = Town(wood: 300, stone: 400, hallDef: "great_hall");
        foreach (var t in sim.Content.Techs)
            if (t.Id is "farming" or "masonry") sim.Economy.Grant(0, t);
        sim.Run(5 * Tps);
        var r = sim.Automation.Report(hall.Id) ?? throw new Xunit.Sdk.XunitException("no report");
        Assert.Equal(GovernorTask.Waiting, r.Task);
        Assert.Equal("smelter", r.Building?.Id);
        Assert.NotNull(r.Tech);
        Assert.DoesNotContain(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Smelter);
    }

    private static void GrantKeep(Simulation sim, bool masonry = true)
    {
        foreach (var t in sim.Content.Techs)
            if (t.Id is "farming" or "smelting" || masonry && t.Id == "masonry") sim.Economy.Grant(0, t);
    }

    [Fact]
    public void ATownStillFillingUpPutsUpItsSmelterForTheKeep()
    {
        // Issue #51: the keep's iron starts coming in before the town is staffed, as its stone does.
        var (sim, hall) = Town(wood: 300, stone: 400, workers: AutomationSystem.QuarryWorkers, hallDef: "great_hall");
        GrantKeep(sim);
        sim.Schedule(0, new ReserveCommand(0, Good.Food, ReserveCommand.Most)); // it trains nobody, and so stays short
        sim.Run(5 * Tps);
        Assert.NotEqual(GovernorTask.Saving, sim.Automation.Report(hall.Id)?.Task);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Smelter);
    }

    [Fact]
    public void ATownStillFillingUpWithoutTheKeepsTechPutsUpNoSmelter()
    {
        var (sim, _) = Town(wood: 300, stone: 400, workers: AutomationSystem.QuarryWorkers, hallDef: "great_hall");
        GrantKeep(sim, masonry: false);
        sim.Schedule(0, new ReserveCommand(0, Good.Food, ReserveCommand.Most));
        sim.Run(5 * Tps);
        Assert.DoesNotContain(sim.Buildings.All, b => b.Owner == 0 && b.Def.Kind == BuildingKind.Smelter);
    }

    /// <summary>
    /// A staffed great hall's town with ore and coal in store, four automatic workers cutting a wood, and then a smelter
    /// put up (so none of them took it while looking for work). Returns the smelter and the woodcutters.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Smelter, int[] Cutters) SmelterTown(bool masonry)
    {
        var (sim, hall) = Town(wood: 300, stone: 400, hallDef: "great_hall");
        GrantKeep(sim, masonry);
        hall.Stock[(int)Good.IronOre] = 20;
        hall.Stock[(int)Good.Coal] = 10;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        // A mine already, so the town builds none (its builders would be taken from the woodcutters).
        Place(sim, "mine", cx - 20, cz + 24);
        for (int x = cx + 2; x <= cx + 14; x += 3)
            for (int z = cz + 32; z <= cz + 44; z += 3) TestWorlds.Tree(sim.World, x, z, 6);
        var cutters = new int[4];
        for (int k = 0; k < cutters.Length; k++) cutters[k] = sim.SpawnUnit(0, "worker", cx + 2 + k, cz + 29);
        sim.Schedule(sim.Tick, new AutomateCommand(0, cutters, true));
        sim.Run(3 * Tps);
        var smelter = Place(sim, "smelter", cx + 4, cz + 20);
        return (sim, hall, smelter, cutters);
    }

    private static bool AtSmelter(Simulation sim, Building smelter, int[] ids) =>
        ids.Any(id => sim.Units.IndexOf(id) is var i and >= 0 && sim.Units.Job[i] == Units.UnitJob.Haul && sim.Units.JobTarget[i] == smelter.Id);

    [Fact]
    public void AnEmptySmelterGetsAWorkerWhileTheKeepWantsIron()
    {
        // Issue #51: a staffed town's smelter stood empty for minutes with ore and coal in store, the keep waiting on its iron.
        var (sim, _, smelter, cutters) = SmelterTown(masonry: true);
        for (int t = 0; t < 15 * Tps && !AtSmelter(sim, smelter, cutters); t++) sim.Step();
        Assert.True(AtSmelter(sim, smelter, cutters));
        // Only the one place: nobody else is sent.
        sim.Run(10 * Tps);
        Assert.Equal(1, cutters.Count(id => sim.Units.Job[sim.Units.IndexOf(id)] == Units.UnitJob.Haul));
    }

    [Fact]
    public void WithNoIronWantedTheSmelterWaitsForAnIdleWorker()
    {
        // No Masonry, so the keep isn't wanted: the governor sends nobody, as before.
        var (sim, _, smelter, cutters) = SmelterTown(masonry: false);
        sim.Run(15 * Tps);
        Assert.False(AtSmelter(sim, smelter, cutters));
    }
}
