using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Match statistics (issue #388, see <see cref="MatchStats"/>).</summary>
public class MatchStatsTests
{
    private const int Ground = 3;

    private static Simulation WithStarts(params int[] players)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 96, Ground));
        for (int k = 0; k < players.Length; k++)
            sim.Map.Starts.Add(new StartArea(players[k], 16 + 60 * k, Ground + 1, 48));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static Building Hall(Simulation sim, int player) =>
        Assert.Single(sim.Buildings.All, b => b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall);

    [Fact]
    public void EachPlayerInTheMatchIsSampledEveryThirtySeconds()
    {
        var sim = WithStarts(0, 1);
        sim.SpawnUnit(0, "worker", 20, 30);
        sim.SpawnUnit(0, "worker", 22, 30);
        sim.SpawnUnit(0, "spearman", 24, 30);
        sim.SpawnUnit(0, "archer", 26, 30);
        sim.SpawnUnit(0, "caravan", 28, 30); // neither worker nor soldier
        sim.SpawnUnit(1, "spearman", 80, 30);
        sim.Run(2 * MatchStats.SampleTicks + 1);

        var mine = sim.Stats.Samples(0);
        Assert.Equal(new long[] { 0, MatchStats.SampleTicks, 2 * MatchStats.SampleTicks }, mine.Select(s => s.Tick));
        Assert.Equal(2, mine[0].Workers);
        Assert.Equal(2, mine[0].Soldiers);
        Assert.Equal(1, mine[0].Buildings); // the town hall
        Assert.Equal(1, sim.Stats.Samples(1)[0].Soldiers);
        Assert.Equal(3, sim.Stats.Samples(1).Count);
        Assert.Empty(sim.Stats.Samples(2)); // not in the match
        Assert.Equal(2, sim.Stats.PeakArmy(0));
    }

    [Fact]
    public void GoodsInStorageAndTechsAreSampled()
    {
        var sim = WithStarts(0, 1);
        var hall = Hall(sim, 0);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 0;
        hall.Stock[(int)Good.Wood] = 70;
        hall.Stock[(int)Good.Stone] = 30;
        sim.Step();
        var first = sim.Stats.Samples(0)[0];
        Assert.Equal(100, first.Stored);
        Assert.Equal(0, first.Techs);
    }

    [Fact]
    public void KillsAndLossesComeFromTheFighting()
    {
        var sim = WithStarts(0, 1);
        int victim = sim.SpawnUnit(1, "worker", 40, 30);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "spearman", 38 + k, 32);
        sim.Run(MatchStats.SampleTicks + 1);
        var mine = sim.Stats.Samples(0)[^1];
        var theirs = sim.Stats.Samples(1)[^1];
        Assert.Equal(sim.Combat.Kills(0), mine.Kills);
        Assert.Equal(sim.Combat.Losses(1), theirs.Losses);
        Assert.True(mine.Kills >= 1);
        Assert.True(theirs.Losses >= 1);
    }

    [Fact]
    public void TrainingCountsUnitsTrained()
    {
        var sim = WithStarts(0, 1);
        var hall = Hall(sim, 0);
        hall.Stock[(int)Good.Food] = 500;
        sim.Schedule(0, new TrainCommand(0, hall.Id, "worker"));
        sim.Schedule(0, new TrainCommand(0, hall.Id, "worker"));
        sim.Run(3 * 200 + 10);
        Assert.Equal(2, sim.Stats.Trained(0));
        Assert.Equal(0, sim.Stats.Trained(1));
    }

    [Fact]
    public void ALostTownHallCountsAndTheMatchEndTakesALastSample()
    {
        var sim = WithStarts(0, 1);
        sim.Run(10);
        var hall = Hall(sim, 1);
        foreach (var t in hall.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(1, hall.X + t.X, hall.Y + t.Y, hall.Z + t.Z));
        sim.Step();
        Assert.True(sim.Match.Over);
        Assert.Equal(1, sim.Stats.Lost(1));
        Assert.Equal(0, sim.Stats.Lost(0));
        Assert.Equal(sim.Match.EndTick, sim.Stats.Samples(0)[^1].Tick);
        Assert.Equal(0, sim.Stats.Samples(1)[^1].Buildings);

        // No more samples once the match is over.
        int count = sim.Stats.Samples(0).Count;
        sim.Run(MatchStats.SampleTicks + 1);
        Assert.Equal(count, sim.Stats.Samples(0).Count);
        Assert.Contains("p1", sim.Stats.Report());
    }

    [Fact]
    public void StatisticsDoNotChangeTheStateHash()
    {
        // Two identical runs, one with the statistics read along the way, end in the same state.
        var a = WithStarts(0, 1);
        var b = WithStarts(0, 1);
        a.SpawnUnit(0, "spearman", 40, 30);
        b.SpawnUnit(0, "spearman", 40, 30);
        for (int k = 0; k < MatchStats.SampleTicks + 5; k++)
        {
            a.Step();
            b.Step();
            _ = b.Stats.Take(0);
        }
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
