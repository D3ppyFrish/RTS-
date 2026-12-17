using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Meshing;

namespace Rts.Game;

/// <summary>
/// The low-poly look of the ground and water (see <see cref="ChunkRenderer.LowPoly"/>). The rules still run on
/// whole blocks; only how they are drawn changes.
///
/// Ground (<see cref="IsSmooth"/>) is drawn as one smoothed surface over the blocks (surface nets): a vertex
/// in each cell between eight block centres that has ground and open space among its corners, at the middle
/// of the edges where the two meet, and a quad round each block face between ground and open space. Flat
/// ground stays exactly where the rules have it, steps become slopes, and every triangle has its own normal
/// and colour, so the land reads as facets rather than blocks. A small, fixed nudge to each vertex (by its
/// place in the world, so chunks meet without seams) keeps flat land from looking like a sheet of glass.
///
/// Water is drawn a triangle pair to a block, so the water shader (<see cref="TerrainMaterials"/>) can roll
/// soft waves over it vertex by vertex; its vertices on the surface are marked in UV.x.
///
/// Thread-safe (thread-static buffers) and touches no Godot objects but plain structs.
/// </summary>
public static class LowPolyMesher
{
    private const int S = VoxelWorld.ChunkSize, P = VoxelWorld.PaddedSize;
    /// <summary>Cells a side: their low corners run from block -1 to block S - 1.</summary>
    private const int C = S + 1;

    /// <summary>
    /// The mark (see <see cref="ChunkMesher.FineMark"/>) of smoothed ground: no block grid and no voxel-stepped
    /// light in the terrain shader.
    /// </summary>
    public const float SmoothMark = 0.9375f;

    /// <summary>Blocks drawn as smoothed ground: solid natural land, not buildings, trees, rubble or bushes.</summary>
    public static bool IsSmooth(BlockType t) =>
        BlockInfo.IsSolid(t) && !StructureDetail.IsDetailed(t) && !BlockInfo.IsBush(t) && t != BlockType.CharredWood;

    /// <summary>How far a vertex may be nudged (blocks), across and up.</summary>
    private const float JitterXz = 0.28f, JitterY = 0.17f;

    /// <summary>Blocks across a swell of the ground, and a patch of its colour.</summary>
    private const int SwellSize = 5, PatchSize = 7;

    /// <summary>How far below the top of its block the water's surface lies (blocks), so its waves do not poke through the shore.</summary>
    public const float WaterDrop = 0.1f;

    [ThreadStatic] private static bool[]? _solid;
    [ThreadStatic] private static bool[]? _pinned;
    [ThreadStatic] private static Vector3[]? _cell;
    [ThreadStatic] private static Vector3[]? _smooth;
    /// <summary>Per cell: 0 no vertex, 1 a vertex free to move, 2 a vertex held (beside a building, tree or bush).</summary>
    [ThreadStatic] private static byte[]? _state;

    private static int Pad(int x, int y, int z) => ((y + 1) * P + (z + 1)) * P + (x + 1);
    private static int Cell(int x, int y, int z) => ((y + 1) * C + (z + 1)) * C + (x + 1);

    /// <summary>
    /// Appends the smoothed ground of chunk (cx, cy, cz) from its padded copy (see
    /// <see cref="VoxelWorld.CopyChunkPadded"/>): three vertices to a triangle, chunk-local metres.
    /// </summary>
    public static void BuildGround(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, Triangles output)
    {
        var solid = _solid ??= new bool[P * P * P];
        var pinned = _pinned ??= new bool[P * P * P];
        var cell = _cell ??= new Vector3[C * C * C];
        var smooth = _smooth ??= new Vector3[C * C * C];
        var state = _state ??= new byte[C * C * C];
        Array.Clear(state);
        bool any = false;
        for (int i = 0; i < P * P * P; i++)
        {
            var b = padded[i];
            solid[i] = IsSmooth(b);
            // Ground meeting a building, tree or bush keeps its height: nothing is nudged there.
            pinned[i] = BlockInfo.IsSolid(b) && !solid[i];
            any |= solid[i];
        }
        if (!any) return;
        // Below the bottom of the world is solid: the ground has no underside.
        if (cy == 0)
            for (int i = 0; i < P * P; i++) solid[i] = true;

        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        _origin = new Vector3(wx0, wy0, wz0);
        for (int y = -1; y < S; y++)
        for (int z = -1; z < S; z++)
        for (int x = -1; x < S; x++)
        {
            int mask = 0;
            bool pin = false;
            for (int k = 0; k < 8; k++)
            {
                int i = Pad(x + (k & 1), y + (k >> 2 & 1), z + (k >> 1 & 1));
                if (solid[i]) mask |= 1 << k;
                pin |= pinned[i];
            }
            if (mask == 0 || mask == 0xFF) continue;
            // The middle of each edge whose ends differ, averaged.
            var sum = Vector3.Zero;
            int n = 0;
            for (int e = 0; e < 12; e++)
            {
                int a = EdgeA[e], b = EdgeB[e];
                if (((mask >> a) & 1) == ((mask >> b) & 1)) continue;
                sum += (Corner(a) + Corner(b)) * 0.5f;
                n++;
            }
            var p = sum / n;
            int ci = Cell(x, y, z);
            state[ci] = (byte)(pin ? 2 : 1);
            cell[ci] = new Vector3(x + 0.5f + p.X, y + 0.5f + p.Y, z + 0.5f + p.Z);
        }

        // Straighten the zigzag of steps that run across the block grid: each vertex drawn toward the middle of
        // the vertices round it (across, not up), twice. Vertices on the chunk's edge are left as they are, as the
        // chunk beside it leaves them, so the two meet.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int y = 0; y < S - 1; y++)
            for (int z = 0; z < S - 1; z++)
            for (int x = 0; x < S - 1; x++)
            {
                int ci = Cell(x, y, z);
                if (state[ci] != 1) continue;
                float sx = 0, sz = 0;
                int m = 0;
                for (int d = 0; d < 6; d++)
                {
                    int j = Cell(x + (d == 0 ? 1 : d == 1 ? -1 : 0), y + (d == 2 ? 1 : d == 3 ? -1 : 0), z + (d == 4 ? 1 : d == 5 ? -1 : 0));
                    if (state[j] == 0) continue;
                    sx += cell[j].X;
                    sz += cell[j].Z;
                    m++;
                }
                if (m == 0) continue;
                var c = cell[ci];
                float nx = Mathf.Lerp(c.X, sx / m, 0.5f), nz = Mathf.Lerp(c.Z, sz / m, 0.5f);
                smooth[ci] = new Vector3(Mathf.Clamp(nx, x + 0.55f, x + 1.45f), c.Y, Mathf.Clamp(nz, z + 0.55f, z + 1.45f));
            }
            for (int y = 0; y < S - 1; y++)
            for (int z = 0; z < S - 1; z++)
            for (int x = 0; x < S - 1; x++)
            {
                int ci = Cell(x, y, z);
                if (state[ci] == 1) cell[ci] = smooth[ci];
            }
        }

        // Then the small, fixed nudges by place in the world.
        for (int y = -1; y < S; y++)
        for (int z = -1; z < S; z++)
        for (int x = -1; x < S; x++)
        {
            int ci = Cell(x, y, z);
            if (state[ci] != 1) continue;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            uint h = Hash(wx, wy, wz);
            var p = cell[ci] - new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            p.X += ((h & 0xFF) / 255f - 0.5f) * 2f * JitterXz;
            p.Z += ((h >> 8 & 0xFF) / 255f - 0.5f) * 2f * JitterXz;
            // Gentle swells a few blocks across, so flat land breaks into broad facets, not grit.
            p.Y += (Noise(wx, wz, SwellSize, 0x1234u) - 0.5f) * 2f * JitterY + ((h >> 16 & 0xFF) / 255f - 0.5f) * 0.04f;
            p = p.Clamp(new Vector3(0.05f, 0.05f, 0.05f), new Vector3(0.95f, 0.95f, 0.95f));
            cell[ci] = new Vector3(x + 0.5f + p.X, y + 0.5f + p.Y, z + 0.5f + p.Z);
        }

        // A quad round each face between ground and open space that belongs to this chunk.
        for (int a = 0; a < 3; a++)
        {
            int u = (a + 1) % 3, v = (a + 2) % 3;
            for (int y = 0; y < S; y++)
            for (int z = 0; z < S; z++)
            for (int x = 0; x < S; x++)
            {
                int ox = a == 0 ? 1 : 0, oy = a == 1 ? 1 : 0, oz = a == 2 ? 1 : 0;
                int ip = Pad(x, y, z), iq = Pad(x + ox, y + oy, z + oz);
                bool sp = solid[ip], sq = solid[iq];
                if (sp == sq) continue;
                // Under the world there is nothing to see.
                if (cy == 0 && y == 0 && a == 1 && !sp) continue;
                var block = sp ? padded[ip] : padded[iq];
                if (!IsSmooth(block)) continue; // the solid floor under the world
                var outward = new Vector3(ox, oy, oz) * (sp ? 1 : -1);
                // The four cells round the edge between the two block centres, in order round it.
                Span<int> c = stackalloc int[3];
                var q = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    int du = k == 1 || k == 2 ? 0 : -1, dv = k >= 2 ? 0 : -1;
                    c[0] = x; c[1] = y; c[2] = z;
                    c[u] += du;
                    c[v] += dv;
                    q[k] = cell[Cell(c[0], c[1], c[2])];
                }
                int wx = wx0 + (sp ? x : x + ox), wy = wy0 + (sp ? y : y + oy), wz = wz0 + (sp ? z : z + oz);
                // Split along the shorter diagonal, so slopes fold the way the land does.
                if ((q[0] - q[2]).LengthSquared() <= (q[1] - q[3]).LengthSquared())
                {
                    Emit(output, q[0], q[1], q[2], outward, block, Hash(wx, wy, wz) ^ (uint)a);
                    Emit(output, q[0], q[2], q[3], outward, block, Hash(wx, wy, wz) ^ (uint)a ^ 0x5A5A);
                }
                else
                {
                    Emit(output, q[0], q[1], q[3], outward, block, Hash(wx, wy, wz) ^ (uint)a);
                    Emit(output, q[1], q[2], q[3], outward, block, Hash(wx, wy, wz) ^ (uint)a ^ 0x5A5A);
                }
            }
        }
    }

    /// <summary>
    /// The drawn height (blocks, chunk-local) of the top of ground block (x, y, z) at (fx, fz) across it (0 to 1):
    /// the four smoothed corners of its top face, blended. Only right after <see cref="BuildGround"/> for the
    /// same chunk, on the same thread, and only for a smoothed block with open space above it.
    /// </summary>
    public static float TopAt(int x, int y, int z, float fx, float fz)
    {
        var cell = _cell!;
        float a = cell[Cell(x - 1, y, z - 1)].Y, b = cell[Cell(x, y, z - 1)].Y;
        float c = cell[Cell(x - 1, y, z)].Y, d = cell[Cell(x, y, z)].Y;
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz);
    }

    // Cell corners: bit 0 is x, bit 1 is z, bit 2 is y.
    private static Vector3 Corner(int k) => new(k & 1, k >> 2 & 1, k >> 1 & 1);
    private static readonly int[] EdgeA = { 0, 2, 4, 6, 0, 1, 4, 5, 0, 1, 2, 3 };
    private static readonly int[] EdgeB = { 1, 3, 5, 7, 2, 3, 6, 7, 4, 5, 6, 7 };

    /// <summary>One triangle (block coordinates), wound to face <paramref name="outward"/>, flat-shaded in the ground's colour.</summary>
    private static void Emit(Triangles output, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, BlockType block, uint hash)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-8f) return;
        // Godot draws clockwise triangles (seen from the front) as front faces.
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        var normal = (-cross).Normalized();
        var mid = (a + b + c) / 3f + _origin;
        float patch = (Noise(Mathf.FloorToInt(mid.X), Mathf.FloorToInt(mid.Z), PatchSize, 0xBEEFu) - 0.5f) * 0.14f;
        var colour = GroundColour(block, normal.Y, hash, patch);
        output.Add(a * ChunkMesher.BlockSize, b * ChunkMesher.BlockSize, c * ChunkMesher.BlockSize, normal, colour);
    }

    /// <summary>
    /// The colour of a ground triangle: the block's own, bare earth or rock on the steep sides of grass, and each
    /// facet a shade lighter or darker than the next, as in hand-made low-poly land.
    /// </summary>
    public static Color GroundColour(BlockType block, float up, uint hash, float patch = 0f)
    {
        var c = ChunkMesher.ColorOf(block);
        float steep = Mathf.Clamp((0.72f - up) / 0.32f, 0f, 1f);
        if (block is BlockType.Grass or BlockType.Farmland)
        {
            // A step of a block or so stays grassy, a shade darker; only real banks and cliffs show bare earth.
            float bare = Mathf.Clamp((0.3f - up) / 0.3f, 0f, 1f);
            c = c * (1f - 0.12f * steep);
            c = c.Lerp(new Color(0.5f, 0.38f, 0.24f), bare * 0.85f);
        }
        else if (block is BlockType.Sand)
            c = c.Lerp(new Color(0.72f, 0.62f, 0.42f), steep * 0.6f);
        else if (block is BlockType.Gloom)
            c = c.Lerp(new Color(0.3f, 0.3f, 0.32f), steep * 0.7f);
        else if (up < -0.3f)
            c *= 0.85f; // overhangs and cave roofs
        float shade = 0.97f + 0.06f * ((hash >> 24) / 255f) + patch;
        c = new Color(c.R * shade, c.G * shade, c.B * shade);
        c.A = block is BlockType.Lava or BlockType.Crystal ? ChunkMesher.MarkOf(block) : SmoothMark;
        return c;
    }

    /// <summary>
    /// Appends the water of a chunk from its padded copy: a triangle pair to each block face of water open to
    /// the air (and, on the surface, to the ground beside it, so no gap shows where the smoothed shore pulls
    /// back). Vertices on the surface carry UV.x = 1: the water shader moves them with the waves.
    /// </summary>
    public static void BuildWater(ReadOnlySpan<BlockType> padded, Triangles output)
    {
        var colour = ChunkMesher.ColorOf(BlockType.Water);
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            if (padded[Pad(x, y, z)] != BlockType.Water) continue;
            bool surface = padded[Pad(x, y + 1, z)] == BlockType.Air;
            float top = y + 1 - (surface ? WaterDrop : 0f);
            if (surface)
            {
                var c = colour; c.A = 0.7f;
                var p00 = new Vector3(x, top, z); var p10 = new Vector3(x + 1, top, z);
                var p01 = new Vector3(x, top, z + 1); var p11 = new Vector3(x + 1, top, z + 1);
                // Alternate the diagonal, so the waves fold into a lattice of facets.
                if (((x + z) & 1) == 0)
                {
                    WaterTri(output, p00, p10, p11, Vector3.Up, c, 1, 1, 1);
                    WaterTri(output, p00, p11, p01, Vector3.Up, c, 1, 1, 1);
                }
                else
                {
                    WaterTri(output, p00, p10, p01, Vector3.Up, c, 1, 1, 1);
                    WaterTri(output, p10, p11, p01, Vector3.Up, c, 1, 1, 1);
                }
            }
            if (padded[Pad(x, y - 1, z)] == BlockType.Air)
            {
                var c = colour * 0.5f; c.A = 0.7f;
                Face(output, new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1), Vector3.Down, c, 0);
            }
            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0, dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                var n = padded[Pad(x + dx, y, z + dz)];
                if (n != BlockType.Air && !(surface && IsSmooth(n))) continue;
                var c = colour * (dx != 0 ? 0.8f : 0.65f); c.A = 0.7f;
                float fx = dx > 0 ? x + 1 : x, fz = dz > 0 ? z + 1 : z;
                Vector3 b0, b1;
                if (dx != 0) { b0 = new Vector3(fx, y, z); b1 = new Vector3(fx, y, z + 1); }
                else { b0 = new Vector3(x, y, fz); b1 = new Vector3(x + 1, y, fz); }
                var t0 = new Vector3(b0.X, top, b0.Z); var t1 = new Vector3(b1.X, top, b1.Z);
                Face(output, b0, b1, t1, t0, new Vector3(dx, 0, dz), c, surface ? 1 : 0);
            }
        }
    }

    /// <summary>A quad b0 b1 t1 t0 (bottom edge then top edge) facing <paramref name="outward"/>; the top edge marked <paramref name="topMark"/>.</summary>
    private static void Face(Triangles output, Vector3 b0, Vector3 b1, Vector3 t1, Vector3 t0, Vector3 outward, Color c, float topMark)
    {
        WaterTri(output, b0, b1, t1, outward, c, 0, 0, topMark);
        WaterTri(output, b0, t1, t0, outward, c, 0, topMark, topMark);
    }

    private static void WaterTri(Triangles output, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color colour, float ma, float mb, float mc)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); (mb, mc) = (mc, mb); }
        float s = ChunkMesher.BlockSize;
        output.Add(a * s, b * s, c * s, outward, colour, ma, mb, mc);
    }

    /// <summary>The chunk's corner (blocks) while its ground is built: for colour patches by world position.</summary>
    [ThreadStatic] private static Vector3 _origin;

    /// <summary>Smooth value noise (0 to 1) over columns, <paramref name="size"/> blocks to a cell.</summary>
    public static float Noise(int x, int z, int size, uint seed)
    {
        int gx = Math.DivRem(x, size, out int rx), gz = Math.DivRem(z, size, out int rz);
        if (rx < 0) { gx--; rx += size; }
        if (rz < 0) { gz--; rz += size; }
        float fx = (float)rx / size, fz = (float)rz / size;
        fx = fx * fx * (3 - 2 * fx);
        fz = fz * fz * (3 - 2 * fz);
        float v00 = (Hash(gx, (int)seed, gz) & 0xFFFF) / 65535f, v10 = (Hash(gx + 1, (int)seed, gz) & 0xFFFF) / 65535f;
        float v01 = (Hash(gx, (int)seed, gz + 1) & 0xFFFF) / 65535f, v11 = (Hash(gx + 1, (int)seed, gz + 1) & 0xFFFF) / 65535f;
        return Mathf.Lerp(Mathf.Lerp(v00, v10, fx), Mathf.Lerp(v01, v11, fx), fz);
    }

    /// <summary>A well-mixed hash of a block position: the same in every chunk that sees it.</summary>
    public static uint Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)z * 0xCB1AB31Fu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }

    /// <summary>Triangles with their own vertices (three each), growing as they are added.</summary>
    public sealed class Triangles
    {
        public readonly List<Vector3> Vertices = new(4096);
        public readonly List<Vector3> Normals = new(4096);
        public readonly List<Color> Colors = new(4096);
        /// <summary>Only for water: x is 1 on the surface.</summary>
        public readonly List<Vector2> Uvs = new(4096);
        public int Count => Vertices.Count;

        public void Clear()
        {
            Vertices.Clear();
            Normals.Clear();
            Colors.Clear();
            Uvs.Clear();
        }

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color colour)
        {
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
            Normals.Add(normal); Normals.Add(normal); Normals.Add(normal);
            Colors.Add(colour); Colors.Add(colour); Colors.Add(colour);
        }

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color colour, float ma, float mb, float mc)
        {
            Add(a, b, c, normal, colour);
            Uvs.Add(new Vector2(ma, 0)); Uvs.Add(new Vector2(mb, 0)); Uvs.Add(new Vector2(mc, 0));
        }
    }
}
