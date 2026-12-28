using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Style = Rts.Game.BuildingDressing.ScaffoldStyle;

namespace Rts.Game;

/// <summary>
/// What building looks like while it happens (the counterpart of a collapse): every block of a site is set in place
/// as the rules put it there, dropping the last bit onto the course below, squashing and springing back, fresh-cut and
/// pale before it weathers to its own colour, with a knock of dust and a chip or two; a hoist beside the scaffolding
/// (see BuildingDressing.Sites.cs) swings loads of the next block's stuff up off the pile and over the wall while the
/// builders work. A building being made into the next of its kind stands in scaffolding that rises with the work,
/// and a hurt one has each block that goes back set in the same way. When the work is done the scaffolding comes
/// down, poles toppling outward and boards dropping, each landing in dust, sparks go up off the roof in gold and the
/// owner's colour, and the model settles into place; a new tier gets a column of light and a ring round its top too.
///
/// A look only: it reads the rules (a site's blocks placed, its work, an upgrade's work, a repair's blocks put back)
/// and changes nothing, so matches play out the same with it or without it (--construction=off). Shown where you see
/// it now; the scaffolding of a site the fog hides is drawn as remembered by <see cref="BuildingDressing"/>.
/// </summary>
public partial class ConstructionRenderer : Node3D
{
    /// <summary>Draw building as it happens (--construction=off: the scaffolding and the work's dust only).</summary>
    public static bool On = true;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Material _material = null!;
    private float _time, _sliceY = 100000f;
    private Pieces _solid = null!, _glow = null!, _dust = null!, _beam = null!;

    private static readonly Color DustTan = new(0.74f, 0.66f, 0.54f), Gold = new(1f, 0.82f, 0.38f), WarmWhite = new(1f, 0.95f, 0.8f);

    /// <summary>The most of each kind of moving thing at once, so a big town building everywhere stays smooth.</summary>
    private const int MostPops = 96, MostSparks = 700, MostPuffs = 500, MostFalls = 400;

    /// <summary>Seconds a block takes to drop in, and to settle after.</summary>
    private const float Drop = 0.16f, SettleIn = 0.3f;

    /// <summary>Seconds a hoist's round takes: up off the pile, over the wall, down, and back.</summary>
    private const float HoistRound = 4.2f;

    /// <summary>Seconds since the last work before the hoist stops.</summary>
    private const float Idle = 1.2f;

    // For print.
    private long _popsMade, _fallsMade, _finishes, _tiers, _loadsSet, _mended;
    private int _hoists, _upScaffolds, _watched;

    public FrameCost Cost { get; } = new();

    private sealed class Pieces
    {
        public MultiMesh Mesh = null!;
        public readonly List<(Transform3D At, Color Color)> At = new();

        public void Add(Transform3D at, Color color) => At.Add((at, color));

        public void Fill()
        {
            Mesh.InstanceCount = At.Count;
            for (int k = 0; k < At.Count; k++)
            {
                Mesh.SetInstanceTransform(k, At[k].At);
                Mesh.SetInstanceColor(k, At[k].Color);
            }
            At.Clear();
        }
    }

    /// <summary>What was last seen of a building going up, being made into the next of its kind or mended.</summary>
    private sealed class Watch
    {
        public int Placed, Lost, Work, UpgradeWork, Mended, Levels, UpLevels, LoadCycle = -1;
        public bool Site, Upgrading;
        public BuildingDef Def = null!;
        public float Worked = -100f;
        public bool[]? Gone;
        public MeshInstance3D? UpMesh;
        public bool Seen;
        /// <summary>Where its hoist stands (found once for where the building is), and which way out from the wall.</summary>
        public Vector3 Mast;
        public int Side;
        public Vector3I HoistFor = new(int.MinValue, 0, 0);
    }

    private readonly Dictionary<int, Watch> _watch = new();

    private struct Pop { public Vector3 At; public Color C; public float Born; }
    private struct Spark { public Vector3 At, Vel; public float Born, Life, Size, Fall; public Color C; public bool Solid; }
    private struct Puff { public Vector3 At, Vel; public float Born, Life, Size; public Color C; }
    /// <summary>A piece of scaffolding coming down: a pole toppling about its foot, or a board dropping.</summary>
    private struct Fall
    {
        public Vector3 Foot, Out, Half;
        public float Len, Thick, Born, Ground, Spin;
        public Color C;
        public bool Board;
    }
    private struct Flare { public Vector3 Top, Base; public float Born, Radius, Height; public bool Tier; public Color Team; }

    private readonly List<Pop> _pops = new();
    private readonly List<Spark> _sparks = new();
    private readonly List<Puff> _puffs = new();
    private readonly List<Fall> _falls = new();
    private readonly List<Flare> _flares = new();

    public void Init(Simulation sim, FogOfWar fog, Material material)
    {
        _sim = sim;
        _fog = fog;
        _material = material;
        var box = new BoxMesh { Size = Vector3.One };
        _solid = Make(box, new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.9f }, true);
        _glow = Make(box, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        }, false);
        _dust = Make(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4 }, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        }, false);
        _beam = Make(new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 16, Rings = 1, CapTop = false, CapBottom = false },
            new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            }, false);
    }

    private Pieces Make(Mesh mesh, Material material, bool shadows)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mm,
            MaterialOverride = material,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return new Pieces { Mesh = mm };
    }

    /// <summary>What is above the height slice is hidden, as the ground there is.</summary>
    public void SetSlice(float y) => _sliceY = y;

    /// <summary>For <c>print</c>.</summary>
    public string Describe() =>
        $"construction={(On ? "on" : "off")} construction_watched={_watched} hoists={_hoists} upgrade_scaffolds={_upScaffolds} blocks_set={_popsMade} blocks_mended={_mended} loads_set={_loadsSet} " +
        $"scaffold_falls={_fallsMade} finishes={_finishes} tier_flares={_tiers} construction_moving={_pops.Count + _sparks.Count + _puffs.Count + _falls.Count + _flares.Count} " +
        $"settling={BuildingDressing.Settling} {Cost.Take("construction")}";

    /// <summary>Steps it on to the game's time now (<paramref name="alpha"/> of the way to the next tick), so it keeps pace
    /// with the game's speed and stands still while it is paused.</summary>
    public void UpdateFrame(float alpha)
    {
        Cost.Begin();
        if (On) Step(alpha);
        Cost.End();
    }

    private void Step(float alpha)
    {
        float now = (_sim.Tick + alpha) / Simulation.TicksPerSecond;
        float delta = Math.Max(0f, now - _time);
        _time = now;
        BuildingDressing.Clock = now;
        float bs = ChunkMesher.BlockSize;
        _hoists = 0;
        _upScaffolds = 0;
        foreach (var w in _watch.Values) w.Seen = false;
        foreach (var b in _sim.Buildings.All)
        {
            bool site = b.State == BuildingState.Site && !b.Planned;
            bool up = b.Active && b.Upgrade != null;
            bool hurt = b.Active && b.Lost > 0;
            _watch.TryGetValue(b.Id, out var w);
            if (w == null && !site && !up && !hurt) continue;
            int cx = b.X + b.Def.SizeX / 2, cz = b.Z + b.Def.SizeZ / 2;
            if (!_fog.HasSeen(cx, cz) || _fog.Hidden(b)) continue;
            bool sees = _fog.Sees(cx, cz);
            var origin = new Vector3(b.X, b.Y, b.Z) * bs;
            bool sliced = b.Y * bs > _sliceY;
            if (w == null)
            {
                // First seen now: what it is now is where it starts from, nothing set before it is set again.
                _watch[b.Id] = w = new Watch();
                Snapshot(b, w, site, up);
                w.Seen = true;
                continue;
            }
            w.Seen = true;
            if (b.Work != w.Work || b.UpgradeWork != w.UpgradeWork || b.Mended != w.Mended) w.Worked = _time;
            bool working = _time - w.Worked < Idle;
            if (sees && !sliced)
            {
                // Blocks set on a site since the last frame.
                if (site && b.Placed > w.Placed) SetBlocks(b, w.Placed, b.Placed, origin);
                // Blocks put back by a repair.
                if (b.Active && w.Gone != null && b.Lost < w.Lost && ReferenceEquals(w.Def, b.Def))
                {
                    var blocks = b.Shape.Blocks;
                    int n = 0;
                    for (int k = 0; k < w.Gone.Length && k < blocks.Count; k++)
                        if (w.Gone[k] && !b.IsGone(k))
                        {
                            _mended++;
                            if (n++ < 6) AddPop(origin, blocks[k], Flat(b, blocks[k]));
                        }
                }
                // Done.
                if (w.Site && !site && b.Active) Finish(b, w, false);
                else if (w.Upgrading && b.Upgrade == null && b.Active && !ReferenceEquals(w.Def, b.Def)) Finish(b, w, true);
                if ((site && b.Placed > 0) || (up && b.UpgradeWork > 0)) Hoist(b, w, working, origin);
            }
            // Scaffolding round a building being made into the next of its kind: up its walls from the first stroke,
            // and on up with the work to the new one's height.
            int upLevels = 0;
            if (up && b.UpgradeWork > 0)
            {
                int to = Math.Max(1, b.Upgrade!.WallHeight), from = Math.Clamp(b.Def.WallHeight - 1, 1, to);
                float done = Math.Min(1f, b.UpgradeWork / (float)Math.Max(1, b.Upgrade.BuildTicks));
                upLevels = Math.Clamp(from + (int)MathF.Round((to - from) * done), from, to);
            }
            if (upLevels != w.UpLevels || (w.UpMesh != null && w.UpMesh.Position != origin)) RebuildUp(b, w, upLevels, origin);
            if (w.UpMesh != null)
            {
                w.UpMesh.Visible = !sliced;
                _upScaffolds++;
            }
            Snapshot(b, w, site, up);
        }
        // Gone, hidden, no longer seen, or done with.
        List<int>? drop = null;
        foreach (var (id, w) in _watch)
        {
            if (w.Seen && (w.Site || w.Upgrading || w.Lost > 0 || w.UpMesh != null)) continue;
            (drop ??= new()).Add(id);
        }
        if (drop != null)
            foreach (var id in drop)
            {
                _watch[id].UpMesh?.QueueFree();
                _watch.Remove(id);
            }
        _watched = _watch.Count;
        DrawPops(bs);
        DrawFalls(bs);
        DrawFlares(bs);
        DrawSparks(delta);
        DrawPuffs();
        _solid.Fill();
        _glow.Fill();
        _dust.Fill();
        _beam.Fill();
    }

    private static void Snapshot(Building b, Watch w, bool site, bool up)
    {
        w.Placed = b.Placed;
        w.Work = b.Work;
        w.UpgradeWork = b.UpgradeWork;
        w.Mended = b.Mended;
        w.Site = site;
        w.Upgrading = up;
        if (site) w.Levels = BuildingDressing.SiteLevels(b);
        if (b.Lost != w.Lost || !ReferenceEquals(w.Def, b.Def))
        {
            w.Gone = null;
            if (b.Active && b.Lost > 0)
            {
                int n = b.Shape.Blocks.Count;
                w.Gone = new bool[n];
                for (int k = 0; k < n; k++) w.Gone[k] = b.IsGone(k);
            }
        }
        w.Lost = b.Lost;
        w.Def = b.Def;
    }

    // --- Blocks set in place --------------------------------------------------------------------

    private void SetBlocks(Building b, int from, int to, Vector3 origin)
    {
        var blocks = b.Shape.Blocks;
        // A big jump (a fast-forward, a crowd of builders) shows the last few set.
        from = Math.Max(from, to - 6);
        for (int k = from; k < to && k < blocks.Count; k++)
            if (blocks[k].Y >= 0) AddPop(origin, blocks[k], Flat(b, blocks[k]));
    }

    /// <summary>
    /// True for a block of <paramref name="b"/> not drawn as a block: its roof (drawn sloped, see
    /// <see cref="LowPolyBuildings"/>), the floor inside and the door.
    /// </summary>
    private static bool Flat(Building b, TemplateBlock t) =>
        t.Block == b.Def.Roof || t.Y >= b.Def.WallHeight || t.Block is BlockType.Floor or BlockType.Door or BlockType.Farmland;

    /// <summary>The colour a set block is drawn in: its timber or stone as the low-poly walls have it, else its own.</summary>
    private static Color PopColour(BlockType block) => block switch
    {
        BlockType.Planks or BlockType.Palisade or BlockType.Trestle => DressingKit.Wood,
        BlockType.Livewood => new Color(0.42f, 0.36f, 0.22f),
        BlockType.StoneBrick or BlockType.Stone or BlockType.Rampart => DressingKit.Stone,
        _ => ChunkMesher.ColorOf(block),
    };

    /// <summary>
    /// Block <paramref name="t"/> set in place: dropped in and settling, with its dust and chips. A roof's is drawn
    /// sloped (see <see cref="LowPolyBuildings"/>), and with the floor and the door, <paramref name="roof"/>, it gets only
    /// the dust and a chip or two: a block would stand out of the slope.
    /// </summary>
    private void AddPop(Vector3 origin, TemplateBlock t, bool roof)
    {
        float bs = ChunkMesher.BlockSize;
        if (_pops.Count >= MostPops) _pops.RemoveAt(0);
        var c = PopColour(t.Block);
        var at = origin + new Vector3(t.X + 0.5f, t.Y, t.Z + 0.5f) * bs;
        if (!roof) _pops.Add(new Pop { At = at, C = c, Born = _time });
        else at.Y += 0.5f * bs;
        _popsMade++;
        // Its knock of dust and a chip off it when it lands.
        uint seed = Hash((uint)_popsMade * 2654435761u);
        var dust = DustTan.Lerp(c, 0.35f);
        int puffs = roof ? 1 + (int)(seed % 2) : 4;
        for (int i = 0; i < puffs; i++)
        {
            float a = (i + Rand(seed, i)) * MathF.Tau / puffs;
            var way = new Vector3(MathF.Cos(a), 0.15f, MathF.Sin(a));
            AddPuff(at + way * (0.5f * bs), way * (0.9f * bs), _time + Drop, 0.55f + 0.2f * Rand(seed, 10 + i), (roof ? 0.22f : 0.3f) * bs, dust);
        }
        for (int i = 0; i < (roof ? 1 : 2); i++)
        {
            float a = Rand(seed, 20 + i) * MathF.Tau;
            AddSpark(at + new Vector3(0, 0.1f * bs, 0), new Vector3(MathF.Cos(a), 1.6f, MathF.Sin(a)) * (1.4f * bs), _time + Drop, 0.6f, 0.11f * bs, c.Darkened(0.15f), true);
        }
    }

    private void DrawPops(float bs)
    {
        for (int i = _pops.Count - 1; i >= 0; i--)
        {
            var p = _pops[i];
            float a = _time - p.Born;
            if (a >= Drop + SettleIn) { _pops.RemoveAt(i); continue; }
            Vector3 scale;
            float lift;
            Color c;
            if (a < Drop)
            {
                // The last bit of its drop onto the course below.
                float k = a / Drop;
                lift = 0.45f * (1f - k * k);
                scale = new Vector3(0.98f, 1.04f, 0.98f);
                c = p.C.Lerp(WarmWhite, 0.25f);
            }
            else
            {
                // Squashed by the landing, springing back, the fresh-cut pale weathering to its own colour.
                float k = (a - Drop) / SettleIn;
                float squash = MathF.Sin(k * MathF.PI * 1.5f) * 0.14f * (1f - k);
                lift = 0f;
                scale = new Vector3(1.01f + squash, 1.01f - squash * 1.3f, 1.01f + squash);
                c = p.C.Lerp(WarmWhite, 0.25f * (1f - k));
            }
            var size = scale * bs;
            var centre = p.At + new Vector3(0, (lift + size.Y / bs * 0.5f) * bs, 0);
            _solid.Add(new Transform3D(Basis.FromScale(size), centre), c);
        }
    }

    // --- The hoist ------------------------------------------------------------------------------

    private void Hoist(Building b, Watch w, bool working, Vector3 origin)
    {
        float bs = ChunkMesher.BlockSize;
        var corner = new Vector3I(b.X, b.Y, b.Z);
        if (w.HoistFor != corner)
        {
            w.HoistFor = corner;
            var place = new BuildingDressing.Place(_fog.World, b, new DressingKit());
            if (!BuildingDressing.HoistAt(place, out w.Mast, out w.Side)) w.Side = 0;
        }
        if (w.Side == 0) return;
        var mast = w.Mast;
        int side = w.Side;
        _hoists++;
        var style = BuildingDressing.StyleOf(_sim, b.Owner);
        int levels = b.State == BuildingState.Site ? Math.Max(1, w.Levels) : Math.Max(1, w.UpLevels);
        float hgt = levels + 0.9f;
        float mastTop = hgt + 1.1f;
        uint seed = (uint)b.Id * 2654435761u;
        var poleC = BuildingDressing.PoleColour(style, seed);
        var ropeC = style == Style.Iron ? DressingKit.Iron : style == Style.Lashed ? DressingKit.Hide : DressingKit.Rope;
        Vector3 W(Vector3 local) => origin + local * bs;
        // The mast, its feet braced, and a counterweight.
        float r = Math.Max(0.06f, BuildingDressing.PoleRadius(style)) * 1.5f;
        Rod(_solid, W(mast), W(mast + new Vector3(0, mastTop, 0)), r * 2f * bs, poleC);
        Rod(_solid, W(mast + new Vector3(0.5f, 0, 0)), W(mast + new Vector3(0, 0.9f, 0)), r * 1.3f * bs, poleC);
        Rod(_solid, W(mast + new Vector3(-0.5f, 0, 0)), W(mast + new Vector3(0, 0.9f, 0)), r * 1.3f * bs, poleC);
        Rod(_solid, W(mast + new Vector3(0, 0, 0.5f)), W(mast + new Vector3(0, 0.9f, 0)), r * 1.3f * bs, poleC);
        // Where it is in its round.
        float t = working ? ((_time + (seed % 1000) * 0.0042f) % HoistRound) / HoistRound : 0f;
        int cycle = working ? (int)((_time + (seed % 1000) * 0.0042f) / HoistRound) : -1;
        float swing; // 0 out over the pile, 1 in over the wall
        float hookY;
        bool loaded;
        float jibY = mastTop - 0.15f;
        float groundY = mast.Y + 0.3f;
        int topCourse = b.State == BuildingState.Site ? TopCourse(b) : levels;
        float wallY = Math.Max(groundY, topCourse + 0.35f);
        float high = jibY - 0.8f;
        if (!working) { swing = 0f; hookY = jibY - 1.1f; loaded = false; }
        else if (t < 0.12f) { swing = 0f; hookY = groundY; loaded = true; }
        else if (t < 0.42f) { swing = 0f; hookY = Mathf.Lerp(groundY, high, Smooth((t - 0.12f) / 0.3f)); loaded = true; }
        else if (t < 0.62f) { swing = Smooth((t - 0.42f) / 0.2f); hookY = high; loaded = true; }
        else if (t < 0.78f) { swing = 1f; hookY = Mathf.Lerp(high, wallY, Smooth((t - 0.62f) / 0.16f)); loaded = true; }
        else { float k = (t - 0.78f) / 0.22f; swing = 1f - Smooth(k); hookY = Mathf.Lerp(wallY, jibY - 1.1f, Smooth(Math.Min(1f, k * 1.5f))); loaded = false; }
        // The load set down on the wall: a knock of dust there.
        if (working && t >= 0.78f && cycle != w.LoadCycle)
        {
            w.LoadCycle = cycle;
            _loadsSet++;
        }
        float yaw = swing * MathF.PI;
        var jibDir = new Vector3(side * MathF.Cos(yaw), 0, MathF.Sin(yaw));
        const float jibLen = 2.0f;
        var pivot = mast + new Vector3(0, jibY, 0);
        var tip = pivot + jibDir * jibLen;
        Rod(_solid, W(pivot - jibDir * 0.6f), W(tip), r * 1.6f * bs, poleC);
        Rod(_solid, W(mast + new Vector3(0, mastTop, 0)), W(tip), r * 0.8f * bs, ropeC);
        _solid.Add(new Transform3D(Basis.FromScale(new Vector3(0.32f, 0.3f, 0.32f) * bs), W(pivot - jibDir * 0.6f + new Vector3(0, -0.15f, 0))),
            style == Style.Iron ? DressingKit.StoneDark : DressingKit.Stone);
        _solid.Add(new Transform3D(Basis.FromScale(new Vector3(0.14f, 0.14f, 0.14f) * bs), W(tip + new Vector3(0, -0.05f, 0))), DressingKit.WoodDark);
        // The rope with its load swaying a little under the jib.
        float sway = working ? MathF.Sin(_time * 3.1f + seed) * 0.12f * (swing > 0f && swing < 1f ? 1f : 0.4f) : MathF.Sin(_time * 1.3f + seed) * 0.03f;
        var hook = new Vector3(tip.X, hookY, tip.Z) + new Vector3(-jibDir.Z, 0, jibDir.X) * sway;
        Rod(_solid, W(tip), W(hook), 0.025f * bs, ropeC);
        if (loaded)
        {
            var load = NextBlockColour(b, style);
            float s = 0.5f;
            var at = hook + new Vector3(0, -s * 0.5f - 0.04f, 0);
            _solid.Add(new Transform3D(new Basis(Vector3.Up, yaw + sway).Scaled(new Vector3(s, s, s) * bs), W(at)), load);
            _solid.Add(new Transform3D(new Basis(Vector3.Up, yaw + sway).Scaled(new Vector3(s + 0.04f, 0.06f, 0.08f) * bs), W(at + new Vector3(0, s * 0.3f, 0))), ropeC);
        }
        else
            _solid.Add(new Transform3D(Basis.FromScale(new Vector3(0.08f, 0.12f, 0.08f) * bs), W(hook)), DressingKit.Iron);
        // Dust where the load came down.
        if (working && t >= 0.78f && t < 0.8f)
        {
            var at = W(new Vector3(tip.X, wallY, tip.Z));
            for (int i = 0; i < 3; i++)
            {
                float a = (i + Rand(seed + (uint)cycle, i)) * MathF.Tau / 3f;
                AddPuff(at, new Vector3(MathF.Cos(a), 0.3f, MathF.Sin(a)) * (0.6f * bs), _time, 0.6f, 0.25f * bs, DustTan);
            }
        }
    }

    /// <summary>The top course laid so far on a site (blocks above its base).</summary>
    private static int TopCourse(Building b)
    {
        var blocks = b.Shape.Blocks;
        if (b.Placed <= 0 || blocks.Count == 0) return 0;
        return blocks[Math.Min(b.Placed, blocks.Count) - 1].Y + 1;
    }

    /// <summary>What the hoist lifts: the stuff of the next block to go in, or for an upgrade timber and stone in turn.</summary>
    private Color NextBlockColour(Building b, Style style)
    {
        var blocks = b.Shape.Blocks;
        if (b.State == BuildingState.Site && b.Placed < blocks.Count) return ChunkMesher.ColorOf(blocks[b.Placed].Block);
        if (b.Upgrade != null)
        {
            var next = b.Upgrade.Blocks;
            if (next.Count > 0)
            {
                int k = (int)((long)b.UpgradeWork * next.Count / Math.Max(1, b.Upgrade.BuildTicks));
                return ChunkMesher.ColorOf(next[Math.Clamp(k, 0, next.Count - 1)].Block);
            }
        }
        return style == Style.Iron ? DressingKit.StonePale : DressingKit.WoodLight;
    }

    // --- Scaffolding round an upgrade -------------------------------------------------------------

    private void RebuildUp(Building b, Watch w, int levels, Vector3 origin)
    {
        w.UpMesh?.QueueFree();
        w.UpMesh = null;
        w.UpLevels = levels;
        if (levels < 1) return;
        var kit = new DressingKit();
        var place = new BuildingDressing.Place(_fog.World, b, kit);
        BuildingDressing.Scaffold(place, levels, BuildingDressing.StyleOf(_sim, b.Owner), false);
        if (kit.Out.Count == 0) return;
        var mesh = LowPolyPieces.ToMesh(kit.Out, new LowPolyMesher.Triangles(), _material);
        if (mesh == null) return;
        w.UpMesh = new MeshInstance3D { Mesh = mesh, Position = origin, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
        AddChild(w.UpMesh);
    }

    // --- Done: the scaffolding comes down, sparks, the settle --------------------------------------

    private void Finish(Building b, Watch w, bool tier)
    {
        float bs = ChunkMesher.BlockSize;
        _finishes++;
        if (tier) _tiers++;
        var style = BuildingDressing.StyleOf(_sim, b.Owner);
        // The scaffolding it stood in comes down: round the old building for an upgrade, which may have grown since.
        int levels = tier ? w.UpLevels : Math.Max(1, w.Levels);
        var def = tier ? w.Def : b.Def;
        var corner = new Vector3(b.X, b.Y, b.Z);
        if (tier && !ReferenceEquals(def, b.Def))
        {
            // The old one stood with its middle where the new one's is.
            corner.X = b.X + (b.Def.SizeX - def.SizeX) / 2;
            corner.Z = b.Z + (b.Def.SizeZ - def.SizeZ) / 2;
        }
        if (levels > 0) TakeDown(b, def, corner, levels, style);
        w.UpMesh?.QueueFree();
        w.UpMesh = null;
        w.UpLevels = 0;
        // Sparks off the roof, a ring round its top, and for a new tier a column of light.
        var team = b.Owner >= 0 ? UnitRenderer.TeamColors[b.Owner & 7] : Gold;
        float top = (b.Shape.Height + 0.5f) * bs;
        var mid = new Vector3((b.X + b.Def.SizeX * 0.5f) * bs, b.Y * bs, (b.Z + b.Def.SizeZ * 0.5f) * bs);
        float radius = Math.Max(b.Def.SizeX, b.Def.SizeZ) * 0.5f * bs;
        _flares.Add(new Flare { Top = mid + new Vector3(0, top, 0), Base = mid, Born = _time, Radius = radius, Height = top, Tier = tier, Team = team });
        uint seed = Hash((uint)b.Id * 2654435761u ^ (uint)_finishes);
        int n = tier ? 46 : 26;
        for (int i = 0; i < n; i++)
        {
            float a = Rand(seed, i) * MathF.Tau;
            float out_ = 0.6f + Rand(seed, 100 + i) * 1.4f;
            var from = mid + new Vector3(MathF.Cos(a) * radius * 0.6f, top * (0.75f + 0.25f * Rand(seed, 200 + i)), MathF.Sin(a) * radius * 0.6f);
            var vel = new Vector3(MathF.Cos(a) * out_, 3.2f + Rand(seed, 300 + i) * 2.6f, MathF.Sin(a) * out_) * bs * (tier ? 1.3f : 1f);
            var c = i % 3 == 0 ? team.Lerp(Colors.White, 0.25f) : Gold;
            AddSpark(from, vel, _time + 0.05f * Rand(seed, 400 + i), 1.2f + 0.7f * Rand(seed, 500 + i), (0.09f + 0.06f * Rand(seed, 600 + i)) * bs, c, false, 0.35f);
        }
        BuildingDressing.Settle(b.Id, tier ? 1.6f : 1f);
    }

    /// <summary>The scaffolding round a building of <paramref name="def"/> at <paramref name="corner"/> coming down.</summary>
    private void TakeDown(Building b, BuildingDef def, Vector3 corner, int levels, Style style)
    {
        float bs = ChunkMesher.BlockSize;
        var origin = corner * bs;
        float hgt = levels + 0.9f;
        var world = _fog.World;
        float GroundAt(float x, float z)
        {
            int gx = (int)MathF.Floor(corner.X + x), gz = (int)MathF.Floor(corner.Z + z), gy = (int)corner.Y;
            for (int dy = 0; dy >= -2; dy--)
                if (!BlockInfo.IsSolid(world.Get(gx, gy + dy, gz)) && BlockInfo.IsSolid(world.Get(gx, gy + dy - 1, gz))) return dy;
            return 0f;
        }
        var mid = new Vector2(def.SizeX * 0.5f, def.SizeZ * 0.5f);
        uint seed = Hash((uint)b.Id * 40503u ^ (uint)_finishes);
        int k = 0;
        foreach (var at in BuildingDressing.PolesOf(def.SizeX, def.SizeZ, style))
        {
            if (_falls.Count >= MostFalls) break;
            k++;
            var outward = new Vector2(at.X - mid.X, at.Y - mid.Y);
            // Outward from the middle, the corners on the slant; a little each way so they do not fall in step.
            outward = outward.LengthSquared() > 1e-4f ? outward.Normalized() : Vector2.Right;
            float turn = (Rand(seed, k) - 0.5f) * 0.7f;
            outward = outward.Rotated(turn);
            float g = GroundAt(at.X, at.Y);
            var c = BuildingDressing.PoleColour(style, seed + (uint)k);
            float delay = 0.08f + Rand(seed, 50 + k) * 0.45f;
            var fall = new Fall
            {
                Foot = origin + new Vector3(at.X, g, at.Y) * bs,
                Out = new Vector3(outward.X, 0, outward.Y),
                Len = (hgt - g) * bs,
                Thick = BuildingDressing.PoleRadius(style) * 2f * bs,
                Born = _time + delay,
                Ground = origin.Y + g * bs,
                C = c,
            };
            _falls.Add(fall);
            _fallsMade++;
            // Its dust when it hits the ground, along its length.
            float hit = fall.Born + MathF.Sqrt(MathF.PI / PoleTip);
            for (int i = 1; i <= 3; i++)
                AddPuff(fall.Foot + fall.Out * (fall.Len * i / 3.5f) + new Vector3(0, 0.05f * bs, 0), new Vector3(0, 0.25f, 0) * bs, hit, 0.8f, 0.3f * bs, DustTan);
        }
        // The boards of each level drop.
        float off = BuildingDressing.ScaffoldOff;
        for (int y = 1; y <= levels; y++)
        {
            var c = BuildingDressing.BoardColour(style, seed + (uint)(100 + y));
            float h = y - 0.03f;
            var boards = new (Vector3 Centre, Vector3 Half)[]
            {
                (new Vector3(def.SizeX * 0.5f, h, -off), new Vector3(def.SizeX * 0.5f + off, 0.03f, 0.14f)),
                (new Vector3(def.SizeX * 0.5f, h, def.SizeZ + off), new Vector3(def.SizeX * 0.5f + off, 0.03f, 0.14f)),
                (new Vector3(-off, h, def.SizeZ * 0.5f), new Vector3(0.14f, 0.03f, def.SizeZ * 0.5f + off)),
                (new Vector3(def.SizeX + off, h, def.SizeZ * 0.5f), new Vector3(0.14f, 0.03f, def.SizeZ * 0.5f + off)),
            };
            foreach (var (centre, half) in boards)
            {
                if (_falls.Count >= MostFalls) break;
                k++;
                float g = GroundAt(centre.X, centre.Z);
                var fall = new Fall
                {
                    Foot = origin + centre * bs,
                    Half = half * bs,
                    Born = _time + 0.05f * y + Rand(seed, 80 + k) * 0.3f,
                    Ground = origin.Y + g * bs,
                    Spin = (Rand(seed, 90 + k) - 0.5f) * 0.5f,
                    C = c,
                    Board = true,
                };
                _falls.Add(fall);
                _fallsMade++;
                float drop = fall.Foot.Y - fall.Ground;
                float hit = fall.Born + MathF.Sqrt(2f * Math.Max(0.01f, drop) / Gravity);
                AddPuff(new Vector3(fall.Foot.X, fall.Ground + 0.05f * bs, fall.Foot.Z), new Vector3(0, 0.2f, 0) * bs, hit, 0.8f, 0.4f * bs, DustTan);
            }
        }
    }

    /// <summary>How fast a pole's lean quickens (radians a second, a second) as it goes over.</summary>
    private const float PoleTip = 7f;

    /// <summary>Metres a second, a second.</summary>
    private const float Gravity = 9.8f;

    /// <summary>Seconds a piece of scaffolding lies on the ground before it sinks away.</summary>
    private const float Lie = 0.9f, SinkAway = 0.5f;

    private void DrawFalls(float bs)
    {
        for (int i = _falls.Count - 1; i >= 0; i--)
        {
            var f = _falls[i];
            float a = _time - f.Born;
            if (f.Board)
            {
                float drop = f.Foot.Y - f.Ground;
                float landed = MathF.Sqrt(2f * Math.Max(0.01f, drop) / Gravity);
                if (a > landed + Lie + SinkAway) { _falls.RemoveAt(i); continue; }
                float fallen = a <= 0 ? 0 : Math.Min(drop, 0.5f * Gravity * a * a);
                float tilt = a <= 0 ? 0 : Math.Min(1f, a / landed) * f.Spin;
                float sink = a > landed + Lie ? (a - landed - Lie) / SinkAway : 0f;
                var half = f.Half * (1f - 0.9f * sink);
                var centre = new Vector3(f.Foot.X, f.Foot.Y - fallen + half.Y, f.Foot.Z);
                var basis = new Basis(Vector3.Up, tilt).Scaled(half * 2f);
                _solid.Add(new Transform3D(basis, centre), f.C);
                continue;
            }
            float tHit = MathF.Sqrt(MathF.PI / PoleTip);
            if (a > tHit + Lie + SinkAway) { _falls.RemoveAt(i); continue; }
            float angle = a <= 0 ? 0 : Math.Min(MathF.PI * 0.5f, 0.5f * PoleTip * a * a);
            // A little bounce as it lands.
            if (a > tHit && a < tHit + 0.25f) angle = MathF.PI * 0.5f - MathF.Sin((a - tHit) / 0.25f * MathF.PI) * 0.06f;
            float s = a > tHit + Lie ? 1f - (a - tHit - Lie) / SinkAway : 1f;
            var dir = Vector3.Up * MathF.Cos(angle) + f.Out * MathF.Sin(angle);
            var foot = f.Foot + new Vector3(0, f.Thick * 0.5f * MathF.Sin(angle), 0);
            Rod(_solid, foot, foot + dir * f.Len, f.Thick * Math.Max(0.1f, s), f.C);
        }
    }

    private void DrawFlares(float bs)
    {
        for (int i = _flares.Count - 1; i >= 0; i--)
        {
            var f = _flares[i];
            float a = _time - f.Born;
            float life = f.Tier ? 1.6f : 1.0f;
            if (a > life) { _flares.RemoveAt(i); continue; }
            float k = a / life;
            float fade = (1f - k) * (1f - k);
            // A ring of light going out round the top.
            float r = f.Radius * (0.7f + 1.1f * Smooth(Math.Min(1f, k * 1.6f)));
            int segs = 28;
            var ringC = (f.Tier ? Gold : WarmWhite) with { A = 0.85f * fade };
            for (int s = 0; s < segs; s++)
            {
                float ang = s * MathF.Tau / segs;
                var at = f.Top + new Vector3(MathF.Cos(ang) * r, 0.15f * bs * k, MathF.Sin(ang) * r);
                float len = MathF.Tau * r / segs * 1.1f;
                var basis = new Basis(Vector3.Up, -ang).Scaled(new Vector3(0.12f * bs, 0.05f * bs, len));
                _glow.Add(new Transform3D(basis, at), ringC);
            }
            if (!f.Tier) continue;
            // A column of light up off it, shooting up and narrowing as it fades (one inside another, so its edge is
            // soft), and a second ring going out along the ground.
            float w = f.Radius * 1.5f * (1f - 0.75f * k);
            float h = (5f + 14f * Smooth(Math.Min(1f, k * 2.5f))) * bs;
            for (int layer = 0; layer < 3; layer++)
            {
                float lw = w * (1f - 0.3f * layer);
                float lh = h * (1f + 0.08f * layer);
                var lc = (layer == 2 ? WarmWhite : Gold) with { A = (0.14f + 0.1f * layer) * fade };
                _beam.Add(new Transform3D(Basis.FromScale(new Vector3(lw, lh, lw)), f.Top + new Vector3(0, lh * 0.5f - 0.6f * bs, 0)), lc);
            }
            float gr = f.Radius * (1f + 1.6f * Smooth(k));
            for (int s = 0; s < segs; s++)
            {
                float ang = s * MathF.Tau / segs;
                var at = f.Base + new Vector3(MathF.Cos(ang) * gr, 0.08f * bs, MathF.Sin(ang) * gr);
                float len = MathF.Tau * gr / segs * 1.1f;
                var basis = new Basis(Vector3.Up, -ang).Scaled(new Vector3(0.18f * bs, 0.04f * bs, len));
                _glow.Add(new Transform3D(basis, at), f.Team.Lerp(Gold, 0.4f) with { A = 0.7f * fade });
            }
        }
    }

    // --- Sparks, chips and dust -----------------------------------------------------------------

    private void AddSpark(Vector3 at, Vector3 vel, float born, float life, float size, Color c, bool solid, float fall = 1f)
    {
        if (_sparks.Count >= MostSparks) return;
        _sparks.Add(new Spark { At = at, Vel = vel, Born = born, Life = life, Size = size, C = c, Solid = solid, Fall = fall });
    }

    private void AddPuff(Vector3 at, Vector3 vel, float born, float life, float size, Color c)
    {
        if (_puffs.Count >= MostPuffs) return;
        _puffs.Add(new Puff { At = at, Vel = vel, Born = born, Life = life, Size = size, C = c });
    }

    private void DrawSparks(float delta)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var s = _sparks[i];
            float a = _time - s.Born;
            if (a > s.Life) { _sparks.RemoveAt(i); continue; }
            if (a < 0) continue;
            var p = s.At + s.Vel * a + new Vector3(0, -0.5f * Gravity * s.Fall * a * a, 0);
            float k = a / s.Life;
            if (s.Solid)
            {
                // A chip lies where it lands.
                float floor = s.At.Y - 0.1f;
                if (p.Y < floor) p.Y = floor;
                _solid.Add(new Transform3D(new Basis(new Vector3(1, 1, 0).Normalized(), a * 9f).Scaled(Vector3.One * s.Size * (1f - 0.5f * k)), p), s.C);
            }
            else
            {
                float twinkle = 0.75f + 0.25f * MathF.Sin(a * 30f + i);
                _glow.Add(new Transform3D(Basis.FromScale(Vector3.One * s.Size * (1f - 0.6f * k)), p), s.C with { A = (1f - k) * twinkle });
            }
        }
    }

    private void DrawPuffs()
    {
        for (int i = _puffs.Count - 1; i >= 0; i--)
        {
            var p = _puffs[i];
            float a = _time - p.Born;
            if (a > p.Life) { _puffs.RemoveAt(i); continue; }
            if (a < 0) continue;
            float k = a / p.Life;
            var at = p.At + p.Vel * (a * (1f - 0.5f * k)) + new Vector3(0, 0.15f * a, 0);
            float size = p.Size * (1f + 1.6f * k);
            float alpha = 0.55f * MathF.Pow(1f - k, 1.5f);
            _dust.Add(new Transform3D(new Basis(Vector3.Up, i * 0.7f).Scaled(Vector3.One * size), at), p.C with { A = alpha });
        }
    }

    // --- Helpers --------------------------------------------------------------------------------

    /// <summary>A rod from a to b, <paramref name="thick"/> metres across, as a stretched box.</summary>
    private static void Rod(Pieces into, Vector3 a, Vector3 b, float thick, Color c)
    {
        var d = b - a;
        float len = d.Length();
        if (len < 1e-4f) return;
        var y = d / len;
        var x = Math.Abs(y.Y) < 0.95f ? y.Cross(Vector3.Up).Normalized() : y.Cross(Vector3.Right).Normalized();
        var z = x.Cross(y);
        into.Add(new Transform3D(new Basis(x * thick, y * len, z * thick), (a + b) * 0.5f), c);
    }

    private static float Smooth(float t) { t = Math.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }

    private static uint Hash(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
        return x;
    }

    private static float Rand(uint seed, int k) => (Hash(seed ^ (uint)(k * 0x9E3779B9u)) & 0xFFFFFF) / (float)0x1000000;
}
