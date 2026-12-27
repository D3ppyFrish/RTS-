using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The story of the war told at the end of a match (see <see cref="WarStory"/>).</summary>
public class WarStoryTests
{
    private const int Ground = 3;

    private static Simulation WithStarts(params int[] players)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, Ground));
        for (int k = 0; k < players.Length; k++)
            sim.Map.Starts.Add(new StartArea(players[k], 16 + 120 * k, Ground + 1, 48));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static Building Hall(Simulation sim, int player) =>
        Assert.Single(sim.Buildings.All, b => b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall);

    private static void Raze(Simulation sim, Building b)
    {
        foreach (var t in b.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(b.Owner, b.X + t.X, b.Y + t.Y, b.Z + t.Z));
    }

    [Fact]
    public void StrengthIsWhatTheSoldiersAndAThirdOfTheBuildingsAreWorth()
    {
        var sim = WithStarts(0, 1);
        sim.SpawnUnit(0, "spearman", 30, 30);
        sim.SpawnUnit(0, "spearman", 31, 30);
        sim.SpawnUnit(0, "worker", 32, 30); // workers are not strength
        sim.SpawnUnit(1, "spearman", 120, 30);
        sim.Step();
        var spear = sim.Content.Unit("spearman").Cost.Sum(c => c.Amount);
        var hall = Hall(sim, 0).Def.Cost.Sum(c => c.Amount);
        Assert.Equal(2 * spear + hall / 3, sim.Stats.Samples(0)[0].Strength);
        Assert.Equal(spear + hall / 3, sim.Stats.Samples(1)[0].Strength);
        Assert.Equal(sim.Stats.Samples(0)[0].Strength, MatchStats.Value(sim.Stats.Samples(0)[0], StatKind.Strength));
    }

    [Fact]
    public void TheLastTownHallFallingEndsTheStoryThere()
    {
        var sim = WithStarts(0, 1);
        sim.Run(40);
        var hall = Hall(sim, 1);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Raze(sim, hall);
        long at = sim.Tick;
        sim.Step();
        Assert.True(sim.Match.Over);
        var fall = Assert.Single(sim.Stats.HallFalls);
        Assert.Equal((at, 1, cx, cz), (fall.Tick, fall.Owner, fall.X, fall.Z));

        ulong before = sim.StateHash();
        var story = WarStory.Tell(sim);
        Assert.Equal(before, sim.StateHash()); // telling it changes nothing
        Assert.Equal(0, story.Winner);
        Assert.Equal(1, story.Rival);
        Assert.Equal(FinaleKind.HallFell, story.Finale);
        Assert.Equal((cx, cz), (story.FinalX, story.FinalZ));
        Assert.Equal(WarStory.Cap(WarStory.Of(sim, 1)) + " last town hall falls", story.FinalCaption);
        var beat = Assert.Single(story.Beats, b => b.Kind == StoryBeatKind.HallFell);
        Assert.Contains("last town hall fell", beat.Text);
        Assert.Equal("The One-Minute War", story.Name);
        Assert.False(string.IsNullOrEmpty(story.Decided));
    }

    [Fact]
    public void ABattleIsToldWithItsWinnerPlaceAndStandouts()
    {
        var sim = WithStarts(0, 1);
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 76 + k % 4, 44 + k / 4);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 84 + k % 3, 44 + k / 3);
        sim.Run(90 * Simulation.TicksPerSecond);
        Raze(sim, Hall(sim, 1));
        sim.Step();
        Assert.True(sim.Match.Over);

        var story = WarStory.Tell(sim);
        var battle = Assert.Single(story.Battles);
        Assert.Equal(0, battle.Winner);
        Assert.Equal(new[] { 0, 1 }, battle.Sides);
        // Every loser fell there or gave up (Units/PrisonerSystem.cs), some of them later, run down in the chase far off.
        Assert.True(battle.Fallen + sim.Prisoners.Taken >= 6);
        Assert.Equal("the battle " + WarStory.Place(sim, battle.X, battle.Z), battle.Name);
        Assert.Contains(story.Beats, b => b.Kind == StoryBeatKind.Battle && b.Text.StartsWith(WarStory.Cap(battle.Name) + ": the "));
        Assert.NotEmpty(story.Standouts);
        Assert.Equal(0, story.Standouts[0].Owner);
        Assert.All(story.Standouts, s => Assert.True(s.Owner == 0 || !s.Alive)); // the losers all fell
        // The winners first; of the losers at most the one who stood out most.
        Assert.True(story.Standouts.Count(s => s.Owner != 0) <= 1);
        // The beats are in the order they happened.
        Assert.Equal(story.Beats.OrderBy(b => b.Tick).Select(b => b.Tick), story.Beats.Select(b => b.Tick));
    }

    [Fact]
    public void ABattleStillFoughtWhenTheWarEndsGoesToTheWinnerOfTheWar()
    {
        var sim = WithStarts(0, 1);
        // The losers' spearmen are getting the better of it when their hall falls behind them.
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "spearman", 80 + k % 2, 44 + k / 2);
        for (int k = 0; k < 12; k++) sim.SpawnUnit(1, "spearman", 84 + k % 4, 44 + k / 4);
        sim.SpawnUnit(0, "marshal", 20, 30);
        int Left(int owner)
        {
            int n = 0;
            for (int i = 0; i < sim.Units.Count; i++)
                if (sim.Units.Owner[i] == owner && sim.Units.Hp[i] > 0 && sim.Content.Units[sim.Units.Def[i]].Id == "spearman") n++;
            return n;
        }
        for (int t = 0; t < 90 * Simulation.TicksPerSecond && Left(0) > 1; t++) sim.Step();
        Assert.True(Left(0) <= 1 && Left(1) > Left(0));
        Raze(sim, Hall(sim, 1));
        sim.Step();
        Assert.True(sim.Match.Over);

        var story = WarStory.Tell(sim);
        var battle = Assert.Single(story.Battles);
        Assert.Equal(0, battle.Winner);
        // A hero is told even with no kills of his own.
        Assert.Contains(story.Standouts, s => s.Hero && s.Owner == 0);
    }

    [Fact]
    public void TakingTheLeadIsATurningPoint()
    {
        var sim = WithStarts(0, 1);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 120 + k, 30);
        sim.Run(MatchStats.SampleTicks + 1);
        for (int k = 0; k < 20; k++) sim.SpawnUnit(0, "spearman", 20 + k % 10, 30 + k / 10);
        sim.Run(MatchStats.SampleTicks);
        sim.Schedule(sim.Tick, new SurrenderCommand(1));
        sim.Step();
        Assert.True(sim.Match.Over);

        var story = WarStory.Tell(sim);
        var lead = Assert.Single(story.Beats, b => b.Kind == StoryBeatKind.Lead);
        Assert.Equal((0, 1), (lead.Player, lead.Other));
        Assert.StartsWith($"The {sim.FactionOf(0).Name} took the lead from the {sim.FactionOf(1).Name}", lead.Text);
        // Given up with their hall standing: the camera ends on it.
        Assert.Equal(FinaleKind.Surrender, story.Finale);
        Assert.Contains("gave up with", story.Decided);
        Assert.Contains("A comeback", story.Decided);
    }

    [Fact]
    public void ALeadPassingBetweenAlliesIsNoTurningPointAndASmallFightDecidesNothing()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(280, 16, 96, Ground));
        for (int k = 0; k < 3; k++) sim.Map.Starts.Add(new StartArea(k, 16 + 120 * k, Ground + 1, 48));
        sim.PlaceStartingBuildings();
        sim.Allies.SetTeam(0, 0);
        sim.Allies.SetTeam(1, 0);
        sim.Allies.SetTeam(2, 1);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(2, "spearman", 250 + k, 30);
        sim.Run(MatchStats.SampleTicks + 1);
        // The first ally grows strongest, then the second outgrows it: one side the whole time.
        for (int k = 0; k < 20; k++) sim.SpawnUnit(0, "spearman", 20 + k % 10, 30 + k / 10);
        sim.Run(MatchStats.SampleTicks);
        for (int k = 0; k < 40; k++) sim.SpawnUnit(1, "spearman", 130 + k % 10, 20 + k / 10);
        sim.Run(MatchStats.SampleTicks);
        sim.Schedule(sim.Tick, new SurrenderCommand(2));
        sim.Step();
        Assert.True(sim.Match.Over);

        var story = WarStory.Tell(sim);
        Assert.All(story.Beats.Where(b => b.Kind == StoryBeatKind.Lead), b => Assert.False(sim.Allies.Allied(b.Player, b.Other)));
        // No battle was fought, so none decided it.
        Assert.DoesNotContain("decided it", story.Decided);
        Assert.Equal("the Settlers and their allies".Replace("Settlers", sim.FactionOf(0).Name), WarStory.Side(sim, 0));
        Assert.Equal(WarStory.The(sim, 2), WarStory.Side(sim, 2));
    }

    [Fact]
    public void PlacesAreNamedByTownOrByWhereOnTheMap()
    {
        var sim = WithStarts(0, 1);
        var hall = Hall(sim, 0);
        Assert.Equal($"at {WarStory.Of(sim, 0)} town", WarStory.Place(sim, hall.X, hall.Z));
        Assert.Equal("in the heart of the land", WarStory.Place(sim, 80, 48));
        Assert.Equal("in the north", WarStory.Place(sim, 80, 2));
        Assert.Equal("in the south-east", WarStory.Place(sim, 158, 94));
    }

    [Fact]
    public void ClocksAndNames()
    {
        Assert.Equal("0:00", WarStory.Clock(0));
        Assert.Equal("12:05", WarStory.Clock((12 * 60 + 5) * Simulation.TicksPerSecond));
        Assert.Equal("1:02:03", WarStory.Clock((3600 + 123) * Simulation.TicksPerSecond));
        var sim = WithStarts(0, 1);
        Assert.Equal($"the {sim.FactionOf(1).Name}", WarStory.The(sim, 1));
        Assert.Equal("The Orcs", WarStory.Cap("the Orcs"));
    }
}
