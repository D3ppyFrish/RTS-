using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Orcs' Bloodlust (see "Bloodlust" in docs/rules.md): once researched, a unit of theirs that kills an enemy unit
/// moves 30% faster for 8 seconds (<see cref="TechEffectType.Bloodlust"/>, <c>CombatSystem.Bloodlust.cs</c>).
/// </summary>
public class BloodlustTests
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
        if (learn) sim.Economy.Grant(Orcs, sim.Content.Tech("orc_bloodlust"));
        return sim;
    }

    [Fact]
    public void BloodlustIsAnOrcsTechAfterRunThemDown()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("orc_bloodlust");
        Assert.Equal("Bloodlust", tech.Name);
        Assert.Equal("orcs", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "orc_run_down");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Bloodlust, e.Type);
        Assert.Equal(30, e.Percent);
        Assert.Equal(8 * Tps, e.Ticks);
        Assert.Contains("orc_bloodlust", AiPlayer.TechOrder);
        Assert.Contains("orc_bloodlust", AiPlayer.HardTechOrder);
    }

    /// <summary>
    /// A unit of the given type and owner cuts down a nearly dead enemy spearman that holds its ground at (40, 40).
    /// Returns the simulation the moment the victim has died, and the killer's id.
    /// </summary>
    private static (Simulation Sim, int Killer) Kill(bool learn, string unit = "spearman", int owner = Orcs)
    {
        var sim = Flat(learn);
        if (owner != Orcs) sim.SetFaction(owner, "orcs");
        int victim = sim.SpawnUnit(Foes, "spearman", 40, 40, Stand);
        sim.Schedule(0, new StanceCommand(Foes, new[] { victim }, UnitStance.Hold));
        int killer = sim.SpawnUnit(owner, unit, 40, unit == "catapult" ? 32 : 38, Stand);
        sim.Step();
        sim.Units.Hp[sim.Units.IndexOf(victim)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(owner, new[] { killer }, victim));
        for (int t = 0; t < 20 * Tps && sim.Units.IndexOf(victim) >= 0; t++) sim.Step();
        Assert.True(sim.Units.IndexOf(victim) < 0, "the victim did not die");
        return (sim, killer);
    }

    [Fact]
    public void AKillerFliesIntoABloodlust()
    {
        var (sim, killer) = Kill(learn: true);
        int k = sim.Units.IndexOf(killer);
        Assert.Equal(30, sim.Combat.BloodlustOf(k));
        Assert.InRange(sim.Combat.BloodlustLeft(k), 8 * Tps - 2, 8 * Tps);
        Assert.Equal(1, sim.Combat.Bloodlusts);
        Assert.Equal(0, sim.Combat.BloodlustOf(-1));
    }

    /// <summary>The killer walks east for 2 seconds just after its kill; returns how far it got.</summary>
    private static int Run(bool learn)
    {
        var (sim, killer) = Kill(learn);
        int x0 = sim.Units.X[sim.Units.IndexOf(killer)].RoundToInt();
        sim.Schedule(sim.Tick, new MoveCommand(Orcs, new[] { killer }, 90, 38, Stand));
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        return sim.Units.X[sim.Units.IndexOf(killer)].RoundToInt() - x0;
    }

    [Fact]
    public void ABloodlustedUnitRunsFaster()
    {
        int plain = Run(learn: false);
        int lusting = Run(learn: true);
        Assert.True(plain > 0);
        Assert.True(lusting * 100 >= plain * 120, $"lusting {lusting}, plain {plain}");
    }

    [Fact]
    public void TheBloodlustCoolsAfterEightSeconds()
    {
        var (sim, killer) = Kill(learn: true);
        for (int t = 0; t < 8 * Tps; t++) sim.Step();
        int k = sim.Units.IndexOf(killer);
        Assert.Equal(0, sim.Combat.BloodlustOf(k));
        Assert.Equal(0, sim.Units.LustPace[k]);
    }

    [Fact]
    public void WithoutTheTechOrForAnotherPlayerNobodyLusts()
    {
        var (none, killer) = Kill(learn: false);
        Assert.Equal(0, none.Combat.BloodlustOf(none.Units.IndexOf(killer)));
        Assert.Equal(0, none.Combat.Bloodlusts);

        var (other, otherKiller) = Kill(learn: true, owner: 2); // player 2 lacks it
        Assert.Equal(0, other.Combat.BloodlustOf(other.Units.IndexOf(otherKiller)));
        Assert.Equal(0, other.Combat.Bloodlusts);
    }

    [Fact]
    public void AMachineFeelsNoBloodlust()
    {
        var (sim, killer) = Kill(learn: true, unit: "catapult");
        Assert.Equal(0, sim.Combat.BloodlustOf(sim.Units.IndexOf(killer)));
        Assert.Equal(0, sim.Combat.Bloodlusts);
    }

    [Fact]
    public void TheBloodlustNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"bloodlust\", \"percent\": 30", "\"type\": \"bloodlust\", \"percent\": 0");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'orc_bloodlust', effect 1:", e.Message);
    }
}
