using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' Return to the wood (see "Return to the wood" in docs/rules.md): once researched, a unit of theirs that falls
/// in the open leaves a full-grown tree where it lay, as a treant does (<see cref="TechEffectType.ReturnToWood"/>,
/// <c>CombatSystem.Treants.cs</c>).
/// </summary>
public class ReturnToWoodTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Rival = 1;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 24, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(Elves, "elves");
        if (learn) sim.Economy.Grant(Elves, sim.Content.Tech("elf_return"));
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

    /// <summary>Unit <paramref name="victim"/> (hit points 1) is cut down by a sturdy unit of the other side beside it.</summary>
    private static void Kill(Simulation sim, int victim, int killerOwner, string killer)
    {
        int vi = Index(sim, victim);
        int k = sim.SpawnUnit(killerOwner, killer, sim.Units.X[vi].FloorToInt() + 2, sim.Units.Z[vi].FloorToInt());
        sim.Units.Hp[vi] = 1;
        sim.Units.Hp[Index(sim, k)] = 10000;
        sim.Schedule(sim.Tick, new AttackCommand(killerOwner, new[] { k }, victim));
        RunUntil(sim, () => Index(sim, victim) < 0, 20 * Tps, "the victim falls");
        sim.Step(); // the dead are planted as they are removed
    }

    private static bool TreeAt(Simulation sim, int x, int z)
    {
        var (x0, z0, _) = Trees.Footprint(sim.World, x, z);
        return BlockInfo.IsTrunk(sim.World.Get(x0, Stand, z0));
    }

    [Fact]
    public void ReturnToTheWoodIsAnElvesTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("elf_return");
        Assert.Equal("Return to the wood", tech.Name);
        Assert.Equal("elves", tech.Faction?.Id);
        Assert.Contains(db.Tech("elf_treants"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.ReturnToWood, e.Type);
        Assert.Contains("elf_return", AiPlayer.TechOrder);
        Assert.Contains("elf_return", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.False(sim.Economy.ReturnsToWood(Elves));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_return"));
        Assert.True(sim.Economy.ReturnsToWood(Elves));
        Assert.False(sim.Economy.ReturnsToWood(Rival)); // only the player who researched it
    }

    /// <summary>
    /// With the tech, a glade warden and an elf archer that fall in the open each leave a tree where they lay; without it,
    /// or for the enemy's dead, no tree grows.
    /// </summary>
    [Fact]
    public void TheFallenLeaveATreeWhereTheyLay()
    {
        var sim = Flat(learn: true);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 30, 30);
        int archer = sim.SpawnUnit(Elves, "elf_archer", 60, 60);
        Assert.False(TreeAt(sim, 30, 30));
        sim.Step();
        Assert.True(sim.Combat.ReturnsToWood(Index(sim, warden)));
        Kill(sim, warden, Rival, "spearman");
        Assert.True(TreeAt(sim, 30, 30), "a tree where the warden fell");
        // Holding its ground, so it does not step back from the spearman (skirmishing, CombatSystem.BattleSense.cs).
        sim.Schedule(sim.Tick, new StanceCommand(Elves, new[] { archer }, UnitStance.Hold));
        sim.Step();
        Kill(sim, archer, Rival, "spearman");
        Assert.True(TreeAt(sim, 60, 60), "a tree where the archer fell");
        Assert.Equal(2, sim.Combat.ReturnedToWood);
        Assert.Equal(2, sim.Combat.TreesFallen);

        // The enemy's dead leave nothing.
        int spearman = sim.SpawnUnit(Rival, "spearman", 30, 70);
        Kill(sim, spearman, Elves, "glade_warden");
        Assert.False(TreeAt(sim, 30, 70));
        Assert.Equal(2, sim.Combat.ReturnedToWood);

        // Nor do the Elves' own before they learn it.
        var before = Flat(learn: false);
        int w2 = before.SpawnUnit(Elves, "glade_warden", 30, 30);
        Kill(before, w2, Rival, "spearman");
        Assert.False(TreeAt(before, 30, 30));
        Assert.Equal(0, before.Combat.ReturnedToWood);
    }

    /// <summary>Siege machines grow no tree, and a treant still counts only as a treant.</summary>
    [Fact]
    public void MachinesGrowNoTreeAndTreantsCountOnce()
    {
        var sim = Flat(learn: true);
        int catapult = sim.SpawnUnit(Elves, "catapult", 30, 30);
        sim.Step();
        Assert.False(sim.Combat.ReturnsToWood(Index(sim, catapult)));
        Kill(sim, catapult, Rival, "spearman");
        Assert.False(TreeAt(sim, 30, 30));

        int treant = sim.SpawnUnit(Elves, "treant", 60, 60);
        Kill(sim, treant, Rival, "spearman");
        Assert.True(TreeAt(sim, 60, 60));
        Assert.Equal(1, sim.Combat.TreesFallen);
        Assert.Equal(0, sim.Combat.ReturnedToWood);
    }

    /// <summary>A unit that falls underground grows no tree on the surface over it.</summary>
    [Fact]
    public void NoTreeForTheFallenUnderground()
    {
        var sim = Flat(learn: true);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 30, 30);
        sim.Step();
        Assert.True(sim.Combat.ReturnsToWood(Index(sim, warden)));
        // A roof of stone over the column: the warden stands under it, underground.
        for (int x = 26; x <= 34; x++)
        for (int z = 26; z <= 34; z++)
        for (int y = Stand + 3; y <= Stand + 4; y++)
            sim.World.Set(x, y, z, BlockType.Stone);
        Assert.Equal(Stand, sim.Units.Y[Index(sim, warden)]);
        Assert.False(sim.Combat.ReturnsToWood(Index(sim, warden)));
    }

    /// <summary>The trees of the fallen are part of the state: the same runs hash the same.</summary>
    [Fact]
    public void ReturnToTheWoodIsDeterministic()
    {
        ulong Run()
        {
            var sim = Flat(learn: true);
            int w = sim.SpawnUnit(Elves, "glade_warden", 40, 40);
            int s = sim.SpawnUnit(Rival, "spearman", 42, 40);
            sim.Units.Hp[Index(sim, w)] = 20;
            sim.Schedule(0, new AttackCommand(Rival, new[] { s }, w));
            sim.Run(15 * Tps);
            Assert.True(sim.Combat.ReturnedToWood == 1);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
