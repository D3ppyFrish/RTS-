using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Rts.Sim.Net;

/// <summary>
/// The host of a networked match over TCP: it listens for players joining (see <see cref="TcpJoin"/>), then starts
/// the match for everyone and passes each one's messages on to the rest. Nothing here touches the simulation; the
/// <see cref="LockstepSession"/> on each PC does.
///
/// Lines on a connection: a client first sends <c>hello rts-net VERSION CONTENTHASH NAME</c>; the host answers
/// <c>welcome PEER</c> or <c>refuse REASON</c>. Once the match starts, the host sends each client its
/// <see cref="NetSetup.StartMessage"/>, after the map's line (<see cref="NetMap"/>) when the match is played on a
/// handmade map (issue #429). After that a client's lines are its own messages, and the host's lines to a
/// client are <c>FROM MESSAGE</c>, its own and the other clients' messages. Messages are passed on before the match
/// starts too, so the lobby can talk (<see cref="NetChat"/>).
///
/// Rejoining (issue #400): once the match has started, a player whose connection was lost can connect again with the
/// same hello (same name). The host answers <c>welcome PEER rejoin N</c> (their Nth return), sends their start
/// message, then every <c>FROM MESSAGE</c> line of the match so far (their own included), and the live ones after;
/// the host's session hears a back event.
///
/// Spectators (issue #409) say <c>hello rts-net VERSION CONTENTHASH NAME watch</c>, in the lobby or once the match has
/// started, and are answered <c>welcome PEER watch</c> with a number from <see cref="NetSetup.FirstWatcher"/> up. They
/// get the start message (once the match has started, then every line of the match so far) and every line after, but
/// of their own lines only chat is passed on: they never take part in the turns, and their leaving is no one's news.
/// </summary>
public sealed class TcpHost : INetLink
{
    /// <summary>The protocol's version: PCs only play together on the same one.</summary>
    public const int ProtocolVersion = 3; // 3: handmade maps sent before the start (issue #429)

    /// <summary>The port a host listens on unless told otherwise.</summary>
    public const int DefaultPort = 27615;

    /// <summary>The most spectators a match takes at once (issue #409), on top of its players.</summary>
    public const int MaxWatchers = 8;

    private readonly TcpListener _listener;
    private readonly ulong _contentHash;
    private readonly int _maxClients;
    private readonly object _lock = new();
    private readonly List<Client> _clients = new();
    private readonly List<Client> _watchers = new();
    private int _nextWatcher = NetSetup.FirstWatcher;
    private readonly ConcurrentQueue<NetEvent> _inbox = new();
    private readonly List<string> _transcript = new(); // every FROM MESSAGE line passed on since the start
    private NetSetup? _setup;
    private bool _started, _disposed;

    /// <summary>
    /// Starts listening on <paramref name="port"/> (0 picks a free one, see <see cref="Port"/>) for up to
    /// <paramref name="maxClients"/> players playing with the same game data (<paramref name="contentHash"/>).
    /// </summary>
    public TcpHost(int port, ulong contentHash, int maxClients)
    {
        _contentHash = contentHash;
        _maxClients = maxClients;
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        new Thread(AcceptLoop) { IsBackground = true, Name = "rts-net accept" }.Start();
    }

    public int Port { get; }

    public int Peer => 0;

    /// <summary>The players who have joined so far, by peer number (1 up), with the name each gave.</summary>
    public IReadOnlyList<(int Peer, string Name)> Joined
    {
        get
        {
            lock (_lock)
            {
                var list = new List<(int, string)>();
                foreach (var c in _clients) if (!c.Gone) list.Add((c.Peer, c.Name));
                return list;
            }
        }
    }

    /// <summary>The spectators watching now (issue #409), by peer number, with the name each gave.</summary>
    public IReadOnlyList<(int Peer, string Name)> Watchers
    {
        get
        {
            lock (_lock)
            {
                var list = new List<(int, string)>();
                foreach (var c in _watchers) if (!c.Gone) list.Add((c.Peer, c.Name));
                return list;
            }
        }
    }

    /// <summary>
    /// Starts the match: no one else can join, and each client is sent its start message. The setup's peers must
    /// be the host and the clients that joined, numbered as they are.
    /// </summary>
    public void Start(NetSetup setup)
    {
        lock (_lock)
        {
            if (_started) throw new InvalidOperationException("The match has already started");
            if (setup.Peers != _clients.Count + 1) throw new ArgumentException("The setup must have a peer for the host and each client", nameof(setup));
            _started = true;
            _setup = setup;
            foreach (var c in _clients) WriteStart(c);
            foreach (var c in _watchers) WriteStart(c);
        }
        // Still listening: a player whose connection drops can come back.
    }

    /// <summary>
    /// Sends a client the match's start: the handmade map first when it is played on one (issue #429), then its start
    /// message. Under the lock.
    /// </summary>
    private void WriteStart(Client c)
    {
        if (_setup!.MapMessage is { } map) c.Write(map);
        c.Write(_setup.StartMessage(c.Peer));
    }

    public void Send(string message)
    {
        lock (_lock) PassOn(null, "0 " + message);
    }

    /// <summary>Writes a line to every client but <paramref name="from"/>, and keeps it for any who rejoin. Under the lock.</summary>
    private void PassOn(Client? from, string line)
    {
        foreach (var c in _clients)
            if (c != from) c.Write(line);
        foreach (var c in _watchers)
            if (c != from) c.Write(line);
        if (_started) _transcript.Add(line);
    }

    public bool TryReceive(out NetEvent e) => _inbox.TryDequeue(out e);

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            foreach (var c in _clients) c.Close();
            foreach (var c in _watchers) c.Close();
        }
        try { _listener.Stop(); } catch (SocketException) { }
    }

    private void AcceptLoop()
    {
        while (true)
        {
            TcpClient socket;
            try { socket = _listener.AcceptTcpClient(); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { return; }
            new Thread(() => Serve(socket)) { IsBackground = true, Name = "rts-net client" }.Start();
        }
    }

    private void Serve(TcpClient socket)
    {
        Client? client = null;
        try
        {
            socket.NoDelay = true;
            var stream = socket.GetStream();
            var reader = new StreamReader(stream, new UTF8Encoding(false));
            var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
            socket.ReceiveTimeout = 10_000;
            var hello = reader.ReadLine()?.Split(' ', 6);
            socket.ReceiveTimeout = 0;
            string? refusal = hello is not { Length: >= 4 } || hello[0] != "hello" || hello[1] != "rts-net" ? "not an RTS game"
                : hello[2] != ProtocolVersion.ToString(CultureInfo.InvariantCulture) ? "a different version of the game"
                : !ulong.TryParse(hello[3], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hash) || hash != _contentHash ? "different game data"
                : null;
            bool watch = hello is { Length: 6 } && hello[5] == "watch";
            lock (_lock)
            {
                if (refusal == null && watch)
                {
                    // A spectator (issue #409): any time, while there is room.
                    _watchers.RemoveAll(c => c.Ended);
                    refusal = _disposed ? "the match has ended" : _watchers.Count >= MaxWatchers ? "too many are watching" : null;
                    if (refusal == null)
                    {
                        client = new Client(socket, writer, _nextWatcher++, Clean(hello![4])) { Watching = true };
                        _watchers.Add(client);
                        client.Write(string.Create(CultureInfo.InvariantCulture, $"welcome {client.Peer} watch"));
                        if (_started)
                        {
                            WriteStart(client);
                            foreach (var past in _transcript) client.Write(past);
                        }
                    }
                }
                if (client == null && refusal == null && _started && !_disposed && hello!.Length > 4)
                {
                    // A player of this match whose connection was lost, coming back under the same name.
                    string again = Clean(hello[4]);
                    int at = _clients.FindIndex(c => c.Ended && c.Name == again);
                    if (at >= 0)
                    {
                        var old = _clients[at];
                        client = new Client(socket, writer, old.Peer, old.Name, old.Returns + 1);
                        _clients[at] = client;
                        client.Write(string.Create(CultureInfo.InvariantCulture, $"welcome {client.Peer} rejoin {client.Returns}"));
                        WriteStart(client);
                        foreach (var past in _transcript) client.Write(past);
                        _inbox.Enqueue(new NetEvent(client.Peer, null, Back: true));
                    }
                }
                if (client == null && refusal == null && (_started || _disposed)) refusal = "the match has already started";
                if (client == null && refusal == null && _clients.Count >= _maxClients) refusal = "the match is full";
                if (refusal != null)
                {
                    writer.WriteLine("refuse " + refusal);
                    socket.Close();
                    return;
                }
                if (client == null)
                {
                    string name = hello!.Length > 4 ? Clean(hello[4]) : $"Player {_clients.Count + 1}";
                    client = new Client(socket, writer, _clients.Count + 1, name);
                    _clients.Add(client);
                    client.Write(string.Create(CultureInfo.InvariantCulture, $"welcome {client.Peer}"));
                }
            }
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                // Pass it on first, so whatever the host hears of this client the others have been sent too.
                lock (_lock)
                {
                    if (client.Watching && !line.StartsWith("chat ", StringComparison.Ordinal)) continue; // a spectator only talks
                    PassOn(client, string.Create(CultureInfo.InvariantCulture, $"{client.Peer} {line}"));
                    _inbox.Enqueue(new NetEvent(client.Peer, line));
                }
            }
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { }
        if (client == null) return;
        lock (_lock)
        {
            // Before the match starts a player who goes is just gone; after, the session hears of it.
            client.Close();
            client.Ended = true;
            if (client.Watching)
            {
                _watchers.Remove(client);
                return;
            }
            if (!_started) _clients.Remove(client);
            else if (_clients.Contains(client)) _inbox.Enqueue(new NetEvent(client.Peer, null));
            if (!_started)
                for (int i = 0; i < _clients.Count; i++) _clients[i].Renumber(i + 1);
        }
    }

    /// <summary>A player's name as shown to others: no spaces or separators, at most 24 letters.</summary>
    internal static string Clean(string name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name)
            if (!char.IsControl(ch) && ch != '|' && ch != ' ' && sb.Length < 24) sb.Append(ch);
        return sb.Length > 0 ? sb.ToString() : "Player";
    }

    private sealed class Client
    {
        private readonly TcpClient _socket;
        private readonly StreamWriter _writer;

        public Client(TcpClient socket, StreamWriter writer, int peer, string name, int returns = 0)
        {
            _socket = socket;
            _writer = writer;
            Peer = peer;
            Name = name;
            Returns = returns;
        }

        public int Peer { get; private set; }
        public string Name { get; }

        /// <summary>True for a spectator (issue #409).</summary>
        public bool Watching { get; init; }

        /// <summary>How many times this player has come back after a lost connection.</summary>
        public int Returns { get; }

        /// <summary>True once the host has stopped reading this connection (and told the session it was lost).</summary>
        public bool Ended { get; set; }
        public bool Gone { get; private set; }

        public void Renumber(int peer)
        {
            if (peer == Peer) return;
            Peer = peer;
            Write(string.Create(CultureInfo.InvariantCulture, $"welcome {peer}"));
        }

        public void Write(string line)
        {
            if (Gone) return;
            try { _writer.WriteLine(line); }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { Gone = true; }
        }

        public void Close()
        {
            Gone = true;
            try { _socket.Close(); } catch (SocketException) { }
        }
    }
}

/// <summary>
/// A player's connection to a host (see <see cref="TcpHost"/>): <see cref="Connect"/> joins, <see cref="TryStart"/>
/// tells when the host started the match.
/// </summary>
public sealed class TcpJoin : INetLink
{
    private readonly TcpClient _socket;
    private readonly StreamWriter _writer;
    private readonly ConcurrentQueue<string?> _lines = new();
    private readonly ConcurrentQueue<NetEvent> _inbox = new();
    private readonly object _writeLock = new();
    private volatile int _peer;
    private NetSetup? _setup;
    private Rts.Sim.World.RegionMap? _map;

    private TcpJoin(TcpClient socket, StreamReader reader, StreamWriter writer, int peer)
    {
        _socket = socket;
        _writer = writer;
        _peer = peer;
        new Thread(() => ReadLoop(reader)) { IsBackground = true, Name = "rts-net host" }.Start();
    }

    /// <summary>
    /// Joins the host at <paramref name="address"/> (a name or IP address), or with <paramref name="watch"/> comes to
    /// watch its match (issue #409). Throws <see cref="IOException"/> with the reason when it cannot connect or the
    /// host turns the player away.
    /// </summary>
    public static TcpJoin Connect(string address, int port, ulong contentHash, string name, int timeoutMs = 10_000, bool watch = false)
    {
        var socket = new TcpClient { NoDelay = true };
        try
        {
            if (!socket.ConnectAsync(address, port).Wait(timeoutMs)) throw new IOException($"No answer from {address}:{port}");
        }
        catch (AggregateException e) when (e.InnerException is SocketException se)
        {
            socket.Dispose();
            throw new IOException($"Could not connect to {address}:{port}: {se.Message}", se);
        }
        var stream = socket.GetStream();
        var reader = new StreamReader(stream, new UTF8Encoding(false));
        var writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        writer.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"hello rts-net {TcpHost.ProtocolVersion} {contentHash:x16} {TcpHost.Clean(name)}{(watch ? " watch" : "")}"));
        socket.ReceiveTimeout = timeoutMs;
        string? answer;
        try { answer = reader.ReadLine(); }
        catch (IOException) { answer = null; }
        socket.ReceiveTimeout = 0;
        var welcome = answer?.Split(' ');
        if (welcome is { Length: >= 2 } && welcome[0] == "welcome"
            && int.TryParse(welcome[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peer))
        {
            int rejoin = welcome.Length >= 4 && welcome[2] == "rejoin"
                && int.TryParse(welcome[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
            bool watching = welcome.Length >= 3 && welcome[2] == "watch";
            return new TcpJoin(socket, reader, writer, peer) { Rejoin = rejoin, Watching = watching && NetSetup.IsWatcher(peer) };
        }
        socket.Dispose();
        throw new IOException(answer != null && answer.StartsWith("refuse ", StringComparison.Ordinal)
            ? $"The host turned you away: {answer[7..]}" : $"{address}:{port} is not hosting a match");
    }

    /// <summary>This PC's peer number; it can change while waiting, if a player before it leaves.</summary>
    public int Peer => _peer;

    /// <summary>True once the host's connection is lost.</summary>
    public bool Lost { get; private set; }

    /// <summary>
    /// Why this PC cannot play the match the host started (issue #429: the handmade map did not come whole, or is not
    /// the one the match names), or null. Set with <see cref="Lost"/>.
    /// </summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// Above 0 when this player is coming back to a match in progress after a lost connection (issue #400): which
    /// time back it is (1 for the first), for <see cref="LockstepSession"/>'s constructor. 0 when joining a lobby.
    /// </summary>
    public int Rejoin { get; private init; }

    /// <summary>True when this PC came to watch the match as a spectator (issue #409), not to play.</summary>
    public bool Watching { get; private init; }

    /// <summary>
    /// The match's setup once the host has started it, else null. Only after this may the link be given to a
    /// <see cref="LockstepSession"/>.
    /// </summary>
    public NetSetup? TryStart()
    {
        if (_setup != null) return _setup;
        if (Problem != null) return null; // this PC cannot play the match (see Problem)
        while (_lines.TryDequeue(out var line))
        {
            if (line == null)
            {
                Lost = true;
                return null;
            }
            if (line.StartsWith("welcome ", StringComparison.Ordinal)) _peer = int.Parse(line[8..].Split(' ')[0], CultureInfo.InvariantCulture);
            else if (NetMap.IsMapLine(line))
            {
                // The handmade map the match is played on (issue #429), just before the start message.
                try { _map = NetMap.Read(line).Map; }
                catch (FormatException e) { Problem = e.Message; }
            }
            else if (line.StartsWith("start ", StringComparison.Ordinal))
            {
                NetSetup setup;
                int peer;
                try { (peer, setup) = NetSetup.ParseStart(line, _map); }
                catch (FormatException e)
                {
                    // A map that never came or is not the one the match names: this PC cannot play it.
                    Problem ??= e.Message;
                    Lost = true;
                    Dispose();
                    return null;
                }
                _map = null; // kept by the setup now
                _peer = peer;
                _setup = setup;
                return setup;
            }
            else Take(line); // the lobby's chat, read through TryReceive
        }
        return null;
    }

    public void Send(string message)
    {
        lock (_writeLock)
        {
            try { _writer.WriteLine(message); }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { }
        }
    }

    /// <summary>
    /// The next message that came in. Before the match starts only what <see cref="TryStart"/> has read comes out
    /// (the lobby's chat), so call that first; the lines after the start message wait for the match.
    /// </summary>
    public bool TryReceive(out NetEvent e)
    {
        if (_setup != null)
            while (_lines.TryDequeue(out var line)) Take(line);
        return _inbox.TryDequeue(out e);
    }

    private void Take(string? line)
    {
        if (line == null)
        {
            Lost = true;
            _inbox.Enqueue(new NetEvent(0, null));
            return;
        }
        int space = line.IndexOf(' ');
        if (space > 0 && int.TryParse(line.AsSpan(0, space), NumberStyles.Integer, CultureInfo.InvariantCulture, out int from))
            _inbox.Enqueue(new NetEvent(from, line[(space + 1)..]));
    }

    private void ReadLoop(StreamReader reader)
    {
        try
        {
            string? line;
            while ((line = reader.ReadLine()) != null) _lines.Enqueue(line);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException) { }
        _lines.Enqueue(null);
    }

    public void Dispose()
    {
        try { _socket.Close(); } catch (SocketException) { }
    }
}
