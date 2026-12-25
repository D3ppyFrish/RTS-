using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Tutorial;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>First-time hints: when the match calls for each (see <see cref="Hints"/>), and their guide pages.</summary>
public class HintTests
{
    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static Simulation Home()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        Place(sim, 0, "town_hall", 10, 10);
        return sim;
    }

    private static bool Due(Simulation sim, string id) => Hints.Due(sim, 0, Hints.Find(id)!, out _);

    private static int[] Spearmen(Simulation sim, int n) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(0, "spearman", 26 + k % 3 * 2, 26 + k / 3 * 2)).ToArray();

    private static void Form(Simulation sim, int[] ids)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
    }

    [Fact]
    public void EveryHintHasItsWordsAndAPictureAndNoTwoShareAnId()
    {
        Assert.Equal(Hints.All.Count, Hints.All.Select(h => h.Id).Distinct().Count());
        foreach (var h in Hints.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(h.Title), h.Id);
            Assert.False(string.IsNullOrWhiteSpace(h.Text), h.Id);
            Assert.False(string.IsNullOrWhiteSpace(h.Guide), h.Id);
            Assert.False(string.IsNullOrWhiteSpace(h.Where), h.Id);
            Assert.False(string.IsNullOrWhiteSpace(h.Icon), h.Id);
            Assert.True(h.Text.Length <= 160, $"{h.Id}'s hint is too long to read at a glance");
            Assert.True(!h.NeedsControl || h.Control.Length > 0, h.Id);
        }
    }

    [Fact]
    public void ArmyHintsWaitForSoldiersThenAnArmyThenASecondArmy()
    {
        var sim = Home();
        Assert.False(Due(sim, "armies"));
        var men = Spearmen(sim, Hints.ArmySoldiers);
        Assert.True(Due(sim, "armies"));
        Assert.False(Due(sim, "battle_plans"));
        Assert.False(Due(sim, "ambush"));

        Form(sim, men.Take(3).ToArray());
        Assert.False(Due(sim, "armies")); // there is an army now
        Assert.True(Due(sim, "battle_plans"));
        Assert.True(Due(sim, "ambush"));
        Assert.False(Due(sim, "join_forces"));
        Assert.False(Due(sim, "counters")); // no enemy seen yet

        Form(sim, men.Skip(3).ToArray());
        Assert.True(Due(sim, "join_forces"));
        Assert.False(Due(sim, "general"));
        Form(sim, Spearmen(sim, 2));
        Assert.True(Due(sim, "general")); // three armies: a general to run them
    }

    [Fact]
    public void TheFlyerHintPointsAtTheFlyersTrainButtonOnceItCanBeTrained()
    {
        var sim = Home();
        Place(sim, 0, "barracks", 30, 10);
        var flyers = Hints.Find("flyers")!;
        Assert.False(Hints.Due(sim, 0, flyers, out _));
        sim.Economy.Grant(0, sim.Content.Tech("tools"));
        sim.Economy.Grant(0, sim.Content.Tech("gliding"));
        Assert.True(Hints.Due(sim, 0, flyers, out var control));
        Assert.Equal("train_glider", control);
    }

    [Fact]
    public void TheHeroSkillHintWaitsForAPickUnlessTheGamePicks()
    {
        var sim = Home();
        int hero = sim.SpawnUnit(0, "marshal", 30, 30);
        Assert.False(Due(sim, "hero_skills"));
        sim.Heroes.Earn(sim.Units.IndexOf(hero), HeroSystem.LevelRenown[0]);
        Assert.True(Due(sim, "hero_skills"));
        sim.Schedule(sim.Tick, new AutoSkillsCommand(0, true));
        sim.Step();
        Assert.False(Due(sim, "hero_skills"));
    }

    [Fact]
    public void TheGovernorHintWaitsForASecondTown()
    {
        var sim = Home();
        Assert.False(Due(sim, "governor"));
        Place(sim, 0, "town_hall", 80, 80);
        Assert.True(Due(sim, "governor"));
    }

    [Fact]
    public void AutomationComesAfterTheFirstMinuteAndAHalf()
    {
        var sim = Home();
        Assert.False(Due(sim, "automation"));
        for (int t = 0; t < Hints.AutomationSeconds * Simulation.TicksPerSecond; t++) sim.Step();
        Assert.True(Due(sim, "automation"));
        // Not once the town already runs itself.
        sim.Schedule(sim.Tick, new AutomateAllCommand(0, true));
        sim.Step();
        Assert.True(sim.Economy.AutoWorkers(0));
        Assert.False(Due(sim, "automation"));
    }

    [Fact]
    public void TheActionCameraHintWaitsForASecondBattleAndNoNewHintShowsAtTheStart()
    {
        var sim = Home();
        Assert.False(Due(sim, "action_camera"));
        foreach (var id in new[] { "world_events", "treasure_wreck", "vaults", "action_camera" })
        {
            Assert.NotNull(Hints.Find(id));
            Assert.False(Due(sim, id), id);
        }
    }

    [Fact]
    public void CheckingHintsChangesNothingInTheMatch()
    {
        var sim = Home();
        Spearmen(sim, 6);
        ulong before = sim.StateHash();
        foreach (var h in Hints.All) Hints.Due(sim, 0, h, out _);
        Assert.Equal(before, sim.StateHash());
    }

    [Fact]
    public void TheGuideHasAPageForEveryHintFoundBySearch()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(32, 8, 32, 3)).Content;
        var guide = Codex.Entries(db, CodexSection.Guide);
        Assert.Equal(Hints.All.Select(h => h.Id), guide.Select(e => e.Id));
        var ambush = Codex.Find(db, CodexSection.Guide, "ambush")!;
        Assert.Equal("Set an ambush", ambush.Name);
        Assert.Contains("hides", ambush.Description);
        Assert.Contains(guide, e => e.Id == "spell_combos" && Codex.Matches(e, "lightning water"));
        Assert.Contains(guide, e => e.Id == "sky_raiders" && Codex.Matches(e, "harpies")); // by its keywords
        Assert.DoesNotContain(guide, e => e.Id == "boss" && Codex.Matches(e, "caravan"));
    }
}
