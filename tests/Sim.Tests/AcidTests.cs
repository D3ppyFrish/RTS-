using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Corrosive spit (see "The Deepfolk" in docs/rules.md): once researched, a spitter's shot that lands
/// splashes the unit struck with acid, and for 8 seconds every hit on it deals 25% more
/// (<see cref="TechEffectType.Acid"/>, <c>CombatSystem.Acid.cs</c>).
/// </summary>
public class AcidTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Deepfolk = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Deepfolk, "deepfolk");
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void CorrosiveSpitIsTheDeepfolksAndCarriedBySpitters()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("deep_acid");
        Assert.Equal("deepfolk", tech.Faction!.Id);
        Assert.Contains(db.Tech("deep_chitin"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Acid, e.Type);
        Assert.Equal((25, 8 * Tps), (e.Percent, e.Ticks));
        Assert.Equal("spitter", e.Unit!.Id);
        Assert.Contains("deep_acid", AiPlayer.TechOrder);
        Assert.Contains("deep_acid", AiPlayer.HardTechOrder);

        var sim = Flat();
        var spitter = sim.Content.Unit("spitter");
        Assert.Equal((0, 0), sim.Economy.AcidOf(Deepfolk, spitter));
        sim.Economy.Grant(Deepfolk, sim.Content.Tech("deep_acid"));
        Assert.Equal((25, 8 * Tps), sim.Economy.AcidOf(Deepfolk, spitter));
        Assert.Equal((0, 0), sim.Economy.AcidOf(Deepfolk, sim.Content.Unit("skitterling"))); // only the spitters' shots
    }

    /// <summary>Without the tech a spitter's shot carries no acid; with it, the shot that lands splashes the struck.</summary>
    [Fact]
    public void ASpittersShotCorrodesOnlyWithTheTech()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat();
            if (tech) sim.Economy.Grant(Deepfolk, sim.Content.Tech("deep_acid"));
            int spitter = sim.SpawnUnit(Deepfolk, "spitter", 40, 40);
            int spearman = sim.SpawnUnit(Settlers, "spearman", 46, 40);
            sim.Units.Hp[Index(sim, spearman)] = 10000; // lives through the shots
            sim.Units.Stance[Index(sim, spearman)] = UnitStance.Hold;
            sim.Schedule(0, new AttackCommand(Deepfolk, new[] { spitter }, spearman));
            RunUntil(sim, () => sim.Units.Hp[Index(sim, spearman)] < 10000, 15 * Tps, "the spitter's first shot lands");
            Assert.Equal(tech, sim.Combat.IsCorroded(Index(sim, spearman)));
            Assert.Equal(tech ? 25 : 0, sim.Units.CorrodeMore[Index(sim, spearman)]);
            Assert.Equal(tech, sim.Combat.Corrosions > 0);
            Assert.False(sim.Combat.IsCorroded(Index(sim, spitter)));
        }
    }

    /// <summary>Every hit on a corroded unit, from anyone, deals the acid's percent more: here an archer's shot.</summary>
    [Fact]
    public void HitsOnACorrodedUnitDealMore()
    {
        int Lost(bool corroded)
        {
            var sim = Flat();
            int archer = sim.SpawnUnit(Deepfolk, "archer", 40, 40); // anyone's shot: not a spitter's
            int spearman = sim.SpawnUnit(Settlers, "spearman", 46, 40);
            int t = Index(sim, spearman);
            sim.Units.Hp[t] = 10000;
            sim.Units.Stance[t] = UnitStance.Hold;
            if (corroded) { sim.Units.Corroded[t] = 60 * Tps; sim.Units.CorrodeMore[t] = 25; }
            sim.Schedule(0, new AttackCommand(Deepfolk, new[] { archer }, spearman));
            RunUntil(sim, () => sim.Units.Hp[Index(sim, spearman)] < 10000, 15 * Tps, "the archer's first shot lands");
            return 10000 - sim.Units.Hp[Index(sim, spearman)];
        }
        int plain = Lost(false), eaten = Lost(true);
        Assert.Equal(plain * 125 / 100, eaten);
        Assert.True(eaten > plain, $"corroded {eaten}, plain {plain}");
    }

    /// <summary>Acid wears off after its time; two do not add up (the stronger holds), and a fresh one starts the time again.</summary>
    [Fact]
    public void AcidWearsOffAndDoesNotAddUp()
    {
        var sim = Flat();
        int spearman = sim.SpawnUnit(Settlers, "spearman", 40, 40);
        int t = Index(sim, spearman);
        Assert.Equal(100, sim.Combat.Corroding(t, 100));
        sim.Units.Corroded[t] = 2 * Tps;
        sim.Units.CorrodeMore[t] = 25;
        Assert.Equal(125, sim.Combat.Corroding(t, 100));
        Assert.Equal(0, sim.Combat.Corroding(t, 0)); // nothing more on a hit that deals nothing
        sim.Run(2 * Tps - 1);
        Assert.True(sim.Combat.IsCorroded(Index(sim, spearman)));
        sim.Run(1);
        t = Index(sim, spearman);
        Assert.False(sim.Combat.IsCorroded(t));
        Assert.Equal(0, sim.Units.CorrodeMore[t]);
        Assert.Equal(100, sim.Combat.Corroding(t, 100));
    }

    /// <summary>The acid is part of the state: two runs with the same acid hash the same, a run without differs.</summary>
    [Fact]
    public void AcidIsInTheHash()
    {
        Simulation Run(bool acid)
        {
            var sim = Flat();
            int worker = sim.SpawnUnit(Settlers, "worker", 60, 40);
            sim.Run(2);
            if (acid) { sim.Units.Corroded[Index(sim, worker)] = 8 * Tps; sim.Units.CorrodeMore[Index(sim, worker)] = 25; }
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
