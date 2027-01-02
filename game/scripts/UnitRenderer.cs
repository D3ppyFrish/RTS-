using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Meshing;
using Rts.Sim.Units;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// Draws every unit with one MultiMesh per model, so thousands of units cost a handful of draw calls.
/// A faction with its own version of a model (see <see cref="UnitModels.ForFaction"/>) has its units drawn
/// with it, so Orc spearmen look like orcs.
/// Positions are interpolated between the previous and current simulation tick for smooth motion;
/// units turn to face the way they walk. Workers carrying goods have a load on their back in the goods'
/// colour. Monster lairs have a den at their middle, each kind of monster its own (see <see cref="MonsterSystem"/>), and city-state towns a
/// banner at their market in their ally's colour (see <see cref="CityStateSystem"/>). Under fog of war
/// (<see cref="FogOfWar"/>) other players' units show only where you can see, and dens and banners once
/// you have seen where they stand.
/// </summary>
public partial class UnitRenderer : Node3D
{
    /// <summary>How far (blocks) a lurking monster lying in the water sinks below where it stands: to its shoulders, feet already in the water.</summary>
    private const float SubmergedSink = 0.7f;
    /// <summary>How deep (blocks) a burrower has sunk into the ground when it has dug in, and rises from coming up.</summary>
    private const float BurrowSink = 2.4f;
    /// <summary>Per unit id: under the ground at the last frame it was looked at (so it rises out of the ground when it comes up).</summary>
    private bool[] _burrowedById = new bool[1024];
    /// <summary>How far a unit hiding as it stands still (Clan Kage) crouches.</summary>
    private const float HidingCrouch = 0.2f;
    private float[] _sinkById = new float[256];

    /// <summary>
    /// How much higher (blocks; negative is lower) unit i is drawn than it stands. On the deck of a wall, gate or
    /// tower, which is drawn sunk between its battlements (see <see cref="StructureDetail.DeckSink"/>), its feet are
    /// on the deck. Aboard a boat it stands on the boat's deck, which rides well above the water (see
    /// <see cref="UnitModels.DeckHeight"/>). A boat, and those aboard with it, bobs gently on the water. 0 anywhere else.
    /// </summary>
    public static float DeckOffset(Simulation sim, int i) => DeckUnder(sim, i) + ShiftOf(sim.Units.Id[i]).Y;

    private static float DeckUnder(Simulation sim, int i)
    {
        var u = sim.Units;
        if (u.Aboard[i] != 0 && u.IndexOf(u.Aboard[i]) is int b and >= 0)
        {
            // The deck tilts with the boat (DetailedUnits.Ships.cs): higher towards the end or the side that is up.
            var (pitch, roll, _) = DetailedUnits.TiltOf(u.Id[b]);
            var (along, across) = SeatOn(sim, i, b, u.X[i].ToFloat() - u.X[b].ToFloat(), u.Z[i].ToFloat() - u.Z[b].ToFloat());
            return UnitModels.DeckHeight(sim.Content.Units[u.Def[b]].Model) + Bob(u.Id[b]) + KrakenRenderer.Hold(sim, b) - along * Mathf.Sin(pitch) - across * Mathf.Sin(roll);
        }
        // A boat held in a kraken's arms shakes and is pulled lower and lower (KrakenRenderer.cs).
        if (sim.Content.Units[u.Def[i]].IsBoat) return Bob(u.Id[i]) + KrakenRenderer.Hold(sim, i);
        return sim.Economy.WallUnder(i) is { Def.Walkway: true } ? -StructureDetail.DeckSink / (float)StructureDetail.Size : 0f;
    }

    /// <summary>A boat's gentle rise and fall on the water (blocks), each boat on its own swell.</summary>
    private static float Bob(int id) => 0.06f * Mathf.Sin(Time.GetTicksMsec() * 0.0013f + id * 1.7f);

    /// <summary>
    /// Where unit i is drawn on the ground (blocks), from where it stands at (x, z): aboard a boat, its seat is spread
    /// out from the boat's middle as the boat is scaled up (<see cref="UnitModels.BoatScale"/>), so those aboard stand
    /// along the big deck in their rows instead of bunched in the middle of it. Elsewhere where it stands.
    /// </summary>
    public static (float X, float Z) DrawnAt(Simulation sim, int i, float x, float z, float alpha)
    {
        // Climbing (UnitRenderer.Climbs.cs), it is drawn on its way.
        var shift = ShiftOf(sim.Units.Id[i]);
        (x, z) = SeatedAt(sim, i, x, z, alpha);
        return (x + shift.X, z + shift.Z);
    }

    private static (float X, float Z) SeatedAt(Simulation sim, int i, float x, float z, float alpha)
    {
        var u = sim.Units;
        if (u.Aboard[i] == 0 || u.IndexOf(u.Aboard[i]) is not (int b and >= 0)) return (x, z);
        float bx = Mathf.Lerp(u.PrevX[b].ToFloat(), u.X[b].ToFloat(), alpha);
        float bz = Mathf.Lerp(u.PrevZ[b].ToFloat(), u.Z[b].ToFloat(), alpha);
        // Turned to the way the boat is drawn facing.
        var (along, across) = SeatOn(sim, i, b, x - bx, z - bz);
        int id = u.Id[b];
        float yaw = id < _yawById.Length ? _yawById[id] : 0f;
        float s = Mathf.Sin(yaw), c = Mathf.Cos(yaw);
        along += DetailedUnits.TiltOf(id).Surge / ChunkMesher.BlockSize;
        return (bx + (s * along - c * across), bz + (c * along + s * across));
    }

    /// <summary>
    /// The seat of unit <paramref name="i"/> aboard boat <paramref name="b"/>, standing (<paramref name="ox"/>, <paramref name="oz"/>)
    /// from its middle: ahead of it and to its side as it is drawn (blocks). The simulation lays the seats out
    /// (BoatSystem.SeatOffset) on the way the boat faces, or +X before it has moved; they are spread out with its drawn size.
    /// </summary>
    private static (float Along, float Across) SeatOn(Simulation sim, int i, int b, float ox, float oz)
    {
        var u = sim.Units;
        float fx = u.FaceX[b].ToFloat(), fz = u.FaceZ[b].ToFloat();
        float f = Mathf.Sqrt(fx * fx + fz * fz);
        if (f < 1e-6f) (fx, fz, f) = (1f, 0f, 1f);
        float k = UnitModels.BoatScaleOf(sim.Content.Units[u.Def[b]].Model) / f;
        return ((ox * fx + oz * fz) * k, (-ox * fz + oz * fx) * k);
    }

    // 12 transform + 4 colour (always white) + 4 custom data (team colour). The colour slot is unused but
    // switched on: the Compatibility renderer reads custom data wrongly when instance colours are off.
    private const int FloatsPerInstance = 20;

    /// <summary>Each player's colour; the last is the wild monsters' (<see cref="Simulation.WildPlayer"/>).</summary>
    /// <summary>
    /// Set by the match's finale (<see cref="MatchFinale"/>): the sides whose units cheer while they are not fighting.
    /// Null for none. The look only.
    /// </summary>
    public Func<int, bool>? Cheering { get; set; }

    public static readonly Color[] TeamColors =
    {
        new(0.2f, 0.45f, 0.95f), new(0.9f, 0.2f, 0.15f), new(0.25f, 0.75f, 0.3f), new(0.95f, 0.8f, 0.2f),
        new(0.6f, 0.3f, 0.8f), new(0.95f, 0.55f, 0.15f), new(0.2f, 0.8f, 0.8f), new(0.5f, 0.42f, 0.3f),
    };

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        public float[] Buffer = Array.Empty<float>();
        public int Count;
    }

    /// <summary>
    /// Models drawn where they stand that are not units of the rules (--golems=N, --showcase): scenery for looking
    /// at the detail and measuring what it costs. Positions in metres.
    /// </summary>
    public readonly List<(string Model, Vector3 At, float Yaw, Color Team)> Showpieces = new();

    /// <summary>
    /// A model put through its motions where it stands (--poses, --falls, --lab): scenery, to look at how units move.
    /// <see cref="Mode"/>: "strike" strikes over and over, a blow every <see cref="Period"/> seconds, one with a
    /// <see cref="Shield"/> blocking a blow between its own (issue #352); "charge" has a rider ride a foe down, strike
    /// three times and raise its weapon over it; "footwork" steps round a square with its guard up and its face one way; "idle" stands; "walk" walks on the spot;
    /// "carry" lifts, carries, lays by and throws off every kind of goods in turn; "trades" works at every trade in turn, its tool over its shoulder between them; "hunt" stalks, shoots, and shoulders a deer and bears it off; "climb" goes up a face, over the edge and
    /// back down off it; "wade" goes through water to its waist and "swim" lies down in it and swims, both now and then
    /// standing still (there is no water to see); "drift" is a shade's way of going; "hurt" is wounded, each in the row somewhere else;
    /// "rest" sits, warms its hands, drinks, whets its blade, talks, waves, points and juggles or bows its head;
    /// "flee" wavers, breaks, runs for its life, cowers and rallies; "snare" is caught in a web, by roots, in quicksand or
    /// in the ice (each in the row by the next) and comes free;
    /// "down" is knocked off its feet and gets up again; "burrow" a rockmaw digging in and coming up;
    /// "sleep" lies down asleep and gets up again;
    /// "fly" flies, diving now and then; "land" comes down, walks and takes off again (a flyer: <see cref="DetailedUnits.Motion.Fly"/>);
    /// "moves" winds up and lands a boss's telegraphed moves in turn: its own (<see cref="Moves"/>), or one of each of
    /// the three kinds (<see cref="MoveLoopSeconds"/> each);
    /// "die" dies over and over (rocked by a blow, then falling, lying, and standing again every
    /// <see cref="FallLoopSeconds"/>; <see cref="Kind"/> 0 falls back, 1 forwards, 2 onto its side, 3 with its head
    /// struck off); "reel" does all of it in turn every <see cref="ReelSeconds"/>. Positions in metres.
    /// </summary>
    public readonly record struct Poser(string Model, Vector3 At, float Yaw, Color Team, Strike Style, bool Shield,
        string Mode = "strike", float Period = PoseSeconds, int Kind = 0, BossMoveDef[]? Moves = null);
    public readonly List<Poser> Posers = new();

    /// <summary>
    /// A figure or thing drawn this frame that is not a unit of the rules: townsfolk, their animals and goods piled
    /// outside workshops (see <see cref="TownLife"/>). Drawn detailed with <see cref="Motion"/> where its model has a
    /// rig and it is near and in view, else with its plain model (tipped forward by <see cref="Tip"/> radians,
    /// stretched upright by <see cref="Tall"/>). <see cref="Id"/> keeps its pose from frame to frame: negative, and
    /// unique among the extras. Positions in metres. The list is filled again every frame by whoever owns it.
    /// </summary>
    public readonly record struct Extra(string Model, Vector3 At, float Yaw, Color Team, DetailedUnits.Motion Motion, int Id,
        float Tip = 0f, float Tall = 1f, bool Works = false);
    public readonly List<Extra> Extras = new();

    /// <summary>Adds a plain model that extras can be drawn with (a hen, a crate), if there is none of that name yet.</summary>
    public void AddModel(string name, ArrayMesh? mesh)
    {
        if (mesh == null || _batches.ContainsKey(name)) return;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = mesh,
        };
        AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _material, CustomAabb = _worldBox });
        _batches[name] = new Batch { Mesh = mm };
    }

    /// <summary>Whether extras can be drawn with <paramref name="model"/> (plain, or detailed near).</summary>
    public bool CanDraw(string model) => _batches.ContainsKey(model) || DetailedUnits.Has(model);

    private Aabb _worldBox;

    /// <summary>Blocks walked per stride by a model's walk cycle.</summary>
    public float StrideBlocks(string model) => _detail.StrideBlocks(model);

    /// <summary>What <paramref name="model"/> has in its hands, and how high it sits: see <see cref="DetailedUnits.HandsOf"/>, <see cref="DetailedUnits.SeatOf"/>.</summary>
    public bool HandsOf(string model, out bool free, out bool blade) => _detail.HandsOf(model, out free, out blade);
    public float SeatOf(string model) => _detail.SeatOf(model);

    /// <summary>How high the ground lies near a place in the world (metres), and the seconds the units' own motions go by.</summary>
    public float LandNear(Vector3 at) => GroundNear(at);
    public float MotionTime => _time;
    /// <summary>Seconds from one fall of a dying poser to the next, and from one round of a reel to the next.</summary>
    public const float FallLoopSeconds = 3.6f, ReelSeconds = 12f;

    /// <summary>Seconds a poser takes over each of a boss's moves ("moves").</summary>
    public const float MoveLoopSeconds = 4f;

    /// <summary>Seconds from one blow to the next of a poser.</summary>
    public const float PoseSeconds = 1.6f;

    /// <summary>How fast a poser walks on the spot (metres a second; four blocks a second unless --lab-speed says).</summary>
    public static float LabSpeed = 4f * ChunkMesher.BlockSize;

    /// <summary>Units drawn detailed last frame in their finest voxels.</summary>
    public int FineCount => _detail.DrawnFine;

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private readonly List<(MeshInstance3D Node, Lair Lair)> _dens = new();
    private readonly Dictionary<string, Batch> _batches = new();
    /// <summary>The batch each player's units of each type are drawn in: [owner][def].</summary>
    private Batch[][] _batchByOwnerDef = Array.Empty<Batch[]>();
    private Batch _loads = null!;
    private Batch _staff = null!;
    /// <summary>Each kind of totem's carved bands and head, by the totem building's id (models "&lt;id&gt;_band" and "&lt;id&gt;_head").</summary>
    private readonly Dictionary<string, (Batch Bands, Batch Head)> _totems = new();
    /// <summary>A totem's paint while nobody holds its town.</summary>
    private static readonly Color Neutral = new(0.86f, 0.84f, 0.78f);
    // Static so a boat's drawn heading can lay out its passengers' seats (DrawnAt, also used by SelectionRenderer).
    private static float[] _yawById = new float[1024];
    // Detailed units near the camera (see DetailedUnits): the model each player's units of each type use, and
    // per unit id the walk cycle's phase and how much of a stride it is taking.
    private DetailedUnits _detail = null!;
    private string[][] _modelByOwnerDef = Array.Empty<string[]>();
    /// <summary>The model of each side's workers, who crew its siege engines.</summary>
    private string[] _crewByOwner = Array.Empty<string>();
    /// <summary>The model of the workers who crew the siege engines of the lab (--lab-crew=dwarves/worker).</summary>
    public static string LabCrew = "worker";
    private float[] _phaseById = new float[1024];
    private float[] _strideById = new float[1024];
    /// <summary>How far each flyer is on the wing (0 standing, 1 flying) and into a dive (0..1), smoothed.</summary>
    private float[] _flyById = new float[1024], _diveById = new float[1024];
    // Per unit id: its walking speed smoothed (blocks a second), how far it is between blows, and how much it is
    // fighting rather than walking (0..1, eased).
    private float[] _speedById = new float[1024];
    private float[] _fightById = new float[1024];
    // Whether the last it was up to was work with a tool, not a fight.
    private bool[] _pliedById = new bool[1024];
    // Per unit id: the tick its last blow landed and how many it has struck (from CombatSystem.Shots), the blow that
    // is a finishing stroke, and what it was last drawn doing (so its corpse falls from that).
    private long[] _hitTickById = NoHits(1024);
    private int[] _blowById = new int[1024];
    private int[] _finishById = new int[1024];
    // Per unit id: the last stroke of its work whose chips have flown (see Struck).
    private int[] _struckById = new int[1024];
    // Per healer's id: the tick of its last heal and how many it has given (from CombatSystem.Heals), whom it healed
    // last or will heal next (unit id, 0 for nobody), the tick that was last worked out on, and whether it was drawn
    // tending this frame.
    private long[] _healTickById = NoHits(1024);
    private int[] _healsById = new int[1024];
    private int[] _tendById = new int[1024];
    private long[] _tendTickById = new long[1024];
    private int[] _tendingById = new int[1024];
    private bool[] _tendNextById = new bool[1024];
    private long _healsSeen = -1;
    private DetailedUnits.Motion[] _motionById = new DetailedUnits.Motion[1024];
    private long _lastTick = -1;

    private static long[] NoHits(int n)
    {
        var a = new long[n];
        Array.Fill(a, NoHit);
        return a;
    }
    private const long NoHit = -1_000_000;

    /// <summary>Makes room in the per-unit arrays of blows for unit <paramref name="id"/>.</summary>
    private void Room(int id)
    {
        if (id < _hitTickById.Length) return;
        int n = Math.Max(id + 1, _hitTickById.Length * 2), was = _hitTickById.Length;
        Array.Resize(ref _hitTickById, n);
        Array.Fill(_hitTickById, NoHit, was, n - was);
        Array.Resize(ref _blowById, n);
        Array.Resize(ref _finishById, n);
        Array.Resize(ref _struckById, n);
        Array.Resize(ref _healTickById, n);
        Array.Fill(_healTickById, NoHit, was, n - was);
        Array.Resize(ref _healsById, n);
        Array.Resize(ref _tendById, n);
        Array.Resize(ref _tendTickById, n);
        Array.Resize(ref _tendingById, n);
        Array.Resize(ref _tendNextById, n);
        Array.Resize(ref _motionById, n);
        Array.Resize(ref _gatherById, n);
    }

    /// <summary>Per unit id: how much light a caster has gathered at its staff for its next spell (0..1, see <see cref="Gathering"/>).</summary>
    private float[] _gatherById = new float[1024];

    /// <summary>
    /// Where the far end of the thing in unit <paramref name="id"/>'s weapon hand is as drawn this frame; false for
    /// one not drawn close up with a thing in its hand (see <see cref="DetailedUnits.WeaponTip"/>).
    /// </summary>
    public bool WeaponTip(int id, out Vector3 tip) => _detail.WeaponTip(id, out tip);

    /// <summary>The arrows, bolts and darts the shooters drawn close up this frame have in hand or laid ready (see <see cref="DetailedUnits.Shafts"/>).</summary>
    public List<DetailedUnits.Loaded> Shafts => _detail.Shafts;

    private SpellRenderer? _spells;
    private long _conjured;

    /// <summary>Lets the units know who has just cast a terrain spell (see <see cref="Strike.Conjure"/>).</summary>
    public void Follow(SpellRenderer spells) => _spells = spells;

    /// <summary>Frames a caster was drawn working the ground it has just moved with a terrain spell: for scripted tests.</summary>
    public long Conjured => _conjured;

    private long _rolling;
    /// <summary>Frames a unit was drawn diving out of harm (see <c>DetailedUnits.Dodge.cs</c>): for scripted tests.</summary>
    public long Rolling => _rolling;

    /// <summary>For scripted tests: the four-legged beasts drawn on their bones and what they were drawn doing (see <see cref="DetailedUnits.DescribeBeasts"/>).</summary>
    public string DescribeBeasts() => _detail.DescribeBeasts();

    /// <summary>For scripted tests: those on many legs drawn on their bones and what they were drawn doing (see <see cref="DetailedUnits.DescribeCrawlers"/>).</summary>
    public string DescribeCrawlers() => _detail.DescribeCrawlers();

    /// <summary>For scripted tests: those on no legs drawn on their bones and what they were drawn doing (see <see cref="DetailedUnits.DescribeSerpents"/>).</summary>
    public string DescribeSerpents() => _detail.DescribeSerpents();

    /// <summary>For scripted tests: those that hang in the air drawn on their bones and what they were drawn doing (see <see cref="DetailedUnits.DescribeHoverers"/>).</summary>
    public string DescribeHoverers() => _detail.DescribeHoverers();

    /// <summary>For scripted tests: the siege engines drawn with their parts working, their crews, and what they were drawn doing (see <see cref="DetailedUnits.DescribeMachines"/>).</summary>
    public string DescribeMachines() => _detail.DescribeMachines();

    // Those drawn beside a unit in the plain models (see Grow): in the last frame drawn to its end, and the most in any.
    private int _besideNow, _besideMost;

    /// <summary>
    /// For scripted tests: how many were drawn beside units out of view or too far off for their own parts to be told
    /// (crews at siege engines, whoever leads a beast, a ship's hands) in the last frame, and the most in any frame.
    /// </summary>
    public string DescribeBeside() => $"far_crew={_besideNow} far_crew_most={_besideMost}";

    /// <summary>For scripted tests: the carts drawn behind their oxen, whoever leads a beast, and what went into the carts and out of them (see <see cref="DetailedUnits.DescribeCarts"/>).</summary>
    public string DescribeCarts() => _detail.DescribeCarts();

    /// <summary>For scripted tests: the goods carried on foot (see <see cref="DetailedUnits.DescribeBurdens"/>).</summary>
    public string DescribeBurdens() => _detail.DescribeBurdens();

    /// <summary>For scripted tests: the tools of the trades (see <see cref="DetailedUnits.DescribeTrades"/>).</summary>
    public string DescribeTrades() => _detail.DescribeTrades();

    /// <summary>For scripted tests: models with wings on their backs drawn with them on bones, and their wing beats (see <see cref="DetailedUnits.DescribeWings"/>).</summary>
    public string DescribeWings() => _detail.DescribeWings();
    /// <summary>For scripted tests: tails drawn on their bones, lashes and tails shed (see <see cref="DetailedUnits.DescribeTails"/>).</summary>
    public string DescribeTails() => _detail.DescribeTails();

    /// <summary>For scripted tests: the walking dead drawn shambling and the shades drawn adrift, the units drawn washed over with a colour and those lying asleep (see <see cref="DetailedUnits.DescribeDead"/>).</summary>
    public string DescribeDead() => $"{_detail.DescribeDead()} {_detail.DescribeWashed()}";

    /// <summary>For scripted tests: those drawn inside an ooze (see <see cref="DetailedUnits.DescribeJelly"/>).</summary>
    public string DescribeJelly() => _detail.DescribeJelly();

    /// <summary>For scripted tests: riders astride a neck drawn on their bones and what they were drawn doing (see <see cref="DetailedUnits.DescribeAstride"/>).</summary>
    public string DescribeAstride() => _detail.DescribeAstride();

    /// <summary>The way unit <paramref name="id"/> faces as drawn (level, length 1); false for one never drawn.</summary>
    public static bool Facing(int id, out Vector3 dir)
    {
        bool known = id > 0 && id < _yawById.Length;
        float yaw = known ? _yawById[id] : 0f;
        dir = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
        return known;
    }

    /// <summary>
    /// For a caster drawn close up: where the head of its staff is, and how much light it has gathered there for
    /// its next spell (<paramref name="charge"/>, 0..1): none after a cast, swelling as it winds the next one up,
    /// held at half while it waits for a mark.
    /// </summary>
    public bool Gathering(int id, out Vector3 tip, out float charge)
    {
        charge = id > 0 && id < _gatherById.Length ? _gatherById[id] : 0f;
        return _detail.WeaponTip(id, out tip) && charge > 0f;
    }

    /// <summary>How much light a caster doing <paramref name="mo"/> should have at its staff now (see <see cref="Gathering"/>).</summary>
    private static float GatherOf(in DetailedUnits.Motion mo)
    {
        if (mo.Fight <= 0.02f) return 0f;
        float wind = Math.Min(0.44f, 0.42f * Math.Max(0.3f, mo.Period));
        float f = mo.Until <= 0f ? 0.5f : mo.Until < wind ? 1f - mo.Until / wind : 0f;
        return f * mo.Fight;
    }
    // Per unit id: how far its shield is raised against a blow from the front (0..1, eased), and the frame it was last
    // threatened from the front. Per unit type: how its arms strike (see StrikeOf).
    private float[] _guardById = new float[1024];
    // Prisoners' kneel and bound hands as drawn (eased), by unit id; kept on a moment after one is freed so it gets up.
    private readonly Dictionary<int, (float Kneel, float Bound)> _captiveById = new();
    private int[] _threatById = new int[1024];
    private int _frame;
    private Strike[] _strikeOfDef = Array.Empty<Strike>();
    /// <summary>Unit ids whose shield stopped a blow or a shot a moment ago, and how hard it is still knocked back (0..1).</summary>
    private readonly Dictionary<int, float> _jolts = new();
    /// <summary>Unit ids a blow or a shot got through to a moment ago, how hard it still rocks them (0..1) and which way it knocks them (a unit vector on the ground).</summary>
    private readonly Dictionary<int, (float F, float X, float Z)> _flinches = new();
    /// <summary>Seconds a unit is rocked back by a blow that gets through.</summary>
    private const float FlinchSeconds = 0.34f;
    /// <summary>Unit ids that just cut a foe down in close, and how high they hold their weapon over it (0..1).</summary>
    private readonly Dictionary<int, float> _flourishes = new();
    /// <summary>
    /// Unit ids a combo move threw about a moment ago (CombatSystem.Combos.cs): how far off its place it is drawn
    /// (blocks) and how high off the ground. A look only: the rules never move it.
    /// </summary>
    private readonly Dictionary<int, (float X, float Z, float Up)> _knocks = new();

    /// <summary>Seconds a boarder takes to leap from one deck to another (see <see cref="Leap"/>).</summary>
    private const float LeapTime = 0.8f;
    /// <summary>How high (blocks) over the line between the decks a leaping boarder's arc rises.</summary>
    private const float LeapHeight = 2.6f;
    /// <summary>
    /// Seconds between one boarder's leap and the next of those crossing together (they cross at one tick in the rules; a
    /// ragged rush reads as a boarding, a row springing as one does not).
    /// </summary>
    private const float LeapStagger = 0.13f;
    // Per unit id aboard a boat: the boat it was on at the last frame, where it was drawn, and a leap under way from
    // there to its new deck (the time it began, -1 for none). The look only: the rules move it from deck to deck at once.
    private readonly Dictionary<int, (int Boat, float X, float Y, float Z, float FromX, float FromY, float FromZ, float Since)> _decks = new();

    /// <summary>
    /// Where unit <paramref name="id"/>, aboard <paramref name="boat"/> and drawn at (x, y, z), is drawn while it leaps: one
    /// that was on another boat's deck a moment ago (crossing in a boarding action) springs from where it stood there to its
    /// new place on a high arc over <see cref="LeapTime"/> seconds of game time. Elsewhere where it is.
    /// </summary>
    private (float X, float Y, float Z) Leap(int id, int boat, float x, float y, float z, float alpha)
    {
        // Game time, so a paused game holds the leap where it is and fast play speeds it up.
        float now = (_sim.Tick + alpha) / Simulation.TicksPerSecond;
        if (!_decks.TryGetValue(id, out var d))
        {
            _decks[id] = (boat, x, y, z, 0f, 0f, 0f, -1f);
            return (x, y, z);
        }
        if (d.Boat != boat) d = (boat, d.X, d.Y, d.Z, d.X, d.Y, d.Z, now + (int)((uint)id * 2654435761u >> 29) % 4 * LeapStagger);
        float t = d.Since < 0f ? 1f : (now - d.Since) / LeapTime;
        float dx = x, dy = y, dz = z;
        if (t <= 0f) (dx, dy, dz) = (d.FromX, d.FromY, d.FromZ); // waiting its turn on the rail
        else if (t < 1f)
        {
            float e = t * t * (3f - 2f * t);
            dx = Mathf.Lerp(d.FromX, x, e);
            dz = Mathf.Lerp(d.FromZ, z, e);
            dy = Mathf.Lerp(d.FromY, y, e) + LeapHeight * 4f * t * (1f - t);
        }
        else d.Since = -1f;
        _decks[id] = (boat, dx, dy, dz, d.FromX, d.FromY, d.FromZ, d.Since);
        return (dx, dy, dz);
    }
    /// <summary>Boarders in mid-leap from one deck to another now (for <c>print</c>).</summary>
    public int Leaping
    {
        get
        {
            int n = 0;
            foreach (var d in _decks.Values)
                if (d.Since >= 0f) n++;
            return n;
        }
    }
    /// <summary>Units drawn thrown about by a combo move, and bodies thrown by a finisher, so far (for scripted checks).</summary>
    public int ComboKnocks { get; private set; }
    public int ComboThrown { get; private set; }
    private long _knockSeen = -1;

    /// <summary>A unit that died, drawn falling and lying where it fell for a while (see <see cref="CorpseSeconds"/>).</summary>
    internal sealed class Corpse
    {
        public required Fallen Death;
        public required string Model;
        /// <summary>The way it faced, and how far it turns as it falls so it goes over along the blow.</summary>
        public float Yaw, Turn;
        public bool Forward, Side, HeadOff, Wreck, Boat;
        /// <summary>One who was aboard a boat, struck down on its deck or gone down with it: over the side (see DetailedUnits.AddOverboard).</summary>
        public bool Overboard;
        /// <summary>Where it stood as last drawn (blocks), and what it was doing then: so it falls from where it was, as it was.</summary>
        public float X, Y, Z;
        public DetailedUnits.Motion Was;
        /// <summary>How far (blocks) it is knocked back as it falls, and which way.</summary>
        public float PushX, PushZ;
        /// <summary>How high (blocks) it is thrown as it goes: a combo move's finisher throws its mark clear.</summary>
        public float Hop;
        /// <summary>How high (blocks) over the ground a flyer was when it was shot down: it plummets that far first.</summary>
        public float Drop;
        /// <summary>How much slower than a man it goes over: a colossus takes its whole fall (see CombatSystem.Colossi.cs).</summary>
        public float Slow = 1f;
        /// <summary>Seconds a boss reels from its death blow before it goes over (UnitRenderer.BossFalls.cs), seconds it lies before sinking, and how far (blocks) it sinks.</summary>
        public float Reel, Stay = CorpseSeconds, Sink = 1.2f;
        /// <summary>One that lay knocked down when it was killed: how it lay, and how far (seconds) into its fall it was already (UnitRenderer.Downs.cs).</summary>
        public KnockedOver? Down;
        public float Past;
        /// <summary>One that burns where it lies (UnitRenderer.Burns.cs): how black it is by now (0..1), and whether, burnt to death, it runs blind for as long as <see cref="Reel"/> has it first, and how far (blocks).</summary>
        public bool Burns, Stumbles;
        public float Char, Stumble;
    }
    private readonly List<Corpse> _corpses = new();

    /// <summary>How a unit was last drawn (block coordinates), so its corpse falls from there.</summary>
    private struct Drawn
    {
        public bool Seen;
        public float X, Y, Z;
        /// <summary>How fast its drawn height is changing (blocks a second).</summary>
        public float VY;
        /// <summary>The frame it was last drawn detailed.</summary>
        public int Detailed;
    }
    private Drawn[] _drawnById = new Drawn[1024];
    private long _lastDeathTick = -1;
    /// <summary>Seconds the dead lie where they fell before sinking away.</summary>
    public const float CorpseSeconds = 6f;
    /// <summary>Seconds the dead take to sink into the ground once they have lain long enough.</summary>
    private const float SinkSeconds = 2f;

    /// <summary>The dead drawn this frame (falling or lying), and of those, how many with their heads struck off.</summary>
    public int CorpseCount => _corpses.Count;
    public int HeadsOff { get; private set; }

    /// <summary>How quickly a shield comes up (the whole way in a sixth of a second) and goes down.</summary>
    private const float GuardPerSecond = 6f;
    /// <summary>Seconds a shield stays knocked back by a blow it stops.</summary>
    private const float JoltSeconds = 0.35f;

    /// <summary>
    /// How a unit type's arms strike (issue #352): casters cast; bows draw, crossbows and blowpipes kick, other shooters
    /// (slings, rocks, stars, harpoons) throw; in close, spears thrust and swords, axes and clubs swing.
    /// </summary>
    public static Strike StrikeOf(UnitDef def)
    {
        string m = def.Model;
        if (def.Role == UnitRole.Caster) return Strike.Cast;
        if (def.IsRanged)
        {
            if (m.Contains("crossbow") || m.Contains("blowpipe")) return Strike.Crossbow;
            if (m.Contains("archer") || m.Contains("bow") || m.Contains("ranger")) return Strike.Bow;
            return Strike.Throw;
        }
        return def.Attack == AttackKind.Pierce ? Strike.Thrust : Strike.Swing;
    }

    /// <summary>
    /// Marks the units with a shield that an enemy is attacking from the front this frame (they raise it), and finds
    /// how hard each shield that just stopped a hit is knocked back: from when a blow lands, or a shot arrives.
    /// </summary>
    private void FindBlocks(float alpha)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Target[i] == 0) continue;
            int t = u.IndexOf(u.Target[i]);
            if (t < 0 || defs[u.Def[t]].Shield <= 0 || !_sim.Combat.FromFront(i, t)) continue;
            int id = u.Id[t];
            if (id >= _threatById.Length) Array.Resize(ref _threatById, Math.Max(id + 1, _threatById.Length * 2));
            _threatById[id] = _frame;
        }
        // A soldier standing cover for an archer (CombatSystem.Combos.cs) holds its shield up towards the shooter.
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Covering[i] == 0) continue;
            int id = u.Id[i];
            if (id >= _threatById.Length) Array.Resize(ref _threatById, Math.Max(id + 1, _threatById.Length * 2));
            _threatById[id] = _frame;
        }
        _jolts.Clear();
        _flinches.Clear();
        long now = _sim.Tick - 1;
        // Played back from the start again (a replay rewound): forget the blows of the later ticks.
        if (now < _lastTick)
        {
            Array.Fill(_hitTickById, NoHit);
            Array.Fill(_healTickById, NoHit);
            _healsSeen = -1;
            ForgetMeetings();
            Array.Clear(_goreById);
            Array.Clear(_redTickById);
        }
        _lastTick = now;
        // Each healer's latest heal, how many it has given, and whom the last was for.
        var heals = _sim.Combat.Heals;
        foreach (var heal in heals)
        {
            if (heal.Tick <= _healsSeen) continue;
            Room(heal.Healer);
            _healTickById[heal.Healer] = heal.Tick;
            _healsById[heal.Healer]++;
            _tendById[heal.Healer] = heal.Target;
        }
        if (heals.Count > 0) _healsSeen = Math.Max(_healsSeen, heals[^1].Tick);
        foreach (var shot in _sim.Combat.Shots)
        {
            // Each attacker's latest blow, and how many it has struck.
            if (shot.Attacker > 0)
            {
                Room(shot.Attacker);
                if (shot.Tick > _hitTickById[shot.Attacker])
                {
                    _hitTickById[shot.Attacker] = shot.Tick;
                    _blowById[shot.Attacker]++;
                }
            }
            // A blow in close stopped on a weapon or a shield (UnitRenderer.Meetings.cs) rocks nobody.
            var met = MeetingOf(shot);
            if (!shot.Blocked && shot.Target != 0 && shot.Damage > 0 && !met.Stopped)
            {
                float hit = (now - shot.Tick + alpha - CombatRenderer.Flight(shot.Ranged, shot.Splash)) / Simulation.TicksPerSecond;
                if (hit >= 0) Redden(in shot);
                if (hit >= 0 && hit < FlinchSeconds)
                {
                    float f = Envelope(hit, FlinchSeconds) * (shot.Ranged ? 0.7f : 1f);
                    if (!_flinches.TryGetValue(shot.Target, out var was) || was.F < f)
                    {
                        float kx = (shot.ToX - shot.FromX).ToFloat(), kz = (shot.ToZ - shot.FromZ).ToFloat();
                        float k = Mathf.Sqrt(kx * kx + kz * kz);
                        _flinches[shot.Target] = k > 1e-4f ? (f, kx / k, kz / k) : (f, 0f, 0f);
                    }
                }
            }
            // What a shield stops knocks it back: what the rules say it stopped, and what it is drawn catching; not what
            // a weapon wards off (that knocks the weapon).
            if (shot.Target == 0 || met.Kind == MeetKind.Parried || !(shot.Blocked || met.Kind == MeetKind.Shielded)) continue;
            float since = (now - shot.Tick + alpha - CombatRenderer.Flight(shot.Ranged, shot.Splash)) / Simulation.TicksPerSecond;
            if (since < 0 || since >= JoltSeconds) continue;
            float jolt = Envelope(since, JoltSeconds);
            if (!_jolts.TryGetValue(shot.Target, out float had) || had < jolt) _jolts[shot.Target] = jolt;
        }
        // Combo moves throw their mark about: a rider checked on a spear is thrown back off it, rearing; a foe caught
        // in a pincer is jolted on towards the soldier before it; one that lives through a finisher is knocked back.
        // A cover's shield is knocked by the shot it catches, and a counter-charger goes in with its weapon high.
        _knocks.Clear();
        var combos = _sim.Combat.Combos;
        if (now < _knockSeen) _knockSeen = -1;
        foreach (var c in combos)
        {
            float since = (now - c.Tick + alpha) / Simulation.TicksPerSecond;
            bool fresh = c.Tick > _knockSeen;
            switch (c.Kind)
            {
                case ComboKind.ShieldCover:
                    since -= CombatRenderer.Flight(true, false) / Simulation.TicksPerSecond;
                    if (since > 0f && since < JoltSeconds && Envelope(since, JoltSeconds) is var caught && (!_jolts.TryGetValue(c.By, out float was) || was < caught))
                        _jolts[c.By] = caught;
                    break;
                case ComboKind.CounterCharge:
                    if (since > 0f && since < 0.9f)
                    {
                        float high = since < 0.15f ? since / 0.15f : 1f - Mathf.SmoothStep(0.5f, 0.9f, since);
                        if (!_flourishes.TryGetValue(c.By, out float held) || held < high) _flourishes[c.By] = high;
                    }
                    break;
                case ComboKind.SpearCheck:
                    Knock(c.Target, c.By, 0.9f, 0.4f, since, 0.6f, fresh);
                    break;
                case ComboKind.Pincer:
                    Knock(c.Target, c.By, 0.3f, 0f, since, 0.3f, fresh);
                    break;
                // A rider's charge (CombatSystem.Charges.cs): those it knocks off their feet go down as every knockdown does
                // (UnitRenderer.Downs.cs); one it cannot (a rider, a monster, a treant) is only shoved back.
                case ComboKind.ChargeImpact when !c.Killed && !KnockedDownAt(c.Target, c.Tick):
                    Knock(c.Target, c.By, 0.5f, 0.1f, since, 0.45f, fresh);
                    break;
                case ComboKind.Finisher when !c.Killed:
                {
                    int by = u.IndexOf(c.By);
                    if (by >= 0 && defs[u.Def[by]].IsRanged) since -= CombatRenderer.Flight(true, defs[u.Def[by]].Splash > Fix64.Zero) / Simulation.TicksPerSecond;
                    Knock(c.Target, c.By, 0.6f, 0.15f, since, 0.45f, fresh);
                    break;
                }
            }
        }
        if (combos.Count > 0) _knockSeen = Math.Max(_knockSeen, combos[^1].Tick);
    }

    /// <summary>True if unit <paramref name="id"/> was knocked off its feet at <paramref name="tick"/> (CombatSystem.Knockdowns).</summary>
    private bool KnockedDownAt(int id, long tick)
    {
        foreach (var k in _sim.Combat.Knockdowns)
            if (k.Unit == id && k.Tick == tick) return true;
        return false;
    }

    /// <summary>
    /// Unit <paramref name="target"/> thrown <paramref name="far"/> blocks on away from unit <paramref name="from"/> and
    /// <paramref name="up"/> off the ground by a combo move <paramref name="since"/> seconds ago, back in its place
    /// <paramref name="length"/> seconds on.
    /// </summary>
    private void Knock(int target, int from, float far, float up, float since, float length, bool fresh)
    {
        var u = _sim.Units;
        int t = u.IndexOf(target), f = u.IndexOf(from);
        if (fresh && t >= 0) ComboKnocks++;
        if (t < 0 || f < 0 || since <= 0f || since >= length) return;
        float kx = (u.X[t] - u.X[f]).ToFloat(), kz = (u.Z[t] - u.Z[f]).ToFloat();
        float k = Mathf.Sqrt(kx * kx + kz * kz);
        if (k < 1e-4f) return;
        float e = Envelope(since, length), hop = since / length;
        _knocks.TryGetValue(target, out var had);
        _knocks[target] = (had.X + kx / k * far * e, had.Z + kz / k * far * e, Math.Max(had.Up, up * 4f * hop * (1f - hop)));
    }
    /// <summary>
    /// How hard a knock <paramref name="t"/> seconds old still moves a unit, lasting <paramref name="length"/> seconds:
    /// up in the first 50 ms (eased, so it never jumps in a frame), then easing away.
    /// </summary>
    private static float Envelope(float t, float length)
    {
        const float Rise = 0.05f;
        if (t <= 0f || t >= length) return 0f;
        return t < Rise ? Mathf.SmoothStep(0f, Rise, t) : 1f - Mathf.SmoothStep(Rise, length, t);
    }

    /// <summary>
    /// A drawn height <paramref name="y"/> moving at <paramref name="v"/> eased towards <paramref name="target"/> one
    /// frame on: a critically damped spring, about a tenth of a second behind, so it neither jumps nor overshoots.
    /// </summary>
    private static (float Y, float V) Follow(float y, float v, float target, float delta)
    {
        const float Omega = 22f;
        float x = Omega * Math.Min(delta, 0.1f);
        float e = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = y - target;
        float temp = (v + Omega * change) * Math.Min(delta, 0.1f);
        return (target + (change + temp) * e, (v - Omega * temp) * e);
    }

    /// <summary>How quickly a unit takes up its fighting stance (the whole way in a fifth of a second, eased) and lets it go again (in half a second).</summary>
    private const float FightInPerSecond = 5f, FightOutPerSecond = 2f;
    /// <summary>How near (blocks beyond its reach) a unit closing on its target has its weapon up, ready.</summary>
    private const float ClosingBlocks = 2.5f;
    /// <summary>Fastest a unit turns, radians a second (a half turn in about a third of a second).</summary>
    private const float TurnPerSecond = 9f;

    /// <summary>
    /// Which way unit i wants to face, at (x, z) having moved (dx, dz) this tick: the way its shield wall faces; at
    /// what it fights while it stands and strikes; the way it walks; standing in formation, the way the formation
    /// faces; else nowhere new (zero).
    /// </summary>
    private (float X, float Z) FaceTowards(UnitStore u, int i, float x, float z, float dx, float dz)
    {
        if (u.ShieldWall[i]) return (u.WallX[i].ToFloat(), u.WallZ[i].ToFloat());
        // A siege tower faces the wall its bridge is let down onto.
        if (BridgeDown(i) is { } bridge) return (bridge.FaceX + 0.5f - x, bridge.FaceZ + 0.5f - z);
        if (TowerAt(i, out var wall) && wall.X >= 0) return (wall.X + 0.5f - x, wall.Z + 0.5f - z);
        bool moving = dx * dx + dz * dz > 1e-5f;
        // Standing cover for an archer (CombatSystem.Combos.cs): it faces the shooter, its shield between them.
        if (!moving && u.Covering[i] != 0 && u.IndexOf(u.CoverFrom[i]) is var shooter && shooter >= 0)
            return (u.X[shooter].ToFloat() - x, u.Z[shooter].ToFloat() - z);
        if (!moving || u.Cooldown[i] > 0)
        {
            int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
            if (t >= 0)
            {
                // At where that is drawn (UnitRenderer.Elbow.cs).
                var off = ElbowOf(u.Id[t]);
                return (u.X[t].ToFloat() + off.X - x, u.Z[t].ToFloat() + off.Z - z);
            }
            if (u.TargetBuilding[i] != 0 && _sim.Buildings.Get(u.TargetBuilding[i]) is { } b)
                return (b.X + b.Shape.SizeX * 0.5f - x, b.Z + b.Shape.SizeZ * 0.5f - z);
        }
        if (moving) return (dx, dz);
        // A boat lying still faces the way it was last turned (lying alongside an enemy it grapples, say).
        if (_sim.Content.Units[u.Def[i]].IsBoat && (u.FaceX[i] != Fix64.Zero || u.FaceZ[i] != Fix64.Zero))
            return (u.FaceX[i].ToFloat(), u.FaceZ[i].ToFloat());
        if (u.Formation[i] && u.Order[i] == UnitOrder.Idle && u.Target[i] == 0 && (u.FaceX[i] != Fix64.Zero || u.FaceZ[i] != Fix64.Zero))
            return (u.FaceX[i].ToFloat(), u.FaceZ[i].ToFloat());
        return (0, 0);
    }

    /// <summary>
    /// How high (metres) the ground lies round <paramref name="p"/> (metres, about on the ground), the step from one level to
    /// the next smoothed to a slope: for a siege engine's wheels and its crew's feet. Ground more than two levels up or
    /// down (a wall, a pit) does not count.
    /// </summary>
    private float GroundNear(Vector3 p)
    {
        float bs = ChunkMesher.BlockSize, x = p.X / bs - 0.5f, z = p.Z / bs - 0.5f;
        int x0 = Mathf.FloorToInt(x), z0 = Mathf.FloorToInt(z), level = Mathf.RoundToInt(p.Y / bs);
        float fx = x - x0, fz = z - z0;
        float At(int cx, int cz)
        {
            cx = Math.Clamp(cx, 0, _sim.World.SizeX - 1);
            cz = Math.Clamp(cz, 0, _sim.World.SizeZ - 1);
            int stand = Walk.NearestStandLevel(_sim.World, cx, cz, level, 2);
            return stand < 0 ? level : stand;
        }
        return Mathf.Lerp(Mathf.Lerp(At(x0, z0), At(x0 + 1, z0), fx), Mathf.Lerp(At(x0, z0 + 1), At(x0 + 1, z0 + 1), fx), fz) * bs;
    }

    /// <summary>Turns a yaw towards <paramref name="target"/>: easing in as it gets close, at most <see cref="TurnPerSecond"/>.</summary>
    private static float TurnTowards(float yaw, float target, float delta, float pace = 1f)
    {
        float diff = Mathf.Wrap(target - yaw, -Mathf.Pi, Mathf.Pi);
        float step = diff * (1f - Mathf.Exp(-delta * 12f * pace));
        float most = TurnPerSecond * pace * delta;
        return yaw + Math.Clamp(step, -most, most);
    }
    private float _time;

    /// <summary>Average milliseconds UpdateInstances has taken (all units, plain and detailed) since the first frame.</summary>
    public double AverageUpdateMs => _updates == 0 ? 0 : _updateMs / _updates;
    private double _updateMs;
    private int _updates;

    /// <summary>Of <see cref="AverageUpdateMs"/>, the average spent animating detailed units and uploading them.</summary>
    public string DetailSplit => _detail.Frames == 0 ? "-" : $"{_detail.PlaceMs / _detail.Frames:F2}/{_detail.UploadMs / _detail.Frames:F2}";

    /// <summary>Units drawn detailed last frame.</summary>
    public int DetailedCount => _detail.Drawn;
    private ShaderMaterial _material = null!;

    /// <summary>
    /// The town's totem carved over its pole (a goblin's wooden pole, an ogre's stone idol): a band for each
    /// block of the pole still standing (from the plinth up), the top one a head, all painted in the holder's
    /// colour. Nothing while it is down.
    /// </summary>
    private void WriteTotem(CityState town, float bs)
    {
        if (_sim.Cities.Totem(town) is not { } totem) return;
        WriteTotem(totem, town.Holder >= 0 ? TeamColors[town.Holder & 7] : Neutral, bs);
    }

    /// <summary>The totem carved over the pole of totem building <paramref name="totem"/>, painted <paramref name="colour"/>.</summary>
    private void WriteTotem(Building totem, Color colour, float bs)
    {
        if (BuildingModels.Shows(_sim, totem)) return; // sculpted: there is no pole to carve
        var def = totem.Def;
        int x = def.SizeX / 2 + totem.X, z = def.SizeZ / 2 + totem.Z;
        int top = 0;
        while (top + 1 < def.Height && _sim.World.Get(x, totem.Y + top + 1, z) == def.Wall) top++;
        if (top == 0) return;
        float px = (x + 0.5f) * bs, pz = (z + 0.5f) * bs;
        var (bands, head) = _totems[def.Id];
        for (int y = 1; y < top; y++) Write(bands, 1, 0, px, (totem.Y + y) * bs, pz, colour);
        Write(head, 1, 0, px, (totem.Y + top) * bs, pz, colour);
    }

    public static readonly string ShaderCode = @"
shader_type spatial;
render_mode cull_back;
uniform float slice_y = 100000.0;
varying vec3 v_team;
varying vec4 v_col;
varying float v_world_y;
// A hive unit molting or soft after it is drawn paler: its new shell not yet hardened (custom alpha 2 + paleness).
varying float v_pale;
// A unit sick with Clan Kage's plague is drawn a sickly green (custom alpha 4 + how green).
varying float v_sick;
// A unit in the Deepfolk's swarm frenzy is flushed an angry red (custom alpha 6 + how red).
varying float v_frenzy;
// A unit a basilisk's stare is turning to stone is drawn greying to a statue (custom alpha 10 + how far).
varying float v_stone;
varying float v_char;
// Colours are picked as on screen (sRGB) and turned linear for lighting, like the terrain's.
vec3 linear_of(vec3 c) { return mix(c, c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878), 0.85); }
void vertex() {
    v_team = INSTANCE_CUSTOM.rgb;
    v_col = COLOR;
    v_pale = INSTANCE_CUSTOM.a > 1.5 && INSTANCE_CUSTOM.a < 3.5 ? clamp(INSTANCE_CUSTOM.a - 2.0, 0.0, 1.0) : 0.0;
    v_sick = INSTANCE_CUSTOM.a > 3.5 && INSTANCE_CUSTOM.a < 5.5 ? clamp(INSTANCE_CUSTOM.a - 4.0, 0.0, 1.0) : 0.0;
    v_frenzy = INSTANCE_CUSTOM.a > 5.5 && INSTANCE_CUSTOM.a < 7.5 ? clamp(INSTANCE_CUSTOM.a - 6.0, 0.0, 1.0) : 0.0;
    v_stone = INSTANCE_CUSTOM.a > 9.5 && INSTANCE_CUSTOM.a < 11.5 ? clamp(INSTANCE_CUSTOM.a - 10.0, 0.0, 1.0) : 0.0;
    v_char = INSTANCE_CUSTOM.a > 13.5 ? clamp(INSTANCE_CUSTOM.a - 14.0, 0.0, 1.0) : INSTANCE_CUSTOM.a > 11.5 ? clamp(INSTANCE_CUSTOM.a - 12.0, 0.0, 1.0) : 0.0;
    v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
    if (v_world_y > slice_y) discard;
    vec3 albedo = v_col.a < 0.5 ? v_team * v_col.r : v_col.rgb;
    albedo = mix(mix(mix(albedo, vec3(0.93, 0.86, 0.74), v_pale), vec3(0.52, 0.62, 0.22), v_sick), vec3(0.86, 0.16, 0.10), v_frenzy);
    albedo = mix(albedo, vec3(0.56, 0.55, 0.52), v_stone);
    ALBEDO = linear_of(mix(albedo, vec3(0.08, 0.07, 0.065), 0.93 * v_char));
    ROUGHNESS = 0.9;
}
";

    public ShaderMaterial Material => _material;
    /// <summary>Hides detailed units above <paramref name="y"/> metres, as the height slice does.</summary>
    public void SetDetailSlice(float y) => _detail.SetSlice(y);

    /// <summary>F7 turns detailed units on and off, to compare the looks and the frame time.</summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F7 })
        {
            DetailedUnits.Enabled = !DetailedUnits.Enabled;
            GD.Print($"Detailed units {(DetailedUnits.Enabled ? "on" : "off")}");
        }
    }

    /// <summary>The colour of a load of each good.</summary>
    public static Color LoadColor(Good g) => g switch
    {
        Good.Food => new Color(0.85f, 0.2f, 0.3f),
        Good.Wood => new Color(0.6f, 0.4f, 0.2f),
        Good.Stone => new Color(0.62f, 0.62f, 0.64f),
        Good.IronOre => new Color(0.72f, 0.42f, 0.28f),
        Good.Coal => new Color(0.13f, 0.13f, 0.15f),
        _ => new Color(0.78f, 0.82f, 0.9f),
    };

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _yawById = new float[1024];
        _fog = fog;
        Array.Clear(_waterById);
        Array.Clear(_shiftById); // whoever was on a ladder as the last match ended
        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        var defs = sim.Content.Units;
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        _batchByOwnerDef = new Batch[Simulation.WildPlayer + 1][];
        _modelByOwnerDef = new string[Simulation.WildPlayer + 1][];
        _crewByOwner = new string[Simulation.WildPlayer + 1];
        _worldBox = worldBox;
        _detail = new DetailedUnits();
        AddChild(_detail);
        _detail.Init(worldBox);
        _detail.Ground = GroundNear;
        for (int owner = 0; owner <= Simulation.WildPlayer; owner++)
        {
            string faction = sim.Economy.Faction(owner).Id;
            _crewByOwner[owner] = UnitModels.ForFaction("worker", faction);
            var row = _batchByOwnerDef[owner] = new Batch[defs.Count];
            var models = _modelByOwnerDef[owner] = new string[defs.Count];
            for (int d = 0; d < defs.Count; d++)
            {
                string model = models[d] = UnitModels.ForFaction(defs[d].Model, faction);
                if (!_batches.TryGetValue(model, out var batch))
                {
                    var mm = new MultiMesh
                    {
                        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                        UseColors = true,
                        UseCustomData = true,
                        Mesh = UnitModels.Build(model),
                    };
                    var node = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = _material, CustomAabb = worldBox };
                    AddChild(node);
                    batch = new Batch { Mesh = mm };
                    _batches[model] = batch;
                }
                row[d] = batch;
            }
        }
        foreach (int player in sim.Match.Players) _detail.WarmCrew(_crewByOwner[player]);
        var loads = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = UnitModels.Build("load"),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = loads, MaterialOverride = _material, CustomAabb = worldBox });
        _loads = new Batch { Mesh = loads };
        _batches["load"] = _loads;
        // City-state totems: a carved band per block of the pole, and a head on the top one (hewn faces in the low-poly look).
        Batch Totem(string model, bool carved = false)
        {
            var mesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = carved ? UnitModels.BuildCarved(model) : UnitModels.Build(model),
            };
            AddChild(new MultiMeshInstance3D { Multimesh = mesh, MaterialOverride = _material, CustomAabb = worldBox });
            var batch = new Batch { Mesh = mesh };
            _batches[model] = batch;
            return batch;
        }
        _staff = Totem("dusk_staff_bearer");
        // Gargoyles by day (MonsterSystem.Gargoyles.cs): the same unit drawn as its weathered statue while it is stone.
        _stoneByDef = new Batch?[defs.Count];
        for (int d = 0; d < defs.Count; d++)
            if (defs[d].Stone != null) _stoneByDef[d] = _batches.TryGetValue(defs[d].Model + "_stone", out var sb) ? sb : Totem(defs[d].Model + "_stone");
        _towerDown = Totem("siege_tower_down");
        foreach (var city in sim.Content.CityStates)
            if (city.Totem is { } t && !_totems.ContainsKey(t.Id)) _totems[t.Id] = (Totem(t.Id + "_band", true), Totem(t.Id + "_head", true));
        // The wild lairs' totems (the giant spiders' at the bottom of their hill caves).
        foreach (var monster in sim.Content.WildMonsters)
            if (monster.Lair?.Totem is { } t && !_totems.ContainsKey(t.Id)) _totems[t.Id] = (Totem(t.Id + "_band", true), Totem(t.Id + "_head", true));

        AddDens();
    }

    /// <summary>The look of each kind of monster's den, by monster id, built once (see <see cref="AddDens"/>).</summary>
    private readonly Dictionary<string, Mesh> _denMeshes = new();
    /// <summary>How many of the lairs (in <see cref="MonsterSystem.Lairs"/> order) have been looked at for a den.</summary>
    private int _densSeen;

    /// <summary>Dens drawn so far, one for each lair but the dusk tree's (see <see cref="AddDens"/>).</summary>
    public int DenCount => _dens.Count;
    /// <summary>How many kinds of monster have a den drawn in a look of their own (not the plain "den").</summary>
    public int DenLooks
    {
        get
        {
            int n = 0;
            foreach (var id in _denMeshes.Keys) if (UnitModels.Has("den_" + id)) n++;
            return n;
        }
    }

    /// <summary>
    /// The dens of the lairs placed since last time, which stay where they are until a player uses one: at match
    /// start, and those a pack founds as it spreads, or test mode puts down. Each kind of monster's den has its own
    /// look (issue #307: "den_&lt;monster id&gt;" in <see cref="UnitModels"/>, else the plain "den"). Every lair has one
    /// but the dusk warden's, whose lair is the dusk tree itself; a den no faction has a prize at is only a look.
    /// </summary>
    private void AddDens()
    {
        var lairs = _sim.Monsters.Lairs;
        float bs = ChunkMesher.BlockSize;
        for (; _densSeen < lairs.Count; _densSeen++)
        {
            var lair = lairs[_densSeen];
            if (lair.Monster.Lair!.DuskTree || lair.Monster.Lair.Vault || lair.Monster.Stone != null) continue; // the tree, the vault or the plinths are its den
            string id = lair.Monster.Id;
            if (!_denMeshes.TryGetValue(id, out var mesh))
            {
                string look = UnitModels.Has("den_" + id) ? id : "den";
                // The low-poly look draws each den in faceted shapes (LowPolyDens); the voxel looks keep the voxel dens.
                mesh = ChunkRenderer.LowPoly && LowPolyDens.Has(look) ? LowPolyDens.Build(look) : null;
                _denMeshes[id] = mesh ??= UnitModels.Build(look == "den" ? "den" : "den_" + id);
            }
            var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = _material, Position = new Vector3(lair.X + 0.5f, lair.Y, lair.Z + 0.5f) * bs };
            AddChild(node);
            _dens.Add((node, lair));
        }
    }

    /// <summary>Updates every instance. <paramref name="alpha"/> is how far we are between the last tick and the next (0..1).</summary>
    public void UpdateInstances(float alpha, float delta)
    {
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        var u = _sim.Units;
        if (_strikeOfDef.Length != _sim.Content.Units.Count)
        {
            _strikeOfDef = new Strike[_sim.Content.Units.Count];
            for (int d = 0; d < _strikeOfDef.Length; d++) _strikeOfDef[d] = StrikeOf(_sim.Content.Units[d]);
        }
        FindActs(alpha);
        foreach (var b in _batches.Values) b.Count = 0;
        for (int i = 0; i < u.Count; i++)
        {
            BatchOf(i).Count++;
            if (u.CarryAmount[i] > 0) _loads.Count++;
        }
        GatherCorpses(alpha);
        foreach (var corpse in _corpses) _batchByOwnerDef[corpse.Death.Owner & 7][corpse.Death.Def].Count++;
        foreach (var piece in Showpieces)
            if (_batches.TryGetValue(piece.Model, out var plain)) plain.Count++;
        foreach (var extra in Extras)
            if (_batches.TryGetValue(extra.Model, out var plain)) plain.Count++;
        foreach (var town in _sim.Cities.Towns)
        {
            if (town.Def.Totem is not { } t) continue;
            var (bands, head) = _totems[t.Id];
            head.Count++;
            bands.Count += t.Height;
        }
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Monster.Lair!.Totem is not { } t || !_totems.TryGetValue(t.Id, out var batches)) continue;
            batches.Head.Count++;
            batches.Bands.Count += t.Height;
        }
        foreach (var b in _batches.Values)
        {
            int needed = Math.Max(16, b.Count);
            if (b.Mesh.InstanceCount < needed)
            {
                int cap = (int)Math.Min(int.MaxValue / 2, 1L << (int)Math.Ceiling(Math.Log2(needed)));
                b.Mesh.InstanceCount = cap;
                b.Buffer = new float[cap * FloatsPerInstance];
            }
            b.Count = 0;
        }

        float bs = ChunkMesher.BlockSize;
        _time += delta;
        Strokes.Clear();
        TornTails.Clear();
        ClearWater();
        _detail.BeginFrame(delta);
        _frame++;
        FindBlocks(alpha);
        FindDowns();
        FindFrights();
        FindAmbushes(); // UnitRenderer.Ambush.cs
        FindAils();
        FindChores();
        FindSnares();
        FindRooters();
        FindArrivals();
        HiveMoments.Clear();
        FindBurns();
        FindMeetings();
        bool detailed = DetailedUnits.Enabled;
        var camera = GetViewport()?.GetCamera3D();
        var eye = camera?.GlobalPosition ?? Vector3.Zero;
        FindElbowRoom(eye, detailed && camera != null, delta);
        _frustumCount = 0;
        if (camera != null)
            foreach (var plane in camera.GetFrustum())
                if (_frustumCount < _frustum.Length) _frustum[_frustumCount++] = plane;
        var defs = _sim.Content.Units;
        int beside = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (!_fog.Shows(i)) continue;
            // A kraken is drawn whole by KrakenRenderer.cs: its shadow under the water, its mantle and arms at the surface.
            if (defs[u.Def[i]].Lair?.Kraken != null) continue;
            // An ooze is drawn as a heap of wobbling jelly by OozeRenderer.cs.
            if (defs[u.Def[i]].Ooze != null) continue;
            // A mimic is drawn as the chest it poses as, and the chest with teeth it is, by MimicRenderer.cs.
            if (defs[u.Def[i]].Mimic != null) continue;
            // A burrower under the ground: the churned earth over it is drawn by BurrowRenderer.cs, and near enough the
            // rocks on its back cutting the turf (UnitRenderer.Burrows.cs). Coming up, it rises out of the ground.
            if (u.Delving[i])
            {
                int did = u.Id[i];
                if (did >= _burrowedById.Length) Array.Resize(ref _burrowedById, Math.Max(did + 1, _burrowedById.Length * 2));
                _burrowedById[did] = true;
                DrawUnder(i, alpha, eye, detailed);
                continue;
            }
            var b = BatchOf(i);
            float px = u.PrevX[i].ToFloat(), pz = u.PrevZ[i].ToFloat();
            float cx = u.X[i].ToFloat(), cz = u.Z[i].ToFloat();
            float x = Mathf.Lerp(px, cx, alpha), z = Mathf.Lerp(pz, cz, alpha);
            (x, z) = SeatedAt(_sim, i, x, z, alpha);
            int id = u.Id[i];
            // Making room for those about it (UnitRenderer.Elbow.cs), it stands a little off its place.
            var elbow = ElbowOf(id);
            (x, z) = (x + elbow.X, z + elbow.Z);
            // Thrown about by a combo move (see FindBlocks): drawn off its place for a moment, and off the ground.
            bool knocked = _knocks.TryGetValue(id, out var thrown);
            if (knocked) (x, z) = (x + thrown.X, z + thrown.Z);
            // Knocked off its feet (UnitRenderer.Downs.cs): lying a little way off, or getting up from there.
            var down = StepDown(i, id, alpha, ref x, ref z);
            // Its nerve going or gone (UnitRenderer.Panic.cs): thrown back a moment as it breaks before it runs.
            var going = new Vector2(cx - px, cz - pz) * Simulation.TicksPerSecond + ElbowPace(id);
            float pace = going.Length();
            var fright = StepPanic(i, id, defs[u.Def[i]], alpha, delta, down != null || knocked || u.Subdued[i] || u.Asleep[i] > 0 || u.Engulfed[i] != 0 || u.Aboard[i] != 0, ref x, ref z, ref pace);
            // A farmer out on its row or another worker at its post, or on its way there or back (FieldRenderer.cs).
            bool afield = FieldRenderer.OutAt(id, ref x, ref z, ref pace, out float rowX, out float rowZ);
            // A hunter, standing a moment after its shot and by its kill (UnitRenderer.Hunters.cs).
            var hunter = StepHunter(i, id, alpha, ref x, ref z, ref pace, out float lag);
            float rise = afield ? FieldRenderer.ShiftOf(id).Y : lag;
            float y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + rise + DeckUnder(_sim, i) + ChunkRenderer.GroundDrop(x, u.Y[i] + Mathf.RoundToInt(rise), z);
            // Over a chasm opening or closing, it rides the ground down or up.
            y = SpellRenderer.Carried(x, z, u.Y[i], y);

            if (id >= _yawById.Length) Array.Resize(ref _yawById, Math.Max(id + 1, _yawById.Length * 2));
            if (id >= _drawnById.Length) Array.Resize(ref _drawnById, _yawById.Length);
            // Stepping up or down a block takes a tick; drawn, it rises or drops over a few frames instead of popping.
            // Up a ladder or a wall, down one or off a ledge, it is on its way (UnitRenderer.Climbs.cs); any other jump of
            // more than a block and a half (boarding, say) is drawn as it is.
            ref var drawn = ref _drawnById[id];
            (x, y, z) = StepClimb(i, id, x, y, z, alpha, delta, _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)], out var climb);
            if (climb != null || !drawn.Seen || Math.Abs(y - drawn.Y) > 1.5f) (drawn.Y, drawn.VY) = (y, 0f);
            else (drawn.Y, drawn.VY) = Follow(drawn.Y, drawn.VY, y, delta);
            y = drawn.Y;
            (drawn.X, drawn.Z, drawn.Seen) = (x, z, true);
            // Boarders crossing onto an enemy deck (or pirates coming back off a prize) leap from rail to rail.
            if (u.Aboard[i] != 0) (x, y, z) = Leap(id, u.Aboard[i], x, y, z, alpha);
            else if (_decks.Count > 0) _decks.Remove(id);
            // A lurking monster lying in the water sinks to its eyes, and rises as it comes out at someone.
            if (id >= _sinkById.Length) Array.Resize(ref _sinkById, Math.Max(id + 1, _sinkById.Length * 2));
            // A Reptilian lying in the water sinks too; Clan Kage's shinobi and kunoichi hiding crouch low.
            float sinkTo = _sim.Combat.Hiding(i) || _sim.Monsters.LyingInWait(i) || _sim.Armies.Hidden(i) && !AmbushLooks ? HidingCrouch : _sim.Armies.Hidden(i) ? HidingCrouch * 0.25f : _sim.Monsters.Submerged(i) || _sim.Combat.Lurking(i) ? SubmergedSink : 0f;
            // A burrower digging in sinks into the ground as it digs; one just come up rises out of it, fast after a burst.
            if (_sim.Monsters.DelveOf(id) is { Under: false } digging && defs[u.Def[i]].Lair?.Burrow is { } burrow)
                sinkTo = BurrowSink * Math.Clamp((float)(_sim.Tick - digging.Since) / Math.Max(1, burrow.DigTicks), 0f, 1f);
            // Near enough to be drawn in its pieces, it digs and comes up with its own body (UnitRenderer.Burrows.cs).
            bool digsItself = DigsItself(i, new Vector3(x, y, z) * bs, eye, detailed);
            if (digsItself) _sinkById[id] = sinkTo = 0f;
            else if (id < _burrowedById.Length && _burrowedById[id])
            {
                _burrowedById[id] = false;
                _sinkById[id] = BurrowSink;
            }
            float sinkRate = _sinkById[id] > sinkTo && sinkTo == 0f && _sinkById[id] > SubmergedSink ? 4.5f : 3f;
            _sinkById[id] = Mathf.MoveToward(_sinkById[id], sinkTo, delta * sinkRate);
            y -= _sinkById[id];
            if (knocked) y += thrown.Up;
            // Held by a web, by roots or by the ice, or down in quicksand (UnitRenderer.Snares.cs).
            var snare = StepSnare(i, id, defs[u.Def[i]], alpha, delta, down != null || knocked || climb != null || u.Aboard[i] != 0 || u.Engulfed[i] != 0 || u.Asleep[i] > 0 && u.Petrified[i] == 0 || _sim.Combat.Aloft(i), x, ref y, z, pace);
            // Standing in water, wading through it or swimming (UnitRenderer.Water.cs).
            StepWater(i, id, x, y, z, delta, climb != null || knocked || down != null);
            // On fire, or smoking and black from it (UnitRenderer.Burns.cs).
            var burn = StepBurn(i, id, defs[u.Def[i]], alpha, delta, u.Aboard[i] != 0 || u.Engulfed[i] != 0 || _sim.Combat.Aloft(i), x, y, z, pace, out float scorched);
            float dx = cx - px, dz = cz - pz;
            // Fighting: the blend from walking to fighting eases in and out, so the weapon arm never jumps between the
            // two poses. It fights while it has a target and is striking or standing at it; chasing, it walks.
            if (id >= _fightById.Length) Array.Resize(ref _fightById, _yawById.Length);
            bool fighting = (u.Target[i] != 0 || u.TargetBuilding[i] != 0) && (u.Cooldown[i] > 0 || dx * dx + dz * dz < 1e-5f);
            // Closing on the unit it is after, it has its weapon up before it gets there.
            bool closing = false, inReach = false;
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is int foe and >= 0)
            {
                float ex = u.X[foe].ToFloat() - cx, ez = u.Z[foe].ToFloat() - cz, near = defs[u.Def[i]].Range.ToFloat() + ClosingBlocks;
                inReach = ex * ex + ez * ez < near * near;
                closing = !fighting && inReach;
            }
            // Working (building, chopping, mining, farming, fishing) at its job: the same blend into the work's motion.
            // With the tool for its trade, where it has the hands for one (UnitRenderer.Trades.cs).
            var trade = fighting || u.Job[i] == UnitJob.None ? new Trade(Strike.Jab) : TradeOf(_sim, i);
            if (trade.Tool != DetailedUnits.Tool.None && !Handy(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)])) trade = trade.Tool == DetailedUnits.Tool.Bow ? new Trade(Strike.Jab) : new Trade(WorkOf(u.Job[i]));
            bool hunts = hunter != null && trade.Tool == DetailedUnits.Tool.Bow && Hunts(hunter, alpha);
            if (hunts) trade = trade with { Style = Strike.Hunt };
            var work = trade.Style != Strike.Jab && (hunts || dx * dx + dz * dz < 1e-5f) && AtTrade(_sim, i) && !(afield && FieldRenderer.WorkOf(id) is not { AtIt: true }) ? trade.Style : Strike.Jab;
            // A soldier digging in (CombatSystem.FieldWorks.cs): a spade at a trench, a mallet at stakes, a barricade or a camp.
            int digAt = -1;
            if (work == Strike.Jab && !fighting && u.Job[i] == UnitJob.None && dx * dx + dz * dz < 1e-5f && _sim.Combat.Works.Count > 0
                && (digAt = _sim.Combat.Digging(u.Id[i])) >= 0)
            {
                bool trench = _sim.Combat.Works[digAt].Kind == FieldWorkKind.Trench;
                bool handy = DetailedUnits.Trades && Handy(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]);
                trade = !handy ? new Trade(trench ? Strike.Hoe : Strike.Hammer)
                    : trench ? new Trade(Strike.Dig, DetailedUnits.Tool.Spade, Heap: true) : new Trade(Strike.Hammer, DetailedUnits.Tool.Mallet, Low: _sim.Combat.Works[digAt].Kind == FieldWorkKind.Stakes);
                work = trade.Style;
            }
            // A prisoner (Units/PrisonerSystem.cs): on its knees with its hands up, marched bowed with them bound, kneeling
            // bound at the town hall, or hammering away there when put to work.
            var captive = u.Subdued[i] && _sim.Prisoners.All.Count > 0 ? _sim.Prisoners.Of(id) : null;
            if (captive is { Stage: PrisonerStage.Working } && work == Strike.Jab && dx * dx + dz * dz < 1e-5f)
            {
                trade = new Trade(Strike.Hammer, DetailedUnits.Trades && Handy(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]) ? DetailedUnits.Tool.Hammer : DetailedUnits.Tool.None);
                work = trade.Style;
            }
            if (captive != null || _captiveById.ContainsKey(id))
            {
                bool kneel = captive is { Stage: PrisonerStage.Yielding or PrisonerStage.Held or PrisonerStage.WinningOver } && dx * dx + dz * dz < 1e-5f;
                bool bound = captive is { Stage: not PrisonerStage.Yielding and not PrisonerStage.Working };
                var was = _captiveById.GetValueOrDefault(id);
                // It goes down fast as it gives up and gets up more slowly; its hands are tied a moment after it is led off.
                var now = (Mathf.MoveToward(was.Kneel, kneel ? 1f : 0f, delta * (kneel ? 2.6f : 1.6f)),
                    Mathf.MoveToward(was.Bound, bound ? 1f : 0f, delta * 1.8f));
                if (captive == null && now.Item1 == 0f && now.Item2 == 0f) _captiveById.Remove(id);
                else _captiveById[id] = now;
                y -= 0.35f * now.Item1; // a unit too far off to be drawn in detail sinks as it kneels
            }
            // A healer with someone to tend (and no blows or work of its own): its staff comes up before each heal. Behind
            // the line with an enemy only in sight it is tending, not fighting; trading blows itself, it fights.
            float healIn = 0f;
            bool tending = (!fighting || (u.Cooldown[i] == 0 && !inReach && u.TargetBuilding[i] == 0)) && !closing && work == Strike.Jab
                && defs[u.Def[i]].Heal > 0 && detailed
                && new Vector3(x * bs, y * bs, z * bs).DistanceSquaredTo(eye) < DetailedUnits.Distance * DetailedUnits.Distance
                && Tends(i, defs[u.Def[i]], alpha, out healIn);
            // A druid singing a beast over (Friends of the wood, see MonsterSystem.Befriend.cs): standing by the calm beast it
            // lifts its staff to it again and again, light gathering at the staff each time, as a healer tends.
            bool coaxing = !fighting && !closing && work == Strike.Jab && detailed && _sim.Monsters.CoaxingCount > 0
                && _sim.Monsters.CoaxingBy(u.Id[i]) is { Ticks: > 0 }
                && new Vector3(x * bs, y * bs, z * bs).DistanceSquaredTo(eye) < DetailedUnits.Distance * DetailedUnits.Distance;
            if (coaxing)
            {
                Room(u.Id[i]);
                _tendById[u.Id[i]] = _sim.Monsters.CoaxingBy(u.Id[i])!.Value.Beast;
                tending = true;
            }
            // A caster that has just moved the ground with a terrain spell (and has struck no blow since) works it with its
            // whole body while the ground moves. The spell is cast at a stroke, so it is in the pose at once.
            float castSince = 0f;
            var castKind = SpellRenderer.Kind.WallRise;
            var castAt = Vector3.Zero;
            bool conjuring = false;
            int castBlow = -1;
            if (detailed && _spells != null && work == Strike.Jab && _spells.CastBy(id, out long castTick, out castKind, out castAt))
            {
                Room(id);
                castSince = (_sim.Tick - 1 - castTick + alpha) / Simulation.TicksPerSecond;
                conjuring = castSince >= 0f && castSince < DetailedUnits.ConjureTime && _hitTickById[id] <= castTick && u.Rout[i] == 0 && u.Asleep[i] == 0;
            }
            // A mana spell cast at a stroke (CastWatch): thrown at its mark (a sleep, a pall, a curse), driven into the
            // ground (a rune; and the crouch it comes out of the shadows in), or lifted to the sky (a glamour).
            if (!conjuring && detailed && _spells != null && work == Strike.Jab && _spells.Casts.CastBy(id, out var mana))
            {
                Room(id);
                castSince = (_sim.Tick - 1 - mana.Tick + alpha) / Simulation.TicksPerSecond;
                conjuring = castSince >= 0f && castSince < DetailedUnits.ConjureTime && _hitTickById[id] <= mana.Tick && u.Rout[i] == 0 && u.Asleep[i] == 0;
                castAt = mana.To;
                castBlow = mana.Kind switch
                {
                    CastWatch.Kind.Sleep or CastWatch.Kind.Darkness or CastWatch.Kind.Curse => DetailedUnits.ConjureHurl,
                    CastWatch.Kind.Glamour => 0,
                    _ => 1,
                };
            }
            // A caster channelling a grand spell (Rts.Sim.Units.GrandSpellSystem): its staff planted, heaved up and held to the
            // sky, trembling, the whole while; as the spell lands it brings it down at the spot.
            if (!conjuring && detailed && work == Strike.Jab && GrandRitual(id) is { } grand)
            {
                Room(id);
                float elapsed = (_sim.Tick - 1 - grand.Started + alpha) / Simulation.TicksPerSecond;
                float hold = DetailedUnits.ConjurePlant + DetailedUnits.ConjureHeave + DetailedUnits.ConjureHold * 0.5f;
                castSince = grand.Landed ? hold + (_sim.Tick - 1 - grand.Lands + alpha) / Simulation.TicksPerSecond * 1.4f : Math.Min(elapsed, hold);
                conjuring = castSince >= 0f && castSince < DetailedUnits.ConjureTime && u.Asleep[i] == 0;
                castAt = new Vector3((grand.X + 0.5f) * bs, grand.Y * bs, (grand.Z + 0.5f) * bs);
                castBlow = 0;
                _grandPoses++;
            }
            tending &= !conjuring;
            bool stance = fighting || closing || work != Strike.Jab || tending || conjuring;
            // Done with its work it goes straight about its business: a tool comes down of itself, and nobody has its guard up
            // for having chopped a tree.
            if (id >= _pliedById.Length) Array.Resize(ref _pliedById, _yawById.Length);
            if (stance) _pliedById[id] = work != Strike.Jab && trade.Tool != DetailedUnits.Tool.None;
            else if (_pliedById[id]) (_pliedById[id], _fightById[id]) = (false, 0f);
            _fightById[id] = Mathf.MoveToward(_fightById[id], stance ? 1f : 0f, delta * (stance ? FightInPerSecond : FightOutPerSecond));
            if (conjuring) _fightById[id] = Math.Max(_fightById[id], Math.Min(1f, castSince / 0.1f));
            float fight = Mathf.SmoothStep(0f, 1f, _fightById[id]);
            // It turns towards where it wants to face, easing in and never faster than a steady turning speed, so a
            // sudden new heading is a quick turn instead of a snap.
            var (fx, fz) = digAt >= 0 ? DigFacing(digAt, x, z) : work != Strike.Jab && !hunts ? WorkFacing(i, x, z) : FaceTowards(u, i, x, z, dx, dz);
            if (hunter != null && !fighting && HuntFacing(hunter, x, z, hunts) is { } quarry) (fx, fz) = quarry;
            // Standing, it turns to the one it tends.
            if (tending && dx * dx + dz * dz < 1e-5f && u.IndexOf(_tendById[id]) is int tended and >= 0)
                (fx, fz) = (u.X[tended].ToFloat() - x, u.Z[tended].ToFloat() - z);
            // A boss turns to where its move will land.
            if (_acts.Count > 0 && defs[u.Def[i]].Boss != null && MoveFacing(id, out var mark)) (fx, fz) = (mark.X / bs - x, mark.Z / bs - z);
            if (afield && !fighting && rowX * rowX + rowZ * rowZ > 0f) (fx, fz) = (rowX, rowZ);
            // On a face, to that; running after where it should be, the way it runs.
            if (climb != null && ClimbFacing(climb, x, z, bs) is { } facing) (fx, fz) = (facing.X, facing.Y);
            // And to the ground it is moving.
            if (conjuring && dx * dx + dz * dz < 1e-5f) (fx, fz) = (castAt.X / bs - x, castAt.Z / bs - z);
            if (fx * fx + fz * fz > 1e-6f) _yawById[id] = TurnTowards(_yawById[id], Mathf.Atan2(fx, fz), delta, IsEngine(defs[u.Def[i]]) ? HeavyTurn : IsCart(defs[u.Def[i]]) ? CartTurn : climb != null ? 1.8f : 1f);
            float yaw = _yawById[id];
            // Molting: it shudders where it stands, its shell splitting, and is drawn pale until the new one hardens.
            float pale = 0f;
            bool molts = false;
            if (u.Molting[i] > 0)
            {
                // (Close up it climbs out of the old one: see UnitRenderer.Hive.cs.)
                molts = Hive && _detail.Sheds(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]);
                if (!molts)
                {
                    yaw += Mathf.Sin(_time * 30f + id) * 0.15f;
                    y -= 0.08f;
                }
                pale = 0.75f;
            }
            else if (u.Soft[i] > 0) pale = 0.6f;
            // An illusion of yours (the Fey's Glamour) shimmers pale, so you know it from the real thing; to the enemy it
            // looks like any other.
            // A restless shade of a haunted ruin (World/RuinSystem.Haunts.cs): pale as mist and drifting off the ground, a
            // shimmer running through it; in a lit wardfire's glow it thickens and sinks, solid enough to cut.
            else if (defs[u.Def[i]].Incorporeal > 0)
            {
                bool bared = _sim.Ruins.Bared(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                pale = (bared ? 0.3f : 0.62f) + 0.12f * (0.5f + 0.5f * Mathf.Sin(_time * 4.2f + id));
                y += (bared ? 0.08f : 0.3f) + 0.1f * Mathf.Sin(_time * 1.9f + id * 0.7f);
            }
            else if (u.Illusion[i] > 0 && u.Owner[i] == PlayerControl.LocalPlayer)
            {
                pale = 0.45f + 0.2f * (0.5f + 0.5f * Mathf.Sin(_time * 6f + id));
                y += 0.06f * Mathf.Sin(_time * 3f + id);
            }
            // Outlined in the Fey's faerie fire: a pale witch-light that flickers quickly over it, to friend and foe alike.
            if (pale == 0f && u.Glowing[i] > 0) pale = 0.4f + 0.3f * (0.5f + 0.5f * Mathf.Sin(_time * 13f + id * 1.7f));
            // Sick with Clan Kage's plague: a sickly green that comes and goes.
            float sick = pale == 0f && u.Plagued[i] > 0 ? 0.4f + 0.15f * (0.5f + 0.5f * Mathf.Sin(_time * 4f + id)) : 0f;
            // Eaten by the Deepfolk's acid: a fizzing green, quicker than the plague's.
            if (sick == 0f && pale == 0f && u.Corroded[i] > 0) sick = 0.55f + 0.2f * (0.5f + 0.5f * Mathf.Sin(_time * 11f + id));
            // In the Deepfolk's swarm frenzy: flushed red, the more the bigger the swarm, throbbing.
            int frenzy = pale == 0f && sick == 0f ? _sim.Combat.FrenzyOf(i) : 0;
            if (frenzy > 0) sick = -(0.15f + 0.3f * Math.Min(1f, frenzy / 40f) * (0.75f + 0.25f * Mathf.Sin(_time * 7f + id)));
            // In the Orcs' blood rage: flushed a deep red that pulses like a heartbeat.
            else if (pale == 0f && sick == 0f && _sim.Combat.Raging(i)) sick = -(0.35f + 0.15f * Mathf.Max(0f, Mathf.Sin(_time * 9f + id)));
            // Swallowed by an ooze (CombatSystem.Oozes.cs): inside the jelly OozeRenderer.cs draws round it, struggling and then
            // limp (see DetailedUnits.Jelly.cs), or, for what has no such bones or is seen from far off, curled up on its side
            // and turning slowly. Green with it, and for a while after it is let out.
            bool swallowed = u.Engulfed[i] != 0;
            DetailedUnits.JellyMotion inside = default;
            if (swallowed || (id < _slimedById.Length && _slimedById[id] > 0f))
                Swallowed(id, swallowed, delta, ref x, ref y, ref z, ref yaw, ref sick, out inside);
            if (down != null) y += DownFacing(down, alpha, ref yaw);
            // In a harpy's talons, or carrying one off, falling from them or landing (UnitRenderer.Talons.cs).
            Taloned(i, id, delta, alpha, ref x, ref y, ref z, ref yaw, out var talons);
            // Crouched in cover in an ambush, or leaping out of it (UnitRenderer.Ambush.cs).
            var ambush = down == null && !swallowed ? Ambushed(i, id, delta, alpha, x, ref y, z, yaw) : default;
            float s = Mathf.Sin(yaw), c = Mathf.Cos(yaw);
            var team = TeamColors[LookOwner(i) & 7];
            // A skinchanger in disguise (MonsterSystem.Skinchangers.cs) wears the shape of the worker it poses as; every
            // few seconds its borrowed skin ripples, a pale shiver that a watchful player can catch.
            if (u.Guise[i] != 0 && pale == 0f && Mathf.PosMod(_time + id * 0.37f, 7f) < 0.25f)
                pale = 0.35f + 0.3f * Mathf.Sin(Mathf.PosMod(_time + id * 0.37f, 7f) * Mathf.Pi * 4f);
            // Under a basilisk's stare (CombatSystem.Gaze.cs): grey stone creeping up it from the feet, the faster the
            // nearer the line, falling back once the stare is gone; turned to stone, a statue (see DetailShader.Stone).
            float stone = StoneShown(i, id, delta);
            // Asleep under the Fey's enchanted sleep: it lies on its side where it fell, breathing slowly. A dragon asleep on
            // its hoard (MonsterSystem.Dragon.cs) is drawn standing over it, its wings folded, as it would be awake.
            // A gargoyle turned to stone is still in the core's sleep, but drawn as a statue, not lying down.
            bool asleep = u.Asleep[i] > 0 && defs[u.Def[i]].Dragon == null && u.Stone[i] == 0 && u.Petrified[i] == 0
                // Struck by a thrown sleep: it drops as the spell lands on it, not as it is cast (CombatRenderer.Casts.cs).
                && u.Asleep[i] <= _sim.Content.Combat.Slumber.Ticks - (int)(CastWatch.LandsAfter(CastWatch.Kind.Sleep) * Simulation.TicksPerSecond + 0.5f);
            // Lying down in full detail it rests on the ground; the plain figure tipped over about its feet is lifted onto it.
            float lift = 0f;
            if (swallowed)
            {
                asleep = true;
                // Lying on its side its head points along (-c, s) (see Write): drawn back by half its length, so the body,
                // not its feet, is at the middle of the ooze.
                x += c * 0.75f;
                z -= s * 0.75f;
            }
            else if (asleep)
            {
                lift = 0.3f;
                y += 0.02f * Mathf.Sin(_time * 1.5f + id);
            }
            // Staggered by a dwarf's hammer blow (the Dwarves' Staggering blows): it reels where it stands, swaying side to side.
            else if (u.Staggered[i] > 0 && down == null && !(Ails && detailed && _detail.Ails(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]))) yaw += Mathf.Sin(_time * 14f + id) * 0.3f;
            // Reeling from a combo's set-up (CombatSystem.Combos.cs): it sways off balance, wider and slower, wide open.
            else if (u.Reeling[i] > 0 && down == null && !(Ails && detailed && _detail.Ails(_modelByOwnerDef[LookOwner(i) & 7][LookDef(i)]))) yaw += Mathf.Sin(_time * 9f + id) * 0.45f;
            // Held by the Elves' grasping roots: sunk to the ankles in the ground, twisting to tear free.
            else if (u.Entangled[i] > 0 && !Snares)
            {
                y -= 0.18f;
                yaw += Mathf.Sin(_time * 22f + id) * 0.12f;
            }

            // The match won (see MatchFinale): the winners not in a fight cheer, arms up and down and now and then a jump.
            float cheer = 0f;
            if (Cheering != null && fight < 0.2f && !asleep && !defs[u.Def[i]].Machine && !defs[u.Def[i]].IsBoat && Cheering(u.Owner[i]))
            {
                float beat = _time * 3.1f + (id & 31) * 0.7f;
                cheer = 0.55f + 0.45f * Mathf.Sin(beat);
                y += 0.22f * Mathf.Max(0f, Mathf.Sin(beat * 0.5f + 1f)) * (((id >> 1) & 1) == 0 ? 1f : 0.45f);
            }
            // A boss coming down near it: rocked as the ground shakes, then, a foe of the boss, cheering (UnitRenderer.BossFalls.cs).
            if (_bossFalls.Count > 0 && !asleep && !swallowed && !defs[u.Def[i]].Machine && !defs[u.Def[i]].IsBoat)
                BossAftermath(i, id, x, z, fight, alpha, ref y, ref cheer);
            // Diving out of harm it saw coming (CombatSystem.Dodge.cs): a forward roll the way it runs (DetailedUnits.Dodge.cs);
            // seen too far off for its limbs, a hop.
            float tumble = 0f;
            if (u.Dived[i] > 0 && !asleep && !swallowed)
            {
                float t = (float)((_sim.Tick - 1 + (double)alpha - u.Dived[i]) / CombatSystem.DiveTicks);
                if (t > 0f && t < 1f)
                {
                    tumble = t;
                    _rolling++;
                }
            }
            var at = new Vector3(x * bs, y * bs, z * bs);
            string model = _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)];
            if (u.Stone[i] > 0 && _stoneByDef[u.Def[i]] != null) model += "_stone";
            if (down != null) DownLands(down, model, at);
            float d2 = at.DistanceSquaredTo(eye);
            bool close = detailed && camera != null && !_sim.DuskTree.HasStaff(i) && _detail.Covers(model, d2) && InView(at);
            // What it carries: a cart drawn in full has it in its bed, a mule or a pony on a pack frame, and one on two legs on
            // its shoulder, its back or in its arms (DetailedUnits.Burdens.cs); for the rest, a plain box on the back.
            bool bears = close && !defs[u.Def[i]].Flies && _detail.Carries(model, d2);
            if (u.CarryAmount[i] > 0 && !bears && !(close && Detail.Sculpted.Machines && IsLed(defs[u.Def[i]]))) Write(_loads, c, s, x * bs, y * bs, z * bs, LoadColor(u.Carry[i]));
            if (close)
            {
                if (id >= _phaseById.Length)
                {
                    Array.Resize(ref _phaseById, _yawById.Length);
                    Array.Resize(ref _strideById, _yawById.Length);
                    Array.Resize(ref _speedById, _yawById.Length);
                }
                if (id >= _flyById.Length)
                {
                    Array.Resize(ref _flyById, Math.Max(id + 1, _yawById.Length));
                    Array.Resize(ref _diveById, _flyById.Length);
                }
                if (id >= _guardById.Length) Array.Resize(ref _guardById, Math.Max(id + 1, _yawById.Length));
                // Walk cycle: one stride every 1.6 blocks walked; the stride eases in and out. The speed it walks at is
                // smoothed, so a tick where it waits on its path does not jerk its legs to a stop and off again.
                float speed = pace;
                float ease = 1f - Mathf.Exp(-delta * 10f);
                _speedById[id] = Mathf.Lerp(_speedById[id], speed, ease);
                _strideById[id] = Mathf.Lerp(_strideById[id], _speedById[id] > 0.05f ? 1f : 0f, 1f - Mathf.Exp(-delta * 8f));
                _phaseById[id] = Mathf.PosMod(_phaseById[id] + _speedById[id] * delta * Mathf.Tau / _detail.StrideBlocks(model), Mathf.Tau);
                Room(id);
                var def = defs[u.Def[i]];
                ref var mo = ref _motionById[id];
                mo.Walk = _phaseById[id];
                mo.Stride = _strideById[id];
                mo.Speed = _speedById[id] * bs;
                mo.Way = !Elbows || climb != null || afield || hunter != null || fright.Panic > 0f ? 0f : WayOf(id, going, yaw, delta);
                if (mo.Stride > 0.5f && pace > 0.4f && MathF.Cos(mo.Way) < 0.7f) _footwork++;
                mo.Fight = fight;
                // A rider running down its foe: its lance comes down as its mount gathers speed (CombatSystem.Charges.cs).
                float running = def.Role == UnitRole.Cavalry ? _sim.Combat.GallopOf(i) / (float)CombatSystem.GallopPercent : 0f;
                mo.Charge = Mathf.MoveToward(mo.Charge, Mathf.SmoothStep(0.2f, 0.75f, running), delta * (running > 0f ? 2.5f : 4f));
                mo.Death = null;
                mo.Down = null;
                mo.Burden = DetailedUnits.Burden.None;
                if (bears) Bear(i, work, ref mo);
                if (hunter != null && !AtKill(hunter, alpha)) mo.Burden = DetailedUnits.Burden.None;
                Ply(i, in trade, work != Strike.Jab, x, y, z, ref mo);
                mo.Hunt = hunter != null ? HuntOf(hunter, alpha) : default;
                if (def.Flies)
                {
                    // On the wing while it is off the ground or going somewhere; diving while it drops or swoops low.
                    // Its legs do not walk in the air.
                    int ground = _sim.Movement.GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                    bool aloft = u.Y[i] > ground || u.PrevY[i] > ground || _speedById[id] > 0.3f;
                    bool diving = u.Y[i] < u.PrevY[i] || u.Low[i] > 0;
                    _flyById[id] = Mathf.Lerp(_flyById[id], aloft ? 1f : 0f, 1f - Mathf.Exp(-delta * 6f));
                    _diveById[id] = Mathf.Lerp(_diveById[id], diving && aloft ? 1f : 0f, 1f - Mathf.Exp(-delta * 9f));
                    mo.Fly = _flyById[id];
                    mo.Dive = _diveById[id];
                    mo.Stride *= 1f - mo.Fly;
                }
                else (mo.Fly, mo.Dive) = (0f, 0f);
                if (work != Strike.Jab)
                {
                    // Work keeps a steady beat of the match's own clock, each worker a little out of step with the next.
                    (mo.Blow, mo.Since, float beat) = BeatOf(_sim, i, work, _sim.Tick - 1 + (double)alpha);
                    mo.Style = work;
                    mo.Period = beat;
                    mo.Until = beat - mo.Since;
                    mo.Finisher = -1;
                }
                else if (conjuring)
                {
                    // The ground it moves: raised (a wall, ice out of the water, trees out of the ground) or opened (a
                    // chasm) and pressed down (a flood).
                    mo.Style = Strike.Conjure;
                    mo.Period = DetailedUnits.ConjureTime;
                    mo.Since = castSince;
                    mo.Until = 0f;
                    mo.Blow = castBlow >= 0 ? castBlow : castKind is SpellRenderer.Kind.ChasmOpen or SpellRenderer.Kind.FloodSink ? 1 : 0;
                    mo.Finisher = -1;
                    // The light of the spell at its staff: there with the cast, and going out as the ground comes to rest.
                    float held = DetailedUnits.ConjurePlant + DetailedUnits.ConjureHeave;
                    _gatherById[id] = castBlow == DetailedUnits.ConjureHurl
                        // Thrown: the light swells as it draws back and goes with the throw.
                        ? castSince < CastWatch.Release ? castSince / CastWatch.Release : Math.Clamp(1f - (castSince - CastWatch.Release) / 0.12f, 0f, 1f)
                        : Math.Clamp(1f - (castSince - held) / DetailedUnits.ConjureHold, 0f, 1f) * Math.Min(1f, castSince / 0.06f);
                    _conjured++;
                }
                else if (coaxing)
                {
                    // Its song in a steady beat on the match's clock: the staff lifted to the beast, held, and let down.
                    float beat = CoaxBeat;
                    float t = ((_sim.Tick + id * 7) % (long)(beat * Simulation.TicksPerSecond) + alpha) / Simulation.TicksPerSecond;
                    mo.Style = Strike.Tend;
                    mo.Period = beat;
                    mo.Since = t;
                    mo.Until = Math.Max(0f, beat - t);
                    mo.Blow = (int)((_sim.Tick + id * 7) / (long)(beat * Simulation.TicksPerSecond));
                    mo.Finisher = -1;
                    float gather = mo.Until > DetailedUnits.TendWind ? 0f : (1f - mo.Until / DetailedUnits.TendWind) * fight;
                    _gatherById[id] = Mathf.MoveToward(_gatherById[id], gather, delta * 5f);
                    _tendingById[id] = _frame;
                    _coaxPoses++;
                }
                else if (tending)
                {
                    // Its heals as the rules give them, and the next as its time comes round.
                    mo.Style = Strike.Tend;
                    mo.Period = def.HealTicks / (float)Simulation.TicksPerSecond;
                    mo.Since = Math.Max(0f, (_sim.Tick - 1 - _healTickById[id] + alpha) / Simulation.TicksPerSecond);
                    mo.Until = healIn;
                    mo.Blow = _healsById[id];
                    mo.Finisher = -1;
                    // The light it will give gathers at its staff as that is lifted, and goes with the heal.
                    float gather = mo.Since < 0.1f || healIn <= 0f || healIn > DetailedUnits.TendWind ? 0f : (1f - healIn / DetailedUnits.TendWind) * fight;
                    _gatherById[id] = mo.Since < 0.1f ? 0f : Mathf.MoveToward(_gatherById[id], gather, delta * 5f);
                    _tendingById[id] = _frame;
                }
                else
                {
                    // Its blows as they land (see FindBlocks), and the next one as its attack cooldown runs out.
                    mo.Style = _strikeOfDef[u.Def[i]];
                    mo.Period = def.AttackTicks / (float)Simulation.TicksPerSecond;
                    mo.Since = Math.Max(0f, (_sim.Tick - 1 - _hitTickById[id] + alpha) / Simulation.TicksPerSecond);
                    mo.Until = fighting && u.Cooldown[i] > 0 ? Math.Max(0f, (u.Cooldown[i] - alpha) / Simulation.TicksPerSecond) : 0f;
                    mo.Blow = _blowById[id];
                    // A blow in close that looks like it will kill is a finishing stroke: wound up heavier, brought down harder.
                    if (fighting && !def.IsRanged && mo.Until > 0f && mo.Until < 0.5f && u.Target[i] != 0 && u.IndexOf(u.Target[i]) is int prey and >= 0
                        && (u.Hp[prey] <= def.Damage || u.Reeling[prey] > 0)) // a reeling foe gets the finishing stroke (CombatSystem.Combos.cs)
                        _finishById[id] = mo.Blow + 1;
                    mo.Finisher = _finishById[id] > 0 ? _finishById[id] : -1;
                    // A caster's staff: the light is gone with the spell, and gathers again for the next.
                    if (mo.Style == Strike.Cast)
                        _gatherById[id] = mo.Since < 0.1f ? 0f : Mathf.MoveToward(_gatherById[id], GatherOf(in mo), delta * 5f);
                }
                bool drawnBefore = drawn.Detailed >= _frame - 2;
                drawn.Detailed = _frame;
                // Its blows stopped on a foe's weapon or shield, and its own weapon or shield brought to a foe's blow.
                Meet(i, id, ref mo, alpha, work == Strike.Jab && !conjuring && !tending && !def.IsRanged);
                // A shield comes up while an enemy attacks from the front, and is knocked back by a blow it stops.
                bool threatened = id < _threatById.Length && _threatById[id] == _frame;
                _guardById[id] = Mathf.MoveToward(_guardById[id], threatened ? 1f : 0f, delta * GuardPerSecond);
                mo.Guard = Mathf.SmoothStep(0f, 1f, _guardById[id]);
                mo.Jolt = _jolts.GetValueOrDefault(id);
                // A blow that gets through knocks it the way the blow goes, in its own frame.
                if (_flinches.TryGetValue(id, out var knock))
                    (mo.Flinch, mo.FlinchX, mo.FlinchZ) = (knock.F, knock.X * c - knock.Z * s, knock.X * s + knock.Z * c);
                else mo.Flinch = 0f;
                mo.Flourish = Math.Max(_flourishes.GetValueOrDefault(id), cheer) * (1f - fright.Panic);
                mo.Fright = fright;
                mo.Snare = snare;
                mo.Burn = burn;
                if (IsEngine(def))
                {
                    // A siege engine: its crew, and for a tower the wall it lets its bridge down onto.
                    mo.Crew = _crewByOwner[u.Owner[i] & 7];
                    (mo.Reach, mo.Lower) = TowerAt(i, out var wall) ? (wall.Rungs * bs, wall.Down < 1f ? wall.Down + alpha / EconomySystem.TowerDeployTicks : 1f) : (0f, 0f);
                    if (def.Ram) mo.Room = RoomAhead(i, x, z, yaw) * bs;
                }
                else if (IsLed(def))
                {
                    // An ox and its cart, a mule, a pony: whoever leads it, and what a cart has in its bed.
                    mo.Crew = _crewByOwner[u.Owner[i] & 7];
                    (mo.Cargo, mo.LoadColor) = u.CarryAmount[i] > 0 ? CargoOf(u.Carry[i]) : (DetailedUnits.Cargo.None, default);
                    mo.Load = u.CarryAmount[i] / (float)Math.Max(1, def.Carry);
                }
                else if (_detail.IsShip(model))
                {
                    // A ship: its crew, and whether they are fishing.
                    mo.Crew = SailorOf(i, def);
                    mo.AtWork = u.Job[i] == UnitJob.Fish && u.Phase[i] == JobPhase.Working;
                }
                if (def.Boss != null) BossMove(id, ref mo);
                if (digsItself) BurrowMotion(i, id, alpha, def, ref mo);
                (mo.Kneel, mo.Bound) = _captiveById.TryGetValue(id, out var cap) ? (cap.Kneel, cap.Bound) : (0f, 0f);
                if (mo.Kneel > 0f) at.Y += 0.35f * mo.Kneel * bs; // the detailed rig kneels on its own legs
                mo.Tumble = tumble;
                mo.Drift = def.Incorporeal > 0 ? 1f : 0f;
                (mo.Glare, mo.Stare) = def.Gaze != null ? GlareOf(i, id, delta) : (0f, 0f);
                mo.Wash = def.Incorporeal > 0 ? DetailShader.Ghostly + Math.Clamp(pale, 0.01f, 1f) : stone > 0f ? DetailShader.Stone + stone : WashOf(pale, sick, 0f);
                if (mo.Wash == 0f) mo.Wash = scorched;
                // Put to sleep it drops where it stands and curls up on its side, and gets up again as it wakes; swallowed,
                // it is curled up already. The dead lie still on their backs.
                mo.Asleep = Lying(id, asleep, swallowed || !drawnBefore, def.Role == UnitRole.Monster ? 0.45f : 1f, delta) > 0f;
                mo.Jelly = inside.Held && _detail.Struggles(model) ? inside : default;
                mo.Talons = talons;
                mo.Ambush = ambush;
                if (mo.Jelly.Held) mo.Asleep = false;
                if (mo.Asleep)
                    mo.Death = new DetailedUnits.Death(_lyingById[id], false, !def.Undead, false);
                else if (down != null && !mo.Jelly.Held) DownMotion(down, ref mo);
                if (def.Stone != null) GargoyleMotion(i, id, alpha, delta, def, ref mo);
                WaterMotion(id, ref mo);
                GoreMotion(i, id, def, delta, !drawnBefore, ref mo);
                ClimbMotion(climb, at.Y, model, ref mo);
                ArrivalMotion(climb, ref mo);
                AilMotion(i, id, def, model, at, yaw, delta, alpha, down != null || mo.Asleep || mo.Jelly.Held || mo.Tumble > 0f || mo.Climb.Grip > 0f || mo.Kneel > 0f || u.Frozen[i] > 0 || u.Aboard[i] != 0, ref mo);
                ChoreMotion(i, id, def, model, ref at, ref yaw, pace, fight, delta, alpha, down != null || mo.Asleep || mo.Jelly.Held || mo.Tumble > 0f || mo.Climb.Grip > 0f || mo.Kneel > 0f || snare.Any || mo.Fly > 0.05f || u.Frozen[i] > 0 || u.Aboard[i] != 0, ref mo);
                TailMotion(i, id, yaw, alpha, team, ref mo);
                HiveMotion(i, id, alpha, model, yaw, team, ref at, ref mo);
                RootMotion(i, id, def, model, at, yaw, pace, delta, climb != null || down != null || mo.Asleep || snare.Any || u.Aboard[i] != 0, drawnBefore, ref mo);
                EvolveMotion(i, id, alpha, model, at, yaw, team, d2, pace, ref mo);
                NoteTimesUp(i, id, model, at, yaw, team, def);
                if (_detail.Add(model, at, d2, yaw, team, in mo, _time, id))
                {
                    // A ship drawn in its parts from too far off for its crew to be: they are still seen aboard.
                    foreach (var (sailor, stands, faces) in _detail.FarCrew)
                        if (_batches.TryGetValue(sailor, out var hands))
                        {
                            Write(hands, Mathf.Cos(faces), Mathf.Sin(faces), stands.X, stands.Y, stands.Z, team);
                            beside++;
                        }
                    _detail.FarCrew.Clear();
                    // A stroke of an axe at a tree bites into the trunk where its head comes down.
                    if (Throws(work) && Struck(id, work, in mo, at, yaw, alpha) && work == Strike.Chop)
                        CutTree(i, Strokes[^1].Tipped ? Strokes[^1].Tip.Y / bs : float.NaN, coarse: false);
                    continue;
                }
            }
            // Chopping at a tree too far off to see the strokes of: the cut in the trunk still grows, on the same beat.
            if (work == Strike.Chop)
            {
                Room(id);
                int beat = StrokeAt(work, id, _sim.Tick - 1 + (double)alpha).Stroke;
                if (beat != _struckById[id])
                {
                    _struckById[id] = beat;
                    CutTree(i, float.NaN, coarse: true);
                }
            }
            if (tumble > 0f) y += 0.5f * MathF.Sin(MathF.PI * tumble);
            // A siege tower with its bridge down is drawn as tall as the wall it reaches, the bridge level with the top.
            float tall = BridgeDown(i) is { } bridge ? bridge.Rungs * 8f / UnitModels.TowerBridgeVoxels : 1f;
            Write(b, c, s, x * bs, (y + lift) * bs, z * bs, team, pale, sick, asleep, tall, down != null ? DownTip(down) : PanicTip(in fright, id, pace > 0.3f), stone);
            // Too far off for a siege engine's parts to be told, its crew are still seen at it.
            if (detailed && IsEngine(defs[u.Def[i]]) && _batches.TryGetValue(_crewByOwner[u.Owner[i] & 7], out var crew))
                foreach (var stand in _detail.CrewStands(model))
                {
                    Write(crew, c, s, (x + stand.X * c + stand.Y * s) * bs, y * bs, (z - stand.X * s + stand.Y * c) * bs, team);
                    beside++;
                }
            // Nor is whoever leads a beast ever out of sight.
            if (detailed && IsLed(defs[u.Def[i]]) && _detail.LeadStand(model) is { } lead && _batches.TryGetValue(_crewByOwner[u.Owner[i] & 7], out var leader))
            {
                Write(leader, c, s, (x + lead.X * c + lead.Y * s) * bs, y * bs, (z - lead.X * s + lead.Y * c) * bs, team);
                beside++;
            }
        }
        // Counted only once every unit is drawn: a frame that broke off says nothing (see DescribeBeside).
        _besideNow = beside;
        _besideMost = Math.Max(_besideMost, beside);
        EndClimbs();
        DrawCorpses(alpha, detailed && camera != null, eye);
        foreach (var town in _sim.Cities.Towns)
            if (_fog.HasSeen(town.X, town.Z)) WriteTotem(town, bs);
        foreach (var lair in _sim.Monsters.Lairs)
            if (_sim.Monsters.TotemOf(lair) is { } totem && _fog.HasSeen(lair.X, lair.Z)) WriteTotem(totem, Neutral, bs);
        // Showpieces (--golems, --showcase): models that are not units of the rules, standing still and breathing;
        // plain where they would be, if they have a plain model.
        var standing = new DetailedUnits.Motion { Finisher = -1, Since = 100f };
        for (int k = 0; k < Showpieces.Count; k++)
        {
            var (model, at, yaw, team) = Showpieces[k];
            if (detailed && camera != null && _detail.Add(model, at, at.DistanceSquaredTo(eye), yaw, team, in standing, _time, -1 - k)) continue;
            if (_batches.TryGetValue(model, out var plain)) Write(plain, Mathf.Cos(yaw), Mathf.Sin(yaw), at.X, at.Y, at.Z, team);
        }
        for (int k = 0; k < Posers.Count && detailed && camera != null; k++)
        {
            var poser = Posers[k];
            _labShove = Vector3.Zero;
            var (mo, round) = PoseOf(poser, k);
            if (mo.Snare.Any) _held.Add((-1000 - k - 100000 * (round & 1), mo.Snare, poser.At + new Vector3(0f, mo.Lifted, 0f), poser.Yaw, poser.At.Y, _detail.Tall(poser.Model), _detail.OnFourLegs(poser.Model)));
            if (mo.Burn.Any)
                AddBurning(poser.Moves == null ? -1000 - k - 100000 * (round & 1) : -1000 - k, mo.Burn, poser.At, poser.Yaw, poser.Model, new Vector3(MathF.Sin(poser.Yaw), 0f, MathF.Cos(poser.Yaw)) * (mo.Speed * bs));
            // A new id each round, so it stands up again at once rather than easing up off the ground.
            _detail.Add(poser.Model, poser.At + new Vector3(0f, mo.Lifted, 0f) + _labShove, poser.At.DistanceSquaredTo(eye), poser.Yaw, poser.Team, in mo, _time, poser.Moves == null ? -1000 - k - 100000 * (round & 1) : -1000 - k);
        }
        foreach (var e in Extras)
        {
            var mo = e.Motion;
            if (e.Works) KeepBeat(e.Id, ref mo, alpha);
            if (detailed && camera != null && InView(e.At)
                && _detail.Add(e.Model, e.At, e.At.DistanceSquaredTo(eye), e.Yaw, e.Team, in mo, _time, e.Id))
            {
                if (e.Works) StruckBench(e.Id, in mo, e.At, e.Yaw, alpha);
                continue;
            }
            if (_batches.TryGetValue(e.Model, out var plain))
                Write(plain, Mathf.Cos(e.Yaw), Mathf.Sin(e.Yaw), e.At.X, e.At.Y, e.At.Z, e.Team, tall: e.Tall, tip: e.Tip);
        }
        AddDens();
        foreach (var (node, lair) in _dens) node.Visible = !lair.Used && _fog.HasSeen(lair.X, lair.Z); // a used den is gone

        // Old shells the hive has climbed out of (UnitRenderer.Hive.cs).
        DrawHusks(alpha, detailed && camera != null, eye);
        DrawGoers(alpha, detailed && camera != null, eye);
        // Tails shed, thrashing where they fell (Detail/DetailedUnits.Tails.cs).
        if (detailed && camera != null) _detail.DrawLooseTails(eye, at => InView(at) && _fog.Sees(Mathf.FloorToInt(at.X / bs), Mathf.FloorToInt(at.Z / bs)));

        _detail.EndFrame();
        foreach (var b in _batches.Values)
        {
            RenderingServer.MultimeshSetBuffer(b.Mesh.GetRid(), b.Buffer);
            b.Mesh.VisibleInstanceCount = b.Count;
        }
        _updateMs += (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        _updates++;
    }

    private readonly Plane[] _frustum = new Plane[6];
    private int _frustumCount;

    /// <summary>How far outside the camera's view (metres) a unit is still posed: its shadow and its weapon may reach in.</summary>
    private const float ViewMargin = 3f;

    /// <summary>
    /// Whether a unit standing at <paramref name="at"/> is in the camera's view, or near enough outside it to show:
    /// those that are not are drawn with their plain models, which cost nothing to pose.
    /// </summary>
    private bool InView(Vector3 at)
    {
        for (int k = 0; k < _frustumCount; k++)
            if (_frustum[k].DistanceTo(at) > ViewMargin) return false;
        return true;
    }

    /// <summary>
    /// A gargoyle up close (DetailedUnits.Perch.cs): crouched on its plinth while it is stone, trembling as it cracks
    /// awake, and the stretch it wakes with, timed from the core's note of its waking (MonsterSystem.Changes).
    /// </summary>
    private void GargoyleMotion(int i, int id, float alpha, float delta, UnitDef def, ref DetailedUnits.Motion mo)
    {
        var u = _sim.Units;
        if (id >= _perchById.Length) Array.Resize(ref _perchById, Math.Max(id + 1, _perchById.Length * 2));
        bool stone = u.Stone[i] > 0;
        // Into the crouch on its springs over half a second; out of it at once as the stone bursts.
        _perchById[id] = stone ? Mathf.MoveToward(_perchById[id], 1f, delta * 2.2f) : 0f;
        mo.Perch = Mathf.SmoothStep(0f, 1f, _perchById[id]);
        int crackTicks = def.Stone!.CrackTicks;
        mo.Crack = stone && u.Crack[i] > 0 && crackTicks > 0 ? Math.Clamp(1f - (u.Crack[i] - alpha) / crackTicks, 0f, 1f) : 0f;
        mo.Wake = 0f;
        if (stone) { (mo.Fly, mo.Dive, mo.Stride) = (0f, 0f, 0f); return; }
        double now = _sim.Tick - 1 + (double)alpha;
        foreach (var change in _sim.Monsters.Changes)
            if (change.Id == id && change.Kind == StoneChangeKind.Woke)
            {
                float t = (float)((now - change.Tick) / Simulation.TicksPerSecond) / DetailedUnits.WakeSeconds;
                if (t >= 0f && t < 1f) mo.Wake = t;
            }
        // The stretch is done standing: it takes to the wing as it ends.
        if (mo.Wake > 0f) mo.Fly *= Mathf.SmoothStep(0.6f, 1f, mo.Wake);
    }

    /// <summary>Seconds a siege tower of the lab takes to come to its wall and leave it again.</summary>
    private const float TowerLoopSeconds = 11f;

    /// <summary>What poser <paramref name="k"/> is doing now (see <see cref="Poser"/>), and which round of its loop it is on.</summary>
    private (DetailedUnits.Motion Motion, int Round) PoseOf(in Poser p, int k)
    {
        int id = -1000 - k;
        var mo = new DetailedUnits.Motion { Style = p.Style, Finisher = -1, Period = p.Period, Since = 100f, Crew = _detail.TakesPeople(p.Model) ? LabCrew : null };
        float t = _time + k * 0.07f;
        if (p.Model is "cart" or "caravan" or "pack_pony")
        {
            // Half a load of one thing after another, then the whole of it, and none.
            int part = (int)(t / 1.5f) % 9;
            (mo.Cargo, mo.LoadColor) = part % 3 == 2 ? (DetailedUnits.Cargo.None, default) : CargoOf(part < 3 ? Good.Wood : part < 6 ? Good.Stone : Good.Food);
            mo.Load = part % 3 == 0 ? 0.5f : 1f;
        }
        if (p.Mode == "strike" && p.Model == "siege_tower")
        {
            // Come to a wall (each along the row to a higher one), its bridge let down, left a while, and up again.
            float u = Mathf.PosMod(t, TowerLoopSeconds), down = EconomySystem.TowerDeployTicks / (float)Simulation.TicksPerSecond;
            if (u > 1.5f && u < TowerLoopSeconds - 3f) (mo.Reach, mo.Lower) = ((3 + 2 * p.Kind) * ChunkMesher.BlockSize, Math.Min(1f, (u - 1.5f) / down));
            return (mo, 0);
        }
        float pace = 4f * Mathf.Tau / _detail.StrideBlocks(p.Model); // the walk cycle at four blocks a second
        switch (p.Mode)
        {
            case "idle":
                return (mo, 0);
            case "fly":
                // Up on the wing, swooping down into a dive now and then (the dragon and the harpies: Motion.Fly).
                mo.Fly = 1f;
                mo.Dive = Mathf.SmoothStep(3f, 3.4f, Mathf.PosMod(t, 5f)) * (1f - Mathf.SmoothStep(4.4f, 4.9f, Mathf.PosMod(t, 5f)));
                return (mo, 0);
            case "land":
                // Coming down to land, walking a little, and taking off again, every eight seconds.
            {
                float u = Mathf.PosMod(t, 8f);
                mo.Fly = 1f - Mathf.SmoothStep(0.5f, 2f, u) + Mathf.SmoothStep(6f, 7.5f, u);
                mo.Stride = Mathf.SmoothStep(2.5f, 3f, u) * (1f - Mathf.SmoothStep(5f, 5.5f, u));
                mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
                mo.Speed = LabSpeed * mo.Stride;
                return (mo, (int)MathF.Floor(t / 8f));
            }
            case "walk":
                mo.Stride = 1f;
                mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
                mo.Speed = LabSpeed;
                return (mo, 0);
            case "wade" or "swim":
            {
                // In water to a man's waist: standing in it, wading on, and standing again; or swimming in the middle.
                float u = Mathf.PosMod(t, 8f), on = Mathf.SmoothStep(1.6f, 2.1f, u) * (1f - Mathf.SmoothStep(7f, 7.5f, u));
                mo.Stride = on;
                mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
                mo.Speed = LabSpeed * 0.7f * on;
                (mo.Water, mo.Wade) = (0.45f, Mathf.SmoothStep(0.2f, 0.6f, u));
                if (p.Mode == "swim") mo.Swim = Mathf.SmoothStep(2f, 2.4f, u) * (1f - Mathf.SmoothStep(6.6f, 7f, u));
                return (mo, 0);
            }
            case "trades":
                return (LabTrade(k, t), 0);
            case "carry":
            {
                // Every kind of goods in turn (the next in the row a kind on), five seconds each: lifted, borne off at a walk, laid
                // by for work, lifted again, borne on and thrown off.
                const float each = 6.5f;
                int n = (int)(t / each) + k;
                float u = Mathf.PosMod(t, each);
                var good = (n % 6) switch { 0 => Good.Wood, 1 => Good.Food, 2 => Good.Stone, 3 => Good.CutStone, 4 => Good.Planks, _ => Good.Iron };
                if (u is > 0.4f and < 5.9f)
                {
                    mo.Burden = BurdenOf(good);
                    (_, mo.LoadColor) = CargoOf(good);
                    mo.Load = 1f;
                }
                mo.LaidBy = mo.AtWork = u is > 2.6f and < 3.9f;
                (mo.Style, mo.Period, mo.Until, mo.Since) = (Strike.Chop, 1.1f, Mathf.PosMod(-t, 1.1f), Mathf.PosMod(t, 1.1f));
                mo.Fight = Mathf.SmoothStep(2.8f, 3.1f, u) * (1f - Mathf.SmoothStep(3.7f, 3.9f, u));
                mo.Stride = Mathf.SmoothStep(0.8f, 1.1f, u) * (1f - Mathf.SmoothStep(2.4f, 2.6f, u)) + Mathf.SmoothStep(4.2f, 4.5f, u) * (1f - Mathf.SmoothStep(5.7f, 5.9f, u));
                mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
                mo.Speed = LabSpeed * mo.Stride;
                return (mo, 0);
            }
            case "climb":
            {
                // Up a face hand over hand (the first in the row slowly, the next fast, and so on), over the edge, back
                // first over it and down again, letting go for the last of it, and up off its knees. Lifted as it goes
                // (Lifted): there is nothing in the lab to climb.
                const float up = 3f, top = 0.5f, rest = 0.7f;
                float rate = k % 2 == 0 ? 0.6f : 2.3f, tall = _detail.HeightOf(p.Model), rise = 2.4f * tall;
                float going = rise / rate, u = Mathf.PosMod(t, 2f * (going + top) + rest + up);
                var climb = new DetailedUnits.ClimbMotion { Ahead = _detail.ClimbRoom(p.Model), Rails = true };
                float edge = rise + 0.62f * tall, feet = 0f;
                if (u < going) (feet, climb.Grip, climb.Pace) = (u * rate, Math.Min(1f, u / 0.15f), rate);
                else if ((u -= going) < top) (feet, climb.Grip, climb.Over, climb.Pace) = (rise + 0.62f * tall * Mathf.SmoothStep(0f, 0.75f, u / top), 1f - Mathf.SmoothStep(0.5f, 0.9f, u / top), u / top, rate);
                else if ((u -= top) < rest) feet = edge;
                else if ((u -= rest) < top) (feet, climb.Grip, climb.Over, climb.Pace) = (edge - 0.62f * tall * Mathf.SmoothStep(0.25f, 1f, u / top), Mathf.SmoothStep(0f, 0.4f, u / top), 1f - u / top, -rate);
                else if ((u -= top) < going * 0.7f) (feet, climb.Grip, climb.Pace) = (rise - u * rate, 1f, -rate);
                else
                {
                    u -= going * 0.7f;
                    feet = Math.Max(0f, 0.3f * rise - 8.5f * u * u);
                    if (feet > 0f) (climb.Air, climb.Grip) = (Math.Min(1f, u / 0.12f), Math.Max(0f, 1f - u / 0.15f));
                    else climb.Landed = Math.Max(0f, 1f - (u - MathF.Sqrt(0.3f * rise / 8.5f)) * 3.4f);
                }
                (climb.At, climb.Edge) = (p.At.Y + feet, p.At.Y + edge);
                mo.Climb = climb;
                mo.Lifted = feet;
                return (mo, 0);
            }
            case "burrow":
            {
                // A burrower digging itself in, going along under the turf and coming up again.
                int round = LabBurrow(t, k, ref mo);
                return (mo, round);
            }
            case "hurt":
            {
                // Wounded: the first in the row in a leg, the next in the body, an arm, the head, then all over and near its
                // end; standing, walking on, and fighting. The last then has its head struck off.
                const float Loop = 11.5f;
                float u = Mathf.PosMod(t, Loop);
                mo.Stride = Mathf.SmoothStep(3f, 3.4f, u) * (1f - Mathf.SmoothStep(6.4f, 6.8f, u));
                mo.Walk = Mathf.PosMod(t * pace, Mathf.Tau);
                mo.Speed = LabSpeed * mo.Stride;
                mo.Fight = Mathf.SmoothStep(6.9f, 7.2f, u) * (1f - Mathf.SmoothStep(8.7f, 9f, u));
                (mo.Until, mo.Since) = (Mathf.PosMod(-t, p.Period), Mathf.PosMod(t, p.Period));
                var parts = (k % 5) switch { 0 => new[] { BodyPart.Legs }, 1 => new[] { BodyPart.Torso }, 2 => new[] { BodyPart.Arms }, 3 => new[] { BodyPart.Head }, _ => new[] { BodyPart.Head, BodyPart.Torso, BodyPart.Arms, BodyPart.Legs } };
                foreach (var part in parts)
                {
                    mo.Gore.Raise(part, 0.8f);
                    mo.Gore.Open |= (byte)(1 << (int)part);
                }
                if (DetailedUnits.Wounds) (mo.Lame, mo.Gut, mo.Maimed, mo.Weak) = (mo.Gore.Legs > 0f ? 1f : 0f, mo.Gore.Torso > 0f ? 1f : 0f, mo.Gore.Arms > 0f ? 1f : 0f, parts.Length > 1 ? 1f : 0f);
                if (parts.Length > 1 && u > 9f) mo.Death = new DetailedUnits.Death(u - 9f, false, false, true);
                (mo.Gore.Blade, mo.Gore.Spatter) = (k % 5) * 0.25f is var red ? (red, red) : default;
                return (mo, (int)MathF.Floor(t / Loop));
            }
            case "down":
            {
                // Knocked off its feet and up again (UnitRenderer.Downs.cs), onto its back and its face by turns, the next in
                // the row the other way: LabDown seconds down each time.
                const float Loop = 3.6f;
                int round = (int)MathF.Floor(t / Loop);
                float u = t - round * Loop - 0.8f, fall = Math.Clamp(0.4f * LabDown, 0.2f, 0.36f), rises = Math.Clamp(0.5f * LabDown, 0.36f, 0.95f) + UpLate;
                mo.Fight = 1f;
                (mo.Until, mo.Since) = (0f, 9f);
                if (u <= 0f) return (mo, round);
                var d = new KnockedOver
                {
                    Forward = ((round + k) & 1) == 1, Side = !_detail.GetsUp(p.Model), GetsUp = _detail.GetsUp(p.Model),
                    Seconds = Falling(u, fall),
                    Rise = Math.Clamp((u - (LabDown + UpLate - rises)) / rises, 0f, 1f),
                };
                if (d.Rise >= 1f) return (mo, round);
                float h = Math.Min(1f, u / fall);
                mo.Lifted = DownHop * 4f * h * (1f - h) * ChunkMesher.BlockSize;
                DownMotion(d, ref mo);
                return (mo, round);
            }
            case "rest":
            {
                // At their ease (Detail/DetailedUnits.Leisure.cs): one thing after another, sitting for the first five of them.
                const float each = 3.5f;
                int n = (int)(t / each) % 9;
                float u = Mathf.PosMod(t, each), on = Mathf.SmoothStep(0.2f, 0.7f, u) * (1f - Mathf.SmoothStep(each - 0.4f, each, u));
                float sat = Mathf.PosMod(t, 9f * each), sip = Mathf.SmoothStep(1.2f, 1.7f, u) * (1f - Mathf.SmoothStep(2.5f, 3f, u));
                var l = new DetailedUnits.Leisure { Sit = Mathf.SmoothStep(0.2f, 0.9f, sat) * (1f - Mathf.SmoothStep(5f * each - 0.3f, 5f * each + 0.3f, sat)) };
                if (n == 1) l.Warm = on;
                if (n == 2) (l.Cup, l.Sip) = (on, sip);
                if (n == 3) l.Whet = on;
                if (n is 4 or 5) l.Talk = on;
                if (n == 6) l.Wave = on;
                if (n == 7) l.Point = on;
                if (n == 8) (l.Bow, l.Toss) = k % 2 == 0 ? (on, 0f) : (0f, on);
                mo.Leisure = l;
                return (mo, 0);
            }
            case "flee":
            {
                // Its nerve going (UnitRenderer.Panic.cs): it wavers, breaks, runs, finds nowhere to run and cowers, and rallies.
                float u = Mathf.PosMod(t, 13f);
                float broke = u - 2f, back = u - 10.5f, waver = Mathf.SmoothStep(0.2f, 1.6f, u) * (broke < 0f ? 1f : 0f);
                bool out_ = broke >= 0f && back < 0f;
                mo.Stride = Mathf.SmoothStep(2.2f, 2.6f, u) * (1f - Mathf.SmoothStep(7.6f, 7.9f, u));
                mo.Speed = LabSpeed * mo.Stride;
                mo.Walk = Mathf.PosMod(t * LabSpeed / ChunkMesher.BlockSize / _detail.StrideBlocks(p.Model) * Mathf.Tau, Mathf.Tau);
                mo.Fight = 1f - Mathf.SmoothStep(1.9f, 2.1f, u);
                (mo.Until, mo.Since) = (0f, 9f);
                mo.Fright = new DetailedUnits.Fright(waver, out_ ? 1f : back >= 0f ? Math.Max(0f, 1f - 3f * back) : 0f, broke >= 0f ? broke : 99f, back >= 0f ? back : 99f);
                return (mo, (int)(t / 13f));
            }
            case "snare":
            {
                // Caught (UnitRenderer.Snares.cs): the first in the row in a web, the next by roots, in quicksand and in the
                // ice; walking on through the web and the sand for a while, then standing, then free.
                const float Loop = 8f, Until = 6f;
                float u = Mathf.PosMod(t, Loop) - 0.7f;
                var kind = (k % 4) switch { 0 => DetailedUnits.SnareKind.Web, 1 => DetailedUnits.SnareKind.Roots, 2 => DetailedUnits.SnareKind.Sand, _ => DetailedUnits.SnareKind.Ice };
                bool walks = kind is DetailedUnits.SnareKind.Web or DetailedUnits.SnareKind.Sand;
                float held = Math.Clamp(u * (kind == DetailedUnits.SnareKind.Sand ? 1f : 5f), 0f, 1f) * (1f - Math.Clamp((u - Until) * 5f, 0f, 1f));
                mo.Stride = walks ? 1f - Mathf.SmoothStep(3f, 3.4f, u) : 1f - Mathf.SmoothStep(-0.1f, 0.1f, u);
                mo.Speed = LabSpeed * mo.Stride * (u > 0f ? 0.4f : 1f);
                if (!Snares) return (mo, 0);
                if (u >= 0f) mo.Snare = new DetailedUnits.Snare(kind, held, u, Math.Max(0f, Until - u), u < Until ? 99f : u - Until);
                if (kind == DetailedUnits.SnareKind.Sand) mo.Lifted = -held * SandStuck * (_detail.HeightOf(p.Model) / 0.97f) * ChunkMesher.BlockSize * (0.55f + 0.45f * Mathf.SmoothStep(3f, 4f, u));
                return (mo, 0);
            }
            case "hive":
                // Up out of the ground, then out of its old shell (UnitRenderer.Hive.cs).
                LabHive(t, in p, k, ref mo);
                return (mo, 0);
            case "hunt":
                // After a deer, and home with it (UnitRenderer.Hunters.cs).
                LabHunt(t, k, p.At, p.Yaw, pace, ref mo);
                return (mo, 0);
            case "chores":
                // A wound bound, a torch thrown, a door kicked in and the rest, one after the other (UnitRenderer.Chores.cs).
                LabChore(t, k, p.Model, p.At, p.Yaw, ref mo);
                return (mo, 0);
            case "ail":
                // Off balance, winded, sick, cold and blinded, one after the other in the row (UnitRenderer.Ails.cs).
                LabAil(t, k, ref mo);
                mo.Walk = Mathf.PosMod(t * LabSpeed / ChunkMesher.BlockSize / _detail.StrideBlocks(p.Model) * Mathf.Tau, Mathf.Tau);
                return (mo, 0);
            case "arrive":
                // Up out of the ground, and what the next in the row is turned into it (UnitRenderer.Arrivals.cs).
                LabArrive(t, in p, k, ref mo);
                return (mo, 0);
            case "root":
                // Up, rooted, settled, set upon, and on (UnitRenderer.Rooting.cs).
                LabRoot(t, in p, k, ref mo);
                mo.Walk = Mathf.PosMod(t * LabSpeed / ChunkMesher.BlockSize / _detail.StrideBlocks(p.Model) * Mathf.Tau, Mathf.Tau);
                return (mo, 0);
            case "burn":
            {
                // On fire (UnitRenderer.Burns.cs): the first in the row stands and beats it out, the next runs with it, the
                // third fights on, the fourth burns to death.
                const float Loop = 11f;
                float u = Mathf.PosMod(t, Loop) - 0.8f;
                int kind = k % 4;
                float until = kind == 3 ? 1.6f : 4.2f;
                mo.Stride = kind == 1 ? 1f - Mathf.SmoothStep(4.6f, 5f, u) : 0f;
                mo.Speed = LabSpeed * mo.Stride * (u > 0f ? 1.2f : 0.8f);
                if (kind == 2)
                {
                    float beat = Math.Max(0.8f, p.Period), at = Mathf.PosMod(t, beat);
                    (mo.Fight, mo.Since, mo.Until, mo.Blow) = (1f, at, beat - at, (int)(t / beat));
                }
                if (!Burns || u < 0f) return (mo, (int)MathF.Floor(t / Loop));
                float fire = Math.Clamp(u * 2.6f, 0f, 1f), gone = u - until;
                if (kind == 3 && gone > 0f)
                {
                    const float Reel = 1.1f;
                    float lies = Math.Max(0f, gone - Reel), left = 1f - Mathf.SmoothStep(PyreSeconds - 1.2f, PyreSeconds, lies), stage = Math.Clamp(gone / Reel, 0f, 1f);
                    if (stage < 1f) (mo.Stride, mo.Speed) = (StumbleSlows(stage, slope: true) * 0.7f, StumblePace * StumbleSlows(stage, slope: true));
                    mo.Death = new DetailedUnits.Death(lies, true, Mounted(p.Model) || OnATail(p.Model), false);
                    mo.Burn = new DetailedUnits.Burn(left, 1f + gone, 99f, left > 0f ? 1f : Math.Max(0f, 1f - (lies - PyreSeconds) / 3f), false, stage, true);
                    mo.Wash = (left > 0f ? DetailShader.Burning : DetailShader.Charred) + Mathf.Lerp(0.19f + 0.2f * Math.Min(gone, Reel), 1f, Mathf.SmoothStep(0f, PyreSeconds - 0.4f, lies));
                    return (mo, (int)MathF.Floor(t / Loop));
                }
                bool over = gone > 0f;
                float dying = over ? Math.Clamp(1f - 1.6f * gone, 0f, 1f) : fire;
                mo.Burn = new DetailedUnits.Burn(dying, u, over ? gone : 99f, over ? Math.Clamp(1f - 0.4f * gone, 0f, 1f) : Math.Min(1f, 2f * u), false);
                mo.Wash = (dying > 0f ? DetailShader.Burning : DetailShader.Charred) + Math.Clamp(0.12f * Math.Min(u, until), 0.01f, Scorched);
                return (mo, (int)MathF.Floor(t / Loop));
            }
            case "drift":
            {
                // A restless shade: hanging where it is, then going, and hanging again.
                float u = Mathf.PosMod(t, 6f);
                mo.Drift = 1f;
                mo.Stride = Mathf.SmoothStep(1.5f, 2.1f, u) * (1f - Mathf.SmoothStep(5f, 5.6f, u));
                mo.Speed = LabSpeed * mo.Stride;
                return (mo, 0);
            }
            case "sleep":
            {
                // Awake, asleep (curled up on its side; Kind 1 laid out on its back as the dead are), then up again.
                float u = Mathf.PosMod(t, 8f), down = DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds;
                float lying = u < 1f ? 0f : u < 7f ? u - 1f : Math.Max(0f, down - (u - 7f) * 0.9f);
                if (lying > 0f) (mo.Asleep, mo.Death) = (true, new DetailedUnits.Death(lying, false, p.Kind != 1, false));
                return (mo, 0);
            }
            case "charge":
            {
                // A rider gathering speed, its lance coming down, in among its foes, two blows more and the last of them, and off again.
                float u = Mathf.PosMod(t, 9f), far = ChunkMesher.BlockSize;
                mo.Stride = 1f - Mathf.SmoothStep(4f, 4.2f, u) + Mathf.SmoothStep(8.2f, 8.5f, u);
                mo.Speed = far * (Mathf.Lerp(3f, 8f, Mathf.SmoothStep(0.2f, 1.2f, u)) + 3f * Mathf.SmoothStep(1.6f, 2.6f, u)) * mo.Stride;
                mo.Charge = Mathf.SmoothStep(1.8f, 2.7f, u) * (1f - Mathf.SmoothStep(4f, 4.2f, u));
                mo.Fight = Mathf.SmoothStep(3.75f, 3.95f, u) * (1f - Mathf.SmoothStep(6.3f, 6.6f, u));
                mo.Blow = u < 4f ? 0 : u < 5f ? 1 : u < 6f ? 2 : 3;
                mo.Finisher = 3;
                mo.Period = 1f;
                mo.Since = u < 4f ? 100f : u - (3f + mo.Blow);
                mo.Until = u < 6f ? 4f + mo.Blow - u : 0f;
                mo.Flourish = Flourishing(u - 6f);
                return (mo, (int)MathF.Floor(t / 9f));
            }
            case "footwork":
            {
                // With its guard up, round a square with its face always the same way: on, to its side, back and to its
                // other side, standing a moment at each corner.
                float u = Mathf.PosMod(t, 8f) / 2f, quick = 0.32f * LabSpeed, go = Mathf.PosMod(u, 1f) * 2f, side = 1.5f * quick;
                int leg = (int)u;
                float gone = quick * Math.Clamp(go, 0f, 1.5f);
                mo.Stride = Mathf.SmoothStep(0f, 0.15f, go) * (1f - Mathf.SmoothStep(1.45f, 1.6f, go));
                mo.Speed = go < 1.5f ? quick : 0f;
                mo.Way = leg * Mathf.Pi / 2f;
                mo.Fight = 1f;
                var (aside, on) = leg switch { 0 => (0f, gone), 1 => (gone, side), 2 => (side, side - gone), _ => (side - gone, 0f) };
                _labShove = new Vector3(MathF.Cos(p.Yaw) * aside + MathF.Sin(p.Yaw) * on, 0f, MathF.Cos(p.Yaw) * on - MathF.Sin(p.Yaw) * aside);
                return (mo, 0);
            }
            case "paces":
            {
                // From a slow walk up to the lab's speed, a step up every two and a half seconds: each gait of a beast in turn.
                float u = Mathf.PosMod(t, 10f);
                mo.Stride = 1f;
                mo.Speed = LabSpeed * (0.2f + 0.25f * Mathf.SmoothStep(2.5f, 3f, u) + 0.25f * Mathf.SmoothStep(5f, 5.5f, u)
                    + 0.3f * Mathf.SmoothStep(7.5f, 8f, u) - 0.8f * Mathf.SmoothStep(9.6f, 10f, u));
                float gone = 0.2f * u + 0.25f * Math.Max(0f, u - 2.75f) + 0.25f * Math.Max(0f, u - 5.25f) + 0.3f * Math.Max(0f, u - 7.75f);
                mo.Walk = Mathf.PosMod(gone * pace * LabSpeed / (4f * ChunkMesher.BlockSize), Mathf.Tau);
                return (mo, 0);
            }
            case "moves":
            {
                if (p.Moves is { Length: > 0 } own)
                {
                    // Its own, from the data.
                    var (act, on) = LabMove(in p, id, own, t);
                    mo.Fight = 1f;
                    (mo.Since, mo.Until) = (9f, 9f);
                    if (act is { } now)
                    {
                        Show(in now, ref mo);
                        _acts.Add(now);
                    }
                    return (mo, on);
                }
                // A boss's telegraphed moves in turn, each wound up for most of a second, as long as they are in a
                // match, and landed: round itself, on a foe, thrown far; every four seconds, in its fighting stance
                // between them.
                float u = Mathf.PosMod(t, 3f * MoveLoopSeconds);
                int n = (int)(u / MoveLoopSeconds);
                float v = u - n * MoveLoopSeconds;
                mo.Fight = 1f;
                (mo.Since, mo.Until) = (9f, 9f);
                if (v >= 0.8f && v < 1.7f) (mo.Move, mo.Wind) = (n + 1, (v - 0.8f) / 0.9f);
                else if (v >= 1.7f) (mo.LandedMove, mo.Landed) = (n + 1, v - 1.7f);
                return (mo, (int)MathF.Floor(t / (3f * MoveLoopSeconds)));
            }
            case "die":
            {
                // Struck at 0.5 s into the loop (rocked first by a blow that does not kill), dying at 0.8 s.
                float u = Mathf.PosMod(t, FallLoopSeconds) - 0.8f;
                if (u > -0.3f && u < 0f) (mo.Flinch, mo.FlinchZ) = (Envelope(u + 0.3f, 0.3f), -1f);
                if (u > 0f) mo.Death = new DetailedUnits.Death(u * FallPace(p.Model), p.Kind == 1, p.Kind == 2 || Mounted(p.Model) || OnATail(p.Model), p.Kind == 3);
                return (mo, (int)MathF.Floor(t / FallLoopSeconds));
            }
            case "reel":
            {
                // Standing, walking, then a fight: four blows (the last a finishing stroke), its shield up and struck, rocked
                // by a blow from the front and one from the side, its weapon raised over its kill, and then its own death.
                float u = Mathf.PosMod(t, ReelSeconds);
                mo.Stride = Mathf.SmoothStep(1.5f, 1.9f, u) * (1f - Mathf.SmoothStep(3.6f, 4f, u));
                mo.Walk = Mathf.PosMod(Math.Max(0f, u - 1.5f) * pace, Mathf.Tau);
                mo.Speed = LabSpeed * mo.Stride;
                mo.Fight = Mathf.SmoothStep(3.7f, 4.0f, u);
                const float First = 4.7f, Last = 8.3f;
                float every = (Last - First) / 3f;
                mo.Period = every;
                mo.Finisher = 4;
                if (u >= First)
                {
                    int n = Math.Min(3, (int)((u - First) / every));
                    mo.Blow = n + 1;
                    mo.Since = u - (First + n * every);
                    mo.Until = n < 3 ? every - mo.Since : 0f;
                }
                else mo.Until = Math.Max(0f, First - u);
                if (p.Shield)
                {
                    mo.Guard = Mathf.SmoothStep(5.0f, 5.15f, u) * (1f - Mathf.SmoothStep(5.6f, 5.8f, u));
                    mo.Jolt = Envelope(u - 5.3f, JoltSeconds);
                }
                float front = Envelope(u - 6.5f, FlinchSeconds), flank = Envelope(u - 7.7f, FlinchSeconds);
                if (front > 0f) (mo.Flinch, mo.FlinchZ) = (front, -1f);
                else if (flank > 0f) (mo.Flinch, mo.FlinchX) = (flank, 1f);
                mo.Flourish = Flourishing(u - Last);
                if (u > 9.3f) mo.Death = new DetailedUnits.Death((u - 9.3f) * FallPace(p.Model), p.Kind == 1, p.Kind == 2 || Mounted(p.Model) || OnATail(p.Model), p.Kind == 3);
                return (mo, (int)MathF.Floor(t / ReelSeconds));
            }
            default:
            {
                // A blow every period; its shield up between them and struck halfway.
                float blows = t / p.Period, blow = MathF.Floor(blows);
                mo.Fight = 1f;
                mo.Since = (blows - blow) * p.Period;
                mo.Until = p.Period - mo.Since;
                mo.Blow = (int)blow;
                if (p.Shield)
                {
                    float half = mo.Since - 0.5f * p.Period;
                    mo.Guard = Mathf.SmoothStep(-0.3f, -0.15f, half) * (1f - Mathf.SmoothStep(0.3f, 0.45f, half));
                    mo.Jolt = Envelope(half, JoltSeconds);
                }
                return (mo, 0);
            }
        }
    }

    /// <summary>
    /// How high a unit holds its weapon over a foe it cut down <paramref name="t"/> seconds ago (0..1): up over the
    /// 0.35 s after its blow has come through, held a moment, and eased down again by 1.4 s.
    /// </summary>
    private static float Flourishing(float t) =>
        t < 0.2f ? 0f : t < 0.55f ? Mathf.SmoothStep(0.2f, 0.55f, t) : t < 0.9f ? 1f : 1f - Mathf.SmoothStep(0.9f, 1.4f, t);

    /// <summary>
    /// How unit i moves at its job while it is at the work, or <see cref="Strike.Jab"/> for a job with no motion of its
    /// own (hauling, trading, boarding): hammering at a building site or a repair, chopping trees and breaking stone,
    /// hoeing a field, fishing. Only models with a weapon arm show it (see <see cref="DetailedUnits.Add"/>).
    /// </summary>
    private Strike WorkOf(int i) => WorkOf(_sim.Units.Job[i]);

    /// <summary>How a unit moves at the work of <paramref name="job"/> (see <see cref="WorkOf(int)"/>).</summary>
    public static Strike WorkOf(UnitJob job) => job switch
    {
        UnitJob.Build or UnitJob.Repair or UnitJob.Salvage or UnitJob.Mend or UnitJob.Ramp or UnitJob.Dam or UnitJob.Ladder
            or UnitJob.CutRoad or UnitJob.Sabotage => Strike.Hammer,
        UnitJob.Gather or UnitJob.Fell or UnitJob.Quarry or UnitJob.Dig or UnitJob.Tunnel or UnitJob.Prospect or UnitJob.Clean => Strike.Chop,
        UnitJob.Farm => Strike.Hoe,
        UnitJob.Fish => Strike.Fish,
        _ => Strike.Jab,
    };

    /// <summary>Seconds from one stroke of a kind of work to the next.</summary>
    public static float WorkBeat(Strike work) => work switch
    {
        Strike.Hammer => 0.6f,
        Strike.Chop => 1.1f,
        Strike.Hoe => 1.4f,
        Strike.Pick => 1.25f,
        Strike.Dig => 2.2f,
        Strike.Mow => 1.7f,
        Strike.Sow => 1.5f,
        Strike.Pluck => 0.9f,
        Strike.Pry => 1.9f,
        Strike.Scrub => 0.85f,
        Strike.Sound => 0.7f,
        Strike.Plant => 4.6f,
        Strike.Saw => 1.05f,
        Strike.Chisel => 0.7f,
        Strike.Pray => 5.2f,
        _ => 2.4f,
    };

    /// <summary>
    /// Which stroke of its work unit <paramref name="id"/> is on at match time <paramref name="ticks"/> (ticks, and
    /// part of one), and the seconds since that stroke landed. Strokes come on a steady beat of the match's own
    /// clock (<see cref="WorkBeat"/>), each worker a little out of step with the next: so work stands still while
    /// the match is paused, and what a stroke sounds like and throws up can come as it is seen to land.
    /// </summary>
    /// <summary>
    /// Whether healer i (of type <paramref name="def"/>) is tending someone now: it has just given a heal, or one
    /// is about to come round with somebody in its reach to give it to. <paramref name="healIn"/> is the seconds
    /// until that heal, 0 if none is coming. Whom it tends is kept in <c>_tendById</c>.
    /// </summary>
    private bool Tends(int i, UnitDef def, float alpha, out float healIn)
    {
        var u = _sim.Units;
        int id = u.Id[i];
        Room(id);
        healIn = 0f;
        if (u.Rout[i] > 0 || u.Asleep[i] > 0) return false;
        // The rules give healer id a heal on every tick t with (t + id) a multiple of its heal time: the next of them.
        long next = _sim.Tick + (def.HealTicks - (_sim.Tick + id) % def.HealTicks) % def.HealTicks;
        float until = (next - (_sim.Tick - 1) - alpha) / Simulation.TicksPerSecond;
        float since = (_sim.Tick - 1 - _healTickById[id] + alpha) / Simulation.TicksPerSecond;
        bool given = since < DetailedUnits.TendHold + DetailedUnits.TendBack;
        if (until <= DetailedUnits.TendWind + 0.3f)
        {
            // Coming up: whom it would be for, looked for once a tick.
            if (_tendTickById[id] != _sim.Tick)
            {
                _tendTickById[id] = _sim.Tick;
                int would = WouldHeal(i, def);
                if (would != 0 || !given) _tendById[id] = would;
                _tendNextById[id] = would != 0;
            }
            if (_tendNextById[id]) healIn = until;
        }
        return given || healIn > 0f;
    }

    /// <summary>
    /// Whom healer i would heal if its heal came now (unit id, 0 for nobody): the most hurt of its own side in its
    /// reach, picked as the rules pick (<c>CombatSystem.StepHeals</c>), so that its staff is up before the heal
    /// and not after it.
    /// </summary>
    private int WouldHeal(int i, UnitDef def)
    {
        var u = _sim.Units;
        int best = 0;
        long bestShare = long.MaxValue;
        Fix64 reach = def.HealRange * def.HealRange;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Owner[j] != u.Owner[i] || Math.Abs(u.Y[j] - u.Y[i]) > CombatSystem.HealHeight) continue;
            Fix64 hx = u.X[j] - u.X[i], hz = u.Z[j] - u.Z[i];
            if (Fix64.Abs(hx) > def.HealRange || Fix64.Abs(hz) > def.HealRange || hx * hx + hz * hz > reach) continue;
            int max = _sim.MaxHpOf(j);
            if (u.Hp[j] >= max) continue;
            long share = (long)u.Hp[j] * 1000 / max + (u.Bleeding[j] != 0 ? 0 : 1000);
            if (share > bestShare || (share == bestShare && best != 0 && u.Id[j] > best)) continue;
            (best, bestShare) = (u.Id[j], share);
        }
        return best;
    }

    /// <summary>Seconds between the lifts of a coaxing druid's staff (see <c>coaxing</c> in the pose).</summary>
    private const float CoaxBeat = 1.6f;
    // Druids drawn singing a beast over since the start (for the screenshot script's print).
    private int _coaxPoses;
    /// <summary>Druids drawn singing a beast over since the start.</summary>
    public int CoaxPoses => _coaxPoses;

    // Casters drawn channelling a grand spell, for print.
    private int _grandPoses;
    /// <summary>Casters drawn channelling a grand spell since the match began (for scripted tests).</summary>
    public int GrandPoses => _grandPoses;

    /// <summary>The grand spell unit <paramref name="id"/> is channelling, or brought down in the last moment, or null.</summary>
    private Rts.Sim.Units.GrandSpellSystem.Ritual? GrandRitual(int id)
    {
        var g = _sim.GrandSpells;
        if (g.Rituals.Count == 0) return null;
        foreach (var r in g.Rituals)
            if (r.Caster == id && !r.Broken && (!r.Landed || _sim.Tick - r.Lands < Simulation.TicksPerSecond)) return r;
        return null;
    }

    /// <summary>Whether unit <paramref name="id"/> was drawn this frame as a healer tending someone (see <see cref="Strike.Tend"/>).</summary>
    public bool Tending(int id) => id > 0 && id < _tendingById.Length && _tendingById[id] == _frame;

    public static (int Stroke, float Since) StrokeAt(Strike work, int id, double ticks)
    {
        double beat = WorkBeat(work) * Simulation.TicksPerSecond;
        double strokes = ticks / beat + id * 0.37, stroke = Math.Floor(strokes);
        return ((int)stroke, (float)((strokes - stroke) * beat / Simulation.TicksPerSecond));
    }

    /// <summary>A stroke of work as it landed: who struck, how, where it stands and faces, and where the head of its tool is (if it is drawn with one).</summary>
    public readonly record struct WorkStroke(int Id, Strike Work, Vector3 At, float Yaw, Vector3 Tip, bool Tipped, double When);

    /// <summary>
    /// The strokes of work that landed this frame on units drawn close up, for the chips and dust they throw up (see
    /// <c>CombatRenderer.Work.cs</c>).
    /// </summary>
    public List<WorkStroke> Strokes { get; } = new();

    /// <summary>Seconds after a stroke lands that its chips fly: the tool, following its pose on springs, has come down by then.</summary>
    private const float StrokeLag = 0.03f;

    /// <summary>
    /// Notes the stroke of <paramref name="mo"/> once, a moment after it lands: only one swung from the start at the
    /// work (not the stroke a worker walks up in the middle of), and none whose moment went by while it was not drawn.
    /// True if it noted one.
    /// </summary>
    private bool Struck(int id, Strike work, in DetailedUnits.Motion mo, Vector3 at, float yaw, float alpha)
    {
        if (mo.Blow == _struckById[id] || mo.Since < StrokeLag) return false;
        _struckById[id] = mo.Blow;
        if (mo.Fight < 0.98f || mo.Since > 0.25f || !DetailedUnits.Lands(work, mo.Blow)) return false;
        bool tipped = _detail.WeaponTip(id, out var tip);
        Strokes.Add(new WorkStroke(id, work, at, yaw, tip, tipped, _sim.Tick - 1 + (double)alpha));
        return true;
    }

    /// <summary>
    /// Unit i's axe has come down on the tree it is cutting: the cut on its side of the trunk goes as deep as it is
    /// through the tree (see <see cref="TreeCuts"/>), begun at the height the axe landed (<paramref name="strokeY"/>,
    /// world blocks, or NaN). Does nothing for a unit that is not at a trunk.
    /// </summary>
    private void CutTree(int i, float strokeY, bool coarse)
    {
        var u = _sim.Units;
        if (u.Job[i] is not (UnitJob.Gather or UnitJob.Fell) || !_sim.Economy.Felling(i, out int done, out int needed)) return;
        TreeCuts.Chop(_sim.World, u.JobX[i], u.JobY[i], u.JobZ[i], u.X[i].ToFloat(), u.Z[i].ToFloat(), u.Y[i], (done + 1f) / needed, strokeY, coarse);
    }

    /// <summary>
    /// Which way unit i at (x, z) faces at its work: the block it gathers, fells or breaks, or the middle of the building
    /// it builds or mends; nowhere new (zero) otherwise.
    /// </summary>
    private (float X, float Z) WorkFacing(int i, float x, float z)
    {
        var u = _sim.Units;
        if (DetailedUnits.Trades && TradeFacing(i, x, z) is { } to) return to;
        switch (u.Job[i])
        {
            case UnitJob.Gather or UnitJob.Fell or UnitJob.Prospect:
                return (u.JobX[i] + 0.5f - x, u.JobZ[i] + 0.5f - z);
            case UnitJob.Build or UnitJob.Repair or UnitJob.Salvage or UnitJob.Mend:
                if (u.JobTarget[i] != 0 && _sim.Buildings.Get(u.JobTarget[i]) is { } b)
                    return (b.X + b.Shape.SizeX * 0.5f - x, b.Z + b.Shape.SizeZ * 0.5f - z);
                break;
        }
        return (0, 0);
    }

    /// <summary>
    /// Which way a soldier at (x, z) digging in at work <paramref name="w"/> faces: at the middle of stakes, a barricade or a
    /// camp it is putting up, and along the way a trench faces as it digs it (the bank going up in front of it).
    /// </summary>
    private (float X, float Z) DigFacing(int w, float x, float z)
    {
        var work = _sim.Combat.Works[w];
        if (work.Kind is FieldWorkKind.Trench or FieldWorkKind.Camp) return (work.Dx, work.Dz);
        return (work.X.ToFloat() - x, work.Z.ToFloat() - z);
    }

    /// <summary>Seconds since death <paramref name="d"/>'s killing hit landed as drawn (a shot lands once its arrow arrives).</summary>
    private float SinceDeath(Fallen d, float alpha)
    {
        // A spell or a boulder takes longer to arrive than an arrow.
        bool splash = d.Ranged && d.Killer > 0 && _sim.Units.IndexOf(d.Killer) is int k and >= 0 && _sim.Content.Units[_sim.Units.Def[k]].Splash > Fix64.Zero;
        return (_sim.Tick - 1 - d.Tick + alpha - CombatRenderer.Flight(d.Ranged, splash)) / Simulation.TicksPerSecond;
    }

    /// <summary>
    /// Takes up the units that died since last frame as corpses, forgets those that have sunk away, and finds who
    /// is holding its weapon high over a foe it just cut down (see <see cref="_flourishes"/>).
    /// </summary>
    private void GatherCorpses(float alpha)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        // Played back from the start again (a replay rewound): forget the dead of the later ticks.
        if (_sim.Tick <= _lastDeathTick)
        {
            _lastDeathTick = -1;
            _corpses.Clear();
            ForgetBossFalls(alpha, all: true);
        }
        int firstNew = _corpses.Count;
        long newest = _lastDeathTick;
        foreach (var d in _sim.Combat.Deaths)
        {
            if (d.Tick <= _lastDeathTick) continue;
            newest = Math.Max(newest, d.Tick);
            var def = defs[d.Def];
            if (def.FallsAsTree) continue; // a treant falls as a tree
            if (def.Ooze != null) continue; // an ooze splashes or boils away (OozeRenderer.cs)
            if (Oozes != null && Oozes.Digested(d.Id)) continue; // nothing is left of one digested but what floats in the ooze
            if (def.Mimic != null) continue; // a mimic flops open on its hoard (MimicRenderer.cs)
            if (def.Lair?.Kraken != null) continue; // a kraken goes slack and sinks (KrakenRenderer.cs)
            float x = d.X.ToFloat(), z = d.Z.ToFloat();
            float ax = x - d.FromX.ToFloat(), az = z - d.FromZ.ToFloat();
            float away = Mathf.Sqrt(ax * ax + az * az);
            // It falls from where it was last drawn, turned as it was, doing what it was doing. Struck down from in
            // front, it goes over backwards away from the blow; from behind, or bled out, it falls on its face. As it
            // goes it turns (up to a third of a turn) so that it falls along the blow.
            float yaw = d.Id < _yawById.Length ? _yawById[d.Id] : 0f;
            var was = d.Id < _drawnById.Length ? _drawnById[d.Id] : default;
            bool posed = was.Seen && was.Detailed >= _frame - 2 && d.Id < _motionById.Length;
            bool fromBehind = away > 0.05f && Mathf.Sin(yaw) * -ax + Mathf.Cos(yaw) * -az < 0f;
            bool forward = d.Bled || fromBehind;
            int killer = d.Killer != 0 ? u.IndexOf(d.Killer) : -1;
            var style = killer >= 0 ? _strikeOfDef[u.Def[killer]] : Strike.Jab;
            float push = d.Bled ? 0f : d.Ranged ? 0.15f : 0.45f;
            // Killed by a combo move's finisher (CombatSystem.Combos.cs): thrown clear, off the ground as it goes.
            float hop = 0f;
            if (!d.Bled && !def.Machine && !def.IsBoat && !def.SiegeTower)
                foreach (var m in _sim.Combat.Combos)
                    if (m.Kind is ComboKind.Finisher or ComboKind.ChargeImpact && m.Killed && m.Target == d.Id && Math.Abs(m.Tick - d.Tick) <= 1)
                    {
                        (push, hop) = d.Ranged ? (0.9f, 0.3f) : (1.9f, 0.55f);
                        ComboThrown++;
                        break;
                    }
            float turn = 0f;
            if (away > 0.05f && !d.Bled && !IsEngine(def) && !IsCart(def))
                turn = Math.Clamp(Mathf.Wrap((forward ? Mathf.Atan2(ax, az) : Mathf.Atan2(-ax, -az)) - yaw, -Mathf.Pi, Mathf.Pi), -1.1f, 1.1f);
            var doing = posed ? _motionById[d.Id] : new DetailedUnits.Motion { Since = 100f };
            bool aboard = !def.IsBoat && _decks.Remove(d.Id);
            bool ship = def.IsBoat && _detail.IsShip(_modelByOwnerDef[d.Owner & 7][d.Def]);
            (doing.Flinch, doing.Flourish, doing.Guard, doing.Jolt, doing.Finisher) = (0f, 0f, 0f, 0f, -1);
            doing.Asleep = false;
            // A shade goes out as it was, a cold light; a statue crumbles as stone.
            if (def.Incorporeal == 0 && (doing.Wash < DetailShader.Stone + 0.99f || doing.Wash >= DetailShader.Charred)) doing.Wash = 0f;
            if (ship) (doing.WaterFore, doing.WaterAft) = WaterUnder(x, z, yaw, 0.38f * _detail.ShipLength(_modelByOwnerDef[d.Owner & 7][d.Def]) / ChunkMesher.BlockSize);
            (doing.Fly, doing.Dive) = (0f, 0f); // a flyer shot down falls limp, its wings no longer beating
            _corpses.Add(new Corpse
            {
                Death = d,
                Model = _modelByOwnerDef[d.Owner & 7][d.Def],
                Yaw = yaw,
                Turn = turn,
                Forward = forward,
                X = was.Seen ? was.X : x,
                // (Struck down half out of its grave, it lies on it: UnitRenderer.Arrivals.cs.)
                Y = _climbs.TryGetValue(d.Id, out var rose) && rose.Stage == ClimbStage.Grave ? rose.On.High : was.Seen ? was.Y : d.Y,
                Z = was.Seen ? was.Z : z,
                Was = doing,
                // Beasts without arms of their own, and riders with their mounts, roll over onto their sides; so does
                // one on a fish's tail.
                Side = FallsOnItsSide(d.Def, _modelByOwnerDef[d.Owner & 7][d.Def]) && !def.Machine,
                // A sword or axe blow to the head takes it clean off.
                HeadOff = !d.Ranged && d.Part == BodyPart.Head && style == Strike.Swing && def.Bleeds && !def.Machine,
                Wreck = def.Machine || def.SiegeTower,
                Boat = def.IsBoat,
                Overboard = aboard,
                // A ship takes its time to go down, and what floats up is left there a while.
                Stay = ship ? DetailedUnits.FounderSeconds + 3f : CorpseSeconds,
                Slow = FallPace(def.Model),
                PushX = away > 0.05f && !def.SiegeTower && !IsCart(def) ? ax / away * push : 0f,
                PushZ = away > 0.05f && !def.SiegeTower && !IsCart(def) ? az / away * push : 0f,
                Hop = away > 0.05f ? hop : 0f,
                Drop = _climbs.TryGetValue(d.Id, out var climb) ? DropFrom(climb) : def.Flies ? Math.Max(0f, (was.Seen ? was.Y : d.Y) - _sim.Movement.GroundUnder((int)MathF.Floor(x), (int)MathF.Floor(z))) : 0f,
            });
        }
        _lastDeathTick = newest;
        for (int k = firstNew; k < _corpses.Count; k++) DieLying(_corpses[k]);
        foreach (var c in _corpses) if (c.Slow == 1f) Topple(c);
        // A boss brought down reels, goes over slowly and shakes the ground (UnitRenderer.BossFalls.cs).
        for (int k = firstNew; k < _corpses.Count; k++)
            if (defs[_corpses[k].Death.Def] is { Boss: not null, IsBoat: false } boss) FellBoss(_corpses[k], boss);
        for (int k = firstNew; k < _corpses.Count; k++) DieBurning(_corpses[k], defs[_corpses[k].Death.Def]);
        _corpses.RemoveAll(c => SinceDeath(c.Death, alpha) > c.Stay + SinkSeconds);
        _flourishes.Clear();
        foreach (var c in _corpses)
        {
            // (Nor over a deer: a hunter goes to fetch it.)
            if (c.Death.Ranged || c.Death.Killer == 0 || c.Death.Bled || _hunters.ContainsKey(c.Death.Killer)) continue;
            float f = Flourishing(SinceDeath(c.Death, alpha));
            if (f > 0f && (!_flourishes.TryGetValue(c.Death.Killer, out float had) || had < f)) _flourishes[c.Death.Killer] = f;
        }
        ForgetBossFalls(alpha, all: false);
    }

    /// <summary>
    /// A fallen colossus goes over as the core says it does (CombatSystem.Topplings): the way it falls, slowly enough to
    /// land just as the core's fall lands and crushes whoever is under it, face first, not knocked back.
    /// </summary>
    private void Topple(Corpse c)
    {
        var def = _sim.Content.Units[c.Death.Def];
        if (def.Colossus is not { } colossus) return;
        foreach (var t in _sim.Combat.Topplings)
        {
            if (t.Id != c.Death.Id) continue;
            float yaw = Mathf.Atan2(t.Dx.ToFloat(), t.Dz.ToFloat());
            // A beast rolls over onto its side: turned a quarter so its flank goes over toward the fall.
            c.Yaw = c.Side ? yaw - Mathf.Pi / 2 : yaw;
            (c.Turn, c.Forward, c.PushX, c.PushZ) = (0f, true, 0f, 0f);
            c.Slow = (DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds) / Math.Max(0.2f, colossus.FallTicks / (float)Simulation.TicksPerSecond);
            return;
        }
    }

    /// <summary>Whether units of <paramref name="def"/>, drawn as <paramref name="model"/>, go over onto their sides rather than their backs or faces.</summary>
    private bool FallsOnItsSide(int def, string model) => _strikeOfDef[def] == Strike.Jab || Mounted(_sim.Content.Units[def].Model) || OnATail(model);

    // How far units put to sleep are into going over (seconds; see DetailedUnits.Toppled), by unit id.
    private float[] _lyingById = new float[1024];

    /// <summary>
    /// How far unit <paramref name="id"/> is into lying down asleep (seconds into its fall; 0 up on its feet): it goes over
    /// at <paramref name="pace"/> as sleep takes it, or lies there already if it has only now come into view
    /// (<paramref name="atOnce"/>), and gets up again the way it went once it wakes.
    /// </summary>
    private float Lying(int id, bool asleep, bool atOnce, float pace, float delta)
    {
        const float Down = DetailedUnits.StaggerSeconds + DetailedUnits.FallSeconds, Still = Down + 2f;
        if (id >= _lyingById.Length)
        {
            if (!asleep) return 0f;
            Array.Resize(ref _lyingById, Math.Max(id + 1, _yawById.Length));
        }
        ref float at = ref _lyingById[id];
        if (asleep) at = atOnce ? Still : Math.Min(Still, at + delta * pace);
        else at = atOnce || at <= 0f ? 0f : Math.Max(0f, Math.Min(at, Down) - delta * 0.9f);
        return at;
    }

    /// <summary>The models of riders on their mounts (and centaurs), who go over sideways rather than backwards.</summary>
    private static readonly HashSet<string> MountedModels = new()
    {
        "rider", "lancer", "outrider", "horselord", "dune_captain", "dune_lancer", "dune_outrider", "wolf_rider", "raptor_rider", "centaur_archer", "centaur_lancer", "pack_pony", "caravan", "ox",
    };
    private static bool Mounted(string model) => MountedModels.Contains(model[(model.LastIndexOf('/') + 1)..]);

    /// <summary>
    /// How fast a model goes over when it dies, against a man (1). The giant rider, a giant three men high with an orc
    /// on its shoulders, comes down like a felled tree; and onto its face or its back as a man does, not its side: its
    /// rider is on its shoulders, not its back (see <c>Detail/DetailedUnits.Astride.cs</c>).
    /// </summary>
    private static float FallPace(string model) => model.EndsWith("giant_rider", StringComparison.Ordinal) ? 0.5f : 1f;

    /// <summary>
    /// Whether a model has a fish's tail for legs (<see cref="RigDef.Tail"/>): struck down it goes over onto its side,
    /// where the tail lies along the ground. On its face or its back the tail behind it would stand up in the air.
    /// </summary>
    private static bool OnATail(string model) => Sculpted.Rigs.TryGetValue(model, out var def) && def.Tail;

    /// <summary>
    /// Draws the dead: each is rocked by the blow that killed it, goes over along it (thrown back a little), lands with
    /// a bounce and lies there, its limbs fallen wherever they fell, for <see cref="CorpseSeconds"/>, then sinks into
    /// the ground. A machine tips onto its side; a boat lists and sinks.
    /// </summary>
    private void DrawCorpses(float alpha, bool detailed, Vector3 eye)
    {
        float bs = ChunkMesher.BlockSize;
        HeadsOff = 0;
        foreach (var c in _corpses)
        {
            var d = c.Death;
            float x = c.X, z = c.Z;
            if (!_fog.Sees((int)MathF.Floor(x), (int)MathF.Floor(z))) continue;
            float t = SinceDeath(d, alpha);
            float lie = c.Boat ? 0.5f : c.Wreck ? 1.2f : 1.5f;
            // How far through its fall, by a man's time: a colossus goes over slowly, a boss after reeling from the blow.
            float falling = (t - c.Reel) * c.Slow + c.Past;
            // Knocked back as it falls, sliding to a stop.
            float knock = t <= 0f ? 0f : 1f - (1f - Math.Min(1f, t / 0.45f)) * (1f - Math.Min(1f, t / 0.45f));
            x += c.PushX * knock;
            z += c.PushZ * knock;
            // Burning to death it runs on blind for a few steps before it goes down (UnitRenderer.Burns.cs).
            if (c.Stumbles)
            {
                float ran = c.Stumble * StumbleSlows(Math.Clamp(t / c.Reel, 0f, 1f));
                x += MathF.Sin(c.Yaw) * ran;
                z += MathF.Cos(c.Yaw) * ran;
            }
            // Thrown back over sloping ground, it follows the ground.
            float y = c.Y + ChunkRenderer.GroundDrop(x, d.Y, z) - ChunkRenderer.GroundDrop(c.X, d.Y, c.Z);
            // Thrown clear by a finisher, it leaves the ground on the way.
            if (c.Hop > 0f && t > 0f && t < 0.45f) y += c.Hop * 4f * (t / 0.45f) * (1f - t / 0.45f);
            // Shot down out of the air, it plummets to the ground first.
            float dropT = t - c.Reel;
            if (c.Drop > 0f) y -= Math.Min(c.Drop, dropT <= 0f ? 0f : 0.5f * 19.6f * dropT * dropT);
            // A boat dragged under by a kraken goes down fast in its arms; any other settles slowly.
            // (a ship goes down as DetailedUnits.Ships.cs has it).
            bool dragged = c.Boat && KrakenRenderer.DraggedDown(_sim, d.Id);
            if (c.Boat) y += Bob(d.Id) - (detailed && _detail.IsShip(c.Model) ? 0f : dragged ? 5f * Mathf.Pow(Math.Max(0f, t) / KrakenRenderer.DragSeconds, 2f) : Math.Max(0f, t) * 0.5f);
            else if (t > c.Stay) y -= (t - c.Stay) / SinkSeconds * c.Sink;
            var at = new Vector3(x * bs, y * bs, z * bs);
            var team = TeamColors[d.Owner & 7];
            float yaw = c.Yaw + c.Turn * Mathf.SmoothStep(0f, 0.45f, t) + Plummet(c, dropT); // a flyer spins down (UnitRenderer.Talons.cs)
            if (c.HeadOff && t > 0) HeadsOff++;
            var mo = c.Was;
            mo.Fright = None;
            Throes(c, t, ref mo, ref yaw);
            GoreOfDead(c, t, ref mo);
            SinkBack(c, t, ref mo);
            Pyre(c, t, at, ref mo, ref yaw);
            mo.Dragged = dragged;
            if (c.Overboard && detailed)
            {
                // Off the deck, away from the boat's middle.
                var away = new Vector3(c.X - d.X.ToFloat(), 0f, c.Z - d.Z.ToFloat());
                away = away.LengthSquared() > 1e-4f ? away.Normalized() : new Vector3(Mathf.Sin(c.Yaw), 0f, Mathf.Cos(c.Yaw));
                var stood = new Vector3(c.X, c.Y, c.Z) * bs;
                if (!_detail.AddOverboard(c.Model, stood, d.Y * bs, away, d.Killer == 0, stood.DistanceSquaredTo(eye), c.Yaw, team, in mo, _time, d.Id, Math.Max(0f, t), out var feet))
                    Write(_batchByOwnerDef[d.Owner & 7][d.Def], Mathf.Cos(c.Yaw), Mathf.Sin(c.Yaw), feet.X, feet.Y, feet.Z, team);
                continue;
            }
            mo.Death = new DetailedUnits.Death(Math.Max(0f, falling), c.Forward, c.Side || c.Wreck || c.Boat, c.HeadOff && t > 0, lie);
            if (detailed && _detail.Add(c.Model, at, at.DistanceSquaredTo(eye), yaw, team, in mo, _time, d.Id)) continue;
            var b = _batchByOwnerDef[d.Owner & 7][d.Def];
            float topple = DetailedUnits.Toppled(Math.Max(0f, falling), lie);
            Write(b, Mathf.Cos(yaw), Mathf.Sin(yaw), at.X, at.Y, at.Z, team, tip: c.Forward ? topple : -topple);
        }
    }

    /// <summary>How much water there is under a ship's bow and stern (metres), <paramref name="half"/> blocks either way of its middle; none on land.</summary>
    private (float Fore, float Aft) WaterUnder(float x, float z, float yaw, float half)
    {
        float Deep(float along)
        {
            int cx = (int)MathF.Floor(x + MathF.Sin(yaw) * along), cz = (int)MathF.Floor(z + MathF.Cos(yaw) * along);
            int top = _sim.Boats.Surface(cx, cz);
            return top < 0 ? 0f : (top - _sim.World.SurfaceHeight(cx, cz)) * ChunkMesher.BlockSize;
        }
        return (Math.Min(Deep(half), Deep(0.5f * half)), Math.Min(Deep(-half), Deep(-0.5f * half)));
    }

    private Batch BatchOf(int i) =>
        _sim.DuskTree.HasStaff(i) ? _staff
        : BridgeDown(i) != null ? _towerDown
        : _sim.Units.Stone[i] > 0 && _stoneByDef[_sim.Units.Def[i]] is { } stone ? stone
        : _batchByOwnerDef[LookOwner(i) & 7][LookDef(i)];

    // Whose and what unit i looks like: a skinchanger in disguise looks like a worker of the side it poses as.
    private int _workerDef = -2;

    private int LookOwner(int i) => _sim.Units.Guise[i] != 0 && WorkerDef >= 0 ? _sim.Units.Guise[i] - 1
        : _sim.Units.Subdued[i] && _sim.Prisoners.All.Count > 0 && _sim.Prisoners.Of(_sim.Units.Id[i]) is { } p ? p.From // a prisoner keeps its colours
        : _sim.Units.Owner[i];

    private int LookDef(int i) => _sim.Units.Guise[i] != 0 && WorkerDef >= 0 ? WorkerDef : _sim.Units.Def[i];

    private int WorkerDef
    {
        get
        {
            if (_workerDef == -2)
            {
                _workerDef = -1;
                for (int d = 0; d < _sim.Content.Units.Count; d++)
                    if (_sim.Content.Units[d].Id == "worker") _workerDef = d;
            }
            return _workerDef;
        }
    }

    /// <summary>The model of the crew of boat i: its owner's workers, and pirates on a sloop of theirs.</summary>
    private string SailorOf(int i, UnitDef def) =>
        _sim.Units.Owner[i] == Simulation.WildPlayer && def.Model == "pirate_sloop" ? "pirate" : _crewByOwner[_sim.Units.Owner[i] & 7];

    /// <summary>The wind (see <see cref="DetailedUnits.Wind"/>).</summary>
    public Vector2 Wind { set => _detail.Wind = value; }

    /// <summary>Those who went over a ship's side into the water, and the ships going down, this frame (for SplashRenderer).</summary>
    public List<(Vector3 At, float Hard)> Plunges => _detail.Plunges;
    public List<(int Id, Vector3 At, float Yaw, float Length, float Beam, float Seconds, float Up)> Foundering => _detail.Foundering;

    /// <summary>For the scripted <c>print</c>.</summary>
    public string DescribeShips() => _detail.DescribeShips();

    /// <summary>The bridge a siege tower has let down onto a wall, or null (not a tower, or its bridge is up).</summary>
    private Rts.Sim.Economy.Ladder? BridgeDown(int i) =>
        _sim.Content.Units[_sim.Units.Def[i]].SiegeTower ? _sim.Economy.TowerLadder(_sim.Units.Id[i]) : null;

    /// <summary>
    /// The wall siege tower i stands at, bridge down or on its way down: the column (x, z) it lets it onto (-1 when that has
    /// just gone), how high over the tower's foot its top is (blocks), and how far down the bridge is (0..1). False
    /// for a tower at no wall, and anything else.
    /// </summary>
    private bool TowerAt(int i, out (int X, int Z, int Rungs, float Down) wall)
    {
        wall = (-1, -1, 0, 0f);
        var u = _sim.Units;
        if (!_sim.Content.Units[u.Def[i]].SiegeTower) return false;
        if (_sim.Economy.TowerLadder(u.Id[i]) is { } bridge)
        {
            wall = (bridge.FaceX, bridge.FaceZ, bridge.Rungs, 1f);
            return true;
        }
        int ticks = _sim.Economy.TowerDeploying(u.Id[i]);
        if (ticks <= 0 || !_sim.Economy.TowerFace(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), out int fx, out int fz, out int top)) return false;
        wall = (fx, fz, top - u.Y[i], Math.Min(0.999f, ticks / (float)EconomySystem.TowerDeployTicks));
        return true;
    }

    /// <summary>
    /// How far ahead (blocks) of unit i, at column (x, z) and facing <paramref name="yaw"/>, something solid stands higher than
    /// it could step up onto, or the building it attacks does; 0 when nothing does within three blocks.
    /// </summary>
    private float RoomAhead(int i, float x, float z, float yaw)
    {
        var u = _sim.Units;
        float ax = MathF.Sin(yaw), az = MathF.Cos(yaw);
        var goal = u.TargetBuilding[i] != 0 ? _sim.Buildings.Get(u.TargetBuilding[i]) : null;
        int y = u.Y[i];
        bool Solid(int bx, int by, int bz) => _sim.World.Get(bx, by, bz) is var block && BlockInfo.IsSolid(block) && !BlockInfo.IsLeaves(block);
        for (float go = 0.1f; go < 3f; go += 0.1f)
        {
            int bx = Mathf.FloorToInt(x + ax * go), bz = Mathf.FloorToInt(z + az * go);
            if (Solid(bx, y, bz) && Solid(bx, y + 1, bz)) return go;
            if (goal != null && bx >= goal.X && bx <= goal.MaxX && bz >= goal.Z && bz <= goal.MaxZ) return go;
        }
        return 0f;
    }

    /// <summary>Whether it is a siege engine that rolls on wheels, worked by a crew: a boat counts as a machine too, but is none.</summary>
    private static bool IsEngine(UnitDef def) => def.SiegeTower || def.Machine && !def.IsBoat && !def.Sails;

    /// <summary>How fast a siege engine turns, against a man.</summary>
    private const float HeavyTurn = 0.22f;

    /// <summary>Whether it is an ox and its cart, and how fast those turn, against a man.</summary>
    private static bool IsCart(UnitDef def) => def.Role == UnitRole.Hauler && !def.Runs;
    private const float CartTurn = 0.4f;

    /// <summary>Whether it is a beast that somebody leads: an ox before its cart, a caravan's mule, a pack pony.</summary>
    private static bool IsLed(UnitDef def) => def.Role is UnitRole.Hauler or UnitRole.Trader;

    /// <summary>How a good is carried on foot.</summary>
    private static DetailedUnits.Burden BurdenOf(Good g) => g switch
    {
        Good.Wood => DetailedUnits.Burden.Log,
        Good.Planks => DetailedUnits.Burden.Boards,
        Good.Food or Good.Herbs => DetailedUnits.Burden.Sack,
        Good.CutStone => DetailedUnits.Burden.Block,
        Good.Iron => DetailedUnits.Burden.Ingots,
        _ => DetailedUnits.Burden.Basket,
    };

    /// <summary>
    /// What unit i, drawn on two legs up close, carries (DetailedUnits.Burdens.cs): laid by while it is at
    /// <paramref name="work"/> that takes a while, a tree to fell or a site to build, not clearing a block of rubble. One
    /// digging has its basket on its back with nothing in it yet too.
    /// </summary>
    private void Bear(int i, Strike work, ref DetailedUnits.Motion mo)
    {
        var u = _sim.Units;
        int amount = u.CarryAmount[i];
        mo.Load = 0f;
        if (amount > 0)
        {
            (_, mo.LoadColor) = CargoOf(u.Carry[i]);
            mo.Burden = Hunting && DetailedUnits.Trades && u.Carry[i] == Good.Food && _sim.Economy.Hunts(i, out _) ? DetailedUnits.Burden.Game : BurdenOf(u.Carry[i]);
            mo.Load = Math.Min(1f, amount / (float)_sim.Economy.Capacity(u.Owner[i]));
        }
        else if (u.Job[i] == UnitJob.Gather && Harvest.Yields(u.JobBlock[i], out var good) && BurdenOf(good) == DetailedUnits.Burden.Basket)
            mo.Burden = DetailedUnits.Burden.Basket;
        else return;
        mo.AtWork = work != Strike.Jab;
        mo.LaidBy = work is not (Strike.Jab or Strike.Chop or Strike.Pick or Strike.Dig) || work == Strike.Chop && _sim.Economy.Felling(i, out _, out _);
    }

    /// <summary>How a good lies in a cart's bed, and in what colour.</summary>
    private static (DetailedUnits.Cargo Cargo, Color Color) CargoOf(Good g) => g switch
    {
        Good.Wood => (DetailedUnits.Cargo.Logs, new Color(0.52f, 0.36f, 0.2f)),
        Good.Planks => (DetailedUnits.Cargo.Logs, new Color(0.8f, 0.63f, 0.4f)),
        Good.Food => (DetailedUnits.Cargo.Sacks, new Color(0.78f, 0.64f, 0.42f)),
        Good.Herbs => (DetailedUnits.Cargo.Sacks, new Color(0.45f, 0.62f, 0.32f)),
        Good.CutStone => (DetailedUnits.Cargo.Stone, new Color(0.78f, 0.76f, 0.7f)),
        Good.Crystal => (DetailedUnits.Cargo.Stone, new Color(0.62f, 0.42f, 0.95f)),
        Good.Gold => (DetailedUnits.Cargo.Stone, new Color(0.95f, 0.74f, 0.22f)),
        Good.Iron => (DetailedUnits.Cargo.Stone, new Color(0.66f, 0.7f, 0.78f)),
        _ => (DetailedUnits.Cargo.Stone, LoadColor(g)),
    };

    /// <summary>A siege tower with its bridge let down (see "siege_tower_down" in <see cref="UnitModels"/>).</summary>
    private Batch _towerDown = null!;
    private Batch?[] _stoneByDef = Array.Empty<Batch?>();
    // A gargoyle drawn up close: how far it is crouched as a statue, followed smoothly so it settles into its stone.
    private float[] _perchById = new float[1024];

    /// <summary>
    /// Room for twice as many in a batch that is full. Room is made ahead for every unit and body (see
    /// <see cref="UpdateInstances"/>), but not for whoever is drawn beside a unit without being one: the crew at a siege
    /// engine and whoever leads a beast while it is out of the camera's view or too far off for its own parts to be
    /// told, a ship's hands too far off to be posed. They are written as more of the owner's workers, so a town's
    /// workers and a few engines were enough to write past the end. Nothing is sent to the engine before the frame's
    /// end, so what was written so far is kept.
    /// </summary>
    private static void Grow(Batch b)
    {
        int cap = Math.Max(16, b.Mesh.InstanceCount * 2);
        b.Mesh.InstanceCount = cap;
        Array.Resize(ref b.Buffer, cap * FloatsPerInstance);
    }

    /// <summary>
    /// Adds an instance turned by yaw (sine s, cosine c) at (x, y, z) metres, tinted <paramref name="tint"/>; a negative
    /// <paramref name="sick"/> is the swarm frenzy's red instead of the plague's green.
    /// </summary>
    private static void Write(Batch b, float c, float s, float x, float y, float z, Color tint, float pale = 0f, float sick = 0f, bool lying = false, float tall = 1f,
        float tip = 0f, float stone = 0f)
    {
        int o = b.Count++ * FloatsPerInstance;
        if (o + FloatsPerInstance > b.Buffer.Length) Grow(b);
        var buf = b.Buffer;
        if (lying)
        {
            // Turned by yaw, then tipped over onto its side (a quarter turn about its forward axis).
            buf[o + 0] = 0; buf[o + 1] = -c; buf[o + 2] = s; buf[o + 3] = x;
            buf[o + 4] = 1; buf[o + 5] = 0; buf[o + 6] = 0; buf[o + 7] = y;
            buf[o + 8] = 0; buf[o + 9] = s; buf[o + 10] = c; buf[o + 11] = z;
        }
        else if (tip != 0f)
        {
            // Turned by yaw, then tipped over forwards (positive) or backwards about its feet.
            float ct = Mathf.Cos(tip), st = Mathf.Sin(tip);
            buf[o + 0] = c; buf[o + 1] = s * st; buf[o + 2] = s * ct; buf[o + 3] = x;
            buf[o + 4] = 0; buf[o + 5] = ct; buf[o + 6] = -st; buf[o + 7] = y;
            buf[o + 8] = -s; buf[o + 9] = c * st; buf[o + 10] = c * ct; buf[o + 11] = z;
        }
        else
        {
            buf[o + 0] = c; buf[o + 1] = 0; buf[o + 2] = s; buf[o + 3] = x;
            buf[o + 4] = 0; buf[o + 5] = tall; buf[o + 6] = 0; buf[o + 7] = y;
            buf[o + 8] = -s; buf[o + 9] = 0; buf[o + 10] = c; buf[o + 11] = z;
        }
        buf[o + 12] = 1; buf[o + 13] = 1; buf[o + 14] = 1; buf[o + 15] = 1;
        buf[o + 16] = tint.R; buf[o + 17] = tint.G; buf[o + 18] = tint.B; buf[o + 19] = stone > 0f ? DetailShader.Stone + stone : WashOf(pale, sick, 1f);
    }

    /// <summary>
    /// The colour washed over a unit as both unit shaders take it (see <see cref="DetailShader.Pale"/>): pale by
    /// <paramref name="pale"/>, a sickly green by <paramref name="sick"/> or, below 0, flushed red; else <paramref name="none"/>.
    /// </summary>
    private static float WashOf(float pale, float sick, float none) =>
        sick < 0f ? DetailShader.Flushed - sick : sick > 0f ? DetailShader.Sick + sick : pale > 0f ? DetailShader.Pale + pale : none;
}
