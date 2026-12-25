using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The lamps of the world and the shadows they cast. Every point light the game makes (the lanterns at doors,
/// torches and campfires, lava, the flashes of spells and blasts, the dusk tree, relics lying on the ground) is
/// found as it joins the scene, and each frame the few that matter most to the picture, the strong ones near
/// where the camera looks, cast shadows: soldiers round a campfire throw long shadows across the grass, a
/// fireball lights one side of a wall. How many do is the Lighting quality's to say (<see cref="ShadowedLamps"/>);
/// the rest shine without shadows, as all of them did before.
///
/// The game's lights come from pools handed round from frame to frame (the nearest sixteen doors, the
/// brightest four flashes), so a shadow belongs to the place a lamp stands rather than to the lamp: it fades in
/// and out there over a moment, and a light that has only just appeared, a blast, has its shadow at once.
/// </summary>
public partial class WorldLighting
{
    /// <summary>Seconds a lamp's shadow takes to fade in or out as it joins or leaves those that cast one.</summary>
    private const float LampFade = 0.35f;
    /// <summary>A lamp that casts a shadow keeps it against one this much stronger, so the two do not swap back and forth.</summary>
    private const float LampHold = 1.35f;

    private readonly List<OmniLight3D> _lamps = new();
    private readonly HashSet<ulong> _lampIds = new();
    private readonly List<(float Score, OmniLight3D Lamp, Vector3I Place)> _shining = new();
    private readonly Dictionary<Vector3I, (float Opacity, long Frame)> _shades = new();
    private readonly List<Vector3I> _gone = new();
    private long _lampFrame;
    private bool _lampsFound;

    /// <summary>How many lamps cast shadows this frame, for the scripted runs' print line.</summary>
    public int LampShadows { get; private set; }
    /// <summary>How many lamps shine this frame.</summary>
    public int LampsLit { get; private set; }

    /// <summary>
    /// The most lamps that cast shadows at once. None on the compatibility renderer (it draws each one's shadow
    /// at full cost every frame) or with the sun's shadows turned off in the Options.
    /// </summary>
    private int ShadowedLamps => !_full || GameSettings.Shadows == ShadowQuality.Off ? 0 : GameSettings.Lighting switch
    {
        LightingQuality.Ultra => 12,
        LightingQuality.High => 8,
        LightingQuality.Medium => 4,
        _ => 0,
    };

    /// <summary>
    /// How much brighter than they are drawn lava and crystal glow (see <see cref="TerrainMaterials.SetGlowGain"/>):
    /// on the full renderer enough to bloom and, with traced light, to light the rock round them.
    /// </summary>
    public float GlowGain => _full ? 1.9f : 1f;

    /// <summary>
    /// How far the water follows the view it mirrors to find the land in it (see <see cref="TerrainMaterials.SetMirror"/>):
    /// steps, by Lighting quality; none at Low, where it mirrors the sky alone, as it does on the compatibility renderer.
    /// </summary>
    public int WaterMirrorSteps => !_full ? 0 : GameSettings.Lighting switch
    { LightingQuality.Ultra => 40, LightingQuality.High => 26, LightingQuality.Medium => 14, _ => 0 };

    /// <summary>The lamps and the traced light, for the scripted runs' print line.</summary>
    public string Describe() => $"lamps={LampsLit} lamp_shadows={LampShadows} trace_refreshes={TraceRefreshes} water_mirror={WaterMirrorSteps} {DescribeGrade()} {DescribeFocus()}";

    /// <summary>
    /// How a lamp's shadow is drawn: on two half-spheres, a third of the work of the six faces of a cube and from
    /// the camera's height as good to look at; at Ultra on the cube, which is exact.
    /// </summary>
    private static OmniLight3D.ShadowMode LampShadowMode =>
        GameSettings.Lighting == LightingQuality.Ultra ? OmniLight3D.ShadowMode.Cube : OmniLight3D.ShadowMode.DualParaboloid;

    private void NoteLamp(Node node)
    {
        if (node is not OmniLight3D lamp || !_lampIds.Add(lamp.GetInstanceId())) return;
        _lamps.Add(lamp);
        lamp.OmniShadowMode = LampShadowMode;
        lamp.ShadowBias = 0.08f;
        lamp.ShadowNormalBias = 1.6f;
        lamp.ShadowBlur = 1.4f;
        // Lamplight hangs in the night's haze a little more than the sun does.
        lamp.LightVolumetricFogEnergy = 1.6f;
    }

    private void UpdateLamps(float delta)
    {
        if (!_lampsFound)
        {
            _lampsFound = true;
            foreach (var node in GetParent().FindChildren("*", "OmniLight3D", true, false)) NoteLamp(node);
        }
        _lampFrame++;
        int most = ShadowedLamps;
        var mode = LampShadowMode;
        var focus = _rig.GlobalPosition;
        // Shadows matter where the player is looking: past a few screens from there a lamp is a glow at most.
        float reach = Mathf.Max(45f, _rig.Camera.GlobalPosition.DistanceTo(focus) * 2.2f);
        _shining.Clear();
        for (int i = _lamps.Count - 1; i >= 0; i--)
        {
            var lamp = _lamps[i];
            if (!IsInstanceValid(lamp))
            {
                _lamps.RemoveAt(i);
                continue;
            }
            if (lamp.OmniShadowMode != mode) lamp.OmniShadowMode = mode;
            if (!lamp.IsInsideTree() || !lamp.IsVisibleInTree() || lamp.LightEnergy < 0.05f)
            {
                if (lamp.ShadowEnabled) lamp.ShadowEnabled = false;
                continue;
            }
            var at = lamp.GlobalPosition;
            float d2 = at.DistanceSquaredTo(focus);
            var place = new Vector3I(Mathf.RoundToInt(at.X * 4f), Mathf.RoundToInt(at.Y * 4f), Mathf.RoundToInt(at.Z * 4f));
            float score = d2 > reach * reach ? 0f : lamp.LightEnergy * lamp.OmniRange / (d2 + 60f);
            if (_shades.TryGetValue(place, out var held) && held.Opacity > 0.5f) score *= LampHold;
            _shining.Add((score, lamp, place));
        }
        LampsLit = _shining.Count;
        _shining.Sort((a, b) => b.Score.CompareTo(a.Score));
        int shadowed = 0;
        for (int i = 0; i < _shining.Count; i++)
        {
            var (score, lamp, place) = _shining[i];
            bool wanted = i < most && score > 0f;
            // A place seen for the first time is a light that has only just appeared: its shadow comes with it.
            float opacity = _shades.TryGetValue(place, out var shade) ? shade.Opacity : wanted ? 1f : 0f;
            opacity = Mathf.MoveToward(opacity, wanted ? 1f : 0f, delta / LampFade);
            _shades[place] = (opacity, _lampFrame);
            bool casts = opacity > 0.01f;
            if (lamp.ShadowEnabled != casts) lamp.ShadowEnabled = casts;
            if (casts)
            {
                lamp.ShadowOpacity = opacity;
                shadowed++;
            }
        }
        LampShadows = shadowed;
        if (_shades.Count > _shining.Count)
        {
            _gone.Clear();
            foreach (var (place, shade) in _shades)
                if (shade.Frame != _lampFrame) _gone.Add(place);
            foreach (var place in _gone) _shades.Remove(place);
        }
    }
}
