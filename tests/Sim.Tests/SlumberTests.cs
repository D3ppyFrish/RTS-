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
/// The Fey's Enchanted sleep (see "The Fey" in docs/rules.md, <c>Units/CombatSystem.Slumber.cs</c>): an enchanter casts a
/// sleep on a spot near it, and the enemy units round it neither walk, fight nor work until it wears off or they are hurt.
/// </summary>
public class SlumberTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 96, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "fey");
        sim.Economy.Player(0).Mana = 500;
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("fey_slumber"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void EnchantedSleepIsTheFeysTechForTheirEnchanters()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("fey_slumber");
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains("fey_glamour", tech.Requires.Select(r => r.Id));
        Assert.Equal(new[] { "enchanter" }, tech.Effects.Where(e => e.Type == TechEffectType.Slumber).Select(e => e.Unit!.Id));
        var rules = content.Combat.Slumber;
        Assert.Equal((10, 3, 2, 10 * Tps, 12, 30, 60 * Tps),
            (rules.Range, rules.Radius, rules.Height, rules.Ticks, rules.Most, rules.Mana, rules.WaitTicks));

        var sim = Flat(learn: false);
        int caster = sim.SpawnUnit(0, "enchanter", 20, 20, Stand);
        int sprite = sim.SpawnUnit(0, "sprite", 22, 20, Stand);
        Assert.False(sim.Combat.CanSlumber(Index(sim, caster))); // not before the tech
        Assert.Equal(SleepResult.NoCaster, sim.Combat.CanCastSlumber(Index(sim, caster), 25, 20));
        Learn(sim, 0);
        Assert.True(sim.Combat.ReadyToSlumber(Index(sim, caster)));
        Assert.False(sim.Combat.CanSlumber(Index(sim, sprite))); // only enchanters sing the lullaby
    }

    [Fact]
    public void ACasterPutsTheEnemyRoundASpotInRangeToSleepForMana()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Slumber;
        int caster = sim.SpawnUnit(0, "enchanter", 20, 20, Stand);
        int near = sim.SpawnUnit(1, "spearman", 28, 20, Stand);
        int edge = sim.SpawnUnit(1, "spearman", 28 + rules.Radius - 1, 20, Stand);
        int outside = sim.SpawnUnit(1, "spearman", 28 + rules.Radius + 2, 20, Stand);
        int own = sim.SpawnUnit(0, "sprite", 28, 21, Stand);
        sim.Schedule(0, new StanceCommand(1, new[] { near, edge, outside }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(0, new[] { own, caster }, UnitStance.Hold));
        int c = Index(sim, caster);
        Assert.Equal(SleepResult.TooFar, sim.Combat.CanCastSlumber(c, 20 + rules.Range + 1, 20));
        Assert.Equal(SleepResult.Ok, sim.Combat.CanCastSlumber(c, 28, 20));
        int mana = sim.Economy.Player(0).Mana;
        sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 50, 50)); // too far: nothing
        sim.Schedule(1, new SlumberCommand(0, new[] { caster }, 28, 20));
        sim.Run(2);
        Assert.Equal(1, sim.Combat.SleepsCast);
        Assert.Equal(mana - rules.Mana, sim.Economy.Player(0).Mana);
        Assert.True(sim.Combat.IsAsleep(Index(sim, near)));
        Assert.True(sim.Combat.IsAsleep(Index(sim, edge)));
        Assert.False(sim.Combat.IsAsleep(Index(sim, outside)));
        Assert.False(sim.Combat.IsAsleep(Index(sim, own))); // the Fey's own do not sleep
        var cast = Assert.Single(sim.Combat.Sleeps);
        Assert.Equal((28, Stand, 20), (cast.X, cast.Y, cast.Z));

        // The caster waits before the next; the sleepers wake in time.
        Assert.Equal(SleepResult.NotReady, sim.Combat.CanCastSlumber(Index(sim, caster), 28, 20));
        sim.Run(rules.Ticks);
        Assert.False(sim.Combat.IsAsleep(Index(sim, near)));
        Assert.Empty(sim.Combat.Sleeps);
        sim.Run(rules.WaitTicks);
        Assert.True(sim.Combat.ReadyToSlumber(Index(sim, caster)));
        sim.Economy.Player(0).Mana = rules.Mana - 1;
        Assert.Equal(SleepResult.NoMana, sim.Combat.CanCastSlumber(Index(sim, caster), 28, 20));
    }

    [Fact]
    public void HeroesMachinesAndMoreThanTheMostDoNotSleep()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Slumber;
        int caster = sim.SpawnUnit(0, "enchanter", 20, 30, Stand);
        int hero = sim.SpawnUnit(1, "marshal", 28, 30, Stand);
        int ram = sim.SpawnUnit(1, "battering_ram", 28, 31, Stand);
        var crowd = new List<int>();
        for (int n = 0; n < rules.Most + 3; n++) crowd.Add(sim.SpawnUnit(1, "worker", 27 + n % 3, 28 + n / 3 % 5, Stand));
        sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 28, 30));
        sim.Run(1);
        Assert.False(sim.Combat.IsAsleep(Index(sim, hero)));
        Assert.False(sim.Combat.IsAsleep(Index(sim, ram)));
        Assert.Equal(rules.Most, crowd.Count(id => sim.Combat.IsAsleep(Index(sim, id))));
        Assert.Equal(rules.Most, sim.Combat.Slept);
    }

    /// <summary>An enemy spearman at a Fey worker, asleep or not, the worker holding its ground.</summary>
    private static (Simulation Sim, int Spear, int Worker, int Caster) Fight(bool sleep)
    {
        var sim = Flat();
        int caster = sim.SpawnUnit(0, "enchanter", 30, 37, Stand);
        int worker = sim.SpawnUnit(0, "worker", 31, 30, Stand);
        int spear = sim.SpawnUnit(1, "spearman", 33, 30, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { worker, caster }, UnitStance.Hold));
        if (sleep) sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 33, 30));
        sim.Schedule(1, new MoveCommand(0, new[] { caster }, 30, 80)); // off, so its own bursts wake nobody
        return (sim, spear, worker, caster);
    }

    [Fact]
    public void ASleeperNeitherFightsNorWalks()
    {
        var (awake, _, awakeWorker, _) = Fight(sleep: false);
        awake.Run(3 * Tps);
        int ww = Index(awake, awakeWorker);
        Assert.True(ww < 0 || awake.Units.Hp[ww] < awake.Content.Unit("worker").MaxHp); // awake, it cuts the worker down

        var (sim, spear, worker, _) = Fight(sleep: true);
        int s = Index(sim, spear);
        var (x, z) = (sim.Units.X[s], sim.Units.Z[s]);
        sim.Run(3 * Tps);
        s = Index(sim, spear);
        Assert.True(sim.Combat.IsAsleep(s));
        Assert.Equal(sim.Content.Unit("worker").MaxHp, sim.Units.Hp[Index(sim, worker)]);
        Assert.Equal((x, z), (sim.Units.X[s], sim.Units.Z[s]));
        Assert.Equal(sim.Content.Unit("spearman").MaxHp, sim.Units.Hp[s]);
    }

    [Fact]
    public void AnOrderWaitsForTheSleeperToWake()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Slumber;
        int caster = sim.SpawnUnit(0, "enchanter", 20, 20, Stand);
        int walker = sim.SpawnUnit(1, "spearman", 28, 20, Stand);
        sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 28, 20));
        sim.Schedule(1, new MoveCommand(1, new[] { walker }, 28, 60));
        sim.Schedule(1, new MoveCommand(0, new[] { caster }, 2, 2)); // off, so its own bursts wake nobody
        sim.Run(2 * Tps);
        int w = Index(sim, walker);
        Assert.True(sim.Units.Z[w] < Fix64.FromInt(22)); // asleep, it does not go
        sim.Run(rules.Ticks);
        Assert.True(sim.Units.Z[Index(sim, walker)] > Fix64.FromInt(24)); // awake, it sets off
    }

    [Fact]
    public void AnythingThatHurtsASleeperWakesIt()
    {
        var sim = Flat();
        int caster = sim.SpawnUnit(0, "enchanter", 20, 30, Stand);
        int sleeper = sim.SpawnUnit(1, "spearman", 28, 30, Stand);
        int other = sim.SpawnUnit(1, "spearman", 28, 32, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { caster }, UnitStance.Hold));
        sim.Schedule(0, new StanceCommand(1, new[] { sleeper, other }, UnitStance.Hold));
        sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 28, 31));
        sim.Schedule(1, new MoveCommand(0, new[] { caster }, 2, 30)); // off, so its own bursts wake nobody
        sim.Run(1);
        Assert.True(sim.Combat.IsAsleep(Index(sim, sleeper)));
        Assert.True(sim.Combat.IsAsleep(Index(sim, other)));
        int archer = sim.SpawnUnit(0, "wisp", 20, 28, Stand); // nearer the sleeper than the other
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { archer }, sleeper));
        sim.Run(3 * Tps);
        int s = Index(sim, sleeper);
        Assert.True(s < 0 || !sim.Combat.IsAsleep(s)); // struck, it woke
        Assert.True(sim.Combat.IsAsleep(Index(sim, other))); // the other sleeps on
        Assert.True(sim.Combat.Woken >= 1);
    }

    [Fact]
    public void ASleepingWorkerDoesNoWork()
    {
        var sim = Flat();
        int caster = sim.SpawnUnit(0, "enchanter", 20, 30, Stand);
        int worker = sim.SpawnUnit(1, "worker", 28, 30, Stand);
        int w = Index(sim, worker);
        sim.Units.Job[w] = UnitJob.Gather;
        sim.Schedule(0, new SlumberCommand(0, new[] { caster }, 28, 30));
        sim.Run(1);
        Assert.True(sim.Combat.IsAsleep(Index(sim, worker)));
        Assert.Equal(UnitJob.Gather, sim.Units.Job[Index(sim, worker)]); // its job waits for it
    }

    [Fact]
    public void SlumberIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new SlumberCommand(1, new[] { 7, 9 }, 40, 55));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new SlumberCommand(1, new[] { 7, 9 }, 40, 55), back.Commands.Single().Command);
    }

    [Fact]
    public void TheSameSleepGivesTheSameHash()
    {
        ulong Play()
        {
            var (sim, _, _, _) = Fight(sleep: true);
            sim.Run(3 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersCastASleepOnBunchedRivalSoldiers()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.SetFaction(0, "fey");
            Learn(sim, 0);
            sim.Economy.Player(0).Mana = 200;
            var hall = sim.Economy.TownHall(0)!;
            int caster = sim.SpawnUnit(0, "enchanter", hall.X + 30, hall.Z);
            for (int n = 0; n < 4; n++) sim.SpawnUnit(1, "spearman", hall.X + 38, hall.Z - 1 + n);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<SlumberCommand>().Any(), 5 * Tps);
            var sleep = log.OfType<SlumberCommand>().FirstOrDefault();
            Assert.True(sleep != null, $"{level}: a sleep cast");
            Assert.Equal(new[] { caster }, sleep!.Units);
            Assert.True(Math.Abs(sleep.X - (hall.X + 38)) <= 1, $"{level}: on the spearmen");
            Assert.True(ai.SleepsCast >= 1);
        }
    }

    [Fact]
    public void ComputerPlayersSaveTheSleepForRivalsNotYetInTheFight()
    {
        var sim = AiTests.WithStarts(96, (30, 48));
        sim.SetFaction(0, "fey");
        Learn(sim, 0);
        sim.Economy.Player(0).Mana = 200;
        var hall = sim.Economy.TownHall(0)!;
        sim.SpawnUnit(0, "enchanter", hall.X + 30, hall.Z);
        for (int n = 0; n < 4; n++)
        {
            sim.SpawnUnit(1, "spearman", hall.X + 38, hall.Z - 1 + n);
            sim.SpawnUnit(0, "sprite", hall.X + 37, hall.Z - 1 + n); // locked with its sprites: blows would wake them
        }
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => false, 3 * Tps);
        Assert.DoesNotContain(log, c => c is SlumberCommand);
    }

    [Fact]
    public void ComputerPlayersStepUpToABunchJustOutOfRangeAndSleepIt()
    {
        var sim = AiTests.WithStarts(128, (30, 48));
        sim.SetFaction(0, "fey");
        Learn(sim, 0);
        sim.Economy.Player(0).Mana = 200;
        var hall = sim.Economy.TownHall(0)!;
        var rules = sim.Content.Combat.Slumber;
        int caster = sim.SpawnUnit(0, "enchanter", hall.X + 30, hall.Z);
        int far = hall.X + 30 + rules.Range + AiPlayer.SleepStep / 2;
        for (int n = 0; n < 4; n++) sim.SpawnUnit(1, "spearman", far, hall.Z - 1 + n);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<SlumberCommand>().Any(), 15 * Tps);
        Assert.Contains(log, c => c is MoveCommand m && m.Units.SequenceEqual(new[] { caster }) && m.X > hall.X + 30);
        Assert.True(ai.SleepSteps >= 1);
        var sleep = log.OfType<SlumberCommand>().FirstOrDefault();
        Assert.True(sleep != null, "a sleep cast once it got there");
        Assert.True(Math.Abs(sleep!.X - far) <= 2, "on the spearmen");
    }
}
