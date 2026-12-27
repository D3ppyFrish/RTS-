using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Gnawing jaws (see "Gnawing jaws" in docs/rules.md): once researched, every blow a unit of theirs strikes
/// close up at an enemy building lands twice as hard; shots gain nothing (<see cref="TechEffectType.Gnaw"/>,
/// <c>CombatSystem.Gnaw.cs</c>).
/// </summary>
public class GnawTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Hive = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Hive, "deepfolk");
        if (learn) sim.Economy.Grant(Hive, sim.Content.Tech("deep_jaws"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int[] Band(Simulation sim, int owner, string unit, int count, int x, int z) =>
        Enumerable.Range(0, count).Select(k => sim.SpawnUnit(owner, unit, x + k, z, Stand)).ToArray();

    [Fact]
    public void GnawingJawsIsADeepfolkTechAfterSwarmFrenzy()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("deep_jaws");
        Assert.Equal("Gnawing jaws", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(db.Tech("deep_swarm"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Gnaw, e.Type);
        Assert.Equal(100, e.Percent);
        Assert.Contains("deep_jaws", AiPlayer.TechOrder);
        Assert.Contains("deep_jaws", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.GnawPercent(Hive));
        sim.Economy.Grant(Hive, sim.Content.Tech("deep_jaws"));
        Assert.Equal(100, sim.Economy.GnawPercent(Hive));
        Assert.Equal(0, sim.Economy.GnawPercent(Foes)); // only the player who researched it
    }

    [Fact]
    public void OnlyCloseUpBlowsAtEnemyBuildingsGnaw()
    {
        var sim = Flat(learn: true);
        var theirs = Place(sim, Foes, "house", 40, 40);
        var own = Place(sim, Hive, "house", 60, 40);
        int bug = sim.Units.IndexOf(Band(sim, Hive, "skitterling", 1, 40, 50)[0]);
        int spitter = sim.Units.IndexOf(Band(sim, Hive, "spitter", 1, 44, 50)[0]);
        int foe = sim.Units.IndexOf(Band(sim, Foes, "spearman", 1, 60, 50)[0]);
        sim.Step();
        Assert.Equal(100, sim.Combat.GnawOf(bug, theirs));
        Assert.Equal(0, sim.Combat.GnawOf(bug, own)); // not their own
        Assert.Equal(0, sim.Combat.GnawOf(spitter, theirs)); // spit gains nothing
        Assert.Equal(0, sim.Combat.GnawOf(foe, own)); // another player's blows

        var plain = Flat(learn: false);
        var house = Place(plain, Foes, "house", 40, 40);
        int b = plain.Units.IndexOf(Band(plain, Hive, "skitterling", 1, 40, 50)[0]);
        plain.Step();
        Assert.Equal(0, plain.Combat.GnawOf(b, house));
    }

    /// <summary>Four skitterlings chew at an enemy barracks until it falls. Returns the ticks it took and the combat system.</summary>
    private static (long Ticks, CombatSystem Combat) KnockDown(bool learn, string unit = "skitterling")
    {
        var sim = Flat(learn);
        sim.Combat.Torching = false; // no torches: the blows alone are measured
        var barracks = Place(sim, Foes, "barracks", 40, 40);
        var band = Band(sim, Hive, unit, 4, 38, 50);
        foreach (int id in band) sim.Units.Hp[sim.Units.IndexOf(id)] = 100000;
        sim.Schedule(0, new AttackBuildingCommand(Hive, band, barracks.Id));
        for (int t = 0; t < 900 * Tps; t++)
        {
            if (sim.Buildings.Get(barracks.Id) == null) return (sim.Tick, sim.Combat);
            sim.Step();
        }
        Assert.Fail("The barracks did not fall");
        return default;
    }

    [Fact]
    public void TheSwarmBringsABuildingDownInAboutHalfTheTime()
    {
        var (plain, plainCombat) = KnockDown(learn: false);
        var (gnawed, combat) = KnockDown(learn: true);
        Assert.Equal(0, plainCombat.GnawedHits);
        Assert.True(combat.GnawedHits > 0);
        Assert.True(combat.GnawedMore > 0);
        // Every blow twice as hard: down in a little over half the time, give or take walking up to it.
        Assert.True(gnawed * 100 <= plain * 65, $"gnawed fell after {gnawed} ticks, plain after {plain}");
    }

    [Fact]
    public void SpittersShotsAtBuildingsAreNotMadeHarder()
    {
        var (_, combat) = KnockDown(learn: true, unit: "spitter");
        Assert.Equal(0, combat.GnawedHits);
    }

    [Fact]
    public void TheGnawNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"gnaw\", \"percent\": 100", "\"type\": \"gnaw\", \"percent\": 900");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'deep_jaws', effect 1:", e.Message);
    }

    [Fact]
    public void GnawMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            var barracks = Place(sim, Foes, "barracks", 40, 40);
            var band = Band(sim, Hive, "skitterling", 6, 38, 50);
            sim.Schedule(0, new AttackBuildingCommand(Hive, band, barracks.Id));
            sim.Run(30 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
