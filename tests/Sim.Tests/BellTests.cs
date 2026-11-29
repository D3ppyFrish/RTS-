using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Watch bell: a town hall rings its bell, and the workers near it drop their work and defend the town for
/// a while, striking twice as hard and never breaking, then go back to work.
/// </summary>
public class BellTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0; // player 0 plays the Settlers

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>A flat world with the Settlers' town hall at (10, 10), and Watch bell if <paramref name="bell"/>.</summary>
    private static (Simulation Sim, Building Hall) Town(bool bell = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 10)!;
        if (bell) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_bell"));
        return (sim, hall);
    }

    private static TechEffect Bell(Simulation sim) => sim.Economy.TownBell(Settlers)!;

    [Fact]
    public void TheBellIsASettlersTechInTheData()
    {
        var db = ContentLoader.LoadEmbedded();
        var tech = db.Tech("settler_bell");
        Assert.Equal("settlers", tech.Faction!.Id);
        Assert.Equal(new[] { "tools" }, tech.Requires.Select(t => t.Id));
        var e = tech.Effects.Single();
        Assert.Equal(TechEffectType.TownBell, e.Type);
        Assert.Equal((24, 40 * Tps, 120 * Tps, 100), (e.Radius, e.Ticks, e.Wait, e.Percent));
    }

    [Fact]
    public void WithoutTheTechTheBellDoesNotRing()
    {
        var (sim, hall) = Town(bell: false);
        int w = sim.SpawnUnit(Settlers, "worker", 20, 20);
        sim.Step();
        Assert.False(sim.Combat.CanRing(Settlers, hall));
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.Equal(0, hall.BellWait);
        Assert.False(sim.Combat.CalledToArms(Index(sim, w)));
    }

    [Fact]
    public void RingingCallsTheWorkersNearTheHallToArms()
    {
        var (sim, hall) = Town();
        int near = sim.SpawnUnit(Settlers, "worker", 30, 20);
        int far = sim.SpawnUnit(Settlers, "worker", 70, 70);
        int spear = sim.SpawnUnit(Settlers, "spearman", 20, 22);
        int other = sim.SpawnUnit(1, "worker", 22, 22);
        sim.Step();
        Assert.True(sim.Combat.CanRing(Settlers, hall));
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        var u = sim.Units;
        int n = Index(sim, near);
        Assert.True(sim.Combat.CalledToArms(n));
        Assert.Equal(CombatOrder.Guard, u.Combat[n]);
        Assert.Equal(hall.Id, u.GuardBuilding[n]);
        Assert.True(sim.Combat.TownGuard(n), "it defends the whole town, governor or not");
        Assert.False(sim.Combat.CalledToArms(Index(sim, far)), "too far from the hall");
        Assert.False(sim.Combat.CalledToArms(Index(sim, spear)), "soldiers are not called");
        Assert.False(sim.Combat.CalledToArms(Index(sim, other)), "nor another player's workers");
        Assert.Equal(1, sim.Combat.CalledCount(hall));
        Assert.Equal(0, sim.Combat.TownGuardCount(hall));
        Assert.True(hall.BellWait > 0 && !sim.Combat.CanRing(Settlers, hall), "the bell rests");

        // It gathers at the hall.
        sim.Run(10 * Tps);
        Assert.True(hall.ColumnDistance(u.X[n].FloorToInt(), u.Z[n].FloorToInt()) <= CombatSystem.GuardFollow + 1);
    }

    [Fact]
    public void ACalledWorkerStrikesTwiceAsHardAndDoesNotBreak()
    {
        var (sim, hall) = Town();
        int w = sim.SpawnUnit(Settlers, "worker", 20, 20);
        sim.Step();
        int i = Index(sim, w);
        var def = sim.Content.Unit("worker");
        Assert.Equal(def.Damage, sim.Combat.AttackOf(i, def));
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.Equal(def.Damage * (100 + Bell(sim).Percent) / 100, sim.Combat.AttackOf(i, def));
        sim.Units.Morale[i] = 0;
        sim.Run(2);
        Assert.Equal(0, sim.Units.Rout[i]);
    }

    [Fact]
    public void ARunningWorkerRalliesToTheBell()
    {
        var (sim, hall) = Town();
        int w = sim.SpawnUnit(Settlers, "worker", 30, 20);
        sim.Step();
        int i = Index(sim, w);
        sim.Units.Morale[i] = 0;
        sim.Run(2);
        Assert.True(sim.Units.Rout[i] > 0, "broken");
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.Equal(0, sim.Units.Rout[i]);
        Assert.True(sim.Combat.CalledToArms(i));
    }

    [Fact]
    public void CalledWorkersGoAfterAnEnemyInTheTown()
    {
        var (sim, hall) = Town();
        var workers = Enumerable.Range(0, 5).Select(k => sim.SpawnUnit(Settlers, "worker", 16 + k, 18)).ToArray();
        int raider = sim.SpawnUnit(1, "archer", 30, 26);
        sim.Units.Stance[Index(sim, raider)] = UnitStance.Hold; // it stands and shoots, it does not come to them
        sim.Step();
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        bool dead = false;
        for (int t = 0; t < 30 * Tps && !dead; t++)
        {
            sim.Step();
            dead = !sim.Units.Exists(raider);
        }
        Assert.True(dead, "the called workers ran the raider down");
        _ = workers;
    }

    [Fact]
    public void WhenTheCallEndsAutomaticWorkersGoBackToWork()
    {
        var (sim, hall) = Town();
        int w = sim.SpawnUnit(Settlers, "worker", 20, 20);
        sim.Schedule(0, new AutomateCommand(Settlers, new[] { w }, true));
        sim.Step();
        int i = Index(sim, w);
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.True(sim.Combat.CalledToArms(i));
        sim.Run(Bell(sim).Ticks);
        Assert.False(sim.Combat.CalledToArms(i));
        Assert.Equal(CombatOrder.Auto, sim.Units.Combat[i]);
        Assert.True(sim.Units.Auto[i], "still automatic");
        Assert.False(sim.Units.Held[i], "automation is free to give it work again");

        // Ringing again before the bell has rested does nothing; after, it rings.
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.False(sim.Combat.CalledToArms(i));
        sim.Run(hall.BellWait);
        Assert.True(sim.Combat.CanRing(Settlers, hall));
    }

    [Fact]
    public void AnotherOrderEndsTheCall()
    {
        var (sim, hall) = Town();
        int w = sim.SpawnUnit(Settlers, "worker", 20, 20);
        sim.Step();
        int i = Index(sim, w);
        sim.Schedule(sim.Tick, new RingBellCommand(Settlers, hall.Id));
        sim.Step();
        Assert.True(sim.Combat.CalledToArms(i));
        sim.Schedule(sim.Tick, new StopCommand(Settlers, new[] { w }));
        sim.Run(2);
        Assert.False(sim.Combat.CalledToArms(i));
        var def = sim.Content.Unit("worker");
        Assert.Equal(def.Damage, sim.Combat.AttackOf(i, def));
    }

    [Fact]
    public void TheBellIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new RingBellCommand(0, 3));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new RingBellCommand(0, 3), back.Commands.Single().Command);
    }

    [Fact]
    public void SameBellSameHash()
    {
        ulong Play()
        {
            var (sim, hall) = Town();
            for (int k = 0; k < 4; k++) sim.SpawnUnit(Settlers, "worker", 18 + k, 20);
            sim.SpawnUnit(1, "spearman", 30, 24);
            sim.Schedule(5, new RingBellCommand(Settlers, hall.Id));
            sim.Run(20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersRingTheBellWhenTheirTownIsOverrun()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.Economy.Grant(0, sim.Content.Tech("settler_bell"));
            var hall = sim.Economy.TownHall(0)!;
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 3 * Tps);
            Assert.DoesNotContain(log, c => c is RingBellCommand); // nobody in the town: no bell
            for (int n = 0; n < 12; n++) sim.SpawnUnit(1, "spearman", hall.X + 8 + n % 4, hall.Z + 8 + n / 4);
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<RingBellCommand>().Any(), 10 * Tps);
            var ring = log.OfType<RingBellCommand>().FirstOrDefault();
            Assert.True(ring != null, $"{level}: the bell rung");
            Assert.Equal(hall.Id, ring!.Building);
        }
    }
}
