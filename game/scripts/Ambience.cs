using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The life of the world, for the look only (the rules are in <see cref="Conditions"/>): flames on torches
/// and campfires (out in a storm, and smoking), smoke from chimneys and, morning and evening, from the roofs
/// of houses, the glow of lava, fireflies and mist over the swamp, bubbles and a sickly haze over poison bog, stars at night, and rain that falls around
/// the camera. Trees sway and the ground gets wet through the terrain shader
/// (<see cref="TerrainMaterials.SetWeather"/>). Everything moves on the graphics card from the time and a
/// few numbers per instance, so it costs the main thread little: the lists of flames and smoke are rebuilt a
/// few times a second, and the lights are moved to the nearest sources each frame.
///
/// Flames, smoke and lava lights only show where the player can see (see <see cref="FogOfWar"/>), and the
/// fireflies, the mist and the bog's bubbles and haze only on ground the player has seen.
/// </summary>
public partial class Ambience : Node3D
{
    private const float Bs = ChunkMesher.BlockSize;
    /// <summary>The most flame and lava lights that shine at once, at the sources nearest the camera.</summary>
    private const int MaxFireLights = 12;
    /// <summary>Puffs of smoke rising from each chimney at once.</summary>
    private const int PuffsPerSource = 10;
    private const int RainDrops = 5000;
    private const int Stars = 700;
    private const float StarDistance = 640f;
    /// <summary>Where the wind blows to (x, z) on a day with no gale.</summary>
    internal static readonly Vector2 CalmWind = new Vector2(0.8f, 0.45f).Normalized();
    /// <summary>
    /// Where the wind blows to (x, z) now: in a gale (and as one rolls in), where the rules' gale blows to
    /// (<see cref="Conditions.WindTo"/>), so the trees, smoke, clouds and leaves all show which way the shots ride;
    /// otherwise <see cref="CalmWind"/>. It turns round smoothly.
    /// </summary>
    internal static Vector2 WindTo { get; private set; } = CalmWind;
    private const int Gusts = 900;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private CameraRig _rig = null!;
    private WorldLighting _lighting = null!;
    private TerrainMaterials _terrain = null!;

    private MultiMeshInstance3D _flames = null!, _smoke = null!, _rain = null!, _stars = null!, _flies = null!, _gusts = null!;
    private ShaderMaterial _flameMat = null!, _smokeMat = null!, _rainMat = null!, _starMat = null!, _flyMat = null!, _mistMat = null!, _gustMat = null!;
    private bool _windSet;
    private readonly List<MeshInstance3D> _mist = new();
    // Poison bog (issue #78): bubbles that swell and pop, and a low haze over it.
    private MultiMeshInstance3D? _bubbles;
    private ShaderMaterial? _bogHazeMat;
    private readonly List<OmniLight3D> _fireLights = new();
    private readonly List<(Vector3 At, float Size, float Seed)> _fires = new();
    private readonly List<(Vector3 At, float Amount, float Seed)> _chimneys = new();
    private readonly List<(float Distance, Vector3 At, float Range, float Seed, bool Lava)> _nearFires = new();
    private readonly List<Vector3> _lava = new();
    private double _rebuild;
    private float _wet = -1, _mud = -1; // -1 until the first frame, which starts them where the rules say
    private float _flash, _nextFlash = 4f;
    // Lightning (the rules' bolts, LightningSystem): the bolt drawn, how long ago it fell, and the latest one seen.
    private MeshInstance3D _bolt = null!, _rodSpikes = null!;
    private int _boltCount;
    private float _boltAge;
    private long _lastBolt = -1;
    private readonly List<Vector3> _rods = new();
    // Wells (FireSystem's bucket chains): water in the stone ring, and a timber winch frame with its bucket over it.
    private MeshInstance3D _wellWater = null!, _wellFrames = null!;
    private readonly List<(Vector3 Top, float SizeX, float SizeZ)> _wells = new();
    private readonly Random _random = new(1);

    public void Init(Simulation sim, FogOfWar fog, CameraRig rig, WorldLighting lighting, TerrainMaterials terrain)
    {
        (_sim, _fog, _rig, _lighting, _terrain) = (sim, fog, rig, lighting, terrain);

        _flameMat = new ShaderMaterial { Shader = new Shader { Code = FlameCode } };
        _flames = Instances(new QuadMesh { Size = new Vector2(1f, 1f), CenterOffset = new Vector3(0, 0.5f, 0) }, _flameMat);
        _smokeMat = new ShaderMaterial { Shader = new Shader { Code = SmokeCode } };
        _smoke = Instances(new BoxMesh { Size = Vector3.One * 0.3f }, _smokeMat);
        _rainMat = new ShaderMaterial { Shader = new Shader { Code = RainCode } };
        _rain = Instances(new BoxMesh { Size = new Vector3(0.012f, 0.35f, 0.012f) }, _rainMat);
        _gustMat = new ShaderMaterial { Shader = new Shader { Code = GustCode } };
        _gusts = Instances(new BoxMesh { Size = new Vector3(1f, 0.03f, 0.03f) }, _gustMat);
        _starMat = new ShaderMaterial { Shader = new Shader { Code = StarCode } };
        _stars = Instances(new BoxMesh { Size = Vector3.One * 2.2f }, _starMat);
        _flyMat = new ShaderMaterial { Shader = new Shader { Code = FireflyCode } };
        _flies = Instances(new BoxMesh { Size = Vector3.One * 0.08f }, _flyMat);
        _terrain.Track(_flyMat);

        for (int i = 0; i < MaxFireLights; i++)
        {
            var l = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.22f), OmniAttenuation = 1.3f, ShadowEnabled = false, Visible = false };
            AddChild(l);
            _fireLights.Add(l);
        }
        var boltMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.86f, 0.92f, 1f),
            EmissionEnabled = true,
            Emission = new Color(0.7f, 0.82f, 1f),
            EmissionEnergyMultiplier = 4f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        _bolt = new MeshInstance3D { Mesh = new ImmediateMesh(), MaterialOverride = boltMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        AddChild(_bolt);
        var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.26f), Metallic = 0.8f, Roughness = 0.35f };
        _rodSpikes = new MeshInstance3D { Mesh = new ImmediateMesh(), MaterialOverride = ironMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_rodSpikes);
        var waterMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.36f, 0.55f), Roughness = 0.1f, Metallic = 0.2f };
        _wellWater = new MeshInstance3D { Mesh = new ImmediateMesh(), MaterialOverride = waterMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_wellWater);
        var timberMat = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.3f, 0.17f), Roughness = 0.9f };
        _wellFrames = new MeshInstance3D { Mesh = new ImmediateMesh(), MaterialOverride = timberMat };
        AddChild(_wellFrames);
        PlaceRain();
        PlaceGusts();
        PlaceStars();
        FindLava();
        PlaceSwamp();
        PlaceBog();
        PlaceDuskMist();
        Rebuild();
    }

    private MultiMeshInstance3D Instances(Mesh mesh, Material material)
    {
        if (mesh is PrimitiveMesh primitive) primitive.Material = material;
        else mesh.SurfaceSetMaterial(0, material);
        var node = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseCustomData = true,
                Mesh = mesh,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Everything here moves in the shader, away from where the instances are, so never cull it.
            CustomAabb = new Aabb(new Vector3(-1e4f, -1e4f, -1e4f), new Vector3(2e4f, 2e4f, 2e4f)),
        };
        AddChild(node);
        return node;
    }

    /// <summary>Once a frame, after <see cref="WorldLighting.UpdateFrame"/>.</summary>
    public void UpdateFrame(float delta)
    {
        UpdateWind(delta);
        var look = _lighting.Look;
        var light = _lighting.Light;
        float hour = _lighting.Hour;
        float dark = light.Lanterns; // 0 by day, 1 at night
        _rebuild -= delta;
        if (_rebuild <= 0)
        {
            _rebuild = 0.25;
            Rebuild();
        }

        // Wet ground: the first rain darkens it in a few seconds; it then stays as wet as the rules say the ground
        // is (Conditions.Wetness), so a muddy field still shines after the rain has passed.
        float wetTarget = Mathf.Max(look.Rain > 0.15f ? Mathf.Min(1f, look.Rain * 1.4f) : 0f, _sim.Conditions.Wetness * 0.006f);
        if (_wet < 0) _wet = wetTarget;
        _wet = Mathf.MoveToward(_wet, wetTarget, delta * (wetTarget > _wet ? 0.15f : 0.02f));
        // Mud on soft ground from damp on, thickest when soaked through.
        float mudTarget = Mathf.Clamp((_sim.Conditions.Wetness - Conditions.DampFrom) / (float)(100 - Conditions.DampFrom), 0f, 1f);
        if (_mud < 0) _mud = mudTarget;
        _mud = Mathf.MoveToward(_mud, mudTarget, delta * 0.05f);
        _terrain.SetWeather(look.Wind, _wet, _mud);
        _terrain.SetNight(_lighting.Light.Lanterns);
        _terrain.SetGlowGain(_lighting.GlowGain);
        _terrain.SetSky(light.SkyTop, light.SkyHorizon, light.Ambient, light.AmbientEnergy,
            light.Sun, Mathf.Clamp(light.SunEnergy, 0f, 1f) * (1f - dark));
        _terrain.SetMirror(_lighting.WaterMirrorSteps);

        var wind = new Vector3(WindTo.X, 0, WindTo.Y);
        foreach (var m in new[] { _smokeMat, _rainMat, _flameMat })
        {
            m.SetShaderParameter("wind_dir", WindTo);
            m.SetShaderParameter("wind", look.Wind);
        }
        _flameMat.SetShaderParameter("glow", 1.1f + 0.9f * dark);
        float bright = Mathf.Clamp(light.SunEnergy * 0.5f + light.AmbientEnergy * 0.6f, 0.15f, 1.2f);
        // Smoke is drawn unlit: by night it takes the colour of the moonlit air, and is no brighter than the roofs it rises from.
        var smoke = new Color(0.78f, 0.78f, 0.8f) * bright;
        _smokeMat.SetShaderParameter("tint", smoke.Lerp(light.Ambient * (0.62f * bright), light.Lanterns));
        _rainMat.SetShaderParameter("amount", look.Rain);
        _rainMat.SetShaderParameter("tint", new Color(0.7f, 0.78f, 0.9f) * Mathf.Clamp(bright + 0.25f, 0.35f, 1.1f));
        // A gale's gusts: pale streaks racing low over the ground with the wind.
        float gust = Mathf.SmoothStep(1.02f, 1.25f, look.Wind);
        _gustMat.SetShaderParameter("amount", gust);
        _gustMat.SetShaderParameter("wind_dir", WindTo);
        _gustMat.SetShaderParameter("tint", new Color(0.92f, 0.93f, 0.9f) * Mathf.Clamp(bright + 0.2f, 0.3f, 1.1f));
        _gusts.Visible = gust > 0.01f;
        if (_gusts.Visible)
        {
            float scale = Mathf.Max(1f, _rig.Distance / 45f);
            var at = _rig.GlobalPosition;
            _gusts.GlobalPosition = new Vector3(Mathf.Snapped(at.X, 1f), at.Y, Mathf.Snapped(at.Z, 1f));
            _gusts.Scale = Vector3.One * scale;
        }
        _rain.Visible = look.Rain > 0.01f;
        if (_rain.Visible)
        {
            // A box of rain around the camera's focus, scaled up as the camera pulls back.
            float scale = Mathf.Max(1f, _rig.Distance / 45f);
            var at = _rig.GlobalPosition;
            _rain.GlobalPosition = new Vector3(Mathf.Snapped(at.X, 1f), at.Y - 6f * scale, Mathf.Snapped(at.Z, 1f));
            _rain.Scale = Vector3.One * scale;
        }

        // Stars: bright on a clear night, gone behind cloud and by day.
        float starAmount = Mathf.Clamp((dark - 0.3f) / 0.7f, 0f, 1f) * (1f - look.Cloud);
        _stars.Visible = starAmount > 0.01f;
        _starMat.SetShaderParameter("amount", starAmount);
        if (_stars.Visible) _stars.GlobalPosition = _rig.Camera.GlobalPosition;

        // The swamp: fireflies on clear nights, mist at night and in the morning (as in the rules).
        float flies = dark * (1f - look.Rain) * (1f - 0.6f * look.Wind);
        _flyMat.SetShaderParameter("amount", flies);
        _flies.Visible = flies > 0.01f && _flies.Multimesh.InstanceCount > 0;
        float mist = MistAt(_lighting.Cycle.On ? hour : -1f);
        _mistMat?.SetShaderParameter("amount", Mathf.Max(mist, look.Mist * 0.7f));
        _mistMat?.SetShaderParameter("tint", light.Haze.Lightened(0.25f));
        foreach (var m in _mist) m.Visible = mist > 0.01f || look.Mist > 0.01f;

        // Poison bog: its haze lies thicker at night and in the mist, and stirs more in the wind.
        _bogHazeMat?.SetShaderParameter("amount", 0.5f + 0.35f * Mathf.Max(dark, look.Mist));

        // The dusk tree: purple mist about its roots and a cold cyan glow, deeper at night, gone once it falls.
        if (_duskMistMat != null)
        {
            bool stands = !_sim.DuskTree.Razed;
            _duskMistMat.SetShaderParameter("amount", 0.75f + 0.5f * dark);
            foreach (var m in _duskMist) m.Visible = stands;
            if (_duskLight != null)
            {
                _duskLight.Visible = stands && dark > 0.05f;
                _duskLight.LightEnergy = 1.6f * dark;
            }
        }

        // Lightning in a storm: a white flash now and then.
        if (look.Rain > 0.85f && look.Cloud > 0.9f)
        {
            _nextFlash -= delta;
            if (_nextFlash <= 0)
            {
                _flash = 1f;
                _nextFlash = 5f + (float)_random.NextDouble() * 12f;
            }
        }
        UpdateBolt(delta);
        UpdateFallingStar(delta);
        _flash = Mathf.MoveToward(_flash, 0f, delta * 6f);
        _lighting.Flash = _flash > 0.5f || (_flash > 0.2f && _flash < 0.3f) ? _flash : 0f;

        UpdateFireLights(dark);
    }

    /// <summary>Ticks a bolt of lightning shows.</summary>
    private const int BoltTicks = 7;

    /// <summary>
    /// A bolt the rules struck (see <see cref="LightningSystem"/>) on ground the player sees: a jagged white line from
    /// the clouds down to what it hit, and a flash of the whole sky.
    /// </summary>
    private void UpdateBolt(float delta)
    {
        // Every bolt the player sees that fell in the last few ticks of the rules' clock (so a paused game keeps
        // them), drawn again whenever that set changes. A new one flashes the sky.
        var recent = _sim.Lightning.Recent;
        long now = _sim.Tick, newest = -1;
        int shown = 0;
        foreach (var s in recent)
            if (now - s.Tick >= 0 && now - s.Tick < BoltTicks && _fog.Sees(s.X, s.Z))
            {
                shown++;
                newest = Math.Max(newest, s.Tick);
            }
        if (newest != _lastBolt || shown != _boltCount)
        {
            if (newest > _lastBolt)
            {
                _flash = 1f;
                _boltAge = 0f;
                _nextFlash = Mathf.Max(_nextFlash, 3f);
            }
            _lastBolt = newest;
            _boltCount = shown;
            var mesh = (ImmediateMesh)_bolt.Mesh;
            mesh.ClearSurfaces();
            if (shown > 0)
            {
                mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
                foreach (var s in recent)
                    if (now - s.Tick >= 0 && now - s.Tick < BoltTicks && _fog.Sees(s.X, s.Z)) DrawBolt(mesh, s);
                mesh.SurfaceEnd();
            }
        }
        // Flickering off for a moment just after it falls.
        _boltAge += delta;
        _bolt.Visible = shown > 0 && !(_boltAge > 0.08f && _boltAge < 0.13f);
    }

    private static void DrawBolt(ImmediateMesh mesh, Strike s)
    {
        var rng = new Random((int)(s.Tick * 31 + s.X * 7 + s.Z));
        var foot = new Vector3(s.X + 0.5f, s.Y + 1f, s.Z + 0.5f) * Bs;
        // A burst where it hit.
        Ribbon(mesh, foot + new Vector3(-1.2f, 0.1f, 0) * Bs, foot + new Vector3(1.2f, 0.1f, 0) * Bs, 0.5f * Bs);
        Ribbon(mesh, foot + new Vector3(0, 0.1f, -1.2f) * Bs, foot + new Vector3(0, 0.1f, 1.2f) * Bs, 0.5f * Bs);
        var at = foot;
        float height = 70f * Bs, step = 4f * Bs;
        var points = new List<Vector3> { at };
        while (at.Y < foot.Y + height)
        {
            at += new Vector3((float)(rng.NextDouble() - 0.5) * 3.2f * Bs, step * (0.6f + (float)rng.NextDouble() * 0.8f), (float)(rng.NextDouble() - 0.5) * 3.2f * Bs);
            points.Add(at);
        }
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Ribbon(mesh, points[i], points[i + 1], (i < 3 ? 0.6f : 0.42f) * Bs);
            // Now and then a fork off to the side, a few steps long.
            if (i > 2 && rng.Next(4) == 0)
            {
                var from = points[i];
                for (int k = 0; k < 3; k++)
                {
                    var to = from + new Vector3((float)(rng.NextDouble() - 0.5) * 4f * Bs, -step * 0.6f, (float)(rng.NextDouble() - 0.5) * 4f * Bs);
                    Ribbon(mesh, from, to, 0.2f * Bs);
                    from = to;
                }
            }
        }
    }

    /// <summary>Two crossed strips from a to b, <paramref name="width"/> across, so the line shows from every side.</summary>
    private static void Ribbon(ImmediateMesh mesh, Vector3 a, Vector3 b, float width)
    {
        foreach (var side in new[] { new Vector3(width, 0, 0), new Vector3(0, 0, width) })
        {
            mesh.SurfaceAddVertex(a - side); mesh.SurfaceAddVertex(a + side); mesh.SurfaceAddVertex(b + side);
            mesh.SurfaceAddVertex(a - side); mesh.SurfaceAddVertex(b + side); mesh.SurfaceAddVertex(b - side);
        }
    }

    /// <summary>The iron rod on top of each lightning rod's stone post, with a ring of three prongs.</summary>
    private void DrawRods()
    {
        var mesh = (ImmediateMesh)_rodSpikes.Mesh;
        mesh.ClearSurfaces();
        if (_rods.Count == 0) return;
        mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        foreach (var top in _rods)
        {
            Box(mesh, top + new Vector3(0, 0.9f * Bs, 0), new Vector3(0.12f, 1.8f, 0.12f) * Bs);
            Box(mesh, top + new Vector3(0, 0.12f * Bs, 0), new Vector3(0.5f, 0.24f, 0.5f) * Bs);
            Box(mesh, top + new Vector3(0, 1.85f * Bs, 0), new Vector3(0.06f, 0.3f, 0.06f) * Bs);
        }
        mesh.SurfaceEnd();
    }

    /// <summary>Each well: a dark pool inside its stone ring, two timber posts, the crossbar with its winch, and a bucket hanging over the water.</summary>
    private void DrawWells()
    {
        var water = (ImmediateMesh)_wellWater.Mesh;
        var frames = (ImmediateMesh)_wellFrames.Mesh;
        water.ClearSurfaces();
        frames.ClearSurfaces();
        if (_wells.Count == 0) return;
        water.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        frames.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        foreach (var (top, sx, sz) in _wells)
        {
            // The pool, sunk a little into the ring's top, with a rim of stone left round it.
            Box(water, top + new Vector3(0, 0.02f * Bs, 0), new Vector3(sx - 0.7f, 0.06f, sz - 0.7f) * Bs);
            float half = sx / 2f - 0.18f;
            foreach (float side in new[] { -half, half })
                Box(frames, top + new Vector3(side * Bs, 0.9f * Bs, 0), new Vector3(0.18f, 1.8f, 0.18f) * Bs);
            Box(frames, top + new Vector3(0, 1.72f * Bs, 0), new Vector3(sx - 0.1f, 0.14f, 0.14f) * Bs); // the crossbar
            Box(frames, top + new Vector3(0, 1.72f * Bs, 0), new Vector3(0.5f, 0.3f, 0.3f) * Bs); // the winch drum
            Box(frames, top + new Vector3(0, 1.3f * Bs, 0), new Vector3(0.04f, 0.6f, 0.04f) * Bs); // the rope
            Box(frames, top + new Vector3(0, 0.88f * Bs, 0), new Vector3(0.36f, 0.3f, 0.36f) * Bs); // the bucket
            // A little pitched roof over the frame.
            Box(frames, top + new Vector3(0, 2.0f * Bs, -0.28f * Bs), new Vector3(sx + 0.2f, 0.1f, 0.62f) * Bs);
            Box(frames, top + new Vector3(0, 2.0f * Bs, 0.28f * Bs), new Vector3(sx + 0.2f, 0.1f, 0.62f) * Bs);
            Box(frames, top + new Vector3(0, 2.1f * Bs, 0), new Vector3(sx + 0.2f, 0.12f, 0.2f) * Bs);
        }
        water.SurfaceEnd();
        frames.SurfaceEnd();
    }

    private static void Box(ImmediateMesh mesh, Vector3 c, Vector3 size)
    {
        var h = size / 2;
        Vector3[] v =
        {
            c + new Vector3(-h.X, -h.Y, -h.Z), c + new Vector3(h.X, -h.Y, -h.Z), c + new Vector3(h.X, h.Y, -h.Z), c + new Vector3(-h.X, h.Y, -h.Z),
            c + new Vector3(-h.X, -h.Y, h.Z), c + new Vector3(h.X, -h.Y, h.Z), c + new Vector3(h.X, h.Y, h.Z), c + new Vector3(-h.X, h.Y, h.Z),
        };
        int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 } };
        foreach (var f in faces)
        {
            var n = (v[f[1]] - v[f[0]]).Cross(v[f[2]] - v[f[0]]).Normalized();
            foreach (int k in new[] { f[0], f[1], f[2], f[0], f[2], f[3] })
            {
                mesh.SurfaceSetNormal(n);
                mesh.SurfaceAddVertex(v[k]);
            }
        }
    }

    /// <summary>How thick the swamp's mist is at <paramref name="hour"/> (0 to 1): it lies all night and lifts by 9:00.</summary>
    private static float MistAt(float hour)
    {
        if (hour < 0) return 0f;
        float lift = Conditions.MistEnd / 60f;
        float dusk = Conditions.DuskEnd / 60f;
        if (hour < lift - 0.5f || hour >= dusk) return 1f;
        if (hour < lift + 0.5f) return 1f - (hour - (lift - 0.5f));
        if (hour >= dusk - 1f) return hour - (dusk - 1f);
        return 0f;
    }

    // --- Flames and smoke --------------------------------------------------------------------------

    private void Rebuild()
    {
        _fires.Clear();
        _chimneys.Clear();
        _rods.Clear();
        _wells.Clear();
        bool storm = _sim.Conditions.Weather == Weather.Storm;
        float hour = _lighting.Cycle.TrueHour(_sim.Tick);
        // Cooking fires: smoke from roofs in the morning and the evening.
        bool cooking = hour is >= 6f and < 9.5f or >= 17.5f and < 22f;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.State != BuildingState.Active || !_fog.Shows(b)) continue;
            float seed = (b.Id * 0.618034f) % 1f;
            var def = b.Shape;
            if (b.Ablaze > 0) AddBuildingFire(b, def, seed); // set alight by a torch (CombatSystem.Torches.cs)
            if (def.Rod > 0)
            {
                _rods.Add(new Vector3(b.X + 0.5f, b.Y + def.WallHeight, b.Z + 0.5f) * Bs);
                continue;
            }
            if (def.Douse > 0)
            {
                _wells.Add((new Vector3(b.X + def.SizeX / 2f, b.Y + def.WallHeight, b.Z + def.SizeZ / 2f) * Bs, def.SizeX, def.SizeZ));
                continue;
            }
            if (def.Kind == BuildingKind.Light)
            {
                var top = new Vector3(b.X + def.SizeX / 2f, b.Y + def.WallHeight, b.Z + def.SizeZ / 2f) * Bs; // the middle, on bigger fire pits
                if (storm) _chimneys.Add((top, 0.35f, seed)); // put out: a wisp of smoke
                else _fires.Add((top, def.WallHeight <= 1 ? 0.75f : 0.42f, seed));
            }
            else if (def.Chimney && def.IsBase)
                _chimneys.Add((new Vector3(b.X + def.SizeX - 0.5f, b.Y + def.Height, b.Z + 0.5f) * Bs, 1f, seed));
            else if (cooking && def.Kind is BuildingKind.House or BuildingKind.TownHall)
                _chimneys.Add((new Vector3(b.X + def.SizeX / 2f, b.Y + def.Height, b.Z + def.SizeZ / 2f) * Bs, 0.7f, seed));
        }
        DrawRods();
        DrawWells();
        AddForestFires();
        // Buildings on fire: the breaches of those hit hard or by fire, the tops of those burning down, their heaps after.
        if (BuildingFlames != null)
            foreach (var flame in BuildingFlames) _fires.Add(flame);
        var mm = _flames.Multimesh;
        if (mm.InstanceCount != _fires.Count) mm.InstanceCount = _fires.Count;
        for (int i = 0; i < _fires.Count; i++)
        {
            var (at, size, seed) = _fires[i];
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), at));
            mm.SetInstanceCustomData(i, new Color(seed, size, 0, 0));
        }
        mm = _smoke.Multimesh;
        int puffs = _chimneys.Count * PuffsPerSource;
        if (mm.InstanceCount != puffs) mm.InstanceCount = puffs;
        for (int i = 0; i < puffs; i++)
        {
            var (at, amount, seed) = _chimneys[i / PuffsPerSource];
            int k = i % PuffsPerSource;
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
            // Phase, speed, how thick, and a scatter value for this puff.
            mm.SetInstanceCustomData(i, new Color((seed + k / (float)PuffsPerSource) % 1f, 0.12f + 0.03f * seed, amount, (k * 0.37f + seed) % 1f));
        }
    }

    /// <summary>
    /// The flames burning on buildings (see <see cref="CombatRenderer.BuildingFlames"/>): drawn, and lighting the
    /// night, with the rest of the fires here.
    /// </summary>
    public IReadOnlyList<(Vector3 At, float Size, float Seed)>? BuildingFlames { get; set; }

    /// <summary>The fires have changed: they are drawn anew this frame, not when the quarter second is up.</summary>
    public void RebuildSoon() => _rebuild = 0;

    /// <summary>
    /// A building set alight by a torch (see <c>CombatSystem.Torches.cs</c>): flames over its roof every other column and
    /// licking out at the eaves, taller as the fire takes hold and lower as it burns out, and thick smoke leaning off it.
    /// </summary>
    private void AddBuildingFire(Building b, BuildingDef def, float seed)
    {
        int left = b.Ablaze, whole = Rts.Sim.Units.CombatSystem.BurnSeconds * Rts.Sim.Simulation.TicksPerSecond;
        // Catching (the first 4 seconds), roaring, then dying down over the last 8.
        float age = (whole - left) / (float)Rts.Sim.Simulation.TicksPerSecond, rest = left / (float)Rts.Sim.Simulation.TicksPerSecond;
        float strength = Mathf.Clamp(Mathf.Min(0.35f + age / 4f, rest / 8f), 0.25f, 1f);
        float roof = b.Y + def.Height - 0.4f, eaves = b.Y + def.WallHeight;
        for (int dz = 0; dz < def.SizeZ; dz += 2)
        for (int dx = 0; dx < def.SizeX; dx += 2)
        {
            uint h = (uint)((b.X + dx) * 73856093 ^ (b.Z + dz) * 83492791 ^ b.Id * 19349663);
            float s = (h % 1000) / 1000f;
            bool edge = dx == 0 || dz == 0 || dx + 2 >= def.SizeX || dz + 2 >= def.SizeZ;
            // The ridge burns highest; the edges flare at the eaves.
            float y = edge ? eaves + 0.3f + s * 0.6f : roof + s * 0.4f;
            if (edge && s > 0.55f) continue;
            var at = new Vector3(b.X + dx + 0.5f + s * 0.8f, y, b.Z + dz + 0.5f + (1f - s) * 0.8f) * Bs;
            _fires.Add((at, (1.05f + 0.6f * s) * strength, (seed + s) % 1f));
        }
        if (_chimneys.Count < 300)
        {
            var top = new Vector3(b.X + def.SizeX / 2f, b.Y + def.Height + 0.6f, b.Z + def.SizeZ / 2f) * Bs;
            _chimneys.Add((top, 1.8f * strength + 0.4f, seed));
            if (def.SizeX * def.SizeZ >= 30) _chimneys.Add((top + new Vector3(def.SizeX * 0.25f, 0, -def.SizeZ * 0.2f) * Bs, 1.4f * strength + 0.3f, (seed + 0.5f) % 1f));
        }
    }

    /// <summary>The most flames of forest fires shown at once, those nearest the camera.</summary>
    private const int MaxForestFlames = 1500;
    private readonly List<(float Distance, Vector3 At, float Seed, bool Smoke)> _burning = new();

    /// <summary>
    /// Forest fires (see <see cref="Rts.Sim.World.FireSystem"/>): a big flame on each burning block of a tree the player
    /// can see that is open to the air on top or at a side, and smoke from some of them.
    /// </summary>
    private void AddForestFires()
    {
        if (_sim.Fire.Count == 0) return;
        var w = _sim.World;
        var focus = _rig.GlobalPosition;
        _burning.Clear();
        foreach (var (x, y, z) in _sim.Fire.All())
        {
            if (!_fog.Sees(x, z)) continue;
            bool open = !BlockInfo.IsSolid(w.Get(x, y + 1, z)) || !BlockInfo.IsSolid(w.Get(x + 1, y, z)) || !BlockInfo.IsSolid(w.Get(x - 1, y, z))
                || !BlockInfo.IsSolid(w.Get(x, y, z + 1)) || !BlockInfo.IsSolid(w.Get(x, y, z - 1));
            if (!open) continue;
            var at = new Vector3(x + 0.5f, y + 0.6f, z + 0.5f) * Bs;
            uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791);
            _burning.Add((at.DistanceSquaredTo(focus), at, (h % 1000) / 1000f, h % 7 == 0 && !BlockInfo.IsSolid(w.Get(x, y + 1, z))));
        }
        _burning.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (int i = 0; i < _burning.Count && i < MaxForestFlames; i++)
        {
            var (_, at, seed, smoke) = _burning[i];
            _fires.Add((at, 0.95f + 0.25f * seed, seed));
            if (smoke && _chimneys.Count < 300) _chimneys.Add((at + new Vector3(0, 0.4f, 0), 1.3f, seed));
        }
    }

    private void UpdateFireLights(float dark)
    {
        var focus = _rig.GlobalPosition;
        // On the full renderer lava throws its glow further up the rock round it.
        bool hot = _lighting.GlowGain > 1f;
        _nearFires.Clear();
        if (dark > 0.02f)
        {
            // A torch's or a fire pit's light hangs over its flame: where lamps cast shadows (see WorldLighting's
            // lamps), what holds the fire then shades only the ground right under it, not the whole town.
            foreach (var (at, size, seed) in _fires)
                _nearFires.Add((at.DistanceSquaredTo(focus), at + new Vector3(0, size > 0.9f ? 0.25f : 0.7f, 0), size > 0.6f ? 6.5f : 5.2f, seed, false));
            foreach (var at in _lava)
            {
                float d = at.DistanceSquaredTo(focus);
                if (d < 120f * 120f && _fog.Sees((int)(at.X / Bs), (int)(at.Z / Bs)))
                    _nearFires.Add((d, at + new Vector3(0, hot ? 0.5f : 0f, 0), (Lights.LavaLight + 2) * Bs * (hot ? 3f : 2f), at.X * 0.37f % 1f, true));
            }
            _nearFires.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }
        float t = (float)Time.GetTicksMsec() / 1000f;
        for (int i = 0; i < _fireLights.Count; i++)
        {
            var l = _fireLights[i];
            l.Visible = i < _nearFires.Count && _nearFires[i].Distance < 100f * 100f;
            if (!l.Visible) continue;
            var f = _nearFires[i];
            l.Position = f.At;
            l.OmniRange = f.Range;
            float flicker = f.Lava
                ? 0.9f + 0.1f * Mathf.Sin(t * 1.3f + f.Seed * 20f)
                : 0.8f + 0.12f * Mathf.Sin(t * 13f + f.Seed * 40f) + 0.08f * Mathf.Sin(t * 7.3f + f.Seed * 9f);
            l.LightColor = f.Lava ? new Color(1f, 0.38f, 0.12f) : new Color(1f, 0.58f, 0.24f);
            // On the full renderer, where the lamps cast shadows and much of a fire's light is stopped by what stands
            // round it, fires burn brighter, a fire pit more than a torch.
            l.LightEnergy = (f.Lava ? hot ? 2.6f : 1.3f : !hot ? 1.8f : f.Range > 6f ? 3f : 2.4f) * dark * flicker;
        }
    }

    /// <summary>Groups the lava on the surface into a light every few columns.</summary>
    private void FindLava()
    {
        var w = _sim.World;
        var cells = new SortedDictionary<(int, int), (Vector3 Sum, int N)>();
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
            for (int y = w.SizeY - 1; y >= 1; y--)
            {
                var t = w.Get(x, y, z);
                if (t == BlockType.Air) continue;
                if (t == BlockType.Lava)
                {
                    var key = (x / 6, z / 6);
                    var (sum, n) = cells.TryGetValue(key, out var v) ? v : (Vector3.Zero, 0);
                    cells[key] = (sum + new Vector3(x + 0.5f, y + 1.6f, z + 0.5f) * Bs, n + 1);
                }
                break;
            }
        foreach (var (sum, n) in cells.Values) _lava.Add(sum / n);
    }

    // --- Rain and stars ----------------------------------------------------------------------------

    private void PlaceRain()
    {
        var mm = _rain.Multimesh;
        mm.InstanceCount = RainDrops;
        var r = new Random(7);
        for (int i = 0; i < RainDrops; i++)
        {
            var at = new Vector3((float)r.NextDouble() * 70f - 35f, 0, (float)r.NextDouble() * 70f - 35f);
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble(), 0));
        }
    }

    private void PlaceGusts()
    {
        var mm = _gusts.Multimesh;
        mm.InstanceCount = Gusts;
        var r = new Random(13);
        for (int i = 0; i < Gusts; i++)
        {
            var at = new Vector3((float)r.NextDouble() * 70f - 35f, 0, (float)r.NextDouble() * 70f - 35f);
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble()));
        }
    }

    /// <summary>
    /// Turns <see cref="WindTo"/> toward where the wind blows now: a gale's quarter while one blows or rolls in (the last
    /// half hour before, as the sky turns), else the calm day's breeze.
    /// </summary>
    private void UpdateWind(float delta)
    {
        var c = _sim.Conditions;
        var cycle = _lighting.Cycle;
        bool gale = cycle.Weather == Weather.Gale
            || (cycle.On && cycle.WeatherOverride == null && c.Next == Weather.Gale && c.ChangesAt - _sim.Tick < DayCycle.FadeTicks);
        var target = CalmWind;
        if (gale)
        {
            var (x, z) = c.WindTo;
            target = new Vector2(x, z).Normalized();
        }
        if (!_windSet)
        {
            WindTo = target;
            _windSet = true;
            return;
        }
        float turn = WindTo.AngleTo(target), step = delta * 0.5f;
        WindTo = WindTo.Rotated(Mathf.Clamp(turn, -step, step)).Normalized();
    }

    private void PlaceStars()
    {
        var mm = _stars.Multimesh;
        mm.InstanceCount = Stars;
        var r = new Random(11);
        for (int i = 0; i < Stars; i++)
        {
            // Spread evenly over the sky above the horizon.
            float y = 0.05f + (float)r.NextDouble() * 0.95f;
            float a = (float)r.NextDouble() * Mathf.Tau;
            float s = Mathf.Sqrt(1f - y * y);
            var dir = new Vector3(Mathf.Cos(a) * s, y, Mathf.Sin(a) * s);
            float size = 0.5f + 0.9f * (float)Math.Pow(r.NextDouble(), 4);
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), dir * StarDistance));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), (float)r.NextDouble(), 0, 0));
        }
    }

    // --- The swamp ---------------------------------------------------------------------------------

    private void PlaceSwamp()
    {
        var map = _sim.Map;
        var w = _sim.World;
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxZ = -1;
        long ySum = 0, n = 0;
        var columns = new List<(int X, int Z)>();
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
        {
            if (map.BiomeAt(x, z) != Biome.Swamp) continue;
            columns.Add((x, z));
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
        }
        if (columns.Count == 0) return;
        var r = new Random(3);
        int count = Math.Min(500, columns.Count / 4);
        var mm = _flies.Multimesh;
        mm.InstanceCount = count;
        for (int i = 0; i < count; i++)
        {
            var (x, z) = columns[r.Next(columns.Count)];
            int g = Rts.Sim.Units.Walk.GroundLevel(w, x, z);
            if (g < 0) g = RegionGenerator.WaterLevel(w.SizeY) + 1;
            ySum += g;
            n++;
            var at = new Vector3(x + (float)r.NextDouble(), g + 0.6f + 2.2f * (float)r.NextDouble(), z + (float)r.NextDouble()) * Bs;
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble(), 0));
        }

        // The mist: two sheets over the swamp, shaped by a picture of where the swamp is.
        int sx = maxX - minX + 9, sz = maxZ - minZ + 9;
        var image = Image.CreateEmpty(sx, sz, false, Image.Format.R8);
        foreach (var (x, z) in columns) image.SetPixel(x - minX + 4, z - minZ + 4, new Color(1, 1, 1));
        var mask = ImageTexture.CreateFromImage(image);
        _mistMat = new ShaderMaterial { Shader = new Shader { Code = MistCode } };
        _mistMat.SetShaderParameter("mask", mask);
        _mistMat.SetShaderParameter("mask_origin", new Vector2(minX - 4, minZ - 4) * Bs);
        _mistMat.SetShaderParameter("mask_size", new Vector2(sx, sz) * Bs);
        _terrain.Track(_mistMat);
        float ground = n > 0 ? (float)ySum / n : RegionGenerator.WaterLevel(w.SizeY) + 1;
        for (int k = 0; k < 3; k++)
        {
            var plane = new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(sx, sz) * Bs, Material = _mistMat },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3((minX - 4 + sx / 2f) * Bs, (ground + 0.4f + 0.9f * k) * Bs, (minZ - 4 + sz / 2f) * Bs),
                Visible = false,
            };
            AddChild(plane);
            _mist.Add(plane);
        }
    }

    // --- Poison bog ---------------------------------------------------------------------------------

    /// <summary>The most bubbles on the bog at once, and how many columns of bog there are to each.</summary>
    private const int MostBubbles = 1600, BogColumnsPerBubble = 1;

    /// <summary>
    /// Poison bog (<see cref="BlockType.Bog"/>, issue #78) gets a look beyond its colour: bubbles that swell
    /// on its surface and pop, each on its own beat, and a low sickly-green haze shaped by where the bog is.
    /// Both show only on ground the player has seen.
    /// </summary>
    private void PlaceBog()
    {
        var w = _sim.World;
        var columns = new List<(int X, int Y, int Z)>();
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxZ = -1;
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
        {
            int g = Rts.Sim.Units.Walk.GroundLevel(w, x, z);
            if (g <= 0 || w.Get(x, g - 1, z) != BlockType.Bog) continue;
            columns.Add((x, g, z));
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
        }
        if (columns.Count == 0) return;

        var mat = new ShaderMaterial { Shader = new Shader { Code = BubbleCode } };
        _terrain.Track(mat);
        _bubbles = Instances(new SphereMesh { Radius = 0.11f, Height = 0.11f, IsHemisphere = true, RadialSegments = 8, Rings = 3 }, mat);
        var r = new Random(5);
        int count = Math.Min(MostBubbles, Math.Max(1, columns.Count / BogColumnsPerBubble));
        var mm = _bubbles.Multimesh;
        mm.InstanceCount = count;
        for (int i = 0; i < count; i++)
        {
            var (x, g, z) = columns[r.Next(columns.Count)];
            float fx = x + 0.15f + 0.7f * (float)r.NextDouble(), fz = z + 0.15f + 0.7f * (float)r.NextDouble();
            var at = new Vector3(fx, g + ChunkRenderer.GroundDrop(fx, g, fz), fz) * Bs;
            float size = 0.6f + 0.8f * (float)r.NextDouble();
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), at));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), 0.5f + (float)r.NextDouble(), (float)r.NextDouble(), 0));
        }

        // The haze: one low sheet over the bog, shaped by a picture of where the bog is.
        int sx = maxX - minX + 7, sz = maxZ - minZ + 7;
        var image = Image.CreateEmpty(sx, sz, false, Image.Format.R8);
        long ySum = 0;
        foreach (var (x, g, z) in columns)
        {
            image.SetPixel(x - minX + 3, z - minZ + 3, new Color(1, 1, 1));
            ySum += g;
        }
        _bogHazeMat = new ShaderMaterial { Shader = new Shader { Code = MistCode } };
        _bogHazeMat.SetShaderParameter("mask", ImageTexture.CreateFromImage(image));
        _bogHazeMat.SetShaderParameter("mask_origin", new Vector2(minX - 3, minZ - 3) * Bs);
        _bogHazeMat.SetShaderParameter("mask_size", new Vector2(sx, sz) * Bs);
        _bogHazeMat.SetShaderParameter("tint", new Color(0.5f, 0.62f, 0.28f));
        _bogHazeMat.SetShaderParameter("amount", 0.6f);
        _terrain.Track(_bogHazeMat);
        float ground = (float)ySum / columns.Count;
        for (int k = 0; k < 2; k++)
        {
            AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(sx, sz) * Bs, Material = _bogHazeMat },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3((minX - 3 + sx / 2f) * Bs, (ground + 0.25f + 0.45f * k) * Bs, (minZ - 3 + sz / 2f) * Bs),
            });
        }
    }

    private ShaderMaterial? _duskMistMat;
    private readonly List<MeshInstance3D> _duskMist = new();
    private OmniLight3D? _duskLight;

    private void PlaceDuskMist()
    {
        var tree = _sim.DuskTree;
        if (!tree.Exists) return;
        const int r = 11, size = 2 * r + 1;
        var image = Image.CreateEmpty(size, size, false, Image.Format.R8);
        for (int z = 0; z < size; z++)
        for (int x = 0; x < size; x++)
        {
            float d = Mathf.Sqrt((x - r) * (x - r) + (z - r) * (z - r)) / r;
            image.SetPixel(x, z, new Color(Mathf.Clamp(1.15f - d * 1.1f, 0f, 1f), 0, 0));
        }
        var origin = new Vector2(tree.X - r + 0.5f, tree.Z - r + 0.5f) * Bs;
        _duskMistMat = new ShaderMaterial { Shader = new Shader { Code = MistCode } };
        _duskMistMat.SetShaderParameter("mask", ImageTexture.CreateFromImage(image));
        _duskMistMat.SetShaderParameter("mask_origin", origin);
        _duskMistMat.SetShaderParameter("mask_size", new Vector2(size, size) * Bs);
        _duskMistMat.SetShaderParameter("tint", new Color(0.55f, 0.32f, 0.78f));
        _terrain.Track(_duskMistMat);
        for (int k = 0; k < 3; k++)
        {
            var plane = new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(size, size) * Bs, Material = _duskMistMat },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(tree.X + 0.5f, tree.Y + 0.3f + 0.7f * k, tree.Z + 0.5f) * Bs,
            };
            AddChild(plane);
            _duskMist.Add(plane);
        }
        _duskLight = new OmniLight3D
        {
            LightColor = new Color(0.35f, 0.95f, 1f), OmniRange = 9f * Bs, OmniAttenuation = 1.5f, ShadowEnabled = false,
            Position = new Vector3(tree.X + 0.5f, tree.Y + 4f, tree.Z + 0.5f) * Bs, Visible = false,
        };
        AddChild(_duskLight);
    }

    // --- Shaders -----------------------------------------------------------------------------------

    // A pixel flame on a quad that turns to face the camera about the upright: a flickering tongue, white
    // and yellow at the heart, orange, red at the tips, brighter than white at night so it glows.
    private const string FlameCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;
uniform float glow = 1.0;
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.2;
varying float v_seed;
void vertex() {
    v_seed = INSTANCE_CUSTOM.x;
    vec3 origin = MODEL_MATRIX[3].xyz;
    vec3 cam = INV_VIEW_MATRIX[3].xyz;
    vec2 d = normalize(cam.xz - origin.xz + vec2(0.0001));
    vec3 right = vec3(d.y, 0.0, -d.x);
    // Leans with the wind toward the top.
    vec3 lean = vec3(wind_dir.x, 0.0, wind_dir.y) * wind * 0.35 * VERTEX.y;
    VERTEX = right * VERTEX.x + vec3(0.0, VERTEX.y, 0.0) + lean;
}
void fragment() {
    vec2 grid = vec2(7.0, 11.0);
    vec2 uv = (floor(UV * grid) + 0.5) / grid;
    float h = 1.0 - uv.y;
    float t = TIME * 9.0 + v_seed * 40.0;
    float flick = 0.82 + 0.12 * sin(t) + 0.08 * sin(t * 1.9 + 2.0);
    h /= flick;
    float sway = 0.09 * sin(t * 0.7 + h * 5.0) * h;
    float x = abs(uv.x - 0.5 - sway);
    float w = 0.46 * sqrt(max(0.0, 1.0 - h)) * min(1.0, 0.55 + h * 3.0);
    if (h > 1.0 || x > w) discard;
    vec3 c = x < w * 0.45 && h < 0.5 ? vec3(1.0, 0.95, 0.6) : h < 0.72 ? vec3(1.0, 0.62, 0.15) : vec3(0.95, 0.28, 0.08);
    ALBEDO = c * glow;
}
";

    // Smoke: grey puffs (small cubes, like the blocks of the world) that rise, grow, drift with the wind and
    // fade out, each a little behind the last.
    private const string SmokeCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;
uniform vec3 tint : source_color = vec3(0.6);
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.2;
varying float v_alpha;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    float ph = fract(TIME * c.y + c.x);
    float rise = ph * (3.6 - 1.8 * wind);
    vec2 drift = wind_dir * (0.25 + 2.8 * wind) * ph * ph
        + vec2(sin(ph * 6.0 + c.w * 30.0), cos(ph * 5.0 + c.w * 11.0)) * 0.12 * ph;
    float s = mix(0.6, 2.6, ph) * mix(0.7, 1.0, c.z);
    VERTEX = VERTEX * s + vec3(drift.x, rise, drift.y);
    v_alpha = smoothstep(0.0, 0.08, ph) * (1.0 - ph) * c.z;
}
void fragment() {
    ALBEDO = tint;
    ALPHA = v_alpha * 0.85;
}
";

    // Rain: thin streaks that fall through a box around the camera and start again at the top, slanting with
    // the wind. How hard it rains (amount) is how many of them fall.
    private const string RainCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float amount = 0.0;
uniform vec3 tint : source_color = vec3(0.7, 0.78, 0.9);
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.2;
const float HEIGHT = 26.0;
varying float v_alpha;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    if (c.y > amount) {
        VERTEX = vec3(0.0);
    } else {
        float fall = 13.0 + 5.0 * c.z;
        float y = HEIGHT - mod(TIME * fall + c.x * HEIGHT, HEIGHT);
        vec2 slant = wind_dir * wind * 0.45;
        VERTEX.xz += slant * VERTEX.y * 2.0 + slant * y;
        VERTEX.y += y;
    }
    v_alpha = 0.16 + 0.14 * c.z;
}
void fragment() {
    ALBEDO = tint;
    ALPHA = v_alpha;
}
";

    // A gale's gusts: thin pale streaks that race along the wind low over the ground through a box round the camera,
    // tapering at both ends and fading in and out as they come round again, bobbing a little as they go.
    private const string GustCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float amount = 0.0;
uniform vec3 tint : source_color = vec3(0.92, 0.93, 0.9);
uniform vec2 wind_dir = vec2(1.0, 0.0);
const float SIZE = 70.0;
varying float v_alpha;
varying float v_along;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    v_along = VERTEX.x;
    if (c.y > amount) {
        VERTEX = vec3(0.0);
        v_alpha = 0.0;
    } else {
        vec3 along = vec3(wind_dir.x, 0.0, wind_dir.y);
        vec3 across = vec3(-wind_dir.y, 0.0, wind_dir.x);
        float len = 1.5 + 3.5 * c.w;
        float speed = 18.0 + 14.0 * c.z;
        float d = mod(TIME * speed + c.x * SIZE, SIZE);
        float y = 0.4 + 6.5 * c.z * c.z + sin(TIME * 2.3 + c.x * 40.0) * 0.35;
        VERTEX = along * (VERTEX.x * len + d - SIZE * 0.5) + vec3(0.0, VERTEX.y + y, 0.0) + across * VERTEX.z;
        float edge = smoothstep(0.0, 8.0, d) * smoothstep(0.0, 8.0, SIZE - d);
        v_alpha = (0.14 + 0.16 * c.w) * edge * smoothstep(0.0, 0.25, amount - c.y);
    }
}
void fragment() {
    ALBEDO = tint;
    ALPHA = v_alpha * (1.0 - abs(2.0 * v_along));
}
";

    // Stars: small squares on the sky far past the world, twinkling; not hazed by the fog.
    private const string StarCode = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, fog_disabled, shadows_disabled;
uniform float amount = 0.0;
varying float v_twinkle;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    v_twinkle = 0.65 + 0.35 * sin(TIME * (1.0 + 2.5 * c.y) + c.x * 50.0);
}
void fragment() {
    float b = amount * v_twinkle;
    if (b < 0.03) discard;
    ALBEDO = vec3(0.85, 0.9, 1.0) * b * 1.6;
}
";

    // Fireflies: specks of green-gold light that wander in loops and blink, only in sight.
    private const string FireflyCode = @"
shader_type spatial;
render_mode unshaded, shadows_disabled;
uniform float amount = 0.0;
" + TerrainMaterials.FogCode + @"
varying float v_blink;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    float t = TIME * 0.5;
    VERTEX += vec3(sin(t * (0.7 + c.z) + c.x * 20.0) * 0.5, sin(t * 1.3 + c.y * 13.0) * 0.25, cos(t * (0.6 + c.y) + c.x * 17.0) * 0.5);
    v_blink = smoothstep(0.55, 1.0, sin(TIME * (1.2 + 1.5 * c.y) + c.x * 40.0) * 0.5 + 0.5);
    v_fog_xz = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
}
void fragment() {
    float b = amount * v_blink * fog_at(v_fog_xz).y;
    if (b < 0.04) discard;
    ALBEDO = vec3(0.7, 0.95, 0.12) * b * 0.9;
}
";

    // Bog bubbles: each swells out of the sludge over a few seconds, wobbles, and pops (a quick flash bigger,
    // then gone), then waits its turn again; only on ground the player has seen.
    private const string BubbleCode = @"
shader_type spatial;
render_mode shadows_disabled;
" + TerrainMaterials.FogCode + @"
varying float v_life;
varying float v_pop;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    float t = fract(TIME / (2.5 + 3.5 * c.x) + c.z);
    // Up from the surface over the first 70% of its beat, then a pop, then nothing until the next.
    float grow = smoothstep(0.0, 0.7, t);
    float pop = smoothstep(0.7, 0.76, t) * (1.0 - smoothstep(0.76, 0.8, t));
    float alive = t < 0.8 ? 1.0 : 0.0;
    float s = alive * (grow * c.y + pop * 0.5);
    VERTEX *= s;
    VERTEX.y += sin(TIME * 3.0 + c.x * 30.0) * 0.005 * grow;
    v_life = alive;
    v_pop = pop;
    v_fog_xz = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xz;
}
void fragment() {
    if (v_life < 0.5 || fog_at(v_fog_xz).x < 0.5) discard;
    vec3 sludge = vec3(0.36, 0.22, 0.4);
    vec3 sheen = vec3(0.62, 0.85, 0.35);
    // A green sheen round the edge of each bubble, brighter as it pops.
    float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0);
    ALBEDO = mix(sludge, sheen, clamp(0.15 + 0.5 * rim + 0.6 * v_pop, 0.0, 1.0));
    ROUGHNESS = 0.2;
    SPECULAR = 0.7;
}
";

    // Mist: soft drifting sheets over the swamp, shaped by the swamp's mask and gone over ground never seen.
    private const string MistCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float amount = 0.0;
uniform vec3 tint : source_color = vec3(0.8);
uniform sampler2D mask : filter_linear, repeat_disable;
uniform vec2 mask_origin;
uniform vec2 mask_size = vec2(1.0);
" + TerrainMaterials.FogCode + @"
varying vec3 v_world;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}
void vertex() {
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}
void fragment() {
    vec2 p = v_world.xz;
    float m = texture(mask, (p - mask_origin) / mask_size).r;
    vec2 drift = vec2(TIME * 0.05, TIME * 0.02);
    float n = noise(p * 0.12 + drift + v_world.y) * 0.65 + noise(p * 0.35 - drift * 1.7) * 0.35;
    float a = smoothstep(0.1, 0.9, m) * smoothstep(0.3, 0.8, n) * amount * fog_at(p).x;
    if (a < 0.01) discard;
    ALBEDO = tint;
    ALPHA = a * 0.3;
}
";
}
