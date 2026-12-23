using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Sandbox;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Armies training counters: losses trained again as the kind that beats the enemies seen (ArmySystem.Counter.cs).</summary>
public class ArmyCounterTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Building Place(Simulation sim, string def, int x, int z) =>
        sim.Economy.PlaceFinished(0, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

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
    /// Player 0's stocked town hall and a barracks rallied to an army of 3 spearmen and 2 archers holding a place, archery and
    /// horse breeding known; the army set to counter (or only kept up to strength).
    /// </summary>
    private static (Simulation Sim, Building Barracks, Army Army, int[] Men) Home(bool counter = true, bool fog = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.TestMode = true;
        sim.Fog = fog;
        var hall = Place(sim, "town_hall", 10, 10);
        for (int g = 0; g < Goods.Count; g++) hall.Stock[g] = 5000;
        var barracks = Place(sim, "barracks", 10, 30);
        sim.Economy.Grant(0, sim.Content.Tech("archery"));
        sim.Economy.Grant(0, sim.Content.Tech("horse_breeding"));
        var men = new int[5];
        for (int k = 0; k < men.Length; k++) men[k] = sim.SpawnUnit(0, k < 3 ? "spearman" : "archer", 30 + k * 2, 30);
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 30, 30));
        sim.Schedule(sim.Tick, new ArmyRallyCommand(0, barracks.Id, army.Id));
        sim.Schedule(sim.Tick, counter ? new ArmyCounterCommand(0, army.Id, true) : new ArmyStrengthCommand(0, army.Id, true));
        sim.Step();
        return (sim, barracks, army, men);
    }

    /// <summary>Enemy soldiers of player 1, far off in the corner: seen (with no fog) but never in the fight.</summary>
    private static int[] Enemies(Simulation sim, string unit, int n) =>
        Enumerable.Range(0, n).Select(k => sim.SpawnUnit(1, unit, 110 + k, 115)).ToArray();

    private static void Kill(Simulation sim, params int[] ids)
    {
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, ids, SandboxAction.Kill));
        RunUntil(sim, () => ids.All(id => !sim.Units.Exists(id)), 2 * Tps, "the soldiers die");
    }

    private static string Queued(Simulation sim, Building b) => sim.Content.Units[b.Queue[0]].Id;

    [Fact]
    public void CounteringAlsoKeepsTheArmyUpToStrength()
    {
        var (sim, _, army, _) = Home();
        Assert.True(army.Counters);
        Assert.True(army.Keep);
        Assert.Equal(5, army.KeptAt);
        sim.Schedule(sim.Tick, new ArmyCounterCommand(0, army.Id, false));
        sim.Step();
        Assert.False(army.Counters);
        Assert.True(army.Keep); // turning counters off leaves keeping strength as it was
    }

    [Fact]
    public void RidersSeenAreAnsweredWithSpearmen()
    {
        var (sim, barracks, army, men) = Home();
        Enemies(sim, "rider", 4);
        sim.Run(2 * Tps);
        Assert.Equal(4, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]);
        Kill(sim, men[3]); // an archer: kept in kind it would be an archer again
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("spearman", Queued(sim, barracks));
        Assert.Equal(sim.Content.Unit("spearman").Index, army.CounterDef);
        Assert.Equal(UnitRole.Cavalry, army.CounterFoe);
        var plan = sim.Armies.CounterPlan(army);
        Assert.Equal("spearman", plan.Unit?.Id);
        Assert.Equal((UnitRole.Cavalry, 4), (plan.Foe, plan.Foes));
        // The player is told what and why.
        var told = sim.Events.After(-1, 0).Last(e => e.Kind == GameEventKind.ArmyCounters);
        Assert.Equal(army.Id, told.Subject);
        Assert.Equal(sim.Content.Unit("spearman").Index, told.Def);
        Assert.Equal((int)UnitRole.Cavalry * 1000 + 4, told.Detail);
    }

    [Fact]
    public void ArchersSeenAreAnsweredWithRiders()
    {
        var (sim, barracks, _, men) = Home();
        Enemies(sim, "archer", 5);
        sim.Run(2 * Tps);
        Kill(sim, men[0]); // a spearman
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("rider", Queued(sim, barracks));
    }

    [Fact]
    public void WithNoEnemySeenLossesAreTrainedInKind()
    {
        var (sim, barracks, army, men) = Home();
        Kill(sim, men[3]);
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("archer", Queued(sim, barracks));
        Assert.Equal(-1, army.CounterDef);
        Assert.Null(sim.Armies.CounterPlan(army).Unit);
    }

    [Fact]
    public void AnArmyOnlyKeptAtStrengthTrainsInKindWhateverItSees()
    {
        var (sim, barracks, _, men) = Home(counter: false);
        Enemies(sim, "rider", 4);
        sim.Run(2 * Tps);
        Assert.Equal(0, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]); // nobody counters, so nobody keeps count
        Kill(sim, men[3]);
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("archer", Queued(sim, barracks));
    }

    [Fact]
    public void OnlyEnemiesSeenThroughTheFogCount()
    {
        var (sim, barracks, _, men) = Home(fog: true);
        Enemies(sim, "rider", 4); // in the far corner, unseen
        sim.Run(2 * Tps);
        Assert.Equal(0, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]);
        Kill(sim, men[3]);
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("archer", Queued(sim, barracks));
    }

    [Fact]
    public void EnemiesNotSeenForAWhileAreForgotten()
    {
        var (sim, barracks, _, men) = Home();
        var riders = Enemies(sim, "rider", 4);
        sim.Run(2 * Tps);
        Assert.Equal(4, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]);
        Kill(sim, riders);
        sim.Run(10 * Tps);
        Assert.Equal(4, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]); // still remembered: they may have friends
        sim.Run(ArmySystem.ForgetSeconds * Tps);
        Assert.Equal(0, sim.Armies.Seen(0)[(int)UnitRole.Cavalry]);
        Kill(sim, men[3]);
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "a loss is trained again");
        Assert.Equal("archer", Queued(sim, barracks));
    }

    [Fact]
    public void ACounterTheArmyCannotPayForIsWaitedFor()
    {
        var (sim, barracks, _, men) = Home();
        var hall = sim.Buildings.All.First(b => b.Def.Id == "town_hall");
        Enemies(sim, "archer", 5);
        sim.Run(2 * Tps);
        // Enough for another archer, not for a rider: it waits rather than train the wrong kind.
        for (int g = 0; g < Goods.Count; g++) hall.Stock[g] = 0;
        hall.Stock[(int)Good.Food] = 40;
        hall.Stock[(int)Good.Wood] = 40;
        Kill(sim, men[3]);
        sim.Run(5 * Tps);
        Assert.Empty(barracks.Queue);
    }

    [Fact]
    public void CountersGoThroughTheLogAndReplayTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmyCounterCommand(0, 1, true));
        log.Add(2, new ArmyCounterCommand(0, 1, false));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        static ulong Play()
        {
            var (sim, _, _, men) = Home();
            Enemies(sim, "rider", 3);
            sim.Run(2 * Tps);
            Kill(sim, men[3], men[4]);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
