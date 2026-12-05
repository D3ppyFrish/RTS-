using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Torpor (see "Torpor" in docs/rules.md): once researched, a blow or shot landing on a cold-blooded unit
/// of theirs that is chilled deals 25% less (<see cref="TechEffectType.Torpor"/>, <c>CombatSystem.Torpor.cs</c>).
/// </summary>
public class TorporTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0, Rival = 1;

    /// <summary>A flat world, never night; with <paramref name="hills"/> every column is hills, so the brood is chilled.</summary>
    private static Simulation Flat(bool learn, bool hills = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Brood, "reptilians");
        if (hills)
            for (int x = 0; x < 64; x++)
                for (int z = 0; z < 64; z++)
                    sim.Map.SetBiome(x, z, Biome.Hills);
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_torpor"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void TorporIsAReptilianTechAfterLurkersStrike()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("reptile_torpor");
        Assert.Equal("Torpor", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Torpor, e.Type);
        Assert.Equal(25, e.Percent);
        Assert.Contains("reptile_torpor", AiPlayer.TechOrder);
        Assert.Contains("reptile_torpor", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.TorporPercent(Brood));
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_torpor"));
        Assert.Equal(25, sim.Economy.TorporPercent(Brood));
        Assert.Equal(0, sim.Economy.TorporPercent(Rival)); // only the player who researched it
    }

    [Fact]
    public void OnlyTheirChilledColdBloodedGainIt()
    {
        var sim = Flat(learn: true);
        int guard = Spawn(sim, Brood, "scale_guard", 10, 10);
        Assert.True(sim.Combat.Chilled(guard));
        Assert.Equal(25, sim.Combat.TorporOf(guard));
        Assert.Equal(0, sim.Combat.TorporOf(Spawn(sim, Brood, "spearman", 12, 10))); // not cold-blooded
        Assert.Equal(0, sim.Combat.TorporOf(Spawn(sim, Rival, "spearman", 14, 10)));

        var warm = Flat(learn: true, hills: false); // never night, no hills: never chilled
        int w = Spawn(warm, Brood, "scale_guard", 10, 10);
        Assert.False(warm.Combat.Chilled(w));
        Assert.Equal(0, warm.Combat.TorporOf(w));

        var plain = Flat(learn: false);
        Assert.Equal(0, plain.Combat.TorporOf(Spawn(plain, Brood, "scale_guard", 10, 10)));
    }

    /// <summary>Hit points a rival's unit takes off a scale guard holding its ground for a few seconds, and the hits torpor turned.</summary>
    private static (int Dealt, long Hits) Fight(bool learn, bool hills, string foeUnit, int foeX)
    {
        var sim = Flat(learn, hills);
        int guardId = sim.SpawnUnit(Brood, "scale_guard", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(Brood, new[] { guardId }, UnitStance.Hold));
        int foeId = sim.SpawnUnit(Rival, foeUnit, foeX, 30, Stand);
        sim.Step();
        int g = sim.Units.IndexOf(guardId);
        sim.Units.Hp[g] = 10_000; // it outlasts the test, so every hit counts
        sim.Units.Morale[g] = 1000;
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000;
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, guardId));
        sim.Run(8 * Tps);
        return (10_000 - sim.Units.Hp[sim.Units.IndexOf(guardId)], sim.Combat.TorporHits);
    }

    [Theory]
    [InlineData("spearman", 31)]
    [InlineData("archer", 36)]
    public void BlowsAndShotsOnTheChilledDealAQuarterLess(string foe, int foeX)
    {
        var (plain, none) = Fight(learn: false, hills: true, foe, foeX);
        var (torpid, hits) = Fight(learn: true, hills: true, foe, foeX);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(torpid < plain * 90 / 100, $"torpid {torpid}, plain {plain}");
        Assert.True(torpid > plain * 60 / 100, $"torpid {torpid}, plain {plain}");
    }

    [Fact]
    public void WarmTheyTakeHitsAsEver()
    {
        var (plain, _) = Fight(learn: false, hills: false, "spearman", 31);
        var (warm, hits) = Fight(learn: true, hills: false, "spearman", 31);
        Assert.Equal(0, hits);
        Assert.True(plain > 0);
        Assert.Equal(plain, warm);
    }

    [Fact]
    public void TheTorporNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"torpor\", \"percent\": 25", "\"type\": \"torpor\", \"percent\": 95");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_torpor', effect 1:", e.Message);
    }

    [Fact]
    public void TorporMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            sim.Map.Starts.Add(new StartArea(Brood, 24, Stand, 30));
            sim.Map.Starts.Add(new StartArea(Rival, 46, Stand, 30));
            sim.SpawnStartingUnits(12);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
