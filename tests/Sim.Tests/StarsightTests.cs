using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Starsight (see "Starsight" in docs/rules.md): once researched, their units see as far at night as by day and
/// their shots miss no more often than by day; the weather still counts (<see cref="TechEffectType.Starsight"/>,
/// <c>CombatSystem.Starsight.cs</c>).
/// </summary>
public class StarsightTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Rival = 1;
    /// <summary>The first tick of midnight: 16 hours after the 8:00 start.</summary>
    private const long Midnight = (long)(1440 - Conditions.StartMinute) * Conditions.DayTicks / 1440;

    private static Simulation Night(bool learn, bool fog = true, Weather weather = Weather.Clear)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = fog;
        sim.DayNight = true;
        sim.SetFaction(Elves, "elves");
        sim.SetFaction(Rival, "elves"); // the same units on both sides, only one with the tech
        sim.Conditions.SetWeather(weather, 2L * Conditions.DayTicks);
        if (learn) sim.Economy.Grant(Elves, sim.Content.Tech("elf_starsight"));
        while (sim.Tick < Midnight) sim.Step();
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void StarsightIsAnElvesTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_starsight");
        Assert.Equal("Starsight", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(db.Tech("elf_veil"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Starsight, e.Type);
        Assert.Contains("elf_starsight", AiPlayer.TechOrder);
        Assert.Contains("elf_starsight", AiPlayer.HardTechOrder);

        var sim = TestWorlds.Sim(TestWorlds.Flat(32, 16, 32, Ground));
        sim.SetFaction(Elves, "elves");
        Assert.False(sim.Economy.Starsight(Elves));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_starsight"));
        Assert.True(sim.Economy.Starsight(Elves));
        Assert.False(sim.Economy.Starsight(Rival)); // only the player who researched it
    }

    /// <summary>At midnight a glade warden with Starsight sees its 9 columns as by day; the rival's sees only 60% of it.</summary>
    [Fact]
    public void TheySeeAsFarAtNightAsByDay()
    {
        var sim = Night(learn: true);
        Assert.Equal(DayPart.Night, sim.Conditions.Part);
        Assert.Equal(Conditions.NightSight, sim.Conditions.SightPercent(20, 20, false));
        Assert.Equal(100, sim.Conditions.SightPercent(20, 20, false, starsight: true));
        int ours = sim.SpawnUnit(Elves, "glade_warden", 20, 20);
        sim.SpawnUnit(Rival, "glade_warden", 20, 60);
        sim.Run(VisionSystem.UpdateTicks);
        Assert.True(sim.Combat.Starsighted(Index(sim, ours)));
        Assert.True(sim.Combat.Starlit(Index(sim, ours)));
        Assert.Equal(Sight.Visible, sim.Vision.At(Elves, 29, 20)); // 9 columns, as by day
        Assert.Equal(Sight.Unseen, sim.Vision.At(Elves, 30, 20));
        Assert.Equal(Sight.Visible, sim.Vision.At(Rival, 25, 60)); // 5.4 columns by night
        Assert.Equal(Sight.Unseen, sim.Vision.At(Rival, 26, 60));
    }

    /// <summary>
    /// At midnight elf archers with Starsight never miss on a clear night; the rival's same archers miss some shots.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheirShotsMissNoMoreOftenThanByDay(bool learn)
    {
        var sim = Night(learn, fog: false);
        var targets = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(Rival, "glade_warden", 20 + k, 26)).ToArray();
        foreach (int t in targets) sim.Units.Hp[Index(sim, t)] = 10000;
        for (int k = 0; k < 4; k++) sim.SpawnUnit(Elves, "elf_archer", 20 + k, 20);
        sim.Run(15 * Tps);
        Assert.True(targets.Any(t => sim.Units.Hp[Index(sim, t)] < 10000), "the archers shot");
        if (learn)
        {
            Assert.Equal(0, sim.Combat.Misses);
            Assert.True(sim.Combat.StarlitShots > 0);
        }
        else
        {
            Assert.True(sim.Combat.Misses > 0);
            Assert.Equal(0, sim.Combat.StarlitShots);
        }
    }

    /// <summary>An elf archer with Starsight picks out a foe 11 columns off at night, beyond what the dark leaves the rival.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheyFindTheEnemyInTheDark(bool learn)
    {
        var sim = Night(learn);
        int archer = sim.SpawnUnit(Elves, "elf_archer", 20, 20);
        int foe = sim.SpawnUnit(Rival, "glade_warden", 31, 20);
        int fi = Index(sim, foe);
        sim.Units.Hp[fi] = 10000;
        sim.Run(5 * Tps);
        bool shot = sim.Units.Hp[Index(sim, foe)] < 10000;
        Assert.Equal(learn, shot);
        Assert.Equal(learn, sim.Combat.Starsighted(Index(sim, archer)));
    }

    /// <summary>Rain, storm and fog still blind them: Starsight takes away only the dark.</summary>
    [Fact]
    public void TheWeatherStillCounts()
    {
        var sim = Night(learn: true, weather: Weather.Storm);
        Assert.Equal(Weather.Storm, sim.Conditions.Weather);
        Assert.Equal(Conditions.StormSight, sim.Conditions.SightPercent(20, 20, false, starsight: true));
        Assert.Equal(100 - Conditions.StormMiss, sim.Conditions.HitChance(20, 20, starsight: true));
        Assert.Equal(100 - Conditions.StormMiss - Conditions.NightMiss, sim.Conditions.HitChance(20, 20));
    }

    /// <summary>By day there is nothing to note; machines and the rival's units have no Starsight.</summary>
    [Fact]
    public void OnlyTheirUnitsAndOnlyInTheDark()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.DayNight = true;
        sim.SetFaction(Elves, "elves");
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_starsight"));
        int warden = sim.SpawnUnit(Elves, "glade_warden", 20, 20);
        int catapult = sim.SpawnUnit(Elves, "catapult", 40, 20);
        int rival = sim.SpawnUnit(Rival, "spearman", 60, 60);
        sim.Step();
        Assert.Equal(DayPart.Day, sim.Conditions.Part);
        Assert.True(sim.Combat.Starsighted(Index(sim, warden)));
        Assert.False(sim.Combat.Starlit(Index(sim, warden))); // 8:00: nothing to see by
        Assert.False(sim.Combat.Starsighted(Index(sim, catapult)));
        Assert.False(sim.Combat.Starsighted(Index(sim, rival)));
    }
}
