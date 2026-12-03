using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Low in the water (see "Low in the water" in docs/rules.md): once researched, a shot landing on an
/// amphibious unit of theirs standing in the water deals 40% less (<see cref="TechEffectType.LowWater"/>,
/// <c>CombatSystem.LowWater.cs</c>).
/// </summary>
public class LowWaterTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4 (in a pool at 3)
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0, Rival = 1;

    private static Simulation Flat(bool learn, bool pool = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false; // never night, so the brood is never chilled
        sim.SetFaction(Brood, "reptilians");
        if (pool)
            for (int z = 20; z <= 40; z++)
            for (int x = 20; x <= 40; x++)
                sim.World.Set(x, Ground, z, BlockType.Water);
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_low_water"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z, bool wet)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, wet ? Ground : Stand);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void LowInTheWaterIsAReptilianTechAfterLurkersStrike()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("reptile_low_water");
        Assert.Equal("Low in the water", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.LowWater, e.Type);
        Assert.Equal(40, e.Percent);
        Assert.Contains("reptile_low_water", AiPlayer.TechOrder);
        Assert.Contains("reptile_low_water", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.LowWaterPercent(Brood));
        sim.Economy.Grant(Brood, sim.Content.Tech("reptile_low_water"));
        Assert.Equal(40, sim.Economy.LowWaterPercent(Brood));
        Assert.Equal(0, sim.Economy.LowWaterPercent(Rival)); // only the player who researched it
    }

    [Fact]
    public void ItIsWorkedOutFromWhereTheUnitStands()
    {
        var sim = Flat(learn: true);
        int wet = Spawn(sim, Brood, "scale_guard", 30, 30, wet: true);
        int dry = Spawn(sim, Brood, "scale_guard", 10, 10, wet: false);
        int worker = Spawn(sim, Brood, "worker", 32, 32, wet: true); // everyone's workers are not amphibious
        int foe = Spawn(sim, Rival, "spearman", 34, 34, wet: true);
        Assert.Equal(40, sim.Combat.LowWaterOf(wet));
        Assert.True(sim.Combat.LowInWater(wet));
        Assert.False(sim.Combat.LowInWater(dry));
        Assert.False(sim.Combat.LowInWater(worker));
        Assert.False(sim.Combat.LowInWater(foe)); // another player's unit in the same pool

        var plain = Flat(learn: false);
        Assert.False(plain.Combat.LowInWater(Spawn(plain, Brood, "scale_guard", 30, 30, wet: true)));
    }

    /// <summary>Hit points a rival's unit takes off a scale guard holding its ground for a few seconds, and the hits the water turned.</summary>
    private static (int Dealt, long Turned) Fight(bool learn, bool wet, string foeUnit, int foeX)
    {
        var sim = Flat(learn, pool: wet);
        int guardId = sim.SpawnUnit(Brood, "scale_guard", 30, 30, wet ? Ground : Stand);
        sim.Schedule(0, new StanceCommand(Brood, new[] { guardId }, UnitStance.Hold));
        int foeId = sim.SpawnUnit(Rival, foeUnit, foeX, 30, wet && foeX <= 40 ? Ground : Stand);
        sim.Step();
        int g = sim.Units.IndexOf(guardId);
        sim.Units.Hp[g] = 10_000; // it outlasts the test, so every hit counts
        sim.Units.Morale[g] = 1000;
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000;
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, guardId));
        sim.Run(8 * Tps);
        return (10_000 - sim.Units.Hp[sim.Units.IndexOf(guardId)], sim.Combat.LowWaterHits);
    }

    [Fact]
    public void ShotsOnTheBroodInTheWaterDealTwoFifthsLess()
    {
        var (plain, none) = Fight(learn: false, wet: true, "archer", 36);
        var (low, hits) = Fight(learn: true, wet: true, "archer", 36);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(low < plain * 75 / 100, $"low {low}, plain {plain}");
        Assert.True(low > plain * 45 / 100, $"low {low}, plain {plain}");
    }

    [Fact]
    public void ShotsOnDryGroundAndBlowsInTheWaterLandAsEver()
    {
        // On dry ground the archer's shots land as anyone's.
        var (dryPlain, _) = Fight(learn: false, wet: false, "archer", 36);
        var (dry, dryHits) = Fight(learn: true, wet: false, "archer", 36);
        Assert.Equal(0, dryHits);
        Assert.Equal(dryPlain, dry);

        // A spearman's blows in the water are no shots.
        var (meleePlain, _) = Fight(learn: false, wet: true, "spearman", 31);
        var (melee, meleeHits) = Fight(learn: true, wet: true, "spearman", 31);
        Assert.Equal(0, meleeHits);
        Assert.True(meleePlain > 0);
        Assert.Equal(meleePlain, melee);
    }

    [Fact]
    public void TheLowInTheWaterNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"low_water\", \"percent\": 40", "\"type\": \"low_water\", \"percent\": 95");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_low_water', effect 1:", e.Message);
    }

    [Fact]
    public void LowInTheWaterMatchesAreTheSameEveryTime()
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
