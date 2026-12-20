using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// The low-poly pieces a building's dressing is made of (see <see cref="BuildingDressing"/>): boxes, beams, rods,
/// cones and the props built from them (crates, barrels, sacks, logs, lanterns, banners and so on), in blocks from
/// the building's corner at its base level. Every face is flat-shaded, as the low-poly buildings are.
/// </summary>
public sealed class DressingKit
{
    public readonly LowPolyMesher.Triangles Out = new();

    // --- Palette -------------------------------------------------------------------------------------------
    public static readonly Color Wood = new(0.5f, 0.35f, 0.2f), WoodLight = new(0.66f, 0.5f, 0.32f), WoodDark = new(0.3f, 0.2f, 0.12f);
    public static readonly Color Bark = new(0.4f, 0.3f, 0.2f), Heartwood = new(0.8f, 0.64f, 0.42f);
    public static readonly Color Iron = new(0.25f, 0.25f, 0.28f), Steel = new(0.62f, 0.64f, 0.68f), Brass = new(0.78f, 0.6f, 0.25f);
    public static readonly Color Stone = new(0.58f, 0.57f, 0.54f), StoneDark = new(0.42f, 0.41f, 0.4f), StonePale = new(0.72f, 0.7f, 0.66f);
    public static readonly Color Canvas = new(0.86f, 0.82f, 0.7f), Sacking = new(0.72f, 0.62f, 0.44f), Rope = new(0.7f, 0.6f, 0.4f);
    public static readonly Color Straw = new(0.85f, 0.72f, 0.38f), Leaf = new(0.28f, 0.5f, 0.2f), LeafDark = new(0.2f, 0.38f, 0.15f);
    public static readonly Color Bone = new(0.88f, 0.85f, 0.76f), Hide = new(0.6f, 0.45f, 0.3f), Ember = new(1f, 0.55f, 0.15f);
    public static readonly Color Coal = new(0.12f, 0.11f, 0.11f), Ore = new(0.55f, 0.32f, 0.24f), Gold = new(0.92f, 0.75f, 0.25f);

    /// <summary>A colour that lights up at night, like the windows (see <see cref="ChunkMesher.WindowMark"/>).</summary>
    public static Color NightGlow(Color c) => new(c.R, c.G, c.B, ChunkMesher.WindowMark);

    /// <summary>A colour that always glows, like crystal and fire (see <see cref="ChunkMesher.GlowMark"/>).</summary>
    public static Color Glow(Color c) => new(c.R, c.G, c.B, ChunkMesher.GlowMark);

    /// <summary><paramref name="c"/> a shade lighter or darker by <paramref name="hash"/> (up to <paramref name="spread"/>), keeping its mark.</summary>
    public static Color Vary(Color c, uint hash, float spread = 0.08f)
    {
        float s = 1f + ((hash & 0xFF) / 255f - 0.5f) * 2f * spread;
        return new Color(Math.Min(c.R * s, 1f), Math.Min(c.G * s, 1f), Math.Min(c.B * s, 1f), c.A);
    }

    public static uint Hash(uint a, uint b)
    {
        uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u + (a << 6) + (a >> 2));
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12;
        return h;
    }

    // --- Faces ---------------------------------------------------------------------------------------------

    /// <summary>One triangle (blocks), wound to face <paramref name="outward"/>.</summary>
    public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color col)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        if (col.A >= 1f) col.A = LowPolyMesher.SmoothMark;
        float s = ChunkMesher.BlockSize;
        Out.Add(a * s, b * s, c * s, (-cross).Normalized(), col);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color col)
    {
        Tri(a, b, c, outward, col);
        Tri(a, c, d, outward, col);
    }

    /// <summary>A flat quad seen from both sides (a cloth, a sail).</summary>
    public void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
    {
        var n = (b - a).Cross(d - a);
        Quad(a, b, c, d, n, col);
        Quad(a, b, c, d, -n, col * 0.85f);
    }

    // --- Solids --------------------------------------------------------------------------------------------

    /// <summary>A box from <paramref name="min"/> to <paramref name="max"/>, without its bottom unless asked.</summary>
    public void Box(Vector3 min, Vector3 max, Color col, bool bottom = false)
    {
        Vector3 C(int i) => new((i & 1) == 0 ? min.X : max.X, (i & 4) == 0 ? min.Y : max.Y, (i & 2) == 0 ? min.Z : max.Z);
        Quad(C(1), C(3), C(7), C(5), Vector3.Right, col * 0.92f);
        Quad(C(0), C(2), C(6), C(4), Vector3.Left, col * 0.92f);
        Quad(C(2), C(3), C(7), C(6), Vector3.Back, col);
        Quad(C(0), C(1), C(5), C(4), Vector3.Forward, col * 0.85f);
        Quad(C(4), C(5), C(7), C(6), Vector3.Up, col * 1.08f);
        if (bottom) Quad(C(0), C(1), C(3), C(2), Vector3.Down, col * 0.7f);
    }

    /// <summary>A box at <paramref name="centre"/> with half-sizes <paramref name="half"/> along the axes of <paramref name="basis"/>.</summary>
    public void Block(Vector3 centre, Vector3 half, Basis basis, Color col)
    {
        Vector3 ax = basis.Column0 * half.X, ay = basis.Column1 * half.Y, az = basis.Column2 * half.Z;
        Vector3 C(int i) => centre + ((i & 1) == 0 ? -ax : ax) + ((i & 4) == 0 ? -ay : ay) + ((i & 2) == 0 ? -az : az);
        Quad(C(1), C(3), C(7), C(5), ax, col * 0.92f);
        Quad(C(0), C(2), C(6), C(4), -ax, col * 0.92f);
        Quad(C(2), C(3), C(7), C(6), az, col);
        Quad(C(0), C(1), C(5), C(4), -az, col * 0.85f);
        Quad(C(4), C(5), C(7), C(6), ay, col * 1.08f);
        Quad(C(0), C(1), C(3), C(2), -ay, col * 0.7f);
    }

    /// <summary>A square beam <paramref name="thick"/> across from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public void Beam(Vector3 a, Vector3 b, float thick, Color col)
    {
        var axis = b - a;
        float len = axis.Length();
        if (len < 1e-5f) return;
        var y = axis / len;
        var x = Math.Abs(y.Y) > 0.9f ? Vector3.Right : Vector3.Up.Cross(y).Normalized();
        var z = x.Cross(y).Normalized();
        Block((a + b) / 2, new Vector3(thick / 2, len / 2, thick / 2), new Basis(x, y, z), col);
    }

    /// <summary>An <paramref name="n"/>-sided rod of radius <paramref name="r"/> from <paramref name="a"/> to <paramref name="b"/>, with its ends.</summary>
    public void Rod(Vector3 a, Vector3 b, float r, int n, Color side, Color? ends = null, float rb = -1f)
    {
        var axis = b - a;
        float len = axis.Length();
        if (len < 1e-5f) return;
        var y = axis / len;
        var u = Math.Abs(y.Y) > 0.9f ? Vector3.Right : Vector3.Up.Cross(y).Normalized();
        var v = y.Cross(u).Normalized();
        if (rb < 0) rb = r;
        var end = ends ?? side * 1.1f;
        for (int k = 0; k < n; k++)
        {
            float t0 = Mathf.Tau * k / n, t1 = Mathf.Tau * (k + 1) / n;
            var d0 = u * Mathf.Cos(t0) + v * Mathf.Sin(t0);
            var d1 = u * Mathf.Cos(t1) + v * Mathf.Sin(t1);
            var mid = (d0 + d1).Normalized();
            Quad(a + d0 * r, a + d1 * r, b + d1 * rb, b + d0 * rb, mid, side * (0.86f + 0.14f * Mathf.Abs(mid.Y + mid.X * 0.5f)));
            Tri(a, a + d0 * r, a + d1 * r, -y, end);
            if (rb > 0) Tri(b, b + d0 * rb, b + d1 * rb, y, end);
        }
    }

    /// <summary>An upright cone (or pyramid, for few sides) on <paramref name="foot"/>.</summary>
    public void Cone(Vector3 foot, float r, float h, int n, Color col, float turn = 0f)
    {
        var top = foot + new Vector3(0, h, 0);
        for (int k = 0; k < n; k++)
        {
            float t0 = turn + Mathf.Tau * k / n, t1 = turn + Mathf.Tau * (k + 1) / n;
            var p0 = foot + new Vector3(Mathf.Cos(t0), 0, Mathf.Sin(t0)) * r;
            var p1 = foot + new Vector3(Mathf.Cos(t1), 0, Mathf.Sin(t1)) * r;
            var mid = new Vector3(Mathf.Cos((t0 + t1) / 2), r / Math.Max(h, 0.01f), Mathf.Sin((t0 + t1) / 2));
            Tri(p0, p1, top, mid, col * (0.88f + 0.12f * Mathf.Cos((t0 + t1) / 2 - 0.8f)));
        }
    }

    /// <summary>A heap of lumps (rocks, ore, coal) round <paramref name="foot"/>.</summary>
    public void Heap(Vector3 foot, float r, Color col, uint seed, int lumps = 7)
    {
        for (int k = 0; k < lumps; k++)
        {
            uint h = Hash(seed, (uint)k);
            float a = (h & 0xFFF) / 4096f * Mathf.Tau, d = (k == 0 ? 0f : 0.35f + ((h >> 12) & 0xFF) / 255f * 0.65f) * r;
            float size = r * (k == 0 ? 0.55f : 0.32f + ((h >> 20) & 0xF) / 15f * 0.15f);
            var p = foot + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            Cone(p, size, size * (k == 0 ? 1.3f : 1.0f), 5, Vary(col, h, 0.15f), a);
        }
    }

    // --- Props ---------------------------------------------------------------------------------------------

    public void Crate(Vector3 foot, float size, float turn, uint seed)
    {
        var basis = new Basis(Vector3.Up, turn);
        var col = Vary(WoodLight, seed, 0.1f);
        float h = size / 2;
        Block(foot + new Vector3(0, h, 0), new Vector3(h, h, h), basis, col);
        // Dark slats round the edges, a cross on two faces.
        float e = size * 0.08f;
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
            Block(foot + basis * new Vector3(sx * (h - e / 2 + 0.005f), h, sz * (h - e / 2 + 0.005f)), new Vector3(e / 2 + 0.006f, h + 0.004f, e / 2 + 0.006f), basis, WoodDark);
        Block(foot + new Vector3(0, size + 0.004f, 0), new Vector3(h * 0.9f, 0.006f, e / 2), basis, Wood);
        Block(foot + new Vector3(0, size + 0.004f, 0), new Vector3(e / 2, 0.006f, h * 0.9f), basis, Wood);
    }

    public void Barrel(Vector3 foot, float r, float h, uint seed)
    {
        var col = Vary(Wood, seed, 0.1f);
        Rod(foot, foot + new Vector3(0, h * 0.5f, 0), r * 0.88f, 8, col, col, r);
        Rod(foot + new Vector3(0, h * 0.5f, 0), foot + new Vector3(0, h, 0), r, 8, col, Vary(WoodLight, seed), r * 0.88f);
        foreach (float t in new[] { 0.18f, 0.82f })
            Rod(foot + new Vector3(0, h * t - 0.025f, 0), foot + new Vector3(0, h * t + 0.025f, 0), r * (0.93f + 0.07f * (1 - Math.Abs(t - 0.5f) * 2)) + 0.012f, 8, Iron);
    }

    public void Sack(Vector3 foot, float size, Color col, uint seed)
    {
        float turn = (seed & 0xFF) / 255f * Mathf.Pi;
        Block(foot + new Vector3(0, size * 0.35f, 0), new Vector3(size * 0.42f, size * 0.35f, size * 0.32f), new Basis(Vector3.Up, turn), Vary(col, seed));
        Cone(foot + new Vector3(0, size * 0.68f, 0), size * 0.22f, size * 0.3f, 5, Vary(col, seed) * 0.92f, turn);
    }

    /// <summary>Logs stacked along x (or z) in a pyramid of <paramref name="rows"/> rows, from <paramref name="foot"/>.</summary>
    public void Logs(Vector3 foot, float length, bool alongX, int rows, float r, uint seed)
    {
        var along = alongX ? Vector3.Right : Vector3.Back;
        var across = alongX ? Vector3.Back : Vector3.Right;
        for (int row = 0; row < rows; row++)
        for (int k = 0; k < rows - row; k++)
        {
            uint h = Hash(seed, (uint)(row * 17 + k));
            var c = foot + across * ((k - (rows - row - 1) / 2f) * r * 2.05f) + Vector3.Up * (r + row * r * 1.75f);
            float jut = ((h & 0xF) / 15f - 0.5f) * 0.12f;
            Rod(c - along * (length / 2 + jut), c + along * (length / 2 - jut), r, 6, Vary(Bark, h), Vary(Heartwood, h));
        }
    }

    /// <summary>A lantern hanging from <paramref name="hook"/>, glowing at night.</summary>
    public void Lantern(Vector3 hook, float size = 0.2f)
    {
        var top = hook - new Vector3(0, 0.08f, 0);
        Beam(hook, top, 0.02f, Iron);
        Cone(top - new Vector3(0, size * 0.35f, 0), size * 0.6f, size * 0.35f, 4, Iron, Mathf.Pi / 4);
        var glass = NightGlow(new Color(0.95f, 0.75f, 0.4f));
        Box(top - new Vector3(size * 0.35f, size * 1.25f, size * 0.35f), top + new Vector3(size * 0.35f, -size * 0.35f, size * 0.35f), glass, true);
        Box(top - new Vector3(size * 0.42f, size * 1.35f, size * 0.42f), top + new Vector3(size * 0.42f, -size * 1.22f, size * 0.42f), Iron, true);
    }

    /// <summary>A lantern on a post standing on <paramref name="foot"/>.</summary>
    public void LanternPost(Vector3 foot, float height = 1.7f)
    {
        Beam(foot, foot + new Vector3(0, height, 0), 0.1f, WoodDark);
        Beam(foot + new Vector3(0, height - 0.05f, 0), foot + new Vector3(0.35f, height - 0.05f, 0), 0.06f, WoodDark);
        Lantern(foot + new Vector3(0.3f, height - 0.08f, 0), 0.18f);
    }

    /// <summary>A banner on a crossbar pole standing on <paramref name="foot"/>, facing +z, in <paramref name="team"/>'s colour.</summary>
    public void BannerPole(Vector3 foot, float height, Color team, Color trim)
    {
        Rod(foot, foot + new Vector3(0, height + 0.15f, 0), 0.05f, 6, WoodDark);
        Cone(foot + new Vector3(0, height + 0.15f, 0), 0.07f, 0.16f, 4, Brass);
        float y = height - 0.05f;
        Beam(foot + new Vector3(-0.38f, y, 0.06f), foot + new Vector3(0.38f, y, 0.06f), 0.05f, WoodDark);
        Banner(foot + new Vector3(0, y - 0.04f, 0.09f), 0.62f, height * 0.62f, team, trim);
    }

    /// <summary>A cloth banner hanging from <paramref name="top"/> (its top middle), facing +z, with a swallowtail and a stripe.</summary>
    public void Banner(Vector3 top, float width, float length, Color team, Color trim)
    {
        float w = width / 2;
        var tl = top + new Vector3(-w, 0, 0);
        var tr = top + new Vector3(w, 0, 0);
        var bl = top + new Vector3(-w, -length, 0.02f);
        var br = top + new Vector3(w, -length, 0.02f);
        var notch = top + new Vector3(0, -length * 0.8f, 0.015f);
        var col = new Color(team.R, team.G, team.B);
        Sheet(tl, tr, br, notch, col);
        Sheet(tl, notch, bl, bl, col);
        Tri(tl, notch, bl, Vector3.Back, col);
        Tri(tl, notch, bl, Vector3.Forward, col * 0.85f);
        // A stripe of trim across the top and an emblem diamond.
        Box(top + new Vector3(-w, -0.14f, 0.005f), top + new Vector3(w, -0.08f, 0.02f), trim);
        var e = top + new Vector3(0, -length * 0.42f, 0.02f);
        float d = width * 0.22f;
        Quad(e + new Vector3(0, d, 0), e + new Vector3(d, 0, 0), e + new Vector3(0, -d, 0), e + new Vector3(-d, 0, 0), Vector3.Back, trim);
    }

    /// <summary>A flag flying from the top of a pole standing on <paramref name="foot"/>.</summary>
    public void Flagpole(Vector3 foot, float height, Color team)
    {
        Rod(foot, foot + new Vector3(0, height, 0), 0.045f, 6, WoodDark);
        var top = foot + new Vector3(0, height, 0);
        Rod(top, top + new Vector3(0, 0.08f, 0), 0.07f, 6, Brass);
        var col = new Color(team.R, team.G, team.B);
        var a = top + new Vector3(0, -0.06f, 0);
        var b = top + new Vector3(0, -0.6f, 0);
        var c = top + new Vector3(0.95f, -0.38f, 0.12f);
        var d = top + new Vector3(0.9f, -0.04f, 0.1f);
        var m = top + new Vector3(0.48f, -0.3f, -0.06f);
        Sheet(a, m, c, b, col);
        Sheet(a, d, c, m, col * 0.92f);
    }

    /// <summary>A stone step or slab from <paramref name="min"/> to <paramref name="max"/>.</summary>
    public void Slab(Vector3 min, Vector3 max, uint seed) => Box(min, max, Vary(Stone, seed, 0.06f));

    /// <summary>A brazier of fire on <paramref name="foot"/>.</summary>
    public void Brazier(Vector3 foot, float height = 0.9f)
    {
        foreach (int k in new[] { 0, 1, 2 })
        {
            float a = Mathf.Tau * k / 3;
            Beam(foot + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.2f, foot + new Vector3(0, height - 0.2f, 0), 0.04f, Iron);
        }
        var bowl = foot + new Vector3(0, height - 0.22f, 0);
        Rod(bowl, bowl + new Vector3(0, 0.18f, 0), 0.12f, 8, Iron, Iron, 0.24f);
        Cone(bowl + new Vector3(0, 0.12f, 0), 0.18f, 0.34f, 5, Glow(Ember));
        Cone(bowl + new Vector3(0.04f, 0.12f, 0.02f), 0.1f, 0.48f, 4, Glow(new Color(1f, 0.82f, 0.35f)), 0.7f);
    }

    /// <summary>A wagon wheel of radius <paramref name="r"/> standing at <paramref name="centre"/>, its face toward <paramref name="facing"/>.</summary>
    public void Wheel(Vector3 centre, float r, Vector3 facing, Color col)
    {
        var f = facing.Normalized();
        var u = Vector3.Up.Cross(f).Normalized();
        var v = f.Cross(u).Normalized();
        const int n = 10;
        for (int k = 0; k < n; k++)
        {
            float t0 = Mathf.Tau * k / n, t1 = Mathf.Tau * (k + 1) / n;
            var p0 = centre + (u * Mathf.Cos(t0) + v * Mathf.Sin(t0)) * r;
            var p1 = centre + (u * Mathf.Cos(t1) + v * Mathf.Sin(t1)) * r;
            Beam(p0, p1, 0.07f, col);
            if (k % 2 == 0) Beam(centre, p0, 0.035f, col * 0.9f);
        }
        Rod(centre - f * 0.06f, centre + f * 0.06f, 0.07f, 6, Iron);
    }

    /// <summary>A plank-topped trestle (a bench or a table) from <paramref name="a"/> to <paramref name="b"/> (its top's long middle line).</summary>
    public void Trestle(Vector3 a, Vector3 b, float width, Color top)
    {
        var along = (b - a).Normalized();
        var across = Vector3.Up.Cross(along).Normalized() * (width / 2);
        Block((a + b) / 2, new Vector3(width / 2, 0.035f, (b - a).Length() / 2), new Basis(across.Normalized(), Vector3.Up, along), top);
        foreach (var end in new[] { a + along * 0.12f, b - along * 0.12f })
        {
            Beam(end + across * 0.8f + Vector3.Down * 0.02f, new Vector3(end.X, 0, end.Z) + across * 1.1f + new Vector3(0, a.Y - end.Y, 0) * 0, 0.05f, WoodDark);
            Beam(end - across * 0.8f + Vector3.Down * 0.02f, new Vector3(end.X, 0, end.Z) - across * 1.1f, 0.05f, WoodDark);
        }
    }
}
