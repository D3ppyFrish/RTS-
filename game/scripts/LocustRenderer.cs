using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Draws a locust swarm (see <c>World/WorldEventSystem.Locusts.cs</c>), a look only: thousands of dark insects in a living
/// cloud, each wheeling round the cloud's middle at its own pace (the inner ones faster, as a murmuration turns), rising
/// and dipping in waves, its wings a flicker; a dark shadow slides over the ground under it. While it is announced a thin
/// wisp of them gathers and thickens over the marked spot. Over a field it sinks low and churns tight, the rows vanishing
/// under it (FieldRenderer.cs); in smoke it breaks up, boils upward and thins; burned and scattered, gorged or passing, it
/// rises and blows away. It thickens as it feeds and thins as fire burns it. It shows where you can see its middle.
/// Nothing here is part of the game state.
/// </summary>
public partial class LocustRenderer : Node3D
{
    private const string ShaderCode = @"
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled, shadows_disabled;
uniform float slice_y = 100000.0;
uniform float radius = 7.0;      // blocks
uniform float lift = 5.0;        // blocks over the ground of the cloud's middle
uniform float thick = 3.0;       // blocks from the bottom of the cloud to its top
uniform float shown = 1.0;       // share of the insects drawn (0 to 1)
uniform float churn = 1.0;       // how fast it wheels
uniform float scatter = 0.0;     // broken up by smoke (0 to 1)
uniform float rise = 0.0;        // flying off (0 to 1)
uniform float block = 1.0;       // a block's size in the world
varying float v_shade;
varying float v_world_y;
void vertex() {
    vec4 c = INSTANCE_CUSTOM; // x, y, z, w: the insect's seeds
    if (c.w > shown) { VERTEX = vec3(0.0); }
    else {
        float r = sqrt(c.x) * radius * (1.0 + 0.6 * scatter + 1.4 * rise);
        float inner = 1.0 - sqrt(c.x);
        float a = c.y * 6.2831 + TIME * churn * (0.25 + 0.55 * inner + 0.2 * c.z) * (c.z > 0.5 ? 1.0 : 0.85);
        float wave = sin(a * 3.0 - TIME * 1.3 + c.z * 4.0) * 0.9 + sin(a * 5.0 + TIME * 0.7) * 0.4;
        float h = lift + (c.z - 0.5) * thick + wave * (0.6 + 0.4 * inner) + rise * (8.0 + 10.0 * c.x) + scatter * c.z * 4.0;
        vec3 jitter = vec3(sin(TIME * 3.1 + c.x * 91.0), sin(TIME * 2.3 + c.y * 77.0), cos(TIME * 2.7 + c.z * 53.0)) * (0.5 + 1.5 * scatter);
        vec3 at = vec3(cos(a) * r, h, sin(a) * r) + jitter;
        // Facing along the way it flies, its wings beating.
        vec3 along = normalize(vec3(-sin(a), 0.15 * cos(a * 3.0), cos(a)));
        vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), along));
        float beat = 0.35 + 0.65 * abs(sin(TIME * 38.0 + c.y * 300.0));
        vec3 v = VERTEX / block; // a unit box
        vec3 local = along * v.x * 0.34 + side * v.z * 0.3 * beat + vec3(0.0, 1.0, 0.0) * v.y * 0.1;
        VERTEX = (at + local) * block;
    }
    v_shade = fract(INSTANCE_CUSTOM.x * 37.0 + INSTANCE_CUSTOM.y * 11.0);
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec3 body = mix(vec3(0.16, 0.14, 0.07), vec3(0.36, 0.32, 0.12), v_shade * v_shade);
    ALBEDO = body;
    ROUGHNESS = 0.7;
    SPECULAR = 0.35;
}
";

    private const string ShadowCode = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float dark = 0.4;
void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float d = length(p);
    float n = 0.85 + 0.15 * sin(atan(p.y, p.x) * 5.0 + TIME * 0.8) * sin(d * 9.0 - TIME * 1.5);
    ALBEDO = vec3(0.02, 0.02, 0.01);
    ALPHA = dark * smoothstep(1.0, 0.25, d) * n;
}
";

    /// <summary>Insects drawn for a swarm at its full strength (more as it grows past it).</summary>
    public const int Insects = 4200;

    /// <summary>Seconds it takes to rise and blow away after it is over.</summary>
    private const float GoSeconds = 5f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private ShaderMaterial _material = null!, _shadowMaterial = null!;
    private Node3D _cloud = null!;
    private MeshInstance3D _shadow = null!;
    private Vector3 _at;
    private bool _placed;
    private float _feed, _scatter, _rise = 1f, _shownNow;
    private int _lastIndex = -1;

    public ShaderMaterial Material => _material;

    /// <summary>For scripted checks: whether a swarm is drawn, and how.</summary>
    public string Describe() =>
        _sim.Happenings.Swarm is { } e
            ? $"swarm_drawn={(_cloud.Visible ? 1 : 0)} swarm_shown={_shownNow:0.00} swarm_feed={_feed:0.00} swarm_smoked={_scatter:0.00} swarm_strength={e.Strength} swarm_fields={e.Fields} swarm_bushes={e.Bushes} swarm_phase={e.Phase} swarm_at={e.SwarmX},{e.SwarmZ} swarm_end={e.Outcome}"
            : $"swarm_drawn={(_cloud.Visible ? 1 : 0)}";

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        float s = ChunkMesher.BlockSize;
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _material.SetShaderParameter("block", s);
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new BoxMesh { Size = Vector3.One * s },
            InstanceCount = Insects,
        };
        var rng = new Random(7177);
        for (int k = 0; k < Insects; k++)
        {
            multi.SetInstanceTransform(k, Transform3D.Identity);
            multi.SetInstanceCustomData(k, new Color((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble(), (k + 0.5f) / Insects));
        }
        _cloud = new Node3D { Visible = false };
        AddChild(_cloud);
        _cloud.AddChild(new MultiMeshInstance3D
        {
            Multimesh = multi,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The cloud wheels far outside the one box the mesh is.
            CustomAabb = new Aabb(new Vector3(-40, -10, -40) * s, new Vector3(80, 50, 80) * s),
        });
        _shadowMaterial = new ShaderMaterial { Shader = new Shader { Code = ShadowCode } };
        _shadow = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(2, 2) * s },
            MaterialOverride = _shadowMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _cloud.AddChild(_shadow);
    }

    public void UpdateFrame(float delta, float alpha)
    {
        var e = _sim.Happenings.Swarm;
        // After it is over it rises and blows away from where it last was.
        if (e == null && _sim.Happenings.Past.Count > 0 && _sim.Happenings.Past[^1] is { Def.Kind: Rts.Sim.Content.WorldEventKind.Locusts } past
            && past.Index == _lastIndex && past.Swarm64X >= 0)
            e = past;
        if (e == null || e.Phase == WorldEventPhase.Over && _rise >= 1f)
        {
            _cloud.Visible = false;
            _placed = false;
            return;
        }
        if (e.Index != _lastIndex) (_lastIndex, _rise, _placed) = (e.Index, 0f, false);
        float s = ChunkMesher.BlockSize, tps = Simulation.TicksPerSecond;
        bool coming = e.Phase == WorldEventPhase.Coming;
        float x = coming || e.Swarm64X < 0 ? e.X + 0.5f : e.Swarm64X / 64f, z = coming || e.Swarm64Z < 0 ? e.Z + 0.5f : e.Swarm64Z / 64f;
        int cx = (int)x, cz = (int)z;
        if (!_fog.Sees(cx, cz) && !(_placed && e.Phase == WorldEventPhase.Over))
        {
            _cloud.Visible = false;
            return;
        }
        int ground = Walk.GroundLevel(_sim.World, Math.Clamp(cx, 0, _sim.World.SizeX - 1), Math.Clamp(cz, 0, _sim.World.SizeZ - 1));
        var target = new Vector3(x * s, (ground + 1) * s, z * s);
        _at = _placed ? _at.Lerp(target, Math.Min(1f, delta * 6f)) : target;
        _placed = true;
        _cloud.Position = _at;
        _cloud.Visible = true;

        float strength = e.Def.Strength > 0 ? Math.Clamp(e.Strength / (float)e.Def.Strength, 0f, 2f) : 1f;
        float shown;
        float radius = e.Def.Radius;
        if (coming)
        {
            // Gathering over the marked spot as the warning runs down.
            float warn = Math.Max(1f, e.StartsAt - e.Tick), t = Math.Clamp((_sim.Tick - e.Tick) / warn, 0f, 1f);
            shown = 0.04f + 0.3f * t * t;
            radius *= 0.35f + 0.45f * t;
        }
        else shown = e.Phase == WorldEventPhase.Over ? _shownNow : Math.Clamp(0.18f + 0.55f * strength, 0.1f, 1f);
        bool feeding = e.On && e.Target >= 0 && e.Feeding > 0;
        _feed = Mathf.MoveToward(_feed, feeding ? 1f : 0f, delta * 0.8f);
        _scatter = Mathf.MoveToward(_scatter, e.Smoked ? 1f : 0f, delta * 1.5f);
        if (e.Phase == WorldEventPhase.Over) _rise = Math.Min(1f, _rise + delta / GoSeconds);
        // Burned away it thins out as it goes; gorged or passing it rises whole.
        if (e.Phase == WorldEventPhase.Over && e.Outcome == SwarmEnd.Burned) shown *= 1f - _rise;
        _shownNow = shown;
        _material.SetShaderParameter("shown", shown);
        _material.SetShaderParameter("radius", radius * (1f + 0.25f * _feed));
        _material.SetShaderParameter("lift", Mathf.Lerp(coming ? 3.5f : 5.5f, 1.4f, _feed));
        _material.SetShaderParameter("thick", Mathf.Lerp(3.2f, 1.6f, _feed) * (0.8f + 0.2f * strength));
        _material.SetShaderParameter("churn", 1f + 0.9f * _feed + 1.2f * _scatter);
        _material.SetShaderParameter("scatter", _scatter);
        _material.SetShaderParameter("rise", _rise * _rise);
        _shadow.Scale = new Vector3(radius * 1.15f, 1, radius * 1.15f);
        // Lifted clear of the smoothed ground, which stands up to half a block over the top block.
        _shadow.Position = new Vector3(0, 0.55f * s, 0);
        _shadowMaterial.SetShaderParameter("dark", (coming ? 0.15f : 0.45f) * Math.Min(1f, shown * 1.6f) * (1f - _rise) * (0.6f + 0.4f * _feed));
    }
}
