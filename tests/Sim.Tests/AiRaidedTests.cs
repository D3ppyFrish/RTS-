using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players raided by a gnolls' war camp (AiPlayer.Raided.cs): the raiders are enemies to its defence like a
/// rival's soldiers, the camp is known to it from the first raid, and its hunting parties go for that camp while its
/// raiders are out, when the few left at home are worth little.
/// </summary>
public class AiRaidedTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int HallX = 24, HallZ = 128;

    private static Simulation WithSpearmen(int count)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, HallX, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < count; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        return sim;
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    /// <summary>
    /// Twelve spearmen cannot take on a full camp of seven gnolls, so no party goes for it before it raids. On the
    /// fifteenth minute four gnolls come at the town hall: they are met at the hall and cut down, the camp is known to be
    /// the raider's, and with only three left at home a party goes and clears it, hoard and all.
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ARaidIsFoughtOffAndTheCampThatSentItCleared(AiLevel level)
    {
        var sim = WithSpearmen(12);
        var hall = sim.Economy.TownHall(0)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), HallX + 110, HallZ + 20)!;
        var ai = new AiPlayer(0, 1, level);

        Assert.True(Play(sim, ai, () => lair.Raiders.Count > 0, 902 * Tps), "the camp to raid");
        Assert.Equal(7, lair.Pack.Count);
        Assert.Equal(0, ai.Hunts);
        Assert.NotEqual(lair.Id, ai.HuntLair);
        var raiders = lair.Raiders.ToArray();
        int food = hall.Stock[(int)Good.Food];

        Play(sim, ai, () => false, 1);
        Assert.Equal(new[] { lair.Id }, ai.RaidedBy);
        bool sent = false;
        bool done = Play(sim, ai, () => (sent |= ai.HuntLair == lair.Id) && lair.Cleared, 6 * 60 * Tps);
        Assert.True(done, string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}")) + $"\npack {lair.Pack.Count} raiders {lair.Raiders.Count} sent {sent}");
        Assert.All(raiders, id => Assert.True(sim.Units.IndexOf(id) < 0));
        Assert.Equal(0, lair.ClearedBy);
        Assert.InRange(hall.Stock[(int)Good.Food], food - 25, int.MaxValue);
    }
    /// <summary>
    /// In Survival the waves of the wild come from no lair, but they are out to raze its town all the same: once a wave is
    /// by its buildings Hard defends against it as against raiders, and sees it off with the hall standing.
    /// </summary>
    [Fact]
    public void ASurvivalWaveIsMetAsRaiders()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Survival = 0;
        sim.Map.Starts.Add(new StartArea(0, HallX + 100, Ground + 1, HallZ));
        sim.Map.Starts.Add(new StartArea(1, HallX + 200, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", hall.X - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);

        Assert.True(Play(sim, ai, () => sim.Waves.Out.Count > 0, (int)SurvivalSystem.FirstWaveTicks + Tps), "the first wave");
        var wave = sim.Waves.Out[0];
        bool defended = false;
        bool beaten = Play(sim, ai, () => (defended |= ai.Doing == "defend") && sim.Waves.Beaten > 0, 3 * 60 * Tps);
        Assert.True(defended, "it defends against the wave");
        Assert.True(beaten, string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}")));
        Assert.All(wave.Monsters, id => Assert.True(sim.Units.IndexOf(id) < 0));
        Assert.NotNull(sim.Economy.TownHall(0));
    }
}
