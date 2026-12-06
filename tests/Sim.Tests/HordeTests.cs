using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' The horde (see "The horde" in docs/rules.md): once researched, a unit of theirs with at least 4 other units
/// of theirs within 4 columns strikes 20% harder (<see cref="TechEffectType.Horde"/>, <c>CombatSystem.Horde.cs</c>).
/// </summary>
public class HordeTests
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
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_horde"));
        return sim;
    }

    /// <summary>Spawns n units of the player in a row from (x, z), each held where it stands; returns their ids.</summary>
    private static int[] Crowd(Simulation sim, int player, int n, int x, int z, string unit = "spearman")
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(player, unit, x + k, z, Stand);
        sim.Schedule(0, new StanceCommand(player, ids, UnitStance.Hold));
        return ids;
    }

    [Fact]
    public void TheHordeIsAnOrcsTechAfterThickHides()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_horde");
        Assert.Equal("The horde", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_thick_hides");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Horde, e.Type);
        Assert.Equal(4, e.Amount);
        Assert.Equal(4, e.Radius);
        Assert.Equal(20, e.Percent);
        Assert.Contains("orc_horde", AiPlayer.TechOrder);
        Assert.Contains("orc_horde", AiPlayer.HardTechOrder);
    }

    [Fact]
    public void OnlyAUnitWithFourOfItsOwnNearStrikesInTheHorde()
    {
        var sim = Flat();
        var mob = Crowd(sim, Orcs, 5, 20, 20); // five in a row: each has the other four within 4 columns
        var few = Crowd(sim, Orcs, 4, 20, 50); // four: each has only three others
        var foes = Crowd(sim, Foes, 5, 60, 20); // the foe has no such tech
        var spread = new[] { sim.SpawnUnit(Orcs, "spearman", 20, 80, Stand) };
        for (int k = 1; k < 5; k++) sim.SpawnUnit(Orcs, "spearman", 20 + 6 * k, 80, Stand); // 6 columns apart: no company
        int engine = sim.SpawnUnit(Orcs, "catapult", 22, 22, Stand); // in the mob's midst, but a machine
        sim.Step();
        int I(int id) => sim.Units.IndexOf(id);
        foreach (int id in mob) Assert.Equal(20, sim.Combat.HordeOf(I(id)));
        Assert.True(sim.Combat.InHorde(I(mob[0])));
        foreach (int id in few) Assert.Equal(0, sim.Combat.HordeOf(I(id)));
        foreach (int id in foes) Assert.Equal(0, sim.Combat.HordeOf(I(id)));
        Assert.Equal(0, sim.Combat.HordeOf(I(spread[0])));
        Assert.Equal(0, sim.Combat.HordeOf(I(engine))); // a machine gains nothing
        Assert.Equal(0, sim.Combat.HordeOf(-1));
    }

    [Fact]
    public void WithoutTheTechNobodyStrikesInTheHorde()
    {
        var sim = Flat(learn: false);
        var mob = Crowd(sim, Orcs, 6, 20, 20);
        sim.Step();
        foreach (int id in mob) Assert.Equal(0, sim.Combat.HordeOf(sim.Units.IndexOf(id)));
    }

    [Fact]
    public void FriendsWalkingOffBreakTheHorde()
    {
        var sim = Flat();
        var mob = Crowd(sim, Orcs, 5, 40, 40);
        sim.Step();
        int a = mob[0];
        Assert.Equal(20, sim.Combat.HordeOf(sim.Units.IndexOf(a)));
        sim.Schedule(sim.Tick, new MoveCommand(Orcs, new[] { mob[3], mob[4] }, 80, 40));
        for (int t = 0; t < 20 * Tps && sim.Combat.HordeOf(sim.Units.IndexOf(a)) > 0; t++) sim.Step();
        Assert.Equal(0, sim.Combat.HordeOf(sim.Units.IndexOf(a)));
    }

    /// <summary>
    /// A giant rider of the attacker attacks an enemy spearman holding its ground, with friends standing by (held, out of the
    /// fight) or not. Returns the hit points the first hit that lands takes off and the blows counted for The horde.
    /// </summary>
    private static (int Damage, long Blows) FirstHit(bool learn, int friends, int attacker = Orcs)
    {
        var sim = Flat(learn);
        if (attacker != Orcs) sim.SetFaction(attacker, "orcs");
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int orc = sim.SpawnUnit(attacker, "giant_rider", 40, 38, Stand);
        if (friends > 0) Crowd(sim, attacker, friends, 39, 36, "worker");
        sim.Step();
        sim.Schedule(sim.Tick, new AttackCommand(attacker, new[] { orc }, victim));
        int full = sim.Units.Hp[sim.Units.IndexOf(victim)];
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            int v = sim.Units.IndexOf(victim);
            if (v < 0 || sim.Units.Hp[v] < full) return (v < 0 ? full : full - sim.Units.Hp[v], sim.Combat.HordeBlows);
        }
        Assert.Fail("the orc never landed a hit");
        return default;
    }

    [Fact]
    public void ABlowStruckInTheHordeLandsHarder()
    {
        var (plain, none) = FirstHit(learn: false, friends: 4);
        var (horde, blows) = FirstHit(learn: true, friends: 4);
        Assert.Equal(0, none);
        Assert.Equal(1, blows);
        Assert.True(plain > 1);
        Assert.True(horde > plain, $"horde {horde}, plain {plain}");
        Assert.True(horde <= plain * 120 / 100 + 1);
    }

    [Fact]
    public void ABlowStruckWithTooFewBesideItIsAsEver()
    {
        var (plain, _) = FirstHit(learn: false, friends: 3);
        var (learnt, blows) = FirstHit(learn: true, friends: 3);
        Assert.Equal(0, blows);
        Assert.Equal(plain, learnt);
    }

    [Fact]
    public void AnotherPlayersBlowsGainNothing()
    {
        var (plain, _) = FirstHit(learn: false, friends: 4);
        var (other, blows) = FirstHit(learn: true, friends: 4, attacker: 2);
        Assert.Equal(0, blows);
        Assert.Equal(plain, other);
    }

    [Fact]
    public void TheHordeNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"horde\", \"amount\": 4", "\"type\": \"horde\", \"amount\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_horde', effect 1:", e.Message);
    }
}
