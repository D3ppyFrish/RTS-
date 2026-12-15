using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Achievements (issue #407): goals earned across matches, checked when a match ends (see <see cref="Achievements"/>).</summary>
public class AchievementTests
{
    private const int Ground = 3;

    private static Simulation WithStarts(int count, bool testMode = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(32 + 30 * count, 16, 96, Ground));
        sim.TestMode = testMode;
        for (int k = 0; k < count; k++)
            sim.Map.Starts.Add(new StartArea(k, 16 + 30 * k, Ground + 1, 48));
        sim.PlaceStartingBuildings();
        return sim;
    }

    /// <summary>Everyone but <paramref name="winner"/> surrenders now, so <paramref name="winner"/> wins by conquest.</summary>
    private static void WinFor(Simulation sim, int winner)
    {
        foreach (int p in sim.Match.Players)
            if (p != winner) sim.Schedule(sim.Tick, new SurrenderCommand(p));
        sim.Step();
        Assert.Equal(winner, sim.Match.Winner);
    }

    private static readonly Func<int, AiLevel?> Normal = _ => AiLevel.Normal;

    private static bool Meets(Simulation sim, int player, AchievementDef a, Func<int, AiLevel?>? levelOf = null) =>
        Achievements.Meets(sim, player, a, levelOf ?? Normal);

    [Fact]
    public void TheGamesAchievementsLoadWithAWinForEveryFaction()
    {
        var db = ContentLoader.LoadEmbedded();
        Assert.NotEmpty(db.Achievements);
        Assert.Equal(db.Achievements.Count, db.Achievements.Select(a => a.Id).Distinct().Count());
        foreach (var f in db.Factions)
            Assert.Contains(db.Achievements, a => a.Win && a.Faction == f && a.Way == WinWay.Any);
        var hard = db.Achievements.Single(a => a.Id == "hard_victory");
        Assert.Equal((true, (AiLevel?)AiLevel.Hard), (hard.Win, hard.Level));
        Assert.Equal(WinWay.Dominion, db.Achievements.Single(a => a.Id == "dominion").Way);
        Assert.Equal(0, db.Achievements.Single(a => a.Id == "not_one_stone").MaxLost);
        Assert.Equal(-1, db.Achievements.Single(a => a.Id == "first_victory").MaxLost);
        Assert.All(db.Achievements, a => Assert.False(string.IsNullOrEmpty(a.Description), a.Id));
    }

    [Fact]
    public void BadAchievementsAreReported()
    {
        var files = ContentTests.Files();
        files["achievements.json"] = """
            [ { "id": "a", "name": "A", "description": "x", "faction": "goblins" },
              { "id": "b", "name": "B", "description": "x", "way": "dominion" },
              { "id": "c", "name": "C", "description": "x", "win": true, "level": "brutal" },
              { "id": "c", "name": "C", "description": "x" },
              { "id": "d", "name": "D", "description": "x", "speed": 3 } ]
            """;
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("achievements.json: achievement 'a': \"faction\" is \"goblins\", which is not a faction"));
        Assert.Contains(e.Errors, m => m.StartsWith("achievements.json: achievement 'b': \"way\" is for an achievement that needs a win"));
        Assert.Contains(e.Errors, m => m.StartsWith("achievements.json: achievement 'c': \"level\" is \"brutal\", which is not one of: classic, easy, normal, hard"));
        Assert.Contains(e.Errors, m => m.StartsWith("achievements.json: achievement 'c': another achievement already has this id"));
        Assert.Contains(e.Errors, m => m.StartsWith("achievements.json: achievement 'd': unknown field \"speed\""));
    }

    [Fact]
    public void AchievementsDoNotChangeTheDataHash()
    {
        var files = ContentTests.Files();
        files["achievements.json"] = "[]";
        var changed = ContentLoader.Load(files);
        Assert.Empty(changed.Achievements);
        Assert.Equal(ContentDb.Default.Hash, changed.Hash);
    }

    [Fact]
    public void NothingIsEarnedUntilTheMatchIsOverForThePlayer()
    {
        var sim = WithStarts(3);
        sim.Run(10);
        Assert.Empty(Achievements.Earned(sim, 0, Normal));
        Assert.Empty(Achievements.Earned(sim, 3, Normal)); // not in the match

        // Player 2 gives up: their match is over, but they won nothing.
        sim.Schedule(sim.Tick, new SurrenderCommand(2));
        sim.Step();
        Assert.False(sim.Match.Over);
        Assert.DoesNotContain(Achievements.Earned(sim, 2, Normal), a => a.Win);
        Assert.Empty(Achievements.Earned(sim, 0, Normal)); // still playing

        WinFor(sim, 0);
        var won = Achievements.Earned(sim, 0, Normal);
        Assert.Contains(won, a => a.Id == "first_victory");
        Assert.Contains(won, a => a.Id == "win_" + sim.FactionOf(0).Id);
        Assert.Contains(won, a => a.Id == "swift_victory");
        Assert.DoesNotContain(won, a => a.Id == "hard_victory");
        Assert.DoesNotContain(won, a => a.Id == "last_standing"); // only two rivals
        Assert.DoesNotContain(Achievements.Earned(sim, 1, Normal), a => a.Win);
        Assert.Equal(won.OrderBy(a => a.Index), won); // in the data's order
    }

    [Fact]
    public void TestModeEarnsNothing()
    {
        var sim = WithStarts(2, testMode: true);
        WinFor(sim, 0);
        Assert.Empty(Achievements.Earned(sim, 0, Normal));
    }

    [Fact]
    public void AWinMustComeTheWayAsked()
    {
        var sim = WithStarts(2);
        WinFor(sim, 1);
        Assert.True(Meets(sim, 1, new AchievementDef { Id = "a", Name = "A", Win = true }));
        Assert.True(Meets(sim, 1, new AchievementDef { Id = "a", Name = "A", Win = true, Way = WinWay.Conquest }));
        Assert.False(Meets(sim, 1, new AchievementDef { Id = "a", Name = "A", Win = true, Way = WinWay.Dominion }));
        Assert.False(Meets(sim, 1, new AchievementDef { Id = "a", Name = "A", Win = true, Way = WinWay.Ascendancy }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true }));
        Assert.True(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A" })); // asks for nothing
    }

    [Fact]
    public void ADrawIsNoWin()
    {
        var sim = WithStarts(2);
        sim.Schedule(0, new SurrenderCommand(0));
        sim.Schedule(0, new SurrenderCommand(1));
        sim.Step();
        Assert.True(sim.Match.Over);
        var win = new AchievementDef { Id = "a", Name = "A", Win = true };
        Assert.False(Meets(sim, 0, win));
        Assert.False(Meets(sim, 1, win));
    }

    [Fact]
    public void TheFactionMustBeTheOneAsked()
    {
        var sim = WithStarts(2);
        sim.SetFaction(0, sim.Content.Faction("elves"));
        WinFor(sim, 0);
        Assert.True(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true, Faction = sim.Content.Faction("elves") }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true, Faction = sim.Content.Faction("orcs") }));
        Assert.Contains(Achievements.Earned(sim, 0, Normal), a => a.Id == "win_elves");
    }

    [Fact]
    public void EveryComputerRivalMustPlayAtTheLevelAskedButPeopleCountAsAny()
    {
        var sim = WithStarts(3);
        WinFor(sim, 0);
        var hard = new AchievementDef { Id = "a", Name = "A", Win = true, Level = AiLevel.Hard };
        Assert.False(Meets(sim, 0, hard, Normal));
        Assert.True(Meets(sim, 0, hard, _ => AiLevel.Hard));
        Assert.False(Meets(sim, 0, hard, p => p == 1 ? AiLevel.Hard : AiLevel.Easy));
        Assert.True(Meets(sim, 0, hard, p => p == 1 ? AiLevel.Hard : null)); // player 2 is a person
        Assert.True(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true, Level = AiLevel.Normal }, _ => AiLevel.Hard));
    }

    [Fact]
    public void RivalsAndMinutesCount()
    {
        var sim = WithStarts(3);
        sim.Run(2 * 60 * Simulation.TicksPerSecond);
        WinFor(sim, 2);
        Assert.True(Meets(sim, 2, new AchievementDef { Id = "a", Name = "A", Rivals = 2 }));
        Assert.False(Meets(sim, 2, new AchievementDef { Id = "a", Name = "A", Rivals = 3 }));
        Assert.True(Meets(sim, 2, new AchievementDef { Id = "a", Name = "A", Win = true, Minutes = 3 }));
        Assert.False(Meets(sim, 2, new AchievementDef { Id = "a", Name = "A", Win = true, Minutes = 1 }));
    }

    [Fact]
    public void TheMatchStatisticsCount()
    {
        var sim = WithStarts(2);
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 12, 70));
        var house = sim.Buildings.All.Single(b => b.Owner == 0 && b.Def.Id == "house");
        foreach (var t in house.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(0, house.X + t.X, house.Y + t.Y, house.Z + t.Z));
        sim.Run(5);
        Assert.Equal(1, sim.Stats.Lost(0));
        WinFor(sim, 0);
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true, MaxLost = 0 }));
        Assert.True(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Win = true, MaxLost = 1 }));
        Assert.True(Meets(sim, 1, new AchievementDef { Id = "a", Name = "A", MaxLost = 0 }));
        Assert.True(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Kills = 0, Techs = 0 }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Kills = 1 }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Built = 1 }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Trained = 1 }));
        Assert.False(Meets(sim, 0, new AchievementDef { Id = "a", Name = "A", Gathered = 1 }));
    }
}
