using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Rts.Sim.Net;

/// <summary>
/// A networked match played in lockstep (the design doc's multiplayer): every PC runs the same simulation, and only
/// the players' orders travel. The match runs in turns of <see cref="TicksPerTurn"/> ticks. The orders this PC's
/// players give go out as its batch for the turn <see cref="InputDelay"/> turns ahead, and a turn only starts once
/// every peer's batch for it is in; its orders are then applied at the turn's first tick, peer by peer (the host
/// first) and in the order each peer gave them, the same on every PC. So every PC goes through the same states, and
/// a slow connection makes everyone wait rather than drift apart.
///
/// Messages (each a line; see <see cref="INetLink"/>):
/// <code>
/// turn T HASH|ENTRY|ENTRY...   this peer's batch for turn T: HASH is its state hash at the start of turn T - InputDelay
///                              in hex when that turn is a multiple of HashEveryTurns, else "-"; each entry is a command
///                              (see CommandWire) or "pause"
/// resume T                     the pause that began at turn T is over (anyone may end it)
/// left PEER T                  (from the host) PEER's connection was lost: its players surrender at turn T, and from
///                              then on it is counted as giving no orders
/// chat NAME TEXT               a chat message (see NetChat): kept in Chat, never part of a turn
/// </code>
/// </summary>
public sealed class LockstepSession
{
    /// <summary>Ticks in a turn: 4, a fifth of a second.</summary>
    public const int TicksPerTurn = 4;

    /// <summary>How many turns ahead a peer's orders are sent: 2, so an order takes effect 0.4 to 0.6 seconds after it is given.</summary>
    public const int InputDelay = 2;

    /// <summary>Pauses each peer may call in a match (the design doc: "a limited number of pauses per player").</summary>
    public const int PausesPerPeer = 3;

    /// <summary>Turns between state hash checks: 25, every 5 seconds of play.</summary>
    public const int HashEveryTurns = 25;

    private readonly Simulation _sim;
    private readonly INetLink _link;
    private readonly int[][] _controls;
    private readonly List<string> _outgoing = new();
    // Batches that came in, by turn then peer. A peer's batches for the first InputDelay turns are empty.
    private readonly SortedDictionary<long, string[]?[]> _batches = new();
    // Each peer's hash at the start of a turn that is checked, by turn; this PC's own is in its slot.
    private readonly SortedDictionary<long, ulong?[]> _hashes = new();
    private readonly HashSet<long> _resumed = new();
    private readonly long[] _leftAt; // the turn each peer left at, long.MaxValue while it plays
    private readonly long[] _lastTurnFrom; // the last turn each peer sent a batch for (for the host, when one leaves)
    private readonly int[] _pausesLeft;
    private readonly List<ChatLine> _chat = new();
    private bool _turnStarted, _sent, _pauseAsked;
    private long _pauseAt = -1;

    public LockstepSession(Simulation sim, INetLink link, NetSetup setup)
    {
        if (sim.Tick != 0) throw new InvalidOperationException("A networked match starts before the first tick");
        if (link.Peer < 0 || link.Peer >= setup.Peers) throw new ArgumentException($"No peer {link.Peer} in this match", nameof(link));
        _sim = sim;
        _link = link;
        Setup = setup;
        _controls = setup.Controls.Select(c => c.ToArray()).ToArray();
        _leftAt = Enumerable.Repeat(long.MaxValue, setup.Peers).ToArray();
        _lastTurnFrom = Enumerable.Repeat((long)InputDelay - 1, setup.Peers).ToArray();
        _pausesLeft = Enumerable.Repeat(PausesPerPeer, setup.Peers).ToArray();
        // Orders the game schedules go out with this PC's batches; those for players it does not play are dropped.
        sim.Outbox = c =>
        {
            if (Array.IndexOf(_controls[Peer], c.PlayerId) >= 0) Issue(c);
        };
    }

    public NetSetup Setup { get; }

    /// <summary>This PC's peer number (0 for the host).</summary>
    public int Peer => _link.Peer;

    /// <summary>The players this PC gives orders for.</summary>
    public IReadOnlyList<int> Controlled => _controls[Peer];

    /// <summary>The turn being played, or waited for.</summary>
    public long Turn { get; private set; }

    /// <summary>Peers whose batch for the current turn has not come in yet (empty unless the match is waiting on them).</summary>
    public IReadOnlyList<int> WaitingFor { get; private set; } = Array.Empty<int>();

    /// <summary>True while the match is stopped at a turn because a peer's orders are late.</summary>
    public bool Waiting => WaitingFor.Count > 0;

    /// <summary>True while a pause holds the match; orders given now go out when it ends.</summary>
    public bool Paused { get; private set; }

    /// <summary>The peer whose pause holds the match, or -1.</summary>
    public int PausedBy { get; private set; } = -1;

    /// <summary>Pauses <paramref name="peer"/> may still call.</summary>
    public int PausesLeft(int peer) => _pausesLeft[peer];

    /// <summary>True once <paramref name="peer"/>'s connection was lost (its players surrendered).</summary>
    public bool HasLeft(int peer) => _leftAt[peer] != long.MaxValue;

    /// <summary>A client's connection to the host was lost: the match cannot go on here.</summary>
    public bool HostLost { get; private set; }

    /// <summary>
    /// The first turn at whose start two PCs' state hashes differed, or -1 while they agree. A desync is a bug: the
    /// match goes on, but the PCs no longer see the same game.
    /// </summary>
    public long DesyncTurn { get; private set; } = -1;

    /// <summary>The peers whose hash at <see cref="DesyncTurn"/> differed from the lowest-numbered peer's that came in.</summary>
    public IReadOnlyList<int> DesyncPeers { get; private set; } = Array.Empty<int>();

    /// <summary>
    /// The chat so far, oldest first: this PC's own messages and those that came in (issue #396). Talking never
    /// touches the simulation, so it goes on while the match is paused or waiting.
    /// </summary>
    public IReadOnlyList<ChatLine> Chat => _chat;

    /// <summary>
    /// Says <paramref name="text"/> to everyone as <paramref name="name"/>, at once (not with a turn). False when the
    /// message is empty once cleaned (see <see cref="NetChat.Clean"/>).
    /// </summary>
    public bool Say(string name, string text)
    {
        var message = NetChat.Format(name, text);
        if (message == null || !NetChat.TryRead(Peer, message, out var line)) return false;
        _link.Send(message);
        _chat.Add(line);
        return true;
    }

    /// <summary>Reads what came in without running a tick: for the chat and the news while the game is not stepping.</summary>
    public void Poll() => Receive();

    /// <summary>Called before each tick this session runs (the computer players think here, giving orders through <see cref="Issue"/>).</summary>
    public Action? BeforeTick { get; set; }

    /// <summary>
    /// An order from one of this PC's players. It goes out with the next batch and is applied, on every PC, at the
    /// start of that batch's turn.
    /// </summary>
    public void Issue(Command command)
    {
        if (Array.IndexOf(_controls[Peer], command.PlayerId) < 0)
            throw new ArgumentException($"Peer {Peer} does not give orders for player {command.PlayerId}", nameof(command));
        _outgoing.Add(CommandWire.Format(command));
    }

    /// <summary>
    /// Asks for a pause: it starts at the same turn on every PC once this PC's next batch is in. False when this
    /// peer has no pauses left or the match is already paused.
    /// </summary>
    public bool Pause()
    {
        if (Paused || _pausesLeft[Peer] == 0 || _pauseAsked) return false;
        _outgoing.Add("pause");
        _pauseAsked = true;
        return true;
    }

    /// <summary>Ends the pause holding the match, for every PC; any peer may.</summary>
    public void Resume()
    {
        if (!Paused) return;
        _link.Send(string.Create(CultureInfo.InvariantCulture, $"resume {_pauseAt}"));
        _resumed.Add(_pauseAt);
    }

    /// <summary>
    /// Reads what came in, then runs up to <paramref name="maxTicks"/> ticks, as far as the other peers' orders
    /// allow. Returns the ticks run: fewer when the match waits on a peer or is paused.
    /// </summary>
    public int Advance(int maxTicks)
    {
        Receive();
        int ran = 0;
        while (ran < maxTicks && !HostLost)
        {
            if (!_turnStarted && !StartTurn()) break;
            BeforeTick?.Invoke();
            _sim.Step();
            ran++;
            if (_sim.Tick % TicksPerTurn == 0)
            {
                Turn++;
                _turnStarted = _sent = false;
            }
        }
        return ran;
    }

    /// <summary>Tries to start the current turn: false while it waits on a pause or a late batch.</summary>
    private bool StartTurn()
    {
        if (_pauseAt == Turn && !_resumed.Contains(Turn))
        {
            Paused = true;
            return false;
        }
        if (Paused)
        {
            Paused = false;
            PausedBy = -1;
        }
        if (!_sent)
        {
            SendBatch();
            _sent = true;
        }
        var batch = BatchFor(Turn);
        var waiting = new List<int>();
        for (int k = 0; k < batch.Length; k++)
            if (batch[k] == null && Turn < _leftAt[k]) waiting.Add(k);
        WaitingFor = waiting;
        if (waiting.Count > 0) return false;
        _batches.Remove(Turn);
        Apply(batch);
        _turnStarted = true;
        return true;
    }

    private void SendBatch()
    {
        long target = Turn + InputDelay;
        string hash = "-";
        if (Turn % HashEveryTurns == 0)
        {
            ulong h = _sim.StateHash();
            hash = h.ToString("X16", CultureInfo.InvariantCulture);
            RecordHash(Turn, Peer, h);
        }
        var entries = new List<string>(_outgoing.Count + 1) { string.Create(CultureInfo.InvariantCulture, $"turn {target} {hash}") };
        entries.AddRange(_outgoing);
        _outgoing.Clear();
        _link.Send(string.Join('|', entries));
        BatchFor(target)[Peer] = entries.Skip(1).ToArray();
        _lastTurnFrom[Peer] = target;
    }

    /// <summary>Applies a turn's batches, peer by peer: a dropped peer's surrender, the orders, then a pause.</summary>
    private void Apply(string[]?[] batch)
    {
        bool pauseCalled = false;
        for (int k = 0; k < batch.Length; k++)
        {
            if (_leftAt[k] == Turn)
                foreach (int p in _controls[k])
                    _sim.Enqueue(_sim.Tick, new SurrenderCommand(p));
            if (Turn >= _leftAt[k] || batch[k] is not { } entries) continue;
            var commands = new List<string>();
            foreach (var entry in entries)
            {
                if (entry == "pause")
                {
                    if (k == Peer) _pauseAsked = false;
                    // The first pause called in a turn counts; the peer must have one left.
                    if (!pauseCalled && _pausesLeft[k] > 0)
                    {
                        pauseCalled = true;
                        _pausesLeft[k]--;
                        _pauseAt = Turn + 1;
                        PausedBy = k;
                    }
                    continue;
                }
                commands.Add(entry);
            }
            List<Command> parsed;
            try { parsed = CommandWire.Parse(commands); }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException or ArgumentException)
            {
                continue; // a batch that does not read is dropped, the same on every PC
            }
            foreach (var c in parsed)
                if (Array.IndexOf(_controls[k], c.PlayerId) >= 0) // a peer gives orders only for its own players
                    _sim.Enqueue(_sim.Tick, c);
        }
    }

    private void Receive()
    {
        while (_link.TryReceive(out var e))
        {
            if (e.From < 0 || e.From >= Setup.Peers) continue;
            if (e.Message == null)
            {
                Lost(e.From);
                continue;
            }
            try { Read(e.From, e.Message); }
            catch (Exception ex) when (ex is FormatException or OverflowException or IndexOutOfRangeException or ArgumentException) { }
        }
    }

    private void Read(int from, string message)
    {
        var ci = CultureInfo.InvariantCulture;
        if (message.StartsWith("turn ", StringComparison.Ordinal))
        {
            var entries = message.Split('|');
            var f = entries[0].Split(' ');
            long turn = long.Parse(f[1], ci);
            if (turn < Turn || turn < InputDelay || turn >= _leftAt[from]) return;
            BatchFor(turn)[from] = entries.Skip(1).ToArray();
            _lastTurnFrom[from] = Math.Max(_lastTurnFrom[from], turn);
            if (f[2] != "-") RecordHash(turn - InputDelay, from, ulong.Parse(f[2], NumberStyles.AllowHexSpecifier, ci));
        }
        else if (NetChat.TryRead(from, message, out var chat))
            _chat.Add(chat);
        else if (message.StartsWith("resume ", StringComparison.Ordinal))
            _resumed.Add(long.Parse(message[7..], ci));
        else if (message.StartsWith("left ", StringComparison.Ordinal) && from == 0)
        {
            var f = message.Split(' ');
            Leave(int.Parse(f[1], ci), long.Parse(f[2], ci));
        }
    }

    /// <summary>A connection was lost: for a client, the host; for the host, a client, whose players then surrender.</summary>
    private void Lost(int peer)
    {
        if (Peer != 0)
        {
            if (peer == 0) HostLost = true;
            return;
        }
        if (peer == 0 || HasLeft(peer)) return;
        // Every batch the client sent before it went has reached everyone through the host; it leaves after the last.
        // No PC can have started a turn past its last batch, so that is where it stops.
        long at = _lastTurnFrom[peer] + 1;
        _link.Send(string.Create(CultureInfo.InvariantCulture, $"left {peer} {at}"));
        Leave(peer, at);
    }

    private void Leave(int peer, long at)
    {
        if (peer <= 0 || peer >= Setup.Peers || HasLeft(peer)) return;
        _leftAt[peer] = at;
        _pausesLeft[peer] = 0;
        if (Paused && PausedBy == peer) _resumed.Add(_pauseAt); // nobody waits on a pause from someone gone
    }

    private string[]?[] BatchFor(long turn)
    {
        if (!_batches.TryGetValue(turn, out var batch))
        {
            batch = new string[Setup.Peers][];
            if (turn < InputDelay)
                for (int k = 0; k < batch.Length; k++) batch[k] = Array.Empty<string>();
            _batches[turn] = batch;
        }
        return batch;
    }

    private void RecordHash(long turn, int peer, ulong hash)
    {
        if (!_hashes.TryGetValue(turn, out var hashes)) _hashes[turn] = hashes = new ulong?[Setup.Peers];
        hashes[peer] = hash;
        // Compare what is in against the first peer's hash that is in; once a desync is found, it stays.
        if (DesyncTurn >= 0) return;
        ulong? first = null;
        var odd = new List<int>();
        for (int k = 0; k < hashes.Length; k++)
        {
            if (hashes[k] is not { } h) continue;
            if (first == null) first = h;
            else if (h != first) odd.Add(k);
        }
        if (odd.Count > 0)
        {
            DesyncTurn = turn;
            DesyncPeers = odd;
        }
        // Old turns everyone has checked are let go.
        while (_hashes.Count > 0 && _hashes.First().Key < Turn - 4 * HashEveryTurns) _hashes.Remove(_hashes.First().Key);
    }
}
