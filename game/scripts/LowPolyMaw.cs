using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// The rockmaw in the low-poly look, built in code in stiff pieces that move against each other (see
/// <see cref="MawParts"/>; how: <c>Detail/DetailedUnits.Maws.cs</c>): a grub as long as two men, a blind, fleshy barrel of
/// a body in seven rings, each with a plate of living rock hinged on its back; a collar of stone round a mouth that is
/// all of its head, five jaws that shut to a blunt bud and open like a flower, teeth down their insides, and two rings of
/// grinding teeth turning against each other in the gullet behind; two great digging claws like a mole's, four pairs of
/// stub legs, a tail spike and a few feelers it tastes the air with.
///
/// Every piece is drawn about its own joint, in centimetres: x to its left, y up, z ahead. Colours as the plain model has
/// them (<see cref="UnitModels"/>), its owner's on the second plate.
/// </summary>
public static class LowPolyMaw
{
    // Greyer than they are meant to look: the detail shader makes strong colours richer still.
    private static readonly Color Flesh = new(0.58f, 0.49f, 0.45f), FleshDark = new(0.4f, 0.33f, 0.31f), Belly = new(0.7f, 0.64f, 0.56f);
    private static readonly Color Shell = new(0.41f, 0.4f, 0.385f), ShellDark = new(0.29f, 0.285f, 0.28f), ShellPale = new(0.58f, 0.565f, 0.525f);
    private static readonly Color Under = new(0.2f, 0.17f, 0.16f), Dirt = new(0.35f, 0.27f, 0.2f), Lichen = new(0.42f, 0.43f, 0.33f);
    private static readonly Color Gum = new(0.52f, 0.22f, 0.2f), GumDark = new(0.34f, 0.12f, 0.11f), Gullet = new(0.13f, 0.04f, 0.04f);
    private static readonly Color Tooth = new(0.86f, 0.83f, 0.72f), ToothOld = new(0.66f, 0.6f, 0.48f);
    private static readonly Color Team = new(0.85f, 0, 0, 0), TeamDark = new(0.6f, 0, 0, 0);

    private const float Scale = 0.01f;

    /// <summary>How long one ring of its body is, how many there are, and how wide (half) and how high (half) it is at each end of them.</summary>
    public const int Rings = 7;
    public const float RingLength = 24f;
    private static readonly float[] Wide = { 33f, 38f, 40f, 38f, 34f, 28f, 21f, 13f };
    private static readonly float[] High = { 29f, 32f, 33f, 31f, 28f, 23f, 18f, 11f };

    /// <summary>How many jaws, how far out from the middle of its mouth they are hinged, how long they are, and where on its head that is.</summary>
    public const int Jaws = 5;
    private const float JawOut = 25f, JawLong = 37f, JawAt = 24f;

    private static MawParts? _parts;

    /// <summary>Its pieces, how they hang together and where each one's joint is on the piece that carries it (metres).</summary>
    public static MawParts Parts => _parts ??= Lay();

    private static MawParts Lay()
    {
        var kind = new List<MawBone>();
        var on = new List<int>();
        var side = new List<float>();
        var joint = new List<Vector3>();
        int Add(MawBone k, int above, Vector3 at, float s = 0f)
        {
            kind.Add(k); on.Add(above); joint.Add(at * Scale); side.Add(s);
            return kind.Count - 1;
        }
        for (int i = 0; i < Rings; i++) Add(MawBone.Ring, i - 1, new Vector3(0, 0, i == 0 ? 0 : -RingLength));
        for (int i = 0; i < Rings; i++) Add(MawBone.Plate, i, new Vector3(0, High[i] * 0.93f, 3f));
        int head = Add(MawBone.Head, 0, Vector3.Zero);
        for (int k = 0; k < Jaws; k++)
        {
            float a = Mathf.Pi / 2f + k * Mathf.Tau / Jaws;
            Add(MawBone.Jaw, head, new Vector3(MathF.Cos(a) * JawOut, MathF.Sin(a) * JawOut, JawAt), a);
        }
        Add(MawBone.Teeth, head, new Vector3(0, 0, 15f), 1f);
        Add(MawBone.Teeth, head, new Vector3(0, 0, 6f), -1f);
        for (int s = 1; s >= -1; s -= 2)
        {
            int arm = Add(MawBone.Arm, 0, new Vector3(29f * s, -7f, -10f), s);
            Add(MawBone.Claw, arm, new Vector3(0, 0, ArmLong), s);
        }
        for (int i = 2; i < 6; i++)
            for (int s = 1; s >= -1; s -= 2)
                Add(MawBone.Leg, i, new Vector3((Wide[i] - 5f) * s, -High[i] * 0.45f, -RingLength * 0.5f), s);
        Add(MawBone.Tail, Rings - 1, new Vector3(0, 0, -RingLength));
        foreach (float a in new[] { 0.95f, 2.19f, 0.2f, 2.94f })
            Add(MawBone.Feeler, head, new Vector3(MathF.Cos(a) * 31f, MathF.Sin(a) * 28f, 17f), a);

        var high = new float[Rings + 1];
        var wide = new float[Rings + 1];
        for (int i = 0; i <= Rings; i++) (high[i], wide[i]) = (High[i] * 0.9f * Scale, Wide[i] * Scale);
        return new MawParts
        {
            Kind = kind.ToArray(), Above = on.ToArray(), Joint = joint.ToArray(), Side = side.ToArray(),
            Rings = Rings, Link = RingLength * Scale, High = high, Wide = wide, Head = (JawAt + 26f) * Scale, Tail = 24f * Scale,
            Arm = ArmLong * Scale, Claw = ClawLong * Scale, Leg = LegLong * Scale,
        };
    }

    private const float ArmLong = 24f, ClawLong = 33f, LegLong = 24f;

    /// <summary>Its pieces' meshes in metres, each about its own joint, in the order of <see cref="Parts"/>.</summary>
    public static (ArrayMesh[] Parts, int Triangles) Build()
    {
        var p = Parts;
        var meshes = new ArrayMesh[p.Kind.Length];
        int triangles = 0, ring = 0, plate = 0, leg = 0;
        for (int i = 0; i < meshes.Length; i++)
        {
            var kit = new LowPolyKit((uint)(i * 37 + 11));
            switch (p.Kind[i])
            {
                case MawBone.Ring: Ring(kit, ring++); break;
                case MawBone.Plate: Plate(kit, plate++); break;
                case MawBone.Head: Head(kit); break;
                case MawBone.Jaw: Jaw(kit); break;
                case MawBone.Teeth: Teeth(kit, p.Side[i] > 0f); break;
                case MawBone.Arm: Arm(kit, p.Side[i]); break;
                case MawBone.Claw: Claw(kit, p.Side[i]); break;
                case MawBone.Leg: Leg(kit, 1f - 0.12f * (leg++ / 2)); break;
                case MawBone.Tail: Tail(kit); break;
                case MawBone.Feeler: Feeler(kit); break;
            }
            triangles += kit.Triangles;
            meshes[i] = kit.ToMesh(Scale) ?? new ArrayMesh();
        }
        return (meshes, triangles);
    }

    // ---- its pieces ----------------------------------------------------------------------------------------------

    /// <summary>A ring of its body, from its joint back: fat in the middle, drawn in at both creases, its belly paler and flat underneath.</summary>
    private static void Ring(LowPolyKit k, int i)
    {
        const int Sides = 12;
        float w0 = Wide[i], w1 = Wide[i + 1], h0 = High[i], h1 = High[i + 1];
        // Domed at both ends, one into the next, so that no gap opens between two of them however sharply it bends.
        (float Z, float Fat)[] cuts = { (12f, 0.42f), (5f, 0.8f), (-1f, 0.93f), (-8f, 1.04f), (-17f, 1.03f), (-24f, 0.9f), (-29f, 0.76f), (-36f, 0.4f) };
        var rings = new List<Vector3[]>();
        foreach (var (z, fat) in cuts)
        {
            float t = Math.Clamp(-z / RingLength, 0f, 1f), w = Mathf.Lerp(w0, w1, t) * fat, h = Mathf.Lerp(h0, h1, t) * fat;
            var ring = new Vector3[Sides];
            for (int n = 0; n < Sides; n++)
            {
                float a = (n + 0.5f) / Sides * Mathf.Tau;
                float y = MathF.Sin(a) * h;
                if (y < -0.72f * h) y = -0.72f * h + (y + 0.72f * h) * 0.35f; // it lies on its belly
                ring[n] = new Vector3(MathF.Cos(a) * w * (1f + 0.02f * k.Signed()), y, z);
            }
            rings.Add(ring);
        }
        for (int r = 0; r + 1 < rings.Count; r++)
        {
            var mid = new Vector3(0, 0, (cuts[r].Z + cuts[r + 1].Z) / 2f);
            bool crease = r <= 1 || r >= rings.Count - 3;
            for (int n = 0; n < Sides; n++)
            {
                var (a0, a1, b0, b1) = (rings[r][n], rings[r][(n + 1) % Sides], rings[r + 1][n], rings[r + 1][(n + 1) % Sides]);
                bool belly = (n + 1f) / Sides is > 0.6f and < 0.95f;
                var col = crease ? FleshDark : belly ? Belly : Flesh;
                if (!crease && !belly && k.Rand() < 0.16f) col = col.Lerp(Dirt, 0.45f);
                k.Tri(a0, a1, b1, col, mid);
                k.Tri(a0, b1, b0, col, mid);
            }
        }
        // Warts along its flanks where the plates have rubbed.
        for (int s = -1; s <= 1; s += 2)
            k.Rock(new Vector3(s * (w0 + w1) * 0.49f, (h0 + h1) * 0.1f, -12f + k.Signed() * 3f), new Vector3(3.6f, 4.4f, 5f), FleshDark, 0.2f);
    }

    /// <summary>
    /// A plate of rock from its hinge back over the next: arched over the ring's back down to its flanks, ridged along the
    /// middle, its hind edge broken into teeth and thick enough to see; dark underneath.
    /// </summary>
    private static void Plate(LowPolyKit k, int i)
    {
        const int Across = 8;
        float w = Mathf.Lerp(Wide[i], Wide[i + 1], 0.4f) * 1.1f, h = Mathf.Lerp(High[i], High[i + 1], 0.4f) * 1.08f;
        float hinge = High[i] * 0.93f, longer = RingLength * (i == Rings - 1 ? 1.2f : 1.42f);
        // How far round to either side it comes, and its rows from the hinge back: how far back, and how far off the body.
        const float Round = 1.18f;
        (float Z, float Off, float In)[] rows = { (4f, 0.4f, 0.9f), (-6f, 3.2f, 1f), (-20f, 5.4f, 1.02f), (-longer, 8.6f, 0.98f) };
        var top = new Vector3[rows.Length][];
        var low = new Vector3[rows.Length][];
        for (int r = 0; r < rows.Length; r++)
        {
            var (z, off, wide) = rows[r];
            top[r] = new Vector3[Across + 1];
            low[r] = new Vector3[Across + 1];
            for (int n = 0; n <= Across; n++)
            {
                float u = n / (float)Across * 2f - 1f, a = Mathf.Pi / 2f - u * Round;
                float ridge = MathF.Max(0f, 1f - MathF.Abs(u) * 3.2f), taper = (1f - 0.2f * (r == 3 ? MathF.Abs(u) : 0f));
                float back = r == rows.Length - 1 ? z + (n % 2 == 0 ? -3.5f : 2.5f) - 4.5f * ridge + 9f * u * u : r == 0 ? z - 5f * u * u : z + 3f * u * u;
                float grow = off + ridge * (2.5f + 2.2f * r) + k.Signed() * (r == 0 ? 0f : 0.8f);
                var p = new Vector3(MathF.Cos(a) * (w * wide + off) * taper, MathF.Sin(a) * (h + grow) - hinge, back);
                top[r][n] = p;
                low[r][n] = p + new Vector3(-MathF.Cos(a) * 3.4f, -MathF.Sin(a) * 3.4f, r == rows.Length - 1 ? 1.2f : 0f);
            }
        }
        var core = new Vector3(0, -hinge, -14f);
        for (int r = 0; r + 1 < rows.Length; r++)
            for (int n = 0; n < Across; n++)
            {
                bool spine = n is 3 or 4;
                // Its owner's mark: a stripe painted over the back of the second plate.
                bool mark = i == 1 && r == 1 && n is >= 2 and <= 5;
                var col = mark ? spine ? Team : TeamDark : spine ? Shell.Lerp(ShellPale, 0.35f) : r == rows.Length - 2 ? Shell : ShellDark.Lerp(Shell, 0.55f);
                if (!mark)
                {
                    float luck = k.Rand();
                    if (luck < 0.1f) col = col.Lerp(Lichen, 0.55f);
                    else if (luck < 0.22f) col = col.Lerp(Dirt, 0.5f);
                    else if (luck > 0.85f) col = col.Lerp(ShellPale, 0.3f);
                }
                var c = core with { Z = (rows[r].Z + rows[r + 1].Z) / 2f };
                k.Tri(top[r][n], top[r][n + 1], top[r + 1][n + 1], col, c);
                k.Tri(top[r][n], top[r + 1][n + 1], top[r + 1][n], col, c);
                Inner(k, low[r][n], low[r][n + 1], low[r + 1][n + 1], Under, c);
                Inner(k, low[r][n], low[r + 1][n + 1], low[r + 1][n], Under, c);
            }
        // Its broken hind edge, and its sides.
        int last = rows.Length - 1;
        for (int n = 0; n < Across; n++)
        {
            var c = core with { Z = 0f };
            k.Tri(top[last][n], top[last][n + 1], low[last][n + 1], ShellPale, c);
            k.Tri(top[last][n], low[last][n + 1], low[last][n], ShellPale, c);
        }
        for (int r = 0; r < last; r++)
            foreach (int n in new[] { 0, Across })
            {
                var c = new Vector3(0, top[r][n].Y + 10f, top[r][n].Z);
                k.Tri(top[r][n], top[r + 1][n], low[r + 1][n], ShellPale, c);
                k.Tri(top[r][n], low[r + 1][n], low[r][n], ShellPale, c);
            }
        // Knuckles of rock standing up along its spine and off its shoulders.
        float crown = MathF.Sin(Mathf.Pi / 2f) * h - hinge;
        float big = i is >= 1 and <= 4 ? 1f : 0.72f;
        k.Pillar(new Vector3(k.Signed(), crown + 4f, -17f), 11f * big, 6.5f * big, 0.12f, Shell, new Vector3(0, 0, -7f * big), 5, 0.12f, ShellPale, 2);
        if (i is 0 or 2 or 4)
            for (int s = -1; s <= 1; s += 2)
                k.Pillar(new Vector3(s * w * 0.62f, h * 0.66f - hinge + 3f, -14f + k.Signed() * 3f), 7f * big, 4.6f * big, 0.15f, ShellDark, new Vector3(s * 3f, 0, -4f), 5, 0.15f, Shell, 2);
    }

    /// <summary>A face seen from the side <paramref name="axis"/> is on.</summary>
    private static void Inner(LowPolyKit k, Vector3 a, Vector3 b, Vector3 c, Color colour, Vector3 axis, Surface surface = Surface.Plain) =>
        k.Tri(a, b, c, colour, (a + b + c) * (2f / 3f) - axis, surface);

    /// <summary>Its head from the neck forward: a short thick collar with a crown of stone knobs behind its lips, and the gullet going down inside.</summary>
    private static void Head(LowPolyKit k)
    {
        const int Sides = 15;
        float w = Wide[0], h = High[0];
        (float Z, float Rx, float Ry, Color Col)[] cuts =
        {
            (-6f, w * 0.8f, h * 0.8f, FleshDark), (1f, w * 0.98f, h * 0.98f, Flesh), (9f, w * 1.03f, h * 1.05f, Flesh),
            (17f, w * 0.97f, h * 1.02f, FleshDark), (24f, 28.5f, 28f, FleshDark), (27f, 25f, 25f, FleshDark),
        };
        var rings = new List<Vector3[]>();
        for (int r = 0; r < cuts.Length; r++) rings.Add(k.Ring(new Vector3(0, 0, cuts[r].Z), Vector3.Back, cuts[r].Rx, cuts[r].Ry, Sides, 0.5f, r is 2 or 3 ? 0.03f : 0f));
        k.Loft(rings, r => cuts[r + 1].Col, false, false);
        // Down its throat.
        (float Z, float R, Color Col)[] throat = { (27f, 25f, Gum), (17f, 22f, GumDark), (6f, 17f, GumDark), (-6f, 11f, Gullet), (-12f, 5f, Gullet) };
        for (int r = 0; r + 1 < throat.Length; r++)
        {
            var a = k.Ring(new Vector3(0, 0, throat[r].Z), Vector3.Back, throat[r].R, throat[r].R, Sides, 0.5f);
            var b = k.Ring(new Vector3(0, 0, throat[r + 1].Z), Vector3.Back, throat[r + 1].R, throat[r + 1].R, Sides, 0.5f);
            for (int n = 0; n < Sides; n++)
            {
                int m = (n + 1) % Sides;
                var axis = new Vector3(0, 0, throat[r].Z + 8f);
                var col = n % 3 == 0 ? throat[r + 1].Col.Lerp(Gullet, 0.4f) : throat[r + 1].Col;
                Inner(k, a[n], a[m], b[m], col, axis);
                Inner(k, a[n], b[m], b[n], col, axis);
            }
        }
        // The collar of stone, biggest over the top: it breaks the ground with it.
        for (int n = 0; n < 9; n++)
        {
            float a = Mathf.Lerp(-0.35f, Mathf.Pi + 0.35f, n / 8f), up = MathF.Max(0f, MathF.Sin(a));
            var foot = new Vector3(MathF.Cos(a) * w * 0.9f, MathF.Sin(a) * h * 0.94f, 9f);
            var outward = new Vector3(MathF.Cos(a), MathF.Sin(a), 0f);
            Knob(k, foot, outward, 13f + 9f * up, 8.5f + 2f * up, n % 2 == 0 ? Shell : ShellDark, ShellPale, new Vector3(0, 0, -(7f + 9f * up)));
        }
    }

    /// <summary>A knob of rock standing out from <paramref name="foot"/> along <paramref name="outward"/>, swept by <paramref name="lean"/> to a chipped tip.</summary>
    private static void Knob(LowPolyKit k, Vector3 foot, Vector3 outward, float height, float r, Color colour, Color tip, Vector3 lean)
    {
        var rings = new List<Vector3[]>
        {
            k.Ring(foot - outward * 2f, outward, r, r * 0.8f, 5, k.Rand(), 0.1f),
            k.Ring(foot + outward * height * 0.5f + lean * 0.35f, outward, r * 0.78f, r * 0.62f, 5, k.Rand(), 0.12f),
            k.Ring(foot + outward * height + lean, outward + lean * 0.05f, r * 0.24f, r * 0.2f, 5, k.Rand(), 0.1f),
        };
        k.Loft(rings, i => i == 0 ? colour : colour.Lerp(tip, 0.45f), false, true, null, tip);
    }

    /// <summary>
    /// One of its jaws from its hinge on the lip, along z when it stands straight out, y away from the middle of the mouth:
    /// a tapering blade, shell on the outside and hooked at its tip, red gum inside with a row of teeth down either edge.
    /// </summary>
    private static void Jaw(LowPolyKit k)
    {
        (float Z, float Half, float Bulge)[] cuts = { (-2f, 17f, 2f), (9f, 16.5f, 6.5f), (21f, 11.5f, 8f), (31f, 5.5f, 5f) };
        var tip = new Vector3(0, -3.5f, JawLong + 3f);
        var outer = new List<Vector3[]>();
        var inner = new List<Vector3[]>();
        foreach (var (z, half, bulge) in cuts)
        {
            outer.Add(new[] { new Vector3(-half, -1.5f, z), new Vector3(-half * 0.5f, bulge * 0.72f, z), new Vector3(0, bulge + 1f, z), new Vector3(half * 0.5f, bulge * 0.72f, z), new Vector3(half, -1.5f, z) });
            inner.Add(new[] { new Vector3(-half * 0.94f, -3.4f, z), new Vector3(-half * 0.45f, bulge * 0.72f - 5.5f, z), new Vector3(0, bulge - 5f, z), new Vector3(half * 0.45f, bulge * 0.72f - 5.5f, z), new Vector3(half * 0.94f, -3.4f, z) });
        }
        var below = new Vector3(0, -40f, 14f);
        var above = new Vector3(0, 60f, 14f);
        for (int r = 0; r + 1 < cuts.Length; r++)
            for (int n = 0; n < 4; n++)
            {
                bool ridge = n is 1 or 2;
                var col = r == 0 ? ridge ? Flesh : FleshDark : ridge ? Shell : ShellDark;
                if (r > 0 && k.Rand() < 0.2f) col = col.Lerp(ShellPale, 0.3f);
                k.Tri(outer[r][n], outer[r][n + 1], outer[r + 1][n + 1], col, below);
                k.Tri(outer[r][n], outer[r + 1][n + 1], outer[r + 1][n], col, below);
                var red = ridge ? GumDark : Gum;
                k.Tri(inner[r][n], inner[r][n + 1], inner[r + 1][n + 1], red, above);
                k.Tri(inner[r][n], inner[r + 1][n + 1], inner[r + 1][n], red, above);
            }
        for (int n = 0; n < 4; n++)
        {
            k.Tri(outer[^1][n], outer[^1][n + 1], tip, ShellPale, below with { Z = 30f });
            k.Tri(inner[^1][n], inner[^1][n + 1], tip, Gum, above with { Z = 30f });
        }
        // Its edges.
        for (int r = 0; r + 1 < cuts.Length; r++)
            foreach (int n in new[] { 0, 4 })
            {
                var mid = new Vector3(0, outer[r][n].Y, outer[r][n].Z);
                k.Tri(outer[r][n], outer[r + 1][n], inner[r + 1][n], ShellPale, mid);
                k.Tri(outer[r][n], inner[r + 1][n], inner[r][n], ShellPale, mid);
            }
        // Teeth: a row down either edge, long ones and short, hooked back into the mouth, and three down the middle.
        for (int s = -1; s <= 1; s += 2)
            for (int t = 0; t < 5; t++)
            {
                float z = 5f + t * 6.4f, half = Mathf.Lerp(16.5f, 4.5f, Math.Clamp((z - 7f) / 25f, 0f, 1f)) * 0.86f, size = t % 2 == 0 ? 9.5f : 6.5f;
                k.Stick(new Vector3(s * half, -2.5f, z), new Vector3(s * (half - 3f), -3f - size, z - 3.5f), 2.1f, 0f, t % 2 == 0 ? Tooth : ToothOld, 4);
            }
        for (int t = 0; t < 3; t++)
            k.Stick(new Vector3(0, 0.5f, 9f + t * 8f), new Vector3(0, -6.5f, 5.5f + t * 8f), 1.9f, 0f, ToothOld, 4);
        k.Stick(tip - new Vector3(0, 0.5f, 5f), tip + new Vector3(0, -8f, 1.5f), 2.6f, 0f, Tooth, 4);
    }

    /// <summary>A ring of grinding teeth in its gullet, turning about z, the outer ring's bigger and leaning forward.</summary>
    private static void Teeth(LowPolyKit k, bool outer)
    {
        int n = outer ? 11 : 8;
        float r = outer ? 21f : 16.5f, long_ = outer ? 11f : 9f;
        var a = k.Ring(new Vector3(0, 0, -2.5f), Vector3.Back, r, r, n * 2, 0f);
        var b = k.Ring(new Vector3(0, 0, 2.5f), Vector3.Back, r - 1f, r - 1f, n * 2, 0f);
        for (int i = 0; i < a.Length; i++)
        {
            int m = (i + 1) % a.Length;
            Inner(k, a[i], a[m], b[m], i % 2 == 0 ? Gum : GumDark, Vector3.Back * 6f);
            Inner(k, a[i], b[m], b[i], i % 2 == 0 ? Gum : GumDark, Vector3.Back * 6f);
        }
        for (int i = 0; i < n; i++)
        {
            float t = i * Mathf.Tau / n;
            var o = new Vector3(MathF.Cos(t), MathF.Sin(t), 0f);
            var along = new Vector3(-o.Y, o.X, 0f);
            k.Stick(o * (r - 0.5f), o * (r - long_) + new Vector3(0, 0, outer ? 6f : 3f) + along * 3f, 2.5f, 0f, i % 3 == 0 ? ToothOld : Tooth, 4);
        }
    }

    /// <summary>The upper arm of a digging claw, from the shoulder out along z.</summary>
    private static void Arm(LowPolyKit k, float s)
    {
        k.Loft(new[]
        {
            k.Ring(new Vector3(0, 0, -5f), Vector3.Back, 8f, 9f, 7, 0f, 0.05f), k.Ring(new Vector3(0, 0.5f, 6f), Vector3.Back, 11f, 11.5f, 7, 0f, 0.06f),
            k.Ring(new Vector3(0, 0, 17f), Vector3.Back, 9f, 9.5f, 7, 0f, 0.05f), k.Ring(new Vector3(0, 0, ArmLong + 4f), Vector3.Back, 6.5f, 7f, 7, 0f),
        }, r => r == 1 ? Flesh : FleshDark, true, true);
        // A cap of shell over its shoulder.
        Knob(k, new Vector3(0, 7f, 7f), Vector3.Up, 7f, 9.5f, Shell, ShellPale, new Vector3(0, 0, -4f));
    }

    /// <summary>The claw on it, from the elbow along z: a broad shovel of a hand, plated on its back, with three great talons and a spur.</summary>
    private static void Claw(LowPolyKit k, float s)
    {
        k.Loft(new[]
        {
            k.Ring(new Vector3(0, 0, -4f), Vector3.Back, 6.5f, 6.5f, 7, 0f), k.Ring(new Vector3(0, 0, 5f), Vector3.Back, 9f, 7.5f, 7, 0f, 0.05f),
            k.Ring(new Vector3(0, -0.5f, 14f), Vector3.Back, 12.5f, 6.5f, 7, 0f, 0.05f), k.Ring(new Vector3(0, -1.5f, 20f), Vector3.Back, 11f, 4f, 7, 0f),
        }, r => r == 2 ? FleshDark : Flesh, true, true);
        // The plate on the back of it.
        var back = new[] { new Vector3(-7f, 7f, 1f), new Vector3(7f, 7f, 1f), new Vector3(12f, 6f, 13f), new Vector3(8f, 5f, 20f), new Vector3(-8f, 5f, 20f), new Vector3(-12f, 6f, 13f) };
        var peak = new Vector3(0, 12.5f, 9f);
        for (int n = 0; n < back.Length; n++)
        {
            var (a, b) = (back[n], back[(n + 1) % back.Length]);
            k.Tri(a, b, peak, n % 2 == 0 ? Shell : ShellDark, new Vector3(0, 0, 10f));
            k.Tri(a, b, (a + b) / 2f - new Vector3(0, 4f, 0), ShellPale, new Vector3(0, 0, 10f));
        }
        // Talons, the middle one longest, curving down.
        foreach (var (x, long_, yaw) in new[] { (-8.5f, 14f, -0.28f), (0f, 19f, 0f), (8.5f, 14f, 0.28f) })
        {
            var foot = new Vector3(x, -0.5f, 17f);
            var dir = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            var knuckle = foot + dir * long_ * 0.6f + new Vector3(0, 1.5f, 0);
            k.Loft(new[] { k.Ring(foot, dir, 3.9f, 3.4f, 5, 0.25f), k.Ring(knuckle, dir + Vector3.Down * 0.35f, 2.9f, 2.5f, 5, 0.25f), new[] { foot + dir * long_ + new Vector3(0, -5f, 0) } },
                r => r == 0 ? ToothOld : Tooth, true, false);
        }
        k.Stick(new Vector3(-s * 9f, -1f, 8f), new Vector3(-s * 17f, -4f, 14f), 2.6f, 0f, ToothOld, 4);
    }

    /// <summary>One of its stub legs, from the flank out along z: a fat cone of flesh ending in a hook.</summary>
    private static void Leg(LowPolyKit k, float size)
    {
        k.Loft(new[]
        {
            k.Ring(new Vector3(0, 0, -4f), Vector3.Back, 7.5f * size, 7.5f * size, 6, 0f, 0.05f), k.Ring(new Vector3(0, 0, 6f), Vector3.Back, 7f * size, 7f * size, 6, 0f, 0.06f),
            k.Ring(new Vector3(0, 0, 14f), Vector3.Back, 4.4f * size, 4.4f * size, 6, 0f),
        }, r => r == 0 ? FleshDark : Flesh, true, true);
        k.Loft(new[] { k.Ring(new Vector3(0, 0, 12f), Vector3.Back, 3.6f * size, 3.6f * size, 5, 0f), k.Ring(new Vector3(0, 1f, 18f), Vector3.Back, 2.3f * size, 2.3f * size, 5, 0f), new[] { new Vector3(0, -2f, LegLong) } },
            _ => ToothOld, true, false);
    }

    /// <summary>The end of its tail, from the last ring back along -z: a last crease of flesh and a spike of rock turned up at the tip, with a barb either side.</summary>
    private static void Tail(LowPolyKit k)
    {
        k.Loft(new[]
        {
            k.Ring(new Vector3(0, 0, 5f), Vector3.Forward, 11f, 9f, 8, 0f), k.Ring(new Vector3(0, 0, -5f), Vector3.Forward, 11.5f, 9.5f, 8, 0f, 0.04f), k.Ring(new Vector3(0, 1f, -12f), Vector3.Forward, 7f, 6f, 8, 0f),
        }, r => r == 0 ? FleshDark : Flesh, true, true);
        k.Loft(new[]
        {
            k.Ring(new Vector3(0, 2f, -7f), Vector3.Forward, 8.5f, 7f, 6, 0.5f, 0.08f), k.Ring(new Vector3(0, 4.5f, -17f), new Vector3(0, 0.3f, -1f), 5.4f, 4.6f, 6, 0.5f, 0.08f), new[] { new Vector3(0, 13f, -31f) },
        }, r => r == 0 ? Shell : ShellPale, true, false);
        for (int s = -1; s <= 1; s += 2) k.Stick(new Vector3(s * 5f, 3f, -11f), new Vector3(s * 13f, 6f, -20f), 3f, 0f, ShellDark, 4);
    }

    /// <summary>A feeler from the lip, along z: thin, jointed, a knob at its end.</summary>
    private static void Feeler(LowPolyKit k)
    {
        k.Path(new[] { Vector3.Zero, new Vector3(0, 3f, 9f), new Vector3(0, 4f, 18f), new Vector3(0, 2f, 26f) }, 1.9f, 0.9f, FleshDark, 4);
        k.Blob(new Vector3(0, 2f, 27f), new Vector3(1.8f, 1.8f, 2.2f), Gum, sides: 5);
    }
}
