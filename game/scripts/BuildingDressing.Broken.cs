using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Buildings drawn as their sculpted model (see <see cref="BuildingModels"/>) once they are no longer whole: one with
/// blocks knocked out of it, and what is left standing of one that has fallen while the rest of it comes down (a
/// <see cref="Wreck"/>). Both are the model cut up by the building's blocks (see <see cref="BuildingModels.Parts"/>),
/// drawn without the share of the blocks that have gone: the hole is where the block was, its edges are the
/// broken ends of what is round it, and through it the inside of the walls and the underside of the roof show.
///
/// It is drawn a box of blocks at a time, from both sides (see <see cref="TerrainMaterials.Broken"/>). A box with
/// nothing gone from it or from round it is the same for every building of that model and owner: its mesh is made
/// once and shared (<see cref="WholeBox"/>), a box a frame from when a building is first hurt (<see cref="WarmBoxes"/>),
/// so that the frame its first block goes makes only the boxes at the break. A box at a break has a mesh of its own
/// (<see cref="OwnBox"/>) that holds everything the box can ever show, what does not show now drawn as nothing (see
/// <see cref="BuildingModels.Parts.BoxLayout"/>); when a block comes or goes, only the corners of the blocks at it
/// are sent to the mesh again (<see cref="Send"/>). So a building coming down a block at a time, or twenty of them
/// at once, makes each of its boxes once. A building that was drawn broken hands what it was drawn as to its wreck.
/// What is left of a wreck when the last of it is let go stays a few frames more, until the chunk under it has
/// drawn the rubble.
/// </summary>
public partial class BuildingDressing
{
    private sealed class Broken
    {
        public required BuildingModels.Parts Parts;
        public required Node3D Holder;
        public required Color Team;
        /// <summary>For each block of the building, whether it is drawn.</summary>
        public required bool[] Standing;
        public readonly Dictionary<int, MeshInstance3D> Boxes = new();
        /// <summary>The boxes with a mesh of their own to send to (see <see cref="OwnBox"/>).</summary>
        public readonly Dictionary<int, (ArrayMesh Mesh, Rid Rid)> Own = new();
        public readonly Dictionary<int, int> BoxTriangles = new();
        public int Triangles;
    }

    private readonly HashSet<int> _dirtyBoxes = new(), _touched = new();
    private readonly LowPolyMesher.Triangles _boxTriangles = new(), _noTriangles = new();
    private bool[] _allStand = Array.Empty<bool>();
    private readonly Queue<(BuildingModels.Parts Parts, Color Team, int Box)> _toWarm = new();
    private readonly List<(BuildingModels.Parts, uint)> _stale = new();

    /// <summary>Bytes a corner takes in a mesh's vertex buffer.</summary>
    private const int CornerBytes = 12;

    /// <summary>
    /// A box at a break gets a mesh of its own while at least one in this many of its blocks stand; with fewer, what
    /// is left of it is made as it is each time (see <see cref="Refresh"/>).
    /// </summary>
    private const int OwnShare = 2;

    // Whether a mesh's corners can be sent again a stretch at a time (see CanSend): not known until the first is made.
    private static bool? _sends;
    private readonly List<WreckBlock> _wreckCells = new();
    private bool[] _pending = Array.Empty<bool>();
    private readonly List<(Node3D Node, int Frames, float Left)> _lingering = new();

    /// <summary>Frames, and seconds, what is left of a wreck is still drawn after the last of it is let go (the rubble's chunk is drawn in that time).</summary>
    private const int LingerFrames = 3;
    private const float Lingers = 0.1f;

    /// <summary>
    /// Buildings and wrecks drawn as a model with blocks gone, the boxes of them made so far, the boxes drawn with a
    /// mesh already made for another (see <see cref="WholeBox"/>), and the times a block's corners were sent again to
    /// a mesh already made (see <see cref="Send"/>), for <c>print</c>.
    /// </summary>
    public static int BrokenCount { get; private set; }
    public static int BoxesMade { get; private set; }
    public static int BoxesShared { get; private set; }
    public static int BoxUpdates { get; private set; }

    /// <summary>
    /// The whole boxes of a model in an owner's colour (see <see cref="WholeBox"/>), each with its triangles: kept
    /// while a building or a wreck is drawn with them or a hurt one waits to be, and <see cref="WholeKept"/> seconds
    /// more.
    /// </summary>
    private sealed class WholeSet
    {
        public readonly Dictionary<int, (ArrayMesh? Mesh, int Triangles)> Boxes = new();
        public int Users;
        public bool Warmed;
        public float Idle;
        /// <summary>Let go of: no longer the set of its model and colour.</summary>
        public bool Gone;
    }

    private readonly Dictionary<(BuildingModels.Parts Parts, uint Team), WholeSet> _whole = new();

    /// <summary>Seconds the whole boxes of a model are kept after the last building drawn with them has gone.</summary>
    private const float WholeKept = 60f;

    private WholeSet Wholes(BuildingModels.Parts parts, Color team)
    {
        var key = (parts, team.ToRgba32());
        if (!_whole.TryGetValue(key, out var set)) _whole[key] = set = new WholeSet();
        return set;
    }

    /// <summary>
    /// The mesh of box <paramref name="box"/> of a model in the colour <paramref name="team"/> with all of it
    /// standing and all that is round it (see <see cref="BuildingModels.Parts.Whole"/>): made the first time any
    /// building of that model and owner wants it, and the same one after.
    /// </summary>
    private (ArrayMesh? Mesh, int Triangles) WholeBox(BuildingModels.Parts parts, Color team, int box, bool wanted = true)
    {
        var set = Wholes(parts, team);
        if (set.Boxes.TryGetValue(box, out var made))
        {
            if (wanted) BoxesShared++;
            return made;
        }
        if (_allStand.Length < parts.Blocks)
        {
            _allStand = new bool[parts.Blocks];
            Array.Fill(_allStand, true);
        }
        _boxTriangles.Clear();
        int tris = parts.Add(_boxTriangles, team, _allStand, parts.Boxes[box]);
        made = (tris > 0 ? LowPolyPieces.ToMesh(_boxTriangles, _noTriangles, _brokenMaterial) : null, tris);
        BoxesMade++;
        return set.Boxes[box] = made;
    }

    /// <summary>
    /// <paramref name="b"/>, drawn whole as its model, has been hurt: the boxes it will be drawn in once a block of
    /// it goes are made ahead, one a frame (see <see cref="StepWarming"/>), unless they are made already.
    /// </summary>
    private void WarmBoxes(Building b, Dressed d)
    {
        if (d.Warm is { Gone: false } known)
        {
            known.Idle = 0f;
            return;
        }
        if (BuildingModels.PartsOf(_sim, b) is not { } parts) return;
        var team = TeamOf(b.Owner);
        var set = d.Warm = Wholes(parts, team);
        set.Idle = 0f;
        if (set.Warmed) return;
        set.Warmed = true;
        foreach (int box in parts.Boxes.Keys) _toWarm.Enqueue((parts, team, box));
    }

    /// <summary>
    /// Makes the next box that waits to be made ahead, if any does, and lets go of the whole boxes nothing has been
    /// drawn with for a while.
    /// </summary>
    private void StepWarming(float delta)
    {
        while (_toWarm.TryDequeue(out var next))
        {
            // Its set gone since (nothing wanted it for a long time): not made for nobody.
            if (!_whole.TryGetValue((next.Parts, next.Team.ToRgba32()), out var set) || set.Boxes.ContainsKey(next.Box)) continue;
            WholeBox(next.Parts, next.Team, next.Box, wanted: false);
            break;
        }
        foreach (var (key, set) in _whole)
        {
            set.Idle = set.Users > 0 ? 0f : set.Idle + delta;
            if (set.Idle > WholeKept) _stale.Add(key);
        }
        foreach (var key in _stale)
        {
            var set = _whole[key];
            set.Gone = true;
            foreach (var (mesh, _) in set.Boxes.Values) mesh?.Dispose();
            _whole.Remove(key);
        }
        _stale.Clear();
    }

    private static Color TeamOf(int owner) => owner >= 0 ? UnitRenderer.TeamColors[owner & 7] : new Color(0.55f, 0.5f, 0.45f);

    private Broken NewBroken(BuildingModels.Parts parts, int x, int y, int z, Color team)
    {
        var holder = new Node3D { Position = new Vector3(x, y, z) * ChunkMesher.BlockSize };
        AddChild(holder);
        Wholes(parts, team).Users++;
        return new Broken { Parts = parts, Holder = holder, Team = team, Standing = new bool[parts.Blocks] };
    }

    /// <summary>
    /// A mesh of box <paramref name="box"/> of <paramref name="br"/> of its own, and the triangles it shows: all the
    /// box can ever show (see <see cref="BuildingModels.Parts.AddBox"/>), the corners of what does not show now all
    /// at the building's corner. Null if nothing of it shows.
    /// </summary>
    private (ArrayMesh? Mesh, int Triangles) OwnBox(Broken br, int box)
    {
        _boxTriangles.Clear();
        var layout = br.Parts.AddBox(_boxTriangles, br.Team, box);
        int tris = layout.Shown(br.Standing);
        if (tris == 0) return (null, 0);
        var corners = CollectionsMarshal.AsSpan(_boxTriangles.Vertices);
        foreach (var run in layout.Runs)
            if (!run.Shown(br.Standing)) corners.Slice(run.First, run.Count).Clear();
        var mesh = LowPolyPieces.ToMesh(_boxTriangles, _noTriangles, _brokenMaterial)!;
        // What it can come to show, not only what it shows now.
        mesh.CustomAabb = layout.Bounds;
        _sends ??= CanSend(mesh, corners);
        BoxesMade++;
        return (mesh, tris);
    }

    /// <summary>
    /// Whether the corners of a mesh made as <see cref="OwnBox"/> makes them can be sent again a stretch at a time:
    /// that takes them lying at the head of its vertex buffer, twelve bytes each, in their order, which is how this
    /// engine keeps them. Checked once, against what the engine holds of the first such mesh; where it is not so, a
    /// box is made again whenever it changes.
    /// </summary>
    private static bool CanSend(ArrayMesh mesh, ReadOnlySpan<Vector3> corners)
    {
        if (Unsafe.SizeOf<Vector3>() != CornerBytes) return false;
        var format = (RenderingServer.ArrayFormat)(long)mesh.SurfaceGetFormat(0);
        if (RenderingServer.MeshSurfaceGetFormatVertexStride(format, corners.Length) != CornerBytes) return false;
        if (!RenderingServer.MeshGetSurface(mesh.GetRid(), 0).TryGetValue("vertex_data", out var data)) return false;
        var held = data.AsByteArray();
        var mine = MemoryMarshal.AsBytes(corners);
        return held.Length >= mine.Length && held.AsSpan(0, mine.Length).SequenceEqual(mine);
    }

    /// <summary>
    /// Sends the corners of block <paramref name="k"/> of <paramref name="br"/> to the mesh of its box again, as
    /// they are now: those of what shows where they belong, the rest at the building's corner. False if the block
    /// is not as the box was laid out (the box is then made again).
    /// </summary>
    private bool Send(Broken br, Rid mesh, BuildingModels.Parts.BoxLayout layout, int k)
    {
        var (firstRun, runs, first, count) = layout.Blocks[br.Parts.InBox(k)];
        if (count == 0) return true;
        _boxTriangles.Clear();
        br.Parts.AddBlock(_boxTriangles, br.Team, k);
        if (_boxTriangles.Count != count) return false;
        var corners = CollectionsMarshal.AsSpan(_boxTriangles.Vertices);
        for (int r = firstRun; r < firstRun + runs; r++)
        {
            var run = layout.Runs[r];
            if (!run.Shown(br.Standing)) corners.Slice(run.First - first, run.Count).Clear();
        }
        RenderingServer.MeshSurfaceUpdateVertexRegion(mesh, 0, first * CornerBytes, MemoryMarshal.AsBytes(corners));
        BoxUpdates++;
        return true;
    }

    /// <summary>
    /// Draws <paramref name="br"/> with the blocks <paramref name="stands"/> says: the blocks that came or went, and
    /// the ones whose share of the model meets theirs, are drawn as they are now.
    /// </summary>
    private void Refresh(Broken br, Func<int, bool> stands)
    {
        var parts = br.Parts;
        _touched.Clear();
        for (int k = 0; k < br.Standing.Length; k++)
        {
            bool now = stands(k);
            if (now == br.Standing[k]) continue;
            br.Standing[k] = now;
            _touched.Add(k);
            foreach (int next in parts.Meets(k)) _touched.Add(next);
        }
        if (_touched.Count == 0) return;
        _dirtyBoxes.Clear();
        foreach (int k in _touched) _dirtyBoxes.Add(parts.BoxOf(k));
        foreach (int box in _dirtyBoxes)
        {
            var which = parts.Boxes[box];
            bool had = br.Own.TryGetValue(box, out var own);
            ArrayMesh? mesh = null, made = null;
            int tris = 0, standing = 0;
            foreach (int k in which)
                if (br.Standing[k]) standing++;
            if (standing == 0) { }
            else if (parts.Whole(br.Standing, which)) (mesh, tris) = WholeBox(parts, br.Team, box);
            else if (had && _sends == true && parts.LayoutOf(box) is { } layout && Resend(br, own.Rid, layout, which))
            {
                // Made already: only the blocks drawn differently now were sent to it again.
                tris = layout.Shown(br.Standing);
                mesh = tris > 0 ? own.Mesh : null;
            }
            else if (had || standing * OwnShare >= which.Length)
            {
                (made, tris) = OwnBox(br, box);
                mesh = made;
            }
            else
            {
                // Most of it gone at a stroke (blown apart): what is left is little, and soon gone too.
                _boxTriangles.Clear();
                tris = parts.Add(_boxTriangles, br.Team, br.Standing, which);
                if (tris > 0) mesh = LowPolyPieces.ToMesh(_boxTriangles, _noTriangles, _brokenMaterial);
                BoxesMade++;
            }
            br.Triangles += tris - br.BoxTriangles.GetValueOrDefault(box);
            br.BoxTriangles[box] = tris;
            bool kept = had && mesh != null && ReferenceEquals(mesh, own.Mesh);
            if (br.Boxes.TryGetValue(box, out var node))
            {
                if (mesh == null)
                {
                    node.QueueFree();
                    br.Boxes.Remove(box);
                }
                else if (!kept) node.Mesh = mesh;
            }
            else if (mesh != null)
            {
                node = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
                br.Holder.AddChild(node);
                br.Boxes[box] = node;
            }
            if (kept) continue;
            // Its own mesh, if it had one, is no longer drawn; a new one of its own is kept to be sent to.
            br.Own.Remove(box);
            if (had) own.Mesh.Dispose();
            if (made != null) br.Own[box] = (made, made.GetRid());
        }
    }

    /// <summary>Sends each block of <paramref name="which"/> that is drawn differently now to its box's mesh (see <see cref="Send"/>); false if one could not be.</summary>
    private bool Resend(Broken br, Rid mesh, BuildingModels.Parts.BoxLayout layout, int[] which)
    {
        foreach (int k in which)
            if (_touched.Contains(k) && !Send(br, mesh, layout, k)) return false;
        return true;
    }

    /// <summary>
    /// <paramref name="b"/>, drawn as its model and no longer whole, as <paramref name="d"/>: the model without the
    /// blocks it has lost. False if its model cannot be cut up (it is then drawn whole).
    /// </summary>
    private bool Cut(Building b, Dressed d)
    {
        if (BuildingModels.PartsOf(_sim, b) is not { } parts) return false;
        var team = TeamOf(b.Owner);
        var at = new Vector3(b.X, b.Y, b.Z) * ChunkMesher.BlockSize;
        if (d.Cut is { } old && (!ReferenceEquals(old.Parts, parts) || old.Team != team || !old.Holder.Position.IsEqualApprox(at)))
            Drop(d);
        d.Mesh?.QueueFree();
        d.Mesh = null;
        d.Cut ??= NewBroken(parts, b.X, b.Y, b.Z, team);
        Refresh(d.Cut, k => k < b.Placed && !b.IsGone(k));
        d.Triangles = d.Cut.Triangles;
        return true;
    }

    /// <summary>What still stands of each building that has fallen and was drawn as its model, where it has been seen.</summary>
    private void DrawWrecks(ref int count, ref int tris, ref int modelled, ref int broken)
    {
        foreach (var w in _sim.Physics.Wrecks)
        {
            var src = w.Source;
            if (!_fog.HasSeen(src.X + src.Def.SizeX / 2, src.Z + src.Def.SizeZ / 2)) continue;
            if (BuildingModels.PartsOf(_sim, src) is not { } parts) continue;
            int id = -w.Id; // apart from the buildings' own ids
            _seen.Add(id);
            if (!_dressed.TryGetValue(id, out var d)) _dressed[id] = d = new Dressed { Key = long.MinValue };
            // What the building was drawn as when it fell, if it was broken already, is what its wreck starts as.
            if (d.Cut == null && !_seen.Contains(src.Building) && _dressed.TryGetValue(src.Building, out var was)
                && was.Cut is { } had && ReferenceEquals(had.Parts, parts) && had.Team == TeamOf(src.Owner))
            {
                d.Cut = had;
                was.Cut = null;
            }
            // Once a tick: what its moves took, and whatever else has happened to its blocks since.
            long key = _sim.Tick;
            if (d.Key != key || d.Cut == null)
            {
                d.Key = key;
                d.Cut ??= NewBroken(parts, src.X, src.Y, src.Z, TeamOf(src.Owner));
                if (_pending.Length < parts.Blocks) _pending = new bool[parts.Blocks];
                Array.Clear(_pending, 0, parts.Blocks);
                _wreckCells.Clear();
                w.Standing(_wreckCells);
                foreach (var c in _wreckCells)
                {
                    int k = parts.At(c.X - src.X, c.Y - src.Y, c.Z - src.Z);
                    if (k >= 0 && _sim.World.Get(c.X, c.Y, c.Z) == c.Block) _pending[k] = true;
                }
                Refresh(d.Cut, k => _pending[k]);
                d.Triangles = d.Cut.Triangles;
            }
            count++;
            tris += d.Triangles;
            modelled++;
            broken++;
        }
    }

    /// <summary>Frees what <paramref name="d"/> is drawn as; what is left of a wreck stays a few frames (see <see cref="LingerFrames"/>).</summary>
    private void Drop(Dressed d, bool linger = false)
    {
        d.Mesh?.QueueFree();
        d.Mesh = null;
        if (d.Cut is { } cut)
        {
            if (linger) _lingering.Add((cut.Holder, LingerFrames, Lingers));
            else cut.Holder.QueueFree();
            // Its nodes hold the meshes as long as they are drawn.
            foreach (var own in cut.Own.Values) own.Mesh.Dispose();
            cut.Own.Clear();
            Wholes(cut.Parts, cut.Team).Users--;
            d.Cut = null;
        }
    }

    private void StepLingering(float delta)
    {
        for (int k = _lingering.Count - 1; k >= 0; k--)
        {
            var (node, frames, left) = _lingering[k];
            if (frames > 0 || left > 0)
            {
                _lingering[k] = (node, frames - 1, left - delta);
                continue;
            }
            node.QueueFree();
            _lingering.RemoveAt(k);
        }
    }
}
