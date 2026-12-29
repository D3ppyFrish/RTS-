using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// The doors of the buildings drawn as models (<see cref="BuildingModels.DoorOf"/>) opening for those who walk out of them
/// (UnitRenderer.Arrivals.cs) and falling shut behind the last: the dark of the room over the door in the model, and its two
/// leaves swung out on their hinges. Only the look; the rules know nothing of doors.
/// </summary>
public partial class DoorRenderer : Node3D
{
    /// <summary>How long (seconds) a door takes to swing open, stands open after the last one out, and takes to fall shut.</summary>
    public const float Opens = 0.34f, Stands = 0.7f, Shuts = 0.55f;
    private const float Wide = 1.9f;

    private sealed class Leaves
    {
        public Node3D Root = null!;
        public Node3D Left = null!, Right = null!;
        /// <summary>How far open it is (0..1), and how long since anyone went through.</summary>
        public float Open, Since;
        public bool Shutting;
    }

    private Simulation _sim = null!;
    private Material _material = null!;
    private readonly Dictionary<int, Leaves> _open = new();
    private readonly List<int> _over = new();
    private int _opened, _shut;

    /// <summary>For scripted tests: doors opened and fallen shut so far, and those open now.</summary>
    public string Describe() => $"doors_opened={_opened} doors_shut={_shut} doors_open={_open.Count}";

    public void Init(Simulation sim, Material material) => (_sim, _material) = (sim, material);

    /// <summary>A frame of it: the doors those of <paramref name="units"/> walk out of are held open, the others fall shut.</summary>
    public void UpdateFrame(UnitRenderer units, float delta)
    {
        foreach (int id in units.DoorsUsed)
        {
            if (_open.TryGetValue(id, out var door)) { door.Since = 0f; continue; }
            if (_sim.Buildings.Get(id) is { } b && BuildingModels.DoorOf(_sim, b) is { Leaves: true } d) Hang(b, d);
        }
        _over.Clear();
        foreach (var (id, door) in _open)
        {
            // Gone, or no longer in one piece.
            if (_sim.Buildings.Get(id) is not { } b || !BuildingModels.Shows(_sim, b)) { _over.Add(id); continue; }
            door.Since += delta;
            bool shut = door.Since > Stands;
            door.Open = Math.Clamp(door.Open + (shut ? -delta / Shuts : delta / Opens), 0f, 1f);
            if (shut && door.Open <= 0f)
            {
                _shut++;
                units.ArrivalsHeard.Add((UnitRenderer.Arrival.Shut, door.Root.Position, 1f));
                _over.Add(id);
                continue;
            }
            // Pushed open it goes past where it comes to rest and back; let go, it falls to faster and faster.
            float o = door.Open, swing = shut ? 1f - (1f - o) * (1f - o) : 1f + 2.2f * MathF.Pow(o - 1f, 3f) + 1.2f * (o - 1f) * (o - 1f);
            door.Left.Rotation = new Vector3(0f, -Wide * swing, 0f);
            door.Right.Rotation = new Vector3(0f, Wide * 0.94f * swing, 0f);
        }
        foreach (int id in _over)
        {
            _open[id].Root.QueueFree();
            _open.Remove(id);
        }
    }

    /// <summary>Puts the leaves of a door up, shut, with the dark behind them.</summary>
    private void Hang(Building b, BuildingModels.Door d)
    {
        float bs = ChunkMesher.BlockSize;
        var root = new Node3D { Position = new Vector3(b.X + d.X, b.Y, b.Z + d.Z) * bs };
        var dark = new DressingKit();
        Arch(dark, -d.Half, d.Half, d.Half, d.High, 0.13f, 0.13f, new Color(0.035f, 0.03f, 0.03f));
        root.AddChild(Mesh(dark, Vector3.Zero, false));
        var door = new Leaves
        {
            Root = root,
            Left = Leaf(root, d, -1f),
            Right = Leaf(root, d, 1f),
        };
        AddChild(root);
        _open[b.Id] = door;
        _opened++;
    }

    /// <summary>One leaf, hung at its side: boards, two iron bands and a ring to pull it by.</summary>
    private Node3D Leaf(Node3D root, BuildingModels.Door d, float side)
    {
        const float Thick = 0.07f;
        var kit = new DressingKit();
        // From its hinge (0) to the middle of the door.
        float to = -side * d.Half;
        int boards = 2 + (int)(d.Half / 0.3f);
        for (int k = 0; k < boards; k++)
        {
            float x0 = to * k / boards, x1 = to * (k + 1) / boards;
            Arch(kit, side * d.Half + x0, side * d.Half + x1, d.Half, d.High, 0f, Thick, DressingKit.Vary(d.Colour.Lightened(0.06f), DressingKit.Hash((uint)k, 77u), 0.12f), side * d.Half);
        }
        foreach (float y in stackalloc float[] { 0.32f, d.High - d.Half * 0.7f - 0.12f })
            kit.Box(new Vector3(Math.Min(0f, to * 0.92f), y, -0.02f), new Vector3(Math.Max(0f, to * 0.92f), y + 0.08f, Thick + 0.02f), DressingKit.Iron, true);
        kit.Box(new Vector3(to * 0.8f - 0.04f, 0.42f * d.High, -0.05f), new Vector3(to * 0.8f + 0.04f, 0.42f * d.High + 0.1f, Thick + 0.05f), DressingKit.Brass, true);
        var hinge = Mesh(kit, new Vector3(side * d.Half, 0.02f, 0.15f) * ChunkMesher.BlockSize, true);
        root.AddChild(hinge);
        return hinge;
    }

    private MeshInstance3D Mesh(DressingKit kit, Vector3 at, bool shadow) => new()
    {
        Mesh = LowPolyPieces.ToMesh(kit.Out, new LowPolyMesher.Triangles(), _material),
        Position = at,
        CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
    };

    /// <summary>The part from <paramref name="x0"/> to <paramref name="x1"/> of an arch <paramref name="half"/> wide to each side, from <paramref name="z0"/> to <paramref name="z1"/> thick, drawn about <paramref name="about"/>.</summary>
    private static void Arch(DressingKit kit, float x0, float x1, float half, float high, float z0, float z1, Color col, float about = 0f)
    {
        if (x0 > x1) (x0, x1) = (x1, x0);
        int steps = Math.Max(1, (int)MathF.Ceiling((x1 - x0) / 0.12f));
        float Top(float x) => high - half + MathF.Sqrt(Math.Max(0f, half * half - x * x));
        for (int k = 0; k < steps; k++)
        {
            float a = Mathf.Lerp(x0, x1, k / (float)steps), b = Mathf.Lerp(x0, x1, (k + 1) / (float)steps), ta = Top(a), tb = Top(b);
            (a, b) = (a - about, b - about);
            kit.Quad(new(a, 0f, z1), new(b, 0f, z1), new(b, tb, z1), new(a, ta, z1), Vector3.Back, col);
            if (z1 - z0 < 0.001f) continue;
            kit.Quad(new(a, 0f, z0), new(b, 0f, z0), new(b, tb, z0), new(a, ta, z0), Vector3.Forward, col);
            kit.Quad(new(a, ta, z0), new(b, tb, z0), new(b, tb, z1), new(a, ta, z1), Vector3.Up, col);
            if (k == 0) kit.Quad(new(a, 0f, z0), new(a, 0f, z1), new(a, ta, z1), new(a, ta, z0), Vector3.Left, col);
            if (k == steps - 1) kit.Quad(new(b, 0f, z0), new(b, 0f, z1), new(b, tb, z1), new(b, tb, z0), Vector3.Right, col);
        }
    }
}
