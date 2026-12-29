using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The core's notes of units knocked off their feet (<see cref="CombatSystem.Knockdowns"/>), which the game draws them
/// go down by. They change nothing: who is thrown down and for how long is each rule's own (tested with it).
/// </summary>
public class KnockdownTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        return sim;
    }

    /// <summary>A tusker (its gore throws down for a second) set on a victim ten columns off, stepped until it gores it.</summary>
    private static Simulation Gore(string victim, out int tusker, out int struck)
    {
        var sim = Flat();
        tusker = sim.SpawnUnit(Orcs, "tusker", 30, 40);
        struck = sim.SpawnUnit(Settlers, victim, 40, 40);
        sim.Units.Hp[sim.Units.IndexOf(struck)] = 10000; // lives through the blow
        sim.Schedule(0, new AttackCommand(Orcs, new[] { tusker }, struck));
        for (int t = 0; t < 10 * Tps && sim.Combat.Gores == 0; t++)
        {
            Assert.Empty(sim.Combat.Knockdowns);
            sim.Step();
        }
        Assert.Equal(1, sim.Combat.Gores);
        return sim;
    }

    [Fact]
    public void AKnockdownIsNotedWithWhereItCameFromAndForgottenSoonAfter()
    {
        var sim = Gore("worker", out int tusker, out int worker);
        var u = sim.Units;
        var down = Assert.Single(sim.Combat.Knockdowns);
        Assert.Equal((sim.Tick - 1, worker, sim.Content.Unit("tusker").Gore!.DownTicks), (down.Tick, down.Unit, down.Ticks));
        Assert.True(u.Stunned[u.IndexOf(worker)] > 0);
        Assert.Null(down.Move);
        // From where the tusker struck, to its west.
        Assert.True(down.FromX < u.X[u.IndexOf(worker)]);
        Assert.True(Fix64.Abs(down.FromX - u.X[u.IndexOf(tusker)]) < Fix64.One);
        sim.Run(CombatSystem.KnockdownTicks - 1);
        Assert.Single(sim.Combat.Knockdowns);
        sim.Step();
        Assert.Empty(sim.Combat.Knockdowns);
    }

    /// <summary>What keeps its feet is not noted: a catapult is gored but not thrown down.</summary>
    [Fact]
    public void MachinesAreNotNoted()
    {
        var sim = Gore("catapult", out _, out _);
        Assert.Empty(sim.Combat.Knockdowns);
    }

    /// <summary>A boss's slam notes everyone it throws down, away from the middle of its ring, with the move that did it.</summary>
    [Fact]
    public void ABossesSlamNotesTheMove()
    {
        var sim = Flat();
        sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 40, 40);
        var men = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(Settlers, "spearman", 42, 39 + k)).ToArray();
        foreach (int id in men) sim.Units.Hp[sim.Units.IndexOf(id)] = 10000;
        sim.Schedule(0, new StanceCommand(Settlers, men, UnitStance.Hold));
        IReadOnlyList<Knockdown> noted = Array.Empty<Knockdown>();
        for (int t = 0; t < 30 * Tps && noted.Count == 0; t++)
        {
            sim.Step();
            noted = sim.Combat.Knockdowns.ToArray();
        }
        Assert.NotEmpty(noted);
        Assert.All(noted, d =>
        {
            Assert.Equal("slam", d.Move!.Id);
            Assert.Equal(d.Move.DownTicks, d.Ticks);
            Assert.Contains(d.Unit, men);
        });
        Assert.Equal(noted.Count, noted.Select(d => d.Unit).Distinct().Count());
    }
}
