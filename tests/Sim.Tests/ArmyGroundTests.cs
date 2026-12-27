using System;
using System.Linq;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Choosing the ground (see "Choosing the ground" under Armies in docs/rules.md, <c>ArmySystem.Terrain.cs</c>) and riders on
/// rough ground (<c>CombatSystem.RoughGround.cs</c>).
/// </summary>
public class ArmyGroundTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // grass at 3, units stand at 4
    private const int Stand = Ground + 1;

    private static Simulation World(VoxelWorld? w = null)
    {
        var sim = TestWorlds.Sim(w ?? TestWorlds.Flat(128, 16, 128, Ground));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        return sim;
    }

    private static int[] Spawn(Simulation sim, int owner, string kind, int n, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 4 * 2, z + k / 4 * 2);
        return ids;
    }

    private static Army Form(Simulation sim, int[] ids)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return sim.Armies.All.Last();
    }

    private static void Bog(VoxelWorld w)
    {
        for (int z = 52; z <= 58; z++)
        for (int x = 34; x <= 46; x++) w.Set(x, Ground, z, BlockType.Mud);
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void ARiderOnRoughGroundStrikesSofter()
    {
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        w.Set(20, Ground, 20, BlockType.Mud);
        var sim = World(w);
        var c = sim.Combat;
        int inBog = sim.Units.IndexOf(sim.SpawnUnit(0, "rider", 20, 20));
        int inOpen = sim.Units.IndexOf(sim.SpawnUnit(0, "rider", 40, 40));
        w.Set(20, Ground, 22, BlockType.Mud);
        int foot = sim.Units.IndexOf(sim.SpawnUnit(0, "spearman", 20, 22));
        var rider = sim.Content.Unit("rider");
        Assert.True(c.InRough(inBog));
        Assert.False(c.InRough(inOpen));
        Assert.Equal(c.AttackOf(inOpen, rider) * CombatSystem.RoughPercent / 100, c.AttackOf(inBog, rider));
        // Foot soldiers fight in the bog as well as anywhere.
        var spear = sim.Content.Unit("spearman");
        Assert.Equal(spear.Damage, c.AttackOf(foot, spear));
        // The swamp's mud is as bad for a horse, but the woods are not.
        var trees = sim.Units.IndexOf(sim.SpawnUnit(0, "rider", 60, 20));
        TestWorlds.Tree(sim.World, 61, 20, 5);
        Assert.False(c.InRough(trees));
        sim.World.Set(40, Ground, 40, BlockType.Mud);
        Assert.True(c.InRough(inOpen));
    }

    [Fact]
    public void ArchersHoldingAPlaceTakeTheHighGroundOverTheEnemy()
    {
        var sim = World();
        var men = Spawn(sim, 0, "archer", 4, 38, 38).Concat(Spawn(sim, 0, "spearman", 4, 38, 44)).ToArray();
        var army = Form(sim, men);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 40, 40));
        sim.Run(5 * Tps);
        Assert.Equal((40, 40), (army.StandX, army.StandZ)); // no high ground when the goal was set
        // A low rise comes up beside them (2 levels, a step up on its west side), and the enemy shows up to the north.
        TestWorlds.Box(sim.World, 48, Stand, 34, 53, Stand + 1, 44, BlockType.Stone);
        TestWorlds.Box(sim.World, 47, Stand, 34, 47, Stand, 44, BlockType.Stone);
        Spawn(sim, 1, "spearman", 4, 40, 56);
        var u = sim.Units;
        var archers = men.Take(4).ToArray();
        RunUntil(sim, () => archers.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround) >= 3, 15 * Tps);
        int up = archers.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround);
        Assert.True(up >= 3, $"{up} of 4 archers on the rise, tactics {army.Tactics}");
        Assert.True((army.Tactics & ArmyTactic.Perch) != 0);
        Assert.True(army.Perched >= 3);
        // The spearmen hold their place below; they do not climb.
        Assert.True(men.Skip(4).All(id => u.Y[u.IndexOf(id)] == Stand));
        // Up there they stay, rather than walk back down to the army's spot.
        sim.Run(5 * Tps);
        Assert.True(archers.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround) >= 3);
    }

    /// <summary>A flat map with a hill 3 high south of (40, 40) (z 24..31), stepped up on its north face (z 32..34).</summary>
    private static VoxelWorld HillSouth()
    {
        var w = TestWorlds.Flat(128, 16, 128, Ground);
        TestWorlds.Box(w, 32, Stand, 24, 48, Stand + 2, 31, BlockType.Stone);
        for (int s = 1; s <= 3; s++) TestWorlds.Box(w, 32, Stand, 35 - s, 48, Stand + s - 1, 35 - s, BlockType.Stone);
        return w;
    }

    /// <summary>Player 0's four spearmen walking a short road at (40, 38..42), past the time a new goal holds them to it.</summary>
    private static (Simulation Sim, Army Army, int[] Men) Patrol(VoxelWorld w)
    {
        var sim = World(w);
        var men = Spawn(sim, 0, "spearman", 4, 38, 40);
        var army = Form(sim, men);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.GuardRoad, 40, 38, 40, 42));
        sim.Run((ArmySystem.BaitGraceSeconds + 1) * Tps);
        return (sim, army, men);
    }

    [Fact]
    public void AnOutnumberedArmyDrawsTheEnemyUpTheHillBehindIt()
    {
        var (sim, army, men) = Patrol(HillSouth());
        var foes = Spawn(sim, 1, "spearman", 6, 38, 58); // half again its weight: too many to meet in the open, not enough to run from
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, 40, 40));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Bait) != 0, 6 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Bait) != 0, $"tactics {army.Tactics} state {army.State}");
        Assert.True((army.BaitWhy & GroundWhy.Height) != 0);
        Assert.InRange(army.BaitZ, 24, 34); // on the hill behind it, away from the enemy
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyGround && e.Subject == army.Id);
        var u = sim.Units;
        RunUntil(sim, () => men.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround) >= 3, 15 * Tps);
        Assert.True(men.Count(id => u.Y[u.IndexOf(id)] >= Stand + CombatSystem.HighGround) >= 3, "the army stands on the hill");
        // They come on after it, and it fights them there.
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, army.BaitX, army.BaitZ));
        RunUntil(sim, () => army.BaitSprung, 20 * Tps);
        Assert.True(army.BaitSprung);
    }

    [Fact]
    public void AnEnemyThatDoesNotComeOnIsNotWaitedForLong()
    {
        var (sim, army, _) = Patrol(HillSouth());
        var foes = Spawn(sim, 1, "spearman", 6, 38, 58);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, 40, 40));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Bait) != 0, 6 * Tps);
        Assert.True((army.Tactics & ArmyTactic.Bait) != 0);
        sim.Schedule(sim.Tick, new StopCommand(1, foes)); // they stop where they are, out of reach
        sim.Run((ArmySystem.BaitSeconds + 2) * Tps);
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Bait);
        Assert.False(army.BaitSprung);
        // Sent on again, it does not turn back to the hill at once.
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, 40, 40));
        sim.Run(3 * Tps);
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.Bait);
        Assert.Equal(1, army.Baits);
    }

    [Fact]
    public void AnArmyOnEvenTermsOrWithNoGoodGroundMeetsThemWhereItIs()
    {
        // Even odds: no drawing back.
        var (sim, army, _) = Patrol(HillSouth());
        var foes = Spawn(sim, 1, "spearman", 4, 38, 58);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, 40, 40));
        sim.Run(6 * Tps);
        Assert.Equal(0, army.Baits);
        // Outnumbered on a flat plain: nowhere better to go.
        var (flat, army2, _) = Patrol(TestWorlds.Flat(128, 16, 128, Ground));
        var more = Spawn(flat, 1, "spearman", 6, 38, 58);
        flat.Schedule(flat.Tick, new AttackMoveCommand(1, more, 40, 40));
        flat.Run(6 * Tps);
        Assert.Equal(0, army2.Baits);
    }

    [Fact]
    public void AnArmyTurnedToManualDoesNotChooseItsGround()
    {
        var (sim, army, _) = Patrol(HillSouth());
        sim.Schedule(sim.Tick, new ArmyTacticsCommand(0, army.Id, false));
        var foes = Spawn(sim, 1, "spearman", 6, 38, 58);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, foes, 40, 40));
        sim.Run(6 * Tps);
        Assert.Equal(0, army.Baits);
    }

    [Fact]
    public void RidersLeaveFoesInTheBogForFoesInTheOpen()
    {
        var w = TestWorlds.Flat(128, 16, 128, Ground);
        Bog(w); // a bog to the north
        var sim = World(w);
        var riders = Spawn(sim, 0, "rider", 4, 38, 40);
        var army = Form(sim, riders);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 40, 40));
        sim.Run(3 * Tps);
        int inBog = sim.SpawnUnit(1, "spearman", 40, 55);
        int inOpen = sim.SpawnUnit(1, "spearman", 56, 46);
        var u = sim.Units;
        Assert.True(sim.Combat.InRough(u.IndexOf(inBog)));
        Assert.False(sim.Combat.InRough(u.IndexOf(inOpen)));
        // Its riders were going for the one in the bog (as battle sense might have them).
        sim.Schedule(sim.Tick, new AttackMoveCommand(0, riders, 40, 50));
        sim.Run(Tps / 2);
        RunUntil(sim, () => (army.Tactics & ArmyTactic.OpenGround) != 0, 5 * Tps);
        Assert.True((army.Tactics & ArmyTactic.OpenGround) != 0);
        sim.Run(2 * Tps);
        int onBog = riders.Count(id => u.Target[u.IndexOf(id)] == inBog);
        Assert.True(onBog == 0, $"{onBog} riders still going for the foe in the bog");
    }

    [Fact]
    public void ARiderSentAtAFoeByNameKeepsAtItEvenInTheBog()
    {
        var w = TestWorlds.Flat(128, 16, 128, Ground);
        Bog(w);
        var sim = World(w);
        var riders = Spawn(sim, 0, "rider", 2, 38, 40);
        var army = Form(sim, riders);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 40, 40));
        sim.Run(3 * Tps);
        int inBog = sim.SpawnUnit(1, "spearman", 40, 55);
        sim.SpawnUnit(1, "spearman", 56, 46);
        sim.Schedule(sim.Tick, new AttackCommand(0, riders, inBog));
        sim.Run(3 * Tps);
        var u = sim.Units;
        Assert.All(riders, id => Assert.Equal(inBog, u.Target[u.IndexOf(id)]));
    }
}
