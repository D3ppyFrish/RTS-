using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Run them down (see "Run them down" in docs/rules.md): once researched, a blow or shot of a unit of theirs on
/// an enemy unit that is routing deals half as much again (<see cref="TechEffectType.RunDown"/>,
/// <c>CombatSystem.RunDown.cs</c>).
/// </summary>
public class RunDownTests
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
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_run_down"));
        return sim;
    }

    [Fact]
    public void RunThemDownIsAnOrcsTechAfterGrislyTrophies()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_run_down");
        Assert.Equal("Run them down", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_trophies");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.RunDown, e.Type);
        Assert.Equal(50, e.Percent);
        Assert.Contains("orc_run_down", AiPlayer.TechOrder);
        Assert.Contains("orc_run_down", AiPlayer.HardTechOrder);
    }

    [Fact]
    public void OnlyARoutingEnemyIsRunDown()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Orcs, "spearman", 40, 40, Stand);
        int b = sim.SpawnUnit(Orcs, "spearman", 42, 40, Stand);
        int c = sim.SpawnUnit(Foes, "spearman", 44, 40, Stand);
        int engine = sim.SpawnUnit(Orcs, "catapult", 48, 40, Stand);
        sim.Step();
        int ia = sim.Units.IndexOf(a), ib = sim.Units.IndexOf(b), ic = sim.Units.IndexOf(c), ie = sim.Units.IndexOf(engine);
        Assert.Equal(0, sim.Combat.RunDownOf(ia, ic)); // standing its ground
        sim.Units.Rout[ic] = 50;
        sim.Units.Rout[ib] = 50;
        Assert.Equal(50, sim.Combat.RunDownOf(ia, ic));
        Assert.Equal(0, sim.Combat.RunDownOf(ia, ib)); // one of its own
        Assert.Equal(0, sim.Combat.RunDownOf(ie, ic)); // a catapult does not chase
        Assert.Equal(0, sim.Combat.RunDownOf(ic, ib)); // the foe has no such tech
        Assert.Equal(0, sim.Combat.RunDownOf(ia, -1));
    }

    /// <summary>
    /// An orc spearman (or another player's, who lacks the tech) attacks an enemy spearman kept routing (or not). Returns
    /// the hit points the first hit that lands takes off and the hits counted for Run them down.
    /// </summary>
    private static (int Damage, long Hits) FirstHit(bool learn, bool routing, int attacker = Orcs)
    {
        var sim = Flat(learn);
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int orc = sim.SpawnUnit(attacker, "spearman", 40, 38, Stand);
        sim.Step();
        sim.Schedule(sim.Tick, new AttackCommand(attacker, new[] { orc }, victim));
        int full = sim.Units.Hp[sim.Units.IndexOf(victim)];
        for (int t = 0; t < 10 * Tps; t++)
        {
            int v = sim.Units.IndexOf(victim);
            if (routing) sim.Units.Rout[v] = 2 * Tps;
            sim.Step();
            v = sim.Units.IndexOf(victim);
            if (v < 0 || sim.Units.Hp[v] < full) return (v < 0 ? full : full - sim.Units.Hp[v], sim.Combat.RunDownHits);
        }
        Assert.Fail("the spearman never landed a hit");
        return default;
    }

    [Fact]
    public void AHitOnARoutingFoeLandsHalfAsHardAgain()
    {
        var (plain, none) = FirstHit(learn: false, routing: true);
        var (ranDown, hits) = FirstHit(learn: true, routing: true);
        Assert.Equal(0, none);
        Assert.Equal(1, hits);
        Assert.Equal(plain * 150 / 100, ranDown);
    }

    [Fact]
    public void AFoeHoldingItsGroundIsNotRunDown()
    {
        var (plain, _) = FirstHit(learn: false, routing: false);
        var (learnt, hits) = FirstHit(learn: true, routing: false);
        Assert.Equal(0, hits);
        Assert.Equal(plain, learnt);
    }

    [Fact]
    public void AnotherPlayersHitsGainNothing()
    {
        var (plain, _) = FirstHit(learn: false, routing: true);
        var (other, hits) = FirstHit(learn: true, routing: true, attacker: 2);
        Assert.Equal(0, hits);
        Assert.Equal(plain, other);
    }

    [Fact]
    public void TheRunDownNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"run_down\", \"percent\": 50", "\"type\": \"run_down\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_run_down', effect 1:", e.Message);
    }
}
