using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using Rts.Sim;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Owns one MeshInstance3D per non-empty chunk. Each chunk is drawn as finely as its distance from the
/// camera calls for (<see cref="ChunkLod"/>): with <see cref="UseFineTerrain"/> the nearest ground in half-size
/// blocks, then whole blocks, then trees and buildings in bigger voxels, and the horizon in plain blocks.
/// A chunk whose blocks changed, or that the camera has come nearer to or gone further from, is copied (with
/// a one-block border) and meshed on the thread pool, and uploaded back on the main thread within a
/// per-frame time budget; the mesh it had stays on screen until then. Godot frustum-culls each
/// chunk by its bounding box, so only chunks in the camera view are drawn.
/// </summary>
public partial class ChunkRenderer : Node3D
{
    /// <summary>Draw far chunks more simply. Off: every chunk as finely as the nearest.</summary>
    public static bool Lod = true;

    /// <summary>
    /// Draw the ground as smoothed, flat-shaded low-poly land and the water with soft waves (see
    /// <see cref="LowPolyMesher"/>). Off: the voxel look, blocks and all.
    /// </summary>
    public static bool LowPoly = true;

    /// <summary>Draw the nearest ground in half-size blocks (see <see cref="FineTerrain"/>). Off: whole blocks everywhere.</summary>
    public static bool UseFineTerrain = false;

    /// <summary>
    /// How far from the camera (metres, to the nearest point of the chunk) each level of detail reaches:
    /// <see cref="ChunkLod.Fine"/>, <see cref="ChunkLod.Near"/> and <see cref="ChunkLod.Far"/>; beyond is
    /// <see cref="ChunkLod.Horizon"/>.
    /// </summary>
    public static readonly float[] Reach = { 90f, 100f, 250f };

    /// <summary>A chunk keeps the level it has until it is this much past the line, so it does not flicker on it.</summary>
    private const float Slack = 1.08f;

    private const int Levels = 4;

    /// <summary>Main-thread milliseconds per frame spent uploading finished meshes.</summary>
    public double UploadBudgetMs { get; set; } = 3.0;

    /// <summary>
    /// Most block columns of half-size ground worked out again per frame (see <see cref="FineWorld.Refresh"/>):
    /// a dug block is at most 300, so only a collapse takes more than a frame to settle.
    /// </summary>
    public int MaxStepsPerFrame { get; set; } = 600;

    /// <summary>Most chunks copied and sent to workers per frame.</summary>
    public int MaxDispatchPerFrame { get; set; } = 64;

    /// <summary>
    /// Most meshes for a change of level of detail being made at once. Chunks whose blocks changed are not
    /// held to it and their meshes are put on screen first, so what was dug or fell shows at once however
    /// much of the land is changing level as the camera moves.
    /// </summary>
    private static readonly int MaxBackground = Math.Max(8, System.Environment.ProcessorCount * 4);

    /// <summary>
    /// While set, each frame waits for every mesh the view wants (see <see cref="Settle"/>) in place of taking
    /// what is ready within <see cref="UploadBudgetMs"/>.
    /// </summary>
    public static bool Settling { get; set; }

    public int ChunkNodeCount { get; private set; }
    public int PendingCount => _stale + _inFlight;
    public long RebuildsCompleted { get; private set; }

    /// <summary>Main-thread milliseconds the last <see cref="_Process"/> took.</summary>
    public double LastProcessMs { get; private set; }

    /// <summary>Milliseconds making the half-size blocks took (0 without them), and the bytes they are stored in.</summary>
    public double FineBuildMs { get; private set; }
    public long FineBytes => _fine?.StorageBytes ?? 0;

    /// <summary>The world in half-size blocks, if it is drawn (see <see cref="UseFineTerrain"/>).</summary>
    public VoxelWorld? Fine => _fine;

    /// <summary>
    /// Goes up whenever the ground drawn may have moved under what lies on it (see <see cref="GroundDrop"/>):
    /// a chunk starts or stops being drawn in half-size blocks, or its steps change.
    /// </summary>
    public static int GroundVersion { get; private set; }

    private const int PaddedLength = VoxelWorld.PaddedSize * VoxelWorld.PaddedSize * VoxelWorld.PaddedSize;

    private VoxelWorld _world = null!;
    private FineWorld? _fineWorld;
    private VoxelWorld? _fine;
    private TerrainMaterials _materials = null!;
    private Func<Vector3> _eye = () => Vector3.Zero;
    private readonly Dictionary<(int, int, int), Chunk> _chunks = new();
    private readonly List<(float Distance, (int, int, int) Key, ChunkLod Lod)> _wanted = new();
    private readonly ConcurrentQueue<Result> _results = new();
    /// <summary>Meshes of chunks whose blocks changed: on screen before those of <see cref="_results"/>.</summary>
    private readonly ConcurrentQueue<Result> _urgent = new();
    private readonly ConcurrentBag<BlockType[]> _bufferPool = new();
    private readonly ConcurrentBag<BlockType[]> _halfPool = new();
    private int _inFlight, _background, _stale;

    private static ChunkRenderer? _current;
    /// <summary>Lowered steps taken out of the world, as they were drawn (see <see cref="LoweredWhenTaken"/>).</summary>
    private readonly Dictionary<(int, int, int), byte> _taken = new();

    /// <summary>Block columns of half-size ground worked out again since the match began, and the milliseconds that took.</summary>
    private long _upkeepColumns;
    private double _upkeepMs;

    /// <summary>One chunk: the mesh on screen, and the meshes kept for the levels of detail next to it.</summary>
    private sealed class Chunk
    {
        public MeshInstance3D? Node;
        public Vector3 Centre;
        /// <summary>Goes up whenever a block of the chunk (or one beside it) changes.</summary>
        public int Content = 1;
        /// <summary>The level on screen, or -1 if nothing has been built yet.</summary>
        public int Shown = -1;
        public readonly ArrayMesh?[] Meshes = new ArrayMesh?[Levels];
        /// <summary>The <see cref="Content"/> each level's mesh was built from (0: not built), and is being built from.</summary>
        public readonly int[] Built = new int[Levels];
        public readonly int[] Sent = new int[Levels];
        public readonly int[] Triangles = new int[Levels];
        public readonly long[] Bytes = new long[Levels];
    }

    private readonly record struct Result((int, int, int) Key, int Content, ChunkLod Lod, ChunkMeshData Data);

    /// <summary>
    /// The block level of the sea carried on beyond the map's edge (<see cref="OuterSea"/>), or -1 with none: set
    /// before <see cref="Init"/>. The map's own water then has no side at the edge of the world.
    /// </summary>
    public int SeaBeyond { get; set; } = -1;

    /// <param name="eye">Where the camera is (world metres): what each chunk's level of detail is measured from.</param>
    public void Init(VoxelWorld world, TerrainMaterials materials, Func<Vector3> eye)
    {
        _world = world;
        _materials = materials;
        _eye = eye;
        if (UseFineTerrain)
        {
            var sw = Stopwatch.StartNew();
            _fineWorld = new FineWorld(world);
            _fine = _fineWorld.Blocks;
            FineBuildMs = sw.Elapsed.TotalMilliseconds;
        }
        _world.BlockChanged += OnBlockChanged;
        _current = this;
        TreeCuts.Clear();
    }

    /// <summary>Chunks meshed at once while loading (see <see cref="LoadAll"/>).</summary>
    private const int LoadBatch = 512;

    /// <summary>Meshes every chunk in parallel and blocks until all are on screen. Returns milliseconds taken.</summary>
    public double LoadAll()
    {
        var sw = Stopwatch.StartNew();
        var eye = _eye();
        var jobs = new List<((int, int, int) Key, Chunk Chunk, ChunkLod Lod)>();
        for (int cy = 0; cy < _world.ChunksY; cy++)
        for (int cz = 0; cz < _world.ChunksZ; cz++)
        for (int cx = 0; cx < _world.ChunksX; cx++)
        {
            if (!_world.IsChunkAllocated(cx, cy, cz)) continue;
            var chunk = ChunkAt((cx, cy, cz));
            jobs.Add(((cx, cy, cz), chunk, Want(chunk, eye)));
        }
        // In batches, each batch's vertex arrays handed to the engine and let go before the next is made: holding
        // every chunk's arrays at once took gigabytes more at its peak on the big maps than the meshes need.
        var data = new ChunkMeshData[Math.Min(LoadBatch, jobs.Count)];
        for (int from = 0; from < jobs.Count; from += LoadBatch)
        {
            int n = Math.Min(LoadBatch, jobs.Count - from);
            Parallel.For(0, n, i => data[i] = Build(jobs[from + i].Key, jobs[from + i].Lod));
            for (int i = 0; i < n; i++)
            {
                Store(jobs[from + i].Chunk, jobs[from + i].Key, jobs[from + i].Lod, data[i]);
                data[i] = null!;
            }
        }
        // What the meshing left behind given back now, before the match starts, rather than kept by the collector.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        return sw.Elapsed.TotalMilliseconds;
    }

    private void OnBlockChanged(int x, int y, int z)
    {
        // A lowered step that is gone from the world (dug, or falling) is remembered as it was drawn.
        if (_fine != null && !BlockInfo.IsSolid(_world.Get(x, y, z)) && ShownFine(x, y, z))
        {
            int cut = 0;
            for (int s = 0; s < 4; s++)
                if (FineTerrain.IsLowered(_fine, 2 * x + (s & 1), y, 2 * z + (s >> 1))) cut |= 1 << s;
            if (cut != 0)
            {
                if (_taken.Count >= 4096) _taken.Clear();
                _taken[(x, y, z)] = (byte)cut;
            }
        }
        // The ground's steps round the change are worked out again before the next frame is drawn.
        _fineWorld?.Changed(x, y, z);
        MarkBlockDirty(x, y, z);
    }

    /// <summary>Marks the chunk holding a block dirty, plus any neighbour whose border faces it affects.</summary>
    public void MarkBlockDirty(int x, int y, int z)
    {
        const int s = VoxelWorld.ChunkSize;
        int cx = x / s, cy = y / s, cz = z / s;
        int lx = x % s, ly = y % s, lz = z % s;
        MarkDirty(cx, cy, cz);
        if (lx == 0) MarkDirty(cx - 1, cy, cz);
        if (lx == s - 1) MarkDirty(cx + 1, cy, cz);
        if (ly == 0) MarkDirty(cx, cy - 1, cz);
        if (ly == s - 1) MarkDirty(cx, cy + 1, cz);
        if (lz == 0) MarkDirty(cx, cy, cz - 1);
        if (lz == s - 1) MarkDirty(cx, cy, cz + 1);
    }

    public void MarkDirty(int cx, int cy, int cz)
    {
        if (cx < 0 || cy < 0 || cz < 0 || cx >= _world.ChunksX || cy >= _world.ChunksY || cz >= _world.ChunksZ) return;
        ChunkAt((cx, cy, cz)).Content++;
    }

    private Chunk ChunkAt((int, int, int) key)
    {
        if (_chunks.TryGetValue(key, out var chunk)) return chunk;
        float size = VoxelWorld.ChunkSize * ChunkMesher.BlockSize;
        chunk = new Chunk { Centre = (new Vector3(key.Item1, key.Item2, key.Item3) + Vector3.One * 0.5f) * size };
        _chunks[key] = chunk;
        return chunk;
    }

    /// <summary>The level of detail a chunk should have with the camera at <paramref name="eye"/>.</summary>
    private ChunkLod Want(Chunk chunk, Vector3 eye)
    {
        var finest = _fine != null ? ChunkLod.Fine : ChunkLod.Near;
        if (!Lod) return finest;
        float half = VoxelWorld.ChunkSize * ChunkMesher.BlockSize * 0.5f;
        var d = (eye - chunk.Centre).Abs() - Vector3.One * half;
        float distance = new Vector3(Mathf.Max(d.X, 0), Mathf.Max(d.Y, 0), Mathf.Max(d.Z, 0)).Length();
        int strict = Level(distance, 1f), slack = Level(distance, Slack);
        int want = chunk.Shown < 0 || chunk.Shown > strict ? strict : chunk.Shown < slack ? slack : chunk.Shown;
        return (ChunkLod)Math.Max(want, (int)finest);
    }

    private static int Level(float distance, float slack)
    {
        for (int i = 0; i < Reach.Length; i++)
            if (distance < Reach[i] * slack) return i;
        return Reach.Length;
    }

    public override void _Process(double delta)
    {
        long start = Stopwatch.GetTimestamp();
        // The half-size ground catches up with what was dug, built and fell since the last frame.
        if (_fineWorld is { Stale: > 0 })
        {
            _upkeepColumns += Math.Min(_fineWorld.Stale, MaxStepsPerFrame);
            if (_fineWorld.Refresh(MarkBlockDirty, MaxStepsPerFrame) > 0) GroundVersion++;
            _upkeepMs += (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        }
        if (Settling) Settle();
        else
        {
            Dispatch();
            Upload();
        }
        LastProcessMs = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }

    /// <summary>
    /// Finishes every mesh the view wants before the frame is drawn, however long that takes: the frames a
    /// scripted run's screenshots are taken from (see Main.HoldFrame), so that what a picture shows of the land
    /// does not depend on how fast the PC is or on what else it is running.
    /// </summary>
    private void Settle()
    {
        double budget = UploadBudgetMs;
        UploadBudgetMs = double.MaxValue;
        try
        {
            while (true)
            {
                Dispatch();
                bool waiting = _wanted.Count > 0 || System.Threading.Volatile.Read(ref _inFlight) > 0;
                while (System.Threading.Volatile.Read(ref _inFlight) > 0) System.Threading.Thread.Sleep(1);
                // A worker counts itself out only after it has handed its mesh over, so all of them are here now.
                if (!waiting && _results.IsEmpty && _urgent.IsEmpty) break;
                Upload();
            }
        }
        finally
        {
            UploadBudgetMs = budget;
        }
    }

    private void Dispatch()
    {
        var eye = _eye();
        _wanted.Clear();
        int stale = 0;
        foreach (var (key, chunk) in _chunks)
        {
            var want = Want(chunk, eye);
            int w = (int)want;
            bool shownStale = chunk.Shown < 0 || chunk.Built[chunk.Shown] != chunk.Content;
            if (shownStale) stale++;
            if (chunk.Built[w] == chunk.Content)
            {
                if (chunk.Shown != w) Show(chunk, key, w);
                continue;
            }
            if (chunk.Sent[w] == chunk.Content) continue;
            // Chunks whose blocks changed go first, then the nearest.
            _wanted.Add((shownStale ? -1f : eye.DistanceSquaredTo(chunk.Centre), key, want));
        }
        _stale = stale;
        if (_wanted.Count == 0) return;
        if (_wanted.Count > 1) _wanted.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        int count = Math.Min(_wanted.Count, MaxDispatchPerFrame);
        for (int i = 0; i < count; i++)
        {
            var (distance, key, lod) = _wanted[i];
            // A chunk whose blocks changed is always sent; one that only changes level waits its turn.
            bool urgent = distance < 0;
            if (!urgent && System.Threading.Volatile.Read(ref _background) >= MaxBackground) break;
            var chunk = _chunks[key];
            int content = chunk.Content;
            chunk.Sent[(int)lod] = content;
            System.Threading.Interlocked.Increment(ref _inFlight);
            if (!urgent) System.Threading.Interlocked.Increment(ref _background);
            // The worker copies the blocks itself, while the simulation may be changing them: any change to
            // this chunk raises its Content, so a mesh made from a torn copy is thrown away when it comes back.
            Task.Run(() =>
            {
                var data = Build(key, lod);
                (urgent ? _urgent : _results).Enqueue(new Result(key, content, lod, data));
                if (!urgent) System.Threading.Interlocked.Decrement(ref _background);
                System.Threading.Interlocked.Decrement(ref _inFlight);
            });
        }
    }

    /// <summary>Copies what a chunk is meshed from at a level of detail.</summary>
    private (BlockType[] Padded, BlockType[]? Half) Copy((int, int, int) key, ChunkLod lod)
    {
        var (cx, cy, cz) = key;
        var padded = RentBuffer();
        _world.CopyChunkPadded(cx, cy, cz, padded);
        if (_fine == null) return (padded, null);
        // Where the ground beside (or, for the finest level, in) the chunk is drawn half a block lower, the
        // whole blocks give way: sides against it are drawn and buildings beside it are not hidden by it.
        var open = RentBuffer();
        FineTerrain.Open(_fine, padded, cx, cy, cz, open, borderOnly: lod != ChunkLod.Fine);
        _bufferPool.Add(padded);
        if (lod != ChunkLod.Fine) return (open, null);
        var half = _halfPool.TryTake(out var b) ? b : new BlockType[ChunkMesher.HalfPaddedLength];
        _fine.CopyBoxPadded(cx * ChunkMesher.HalfChunk, cy * ChunkMesher.HalfChunk, cz * ChunkMesher.HalfChunk, ChunkMesher.HalfChunk, half);
        return (open, half);
    }

    [ThreadStatic] private static BlockType[]? _wide;

    /// <summary>
    /// Blocks drawn as something other than what the world holds, for a moment (see <see cref="SetVeil"/>). Never
    /// changed once set: a new one takes its place, so the workers read it without a lock.
    /// </summary>
    private volatile Dictionary<(int X, int Y, int Z), BlockType>? _veil;

    /// <summary>
    /// Has the chunks draw each block of <paramref name="shown"/> as the block given for it in place of the world's
    /// own, until the next call (null or empty: everything as it is). For ground that the rules change at a stroke and
    /// that is drawn rising or sinking into place (see <see cref="SpellRenderer"/>): the chunks go on drawing what was
    /// there before while a piece of the new ground moves into place. <paramref name="changed"/> are the blocks whose
    /// look this call changes: their chunks are drawn again. The low-poly look only.
    /// </summary>
    public static void SetVeil(Dictionary<(int X, int Y, int Z), BlockType>? shown, IEnumerable<(int X, int Y, int Z)> changed)
    {
        if (_current is not { } r) return;
        r._veil = shown is { Count: > 0 } ? new Dictionary<(int X, int Y, int Z), BlockType>(shown) : null;
        r.MarkRoundDirty(changed);
    }

    /// <summary>
    /// Has every chunk drawn again whose smoothed ground a change of one of <paramref name="blocks"/> shapes. A block
    /// that changes has only the chunks drawn again that draw the block itself (<see cref="MarkBlockDirty"/>), but
    /// the low-poly ground is smoothed over <see cref="LowPolyMesher.Margin"/> blocks: a change that near a chunk's
    /// edge moves the vertices the next chunk shares with it, and left as it was the two no longer meet (a dark seam
    /// along the edge). For ground a spell changes (see <see cref="SpellRenderer"/>).
    /// </summary>
    public static void RedrawRound(IEnumerable<(int X, int Y, int Z)> blocks) => _current?.MarkRoundDirty(blocks);

    private void MarkRoundDirty(IEnumerable<(int X, int Y, int Z)> blocks)
    {
        const int s = VoxelWorld.ChunkSize;
        int m = LowPoly ? LowPolyMesher.Margin : 1;
        _round.Clear();
        foreach (var (x, y, z) in blocks)
        {
            if (!_world.InBounds(x, y, z)) continue;
            for (int cy = Math.Max(0, (y - m) / s); cy <= Math.Min(_world.ChunksY - 1, (y + m) / s); cy++)
            for (int cz = Math.Max(0, (z - m) / s); cz <= Math.Min(_world.ChunksZ - 1, (z + m) / s); cz++)
            for (int cx = Math.Max(0, (x - m) / s); cx <= Math.Min(_world.ChunksX - 1, (x + m) / s); cx++)
                _round.Add((cx, cy, cz));
        }
        foreach (var (cx, cy, cz) in _round) MarkDirty(cx, cy, cz);
    }

    private readonly HashSet<(int, int, int)> _round = new();

    /// <summary>
    /// Whether what is on screen of the chunks round block (x, y, z) (its own, and any other that draws a block within
    /// <paramref name="reach"/> of it) shows the world as it is now: nothing of them is waiting to be drawn again.
    /// </summary>
    public static bool Fresh(int x, int y, int z, int reach = 1)
    {
        if (_current is not { } r) return true;
        const int s = VoxelWorld.ChunkSize;
        for (int cy = Math.Max(0, (y - reach) / s); cy <= Math.Min(r._world.ChunksY - 1, (y + reach) / s); cy++)
        for (int cz = Math.Max(0, (z - reach) / s); cz <= Math.Min(r._world.ChunksZ - 1, (z + reach) / s); cz++)
        for (int cx = Math.Max(0, (x - reach) / s); cx <= Math.Min(r._world.ChunksX - 1, (x + reach) / s); cx++)
            if (r._chunks.TryGetValue((cx, cy, cz), out var chunk) && (chunk.Shown < 0 || chunk.Built[chunk.Shown] != chunk.Content))
                return false;
        return true;
    }

    /// <summary>Puts the veil's blocks into a chunk's copies (see <see cref="SetVeil"/>).</summary>
    private static void ApplyVeil(Dictionary<(int X, int Y, int Z), BlockType> veil, (int, int, int) key, BlockType[] padded, BlockType[]? wide)
    {
        const int s = VoxelWorld.ChunkSize, p = VoxelWorld.PaddedSize, m = LowPolyMesher.Margin, w = LowPolyMesher.WideSize;
        foreach (var ((x, y, z), b) in veil)
        {
            int lx = x - key.Item1 * s, ly = y - key.Item2 * s, lz = z - key.Item3 * s;
            if (lx < -m - 1 || ly < -m - 1 || lz < -m - 1 || lx > s + m || ly > s + m || lz > s + m) continue;
            if (wide != null) wide[((ly + m + 1) * w + lz + m + 1) * w + lx + m + 1] = b;
            if (lx >= -1 && ly >= -1 && lz >= -1 && lx <= s && ly <= s && lz <= s) padded[((ly + 1) * p + lz + 1) * p + lx + 1] = b;
        }
    }

    private ChunkMeshData Build((int, int, int) key, ChunkLod lod)
    {
        // Far off, rock under the land is not seen: nothing is made for it, and all it would take is memory
        // (the deep caves were a quarter of the far land's triangles). Cut away by the slice, it is made as before.
        if (lod >= ChunkLod.Far && !_sliced && Buried(key)) return new ChunkMeshData();
        var (padded, half) = Copy(key, lod);
        BlockType[]? wide = null;
        if (LowPoly)
        {
            // The low-poly ground is worked out over a margin round the chunk, so chunks meet without seams.
            const int s = Rts.Sim.VoxelWorld.ChunkSize, m = LowPolyMesher.Margin;
            wide = _wide ??= new BlockType[LowPolyMesher.WideLength];
            _world.CopyBoxPadded(key.Item1 * s - m, key.Item2 * s - m, key.Item3 * s - m, s + 2 * m, wide);
            if (_veil is { } veil) ApplyVeil(veil, key, padded, wide);
        }
        int sea = SeaBeyond;
        var data = ChunkMesher.BuildData(padded, key.Item1, key.Item2, key.Item3, lod, half, wide,
            sea >= 0 ? new LowPolyMesher.SeaBeyond(sea, _world.SizeX, _world.SizeZ) : null);
        _bufferPool.Add(padded);
        if (half != null) _halfPool.Add(half);
        return data;
    }

    private volatile bool _sliced;

    /// <summary>
    /// Whether the land is cut away by a slice (see TerrainMaterials.SetSlice): the far rock under it is then
    /// seen, so it is made again (see <see cref="Buried"/>).
    /// </summary>
    public void SetSliced(bool sliced)
    {
        if (_sliced == sliced) return;
        _sliced = sliced;
        foreach (var (key, chunk) in _chunks)
            if (chunk.Shown >= (int)ChunkLod.Far || chunk.Built[(int)ChunkLod.Far] != 0 || chunk.Built[(int)ChunkLod.Horizon] != 0)
                if (Buried(key)) chunk.Content++;
    }

    /// <summary>
    /// Whether every column of a chunk has solid ground over its top: none of it can be seen from the sky.
    /// Digging down to its top makes it dirty (see <see cref="MarkBlockDirty"/>), so it is looked at again then.
    /// </summary>
    private bool Buried((int, int, int) key)
    {
        const int s = VoxelWorld.ChunkSize;
        var (cx, cy, cz) = key;
        int top = (cy + 1) * s - 1;
        if (top >= _world.SizeY - 1) return false;
        for (int z = cz * s; z < cz * s + s; z++)
        for (int x = cx * s; x < cx * s + s; x++)
            if (_world.SurfaceHeight(x, z) <= top) return false;
        return true;
    }

    private void Upload()
    {
        long start = Stopwatch.GetTimestamp();
        double budgetTicks = UploadBudgetMs * Stopwatch.Frequency / 1000.0;
        var eye = _eye();
        // Chunks whose blocks changed first: what is on screen for them is wrong. Then the others, one at
        // least, so that a level of detail is not kept waiting for ever while the land keeps changing.
        while (Stopwatch.GetTimestamp() - start < budgetTicks && _urgent.TryDequeue(out var u)) Take(u, eye);
        do
        {
            if (!_results.TryDequeue(out var r)) break;
            Take(r, eye);
        } while (Stopwatch.GetTimestamp() - start < budgetTicks);
    }

    /// <summary>Takes a finished mesh: kept and put on screen if its chunk has not changed since it was sent off.</summary>
    private void Take(Result r, Vector3 eye)
    {
        var chunk = _chunks[r.Key];
        int l = (int)r.Lod;
        if (chunk.Sent[l] == r.Content) chunk.Sent[l] = 0;
        // The chunk has changed since this was sent off; a newer copy is on its way.
        if (chunk.Content != r.Content) return;
        Store(chunk, r.Key, r.Lod, r.Data);
        RebuildsCompleted++;
        // On screen if it is the level wanted now, or if what is on screen is out of date.
        if ((int)Want(chunk, eye) == l || chunk.Shown < 0 || chunk.Built[chunk.Shown] != chunk.Content) Show(chunk, r.Key, l);
    }

    /// <summary>
    /// Keeps a level's mesh for a chunk, shows it if the chunk shows nothing yet, and drops the meshes of
    /// other levels made before the chunk last changed (but for the one on screen).
    /// </summary>
    private void Store(Chunk chunk, (int, int, int) key, ChunkLod lod, ChunkMeshData data)
    {
        int l = (int)lod;
        chunk.Meshes[l] = ChunkMesher.ToMesh(data, _materials.Opaque, _materials.Water);
        chunk.Built[l] = chunk.Content;
        chunk.Triangles[l] = data.Triangles;
        chunk.Bytes[l] = data.Bytes;
        for (int o = 0; o < Levels; o++)
        {
            if (o == chunk.Shown || chunk.Built[o] == chunk.Content) continue;
            chunk.Meshes[o] = null;
            chunk.Built[o] = 0;
        }
        if (chunk.Shown < 0) Show(chunk, key, l);
    }

    /// <summary>Puts a chunk's mesh for a level on screen, and drops the meshes of levels not next to it.</summary>
    private void Show(Chunk chunk, (int, int, int) key, int level)
    {
        var mesh = chunk.Meshes[level];
        if (mesh == null)
        {
            if (chunk.Node != null) { chunk.Node.QueueFree(); chunk.Node = null; ChunkNodeCount--; }
        }
        else
        {
            if (chunk.Node == null)
            {
                chunk.Node = new MeshInstance3D
                {
                    Position = new Vector3(key.Item1, key.Item2, key.Item3) * VoxelWorld.ChunkSize * ChunkMesher.BlockSize,
                };
                AddChild(chunk.Node);
                ChunkNodeCount++;
            }
            chunk.Node.Mesh = mesh;
        }
        if ((chunk.Shown == (int)ChunkLod.Fine) != (level == (int)ChunkLod.Fine)) GroundVersion++;
        chunk.Shown = level;
        for (int l = 0; l < Levels; l++)
        {
            if (Math.Abs(l - level) <= 1) continue;
            chunk.Meshes[l] = null;
            chunk.Built[l] = 0;
        }
    }

    /// <summary>What is on screen and kept, for the benchmark: chunks and triangles at each level, and mesh memory.</summary>
    public string Describe()
    {
        var chunks = new int[Levels];
        var triangles = new long[Levels];
        long shownBytes = 0, keptBytes = 0;
        foreach (var chunk in _chunks.Values)
        {
            for (int l = 0; l < Levels; l++)
                if (chunk.Built[l] != 0 && chunk.Meshes[l] != null) keptBytes += chunk.Bytes[l];
            if (chunk.Shown < 0 || chunk.Meshes[chunk.Shown] == null) continue;
            chunks[chunk.Shown]++;
            triangles[chunk.Shown] += chunk.Triangles[chunk.Shown];
            shownBytes += chunk.Bytes[chunk.Shown];
        }
        return $"lod={(Lod ? "on" : "off")} terrain={(LowPoly ? "lowpoly" : _fine != null ? "fine" : "blocks")} lod_chunks={string.Join("/", chunks)} " +
               $"lod_tris={string.Join("/", triangles)} mesh_mb={shownBytes / 1e6:F0} mesh_kept_mb={keptBytes / 1e6:F0} " +
               $"fine_world_mb={FineBytes / 1e6:F0} fine_build_ms={FineBuildMs:F0} fine_upkeep_columns={_upkeepColumns} fine_upkeep_ms={_upkeepMs:F0}";
    }

    /// <summary>
    /// The half-size blocks of <paramref name="world"/>, if it is the world drawn in them (what the mouse is
    /// aimed at: see <see cref="VoxelRay"/>).
    /// </summary>
    public static VoxelWorld? FineOf(VoxelWorld world) =>
        _current is { _fine: { } fine } r && ReferenceEquals(r._world, world) ? fine : null;

    /// <summary>
    /// How far (blocks, 0 or -0.5) the ground drawn under whole-block position (x, y, z) lies below where the
    /// rules have it: half a block where the nearest ground is drawn in half-size blocks and the step there
    /// has lost its top half. What stands on the ground is drawn that much lower.
    /// </summary>
    public static float GroundDrop(float x, int y, float z)
    {
        if (_current is not { _fine: { } fine } || y <= 0) return 0f;
        if (!ShownFine(Mathf.FloorToInt(x), y - 1, Mathf.FloorToInt(z))) return 0f;
        return FineTerrain.IsLowered(fine, Mathf.FloorToInt(x * 2), y - 1, Mathf.FloorToInt(z * 2)) ? -0.5f : 0f;
    }

    /// <summary>
    /// Which quarters of the top half of whole block (x, y, z) were missing, the block being a lowered step of
    /// the half-size ground, when it left the world since <see cref="ForgetTaken"/>: bit s is the quarter
    /// s &amp; 1 along x and s &gt;&gt; 1 along z. 0 if it was whole, or drawn in whole blocks. A piece of ground that
    /// starts to fall is drawn as it stood (see <see cref="FallingRenderer"/>).
    /// </summary>
    public static int LoweredWhenTaken(int x, int y, int z) =>
        _current != null && _current._taken.TryGetValue((x, y, z), out byte cut) ? cut : 0;

    /// <summary>Forgets the blocks <see cref="LoweredWhenTaken"/> tells of: what fell has been drawn.</summary>
    public static void ForgetTaken() => _current?._taken.Clear();

    /// <summary>Has the chunk a block is in drawn again though no block changed: what is drawn of it did (see <see cref="TreeCuts"/>).</summary>
    public static void Redraw(int x, int y, int z) => _current?.MarkBlockDirty(x, y, z);

    /// <summary>True if whole block (x, y, z) is drawn in half-size blocks now: it is near enough to the camera.</summary>
    public static bool ShownFine(int x, int y, int z)
    {
        const int s = VoxelWorld.ChunkSize;
        return _current is { _fine: not null } r && x >= 0 && y >= 0 && z >= 0 &&
               r._chunks.TryGetValue((x / s, y / s, z / s), out var chunk) && chunk.Shown == (int)ChunkLod.Fine;
    }

    /// <summary>
    /// The same for a flat mark lying on the ground round (x, z), a ring say, that reaches
    /// <paramref name="radius"/> blocks from there: it lies no lower than the highest ground of that level
    /// under it, so a ring on a lowered step is not half hidden by the whole step beside it.
    /// </summary>
    public static float GroundDrop(float x, int y, float z, float radius)
    {
        if (GroundDrop(x, y, z) == 0f) return 0f;
        var fine = _current!._fine!;
        for (int k = 0; k < 8; k++)
        {
            float a = k * Mathf.Pi / 4;
            int fx = Mathf.FloorToInt((x + Mathf.Cos(a) * radius) * 2), fz = Mathf.FloorToInt((z + Mathf.Sin(a) * radius) * 2);
            // Whole ground of this level: not lower ground, and nothing standing on it.
            if (BlockInfo.IsSolid(fine.Get(fx, 2 * y - 1, fz)) && !BlockInfo.IsSolid(fine.Get(fx, 2 * y, fz))) return 0f;
        }
        return -0.5f;
    }

    /// <summary>
    /// How far (metres, 0 or less) the ground drawn at world position <paramref name="p"/> (metres, on the
    /// ground) lies below where the rules have it (see <see cref="GroundDrop(float, int, float)"/>); with a
    /// <paramref name="radius"/> (metres), for a flat mark that wide (see <see cref="GroundDrop(float, int, float, float)"/>).
    /// </summary>
    public static float GroundDropAt(Vector3 p, float radius = 0f)
    {
        float bs = ChunkMesher.BlockSize;
        return GroundDrop(p.X / bs, Mathf.RoundToInt(p.Y / bs), p.Z / bs, radius / bs) * bs;
    }

    private BlockType[] RentBuffer() => _bufferPool.TryTake(out var b) ? b : new BlockType[PaddedLength];

    public override void _ExitTree()
    {
        if (_world != null) _world.BlockChanged -= OnBlockChanged;
        if (_current == this) _current = null;
    }
}
