using Godot;
using Rts.Sim;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The omens of the waking as they look (see <see cref="OmenSystem"/>): a falling star is a burning ball streaking
/// down the sky with a long fiery trail for the seconds before it lands, lighting the ground under it, then a flash
/// where it strikes. (The eclipse darkens the sky in <see cref="WorldLighting"/>.)
/// </summary>
public partial class Ambience
{
    /// <summary>Seconds the flash where a star struck takes to fade.</summary>
    private const float StarFlashSeconds = 2.5f;
    /// <summary>
    /// Where a star starts its fall from, in blocks from where it lands, as the camera looks when it is first seen: high
    /// in the sky, off to the right and a little beyond, so it streaks down across the view.
    /// </summary>
    private static readonly Vector3 StarFrom = new(55f, 75f, 15f);

    private MeshInstance3D? _starBall, _starTrail;
    private OmniLight3D? _starLight;
    private int _starSeen = -1;
    private Vector3 _starFrom;
    private float _starTime, _starFlash;

    private void MakeStar()
    {
        var fire = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1f, 0.85f, 0.55f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.6f, 0.25f),
            EmissionEnergyMultiplier = 6f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _starBall = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.6f * Bs, Height = 3.2f * Bs, RadialSegments = 12, Rings = 6 },
            MaterialOverride = fire, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false,
        };
        AddChild(_starBall);
        var trail = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1f, 0.55f, 0.2f, 0.75f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.45f, 0.15f),
            EmissionEnergyMultiplier = 3f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _starTrail = new MeshInstance3D { Mesh = new ImmediateMesh(), MaterialOverride = trail, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_starTrail);
        _starLight = new OmniLight3D { LightColor = new Color(1f, 0.6f, 0.3f), OmniRange = 40f * Bs, LightEnergy = 0f, ShadowEnabled = false, Visible = false };
        AddChild(_starLight);
    }

    /// <summary>The star still falling (or just landed) to draw, if any.</summary>
    private void UpdateFallingStar(float delta)
    {
        Omen? falling = null;
        foreach (var o in _sim.Omens.Past)
            if (o.LandsAt >= 0 && !o.Landed) falling = o;
        if (falling == null && _starSeen < 0 && _starFlash <= 0f) return;
        if (_starBall == null) MakeStar();
        if (falling != null)
        {
            if (falling.Index != _starSeen)
            {
                _starSeen = falling.Index;
                _starTime = 0f;
                var basis = _rig.Camera.GlobalTransform.Basis;
                var right = new Vector3(basis.X.X, 0f, basis.X.Z).Normalized();
                var ahead = new Vector3(-basis.Z.X, 0f, -basis.Z.Z).Normalized();
                _starFrom = (right * StarFrom.X + Vector3.Up * StarFrom.Y + ahead * StarFrom.Z) * Bs;
            }
            _starTime += delta;
            float span = (falling.LandsAt - falling.Tick) / (float)Simulation.TicksPerSecond;
            // The rules' clock, smoothed between ticks by the time drawn since; held while the game is paused.
            float ticks = (_sim.Tick - falling.Tick) / (float)Simulation.TicksPerSecond;
            float t = Mathf.Clamp(Mathf.Max(ticks, Mathf.Min(_starTime, ticks + 0.05f)) / span, 0f, 1f);
            var foot = new Vector3(falling.X + 0.5f, falling.Y, falling.Z + 0.5f) * Bs;
            var from = foot + _starFrom;
            var at = from.Lerp(foot, t * t * 0.4f + t * 0.6f);
            _starBall!.GlobalPosition = at;
            _starBall.Visible = true;
            var mesh = (ImmediateMesh)_starTrail!.Mesh;
            mesh.ClearSurfaces();
            mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
            var back = (from - foot).Normalized();
            // A trail that thins out behind it.
            for (int k = 0; k < 6; k++)
                Ribbon(mesh, at + back * (k * 5f) * Bs, at + back * ((k + 1) * 5f + 0.5f) * Bs, (2.6f - k * 0.4f) * Bs);
            mesh.SurfaceEnd();
            _starTrail.Visible = true;
            _starLight!.GlobalPosition = at;
            _starLight.LightEnergy = 2f + 4f * t;
            _starLight.Visible = true;
            _starFlash = 1f;
            return;
        }
        // Landed: a flash where it struck, fading.
        if (_starSeen >= 0)
        {
            var o = _sim.Omens.Past[_starSeen];
            _starLight!.GlobalPosition = new Vector3(o.X + 0.5f, o.Y + 2f, o.Z + 0.5f) * Bs;
            _starSeen = -1;
            _starBall!.Visible = false;
            _starTrail!.Visible = false;
            _flash = Mathf.Max(_flash, 0.6f);
        }
        _starFlash = Mathf.MoveToward(_starFlash, 0f, delta / StarFlashSeconds);
        _starLight!.LightEnergy = 8f * _starFlash;
        _starLight.Visible = _starFlash > 0f;
    }
}
