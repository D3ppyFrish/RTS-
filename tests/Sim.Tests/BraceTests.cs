using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Dwarves' Braced crossbows (see "Braced crossbows" in docs/rules.md): once researched, a crossbowman that has not
/// moved for 2 seconds is braced and its shots deal 50% more, until it takes a step (<see cref="TechEffectType.Brace"/>,
/// <c>CombatSystem.Brace.cs</c>).
/// </summary>
public class BraceTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Dwarves = 1;
    private const int BraceTicks = 2 * Tps;

    private static Simulation Flat(bool tech, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Dwarves, "dwarves");
        if (tech) sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_brace"));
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
    public void BracedCrossbowsAreTheDwarvesAndOnlyTheCrossbowmens()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("dwarf_brace");
        Assert.Equal("dwarves", tech.Faction!.Id);
        Assert.Contains(db.Tech("dwarf_grudges"), tech.Requires);
        Assert.Contains(db.Tech("archery"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Brace, e.Type);
        Assert.Equal((BraceTicks, 50), (e.Ticks, e.Percent));
        Assert.Equal("crossbowman", e.Unit!.Id);
        Assert.Contains("dwarf_brace", AiPlayer.TechOrder);
        Assert.Contains("dwarf_brace", AiPlayer.HardTechOrder);

        var sim = Flat(tech: false);
        var crossbow = sim.Content.Unit("crossbowman");
        Assert.Equal((0, 0), sim.Economy.BraceOf(Dwarves, crossbow));
        sim.Economy.Grant(Dwarves, sim.Content.Tech("dwarf_brace"));
        Assert.Equal((BraceTicks, 50), sim.Economy.BraceOf(Dwarves, crossbow));
        Assert.Equal((0, 0), sim.Economy.BraceOf(Dwarves, sim.Content.Unit("ironshield"))); // only the crossbowmen
        Assert.Equal((0, 0), sim.Economy.BraceOf(Settlers, crossbow)); // only the player who researched it
    }

    /// <summary>A crossbowman standing still is braced after 2 seconds, and only with the tech: then his bolts hit 50% harder.</summary>
    [Fact]
    public void ACrossbowmanStandingStillBracesAfterTwoSeconds()
    {
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat(tech);
            int id = sim.SpawnUnit(Dwarves, "crossbowman", 40, 40);
            var def = sim.Content.Unit("crossbowman");
            sim.Run(BraceTicks - 2);
            int i = Index(sim, id);
            Assert.False(sim.Combat.IsBraced(i), "not yet: he has not stood the whole time");
            Assert.Equal(def.Damage, sim.Combat.AttackOf(i, def));
            sim.Run(3);
            i = Index(sim, id);
            Assert.Equal(tech, sim.Combat.IsBraced(i));
            Assert.Equal(tech ? def.Damage * 3 / 2 : def.Damage, sim.Combat.AttackOf(i, def));
        }
    }

    /// <summary>The first step loses the brace, and he must stand the whole time again.</summary>
    [Fact]
    public void TakingAStepLosesTheBrace()
    {
        var sim = Flat(tech: true);
        int id = sim.SpawnUnit(Dwarves, "crossbowman", 40, 40);
        sim.Run(BraceTicks + 2);
        Assert.True(sim.Combat.IsBraced(Index(sim, id)));
        sim.Schedule(sim.Tick, new MoveCommand(Dwarves, new[] { id }, 50, 40));
        RunUntil(sim, () => !sim.Combat.IsBraced(Index(sim, id)), Tps, "the brace is lost on the move");
        sim.Run(Tps);
        Assert.False(sim.Combat.IsBraced(Index(sim, id)), "walking, he never braces");
        RunUntil(sim, () => sim.Units.X[Index(sim, id)].FloorToInt() == 50 && sim.Units.Order[Index(sim, id)] == UnitOrder.Idle,
            20 * Tps, "he gets there");
        sim.Run(Tps);
        Assert.False(sim.Combat.IsBraced(Index(sim, id)), "not braced again at once");
        RunUntil(sim, () => sim.Combat.IsBraced(Index(sim, id)), 3 * Tps, "braced again after standing long enough");
    }

    /// <summary>A braced crossbowman's bolts take more off an enemy than the same bolts unbraced, and is counted.</summary>
    [Fact]
    public void ABracedBoltHitsHarder()
    {
        var lost = new int[2];
        foreach (bool tech in new[] { false, true })
        {
            var sim = Flat(tech);
            int shooter = sim.SpawnUnit(Dwarves, "crossbowman", 40, 40);
            int enemy = sim.SpawnUnit(Settlers, "worker", 46, 40);
            int t = Index(sim, enemy);
            sim.Units.Hp[t] = 100000;
            sim.Units.Stance[t] = UnitStance.Hold;
            sim.Units.Stance[Index(sim, shooter)] = UnitStance.Hold;
            sim.Schedule(0, new AttackCommand(Dwarves, new[] { shooter }, enemy));
            RunUntil(sim, () => sim.Units.Hp[Index(sim, enemy)] < 100000, 15 * Tps, "the first bolt lands");
            // The later bolts are loosed standing still: over the next 12 seconds the braced take more off.
            int before = sim.Units.Hp[Index(sim, enemy)];
            sim.Run(12 * Tps);
            lost[tech ? 1 : 0] = before - sim.Units.Hp[Index(sim, enemy)];
            Assert.Equal(tech, sim.Combat.BracedShots > 0);
        }
        Assert.True(lost[1] > lost[0], $"braced bolts took {lost[1]}, unbraced ones {lost[0]}");
    }

    /// <summary>A broken crossbowman running away is not braced, however still he stood before.</summary>
    [Fact]
    public void ARoutedCrossbowmanIsNotBraced()
    {
        var sim = Flat(tech: true);
        int id = sim.SpawnUnit(Dwarves, "crossbowman", 40, 40);
        sim.Run(BraceTicks + 2);
        int i = Index(sim, id);
        Assert.True(sim.Combat.IsBraced(i));
        sim.Units.Rout[i] = 10 * Tps;
        Assert.False(sim.Combat.IsBraced(i));
    }
}
