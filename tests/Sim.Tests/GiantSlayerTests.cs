using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Giant-slayers (see "Giant-slayers" in docs/rules.md): once researched, a blow or shot of a unit of theirs
/// on an enemy unit whose kind has 150 hit points or more deals half as much again (<see cref="TechEffectType.GiantSlayer"/>,
/// <c>CombatSystem.GiantSlayer.cs</c>).
/// </summary>
public class GiantSlayerTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Dwarves = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (learn) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_giant_slayers"));
        return sim;
    }

    [Fact]
    public void GiantSlayersIsADwarvesTechAfterTheBookOfGrudges()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("dwarf_giant_slayers");
        Assert.Equal("Giant-slayers", tech.Name);
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "dwarf_grudges");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.GiantSlayer, e.Type);
        Assert.Equal(150, e.Amount);
        Assert.Equal(50, e.Percent);
        Assert.Contains("dwarf_giant_slayers", AiPlayer.TechOrder);
        Assert.Contains("dwarf_giant_slayers", AiPlayer.HardTechOrder);
    }

    [Fact]
    public void OnlyABigEnemyIsAGiant()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Dwarves, "ironshield", 40, 40, Stand);
        int own = sim.SpawnUnit(Dwarves, "ogre_brute", 42, 40, Stand);
        int ogre = sim.SpawnUnit(Foes, "ogre_brute", 44, 40, Stand);
        int horselord = sim.SpawnUnit(Foes, "horselord", 46, 40, Stand); // 180: a giant
        int knight = sim.SpawnUnit(Foes, "knight", 48, 40, Stand); // 130: not
        int ram = sim.SpawnUnit(Foes, "battering_ram", 50, 40, Stand); // 300, but a machine
        int engine = sim.SpawnUnit(Dwarves, "catapult", 52, 40, Stand);
        sim.Step();
        int I(int id) => sim.Units.IndexOf(id);
        Assert.Equal(50, sim.Combat.GiantSlayerOf(I(a), I(ogre)));
        Assert.Equal(50, sim.Combat.GiantSlayerOf(I(a), I(horselord)));
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(a), I(knight)));
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(a), I(ram)));
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(a), I(own))); // one of its own
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(engine), I(ogre))); // a catapult gains nothing
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(ogre), I(horselord))); // the foe has no such tech
        Assert.Equal(0, sim.Combat.GiantSlayerOf(I(a), -1));
        Assert.True(sim.Combat.IsGiantTo(Dwarves, I(ogre)));
        Assert.False(sim.Combat.IsGiantTo(Foes, I(ogre)));
    }

    /// <summary>
    /// An ironshield of the Dwarves (or another player's) attacks an enemy of the given kind holding its ground. Returns the
    /// hit points the first hit that lands takes off and the hits counted for Giant-slayers.
    /// </summary>
    private static (int Damage, long Hits) FirstHit(bool learn, string victimKind, int attacker = Dwarves)
    {
        var sim = Flat(learn);
        int victim = sim.SpawnUnit(Foes, victimKind, 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int dwarf = sim.SpawnUnit(attacker, "ironshield", 40, 38, Stand);
        sim.Step();
        sim.Schedule(sim.Tick, new AttackCommand(attacker, new[] { dwarf }, victim));
        int full = sim.Units.Hp[sim.Units.IndexOf(victim)];
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            int v = sim.Units.IndexOf(victim);
            if (v < 0 || sim.Units.Hp[v] < full) return (v < 0 ? full : full - sim.Units.Hp[v], sim.Combat.GiantSlayerHits);
        }
        Assert.Fail("the ironshield never landed a hit");
        return default;
    }

    [Fact]
    public void AHitOnAGiantLandsHalfAsHardAgain()
    {
        var (plain, none) = FirstHit(learn: false, "ogre_brute");
        var (slain, hits) = FirstHit(learn: true, "ogre_brute");
        Assert.Equal(0, none);
        Assert.Equal(1, hits);
        Assert.True(plain > 1);
        Assert.Equal(plain * 150 / 100, slain);
    }

    [Fact]
    public void AnOrdinaryFoeIsFoughtAsEver()
    {
        var (plain, _) = FirstHit(learn: false, "spearman");
        var (learnt, hits) = FirstHit(learn: true, "spearman");
        Assert.Equal(0, hits);
        Assert.Equal(plain, learnt);
    }

    [Fact]
    public void AnotherPlayersHitsGainNothing()
    {
        var (plain, _) = FirstHit(learn: false, "ogre_brute");
        var (other, hits) = FirstHit(learn: true, "ogre_brute", attacker: 2);
        Assert.Equal(0, hits);
        Assert.Equal(plain, other);
    }

    [Fact]
    public void TheGiantSlayerNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"giant_slayer\", \"hp\": 150", "\"type\": \"giant_slayer\", \"hp\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'dwarf_giant_slayers', effect 1:", e.Message);
    }
}
