using System;
using System.Collections.Generic;

namespace Rts.Sim.Net;

/// <summary>
/// Something a peer received: a message from peer <see cref="From"/>, or, with <see cref="Message"/> null, the news
/// that its connection was lost (a host hears it of a client, a client of the host).
/// </summary>
public readonly record struct NetEvent(int From, string? Message);

/// <summary>
/// One PC's connection to the others in a networked match (see <see cref="LockstepSession"/>). Peer 0 is the host;
/// clients are numbered from 1 in the order they joined. A message one peer sends reaches every other peer, through
/// the host, in the order it was sent; events from one peer are never reordered. A client that loses the host hears
/// it as a lost event from peer 0. Messages are single lines of text.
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
/// connection, and a client can drop out (<see cref="Drop"/>).
/// </summary>
public sealed class LoopbackHub
{
    private readonly Queue<NetEvent>[] _inbox;
    private readonly bool[] _held, _dropped;
    private readonly List<(int To, NetEvent E)> _pending = new();

    public LoopbackHub(int peers)
    {
        if (peers < 1) throw new ArgumentOutOfRangeException(nameof(peers));
        _inbox = new Queue<NetEvent>[peers];
        for (int i = 0; i < peers; i++) _inbox[i] = new Queue<NetEvent>();
        _held = new bool[peers];
        _dropped = new bool[peers];
        Links = new INetLink[peers];
        for (int i = 0; i < peers; i++) Links[i] = new Link(this, i);
    }

    public INetLink[] Links { get; }

    /// <summary>Hold everything on its way to <paramref name="peer"/> until it is released, like a slow connection.</summary>
    public void Hold(int peer, bool held = true)
    {
        _held[peer] = held;
        if (held) return;
        for (int i = 0; i < _pending.Count; i++)
            if (_pending[i].To == peer)
            {
                _inbox[peer].Enqueue(_pending[i].E);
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

        public void Send(string message)
        {
            if (_hub._dropped[Peer]) return;
            for (int to = 0; to < _hub._inbox.Length; to++)
                if (to != Peer) _hub.Deliver(to, new NetEvent(Peer, message));
        }

        public bool TryReceive(out NetEvent e)
        {
            if (_hub._dropped[Peer] || !_hub._inbox[Peer].TryDequeue(out e))
            {
                e = default;
                return false;
            }
            return true;
        }

        public void Dispose() { }
    }
}
