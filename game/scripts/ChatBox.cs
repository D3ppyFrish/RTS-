using System.Collections.Generic;
using Godot;
using Rts.Sim.Net;

namespace Rts.Game;

/// <summary>
/// Talking in a networked match (issue #396): Enter opens a chat line at the bottom left, Enter sends it to everyone,
/// Esc closes it. Messages show over the map, each sender's name in their player's colour, and fade after
/// <see cref="ShowSeconds"/>; while the line is open the last <see cref="MaxShown"/> show. Named chat_input and
/// chat_log for scripted input.
/// </summary>
public partial class ChatBox : CanvasLayer
{
    /// <summary>Seconds a message stays over the map before it fades.</summary>
    public const double ShowSeconds = 20;

    /// <summary>The most messages shown at once.</summary>
    public const int MaxShown = 8;

    private LockstepSession _session = null!;
    private string _name = "";
    private VBoxContainer _log = null!;
    private PanelContainer _back = null!;

    // Right of the build panel, above the selection panel.
    private const float Left = 360, Width = 560;
    private LineEdit _input = null!;
    private readonly List<(Label Label, double Age)> _lines = new();
    private int _read;

    /// <summary>Messages shown so far, for scripted checks.</summary>
    public int Count => _session.Chat.Count;

    public bool Open => _input.Visible;

    public void Init(LockstepSession session, string name)
    {
        _session = session;
        _name = name;
        Layer = 5;
        var column = new VBoxContainer { Name = "chat", Theme = UiStyle.Theme };
        column.AddThemeConstantOverride("separation", 4);
        column.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        column.GrowVertical = Control.GrowDirection.Begin;
        column.OffsetLeft = Left;
        column.OffsetRight = Left + Width;
        column.OffsetBottom = -230;
        column.OffsetTop = -230;
        column.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(column);
        // A dim backing behind the messages, so they read over bright ground.
        _back = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _back.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.55f, 6));
        column.AddChild(_back);
        _log = new VBoxContainer { Name = "chat_log", MouseFilter = Control.MouseFilterEnum.Ignore };
        _log.AddThemeConstantOverride("separation", 2);
        _back.AddChild(_log);
        _input = new LineEdit
        {
            Name = "chat_input",
            PlaceholderText = "Say to everyone (Enter sends, Esc closes)",
            MaxLength = NetChat.MaxLength,
            Visible = false,
            CustomMinimumSize = new Vector2(Width, 34),
        };
        _input.AddThemeFontSizeOverride("font_size", 16);
        _input.TextSubmitted += Send;
        _input.GuiInput += e =>
        {
            if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                Close();
                GetViewport().SetInputAsHandled();
            }
        };
        column.AddChild(_input);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_input.Visible || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is not (Key.Enter or Key.KpEnter) || key.CtrlPressed || key.AltPressed) return;
        _input.Visible = true;
        _input.Text = "";
        _input.GrabFocus();
        GetViewport().SetInputAsHandled();
    }

    private void Send(string text)
    {
        _session.Say(_name, text);
        Close();
    }

    private void Close()
    {
        _input.ReleaseFocus();
        _input.Visible = false;
        _input.Text = "";
    }

    public override void _Process(double delta)
    {
        _session.Poll();
        var chat = _session.Chat;
        for (; _read < chat.Count; _read++) Add(chat[_read]);
        for (int i = 0; i < _lines.Count; i++)
        {
            var (label, age) = _lines[i];
            age += delta;
            _lines[i] = (label, age);
            bool recent = _lines.Count - i <= MaxShown;
            label.Visible = recent && (_input.Visible || age < ShowSeconds);
            // The last two seconds fade out.
            label.Modulate = new Color(1, 1, 1, _input.Visible ? 1 : (float)Mathf.Clamp((ShowSeconds - age) / 2, 0, 1));
        }
        bool any = false;
        foreach (var (label, _) in _lines) any |= label.Visible;
        _back.Visible = any;
        while (_lines.Count > 50)
        {
            _lines[0].Label.QueueFree();
            _lines.RemoveAt(0);
        }
    }

    private void Add(ChatLine line)
    {
        var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        label.CustomMinimumSize = new Vector2(Width - 12, 0);
        label.AddThemeFontSizeOverride("font_size", 16);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 6);
        var players = line.Peer >= 0 && line.Peer < _session.Setup.Peers ? _session.Setup.Controls[line.Peer] : System.Array.Empty<int>();
        int player = players.Length > 0 ? players[0] : 0;
        bool watcher = NetSetup.IsWatcher(line.Peer);
        string who = line.Peer == _session.Peer ? "You" : watcher ? $"{line.Name} (watching)" : $"{line.Name} (player {player})";
        label.Text = $"{who}: {line.Text}";
        // The name's colour would need rich text; the whole line takes the player's colour, lightened to read, and a
        // spectator's (issue #409) is grey.
        label.AddThemeColorOverride("font_color", watcher ? new Color(0.78f, 0.78f, 0.78f) : UnitRenderer.TeamColors[player & 7].Lightened(0.45f));
        _log.AddChild(label);
        _lines.Add((label, 0));
    }

    /// <summary>For scripted tests: messages so far, whether the line is open, and who sent the last.</summary>
    public string Describe() =>
        $"chat_lines={_session.Chat.Count} chat_open={(_input.Visible ? 1 : 0)} chat_last_peer={(_session.Chat.Count > 0 ? _session.Chat[^1].Peer : -1)}";
}
