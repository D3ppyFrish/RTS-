using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Saving a match in progress and resuming it later (issue #379).</summary>
public class SaveGameTests
{
    private const int Tps = Simulation.TicksPerSecond;

    [Fact]
    public void ASavedGamesHeaderWritesAndReadsBackTheSame()
    {
        var log = CommandLog.UsualStart(42, 128, 64, 128, fog: true, players: 3);
        log.Ticks = 600;
        log.You = 1;
        log.Computers.Add((0, AiLevel.Hard, "vessa"));
        log.Computers.Add((2, AiLevel.Easy, null));
        log.StateHash = 0xDEADBEEF01234567UL;
        log.Add(10, new ResearchCommand(1, "farming"));

        var read = CommandLog.Parse(log.ToString());
        Assert.Equal(1, read.You);
        Assert.Equal(new (int, AiLevel, string?)[] { (0, AiLevel.Hard, "vessa"), (2, AiLevel.Easy, null) }, read.Computers);
        Assert.Equal(0xDEADBEEF01234567UL, read.StateHash);
        Assert.Equal(600, read.Ticks);
        Assert.Equal(3, read.Players);
        Assert.Equal(log.ToString(), read.ToString());

        // A replay says nothing of who played.
        var replay = CommandLog.Parse(CommandLog.UsualStart(42, 128, 64, 128).ToString());
        Assert.Null(replay.You);
        Assert.Empty(replay.Computers);
        Assert.Null(replay.StateHash);
        Assert.Throws<FormatException>(() => CommandLog.Parse("rts-log 1\nseed 1\nworld 64 16 64\ncomputer 1 Genius\n"));
    }

    [Fact]
    public void AResumedMatchWithComputerPlayersPlaysOnExactlyAsIfItHadNeverStopped()
    {
        long saveAt = 3 * 60 * Tps, endAt = 6 * 60 * Tps;
        var levels = new[] { AiLevel.Hard, AiLevel.Normal };

        // The match played straight through, as the game plays it: each computer player thinks, then the tick.
        var log = CommandLog.UsualStart(3, 256, 64, 256, fog: true);
        var sim = log.CreateSimulation();
        sim.Recording = log;
        var ais = sim.Match.Players.Select((p, i) => new AiPlayer(p, log.Seed, levels[i])).ToList();
        void Issue(Command c) => sim.Schedule(sim.Tick, c);
        string? saved = null;
        while (sim.Tick < endAt)
        {
            if (sim.Tick == saveAt)
            {
                // Saved here, as the game saves: who plays, the computer players and the state hash at this tick.
                saved = MatchResume.Save(sim, 0, ais.Skip(1)).ToString();
                Assert.Null(log.You); // the recording itself is left as it was
            }
            ais[0].Think(sim, Issue); // player 0 stands in for you, giving orders of its own ahead of the tick...
            ais[1].Think(sim, Issue); // ...and player 1 is the computer
            sim.Step();
        }
        Assert.NotNull(saved);
        int computerOrdersAfter = log.Commands.Count(c => c.Tick >= saveAt && c.Command.PlayerId == 1);
        Assert.True(computerOrdersAfter > 20, $"the computer player should keep giving orders after the save, gave {computerOrdersAfter}");

        // Resumed from the file: played back to the save, then on, with the same orders from "you".
        var resume = new MatchResume(CommandLog.Parse(saved!)).PlayAll();
        Assert.True(resume.Done);
        Assert.True(resume.Matches);
        Assert.Equal(saveAt, resume.Sim.Tick);
        var computer = Assert.Single(resume.Computers);
        Assert.Equal((1, AiLevel.Normal), (computer.Player, computer.Level));
        var again = resume.Sim;
        var yours = log.Commands.Where(c => c.Tick >= saveAt && c.Command.PlayerId == 0).ToList();
        int next = 0;
        void IssueAgain(Command c) => again.Schedule(again.Tick, c);
        while (again.Tick < endAt)
        {
            while (next < yours.Count && yours[next].Tick == again.Tick) again.Schedule(again.Tick, yours[next++].Command);
            computer.Think(again, IssueAgain);
            again.Step();
        }
        Assert.Equal(sim.StateHash(), again.StateHash());
        // It recorded on, so saving again (or the replay at the end) holds the whole match.
        Assert.Equal(endAt, again.Recording!.Ticks);
        Assert.Equal(log.Commands.Count, again.Recording.Commands.Count);
        Assert.Equal(sim.StateHash(), MatchReplay.Run(CommandLog.Parse(again.Recording.ToString()), 1000)[^1].Hash);
    }

    [Fact]
    public void ASaveThatDoesNotPlayBackToTheSameStateIsReported()
    {
        var log = CommandLog.UsualStart(7, 128, 64, 128);
        var sim = log.CreateSimulation();
        sim.Recording = log;
        sim.Run(200);
        log.StateHash = sim.StateHash();
        var good = new MatchResume(CommandLog.Parse(log.ToString()));
        Assert.False(good.Advance(50)); // a few ticks at a time, for a progress bar
        Assert.Equal(50, good.Sim.Tick);
        Assert.True(good.PlayAll().Matches);

        log.StateHash ^= 1; // as if the rules had changed since it was saved
        var bad = new MatchResume(CommandLog.Parse(log.ToString())).PlayAll();
        Assert.True(bad.Done);
        Assert.False(bad.Matches);
    }

    [Fact]
    public void OrdersGivenWhilePausedAreKeptInTheSaveAndCarriedOutAfterIt()
    {
        var log = CommandLog.UsualStart(7, 128, 64, 128);
        var sim = log.CreateSimulation();
        sim.Recording = log;
        sim.Run(100);
        // Paused: an order is given, not yet carried out, and the game saved.
        int worker = sim.Units.Id[Enumerable.Range(0, sim.Units.Count).First(i => sim.Units.Owner[i] == 0)];
        var order = new MoveCommand(0, new[] { worker }, 20, 20);
        sim.Schedule(sim.Tick, order);
        var saved = CommandLog.Parse(MatchResume.Save(sim, 0, Array.Empty<AiPlayer>()).ToString());
        Assert.Equal(new LoggedCommand(100, order), saved.Commands[^1]);
        Assert.Equal(100, saved.Ticks);

        var resume = new MatchResume(saved).PlayAll();
        Assert.True(resume.Matches);
        sim.Run(200);
        resume.Sim.Run(200);
        Assert.Equal(sim.StateHash(), resume.Sim.StateHash());
        Assert.Equal(log.Commands, resume.Sim.Recording!.Commands); // recorded once, when carried out
    }

    [Fact]
    public void RecordingOnStartsOnlyFromTheTickTheLogReaches()
    {
        var log = CommandLog.UsualStart(7, 128, 64, 128);
        var sim = log.CreateSimulation();
        sim.Run(10);
        Assert.Throws<InvalidOperationException>(() => sim.Recording = log.Continue()); // the log is at tick 0
        log.Ticks = 10;
        sim.Recording = log.Continue();
        Assert.Equal(10, sim.Recording.Ticks);
    }
}
