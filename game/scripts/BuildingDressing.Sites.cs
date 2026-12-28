using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// The scaffolding round a building going up, or round one being made into the next of its kind (see
/// <see cref="ConstructionRenderer"/>, which draws what moves: the hoist, the blocks being set, the scaffolding
/// coming down). Each people builds in its own way: the Settlers' timber poles lashed with rope; the Dwarves' and
/// the Deepfolk's iron frames clamped in brass, cut stone stacked by a brazier; the Elves' and the Fey's living
/// stems grown up round the work and leafing at the top; the Orcs' and the Reptilians' rough logs crossed and
/// lashed with hide, skulls on the corners; the Gravebound's bones with green lamps; the Kage's close-set bamboo.
/// Stakes and a line mark out the ground. A look only.
/// </summary>
public partial class BuildingDressing
{
    /// <summary>How each people's scaffolding looks (see <see cref="StyleOf"/>).</summary>
    public enum ScaffoldStyle : byte { Timber, Iron, Living, Lashed, Bone, Bamboo }

    /// <summary>How far out from the walls the scaffolding stands (blocks).</summary>
    public const float ScaffoldOff = 0.32f;

    private static readonly Color BambooCane = new(0.74f, 0.73f, 0.42f), BambooNode = new(0.5f, 0.52f, 0.28f),
        LivingStem = new(0.36f, 0.42f, 0.2f), LivingBoard = new(0.64f, 0.56f, 0.36f), BoneDark = new(0.26f, 0.23f, 0.21f),
        GraveGlow = new(0.45f, 1f, 0.55f), RoughLog = new(0.34f, 0.25f, 0.16f);

    /// <summary>The scaffolding style of <paramref name="owner"/>'s people.</summary>
    public static ScaffoldStyle StyleOf(Simulation sim, int owner)
    {
        if (owner < 0 || !ConstructionRenderer.On) return ScaffoldStyle.Timber;
        return sim.FactionOf(owner).Id switch
        {
            "dwarves" or "deepfolk" => ScaffoldStyle.Iron,
            "elves" or "fey" => ScaffoldStyle.Living,
            "orcs" or "reptilians" => ScaffoldStyle.Lashed,
            "gravebound" => ScaffoldStyle.Bone,
            "kage" => ScaffoldStyle.Bamboo,
            _ => ScaffoldStyle.Timber,
        };
    }

    /// <summary>A pole's colour in a style.</summary>
    public static Color PoleColour(ScaffoldStyle style, uint hash) => style switch
    {
        ScaffoldStyle.Iron => DressingKit.Vary(DressingKit.Iron, hash, 0.05f),
        ScaffoldStyle.Living => DressingKit.Vary(LivingStem, hash, 0.1f),
        ScaffoldStyle.Lashed => DressingKit.Vary(RoughLog, hash, 0.12f),
        ScaffoldStyle.Bone => DressingKit.Vary(DressingKit.Bone, hash, 0.05f),
        ScaffoldStyle.Bamboo => DressingKit.Vary(BambooCane, hash, 0.06f),
        _ => DressingKit.Vary(DressingKit.Bark, hash),
    };

    /// <summary>A board's colour in a style.</summary>
    public static Color BoardColour(ScaffoldStyle style, uint hash) => style switch
    {
        ScaffoldStyle.Iron => DressingKit.Vary(DressingKit.WoodDark, hash, 0.1f),
        ScaffoldStyle.Living => DressingKit.Vary(LivingBoard, hash, 0.1f),
        ScaffoldStyle.Lashed => DressingKit.Vary(DressingKit.Bark, hash, 0.14f),
        ScaffoldStyle.Bone => DressingKit.Vary(BoneDark, hash, 0.1f),
        ScaffoldStyle.Bamboo => DressingKit.Vary(DressingKit.Straw, hash, 0.08f),
        _ => DressingKit.Vary(DressingKit.Wood, hash, 0.12f),
    };

    /// <summary>A pole's half thickness in a style (blocks).</summary>
    public static float PoleRadius(ScaffoldStyle style) => style switch
    {
        ScaffoldStyle.Lashed => 0.075f,
        ScaffoldStyle.Living => 0.06f,
        ScaffoldStyle.Bamboo => 0.035f,
        ScaffoldStyle.Iron => 0.045f,
        _ => 0.05f,
    };

    /// <summary>
    /// Where the poles stand round a building <paramref name="w"/> by <paramref name="d"/> blocks, from its corner
    /// (x, z): every two blocks round the outside, every block for bamboo.
    /// </summary>
    public static List<Vector2> PolesOf(int w, int d, ScaffoldStyle style)
    {
        const float off = ScaffoldOff;
        int step = style == ScaffoldStyle.Bamboo ? 1 : 2;
        var poles = new List<Vector2>();
        for (int x = 0; x <= w; x += step)
        {
            float px = Math.Min(x, w) + (x == 0 ? -off : x >= w ? off : 0);
            poles.Add(new Vector2(px, -off));
            poles.Add(new Vector2(px, d + off));
        }
        for (int z = step; z < d; z += step)
        {
            poles.Add(new Vector2(-off, z));
            poles.Add(new Vector2(w + off, z));
        }
        if (w % step != 0)
        {
            poles.Add(new Vector2(w + off, -off));
            poles.Add(new Vector2(w + off, d + off));
        }
        return poles;
    }

    /// <summary>How many levels of scaffolding a site stands in: up to the work so far, as high as its walls.</summary>
    public static int SiteLevels(Building b)
    {
        var blocks = b.Shape.Blocks;
        if (b.Placed <= 0 || blocks.Count == 0) return 0;
        int top = blocks[Math.Min(b.Placed, blocks.Count) - 1].Y + 1;
        return top < 1 ? 0 : Math.Min(top, b.Def.WallHeight);
    }

    private static void Scaffold(Place p, Building b, Simulation sim) => Scaffold(p, SiteLevels(b), StyleOf(sim, b.Owner), true);

    /// <summary>
    /// Scaffolding round the building at <paramref name="p"/>, <paramref name="levels"/> high, in a people's style:
    /// poles round the outside, ledgers and boards at each level, braces up the sides, and with
    /// <paramref name="site"/> stakes and a line round the ground and the stuff waiting to go up.
    /// </summary>
    public static void Scaffold(Place p, int levels, ScaffoldStyle style, bool site)
    {
        if (levels < 1) return;
        float hgt = levels + 0.9f;
        const float off = ScaffoldOff;
        var k = p.K;
        float r = PoleRadius(style);
        var poles = PolesOf(p.W, p.D, style);
        int n = 0;
        foreach (var at in poles)
        {
            n++;
            var g = p.Ground(at.X, at.Y) ?? 0f;
            uint hash = p.Hash((int)(at.X * 7 + at.Y * 13));
            var c = PoleColour(style, hash);
            bool corner = (at.X < 0 || at.X > p.W) && (at.Y < 0 || at.Y > p.D);
            float top = hgt + (style == ScaffoldStyle.Lashed ? 0.35f : style == ScaffoldStyle.Living ? 0.2f : 0f);
            var foot = new Vector3(at.X, g, at.Y);
            var head = new Vector3(at.X, top, at.Y);
            switch (style)
            {
                case ScaffoldStyle.Iron:
                    k.Box(foot - new Vector3(r, 0, r), head + new Vector3(r, 0, r), c);
                    k.Box(foot - new Vector3(r * 2.2f, 0, r * 2.2f), foot + new Vector3(r * 2.2f, 0.08f, r * 2.2f), DressingKit.StoneDark);
                    break;
                case ScaffoldStyle.Living:
                    // A stem grown up, leaning a little and leafing at the top.
                    var lean = new Vector3(((hash >> 3) & 7) / 7f - 0.5f, 0, ((hash >> 7) & 7) / 7f - 0.5f) * 0.12f;
                    k.Rod(foot, head + lean, r, 5, c, null, r * 1.5f);
                    k.Heap(head + lean - new Vector3(0, 0.12f, 0), 0.22f, DressingKit.Vary(DressingKit.Leaf, hash), hash, 4);
                    break;
                case ScaffoldStyle.Bamboo:
                    k.Rod(foot, head, r, 4, c);
                    for (float y = g + 0.5f; y < top - 0.1f; y += 0.5f)
                        k.Box(new Vector3(at.X - r * 1.3f, y, at.Y - r * 1.3f), new Vector3(at.X + r * 1.3f, y + 0.04f, at.Y + r * 1.3f), BambooNode);
                    break;
                default:
                    k.Rod(foot, head, r, 5, c);
                    break;
            }
            // What tops the corners: a skull on an orc's, a green lamp on a Gravebound's.
            if (corner && style == ScaffoldStyle.Lashed)
            {
                k.Box(head + new Vector3(-0.1f, 0, -0.1f), head + new Vector3(0.1f, 0.17f, 0.1f), DressingKit.Bone);
                k.Box(head + new Vector3(-0.07f, 0.06f, -0.105f), head + new Vector3(-0.02f, 0.1f, 0.105f), DressingKit.Coal);
                k.Box(head + new Vector3(0.02f, 0.06f, -0.105f), head + new Vector3(0.07f, 0.1f, 0.105f), DressingKit.Coal);
            }
            else if (corner && style == ScaffoldStyle.Bone)
            {
                k.Box(head + new Vector3(-0.07f, 0, -0.07f), head + new Vector3(0.07f, 0.06f, 0.07f), DressingKit.Bone);
                k.Box(head + new Vector3(-0.05f, 0.06f, -0.05f), head + new Vector3(0.05f, 0.17f, 0.05f), DressingKit.Glow(GraveGlow));
            }
            else if (style == ScaffoldStyle.Bone)
                k.Box(head + new Vector3(-r * 1.6f, -0.02f, -r * 1.6f), head + new Vector3(r * 1.6f, 0.08f, r * 1.6f), DressingKit.Bone);
        }
        // Ledgers and boards at each level, with a clamp or a lashing where they meet the corners.
        for (int y = 1; y <= levels; y++)
        {
            float h = y - 0.05f;
            var c = BoardColour(style, p.Hash(100 + y));
            float bw = style == ScaffoldStyle.Bamboo ? 0.1f : 0.14f;
            float th = style == ScaffoldStyle.Lashed ? 0.08f : 0.05f;
            k.Box(new Vector3(-off - bw, h, -off - bw), new Vector3(p.W + off + bw, h + th, -off + bw), c);
            k.Box(new Vector3(-off - bw, h, p.D + off - bw), new Vector3(p.W + off + bw, h + th, p.D + off + bw), c);
            k.Box(new Vector3(-off - bw, h, -off), new Vector3(-off + bw, h + th, p.D + off), c);
            k.Box(new Vector3(p.W + off - bw, h, -off), new Vector3(p.W + off + bw, h + th, p.D + off), c);
            var tie = style switch
            {
                ScaffoldStyle.Iron => DressingKit.Brass,
                ScaffoldStyle.Lashed => DressingKit.Hide,
                ScaffoldStyle.Living => DressingKit.LeafDark,
                ScaffoldStyle.Bone => DressingKit.Bone,
                _ => DressingKit.Rope,
            };
            if (ConstructionRenderer.On)
                foreach (var (cx, cz) in new[] { (-off, -off), (p.W + off, -off), (-off, p.D + off), (p.W + off, p.D + off) })
                    k.Box(new Vector3(cx - r * 1.7f, h - 0.1f, cz - r * 1.7f), new Vector3(cx + r * 1.7f, h + th + 0.04f, cz + r * 1.7f), tie);
        }
        // Braces up the sides: one slant each side, or a lashed cross in every bay of an orc's.
        var brace = style == ScaffoldStyle.Living ? DressingKit.LeafDark : PoleColour(style, p.Hash(5));
        float reach = Math.Min(p.W, levels + 1f);
        k.Beam(new Vector3(-off, 0.1f, -off - 0.05f), new Vector3(reach - off, hgt - 0.2f, -off - 0.05f), 0.06f, brace);
        k.Beam(new Vector3(p.W + off, 0.1f, p.D + off + 0.05f), new Vector3(p.W - reach + off, hgt - 0.2f, p.D + off + 0.05f), 0.06f, brace);
        if (style == ScaffoldStyle.Lashed)
        {
            float rz = Math.Min(p.D, levels + 1f);
            k.Beam(new Vector3(reach - off, 0.1f, -off - 0.05f), new Vector3(-off, hgt - 0.2f, -off - 0.05f), 0.07f, brace);
            k.Beam(new Vector3(-off - 0.05f, 0.1f, -off), new Vector3(-off - 0.05f, hgt - 0.2f, rz - off), 0.07f, brace);
            k.Beam(new Vector3(-off - 0.05f, 0.1f, rz - off), new Vector3(-off - 0.05f, hgt - 0.2f, -off), 0.07f, brace);
        }
        if (!site) return;
        if (ConstructionRenderer.On) Stakes(p);
        Piles(p, style);
    }

    /// <summary>Stakes at the corners of a site and a line between them, marking out the ground.</summary>
    private static void Stakes(Place p)
    {
        const float off = ScaffoldOff;
        var k = p.K;
        // Stakes at the corners and a line between them, marking out the ground.
        const float so = off + 0.55f;
        var stakes = new[] { new Vector2(-so, -so), new Vector2(p.W + so, -so), new Vector2(p.W + so, p.D + so), new Vector2(-so, p.D + so) };
        var tops = new Vector3[4];
        for (int s = 0; s < 4; s++)
        {
            var g = p.Ground(stakes[s].X, stakes[s].Y);
            if (g == null) { tops[s] = new Vector3(float.NaN, 0, 0); continue; }
            var foot = new Vector3(stakes[s].X, g.Value, stakes[s].Y);
            k.Box(foot - new Vector3(0.04f, 0, 0.04f), foot + new Vector3(0.04f, 0.42f, 0.04f), DressingKit.WoodLight);
            k.Box(foot + new Vector3(-0.05f, 0.34f, -0.05f), foot + new Vector3(0.05f, 0.4f, 0.05f), p.Team);
            tops[s] = foot + new Vector3(0, 0.32f, 0);
        }
        for (int s = 0; s < 4; s++)
        {
            var a = tops[s];
            var c2 = tops[(s + 1) % 4];
            if (float.IsNaN(a.X) || float.IsNaN(c2.X)) continue;
            k.Beam(a, c2, 0.012f, DressingKit.Canvas);
        }
    }

    /// <summary>What waits to go up, by a site.</summary>
    private static void Piles(Place p, ScaffoldStyle style)
    {
        var k = p.K;
        // What waits to go up, by the site.
        switch (style)
        {
            case ScaffoldStyle.Iron:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var slabs))
                {
                    k.Slab(slabs + new Vector3(-0.35f, 0, -0.3f), slabs + new Vector3(0.35f, 0.22f, 0.3f), p.Hash(7));
                    k.Slab(slabs + new Vector3(-0.3f, 0.22f, -0.25f), slabs + new Vector3(0.25f, 0.42f, 0.2f), p.Hash(9));
                }
                if (p.Foot(-0.9f, p.D * 0.6f, out var fire)) k.Brazier(fire, 0.7f);
                break;
            case ScaffoldStyle.Living:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var cut)) k.Logs(cut, 1.2f, false, 2, 0.09f, p.Hash(7));
                if (p.Foot(-0.8f, p.D * 0.6f, out var leaves)) k.Heap(leaves, 0.35f, DressingKit.Leaf, p.Hash(8), 5);
                break;
            case ScaffoldStyle.Lashed:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var logs)) k.Logs(logs, 1.4f, false, 2, 0.12f, p.Hash(7));
                if (p.Foot(-0.8f, p.D * 0.6f, out var hides)) k.Sack(hides, 0.4f, DressingKit.Hide, p.Hash(8));
                break;
            case ScaffoldStyle.Bone:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var bones)) k.Heap(bones, 0.35f, DressingKit.Bone, p.Hash(7), 6);
                if (p.Foot(-0.8f, p.D * 0.6f, out var stones)) k.Heap(stones, 0.35f, DressingKit.StoneDark, p.Hash(8), 5);
                break;
            case ScaffoldStyle.Bamboo:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var canes)) k.Logs(canes, 1.5f, false, 2, 0.05f, p.Hash(7));
                if (p.Foot(-0.8f, p.D * 0.6f, out var crate)) k.Crate(crate, 0.45f, 0.3f, p.Hash(8));
                break;
            default:
                if (p.Foot(p.W + 0.9f, p.D * 0.3f, out var pile)) k.Logs(pile, 1.3f, false, 2, 0.1f, p.Hash(7));
                if (p.Foot(-0.8f, p.D * 0.6f, out var heap)) k.Heap(heap, 0.35f, DressingKit.Stone, p.Hash(8), 5);
                break;
        }
    }

    /// <summary>
    /// Where the hoist stands by the building at <paramref name="p"/> (blocks from its corner): off the middle of
    /// its +x side, or of its -x side if there is no ground there, with <paramref name="side"/> the way out from the
    /// wall (+1 or -1). False if there is ground on neither side.
    /// </summary>
    public static bool HoistAt(Place p, out Vector3 mast, out int side)
    {
        float mz = p.D * 0.5f + 0.5f;
        float right = p.W + ScaffoldOff + 0.75f, left = -ScaffoldOff - 0.75f;
        if (p.Foot(right, mz, out mast)) { side = 1; return true; }
        if (p.Foot(left, mz, out mast)) { side = -1; return true; }
        side = 0;
        return false;
    }

    // --- Settling: a model drawn for the first time squashes and springs back, as if it had just dropped into place.

    private static float _clock;

    /// <summary>The game's time in seconds, which settling goes by (set by <see cref="ConstructionRenderer"/>).</summary>
    public static float Clock { set => _clock = value; }
    private static readonly Dictionary<int, (float Start, float Strength)> _settle = new();

    /// <summary>Seconds a settle takes.</summary>
    private const float SettleTime = 0.75f;

    /// <summary>The model of building <paramref name="id"/>, when next drawn, settles into place (1 a site finished, more a new tier).</summary>
    public static void Settle(int id, float strength)
    {
        // Those never drawn since (out of sight) are let go.
        if (_settle.Count > 32)
        {
            var stale = new List<int>();
            foreach (var (k, v) in _settle) if (_clock - v.Start > SettleTime * 2f) stale.Add(k);
            foreach (var k in stale) _settle.Remove(k);
        }
        _settle[id] = (_clock, strength);
    }

    /// <summary>For <c>print</c>: buildings settling now.</summary>
    public static int Settling => _settle.Count;

    private void StepSettle(float delta, Building b, Dressed d, bool modelled)
    {
        if (_settle.Count == 0 || !_settle.TryGetValue(b.Id, out var s)) return;
        float t = (_clock - s.Start) / SettleTime;
        var pos = new Vector3(b.X, b.Y, b.Z) * ChunkMesher.BlockSize;
        if (d.Mesh == null || !modelled || d.Cut != null || t >= 1f)
        {
            if (d.Mesh != null) d.Mesh.Transform = new Transform3D(Basis.Identity, pos);
            if (t >= 1f || d.Mesh == null) _settle.Remove(b.Id);
            return;
        }
        // Squashed down first, then a damped spring back up through a little stretch.
        float a = Math.Max(0f, t);
        float sy = 1f - 0.09f * s.Strength * MathF.Sin(a * 3f * MathF.PI) * (1f - a) * (1f - a);
        float sx = 1f + 0.5f * (1f - sy);
        var basis = Basis.FromScale(new Vector3(sx, sy, sx));
        var centre = new Vector3(b.Def.SizeX * 0.5f, 0, b.Def.SizeZ * 0.5f) * ChunkMesher.BlockSize;
        d.Mesh.Transform = new Transform3D(basis, pos + centre - basis * centre);
    }
}
