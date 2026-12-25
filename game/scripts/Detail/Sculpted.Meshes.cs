using System;
using System.IO;
using System.IO.Compression;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Low-poly units: a model designed with Meshy AI, cut down to a few thousand triangles and painted in flat
/// colours offline by <c>scripts/meshy-lowpoly.py</c>, which saves the triangles gzipped as
/// <c>game/models/lowpoly/*.msh.gz</c> beside a voxel copy (<c>*.vox.gz</c>). The voxel copy is cut into limbs as any
/// imported model is (<see cref="CutLimbs"/>), and each triangle goes with the limb its middle lies in, so the mesh
/// walks and fights with the same rig; far out the voxel copy is drawn instead.
///
/// MSHC: "MSHC", an int32 triangle count, then per corner three float32 (a position in the voxel copy's own
/// voxels) and four bytes R, G, B, A; A 0 is the owner's colour, R giving its shade; A 128 a colour that glows.
/// </summary>
public static partial class Sculpted
{
    /// <summary>The triangle files of a low-poly unit: close up, and further out.</summary>
    internal sealed record MeshFiles(string Near, string Middle);

    /// <summary>A low-poly unit (see the class summary): the voxel copy at <paramref name="voxPath"/>, cut into limbs.
    /// <paramref name="lift"/>: a flier, drawn that many of the file's voxels over the ground. <paramref name="lit"/>
    /// palette colours and <paramref name="glows"/> boxes of the voxel copy glow, as on an imported model.</summary>
    private static RigDef MeshRig(string voxPath, string nearMesh, string middleMesh, float stride = 1.2f, float bob = 1f, int lift = 0,
        Color[]? lit = null, (int, int, int, int, int, int, FineMaterial)[]? glows = null) => new()
    {
        Roles = new[] { Role.Body }, Pivots = new[] { Vector3.Zero },
        Build = step => Imported(voxPath, step, glows, lit, team: true, lift: lift),
        StrideBlocks = stride, Bob = bob, Far = true, Source = new ImportSource(voxPath, glows, lit, lift),
        Mesh = new MeshFiles(nearMesh, middleMesh),
    };

    /// <summary>The low-poly unit <paramref name="name"/> from <c>game/models/lowpoly</c>.</summary>
    private static RigDef Low(string name, float stride = 1.2f, float bob = 1f, int lift = 0) =>
        MeshRig($"res://models/lowpoly/{name}.vox.gz", $"res://models/lowpoly/{name}.msh.gz", $"res://models/lowpoly/{name}_lite.msh.gz", stride, bob, lift);

    /// <summary>
    /// A low-poly unit made from its voxels by <c>scripts/voxel-lowpoly.py</c> (no Meshy model): its <paramref name="lit"/>
    /// palette colours glow in the voxel copy drawn far away, as the triangles painted with them do close up.
    /// </summary>
    private static RigDef LowLit(string name, float stride, float bob, params Color[] lit) =>
        MeshRig($"res://models/lowpoly/{name}.vox.gz", $"res://models/lowpoly/{name}.msh.gz", $"res://models/lowpoly/{name}_lite.msh.gz", stride, bob,
            lit: lit.Length > 0 ? lit : null);

    private static RigDef LowLit(string name, params Color[] lit) => LowLit(name, 1.2f, 1f, lit);

    /// <summary>
    /// The triangles at <paramref name="path"/> as one mesh per part: each triangle in the part
    /// <paramref name="part"/> gives the voxel of <paramref name="g"/> at its middle (all in one without it), placed as
    /// <see cref="Fill"/> places the voxels. Null if the file cannot be read.
    /// </summary>
    internal static (ArrayMesh[] Parts, int Triangles)? MeshParts(string path, ImportedGrid g, sbyte[]? part, int parts, int body)
    {
        var data = Unzipped(path);
        if (data == null || data.Length < 8 || data[0] != 'M' || data[1] != 'S' || data[2] != 'H' || data[3] != 'C')
        {
            GD.PrintErr($"Low-poly model {path} is not an MSHC file");
            return null;
        }
        int n = BitConverter.ToInt32(data, 4);
        const int corner = 16;
        if (data.Length < 8 + n * 3 * corner) return null;
        float hx = g.X / 2f, hz = g.Z / 2f;
        var verts = new System.Collections.Generic.List<Vector3>[parts];
        var mats = new System.Collections.Generic.List<Vector2>[parts];
        var normals = new System.Collections.Generic.List<Vector3>[parts];
        var colours = new System.Collections.Generic.List<Color>[parts];
        for (int p = 0; p < parts; p++) { verts[p] = new(); normals[p] = new(); colours[p] = new(); mats[p] = new(); }
        var at = new Vector3[3];
        var rgba = new Color[3];
        for (int t = 0; t < n; t++)
        {
            for (int k = 0; k < 3; k++)
            {
                int o = 8 + (t * 3 + k) * corner;
                at[k] = new Vector3(BitConverter.ToSingle(data, o), BitConverter.ToSingle(data, o + 4), BitConverter.ToSingle(data, o + 8));
                rgba[k] = Color.Color8(data[o + 12], data[o + 13], data[o + 14], data[o + 15]);
            }
            var mid = (at[0] + at[1] + at[2]) / 3f;
            int p = part == null ? 0 : PartNear(g, part, mid, body);
            if (p < 0 || p >= parts) p = Math.Clamp(body, 0, parts - 1);
            // Corners are counter-clockwise from outside; Godot treats clockwise as front-facing.
            var nrm = (at[1] - at[0]).Cross(at[2] - at[0]);
            if (nrm.LengthSquared() < 1e-12f) continue;
            nrm = nrm.Normalized();
            float s = ShadeOf(nrm);
            // Crystals and glowing eyes: bright ice blue to cyan glows (Surface.Glow), as the voxel models' lit colours did.
            var uv = new Vector2(Lit(rgba[0]) ? (int)Surface.Glow : 0, 1);
            for (int i = 0; i < 3; i++)
            {
                int k = i == 0 ? 0 : 3 - i;
                var c = rgba[k];
                verts[p].Add(new Vector3(at[k].X - hx, at[k].Y - g.Lowest, at[k].Z - hz) * Sculpt.UnitSize);
                normals[p].Add(nrm);
                mats[p].Add(uv);
                colours[p].Add(c.A < 0.5f ? new Color(c.R * s, 0, 0, 0) : new Color(c.R * s, c.G * s, c.B * s, 1));
            }
        }
        var meshes = new ArrayMesh[parts];
        int total = 0;
        for (int p = 0; p < parts; p++)
        {
            meshes[p] = new ArrayMesh();
            if (verts[p].Count == 0) continue;
            // UV.y 1: smooth faces, no shade of their own per voxel (DetailShader); UV.x the surface.
            var uvs = mats[p].ToArray();
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts[p].ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = normals[p].ToArray();
            arrays[(int)Mesh.ArrayType.Color] = colours[p].ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            meshes[p].AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            total += verts[p].Count / 3;
        }
        return (meshes, total);
    }

    /// <summary>
    /// Whether a painted colour glows: marked so by the converter (A 128, its GLOW colours: an orb, eyes, a flame),
    /// or a bright, strong ice blue or cyan (crystals, glowing eyes) in a model converted before the mark.
    /// </summary>
    private static bool Lit(Color c) => c.A8 is > 64 and < 192 || c.A > 0.5f && c.H > 0.42f && c.H < 0.62f && c.S > 0.5f && c.V > 0.8f;

    /// <summary>The baked light of a face turned to <paramref name="n"/>, blended from the voxel faces' (FineModel).</summary>
    private static float ShadeOf(Vector3 n) =>
        n.X * n.X * 0.9f + n.Y * n.Y * (n.Y > 0 ? 1f : 0.6f) + n.Z * n.Z * (n.Z > 0 ? 0.82f : 0.78f);

    /// <summary>The part of the filled voxel nearest <paramref name="at"/> (file voxels), looking up to two away; else <paramref name="body"/>.</summary>
    private static int PartNear(ImportedGrid g, sbyte[] part, Vector3 at, int body)
    {
        int cx = (int)MathF.Floor(at.X), cy = (int)MathF.Floor(at.Y), cz = (int)MathF.Floor(at.Z);
        int best = -1;
        float bestD = float.MaxValue;
        for (int r = 0; r <= 2 && best < 0; r++)
            for (int z = cz - r; z <= cz + r; z++)
            for (int y = cy - r; y <= cy + r; y++)
            for (int x = cx - r; x <= cx + r; x++)
            {
                if (g.At(x, y, z) == 0) continue;
                int p = part[x + g.X * (y + g.Y * z)];
                if (p < 0) continue;
                float d = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f).DistanceSquaredTo(at);
                if (d < bestD) { bestD = d; best = p; }
            }
        return best < 0 ? body : best;
    }

    private static byte[]? Unzipped(string path)
    {
        var bytes = Godot.FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0) return null;
        using var gz = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        using var all = new MemoryStream();
        gz.CopyTo(all);
        return all.ToArray();
    }
}
