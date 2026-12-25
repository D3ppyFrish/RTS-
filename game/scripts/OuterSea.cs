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
/// Look only: nothing sails on it and the rules know nothing of it. A map with no sea along its edge (a handmade
/// one) gets none.
/// </summary>
public partial class OuterSea : MeshInstance3D
{
    /// <summary>Blocks from the map's edge the waves run at their full height to, and where they have died away.</summary>
    private const int WavesTo = 40, CalmAt = 168;
    /// <summary>Blocks along the edge to a facet (the map's own water has one a block; twice that does here).</summary>
    private const int Along = 2;
    /// <summary>Blocks the sheet reaches in under the map's own water, and how far (blocks) it dips there: no gap shows where they meet.</summary>
    private const float Under = 1f, Dip = 0.04f;

    /// <summary>The block level of the sea's top water along the map's edge, or -1 with no sea there.</summary>
    public int Level { get; private set; } = -1;

    public void Init(VoxelWorld world, TerrainMaterials terrain)
    {
        Level = SeaLevelAtEdge(world);
        if (Level < 0) return;
        Mesh = Build(world.SizeX, world.SizeZ, Level + 1 - LowPolyMesher.WaterDrop, terrain.Water);
        CastShadow = ShadowCastingSetting.Off;
        GIMode = GIModeEnum.Disabled;
        // The far background of everything see-through: drawn before the smoke, mist and spray in front of it.
        SortingOffset = -4000f;
    }

    /// <summary>
    /// The level most of the map's edge has open water at: every fourth column round the edge is looked at, and
    /// at least a quarter of them must agree.
    /// </summary>
    private static int SeaLevelAtEdge(VoxelWorld w)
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
        // The four sides: a strip out from each edge, and one row in under the map's own water.
        for (int side = 0; side < 4; side++)
        {
            bool alongIsX = side < 2;       // north and south run along X; west and east along Z
            bool low = (side & 1) == 0;     // north and west lie before 0; south and east past the size
            var along = alongIsX ? alongX : alongZ;
            float edge = low ? 0f : alongIsX ? sizeZ : sizeX;
            float sign = low ? -1f : 1f;
            Grid(n + 1, along.Length, (r, c) =>
            {
                // Row 0 is the row under the map's water; the rest are the lines out.
                float outward = r == 0 ? -Under : offsets[r - 1];
                float mark = r == 0 ? 0f : Waves(offsets[r - 1]);
                float y = r == 0 ? level - Dip : level;
                float across = edge + sign * outward;
                return alongIsX ? (along[c], y, across, mark) : (across, y, along[c], mark);
            });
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
    public string Describe() => Level < 0 ? "outer_sea=none" : $"outer_sea={Level} outer_sea_facets={(Mesh as ArrayMesh)?.SurfaceGetArrayIndexLen(0) / 3}";
}
