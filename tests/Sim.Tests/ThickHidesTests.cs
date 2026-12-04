using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Thick hides (see "Thick hides" in docs/rules.md): once researched, a shot landing on a unit of theirs deals
/// 25% less (<see cref="TechEffectType.ThickHides"/>, <c>CombatSystem.ThickHides.cs</c>).
/// </summary>
public class ThickHidesTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Orcs = 0, Rival = 1;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Orcs, "orcs");
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_thick_hides"));
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Step();
        return sim.Units.IndexOf(id);
    }

    [Fact]
    public void ThickHidesIsAnOrcTechAfterBloodRage()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("orc_thick_hides");
        Assert.Equal("Thick hides", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_blood_rage");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.ThickHides, e.Type);
        Assert.Equal(25, e.Percent);
        Assert.Contains("orc_thick_hides", AiPlayer.TechOrder);
        Assert.Contains("orc_thick_hides", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Equal(0, sim.Economy.ThickHidesPercent(Orcs));
        sim.Economy.Grant(Orcs, sim.Content.Tech("orc_thick_hides"));
        Assert.Equal(25, sim.Economy.ThickHidesPercent(Orcs));
        Assert.Equal(0, sim.Economy.ThickHidesPercent(Rival)); // only the player who researched it
    }

    [Fact]
    public void EveryUnitOfTheirsButMachinesHasAThickHide()
    {
        var sim = Flat(learn: true);
        Assert.Equal(25, sim.Combat.ThickHidesOf(Spawn(sim, Orcs, "spearman", 10, 10)));
        Assert.Equal(25, sim.Combat.ThickHidesOf(Spawn(sim, Orcs, "worker", 12, 10)));
        Assert.Equal(0, sim.Combat.ThickHidesOf(Spawn(sim, Orcs, "catapult", 14, 10)));
        Assert.Equal(0, sim.Combat.ThickHidesOf(Spawn(sim, Rival, "spearman", 16, 10)));

        var plain = Flat(learn: false);
        Assert.Equal(0, plain.Combat.ThickHidesOf(Spawn(plain, Orcs, "spearman", 10, 10)));
    }

    /// <summary>Hit points a rival's unit takes off an orc spearman holding its ground for a few seconds, and the hits its hide turned.</summary>
    private static (int Dealt, long Hits) Fight(bool learn, string foeUnit, int foeX)
    {
        var sim = Flat(learn);
        int orcId = sim.SpawnUnit(Orcs, "spearman", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(Orcs, new[] { orcId }, UnitStance.Hold));
        int foeId = sim.SpawnUnit(Rival, foeUnit, foeX, 30, Stand);
        sim.Step();
        int o = sim.Units.IndexOf(orcId);
        sim.Units.Hp[o] = 10_000; // it outlasts the test, so every hit counts
        sim.Units.Morale[o] = 1000;
        int f = sim.Units.IndexOf(foeId);
        sim.Units.Hp[f] = 10_000;
        sim.Units.Morale[f] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(Rival, new[] { foeId }, orcId));
        sim.Run(8 * Tps);
        return (10_000 - sim.Units.Hp[sim.Units.IndexOf(orcId)], sim.Combat.HideHits);
    }

    [Fact]
    public void ShotsOnOrcsDealAQuarterLess()
    {
        var (plain, none) = Fight(learn: false, "archer", 36);
        var (hide, hits) = Fight(learn: true, "archer", 36);
        Assert.Equal(0, none);
        Assert.True(hits > 0);
        Assert.True(plain > 0);
        Assert.True(hide < plain * 90 / 100, $"hide {hide}, plain {plain}");
        Assert.True(hide > plain * 60 / 100, $"hide {hide}, plain {plain}");
    }

    [Fact]
    public void BlowsLandAsEver()
    {
        var (plain, _) = Fight(learn: false, "spearman", 31);
        var (hide, hits) = Fight(learn: true, "spearman", 31);
        Assert.Equal(0, hits);
        Assert.True(plain > 0);
        Assert.Equal(plain, hide);
    }

    [Fact]
    public void TheThickHidesNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"thick_hides\", \"percent\": 25", "\"type\": \"thick_hides\", \"percent\": 95");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_thick_hides', effect 1:", e.Message);
    }

    [Fact]
    public void ThickHidesMatchesAreTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            sim.Map.Starts.Add(new StartArea(Orcs, 24, Stand, 30));
            sim.Map.Starts.Add(new StartArea(Rival, 46, Stand, 30));
            sim.SpawnStartingUnits(12);
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
