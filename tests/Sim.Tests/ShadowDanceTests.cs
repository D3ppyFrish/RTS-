using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Shadow dance (see "Shadow dance" in docs/rules.md): once researched, a blow or shot on a shinobi, kunoichi
/// or master ninja of theirs standing out of the daylight misses one time in four (<see cref="TechEffectType.ShadowDance"/>,
/// <c>CombatSystem.ShadowDance.cs</c>).
/// </summary>
public class ShadowDanceTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Kage = 0, Settlers = 1;
    private const int Noon = 12 * 60, Midnight = 0;

    private static Simulation Flat(bool learn, int? minute)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Kage, "kage");
        if (minute is int m)
        {
            sim.DayNight = true;
            sim.DayStart = m;
        }
        if (learn) sim.Economy.Grant(Kage, sim.Content.Tech("kage_shadow_dance"));
        return sim;
    }

    [Fact]
    public void ShadowDanceIsAKageTechAfterNightRunners()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("kage_shadow_dance");
        Assert.Equal("Shadow dance", tech.Name);
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "kage_night_runners");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.ShadowDance, e.Type);
        Assert.Equal(25, e.Percent);
        Assert.Contains("kage_shadow_dance", AiPlayer.TechOrder);
        Assert.Contains("kage_shadow_dance", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false, Midnight);
        Assert.Equal(0, sim.Economy.DancePercent(Kage));
        sim.Economy.Grant(Kage, sim.Content.Tech("kage_shadow_dance"));
        Assert.Equal(25, sim.Economy.DancePercent(Kage));
        Assert.Equal(0, sim.Economy.DancePercent(Settlers)); // only the player who researched it
    }

    /// <summary>
    /// A shinobi cut at by a spearman for 3 seconds: by night with the tech some blows miss it and it keeps more of its
    /// hit points; by day, or without the tech, none do.
    /// </summary>
    [Theory]
    [InlineData(true, Midnight)]
    [InlineData(true, Noon)]
    [InlineData(false, Midnight)]
    public void BlowsMissAShinobiOutOfTheDaylight(bool learn, int minute)
    {
        var (dances, hp) = Fight(learn, minute);
        if (learn && minute == Midnight)
        {
            Assert.True(dances > 0);
            var without = Fight(false, Midnight).Hp;
            Assert.True(hp > without, $"{hp} vs {without}, {dances} missed"); // the same fight, as it goes without the tech
        }
        else Assert.Equal(0, dances);
    }

    private static (long Dances, int Hp) Fight(bool learn, int minute)
    {
        var sim = Flat(learn, minute);
        int shinobi = sim.SpawnUnit(Kage, "shinobi", 30, 30, Stand);
        int a = sim.SpawnUnit(Settlers, "spearman", 31, 30, Stand);
        sim.Schedule(0, new AttackCommand(Settlers, new[] { a }, shinobi));
        int i = sim.Units.IndexOf(shinobi);
        Assert.Equal(learn && minute == Midnight, sim.Combat.ShadowDancing(i));
        sim.Run(3 * Tps);
        i = sim.Units.IndexOf(shinobi);
        return (sim.Combat.ShadowDances, i < 0 ? 0 : sim.Units.Hp[i]);
    }

    /// <summary>By day it dances only out of the sun: in the shadowed wilds. Units without camouflage never do.</summary>
    [Fact]
    public void ByDayOnlyTheWildsCount()
    {
        var sim = Flat(learn: true, Noon);
        for (int x = 0; x < 64; x++) sim.Map.SetBiome(x, 50, Biome.Wilds);
        int open = sim.SpawnUnit(Kage, "kunoichi", 20, 20, Stand);
        int wild = sim.SpawnUnit(Kage, "kunoichi", 20, 50, Stand);
        int thrower = sim.SpawnUnit(Kage, "shuriken_thrower", 24, 50, Stand);
        int rival = sim.SpawnUnit(Settlers, "kunoichi", 28, 50, Stand); // taken in test mode, without the tech
        sim.Step();
        Assert.Equal(0, sim.Combat.ShadowDanceOf(sim.Units.IndexOf(open)));
        Assert.Equal(25, sim.Combat.ShadowDanceOf(sim.Units.IndexOf(wild)));
        Assert.Equal(0, sim.Combat.ShadowDanceOf(sim.Units.IndexOf(thrower)));
        Assert.Equal(0, sim.Combat.ShadowDanceOf(sim.Units.IndexOf(rival)));
    }

    [Fact]
    public void TheDanceNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"shadow_dance\", \"percent\": 25", "\"type\": \"shadow_dance\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'kage_shadow_dance', effect 1:", e.Message);
    }
}
