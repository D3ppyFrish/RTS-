using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Scout reports: the player hears once of each enemy town, lair, city-state and good town site their units come upon.</summary>
public class ScoutReportTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int sizeX = 128, int sizeZ = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(sizeX, 16, sizeZ, 3));
        sim.Fog = true;
        return sim;
    }

    private static GameEvent[] Reports(Simulation sim, int player, Sighting kind) =>
        sim.Events.All.Where(e => e.Player == player && e.Kind == GameEventKind.Sighted && e.Detail == (int)kind).ToArray();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void AnExploringScoutReportsTheEnemyTownAndLairsItFindsOnce()
    {
        var sim = Flat();
        int scout = sim.SpawnUnit(0, "pathfinder", 6, 32);
        var hall = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 28) ?? throw new InvalidOperationException("no room");
        var wolves = sim.Monsters.Place(sim.Content.Unit("wolf"), 64, 8) ?? throw new InvalidOperationException("no lair");
        var deer = sim.Monsters.Place(sim.Content.Unit("deer"), 40, 56) ?? throw new InvalidOperationException("no herd");
        sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
        RunUntil(sim, () => Reports(sim, 0, Sighting.EnemyTown).Length > 0 && Reports(sim, 0, Sighting.Lair).Length > 0,
            6 * 60 * Tps, "the scout reports the enemy town and the wolves' lair");
        sim.Run(30 * Tps);

        var town = Assert.Single(Reports(sim, 0, Sighting.EnemyTown));
        Assert.Equal(hall.Id, town.Subject);
        Assert.Equal(hall.Def.Index, town.Def);
        Assert.InRange(town.X, hall.X, hall.MaxX);
        var lair = Assert.Single(Reports(sim, 0, Sighting.Lair)); // never the deer: they do not fight
        Assert.Equal(wolves.Id, lair.Subject);
        Assert.Equal((wolves.X, wolves.Z), (lair.X, lair.Z));
        Assert.True(sim.Events.HasSighted(0, Sighting.Lair, wolves.Id));
        Assert.False(sim.Events.HasSighted(0, Sighting.Lair, deer.Id));
        // The other side hears nothing of its own town.
        Assert.Empty(Reports(sim, 1, Sighting.EnemyTown));
    }

    [Fact]
    public void WhatThePlayerSeesAtTheStartIsNotReported()
    {
        var sim = Flat();
        sim.SpawnUnit(0, "archer", 30, 32);
        var wolves = sim.Monsters.Place(sim.Content.Unit("wolf"), 36, 32) ?? throw new InvalidOperationException("no lair");
        sim.Run(5 * Tps);
        Assert.True(sim.Events.HasSighted(0, Sighting.Lair, wolves.Id));
        Assert.Empty(Reports(sim, 0, Sighting.Lair));
    }

    [Fact]
    public void TheHydrasLairIsReportedAsABossLair()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 96, 3));
        sim.Fog = true;
        int scout = sim.SpawnUnit(0, "archer", 100, 48);
        var hydra = sim.Monsters.Place(sim.Content.Unit("hydra"), 140, 48) ?? throw new InvalidOperationException("no lair");
        sim.Run(Tps);
        Assert.Empty(Reports(sim, 0, Sighting.BossLair));
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { scout }, 128, 48));
        RunUntil(sim, () => Reports(sim, 0, Sighting.BossLair).Length > 0, 60 * Tps, "the hydra's lair is reported");
        Assert.Equal(hydra.Id, Reports(sim, 0, Sighting.BossLair)[0].Subject);
        Assert.Empty(Reports(sim, 0, Sighting.Lair));
    }

    [Fact]
    public void ACityStateTownIsReported()
    {
        var sim = Flat(160, 96);
        int scout = sim.SpawnUnit(0, "pathfinder", 10, 48);
        var town = sim.Cities.Place(sim.Content.CityState("goblins"), 120, 48) ?? throw new InvalidOperationException("no ground for the town");
        sim.Run(Tps);
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { scout }, 102, 48));
        RunUntil(sim, () => Reports(sim, 0, Sighting.CityState).Length > 0, 90 * Tps, "the town is reported");
        var e = Assert.Single(Reports(sim, 0, Sighting.CityState));
        Assert.Equal(town.Id, e.Subject);
        Assert.Equal(town.Def.Index, e.Def);
    }

    [Fact]
    public void ExploringScoutsReportAGoodTownSiteOnlyWhileExploring()
    {
        var w = TestWorlds.Flat(192, 16, 96, 3);
        // Iron under the grass and a row of trees round (130, 48): a good place for a town.
        TestWorlds.Box(w, 124, 1, 42, 136, 2, 54, BlockType.IronOre);
        for (int tx = -12; tx <= 12; tx += 3) TestWorlds.Tree(w, 130 + tx, 64, 3);
        var sim = TestWorlds.Sim(w);
        sim.Fog = true;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 6, 44);
        int scout = sim.SpawnUnit(0, "pathfinder", 14, 48);
        sim.Run(2 * EventLog.SiteCheckTicks);
        Assert.Empty(Reports(sim, 0, Sighting.TownSite)); // nobody is exploring

        sim.Schedule(sim.Tick, new ExploreCommand(0, new[] { scout }));
        RunUntil(sim, () => Reports(sim, 0, Sighting.TownSite).Length > 0, 5 * 60 * Tps, "a town site is reported");
        var site = Reports(sim, 0, Sighting.TownSite)[0];
        Assert.Equal(-1, site.Def);
        Assert.True(site.Subject >= Automation.TownSites.MinScore, $"score {site.Subject}");
        Assert.True(Math.Abs(site.X - 130) <= 16 && Math.Abs(site.Z - 48) <= 16, $"site at ({site.X}, {site.Z}), not by the iron");
        // Sites reported to the player keep their distance from each other.
        var all = Reports(sim, 0, Sighting.TownSite);
        for (int a = 0; a < all.Length; a++)
        for (int b = a + 1; b < all.Length; b++)
            Assert.False(Math.Abs(all[a].X - all[b].X) < Automation.TownSites.SiteGap - 8 && Math.Abs(all[a].Z - all[b].Z) < Automation.TownSites.SiteGap - 8);
    }

    [Fact]
    public void SameInputsGiveTheSameReports()
    {
        static string Run()
        {
            var sim = Flat();
            int scout = sim.SpawnUnit(0, "pathfinder", 6, 32);
            sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 110, 28);
            sim.Monsters.Place(sim.Content.Unit("wolf"), 64, 8);
            sim.Schedule(0, new ExploreCommand(0, new[] { scout }));
            sim.Run(3 * 60 * Tps);
            return string.Join(";", sim.Events.All.Where(e => e.Kind == GameEventKind.Sighted).Select(e => $"{e.Tick},{e.Player},{e.Detail},{e.Subject}"));
        }
        Assert.Equal(Run(), Run());
    }
}
