using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Patching up the wounded (see "Patching up the wounded" in docs/rules.md, <c>CombatSystem.PatchUp.cs</c>) and armies
/// taking the high ground (<c>ArmySystem.Ground.cs</c>).
/// </summary>
public class PatchUpTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Me = 0;
    private const int Foes = 1;

    private static Simulation Flat(int size = 64, VoxelWorld? w = null)
    {
        var sim = TestWorlds.Sim(w ?? TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        return sim;
    }

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    private static void Wound(Simulation sim, int id, int percent)
    {
        int i = sim.Units.IndexOf(id);
        sim.Units.Hp[i] = Math.Max(1, sim.MaxHpOf(i) * percent / 100);
    }

    /// <summary>A spearman of ours fighting an enemy spearman that holds its ground at (30, 20), with a healer further back.</summary>
    private static (Simulation Sim, int Man, int Healer, int Foe) Fight(bool healer = true)
    {
        var sim = Flat();
        int man = sim.SpawnUnit(Me, "spearman", 29, 20, Stand);
        int h = healer ? sim.SpawnUnit(Me, "healer", 21, 20, Stand) : 0;
        int foe = sim.SpawnUnit(Foes, "spearman", 30, 20, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Foes, new[] { foe }, UnitStance.Hold));
        Steps(sim, Tps);
        Wound(sim, man, 25);
        return (sim, man, h, foe);
    }

    [Fact]
    public void ABadlyWoundedSoldierPullsBackBehindItsHealer()
    {
        var (sim, man, healer, foe) = Fight();
        var u = sim.Units;
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.True(sim.Combat.PatchingUp(u.IndexOf(man)), "it pulls back to be patched up");
        Steps(sim, 4 * Tps);
        int i = u.IndexOf(man), h = u.IndexOf(healer);
        Assert.True(u.X[i] < Fix64.FromInt(26), "out of the fight");
        Fix64 dx = u.X[i] - u.X[h], dz = u.Z[i] - u.Z[h];
        Assert.True(dx * dx + dz * dz <= Fix64.FromInt(16), "by its healer");
        Assert.True(u.Hp[i] > sim.MaxHpOf(i) / 4, "and the healer patches it up");
        Assert.True(u.IndexOf(foe) >= 0);
    }

    [Fact]
    public void APatchedUpSoldierRejoinsTheFight()
    {
        var (sim, man, _, foe) = Fight();
        var u = sim.Units;
        Steps(sim, 4 * Tps);
        Assert.True(sim.Combat.PatchingUp(u.IndexOf(man)));
        Wound(sim, man, CombatSystem.PatchedPercent);
        Steps(sim, CombatSystem.AcquireInterval);
        Assert.False(sim.Combat.PatchingUp(u.IndexOf(man)), "healed, it fights on");
        Steps(sim, 5 * Tps);
        int i = u.IndexOf(man);
        Assert.True(u.X[i] > Fix64.FromInt(27), "back at the enemy");
        Assert.Equal(u.Id[u.IndexOf(foe)], u.Target[i]);
    }

    [Fact]
    public void WithNoHealerInSightItFightsOn()
    {
        var (sim, man, _, _) = Fight(healer: false);
        var u = sim.Units;
        Steps(sim, 2 * CombatSystem.AcquireInterval);
        int i = u.IndexOf(man);
        Assert.False(sim.Combat.PatchingUp(i));
        Assert.True(u.X[i] > Fix64.FromInt(28), "it stands its ground");
    }

    [Fact]
    public void ASoldierHoldingItsGroundOrSentSomewhereDoesNotPullBack()
    {
        var (sim, man, _, _) = Fight();
        sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { man }, UnitStance.Hold));
        Steps(sim, 2 * CombatSystem.AcquireInterval);
        var u = sim.Units;
        Assert.False(sim.Combat.PatchingUp(u.IndexOf(man)), "holding, it stays");

        // Pulled back, then a player's order ends it at once.
        sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { man }, UnitStance.Aggressive));
        Steps(sim, 2 * CombatSystem.AcquireInterval);
        Assert.True(sim.Combat.PatchingUp(u.IndexOf(man)));
        sim.Schedule(sim.Tick, new MoveCommand(Me, new[] { man }, 40, 30, Stand));
        Steps(sim, 1);
        Assert.False(sim.Combat.PatchingUp(u.IndexOf(man)), "the player's order comes first");
    }

    [Fact]
    public void AnArmysWoundedArePatchedUpByItsHealerRatherThanSentHome()
    {
        var sim = Flat(128);
        var hall = sim.Economy.PlaceFinished(Me, sim.Content.Building("town_hall"), 10, 10)!;
        var men = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(Me, "spearman", 70 + k, 70, Stand)).ToArray();
        int healer = sim.SpawnUnit(Me, "healer", 70, 73, Stand);
        sim.Schedule(sim.Tick, new ArmyCommand(Me, men.Append(healer).ToArray(), 0));
        Steps(sim, 1);
        var army = Assert.Single(sim.Armies.All);
        Wound(sim, men[0], 25);
        Steps(sim, 2 * Tps);
        var u = sim.Units;
        int i = u.IndexOf(men[0]);
        Assert.True(army.Healing(men[0]), "it leaves the ranks to heal");
        Assert.True(sim.Combat.PatchingUp(i), "by the healer");
        Assert.True(hall.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > 40, "not on the long walk home");

        // With no healer, the old way: home to the hall.
        Wound(sim, men[1], 25);
        u.Hp[u.IndexOf(healer)] = 0;
        Steps(sim, 2 * Tps);
        Assert.True(army.Healing(men[1]));
        i = u.IndexOf(men[1]);
        Assert.False(sim.Combat.PatchingUp(i));
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Assert.True(hall.ColumnDistance(u.OrderX[i], u.OrderZ[i]) <= CombatSystem.HomeRadius, "it walks home");
    }

    /// <summary>A flat map with a hill (a block of earth 3 high) whose top is the square (x0..x1, z0..z1), ramped on its west side.</summary>
    private static VoxelWorld Hill(int x0, int z0, int x1, int z1)
    {
        var w = TestWorlds.Flat(96, 16, 96, Ground);
        TestWorlds.Box(w, x0, Ground + 1, z0, x1, Ground + 3, z1, BlockType.Stone);
        for (int s = 1; s <= 3; s++) // a stair up its west face
            TestWorlds.Box(w, x0 - 4 + s, Ground + 1, z0, x0 - 4 + s, Ground + s, z1, BlockType.Stone);
        return w;
    }

    [Fact]
    public void AnArmyHoldingAPlaceTakesTheHighGroundNearIt()
    {
        var sim = Flat(w: Hill(50, 40, 56, 46));
        var men = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(Me, "spearman", 20 + k, 20, Stand)).ToArray();
        sim.Schedule(sim.Tick, new ArmyCommand(Me, men, 0));
        Steps(sim, 1);
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Me, army.Id, ArmyGoal.Hold, 45, 43, 0, 0));
        Steps(sim, 1);
        Assert.InRange(army.StandX, 49, 56); // the top of the stair up its side is as high as the hill
        Assert.InRange(army.StandZ, 40, 46);
        Assert.Equal((45, 43), (army.X, army.Z)); // the place itself is kept
        Steps(sim, 30 * Tps);
        var u = sim.Units;
        int up = men.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround);
        Assert.True(up >= 3, $"the army stands on the hill ({up} of 4 up)");
    }

    [Fact]
    public void WithNoHighGroundNearItHoldsTheSpotAndFarHillsDoNotCount()
    {
        var sim = Flat(w: Hill(70, 70, 76, 76));
        var men = new[] { sim.SpawnUnit(Me, "spearman", 20, 20, Stand) };
        sim.Schedule(sim.Tick, new ArmyCommand(Me, men, 0));
        Steps(sim, 1);
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Me, army.Id, ArmyGoal.Hold, 40, 40, 0, 0));
        Steps(sim, 1);
        Assert.Equal((40, 40), (army.StandX, army.StandZ));
        // An army guarding a road walks the road, not up a hill beside it.
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Me, army.Id, ArmyGoal.GuardRoad, 66, 72, 66, 90));
        Steps(sim, 1);
        Assert.Equal((66, 72), (army.StandX, army.StandZ));
    }
}
