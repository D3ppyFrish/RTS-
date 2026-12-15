using System;
using System.Collections.Generic;

namespace Rts.Sim.Net;

/// <summary>
/// Something a peer received: a message from peer <see cref="From"/>, or, with <see cref="Message"/> null, the news
/// that its connection was lost (a host hears it of a client, a client of the host), or, with <see cref="Back"/>, the
/// news (for the host) that client <see cref="From"/> has connected again and been sent the match so far.
/// </summary>
public readonly record struct NetEvent(int From, string? Message, bool Back = false);

/// <summary>
/// One PC's connection to the others in a networked match (see <see cref="LockstepSession"/>). Peer 0 is the host;
/// clients are numbered from 1 in the order they joined. A message one peer sends reaches every other peer, through
/// the host, in the order it was sent; events from one peer are never reordered. A client that loses the host hears
/// it as a lost event from peer 0. Messages are single lines of text. A client that drops out of a match can connect
/// again (issue #400): it is first sent every message of the match so far, its own included, in the order the host
/// passed them on, then the live ones, and the host hears a back event.
/// </summary>
public interface INetLink : IDisposable
{
    /// <summary>This PC's peer number: 0 for the host.</summary>
    int Peer { get; }

    /// <summary>Send a line to every other peer.</summary>
    void Send(string message);

    /// <summary>The next event that came in, if any; never waits.</summary>
    bool TryReceive(out NetEvent e);
}

/// <summary>
/// Peers in one process that pass messages to each other through a host, as the network would: for tests and for
/// trying a networked match without a network. Messages can be held back (<see cref="Hold"/>) to play a slow
/// connection, and a client can drop out (<see cref="Drop"/>) and come back (<see cref="Rejoin"/>). Spectators
/// (issue #409) come with <see cref="Watch"/>, at any time, and leave with <see cref="StopWatching"/>.
/// </summary>
public sealed class LoopbackHub
{
    // Slots: the players' peers first, then one for each spectator who has come (peer FirstWatcher + n in slot peers + n).
    private readonly List<Queue<NetEvent>> _inbox = new();
    private readonly List<bool> _held = new(), _dropped = new();
    private readonly int[] _returns;
    private readonly int _peers;
    private readonly List<(int To, NetEvent E)> _pending = new();
    private readonly List<NetEvent> _transcript = new(); // every message sent, in order

    public LoopbackHub(int peers)
    {
        if (peers < 1) throw new ArgumentOutOfRangeException(nameof(peers));
        _peers = peers;
        for (int i = 0; i < peers; i++) AddSlot();
        _returns = new int[peers];
        Links = new INetLink[peers];
        for (int i = 0; i < peers; i++) Links[i] = new Link(this, i);
    }

    public INetLink[] Links { get; }

    // Each spectator's link, by slot past the players'.
    private readonly List<Link> _watchers = new();

    private void AddSlot()
    {
        _inbox.Add(new Queue<NetEvent>());
        _held.Add(false);
        _dropped.Add(false);
    }

    private int Slot(int peer) => peer < _peers ? peer : _peers + peer - NetSetup.FirstWatcher;

    /// <summary>
    /// A spectator comes to watch (issue #409): it gets every message so far, then the live ones, as the host would
    /// send them. Of its own messages only chat reaches the others.
    /// </summary>
    public INetLink Watch()
    {
        var link = new Link(this, NetSetup.FirstWatcher + _watchers.Count);
        _watchers.Add(link);
        AddSlot();
        foreach (var e in _transcript) Deliver(Slot(link.Peer), e);
        return link;
    }

    /// <summary>A spectator goes: nobody hears of it, and it hears nothing more.</summary>
    public void StopWatching(INetLink watcher) => _dropped[Slot(watcher.Peer)] = true;

    /// <summary>Hold everything on its way to <paramref name="peer"/> until it is released, like a slow connection.</summary>
    public void Hold(int peer, bool held = true)
    {
        int slot = Slot(peer);
        _held[slot] = held;
        if (held) return;
        for (int i = 0; i < _pending.Count; i++)
            if (_pending[i].To == slot)
            {
                _inbox[slot].Enqueue(_pending[i].E);
                _pending.RemoveAt(i--);
            }
    }

    /// <summary>
    /// Client <paramref name="peer"/>'s connection is lost: it sends and receives nothing more, and the host hears
    /// of it after everything the client sent before.
    /// </summary>
    public void Drop(int peer)
    {
        if (peer == 0) throw new ArgumentException("Drop a client; the host losing its clients is each client's drop");
        _dropped[peer] = true;
        Deliver(0, new NetEvent(peer, null));
    }

    /// <summary>
    /// Dropped client <paramref name="peer"/> connects again: it gets every message so far (its own too), then the
    /// live ones, and the host hears it is back. Returns which return this is (1 for the first), as the host's
    /// welcome would say, and the new link in <see cref="Links"/>.
    /// </summary>
    public int Rejoin(int peer)
    {
        if (peer == 0 || !_dropped[peer]) throw new ArgumentException($"Peer {peer} has not dropped out");
        _dropped[peer] = false;
        _inbox[peer].Clear();
        for (int i = _pending.Count - 1; i >= 0; i--)
            if (_pending[i].To == peer) _pending.RemoveAt(i);
        foreach (var e in _transcript) Deliver(peer, e);
        Links[peer] = new Link(this, peer);
        Deliver(0, new NetEvent(peer, null, Back: true));
        return ++_returns[peer];
    }

    // to is a slot (see Slot).
    private void Deliver(int to, NetEvent e)
    {
        if (_dropped[to]) return;
        if (_held[to]) _pending.Add((to, e));
        else _inbox[to].Enqueue(e);
    }

    private sealed class Link : INetLink
    {
        private readonly LoopbackHub _hub;

        public Link(LoopbackHub hub, int peer)
        {
            _hub = hub;
            Peer = peer;
        }

        public int Peer { get; }

        private int Slot => _hub.Slot(Peer);

        // Dropped, or replaced by the link a rejoin made.
        private bool Gone => _hub._dropped[Slot] || (Peer < _hub._peers && _hub.Links[Peer] != this);

        public void Send(string message)
        {
            if (Gone) return;
            // A spectator only talks (issue #409); the host passes on nothing else from one.
            if (NetSetup.IsWatcher(Peer) && !message.StartsWith("chat ", StringComparison.Ordinal)) return;
            _hub._transcript.Add(new NetEvent(Peer, message));
            for (int to = 0; to < _hub._inbox.Count; to++)
                if (to != Slot) _hub.Deliver(to, new NetEvent(Peer, message));
        }

        public bool TryReceive(out NetEvent e)
        {
            if (Gone || !_hub._inbox[Slot].TryDequeue(out e))
            {
                e = default;
                return false;
            }
            return true;
        }

        public void Dispose() { }
    }
}
