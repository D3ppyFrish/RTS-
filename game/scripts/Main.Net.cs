using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Net;
using Rts.Sim.Replay;

namespace Rts.Game;

/// <summary>Networked matches (issue #382): the lobby before, and the lockstep session during.</summary>
public partial class Main
{
    private NetLobby? _lobby;
    // A networked match about to start: its setup and connection.
    private (NetSetup Setup, INetLink Link)? _netStart;
    private LockstepSession? _session;
    private INetLink? _netLink;
    private NetStatus? _netStatus;
    private ChatBox? _chat;

    /// <summary>
    /// Shows the lobby: hosting <paramref name="setup"/>'s match (on --net-port or the usual port), or with
    /// <paramref name="joinAddress"/> joining someone else's. With <paramref name="autoStart"/> (scripted tests), the
    /// host starts the match by itself once that many have joined. With <paramref name="watch"/> this PC comes to
    /// watch the match at <paramref name="joinAddress"/> as a spectator (issue #409).
    /// </summary>
    private void ShowLobby(MatchSetup setup, string? joinAddress, int autoStart = 0, bool watch = false)
    {
        _startScreen?.QueueFree();
        _startScreen = null;
        var lobby = new NetLobby { Name = "NetLobby", AutoStart = autoStart };
        AddChild(lobby);
        if (watch) joinAddress ??= _args.TryGetValue("net-watch", out var at) && at != "true" ? at : "127.0.0.1";
        if (joinAddress != null) lobby.InitJoin(_content, setup, joinAddress, watch);
        else
        {
            int port = _args.TryGetValue("net-port", out var ps) && int.TryParse(ps, out var p) ? p : TcpHost.DefaultPort;
            lobby.InitHost(_content, setup, port, WorldY);
        }
        lobby.Cancelled += () =>
        {
            lobby.QueueFree();
            _lobby = null;
            ShowStartScreen(setup);
        };
        lobby.Started += (netSetup, link, mine) =>
        {
            lobby.QueueFree();
            _lobby = null;
            _netStart = (netSetup, link);
            _starting = mine;
            _startFrames = 1;
        };
        _lobby = lobby;
    }

    /// <summary>The networked match's simulation, made from the host's setup, or null for a match on this PC alone.</summary>
    private Simulation? NetSimulation()
    {
        if (_netStart is not { } net) return null;
        var sim = net.Setup.CreateSimulation(_content);
        (WorldX, WorldY, WorldZ) = (sim.World.SizeX, sim.World.SizeY, sim.World.SizeZ);
        return sim;
    }

    /// <summary>
    /// Before the first tick of a networked match: the session that runs it, recording it as a replay; the clock's
    /// pause and speed are the session's from now on.
    /// </summary>
    private void StartSession()
    {
        if (_netStart is not { } net) return;
        _netStart = null;
        _sim.Recording = CommandLog.Parse(net.Setup.Header.ToString());
        _noReplay = "";
        _netLink = net.Link;
        // A player coming back after a lost connection (issue #400) plays the match through from the start first.
        _session = new LockstepSession(_sim, net.Link, net.Setup, net.Link is TcpJoin { Rejoin: > 0 } back ? back.Rejoin : 0);
        _clock.Session = _session;
        GD.Print(_session.Watching
            ? $"Networked match: watching as peer {_session.Peer}, {net.Setup.Peers} PCs playing"
            : $"Networked match: peer {_session.Peer} of {net.Setup.Peers}, playing {string.Join(", ", _session.Controlled)}");
    }

    /// <summary>True when this PC watches a networked match as a spectator (issue #409), playing no side.</summary>
    private bool Spectating => _session is { Watching: true };

    /// <summary>In a networked match, only this PC's own players are played by its computer players.</summary>
    private bool PlaysHere(int player) => _session == null || _session.Controlled.Contains(player);

    /// <summary>After the HUD is made: the networked match's news line.</summary>
    private void ShowNetStatus()
    {
        if (_session == null) return;
        _session.BeforeTick = () => { foreach (var ai in _computer) ai.Think(_sim, _issue); };
        _netStatus = new NetStatus { Name = "NetStatus" };
        _match!.AddChild(_netStatus);
        _netStatus.Init(_sim, _session);
        _chat = new ChatBox { Name = "ChatBox" };
        _match.AddChild(_chat);
        _chat.Init(_session, NetName);
    }

    /// <summary>The name this PC goes by in a networked match: the lobby's and the chat's.</summary>
    internal static string NetName => System.Environment.UserName;

    /// <summary>
    /// A frame of a networked match: the ticks the clock allows, as far as the other PCs' orders let the session
    /// go. Runs on after the match is over for you, so that the others' match does too.
    /// </summary>
    private void RunNetTicks(double step)
    {
        if (_session!.CatchingUp)
        {
            CatchUp();
            return;
        }
        int ticks = 0;
        while (_accumulator >= step && ticks < MaxTicksPerFrame)
        {
            if (_session!.Advance(1) == 0)
            {
                _accumulator = System.Math.Min(_accumulator, step);
                break;
            }
            _fallingRenderer.AfterTick();
            _spellRenderer.AfterTick();
            _accumulator -= step;
            ticks++;
            if (!_ended && Decided())
            {
                EndMatch();
                break;
            }
        }
        if (ticks == MaxTicksPerFrame) _accumulator = System.Math.Min(_accumulator, step);
    }

    /// <summary>Milliseconds of a frame a rejoining PC spends playing the match through to catch up.</summary>
    private const int CatchUpMsPerFrame = 40;

    /// <summary>
    /// A frame of a match this PC rejoined (issue #400): as many ticks as fit in <see cref="CatchUpMsPerFrame"/>, as
    /// far as the orders that came in allow, whatever the clock says, until it is up with the others.
    /// </summary>
    private void CatchUp()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (_session!.CatchingUp && watch.ElapsedMilliseconds < CatchUpMsPerFrame)
        {
            if (_session.Advance(LockstepSession.TicksPerTurn) == 0) break;
            _fallingRenderer.AfterTick();
            _spellRenderer.AfterTick();
            if (!_ended && Decided())
            {
                EndMatch();
                break;
            }
        }
        _accumulator = 0;
    }

    /// <summary>Lets the networked match go: the others hear this PC has left.</summary>
    private void LeaveNet()
    {
        _session = null;
        _netStatus = null;
        _chat = null;
        _netLink?.Dispose();
        _netLink = null;
    }

    /// <summary>For scripted tests: true while a pause holds the networked match.</summary>
    public bool NetPaused => _session?.Paused ?? false;

    /// <summary>For scripted tests: players whose connection to a networked match is lost, who may still rejoin.</summary>
    public int NetAway => _session == null ? 0 : Enumerable.Range(0, _session.Setup.Peers).Count(_session.IsAway);

    /// <summary>For scripted tests: true in a networked match this PC plays along with, not catching up after a rejoin.</summary>
    public bool NetCaughtUp => _session is { CatchingUp: false };

    /// <summary>For scripted tests: true while this PC watches a networked match as a spectator, caught up with it.</summary>
    public bool NetWatching => _session is { Watching: true, CatchingUp: false };

    /// <summary>For scripted tests: messages in a networked match's chat so far.</summary>
    public int NetChatCount => _session?.Chat.Count ?? 0;

    private string DescribeNet() => (_netStatus != null ? " " + _netStatus.Describe() : "") + (_chat != null ? " " + _chat.Describe() : "");
}
