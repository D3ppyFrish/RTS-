using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players and lightning rods: once a smart computer player has lived through a storm and has a barracks, it
/// puts up a rod whose reach takes in its town hall; after more storms, rods by its tall buildings too, never more than
/// <see cref="AiPlayer.MostRods"/>. Without storms, or at Classic, it builds none.
/// </summary>
public class AiRodTests
{
    private const int Ground = 6;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A town in the west of a flat map with a barracks, and a rival's town hall in the east, with day, night and weather on.</summary>
    private static (Simulation Sim, Building Hall) Town(Weather weather)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 24, 192, Ground));
        sim.Fog = false;
        sim.DayNight = true;
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 160, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 4; k++) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 14 + 6 * k, 60));
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 24, 130));
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 30 + k, 110);
        sim.Conditions.SetWeather(weather, 2L * Conditions.DayTicks, weather);
        return (sim, hall);
    }

    private static void Play(Simulation sim, AiPlayer ai, int seconds, Building hall)
    {
        for (int s = 0; s < seconds; s++)
        {
            foreach (var (good, n) in new[] { (Good.Food, 1500), (Good.Wood, 800), (Good.Stone, 600), (Good.Iron, 100) })
                hall.Stock[(int)good] = Math.Max(hall.Stock[(int)good], n);
            for (int t = 0; t < Tps; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
        }
    }

    private static Building[] Rods(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Rod > 0).ToArray();

    private static bool Reaches(Building rod, Building b)
    {
        long dx = rod.X - (b.X + b.Def.SizeX / 2), dz = rod.Z - (b.Z + b.Def.SizeZ / 2);
        return dx * dx + dz * dz <= (long)rod.Def.Rod * rod.Def.Rod;
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void AfterAStormASmartComputerPutsARodOverItsTownHall(AiLevel level)
    {
        var (sim, hall) = Town(Weather.Storm);
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 90, hall);
        Assert.Equal(1, ai.StormsSeen);
        var rod = Assert.Single(Rods(sim));
        Assert.True(rod.Active, "the rod is built");
        Assert.True(Reaches(rod, hall), $"the rod at {rod.X},{rod.Z} reaches the town hall");
        // A bolt aimed at the hall runs down the rod.
        var s = sim.Lightning.StrikeAt(hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2)!.Value;
        Assert.True(s.Grounded);

        Play(sim, ai, 30, hall); // one storm, nothing tall but the hall: one rod is enough
        Assert.Single(Rods(sim));
    }

    [Fact]
    public void AfterMoreStormsItCoversItsTallBuildingsToo()
    {
        var (sim, hall) = Town(Weather.Storm);
        // A stone tower well out of the hall's rod's reach.
        var tower = sim.Economy.PlaceFinished(0, sim.Content.Building("stone_tower"), 70, 130)!;
        Assert.NotNull(tower);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 60, hall);
        Assert.Single(Rods(sim));
        Assert.DoesNotContain(Rods(sim), r => Reaches(r, tower)); // one storm: only the hall
        sim.Conditions.SetWeather(Weather.Clear, 10 * Tps, Weather.Storm);
        Play(sim, ai, 15, hall);
        sim.Conditions.SetWeather(Weather.Storm, 2L * Conditions.DayTicks, Weather.Storm);
        Play(sim, ai, 150, hall);
        Assert.Equal(2, ai.StormsSeen);
        var rods = Rods(sim);
        Assert.InRange(rods.Length, 2, AiPlayer.MostRods);
        Assert.Contains(rods, r => r.Active && Reaches(r, hall));
        Assert.Contains(rods, r => r.Active && Reaches(r, tower));
    }

    [Fact]
    public void NoStormNoRod()
    {
        var (sim, hall) = Town(Weather.Clear);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 60, hall);
        Assert.Empty(Rods(sim));

        // Without day, night and weather there are no storms to fear.
        var (off, offHall) = Town(Weather.Storm);
        off.DayNight = false;
        var offAi = new AiPlayer(0, 1, AiLevel.Hard);
        Play(off, offAi, 60, offHall);
        Assert.Equal(0, offAi.StormsSeen);
        Assert.Empty(Rods(off));
    }

    [Fact]
    public void ClassicPutsUpNoRod()
    {
        var (sim, hall) = Town(Weather.Storm);
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        Play(sim, ai, 60, hall);
        Assert.Empty(Rods(sim));
    }
}
