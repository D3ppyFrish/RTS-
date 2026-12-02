using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Sun-warmed blood (see "Sun-warmed blood" in docs/rules.md): once researched, their cold-blooded units
/// standing in the daylight and not chilled strike 20% harder (<see cref="TechEffectType.SunWarmed"/>,
/// <c>CombatSystem.SunWarmed.cs</c>).
/// </summary>
public class SunWarmedTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Brood = 1;
    private const int Noon = 12 * 60, Midnight = 0, Dusk = 20 * 60;

    private static Simulation Flat(bool tech, int? minute = Noon)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
        if (minute is int m)
        {
            sim.DayNight = true;
            sim.DayStart = m;
        }
        if (tech) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_sun_warmed"));
        return sim;
    }

    [Fact]
    public void SunWarmedBloodIsAReptiliansTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("reptile_sun_warmed");
        Assert.Equal("Sun-warmed blood", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(db.Tech("reptile_basking"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.SunWarmed, e.Type);
        Assert.Equal(20, e.Percent);
        Assert.Contains("reptile_sun_warmed", AiPlayer.TechOrder);
        Assert.Contains("reptile_sun_warmed", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        Assert.Equal(0, sim.Economy.SunWarmedPercent(Brood));
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_sun_warmed"));
        Assert.Equal(20, sim.Economy.SunWarmedPercent(Brood));
        Assert.Equal(0, sim.Economy.SunWarmedPercent(Settlers)); // only the player who researched it
    }

    [Fact]
    public void OnlyTheColdBloodedOutInTheSunAreWarmed()
    {
        var sim = Flat(tech: true);
        int open = sim.SpawnUnit(Brood, "scale_guard", 10, 30, Stand);
        int roofed = sim.SpawnUnit(Brood, "scale_guard", 20, 30, Stand);
        int hills = sim.SpawnUnit(Brood, "scale_guard", 30, 30, Stand);
        int worker = sim.SpawnUnit(Brood, "worker", 40, 30, Stand);
        int raptor = sim.SpawnUnit(Brood, "raptor_rider", 50, 30, Stand);
        sim.World.Set(20, Stand + 3, 30, BlockType.Stone); // a roof of rock over it
        sim.Map.SetBiome(30, 30, Biome.Hills); // cold even at noon
        sim.Run(1);
        var u = sim.Units;
        Assert.Equal(20, sim.Combat.SunWarmedOf(u.IndexOf(open)));
        Assert.True(sim.Combat.SunWarmed(u.IndexOf(raptor)));
        Assert.False(sim.Combat.SunWarmed(u.IndexOf(roofed)));
        Assert.False(sim.Combat.InTheSun(u.IndexOf(roofed)));
        Assert.True(sim.Combat.InTheSun(u.IndexOf(hills)));
        Assert.True(sim.Combat.Chilled(u.IndexOf(hills)));
        Assert.False(sim.Combat.SunWarmed(u.IndexOf(hills)));
        Assert.False(sim.Combat.SunWarmed(u.IndexOf(worker))); // workers are everyone's, not cold-blooded

        // A rival in the same sun gains nothing.
        int rival = sim.SpawnUnit(Settlers, "spearman", 12, 40, Stand);
        Assert.Equal(0, sim.Combat.SunWarmedOf(u.IndexOf(rival)));
    }

    [Fact]
    public void OnlyByDay()
    {
        foreach (int? minute in new int?[] { Midnight, Dusk, null })
        {
            var sim = Flat(tech: true, minute);
            int guard = sim.SpawnUnit(Brood, "scale_guard", 10, 30, Stand);
            sim.Run(1);
            Assert.False(sim.Combat.SunWarmed(sim.Units.IndexOf(guard)), $"minute {minute}");
        }
        var noon = Flat(tech: false);
        int g = noon.SpawnUnit(Brood, "scale_guard", 10, 30, Stand);
        noon.Run(1);
        Assert.Equal(0, noon.Combat.SunWarmedOf(noon.Units.IndexOf(g))); // not without the tech
    }

    /// <summary>Hit points a scale guard takes off a tough spearman in a few seconds.</summary>
    private static (int Dealt, long Blows) Fight(bool tech, int? minute)
    {
        var sim = Flat(tech, minute);
        int foeId = sim.SpawnUnit(Settlers, "spearman", 31, 30, Stand);
        int guardId = sim.SpawnUnit(Brood, "scale_guard", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(Settlers, new[] { foeId }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Brood, new[] { guardId }, UnitStance.Hold));
        sim.Step();
        var u = sim.Units;
        int f = u.IndexOf(foeId), g = u.IndexOf(guardId);
        u.Hp[f] = 10_000; // it outlasts the test, so every blow counts
        u.Morale[f] = 1000;
        u.Hp[g] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(Brood, new[] { guardId }, foeId));
        sim.Run(8 * Tps);
        return (10_000 - u.Hp[u.IndexOf(foeId)], sim.Combat.SunWarmedBlows);
    }

    [Fact]
    public void InTheSunTheirBlowsLandHarder()
    {
        var (plain, none) = Fight(tech: false, Noon);
        var (warmed, blows) = Fight(tech: true, Noon);
        Assert.Equal(0, none);
        Assert.True(blows > 0);
        Assert.True(plain > 0);
        Assert.True(warmed > plain * 108 / 100, $"warmed {warmed}, plain {plain}");

        // At dusk the tech changes nothing.
        var (duskPlain, _) = Fight(tech: false, Dusk);
        var (dusk, duskBlows) = Fight(tech: true, Dusk);
        Assert.Equal(0, duskBlows);
        Assert.Equal(duskPlain, dusk);
    }

    [Fact]
    public void BaskingStonesLetTheSunWarmThemInTheHills()
    {
        var sim = Flat(tech: true);
        int guard = sim.SpawnUnit(Brood, "scale_guard", 22, 22, Stand);
        sim.Map.SetBiome(22, 22, Biome.Hills);
        sim.Run(1);
        Assert.False(sim.Combat.SunWarmed(sim.Units.IndexOf(guard)));
        Assert.NotNull(sim.Economy.PlaceFinished(Brood, sim.Content.Building("basking_stones"), 18, 18));
        Assert.True(sim.Combat.SunWarmed(sim.Units.IndexOf(guard)));
    }

    [Fact]
    public void TheSunWarmedNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"sun_warmed\", \"percent\": 20", "\"type\": \"sun_warmed\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_sun_warmed', effect 1:", e.Message);
    }

    [Fact]
    public void SunWarmedMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(tech: true);
            int a = sim.SpawnUnit(Brood, "scale_guard", 22, 30, Stand);
            int b = sim.SpawnUnit(Settlers, "spearman", 38, 30, Stand);
            sim.Schedule(0, new AttackCommand(Brood, new[] { a }, b));
            sim.Run(15 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
