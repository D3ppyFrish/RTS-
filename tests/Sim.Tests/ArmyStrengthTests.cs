using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Sandbox;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Armies kept up to strength: rallied buildings train their losses again, in kind (issue #444).</summary>
public class ArmyStrengthTests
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
    /// Player 0's town hall (stocked, or not) and a barracks on a flat map, archery known, and an army of 3 spearmen and
    /// 2 archers holding a place.
    /// </summary>
    private static (Simulation Sim, Building Hall, Building Barracks, Army Army, int[] Men) Home(bool stocked = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.TestMode = true;
        var hall = Place(sim, "town_hall", 10, 10);
        for (int g = 0; g < Goods.Count; g++) hall.Stock[g] = stocked ? 2000 : 0;
        var barracks = Place(sim, "barracks", 10, 30);
        sim.Economy.Grant(0, sim.Content.Tech("archery"));
        var men = new int[5];
        for (int k = 0; k < men.Length; k++) men[k] = sim.SpawnUnit(0, k < 3 ? "spearman" : "archer", 30 + k * 2, 30);
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 40, 40));
        sim.Step();
        return (sim, hall, barracks, army, men);
    }

    private static void Keep(Simulation sim, Army a, bool on = true)
    {
        sim.Schedule(sim.Tick, new ArmyStrengthCommand(0, a.Id, on));
        sim.Step();
    }

    private static void Rally(Simulation sim, Building b, Army a)
    {
        sim.Schedule(sim.Tick, new ArmyRallyCommand(0, b.Id, a.Id));
        sim.Step();
    }

    private static void Kill(Simulation sim, params int[] ids)
    {
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, ids, SandboxAction.Kill));
        RunUntil(sim, () => ids.All(id => !sim.Units.Exists(id)), 2 * Tps, "the soldiers die");
    }

    private static int Of(Simulation sim, Army a, string unit) =>
        a.Members.Count(id => sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(id)]].Id == unit);

    private static int Kept(Simulation sim, Army a, string unit) =>
        a.Makeup.Where(k => sim.Content.Units[k.Def].Id == unit).Sum(k => k.Count);

    [Fact]
    public void KeepingStrengthRecordsTheArmysMakeup()
    {
        var (sim, _, _, army, _) = Home();
        Assert.False(army.Keep);
        Assert.Empty(army.Makeup);
        Keep(sim, army);
        Assert.True(army.Keep);
        Assert.Equal(3, Kept(sim, army, "spearman"));
        Assert.Equal(2, Kept(sim, army, "archer"));
        Assert.Equal(5, army.KeptAt);
        Keep(sim, army, false);
        Assert.False(army.Keep);
        Assert.Empty(army.Makeup);
    }

    [Fact]
    public void LossesAreTrainedAgainInKindAtARalliedBuilding()
    {
        var (sim, _, barracks, army, men) = Home();
        Rally(sim, barracks, army);
        Keep(sim, army);
        Kill(sim, men[0], men[3]); // a spearman and an archer
        RunUntil(sim, () => barracks.Queue.Count > 0, 2 * Tps, "the barracks trains a loss again");
        Assert.Equal(3, army.Count);
        Assert.Equal(1, sim.Armies.Manned(army).Training);
        RunUntil(sim, () => army.Count == 5, 120 * Tps, "both losses are trained again");
        Assert.Equal(3, Of(sim, army, "spearman"));
        Assert.Equal(2, Of(sim, army, "archer"));
        // Up to strength: nothing more is trained.
        sim.Run(30 * Tps);
        Assert.Empty(barracks.Queue);
        Assert.Equal(5, army.Count);
    }

    [Fact]
    public void NothingIsTrainedWithoutARalliedBuildingOrTheGoods()
    {
        // Not rallied: the player decides where the army is trained, so nothing is.
        var (sim, _, barracks, army, men) = Home();
        Keep(sim, army);
        Kill(sim, men[0]);
        sim.Run(5 * Tps);
        Assert.Empty(barracks.Queue);

        // Rallied, but nothing to pay with.
        var (poor, _, poorBarracks, poorArmy, poorMen) = Home(stocked: false);
        Rally(poor, poorBarracks, poorArmy);
        Keep(poor, poorArmy);
        Kill(poor, poorMen[0]);
        poor.Run(5 * Tps);
        Assert.Empty(poorBarracks.Queue);

        // Not kept: a rallied building trains nothing on its own.
        var (idle, _, idleBarracks, idleArmy, idleMen) = Home();
        Rally(idle, idleBarracks, idleArmy);
        Kill(idle, idleMen[0]);
        idle.Run(5 * Tps);
        Assert.Empty(idleBarracks.Queue);
    }

    [Fact]
    public void ThePlayersOwnQueueIsLeftAlone()
    {
        var (sim, _, barracks, army, men) = Home();
        Rally(sim, barracks, army);
        Keep(sim, army);
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "archer"));
        sim.Step();
        Kill(sim, men[0], men[1]);
        // The archer the player queued counts toward the army (it joins it), so only one more is wanted; and nothing is
        // queued over the player's own training.
        sim.Run(3 * Tps);
        Assert.Single(barracks.Queue);
        RunUntil(sim, () => army.Count == 5, 120 * Tps, "the army is back to five");
        Assert.Equal(2, Of(sim, army, "spearman"));
        Assert.Equal(3, Of(sim, army, "archer"));
    }

    [Fact]
    public void SoldiersThePlayerAddsOrTakesOutChangeTheMakeup()
    {
        var (sim, _, barracks, army, men) = Home();
        Rally(sim, barracks, army);
        Keep(sim, army);
        int extra = sim.SpawnUnit(0, "spearman", 40, 30);
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { extra }, army.Id));
        sim.Step();
        Assert.Equal(4, Kept(sim, army, "spearman"));
        sim.Schedule(sim.Tick, new ArmyCommand(0, new[] { men[3], men[4] }, -1));
        sim.Step();
        Assert.Equal(0, Kept(sim, army, "archer"));
        Assert.Equal(4, army.KeptAt);
        // Taken out is not lost: nothing is trained for them.
        sim.Run(5 * Tps);
        Assert.Empty(barracks.Queue);
    }

    [Fact]
    public void AKeptArmyWipedOutIsBuiltUpAgain()
    {
        var (sim, _, barracks, army, men) = Home();
        Rally(sim, barracks, army);
        Keep(sim, army);
        Kill(sim, men);
        sim.Run(Tps);
        Assert.Same(army, sim.Armies.Get(army.Id));
        Assert.Equal(0, army.Count);
        RunUntil(sim, () => army.Count == 5, 240 * Tps, "the army is trained again");
        Assert.Equal(3, Of(sim, army, "spearman"));
        Assert.Equal(2, Of(sim, army, "archer"));
        Assert.Equal(ArmyGoal.Hold, army.Goal);

        // An army not kept is gone with its last soldier.
        var (other, _, _, otherArmy, otherMen) = Home();
        Kill(other, otherMen);
        other.Run(Tps);
        Assert.Null(other.Armies.Get(otherArmy.Id));
    }

    [Fact]
    public void StrengthGoesThroughTheLogAndReplaysTheSame()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmyStrengthCommand(0, 1, true));
        log.Add(2, new ArmyStrengthCommand(0, 1, false));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var (sim, _, barracks, army, men) = Home();
            Rally(sim, barracks, army);
            Keep(sim, army);
            Kill(sim, men[0], men[4]);
            sim.Run(60 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
