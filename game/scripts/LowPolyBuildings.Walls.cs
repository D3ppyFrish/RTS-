using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Meshing;

namespace Rts.Game;

/// <summary>
/// The low-poly look of stone and of what a town is walled with (see <see cref="LowPolyBuildings"/>):
/// <list type="bullet">
/// <item>Stone (<see cref="BlockType.StoneBrick"/>: footings, stone buildings, chimneys) and ramparts (stone walls,
/// gatehouses and towers, a paler stone): coursed masonry, each stone a bevelled block standing a little out of its
/// mortar, a block long in one course and half a block in the next. A rampart's open top is a deck of flagstones half a
/// block down (as the rules' units stand on it, see <see cref="StructureDetail.DeckSink"/>) between merlons a block long
/// with a block's gap; a free-standing stone top has merlons along its line, a chimney's top a sooty flue, a stone roof
/// slate slopes as the other roofs do.</item>
/// <item>Barriers (<see cref="BlockType.Palisade"/>): four stakes to a block, six-sided logs with a pale point at the top
/// and a rope binding them every other course.</item>
/// <item>Watchtowers (<see cref="BlockType.Trestle"/>): an open timber frame of corner posts, a girt along each level and
/// a brace across it leaning by turns, and on top a deck with a rail on balusters.</item>
/// <item>Gates: plank leaves set back between posts, with iron bands and studs.</item>
/// </list>
/// </summary>
public static partial class LowPolyBuildings
{
    private static readonly Color[] StoneShades = { new(0.56f, 0.55f, 0.52f), new(0.48f, 0.47f, 0.45f), new(0.63f, 0.61f, 0.57f) };
    private static readonly Color[] PaleShades = { new(0.69f, 0.68f, 0.65f), new(0.61f, 0.6f, 0.57f), new(0.75f, 0.74f, 0.7f) };
    private static readonly Color Mortar = new(0.36f, 0.35f, 0.33f), PaleMortar = new(0.45f, 0.44f, 0.42f);
    private static readonly Color Soot = new(0.08f, 0.07f, 0.07f);
    private static readonly Color StakeA = new(0.6f, 0.43f, 0.25f), StakeB = new(0.52f, 0.36f, 0.2f), Heartwood = new(0.8f, 0.64f, 0.42f);
    private static readonly Color IronStud = new(0.5f, 0.5f, 0.53f);

    /// <summary>How far a dressed stone stands out of its mortar, and the joint round it (blocks).</summary>
    private const float StoneOut = 0.035f, Joint = 0.022f;

    private static Color StoneColour(bool pale, uint hash)
    {
        var shades = pale ? PaleShades : StoneShades;
        return Shaded(shades[hash % 3], hash >> 8, 0.03f);
    }

    /// <summary>
    /// Coursed masonry on side <paramref name="d"/> of block (x, y, z), up to <paramref name="top"/> (blocks over its
    /// foot): two courses to a block, a stone a block long in one and half a block in the next.
    /// </summary>
    private static void Masonry(ref Chunk c, int x, int y, int z, int d, float top, bool pale)
    {
        var f = new Face(x, y, z, d);
        f.Rect(c.Out, 0, 1, 0, top, 0, pale ? PaleMortar : Mortar);
        int gu = d < 2 ? c.Wz + z : c.Wx + x, wy = c.Wy + y;
        for (int k = 0; k < 2; k++)
        {
            float v0 = k * 0.5f, v1 = Math.Min(v0 + 0.5f, top);
            if (v1 <= v0 + 0.05f) break;
            int course = wy * 2 + k;
            if ((course & 1) == 0)
                f.Pillow(c.Out, 0, 1, v0, v1, Joint, StoneOut, StoneColour(pale, LowPolyMesher.Hash(course, gu * 2, d >> 1)));
            else
            {
                f.Pillow(c.Out, 0, 0.5f, v0, v1, Joint, StoneOut, StoneColour(pale, LowPolyMesher.Hash(course, gu * 2 - 1, d >> 1)));
                f.Pillow(c.Out, 0.5f, 1, v0, v1, Joint, StoneOut, StoneColour(pale, LowPolyMesher.Hash(course, gu * 2 + 1, d >> 1)));
            }
        }
    }

    /// <summary>Flagstones over block (x, y, z) at <paramref name="height"/> over its foot: two to a block.</summary>
    private static void Flags(ref Chunk c, int x, int y, int z, float height, bool pale)
    {
        var f = new Face(x, y, z, height);
        f.Rect(c.Out, 0, 1, 0, 1, 0, Mortar);
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        bool alongX = ((wx + wz) & 1) == 0;
        for (int k = 0; k < 2; k++)
        {
            var col = StoneColour(pale, LowPolyMesher.Hash(wx * 2 + k, wy, wz * 2 + k));
            if (alongX) f.Pillow(c.Out, 0, 1, k * 0.5f, k * 0.5f + 0.5f, Joint, StoneOut * 0.6f, col);
            else f.Pillow(c.Out, k * 0.5f, k * 0.5f + 0.5f, 0, 1, Joint, StoneOut * 0.6f, col);
        }
    }

    private static void Bottom(ref Chunk c, int x, int y, int z, Color col)
    {
        if (!c.Solid(x, y - 1, z))
            Quad(c.Out, new Vector3(x, y, z), new Vector3(x + 1, y, z), new Vector3(x + 1, y, z + 1), new Vector3(x, y, z + 1), Vector3.Down, col * 0.8f);
    }

    /// <summary>An arrow slit up the middle of side <paramref name="d"/>: dark, in front of the stones.</summary>
    private static void Slit(ref Chunk c, int x, int y, int z, int d)
    {
        var f = new Face(x, y, z, d);
        f.Box(c.Out, 0.42f, 0.58f, 0.14f, 0.86f, StoneOut - 0.01f, StoneOut + 0.008f, Soot);
    }

    // --- Stone ---------------------------------------------------------------------------------------------

    private static void Stone(ref Chunk c, int x, int y, int z)
    {
        bool px = !c.Solid(x + 1, y, z), nx = !c.Solid(x - 1, y, z), pz = !c.Solid(x, y, z + 1), nz = !c.Solid(x, y, z - 1);
        bool top = !c.Solid(x, y + 1, z), anySide = px || nx || pz || nz;
        bool xPair = px && nx, zPair = pz && nz;
        if (top && anySide && !xPair && !zPair)
        {
            // The open top of a stone roof (or what is left of a wall): slate, sloped as the other roofs.
            Roof(ref c, x, y, z, BlockType.StoneBrick);
            return;
        }
        bool crowned = top && anySide;
        float wallTop = crowned ? 0.5f : 1f;
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d))) Masonry(ref c, x, y, z, d, wallTop, false);
        Bottom(ref c, x, y, z, StoneShades[1]);
        if (!crowned)
        {
            if (top) Flags(ref c, x, y, z, 1f, false);
            // Arrow slits in the middle course of a stone wall line.
            int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
            if ((xPair ^ zPair) && c.At(x, y + 1, z) == BlockType.StoneBrick && StructureDetail.IsStructure(c.At(x, y - 1, z))
                && LowPolyMesher.Hash(xPair ? wz : wx, wy, 7) % 3 == 0)
            {
                Slit(ref c, x, y, z, xPair ? 0 : 4);
                Slit(ref c, x, y, z, xPair ? 1 : 5);
            }
            return;
        }
        var stone = StoneColour(false, LowPolyMesher.Hash(c.Wx + x, c.Wy + y, c.Wz + z));
        if (xPair && zPair)
        {
            // A chimney's top: a ring of stone round a sooty flue.
            Quad(c.Out, new Vector3(x + 0.25f, y + 0.5f, z + 0.25f), new Vector3(x + 0.75f, y + 0.5f, z + 0.25f),
                new Vector3(x + 0.75f, y + 0.5f, z + 0.75f), new Vector3(x + 0.25f, y + 0.5f, z + 0.75f), Vector3.Up, Soot);
            for (int k = 0; k < 4; k++)
            {
                float x0 = (k & 1) == 0 ? 0 : 0.75f, z0 = (k & 2) == 0 ? 0 : 0.75f;
                BoxAt(c.Out, new Vector3(x + x0, y + 0.5f, z + z0), new Vector3(x + x0 + 0.25f, y + 1, z + z0 + 0.25f), stone, false, true);
            }
            BoxAt(c.Out, new Vector3(x + 0.25f, y + 0.5f, z), new Vector3(x + 0.75f, y + 0.9f, z + 0.25f), stone * 0.95f, false, true);
            BoxAt(c.Out, new Vector3(x + 0.25f, y + 0.5f, z + 0.75f), new Vector3(x + 0.75f, y + 0.9f, z + 1), stone * 0.95f, false, true);
            BoxAt(c.Out, new Vector3(x, y + 0.5f, z + 0.25f), new Vector3(x + 0.25f, y + 0.9f, z + 0.75f), stone * 0.95f, false, true);
            BoxAt(c.Out, new Vector3(x + 0.75f, y + 0.5f, z + 0.25f), new Vector3(x + 1, y + 0.9f, z + 0.75f), stone * 0.95f, false, true);
            return;
        }
        // The top of a free-standing stone line: merlons five eighths of a block long along it.
        Flags(ref c, x, y, z, 0.5f, false);
        if (xPair) BoxAt(c.Out, new Vector3(x, y + 0.5f, z), new Vector3(x + 1, y + 1, z + 0.625f), stone, false, true);
        else BoxAt(c.Out, new Vector3(x, y + 0.5f, z), new Vector3(x + 0.625f, y + 1, z + 1), stone, false, true);
    }

    // --- Ramparts ------------------------------------------------------------------------------------------

    private static void Rampart(ref Chunk c, int x, int y, int z)
    {
        bool top = !c.Solid(x, y + 1, z);
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        int open = 0, last = -1;
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d))) { open++; last = d; }
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            Masonry(ref c, x, y, z, d, top ? 0.5f : 1f, true);
            if (top)
                new Face(x, y, z, d).Box(c.Out, 0, 1, 0.06f, 0.16f, 0, StoneOut + 0.02f, PaleShades[2]); // the string course
        }
        Bottom(ref c, x, y, z, PaleShades[1]);
        if (!top)
        {
            // An arrow slit in an outer face, in some blocks of every third course.
            if (open == 1 && c.At(x, y + 1, z) == BlockType.Rampart && c.At(x, y - 1, z) == BlockType.Rampart
                && Mod(wy, 3) == 1 && LowPolyMesher.Hash(last < 2 ? wz : wx, wy, 7) % 2 == 0)
                Slit(ref c, x, y, z, last);
            return;
        }
        // The deck: flagstones half a block down, where units on the wall stand.
        Flags(ref c, x, y, z, 1f - StructureDetail.DeckSink / (float)StructureDetail.Size, false);
        Battlements(ref c, x, y, z, 0.25f, 1f, false);
    }

    /// <summary>
    /// Merlons round the open sides of a deck block (the top of a wall, gate or tower): <paramref name="thick"/>
    /// thick, <paramref name="length"/> of each block long along a side (stone: every other block), and always one at
    /// an outer corner and in the corner on the inside of a turn, as the voxel look has them.
    /// </summary>
    private static void Battlements(ref Chunk c, int x, int y, int z, float thick, float length, bool boards)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        float deck = y + 0.5f, t = thick;
        Span<bool> drawn = stackalloc bool[6];
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            int gu = d < 2 ? wz : wx;
            if (!boards && (gu & 1) != 0) continue;
            drawn[d] = true;
            float a = d < 2 ? z : x, b = a + length;
            Vector3 min, max;
            switch (d)
            {
                case 0: min = new Vector3(x + 1 - t, deck, a); max = new Vector3(x + 1, y + 1, b); break;
                case 1: min = new Vector3(x, deck, a); max = new Vector3(x + t, y + 1, b); break;
                case 4: min = new Vector3(a, deck, z + 1 - t); max = new Vector3(b, y + 1, z + 1); break;
                default: min = new Vector3(a, deck, z); max = new Vector3(b, y + 1, z + t); break;
            }
            Merlon(ref c, min, max, LowPolyMesher.Hash(wx, wy, wz + d), boards);
        }
        for (int k = 0; k < 4; k++)
        {
            int dx = (k & 1) == 1 ? 1 : -1, dz = (k >> 1) == 1 ? 1 : -1;
            bool openX = !c.Solid(x + dx, y, z), openZ = !c.Solid(x, y, z + dz);
            float x0 = dx > 0 ? x + 1 - t : x, z0 = dz > 0 ? z + 1 - t : z;
            // An outer corner: a merlon there unless one of the two sides already runs through it.
            int sx = dx > 0 ? 0 : 1, sz = dz > 0 ? 4 : 5;
            bool coveredX = drawn[sx] && (length >= 1f || dz < 0), coveredZ = drawn[sz] && (length >= 1f || dx < 0);
            bool corner = openX && openZ && !coveredX && !coveredZ;
            // The inside of a turn: both sides walled, the diagonal open.
            bool inside = !openX && !openZ && !c.Solid(x + dx, y, z + dz);
            if (!corner && !inside) continue;
            Merlon(ref c, new Vector3(x0, deck, z0), new Vector3(x0 + t, y + 1, z0 + t), LowPolyMesher.Hash(wx, wy, wz + 9 + k), boards);
        }
    }

    private static int Mod(int a, int m) => ((a % m) + m) % m;

    /// <summary>A merlon: dressed pale stone with a darker capstone.</summary>
    private static void Merlon(ref Chunk c, Vector3 min, Vector3 max, uint hash, bool boards = false)
    {
        if (boards)
        {
            // Boards: a plank standing up, its top edge a darker cap.
            BoxAt(c.Out, min, new Vector3(max.X, max.Y - 0.06f, max.Z), Shaded(Boards[(int)(hash % 3)], hash >> 3, 0.05f), false, false);
            BoxAt(c.Out, new Vector3(min.X, max.Y - 0.06f, min.Z), max, Timber, true, true);
            return;
        }
        const float cap = 0.08f;
        BoxAt(c.Out, min, new Vector3(max.X, max.Y - cap, max.Z), StoneColour(true, hash), false, false);
        var lip = new Vector3(0.025f, 0, 0.025f);
        BoxAt(c.Out, new Vector3(min.X, max.Y - cap, min.Z) - lip, max + lip, Shaded(PaleMortar, hash >> 4, 0.04f) * 1.15f, true, true);
    }

    // --- Barriers ------------------------------------------------------------------------------------------

    private static void Stakes(ref Chunk c, int x, int y, int z)
    {
        bool top = c.At(x, y + 1, z) != BlockType.Palisade;
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        Span<Vector3> ring = stackalloc Vector3[6];
        for (int i = 0; i < 4; i++)
        {
            int sx = wx * 2 + (i & 1), sz = wz * 2 + (i >> 1);
            uint h = LowPolyMesher.Hash(sx, 31, sz);
            float cx = x + 0.25f + 0.5f * (i & 1), cz = z + 0.25f + 0.5f * (i >> 1);
            float r = 0.19f + (h & 7) / 7f * 0.03f, turn = (h >> 3 & 15) / 16f * Mathf.Pi / 3f;
            var bark = Shaded((h >> 8 & 1) == 0 ? StakeA : StakeB, h >> 12, 0.06f);
            float shaft = top ? y + 0.72f + (h >> 20 & 7) / 7f * 0.08f : y + 1;
            for (int k = 0; k < 6; k++)
            {
                float a = turn + k * Mathf.Pi / 3f;
                ring[k] = new Vector3(cx + r * Mathf.Cos(a), 0, cz + r * Mathf.Sin(a));
            }
            for (int k = 0; k < 6; k++)
            {
                var a = ring[k];
                var b = ring[(k + 1) % 6];
                var mid = (a + b) * 0.5f - new Vector3(cx, 0, cz);
                Quad(c.Out, new Vector3(a.X, y, a.Z), new Vector3(b.X, y, b.Z), new Vector3(b.X, shaft, b.Z), new Vector3(a.X, shaft, a.Z),
                    mid, (k & 1) == 0 ? bark : bark * 0.93f);
                // A rope round the stakes every other course.
                if ((wy & 1) == 1)
                {
                    var ra = new Vector3(cx, 0, cz) + (a - new Vector3(cx, 0, cz)) * 1.12f;
                    var rb = new Vector3(cx, 0, cz) + (b - new Vector3(cx, 0, cz)) * 1.12f;
                    Quad(c.Out, new Vector3(ra.X, y + 0.1f, ra.Z), new Vector3(rb.X, y + 0.1f, rb.Z), new Vector3(rb.X, y + 0.18f, rb.Z),
                        new Vector3(ra.X, y + 0.18f, ra.Z), mid, TimberDark);
                }
                if (top)
                {
                    // The point: pale wood where the stake was cut.
                    var apex = new Vector3(cx, shaft + 0.24f, cz);
                    Tri(c.Out, new Vector3(a.X, shaft, a.Z), new Vector3(b.X, shaft, b.Z), apex, mid + Vector3.Up * 0.5f,
                        Shaded(Heartwood, h >> (k + 4), 0.05f));
                }
            }
        }
    }

    // --- Watchtowers ---------------------------------------------------------------------------------------

    private static void Trestle(ref Chunk c, int x, int y, int z)
    {
        bool top = !c.Solid(x, y + 1, z);
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        const float t = 0.125f;
        bool any = false;
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            any = true;
            var f = new Face(x, y, z, d);
            int gu = d < 2 ? wz : wx;
            if (top)
            {
                // The rim the deck lies on, and the rail on balusters round it.
                f.Box(c.Out, 0, 1, 0.25f, 0.375f, -t, 0, Timber);
                f.Box(c.Out, 0, 1, 0.87f, 1, -t, 0, Timber);
                f.Box(c.Out, 0, 0.11f, 0.5f, 0.87f, -t * 0.8f, -t * 0.2f, Timber);
                f.Box(c.Out, 0.5f, 0.61f, 0.5f, 0.87f, -t * 0.8f, -t * 0.2f, Timber);
            }
            else
            {
                // The girt along the top of the level, and the brace across it, leaning one way and the other by turns.
                f.Box(c.Out, 0, 1, 0.875f, 1, -t, 0, StakeB);
                bool lean = ((gu + wy) & 1) == 0;
                var brace = Shaded(StakeA, LowPolyMesher.Hash(wx, wy, wz + d), 0.05f);
                if (lean) f.Slant(c.Out, 0, 0.08f, 1, 0.9f, 0.13f, -t * 0.9f, -t * 0.1f, brace);
                else f.Slant(c.Out, 0, 0.9f, 1, 0.08f, 0.13f, -t * 0.9f, -t * 0.1f, brace);
            }
        }
        // Corner posts where two open sides meet.
        for (int k = 0; k < 4; k++)
        {
            int dx = (k & 1) == 1 ? 1 : -1, dz = (k >> 1) == 1 ? 1 : -1;
            if (c.Solid(x + dx, y, z) || c.Solid(x, y, z + dz)) continue;
            float x0 = dx > 0 ? x + 1 - 2 * t : x, z0 = dz > 0 ? z + 1 - 2 * t : z;
            BoxAt(c.Out, new Vector3(x0, y, z0), new Vector3(x0 + 2 * t, y + 1, z0 + 2 * t), Timber, false, top);
        }
        if (top)
        {
            // The deck: boards across, sunk as a wall's is.
            var boards = BoardColour(wy, 0, wx + wz, 0);
            BoxAt(c.Out, new Vector3(x, y + 0.375f, z), new Vector3(x + 1, y + 0.5f, z + 1), boards, true, false);
            var f = new Face(x, y, z, 0.5f);
            for (int i = 0; i < 4; i++)
                f.Rect(c.Out, 0, 1, i * 0.25f, i * 0.25f + 0.25f, 0, BoardColour(wy, i, wx * 4 + i, 1));
        }
        else if (!any)
        {
            // Closed in on all sides: the ladder up the middle.
            var rail = StakeB;
            BoxAt(c.Out, new Vector3(x + 0.25f, y, z + 0.375f), new Vector3(x + 0.33f, y + 1, z + 0.5f), rail, false, false);
            BoxAt(c.Out, new Vector3(x + 0.67f, y, z + 0.375f), new Vector3(x + 0.75f, y + 1, z + 0.5f), rail, false, false);
            for (int r = 0; r < 4; r++)
                BoxAt(c.Out, new Vector3(x + 0.33f, y + r * 0.25f + 0.1f, z + 0.4f), new Vector3(x + 0.67f, y + r * 0.25f + 0.16f, z + 0.47f),
                    Boards[1], true, true);
        }
    }

    // --- Gates ---------------------------------------------------------------------------------------------

    private static void Gate(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        bool top = c.At(x, y + 1, z) != BlockType.Gate;
        const float back = 0.125f;
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            var f = new Face(x, y, z, d);
            int gu = d < 2 ? wz : wx;
            // The leaves: planks two to a half block, set back.
            for (int i = 0; i < 4; i++)
                f.Rect(c.Out, i * 0.25f, i * 0.25f + 0.25f, 0, 1, -back,
                    Shaded(((gu * 4 + i) & 1) == 0 ? DoorA : DoorB, LowPolyMesher.Hash(gu * 4 + i, wy, d >> 1), 0.05f));
            // Posts where the leaves meet the wall, a lintel under the stone.
            int ud = d < 2 ? 4 : 0; // the side u runs toward
            if (c.At(x - DX(ud), y, z - DZ(ud)) != BlockType.Gate) f.Box(c.Out, 0, 0.13f, 0, 1, -back, 0.02f, Timber);
            if (c.At(x + DX(ud), y, z + DZ(ud)) != BlockType.Gate) f.Box(c.Out, 0.87f, 1, 0, 1, -back, 0.02f, Timber);
            if (top) f.Box(c.Out, 0, 1, 0.87f, 1, -back, 0.03f, Timber);
            // Iron bands with studs.
            foreach (float v in new[] { 0.16f, 0.78f })
            {
                f.Box(c.Out, 0, 1, v, v + 0.08f, -back, -back + 0.03f, Iron);
                for (int s = 0; s < 4; s++)
                    f.Box(c.Out, s * 0.25f + 0.1f, s * 0.25f + 0.15f, v + 0.015f, v + 0.065f, -back + 0.03f, -back + 0.055f, IronStud);
            }
        }
        if (!c.Solid(x, y + 1, z))
            Quad(c.Out, new Vector3(x, y + 1, z), new Vector3(x + 1, y + 1, z), new Vector3(x + 1, y + 1, z + 1), new Vector3(x, y + 1, z + 1), Vector3.Up, Timber);
    }
}
