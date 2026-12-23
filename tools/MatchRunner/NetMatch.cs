using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Net;
using Rts.Sim.Replay;

namespace Rts.Tools.MatchRunner;

/// <summary>
/// Computer players in a networked match across processes (issue #382): one runner hosts (--net-host), others
/// join (--net-join), each plays its own players' computer players through a <see cref="LockstepSession"/>, and
/// each prints its state hash at the end, which must match. With --net-watch a runner watches as a spectator (issue
/// #409), after --watch-after seconds if given: it plays no side, catches up and must end on the same hash.
/// </summary>
internal static class NetMatch
{
    public static int Run(IReadOnlyDictionary<string, string> opts)
    {
        var ci = CultureInfo.InvariantCulture;
        string Opt(string key, string fallback) => opts.TryGetValue(key, out var v) ? v : fallback;
        var content = Rts.Sim.Content.ContentDb.Default;
        double minutes = double.Parse(Opt("minutes", "5"), ci);
        long goal = (long)Math.Round(minutes * 60 * Simulation.TicksPerSecond);
        var level = Enum.TryParse<AiLevel>(Opt("levels", "classic"), ignoreCase: true, out var l)
            ? l : throw new ArgumentException("--levels: classic, easy, normal or hard (one level for every player here)");
        var wait = Stopwatch.StartNew();

        INetLink link;
        NetSetup setup;
        if (opts.TryGetValue("net-host", out var portText))
        {
            int peers = int.Parse(Opt("peers", "2"), ci);
            int players = int.Parse(Opt("players", peers.ToString(ci)), ci);
            if (peers < 2 || peers > players) throw new ArgumentException("--peers: 2 up to --players");
            var size = Opt("world", "256x64x256").Split('x');
            if (size.Length != 3) throw new ArgumentException("--world must look like 256x64x256");
            var host = new TcpHost(int.Parse(portText, ci), content.Hash, peers - 1);
            Console.WriteLine($"Hosting on port {host.Port}, waiting for {peers - 1} to join");
            while (host.Joined.Count < peers - 1)
            {
                if (wait.Elapsed.TotalSeconds > 60) throw new System.IO.IOException("Nobody joined within a minute");
                Thread.Sleep(10);
            }
            CommandLog header;
            Rts.Sim.World.RegionMap? map = null;
            if (opts.TryGetValue("net-map", out var mapFile))
            {
                // A handmade map (issue #429): the host sends it to every PC with the start.
                using (var file = System.IO.File.OpenRead(mapFile)) map = Rts.Sim.World.RegionMap.Load(file);
                if (map.Starts.Count < peers) throw new ArgumentException($"--net-map: {mapFile} has {map.Starts.Count} starts, fewer than --peers");
                string name = System.IO.Path.GetFileNameWithoutExtension(mapFile);
                if (!CommandLog.IsMapName(name)) throw new ArgumentException($"--net-map: {name} is not a map's name (letters, digits, - and _)");
                var w = map.World;
                players = map.Starts.Count;
                header = CommandLog.UsualStart(map.Seed, w.SizeX, w.SizeY, w.SizeZ, content, fog: opts.ContainsKey("fog"), treeScale: w.TreeScale,
                    players: players, mapName: name, mapHash: map.ComputeHash());
            }
            else header = CommandLog.UsualStart(ulong.Parse(Opt("seed", "1234"), ci), int.Parse(size[0], ci), int.Parse(size[1], ci),
                int.Parse(size[2], ci), content, fog: opts.ContainsKey("fog"), players: players);
            setup = new NetSetup(header, NetSetup.OnePlayerEach(peers, players), map: map);
            host.Start(setup);
            link = host;
        }
        else
        {
            bool watch = opts.ContainsKey("net-watch");
            var address = watch ? Opt("net-watch", "127.0.0.1") : Opt("net-join", "127.0.0.1");
            // A late spectator comes once the match is under way.
            if (watch && opts.TryGetValue("watch-after", out var after)) Thread.Sleep(TimeSpan.FromSeconds(double.Parse(after, ci)));
            int port = TcpHost.DefaultPort;
            int colon = address.LastIndexOf(':');
            if (colon > 0)
            {
                port = int.Parse(address[(colon + 1)..], ci);
                address = address[..colon];
            }
            TcpJoin? join = null;
            // The host may not be listening yet.
            while (join == null)
            {
                try { join = TcpJoin.Connect(address, port, content.Hash, Opt("name", "runner"), watch: watch); }
                catch (System.IO.IOException) when (wait.Elapsed.TotalSeconds < 30) { Thread.Sleep(200); }
            }
            Console.WriteLine($"{(join.Watching ? "Watching" : "Joined")} {address}:{port} as peer {join.Peer}");
            NetSetup? got;
            while ((got = join.TryStart()) == null)
            {
                if (join.Lost || wait.Elapsed.TotalSeconds > 90) throw new System.IO.IOException("The host never started the match");
                Thread.Sleep(10);
            }
            setup = got;
            link = join;
        }

        using (link)
        {
            var sim = setup.CreateSimulation(content);
            var session = new LockstepSession(sim, link, setup);
            var ais = new List<AiPlayer>();
            foreach (int p in session.Controlled) ais.Add(new AiPlayer(p, setup.Header.Seed, level, AiPlayer.AnyLeader));
            session.BeforeTick = () => { foreach (var ai in ais) ai.Think(sim, session.Issue); };
            Console.WriteLine(session.Watching
                ? $"Peer {session.Peer} watches on a {setup.Header.SizeX}x{setup.Header.SizeZ} map"
                : $"Peer {session.Peer} plays {string.Join(", ", session.Controlled)} ({level}) on a {setup.Header.SizeX}x{setup.Header.SizeZ} map" +
                  (setup.Header.MapName is { } handmade ? $", the handmade map {handmade}" : ""));
            var sw = Stopwatch.StartNew();
            long waitedTicks = 0;
            while (sim.Tick < goal)
            {
                // A spectator plays on through what came in before the host went; a player cannot.
                int ran = session.Advance((int)Math.Min(session.CatchingUp ? 400 : 20, goal - sim.Tick));
                if (session.HostLost && (ran == 0 || !session.Watching)) break;
                if (ran == 0)
                {
                    waitedTicks++;
                    Thread.Sleep(1);
                }
            }
            if (sim.Tick < goal)
            {
                Console.Error.WriteLine($"LOST: the host went at tick {sim.Tick}");
                return 1;
            }
            // Stay a moment so the others get this peer's last batches before the connection closes.
            var linger = Stopwatch.StartNew();
            while (linger.ElapsedMilliseconds < 2000) { session.Advance(0); Thread.Sleep(10); }
            var m = sim.Match;
            string result = m.Winner >= 0 ? $"player {m.Winner} won" : m.Over ? "a draw" : "nobody has won";
            Console.WriteLine(string.Create(ci,
                $"Net match: peer {session.Peer}, tick {sim.Tick}, final hash {sim.StateHash():X16}, {result}, {sw.Elapsed.TotalSeconds:F1} s ({waitedTicks} waits)"));
            if (session.DesyncTurn >= 0)
            {
                Console.Error.WriteLine($"DESYNC: hashes differed at turn {session.DesyncTurn} (peers {string.Join(", ", session.DesyncPeers)})");
                return 1;
            }
            return 0;
        }
    }
}
