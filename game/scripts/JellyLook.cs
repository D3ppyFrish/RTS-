using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// A heap of jelly as it is drawn: the skin <see cref="JellySkin"/> makes, new every frame, in a material you can see
/// through. What is behind it and inside it is read from the picture already drawn, bent by the way the skin lies and soaked
/// in the jelly's colour the more of it there is in between, so a man inside stands out near the skin and drowns in green
/// further in. It is wet: it catches the sun and mirrors the sky at its edges.
/// </summary>
public sealed class JellyHeap
{
    private const string Code = @"
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, diffuse_burley, specular_schlick_ggx;
uniform float slice_y = 100000.0;
uniform sampler2D screen_tex : hint_screen_texture, repeat_disable, filter_linear;
uniform sampler2D depth_tex : hint_depth_texture, repeat_disable, filter_nearest;
varying vec3 v_world;
vec3 linear_of(vec3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
void vertex() { v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
// How far behind this point (metres, along the view) what is drawn there already lies.
float behind(vec2 uv, mat4 inv_projection, float here) {
    float depth = texture(depth_tex, uv).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    vec3 ndc = vec3(uv, depth) * 2.0 - 1.0;
#else
    vec3 ndc = vec3(uv * 2.0 - 1.0, depth);
#endif
    vec4 at = inv_projection * vec4(ndc, 1.0);
    return here - at.z / at.w;
}
float lumps(vec3 p) {
    return sin(p.x * 23.0 + sin(p.y * 17.0 + TIME * 1.3) * 1.7) * sin(p.z * 21.0 - sin(p.x * 13.0 - TIME) * 1.5) * sin(p.y * 19.0 + p.z * 7.0);
}
void fragment() {
    if (v_world.y > slice_y) discard;
    // Below 0: how far it is clear for whoever is inside to be made out.
    float thick = UV.x, cooked = max(0.0, UV.y), held = max(0.0, -UV.y);
    vec3 jelly = linear_of(COLOR.rgb);
    // The skin creeps a little of itself.
    vec3 n = normalize(NORMAL);
    vec3 ripple = vec3(sin(v_world.z * 31.0 + v_world.y * 19.0 + TIME * 2.1), sin(v_world.x * 27.0 - v_world.y * 23.0 - TIME * 1.7), 0.0);
    n = normalize(n + ripple * 0.018);
    float facing = clamp(dot(n, VIEW), 0.0, 1.0);
    // Through it: bent the way the skin lies, and never showing what stands in front of it.
    float deep = thick * (0.35 + 1.15 * facing);
    vec4 bent = PROJECTION_MATRIX * vec4(VERTEX - vec3(n.xy, 0.0) * thick * 0.3, 1.0);
    vec2 uv = clamp(bent.xy / bent.w * 0.5 + 0.5, vec2(0.002), vec2(0.998));
    float gap = behind(uv, INV_PROJECTION_MATRIX, VERTEX.z);
    if (gap < 0.0) {
        uv = SCREEN_UV;
        gap = max(0.0, behind(uv, INV_PROJECTION_MATRIX, VERTEX.z));
    }
    float path = min(gap, deep);
    // The deeper it lies the more it is blurred.
    vec2 blur = vec2(PROJECTION_MATRIX[0][0], PROJECTION_MATRIX[1][1]) * path * mix(0.045, 0.024, held) / max(0.1, -VERTEX.z);
    vec3 seen = texture(screen_tex, uv).rgb * 0.16;
    for (int k = 0; k < 8; k++) {
        float turn = float(k) * 2.3999;
        seen += texture(screen_tex, uv + blur * vec2(cos(turn), sin(turn)) * sqrt((float(k) + 0.6) / 8.0)).rgb * 0.105;
    }
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    seen = linear_of(seen);
#endif
    // It is lit already: what is bright in it is not to blaze when it is lit over again.
    // (and what was made vivid once is not to be made vivid twice, where someone is to be known by it).
    seen = pow(seen, vec3(mix(1.0, 0.7, held)));
    seen = mix(seen, vec3(dot(seen, vec3(0.3, 0.55, 0.15))), 0.3 * held);
    seen *= mix(0.8, 0.95, held) / (1.0 + 1.6 * max(seen.r, max(seen.g, seen.b)));
    vec3 soak = mix(vec3(0.75, 0.08, 0.65) * mix(1.0, 0.7, held), vec3(14.0), cooked);
    vec3 clear = exp(-soak * path) * (1.0 - 0.55 * pow(1.0 - facing, 3.0));
    // Its own colour, the more the deeper: pale and yellow where it is thin, dark in the middle of it.
    float body = 1.0 - exp(-1.3 * path);
    vec3 own = mix(jelly * vec3(1.35, 1.2, 1.0), jelly * mix(vec3(0.5, 0.78, 0.5), vec3(0.8, 1.0, 0.75), held), smoothstep(0.12, 0.85, path));
    float grain = 0.5 + 0.5 * lumps(v_world);
    // Fire: it goes brown and then black from the thin places inward, embers in the cracks of the crust.
    float crust = clamp(cooked * 1.9 - 0.9 * grain, 0.0, 1.0);
    own = mix(own, mix(vec3(0.30, 0.20, 0.05), mix(vec3(0.03, 0.026, 0.022), vec3(0.11, 0.10, 0.09), smoothstep(0.55, 0.95, grain) * smoothstep(0.7, 1.0, cooked)), smoothstep(0.35, 0.9, crust)), smoothstep(0.0, 0.5, crust));
    // Light comes down into it from above.
    float above = 0.62 + 0.5 * (0.5 + 0.5 * normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz).y);
    ALBEDO = own * mix(body * mix(0.55, 0.42, held) * above, 1.0, crust);
    vec3 glow = jelly * vec3(0.55, 1.0, 0.35) * (0.10 + 0.17 * (1.0 - smoothstep(0.0, 0.35, path)) + 0.13 * smoothstep(0.3, 0.9, path)) * above * (1.0 - crust) * mix(1.0, 0.72, held);
    // Its edge, pale where the sky lies in it.
    float rim = pow(1.0 - facing, 2.6) * (0.35 + 0.65 * above);
    ALBEDO = mix(ALBEDO, vec3(0.62, 0.8, 0.55), 0.55 * rim * (1.0 - crust));
    float crack = smoothstep(0.045, 0.012, abs(grain - 0.5)) * smoothstep(0.35, 0.7, crust) * smoothstep(1.05, 0.55, cooked);
    EMISSION = seen * clear * (1.0 - crust) + glow + vec3(1.5, 0.36, 0.04) * crack;
    BACKLIGHT = jelly * 0.6 * (1.0 - crust);
    NORMAL = n;
    ROUGHNESS = mix(0.07, 0.85, crust);
    SPECULAR = mix(0.5, 0.2, crust);
    RIM = 0.45 * (1.0 - crust);
    RIM_TINT = 0.35;
}
";

    private static ShaderMaterial? _look;
    private static StandardMaterial3D? _shadow;

    public readonly JellySkin Skin = new();
    private readonly ArrayMesh _mesh = new();
    private readonly MeshInstance3D _shown, _shade;
    private readonly Godot.Collections.Array _arrays = new();
    private Vector3[] _at = Array.Empty<Vector3>(), _normal = Array.Empty<Vector3>();
    private Vector2[] _uv = Array.Empty<Vector2>();
    private Color[] _colours = Array.Empty<Color>();
    private int[] _faces = Array.Empty<int>();

    /// <summary>What colour it is, how far cooked (0..1), and how wide the cells of its grid are to be (metres).</summary>
    public Color Colour;
    public float Cooked, Cell;
    /// <summary>How clear it is (0..1), for whoever is inside it to be made out.</summary>
    public float Held;
    /// <summary>Whether it is made again this frame, or shown as it was (far off, every other frame does).</summary>
    public bool Fresh;

    public static ShaderMaterial Look => _look ??= new ShaderMaterial { Shader = new Shader { Code = Code } };

    public JellyHeap(Node3D owner)
    {
        _shadow ??= new StandardMaterial3D { AlbedoColor = Colors.White };
        _shown = new MeshInstance3D { Mesh = _mesh, MaterialOverride = Look, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _shade = new MeshInstance3D { Mesh = _mesh, MaterialOverride = _shadow, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly };
        owner.AddChild(_shown);
        owner.AddChild(_shade);
        _arrays.Resize((int)Mesh.ArrayType.Max);
    }

    public void Hide() => _shown.Visible = _shade.Visible = false;

    /// <summary>Hands the skin as made to the engine. On the game's own thread.</summary>
    public void Send()
    {
        int n = Skin.Corners, m = Skin.Indices;
        _shown.Visible = _shade.Visible = m > 0;
        if (m == 0) return;
        // Room to spare, so that it is not made anew every frame: what is not used is one point, over and over.
        if (_at.Length < n || _at.Length > 4 * n + 1024)
        {
            int size = (n + n / 4 + 255) & ~255;
            (_at, _normal, _uv, _colours) = (new Vector3[size], new Vector3[size], new Vector2[size], new Color[size]);
        }
        if (_faces.Length < m || _faces.Length > 4 * m + 6144) _faces = new int[(m + m / 4 + 1535) / 768 * 768];
        Array.Copy(Skin.At, _at, n);
        Array.Copy(Skin.Normal, _normal, n);
        Array.Copy(Skin.Faces, _faces, m);
        Array.Fill(_at, Skin.At[0], n, _at.Length - n);
        Array.Fill(_normal, Vector3.Up, n, _normal.Length - n);
        Array.Clear(_faces, m, _faces.Length - m);
        for (int k = 0; k < n; k++) _uv[k] = new Vector2(Skin.Thick[k], Held > 0f ? -Held : Cooked);
        Array.Fill(_colours, Colour);
        _arrays[(int)Mesh.ArrayType.Vertex] = _at;
        _arrays[(int)Mesh.ArrayType.Normal] = _normal;
        _arrays[(int)Mesh.ArrayType.TexUV] = _uv;
        _arrays[(int)Mesh.ArrayType.Color] = _colours;
        _arrays[(int)Mesh.ArrayType.Index] = _faces;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
    }
}
