using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Lone blade (see "Lone blade" in docs/rules.md): once researched, a unit of theirs with no other unit of
/// theirs within 5 columns strikes 30% harder (<see cref="TechEffectType.LoneBlade"/>, <c>CombatSystem.LoneBlade.cs</c>).
/// </summary>
public class LoneBladeTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Kage = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Kage, "kage");
        if (learn) sim.Economy.Grant(Kage, sim.Content.Tech("kage_lone_blade"));
        return sim;
    }

    [Fact]
    public void LoneBladeIsAKageTechAfterStrikeFromTheShadows()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("kage_lone_blade");
        Assert.Equal("Lone blade", tech.Name);
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "kage_shadow_strike");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.LoneBlade, e.Type);
        Assert.Equal(5, e.Radius);
        Assert.Equal(30, e.Percent);
        Assert.Contains("kage_lone_blade", AiPlayer.TechOrder);
        Assert.Contains("kage_lone_blade", AiPlayer.HardTechOrder);
    }

    [Fact]
    public void OnlyAUnitWithNoneOfItsOwnNearStrikesAlone()
    {
        var sim = Flat();
        int alone = sim.SpawnUnit(Kage, "kunoichi", 20, 20, Stand);
        int pairA = sim.SpawnUnit(Kage, "kunoichi", 50, 50, Stand);
        int pairB = sim.SpawnUnit(Kage, "shinobi", 53, 50, Stand); // 3 columns off: together
        int far = sim.SpawnUnit(Kage, "kunoichi", 80, 20, Stand);
        int foe = sim.SpawnUnit(Foes, "spearman", 82, 20, Stand); // an enemy near is no company
        int engine = sim.SpawnUnit(Kage, "catapult", 20, 80, Stand);
        int foeAlone = sim.SpawnUnit(Foes, "spearman", 80, 80, Stand);
        sim.Step();
        int I(int id) => sim.Units.IndexOf(id);
        Assert.Equal(30, sim.Combat.LoneBladeOf(I(alone)));
        Assert.Equal(0, sim.Combat.LoneBladeOf(I(pairA)));
        Assert.Equal(0, sim.Combat.LoneBladeOf(I(pairB)));
        Assert.Equal(30, sim.Combat.LoneBladeOf(I(far)));
        Assert.True(sim.Combat.StrikingAlone(I(far)));
        Assert.Equal(0, sim.Combat.LoneBladeOf(I(engine))); // a machine gains nothing
        Assert.Equal(0, sim.Combat.LoneBladeOf(I(foe))); // the foe has no such tech
        Assert.Equal(0, sim.Combat.LoneBladeOf(I(foeAlone)));
        Assert.Equal(0, sim.Combat.LoneBladeOf(-1));
    }

    [Fact]
    public void AFriendWalkingOffLeavesItAlone()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Kage, "kunoichi", 40, 40, Stand);
        int b = sim.SpawnUnit(Kage, "kunoichi", 42, 40, Stand);
        sim.Step();
        Assert.Equal(0, sim.Combat.LoneBladeOf(sim.Units.IndexOf(a)));
        sim.Schedule(sim.Tick, new MoveCommand(Kage, new[] { b }, 70, 40));
        for (int t = 0; t < 20 * Tps && sim.Combat.LoneBladeOf(sim.Units.IndexOf(a)) == 0; t++) sim.Step();
        Assert.Equal(30, sim.Combat.LoneBladeOf(sim.Units.IndexOf(a)));
        int bi = sim.Units.IndexOf(b);
        Assert.True(sim.Units.X[bi].FloorToInt() - 40 > 5);
    }

    /// <summary>
    /// A kunoichi of the given player attacks an enemy spearman holding its ground, with a friend standing by or not.
    /// Returns the hit points the first hit that lands takes off and the blows counted for Lone blade.
    /// </summary>
    private static (int Damage, long Blows) FirstHit(bool learn, bool friend = false, int attacker = Kage)
    {
        var sim = Flat(learn);
        if (attacker != Kage) sim.SetFaction(attacker, "kage");
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int rat = sim.SpawnUnit(attacker, "kunoichi", 40, 38, Stand);
        if (friend)
        {
            int f = sim.SpawnUnit(attacker, "worker", 42, 36, Stand);
            sim.Schedule(0, new StanceCommand(attacker, new[] { f }, UnitStance.Hold));
        }
        sim.Step();
        sim.Schedule(sim.Tick, new AttackCommand(attacker, new[] { rat }, victim));
        int full = sim.Units.Hp[sim.Units.IndexOf(victim)];
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            int v = sim.Units.IndexOf(victim);
            if (v < 0 || sim.Units.Hp[v] < full) return (v < 0 ? full : full - sim.Units.Hp[v], sim.Combat.LoneBlows);
        }
        Assert.Fail("the kunoichi never landed a hit");
        return default;
    }

    [Fact]
    public void ABlowStruckAloneLandsHarder()
    {
        var (plain, none) = FirstHit(learn: false);
        var (lone, blows) = FirstHit(learn: true);
        Assert.Equal(0, none);
        Assert.Equal(1, blows);
        Assert.True(plain > 1);
        Assert.True(lone > plain, $"alone {lone}, plain {plain}");
        Assert.True(lone <= plain * 130 / 100 + 1);
    }

    [Fact]
    public void ABlowStruckBesideAFriendIsAsEver()
    {
        var (plain, _) = FirstHit(learn: false, friend: true);
        var (learnt, blows) = FirstHit(learn: true, friend: true);
        Assert.Equal(0, blows);
        Assert.Equal(plain, learnt);
    }

    [Fact]
    public void AnotherPlayersBlowsGainNothing()
    {
        var (plain, _) = FirstHit(learn: false);
        var (other, blows) = FirstHit(learn: true, attacker: 2);
        Assert.Equal(0, blows);
        Assert.Equal(plain, other);
    }

    [Fact]
    public void TheLoneBladeNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"lone_blade\", \"radius\": 5", "\"type\": \"lone_blade\", \"radius\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'kage_lone_blade', effect 1:", e.Message);
    }
}
