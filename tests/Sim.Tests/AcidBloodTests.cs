using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Acid blood (see "Acid blood" in docs/rules.md): once researched, a fighting unit of theirs that dies in
/// a fight bursts, splashing every enemy within 2 columns with acid, so every hit on them deals 25% more for 8 seconds
/// (<see cref="TechEffectType.AcidBlood"/>, <c>CombatSystem.AcidBlood.cs</c>).
/// </summary>
public class AcidBloodTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Hive = 0;
    private const int Foes = 1;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Hive, "deepfolk");
        if (learn) sim.Economy.Grant(Hive, sim.Content.Tech("deep_acid_blood"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void AcidBloodIsADeepfolkTechAfterCorrosiveSpit()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("deep_acid_blood");
        Assert.Equal("Acid blood", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "deep_acid");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.AcidBlood, e.Type);
        Assert.Equal(2, e.Radius);
        Assert.Equal(25, e.Percent);
        Assert.Equal(8 * Tps, e.Ticks);
    }

    /// <summary>
    /// A nearly dead unit of the hive's of the given type, holding its ground at (40, 40), is cut down by an enemy
    /// spearman at (40, 38); another enemy stands by at (41, 41), one further off at (46, 40), and one of the hive's own
    /// beside it at (39, 40). Returns the simulation the moment the victim has died, and the ids of the killer, the enemy
    /// close by, the enemy far off and the hive's own.
    /// </summary>
    private static (Simulation Sim, int Killer, int Close, int Far, int Kin) Fall(bool learn, string unit, int owner = Hive, bool withKin = true)
    {
        var sim = Flat(learn);
        int victim = sim.SpawnUnit(owner, unit, 40, 40, Stand);
        int kin = withKin ? sim.SpawnUnit(owner, "burrower", 39, 40, Stand) : -1;
        int killer = sim.SpawnUnit(Foes, "spearman", 40, 38, Stand);
        int close = sim.SpawnUnit(Foes, "worker", 41, 41, Stand);
        int far = sim.SpawnUnit(Foes, "worker", 46, 40, Stand);
        sim.Schedule(0, new StanceCommand(owner, withKin ? new[] { victim, kin } : new[] { victim }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(Foes, new[] { close, far }, UnitStance.Hold));
        sim.Step();
        sim.Units.Hp[Index(sim, victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Foes, new[] { killer }, victim));
        for (int t = 0; t < 10 * Tps && Index(sim, victim) >= 0; t++) sim.Step();
        Assert.True(Index(sim, victim) < 0, "the victim did not die");
        return (sim, killer, close, far, kin);
    }

    [Fact]
    public void AFallenSkitterlingSplashesTheEnemiesRoundIt()
    {
        var (sim, killer, close, far, kin) = Fall(learn: true, "skitterling");
        var u = sim.Units;
        foreach (int id in new[] { killer, close })
        {
            int i = Index(sim, id);
            Assert.True(sim.Combat.IsCorroded(i), "an enemy within 2 columns was not splashed");
            Assert.Equal(25, u.CorrodeMore[i]);
            Assert.InRange(u.Corroded[i], 8 * Tps - 2, 8 * Tps);
            Assert.Equal(125, sim.Combat.Corroding(i, 100)); // every hit on it deals a quarter more
        }
        Assert.False(sim.Combat.IsCorroded(Index(sim, far))); // 6 columns off
        Assert.False(sim.Combat.IsCorroded(Index(sim, kin))); // the hive's own are spared
        Assert.Equal(1, sim.Combat.AcidBursts);
        Assert.Equal(2, sim.Combat.AcidBloodSplashes);
    }

    [Fact]
    public void TheAcidWearsOffAfterEightSeconds()
    {
        // No other unit of the hive's near, so nothing else bursts on the killer in the meantime.
        var (sim, killer, _, _, _) = Fall(learn: true, "spitter", withKin: false);
        for (int t = 0; t < 8 * Tps; t++) sim.Step();
        Assert.False(sim.Combat.IsCorroded(Index(sim, killer)));
        Assert.Equal(0, sim.Units.CorrodeMore[Index(sim, killer)]);
    }

    [Fact]
    public void WithoutTheTechOrForAnotherPlayerNothingBursts()
    {
        var (none, killer, close, _, _) = Fall(learn: false, "skitterling");
        Assert.False(none.Combat.IsCorroded(Index(none, killer)));
        Assert.False(none.Combat.IsCorroded(Index(none, close)));
        Assert.Equal(0, none.Combat.AcidBursts);

        var (other, _, _, _, _) = Fall(learn: true, "skitterling", owner: 2); // player 2 lacks it
        Assert.Equal(0, other.Combat.AcidBursts);
    }

    [Fact]
    public void WorkersAndMachinesBurstWithNothing()
    {
        var (sim, killer, _, _, _) = Fall(learn: true, "worker");
        Assert.False(sim.Combat.IsCorroded(Index(sim, killer)));
        Assert.Equal(0, sim.Combat.AcidBursts);

        var s = Flat();
        int ram = s.SpawnUnit(Hive, "battering_ram", 40, 40, Stand);
        int burrower = s.SpawnUnit(Hive, "burrower", 44, 40, Stand);
        s.Step();
        Assert.Null(s.Combat.AcidBloodOf(Index(s, ram)));
        Assert.NotNull(s.Combat.AcidBloodOf(Index(s, burrower)));
        Assert.Null(s.Combat.AcidBloodOf(-1));
    }

    [Fact]
    public void AStrongerAcidAlreadyOnAnEnemyHolds()
    {
        var sim = Flat();
        int victim = sim.SpawnUnit(Hive, "skitterling", 40, 40, Stand);
        int killer = sim.SpawnUnit(Foes, "spearman", 40, 38, Stand);
        sim.Schedule(0, new StanceCommand(Hive, new[] { victim }, UnitStance.Hold));
        sim.Step();
        int k = Index(sim, killer);
        sim.Units.Corroded[k] = 20 * Tps;
        sim.Units.CorrodeMore[k] = 40;
        sim.Units.Hp[Index(sim, victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(Foes, new[] { killer }, victim));
        for (int t = 0; t < 10 * Tps && Index(sim, victim) >= 0; t++) sim.Step();
        Assert.True(Index(sim, victim) < 0);
        k = Index(sim, killer);
        Assert.Equal(40, sim.Units.CorrodeMore[k]); // the stronger holds
        Assert.True(sim.Units.Corroded[k] > 8 * Tps); // and its longer time is not cut short
        Assert.Equal(1, sim.Combat.AcidBursts);
    }

    [Fact]
    public void TheAcidBloodNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"acid_blood\", \"radius\": 2", "\"type\": \"acid_blood\", \"radius\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'deep_acid_blood', effect 1:", e.Message);
    }
}
