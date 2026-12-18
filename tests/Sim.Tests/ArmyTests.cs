using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Armies with goals that move and fight on their own (issue #327, see <see cref="ArmySystem"/>).</summary>
public class ArmyTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static (int X, int Z) At(Simulation sim, int id) =>
        (sim.Units.X[I(sim, id)].FloorToInt(), sim.Units.Z[I(sim, id)].FloorToInt());

    private static bool Within(Simulation sim, int id, int x, int z, int r)
    {
        var (ux, uz) = At(sim, id);
        return (ux - x) * (ux - x) + (uz - z) * (uz - z) <= r * r;
    }

    /// <summary>Player 0's town hall with its corner at (10, 10) on a 128-column flat map, and spearmen beside it.</summary>
    private static (Simulation Sim, Building Hall, int[] Men) Home(int men = 6)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        var hall = Place(sim, 0, "town_hall", 10, 10);
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, "spearman", 26 + k % 3 * 2, 26 + k / 3 * 2);
        return (sim, hall, ids);
    }

    /// <summary>Forms the soldiers into an army and returns it.</summary>
    private static Army Form(Simulation sim, int[] ids)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return Assert.Single(sim.Armies.All.Where(a => a.Owner == 0 && a.Members.Contains(ids[0])));
    }

    private static void Goal(Simulation sim, Army a, ArmyGoal goal, int x, int z, int x2 = 0, int z2 = 0)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, goal, x, z, x2, z2));
        sim.Step();
    }

    [Fact]
    public void SoldiersFormArmiesJoinOthersAndLeaveButWorkersServeInNone()
    {
        var (sim, _, men) = Home(4);
        int worker = sim.SpawnUnit(0, "worker", 30, 30);
        ulong before = sim.StateHash();
        sim.Schedule(0, new ArmyCommand(0, men.Take(2).Append(worker).ToArray(), 0));
        sim.Schedule(0, new ArmyCommand(0, men.Skip(2).ToArray(), 0));
        sim.Step();
        Assert.Equal(2, sim.Armies.All.Count);
        var (first, second) = (sim.Armies.All[0], sim.Armies.All[1]);
        Assert.Equal(men.Take(2), first.Members);
        Assert.Null(sim.Armies.Of(worker));
        Assert.NotEqual(before, sim.StateHash());

        // A soldier added to another army leaves its old one; the last to leave ends it.
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { men[0] }, second.Id));
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { men[1] }, -1));
        sim.Step();
        Assert.Single(sim.Armies.All);
        Assert.Equal(new[] { men[0], men[2], men[3] }, second.Members);
        Assert.Null(sim.Armies.Of(men[1]));

        // Not another player's army, nor their soldiers.
        int theirs = sim.SpawnUnit(1, "spearman", 60, 60);
        sim.Schedule(sim.Tick, new ArmyCommand(1, new[] { theirs }, second.Id));
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { theirs }, second.Id));
        sim.Step();
        Assert.Equal(3, second.Count);
    }

    [Fact]
    public void AnArmyAttackingATownMarchesThereAndBringsItsBuildingsDownHallFirst()
    {
        var (sim, _, men) = Home(8);
        var hall = Place(sim, 1, "town_hall", 96, 96);
        var house = Place(sim, 1, "house", 110, 100);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.AttackTown, 100, 100);
        Assert.Equal(ArmyGoal.AttackTown, army.Goal);

        RunUntil(sim, () => sim.Buildings.Get(hall.Id) == null, 240 * Tps, "the enemy hall falls");
        Assert.NotNull(sim.Buildings.Get(house.Id)); // the hall went first
        RunUntil(sim, () => sim.Buildings.Get(house.Id) == null, 240 * Tps, "the house falls too");
        // Nothing of theirs is left there: the army holds the place it took.
        RunUntil(sim, () => army.Goal == ArmyGoal.Hold, 5 * Tps, "the army holds the town");
    }

    [Fact]
    public void AnArmyMarchesInFormationUnlessSetLoose()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Assert.True(army.Formation);
        Goal(sim, army, ArmyGoal.Hold, 90, 40);
        Assert.All(men, id => Assert.True(sim.Units.Formation[I(sim, id)]));

        var (loose, _, others) = Home(6);
        var second = Form(loose, others);
        loose.Schedule(loose.Tick, new ArmySetupCommand(0, second.Id, false, UnitStance.Aggressive, 0));
        Goal(loose, second, ArmyGoal.Hold, 90, 40);
        Assert.All(others, id => Assert.False(loose.Units.Formation[I(loose, id)]));
        Assert.All(others, id => Assert.Equal(CombatOrder.AttackMove, loose.Units.Combat[I(loose, id)]));
    }

    [Fact]
    public void AnArmyHoldingAPlaceFightsWhatComesAndGoesBackToIt()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.Hold, 80, 40);
        RunUntil(sim, () => men.All(id => Within(sim, id, 80, 40, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets there");

        int foe = sim.SpawnUnit(1, "spearman", 100, 40);
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, new[] { foe }, 60, 40)); // it comes this way
        RunUntil(sim, () => !sim.Units.Exists(foe), 60 * Tps, "the enemy is killed");
        RunUntil(sim, () => army.Members.All(id => Within(sim, id, 80, 40, ArmySystem.HoldRadius + 3)), 30 * Tps,
            "the army is back at its place");
    }

    [Fact]
    public void AnArmyGuardingARoadWalksUpAndDownIt()
    {
        var (sim, _, men) = Home(4);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.GuardRoad, 30, 70, 90, 70);
        Assert.Equal((90, 70), (army.X2, army.Z2));
        bool far = false, near = false;
        RunUntil(sim, () =>
        {
            far |= men.Any(id => Within(sim, id, 90, 70, 4));
            near |= far && men.Any(id => Within(sim, id, 30, 70, 4));
            return near;
        }, 120 * Tps, "the army walks to the far end and back");
        Assert.Contains(men, id => sim.Units.Combat[I(sim, id)] == CombatOrder.Patrol);
    }

    [Fact]
    public void AnArmyRaidingCaravansFallsOnThoseThatPassNearItsSpot()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.RaidCaravans, 70, 70);
        RunUntil(sim, () => men.All(id => Within(sim, id, 70, 70, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army lies in wait");

        int far = sim.SpawnUnit(1, "caravan", 120, 120); // out of its reach
        int caravan = sim.SpawnUnit(1, "caravan", 84, 76);
        RunUntil(sim, () => !sim.Units.Exists(caravan), 60 * Tps, "the caravan is taken");
        Assert.True(sim.Units.Exists(far));
    }

    [Fact]
    public void AnArmyDefendingTheTownsMarchesToARaidedTownAndGoesBackToItsPost()
    {
        var (sim, _, men) = Home(6);
        var far = Place(sim, 0, "town_hall", 96, 96);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.DefendTowns, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");
        Assert.Equal(0, army.Target);

        int raider = sim.SpawnUnit(1, "spearman", 104, 90);
        sim.Schedule(sim.Tick, new AttackBuildingCommand(1, new[] { raider }, far.Id));
        RunUntil(sim, () => army.Target == far.Id, 2 * Tps, "the army answers the raid on the far town");
        RunUntil(sim, () => men.Any(id => Within(sim, id, 104, 90, 12)), 120 * Tps, "the army reaches the far town");
        RunUntil(sim, () => !sim.Units.Exists(raider), 120 * Tps, "the raider is killed");
        Assert.NotNull(sim.Buildings.Get(far.Id));
        RunUntil(sim, () => army.Target == 0, 2 * Tps, "the town is clear");
        RunUntil(sim, () => army.Members.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 120 * Tps,
            "the army is back at its post");
        Assert.Equal(ArmyGoal.DefendTowns, army.Goal);
    }

    [Fact]
    public void AnArmyDefendingTheTownsLeavesEnemiesOutsideThemAlone()
    {
        var (sim, hall, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.DefendTowns, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");

        // Out in the open, well clear of the town: not a raid, so the army stays put.
        int wanderer = sim.SpawnUnit(1, "spearman", 70, 70);
        Assert.True(hall.ColumnDistance(70, 70) > ArmySystem.DefendRadius);
        sim.Run(15 * Tps);
        Assert.Equal(0, army.Target);
        Assert.True(sim.Units.Exists(wanderer));
        Assert.All(men, id => Assert.True(Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)));
    }

    [Fact]
    public void AnArmyDefendingTheTownsKeepsToTheTownItDefendsUntilItIsClear()
    {
        var (sim, home, men) = Home(6);
        var far = Place(sim, 0, "town_hall", 96, 96);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.DefendTowns, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");

        int first = sim.SpawnUnit(1, "spearman", 104, 90);
        RunUntil(sim, () => army.Target == far.Id, 2 * Tps, "the army answers the raid on the far town");
        sim.Run(3 * Tps);

        // A second raid on the home town, nearer the army: it still sees the first one off before turning back.
        int second = sim.SpawnUnit(1, "spearman", 6, 30);
        Assert.True(home.ColumnDistance(6, 30) <= ArmySystem.DefendRadius);
        sim.Run(3 * Tps);
        Assert.Equal(far.Id, army.Target);
        RunUntil(sim, () => !sim.Units.Exists(first), 120 * Tps, "the first raider is killed");
        RunUntil(sim, () => army.Target == home.Id, 2 * Tps, "then it turns to the home town");
        RunUntil(sim, () => !sim.Units.Exists(second), 120 * Tps, "the second raider is killed");
    }

    /// <summary>Spawns player 0's caravan at (x, z), sturdy enough to last until the army comes.</summary>
    private static int Caravan(Simulation sim, int x, int z, string def = "caravan")
    {
        int id = sim.SpawnUnit(0, def, x, z);
        sim.Units.Hp[I(sim, id)] = 2000;
        return id;
    }

    [Fact]
    public void AnArmyGuardingTheCaravansAnswersAnAttackOnOneAndGoesBackToItsPost()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.GuardCaravans, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");
        Assert.Equal(0, army.Target);

        int cart = Caravan(sim, 62, 44, "cart");
        int raider = sim.SpawnUnit(1, "spearman", 70, 48);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { raider }, cart));
        RunUntil(sim, () => army.Target == cart, 3 * Tps, "the army answers the attack on the cart");
        RunUntil(sim, () => !sim.Units.Exists(raider), 120 * Tps, "the raider is killed");
        Assert.True(sim.Units.Exists(cart));
        RunUntil(sim, () => army.Target == 0, 2 * Tps, "the cart is clear");
        RunUntil(sim, () => army.Members.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 120 * Tps,
            "the army is back at its post");
        Assert.Equal(ArmyGoal.GuardCaravans, army.Goal);
    }

    [Fact]
    public void AnArmyGuardingTheCaravansLeavesThoseOutOfReachAndEnemiesAwayFromThemAlone()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.GuardCaravans, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");

        // A caravan far beyond the post's reach under attack, and an enemy in reach that is near no caravan.
        int far = Caravan(sim, 110, 110);
        int raider = sim.SpawnUnit(1, "spearman", 114, 110);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { raider }, far));
        int near = Caravan(sim, 40, 64);
        int wanderer = sim.SpawnUnit(1, "spearman", 64, 40);
        Assert.True((64 - 40) * (64 - 40) + (40 - 64) * (40 - 64) > ArmySystem.EscortRadius * ArmySystem.EscortRadius);
        sim.Run(10 * Tps);
        Assert.Equal(0, army.Target);
        Assert.True(sim.Units.Exists(wanderer));
        Assert.True(sim.Units.Exists(near));
        Assert.All(men, id => Assert.True(Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)));
    }

    [Fact]
    public void AnArmyGuardingTheCaravansKeepsToTheOneItGuardsUntilItIsClear()
    {
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.GuardCaravans, 50, 50);
        RunUntil(sim, () => men.All(id => Within(sim, id, 50, 50, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");

        int first = Caravan(sim, 84, 60);
        int firstRaider = sim.SpawnUnit(1, "spearman", 90, 60);
        RunUntil(sim, () => army.Target == first, 3 * Tps, "the army answers the attack on the first caravan");
        sim.Run(3 * Tps);

        // An attack on a second caravan, nearer the army: it still sees the first one off before turning to it.
        var (px, pz) = (army.PosX, army.PosZ);
        int second = Caravan(sim, px - 14, pz);
        int secondRaider = sim.SpawnUnit(1, "spearman", px - 20, pz);
        sim.Run(3 * Tps);
        Assert.Equal(first, army.Target);
        RunUntil(sim, () => !sim.Units.Exists(firstRaider), 120 * Tps, "the first raider is killed");
        RunUntil(sim, () => army.Target == second, 2 * Tps, "then it turns to the second caravan");
        RunUntil(sim, () => !sim.Units.Exists(secondRaider), 120 * Tps, "the second raider is killed");
        Assert.True(sim.Units.Exists(first) && sim.Units.Exists(second));
    }

    /// <summary>Makes the soldiers sturdy enough to see a pack off without going home to heal.</summary>
    private static void Tough(Simulation sim, int[] ids)
    {
        foreach (int id in ids) sim.Units.Hp[I(sim, id)] = 100000;
    }

    private static Lair Den(Simulation sim, string monster, int x, int z) =>
        sim.Monsters.Place(sim.Content.Unit(monster), x, z) ?? throw new InvalidOperationException($"no ground for the {monster}'s den");

    [Fact]
    public void AnArmyClearingTheLairsClearsOneNearItsPostAndGoesBackToIt()
    {
        var (sim, _, men) = Home(6);
        Tough(sim, men);
        var army = Form(sim, men);
        var lair = Den(sim, "wolf", 60, 50);
        Assert.True((60 - 30) * (60 - 30) + (50 - 30) * (50 - 30) <= ArmySystem.HuntReach * ArmySystem.HuntReach);
        Goal(sim, army, ArmyGoal.ClearLairs, 30, 30);
        RunUntil(sim, () => army.Target == lair.Id, 3 * Tps, "the army goes after the lair");
        RunUntil(sim, () => lair.Cleared, 180 * Tps, "the army clears the lair");
        Assert.Equal(0, lair.Pack.Count);
        Assert.Equal(0, lair.ClearedBy);
        RunUntil(sim, () => army.Target == 0, 2 * Tps, "nothing is left to clear");
        RunUntil(sim, () => army.Members.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 120 * Tps,
            "the army is back at its post");
        Assert.Equal(ArmyGoal.ClearLairs, army.Goal);
    }

    [Fact]
    public void AnArmyClearingTheLairsLeavesThoseOutOfReachAndThoseNotYetFoundAlone()
    {
        // Out of reach of the post.
        var (sim, _, men) = Home(6);
        var army = Form(sim, men);
        var far = Den(sim, "wolf", 110, 110);
        Goal(sim, army, ArmyGoal.ClearLairs, 30, 30);
        RunUntil(sim, () => men.All(id => Within(sim, id, 30, 30, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets to its post");
        sim.Run(10 * Tps);
        Assert.Equal(0, army.Target);
        Assert.False(far.Cleared);
        Assert.Equal(4, far.Pack.Count);

        // In reach, but in fog the player has never seen: left alone until found.
        var fogged = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        fogged.Fog = true;
        Place(fogged, 0, "town_hall", 10, 10);
        var ids = new int[6];
        for (int k = 0; k < ids.Length; k++) ids[k] = fogged.SpawnUnit(0, "spearman", 26 + k % 3 * 2, 26 + k / 3 * 2);
        Tough(fogged, ids);
        var hidden = Den(fogged, "wolf", 64, 56);
        var fogArmy = Form(fogged, ids);
        Goal(fogged, fogArmy, ArmyGoal.ClearLairs, 30, 30);
        fogged.Run(10 * Tps);
        Assert.Equal(Sight.Unseen, fogged.Vision.At(0, hidden.X, hidden.Z));
        Assert.Equal(0, fogArmy.Target);
        Assert.False(hidden.Cleared);

        // A scout that sees the den finds it: then the army goes after it.
        int scout = fogged.SpawnUnit(0, "spearman", 60, 52);
        fogged.Units.Hp[I(fogged, scout)] = 100000;
        RunUntil(fogged, () => fogArmy.Target == hidden.Id, 5 * Tps, "the army goes after the lair once it is found");
    }

    [Fact]
    public void AnArmyClearingTheLairsKeepsToTheLairItClearsUntilItIsClear()
    {
        var (sim, _, men) = Home(6);
        Tough(sim, men);
        var army = Form(sim, men);
        var first = Den(sim, "wolf", 70, 30);
        Goal(sim, army, ArmyGoal.ClearLairs, 30, 30);
        RunUntil(sim, () => army.Target == first.Id, 3 * Tps, "the army goes after the first lair");
        RunUntil(sim, () => army.PosX >= 44, 60 * Tps, "the army is on its way");

        // A second lair turns up nearer the army than the first: it still clears the first before turning to it.
        var second = Den(sim, "boar", army.PosX - 2, army.PosZ + 18);
        Assert.True(Dist(army.PosX, army.PosZ, second.X, second.Z) < Dist(army.PosX, army.PosZ, first.X, first.Z));
        sim.Run(3 * Tps);
        Assert.Equal(first.Id, army.Target);
        RunUntil(sim, () => first.Cleared, 180 * Tps, "the first lair is cleared");
        RunUntil(sim, () => army.Target == second.Id || second.Cleared, 2 * Tps, "then it turns to the second lair");
        RunUntil(sim, () => second.Cleared, 180 * Tps, "the second lair is cleared");
    }

    private static long Dist(int x0, int z0, int x1, int z1) => (long)(x1 - x0) * (x1 - x0) + (long)(z1 - z0) * (z1 - z0);

    [Fact]
    public void AnArmyClearingTheLairsKnocksANestsTotemDown()
    {
        var (sim, _, men) = Home(8);
        Tough(sim, men);
        var army = Form(sim, men);
        var nest = Den(sim, "giant_hornet", 60, 48);
        var totem = sim.Monsters.TotemOf(nest);
        Assert.NotNull(totem);
        Goal(sim, army, ArmyGoal.ClearLairs, 30, 30);
        RunUntil(sim, () => army.Target == nest.Id, 3 * Tps, "the army goes after the nest");
        RunUntil(sim, () => nest.Cleared, 240 * Tps, "the army knocks the hive down");
        Assert.True(sim.Monsters.TotemDown(nest));
        Assert.Null(sim.Buildings.Get(totem!.Id));
    }

    [Fact]
    public void ABuildingRalliedToTheArmySendsItsRecruitsOutToIt()
    {
        var (sim, hall, men) = Home(4);
        hall.Stock[(int)Good.Food] = hall.Stock[(int)Good.Wood] = hall.Stock[(int)Good.Stone] = hall.Stock[(int)Good.Iron] = 2000;
        var barracks = Place(sim, 0, "barracks", 10, 30);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.Hold, 90, 90);
        RunUntil(sim, () => men.All(id => Within(sim, id, 90, 90, ArmySystem.HoldRadius + 3)), 90 * Tps, "the army gets there");

        sim.Schedule(sim.Tick, new ArmyRallyCommand(0, barracks.Id, army.Id));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "spearman"));
        sim.Step();
        Assert.Equal(army.Id, barracks.RallyArmy);
        RunUntil(sim, () => army.Count == 5, 120 * Tps, "a recruit joins the army");
        int recruit = army.Members.Single(id => !men.Contains(id));
        Assert.False(army.InBody(recruit));
        RunUntil(sim, () => army.InBody(recruit) && Within(sim, recruit, 90, 90, ArmySystem.GatherRadius), 90 * Tps, "the recruit reaches the army");

        // A rally point takes the army's place.
        sim.Schedule(sim.Tick, new RallyCommand(0, barracks.Id, 30, 30));
        sim.Step();
        Assert.Equal(0, barracks.RallyArmy);
    }

    [Fact]
    public void HurtSoldiersGoHomeToHealAndComeBack()
    {
        var (sim, hall, men) = Home(4);
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.Hold, 90, 40);
        RunUntil(sim, () => men.All(id => Within(sim, id, 90, 40, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets there");

        int hurt = men[0];
        sim.Units.Hp[I(sim, hurt)] = 10;
        RunUntil(sim, () => army.Healing(hurt), 2 * Tps, "the hurt soldier leaves the army's body");
        RunUntil(sim, () => hall.ColumnDistance(At(sim, hurt).X, At(sim, hurt).Z) <= CombatSystem.HomeRadius, 60 * Tps, "it gets home");
        Assert.True(army.Healing(hurt));

        sim.Units.Hp[I(sim, hurt)] = sim.MaxHpOf(I(sim, hurt));
        RunUntil(sim, () => !army.Healing(hurt), 2 * Tps, "healed, it is fit again");
        RunUntil(sim, () => army.InBody(hurt) && Within(sim, hurt, 90, 40, ArmySystem.HoldRadius + 3), 60 * Tps, "it comes back");
    }

    [Fact]
    public void AnArmyFallsBackWhenWeakAndGoesOutAgainOnceFit()
    {
        var (sim, hall, men) = Home(4);
        var army = Form(sim, men);
        sim.Schedule(sim.Tick, new ArmySetupCommand(0, army.Id, true, UnitStance.Hold, 50));
        Goal(sim, army, ArmyGoal.Hold, 90, 40);
        Assert.Equal((UnitStance.Hold, 50), (army.Stance, army.FallBack));
        RunUntil(sim, () => men.All(id => Within(sim, id, 90, 40, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets there");
        Assert.All(men, id => Assert.Equal(UnitStance.Hold, sim.Units.Stance[I(sim, id)]));

        foreach (int id in men) sim.Units.Hp[I(sim, id)] = sim.MaxHpOf(I(sim, id)) * 45 / 100; // hurt, not badly
        RunUntil(sim, () => army.State == ArmyState.FallingBack, 2 * Tps, "the army falls back");
        RunUntil(sim, () => men.All(id => hall.ColumnDistance(At(sim, id).X, At(sim, id).Z) <= CombatSystem.HomeRadius), 60 * Tps, "it gets home");

        foreach (int id in men) sim.Units.Hp[I(sim, id)] = sim.MaxHpOf(I(sim, id));
        RunUntil(sim, () => army.State == ArmyState.Advancing, 2 * Tps, "fit again, it goes out");
        RunUntil(sim, () => men.All(id => Within(sim, id, 90, 40, ArmySystem.HoldRadius + 3)), 60 * Tps, "back at its place");
    }

    [Fact]
    public void BattleCallsChargeRetreatAndUseAbilities()
    {
        var (sim, hall, men) = Home(4);
        sim.SetFaction(0, "settlers");
        sim.Economy.Grant(0, sim.Content.Tech("settler_march"));
        var army = Form(sim, men);
        Goal(sim, army, ArmyGoal.Hold, 60, 60);
        RunUntil(sim, () => men.All(id => Within(sim, id, 60, 60, ArmySystem.HoldRadius + 3)), 60 * Tps, "the army gets there");

        // Retreat: home without fighting, and it stays there.
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, army.Id, ArmyCall.Retreat));
        sim.Step();
        Assert.Equal(ArmyState.Retreating, army.State);
        Assert.All(men, id => Assert.Equal(UnitOrder.Move, sim.Units.Order[I(sim, id)]));
        RunUntil(sim, () => men.All(id => hall.ColumnDistance(At(sim, id).X, At(sim, id).Z) <= CombatSystem.HomeRadius), 60 * Tps, "it gets home");
        sim.Run(10 * Tps);
        Assert.All(men, id => Assert.True(hall.ColumnDistance(At(sim, id).X, At(sim, id).Z) <= CombatSystem.HomeRadius));

        // Charge: at the nearest enemy in reach, and the goal is back on.
        int foe = sim.SpawnUnit(1, "spearman", 40, 40);
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, army.Id, ArmyCall.Charge));
        sim.Step();
        Assert.Equal(ArmyState.Advancing, army.State);
        Assert.All(men, id => Assert.Equal(CombatOrder.AttackMove, sim.Units.Combat[I(sim, id)]));
        RunUntil(sim, () => !sim.Units.Exists(foe), 60 * Tps, "the charge kills the enemy");

        // Abilities: the soldiers that can go on a forced march do.
        sim.Schedule(sim.Tick, new ArmyCallCommand(0, army.Id, ArmyCall.Abilities));
        sim.Step();
        Assert.All(army.Members, id => Assert.True(sim.Combat.OnForcedMarch(I(sim, id))));
    }

    [Fact]
    public void ArmyCommandsGoThroughTheLogAndArmiesReplayTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmyCommand(0, new[] { 1, 2 }, 0));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.GuardRoad, 10, 10, 40, 10));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.AttackTown, 90, 40));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.DefendTowns, 30, 30));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.GuardCaravans, 50, 40));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.ClearLairs, 60, 20));
        log.Add(2, new ArmyGoalCommand(0, 1, ArmyGoal.TakeSites, 40, 90));
        log.Add(3, new ArmySetupCommand(0, 1, false, UnitStance.Retreat, 30));
        log.Add(4, new ArmyCallCommand(0, 1, ArmyCall.Abilities));
        log.Add(5, new ArmyRallyCommand(0, 4, 1));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var (sim, _, men) = Home(6);
            sim.Schedule(0, new ArmyCommand(0, men, 0));
            sim.Schedule(1, new ArmyGoalCommand(0, 1, ArmyGoal.Hold, 80, 80));
            sim.SpawnUnit(1, "spearman", 70, 70);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());

        ulong PlayLairs()
        {
            var (sim, _, men) = Home(6);
            Den(sim, "wolf", 60, 50);
            sim.Schedule(0, new ArmyCommand(0, men, 0));
            sim.Schedule(1, new ArmyGoalCommand(0, 1, ArmyGoal.ClearLairs, 30, 30));
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(PlayLairs(), PlayLairs());
    }
}
