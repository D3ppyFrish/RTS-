using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Feast of the fallen (see "Feast of the fallen" in docs/rules.md): once researched, a unit of theirs that
/// kills an enemy unit that bleeds gets back a quarter of its most hit points at once
/// (<see cref="TechEffectType.Feast"/>, <c>CombatSystem.Feast.cs</c>).
/// </summary>
public class FeastTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Orcs = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_feast"));
        return sim;
    }

    [Fact]
    public void FeastOfTheFallenIsAnOrcsTechAfterBloodRage()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_feast");
        Assert.Equal("Feast of the fallen", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_blood_rage");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Feast, e.Type);
        Assert.Equal(25, e.Percent);
    }

    /// <summary>
    /// A hurt spearman of killerOwner's cuts down a nearly dead enemy spearman that holds its ground. Returns the killer's
    /// hit points after, its most hit points, and the feasts counted.
    /// </summary>
    private static (int Hp, int Max, long Feasts, long Healed) Kill(bool learn, int startHp, int killerOwner = Orcs)
    {
        var sim = Flat(learn);
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int orc = sim.SpawnUnit(killerOwner, "spearman", 40, 38, Stand);
        sim.Step();
        sim.Units.Hp[sim.Units.IndexOf(orc)] = startHp;
        sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(killerOwner, new[] { orc }, victim));
        for (int t = 0; t < 10 * Tps && sim.Units.IndexOf(victim) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(victim) < 0, "the victim did not die");
        int o = sim.Units.IndexOf(orc);
        return (sim.Units.Hp[o], sim.MaxHpOf(o), sim.Combat.Feasts, sim.Combat.FeastHealed);
    }

    [Fact]
    public void AKillGivesTheOrcBackAQuarterOfItsHitPoints()
    {
        var (plainHp, max, none, _) = Kill(learn: false, startHp: 20);
        var (fedHp, _, feasts, healed) = Kill(learn: true, startHp: 20);
        Assert.Equal(0, none);
        Assert.Equal(1, feasts);
        Assert.Equal(max / 4, healed);
        Assert.Equal(plainHp + max / 4, fedHp);
    }

    [Fact]
    public void TheFeastStopsAtTheMostHitPoints()
    {
        var sim = Flat();
        int probe = sim.SpawnUnit(Orcs, "spearman", 10, 10, Stand);
        sim.Step();
        int max = sim.MaxHpOf(sim.Units.IndexOf(probe));
        var (hp, _, feasts, healed) = Kill(learn: true, startHp: max - 3);
        Assert.Equal(1, feasts);
        Assert.Equal(max, hp);
        Assert.Equal(3, healed);
    }

    [Fact]
    public void AnotherFactionsKillsFeedNobody()
    {
        // The tech is the Orcs' (player 0); the same kill by player 2, who lacks it, heals nothing.
        var (plainHp, _, _, _) = Kill(learn: false, startHp: 20);
        var (otherHp, _, feasts, _) = Kill(learn: true, startHp: 20, killerOwner: 2);
        Assert.Equal(0, feasts);
        Assert.Equal(plainHp, otherHp);
    }

    [Fact]
    public void NoFeastOnYourOwnTheBloodlessOrFromAMachine()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Orcs, "spearman", 40, 40, Stand);
        int b = sim.SpawnUnit(Orcs, "spearman", 42, 40, Stand);
        int c = sim.SpawnUnit(Foes, "spearman", 44, 40, Stand);
        int tree = sim.SpawnUnit(Foes, "treant", 46, 40, Stand);
        int engine = sim.SpawnUnit(Orcs, "catapult", 48, 40, Stand);
        sim.Step();
        int ia = sim.Units.IndexOf(a), ib = sim.Units.IndexOf(b), ic = sim.Units.IndexOf(c);
        int it = sim.Units.IndexOf(tree), ie = sim.Units.IndexOf(engine);
        Assert.Equal(sim.MaxHpOf(ia) / 4, sim.Combat.FeastOf(ic, ia));
        Assert.Equal(0, sim.Combat.FeastOf(ib, ia)); // one of its own
        Assert.Equal(0, sim.Combat.FeastOf(it, ia)); // a treant does not bleed
        Assert.Equal(0, sim.Combat.FeastOf(ic, ie)); // a catapult eats nothing
        Assert.Equal(0, sim.Combat.FeastOf(ic, -1));
        Assert.Equal(0, sim.Combat.FeastOf(ia, ic)); // the foe has no such tech
    }

    [Fact]
    public void TheFeastNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"feast\", \"percent\": 25", "\"type\": \"feast\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_feast', effect 1:", e.Message);
    }
}
