using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Staggering blows (see "The Dwarves" in docs/rules.md): once researched, an ironshield's blow that lands
/// on an enemy staggers it for 1.5 seconds, neither walking nor striking, and it cannot be staggered again for 6 seconds
/// from the blow (<see cref="TechEffectType.Stagger"/>, <c>CombatSystem.Stagger.cs</c>).
/// </summary>
public class StaggerTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Dwarves = 1;
    private const int StaggerTicks = 3 * Tps / 2, Every = 6 * Tps;

    private static Simulation Flat(bool tech, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (tech) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_stagger"));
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

    /// <summary>An ironshield beside a tough enemy of the given type, ordered to attack it; the enemy holds its ground.</summary>
    private static (int Hammer, int Foe) Fight(Simulation sim, string foe = "archer")
    {
        int hammer = sim.SpawnUnit(Dwarves, "ironshield", 40, 40);
        int enemy = sim.SpawnUnit(Settlers, foe, 41, 40);
        int t = Index(sim, enemy);
        sim.Units.Hp[t] = 100000; // lives through the blows
        sim.Units.Stance[t] = UnitStance.Hold;
        sim.Schedule(0, new AttackCommand(Dwarves, new[] { hammer }, enemy));
        return (hammer, enemy);
    }

    [Fact]
    public void StaggeringBlowsAreTheDwarvesAndCarriedByIronshields()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("dwarf_stagger");
        Assert.Equal("dwarves", tech.Faction!.Id);
        Assert.Contains(db.Tech("dwarf_grudges"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Stagger, e.Type);
        Assert.Equal((StaggerTicks, Every), (e.Ticks, e.Wait));
        Assert.Equal("ironshield", e.Unit!.Id);
        Assert.Contains("dwarf_stagger", AiPlayer.TechOrder);
        Assert.Contains("dwarf_stagger", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        var ironshield = sim.Content.Unit("ironshield");
        Assert.Equal((0, 0), sim.Economy.StaggerOf(Dwarves, ironshield));
        sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_stagger"));
        Assert.Equal((StaggerTicks, Every), sim.Economy.StaggerOf(Dwarves, ironshield));
        Assert.Equal((0, 0), sim.Economy.StaggerOf(Dwarves, sim.Content.Unit("crossbowman"))); // only the ironshields' blows
    }

    /// <summary>Without the tech a hammer blow staggers nobody; with it, the blow that lands roots the struck and stops its strikes.</summary>
    [Fact]
    public void AHammerBlowStaggersOnlyWithTheTech()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat(tech);
            var (hammer, foe) = Fight(sim);
            RunUntil(sim, () => sim.Units.Hp[Index(sim, foe)] < 100000, 15 * Tps, "the ironshield's first blow lands");
            int t = Index(sim, foe);
            Assert.Equal(tech, sim.Combat.IsStaggered(t));
            Assert.Equal(tech, sim.Combat.Staggers == 1);
            Assert.Equal(tech, sim.Combat.Rooted(t));
            if (tech)
            {
                Assert.True(sim.Units.Cooldown[t] >= sim.Units.Staggered[t] - 1, "a staggered unit cannot strike");
                Assert.True(sim.Units.StaggerFree[t] > sim.Units.Staggered[t]);
            }
            Assert.False(sim.Combat.IsStaggered(Index(sim, hammer)));
        }
    }

    /// <summary>The stagger wears off after its time, and the struck walks and strikes again.</summary>
    [Fact]
    public void TheStaggerWearsOff()
    {
        var sim = Flat(tech: true);
        var (_, foe) = Fight(sim);
        RunUntil(sim, () => sim.Combat.Staggers > 0, 15 * Tps, "the first stagger");
        RunUntil(sim, () => !sim.Combat.IsStaggered(Index(sim, foe)), StaggerTicks + 1, "the stagger wears off");
        int t = Index(sim, foe);
        Assert.False(sim.Combat.Rooted(t));
        Assert.True(sim.Units.StaggerFree[t] > 0, "it still shakes off the last blow");
    }

    /// <summary>One hammer cannot pin one foe: blows every 1.2 seconds stagger it only once every 6 seconds.</summary>
    [Fact]
    public void AStaggeredUnitCannotBeStaggeredAgainAtOnce()
    {
        var sim = Flat(tech: true);
        Fight(sim);
        RunUntil(sim, () => sim.Combat.Staggers > 0, 15 * Tps, "the first stagger");
        sim.Run(Every - 1);
        Assert.Equal(1, sim.Combat.Staggers);
        sim.Run(6 * Tps);
        Assert.Equal(2, sim.Combat.Staggers);
    }

    /// <summary>Heroes and machines are not staggered.</summary>
    [Theory]
    [InlineData("catapult")]
    [InlineData("marshal")]
    public void HeroesAndMachinesAreNotStaggered(string foe)
    {
        var sim = Flat(tech: true);
        var (_, enemy) = Fight(sim, foe);
        RunUntil(sim, () => sim.Units.Hp[Index(sim, enemy)] < 100000, 15 * Tps, "the ironshield's first blow lands");
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.Staggers);
        Assert.False(sim.Combat.IsStaggered(Index(sim, enemy)));
    }

    /// <summary>The stagger is part of the state: two runs with the same stagger hash the same, a run without differs.</summary>
    [Fact]
    public void TheStaggerIsInTheHash()
    {
        Simulation Run(bool stagger)
        {
            var sim = Flat(tech: true);
            int worker = sim.SpawnUnit(Settlers, "worker", 60, 40);
            sim.Run(2);
            if (stagger) { sim.Units.Staggered[Index(sim, worker)] = StaggerTicks; sim.Units.StaggerFree[Index(sim, worker)] = Every; }
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
