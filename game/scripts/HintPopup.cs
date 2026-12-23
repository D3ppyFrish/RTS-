using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Tutorial;

namespace Rts.Game;

/// <summary>
/// First-time hints (see <see cref="Hints"/> in the core): the first time a system becomes useful (an army formed, a
/// second town, a hero ready to pick a skill, a boss winding up...), a small card says what it does and how to use it,
/// next to the control it is about with a line and a ring pointing at it. It never covers the middle of the screen: a
/// hint about the HUD sits beside its control, one about the world (a boss, flying raiders, the warlord) under the top
/// bar, and only its buttons take the mouse: clicks and drags anywhere else on it go through to the world. Got it dismisses it, Guide opens its page in the Encyclopedia, Turn off stops every hint (also the Options
/// panel's First-time hints). It goes by itself after <see cref="ShowSeconds"/>. Each hint shows once, ever: it is
/// marked seen as it shows (kept in the options, <see cref="GameSettings.SeeHint"/>), and at most one shows at a time,
/// <see cref="GapSeconds"/> apart. Nothing here touches the match. Named hint_card, hint_title, hint_text, hint_ok,
/// hint_guide and hint_off for scripted input.
/// </summary>
public partial class HintPopup : CanvasLayer
{
    /// <summary>How long a hint stays up if not dismissed, in seconds.</summary>
    public const float ShowSeconds = 25f;
    /// <summary>The least time between one hint going and the next showing, in seconds.</summary>
    public const float GapSeconds = 12f;
    /// <summary>How often the match is looked at for a hint that is due, in seconds.</summary>
    private const float LookEvery = 0.5f;
    private const float Width = 340f;
    private const float Gap = 18f;

    private static HintPopup? _current;

    private Simulation _sim = null!;
    private int _player;
    private Hud _hud = null!;

    private PanelContainer _card = null!;
    private TextureRect _icon = null!;
    private Label _title = null!, _text = null!, _where = null!;
    private Pointer _pointer = null!;

    private HintDef? _showing;
    private string _target = "";
    private float _left, _look, _wait;
    private int _shown;
    private readonly Dictionary<string, Control?> _controls = new();

    /// <summary>The hint showing now, or null.</summary>
    public static string? Showing => _current?._showing?.Id;

    public void Init(Simulation sim, int player, Hud hud)
    {
        _sim = sim;
        _player = player;
        _hud = hud;
        _current = this;
        Layer = 6; // over the HUD and the tutorial's panel, under the big panels (the Encyclopedia, Options)
        TreeExiting += () =>
        {
            if (_current == this) _current = null;
        };

        _pointer = new Pointer { Name = "hint_pointer", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _pointer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_pointer);

        // The card lets clicks and drags through to the world: only its buttons take the mouse.
        _card = new PanelContainer { Name = "hint_card", Visible = false, Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        _card.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, new Color(0.95f, 0.78f, 0.36f), alpha: 0.96f, margin: 12));
        _card.CustomMinimumSize = new Vector2(Width, 0);
        AddChild(_card);
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 6);
        _card.AddChild(column);

        var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        top.AddThemeConstantOverride("separation", 8);
        column.AddChild(top);
        _icon = new TextureRect
        {
            CustomMinimumSize = new Vector2(26, 26),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        top.AddChild(_icon);
        _title = Hud.MakeLabel("", 18);
        _title.Name = "hint_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(_title);
        var close = Hud.MakeButton("x");
        close.Name = "hint_close";
        close.ToggleMode = false;
        close.TooltipText = "Dismiss this hint";
        close.Pressed += Dismiss;
        top.AddChild(close);

        _text = Hud.MakeLabel("", 15);
        _text.Name = "hint_text";
        _text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text.CustomMinimumSize = new Vector2(Width - 24, 0);
        column.AddChild(_text);
        _where = Hud.MakeLabel("", 13);
        _where.ThemeTypeVariation = UiStyle.Dim;
        _where.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _where.CustomMinimumSize = new Vector2(Width - 24, 0);
        column.AddChild(_where);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        column.AddChild(row);
        var off = Hud.MakeButton("Turn off hints");
        off.Name = "hint_off";
        off.ToggleMode = false;
        off.AddThemeFontSizeOverride("font_size", 13);
        off.TooltipText = "No more first-time hints (turn them back on in Options). The Encyclopedia's Guide tab keeps them all.";
        off.Pressed += () =>
        {
            GameSettings.SetHints(false);
            Hide();
        };
        row.AddChild(off);
        row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        var guide = Hud.MakeButton("Guide");
        guide.Name = "hint_guide";
        guide.ToggleMode = false;
        guide.TooltipText = "Read more about it in the Encyclopedia's Guide [F1]";
        Hud.Frame(guide, Hud.PlainColour);
        guide.Pressed += OpenGuide;
        row.AddChild(guide);
        var ok = Hud.MakeButton("Got it");
        ok.Name = "hint_ok";
        ok.ToggleMode = false;
        ok.CustomMinimumSize = new Vector2(90, 0);
        Hud.Frame(ok, Hud.AccentColour);
        ok.Pressed += Dismiss;
        row.AddChild(ok);

        GameSettings.Changed += OnSettings;
        TreeExiting += () => GameSettings.Changed -= OnSettings;
    }

    private void OnSettings()
    {
        if (!GameSettings.Hints && _showing != null) Hide();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_showing != null)
        {
            _left -= dt;
            if (_left <= 0f) Hide();
            else Place();
            return;
        }
        _wait -= dt;
        _look -= dt;
        if (_look > 0f || _wait > 0f) return;
        _look = LookEvery;
        if (!GameSettings.Hints || Busy()) return;
        foreach (var h in Hints.All)
        {
            if (GameSettings.HintSeen(h.Id) || !Hints.Due(_sim, _player, h, out var control)) continue;
            if (h.NeedsControl && OnScreen(control) == null) continue;
            Show(h, control);
            return;
        }
    }

    /// <summary>A big panel is open over the game: no hint now.</summary>
    private static bool Busy() => OptionsPanel.IsOpen || EncyclopediaPanel.IsOpen;

    /// <summary>Shows a hint now whatever the match says (scripted input's <c>hint ID</c>), unless it is unknown.</summary>
    public static bool ShowNow(string id)
    {
        if (_current == null || Hints.Find(id) is not { } h) return false;
        Hints.Due(_current._sim, _current._player, h, out var control);
        _current.Show(h, control);
        return true;
    }

    private void Show(HintDef h, string control)
    {
        _showing = h;
        _target = control;
        _left = ShowSeconds;
        _shown++;
        GameSettings.SeeHint(h.Id);
        _title.Text = h.Title;
        _text.Text = h.Text;
        _where.Text = "Where: " + h.Where;
        _icon.Texture = UiIcons.Get(h.Icon);
        _card.Size = new Vector2(Width, 0);
        _card.Visible = true;
        Place();
    }

    private void Dismiss() => Hide();

    private new void Hide()
    {
        _showing = null;
        _card.Visible = false;
        _pointer.Visible = false;
        _wait = GapSeconds;
    }

    private void OpenGuide()
    {
        var id = _showing?.Id;
        Hide();
        if (EncyclopediaPanel.IsOpen) EncyclopediaPanel.Toggle(_hud, _sim.Content, null);
        EncyclopediaPanel.Toggle(_hud, _sim.Content, _sim.Economy.Faction(_player), CodexSection.Guide, id);
    }

    /// <summary>The HUD control of that name if it is on screen now, or null.</summary>
    private Control? OnScreen(string name)
    {
        if (name.Length == 0) return null;
        if (!_controls.TryGetValue(name, out var c) || c != null && !IsInstanceValid(c))
            _controls[name] = c = _hud.FindChild(name, recursive: true, owned: false) as Control;
        if (c == null)
        {
            _controls.Remove(name); // made later (the train buttons): look again next time
            return null;
        }
        if (!c.IsVisibleInTree()) return null;
        var r = c.GetGlobalRect();
        var screen = GetViewport().GetVisibleRect();
        return r.Size.X > 1 && r.Size.Y > 1 && screen.Intersects(r) ? c : null;
    }

    /// <summary>
    /// Puts the card beside the panel its control is on (right of a panel on the left of the screen, left of one on the
    /// right), level with the control and kept inside the window; a hint with no control on screen sits under the top
    /// bar, centred.
    /// </summary>
    private void Place()
    {
        var screen = GetViewport().GetVisibleRect().Size;
        var size = _card.GetCombinedMinimumSize();
        size.X = Mathf.Max(size.X, Width);
        _card.Size = size;
        var target = OnScreen(_target);
        Vector2 at;
        if (target == null)
        {
            at = new Vector2((screen.X - size.X) / 2f, Mathf.Min(120f, screen.Y * 0.14f));
            _pointer.Visible = false;
        }
        else
        {
            var r = target.GetGlobalRect();
            var mid = r.GetCenter();
            // Beside the panel the control is on, so the card covers none of the panel's other buttons.
            var area = PanelOf(target, screen) ?? r;
            bool roomRight = area.End.X + Gap + size.X <= screen.X - 8f, roomLeft = area.Position.X - Gap - size.X >= 8f;
            if (area.GetCenter().X < screen.X / 2f && roomRight)
                at = new Vector2(area.End.X + Gap, mid.Y - size.Y / 2f);
            else if (roomLeft)
                at = new Vector2(area.Position.X - size.X - Gap, mid.Y - size.Y / 2f);
            else if (roomRight)
                at = new Vector2(area.End.X + Gap, mid.Y - size.Y / 2f);
            else // a panel as wide as the window: above it
                at = new Vector2(mid.X - size.X / 2f, area.Position.Y - size.Y - Gap);
            at.X = Mathf.Clamp(at.X, 8f, Mathf.Max(8f, screen.X - size.X - 8f));
            at.Y = Mathf.Clamp(at.Y, 8f, Mathf.Max(8f, screen.Y - size.Y - 8f));
            // Kept off the control itself: if clamping pushed it over, put it on the other side.
            if (new Rect2(at, size).Intersects(r.Grow(4)))
            {
                at.Y = r.Position.Y - size.Y - Gap;
                if (at.Y < 8f) at.Y = r.End.Y + Gap;
            }
            _pointer.Visible = true;
            _pointer.Set(new Rect2(at, size), r);
        }
        _card.Position = at;
    }

    /// <summary>The panel the control sits on (its nearest framed container smaller than half the window), or null.</summary>
    private static Rect2? PanelOf(Control c, Vector2 screen)
    {
        for (var n = c.GetParent(); n is Control p; n = p.GetParent())
            if (p is PanelContainer && p.IsVisibleInTree())
            {
                var r = p.GetGlobalRect();
                if (r.Size.X < screen.X * 0.5f && r.Size.Y < screen.Y * 0.9f) return r;
            }
        return null;
    }

    /// <summary>What it shows, for scripted checks.</summary>
    public static string Describe()
    {
        if (_current is not { } p) return "hint=none hints_shown=0";
        string target = p._showing != null && p.OnScreen(p._target) != null ? p._target : "none";
        string over = "0";
        if (p._showing != null && p.OnScreen(p._target) is { } c)
            over = new Rect2(p._card.Position, p._card.Size).Intersects(c.GetGlobalRect()) ? "1" : "0";
        bool inside = p._showing == null || p.GetViewport().GetVisibleRect().Encloses(new Rect2(p._card.Position, p._card.Size));
        return $"hint={p._showing?.Id ?? "none"} hint_target={target} hint_over_target={over} hint_inside={(inside ? 1 : 0)} hints_shown={p._shown}";
    }

    /// <summary>A line from the card to the control and a ring round the control, gently pulsing.</summary>
    private partial class Pointer : Control
    {
        private Rect2 _card, _target;
        private float _time;

        public void Set(Rect2 card, Rect2 target)
        {
            _card = card;
            _target = target;
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (!Visible) return;
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var gold = new Color(1f, 0.82f, 0.38f);
            float pulse = 0.55f + 0.45f * Mathf.Sin(_time * 4f);
            var ring = _target.Grow(4f + 2f * pulse);
            DrawRect(ring, new Color(gold, 0.35f + 0.5f * pulse), filled: false, width: 3f);
            var to = Nearest(ring, _card.GetCenter());
            var from = Nearest(_card, to);
            DrawLine(from, to, new Color(gold, 0.9f), 3f, antialiased: true);
            var dir = (to - from).Normalized();
            if (dir == Vector2.Zero) return;
            var side = new Vector2(-dir.Y, dir.X);
            DrawColoredPolygon(new[] { to, to - dir * 12f + side * 7f, to - dir * 12f - side * 7f }, gold);
        }

        private static Vector2 Nearest(Rect2 r, Vector2 p) =>
            new(Mathf.Clamp(p.X, r.Position.X, r.End.X), Mathf.Clamp(p.Y, r.Position.Y, r.End.Y));
    }
}
