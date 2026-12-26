using System;
using System.Collections.Generic;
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
/// The mesh is made a box of blocks at a time, so a block lost draws again only the boxes round it, and drawn from
/// both sides (see <see cref="TerrainMaterials.Broken"/>). What is left of a wreck when the last of it is let go
/// stays a few frames more, until the chunk under it has drawn the rubble.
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
        public readonly Dictionary<int, int> BoxTriangles = new();
        public int Triangles;
    }

    private readonly HashSet<int> _dirtyBoxes = new();
    private readonly LowPolyMesher.Triangles _boxTriangles = new(), _noTriangles = new();
    private readonly List<WreckBlock> _wreckCells = new();
    private bool[] _pending = Array.Empty<bool>();
    private readonly List<(Node3D Node, int Frames, float Left)> _lingering = new();

    /// <summary>Frames, and seconds, what is left of a wreck is still drawn after the last of it is let go (the rubble's chunk is drawn in that time).</summary>
    private const int LingerFrames = 3;
    private const float Lingers = 0.1f;

    /// <summary>Buildings and wrecks drawn as a model with blocks gone, and boxes of them made again so far, for <c>print</c>.</summary>
    public static int BrokenCount { get; private set; }
    public static int BoxesMade { get; private set; }

    private static Color TeamOf(int owner) => owner >= 0 ? UnitRenderer.TeamColors[owner & 7] : new Color(0.55f, 0.5f, 0.45f);

    private Broken NewBroken(BuildingModels.Parts parts, int x, int y, int z, Color team)
    {
        var holder = new Node3D { Position = new Vector3(x, y, z) * ChunkMesher.BlockSize };
        AddChild(holder);
        return new Broken { Parts = parts, Holder = holder, Team = team, Standing = new bool[parts.Blocks] };
    }

    /// <summary>
    /// Draws <paramref name="br"/> with the blocks <paramref name="stands"/> says: the boxes of those that came or
    /// went, and of the blocks next to them (their faces changed), are made again.
    /// </summary>
    private void Refresh(Broken br, Func<int, bool> stands)
    {
        var parts = br.Parts;
        _dirtyBoxes.Clear();
        for (int k = 0; k < br.Standing.Length; k++)
        {
            bool now = stands(k);
            if (now == br.Standing[k]) continue;
            br.Standing[k] = now;
            _dirtyBoxes.Add(parts.BoxOf(k));
            parts.BoxesTouching(k, _dirtyBoxes);
        }
        foreach (int box in _dirtyBoxes)
        {
            _boxTriangles.Clear();
            int tris = parts.Add(_boxTriangles, br.Team, br.Standing, parts.Boxes[box]);
            br.Triangles += tris - br.BoxTriangles.GetValueOrDefault(box);
            br.BoxTriangles[box] = tris;
            var mesh = tris > 0 ? LowPolyPieces.ToMesh(_boxTriangles, _noTriangles, _brokenMaterial) : null;
            if (br.Boxes.TryGetValue(box, out var node))
            {
                if (mesh != null) node.Mesh = mesh;
                else
                {
                    node.QueueFree();
                    br.Boxes.Remove(box);
                }
            }
            else if (mesh != null)
            {
                node = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
                br.Holder.AddChild(node);
                br.Boxes[box] = node;
            }
            BoxesMade++;
        }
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
        {
            old.Holder.QueueFree();
            d.Cut = null;
        }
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
