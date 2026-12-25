using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Godot;
using Rts.Sim.Content;
using Rts.Sim.Net;
using Rts.Sim.Replay;

namespace Rts.Game;

/// <summary>
/// Waiting to start a networked match (issue #382). Hosting: it listens for players, lists who has joined and which
/// side each takes (the rivals', in order; computer players keep the rest), and Start match starts it for everyone.
/// Joining: it connects to the host and waits for the host to start. Either way <see cref="Started"/> hands over the
/// match's setup and the connection. Everyone in the lobby can talk (issue #396): the chat line under the sides sends
/// on Enter. Watching (issue #409): it connects as a spectator, and once the host starts (or at once, when the match is
/// already under way) hands over the match to watch; the host's list says who is watching. Controls for scripted input: lobby_start, lobby_cancel, lobby_chat_input; lobby_status is the text and
/// lobby_chat the talk.
/// </summary>
public partial class NetLobby : CanvasLayer
{
    /// <summary>The match starts: its setup, the connection, and this PC's own choices for it.</summary>
    public event Action<NetSetup, INetLink, MatchSetup>? Started;

    /// <summary>Back to the start screen.</summary>
    public event Action? Cancelled;

    private ContentDb _content = null!;
    private MatchSetup _setup = null!;
    private int _worldY;
    private TcpHost? _host;
    private TcpJoin? _join;
    private Task<TcpJoin>? _connecting;
    private string _address = "";
    private bool _watch;
    private Label _status = null!;
    private Label _sides = null!;
    private Button? _start;
    private Label _chat = null!;
    private LineEdit _say = null!;
    private readonly List<string> _talk = new();
    private bool _done;

    /// <summary>How many lines of talk the lobby shows.</summary>
    private const int TalkShown = 6;

    /// <summary>For scripted tests: the host starts the match by itself once this many have joined (0: never).</summary>
    public int AutoStart { get; set; }

    /// <summary>Hosts <paramref name="setup"/>'s match on <paramref name="port"/>, the world <paramref name="worldY"/> blocks tall.</summary>
    public void InitHost(ContentDb content, MatchSetup setup, int port, int worldY)
    {
        Build(content, setup, "Hosting a match");
        _worldY = worldY;
        try
        {
            _host = new TcpHost(port, content.Hash, setup.Players - 1);
            _status.Text = $"Others join with your address and port {_host.Port}:\n{string.Join("   ", Addresses().Select(a => $"{a}:{_host.Port}"))}";
            if (setup.Map != null) _status.Text += $"\nOn the handmade map {setup.Map}: it is sent to everyone who joins.";
        }
        catch (SocketException e)
        {
            _status.Text = $"Could not host on port {port}: {e.Message}";
        }
    }

    /// <summary>
    /// Joins the match hosted at <paramref name="address"/> (with :port, or the usual port), or with
    /// <paramref name="watch"/> comes to watch it as a spectator (issue #409).
    /// </summary>
    public void InitJoin(ContentDb content, MatchSetup mine, string address, bool watch = false)
    {
        _watch = watch;
        Build(content, mine, watch ? "Watching a match" : "Joining a match");
        int port = TcpHost.DefaultPort;
        int colon = address.LastIndexOf(':');
        if (colon > 0 && int.TryParse(address[(colon + 1)..], out var p))
        {
            port = p;
            address = address[..colon];
        }
        if (address.Length == 0) address = "127.0.0.1";
        _address = $"{address}:{port}";
        _status.Text = $"Connecting to {_address}…";
        string name = Main.NetName;
        ulong hash = content.Hash;
        _connecting = Task.Run(() => TcpJoin.Connect(address, port, hash, name, watch: watch));
    }

    private void Build(ContentDb content, MatchSetup setup, string heading)
    {
        _content = content;
        _setup = setup;
        Layer = 10;
        var backdrop = new ColorRect { Color = UiStyle.Current.Fill };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);
        var center = new CenterContainer { Theme = UiStyle.Theme };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(1f, 28));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        panel.AddChild(column);

        var title = Hud.MakeLabel(heading, 36);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        _status = Hud.MakeLabel("", 18);
        _status.Name = "lobby_status";
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(560, 0);
        column.AddChild(_status);
        _sides = Hud.MakeLabel("", 16);
        _sides.Name = "lobby_sides";
        _sides.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_sides);
        var rules = Hud.MakeLabel(_watch
            ? "You watch the whole map from the host's side and give no orders; you can talk with everyone."
            : $"Each player has {LockstepSession.PausesPerPeer} pauses; anyone can end a pause. The speed is 1×.", 14);
        rules.ThemeTypeVariation = UiStyle.Dim;
        rules.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(rules);

        _chat = Hud.MakeLabel("", 15);
        _chat.Name = "lobby_chat";
        _chat.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _chat.CustomMinimumSize = new Vector2(560, 0);
        _chat.Visible = false;
        column.AddChild(_chat);
        _say = new LineEdit
        {
            Name = "lobby_chat_input",
            PlaceholderText = "Say to everyone here (Enter sends)",
            MaxLength = NetChat.MaxLength,
            CustomMinimumSize = new Vector2(560, 34),
            Editable = false,
        };
        _say.TextSubmitted += Say;
        column.AddChild(_say);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 14);
        column.AddChild(buttons);
        if (heading.StartsWith("Hosting", StringComparison.Ordinal))
        {
            _start = Hud.MakeButton("Start match");
            _start.Name = "lobby_start";
            _start.ToggleMode = false;
            _start.Disabled = true;
            _start.CustomMinimumSize = new Vector2(200, 44);
            Hud.Frame(_start, Hud.AccentColour);
            _start.Pressed += StartHosted;
            buttons.AddChild(_start);
        }
        var cancel = Hud.MakeButton("Back");
        cancel.Name = "lobby_cancel";
        cancel.ToggleMode = false;
        cancel.CustomMinimumSize = new Vector2(120, 44);
        Hud.Frame(cancel, Hud.PlainColour);
        cancel.Pressed += Cancel;
        buttons.AddChild(cancel);
    }

    public override void _Process(double delta)
    {
        if (_done) return;
        _say.Editable = _host != null || _join != null;
        if (_host != null)
        {
            Hear(_host);
            var joined = _host.Joined;
            _start!.Disabled = joined.Count == 0;
            if (AutoStart > 0 && joined.Count >= AutoStart)
            {
                StartHosted();
                return;
            }
            var lines = new List<string>();
            var rivals = RivalPlayers();
            lines.Add($"Player {_setup.Player} ({Faction(_setup.Player)}): you");
            for (int k = 0; k < rivals.Count; k++)
            {
                string who = k < joined.Count ? joined[k].Name : _setup.Computer ? $"computer ({_setup.LevelOf(rivals[k]).ToString().ToLowerInvariant()})" : "nobody";
                lines.Add($"Player {rivals[k]} ({Faction(rivals[k])}): {who}");
            }
            var watchers = _host.Watchers;
            if (watchers.Count > 0) lines.Add($"Watching: {string.Join(", ", watchers.Select(w => w.Name))}");
            _sides.Text = string.Join("\n", lines);
        }
        else if (_connecting != null)
        {
            if (!_connecting.IsCompleted) return;
            if (_connecting.IsFaulted)
            {
                var e = _connecting.Exception?.GetBaseException();
                _status.Text = e is System.IO.IOException or SocketException ? e.Message : $"Could not join {_address}: {e?.Message}";
                _connecting = null;
                return;
            }
            _join = _connecting.Result;
            _connecting = null;
        }
        else if (_join != null)
        {
            var setup = _join.TryStart();
            if (setup != null)
            {
                _done = true;
                // A spectator (issue #409) sees the match from the host's side.
                int player = _join.Watching || _join.Peer >= setup.Peers ? setup.Controls[0][0]
                    : setup.Controls[_join.Peer].Length > 0 ? setup.Controls[_join.Peer][0] : 0;
                var h = setup.Header;
                if (setup.Map != null) KeepMap(h.MapName!, setup.Map);
                var mine = new MatchSetup(h.Seed, player, Computer: false, h.Fog, DayNight: h.DayNight, Dominion: h.Dominion, Awakening: h.Awakening,
                    Size: h.SizeX, Automation: _setup.Automation, Players: h.Players, Map: h.MapName, Landfall: h.Landfall, WorldEvents: h.WorldEvents);
                Started?.Invoke(setup, _join, mine);
                return;
            }
            Hear(_join);
            _status.Text = _join.Problem != null ? $"Could not play the host's match: {_join.Problem}"
                : _join.Lost ? "The host closed the match."
                : _join.Watching ? $"Watching {_address}. Waiting for the host to start the match…"
                : $"Joined {_address}. Waiting for the host to start the match…";
        }
    }

    /// <summary>
    /// Keeps the handmade map the host sent (issue #429) in this PC's maps folder, so its replay can be watched and the
    /// map played again. A map of that name already there is the same one, or this PC's own, which is left as it is.
    /// </summary>
    private static void KeepMap(string name, Rts.Sim.World.RegionMap map)
    {
        var mine = Maps.Load(name, out _);
        if (mine != null)
        {
            if (mine.ComputeHash() != map.ComputeHash())
                GD.Print($"Playing on the host's map {name}; your own map of that name is kept, so this match's replay needs the host's");
            return;
        }
        if (Maps.Save(map, name) is { } problem) GD.PrintErr($"Could not keep the host's map {name}: {problem}");
        else GD.Print($"Kept the host's map {name} in the maps folder");
    }

    /// <summary>Sends a line of talk to everyone in the lobby.</summary>
    private void Say(string text)
    {
        INetLink? link = _host != null ? _host : _join;
        var message = NetChat.Format(Main.NetName, text);
        _say.Text = "";
        if (link == null || message == null || !NetChat.TryRead(link.Peer, message, out var line)) return;
        link.Send(message);
        Show($"You: {line.Text}");
    }

    /// <summary>Takes in the talk that came in (before the match starts, nothing else comes).</summary>
    private void Hear(INetLink link)
    {
        while (link.TryReceive(out var e))
            if (e.Message != null && NetChat.TryRead(e.From, e.Message, out var line))
                Show($"{line.Name}: {line.Text}");
    }

    private void Show(string text)
    {
        _talk.Add(text);
        if (_talk.Count > TalkShown) _talk.RemoveAt(0);
        _chat.Text = string.Join("\n", _talk);
        _chat.Visible = true;
    }

    /// <summary>For scripted tests: the lines of talk shown.</summary>
    public int TalkCount => _talk.Count;

    /// <summary>The players the rivals play: every start but the host's, in order.</summary>
    private List<int> RivalPlayers() => Enumerable.Range(0, _setup.Players).Where(p => p != _setup.Player).ToList();

    private string Faction(int p)
    {
        var f = _setup.Factions is { } chosen && p < chosen.Count && chosen[p] is { } id && _content.TryGetFaction(id, out var picked)
            ? picked : _content.Factions[p % _content.Factions.Count];
        return f.Name;
    }

    private void StartHosted()
    {
        if (_host == null || _done) return;
        int clients = _host.Joined.Count;
        if (clients == 0) return;
        var rivals = RivalPlayers();
        var controls = new int[clients + 1][];
        for (int k = 1; k <= clients; k++) controls[k] = new[] { rivals[k - 1] };
        controls[0] = new[] { _setup.Player }.Concat(rivals.Skip(clients)).ToArray();
        int size = _setup.Size > 0 ? _setup.Size : Rts.Sim.World.RegionGenerator.DefaultSize;
        CommandLog header;
        Rts.Sim.World.RegionMap? map = null;
        if (_setup.Map != null)
        {
            // A handmade map (issue #429): loaded fresh from the maps folder and sent to everyone with the start.
            map = Maps.Load(_setup.Map, out var problem);
            if (map == null)
            {
                _status.Text = $"Could not load the map {_setup.Map}: {problem}";
                return;
            }
            var w = map.World;
            header = CommandLog.UsualStart(_setup.Seed, w.SizeX, w.SizeY, w.SizeZ, _content, _setup.Fog, _setup.DayNight,
                treeScale: w.TreeScale, dominion: _setup.Dominion, awakening: _setup.Awakening, factions: _setup.Factions,
                players: map.Starts.Count, mapName: _setup.Map, mapHash: map.ComputeHash(), landfall: _setup.Landfall, worldEvents: _setup.WorldEvents);
            size = w.SizeX;
        }
        else header = CommandLog.UsualStart(_setup.Seed, size, _worldY, size, _content, _setup.Fog, _setup.DayNight,
            dominion: _setup.Dominion, awakening: _setup.Awakening, factions: _setup.Factions, players: _setup.Players, landfall: _setup.Landfall, worldEvents: _setup.WorldEvents);
        var setup = new NetSetup(header, controls, map: map);
        try { _host.Start(setup); }
        catch (ArgumentException)
        {
            _status.Text = "Someone joined or left just then: press Start match again.";
            return;
        }
        _done = true;
        Started?.Invoke(setup, _host, _setup with { Size = size, TestMode = false });
    }

    private void Cancel()
    {
        _done = true;
        _host?.Dispose();
        _join?.Dispose();
        if (_connecting != null) _connecting.ContinueWith(t => { if (t.IsCompletedSuccessfully) t.Result.Dispose(); });
        Cancelled?.Invoke();
    }

    /// <summary>This PC's IPv4 addresses others can reach it on (the local network's, not 127.0.0.1).</summary>
    private static List<string> Addresses()
    {
        var list = new List<string>();
        try
        {
            foreach (var a in Dns.GetHostAddresses(Dns.GetHostName()))
                if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) list.Add(a.ToString());
        }
        catch (SocketException) { }
        if (list.Count == 0) list.Add("127.0.0.1");
        return list;
    }
}
