using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// Blocks that are not in the world's chunks drawn in the low-poly look all the same (see
/// <see cref="ChunkRenderer.LowPoly"/>): a felled tree as it swings down, a falling piece of ground or building
/// (see <see cref="FallingRenderer"/>), and the see-through model of a building to come (see
/// <see cref="GhostRenderer"/>). The blocks are copied into chunk-sized boxes lined up with the world's chunks
/// and drawn by the same code that draws standing ones (<see cref="LowPolyFoliage"/>,
/// <see cref="LowPolyBuildings"/>), so they look just as they did standing, or will once built. Ground is drawn
/// as a rough, faceted lump of rock and earth (<see cref="Rocks"/>) rather than as blocks.
/// </summary>
public static class LowPolyPieces
{
    private const int S = VoxelWorld.ChunkSize, P = VoxelWorld.PaddedSize;
    private static int Pad(int x, int y, int z) => ((y + 1) * P + (z + 1)) * P + (x + 1);

    // The chunk-sized box the blocks are copied into, kept from one piece to the next.
    [ThreadStatic] private static BlockType[]? _padded;

    /// <summary>Whether a block is drawn here (not in fine voxels) while the low-poly look is on.</summary>
    public static bool Draws(BlockType t) =>
        LowPolyFoliage.Replaces(t) || LowPolyBuildings.On && LowPolyBuildings.IsLowPoly(t) || LowPolyMesher.IsSmooth(t);

    /// <summary>
    /// The trees, logs, orchards and low-poly building blocks among <paramref name="blocks"/> (by place in the
    /// world), drawn as the chunks would draw them, in world metres, into <paramref name="plain"/> (building
    /// blocks) and <paramref name="marked"/> (trees, with their sway in UV.x). <paramref name="draw"/>, if given,
    /// picks which building blocks are drawn; the others only shape their neighbours. Of a tree that broke at its
    /// cut (<paramref name="broken"/>) only <paramref name="part"/> is drawn (see <see cref="LowPolyFoliage.CutPart"/>).
    /// </summary>
    public static void Build(IReadOnlyDictionary<(int X, int Y, int Z), BlockType> blocks, LowPolyMesher.Triangles plain,
        LowPolyMesher.Triangles marked, Func<int, int, int, bool>? draw = null,
        LowPolyFoliage.CutPart part = LowPolyFoliage.CutPart.Whole, TreeCuts.Notch? broken = null)
    {
        var chunks = new SortedSet<(int, int, int)>();
        bool plants = false, built = false;
        foreach (var ((x, y, z), b) in blocks)
        {
            bool plant = LowPolyFoliage.Replaces(b), building = LowPolyBuildings.On && LowPolyBuildings.IsLowPoly(b);
            if (!plant && !building) continue;
            plants |= plant;
            built |= building;
            chunks.Add((Floor(x), Floor(y), Floor(z)));
        }
        if (chunks.Count == 0) return;
        var padded = _padded ??= new BlockType[P * P * P];
        foreach (var (cx, cy, cz) in chunks)
        {
            Array.Fill(padded, BlockType.Air);
            // Each block into the chunk's box, if it is in it or one out from it: a falling piece is a few blocks,
            // the box some thousands, and a building blown apart is hundreds of pieces in one frame.
            foreach (var ((x, y, z), b) in blocks)
            {
                int lx = x - cx * S, ly = y - cy * S, lz = z - cz * S;
                if (lx >= -1 && lx <= S && ly >= -1 && ly <= S && lz >= -1 && lz <= S) padded[Pad(lx, ly, lz)] = b;
            }
            var origin = new Vector3(cx, cy, cz) * S * ChunkMesher.BlockSize;
            int p0 = plain.Count, m0 = marked.Count;
            // Neither draws anything but its own kind of block: with none of them in the piece there is nothing to look for.
            if (built) LowPolyBuildings.Build(padded, cx, cy, cz, plain, draw);
            if (plants) LowPolyFoliage.BuildTrees(padded, cx, cy, cz, marked, part, broken);
            for (int i = p0; i < plain.Count; i++) plain.Vertices[i] += origin;
            for (int i = m0; i < marked.Count; i++) marked.Vertices[i] += origin;
        }
    }

    /// <summary>The chunk a block is in, along one axis (rounding down, below zero too).</summary>
    private static int Floor(int v) => v >= 0 ? v / S : (v - S + 1) / S;

    /// <summary>
    /// The ground among <paramref name="blocks"/> as a rough lump: each outside face of a block of ground split
    /// into two flat facets whose corners are nudged about by their place (corners shared by blocks side by side
    /// are nudged the same way, so the lump stays closed), coloured as the low-poly ground is, a face at a time.
    /// In world metres, into <paramref name="o"/>.
    /// </summary>
    public static void Rocks(IReadOnlyDictionary<(int X, int Y, int Z), BlockType> blocks, LowPolyMesher.Triangles o)
    {
        Span<Vector3> c = stackalloc Vector3[4];
        float s = ChunkMesher.BlockSize;
        foreach (var ((x, y, z), b) in blocks)
        {
            if (!LowPolyMesher.IsSmooth(b)) continue;
            for (int f = 0; f < 6; f++)
            {
                var n = Normals[f];
                int nx = x + (int)n.X, ny = y + (int)n.Y, nz = z + (int)n.Z;
                if (blocks.TryGetValue((nx, ny, nz), out var next) && LowPolyMesher.IsSmooth(next)) continue;
                var (t1, t2) = Tangents[f];
                var mid = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) + n * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    var p = mid + t1 * ((k & 1) - 0.5f) + t2 * ((k >> 1) - 0.5f);
                    c[k] = Nudge(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y), Mathf.RoundToInt(p.Z));
                }
                uint h = LowPolyMesher.Hash(x * 7 + f, y, z);
                Facet(o, c[0], c[1], c[3], n, b, h, s);
                Facet(o, c[0], c[3], c[2], n, b, h ^ 0x5A5A5Au, s);
            }
        }
    }

    /// <summary>A corner of the lump, nudged about by its place.</summary>
    private static Vector3 Nudge(int x, int y, int z)
    {
        uint h = LowPolyMesher.Hash(x, y ^ 0x3D1, z);
        const float j = 0.2f;
        return new Vector3(
            x + ((h & 0xFF) / 255f - 0.5f) * 2 * j,
            y + ((h >> 8 & 0xFF) / 255f - 0.5f) * 2 * j,
            z + ((h >> 16 & 0xFF) / 255f - 0.5f) * 2 * j);
    }

    private static void Facet(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, BlockType block, uint h, float s)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        // Godot draws clockwise triangles (seen from the front) as front faces.
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        var normal = (-cross).Normalized();
        var colour = LowPolyMesher.GroundColour(block, normal.Y, h);
        colour.A = LowPolyMesher.SmoothMark;
        o.Add(a * s, b * s, c * s, normal, colour, 0, 0, 0);
    }

    // Quad face numbering (0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z) as normals, and two ways across each face.
    private static readonly Vector3[] Normals =
    {
        Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward,
    };

    private static readonly (Vector3, Vector3)[] Tangents =
    {
        (Vector3.Up, Vector3.Back), (Vector3.Up, Vector3.Back), (Vector3.Right, Vector3.Back),
        (Vector3.Right, Vector3.Back), (Vector3.Right, Vector3.Up), (Vector3.Right, Vector3.Up),
    };

    /// <summary>
    /// One mesh of <paramref name="plain"/> and <paramref name="marked"/> triangles (UVs for all, nought for the
    /// plain ones) with <paramref name="material"/>, or null if both are empty.
    /// </summary>
    public static ArrayMesh? ToMesh(LowPolyMesher.Triangles plain, LowPolyMesher.Triangles marked, Material material)
    {
        int n = plain.Count + marked.Count;
        if (n == 0) return null;
        var verts = new Vector3[n];
        var normals = new Vector3[n];
        var colors = new Color[n];
        var uvs = new Vector2[n];
        plain.Vertices.CopyTo(verts, 0);
        plain.Normals.CopyTo(normals, 0);
        plain.Colors.CopyTo(colors, 0);
        if (plain.Uvs.Count == plain.Count) plain.Uvs.CopyTo(uvs, 0);
        marked.Vertices.CopyTo(verts, plain.Count);
        marked.Normals.CopyTo(normals, plain.Count);
        marked.Colors.CopyTo(colors, plain.Count);
        marked.Uvs.CopyTo(uvs, plain.Count);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, material);
        return mesh;
    }
}
