using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Research recommendations (issue #329): the game recommends a tech through an alert; no governor researches.</summary>
public class ResearchAdviceTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>Player 0's town hall at (20, 20) on a flat map with goods in it.</summary>
    private static (Simulation Sim, Building Hall) Town()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 3000;
        hall.Stock[(int)Good.Food] = 3000;
        hall.Stock[(int)Good.Stone] = 1000;
        return (sim, hall);
    }

    private static List<GameEvent> Advice(Simulation sim, int player = 0) =>
        sim.Events.All.Where(e => e.Player == player && e.Kind == GameEventKind.ResearchRecommended).ToList();

    private static void Research(Simulation sim, int player, string tech) => sim.Economy.Grant(player, sim.Content.Tech(tech));

    private static void Govern(Simulation sim, Building hall, GovernorFocus focus)
    {
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, focus));
        sim.Step();
        Assert.Equal(focus, hall.Governor);
    }

    [Fact]
    public void WithNothingResearchedTheAlertRecommendsWhatFarmsNeed()
    {
        var (sim, hall) = Town();
        sim.Run(AutomationSystem.AdviceTicks + 1);
        var e = Assert.Single(Advice(sim));
        Assert.Equal("farming", sim.Content.Techs[e.Def].Id);
        Assert.Equal(0, e.Subject); // no governor
        Assert.Equal("farm", sim.Content.Buildings[EventLog.AdviceBuilding(e)].Id);
        Assert.Equal(-1, EventLog.AdviceUnit(e));
        Assert.Equal((hall.X + hall.MaxX) / 2, e.X);
    }

    [Fact]
    public void NothingIsRecommendedWhileResearchingOrWithoutATownHall()
    {
        var (sim, _) = Town();
        sim.Schedule(0, new ResearchCommand(0, "farming"));
        sim.Run(AutomationSystem.AdviceTicks + 1);
        Assert.NotNull(sim.Economy.Researching(0));
        Assert.Null(sim.Automation.Recommend(0));
        Assert.Empty(Advice(sim));

        var bare = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));
        bare.Run(AutomationSystem.AdviceTicks + 1);
        Assert.Null(bare.Automation.Recommend(0));
        Assert.Empty(Advice(bare));
    }

    [Fact]
    public void TheSameTechIsNotRecommendedAgainForAFewMinutes()
    {
        var (sim, _) = Town();
        sim.Run(AutomationSystem.AdviceRepeatTicks - Tps);
        Assert.Single(Advice(sim));
        sim.Run(2 * Tps + AutomationSystem.AdviceTicks);
        Assert.Equal(2, Advice(sim).Count);
        Assert.All(Advice(sim), e => Assert.Equal("farming", sim.Content.Techs[e.Def].Id));
    }

    [Fact]
    public void WithFarmingTheBarracksSoldiersTechsAreRecommendedInTheirOrder()
    {
        var (sim, _) = Town();
        Research(sim, 0, "farming");
        Assert.Null(sim.Automation.Recommend(0)); // no barracks: nothing worth getting yet

        Place(sim, 0, "barracks", 40, 20);
        var advice = sim.Automation.Recommend(0)!.Value;
        Assert.Equal("archery", advice.Tech.Id);
        Assert.Equal("archer", advice.Unit!.Id);
        Assert.Equal(GovernorFocus.None, advice.Focus);

        Research(sim, 0, "archery");
        advice = sim.Automation.Recommend(0)!.Value;
        Assert.Equal("horse_breeding", advice.Tech.Id);
        Assert.Equal("rider", advice.Unit!.Id);

        sim.Run(AutomationSystem.AdviceTicks + 1);
        var e = Assert.Single(Advice(sim));
        Assert.Equal("horse_breeding", sim.Content.Techs[e.Def].Id);
        Assert.Equal("rider", sim.Content.Units[EventLog.AdviceUnit(e)].Id);
    }

    [Fact]
    public void TheRecommendationFollowsTheGovernorsFocus()
    {
        var (sim, hall) = Town();
        Research(sim, 0, "farming");
        Place(sim, 0, "barracks", 40, 20);

        Govern(sim, hall, GovernorFocus.Growth);
        var growth = sim.Automation.Recommend(0)!.Value;
        Assert.Equal("tools", growth.Tech.Id); // smelting needs tools first
        Assert.Equal("smelter", growth.Building!.Id);
        Assert.Equal(GovernorFocus.Growth, growth.Focus);

        Govern(sim, hall, GovernorFocus.Defence); // ranged soldiers only: archery, never horses
        Assert.Equal("archery", sim.Automation.Recommend(0)!.Value.Tech.Id);
        Research(sim, 0, "archery");
        Assert.Null(sim.Automation.Recommend(0));

        Govern(sim, hall, GovernorFocus.Army);
        Assert.Equal("horse_breeding", sim.Automation.Recommend(0)!.Value.Tech.Id);

        sim.Run(AutomationSystem.AdviceTicks + 1);
        var e = Advice(sim)[^1]; // after the Growth governor's, on the first tick
        Assert.Equal("horse_breeding", sim.Content.Techs[e.Def].Id);
        Assert.Equal((int)GovernorFocus.Army, e.Subject);
    }

    [Fact]
    public void NoGovernorResearchesByItselfInAnyMode()
    {
        foreach (var focus in new[] { GovernorFocus.Growth, GovernorFocus.Army, GovernorFocus.Defence })
        foreach (var mode in new[] { GovernorMode.Zones, GovernorMode.On })
        {
            var (sim, hall) = Town();
            for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
            var given = new List<(long, Command)>();
            sim.Automation.Record = given;
            sim.Schedule(0, new GovernCommand(0, hall.Id, focus, mode));
            sim.Run(3 * 60 * Tps);
            Assert.DoesNotContain(given, g => g.Item2 is ResearchCommand);
            Assert.Null(sim.Economy.Researching(0));
            Assert.False(sim.Economy.HasTech(0, sim.Content.Tech("farming")), $"{focus} {mode}");
            Assert.Contains(Advice(sim), e => sim.Content.Techs[e.Def].Id == "farming" && e.Subject == (int)focus);
        }
    }

    [Fact]
    public void AdviceChangesNothingInTheMatch()
    {
        var (a, _) = Town();
        var (b, _) = Town();
        b.Automation.Enabled = false; // no advice at all (and nothing else automatic in this town)
        a.Run(2 * AutomationSystem.AdviceTicks);
        b.Run(2 * AutomationSystem.AdviceTicks);
        Assert.NotEmpty(Advice(a));
        Assert.Empty(Advice(b));
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
