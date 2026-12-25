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
/// of the edges where the two meet, and a quad round each block face between ground and open space. The
/// vertices are then drawn toward their neighbours a few times, so a step of a block spreads into a gentle slope
/// and steps running across the grid read as smooth banks; a small, fixed nudge by place in the world keeps flat
/// land from looking like a sheet of glass. The land is smooth-shaded (normals added up over the faces round
/// each vertex) and coloured by vertex, so no block's square shows. All of it is worked out over a
/// <see cref="Margin"/> round the chunk, so every chunk that draws a vertex puts it in the same place.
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

    /// <summary>
    /// Blocks drawn as smoothed ground: solid natural land, not buildings, trees or bushes; and, though the fine
    /// voxels draw them as detailed blocks, the heaps of rubble that falls and wrecks leave and the Deepfolk's hive
    /// earth (see <see cref="SmoothedToo"/>), so they rise out of the land as lumps and mounds.
    /// </summary>
    public static bool IsSmooth(BlockType t) =>
        BlockInfo.IsSolid(t) && !BlockInfo.IsBush(t) && t != BlockType.CharredWood && (!StructureDetail.IsDetailed(t) || SmoothedToo(t));

    /// <summary>
    /// Detailed blocks (see <see cref="StructureDetail.IsDetailed"/>) smoothed with the ground all the same: rubble
    /// (not felled logs, drawn as logs by <see cref="LowPolyFoliage"/>), and hive earth while buildings are low-poly.
    /// </summary>
    public static bool SmoothedToo(BlockType t) =>
        BlockInfo.IsRubble(t) && t != BlockType.TreeRubble || t == BlockType.Hive && LowPolyBuildings.On;

    /// <summary>How far a vertex may be nudged (blocks), across and up.</summary>
    private const float JitterXz = 0.28f, JitterY = 0.17f;

    /// <summary>Blocks across a swell of the ground, and a patch of its colour.</summary>
    private const int SwellSize = 5, PatchSize = 7;

    /// <summary>How far below the top of its block the water's surface lies (blocks), so its waves do not poke through the shore.</summary>
    public const float WaterDrop = 0.1f;

    /// <summary>
    /// How far (blocks) the smoothed ground drawn at (x, z) swells above or sinks below where the rules have flat
    /// ground: near enough for laying a mark on it (a ring, a splash), not exact beside a cliff or a building.
    /// </summary>
    public static float SwellAt(float x, float z)
    {
        int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
        float fx = x - ix, fz = z - iz;
        // The vertex at whole (x, z) belongs to the cell one down from it.
        static float At(int cx, int cz) => (Noise(cx - 1, cz - 1, SwellSize, 0x1234u) - 0.5f) * 2f * JitterY;
        return Mathf.Lerp(Mathf.Lerp(At(ix, iz), At(ix + 1, iz), fx), Mathf.Lerp(At(ix, iz + 1), At(ix + 1, iz + 1), fx), fz);
    }

    [ThreadStatic] private static bool[]? _solid;
    [ThreadStatic] private static bool[]? _pinned;
    [ThreadStatic] private static Vector3[]? _cell;
    [ThreadStatic] private static Vector3[]? _smooth;
    /// <summary>Per cell: 0 no vertex, 1 a vertex free to move, 2 a vertex held (beside a building, tree or bush).</summary>
    [ThreadStatic] private static byte[]? _state;

    private static int Pad(int x, int y, int z) => ((y + 1) * P + (z + 1)) * P + (x + 1);

    /// <summary>Blocks of margin round a chunk the ground is worked out over (see <see cref="WideLength"/>).</summary>
    public const int Margin = 6;

    /// <summary>Blocks a side of the wide copy the ground is meshed from: the chunk, <see cref="Margin"/> round it, and the usual pad of one.</summary>
    public const int WideSize = S + 2 * Margin + 2;

    /// <summary>Length of the wide copy (<see cref="VoxelWorld.CopyBoxPadded"/> of the chunk grown by <see cref="Margin"/>).</summary>
    public const int WideLength = WideSize * WideSize * WideSize;

    private const int W = WideSize, CW = S + 2 * Margin + 1, Off = Margin + 1;
    private static int Wide(int x, int y, int z) => ((y + Off) * W + (z + Off)) * W + (x + Off);
    private static int Cell(int x, int y, int z) => ((y + Off) * CW + (z + Off)) * CW + (x + Off);

    /// <summary>
    /// Appends the smoothed ground of chunk (cx, cy, cz), three vertices to a triangle in chunk-local metres, from
    /// <paramref name="wide"/>: the chunk and <see cref="Margin"/> blocks round it (see <see cref="WideLength"/>).
    /// Everything that shapes a vertex (its place, the straightening, its normal) is worked out over the margin
    /// too, so a vertex comes out the same in every chunk that draws it and chunks meet without a seam.
    /// </summary>
    public static void BuildGround(ReadOnlySpan<BlockType> wide, int cx, int cy, int cz, Triangles output)
    {
        var solid = _solid ??= new bool[WideLength];
        var pinned = _pinned ??= new bool[WideLength];
        var cell = _cell ??= new Vector3[CW * CW * CW];
        var smooth = _smooth ??= new Vector3[CW * CW * CW];
        var normal = _normal ??= new Vector3[CW * CW * CW];
        var state = _state ??= new byte[CW * CW * CW];
        Array.Clear(state);
        Array.Clear(normal);
        bool any = false;
        for (int i = 0; i < WideLength; i++)
        {
            var b = wide[i];
            solid[i] = IsSmooth(b);
            // Ground meeting a building, tree or bush keeps its height: nothing is nudged there.
            pinned[i] = BlockInfo.IsSolid(b) && !solid[i];
            any |= solid[i];
        }
        if (!any) return;
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        // Most chunks are all air or all ground round their faces: nothing to draw, so nothing to work out.
        if (!Surface(solid, cy == 0 && wy0 == 0)) return;
        // Below the bottom of the world is solid: the ground has no underside.
        for (int y = -Off; y < W - Off && wy0 + y < 0; y++)
            for (int z = -Off; z < W - Off; z++)
            for (int x = -Off; x < W - Off; x++)
                solid[Wide(x, y, z)] = true;

        _origin = new Vector3(wx0, wy0, wz0);
        const int lo = -Off, hi = S + Margin; // cells from lo to hi - 1
        for (int y = lo; y < hi; y++)
        for (int z = lo; z < hi; z++)
        for (int x = lo; x < hi; x++)
        {
            int mask = 0;
            bool pin = false;
            for (int k = 0; k < 8; k++)
            {
                int i = Wide(x + (k & 1), y + (k >> 2 & 1), z + (k >> 1 & 1));
                if (solid[i]) mask |= 1 << k;
                pin |= pinned[i];
            }
            if (mask == 0 || mask == 0xFF) continue;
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
        // the vertices round it (across, not up), a few times.
        for (int pass = 0; pass < 4; pass++)
        {
            for (int y = lo + 1; y < hi - 1; y++)
            for (int z = lo + 1; z < hi - 1; z++)
            for (int x = lo + 1; x < hi - 1; x++)
            {
                int ci = Cell(x, y, z);
                if (state[ci] != 1) { smooth[ci] = cell[ci]; continue; }
                var sum = Vector3.Zero;
                int m = 0;
                for (int d = 0; d < 6; d++)
                {
                    int j = Cell(x + (d == 0 ? 1 : d == 1 ? -1 : 0), y + (d == 2 ? 1 : d == 3 ? -1 : 0), z + (d == 4 ? 1 : d == 5 ? -1 : 0));
                    if (state[j] == 0) continue;
                    sum += cell[j];
                    m++;
                }
                var c = cell[ci];
                if (m == 0) { smooth[ci] = c; continue; }
                // Up and down too, so a step of a block spreads into a slope over the blocks either side of it.
                var to = c.Lerp(sum / m, 0.55f);
                smooth[ci] = new Vector3(Mathf.Clamp(to.X, x + 0.55f, x + 1.45f), Mathf.Clamp(to.Y, y + 0.52f, y + 1.48f), Mathf.Clamp(to.Z, z + 0.55f, z + 1.45f));
            }
            for (int y = lo + 1; y < hi - 1; y++)
            for (int z = lo + 1; z < hi - 1; z++)
            for (int x = lo + 1; x < hi - 1; x++)
            {
                int ci = Cell(x, y, z);
                if (state[ci] == 1) cell[ci] = smooth[ci];
            }
        }

        // Then the small, fixed nudges by place in the world.
        for (int y = lo; y < hi; y++)
        for (int z = lo; z < hi; z++)
        for (int x = lo; x < hi; x++)
        {
            int ci = Cell(x, y, z);
            if (state[ci] != 1) continue;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            uint h = Hash(wx, wy, wz);
            var p = cell[ci] - new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
            p.X += ((h & 0xFF) / 255f - 0.5f) * 2f * JitterXz;
            p.Z += ((h >> 8 & 0xFF) / 255f - 0.5f) * 2f * JitterXz;
            // Gentle swells a few blocks across, so flat land is not a sheet of glass.
            p.Y += (Noise(wx, wz, SwellSize, 0x1234u) - 0.5f) * 2f * JitterY + ((h >> 16 & 0xFF) / 255f - 0.5f) * 0.04f;
            p = p.Clamp(new Vector3(0.05f, 0.05f, 0.05f), new Vector3(0.95f, 0.95f, 0.95f));
            cell[ci] = new Vector3(x + 0.5f + p.X, y + 0.5f + p.Y, z + 0.5f + p.Z);
        }

        // Every face's normal added to its four corners (by area), over the chunk and a block round it, so the
        // light runs smoothly over the land instead of picking out each block's facets.
        Faces(wide, cy, -1, S + 1, output, normal, emit: false);
        Faces(wide, cy, 0, S, output, normal, emit: true);
    }

    [ThreadStatic] private static Vector3[]? _normal;

    /// <summary>Whether any face of the chunk's own blocks lies between ground and open space (counting the floor under the world as ground).</summary>
    private static bool Surface(bool[] solid, bool floor)
    {
        bool sawSolid = floor, sawOpen = false;
        for (int y = -1; y <= S; y++)
        for (int z = -1; z <= S; z++)
        {
            int row = Wide(-1, y, z);
            for (int x = 0; x < S + 2; x++)
            {
                if (solid[row + x]) sawSolid = true; else sawOpen = true;
                if (sawSolid && sawOpen) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Goes over the faces between ground and open space of the blocks from <paramref name="from"/> to
    /// <paramref name="to"/> - 1 (each axis): adds their normals to <paramref name="normal"/>, or (with
    /// <paramref name="emit"/>) draws them, smooth-shaded by the normals added up before.
    /// </summary>
    private static void Faces(ReadOnlySpan<BlockType> wide, int cy, int from, int to, Triangles output, Vector3[] normal, bool emit)
    {
        var solid = _solid!;
        var cell = _cell!;
        Span<int> c = stackalloc int[3];
        Span<int> q = stackalloc int[4];
        for (int a = 0; a < 3; a++)
        {
            int u = (a + 1) % 3, v = (a + 2) % 3;
            int ox = a == 0 ? 1 : 0, oy = a == 1 ? 1 : 0, oz = a == 2 ? 1 : 0;
            for (int y = from; y < to; y++)
            for (int z = from; z < to; z++)
            for (int x = from; x < to; x++)
            {
                int ip = Wide(x, y, z), iq = Wide(x + ox, y + oy, z + oz);
                bool sp = solid[ip], sq = solid[iq];
                if (sp == sq) continue;
                // Under the world there is nothing to see.
                if (cy == 0 && y == 0 && a == 1 && !sp) continue;
                var block = sp ? wide[ip] : wide[iq];
                if (!IsSmooth(block)) continue; // the solid floor under the world
                var outward = new Vector3(ox, oy, oz) * (sp ? 1 : -1);
                for (int k = 0; k < 4; k++)
                {
                    int du = k == 1 || k == 2 ? 0 : -1, dv = k >= 2 ? 0 : -1;
                    c[0] = x; c[1] = y; c[2] = z;
                    c[u] += du;
                    c[v] += dv;
                    q[k] = Cell(c[0], c[1], c[2]);
                }
                // Split along the shorter diagonal, so slopes fold the way the land does.
                bool first = (cell[q[0]] - cell[q[2]]).LengthSquared() <= (cell[q[1]] - cell[q[3]]).LengthSquared();
                int t0a = q[0], t0b = q[1], t0c = first ? q[2] : q[3];
                int t1a = first ? q[0] : q[1], t1b = q[2], t1c = q[3];
                if (!emit)
                {
                    AddNormal(normal, t0a, t0b, t0c, outward);
                    AddNormal(normal, t1a, t1b, t1c, outward);
                    continue;
                }
                Emit(output, t0a, t0b, t0c, outward, block, normal);
                Emit(output, t1a, t1b, t1c, outward, block, normal);
            }
        }
    }

    private static void AddNormal(Vector3[] normal, int ia, int ib, int ic, Vector3 outward)
    {
        var cell = _cell!;
        var cross = (cell[ib] - cell[ia]).Cross(cell[ic] - cell[ia]);
        if (cross.Dot(outward) < 0) cross = -cross;
        normal[ia] += cross;
        normal[ib] += cross;
        normal[ic] += cross;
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

    /// <summary>One triangle of cells, wound to face <paramref name="outward"/>, smooth-shaded, in the ground's colour.</summary>
    private static void Emit(Triangles output, int ia, int ib, int ic, Vector3 outward, BlockType block, Vector3[] normal)
    {
        var cell = _cell!;
        Vector3 a = cell[ia], b = cell[ib], c = cell[ic];
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-8f) return;
        // Godot draws clockwise triangles (seen from the front) as front faces.
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); (ib, ic) = (ic, ib); }
        float s = ChunkMesher.BlockSize;
        output.Add(a * s, b * s, c * s, Smooth(normal[ia], outward), Smooth(normal[ib], outward), Smooth(normal[ic], outward),
            Tone(block, a, normal[ia]), Tone(block, b, normal[ib]), Tone(block, c, normal[ic]));
    }

    private static Vector3 Smooth(Vector3 n, Vector3 outward) => n.LengthSquared() < 1e-10f ? outward : n.Normalized();

    /// <summary>The ground's colour at a vertex: by its block, how steep the land is there, and broad patches.</summary>
    private static Color Tone(BlockType block, Vector3 at, Vector3 n)
    {
        var w = at + _origin;
        float up = n.LengthSquared() < 1e-10f ? 1f : n.Normalized().Y;
        int x = Mathf.FloorToInt(w.X), z = Mathf.FloorToInt(w.Z);
        float patch = (Noise(x, z, PatchSize, 0xBEEFu) - 0.5f) * 0.14f + (Noise(x, z, 3, 0x5EEDu) - 0.5f) * 0.05f;
        var c = GroundColour(block, up, 0x80000000u, patch);
        if (block == BlockType.Hive)
        {
            // Hive earth laid in lumpy bands, a little over a block each, darker and lighter by turns.
            int band = Mathf.FloorToInt(w.Y * 0.8f + Noise(x, z, 3, 0x417Eu) * 0.9f);
            float f = (band & 1) == 0 ? 1.05f : 0.9f;
            c = new Color(c.R * f, c.G * f, c.B * f, c.A);
        }
        else if (BlockInfo.IsRubble(block))
        {
            // Rubble: broken pieces, each vertex a shade apart, so a heap reads as lumps, not a smooth hill.
            float f = 0.86f + 0.24f * ((Hash(Mathf.FloorToInt(w.X * 2), Mathf.FloorToInt(w.Y * 2), Mathf.FloorToInt(w.Z * 2)) & 0xFF) / 255f);
            c = new Color(c.R * f, c.G * f, c.B * f, c.A);
        }
        // Ground under thick grass lies in the grass's shade (see LowPolyFoliage.Meadow, which grows it by the same noise).
        if (block == BlockType.Grass && LowPolyFoliage.On)
        {
            float meadow = Noise(x, z, 11, 0xA11u);
            float f = 1f - 0.12f * meadow - 0.03f;
            c = new Color(c.R * f, c.G * f, c.B * f, c.A);
        }
        return c;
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
        else if (block is BlockType.Hive)
            c = c.Lerp(new Color(0.42f, 0.34f, 0.26f), 0.4f + steep * 0.15f); // hive earth: packed, a dull brown
        else if (up < -0.3f)
            c *= 0.85f; // overhangs and cave roofs
        float shade = 0.97f + 0.06f * ((hash >> 24) / 255f) + patch;
        c = new Color(c.R * shade, c.G * shade, c.B * shade);
        c.A = block is BlockType.Lava or BlockType.Crystal ? ChunkMesher.MarkOf(block) : SmoothMark;
        return c;
    }

    /// <summary>
    /// Appends the water of a chunk from its padded copy: a triangle pair to each block face of water open to
    /// the air. Vertices on the surface carry UV.x = 1: the water shader moves them with the waves.
    ///
    /// Along a shore the surface is carried on over the land beside it (<see cref="Shore"/>, from
    /// <paramref name="wide"/>, the copy <see cref="BuildGround"/> was given), so the water ends where the smoothed
    /// land rises out of it and not along the blocks' edges: where it touches the water the surface is level with
    /// it and moves with the waves, and its far side dips under the land. Call right after
    /// <see cref="BuildGround"/> for the same chunk, on the same thread: it reads where the land was drawn.
    ///
    /// With a sea beyond the map's edge (<paramref name="sea"/>), water at its level or under it has no side at the
    /// edge of the world: the water goes on there. (Its side showed through the sea beyond as a band of flat
    /// colour along the map's edge, seen from over that sea.)
    /// </summary>
    public static void BuildWater(ReadOnlySpan<BlockType> padded, ReadOnlySpan<BlockType> wide, Triangles output,
        int cx = 0, int cy = 0, int cz = 0, SeaBeyond? sea = null)
    {
        var colour = ChunkMesher.ColorOf(BlockType.Water);
        bool any = false;
        // The chunk's place in the world, and the highest of its levels the sea beyond the edge covers.
        int ox = cx * S, oz = cz * S, sizeX = sea?.SizeX ?? 0, sizeZ = sea?.SizeZ ?? 0;
        int seaTop = sea is { } beyond ? beyond.Level - cy * S : int.MinValue;
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            if (padded[Pad(x, y, z)] != BlockType.Water) continue;
            any = true;
            bool surface = padded[Pad(x, y + 1, z)] == BlockType.Air;
            float top = y + 1 - (surface ? WaterDrop : 0f);
            if (surface)
            {
                var c = colour; c.A = 0.7f;
                var p00 = new Vector3(x, top, z); var p10 = new Vector3(x + 1, top, z);
                var p01 = new Vector3(x, top, z + 1); var p11 = new Vector3(x + 1, top, z + 1);
                Top(output, x, z, p00, p10, p01, p11, c, 1, 1, 1, 1);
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
                // Open to the air, or, on the surface, against land the surface is not carried over: a side, so no
                // gap shows where the smoothed shore pulls back.
                if (n != BlockType.Air && !(surface && IsSmooth(n) && !Shore(wide, x + dx, y, z + dz))) continue;
                // The edge of the world with the sea carried on beyond it: no side.
                int wx = ox + x + dx, wz = oz + z + dz;
                if (y <= seaTop && (wx < 0 || wx >= sizeX || wz < 0 || wz >= sizeZ)) continue;
                var c = colour * (dx != 0 ? 0.8f : 0.65f); c.A = 0.7f;
                float fx = dx > 0 ? x + 1 : x, fz = dz > 0 ? z + 1 : z;
                Vector3 b0, b1;
                if (dx != 0) { b0 = new Vector3(fx, y, z); b1 = new Vector3(fx, y, z + 1); }
                else { b0 = new Vector3(x, y, fz); b1 = new Vector3(x + 1, y, fz); }
                var t0 = new Vector3(b0.X, top, b0.Z); var t1 = new Vector3(b1.X, top, b1.Z);
                Face(output, b0, b1, t1, t0, new Vector3(dx, 0, dz), c, surface ? 1 : 0);
            }
        }

        // The shore. Most chunks have no water in or beside them.
        if (!any && !AnyOpenWater(wide)) return;
        Span<float> h = stackalloc float[4];
        Span<float> mark = stackalloc float[4];
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            if (!Shore(wide, x, y, z)) continue;
            float level = y + 1 - WaterDrop;
            bool shows = false;
            for (int k = 0; k < 4; k++)
            {
                int i = x + (k & 1), j = z + (k >> 1);
                float land = LandAt(i, y, j);
                // Where the waves lift the surface it shows a little higher up the land.
                shows |= land < level + ShoreWave;
                bool wet = false, inner = true;
                for (int q = 0; q < 4; q++)
                {
                    int bx = i - (q & 1), bz = j - (q >> 1);
                    wet |= OpenWater(wide, bx, y, bz);
                    inner &= Shore(wide, bx, y, bz);
                }
                // A corner on the water moves with it; one with shore all round it lies a little lower (the
                // water runs up the land thinning out); and at the far side of the shore the surface ends under
                // the land, wherever the land is.
                mark[k] = wet ? 1 : 0;
                h[k] = wet ? level : inner ? level - ShoreFall : Mathf.Min(level - ShoreFall, land - ShoreUnder);
            }
            if (!shows) continue;
            var c = colour; c.A = 0.7f;
            Top(output, x, z, new Vector3(x, h[0], z), new Vector3(x + 1, h[1], z), new Vector3(x, h[2], z + 1), new Vector3(x + 1, h[3], z + 1),
                c, mark[0], mark[1], mark[2], mark[3]);
        }
    }

    /// <summary>
    /// The sea beyond the map's edge (see <see cref="OuterSea"/>): the block level of its top water, and the map's
    /// size in blocks.
    /// </summary>
    public readonly record struct SeaBeyond(int Level, int SizeX, int SizeZ);

    /// <summary>How far (blocks) the water's surface falls over a block of shore, how far under the land it ends, and how high the waves lift it.</summary>
    private const float ShoreFall = 0.12f, ShoreUnder = 0.06f, ShoreWave = 0.16f;

    /// <summary>The surface over one block: a triangle pair, the diagonal alternating so the waves fold into a lattice of facets.</summary>
    private static void Top(Triangles output, int x, int z, Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, Color c, float m00, float m10, float m01, float m11)
    {
        if (((x + z) & 1) == 0)
        {
            WaterTri(output, p00, p10, p11, Vector3.Up, c, m00, m10, m11);
            WaterTri(output, p00, p11, p01, Vector3.Up, c, m00, m11, m01);
        }
        else
        {
            WaterTri(output, p00, p10, p01, Vector3.Up, c, m00, m10, m01);
            WaterTri(output, p10, p11, p01, Vector3.Up, c, m10, m11, m01);
        }
    }

    /// <summary>Water with open air over it: its surface is drawn.</summary>
    private static bool OpenWater(ReadOnlySpan<BlockType> wide, int x, int y, int z) =>
        wide[Wide(x, y, z)] == BlockType.Water && wide[Wide(x, y + 1, z)] == BlockType.Air;

    /// <summary>Whether any water with open air over it lies in the chunk or within two blocks of it.</summary>
    private static bool AnyOpenWater(ReadOnlySpan<BlockType> wide)
    {
        for (int y = 0; y < S; y++)
        for (int z = -2; z < S + 2; z++)
        for (int x = -2; x < S + 2; x++)
            if (OpenWater(wide, x, y, z)) return true;
        return false;
    }

    /// <summary>
    /// Whether the water's surface is carried over land block (x, y, z): smoothed land not under water, beside
    /// open water at its own level, with land behind it that is not beside any (so a bar or a dam a block or two
    /// wide, which is drawn rounded off lower than the water, is not drowned), and with no drop beside it for
    /// the water to hang over.
    /// </summary>
    private static bool Shore(ReadOnlySpan<BlockType> wide, int x, int y, int z)
    {
        if (!IsSmooth(wide[Wide(x, y, z)]) || wide[Wide(x, y + 1, z)] == BlockType.Water) return false;
        bool water = false, inland = false;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            if (dx == 0 && dz == 0) continue;
            var n = wide[Wide(x + dx, y, z + dz)];
            if (n == BlockType.Air) return false;
            if (n == BlockType.Water) water |= wide[Wide(x + dx, y + 1, z + dz)] == BlockType.Air;
            else inland |= IsSmooth(n) && Inland(wide, x + dx, y, z + dz);
        }
        return water && inland;
    }

    /// <summary>Land with no water beside it at its own level.</summary>
    private static bool Inland(ReadOnlySpan<BlockType> wide, int x, int y, int z)
    {
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
            if (wide[Wide(x + dx, y, z + dz)] == BlockType.Water) return false;
        return true;
    }

    /// <summary>
    /// The height (blocks, chunk-local) the land was drawn at by <see cref="BuildGround"/> at block corner (i, j)
    /// of the tops of the blocks at level <paramref name="y"/>; no height at all (far above) inside solid ground.
    /// </summary>
    private static float LandAt(int i, int y, int j)
    {
        int ci = Cell(i - 1, y, j - 1);
        return _state![ci] == 0 ? float.MaxValue : _cell![ci].Y;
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

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Color ca, Color cb, Color cc)
        {
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
            Normals.Add(na); Normals.Add(nb); Normals.Add(nc);
            Colors.Add(ca); Colors.Add(cb); Colors.Add(cc);
        }

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color colour, float ma, float mb, float mc)
        {
            Add(a, b, c, normal, colour);
            Uvs.Add(new Vector2(ma, 0)); Uvs.Add(new Vector2(mb, 0)); Uvs.Add(new Vector2(mc, 0));
        }
    }
}
