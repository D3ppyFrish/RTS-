using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Combined arms (see "Combined arms" in docs/rules.md): once researched, a fighting unit of theirs with
/// units of theirs of at least 2 other fighting roles within 6 columns strikes 20% harder
/// (<see cref="TechEffectType.CombinedArms"/>, <c>CombatSystem.CombinedArms.cs</c>).
/// </summary>
public class CombinedArmsTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Settlers, "settlers");
        if (learn) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_combined_arms"));
        return sim;
    }

    [Fact]
    public void CombinedArmsIsASettlersTechAfterDrilledRanks()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("settler_combined_arms");
        Assert.Equal("Combined arms", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "settler_drill");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.CombinedArms, e.Type);
        Assert.Equal(2, e.Amount);
        Assert.Equal(6, e.Radius);
        Assert.Equal(20, e.Percent);
        Assert.Contains("settler_combined_arms", AiPlayer.TechOrder);
        Assert.Contains("settler_combined_arms", AiPlayer.HardTechOrder);
    }

    [Fact]
    public void OnlyAUnitWithTwoOtherKindsBesideItFightsInCombinedArms()
    {
        var sim = Flat();
        // A mixed band: spearman, archer and rider together. Each has the two other kinds beside it.
        int spear = sim.SpawnUnit(Settlers, "spearman", 20, 20, Stand);
        int bow = sim.SpawnUnit(Settlers, "archer", 22, 20, Stand);
        int horse = sim.SpawnUnit(Settlers, "rider", 20, 23, Stand);
        // Spearmen with only archers: one other kind is not enough.
        int pikeA = sim.SpawnUnit(Settlers, "spearman", 60, 20, Stand);
        int pikeB = sim.SpawnUnit(Settlers, "spearman", 61, 20, Stand);
        int pikeBow = sim.SpawnUnit(Settlers, "archer", 62, 21, Stand);
        // A spearman with an archer near and a worker: workers are not an arm of the army.
        int lone = sim.SpawnUnit(Settlers, "spearman", 20, 60, Stand);
        sim.SpawnUnit(Settlers, "archer", 22, 60, Stand);
        int worker = sim.SpawnUnit(Settlers, "worker", 20, 62, Stand);
        // A catapult counts as company for the archer and mage beside it, but gains nothing itself.
        int engine = sim.SpawnUnit(Settlers, "catapult", 60, 60, Stand);
        int mage = sim.SpawnUnit(Settlers, "mage", 62, 60, Stand);
        int bow2 = sim.SpawnUnit(Settlers, "archer", 60, 62, Stand);
        // A rider too far from a mixed band to count.
        int far = sim.SpawnUnit(Settlers, "rider", 30, 20, Stand);
        // The foe has no such tech, mixed or not.
        int fa = sim.SpawnUnit(Foes, "spearman", 80, 80, Stand);
        sim.SpawnUnit(Foes, "archer", 81, 80, Stand);
        sim.SpawnUnit(Foes, "rider", 80, 82, Stand);
        sim.Step();
        int I(int id) => sim.Units.IndexOf(id);
        Assert.Equal(20, sim.Combat.CombinedArmsOf(I(spear)));
        Assert.Equal(20, sim.Combat.CombinedArmsOf(I(bow)));
        Assert.Equal(20, sim.Combat.CombinedArmsOf(I(horse)));
        Assert.True(sim.Combat.InCombinedArms(I(horse)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(pikeA)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(pikeB)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(pikeBow)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(lone)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(worker)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(engine))); // a machine gains nothing
        Assert.Equal(20, sim.Combat.CombinedArmsOf(I(mage)));
        Assert.Equal(20, sim.Combat.CombinedArmsOf(I(bow2)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(far)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(I(fa)));
        Assert.Equal(0, sim.Combat.CombinedArmsOf(-1));
    }

    [Fact]
    public void NothingWithoutTheTech()
    {
        var sim = Flat(learn: false);
        int spear = sim.SpawnUnit(Settlers, "spearman", 20, 20, Stand);
        sim.SpawnUnit(Settlers, "archer", 22, 20, Stand);
        sim.SpawnUnit(Settlers, "rider", 20, 23, Stand);
        sim.Step();
        Assert.Equal(0, sim.Combat.CombinedArmsOf(sim.Units.IndexOf(spear)));
    }

    [Fact]
    public void AKindRidingOffBreaksTheCombination()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(Settlers, "spearman", 40, 40, Stand);
        sim.SpawnUnit(Settlers, "archer", 42, 40, Stand);
        int horse = sim.SpawnUnit(Settlers, "rider", 40, 42, Stand);
        sim.Step();
        Assert.Equal(20, sim.Combat.CombinedArmsOf(sim.Units.IndexOf(spear)));
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { horse }, 80, 40));
        for (int t = 0; t < 20 * Tps && sim.Combat.CombinedArmsOf(sim.Units.IndexOf(spear)) > 0; t++) sim.Step();
        Assert.Equal(0, sim.Combat.CombinedArmsOf(sim.Units.IndexOf(spear)));
    }

    /// <summary>
    /// A spearman of the given player attacks an enemy spearman holding its ground, with a knight and a rider of its side
    /// standing by (holding) or not. Returns the hit points the first hit that lands takes off and the blows counted.
    /// </summary>
    private static (int Damage, long Blows) FirstHit(bool learn, bool mixed = true, int attacker = Settlers)
    {
        var sim = Flat(learn);
        if (attacker != Settlers) sim.SetFaction(attacker, "settlers");
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int striker = sim.SpawnUnit(attacker, "spearman", 40, 38, Stand);
        if (mixed)
        {
            // Far enough from the foe that they do not strike it first, near enough to the striker to count.
            int a = sim.SpawnUnit(attacker, "knight", 37, 35, Stand);
            int r = sim.SpawnUnit(attacker, "rider", 43, 35, Stand);
            sim.Schedule(0, new StanceCommand(attacker, new[] { a, r }, UnitStance.Hold));
        }
        sim.Schedule(0, new StanceCommand(attacker, new[] { striker }, UnitStance.Hold));
        for (int t = 0; t < Tps; t++) sim.Step(); // the tech takes hold and the units look round them
        sim.Schedule(sim.Tick, new AttackCommand(attacker, new[] { striker }, victim));
        int full = sim.Units.Hp[sim.Units.IndexOf(victim)];
        for (int t = 0; t < 10 * Tps; t++)
        {
            sim.Step();
            int v = sim.Units.IndexOf(victim);
            if (v < 0 || sim.Units.Hp[v] < full) return (v < 0 ? full : full - sim.Units.Hp[v], sim.Combat.CombinedBlows);
        }
        Assert.Fail("the spearman never landed a hit");
        return default;
    }

    [Fact]
    public void ABlowStruckInAMixedArmyLandsHarder()
    {
        var (plain, none) = FirstHit(learn: false);
        var (arms, blows) = FirstHit(learn: true);
        Assert.Equal(0, none);
        Assert.Equal(1, blows);
        Assert.True(plain > 1);
        Assert.True(arms > plain, $"combined {arms}, plain {plain}");
        Assert.True(arms <= plain * 120 / 100 + 1);
    }

    [Fact]
    public void ABlowStruckAloneIsAsEver()
    {
        var (plain, _) = FirstHit(learn: false, mixed: false);
        var (learnt, blows) = FirstHit(learn: true, mixed: false);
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
    public void TheCombinedArmsNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"combined_arms\", \"amount\": 2", "\"type\": \"combined_arms\", \"amount\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'settler_combined_arms', effect 1:", e.Message);
    }
}
