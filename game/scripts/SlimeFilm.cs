using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// What an ooze leaves on the ground: a thin wet film of slime where it crept, in puddles where it was split or burst, in
/// spots where drops of it landed, black where it was burnt. It is kept as how thick it lies at the corners of a fine grid
/// over the land, so that what lands beside what is there already runs together with it, and dries out from its edges inward.
/// </summary>
public partial class SlimeFilm : Node3D
{
    /// <summary>How wide (metres) the grid's squares are, how thick the film can lie, and how much of that dries up in a second.</summary>
    private const float Cell = 0.11f, Most = 1.35f, Dries = 0.085f;
    private const int MostCorners = 9000;

    private const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled;
uniform float slice_y = 100000.0;
uniform float now = 0.0;
uniform float dries = 0.1;
varying vec3 v_world;
varying float v_char;
vec3 linear_of(vec3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
void vertex() {
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_char = UV2.x;
}
void fragment() {
    if (v_world.y > slice_y) discard;
    float left = UV.x - max(0.0, now - UV.y) * dries;
    float rag = 0.07 * sin(v_world.x * 41.0 + 3.0 * sin(v_world.z * 23.0)) * sin(v_world.z * 37.0 + 2.0 * sin(v_world.x * 19.0));
    float film = left + rag;
    float edge = smoothstep(0.2, 0.3, film);
    if (edge < 0.01) discard;
    // Its rim stands up a little, and catches the light.
    float rim = smoothstep(0.2, 0.28, film) * (1.0 - smoothstep(0.32, 0.5, film));
    vec3 slope = vec3(dFdx(film), dFdy(film), 0.0) / max(0.0008, length(vec2(length(dFdx(VERTEX)), length(dFdy(VERTEX))))) * 0.05;
    vec3 wave = vec3(sin(v_world.x * 17.0 + v_world.z * 9.0), sin(v_world.z * 15.0 - v_world.x * 7.0), 0.0) * 0.05;
    NORMAL = normalize(NORMAL + slope * (rim + 0.15) + wave);
    vec3 slime = mix(vec3(0.075, 0.23, 0.028), vec3(0.17, 0.42, 0.06), rim);
    ALBEDO = mix(slime, vec3(0.012, 0.01, 0.008), clamp(v_char, 0.0, 1.0));
    ALPHA = edge * mix(0.35 + 0.4 * smoothstep(0.25, 0.95, film), 0.85, clamp(v_char, 0.0, 1.0));
    ROUGHNESS = mix(0.12, 0.6, v_char);
    SPECULAR = 0.6;
}
";

    private struct Corner
    {
        public float Thick, Since, Y, Char;
    }

    private readonly Dictionary<(int X, int Z), Corner> _corners = new();
    private readonly List<(int X, int Z)> _dry = new();
    private readonly ArrayMesh _mesh = new();
    private readonly Godot.Collections.Array _arrays = new();
    private ShaderMaterial _look = null!;
    private float _time, _swept;
    private bool _changed;

    /// <summary>The height (metres) of the land as drawn at a place, near enough to the level given.</summary>
    public Func<float, float, float, float> Ground = (_, _, y) => y;

    /// <summary>How much ground is slimed: corners of the grid.</summary>
    public int Slimed => _corners.Count;

    public override void _Ready()
    {
        _look = new ShaderMaterial { Shader = new Shader { Code = Code }, RenderPriority = -1 };
        _look.SetShaderParameter("dries", Dries);
        _arrays.Resize((int)Mesh.ArrayType.Max);
        AddChild(new MeshInstance3D { Mesh = _mesh, MaterialOverride = _look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Clear()
    {
        _corners.Clear();
        _changed = true;
    }

    /// <summary>Slime laid round <paramref name="at"/>, <paramref name="radius"/> metres out, <paramref name="thick"/> thick in the middle; <paramref name="black"/>: burnt (0..1).</summary>
    public void Lay(Vector3 at, float radius, float thick, float black = 0f)
    {
        float reach = radius * 1.35f;
        int x0 = (int)MathF.Ceiling((at.X - reach) / Cell), x1 = (int)MathF.Floor((at.X + reach) / Cell);
        int z0 = (int)MathF.Ceiling((at.Z - reach) / Cell), z1 = (int)MathF.Floor((at.Z + reach) / Cell);
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x * Cell - at.X, dz = z * Cell - at.Z, q = (dx * dx + dz * dz) / (reach * reach);
                if (q >= 1f) continue;
                float add = thick * (1f - q) * (1f - q);
                if (_corners.TryGetValue((x, z), out var c))
                {
                    float left = Math.Max(0f, c.Thick - (_time - c.Since) * Dries);
                    // What is laid again over what is there makes it no thicker than either alone, or hardly.
                    float now = Math.Min(Most, Math.Max(left, add) + 0.12f * Math.Min(left, add));
                    if (now <= left + 0.004f && black <= c.Char) continue;
                    c.Char = left + add > 0f ? Mathf.Lerp(c.Char, black, add / (left + add)) : black;
                    (c.Thick, c.Since) = (now, _time);
                }
                else
                {
                    if (_corners.Count >= MostCorners) continue;
                    c = new Corner { Thick = add, Since = _time, Y = Ground(x * Cell, z * Cell, at.Y) + 0.012f, Char = black };
                }
                _corners[(x, z)] = c;
                _changed = true;
            }
    }

    public void SetSlice(float y) => _look.SetShaderParameter("slice_y", y);

    public void UpdateFrame(float delta)
    {
        _time += delta;
        _swept += delta;
        _look.SetShaderParameter("now", _time);
        if (_swept > 1f)
        {
            // What has dried up is gone.
            _swept = 0f;
            _dry.Clear();
            foreach (var (at, c) in _corners)
                if (c.Thick - (_time - c.Since) * Dries <= 0f) _dry.Add(at);
            foreach (var at in _dry) _corners.Remove(at);
            _changed |= _dry.Count > 0;
        }
        if (!_changed) return;
        _changed = false;
        Build();
    }

    private void Build()
    {
        _mesh.ClearSurfaces();
        if (_corners.Count < 4) return;
        var keys = new (int X, int Z)[_corners.Count];
        _corners.Keys.CopyTo(keys, 0);
        // A square is drawn if any corner of it is wet: the dry ones beside the wet come in with nothing on them.
        var places = new Dictionary<(int, int), int>(keys.Length * 2);
        var (at, normal, uv, burnt, faces) = (new List<Vector3>(keys.Length * 2), new List<Vector3>(keys.Length * 2), new List<Vector2>(keys.Length * 2), new List<Vector2>(keys.Length * 2), new List<int>(keys.Length * 6));
        int Place(int x, int z, float y)
        {
            if (places.TryGetValue((x, z), out int k)) return k;
            k = at.Count;
            places[(x, z)] = k;
            bool wet = _corners.TryGetValue((x, z), out var c);
            at.Add(new Vector3(x * Cell, wet ? c.Y : y, z * Cell));
            normal.Add(Vector3.Up);
            uv.Add(wet ? new Vector2(c.Thick, c.Since) : Vector2.Zero);
            burnt.Add(new Vector2(c.Char, 0f));
            return k;
        }
        foreach (var (x, z) in keys)
        {
            float y = _corners[(x, z)].Y;
            // The square on its far side is its own; one on its near sides only if no corner before it has it.
            for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int qx = x + dx, qz = z + dz;
                    if (DrawnBy(qx, qz) != (x, z)) continue;
                    int a = Place(qx, qz, y), b = Place(qx + 1, qz, y), c = Place(qx, qz + 1, y), d = Place(qx + 1, qz + 1, y);
                    float low = Math.Min(Math.Min(at[a].Y, at[b].Y), Math.Min(at[c].Y, at[d].Y)), high = Math.Max(Math.Max(at[a].Y, at[b].Y), Math.Max(at[c].Y, at[d].Y));
                    if (high - low > 0.3f) continue; // over the edge of a step it breaks off
                    faces.AddRange(new[] { a, b, c, b, d, c });
                }
        }
        if (faces.Count == 0) return;
        _arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        _arrays[(int)Mesh.ArrayType.Normal] = normal.ToArray();
        _arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        _arrays[(int)Mesh.ArrayType.TexUV2] = burnt.ToArray();
        _arrays[(int)Mesh.ArrayType.Index] = faces.ToArray();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
    }

    // The first wet corner of a square, in a set order: the one that draws it.
    private (int, int) DrawnBy(int x, int z) =>
        _corners.ContainsKey((x, z)) ? (x, z) : _corners.ContainsKey((x + 1, z)) ? (x + 1, z) : _corners.ContainsKey((x, z + 1)) ? (x, z + 1) : (x + 1, z + 1);
}
