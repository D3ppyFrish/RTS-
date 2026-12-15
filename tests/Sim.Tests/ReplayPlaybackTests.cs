using System;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

public class ReplayPlaybackTests
{
    private static CommandLog SmallMatch(ulong seed = 7) =>
        ScriptedMatch.Generate(seed, 64, 32, 64, ticks: 400, startUnits: 20);

    [Fact]
    public void WatchingAReplayTickByTickEndsAsTheMatchDid()
    {
        var log = SmallMatch(3);
        var watched = new ReplayPlayback(log);
        Assert.Equal(0, watched.Permille);
        int ticks = 0;
        while (watched.Step()) ticks++;
        Assert.Equal(log.Ticks, ticks);
        Assert.True(watched.AtEnd);
        Assert.Equal(1000, watched.Permille);
        Assert.False(watched.Step()); // it stops at the end of the match
        Assert.Equal(log.Ticks, watched.Sim.Tick);
        Assert.Equal(MatchReplay.Run(log, 1000)[^1].Hash, watched.Sim.StateHash());
    }

    [Fact]
    public void SkippingAheadReachesTheSameStateAsWatching()
    {
        var log = SmallMatch(5);
        var watched = new ReplayPlayback(log);
        watched.Advance(150);
        var skipped = new ReplayPlayback(log);
        Assert.Equal(150, skipped.SkipTo(150));
        Assert.Equal(watched.Sim.StateHash(), skipped.Sim.StateHash());
        Assert.Equal(375, skipped.Permille);
        // Skipping past the end stops at the end.
        Assert.Equal(log.Ticks - 150, skipped.SkipTo(log.Ticks + 1000));
        Assert.True(skipped.AtEnd);
        Assert.Equal(0, skipped.SkipTo(0)); // nor does it go back
    }

    [Fact]
    public void OrdersGivenWhileWatchingAreDropped()
    {
        var log = SmallMatch(9);
        var watched = new ReplayPlayback(log);
        watched.Advance(10);
        foreach (int p in watched.Sim.Match.Players) watched.Sim.Schedule(watched.Sim.Tick, new SurrenderCommand(p));
        watched.SkipTo(log.Ticks);
        Assert.Equal(MatchReplay.Run(log, 1000)[^1].Hash, watched.Sim.StateHash());
    }

    [Fact]
    public void AReplayOfTheGameAsItIsSavedPlaysBackToItsEnd()
    {
        // The game's own header, as a finished match's replay is saved: a surrender ends it.
        var log = CommandLog.UsualStart(11, 128, 48, 128);
        log.Add(0, new SurrenderCommand(1));
        log.Ticks = 40;
        var watched = new ReplayPlayback(CommandLog.Parse(log.ToString()));
        watched.SkipTo(log.Ticks);
        Assert.True(watched.AtEnd);
        Assert.False(watched.Sim.Match.InPlay(1));
    }

    [Fact]
    public void AReplayMadeWithOtherGameDataIsRefused()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\ncontent 0000000000000001\nticks 10\n");
        Assert.Throws<InvalidOperationException>(() => new ReplayPlayback(log));
    }
}
