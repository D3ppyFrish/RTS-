using Godot;

namespace Rts.Game;

/// <summary>
/// Terrain and water materials, with the height slice: everything above a chosen height is cut away so
/// tunnels and caves can be seen. Where the cut opens up solid ground the inside of the terrain mesh shows,
/// and it is drawn as flat dark earth, so a sliced hill reads as a solid cross-section. With fog of war
/// (<see cref="FogOfWar"/>) ground never seen is flat black, unlit so that nothing of its shape shows, and
/// ground not in sight now is dimmed and greyed.
/// </summary>
public sealed class TerrainMaterials
{
    // Fog of war, shared by the shaders: the fog texture has a texel per column, 0 for never seen, a half
    // for seen before and 1 for in sight; filtered, so its edges are soft. fog_at gives how far a point has
    // been seen (x) and is in sight now (y); fogged greys and dims a colour out of sight, and fades it out
    // where never seen, where the shaders draw the flat UNSEEN colour instead (emitted, so unlit).
    internal const string FogCode = @"
uniform sampler2D fog_map : filter_linear, repeat_disable, hint_default_white;
uniform vec2 fog_size = vec2(256.0);
uniform float fog_on = 0.0;
const vec3 UNSEEN = vec3(0.008, 0.009, 0.012);
varying vec2 v_fog_xz;
vec2 fog_at(vec2 xz) {
    if (fog_on < 0.5) return vec2(1.0);
    float f = texture(fog_map, xz / fog_size).r;
    return vec2(smoothstep(0.15, 0.4, f), smoothstep(0.65, 0.9, f));
}
vec3 fogged(vec3 c, vec2 fog) {
    vec3 dim = mix(vec3(dot(c, vec3(0.3, 0.59, 0.11))), c, 0.4) * 0.5;
    return mix(dim, c, fog.y) * fog.x;
}
// Whether this is not the camera's picture but the land drawn for the lighting, straight on (orthographic): the
// sun's shadows, and the field the traced light is cast through (WorldLighting). That field keeps the land's own
// colours, whatever the fog of war hides just now: it is not drawn again as the fog moves.
bool for_light(mat4 projection) { return projection[3][3] > 0.5; }
vec2 fog_seen(vec2 xz, mat4 projection) { return for_light(projection) ? vec2(1.0) : fog_at(xz); }
";

    // The look of blocks, shared by the shaders. Vertex colours are picked as on screen (sRGB), so they are
    // turned linear for lighting. Each block gets a slightly different shade of its colour, and a faint
    // darker line along its edges, so the land reads as blocks the way the mood board's does; the lines fade
    // out when zoomed far out, where they would shimmer. The vertex colour's alpha says what a surface is
    // (see ChunkMesher.FineMark): building detail gets neither, glowing blocks shine, leaves sway in the wind
    // (sway, from the vertex shader). In the rain the tops of blocks darken and catch the light (wet). On muddy
    // ground (mud, from the rules' wet ground) the tops of grass and soil turn to patches of brown mud with
    // shining puddles between them.
    private const string LookCode = @"
uniform float block_size = 0.5;
uniform float wind = 0.2;
uniform float wet = 0.0;
uniform float mud = 0.0;
uniform float night_glow = 0.0;
uniform float glow_gain = 1.0;
uniform float low_poly = 0.0;
varying vec3 v_world;
bool is_leaf(float mark) { return mark > 0.25 && mark < 0.5; }
// Low-poly ground (LowPolyMesher.SmoothMark): smoothed, faceted, lit as it is (no voxel steps or block grid).
bool is_smooth(float mark) { return mark > 0.91 && mark < 0.96; }
// Low-poly grass, flowers, reeds and bushes (LowPolyFoliage.GrassMark): flat-shaded, swaying at the tips (UV.x).
bool is_grass(float mark) { return mark > 0.2 && mark < 0.24; }
// Everything flat-shaded: low-poly ground, plants and leaves (LowPolyFoliage.SmoothLeafMark).
bool is_flat(float mark) { return is_smooth(mark) || is_grass(mark) || (mark > 0.27 && mark < 0.295); }
// How far a leaf vertex moves: the same for every face meeting at a point, so the crown stays closed.
vec3 sway(vec3 world, float time) {
    float amp = block_size * (0.025 + 0.11 * wind);
    float gust = 0.7 + 0.3 * sin(time * 0.5 + world.x * 0.05);
    return vec3(sin(time * (1.3 + wind) + world.x * 0.45 + world.z * 0.3),
                0.0,
                cos(time * (1.1 + wind) + world.z * 0.4 + world.x * 0.2) * 0.6) * amp * gust;
}
varying vec3 v_world_normal;
// The size of the blocks a surface is made of, in whole blocks: a half for the half-size blocks of nearby
// ground (ChunkLod.Fine, marked in the mesh's UV), else 1. Fine voxels are an eighth of a whole block either way.
varying float v_scale;
float scale_of(vec2 uv) { return uv.x > 0.5 ? 0.5 : 1.0; }
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
float block_hash(vec3 p) {
    p = fract(p * 0.3183099 + vec3(0.71, 0.113, 0.419));
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}
vec3 block_look(vec3 c, float mark) {
    c = linear_of(c);
    if (mark > 0.5 && mark < 0.6) return c * 0.3; // lava: dark under its glow
    if (mark > 0.6 && mark < 0.66) return c; // crystal
    if (is_flat(mark)) return c; // low-poly ground, plants and leaves: flat colour per facet, set in the mesh
    float voxels = 8.0 * v_scale;
    vec3 inside = v_world / (block_size * v_scale) - v_world_normal * 0.02;
    // Each fine voxel (an eighth of a block) a slightly different shade: the grain of the voxel style.
    // It fades out far away, where it would shimmer.
    float px = max(fwidth(inside.x), max(fwidth(inside.y), fwidth(inside.z)));
    float grain = (block_hash(floor(inside * voxels) + 0.5) - 0.5) * (1.0 - smoothstep(0.04, 0.12, px * voxels / 8.0));
    if (mark < 0.95 && (!is_leaf(mark) || mark < 0.34)) return c * (1.0 + 0.2 * grain); // fine voxels have no block grid
    c *= (0.9 + 0.17 * block_hash(floor(inside))) * (1.0 + 0.22 * grain);
    vec3 f = fract(inside);
    vec3 a = abs(v_world_normal);
    vec2 uv = a.y > 0.5 ? f.xz : a.x > 0.5 ? f.yz : f.xy;
    vec2 e = min(uv, 1.0 - uv);
    float line = 0.48 / voxels; // as wide on a half-size block as on a whole one
    float edge = (1.0 - smoothstep(0.0, max(line, px), min(e.x, e.y))) * (1.0 - smoothstep(0.05, 0.15, px));
    return c * (1.0 - 0.22 * edge);
}
// Where a fragment is lit from: the middle of the fine voxel (an eighth of a block) it lies on, lifted just
// off the face. Shadows and lamplight then fall voxel by voxel, in steps, as in the rest of the voxel look.
vec3 voxel_light_vertex(mat4 view) {
    float fine = block_size / 8.0;
    vec3 cell = (floor(v_world / fine - v_world_normal * 0.01) + 0.5) * fine;
    vec3 n = normalize(v_world_normal);
    return (view * vec4(cell + n * fine * 0.5, 1.0)).xyz;
}
vec3 block_glow(vec3 c, float mark) {
    if (mark <= 0.5 || mark >= 0.75) return vec3(0.0);
    // Lava: slow bright veins that flow across a darker crust.
    if (mark < 0.6) {
        vec2 p = low_poly > 0.5 ? v_world.xz * 3.0 // smooth flow over low-poly ground
            : floor(v_world.xz / block_size * 4.0) * block_size / 4.0 * 3.0; // in pixels of a quarter block
        float flow = sin(p.x * 2.3 + sin(p.y * 1.9 + TIME * 0.5) * 2.0 + TIME * 0.7);
        flow += sin(p.y * 2.1 - sin(p.x * 1.6 - TIME * 0.35) * 2.0 - TIME * 0.4);
        float crust = smoothstep(1.1, 1.8, abs(flow));
        return linear_of(c) * mix(0.95, 0.2, crust) * glow_gain;
    }
    // Windows: dark glass by day, warm lamplight from inside by night.
    if (mark > 0.66) return vec3(1.0, 0.5, 0.17) * 3.2 * night_glow;
    // Crystal pulses slowly.
    float pulse = 0.85 + 0.15 * sin(TIME * 1.4 + v_world.x * 0.7 + v_world.z * 0.5);
    return linear_of(c) * 2.2 * pulse * mix(1.0, glow_gain, 0.5);
}
";


    // See-through canopies over units (issue #311, CanopyMask): canopy_map has a texel per column of a window
    // (CanopyMask.Size on a side) whose corner is the column canopy_origin, the height of the feet (blocks, plus
    // one) of a unit you see standing within 2 columns of it, or 0. A leaf follows the view ray on from itself: where the
    // ray passes through a unit, or the leaf hangs over one, most of its pixels are dropped (a fine dither), so the
    // unit shows through. Not in the sun's shadow pass (drawn with an orthographic projection): the leaves still
    // cast their shade.
    private const string CanopyCode = @"
uniform sampler2D canopy_map : filter_nearest, repeat_disable;
uniform vec2 canopy_origin = vec2(0.0);
uniform float canopy_on = 0.0;
const int CANOPY_SIZE = 256;
float canopy_feet(vec3 q) {
    ivec2 c = ivec2(floor(q.xz / block_size)) - ivec2(canopy_origin);
    if (c.x < 0 || c.y < 0 || c.x >= CANOPY_SIZE || c.y >= CANOPY_SIZE) return -1.0;
    float f = texelFetch(canopy_map, c, 0).r;
    return f > 0.0 ? (f - 1.0) * block_size : -1.0;
}
bool canopy_hides(vec3 p, vec3 eye) {
    float under = canopy_feet(p);
    if (under >= 0.0 && p.y > under && p.y < under + block_size * 16.0) return true;
    vec3 d = normalize(p - eye);
    if (d.y > -0.05) return false;
    // Far enough on for the crown of a big tree high over a unit, seen from low down.
    float stride = block_size * 0.7;
    for (int k = 1; k < 56; k++) {
        vec3 q = p + d * (float(k) * stride);
        float feet = canopy_feet(q);
        if (feet >= 0.0 && q.y >= feet - block_size * 0.5 && q.y <= feet + block_size * 2.5) return true;
    }
    return false;
}
float canopy_bayer(vec2 frag) {
    ivec2 b = ivec2(mod(frag, 4.0));
    int m[16] = int[](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);
    return (float(m[b.x + b.y * 4]) + 0.5) / 16.0;
}
bool canopy_clear(float mark, vec3 world, vec3 cam, vec2 frag, mat4 projection) {
    if (canopy_on < 0.5 || !is_leaf(mark) || projection[3][3] > 0.5) return false;
    return canopy_bayer(frag) < 0.85 && canopy_hides(world, cam);
}
";

    // Without the slice: plain vertex colours, back faces culled, no discard (keeps early depth testing).
    private const string OpaqueCode = @"
shader_type spatial;
render_mode cull_back;
" + FogCode + LookCode + CanopyCode + @"
void vertex() {
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
    v_fog_xz = v_world.xz;
    v_scale = scale_of(UV);
    if (is_leaf(COLOR.a)) VERTEX += sway(v_world, TIME);
    else if (is_grass(COLOR.a)) VERTEX += sway(v_world, TIME * 1.4) * UV.x * 1.5;
}
void fragment() {
    if (canopy_clear(COLOR.a, v_world, CAMERA_POSITION_WORLD, FRAGCOORD.xy, PROJECTION_MATRIX)) discard;
    vec2 fog = fog_seen(v_fog_xz, PROJECTION_MATRIX);
    if (!is_flat(COLOR.a)) LIGHT_VERTEX = voxel_light_vertex(VIEW_MATRIX);
    float wet_top = wet * smoothstep(0.5, 0.9, v_world_normal.y);
    vec3 base = block_look(COLOR.rgb, COLOR.a);
    // Mud: only plain blocks of soft ground (greenish grass or darker brown soil, not pale sand, grey stone or roads).
    vec3 cc = COLOR.rgb;
    float soft = COLOR.a > 0.91 && cc.g > cc.b * 1.2 && (cc.g > cc.r || cc.r > cc.b * 1.5) && cc.r + cc.g + cc.b < 1.5 ? 1.0 : 0.0;
    float patch = block_hash(floor(v_world / (block_size * 0.25)) + 3.7);
    float mud_top = mud * soft * smoothstep(0.5, 0.9, v_world_normal.y) * smoothstep(0.35, 0.75, patch + mud * 0.25);
    float puddle = mud_top * step(0.8, patch);
    base = mix(base, vec3(0.085, 0.055, 0.03), mud_top * 0.6);
    ALBEDO = fogged(base, fog) * (1.0 - 0.3 * wet_top);
    SPECULAR = (0.3 + 0.3 * wet_top + 0.4 * puddle) * fog.x;
    ROUGHNESS = 0.9 - 0.55 * wet_top - 0.3 * puddle;
    EMISSION = UNSEEN * (1.0 - fog.x) + block_glow(COLOR.rgb, COLOR.a) * fog.x;
}
";

    // With the slice: fragments above the cut are dropped, and so are the undersides of the first hidden
    // layer, which lie exactly on the cut. The back faces the cut exposes are drawn as the cut surface: a
    // flat earth colour (emitted, so no lighting or shadow speckle) with the block grid of the cut plane.
    private const string OpaqueSlicedCode = @"
shader_type spatial;
render_mode cull_disabled;
uniform float slice_y = 100000.0;
uniform vec3 cut_color : source_color = vec3(0.30, 0.23, 0.17);
varying float v_world_y;
varying float v_normal_y;
" + FogCode + LookCode + CanopyCode + @"
void vertex() {
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_normal = (MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz;
    v_world_y = v_world.y;
    v_normal_y = v_world_normal.y;
    v_fog_xz = v_world.xz;
    v_scale = scale_of(UV);
    if (is_leaf(COLOR.a)) VERTEX += sway(v_world, TIME);
    else if (is_grass(COLOR.a)) VERTEX += sway(v_world, TIME * 1.4) * UV.x * 1.5;
}
void fragment() {
    if (v_world_y > slice_y + 0.002 || (v_world_y > slice_y - 0.002 && v_normal_y < -0.5)) discard;
    if (FRONT_FACING && canopy_clear(COLOR.a, v_world, CAMERA_POSITION_WORLD, FRAGCOORD.xy, PROJECTION_MATRIX)) discard;
    // The cut surface is only for the camera: the traced light sees the land as it is, cut open (it is drawn
    // from every side, so half of it would count as the cut and glow).
    if (FRONT_FACING || for_light(PROJECTION_MATRIX)) {
        vec2 fog = fog_seen(v_fog_xz, PROJECTION_MATRIX);
        if (!is_flat(COLOR.a)) LIGHT_VERTEX = voxel_light_vertex(VIEW_MATRIX);
        ALBEDO = fogged(block_look(COLOR.rgb, COLOR.a), fog);
        SPECULAR = 0.3 * fog.x;
        ROUGHNESS = 0.9;
        EMISSION = UNSEEN * (1.0 - fog.x) + block_glow(COLOR.rgb, COLOR.a) * fog.x;
    } else {
        // Where the view ray crosses the cut plane, for a block grid that stays put as the camera moves.
        vec3 cam = INV_VIEW_MATRIX[3].xyz;
        vec3 world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
        vec3 dir = world - cam;
        vec2 onCut = dir.y < -0.0001 ? (cam + dir * ((slice_y - cam.y) / dir.y)).xz : world.xz;
        vec2 cell = floor(onCut / block_size);
        float checker = mod(cell.x + cell.y, 2.0);
        vec2 fog = fog_at(onCut);
        ALBEDO = vec3(0.0);
        SPECULAR = 0.0;
        EMISSION = fogged(cut_color * (0.9 + 0.1 * checker), fog) + UNSEEN * (1.0 - fog.x);
    }
}
";

    // Water: deep and clear, more opaque where it is seen at a low angle. Its surface (vertices marked in UV.x,
    // see LowPolyMesher.BuildWater) rolls in slow, soft waves, and each triangle is lit flat, as a facet of
    // low-poly water: the facets catch the sun (and the moon) in turn as the waves pass. Each facet mirrors the
    // sky, the more the lower it is seen from: the sky as it is drawn (sky_top, sky_horizon, from WorldLighting),
    // not the engine's own reflection of it, which is the sky as it lights the world (see WorldLighting.SetSky)
    // and at night far brighter than the one seen. So the engine's ambient light is off here and added by hand.
    private const string WaterCode = @"
shader_type spatial;
render_mode blend_mix, cull_back, depth_draw_opaque, ambient_light_disabled;
uniform float slice_y = 100000.0;
uniform float wave_height = 0.07;
uniform vec3 sky_top : source_color = vec3(0.28, 0.5, 0.86);
uniform vec3 sky_horizon : source_color = vec3(0.74, 0.84, 0.94);
uniform vec3 ambient : source_color = vec3(0.68, 0.76, 0.88);
uniform float ambient_energy = 0.55;
varying float v_world_y;
varying float v_normal_y;
varying vec3 v_world;
" + FogCode + @"
vec3 linear_of(vec3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }
float wave(vec2 p, float t) {
    return sin(p.x * 1.7 + p.y * 0.6 + t * 1.3) * 0.45
         + sin(p.y * 2.2 - p.x * 0.8 - t * 1.0) * 0.35
         + sin((p.x + p.y) * 3.4 + t * 2.1) * 0.2;
}
void vertex() {
    v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_world_y = v_world.y;
    v_normal_y = (MODEL_MATRIX * vec4(NORMAL, 0.0)).y;
    v_fog_xz = v_world.xz;
    if (UV.x > 0.5) {
        float h = wave(v_world.xz, TIME) * wave_height;
        VERTEX.y += h;
        v_world.y += h;
    }
}
void fragment() {
    if (v_world_y > slice_y + 0.002 || (v_world_y > slice_y - 0.002 && v_normal_y < -0.5)) discard;
    vec2 fog = fog_at(v_fog_xz);
    vec3 c = mix(linear_of(COLOR.rgb), vec3(0.03, 0.27, 0.44), 0.6);
    if (v_normal_y > 0.5) {
        // The facet's own normal, from how its position changes across the screen: flat over the triangle.
        vec3 n = normalize(cross(dFdy(VERTEX), dFdx(VERTEX)));
        if (dot(n, NORMAL) < 0.0) n = -n;
        NORMAL = n;
        // Facets turned toward the light a touch lighter, as a painted low-poly sea.
        vec3 wn = (INV_VIEW_MATRIX * vec4(n, 0.0)).xyz;
        c *= 0.92 + 2.5 * clamp(wn.x * 0.6 + wn.z * 0.4, -0.08, 0.12);
    }
    float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
    float fresnel = pow(1.0 - facing, 4.0);
    // The sky in the water: where the view, mirrored in the facet, meets the sky.
    vec3 mirrored = (INV_VIEW_MATRIX * vec4(reflect(-VIEW, NORMAL), 0.0)).xyz;
    vec3 sky = mix(sky_horizon, sky_top, 1.0 - pow(1.0 - clamp(mirrored.y, 0.0, 1.0), 4.0));
    float mirror = 0.03 + 0.97 * pow(1.0 - facing, 5.0);
    ALBEDO = fogged(c, fog);
    ROUGHNESS = 0.25;
    METALLIC = 0.0;
    SPECULAR = 0.45 * fog.x;
    EMISSION = UNSEEN * (1.0 - fog.x) + fogged(c * ambient * ambient_energy * (1.0 - mirror) + sky * mirror, fog);
    ALPHA = mix(min(1.0, COLOR.a + 0.1), 1.0, fresnel * 0.5);
}
";

    // A falling piece (FallingRenderer): blocks with the look they had standing. The piece's mesh is in the
    // world's coordinates where it broke off, so in its own space every block has the shade, grain and grid
    // it had, and they move and tip with it. Lit where it is now; no fog (a piece out of sight is not drawn)
    // and no slice (it is in the air). Both sides of a face are drawn: a broken piece is open in places.
    private const string PieceCode = @"
shader_type spatial;
render_mode cull_disabled;
" + LookCode + @"
void vertex() {
    v_world = VERTEX;
    v_world_normal = NORMAL;
    v_scale = scale_of(UV);
}
void fragment() {
    ALBEDO = block_look(COLOR.rgb, COLOR.a);
    SPECULAR = 0.3;
    ROUGHNESS = 0.9;
    EMISSION = block_glow(COLOR.rgb, COLOR.a);
}
";

    // A chunk that has come off a falling piece (a particle): its colour, lit as the ground is, and a little
    // darker, as the ground's sides are (ChunkMesher.Shade), so it does not stand out from what it came off.
    private const string ChunkCode = @"
shader_type spatial;
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
void fragment() {
    ALBEDO = linear_of(COLOR.rgb * 0.9);
    SPECULAR = 0.3;
    ROUGHNESS = 0.9;
}
";

    private readonly Shader _opaqueShader = new() { Code = OpaqueCode };
    private readonly Shader _slicedShader = new() { Code = OpaqueSlicedCode };

    public ShaderMaterial Opaque { get; }
    public ShaderMaterial Water { get; }
    /// <summary>For the ground of a falling piece: the look of <see cref="Opaque"/>, carried along with the piece.</summary>
    public ShaderMaterial Piece { get; }
    /// <summary>For the chunks that come off a falling piece.</summary>
    public ShaderMaterial Chunk { get; }

    public TerrainMaterials()
    {
        Opaque = new ShaderMaterial { Shader = _opaqueShader };
        Water = new ShaderMaterial { Shader = new Shader { Code = WaterCode } };
        Piece = new ShaderMaterial { Shader = new Shader { Code = PieceCode } };
        Chunk = new ShaderMaterial { Shader = new Shader { Code = ChunkCode } };
    }

    private bool _lowPoly;

    /// <summary>Whether the ground is drawn low-poly (see <see cref="ChunkRenderer.LowPoly"/>): lava then flows smoothly.</summary>
    public void SetLowPoly(bool on)
    {
        _lowPoly = on;
        Opaque.SetShaderParameter("low_poly", on ? 1f : 0f);
    }

    /// <summary>Cuts away everything above world height <paramref name="sliceY"/> (metres), or nothing if null.</summary>
    /// <summary>How hard the wind blows (0 to 1, sways the trees) and how wet the ground is (0 to 1).</summary>
    public void SetWeather(float wind, float wet, float mud = 0)
    {
        if (Mathf.IsEqualApprox(wind, _wind) && Mathf.IsEqualApprox(wet, _wet) && Mathf.IsEqualApprox(mud, _mud)) return;
        (_wind, _wet, _mud) = (wind, wet, mud);
        Opaque.SetShaderParameter("wind", wind);
        Opaque.SetShaderParameter("wet", wet);
        Opaque.SetShaderParameter("mud", mud);
    }

    /// <summary>The sky the water mirrors and the light it lies in (see <see cref="WorldLighting"/>).</summary>
    public void SetSky(Color top, Color horizon, Color ambient, float ambientEnergy)
    {
        if (top == _skyTop && horizon == _skyHorizon && ambient == _ambient && Mathf.IsEqualApprox(ambientEnergy, _ambientEnergy)) return;
        (_skyTop, _skyHorizon, _ambient, _ambientEnergy) = (top, horizon, ambient, ambientEnergy);
        Water.SetShaderParameter("sky_top", top);
        Water.SetShaderParameter("sky_horizon", horizon);
        Water.SetShaderParameter("ambient", ambient);
        Water.SetShaderParameter("ambient_energy", ambientEnergy);
    }

    private Color _skyTop, _skyHorizon, _ambient;
    private float _ambientEnergy = -1f;

    /// <summary>How much windows glow with lamplight (0 by day, 1 at night).</summary>
    public void SetNight(float glow)
    {
        if (Mathf.IsEqualApprox(glow, _night)) return;
        _night = glow;
        Opaque.SetShaderParameter("night_glow", glow);
        Piece.SetShaderParameter("night_glow", glow);
    }

    /// <summary>
    /// How much brighter than drawn lava glows, and crystal by half as much: 1 on the compatibility renderer, more on
    /// the full one, where what is brighter than white blooms and, with traced light, lights the rock round it.
    /// </summary>
    public void SetGlowGain(float gain)
    {
        if (Mathf.IsEqualApprox(gain, _glowGain)) return;
        _glowGain = gain;
        Opaque.SetShaderParameter("glow_gain", gain);
        Piece.SetShaderParameter("glow_gain", gain);
    }

    private float _night = -1f, _glowGain = 1f;
    private float _wind = -1f, _wet = -1f, _mud = -1f;
    private readonly System.Collections.Generic.List<ShaderMaterial> _tracked = new();

    /// <summary>Keeps <paramref name="m"/>'s fog of war (a shader with <see cref="FogCode"/>) in step with the terrain's.</summary>
    public void Track(ShaderMaterial m)
    {
        _tracked.Add(m);
        SetFog(_fog, _fogSize);
    }

    public void SetSlice(float? sliceY)
    {
        Opaque.Shader = sliceY == null ? _opaqueShader : _slicedShader;
        if (_wind >= 0)
        {
            Opaque.SetShaderParameter("wind", _wind);
            Opaque.SetShaderParameter("wet", _wet);
            Opaque.SetShaderParameter("mud", _mud);
        }
        if (_night >= 0) Opaque.SetShaderParameter("night_glow", _night);
        Opaque.SetShaderParameter("glow_gain", _glowGain);
        Opaque.SetShaderParameter("low_poly", _lowPoly ? 1f : 0f);
        if (_canopy != null) SetCanopy(_canopy, _canopyOrigin);
        float y = sliceY ?? 100000f;
        if (sliceY != null) Opaque.SetShaderParameter("slice_y", y);
        Water.SetShaderParameter("slice_y", y);
        SetFog(_fog, _fogSize); // the other shader has its own parameters
    }

    private Texture2D? _fog;
    private Vector2 _fogSize;
    private Texture2D? _canopy;
    private Vector2I _canopyOrigin;
    private Shader? _canopyShader;

    /// <summary>
    /// Leaves hiding a unit from the camera are drawn see-through (see
    /// <see cref="CanopyMask"/>): <paramref name="mask"/> is a window of columns with its corner at column
    /// <paramref name="origin"/>, or null for none.
    /// </summary>
    public void SetCanopy(Texture2D? mask, Vector2I origin)
    {
        bool same = mask == _canopy && origin == _canopyOrigin && _canopyShader == Opaque.Shader;
        (_canopy, _canopyOrigin, _canopyShader) = (mask, origin, Opaque.Shader);
        if (same) return;
        Opaque.SetShaderParameter("canopy_on", mask != null ? 1f : 0f);
        if (mask == null) return;
        Opaque.SetShaderParameter("canopy_map", mask);
        Opaque.SetShaderParameter("canopy_origin", new Vector2(origin.X, origin.Y));
    }

    /// <summary>Draws fog of war from <paramref name="fog"/> (a texel per column of a world of <paramref name="sizeMetres"/>), or none if null.</summary>
    public void SetFog(Texture2D? fog, Vector2 sizeMetres)
    {
        _fog = fog;
        _fogSize = sizeMetres;
        foreach (var m in System.Linq.Enumerable.Concat(new[] { Opaque, Water }, _tracked))
        {
            m.SetShaderParameter("fog_on", fog != null ? 1f : 0f);
            if (fog == null) continue;
            m.SetShaderParameter("fog_map", fog);
            m.SetShaderParameter("fog_size", sizeMetres);
        }
    }
}
