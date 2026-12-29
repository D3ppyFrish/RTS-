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
/// The Reptilians' hero, the swamp king (see "The Reptilians" in docs/rules.md): one of a kind, trained at the barracks
/// after Lurkers' strike, who carries the mire with it (<see cref="UnitDef.Mire"/>, <see cref="CombatSystem.MireOf"/>):
/// the brood near it regenerates as if it stood in the water.
/// </summary>
public class SwampKingTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.SetFaction(0, "reptilians");
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Hit points unit (id) gets back over <paramref name="seconds"/> while still in a fight (it was just hit).</summary>
    private static int HealedInAFight(Simulation sim, int id, int seconds)
    {
        sim.Units.Hp[Index(sim, id)] = 20;
        int healed = 0;
        for (int s = 0; s < seconds; s++)
        {
            sim.Units.LastFight[Index(sim, id)] = sim.Tick;
            int was = sim.Units.Hp[Index(sim, id)];
            sim.Run(Tps);
            healed += sim.Units.Hp[Index(sim, id)] - was;
        }
        return healed;
    }

    [Fact]
    public void TheSwampKingIsTheReptiliansHeroAndCarriesTheMire()
    {
        var content = ContentDb.Default;
        var king = content.Unit("swamp_king");
        Assert.Equal("reptilians", king.Faction?.Id);
        Assert.True(king.Hero && king.Amphibious && king.ColdBlooded && king.Regen > 0);
        Assert.Equal(100, king.Mire);
        Assert.True(king.Rally > Fix64.Zero);
        Assert.Equal(new[] { "reptile_lurkers" }, king.Requires.Select(t => t.Id));
        Assert.Equal(0, king.Honour);
        Assert.Equal(6, content.HeroSkills.Count(s => s.Hero == king));
        Assert.All(content.Units.Where(u => u.Id != "swamp_king"), u => Assert.Equal(0, u.Mire));
    }

    [Fact]
    public void TheBroodNearTheSwampKingRegeneratesAsIfInTheWater()
    {
        var sim = Flat();
        sim.SpawnUnit(0, "swamp_king", 20, 20, Stand);
        int near = sim.SpawnUnit(0, "scale_guard", 24, 20, Stand);
        int far = sim.SpawnUnit(0, "scale_guard", 50, 50, Stand);
        int spear = sim.SpawnUnit(0, "spearman", 20, 16, Stand);   // and the brood's only
        sim.Run(2);
        Assert.Equal(100, sim.Combat.MireOf(Index(sim, near)));
        Assert.Equal(0, sim.Combat.MireOf(Index(sim, far)));
        Assert.Equal(0, sim.Combat.MireOf(Index(sim, spear)));
        int dry = HealedInAFight(sim, far, 10);
        Assert.InRange(dry, 8, 9); // 1% of 85 a second
        Assert.InRange(HealedInAFight(sim, near, 10), 2 * dry - 1, 2 * dry + 1);
        Assert.Equal(0, HealedInAFight(sim, spear, 10));
    }

    [Fact]
    public void TheMireDoesNotAddToTheWaterNorWarmTheCold()
    {
        var sim = Flat();
        for (int z = 18; z <= 22; z++)
        for (int x = 22; x <= 26; x++)
            sim.World.Set(x, Ground, z, BlockType.Water);
        sim.SpawnUnit(0, "swamp_king", 20, 20, Stand);
        int wet = sim.SpawnUnit(0, "scale_guard", 24, 20, Ground);
        int alone = sim.SpawnUnit(0, "scale_guard", 50, 50, Stand);
        sim.Run(2);
        Assert.True(sim.Combat.InWater(Index(sim, wet)));
        int dry = HealedInAFight(sim, alone, 10);
        Assert.InRange(HealedInAFight(sim, wet, 10), 2 * dry - 1, 2 * dry + 1); // the better of the two, not both

        // Up in the hills the cold stops the brood's wounds closing, mire or not.
        int hill = sim.SpawnUnit(0, "scale_guard", 20, 24, Stand);
        sim.Map.SetBiome(20, 24, Biome.Hills);
        sim.Run(2);
        Assert.Equal(100, sim.Combat.MireOf(Index(sim, hill)));
        Assert.Equal(0, HealedInAFight(sim, hill, 5));
    }

    [Fact]
    public void TheSwampKingIsTrainedAfterLurkersStrikeOneAtATime()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 10, 10);
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Iron }) hall.Stock[(int)g] = 1000;
        var barracks = Place(sim, 0, "barracks", 24, 10);
        var king = sim.Content.Unit("swamp_king");
        Assert.False(sim.Economy.Unlocked(0, king));
        sim.Schedule(0, new TrainCommand(0, barracks.Id, "swamp_king"));
        sim.Step();
        Assert.Empty(barracks.Queue);

        sim.Economy.Grant(0, sim.Content.Tech("reptile_lurkers"));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "swamp_king"));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "swamp_king")); // one of a kind
        sim.Step();
        Assert.Single(barracks.Queue);
        for (int t = 0; t < 40 * Tps && barracks.Queue.Count > 0; t++) sim.Step();
        Assert.True(sim.Evolution.HasHero(0, king));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "swamp_king"));
        sim.Step();
        Assert.Empty(barracks.Queue); // while one lives
        sim.Economy.Grant(1, sim.Content.Tech("reptile_lurkers"));
        Assert.False(sim.Economy.Unlocked(1, king)); // the Settlers have none
    }

    /// <summary>A Reptilian computer player with a barracks and Lurkers' strike trains its swamp king, once, at every level.</summary>
    [Fact]
    public void AComputerPlayerTrainsItsSwampKingOnceItCan()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Easy, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
            sim.SetFaction(0, "reptilians");
            sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
            sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
            sim.PlaceStartingBuildings();
            var hall = sim.Economy.TownHall(0)!;
            foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 2000;
            Place(sim, 0, "barracks", 24, 80);
            var king = sim.Content.Unit("swamp_king");
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            void Think(int ticks)
            {
                for (int t = 0; t < ticks; t++)
                {
                    ai.Think(sim, c =>
                    {
                        log.Add(c);
                        sim.Schedule(sim.Tick, c);
                    });
                    sim.Step();
                }
            }
            Think(20 * Tps);
            Assert.DoesNotContain(log, c => c is TrainCommand { Unit: "swamp_king" }); // not before Lurkers' strike

            sim.Economy.Grant(0, sim.Content.Tech("reptile_lurkers"));
            Think(60 * Tps);
            Assert.True(sim.Evolution.HasHero(0, king), $"{level}: a swamp king trained");
            Think(30 * Tps);
            Assert.Equal(1, Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Def[i] == king.Index));
            Assert.Single(log, c => c is TrainCommand { Unit: "swamp_king" }); // never asked for a second
        }
    }

    /// <summary>The Reptilian computer player leaves out the research that does nothing for it in the match (AiPlayer.Brood.cs).</summary>
    [Fact]
    public void ComputerReptiliansSkipHorsesAndTheSunWhenTheyDoNothing()
    {
        var sim = Flat();
        sim.SetFaction(1, "settlers");
        var brood = new AiPlayer(0, 1, AiLevel.Hard);
        var other = new AiPlayer(1, 1, AiLevel.Hard);
        var horses = sim.Content.Tech("horse_breeding");
        Assert.True(brood.HasNoUse(sim, horses));            // the scale guard stands in for the rider
        Assert.False(other.HasNoUse(sim, horses));           // the Settlers ride
        sim.SetFaction(1, "dwarves");
        Assert.True(other.HasNoUse(sim, horses));            // and the Dwarves, with their hearth-runes, ride no horses either
        Assert.False(brood.HasNoUse(sim, sim.Content.Tech("archery")));
        Assert.False(brood.HasNoUse(sim, sim.Content.Tech("reptile_lurkers")));
        Assert.False(brood.HasNoUse(sim, sim.Content.Tech("reptile_raptors")));
        Assert.True(brood.HasNoUse(sim, sim.Content.Tech("reptile_sun_warmed")));  // no daylight with day and night off
        Assert.True(brood.HasNoUse(sim, sim.Content.Tech("reptile_basking")));     // never cold at home
        sim.DayNight = true;
        Assert.False(brood.HasNoUse(sim, sim.Content.Tech("reptile_sun_warmed")));
        Assert.False(brood.HasNoUse(sim, sim.Content.Tech("reptile_basking")));
        Assert.True(brood.HasNoUse(sim, horses));
        // Lurkers' strike, which opens the swamp king, comes right after Archery.
        int archery = Array.IndexOf(AiPlayer.HardTechOrder, "archery");
        Assert.Equal(archery + 1, Array.IndexOf(AiPlayer.HardTechOrder, "reptile_lurkers"));
        Assert.Equal(Array.IndexOf(AiPlayer.TechOrder, "archery") + 1, Array.IndexOf(AiPlayer.TechOrder, "reptile_lurkers"));
    }
}
