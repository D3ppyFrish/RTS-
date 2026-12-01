using System;
using Rts.Sim.AI;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Computer players talk round the lost bands they see (see AiPlayer.Bands.cs).</summary>
public class AiBandTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int CampX = 110, CampZ = 128;

    /// <summary>
    /// A flat map with player 0's Settlers town in the west and player 1's Orcs in the east, each with its starting
    /// units, and a band camped at (CampX, CampZ), seen by player 0's scout unless <paramref name="seen"/> is false.
    /// </summary>
    private static (Simulation Sim, int Scout) Map(bool seen = true, int campX = CampX, int campZ = CampZ)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, Ground));
        sim.Fog = true;
        sim.SetFaction(0, "settlers");
        sim.SetFaction(1, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 60, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(1, 230, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(12);
        sim.Bands.Add(campX, Ground + 1, campZ, sim.Content.Bands[0]);
        int scout = seen ? sim.SpawnUnit(0, "worker", campX - 4, campZ) : 0;
        sim.Run(2);
        return (sim, scout);
    }

    private static AiPlayer Begin(Simulation sim, int scout, AiLevel level)
    {
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 1, () => false);
        if (scout != 0) sim.Units.Remove(scout);
        return ai;
    }

    private static void Play(Simulation sim, AiPlayer ai, int ticks, Func<bool> done)
    {
        for (int t = 0; t < ticks && !done(); t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
    }

    [Theory]
    [InlineData(AiLevel.Easy)]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ItTalksRoundABandItSees(AiLevel level)
    {
        var (sim, scout) = Map();
        var ai = Begin(sim, scout, level);
        var band = sim.Bands.Bands[0];
        Play(sim, ai, 2 * 60 * Tps, () => band.Joined);
        Assert.Equal(0, band.JoinedBy);
        Play(sim, ai, 2 * AiPlayer.ArmyTicks, () => false);
        Assert.Equal(1, ai.BandsWelcomed);
        Assert.Equal(0, ai.BandRunner);
    }

    [Fact]
    public void ItLeavesBandsItHasNotSeen()
    {
        // Far out in the fog, where nothing of its sees in the first seconds.
        var (sim, _) = Map(seen: false, campX: 128, campZ: 8);
        var ai = Begin(sim, 0, AiLevel.Normal);
        Play(sim, ai, 10 * Tps, () => false);
        Assert.Equal(-1, ai.BandSought);
        Assert.False(sim.Bands.Bands[0].Joined);
    }

    [Fact]
    public void TheClassicPlayerLeavesThemBe()
    {
        var (sim, scout) = Map();
        var ai = Begin(sim, scout, AiLevel.Classic);
        Play(sim, ai, 60 * Tps, () => false);
        Assert.False(sim.Bands.Bands[0].Joined);
    }
}
