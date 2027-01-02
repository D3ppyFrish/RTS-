using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The travelling fair as it stands: three round pavilions in striped cloth, each with its door drawn open toward the
/// middle, a scalloped valance, guy ropes and a pennant flying, strings of little flags between their tops, and crates
/// and barrels in the middle. The cloth stirs: each vertex says how freely it moves (its alpha). Its people are in
/// <c>ItemRenderer.Folk.cs</c>.
/// </summary>
public partial class ItemRenderer
{
    /// <summary>The fair's three colours of cloth, a pavilion each.</summary>
    private static readonly Color[] FairCloth = { new(0.78f, 0.2f, 0.18f), new(0.2f, 0.42f, 0.72f), new(0.86f, 0.66f, 0.18f) };
    private static readonly Color FairPale = new(0.93f, 0.89f, 0.8f);

    /// <summary>How many strips of cloth a pavilion is sewn from, its colour and the pale one by turns.</summary>
    private const int Strips = 16;

    private ShaderMaterial? _fairCloth;

    /// <summary>Where pavilion <paramref name="k"/> stands, in blocks from the fair's middle: its bearing in radians and how far off, how big it is.</summary>
    private static (float Bearing, float Far, float Size) Pavilion(int k) => (k * MathF.Tau / 3f + 0.4f, 8.4f, k == 0 ? 2.5f : 2f);

    private const string FairClothCode = """
        shader_type spatial;
        render_mode cull_disabled;
        // What is sewn down does not move (alpha 0); a free edge stirs, a pennant's tip most of all (alpha 1).
        uniform float t = 0.0;
        void vertex() {
            float free = COLOR.a;
            float at = VERTEX.x * 3.1 + VERTEX.z * 2.3;
            VERTEX += NORMAL * free * (0.16 * sin(t * 5.2 + at * 1.7) + 0.07 * sin(t * 9.1 + at * 3.4));
            VERTEX.y -= 0.06 * free * (1.0 + sin(t * 3.3 + at));
        }
        void fragment() {
            ALBEDO = COLOR.rgb;
            ROUGHNESS = 0.92;
        }
        """;

    private Node3D MakeFair()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var tops = new Vector3[3];
        for (int k = 0; k < 3; k++)
        {
            var (a, far, size) = Pavilion(k);
            var at = new Vector3(MathF.Cos(a) * far * s, 0, MathF.Sin(a) * far * s);
            Pitch(st, at, size * s, a + MathF.PI, FairCloth[k], FairCloth[(k + 1) % 3]);
            tops[k] = at + new Vector3(0, 3.36f * size * s, 0);
            Box(root, new Vector3(0.12f * s, 1.5f * s, 0.12f * s), at + new Vector3(0, 3.4f * size * s + 0.75f * s, 0), new Color(0.35f, 0.25f, 0.15f));
        }
        for (int k = 0; k < 3; k++) Bunting(st, tops[k], tops[(k + 1) % 3], s);
        _fairCloth = new ShaderMaterial { Shader = new Shader { Code = FairClothCode } };
        root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = _fairCloth });

        var wood = new Color(0.55f, 0.38f, 0.22f);
        Box(root, new Vector3(1.6f * s, 1.6f * s, 1.6f * s), new Vector3(0.4f * s, 0.8f * s, -0.6f * s), wood, new Vector3(0, 0.3f, 0));
        Box(root, new Vector3(1.2f * s, 1.2f * s, 1.2f * s), new Vector3(0.6f * s, 2.2f * s, -0.4f * s), wood.Lightened(0.12f), new Vector3(0, -0.2f, 0));
        for (int k = 0; k < 2; k++)
        {
            var at = new Vector3((-1.6f + k * 0.3f) * s, 0.8f * s, (1f + k * 1.4f) * s);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.64f * s, BottomRadius = 0.64f * s, Height = 1.6f * s, RadialSegments = 10 },
                MaterialOverride = Matte(wood.Darkened(0.2f)),
                Position = at,
            });
            foreach (float hoop in new[] { -0.45f, 0.45f })
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.67f * s, BottomRadius = 0.67f * s, Height = 0.12f * s, RadialSegments = 10 },
                    MaterialOverride = Matte(new Color(0.24f, 0.23f, 0.24f)),
                    Position = at + new Vector3(0, hoop * s, 0),
                });
        }
        root.AddChild(new OmniLight3D
        {
            OmniRange = 18f * s, LightEnergy = 1.4f, LightColor = new Color(1f, 0.78f, 0.45f), ShadowEnabled = false,
            Position = new Vector3(0, 5f * s, 0),
        });
        AddChild(root);
        return root;
    }

    /// <summary>
    /// One pavilion of radius 1.5 times <paramref name="z"/>: its walls in strips with two of them drawn aside for a door
    /// on the bearing <paramref name="door"/>, a roof swept up to a point, its valance, its ropes and its pennant.
    /// </summary>
    private static void Pitch(SurfaceTool st, Vector3 at, float z, float door, Color cloth, Color pennant)
    {
        float turn = MathF.Tau / Strips;
        // The roof's rings from the eaves up: how far out and how high, swept in like cloth hung from a pole.
        (float Out, float Up)[] roof = { (1.84f, 1.72f), (1.18f, 2.12f), (0.55f, 2.72f), (0.04f, 3.42f) };
        Vector3 On(float bearing, float r, float y) => at + new Vector3(MathF.Cos(bearing) * r * z, y * z, MathF.Sin(bearing) * r * z);
        for (int n = 0; n < Strips; n++)
        {
            float a = door + (n - 1) * turn, b = a + turn, mid = a + turn / 2; // strips 0 and 1 are the door's
            Color own = n % 2 == 0 ? cloth : FairPale, other = n % 2 == 0 ? FairPale : cloth;
            // The walls go into the ground a way, for where it falls off.
            if (n > 1) Quad(st, On(a, 1.5f, -0.3f), On(b, 1.5f, -0.3f), On(b, 1.5f, 1.8f), On(a, 1.5f, 1.8f), own);
            else
            {
                // Dark inside, and half the curtain drawn to each side and tied.
                Quad(st, On(a, 1.2f, -0.3f), On(b, 1.2f, -0.3f), On(b, 1.2f, 1.8f), On(a, 1.2f, 1.8f), new Color(0.1f, 0.08f, 0.08f));
                float post = n == 0 ? a : b, inner = n == 0 ? b : a;
                Vector3 Hem(float share, float y, float r = 1.5f) => On(post + (inner - post) * share, r, y);
                Quad(st, Hem(0f, 0.8f), Hem(0.24f, 0.8f, 1.56f), Hem(0.96f, 1.8f), Hem(0f, 1.8f), cloth);
                Quad(st, Hem(0f, -0.3f), Hem(0.42f, -0.1f, 1.6f), Hem(0.24f, 0.8f, 1.56f), Hem(0f, 0.8f), cloth, 0f, 0.25f, 0f, 0f);
            }
            for (int r = 0; r + 1 < roof.Length; r++)
                Quad(st, On(a, roof[r].Out, roof[r].Up), On(b, roof[r].Out, roof[r].Up), On(b, roof[r + 1].Out, roof[r + 1].Up), On(a, roof[r + 1].Out, roof[r + 1].Up), own);
            // The valance: a scallop hung from the eaves over each strip, in the other cloth.
            Vector3 l = On(a, 1.85f, 1.73f), m = On(b, 1.85f, 1.73f);
            Quad(st, On(a + 0.12f * turn, 1.88f, 1.52f), On(b - 0.12f * turn, 1.88f, 1.52f), m, l, other, 0.12f, 0.12f, 0f, 0f);
            Tri(st, On(a + 0.12f * turn, 1.88f, 1.52f), On(mid, 1.9f, 1.4f), On(b - 0.12f * turn, 1.88f, 1.52f), other, 0.12f, 0.2f, 0.12f);
            // A rope to a peg from every other seam, none across the door.
            if (n > 2 && n % 2 == 1) Rope(st, On(a, 1.84f, 1.72f), On(a, 2.55f, -0.05f), 0.013f * z);
        }
        // The pennant: long and forked, flying from the pole's top.
        float top = 3.4f * z + 0.6f * z, len = 1.15f * z, deep = 0.42f * z;
        var pole = at + new Vector3(0, top, 0);
        Vector3 last = pole, lastLow = pole - new Vector3(0, deep, 0);
        const int Parts = 5;
        for (int k = 1; k <= Parts; k++)
        {
            float u = k / (float)Parts, before = (k - 1) / (float)Parts;
            var hi = pole + new Vector3(len * u, -0.18f * deep * u, 0);
            var lo = pole + new Vector3(len * u, -deep + 0.18f * deep * u, 0);
            Quad(st, lastLow, lo, hi, last, pennant, before, u, u, before);
            (last, lastLow) = (hi, lo);
        }
        var fork = new Vector3(0.35f * z, 0, 0);
        var middle = (last + lastLow) / 2;
        Tri(st, middle, last + fork, last, pennant, 1f, 1f, 1f);
        Tri(st, lastLow, lastLow + fork, middle, pennant, 1f, 1f, 1f);
    }

    /// <summary>A string of little flags hung between two tops, sagging in the middle.</summary>
    private static void Bunting(SurfaceTool st, Vector3 from, Vector3 to, float s)
    {
        const int Flags = 15;
        var along = (to - from).Normalized();
        Vector3 At(float u) => from.Lerp(to, u) - new Vector3(0, 4f * u * (1f - u) * 2.2f * s, 0);
        for (int k = 0; k < Flags; k++)
        {
            float u = k / (float)Flags, v = (k + 1) / (float)Flags;
            Vector3 a = At(u), b = At(v), mid = (a + b) / 2;
            Rope(st, a, b, 0.03f * s);
            var half = along * 0.34f * s;
            Tri(st, mid - half, mid - new Vector3(0, 0.75f * s, 0), mid + half, k % 4 == 3 ? FairPale : FairCloth[k % 4], 0f, 0.6f, 0f);
        }
    }

    /// <summary>A rope as two thin strips crossed.</summary>
    private static void Rope(SurfaceTool st, Vector3 from, Vector3 to, float thick)
    {
        var way = (to - from).Normalized();
        var a = way.Cross(Vector3.Up).Normalized() * thick;
        var b = way.Cross(a.Normalized()) * thick;
        var hemp = new Color(0.62f, 0.52f, 0.36f);
        Quad(st, from - a, from + a, to + a, to - a, hemp);
        Quad(st, from - b, from + b, to + b, to - b, hemp);
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour, float fa = 0f, float fb = 0f, float fc = 0f, float fd = 0f)
    {
        Tri(st, a, b, c, colour, fa, fb, fc);
        Tri(st, a, c, d, colour, fa, fc, fd);
    }

    /// <summary>A triangle of cloth, its corners as free to move as said (0 to 1).</summary>
    private static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Color colour, float fa = 0f, float fb = 0f, float fc = 0f)
    {
        var n = (c - a).Cross(b - a).Normalized();
        var lit = colour.SrgbToLinear();
        foreach (var (p, free) in new[] { (a, fa), (b, fb), (c, fc) })
        {
            st.SetNormal(n);
            st.SetColor(new Color(lit.R, lit.G, lit.B, free));
            st.AddVertex(p);
        }
    }
}
