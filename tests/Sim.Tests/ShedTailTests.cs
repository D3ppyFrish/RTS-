using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Reptilians' Shed tail (see "Shed tail" in docs/rules.md): once researched, a blow or shot that would kill one of
/// the brood takes only its tail, the unit darts off faster for a few seconds, and its tail grows back a minute later
/// (<see cref="TechEffectType.ShedTail"/>, <c>CombatSystem.ShedTail.cs</c>).
/// </summary>
public class ShedTailTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Brood = 0;

    private static Simulation Flat(bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Brood, "reptilians");
        if (learn) sim.Economy.Grant(Brood, sim.Content.Tech("reptile_shed_tail"));
        return sim;
    }

    [Fact]
    public void ShedTailIsAReptilianTechAfterLurkersStrike()
    {
        var tech = ContentDb.Default.Tech("reptile_shed_tail");
        Assert.Equal("Shed tail", tech.Name);
        Assert.Equal("reptilians", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "reptile_lurkers");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.ShedTail, e.Type);
        Assert.Equal(4 * Tps, e.Ticks);
        Assert.Equal(60 * Tps, e.Wait);
        Assert.Equal(150, e.Percent);
    }

    /// <summary>A scale guard down to its last few hit points, holding its ground, with an enemy spearman sent at it.</summary>
    private static (Simulation Sim, int Guard, int Spear) Fight(bool learn, string unit = "scale_guard")
    {
        var sim = Flat(learn);
        int guardId = sim.SpawnUnit(Brood, unit, 30, 30, Stand);
        int spearId = sim.SpawnUnit(1, "spearman", 33, 30, Stand);
        sim.Schedule(0, new StanceCommand(Brood, new[] { guardId }, UnitStance.Hold));
        sim.Step();
        int g = sim.Units.IndexOf(guardId), s = sim.Units.IndexOf(spearId);
        sim.Units.Hp[g] = 2; // one blow kills it
        sim.Units.Morale[g] = 1000;
        sim.Units.Morale[s] = 1000;
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { spearId }, guardId));
        return (sim, guardId, spearId);
    }

    /// <summary>Runs the fight until the guard has been struck (a tail shed or the guard dead), at most the given seconds.</summary>
    private static void UntilStruck(Simulation sim, int guardId, int seconds)
    {
        for (int t = 0; t < seconds * Tps; t++)
        {
            sim.Step();
            if (sim.Combat.TailsShed > 0 || sim.Units.IndexOf(guardId) < 0) return;
        }
    }

    [Fact]
    public void AKillingBlowTakesOnlyTheTail()
    {
        var (sim, guardId, _) = Fight(learn: true);
        int g0 = sim.Units.IndexOf(guardId);
        Assert.True(sim.Combat.CanShedTail(g0));
        UntilStruck(sim, guardId, 10);
        Assert.Equal(1, sim.Combat.TailsShed);
        int g = sim.Units.IndexOf(guardId);
        Assert.True(g >= 0, "the guard lives");
        Assert.True(sim.Units.Hp[g] > 0);
        Assert.True(sim.Units.Dashing[g] > 0);
        Assert.Equal(150, sim.Combat.DashOf(g));
        Assert.True(sim.Units.TailWait[g] > 0);
        Assert.False(sim.Combat.CanShedTail(g));

        // The next killing blow, with no tail to give, kills it.
        sim.Run(10 * Tps);
        Assert.True(sim.Units.IndexOf(guardId) < 0, "the second blow kills");
        Assert.Equal(1, sim.Combat.TailsShed);
    }

    [Fact]
    public void WithoutTheTechTheBlowKills()
    {
        var (sim, guardId, _) = Fight(learn: false);
        Assert.False(sim.Combat.CanShedTail(sim.Units.IndexOf(guardId)));
        UntilStruck(sim, guardId, 10);
        Assert.True(sim.Units.IndexOf(guardId) < 0);
        Assert.Equal(0, sim.Combat.TailsShed);
    }

    [Fact]
    public void OnlyTheBroodShedsTails()
    {
        // A worker is everyone's, not one of the brood: it has no tail to shed.
        var (sim, workerId, _) = Fight(learn: true, unit: "worker");
        Assert.False(sim.Combat.CanShedTail(sim.Units.IndexOf(workerId)));
        UntilStruck(sim, workerId, 10);
        Assert.True(sim.Units.IndexOf(workerId) < 0);
        Assert.Equal(0, sim.Combat.TailsShed);
    }

    [Fact]
    public void TheTailGrowsBackAndTheDashRunsOut()
    {
        var (sim, guardId, spearId) = Fight(learn: true);
        UntilStruck(sim, guardId, 10);
        Assert.Equal(1, sim.Combat.TailsShed);
        // Take the spearman away so the guard lives to grow its tail again.
        sim.Units.Hp[sim.Units.IndexOf(spearId)] = 0;
        sim.Units.X[sim.Units.IndexOf(spearId)] = Fix64.FromInt(120);
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { spearId }, 120, 60, Stand));
        sim.Run(5 * Tps);
        int g = sim.Units.IndexOf(guardId);
        Assert.True(g >= 0);
        Assert.Equal(0, sim.Units.Dashing[g]);
        Assert.Equal(0, sim.Combat.DashOf(g));
        Assert.False(sim.Combat.CanShedTail(g));
        sim.Run(56 * Tps);
        g = sim.Units.IndexOf(guardId);
        Assert.Equal(0, sim.Units.TailWait[g]);
        Assert.True(sim.Combat.CanShedTail(g));
    }

    /// <summary>How far a scale guard walks in two seconds, dashing or not.</summary>
    private static Fix64 Walk(bool dashing)
    {
        var sim = Flat();
        int id = sim.SpawnUnit(Brood, "scale_guard", 10, 30, Stand);
        sim.Step();
        int i = sim.Units.IndexOf(id);
        var x0 = sim.Units.X[i];
        if (dashing) sim.Units.Dashing[i] = 10 * Tps;
        sim.Schedule(sim.Tick, new MoveCommand(Brood, new[] { id }, 100, 30, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)] - x0;
    }

    [Fact]
    public void ADashingUnitRunsFaster()
    {
        var plain = Walk(dashing: false);
        var dash = Walk(dashing: true);
        Assert.True(plain > Fix64.Zero);
        Assert.True(dash > plain * 13 / 10, $"dash {dash}, plain {plain}");
    }

    [Fact]
    public void TheShedTailNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"shed_tail\", \"seconds\": 4, \"pace\": 150, \"every\": 60", "\"type\": \"shed_tail\", \"seconds\": 4, \"pace\": 150, \"every\": 2");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'reptile_shed_tail', effect 1:", e.Message);
    }
}
