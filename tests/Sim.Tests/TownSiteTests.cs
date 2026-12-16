using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Town sites (issue #424): the best places the player knows of for a new town.</summary>
public class TownSiteTests
{
    private const int Ground = 3;
    private const int Size = 192;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(Size, 16, Size, Ground));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>Iron ore under the grass (levels 1 and 2) and a few trees round column (x, z).</summary>
    private static void Riches(VoxelWorld w, int x, int z)
    {
        TestWorlds.Box(w, x - 6, 1, z - 6, x + 6, Ground - 1, z + 6, BlockType.IronOre);
        for (int tz = 14; tz <= 20; tz += 3)
        for (int tx = -12; tx <= 12; tx += 3) TestWorlds.Tree(w, x + tx, z + tz, 3);
    }

    private static (int X, int Z) Middle(Simulation sim, TownSite s)
    {
        var hall = sim.Content.Building("town_hall");
        return (s.X + hall.SizeX / 2, s.Z + hall.SizeZ / 2);
    }

    private static int Apart((int X, int Z) a, int x, int z) => Math.Max(Math.Abs(a.X - x), Math.Abs(a.Z - z));

    [Fact]
    public void ASiteByOreAndTreesBeatsBareGround()
    {
        var sim = Flat();
        Riches(sim.World, 120, 120);
        Place(sim, 0, "town_hall", 20, 20);
        var sites = TownSites.Best(sim, 0);
        Assert.NotEmpty(sites);
        Assert.True(Apart(Middle(sim, sites[0]), 120, 120) <= 12, $"best site at {Middle(sim, sites[0])}");
        Assert.Equal(SiteGood.Iron, sites[0].Goods[0]);
        Assert.Contains(SiteGood.Wood, sites[0].Goods);
        Assert.StartsWith("iron, ", TownSites.Describe(sites[0]));
        // A town hall fits there.
        Assert.Equal(PlaceResult.Ok, sim.Economy.CanPlace(0, sim.Content.Building("town_hall"), sites[0].X, sites[0].Z, out _, checkPlayer: false));
    }

    [Fact]
    public void BareGroundIsNoSite()
    {
        var sim = Flat();
        Place(sim, 0, "town_hall", 20, 20);
        Assert.Empty(TownSites.Best(sim, 0));
    }

    [Fact]
    public void NoSiteNearYourOwnTownHalls()
    {
        var sim = Flat();
        Riches(sim.World, 60, 60);
        var hall = Place(sim, 0, "town_hall", 60, 60);
        int hx = hall.X + hall.Def.SizeX / 2, hz = hall.Z + hall.Def.SizeZ / 2;
        foreach (var s in TownSites.Best(sim, 0))
            Assert.True(Apart(Middle(sim, s), hx, hz) >= TownSites.TownGap, $"site at {Middle(sim, s)}");
    }

    [Fact]
    public void NoSiteNearARivalOrAnUnclearedLair()
    {
        var sim = Flat();
        Riches(sim.World, 120, 50);
        Riches(sim.World, 50, 140);
        Place(sim, 0, "town_hall", 20, 20);
        var house = Place(sim, 1, "house", 125, 55);
        int rx = house.X + house.Def.SizeX / 2, rz = house.Z + house.Def.SizeZ / 2;
        Assert.NotNull(sim.Monsters.Place(sim.Content.Unit("wolf"), 50, 150));
        foreach (var s in TownSites.Best(sim, 0))
        {
            var m = Middle(sim, s);
            Assert.True(Apart(m, rx, rz) >= TownSites.RivalGap, $"site at {m} by the rival's house");
            Assert.True(Apart(m, 50, 150) >= TownSites.LairGap, $"site at {m} by the lair");
        }
    }

    [Fact]
    public void UnexploredGroundDoesNotCountUnderFogOfWar()
    {
        var sim = Flat();
        Riches(sim.World, 150, 150);
        Place(sim, 0, "town_hall", 20, 20);
        sim.Fog = true;
        sim.Run(VisionSystem.UpdateTicks);
        Assert.DoesNotContain(TownSites.Best(sim, 0), s => Apart(Middle(sim, s), 150, 150) <= 20);

        // A scout walks there, and the site shows.
        sim.SpawnUnit(0, "rider", 150, 150);
        sim.Run(VisionSystem.UpdateTicks);
        var sites = TownSites.Best(sim, 0);
        Assert.Contains(sites, s => Apart(Middle(sim, s), 150, 150) <= 12);
    }

    [Fact]
    public void SitesKeepApartAndTheBestComesFirst()
    {
        var sim = Flat();
        Riches(sim.World, 120, 120);
        Riches(sim.World, 120, 40);
        Riches(sim.World, 40, 140);
        sim.World.Set(120, Ground, 120, BlockType.GoldOre); // the richest
        Place(sim, 0, "town_hall", 20, 20);
        var sites = TownSites.Best(sim, 0);
        Assert.Equal(TownSites.Count, sites.Count);
        for (int i = 0; i < sites.Count; i++)
        for (int j = i + 1; j < sites.Count; j++)
            Assert.True(Apart(Middle(sim, sites[i]), Middle(sim, sites[j]).X, Middle(sim, sites[j]).Z) >= TownSites.SiteGap);
        Assert.True(sites.Zip(sites.Skip(1)).All(p => p.First.Score >= p.Second.Score));
    }

    [Fact]
    public void FindingSitesChangesNothing()
    {
        var sim = Flat();
        Riches(sim.World, 120, 120);
        Place(sim, 0, "town_hall", 20, 20);
        ulong before = sim.StateHash();
        TownSites.Best(sim, 0);
        Assert.Equal(before, sim.StateHash());
    }
}
