using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The cuts axes have made in standing trees: a notch in the trunk on each side a worker chops from, that every
/// stroke opens wider and drives deeper until the tree comes down on the little that is left. The rules know only
/// how far each worker is through its tree (<see cref="EconomySystem.Felling"/>); the notch is how that looks, kept
/// here by the trunk's place in the world and cut into the trunk's shape where it is drawn
/// (<see cref="LowPolyFoliage"/>, standing in its chunk or falling). A cut never closes up again: a worker called
/// away and come back finds the tree as it left it. Nothing here is part of the game state.
/// </summary>
public static class TreeCuts
{
    /// <summary>
    /// One side's cut: which side (the way from the trunk's middle to whoever chops there), how deep at its inmost
    /// (<see cref="Depth"/>: in half-widths of the trunk, 1 the middle of it, 2 right through) and how wide it gapes
    /// at the bark (<see cref="Open"/>, blocks).
    /// </summary>
    public readonly record struct Cut(float DirX, float DirZ, float Depth, float Open);

    /// <summary>The cuts in one tree.</summary>
    public sealed class Notch
    {
        /// <summary>The trunk's columns: its west and north edge and how many it is across.</summary>
        public int X0 { get; init; }
        public int Z0 { get; init; }
        public int Size { get; init; }
        /// <summary>How high the cuts' inmost edge is (world blocks): where the axe lands.</summary>
        public float Apex { get; init; }
        /// <summary>The block levels the cuts reach across, at their widest.</summary>
        public int Low { get; init; }
        public int High { get; init; }
        /// <summary>The cuts as they stand; replaced whole when one deepens, so a chunk being meshed sees one state of them.</summary>
        public volatile Cut[] Cuts = Array.Empty<Cut>();

        public float CentreX => X0 + Size * 0.5f;
        public float CentreZ => Z0 + Size * 0.5f;
    }

    /// <summary>How deep a cut is with the first stroke and with the last (half-widths of the trunk): the tree falls on the hinge that is left.</summary>
    public const float FirstDepth = 0.25f, FullDepth = 1.7f;

    /// <summary>Of how wide a cut gapes: the part below its inmost edge (the lower face is the flatter one).</summary>
    public const float Below = 0.42f;

    /// <summary>Cuts a tree can have: one a side.</summary>
    private const int MostCuts = 4;

    // By every block of trunk a notch reaches across (read by the chunk meshers' threads), and by the trunk's corner.
    private static readonly ConcurrentDictionary<(int, int, int), Notch> ByBlock = new();
    private static readonly Dictionary<(int, int), Notch> ByTrunk = new();
    private static readonly List<(int, int)> Gone = new();
    private static volatile int _count;
    private static long _cuts, _deepened;
    private static int _sweep;

    /// <summary>For <c>print</c>: the trees with a cut in them now, the cuts begun and the times one was driven deeper.</summary>
    public static string Describe() => $"tree_cuts={ByTrunk.Count} cuts_begun={_cuts} cuts_deepened={_deepened}";

    /// <summary>The cuts in the tree a block of trunk belongs to, if it has any there. Safe from any thread.</summary>
    public static Notch? At(int x, int y, int z) => _count > 0 && ByBlock.TryGetValue((x, y, z), out var n) ? n : null;

    /// <summary>How deep a worker <paramref name="progress"/> (0 to 1) through a tree has cut (half-widths of the trunk).</summary>
    public static float DepthAt(float progress) => FirstDepth + (FullDepth - FirstDepth) * Math.Clamp(progress, 0f, 1f);

    /// <summary>How wide the cut of a worker <paramref name="progress"/> through a trunk <paramref name="size"/> columns across gapes (blocks).</summary>
    public static float OpenAt(float progress, int size) => (0.3f + 0.5f * Math.Clamp(progress, 0f, 1f)) * (0.05f + 0.85f * size);

    /// <summary>Forgets every cut (a new match).</summary>
    public static void Clear()
    {
        ByBlock.Clear();
        ByTrunk.Clear();
        _count = 0;
        _cuts = _deepened = 0;
    }

    /// <summary>
    /// A worker standing at (<paramref name="fromX"/>, <paramref name="fromZ"/>), its feet at <paramref name="feetY"/>
    /// (world blocks), <paramref name="progress"/> (0 to 1) through the tree with trunk block (x, y, z), has cut it
    /// that far: its side's cut is begun or driven deeper, and the trunk drawn again. With
    /// <paramref name="strokeY"/> (world blocks, or NaN) the cut is begun at the height the axe landed. A worker seen
    /// only from far off (<paramref name="coarse"/>) cuts in a few big steps, so its tree is not drawn again at
    /// every stroke. True if the cut changed.
    /// </summary>
    public static bool Chop(VoxelWorld w, int x, int y, int z, float fromX, float fromZ, float feetY, float progress, float strokeY, bool coarse)
    {
        if (!BlockInfo.IsTrunk(w.Get(x, y, z))) return false;
        var (x0, z0, size) = Trees.Footprint(w, x, z);
        var (baseY, topY) = Harvest.Span(w, x, y, z);
        if (size > 1)
        {
            // A thin tree in a land of big ones (planted, conjured) is cut as the thin tree it is.
            int level = Math.Min(topY, baseY + 1);
            bool whole = true;
            for (int cz = z0; cz < z0 + size && whole; cz++)
            for (int cx = x0; cx < x0 + size && whole; cx++)
                whole = BlockInfo.IsTrunk(w.Get(cx, level, cz));
            if (!whole) (x0, z0, size) = (x, z, 1);
        }
        if (!ByTrunk.TryGetValue((x0, z0), out var notch))
        {
            // Where the axe lands: as high as it was seen to, or a worker's swing above its feet; clear of the ground
            // and well under the top of the trunk, or the tree is too small to show a cut.
            float most = OpenAt(1f, size);
            float apex = float.IsNaN(strokeY) ? feetY + 0.85f : strokeY;
            float lowest = Math.Max(baseY, feetY) + Below * most + 0.1f, highest = topY - (1f - Below) * most - 0.25f;
            if (highest < lowest) return false;
            apex = Math.Clamp(apex, lowest, Math.Min(highest, lowest + 0.9f));
            notch = new Notch
            {
                X0 = x0, Z0 = z0, Size = size, Apex = apex,
                Low = (int)MathF.Floor(apex - Below * most), High = (int)MathF.Floor(apex + (1f - Below) * most),
            };
            ByTrunk[(x0, z0)] = notch;
            for (int ly = notch.Low; ly <= notch.High; ly++)
            for (int cz = z0; cz < z0 + size; cz++)
            for (int cx = x0; cx < x0 + size; cx++)
                ByBlock[(cx, ly, cz)] = notch;
            _count = ByTrunk.Count;
        }

        float dx = fromX - notch.CentreX, dz = fromZ - notch.CentreZ, far = MathF.Sqrt(dx * dx + dz * dz);
        if (far < 1e-3f) return false;
        (dx, dz) = (dx / far, dz / far);
        var cuts = notch.Cuts;
        // Its side's cut: the one already there that faces it most nearly, or a new one.
        int mine = -1;
        float best = 0.7f;
        for (int k = 0; k < cuts.Length; k++)
        {
            float dot = cuts[k].DirX * dx + cuts[k].DirZ * dz;
            if (dot > best) (mine, best) = (k, dot);
        }
        if (mine < 0 && cuts.Length >= MostCuts) return false;
        float had = mine < 0 ? 0f : cuts[mine].Depth, depth = Math.Min(DepthAt(progress), MostDepth(cuts, mine, dx, dz));
        // From far off: begun once there is something to see, then deeper a fifth of the way at a time.
        if (coarse && (mine < 0 ? progress < 0.05f : depth < had + (FullDepth - FirstDepth) * 0.2f && progress < 0.999f)) return false;
        if (depth < had + 0.004f) return false;
        var next = new Cut[mine < 0 ? cuts.Length + 1 : cuts.Length];
        Array.Copy(cuts, next, cuts.Length);
        if (mine < 0)
        {
            mine = cuts.Length;
            next[mine] = new Cut(dx, dz, depth, OpenAt(progress, notch.Size));
            _cuts++;
        }
        else next[mine] = cuts[mine] with { Depth = depth, Open = Math.Max(cuts[mine].Open, OpenAt(progress, notch.Size)) };
        _deepened++;
        notch.Cuts = next;
        Redraw(notch);
        return true;
    }

    /// <summary>
    /// How deep the cut on side (dx, dz) may go with the others as deep as they are: a cut from across the trunk or
    /// from beside it stops short of meeting them, so the tree always stands on something.
    /// </summary>
    private static float MostDepth(Cut[] cuts, int mine, float dx, float dz)
    {
        float most = FullDepth;
        for (int k = 0; k < cuts.Length; k++)
            if (k != mine && cuts[k].DirX * dx + cuts[k].DirZ * dz < 0.3f)
                most = Math.Min(most, FullDepth + 0.05f - cuts[k].Depth);
        return Math.Max(most, FirstDepth * 0.5f);
    }

    /// <summary>
    /// The tree with a trunk in column (x, z) is coming down: the last stroke went as far through it as a cut goes.
    /// Called before the falling tree is drawn, so it falls with its cut in it. Its cuts, if it has any: where it
    /// breaks, the tree going over and the stump staying (see <see cref="LowPolyFoliage.CutPart"/>).
    /// </summary>
    public static Notch? Felled(VoxelWorld w, int x, int z)
    {
        if (ByTrunk.Count == 0) return null;
        var (x0, z0, _) = Trees.Footprint(w, x, z);
        if (!ByTrunk.TryGetValue((x0, z0), out var notch) && !ByTrunk.TryGetValue((x, z), out notch)) return null;
        var cuts = notch.Cuts;
        if (cuts.Length == 0) return null;
        // The deepest cut is the one that brought it down.
        int deepest = 0;
        for (int k = 1; k < cuts.Length; k++)
            if (cuts[k].Depth > cuts[deepest].Depth) deepest = k;
        var next = (Cut[])cuts.Clone();
        var c = cuts[deepest];
        next[deepest] = c with { Depth = Math.Max(c.Depth, MostDepth(cuts, deepest, c.DirX, c.DirZ)), Open = Math.Max(c.Open, OpenAt(1f, notch.Size)) };
        notch.Cuts = next;
        return notch;
    }

    /// <summary>
    /// Forgets the cuts of trees that are gone (felled, burned, fallen with the ground), a moment after they went:
    /// a tree grown there later is whole. Called every frame; looks about once a second.
    /// </summary>
    public static void Sweep(VoxelWorld w)
    {
        if (ByTrunk.Count == 0 || ++_sweep % 60 != 0) return;
        Gone.Clear();
        foreach (var (key, notch) in ByTrunk)
        {
            bool stands = false;
            for (int cz = notch.Z0; cz < notch.Z0 + notch.Size && !stands; cz++)
            for (int cx = notch.X0; cx < notch.X0 + notch.Size && !stands; cx++)
                stands = BlockInfo.IsTrunk(w.Get(cx, notch.Low, cz)) || BlockInfo.IsTrunk(w.Get(cx, notch.High, cz));
            if (!stands) Gone.Add(key);
        }
        foreach (var key in Gone)
        {
            var notch = ByTrunk[key];
            ByTrunk.Remove(key);
            for (int ly = notch.Low; ly <= notch.High; ly++)
            for (int cz = notch.Z0; cz < notch.Z0 + notch.Size; cz++)
            for (int cx = notch.X0; cx < notch.X0 + notch.Size; cx++)
                ByBlock.TryRemove(new KeyValuePair<(int, int, int), Notch>((cx, ly, cz), notch));
        }
        _count = ByTrunk.Count;
    }

    /// <summary>Has the chunks the notch's blocks are in drawn again.</summary>
    private static void Redraw(Notch notch)
    {
        for (int ly = notch.Low; ly <= notch.High; ly++)
        for (int cz = notch.Z0; cz < notch.Z0 + notch.Size; cz++)
        for (int cx = notch.X0; cx < notch.X0 + notch.Size; cx++)
            ChunkRenderer.Redraw(cx, ly, cz);
    }
}
