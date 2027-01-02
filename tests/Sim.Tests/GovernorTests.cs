using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Town governors: a town hall run to a chosen focus, through the orders a player could give.</summary>
public class GovernorTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));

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

    /// <summary>
    /// Runs the match for <paramref name="ticks"/> while player 0 does what the research alerts recommend (issue
    /// #329): each recommended tech is researched on the next tick. Those orders go into <paramref name="given"/>
    /// if one is passed, so a replay can give them again.
    /// </summary>
    internal static void RunFollowingAdvice(Simulation sim, int ticks, List<(long Tick, Command Command)>? given = null)
    {
        long seen = sim.Events.NextSeq - 1;
        for (int t = 0; t < ticks; t++)
        {
            sim.Step();
            foreach (var e in sim.Events.After(seen, 0))
            {
                if (e.Kind != GameEventKind.ResearchRecommended) continue;
                var order = new ResearchCommand(0, sim.Content.Techs[e.Def].Id);
                sim.Schedule(sim.Tick, order);
                given?.Add((sim.Tick, order));
            }
            seen = sim.Events.NextSeq - 1;
        }
    }

    /// <summary>Player 0's town hall at (20, 20) on a flat map with goods in it.</summary>
    private static (Simulation Sim, Building Hall) Town(int wood = 300, int food = 300)
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Food] = food;
        hall.Stock[(int)Good.Stone] = 100;
        return (sim, hall);
    }

    private static int Count(Simulation sim, int owner, BuildingKind kind, bool built = false) =>
        sim.Buildings.All.Count(b => b.Owner == owner && b.Def.Kind == kind && !b.Planned && (!built || b.Active));

    [Fact]
    public void AGovernorIsSetOnlyOnThePlayersOwnTownHall()
    {
        var (sim, hall) = Town();
        var store = Place(sim, 0, "storehouse", 40, 40);
        sim.Schedule(0, new GovernCommand(1, hall.Id, GovernorFocus.Army)); // not theirs
        sim.Schedule(0, new GovernCommand(0, store.Id, GovernorFocus.Army)); // not a town hall
        sim.Step();
        Assert.Equal(GovernorFocus.None, hall.Governor);
        Assert.Equal(GovernorFocus.None, store.Governor);

        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Step();
        Assert.Equal(GovernorFocus.Defence, hall.Governor);
        ulong governed = sim.StateHash();
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Step();
        Assert.Equal(GovernorFocus.None, hall.Governor);
        Assert.NotEqual(governed, sim.StateHash());
    }

    [Fact]
    public void IdleWorkersInTheSettlementAreMadeAutomaticButHeldOnesAreLeftAlone()
    {
        var (sim, hall) = Town();
        int near = sim.SpawnUnit(0, "worker", 30, 30);
        int held = sim.SpawnUnit(0, "worker", 31, 30);
        int far = sim.SpawnUnit(0, "worker", 60, 60); // beyond the settlement
        sim.Schedule(0, new MoveCommand(0, new[] { held }, 32, 32)); // the player's own order holds it
        sim.Run(5 * Tps);
        Assert.False(sim.Units.Auto[sim.Units.IndexOf(near)]);

        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(AutomationSystem.GovernTicks + 1);
        Assert.True(sim.Units.Auto[sim.Units.IndexOf(near)]);
        Assert.False(sim.Units.Auto[sim.Units.IndexOf(held)]);
        Assert.False(sim.Units.Auto[sim.Units.IndexOf(far)]);
    }

    [Fact]
    public void TheHallTrainsWorkersUpToTheFocusTarget()
    {
        var (sim, hall) = Town(food: 5000);
        Place(sim, 0, "house", 40, 20);
        Place(sim, 0, "house", 40, 26);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Army));
        int target = AutomationSystem.WorkerTarget(GovernorFocus.Army);
        int Workers() => Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Role == UnitRole.Worker);
        RunUntil(sim, () => Workers() >= target, 10 * 60 * Tps, "the workers to be trained");
        sim.Run(60 * Tps);
        Assert.Equal(target, Workers());
    }

    [Fact]
    public void AHouseGoesUpBeforeHousingRunsOut()
    {
        var (sim, hall) = Town();
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
        int housing = sim.Economy.Housing(0);
        for (int k = 4; k < housing - AutomationSystem.HouseHeadroom + 1; k++) sim.SpawnUnit(0, "spearman", 10 + k % 10, 40 + k / 10);
        Assert.Equal(0, Count(sim, 0, BuildingKind.House));
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(AutomationSystem.GovernTicks + 1);
        Assert.Equal(1, Count(sim, 0, BuildingKind.House));
        RunUntil(sim, () => Count(sim, 0, BuildingKind.House, built: true) == 1, 3 * 60 * Tps, "the automatic workers to build it");
        Assert.True(sim.Economy.Housing(0) > housing);
    }

    [Fact]
    public void OnlyOneSiteGoesUpAtATime()
    {
        var (sim, hall) = Town(wood: 2000);
        for (int k = 0; k < 2; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        for (int t = 0; t < 60 * Tps; t++)
        {
            sim.Step();
            Assert.True(sim.Buildings.All.Count(b => b.Owner == 0 && b.State == BuildingState.Site) <= 1, $"two sites at tick {sim.Tick}");
        }
    }

    [Fact]
    public void ADefenceGovernorPutsAWatchtowerAtEachCornerAndResearchesAndTrainsArchers()
    {
        var (sim, hall) = Town(wood: 3000, food: 3000);
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        RunFollowingAdvice(sim, 12 * 60 * Tps);
        Assert.Equal(4, Count(sim, 0, BuildingKind.Tower, built: true));
        // One barracks, and a War town (AutomationSystem.GovernorSpeciality.cs) may have grown a second by now.
        Assert.InRange(Count(sim, 0, BuildingKind.Barracks, built: true), 1, 2);
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        var corners = sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsTower)
            .Select(b => (Math.Sign(b.X + b.Def.SizeX / 2 - cx), Math.Sign(b.Z + b.Def.SizeZ / 2 - cz))).ToHashSet();
        Assert.Equal(4, corners.Count);
        Assert.DoesNotContain(corners, c => c.Item1 == 0 || c.Item2 == 0);

        RunFollowingAdvice(sim, 2 * 60 * Tps);
        var soldiers = Enumerable.Range(0, sim.Units.Count)
            .Where(i => sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Role != UnitRole.Worker)
            .Select(i => sim.Content.Units[sim.Units.Def[i]].Id).ToList();
        // Spearmen hold the town until archery is researched (the player, as the alerts recommend); then archers.
        Assert.True(sim.Economy.HasTech(0, sim.Content.Tech("archery")));
        Assert.All(soldiers, id => Assert.Contains(id, new[] { "archer", "spearman" }));
        Assert.True(soldiers.Count(id => id == "archer") > soldiers.Count / 2, string.Join(",", soldiers));
    }

    /// <summary>
    /// Fails if any two of the player's buildings would come within a column of each other once both had grown
    /// as the governor plans (the gap an upgrade that grows needs).
    /// </summary>
    private static void AssertRoomToGrow(Simulation sim, int owner)
    {
        var mine = sim.Buildings.All.Where(b => b.Owner == owner && !b.Def.IsWall).ToList();
        foreach (var a in mine)
        foreach (var b in mine)
        {
            if (a.Id >= b.Id) continue;
            var (ax0, az0, ax1, az1) = AutomationSystem.Grown(a.Def, a.X, a.Z);
            var (bx0, bz0, bx1, bz1) = AutomationSystem.Grown(b.Def, b.X, b.Z);
            bool close = ax0 - 1 <= bx1 && ax1 + 1 >= bx0 && az0 - 1 <= bz1 && az1 + 1 >= bz0;
            Assert.False(close, $"{a.Def.Id} at ({a.X}, {a.Z}) and {b.Def.Id} at ({b.X}, {b.Z}) leave no room to grow");
        }
    }

    [Fact]
    public void TheGovernorLeavesTheTownHallRoomToBeUpgradedToACastleKeep()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 32, 64, 3)); // tall enough for a castle keep
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Wood] = 5000;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = 2000;
        hall.Stock[(int)Good.Iron] = 100;
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 18 + k, 32);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        RunUntil(sim, () => Count(sim, 0, BuildingKind.Tower, built: true) == 4 && Count(sim, 0, BuildingKind.House, built: true) >= 2,
            15 * 60 * Tps, "houses, a barracks and four watchtowers");
        AssertRoomToGrow(sim, 0);

        // The hall is upgraded twice where it stands: to a great hall, then (with masonry) a castle keep.
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Economy.Grant(0, sim.Content.Tech("masonry"));
        var workers = Enumerable.Range(0, sim.Units.Count)
            .Where(i => sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Role == UnitRole.Worker)
            .Select(i => sim.Units.Id[i]).ToArray();
        foreach (var next in new[] { "great_hall", "castle_keep" })
        {
            sim.Step();
            Assert.Equal(PlaceResult.Ok, sim.Economy.CanUpgrade(hall));
            sim.Schedule(sim.Tick, new UpgradeCommand(0, workers, hall.Id));
            RunUntil(sim, () => hall.Def.Id == next && hall.Upgrade == null, 10 * 60 * Tps, $"the {next}");
        }
    }

    [Fact]
    public void TheFirstWatchtowersFaceTheLandNotTheSea()
    {
        // The hall's middle is at (48, 48); east of column 62 is sea, so the eastern corners face mostly water.
        var w = TestWorlds.Flat(96, 16, 96, 3);
        TestWorlds.Box(w, 63, 1, 0, 95, 3, 95, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        var hall = Place(sim, 0, "town_hall", 45, 45);
        hall.Stock[(int)Good.Wood] = 3000;
        hall.Stock[(int)Good.Food] = 3000;
        hall.Stock[(int)Good.Stone] = 500;
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "worker", 43 + k, 55);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        int cx = hall.X + hall.Def.SizeX / 2;
        var towers = new List<int>(); // the side (west -1, east 1) of each tower, in the order they were placed
        RunUntil(sim, () =>
        {
            foreach (var b in sim.Buildings.All)
                if (b.Owner == 0 && b.Def.IsTower && !b.Planned && !towers.Contains(b.Id)) towers.Add(b.Id);
            return towers.Count >= 3;
        }, 12 * 60 * Tps, "three watchtowers");
        int Side(int id) { var b = sim.Buildings.Get(id)!; return Math.Sign(b.X + b.Def.SizeX / 2 - cx); }
        Assert.Equal(-1, Side(towers[0]));
        Assert.Equal(-1, Side(towers[1]));
        Assert.Equal(1, Side(towers[2])); // the sea side still gets its towers, last
    }

    [Fact]
    public void TakingTheGovernorAwayStopsItsOrders()
    {
        var (sim, hall) = Town();
        sim.SpawnUnit(0, "worker", 30, 30);
        var given = new List<(long Tick, Command Command)>();
        sim.Automation.Record = given;
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        RunUntil(sim, () => given.Any(g => g.Command is TrainCommand), 10 * Tps, "the governor to train a worker");
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Step();
        given.Clear();
        sim.Run(60 * Tps);
        Assert.DoesNotContain(given, g => g.Command is TrainCommand or BuildCommand or AutomateCommand);
    }

    /// <summary>
    /// From a generated region's real start (a town hall with the starting goods and five workers) the player
    /// gives the hall a governor and researches farming, then for ten minutes gives no orders but the research
    /// the alerts recommend (see <see cref="RunFollowingAdvice"/>). With a replay, those come from it instead.
    /// </summary>
    private static (Simulation Sim, List<(long Tick, Command Command)> Given) RunGoverned(GovernorFocus focus, int minutes,
        bool automation = true, List<(long Tick, Command Command)>? replay = null)
    {
        var sim = new Simulation(1234, 512, 64, 512);
        sim.PlaceStartingBuildings();
        var start = sim.Map.Starts[0];
        var hall = Assert.Single(sim.Buildings.All, b => b.Owner == 0);
        for (int k = 0; k < 5; k++) sim.SpawnUnit(0, "worker", start.X - 2 + k, hall.MaxZ + 2);
        sim.Schedule(0, new GovernCommand(0, hall.Id, focus));
        sim.Schedule(0, new ResearchCommand(0, "farming"));
        var given = new List<(long, Command)>();
        sim.Automation.Enabled = automation;
        sim.Automation.Record = given;
        if (replay != null)
        {
            foreach (var (tick, cmd) in replay) sim.Schedule(tick, cmd);
            sim.Run(minutes * 60 * Tps);
        }
        else RunFollowingAdvice(sim, minutes * 60 * Tps, given);
        return (sim, given);
    }

    [Fact]
    public void AGrowthGovernorGrowsATownWithNoOtherOrders()
    {
        var (sim, given) = RunGoverned(GovernorFocus.Growth, 10);
        int people = sim.Economy.Population(0);
        Assert.InRange(people, AutomationSystem.WorkerTarget(GovernorFocus.Growth), 200);
        Assert.True(Count(sim, 0, BuildingKind.House, built: true) >= 2, "houses");
        Assert.True(Count(sim, 0, BuildingKind.Farm, built: true) >= 2, "farms");
        Assert.True(Count(sim, 0, BuildingKind.Storehouse) >= 1, "a storehouse");
        // With no fog it sees the other start's hall, so (in On mode) it keeps a small guard: one barracks at most.
        Assert.InRange(Count(sim, 0, BuildingKind.Barracks), 0, 1);
        Assert.InRange(Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0
            && sim.Content.Units[sim.Units.Def[i]].Role is not (UnitRole.Worker or UnitRole.Hauler)), 0, AutomationSystem.GrowthGuard);
        AssertRoomToGrow(sim, 0);
        var hall = sim.Economy.TownHall(0)!;
        // Its hall has room to grow (or is growing already: with no food piled up, a staffed town gets there by minute 10).
        Assert.True(hall.Upgrade != null || sim.Economy.CanUpgrade(hall) != PlaceResult.Blocked, "room for the hall to grow");
        Assert.Contains(given, g => g.Command is AutomateCommand);
        Assert.Contains(given, g => g.Command is TrainCommand { Unit: "worker" });
    }

    [Fact]
    public void AnArmyGovernorRaisesAMixedArmyAndReplaysTheSame()
    {
        var (sim, given) = RunGoverned(GovernorFocus.Army, 10);
        Assert.Equal(1, Count(sim, 0, BuildingKind.Barracks, built: true));
        var kinds = Enumerable.Range(0, sim.Units.Count)
            .Where(i => sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Role != UnitRole.Worker)
            .Select(i => sim.Content.Units[sim.Units.Def[i]].Role).ToList();
        Assert.True(kinds.Count >= 4, $"only {kinds.Count} soldiers");
        Assert.True(kinds.Distinct().Count() >= 2, "one kind of soldier only");
        Assert.Contains(given, g => g.Command is ResearchCommand);

        // The governor acts only through orders: replaying them with automation off ends the same.
        var (again, _) = RunGoverned(GovernorFocus.Army, 10, automation: false, replay: given);
        Assert.Equal(sim.StateHash(), again.StateHash());
    }

    [Fact]
    public void GovernorOrdersRoundTripThroughTheLog()
    {
        var log = new CommandLog { Seed = 5, SizeX = 64, SizeY = 32, SizeZ = 64, Ticks = 100 };
        log.Add(3, new GovernCommand(0, 7, GovernorFocus.Growth));
        log.Add(4, new GovernCommand(1, 2, GovernorFocus.Army));
        log.Add(5, new GovernCommand(1, 2, GovernorFocus.Defence));
        log.Add(9, new GovernCommand(0, 7, GovernorFocus.None));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, back.Commands);
        Assert.Contains("governor 1 2 defence", log.ToString());
    }

    // --- Town guard ---------------------------------------------------------------------------------

    /// <summary>Player 0's town hall at (20, 20) (7 by 7) with two spearmen guarding it, and the governor's focus.</summary>
    private static (Simulation Sim, Building Hall, int[] Guards) Guarded(GovernorFocus focus, bool fog = false)
    {
        var sim = Flat();
        if (fog) sim.Fog = true;
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Food] = 300;
        var guards = new[] { sim.SpawnUnit(0, "spearman", 23, 29), sim.SpawnUnit(0, "spearman", 24, 29) };
        sim.Schedule(0, new GovernCommand(0, hall.Id, focus));
        sim.Schedule(0, new GuardCommand(0, guards, 0, hall.Id));
        sim.Run(3 * Tps);
        return (sim, hall, guards);
    }

    /// <summary>The furthest (columns from the hall) a town guard on its rounds gets: the ring and a little over.</summary>
    private const int OnRounds = CombatSystem.RoundOut + 3;

    private static int Hp(Simulation sim, int id) => sim.Units.Exists(id) ? sim.Units.Hp[sim.Units.IndexOf(id)] : 0;

    private static int FromHall(Simulation sim, Building hall, int id)
    {
        int i = sim.Units.IndexOf(id);
        return hall.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt());
    }

    [Fact]
    public void SoldiersGuardingAGovernedHallAreItsTownGuard()
    {
        var (sim, hall, guards) = Guarded(GovernorFocus.Defence);
        foreach (int g in guards) Assert.True(sim.Combat.TownGuard(sim.Units.IndexOf(g)));
        Assert.Equal(2, sim.Combat.TownGuardCount(hall));

        // With the governor stepped off they are plain guards of the hall again.
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.None));
        sim.Step();
        foreach (int g in guards) Assert.False(sim.Combat.TownGuard(sim.Units.IndexOf(g)));
        Assert.Equal(CombatOrder.Guard, sim.Units.Combat[sim.Units.IndexOf(guards[0])]);
    }

    [Fact]
    public void TheTownGuardGoesAfterARaiderAnywhereInTheTownAndComesBack()
    {
        // A raider 19 columns from the hall: out of the guards' sight and far beyond a plain guard's reach.
        int Raid(GovernorFocus focus, out Simulation sim, out Building hall, out int[] guards)
        {
            (sim, hall, guards) = Guarded(focus);
            int raider = sim.SpawnUnit(1, "worker", 45, 23);
            sim.Units.Stance[sim.Units.IndexOf(raider)] = UnitStance.Hold;
            sim.Run(25 * Tps);
            return raider;
        }
        int plain = Raid(GovernorFocus.None, out var sim0, out _, out _);
        Assert.Equal(40, Hp(sim0, plain));

        int raider = Raid(GovernorFocus.Defence, out var sim1, out var hall, out var guards);
        Assert.False(sim1.Units.Exists(raider));
        RunUntil(sim1, () => guards.All(g => FromHall(sim1, hall, g) <= OnRounds), 30 * Tps, "the town guard to go back to its rounds");
        foreach (int g in guards) Assert.Equal(CombatOrder.Guard, sim1.Units.Combat[sim1.Units.IndexOf(g)]);
    }

    [Fact]
    public void TheTownGuardLeavesEnemiesOutsideTheTownAlone()
    {
        var (sim, hall, guards) = Guarded(GovernorFocus.Army);
        // 30 columns east of the hall: past the town's reach.
        int outsider = sim.SpawnUnit(1, "worker", 26 + CombatSystem.TownReach + 6, 23);
        sim.Run(15 * Tps);
        Assert.Equal(40, Hp(sim, outsider));
        foreach (int g in guards) Assert.True(FromHall(sim, hall, g) <= OnRounds);
    }

    [Fact]
    public void TheTownGuardGoesOnlyAfterEnemiesThePlayerCanSee()
    {
        var (sim, hall, guards) = Guarded(GovernorFocus.Defence, fog: true);
        int raider = sim.SpawnUnit(1, "worker", 45, 40);
        sim.Units.Stance[sim.Units.IndexOf(raider)] = UnitStance.Hold;
        sim.Run(10 * Tps);
        Assert.False(sim.Vision.SeesUnit(0, sim.Units.IndexOf(raider)));
        Assert.Equal(40, Hp(sim, raider));
        foreach (int g in guards) Assert.True(FromHall(sim, hall, g) <= OnRounds);

        // A scout of the player's sees the raider: the governor sends the town guard.
        sim.SpawnUnit(0, "worker", 45, 44);
        RunUntil(sim, () => !sim.Units.Exists(raider), 30 * Tps, "the town guard to cut down the raider it now sees");
    }

    // --- The town guard's watch (issue #316) -------------------------------------------------------

    [Fact]
    public void TheTownGuardWalksRoundsOfTheTownInsteadOfStandingInAGroup()
    {
        var (sim, hall, guards) = Guarded(GovernorFocus.Defence);
        var u = sim.Units;
        var seen = guards.ToDictionary(g => g, _ => new HashSet<(int, int)>());
        int furthest = 0;
        for (int t = 0; t < 60 * Tps; t++)
        {
            sim.Step();
            foreach (int g in guards)
            {
                int i = u.IndexOf(g);
                Assert.Equal(CombatOrder.Guard, u.Combat[i]);
                if (u.Order[i] == UnitOrder.Move) seen[g].Add((u.OrderX[i], u.OrderZ[i]));
                furthest = Math.Max(furthest, FromHall(sim, hall, g));
                Assert.True(FromHall(sim, hall, g) <= OnRounds, "it keeps to the town");
            }
        }
        // Each walks on round the ring, not back and forth to the hall.
        foreach (int g in guards) Assert.True(seen[g].Count >= 3, $"guard {g} walked to {seen[g].Count} points of its rounds");
        Assert.True(furthest >= CombatSystem.RoundOut - 1, "the rounds go out round the town");
        // They start at different points, so they spread round the town rather than walk as a group.
        Assert.NotEqual(u.PatrolState[u.IndexOf(guards[0])], u.PatrolState[u.IndexOf(guards[1])]);
        Assert.Equal(2, sim.Combat.TownGuardCount(hall));
    }

    [Fact]
    public void ArchersInTheTownGuardManTheTowersAndTheRestWalkRounds()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        hall.Stock[(int)Good.Food] = 300;
        var tower = Place(sim, 0, "watchtower", 33, 22);
        int posts = sim.Economy.FreePosts(tower);
        Assert.True(posts > 0);
        var archers = Enumerable.Range(0, posts + 1).Select(k => sim.SpawnUnit(0, "archer", 18 + k, 30)).ToArray();
        int spear = sim.SpawnUnit(0, "spearman", 22, 31);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Schedule(0, new GuardCommand(0, archers.Append(spear).ToArray(), 0, hall.Id));
        var u = sim.Units;
        bool OnTower(int id) => sim.Economy.WallUnder(u.IndexOf(id)) == tower;
        RunUntil(sim, () => archers.Count(OnTower) == posts, 40 * Tps, "the archers to man the tower");
        sim.Run(10 * Tps);
        Assert.Equal(posts, archers.Count(OnTower));
        Assert.False(OnTower(spear), "only those that shoot are posted");
        foreach (int g in archers.Append(spear))
        {
            Assert.True(sim.Combat.TownGuard(u.IndexOf(g)), "posted or not, it stays in the town guard");
        }
        Assert.Equal(posts + 2, sim.Combat.TownGuardCount(hall));

        // A raider comes by the tower: those on it shoot it down from up there.
        int raider = sim.SpawnUnit(1, "worker", 40, 23);
        u.Stance[u.IndexOf(raider)] = UnitStance.Hold;
        RunUntil(sim, () => !u.Exists(raider), 30 * Tps, "the town guard to cut down the raider");
        sim.Run(5 * Tps);
        Assert.Equal(posts, archers.Count(OnTower));
    }

    [Fact]
    public void AGuardHandedToTheGovernorFromATowerOfTheTownStaysUpThere()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 20, 20);
        var tower = Place(sim, 0, "watchtower", 33, 22);
        int archer = sim.SpawnUnit(0, "archer", 32, 25);
        sim.Schedule(0, new PostCommand(0, new[] { archer }, tower.Id));
        RunUntil(sim, () => sim.Economy.WallUnder(sim.Units.IndexOf(archer)) == tower, 20 * Tps, "the archer to climb the tower");
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        sim.Schedule(sim.Tick, new GuardCommand(0, new[] { archer }, 0, hall.Id));
        sim.Run(20 * Tps);
        int i = sim.Units.IndexOf(archer);
        Assert.Equal(tower, sim.Economy.WallUnder(i));
        Assert.True(sim.Combat.TownGuard(i));
    }

    [Fact]
    public void AGovernorPutsUpAQuarryWhenStoneRunsShort()
    {
        var (sim, hall) = Town(wood: 2000, food: 3000);
        hall.Stock[(int)Good.Stone] = 0;
        for (int k = 0; k < AutomationSystem.QuarryWorkers - 1; k++) sim.SpawnUnit(0, "worker", 18 + k, 30);
        Place(sim, 0, "house", 40, 20);
        Place(sim, 0, "house", 40, 26);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Army));
        sim.Run(AutomationSystem.GovernTicks * 2);
        Assert.Equal(0, Count(sim, 0, BuildingKind.Quarry)); // too few workers yet

        sim.SpawnUnit(0, "worker", 30, 30);
        RunUntil(sim, () => Count(sim, 0, BuildingKind.Quarry) == 1, 3 * 60 * Tps, "a quarry");
        var quarry = sim.Buildings.All.Single(b => b.Owner == 0 && b.Def.IsQuarry);
        Assert.Equal("quarry", quarry.Def.Id);
        RunUntil(sim, () => quarry.Active, 3 * 60 * Tps, "the quarry to be built");
        RunUntil(sim, () => sim.Economy.Stock(0, Good.Stone) > 0, 3 * 60 * Tps, "stone from the quarry");
        sim.Run(60 * Tps);
        Assert.Equal(1, Count(sim, 0, BuildingKind.Quarry)); // one is enough
    }

    [Fact]
    public void NoQuarryWhileThereIsStoneEnough()
    {
        var (sim, hall) = Town(wood: 2000, food: 3000);
        hall.Stock[(int)Good.Stone] = 10 * AutomationSystem.QuarryStone; // plenty, even after what the town spends of it
        for (int k = 0; k < AutomationSystem.QuarryWorkers + 2; k++) sim.SpawnUnit(0, "worker", 18 + k % 8, 30 + k / 8);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(60 * Tps);
        Assert.Equal(0, Count(sim, 0, BuildingKind.Quarry));
    }

    /// <summary>
    /// Player 0's town hall with its middle at (63, 63) on a 128-column flat map, with goods, a Defence governor,
    /// <see cref="AutomationSystem.WallWorkers"/> workers, a barracks and the four watchtowers already up. With
    /// <paramref name="seaFrom"/>, the map is water from that column east.
    /// </summary>
    private static (Simulation Sim, int Cx, int Cz) WalledTown(int seaFrom = 0)
    {
        var w = TestWorlds.Flat(128, 16, 128, 3);
        if (seaFrom > 0) TestWorlds.Box(w, seaFrom, 1, 0, 127, 3, 127, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        var hall = Place(sim, 0, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = 5000;
        hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.Stone] = 500;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, 0, "barracks", cx - 3, cz + 12);
        foreach (var (dx, dz) in new[] { (-1, -1), (1, -1), (-1, 1), (1, 1) })
            Place(sim, 0, "watchtower", cx + dx * AutomationSystem.TowerRing - 1, cz + dz * AutomationSystem.TowerRing - 1);
        for (int k = 0; k < AutomationSystem.WallWorkers; k++) sim.SpawnUnit(0, "worker", cx - 6 + k, cz + 6);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Defence));
        return (sim, cx, cz);
    }

    /// <summary>Player 0's walls and gates (not plans) on the ring round (cx, cz).</summary>
    private static List<Building> RingWalls(Simulation sim, int cx, int cz) =>
        sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.IsWall && !b.Planned
            && Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Z - cz)) == AutomationSystem.WallRing).ToList();

    /// <summary>The side (-1 or 1 along x or z) of the ring a wall column stands on.</summary>
    private static (int, int) SideOf(Building b, int cx, int cz)
    {
        int R = AutomationSystem.WallRing;
        if (b.Z == cz - R) return (0, -1);
        if (b.Z == cz + R) return (0, 1);
        return (Math.Sign(b.X - cx), 0);
    }

    [Fact]
    public void ADefenceGovernorWallsTheTownWithAGateInEachSide()
    {
        var (sim, cx, cz) = WalledTown();
        RunUntil(sim, () => RingWalls(sim, cx, cz).Select(b => SideOf(b, cx, cz)).Distinct().Count() == 4, 10 * 60 * Tps, "walls on every side");
        RunUntil(sim, () => RingWalls(sim, cx, cz).All(b => b.Active), 10 * 60 * Tps, "the wall to be built");
        var walls = RingWalls(sim, cx, cz);
        int side = 2 * AutomationSystem.WallRing + 1;
        Assert.Equal(4 * side - 4, walls.Count); // closed all round
        foreach (var g in walls.Where(b => b.Def.Kind == BuildingKind.Gate).GroupBy(b => SideOf(b, cx, cz)))
            Assert.Equal(AutomationSystem.WallGate, g.Count());
        Assert.Equal(4, walls.Where(b => b.Def.Kind == BuildingKind.Gate).Select(b => SideOf(b, cx, cz)).Distinct().Count());
        // Nothing else of the town stands on or beyond the wall.
        Assert.All(sim.Buildings.All.Where(b => b.Owner == 0 && !b.Def.IsWall),
            b => Assert.True(Math.Max(Math.Abs(b.X - cx), Math.Abs(b.Z - cz)) < AutomationSystem.WallRing
                && Math.Max(Math.Abs(b.MaxX - cx), Math.Abs(b.MaxZ - cz)) < AutomationSystem.WallRing, $"{b.Def.Id} at {b.X},{b.Z}"));
    }

    [Fact]
    public void TheWallGoesUpTowardTheEnemyFirst()
    {
        var (sim, cx, cz) = WalledTown();
        Place(sim, 1, "storehouse", 112, 70); // east of the town, in sight with no fog
        RunUntil(sim, () => RingWalls(sim, cx, cz).Count > 0, 10 * 60 * Tps, "the first wall");
        Assert.All(RingWalls(sim, cx, cz), b => Assert.Equal((1, 0), SideOf(b, cx, cz)));
    }

    [Fact]
    public void ASideFacingTheSeaIsLeftOpen()
    {
        var (sim, cx, cz) = WalledTown(seaFrom: 88);
        RunUntil(sim, () => RingWalls(sim, cx, cz).Select(b => SideOf(b, cx, cz)).Distinct().Count() == 3, 10 * 60 * Tps, "walls on the land sides");
        sim.Run(2 * 60 * Tps);
        Assert.DoesNotContain(RingWalls(sim, cx, cz), b => b.X == cx + AutomationSystem.WallRing);
    }
}
