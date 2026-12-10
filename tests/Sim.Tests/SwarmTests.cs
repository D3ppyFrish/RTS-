using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Swarm frenzy (see "The Deepfolk" in docs/rules.md, <c>Units/CombatSystem.Swarm.cs</c>): each fighting
/// unit of theirs strikes harder for every other one of theirs close by, up to a most.
/// </summary>
public class SwarmTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "deepfolk");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("deep_swarm"));

    private static int Frenzy(Simulation sim, int id) => sim.Combat.FrenzyOf(sim.Units.IndexOf(id));

    [Fact]
    public void SwarmFrenzyIsTheDeepfolksTechForTheirFighters()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("deep_swarm");
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains("deep_chitin", tech.Requires.Select(r => r.Id));
        var e = Assert.Single(tech.Effects);
        Assert.Equal((TechEffectType.Swarm, true, 8, 24, 3), (e.Type, e.Fighters, e.Percent, e.Most, e.Radius));
        Assert.Contains("deep_swarm", AiPlayer.TechOrder);
        Assert.Contains("deep_swarm", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.False(sim.Economy.Swarms(0, content.Unit("skitterling")));
        Learn(sim, 0);
        Assert.True(sim.Economy.Swarms(0, content.Unit("skitterling")));
        Assert.True(sim.Economy.Swarms(0, content.Unit("spitter")));
        Assert.True(sim.Economy.Swarms(0, content.Unit("burrower")));
        Assert.False(sim.Economy.Swarms(0, content.Unit("worker"))); // workers do not fight
        Assert.False(sim.Economy.Swarms(1, content.Unit("skitterling"))); // nor do the rival's, without the tech
        Assert.Equal((8, 24, 3), sim.Economy.SwarmRule(0));
    }

    [Fact]
    public void EachKinCloseByAddsToTheFrenzyUpToTheMost()
    {
        var sim = Flat();
        int alone = sim.SpawnUnit(0, "skitterling", 10, 10, Stand);
        int a = sim.SpawnUnit(0, "skitterling", 40, 40, Stand);
        int b = sim.SpawnUnit(0, "skitterling", 41, 40, Stand);
        int c = sim.SpawnUnit(0, "spitter", 40, 42, Stand);
        sim.Run(1);
        Assert.Equal(0, Frenzy(sim, alone));
        Assert.Equal(16, Frenzy(sim, a)); // two kin: 2 x 8
        Assert.Equal(16, Frenzy(sim, c));

        // Seven more round them: the most is 24, however many there are.
        for (int k = 0; k < 7; k++) sim.SpawnUnit(0, "skitterling", 39 + k % 3, 39 + k / 3, Stand);
        sim.Run(1);
        Assert.Equal(24, Frenzy(sim, a));
        Assert.Equal(24, Frenzy(sim, b));
        Assert.True(sim.Combat.FrenzyOf(sim.Units.IndexOf(a)) <= sim.Economy.SwarmRule(0).Most);
    }

    [Fact]
    public void OnlyTheOwnersFightersCloseByAndFitToFightCount()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(0, "skitterling", 40, 40, Stand);
        sim.SpawnUnit(0, "skitterling", 44, 40, Stand); // 4 columns off: too far
        sim.SpawnUnit(0, "worker", 41, 40, Stand); // a worker does not swarm
        sim.SpawnUnit(2, "skitterling", 40, 41, Stand); // another player's
        sim.Run(1);
        Assert.Equal(0, Frenzy(sim, a));

        int kin = sim.SpawnUnit(0, "skitterling", 43, 40, Stand); // 3 columns: counts
        sim.Run(1);
        Assert.Equal(8, Frenzy(sim, a));
        // A broken one running away does not count.
        sim.Units.Rout[sim.Units.IndexOf(kin)] = 10 * Tps;
        sim.Run(1);
        Assert.Equal(0, Frenzy(sim, a));
    }

    [Fact]
    public void WithoutTheTechNobodySwarms()
    {
        var sim = Flat(learn: false);
        int a = sim.SpawnUnit(0, "skitterling", 40, 40, Stand);
        sim.SpawnUnit(0, "skitterling", 41, 40, Stand);
        sim.SpawnUnit(0, "skitterling", 40, 41, Stand);
        sim.Run(1);
        Assert.Equal(0, Frenzy(sim, a));
    }

    [Fact]
    public void AFrenziedUnitStrikesHarder()
    {
        var sim = Flat();
        var def = sim.Content.Unit("skitterling");
        int a = sim.SpawnUnit(0, "skitterling", 40, 40, Stand);
        for (int k = 0; k < 5; k++) sim.SpawnUnit(0, "skitterling", 41 + k % 2, 39 + k / 2, Stand);
        sim.Run(1);
        int i = sim.Units.IndexOf(a);
        Assert.Equal(24, sim.Combat.FrenzyOf(i));
        Assert.Equal(def.Damage * 124 / 100, sim.Combat.AttackOf(i, def));
    }

    /// <summary>Hit points six skitterlings take off a Dwarf ironshield in a few seconds, with Swarm frenzy or without.</summary>
    private static (int Dealt, long Frenzied) Mob(bool learn)
    {
        var sim = Flat(learn);
        int giant = sim.SpawnUnit(1, "ironshield", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { giant }, UnitStance.Hold));
        var mob = new int[6];
        for (int k = 0; k < mob.Length; k++) mob[k] = sim.SpawnUnit(0, "skitterling", 38 + k % 2 * 4, 38 + k / 2 * 2, Stand);
        sim.Schedule(0, new AttackCommand(0, mob, giant));
        int hp = sim.Units.Hp[sim.Units.IndexOf(giant)];
        sim.Run(3 * Tps);
        int g = sim.Units.IndexOf(giant);
        return (g < 0 ? hp : hp - sim.Units.Hp[g], sim.Combat.FrenziedBlows);
    }

    [Fact]
    public void ASwarmTearsIntoAnEnemyFaster()
    {
        var (plain, none) = Mob(learn: false);
        var (frenzied, blows) = Mob(learn: true);
        Assert.Equal(0, none);
        Assert.True(blows > 0);
        Assert.True(frenzied > plain, $"frenzied {frenzied}, plain {plain}");
    }

    [Fact]
    public void TheSwarmNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"percent\": 8, \"most\": 24, \"radius\": 3", "\"percent\": 8, \"most\": 5");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'deep_swarm', effect 1: \"most\" is 5, less than \"percent\" (8)", e.Message);
        Assert.Contains("tech 'deep_swarm', effect 1: needs \"radius\"", e.Message);
    }
}
