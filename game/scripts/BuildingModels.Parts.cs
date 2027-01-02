using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// A sculpted building breaking: the model cut up by the blocks of the building it stands for, so that a building
/// with blocks knocked out of it, one coming down, and every piece that falls off either is drawn as what is left
/// of the model, not as plain blocks.
///
/// Each triangle of the model goes with one block of the building: the block it lies in, or the nearest one for the
/// parts of a model that reach past its blocks (eaves, a chimney pot, a steeper roof). Big triangles are cut along
/// the blocks' faces first, so no piece of the model reaches far over a block that is not its own; the small ones
/// (shingles, boards, stones) go whole to the block their middle is in, which leaves a ragged edge where the model
/// breaks.
///
/// A model is only a skin, so the blocks give it its thickness. Where a block's share of the model meets the share
/// of a block that has gone, the break is closed with a rough face in the colour of that block's own skin; where it
/// meets the room inside, with a flat one, darker (the inside of a wall, the underside of a roof). Both are cut to
/// the inside of the model: a grid of fine voxels (<see cref="Fine"/> to a block) says where that is, namely where
/// the skin is in the way to either side along x and along z, and overhead. So nothing of them sticks out through
/// a roof that is lower than its blocks, and where the model is fatter than its blocks they go on out to it. The
/// skin itself is drawn from both sides (see <see cref="TerrainMaterials.Broken"/>), so whatever a break lays open
/// has something behind it.
///
/// A building that has lost nothing yet must look as its whole model does, which is drawn from the front only
/// (see <see cref="AlwaysCut"/> to check it). So the room is closed off only where it is shut in: a building the
/// air goes through (a pen under a lean-to, a ring of pillars under a dome) has no room to close. And skin whose
/// back the open air reaches in the whole model (the inner side of a hide, a lip that lies in the plane of the
/// face before it) is marked (<see cref="Parts.OneSided"/>) and drawn from the front only, as it is there.
///
/// Thread-safe: made once for each model and shape, off the main thread if asked (see <see cref="Warm"/>).
/// </summary>
public static partial class BuildingModels
{
    /// <summary>Triangles longer than this (blocks) along x, y or z are cut along the blocks' faces.</summary>
    private const float CutOver = 0.7f;

    /// <summary>How much darker than its skin the inside of a wall or roof is, and how far the middle of a broken face is knocked in at most (blocks).</summary>
    private const float InsideShade = 0.62f, BreakDepth = 0.26f;

    /// <summary>Fine voxels along a block in the grid that says where the inside of a model is.</summary>
    private const int Fine = 4;

    /// <summary>Blocks beside a building's own, and over them, that its model may reach into and still be closed where it breaks.</summary>
    private const int Reach = 1, ReachUp = 2;

    /// <summary>What is across a <see cref="Face"/> when it is not another block: the room inside the building.</summary>
    private const int Room = -1;

    // The six faces of a block: 0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z.
    private static readonly Vector3I[] FaceWay =
    {
        new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, -1, 0), new(0, 0, 1), new(0, 0, -1),
    };

    // The corners of each face of the unit block, counter-clockwise seen from outside.
    private static readonly Vector3[][] FaceCorners =
    {
        new[] { new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
        new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(0, 1, 0) },
        new[] { new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0) },
        new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1) },
        new[] { new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(0, 1, 1) },
        new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 0, 0) },
    };

    /// <summary>
    /// A stretch of the plane between a block's share of a model and what is next to it: on face <see cref="Way"/>
    /// of the cell (<see cref="Dx"/>, <see cref="Dy"/>, <see cref="Dz"/>) from the block (its own, or one beside it
    /// that the model reaches into), <see cref="Count"/> rectangles from <see cref="Rects"/> on. Across it is block
    /// <see cref="Other"/>'s share, or the <see cref="Room"/>.
    /// </summary>
    internal readonly record struct Face(sbyte Dx, sbyte Dy, sbyte Dz, byte Way, int Other, int Rects, int Count);

    /// <summary>A model cut up by the blocks of a building (see <see cref="BuildingModels"/>'s second half).</summary>
    public sealed class Parts
    {
        /// <summary>The building's blocks the model is cut up by.</summary>
        public readonly BuildingDef Shape;
        // The skin: three corners a triangle (blocks from the building's corner, wound as they are drawn), its normal
        // and its colour as the model has it; block k's triangles are [_start[k], _start[k + 1]).
        private readonly Vector3[] _corners;
        private readonly Vector3[] _normals;
        private readonly Color[] _colours;
        // Whether each triangle is drawn from the front only: the open air reaches its back in the whole model.
        private readonly bool[] _oneSided;
        private readonly int[] _start;
        // The colour of each block's insides.
        private readonly Color[] _tone;
        // What closes the model where it breaks: block k's faces are [_faceStart[k], _faceStart[k + 1]), their
        // rectangles four bytes each (u0, v0, u1, v1 in fine voxels across the face, from its first corner).
        private readonly Face[] _faces;
        private readonly int[] _faceStart;
        private readonly byte[] _rects;

        public int Blocks => _tone.Length;

        /// <summary>Blocks along each side of the boxes a broken building's mesh is made in (see <see cref="Boxes"/>).</summary>
        public const int BoxSize = 4;
        private Dictionary<int, int[]>? _boxes;

        /// <summary>The box block <paramref name="k"/> is in: a broken building is drawn a box at a time, so a block lost draws only the boxes round it again.</summary>
        public int BoxOf(int k)
        {
            var t = Shape.Blocks[k];
            return ((Math.Max(t.Y, 0) / BoxSize) << 16) | ((t.Z / BoxSize) << 8) | (t.X / BoxSize);
        }

        /// <summary>The blocks in each box (see <see cref="BoxOf"/>).</summary>
        public IReadOnlyDictionary<int, int[]> Boxes
        {
            get
            {
                if (_boxes is { } made) return made;
                var lists = new Dictionary<int, List<int>>();
                for (int k = 0; k < Blocks; k++)
                {
                    int box = BoxOf(k);
                    if (!lists.TryGetValue(box, out var list)) lists[box] = list = new List<int>();
                    list.Add(k);
                }
                var boxes = new Dictionary<int, int[]>();
                foreach (var (box, list) in lists) boxes[box] = list.ToArray();
                return _boxes = boxes;
            }
        }

        /// <summary>Triangles of skin on block <paramref name="k"/>.</summary>
        public int SkinOf(int k) => _start[k + 1] - _start[k];

        /// <summary>Triangles of skin drawn from the front only (see <see cref="BuildingModels"/>'s second half), in all.</summary>
        public int OneSided { get; }

        /// <summary>The colour of block <paramref name="k"/>'s insides: of its skin, or of what it is made of where it has none.</summary>
        public Color ToneOf(int k) => _tone[k];

        private int[][]? _meets;

        /// <summary>The blocks whose share of the model meets block <paramref name="k"/>'s: they are drawn differently when it comes or goes.</summary>
        public int[] Meets(int k)
        {
            if (_meets is not { } made)
            {
                var sets = new SortedSet<int>?[Blocks];
                for (int a = 0; a < Blocks; a++)
                    for (int i = _faceStart[a]; i < _faceStart[a + 1]; i++)
                    {
                        if (_faces[i].Other is not (var b and >= 0)) continue;
                        (sets[a] ??= new()).Add(b);
                        (sets[b] ??= new()).Add(a);
                    }
                made = new int[Blocks][];
                for (int a = 0; a < Blocks; a++)
                {
                    made[a] = new int[sets[a]?.Count ?? 0];
                    sets[a]?.CopyTo(made[a]);
                }
                _meets = made;
            }
            return made[k];
        }

        /// <summary>
        /// True if every block of <paramref name="which"/> is part of what is drawn (<paramref name="has"/>) and so is
        /// every block whose share of the model meets theirs: <see cref="Add"/> then gives what it gives for the model
        /// with nothing gone, whatever else of it has.
        /// </summary>
        public bool Whole(bool[] has, IReadOnlyList<int> which)
        {
            foreach (int k in which)
            {
                if (!has[k]) return false;
                for (int i = _faceStart[k]; i < _faceStart[k + 1]; i++)
                    if (_faces[i].Other >= 0 && !has[_faces[i].Other]) return false;
            }
            return true;
        }

        internal Parts(BuildingDef shape, Vector3[] corners, Vector3[] normals, Color[] colours, bool[] oneSided, int[] start, Color[] tone,
            Face[] faces, int[] faceStart, byte[] rects)
        {
            (Shape, _corners, _normals, _colours, _oneSided, _start, _tone) = (shape, corners, normals, colours, oneSided, start, tone);
            (_faces, _faceStart, _rects) = (faces, faceStart, rects);
            foreach (bool one in oneSided)
                if (one) OneSided++;
        }

        /// <summary>Triangle <paramref name="i"/> of the skin, in metres, in the colour <paramref name="team"/> (already muted), marked if it is drawn from the front only.</summary>
        private void Skin(LowPolyMesher.Triangles to, int i, Color team)
        {
            float s = ChunkMesher.BlockSize, mark = _oneSided[i] ? 1f : 0f;
            to.Add(_corners[i * 3] * s, _corners[i * 3 + 1] * s, _corners[i * 3 + 2] * s, _normals[i], Resolve(_colours[i], team), mark, mark, mark);
        }

        /// <summary>The block of the building at (x, y, z) from its corner, or -1.</summary>
        public int At(int x, int y, int z) => Shape.BlockAt(x, y, z);

        /// <summary>
        /// Adds the blocks <paramref name="which"/> to <paramref name="to"/> (metres from the building's corner): their
        /// skin, in the owner's colour <paramref name="team"/>, and what closes it against what is not there.
        /// <paramref name="has"/> says, for every block of the building, whether it is part of what is drawn (a block
        /// of <paramref name="which"/> that is not is left out). Returns the triangles added.
        /// </summary>
        public int Add(LowPolyMesher.Triangles to, Color team, bool[] has, IReadOnlyList<int> which)
        {
            team = Muted(team);
            int before = to.Count;
            foreach (int k in which)
            {
                if (k < 0 || k >= has.Length || !has[k]) continue;
                for (int i = _start[k]; i < _start[k + 1]; i++) Skin(to, i, team);
                for (int i = _faceStart[k]; i < _faceStart[k + 1]; i++)
                    if (_faces[i].Other < 0 || !has[_faces[i].Other]) Close(to, k, i);
            }
            return (to.Count - before) / 3;
        }

        /// <summary>Face <paramref name="i"/> of block <paramref name="k"/>: what closes its share of the model against the room, or against a block that is not there.</summary>
        private void Close(LowPolyMesher.Triangles to, int k, int i)
        {
            var f = _faces[i];
            var t = Shape.Blocks[k];
            bool room = f.Other < 0;
            var at = new Vector3(t.X + f.Dx, t.Y + f.Dy, t.Z + f.Dz);
            uint h = DressingKit.Hash((uint)i, 0x51ED270Bu);
            // The inside of a wall or the underside of a roof is in the shade; a floor lies open to the light.
            bool floor = t.Block == BlockType.Floor;
            var tone = room && !floor ? Shaded(_tone[k], InsideShade) : _tone[k];
            for (int r = 0; r < f.Count; r++)
            {
                int o = (f.Rects + r) * 4;
                int u0 = _rects[o], v0 = _rects[o + 1], u1 = _rects[o + 2], v1 = _rects[o + 3];
                // A whole face where two blocks broke apart is rough; the rest is flat, each stretch its own shade.
                if (!room && u0 == 0 && v0 == 0 && u1 == Fine && v1 == Fine) Break(to, at, f.Way, tone, h);
                else Flat(to, at, f.Way, u0, v0, u1, v1, DressingKit.Vary(tone, DressingKit.Hash(h, (uint)r), room && !floor ? 0.04f : 0.11f));
            }
        }

        /// <summary>
        /// A stretch of a box's corners (see <see cref="BoxLayout"/>) that is drawn or not as one: block
        /// <see cref="Block"/>'s skin and what closes it against the room (<see cref="Other"/> is -1: drawn while the
        /// block stands), or what closes it against block <see cref="Other"/> (drawn while it stands and that one
        /// does not).
        /// </summary>
        public readonly record struct Run(int First, int Count, int Block, int Other)
        {
            /// <summary>Whether it is drawn when the blocks <paramref name="has"/> says stand.</summary>
            public bool Shown(bool[] has) => has[Block] && (Other < 0 || !has[Other]);
        }

        /// <summary>
        /// Where everything a box of the model can ever show lies when it is all laid out in a fixed order (see
        /// <see cref="AddBox"/>): for each of its blocks the skin, then each of its faces, those against other
        /// blocks too. A mesh made of all of it, with the corners of the stretches that do not show now all in one
        /// place (so they draw nothing), need not be made again when a block comes or goes: only the corners of the
        /// blocks drawn differently are sent to it again (see <see cref="BuildingDressing"/>).
        /// </summary>
        public sealed class BoxLayout
        {
            public required Run[] Runs;
            /// <summary>For each block of the box, in the order of <see cref="Parts.Boxes"/>: its runs and its corners.</summary>
            public required (int FirstRun, int Runs, int First, int Count)[] Blocks;
            /// <summary>What holds every corner (metres from the building's corner).</summary>
            public required Aabb Bounds;

            /// <summary>Triangles drawn when the blocks <paramref name="has"/> says stand.</summary>
            public int Shown(bool[] has)
            {
                int corners = 0;
                foreach (var r in Runs)
                    if (r.Shown(has)) corners += r.Count;
                return corners / 3;
            }
        }

        private readonly Dictionary<int, BoxLayout> _layouts = new();
        private int[]? _inBox;

        /// <summary>The layout of box <paramref name="box"/>, once <see cref="AddBox"/> has worked it out.</summary>
        public BoxLayout? LayoutOf(int box) => _layouts.GetValueOrDefault(box);

        /// <summary>Where block <paramref name="k"/> is among the blocks of its box (see <see cref="Boxes"/>).</summary>
        public int InBox(int k)
        {
            if (_inBox is not { } made)
            {
                made = new int[Blocks];
                foreach (var which in Boxes.Values)
                    for (int j = 0; j < which.Length; j++) made[which[j]] = j;
                _inBox = made;
            }
            return made[k];
        }

        /// <summary>
        /// Adds everything block <paramref name="k"/> can ever show to <paramref name="to"/> (metres from the
        /// building's corner), in the owner's colour <paramref name="team"/>: its skin, then each of its faces,
        /// against the room and against other blocks alike. Always the same triangles in the same order. The
        /// stretches that show together are noted in <paramref name="runs"/>, if given.
        /// </summary>
        public void AddBlock(LowPolyMesher.Triangles to, Color team, int k, List<Run>? runs = null) => All(to, Muted(team), k, runs);

        private void All(LowPolyMesher.Triangles to, Color muted, int k, List<Run>? runs)
        {
            int first = to.Count;
            for (int i = _start[k]; i < _start[k + 1]; i++) Skin(to, i, muted);
            if (runs != null && to.Count > first) runs.Add(new Run(first, to.Count - first, k, -1));
            for (int i = _faceStart[k]; i < _faceStart[k + 1]; i++)
            {
                int from = to.Count, other = _faces[i].Other;
                Close(to, k, i);
                if (runs == null || to.Count == from) continue;
                // One run with the stretch before it when both show together.
                if (runs.Count > 0 && runs[^1] is var last && last.Block == k && last.Other == other && last.First + last.Count == from)
                    runs[^1] = last with { Count = to.Count - last.First };
                else runs.Add(new Run(from, to.Count - from, k, other));
            }
        }

        /// <summary>
        /// Adds everything box <paramref name="box"/> can ever show to <paramref name="to"/>, which must be empty
        /// (see <see cref="AddBlock"/>), and returns where each stretch of it lies: worked out the first time, and
        /// the same ever after (on the main thread).
        /// </summary>
        public BoxLayout AddBox(LowPolyMesher.Triangles to, Color team, int box)
        {
            var which = Boxes[box];
            var muted = Muted(team);
            if (_layouts.TryGetValue(box, out var made))
            {
                foreach (int k in which) All(to, muted, k, null);
                return made;
            }
            var runs = new List<Run>();
            var spans = new (int FirstRun, int Runs, int First, int Count)[which.Length];
            for (int j = 0; j < which.Length; j++)
            {
                int firstRun = runs.Count, first = to.Count;
                All(to, muted, which[j], runs);
                spans[j] = (firstRun, runs.Count - firstRun, first, to.Count - first);
            }
            Vector3 low = Vector3.Zero, high = Vector3.Zero;
            for (int i = 0; i < to.Count; i++)
            {
                var c = to.Vertices[i];
                low = i == 0 ? c : low.Min(c);
                high = i == 0 ? c : high.Max(c);
            }
            return _layouts[box] = new BoxLayout { Runs = runs.ToArray(), Blocks = spans, Bounds = new Aabb(low, high - low) };
        }

        /// <summary>A flat stretch of face <paramref name="f"/> of the cell at <paramref name="at"/> (in fine voxels across it).</summary>
        private static void Flat(LowPolyMesher.Triangles to, Vector3 at, int f, int u0, int v0, int u1, int v1, Color c)
        {
            var q = FaceCorners[f];
            Vector3 o = at + q[0], u = (q[1] - q[0]) / Fine, v = (q[3] - q[0]) / Fine;
            var n = (Vector3)FaceWay[f];
            Vector3 a = o + u * u0 + v * v0, b = o + u * u1 + v * v0, d = o + u * u1 + v * v1, e = o + u * u0 + v * v1;
            Tri(to, a, b, d, n, c);
            Tri(to, a, d, e, n, c);
        }

        /// <summary>A face where the block at <paramref name="at"/> broke from the next: four facets about a middle knocked in, each its own shade.</summary>
        private static void Break(LowPolyMesher.Triangles to, Vector3 at, int f, Color tone, uint h)
        {
            var q = FaceCorners[f];
            var way = (Vector3)FaceWay[f];
            float u = 0.3f + 0.4f * ((h >> 8 & 0xFF) / 255f), v = 0.3f + 0.4f * ((h >> 16 & 0xFF) / 255f);
            var mid = at + q[0].Lerp(q[1], u).Lerp(q[3].Lerp(q[2], u), v) - way * (0.05f + (BreakDepth - 0.05f) * ((h >> 24) / 255f));
            for (int k = 0; k < 4; k++)
            {
                var a = at + q[k];
                var b = at + q[(k + 1) & 3];
                var c = DressingKit.Vary(tone, DressingKit.Hash(h, (uint)k), 0.13f);
                Tri(to, a, b, mid, way, c);
            }
        }

        /// <summary>One triangle (blocks) facing <paramref name="outward"/>, wound as the rest of a model is drawn (see <see cref="DressingKit.Tri"/>).</summary>
        private static void Tri(LowPolyMesher.Triangles to, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color col)
        {
            var cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-10f) return;
            // Counter-clockwise seen from where its normal points, then drawn the other way round, as the skin is.
            if (cross.Dot(outward) < 0)
            {
                (b, c) = (c, b);
                cross = -cross;
            }
            col.A = LowPolyMesher.SmoothMark;
            float s = ChunkMesher.BlockSize;
            to.Add(a * s, c * s, b * s, cross.Normalized(), col, 0f, 0f, 0f); // seen from either side
        }

        private static Color Shaded(Color c, float by) => new(c.R * by, c.G * by, c.B * by, c.A);
    }

    /// <summary>The owner's colour a little toned down on the buildings, as the rest of their palette is (the converter's MUTE).</summary>
    private static Color Muted(Color team) => team.Lerp(new Color(team.Luminance, team.Luminance, team.Luminance), TeamMute) * 0.85f;

    /// <summary>A model's colour as it is drawn (see the MSHC marks), with <paramref name="team"/> already muted.</summary>
    private static Color Resolve(Color raw, Color team)
    {
        var col = raw.A8 switch
        {
            0 => new Color(team.R * raw.R, team.G * raw.R, team.B * raw.R),
            128 => DressingKit.NightGlow(new Color(raw.R, raw.G, raw.B)),
            160 => DressingKit.Glow(new Color(raw.R, raw.G, raw.B)),
            _ => new Color(raw.R, raw.G, raw.B),
        };
        if (col.A >= 1f) col.A = LowPolyMesher.SmoothMark;
        return col;
    }

    private static readonly Dictionary<(string Model, BuildingDef Shape), Parts> _parts = new();
    private static readonly HashSet<(string, BuildingDef)> _warming = new();

    /// <summary>Models cut up so far, for <c>print</c>.</summary>
    public static int PartsMade { get { lock (_lock) return _parts.Count; } }

    private static int _skinShutIn;

    /// <summary>Triangles of skin left out of the models cut up so far because nobody can see them while the building is whole (see <see cref="Cut"/>), for <c>print</c>.</summary>
    public static int SkinShutIn => System.Threading.Volatile.Read(ref _skinShutIn);
    private static int _skinOneSided, _roomOpen;
    /// <summary>Triangles of skin drawn from the front only in all the models cut up so far, and fine squares of room left unclosed because the air goes through there (see <see cref="BuildingModels"/>'s second half).</summary>
    public static int SkinOneSided => System.Threading.Volatile.Read(ref _skinOneSided);
    public static int RoomLeftOpen => System.Threading.Volatile.Read(ref _roomOpen);

    /// <summary>
    /// The model a building that stood as <paramref name="src"/> says was drawn as, cut up by its blocks; null if it
    /// was not drawn as a model (see <see cref="Shows"/>): a site, one being taken down, one in another shape, one
    /// with no model.
    /// </summary>
    public static Parts? PartsOf(Simulation sim, PieceSource src)
    {
        if (!On || !BuildingDressing.On || !BuildingStyles.On || !LowPolyBuildings.On || !ChunkRenderer.LowPoly) return null;
        if (!src.Finished || !ReferenceEquals(src.Def.Shaped(src.Look), src.Def)) return null;
        return NameOf(sim, src.Def, src.Owner) is { } name ? PartsOf(name, src.Def) : null;
    }

    /// <summary>The model <paramref name="b"/> is drawn as (see <see cref="Shows"/>), cut up by its blocks; null if it has none.</summary>
    public static Parts? PartsOf(Simulation sim, Building b) => NameOf(sim, b) is { } name ? PartsOf(name, b.Shape) : null;

    private static Parts? PartsOf(string name, BuildingDef shape)
    {
        var key = (name, shape);
        lock (_lock)
            if (_parts.TryGetValue(key, out var made)) return made;
        if (Get(name) is not { } m) return null;
        var parts = Cut(m, shape);
        lock (_lock) _parts[key] = parts;
        return parts;
    }

    /// <summary>
    /// Cuts <paramref name="b"/>'s model up ahead of when it is first wanted, on another thread: a big model takes a
    /// few hundredths of a second, which is better not spent in the frame the first stone hits it.
    /// </summary>
    public static void Warm(Simulation sim, Building b)
    {
        if (NameOf(sim, b) is not { } name) return;
        var shape = b.Shape;
        lock (_lock)
            if (_parts.ContainsKey((name, shape)) || !_warming.Add((name, shape))) return;
        System.Threading.Tasks.Task.Run(() => PartsOf(name, shape));
    }

    private static Parts Cut(Model m, BuildingDef shape)
    {
        IReadOnlyList<TemplateBlock> blocks = shape.Blocks;
        int n = blocks.Count;
        var corners = new List<Vector3>(m.Corners.Length + m.Corners.Length / 3);
        var colours = new List<Color>(m.Corners.Length / 3 + m.Corners.Length / 9);
        var owners = new List<int>(m.Corners.Length / 3 + m.Corners.Length / 9);
        var nearest = new Dictionary<Vector3I, int>();

        // The block a cell that is not one of the building's goes with: the nearest (one under it a little sooner
        // than one over it: what reaches past the blocks rests on them).
        int Nearest(Vector3I cell)
        {
            if (nearest.TryGetValue(cell, out int k)) return k;
            long best = long.MaxValue;
            k = -1;
            for (int j = 0; j < n; j++)
            {
                var t = blocks[j];
                long dx = t.X - cell.X, dy = t.Y - cell.Y, dz = t.Z - cell.Z;
                long d = 10 * (dx * dx + dz * dz) + (dy < 0 ? 9 : 11) * dy * dy;
                if (d < best) (best, k) = (d, j);
            }
            nearest[cell] = k;
            return k;
        }

        int Owner(Vector3 p)
        {
            var cell = new Vector3I(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y), Mathf.FloorToInt(p.Z));
            int k = shape.BlockAt(cell.X, cell.Y, cell.Z);
            return k >= 0 ? k : Nearest(cell);
        }

        // Skin nobody can see while the building is whole is left out: a model sculpted a storey at a time has the
        // lid of each storey and the underside of the next inside it, which would close a room over again once its
        // roof has fallen in. Only skin within the building's own blocks and the room they shut in: what a model
        // has out past its blocks (a porch, a cage of bars, a fence) is never looked at.
        var inside = new Inside(m, shape);
        var open = OpenCells(shape);
        var marks = new List<bool>(m.Corners.Length / 3 + m.Corners.Length / 9);
        int shutIn = 0;
        bool Within(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.X), y = Mathf.FloorToInt(p.Y), z = Mathf.FloorToInt(p.Z);
            return shape.BlockAt(x, y, z) >= 0 || !open(x, y, z);
        }

        void Emit(Vector3 a, Vector3 b, Vector3 c, Color col, int owner)
        {
            var cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-10f || owner < 0) return;
            // Looked at in its middle and near each of its corners.
            var mid = (a + b + c) / 3f;
            Vector3 pa = a.Lerp(mid, 0.15f), pb = b.Lerp(mid, 0.15f), pc = c.Lerp(mid, 0.15f);
            var normal = cross.Normalized();
            if (!AsSculpted && Within(mid) && Within(pa) && Within(pb) && Within(pc)
                && inside.ShutIn(mid, normal) && inside.ShutIn(pa, normal) && inside.ShutIn(pb, normal) && inside.ShutIn(pc, normal))
            {
                shutIn++;
                return;
            }
            corners.Add(a); corners.Add(b); corners.Add(c);
            colours.Add(col);
            owners.Add(owner);
            // Its back is never seen while the building is whole (the whole model is drawn from the front only): where
            // the open air reaches it all over, it is not drawn from behind once the building is cut up either.
            marks.Add(!AsSculpted && inside.BackOpen(mid, normal) && inside.BackOpen(pa, normal) && inside.BackOpen(pb, normal) && inside.BackOpen(pc, normal));
        }

        var low = new List<Vector3>(8);
        var high = new List<Vector3>(8);
        var pending = new List<List<Vector3>>();
        var done = new List<List<Vector3>>();
        var src = m.Corners;
        for (int i = 0; i + 2 < src.Length; i += 3)
        {
            var (a, b, c) = (src[i], src[i + 1], src[i + 2]);
            var col = m.Colours[i];
            var size = new Vector3(
                Math.Max(a.X, Math.Max(b.X, c.X)) - Math.Min(a.X, Math.Min(b.X, c.X)),
                Math.Max(a.Y, Math.Max(b.Y, c.Y)) - Math.Min(a.Y, Math.Min(b.Y, c.Y)),
                Math.Max(a.Z, Math.Max(b.Z, c.Z)) - Math.Min(a.Z, Math.Min(b.Z, c.Z)));
            if (size.X <= CutOver && size.Y <= CutOver && size.Z <= CutOver)
            {
                Emit(a, b, c, col, Owner((a + b + c) / 3f));
                continue;
            }
            // Cut along every block face it crosses, an axis at a time.
            pending.Clear();
            pending.Add(new List<Vector3> { a, b, c });
            for (int axis = 0; axis < 3; axis++)
            {
                done.Clear();
                foreach (var p in pending)
                {
                    var rest = p;
                    float lo = float.MaxValue, hi = float.MinValue;
                    foreach (var v in p) { lo = Math.Min(lo, v[axis]); hi = Math.Max(hi, v[axis]); }
                    for (int plane = Mathf.FloorToInt(lo) + 1; plane < hi; plane++)
                    {
                        low.Clear(); high.Clear();
                        Split(rest, axis, plane, low, high);
                        if (low.Count >= 3) done.Add(new List<Vector3>(low));
                        rest = new List<Vector3>(high);
                        if (rest.Count < 3) break;
                    }
                    if (rest.Count >= 3) done.Add(rest);
                }
                pending.Clear();
                pending.AddRange(done);
            }
            foreach (var p in pending)
            {
                var mid = Vector3.Zero;
                foreach (var v in p) mid += v;
                int owner = Owner(mid / p.Count);
                for (int k = 1; k + 1 < p.Count; k++) Emit(p[0], p[k], p[k + 1], col, owner);
            }
        }

        // In the blocks' order, each block's triangles together.
        int tris = owners.Count;
        var start = new int[n + 1];
        foreach (int o in owners) start[o + 1]++;
        for (int k = 0; k < n; k++) start[k + 1] += start[k];
        var next = (int[])start.Clone();
        var outCorners = new Vector3[tris * 3];
        var outNormals = new Vector3[tris];
        var outColours = new Color[tris];
        var outMarks = new bool[tris];
        var area = new float[n];
        var sum = new Vector3[n];
        for (int i = 0; i < tris; i++)
        {
            int o = owners[i], at = next[o]++;
            var (a, b, c) = (corners[i * 3], corners[i * 3 + 1], corners[i * 3 + 2]);
            var cross = (b - a).Cross(c - a);
            // Counter-clockwise from outside in the file; drawn clockwise (see DressingKit.Tri), the normal outward.
            outCorners[at * 3] = a; outCorners[at * 3 + 1] = c; outCorners[at * 3 + 2] = b;
            outNormals[at] = cross.Normalized();
            outColours[at] = colours[i];
            outMarks[at] = marks[i];
            if (colours[i].A8 == 255)
            {
                float w = cross.Length();
                area[o] += w;
                sum[o] += new Vector3(colours[i].R, colours[i].G, colours[i].B) * w;
            }
        }

        // The colour of each block's insides: its own skin's. A block with none (inside a thick roof, a floor) takes
        // after the nearest block of its kind that has; if none of its kind has any, the colour of what it is made of.
        var tone = new Color[n];
        var toned = new bool[n];
        var queue = new Queue<int>();
        for (int k = 0; k < n; k++)
        {
            if (area[k] <= 1e-6f) continue;
            tone[k] = new Color(sum[k].X / area[k], sum[k].Y / area[k], sum[k].Z / area[k]);
            toned[k] = true;
            queue.Enqueue(k);
        }
        while (queue.Count > 0)
        {
            int k = queue.Dequeue();
            var t = blocks[k];
            foreach (var w in FaceWay)
            {
                int o = shape.BlockAt(t.X + w.X, t.Y + w.Y, t.Z + w.Z);
                if (o < 0 || toned[o] || blocks[o].Block != t.Block) continue;
                (tone[o], toned[o]) = (tone[k], true);
                queue.Enqueue(o);
            }
        }
        for (int k = 0; k < n; k++)
        {
            if (toned[k]) continue;
            var mean = Vector3.Zero;
            float weight = 0;
            for (int j = 0; j < n; j++)
            {
                if (area[j] <= 1e-6f || blocks[j].Block != blocks[k].Block) continue;
                mean += sum[j];
                weight += area[j];
            }
            tone[k] = weight > 0 ? new Color(mean.X / weight, mean.Y / weight, mean.Z / weight) : ChunkMesher.ColorOf(blocks[k].Block);
        }
        // A floor is its boards, whatever the underside of the model looks like: it is seen once the roof is off.
        for (int k = 0; k < n; k++)
            if (blocks[k].Block == BlockType.Floor) tone[k] = ChunkMesher.ColorOf(BlockType.Floor);

        // What closes the model where it breaks: between the cells of two blocks' shares, and between a block and the
        // room, the part of the plane that is inside the model on both sides.
        int OwnerOfCell(int x, int y, int z)
        {
            int k = shape.BlockAt(x, y, z);
            if (k >= 0) return k;
            return open(x, y, z) ? Nearest(new Vector3I(x, y, z)) : Room;
        }
        var faces = new List<(int Block, Face Face)>();
        var rects = new List<byte>();
        int roomOpen = 0;
        for (int y = 0; y < shape.Height + ReachUp; y++)
        for (int z = -Reach; z < shape.SizeZ + Reach; z++)
        for (int x = -Reach; x < shape.SizeX + Reach; x++)
        {
            int a = OwnerOfCell(x, y, z);
            if (a < 0) continue;
            var t = blocks[a];
            for (int f = 0; f < 6; f++)
            {
                var w = FaceWay[f];
                int ox = x + w.X, oy = y + w.Y, oz = z + w.Z;
                if (oy < 0 || oy >= shape.Height + ReachUp || ox < -Reach || ox >= shape.SizeX + Reach || oz < -Reach || oz >= shape.SizeZ + Reach) continue;
                int b = OwnerOfCell(ox, oy, oz);
                if (b == a) continue;
                // The room is closed off by the building's own blocks only, and only where it is shut in: what the
                // air goes through is seen into while the building is whole, and there is nothing to close.
                if (b == Room && shape.BlockAt(x, y, z) < 0) continue;
                // The top of a floor, under its room: closed where the model has a floor of its own there too.
                bool floor = b == Room && f == 2 && t.Block == BlockType.Floor;
                int mask = inside.Across(x, y, z, f, floor: floor);
                if (b == Room && !AsSculpted)
                {
                    int shut = inside.Across(x, y, z, f, shutIn: true, floor: floor);
                    roomOpen += System.Numerics.BitOperations.PopCount((uint)(mask & ~shut));
                    mask = shut;
                }
                if (mask == 0) continue;
                int first = rects.Count / 4;
                int count = Rectangles(mask, rects);
                faces.Add((a, new Face((sbyte)(x - t.X), (sbyte)(y - t.Y), (sbyte)(z - t.Z), (byte)f, b, first, count)));
            }
        }
        var faceStart = new int[n + 1];
        foreach (var (block, _) in faces) faceStart[block + 1]++;
        for (int k = 0; k < n; k++) faceStart[k + 1] += faceStart[k];
        var faceNext = (int[])faceStart.Clone();
        var outFaces = new Face[faces.Count];
        foreach (var (block, face) in faces) outFaces[faceNext[block]++] = face;

        System.Threading.Interlocked.Add(ref _skinShutIn, shutIn);
        System.Threading.Interlocked.Add(ref _roomOpen, roomOpen);
        var parts = new Parts(shape, outCorners, outNormals, outColours, outMarks, start, tone, outFaces, faceStart, rects.ToArray());
        System.Threading.Interlocked.Add(ref _skinOneSided, parts.OneSided);
        return parts;
    }

    /// <summary>The part of <paramref name="p"/> on each side of the plane <paramref name="axis"/> = <paramref name="plane"/>, in the same order round.</summary>
    private static void Split(List<Vector3> p, int axis, float plane, List<Vector3> low, List<Vector3> high)
    {
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % p.Count];
            float da = a[axis] - plane, db = b[axis] - plane;
            if (da <= 0) low.Add(a);
            if (da >= 0) high.Add(a);
            if ((da < 0 && db > 0) || (da > 0 && db < 0))
            {
                var x = a.Lerp(b, da / (da - db));
                x[axis] = plane;
                low.Add(x);
                high.Add(x);
            }
        }
    }

    /// <summary>
    /// The set bits of <paramref name="mask"/> (bit v * <see cref="Fine"/> + u) as rectangles, four bytes each
    /// (u0, v0, u1, v1) added to <paramref name="into"/>: as few as going along the rows and taking the widest, then
    /// the tallest, gives. How many.
    /// </summary>
    private static int Rectangles(int mask, List<byte> into)
    {
        int count = 0;
        for (int v = 0; v < Fine; v++)
        for (int u = 0; u < Fine; u++)
        {
            if ((mask & (1 << (v * Fine + u))) == 0) continue;
            int w = 1;
            while (u + w < Fine && (mask & (1 << (v * Fine + u + w))) != 0) w++;
            int row = ((1 << w) - 1) << u, h = 1;
            while (v + h < Fine && ((mask >> ((v + h) * Fine)) & row) == row) h++;
            for (int k = 0; k < h; k++) mask &= ~(row << ((v + k) * Fine));
            into.Add((byte)u); into.Add((byte)v); into.Add((byte)(u + w)); into.Add((byte)(v + h));
            count++;
        }
        return count;
    }

    /// <summary>
    /// Which cells round <paramref name="shape"/>'s blocks are open to the air round the whole building: reached
    /// from outside it without going through a block of it or under its base. The rest that are not blocks are the
    /// room inside. Asked of cells up to <see cref="Reach"/> beside the building and <see cref="ReachUp"/> over it.
    /// </summary>
    private static Func<int, int, int, bool> OpenCells(BuildingDef shape)
    {
        int pad = Reach + 1, w = shape.SizeX + 2 * pad, d = shape.SizeZ + 2 * pad, h = shape.Height + ReachUp + 1;
        var outside = new bool[w * d * h];
        int At(int x, int y, int z) => (y * d + z + pad) * w + x + pad;
        bool In(int x, int y, int z) => x >= -pad && x < shape.SizeX + pad && z >= -pad && z < shape.SizeZ + pad && y >= 0 && y < h;
        var queue = new Queue<Vector3I>();
        void Visit(int x, int y, int z)
        {
            if (!In(x, y, z) || outside[At(x, y, z)] || shape.BlockAt(x, y, z) >= 0) return;
            outside[At(x, y, z)] = true;
            queue.Enqueue(new Vector3I(x, y, z));
        }
        for (int y = 0; y < h; y++)
        for (int z = -pad; z < shape.SizeZ + pad; z++)
        for (int x = -pad; x < shape.SizeX + pad; x++)
            if (x == -pad || z == -pad || x == shape.SizeX + pad - 1 || z == shape.SizeZ + pad - 1 || y == h - 1) Visit(x, y, z);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var f in FaceWay) Visit(c.X + f.X, c.Y + f.Y, c.Z + f.Z);
        }
        return (x, y, z) => !In(x, y, z) || outside[At(x, y, z)];
    }

    /// <summary>
    /// Where the inside of a model is, in fine voxels (<see cref="Fine"/> to a block): a voxel the skin does not
    /// pass through, with skin somewhere before it and somewhere after it along x, the same along z, and somewhere
    /// over it. (Under it is the ground.) So the room of a house is inside and so are its walls, the air over its
    /// roof and under its eaves is not, and a gap in the skin costs only the voxels in line with it.
    ///
    /// Skin deep in the model counts as inside too where a floor is closed (see <see cref="Across"/>): a model
    /// sculpted with a floor of its own under the room has its skin right where the floor block's top is, and that
    /// skin is not drawn once the model is cut up (see <see cref="ShutIn"/>).
    /// </summary>
    private sealed class Inside
    {
        private readonly bool[] _in;
        private readonly int _nx, _ny, _nz, _pad;

        public Inside(Model m, BuildingDef shape)
        {
            _pad = Reach + 1;
            _nx = (shape.SizeX + 2 * _pad) * Fine;
            _ny = (shape.Height + ReachUp + 1) * Fine;
            _nz = (shape.SizeZ + 2 * _pad) * Fine;
            var skin = new bool[_nx * _ny * _nz];
            var c = m.Corners;
            for (int i = 0; i + 2 < c.Length; i += 3)
            {
                var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
                float longest = Mathf.Sqrt(Math.Max((b - a).LengthSquared(), Math.Max((d - a).LengthSquared(), (d - b).LengthSquared())));
                // Points across it no further apart than half a fine voxel.
                int steps = Math.Clamp(Mathf.CeilToInt(longest * Fine * 2), 1, 400);
                for (int u = 0; u <= steps; u++)
                for (int v = 0; u + v <= steps; v++)
                {
                    var p = a + (b - a) * ((float)u / steps) + (d - a) * ((float)v / steps);
                    int x = Mathf.FloorToInt((p.X + _pad) * Fine), y = Mathf.FloorToInt(p.Y * Fine), z = Mathf.FloorToInt((p.Z + _pad) * Fine);
                    if (x >= 0 && y >= 0 && z >= 0 && x < _nx && y < _ny && z < _nz) skin[(y * _nz + z) * _nx + x] = true;
                }
            }
            _in = new bool[skin.Length];
            Array.Fill(_in, true);
            // Along x, from each end: not inside until skin has been passed.
            for (int y = 0; y < _ny; y++)
            for (int z = 0; z < _nz; z++)
            {
                int row = (y * _nz + z) * _nx;
                for (int x = 0; x < _nx && !skin[row + x]; x++) _in[row + x] = false;
                for (int x = _nx - 1; x >= 0 && !skin[row + x]; x--) _in[row + x] = false;
            }
            for (int y = 0; y < _ny; y++)
            for (int x = 0; x < _nx; x++)
            {
                for (int z = 0; z < _nz && !skin[(y * _nz + z) * _nx + x]; z++) _in[(y * _nz + z) * _nx + x] = false;
                for (int z = _nz - 1; z >= 0 && !skin[(y * _nz + z) * _nx + x]; z--) _in[(y * _nz + z) * _nx + x] = false;
            }
            for (int z = 0; z < _nz; z++)
            for (int x = 0; x < _nx; x++)
                for (int y = _ny - 1; y >= 0 && !skin[(y * _nz + z) * _nx + x]; y--) _in[(y * _nz + z) * _nx + x] = false;
            for (int i = 0; i < skin.Length; i++)
                if (skin[i]) _in[i] = false;

            // The open air: every voxel reached from the sides and the top of the grid without passing through skin.
            // (Not from under it: a model with no underside stands on the ground.)
            _skin = skin;
            _open = new bool[skin.Length];
            var queue = new Queue<int>();
            void Flood(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= _nx || y >= _ny || z >= _nz) return;
                int i = (y * _nz + z) * _nx + x;
                if (skin[i] || _open[i]) return;
                _open[i] = true;
                queue.Enqueue(i);
            }
            for (int y = 0; y < _ny; y++)
            for (int z = 0; z < _nz; z++)
            for (int x = 0; x < _nx; x++)
                if (x == 0 || z == 0 || x == _nx - 1 || z == _nz - 1 || y == _ny - 1) Flood(x, y, z);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                int x = i % _nx, z = i / _nx % _nz, y = i / _nx / _nz;
                Flood(x + 1, y, z); Flood(x - 1, y, z); Flood(x, y + 1, z); Flood(x, y - 1, z); Flood(x, y, z + 1); Flood(x, y, z - 1);
            }

            // Skin deep in the model: the open air touches neither it nor any skin next to it. (The model's own
            // face is the skin the air touches; the skin next to that is too near it to be drawn over.)
            int level = _nx * _nz;
            var face = new bool[skin.Length];
            for (int y = 0; y < _ny; y++)
            for (int z = 0; z < _nz; z++)
            for (int x = 0; x < _nx; x++)
            {
                int i = (y * _nz + z) * _nx + x;
                if (!skin[i]) continue;
                face[i] = x == 0 || z == 0 || x == _nx - 1 || z == _nz - 1 || y == _ny - 1
                    || _open[i - 1] || _open[i + 1] || _open[i - _nx] || _open[i + _nx] || _open[i + level] || (y > 0 && _open[i - level]);
            }
            _deep = new bool[skin.Length];
            for (int i = 0; i < skin.Length; i++)
            {
                if (!skin[i] || face[i]) continue;
                // Not on the face, so not at the sides or the top of the grid: the voxels next to it are in it.
                _deep[i] = !face[i - 1] && !face[i + 1] && !face[i - _nx] && !face[i + _nx] && !face[i + level] && (i < level || !face[i - level]);
            }
        }

        private readonly bool[] _skin, _open, _deep;

        /// <summary>Whether the fine voxel (x, y, z), counted from the building's corner, is inside the model.</summary>
        private bool At(int x, int y, int z)
        {
            x += _pad * Fine;
            z += _pad * Fine;
            return x >= 0 && y >= 0 && z >= 0 && x < _nx && y < _ny && z < _nz && _in[(y * _nz + z) * _nx + x];
        }

        /// <summary>Whether the fine voxel (x, y, z), counted from the building's corner, is skin deep in the model: the open air touches neither it nor the skin next to it.</summary>
        private bool Deep(int x, int y, int z)
        {
            x += _pad * Fine;
            z += _pad * Fine;
            return x >= 0 && y >= 0 && z >= 0 && x < _nx && y < _ny && z < _nz && _deep[(y * _nz + z) * _nx + x];
        }

        /// <summary>
        /// What is at the point <paramref name="p"/> (blocks from the building's corner): 1 the open air round the
        /// model (reached from outside it without passing through skin), 0 skin, -1 air that is shut in.
        /// </summary>
        private int AirAt(Vector3 p)
        {
            int x = Mathf.FloorToInt((p.X + _pad) * Fine), y = Mathf.FloorToInt(p.Y * Fine), z = Mathf.FloorToInt((p.Z + _pad) * Fine);
            if (y < 0) return -1;
            if (x < 0 || z < 0 || x >= _nx || y >= _ny || z >= _nz) return 1;
            int i = (y * _nz + z) * _nx + x;
            return _open[i] ? 1 : _skin[i] ? 0 : -1;
        }

        /// <summary>
        /// Whether a point <paramref name="p"/> of the skin, which faces <paramref name="normal"/> there, is shut in:
        /// on neither side of it is the open air. Nobody sees skin that is so all over while the building is whole
        /// (the lid of a storey under the next, a wall behind a tower built against it). Each side is looked at a
        /// fine voxel off the skin and again most of another further, so that a second skin right behind the first
        /// does not hide what lies past it; a side where both are skin says nothing, and the point counts as seen.
        /// A gap in the skin lets the air in and keeps everything behind it.
        /// </summary>
        public bool ShutIn(Vector3 p, Vector3 normal)
        {
            Vector3 near = normal * (1f / Fine), far = normal * (1.75f / Fine);
            int a = AirAt(p + near), b = AirAt(p + far), c = AirAt(p - near), d = AirAt(p - far);
            return a <= 0 && b <= 0 && (a < 0 || b < 0) && c <= 0 && d <= 0 && (c < 0 || d < 0);
        }

        /// <summary>
        /// Whether the open air reaches the back of a point <paramref name="p"/> of the skin, which faces
        /// <paramref name="normal"/> there, in the whole model: a fine voxel behind it, or, where that is skin still
        /// (a second skin right behind the first), most of another further.
        /// </summary>
        public bool BackOpen(Vector3 p, Vector3 normal)
        {
            int near = AirAt(p - normal * (1f / Fine));
            return near > 0 || (near == 0 && AirAt(p - normal * (1.75f / Fine)) > 0);
        }

        /// <summary>Whether the fine voxel (x, y, z), counted from the building's corner, is open air (see <see cref="AirAt"/>); asked of voxels inside the grid.</summary>
        private bool Open(int x, int y, int z) => _open[(y * _nz + z + _pad * Fine) * _nx + x + _pad * Fine];

        /// <summary>
        /// Of face <paramref name="f"/> of the cell (x, y, z), the fine squares (bit v * <see cref="Fine"/> + u, from
        /// the face's first corner toward its second (u) and its fourth (v)) with the inside of the model on both
        /// sides; with <paramref name="shutIn"/>, only those where what is across the face is shut in (the open air
        /// round the model does not reach it). With <paramref name="floor"/> (the top of a floor block, under its
        /// room), skin deep in the model is inside as well: a floor the model was sculpted with.
        /// </summary>
        public int Across(int x, int y, int z, int f, bool shutIn = false, bool floor = false)
        {
            var q = FaceCorners[f];
            Vector3 o = new Vector3(x, y, z) + q[0], du = (q[1] - q[0]) / Fine, dv = (q[3] - q[0]) / Fine;
            var way = (Vector3)FaceWay[f] * 0.5f;
            int mask = 0;
            for (int v = 0; v < Fine; v++)
            for (int u = 0; u < Fine; u++)
            {
                // The middle of the square, in fine voxels, and half a voxel to either side of the face.
                var p = (o + du * (u + 0.5f) + dv * (v + 0.5f)) * Fine;
                var near = p - way;
                var far = p + way;
                int nx = Mathf.FloorToInt(near.X), ny = Mathf.FloorToInt(near.Y), nz = Mathf.FloorToInt(near.Z);
                int fx = Mathf.FloorToInt(far.X), fy = Mathf.FloorToInt(far.Y), fz = Mathf.FloorToInt(far.Z);
                bool within = floor ? (At(nx, ny, nz) || Deep(nx, ny, nz)) && (At(fx, fy, fz) || Deep(fx, fy, fz)) : At(nx, ny, nz) && At(fx, fy, fz);
                if (within && !(shutIn && Open(fx, fy, fz)))
                    mask |= 1 << (v * Fine + u);
            }
            return mask;
        }
    }
}
