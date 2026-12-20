using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// Each building's own look (see <see cref="BuildingStyles"/>), for the chunks of the world (not building ghosts or
/// falling pieces, which stay plain):
///
/// <list type="bullet">
/// <item>Gable roofs: the rules lay a stepped roof that steps in from all four sides. A gable-roofed building's roof
/// is drawn running on the whole length of the building instead, the courses filled out to the gable ends with
/// blocks that are not there (they are drawn only: nothing stands on them, nothing hits them), and each end is an
/// upright gable in the wall's finish under the roof's overhang.</item>
/// <item>Wall finishes: half-timbering (whitewashed plaster in a dark frame of posts, rails and braces), log walls,
/// weathered silver-grey boards, boards stained near black, or the plain boards.</item>
/// <item>Roof colours: mossy thatch, slate, copper gone green, ochre or black tiles.</item>
/// </list>
/// </summary>
public static partial class LowPolyBuildings
{
    /// <summary>How far a gable roof reaches out past the gable end (blocks).</summary>
    private const float GableOut = 0.24f;

    /// <summary>Whether chunk (cx, cy, cz) has anything drawn here: blocks of its own, or a gable roof's filling.</summary>
    public static bool HasStyled(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz) =>
        Has(padded) || BuildingStyles.GableIn(cx, cy, cz);

    /// <summary>The building over chunk-local column (x, z), if the chunk is drawn styled and it has a look of its own.</summary>
    private static bool StyleAt(ref Chunk c, int x, int z, out BuildingStyles.Entry e)
    {
        e = default;
        return c.Styled && BuildingStyles.At(c.Wx + x, c.Wz + z, out e);
    }

    /// <summary>Where world column (wx, wz) lies in <paramref name="e"/>: along its ridge, across it, and the two lengths.</summary>
    private static void Local(in BuildingStyles.Entry e, int wx, int wz, out int along, out int across, out int length, out int width)
    {
        if (e.AlongX) { along = wx - e.X; across = wz - e.Z; length = e.W; width = e.D; }
        else { along = wz - e.Z; across = wx - e.X; length = e.D; width = e.W; }
    }

    /// <summary>
    /// Whether air block (x, y, z) is a gable roof's filling: in a course of a gable-roofed building's roof, out past
    /// the course the rules laid toward a gable end, on the roof under it.
    /// </summary>
    private static bool Filled(ref Chunk c, int x, int y, int z, out BlockType roof)
    {
        roof = BlockType.Air;
        if (!c.Styled || c.At(x, y, z) != BlockType.Air) return false;
        if (!BuildingStyles.At(c.Wx + x, c.Wz + z, out var e) || !e.Style.Gable) return false;
        int k = c.Wy + y - (e.Y + e.H);
        if (k < 1 || k >= e.Layers) return false;
        Local(e, c.Wx + x, c.Wz + z, out int along, out int across, out int length, out int width);
        if (across < k || across > width - 1 - k) return false;
        if (along >= k && along <= length - 1 - k) return false;
        roof = e.Roof;
        // On the course under it, as far as the chunk's copy reaches.
        if (y - 1 < -1) return true;
        var below = c.At(x, y - 1, z);
        if (IsRoof(below)) return true;
        return below == BlockType.Air && Filled(ref c, x, y - 1, z, out _);
    }

    /// <summary>Solid, or a gable's filling.</summary>
    private static bool RoofSolid(ref Chunk c, bool gable, int x, int y, int z) =>
        c.Solid(x, y, z) || (gable && Filled(ref c, x, y, z, out _));

    /// <summary>
    /// As <see cref="RoofSolid"/>, and also just past a gable end, along the ridge, beside a course of its roof: the
    /// roof runs on level out to the end, so its ridge is not hipped there.
    /// </summary>
    private static bool RoofOn(ref Chunk c, bool gable, int x, int y, int z)
    {
        if (RoofSolid(ref c, gable, x, y, z)) return true;
        if (!gable) return false;
        foreach (int d in Sides)
        {
            int ix = x - DX(d), iz = z - DZ(d); // the block inward, back toward the building
            if (!BuildingStyles.At(c.Wx + ix, c.Wz + iz, out var e) || !e.Style.Gable) continue;
            if (BuildingStyles.At(c.Wx + x, c.Wz + z, out var here) && here == e) continue;
            if ((d < 2) != e.AlongX) continue;
            int k = c.Wy + y - (e.Y + e.H);
            if (k < 0 || k >= e.Layers) continue;
            Local(e, c.Wx + ix, c.Wz + iz, out int along, out int across, out int length, out int width);
            if (across < k || across > width - 1 - k) continue;
            bool positive = d is 0 or 4;
            if (along != (positive ? length - 1 : 0)) continue;
            if (RoofSolid(ref c, true, ix, y, iz)) return true;
        }
        return false;
    }

    /// <summary>Whether side <paramref name="d"/> of roof block (x, y, z) is a gable end of the building <paramref name="e"/>.</summary>
    private static bool GableEnd(ref Chunk c, in BuildingStyles.Entry e, int x, int z, int d)
    {
        if ((d < 2) != e.AlongX) return false;
        Local(e, c.Wx + x, c.Wz + z, out int along, out _, out int length, out _);
        return d is 0 or 4 ? along == length - 1 : along == 0;
    }

    // --- Colours ---------------------------------------------------------------------------------------------

    private static readonly Color[] Plasters = { new(0.88f, 0.84f, 0.74f), new(0.85f, 0.8f, 0.7f), new(0.9f, 0.87f, 0.78f) };

    /// <summary>The shades of a wall finish's boards (or plaster, or logs).</summary>
    private static Color[] ShadesOf(WallFinish f) => f switch
    {
        WallFinish.Plaster => Plasters,
        WallFinish.Logs => BuildingStyles.LogShades,
        WallFinish.Weathered => BuildingStyles.WeatheredShades,
        WallFinish.Stained => BuildingStyles.StainedShades,
        _ => Boards,
    };

    private static Color RoofColour(BlockType roof, uint hash, RoofPalette palette)
    {
        int pick = (int)(hash % 5);
        Color Of(Color a, Color b, Color c) => pick switch { 0 or 1 => a, 2 or 3 => b, _ => c };
        return palette switch
        {
            RoofPalette.MossyThatch when roof == BlockType.Thatch =>
                Of(new Color(0.55f, 0.5f, 0.3f), new Color(0.47f, 0.46f, 0.27f), new Color(0.42f, 0.48f, 0.26f)),
            RoofPalette.MossyThatch => Of(new Color(0.46f, 0.3f, 0.22f), new Color(0.4f, 0.36f, 0.24f), new Color(0.38f, 0.42f, 0.26f)),
            RoofPalette.Slate => Of(new Color(0.33f, 0.36f, 0.42f), new Color(0.28f, 0.31f, 0.37f), new Color(0.38f, 0.41f, 0.46f)),
            RoofPalette.Copper => Of(new Color(0.34f, 0.58f, 0.5f), new Color(0.3f, 0.52f, 0.45f), new Color(0.4f, 0.63f, 0.54f)),
            RoofPalette.Ochre => Of(new Color(0.76f, 0.56f, 0.3f), new Color(0.7f, 0.5f, 0.26f), new Color(0.8f, 0.62f, 0.35f)),
            RoofPalette.Black => Of(new Color(0.16f, 0.16f, 0.2f), new Color(0.13f, 0.13f, 0.17f), new Color(0.2f, 0.19f, 0.24f)),
            _ => RoofColour(roof, hash),
        };
    }

    private static readonly Color[] Shutters =
    {
        new(0.27f, 0.4f, 0.34f), new(0.52f, 0.2f, 0.16f), new(0.23f, 0.33f, 0.48f), new(0.6f, 0.46f, 0.18f), new(0.3f, 0.26f, 0.2f),
    };

    /// <summary>A building's shutters: each building's own colour, from a few that go with its finish.</summary>
    private static Color ShutterOf(WallFinish finish, in BuildingStyles.Entry e)
    {
        if (finish == WallFinish.Boards && e.W == 0) return ShutterColour;
        uint h = LowPolyMesher.Hash(e.X, e.Z, e.Y);
        return finish switch
        {
            WallFinish.Plaster => Shutters[1 + (int)(h % 3)],
            WallFinish.Logs => Shutters[(h & 1) == 0 ? 0 : 4],
            WallFinish.Weathered => Shutters[2],
            WallFinish.Stained => Shutters[3],
            _ => Shutters[(int)(h % 3)],
        };
    }

    // --- Gable ends --------------------------------------------------------------------------------------------

    /// <summary>
    /// The upright gable at side <paramref name="d"/> of a roof block, in the wall's finish, up to the roof's corners
    /// (<paramref name="t1"/>, <paramref name="t2"/>, at the wall), and the underside of the roof reaching out past it
    /// to <paramref name="o1"/>, <paramref name="o2"/>.
    /// </summary>
    private static void GableFace(ref Chunk c, in BuildingStyles.Entry e, int x, int y, int z, int d,
        Vector3 b1, Vector3 b2, Vector3 t1, Vector3 t2, Vector3 o1, Vector3 o2, BlockType roof, uint seed)
    {
        var out3 = new Vector3(DX(d), 0, DZ(d));
        var shades = ShadesOf(e.Style.Finish);
        var col = Shaded(shades[(int)(seed % 3)], seed >> 3, 0.04f);
        Quad(c.Out, b1, b2, t2, t1, out3, col);
        Quad(c.Out, t1, t2, o2, o1, out3 + Vector3.Down, Shaded(Soffit(roof), seed, 0.05f));
        Fascia(ref c, o1, o2, out3, roof, seed);
        // A beam under the roof's edge along the slope, so the gable reads as framed.
        var beam = e.Style.Finish == WallFinish.Plaster ? BuildingStyles.FrameColour : TimberDark;
        var lift = new Vector3(0, -0.09f, 0) ;
        if (t1.Y > b1.Y + 0.05f || t2.Y > b2.Y + 0.05f)
            Quad(c.Out, t1 + out3 * 0.04f + lift, t2 + out3 * 0.04f + lift, t2 + out3 * 0.04f, t1 + out3 * 0.04f, out3, Shaded(beam, seed >> 5, 0.04f));
        int k = c.Wy + y - (e.Y + e.H);
        var f = new Face(x, y, z, d);
        if (k == 0)
        {
            // The tie beam across the foot of the gable, over the wall.
            f.Box(c.Out, 0, 1, 0, 0.12f, 0, 0.05f, beam);
        }
        if (e.Style.Finish == WallFinish.Plaster && k >= 1 && Math.Max(t1.Y, t2.Y) > y + 0.5f)
        {
            // Half-timbering up the gable: a post at the block's middle.
            float lo = Math.Min(t1.Y, t2.Y) - y;
            f.Box(c.Out, 0.45f, 0.55f, 0, Math.Max(0.2f, lo + 0.45f), 0, 0.04f, beam);
        }
        else if (e.Style.Finish != WallFinish.Plaster && e.Style.Finish != WallFinish.Logs && k == 1)
        {
            // A small vent under the ridge.
            f.Box(c.Out, 0.38f, 0.62f, 0.2f, 0.42f, -0.02f, 0.02f, new Color(0.12f, 0.1f, 0.08f));
        }
    }

    // --- Wall finishes -----------------------------------------------------------------------------------------

    /// <summary>A plain stretch of half-timbered wall: plaster in a frame of posts, rails and braces.</summary>
    private static void PlasterFace(ref Chunk c, in Face f, int gu, int wy, int d, float vt, bool below, bool above)
    {
        uint h = LowPolyMesher.Hash(gu, wy, d);
        f.Rect(c.Out, 0, 1, 0, vt, 0, Shaded(Plasters[h % 3], h >> 4, 0.025f));
        var frame = Shaded(BuildingStyles.FrameColour, h >> 9, 0.06f);
        f.Box(c.Out, 0, 0.09f, 0, vt, 0, 0.04f, frame);
        if (((gu + wy) & 1) == 1 && below && above)
        {
            // A brace across, leaning one way or the other block to block.
            bool up = ((gu >> 1) & 1) == 0;
            f.Slant(c.Out, 0.12f, up ? 0.12f : 0.88f, 0.98f, up ? 0.88f : 0.12f, 0.08f, 0, 0.035f, frame);
        }
        if ((wy & 1) == 0) f.Box(c.Out, 0, 1, 0, 0.07f, 0, 0.035f, frame);
    }

    /// <summary>A stretch of log wall: three round logs laid one on another, each a little different.</summary>
    private static void LogFace(ref Chunk c, in Face f, int gu, int wy, int d, float vt)
    {
        for (int i = 0; i < 3; i++)
        {
            uint h = LowPolyMesher.Hash(wy * 3 + i, gu >> 1, d >> 1);
            var col = Shaded(BuildingStyles.LogShades[h % 3], h >> 6, 0.05f);
            float v0 = i / 3f * vt, v1 = (i + 1) / 3f * vt;
            f.Log(c.Out, 0, 1, v0, v1, 0.07f, col);
        }
    }
}
