using System;
using System.Globalization;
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

    private CheckButton _fullscreen = null!, _vsync = null!, _edge = null!;
    private OptionButton _fps = null!, _scale = null!, _shadows = null!;
    private HSlider _volume = null!, _pan = null!, _rotate = null!;
    private Label _volumeText = null!, _panText = null!, _rotateText = null!;
    private bool _filling;

    /// <summary>Whether the panel is showing.</summary>
    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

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
        var column = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        column.AddThemeConstantOverride("separation", 8);
        panel.AddChild(column);

        var title = Hud.MakeLabel("Options", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);

        Heading(column, "Sound");
        _volume = Slider("options_volume", 0, 100, 5, v => Sound.SoundSettings.SetVolume(v));
        _volumeText = Row(column, "Volume", _volume, "How loud the game is. F12 still steps it on, quiet and off.");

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

        Heading(column, "Camera");
        _pan = Slider("options_pan", 25, 300, 25, GameSettings.SetPanSpeed);
        _panText = Row(column, "Pan speed", _pan, "How fast the arrow keys, WASD and the screen edge move the camera.");
        _rotate = Slider("options_rotate", 25, 300, 25, GameSettings.SetRotateSpeed);
        _rotateText = Row(column, "Turn speed", _rotate, "How fast Q, E, R, F and the middle mouse button turn and tilt the camera.");
        _edge = Check("options_edge", "Edge scrolling", "Move the camera when the mouse touches the edge of the window.", GameSettings.SetEdgeScroll);
        column.AddChild(_edge);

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
            Sound.SoundSettings.SetVolume(100);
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
        if (!Visible || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is Key.Escape or Key.F11)
        {
            Visible = false;
            GetViewport().SetInputAsHandled();
        }
    }

    /// <summary>Shows what is set now.</summary>
    private void Fill()
    {
        _filling = true;
        Sound.SoundSettings.Load();
        _volume.Value = Sound.SoundSettings.Volume;
        _fullscreen.ButtonPressed = GameSettings.Fullscreen;
        _vsync.ButtonPressed = GameSettings.VSync;
        _fps.Select(Array.IndexOf(GameSettings.FpsCaps, GameSettings.MaxFps));
        _scale.Select(Array.IndexOf(GameSettings.RenderScales, GameSettings.RenderScale));
        _shadows.Select((int)GameSettings.Shadows);
        _pan.Value = GameSettings.PanSpeed;
        _rotate.Value = GameSettings.RotateSpeed;
        _edge.ButtonPressed = GameSettings.EdgeScroll;
        _filling = false;
        Values();
    }

    private void Values()
    {
        _volumeText.Text = Percent(_volume.Value);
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
