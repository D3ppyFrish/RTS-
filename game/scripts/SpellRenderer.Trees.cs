using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Trees that spring up are drawn growing. The rules stand a tree full-grown in a tick (a grove called up by Grow
/// Forest, the tree a fallen treant or elf leaves, those that come up round the wildwood queen, a forester's
/// sapling grown) and note each for a few ticks with the blocks it set (<see cref="SpellSystem.Sprung"/>). Here the
/// chunks go on drawing what was there before (<see cref="ChunkRenderer.SetVeil"/>) while the trees, meshed as the
/// chunks will draw them (<see cref="LowPolyPieces"/>), come up out of the ground: the trunk shoots up thin and
/// thickens, whipping a little as it stops, and the crown rides up on it as small clumps that swell and spread out
/// to where they belong. Each tree ends exactly as the chunks draw it, and is taken away once they have. The trees
/// of a grove come up one after another, away from those who called them. Nothing here is part of the game state.
/// </summary>
public partial class SpellRenderer
{
    /// <summary>A tree of a <see cref="Kind.TreeGrow"/> as it is drawn growing.</summary>
    public sealed class GrownTree
    {
        /// <summary>The middle of the foot of its trunk (metres).</summary>
        public Vector3 Base;
        /// <summary>How tall it stands and how far its crown reaches from its trunk (metres).</summary>
        public float Height, Reach;
        /// <summary>Seconds after the tick it sprang up in that it starts to grow.</summary>
        public float Delay;
        /// <summary>How it came to spring up: by magic, or a sapling grown.</summary>
        public Sprout How;
        /// <summary>What its crown is made of.</summary>
        public BlockType Leaf = BlockType.Leaves;
        /// <summary>A number of its own, 0 to 1.</summary>
        public float Own;
        internal SprungTree Sprung = null!;
    }

    /// <summary>Columns apart at most that trees sprung up in one tick are drawn as one growth.</summary>
    private const int GroveReach = 16;

    private long _treesSprung;
    private readonly List<Shift> _groves = new();

    /// <summary>The trees that sprang up in <paramref name="tick"/> start to grow: those of one cause, one side and one place together.</summary>
    private void SproutTrees(long tick)
    {
        var sprung = _sim.Spells.Sprung;
        int first = sprung.Count;
        while (first > 0 && sprung[first - 1].Tick == tick) first--;
        if (first == sprung.Count) return;
        _groves.Clear();
        var foot = new List<(int X, int Y, int Z)>(1);
        for (int k = first; k < sprung.Count; k++)
        {
            var tree = sprung[k];
            Shift? s = null;
            foreach (var g in _groves)
            {
                if (g.Owner != tree.Owner || g.Trees[0].How != tree.How) continue;
                foreach (var other in g.Trees)
                    if (Math.Abs(other.Sprung.X - tree.X) <= GroveReach && Math.Abs(other.Sprung.Z - tree.Z) <= GroveReach) { s = g; break; }
                if (s != null) break;
            }
            if (s == null)
            {
                foot.Clear();
                foot.Add((tree.X, tree.Y, tree.Z));
                _groves.Add(s = Begin(Kind.TreeGrow, tree.Owner, foot));
                s.Blocks.Clear();
                s.Veiled = new();
            }
            float half = tree.Size * 0.5f;
            var grown = new GrownTree
            {
                Base = new Vector3(tree.X + half, tree.Y, tree.Z + half) * Bs,
                How = tree.How,
                Sprung = tree,
                Own = (LowPolyMesher.Hash(tree.X, 0x7EE, tree.Z) & 0xFFFF) / 65535f,
            };
            for (int j = 0; j < tree.Blocks.Count; j++)
            {
                var b = tree.Blocks[j];
                // What was there before the first of them: a trunk may go through the crown of one grown a moment before it.
                s.Veiled!.TryAdd(b, tree.Was[j]);
                var now = _sim.World.Get(b.X, b.Y, b.Z);
                if (BlockInfo.IsLeaves(now)) grown.Leaf = now;
                grown.Height = Math.Max(grown.Height, (b.Y + 1 - tree.Y) * Bs);
                grown.Reach = Math.Max(grown.Reach, Math.Max(Math.Abs(b.X + 0.5f - tree.X - half), Math.Abs(b.Z + 0.5f - tree.Z - half)) * Bs);
            }
            s.Trees.Add(grown);
            s.Blocks.Add((tree.X, tree.Y, tree.Z));
            s.Columns[(tree.X, tree.Z)] = (tree.Y, tree.Y);
            _treesSprung++;
        }
        foreach (var s in _groves)
        {
            if (s.Trees.Count > 1) Realign(s);
            // The chunks that draw any of it: a tree stands taller than a chunk, and its crown reaches into those beside.
            var chunks = new HashSet<(int, int, int)>();
            s.Marks = new();
            foreach (var b in s.Veiled!.Keys)
                if (chunks.Add((b.X / S, b.Y / S, b.Z / S))) s.Marks.Add(b);
            // Drawn growing only as low-poly trees; the other looks stand them at a stroke, with the rest of it.
            if (LowPolyFoliage.On) Veil(s);
            else s.Veiled = null;
        }
    }

    /// <summary>The line of a growth of several trees: through their trunks, the way they lie longest.</summary>
    private static void Realign(Shift s)
    {
        float mx = 0f, mz = 0f;
        foreach (var t in s.Trees) (mx, mz) = (mx + t.Base.X, mz + t.Base.Z);
        (mx, mz) = (mx / s.Trees.Count, mz / s.Trees.Count);
        float sxx = 0f, szz = 0f, sxz = 0f;
        foreach (var t in s.Trees)
        {
            float dx = t.Base.X - mx, dz = t.Base.Z - mz;
            (sxx, szz, sxz) = (sxx + dx * dx, szz + dz * dz, sxz + dx * dz);
        }
        float turn = Math.Abs(sxz) < 1e-3f && Math.Abs(sxx - szz) < 1e-3f ? 0f : 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
        float ax = Mathf.Cos(turn), az = Mathf.Sin(turn), t0 = float.MaxValue, t1 = float.MinValue, wide = 0f;
        foreach (var t in s.Trees)
        {
            float dx = t.Base.X - mx, dz = t.Base.Z - mz, along = dx * ax + dz * az;
            (t0, t1, wide) = (Math.Min(t0, along), Math.Max(t1, along), Math.Max(wide, Math.Abs(dx * az - dz * ax)));
        }
        float y = s.Level * Bs;
        s.From = new Vector3(mx + ax * (t0 - 0.5f * Bs), y, mz + az * (t0 - 0.5f * Bs));
        s.To = new Vector3(mx + ax * (t1 + 0.5f * Bs), y, mz + az * (t1 + 0.5f * Bs));
        s.Half = wide + 0.5f * Bs;
        s.Wave = Math.Clamp(0.07f * s.From.DistanceTo(s.To) / Bs, 0f, 0.7f);
    }

    /// <summary>
    /// When each tree of a growth starts: a grove's one after another along its line (which runs away from its
    /// casters by now, see <see cref="FindCasters"/>), each a moment early or late; others at once, or nearly.
    /// </summary>
    private static void StaggerTrees(Shift s)
    {
        foreach (var t in s.Trees)
            t.Delay = t.How == Sprout.Grove ? s.Begins(s.Along(t.Base.X, t.Base.Z)) + s.Lag * t.Own : 0.3f * s.Lag * t.Own;
        if (s.Trees.Count > 0 && s.Trees[0].How != Sprout.Grove) (s.Start, s.Wave, s.Lag) = (0f, 0f, 0.3f * s.Lag);
    }

    /// <summary>
    /// The trees of a growth as they stand full-grown, meshed together as the chunks will draw them, each triangle
    /// dealt to the tree it is of: wood to the trunk it is nearest, and each clump of leaves, whole, to the trunk its
    /// middle is nearest.
    /// </summary>
    private Piece? BuildTrees(Shift s)
    {
        if (s.Veiled == null || !LowPolyFoliage.On) return null;
        var w = _sim.World;
        var blocks = new Dictionary<(int X, int Y, int Z), BlockType>();
        foreach (var at in s.Veiled.Keys)
        {
            // Under the fog of war the land is drawn as it was last seen: nothing grows there.
            if (!_fog.Sees(at.X, at.Z)) continue;
            var now = w.Get(at.X, at.Y, at.Z);
            if (LowPolyFoliage.IsTree(now)) blocks[at] = now;
        }
        if (blocks.Count == 0) return null;
        var plain = new LowPolyMesher.Triangles();
        var marked = new LowPolyMesher.Triangles();
        LowPolyPieces.Build(blocks, plain, marked);
        int n = marked.Count - marked.Count % 3;
        if (n == 0) return null;

        var p = new Piece { Base = new Vector3[n], Now = new Vector3[n], Centre = new Vector3[n], Tree = new int[n], Leaf = new bool[n], Own = new float[n], U = new float[n] };
        marked.Vertices.CopyTo(0, p.Base, 0, n);
        marked.Vertices.CopyTo(0, p.Now, 0, n);
        var normals = new Vector3[n];
        var colours = new Color[n];
        var uvs = new Vector2[n];
        marked.Normals.CopyTo(0, normals, 0, n);
        marked.Colors.CopyTo(0, colours, 0, n);
        if (marked.Uvs.Count >= n) marked.Uvs.CopyTo(0, uvs, 0, n);

        // Clumps of leaves: triangles that share a corner are of one clump.
        var parent = new int[n / 3];
        for (int k = 0; k < parent.Length; k++) parent[k] = k;
        int Find(int k)
        {
            while (parent[k] != k) k = parent[k] = parent[parent[k]];
            return k;
        }
        var corners = new Dictionary<(int, int, int), int>();
        for (int i = 0; i < n; i += 3)
        {
            p.Leaf[i] = p.Leaf[i + 1] = p.Leaf[i + 2] = Math.Abs(colours[i].A - LowPolyFoliage.SmoothLeafMark) < 0.02f;
            if (!p.Leaf[i]) continue;
            for (int k = 0; k < 3; k++)
            {
                var v = p.Base[i + k];
                var key = (Mathf.RoundToInt(v.X * 256f), Mathf.RoundToInt(v.Y * 256f), Mathf.RoundToInt(v.Z * 256f));
                if (corners.TryGetValue(key, out int other)) parent[Find(i / 3)] = Find(other);
                else corners[key] = i / 3;
            }
        }
        var clumps = new Dictionary<int, (Vector3 Sum, int N)>();
        for (int i = 0; i < n; i += 3)
        {
            if (!p.Leaf[i]) continue;
            int root = Find(i / 3);
            var sum = p.Base[i] + p.Base[i + 1] + p.Base[i + 2];
            clumps[root] = clumps.TryGetValue(root, out var c) ? (c.Sum + sum, c.N + 3) : (sum, 3);
        }
        int Nearest(Vector3 at)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int k = 0; k < s.Trees.Count; k++)
            {
                var b = s.Trees[k].Base;
                float d = (at.X - b.X) * (at.X - b.X) + (at.Z - b.Z) * (at.Z - b.Z);
                if (d < least) (best, least) = (k, d);
            }
            return best;
        }
        var treeOf = new Dictionary<int, int>();
        for (int i = 0; i < n; i += 3)
        {
            int tree;
            Vector3 middle;
            if (p.Leaf[i])
            {
                int root = Find(i / 3);
                middle = clumps[root].Sum / clumps[root].N;
                if (!treeOf.TryGetValue(root, out tree)) treeOf[root] = tree = Nearest(middle);
            }
            else
            {
                tree = Nearest((p.Base[i] + p.Base[i + 1] + p.Base[i + 2]) / 3f);
                middle = s.Trees[tree].Base;
            }
            for (int k = 0; k < 3; k++)
            {
                (p.Tree[i + k], p.Centre[i + k]) = (tree, middle);
                p.Own[i + k] = p.Leaf[i] ? (LowPolyMesher.Hash(Mathf.RoundToInt(middle.X * 64f), Mathf.RoundToInt(middle.Y * 64f), Mathf.RoundToInt(middle.Z * 64f)) & 0xFFFF) / 65535f : 0f;
                // As tall as it is drawn: a little more than its blocks, by its crown's swell.
                var t = s.Trees[tree];
                t.Height = Math.Max(t.Height, p.Base[i + k].Y - t.Base.Y);
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = p.Now;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        p.Arrays = arrays;
        p.Mesh = new ArrayMesh();
        p.Node = new MeshInstance3D { Mesh = p.Mesh, MaterialOverride = _material };
        AddChild(p.Node);
        return p;
    }

    /// <summary>How far through its growth (0 to 1) a tree of a growth is, <paramref name="t"/> seconds after the tick it sprang up in.</summary>
    public static float Grown(Shift s, GrownTree tree, float t) => Math.Clamp((t - tree.Delay) / Math.Max(0.01f, s.Move), 0f, 1f);

    /// <summary>How much of its height (0 to 1, a little over as it stops) a tree has, that far through its growth.</summary>
    public static float Risen(float u) => Heave(Math.Min(1f, u / 0.72f));

    /// <summary>How far a clump of leaves has swollen (0 to 1, a little over as it stops), that far through its tree's growth and with its own lateness.</summary>
    public static float Opened(float u, float own)
    {
        // A bud of it on the tip from the first, a fifth its size, that swells once the trunk is well up.
        float bud = Bud * Mathf.SmoothStep(0f, 0.1f, u), from = 0.2f + 0.1f * own;
        return u <= from ? bud : bud + (1f - bud) * Heave(Math.Min(1f, (u - from) / (0.74f - from)));
    }

    /// <summary>The size of a crown's clumps while they are a bud on the tip of the shoot, of their full size.</summary>
    private const float Bud = 0.2f;

    /// <summary>Puts the trees of a growth where they have got to, <paramref name="t"/> seconds after the tick they sprang up in.</summary>
    private void MoveTrees(Shift s, Piece p, float t)
    {
        bool busy = false;
        for (int i = 0; i < p.Base.Length; i++)
        {
            var tree = s.Trees[p.Tree[i]];
            float u = Grown(s, tree, t);
            if (u > 0f && u < 1f) busy = true;
            p.U[i] = u;
            Vector3 v = p.Base[i], b = tree.Base;
            if (u >= 1f)
            {
                p.Now[i] = v;
                continue;
            }
            // The trunk shoots up, thin, and thickens as it slows; it whips a little as it stops, most at the top.
            float rise = Risen(u), girth = 0.22f + 0.78f * Mathf.SmoothStep(0f, 0.9f, u);
            float high = Math.Clamp((v.Y - b.Y) / Math.Max(0.01f, tree.Height), 0f, 1f), bend = tree.Own * Mathf.Tau;
            float whip = 0.3f * Bs * Mathf.Sin(u * 15f + tree.Own * 5f) * (1f - u) * Mathf.SmoothStep(0.15f, 0.6f, u) * high * high;
            if (p.Leaf[i])
            {
                // Its crown rides up on it, each clump of it small and close to the trunk, then swelling and spreading out.
                var c = p.Centre[i];
                float spread = Bud + (1f - Bud) * Mathf.SmoothStep(0.15f, 0.9f, u), open = Opened(u, p.Own[i]);
                var at = new Vector3(b.X + (c.X - b.X) * spread, b.Y + (c.Y - b.Y) * rise, b.Z + (c.Z - b.Z) * spread);
                v = at + (v - c) * open;
            }
            else v = new Vector3(b.X + (v.X - b.X) * girth, b.Y + (v.Y - b.Y) * rise, b.Z + (v.Z - b.Z) * girth);
            p.Now[i] = new Vector3(v.X + whip * Mathf.Cos(bend), v.Y, v.Z + whip * Mathf.Sin(bend));
        }
        // What has not started to grow is not there: drawn as a point.
        for (int i = 0; i + 2 < p.Base.Length; i += 3)
            if (p.U[i] <= 0f) p.Now[i + 1] = p.Now[i + 2] = p.Now[i];
        if (!busy && p.Rested) return;
        p.Rested = !busy;
        p.Arrays[(int)Mesh.ArrayType.Vertex] = p.Now;
        p.Mesh.ClearSurfaces();
        p.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, p.Arrays);
    }
}
