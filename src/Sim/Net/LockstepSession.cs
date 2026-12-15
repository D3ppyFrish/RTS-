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
/// away PEER T                  (from the host) PEER's connection was lost: from turn T it is counted as giving no
///                              orders, and nobody waits for it, while its players stay in the match for it to rejoin
/// back PEER T N                (from the host) PEER has rejoined, for the Nth time: from turn T its batches count,
///                              and are waited for
/// left PEER T                  (from the host) PEER is gone for good: its players surrender at turn T, and from
///                              then on it is counted as giving no orders
/// chat NAME TEXT               a chat message (see NetChat): kept in Chat, never part of a turn
/// </code>
///
/// Rejoining (issue #400): a PC that comes back gets every message of the match so far from the host, in order, then
/// the live ones (see <see cref="TcpHost"/>), and plays the match through from its first tick (as fast as it can,
/// <see cref="CatchingUp"/>) to where the others are. It sends no batches until the host's <c>back</c> names the turn
/// from which it plays again.
///
/// Watching (issue #409): a spectator's session (its peer number is <see cref="NetSetup.FirstWatcher"/> or above) plays
/// the match from the batches that come in, like everyone else, but sends none: it gives no orders, calls and ends no
/// pauses, and nobody waits for it. One that comes in late is sent the match so far and plays it through
/// (<see cref="CatchingUp"/>). Its only messages are chat. It still checks its state against the players' hashes.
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

    /// <summary>Turns a dropped player has to rejoin before their side surrenders: 900, three minutes of play.</summary>
    public const long UsualRejoinTurns = 900;

    /// <summary>
    /// How far behind the newest batch a spectator may fall before it plays as fast as it can to catch up: 15 turns,
    /// three seconds (issue #409).
    /// </summary>
    public const long WatchBehindTurns = 15;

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
    private readonly long[] _awayFrom; // the turn each peer dropped at, long.MaxValue while it is connected
    private readonly long[] _backAt; // the turn a dropped peer plays again from, long.MaxValue until it rejoins
    private readonly List<(long From, long To)>[] _gaps; // each peer's earlier times away, [From, To) in turns
    private readonly int[] _returns; // how many times each peer has come back
    private readonly int _rejoin; // which of this PC's returns it is, 0 when it played from the start
    private long _lastSent = InputDelay - 1; // the last turn this PC sent its batch for
    private readonly int[] _pausesLeft;
    private readonly List<ChatLine> _chat = new();
    private bool _turnStarted, _sent, _pauseAsked;
    private long _pauseAt = -1;

    /// <summary>
    /// A session for this PC. With <paramref name="rejoin"/> above 0 it is coming back to a match in progress, for
    /// that many times (as the host told it): it plays through what the host sends of the match so far and gives no
    /// orders until the host lets it back in.
    /// </summary>
    public LockstepSession(Simulation sim, INetLink link, NetSetup setup, int rejoin = 0)
    {
        if (sim.Tick != 0) throw new InvalidOperationException("A networked match starts before the first tick");
        if (link.Peer < 0 || (link.Peer >= setup.Peers && !NetSetup.IsWatcher(link.Peer))) throw new ArgumentException($"No peer {link.Peer} in this match", nameof(link));
        _sim = sim;
        _link = link;
        Setup = setup;
        _controls = setup.Controls.Select(c => c.ToArray()).ToArray();
        _leftAt = Enumerable.Repeat(long.MaxValue, setup.Peers).ToArray();
        _lastTurnFrom = Enumerable.Repeat((long)InputDelay - 1, setup.Peers).ToArray();
        _awayFrom = Enumerable.Repeat(long.MaxValue, setup.Peers).ToArray();
        _backAt = Enumerable.Repeat(long.MaxValue, setup.Peers).ToArray();
        _gaps = Enumerable.Range(0, setup.Peers).Select(_ => new List<(long, long)>()).ToArray();
        _returns = new int[setup.Peers];
        _rejoin = rejoin;
        Rejoining = rejoin > 0;
        _pausesLeft = Enumerable.Repeat(PausesPerPeer, setup.Peers).ToArray();
        // Orders the game schedules go out with this PC's batches; those for players it does not play are dropped
        // (all of a spectator's).
        sim.Outbox = c =>
        {
            if (Array.IndexOf(Mine, c.PlayerId) >= 0) Issue(c);
        };
    }

    public NetSetup Setup { get; }

    /// <summary>This PC's peer number (0 for the host).</summary>
    public int Peer => _link.Peer;

    /// <summary>The players this PC gives orders for: none for a spectator.</summary>
    public IReadOnlyList<int> Controlled => Mine;

    private int[] Mine => Watching ? Array.Empty<int>() : _controls[Peer];

    /// <summary>True when this PC is a spectator (issue #409): it watches the match, playing no side.</summary>
    public bool Watching => NetSetup.IsWatcher(Peer);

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

    /// <summary>Pauses <paramref name="peer"/> may still call: none for a spectator.</summary>
    public int PausesLeft(int peer) => peer >= 0 && peer < _pausesLeft.Length ? _pausesLeft[peer] : 0;

    /// <summary>True once <paramref name="peer"/> is gone for good (its players surrendered).</summary>
    public bool HasLeft(int peer) => _leftAt[peer] != long.MaxValue;

    /// <summary>
    /// True while <paramref name="peer"/>'s connection is lost and it may still rejoin: its players stand, giving no
    /// orders, and nobody waits for it.
    /// </summary>
    public bool IsAway(int peer) => _awayFrom[peer] != long.MaxValue && _backAt[peer] == long.MaxValue && !HasLeft(peer);

    /// <summary>The turn <paramref name="peer"/> dropped at while it <see cref="IsAway"/>, else -1.</summary>
    public long AwaySince(int peer) => IsAway(peer) ? _awayFrom[peer] : -1;

    /// <summary>
    /// The turns a dropped player has to rejoin before the host surrenders their side; the host's to set (the others
    /// hear the outcome). <see cref="UsualRejoinTurns"/> unless changed.
    /// </summary>
    public long RejoinTurns { get; set; } = UsualRejoinTurns;

    /// <summary>True while this PC is coming back to a match and has not been let back in yet (see the constructor).</summary>
    public bool Rejoining { get; private set; }

    /// <summary>
    /// True while this PC is playing through a match it rejoined to catch up with the others: the game runs it as fast
    /// as it can rather than at the match's speed.
    /// </summary>
    public bool CatchingUp => Watching ? Newest - Turn > WatchBehindTurns
        : Rejoining || (_backAt[Peer] != long.MaxValue && Turn < _backAt[Peer]);

    /// <summary>The newest turn any peer's batch has come in for: how far the match has got, for a PC catching up.</summary>
    public long Newest { get; private set; }

    /// <summary>True when <paramref name="peer"/>'s batch for <paramref name="turn"/> counts: it was connected then.</summary>
    private bool Plays(int peer, long turn)
    {
        if (turn >= _leftAt[peer] || (turn >= _awayFrom[peer] && turn < _backAt[peer])) return false;
        foreach (var (from, to) in _gaps[peer])
            if (turn >= from && turn < to) return false;
        return true;
    }

    /// <summary>A client's connection to the host was lost: the match cannot go on here.</summary>
    public bool HostLost { get; private set; }

    /// <summary>
    /// The first turn at whose start two PCs' state hashes differed, or -1 while they agree. A desync is a bug: the
    /// match goes on, but the PCs no longer see the same game.
    /// </summary>
    public long DesyncTurn { get; private set; } = -1;

    /// <summary>
    /// The peers whose hash at <see cref="DesyncTurn"/> differed from the lowest-numbered peer's that came in; on a
    /// spectator's PC its own state counts as peer <c>Setup.Peers</c>.
    /// </summary>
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
        if (Array.IndexOf(Mine, command.PlayerId) < 0)
            throw new ArgumentException($"Peer {Peer} does not give orders for player {command.PlayerId}", nameof(command));
        _outgoing.Add(CommandWire.Format(command));
    }

    /// <summary>
    /// Asks for a pause: it starts at the same turn on every PC once this PC's next batch is in. False when this
    /// peer has no pauses left or the match is already paused, and always for a spectator.
    /// </summary>
    public bool Pause()
    {
        if (Watching || Paused || _pausesLeft[Peer] == 0 || _pauseAsked || CatchingUp) return false;
        _outgoing.Add("pause");
        _pauseAsked = true;
        return true;
    }

    /// <summary>Ends the pause holding the match, for every PC; any player may (a spectator may not).</summary>
    public void Resume()
    {
        if (!Paused || Watching) return;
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
        // A spectator that lost the host still plays the turns that came in before it went.
        while (ran < maxTicks && (!HostLost || Watching))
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
            SendBatches();
            _sent = true;
        }
        if (Peer == 0) GiveUpOnDropped();
        var batch = BatchFor(Turn);
        var waiting = new List<int>();
        for (int k = 0; k < batch.Length; k++)
            if (batch[k] == null && Plays(k, Turn)) waiting.Add(k);
        WaitingFor = waiting;
        if (waiting.Count > 0) return false;
        _batches.Remove(Turn);
        Apply(batch);
        _turnStarted = true;
        return true;
    }

    /// <summary>
    /// Sends this PC's batches up to the turn <see cref="InputDelay"/> ahead: one, as a rule; none while rejoining;
    /// and, just let back in, empty ones for any turn it was let back at that it has already passed.
    /// </summary>
    private void SendBatches()
    {
        if (Watching)
        {
            // A spectator sends nothing, but checks its own state against the players' at the turns they do.
            _outgoing.Clear();
            if (Turn % HashEveryTurns == 0) RecordHash(Turn, Setup.Peers, _sim.StateHash());
            return;
        }
        if (Rejoining)
        {
            _outgoing.Clear(); // orders given while catching up are of a moment long gone
            return;
        }
        for (long target = _lastSent + 1; target <= Turn + InputDelay; target++) SendBatch(target);
    }

    private void SendBatch(long target)
    {
        _lastSent = Math.Max(_lastSent, target);
        string hash = "-";
        if (target == Turn + InputDelay && Turn % HashEveryTurns == 0)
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
            if (!Plays(k, Turn) || batch[k] is not { } entries) continue;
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
            if (e.From < 0 || e.From >= Setup.Peers)
            {
                // A spectator's only messages are chat (issue #409); anything else from one is not part of the match.
                if (NetSetup.IsWatcher(e.From) && e.Message != null && NetChat.TryRead(e.From, e.Message, out var said)) _chat.Add(said);
                continue;
            }
            if (e.Back)
            {
                Rejoined(e.From);
                continue;
            }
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
            Newest = Math.Max(Newest, turn);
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
        else if (message.StartsWith("away ", StringComparison.Ordinal) && from == 0)
        {
            var f = message.Split(' ');
            Away(int.Parse(f[1], ci), long.Parse(f[2], ci));
        }
        else if (message.StartsWith("back ", StringComparison.Ordinal) && from == 0)
        {
            var f = message.Split(' ');
            Back(int.Parse(f[1], ci), long.Parse(f[2], ci), int.Parse(f[3], ci));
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
        if (peer <= 0 || peer >= Setup.Peers || HasLeft(peer) || IsAway(peer)) return;
        // Every batch the client sent before it went has reached everyone through the host; it is away after the last.
        // No PC can have started a turn past its last batch, so that is where it stops. Its players stay in the match
        // for it to rejoin (GiveUpOnDropped surrenders them if it does not).
        long at = Math.Max(_lastTurnFrom[peer] + 1, _backAt[peer] == long.MaxValue ? 0 : _backAt[peer]);
        _link.Send(string.Create(CultureInfo.InvariantCulture, $"away {peer} {at}"));
        Away(peer, at);
    }

    /// <summary>
    /// The first turn the host can still name for a change every PC must make at the same turn: its own batch for
    /// <c>Turn + InputDelay</c> may be out, and no PC can start a turn before the host's batch for it is in, so the
    /// turn after that is one nobody has reached, and the host's message gets to everyone before its batch for it.
    /// </summary>
    private long NextFreeTurn => Turn + InputDelay + 1;

    /// <summary>(Host) A dropped client came back, and has been sent the match so far: it plays again from a turn ahead.</summary>
    private void Rejoined(int peer)
    {
        if (Peer != 0 || peer <= 0 || peer >= Setup.Peers || !IsAway(peer)) return;
        long at = Math.Max(NextFreeTurn, _awayFrom[peer]);
        int n = _returns[peer] + 1;
        _link.Send(string.Create(CultureInfo.InvariantCulture, $"back {peer} {at} {n}"));
        Back(peer, at, n);
    }

    /// <summary>(Host) A dropped client that has not come back in time surrenders.</summary>
    private void GiveUpOnDropped()
    {
        for (int k = 1; k < Setup.Peers; k++)
        {
            if (!IsAway(k) || Turn < _awayFrom[k] + RejoinTurns) continue;
            long at = NextFreeTurn;
            _link.Send(string.Create(CultureInfo.InvariantCulture, $"left {k} {at}"));
            Leave(k, at);
        }
    }

    private void Away(int peer, long at)
    {
        if (peer <= 0 || peer >= Setup.Peers || HasLeft(peer)) return;
        if (IsAway(peer)) return;
        // A PC catching up reads every drop of the match; the turns of the ones before still count as away.
        if (_awayFrom[peer] != long.MaxValue) _gaps[peer].Add((_awayFrom[peer], _backAt[peer]));
        _awayFrom[peer] = at;
        _backAt[peer] = long.MaxValue;
    }

    private void Back(int peer, long at, int n)
    {
        if (peer <= 0 || peer >= Setup.Peers || HasLeft(peer) || _awayFrom[peer] == long.MaxValue) return;
        _backAt[peer] = at;
        _returns[peer] = n;
        // An earlier return of this PC's, read while catching up, is not this one.
        if (peer != Peer || !Rejoining || n != _rejoin) return;
        // This PC is let back in: its first batch is for that turn.
        Rejoining = false;
        _lastSent = at - 1;
        if (_sent) SendBatches(); // a turn already under way: catch up on the batches due by now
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
        // One slot a peer, and one more for this PC's own state when it is a spectator.
        if (!_hashes.TryGetValue(turn, out var hashes)) _hashes[turn] = hashes = new ulong?[Setup.Peers + 1];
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
