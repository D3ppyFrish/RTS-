using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The highlights reel (see "Highlights" in docs/playing.md): the best moments of the match just played
/// (<see cref="HighlightRecorder.Reel"/>) shown from its replay, one clip after another. Between clips a title card
/// (the moment's number, what it was and when) covers the screen while the replay skips ahead to the next one; each clip
/// plays at the match's own pace, slowing at its height, with the camera low and circling the moment, pushing in, and
/// the battle music held up (<see cref="Sound.Sounds.MusicFloor"/>). Space, Enter or a click skips to the next clip,
/// Esc or Skip ends it; at the end it offers to watch it again, the full replay or the start screen. It only drives
/// the camera, the clock and what is shown: the replay plays the match exactly as it went. Its buttons are named
/// reel_next, reel_skip, reel_again, reel_full and reel_leave for scripted input.
/// </summary>
public partial class HighlightReel : CanvasLayer
{
    /// <summary>Real seconds a title card shows at least, and its fades.</summary>
    public const float CardSeconds = 1.8f, CardFade = 0.45f;
    /// <summary>How fast the match plays at a clip's height (from half a second before it to a second and a half after).</summary>
    public const double SlowAtPeak = 0.4;

    public event Action? AgainPressed;
    public event Action? FullPressed;
    public event Action? LeavePressed;

    /// <summary>The clip shown now (or being skipped to), from 0; the reel's length once over.</summary>
    public int Index { get; private set; }
    /// <summary>Showing a title card (and skipping to its clip) rather than a clip.</summary>
    public bool OnCard { get; private set; } = true;
    public bool Done { get; private set; }
    public int Shown { get; private set; }
    public int Skipped { get; private set; }
    public IReadOnlyList<Highlight> Reel => _reel;

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private GameClock _clock = null!;
    private Sound.Sounds _sounds = null!;
    private Action<long> _skipTo = null!;
    private ActionDirector _director = null!;
    private List<Highlight> _reel = new();
    private string _war = "";

    private float _cardTime, _lookIn;
    private Vector3 _focus, _goal;
    private float _yaw, _pitch, _dist, _turn = 1f;

    private ColorRect _top = null!, _bottom = null!, _cover = null!;
    private Control _card = null!, _lower = null!, _endBox = null!;
    private Label _cardNumber = null!, _cardWhat = null!, _cardWhen = null!, _cardHead = null!, _what = null!, _tag = null!;
    private ProgressBar _skipBar = null!;
    private Button _next = null!, _skip = null!;
    private long _skipFrom;

    public void Init(Simulation sim, CameraRig rig, GameClock clock, Sound.Sounds sounds, IReadOnlyList<Highlight> reel, string war, Action<long> skipTo)
    {
        _sim = sim;
        _rig = rig;
        _clock = clock;
        _sounds = sounds;
        _reel = new List<Highlight>(reel);
        _war = war;
        _skipTo = skipTo;
        _director = new ActionDirector(sim);
        Layer = 6;
        Build();
        _clock.SetSpeed(1, resume: true); // the match's own pace: 1x
        _clock.SlowMotion = 1;
        BeginCard(0);
        GD.Print($"Highlights: {_reel.Count} moments of {war}: {string.Join("; ", _reel.ConvertAll(h => $"{h.Kind} at {WarStory.Clock(h.Peak)} \"{h.Caption}\""))}");
    }

    private void Build()
    {
        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _cover = new ColorRect { Color = new Color(0.02f, 0.02f, 0.03f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _cover.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_cover);
        _top = Bar(root, top: true);
        _bottom = Bar(root, top: false);

        // The title card: the reel's name on the first, the moment's number, what it was and when.
        _card = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        _card.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _card.AddThemeConstantOverride("separation", 10);
        root.AddChild(_card);
        _cardHead = Centered(_card, "", 22, heading: true);
        _cardHead.Name = "reel_head";
        _cardHead.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        _cardNumber = Centered(_card, "", 30, heading: true);
        _cardNumber.ThemeTypeVariation = UiStyle.Dim;
        _cardWhat = Centered(_card, "", 54, heading: true);
        _cardWhat.Name = "reel_card";
        _cardWhen = Centered(_card, "", 20, heading: false);
        _cardWhen.ThemeTypeVariation = UiStyle.Dim;
        var barRow = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _card.AddChild(barRow);
        _skipBar = new ProgressBar { Name = "reel_progress", MinValue = 0, MaxValue = 1000, ShowPercentage = false, CustomMinimumSize = new Vector2(260, 4) };
        _skipBar.MouseFilter = Control.MouseFilterEnum.Ignore;
        barRow.AddChild(_skipBar);

        // The lower third in a clip: what it is, like a film's caption.
        _lower = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _lower.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _lower.GrowVertical = Control.GrowDirection.Begin;
        _lower.OffsetLeft = 60;
        _lower.OffsetBottom = -24;
        _lower.AddThemeConstantOverride("separation", 0);
        root.AddChild(_lower);
        _tag = Hud.MakeLabel("", 16);
        _tag.ThemeTypeVariation = UiStyle.Heading;
        _tag.AddThemeColorOverride("font_color", new Color(1f, 0.78f, 0.32f));
        Outline(_tag);
        _lower.AddChild(_tag);
        _what = Hud.MakeLabel("", 32);
        _what.Name = "reel_caption";
        _what.ThemeTypeVariation = UiStyle.Heading;
        Outline(_what);
        _lower.AddChild(_what);

        // Next and Skip, small at the top right; the choices at the end in the middle.
        var buttons = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        buttons.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        buttons.GrowHorizontal = Control.GrowDirection.Begin;
        buttons.OffsetRight = -24;
        buttons.OffsetTop = 18;
        buttons.AddThemeConstantOverride("separation", 8);
        root.AddChild(buttons);
        _next = Button("reel_next", "Next ▸", "[Space] The next moment", Next);
        _skip = Button("reel_skip", "Skip highlights", "[Esc] Stop the highlights", () => Finish(skipped: true));
        buttons.AddChild(_next);
        buttons.AddChild(_skip);

        _endBox = new VBoxContainer { Visible = false, Alignment = BoxContainer.AlignmentMode.Center };
        _endBox.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _endBox.AddThemeConstantOverride("separation", 16);
        root.AddChild(_endBox);
        var endTitle = Centered(_endBox, "", 46, heading: true);
        endTitle.Name = "reel_end_title";
        endTitle.Text = _war;
        endTitle.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 14);
        _endBox.AddChild(row);
        row.AddChild(Button("reel_again", "Watch again", "The highlights again from the first", () => AgainPressed?.Invoke(), big: true));
        row.AddChild(Button("reel_full", "Full replay", "The whole match from its start", () => FullPressed?.Invoke(), big: true));
        row.AddChild(Button("reel_leave", "Start screen", "Back to the start screen", () => LeavePressed?.Invoke(), big: true));
    }

    private static void Outline(Label l)
    {
        l.AddThemeConstantOverride("outline_size", 7);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
    }

    private static Label Centered(Control parent, string text, int size, bool heading)
    {
        var l = Hud.MakeLabel(text, size);
        if (heading) l.ThemeTypeVariation = UiStyle.Heading;
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.MouseFilter = Control.MouseFilterEnum.Ignore;
        parent.AddChild(l);
        return l;
    }

    private static ColorRect Bar(Control root, bool top)
    {
        var bar = new ColorRect { Color = new Color(0.01f, 0.01f, 0.015f, 1f), MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.SetAnchorsPreset(top ? Control.LayoutPreset.TopWide : Control.LayoutPreset.BottomWide);
        bar.GrowVertical = top ? Control.GrowDirection.End : Control.GrowDirection.Begin;
        root.AddChild(bar);
        return bar;
    }

    private static Button Button(string name, string text, string tooltip, Action pressed, bool big = false)
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        b.TooltipText = tooltip;
        b.FocusMode = Control.FocusModeEnum.None;
        b.AddThemeFontSizeOverride("font_size", big ? 18 : 14);
        if (big) b.CustomMinimumSize = new Vector2(170, 44);
        Hud.Frame(b, big && name == "reel_again" ? Hud.AccentColour : Hud.PlainColour);
        b.Pressed += pressed;
        return b;
    }

    /// <summary>The words for a kind of moment, over its caption.</summary>
    public static string Tag(HighlightKind kind) => kind switch
    {
        HighlightKind.BossSlain => "BOSS SLAIN",
        HighlightKind.HallFalls => "A TOWN FALLS",
        HighlightKind.WallsDown => "THE WALLS COME DOWN",
        HighlightKind.LastStand => "LAST STAND",
        HighlightKind.GrandSpell => "GRAND SPELL",
        HighlightKind.Boss => "BOSS FIGHT",
        HighlightKind.Duel => "HERO DUEL",
        HighlightKind.Power => "FACTION POWER",
        HighlightKind.Snatch => "SNATCHED",
        HighlightKind.Charge => "CAVALRY CHARGE",
        HighlightKind.Siege => "SIEGE",
        _ => "BATTLE",
    };

    private void BeginCard(int index)
    {
        Index = index;
        if (index >= _reel.Count)
        {
            Finish(skipped: false);
            return;
        }
        OnCard = true;
        _cardTime = 0;
        var h = _reel[index];
        _cardHead.Text = index == 0 ? $"Highlights of {_war}" : "";
        _cardNumber.Text = $"{index + 1} / {_reel.Count}";
        _cardWhat.Text = h.Caption;
        _cardWhen.Text = $"{Tag(h.Kind).ToLowerInvariant()} · {WarStory.Clock(h.Peak)}";
        _skipFrom = _sim.Tick;
        _skipTo(h.ClipStart);
        // While the card shows, the music waits on edge for what comes.
        _sounds.MusicFloor = 0.4f;
        _clock.SlowMotion = 1;
    }

    private void BeginClip()
    {
        OnCard = false;
        Shown++;
        var h = _reel[Index];
        _tag.Text = Tag(h.Kind);
        _what.Text = h.Caption;
        _goal = _focus = FocusOf(h.X, h.Y, h.Z);
        // Each clip from a new side, low for a blow or a duel, higher over a great battle.
        _turn = Index % 2 == 0 ? 1f : -1f;
        _yaw = 35f + Index * 115f;
        (_pitch, _dist) = Framing(h);
        _dist *= 1.2f;
        _lookIn = 0;
        _rig.Drive(_focus, _yaw, _pitch, _dist);
        _sounds.MusicFloor = h.Kind >= HighlightKind.Boss || h.Score >= 90 ? 1f : 0.8f;
    }

    private static (float Pitch, float Dist) Framing(Highlight h)
    {
        float span = h.Span * ChunkMesher.BlockSize;
        float pitch = h.Kind switch
        {
            HighlightKind.Duel or HighlightKind.BossSlain or HighlightKind.Boss => 22f,
            HighlightKind.Charge => 20f,
            HighlightKind.WallsDown or HighlightKind.HallFalls or HighlightKind.LastStand => 30f,
            HighlightKind.Power or HighlightKind.GrandSpell => 46f,
            HighlightKind.Snatch => 18f,
            _ => 32f,
        };
        float k = h.Kind is HighlightKind.Duel or HighlightKind.Boss or HighlightKind.BossSlain ? 1.2f : 1.5f;
        return (pitch, Mathf.Clamp(span * k + 8f, 16f, 70f));
    }

    private static Vector3 FocusOf(int x, int y, int z) => new Vector3(x + 0.5f, Mathf.Max(0, y), z + 0.5f) * ChunkMesher.BlockSize;

    /// <summary>On to the next moment: from a clip, its card; from a card, nothing (it shows its clip once there).</summary>
    public void Next()
    {
        if (Done || OnCard) return;
        Skipped++;
        BeginCard(Index + 1);
    }

    /// <summary>Ends the reel (played out, or skipped): the clock pauses and the choices show.</summary>
    public void Finish(bool skipped)
    {
        if (Done) return;
        Done = true;
        OnCard = false;
        if (skipped) Skipped++;
        _sounds.MusicFloor = 0;
        _clock.SlowMotion = 1;
        _clock.Pause();
        _skipTo(_sim.Tick); // stop any skip under way
        _next.Visible = _skip.Visible = false;
        _card.Visible = false;
        _lower.Visible = false;
        _endBox.Visible = true;
        GD.Print($"Highlights {(skipped ? "skipped" : "played")}: {Shown} of {_reel.Count} shown");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Done) return;
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Escape) Finish(skipped: true);
            else if (key.Keycode is Key.Space or Key.Enter or Key.Right) Next();
            else return;
            GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Next();
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.1);
        var size = GetViewport().GetVisibleRect().Size;
        float bars = size.Y * 0.1f;
        _top.OffsetBottom = bars;
        _bottom.OffsetTop = -bars;
        if (Done)
        {
            _cover.Color = new Color(_cover.Color, Mathf.MoveToward(_cover.Color.A, 0.7f, dt * 2f));
            return;
        }

        if (OnCard)
        {
            _cardTime += dt;
            var h = _reel[Index];
            long span = Math.Max(1, h.ClipStart - _skipFrom);
            _skipBar.Value = Math.Clamp((_sim.Tick - _skipFrom) * 1000 / span, 0, 1000);
            float into = Math.Clamp(_cardTime / CardFade, 0f, 1f);
            _cover.Color = new Color(_cover.Color, Math.Max(_cover.Color.A, into));
            _card.Modulate = new Color(1, 1, 1, into);
            _lower.Modulate = new Color(1, 1, 1, 0);
            if (_cardTime >= CardSeconds && _sim.Tick >= h.ClipStart) BeginClip();
            return;
        }

        var clip = _reel[Index];
        // The card fades away over the clip's first moments, the caption comes up and goes again before the end.
        _cover.Color = new Color(_cover.Color, Mathf.MoveToward(_cover.Color.A, 0f, dt / CardFade));
        _card.Modulate = new Color(1, 1, 1, _cover.Color.A);
        float left = (clip.ClipEnd - _sim.Tick) / (float)Simulation.TicksPerSecond;
        float since = (_sim.Tick - clip.ClipStart) / (float)Simulation.TicksPerSecond;
        _lower.Modulate = new Color(1, 1, 1, Math.Clamp((since - 0.6f) / 0.6f, 0f, 1f) * Math.Clamp((left - 0.3f) / 0.8f, 0f, 1f));
        // Slow at its height.
        long toPeak = clip.Peak - _sim.Tick;
        _clock.SlowMotion = toPeak <= Simulation.TicksPerSecond / 2 && toPeak >= -3 * Simulation.TicksPerSecond / 2 ? SlowAtPeak : 1;

        // Follow the moment where it went (a fight moves), unless it is a blow at a place: then hold on that place.
        _lookIn -= dt;
        if (_lookIn <= 0 && clip.Kind is not (HighlightKind.BossSlain or HighlightKind.WallsDown or HighlightKind.HallFalls))
        {
            _lookIn = 0.5f;
            foreach (var s in _director.Find())
                if (Math.Abs(s.X - clip.X) <= HighlightRecorder.Reach * 2 && Math.Abs(s.Z - clip.Z) <= HighlightRecorder.Reach * 2)
                {
                    var to = FocusOf(s.X, s.Y, s.Z);
                    // Not too far from where it was at its height.
                    _goal = FocusOf(clip.X, clip.Y, clip.Z).Lerp(to, 0.6f);
                    break;
                }
        }
        _focus = _focus.Lerp(_goal, 1f - Mathf.Exp(-1.2f * dt));
        var (pitch, dist) = Framing(clip);
        _dist = Mathf.Lerp(_dist, dist * 0.85f, 1f - Mathf.Exp(-0.25f * dt));
        _pitch = Mathf.Lerp(_pitch, pitch, 1f - Mathf.Exp(-0.5f * dt));
        _yaw += _turn * (_clock.SlowMotion < 1 ? 3f : 7f) * dt;
        _rig.Drive(_focus, _yaw, _pitch, _dist);

        if (_sim.Tick >= clip.ClipEnd) BeginCard(Index + 1);
    }

    /// <summary>For scripted checks (<c>print</c>).</summary>
    public string Describe() =>
        $"reel={(Done ? "done" : OnCard ? "card" : "clip")} reel_index={Index} reel_count={_reel.Count} reel_shown={Shown} reel_skipped={Skipped} " +
        $"reel_kind={(Index < _reel.Count ? _reel[Index].Kind.ToString() : "none")} reel_slow={(_clock.SlowMotion < 1 ? 1 : 0)} music_floor={_sounds.MusicFloor:F1}";
}
