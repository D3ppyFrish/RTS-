using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Grasping roots (see "Grasping roots" in docs/rules.md): once researched, a druid's bolt that lands on an
/// enemy standing on dry ground roots it to the spot for 3 seconds (it cannot walk, but still strikes and shoots), and it
/// cannot be rooted again for 8 seconds from the hit (<see cref="TechEffectType.Entangle"/>, <c>CombatSystem.Roots.cs</c>).
/// </summary>
public class RootsTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Elves = 1;
    private const int HoldTicks = 3 * Tps, Every = 8 * Tps;

    private static Simulation Flat(bool tech, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Elves, "elves");
        if (tech) sim.Economy.Grant(Elves, sim.Content.Tech("elf_roots"));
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

    /// <summary>A druid five blocks from a tough enemy of the given type, ordered to shoot it; the enemy holds its ground.</summary>
    private static (int Druid, int Foe) Fight(Simulation sim, string foe = "spearman", int y = -1)
    {
        int druid = sim.SpawnUnit(Elves, "druid", 40, 40);
        int enemy = y < 0 ? sim.SpawnUnit(Settlers, foe, 45, 40) : sim.SpawnUnit(Settlers, foe, 45, 40, y);
        int t = Index(sim, enemy);
        sim.Units.Hp[t] = 100000; // lives through the bolts
        sim.Units.Stance[t] = UnitStance.Hold;
        sim.Schedule(0, new AttackCommand(Elves, new[] { druid }, enemy));
        return (druid, enemy);
    }

    private static bool Struck(Simulation sim, int foe) => sim.Units.Hp[Index(sim, foe)] < 100000;

    [Fact]
    public void GraspingRootsAreTheElvesAndSungByDruids()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_roots");
        Assert.Equal("elves", tech.Faction!.Id);
        Assert.Contains(db.Tech("elf_thornwood"), tech.Requires);
        Assert.Contains(db.Tech("basic_magic"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Entangle, e.Type);
        Assert.Equal((HoldTicks, Every), (e.Ticks, e.Wait));
        Assert.Equal("druid", e.Unit!.Id);
        Assert.Contains("elf_roots", AiPlayer.TechOrder);
        Assert.Contains("elf_roots", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        var druid = sim.Content.Unit("druid");
        Assert.Equal((0, 0), sim.Economy.EntangleOf(Elves, druid));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_roots"));
        Assert.Equal((HoldTicks, Every), sim.Economy.EntangleOf(Elves, druid));
        Assert.Equal((0, 0), sim.Economy.EntangleOf(Elves, sim.Content.Unit("elf_archer"))); // only the druids' bolts
        Assert.Equal((0, 0), sim.Economy.StaggerOf(Elves, druid)); // roots are not a stagger
    }

    /// <summary>Without the tech a druid's bolt roots nobody; with it, the bolt that lands holds the struck where it stands.</summary>
    [Fact]
    public void ADruidsBoltRootsOnlyWithTheTech()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat(tech);
            var (druid, foe) = Fight(sim);
            RunUntil(sim, () => Struck(sim, foe), 15 * Tps, "the druid's first bolt lands");
            int t = Index(sim, foe);
            Assert.Equal(tech, sim.Combat.IsEntangled(t));
            Assert.Equal(tech, sim.Combat.Entanglements == 1);
            Assert.Equal(tech, sim.Combat.Rooted(t));
            if (tech) Assert.True(sim.Units.EntangleFree[t] > sim.Units.Entangled[t]);
            Assert.False(sim.Combat.IsEntangled(Index(sim, druid)));
            Assert.False(sim.Combat.IsStaggered(t));
        }
    }

    /// <summary>A rooted unit told to walk off stays where it is until the roots let go, then goes.</summary>
    [Fact]
    public void ARootedUnitCannotWalkUntilTheRootsLetGo()
    {
        var sim = Flat(tech: true);
        var (_, foe) = Fight(sim);
        RunUntil(sim, () => sim.Combat.Entanglements > 0, 15 * Tps, "the first rooting");
        int t = Index(sim, foe);
        var (x, z) = (sim.Units.X[t], sim.Units.Z[t]);
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { foe }, 70, 40));
        sim.Run(Tps);
        t = Index(sim, foe);
        Assert.True(sim.Combat.IsEntangled(t));
        Assert.Equal((x, z), (sim.Units.X[t], sim.Units.Z[t]));
        RunUntil(sim, () => !sim.Combat.IsEntangled(Index(sim, foe)), HoldTicks, "the roots let go");
        sim.Run(2 * Tps);
        Assert.True(sim.Units.X[Index(sim, foe)] > x, "it walks off once the roots let go");
    }

    /// <summary>A rooted unit still strikes: a spearman held beside an elf keeps hitting it.</summary>
    [Fact]
    public void ARootedUnitStillStrikes()
    {
        var sim = Flat(tech: true);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 46, 40);
        int w = Index(sim, warden);
        sim.Units.Hp[w] = 100000;
        sim.Units.Stance[w] = UnitStance.Hold;
        var (_, foe) = Fight(sim);
        sim.Schedule(0, new AttackCommand(Settlers, new[] { foe }, warden));
        RunUntil(sim, () => sim.Combat.Entanglements > 0, 15 * Tps, "the first rooting");
        int hp = sim.Units.Hp[Index(sim, warden)];
        RunUntil(sim, () => sim.Units.Hp[Index(sim, warden)] < hp, HoldTicks - 1, "the rooted spearman strikes");
        Assert.True(sim.Combat.IsEntangled(Index(sim, foe)));
    }

    /// <summary>One druid cannot pin one foe: bolts every 1.5 seconds root it only once every 8 seconds.</summary>
    [Fact]
    public void ARootedUnitCannotBeRootedAgainAtOnce()
    {
        var sim = Flat(tech: true);
        Fight(sim);
        RunUntil(sim, () => sim.Combat.Entanglements > 0, 15 * Tps, "the first rooting");
        sim.Run(Every - 1);
        Assert.Equal(1, sim.Combat.Entanglements);
        sim.Run(4 * Tps);
        Assert.Equal(2, sim.Combat.Entanglements);
    }

    /// <summary>Heroes and machines are not held.</summary>
    [Theory]
    [InlineData("catapult")]
    [InlineData("marshal")]
    public void HeroesAndMachinesAreNotRooted(string foe)
    {
        var sim = Flat(tech: true);
        var (_, enemy) = Fight(sim, foe);
        RunUntil(sim, () => Struck(sim, enemy), 15 * Tps, "the druid's first bolt lands");
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.Entanglements);
        Assert.False(sim.Combat.IsEntangled(Index(sim, enemy)));
    }

    /// <summary>Roots do not grow in water: a unit standing in a pool is not held.</summary>
    [Fact]
    public void NothingStandingInWaterIsRooted()
    {
        var sim = Flat(tech: true);
        for (int z = 38; z <= 42; z++)
        for (int x = 43; x <= 47; x++)
            sim.World.Set(x, Ground, z, BlockType.Water);
        var (_, enemy) = Fight(sim, y: Ground);
        RunUntil(sim, () => Struck(sim, enemy), 15 * Tps, "the druid's first bolt lands");
        Assert.True(sim.Combat.InWater(Index(sim, enemy)));
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.Entanglements);
    }

    /// <summary>The roots are part of the state: two runs with the same roots hash the same, a run without differs.</summary>
    [Fact]
    public void TheRootsAreInTheHash()
    {
        Simulation Run(bool roots)
        {
            var sim = Flat(tech: true);
            int worker = sim.SpawnUnit(Settlers, "worker", 60, 40);
            sim.Run(2);
            if (roots) { sim.Units.Entangled[Index(sim, worker)] = HoldTicks; sim.Units.EntangleFree[Index(sim, worker)] = Every; }
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
