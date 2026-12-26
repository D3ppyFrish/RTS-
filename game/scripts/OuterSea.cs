using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The sea beyond the edge of the map. The map is an island with sea all round it, and its water used to stop at
/// the map's edge: from a low camera the world ended in a straight line, with the underside of the sky past it.
/// This is a sheet of water at the sea's level from the map's edge out past where the camera sees, in the
/// water's own material (<see cref="TerrainMaterials.Water"/>), so it has the colour, the mirror, the haze and
/// the fog of war of the sea it carries on from. Beside the map it has the sea's waves; they die away over the
/// blocks from <see cref="WavesTo"/> to <see cref="CalmAt"/>, and from there to the horizon it lies flat.
///
/// Along the map's edge it has a point to every block, where the map's own water has its points, at the same
/// height and moved by the same waves: the two surfaces are one, with no step, gap or wall between them (the
/// map's water has no side there: <see cref="ChunkRenderer.SeaBeyond"/>).
///
/// The map's bed carries on under it (<see cref="BuildBed"/>), in the land's own material. A little of the sunlit
/// bed shows through the map's water, so with nothing under the sheet the sea past the edge was a deeper blue than
/// the sea beside it: seen from above, a straight line across the water. And whatever reads how far off the scene
/// is (the mist, the clouds' shadows, the soft focus) now finds past the edge what it finds this side of it.
///
/// Look only: nothing sails on it and the rules know nothing of it. A map with no sea along its edge (a handmade
/// one) gets none.
/// </summary>
public partial class OuterSea : MeshInstance3D
{
    /// <summary>Blocks from the map's edge the waves run at their full height to, and where they have died away.</summary>
    private const int WavesTo = 40, CalmAt = 168;
    /// <summary>Blocks along the edge to a facet (the map's own water has one a block; twice that does here).</summary>
    private const int Along = 2;
    /// <summary>
    /// Blocks the sheet's lip reaches in under the map's own water, so not a pixel of the bed shows between them
    /// where the two are worked out a hair apart. A millimetre: where two sheets of water lie over each other none
    /// of the sunlit bed shows through, and the sea there is a deeper blue (a row a block wide under the map's
    /// water was a band along the edge, seen from above, and a twentieth of a block still a hairline close up).
    /// </summary>
    private const float Under = 0.002f;
    /// <summary>
    /// Blocks the bed reaches in under the map's own, and how far (blocks) it lies under it: the map's ground ends
    /// rounded off most of a block short of its edge, which left a dark trench along it.
    /// </summary>
    private const float BedUnder = 3f, BedDrop = 0.3f;

    /// <summary>The block level of the sea's top water along the map's edge, or -1 with no sea there.</summary>
    public int Level { get; private set; } = -1;
    /// <summary>The block level of the top of the sea's bed along the map's edge, or -1 with no sea there.</summary>
    public int BedLevel { get; private set; } = -1;

    public void Init(VoxelWorld world, TerrainMaterials terrain)
    {
        Level = SeaLevelAtEdge(world);
        if (Level < 0) return;
        Mesh = Build(world.SizeX, world.SizeZ, Level + 1 - LowPolyMesher.WaterDrop, terrain.Water);
        CastShadow = ShadowCastingSetting.Off;
        GIMode = GIModeEnum.Disabled;
        // The far background of everything see-through: drawn before the smoke, mist and spray in front of it.
        SortingOffset = -4000f;

        var (bed, block) = BedAtEdge(world, Level);
        BedLevel = bed;
        AddChild(new MeshInstance3D
        {
            Mesh = BuildBed(world.SizeX, world.SizeZ, bed + 1 - BedDrop, block, terrain.Opaque),
            CastShadow = ShadowCastingSetting.Off,
            GIMode = GIModeEnum.Disabled,
        });
    }

    /// <summary>
    /// What the sea at <paramref name="sea"/> lies on along the map's edge: the level and the kind of block most of
    /// its columns there come down to.
    /// </summary>
    private static (int Level, BlockType Block) BedAtEdge(VoxelWorld w, int sea)
    {
        var levels = new int[w.SizeY];
        var kinds = new SortedDictionary<int, int>();
        void Look(int x, int z)
        {
            if (w.Get(x, sea, z) != BlockType.Water) return;
            int y = sea;
            while (y > 0 && w.Get(x, y, z) == BlockType.Water) y--;
            levels[y]++;
            int kind = (int)w.Get(x, y, z);
            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
        }
        for (int x = 0; x < w.SizeX; x += 4) { Look(x, 0); Look(x, w.SizeZ - 1); }
        for (int z = 0; z < w.SizeZ; z += 4) { Look(0, z); Look(w.SizeX - 1, z); }
        int best = 0;
        for (int y = 1; y < levels.Length; y++)
            if (levels[y] > levels[best]) best = y;
        var block = BlockType.Sand;
        int most = 0;
        foreach (var (kind, count) in kinds)
            if (count > most) { most = count; block = (BlockType)kind; }
        return (best, block);
    }

    /// <summary>
    /// The bed under the sheet: flat, a little under the level of the map's own bed along its edge and of its
    /// ground, from just inside the edge out as far as the sheet goes. Eight great facets: nothing of it is seen but
    /// its colour through the water.
    /// </summary>
    private static ArrayMesh BuildBed(int sizeX, int sizeZ, float level, BlockType block, Material land)
    {
        float s = ChunkMesher.BlockSize, far = Offsets()[^1];
        float[] xs = { -far, BedUnder, sizeX - BedUnder, sizeX + far }, zs = { -far, BedUnder, sizeZ - BedUnder, sizeZ + far };
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++)
        {
            if (i == 1 && j == 1) continue; // the map itself
            int a = vertices.Count;
            vertices.Add(new Vector3(xs[i], level, zs[j]) * s);
            vertices.Add(new Vector3(xs[i + 1], level, zs[j]) * s);
            vertices.Add(new Vector3(xs[i + 1], level, zs[j + 1]) * s);
            vertices.Add(new Vector3(xs[i], level, zs[j + 1]) * s);
            // Facing up.
            indices.AddRange(new[] { a, a + 1, a + 2, a, a + 2, a + 3 });
        }
        var normals = new Vector3[vertices.Count];
        var colours = new Color[vertices.Count];
        Array.Fill(normals, Vector3.Up);
        Array.Fill(colours, LowPolyMesher.GroundColour(block, 1f, 0u));
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, land);
        return mesh;
    }

    /// <summary>
    /// The level most of the map's edge has open water at: every fourth column round the edge is looked at, and
    /// at least a quarter of them must agree.
    /// </summary>
    public static int SeaLevelAtEdge(VoxelWorld w)
    {
        var counts = new int[w.SizeY];
        int looked = 0;
        void Look(int x, int z)
        {
            looked++;
            for (int y = w.SizeY - 1; y >= 0; y--)
            {
                var b = w.Get(x, y, z);
                if (b == BlockType.Air) continue;
                if (b == BlockType.Water) counts[y]++;
                return;
            }
        }
        for (int x = 0; x < w.SizeX; x += 4) { Look(x, 0); Look(x, w.SizeZ - 1); }
        for (int z = 0; z < w.SizeZ; z += 4) { Look(0, z); Look(w.SizeX - 1, z); }
        int best = 0;
        for (int y = 1; y < counts.Length; y++)
            if (counts[y] > counts[best]) best = y;
        return counts[best] * 4 >= looked ? best : -1;
    }

    /// <summary>Blocks out from the map's edge to each line of the sheet: facets as wide as they are long beside the map, then ever wider.</summary>
    private static int[] Offsets()
    {
        var o = new List<int>();
        for (int d = 0; d <= WavesTo; d += Along) o.Add(d);
        // The waves die away slowly, over lines ever further apart, so no line shows across the sea where they end.
        foreach (int d in new[] { 43, 46, 50, 54, 59, 64, 70, 77, 85, 94, 104, 116, 130, 147, CalmAt, 200, 264, 392, 648, 1160, 2184, 4232 }) o.Add(d);
        return o.ToArray();
    }

    /// <summary>How much of the waves' height the sheet has a number of blocks out: all of it, then less, then none.</summary>
    private static float Waves(int offset) => 1f - Mathf.Clamp((offset - WavesTo) / (float)(CalmAt - WavesTo), 0f, 1f);

    private static ArrayMesh Build(int sizeX, int sizeZ, float level, Material water)
    {
        var offsets = Offsets();
        var vertices = new List<Vector3>();
        var marks = new List<Vector2>();
        var indices = new List<int>();
        float s = ChunkMesher.BlockSize;

        int Vertex(float x, float y, float z, float mark)
        {
            vertices.Add(new Vector3(x, y, z) * s);
            // The waves' share, and whether the sheet lies flat here (the shader then takes the sheet's own normal).
            marks.Add(new Vector2(mark, mark <= 0f ? 1f : 0f));
            return vertices.Count - 1;
        }

        // A grid of rows by columns of points, from a function of (row, column), joined into facets facing up; the
        // diagonal alternates, as it does in the map's own water, so the waves fold it into a lattice.
        void Grid(int rows, int columns, Func<int, int, (float X, float Y, float Z, float Mark)> point)
        {
            int first = vertices.Count;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                var p = point(r, c);
                Vertex(p.X, p.Y, p.Z, p.Mark);
            }
            for (int r = 0; r + 1 < rows; r++)
            for (int c = 0; c + 1 < columns; c++)
            {
                int a = first + r * columns + c, b = a + 1, d = a + columns, e = d + 1;
                if (((r + c) & 1) == 0) { Facet(a, b, e); Facet(a, e, d); }
                else { Facet(a, b, d); Facet(b, e, d); }
            }
        }

        // Wound so that it faces up, whichever way round the grid's rows and columns run.
        void Facet(int a, int b, int c)
        {
            var cross = (vertices[b] - vertices[a]).Cross(vertices[c] - vertices[a]);
            if (cross.Y > 0) (b, c) = (c, b);
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        // Lines along an edge of the map, every few blocks and at its end.
        static float[] Lines(int size)
        {
            var l = new List<float>();
            for (int v = 0; v < size; v += Along) l.Add(v);
            l.Add(size);
            return l.ToArray();
        }

        float[] alongX = Lines(sizeX), alongZ = Lines(sizeZ);
        int n = offsets.Length;
        // The four sides: a strip out from each edge.
        for (int side = 0; side < 4; side++)
        {
            bool alongIsX = side < 2;       // north and south run along X; west and east along Z
            bool low = (side & 1) == 0;     // north and west lie before 0; south and east past the size
            var along = alongIsX ? alongX : alongZ;
            int size = alongIsX ? sizeX : sizeZ;
            float edge = low ? 0f : alongIsX ? sizeZ : sizeX;
            float sign = low ? -1f : 1f;
            (float, float, float, float) At(float a, float outward, float mark)
            {
                float across = edge + sign * outward;
                return alongIsX ? (a, level, across, mark) : (across, level, a, mark);
            }
            // From the sheet's first line out from the edge to its last, in its own facets.
            int sheet = vertices.Count;
            Grid(n - 1, along.Length, (r, c) => At(along[c], offsets[r + 1], Waves(offsets[r + 1])));
            // The lip under the map's water and the line along its edge: a point to each block, as the map's own
            // water has, with all of the waves.
            int line = vertices.Count + size + 1;
            Grid(2, size + 1, (r, c) => At(c, r == 0 ? -Under : 0f, 1f));
            // From the points along the edge to the sheet's own, fewer: a fan to each of its facets.
            for (int c = 0; c + 1 < along.Length; c++)
            {
                int e0 = line + (int)along[c], e1 = line + (int)along[c + 1], s0 = sheet + c, s1 = s0 + 1;
                for (int e = e0; e < e1; e++) Facet(e, e + 1, 2 * e < e0 + e1 ? s0 : s1);
                Facet(s0, s1, (e0 + e1 + 1) / 2);
            }
        }
        // The four corners: the lines out of two sides crossing.
        for (int corner = 0; corner < 4; corner++)
        {
            bool west = (corner & 1) == 0, north = corner < 2;
            Grid(n, n, (r, c) =>
            {
                float x = west ? -offsets[c] : sizeX + offsets[c];
                float z = north ? -offsets[r] : sizeZ + offsets[r];
                return (x, level, z, Mathf.Min(Waves(offsets[r]), Waves(offsets[c])));
            });
        }

        var normals = new Vector3[vertices.Count];
        var colours = new Color[vertices.Count];
        var colour = ChunkMesher.ColorOf(BlockType.Water);
        colour.A = 0.7f;
        Array.Fill(normals, Vector3.Up);
        Array.Fill(colours, colour);
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.TexUV] = marks.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, water);
        return mesh;
    }

    /// <summary>For scripted input's <c>print</c>: the sea's level and how much of it is drawn.</summary>
    public string Describe() => Level < 0 ? "outer_sea=none" : $"outer_sea={Level} outer_sea_facets={(Mesh as ArrayMesh)?.SurfaceGetArrayIndexLen(0) / 3} outer_bed={BedLevel}";
}
