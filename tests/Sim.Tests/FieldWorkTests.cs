using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Field works (see "Field works" in docs/rules.md, <c>Units/CombatSystem.FieldWorks.cs</c>): stakes, trenches,
/// barricades and camps soldiers throw up where they stand, armies and computer players digging in on their own.
/// </summary>
public class FieldWorkTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Runs until the work of kind is finished (true) or the time is up (false).</summary>
    private static bool Build(Simulation sim, int id, FieldWorkKind kind, int fx, int fz)
    {
        sim.Schedule(sim.Tick, new DigInCommand(0, new[] { id }, kind, fx, fz));
        for (int t = 0; t < 30 * Tps; t++)
        {
            sim.Step();
            if (sim.Combat.Works.Any(w => w.Kind == kind && w.Finished)) return true;
        }
        return false;
    }

    [Fact]
    public void FootSoldiersDigInButRidersMachinesAndWorkersDoNot()
    {
        var rules = ContentDb.Default.Combat.FieldWorks;
        Assert.Equal((6 * Tps, 10 * Tps, 8 * Tps, 12 * Tps), (rules.StakesTicks, rules.TrenchTicks, rules.BarricadeTicks, rules.CampTicks));
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        int archer = sim.SpawnUnit(0, "archer", 22, 20, Stand);
        int rider = sim.SpawnUnit(0, "rider", 24, 20, Stand);
        int worker = sim.SpawnUnit(0, "worker", 26, 20, Stand);
        Assert.True(sim.Combat.ReadyToDig(Index(sim, spear)));
        Assert.True(sim.Combat.ReadyToDig(Index(sim, archer)));
        Assert.False(sim.Combat.CanDig(Index(sim, rider)));
        Assert.False(sim.Combat.CanDig(Index(sim, worker)));
    }

    [Fact]
    public void AWorkTakesItsTimeAndStandsFacingTheEnemy()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        sim.Schedule(0, new DigInCommand(0, new[] { spear }, FieldWorkKind.Stakes, 20, 40));
        sim.Run(1);
        var w = Assert.Single(sim.Combat.Works);
        Assert.False(w.Finished);
        Assert.Equal(spear, w.By);
        Assert.True(w.Dz > 0 && w.Dx == 0); // facing on toward (20, 40)
        Assert.True(w.Z > sim.Units.Z[Index(sim, spear)]); // a pace in front
        Assert.Equal(0, sim.Combat.Digging(spear));
        sim.Run(6 * Tps);
        Assert.True(sim.Combat.Works[0].Finished);
        Assert.Equal(-1, sim.Combat.Digging(spear));
        Assert.Equal(1, sim.Combat.WorksFinished);
    }

    [Fact]
    public void WalkingOffLeavesItHalfDoneAndItCanBeTakenUpAgain()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        sim.Schedule(0, new DigInCommand(0, new[] { spear }, FieldWorkKind.Trench, 20, 40));
        sim.Run(3 * Tps);
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { spear }, 30, 20));
        sim.Run(Tps);
        var w = Assert.Single(sim.Combat.Works);
        Assert.Equal(0, w.By);
        Assert.False(w.Finished);
        int built = w.Built;
        Assert.True(built > 2 * Tps);
        // Another of its side digging in by it takes it up where it was left.
        int other = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        sim.Schedule(sim.Tick, new DigInCommand(0, new[] { other }, FieldWorkKind.Trench, 20, 40));
        sim.Run(1);
        w = Assert.Single(sim.Combat.Works);
        Assert.Equal(other, w.By);
        Assert.True(w.Built >= built);
    }

    [Fact]
    public void StakesStopAndHurtRidersThatRunOntoThem()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        Assert.True(Build(sim, spear, FieldWorkKind.Stakes, 20, 40));
        var w = sim.Combat.Works[0];
        int rider = sim.SpawnUnit(1, "rider", w.X.FloorToInt(), w.Z.FloorToInt() + 6, Stand);
        int hp = sim.Units.Hp[Index(sim, rider)];
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { rider }, w.X.FloorToInt(), w.Z.FloorToInt() - 8));
        for (int t = 0; t < 6 * Tps && sim.Combat.StakeStops == 0; t++) sim.Step();
        Assert.True(sim.Combat.StakeStops > 0, "the rider ran onto the stakes");
        int r = Index(sim, rider);
        Assert.True(sim.Units.Hobbled[r] > 0 && sim.Units.HobblePace[r] <= ContentDb.Default.Combat.FieldWorks.StakePace);
        sim.Run(2);
        Assert.True(sim.Units.Hp[Index(sim, rider)] < hp);
        Assert.True(sim.Combat.Works[0].Hp < ContentDb.Default.Combat.FieldWorks.Hp); // worn by it
    }

    [Fact]
    public void RidersChargingADugInSpearmanRunOntoItsStakes()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        Assert.True(Build(sim, spear, FieldWorkKind.Stakes, 20, 40));
        sim.Schedule(sim.Tick, new StanceCommand(0, new[] { spear }, UnitStance.Hold));
        int rider = sim.SpawnUnit(1, "wolf_rider", 20, 30, Stand);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { rider }, spear));
        for (int t = 0; t < 6 * Tps && sim.Combat.StakeStops == 0; t++) sim.Step();
        Assert.True(sim.Combat.StakeStops > 0, "the charging rider ran onto the stakes");
    }

    [Fact]
    public void ATrenchTakesTheEdgeOffShots()
    {
        int Taken(bool dig)
        {
            var sim = Flat();
            int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
            if (dig) Assert.True(Build(sim, spear, FieldWorkKind.Trench, 20, 40));
            sim.Schedule(sim.Tick, new StanceCommand(0, new[] { spear }, UnitStance.Hold));
            int archer = sim.SpawnUnit(1, "archer", 20, 27, Stand);
            sim.Schedule(sim.Tick, new AttackCommand(1, new[] { archer }, spear));
            int before = sim.Units.Hp[Index(sim, spear)];
            sim.Run(4 * Tps);
            int i = Index(sim, spear);
            return before - (i < 0 ? 0 : sim.Units.Hp[i]);
        }
        int open = Taken(false), dug = Taken(true);
        Assert.True(open > 0);
        Assert.True(dug * 100 < open * 80, $"in the trench it took {dug}, in the open {open}");
    }

    [Fact]
    public void ACampLetsItsSideRestAsAtHome()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
        int hurt = sim.SpawnUnit(0, "spearman", 22, 21, Stand);
        Assert.False(sim.Combat.InFieldCamp(Index(sim, hurt)));
        Assert.True(Build(sim, spear, FieldWorkKind.Camp, 20, 30));
        Assert.True(sim.Combat.InFieldCamp(Index(sim, hurt)));
        int far = sim.SpawnUnit(0, "spearman", 40, 40, Stand);
        Assert.False(sim.Combat.InFieldCamp(Index(sim, far)));
    }

    [Fact]
    public void TheWorkThatSuitsTheEnemy()
    {
        Assert.Equal(FieldWorkKind.Stakes, CombatSystem.SuitedWork(100, 40, 30));
        Assert.Equal(FieldWorkKind.Trench, CombatSystem.SuitedWork(100, 10, 60));
        Assert.Equal(FieldWorkKind.Barricade, CombatSystem.SuitedWork(100, 10, 20));
    }

    [Fact]
    public void AnArmyHoldingItsGroundDigsInWithStakesAgainstRiders()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.Fog = false;
        var ids = new int[6];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(0, "spearman", 40 + k % 3 * 2, 40 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 42, 41));
        sim.Run(4 * Tps);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "rider", 40 + k * 2, 58); // in sight, not yet on it
        for (int t = 0; t < 6 * Tps && (army.Tactics & ArmyTactic.DigIn) == 0; t++) sim.Step();
        Assert.True((army.Tactics & ArmyTactic.DigIn) != 0);
        Assert.Equal(FieldWorkKind.Stakes, army.DigKind);
        Assert.Contains(sim.Combat.Works, w => w.Kind == FieldWorkKind.Stakes && w.Owner == 0 && w.Dz > 0);
    }

    [Fact]
    public void ComputerPlayersDigInBeforeARivalForceComing()
    {
        var sim = AiTests.WithStarts(128, (30, 64));
        var hall = sim.Economy.TownHall(0)!;
        var mine = new List<int>();
        for (int k = 0; k < 3; k++) mine.Add(sim.SpawnUnit(0, "archer", hall.X + 8 + k * 2, hall.Z + 6));
        var theirs = new int[4];
        for (int k = 0; k < 4; k++) theirs[k] = sim.SpawnUnit(1, "archer", hall.X + 48 + k % 2 * 2, hall.Z + k / 2 * 2);
        sim.Schedule(sim.Tick, new MoveCommand(1, theirs, hall.X, hall.Z)); // coming on
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<DigInCommand>().Any(), 5 * Tps);
        var dig = log.OfType<DigInCommand>().FirstOrDefault();
        Assert.True(dig != null, "dug in");
        Assert.Equal(FieldWorkKind.Trench, dig!.Kind); // against archers
        Assert.Contains(dig.Units, mine.Contains);
    }

    [Fact]
    public void HardComputerPlayersHoldTheirWorksWhileTheRivalsComeOn()
    {
        // Hard's defence used to send everyone at home at the rivals as soon as it saw them by its town, calling the
        // diggers off their half-dug works: almost none was ever finished in its matches.
        var sim = AiTests.WithStarts(128, (30, 64));
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 3; k++) sim.SpawnUnit(0, "archer", hall.X + 8 + k * 2, hall.Z + 6);
        var theirs = new int[4];
        for (int k = 0; k < 4; k++) theirs[k] = sim.SpawnUnit(1, "archer", hall.X + 48 + k % 2 * 2, hall.Z + k / 2 * 2);
        sim.Schedule(sim.Tick, new MoveCommand(1, theirs, hall.X, hall.Z)); // coming on
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => sim.Combat.Works.Any(w => w.Owner == 0 && w.Finished), 20 * Tps);
        Assert.Contains(log, c => c is DigInCommand);
        Assert.Contains(sim.Combat.Works, w => w.Owner == 0 && w.Kind == FieldWorkKind.Trench && w.Finished);
    }

    [Fact]
    public void TheCommandIsLoggedAndReadBack()
    {
        var log = new CommandLog();
        log.Add(12, new DigInCommand(1, new[] { 7, 9 }, FieldWorkKind.Barricade, 30, 44));
        var back = CommandLog.Parse(log.ToString());
        var c = Assert.IsType<DigInCommand>(back.Commands.Single().Command);
        Assert.Equal((1, FieldWorkKind.Barricade, 30, 44), (c.PlayerId, c.Kind, c.FaceX, c.FaceZ));
        Assert.Equal(new[] { 7, 9 }, c.Units);
    }

    [Fact]
    public void SameInputsSameHashWithWorks()
    {
        ulong Play()
        {
            var sim = Flat();
            int a = sim.SpawnUnit(0, "spearman", 20, 20, Stand);
            int b = sim.SpawnUnit(0, "archer", 24, 20, Stand);
            sim.Schedule(0, new DigInCommand(0, new[] { a }, FieldWorkKind.Stakes, 20, 40));
            sim.Schedule(0, new DigInCommand(0, new[] { b }, FieldWorkKind.Trench, 24, 40));
            sim.SpawnUnit(1, "rider", 20, 32, Stand);
            sim.Run(12 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
