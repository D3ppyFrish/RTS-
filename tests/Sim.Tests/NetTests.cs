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

/// <summary>Issue #382: networked matches played in lockstep (see <see cref="LockstepSession"/>).</summary>
public class NetTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Turn = LockstepSession.TicksPerTurn;

    private static CommandLog Header() => CommandLog.UsualStart(3, 256, 64, 256);

    /// <summary>Two PCs on one hub, peer k playing player k.</summary>
    private static (LoopbackHub Hub, Simulation[] Sims, LockstepSession[] Sessions) TwoPeers(CommandLog? header = null)
    {
        header ??= Header();
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, header.Players));
        var hub = new LoopbackHub(2);
        var sims = new[] { header.CreateSimulation(), header.CreateSimulation() };
        var sessions = new[] { new LockstepSession(sims[0], hub.Links[0], setup), new LockstepSession(sims[1], hub.Links[1], setup) };
        return (hub, sims, sessions);
    }

    /// <summary>Advances every session a few ticks at a time, in turn, until each has run <paramref name="ticks"/> (or none can move).</summary>
    private static void RunAll(IReadOnlyList<LockstepSession> sessions, IReadOnlyList<Simulation> sims, long ticks)
    {
        for (int round = 0; round < 100_000; round++)
        {
            bool moved = false, done = true;
            for (int k = 0; k < sessions.Count; k++)
            {
                if (sims[k].Tick >= ticks) continue;
                done = false;
                moved |= sessions[k].Advance((int)Math.Min(3, ticks - sims[k].Tick)) > 0;
            }
            if (done || !moved) return;
        }
    }

    private static int UnitOf(Simulation sim, int player)
    {
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Hp[i] > 0 && sim.Content.Units[u.Def[i]].Role == Rts.Sim.Units.UnitRole.Worker) return i;
        throw new InvalidOperationException($"Player {player} has no unit");
    }

    [Fact]
    public void Commands_go_over_the_wire_as_replay_lines()
    {
        var commands = new Command[]
        {
            new MoveCommand(1, new[] { 4, 5 }, 200, 260, 17),
            new TrainCommand(0, 3, "worker"),
            new SurrenderCommand(1),
        };
        var lines = commands.Select(CommandWire.Format).ToList();
        Assert.Equal("move 1 200 260 4,5 17", lines[0]);
        var back = CommandWire.Parse(lines);
        Assert.Equal(3, back.Count);
        Assert.Equal(commands[1], back[1]);
        Assert.Equal(commands[2], back[2]);
        Assert.Equal(new[] { 4, 5 }, ((MoveCommand)back[0]).Units);
    }

    [Fact]
    public void The_start_message_carries_the_match_the_players_and_the_speed()
    {
        var header = CommandLog.UsualStart(9, 256, 64, 256, fog: true, factions: new[] { "orcs", "settlers", "elves" }, players: 3);
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 3), 200);
        Assert.Equal(new[] { 0, 2 }, setup.Controls[0]);
        Assert.Equal(new[] { 1 }, setup.Controls[1]);

        var (peer, back) = NetSetup.ParseStart(setup.StartMessage(1));

        Assert.Equal(1, peer);
        Assert.Equal(200, back.SpeedPercent);
        Assert.Equal(new[] { 0, 2 }, back.Controls[0]);
        Assert.Equal(header.ToString(), back.Header.ToString());
        Assert.Equal(1, back.PeerOf(1));
        Assert.Equal(0, back.PeerOf(2));
    }

    [Fact]
    public void A_setup_cannot_give_a_player_to_two_peers_or_set_an_odd_speed()
    {
        Assert.Throws<ArgumentException>(() => new NetSetup(Header(), new[] { new[] { 0 }, new[] { 0, 1 } }));
        Assert.Throws<ArgumentException>(() => new NetSetup(Header(), new[] { new[] { 0 }, new[] { 2 } }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NetSetup(Header(), NetSetup.OnePlayerEach(2, 2), 300));
    }

    [Fact]
    public void An_order_lands_on_the_same_tick_on_every_pc()
    {
        var header = Header();
        var (_, sims, sessions) = TwoPeers(header);
        var logs = new[] { CommandLog.Parse(header.ToString()), CommandLog.Parse(header.ToString()) };
        sims[0].Recording = logs[0];
        sims[1].Recording = logs[1];
        RunAll(sessions, sims, 10 * Turn + 1);
        int unit = UnitOf(sims[1], 1);
        int id = sims[1].Units.Id[unit];
        var start = sims[1].Units.X[unit];
        long given = sims[1].Tick;
        sessions[1].Issue(new MoveCommand(1, new[] { id }, sims[1].Units.X[unit].FloorToInt() + 12, sims[1].Units.Z[unit].FloorToInt()));

        RunAll(sessions, sims, 40 * Turn);

        // It goes out with peer 1's batch at the next turn, for InputDelay turns after that, and runs there on both PCs.
        long expected = (given / Turn + 1 + LockstepSession.InputDelay) * Turn;
        foreach (var log in logs)
            Assert.Equal(expected, Assert.Single(log.Commands, c => c.Command is MoveCommand).Tick);
        Assert.NotEqual(start, sims[0].Units.X[unit]);
        Assert.Equal(sims[0].Units.X[unit], sims[1].Units.X[unit]);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void Orders_the_game_schedules_go_out_through_the_session()
    {
        var (_, sims, sessions) = TwoPeers();
        int unit = UnitOf(sims[1], 1);
        var start = sims[1].Units.X[unit];
        // The game gives orders with Simulation.Schedule; in a networked match they travel instead of landing at once.
        sims[1].Schedule(sims[1].Tick, new MoveCommand(1, new[] { sims[1].Units.Id[unit] }, start.FloorToInt() + 12, sims[1].Units.Z[unit].FloorToInt()));
        sims[1].Schedule(sims[1].Tick, new StopCommand(0, new[] { sims[0].Units.Id[UnitOf(sims[0], 0)] })); // not this PC's player: dropped

        RunAll(sessions, sims, 40 * Turn);

        Assert.NotEqual(start, sims[0].Units.X[unit]);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void Computer_players_on_two_pcs_play_the_same_match()
    {
        var header = Header();
        var (_, sims, sessions) = TwoPeers(header);
        var logs = new[] { CommandLog.Parse(header.ToString()), CommandLog.Parse(header.ToString()) };
        for (int k = 0; k < 2; k++)
        {
            sims[k].Recording = logs[k];
            var ai = new AiPlayer(k, header.Seed, AiLevel.Normal);
            var sim = sims[k];
            var session = sessions[k];
            session.BeforeTick = () => ai.Think(sim, session.Issue);
        }

        RunAll(sessions, sims, 3 * 60 * Tps);

        Assert.Equal(3 * 60 * Tps, sims[0].Tick);
        Assert.Equal(sims[0].Tick, sims[1].Tick);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
        Assert.Equal(-1, sessions[0].DesyncTurn);
        Assert.Equal(-1, sessions[1].DesyncTurn);
        // Both players gave orders, and each PC recorded the same match: a replay of it.
        Assert.Contains(logs[0].Commands, c => c.Command.PlayerId == 0);
        Assert.Contains(logs[0].Commands, c => c.Command.PlayerId == 1);
        Assert.Equal(logs[0].ToString(), logs[1].ToString());
        MatchReplay.Run(logs[0], 60 * Tps, out var replayed);
        Assert.Equal(sims[0].StateHash(), replayed.StateHash());
    }

    [Fact]
    public void A_slow_connection_makes_everyone_wait_rather_than_drift()
    {
        var (hub, sims, sessions) = TwoPeers();
        hub.Hold(1);

        RunAll(sessions, sims, 40 * Turn);

        // Peer 1 hears nothing from the host, so it stops once the empty first turns run out, having sent its batches
        // up to the turn it waits at; the host runs those and stops when they run out.
        Assert.Equal(LockstepSession.InputDelay * Turn, sims[1].Tick);
        Assert.True(sessions[1].Waiting);
        Assert.Equal(new[] { 0 }, sessions[1].WaitingFor);
        Assert.Equal((2 * LockstepSession.InputDelay + 1) * Turn, sims[0].Tick);
        Assert.Equal(new[] { 1 }, sessions[0].WaitingFor);

        hub.Hold(1, false);
        RunAll(sessions, sims, 40 * Turn);

        Assert.Equal(40 * Turn, sims[0].Tick);
        Assert.Equal(40 * Turn, sims[1].Tick);
        Assert.False(sessions[0].Waiting);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void A_pause_stops_every_pc_at_the_same_turn_until_anyone_resumes()
    {
        var (_, sims, sessions) = TwoPeers();
        RunAll(sessions, sims, 10 * Turn);
        Assert.True(sessions[1].Pause());
        Assert.False(sessions[1].Pause()); // one at a time

        RunAll(sessions, sims, 60 * Turn);

        Assert.True(sessions[0].Paused);
        Assert.True(sessions[1].Paused);
        Assert.Equal(1, sessions[0].PausedBy);
        Assert.Equal(sims[0].Tick, sims[1].Tick);
        Assert.Equal(13 * Turn, sims[0].Tick); // asked at turn 10, it goes in the batch for turn 12, and the match stops as that turn ends
        Assert.Equal(LockstepSession.PausesPerPeer - 1, sessions[0].PausesLeft(1));
        Assert.Equal(LockstepSession.PausesPerPeer, sessions[1].PausesLeft(0));

        sessions[0].Resume(); // the other player ends it
        RunAll(sessions, sims, 60 * Turn);

        Assert.False(sessions[1].Paused);
        Assert.Equal(60 * Turn, sims[1].Tick);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void Each_peer_has_a_limited_number_of_pauses()
    {
        var (_, sims, sessions) = TwoPeers();
        long at = 0;
        for (int i = 0; i < LockstepSession.PausesPerPeer; i++)
        {
            at += 10 * Turn;
            RunAll(sessions, sims, at);
            Assert.True(sessions[0].Pause());
            at += 10 * Turn;
            RunAll(sessions, sims, at);
            Assert.True(sessions[1].Paused);
            sessions[1].Resume();
        }
        RunAll(sessions, sims, at + 10 * Turn);

        Assert.Equal(0, sessions[1].PausesLeft(0));
        Assert.False(sessions[0].Pause());
        Assert.False(sessions[0].Paused);
        Assert.Equal(at + 10 * Turn, sims[0].Tick);
    }

    /// <summary>Three PCs on one hub, peer k playing player k.</summary>
    private static (LoopbackHub Hub, CommandLog Header, Simulation[] Sims, LockstepSession[] Sessions) ThreePeers()
    {
        var header = CommandLog.UsualStart(3, 256, 64, 256, players: 3);
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(3, 3));
        var hub = new LoopbackHub(3);
        var sims = Enumerable.Range(0, 3).Select(_ => header.CreateSimulation()).ToArray();
        var sessions = Enumerable.Range(0, 3).Select(k => new LockstepSession(sims[k], hub.Links[k], setup)).ToArray();
        return (hub, header, sims, sessions);
    }

    [Fact]
    public void A_player_who_drops_out_and_stays_away_surrenders_and_the_match_goes_on()
    {
        var (hub, _, sims, sessions) = ThreePeers();
        sessions[0].RejoinTurns = 20;
        RunAll(sessions, sims, 10 * Turn);

        hub.Drop(2);
        var left = new[] { sessions[0], sessions[1] };
        var leftSims = new[] { sims[0], sims[1] };
        RunAll(left, leftSims, 20 * Turn);
        // Away, not gone: the match goes on without waiting, and their side is still in it.
        Assert.Equal(20 * Turn, sims[1].Tick);
        Assert.True(sessions[0].IsAway(2));
        Assert.True(sessions[1].IsAway(2));
        Assert.Equal(sessions[0].AwaySince(2), sessions[1].AwaySince(2));
        Assert.True(sims[1].Match.InPlay(2));

        RunAll(left, leftSims, 40 * Turn);

        Assert.Equal(40 * Turn, sims[0].Tick);
        Assert.Equal(40 * Turn, sims[1].Tick);
        Assert.True(sessions[0].HasLeft(2));
        Assert.True(sessions[1].HasLeft(2));
        Assert.False(sessions[1].IsAway(2));
        Assert.False(sims[0].Match.InPlay(2));
        Assert.False(sims[1].Match.InPlay(2));
        Assert.True(sims[0].Match.InPlay(1));
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void A_player_who_drops_out_can_rejoin_catch_up_and_play_on()
    {
        var (hub, header, sims, sessions) = ThreePeers();
        sessions[0].Say("Host", "before the drop");
        RunAll(sessions, sims, 10 * Turn);
        hub.Drop(2);
        RunAll(new[] { sessions[0], sessions[1] }, new[] { sims[0], sims[1] }, 30 * Turn);
        Assert.True(sessions[1].IsAway(2));

        // Back, on a fresh game: it plays the match through from the start to where the others are.
        int n = hub.Rejoin(2);
        Assert.Equal(1, n);
        sims[2] = header.CreateSimulation();
        sessions[2] = new LockstepSession(sims[2], hub.Links[2], sessions[0].Setup, rejoin: n);
        Assert.True(sessions[2].CatchingUp);
        Assert.False(sessions[2].Pause()); // no pause while catching up
        RunAll(sessions, sims, 60 * Turn);

        Assert.All(sims, s => Assert.Equal(60 * Turn, s.Tick));
        Assert.False(sessions[2].CatchingUp);
        Assert.False(sessions[0].IsAway(2));
        Assert.False(sessions[1].IsAway(2));
        Assert.True(sims[0].Match.InPlay(2));
        Assert.Equal(sims[0].StateHash(), sims[2].StateHash());
        Assert.Equal(sims[1].StateHash(), sims[2].StateHash());
        Assert.Contains(sessions[2].Chat, c => c.Text == "before the drop"); // the chat so far comes back too

        // Its orders count again, on every PC (a surrender is the plainest to see).
        sessions[2].Issue(new SurrenderCommand(2));
        RunAll(sessions, sims, 70 * Turn);
        Assert.All(sims, s => Assert.False(s.Match.InPlay(2)));
        Assert.Equal(sims[0].StateHash(), sims[2].StateHash());
        Assert.Equal(sims[1].StateHash(), sims[2].StateHash());
        Assert.All(sessions, s => Assert.Equal(-1, s.DesyncTurn));
    }

    [Fact]
    public void A_player_can_drop_and_rejoin_more_than_once()
    {
        var (hub, header, sims, sessions) = ThreePeers();
        for (int time = 1; time <= 2; time++)
        {
            RunAll(sessions, sims, (time * 40 - 20) * Turn);
            hub.Drop(2);
            RunAll(new[] { sessions[0], sessions[1] }, new[] { sims[0], sims[1] }, time * 40 * Turn);
            int n = hub.Rejoin(2);
            Assert.Equal(time, n);
            sims[2] = header.CreateSimulation();
            sessions[2] = new LockstepSession(sims[2], hub.Links[2], sessions[0].Setup, rejoin: n);
        }
        RunAll(sessions, sims, 120 * Turn);

        Assert.All(sims, s => Assert.Equal(120 * Turn, s.Tick));
        Assert.False(sessions[2].CatchingUp);
        Assert.Equal(sims[0].StateHash(), sims[2].StateHash());
        Assert.Equal(sims[1].StateHash(), sims[2].StateHash());
    }

    [Fact]
    public void A_desync_is_found_by_the_hash_check()
    {
        var (_, sims, sessions) = TwoPeers();
        RunAll(sessions, sims, 5 * Turn);
        // Something the network did not carry: one PC's world differs.
        int x = 20, z = 20, y = sims[1].World.SurfaceHeight(x, z);
        sims[1].World.Set(x, y, z, BlockType.Air);

        RunAll(sessions, sims, (2 * LockstepSession.HashEveryTurns + LockstepSession.InputDelay + 2) * Turn);

        Assert.Equal(LockstepSession.HashEveryTurns, sessions[0].DesyncTurn);
        Assert.Equal(LockstepSession.HashEveryTurns, sessions[1].DesyncTurn);
        Assert.Equal(new[] { 1 }, sessions[0].DesyncPeers);
    }

    [Fact]
    public void A_peer_gives_orders_only_for_its_own_players()
    {
        var header = Header();
        var (hub, sims, sessions) = TwoPeers(header);
        int unit = UnitOf(sims[0], 0);
        int id = sims[0].Units.Id[unit];
        Assert.Throws<ArgumentException>(() => sessions[1].Issue(new StopCommand(0, new[] { id })));

        // A peer 1 that sends orders for player 0 anyway (a changed game, say): the host drops them.
        var host = new LockstepSession(sims[0], hub.Links[0], sessions[0].Setup);
        var alone = header.CreateSimulation();
        for (int turn = LockstepSession.InputDelay; turn < 20; turn++)
            hub.Links[1].Send(turn == LockstepSession.InputDelay ? $"turn {turn} -|move 0 10 10 {id}|move 0 10 10 {id}" : $"turn {turn} -");
        while (host.Advance(Turn) > 0) { }
        alone.Run((int)sims[0].Tick);

        Assert.Equal(20 * Turn, sims[0].Tick);
        Assert.Equal(alone.StateHash(), sims[0].StateHash()); // as if no order was given
    }

    [Fact]
    public void Two_pcs_play_over_tcp()
    {
        var header = Header();
        using var host = new TcpHost(0, Rts.Sim.Content.ContentDb.Default.Hash, maxClients: 1);
        using var join = TcpJoin.Connect("127.0.0.1", host.Port, Rts.Sim.Content.ContentDb.Default.Hash, "Ria Two");
        Assert.Equal(1, join.Peer);
        var wait = Stopwatch.StartNew();
        while (host.Joined.Count < 1 && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        Assert.Equal("RiaTwo", host.Joined.Single().Name);

        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2));
        host.Start(setup);
        NetSetup? got = null;
        while ((got = join.TryStart()) == null && wait.ElapsedMilliseconds < 10_000) Thread.Sleep(5);
        Assert.NotNull(got);

        var sims = new[] { header.CreateSimulation(), got!.Header.CreateSimulation() };
        var sessions = new[] { new LockstepSession(sims[0], host, setup), new LockstepSession(sims[1], join, got) };
        for (int k = 0; k < 2; k++)
        {
            var ai = new AiPlayer(k, header.Seed, AiLevel.Classic);
            var sim = sims[k];
            var session = sessions[k];
            session.BeforeTick = () => ai.Think(sim, session.Issue);
        }
        long goal = 60 * Tps;
        while ((sims[0].Tick < goal || sims[1].Tick < goal) && wait.ElapsedMilliseconds < 120_000)
        {
            bool moved = false;
            for (int k = 0; k < 2; k++)
                if (sims[k].Tick < goal) moved |= sessions[k].Advance((int)Math.Min(20, goal - sims[k].Tick)) > 0;
            if (!moved) Thread.Sleep(1);
        }

        Assert.Equal(goal, sims[0].Tick);
        Assert.Equal(goal, sims[1].Tick);
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
        Assert.Equal(-1, sessions[0].DesyncTurn);
        Assert.Equal(-1, sessions[1].DesyncTurn);
    }

    [Fact]
    public void A_host_turns_away_a_player_with_different_game_data()
    {
        using var host = new TcpHost(0, 0x1234, maxClients: 1);
        var e = Assert.Throws<System.IO.IOException>(() => TcpJoin.Connect("127.0.0.1", host.Port, 0x9999, "Odd"));
        Assert.Contains("different game data", e.Message);
    }

    [Fact]
    public void A_client_hears_when_the_host_goes()
    {
        var header = Header();
        var host = new TcpHost(0, 7, maxClients: 1);
        using var join = TcpJoin.Connect("127.0.0.1", host.Port, 7, "Bo");
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2));
        var wait = Stopwatch.StartNew();
        while (host.Joined.Count < 1 && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        host.Start(setup);
        NetSetup? got = null;
        while ((got = join.TryStart()) == null && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        var session = new LockstepSession(header.CreateSimulation(), join, got!);

        host.Dispose();
        while (!session.HostLost && wait.ElapsedMilliseconds < 10_000)
        {
            session.Advance(4);
            Thread.Sleep(5);
        }

        Assert.True(session.HostLost);
    }

    [Fact]
    public void A_dropped_player_rejoins_over_tcp_under_the_same_name()
    {
        var header = Header();
        using var host = new TcpHost(0, 7, maxClients: 1);
        var first = TcpJoin.Connect("127.0.0.1", host.Port, 7, "Bo");
        var wait = Stopwatch.StartNew();
        while (host.Joined.Count < 1 && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(2, 2));
        host.Start(setup);
        NetSetup? got = null;
        while ((got = first.TryStart()) == null && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);
        var sims = new[] { header.CreateSimulation(), header.CreateSimulation() };
        var sessions = new[] { new LockstepSession(sims[0], host, setup), new LockstepSession(sims[1], first, got!) };

        void Run(long goal, bool both)
        {
            while ((sims[0].Tick < goal || (both && sims[1].Tick < goal)) && wait.ElapsedMilliseconds < 60_000)
            {
                bool moved = sessions[0].Advance((int)Math.Min(20, goal - sims[0].Tick)) > 0;
                if (both && sims[1].Tick < goal) moved |= sessions[1].Advance((int)Math.Min(200, goal - sims[1].Tick)) > 0;
                if (!moved) Thread.Sleep(1);
            }
        }
        Run(10 * Tps, both: true);
        first.Dispose(); // the connection drops
        while (!sessions[0].IsAway(1) && wait.ElapsedMilliseconds < 10_000)
        {
            sessions[0].Advance(4);
            Thread.Sleep(2);
        }
        Assert.True(sessions[0].IsAway(1));
        Run(20 * Tps, both: false); // the host plays on alone

        // Someone else cannot take the seat; the same name can.
        var e = Assert.Throws<System.IO.IOException>(() => TcpJoin.Connect("127.0.0.1", host.Port, 7, "Cy"));
        Assert.Contains("already started", e.Message);
        using var again = TcpJoin.Connect("127.0.0.1", host.Port, 7, "Bo");
        Assert.Equal(1, again.Peer);
        Assert.Equal(1, again.Rejoin);
        while ((got = again.TryStart()) == null && wait.ElapsedMilliseconds < 10_000) Thread.Sleep(5);
        sims[1] = got!.Header.CreateSimulation();
        sessions[1] = new LockstepSession(sims[1], again, got, again.Rejoin);
        Run(40 * Tps, both: true);

        Assert.Equal(40 * Tps, sims[0].Tick);
        Assert.Equal(40 * Tps, sims[1].Tick);
        Assert.False(sessions[1].CatchingUp);
        Assert.False(sessions[0].IsAway(1));
        Assert.Equal(sims[0].StateHash(), sims[1].StateHash());
    }

    [Fact]
    public void Chat_is_one_clean_line_of_at_most_160_letters()
    {
        Assert.Equal("hello there friend", NetChat.Clean("  hello\tthere \n\r friend\u0007 "));
        Assert.Equal("", NetChat.Clean(" \n\t "));
        Assert.Null(NetChat.Format("Ria", "   "));
        string longText = NetChat.Clean(new string('a', 500));
        Assert.Equal(NetChat.MaxLength, longText.Length);
        Assert.Equal("chat RiaTwo truce?", NetChat.Format("Ria Two", "truce?"));
        Assert.True(NetChat.TryRead(2, "chat Bo want a truce?", out var line));
        Assert.Equal(new ChatLine(2, "Bo", "want a truce?"), line);
        Assert.False(NetChat.TryRead(2, "turn 4 -", out _));
        Assert.False(NetChat.TryRead(2, "chat Bo", out _));
    }

    [Fact]
    public void Chat_reaches_every_pc_and_leaves_the_match_alone()
    {
        var header = CommandLog.UsualStart(3, 256, 64, 256, players: 3);
        var setup = new NetSetup(header, NetSetup.OnePlayerEach(3, header.Players));
        var hub = new LoopbackHub(3);
        var sims = Enumerable.Range(0, 3).Select(_ => header.CreateSimulation()).ToArray();
        var sessions = Enumerable.Range(0, 3).Select(k => new LockstepSession(sims[k], hub.Links[k], setup)).ToArray();
        var alone = header.CreateSimulation();

        RunAll(sessions, sims, 10 * Turn);
        Assert.True(sessions[1].Say("Bo", "truce for 5 minutes?"));
        Assert.False(sessions[1].Say("Bo", " \n "));
        RunAll(sessions, sims, 20 * Turn);
        Assert.True(sessions[0].Pause());
        RunAll(sessions, sims, 30 * Turn);
        Assert.All(sessions, s => Assert.True(s.Paused));
        // While paused, nothing runs, but talk still goes through.
        Assert.True(sessions[2].Say("Ria", "deal"));
        foreach (var s in sessions) s.Poll();

        foreach (var s in sessions)
            Assert.Equal(new[] { new ChatLine(1, "Bo", "truce for 5 minutes?"), new ChatLine(2, "Ria", "deal") }, s.Chat);
        long tick = sims[0].Tick;
        Assert.All(sims, sim => Assert.Equal(tick, sim.Tick));
        alone.Run((int)tick);
        Assert.All(sims, sim => Assert.Equal(alone.StateHash(), sim.StateHash()));
        Assert.All(sessions, s => Assert.Equal(-1, s.DesyncTurn));
    }

    [Fact]
    public void The_lobby_talks_over_tcp_before_the_match_starts()
    {
        ulong hash = Rts.Sim.Content.ContentDb.Default.Hash;
        using var host = new TcpHost(0, hash, maxClients: 2);
        using var one = TcpJoin.Connect("127.0.0.1", host.Port, hash, "One");
        using var two = TcpJoin.Connect("127.0.0.1", host.Port, hash, "Two");
        var wait = Stopwatch.StartNew();
        while (host.Joined.Count < 2 && wait.ElapsedMilliseconds < 5000) Thread.Sleep(5);

        host.Send(NetChat.Format("Host", "ready?")!);
        one.Send(NetChat.Format("One", "yes")!);
        var heard = new Dictionary<string, List<ChatLine>> { ["host"] = new(), ["one"] = new(), ["two"] = new() };
        void Read(string who, INetLink link, TcpJoin? join)
        {
            Assert.Null(join?.TryStart());
            while (link.TryReceive(out var e))
                if (e.Message != null && NetChat.TryRead(e.From, e.Message, out var line)) heard[who].Add(line);
        }
        while ((heard["host"].Count < 1 || heard["one"].Count < 1 || heard["two"].Count < 2) && wait.ElapsedMilliseconds < 10_000)
        {
            Read("host", host, null);
            Read("one", one, one);
            Read("two", two, two);
            Thread.Sleep(5);
        }

        Assert.Equal(new[] { new ChatLine(1, "One", "yes") }, heard["host"]);
        Assert.Equal(new[] { new ChatLine(0, "Host", "ready?") }, heard["one"]);
        Assert.Equal(2, heard["two"].Count);
        Assert.Contains(new ChatLine(0, "Host", "ready?"), heard["two"]);
        Assert.Contains(new ChatLine(1, "One", "yes"), heard["two"]);

        // The match still starts for everyone after the talk.
        var header = CommandLog.UsualStart(3, 256, 64, 256, players: 3);
        host.Start(new NetSetup(header, NetSetup.OnePlayerEach(3, 3)));
        NetSetup? got = null;
        while ((got = two.TryStart()) == null && wait.ElapsedMilliseconds < 15_000) Thread.Sleep(5);
        Assert.NotNull(got);
        Assert.Equal(2, two.Peer);
    }
}
