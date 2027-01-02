using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.World;

/// <summary>
/// A part of a building that gave way while the building stands on (see <see cref="PhysicsSystem.FoldBay"/>,
/// <see cref="PhysicsSystem.FallIn"/>), for the game's dust, sound and jolt (nothing the rules read): of which
/// building, whether it was the roof over the room (or a stretch of wall), the middle of what went, how many blocks,
/// which way a wall folded ((0, 0) for a roof), and what most of it was made of.
/// </summary>
public readonly record struct GaveWay(int Building, bool Roof, int X, int Y, int Z, int Blocks, int DirX, int DirZ, BlockType Block);

/// <summary>
/// Parts of a house giving way while the rest of it stands (see <see cref="BuildingFrame"/>, and for when they do,
/// <c>Units/CombatSystem.Frames.cs</c>): a stretch of wall folding in with the roof it carried, and the roof over the
/// room falling in. Both come down on the building's own ground and nowhere else, as the whole of it does when it
/// falls (see <see cref="BringDown"/>).
/// </summary>
public sealed partial class PhysicsSystem
{
    /// <summary>Ticks from one stretch of a bay starting to fold to the next along from it, away from where it broke.</summary>
    public const int BayRun = 3;
    /// <summary>Ticks after a bay starts to fold that the roof it carried comes down after it.</summary>
    public const int CarriedDelay = 6;
    /// <summary>Speed (64ths of a block per tick) the roof a bay carried slides toward the gap at.</summary>
    public const int CarriedPull = 10;

    /// <summary>Parts of standing buildings that gave way since pieces last moved (see <see cref="World.GaveWay"/>).</summary>
    public List<GaveWay> GaveWay { get; } = new();

    /// <summary>Stretches of wall that folded in, and roofs that fell in, while their buildings stood, so far (for the screenshot checks; not part of the state).</summary>
    public int BaysFolded { get; private set; }
    public int RoofsFallenIn { get; private set; }

    /// <summary>
    /// A stretch of wall of a building that stands (a bay of its frame) gives way: what is left of the wall above the
    /// footing, with the eaves on it and whatever lies loose on it, folds into the building in stretches of up to
    /// <see cref="PanelWidth"/> columns, the nearest to the point (fromX2, fromZ2) in half blocks first (where the blow
    /// came from: where it broke) and the rest one after another along from there (<see cref="BayRun"/>); and the roof
    /// it carried comes down after it (<see cref="CarriedDelay"/>), sliding toward the gap. All of it is gone from the
    /// world at once, for the caller to count against the building. Returns how many blocks went.
    /// </summary>
    internal int FoldBay(Building b, BuildingBay bay, int fromX2, int fromZ2, int by)
    {
        var shape = b.Shape;
        var blocks = shape.Blocks;
        var pen = (b.X, b.Z, b.MaxX, b.MaxZ);
        var source = Source(b);
        bool alongX = bay.Side is 0 or 2;
        if (fromX2 == int.MinValue || fromZ2 == int.MinValue) (fromX2, fromZ2) = (b.X * 2 + shape.SizeX, b.Z * 2 + shape.SizeZ);
        // What stands of each column of the bay: its wall above the footing and the eave on it.
        int n = bay.To - bay.From + 1;
        var columns = new List<WreckBlock>[n];
        foreach (int[] list in new[] { bay.Walls, bay.Eaves })
            foreach (int k in list)
            {
                if (k >= b.Placed) continue;
                var t = blocks[k];
                int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
                if (_w.Get(x, y, z) != t.Block) continue;
                (columns[(alongX ? t.X : t.Z) - bay.From] ??= new List<WreckBlock>()).Add(new WreckBlock(x, y, z, t.Block));
            }
        int went = 0;
        long sx = 0, sy = 0, sz = 0;
        var counts = new int[256];
        void Count(WreckBlock c)
        {
            went++;
            sx += c.X; sy += c.Y; sz += c.Z;
            counts[(byte)c.Block]++;
        }
        // Where along the side it broke: as near the blow as the bay reaches.
        int at2 = alongX ? fromX2 - b.X * 2 : fromZ2 - b.Z * 2;
        int from = -1;
        for (int i = 0; i <= n; i++)
        {
            if (i < n && columns[i] != null)
            {
                if (from < 0) from = i;
                continue;
            }
            if (from < 0) continue;
            // The columns from..i-1 stand side by side: in even stretches of at most PanelWidth.
            int count = i - from, panels = (count + PanelWidth - 1) / PanelWidth;
            for (int p = 0; p < panels; p++)
            {
                int c0 = from + count * p / panels, c1 = from + count * (p + 1) / panels;
                var cells = new List<WreckBlock>();
                for (int c = c0; c < c1; c++) cells.AddRange(columns[c]);
                cells.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
                foreach (var c in cells) Count(c);
                int along2 = (bay.From + c0) * 2 + (c1 - c0) - at2; // from where it broke to the stretch's middle, in half blocks
                int delay = Math.Abs(along2) / (2 * PanelWidth) * BayRun;
                if (Tip(cells, bay.DirX, bay.DirZ, 0, by, source, b.Y, pen, delay, loose: true) is { } t) ThrowRiders(t);
            }
            from = -1;
        }
        // The roof it carried, after it: one piece, sliding toward the gap.
        _found.Clear();
        foreach (int k in bay.Carried)
        {
            if (k >= b.Placed) continue;
            var t = blocks[k];
            int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
            if (_w.Get(x, y, z) != t.Block) continue;
            _found.Add(Key(x, y, z));
            Count(new WreckBlock(x, y, z, t.Block));
        }
        if (_found.Count > 0)
        {
            var s = Start(0, CarriedDelay);
            (s.VelX, s.VelZ) = (-bay.DirX * CarriedPull, -bay.DirZ * CarriedPull);
            s.By = by;
            s.From = source;
            (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = pen;
        }
        if (went == 0) return 0;
        BaysFolded++;
        GaveWay.Add(new GaveWay(b.Id, false, (int)(sx / went), (int)(sy / went), (int)(sz / went), went, bay.DirX, bay.DirZ, Most(counts)));
        return went;
    }

    /// <summary>
    /// The roof over the room of a building that stands falls in: what is left of it (see <see cref="BuildingFrame.Roof"/>;
    /// the eaves stay on the walls) comes down into the room in chunks of three columns by three, in a wave from the
    /// chunk nearest the point (fromX2, fromZ2) in half blocks (where it broke), each pulled toward the middle, as the
    /// roof of a building that caves in goes (see <see cref="PlanCaveIn"/>). All of it is gone from the world at
    /// once, for the caller to count against the building; each chunk hangs until the wave reaches it (see
    /// <see cref="FallingSection.Started"/>). Returns how many blocks went.
    /// </summary>
    internal int FallIn(Building b, int fromX2, int fromZ2, int by)
    {
        var shape = b.Shape;
        if (shape.Frame is not { } frame) return 0;
        var blocks = shape.Blocks;
        int mx2 = b.X * 2 + shape.SizeX, mz2 = b.Z * 2 + shape.SizeZ;
        if (fromX2 == int.MinValue || fromZ2 == int.MinValue) (fromX2, fromZ2) = (mx2, mz2);
        int ex2 = Math.Clamp(fromX2, b.X * 2, b.MaxX * 2 + 2), ez2 = Math.Clamp(fromZ2, b.Z * 2, b.MaxZ * 2 + 2);
        var chunks = new SortedDictionary<int, List<WreckBlock>>();
        int went = 0;
        long sx = 0, sy = 0, sz = 0;
        Span<int> counts = stackalloc int[256];
        foreach (int k in frame.Roof)
        {
            if (k >= b.Placed) continue;
            var t = blocks[k];
            int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
            if (_w.Get(x, y, z) != t.Block) continue;
            int key = (t.Z / 3) * 64 + t.X / 3;
            if (!chunks.TryGetValue(key, out var list)) chunks[key] = list = new List<WreckBlock>();
            list.Add(new WreckBlock(x, y, z, t.Block));
            went++;
            sx += x; sy += y; sz += z;
            counts[(byte)t.Block]++;
        }
        if (went == 0) return 0;
        int near2 = int.MaxValue;
        foreach (var list in chunks.Values)
        {
            var (cx2, cz2) = Middle(list);
            near2 = Math.Min(near2, Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2)));
        }
        var source = Source(b);
        foreach (var (key, list) in chunks)
        {
            var (cx2, cz2) = Middle(list);
            int d2 = Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2)) - near2;
            int jitter = (int)(DeterministicRandom.Hash(key, 1, _sim.Seed ^ ((ulong)b.Id * 0x9E3779B97F4A7C15UL)) % 2u);
            _found.Clear();
            foreach (var c in list) _found.Add(Key(c.X, c.Y, c.Z));
            var s = Start(0, Math.Min(d2 * RoofWave, MaxWave) + jitter);
            (s.VelX, s.VelZ) = Away(mx2 - cx2, mz2 - cz2, RoofPull);
            s.By = by;
            s.From = source;
            (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = (b.X, b.Z, b.MaxX, b.MaxZ);
        }
        RoofsFallenIn++;
        GaveWay.Add(new GaveWay(b.Id, true, (int)(sx / went), (int)(sy / went), (int)(sz / went), went, 0, 0, Most(counts)));
        return went;
    }

    /// <summary>The block there are most of by those counts (the first in <see cref="BlockType"/> where two are as common); air for none.</summary>
    private static BlockType Most(ReadOnlySpan<int> counts)
    {
        int best = 0;
        for (int k = 1; k < counts.Length; k++)
            if (counts[k] > counts[best]) best = k;
        return counts[best] == 0 ? BlockType.Air : (BlockType)best;
    }
}
