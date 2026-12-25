using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The water of a flood, drawn welling up and draining away. The rules turn flooded ground to water in a tick and
/// back to ground in another. While that ground sinks or rises (<see cref="Kind.FloodSink"/>,
/// <see cref="Kind.FloodDrain"/>) the chunks draw the pool's bed dry (<see cref="ChunkRenderer.SetVeil"/>) and the
/// water is a sheet of its own, made as the chunks make theirs (<see cref="LowPolyMesher.BuildWater"/>: the same
/// facets, colour and waves): it wells up from under the bed over the ground as that goes down, and sinks away
/// under the ground that comes back. It ends, flooding, exactly where the chunks will draw the water.
/// </summary>
public partial class SpellRenderer
{
    /// <summary>A flood's water while its ground moves.</summary>
    internal sealed class Sheet
    {
        public MeshInstance3D Node = null!;
        public ArrayMesh Mesh = null!;
        public Godot.Collections.Array Arrays = null!;
        public Vector3[] Base = Array.Empty<Vector3>(), Now = Array.Empty<Vector3>();
        /// <summary>Per vertex: its place along the pool, and its lag (seconds).</summary>
        public float[] Along = Array.Empty<float>(), Lag = Array.Empty<float>();
        public bool Rested;
    }

    /// <summary>How far under where it lies (blocks) a flood's water starts from and drains to: under the pool's bed and its swells.</summary>
    private const float WaterWay = 1.2f;

    /// <summary>How far through its ground's sinking (0 to 1) a flood's water starts to well up, and through its rising that it has drained away.</summary>
    public const float WellsFrom = 0.22f, DrainedBy = 0.72f;

    private ShaderMaterial _waterMaterial = null!;

    /// <summary>How much of its way up (0 to 1) a flood's water is, its ground <paramref name="u"/> of the way through sinking.</summary>
    public static float Welled(float u) => Mathf.SmoothStep(WellsFrom, 1f, u);

    /// <summary>How much of its way down (0 to 1) a flood's water is, its ground <paramref name="u"/> of the way through rising.</summary>
    public static float Drained(float u) => Mathf.SmoothStep(0f, DrainedBy, u);

    /// <summary>
    /// How far under where it lies (metres) the water of a flood is, its ground <paramref name="u"/> of the way through
    /// sinking (<paramref name="welling"/>) or rising.
    /// </summary>
    public static float WaterDown(bool welling, float u) => WaterWay * Bs * (welling ? 1f - Welled(u) : Drained(u));

    /// <summary>The water over the blocks of a flood, as the chunks draw water: where it lies once the ground is flooded.</summary>
    private Sheet? BuildSheet(Shift s)
    {
        var w = _sim.World;
        var own = new HashSet<(int, int, int)>(s.Blocks);
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var colours = new List<Color>();
        var uvs = new List<Vector2>();
        var colour = ChunkMesher.ColorOf(BlockType.Water);

        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color tint, float ma, float mb, float mc)
        {
            // Wound as LowPolyMesher.WaterTri winds its own.
            if ((b - a).Cross(c - a).Dot(outward) > 0) { (b, c) = (c, b); (mb, mc) = (mc, mb); }
            vertices.Add(a * Bs); vertices.Add(b * Bs); vertices.Add(c * Bs);
            normals.Add(outward); normals.Add(outward); normals.Add(outward);
            colours.Add(tint); colours.Add(tint); colours.Add(tint);
            uvs.Add(new Vector2(ma, 0)); uvs.Add(new Vector2(mb, 0)); uvs.Add(new Vector2(mc, 0));
        }

        foreach (var (x, y, z) in s.Blocks)
        {
            // Under the fog of war the land is drawn as it was last seen: no water comes or goes there.
            if (!_fog.Sees(x, z)) continue;
            float top = y + 1 - LowPolyMesher.WaterDrop;
            var c = colour; c.A = 0.7f;
            Vector3 p00 = new(x, top, z), p10 = new(x + 1, top, z), p01 = new(x, top, z + 1), p11 = new(x + 1, top, z + 1);
            if (((x + z) & 1) == 0)
            {
                Tri(p00, p10, p11, Vector3.Up, c, 1, 1, 1);
                Tri(p00, p11, p01, Vector3.Up, c, 1, 1, 1);
            }
            else
            {
                Tri(p00, p10, p01, Vector3.Up, c, 1, 1, 1);
                Tri(p10, p11, p01, Vector3.Up, c, 1, 1, 1);
            }
            // Its sides, down to the bed: toward everything but more of the pool and water that lay there already, so
            // no gap shows where the smoothed shore pulls back.
            for (int d = 0; d < 4; d++)
            {
                int dx = d == 0 ? 1 : d == 1 ? -1 : 0, dz = d == 2 ? 1 : d == 3 ? -1 : 0;
                if (own.Contains((x + dx, y, z + dz)) || w.Get(x + dx, y, z + dz) == BlockType.Water) continue;
                var side = colour * (dx != 0 ? 0.8f : 0.65f); side.A = 0.7f;
                float fx = dx > 0 ? x + 1 : x, fz = dz > 0 ? z + 1 : z;
                Vector3 b0, b1;
                if (dx != 0) { b0 = new Vector3(fx, y, z); b1 = new Vector3(fx, y, z + 1); }
                else { b0 = new Vector3(x, y, fz); b1 = new Vector3(x + 1, y, fz); }
                Vector3 t0 = new(b0.X, top, b0.Z), t1 = new(b1.X, top, b1.Z), outward = new(dx, 0, dz);
                Tri(b0, b1, t1, outward, side, 0, 0, 1);
                Tri(b0, t1, t0, outward, side, 0, 1, 1);
            }
        }
        if (vertices.Count == 0) return null;
        var sheet = new Sheet { Base = vertices.ToArray(), Now = vertices.ToArray(), Along = new float[vertices.Count], Lag = new float[vertices.Count] };
        for (int i = 0; i < sheet.Base.Length; i++)
            (sheet.Along[i], sheet.Lag[i]) = (s.Along(sheet.Base[i].X, sheet.Base[i].Z), LidLag(s, sheet.Base[i].X, sheet.Base[i].Z));
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = sheet.Now;
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colours.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        sheet.Arrays = arrays;
        sheet.Mesh = new ArrayMesh();
        sheet.Node = new MeshInstance3D { Mesh = sheet.Mesh, MaterialOverride = _waterMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(sheet.Node);
        return sheet;
    }

    /// <summary>Puts a flood's water where it has got to, <paramref name="t"/> seconds after the tick its ground began to move in.</summary>
    private void MoveSheet(Shift s, Sheet sheet, float t)
    {
        bool busy = false, welling = s.Kind == Kind.FloodSink;
        for (int i = 0; i < sheet.Base.Length; i++)
        {
            // Welling up, it runs the pool with the ground that gives. Draining, it goes down nearly as one, a little
            // ahead where the ground comes back first: water lying steep catches the sky, and reads as a white sheet.
            float begins = s.Begins(sheet.Along[i]);
            if (!welling) begins = s.Start + 0.35f * s.Wave + 0.3f * (begins - s.Start);
            float u = Math.Clamp((t - begins - (welling ? sheet.Lag[i] : 0f)) / s.Move, 0f, 1f);
            if (u > 0f && u < 1f) busy = true;
            var v = sheet.Base[i];
            v.Y -= WaterDown(welling, u);
            sheet.Now[i] = v;
        }
        if (!busy && sheet.Rested) return;
        sheet.Rested = !busy;
        sheet.Arrays[(int)Mesh.ArrayType.Vertex] = sheet.Now;
        sheet.Mesh.ClearSurfaces();
        sheet.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, sheet.Arrays);
    }
}
