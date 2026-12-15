using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Rts.Sim.AI;
using Rts.Sim.Net;
using Rts.Sim.Replay;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #409: spectators who watch a networked match without playing (see <see cref="LockstepSession.Watching"/>).</summary>
public class WatchTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Turn = LockstepSession.TicksPerTurn;

    private static CommandLog Header() => CommandLog.UsualStart(3, 256, 64, 256);

    /// <summary>Two players on one hub with a computer player each, peer k playing player k.</summary>
    private static (LoopbackHub Hub, NetSetup Setup, List<Simulation> Sims, List<LockstepSession> Sessions) TwoPlayers(bool computers = true)
    {
        var header = Header();
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, header.Players));
        var hub = new LoopbackHub(2);
        var sims = new List<Simulation> { header.CreateSimulation(), header.CreateSimulation() };
        var sessions = new List<LockstepSession> { new(sims[0], hub.Links[0], setup), new(sims[1], hub.Links[1], setup) };
        if (computers)
            for (int k = 0; k < 2; k++)
            {
                var ai = new AiPlayer(k, header.Seed, AiLevel.Classic);
                var sim = sims[k];
                var session = sessions[k];
                session.BeforeTick = () => ai.Think(sim, session.Issue);
            }
        return (hub, setup, sims, sessions);
    }

    /// <summary>A spectator's PC: its simulation from the setup and its session on <paramref name="link"/>.</summary>
    private static (Simulation Sim, LockstepSession Session) Watcher(NetSetup setup, INetLink link)
    {
        var sim = setup.Header.CreateSimulation();
        return (sim, new LockstepSession(sim, link, setup));
    }

    /// <summary>Advances the sessions a few ticks at a time, in turn, until each has run <paramref name="ticks"/> (or none can move).</summary>
    private static void RunAll(IReadOnlyList<LockstepSession> sessions, IReadOnlyList<Simulation> sims, long ticks, int step = 3)
    {
        for (int round = 0; round < 1_000_000; round++)
        {
            bool moved = false, done = true;
            for (int k = 0; k < sessions.Count; k++)
            {
                if (sims[k].Tick >= ticks) continue;
                done = false;
                moved |= sessions[k].Advance((int)Math.Min(step, ticks - sims[k].Tick)) > 0;
            }
            if (done || !moved) return;
        }
    }

    [Fact]
    public void A_spectator_is_numbered_apart_from_the_players_and_its_start_message_reads()
    {
        var header = CommandLog.UsualStart(9, 256, 64, 256, players: 3);
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 3));

        var (peer, back) = NetSetup.ParseStart(setup.StartMessage(NetSetup.FirstWatcher + 1));

        Assert.Equal(NetSetup.FirstWatcher + 1, peer);
        Assert.True(NetSetup.IsWatcher(peer));
        Assert.False(NetSetup.IsWatcher(setup.Peers - 1));
        Assert.Equal(2, back.Peers);
        Assert.Equal(-1, back.PeerOf(3));
        // A number past the players that is no spectator's is no peer.
        Assert.Throws<FormatException>(() => NetSetup.ParseStart(setup.StartMessage(5)));
    }

    [Fact]
    public void A_spectator_from_the_start_sees_the_same_match_and_takes_no_part()
    {
        var (hub, setup, sims, sessions) = TwoPlayers();
        var (wsim, watch) = Watcher(setup, hub.Watch());
        var log = CommandLog.Parse(setup.Header.ToString());
        wsim.Recording = log;
        sims.Add(wsim);
        sessions.Add(watch);

        Assert.True(watch.Watching);
        Assert.False(sessions[0].Watching);
        Assert.Empty(watch.Controlled);
        Assert.Equal(0, watch.PausesLeft(watch.Peer));
        Assert.False(watch.Pause());
        Assert.Throws<ArgumentException>(() => watch.Issue(new SurrenderCommand(0)));
        RunAll(sessions, sims, 10 * Tps);
        // An order the game schedules on a spectator's PC (a click, say) is dropped: it would change only this PC.
        wsim.Schedule(wsim.Tick, new SurrenderCommand(1));

        RunAll(sessions, sims, 2 * 60 * Tps);

        Assert.All(sims, s => Assert.Equal(2 * 60 * Tps, s.Tick));
        Assert.Equal(sims[0].StateHash(), wsim.StateHash());
        Assert.True(wsim.Match.InPlay(1));
        Assert.All(sessions, s => Assert.Equal(-1, s.DesyncTurn));
        Assert.False(watch.CatchingUp);
        // It records the players' match as its replay.
        Assert.DoesNotContain(log.Commands, c => c.Command is SurrenderCommand);
        Assert.Contains(log.Commands, c => c.Command.PlayerId == 1);
        MatchReplay.Run(log, 60 * Tps, out var replayed);
        Assert.Equal(sims[0].StateHash(), replayed.StateHash());
    }

    [Fact]
    public void The_players_never_wait_on_a_slow_spectator()
    {
        var (hub, setup, sims, sessions) = TwoPlayers(computers: false);
        var link = hub.Watch();
        var (wsim, watch) = Watcher(setup, link);
        hub.Hold(link.Peer);

        RunAll(new[] { sessions[0], sessions[1], watch }, new[] { sims[0], sims[1], wsim }, 40 * Turn);

        // The players play on; the spectator, hearing nothing, stops once the empty first turns run out.
        Assert.Equal(40 * Turn, sims[0].Tick);
        Assert.Equal(40 * Turn, sims[1].Tick);
        Assert.False(sessions[0].Waiting);
        Assert.Equal(LockstepSession.InputDelay * Turn, wsim.Tick);
        Assert.True(watch.Waiting);

        hub.Hold(link.Peer, false);
        RunAll(new[] { watch }, new[] { wsim }, 40 * Turn);

        Assert.Equal(40 * Turn, wsim.Tick);
        Assert.Equal(sims[0].StateHash(), wsim.StateHash());
    }

    [Fact]
    public void A_spectator_who_comes_late_plays_the_match_through_and_catches_up()
    {
        var (hub, setup, sims, sessions) = TwoPlayers();
        RunAll(sessions, sims, 60 * Tps);
        var (wsim, watch) = Watcher(setup, hub.Watch());
        watch.Poll();

        Assert.True(watch.CatchingUp);
        sims.Add(wsim);
        sessions.Add(watch);
        // The spectator runs flat out (as the game does while catching up); the players at their pace.
        for (int round = 0; round < 100_000 && sims.Any(s => s.Tick < 2 * 60 * Tps); round++)
        {
            for (int k = 0; k < 2; k++)
                if (sims[k].Tick < 2 * 60 * Tps) sessions[k].Advance(1);
            if (wsim.Tick < 2 * 60 * Tps) watch.Advance(watch.CatchingUp ? 40 : 1);
        }

        Assert.All(sims, s => Assert.Equal(2 * 60 * Tps, s.Tick));
        Assert.Equal(sims[0].StateHash(), wsim.StateHash());
        Assert.False(watch.CatchingUp);
        Assert.Equal(-1, watch.DesyncTurn);
    }

    [Fact]
    public void A_spectator_can_neither_pause_nor_end_a_players_pause()
    {
        var (hub, setup, sims, sessions) = TwoPlayers(computers: false);
        var (wsim, watch) = Watcher(setup, hub.Watch());
        sims.Add(wsim);
        sessions.Add(watch);
        RunAll(sessions, sims, 10 * Turn);
        Assert.False(watch.Pause());
        Assert.True(sessions[1].Pause());

        RunAll(sessions, sims, 60 * Turn);
        Assert.All(sessions, s => Assert.True(s.Paused));
        Assert.Equal(1, watch.PausedBy);
        watch.Resume();
        RunAll(sessions, sims, 60 * Turn);

        Assert.All(sessions, s => Assert.True(s.Paused));
        Assert.Equal(13 * Turn, wsim.Tick);

        sessions[0].Resume();
        RunAll(sessions, sims, 60 * Turn);

        Assert.All(sims, s => Assert.Equal(60 * Turn, s.Tick));
        Assert.Equal(sims[0].StateHash(), wsim.StateHash());
    }

    [Fact]
    public void A_spectator_talks_with_everyone_but_cannot_slip_orders_in()
    {
        var (hub, setup, sims, sessions) = TwoPlayers(computers: false);
        var link = hub.Watch();
        var (wsim, watch) = Watcher(setup, link);
        sims.Add(wsim);
        sessions.Add(watch);
        var alone = setup.Header.CreateSimulation();

        RunAll(sessions, sims, 5 * Turn);
        Assert.True(watch.Say("Cy", "good luck both"));
        // A changed game sending a batch with an order anyway: it reaches nobody's match.
        link.Send($"turn {LockstepSession.InputDelay + 6} -|surrender 1");
        RunAll(sessions, sims, 30 * Turn);

        foreach (var s in sessions)
            Assert.Equal(new[] { new ChatLine(watch.Peer, "Cy", "good luck both") }, s.Chat);
        alone.Run(30 * Turn);
        Assert.All(sims, s => Assert.Equal(alone.StateHash(), s.StateHash()));
    }

    [Fact]
    public void A_session_ignores_everything_but_chat_from_a_spectator()
    {
        var header = Header();
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, header.Players));
        var link = new ScriptedLink(1);
        var sim = header.CreateSimulation();
        var session = new LockstepSession(sim, link, setup);
        int spectator = NetSetup.FirstWatcher;
        // The host's batches, an orderly empty match, and a spectator's lines in between that would stop it.
        for (int turn = LockstepSession.InputDelay; turn < 20; turn++)
        {
            link.Incoming.Enqueue(new NetEvent(0, $"turn {turn} -"));
            link.Incoming.Enqueue(new NetEvent(spectator, $"turn {turn} -|surrender 1"));
        }
        link.Incoming.Enqueue(new NetEvent(spectator, "resume 3"));
        link.Incoming.Enqueue(new NetEvent(spectator, "left 1 5"));
        link.Incoming.Enqueue(new NetEvent(spectator, null));
        link.Incoming.Enqueue(new NetEvent(spectator, NetChat.Format("Cy", "hi")!));

        while (session.Advance(Turn) > 0) { }

        Assert.Equal(20 * Turn, sim.Tick);
        Assert.False(session.HostLost);
        Assert.False(session.HasLeft(1));
        Assert.True(sim.Match.InPlay(1));
        Assert.Equal(new[] { new ChatLine(spectator, "Cy", "hi") }, session.Chat);
    }

    [Fact]
    public void A_spectator_finds_when_it_falls_out_of_sync()
    {
        var (hub, setup, sims, sessions) = TwoPlayers(computers: false);
        var (wsim, watch) = Watcher(setup, hub.Watch());
        sims.Add(wsim);
        sessions.Add(watch);
        RunAll(sessions, sims, 5 * Turn);
        int x = 20, z = 20, y = wsim.World.SurfaceHeight(x, z);
        wsim.World.Set(x, y, z, BlockType.Air);

        RunAll(sessions, sims, (2 * LockstepSession.HashEveryTurns + LockstepSession.InputDelay + 2) * Turn);

        Assert.Equal(LockstepSession.HashEveryTurns, watch.DesyncTurn);
        Assert.Equal(new[] { setup.Peers }, watch.DesyncPeers);
        // The players' own check is untouched by a spectator's trouble.
        Assert.Equal(-1, sessions[0].DesyncTurn);
        Assert.Equal(-1, sessions[1].DesyncTurn);
    }

    [Fact]
    public void A_spectator_still_plays_what_came_in_before_the_host_went()
    {
        var header = Header();
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, header.Players));
        var link = new ScriptedLink(NetSetup.FirstWatcher);
        var sim = header.CreateSimulation();
        var session = new LockstepSession(sim, link, setup);
        for (int turn = LockstepSession.InputDelay; turn < 20; turn++)
            for (int k = 0; k < 2; k++)
                link.Incoming.Enqueue(new NetEvent(k, $"turn {turn} -"));
        link.Incoming.Enqueue(new NetEvent(0, null));

        while (session.Advance(Turn) > 0) { }

        Assert.True(session.HostLost);
        Assert.Equal(20 * Turn, sim.Tick);
        Assert.Empty(link.Sent);
    }

    [Fact]
    public void A_spectator_watches_over_tcp_from_the_lobby_or_late()
    {
        var header = Header();
        ulong hash = Rts.Sim.Content.ContentDb.Default.Hash;
        using var host = new TcpHost(0, hash, maxClients: 1);
        using var early = TcpJoin.Connect("127.0.0.1", host.Port, hash, "Early Bird", watch: true);
        using var player = TcpJoin.Connect("127.0.0.1", host.Port, hash, "Bo");
        Assert.True(early.Watching);
        Assert.Equal(NetSetup.FirstWatcher, early.Peer);
        Assert.False(player.Watching);
        Assert.Equal(1, player.Peer); // spectators take no player's seat
        var wait = Stopwatch.StartNew();
        while ((host.Joined.Count < 1 || host.Watchers.Count < 1) && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        Assert.Equal("EarlyBird", host.Watchers.Single().Name);
        Assert.Equal("Bo", host.Joined.Single().Name);

        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2));
        host.Start(setup);
        NetSetup? got = null, seen = null;
        while ((got ??= player.TryStart()) == null | (seen ??= early.TryStart()) == null && wait.ElapsedMilliseconds < 10_000) Thread.Sleep(5);
        Assert.NotNull(got);
        Assert.NotNull(seen);

        var sims = new List<Simulation> { header.CreateSimulation(), got!.Header.CreateSimulation(), seen!.Header.CreateSimulation() };
        var sessions = new List<LockstepSession> { new(sims[0], host, setup), new(sims[1], player, got), new(sims[2], early, seen) };
        for (int k = 0; k < 2; k++)
        {
            var ai = new AiPlayer(k, header.Seed, AiLevel.Classic);
            var sim = sims[k];
            var session = sessions[k];
            session.BeforeTick = () => ai.Think(sim, session.Issue);
        }
        void Run(long goal)
        {
            while (sims.Any(s => s.Tick < goal) && wait.ElapsedMilliseconds < 120_000)
            {
                bool moved = false;
                for (int k = 0; k < sims.Count; k++)
                    if (sims[k].Tick < goal) moved |= sessions[k].Advance((int)Math.Min(sessions[k].Watching ? 200 : 20, goal - sims[k].Tick)) > 0;
                if (!moved) Thread.Sleep(1);
            }
        }
        Run(20 * Tps);

        // Someone comes to watch once the match is under way, while a player cannot join any more.
        Assert.Contains("already started", Assert.Throws<System.IO.IOException>(() => TcpJoin.Connect("127.0.0.1", host.Port, hash, "Cy")).Message);
        using var late = TcpJoin.Connect("127.0.0.1", host.Port, hash, "Late", watch: true);
        Assert.True(late.Watching);
        Assert.Equal(NetSetup.FirstWatcher + 1, late.Peer);
        NetSetup? lateSetup = null;
        while ((lateSetup = late.TryStart()) == null && wait.ElapsedMilliseconds < 20_000) Thread.Sleep(5);
        sims.Add(lateSetup!.Header.CreateSimulation());
        sessions.Add(new LockstepSession(sims[3], late, lateSetup));
        Assert.True(sessions[3].Say("Late", "what did I miss?"));
        // A forged batch from a spectator is not passed on by the host.
        late.Send("turn 400 -|surrender 1");
        Run(40 * Tps);

        Assert.All(sims, s => Assert.Equal(40 * Tps, s.Tick));
        Assert.All(sims, s => Assert.Equal(sims[0].StateHash(), s.StateHash()));
        Assert.All(sessions, s => Assert.Equal(-1, s.DesyncTurn));
        Assert.True(sims[0].Match.InPlay(1));
        for (int k = 0; k < 3; k++) Assert.Contains(new ChatLine(NetSetup.FirstWatcher + 1, "Late", "what did I miss?"), sessions[k].Chat);

        // A spectator who goes is nobody's news: the players play on without a word.
        late.Dispose();
        early.Dispose();
        while (host.Watchers.Count > 0 && wait.ElapsedMilliseconds < 30_000) Thread.Sleep(5);
        sims.RemoveRange(2, 2);
        sessions.RemoveRange(2, 2);
        Run(50 * Tps);
        Assert.Equal(50 * Tps, sims[0].Tick);
        Assert.False(sessions[0].IsAway(1));
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void A_host_takes_only_so_many_spectators()
    {
        ulong hash = 7;
        using var host = new TcpHost(0, hash, maxClients: 1);
        var watchers = new List<TcpJoin>();
        try
        {
            for (int i = 0; i < TcpHost.MaxWatchers; i++) watchers.Add(TcpJoin.Connect("127.0.0.1", host.Port, hash, $"W{i}", watch: true));
            var e = Assert.Throws<System.IO.IOException>(() => TcpJoin.Connect("127.0.0.1", host.Port, hash, "OneTooMany", watch: true));
            Assert.Contains("too many are watching", e.Message);
            // The players' seat is still free.
            using var player = TcpJoin.Connect("127.0.0.1", host.Port, hash, "Bo");
            Assert.Equal(1, player.Peer);
        }
        finally
        {
            foreach (var w in watchers) w.Dispose();
        }
    }

    /// <summary>A link whose incoming events a test lines up, keeping what the session sends.</summary>
    private sealed class ScriptedLink : INetLink
    {
        public ScriptedLink(int peer) => Peer = peer;

        public int Peer { get; }

        public Queue<NetEvent> Incoming { get; } = new();

        public List<string> Sent { get; } = new();

        public void Send(string message) => Sent.Add(message);

        public bool TryReceive(out NetEvent e) => Incoming.TryDequeue(out e);

        public void Dispose() { }
    }
}
