using Godot;

namespace Rts.Game;

/// <summary>
/// What the lighting does at each <see cref="LightingQuality"/> (the Options panel's Lighting choice). All of it
/// beyond Low needs the Forward+ renderer; the compatibility renderer the screenshot scripts use draws Low whatever
/// is picked.
///
/// Traced global illumination (High and Ultra) is the engine's SDFGI: the land, the trees and the buildings are
/// kept as a field of distances around the camera, and rays are marched through it from a grid of probes. So light
/// bounces (a sunlit wall lights the ground beside it, lava and crystal light the rock around them, and so do
/// windows at night), and the sky's light is shut out under trees and roofs and in caves instead of lying flat on
/// everything. The sky it reads is <see cref="SetSky"/>'s.
/// </summary>
public partial class WorldLighting
{
    /// <summary>Whether traced global illumination is on (for the lights that depend on it).</summary>
    public bool Traced { get; private set; }
    /// <summary>Whether there is light in the air (shafts, glowing haze): Medium and up, on the Forward+ renderer.</summary>
    public bool Volumetric { get; private set; }

    /// <summary>How many lanterns and fires may cast shadows at once at this quality.</summary>
    public static int ShadowedLights => GameSettings.Lighting switch
    {
        LightingQuality.Low => 0,
        LightingQuality.Medium => 4,
        LightingQuality.High => 8,
        _ => 12,
    };

    private void ApplyLighting()
    {
        var q = GameSettings.Lighting;
        bool forward = RenderingServer.GetCurrentRenderingMethod() == "forward_plus";
        bool medium = q >= LightingQuality.Medium, high = q >= LightingQuality.High, ultra = q == LightingQuality.Ultra;
        Traced = high && forward;
        Volumetric = medium && forward;

        // Traced global illumination. The camera looks down from far off, so the cells are half a block at the
        // camera and the cascades reach well past what it looks at.
        _env.SdfgiEnabled = high;
        _env.SdfgiCascades = ultra ? 6 : 5;
        _env.SdfgiMinCellSize = ChunkMesher.BlockSize * 0.5f;
        _env.SdfgiUseOcclusion = true;
        _env.SdfgiReadSkyLight = true;
        _env.SdfgiBounceFeedback = 0.45f;
        _env.SdfgiEnergy = 1f;
        _env.SdfgiYScale = Godot.Environment.SdfgiyScale.Scale75Percent;
        RenderingServer.EnvironmentSetSdfgiRayCount(ultra ? RenderingServer.EnvironmentSdfgiRayCount.Count32 : RenderingServer.EnvironmentSdfgiRayCount.Count16);
        RenderingServer.EnvironmentSetSdfgiFramesToConverge(ultra ? RenderingServer.EnvironmentSdfgiFramesToConverge.In20Frames : RenderingServer.EnvironmentSdfgiFramesToConverge.In15Frames);
        RenderingServer.EnvironmentSetSdfgiFramesToUpdateLight(ultra ? RenderingServer.EnvironmentSdfgiFramesToUpdateLight.In2Frames : RenderingServer.EnvironmentSdfgiFramesToUpdateLight.In4Frames);
        RenderingServer.GISetUseHalfResolution(!ultra);

        // Light bleeding between nearby surfaces, and finer corner shading.
        _env.SsilEnabled = medium;
        _env.SsilRadius = 4f;
        _env.SsilIntensity = 1f;
        _env.SsilSharpness = 0.98f;
        _env.SsilNormalRejection = 1f;
        RenderingServer.EnvironmentSetSsilQuality(ultra ? RenderingServer.EnvironmentSsilQuality.High : RenderingServer.EnvironmentSsilQuality.Medium, true, 0.5f, 4, 50f, 300f);
        RenderingServer.EnvironmentSetSsaoQuality(ultra ? RenderingServer.EnvironmentSsaoQuality.High : RenderingServer.EnvironmentSsaoQuality.Medium, true, 0.5f, 2, 50f, 300f);

        // Light in the air: shafts between the trees, haze that glows round lanterns and fires.
        _env.VolumetricFogEnabled = medium;
        _env.VolumetricFogAnisotropy = 0.55f;
        _env.VolumetricFogDetailSpread = 1.4f;
        // Lit by the traced light where there is any (so it is dark under the trees), else by the flat ambient light.
        _env.VolumetricFogGIInject = 1f;
        _env.VolumetricFogAmbientInject = high ? 0f : 1f;
        _env.VolumetricFogSkyAffect = 0f;
        _env.VolumetricFogTemporalReprojectionEnabled = true;
        _env.VolumetricFogTemporalReprojectionAmount = 0.9f;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(ultra ? 96 : 64, ultra ? 96 : 64);
        RenderingServer.EnvironmentSetVolumetricFogFilterActive(true);

        RenderingServer.DirectionalSoftShadowFilterSetQuality(ultra ? RenderingServer.ShadowQuality.SoftHigh : medium ? RenderingServer.ShadowQuality.SoftMedium : RenderingServer.ShadowQuality.SoftLow);
        RenderingServer.PositionalSoftShadowFilterSetQuality(ultra ? RenderingServer.ShadowQuality.SoftMedium : RenderingServer.ShadowQuality.SoftLow);
        if (IsInsideTree())
        {
            var viewport = GetViewport();
            viewport.PositionalShadowAtlasSize = ultra ? 4096 : 2048;
            viewport.PositionalShadowAtlas16Bits = false;
        }
    }

    private FogVolume _haze = null!;
    private FogMaterial _hazeMaterial = null!;
    private float _hazeLevel = float.NaN;

    /// <summary>
    /// The haze that lies on the land: thickest at the ground the camera looks at and thinning fast above it, so a
    /// camera looking down sees through little of it and one looking out across the land sees it fill the distance,
    /// with the sun's shafts and the glow of lanterns and fires in it.
    /// </summary>
    private void MakeAir()
    {
        _hazeMaterial = new FogMaterial { Density = 0f, HeightFalloff = HazeFalloff, EdgeFade = 0.1f };
        _haze = new FogVolume { Shape = RenderingServer.FogVolumeShape.World, Material = _hazeMaterial };
        AddChild(_haze);
    }

    /// <summary>How fast the haze thins with height: half as thick every 4 metres up.</summary>
    private const float HazeFalloff = 0.25f;

    /// <summary>How thick the haze on the land is (0 to 1 and beyond) at <paramref name="hour"/> under a clear sky: morning mist that the sun burns off, a little at dusk and by night.</summary>
    private static float HazeAt(float hour)
    {
        float dawn = Mathf.SmoothStep(4.5f, 6f, hour) * (1f - Mathf.SmoothStep(7.5f, 10f, hour));
        float dusk = Mathf.SmoothStep(17.5f, 19.5f, hour) * (1f - Mathf.SmoothStep(21f, 22.5f, hour));
        bool night = DayCycle.IsNight(hour);
        return 0.14f + 0.75f * dawn + 0.4f * dusk + (night ? 0.3f : 0f);
    }

    /// <summary>The light in the air this frame: thin by day, thicker in the morning, in mist and rain.</summary>
    private void UpdateAir(DayCycle.Light light)
    {
        bool on = _env.VolumetricFogEnabled && Volumetric;
        _haze.Visible = on;
        // Outlines fade into the distance, sooner the thicker the air is.
        float thick = HazeAt(Hour) * (1f - 0.5f * Look.Cloud) + 2.6f * Look.Mist + 0.9f * Look.Rain;
        _outlines.Reach = Mathf.Lerp(380f, 60f, Mathf.Clamp((on ? thick : 2.6f * Look.Mist + 0.9f * Look.Rain) / 1.5f, 0f, 1f));
        if (!on) return;
        _env.VolumetricFogLength = Mathf.Clamp(_rig.Distance * 2.5f, 90f, 420f);
        _env.VolumetricFogDensity = 0.0004f + 0.003f * Look.Mist;
        _env.VolumetricFogAlbedo = light.Haze.Lerp(Colors.White, 0.6f);
        _hazeMaterial.Density = 0.03f * thick * T("vfog", 1f);
        _hazeMaterial.Albedo = light.Haze.Lerp(Colors.White, 0.6f);
        // It lies on the ground the camera looks at, following it up hill and down dale without a jump.
        float ground = _rig.Position.Y + 1f;
        _hazeLevel = float.IsNaN(_hazeLevel) ? ground : Mathf.Lerp(_hazeLevel, ground, 0.05f);
        _haze.Position = new Vector3(0f, _hazeLevel, 0f);
    }

    /// <summary>
    /// Sets one property of the world's Environment by its engine name (a scripted run's "env" step), for trying a look:
    /// numbers and true or false.
    /// </summary>
    public void SetEnvironment(string property, string value)
    {
        Variant v = value is "true" or "false" ? value == "true"
            : float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : value;
        var before = _env.Get(property);
        if (before.VariantType == Variant.Type.Nil) { GD.PrintErr($"Input script: the environment has no '{property}'"); return; }
        if (before.VariantType == Variant.Type.Int && v.VariantType == Variant.Type.Float) v = (int)v.AsSingle();
        _env.Set(property, v);
    }

    // TUNING SCAFFOLD (removed before merging): named numbers a scripted run's "tune" step sets.
    internal static readonly System.Collections.Generic.Dictionary<string, float> Tuned = new();
    internal static float T(string name, float fallback) => Tuned.TryGetValue(name, out float v) ? v : fallback;
    public void Tune(string name, float value) { Tuned[name] = value; _lastSkyHour = -100f; ApplyLighting(); }
}
