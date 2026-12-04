using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Fairy tithe (see "Fairy tithe" in docs/rules.md): once researched, every enemy unit that bleeds killed by a
/// unit of theirs gives them 5 mana at once (<see cref="TechEffectType.Tithe"/>, <c>CombatSystem.Tithe.cs</c>).
/// </summary>
public class TitheTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_tithe"));
        return sim;
    }

    [Fact]
    public void FairyTitheIsAFeyTechAfterWildWoods()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("fey_tithe");
        Assert.Equal("Fairy tithe", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "fey_wild_woods");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Tithe, e.Type);
        Assert.Equal(5, e.Amount);
    }

    /// <summary>
    /// A sprite of killerOwner's cuts down a nearly dead enemy spearman that holds its ground. Returns the mana of the Fey
    /// (player 0) and of the killer's side gained over the fight, and the tithes counted.
    /// </summary>
    private static (int FeyGain, int KillerGain, long Tithes, long Mana) Kill(bool learn, int killerOwner = Fey)
    {
        var sim = Flat(learn);
        if (killerOwner != Fey) sim.SetFaction(killerOwner, "fey");
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int sprite = sim.SpawnUnit(killerOwner, "sprite", 40, 38, Stand);
        sim.Step();
        sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
        int feyWas = sim.Economy.Player(Fey).Mana, killerWas = sim.Economy.Player(killerOwner).Mana;
        sim.Schedule(sim.Tick, new AttackCommand(killerOwner, new[] { sprite }, victim));
        for (int t = 0; t < 10 * Tps && sim.Units.IndexOf(victim) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(victim) < 0, "the victim did not die");
        return (sim.Economy.Player(Fey).Mana - feyWas, sim.Economy.Player(killerOwner).Mana - killerWas,
            sim.Combat.TithesTaken, sim.Combat.TitheMana);
    }

    [Fact]
    public void AKillPaysTheFeyFiveMana()
    {
        var (plain, _, none, _) = Kill(learn: false);
        var (paid, _, tithes, mana) = Kill(learn: true);
        Assert.Equal(0, none);
        Assert.Equal(1, tithes);
        Assert.Equal(5, mana);
        Assert.Equal(plain + 5, paid);
    }

    [Fact]
    public void AnotherSidesKillsPayNoTithe()
    {
        // The tech is player 0's; the same kill by player 2, who lacks it, pays nobody.
        var (_, plain, _, _) = Kill(learn: false, killerOwner: 2);
        var (feyGain, otherGain, tithes, _) = Kill(learn: true, killerOwner: 2);
        Assert.Equal(0, tithes);
        Assert.Equal(plain, otherGain);
        Assert.Equal(0, feyGain);
    }

    [Fact]
    public void NoTitheForYourOwnTheBloodlessMachinesOrWildBeasts()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Fey, "sprite", 40, 40, Stand);
        int b = sim.SpawnUnit(Fey, "sprite", 42, 40, Stand);
        int c = sim.SpawnUnit(Foes, "spearman", 44, 40, Stand);
        int tree = sim.SpawnUnit(Foes, "treant", 46, 40, Stand);
        int engine = sim.SpawnUnit(Foes, "catapult", 48, 40, Stand);
        int wolf = sim.SpawnUnit(Simulation.WildPlayer, "wolf", 50, 40, Stand);
        sim.Step();
        int ia = sim.Units.IndexOf(a), ib = sim.Units.IndexOf(b), ic = sim.Units.IndexOf(c);
        int it = sim.Units.IndexOf(tree), ie = sim.Units.IndexOf(engine), iw = sim.Units.IndexOf(wolf);
        Assert.Equal(5, sim.Combat.TitheOf(ic, ia));
        Assert.Equal(0, sim.Combat.TitheOf(ib, ia)); // one of its own
        Assert.Equal(0, sim.Combat.TitheOf(it, ia)); // a treant does not bleed
        Assert.Equal(0, sim.Combat.TitheOf(ie, ia)); // nor does a catapult
        Assert.Equal(0, sim.Combat.TitheOf(iw, ia)); // a wild beast is beaten, not killed
        Assert.Equal(0, sim.Combat.TitheOf(ic, -1));
        Assert.Equal(0, sim.Combat.TitheOf(ia, ic)); // the foe has no such tech
    }

    [Fact]
    public void AnIllusionTakesNoTithe()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Fey, "sprite", 40, 40, Stand);
        int c = sim.SpawnUnit(Foes, "spearman", 44, 40, Stand);
        sim.Step();
        int ia = sim.Units.IndexOf(a), ic = sim.Units.IndexOf(c);
        sim.Units.Illusion[ia] = 1;
        Assert.Equal(0, sim.Combat.TitheOf(ic, ia));
    }

    [Fact]
    public void TheTitheNumberIsChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"tithe\", \"mana\": 5", "\"type\": \"tithe\", \"mana\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_tithe', effect 1:", e.Message);
    }
}
