using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Ground that magic moves is drawn moving. The rules change the land at a stroke (an earth wall is there the tick
/// it is cast, a chasm is open, and each is gone again in a tick when its time is up); here the wall heaves up out
/// of the ground along its line and crumbles back into it, and the ground over a chasm caves in along the crack and
/// comes up again to close it.
///
/// Each such change is a <see cref="Shift"/>, found after the tick it happened in (<see cref="AfterTick"/>) from the
/// spell system's own lists. The ground that moves is the land's own smoothed surface (<see cref="LowPolyMesher"/>),
/// meshed once as it stands with the wall up (or the chasm shut) and then moved a vertex at a time, so it ends, or
/// starts, exactly where the chunks draw it. While new ground is still on its way up, the chunks go on drawing the
/// land as it was (<see cref="ChunkRenderer.SetVeil"/>); the piece is taken away once they have drawn it as it is.
/// The dust, the clods and the light of it are drawn with the other effects (<c>CombatRenderer.Spells.cs</c>), the
/// casters' pose by <see cref="UnitRenderer"/> (<see cref="CastBy"/>). Nothing here is part of the game state.
/// Only with the low-poly ground (<see cref="ChunkRenderer.LowPoly"/>): the other looks keep the change at a stroke,
/// with the dust and the rest. Only where the player sees: under the fog of war the land stays as it was last seen.
/// </summary>
public partial class SpellRenderer : Node3D
{
    /// <summary>What the ground does.</summary>
    public enum Kind : byte
    {
        /// <summary>An earth wall heaving up out of the ground.</summary>
        WallRise,
        /// <summary>An earth wall crumbling back into it.</summary>
        WallFall,
        /// <summary>The ground over a chasm caving in.</summary>
        ChasmOpen,
        /// <summary>The ground coming up again to close a chasm.</summary>
        ChasmClose,
    }

    /// <summary>One change of the ground as it is drawn: where, when, and how long each part of it takes.</summary>
    public sealed class Shift
    {
        public Kind Kind;
        public int Owner;
        /// <summary>Counts up from 1: which shift this is of the match's.</summary>
        public long Serial;
        /// <summary>The tick the rules changed the ground in.</summary>
        public long Born;
        /// <summary>The two ends of its line on the ground (metres): it runs along from the first to the second.</summary>
        public Vector3 From, To;
        /// <summary>Half its width across the line (metres), and how far up or down the ground moves (metres).</summary>
        public float Half, Travel;
        /// <summary>The level (blocks) units stand at beside it.</summary>
        public int Level;
        /// <summary>Seconds before any of it moves, that the move takes to run from one end to the other, and that each part takes.</summary>
        public float Start, Wave, Move;
        /// <summary>Seconds more that a part may lag behind its place in the line.</summary>
        public float Lag;
        public uint Seed;
        /// <summary>The units (ids) that cast it; none for a wall crumbling or a chasm closing.</summary>
        public readonly List<int> Casters = new();
        /// <summary>The blocks the rules changed.</summary>
        public readonly List<(int X, int Y, int Z)> Blocks = new();

        /// <summary>Seconds from the tick it happened in until the ground is where it ends up.</summary>
        public float Seconds => Start + Wave + Lag + Move;

        /// <summary>How far along its line (0 at <see cref="From"/>, 1 at <see cref="To"/>) a place (metres) lies.</summary>
        public float Along(float x, float z)
        {
            float dx = To.X - From.X, dz = To.Z - From.Z, l2 = dx * dx + dz * dz;
            return l2 < 1e-6f ? 0f : Math.Clamp(((x - From.X) * dx + (z - From.Z) * dz) / l2, 0f, 1f);
        }

        /// <summary>How far to one side of its line (metres, either sign) a place lies.</summary>
        public float Across(float x, float z)
        {
            float dx = To.X - From.X, dz = To.Z - From.Z, l = Mathf.Sqrt(dx * dx + dz * dz);
            return l < 1e-3f ? 0f : ((x - From.X) * dz - (z - From.Z) * dx) / l;
        }

        /// <summary>Seconds after the tick it happened in that the part <paramref name="along"/> its line (0..1) starts to move.</summary>
        public float Begins(float along) => Start + Wave * along;

        // What it is drawn from, and with.
        internal Dictionary<(int X, int Y, int Z), BlockType>? Overlay, Veiled;
        internal Dictionary<(int X, int Z), (int Lo, int Hi)> Columns = new();
        internal Piece? Piece;
        internal bool Built, Unveiled;
        /// <summary>Where its casters stood, summed (metres).</summary>
        internal Vector3 CastFrom;
        internal int Settled;
        /// <summary>Seconds since the tick it happened in, as of the frame being drawn.</summary>
        internal float Age;
    }

    /// <summary>The ground of a shift as it is drawn: its triangles as they stand in place, and how each vertex moves.</summary>
    internal sealed class Piece
    {
        public MeshInstance3D Node = null!;
        public ArrayMesh Mesh = null!;
        public Godot.Collections.Array Arrays = null!;
        public Vector3[] Base = Array.Empty<Vector3>(), Now = Array.Empty<Vector3>();
        /// <summary>Per vertex: the level of the ground it grows out of (metres), its place along the line, its lag (seconds) and a number of its own.</summary>
        public float[] Ground = Array.Empty<float>(), Along = Array.Empty<float>(), Lag = Array.Empty<float>(), Own = Array.Empty<float>();
        /// <summary>Per vertex: how much of the move's overshoot it takes part in, 1 over the shift's own columns and none a block out.</summary>
        public float[] Over = Array.Empty<float>();
        /// <summary>Its mesh is as its vertices lie, and none of them is moving.</summary>
        public bool Rested;
    }

    private const float Bs = ChunkMesher.BlockSize;
    private const int S = VoxelWorld.ChunkSize;

    /// <summary>How far under the ground (blocks) a part of a wall lies that has not risen yet, or has sunk away: under the land's swells.</summary>
    private const float Sunk = 0.3f;

    /// <summary>Seconds a piece may stay after its ground is in place, waiting for the chunks to draw the land as it is.</summary>
    private const float MaxLinger = 1.5f;

    /// <summary>Seconds a shift is kept after it is over, for those that draw its dust.</summary>
    private const float Kept = 4f;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private ShaderMaterial _material = null!;
    private readonly List<Shift> _shifts = new();
    private readonly Dictionary<EarthWall, Known> _walls = new();
    private readonly Dictionary<Chasm, Known> _chasms = new();
    private readonly List<object> _gone = new();
    private readonly Dictionary<(int X, int Y, int Z), BlockType> _veil = new();
    private readonly Dictionary<int, long> _readySeen = new();
    private readonly Dictionary<int, (long Tick, Kind Kind, Vector3 At)> _castBy = new();
    private readonly LowPolyMesher.Triangles _tris = new();
    private BlockType[]? _wide;
    private long _serial;
    private (long, long, long, long, long) _lastCasts = (-1, -1, -1, -1, -1);
    private readonly List<Shift> _cast = new();
    private readonly long[] _count = new long[Enum.GetValues<Kind>().Length];
    private long _pieces, _triangles;
    private double _buildMs;

    /// <summary>What a wall or a chasm was made of when last looked at: what is drawn moving when it goes.</summary>
    private sealed class Known
    {
        public long Seen;
        public BlockType[] Was = Array.Empty<BlockType>();
    }

    /// <summary>The shifts of the last few seconds, oldest first.</summary>
    public IReadOnlyList<Shift> Shifts => _shifts;

    /// <summary>
    /// For <c>print</c>: the shifts drawn so far by kind, the pieces of ground made for them and their triangles, the
    /// pieces moving now, the blocks the chunks draw as they were, and the casts seen.
    /// </summary>
    public string Describe()
    {
        int moving = 0;
        foreach (var s in _shifts)
            if (s.Piece != null) moving++;
        return $"wall_rises={_count[(int)Kind.WallRise]} wall_falls={_count[(int)Kind.WallFall]} chasm_opens={_count[(int)Kind.ChasmOpen]} " +
               $"chasm_closes={_count[(int)Kind.ChasmClose]} spell_pieces={_pieces} spell_tris={_triangles} spell_moving={moving} " +
               $"spell_veiled={_veil.Count} spell_casts={_casts} spell_build_ms={(_pieces == 0 ? 0 : _buildMs / _pieces):F1}";
    }

    private long _casts;

    /// <summary>The shifts of a kind begun so far.</summary>
    public long Count(Kind kind) => _count[(int)kind];

    public void Init(Simulation sim, FogOfWar fog, TerrainMaterials terrain)
    {
        _sim = sim;
        _fog = fog;
        _current = this;
        _material = terrain.Opaque;
        // What stands when the match is taken up (a saved game) is not new.
        foreach (var wall in sim.Spells.Walls) _walls[wall] = Look(wall.Blocks, new Known());
        foreach (var chasm in sim.Spells.Chasms) _chasms[chasm] = Look(chasm.Blocks, new Known());
        var u = sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            long ready = sim.Spells.ReadyAt(i);
            if (ready > 0) _readySeen[u.Id[i]] = ready;
        }
        _lastCasts = (sim.Spells.LastCast, sim.Spells.LastChasm, sim.Spells.LastFreeze, sim.Spells.LastFlood, sim.Spells.LastGrove);
    }

    /// <summary>
    /// The unit's last terrain spell, if it cast one: the tick, what it did to the ground, and the middle of where
    /// (metres). For its pose (see <see cref="Detail.Strike.Conjure"/>).
    /// </summary>
    public bool CastBy(int id, out long tick, out Kind kind, out Vector3 at)
    {
        bool cast = _castBy.TryGetValue(id, out var c);
        (tick, kind, at) = (c.Tick, c.Kind, c.At);
        return cast;
    }

    private Known Look(List<(int X, int Y, int Z)> blocks, Known known)
    {
        if (known.Was.Length != blocks.Count) known.Was = new BlockType[blocks.Count];
        var w = _sim.World;
        for (int k = 0; k < blocks.Count; k++) known.Was[k] = w.Get(blocks[k].X, blocks[k].Y, blocks[k].Z);
        known.Seen = _sim.Tick;
        return known;
    }

    /// <summary>After each tick: the walls and chasms that came and went in it start to move.</summary>
    public void AfterTick()
    {
        var spells = _sim.Spells;
        var w = _sim.World;
        long tick = _sim.Tick - 1;

        foreach (var wall in spells.Walls)
        {
            if (!_walls.TryGetValue(wall, out var known))
            {
                _walls[wall] = known = new Known();
                if (wall.Raised == tick)
                {
                    var s = Begin(Kind.WallRise, wall.Owner, wall.Blocks);
                    // The chunks go on drawing the open air there until the wall is up.
                    s.Veiled = new();
                    foreach (var b in wall.Blocks) s.Veiled[b] = BlockType.Air;
                    Veil(s);
                }
            }
            Look(wall.Blocks, known);
        }
        _gone.Clear();
        foreach (var (wall, known) in _walls)
            if (known.Seen != _sim.Tick) _gone.Add(wall);
        foreach (EarthWall wall in _gone)
        {
            // What stood of it a tick ago and is gone now sinks back.
            var known = _walls[wall];
            _walls.Remove(wall);
            var overlay = new Dictionary<(int X, int Y, int Z), BlockType>();
            var fell = new List<(int X, int Y, int Z)>();
            for (int k = 0; k < wall.Blocks.Count && k < known.Was.Length; k++)
            {
                var b = wall.Blocks[k];
                if (known.Was[k] is not (BlockType.Soil or BlockType.Grass) || w.Get(b.X, b.Y, b.Z) != BlockType.Air) continue;
                overlay[b] = known.Was[k];
                fell.Add(b);
            }
            if (fell.Count > 0) Begin(Kind.WallFall, wall.Owner, fell).Overlay = overlay;
        }

        foreach (var chasm in spells.Chasms)
        {
            if (!_chasms.TryGetValue(chasm, out var known))
            {
                _chasms[chasm] = known = new Known();
                if (chasm.Opened == tick)
                {
                    // The ground that was there, as it lay, falls in.
                    var s = Begin(Kind.ChasmOpen, chasm.Owner, chasm.Blocks);
                    s.Overlay = new();
                    for (int k = 0; k < chasm.Blocks.Count; k++) s.Overlay[chasm.Blocks[k]] = chasm.Was[k];
                }
            }
            Look(chasm.Blocks, known);
        }
        _gone.Clear();
        foreach (var (chasm, known) in _chasms)
            if (known.Seen != _sim.Tick) _gone.Add(chasm);
        foreach (Chasm chasm in _gone)
        {
            // The ground that came back where the chasm stood open a tick ago rises into place.
            var known = _chasms[chasm];
            _chasms.Remove(chasm);
            var back = new List<(int X, int Y, int Z)>();
            var veiled = new Dictionary<(int X, int Y, int Z), BlockType>();
            for (int k = 0; k < chasm.Blocks.Count && k < known.Was.Length; k++)
            {
                var b = chasm.Blocks[k];
                if (known.Was[k] is not (BlockType.Air or BlockType.Water) || w.Get(b.X, b.Y, b.Z) != chasm.Was[k] || chasm.Was[k] == BlockType.Air) continue;
                veiled[b] = known.Was[k];
                back.Add(b);
            }
            if (back.Count == 0) continue;
            var s = Begin(Kind.ChasmClose, chasm.Owner, back);
            s.Veiled = veiled;
            Veil(s);
        }

        // Who cast: those whose wait began in this tick (the spell system notes no caster with what it makes). Looked
        // for after a cast of any spell, so that the wait of one who froze a river is not taken for a wall's later.
        var last = (spells.LastCast, spells.LastChasm, spells.LastFreeze, spells.LastFlood, spells.LastGrove);
        if (last != _lastCasts) FindCasters(tick);
        _lastCasts = last;
    }

    /// <summary>
    /// Notes the units whose wait after a spell began in this tick, each as a caster of the wall or the chasm of its
    /// side's begun in it that it stands in reach of (the nearest, of two).
    /// </summary>
    private void FindCasters(long tick)
    {
        var u = _sim.Units;
        float reach = (SpellSystem.CastRange + 6) * Bs;
        _cast.Clear();
        for (int k = _shifts.Count - 1; k >= 0 && _shifts[k].Born == tick; k--)
            if (_shifts[k].Kind is Kind.WallRise or Kind.ChasmOpen) _cast.Add(_shifts[k]);
        for (int i = 0; i < u.Count; i++)
        {
            long ready = _sim.Spells.ReadyAt(i);
            if (ready <= tick || _readySeen.GetValueOrDefault(u.Id[i]) == ready) continue;
            _readySeen[u.Id[i]] = ready;
            var at = new Vector3(u.X[i].ToFloat(), 0, u.Z[i].ToFloat()) * Bs;
            Shift? shift = null;
            float least = reach;
            foreach (var s in _cast)
            {
                if (s.Owner != u.Owner[i]) continue;
                var on = s.From.Lerp(s.To, s.Along(at.X, at.Z));
                float d = new Vector2(at.X - on.X, at.Z - on.Z).Length();
                if (d < least) (shift, least) = (s, d);
            }
            if (shift == null) continue;
            shift.Casters.Add(u.Id[i]);
            shift.CastFrom += at;
            _castBy[u.Id[i]] = (tick, shift.Kind, (shift.From + shift.To) * 0.5f);
            _casts++;
        }
        foreach (var s in _cast)
        {
            if (s.Casters.Count == 0) continue;
            // It runs away from those who cast it: from the end nearer them to the far one.
            var mid = s.CastFrom / s.Casters.Count;
            if (new Vector2(mid.X - s.To.X, mid.Z - s.To.Z).LengthSquared() < new Vector2(mid.X - s.From.X, mid.Z - s.From.Z).LengthSquared())
                (s.From, s.To) = (s.To, s.From);
        }
        if (_castBy.Count > 256) Forget();
    }

    /// <summary>Casts of casters that are gone.</summary>
    private void Forget()
    {
        var gone = new List<int>();
        foreach (int id in _castBy.Keys)
            if (_sim.Units.IndexOf(id) < 0) gone.Add(id);
        foreach (int id in gone)
        {
            _castBy.Remove(id);
            _readySeen.Remove(id);
        }
    }

    /// <summary>A shift of <paramref name="kind"/> over <paramref name="blocks"/>, begun in the tick just run.</summary>
    private Shift Begin(Kind kind, int owner, List<(int X, int Y, int Z)> blocks)
    {
        var s = new Shift { Kind = kind, Owner = owner, Serial = ++_serial, Born = _sim.Tick - 1 };
        s.Blocks.AddRange(blocks);
        int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach (var (x, y, z) in blocks)
        {
            s.Columns[(x, z)] = s.Columns.TryGetValue((x, z), out var c) ? (Math.Min(c.Lo, y), Math.Max(c.Hi, y)) : (y, y);
            (x0, x1, z0, z1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(z0, z), Math.Max(z1, z));
        }
        // The level units stand at beside it: the foot of a wall, the lip of a chasm (the commonest among its columns).
        var levels = new SortedDictionary<int, int>();
        foreach (var c in s.Columns.Values)
        {
            int level = kind is Kind.WallRise or Kind.WallFall ? c.Lo : c.Hi + 1;
            levels[level] = levels.GetValueOrDefault(level) + 1;
        }
        int most = 0;
        foreach (var (level, n) in levels)
            if (n > most) (s.Level, most) = (level, n);
        // Its line: through the middle of its columns, the way they lie longest (a line may be drawn at any angle, and
        // the Dwarves' Crack the Earth opens two chasms cornerwise), from end to end; and how far they reach to its sides.
        float mx = 0f, mz = 0f;
        foreach (var (x, z) in s.Columns.Keys) (mx, mz) = (mx + x + 0.5f, mz + z + 0.5f);
        (mx, mz) = (mx / s.Columns.Count, mz / s.Columns.Count);
        float sxx = 0f, szz = 0f, sxz = 0f;
        foreach (var (x, z) in s.Columns.Keys)
        {
            float dx = x + 0.5f - mx, dz = z + 0.5f - mz;
            (sxx, szz, sxz) = (sxx + dx * dx, szz + dz * dz, sxz + dx * dz);
        }
        float turn = Math.Abs(sxz) < 1e-3f && Math.Abs(sxx - szz) < 1e-3f ? 0f : 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
        float ax = Mathf.Cos(turn), az = Mathf.Sin(turn), t0 = float.MaxValue, t1 = float.MinValue, wide = 0f;
        foreach (var (x, z) in s.Columns.Keys)
        {
            float dx = x + 0.5f - mx, dz = z + 0.5f - mz, t = dx * ax + dz * az;
            (t0, t1, wide) = (Math.Min(t0, t), Math.Max(t1, t), Math.Max(wide, Math.Abs(dx * az - dz * ax)));
        }
        float y0 = s.Level * Bs;
        s.From = new Vector3((mx + ax * (t0 - 0.5f)) * Bs, y0, (mz + az * (t0 - 0.5f)) * Bs);
        s.To = new Vector3((mx + ax * (t1 + 0.5f)) * Bs, y0, (mz + az * (t1 + 0.5f)) * Bs);
        s.Half = (wide + 0.5f) * Bs;
        float length = s.From.DistanceTo(s.To) / Bs;
        s.Seed = LowPolyMesher.Hash(x0, (int)s.Born, z0) ^ (uint)kind * 0x9E3779B9u;
        switch (kind)
        {
            case Kind.WallRise:
                (s.Start, s.Wave, s.Move, s.Lag) = (0.1f, Math.Clamp(0.035f * length, 0.15f, 0.45f), 0.55f, 0.05f);
                s.Travel = SpellSystem.Height * Bs;
                break;
            case Kind.WallFall:
                (s.Start, s.Wave, s.Move, s.Lag) = (0f, 0f, 0.6f, 0.55f);
                s.Travel = SpellSystem.Height * Bs;
                break;
            case Kind.ChasmOpen:
                (s.Start, s.Wave, s.Move, s.Lag) = (0f, Math.Clamp(0.03f * length, 0.12f, 0.4f), 0.42f, 0.12f);
                s.Travel = (SpellSystem.ChasmDepth + 0.6f) * Bs;
                break;
            default:
                (s.Start, s.Wave, s.Move, s.Lag) = (0f, Math.Clamp(0.03f * length, 0.12f, 0.4f), 0.4f, 0.1f);
                s.Travel = (SpellSystem.ChasmDepth + 0.6f) * Bs;
                break;
        }
        _shifts.Add(s);
        _count[(int)kind]++;
        return s;
    }

    private void Veil(Shift s)
    {
        if (!ChunkRenderer.LowPoly || s.Veiled == null) return;
        foreach (var (at, shown) in s.Veiled) _veil[at] = shown;
        ChunkRenderer.SetVeil(_veil, s.Veiled.Keys);
    }

    private void Unveil(Shift s)
    {
        if (s.Unveiled || s.Veiled == null) return;
        s.Unveiled = true;
        if (!ChunkRenderer.LowPoly) return;
        foreach (var at in s.Veiled.Keys) _veil.Remove(at);
        ChunkRenderer.SetVeil(_veil, s.Veiled.Keys);
    }

    /// <summary>Moves every piece to where it is now, <paramref name="alpha"/> of the way to the next tick.</summary>
    public void UpdateFrame(float alpha)
    {
        double now = _sim.Tick - 1 + (double)alpha;
        _carrying.Clear();
        for (int k = 0; k < _shifts.Count; k++)
        {
            var s = _shifts[k];
            float t = (float)((now - s.Born) / Simulation.TicksPerSecond);
            s.Age = Math.Max(0f, t);
            bool over = t >= s.Seconds;
            if (!s.Built && !over && ChunkRenderer.LowPoly)
            {
                s.Built = true;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                s.Piece = Build(s);
                if (s.Piece != null)
                {
                    _pieces++;
                    _triangles += s.Piece.Base.Length / 3;
                    _buildMs += watch.Elapsed.TotalMilliseconds;
                }
            }
            if (s.Piece != null) Move(s, s.Piece, Math.Max(0f, t));
            if (s.Piece != null && !over && s.Kind is Kind.ChasmOpen or Kind.ChasmClose) _carrying.Add(s);
            if (over)
            {
                // New ground in place: the chunks draw the land as it is, and the piece goes once they have.
                Unveil(s);
                bool fresh = true;
                foreach (var (x, z) in s.Columns.Keys)
                    if (!ChunkRenderer.Fresh(x, s.Level, z, 2)) { fresh = false; break; }
                if (fresh) s.Settled++;
                if (s.Piece != null && (s.Veiled == null || s.Settled > 2 || t > s.Seconds + MaxLinger))
                {
                    s.Piece.Node.QueueFree();
                    s.Piece = null;
                }
            }
            if (t > s.Seconds + Kept && s.Piece == null)
            {
                Unveil(s);
                _shifts.RemoveAt(k--);
            }
        }
    }

    /// <summary>
    /// The ground of a shift as it stands in place: the land's smoothed surface round its blocks, worked out as the
    /// chunks work theirs out (with its <see cref="Shift.Overlay"/> put back, for ground the rules have taken away),
    /// and of that the triangles that are the wall's, or the chasm's lid.
    /// </summary>
    private Piece? Build(Shift s)
    {
        var w = _sim.World;
        int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach (var (x, y, z) in s.Blocks)
            (x0, x1, y0, y1, z0, z1) = (Math.Min(x0, x), Math.Max(x1, x), Math.Min(y0, y), Math.Max(y1, y), Math.Min(z0, z), Math.Max(z1, z));
        const int m = LowPolyMesher.Margin, wide = LowPolyMesher.WideSize, reach = 2;
        var buffer = _wide ??= new BlockType[LowPolyMesher.WideLength];
        _tris.Clear();
        for (int cy = Math.Max(0, (y0 - reach) / S); cy <= Math.Min(w.ChunksY - 1, (y1 + reach) / S); cy++)
        for (int cz = Math.Max(0, (z0 - reach) / S); cz <= Math.Min(w.ChunksZ - 1, (z1 + reach) / S); cz++)
        for (int cx = Math.Max(0, (x0 - reach) / S); cx <= Math.Min(w.ChunksX - 1, (x1 + reach) / S); cx++)
        {
            w.CopyBoxPadded(cx * S - m, cy * S - m, cz * S - m, S + 2 * m, buffer);
            if (s.Overlay != null)
                foreach (var ((x, y, z), b) in s.Overlay)
                {
                    int lx = x - cx * S, ly = y - cy * S, lz = z - cz * S;
                    if (lx < -m - 1 || ly < -m - 1 || lz < -m - 1 || lx > S + m || ly > S + m || lz > S + m) continue;
                    buffer[((ly + m + 1) * wide + lz + m + 1) * wide + lx + m + 1] = b;
                }
            int first = _tris.Count;
            LowPolyMesher.BuildGround(buffer, cx, cy, cz, _tris);
            var origin = new Vector3(cx, cy, cz) * (S * Bs);
            for (int i = first; i < _tris.Count; i++) _tris.Vertices[i] += origin;
        }

        bool wall = s.Kind is Kind.WallRise or Kind.WallFall;
        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var colours = new List<Color>();
        var ground = new List<float>();
        var tuck = new List<float>();
        var over = new List<float>();
        for (int i = 0; i + 2 < _tris.Count; i += 3)
        {
            Vector3 a = _tris.Vertices[i], b = _tris.Vertices[i + 1], c = _tris.Vertices[i + 2];
            var mid = (a + b + c) / 3f;
            int cx = Mathf.FloorToInt(mid.X / Bs), cz = Mathf.FloorToInt(mid.Z / Bs);
            // Under the fog of war the land is drawn as it was last seen: nothing moves there.
            if (!_fog.Sees(cx, cz)) continue;
            if (wall)
            {
                // The wall, the bank at its foot and the ground round that (nothing under it, a cave's roof say). The ground
                // runs out under the land as the chunks still draw it (see Tuck): what is all under that is not drawn.
                if (!Foot(s, cx, cz, out float foot) || mid.Y < foot - Bs || mid.Y > foot + (SpellSystem.Height + 1f) * Bs) continue;
                float da = Outside(s, a), db = Outside(s, b), dc = Outside(s, c);
                if (Math.Min(da, Math.Min(db, dc)) >= TuckEnd) continue;
                ground.Add(FootAt(s, a, foot));
                ground.Add(FootAt(s, b, foot));
                ground.Add(FootAt(s, c, foot));
                tuck.Add(Tuck(da));
                tuck.Add(Tuck(db));
                tuck.Add(Tuck(dc));
                over.Add(1f);
                over.Add(1f);
                over.Add(1f);
            }
            else
            {
                // The lid: the ground that lay over the chasm's own columns, and a rim of what lay round them. The land the
                // chunks draw is rounded off at the pit's lip, so a lid no wider than the pit would leave a gap all round
                // it; the rim covers that, and runs out under the land beyond as a wall's bank does (see Tuck).
                if (!Lip(s, cx, cz, out float lip) || Math.Abs(mid.Y - lip) > 0.75f * Bs) continue;
                float da = Outside(s, a), db = Outside(s, b), dc = Outside(s, c);
                if (Math.Min(da, Math.Min(db, dc)) >= TuckEnd) continue;
                for (int k = 0; k < 3; k++) ground.Add(0f);
                tuck.Add(Tuck(da));
                tuck.Add(Tuck(db));
                tuck.Add(Tuck(dc));
                // The rim comes up to where it lay and no further: past that it would stand out of the land round it.
                over.Add(1f - Mathf.SmoothStep(0f, 0.9f, da));
                over.Add(1f - Mathf.SmoothStep(0f, 0.9f, db));
                over.Add(1f - Mathf.SmoothStep(0f, 0.9f, dc));
            }
            for (int k = 0; k < 3; k++)
            {
                verts.Add(_tris.Vertices[i + k] - new Vector3(0, tuck[verts.Count], 0));
                normals.Add(_tris.Normals[i + k]);
                colours.Add(_tris.Colors[i + k]);
            }
        }
        if (verts.Count == 0) return null;

        var p = new Piece { Base = verts.ToArray(), Now = verts.ToArray(), Ground = ground.ToArray(), Over = over.ToArray() };
        int n = p.Base.Length;
        (p.Along, p.Lag, p.Own) = (new float[n], new float[n], new float[n]);
        for (int i = 0; i < n; i++)
        {
            var v = p.Base[i];
            // By the corner of the block grid it lies at, so vertices that meet move as one.
            int gx = Mathf.RoundToInt(v.X / Bs), gy = Mathf.RoundToInt(v.Y / Bs), gz = Mathf.RoundToInt(v.Z / Bs);
            uint h = LowPolyMesher.Hash(gx, gy ^ (int)(s.Seed & 0xFFFF), gz), hc = LowPolyMesher.Hash(gx, (int)(s.Seed >> 16), gz);
            p.Along[i] = s.Along(v.X, v.Z);
            p.Own[i] = (h & 0xFFFF) / 65535f;
            p.Lag[i] = s.Kind switch
            {
                // Crumbling: stretches of it go at their own time, in no order.
                Kind.WallFall => s.Lag * (0.75f * LowPolyMesher.Noise(gx, gz, 3, s.Seed) + 0.25f * ((hc & 0xFFFF) / 65535f)),
                Kind.ChasmOpen or Kind.ChasmClose => LidLag(s, v.X, v.Z),
                _ => s.Lag * ((hc & 0xFFFF) / 65535f),
            };
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = p.Now;
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colours.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = new Vector2[n];
        p.Arrays = arrays;
        p.Mesh = new ArrayMesh();
        p.Node = new MeshInstance3D { Mesh = p.Mesh, MaterialOverride = _material };
        AddChild(p.Node);
        return p;
    }

    /// <summary>
    /// Seconds the ground over a chasm at a place (metres) lags behind its place along the line: caving in, the middle
    /// goes first and the edges hang on a moment; closing, the edges come first and meet in the middle.
    /// </summary>
    private static float LidLag(Shift s, float x, float z)
    {
        float edge = Math.Clamp(Math.Abs(s.Across(x, z)) / Math.Max(0.01f, s.Half), 0f, 1f);
        return s.Lag * (s.Kind == Kind.ChasmOpen ? edge : 1f - edge);
    }

    /// <summary>The level (metres) of the ground that lay over a chasm's column, or over the highest of those near a column outside it; false further off.</summary>
    private static bool Lip(Shift s, int x, int z, out float lip)
    {
        if (s.Columns.TryGetValue((x, z), out var own))
        {
            lip = (own.Hi + 1) * Bs;
            return true;
        }
        int hi = int.MinValue;
        for (int dz = -Rim; dz <= Rim; dz++)
        for (int dx = -Rim; dx <= Rim; dx++)
            if (s.Columns.TryGetValue((x + dx, z + dz), out var c)) hi = Math.Max(hi, c.Hi);
        lip = (hi + 1) * Bs;
        return hi != int.MinValue;
    }

    // ---- What stands on ground that moves goes with it ----------------------------------------------------

    private static SpellRenderer? _current;
    private readonly List<Shift> _carrying = new();

    /// <summary>
    /// The height (blocks) at which to draw what stands at (x, z) (blocks) on the rules' <paramref name="level"/>,
    /// drawn at <paramref name="y"/> otherwise: the rules drop those over a chasm to its floor in a tick, and lift
    /// them out of it in a tick as it closes, but the ground they stood on is still on its way (see
    /// <see cref="Kind.ChasmOpen"/>, <see cref="Kind.ChasmClose"/>), and they ride it down, and up.
    /// </summary>
    public static float Carried(float x, float z, int level, float y)
    {
        if (_current is not { } r || r._carrying.Count == 0) return y;
        int cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z);
        foreach (var s in r._carrying)
        {
            if (!s.Columns.TryGetValue((cx, cz), out var col)) continue;
            float wx = x * Bs, wz = z * Bs, top = col.Hi + 1, fall = s.Travel / Bs;
            float u = Math.Clamp((s.Age - s.Begins(s.Along(wx, wz)) - LidLag(s, wx, wz)) / s.Move, 0f, 1f);
            if (s.Kind == Kind.ChasmOpen)
            {
                // One that fell in: on the ground as it falls, until that passes where the rules have it.
                float lid = top - fall * u * u;
                if (level < top && lid > level) return lid;
            }
            else if (level == top && u < 1f)
            {
                // One standing where it closed: on the ground as it comes up, no lower than the pit's floor.
                return Math.Min(level, Math.Max(col.Lo, top - fall * (1f - Heave(u))));
            }
        }
        return y;
    }

    /// <summary>
    /// Blocks out from a shift's own columns that the ground round them starts to be tucked under the land, and is
    /// wholly under it: past the first ring of columns round them, where the land is drawn much as it was, and short
    /// of the second.
    /// </summary>
    private const float TuckStart = 1.2f, TuckEnd = 1.95f;

    /// <summary>Columns round a shift's own that its piece reaches over.</summary>
    private const int Rim = 2;

    /// <summary>
    /// How far (metres) a vertex of a piece <paramref name="outside"/> blocks out from its shift's own columns is drawn
    /// under where it belongs. The bank at a wall's foot, and the rim of a chasm's lid, lie over land that the chunks
    /// draw too, nearly level with it: left at that the two would show through each other, and the piece's outer edge
    /// would stand a finger over the land or under it. So the piece dips under the land as it runs out, out where
    /// the two are all but the same, and they meet in a crease nobody sees.
    /// </summary>
    private static float Tuck(float outside) => 0.1f * Bs * Mathf.SmoothStep(TuckStart, TuckEnd, outside);

    /// <summary>How far (blocks, level) a place lies outside a wall's own columns: 0 over them.</summary>
    private static float Outside(Shift s, Vector3 v)
    {
        float x = v.X / Bs, z = v.Z / Bs, best = float.MaxValue;
        int cx = Mathf.FloorToInt(x), cz = Mathf.FloorToInt(z);
        for (int dz = -Rim - 1; dz <= Rim + 1; dz++)
        for (int dx = -Rim - 1; dx <= Rim + 1; dx++)
        {
            if (!s.Columns.ContainsKey((cx + dx, cz + dz))) continue;
            float ox = Math.Max(0f, Math.Max(cx + dx - x, x - (cx + dx + 1))), oz = Math.Max(0f, Math.Max(cz + dz - z, z - (cz + dz + 1)));
            best = Math.Min(best, Mathf.Sqrt(ox * ox + oz * oz));
        }
        return best;
    }

    /// <summary>The level (metres) of the ground a wall's column, or one near it, rose from; false further from the wall.</summary>
    private static bool Foot(Shift s, int x, int z, out float foot)
    {
        int lo = int.MaxValue;
        for (int dz = -Rim; dz <= Rim; dz++)
        for (int dx = -Rim; dx <= Rim; dx++)
            if (s.Columns.TryGetValue((x + dx, z + dz), out var c)) lo = Math.Min(lo, c.Lo);
        foot = lo * Bs;
        return lo != int.MaxValue;
    }

    /// <summary>The same for a vertex: the lowest foot of the wall's columns that meet at it, or <paramref name="fallback"/>.</summary>
    private static float FootAt(Shift s, Vector3 v, float fallback)
    {
        int lo = int.MaxValue;
        float x = v.X / Bs, z = v.Z / Bs;
        for (int k = 0; k < 4; k++)
            if (s.Columns.TryGetValue((Mathf.FloorToInt(x + (k & 1) - 0.5f), Mathf.FloorToInt(z + (k >> 1) - 0.5f)), out var c)) lo = Math.Min(lo, c.Lo);
        return lo == int.MaxValue ? fallback : lo * Bs;
    }

    /// <summary>Puts a piece's vertices where they are <paramref name="t"/> seconds after the tick its shift happened in.</summary>
    private void Move(Shift s, Piece p, float t)
    {
        bool busy = false;
        for (int i = 0; i < p.Base.Length; i++)
        {
            var v = p.Base[i];
            float u = Math.Clamp((t - s.Begins(p.Along[i]) - p.Lag[i]) / s.Move, 0f, 1f);
            if (u > 0f && u < 1f) busy = true;
            // The ground trembles while it moves.
            float shake = 4f * u * (1f - u) * 0.035f * Bs;
            float sx = shake * Mathf.Sin(t * 47f + p.Own[i] * 40f), sz = shake * Mathf.Cos(t * 53f + p.Own[i] * 31f);
            switch (s.Kind)
            {
                case Kind.WallRise:
                {
                    // Out of the ground it grows from, a little too far, and settles.
                    float k = Heave(u), g = p.Ground[i];
                    v = new Vector3(v.X + sx, g + (v.Y - g) * k - Sunk * Bs * (1f - Math.Min(1f, k)), v.Z + sz);
                    break;
                }
                case Kind.WallFall:
                {
                    // Slumping, slowly at first and then all at once.
                    float k = 1f - u * u * (0.6f + 0.4f * u), g = p.Ground[i];
                    v = new Vector3(v.X + sx * 1.6f, g + (v.Y - g) * k - Sunk * Bs * (1f - k), v.Z + sz * 1.6f);
                    break;
                }
                case Kind.ChasmOpen:
                    // Let go: it falls as things fall.
                    v.Y -= s.Travel * u * u;
                    break;
                default:
                {
                    // Up a little too far and back, over the pit itself; the ground round it only to where it lay.
                    float k = Heave(u);
                    if (k > 1f) k = 1f + (k - 1f) * p.Over[i];
                    v.Y -= s.Travel * (1f - k);
                    break;
                }
            }
            p.Now[i] = v;
        }
        // None of it on the move, and drawn where it lies: as it is.
        if (!busy && p.Rested) return;
        p.Rested = !busy;
        p.Arrays[(int)Mesh.ArrayType.Vertex] = p.Now;
        p.Mesh.ClearSurfaces();
        p.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, p.Arrays);
    }

    /// <summary>Up fast, a little past where it belongs, and back: 0 at 0, 1 at 1.</summary>
    public static float Heave(float u)
    {
        const float c1 = 1.25f, c3 = c1 + 1f;
        float d = u - 1f;
        return 1f + c3 * d * d * d + c1 * d * d;
    }

    public override void _ExitTree()
    {
        ChunkRenderer.SetVeil(null, _veil.Keys);
        if (_current == this) _current = null;
    }
}
