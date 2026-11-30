using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Death roll (see "Death roll" in docs/rules.md): once researched, a melee blow of a unit of theirs
/// standing in the water, on an enemy in the water who is not amphibious, deals half as much again
/// (<see cref="TechEffectType.DeathRoll"/>, <c>CombatSystem.DeathRoll.cs</c>).
/// </summary>
public class DeathRollTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4 (in a pool at 3)
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_death_roll"));
        return sim;
    }

    /// <summary>A pool of water a block deep (where units stand at <see cref="Ground"/>) over the columns from (x0, z0) to (x1, z1).</summary>
    private static void Pool(Simulation sim, int x0, int z0, int x1, int z1)
    {
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
            sim.World.Set(x, Ground, z, BlockType.Water);
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z, bool wet)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, wet ? Ground : Stand);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void DeathRollIsAReptilianTechAfterLurkersStrike()
    {
        var tech = ContentDb.Default.Tech("reptile_death_roll");
        Assert.Equal("Death roll", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.DeathRoll, e.Type);
        Assert.Equal(50, e.Percent);
    }

    [Fact]
    public void AScaleGuardInTheWaterRollsAFoeInTheWater()
    {
        var sim = Flat();
        Pool(sim, 20, 20, 40, 40);
        int guard = Spawn(sim, Brood, "scale_guard", 30, 30, wet: true);
        int foe = Spawn(sim, 1, "spearman", 31, 30, wet: true);
        Assert.True(sim.Combat.InWater(guard));
        Assert.True(sim.Combat.InWater(foe));
        Assert.True(sim.Combat.CanRoll(guard));
        Assert.Equal(50, sim.Combat.RollOf(guard, foe));
    }

    [Fact]
    public void NoRollOnDryLandOrOnTheBroodsKin()
    {
        var sim = Flat();
        Pool(sim, 20, 20, 30, 40);
        int guard = Spawn(sim, Brood, "scale_guard", 28, 30, wet: true);
        int dry = Spawn(sim, 1, "spearman", 34, 30, wet: false); // on the bank
        int kin = Spawn(sim, 1, "scale_guard", 28, 32, wet: true); // a rival's amphibious unit
        int ashore = Spawn(sim, Brood, "scale_guard", 36, 30, wet: false);
        int foe = Spawn(sim, 1, "spearman", 29, 34, wet: true);
        Assert.Equal(0, sim.Combat.RollOf(guard, dry));
        Assert.Equal(0, sim.Combat.RollOf(guard, kin));
        Assert.Equal(0, sim.Combat.RollOf(ashore, foe));
        Assert.False(sim.Combat.CanRoll(ashore));
    }

    [Fact]
    public void ShotsAndOthersDoNotRoll()
    {
        var sim = Flat();
        Pool(sim, 20, 20, 40, 40);
        int piper = Spawn(sim, Brood, "blowpiper", 30, 30, wet: true);
        int foe = Spawn(sim, 1, "spearman", 32, 30, wet: true);
        Assert.Equal(0, sim.Combat.RollOf(piper, foe));
        Assert.False(sim.Combat.CanRoll(piper));

        // Without the tech no one rolls; and the enemy's own spearman in the water does not roll the brood.
        var plain = Flat(learn: false);
        Pool(plain, 20, 20, 40, 40);
        int guard = Spawn(plain, Brood, "scale_guard", 30, 30, wet: true);
        int spear = Spawn(plain, 1, "spearman", 31, 30, wet: true);
        Assert.Equal(0, plain.Combat.RollOf(guard, spear));
        Assert.Equal(0, sim.Combat.RollOf(foe, piper));
    }

    /// <summary>Hit points a scale guard takes off a spearman holding its ground in a few seconds, both in a pool.</summary>
    private static (int Dealt, long Rolls) Duel(bool learn, bool wet = true)
    {
        var sim = Flat(learn);
        Pool(sim, 20, 20, 40, 40);
        int foeId = sim.SpawnUnit(1, "spearman", 30, 30, wet ? Ground : Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { foeId }, UnitStance.Hold));
        int guardId = sim.SpawnUnit(Brood, "scale_guard", 32, 30, wet ? Ground : Stand);
        sim.Step();
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000; // it outlasts the test, so every blow counts
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Brood, new[] { guardId }, foeId));
        sim.Run(4 * Tps);
        f = sim.Units.IndexOf(foeId);
        return (10_000 - sim.Units.Hp[f], sim.Combat.DeathRolls);
    }

    [Fact]
    public void ARollingScaleGuardHitsHarderInTheWater()
    {
        var (plain, none) = Duel(learn: false);
        var (rolled, rolls) = Duel(learn: true);
        Assert.Equal(0, none);
        Assert.True(rolls > 0);
        Assert.True(plain > 0);
        Assert.True(rolled > plain * 13 / 10, $"rolled {rolled}, plain {plain}");
    }

    [Fact]
    public void TheDeathRollNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"death_roll\", \"percent\": 50", "\"type\": \"death_roll\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_death_roll', effect 1:", e.Message);
    }
}
