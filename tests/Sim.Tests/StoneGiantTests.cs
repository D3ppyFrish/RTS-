using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Issue #308: the stone giant is a late-game boss. The army a match starts with cannot beat it (nor twice that), a
/// late army of knights, longbowmen, lancers and battle mages can, and it pays like a boss.
/// </summary>
public class StoneGiantTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int DenX = 64, DenZ = 80;

    /// <summary>
    /// A stone giant's lair on a flat world and the army in rows to the north of it, sent at it with an attack-move.
    /// Runs until the giant or the army is gone, or 3 minutes. Returns the giant's id and the army's ids.
    /// </summary>
    private static (Simulation Sim, int Giant, List<int> Army) Fight(params (string Unit, int Count)[] army)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        var lair = sim.Monsters.Place(sim.Content.Unit("stone_giant"), DenX, DenZ)!;
        int giant = Assert.Single(lair.Pack);
        var ids = new List<int>();
        int k = 0;
        foreach (var (unit, count) in army)
            for (int n = 0; n < count; n++, k++)
                ids.Add(sim.SpawnUnit(Settlers, unit, 44 + k % 40, 50 + k / 40));
        Assert.DoesNotContain(-1, ids);
        sim.Schedule(0, new AttackMoveCommand(Settlers, ids.ToArray(), DenX, DenZ));
        for (int t = 0; t < 180 * Tps && sim.Units.Exists(giant) && ids.Any(sim.Units.Exists); t++) sim.Step();
        return (sim, giant, ids);
    }

    /// <summary>The fighting units a match starts with (no workers), four of each as at the usual start.</summary>
    private static (string, int)[] StartingArmy(int times = 1) =>
        ContentDb.Default.Faction("settlers").StartUnits.Where(u => u.Role != UnitRole.Worker).Select(u => (u.Id, 4 * times)).ToArray();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheStartingArmyCannotBeatIt(int times)
    {
        var (sim, giant, army) = Fight(StartingArmy(times));
        Assert.True(sim.Units.Exists(giant), "the giant still stands");
        Assert.True(army.Count(sim.Units.Exists) < army.Count / 2, "most of the army fell");
    }

    [Fact]
    public void ALateArmyBeatsIt()
    {
        var (sim, giant, army) = Fight(("knight", 10), ("longbowman", 10), ("lancer", 6), ("battle_mage", 6), ("healer", 3));
        Assert.False(sim.Units.Exists(giant), "the late army fells the giant");
        Assert.True(army.Count(sim.Units.Exists) > army.Count / 3, "and most of it lives");
    }

    /// <summary>Its blows sweep (whoever stands round its target is struck too), and it outlasts the cave wyrm.</summary>
    [Fact]
    public void ItsBlowsSweep()
    {
        var giant = ContentDb.Default.Unit("stone_giant");
        Assert.True(giant.Splash > Fix64.Zero);
        Assert.True(giant.MaxHp > ContentDb.Default.Unit("cave_wyrm").MaxHp);
    }
}
