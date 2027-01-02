using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hard finishes a beaten rival (issue #614): in a free-for-all it weighs the rival it would hit; late on, a look at an
/// unguarded town sets aside the starting army it takes an unseen rival to have; a wave beaten by the wild is not taken
/// as the rival's strength.
/// </summary>
public class AiFinishTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    private static Simulation WithStarts(int size, params (int X, int Z)[] starts)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static bool Play(Simulation sim, IReadOnlyList<AiPlayer> players, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            foreach (var ai in players) ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static string Story(AiPlayer ai) => string.Join("\n", ai.Journal.Select(j => $"{j.Tick / Tps}s {j.Text}"));

    /// <summary>A Hard player 0 (led by Bram) with a rider and 12 spearmen, then more up to the given number.</summary>
    private static (AiPlayer Ai, AiPlayer[] Players) Hard(Simulation sim, int spearmen, bool late = true)
    {
        sim.TestMode = true;
        sim.SpawnUnit(0, "rider", 24, 104);
        for (int k = 0; k < 12; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        var ai = new AiPlayer(0, 1, AiLevel.Hard, "bram") { JointAttacks = false };
        ai.PushFromTick = late ? 0 : long.MaxValue;
        var players = new[] { ai };
        // It takes the enemy to have at least the army it started with: the rest come after.
        Play(sim, players, () => false, Tps);
        for (int k = 12; k < spearmen; k++) sim.SpawnUnit(0, "spearman", 6 + k % 14, 104 + k / 14);
        return (ai, players);
    }

    [Fact]
    public void InAFreeForAllHardWeighsTheArmyOfTheRivalItWouldHit()
    {
        // Player 1's town stands empty; player 2 has a big army at home. Without the fog Hard sees both.
        var sim = WithStarts(192, (20, 96), (170, 96), (96, 176));
        for (int k = 0; k < 40; k++) sim.SpawnUnit(2, "spearman", 80 + k % 20, 160 + k / 20);
        var (ai, players) = Hard(sim, 36);
        // A tower of its own by player 2's town lets it see that army.
        sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 92, 141);
        Play(sim, players, () => false, 2 * Tps);
        // Against everyone it reckons with player 2's army too; against player 1, with a starting army.
        Assert.True(ai.ReckonWith(sim) > 2 * ai.ReckonWith(sim, 1), $"{ai.ReckonWith(sim)} {ai.ReckonWith(sim, 1)}");
        Assert.True(Play(sim, players, () => ai.Waves == 1, 2 * 60 * Tps), Story(ai));
        Assert.Contains(ai.Journal, j => j.Text.StartsWith("sends a wave") && j.Text.Contains("TownHall at 170,96"));
    }

    [Fact]
    public void AFinalPushOnOneRivalIsNotEndedByAnotherRivalsTownDrawingLevelInGuard()
    {
        // Player 1's town stands empty; player 2's army, bigger than Hard's, waits away from its town, which a tower
        // guards. Without the fog Hard sees it all, and pushes on player 1.
        var sim = WithStarts(192, (20, 96), (170, 96), (96, 176));
        for (int k = 0; k < 70; k++) sim.SpawnUnit(2, "spearman", 86 + k % 20, 120 + k / 20);
        sim.Economy.PlaceFinished(2, sim.Content.Building("watchtower"), 104, 176);
        var (ai, players) = Hard(sim, 60);
        Assert.True(Play(sim, players, () => ai.Pushing, 5 * Tps), Story(ai));
        // Two towers by player 1's town now make player 2's the least guarded: the push still weighs player 1.
        sim.Economy.PlaceFinished(1, sim.Content.Building("watchtower"), 162, 88);
        sim.Economy.PlaceFinished(1, sim.Content.Building("watchtower"), 178, 88);
        Play(sim, players, () => false, 3 * Tps);
        Assert.True(ai.Pushing, Story(ai));
        Assert.DoesNotContain(ai.Journal, j => j.Text.StartsWith("has lost its edge"));
    }

    [Fact]
    public void ARivalsWorkerByItsTownDoesNotHoldBackItsWaves()
    {
        // A worker of player 1's always by Hard's town hall (another in its place as each falls): no soldier, no threat.
        var sim = WithStarts(192, (20, 96), (170, 96));
        var (ai, players) = Hard(sim, 40);
        int worker = 0;
        bool Sent()
        {
            if (!sim.Units.Exists(worker)) worker = sim.SpawnUnit(1, "worker", 30, 90);
            return ai.Waves == 1;
        }
        Assert.True(Play(sim, players, Sent, 60 * Tps), Story(ai));
    }

    [Fact]
    public void LateOnALookAtAnUnguardedTownSetsTheStartingArmyAside()
    {
        foreach (bool late in new[] { false, true })
        {
            // Under the fog, its soldiers (a few more than it started with) are not worth a wave against a starting army.
            var sim = WithStarts(192, (20, 96), (170, 96));
            sim.Fog = true;
            var (ai, players) = Hard(sim, 16, late);
            Play(sim, players, () => ai.Waves == 1, 3 * 60 * Tps);
            Assert.True(late == (ai.Waves == 1), Story(ai));
            Assert.Equal(late, ai.Journal.Any(j => j.Text.StartsWith("its scout gets a look at their town unchased")));
            if (late) Assert.Contains(ai.Journal, j => j.Text.StartsWith("sends a wave") && j.Text.Contains("reckons with 0k"));
        }
    }

    [Fact]
    public void LateOnWithNobodyFastEnoughItsLookGoesWithASlowSoldier()
    {
        foreach (bool late in new[] { false, true })
        {
            // As above, but its rider is gone: only spearmen, none fast enough to scout (CI seed 3).
            var sim = WithStarts(192, (20, 96), (170, 96));
            sim.Fog = true;
            var (ai, players) = Hard(sim, 16, late);
            for (int i = sim.Units.Count - 1; i >= 0; i--)
                if (sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Id == "rider") sim.Units.RemoveAt(i);
            Play(sim, players, () => ai.Waves == 1, 4 * 60 * Tps);
            Assert.True(late == (ai.Waves == 1), Story(ai));
            Assert.Equal(late, ai.Journal.Any(j => j.Text.StartsWith("its scout gets a look at their town unchased")));
        }
    }

    /// <summary>
    /// Late on, any of its own that sees a rival's town hall (a caravan trading there, say) is a look: with its scouts all
    /// gone it still finds the town unguarded and sends its wave (CI seed 3, issue #614).
    /// </summary>
    [Fact]
    public void LateOnAnyOfItsOwnSeeingTheirTownHallIsALook()
    {
        foreach (bool late in new[] { false, true })
        {
            var sim = WithStarts(192, (20, 96), (170, 96));
            sim.Fog = true;
            var (ai, players) = Hard(sim, 16, late);
            // Nobody to scout with: its soldiers are all spearmen. A watchtower of its own looks into their town.
            for (int i = sim.Units.Count - 1; i >= 0; i--)
                if (sim.Units.Owner[i] == 0 && sim.Content.Units[sim.Units.Def[i]].Id == "rider") sim.Units.RemoveAt(i);
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 158, 90));
            Play(sim, players, () => ai.Waves == 1, 60 * Tps);
            Assert.Equal(late, ai.Journal.Any(j => j.Text.StartsWith("sees their town hall")));
            Assert.True(late == (ai.Waves == 1), Story(ai));
        }
    }

    [Fact]
    public void AWaveWaitingForItsLookKeepsTheSoldiersAForayWouldTake()
    {
        foreach (bool late in new[] { false, true })
        {
            // Under the fog, too few for a wave against a starting army but enough to spare for a foray party, and a
            // storehouse of the rival's far from their town in sight of a watchtower of its own.
            var sim = WithStarts(192, (20, 96), (170, 96));
            sim.Fog = true;
            Assert.NotNull(sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 110, 24));
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 100, 30));
            var (ai, players) = Hard(sim, 16, late);
            // Late on is from the time of its first forays here: the look and the foray both come up at once.
            if (late) ai.PushFromTick = AiPlayer.ForayTicks;
            if (!late)
            {
                // With no look to wait for, the party goes as soon as forays do.
                Assert.True(Play(sim, players, () => ai.Forays == 1, AiPlayer.ForayTicks + 30 * Tps), Story(ai));
                Assert.Equal(0, ai.Waves);
                continue;
            }
            // Waiting for its scout's look at their town, it sends no party: the wave that look lets go takes them all.
            Assert.True(Play(sim, players, () => ai.Waves == 1, AiPlayer.ForayTicks + 3 * 60 * Tps), Story(ai));
            Assert.True(sim.Tick >= AiPlayer.ForayTicks, Story(ai));
            Assert.Contains(ai.Journal, j => j.Text.StartsWith("its scout gets a look at their town unchased"));
            Assert.Equal(0, ai.Forays);
            Assert.True(ai.Wave.Count >= 12, Story(ai));
        }
    }

    [Fact]
    public void AWaveBeatenByTheWildIsNotTakenAsTheRivalsStrength()
    {
        var sim = WithStarts(192, (20, 96), (170, 96));
        var (ai, players) = Hard(sim, 30);
        long start = ai.ReckonWith(sim);
        Assert.True(Play(sim, players, () => ai.Waves == 1 && ai.Wave.Count > 0, 2 * 60 * Tps), Story(ai));
        // Let it get under way, then a pack of wild wolves falls on it half way.
        Play(sim, players, () => false, 15 * Tps);
        var u = sim.Units;
        int lead = u.IndexOf(ai.Wave[0]);
        int x = u.X[lead].FloorToInt(), z = u.Z[lead].FloorToInt();
        for (int k = 0; k < 60; k++) sim.SpawnUnit(Simulation.WildPlayer, "werewolf", x + k % 10 - 5, z + 4 + k / 10);
        Assert.True(Play(sim, players, () => ai.Journal.Any(j => j.Text.StartsWith("its wave is beaten")), 2 * 60 * Tps), Story(ai));
        Assert.Equal(start, ai.ReckonWith(sim));
    }

    /// <summary>
    /// In a free-for-all down to one rival, Hard looks for the last one round the guesses at a town that a rival out of the
    /// match does not explain, not round the town it last saw (seed 1 of ai-ffa, issue #614: the Orcs searched the far side
    /// of the map round the Deepfolk's razed town for half an hour while the Elves stood on their own coast).
    /// </summary>
    [Fact]
    public void WithOneRivalLeftItLooksRoundTheGuessesThatAreLeftNotTheRazedTown()
    {
        {
            // Player 2 stands across the map from player 0, player 1 straight across the other way, some way off that guess.
            var sim = WithStarts(384, (30, 60), (343, 110), (343, 323));
            sim.Fog = true;
            sim.TestMode = true;
            var (hx, hz) = Middle(sim.Economy.TownHall(0)!);
            // Its watchtowers look at the other two guesses (straight across each way): nothing at either.
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), 383 - hx - 1, hz - 1));
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), hx - 1, 383 - hz - 1));
            // And one beside player 2's town hall: it knows that one. Then player 2 is razed out of the match.
            var theirs = sim.Economy.TownHall(2)!;
            Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("watchtower"), theirs.X - 8, theirs.Z));
            int rider = sim.SpawnUnit(0, "rider", hx + 4, hz + 8);
            for (int k = 0; k < 40; k++) sim.SpawnUnit(0, "spearman", hx - 10 + k % 20, hz + 10 + k / 20);
            var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false, PushFromTick = 0 };
            var players = new[] { ai };
            Play(sim, players, () => ai.KnowsEnemyHall, 5 * Tps);
            var (tx, tz) = Middle(theirs);
            Assert.True(ai.KnowsEnemyHall, $"hall {theirs.X},{theirs.Z} {theirs.Def.SizeX} sees {sim.Vision.At(0, tx, tz)} {sim.Vision.At(0, theirs.X - 7, theirs.Z+1)} {Story(ai)}");
            foreach (var t in theirs.Def.Blocks) sim.Schedule(sim.Tick, new DigCommand(2, theirs.X + t.X, theirs.Y + t.Y, theirs.Z + t.Z));
            Assert.True(Play(sim, players, () => !sim.Match.InPlay(2) && !ai.KnowsEnemyHall, 5 * Tps), "player 2 to be out");
            Assert.True(Play(sim, players, () => ai.KnowsEnemyHall, 5 * 60 * Tps), Story(ai));
        }
    }

    [Fact]
    public void ItLooksRoundEveryGuessNearByBeforeFarOutRoundOne()
    {
        // Player 2 across the map from player 0 is out before player 0 ever saw its town; player 1 stands 41 columns
        // off the guess straight across. Before, the wave searched the ground within 96 columns of the first guess,
        // player 2's empty town, before it looked round the next (issue #614, seed 2 of ai-ffa.sh: ten minutes).
        var sim = WithStarts(384, (30, 60), (325, 90), (343, 323));
        sim.Fog = true;
        sim.TestMode = true;
        var (hx, hz) = Middle(sim.Economy.TownHall(0)!);
        var theirs = sim.Economy.TownHall(2)!;
        foreach (var t in theirs.Def.Blocks) sim.Schedule(0, new DigCommand(2, theirs.X + t.X, theirs.Y + t.Y, theirs.Z + t.Z));
        sim.SpawnUnit(0, "rider", hx + 4, hz + 8);
        for (int k = 0; k < 40; k++) sim.SpawnUnit(0, "spearman", hx - 10 + k % 20, hz + 10 + k / 20);
        var ai = new AiPlayer(0, 1, AiLevel.Hard) { JointAttacks = false, PushFromTick = 0 };
        var players = new[] { ai };
        Assert.True(Play(sim, players, () => !sim.Match.InPlay(2), 5 * Tps), "player 2 to be out");
        // Found in four and a half minutes; before, in nearly six.
        Assert.True(Play(sim, players, () => ai.KnowsEnemyHall, 5 * 60 * Tps), Story(ai));
    }

    [Fact]
    public void AWaveStoppedAtTheWallRoundTheTownItIsAfterGoesAtTheTownHallThroughIt()
    {
        // Player 1's town hall stands inside a ring of stone wall 18 columns out, its gate shut to Hard. Before, the
        // wave walked up to the wall, stood there short of the town hall's door, and was sent on at it again and again
        // (issue #614, seeds 2 and 8 of ai-ffa.sh): it never set on the building, which breaks a way through a wall.
        var sim = WithStarts(192, (20, 96), (170, 96));
        var hall = sim.Buildings.All.First(b => b.Owner == 1 && b.Def.Kind == Rts.Sim.Economy.BuildingKind.TownHall);
        var (hx, hz) = Middle(hall);
        const int R = 18;
        var gate = sim.Economy.PlaceFinished(1, sim.Content.Building("stone_gate"), hx - R, hz);
        Assert.NotNull(gate);
        for (int k = -R; k <= R; k++)
        foreach (var (x, z) in new[] { (hx + k, hz - R), (hx + k, hz + R), (hx - R, hz + k), (hx + R, hz + k) })
            if (x >= 0 && x < 192 && sim.Buildings.AtColumn(x, z) == null)
                sim.Economy.PlaceFinished(1, sim.Content.Building("stone_wall"), x, z);
        var (ai, players) = Hard(sim, 40);
        Assert.True(Play(sim, players, () => ai.Waves == 1, 2 * 60 * Tps), Story(ai));
        int whole = hall.Health;
        Assert.True(Play(sim, players, () => hall.Health < whole || sim.Buildings.Get(hall.Id) == null, 6 * 60 * Tps),
            $"hall {hall.Health}/{whole}\n{Story(ai)}");
    }

    private static (int X, int Z) Middle(Rts.Sim.Economy.Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);
}
