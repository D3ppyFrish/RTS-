using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Hard computer players and mine galleries: digging in to an enemy gallery heard under their wall.</summary>
public class AiGalleryTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 10;
    private const int Front = 70, Core = 71, Back = 72; // its stone wall across the map, three thick, its town to the south

    private static Simulation Town()
    {
        var w = TestWorlds.Flat(128, 24, 128, Ground);
        var sim = TestWorlds.Sim(w);
        sim.Fog = false;
        sim.Map.Starts.Add(new StartArea(0, 64, Ground + 1, 112));
        sim.PlaceStartingBuildings();
        for (int x = 1; x < 127; x++)
        {
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_facing"), x, Front);
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_wall"), x, Core);
            sim.Economy.PlaceFinished(0, sim.Content.Building("stone_facing"), x, Back);
        }
        sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 64, 40)!.Stock[(int)Good.Wood] = 300;
        return sim;
    }

    [Theory]
    [InlineData(AiLevel.Hard, true)]
    [InlineData(AiLevel.Normal, false)]
    public void HardDigsInToAMineItHearsAndSpoilsIt(AiLevel level, bool spoils)
    {
        var sim = Town();
        var ai = new AiPlayer(0, 1, level);
        sim.SpawnUnit(0, "sapper", 64, 86);
        sim.SpawnUnit(0, "sapper", 65, 86);
        var crew = Enumerable.Range(0, 2).Select(k => sim.SpawnUnit(1, "sapper", 63 + k, 60)).ToArray();
        sim.Schedule(sim.Tick, new UndermineCommand(1, crew, 64, Front));
        sim.Step();
        var g = Assert.Single(sim.Economy.Galleries);
        for (int t = 0; t < 150 * Tps && sim.Economy.Galleries.Count > 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(g.Heard(0));
        var end = sim.Economy.GalleryEnded(g.Id);
        if (spoils)
        {
            Assert.Equal(GalleryEnd.Countermined, end);
            Assert.True(ai.Countermines > 0);
            Assert.NotNull(sim.Buildings.AtColumn(64, Core));
        }
        else
        {
            Assert.Equal(0, ai.Countermines); // left to the alert (its soldiers may still go for the sappers they see)
        }
    }

    private const int WallX = 80;

    [Fact]
    public void AHardWaveUnderminesAThickWallAndTheWallComesDown() => UndermineWave(sappersByHall: false);

    /// <summary>
    /// The sappers standing by the town hall, behind the soldiers: picked nearest the target first, they were always the ones
    /// kept home as its guard, and no wave of a real match ever had a crew to mine with. Now a wave takes a crew of them along.
    /// </summary>
    [Fact]
    public void AHardWaveTakesItsSappersFromHomeToUndermineAThickWall() => UndermineWave(sappersByHall: true);

    private static void UndermineWave(bool sappersByHall)
    {
        const int size = 128;
        var w = TestWorlds.Flat(size, 32, size, Ground);
        var sim = TestWorlds.Sim(w);
        sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
        sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
        sim.PlaceStartingBuildings();
        for (int z = 1; z < size - 1; z++)
        {
            sim.Economy.PlaceFinished(1, sim.Content.Building("stone_facing"), WallX - 1, z);
            sim.Economy.PlaceFinished(1, sim.Content.Building("stone_wall"), WallX, z);
            sim.Economy.PlaceFinished(1, sim.Content.Building("stone_facing"), WallX + 1, z);
        }
        foreach (int z in new[] { 0, size - 1 }) TestWorlds.Box(w, WallX - 1, 1, z, WallX + 1, 30, z, BlockType.Bedrock);
        for (int k = 0; k < (sappersByHall ? 14 : 8); k++) sim.SpawnUnit(0, "spearman", 40 + k, 60);
        var sappers = sappersByHall
            ? new[] { sim.SpawnUnit(0, "sapper", 20, 70), sim.SpawnUnit(0, "sapper", 21, 70) }
            : new[] { sim.SpawnUnit(0, "sapper", 40, 66), sim.SpawnUnit(0, "sapper", 42, 66) };
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var hall = sim.Economy.TownHall(0)!;
        bool Play(Func<bool> done, int ticks)
        {
            for (int t = 0; t < ticks; t++)
            {
                if (done()) return true;
                hall.Stock[(int)Good.Wood] = Math.Max(hall.Stock[(int)Good.Wood], 200);
                hall.Stock[(int)Good.Food] = Math.Max(hall.Stock[(int)Good.Food], 200);
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
            return done();
        }
        Assert.True(Play(() => ai.WaveMine != 0, AiPlayer.SmartFirstWaveTicks + 5 * 60 * Tps), "the wave to start a mine");
        int id = ai.WaveMine;
        Assert.Contains(sappers, s => sim.Units.Job[sim.Units.IndexOf(s)] == UnitJob.Undermine);
        Assert.True(Play(() => sim.Economy.GalleryEnded(id) != null, 4 * 60 * Tps), "the mine to end");
        Assert.Equal(GalleryEnd.Brought, sim.Economy.GalleryEnded(id));
        Assert.True(sim.Economy.GalleriesBrought > 0);
    }
}
