using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The ways by water to a goal (see <see cref="BoatSystem.WaysTo(int, int)"/>): how far every column is from it (10 a
/// straight step, 14 a diagonal; -1 for none), indexed z * SizeX + x.
/// </summary>
/// <remarks>
/// Worked out only as far as it is read. The search goes out from the goal in order of distance and stops once the
/// column read has its distance; it carries on from there when a column further out is read, over the water as it was
/// when the search began (a copy of the water levels kept for it). So every column reads what a search of the whole
/// sea at that moment would give, but a ship near its goal, or a pirate cove with no prey in range, no longer waits
/// for the whole sea to be searched: on the vast map that was about 50 ms each time.
/// </remarks>
public sealed class Ways
{
    internal int[] Dist = Array.Empty<int>();
    internal int Version;
    internal long Built, Used;

    // The search, while it is not finished: the water levels it goes by, its ring of buckets (one per distance: a step
    // costs less than the ring is long, so a bucket is empty again before it is reused), the next distance to settle,
    // how many entries are in the buckets and how many columns are settled.
    internal BoatSystem.LevelCopy? Levels;
    private int[][]? _buckets;
    private readonly int[] _bucketCount = new int[Ring];
    private int _next, _pending, _settled;
    private int _sizeX, _sizeZ;
    // The columns given a distance, to put back to -1 when the ways are worked out again.
    private int[] _touched = Array.Empty<int>();
    private int _touchedCount;
    private BoatSystem? _owner;

    internal const int Ring = 16;

    /// <summary>Columns on the map.</summary>
    public int Length => Dist.Length;

    /// <summary>True once every column has its distance.</summary>
    public bool Finished => Levels == null;

    /// <summary>How far column c is from the goal by water, or -1 if a ship cannot get there.</summary>
    public int this[int c]
    {
        get
        {
            int v = Dist[c];
            if (Levels == null || (v >= 0 && v < _next) || v == 0) return v;
            if (v < 0 && Levels.Level[c] < 0) return -1; // dry (or river, for a deep-draft ship): never reached
            while (_pending > 0)
            {
                Settle();
                v = Dist[c];
                if (v >= 0 && v < _next) return v;
            }
            Finish();
            return Dist[c];
        }
    }

    /// <summary>Every column's distance, worked out to the end. Read it at once: it is shared and may be worked out again.</summary>
    public int[] All()
    {
        while (_pending > 0) Settle();
        Finish();
        return Dist;
    }

    /// <summary>True if at least n columns can be sailed to (the goal's own counted).</summary>
    public bool Reaches(int n)
    {
        while (_settled < n && _pending > 0) Settle();
        if (_pending == 0) Finish();
        return _settled >= n;
    }

    /// <summary>How many columns can be sailed to, counting up to n.</summary>
    public int CountUpTo(int n) => Reaches(n) ? n : _settled;

    /// <summary>Starts the search again from the sources over the given water levels.</summary>
    internal void Begin(BoatSystem owner, BoatSystem.LevelCopy levels, List<int> sources, int sizeX, int sizeZ)
    {
        _owner = owner;
        int n = sizeX * sizeZ;
        if (Dist.Length != n)
        {
            Dist = new int[n];
            Array.Fill(Dist, -1);
            _touchedCount = 0;
        }
        else if (_touchedCount > n / 4) { Array.Fill(Dist, -1); _touchedCount = 0; }
        else
        {
            for (int k = 0; k < _touchedCount; k++) Dist[_touched[k]] = -1;
            _touchedCount = 0;
        }
        Release();
        _sizeX = sizeX;
        _sizeZ = sizeZ;
        Levels = levels;
        levels.Users++;
        _buckets = owner.TakeBuckets();
        Array.Clear(_bucketCount);
        _next = _pending = _settled = 0;
        foreach (int s in sources)
        {
            if (Dist[s] == 0) continue;
            Set(s, 0);
            Push(0, s);
        }
        if (_pending == 0) Finish();
    }

    // Settles every column at the next distance.
    private void Settle()
    {
        int d = _next++;
        int b = d & (Ring - 1);
        var dist = Dist;
        var level = Levels!.Level;
        int sx = _sizeX, sz = _sizeZ;
        var bucket = _buckets![b];
        while (_bucketCount[b] > 0)
        {
            int c = bucket[--_bucketCount[b]];
            _pending--;
            if (dist[c] != d) continue;
            _settled++;
            int z = c / sx, x = c - z * sx, lv = level[c];
            if (lv < 0) continue;
            for (int k = 0; k < WalkGraph.Dirs.Length; k++)
            {
                var (dx, dz) = WalkGraph.Dirs[k];
                int nx = x + dx, nz = z + dz;
                // As BoatSystem.Passes: both at the same water level, and on a diagonal both columns between too.
                if ((uint)nx >= (uint)sx || (uint)nz >= (uint)sz) continue;
                int nc = nz * sx + nx;
                if (level[nc] != lv || (dx != 0 && dz != 0 && (level[z * sx + nx] != lv || level[nz * sx + x] != lv))) continue;
                int nd = d + WalkGraph.DirCost[k];
                int old = dist[nc];
                if (old >= 0 && old <= nd) continue;
                if (old < 0) Set(nc, nd);
                else dist[nc] = nd;
                Push(nd & (Ring - 1), nc);
            }
            bucket = _buckets[b]; // a push into this bucket never happens (no step is free), but a resize could swap it
        }
    }

    private void Set(int c, int d)
    {
        Dist[c] = d;
        if (_touchedCount == _touched.Length) Array.Resize(ref _touched, Math.Max(256, _touched.Length * 2));
        _touched[_touchedCount++] = c;
    }

    private void Push(int b, int c)
    {
        var buckets = _buckets!;
        if (_bucketCount[b] == buckets[b].Length) Array.Resize(ref buckets[b], buckets[b].Length * 2);
        buckets[b][_bucketCount[b]++] = c;
        _pending++;
    }

    // The search is over: the levels and buckets go back.
    private void Finish() => Release();

    private void Release()
    {
        if (Levels != null)
        {
            Levels.Users--;
            Levels = null;
        }
        if (_buckets != null)
        {
            _owner?.GiveBuckets(_buckets);
            _buckets = null;
        }
        _pending = 0;
    }
}

public sealed partial class BoatSystem
{
    /// <summary>A copy of every column's water level (-1 off the water; for a deep-draft ship the river too), as a search goes by.</summary>
    internal sealed class LevelCopy
    {
        public readonly short[] Level;
        public int Version = -1;
        public bool Deep;
        /// <summary>Searches not yet finished that go by this copy: while there are any it is not written over.</summary>
        public int Users;

        public LevelCopy(int n) => Level = new short[n];
    }

    private LevelCopy? _levels, _deepLevels;
    private readonly Stack<int[][]> _bucketPool = new();

    internal int[][] TakeBuckets()
    {
        if (_bucketPool.Count > 0) return _bucketPool.Pop();
        var b = new int[Ways.Ring][];
        for (int i = 0; i < b.Length; i++) b[i] = new int[256];
        return b;
    }

    internal void GiveBuckets(int[][] b) => _bucketPool.Push(b);

    // The water levels as they are now, for a draft: kept while no column's water level has changed since (_version
    // counts every change, see OnBlockChanged); a copy a search not yet finished still goes by is left as it is.
    private LevelCopy Levels(bool deep)
    {
        var w = _sim.World;
        int sx = w.SizeX, sz = w.SizeZ, n = sx * sz;
        var copy = deep ? _deepLevels : _levels;
        if (copy != null && copy.Version == _version) return copy;
        if (copy == null || copy.Users > 0) copy = new LevelCopy(n);
        if (deep && _river.Length != n)
        {
            _river = new bool[n];
            for (int c = 0; c < n; c++) _river[c] = River(c % sx, c / sx);
        }
        var level = copy.Level;
        for (int zz = 0, c = 0; zz < sz; zz++)
        for (int xx = 0; xx < sx; xx++, c++)
            level[c] = (short)(deep && _river[c] ? -1 : Surface(xx, zz));
        copy.Version = _version;
        copy.Deep = deep;
        if (deep) _deepLevels = copy;
        else _levels = copy;
        return copy;
    }
}
