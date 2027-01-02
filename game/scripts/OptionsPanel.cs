using System;
using System.Globalization;
using System.Linq;
using Godot;

namespace Rts.Game;

/// <summary>
/// The Options panel (issue #398): sound volume, graphics and camera, each taking effect at once and kept between
/// sessions (see <see cref="GameSettings"/> and <see cref="Sound.SoundSettings"/>). Opened by the start screen's
/// Options button, and in a match by the Options button under the top bar's right end or F11; Esc, F11 or Close
/// shuts it. One panel serves every screen: it sits over everything, under the scene's root node.
/// </summary>
public partial class OptionsPanel : CanvasLayer
{
    private static OptionsPanel? _open;

    private CheckButton _fullscreen = null!, _vsync = null!, _edge = null!, _softFocus = null!, _shake = null!, _battleAlerts = null!, _hints = null!, _intro = null!;
    private OptionButton _fps = null!, _scale = null!, _shadows = null!, _lighting = null!, _townLife = null!, _badges = null!;
    private HSlider _volume = null!, _pan = null!, _rotate = null!;
    private Label _volumeText = null!, _panText = null!, _rotateText = null!;
    /// <summary>The effects, ambience and music sliders and their values, by <see cref="Sound.SoundGroup"/>.</summary>
    private readonly HSlider[] _groups = new HSlider[3];
    private readonly Label[] _groupTexts = new Label[3];
    private bool _filling;
    private VBoxContainer _main = null!, _keys = null!;
    private Label _keysNote = null!;
    /// <summary>Each action's key button and the warning under it, by action id.</summary>
    private readonly System.Collections.Generic.Dictionary<string, (Button Key, Label Warn)> _keyRows = new();
    /// <summary>The action waiting for a key on the Hotkeys page, or null.</summary>
    private string? _capturing;

    /// <summary>Whether the panel is showing.</summary>
    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

    /// <summary>Whether the panel is showing its Hotkeys page.</summary>
    public static bool HotkeysShown => IsOpen && _open!._keys.Visible;

    /// <summary>Opens the panel, or shuts it if it is open.</summary>
    public static void Toggle(Node from)
    {
        if (_open == null || !IsInstanceValid(_open))
        {
            _open = new OptionsPanel { Name = "OptionsPanel", Visible = false };
            var tree = from.GetTree();
            (tree.CurrentScene ?? tree.Root).AddChild(_open);
        }
        _open.Visible = !_open.Visible;
        _open.ShowHotkeys(false);
        if (_open.Visible) _open.Fill();
    }

    public override void _Ready()
    {
        Layer = 30;
        // A clear sheet over the whole screen, so clicks beside the panel don't reach the world or the HUD.
        var guard = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        guard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(guard);
        var root = new Control { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var panel = new PanelContainer { Name = "options_panel" };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.98f, 22));
        Hud.Place(panel, Control.LayoutPreset.Center, 0, 0);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(panel);
        var pages = new VBoxContainer();
        panel.AddChild(pages);
        var column = _main = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        column.AddThemeConstantOverride("separation", 8);
        pages.AddChild(column);

        var title = Hud.MakeLabel("Options", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);

        Heading(column, "Sound");
        _volume = Slider("options_volume", 0, 100, 5, v => Sound.SoundSettings.SetVolume(v));
        _volumeText = Row(column, "Volume", _volume, "How loud the game is. F12 still steps it on, quiet and off.");
        GroupRow(column, Sound.SoundGroup.Effects, "Effects", "Blows, shots, spells, work and alerts.");
        GroupRow(column, Sound.SoundGroup.Ambience, "Ambience", "Wind, birds, crickets, rain, fire and the bustle of your towns.");
        GroupRow(column, Sound.SoundGroup.Music, "Music", "The music: quiet while you build, rising as a battle builds near the camera.");

        Heading(column, "Graphics");
        _fullscreen = Check("options_fullscreen", "Full screen", "Fill the whole screen, or play in a window.", GameSettings.SetFullscreen);
        column.AddChild(_fullscreen);
        _vsync = Check("options_vsync", "Vertical sync", "Draw frames in step with the screen, so they don't tear. Off: as many frames as the graphics card can draw.", GameSettings.SetVSync);
        column.AddChild(_vsync);
        _fps = Choice("options_fps", GameSettings.FpsCaps, f => f == 0 ? "No cap" : $"{f} a second", i => GameSettings.SetMaxFps(GameSettings.FpsCaps[i]));
        Row(column, "Frame cap", _fps, "Draw no more frames than this, to keep the graphics card cooler and quieter.", withValue: false);
        _scale = Choice("options_scale", GameSettings.RenderScales, s => $"{s}%", i => GameSettings.SetRenderScale(GameSettings.RenderScales[i]));
        Row(column, "Render scale", _scale, "Draw the world at fewer pixels and stretch it to the window: faster, a little softer. The HUD stays sharp.", withValue: false);
        _shadows = Choice("options_shadows", new[] { 0, 1, 2 }, q => ((ShadowQuality)q).ToString(), i => GameSettings.SetShadows((ShadowQuality)i));
        Row(column, "Shadows", _shadows, "High: sharp shadows far out. Low: softer and nearer, faster. Off: no shadows from the sun or moon, fastest.", withValue: false);
        _lighting = Choice("options_lighting", new[] { 0, 1, 2, 3 }, q => ((LightingQuality)q).ToString(), i => GameSettings.SetLighting((LightingQuality)i));
        Row(column, "Lighting", _lighting, "High: traced light that bounces off the land and buildings, shade under trees and roofs, and shadows from the 8 nearest torches, fires and spells. Ultra: more rays, finer and steadier, 12 lamps casting shadows. Medium: the sun's shafts and the glow of lanterns in the haze, 4 lamps casting shadows, the land mirrored in the water, no bounced light. Low: the sun's light and shadows only, fastest. Until you pick one, it is turned down by itself if the game runs slowly.", withValue: false);

        _townLife = Choice("options_town_life", new[] { 0, 1, 2 }, q => ((TownLifeLevel)q).ToString(), i => GameSettings.SetTownLife((TownLifeLevel)i));
        Row(column, "Town life", _townLife, "Full: townsfolk stroll between homes, market and well, animals wander, and goods pile up outside busy workshops; folk run indoors in a raid, cheer after it and go home at night. Low: fewer of them. Off: empty streets, a little faster. The look only: the game plays the same.", withValue: false);

        _badges = Choice("options_unit_badges", new[] { 0, 1, 2, 3 }, m => (UnitBadgeMode)m switch
        {
            UnitBadgeMode.FarOut => "Far out",
            UnitBadgeMode.InFights => "In fights",
            UnitBadgeMode.Always => "Always",
            _ => "Off",
        }, i => GameSettings.SetUnitBadges((UnitBadgeMode)i));
        Row(column, "Unit badges", _badges, $"A small badge over each unit, in its side's colour, showing what it is: a spear, a shield, a bow, a horse, a star... (gold-rimmed for evolved forms). Far out: only with the camera pulled far back. In fights: also over troops fighting at the usual distance. Always: over every unit at the usual distance. Hold {KeyBindings.Get("show_badges").Text} to see them over everyone at any distance.", withValue: false);

        Heading(column, "Camera");
        _pan = Slider("options_pan", 25, 300, 25, GameSettings.SetPanSpeed);
        _panText = Row(column, "Pan speed", _pan, "How fast the arrow keys, WASD and the screen edge move the camera.");
        _rotate = Slider("options_rotate", 25, 300, 25, GameSettings.SetRotateSpeed);
        _rotateText = Row(column, "Turn speed", _rotate, "How fast Q, E, R, F and the middle mouse button turn and tilt the camera.");
        _edge = Check("options_edge", "Edge scrolling", "Move the camera when the mouse touches the edge of the window.", GameSettings.SetEdgeScroll);
        _softFocus = Check("options_soft_focus", "Soft focus up close", "With the camera brought in close, the land far behind what you look at goes softly out of focus, as through a lens; from the heights you play from everything stays sharp. Needs Lighting at High or Ultra.", GameSettings.SetSoftFocus);
        _shake = Check("options_shake", "Camera shake", "The camera is jolted when something heavy comes down near where you look: a building falling, a tower going over.", GameSettings.SetCameraShake);
        // The three share a row, so the panel is no taller for the new ones.
        var lensRow = new HBoxContainer();
        lensRow.AddThemeConstantOverride("separation", 12);
        lensRow.AddChild(_edge);
        lensRow.AddChild(_softFocus);
        lensRow.AddChild(_shake);
        column.AddChild(lensRow);

        Heading(column, "Alerts");
        _battleAlerts = Check("options_battle_alerts", "Battle reports", "After each battle, an alert that opens its report: who won, the losses, who stood out, what your armies decided and what to try next. Past reports stay under Battles in the alerts column either way.", GameSettings.SetBattleAlerts);
        _hints = Check("options_hints", "First-time hints", "A short note the first time a system becomes useful (battle plans, ambushes, spell combos, boss wind-ups, governors...), pointing at its button. Each shows once. The same notes are in the Encyclopedia's Guide tab.", GameSettings.SetHints);
        var hintRow = new HBoxContainer();
        hintRow.AddThemeConstantOverride("separation", 12);
        // Battle reports share the hints' row, so the panel has room for the Unit badges row above.
        hintRow.AddChild(_battleAlerts);
        hintRow.AddChild(_hints);
        var again = Hud.MakeButton("Show them again");
        again.Name = "options_hints_reset";
        again.ToggleMode = false;
        again.TooltipText = "Turn hints on and show every one again, as for a new player";
        Hud.Frame(again, Hud.PlainColour);
        again.Pressed += () =>
        {
            GameSettings.ResetHints();
            Fill();
        };
        hintRow.AddChild(again);
        _intro = Check("options_intro", "Intro film at every start", "Play the intro film every time the game is started. Off, it plays only the first time; the start screen's Intro button shows it whenever you like.", GameSettings.SetIntroAlways);
        hintRow.AddChild(_intro);
        column.AddChild(hintRow);

        Heading(column, "Keys");
        var hotkeys = Hud.MakeButton("Hotkeys...");
        hotkeys.Name = "options_hotkeys";
        hotkeys.ToggleMode = false;
        hotkeys.TooltipText = "Put the game's commands, control groups, camera and panels on keys of your own";
        hotkeys.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        Hud.Frame(hotkeys, Hud.PlainColour);
        hotkeys.Pressed += () => ShowHotkeys(true);
        column.AddChild(hotkeys);

        BuildHotkeys(pages);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 12);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        column.AddChild(buttons);
        var reset = Hud.MakeButton("Defaults");
        reset.Name = "options_reset";
        reset.ToggleMode = false;
        reset.TooltipText = "Put every option back as the game starts (the sound too)";
        Hud.Frame(reset, Hud.PlainColour);
        reset.Pressed += () =>
        {
            GameSettings.ResetDefaults();
            Sound.SoundSettings.ResetDefaults();
            Fill();
        };
        buttons.AddChild(reset);
        var close = Hud.MakeButton("Close");
        close.Name = "options_close";
        close.ToggleMode = false;
        close.TooltipText = "[Esc] Back to the game";
        Hud.Frame(close, Hud.AccentColour);
        close.Pressed += () => Visible = false;
        buttons.AddChild(close);
    }

    public override void _Input(InputEvent e)
    {
        if (!Visible || e is not InputEventKey { Pressed: true } key) return;
        if (_capturing != null)
        {
            // The Hotkeys page is waiting for a key: this one, unless it is a modifier on its own; Esc backs out.
            GetViewport().SetInputAsHandled();
            if (key.Echo || key.Keycode is Key.Shift or Key.Ctrl or Key.Alt or Key.Meta) return;
            string id = _capturing;
            StopCapture();
            var chord = KeyBindings.ChordOf(key);
            if (chord.Key != Key.Escape && KeyBindings.CanBind(chord.Key)) KeyBindings.Set(id, chord);
            FillKeys();
            return;
        }
        if (key.Echo) return;
        bool options = KeyBindings.ChordOf(key) == KeyBindings.Get("options");
        if (key.Keycode == Key.Escape && _keys.Visible) ShowHotkeys(false);
        else if (key.Keycode == Key.Escape || options) Visible = false;
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The Hotkeys page: every rebindable action by kind, its key, and a warning where two share a key.</summary>
    private void BuildHotkeys(Control pages)
    {
        _keys = new VBoxContainer { Name = "hotkeys_page", Visible = false, CustomMinimumSize = new Vector2(560, 0) };
        _keys.AddThemeConstantOverride("separation", 8);
        pages.AddChild(_keys);
        var title = Hud.MakeLabel("Hotkeys", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _keys.AddChild(title);
        _keysNote = Hud.MakeLabel("", 14);
        _keysNote.HorizontalAlignment = HorizontalAlignment.Center;
        _keysNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _keys.AddChild(_keysNote);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 520),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _keys.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(list);
        string? group = null;
        foreach (var action in KeyBindings.Actions)
        {
            if (action.Group != group)
            {
                group = action.Group;
                Heading(list, group);
            }
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            var name = Hud.MakeLabel(action.Name, 15);
            name.CustomMinimumSize = new Vector2(220, 0);
            name.TooltipText = action.Kind switch
            {
                HotkeyKind.Held => "Works while held. The arrow keys pan too.",
                HotkeyKind.Group => "The key alone picks the group; Ctrl with it sets the group.",
                _ => "",
            };
            name.MouseFilter = Control.MouseFilterEnum.Pass;
            row.AddChild(name);
            var key = Hud.MakeButton("");
            key.Name = "hotkey_" + action.Id;
            key.ToggleMode = false;
            key.FocusMode = Control.FocusModeEnum.None;
            key.CustomMinimumSize = new Vector2(130, 0);
            key.AddThemeFontSizeOverride("font_size", 15);
            key.TooltipText = $"Click, then press the key for {action.Name.ToLowerInvariant()} (Esc to keep it as it is). Right click: back to {action.Default.Text}";
            Hud.Frame(key, Hud.PlainColour);
            string id = action.Id;
            key.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                {
                    StopCapture();
                    KeyBindings.Reset(id);
                    FillKeys();
                }
            };
            key.Pressed += () => StartCapture(id);
            row.AddChild(key);
            var warn = Hud.MakeLabel("", 14);
            warn.Name = "hotkey_warn_" + action.Id;
            warn.AddThemeColorOverride("font_color", new Color(1f, 0.55f, 0.4f));
            warn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            warn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            row.AddChild(warn);
            list.AddChild(row);
            _keyRows[action.Id] = (key, warn);
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 12);
        _keys.AddChild(buttons);
        var reset = Hud.MakeButton("Defaults");
        reset.Name = "hotkeys_reset";
        reset.ToggleMode = false;
        reset.TooltipText = "Put every hotkey back on the key it starts on";
        Hud.Frame(reset, Hud.PlainColour);
        reset.Pressed += () =>
        {
            StopCapture();
            KeyBindings.ResetDefaults();
            FillKeys();
        };
        buttons.AddChild(reset);
        var back = Hud.MakeButton("Back");
        back.Name = "hotkeys_back";
        back.ToggleMode = false;
        back.TooltipText = "[Esc] Back to the other options";
        Hud.Frame(back, Hud.AccentColour);
        back.Pressed += () => ShowHotkeys(false);
        buttons.AddChild(back);
    }

    private void ShowHotkeys(bool on)
    {
        StopCapture();
        _main.Visible = !on;
        _keys.Visible = on;
        if (on) FillKeys();
    }

    private void StartCapture(string id)
    {
        StopCapture();
        _capturing = id;
        KeyBindings.Capturing = true;
        _keyRows[id].Key.Text = "press a key...";
    }

    private void StopCapture()
    {
        if (_capturing == null) return;
        _capturing = null;
        KeyBindings.Capturing = false;
        FillKeys();
    }

    /// <summary>Shows each action's key, and which share one.</summary>
    private void FillKeys()
    {
        foreach (var action in KeyBindings.Actions)
        {
            var (key, warn) = _keyRows[action.Id];
            if (action.Id == _capturing) continue;
            var chord = KeyBindings.Get(action.Id);
            key.Text = chord.Text;
            var clash = KeyBindings.Conflicts(action.Id);
            warn.Text = clash.Count == 0 ? "" : "also " + string.Join(", ", clash.Select(c => c.Name));
            Hud.Frame(key, clash.Count > 0 ? new Color(0.85f, 0.35f, 0.25f) : chord != action.Default ? Hud.AccentColour : Hud.PlainColour);
        }
        int clashes = KeyBindings.ConflictCount;
        _keysNote.Text = clashes > 0
            ? $"{clashes} actions share a key with another: pressing it does only the first in this list."
            : "Click a key to change it. Right click puts one back. Saved as you go.";
    }

    /// <summary>Shows what is set now.</summary>
    private void Fill()
    {
        _filling = true;
        Sound.SoundSettings.Load();
        _volume.Value = Sound.SoundSettings.Volume;
        for (int g = 0; g < _groups.Length; g++) _groups[g].Value = Sound.SoundSettings.GroupVolume((Sound.SoundGroup)g);
        _fullscreen.ButtonPressed = GameSettings.Fullscreen;
        _vsync.ButtonPressed = GameSettings.VSync;
        _fps.Select(Array.IndexOf(GameSettings.FpsCaps, GameSettings.MaxFps));
        _scale.Select(Array.IndexOf(GameSettings.RenderScales, GameSettings.RenderScale));
        _shadows.Select((int)GameSettings.Shadows);
        _lighting.Select((int)GameSettings.Lighting);
        _townLife.Select((int)GameSettings.TownLife);
        _badges.Select((int)GameSettings.UnitBadges);
        _pan.Value = GameSettings.PanSpeed;
        _rotate.Value = GameSettings.RotateSpeed;
        _edge.ButtonPressed = GameSettings.EdgeScroll;
        _softFocus.ButtonPressed = GameSettings.SoftFocus;
        _shake.ButtonPressed = GameSettings.CameraShake;
        _battleAlerts.ButtonPressed = GameSettings.BattleAlerts;
        _hints.ButtonPressed = GameSettings.Hints;
        _intro.ButtonPressed = GameSettings.IntroAlways;
        _filling = false;
        Values();
    }

    private void Values()
    {
        _volumeText.Text = Percent(_volume.Value);
        for (int g = 0; g < _groups.Length; g++) _groupTexts[g].Text = Percent(_groups[g].Value);
        _panText.Text = Percent(_pan.Value);
        _rotateText.Text = Percent(_rotate.Value);
    }

    private static string Percent(double v) => ((int)v).ToString(CultureInfo.InvariantCulture) + "%";

    private static void Heading(Control column, string text)
    {
        var label = Hud.MakeLabel(text, 18);
        label.ThemeTypeVariation = UiStyle.Heading;
        column.AddChild(label);
    }

    /// <summary>A labelled row: the name, the control, and the value shown beside it (returned).</summary>
    private static Label Row(Control column, string name, Control control, string tip, bool withValue = true)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var label = Hud.MakeLabel(name, 16);
        label.CustomMinimumSize = new Vector2(130, 0);
        label.MouseFilter = Control.MouseFilterEnum.Pass;
        label.TooltipText = tip;
        control.TooltipText = tip;
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        control.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var value = Hud.MakeLabel("", 16);
        value.CustomMinimumSize = new Vector2(52, 0);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.Visible = withValue;
        row.AddChild(label);
        row.AddChild(control);
        row.AddChild(value);
        column.AddChild(row);
        return value;
    }

    private void GroupRow(Control column, Sound.SoundGroup g, string name, string tip)
    {
        var s = _groups[(int)g] = Slider("options_" + g.ToString().ToLowerInvariant(), 0, 100, 5, v => Sound.SoundSettings.SetGroup(g, v));
        _groupTexts[(int)g] = Row(column, name, s, tip);
    }

    private HSlider Slider(string name, int min, int max, int step, Action<int> set)
    {
        var s = new HSlider { Name = name, MinValue = min, MaxValue = max, Step = step, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(200, 20) };
        s.ValueChanged += v =>
        {
            if (_filling) return;
            set((int)v);
            Values();
        };
        return s;
    }

    private CheckButton Check(string name, string text, string tip, Action<bool> set)
    {
        var c = new CheckButton { Name = name, Text = text, TooltipText = tip, FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        c.AddThemeFontSizeOverride("font_size", 16);
        c.Toggled += on => { if (!_filling) set(on); };
        return c;
    }

    private OptionButton Choice(string name, int[] values, Func<int, string> text, Action<int> set)
    {
        var o = new OptionButton { Name = name, FocusMode = Control.FocusModeEnum.None };
        o.AddThemeFontSizeOverride("font_size", 16);
        foreach (int v in values) o.AddItem(text(v));
        o.ItemSelected += i => { if (!_filling) set((int)i); };
        return o;
    }
}
