using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The research queue (issue #431): techs planned ahead, which the town hall works through in order.</summary>
public class ResearchQueueTests
{
    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));

    /// <summary>A finished town hall holding the given amount of every good.</summary>
    private static Building Hall(Simulation sim, int owner, int x, int z, int amount = 500)
    {
        var hall = sim.Economy.PlaceFinished(owner, sim.Content.Building("town_hall"), x, z) ?? throw new InvalidOperationException("no room");
        foreach (var g in Goods.All) hall.Stock[(int)g] = amount;
        return hall;
    }

    private static TechDef Tech(Simulation sim, string id) => sim.Content.Tech(id);

    private static string[] Queue(Simulation sim, int player = 0) => sim.Economy.ResearchQueue(player).Select(t => t.Id).ToArray();

    private static void Order(Simulation sim, string tech, bool remove = false)
    {
        sim.Schedule(sim.Tick, new QueueResearchCommand(0, tech, remove));
        sim.Step();
    }

    [Fact]
    public void QueueingATechQueuesWhatItNeedsFirstAndWorksThroughThemInOrder()
    {
        var sim = Flat();
        var hall = Hall(sim, 0, 10, 10);
        sim.Step();
        Assert.Equal(new[] { "tools", "masonry", "smelting" }, sim.Economy.QueuePath(0, Tech(sim, "smelting")).Select(t => t.Id));
        Order(sim, "smelting");

        // The first starts at once, paid for then; the rest wait their turn.
        Assert.Equal("tools", sim.Economy.Researching(0)?.Id);
        Assert.Equal(new[] { "masonry", "smelting" }, Queue(sim));
        Assert.Equal(500 - 40, hall.Stock[(int)Good.Wood]);
        Assert.Equal(1, sim.Economy.QueuePlace(0, Tech(sim, "masonry")));
        Assert.Equal(2, sim.Economy.QueuePlace(0, Tech(sim, "smelting")));
        Assert.Equal(0, sim.Economy.QueuePlace(0, Tech(sim, "tools")));
        Assert.Equal(ResearchResult.Busy, sim.Economy.QueueWait(0));

        // The next starts the tick the last one ends.
        var tools = Tech(sim, "tools");
        sim.Run(tools.ResearchTicks - 1);
        Assert.False(sim.Economy.HasTech(0, tools));
        sim.Step();
        Assert.True(sim.Economy.HasTech(0, tools));
        Assert.Equal("masonry", sim.Economy.Researching(0)?.Id);
        Assert.Equal(new[] { "smelting" }, Queue(sim));

        sim.Run(Tech(sim, "masonry").ResearchTicks + Tech(sim, "smelting").ResearchTicks);
        Assert.True(sim.Economy.HasTech(0, Tech(sim, "smelting")));
        Assert.Null(sim.Economy.Researching(0));
        Assert.Empty(Queue(sim));
        var done = sim.Events.All.Where(e => e.Player == 0 && e.Kind == GameEventKind.ResearchDone).Select(e => sim.Content.Techs[e.Def].Id);
        Assert.Equal(new[] { "tools", "masonry", "smelting" }, done);
    }

    [Fact]
    public void AQueuedTechWaitsForItsGoodsAndKeepsItsPlace()
    {
        var sim = Flat();
        var hall = Hall(sim, 0, 10, 10, amount: 0);
        hall.Stock[(int)Good.Stone] = 20; // enough for roads, but farming (40 wood) comes first
        Order(sim, "farming");
        Order(sim, "roads");
        sim.Run(60);
        Assert.Null(sim.Economy.Researching(0));
        Assert.Equal(new[] { "farming", "roads" }, Queue(sim));
        Assert.Equal(ResearchResult.CannotAfford, sim.Economy.QueueWait(0));
        Assert.Equal(20, hall.Stock[(int)Good.Stone]);

        hall.Stock[(int)Good.Wood] = 40;
        sim.Step();
        Assert.Equal("farming", sim.Economy.Researching(0)?.Id);
        Assert.Equal(new[] { "roads" }, Queue(sim));
        Assert.Equal(0, hall.Stock[(int)Good.Wood]);
    }

    [Fact]
    public void WithoutATownHallTheQueueWaits()
    {
        var sim = Flat();
        Order(sim, "farming");
        Assert.Equal(new[] { "farming" }, Queue(sim));
        Assert.Equal(ResearchResult.NoTownHall, sim.Economy.QueueWait(0));
        sim.Run(30);
        Assert.Null(sim.Economy.Researching(0));
        Hall(sim, 0, 10, 10);
        sim.Step();
        Assert.Equal("farming", sim.Economy.Researching(0)?.Id);
        Assert.Empty(Queue(sim));
    }

    [Fact]
    public void TakingATechOutTakesOutWhatNeedsIt()
    {
        var sim = Flat();
        Hall(sim, 0, 10, 10);
        Order(sim, "farming"); // starts at once
        Order(sim, "smelting");
        Order(sim, "field_dressings");
        Order(sim, "sapping");
        Assert.Equal("farming", sim.Economy.Researching(0)?.Id);
        Assert.Equal(new[] { "tools", "masonry", "smelting", "field_dressings", "sapping" }, Queue(sim));

        Order(sim, "masonry", remove: true); // smelting and sapping need it
        Assert.Equal(new[] { "tools", "field_dressings" }, Queue(sim));
        Order(sim, "roads", remove: true); // not queued: nothing changes
        Assert.Equal(new[] { "tools", "field_dressings" }, Queue(sim));
        Order(sim, "farming", remove: true); // being researched, not queued
        Assert.Equal("farming", sim.Economy.Researching(0)?.Id);
        Order(sim, "tools", remove: true);
        Assert.Equal(new[] { "field_dressings" }, Queue(sim));
    }

    [Fact]
    public void OnlyTechsThePlayerCanHaveAreQueuedAndTheQueueHoldsTwelve()
    {
        var sim = Flat();
        Hall(sim, 0, 10, 10, amount: 0); // nothing starts
        var econ = sim.Economy;
        econ.Grant(0, Tech(sim, "farming"));
        Assert.Empty(econ.QueuePath(0, Tech(sim, "farming"))); // had already
        Assert.Empty(econ.QueuePath(0, Tech(sim, "orc_war_drums"))); // another faction's
        Assert.Empty(econ.QueuePath(0, Tech(sim, "wardens_charts"))); // a discovery not made
        Assert.Equal(new[] { "crop_rotation" }, econ.QueuePath(0, Tech(sim, "crop_rotation")).Select(t => t.Id));
        Order(sim, "orc_war_drums");
        Order(sim, "wardens_charts");
        Assert.Empty(Queue(sim));

        econ.Discover(0, Discovery.Ruin);
        Order(sim, "wardens_charts");
        Order(sim, "wardens_charts"); // once only
        Assert.Equal(new[] { "wardens_charts" }, Queue(sim));

        foreach (var id in new[] { "roads", "archery", "basic_magic", "crop_rotation", "horse_breeding", "carts", "field_dressings", "field_hospital", "tools" })
            Order(sim, id);
        Assert.Equal(10, Queue(sim).Length);
        Order(sim, "smelting"); // masonry and smelting would make 12
        Assert.Equal(12, Queue(sim).Length);
        Order(sim, "sapping"); // a thirteenth is refused
        Assert.Equal(12, Queue(sim).Length);
        Assert.DoesNotContain("sapping", Queue(sim));

        // A tech the player gets some other way leaves the queue once it comes up.
        econ.Grant(0, Tech(sim, "wardens_charts"));
        sim.Step();
        Assert.Equal("roads", Queue(sim)[0]);
    }

    [Fact]
    public void ACoveredPathIsRefusedWholeWhenItWouldNotFit()
    {
        var sim = Flat();
        Hall(sim, 0, 10, 10, amount: 0);
        foreach (var id in new[] { "farming", "roads", "archery", "basic_magic", "crop_rotation", "horse_breeding", "carts", "field_dressings", "field_hospital", "tools" })
            Order(sim, id);
        Assert.Equal(10, Queue(sim).Length);
        Order(sim, "silk_knives"); // needs tools, queued: one more
        Assert.Equal(11, Queue(sim).Length);
        Order(sim, "smelting"); // masonry and smelting: 13, refused whole
        Assert.Equal(11, Queue(sim).Length);
        Assert.DoesNotContain("masonry", Queue(sim));
    }

    [Fact]
    public void NothingIsRecommendedWhileTheQueueHoldsATech()
    {
        var sim = Flat();
        Hall(sim, 0, 10, 10, amount: 0);
        Assert.NotNull(sim.Automation.Recommend(0));
        Order(sim, "archery");
        Assert.Null(sim.Economy.Researching(0));
        Assert.Null(sim.Automation.Recommend(0));
        sim.Run(Automation.AutomationSystem.AdviceTicks + 1);
        Assert.DoesNotContain(sim.Events.All, e => e.Player == 0 && e.Kind == GameEventKind.ResearchRecommended);
    }

    [Fact]
    public void TheQueueIsInTheStateHashAndTheCommandLog()
    {
        var a = Flat();
        var b = Flat();
        Hall(a, 0, 4, 4, amount: 0);
        Hall(b, 0, 4, 4, amount: 0);
        a.Step();
        b.Step();
        Assert.Equal(a.StateHash(), b.StateHash());
        Order(a, "farming");
        b.Step();
        Assert.NotEqual(a.StateHash(), b.StateHash());
        Order(b, "farming");
        a.Step();
        Assert.Equal(a.StateHash(), b.StateHash());

        var log = new CommandLog { Seed = 5, SizeX = 64, SizeY = 32, SizeZ = 64, Ticks = 100, StartBuildings = true };
        log.Add(3, new QueueResearchCommand(0, "smelting"));
        log.Add(4, new QueueResearchCommand(1, "masonry", Remove: true));
        string text = log.ToString();
        Assert.Contains("\n3 queue-research 0 add smelting\n", text);
        Assert.Contains("\n4 queue-research 1 remove masonry\n", text);
        var copy = CommandLog.Parse(text);
        Assert.Equal(log.Commands, copy.Commands);
        Assert.Equal(text, copy.ToString());
    }
}
