using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>A governor's town defence: a town guard of spare soldiers, an alarm that gathers it, and calls for help.</summary>
public class TownDefenceTests
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Player 0's town hall at (20, 20) (7 by 7, its middle at (23, 23)) on a flat 96 by 96 map, with a governor of that focus.</summary>
    private static (Simulation Sim, Building Hall) Town(GovernorFocus focus, int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, 3));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 20) ?? throw new InvalidOperationException();
        hall.Stock[(int)Good.Food] = 300;
        sim.Schedule(0, new GovernCommand(0, hall.Id, focus));
        return (sim, hall);
    }

    private static int[] Spawn(Simulation sim, int owner, string def, int n, int x, int z) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(owner, def, x + k % 4, z + k / 4)).ToArray();

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static bool Guarding(Simulation sim, int id) => sim.Units.Exists(id) && sim.Combat.TownGuard(I(sim, id));

    [Fact]
    public void TheGovernorHandsSpareSoldiersInTheTownToItsTownGuardUpToItsTarget()
    {
        var (sim, hall) = Town(GovernorFocus.Defence);
        var idle = Spawn(sim, 0, "spearman", 10, 30, 30);
        sim.Run(5 * Tps);
        Assert.Equal(AutomationSystem.GuardTarget(GovernorFocus.Defence), sim.Combat.TownGuardCount(hall));
        Assert.Equal(8, idle.Count(g => Guarding(sim, g)));
        // The two left over stand idle as before.
        Assert.Equal(2, idle.Count(g => sim.Units.Combat[I(sim, g)] == CombatOrder.Auto));
    }

    [Fact]
    public void SoldiersThePlayerCannotSpareAreLeftAlone()
    {
        var (sim, hall) = Town(GovernorFocus.Defence);
        var army = Spawn(sim, 0, "spearman", 3, 30, 30);
        sim.Schedule(0, new ArmyCommand(0, army, 0));
        int holding = sim.SpawnUnit(0, "spearman", 32, 34);
        sim.Units.Stance[I(sim, holding)] = UnitStance.Hold;
        int far = sim.SpawnUnit(0, "spearman", 70, 70); // outside the town
        sim.Run(5 * Tps);
        Assert.Equal(0, sim.Combat.TownGuardCount(hall));
        Assert.DoesNotContain(army.Append(holding).Append(far), g => Guarding(sim, g));
    }

    [Fact]
    public void TownDefenceCanBeTurnedOff()
    {
        var (sim, hall) = Town(GovernorFocus.Defence);
        sim.Schedule(0, new TownDefenceCommand(0, hall.Id, false));
        Spawn(sim, 0, "spearman", 4, 30, 30);
        sim.Run(5 * Tps);
        Assert.True(hall.TownDefenceOff);
        Assert.Equal(0, sim.Combat.TownGuardCount(hall));

        sim.Schedule(sim.Tick, new TownDefenceCommand(0, hall.Id, true));
        sim.Run(5 * Tps);
        Assert.Equal(4, sim.Combat.TownGuardCount(hall));
    }

    [Fact]
    public void TheAlarmGathersTheTownGuardOnTheSideTheEnemyComesFrom()
    {
        var (sim, hall) = Town(GovernorFocus.Army);
        var guards = Spawn(sim, 0, "spearman", 4, 22, 30);
        sim.Run(5 * Tps);
        Assert.Equal(4, sim.Combat.TownGuardCount(hall));
        Assert.Equal(0, hall.AlarmUntil);

        // An enemy soldier holding its ground 35 columns east: beyond the town, within the governor's watch.
        int enemy = sim.SpawnUnit(1, "spearman", 23 + 35, 23);
        sim.Units.Stance[I(sim, enemy)] = UnitStance.Hold;
        sim.Run(20 * Tps);
        Assert.True(hall.AlarmUntil > sim.Tick);
        Assert.Equal(58, hall.AlarmX);
        // Every guard stands on the east side of the town, at the ring of its rounds, and none went out after the enemy.
        foreach (int g in guards)
        {
            int x = sim.Units.X[I(sim, g)].FloorToInt();
            Assert.InRange(x, hall.MaxX + CombatSystem.RoundOut - 3, hall.MaxX + CombatSystem.RoundOut + 3);
        }
        Assert.Equal(80, sim.Units.Hp[I(sim, enemy)]);

        // The enemy gone off, the alarm runs out and the guard goes back to its rounds.
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { enemy }, 90, 90));
        sim.Run(AutomationSystem.AlarmTicks + 30 * Tps);
        Assert.True(hall.AlarmUntil <= sim.Tick);
    }

    [Fact]
    public void AnOutmatchedTownCallsSpareSoldiersNearbyToHelpAndAlertsThePlayer()
    {
        var (sim, hall) = Town(GovernorFocus.Growth);
        int guard = sim.SpawnUnit(0, "spearman", 24, 30);
        // Spare soldiers 40 columns off, out of the town, and one beyond the help's reach.
        var helpers = Spawn(sim, 0, "spearman", 4, 63, 23);
        int beyond = sim.SpawnUnit(0, "spearman", 23 + AutomationSystem.HelpReach + 6, 90);
        sim.Run(3 * Tps);
        Assert.True(Guarding(sim, guard));

        // A band of five enemy soldiers 30 columns south of the hall.
        var raiders = Spawn(sim, 1, "spearman", 5, 23, 53);
        foreach (int r in raiders) sim.Units.Stance[I(sim, r)] = UnitStance.Hold;
        sim.Run(3 * Tps);

        var call = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.TownNeedsHelp);
        Assert.Equal(0, call.Player);
        Assert.Equal(hall.Id, call.Subject);
        Assert.Equal(4, call.Def);
        Assert.Equal(500, call.Detail); // five spearmen against one
        foreach (int h in helpers) Assert.Equal(CombatOrder.AttackMove, sim.Units.Combat[I(sim, h)]);
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[I(sim, beyond)]);

        // It calls again only after a while.
        sim.Run(10 * Tps);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.TownNeedsHelp);
    }

    [Fact]
    public void ATownStillOutmatchedCallsThePlayersAlliesToHelp()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 96, 3));
        for (int p = 0; p < 3; p++) sim.Map.Starts.Add(new StartArea(p, 24 + 100 * p, 4, 48));
        sim.Allies.SetTeam(0, 0);
        sim.Allies.SetTeam(1, 0);
        sim.Allies.SetTeam(2, 1);
        sim.PlaceStartingBuildings();
        var hall = Assert.Single(sim.Buildings.All, b => b.Owner == 0 && b.Active && b.Def.Kind == BuildingKind.TownHall);
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        // Its own soldiers out of the town but near enough to see off two raiders: no call on the allies.
        Spawn(sim, 0, "spearman", 4, hall.X + 40, hall.Z);
        sim.Run(3 * Tps);
        var two = Spawn(sim, 2, "spearman", 2, hall.X + 3, hall.Z + 26);
        foreach (int r in two) sim.Units.Stance[I(sim, r)] = UnitStance.Hold;
        sim.Run(3 * Tps);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.TownNeedsHelp);
        Assert.DoesNotContain(sim.Events.All, e => e.Kind == GameEventKind.AllyCalled);

        // A band of twelve: more than all its soldiers can see off, so its allies are called to the town.
        var band = Spawn(sim, 2, "spearman", 12, hall.X + 3, hall.Z + 28);
        foreach (int r in band) sim.Units.Stance[I(sim, r)] = UnitStance.Hold;
        sim.Run(AutomationSystem.HelpTicks + 3 * Tps);
        var call = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.AllyCalled);
        Assert.Equal(1, call.Player); // to the ally
        Assert.Equal(0, call.Subject); // from player 0
        Assert.Equal((int)AllyCallKind.Help, call.Def);
        Assert.Equal((hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2), (call.X, call.Z));
        // Not again for a while, though it still calls its own soldiers.
        sim.Run(AutomationSystem.HelpTicks + Tps);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.AllyCalled);
    }

    [Fact]
    public void TownDefenceOrdersAreLogged()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 town-defence 0 12 off\n");
        Assert.Equal(new TownDefenceCommand(0, 12, false), log.Commands[0].Command);
        Assert.Contains("5 town-defence 0 12 off", log.ToString());
    }
}
