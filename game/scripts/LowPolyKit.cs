using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// A small kit of flat-shaded, faceted shapes for models drawn in the low-poly look rather than voxel by voxel: the
/// monster dens (<see cref="LowPolyDens"/>) and the boats (<see cref="LowPolyShips"/>). Each shape is a few rings of
/// corners lofted into faces (a rock, a mound, a stick, a plate, a block), or a two-sided sheet (a sail, a tent's
/// cloth, a flag), coloured a face at a time with a little give in the shade so a big face does not look flat.
///
/// Coordinates are the model's own units (a den's voxels, a ship's file voxels); <see cref="ToMesh"/> scales them to
/// metres. Colours follow the unit models' rules: alpha 0 is the owner's colour, red giving its shade. Light from the
/// side is baked into each face as the low-poly units' is (<see cref="Sculpted"/>), and the faces' normals are flat.
/// Shapes that need chance (a rock's lumps) take it from a seed, so a model looks the same every time it is built.
/// </summary>
public sealed class LowPolyKit
{
    private readonly List<Vector3> _verts = new();
    private readonly List<Vector3> _normals = new();
    private readonly List<Color> _colours = new();
    private readonly List<Vector2> _uvs = new();
    private uint _seed;

    public LowPolyKit(uint seed = 1) => _seed = seed * 2654435761u + 0x9E3779B9u;

    public int Triangles => _verts.Count / 3;

    /// <summary>A number from 0 to 1 that the kit's seed and the shapes drawn so far decide.</summary>
    public float Rand()
    {
        _seed ^= _seed << 13;
        _seed ^= _seed >> 17;
        _seed ^= _seed << 5;
        return (_seed & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>A number from -1 to 1.</summary>
    public float Signed() => Rand() * 2f - 1f;

    // ---- faces -------------------------------------------------------------------------------------------------

    /// <summary>A triangle facing away from <paramref name="inside"/>.</summary>
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color colour, Vector3 inside, Surface surface = Surface.Plain)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        var mid = (a + b + c) / 3f;
        if (cross.Dot(mid - inside) < 0) cross = -cross;
        else (b, c) = (c, b);
        Add(a, b, c, cross.Normalized(), colour, surface);
    }

    /// <summary>A triangle seen from both sides (a sail, a flag).</summary>
    public void TwoSided(Vector3 a, Vector3 b, Vector3 c, Color colour, Surface surface = Surface.Plain)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        var n = cross.Normalized();
        // Godot draws clockwise triangles (seen from the front) as front faces: (a, c, b) faces along n.
        Add(a, c, b, n, colour, surface);
        Add(a, b, c, -n, colour, surface);
    }

    /// <summary>A quad seen from both sides, corners in order round it.</summary>
    public void TwoSided(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, Surface surface = Surface.Plain)
    {
        TwoSided(a, b, c, colour, surface);
        TwoSided(a, c, d, colour, surface);
    }

    private void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 n, Color colour, Surface surface)
    {
        float s = Shade(n) * (1f + Signed() * 0.035f);
        var col = colour.A < 0.5f ? new Color(Math.Min(1f, colour.R * s), 0, 0, 0)
            : new Color(Math.Min(1f, colour.R * s), Math.Min(1f, colour.G * s), Math.Min(1f, colour.B * s), 1);
        var uv = new Vector2((int)surface, 1);
        _verts.Add(a); _verts.Add(b); _verts.Add(c);
        for (int k = 0; k < 3; k++)
        {
            _normals.Add(n);
            _colours.Add(col);
            _uvs.Add(uv);
        }
    }

    /// <summary>The baked light of a face turned to <paramref name="n"/>, as the low-poly units have it.</summary>
    private static float Shade(Vector3 n) =>
        n.X * n.X * 0.9f + n.Y * n.Y * (n.Y > 0 ? 1f : 0.6f) + n.Z * n.Z * (n.Z > 0 ? 0.82f : 0.78f);

    // ---- rings and lofts ---------------------------------------------------------------------------------------

    /// <summary>
    /// <paramref name="sides"/> corners round <paramref name="centre"/> across <paramref name="axis"/>, out to
    /// <paramref name="ra"/> one way and <paramref name="rb"/> the other, turned <paramref name="phase"/> (a fraction
    /// of a side) and each pushed in or out by up to <paramref name="jitter"/> of its reach.
    /// </summary>
    public Vector3[] Ring(Vector3 centre, Vector3 axis, float ra, float rb, int sides, float phase = 0f, float jitter = 0f)
    {
        var (u, v) = Basis(axis);
        var ring = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = (i + phase) / sides * Mathf.Tau;
            float k = 1f + Signed() * jitter;
            ring[i] = centre + u * (Mathf.Cos(a) * ra * k) + v * (Mathf.Sin(a) * rb * k);
        }
        return ring;
    }

    /// <summary>Two directions square to <paramref name="axis"/> and to each other (along x and z for an upright axis).</summary>
    public static (Vector3 U, Vector3 V) Basis(Vector3 axis)
    {
        axis = axis.Normalized();
        var u = MathF.Abs(axis.Y) > 0.9f ? Vector3.Right : Vector3.Up.Cross(axis).Normalized();
        if (MathF.Abs(axis.Y) <= 0.9f && u.LengthSquared() < 1e-6f) u = Vector3.Right;
        var v = axis.Cross(u).Normalized();
        if (MathF.Abs(axis.Y) > 0.9f) v = u.Cross(axis).Normalized() * -1f;
        return (u, v);
    }

    private static Vector3 Centroid(Vector3[] ring)
    {
        var c = Vector3.Zero;
        foreach (var p in ring) c += p;
        return c / ring.Length;
    }

    /// <summary>
    /// Faces between each ring and the next (all with the same number of corners; a ring of one corner is a tip),
    /// coloured by <paramref name="band"/> (the band from ring i to i + 1), and the first and last rings closed when
    /// asked.
    /// </summary>
    public void Loft(IReadOnlyList<Vector3[]> rings, Func<int, Color> band, bool capStart, bool capEnd,
        Color? startColour = null, Color? endColour = null, Surface surface = Surface.Plain)
    {
        for (int r = 0; r + 1 < rings.Count; r++)
        {
            var a = rings[r];
            var b = rings[r + 1];
            var inside = (Centroid(a) + Centroid(b)) / 2f;
            var col = band(r);
            int n = Math.Max(a.Length, b.Length);
            for (int i = 0; i < n; i++)
            {
                var a0 = a[i % a.Length]; var a1 = a[(i + 1) % a.Length];
                var b0 = b[i % b.Length]; var b1 = b[(i + 1) % b.Length];
                if (a.Length > 1) Tri(a0, a1, b1, col, inside, surface);
                if (b.Length > 1) Tri(a0, b1, b0, col, inside, surface);
            }
        }
        if (capStart && rings[0].Length > 2) Cap(rings[0], Centroid(rings[1]), startColour ?? band(0), surface);
        if (capEnd && rings[^1].Length > 2) Cap(rings[^1], Centroid(rings[^2]), endColour ?? band(rings.Count - 2), surface);
    }

    /// <summary>A ring closed by a fan from its middle, facing away from <paramref name="inside"/>.</summary>
    public void Cap(Vector3[] ring, Vector3 inside, Color colour, Surface surface = Surface.Plain, float bulge = 0f)
    {
        var c = Centroid(ring);
        if (bulge != 0f) c += (c - inside).Normalized() * bulge;
        for (int i = 0; i < ring.Length; i++) Tri(c, ring[i], ring[(i + 1) % ring.Length], colour, inside, surface);
    }

    // ---- shapes ------------------------------------------------------------------------------------------------

    /// <summary>
    /// A rough rock round <paramref name="centre"/>, <paramref name="size"/> its half sizes: a lumpy, faceted ball a
    /// little flat on the bottom, its corners nudged about by up to <paramref name="rough"/> of its size. The top
    /// faces take <paramref name="top"/> if given (moss, snow).
    /// </summary>
    public void Rock(Vector3 centre, Vector3 size, Color colour, float rough = 0.2f, Color? top = null, int sides = 6)
    {
        float[] ys = { -1f, -0.45f, 0.25f, 0.8f };
        float[] rs = { 0.72f, 1f, 0.92f, 0.5f };
        float phase = Rand();
        var rings = new List<Vector3[]>();
        for (int i = 0; i < ys.Length; i++)
        {
            var c = centre + new Vector3(Signed() * rough * size.X * 0.3f, ys[i] * size.Y, Signed() * rough * size.Z * 0.3f);
            rings.Add(Ring(c, Vector3.Up, size.X * rs[i], size.Z * rs[i], sides, phase + i * 0.5f, rough));
        }
        var t = top ?? colour;
        Loft(rings, r => r >= 2 ? t : colour, true, false);
        Cap(rings[^1], centre, t, bulge: size.Y * 0.12f);
    }

    /// <summary>
    /// A smooth, faceted ball or egg round <paramref name="centre"/> (a sack, a skull, a cocoon), half sizes
    /// <paramref name="size"/>, its upper half <paramref name="top"/> if given.
    /// </summary>
    public void Blob(Vector3 centre, Vector3 size, Color colour, Color? top = null, int sides = 7, float rough = 0.06f)
    {
        float[] ys = { -0.92f, -0.5f, 0.05f, 0.6f, 0.95f };
        float[] rs = { 0.42f, 0.86f, 1f, 0.8f, 0.3f };
        var rings = new List<Vector3[]>();
        float phase = Rand();
        for (int i = 0; i < ys.Length; i++)
            rings.Add(Ring(centre + Vector3.Up * ys[i] * size.Y, Vector3.Up, size.X * rs[i], size.Z * rs[i], sides, phase + i * 0.5f, rough));
        var t = top ?? colour;
        Loft(rings, r => r >= 2 ? t : colour, true, true, colour, t);
    }

    /// <summary>
    /// A mound on the ground: a faceted dome from <paramref name="foot"/> (the middle of its foot) up
    /// <paramref name="height"/>, <paramref name="rx"/> and <paramref name="rz"/> across at the foot; its crown
    /// <paramref name="crown"/> if given.
    /// </summary>
    public void Mound(Vector3 foot, float rx, float height, float rz, Color colour, Color? crown = null, int sides = 10, float rough = 0.06f)
    {
        float[] ts = { 0f, 0.38f, 0.68f, 0.9f };
        var rings = new List<Vector3[]>();
        float phase = Rand();
        foreach (float t in ts)
        {
            float r = MoundProfile(t);
            rings.Add(Ring(foot + Vector3.Up * (t * height), Vector3.Up, rx * r, rz * r, sides, phase, rough));
            phase += 0.5f;
        }
        var c = crown ?? colour;
        Loft(rings, r => r >= 2 ? c : colour, false, false);
        Cap(rings[^1], foot, c, bulge: height * 0.1f);
    }

    /// <summary>How far out a mound reaches (a fraction of its foot) a fraction <paramref name="t"/> of the way up.</summary>
    public static float MoundProfile(float t) => MathF.Sqrt(Math.Max(0f, 1f - t * t * 0.92f)) * (1f - 0.12f * t);

    /// <summary>
    /// A flat, uneven patch lying on the ground (trampled earth, a pool, a slab), its top <paramref name="thick"/>
    /// over <paramref name="foot"/>, <paramref name="rx"/> and <paramref name="rz"/> across.
    /// </summary>
    public void Plate(Vector3 foot, float rx, float rz, float thick, Color colour, int sides = 8, float rough = 0.12f)
    {
        float phase = Rand();
        var bottom = Ring(foot + Vector3.Down * 0.4f, Vector3.Up, rx, rz, sides, phase, rough);
        var top = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            var p = bottom[i];
            top[i] = foot + new Vector3((p.X - foot.X) * 0.94f, thick, (p.Z - foot.Z) * 0.94f);
        }
        Loft(new[] { bottom, top }, _ => colour, false, true);
    }

    /// <summary>
    /// A stick from <paramref name="a"/> to <paramref name="b"/>, <paramref name="r0"/> thick at the one end and
    /// <paramref name="r1"/> at the other (0 for a point): a bone, a reed, a post, a mast, a log.
    /// </summary>
    public void Stick(Vector3 a, Vector3 b, float r0, float r1, Color colour, int sides = 5, Color? ends = null, float rough = 0f,
        Surface surface = Surface.Plain)
    {
        var axis = b - a;
        if (axis.LengthSquared() < 1e-8f) return;
        float phase = Rand();
        var start = Ring(a, axis, r0, r0, sides, phase, rough);
        var end = r1 <= 0.001f ? new[] { b } : Ring(b, axis, r1, r1, sides, phase, rough);
        Loft(new[] { start, end }, _ => colour, true, true, ends ?? colour, ends ?? colour, surface);
    }

    /// <summary>A stick through the given points in turn, as smooth as its joints allow (a root, a coiled skin, a rope).</summary>
    public void Path(IReadOnlyList<Vector3> points, float r0, float r1, Color colour, int sides = 5)
    {
        var rings = new List<Vector3[]>();
        float phase = Rand();
        for (int i = 0; i < points.Count; i++)
        {
            var dir = i == 0 ? points[1] - points[0] : i == points.Count - 1 ? points[i] - points[i - 1] : points[i + 1] - points[i - 1];
            float r = r0 + (r1 - r0) * i / Math.Max(1, points.Count - 1);
            rings.Add(Ring(points[i], dir, r, r, sides, phase));
        }
        Loft(rings, _ => colour, true, true);
    }

    /// <summary>
    /// A block from <paramref name="lo"/> to <paramref name="hi"/>, its upright edges cut back by
    /// <paramref name="bevel"/> and its top drawn in by <paramref name="taper"/> on every side (a crate, a seat of
    /// stone, a standing stone). <paramref name="top"/> colours its top face if given.
    /// </summary>
    public void Block(Vector3 lo, Vector3 hi, Color colour, float bevel = 0.25f, float taper = 0f, Color? top = null, float rough = 0f,
        Surface surface = Surface.Plain)
    {
        var bottom = Rect(lo.X, lo.Z, hi.X, hi.Z, lo.Y, bevel, rough);
        var upper = Rect(lo.X + taper, lo.Z + taper, hi.X - taper, hi.Z - taper, hi.Y, bevel, rough);
        Loft(new[] { bottom, upper }, _ => colour, true, true, colour, top ?? colour, surface);
    }

    /// <summary>A rectangle's corners at height y, its corners cut back by <paramref name="bevel"/>.</summary>
    private Vector3[] Rect(float x0, float z0, float x1, float z1, float y, float bevel, float rough)
    {
        bevel = Math.Min(bevel, Math.Min(x1 - x0, z1 - z0) * 0.45f);
        var pts = bevel <= 0.01f
            ? new[] { new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1) }
            : new[]
            {
                new Vector3(x0 + bevel, y, z0), new Vector3(x1 - bevel, y, z0), new Vector3(x1, y, z0 + bevel), new Vector3(x1, y, z1 - bevel),
                new Vector3(x1 - bevel, y, z1), new Vector3(x0 + bevel, y, z1), new Vector3(x0, y, z1 - bevel), new Vector3(x0, y, z0 + bevel),
            };
        if (rough > 0)
            for (int i = 0; i < pts.Length; i++) pts[i] += new Vector3(Signed() * rough, Signed() * rough * 0.5f, Signed() * rough);
        return pts;
    }

    /// <summary>
    /// A standing stone or a spire: an upright, tapering, rough-sided pillar from <paramref name="foot"/> up
    /// <paramref name="height"/>, <paramref name="r"/> across at its foot and <paramref name="tip"/> of that at its top
    /// (0 for a point), leaning by <paramref name="lean"/>.
    /// </summary>
    public void Pillar(Vector3 foot, float height, float r, float tip, Color colour, Vector3 lean = default, int sides = 5,
        float rough = 0.15f, Color? top = null, int rings = 3)
    {
        var list = new List<Vector3[]>();
        float phase = Rand();
        for (int i = 0; i <= rings; i++)
        {
            float t = (float)i / rings;
            var c = foot + Vector3.Up * (height * t) + lean * t;
            float rr = r * (1f - (1f - tip) * t);
            if (i == rings && tip <= 0.001f) list.Add(new[] { c });
            else list.Add(Ring(c, Vector3.Up, rr, rr, sides, phase, rough));
        }
        var t2 = top ?? colour;
        Loft(list, k => k == rings - 1 ? t2 : colour, false, true, colour, t2);
    }

    /// <summary>A crystal: a six-sided shaft from <paramref name="foot"/> along <paramref name="up"/>, coming to a point.</summary>
    public void Crystal(Vector3 foot, Vector3 up, float r, Color colour, Color tip, Surface surface = Surface.Glow)
    {
        float phase = Rand();
        var shaft = foot + up * 0.78f;
        Loft(new[] { Ring(foot - up.Normalized() * 0.5f, up, r, r, 6, phase), Ring(shaft, up, r, r, 6, phase), new[] { foot + up } },
            k => k == 0 ? colour : tip, false, false, null, null, surface);
    }

    /// <summary>A disc standing on its own (a dark way in, a shield, an eye), facing <paramref name="normal"/>.</summary>
    public void Disc(Vector3 centre, Vector3 normal, float ra, float rb, Color colour, int sides = 8, float thick = 0.3f)
    {
        var n = normal.Normalized();
        var back = Ring(centre - n * thick, n, ra, rb, sides);
        var front = new Vector3[sides];
        for (int i = 0; i < sides; i++) front[i] = back[i] + n * thick;
        Loft(new[] { back, front }, _ => colour, true, true);
    }

    /// <summary>
    /// A ridge tent from <paramref name="lo"/> to <paramref name="hi"/> (the ridge along x at the top's middle): two
    /// sloping sides of <paramref name="cloth"/> and the gable ends.
    /// </summary>
    public void Tent(Vector3 lo, Vector3 hi, Color cloth, Color? ends = null, Color? dark = null)
    {
        float zm = (lo.Z + hi.Z) / 2f;
        var a0 = new Vector3(lo.X, lo.Y, lo.Z); var a1 = new Vector3(hi.X, lo.Y, lo.Z);
        var b0 = new Vector3(lo.X, lo.Y, hi.Z); var b1 = new Vector3(hi.X, lo.Y, hi.Z);
        var r0 = new Vector3(lo.X - 0.3f, hi.Y, zm); var r1 = new Vector3(hi.X + 0.3f, hi.Y, zm);
        var inside = new Vector3((lo.X + hi.X) / 2f, lo.Y + (hi.Y - lo.Y) * 0.3f, zm);
        Tri(a0, a1, r1, cloth, inside); Tri(a0, r1, r0, cloth, inside);
        Tri(b0, b1, r1, cloth, inside); Tri(b0, r1, r0, cloth, inside);
        var e = ends ?? cloth;
        Tri(a0, b0, r0, e, inside);
        Tri(a1, b1, r1, dark ?? e, inside);
    }

    /// <summary>
    /// A keg standing at <paramref name="foot"/>, <paramref name="r"/> across and <paramref name="h"/> tall, bulging
    /// in the middle, with two bands of <paramref name="band"/>.
    /// </summary>
    public void Keg(Vector3 foot, float r, float h, Color wood, Color band, int sides = 8)
    {
        float[] ts = { 0f, 0.14f, 0.24f, 0.5f, 0.76f, 0.86f, 1f };
        float[] rs = { 0.84f, 0.94f, 0.97f, 1.05f, 0.97f, 0.94f, 0.84f };
        var rings = new List<Vector3[]>();
        float phase = Rand();
        for (int i = 0; i < ts.Length; i++) rings.Add(Ring(foot + Vector3.Up * (ts[i] * h), Vector3.Up, r * rs[i], r * rs[i], sides, phase));
        Loft(rings, k => k is 1 or 4 ? band : wood, true, true, wood, wood);
    }

    /// <summary>A grid of quads seen from both sides through the given points (a sail), each coloured by <paramref name="colour"/>.</summary>
    public void Sheet(Vector3[,] p, Func<int, int, Color> colour, Surface surface = Surface.Plain)
    {
        int nu = p.GetLength(0), nv = p.GetLength(1);
        for (int i = 0; i + 1 < nu; i++)
        for (int j = 0; j + 1 < nv; j++)
            TwoSided(p[i, j], p[i + 1, j], p[i + 1, j + 1], p[i, j + 1], colour(i, j), surface);
    }

    // ---- the mesh ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Everything drawn so far as one mesh, scaled by <paramref name="scale"/> and moved by <paramref name="offset"/>
    /// (in the model's units, before scaling); null if nothing was drawn.
    /// </summary>
    public ArrayMesh? ToMesh(float scale, Vector3 offset = default)
    {
        if (_verts.Count == 0) return null;
        var verts = new Vector3[_verts.Count];
        for (int i = 0; i < verts.Length; i++) verts[i] = (_verts[i] + offset) * scale;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colours.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uvs.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
