using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Fighting styles (see "Fighting styles" under Armies in docs/rules.md, <c>ArmySystem.Styles.cs</c>): one click that sets an
/// army's battle plan, setup and its own judgments together.
/// </summary>
public class ArmyStyleTests
{
    private static (Simulation Sim, Army Army) World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        var ids = new int[4];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(0, "spearman", 40 + k * 2, 40);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return (sim, sim.Armies.All.Last());
    }

    private static void Style(Simulation sim, Army army, ArmyStyle style, int player = 0)
    {
        sim.Schedule(sim.Tick, new ArmyStyleCommand(player, army.Id, style));
        sim.Step();
    }

    [Fact]
    public void ANewArmyIsSmart()
    {
        var (_, army) = World();
        Assert.Equal(ArmyStyle.Smart, ArmySystem.StyleOf(army));
    }

    [Fact]
    public void EachStyleSetsEverythingItNamesAndIsThenRecognised()
    {
        var (sim, army) = World();
        foreach (var style in ArmySystem.Styles.Reverse())
        {
            Style(sim, army, style);
            var s = ArmySystem.StyleOf(style);
            Assert.Equal(s.Plan, army.Plan);
            Assert.Equal(s.Formation, army.Formation);
            Assert.Equal(s.Stance, army.Stance);
            Assert.Equal(s.FallBack, army.FallBack);
            Assert.Equal(s.ReadsBattle, army.ReadsBattle);
            Assert.Equal(s.Adapts, army.Adapts);
            Assert.Equal(s.Learns, army.Learns);
            Assert.Equal(s.Rotates, army.Rotates);
            Assert.Equal(s.Siege, army.Siege);
            Assert.Equal(style, ArmySystem.StyleOf(army));
            if (s.Plan != BattlePlan.None) Assert.Equal(ArmySystem.Preset(s.Plan), army.PlanRules);
            else Assert.Empty(army.PlanRules);
        }
    }

    [Fact]
    public void TheStylesAreAllDifferent()
    {
        var all = ArmySystem.Styles.Select(ArmySystem.StyleOf).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void ChangingOneSettingMakesItTheirOwnMixAndAStyleBringsItBack()
    {
        var (sim, army) = World();
        Style(sim, army, ArmyStyle.Cautious);
        sim.Schedule(sim.Tick, new ArmyRotateCommand(0, army.Id, false));
        sim.Step();
        Assert.Equal(ArmyStyle.Own, ArmySystem.StyleOf(army));
        Style(sim, army, ArmyStyle.Cautious);
        Assert.Equal(ArmyStyle.Cautious, ArmySystem.StyleOf(army));
    }

    [Fact]
    public void EditedRulesAreTheirOwnAndPickingTheStyleAgainRestoresThePlan()
    {
        var (sim, army) = World();
        Style(sim, army, ArmyStyle.HoldTheLine);
        var rules = ArmySystem.Preset(BattlePlan.HoldTheLine).Take(2).ToArray();
        sim.Schedule(sim.Tick, new ArmyPlanCommand(0, army.Id, BattlePlan.HoldTheLine, rules));
        sim.Step();
        Assert.Equal(ArmyStyle.Own, ArmySystem.StyleOf(army));
        Style(sim, army, ArmyStyle.HoldTheLine);
        Assert.Equal(ArmyStyle.HoldTheLine, ArmySystem.StyleOf(army));
        Assert.Equal(ArmySystem.Preset(BattlePlan.HoldTheLine), army.PlanRules);
    }

    [Fact]
    public void AStyleLeavesTrainingAndTheGoalAlone()
    {
        var (sim, army) = World();
        sim.Schedule(sim.Tick, new ArmyStrengthCommand(0, army.Id, true));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 60, 60));
        sim.Step();
        Style(sim, army, ArmyStyle.Manual);
        Assert.True(army.Keep);
        Assert.Equal(ArmyGoal.Hold, army.Goal);
    }

    [Fact]
    public void OnlyTheOwnerCanSetAStyleAndOwnChangesNothing()
    {
        var (sim, army) = World();
        Style(sim, army, ArmyStyle.Manual, player: 1);
        Assert.Equal(ArmyStyle.Smart, ArmySystem.StyleOf(army));
        Style(sim, army, ArmyStyle.Own);
        Assert.Equal(ArmyStyle.Smart, ArmySystem.StyleOf(army));
    }

    [Fact]
    public void TheSameStylesGiveTheSameHash()
    {
        ulong Run()
        {
            var (sim, army) = World();
            Style(sim, army, ArmyStyle.Aggressive);
            for (int t = 0; t < 40; t++) sim.Step();
            Style(sim, army, ArmyStyle.Cautious);
            for (int t = 0; t < 40; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void TheStyleCommandIsLoggedAndReadBack()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 20\n12 army-style 0 3 HoldTheLine\n");
        Assert.Equal(new ArmyStyleCommand(0, 3, ArmyStyle.HoldTheLine), log.Commands.Single().Command);
        Assert.Contains("12 army-style 0 3 HoldTheLine", log.ToString());
    }
}
