using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Blood rage (see "Blood rage" in docs/rules.md): once researched, a unit of theirs at half its hit points or
/// less strikes half as hard again (<see cref="TechEffectType.BloodRage"/>, <c>CombatSystem.BloodRage.cs</c>).
/// </summary>
public class BloodRageTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Orcs = 0;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_blood_rage"));
        return sim;
    }

    /// <summary>Spawns an Orc unit, lets it settle a tick, then sets its hit points to the given percent of its most.</summary>
    private static int Hurt(Simulation sim, string unit, int percent, int x = 40)
    {
        int id = sim.SpawnUnit(Orcs, unit, x, 40, Stand);
        sim.Step();
        int i = sim.Units.IndexOf(id);
        sim.Units.Hp[i] = sim.MaxHpOf(i) * percent / 100;
        return i;
    }

    [Fact]
    public void BloodRageIsAnOrcsTechAfterWarDrums()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_blood_rage");
        Assert.Equal("Blood rage", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_war_drums");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.BloodRage, e.Type);
        Assert.Equal(50, e.Amount);
        Assert.Equal(50, e.Percent);
    }

    [Fact]
    public void AnOrcAtHalfItsLifeOrLessRages()
    {
        var sim = Flat();
        var def = sim.Content.Unit("spearman");
        int half = Hurt(sim, "spearman", 50, 40);
        int fresh = Hurt(sim, "spearman", 100, 44);
        int scratched = Hurt(sim, "spearman", 60, 48);
        Assert.Equal(50, sim.Combat.RageOf(half));
        Assert.Equal(def.Damage * 150 / 100, sim.Combat.AttackOf(half, def));
        Assert.Equal(0, sim.Combat.RageOf(fresh));
        Assert.Equal(0, sim.Combat.RageOf(scratched));
        Assert.Equal(def.Damage, sim.Combat.AttackOf(fresh, def));

        // Healed above half, it calms down.
        sim.Units.Hp[half] = sim.MaxHpOf(half) * 3 / 4;
        Assert.False(sim.Combat.Raging(half));
    }

    [Fact]
    public void WithoutTheTechAHurtOrcStrikesAsEver()
    {
        var sim = Flat(learn: false);
        int i = Hurt(sim, "spearman", 20);
        Assert.Equal(0, sim.Combat.RageOf(i));
        Assert.Equal(sim.Content.Unit("spearman").Damage, sim.Combat.AttackOf(i, sim.Content.Unit("spearman")));
    }

    [Fact]
    public void MachinesAndOtherPlayersDoNotRage()
    {
        var sim = Flat();
        int catapult = Hurt(sim, "catapult", 20);
        Assert.Equal(0, sim.Combat.RageOf(catapult));

        int other = sim.SpawnUnit(1, "spearman", 60, 40, Stand);
        sim.Step();
        int j = sim.Units.IndexOf(other);
        sim.Units.Hp[j] = 10;
        Assert.Equal(0, sim.Combat.RageOf(j));
    }

    /// <summary>Hit points a badly hurt Orc spearman takes off an enemy spearman holding its ground in a few seconds.</summary>
    private static (int Dealt, long Raging) Duel(bool learn)
    {
        var sim = Flat(learn);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { foe }, UnitStance.Hold));
        int orc = sim.SpawnUnit(Orcs, "spearman", 42, 40, Stand);
        sim.Step();
        int o = sim.Units.IndexOf(orc);
        sim.Units.Hp[o] = sim.MaxHpOf(o) * 40 / 100;
        sim.Units.Morale[o] = 100;
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { orc }, foe));
        int f = sim.Units.IndexOf(foe);
        sim.Units.Hp[f] = 10_000; // it outlasts the test, so every blow counts
        sim.Run(4 * Tps);
        f = sim.Units.IndexOf(foe);
        return (10_000 - sim.Units.Hp[f], sim.Combat.RagingBlows);
    }

    [Fact]
    public void ARagingOrcHitsHarderInAFight()
    {
        var (plain, none) = Duel(learn: false);
        var (raging, blows) = Duel(learn: true);
        Assert.Equal(0, none);
        Assert.True(blows > 0);
        Assert.True(plain > 0);
        Assert.True(raging > plain, $"raging {raging}, plain {plain}");
    }

    [Fact]
    public void TheBloodRageNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"blood_rage\", \"below\": 50,", "\"type\": \"blood_rage\", \"below\": 100,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_blood_rage', effect 1:", e.Message);
    }
}
