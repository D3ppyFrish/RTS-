using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Meshing;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Draws ground and buildings that are falling (see <see cref="PhysicsSystem"/>): each moving piece where the
/// core says, a whole piece tipping a little as it drops and fragments of a piece that broke tumbling as they
/// fly, a cloud of dust where a piece comes down (a bigger one where it breaks apart), and a splash where it
/// comes down in water. Building blocks (and rubble) in a piece keep the fine detail they are drawn with
/// standing (see <see cref="StructureDetail"/>), so a wall comes down with its battlements and a house with
/// its windows, and where such a piece lands it throws out chips of what it was made of. A felled tree
/// swings down about its stump, faster as it goes, and throws up dust and leaves where it lands. A piece's
/// ground looks as it did standing (see <see cref="TerrainMaterials.Piece"/>): with half-size ground (see
/// <see cref="ChunkRenderer.UseFineTerrain"/>) in half-size blocks, lowered steps and all, and chunks of that
/// size crumble off it as it falls and fly from where it lands. The tipping, crumbling, dust, chips and
/// splashes are only for show: where every block ends up is the core's call (the rules' pieces are whole
/// blocks), and the rubble it leaves is drawn with the terrain.
///
/// A piece of a building is drawn as that piece of the building stood (see <see cref="PieceSource"/> and the
/// homes of its blocks): of one drawn as its sculpted model, the model's own share of those blocks, with the
/// broken ends and insides the break laid open (see <see cref="BuildingModels.Parts"/>). A tower, a stretch of
/// wall or a chimney going over (see <see cref="TopplingSection"/>) turns whole about its foot, and the pieces it
/// breaks into where it meets the ground go on turning the way it went.
/// </summary>
public partial class FallingRenderer : Node3D
{
    private const float Bs = ChunkMesher.BlockSize;
    /// <summary>Most a piece tips over as it falls, in radians.</summary>
    private const float MaxTip = 0.35f;
    private const float DustSeconds = 1.6f;

    /// <summary>How long a chunk shed from a falling piece lasts, and the most such chunks (particles) in the air at once.</summary>
    private const float CrumbSeconds = 0.7f;
    private const int MaxCrumbs = 1200;
    /// <summary>Most places on a piece's surface chunks come off.</summary>
    private const int MaxCrumbPoints = 200;
    /// <summary>How long a chunk thrown out where a piece landed lasts.</summary>
    private const float ChunkSeconds = 0.9f;

    private static readonly Color Dust = new(0.5f, 0.44f, 0.37f);
    private static readonly Color Spray = new(0.75f, 0.87f, 1f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Material _pieceMaterial = null!;
    private Material _treeMaterial = null!;
    /// <summary>For pieces of a sculpted building: its skin, drawn from both sides (see <see cref="TerrainMaterials.Broken"/>).</summary>
    private Material _skinMaterial = null!;
    private StandardMaterial3D _particleMaterial = null!;
    private StandardMaterial3D _chipMaterial = null!;
    private Material _crumbMaterial = null!;
    private Curve _shrink = null!;
    private int _crumbs;
    private readonly Dictionary<Node3D, int> _crumbSizes = new();
    private readonly Dictionary<int, Piece> _pieces = new();
    private readonly Dictionary<int, Tree> _trees = new();
    private readonly List<Stump> _stumps = new();

    /// <summary>
    /// A falling tree as drawn: its node and, if an axe brought it down, the cut it broke at, its trunk's half-width
    /// there (blocks) and whether the last of the wood has torn yet.
    /// </summary>
    private sealed class Tree
    {
        public MeshInstance3D Node = null!;
        public TreeCuts.Notch? Cut;
        public float Reach;
        public bool Torn;
    }

    /// <summary>
    /// The stump a felled tree left: its node, the lowest level of its trunk, its cut and the tick the tree went
    /// over; and once something is put where it stands, how long it has left (see <see cref="Lingers"/>).
    /// </summary>
    private sealed class Stump
    {
        public MeshInstance3D Node = null!;
        public int Low;
        public TreeCuts.Notch Cut = null!;
        public long Since;
        public float Left = -1f;
        public int Frames;
    }

    /// <summary>
    /// How long a tree that has landed, and a stump its logs landed on, are still drawn (seconds, and frames at
    /// least): the logs are drawn by their chunk, which is drawn again a frame or a few after they land, and for
    /// that long there would be nothing where the tree came down. The dust of the landing goes up over the change.
    /// </summary>
    private const float Lingers = 0.1f;
    private const int LingerFrames = 3;

    /// <summary>Trees that have landed, drawn a moment longer where they came down.</summary>
    private readonly List<(MeshInstance3D Node, float Left, int Frames)> _landed = new();

    /// <summary>How long a stump stands once its tree is down, and how long it takes to sink into the ground after (seconds of the match).</summary>
    private const float StumpStands = 8f, StumpSinks = 2.5f;

    /// <summary>How far over a felled tree is (0 to 1 of its fall) when the last of the wood tears and its butt drops off the stump.</summary>
    private const float TearsAt = 0.7f;

    /// <summary>
    /// A falling piece as drawn: its node, the middle of its blocks where they stood (blocks; it is drawn as they
    /// stood) and where the rules had them when it started, the way it tips, the colours of its chips (of its
    /// building blocks) and of its ground, and the emitter of the chunks that crumble off it, if it has one.
    /// </summary>
    private sealed record Piece(MeshInstance3D Node, Vector3 Centre, Vector3 Now, Vector3 Axis, Color[] Chips, Color[] Ground, CpuParticles3D? Crumbs);
    /// <summary>Pieces going over (see <see cref="TopplingSection"/>), by their id.</summary>
    private readonly Dictionary<int, Piece> _toppling = new();
    /// <summary>Pieces that broke up as they landed this frame's ticks: their fragments are drawn at once, so they are not kept a moment as the rest are.</summary>
    private readonly HashSet<int> _broke = new();
    /// <summary>Pieces that have landed, drawn a moment longer where they came down (as felled trees are: see <see cref="Lingers"/>).</summary>
    private readonly List<(Node3D Node, float Left, int Frames)> _landedPieces = new();
    private readonly HashSet<int> _live = new();
    private readonly List<int> _gone = new();
    private readonly List<(Node3D Node, float Left)> _effects = new();

    /// <summary>Dust clouds and splashes started so far (for the UI tests).</summary>
    public int Effects { get; private set; }

    public void Init(Simulation sim, FogOfWar fog, TerrainMaterials terrain)
    {
        _sim = sim;
        _fog = fog;
        _treeMaterial = terrain.Opaque;
        _skinMaterial = terrain.Broken;
        _pieceMaterial = terrain.Piece;
        _crumbMaterial = terrain.Chunk;
        _chipMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.95f,
        };
        // A chunk that has come off keeps its size, then shrinks to nothing as it falls.
        _shrink = new Curve();
        _shrink.AddPoint(new Vector2(0f, 1f));
        _shrink.AddPoint(new Vector2(0.65f, 0.85f));
        _shrink.AddPoint(new Vector2(1f, 0f));
        _particleMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
    }

    /// <summary>
    /// The dust, the chips and the fire of what comes down are the combat renderer's (<c>CombatRenderer.Collapse.cs</c>):
    /// it is told of each landing here, with the colours of the piece as it was drawn.
    /// </summary>
    public void Follow(CombatRenderer effects) => _collapse = effects;

    private CombatRenderer? _collapse;

    /// <summary>What drawing the falling pieces costs a frame, for <c>print</c> (<c>falling_ms</c>, <c>falling_worst_ms</c>).</summary>
    public FrameCost Cost { get; } = new();

    /// <summary>After each tick: dust, chips and splashes where sections came down.</summary>
    public void AfterTick()
    {
        Cost.Begin();
        TakeLandings();
        Cost.End(frameDone: false);
    }

    private void TakeLandings()
    {
        foreach (var l in _sim.Physics.Landings)
        {
            if (l.Broke) _broke.Add(l.Section);
            if (!_fog.Sees(l.X, l.Z)) continue;
            var at = new Vector3(l.X + 0.5f, l.Y + 0.5f, l.Z + 0.5f) * Bs;
            float spread = Mathf.Clamp(Mathf.Sqrt(l.Blocks) * 0.5f, 0.5f, 4f) * Bs;
            _pieces.TryGetValue(l.Section, out var piece);
            if (_collapse != null)
            {
                _collapse.Landed(l, piece is { Chips.Length: > 0 } ? piece.Chips : null);
                Effects++;
            }
            else
            {
                Burst(at, spread, Dust, Mathf.Clamp(l.Blocks * 6, 32, 200), 1.6f);
                if (l.Broke) Burst(at, spread * 1.5f, Dust, Mathf.Clamp(l.Blocks * 4, 32, 160), 2.4f);
                if (l.Splash) Burst(at, spread, Spray, Mathf.Clamp(l.Blocks * 4, 20, 100), 3f);
                if (piece is { Chips.Length: > 0 })
                    Chips(at, spread, piece.Chips, Mathf.Clamp(l.Blocks * (l.Broke ? 12 : 4), 16, 240), l.Broke ? 4.5f : 2.5f);
            }
            if (l.Section == 0) // a felled tree: leaves and twigs fly
                Chips(at, spread, TreeChips, Mathf.Clamp(l.Blocks * 10, 24, 80), 2.5f);
            if (piece is { Ground.Length: > 0 } && ChunkRenderer.UseFineTerrain)
                Chunks(at, spread, piece.Ground, Mathf.Clamp(l.Blocks * (l.Broke ? 2 : 1), 4, 90), l.Broke ? 3.6f : 2.2f);
        }
        _collapse?.CollapseTick();
    }

    private static readonly Color[] TreeChips =
    {
        ChunkMesher.PaletteColor(StructurePalette.LeafA), ChunkMesher.PaletteColor(StructurePalette.LeafC),
        ChunkMesher.PaletteColor(StructurePalette.BarkA),
    };

    /// <summary>
    /// Each frame: falling pieces where they are, between the last two ticks. <paramref name="pace"/> is how
    /// fast the game runs (0 paused, 1 as normal): chunks come off a piece no faster than it falls.
    /// </summary>
    public void UpdateFrame(float alpha, float delta, float pace = 1f)
    {
        Cost.Begin();
        DrawFrame(alpha, delta, pace);
        Cost.End();
    }

    private void DrawFrame(float alpha, float delta, float pace)
    {
        UpdateTrees(alpha, delta);
        UpdateToppling(alpha);
        _live.Clear();
        foreach (var s in _sim.Physics.Falling)
        {
            _live.Add(s.Id);
            if (!_pieces.TryGetValue(s.Id, out var piece))
            {
                piece = Build(s.Blocks, s.From, s.Id, s.Generation);
                _pieces[s.Id] = piece;
            }
            const float sub = PhysicsSystem.SubSteps;
            var moved = new Vector3(
                Mathf.Lerp(s.PrevX, s.PosX, alpha) / sub,
                Mathf.Lerp(s.PrevY, s.PosY, alpha) / sub,
                Mathf.Lerp(s.PrevZ, s.PosZ, alpha) / sub);
            // One that has not let go yet (it goes a moment after what it leant on: see FallingSection.Started) hangs as it was.
            float age = Mathf.Max(0f, _sim.Tick - s.Started + alpha);
            Basis basis;
            if (s.TiltX != 0 || s.TiltZ != 0)
            {
                // A piece of something that went over: as far round as that had got, and on round the way it was
                // going. What it broke from was drawn a tick behind the rules, as everything that moves is, so
                // its pieces take up there: in their first tick they come from where it had them to where the
                // rules start them, at the speed its turning gave them.
                float turn = (s.Tilt + s.TiltRate * (age - 1f)) * (Mathf.Pi / 2 / PhysicsSystem.FullTurn);
                basis = new Basis(new Vector3(s.TiltZ, 0, -s.TiltX), turn);
                if (s.Generation == 1 && age < 1f) moved -= new Vector3(s.VelX, s.VelY, s.VelZ) * ((1f - age) / sub);
                // And a spin of its own, each piece a little differently.
                float spin = Mathf.Max(0f, age - 1f) * 0.045f * (Math.Abs(s.Id * 7) % 5 - 2);
                if (spin != 0f) basis = new Basis(piece.Axis, spin) * basis;
            }
            else
            {
                // A whole piece tips a little as it drops; fragments flying apart tumble, faster the smaller they are.
                float tip = s.Generation == 0
                    ? Mathf.Min(age * 0.04f, MaxTip)
                    : age * 0.25f * s.Generation / Mathf.Sqrt(s.Blocks.Count);
                var axis = s.VelX != 0 || s.VelZ != 0 ? new Vector3(s.VelZ, 0, -s.VelX).Normalized() : piece.Axis;
                if (s.Generation == 0) axis = piece.Axis;
                basis = new Basis(axis, tip);
            }
            // Turned about its middle as it stood, and that middle put where the rules have the piece.
            var origin = (piece.Now + moved) * Bs - basis * (piece.Centre * Bs);
            piece.Node.Transform = new Transform3D(basis, origin);
            piece.Node.Visible = _fog.Sees((int)(piece.Now.X + moved.X), (int)(piece.Now.Z + moved.Z));
            if (piece.Crumbs is { } crumbs && !Mathf.IsEqualApprox((float)crumbs.SpeedScale, pace)) crumbs.SpeedScale = pace;
        }
        ChunkRenderer.ForgetTaken(); // what has started to fall is drawn now
        _gone.Clear();
        foreach (var id in _pieces.Keys)
            if (!_live.Contains(id)) _gone.Add(id);
        foreach (int id in _gone)
        {
            var gone = _pieces[id];
            if (gone.Crumbs != null) LetCrumblesFall(gone.Crumbs, gone.Node.Visible);
            // Landed: it lies where it came down until the rubble it left is drawn. One that broke up is its fragments now.
            if (gone.Node.Visible && !_broke.Contains(id)) _landedPieces.Add((gone.Node, Lingers, LingerFrames));
            else gone.Node.QueueFree();
            _pieces.Remove(id);
        }
        _broke.Clear();
        for (int k = _landedPieces.Count - 1; k >= 0; k--)
        {
            var (node, left, frames) = _landedPieces[k];
            if (left > 0 || frames > 0)
            {
                _landedPieces[k] = (node, left - delta, frames - 1);
                continue;
            }
            node.QueueFree();
            _landedPieces.RemoveAt(k);
        }
        for (int k = _effects.Count - 1; k >= 0; k--)
        {
            var (node, left) = _effects[k];
            left -= delta;
            if (left > 0)
            {
                _effects[k] = (node, left);
                continue;
            }
            if (_crumbSizes.Remove(node, out int size)) _crumbs -= size;
            node.QueueFree();
            _effects.RemoveAt(k);
        }
    }

    /// <summary>
    /// Pieces going over (a tower, a stretch of wall folding in, a chimney) turn about the line along their foot on
    /// the side they fall to, as far round as the rules have them. When one meets the ground it is gone, and the
    /// pieces it broke into are drawn from where it was (see <see cref="UpdateFrame"/>).
    /// </summary>
    private void UpdateToppling(float alpha)
    {
        _live.Clear();
        foreach (var t in _sim.Physics.Toppling)
        {
            _live.Add(t.Id);
            if (!_toppling.TryGetValue(t.Id, out var piece)) _toppling[t.Id] = piece = Build(t.Blocks, t.From, -t.Id, 0);
            float turn = Mathf.Lerp(t.PrevTurn, t.Turn, alpha) * (Mathf.Pi / 2 / PhysicsSystem.FullTurn);
            var basis = new Basis(new Vector3(t.DirZ, 0, -t.DirX), turn);
            var hinge = new Vector3(t.DirX != 0 ? t.Plane : 0, t.Level, t.DirZ != 0 ? t.Plane : 0) * Bs;
            piece.Node.Transform = new Transform3D(basis, hinge - basis * hinge);
            piece.Node.Visible = _fog.Sees((int)piece.Centre.X, (int)piece.Centre.Z);
        }
        if (_toppling.Count == _live.Count) return;
        _gone.Clear();
        foreach (var id in _toppling.Keys)
            if (!_live.Contains(id)) _gone.Add(id);
        foreach (int id in _gone)
        {
            _toppling[id].Node.QueueFree();
            _toppling.Remove(id);
        }
    }

    /// <summary>Pieces going over drawn now (for the UI tests).</summary>
    public int TopplingDrawn => _toppling.Count;

    /// <summary>
    /// Felled trees swing down away from whoever cut them, over <see cref="PhysicsSystem.TreeFallTicks"/> ticks:
    /// slowly at first, then faster, as a tree does. One an axe went through (see <see cref="TreeCuts"/>) breaks at
    /// its cut: it goes over on the last of the wood across from the cut, at the height the axe landed, until that
    /// tears and its butt drops off the stump, which is left standing (see <see cref="UpdateStumps"/>). Any other
    /// turns whole about the edge of its foot.
    /// </summary>
    private void UpdateTrees(float alpha, float delta)
    {
        _live.Clear();
        foreach (var t in _sim.Physics.FallingTrees)
        {
            _live.Add(t.Id);
            if (!_trees.TryGetValue(t.Id, out var tree))
            {
                // The last stroke went through: it falls with its cut in it.
                var cut = TreeCuts.Felled(_sim.World, t.X, t.Z);
                if (!LowPoly) cut = null;
                Mesh? mesh = LowPoly ? LowPolyTree(t.Blocks, cut) : null;
                if (mesh == null)
                {
                    cut = null;
                    var st = new SurfaceTool();
                    st.Begin(Mesh.PrimitiveType.Triangles);
                    AddDetail(st, t.Blocks, terrain: true);
                    mesh = st.Commit();
                }
                // Drawn with the terrain's own material, so it looks as it did standing.
                tree = new Tree { Node = new MeshInstance3D { Mesh = mesh, MaterialOverride = _treeMaterial }, Cut = cut };
                AddChild(tree.Node);
                _trees[t.Id] = tree;
                if (cut != null) tree.Reach = LeaveStump(t, cut);
            }
            var node = tree.Node;
            float p = Mathf.Clamp((_sim.Tick - t.Started + alpha) / PhysicsSystem.TreeFallTicks, 0f, 1f);
            var basis = new Basis(new Vector3(t.DirZ, 0, -t.DirX), Mathf.Pi / 2 * p * p);
            node.Visible = _fog.Sees(t.X, t.Z);
            if (tree.Cut is { } c)
            {
                float reach = tree.Reach;
                var hinge = new Vector3(c.CentreX + t.DirX * reach * 0.85f, c.Apex, c.CentreZ + t.DirZ * reach * 0.85f) * Bs;
                float torn = Mathf.Clamp((p - TearsAt) / (1f - TearsAt), 0f, 1f);
                torn *= torn;
                // Off the stump: clear of its far edge, and down until the trunk lies on the ground.
                float clear = 0.15f * reach + 0.12f, drop = Mathf.Max(0f, c.Apex - 0.15f * reach - t.BaseY - 0.05f);
                var moved = new Vector3(t.DirX * clear, -drop, t.DirZ * clear) * (torn * Bs);
                node.Transform = new Transform3D(basis, hinge - basis * hinge + moved);
                if (p >= TearsAt && !tree.Torn)
                {
                    tree.Torn = true;
                    if (node.Visible) Chips(hinge, reach * Bs * 0.7f, TornChips, 16, 2.4f, counted: false);
                }
                continue;
            }
            // Turns about the edge of the stump's foot on the side it falls to.
            var pivot = new Vector3(t.X + 0.5f + t.DirX * 0.4f, t.BaseY, t.Z + 0.5f + t.DirZ * 0.4f) * Bs;
            node.Transform = new Transform3D(basis, pivot - basis * pivot);
        }
        _gone.Clear();
        foreach (var id in _trees.Keys)
            if (!_live.Contains(id)) _gone.Add(id);
        foreach (int id in _gone)
        {
            // Landed: it lies where it came down until its logs are drawn.
            _landed.Add((_trees[id].Node, Lingers, LingerFrames));
            _trees.Remove(id);
        }
        for (int k = _landed.Count - 1; k >= 0; k--)
        {
            var (node, left, frames) = _landed[k];
            if (left > 0 || frames > 0)
            {
                _landed[k] = (node, left - delta, frames - 1);
                continue;
            }
            node.QueueFree();
            _landed.RemoveAt(k);
        }
        UpdateStumps(alpha, delta);
        TreeCuts.Sweep(_sim.World);
    }

    private static readonly Color[] TornChips =
    {
        ChunkMesher.PaletteColor(StructurePalette.Heartwood), ChunkMesher.PaletteColor(StructurePalette.Heartwood) * 1.12f,
        ChunkMesher.PaletteColor(StructurePalette.BarkA),
    };

    /// <summary>Falling trees and pieces drawn in the low-poly look, as the chunks draw what stands (see <see cref="LowPolyPieces"/>).</summary>
    private static bool LowPoly => ChunkRenderer.LowPoly && LowPolyFoliage.On;

    /// <summary>
    /// A felled tree's trunk and crown as the low-poly chunks drew it standing, or null if it has none. One that
    /// broke at its cut (<paramref name="cut"/>) is drawn from there up: the rest is its stump.
    /// </summary>
    // Triangles on their way to a mesh: the same lists every time (a new one is a fifth of a megabyte, and a
    // building blown apart is hundreds of pieces in one frame).
    private readonly LowPolyMesher.Triangles _plain = new(), _marked = new();
    // Which blocks of a model a piece is made of, all false between one piece and the next.
    private bool[] _has = System.Array.Empty<bool>();

    /// <summary>The two lists a mesh is gathered in, emptied.</summary>
    private (LowPolyMesher.Triangles Plain, LowPolyMesher.Triangles Marked) Scratch()
    {
        _plain.Clear();
        _marked.Clear();
        return (_plain, _marked);
    }

    private ArrayMesh? LowPolyTree(IReadOnlyList<SectionBlock> blocks, TreeCuts.Notch? cut)
    {
        var inTree = new Dictionary<(int, int, int), BlockType>();
        foreach (var b in blocks) inTree[(b.X, b.Y, b.Z)] = b.Block;
        var (plain, marked) = Scratch();
        LowPolyPieces.Build(inTree, plain, marked, part: LowPolyFoliage.CutPart.Fallen, broken: cut);
        return LowPolyPieces.ToMesh(plain, marked, _treeMaterial);
    }

    /// <summary>
    /// Stands the stump of a tree that broke at its cut where the tree stood: its trunk up to the cut, the pale
    /// wood of the cut and of the break on top, with the splinters the tearing left. Nothing of the game's: the
    /// rules took the whole tree. The trunk's half-width (blocks).
    /// </summary>
    private float LeaveStump(FallingTree t, TreeCuts.Notch cut)
    {
        var inStump = new Dictionary<(int, int, int), BlockType>();
        var wood = BlockType.Wood;
        int low = int.MaxValue;
        foreach (var b in t.Blocks)
        {
            // A level more than is drawn: the top of the stump is cut out of a block with trunk over it.
            if (!BlockInfo.IsTrunk(b.Block) || b.Y > cut.High + 1) continue;
            if (b.X < cut.X0 || b.X >= cut.X0 + cut.Size || b.Z < cut.Z0 || b.Z >= cut.Z0 + cut.Size) continue;
            inStump[(b.X, b.Y, b.Z)] = wood = b.Block;
            low = Math.Min(low, b.Y);
        }
        float reach = LowPolyFoliage.HalfWidth(cut, wood);
        if (inStump.Count == 0) return reach;
        var (plain, marked) = Scratch();
        LowPolyPieces.Build(inStump, plain, marked, part: LowPolyFoliage.CutPart.Stump, broken: cut);
        if (LowPolyPieces.ToMesh(plain, marked, _treeMaterial) is not { } mesh) return reach;
        var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = _treeMaterial };
        AddChild(node);
        _stumps.Add(new Stump { Node = node, Low = low, Cut = cut, Since = t.Started });
        Stumps++;
        return reach;
    }

    /// <summary>Stumps left by felled trees so far, and those standing now (for the UI tests).</summary>
    public int Stumps { get; private set; }
    public int StumpsStanding => _stumps.Count;

    /// <summary>
    /// Stumps stand <see cref="StumpStands"/> seconds after their tree is down, then sink into the ground and are
    /// gone; one goes as soon as something is put where it stands: the tree's own logs (a thick trunk's lie back
    /// across where it stood), a building, a sapling, earth.
    /// </summary>
    private void UpdateStumps(float alpha, float delta)
    {
        for (int k = _stumps.Count - 1; k >= 0; k--)
        {
            var s = _stumps[k];
            var c = s.Cut;
            float age = (_sim.Tick - s.Since + alpha - PhysicsSystem.TreeFallTicks) / Simulation.TicksPerSecond;
            bool gone = age >= StumpStands + StumpSinks || _sim.Tick < s.Since;
            if (s.Left < 0)
            {
                bool taken = false;
                for (int y = s.Low; y <= c.High && !taken; y++)
                for (int z = c.Z0; z < c.Z0 + c.Size && !taken; z++)
                for (int x = c.X0; x < c.X0 + c.Size && !taken; x++)
                    taken = BlockInfo.IsSolid(_sim.World.Get(x, y, z));
                if (taken) (s.Left, s.Frames) = (Lingers, LingerFrames);
            }
            else if (s.Left > 0 || s.Frames > 0) (s.Left, s.Frames) = (Mathf.Max(0f, s.Left - delta), s.Frames - 1);
            else gone = true;
            if (gone)
            {
                s.Node.QueueFree();
                _stumps.RemoveAt(k);
                continue;
            }
            float sunk = Mathf.SmoothStep(0f, 1f, Mathf.Clamp((age - StumpStands) / StumpSinks, 0f, 1f));
            // Down by its own height, splinters and all.
            s.Node.Position = new Vector3(0, -sunk * (c.Apex + 0.5f - s.Low) * Bs, 0);
            s.Node.Visible = _fog.Sees(c.X0, c.Z0);
        }
    }

    /// <summary>
    /// A mesh of a piece's blocks where they stood (their homes), showing only faces not against another block of
    /// it: ground as it was drawn standing (in half-size blocks with half-size ground, a lowered step still
    /// lowered), fine detail for building blocks and rubble, worked out from the piece alone, so where it broke
    /// away its insides show. Blocks of a building drawn as its sculpted model (<paramref name="from"/>) are the
    /// model's own share of them instead. A piece also gets an emitter of the chunks that crumble off its
    /// surface as it falls (with half-size ground).
    /// </summary>
    private Piece Build(IReadOnlyList<SectionBlock> all, PieceSource? from, int id, int generation)
    {
        var inPiece = new Dictionary<(int, int, int), BlockType>();
        Vector3 centre = Vector3.Zero, now = Vector3.Zero;
        var parts = from != null ? BuildingModels.PartsOf(_sim, from) : null;
        bool[]? has = null;
        List<int>? skinned = null;
        var blocks = new List<SectionBlock>(all.Count);
        foreach (var b in all)
        {
            centre += new Vector3(b.HomeX + 0.5f, b.HomeY + 0.5f, b.HomeZ + 0.5f);
            now += new Vector3(b.X + 0.5f, b.Y + 0.5f, b.Z + 0.5f);
            // Its share of the model, if it is the block the building had there.
            if (parts != null && parts.At(b.HomeX - from!.X, b.HomeY - from.Y, b.HomeZ - from.Z) is var k and >= 0 && parts.Shape.Blocks[k].Block == b.Block)
            {
                if (has == null)
                {
                    if (_has.Length < parts.Blocks) _has = new bool[parts.Blocks];
                    has = _has;
                }
                has[k] = true;
                (skinned ??= new List<int>()).Add(k);
                continue;
            }
            inPiece[(b.HomeX, b.HomeY, b.HomeZ)] = b.Block;
            blocks.Add(new SectionBlock(b.HomeX, b.HomeY, b.HomeZ, b.Block));
        }
        centre /= all.Count;
        now /= all.Count;
        MeshInstance3D? skin = null;
        var skinChips = new List<Color>();
        if (skinned != null)
        {
            var (triangles, none) = Scratch();
            parts!.Add(triangles, from!.Owner >= 0 ? UnitRenderer.TeamColors[from.Owner & 7] : new Color(0.55f, 0.5f, 0.45f), has!, skinned);
            foreach (int k in skinned) has![k] = false; // the list is kept for the next piece
            // From the building's corner to the world's, as the rest of a piece is.
            var corner = new Vector3(from.X, from.Y, from.Z) * Bs;
            var placed = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(triangles.Vertices);
            for (int i = 0; i < placed.Length; i++) placed[i] += corner;
            if (LowPolyPieces.ToMesh(triangles, none, _skinMaterial) is { } skinMesh)
                skin = new MeshInstance3D { Mesh = skinMesh, MaterialOverride = _skinMaterial };
            // Its chips: what it is made of, a few of its blocks' own colours.
            for (int i = 0; i < skinned.Count && skinChips.Count < 3; i += Math.Max(1, skinned.Count / 3))
                if (!skinChips.Contains(parts.ToneOf(skinned[i]))) skinChips.Add(parts.ToneOf(skinned[i]));
            SkinPieces++;
        }

        bool half = ChunkRenderer.UseFineTerrain;
        bool low = LowPoly && !half;
        // In the low-poly look, ground, trees and low-poly building blocks are drawn as they stood, in a mesh of
        // their own with the terrain's material; only the rest keeps its fine voxels.
        MeshInstance3D? lowNode = null;
        IReadOnlyList<SectionBlock> voxelBlocks = blocks;
        var lowChips = new List<Color>();
        if (low && inPiece.Count > 0)
        {
            var (plain, marked) = Scratch();
            LowPolyPieces.Rocks(inPiece, plain);
            LowPolyPieces.Build(inPiece, plain, marked);
            if (LowPolyPieces.ToMesh(plain, marked, _treeMaterial) is { } lowMesh)
                lowNode = new MeshInstance3D { Mesh = lowMesh, MaterialOverride = _treeMaterial };
            var rest = new List<SectionBlock>();
            foreach (var b in blocks)
            {
                if (!LowPolyPieces.Draws(b.Block)) rest.Add(b);
                else if (StructureDetail.IsDetailed(b.Block) && lowChips.Count < 3 && !lowChips.Contains(ChunkMesher.ColorOf(b.Block)))
                    lowChips.Add(ChunkMesher.ColorOf(b.Block));
            }
            voxelBlocks = rest;
        }
        // The steps of its ground that were lowered as it broke off (a piece that broke from another in the
        // air is whole blocks: it has just been knocked about).
        Dictionary<(int, int, int), int>? cut = null;
        if (half && generation == 0)
            foreach (var b in blocks)
                if (ChunkRenderer.LoweredWhenTaken(b.X, b.Y, b.Z) is var c and not 0)
                    (cut ??= new())[(b.X, b.Y, b.Z)] = c;
        // Is half-size block (hx, hy, hz) part of the piece?
        bool Has(int hx, int hy, int hz)
        {
            // An arithmetic shift is a floor division, which a half-size block's whole block needs below zero.
            var block = (hx >> 1, hy >> 1, hz >> 1);
            if (!inPiece.ContainsKey(block)) return false;
            return (hy & 1) == 0 || cut == null || !cut.TryGetValue(block, out int c) || (c & (1 << ((hx & 1) | (hz & 1) << 1))) == 0;
        }

        var surface = half ? new List<(Vector3 At, Vector3 Out, Color Colour)>() : null;
        var ground = new Dictionary<Color, int>();
        // A piece that is all a model's own share has nothing in fine voxels or blocks to make.
        var st = blocks.Count > 0 ? new SurfaceTool() : null;
        var chips = Array.Empty<Color>();
        if (st != null)
        {
            st.Begin(Mesh.PrimitiveType.Triangles);
            st.SetUV(Vector2.Zero); // fine voxels are an eighth of a block
            chips = AddDetail(st, voxelBlocks, terrain: true);
        }
        // Nothing left in fine voxels or blocks: the low-poly mesh is the whole piece.
        bool anyVoxels = !low || chips.Length > 0;
        if (chips.Length == 0 && lowChips.Count > 0) chips = lowChips.ToArray();
        if (chips.Length == 0 && skinChips.Count > 0) chips = skinChips.ToArray();
        // The ground is in half-size blocks (see TerrainMaterials: marked in the UV), or in whole ones.
        st?.SetUV(new Vector2(half ? 1f : 0f, 0f));
        foreach (var b in blocks)
        {
            var colour = ChunkMesher.ColorOf(b.Block);
            bool detailed = StructureDetail.IsDetailed(b.Block);
            if (!detailed) ground[colour] = ground.GetValueOrDefault(colour) + 1;
            for (int f = 0; f < 6; f++)
            {
                var n = Normals[f];
                if (inPiece.ContainsKey((b.X + (int)n.X, b.Y + (int)n.Y, b.Z + (int)n.Z))) continue;
                surface?.Add((new Vector3(b.X + 0.5f, b.Y + 0.5f, b.Z + 0.5f) + n * 0.5f, n, colour));
                if (!detailed && !half && !low) AddFace(st!, new Vector3(b.X, b.Y, b.Z), f, Shaded(b.Block, f));
            }
            if (detailed || !half) continue;
            for (int k = 0; k < 8; k++)
            {
                int hx = 2 * b.X + (k & 1), hy = 2 * b.Y + (k >> 1 & 1), hz = 2 * b.Z + (k >> 2);
                if (!Has(hx, hy, hz)) continue;
                for (int f = 0; f < 6; f++)
                {
                    var n = Normals[f];
                    if (!Has(hx + (int)n.X, hy + (int)n.Y, hz + (int)n.Z))
                        AddFace(st!, new Vector3(hx, hy, hz) * 0.5f, f, Shaded(b.Block, f), 0.5f);
                }
            }
        }
        // One node for a piece that is only its share of a model (most pieces of a building are): the node itself.
        MeshInstance3D node;
        if (skin != null && lowNode == null && st == null) node = skin;
        else
        {
            node = new MeshInstance3D { Mesh = anyVoxels && st != null ? st.Commit() : null, MaterialOverride = _pieceMaterial };
            if (lowNode != null) node.AddChild(lowNode);
            if (skin != null) node.AddChild(skin);
        }
        AddChild(node);
        // Tips over away from the side it broke from, or a way of its own for a piece with no lean.
        float a = (id * 2.3999632f) % Mathf.Tau;
        var axis = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        // The colours of its ground, the commonest first (three at most).
        var colours = new List<Color>(ground.Keys);
        colours.Sort((p, q) => ground[q] != ground[p] ? ground[q].CompareTo(ground[p]) : p.ToRgba32().CompareTo(q.ToRgba32()));
        if (colours.Count > 3) colours.RemoveRange(3, colours.Count - 3);
        return new Piece(node, centre, now, axis, chips, colours.ToArray(), surface == null ? null : Crumble(node, surface, id));
    }

    /// <summary>Falling pieces drawn as pieces of a sculpted model so far (for the UI tests).</summary>
    public int SkinPieces { get; private set; }

    /// <summary>The colour of face <paramref name="f"/> of a block for <see cref="TerrainMaterials.Piece"/>: shaded by side and marked as the chunks mark it.</summary>
    private static Color Shaded(BlockType block, int f)
    {
        var c = ChunkMesher.ColorOf(block) * ChunkMesher.Shade[QuadFace[f]];
        c.A = ChunkMesher.MarkOf(block);
        return c;
    }

    /// <summary>
    /// An emitter, on the piece's node, of half-size chunks that come off its surface as it falls: out from
    /// where each outside face is, in that face's colour, falling and shrinking away over
    /// <see cref="CrumbSeconds"/>. None for a piece that has no outside, or when too many are in the air.
    /// </summary>
    private CpuParticles3D? Crumble(MeshInstance3D node, List<(Vector3 At, Vector3 Out, Color Colour)> surface, int seed)
    {
        if (surface.Count == 0 || _crumbs >= MaxCrumbs) return null;
        int stride = Math.Max(1, (surface.Count + MaxCrumbPoints - 1) / MaxCrumbPoints);
        var at = new List<Vector3>();
        var outward = new List<Vector3>();
        var colours = new List<Color>();
        for (int i = Math.Abs(seed) % stride; i < surface.Count; i += stride)
        {
            at.Add(surface[i].At * Bs);
            outward.Add(surface[i].Out);
            colours.Add(surface[i].Colour);
        }
        // A chunk in the air for every few faces: the piece sheds them, it is not hidden by them.
        int amount = Math.Min(Mathf.Clamp(at.Count / 3, 4, 70), MaxCrumbs - _crumbs);
        var p = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = CrumbSeconds,
            LocalCoords = false, // once off, a chunk is the world's, not the piece's
            EmissionShape = CpuParticles3D.EmissionShapeEnum.DirectedPoints,
            EmissionPoints = at.ToArray(),
            EmissionNormals = outward.ToArray(),
            EmissionColors = colours.ToArray(),
            // Directed points turn the direction's z along each face's normal.
            Direction = Vector3.Back,
            Spread = 35,
            InitialVelocityMin = 0.3f,
            InitialVelocityMax = 1.4f,
            Gravity = new Vector3(0, -6f, 0),
            AngularVelocityMin = -300,
            AngularVelocityMax = 300,
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1f,
            ScaleAmountCurve = _shrink,
            Mesh = new BoxMesh { Size = Vector3.One * (Bs * 0.5f), Material = _crumbMaterial },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        node.AddChild(p);
        p.Emitting = true;
        _crumbs += amount;
        _crumbSizes[p] = amount;
        return p;
    }

    /// <summary>A piece has landed: its emitter stops, and the chunks already off it finish falling where it was.</summary>
    private void LetCrumblesFall(CpuParticles3D crumbs, bool seen)
    {
        if (seen)
        {
            crumbs.Reparent(this);
            crumbs.Emitting = false;
            _effects.Add((crumbs, CrumbSeconds + 0.1f));
            return;
        }
        // Out of sight: nothing to finish.
        if (_crumbSizes.Remove(crumbs, out int size)) _crumbs -= size;
    }

    // Quad face numbering (0 +X, 1 -X, 2 +Y, 3 -Y, 4 +Z, 5 -Z) as normals.
    private static readonly Vector3[] QuadNormals =
    {
        Vector3.Right, Vector3.Left, Vector3.Up, Vector3.Down, Vector3.Back, Vector3.Forward,
    };

    /// <summary>
    /// Adds the fine voxels of the piece's building blocks and rubble to <paramref name="st"/>, and returns the
    /// colours that cover most of it (for the chips it throws out when it lands), or none if it has no such blocks.
    /// </summary>
    private static Color[] AddDetail(SurfaceTool st, IReadOnlyList<SectionBlock> blocks, bool terrain = false)
    {
        const int f = StructureDetail.Size;
        var inPiece = new Dictionary<(int, int, int), BlockType>();
        foreach (var b in blocks) inPiece[(b.X, b.Y, b.Z)] = b.Block;
        int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
        foreach (var b in blocks)
        {
            if (!StructureDetail.IsDetailed(b.Block)) continue;
            x0 = Math.Min(x0, b.X); y0 = Math.Min(y0, b.Y); z0 = Math.Min(z0, b.Z);
            x1 = Math.Max(x1, b.X); y1 = Math.Max(y1, b.Y); z1 = Math.Max(z1, b.Z);
        }
        if (x1 < x0) return Array.Empty<Color>();
        int nx = (x1 - x0 + 1) * f, ny = (y1 - y0 + 1) * f, nz = (z1 - z0 + 1) * f;
        var grid = new byte[nx * ny * nz];
        var near = new BlockType[27];
        var shape = new byte[StructureDetail.Volume];
        for (int by = y0; by <= y1; by++)
        for (int bz = z0; bz <= z1; bz++)
        for (int bx = x0; bx <= x1; bx++)
        {
            if (!inPiece.TryGetValue((bx, by, bz), out var t)) continue;
            int ox = (bx - x0) * f, oy = (by - y0) * f, oz = (bz - z0) * f;
            if (StructureDetail.IsDetailed(t))
            {
                for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    near[StructureDetail.NeighbourIndex(dx, dy, dz)] =
                        inPiece.TryGetValue((bx + dx, by + dy, bz + dz), out var n) ? n : BlockType.Air;
                StructureDetail.Fill(near, bx, by, bz, shape);
            }
            else
            {
                Array.Fill(shape, StructurePalette.Occluder); // ground in the piece hides the faces against it
            }
            for (int y = 0; y < f; y++)
            for (int z = 0; z < f; z++)
                Array.Copy(shape, StructureDetail.VoxelIndex(0, y, z), grid, ((oy + y) * nz + oz + z) * nx + ox, f);
        }

        var quads = new List<FineQuad>();
        StructureMesher.Mesh(grid, nx, ny, nz, x0 * f, y0 * f, z0 * f, quads);
        var area = new long[256];
        foreach (var q in quads)
        {
            var colour = ChunkMesher.PaletteColor(q.Colour);
            area[q.Colour] += (long)q.W * q.H;
            st.SetNormal(QuadNormals[q.Face]);
            if (terrain)
            {
                // For the terrain's material: shaded by side, and marked as the chunks mark them.
                colour *= ChunkMesher.Shade[q.Face];
                colour.A = ChunkMesher.FineMarkOf(q.Colour);
            }
            st.SetColor(colour);
            foreach (int k in FineOrder)
            {
                var (cx, cy, cz) = q.Corner(k);
                st.AddVertex(new Vector3(cx, cy, cz) * ChunkMesher.FineSize);
            }
        }
        var chips = new List<Color>();
        for (int n = 0; n < 3; n++)
        {
            int best = 0;
            for (int c = 1; c < area.Length; c++) if (area[c] > area[best]) best = c;
            if (area[best] == 0) break;
            chips.Add(ChunkMesher.PaletteColor((byte)best));
            area[best] = 0;
        }
        return chips.ToArray();
    }

    // Quad corners are counter-clockwise from outside; Godot treats clockwise as front-facing.
    private static readonly int[] FineOrder = { 0, 2, 1, 0, 3, 2 };

    private static readonly Vector3[] Normals =
    {
        Vector3.Up, Vector3.Down, Vector3.Right, Vector3.Left, Vector3.Back, Vector3.Forward,
    };

    /// <summary>The quad face numbering (see <see cref="QuadNormals"/>) of each of <see cref="Normals"/>.</summary>
    private static readonly int[] QuadFace = { 2, 3, 0, 1, 4, 5 };

    // Corners of each face (unit cube), clockwise seen from outside: front-facing to Godot.
    private static readonly Vector3[][] Corners =
    {
        new[] { new Vector3(0, 1, 0), new Vector3(1, 1, 0), new Vector3(1, 1, 1), new Vector3(0, 1, 1) },
        new[] { new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 1), new Vector3(1, 0, 0) },
        new[] { new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(1, 1, 1), new Vector3(1, 1, 0) },
        new[] { new Vector3(0, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 1, 1), new Vector3(0, 0, 1) },
        new[] { new Vector3(0, 0, 1), new Vector3(0, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 0, 1) },
        new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 1, 0), new Vector3(0, 1, 0) },
    };

    private static readonly int[] FaceOrder = { 0, 1, 2, 0, 2, 3 };

    /// <summary>A face of the cube <paramref name="size"/> (blocks) across whose lowest corner is <paramref name="at"/> (blocks).</summary>
    private static void AddFace(SurfaceTool st, Vector3 at, int f, Color colour, float size = 1f)
    {
        var c = Corners[f];
        st.SetNormal(Normals[f]);
        st.SetColor(colour);
        foreach (int k in FaceOrder)
            st.AddVertex((at + c[k] * size) * Bs);
    }

    /// <summary>
    /// Chips of a piece that came down: fine-voxel bits in its colours, thrown up and out, falling back and
    /// fading as they reach the ground.
    /// </summary>
    private void Chips(Vector3 at, float spread, Color[] colours, int amount, float speed, bool counted = true)
    {
        var ramp = new Gradient();
        ramp.SetColor(0, colours[0]);
        ramp.SetColor(1, colours[^1]);
        for (int k = 1; k < colours.Length - 1; k++) ramp.AddPoint((float)k / (colours.Length - 1), colours[k]);
        var p = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = 1.1f,
            OneShot = true,
            Explosiveness = 0.95f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(spread * 0.7f, Bs * 0.4f, spread * 0.7f),
            Direction = Vector3.Up,
            Spread = 60,
            InitialVelocityMin = speed * 0.35f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0, -9.8f, 0),
            AngularVelocityMin = -360,
            AngularVelocityMax = 360,
            ScaleAmountMin = 0.7f,
            ScaleAmountMax = 1.6f,
            ColorInitialRamp = ramp,
            Mesh = new BoxMesh { Size = Vector3.One * ChunkMesher.FineSize, Material = _chipMaterial },
            Position = at,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 1));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.AddPoint(0.75f, new Color(1, 1, 1, 1));
        p.ColorRamp = fade;
        AddChild(p);
        p.Emitting = true;
        _effects.Add((p, 1.3f));
        if (counted) Effects++;
    }

    /// <summary>
    /// Half-size chunks of the ground of a piece that came down, in its colours: thrown up and out, falling
    /// back and shrinking away.
    /// </summary>
    private void Chunks(Vector3 at, float spread, Color[] colours, int amount, float speed)
    {
        var ramp = new Gradient();
        ramp.SetColor(0, colours[0]);
        ramp.SetColor(1, colours[^1]);
        for (int k = 1; k < colours.Length - 1; k++) ramp.AddPoint((float)k / (colours.Length - 1), colours[k]);
        var p = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = ChunkSeconds,
            OneShot = true,
            Explosiveness = 0.95f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(spread * 0.8f, Bs * 0.4f, spread * 0.8f),
            Direction = Vector3.Up,
            Spread = 55,
            InitialVelocityMin = speed * 0.4f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0, -9.8f, 0),
            AngularVelocityMin = -360,
            AngularVelocityMax = 360,
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1f,
            ScaleAmountCurve = _shrink,
            ColorInitialRamp = ramp,
            Mesh = new BoxMesh { Size = Vector3.One * (Bs * 0.5f), Material = _crumbMaterial },
            Position = at,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(p);
        p.Emitting = true;
        _effects.Add((p, ChunkSeconds + 0.2f));
    }

    /// <summary>A one-off burst of particles: dust (low, drifting) or spray (thrown up, falling back).</summary>
    private void Burst(Vector3 at, float spread, Color colour, int amount, float speed)
    {
        var p = new CpuParticles3D
        {
            Amount = amount,
            Lifetime = DustSeconds,
            OneShot = true,
            Explosiveness = 0.9f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(spread, Bs * 0.5f, spread),
            Direction = Vector3.Up,
            Spread = 75,
            InitialVelocityMin = speed * 0.4f,
            InitialVelocityMax = speed,
            Gravity = new Vector3(0, speed > 2 ? -6f : -0.6f, 0),
            DampingMin = 0.5f,
            DampingMax = 1.5f,
            ScaleAmountMin = 0.6f,
            ScaleAmountMax = 1.6f,
            Color = colour,
            Mesh = new BoxMesh { Size = Vector3.One * (Bs * 0.7f), Material = _particleMaterial },
            Position = at,
        };
        var fade = new Gradient();
        fade.SetColor(0, new Color(1, 1, 1, 1));
        fade.SetColor(1, new Color(1, 1, 1, 0));
        fade.AddPoint(0.6f, new Color(1, 1, 1, 0.8f));
        p.ColorRamp = fade;
        AddChild(p);
        p.Emitting = true;
        _effects.Add((p, DustSeconds + 0.2f));
        Effects++;
    }
}
