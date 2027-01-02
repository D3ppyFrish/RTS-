using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>What a part of a detailed model does as the unit moves.</summary>
public enum Role
{
    /// <summary>A leg swinging forward as the walk cycle starts (left leg; a four-legged beast's front left and hind right).</summary>
    LegA,
    /// <summary>A leg swinging the other way.</summary>
    LegB,
    /// <summary>The body: bobs as it walks and leans into the stride or the blow. Exactly one per model.</summary>
    Body,
    /// <summary>The head: carried by the body, nodding against its lean; it bites when the model has no weapon arm.</summary>
    Head,
    /// <summary>The free arm, swinging against the legs.</summary>
    ArmA,
    /// <summary>The weapon arm: swings as it walks, strikes as it fights.</summary>
    ArmB,
    /// <summary>Carried by the body without moving of its own: a tail, a rider.</summary>
    Fixed,
}

/// <summary>How a unit's arms move as it strikes (issue #352), by what it fights with.</summary>
public enum Strike
{
    /// <summary>A quick jab of the weapon arm: models without arms of their own (their head bites).</summary>
    Jab,
    /// <summary>A sword, axe, club or pick: wound up overhead, then chopped down on the hit.</summary>
    Swing,
    /// <summary>A spear, trident or lance: drawn back, then thrust on the hit.</summary>
    Thrust,
    /// <summary>A bow: raised, the string drawn back by the other arm and held, loosed on the shot.</summary>
    Bow,
    /// <summary>A crossbow or blowpipe: held up to aim, kicking up on the shot, the other arm reloading.</summary>
    Crossbow,
    /// <summary>A sling, a thrown rock, star or harpoon: the arm back over the head, then thrown.</summary>
    Throw,
    /// <summary>A spell: both arms raised, then pushed forward on the cast.</summary>
    Cast,
    /// <summary>Work: building or mending, quick short hammer blows.</summary>
    Hammer,
    /// <summary>Work: chopping wood or breaking stone, the tool swung overhead in both hands.</summary>
    Chop,
    /// <summary>Work: farming, bent over the ground, hoeing it in long strokes.</summary>
    Hoe,
    /// <summary>Work: fishing, the rod held out and jigged now and then.</summary>
    Fish,
    /// <summary>A lance in the hand of one well above its foe (a centaur's): driven in from the hip, stabbed down over the shoulder, or low, leaning out after it.</summary>
    Lance,
    /// <summary>A healer tending the hurt: the staff lifted as the light gathers, then an open hand held out to the one it heals.</summary>
    Tend,
    /// <summary>
    /// A caster moving the ground with a terrain spell: the staff driven down as the spell is cast, then the ground
    /// hauled up with both arms (an earth wall) or torn apart with them (a chasm), held, and let go.
    /// </summary>
    Conjure,
    /// <summary>Work with the tool for it (see <c>DetailedUnits.Trades.cs</c>): a pick at rock.</summary>
    Pick,
    /// <summary>Work: a spade in earth, stabbed in, levered up and thrown.</summary>
    Dig,
    /// <summary>Work: a scythe swung low and wide through what grows.</summary>
    Mow,
    /// <summary>Work: seed cast by the handful.</summary>
    Sow,
    /// <summary>Work: berries and herbs picked by hand.</summary>
    Pluck,
    /// <summary>Work: a crowbar heaved on, at what is to come down.</summary>
    Pry,
    /// <summary>Work: scrubbing on its knees.</summary>
    Scrub,
    /// <summary>Work: the ground sounded, tapped with a hammer and an ear laid to it.</summary>
    Sound,
    /// <summary>Work: saplings set, on its knees with a trowel.</summary>
    Plant,
    /// <summary>Work: a log sawn across a sawhorse.</summary>
    Saw,
    /// <summary>Work: a stone cut with mallet and chisel.</summary>
    Chisel,
    /// <summary>A shrine's keeper before it: arms lifted, and a bow.</summary>
    Pray,
    /// <summary>A hunter after its game: stalking it bent low, its bow drawn and loosed (see <c>DetailedUnits.Hunting.cs</c>).</summary>
    Hunt,
}

/// <summary>
/// A detailed model: its parts, what each does and the point it turns about (sculpt units, see
/// <see cref="Sculpt"/>), how it walks, and how to build its parts at a given voxel size.
/// </summary>
public sealed class RigDef
{
    public required Role[] Roles;
    public required Vector3[] Pivots;
    /// <summary>The parts' voxels at a step (sculpt units per voxel: 1, 2 or 4).</summary>
    public required Func<int, FineGrid[]> Build;
    /// <summary>Scenery, not a unit of the rules (the golem): built when first shown rather than while the match loads.</summary>
    public bool Scenery;
    /// <summary>Blocks walked per stride.</summary>
    public float StrideBlocks = 1.6f;
    public float LegSwing = 0.6f, ArmSwing = 0.35f, Lean = 1f;
    /// <summary>How far (sculpt units) the body bobs at each step.</summary>
    public float Bob = 2.4f;
    /// <summary>How hard the weapon arm (or the head) swings in a blow.</summary>
    public float Blow = 1f;
    /// <summary>A wyvern rigged as a person whose arms are its wings: on the ground it goes on all fours (DetailedUnits.Wyvern.cs).</summary>
    public bool Fours;
    /// <summary>
    /// A fish's tail in place of legs, trailing behind it (the merfolk): struck down it goes over onto its side, the
    /// tail left lying along the ground (UnitRenderer.OnATail).
    /// </summary>
    public bool Tail;
    /// <summary>One of the walking dead: it shambles, a leg dragged behind it, rather than marches (DetailedUnits.Dead.cs).</summary>
    public bool Shambles;
    /// <summary>
    /// One with a basket of its own on its back: where what it digs is heaped in it (x, y and z, in its sculpt units) and
    /// how big (w), or 0 for none (DetailedUnits.Burdens.cs).
    /// </summary>
    public Vector4 Basket;
    /// <summary>
    /// For a centaur, the model of its upper body (see <c>DetailedUnits.Centaurs.cs</c>): a person's bones from the waist
    /// up, modelled in the same place as on the whole, drawn on the beast's shoulders in place of the beast's neck and head.
    /// </summary>
    public string? Man;
    /// <summary>It is such an upper body: no legs of its own, and everything else a person does.</summary>
    public bool OnBeast;
    /// <summary>The lowest of it in its file, in sculpt units, which is taken for the ground: two models made in one place are put together by this.</summary>
    internal float Floor;
    /// <summary>Whether far out it is drawn in voxels four units across, for a model with no plain one (<see cref="UnitModels"/>).</summary>
    public bool Far;
    /// <summary>The file an imported model comes from, so it can be cut into limbs (see <see cref="Sculpted.CutLimbs"/>).</summary>
    internal Sculpted.ImportSource? Source;
    /// <summary>For a low-poly unit, its triangle files (see <see cref="Sculpted.MeshParts"/>).</summary>
    internal Sculpted.MeshFiles? Mesh;
    /// <summary>For a low-poly unit, its parts as meshes at a step (1 or 2), with their triangles; null to draw voxels.</summary>
    public Func<int, (ArrayMesh[] Parts, int Triangles)?>? Meshes;
    /// <summary>
    /// For a rigged low-poly unit, its bones: its parts are then one per bone, each mesh about its own joint and
    /// skinned (see <see cref="Sculpted.SkinnedParts"/>), and it moves as <see cref="DetailedUnits.PlaceSkel"/> has it.
    /// </summary>
    public Skeleton? Bones;
    /// <summary>
    /// For a beast on four legs with a rig of its own, its bones: skinned parts as for <see cref="Bones"/>, moved as
    /// <see cref="DetailedUnits.PlaceBeast"/> has it.
    /// </summary>
    public BeastSkeleton? Beast;
    /// <summary>
    /// For a model on many legs with a rig of its own, its bones: skinned parts as for <see cref="Bones"/>, moved as
    /// <see cref="DetailedUnits.PlaceCrawler"/> has it.
    /// </summary>
    public CrawlerSkeleton? Crawler;
    /// <summary>
    /// The bones of a model on no legs (see <see cref="SerpentSkeleton"/>), if it has them: it then moves as
    /// <see cref="DetailedUnits.PlaceSerpent"/> has it.
    /// </summary>
    public SerpentSkeleton? Serpent;
    /// <summary>
    /// The bones of a model that hangs in the air on beating wings (see <see cref="HovererSkeleton"/>), if it has them:
    /// it then moves as <see cref="DetailedUnits.PlaceHoverer"/> has it.
    /// </summary>
    public HovererSkeleton? Hoverer;
    /// <summary>
    /// The parts of a machine that moves (see <see cref="MachineParts"/>), if it has them: it then works as
    /// <see cref="DetailedUnits.PoseMachine"/> has it.
    /// </summary>
    public MachineParts? Machine;
    /// <summary>The parts of a ship that sails (see <see cref="ShipParts"/>), if it has them: it then moves as <see cref="DetailedUnits.PoseShip"/> has it.</summary>
    public ShipParts? Ship;
    /// <summary>The pieces of a rockmaw (see <see cref="MawParts"/>), if it is one: it then moves as <see cref="DetailedUnits.PlaceMaw"/> has it.</summary>
    public MawParts? Maw;
    /// <summary>How far (metres) its middle level of detail reaches; NaN for as far as every unit's.</summary>
    public float Reach = float.NaN;
}

/// <summary>
/// Detailed, animated units, built from sculpts (<see cref="Sculpt"/>) split into rigid parts (legs, body,
/// head, arms; a tail, a rider) that swing as the unit walks or fights. Each part of each model at each level
/// of detail is one MultiMesh, so a crowd of any size is still a handful of draw calls; animating is only
/// writing a transform per part per unit each frame.
///
/// Levels of detail, by distance from the camera: within <see cref="NearDistance"/> voxels a thirty-second of a
/// block across (1.6 cm); within <see cref="Distance"/> voxels twice that size, which look the same from
/// there; further out the plain model (<see cref="UnitRenderer"/>, an eighth of a block, not animated), or for
/// a model that has none, its own sculpt in voxels four times the finest size. The first detailed Settlers
/// (worker, spearman, archer) were drawn by hand in voxels a sixteenth of a block across and have only that
/// level, out to <see cref="Distance"/>.
/// </summary>
public partial class DetailedUnits : Node3D
{
    public const int PerBlock = 16;
    public const float VoxelSize = ChunkMesher.BlockSize / PerBlock;

    /// <summary>Whether detailed units are drawn at all (--detail=off, or F7 in a match, turns them off).</summary>
    public static bool Enabled = true;

    /// <summary>How far from the camera (metres) units are drawn detailed.</summary>
    public static float Distance = 40f;

    /// <summary>How far from the camera (metres) sculpted units are drawn in their finest voxels (--detail-near=M).</summary>
    public static float NearDistance = 16f;

    /// <summary>Sculpted models are drawn only at the middle level (--detail-fine=off), to measure what the finest costs.</summary>
    public static bool Fine = true;

    private const int FloatsPerInstance = 20;

    // The hand-drawn Settlers' pivots (their voxels): hips, waist, neck and shoulders.
    private static readonly Vector3[] PersonPivot =
    {
        new(-2, 11, 0), new(2, 11, 0), new(0, 11, 0), new(0, 21, 0), new(-6.5f, 20, 0), new(6.5f, 20, 0),
    };
    private static readonly Role[] PersonRoles = { Role.LegA, Role.LegB, Role.Body, Role.Head, Role.ArmA, Role.ArmB };

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        public float[] Buffer = new float[16 * FloatsPerInstance];
        public int Count;
    }

    /// <summary>One level of detail of a model: a batch per part, and the furthest it is drawn (metres; infinity for the last).</summary>
    private sealed class Level
    {
        public required Batch[] Parts;
        public required ArrayMesh[] Meshes;
        /// <summary>
        /// For the finest level: the same parts at the middle level, drawn only into shadows. Shadows are drawn
        /// several times a frame (once per cascade), and from the middle level they look the same at a quarter of
        /// the triangles.
        /// </summary>
        public Batch[]? Shadow;
        public float Reach;
        public bool Near;
        /// <summary>
        /// Its meshes are a rigged unit's skinned ones: each about its own joint, drawn with the skinned shader, the
        /// instance's colour saying how the part is turned from the one above it (see <see cref="WriteSkinned"/>).
        /// </summary>
        public bool Skinned;
    }

    private sealed class Rig
    {
        public required Role[] Roles;
        /// <summary>For the thing a unit holds without the unit (<see cref="JustHeld"/>): how far it goes on beyond the fist at its other end (metres).</summary>
        public float Butt;
        /// <summary>Whether it is a model with what it holds taken out of its hands (<see cref="BareHands"/>).</summary>
        public bool Bare;
        /// <summary>The model it is of: the same for a unit's own and for that with its hands empty (<see cref="BareHands"/>).</summary>
        public string Model = "";
        /// <summary>Pivots in metres.</summary>
        public required Vector3[] Pivots;
        public required Level[] Levels;
        public int Body;
        public bool HasWeaponArm;
        /// <summary>How far (metres) the free arm pulls back drawing a bow: a fifth of its shoulder's height.</summary>
        public float Pull;
        public float StrideMetres, LegSwing, ArmSwing, Lean, Bob, Blow;
        /// <summary>On all fours on the ground (<see cref="RigDef.Fours"/>).</summary>
        public bool Fours;
        /// <summary>It shambles rather than walks (<see cref="RigDef.Shambles"/>).</summary>
        public bool Shambles;
        /// <summary>A fish's tail in place of legs (<see cref="RigDef.Tail"/>).</summary>
        public bool Tail;
        /// <summary>A centaur's upper body (<see cref="RigDef.Man"/>), the side its weapon is on (-1 or 1), and how far above the beast's ground its own is (metres).</summary>
        public string? Man;
        public float ManSide = 1f, ManLift;
        /// <summary>The side (+1 or -1 along x) its weapon arm is on, and the side of the leg that leads the walk (<see cref="Role.LegA"/>).</summary>
        public float WeaponSide = 1f, LegSide = -1f;
        /// <summary>How high its hips are (metres); 0 with no legs of its own.</summary>
        public float Hip;
        /// <summary>A length to move it by (metres): its waist's height, or for a model in one piece a third of its own.</summary>
        public float Size;
        /// <summary>Drawn in one piece: a beast, a rider on its mount, a machine.</summary>
        public bool OnePiece;
        /// <summary>Its bones, if it is rigged: it then moves as <see cref="PlaceSkel"/> has it rather than <see cref="Place"/>.</summary>
        public Skel? Skel;
        /// <summary>A beast's bones, if it has them: it then moves as <see cref="PlaceBeast"/> has it.</summary>
        public Beast? Beast;
        /// <summary>The bones of a model on many legs, if it has them: it then moves as <see cref="PlaceCrawler"/> has it.</summary>
        public Crawler? Crawler;
        /// <summary>The bones of a model on no legs, if it has them: it then moves as <see cref="PlaceSerpent"/> has it.</summary>
        public Serpent? Serpent;
        /// <summary>The bones of a model that hangs in the air on beating wings, if it has them: it then moves as <see cref="PlaceHoverer"/> has it.</summary>
        public Hoverer? Hoverer;
        /// <summary>The parts of a machine, if it has them: it then works as <see cref="PoseMachine"/> has it.</summary>
        public Machine? Machine;
        /// <summary>The parts of a ship, if it has them: it then moves as <see cref="PoseShip"/> has it.</summary>
        public ShipParts? Ship;
        /// <summary>The pieces of a rockmaw, if it is one: it then moves as <see cref="PlaceMaw"/> has it.</summary>
        public MawParts? Maw;
        /// <summary>What it shoots, loading as a crossbow is loaded, is a dart put in a pipe, not a bolt laid on a stock.</summary>
        public bool Pipe;
    }

    /// <summary>What a shooter has ready for its next shot; and a stretch of a bow's string, of the rope a beast is led by, or of a fisher's line.</summary>
    public enum Shaft { Arrow, Bolt, Dart, String, Rope, Line }

    /// <summary>
    /// An arrow, bolt or dart in a shooter's hand, on its string or laid on its stock, or a stretch of bowstring: its
    /// middle (metres), the way its head points and how long it is (metres).
    /// </summary>
    public readonly record struct Loaded(Vector3 At, Vector3 Dir, float Length, Shaft Kind);

    /// <summary>
    /// What the shooters drawn rigged this frame have ready (see <see cref="Ready"/>): drawn by
    /// <see cref="CombatRenderer"/> in the colours of what then flies.
    /// </summary>
    public readonly List<Loaded> Shafts = new();

    private readonly Dictionary<string, Rig?> _rigs = new();
    private ShaderMaterial _material = null!;
    private Aabb _box;

    /// <summary>Triangles of one detailed unit of each model (at each level, finest first), for the benchmark report.</summary>
    public static readonly Dictionary<string, string> Triangles = new();

    /// <summary>Units drawn detailed this frame, and of those, how many in the finest voxels.</summary>
    public int Drawn { get; private set; }
    public int DrawnFine { get; private set; }

    public ShaderMaterial Material => _material;

    public static bool Has(string model) => Array.IndexOf(Models, model) >= 0 || Sculpted.Rigs.ContainsKey(model);

    public void Init(Aabb worldBox)
    {
        _box = worldBox;
        _material = MaterialFor(VoxelSize);
        // Build every detailed model now, while the match loads, rather than on the frame one first shows.
        var timer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var model in Models) RigOf(model);
        // Scenery models (the golem of --golems and --showcase) are built when first shown instead.
        foreach (var (model, def) in Sculpted.Rigs)
            if (!def.Scenery) RigOf(model);
        BuildMs = timer.Elapsed.TotalMilliseconds;
    }

    /// <summary>The hand-drawn models that have a detailed version (more come from <see cref="Sculpted"/>).</summary>
    public static readonly string[] Models = { "worker", "spearman", "archer" };

    /// <summary>How long building the detailed models took.</summary>
    public static double BuildMs { get; private set; }

    /// <summary>How much punch units get: richer colours and a rim of light in the owner's colour (0 for none; --unit-pop).</summary>
    public static float Pop { get; set; } = 1f;

    // One material per voxel size: the shader shades each voxel a little on its own, so it has to know their size.
    // Rigged units' skinned meshes have their own.
    // Machines too: their big flat sides would be lit all over by the rim of light that picks out a figure's edges.
    private readonly Dictionary<(float Size, bool Skinned, bool Machine), ShaderMaterial> _materials = new();

    private ShaderMaterial MaterialFor(float voxelSize, bool skinned = false, bool machine = false)
    {
        if (!_materials.TryGetValue((voxelSize, skinned, machine), out var m))
            _materials[(voxelSize, skinned, machine)] = m = DetailShader.Make(1f / voxelSize, pop: Pop, skinned: skinned, rim: machine ? 0.18f : 1f);
        return m;
    }

    /// <summary>Hides everything above <paramref name="y"/> metres, as the height slice does.</summary>
    public void SetSlice(float y)
    {
        foreach (var m in _materials.Values) m.SetShaderParameter("slice_y", y);
    }

    private MultiMeshInstance3D Instance(ArrayMesh mesh, ShaderMaterial material, out MultiMesh mm,
        GeometryInstance3D.ShadowCastingSetting shadows = GeometryInstance3D.ShadowCastingSetting.On)
    {
        mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
            InstanceCount = 16,
        };
        var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material, CustomAabb = _box, CastShadow = shadows };
        AddChild(node);
        return node;
    }

    private Level MakeLevel(FineGrid[] grids, float voxelSize, float reach, bool near, List<int> tris)
    {
        var meshes = new ArrayMesh[grids.Length];
        int t = 0;
        for (int p = 0; p < grids.Length; p++)
        {
            var (mesh, n) = FineModel.Build(grids[p], voxelSize, ao: true);
            t += n;
            meshes[p] = mesh;
        }
        return MakeLevel(meshes, t, voxelSize, reach, near, tris);
    }

    /// <summary>A level of a sculpted rig at <paramref name="step"/>: its low-poly meshes if it has them, else its voxels.</summary>
    private Level MakeLevel(RigDef def, int step, float reach, bool near, List<int> tris, bool bare, bool held, ref float butt)
    {
        if (def.Meshes?.Invoke(step) is not { } m) return MakeLevel(def.Build(step), Sculpt.UnitSize * step, reach, near, tris);
        if (bare && def.Bones is { } bones) Empty(m.Parts, bones);
        if (held && def.Bones is { } whole) butt = Math.Max(butt, OnlyHeld(m.Parts, whole, whole.Weapon));
        return MakeLevel(m.Parts, m.Triangles, Sculpt.UnitSize * step, reach, near, tris, skinned: def.Bones != null || def.Beast != null || def.Crawler != null || def.Serpent != null || def.Hoverer != null || def.Machine != null, machine: def.Machine != null);
    }

    private Level MakeLevel(ArrayMesh[] meshes, int triangles, float voxelSize, float reach, bool near, List<int> tris, bool skinned = false, bool machine = false)
    {
        var parts = new Batch[meshes.Length];
        for (int p = 0; p < meshes.Length; p++)
        {
            // The finest level casts its shadows from the middle level's parts (see Level.Shadow).
            Instance(meshes[p], MaterialFor(voxelSize, skinned, machine), out var mm, near ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On);
            parts[p] = new Batch { Mesh = mm };
        }
        tris.Add(triangles);
        return new Level { Parts = parts, Meshes = meshes, Reach = reach, Near = near, Skinned = skinned };
    }

    /// <summary>Batches drawing <paramref name="from"/>'s parts into shadows only.</summary>
    private Batch[] ShadowsOf(Level from, float voxelSize)
    {
        var parts = new Batch[from.Meshes.Length];
        for (int p = 0; p < parts.Length; p++)
        {
            Instance(from.Meshes[p], MaterialFor(voxelSize, from.Skinned), out var mm, GeometryInstance3D.ShadowCastingSetting.ShadowsOnly);
            parts[p] = new Batch { Mesh = mm };
        }
        return parts;
    }

    private Rig? RigOf(string model)
    {
        if (_rigs.TryGetValue(model, out var rig)) return rig;
        var tris = new List<int>();
        // One of a machine's crew: a unit's own model, its hands empty (DetailedUnits.Crew.cs).
        bool bare = model.EndsWith(BareHands, StringComparison.Ordinal), held = model.EndsWith(JustHeld, StringComparison.Ordinal);
        float butt = 0f;
        if (Sculpted.Rigs.TryGetValue(bare ? model[..^BareHands.Length] : held ? model[..^JustHeld.Length] : model, out var def) && (def.Maw == null || Sculpted.Maws && ChunkRenderer.LowPoly))
        {
            var levels = new List<Level>
            {
                MakeLevel(def, 1, float.NaN, true, tris, bare, held, ref butt),
                MakeLevel(def, 2, def.Reach, false, tris, bare, held, ref butt),
            };
            levels[0].Shadow = ShadowsOf(levels[1], Sculpt.UnitSize * 2);
            if (def.Far && !held) levels.Add(MakeLevel(def.Build(4), Sculpt.UnitSize * 4, float.PositiveInfinity, false, tris));
            var pivots = new Vector3[def.Pivots.Length];
            for (int p = 0; p < pivots.Length; p++) pivots[p] = def.Pivots[p] * Sculpt.UnitSize;
            rig = new Rig
            {
                Roles = def.Roles, Pivots = pivots, Levels = levels.ToArray(),
                StrideMetres = def.StrideBlocks * ChunkMesher.BlockSize, LegSwing = def.LegSwing, ArmSwing = def.ArmSwing,
                Lean = def.Lean, Bob = def.Bob * Sculpt.UnitSize, Blow = def.Blow, Fours = def.Fours, Shambles = def.Shambles, Tail = def.Tail,
                Skel = def.Bones is { } bones ? MakeSkel(bones) : null,
                Beast = def.Beast is { } beast ? MakeBeast(beast) : null,
                Crawler = def.Crawler is { } crawler ? MakeCrawler(crawler) : null,
                Serpent = def.Serpent is { } serpent ? MakeSerpent(serpent) : null,
                Hoverer = def.Hoverer is { } hoverer ? MakeHoverer(hoverer) : null,
                Machine = def.Machine is { } machine ? MakeMachine(machine) : null,
                Ship = def.Ship,
                Maw = def.Maw,
            };
            if (def.OnBeast && rig.Skel is { } seated) (seated.OnBeast, seated.LegLength) = (true, 0.5f * seated.Height);
            if (def.Man is { } man && Sculpted.Rigs.TryGetValue(man, out var upper) && upper.Bones is { } bonesOfMan)
                (rig.Man, rig.ManSide, rig.ManLift) = (man, SideOf(bonesOfMan.Weapon), (upper.Floor - def.Floor) * Sculpt.UnitSize);
        }
        else if (Hand(model) is { } grids)
        {
            var pivots = new Vector3[PersonPivot.Length];
            for (int p = 0; p < pivots.Length; p++) pivots[p] = PersonPivot[p] * VoxelSize;
            rig = new Rig
            {
                Roles = PersonRoles, Pivots = pivots, Levels = new[] { MakeLevel(grids, VoxelSize, float.NaN, false, tris) },
                StrideMetres = 1.6f * ChunkMesher.BlockSize, LegSwing = 0.6f, ArmSwing = 0.35f, Lean = 1f, Bob = VoxelSize, Blow = 1f,
            };
        }
        if (rig != null)
        {
            rig.Model = bare ? model[..^BareHands.Length] : model;
            rig.Bare = bare;
            rig.Butt = butt;
            rig.Body = Array.IndexOf(rig.Roles, Role.Body);
            rig.HasWeaponArm = Array.IndexOf(rig.Roles, Role.ArmB) >= 0;
            int free = Array.IndexOf(rig.Roles, Role.ArmA);
            rig.Pull = free >= 0 ? rig.Pivots[free].Y * 0.2f : 0f;
            int weapon = Array.IndexOf(rig.Roles, Role.ArmB);
            if (weapon >= 0) rig.WeaponSide = rig.Pivots[weapon].X >= 0f ? 1f : -1f;
            else if (free >= 0) rig.WeaponSide = rig.Pivots[free].X >= 0f ? -1f : 1f;
            rig.OnePiece = rig.Roles.Length == 1;
            rig.Pipe = model.Contains("blowpipe");
            // How tall it stands, from its parts' meshes at the middle level.
            float tall = 0f;
            foreach (var mesh in rig.Levels[Math.Min(1, rig.Levels.Length - 1)].Meshes)
                if (mesh.GetSurfaceCount() > 0) tall = Math.Max(tall, mesh.GetAabb().End.Y);
            rig.Size = rig.Skel is { } sk ? sk.Waist.Y : rig.Beast is { } four ? four.Waist.Y : rig.Crawler is { } many ? many.Middle.Y : rig.Serpent is { } none ? none.Size : rig.Hoverer is { } aloft ? aloft.Size
                : rig.Pivots[rig.Body].Y > 0f ? rig.Pivots[rig.Body].Y : Math.Max(0.1f, tall / 3f);
            // Imported models cut into limbs run with a stride in proportion to their legs: four and a half times the
            // hip's height a cycle, so at a run (four blocks a second) a person's legs go round about one and a half
            // times a second, not a frantic three.
            int leg = Array.IndexOf(rig.Roles, Role.LegA);
            float hip = leg >= 0 ? rig.Pivots[leg].Y : rig.Pivots[rig.Body].Y;
            if (leg >= 0)
            {
                rig.Hip = rig.Pivots[leg].Y;
                rig.LegSide = rig.Pivots[leg].X >= 0f ? 1f : -1f;
            }
            if (def?.Source != null && hip > 0f) rig.StrideMetres = Math.Max(rig.StrideMetres, hip * 4.5f);
            Triangles[model] = string.Join("/", tris);
        }
        return _rigs[model] = rig;
    }

    /// <summary>
    /// Whether a unit of <paramref name="model"/> this far (squared, metres) from the camera is drawn detailed:
    /// the plain model is drawn otherwise.
    /// </summary>
    public bool Covers(string model, float distanceSquared) =>
        RigOf(model) is { } rig && LevelAt(rig, distanceSquared) != null
        // A cart in one piece (--machines=off) has no ox: its plain model does.
        && (rig.Machine != null || model != "cart");

    private static Level? LevelAt(Rig rig, float d2)
    {
        foreach (var level in rig.Levels)
        {
            if (level.Near && !Fine) continue;
            float reach = float.IsNaN(level.Reach) ? (level.Near ? NearDistance : Distance) : level.Reach;
            if (d2 <= reach * reach) return level;
        }
        return null;
    }

    /// <summary>Starts a frame <paramref name="delta"/> seconds after the last.</summary>
    public void BeginFrame(float delta)
    {
        Drawn = 0;
        DrawnFine = 0;
        _washedNow = _asleepNow = _glaringNow = _shellsNow = 0;
        _bloodiedNow = _redBladesNow = _limpingNow = _clutchingNow = 0;
        Stumps.Clear();
        _delta = Math.Clamp(delta, 0.0001f, 0.1f);
        _frameNo++;
        Shafts.Clear();
        Tied.Clear();
        TakenRoot.Clear();
        BeginBeasts();
        BeginCrawlers();
        BeginSerpents();
        BeginHoverers();
        BeginMachines();
        BeginShips();
        BeginMaws();
        BeginCarts();
        BeginBurdens();
        BeginTrades();
        // Now and then, forget the units not drawn for a while.
        if (_frameNo % 600 == 0)
        {
            _stale.Clear();
            foreach (var (id, puppet) in _puppets)
                if (puppet.Frame < _frameNo - 600) _stale.Add(id);
            foreach (int id in _stale) _puppets.Remove(id);
        }
        foreach (var rig in _rigs.Values)
            if (rig != null)
                foreach (var level in rig.Levels)
                {
                    foreach (var b in level.Parts) b.Count = 0;
                    if (level.Shadow != null)
                        foreach (var b in level.Shadow) b.Count = 0;
                }
    }

    /// <summary>Blocks walked per stride by a model (for the walk cycle), or the usual 1.6.</summary>
    public float StrideBlocks(string model) => RigOf(model) is { } rig ? rig.StrideMetres / ChunkMesher.BlockSize : 1.6f;

    /// <summary>Total milliseconds spent placing parts (Add) and handing them to the renderer (EndFrame).</summary>
    public double PlaceMs, UploadMs;
    public int Frames;

    public void EndFrame()
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Frames++;
        foreach (var rig in _rigs.Values)
        {
            if (rig == null) continue;
            foreach (var level in rig.Levels)
            {
                Upload(level.Parts);
                if (level.Shadow != null) Upload(level.Shadow);
            }
        }
        DrawStreaks();
        UploadMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    private static void Upload(Batch[] parts)
    {
        foreach (var b in parts)
        {
            // Only hand over what changed: a level nobody is drawn at stays empty.
            if (b.Count == 0 && b.Mesh.VisibleInstanceCount == 0) continue;
            RenderingServer.MultimeshSetBuffer(b.Mesh.GetRid(), b.Buffer);
            b.Mesh.VisibleInstanceCount = b.Count;
        }
    }

    private void Write(Batch b, float m00, float m01, float m02, float ox, float m10, float m11, float m12, float oy,
        float m20, float m21, float m22, float oz, Color tint)
    {
        // Capacity from our own buffer: asking the MultiMesh is a call into the engine, costly per part.
        if ((b.Count + 1) * FloatsPerInstance > b.Buffer.Length)
        {
            int cap = b.Buffer.Length / FloatsPerInstance * 2;
            b.Mesh.InstanceCount = cap;
            Array.Resize(ref b.Buffer, cap * FloatsPerInstance);
        }
        int o = b.Count++ * FloatsPerInstance;
        var buf = b.Buffer;
        buf[o + 0] = m00; buf[o + 1] = m01; buf[o + 2] = m02; buf[o + 3] = ox;
        buf[o + 4] = m10; buf[o + 5] = m11; buf[o + 6] = m12; buf[o + 7] = oy;
        buf[o + 8] = m20; buf[o + 9] = m21; buf[o + 10] = m22; buf[o + 11] = oz;
        buf[o + 12] = 1; buf[o + 13] = 1; buf[o + 14] = 1; buf[o + 15] = 1;
        buf[o + 16] = tint.R + _stain.X; buf[o + 17] = tint.G + _stain.Y; buf[o + 18] = tint.B + _stain.Z; buf[o + 19] = WashAt(oy);
    }

    // ---- Models -------------------------------------------------------------------------------------

    private static FineMaterial M(float r, float g, float b, Surface s = Surface.Plain) => new(new Color(r, g, b), s);

    private static readonly FineMaterial Skin = M(0.88f, 0.68f, 0.52f), SkinDark = M(0.74f, 0.54f, 0.4f);
    private static readonly FineMaterial Hair = M(0.36f, 0.22f, 0.12f), Eye = M(0.1f, 0.08f, 0.08f), EyeWhite = M(0.95f, 0.95f, 0.92f);
    private static readonly FineMaterial Mouth = M(0.55f, 0.3f, 0.26f), Beard = M(0.42f, 0.27f, 0.15f);
    private static readonly FineMaterial Boot = M(0.24f, 0.16f, 0.1f), BootSole = M(0.12f, 0.09f, 0.07f);
    private static readonly FineMaterial Pants = M(0.36f, 0.3f, 0.22f), PantsDark = M(0.28f, 0.23f, 0.17f);
    private static readonly FineMaterial Leather = M(0.45f, 0.29f, 0.15f), LeatherDark = M(0.32f, 0.2f, 0.1f);
    private static readonly FineMaterial Mail = M(0.55f, 0.57f, 0.6f, Surface.Metal), MailDark = M(0.4f, 0.42f, 0.45f, Surface.Metal);
    private static readonly FineMaterial Steel = M(0.78f, 0.8f, 0.84f, Surface.Metal), SteelDark = M(0.5f, 0.52f, 0.56f, Surface.Metal);
    private static readonly FineMaterial Gold = M(0.95f, 0.75f, 0.25f, Surface.Metal);
    private static readonly FineMaterial Wood = M(0.52f, 0.34f, 0.17f), WoodDark = M(0.38f, 0.24f, 0.12f);
    private static readonly FineMaterial Cloth = M(0.86f, 0.82f, 0.72f), Rope = M(0.7f, 0.6f, 0.4f);
    private static readonly FineMaterial Feather = M(0.95f, 0.95f, 0.9f);
    private static readonly FineMaterial Team = new(new Color(1f, 0, 0, 0)), TeamDark = new(new Color(0.68f, 0, 0, 0)), TeamDeep = new(new Color(0.48f, 0, 0, 0));

    /// <summary>The six parts of a detailed model, or null if it has none. Models face +Z, feet at y = 0.</summary>
    private static FineGrid[]? Hand(string model) => model switch
    {
        "spearman" => Spearman(),
        "worker" => Worker(),
        "archer" => Archer(),
        _ => null,
    };

    // The hand-drawn models' six parts.
    private enum Part { LegL, LegR, Body, Head, ArmL, ArmR }
    private const int Parts = 6;

    /// <summary>A grid big enough for any part (with gear held out), centred on x and z.</summary>
    private static FineGrid Grid() => new(-14, -2, -12, 14, 50, 14);

    /// <summary>
    /// The body every detailed person shares, 28 voxels (0.9 m) tall: booted legs, a belted tunic in the
    /// owner's colour, sleeves, hands, and a head with eyes, brows, nose, mouth and hair.
    /// </summary>
    private static FineGrid[] Person(FineMaterial tunic, FineMaterial sleeve, bool beard = false)
    {
        var p = new FineGrid[Parts];
        for (int i = 0; i < Parts; i++) p[i] = Grid();
        // Legs: x -4..-1 and 0..3, z -2..1, hips at 11.
        foreach (var (leg, x0) in new[] { (p[(int)Part.LegL], -4), (p[(int)Part.LegR], 0) })
        {
            leg.Box(x0, 0, -2, x0 + 3, 10, 1, Pants)
               .Box(x0, 6, -2, x0, 10, 1, PantsDark)                        // inner shadow seam
               .Box(x0, 0, -2, x0 + 3, 4, 2, Boot).Box(x0, 0, -2, x0 + 3, 0, 2, BootSole)
               .Box(x0, 4, -2, x0 + 3, 4, 1, LeatherDark);                  // boot cuff
        }
        // Body: x -5..4, z -3..2, waist at 11 up to the neck at 20.
        p[(int)Part.Body].Box(-5, 11, -3, 4, 20, 2, tunic)
            .Box(-5, 8, -3, 4, 11, 2, tunic)                                 // skirt of the tunic over the hips
            .Box(-5, 8, -3, 4, 8, 2, TeamDeep)                               // its hem
            .Box(-5, 12, -3, 4, 13, 2, Leather).Box(-1, 12, 3, 0, 13, 3, Gold) // belt and buckle
            .Box(-2, 18, 3, 1, 20, 3, sleeve).Box(-1, 19, 3, 0, 20, 3, Skin)  // collar opening
            .Box(-4, 20, -2, 3, 20, 1, sleeve);                              // shoulders
        // Head: x -4..3, z -4..3, neck at 21.
        var h = p[(int)Part.Head];
        h.Box(-2, 21, -2, 1, 21, 1, SkinDark)                                // neck
         .Box(-4, 22, -4, 3, 29, 3, Skin)
         .Box(-4, 28, -4, 3, 30, 3, Hair).Box(-4, 23, -4, 3, 29, -4, Hair)   // hair on top and at the back
         .Box(-4, 25, -3, -4, 29, 1, Hair).Box(3, 25, -3, 3, 29, 1, Hair)    // sides
         .Box(-3, 26, 4, -2, 26, 4, EyeWhite).Box(1, 26, 4, 2, 26, 4, EyeWhite)
         .Box(-2, 26, 4, -2, 26, 4, Eye).Box(1, 26, 4, 1, 26, 4, Eye)        // eyes looking ahead
         .Box(-3, 27, 4, -2, 27, 4, Hair).Box(1, 27, 4, 2, 27, 4, Hair)      // brows
         .Box(-1, 24, 4, 0, 25, 5, SkinDark)                                 // nose
         .Box(-1, 23, 4, 0, 23, 4, Mouth)
         .Box(-5, 25, -1, -5, 26, 0, SkinDark).Box(4, 25, -1, 4, 26, 0, SkinDark); // ears
        if (beard) h.Box(-4, 22, 3, 3, 24, 4, Beard).Box(-1, 23, 4, 0, 23, 4, Mouth).Box(-4, 22, -1, -4, 25, 3, Beard).Box(3, 22, -1, 3, 25, 3, Beard);
        // Arms: x -8..-5 and 5..8, z -2..1, shoulders at 20, hands at 9..11.
        foreach (var (arm, x0) in new[] { (p[(int)Part.ArmL], -8), (p[(int)Part.ArmR], 5) })
        {
            arm.Box(x0, 12, -2, x0 + 3, 20, 1, sleeve)
               .Box(x0, 12, -2, x0 + 3, 13, 1, LeatherDark)                  // glove cuff
               .Box(x0, 9, -2, x0 + 3, 11, 1, Skin)                          // hand
               .Box(x0, 9, 1, x0 + 3, 9, 1, SkinDark);
        }
        return p;
    }

    /// <summary>A spearman: mail under a tabard, a nasal helm with a crest, a cape, a long spear and a kite shield.</summary>
    private static FineGrid[] Spearman()
    {
        var p = Person(Team, Mail);
        var body = p[(int)Part.Body];
        body.Box(-5, 11, -3, 4, 20, 2, Mail)                                 // mail shirt
            .Box(-4, 9, 3, 3, 19, 3, Team).Box(-4, 9, 3, 3, 9, 3, Gold)      // tabard with a gold hem
            .Box(-1, 11, 3, 0, 18, 3, Gold).Box(-3, 15, 3, 2, 16, 3, Gold)   // and a cross
            .Box(-4, 9, -3, 3, 19, -3, Team)                                 // tabard at the back
            .Box(-5, 12, -3, 4, 13, 2, Leather).Box(-1, 12, 3, 0, 13, 3, Leather)
            .Box(-6, 3, -5, 5, 20, -5, TeamDark).Box(-6, 19, -5, 5, 20, -4, Team) // cape from the shoulders
            .Box(-6, 3, -5, 5, 3, -5, TeamDeep);
        var head = p[(int)Part.Head];
        head.Box(-5, 27, -5, 4, 31, 4, Steel).Box(-5, 27, -5, 4, 27, 4, SteelDark) // helm with a brow band
            .Box(-4, 32, -4, 3, 32, 3, Steel).Box(-3, 33, -3, 2, 33, 2, SteelDark)
            .Box(-1, 23, 5, 0, 27, 5, Steel)                                 // nasal guard
            .Box(-5, 22, -5, -5, 27, 0, MailDark).Box(4, 22, -5, 4, 27, 0, MailDark).Box(-5, 22, -5, 4, 27, -5, MailDark) // mail coif
            .Box(-1, 34, -5, 0, 36, 4, Team).Box(-1, 33, -6, 0, 35, -6, TeamDark); // crest
        p[(int)Part.LegL].Box(-4, 5, -2, -1, 10, 1, MailDark).Box(-4, 0, -2, -1, 4, 2, Boot).Box(-4, 0, -2, -1, 0, 2, BootSole);
        p[(int)Part.LegR].Box(0, 5, -2, 3, 10, 1, MailDark).Box(0, 0, -2, 3, 4, 2, Boot).Box(0, 0, -2, 3, 0, 2, BootSole);
        // Spear in the right hand, held upright in front of the hand.
        p[(int)Part.ArmR].Box(6, 0, 2, 7, 42, 3, Wood)
            .Box(6, 9, 2, 7, 11, 3, Leather)                                 // grip
            .Box(6, 43, 2, 7, 44, 3, SteelDark)                              // socket
            .Box(5, 45, 1, 8, 47, 4, Steel).Box(6, 48, 2, 7, 48, 3, Steel)   // blade
            .Box(5, 40, 2, 8, 40, 3, Team);                                  // pennon ring
        // Kite shield on the left arm.
        p[(int)Part.ArmL].Box(-11, 6, -5, -10, 20, 5, Team)
            .Box(-11, 6, -5, -11, 20, -5, Steel).Box(-11, 6, 5, -11, 20, 5, Steel)
            .Box(-11, 20, -5, -11, 20, 5, Steel).Box(-11, 6, -3, -11, 6, 3, Steel)
            .Box(-11, 3, -2, -10, 5, 2, Team).Box(-11, 3, -2, -11, 3, 2, Steel)
            .Box(-12, 12, -1, -12, 14, 1, Gold)                              // boss
            .Box(-11, 16, -1, -11, 18, 1, TeamDark).Box(-11, 9, -1, -11, 10, 1, TeamDark)
            .Box(-9, 10, -1, -9, 16, 0, Leather);                            // strap
        return p;
    }

    /// <summary>A worker: shirt, apron and cap, a beard, a pickaxe in hand and a satchel on the hip.</summary>
    private static FineGrid[] Worker()
    {
        var p = Person(Team, TeamDark, beard: true);
        p[(int)Part.Body].Box(-4, 8, 3, 3, 17, 3, Leather).Box(-4, 17, 3, -3, 19, 3, Leather).Box(2, 17, 3, 3, 19, 3, Leather) // apron
            .Box(-4, 14, 3, 3, 14, 3, LeatherDark)
            .Box(5, 8, -2, 6, 12, 1, LeatherDark).Box(-4, 18, -3, 4, 20, -3, Rope);  // satchel and its strap
        p[(int)Part.Head].Box(-5, 29, -5, 4, 31, 4, TeamDark).Box(-5, 29, 4, 4, 29, 6, TeamDark) // cap with a brim
            .Box(-4, 32, -4, 3, 32, 3, TeamDeep);
        // Pickaxe: haft in the right hand, head at the top.
        p[(int)Part.ArmR].Box(6, 4, 2, 7, 26, 3, Wood).Box(6, 9, 2, 7, 11, 3, WoodDark)
            .Box(6, 25, -4, 7, 27, 9, Steel).Box(6, 24, 8, 7, 24, 9, SteelDark).Box(6, 24, -4, 7, 24, -3, SteelDark);
        return p;
    }

    /// <summary>An archer: a hood, leather jerkin, a longbow in the left hand and a quiver of arrows on the back.</summary>
    private static FineGrid[] Archer()
    {
        var p = Person(Leather, TeamDark);
        p[(int)Part.Body].Box(-4, 9, 3, 3, 19, 3, Team).Box(-4, 9, -3, 3, 19, -3, Team)
            .Box(-5, 12, -3, 4, 13, 2, LeatherDark).Box(-1, 12, 3, 0, 13, 3, Gold)
            .Box(-1, 8, -6, 2, 21, -4, LeatherDark).Box(-1, 8, -6, 2, 8, -4, Leather)  // quiver
            .Box(-1, 22, -6, -1, 24, -6, Wood).Box(1, 22, -5, 1, 25, -5, Wood).Box(0, 22, -6, 0, 23, -6, Wood)
            .Box(-1, 25, -6, -1, 25, -6, Feather).Box(1, 26, -5, 1, 26, -5, Feather).Box(0, 24, -6, 0, 24, -6, Team);
        p[(int)Part.Head].Box(-5, 23, -5, 4, 31, 4, Team).Clear(-4, 22, 4, 3, 28, 4)  // hood framing the face
            .Box(-4, 31, -5, 3, 31, 2, TeamDark).Box(-3, 32, -4, 2, 32, -1, TeamDark).Box(-2, 30, -6, 1, 32, -6, TeamDark)
            .Box(-4, 27, 4, 3, 28, 4, Team);
        // Longbow held upright in the left hand, its string toward the body.
        var arm = p[(int)Part.ArmL];
        arm.Box(-8, 9, 3, -7, 11, 3, Leather)
           .Box(-8, 12, 3, -7, 19, 3, Wood).Box(-8, 20, 2, -7, 24, 2, Wood).Box(-8, 25, 1, -7, 27, 1, WoodDark)
           .Box(-8, 3, 3, -7, 8, 3, Wood).Box(-8, -1, 2, -7, 2, 2, Wood).Box(-8, -3, 1, -7, -2, 1, WoodDark)
           .Box(-8, -2, 0, -8, 26, 0, Cloth);                                // string
        return p;
    }
}
