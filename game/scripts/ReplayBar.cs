using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The bar over a replay being watched (see <see cref="Rts.Sim.Replay.ReplayPlayback"/>): what the match was, how far
/// the replay has played and how long the match lasted, and the replay's controls: Restart (from the first tick),
/// Play/Pause, the speeds, Skip 1 min and Leave (back to the start screen). Its buttons are named replay_restart,
/// replay_pause, replay_speed_N, replay_skip and replay_leave for scripted input.
/// </summary>
public partial class ReplayBar : CanvasLayer
{
    /// <summary>How far Skip goes: a minute of match time.</summary>
    public const long SkipTicks = 60 * Simulation.TicksPerSecond;

    public event Action? RestartPressed;
    public event Action? SkipPressed;
    public event Action? LeavePressed;

    private GameClock _clock = null!;
    private Label _time = null!;
    private Label _state = null!;
    private ProgressBar _progress = null!;
    private Button _pause = null!;
    private readonly List<Button> _speeds = new();

    /// <param name="comment">What the match was: the replay file's comment line (who played whom, how it ended).</param>
    public void Init(GameClock clock, string comment)
    {
        _clock = clock;
        Layer = 4;
        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var panel = new PanelContainer { Name = "replay_bar", CustomMinimumSize = new Vector2(720, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, UiStyle.Current.Frame, alpha: 0.92f, margin: 12));
        root.AddChild(panel);
        Hud.Place(panel, Control.LayoutPreset.CenterBottom, 0, -18);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Begin;

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        panel.AddChild(column);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 12);
        column.AddChild(top);
        var title = Hud.MakeLabel("Replay", 18);
        title.ThemeTypeVariation = UiStyle.Heading;
        top.AddChild(title);
        var what = Hud.MakeLabel(comment, 14);
        what.Name = "replay_comment";
        what.VerticalAlignment = VerticalAlignment.Center;
        what.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        what.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        what.CustomMinimumSize = new Vector2(300, 0);
        top.AddChild(what);
        _time = Hud.MakeLabel("", 16);
        _time.Name = "replay_time";
        top.AddChild(_time);

        _progress = new ProgressBar { Name = "replay_progress", MinValue = 0, MaxValue = 1000, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 10) };
        column.AddChild(_progress);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        column.AddChild(buttons);
        buttons.AddChild(Button("replay_restart", "Restart", "Watch the match again from the start", () => RestartPressed?.Invoke()));
        _pause = Button("replay_pause", "Pause", "[Space] Pause or play the replay", () => _clock.TogglePause());
        KeyBindings.Tie(_pause, text: false); // the pause key may be another
        buttons.AddChild(_pause);
        for (int i = 0; i < GameClock.Speeds.Length; i++)
        {
            int index = i;
            var b = Button($"replay_speed_{i}", GameClock.Label(GameClock.Speeds[i]), "Play the replay at this speed", () => _clock.SetSpeed(index, resume: true));
            b.CustomMinimumSize = new Vector2(52, 0);
            buttons.AddChild(b);
            _speeds.Add(b);
        }
        buttons.AddChild(Button("replay_skip", "Skip 1 min", "Jump a minute of the match ahead", () => SkipPressed?.Invoke()));
        _state = Hud.MakeLabel("", 14);
        _state.ThemeTypeVariation = UiStyle.Dim;
        _state.VerticalAlignment = VerticalAlignment.Center;
        _state.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _state.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.AddChild(_state);
        buttons.AddChild(Button("replay_leave", "Leave", "Stop watching and go back to the start screen", () => LeavePressed?.Invoke()));
    }

    /// <summary>Shows where the replay is: <paramref name="tick"/> of <paramref name="end"/>, and whether it is skipping ahead.</summary>
    public void Refresh(long tick, long end, int permille, bool skipping)
    {
        _time.Text = $"{Clock(tick)} / {Clock(end)}";
        _progress.Value = permille;
        bool atEnd = tick >= end;
        _pause.Text = _clock.Paused ? "Play" : "Pause";
        _pause.Disabled = atEnd;
        for (int i = 0; i < _speeds.Count; i++) _speeds[i].SetPressedNoSignal(!_clock.Paused && i == _clock.SpeedIndex);
        _state.Text = skipping ? "Skipping ahead…" : atEnd ? "The end of the match" : _clock.Paused ? "Paused" : "";
    }

    private static string Clock(long ticks)
    {
        long seconds = Math.Max(0, ticks) / Simulation.TicksPerSecond;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    private static Button Button(string name, string text, string tooltip, Action pressed)
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = name.StartsWith("replay_speed_", StringComparison.Ordinal);
        b.TooltipText = tooltip;
        b.AddThemeFontSizeOverride("font_size", 15);
        Hud.Frame(b, name == "replay_leave" ? Hud.PlainColour : Hud.AccentColour);
        b.Pressed += pressed;
        return b;
    }
}
