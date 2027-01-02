using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Meshing;

namespace Rts.Game.Detail;

/// <summary>
/// What a fine voxel is drawn as: a colour (alpha 0 means "team colour", with red holding the shade, as in
/// <see cref="UnitModels"/>) and a surface (<see cref="Surface"/>) that the shader adds a pattern to.
/// </summary>
public readonly record struct FineMaterial(Color Colour, Surface Surface = Surface.Plain);

/// <summary>Surface patterns the detail shader draws on a face, so the geometry only has to give the shape.</summary>
public enum Surface
{
    Plain = 0,
    /// <summary>Staggered stone blocks with mortar between them.</summary>
    Brick = 1,
    /// <summary>Planks with grain, running along the longer side.</summary>
    Planks = 2,
    /// <summary>Overlapping roof shingles in rows.</summary>
    Shingles = 3,
    /// <summary>Gives off light: fire, crystals, lit windows.</summary>
    Glow = 4,
    /// <summary>Polished metal: helmets, blades, studs.</summary>
    Metal = 5,
}

/// <summary>
/// A box of fine voxels being built up for one model, with its own palette. Coordinates can be negative
/// (a unit model is centred on x and z); the box grows to fit what is put in it, up to the bounds given.
/// Cell 0 is empty; every other value indexes <see cref="Palette"/>.
/// </summary>
public sealed class FineGrid
{
    public readonly int X0, Y0, Z0, NX, NY, NZ;
    public readonly byte[] Cells;
    public readonly List<FineMaterial> Palette = new() { default };
    private readonly Dictionary<FineMaterial, byte> _index = new();

    public FineGrid(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        X0 = x0; Y0 = y0; Z0 = z0;
        NX = x1 - x0 + 1; NY = y1 - y0 + 1; NZ = z1 - z0 + 1;
        Cells = new byte[NX * NY * NZ];
        _index[default] = 0; // the empty material clears
    }

    /// <summary>The palette entry for a material, added the first time it is used.</summary>
    public byte Of(FineMaterial m)
    {
        if (_index.TryGetValue(m, out var b)) return b;
        if (Palette.Count >= 250) throw new InvalidOperationException("Too many materials in one fine model");
        b = (byte)Palette.Count;
        Palette.Add(m);
        _index[m] = b;
        return b;
    }

    public bool Inside(int x, int y, int z) =>
        x >= X0 && y >= Y0 && z >= Z0 && x < X0 + NX && y < Y0 + NY && z < Z0 + NZ;

    private int Index(int x, int y, int z) => ((y - Y0) * NZ + (z - Z0)) * NX + (x - X0);

    public byte Get(int x, int y, int z) => Inside(x, y, z) ? Cells[Index(x, y, z)] : (byte)0;

    public void Set(int x, int y, int z, byte c)
    {
        if (Inside(x, y, z)) Cells[Index(x, y, z)] = c;
    }

    public void Set(int x, int y, int z, FineMaterial m) => Set(x, y, z, Of(m));

    /// <summary>Fills the box [x0, x1] x [y0, y1] x [z0, z1] (inclusive, any order).</summary>
    public FineGrid Box(int x0, int y0, int z0, int x1, int y1, int z1, FineMaterial m)
    {
        byte c = Of(m);
        Fill(x0, y0, z0, x1, y1, z1, c);
        return this;
    }

    public FineGrid Clear(int x0, int y0, int z0, int x1, int y1, int z1)
    {
        Fill(x0, y0, z0, x1, y1, z1, 0);
        return this;
    }

    private void Fill(int x0, int y0, int z0, int x1, int y1, int z1, byte c)
    {
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        if (z0 > z1) (z0, z1) = (z1, z0);
        x0 = Math.Max(x0, X0); y0 = Math.Max(y0, Y0); z0 = Math.Max(z0, Z0);
        x1 = Math.Min(x1, X0 + NX - 1); y1 = Math.Min(y1, Y0 + NY - 1); z1 = Math.Min(z1, Z0 + NZ - 1);
        for (int y = y0; y <= y1; y++)
        for (int z = z0; z <= z1; z++)
        {
            if (x1 < x0) continue;
            Cells.AsSpan(Index(x0, y, z), x1 - x0 + 1).Fill(c);
        }
    }

    /// <summary>An upright cylinder of radius <paramref name="r"/> (voxels) round the column centre (cx, cz).</summary>
    public FineGrid Cylinder(float cx, float cz, float r, int y0, int y1, FineMaterial m)
    {
        byte c = Of(m);
        for (int z = (int)MathF.Floor(cz - r); z <= (int)MathF.Ceiling(cz + r); z++)
        for (int x = (int)MathF.Floor(cx - r); x <= (int)MathF.Ceiling(cx + r); x++)
        {
            float dx = x + 0.5f - cx, dz = z + 0.5f - cz;
            if (dx * dx + dz * dz > r * r) continue;
            for (int y = y0; y <= y1; y++) Set(x, y, z, c);
        }
        return this;
    }

    /// <summary>
    /// A cone (pointed roof) from radius <paramref name="r"/> at <paramref name="y0"/> to a point at
    /// <paramref name="y1"/>; <paramref name="square"/> makes it a pyramid.
    /// </summary>
    public FineGrid Cone(float cx, float cz, float r, int y0, int y1, FineMaterial m, bool square = false)
    {
        byte c = Of(m);
        for (int y = y0; y <= y1; y++)
        {
            float rr = r * (1f - (y - y0) / (float)(y1 - y0 + 1));
            for (int z = (int)MathF.Floor(cz - rr); z <= (int)MathF.Ceiling(cz + rr); z++)
            for (int x = (int)MathF.Floor(cx - rr); x <= (int)MathF.Ceiling(cx + rr); x++)
            {
                float dx = MathF.Abs(x + 0.5f - cx), dz = MathF.Abs(z + 0.5f - cz);
                bool inside = square ? dx <= rr && dz <= rr : dx * dx + dz * dz <= rr * rr;
                if (inside) Set(x, y, z, c);
            }
        }
        return this;
    }

    /// <summary>Number of filled voxels.</summary>
    public int Count()
    {
        int n = 0;
        foreach (var c in Cells) if (c != 0) n++;
        return n;
    }
}

/// <summary>
/// Turns a <see cref="FineGrid"/> into a mesh: visible faces merged into rectangles of one material with the
/// same greedy mesher the buildings use (<see cref="StructureMesher.Mesh"/>). The surface pattern goes in
/// UV.x for <see cref="DetailShader"/>, which also gives each voxel a little shade of its own from its
/// position, so merged rectangles still read as voxels.
/// </summary>
public static class FineModel
{
    private static readonly Vector3[] Normals =
    {
        Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward,
    };

    /// <summary>Baked light per face direction (+X, -X, +Y, -Y, +Z, -Z), milder than the old models'.</summary>
    private static readonly float[] Shade = { 0.9f, 0.9f, 1f, 0.6f, 0.82f, 0.78f };

    // Corners are counter-clockwise from outside; Godot treats clockwise as front-facing.
    private static readonly int[] Order = { 0, 2, 1, 0, 3, 2 };

    /// <summary>
    /// Meshes <paramref name="g"/> with voxels <paramref name="voxelSize"/> metres across; voxel (0, 0, 0)'s
    /// corner lands at the origin. Returns the mesh and how many triangles it has. With <paramref name="ao"/>,
    /// faces in nooks (between a leg and the body, under a plate's rim) are shaded darker
    /// (<see cref="StructureMesher.Mesh"/>'s ambient occlusion), which reads as depth in small voxels.
    /// </summary>
    public static (ArrayMesh Mesh, int Triangles) Build(FineGrid g, float voxelSize, bool ao = false)
    {
        // StructureMesher.Mesh draws faces against the grid's edge, so the model needs no padding.
        var quads = new List<FineQuad>();
        StructureMesher.Mesh(g.Cells, g.NX, g.NY, g.NZ, g.X0, g.Y0, g.Z0, quads, ao);
        var verts = new Vector3[quads.Count * 4];
        var normals = new Vector3[quads.Count * 4];
        var colours = new Color[quads.Count * 4];
        var uvs = new Vector2[quads.Count * 4];
        var indices = new int[quads.Count * 6];
        for (int q = 0; q < quads.Count; q++)
        {
            var quad = quads[q];
            var m = g.Palette[quad.Colour];
            float s = Shade[quad.Face] * (ao ? 0.62f + 0.38f * quad.AoAt(0) / 3f : 1f);
            var c = m.Colour.A < 0.5f ? new Color(m.Colour.R * s, 0, 0, 0) : new Color(m.Colour.R * s, m.Colour.G * s, m.Colour.B * s, 1);
            for (int k = 0; k < 4; k++)
            {
                var (x, y, z) = quad.Corner(k);
                verts[q * 4 + k] = new Vector3(x, y, z) * voxelSize;
                normals[q * 4 + k] = Normals[quad.Face];
                colours[q * 4 + k] = c;
                uvs[q * 4 + k] = new Vector2((int)m.Surface, 0);
            }
            for (int k = 0; k < 6; k++) indices[q * 6 + k] = q * 4 + Order[k];
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        if (quads.Count > 0) mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return (mesh, quads.Count * 2);
    }
}

/// <summary>
/// The shader detailed models are drawn with. Like the unit shader (team colour from the instance's custom
/// data, cut by the height slice), plus: a shade per voxel worked out from its position in the model, and the
/// surface patterns of <see cref="Surface"/> drawn per pixel (stone blocks, planks, shingles), which fade out
/// where they would be smaller than a pixel. Patterns cost no triangles, so a castle wall can be one
/// rectangle and still show every stone.
/// </summary>
public static class DetailShader
{
    /// <summary>
    /// What an instance's custom alpha says beside 1 for nothing: a colour washed over the whole unit, each of these
    /// plus how strongly (0..1). Pale (a hive unit molting, an illusion, faerie fire), sickly green (the plague, acid),
    /// flushed red (a swarm's frenzy, a blood rage), as the plain unit shader draws them too; and the cold light of a
    /// haunted ruin's shade; stone creeping up from the feet as a basilisk's stare takes a unit (<see cref="Stone"/>,
    /// plus how far: 1 is a statue). Charred: burnt black in patches, that much of it; Burning: the same with the fire still
    /// eating its way along their edges (DetailedUnits.Burns.cs). Husk: the dry, hollow shell one of the hive has molted out
    /// of, split down its back, that much of it crumbled away; Fresh: the new body, milky and wet, not yet hard
    /// (DetailedUnits.Hive.cs). <see cref="Whole"/> paints a part in the instance's colour alone, to see how it is rigged.
    /// </summary>
    public const float Pale = 2f, Sick = 4f, Flushed = 6f, Ghostly = 8f, Stone = 10f, Charred = 12f, Burning = 14f, Whole = 16f, Husk = 18f, Fresh = 20f;

    /// <summary>
    /// The wash of one drawn only up to a height in the world (<paramref name="y"/>, metres), and only over it, with a line of
    /// light along the cut: one unit turning into another (UnitRenderer.Arrivals.cs). Told by the height within 8 metres,
    /// which no unit is taller than half of, so that it is exact enough for the half-size numbers instances carry.
    /// </summary>
    public static float Under(float y) => -1f - Mathf.PosMod(y, 8f);
    public static float Over(float y) => -17f - Mathf.PosMod(y, 8f);

    public const string Code = @"
shader_type spatial;
render_mode cull_back;
uniform float slice_y = 100000.0;
uniform float voxels_per_m = 32.0;
// Models standing on the ground darken towards their foot (cheap contact shadow; SSAO is off in the
// Compatibility renderer). 0 turns it off.
uniform float foot_shadow_m = 0.0;
// A model drawn on its own (not in a MultiMesh) takes its team colour from here; alpha 0 means use the instance's.
uniform vec4 team_tint = vec4(0.0);
// Units get some punch (0 for scenery): colours pushed richer, and a rim of light in the owner's colour round the
// edges, so a unit stands out against the ground and its side reads at a glance.
uniform float pop = 0.0;
// How strong the rim of light in the owner's colour is.
uniform float rim_light = 1.0;
varying vec3 v_team;
varying vec4 v_col;
varying float v_world_y;
varying vec3 v_local;
varying vec3 v_nrm;
varying float v_mat;
varying float v_smooth;
// The colour washed over it and how strongly (see Pale, Sick, Flushed and Ghostly).
varying vec3 v_wash;
varying float v_washed;
varying float v_ghost;
// Stone creeping up it from the feet (a basilisk's stare): whether, how far above this part's origin its line is (metres;
// a statue's is far over its head), and how far above its origin this point is.
varying float v_stone;
varying float v_stone_line;
varying float v_stone_h;
// How much of it is burnt black, and whether the fire is still at the edges of that (see Charred and Burning).
varying float v_char;
varying float v_embers;
// Whether it is an empty shell and how much of that has crumbled, and how soft and new it is (see Husk and Fresh).
varying float v_husk;
varying float v_gone;
varying float v_fresh;
// Drawn only under (1) or over (-1) a height, and that height within 8 metres (see Under and Over).
varying float v_cut;
varying float v_cut_at;
// The blood on this part (DetailedUnits.Gore.cs): how much, the pattern it lies in, how it lies (0 soaked in, 1 on a blade,
// 2 spattered, 3 soaked in and still running), and where on the part as it was made this is, so that it stays where it is
// on the skin.
varying float v_blood;
varying float v_blood_seed;
varying float v_blood_lies;
varying vec3 v_rest;
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
float hash(vec3 p) {
    p = fract(p * vec3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return fract((p.x + p.y) * p.z);
}
float blotch(vec3 p) {
    vec3 c = floor(p), f = p - c;
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash(c), hash(c + vec3(1.0, 0.0, 0.0)), f.x), mix(hash(c + vec3(0.0, 1.0, 0.0)), hash(c + vec3(1.0, 1.0, 0.0)), f.x), f.y),
        mix(mix(hash(c + vec3(0.0, 0.0, 1.0)), hash(c + vec3(1.0, 0.0, 1.0)), f.x), mix(hash(c + vec3(0.0, 1.0, 1.0)), hash(c + vec3(1.0)), f.x), f.y), f.z);
}
// How far inside a patch of soaked in blood p is (over 0: inside it).
float soaked(vec3 p, float much) {
    return mix(0.24, 0.55, much) - (0.74 * blotch(p * 6.0) + 0.26 * blotch(p * 19.0));
}
// The same with the blood that has run down from above it: down a few narrow streams, each its own length.
float bloodied(vec3 p, float much) {
    float at = soaked(p, much);
    vec3 stream = vec3(floor(p.x * 46.0 + 0.7 * sin(p.y * 31.0)), 3.0, floor(p.z * 46.0 + 0.7 * sin(p.y * 27.0 + 2.0)));
    float far = hash(stream + floor(p * 0.01));
    if (far > 0.45) {
        far = (far - 0.45) * (0.10 + 0.22 * much);
        for (int i = 1; i < 4; i++) at = max(at, soaked(p + vec3(0.0, far * float(i) / 3.0, 0.0), much) - 0.03);
    }
    return at;
}
void vertex() {
    v_rest = VERTEX;
    // Blood is told by whole twos on top of the owner's colour.
    vec3 blood = floor(INSTANCE_CUSTOM.rgb * 0.5);
    v_blood = blood.r / 7.0;
    v_blood_seed = blood.g;
    v_blood_lies = blood.b;
    v_team = team_tint.a > 0.0 ? team_tint.rgb : INSTANCE_CUSTOM.rgb - blood * 2.0;
    v_col = COLOR;
    v_local = VERTEX;
    v_nrm = NORMAL;
    v_mat = UV.x;
    v_smooth = UV.y;
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
    float wash = INSTANCE_CUSTOM.a;
    int kind = wash > 1.5 && (wash < 15.5 || wash > 17.5) ? int(floor(wash * 0.5)) : 0;
    v_wash = kind == 1 ? vec3(0.93, 0.86, 0.74) : kind == 2 ? vec3(0.52, 0.62, 0.22) : kind == 3 ? vec3(0.86, 0.16, 0.10) : vec3(0.64, 0.78, 0.76);
    v_washed = kind > 0 && kind < 5 ? clamp(wash - float(kind) * 2.0, 0.0, 1.0) : 0.0;
    v_char = kind == 6 || kind == 7 ? clamp(wash - float(kind) * 2.0, 0.0, 1.0) : 0.0;
    v_embers = kind == 7 ? 1.0 : 0.0;
    v_ghost = kind == 4 ? 1.0 : 0.0;
    v_stone = kind == 5 ? 1.0 : 0.0;
    v_stone_line = wash > 10.9995 ? 100.0 : (wash - 10.5) * 8.0;
    v_stone_h = v_world_y - MODEL_MATRIX[3].y;
    v_husk = kind == 9 ? 1.0 : 0.0;
    v_gone = kind == 9 ? clamp(wash - 18.0, 0.0, 1.0) : 0.0;
    v_fresh = kind == 10 ? clamp(wash - 20.0, 0.0, 1.0) : 0.0;
    v_cut = wash < -16.5 ? -1.0 : wash < -0.5 ? 1.0 : 0.0;
    v_cut_at = wash < -16.5 ? -17.0 - wash : -1.0 - wash;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    float cut = 0.0;
    if (abs(v_cut) > 0.5) {
        // How far over the line this is; the line itself flickers a little.
        cut = mod(v_world_y - v_cut_at + 4.0, 8.0) - 4.0 + 0.02 * sin(v_local.x * 60.0 + v_local.z * 47.0 + TIME * 19.0);
        if (cut * v_cut > 0.0) discard;
    }
    // The owner's colour, a strong blue nudged toward green: the tonemapper turns strong blues purple.
    vec3 team = v_team;
    team.g += 0.3 * max(team.b - max(team.r, team.g), 0.0);
    vec3 base = v_col.a < 0.5 ? team * v_col.r : v_col.rgb;
    vec3 q = v_local * voxels_per_m;
    // The voxel this pixel is on: half a voxel inside the face.
    vec3 cell = floor(q - v_nrm * 0.5);
    // Low-poly faces (UV.y 1) are smooth: no shade of their own per voxel.
    float shade = v_smooth > 0.5 ? 1.0 : 0.93 + 0.14 * hash(cell);
    int mat = int(v_mat + 0.5);
    // Coordinates across the face, in voxels.
    vec2 uv = abs(v_nrm.x) > 0.5 ? q.zy : (abs(v_nrm.z) > 0.5 ? q.xy : q.xz);
    float px = max(fwidth(uv.x), fwidth(uv.y)); // voxels per pixel
    float detail = 1.0 - smoothstep(0.6, 1.6, px); // patterns fade before they shimmer
    float rough = 0.9;
    float metal = 0.0;
    vec3 emit = vec3(0.0);
    if (mat == 1) {
        float row = floor(uv.y / 4.0);
        float u = uv.x + mod(row, 2.0) * 4.0;
        vec2 f = vec2(mod(u, 8.0), mod(uv.y, 4.0));
        float stone = hash(vec3(floor(u / 8.0), row, floor(q.x * v_nrm.x + q.y * v_nrm.y + q.z * v_nrm.z) + 7.0));
        float w = max(px, 0.45);
        float mortar = max(1.0 - smoothstep(0.0, w, f.x), 1.0 - smoothstep(0.0, w, f.y));
        float bevel = smoothstep(7.0, 8.0, f.x) * 0.08 + smoothstep(3.0, 4.0, f.y) * 0.1;
        float s = mix(0.88 + 0.2 * stone - bevel, 0.7, mortar);
        shade *= mix(1.0, s, detail);
    } else if (mat == 2) {
        float along = abs(v_nrm.y) > 0.5 ? uv.x : uv.y;
        float across = abs(v_nrm.y) > 0.5 ? uv.y : uv.x;
        float plank = floor(across / 3.0);
        float gap = 1.0 - smoothstep(0.0, max(px, 0.35), mod(across, 3.0));
        float grain = 0.5 + 0.5 * sin(along * 1.7 + hash(vec3(plank, 1.0, 3.0)) * 40.0);
        float s = (0.85 + 0.2 * hash(vec3(plank, 5.0, 9.0))) * (0.95 + 0.06 * grain);
        shade *= mix(1.0, mix(s, 0.55, gap), detail);
    } else if (mat == 3) {
        float row = floor(q.y / 2.0);
        float u = (abs(v_nrm.x) > abs(v_nrm.z) ? q.z : q.x) + mod(row, 2.0) * 1.5;
        float tile = hash(vec3(floor(u / 3.0), row, 11.0));
        float lip = smoothstep(1.2, 2.0, mod(q.y, 2.0));
        float edge = 1.0 - smoothstep(0.0, max(px, 0.3), mod(u, 3.0));
        shade *= mix(1.0, (0.8 + 0.25 * tile) * mix(1.0, 0.78, lip) * mix(1.0, 0.7, edge), detail);
    } else if (mat == 4) {
        emit = base * 2.2;
    } else if (mat == 5) {
        metal = 0.55;
        rough = 0.35;
    }
    if (foot_shadow_m > 0.0) shade *= mix(0.6, 1.0, smoothstep(0.0, foot_shadow_m, v_local.y));
    vec3 col = base * shade;
    if (pop > 0.0) {
        float grey = dot(col, vec3(0.299, 0.587, 0.114));
        float sat = max(col.r, max(col.g, col.b)) - min(col.r, min(col.g, col.b));
        // Richer colour; steel and bone stay grey. Not the owner's colour: already strong, pushed further it overshoots
        // and the tonemapper turns blue purple.
        if (v_col.a >= 0.5) col = mix(vec3(grey), col, 1.0 + 0.5 * pop * smoothstep(0.12, 0.35, sat));
        if (v_col.a >= 0.5) col = clamp((col - 0.45) * (1.0 + 0.35 * pop) + 0.5, 0.0, 1.0); // more contrast, a little brighter
    }
    if (v_washed > 0.0) col = mix(col, v_wash * shade, v_washed);
    float stone = 0.0;
    if (v_stone > 0.0) {
        // Grey stone, mottled and cracked, up to a ragged line that climbs from the feet to the crown; just above the
        // line the flesh is going grey and dark veins run up into it.
        float h = v_stone_h + 0.22 * (blotch(q * 0.07) - 0.5) + 0.08 * (blotch(q * 0.31) - 0.5);
        float line = v_stone_line;
        float edge = max(fwidth(h), 0.01);
        stone = smoothstep(line + edge, line - edge, h);
        vec3 rock = vec3(0.56, 0.55, 0.52) * (0.80 + 0.32 * blotch(q * 0.33)) * mix(0.93, 1.0, shade);
        float crack = 1.0 - smoothstep(0.0, 0.035, abs(blotch(q * 0.11 + 4.0) - 0.5));
        rock *= 1.0 - 0.5 * crack;
        float near = smoothstep(0.16, 0.0, h - line) * (1.0 - stone);
        float vein = 1.0 - smoothstep(0.0, 0.05, abs(blotch(vec3(q.x * 0.2, q.y * 0.05, q.z * 0.2)) - 0.5));
        col = mix(col, mix(vec3(dot(col, vec3(0.33))), vec3(0.26, 0.25, 0.24), 0.7 * vein), 0.75 * near);
        col = mix(col, rock, stone);
        rough = mix(rough, 0.96, stone);
        metal *= 1.0 - stone;
        emit *= 1.0 - stone;
    }
    if (v_husk > 0.5) {
        // Dry as parchment, thin enough at the edges for the light to come through, open in a ragged slit where whoever
        // wore it got out; crumbling, it goes in holes that eat into one another.
        float n = 0.62 * blotch(v_rest * 13.0 + 2.0) + 0.38 * blotch(v_rest * 41.0 + 5.0);
        float slit = abs(v_rest.x) - 0.075 * (0.35 + 0.9 * n);
        if (v_nrm.y > 0.05 && slit < 0.0) discard;
        if (n < v_gone * 1.12 - 0.1) discard;
        float grey = dot(col, vec3(0.299, 0.587, 0.114));
        col = mix(vec3(0.40, 0.27, 0.14), vec3(0.84, 0.72, 0.49), smoothstep(0.05, 0.55, grey + 0.35 * (n - 0.5))) * shade;
        float torn = v_nrm.y > 0.05 ? 1.0 - smoothstep(0.0, 0.02, slit) : 0.0;
        col = mix(col, vec3(0.93, 0.86, 0.68), 0.7 * max(torn, 1.0 - smoothstep(0.0, 0.05, n - v_gone * 1.12 + 0.1)));
    }
    if (v_fresh > 0.0) {
        // The colours of its new shell show through the milk of it as it hardens, the thin of its legs and jaws last.
        float grey = dot(col, vec3(0.299, 0.587, 0.114));
        vec3 milk = mix(vec3(0.80, 0.62, 0.55), vec3(0.97, 0.91, 0.82), smoothstep(0.0, 0.5, grey)) * shade;
        col = mix(col, milk, 0.76 * v_fresh);
        rough = mix(rough, 0.22, v_fresh);
    }
    if (v_char > 0.004) {
        // Burnt in from where it caught, patch by patch, until there is no other colour left on it: black, ash grey where
        // it has cracked. Round each patch it is singed brown, and while it burns the edge glows.
        float n = 0.64 * blotch(v_rest * 8.0 + 3.1) + 0.36 * blotch(v_rest * 27.0);
        float at = mix(0.14, 0.94, v_char) - n;
        float ash = smoothstep(0.62, 0.86, blotch(v_rest * 38.0 + 7.0));
        float grey = dot(col, vec3(0.299, 0.587, 0.114));
        col = mix(col, vec3(0.62, 0.45, 0.32) * grey, smoothstep(-0.16, -0.02, at) * mix(0.55, 0.85, v_char));
        col = mix(col, mix(vec3(0.05, 0.043, 0.04), vec3(0.2, 0.19, 0.185), ash) * shade, smoothstep(-0.05, 0.05, at) * 0.96);
        float edge = smoothstep(-0.04, -0.005, at) * (1.0 - smoothstep(0.0, 0.055, at)) * (0.3 + 0.7 * smoothstep(0.2, 0.6, v_char));
        emit += vec3(1.0, 0.30, 0.045) * v_embers * edge * (0.95 + 0.5 * sin(TIME * 8.0 + n * 60.0));
    }
    float wet = 0.0;
    int lies = int(v_blood_lies + 0.5);
    if (v_blood > 0.01 && lies > 3) {
        // Linen wound round it over the wound (v_blood_seed: how far from the joint, 3 cm a step), turn over turn, each a
        // little off the last, the blood come through the middle of it. What is not wound yet is open.
        float far = v_blood_seed * 0.03, wide = (lies == 4 ? 0.30 : lies == 5 ? 0.17 : 0.30) * far;
        float turn = atan(v_rest.x, v_rest.z);
        float along = lies == 4 ? length(v_rest) : v_rest.y + 0.10 * v_rest.z;
        float lay = (along - far) / wide + 0.16 * sin(turn * 2.0 + 1.0);
        float band = 1.0 - abs(lay);
        if (lies == 6) {
            // And over one shoulder.
            float sash = 1.0 - abs(dot(v_rest - vec3(0.0, far, 0.0), vec3(0.78, -0.62, 0.0))) / (wide * 0.8);
            if (sash > band && v_rest.y > far) { band = sash; lay = sash * 2.0 + v_rest.y * 20.0; }
        }
        band = min(band, (v_blood * 1.1 - 0.5 - 0.5 * lay) * 8.0);
        float edge = max(fwidth(band), 0.02);
        float on = smoothstep(-edge, edge, band);
        if (on > 0.0) {
            float wraps = fract(lay * 1.9 + turn * 0.16);
            float fold = smoothstep(0.0, 0.16, wraps) * (1.0 - 0.35 * smoothstep(0.8, 1.0, wraps));
            vec3 linen = mix(vec3(0.50, 0.45, 0.37), vec3(0.90, 0.86, 0.76), fold) * (0.93 + 0.12 * blotch(v_rest * 90.0));
            float seep = 0.62 - length(vec2(lay * 0.75, (turn - 0.35) * 0.9)) + 0.5 * (blotch(v_rest * 34.0) - 0.5);
            linen = mix(linen, vec3(0.46, 0.05, 0.04), smoothstep(0.0, 0.3, seep) * 0.85);
            col = mix(col, linen * shade, on);
            rough = mix(rough, 0.95, on);
            metal *= 1.0 - on;
            emit *= 1.0 - on;
        }
    } else if (v_blood > 0.01) {
        // Each part its own patch of the pattern.
        vec3 p = v_rest + vec3(v_blood_seed * 3.7 + 11.0, v_blood_seed * 1.9 + 5.0, v_blood_seed * 5.3 + 7.0);
        float at;
        if (lies == 1) {
            // On what is in the hand, thickest towards its end, dripping back along it.
            float along = smoothstep(0.10, 0.34, length(v_rest));
            at = mix(0.10, 0.92, v_blood * along) - (0.6 * blotch(p * 13.0) + 0.4 * blotch(p * 31.0));
            at = along * v_blood > 0.03 ? at : -1.0;
        } else if (lies == 2) {
            // Spattered: flecks and drops, no two the same, thick in some places and none in others.
            vec3 grid = p * vec3(30.0, 24.0, 30.0), in_cell = floor(grid);
            float big = hash(in_cell + 3.0);
            float has = step(1.0 - 0.75 * v_blood * smoothstep(0.35, 0.75, blotch(p * 5.0)), hash(in_cell));
            vec3 off = grid - in_cell - 0.5 - 0.4 * (vec3(hash(in_cell + 7.0), hash(in_cell + 13.0), hash(in_cell + 19.0)) - 0.5);
            at = has * (0.06 + 0.34 * big * big * big + 0.22 * blotch(p * 75.0)) - length(off);
        } else {
            at = bloodied(p, v_blood);
        }
        float edge = max(fwidth(at), 0.012);
        wet = smoothstep(-edge, edge, at) * (1.0 - stone); // stone over the blood too
        if (wet > 0.0) {
            // Dark where it is thick, browner where it has dried at the edges; bright, wet and glistening where it runs.
            float thick = smoothstep(0.0, 0.14, at);
            float fresh = lies == 3 ? 1.0 : lies == 1 ? 0.55 : 0.15;
            vec3 red = mix(vec3(0.42, 0.08, 0.05), vec3(0.36, 0.015, 0.025), thick);
            red = mix(red, vec3(0.62, 0.015, 0.025), fresh * (0.35 + 0.65 * blotch(vec3(p.x * 24.0, p.y * 14.0 + TIME * 1.3, p.z * 24.0))));
            col = mix(col, red, wet * 0.95);
            rough = mix(rough, mix(0.62, 0.24, max(fresh, thick * 0.4)), wet);
            metal *= 1.0 - wet;
            emit *= 1.0 - wet;
        }
    }
    if (pop > 0.0) {
        // Lit from above like a painted miniature: tops of shapes brighter, undersides darker.
        col *= 1.0 + pop * (0.22 * max(v_nrm.y, 0.0) - 0.25 * max(-v_nrm.y, 0.0));
        // A rim of light in the owner's colour on the faces turned away from the camera.
        float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.5);
        emit += (team * 0.9 + vec3(0.1)) * rim * 0.9 * pop * rim_light * (1.0 - v_ghost) * (1.0 - 0.8 * v_char) * (1.0 - 0.75 * wet) * (1.0 - 0.8 * stone) * (1.0 - v_husk);
        // A shade is lit from within by a cold light, brightest where its edges thin out, that runs up it in bands.
        if (v_ghost > 0.0) emit += vec3(0.42, 0.72, 0.70) * v_washed * (0.10 + rim * (0.75 + 0.35 * sin(v_world_y * 7.0 - TIME * 2.6)));
    }
    if (abs(v_cut) > 0.5) {
        // Gold hot at the line; under it what is new cools down slowly, over it what was goes pale before it.
        float line = 1.0 - smoothstep(0.0, 0.035, abs(cut)), near = 1.0 - smoothstep(0.0, v_cut > 0.0 ? 0.42 : 0.2, abs(cut));
        col = mix(col, vec3(1.0, 0.86, 0.5), 0.55 * near * near);
        emit += vec3(1.0, 0.72, 0.26) * (2.6 * line + 0.75 * near * near);
    }
    ALBEDO = linear_of(col);
    ROUGHNESS = rough;
    METALLIC = metal;
    EMISSION = linear_of(emit);
}
";

    /// <summary>
    /// The shader for a rigged unit's skinned parts (see <see cref="Sculpted.SkinnedParts"/>). A part's corners are
    /// kept about its joint, each with how far it follows the part above (UV.y less 1), and the instance's colour is
    /// the turn (a quaternion) that takes the part back onto the part above: a corner is turned that share of it,
    /// so the skin bends round the joint rather than opening. The corner's own colour is in CUSTOM0. Both sides of
    /// every triangle are drawn, the inside dark, so where the skin does part nothing shows through.
    /// </summary>
    public static readonly string SkinnedCode = Code
        .Replace("render_mode cull_back;", "render_mode cull_disabled;")
        .Replace("    v_col = COLOR;\n    v_local = VERTEX;", @"    v_col = CUSTOM0;
    // Looking at how a model is rigged: the whole part in the instance's colour, by how light it is.
    if (INSTANCE_CUSTOM.a > 15.5 && INSTANCE_CUSTOM.a < 17.5) v_col = vec4(vec3(0.45 + 0.55 * dot(CUSTOM0.rgb, vec3(0.3333))), 0.0);
    float follow = clamp(UV.y - 1.0, 0.0, 1.0);
    if (follow > 0.0) {
        vec4 back = normalize(mix(vec4(0.0, 0.0, 0.0, 1.0), COLOR, follow));
        VERTEX += 2.0 * cross(back.xyz, cross(back.xyz, VERTEX) + back.w * VERTEX);
        NORMAL += 2.0 * cross(back.xyz, cross(back.xyz, NORMAL) + back.w * NORMAL);
    }
    v_local = VERTEX;")
        .Replace("    ALBEDO = linear_of(col);", @"    if (!FRONT_FACING) { col *= 0.25; emit = vec3(0.0); NORMAL = -NORMAL; }
    ALBEDO = linear_of(col);");

    public static ShaderMaterial Make(float voxelsPerMetre, float footShadow = 0f, float pop = 0f, bool skinned = false, float rim = 1f)
    {
        string code = skinned ? SkinnedCode : Code;
        var m = new ShaderMaterial { Shader = new Shader { Code = code } };
        m.SetShaderParameter("pop", pop);
        m.SetShaderParameter("rim_light", rim);
        m.SetShaderParameter("voxels_per_m", voxelsPerMetre);
        m.SetShaderParameter("foot_shadow_m", footShadow);
        return m;
    }
}
