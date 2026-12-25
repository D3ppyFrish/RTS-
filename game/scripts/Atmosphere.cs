using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The weather overhead, for the look only (the rules' weather is in <see cref="Conditions"/>, shown through
/// <see cref="DayCycle.WeatherLook"/>): low-poly clouds drifting with the wind high over the land, their shadows
/// sliding across the ground, buildings and units below; banks of mist rolling through the low ground at dawn and
/// in fog; flocks of birds wheeling overhead by day; and leaves blowing past in the wind.
///
/// The clouds are laid out once in a square tile a little bigger than the map, which wraps as the wind carries it.
/// The same layout is drawn into a small picture of where the clouds are (<see cref="CloudShadow"/>), and the
/// shadows are cast from it over the whole screen: a quad reads the depth of what is drawn, finds where on the
/// cloud layer the sun shines down through to each pixel, and darkens it there. So the shadows fall exactly under
/// the clouds, on everything, and cost the same however many clouds there are. The mist is a quad over the screen
/// the same way, thickest low down and in hollows, drifting in banks. Everything moves on the graphics card; the
/// main thread sets a few numbers a frame and redraws the picture only when the weather changes how many clouds
/// there are.
/// </summary>
public partial class Atmosphere : Node3D
{
    private const float Bs = ChunkMesher.BlockSize;
    /// <summary>Clouds in the tile; how many show depends on the weather.</summary>
    private const int Clouds = 60;
    /// <summary>Metres the cloud tile reaches past the map on each side, so clouds wrap out of sight.</summary>
    private const float Margin = 80f;
    /// <summary>Texels on a side of the picture of the clouds' shadows.</summary>
    private const int ShadowSize = 256;
    private const int Flocks = 5, BirdsPerFlock = 7;
    /// <summary>Metres on a side of the square around the camera the flocks keep to.</summary>
    private const float FlockTile = 260f;
    private const int Leaves = 420;
    /// <summary>Where the wind blows to (x, z): as the smoke and rain in <see cref="Ambience"/>.</summary>
    private static readonly Vector2 WindTo = new Vector2(0.8f, 0.45f).Normalized();

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private WorldLighting _lighting = null!;

    private float _tile, _cloudHeight, _seaLevel;
    private Vector2 _origin, _drift;
    private readonly List<(Vector2 Centre, float Size)> _clouds = new();
    private readonly List<(int Cloud, Vector3 Offset, Vector3 Radius)> _puffs = new();
    private MultiMeshInstance3D _cloudNode = null!;
    private ShaderMaterial _cloudMat = null!, _shadowMat = null!, _mistMat = null!, _birdMat = null!, _leafMat = null!;
    private MeshInstance3D _shadowQuad = null!, _mistQuad = null!;
    private MultiMeshInstance3D _birds = null!, _leaves = null!;
    private Image _shadowImage = null!;
    private ImageTexture _shadowTexture = null!;
    private float _bakedCover = -1f;

    public void Init(Simulation sim, CameraRig rig, WorldLighting lighting, TerrainMaterials terrain)
    {
        (_sim, _rig, _lighting) = (sim, rig, lighting);
        var w = sim.World;
        float size = Math.Max(w.SizeX, w.SizeZ) * Bs;
        _tile = size + 2 * Margin;
        _origin = new Vector2(-Margin, -Margin);
        _seaLevel = (RegionGenerator.WaterLevel(w.SizeY) + 1) * Bs;
        _cloudHeight = _seaLevel + 62f;

        LayOutClouds();
        _cloudMat = new ShaderMaterial { Shader = new Shader { Code = CloudCode }, RenderPriority = 120 };
        _cloudNode = Instances(PuffMesh(), _cloudMat, _puffs.Count);
        for (int i = 0; i < _puffs.Count; i++)
        {
            var (cloud, offset, radius) = _puffs[i];
            var mm = _cloudNode.Multimesh;
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(radius), offset));
            mm.SetInstanceCustomData(i, new Color(_clouds[cloud].Centre.X, _clouds[cloud].Centre.Y, 0f, cloud / (float)Clouds));
        }
        _cloudMat.SetShaderParameter("tile", _tile);
        _cloudMat.SetShaderParameter("origin", _origin);
        _cloudMat.SetShaderParameter("height", _cloudHeight);

        _shadowImage = Image.CreateEmpty(ShadowSize, ShadowSize, false, Image.Format.R8);
        _shadowTexture = ImageTexture.CreateFromImage(_shadowImage);
        _shadowMat = new ShaderMaterial { Shader = new Shader { Code = ShadowCode }, RenderPriority = -100 };
        _shadowMat.SetShaderParameter("cloud_map", _shadowTexture);
        _shadowMat.SetShaderParameter("tile", _tile);
        _shadowMat.SetShaderParameter("height", _cloudHeight);
        _shadowQuad = ScreenQuad(_shadowMat);

        _mistMat = new ShaderMaterial { Shader = new Shader { Code = MistCode }, RenderPriority = 110 };
        _mistMat.SetShaderParameter("base", _seaLevel + 0.4f);
        terrain.Track(_mistMat);
        _mistQuad = ScreenQuad(_mistMat);

        _birdMat = new ShaderMaterial { Shader = new Shader { Code = BirdCode } };
        _birdMat.SetShaderParameter("tile", FlockTile);
        terrain.Track(_birdMat);
        _birds = Instances(BirdMesh(), _birdMat, Flocks * BirdsPerFlock);
        PlaceBirds();

        _leafMat = new ShaderMaterial { Shader = new Shader { Code = LeafCode } };
        terrain.Track(_leafMat);
        _leaves = Instances(new QuadMesh { Size = new Vector2(0.3f, 0.2f) }, _leafMat, Leaves);
        PlaceLeaves();
    }

    /// <summary>Once a frame, after <see cref="WorldLighting.UpdateFrame"/>.</summary>
    public void UpdateFrame(float delta)
    {
        var look = _lighting.Look;
        var light = _lighting.Light;
        float hour = _lighting.Hour;
        float dark = light.Lanterns;

        // Clouds: a few fair-weather clouds on a clear day, more under a cloudy sky, the whole sky in rain.
        float cover = Mathf.Clamp(0.3f + 0.75f * look.Cloud, 0f, 1f);
        if (Mathf.Abs(cover - _bakedCover) > 0.004f) Bake(cover);
        float speed = 2.5f + 9f * look.Wind;
        _drift = (_drift + WindTo * speed * delta).PosMod(_tile);
        float grey = Mathf.SmoothStep(0.35f, 1f, look.Cloud);
        var white = new Color(1f, 0.99f, 0.97f).Lerp(new Color(0.5f, 0.53f, 0.58f), grey);
        // Lit by the sun on top and the sky's own colour underneath, so at dawn and dusk they blush and at night they are dim.
        var sky = light.SkyHorizon.Lerp(light.SkyTop, 0.3f);
        _cloudMat.SetShaderParameter("drift", _drift);
        _cloudMat.SetShaderParameter("colour", white);
        _cloudMat.SetShaderParameter("under", sky.Lerp(white, 0.35f) * Mathf.Lerp(0.85f, 0.3f, dark));
        _cloudMat.SetShaderParameter("alpha", Mathf.Lerp(0.93f, 0.8f, look.Mist));

        // Their shadows: strong in the sun, gone under a sky all cloud (it is all shade then) and at night.
        var (pitch, yaw) = DayCycle.Direction(hour);
        var toSun = Basis.FromEuler(new Vector3(Mathf.DegToRad(pitch), Mathf.DegToRad(yaw), 0)).Z;
        float shade = 0.3f * Mathf.Clamp(light.SunEnergy, 0f, 1f) * (1f - Mathf.SmoothStep(0.6f, 0.95f, look.Cloud));
        if (DayCycle.IsNight(hour)) shade *= 0.3f;
        _shadowQuad.Visible = shade > 0.01f;
        _shadowMat.SetShaderParameter("strength", shade);
        _shadowMat.SetShaderParameter("to_sun", toSun);
        _shadowMat.SetShaderParameter("shift", _origin + _drift);

        // Mist: lying in the hollows at dawn, thick in fog, a little in the rain.
        float dawn = _lighting.Cycle.On ? DawnMist(hour) : 0f;
        float mist = Mathf.Max(Mathf.Max(dawn * 0.45f, look.Mist), look.Rain * 0.3f);
        _mistQuad.Visible = mist > 0.01f;
        _mistMat.SetShaderParameter("amount", mist);
        _mistMat.SetShaderParameter("tint", light.Haze.Lightened(0.3f));
        _mistMat.SetShaderParameter("drift", _drift * 0.25f);

        // Birds by day, not in the rain or fog; bats flitting about at night.
        float birds = (1f - Mathf.SmoothStep(0.1f, 0.5f, look.Rain)) * (1f - 0.8f * look.Mist);
        _birds.Visible = birds > 0.05f;
        var focus = _rig.GlobalPosition;
        _birdMat.SetShaderParameter("focus", new Vector3(focus.X, Mathf.Max(focus.Y, _seaLevel), focus.Z));
        _birdMat.SetShaderParameter("night", dark);
        _birdMat.SetShaderParameter("colour", new Color(0.93f, 0.93f, 0.9f).Lerp(new Color(0.1f, 0.08f, 0.1f), dark) * Mathf.Lerp(1f, 0.6f, look.Cloud));

        // Leaves on the wind: a few on a breezy day, a flurry in a storm.
        float gusts = Mathf.SmoothStep(0.15f, 0.8f, look.Wind);
        _leaves.Visible = gusts > 0.01f;
        if (_leaves.Visible)
        {
            float scale = Mathf.Max(1f, _rig.Distance / 40f);
            _leaves.GlobalPosition = new Vector3(focus.X, focus.Y, focus.Z);
            _leaves.Scale = Vector3.One * scale;
            _leafMat.SetShaderParameter("amount", gusts);
            _leafMat.SetShaderParameter("wind_dir", WindTo);
            _leafMat.SetShaderParameter("wind", look.Wind);
        }
    }

    /// <summary>How thick the dawn mist is at <paramref name="hour"/> (0 to 1): it gathers before sunrise and burns off by 9:30.</summary>
    private static float DawnMist(float hour) => hour switch
    {
        < 3.5f or > 22f => 0.25f,
        < 6.5f => Mathf.Lerp(0.25f, 1f, (hour - 3.5f) / 3f),
        < 9.5f => Mathf.Lerp(1f, 0f, (hour - 6.5f) / 3f),
        < 20f => 0f,
        _ => Mathf.Lerp(0f, 0.25f, (hour - 20f) / 2f),
    };

    // --- Clouds ------------------------------------------------------------------------------------

    /// <summary>
    /// Clouds scattered over the tile, each a row of puffs (biggest in the middle) with a few smaller ones on top,
    /// stretched along the wind, as fair-weather clouds look.
    /// </summary>
    private void LayOutClouds()
    {
        var r = new Random(5);
        float F() => (float)r.NextDouble();
        var along = new Vector3(WindTo.X, 0, WindTo.Y);
        var across = new Vector3(-WindTo.Y, 0, WindTo.X);
        for (int c = 0; c < Clouds; c++)
        {
            var centre = new Vector2(F() * _tile, F() * _tile);
            float size = 10f + 14f * F();
            _clouds.Add((centre, size));
            int n = 3 + r.Next(4);
            for (int k = 0; k < n; k++)
            {
                float t = n == 1 ? 0 : k / (n - 1f) - 0.5f;
                float rx = size * (0.62f - 0.5f * Mathf.Abs(t)) * (0.85f + 0.3f * F());
                var at = along * (t * size * 1.6f) + across * ((F() - 0.5f) * size * 0.5f) + Vector3.Up * (F() * 2f);
                _puffs.Add((c, at, new Vector3(rx, rx * (0.5f + 0.15f * F()), rx * (0.75f + 0.25f * F()))));
            }
            for (int k = 0; k < 1 + r.Next(3); k++)
            {
                float rx = size * (0.25f + 0.15f * F());
                var at = along * ((F() - 0.5f) * size) + across * ((F() - 0.5f) * size * 0.3f) + Vector3.Up * (size * 0.22f);
                _puffs.Add((c, at, new Vector3(rx, rx * 0.8f, rx)));
            }
        }
    }

    /// <summary>
    /// Shows the first <paramref name="cover"/> of the clouds (each grows in or shrinks away in turn as the weather
    /// changes) and draws their shadows into the picture, as each puff's footprint on the cloud layer.
    /// </summary>
    private void Bake(float cover)
    {
        _bakedCover = cover;
        var mm = _cloudNode.Multimesh;
        var data = new byte[ShadowSize * ShadowSize];
        float px = ShadowSize / _tile;
        for (int i = 0; i < _puffs.Count; i++)
        {
            var (cloud, offset, radius) = _puffs[i];
            float present = Mathf.Clamp(cover * Clouds - cloud, 0f, 1f);
            var c = mm.GetInstanceCustomData(i);
            c.B = present;
            mm.SetInstanceCustomData(i, c);
            if (present <= 0f) continue;
            var centre = (_clouds[cloud].Centre + new Vector2(offset.X, offset.Z)) * present + _clouds[cloud].Centre * (1f - present);
            float rx = radius.X * present * 0.95f, rz = radius.Z * present * 0.95f;
            int x0 = Mathf.FloorToInt((centre.X - rx) * px), x1 = Mathf.CeilToInt((centre.X + rx) * px);
            int z0 = Mathf.FloorToInt((centre.Y - rz) * px), z1 = Mathf.CeilToInt((centre.Y + rz) * px);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = ((x + 0.5f) / px - centre.X) / rx, dz = ((z + 0.5f) / px - centre.Y) / rz;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d >= 1f) continue;
                byte v = (byte)(255f * (1f - Mathf.SmoothStep(0.55f, 1f, d)));
                int at = Mathf.PosMod(z, ShadowSize) * ShadowSize + Mathf.PosMod(x, ShadowSize);
                if (v > data[at]) data[at] = v;
            }
        }
        _shadowImage.SetData(ShadowSize, ShadowSize, false, Image.Format.R8, data);
        _shadowTexture.Update(_shadowImage);
    }

    /// <summary>A puff of cloud: a lumpy, faceted ball (an icosphere, nudged about) with a flattened underside.</summary>
    private static ArrayMesh PuffMesh()
    {
        var t = (1f + Mathf.Sqrt(5f)) / 2f;
        var v = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        var f = new List<(int, int, int)>
        {
            (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
            (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
        };
        // Once subdivided: 80 faces, enough to read as a puff and still plainly low-poly.
        var mids = new Dictionary<(int, int), int>();
        int Mid(int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            if (mids.TryGetValue(key, out int m)) return m;
            v.Add((v[a] + v[b]) / 2f);
            return mids[key] = v.Count - 1;
        }
        var faces = new List<(int, int, int)>();
        foreach (var (a, b, c) in f)
        {
            int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            faces.AddRange(new[] { (a, ab, ca), (b, bc, ab), (c, ca, bc), (ab, bc, ca) });
        }
        var r = new Random(9);
        for (int i = 0; i < v.Count; i++)
        {
            var p = v[i].Normalized() * (0.92f + 0.16f * (float)r.NextDouble());
            if (p.Y < -0.3f) p.Y = -0.3f - (p.Y + 0.3f) * 0.15f; // flat underneath
            v[i] = p;
        }
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (a, b, c) in faces)
        {
            // Wound so the outside faces out; one normal per face, for flat facets.
            var n = (v[c] - v[a]).Cross(v[b] - v[a]).Normalized();
            if (n.Dot(v[a] + v[b] + v[c]) < 0) n = -n;
            st.SetNormal(n); st.AddVertex(v[a]);
            st.SetNormal(n); st.AddVertex(v[c]);
            st.SetNormal(n); st.AddVertex(v[b]);
        }
        return st.Commit();
    }

    // --- Birds and leaves --------------------------------------------------------------------------

    /// <summary>A bird seen from below: a narrow body and two swept wings, which flap (vertices away from the body).</summary>
    private static ArrayMesh BirdMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            st.SetNormal(Vector3.Up); st.AddVertex(a);
            st.SetNormal(Vector3.Up); st.AddVertex(b);
            st.SetNormal(Vector3.Up); st.AddVertex(c);
        }
        var nose = new Vector3(0, 0, 0.32f);
        var tail = new Vector3(0, 0, -0.3f);
        Tri(nose, new Vector3(0.06f, 0, 0), tail);
        Tri(nose, tail, new Vector3(-0.06f, 0, 0));
        foreach (float s in new[] { 1f, -1f })
        {
            var root = new Vector3(0.05f * s, 0, 0.1f);
            var back = new Vector3(0.05f * s, 0, -0.08f);
            var elbow = new Vector3(0.4f * s, 0, 0.06f);
            var tip = new Vector3(0.78f * s, 0, -0.16f);
            Tri(root, elbow, back);
            Tri(elbow, tip, back);
        }
        return st.Commit();
    }

    private void PlaceBirds()
    {
        var r = new Random(13);
        var mm = _birds.Multimesh;
        for (int f = 0; f < Flocks; f++)
        {
            var centre = new Vector3((float)r.NextDouble() * FlockTile, 16f + 10f * (float)r.NextDouble(), (float)r.NextDouble() * FlockTile);
            float turn = r.Next(2) == 0 ? 1f : -1f;
            float radius = 9f + 10f * (float)r.NextDouble();
            for (int b = 0; b < BirdsPerFlock; b++)
            {
                var at = centre + new Vector3((float)r.NextDouble() * 6f - 3f, (float)r.NextDouble() * 3f, (float)r.NextDouble() * 6f - 3f);
                float size = 1.1f + 0.4f * (float)r.NextDouble();
                mm.SetInstanceTransform(f * BirdsPerFlock + b, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), at));
                mm.SetInstanceCustomData(f * BirdsPerFlock + b, new Color(radius * (0.85f + 0.3f * (float)r.NextDouble()),
                    (float)r.NextDouble(), turn * (0.32f + 0.08f * (float)r.NextDouble()), b / (float)BirdsPerFlock));
            }
        }
    }

    private void PlaceLeaves()
    {
        var r = new Random(17);
        var mm = _leaves.Multimesh;
        for (int i = 0; i < Leaves; i++)
        {
            var at = new Vector3((float)r.NextDouble() * 60f - 30f, 0, (float)r.NextDouble() * 60f - 30f);
            mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, at));
            mm.SetInstanceCustomData(i, new Color((float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble(), (float)r.NextDouble()));
        }
    }

    // --- Nodes -------------------------------------------------------------------------------------

    private MultiMeshInstance3D Instances(Mesh mesh, Material material, int count)
    {
        if (mesh is PrimitiveMesh primitive) primitive.Material = material;
        else mesh.SurfaceSetMaterial(0, material);
        var node = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = count },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Moved in the shader, away from where the instances are, so never culled.
            CustomAabb = new Aabb(new Vector3(-1e4f, -1e4f, -1e4f), new Vector3(2e4f, 2e4f, 2e4f)),
        };
        AddChild(node);
        return node;
    }

    /// <summary>A quad the vertex shader puts over the whole screen.</summary>
    private MeshInstance3D ScreenQuad(ShaderMaterial material)
    {
        var node = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = Vector2.One, Material = material },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16384f,
        };
        AddChild(node);
        return node;
    }

    // --- Shaders -----------------------------------------------------------------------------------

    // The world position of the pixel already drawn under a screen quad, from the depth buffer.
    private const string DepthCode = @"
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
vec3 world_under(vec2 uv, mat4 inv_projection, mat4 inv_view) {
    float d = textureLod(depth_tex, uv, 0.0).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    d = d * 2.0 - 1.0;
#endif
    vec4 v = inv_projection * vec4(uv * 2.0 - 1.0, d, 1.0);
    return (inv_view * vec4(v.xyz / v.w, 1.0)).xyz;
}
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}
";

    // A cloud's puffs: each wraps round the tile with its cloud as the wind carries them, and shrinks away near the
    // tile's edge (out past the map) and as the weather clears. Lit flat, facet by facet, with the sky's colour in
    // the shade; thinned close to the camera, and when the camera is up above them, so they never hide the battle.
    private const string CloudCode = @"
shader_type spatial;
render_mode blend_mix, depth_prepass_alpha, cull_back, shadows_disabled, specular_disabled, world_vertex_coords;
uniform vec2 drift;
uniform vec2 origin;
uniform float tile = 512.0;
uniform float height = 80.0;
uniform vec3 colour : source_color = vec3(1.0);
uniform vec3 under : source_color = vec3(0.6, 0.7, 0.85);
uniform float alpha = 0.92;
varying vec3 v_world;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    vec2 u = mod(c.xy + drift, tile);
    float edge = smoothstep(0.0, 50.0, u.x) * smoothstep(tile, tile - 50.0, u.x) * smoothstep(0.0, 50.0, u.y) * smoothstep(tile, tile - 50.0, u.y);
    float s = edge * c.z;
    vec3 puff = VERTEX - MODEL_MATRIX[3].xyz;
    vec3 offset = MODEL_MATRIX[3].xyz;
    VERTEX = vec3(origin.x + u.x, height, origin.y + u.y) + (offset + puff) * s;
    // A slow swell, each cloud on its own beat.
    VERTEX += puff * 0.05 * sin(TIME * 0.3 + c.w * 40.0) * s;
    v_world = VERTEX;
}
void fragment() {
    ALBEDO = colour;
    EMISSION = under * colour;
    ROUGHNESS = 1.0;
    vec3 cam = CAMERA_POSITION_WORLD;
    float near = smoothstep(18.0, 60.0, length(v_world - cam));
    float above = mix(1.0, 0.35, smoothstep(-10.0, 40.0, cam.y - height));
    ALPHA = alpha * near * above;
}
";

    // The clouds' shadows over everything drawn: from each pixel up toward the sun to the cloud layer, and the
    // picture of the clouds read there. Laid over as a see-through black (so the tone mapping leaves it alone), before anything see-through is drawn.
    private const string ShadowCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
uniform sampler2D cloud_map : filter_linear, repeat_enable, hint_default_black;
uniform vec3 to_sun = vec3(0.0, 1.0, 0.0);
uniform vec2 shift;
uniform float tile = 512.0;
uniform float height = 80.0;
uniform float strength = 0.4;
" + DepthCode + @"
void vertex() {
    POSITION = vec4(VERTEX.xy * 2.0, 0.0, 1.0);
}
void fragment() {
    vec3 p = world_under(SCREEN_UV, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
    float s = 0.0;
    if (length(p - CAMERA_POSITION_WORLD) < 900.0 && p.y < height) {
        vec2 q = p.xz + to_sun.xz / max(to_sun.y, 0.2) * (height - p.y);
        s = texture(cloud_map, (q - shift) / tile).r;
    }
    if (s < 0.004) discard;
    ALBEDO = vec3(0.02, 0.035, 0.07); // a cool shade, as under a cloud on a sunny day
    ALPHA = strength * s;
}
";

    // Mist that lies low: thickest at the sea's level and in hollows, thinning with height, gathered in banks that
    // drift with the wind. Over the whole screen, from the depth of what is drawn; none over ground never seen.
    private const string MistCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
uniform float amount = 0.0;
uniform float base = 30.0;
uniform float falloff = 3.0;
uniform vec3 tint : source_color = vec3(0.8);
uniform vec2 drift;
" + DepthCode + TerrainMaterials.FogCode + @"
void vertex() {
    POSITION = vec4(VERTEX.xy * 2.0, 0.0, 1.0);
}
void fragment() {
    vec3 cam = CAMERA_POSITION_WORLD;
    vec3 p = world_under(SCREEN_UV, INV_PROJECTION_MATRIX, INV_VIEW_MATRIX);
    vec3 ray = p - cam;
    // No mist under the water: a ray down into the sea ends at its surface. (The sea past the map's edge has no
    // bed for a ray to end on, and lay under a flat slab of mist from the edge to the horizon.)
    float sea = base - 0.4;
    if (p.y < sea && cam.y > sea) { ray *= (cam.y - sea) / (cam.y - p.y); p = cam + ray; }
    float len = length(ray);
    if (len > 500.0) { ray *= 500.0 / len; len = 500.0; p = cam + ray; }
    // Mist along the ray, its density falling off with height (exactly, for a density of exp(-h / falloff)).
    float h0 = max(cam.y - base, 0.0), h1 = max(p.y - base, 0.0);
    float e0 = exp(-h0 / falloff), e1 = exp(-h1 / falloff);
    float depth = abs(h1 - h0) < 0.01 ? len * e0 : len * falloff * (e0 - e1) / (h1 - h0);
    vec2 xz = p.xz;
    float n = noise(xz * 0.035 + drift * 0.035 + TIME * 0.01) * 0.6 + noise(xz * 0.11 - drift * 0.06) * 0.4;
    float bank = mix(0.25, 1.6, smoothstep(0.3, 0.75, n));
    // A long look through the mist passes thick banks and thin, and comes out even: one bank read where the ray
    // ends stood as a column of mist on the horizon, up the sky.
    bank = mix(bank, 0.9, smoothstep(160.0, 420.0, len));
    float a = 1.0 - exp(-depth * amount * 0.07 * bank);
    a *= fog_at(xz).x;
    if (a < 0.003) discard;
    ALBEDO = tint;
    ALPHA = min(a, 0.92);
}
";

    // Birds wheeling in loose flocks round the camera's part of the map (a flock that falls far behind comes round
    // again on the other side, out of sight), wings beating and then gliding; at night they are bats, darker and
    // flitting. None over ground never seen.
    private const string BirdCode = @"
shader_type spatial;
render_mode cull_disabled, shadows_disabled, specular_disabled, world_vertex_coords;
uniform vec3 focus;
uniform float tile = 260.0;
uniform float night = 0.0;
uniform vec3 colour : source_color = vec3(0.9);
" + TerrainMaterials.FogCode + @"
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    vec3 home = MODEL_MATRIX[3].xyz;
    float size = length(MODEL_MATRIX[0].xyz);
    vec3 local = (VERTEX - home) / size;
    vec2 cell = mod(home.xz - focus.xz + tile * 0.5, tile) - tile * 0.5;
    float t = TIME * c.z * mix(1.0, 1.8, night) + c.y * 6.283;
    float r = c.x * (1.0 + 0.2 * sin(t * 0.37 + c.y * 9.0));
    vec3 at = vec3(focus.x + cell.x + cos(t) * r, focus.y + home.y + sin(t * 0.7 + c.w * 4.0) * 1.2, focus.z + cell.y + sin(t) * r);
    vec3 fwd = normalize(vec3(-sin(t), 0.0, cos(t)) * sign(c.z));
    vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), fwd));
    float glide = smoothstep(0.1, 0.6, sin(t * 0.8 + c.w * 3.0)) * (1.0 - night);
    float beat = sin(TIME * mix(9.0, 16.0, night) + c.y * 20.0 + c.w * 7.0) * (1.0 - glide);
    float w = abs(local.x);
    float lift = beat * w * 0.7 + w * 0.12;
    // Banking into the turn.
    lift -= local.x * 0.3 * sign(c.z);
    VERTEX = at + (side * local.x + vec3(0.0, lift, 0.0) + fwd * local.z) * size;
    NORMAL = vec3(0.0, 1.0, 0.0);
    v_fog_xz = at.xz;
}
void fragment() {
    if (fog_at(v_fog_xz).x < 0.5) discard;
    ALBEDO = colour;
    ROUGHNESS = 1.0;
}
";

    // Leaves blown along on the wind through a box round the camera's focus, tumbling and dipping as they go; how
    // many fly is how hard it blows. None over ground never seen. Lit as the land is, as if each lay flat (a
    // tumbling leaf would flash light and dark): they were drawn unlit, at a brightness that came out highest at
    // night, bright flecks over a dark sea.
    private const string LeafCode = @"
shader_type spatial;
render_mode cull_disabled, shadows_disabled, specular_disabled, world_vertex_coords;
uniform float amount = 0.0;
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float wind = 0.5;
" + TerrainMaterials.FogCode + @"
varying vec3 v_tint;
const float BOX = 60.0;
void vertex() {
    vec4 c = INSTANCE_CUSTOM;
    vec3 home = MODEL_MATRIX[3].xyz;
    float scale = length(MODEL_MATRIX[0].xyz);
    vec3 local = VERTEX - home;
    if (c.x > amount) { VERTEX = home; }
    else {
        float speed = 3.0 + 6.0 * wind + 2.0 * c.y;
        vec2 p = (home.xz - NODE_POSITION_WORLD.xz) / scale + wind_dir * TIME * speed;
        p = mod(p + BOX * 0.5, BOX) - BOX * 0.5;
        float y = 0.6 + 5.0 * c.z + sin(TIME * (1.0 + c.w) + c.y * 30.0) * 0.8;
        float spin = TIME * (3.0 + 5.0 * c.w) + c.x * 20.0;
        mat3 turn = mat3(vec3(cos(spin), sin(spin), 0.0), vec3(-sin(spin), cos(spin), 0.0), vec3(0.0, 0.0, 1.0));
        mat3 tip = mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, cos(spin * 0.7), sin(spin * 0.7)), vec3(0.0, -sin(spin * 0.7), cos(spin * 0.7)));
        vec3 at = NODE_POSITION_WORLD + vec3(p.x, y, p.y) * scale;
        // A leaf blown past right in front of a close camera would fill a corner of the screen: it shrinks away.
        float room = smoothstep(2.5, 7.0, distance(at, CAMERA_POSITION_WORLD));
        VERTEX = at + tip * turn * local * room;
    }
    v_fog_xz = VERTEX.xz;
    v_tint = c.w < 0.4 ? vec3(0.36, 0.55, 0.18) : c.w < 0.7 ? vec3(0.78, 0.6, 0.16) : vec3(0.62, 0.3, 0.12);
}
void fragment() {
    if (fog_at(v_fog_xz).x < 0.5) discard;
    ALBEDO = v_tint * 0.65;
    ROUGHNESS = 1.0;
    // Up, whichever side of the leaf is seen.
    NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}
";
}
