using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.World;

/// <summary>
/// A part of a building that gave way while the building stands on (see <see cref="PhysicsSystem.FoldBay"/>,
/// <see cref="PhysicsSystem.FallIn"/>), for the game's dust, sound and jolt (nothing the rules read): of which
/// building, whether it was the roof over the room (or a stretch of wall), the middle of what went, how many blocks,
/// which way a wall folded ((0, 0) for a roof, and for a wall that burnt where it stood), what most of it was made
/// of, and whether fire took it (see <see cref="PhysicsSystem.BurnPart"/>).
/// </summary>
public readonly record struct GaveWay(int Building, bool Roof, int X, int Y, int Z, int Blocks, int DirX, int DirZ, BlockType Block, bool Burnt = false);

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
    /// <summary>
    /// Ticks a fire takes to cross a column of a roof it burns through (see <see cref="FallIn"/>): slow enough that it
    /// is seen to cross it, whatever each block's own moment (<see cref="BurnJitter"/>).
    /// </summary>
    public const int FireRun = 8;
    /// <summary>
    /// Speed (64ths of a block per tick) what falls of a wall that burns down (its charred timbers, the tiles on it) is
    /// thrown into the room at: enough to be clear of the wall before it has dropped a level, onto what still hangs there.
    /// </summary>
    public const int CharredPush = 12;

    /// <summary>Parts of standing buildings that gave way since pieces last moved (see <see cref="World.GaveWay"/>).</summary>
    public List<GaveWay> GaveWay { get; } = new();

    /// <summary>Stretches of wall that folded in, and roofs that fell in, while their buildings stood, so far (for the screenshot checks; not part of the state).</summary>
    public int BaysFolded { get; private set; }
    public int RoofsFallenIn { get; private set; }
    /// <summary>Of those, the ones fire took: bays that burnt down where they stood and roofs that burnt through (not part of the state).</summary>
    public int PartsBurnt { get; private set; }

    /// <summary>
    /// A stretch of wall of a building that stands (a bay of its frame) gives way: what is left of the wall above the
    /// footing, with the eaves on it and whatever lies loose on it, folds into the building in stretches of up to
    /// <see cref="PanelWidth"/> columns, the nearest to the point (fromX2, fromZ2) in half blocks first (where the blow
    /// came from: where it broke) and the rest one after another along from there (<see cref="BayRun"/>); and the roof
    /// it carried comes down after it (<see cref="CarriedDelay"/>), sliding toward the gap. All of it is gone from the
    /// world at once, for the caller to count against the building. Returns how many blocks went.
    ///
    /// With <paramref name="fire"/> (fire is what has the building), a bay that is at least half timber and thatch
    /// does not fold: it burns down where it stands, from the roof it carried to the footing (see <see cref="BurnPart"/>).
    /// </summary>
    internal int FoldBay(Building b, BuildingBay bay, int fromX2, int fromZ2, int by, bool fire = false)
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
        if (fire && Burns(blocks, bay.Walls))
        {
            // A wall of timber: the fire works down it from the roof it carried, a level every BurnTicks.
            var wall = new List<WreckBlock>();
            foreach (var column in columns)
                if (column != null) wall.AddRange(column);
            var carried = new List<WreckBlock>();
            foreach (int k in bay.Carried)
            {
                if (k >= b.Placed) continue;
                var t = blocks[k];
                int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
                if (_w.Get(x, y, z) == t.Block) carried.Add(new WreckBlock(x, y, z, t.Block));
            }
            int top = int.MinValue;
            foreach (var c in wall) top = Math.Max(top, c.Y);
            foreach (var c in carried) top = Math.Max(top, c.Y);
            // What falls of the wall falls into the room, clear of what still hangs under it; the roof straight down.
            BurnPart(b, carried, c => (top - c.Y) * BurnTicks, 0, 0, by, source);
            BurnPart(b, wall, c => (top - c.Y) * BurnTicks, bay.DirX * CharredPush, bay.DirZ * CharredPush, by, source);
            wall.AddRange(carried);
            if (wall.Count == 0) return 0;
            BaysFolded++;
            PartsBurnt++;
            GaveWay.Add(Gave(b, false, wall, 0, 0, true));
            return wall.Count;
        }
        // Where along the side it broke: as near the blow as the bay reaches.
        int at2 = Math.Clamp(alongX ? fromX2 - b.X * 2 : fromZ2 - b.Z * 2, bay.From * 2, (bay.To + 1) * 2);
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
                int delay = Math.Abs(along2) * BayRun / (2 * PanelWidth);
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
    ///
    /// With <paramref name="fire"/> (fire is what has the building), a roof that is at least half thatch or timber
    /// does not fall in chunks: it burns through, block after block, outwards from where it broke
    /// (<see cref="FireRun"/> ticks a column; see <see cref="BurnPart"/>).
    /// </summary>
    internal int FallIn(Building b, int fromX2, int fromZ2, int by, bool fire = false)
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
        var source = Source(b);
        if (fire && Burns(blocks, frame.Roof))
        {
            // A roof of thatch or timber: the fire crosses it from where it broke, the nearest block at once.
            var all = new List<WreckBlock>(went);
            foreach (var list in chunks.Values) all.AddRange(list);
            int Off(WreckBlock c) => Math.Max(Math.Abs(c.X * 2 + 1 - ex2), Math.Abs(c.Z * 2 + 1 - ez2));
            int nearest = int.MaxValue;
            foreach (var c in all) nearest = Math.Min(nearest, Off(c));
            BurnPart(b, all, c => (Off(c) - nearest) * FireRun / 2, 0, 0, by, source);
            RoofsFallenIn++;
            PartsBurnt++;
            GaveWay.Add(Gave(b, true, all, 0, 0, true));
            return went;
        }
        int near2 = int.MaxValue;
        foreach (var list in chunks.Values)
        {
            var (cx2, cz2) = Middle(list);
            near2 = Math.Min(near2, Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2)));
        }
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

    /// <summary>
    /// True if at least half of those blocks of the building's plan are timber or thatch: fire burns such a part, as
    /// it burns such a building down (see <see cref="BringDown"/>); one of stone or tile gives way as to any blow.
    /// </summary>
    private static bool Burns(IReadOnlyList<TemplateBlock> blocks, IReadOnlyList<int> part)
    {
        int burns = 0;
        foreach (int k in part)
            if (FireSystem.Flammable(blocks[k].Block)) burns++;
        return part.Count > 0 && burns * 2 >= part.Count;
    }

    /// <summary>
    /// A part of a building that stands burns, as a building that burns down does (see <see cref="PlanBurnt"/>): each
    /// of those blocks in a turn of its own, <paramref name="turn"/> ticks from now and up to
    /// <see cref="BurnJitter"/> more. Timber and thatch burn away (see <see cref="BurntOut"/>) but for one block in
    /// <see cref="CharredOneIn"/>, which falls charred, as charcoal; anything else falls as it is. All of it is gone
    /// from the world at once and hangs where it was until its turn (see <see cref="FallingSection.Started"/>); what
    /// falls is thrown (velX, velZ) and stays on the building's own ground.
    /// </summary>
    private void BurnPart(Building b, List<WreckBlock> cells, Func<WreckBlock, int> turn, int velX, int velZ, int by, PieceSource source)
    {
        ulong seed = _sim.Seed ^ ((ulong)b.Id * 0x9E3779B97F4A7C15UL);
        cells.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
        var burns = new SortedDictionary<int, List<WreckBlock>>();
        foreach (var c in cells)
        {
            int column = (c.Z - b.Z) * 64 + (c.X - b.X);
            int at = turn(c) + (int)(DeterministicRandom.Hash(column, c.Y, seed) % BurnJitter);
            bool timber = FireSystem.Flammable(c.Block);
            if (timber && DeterministicRandom.Hash(column, c.Y + 4096, seed) % CharredOneIn != 0)
            {
                if (!burns.TryGetValue(at, out var list)) burns[at] = list = new List<WreckBlock>();
                list.Add(c);
                continue;
            }
            _found.Clear();
            _found.Add(Key(c.X, c.Y, c.Z));
            var s = Start(0, at);
            (s.VelX, s.VelZ) = (velX, velZ);
            s.Charred = timber;
            s.By = by;
            s.From = source;
            (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = (b.X, b.Z, b.MaxX, b.MaxZ);
        }
        foreach (var (at, list) in burns)
        {
            _found.Clear();
            foreach (var c in list) _found.Add(Key(c.X, c.Y, c.Z));
            var s = Start(0, at);
            s.BurnsAway = true;
            s.From = source;
        }
    }

    /// <summary>The note of a part that gave way: the middle of those blocks, how many, and what most of them are.</summary>
    private static GaveWay Gave(Building b, bool roof, List<WreckBlock> cells, int dirX, int dirZ, bool burnt)
    {
        long sx = 0, sy = 0, sz = 0;
        Span<int> counts = stackalloc int[256];
        foreach (var c in cells)
        {
            sx += c.X; sy += c.Y; sz += c.Z;
            counts[(byte)c.Block]++;
        }
        int n = Math.Max(1, cells.Count);
        return new GaveWay(b.Id, roof, (int)(sx / n), (int)(sy / n), (int)(sz / n), cells.Count, dirX, dirZ, Most(counts), burnt);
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
