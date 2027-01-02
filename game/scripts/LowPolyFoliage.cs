using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Meshing;

namespace Rts.Game;

/// <summary>
/// Trees, bushes and the plants and stones on the ground in the low-poly look (see
/// <see cref="ChunkRenderer.LowPoly"/>), to go with the smoothed land of <see cref="LowPolyMesher"/>. A look
/// only: the rules still run on whole blocks, and nothing here stands in anyone's way.
///
/// Trees: trunks are six-sided posts through their blocks, flared at the foot and tapered at the top; crowns
/// are a few big faceted clumps of leaves, one for each 4-block cell of the world the leaves fill, as wide as
/// they spread (pines as stacked cones), so no block of a crown shows. Giant mushrooms keep a smoothed surface
/// over their blocks (surface nets, as the ground is). However the blocks are cut, felled or grown, the tree's
/// shape follows.
///
/// On the ground: tufts of grass in meadows and thinner grass between, patches of flowers, pebbles and the odd
/// boulder on rock, sand and scree, reeds on the shore and in the mud, all fixed by their place in the world
/// (so chunks meet without seams and the land looks the same every time it is drawn). Berry bushes and herb
/// plants, which are blocks the rules know, are drawn as a leafy mound with berries and a clump of pale
/// leaves with white flowers.
///
/// Grass, flowers, reeds and bushes sway at their tips in the wind (<see cref="GrassMark"/>, the sway in UV.x);
/// crowns sway as leaves do and turn see-through over units (<see cref="SmoothLeafMark"/>).
///
/// Thread-safe (thread-static buffers) and touches no Godot objects but plain structs.
/// </summary>
public static class LowPolyFoliage
{
    /// <summary>Draw trees, bushes and ground cover in this look. Off: trees and bushes as voxels, bare ground.</summary>
    public static bool On = true;

    /// <summary>
    /// The mark (see <see cref="ChunkMesher.FineMark"/>) of grass, flowers, reeds and bushes: flat-shaded, swaying
    /// in the wind by how far up they are (UV.x: 0 at the foot, 1 at the tip).
    /// </summary>
    public const float GrassMark = 0.21875f;

    /// <summary>The mark of low-poly leaves: flat-shaded, swaying, see-through over units, as leaves are.</summary>
    public const float SmoothLeafMark = 0.28125f;

    private const int S = VoxelWorld.ChunkSize, P = VoxelWorld.PaddedSize, C = S + 1;

    /// <summary>Blocks drawn as low-poly trees: trunks and crowns (not the dusk tree, orchards or charred stumps).</summary>
    public static bool IsTree(BlockType t) => BlockInfo.IsTrunk(t) || BlockInfo.IsLeaves(t) && t != BlockType.DuskLeaves;

    /// <summary>Blocks drawn here in place of their voxels: trees, berry bushes and herbs.</summary>
    public static bool Replaces(BlockType t) => On && (IsTree(t) || BlockInfo.IsBush(t) || t is BlockType.Orchard or BlockType.TreeRubble);

    [ThreadStatic] private static bool[]? _solid;
    [ThreadStatic] private static Vector3[]? _cell;

    private static int Pad(int x, int y, int z) => ((y + 1) * P + (z + 1)) * P + (x + 1);
    private static int Cell(int x, int y, int z) => ((y + 1) * C + (z + 1)) * C + (x + 1);

    // ---------------------------------------------------------------------------------------------- trees

    /// <summary>
    /// Which part of a tree an axe went through is drawn: all of it while it stands; once it has come down, the tree
    /// that fell (from where the axe landed up) or the stump it left (up to there), each with the pale wood of the
    /// break across it.
    /// </summary>
    public enum CutPart { Whole, Fallen, Stump }

    /// <summary>
    /// Appends the trees of chunk (cx, cy, cz) from its padded copy: chunk-local metres, UV.x for sway. With
    /// <paramref name="broken"/> (a tree that came down: see <see cref="TreeCuts.Felled"/>) only
    /// <paramref name="part"/> of that tree is drawn; a <see cref="CutPart.Stump"/> is drawn alone.
    /// </summary>
    public static void BuildTrees(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles output,
        CutPart part = CutPart.Whole, TreeCuts.Notch? broken = null)
    {
        if (!On) return;
        if (broken == null) part = CutPart.Whole;
        Trunks(padded, cx, cy, cz, output, part, broken);
        if (part == CutPart.Stump)
        {
            Splinters(padded, cx, cy, cz, output, broken!);
            return;
        }
        Crowns(padded, cx, cy, cz, output);
        Orchards(padded, cx, cy, cz, output);
        Logs(padded, cx, cy, cz, output);
        // Giant mushrooms keep the smoothed shape of their blocks: a cap is not a clump of leaves.
        Nets(padded, cx, cy, cz, trunks: true, output);
        Nets(padded, cx, cy, cz, trunks: false, output);
    }

    private static bool Part(BlockType t, bool trunks) => trunks ? t == BlockType.MushroomStem : t == BlockType.MushroomCap;

    /// <summary>Wood drawn as a round post (not a giant mushroom's stem).</summary>
    private static bool IsWood(BlockType t) => BlockInfo.IsTrunk(t) && t != BlockType.MushroomStem;

    /// <summary>Leaves drawn as clumps (not a giant mushroom's cap).</summary>
    internal static bool IsCrown(BlockType t) => IsTree(t) && !BlockInfo.IsTrunk(t) && t != BlockType.MushroomCap;

    /// <summary>Blocks a side of the cells a crown is gathered in: each cell with leaves in it is one clump.</summary>
    internal const int Clump = 4;
    /// <summary>The fewest leaves in a cell that are drawn at all.</summary>
    internal const int LeastLeaves = 3;

    /// <summary>
    /// Trunks and branches: a six-sided post through each block of wood, its rings shared with the blocks above
    /// and below (by their place in the world), slimmer than the block, flared at the foot and tapered at the top.
    /// Wood with wood beside it on its own level (a thick trunk) is drawn fatter, so the posts close up into one.
    /// </summary>
    private static void Trunks(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles o, CutPart part, TreeCuts.Notch? broken)
    {
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            var b = padded[Pad(x, y, z)];
            if (!IsWood(b)) continue;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            // Of a tree that broke at its cut: the stump is its trunk up to the cut, the fallen tree the rest.
            bool ofBroken = broken != null && wx >= broken.X0 && wx < broken.X0 + broken.Size && wz >= broken.Z0 && wz < broken.Z0 + broken.Size;
            if (part == CutPart.Stump ? !ofBroken || wy > broken!.High : part == CutPart.Fallen && ofBroken && wy < broken!.Low) continue;
            bool up = BlockInfo.IsTrunk(padded[Pad(x, y + 1, z)]), down = BlockInfo.IsTrunk(padded[Pad(x, y - 1, z)]);
            bool ex = IsWood(padded[Pad(x + 1, y, z)]) || IsWood(padded[Pad(x - 1, y, z)]);
            bool ez = IsWood(padded[Pad(x, y, z + 1)]) || IsWood(padded[Pad(x, y, z - 1)]);
            float r = TrunkRadius(b);
            uint col = LowPolyMesher.Hash(wx, 0x51D, wz);
            float spin = (col & 0xFFF) / 4096f * Mathf.Tau;
            if (!up && !down && (ex || ez))
            {
                // A branch: a post along it, from this block's middle out to the wood beside it.
                bool alongX = ex;
                var mid = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
                var half = alongX ? new Vector3(0.5f, 0, 0) : new Vector3(0, 0, 0.5f);
                Post(o, mid - half, mid + half, r * 0.6f, r * 0.6f, spin, b, LowPolyMesher.Hash(wx, wy, wz), capA: false, capB: false);
                continue;
            }
            bool thick = ex || ez;
            float rr = thick ? ThickRadius : r;
            var a = Ring(x, y, z, wx, wy, wz);
            var c = Ring(x, y + 1, z, wx, wy + 1, wz);
            float ra = down ? rr : rr * 1.45f;
            float rb = up ? rr : rr * 0.7f;
            uint h = LowPolyMesher.Hash(wx, wy, wz);
            // The cuts in it: a standing tree's by its place, a broken one's its own (the tree is gone from its place by then).
            var cutting = part == CutPart.Whole ? TreeCuts.At(wx, wy, wz) : ofBroken && wy >= broken!.Low && wy <= broken.High ? broken : null;
            if (up && cutting is { } notch && notch.Cuts is { Length: > 0 } cuts)
            {
                // An axe has been at it: the post with the cuts taken out of it.
                var origin = new Vector3(wx0, wy0, wz0);
                Notched(o, a, c, ra, rb, spin, b, h, notch, cuts, origin, rr, filler: false, part);
                // The posts of a thick trunk leave a hollow where four of them meet, which a deep cut would open: filled.
                if (wx > notch.X0 && wz > notch.Z0)
                    Notched(o, new Vector3(x, y, z), new Vector3(x, y + 1, z), 0.45f, 0.45f, spin, b, h, notch, cuts, origin, rr, filler: true, part);
                continue;
            }
            Post(o, a, c, ra, rb, spin, b, h, capA: false, capB: !up);
        }
    }

    /// <summary>A flat face of a solid being cut: its corners in order round it, and what it is (<see cref="Hidden"/>, a side of the post, or from <see cref="CutFace"/> a cut).</summary>
    private sealed class Face
    {
        public readonly List<Vector3> Corners = new(8);
        public int What;
    }

    private const int Hidden = -1, CutFace = 16, Torn = 32;

    /// <summary>How thick a trunk one block across is drawn (half of it, blocks), and one of several blocks' each post.</summary>
    private static float TrunkRadius(BlockType wood) => wood switch { BlockType.PineWood => 0.27f, BlockType.BirchWood => 0.23f, _ => 0.3f };
    private const float ThickRadius = 0.62f;

    /// <summary>A cut trunk's half-width along one of the four sides (blocks): what a tree that falls that way turns on the edge of.</summary>
    public static float HalfWidth(TreeCuts.Notch notch, BlockType wood) => notch.Size > 1 ? ThickRadius + (notch.Size - 1) * 0.5f : TrunkRadius(wood);

    /// <summary>
    /// The post of <see cref="Post"/> for a block of a trunk with cuts in it (see <see cref="TreeCuts"/>): each cut
    /// a notch of two flat faces of pale wood, the lower from the bark up and in to its inmost edge at the height
    /// the axe lands, the upper from there up and out to the bark again. The post is split at that height and each
    /// half has what the cuts take away from it sliced off, plane by plane; the faces between the halves, and
    /// between this block and those above and below, are cut alike on both sides and never seen. A
    /// <paramref name="filler"/> is only its cut faces (the rest of it is inside the posts round it). Of a tree that
    /// has come down only one half is drawn (<paramref name="part"/>), and the face between the halves, what the
    /// cuts left of it, is the pale wood that tore.
    /// </summary>
    private static void Notched(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, float ra, float rb, float spin, BlockType wood, uint h,
        TreeCuts.Notch notch, TreeCuts.Cut[] cuts, Vector3 origin, float rr, bool filler, CutPart part)
    {
        float apex = notch.Apex - origin.Y, cx = notch.CentreX - origin.X, cz = notch.CentreZ - origin.Z;
        for (int half = 0; half < 2; half++)
        {
            bool upper = half == 1;
            if (part == (upper ? CutPart.Stump : CutPart.Fallen)) continue;
            var faces = PostFaces(a, b, ra, rb, spin);
            Slice(faces, new Vector3(0, upper ? -1 : 1, 0), upper ? apex : -apex, part == CutPart.Whole ? Hidden : Torn);
            for (int k = 0; k < cuts.Length && faces.Count > 0; k++)
            {
                var cut = cuts[k];
                // The trunk's half-width on the cut's side: a thick trunk's posts stand half a block and more off its middle.
                float reach = rr + (notch.Size - 1) * 0.5f * (Mathf.Abs(cut.DirX) + Mathf.Abs(cut.DirZ));
                float depth = cut.Depth * reach, low = apex - TreeCuts.Below * cut.Open, high = apex + (1f - TreeCuts.Below) * cut.Open;
                float along = -(cut.DirX * cx + cut.DirZ * cz) - reach;
                // Kept: no further out on the cut's side than the bark where the cut starts, and that less its depth at the inmost edge.
                if (upper) Slice(faces, new Vector3(cut.DirX, -depth / (high - apex), cut.DirZ), along + depth * high / (high - apex), CutFace + 2 * k + 1);
                else Slice(faces, new Vector3(cut.DirX, depth / (apex - low), cut.DirZ), along - depth * low / (apex - low), CutFace + 2 * k);
            }
            if (faces.Count == 0) continue;
            var inside = Vector3.Zero;
            int corners = 0;
            foreach (var f in faces)
            foreach (var p in f.Corners)
            {
                inside += p;
                corners++;
            }
            inside /= corners;
            foreach (var f in faces)
            {
                if (f.What == Hidden || filler && f.What < CutFace) continue;
                bool pale = f.What >= CutFace;
                // A cut's face is one shade all the way across a thick trunk's posts; bark keeps the shade of its side of the post.
                uint hf = pale ? LowPolyMesher.Hash(notch.X0, 0xC07 + f.What, notch.Z0) : h * 0x9E3779B1u + (uint)f.What * 0x85EBCA6Bu;
                for (int i = 1; i + 1 < f.Corners.Count; i++)
                    WoodTri(o, f.Corners[0], f.Corners[i], f.Corners[i + 1], inside, wood, hf, pale);
            }
        }
    }

    /// <summary>
    /// The splinters standing on a stump where the last of the wood tore as the tree went over: on what the cuts
    /// left of the trunk at the height the axe landed. Drawn by the chunk the trunk's corner is in.
    /// </summary>
    private static void Splinters(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles o, TreeCuts.Notch notch)
    {
        int x = notch.X0 - cx * S, y = (int)Mathf.Floor(notch.Apex) - cy * S, z = notch.Z0 - cz * S;
        if (x < 0 || y < 0 || z < 0 || x >= S || y >= S || z >= S) return;
        var wood = padded[Pad(x, y, z)];
        var cuts = notch.Cuts;
        if (!IsWood(wood) || cuts.Length == 0) return;
        float rr = notch.Size > 1 ? ThickRadius : TrunkRadius(wood), wide = notch.Size * 0.5f + rr, size = 0.5f + 0.5f * notch.Size;
        var middle = new Vector3(notch.CentreX - cx * S, notch.Apex - cy * S, notch.CentreZ - cz * S);
        var rng = new Rng(LowPolyMesher.Hash(notch.X0, 0x5B1, notch.Z0));
        Span<Vector3> foot = stackalloc Vector3[3];
        for (int tries = 0, made = 0; tries < 120 && made < 3 + 2 * notch.Size; tries++)
        {
            float px = rng.Range(-wide, wide), pz = rng.Range(-wide, wide);
            // On the wood that was left: clear of every cut, and inside the trunk.
            bool left = false;
            for (int k = 0; k < notch.Size * notch.Size && !left; k++)
            {
                float ox = px - (k % notch.Size + 0.5f - notch.Size * 0.5f), oz = pz - (k / notch.Size + 0.5f - notch.Size * 0.5f);
                left = ox * ox + oz * oz < rr * rr * 0.6f;
            }
            foreach (var cut in cuts)
            {
                float reach = rr + (notch.Size - 1) * 0.5f * (Mathf.Abs(cut.DirX) + Mathf.Abs(cut.DirZ));
                if (cut.DirX * px + cut.DirZ * pz > reach * (1f - cut.Depth) - 0.03f) left = false;
            }
            if (!left) continue;
            made++;
            float r = rng.Range(0.035f, 0.075f) * size, tall = rng.Range(0.1f, 0.34f) * size, spin = rng.Next() * Mathf.Tau;
            var at = middle + new Vector3(px, -0.02f, pz);
            var tip = at + new Vector3(rng.Range(-0.05f, 0.05f) * size, tall, rng.Range(-0.05f, 0.05f) * size);
            for (int k = 0; k < 3; k++)
                foot[k] = at + new Vector3(Mathf.Cos(spin + k * Mathf.Tau / 3), 0, Mathf.Sin(spin + k * Mathf.Tau / 3)) * r;
            uint h = LowPolyMesher.Hash(notch.X0 + made, 0x5B2, notch.Z0);
            for (int k = 0; k < 3; k++)
                WoodTri(o, foot[k], foot[(k + 1) % 3], tip, at + new Vector3(0, tall * 0.3f, 0), wood, h + (uint)k * 0x9E3779B1u, cut: true);
        }
    }

    /// <summary>The post of <see cref="Post"/> as a closed solid: its six sides (numbered as there), its foot and its top (hidden).</summary>
    private static List<Face> PostFaces(Vector3 a, Vector3 b, float ra, float rb, float spin)
    {
        const int n = 6;
        var axis = (b - a).Normalized();
        var side = Mathf.Abs(axis.Y) > 0.9f ? Vector3.Right : Vector3.Up;
        var u = axis.Cross(side).Normalized();
        var v = axis.Cross(u);
        Span<Vector3> pa = stackalloc Vector3[n];
        Span<Vector3> pb = stackalloc Vector3[n];
        for (int k = 0; k < n; k++)
        {
            float ang = spin + k * Mathf.Tau / n;
            var d = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
            pa[k] = a + d * ra;
            pb[k] = b + d * rb;
        }
        var faces = new List<Face>(n + 2);
        var foot = new Face { What = Hidden };
        var top = new Face { What = Hidden };
        for (int k = 0; k < n; k++)
        {
            int j = (k + 1) % n;
            var f = new Face { What = k };
            f.Corners.Add(pa[k]);
            f.Corners.Add(pa[j]);
            f.Corners.Add(pb[j]);
            f.Corners.Add(pb[k]);
            faces.Add(f);
            foot.Corners.Add(pa[k]);
            top.Corners.Add(pb[k]);
        }
        faces.Add(foot);
        faces.Add(top);
        return faces;
    }

    /// <summary>
    /// Slices a convex solid, keeping the part where <paramref name="normal"/> . p + <paramref name="offset"/> is
    /// not above zero: each face is cut back to the plane, and the hole the plane leaves is closed with a new face,
    /// marked <paramref name="what"/>. Nothing left of it empties <paramref name="faces"/>.
    /// </summary>
    private static void Slice(List<Face> faces, Vector3 normal, float offset, int what)
    {
        const float eps = 1e-5f;
        List<Vector3>? rim = null;
        var kept = new List<Vector3>(12);
        for (int f = faces.Count - 1; f >= 0; f--)
        {
            var corners = faces[f].Corners;
            bool cut = false;
            foreach (var p in corners)
                if (normal.Dot(p) + offset > eps) { cut = true; break; }
            if (!cut) continue;
            kept.Clear();
            for (int i = 0; i < corners.Count; i++)
            {
                Vector3 p = corners[i], q = corners[(i + 1) % corners.Count];
                float dp = normal.Dot(p) + offset, dq = normal.Dot(q) + offset;
                if (dp <= eps) kept.Add(p);
                if (dp <= eps != dq <= eps)
                {
                    var on = p.Lerp(q, dp / (dp - dq));
                    kept.Add(on);
                    (rim ??= new List<Vector3>(12)).Add(on);
                }
            }
            if (kept.Count < 3) faces.RemoveAt(f);
            else
            {
                corners.Clear();
                corners.AddRange(kept);
            }
        }
        if (rim == null) return;
        // The new face: the points the plane cut the edges at, each found twice (an edge has two faces), in order round their middle.
        for (int i = rim.Count - 1; i > 0; i--)
        for (int j = 0; j < i; j++)
            if (rim[i].DistanceSquaredTo(rim[j]) < 1e-8f) { rim.RemoveAt(i); break; }
        if (rim.Count < 3) return;
        var middle = Vector3.Zero;
        foreach (var p in rim) middle += p;
        middle /= rim.Count;
        var across = normal.Normalized();
        var e1 = (rim[0] - middle).Normalized();
        var e2 = across.Cross(e1);
        rim.Sort((p, q) => Mathf.Atan2((p - middle).Dot(e2), (p - middle).Dot(e1)).CompareTo(Mathf.Atan2((q - middle).Dot(e2), (q - middle).Dot(e1))));
        var face = new Face { What = what };
        face.Corners.AddRange(rim);
        faces.Add(face);
    }

    /// <summary>The middle of a trunk's ring at the foot of block level <paramref name="y"/>: off the block's middle a little, by its place.</summary>
    private static Vector3 Ring(int x, int y, int z, int wx, int wy, int wz)
    {
        uint h = LowPolyMesher.Hash(wx, wy ^ 0x2B7, wz);
        return new Vector3(x + 0.5f + ((h & 0xFF) / 255f - 0.5f) * 0.12f, y, z + 0.5f + ((h >> 8 & 0xFF) / 255f - 0.5f) * 0.12f);
    }

    /// <summary>A six-sided post from <paramref name="a"/> (radius <paramref name="ra"/>) to <paramref name="b"/> (radius <paramref name="rb"/>).</summary>
    private static void Post(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, float ra, float rb, float spin, BlockType wood, uint h, bool capA, bool capB)
    {
        const int n = 6;
        var axis = (b - a).Normalized();
        var side = Mathf.Abs(axis.Y) > 0.9f ? Vector3.Right : Vector3.Up;
        var u = axis.Cross(side).Normalized();
        var v = axis.Cross(u);
        Span<Vector3> pa = stackalloc Vector3[n];
        Span<Vector3> pb = stackalloc Vector3[n];
        for (int k = 0; k < n; k++)
        {
            float ang = spin + k * Mathf.Tau / n;
            var d = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
            pa[k] = a + d * ra;
            pb[k] = b + d * rb;
        }
        var mid = (a + b) * 0.5f;
        for (int k = 0; k < n; k++)
        {
            int j = (k + 1) % n;
            uint hk = h * 0x9E3779B1u + (uint)k * 0x85EBCA6Bu;
            WoodTri(o, pa[k], pa[j], pb[j], mid, wood, hk);
            WoodTri(o, pa[k], pb[j], pb[k], mid, wood, hk);
            if (capB) WoodTri(o, pb[k], pb[j], b + axis * rb * 0.4f, mid, wood, hk ^ 0x77u);
            if (capA) WoodTri(o, pa[j], pa[k], a - axis * ra * 0.4f, mid, wood, hk ^ 0x99u);
        }
    }

    private static void WoodTri(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 inside, BlockType wood, uint h, bool cut = false)
    {
        var outward = Out(inside, a, b, c);
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        var normal = (-cross).Normalized();
        float s = ChunkMesher.BlockSize;
        // Bark all over: the pale cut face is for stumps and an axe's cut, not the tip of a living tree.
        o.Add(a * s, b * s, c * s, normal, BarkColour(wood, cut ? 1f : Mathf.Min(normal.Y, 0.5f), h), 0, 0, 0);
    }

    /// <summary>
    /// Crowns: the leaves of each <see cref="Clump"/>-block cell of the world drawn as one big, faceted clump
    /// round their middle, as wide as they spread, so a crown reads as a few soft heaps of leaves and not as the
    /// blocks it is made of. Pine needles are drawn as a cone instead, so pines stand as stacked spires.
    /// The cells line up with the chunks, so each clump is drawn by exactly one chunk.
    /// </summary>
    private static void Crowns(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles o)
    {
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        Span<int> kinds = stackalloc int[8];
        for (int by = 0; by < S; by += Clump)
        for (int bz = 0; bz < S; bz += Clump)
        for (int bx = 0; bx < S; bx += Clump)
        {
            int n = 0;
            var sum = Vector3.Zero;
            var sq = Vector3.Zero;
            float top = -1;
            float lowest = 1e9f;
            kinds.Clear();
            BlockType kind = BlockType.Leaves;
            int best = 0;
            for (int y = by; y < by + Clump; y++)
            for (int z = bz; z < bz + Clump; z++)
            for (int x = bx; x < bx + Clump; x++)
            {
                var t = padded[Pad(x, y, z)];
                if (!IsCrown(t)) continue;
                var p = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
                sum += p;
                sq += p * p;
                n++;
                top = Mathf.Max(top, y + 1);
                lowest = Mathf.Min(lowest, y);
                int k = KindSlot(t);
                if (++kinds[k] > best) { best = kinds[k]; kind = t; }
            }
            if (n < LeastLeaves) continue;
            var c = sum / n;
            var spread = sq / n - c * c;
            var r = new Vector3(Mathf.Sqrt(Mathf.Max(spread.X, 0)), Mathf.Sqrt(Mathf.Max(spread.Y, 0)), Mathf.Sqrt(Mathf.Max(spread.Z, 0)));
            uint h = LowPolyMesher.Hash(wx0 + bx, wy0 + by ^ 0xC10, wz0 + bz);
            var rng = new Rng(h);
            float fill = Mathf.Clamp(n / 40f, 0.45f, 1f);
            if (kind == BlockType.PineNeedles)
            {
                float w = Mathf.Clamp(Mathf.Max(r.X, r.Z) * 2.1f + 0.5f, 0.9f, 2.9f);
                Cone(o, new Vector3(c.X, lowest - 0.1f, c.Z), top + 0.5f + rng.Range(0f, 0.6f) - lowest, w, kind, ref rng);
                continue;
            }
            var radii = new Vector3(
                Mathf.Clamp(r.X * 2f + 0.6f, 0.9f, 2.7f),
                Mathf.Clamp(r.Y * 1.8f + 0.6f, 0.8f, 2.4f),
                Mathf.Clamp(r.Z * 2f + 0.6f, 0.9f, 2.7f)) * (0.75f + 0.25f * fill);
            Blob(o, c, radii, kind, ref rng, n >= 10);
        }
    }

    // ---------------------------------------------------------------------------------------------- orchards

    /// <summary>The red of an orchard's fruit, as the fine voxels have it.</summary>
    private static readonly Color FruitColour = new(0.82f, 0.2f, 0.14f, SmoothLeafMark);

    /// <summary>
    /// Orchards' fruit trees (<see cref="BlockType.Orchard"/>), each drawn whole by the chunk its foot is in: a
    /// sapling (an orchard block on its own) is a thin stem with a small tuft of leaves; a grown tree a short,
    /// stout trunk under one round crown, as big as the orchard blocks left round it (raiders cut crowns down a
    /// block at a time), with red fruit hanging on its outside.
    /// </summary>
    private static void Orchards(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles o)
    {
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            if (padded[Pad(x, y, z)] != BlockType.Orchard || padded[Pad(x, y - 1, z)] == BlockType.Orchard) continue;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            uint h = LowPolyMesher.Hash(wx, wy ^ 0x0C4, wz);
            var rng = new Rng(h);
            float spin = rng.Next() * Mathf.Tau;
            var foot = new Vector3(x + 0.5f + rng.Range(-0.06f, 0.06f), y, z + 0.5f + rng.Range(-0.06f, 0.06f));
            if (padded[Pad(x, y + 1, z)] != BlockType.Orchard)
            {
                // A sapling.
                Post(o, foot, foot + Vector3.Up * 0.6f, 0.07f, 0.045f, spin, BlockType.Wood, h, capA: false, capB: true);
                Blob(o, foot + Vector3.Up * 0.72f, new Vector3(0.34f, 0.27f, 0.34f), BlockType.Orchard, ref rng, fine: false);
                continue;
            }
            // How much of the crown is left: its blocks over the three by three round the trunk, up to three
            // levels (as far as this chunk's copy reaches), against how many a whole one has there.
            int have = 0, whole = 0;
            for (int up = 1; up <= 3 && y + up <= S; up++)
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int d = Math.Abs(dx) + Math.Abs(dz);
                bool full = up switch { 1 => true, 2 => d <= 1, _ => d == 0 };
                if (!full) continue;
                whole++;
                if (padded[Pad(x + dx, y + up, z + dz)] == BlockType.Orchard) have++;
            }
            float left = whole == 0 ? 1f : (float)have / whole;
            Post(o, foot, foot + Vector3.Up * 1.45f, 0.2f, 0.13f, spin, BlockType.Wood, h, capA: false, capB: left < 0.2f);
            if (left < 0.2f) continue;
            float size = 0.55f + 0.45f * left;
            var centre = foot + new Vector3(rng.Range(-0.1f, 0.1f), 2.05f, rng.Range(-0.1f, 0.1f));
            var radii = new Vector3(1.45f, 1.0f, 1.45f) * size;
            Blob(o, centre, radii, BlockType.Orchard, ref rng, fine: true);
            // Fruit, on the sides and top of the crown, more on a whole one.
            int fruit = 5 + (int)(left * 7);
            for (int k = 0; k < fruit; k++)
            {
                float a = rng.Next() * Mathf.Tau, up = rng.Range(-0.35f, 0.75f);
                float flat = Mathf.Sqrt(1f - up * up);
                var dir = new Vector3(Mathf.Cos(a) * flat, up, Mathf.Sin(a) * flat);
                var at = centre + new Vector3(dir.X * radii.X, dir.Y * radii.Y * (up < 0 ? 0.75f : 1f), dir.Z * radii.Z) * 0.96f;
                Gem(o, at, 0.11f, 0.11f, 5, rng.Next() * Mathf.Tau, Tint(FruitColour, rng.Range(0.85f, 1.1f)), 0f);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------- logs

    /// <summary>
    /// Felled trees' logs (<see cref="BlockType.TreeRubble"/>): a round, eight-sided log through each block,
    /// lying along the line of logs it is part of (or a way picked from its place, for one on its own), bark on
    /// the outside and the pale cut wood showing at an open end.
    /// </summary>
    private static void Logs(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles o)
    {
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            if (padded[Pad(x, y, z)] != BlockType.TreeRubble) continue;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            bool px = padded[Pad(x + 1, y, z)] == BlockType.TreeRubble, nx = padded[Pad(x - 1, y, z)] == BlockType.TreeRubble;
            bool pz = padded[Pad(x, y, z + 1)] == BlockType.TreeRubble, nz = padded[Pad(x, y, z - 1)] == BlockType.TreeRubble;
            bool alongX = px || nx ? true : pz || nz ? false : ((LowPolyMesher.Hash(wx, 0, wz) + (uint)wy) & 1) == 0;
            bool endA = alongX ? !nx : !nz, endB = alongX ? !px : !pz;
            uint h = LowPolyMesher.Hash(wx, wy ^ 0x106, wz);
            const float r = 0.36f;
            // A loose log (in a heap, or alone) is a little shorter than its block and turned a touch.
            float tilt = endA && endB ? ((h & 0xFF) / 255f - 0.5f) * 0.5f : 0f;
            var along = alongX ? new Vector3(1, 0, tilt) : new Vector3(tilt, 0, 1);
            along = along.Normalized();
            var mid = new Vector3(x + 0.5f, y + r, z + 0.5f);
            var a = mid - along * (endA ? 0.46f : 0.5f);
            var b = mid + along * (endB ? 0.46f : 0.5f);
            Log(o, a, b, r, h, endA, endB);
        }
    }

    /// <summary>An eight-sided log from <paramref name="a"/> to <paramref name="b"/>, its ends capped in cut wood where it ends.</summary>
    private static void Log(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, float r, uint h, bool capA, bool capB)
    {
        const int n = 8;
        var axis = (b - a).Normalized();
        var u = axis.Cross(Vector3.Up).Normalized();
        var v = axis.Cross(u);
        Span<Vector3> pa = stackalloc Vector3[n];
        Span<Vector3> pb = stackalloc Vector3[n];
        float spin = (h >> 8 & 0xFF) / 255f * Mathf.Tau / n;
        for (int k = 0; k < n; k++)
        {
            float ang = spin + k * Mathf.Tau / n;
            var d = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
            // Rings shared with the next log along (the same angle and radius), so a line of logs is one trunk.
            pa[k] = a + d * r;
            pb[k] = b + d * r;
        }
        var mid = (a + b) * 0.5f;
        float s = ChunkMesher.BlockSize;
        var cut = ChunkMesher.PaletteColor(StructurePalette.Heartwood);
        var pith = ChunkMesher.PaletteColor(StructurePalette.Pith);
        for (int k = 0; k < n; k++)
        {
            int j = (k + 1) % n;
            uint hk = h * 0x9E3779B1u + (uint)k * 0x85EBCA6Bu;
            WoodTri(o, pa[k], pa[j], pb[j], mid, BlockType.Wood, hk);
            WoodTri(o, pa[k], pb[j], pb[k], mid, BlockType.Wood, hk);
            if (capA) CutTri(o, a - axis * 0.001f, pa[j], pa[k], -axis, cut, pith, s);
            if (capB) CutTri(o, b + axis * 0.001f, pb[k], pb[j], axis, cut, pith, s);
        }
    }

    /// <summary>A wedge of a log's cut end: the pith at the middle, the heartwood toward the bark.</summary>
    private static void CutTri(LowPolyMesher.Triangles o, Vector3 centre, Vector3 p, Vector3 q, Vector3 facing, Color cut, Color pith, float s)
    {
        var cross = (p - centre).Cross(q - centre);
        if (cross.Dot(facing) > 0) (p, q) = (q, p);
        var c = new Color(cut.R, cut.G, cut.B, LowPolyMesher.SmoothMark);
        var m = new Color(pith.R, pith.G, pith.B, LowPolyMesher.SmoothMark);
        o.Add(centre * s, p * s, q * s, facing, facing, facing, m, c, c);
        o.Uvs.Add(Vector2.Zero); o.Uvs.Add(Vector2.Zero); o.Uvs.Add(Vector2.Zero);
    }

    private static int KindSlot(BlockType t) => t switch
    {
        BlockType.Leaves => 0, BlockType.PineNeedles => 1, BlockType.BirchLeaves => 2, BlockType.WillowLeaves => 3,
        BlockType.GloomLeaves => 4, _ => 5,
    };

    private static readonly Vector3[] IcoVerts = MakeIco(out IcoFaces);
    private static readonly int[] IcoFaces;
    private static readonly Vector3[] Ico2Verts = Subdivide(IcoVerts, IcoFaces, out Ico2Faces);
    private static readonly int[] Ico2Faces;

    private static Vector3[] MakeIco(out int[] faces)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var v = new Vector3[]
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t),
            new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        for (int i = 0; i < v.Length; i++) v[i] = v[i].Normalized();
        faces = new[]
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        return v;
    }

    private static Vector3[] Subdivide(Vector3[] verts, int[] faces, out int[] outFaces)
    {
        var list = new System.Collections.Generic.List<Vector3>(verts);
        var mids = new System.Collections.Generic.Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long key = a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
            if (mids.TryGetValue(key, out int i)) return i;
            list.Add(((list[a] + list[b]) * 0.5f).Normalized());
            return mids[key] = list.Count - 1;
        }
        var f = new System.Collections.Generic.List<int>();
        for (int i = 0; i < faces.Length; i += 3)
        {
            int a = faces[i], b = faces[i + 1], c = faces[i + 2];
            int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            f.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        outFaces = f.ToArray();
        return list.ToArray();
    }

    /// <summary>A faceted clump of leaves: a sphere of 20 (or 80) facets stretched to <paramref name="radii"/>, its points pushed about.</summary>
    private static void Blob(LowPolyMesher.Triangles o, Vector3 centre, Vector3 radii, BlockType kind, ref Rng r, bool fine)
    {
        var verts = fine ? Ico2Verts : IcoVerts;
        var faces = fine ? Ico2Faces : IcoFaces;
        Span<Vector3> p = stackalloc Vector3[verts.Length];
        float spin = r.Next() * Mathf.Tau;
        float cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
        for (int i = 0; i < verts.Length; i++)
        {
            var d = verts[i];
            d = new Vector3(d.X * cs - d.Z * sn, d.Y, d.X * sn + d.Z * cs);
            float push = r.Range(0.86f, 1.1f);
            // Flatter underneath, as a crown is.
            float under = d.Y < 0 ? 0.75f : 1f;
            p[i] = centre + new Vector3(d.X * radii.X, d.Y * radii.Y * under, d.Z * radii.Z) * push;
        }
        for (int i = 0; i < faces.Length; i += 3)
        {
            var a = p[faces[i]];
            var b = p[faces[i + 1]];
            var c = p[faces[i + 2]];
            LeafTri(o, a, b, c, centre, kind, (uint)(r.Next() * 16777216f) << 8 | (uint)i, centre.Y - radii.Y * 0.75f, centre.Y + radii.Y);
        }
    }

    /// <summary>A pine's spire: seven sides from a wide, ragged foot to a point, with a shallow underside.</summary>
    private static void Cone(LowPolyMesher.Triangles o, Vector3 foot, float height, float radius, BlockType kind, ref Rng r)
    {
        const int n = 7;
        Span<Vector3> ring = stackalloc Vector3[n];
        float spin = r.Next() * Mathf.Tau;
        for (int k = 0; k < n; k++)
        {
            float a = spin + k * Mathf.Tau / n;
            ring[k] = foot + new Vector3(Mathf.Cos(a) * radius * r.Range(0.85f, 1.1f), r.Range(-0.15f, 0.2f), Mathf.Sin(a) * radius * r.Range(0.85f, 1.1f));
        }
        var tip = foot + new Vector3(r.Range(-0.1f, 0.1f), height, r.Range(-0.1f, 0.1f));
        var under = foot + Vector3.Up * height * 0.18f;
        var inside = foot + Vector3.Up * height * 0.3f;
        for (int k = 0; k < n; k++)
        {
            int j = (k + 1) % n;
            uint h = (uint)(r.Next() * 16777216f) << 8 | (uint)k;
            LeafTri(o, ring[k], ring[j], tip, inside, kind, h, foot.Y, tip.Y);
            LeafTri(o, ring[j], ring[k], under, under + Vector3.Up, kind, h ^ 0x55u, foot.Y, tip.Y);
        }
    }

    /// <summary>
    /// A facet of leaves, darker toward the foot of its clump (<paramref name="low"/>) and lighter toward its top
    /// (<paramref name="high"/>): the shade a crown casts inside itself, which the sun's shadows are too coarse to show.
    /// </summary>
    private static void LeafTri(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 inside, BlockType kind, uint h, float low, float high)
    {
        var outward = Out(inside, a, b, c);
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        var normal = (-cross).Normalized();
        float s = ChunkMesher.BlockSize;
        var colour = LeafColour(kind, normal.Y, h);
        float span = Mathf.Max(high - low, 0.01f);
        Color At(Vector3 p) => Tint(colour, Mathf.Lerp(0.68f, 1.08f, Mathf.Clamp((p.Y - low) / span, 0f, 1f)));
        o.Add(a * s, b * s, c * s, normal, normal, normal, At(a), At(b), At(c));
        o.Uvs.Add(Vector2.Zero); o.Uvs.Add(Vector2.Zero); o.Uvs.Add(Vector2.Zero);
    }

    /// <summary>One smoothed surface over the trunks (or the crowns) of a chunk, as <see cref="LowPolyMesher.BuildGround"/> does the land.</summary>
    private static void Nets(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, bool trunks, LowPolyMesher.Triangles output)
    {
        var solid = _solid ??= new bool[P * P * P];
        var cell = _cell ??= new Vector3[C * C * C];
        bool any = false;
        for (int i = 0; i < P * P * P; i++)
        {
            solid[i] = Part(padded[i], trunks);
            any |= solid[i];
        }
        if (!any) return;
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        uint salt = trunks ? 0x7A11u : 0x1EAFu;
        for (int y = -1; y < S; y++)
        for (int z = -1; z < S; z++)
        for (int x = -1; x < S; x++)
        {
            int mask = 0;
            for (int k = 0; k < 8; k++)
                if (solid[Pad(x + (k & 1), y + (k >> 2 & 1), z + (k >> 1 & 1))]) mask |= 1 << k;
            if (mask == 0 || mask == 0xFF) continue;
            var sum = Vector3.Zero;
            var inside = Vector3.Zero;
            int n = 0, m = 0;
            for (int e = 0; e < 12; e++)
            {
                int a = EdgeA[e], b = EdgeB[e];
                if (((mask >> a) & 1) == ((mask >> b) & 1)) continue;
                sum += (Corner(a) + Corner(b)) * 0.5f;
                n++;
            }
            for (int k = 0; k < 8; k++)
                if ((mask >> k & 1) != 0) { inside += Corner(k); m++; }
            var p = sum / n;
            inside /= m;
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            uint h = LowPolyMesher.Hash(wx, wy ^ (int)salt, wz);
            if (trunks)
            {
                // Slimmer than the blocks, and a little crooked.
                p.X = Mathf.Lerp(p.X, inside.X, 0.35f) + ((h & 0xFF) / 255f - 0.5f) * 0.1f;
                p.Z = Mathf.Lerp(p.Z, inside.Z, 0.35f) + ((h >> 8 & 0xFF) / 255f - 0.5f) * 0.1f;
            }
            else
            {
                // Crowns: pushed about, so they break into broad facets of leaves.
                p.X += ((h & 0xFF) / 255f - 0.5f) * 0.3f;
                p.Y += ((h >> 8 & 0xFF) / 255f - 0.5f) * 0.3f;
                p.Z += ((h >> 16 & 0xFF) / 255f - 0.5f) * 0.3f;
            }
            p = p.Clamp(new Vector3(0.04f, 0.04f, 0.04f), new Vector3(0.96f, 0.96f, 0.96f));
            cell[Cell(x, y, z)] = new Vector3(x + 0.5f + p.X, y + 0.5f + p.Y, z + 0.5f + p.Z);
        }

        Span<int> c = stackalloc int[3];
        Span<Vector3> q = stackalloc Vector3[4];
        for (int a = 0; a < 3; a++)
        {
            int u = (a + 1) % 3, v = (a + 2) % 3;
            int ox = a == 0 ? 1 : 0, oy = a == 1 ? 1 : 0, oz = a == 2 ? 1 : 0;
            for (int y = 0; y < S; y++)
            for (int z = 0; z < S; z++)
            for (int x = 0; x < S; x++)
            {
                int ip = Pad(x, y, z), iq = Pad(x + ox, y + oy, z + oz);
                bool sp = solid[ip], sq = solid[iq];
                if (sp == sq) continue;
                var block = sp ? padded[ip] : padded[iq];
                var other = sp ? padded[iq] : padded[ip];
                // Nothing to see where a trunk stands on the ground or a crown lies on it.
                if (LowPolyMesher.IsSmooth(other)) continue;
                var outward = new Vector3(ox, oy, oz) * (sp ? 1 : -1);
                for (int k = 0; k < 4; k++)
                {
                    int du = k == 1 || k == 2 ? 0 : -1, dv = k >= 2 ? 0 : -1;
                    c[0] = x; c[1] = y; c[2] = z;
                    c[u] += du;
                    c[v] += dv;
                    q[k] = cell[Cell(c[0], c[1], c[2])];
                }
                int wx = wx0 + (sp ? x : x + ox), wy = wy0 + (sp ? y : y + oy), wz = wz0 + (sp ? z : z + oz);
                uint h = LowPolyMesher.Hash(wx, wy, wz) ^ (uint)a * 0x9E37u;
                if ((q[0] - q[2]).LengthSquared() <= (q[1] - q[3]).LengthSquared())
                {
                    TreeTri(output, q[0], q[1], q[2], outward, block, h, trunks);
                    TreeTri(output, q[0], q[2], q[3], outward, block, h * 0x2C1B3C6Du + 1, trunks);
                }
                else
                {
                    TreeTri(output, q[0], q[1], q[3], outward, block, h, trunks);
                    TreeTri(output, q[1], q[2], q[3], outward, block, h * 0x2C1B3C6Du + 1, trunks);
                }
            }
        }
    }

    private static void TreeTri(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, BlockType block, uint h, bool trunk)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-8f) return;
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); cross = -cross; }
        var normal = (-cross).Normalized();
        var colour = trunk ? BarkColour(block, normal.Y, h) : LeafColour(block, normal.Y, h);
        float s = ChunkMesher.BlockSize;
        o.Add(a * s, b * s, c * s, normal, colour, 0, 0, 0);
    }

    /// <summary>A facet of bark: the trunk's own wood, birch with dark marks, and pale heartwood where it was cut.</summary>
    public static Color BarkColour(BlockType block, float up, uint h)
    {
        bool alt = (h >> 20 & 1) != 0;
        byte p = block switch
        {
            BlockType.PineWood => alt ? StructurePalette.PineBarkA : StructurePalette.PineBarkB,
            BlockType.BirchWood => (h >> 21) % 9 == 0 ? StructurePalette.BirchMark : alt ? StructurePalette.BirchA : StructurePalette.BirchB,
            BlockType.MushroomStem => alt ? StructurePalette.StemA : StructurePalette.StemB,
            _ => alt ? StructurePalette.BarkA : StructurePalette.BarkB,
        };
        if (up > 0.8f && block != BlockType.MushroomStem) p = StructurePalette.Heartwood;
        return Shade(ChunkMesher.PaletteColor(p), h, 0.1f, LowPolyMesher.SmoothMark);
    }

    /// <summary>A facet of a crown: lighter on top as the sun catches it, darker underneath, each a shade apart.</summary>
    public static Color LeafColour(BlockType block, float up, uint h)
    {
        var top = ChunkMesher.HorizonColor(block, 2);
        var side = ChunkMesher.HorizonColor(block, 0);
        var c = side.Lerp(top * 1.08f, Mathf.Clamp(up * 0.6f + 0.4f, 0f, 1f));
        if (up < -0.3f) c *= 0.8f;
        if (block == BlockType.MushroomCap)
        {
            c = ChunkMesher.PaletteColor(up > 0.3f && (h >> 22) % 6 == 0 ? StructurePalette.CapSpot
                : up < -0.3f ? StructurePalette.Gills : StructurePalette.CapA);
            return Shade(c, h, 0.1f, LowPolyMesher.SmoothMark);
        }
        return Shade(c, h, 0.12f, SmoothLeafMark);
    }

    private static Color Shade(Color c, uint h, float spread, float mark)
    {
        float f = 1f - spread * 0.5f + spread * ((h >> 24) / 255f);
        return new Color(c.R * f, c.G * f, c.B * f, mark);
    }

    // Cell corners: bit 0 is x, bit 1 is z, bit 2 is y.
    private static Vector3 Corner(int k) => new(k & 1, k >> 2 & 1, k >> 1 & 1);
    private static readonly int[] EdgeA = { 0, 2, 4, 6, 0, 1, 4, 5, 0, 1, 2, 3 };
    private static readonly int[] EdgeB = { 1, 3, 5, 7, 2, 3, 6, 7, 4, 5, 6, 7 };

    // ---------------------------------------------------------------------------------------------- ground cover

    private static readonly Color[] GrassShades =
    {
        new(0.37f, 0.57f, 0.24f), new(0.32f, 0.51f, 0.22f), new(0.44f, 0.61f, 0.26f), new(0.29f, 0.47f, 0.21f),
        new(0.5f, 0.6f, 0.27f),
    };

    private static readonly Color[] FlowerShades =
    {
        new(0.96f, 0.95f, 0.88f), new(0.98f, 0.8f, 0.24f), new(0.64f, 0.46f, 0.86f), new(0.88f, 0.27f, 0.24f),
        new(0.95f, 0.6f, 0.72f),
    };

    /// <summary>
    /// Appends what grows and lies on the ground of chunk (cx, cy, cz): bushes and herbs always, and, when
    /// <paramref name="cover"/> (near the camera), grass, flowers, reeds and stones. Run right after
    /// <see cref="LowPolyMesher.BuildGround"/> for the same chunk, whose smoothed surface it stands on.
    /// </summary>
    public static void BuildCover(ReadOnlySpan<BlockType> padded, int cx, int cy, int cz, LowPolyMesher.Triangles output, bool cover)
    {
        if (!On) return;
        int wx0 = cx * S, wy0 = cy * S, wz0 = cz * S;
        for (int y = 0; y < S; y++)
        for (int z = 0; z < S; z++)
        for (int x = 0; x < S; x++)
        {
            var b = padded[Pad(x, y, z)];
            int wx = wx0 + x, wy = wy0 + y, wz = wz0 + z;
            if (BlockInfo.IsBush(b))
            {
                var r = new Rng(LowPolyMesher.Hash(wx, wy, wz) ^ 0xB005u);
                if (b == BlockType.BerryBush) BerryBush(output, x, y, z, ref r);
                else Herb(output, x, y, z, ref r);
                continue;
            }
            if (!LowPolyMesher.IsSmooth(b) || padded[Pad(x, y + 1, z)] != BlockType.Air) continue;
            var rng = new Rng(LowPolyMesher.Hash(wx, wy, wz) ^ 0x6A55u);
            if (BlockInfo.IsRubble(b))
            {
                // What is left of something built is seen from afar too: a ruin is a landmark.
                Wreckage(padded, output, b, x, y, z, ref rng, cover);
                continue;
            }
            if (!cover) continue;
            switch (b)
            {
                case BlockType.Grass:
                    Meadow(padded, output, x, y, z, wx, wz, ref rng);
                    break;
                case BlockType.Gloom:
                    if (rng.Next() < 0.5f) Tuft(output, x, y, z, ref rng, new Color(0.2f, 0.3f, 0.32f), 3, 0.6f);
                    break;
                case BlockType.Mud:
                    if (rng.Next() < 0.3f) Reeds(output, x, y, z, ref rng);
                    else if (rng.Next() < 0.4f) Tuft(output, x, y, z, ref rng, new Color(0.34f, 0.42f, 0.2f), 3, 0.8f);
                    break;
                case BlockType.Stone:
                    if (rng.Next() < 0.025f) Rock(output, x, y, z, ref rng, rng.Range(0.35f, 0.6f), true);
                    else if (rng.Next() < 0.12f) Rock(output, x, y, z, ref rng, rng.Range(0.1f, 0.2f), false);
                    break;
                case BlockType.Scree:
                    if (rng.Next() < 0.35f) Rock(output, x, y, z, ref rng, rng.Range(0.1f, 0.22f), false);
                    break;
                case BlockType.Sand:
                    if (Shore(padded, x, y, z) && rng.Next() < 0.25f) Reeds(output, x, y, z, ref rng);
                    else if (rng.Next() < 0.04f) Rock(output, x, y, z, ref rng, rng.Range(0.08f, 0.15f), false);
                    break;
                case BlockType.Soil:
                    if (rng.Next() < 0.2f) Tuft(output, x, y, z, ref rng, GrassShades[1], 3, 0.6f);
                    break;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------- wreckage

    private static readonly Color[] BeamShades = { new(0.31f, 0.22f, 0.15f), new(0.39f, 0.28f, 0.18f), new(0.45f, 0.34f, 0.23f), new(0.27f, 0.2f, 0.15f) };
    private static readonly Color[] BoardShades = { new(0.55f, 0.41f, 0.26f), new(0.49f, 0.36f, 0.23f), new(0.61f, 0.47f, 0.3f), new(0.43f, 0.32f, 0.21f) };
    private static readonly Color SplitWood = new(0.74f, 0.6f, 0.4f);
    private static readonly Color[] StrawShades = { new(0.74f, 0.62f, 0.32f), new(0.65f, 0.53f, 0.27f), new(0.8f, 0.7f, 0.4f) };
    private static readonly Color[] AshlarShades = { new(0.62f, 0.6f, 0.56f), new(0.55f, 0.54f, 0.52f), new(0.68f, 0.66f, 0.61f) };

    /// <summary>
    /// What lies on a heap of rubble (the heap itself is smoothed into a mound with the ground, see
    /// <see cref="LowPolyMesher.SmoothedToo"/>), so that it reads as what is left of something built and not as a
    /// hill of earth. On timber: broken beams and boards lying every way down its sides, some standing out of it
    /// on end, their broken ends pale and jagged. On stone: rough stones and, in a building's heap, squared ones
    /// thrown about. On the earth and thatch between a building's timbers: straw, and a board or two; on earth out
    /// in the open only clods. <paramref name="near"/> the camera there is more of it, and the small things too.
    /// </summary>
    private static void Wreckage(ReadOnlySpan<BlockType> padded, LowPolyMesher.Triangles o, BlockType b, int x, int y, int z, ref Rng r, bool near)
    {
        // Whether this is part of what a building left: timber beside it, or under the next block.
        bool timber = b == BlockType.WoodRubble, built = timber;
        for (int dy = -1; dy <= 1 && !built; dy++)
        for (int dz = -1; dz <= 1 && !built; dz++)
        for (int dx = -1; dx <= 1 && !built; dx++)
            built = padded[Pad(x + dx, y + dy, z + dz)] == BlockType.WoodRubble;
        switch (b)
        {
            case BlockType.WoodRubble:
            {
                int n = near ? 2 + (int)(r.Next() * 2.5f) : 1 + (int)(r.Next() * 1.5f);
                for (int i = 0; i < n; i++)
                {
                    float pick = r.Next();
                    if (pick < 0.4f) Beam(o, x, y, z, ref r, pick < 0.1f);
                    else if (pick < 0.86f) Board(o, x, y, z, ref r);
                    else Beam(o, x, y, z, ref r, true, 0.55f);
                }
                if (near && r.Next() < 0.2f) Rock(o, x, y, z, ref r, r.Range(0.1f, 0.18f), false);
                Spill(padded, o, x, y, z, ref r, 0.6f);
                break;
            }
            case BlockType.StoneRubble or BlockType.OreRubble or BlockType.CoalRubble:
                Rock(o, x, y, z, ref r, r.Range(0.16f, 0.3f), false);
                if (near && r.Next() < 0.5f) Rock(o, x, y, z, ref r, r.Range(0.1f, 0.2f), false);
                if (b != BlockType.StoneRubble) break;
                // Squared stones of a wall among the rough ones, and now and then a piece of the wall itself.
                if (r.Next() < 0.8f) Ashlar(o, x, y, z, ref r, 1f);
                if (near && r.Next() < 0.5f) Ashlar(o, x, y, z, ref r, 1f);
                if (r.Next() < 0.22f) Ashlar(o, x, y, z, ref r, 2.1f);
                if (built && r.Next() < 0.45f) Board(o, x, y, z, ref r);
                if (built) Spill(padded, o, x, y, z, ref r, 0.3f);
                break;
            case BlockType.Rubble:
                if (built)
                {
                    if (r.Next() < 0.6f) Board(o, x, y, z, ref r);
                    if (r.Next() < 0.3f) Beam(o, x, y, z, ref r, false);
                    Spill(padded, o, x, y, z, ref r, 0.4f);
                    if (near)
                    {
                        int tufts = 1 + (int)(r.Next() * 2.2f);
                        for (int i = 0; i < tufts; i++) Straw(o, x, y, z, ref r);
                    }
                }
                else if (near)
                {
                    // Clods of the earth that fell.
                    if (r.Next() < 0.6f) Rock(o, x, y, z, ref r, r.Range(0.1f, 0.2f), false, 0.36f, 0.82f);
                    if (r.Next() < 0.3f) Rock(o, x, y, z, ref r, r.Range(0.08f, 0.14f), false);
                }
                break;
        }
    }

    /// <summary>
    /// Timbers spilling down the sides of a heap: over each edge of block (x, y, z) where the heap drops away, as
    /// often as <paramref name="chance"/>, a beam or a board leaning from the top of the block down its side.
    /// </summary>
    private static void Spill(ReadOnlySpan<BlockType> padded, LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, float chance)
    {
        for (int side = 0; side < 4; side++)
        {
            int dx = side == 0 ? 1 : side == 1 ? -1 : 0, dz = side == 2 ? 1 : side == 3 ? -1 : 0;
            float dice = r.Next(), along = r.Range(-0.35f, 0.35f), reach = r.Range(0.5f, 0.95f), drop = r.Range(0.55f, 1.05f), turn = r.Range(-0.5f, 0.5f);
            if (dice >= chance || BlockInfo.IsSolid(padded[Pad(x + dx, y, z + dz)])) continue;
            float fx = Mathf.Clamp(0.5f + dx * 0.32f + dz * along, 0.05f, 0.95f), fz = Mathf.Clamp(0.5f + dz * 0.32f + dx * along, 0.05f, 0.95f);
            var top = new Vector3(x + fx, LowPolyMesher.TopAt(x, y, z, fx, fz) + 0.06f, z + fz);
            var way = new Vector3(dx + dz * turn, 0, dz + dx * turn).Normalized();
            var foot = top + way * reach - Vector3.Up * drop;
            bool board = r.Next() < 0.55f;
            var shades = board ? BoardShades : BeamShades;
            var colour = shades[(int)(r.Next() * shades.Length) % shades.Length] * r.Range(0.9f, 1.1f);
            float wide = board ? r.Range(0.1f, 0.16f) : r.Range(0.08f, 0.12f), thick = board ? r.Range(0.025f, 0.04f) : wide * r.Range(0.75f, 1f);
            Timber(o, top - (foot - top).Normalized() * r.Range(0.1f, 0.35f), foot, wide, thick, r.Range(-0.4f, 0.4f), colour, ref r, r.Next() < 0.6f, false);
        }
    }

    /// <summary>The height of the top of ground block (x, y, z) at a point on it, and how steeply it climbs the way <paramref name="dir"/> goes there.</summary>
    private static (float Height, float Slope) Seat(int x, int y, int z, float fx, float fz, Vector3 dir)
    {
        float h = LowPolyMesher.TopAt(x, y, z, fx, fz);
        const float e = 0.2f;
        float ax = Mathf.Clamp(fx - dir.X * e, 0f, 1f), az = Mathf.Clamp(fz - dir.Z * e, 0f, 1f);
        float bx = Mathf.Clamp(fx + dir.X * e, 0f, 1f), bz = Mathf.Clamp(fz + dir.Z * e, 0f, 1f);
        float run = new Vector2(bx - ax, bz - az).Length();
        float slope = run < 0.05f ? 0f : (LowPolyMesher.TopAt(x, y, z, bx, bz) - LowPolyMesher.TopAt(x, y, z, ax, az)) / run;
        return (h, Mathf.Clamp(slope, -1.2f, 1.2f));
    }

    /// <summary>
    /// A broken beam on a heap of rubble: lying down its side, one end lifted a little, or (<paramref name="up"/>)
    /// standing out of it on end; a thin one (<paramref name="girth"/> under 1) is a splintered stake.
    /// </summary>
    private static void Beam(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, bool up, float girth = 1f)
    {
        float fx = r.Range(0.15f, 0.85f), fz = r.Range(0.15f, 0.85f);
        float ang = r.Next() * Mathf.Tau;
        var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
        var (h, slope) = Seat(x, y, z, fx, fz, dir);
        float half = r.Range(0.08f, 0.12f) * girth;
        var colour = BeamShades[(int)(r.Next() * BeamShades.Length) % BeamShades.Length] * r.Range(0.9f, 1.1f);
        float roll = r.Range(-0.5f, 0.5f);
        if (up)
        {
            // Its foot in the heap, leaning out of it.
            float len = r.Range(0.8f, 1.5f) * (girth < 1f ? 0.75f : 1f), lean = r.Range(0.15f, 0.7f);
            var foot = new Vector3(x + fx, h - 0.15f, z + fz);
            var tip = foot + (dir * lean + Vector3.Up).Normalized() * len;
            Timber(o, foot, tip, half, half * r.Range(0.75f, 1f), roll, colour, ref r, false, true);
            return;
        }
        float length = r.Range(0.9f, 1.7f);
        var mid = new Vector3(x + fx, h + half * 0.55f, z + fz);
        var along = (dir + Vector3.Up * (slope * 0.85f + r.Range(-0.04f, 0.14f))).Normalized();
        Timber(o, mid - along * (length * 0.5f), mid + along * (length * 0.5f), half, half * r.Range(0.75f, 1f), roll, colour, ref r, r.Next() < 0.5f, true);
    }

    /// <summary>A board torn off a wall or a floor, lying on a heap of rubble the way its side slopes: thin, flat, one end split.</summary>
    private static void Board(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r)
    {
        float fx = r.Range(0.1f, 0.9f), fz = r.Range(0.1f, 0.9f);
        float ang = r.Next() * Mathf.Tau;
        var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
        var (h, slope) = Seat(x, y, z, fx, fz, dir);
        float length = r.Range(0.7f, 1.35f), wide = r.Range(0.1f, 0.16f), thick = r.Range(0.025f, 0.04f);
        var colour = BoardShades[(int)(r.Next() * BoardShades.Length) % BoardShades.Length] * r.Range(0.9f, 1.1f);
        var mid = new Vector3(x + fx, h + thick + 0.03f + r.Range(0f, 0.08f), z + fz);
        var along = (dir + Vector3.Up * (slope * 0.9f + r.Range(-0.05f, 0.2f))).Normalized();
        Timber(o, mid - along * (length * 0.5f), mid + along * (length * 0.5f), wide, thick, r.Range(-0.35f, 0.35f), colour, ref r, r.Next() < 0.35f, true);
    }

    /// <summary>
    /// A squared timber from <paramref name="a"/> to <paramref name="b"/>, <paramref name="wide"/> and
    /// <paramref name="thick"/> either side of its middle and rolled <paramref name="roll"/> about its length. A
    /// broken end is jagged and shows the pale wood inside: the far end if <paramref name="farBroken"/>, the near
    /// one if <paramref name="nearBroken"/>.
    /// </summary>
    private static void Timber(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, float wide, float thick, float roll, Color colour, ref Rng r,
        bool nearBroken, bool farBroken)
    {
        var axis = b - a;
        float length = axis.Length();
        if (length < 0.01f) return;
        axis /= length;
        var side = axis.Cross(Vector3.Up);
        side = side.LengthSquared() < 1e-4f ? Vector3.Right : side.Normalized();
        var over = side.Cross(axis);
        var u = side * Mathf.Cos(roll) + over * Mathf.Sin(roll);
        var v = axis.Cross(u);
        Span<Vector3> pa = stackalloc Vector3[4];
        Span<Vector3> pb = stackalloc Vector3[4];
        float jag = Math.Min(0.3f, length * 0.22f);
        for (int k = 0; k < 4; k++)
        {
            var d = u * ((k is 1 or 2 ? 1f : -1f) * wide) + v * ((k >= 2 ? 1f : -1f) * thick);
            pa[k] = a + d + (nearBroken ? axis * (r.Next() * jag) : Vector3.Zero);
            pb[k] = b + d - (farBroken ? axis * (r.Next() * jag) : Vector3.Zero);
        }
        var mid = (a + b) * 0.5f;
        colour.A = LowPolyMesher.SmoothMark;
        var pale = SplitWood * r.Range(0.85f, 1.05f);
        pale.A = LowPolyMesher.SmoothMark;
        var end = Tint(colour, 0.8f);
        for (int k = 0; k < 4; k++)
        {
            int j = (k + 1) % 4;
            var c = Tint(colour, k % 2 == 0 ? 1f : 0.88f);
            Tri(o, pa[k], pa[j], pb[j], Out(mid, pa[k], pa[j], pb[j]), c, 0, 0, 0);
            Tri(o, pa[k], pb[j], pb[k], Out(mid, pa[k], pb[j], pb[k]), c, 0, 0, 0);
        }
        Tri(o, pa[0], pa[1], pa[2], -axis, nearBroken ? pale : end, 0, 0, 0);
        Tri(o, pa[0], pa[2], pa[3], -axis, nearBroken ? pale : end, 0, 0, 0);
        Tri(o, pb[0], pb[1], pb[2], axis, farBroken ? pale : end, 0, 0, 0);
        Tri(o, pb[0], pb[2], pb[3], axis, farBroken ? pale : end, 0, 0, 0);
    }

    /// <summary>
    /// A squared stone of a wall thrown down on a heap, lying any way up; <paramref name="size"/> over 1 is a piece
    /// of the wall, several stones still together.
    /// </summary>
    private static void Ashlar(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, float size)
    {
        float fx = r.Range(0.15f, 0.85f), fz = r.Range(0.15f, 0.85f);
        float ang = r.Next() * Mathf.Tau;
        var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
        var (h, slope) = Seat(x, y, z, fx, fz, dir);
        float length = r.Range(0.3f, 0.5f) * size, wide = r.Range(0.13f, 0.2f) * size, thick = r.Range(0.11f, 0.17f) * size;
        var colour = AshlarShades[(int)(r.Next() * AshlarShades.Length) % AshlarShades.Length] * r.Range(0.92f, 1.06f);
        var mid = new Vector3(x + fx, h + thick * 0.45f, z + fz);
        var along = (dir + Vector3.Up * (slope * 0.8f + r.Range(-0.15f, 0.3f))).Normalized();
        Slab(o, mid - along * (length * 0.5f), mid + along * (length * 0.5f), wide, thick, r.Range(-0.6f, 0.6f), colour);
    }

    /// <summary>A plain box from <paramref name="a"/> to <paramref name="b"/>, each side its own shade.</summary>
    private static void Slab(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, float wide, float thick, float roll, Color colour)
    {
        var axis = (b - a).Normalized();
        var side = axis.Cross(Vector3.Up);
        side = side.LengthSquared() < 1e-4f ? Vector3.Right : side.Normalized();
        var over = side.Cross(axis);
        var u = side * Mathf.Cos(roll) + over * Mathf.Sin(roll);
        var v = axis.Cross(u);
        Span<Vector3> pa = stackalloc Vector3[4];
        Span<Vector3> pb = stackalloc Vector3[4];
        for (int k = 0; k < 4; k++)
        {
            var d = u * ((k is 1 or 2 ? 1f : -1f) * wide) + v * ((k >= 2 ? 1f : -1f) * thick);
            pa[k] = a + d;
            pb[k] = b + d;
        }
        var mid = (a + b) * 0.5f;
        colour.A = LowPolyMesher.SmoothMark;
        for (int k = 0; k < 4; k++)
        {
            int j = (k + 1) % 4;
            var c = Tint(colour, k % 2 == 0 ? 1f : 0.9f);
            Tri(o, pa[k], pa[j], pb[j], Out(mid, pa[k], pa[j], pb[j]), c, 0, 0, 0);
            Tri(o, pa[k], pb[j], pb[k], Out(mid, pa[k], pb[j], pb[k]), c, 0, 0, 0);
        }
        var end = Tint(colour, 0.94f);
        Tri(o, pa[0], pa[1], pa[2], -axis, end, 0, 0, 0);
        Tri(o, pa[0], pa[2], pa[3], -axis, end, 0, 0, 0);
        Tri(o, pb[0], pb[1], pb[2], axis, end, 0, 0, 0);
        Tri(o, pb[0], pb[2], pb[3], axis, end, 0, 0, 0);
    }

    /// <summary>Straw of a fallen thatch: a flattened tuft of pale stalks lying every way, still.</summary>
    private static void Straw(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r)
    {
        float fx = r.Range(0.1f, 0.9f), fz = r.Range(0.1f, 0.9f);
        var foot = new Vector3(x + fx, LowPolyMesher.TopAt(x, y, z, fx, fz) + 0.01f, z + fz);
        var colour = StrawShades[(int)(r.Next() * StrawShades.Length) % StrawShades.Length];
        int n = 4 + (int)(r.Next() * 3);
        float spin = r.Next() * Mathf.Tau;
        for (int i = 0; i < n; i++)
        {
            float ang = spin + i * Mathf.Tau / n + r.Range(-0.4f, 0.4f);
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var b = foot + dir * r.Range(0f, 0.06f);
            var tip = b + dir * r.Range(0.25f, 0.5f) + Vector3.Up * r.Range(0.03f, 0.16f);
            var c = colour * r.Range(0.88f, 1.1f);
            c.A = LowPolyMesher.SmoothMark;
            var across = new Vector3(-Mathf.Sin(ang), 0, Mathf.Cos(ang)) * r.Range(0.03f, 0.05f);
            var face = (across * 2f).Cross(tip - b);
            Tri(o, b - across, b + across, tip, face, c, 0f, 0f, 0f, lift: 3f);
            Tri(o, b - across, b + across, tip, -face, c, 0f, 0f, 0f, lift: 3f);
        }
    }

    /// <summary>Whether a block of ground has water beside it, level with its top.</summary>
    private static bool Shore(ReadOnlySpan<BlockType> padded, int x, int y, int z) =>
        padded[Pad(x + 1, y, z)] == BlockType.Water || padded[Pad(x - 1, y, z)] == BlockType.Water
        || padded[Pad(x, y, z + 1)] == BlockType.Water || padded[Pad(x, y, z - 1)] == BlockType.Water;

    /// <summary>Grass: thick in meadows, thin between, flowers in patches, reeds by the water, a stone here and there.</summary>
    private static void Meadow(ReadOnlySpan<BlockType> padded, LowPolyMesher.Triangles o, int x, int y, int z, int wx, int wz, ref Rng r)
    {
        if (Shore(padded, x, y, z) && r.Next() < 0.45f)
        {
            Reeds(o, x, y, z, ref r);
            return;
        }
        float meadow = LowPolyMesher.Noise(wx, wz, 11, 0xA11u);
        float tone = LowPolyMesher.Noise(wx, wz, 7, 0x70Eu);
        // Grass all over, thicker and taller in the meadows: tufts anywhere on the block, not one in its middle,
        // and single blades between them, so no block's worth of grass looks like the next.
        int tufts = 2 + (int)(meadow * 4.5f + r.Next());
        float tall = 0.55f + meadow * 0.75f;
        for (int t = 0; t < tufts; t++)
        {
            var shade = GrassShades[(int)(tone * 3.99f + r.Next() * 1.5f) % GrassShades.Length];
            Tuft(o, x, y, z, ref r, shade, 2 + (int)(r.Next() * 3.2f), tall * r.Range(0.7f, 1.2f));
        }
        float flowers = LowPolyMesher.Noise(wx, wz, 6, 0xF10u);
        if (flowers > 0.66f && r.Next() < (flowers - 0.66f) * 3.5f)
        {
            var colour = FlowerShades[(int)(LowPolyMesher.Noise(wx, wz, 13, 0xC01u) * 4.99f)];
            int n = 1 + (r.Next() < 0.5f ? 1 : 0);
            for (int i = 0; i < n; i++) Flower(o, x, y, z, ref r, colour);
        }
        if (r.Next() < 0.015f) Rock(o, x, y, z, ref r, r.Range(0.1f, 0.18f), false);
    }

    /// <summary>A tuft of grass: a few thin, three-sided blades leaning out from a point on the ground.</summary>
    private static void Tuft(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, Color colour, int blades, float tall)
    {
        float fx = r.Range(0.02f, 0.98f), fz = r.Range(0.02f, 0.98f);
        float gy = LowPolyMesher.TopAt(x, y, z, fx, fz) - 0.05f;
        var foot = new Vector3(x + fx, gy, z + fz);
        float spin = r.Next() * Mathf.Tau;
        for (int i = 0; i < blades; i++)
        {
            float ang = spin + i * Mathf.Tau / blades + r.Range(-0.5f, 0.5f);
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var b = foot + dir * r.Range(0.01f, 0.08f);
            var tip = b + dir * r.Range(0.05f, 0.22f) + Vector3.Up * r.Range(0.25f, 0.6f) * tall;
            var c = colour * r.Range(0.9f, 1.12f);
            c.A = GrassMark;
            Blade(o, b, tip, r.Range(0.035f, 0.06f), ang, c);
        }
    }

    /// <summary>A flower: a thin stem and a small faceted head of petals.</summary>
    private static void Flower(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, Color colour)
    {
        float fx = r.Range(0.15f, 0.85f), fz = r.Range(0.15f, 0.85f);
        float gy = LowPolyMesher.TopAt(x, y, z, fx, fz) - 0.02f;
        var foot = new Vector3(x + fx, gy, z + fz);
        var head = foot + new Vector3(r.Range(-0.05f, 0.05f), r.Range(0.3f, 0.5f), r.Range(-0.05f, 0.05f));
        var stem = new Color(0.3f, 0.5f, 0.2f, GrassMark);
        Spike(o, foot, head + Vector3.Up * 0.03f, 0.022f, r.Next() * Mathf.Tau, stem, 0f, 1f);
        var c = colour * r.Range(0.92f, 1.06f);
        c.A = GrassMark;
        Gem(o, head, r.Range(0.07f, 0.1f), 0.05f, 5, r.Next() * Mathf.Tau, c, 1f);
        var eye = new Color(0.95f, 0.78f, 0.2f, GrassMark);
        if (colour.R < 0.9f || colour.B > 0.7f) Gem(o, head + Vector3.Up * 0.04f, 0.03f, 0.025f, 3, 0f, eye, 1f);
    }

    /// <summary>Reeds: tall, dark blades, some with a brown head.</summary>
    private static void Reeds(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r)
    {
        float fx = r.Range(0.2f, 0.8f), fz = r.Range(0.2f, 0.8f);
        float gy = LowPolyMesher.TopAt(x, y, z, fx, fz) - 0.05f;
        var foot = new Vector3(x + fx, gy, z + fz);
        int n = 4 + (int)(r.Next() * 3);
        for (int i = 0; i < n; i++)
        {
            float ang = r.Next() * Mathf.Tau;
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var b = foot + dir * r.Range(0f, 0.12f);
            float h = r.Range(0.8f, 1.4f);
            var tip = b + dir * r.Range(0.03f, 0.14f) + Vector3.Up * h;
            var c = new Color(0.3f, 0.45f, 0.2f) * r.Range(0.85f, 1.1f);
            c.A = GrassMark;
            Spike(o, b, tip, 0.04f, ang, c, 0f, 1f);
            if (r.Next() < 0.35f)
            {
                var at = b.Lerp(tip, 0.78f);
                var head = new Color(0.42f, 0.27f, 0.14f, GrassMark);
                Spike(o, at, at + (tip - b).Normalized() * 0.18f, 0.06f, ang, head, 0.78f, 0.9f);
            }
        }
    }

    /// <summary>A stone: a few rough facets on the ground; a boulder has a second ring, so it stands higher and rounder.</summary>
    private static void Rock(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r, float size, bool boulder, float tone = 0.52f, float earth = 0.98f)
    {
        float fx = r.Range(0.25f, 0.75f), fz = r.Range(0.25f, 0.75f);
        float gy = LowPolyMesher.TopAt(x, y, z, fx, fz) - size * 0.2f;
        var foot = new Vector3(x + fx, gy, z + fz);
        // Grey stone, or (earth under 0.98) a clod: browner the lower that is.
        float grey = tone + r.Range(-0.08f, 0.08f);
        var colour = new Color(grey, grey * earth, grey * earth * (earth - 0.01f), LowPolyMesher.SmoothMark);
        const int n = 5;
        float spin = r.Next() * Mathf.Tau;
        Span<Vector3> low = stackalloc Vector3[n];
        Span<Vector3> mid = stackalloc Vector3[n];
        for (int i = 0; i < n; i++)
        {
            float a = spin + i * Mathf.Tau / n;
            low[i] = foot + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * size * r.Range(0.8f, 1.15f);
            float b = a + Mathf.Pi / n;
            mid[i] = foot + new Vector3(Mathf.Cos(b) * size * r.Range(0.6f, 0.8f), size * r.Range(0.45f, 0.65f), Mathf.Sin(b) * size * r.Range(0.6f, 0.8f));
        }
        var top = foot + new Vector3(r.Range(-0.15f, 0.15f) * size, size * (boulder ? r.Range(0.9f, 1.15f) : r.Range(0.45f, 0.7f)), r.Range(-0.15f, 0.15f) * size);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var c = Tint(colour, r.Range(0.9f, 1.08f));
            if (boulder)
            {
                Tri(o, low[i], low[j], mid[i], Out(foot, low[i], low[j], mid[i]), c, 0, 0, 0);
                Tri(o, low[j], mid[j], mid[i], Out(foot, low[j], mid[j], mid[i]), Tint(c, 0.95f), 0, 0, 0);
                Tri(o, mid[i], mid[j], top, Out(foot, mid[i], mid[j], top), Tint(c, 1.06f), 0, 0, 0);
            }
            else
            {
                Tri(o, low[i], low[j], top, Out(foot, low[i], low[j], top), c, 0, 0, 0);
            }
        }
    }

    /// <summary>A berry bush: a leafy mound filling its block, red berries on it.</summary>
    private static void BerryBush(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r)
    {
        var centre = new Vector3(x + 0.5f, y + 0.4f, z + 0.5f);
        var leaves = new Color(0.22f, 0.42f, 0.18f);
        Span<Vector3> surface = stackalloc Vector3[12];
        Mound(o, centre, new Vector3(0.52f, 0.46f, 0.52f), y, ref r, leaves, surface);
        var berry = new Color(0.8f, 0.13f, 0.2f, GrassMark);
        for (int i = 0; i < surface.Length; i += 2)
        {
            var p = surface[i] + (surface[i] - centre).Normalized() * 0.03f;
            Gem(o, p, 0.06f, 0.05f, 4, r.Next(), Tint(berry, r.Range(0.9f, 1.1f)), Sway(p.Y, y));
        }
    }

    /// <summary>A herb plant: a clump of pale leaves and a few white flowers.</summary>
    private static void Herb(LowPolyMesher.Triangles o, int x, int y, int z, ref Rng r)
    {
        var foot = new Vector3(x + 0.5f, y, z + 0.5f);
        var pale = ChunkMesher.ColorOf(BlockType.Herb);
        int n = 6 + (int)(r.Next() * 3);
        for (int i = 0; i < n; i++)
        {
            float ang = i * Mathf.Tau / n + r.Range(-0.3f, 0.3f);
            var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
            var b = foot + dir * r.Range(0.02f, 0.12f);
            var tip = b + dir * r.Range(0.2f, 0.35f) + Vector3.Up * r.Range(0.35f, 0.7f);
            var c = pale * r.Range(0.8f, 1.05f);
            c.A = GrassMark;
            Spike(o, b, tip, 0.08f, ang, c, 0f, 0.8f);
        }
        var white = new Color(0.97f, 0.97f, 0.92f, GrassMark);
        for (int i = 0; i < 3; i++)
        {
            var p = foot + new Vector3(r.Range(-0.2f, 0.2f), r.Range(0.55f, 0.8f), r.Range(-0.2f, 0.2f));
            Spike(o, foot + (p - foot) * 0.2f, p, 0.02f, 0f, new Color(0.4f, 0.6f, 0.3f, GrassMark), 0f, 0.8f);
            Gem(o, p, 0.07f, 0.04f, 5, r.Next() * Mathf.Tau, white, 0.8f);
        }
    }

    /// <summary>
    /// A faceted mound round <paramref name="centre"/>: a top, two rings of six and a foot on the ground at
    /// <paramref name="ground"/>; the rings' points are written to <paramref name="points"/> (twelve).
    /// </summary>
    private static void Mound(LowPolyMesher.Triangles o, Vector3 centre, Vector3 radii, float ground, ref Rng r, Color colour, Span<Vector3> points)
    {
        const int n = 6;
        Span<Vector3> up = points[..n];
        Span<Vector3> down = points[n..];
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.Tau / n + r.Range(-0.2f, 0.2f);
            up[i] = centre + new Vector3(Mathf.Cos(a) * radii.X * 0.78f, radii.Y * r.Range(0.35f, 0.55f), Mathf.Sin(a) * radii.Z * 0.78f);
            float b = a + Mathf.Pi / n;
            down[i] = centre + new Vector3(Mathf.Cos(b) * radii.X * r.Range(0.9f, 1.05f), -radii.Y * r.Range(0.1f, 0.35f), Mathf.Sin(b) * radii.Z * r.Range(0.9f, 1.05f));
        }
        var top = centre + new Vector3(r.Range(-0.08f, 0.08f), radii.Y * r.Range(0.95f, 1.1f), r.Range(-0.08f, 0.08f));
        var foot = new Vector3(centre.X, ground + 0.02f, centre.Z);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Leafy(o, top, up[j], up[i], centre, colour, ref r, ground);
            Leafy(o, up[i], up[j], down[i], centre, colour, ref r, ground);
            Leafy(o, up[j], down[j], down[i], centre, colour, ref r, ground);
            // Skirt to the ground, a little in from the lower ring.
            var skirt = foot + (down[i] - foot) * new Vector3(0.85f, 0f, 0.85f);
            var skirtJ = foot + (down[j] - foot) * new Vector3(0.85f, 0f, 0.85f);
            Leafy(o, down[i], down[j], skirt, centre, colour * 0.8f, ref r, ground);
            Leafy(o, down[j], skirtJ, skirt, centre, colour * 0.8f, ref r, ground);
        }
    }

    private static void Leafy(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 centre, Color colour, ref Rng r, float ground)
    {
        var col = colour * r.Range(0.85f, 1.15f);
        col.A = GrassMark;
        Tri(o, a, b, c, Out(centre, a, b, c), col, Sway(a.Y, ground), Sway(b.Y, ground), Sway(c.Y, ground), lift: 0.4f, root: 0.5f, top: 0.4f);
    }

    /// <summary>How much a point of a bush sways: nothing at the foot, a little at the top.</summary>
    private static float Sway(float y, float ground) => Mathf.Clamp((y - ground) * 0.4f, 0f, 0.5f);

    /// <summary>A colour made lighter or darker by <paramref name="f"/>, its mark kept.</summary>
    private static Color Tint(Color c, float f) => new(c.R * f, c.G * f, c.B * f, c.A);

    /// <summary>The outward direction of a triangle from a point inside the thing it is part of.</summary>
    private static Vector3 Out(Vector3 inside, Vector3 a, Vector3 b, Vector3 c) => (a + b + c) / 3f - inside;

    /// <summary>A thin, tapering spike from <paramref name="foot"/> to <paramref name="tip"/>: three sides and no base.</summary>
    private static void Spike(LowPolyMesher.Triangles o, Vector3 foot, Vector3 tip, float radius, float spin, Color colour, float swayFoot, float swayTip)
    {
        Span<Vector3> b = stackalloc Vector3[3];
        for (int k = 0; k < 3; k++)
        {
            float a = spin + k * Mathf.Tau / 3;
            b[k] = foot + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
        }
        for (int k = 0; k < 3; k++)
        {
            int j = (k + 1) % 3;
            var c = Tint(colour, 0.9f + 0.05f * k + (k == 0 ? 0.1f : 0f));
            Tri(o, b[k], b[j], tip, (b[k] + b[j]) * 0.5f - foot, c, swayFoot, swayFoot, swayTip, lift: 1.6f, root: swayFoot > 0 ? 1f : 0.5f, top: swayTip);
        }
    }

    /// <summary>A blade of grass: one flat triangle, drawn from both sides, its foot across the way it leans.</summary>
    private static void Blade(LowPolyMesher.Triangles o, Vector3 foot, Vector3 tip, float width, float ang, Color colour)
    {
        var across = new Vector3(-Mathf.Sin(ang), 0, Mathf.Cos(ang)) * width;
        var a = foot - across;
        var b = foot + across;
        var face = (b - a).Cross(tip - a);
        // Both sides lit nearly as the ground is (normals tipped well up), so a blade is never black against the light.
        Tri(o, a, b, tip, face, colour, 0f, 0f, 1f, lift: 4f, root: 0.68f);
        Tri(o, a, b, tip, -face, colour, 0f, 0f, 1f, lift: 4f, root: 0.68f);
    }

    /// <summary>A small double pyramid (a flower's head, a berry): <paramref name="sides"/> sides, as wide as <paramref name="radius"/>.</summary>
    private static void Gem(LowPolyMesher.Triangles o, Vector3 centre, float radius, float height, int sides, float spin, Color colour, float sway)
    {
        var top = centre + Vector3.Up * height;
        var bottom = centre - Vector3.Up * height;
        for (int k = 0; k < sides; k++)
        {
            float a0 = spin + k * Mathf.Tau / sides, a1 = spin + (k + 1) * Mathf.Tau / sides;
            var p0 = centre + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius;
            var p1 = centre + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius;
            var c = Tint(colour, k % 2 == 0 ? 1f : 0.9f);
            Tri(o, p0, p1, top, Out(centre, p0, p1, top), c, sway, sway, sway);
            var d = Tint(c, 0.75f);
            Tri(o, p1, p0, bottom, Out(centre, p1, p0, bottom), d, sway, sway, sway);
        }
    }

    /// <summary>One flat-shaded triangle (block coordinates) wound to face <paramref name="outward"/>, with its sway marks.</summary>
    /// <remarks>
    /// <paramref name="lift"/> tips the normal toward the sky: thin blades and stems are then lit as the ground
    /// under them is, not dark as their steep sides would be.
    /// </remarks>
    private static void Tri(LowPolyMesher.Triangles o, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color colour, float ma, float mb, float mc,
        float lift = 0f, float root = 1f, float top = 1f)
    {
        var cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        // Godot draws clockwise triangles (seen from the front) as front faces.
        if (cross.Dot(outward) > 0) { (b, c) = (c, b); (mb, mc) = (mc, mb); cross = -cross; }
        float s = ChunkMesher.BlockSize;
        var normal = (-cross).Normalized();
        if (lift > 0) normal = (normal + Vector3.Up * lift).Normalized();
        if (root >= 1f)
        {
            o.Add(a * s, b * s, c * s, normal, colour, ma, mb, mc);
            return;
        }
        // Shaded toward the foot, by how far up each point is (its sway mark against the mark of the top): the
        // plant's own shadow in the thick of it, and where it meets the ground.
        o.Add(a * s, b * s, c * s, normal, normal, normal,
            Tint(colour, Mathf.Lerp(root, 1f, Mathf.Clamp(ma / top, 0f, 1f))),
            Tint(colour, Mathf.Lerp(root, 1f, Mathf.Clamp(mb / top, 0f, 1f))),
            Tint(colour, Mathf.Lerp(root, 1f, Mathf.Clamp(mc / top, 0f, 1f))));
        var uv = o.Uvs;
        uv.Add(new Vector2(ma, 0)); uv.Add(new Vector2(mb, 0)); uv.Add(new Vector2(mc, 0));
    }

    /// <summary>A small, fixed run of numbers from a hash: the same plants in the same place every time.</summary>
    private struct Rng
    {
        private uint _s;
        public Rng(uint seed) => _s = seed | 1u;

        /// <summary>0 (inclusive) to 1 (exclusive).</summary>
        public float Next()
        {
            _s ^= _s << 13;
            _s ^= _s >> 17;
            _s ^= _s << 5;
            return (_s >> 8) / 16777216f;
        }

        public float Range(float a, float b) => a + (b - a) * Next();
    }
}
