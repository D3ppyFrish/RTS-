using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The treasure wreck world event (see WorldEventSystem.Wreck.cs): a galleon foundered out at sea whose hoard boats with a
/// deck haul up while no enemy warship lies near it, and computer players' fleets going to hold it.
/// </summary>
public class WreckTests
{
    private const int Ground = 8;
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>The sea: every column west of this one.</summary>
    private const int SeaEdge = 100;

    /// <summary>A sea along the west of the map and two towns on the land east of it; with <paramref name="docks"/>, a dock each on the shore.</summary>
    private static Simulation Coast(bool docks = true)
    {
        var w = TestWorlds.Flat(256, 32, 256, Ground);
        TestWorlds.Box(w, 0, 1, 0, SeaEdge, Ground, 255, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        sim.Map.Starts.Add(new StartArea(0, 170, Ground + 1, 70));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 186));
        sim.PlaceStartingBuildings();
        sim.WorldEvents = true;
        if (docks)
        {
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("dock"), SeaEdge + 1, 60));
            Assert.NotNull(sim.Economy.PlaceFinished(1, sim.Content.Building("dock"), SeaEdge + 1, 190));
        }
        return sim;
    }

    private static WorldEventDef Def(Simulation sim) => sim.Content.WorldEvents.First(e => e.Kind == WorldEventKind.Wreck);

    private static WorldEvent Sink(Simulation sim)
    {
        var e = sim.Happenings.Announce(Def(sim));
        Assert.NotNull(e);
        sim.Run((int)(e!.StartsAt - sim.Tick) + 1);
        Assert.True(e.On);
        return e;
    }

    [Fact]
    public void TheWreckIsData()
    {
        var def = Def(new Simulation(new RegionMap(1, TestWorlds.Flat(16, 8, 16, 2))));
        Assert.Equal("treasure_wreck", def.Id);
        Assert.Contains(def.Lode, g => g.Good == Good.Gold);
        Assert.True(def.Radius > 0 && def.Count > 0);
    }

    [Fact]
    public void TheWreckHintIsForSidesWithADock()
    {
        var sim = Coast();
        var wreck = Rts.Sim.Tutorial.Hints.Find("treasure_wreck")!;
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, 0, wreck, out _));
        Assert.NotNull(sim.Happenings.Announce(Def(sim)));
        Assert.True(Rts.Sim.Tutorial.Hints.Due(sim, 0, wreck, out _));
        // The wreck has its own hint, not the general world events one; a side with no dock is not told.
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, 0, Rts.Sim.Tutorial.Hints.Find("world_events")!, out _));
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, 2, wreck, out _));
    }

    [Fact]
    public void AWreckComesOnlyOnceSomeoneHasADockAndLiesOutOnTheOpenSea()
    {
        var dry = Coast(docks: false);
        Assert.Null(dry.Happenings.Announce(Def(dry)));

        var sim = Coast();
        var e = sim.Happenings.Announce(Def(sim));
        Assert.NotNull(e);
        Assert.InRange(e!.X, WorldEventSystem.WreckEdge, SeaEdge - 2);
        Assert.True(sim.Economy.OpenWater(e.X, e.Z));
        Assert.All(sim.Buildings.All, b => Assert.True(b.ColumnDistance(e.X, e.Z) >= WorldEventSystem.BuildingGap));
        Assert.Equal(Def(sim).Lode.Sum(g => g.Amount), e.Left);
    }

    [Fact]
    public void BoatsWithADeckLyingAtTheWreckHaulItsHoardHome()
    {
        var sim = Coast();
        var e = Sink(sim);
        int gold = sim.Economy.Stock(0, Good.Gold);
        Assert.True(sim.SpawnUnit(0, "schooner", e.X, e.Z) > 0);
        // A fishing boat has no deck to work the hoard up onto: it hauls nothing.
        Assert.True(sim.SpawnUnit(1, "fishing_boat", e.X + 1, e.Z) > 0);
        sim.Run(2 * WorldEventSystem.HaulTicks);
        int count = Def(sim).Count;
        Assert.Equal(gold + 2 * count, sim.Economy.Stock(0, Good.Gold));
        Assert.Equal(2 * count, e.Salvaged[0]);
        Assert.Equal(0, e.Salvaged[1]);
        Assert.Equal(1, e.Hauling);
        Assert.Equal(Def(sim).Lode.Sum(g => g.Amount) - 2 * count, e.Left);
    }

    [Fact]
    public void NobodyHaulsWhileAnEnemyWarshipLiesNearTheWreck()
    {
        var sim = Coast();
        var e = Sink(sim);
        Assert.True(sim.SpawnUnit(0, "schooner", e.X, e.Z) > 0);
        int theirs = sim.SpawnUnit(1, "schooner", e.X, e.Z + WorldEventSystem.ContestReach - 2);
        Assert.True(theirs > 0);
        // Hold them both still: this is about the haul, not the fight.
        sim.Run(2 * WorldEventSystem.HaulTicks);
        Assert.Equal(0, e.Salvaged[0]);
        Assert.Equal(0, e.Salvaged[1]);
        Assert.True(sim.Happenings.WreckContested(0));
        // With the enemy warship gone, the haul goes on.
        sim.Units.Hp[sim.Units.IndexOf(theirs)] = 0;
        sim.Run(2 * WorldEventSystem.HaulTicks);
        Assert.True(e.Salvaged[0] > 0);
        Assert.False(sim.Happenings.WreckContested(0));
    }

    [Fact]
    public void TheWreckIsOverOnceItsHoldIsEmpty()
    {
        var sim = Coast();
        var e = Sink(sim);
        for (int k = 0; k < 4; k++) Assert.True(sim.SpawnUnit(0, "schooner", e.X + k % 2, e.Z + k / 2) > 0);
        int total = Def(sim).Lode.Sum(g => g.Amount), gold = sim.Economy.Stock(0, Good.Gold);
        int hauls = (total + 4 * Def(sim).Count - 1) / (4 * Def(sim).Count);
        sim.Run(hauls * WorldEventSystem.HaulTicks + 2);
        Assert.Equal(WorldEventPhase.Over, e.Phase);
        Assert.Equal(0, e.Left);
        Assert.Equal(total, e.Salvaged[0]);
        Assert.Equal(gold + Def(sim).Lode.Where(g => g.Good == Good.Gold).Sum(g => g.Amount), sim.Economy.Stock(0, Good.Gold));
    }

    [Fact]
    public void AComputerPlayersWarshipsGoToHoldTheWreckAndHaulItsGold()
    {
        var sim = Coast();
        int schooner = sim.SpawnUnit(0, "schooner", SeaEdge - 3, 62);
        Assert.True(schooner > 0);
        var ai = new AiPlayer(0, 1, AiLevel.Normal) { Bridging = false };
        var e = sim.Happenings.Announce(Def(sim))!;
        Assert.NotNull(e);
        for (int t = 0; t < 4 * 60 * Tps && e.Salvaged[0] == 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        int i = sim.Units.IndexOf(schooner);
        Assert.Equal(SeaDuty.Blockade, sim.Boats.DutyOf(i));
        Assert.True(e.Salvaged[0] > 0, "its schooner to haul gold up from the wreck");
        Assert.Contains(ai.Journal, j => j.Text.Contains("treasure wreck"));
    }

    [Fact]
    public void AComputerPlayerWithADockBuildsAWarshipForTheWreckBeforeItHasMetRivalsAtSea()
    {
        var sim = Coast();
        var hall = sim.Economy.TownHall(0)!;
        var ai = new AiPlayer(0, 1, AiLevel.Normal) { Bridging = false };
        Assert.NotNull(sim.Happenings.Announce(Def(sim)));
        var log = new List<Command>();
        for (int t = 0; t < 2 * AiPlayer.SeaLookTicks && !log.Any(c => c is TrainCommand { Unit: "schooner" }); t++)
        {
            foreach (var (good, n) in new[] { (Good.Food, 1500), (Good.Wood, 1500), (Good.Stone, 800), (Good.Planks, 400) })
                hall.Stock[(int)good] = Math.Max(hall.Stock[(int)good], n);
            ai.Think(sim, c => { log.Add(c); sim.Schedule(sim.Tick, c); });
            sim.Step();
        }
        Assert.False(ai.SeaFoes);
        Assert.Contains(log, c => c is TrainCommand { Unit: "schooner" });
    }
}
