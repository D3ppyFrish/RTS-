using System;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Adapting to the enemy (see "Adapting to the enemy" under Armies in docs/rules.md, <c>ArmySystem.Tactics.cs</c>): an army
/// reads what it faces and changes how it fights to suit.
/// </summary>
public class ArmyTacticsTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        return sim;
    }

    /// <summary>Player 0's army of the given soldiers round (40, 40), holding (x, z).</summary>
    private static (Army Army, int[] Men) Raise(Simulation sim, string[] kinds, int x = 40, int z = 40, int hx = 40, int hz = 40)
    {
        var ids = new int[kinds.Length];
        for (int k = 0; k < kinds.Length; k++) ids[k] = sim.SpawnUnit(0, kinds[k], x + k % 4 * 2, z + k / 4 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, hx, hz));
        sim.Step();
        return (army, ids);
    }

    private static int[] Foes(Simulation sim, string kind, int n, int x, int z, int owner = 1)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 4 * 2, z + k / 4 * 2);
        return ids;
    }

    private static string[] Many(string kind, int n) => Enumerable.Repeat(kind, n).ToArray();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void ANewArmyAdaptsAndFightsPlainWithNoEnemyInSight()
    {
        var sim = World();
        var (army, _) = Raise(sim, Many("spearman", 4));
        sim.Run(3 * Tps);
        Assert.True(army.Adapts);
        Assert.Equal(ArmyTactic.None, army.Tactics);
    }

    [Fact]
    public void AgainstAreaAttacksItMarchesSpreadOut()
    {
        var sim = World();
        var (army, men) = Raise(sim, Many("spearman", 8));
        Foes(sim, "mage", 2, 40, 58); // in sight, out of their reach
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Spread) != 0, 5 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Spread) != 0);
        // Sent somewhere new: they each go to a place of their own, a few columns apart.
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 40, 30));
        sim.Run(3);
        var u = sim.Units;
        var spots = men.Select(id => u.IndexOf(id)).Where(i => i >= 0).Select(i => (X: u.OrderX[i], Z: u.OrderZ[i])).ToList();
        int closest = int.MaxValue;
        for (int a = 0; a < spots.Count; a++)
        for (int b = a + 1; b < spots.Count; b++)
            closest = Math.Min(closest, Math.Max(Math.Abs(spots[a].X - spots[b].X), Math.Abs(spots[a].Z - spots[b].Z)));
        Assert.True(closest >= 2, $"soldiers sent within {closest} columns of each other: {string.Join(" ", spots)} tactics {army.Tactics}");
    }

    [Fact]
    public void AgainstChargingRidersItStopsAndFacesThem()
    {
        var sim = World();
        // It holds a place to the north, beyond where the riders come from.
        var (army, men) = Raise(sim, Many("spearman", 8), hx: 40, hz: 44);
        sim.Run(3 * Tps);
        var riders = Foes(sim, "rider", 4, 40, 76);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, riders, 40, 40));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Brace) != 0, 6 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Brace) != 0);
        // It forms up where it stands, facing them, instead of marching on to its place through the charge.
        var u = sim.Units;
        foreach (int id in men)
        {
            int i = u.IndexOf(id);
            Assert.True(u.OrderZ[i] <= army.PosZ + 6, $"soldier sent on to {u.OrderX[i]},{u.OrderZ[i]} while bracing at {army.PosX},{army.PosZ}");
        }
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Rush);
    }

    [Fact]
    public void ItsRidersHuntTheEnemyCasters()
    {
        var sim = World();
        var (army, men) = Raise(sim, new[] { "spearman", "spearman", "spearman", "rider", "rider" });
        Foes(sim, "spearman", 3, 40, 52);
        var mage = Foes(sim, "mage", 1, 46, 58)[0];
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Hunt) != 0, 5 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Hunt) != 0);
        var u = sim.Units;
        foreach (int id in men.Where(id => u.Def[u.IndexOf(id)] == sim.Content.Unit("rider").Index))
            Assert.Equal(mage, u.Target[u.IndexOf(id)]);
    }

    [Fact]
    public void AMeleeArmyRushesArchers()
    {
        var sim = World();
        var (army, men) = Raise(sim, Many("spearman", 6));
        Foes(sim, "archer", 6, 40, 56);
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Rush) != 0, 5 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Rush) != 0);
        sim.Run(3);
        var u = sim.Units;
        int i = u.IndexOf(men[0]);
        Assert.True(u.OrderZ[i] >= 52, "sent straight at the archers");
        Assert.True(u.FightsOnTheWay(i));
    }

    [Fact]
    public void ArchersKeepAwayFromSlowFoes()
    {
        var sim = World();
        var (army, men) = Raise(sim, Many("archer", 8));
        var knights = Foes(sim, "knight", 2, 40, 49); // not so many that the army falls back
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, knights, 40, 40));
        bool stepped = false;
        var u = sim.Units;
        for (int t = 0; t < 10 * Tps && !stepped; t++)
        {
            sim.Step();
            if ((army.Tactics & ArmyTactic.Kite) == 0) continue;
            foreach (int id in men)
            {
                int i = u.IndexOf(id);
                if (i >= 0 && u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && u.OrderZ[i] < u.Z[i].FloorToInt()) stepped = true;
            }
        }
        Assert.True(stepped, "an archer stepped back from the knights");
    }

    [Fact]
    public void EveryoneGangsUpOnAGreatFoe()
    {
        var sim = World();
        var (army, men) = Raise(sim, Many("spearman", 6));
        var giant = Foes(sim, "stone_giant", 1, 40, 54, owner: Simulation.WildPlayer)[0];
        RunUntil(sim, () => (army.Tactics & ArmyTactic.GangUp) != 0, 5 * Tps);
        Assert.True((army.Tactics & ArmyTactic.GangUp) != 0);
        Assert.Equal(giant, army.BigFoe);
        var u = sim.Units;
        Assert.All(men, id => Assert.Equal(giant, u.Target[u.IndexOf(id)]));
    }

    [Fact]
    public void TurnedOffItForgetsItsTacticsAndFightsPlain()
    {
        var sim = World();
        var (army, _) = Raise(sim, Many("spearman", 6));
        Foes(sim, "archer", 6, 40, 56);
        RunUntil(sim, () => army.Tactics != ArmyTactic.None, 5 * Tps);
        Assert.NotEqual(ArmyTactic.None, army.Tactics);
        sim.Schedule(sim.Tick, new ArmyTacticsCommand(0, army.Id, false));
        sim.Run(3 * Tps);
        Assert.False(army.Adapts);
        Assert.Equal(ArmyTactic.None, army.Tactics);
    }

    [Fact]
    public void AdaptingGoesThroughTheLogAndReplaysTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmyTacticsCommand(0, 1, false));
        log.Add(2, new ArmyTacticsCommand(0, 1, true));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var sim = World();
            Raise(sim, new[] { "spearman", "spearman", "archer", "rider" });
            Foes(sim, "mage", 2, 40, 58);
            Foes(sim, "rider", 3, 46, 60);
            sim.Run(30 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
