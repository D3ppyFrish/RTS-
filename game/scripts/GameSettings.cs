using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Rts.Game;

/// <summary>How the sun's shadows are drawn: not at all, cheaper and shorter, or full (the default).</summary>
public enum ShadowQuality
{
    Off,
    Low,
    High,
}

/// <summary>
/// How lived-in towns look (see <see cref="TownLife"/>): no townsfolk, goods or animals, a few of them, or all (the default).
/// </summary>
public enum TownLifeLevel
{
    Off,
    Low,
    Full,
}

/// <summary>
/// When the type badges over units show (see <see cref="UnitIcons"/>): never, only with the camera far out, also over
/// troops in a fight at the usual distance (the default), or over every unit at the usual distance. Holding the badge
/// key shows them over everyone whatever this says. The look only: the game plays the same.
/// </summary>
public enum UnitBadgeMode
{
    Off,
    FarOut,
    InFights,
    Always,
}

/// <summary>
/// How much the lighting does (see <see cref="WorldLighting"/>). Low: the sun's shadows, soft corner shading and glow.
/// Medium adds light shafts and glowing haze, light bleeding between nearby surfaces, and shadows cast by the lamps
/// nearest where the camera looks (lanterns, torches, fires, spells: 4, then 8 at High and 12 at Ultra, see
/// WorldLighting.Lamps.cs), and the land mirrored in the water (followed further at High and Ultra). High (the default) adds traced global illumination: light bounces off the land and
/// buildings, and the sky's light is shut out under trees, roofs and overhangs. Ultra traces more rays, further and finer.
/// </summary>
public enum LightingQuality
{
    Low,
    Medium,
    High,
    Ultra,
}

/// <summary>
/// The player's options (issue #398; the Options panel, <see cref="OptionsPanel"/>): graphics and camera, kept
/// between sessions in user://settings.cfg. The volume lives with the rest of the sound, in
/// <see cref="Sound.SoundSettings"/>. Nothing here touches the simulation, so matches, replays and networked play are
/// the same whatever is set. A scripted or screenshot run (<see cref="UseSaved"/> false) starts from the defaults and
/// saves nothing, so its pictures don't depend on what a player picked, and it never scrolls at the screen edge.
/// </summary>
public static class GameSettings
{
    private const string File = "user://settings.cfg";

    /// <summary>The frame-rate caps offered, 0 for none.</summary>
    public static readonly int[] FpsCaps = { 0, 30, 60, 120, 144 };
    /// <summary>The render scales offered, in percent of the window's pixels.</summary>
    public static readonly int[] RenderScales = { 50, 67, 75, 85, 100 };

    public static bool Fullscreen { get; private set; }
    public static bool VSync { get; private set; } = true;
    /// <summary>0 for no cap; otherwise frames a second (see <see cref="FpsCaps"/>).</summary>
    public static int MaxFps { get; private set; }
    /// <summary>The 3D world is drawn at this percent of the window's size and scaled up; the HUD stays sharp.</summary>
    public static int RenderScale { get; private set; } = 100;
    public static ShadowQuality Shadows { get; private set; } = ShadowQuality.High;
    public static LightingQuality Lighting { get; private set; } = LightingQuality.High;
    /// <summary>Townsfolk, animals and goods piles in towns (the look only, see <see cref="TownLife"/>).</summary>
    public static TownLifeLevel TownLife { get; private set; } = TownLifeLevel.Full;
    /// <summary>When the type badges over units show (<see cref="UnitBadgeMode"/>).</summary>
    public static UnitBadgeMode UnitBadges { get; private set; } = UnitBadgeMode.InFights;
    /// <summary>How fast the keys and the screen edge pan the camera, in percent of the usual speed.</summary>
    public static int PanSpeed { get; private set; } = 100;
    /// <summary>How fast Q, E, R, F and the middle mouse turn the camera, in percent of the usual speed.</summary>
    public static int RotateSpeed { get; private set; } = 100;
    /// <summary>Move the camera when the mouse touches the edge of the window.</summary>
    public static bool EdgeScroll { get; private set; } = true;
    /// <summary>
    /// With the camera brought in close, the land far behind what it looks at softly out of focus
    /// (<see cref="WorldLighting"/>'s soft focus; the full renderer at Lighting High or Ultra).
    /// </summary>
    public static bool SoftFocus { get; private set; } = true;
    /// <summary>The camera jolted when something heavy comes down near where it looks (see <see cref="CameraRig.Jolt"/>).</summary>
    public static bool CameraShake { get; private set; } = true;
    /// <summary>The intro film (see <see cref="IntroCinematic"/>) has been shown on this PC: it plays by itself only the first time the game is started.</summary>
    public static bool IntroSeen { get; private set; }
    /// <summary>Play the intro film every time the game is started, not only the first.</summary>
    public static bool IntroAlways { get; private set; }
    /// <summary>An alert after each battle that opens its report (see <see cref="BattleReportPanel"/>); the reports are kept either way.</summary>
    public static bool BattleAlerts { get; private set; } = true;

    /// <summary>
    /// First-time hints (see <see cref="HintPopup"/>): a short note the first time a system becomes useful. Off in
    /// scripted and screenshot runs unless forced (<c>--hints</c>), so their pictures stay the same.
    /// </summary>
    public static bool Hints { get; private set; } = true;
    private static bool _hintsForced;
    private static readonly SortedSet<string> SeenHints = new(StringComparer.Ordinal);

    /// <summary>Whether the hint was shown before (now or in a run before): it never comes back.</summary>
    public static bool HintSeen(string id) => SeenHints.Contains(id);
    /// <summary>The hints seen so far, for scripted checks.</summary>
    public static int HintsSeen => SeenHints.Count;

    /// <summary>Marks a hint seen and keeps that.</summary>
    public static void SeeHint(string id)
    {
        if (SeenHints.Add(id)) Save();
    }

    /// <summary>Hints on or off (the Options panel, or a hint's own Turn off).</summary>
    public static void SetHints(bool on) { Hints = on; Done(); }

    /// <summary>Every hint shown again from the start, as for a new player.</summary>
    public static void ResetHints()
    {
        SeenHints.Clear();
        Hints = true;
        Done();
    }

    /// <summary>Hints on for this run whatever is saved (<c>--hints</c>), for their own screenshots; none counted seen.</summary>
    public static void ForceHints()
    {
        _hintsForced = true;
        Hints = true;
        SeenHints.Clear();
        Changed?.Invoke();
    }

    /// <summary>Whether the saved options are used and changes saved (false for scripted and screenshot runs).</summary>
    public static bool UseSaved { get; private set; } = true;

    /// <summary>Raised after any option changes, so what draws the world can follow it.</summary>
    public static event Action? Changed;

    private static bool _loaded;

    /// <summary>
    /// Loads the saved options once (unless <paramref name="useSaved"/> is false) and applies the window ones.
    /// </summary>
    public static void Init(bool useSaved)
    {
        if (_loaded) return;
        _loaded = true;
        UseSaved = useSaved;
        if (!useSaved)
        {
            Hints = false;
            return;
        }
        Lighting = SuitedLighting();
        var cfg = new ConfigFile();
        if (cfg.Load(File) == Error.Ok)
        {
            Fullscreen = (bool)cfg.GetValue("graphics", "fullscreen", Fullscreen);
            VSync = (bool)cfg.GetValue("graphics", "vsync", VSync);
            MaxFps = Nearest(FpsCaps, (int)cfg.GetValue("graphics", "max_fps", MaxFps));
            RenderScale = Nearest(RenderScales, (int)cfg.GetValue("graphics", "render_scale", RenderScale));
            Shadows = (ShadowQuality)Math.Clamp((int)cfg.GetValue("graphics", "shadows", (int)Shadows), 0, 2);
            if (cfg.HasSectionKey("graphics", "lighting"))
            {
                Lighting = (LightingQuality)Math.Clamp((int)cfg.GetValue("graphics", "lighting", (int)Lighting), 0, 3);
                LightingChosen = true;
            }
            TownLife = (TownLifeLevel)Math.Clamp((int)cfg.GetValue("graphics", "town_life", (int)TownLife), 0, 2);
            UnitBadges = (UnitBadgeMode)Math.Clamp((int)cfg.GetValue("graphics", "unit_badges", (int)UnitBadges), 0, 3);
            PanSpeed = Math.Clamp((int)cfg.GetValue("camera", "pan_speed", PanSpeed), 25, 300);
            RotateSpeed = Math.Clamp((int)cfg.GetValue("camera", "rotate_speed", RotateSpeed), 25, 300);
            EdgeScroll = (bool)cfg.GetValue("camera", "edge_scroll", EdgeScroll);
            SoftFocus = (bool)cfg.GetValue("camera", "soft_focus", SoftFocus);
            CameraShake = (bool)cfg.GetValue("camera", "shake", CameraShake);
            IntroSeen = (bool)cfg.GetValue("intro", "seen", IntroSeen);
            IntroAlways = (bool)cfg.GetValue("intro", "always", IntroAlways);
            BattleAlerts = (bool)cfg.GetValue("alerts", "battle_reports", BattleAlerts);
            Hints = (bool)cfg.GetValue("hints", "on", Hints);
            foreach (var id in ((string)cfg.GetValue("hints", "seen", "")).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                SeenHints.Add(id);
        }
        ApplyWindow();
    }

    public static void SetFullscreen(bool on) { Fullscreen = on; Done(window: true); }
    public static void SetVSync(bool on) { VSync = on; Done(window: true); }
    public static void SetMaxFps(int fps) { MaxFps = Nearest(FpsCaps, fps); Done(window: true); }
    public static void SetRenderScale(int percent) { RenderScale = Nearest(RenderScales, percent); Done(window: true); }
    public static void SetShadows(ShadowQuality q) { Shadows = q; Done(); }
    public static void SetLighting(LightingQuality q) { Lighting = q; LightingChosen = true; _lightingForced = false; Done(); }
    public static void SetTownLife(TownLifeLevel level) { TownLife = level; Done(); }
    public static void SetUnitBadges(UnitBadgeMode mode) { UnitBadges = mode; Done(); }
    /// <summary>The town life for this run whatever is saved (<c>--town-life=off|low|full</c>), for screenshots and timing.</summary>
    public static void ForceTownLife(TownLifeLevel level) { TownLife = level; Changed?.Invoke(); }
    public static void SetPanSpeed(int percent) { PanSpeed = Math.Clamp(percent, 25, 300); Done(); }
    public static void SetRotateSpeed(int percent) { RotateSpeed = Math.Clamp(percent, 25, 300); Done(); }
    /// <summary>The intro film has been shown once (played or skipped), so it is not shown again at the start by itself.</summary>
    public static void SetIntroSeen() { if (IntroSeen) return; IntroSeen = true; Done(); }
    public static void SetIntroAlways(bool on) { IntroAlways = on; Done(); }
    public static void SetEdgeScroll(bool on) { EdgeScroll = on; Done(); }
    public static void SetSoftFocus(bool on) { SoftFocus = on; Done(); }
    public static void SetCameraShake(bool on) { CameraShake = on; Done(); }
    public static void SetBattleAlerts(bool on) { BattleAlerts = on; Done(); }

    /// <summary>The lighting for this run whatever is saved (<c>--lighting=low|medium|high|ultra</c>), for screenshots.</summary>
    public static void ForceLighting(LightingQuality q)
    {
        Lighting = q;
        _lightingForced = true;
        Changed?.Invoke();
    }

    private static bool _lightingForced;

    /// <summary>
    /// Whether the player picked the Lighting themselves (in the Options panel, now or in a run before). Until they
    /// do it starts at what suits the graphics card (<see cref="SuitedLighting"/>) and is turned down a step when the
    /// game runs slowly (<see cref="TurnDownLighting"/>, from <see cref="WorldLighting"/>); nothing of that is saved.
    /// </summary>
    public static bool LightingChosen { get; private set; }

    /// <summary>The lighting a machine starts with: High, or Medium on graphics built into the processor, which traced light is too much for.</summary>
    private static LightingQuality SuitedLighting() => RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.IntegratedGpu or RenderingDevice.DeviceType.Cpu => LightingQuality.Medium,
        _ => LightingQuality.High,
    };

    /// <summary>One step less lighting for the rest of this run, because the game ran slowly; false at Low or where the player chose.</summary>
    public static bool TurnDownLighting()
    {
        if (LightingChosen || _lightingForced || Lighting == LightingQuality.Low) return false;
        Lighting--;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Back to how the game starts with no options saved.</summary>
    public static void ResetDefaults()
    {
        Fullscreen = false;
        VSync = true;
        MaxFps = 0;
        RenderScale = 100;
        Shadows = ShadowQuality.High;
        Lighting = UseSaved ? SuitedLighting() : LightingQuality.High;
        LightingChosen = false;
        TownLife = TownLifeLevel.Full;
        UnitBadges = UnitBadgeMode.InFights;
        PanSpeed = RotateSpeed = 100;
        EdgeScroll = true;
        SoftFocus = true;
        CameraShake = true;
        IntroAlways = false;
        BattleAlerts = true;
        Hints = UseSaved || _hintsForced;
        Done(window: true);
    }

    /// <summary>
    /// Edge scrolling turned on for a scripted run (<c>--edge-scroll</c>), so its test can push the mouse to the edge;
    /// the window then counts as focused, as a virtual screen's may not be.
    /// </summary>
    public static bool EdgeScrollTest { get; set; }

    /// <summary>Edge scrolling, only where a player could be pushing the mouse there.</summary>
    public static bool EdgeScrollActive => EdgeScroll && (UseSaved || EdgeScrollTest);

    private static void Done(bool window = false)
    {
        if (window) ApplyWindow();
        Save();
        Changed?.Invoke();
    }

    private static void Save()
    {
        if (!UseSaved) return;
        var cfg = new ConfigFile();
        cfg.SetValue("graphics", "fullscreen", Fullscreen);
        cfg.SetValue("graphics", "vsync", VSync);
        cfg.SetValue("graphics", "max_fps", MaxFps);
        cfg.SetValue("graphics", "render_scale", RenderScale);
        cfg.SetValue("graphics", "shadows", (int)Shadows);
        if (LightingChosen && !_lightingForced) cfg.SetValue("graphics", "lighting", (int)Lighting);
        cfg.SetValue("graphics", "town_life", (int)TownLife);
        cfg.SetValue("graphics", "unit_badges", (int)UnitBadges);
        cfg.SetValue("camera", "pan_speed", PanSpeed);
        cfg.SetValue("camera", "rotate_speed", RotateSpeed);
        cfg.SetValue("camera", "edge_scroll", EdgeScroll);
        cfg.SetValue("camera", "soft_focus", SoftFocus);
        cfg.SetValue("camera", "shake", CameraShake);
        cfg.SetValue("intro", "seen", IntroSeen);
        cfg.SetValue("intro", "always", IntroAlways);
        cfg.SetValue("alerts", "battle_reports", BattleAlerts);
        cfg.SetValue("hints", "on", Hints);
        cfg.SetValue("hints", "seen", string.Join(",", SeenHints));
        cfg.Save(File);
    }

    /// <summary>The window mode, vertical sync, frame cap and render scale.</summary>
    private static void ApplyWindow()
    {
        if (DisplayServer.GetName() == "headless") return;
        var mode = DisplayServer.WindowGetMode();
        bool full = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (Fullscreen != full)
            DisplayServer.WindowSetMode(Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = MaxFps;
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            var root = tree.Root;
            root.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
            root.Scaling3DScale = RenderScale / 100f;
        }
    }

    private static int Nearest(int[] options, int value)
    {
        int best = options[0];
        foreach (int o in options)
            if (Math.Abs(o - value) < Math.Abs(best - value)) best = o;
        return best;
    }

    /// <summary>The options, for scripted checks.</summary>
    public static string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"fullscreen={(Fullscreen ? 1 : 0)} vsync={(VSync ? 1 : 0)} max_fps={MaxFps} render_scale={RenderScale} " +
        $"shadows={Shadows.ToString().ToLowerInvariant()} lighting={Lighting.ToString().ToLowerInvariant()} town_life={TownLife.ToString().ToLowerInvariant()} pan_speed={PanSpeed} rotate_speed={RotateSpeed} edge_scroll={(EdgeScroll ? 1 : 0)} soft_focus_on={(SoftFocus ? 1 : 0)} camera_shake={(CameraShake ? 1 : 0)} hints={(Hints ? 1 : 0)} hints_seen={SeenHints.Count} ") +
        Sound.SoundSettings.Describe();
}
