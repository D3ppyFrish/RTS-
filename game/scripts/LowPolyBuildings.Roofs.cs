using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// How roofs are covered (issue #481): thatch in thick rows and tiles in courses, each row running on unbroken
/// across the whole roof rather than every facet its own shade, a peak along the top of a roof an odd number of
/// blocks across (the rules' top course is one flat block wide), and a ridge cap along the top.
/// </summary>
public static partial class LowPolyBuildings
{
    /// <summary>
    /// How much steeper a styled building's roof is drawn than the rules' stepped roof (45 degrees): the roof
    /// stands that much taller over the walls, a cottage's steep thatch rather than a squat hat. Only a look:
    /// nothing stands on a roof.
    /// </summary>
    private const float Pitch = 1.6f;

    /// <summary>A point of a roof drawn steeper (see <see cref="Pitch"/>) over the top of the walls at <paramref name="roofBase"/> (NaN: as it is).</summary>
    private static Vector3 Steep(Vector3 p, float roofBase) =>
        float.IsNaN(roofBase) || p.Y <= roofBase ? p : new Vector3(p.X, roofBase + (p.Y - roofBase) * Pitch, p.Z);

    /// <summary>How high a point <paramref name="y"/> blocks up a roof over walls <paramref name="walls"/> high is drawn.</summary>
    public static float DrawnRoof(float y, float walls, bool styled) => styled && y > walls ? walls + (y - walls) * Pitch : y;

    /// <summary>How tall a row of thatch or a course of tiles is (blocks of height).</summary>
    private static float RowHeight(BlockType roof) => roof == BlockType.Thatch ? 0.5f : 0.25f;

    /// <summary>A facet of roof cut into its rows, each row its own shade, the shades running on block to block.</summary>
    private static void RoofRows(ref Chunk c, Vector3 a, Vector3 b, Vector3 d, BlockType roof, RoofPalette palette)
    {
        float step = RowHeight(roof);
        float lo = Mathf.Min(a.Y, Mathf.Min(b.Y, d.Y)), hi = Mathf.Max(a.Y, Mathf.Max(b.Y, d.Y));
        int first = Mathf.FloorToInt(lo / step + 0.001f), last = Mathf.CeilToInt(hi / step - 0.001f) - 1;
        if (last < first) last = first;
        Span<Vector3> poly = stackalloc Vector3[8];
        Span<Vector3> tmp = stackalloc Vector3[8];
        for (int row = first; row <= last; row++)
        {
            int n = 3;
            poly[0] = a; poly[1] = b; poly[2] = d;
            if (last > first)
            {
                n = Clip(poly, n, tmp, row * step, true);
                n = Clip(tmp, n, poly, (row + 1) * step, false);
            }
            if (n < 3) continue;
            int wrow = c.Wy * 8 + row;
            uint h = LowPolyMesher.Hash(wrow, 7, (int)roof);
            var col = RoofColour(roof, h, palette).Lerp(RoofColour(roof, 0, palette), 0.55f);
            float shade = roof == BlockType.Thatch
                ? 0.95f + ((h >> 8) & 0xFF) / 255f * 0.08f
                : ((wrow & 1) == 0 ? 1f : 0.9f) + ((h >> 8) & 0xFF) / 255f * 0.03f;
            col = new Color(col.R * shade, col.G * shade, col.B * shade, LowPolyMesher.SmoothMark);
            for (int i = 1; i + 1 < n; i++) Tri(c.Out, poly[0], poly[i], poly[i + 1], Vector3.Up, col);
        }
    }

    /// <summary>Clips a polygon to above (or below) the level <paramref name="level"/>; returns the new count.</summary>
    private static int Clip(Span<Vector3> src, int n, Span<Vector3> dst, float level, bool keepAbove)
    {
        int m = 0;
        for (int i = 0; i < n; i++)
        {
            var p = src[i];
            var q = src[(i + 1) % n];
            bool pin = keepAbove ? p.Y >= level : p.Y <= level;
            bool qin = keepAbove ? q.Y >= level : q.Y <= level;
            if (pin && m < dst.Length) dst[m++] = p;
            if (pin != qin && m < dst.Length)
            {
                float t = (level - p.Y) / (q.Y - p.Y);
                dst[m++] = p.Lerp(q, t);
            }
        }
        return m;
    }

    /// <summary>
    /// The top course of a roof that is all low corners: a ridge half a block up along the way the course runs
    /// (hipped, or out to a gable, at its ends), or a point if it runs neither way.
    /// </summary>
    private static void Summit(ref Chunk c, bool g, in BuildingStyles.Entry style, int x, int y, int z,
        scoped Span<Vector3> top, scoped Span<Vector3> atWall, BlockType self, uint seed, RoofPalette palette, float roofBase)
    {
        float peakY = Steep(new Vector3(0, y + 0.5f, 0), roofBase).Y;
        bool runsX = RoofOn(ref c, g, x + 1, y, z) || RoofOn(ref c, g, x - 1, y, z);
        bool runsZ = RoofOn(ref c, g, x, y, z + 1) || RoofOn(ref c, g, x, y, z - 1);
        if (!runsX && !runsZ)
        {
            var apex = new Vector3(x + 0.5f, peakY, z + 0.5f);
            RoofTri(ref c, top[0], top[1], apex, self, seed, palette);
            RoofTri(ref c, top[1], top[3], apex, self, seed >> 4, palette);
            RoofTri(ref c, top[3], top[2], apex, self, seed >> 8, palette);
            RoofTri(ref c, top[2], top[0], apex, self, seed >> 12, palette);
            return;
        }
        bool alongX = runsX;
        // The corners at the low end and high end of the run, and the two slopes.
        int l0 = 0, l1 = alongX ? 2 : 1, h0 = alongX ? 1 : 2, h1 = 3;
        int dLo = alongX ? 1 : 5, dHi = alongX ? 0 : 4;
        var axis = alongX ? new Vector3(1, 0, 0) : new Vector3(0, 0, 1);
        bool contLo = alongX ? RoofOn(ref c, g, x - 1, y, z) : RoofOn(ref c, g, x, y, z - 1);
        bool contHi = alongX ? RoofOn(ref c, g, x + 1, y, z) : RoofOn(ref c, g, x, y, z + 1);
        bool gableLo = !contLo && g && GableEnd(ref c, style, x, z, dLo);
        bool gableHi = !contHi && g && GableEnd(ref c, style, x, z, dHi);
        var r0 = (top[l0] + top[l1]) / 2f;
        var r1 = (top[h0] + top[h1]) / 2f;
        r0.Y = r1.Y = peakY;
        if (!contLo && !gableLo) r0 += axis * 0.5f;
        if (!contHi && !gableHi) r1 -= axis * 0.5f;
        // The two slopes.
        RoofTri(ref c, top[l0], top[h0], r1, self, seed, palette);
        RoofTri(ref c, top[l0], r1, r0, self, seed >> 4, palette);
        RoofTri(ref c, top[l1], top[h1], r1, self, seed >> 8, palette);
        RoofTri(ref c, top[l1], r1, r0, self, seed >> 12, palette);
        // The ends.
        if (!contLo) SummitEnd(ref c, style, gableLo, dLo, top[l0], top[l1], atWall[l0], atWall[l1], r0, peakY, self, seed, palette);
        if (!contHi) SummitEnd(ref c, style, gableHi, dHi, top[h0], top[h1], atWall[h0], atWall[h1], r1, peakY, self, seed >> 3, palette);
        RidgeBar(ref c, r0, r1, self, palette);
    }

    private static void SummitEnd(ref Chunk c, in BuildingStyles.Entry style, bool gable, int d, Vector3 t0, Vector3 t1,
        Vector3 w0, Vector3 w1, Vector3 ridge, float peakY, BlockType self, uint seed, RoofPalette palette)
    {
        if (!gable)
        {
            RoofTri(ref c, t0, t1, ridge, self, seed, palette);
            return;
        }
        var out3 = new Vector3(DX(d), 0, DZ(d));
        var apex = (w0 + w1) / 2f;
        apex.Y = peakY;
        var shades = ShadesOf(style.Style.Finish);
        Tri(c.Out, w0, w1, apex, out3, Shaded(shades[(int)(seed % 3)], seed >> 3, 0.04f));
        var under = Shaded(Soffit(self), seed, 0.05f);
        Quad(c.Out, w0, apex, ridge, t0, out3 + Vector3.Down, under);
        Quad(c.Out, w1, apex, ridge, t1, out3 + Vector3.Down, under);
        Fascia(ref c, t0, ridge, out3, self, seed);
        Fascia(ref c, t1, ridge, out3, self, seed);
    }

    /// <summary>The edge of a roof from <paramref name="a"/> to <paramref name="b"/> given thickness: a board facing out, so the roof is not paper thin.</summary>
    private static void Fascia(ref Chunk c, Vector3 a, Vector3 b, Vector3 out3, BlockType roof, uint seed)
    {
        float t = roof == BlockType.Thatch ? 0.16f : 0.09f;
        var col = roof == BlockType.Thatch ? Shaded(Soffit(roof) * 1.1f, seed >> 2, 0.04f) : Shaded(TimberDark, seed >> 2, 0.05f);
        Quad(c.Out, a, b, b + Vector3.Down * t, a + Vector3.Down * t, out3, col);
    }

    /// <summary>Ridge caps along the top edges of a top course where the roof meets itself from both sides.</summary>
    private static void RidgeCaps(ref Chunk c, bool g, int x, int y, int z, scoped Span<bool> high, scoped Span<Vector3> top,
        BlockType self, RoofPalette palette)
    {
        // +x edge (corners 1 and 3) and +z edge (corners 2 and 3), so each is drawn once.
        if (high[1] && high[3] && RoofSolid(ref c, g, x + 1, y, z) && !RoofSolid(ref c, g, x + 1, y + 1, z)
            && !high[0] && !high[2])
            RidgeBar(ref c, top[1], top[3], self, palette);
        if (high[2] && high[3] && RoofSolid(ref c, g, x, y, z + 1) && !RoofSolid(ref c, g, x, y + 1, z + 1)
            && !high[0] && !high[1])
            RidgeBar(ref c, top[2], top[3], self, palette);
    }

    /// <summary>A ridge cap from <paramref name="a"/> to <paramref name="b"/>: a low ridge of tiles or a thick roll of thatch.</summary>
    private static void RidgeBar(ref Chunk c, Vector3 a, Vector3 b, BlockType roof, RoofPalette palette)
    {
        var along = b - a;
        if (along.LengthSquared() < 1e-4f) return;
        var side = along.Cross(Vector3.Up).Normalized();
        bool thatch = roof == BlockType.Thatch;
        float w = thatch ? 0.16f : 0.1f, up = thatch ? 0.1f : 0.07f;
        var ua = a + Vector3.Up * up;
        var ub = b + Vector3.Up * up;
        var sa0 = a + side * w - Vector3.Up * 0.03f;
        var sb0 = b + side * w - Vector3.Up * 0.03f;
        var sa1 = a - side * w - Vector3.Up * 0.03f;
        var sb1 = b - side * w - Vector3.Up * 0.03f;
        var col = RoofColour(roof, 0, palette) * (thatch ? 0.78f : 0.72f);
        col.A = LowPolyMesher.SmoothMark;
        Quad(c.Out, sa0, sb0, ub, ua, side + Vector3.Up, col);
        Quad(c.Out, sa1, sb1, ub, ua, -side + Vector3.Up, col * 0.92f);
        var dir = along.Normalized();
        Tri(c.Out, sa0, sa1, ua, -dir, col * 0.85f);
        Tri(c.Out, sb0, sb1, ub, dir, col * 0.85f);
    }
}
