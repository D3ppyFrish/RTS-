using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Strike = Rts.Game.Detail.Strike;
using Tool = Rts.Game.Detail.DetailedUnits.Tool;

namespace Rts.Game;

/// <summary>
/// Craftsmen at the benches of the workshops (see <see cref="TownLife"/>). By the rules a workshop's own worker is always
/// away with a load, so the work went on with nobody at it. While there is work in hand someone of the town comes out of
/// its door and does it where it can be seen: a sawyer at the sawhorse before a sawmill, a mason at a block of stone, a
/// stoker shovelling coal in at a smelter's door, someone on their knees before a shrine, a wheelwright by a siege
/// workshop that builds. They go back in when the work runs out, and at a run when the town is raided.
/// A look only, like all of town life.
/// </summary>
public partial class TownLife
{
    private enum Craft : byte { Saw, Chisel, Stoke, Pray, Build }

    private sealed class Craftsman
    {
        public int Id, Building;
        public Craft Craft;
        public string Model = "";
        public Color Clothes;
        /// <summary>Its way: from the middle of the door (blocks) out to <see cref="Row"/>, then along it to <see cref="SpotX"/>, and how far along it is.</summary>
        public float DoorX, DoorZ, Row, SpotX, Gone;
        public float Level, Y, Yaw, Face, Phase, Stride, Speed, Busy, Waits;
        public float Length => Math.Abs(Row - DoorZ) + Math.Abs(SpotX - DoorX);
        public bool Alive;
    }

    /// <summary>A craftsman at work now: who, how, where (metres) and facing which way, for the sounds of it (Sounds.cs).</summary>
    public readonly record struct Benchwork(int Id, Strike Work, Vector3 At, float Yaw);

    /// <summary>Everyone at a bench in sight now.</summary>
    public static readonly List<Benchwork> AtBench = new();

    private static readonly HashSet<int> Manned = new();

    /// <summary>Whether someone of the town does building <paramref name="id"/>'s work: its own worker, waiting by it, then need not.</summary>
    public static bool IsManned(int id) => Manned.Contains(id);

    private readonly Dictionary<int, Craftsman> _craftsmen = new();
    private readonly Dictionary<int, (long Key, int X, int Z, bool Found)> _benches = new();
    private readonly List<int> _leaving = new();
    private int _cameToWork, _mostAtBench;

    /// <summary>How long (seconds) a craftsman stays at the bench after the last of the work, for more to come.</summary>
    private const float Lingers = 7f;
    /// <summary>How fast (blocks a second) one goes to work.</summary>
    private const float ToWork = 1.7f;

    private const string WheelModel = "craft_wheel", CoalModel = "craft_coal";

    /// <summary>What is made at building <paramref name="b"/>, if anything, and whether it is being made now.</summary>
    private static (Craft Craft, bool Now)? CraftOf(Building b) => b.Def.Kind switch
    {
        BuildingKind.Smelter => (Craft.Stoke, b.SmeltTicks > 0),
        BuildingKind.Shrine => (Craft.Pray, b.SmeltTicks > 0),
        BuildingKind.Workshop => (b.Def.Takes == Good.Wood ? Craft.Saw : Craft.Chisel, b.SmeltTicks > 0),
        _ when b.Def.Id == "siege_workshop" => (Craft.Build, b.Queue.Count > 0 && b.TrainTicks > 0),
        _ => null,
    };

    /// <summary>
    /// Where the craftsman of place <paramref name="p"/> stands: the cell before its front (the side the doors are on), a
    /// little along from the door, or before the door itself for a stoker and at a shrine. False if there is no room.
    /// </summary>
    private bool BenchOf(Town t, in Place p, Building b, Craft craft, out int x, out int z)
    {
        if (_benches.TryGetValue(b.Id, out var known) && known.Key == t.Key)
        {
            (x, z) = (known.X, known.Z);
            return known.Found;
        }
        int door = (int)(b.X + (BuildingModels.DoorOf(_sim, b)?.X ?? 0.5f * b.Def.SizeX));
        (x, z) = (door, p.Z1 + (craft is Craft.Saw or Craft.Chisel ? 1 : 2)); // clear of a smelter's hood, and of what lies before a siege workshop
        bool found = Clear(x, p.Z1 + 1, b.Y) && Clear(x, z, b.Y);
        if (found && craft is not (Craft.Stoke or Craft.Pray))
        {
            // The nearest to the door with the way along to it free and room before it for the bench.
            found = false;
            for (int off = 2; off <= 4 && !found; off++)
                foreach (int side in stackalloc int[] { 1, -1 })
                {
                    bool free = Clear(door + side * off, z + 1, b.Y);
                    for (int k = 1; k <= off; k++) free &= Clear(door + side * k, z, b.Y);
                    if (!free) continue;
                    (x, found) = (door + side * off, true);
                    break;
                }
        }
        _benches[b.Id] = (t.Key, x, z, found);
        return found;

        bool Clear(int cx, int cz, int y) => Cell(t, cx, cz) is int c && Open(t, c) && Math.Abs(t.H[c] - y) <= 1;
    }

    /// <summary>Sends craftsmen out to their benches and back, and draws them, this frame.</summary>
    private void StepCrafts(float dt)
    {
        AtBench.Clear();
        Manned.Clear();
        _units.DoorsHeld.Clear();
        foreach (var c in _craftsmen.Values) c.Alive = false;
        float bs = ChunkMesher.BlockSize;
        foreach (var t in _towns)
        {
            if (!_units.Handy(t.FolkModel)) continue;
            foreach (var p in t.Places)
            {
                if (p.Kind is not (PlaceKind.Workshop or PlaceKind.Shrine) || _sim.Buildings.Get(p.Building) is not { Active: true } b || CraftOf(b) is not { } craft) continue;
                if (!_fog.Sees((p.X0 + p.X1) / 2, p.Z1)) continue;
                _craftsmen.TryGetValue(b.Id, out var c);
                if (c == null && (!craft.Now || t.Raid) || !BenchOf(t, p, b, craft.Craft, out int x, out int z)) continue;
                if (c == null)
                {
                    var door = BuildingModels.DoorOf(_sim, b);
                    int id = -500000 - _nextId++;
                    c = _craftsmen[b.Id] = new Craftsman
                    {
                        Id = id, Building = b.Id, Craft = craft.Craft, Model = t.FolkModel, Clothes = t.Look.Clothes(UnitRenderer.TeamColors[t.Owner & 7], id),
                        DoorX = b.X + (door?.X ?? 0.5f * b.Def.SizeX), DoorZ = (door != null ? b.Z + door.Value.Z : p.Z1 + 1f) - 0.5f,
                        Waits = door is { Leaves: true } ? 0.7f * DoorRenderer.Opens : 0f, Level = b.Y, Y = b.Y,
                    };
                    _cameToWork++;
                }
                c.Alive = true;
                c.Row = z + 0.5f;
                c.SpotX = craft.Craft is Craft.Stoke or Craft.Pray ? c.DoorX : x + 0.5f;
                c.Face = craft.Craft is Craft.Stoke or Craft.Pray ? Mathf.Pi : 0f;
                c.Busy = craft.Now ? Lingers : c.Busy - dt;
                Step(t, c, dt, bs);
            }
        }
        _leaving.Clear();
        foreach (var (id, c) in _craftsmen) if (!c.Alive) _leaving.Add(id);
        foreach (int id in _leaving) _craftsmen.Remove(id);
        _mostAtBench = Math.Max(_mostAtBench, AtBench.Count);
    }

    private void Step(Town t, Craftsman c, float dt, float bs)
    {
        bool stays = c.Busy > 0f && !t.Raid;
        float length = c.Length, pace = t.Raid ? Run : ToWork;
        bool there = stays && c.Gone >= length - 0.001f;
        if (c.Waits > 0f) c.Waits -= dt;
        float want = there || c.Waits > 0f ? 0f : stays ? pace : -pace;
        c.Speed = Mathf.MoveToward(c.Speed, want, dt * 8f);
        c.Gone = Math.Clamp(c.Gone + c.Speed * dt, 0f, length);
        // Near its door, on the way out or back in: somebody holds it open.
        float step = Math.Abs(c.Row - c.DoorZ);
        if (!there && c.Gone < step + 0.3f) _units.DoorsHeld.Add(c.Building);
        if (!stays && c.Gone <= 0f)
        {
            c.Alive = false;
            return;
        }
        float x = c.Gone <= step ? c.DoorX : c.DoorX + Math.Sign(c.SpotX - c.DoorX) * (c.Gone - step);
        float z = c.Gone <= step ? c.DoorZ + c.Gone : c.Row;
        int cell = CellUnder(t, x, z);
        if (cell >= 0 && t.H[cell] >= 0) c.Level = t.H[cell];
        c.Y = Mathf.Lerp(c.Y, c.Level, 1f - MathF.Exp(-dt * 12f));
        bool walking = !there && Math.Abs(c.Speed) > 0.05f;
        float along = c.Gone <= step ? 0f : Math.Sign(c.SpotX - c.DoorX) * Mathf.Pi * 0.5f;
        float yaw = there ? c.Face : walking && c.Speed < 0f ? along + Mathf.Pi : along;
        if (c.Gone < 0.05f) c.Yaw = yaw;
        c.Yaw = Turn(c.Yaw, yaw, dt);
        c.Stride = Mathf.MoveToward(c.Stride, walking ? 1f : 0f, dt * 5f);
        c.Phase = Mathf.PosMod(c.Phase + Math.Abs(c.Speed) * dt * Mathf.Tau / _units.StrideBlocks(c.Model), Mathf.Tau);
        var (work, tool) = c.Craft switch
        {
            Craft.Saw => (Strike.Saw, Tool.Saw),
            Craft.Chisel => (Strike.Chisel, Tool.Mallet),
            Craft.Stoke => (Strike.Dig, Tool.Spade),
            Craft.Pray => (Strike.Pray, Tool.Hands),
            _ => (Strike.Hammer, Tool.Hammer),
        };
        bool turned = Math.Abs(Mathf.Wrap(c.Face - c.Yaw, -Mathf.Pi, Mathf.Pi)) < 0.25f;
        bool atIt = there && turned;
        var mo = new DetailedUnits.Motion
        {
            Finisher = -1, Since = 100f, Walk = c.Phase, Stride = c.Stride, Speed = Math.Abs(c.Speed) * bs, Trade = tool,
            Heap = c.Craft == Craft.Stoke, Low = c.Craft == Craft.Build, Style = atIt ? work : Strike.Jab, Fight = atIt ? 1f : 0f,
            Matter = ChunkMesher.ColorOf(BlockType.Coal),
        };
        var at = new Vector3(x, c.Y, z) * bs;
        _units.Extras.Add(new UnitRenderer.Extra(c.Model, at, c.Yaw, c.Clothes, mo, c.Id, Works: atIt));
        if (stays) Manned.Add(c.Building);
        if (atIt) AtBench.Add(new Benchwork(c.Id, work, at, c.Yaw));
        // What lies ready: the stoker's coal by its side, the wheel the wheelwright is at.
        if (c.Craft == Craft.Stoke)
            _units.Extras.Add(new UnitRenderer.Extra(CoalModel, new Vector3(c.SpotX + 1.05f, c.Level, c.Row + 0.1f) * bs, (c.Building & 7) * 0.8f, Colors.White, default, 0));
        else if (c.Craft == Craft.Build)
            _units.Extras.Add(new UnitRenderer.Extra(WheelModel, new Vector3(c.SpotX, c.Level, c.Row + 0.95f) * bs, 0.3f, Colors.White, default, 0));
    }

    /// <summary>Everyone away from the benches: town life is turned off, or another match begins.</summary>
    private void EndCrafts()
    {
        _craftsmen.Clear();
        AtBench.Clear();
        Manned.Clear();
        _units.DoorsHeld.Clear();
    }

    private string DescribeCrafts() => $"craftsmen={_craftsmen.Count} at_bench={AtBench.Count} most_at_bench={_mostAtBench} came_to_work={_cameToWork}";

    /// <summary>A cart's wheel laid flat on two baulks to be put together, and a heap of coal.</summary>
    private void MakeCraftModels()
    {
        float s = ChunkMesher.BlockSize;
        Color oak = new(0.5f, 0.36f, 0.2f), pale = new(0.72f, 0.55f, 0.34f), iron = new(0.3f, 0.3f, 0.33f);
        var wheel = new LowPolyKit(47);
        wheel.Block(new Vector3(-0.62f, 0f, -0.34f), new Vector3(0.62f, 0.2f, -0.16f), oak, 0.15f);
        wheel.Block(new Vector3(-0.62f, 0f, 0.16f), new Vector3(0.62f, 0.2f, 0.34f), oak, 0.15f);
        const int around = 12;
        const float rim = 0.62f, up = 0.28f;
        for (int k = 0; k < around; k++)
        {
            float a = k * Mathf.Tau / around, b = (k + 1) * Mathf.Tau / around;
            Vector3 from = new(MathF.Sin(a) * rim, up, MathF.Cos(a) * rim), to = new(MathF.Sin(b) * rim, up, MathF.Cos(b) * rim);
            wheel.Stick(from, to, 0.085f, 0.085f, (k & 1) == 0 ? pale : pale.Darkened(0.12f), 4);
            // Six of its spokes in, one still to come: it is being made.
            if ((k & 1) == 0 && k != 2) wheel.Stick(new Vector3(0, up, 0), from, 0.045f, 0.04f, oak.Lightened(0.15f), 4);
        }
        wheel.Stick(new Vector3(0, up - 0.1f, 0), new Vector3(0, up + 0.13f, 0), 0.14f, 0.12f, oak, 7, iron);
        _units.AddModel(WheelModel, wheel.ToMesh(s));
        var coal = new LowPolyKit(53);
        Color black = new(0.11f, 0.11f, 0.13f), grey = new(0.19f, 0.19f, 0.22f);
        coal.Mound(Vector3.Zero, 0.62f, 0.3f, 0.5f, black, grey, 10, 0.16f);
        for (int k = 0; k < 9; k++)
        {
            float a = k * 2.4f, r = 0.16f + 0.055f * k, size = 0.07f + 0.05f * coal.Rand();
            coal.Rock(new Vector3(MathF.Sin(a) * r, Math.Max(0.05f, 0.33f - 0.42f * r), MathF.Cos(a) * r * 0.85f), new Vector3(size, size * 0.8f, size), (k & 1) == 0 ? black : grey, 0.35f);
        }
        _units.AddModel(CoalModel, coal.ToMesh(s));
    }
}
