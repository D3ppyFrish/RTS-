using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players setting ambushes (see <c>AiPlayer.Ambush.cs</c>): by their leader's temperament and their level, a party
/// sent out as an army to lie in wait on the way their rivals come, home again when its time is up.
/// </summary>
public class AiAmbushTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>
    /// Player 0 (the computer player) at (20, 96) with 16 spearmen and 4 archers, a wood across the way at x 54 to 68, and
    /// player 1 (no orders) at (170, 96) with 4 spearmen holding by its town hall.
    /// </summary>
    private static (Simulation Sim, AiPlayer Ai) Scene(AiLevel level, string leader, bool wood = true, (int X, int Z)? rocks = null)
    {
        var w = TestWorlds.Flat(192, 16, 192, Ground);
        if (wood)
            for (int x = 54; x <= 68; x += 3)
                for (int z = 84; z <= 108; z += 3)
                    TestWorlds.Tree(w, x, z, 4);
        // Boulders (bedrock, so nobody quarries or fells them) from rocks, 15 columns each way.
        if (rocks is var (rx, rz))
            for (int x = rx; x <= rx + 15; x += 3)
                for (int z = rz; z <= rz + 15; z += 3)
                    TestWorlds.Box(w, x, Ground + 1, z, x, Ground + 2, z, BlockType.Bedrock);
        var sim = TestWorlds.Sim(w);
        sim.Map.Starts.Add(new StartArea(0, 20, Ground + 1, 96));
        sim.Map.Starts.Add(new StartArea(1, 170, Ground + 1, 96));
        sim.PlaceStartingBuildings();
        for (int k = 0; k < 20; k++) sim.SpawnUnit(0, k < 4 ? "archer" : "spearman", 10 + k % 10, 106 + k / 10 * 2);
        var guards = new List<int>();
        for (int k = 0; k < 4; k++) guards.Add(sim.SpawnUnit(1, "spearman", 160 + k, 108));
        sim.Schedule(0, new StanceCommand(1, guards.ToArray(), UnitStance.Hold));
        return (sim, new AiPlayer(0, 1, level, leader));
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static string Story(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => j.Text));

    [Fact]
    public void AmbushesSuitSchemersFromNormalUpAndRaidersAndBuildersAtHard()
    {
        foreach (var t in Enum.GetValues<Temperament>())
        {
            Assert.Null(AiPlayer.AmbushPlan(AiLevel.Classic, t));
            Assert.Null(AiPlayer.AmbushPlan(AiLevel.Easy, t));
        }
        Assert.NotNull(AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Schemer));
        Assert.Null(AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Raider));
        Assert.Null(AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Builder));
        Assert.Null(AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Steady));
        var raider = AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Raider)!.Value;
        var builder = AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Builder)!.Value;
        var schemer = AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Schemer)!.Value;
        Assert.True(raider.Distance > schemer.Distance && schemer.Distance > builder.Distance); // raiders lie furthest out
        Assert.True(raider.From < builder.From); // and soonest
        Assert.True(raider.Party > builder.Party);
    }

    [Fact]
    public void ASchemerLaysAnAmbushInTheWoodsOnTheWayItsRivalsCome()
    {
        var (sim, ai) = Scene(AiLevel.Normal, "selvarrow");
        Play(sim, ai, () => false, 2);
        Assert.Equal(Temperament.Schemer, ai.Temperament);
        var (from, party, distance) = AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Schemer)!.Value;
        Assert.True(Play(sim, ai, () => ai.AmbushArmy != 0, from + 30 * Tps), Story(ai));
        Assert.True(sim.Tick >= from);
        Play(sim, ai, () => false, 2 * Tps); // its goal given
        var a = sim.Armies.Get(ai.AmbushArmy)!;
        Assert.Equal(ArmyGoal.Ambush, a.Goal);
        Assert.Equal(party, a.Count);
        Assert.InRange(a.X, 20 + distance - 4, 20 + distance + 4); // on the line to the rival's town hall
        Assert.True(a.Members.Count(id => sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(id)]].IsRanged) == 4); // archers first

        // It gets into cover in the wood and lies in wait there, its soldiers kept out of the rest of its plans.
        Assert.True(Play(sim, ai, () => a.Ambush == AmbushStep.Waiting, 90 * Tps), Story(ai));
        Assert.True(a.CoverCount > 0);
        Assert.True(a.HiddenCount > 0);
        Assert.Contains("lie in wait", Story(ai));
        Assert.Equal(1, ai.AmbushesLaid);
    }

    [Fact]
    public void ItsAmbushPartyComesHomeWhenItHasWaitedLongEnoughAndTheNextIsLaidLater()
    {
        // Its workers fell the wood before 8 minutes: boulders by the way give it cover all the same.
        var (sim, ai) = Scene(AiLevel.Hard, "maudrin", rocks: (40, 90));
        Play(sim, ai, () => false, 2);
        Assert.Equal(Temperament.Builder, ai.Temperament);
        var (from, _, _) = AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Builder)!.Value;
        Assert.True(Play(sim, ai, () => ai.AmbushArmy != 0, from + 30 * Tps), Story(ai));
        var ids = sim.Armies.Get(ai.AmbushArmy)!.Members.ToList();
        Assert.True(Play(sim, ai, () => ai.AmbushArmy == 0, AiPlayer.AmbushOutTicks + 10 * Tps), Story(ai));
        Assert.Contains("comes home", Story(ai));
        Play(sim, ai, () => false, 2 * Tps);
        Assert.All(ids.Where(sim.Units.Exists), id => Assert.Null(sim.Armies.Of(id))); // out of the army again
        Assert.Equal(1, ai.AmbushesLaid);
        Play(sim, ai, () => false, AiPlayer.AmbushAgainTicks - 10 * Tps);
        Assert.Equal(1, ai.AmbushesLaid); // not again too soon
    }

    [Fact]
    public void AnAmbushThatCaughtNobodyIsSpentAndTheNextIsLaidSomewhereElse()
    {
        // Battle lessons (ArmySystem.Lessons.cs): a rival that met the trap there marches round it, so it moves on.
        var (sim, ai) = Scene(AiLevel.Hard, "maudrin", rocks: (40, 90));
        var (from, _, _) = AiPlayer.AmbushPlan(AiLevel.Hard, Temperament.Builder)!.Value;
        Assert.True(Play(sim, ai, () => ai.AmbushArmy != 0, from + 30 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps);
        var first = sim.Armies.Get(ai.AmbushArmy)!;
        var (fx, fz) = (first.X, first.Z);
        Assert.True(Play(sim, ai, () => ai.AmbushArmy == 0, AiPlayer.AmbushOutTicks + 10 * Tps), Story(ai));
        Assert.True(Play(sim, ai, () => ai.AmbushArmy != 0 && sim.Armies.Get(ai.AmbushArmy) is { } amb && ArmySystem.Ambushes(amb),
            AiPlayer.AmbushAgainTicks + 30 * Tps), Story(ai));
        var next = sim.Armies.Get(ai.AmbushArmy)!;
        long d2 = (long)(next.X - fx) * (next.X - fx) + (long)(next.Z - fz) * (next.Z - fz);
        Assert.True(d2 >= (long)ArmySystem.TrapMerge * ArmySystem.TrapMerge, $"first at {fx},{fz}, next at {next.X},{next.Z}");
    }

    [Fact]
    public void WithNoCoverOnTheWayItSendsNoParty()
    {
        // Open grass all the way: a party sent there would find no cover and walk home again, time after time.
        var (sim, ai) = Scene(AiLevel.Normal, "selvarrow", wood: false);
        var (from, _, _) = AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Schemer)!.Value;
        Play(sim, ai, () => false, from + 30 * Tps);
        Assert.Equal(0, ai.AmbushesLaid);
        Assert.Contains("finds no cover", Story(ai));
    }

    [Fact]
    public void ItLaysItsTrapByTheCoverNearestTheWay()
    {
        // No wood, but boulders off the way to the south (z 112 to 127), round the spot it would lie at (x 60): the trap
        // moves off the line toward them.
        var (sim, ai) = Scene(AiLevel.Normal, "selvarrow", wood: false, rocks: (50, 112));
        var (from, _, distance) = AiPlayer.AmbushPlan(AiLevel.Normal, Temperament.Schemer)!.Value;
        Assert.True(Play(sim, ai, () => ai.AmbushArmy != 0, from + 30 * Tps), Story(ai));
        Play(sim, ai, () => false, 2 * Tps);
        var a = sim.Armies.Get(ai.AmbushArmy)!;
        Assert.Equal(ArmyGoal.Ambush, a.Goal);
        Assert.True(a.Z > 96, $"trap at {a.X},{a.Z}");
        Assert.InRange(a.X, 20 + distance - 20, 20 + distance + 20);
        Assert.True(Play(sim, ai, () => a.Ambush == AmbushStep.Waiting, 90 * Tps), Story(ai));
        Assert.True(a.CoverCount > 0, Story(ai));
    }

    [Fact]
    public void ASteadyLeaderNeverLaysOne()
    {
        var (sim, ai) = Scene(AiLevel.Hard, "bram");
        Play(sim, ai, () => false, 2);
        Assert.Equal(Temperament.Steady, ai.Temperament);
        Play(sim, ai, () => ai.AmbushesLaid > 0, 6 * 60 * Tps);
        Assert.Equal(0, ai.AmbushesLaid);
    }
}
