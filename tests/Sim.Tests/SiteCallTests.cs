using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governor sends a worker to a site in its town that nobody is building (AutomationSystem.SiteCalls.cs). An
/// automatic worker only looks for work when it has none, so with every worker cutting a wood that never ran out a
/// house stood untouched, and a governed town with full housing waited for it for good.
/// </summary>
public class SiteCallTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4

    /// <summary>
    /// Player 0's town hall at (20, 20) with goods in it, and beyond the town a wood far too big to cut down in a
    /// test; the workers start between the two, automatic, and are cutting it by the time this returns. With a
    /// governor (Growth) unless <paramref name="governed"/> is off. All its goods are kept in reserve, so the governor
    /// lays, grows and trains nothing by itself: what goes up is what the test orders (the player's own orders spend
    /// the reserve).
    /// </summary>
    private static (Simulation Sim, Building Hall, int[] Workers) Town(int workers, bool governed = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException("no room");
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Stone] = 100;
        hall.Stock[(int)Good.Food] = 300;
        for (int x = 46; x <= 76; x += 3)
            for (int z = 46; z <= 76; z += 3) TestWorlds.Tree(sim.World, x, z, 4);
        var ids = new int[workers];
        for (int k = 0; k < workers; k++) ids[k] = sim.SpawnUnit(0, "worker", 34 + 2 * k, 40);
        foreach (var good in Enum.GetValues<Good>()) sim.Schedule(sim.Tick, new ReserveCommand(0, good, ReserveCommand.Most));
        if (governed) sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        sim.Run(3 * Tps);
        Assert.All(ids, id => Assert.Equal(UnitJob.Gather, Job(sim, id)));
        Assert.Single(sim.Buildings.All); // the governor has laid nothing
        return (sim, hall, ids);
    }

    private static UnitJob Job(Simulation sim, int id) => sim.Units.Job[sim.Units.IndexOf(id)];

    private static int Builders(Simulation sim, int[] ids) => ids.Count(id => Job(sim, id) == UnitJob.Build);

    /// <summary>Lays a site with nobody sent to build it, and returns it.</summary>
    private static Building Lay(Simulation sim, string def, int x, int z)
    {
        sim.Schedule(sim.Tick, new BuildCommand(0, Array.Empty<int>(), def, x, z));
        sim.Step();
        return Assert.Single(sim.Buildings.All, b => b.Def.Id == def && b.X == x && b.Z == z);
    }

    /// <summary>Steps until the condition holds; fails the test if it takes longer than maxTicks.</summary>
    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>Steps for a minute and checks that nobody is called and nobody builds meanwhile.</summary>
    private static void NobodyComes(Simulation sim, int[] ids, Building site)
    {
        for (int t = 0; t < 60 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, Builders(sim, ids));
        }
        Assert.Equal(0, sim.Automation.SiteCalls);
        Assert.Equal(0, site.Work);
    }

    [Fact]
    public void AGovernorSendsAWorkerToASiteNobodyComesTo()
    {
        var (sim, _, w) = Town(3);
        var house = Lay(sim, "house", 34, 22);
        // The nearest with empty hands: one on its way home with a load unloads first, so it can take a while.
        RunUntil(sim, () => Builders(sim, w) > 0, 60 * Tps, "a worker to be called to the site");
        int called = Assert.Single(w, id => Job(sim, id) == UnitJob.Build);
        Assert.Equal(0, sim.Units.CarryAmount[sim.Units.IndexOf(called)]);
        Assert.Equal(1, sim.Automation.SiteCalls);
        RunUntil(sim, () => house.Active, 60 * Tps, "the house to be built");
        // One worker was enough, and it goes back to the wood.
        Assert.Equal(1, sim.Automation.SiteCalls);
        RunUntil(sim, () => w.All(id => Job(sim, id) == UnitJob.Gather), 5 * Tps, "the builder to go back to gathering");
    }

    [Fact]
    public void AGovernorsOwnHouseIsBuiltThoughEveryWorkerIsGathering()
    {
        // The case that was found: housing full, so nobody new is trained who would build the house the governor lays.
        var (sim, hall, w) = Town(3);
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Wood, 0)); // it may pay for a house
        for (int k = 0; k < hall.Def.Housing - 3; k++) sim.SpawnUnit(0, "spearman", 14 + k % 11, 30 + 2 * (k / 11));
        sim.Step();
        Assert.Equal(sim.Economy.Housing(0), sim.Economy.Population(0));
        RunUntil(sim, () => sim.Buildings.All.Any(b => b.Def.Kind == BuildingKind.House && b.Active), 120 * Tps, "the governor's house to be built");
        Assert.True(sim.Automation.SiteCalls >= 1);
        Assert.True(sim.Economy.Housing(0) > hall.Def.Housing);
    }

    [Fact]
    public void WithoutAGovernorASiteWaitsForAWorkerToComeFree()
    {
        // The player runs this town: its workers are left at what they do, as before.
        var (sim, _, w) = Town(3, governed: false);
        NobodyComes(sim, w, Lay(sim, "house", 34, 22));
    }

    [Fact]
    public void AGovernorCallsNobodyToASiteOutsideItsTown()
    {
        var (sim, hall, w) = Town(3);
        var far = Lay(sim, "house", 100, 100);
        Assert.True(far.ColumnDistance(hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2) > AutomationSystem.GovernFar);
        NobodyComes(sim, w, far);
    }

    [Fact]
    public void AnUpgradeNobodyComesToCallsAWorkerToo()
    {
        var (sim, _, w) = Town(2);
        var house = sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 34, 22)!;
        sim.Schedule(sim.Tick, new UpgradeCommand(0, Array.Empty<int>(), house.Id, false));
        RunUntil(sim, () => house.Def.Id == "large_house", 120 * Tps, "the house to grow");
        Assert.Equal(1, sim.Automation.SiteCalls);
    }

    [Fact]
    public void WithNobodyGatheringAFarmerIsCalled()
    {
        // Found playtesting: a staffed town of farmers, quarry workers and carts ordered its castle keep, and the
        // upgrade stood without a builder for good, as nobody gathered who could be called.
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        foreach (var t in sim.Content.Techs) if (t.Id == "farming") sim.Economy.Grant(0, t);
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20)!;
        hall.Stock[(int)Good.Wood] = 300;
        hall.Stock[(int)Good.Food] = 300;
        hall.Stock[(int)Good.Stone] = 100;
        var farm = sim.Economy.PlaceFinished(0, sim.Content.Building("farm"), 40, 20)!;
        var ids = Enumerable.Range(0, farm.Def.WorkerSlots).Select(k => sim.SpawnUnit(0, "worker", 38 + k, 30)).ToArray();
        foreach (var good in Enum.GetValues<Good>()) sim.Schedule(sim.Tick, new ReserveCommand(0, good, ReserveCommand.Most));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        RunUntil(sim, () => ids.All(id => Job(sim, id) == UnitJob.Farm), 20 * Tps, "every worker to farm");
        var house = sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 34, 40)!;
        sim.Schedule(sim.Tick, new UpgradeCommand(0, Array.Empty<int>(), house.Id, false));
        sim.Run(10 * Tps);
        Assert.True(house.Upgrade != null, $"upgrade={house.Upgrade?.Id} wants={house.WantsBuilders} jobs={string.Join(",", ids.Select(id => Job(sim, id)))} calls={sim.Automation.SiteCalls}");
        RunUntil(sim, () => house.Def.Id == "large_house", 120 * Tps, $"the house to grow: wants={house.WantsBuilders} jobs={string.Join(",", ids.Select(id => Job(sim, id)))} calls={sim.Automation.SiteCalls}");
        Assert.Equal(1, sim.Automation.SiteCalls);
    }

    [Fact]
    public void AWallCallsOneWorkerNotOneForEachStretch()
    {
        var (sim, _, w) = Town(4);
        sim.Schedule(sim.Tick, new WallCommand(0, Array.Empty<int>(), "barrier", 36, 14, 36, 29)); // sixteen stretches
        sim.Step();
        var wall = sim.Buildings.All.Where(b => b.Def.Id == "barrier").ToList();
        Assert.Equal(16, wall.Count);
        // The one called goes along the wall by itself; nobody else is taken off the wood for it.
        RunUntil(sim, () => wall.All(b => b.Active), 180 * Tps, "the wall to be built");
        Assert.Equal(1, sim.Automation.SiteCalls);
    }

    [Fact]
    public void NobodyIsCalledWhileSomeoneIsBuilding()
    {
        var (sim, _, w) = Town(3);
        var barracks = Lay(sim, "barracks", 34, 14);
        RunUntil(sim, () => Builders(sim, w) > 0, 60 * Tps, "a worker to be called to the barracks");
        var house = Lay(sim, "house", 34, 24);
        // While the barracks goes up its builder will come on to the house: the others are left at the wood.
        while (!barracks.Active)
        {
            sim.Step();
            Assert.True(Builders(sim, w) <= 1);
            Assert.Equal(0, house.Work);
            Assert.True(sim.Tick < 180 * Tps, "the barracks was never built");
        }
        RunUntil(sim, () => house.Active, 60 * Tps, "the house to be built");
        Assert.Equal(1, sim.Automation.SiteCalls); // the builder took the house at its next turn: nobody was called for it
    }

    [Fact]
    public void AWorkerThatPutsItsGatheringFirstIsLeftAtIt()
    {
        var (sim, _, w) = Town(1);
        // Wood before building on its list: the site waits.
        sim.Schedule(sim.Tick, new PriorityCommand(0, w, WorkPriorities.Pack(WorkKind.Wood, WorkKind.Build)));
        var house = Lay(sim, "house", 34, 22);
        NobodyComes(sim, w, house);
        Assert.Equal(UnitJob.Gather, Job(sim, w[0]));
        // Building first: it is called once its hands are empty.
        sim.Schedule(sim.Tick, new PriorityCommand(0, w, WorkPriorities.Pack(WorkKind.Build, WorkKind.Wood)));
        RunUntil(sim, () => house.Active, 120 * Tps, "the house to be built");
        Assert.Equal(1, sim.Automation.SiteCalls);
    }

    [Fact]
    public void WorkersThePlayerSentToTheirWorkAreLeftAtIt()
    {
        // An automatic worker the player sent to a tree themselves keeps at it until it is done, as it does when
        // danger comes (take cover) and when another town is short of workers (staffing).
        var (sim, _, w) = Town(1);
        sim.Schedule(sim.Tick, new GatherCommand(0, w, 46, Ground + 1, 46));
        // And one that is not automatic: the governor makes the idle automatic, not those the player keeps busy.
        int own = sim.SpawnUnit(0, "worker", 40, 40);
        sim.Schedule(sim.Tick, new GatherCommand(0, new[] { own }, 49, Ground + 1, 46));
        var both = new[] { w[0], own };
        NobodyComes(sim, both, Lay(sim, "house", 34, 22));
        Assert.All(both, id => Assert.Equal(UnitJob.Gather, Job(sim, id)));
        Assert.False(sim.Units.Auto[sim.Units.IndexOf(own)]);
    }

    [Fact]
    public void AnIdleWorkerTakesTheSiteAndNobodyIsCalled()
    {
        var (sim, _, w) = Town(3);
        // A fourth, with nothing to do yet when the site is laid: it takes it at its next turn, as before.
        int idle = sim.SpawnUnit(0, "worker", 32, 30);
        sim.Schedule(sim.Tick, new AutomateCommand(0, new[] { idle }, true));
        var house = Lay(sim, "house", 34, 22);
        RunUntil(sim, () => house.Active, 60 * Tps, "the house to be built");
        Assert.Equal(0, sim.Automation.SiteCalls);
        Assert.Equal(0, Builders(sim, w));
    }

    [Fact]
    public void ThePriorityListSaysWhoWouldRatherBuild()
    {
        ulong standard = WorkPriorities.Standard;
        Assert.True(WorkPriorities.BuildsBefore(standard, WorkKind.Wood));
        Assert.True(WorkPriorities.BuildsBefore(standard, WorkKind.Needed));
        Assert.True(WorkPriorities.BuildsBefore(WorkPriorities.Pack(WorkKind.Farm, WorkKind.Build, WorkKind.Wood), WorkKind.Wood));
        Assert.False(WorkPriorities.BuildsBefore(WorkPriorities.Pack(WorkKind.Wood, WorkKind.Build), WorkKind.Wood));
        Assert.False(WorkPriorities.BuildsBefore(WorkPriorities.Pack(WorkKind.Needed, WorkKind.Build), WorkKind.Stone));
        Assert.True(WorkPriorities.BuildsBefore(WorkPriorities.Pack(WorkKind.Stone, WorkKind.Build, WorkKind.Wood), WorkKind.Wood));
        Assert.False(WorkPriorities.BuildsBefore(WorkPriorities.Pack(WorkKind.Wood, WorkKind.Needed), WorkKind.Wood));
        Assert.False(WorkPriorities.BuildsBefore(WorkPriorities.Nothing, WorkKind.Wood));

        Assert.True(WorkPriorities.Has(standard, WorkKind.Build));
        Assert.True(WorkPriorities.Has(standard, WorkKind.Needed));
        Assert.False(WorkPriorities.Has(standard, WorkKind.Wood));
        Assert.False(WorkPriorities.Has(WorkPriorities.Nothing, WorkKind.Build));

        Assert.Equal(WorkKind.Wood, WorkPriorities.KindOf(Good.Wood));
        Assert.Equal(WorkKind.IronOre, WorkPriorities.KindOf(Good.IronOre));
        Assert.Equal(WorkKind.Needed, WorkPriorities.KindOf(Good.Crystal));
        foreach (var kind in WorkPriorities.All)
            if (WorkPriorities.GoodOf(kind) is { } good) Assert.Equal(kind, WorkPriorities.KindOf(good));
    }
}
