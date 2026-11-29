using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players and wells: once a smart computer player has seen a fire near its town and has a barracks, it digs
/// a well whose reach takes in its town hall; after another fire, one by its nearest wooden building out of that reach,
/// never more than <see cref="AiPlayer.MostWells"/>. With no fire near, or at Classic, it digs none.
/// </summary>
public class AiWellTests
{
    private const int Ground = 6;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>A town in the west of a flat map with a barracks and a house well away from the hall, a rival's in the east.</summary>
    private static (Simulation Sim, Building Hall, Building House) Town()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 24, 192, Ground));
        sim.Fog = false;
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 160, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        var house = sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 14, 66)!;
        Assert.NotNull(house);
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("barracks"), 24, 130));
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 30 + k, 110);
        return (sim, hall, house);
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

    /// <summary>A lone tree set alight this many columns east of the hall's middle, burning down.</summary>
    private static void Fire(Simulation sim, Building hall, int east)
    {
        int x = hall.X + hall.Def.SizeX / 2 + east, z = hall.Z + hall.Def.SizeZ / 2 + 2;
        TestWorlds.Tree(sim.World, x, z, 5, Ground);
        Assert.True(sim.Fire.Ignite(x, Ground + 2, z, 1));
    }

    private static Building[] Wells(Simulation sim) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Douse > 0).ToArray();

    private static bool Reaches(Building well, Building b)
    {
        long dx = well.X + well.Def.SizeX / 2 - (b.X + b.Def.SizeX / 2), dz = well.Z + well.Def.SizeZ / 2 - (b.Z + b.Def.SizeZ / 2);
        return dx * dx + dz * dz <= (long)well.Def.Douse * well.Def.Douse;
    }

    [Theory]
    [InlineData(AiLevel.Easy)]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void AfterAFireNearItsTownASmartComputerDigsAWellByItsHall(AiLevel level)
    {
        var (sim, hall, _) = Town();
        var ai = new AiPlayer(0, 1, level);
        Fire(sim, hall, 16);
        Play(sim, ai, 90, hall);
        Assert.Equal(1, ai.FiresSeen);
        var well = Assert.Single(Wells(sim));
        Assert.True(well.Active, "the well is dug");
        Assert.True(Reaches(well, hall), $"the well at {well.X},{well.Z} reaches the town hall");
        Assert.NotNull(sim.Fire.WellFor(hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2));
        Play(sim, ai, 30, hall); // one fire: one well is enough
        Assert.Single(Wells(sim));
    }

    [Fact]
    public void AfterAnotherFireItWatersAWoodenBuildingToo()
    {
        var (sim, hall, house) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Fire(sim, hall, 16);
        Play(sim, ai, 90, hall);
        Assert.Single(Wells(sim));
        Assert.DoesNotContain(Wells(sim), w => Reaches(w, house)); // one fire: only the hall
        Assert.Equal(0, sim.Fire.Count);
        Fire(sim, hall, -18);
        Play(sim, ai, 120, hall);
        Assert.Equal(2, ai.FiresSeen);
        var wells = Wells(sim);
        Assert.Equal(AiPlayer.MostWells, wells.Length);
        Assert.Contains(wells, w => w.Active && Reaches(w, hall));
        Assert.Contains(wells, w => w.Active && !Reaches(w, hall));
    }

    [Fact]
    public void NoFireNoWell()
    {
        var (sim, hall, _) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Fire(sim, hall, 70); // far from its town
        Play(sim, ai, 60, hall);
        Assert.Equal(0, ai.FiresSeen);
        Assert.Empty(Wells(sim));
    }

    [Fact]
    public void ClassicDigsNoWell()
    {
        var (sim, hall, _) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        Fire(sim, hall, 16);
        Play(sim, ai, 60, hall);
        Assert.Empty(Wells(sim));
    }
}
