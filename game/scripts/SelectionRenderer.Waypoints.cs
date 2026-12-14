using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The selected units' queued orders (Shift+right click, issue #378): a ring at each waypoint, green for a move and red
/// for an attack-move or an attack, joined by a dotted line from where the units are headed now, in order.
/// </summary>
public partial class SelectionRenderer
{
    private MultiMesh _waypoints = null!, _waydots = null!;
    private float[] _waypointBuffer = Array.Empty<float>(), _waydotBuffer = Array.Empty<float>();
    private readonly HashSet<int> _waypointBatches = new();
    private readonly HashSet<(int, int)> _waySegments = new();
    private readonly List<Vector3> _wayPoints = new();
    private readonly List<Color> _wayColors = new();
    private readonly List<Vector3> _wayDots = new();
    private readonly Dictionary<int, (Vector3 At, int Count)> _starts = new();
    private static readonly Color WaydotColor = new(0.9f, 0.95f, 0.85f);

    private void InitWaypoints(Aabb worldBox)
    {
        _waypoints = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = Ring(0.24f, 0.36f, 24) };
        AddChild(new MultiMeshInstance3D { Multimesh = _waypoints, MaterialOverride = _material, CustomAabb = worldBox });
        _waydots = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = Square(0.06f) };
        AddChild(new MultiMeshInstance3D { Multimesh = _waydots, MaterialOverride = _material, CustomAabb = worldBox });
    }

    private void UpdateWaypoints(IReadOnlyList<int> selected, int localPlayer)
    {
        _waypointBatches.Clear();
        _waySegments.Clear();
        _wayPoints.Clear();
        _wayColors.Clear();
        _wayDots.Clear();
        var u = _sim.Units;
        // Each group's line starts once, from the middle of where its units are headed now (or stand).
        _starts.Clear();
        foreach (int id in selected)
        {
            var queue = _sim.Queues.Of(id);
            int i = u.IndexOf(id);
            if (queue.Count == 0 || i < 0 || u.Owner[i] != localPlayer) continue;
            var from = u.Order[i] == UnitOrder.Move
                ? Ground(u.OrderX[i], u.OrderZ[i], -1)
                : new Vector3(u.X[i].ToFloat(), u.Y[i], u.Z[i].ToFloat());
            _starts.TryGetValue(queue[0].Batch, out var sum);
            _starts[queue[0].Batch] = (sum.At + from, sum.Count + 1);
        }
        foreach (int id in selected)
        {
            var queue = _sim.Queues.Of(id);
            int i = u.IndexOf(id);
            if (queue.Count == 0 || i < 0 || u.Owner[i] != localPlayer) continue;
            var (at0, n) = _starts[queue[0].Batch];
            Vector3 prev = at0 / n;
            int prevBatch = 0;
            foreach (var o in queue)
            {
                if (WaypointOf(o) is not { } at) continue;
                if (_waypointBatches.Add(o.Batch))
                {
                    _wayPoints.Add(at);
                    _wayColors.Add(o.Kind == QueuedOrderKind.Move ? Own : Other);
                }
                if (_waySegments.Add((prevBatch, o.Batch))) Dots(prev, at);
                prev = at;
                prevBatch = o.Batch;
            }
        }
        Fill(_waypoints, ref _waypointBuffer, _wayPoints, _wayColors, null);
        Fill(_waydots, ref _waydotBuffer, _wayDots, null, WaydotColor);
    }

    /// <summary>Where a queued order points (in blocks): its goal, or what it attacks; null if that is gone.</summary>
    private Vector3? WaypointOf(OrderQueueSystem.QueuedOrder o)
    {
        switch (o.Kind)
        {
            case QueuedOrderKind.Attack:
                int t = _sim.Units.IndexOf(o.Target);
                if (t < 0) return null;
                return new Vector3(_sim.Units.X[t].ToFloat(), _sim.Units.Y[t], _sim.Units.Z[t].ToFloat());
            case QueuedOrderKind.AttackBuilding:
                var b = _sim.Buildings.Get(o.Target);
                if (b == null) return null;
                return new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f);
            default:
                return Ground(o.X, o.Z, o.Y);
        }
    }

    private Vector3 Ground(int x, int z, int y)
    {
        x = Math.Clamp(x, 0, _sim.World.SizeX - 1);
        z = Math.Clamp(z, 0, _sim.World.SizeZ - 1);
        return new Vector3(x + 0.5f, y >= 0 ? y : Walk.GroundLevel(_sim.World, x, z), z + 0.5f);
    }

    /// <summary>A dot every block along the line from a to b (in blocks), leaving the ends to the rings.</summary>
    private void Dots(Vector3 a, Vector3 b)
    {
        var flat = new Vector2(b.X - a.X, b.Z - a.Z);
        int steps = (int)(flat.Length() / 0.8f);
        for (int k = 1; k < steps; k++)
        {
            float f = k / (float)steps;
            float x = Mathf.Lerp(a.X, b.X, f), z = Mathf.Lerp(a.Z, b.Z, f);
            int gx = Math.Clamp((int)x, 0, _sim.World.SizeX - 1), gz = Math.Clamp((int)z, 0, _sim.World.SizeZ - 1);
            _wayDots.Add(new Vector3(x, Walk.GroundLevel(_sim.World, gx, gz), z));
        }
    }

    private static void Fill(MultiMesh mesh, ref float[] buffer, List<Vector3> at, List<Color>? colors, Color? color)
    {
        int needed = Math.Max(16, at.Count);
        if (mesh.InstanceCount < needed)
        {
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            mesh.InstanceCount = cap;
            buffer = new float[cap * FloatsPerInstance];
        }
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < at.Count; k++)
        {
            var p = at[k];
            var c = colors?[k] ?? color!.Value;
            int o = k * FloatsPerInstance;
            var r = buffer;
            r[o + 0] = 1; r[o + 1] = 0; r[o + 2] = 0; r[o + 3] = p.X * bs;
            r[o + 4] = 0; r[o + 5] = 1; r[o + 6] = 0; r[o + 7] = (p.Y + ChunkRenderer.GroundDrop(p.X, (int)p.Y, p.Z)) * bs + 0.05f;
            r[o + 8] = 0; r[o + 9] = 0; r[o + 10] = 1; r[o + 11] = p.Z * bs;
            r[o + 12] = c.R; r[o + 13] = c.G; r[o + 14] = c.B; r[o + 15] = 1;
        }
        RenderingServer.MultimeshSetBuffer(mesh.GetRid(), buffer);
        mesh.VisibleInstanceCount = at.Count;
    }
}
