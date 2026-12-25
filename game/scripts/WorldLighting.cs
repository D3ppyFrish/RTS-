using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// How the world is lit: the sky, the sun or moon (the one light that casts shadows), the ambient light,
/// the haze that softens the far distance, glow on bright things and soft shading in corners, all following
/// the time of day (<see cref="DayCycle"/>). From dusk to dawn a lantern glows at the door of each building
/// you can see, and the nearest of them light the ground around them. A pixel sun (by night a pixel moon)
/// hangs in the sky where the light comes from; it is low in the sky only around sunrise and sunset and at
/// night, so it shows when the camera is tilted down toward the horizon.
///
/// Screen-space ambient occlusion only draws with the Forward+ renderer (the game on Windows); the
/// compatibility renderer the screenshot scripts use skips it and draws everything else.
/// </summary>
public partial class WorldLighting : Node3D
{
    /// <summary>The most lantern lights that shine at once, on the buildings nearest the camera.</summary>
    private const int MaxLanternLights = 16;
    /// <summary>Lantern lights further than this (metres) from the camera's focus stay off.</summary>
    private const float LanternLightRange = 90f;

    private readonly DayCycle _cycle;
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private CameraRig _rig = null!;
    private Godot.Environment _env = null!;
    private DirectionalLight3D _sun = null!;
    private readonly List<OmniLight3D> _lights = new();
    private Outlines _outlines = null!;
    /// <summary>Whether the world is drawn by the full renderer (Forward+), not the compatibility one.</summary>
    private bool _full;
    private MultiMeshInstance3D _lanterns = null!;
    private StandardMaterial3D _lanternMaterial = null!;
    private float _lastSkyHour = -100f;
    private MeshInstance3D _disc = null!;
    private StandardMaterial3D _discMaterial = null!;
    private ImageTexture _sunTexture = null!, _moonTexture = null!;
    /// <summary>How far away (metres) the sun and moon are drawn: past the world, inside the camera's far plane.</summary>
    private const float DiscDistance = 700f;
    /// <summary>The sun's and moon's size in the sky (metres at <see cref="DiscDistance"/>), about 5 degrees across.</summary>
    private const float DiscSize = 60f;
    private readonly List<(float Distance, Vector3 At, float Range)> _doors = new();

    public WorldLighting(DayCycle cycle) => _cycle = cycle;

    public DayCycle Cycle => _cycle;
    /// <summary>The hour the world is lit for this frame.</summary>
    public float Hour { get; private set; }
    /// <summary>How the weather looks this frame (see <see cref="DayCycle.SkyAt"/>).</summary>
    public DayCycle.WeatherLook Look { get; private set; }
    /// <summary>A flash of lightning, 0 to 1, set by <see cref="Ambience"/> in a storm.</summary>
    public float Flash { get; set; }
    /// <summary>A flash held for a scripted run to look at (the <c>flash</c> step), or null.</summary>
    public float? FlashHeld { get; set; }
    /// <summary>The light this frame, after the weather.</summary>
    public DayCycle.Light Light { get; private set; }

    public void Init(Simulation sim, FogOfWar fog, CameraRig rig)
    {
        (_sim, _fog, _rig) = (sim, fog, rig);
        // The full renderer and the compatibility one (what the screenshot scripts draw with) turn the same light
        // into different pictures: on the full one the day came out pale and washed, so it has its own tone
        // (FullTone, and the exposure and saturation in UpdateFrame); the compatibility renderer keeps the look it had.
        _full = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";
        _env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = MakeSky(),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            ReflectedLightSource = _full ? Godot.Environment.ReflectionSource.Sky : Godot.Environment.ReflectionSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.1f,
            TonemapWhite = _full ? 4f : 6f,
            // Glow: lanterns, crystals and sunlit water bloom a little.
            GlowEnabled = true,
            GlowIntensity = 0.6f,
            GlowStrength = 1.0f,
            GlowBloom = 0.02f,
            GlowHdrThreshold = _full ? 1.5f : 1.1f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,
            // Haze: far land fades into the sky's colour, which gives depth when zoomed out.
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogDensity = 0.0011f,
            FogAerialPerspective = 0.2f,
            FogSkyAffect = 0f,
            FogSunScatter = 0.15f,
            // Soft shading where blocks meet (Forward+ only).
            SsaoEnabled = true,
            SsaoRadius = 1.2f,
            SsaoIntensity = 1.6f,
            SsaoDetail = 0.6f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = 1f,
            AdjustmentContrast = _full ? 1.06f : 1.04f,
        };
        AddChild(new WorldEnvironment { Environment = _env });
        MakeAir();
        InitGrade();
        InitFocus();

        _sun = new DirectionalLight3D
        {
            ShadowEnabled = true,
            DirectionalShadowMaxDistance = 150f,
            ShadowBlur = 1.5f,
            ShadowBias = 0.05f,
            LightAngularDistance = 0.8f,
            // The sky's own round sun is not drawn; the pixel one is.
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
        };
        AddChild(_sun);
        ApplyShadows();
        ApplyLighting();
        GameSettings.Changed += ApplyShadows;
        GameSettings.Changed += ApplyLighting;
        WatchTheLand();

        _sunTexture = Pixels(SunGlyph);
        _moonTexture = Pixels(MoonGlyph);
        _discMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
            AlphaScissorThreshold = 0.5f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DisableFog = true,
            DisableReceiveShadows = true,
            AlbedoTexture = _sunTexture,
        };
        _disc = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One * DiscSize, Material = _discMaterial },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Bigger than the world's bounds would otherwise allow, so it is never culled as off screen.
            ExtraCullMargin = DiscDistance,
        };
        AddChild(_disc);

        for (int i = 0; i < MaxLanternLights; i++)
        {
            var light = new OmniLight3D
            {
                LightColor = new Color(1f, 0.62f, 0.3f),
                OmniRange = 7f,
                OmniAttenuation = 1.4f,
                ShadowEnabled = false,
                Visible = false,
            };
            AddChild(light);
            _lights.Add(light);
        }
        // The lanterns themselves: small glowing blocks, brighter than white so they bloom at night.
        _lanternMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.75f, 0.4f),
        };
        var cube = new BoxMesh { Size = Vector3.One * ChunkMesher.BlockSize * 0.35f, Material = _lanternMaterial };
        _lanterns = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = cube },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_lanterns);
        _outlines = new Outlines { Position = new Vector3(0, 0, -1f) };
        _rig.Camera.AddChild(_outlines);
        UpdateFrame(0f);
    }

    public override void _ExitTree()
    {
        GameSettings.Changed -= ApplyShadows;
        GameSettings.Changed -= ApplyLighting;
        StopWatching();
    }

    /// <summary>
    /// The sun's shadows as the Options panel sets them (issue #398): high is the full look, low draws them on a
    /// smaller map and only out to 90 metres, off draws none.
    /// </summary>
    private void ApplyShadows()
    {
        var q = GameSettings.Shadows;
        _sun.ShadowEnabled = q != ShadowQuality.Off;
        _sun.DirectionalShadowMaxDistance = q == ShadowQuality.Low ? 90f : 150f;
        _sun.DirectionalShadowMode = q == ShadowQuality.Low
            ? DirectionalLight3D.ShadowMode.Orthogonal
            : DirectionalLight3D.ShadowMode.Parallel4Splits;
        RenderingServer.DirectionalShadowAtlasSetSize(q == ShadowQuality.Low ? 2048 : 4096, true);
    }

    /// <summary>How much of the sun's glint off shiny things the moon has.</summary>
    private const float MoonGlint = 0.5f;

    /// <summary>Lights the world for the time of day at the last tick plus <paramref name="alpha"/> of the next.</summary>
    public void UpdateFrame(float alpha)
    {
        Hour = _cycle.Hour(_sim.Tick, alpha);
        Look = _cycle.SkyAt(_sim.Tick, alpha);
        var light = Overcast(DayCycle.LightAt(Hour), Look);
        Eclipse = EclipseWeight(alpha);
        if (Eclipse > 0f) light = Blend(light, EclipseLight, Eclipse);
        BloodMoon = BloodMoonWeight(alpha);
        if (BloodMoon > 0f) light = Blend(light, BloodMoonLight, BloodMoonTint * BloodMoon);
        Light = light;
        var (pitch, yaw) = DayCycle.Direction(Hour);
        _sun.RotationDegrees = new Vector3(pitch, yaw, 0);
        _sun.LightColor = light.Sun;
        // With traced light the shade is darker (the sky no longer lies flat on everything), so the sun is a little
        // stronger to keep the day as bright.
        _sun.LightEnergy = light.SunEnergy * (Traced ? Mathf.Lerp(1.2f, 1.15f, light.Lanterns) : 1f);
        _sun.ShadowOpacity = Mathf.Clamp(light.SunEnergy * 1.2f, 0.4f, 1f);
        // The moon is lit bright enough to play by, but its glint off the water and the wet ground is a moon's, not
        // a sun's: a silver path on the sea, not a white pillar.
        _sun.LightSpecular = Mathf.Lerp(1f, MoonGlint, light.Lanterns);
        PlaceDisc(light);

        _env.AmbientLightColor = light.Ambient;
        _env.AmbientLightEnergy = light.AmbientEnergy;
        Lightning(light);
        _env.FogLightColor = light.Haze;
        // Rain and fog close the distance in.
        _env.FogDensity = 0.0011f + 0.004f * Look.Mist + 0.0025f * Look.Rain;
        // Colours fade by moonlight, as they do to the eye at night.
        _env.AdjustmentSaturation = (_full ? Mathf.Lerp(1.18f, 0.68f, light.Lanterns) : Mathf.Lerp(1f, 0.6f, light.Lanterns)) * (1f - 0.3f * Look.Cloud);
        if (_full)
        {
            // The eye stops down in the full light of day: without it noon washes out to pastel.
            float bright = (1f - light.Lanterns) * Mathf.Clamp((light.SunEnergy - 0.75f) / 0.4f, 0f, 1f);
            _env.TonemapExposure = Mathf.Lerp(1.02f, 0.82f, bright);
        }
        _env.FogSunScatter = DayCycle.IsNight(Hour) ? 0f : 0.15f;
        // The sky only shows at a low camera; changing it re-renders it, so it follows in small steps.
        float skyKey = Hour + Look.Cloud * 100f + Look.Mist * 1000f + Eclipse * 10000f + BloodMoon * 20000f;
        if (Mathf.Abs(skyKey - _lastSkyHour) > 0.1f)
        {
            _lastSkyHour = skyKey;
            SetSky(light, _sun.GlobalTransform.Basis.Z.Normalized());
        }
        UpdateAir(light);
        UpdateLanterns(light.Lanterns);
        double delta = GetProcessDeltaTime();
        UpdateLamps((float)delta);
        KeepTraceFresh(delta, light);
        WatchFrameRate(delta);
        UpdateGrade(light, delta);
        UpdateFocus();
    }

    /// <summary>
    /// A flash of lightning (<see cref="Flash"/>) lights the land as the sun or moon does, only stark and cold: it
    /// comes down the same way, so every tree and wall throws its shadow for the instant of the flash. With the
    /// sun's shadows turned off it is the plain white flash it used to be.
    /// </summary>
    private void Lightning(DayCycle.Light light)
    {
        float flash = FlashHeld ?? Flash;
        if (flash <= 0f) return;
        if (!_sun.ShadowEnabled)
        {
            _env.AmbientLightEnergy += flash * 2.5f;
            return;
        }
        _sun.LightColor = light.Sun.Lerp(new Color(0.8f, 0.87f, 1f), Mathf.Min(1f, flash * 1.5f));
        _sun.LightEnergy += flash * 2.4f;
        _sun.ShadowOpacity = Mathf.Max(_sun.ShadowOpacity, 0.92f);
        _env.AmbientLightEnergy += flash * 0.7f;
    }

    /// <summary>How far into an eclipse (an omen of the waking) the sky is: 0 not at all, 1 the sun wholly dark.</summary>
    public float Eclipse { get; private set; }

    /// <summary>Seconds the sky takes to darken at an eclipse's start and to brighten at its end.</summary>
    private const float EclipseFadeSeconds = 4f;

    /// <summary>
    /// The light of an eclipse: the sun a black disc with a dim ring, the sky a deep violet over a dull red horizon,
    /// the ground in a cold half-dark, lanterns lit.
    /// </summary>
    private static readonly DayCycle.Light EclipseLight = new(
        new Color(0.70f, 0.58f, 0.92f), 0.9f, new Color(0.46f, 0.42f, 0.80f), 1.45f,
        new Color(0.04f, 0.02f, 0.07f), new Color(0.42f, 0.16f, 0.10f), new Color(0.16f, 0.10f, 0.16f), 1f);

    private float EclipseWeight(float alpha)
    {
        var c = _sim.Conditions;
        if (!_sim.DayNight || c.EclipseUntil < 0) return 0f;
        float t = _sim.Tick + alpha, fade = EclipseFadeSeconds * Simulation.TicksPerSecond;
        if (t < c.EclipseFrom || t >= c.EclipseUntil) return 0f;
        float w = Mathf.Min((t - c.EclipseFrom) / fade, (c.EclipseUntil - t) / fade);
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp(w, 0f, 1f));
    }

    /// <summary>How far a blood moon (a world event, see Rts.Sim.World.WorldEventSystem) has reddened the light: 0 to 1.</summary>
    public float BloodMoon { get; private set; }

    /// <summary>How far toward <see cref="BloodMoonLight"/> the light goes at the height of a blood moon: a tint, not a new sky.</summary>
    private const float BloodMoonTint = 0.5f;

    /// <summary>The light under a blood moon: a dull red sun or moon, a rust sky and a reddish haze.</summary>
    private static readonly DayCycle.Light BloodMoonLight = new(
        new Color(1f, 0.38f, 0.3f), 0.8f, new Color(0.7f, 0.3f, 0.28f), 1.2f,
        new Color(0.24f, 0.05f, 0.06f), new Color(0.62f, 0.18f, 0.12f), new Color(0.42f, 0.16f, 0.14f), 0.5f);

    private float BloodMoonWeight(float alpha)
    {
        if (_sim.Happenings.Current is not { Def.Kind: Rts.Sim.Content.WorldEventKind.BloodMoon, On: true } e) return 0f;
        float t = _sim.Tick + alpha, fade = EclipseFadeSeconds * Simulation.TicksPerSecond;
        float w = Mathf.Min((t - e.StartsAt) / fade, (e.EndsAt - t) / fade);
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp(w, 0f, 1f));
    }

    private static DayCycle.Light Blend(DayCycle.Light a, DayCycle.Light b, float t) => new(
        a.Sun.Lerp(b.Sun, t), Mathf.Lerp(a.SunEnergy, b.SunEnergy, t), a.Ambient.Lerp(b.Ambient, t),
        Mathf.Lerp(a.AmbientEnergy, b.AmbientEnergy, t), a.SkyTop.Lerp(b.SkyTop, t), a.SkyHorizon.Lerp(b.SkyHorizon, t),
        a.Haze.Lerp(b.Haze, t), Mathf.Lerp(a.Lanterns, b.Lanterns, t));

    /// <summary>
    /// The light under cloud: the sun dims and loses its colour, shadows soften, the sky and the haze turn
    /// grey, and lanterns come on a little earlier under a dark sky.
    /// </summary>
    private static DayCycle.Light Overcast(DayCycle.Light l, DayCycle.WeatherLook sky)
    {
        float c = sky.Cloud;
        if (c <= 0.001f && sky.Mist <= 0.001f) return l;
        Color Grey(Color col, float amount)
        {
            float v = (col.R + col.G + col.B) / 3f;
            return col.Lerp(new Color(v, v, v * 1.05f), amount);
        }
        float dim = 1f - 0.65f * c;
        // Rain takes more of the light than cloud does: under a storm the land is dark and the air a grey veil,
        // where under plain cloud (and in fog, which is bright) the light is only flat.
        float wet = sky.Rain;
        return l with
        {
            Sun = Grey(l.Sun, 0.6f * c),
            SunEnergy = l.SunEnergy * dim * (1f - 0.25f * wet),
            Ambient = Grey(l.Ambient, 0.5f * c),
            AmbientEnergy = l.AmbientEnergy * (1f + 0.25f * c) * (1f - 0.3f * wet),
            SkyTop = Grey(l.SkyTop, 0.8f * c) * (1f - 0.35f * c) * (1f - 0.25f * wet),
            SkyHorizon = Grey(l.SkyHorizon, 0.7f * Mathf.Max(c, sky.Mist)) * (1f - 0.3f * wet),
            Haze = Grey(l.Haze, 0.6f * Mathf.Max(c, sky.Mist)) * (1f - 0.4f * wet),
            Lanterns = Mathf.Max(l.Lanterns, Mathf.Clamp((c - 0.7f) * 1.2f, 0f, 0.35f)),
        };
    }

    /// <summary>The pixel sun or moon, where the light comes from, as seen from the camera.</summary>
    private void PlaceDisc(DayCycle.Light light)
    {
        bool night = DayCycle.IsNight(Hour);
        var towardLight = _sun.GlobalTransform.Basis.Z.Normalized();
        _disc.GlobalPosition = _rig.Camera.GlobalPosition + towardLight * DiscDistance;
        _discMaterial.AlbedoTexture = night ? _moonTexture : _sunTexture;
        // Brighter than white so it glows; tinted by the light, so the sun is redder as it sets.
        _discMaterial.AlbedoColor = night ? new Color(1.15f, 1.2f, 1.35f) : light.Sun.Lightened(0.35f) * 1.5f;
        // In an eclipse the sun is a black disc.
        if (!night && Eclipse > 0f) _discMaterial.AlbedoColor = _discMaterial.AlbedoColor.Lerp(new Color(0.05f, 0.02f, 0.06f), Eclipse);
        // Under a blood moon the moon (or the sun) is red.
        if (BloodMoon > 0f) _discMaterial.AlbedoColor = _discMaterial.AlbedoColor.Lerp(new Color(1.5f, 0.25f, 0.18f), BloodMoon * 0.8f);
        // Hidden in the moment the light swaps between the sun and the moon at the horizon, and behind thick cloud.
        _disc.Visible = (light.SunEnergy > 0.12f || Eclipse > 0f) && Look.Cloud < 0.7f;
    }

    // The sun and moon, one character per pixel: Y the bright middle, y the face, o the rim and rays, . clear.
    private static readonly string[] SunGlyph =
    {
        ".......oo.......", "..o....oo....o..", "...o........o...", ".......yy.......",
        ".....yyyyyy.....", "....yyyYYyyy....", "....yyYYYYyy....", "oo.yyYYYYYYyy.oo",
        "oo.yyYYYYYYyy.oo", "....yyYYYYyy....", "....yyyYYyyy....", ".....yyyyyy.....",
        ".......yy.......", "...o........o...", "..o....oo....o..", ".......oo.......",
    };
    private static readonly string[] MoonGlyph =
    {
        "................", ".....yyyy.......", "...yyYYy........", "..yyYYy.........",
        "..yYYy..........", ".yYYy...........", ".yYYy...........", ".yYYy...........",
        ".yYYy...........", ".yYYYy..........", "..yYYYy.........", "..yyYYYyy...yy..",
        "...yyYYYYyyyy...", ".....yyyyyy.....", "................", "................",
    };

    private static ImageTexture Pixels(string[] rows)
    {
        var image = Image.CreateEmpty(rows[0].Length, rows.Length, false, Image.Format.Rgba8);
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            image.SetPixel(x, y, rows[y][x] switch
            {
                'Y' => new Color(1f, 1f, 0.92f),
                'y' => new Color(1f, 0.88f, 0.55f),
                'o' => new Color(1f, 0.72f, 0.3f),
                _ => new Color(0, 0, 0, 0),
            });
        return ImageTexture.CreateFromImage(image);
    }

    private void UpdateLanterns(float glow)
    {
        var mm = _lanterns.Multimesh;
        if (glow <= 0.01f)
        {
            if (mm.InstanceCount != 0) mm.InstanceCount = 0;
            foreach (var l in _lights) l.Visible = false;
            return;
        }
        float bs = ChunkMesher.BlockSize;
        var focus = _rig.GlobalPosition;
        _doors.Clear();
        foreach (var b in _sim.Buildings.All)
        {
            if (b.State != BuildingState.Active || !Lit(b.Def) || !_fog.Shows(b)) continue;
            // By the door: the middle of the front (+Z) wall, a little above head height.
            var at = new Vector3(b.X + b.Def.SizeX / 2f, b.Y + Mathf.Min(2.3f, b.Def.WallHeight - 0.3f), b.MaxZ + 1.25f) * bs;
            // The light reaches about as far as the ground it lights in the game (see Conditions).
            float reach = (b.Def.Light + Mathf.Max(b.Def.SizeX, b.Def.SizeZ) / 2 + 1) * bs * 1.2f;
            _doors.Add((at.DistanceSquaredTo(focus), at, reach));
        }
        _doors.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        if (mm.InstanceCount != _doors.Count) mm.InstanceCount = _doors.Count;
        for (int i = 0; i < _doors.Count; i++) mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, _doors[i].At));
        // Brighter than white at night, so the glow picks the lanterns out; dull by day.
        _lanternMaterial.AlbedoColor = new Color(1f, 0.75f, 0.4f) * (0.5f + 3.5f * glow);

        float range = LanternLightRange * LanternLightRange;
        float now = Time.GetTicksMsec() / 1000f;
        for (int i = 0; i < _lights.Count; i++)
        {
            var l = _lights[i];
            l.Visible = i < _doors.Count && _doors[i].Distance < range;
            if (!l.Visible) continue;
            l.Position = _doors[i].At + new Vector3(0, 0, 0.3f);
            // A lantern's flame is steadier than a torch's, but it breathes.
            float seed = _doors[i].At.X * 1.7f + _doors[i].At.Z * 2.3f;
            l.LightEnergy = 1.6f * glow * (0.93f + 0.05f * Mathf.Sin(now * 7.1f + seed) + 0.03f * Mathf.Sin(now * 12.7f + seed * 1.9f));
            l.OmniRange = _doors[i].Range;
        }
    }

    /// <summary>
    /// Buildings with a light in the data have a lantern at the door (torches and campfires have their own
    /// flames, see <see cref="Ambience"/>).
    /// </summary>
    private static bool Lit(BuildingDef def) => def.Light > 0 && def.Kind != BuildingKind.Light;
}
