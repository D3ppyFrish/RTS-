using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>An army's reserve (see "The reserve" under Armies in docs/rules.md, <c>ArmySystem.Reserve.cs</c>).</summary>
public class ArmyReserveTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Stand = 4;

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>
    /// Two armies on open ground with a town hall each: ours (player 0) marching from the west to hold (96, 64), theirs (player 1)
    /// from the east to the same spot; each <paramref name="ours"/> and <paramref name="theirs"/> of (unit, how many).
    /// </summary>
    private static (Simulation Sim, Army Ours, Army Theirs, int[] Us, int[] Them) Field((string, int)[] ours, (string, int)[] theirs,
        bool reserve = true, bool theirReserve = false, bool computer = false, int theirX = 160)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(192, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 6, 60);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 178, 60);
        if (computer) sim.Schedule(0, new ComputerCommand(0));
        int[] Spawn(int owner, (string, int)[] mix, int x0, int dir)
        {
            var ids = new List<int>();
            int k = 0;
            foreach (var (def, n) in mix)
                for (int j = 0; j < n; j++, k++)
                    ids.Add(sim.SpawnUnit(owner, def, x0 + dir * (k / 8 * 2), 56 + k % 8 * 2, Stand));
            return ids.ToArray();
        }
        var us = Spawn(0, ours, 30, 1);
        var them = Spawn(1, theirs, theirX, -1);
        sim.Schedule(0, new ArmyCommand(0, us, 0));
        sim.Schedule(0, new ArmyCommand(1, them, 0));
        sim.Step();
        var a = sim.Armies.All.First(x => x.Owner == 0);
        var b = sim.Armies.All.First(x => x.Owner == 1);
        sim.Schedule(sim.Tick, new ArmyReserveCommand(0, a.Id, reserve));
        sim.Schedule(sim.Tick, new ArmyReserveCommand(1, b.Id, theirReserve));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, ArmyGoal.Hold, 96, 64, 0, 0));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(1, b.Id, ArmyGoal.Hold, 96, 64, 0, 0));
        sim.Step();
        return (sim, a, b, us, them);
    }

    private static readonly (string, int)[] Mixed = { ("spearman", 8), ("archer", 4), ("rider", 4) };

    private static void Run(Simulation sim, Func<bool> done, int ticks, string what)
    {
        for (int t = 0; t < ticks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {ticks} ticks: {what}");
    }

    private static long HpOf(Simulation sim, int[] ids) => ids.Sum(id => I(sim, id) is var i && i >= 0 ? (long)Math.Max(0, sim.Units.Hp[i]) : 0);

    [Fact]
    public void ANewArmyHoldsAReserve()
    {
        Assert.True(ArmySystem.ReserveByDefault);
        var sim = TestWorlds.Sim(TestWorlds.Flat());
        var id = sim.SpawnUnit(0, "rider", 10, 10, Stand);
        sim.Schedule(0, new ArmyCommand(0, new[] { id }, 0));
        sim.Step();
        Assert.True(Assert.Single(sim.Armies.All).HoldsReserve);
    }

    [Fact]
    public void ABigArmyHoldsBackItsRidersBehindTheLine()
    {
        var (sim, a, _, us, _) = Field(Mixed, Mixed, theirX: 186);
        Run(sim, () => a.Reserve == ReserveStep.Trailing, 20 * Tps, "a reserve is held back");
        var riders = us.Where(id => sim.Content.Units[sim.Units.Def[I(sim, id)]].Id == "rider").ToArray();
        Assert.Equal(4, a.ReserveCount);
        Assert.All(riders, id => Assert.True(a.InReserve(id)));
        Assert.All(riders, id => Assert.False(a.InBody(id)));
        Assert.Contains("held back behind the line", sim.Armies.ReserveText(a));
        // It trails the main body: behind it, away from the way it marches (east).
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        int rx = (int)riders.Average(id => sim.Units.X[I(sim, id)].FloorToInt());
        Assert.True(rx < a.PosX - 6, $"the reserve at x {rx} trails the main body at {a.PosX}");
    }

    [Fact]
    public void AnArmyOfFootOnlyHoldsNoReserve()
    {
        var (sim, a, _, _, _) = Field(new[] { ("spearman", 12), ("archer", 4) }, Mixed, theirX: 186);
        for (int t = 0; t < 15 * Tps; t++) sim.Step();
        Assert.Equal(ReserveStep.None, a.Reserve);
        Assert.Equal(0, a.ReserveCount);
    }

    [Fact]
    public void ASmallArmyHoldsNoReserve()
    {
        var (sim, a, _, _, _) = Field(new[] { ("spearman", 6), ("rider", 4) }, Mixed, theirX: 186);
        for (int t = 0; t < 15 * Tps; t++) sim.Step();
        Assert.Equal(ReserveStep.None, a.Reserve);
    }

    [Fact]
    public void TheReserveGoesRoundOnceTheEnemyIsDrawnInAndFallsOnThem()
    {
        var (sim, a, _, _, _) = Field(Mixed, Mixed);
        Run(sim, () => a.Reserve == ReserveStep.Flanking, 40 * Tps, "the reserve sets out round the enemy");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyReserve && e.Player == 0 && e.Def / 16 == (int)ReserveNews.Goes);
        // Fair to the side it falls on: they hear the horn.
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyReliefHorn && e.Player == 1);
        Assert.Contains("going round the enemy's", sim.Armies.ReserveText(a));
        Run(sim, () => a.ReserveStrikes > 0, 30 * Tps, "the reserve falls on them");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmyReserve && e.Player == 0 && e.Def / 16 != (int)ReserveNews.Goes);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.EnemyFlankStrike && e.Player == 1);
        // After the blow it is one with the main body again.
        Run(sim, () => a.Reserve != ReserveStep.Striking, (ArmySystem.ReserveStrikeSeconds + 2) * Tps, "the reserve rejoins");
    }

    [Fact]
    public void WithItsReserveAnArmyBeatsTheSameArmyWithout()
    {
        // The measured win (see ReserveByDefault): the same two armies, ours with a reserve, theirs without.
        var (sim, _, _, us, them) = Field(Mixed, Mixed);
        long us0 = HpOf(sim, us), them0 = HpOf(sim, them);
        for (int t = 0; t < 120 * Tps && HpOf(sim, us) > 0 && HpOf(sim, them) > 0; t++) sim.Step();
        Assert.True(HpOf(sim, us) * 100 / us0 > HpOf(sim, them) * 100 / them0, "the army with the reserve comes out ahead");
    }

    [Fact]
    public void AgainstAStrongerEnemyTheReserveStaysInTheLine()
    {
        var (sim, a, _, _, _) = Field(Mixed, new[] { ("spearman", 14), ("archer", 8), ("rider", 6) });
        Run(sim, () => a.Reserve == ReserveStep.Trailing, 20 * Tps, "a reserve is held back on the march");
        // The stronger enemy comes into sight: the reserve is back in the line before the fight.
        Run(sim, () => a.Reserve == ReserveStep.None, 30 * Tps, "the reserve goes back into the line");
        Assert.Equal(0, a.ReserveCount);
        Assert.Equal(0, a.ReserveStrikes);
    }

    [Fact]
    public void TurnedOffTheReserveRejoinsTheLineAtOnce()
    {
        var (sim, a, _, _, _) = Field(Mixed, Mixed, theirX: 186);
        Run(sim, () => a.Reserve == ReserveStep.Trailing, 20 * Tps, "a reserve is held back");
        sim.Schedule(sim.Tick, new ArmyReserveCommand(0, a.Id, false));
        sim.Step();
        Assert.False(a.HoldsReserve);
        Assert.Equal(ReserveStep.None, a.Reserve);
        Assert.Equal(0, a.ReserveCount);
        for (int t = 0; t < 10 * Tps; t++) sim.Step();
        Assert.Equal(0, a.ReserveCount);
        Assert.Equal("", sim.Armies.ReserveText(a));
    }

    [Fact]
    public void ManualAndAggressiveArmiesHoldNoReserve()
    {
        Assert.False(ArmySystem.StyleOf(ArmyStyle.Manual).Reserve);
        Assert.False(ArmySystem.StyleOf(ArmyStyle.Aggressive).Reserve);
        Assert.True(ArmySystem.StyleOf(ArmyStyle.Smart).Reserve);
        var (sim, a, _, _, _) = Field(Mixed, Mixed, theirX: 186);
        Assert.Equal(ArmyStyle.Smart, ArmySystem.StyleOf(a));
        sim.Schedule(sim.Tick, new ArmyStyleCommand(0, a.Id, ArmyStyle.Manual));
        sim.Step();
        Assert.False(a.HoldsReserve);
        Assert.Equal(ArmyStyle.Manual, ArmySystem.StyleOf(a));
    }

    [Fact]
    public void AComputerPlayersArmyHoldsNoReserveOfThisKind()
    {
        // Computer players hold back reserves of their own (AiPlayer.Reserve.cs); their armies do not.
        var (sim, a, _, _, _) = Field(Mixed, Mixed, computer: true, theirX: 186);
        for (int t = 0; t < 15 * Tps; t++) sim.Step();
        Assert.Equal(ReserveStep.None, a.Reserve);
    }

    [Fact]
    public void TheReserveCommandRoundTripsThroughTheLogAndPlaysTheSame()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n");
        log.Add(7, new ArmyReserveCommand(0, 3, false));
        var copy = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands, copy.Commands);
        Assert.Contains("7 army-reserve 0 3 off", log.ToString());

        ulong Play()
        {
            var (sim, _, _, _, _) = Field(Mixed, Mixed);
            for (int t = 0; t < 45 * Tps; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
