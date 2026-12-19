using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// More of the low-poly buildings (see <see cref="LowPolyBuildings"/>): plank bridges, floors, siege ladders, the
/// Elves' living walls, and the tunnel mouths of the Deepfolk's hive (whose earth itself is smoothed with the
/// ground, see <see cref="LowPolyMesher.SmoothedToo"/>).
/// </summary>
public static partial class LowPolyBuildings
{
    private static readonly Color HiveEarth = new(0.5f, 0.38f, 0.26f), HiveMouthDark = new(0.07f, 0.05f, 0.04f);
    private static readonly Color BarkA = new(0.52f, 0.43f, 0.31f), BarkB = new(0.43f, 0.35f, 0.25f), Moss = new(0.33f, 0.42f, 0.2f);
    private static readonly Color[] LeafTufts = { new(0.26f, 0.45f, 0.18f), new(0.2f, 0.37f, 0.15f), new(0.34f, 0.52f, 0.22f) };

    // --- Bridges -----------------------------------------------------------------------------------------

    /// <summary>
    /// A plank block with nothing solid under it or on it: a bridge's deck (see <see cref="Rts.Sim.Economy.EconomySystem"/>
    /// bridges), not a wall.
    /// </summary>
    private static bool IsDeck(ref Chunk c, int x, int y, int z) => !c.Solid(x, y - 1, z) && !c.Solid(x, y + 1, z);

    /// <summary>
    /// A bridge's deck: boards laid across the way over two stringers, and a rail on posts along each open side.
    /// The way runs along the planks next to it (or onto the ground at its ends).
    /// </summary>
    private static void Deck(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        bool planksX = c.At(x + 1, y, z) == BlockType.Planks || c.At(x - 1, y, z) == BlockType.Planks;
        bool planksZ = c.At(x, y, z + 1) == BlockType.Planks || c.At(x, y, z - 1) == BlockType.Planks;
        var o = c.Out;
        bool alongX = planksX ? true
            : planksZ ? false
            : c.Solid(x + 1, y, z) || c.Solid(x - 1, y, z) || !(c.Solid(x, y, z + 1) || c.Solid(x, y, z - 1));
        // Positions in (along, across, up) within the block, to world blocks.
        Vector3 P(float a, float b, float h) => alongX ? new Vector3(x + a, y + h, z + b) : new Vector3(x + b, y + h, z + a);
        void Box(float a0, float a1, float b0, float b1, float h0, float h1, Color col, bool bottom = true)
        {
            var p = P(a0, b0, h0);
            var q = P(a1, b1, h1);
            BoxAt(o, new Vector3(Mathf.Min(p.X, q.X), p.Y, Mathf.Min(p.Z, q.Z)), new Vector3(Mathf.Max(p.X, q.X), q.Y, Mathf.Max(p.Z, q.Z)), col, bottom, true);
        }
        int along = alongX ? wx : wz;
        // Boards across, four to a block, each a shade apart and a touch higher or lower.
        for (int i = 0; i < 4; i++)
        {
            uint h = LowPolyMesher.Hash(along * 4 + i, wy, alongX ? wz : wx);
            float a0 = i * 0.25f + 0.012f, a1 = (i + 1) * 0.25f - 0.012f;
            float top = 1f - (h >> 9 & 7) / 7f * 0.025f;
            float b0 = -0.04f + (h >> 13 & 3) * 0.012f, b1 = 1.04f - (h >> 15 & 3) * 0.012f;
            Box(a0, a1, b0, b1, 0.8f, top, Shaded(Boards[(int)(h % 3)], h >> 3, 0.06f));
        }
        // The stringers the boards lie on.
        Box(0, 1, 0.12f, 0.28f, 0.48f, 0.8f, TimberDark);
        Box(0, 1, 0.72f, 0.88f, 0.48f, 0.8f, TimberDark);
        // A post at the start of every block along each open side, and the rail along their tops.
        for (int s = 0; s < 2; s++)
        {
            int ox = alongX ? 0 : (s == 0 ? -1 : 1), oz = alongX ? (s == 0 ? -1 : 1) : 0;
            if (c.Solid(x + ox, y, z + oz) || c.Solid(x + ox, y + 1, z + oz)) continue;
            float b0 = s == 0 ? 0f : 0.9f, b1 = b0 + 0.1f;
            if ((along & 1) == 0) Box(0.42f, 0.56f, b0 - 0.01f, b1 + 0.01f, 0.5f, 1.85f, Timber);
            Box(0, 1, b0 + 0.015f, b1 - 0.015f, 1.7f, 1.82f, Shaded(StakeA, LowPolyMesher.Hash(wx, wy + s, wz), 0.05f));
            Box(0, 1, b0 + 0.02f, b1 - 0.02f, 1.28f, 1.36f, StakeB);
        }
    }

    // --- Floors ------------------------------------------------------------------------------------------

    /// <summary>A building's floor, seen once its walls are open: boards along x on joists.</summary>
    private static void FloorBoards(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        if (!c.Solid(x, y + 1, z))
        {
            var f = new Face(x, y, z, 1f);
            for (int i = 0; i < 4; i++)
            {
                uint h = LowPolyMesher.Hash(wx, wy, wz * 4 + i);
                // A butt joint across some boards.
                float cut = (h >> 6 & 3) == 0 ? 0.3f + (h >> 8 & 7) / 7f * 0.4f : -1f;
                var col = Shaded(Boards[(int)(h % 3)], h >> 3, 0.06f);
                float v0 = i * 0.25f + 0.01f, v1 = (i + 1) * 0.25f - 0.01f;
                if (cut < 0) f.Rect(c.Out, 0, 1, v0, v1, 0, col);
                else
                {
                    f.Rect(c.Out, 0, cut - 0.01f, v0, v1, 0, col);
                    f.Rect(c.Out, cut + 0.01f, 1, v0, v1, 0, col * 0.94f);
                }
                f.Rect(c.Out, 0, 1, v1, v1 + 0.02f, -0.02f, TimberDark);
            }
        }
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d)))
            {
                var f = new Face(x, y, z, d);
                f.Rect(c.Out, 0, 1, 0.75f, 1, 0, Shaded(Boards[1], LowPolyMesher.Hash(wx, wy, wz + d), 0.05f) * 0.85f);
                f.Rect(c.Out, 0, 1, 0, 0.75f, -0.1f, TimberDark);
            }
    }

    // --- Siege ladders -----------------------------------------------------------------------------------

    /// <summary>A siege ladder's rung: two rails a little off the face it leans on, and two rungs across between them.</summary>
    private static void Rungs(ref Chunk c, int x, int y, int z)
    {
        int side = c.Solid(x + 1, y, z) ? 0 : c.Solid(x - 1, y, z) ? 1 : c.Solid(x, y, z + 1) ? 4 : 5;
        // (u along the face, depth out from it, h up) within the block, to world blocks.
        Vector3 P(float u, float depth, float h) => side switch
        {
            0 => new Vector3(x + 1 - depth, y + h, z + u),
            1 => new Vector3(x + depth, y + h, z + u),
            4 => new Vector3(x + u, y + h, z + 1 - depth),
            _ => new Vector3(x + u, y + h, z + depth),
        };
        var o = c.Out;
        void Box(float u0, float u1, float d0, float d1, float h0, float h1, Color col)
        {
            var p = P(u0, d0, h0);
            var q = P(u1, d1, h1);
            BoxAt(o, new Vector3(Mathf.Min(p.X, q.X), p.Y, Mathf.Min(p.Z, q.Z)), new Vector3(Mathf.Max(p.X, q.X), q.Y, Mathf.Max(p.Z, q.Z)), col, false, true);
        }
        bool top = c.At(x, y + 1, z) != BlockType.Ladder;
        float railTop = top ? 1.15f : 1f;
        Box(0.12f, 0.24f, 0.12f, 0.3f, 0, railTop, StakeB);
        Box(0.76f, 0.88f, 0.12f, 0.3f, 0, railTop, StakeB);
        uint hash = LowPolyMesher.Hash(c.Wx + x, c.Wy + y, c.Wz + z);
        for (int r = 0; r < 2; r++)
        {
            float h = 0.2f + r * 0.5f;
            Box(0.24f, 0.76f, 0.16f, 0.26f, h, h + 0.08f, Shaded(Boards[(int)((hash >> r) % 3)], hash >> (4 + r), 0.06f));
        }
    }

    // --- Living walls (the Elves) ------------------------------------------------------------------------

    /// <summary>
    /// Living wood: four young trunks to a block, grown close and winding round each other as they rise, over a
    /// dark heart of wood, with moss on some; where nothing stands on it, leafy tufts crown it.
    /// </summary>
    private static void Livewood(ref Chunk c, int x, int y, int z)
    {
        int wx = c.Wx + x, wy = c.Wy + y, wz = c.Wz + z;
        bool top = !c.Solid(x, y + 1, z);
        // The heart, so no light shows between the trunks.
        BoxAt(c.Out, new Vector3(x + 0.18f, y, z + 0.18f), new Vector3(x + 0.82f, y + (top ? 0.9f : 1f), z + 0.82f), BarkB * 0.7f, false, top);
        const int n = 6;
        Span<Vector3> lo = stackalloc Vector3[n];
        Span<Vector3> hi = stackalloc Vector3[n];
        for (int i = 0; i < 4; i++)
        {
            int sx = wx * 2 + (i & 1), sz = wz * 2 + (i >> 1);
            uint h = LowPolyMesher.Hash(sx, 77, sz);
            // Each trunk winds round its quarter of the block, the same way all the way up so blocks meet.
            float baseX = x + 0.25f + 0.5f * (i & 1), baseZ = z + 0.25f + 0.5f * (i >> 1);
            float phase = (h & 15) / 16f * Mathf.Tau, rate = 0.9f;
            Vector3 Centre(float yy) => new(baseX + 0.06f * Mathf.Cos(phase + (wy + yy) * rate), y + yy, baseZ + 0.06f * Mathf.Sin(phase + (wy + yy) * rate));
            float r = 0.21f + (h >> 4 & 7) / 7f * 0.04f;
            float height = top ? 0.9f : 1f;
            var c0 = Centre(0); var c1 = Centre(height);
            uint hb = LowPolyMesher.Hash(sx, wy, sz);
            var bark = Shaded((hb & 1) == 0 ? BarkA : BarkB, hb >> 2, 0.06f);
            bool mossy = (hb >> 12) % 5 == 0;
            float turn = (wy * rate + phase) * 0.5f;
            for (int k = 0; k < n; k++)
            {
                float a = turn + k * Mathf.Tau / n, a1 = a + 0.5f;
                lo[k] = c0 + new Vector3(r * Mathf.Cos(a), 0, r * Mathf.Sin(a));
                hi[k] = c1 + new Vector3(r * Mathf.Cos(a1), 0, r * Mathf.Sin(a1));
            }
            for (int k = 0; k < n; k++)
            {
                int k1 = (k + 1) % n;
                var outward = (lo[k] + lo[k1] + hi[k] + hi[k1]) * 0.25f - (c0 + c1) * 0.5f;
                outward.Y = 0;
                var col = mossy && k < 2 ? Moss : (k & 1) == 0 ? bark : bark * 0.9f;
                Quad(c.Out, lo[k], lo[k1], hi[k1], hi[k], outward, col);
            }
            if (top)
            {
                // A tuft of leaves on the trunk's top: a low, faceted cap.
                var cap = c1 + new Vector3(0, 0.32f + (h >> 8 & 7) / 7f * 0.12f, 0);
                var leaf = Shaded(LeafTufts[(h >> 11) % 3], h >> 14, 0.08f);
                float rr = r * 1.45f;
                for (int k = 0; k < n; k++)
                {
                    float a = turn + k * Mathf.Tau / n, b = turn + (k + 1) * Mathf.Tau / n;
                    var p = c1 + new Vector3(rr * Mathf.Cos(a), -0.05f, rr * Mathf.Sin(a));
                    var q = c1 + new Vector3(rr * Mathf.Cos(b), -0.05f, rr * Mathf.Sin(b));
                    var mid = (p + q) * 0.5f - c1;
                    Tri(c.Out, p, q, cap, mid + Vector3.Up * 0.6f, (k & 1) == 0 ? leaf : leaf * 0.88f);
                    Tri(c.Out, p, q, c1 - new Vector3(0, 0.08f, 0), mid - Vector3.Up * 0.6f, leaf * 0.7f);
                }
            }
        }
    }

    // --- Hive mouths (the Deepfolk) ----------------------------------------------------------------------

    /// <summary>Whether a door is set in hive earth: a tunnel mouth, not a plank door.</summary>
    private static bool InHive(ref Chunk c, int x, int y, int z)
    {
        foreach (int d in Sides)
            if (c.At(x + DX(d), y, z + DZ(d)) == BlockType.Hive) return true;
        return c.At(x, y + 1, z) == BlockType.Hive || c.At(x, y - 1, z) == BlockType.Hive && c.At(x, y + 1, z) != BlockType.Door;
    }

    /// <summary>A door in hive earth: a round tunnel mouth into the mound, dark inside, with a lip of earth round it.</summary>
    private static void HiveMouth(ref Chunk c, int x, int y, int z)
    {
        int face = -1;
        foreach (int d in Sides)
            if (!c.Solid(x + DX(d), y, z + DZ(d)) && (face < 0 || c.Solid(x - DX(d), y, z - DZ(d)))) face = d;
        bool top = c.At(x, y + 1, z) != BlockType.Door;
        uint hash = LowPolyMesher.Hash(c.Wx + x, c.Wy + y, c.Wz + z);
        var earth = Shaded(HiveEarth, hash, 0.06f);
        foreach (int d in Sides)
        {
            if (c.Solid(x + DX(d), y, z + DZ(d))) continue;
            var f = new Face(x, y, z, d);
            if (d != face)
            {
                f.Rect(c.Out, 0, 1, 0, 1, 0, earth);
                continue;
            }
            const float u0 = 0.12f, u1 = 0.88f, deep = 0.85f;
            f.Rect(c.Out, u0, u1, 0, 1, -deep, HiveMouthDark);
            f.Box(c.Out, 0, u0, 0, 1, -deep, 0.06f, earth);
            f.Box(c.Out, u1, 1, 0, 1, -deep, 0.06f, earth);
            if (!top) continue;
            // The arch over the upper block: steps of earth closing in toward the crown, each a little set back.
            const int steps = 4;
            for (int s = 0; s < steps; s++)
            {
                float v0 = 0.45f + s * 0.14f, v1 = s == steps - 1 ? 1f : v0 + 0.14f;
                float w = (u1 - u0) * 0.5f * (1f - Mathf.Sqrt(1f - (float)((s + 1) * (s + 1)) / (steps * steps)));
                f.Box(c.Out, u0, u0 + w, v0, v1, -deep, 0.06f, earth * 0.96f);
                f.Box(c.Out, u1 - w, u1, v0, v1, -deep, 0.06f, earth * 0.96f);
            }
            f.Box(c.Out, u0, u1, 0.94f, 1, -deep, 0.06f, earth * 0.92f);
        }
        if (!c.Solid(x, y + 1, z))
            Quad(c.Out, new Vector3(x, y + 1, z), new Vector3(x + 1, y + 1, z), new Vector3(x + 1, y + 1, z + 1), new Vector3(x, y + 1, z + 1), Vector3.Up, earth);
    }
}
