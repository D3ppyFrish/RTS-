using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// What a building coming down throws up, beyond its own pieces (those are <see cref="FallingRenderer"/>'s, and what
/// still stands of it is <c>BuildingDressing.Broken.cs</c>'s). Nothing here is part of the game state, and the dice
/// are each event's own (its tick and where it was), so a replay looks the same.
/// <list type="bullet">
/// <item>Where a piece lands (<see cref="PhysicsSystem.Landings"/>): dust of what it was made of rolling out low
/// along the ground, fast and then slowing, swelling and thinning as it rises and drifts with the wind; a ring racing
/// out under a heavy piece; and chips of it thrown up that tumble, hop once and lie: splinters and boards of timber,
/// straw that flutters down, shards of tile, lumps of stone and clods of earth. In water it is spray and a ring.</item>
/// <item>A building that falls (<see cref="PhysicsSystem.Wrecks"/>): dust shaken off its eaves as it shudders, and
/// by how it goes (<see cref="CollapseStyle"/>): thrown the way of a blast with what the blast tears off it,
/// pressed out all round from under a great weight, poured down the sides of a slumping mound; and a haze that
/// hangs over the heap and drifts off when the last of it is down.</item>
/// <item>A tower or a stretch of wall going over (<see cref="PhysicsSystem.Toppling"/>): dust and chips breaking
/// from the line it turns about, its shadow lengthening over the ground it is coming down on, and where it lands
/// (<see cref="PhysicsSystem.Smashes"/>) dust bursting out from under its whole length, the far end last.</item>
/// <item>Fire (<see cref="Blazes"/>): a building that burns down is alight from the top as the fire eats down
/// through it, under a column of black smoke, with sparks where its timbers burn through
/// (<see cref="PhysicsSystem.BurntOut"/>), and its heap smoulders after. A standing building that has been hit
/// smokes from the breaches in it, more and blacker the worse off it is, and one of timber burns there once it has
/// lost half of what it can take, or as soon as fire is what hit it. The flames themselves are the ambience's
/// (<see cref="Ambience"/>), the same that burn on a torch or a tree: here are their glow, sparks and smoke.</item>
/// <item>The ground shaking: a heavy landing near where the camera looks jolts it (<see cref="CameraRig.Jolt"/>).</item>
/// </list>
/// Dust and smoke are unlit, so they take the light of the hour (<see cref="SetAir"/>): bright at noon, the blue
/// of the moonlit air by night.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>What a piece that comes down is made of: what its dust and its chips look like.</summary>
    private enum Debris : byte { Earth, Stone, Timber, Thatch, Tile, Hive, Char }

    private static Debris DebrisOf(BlockType t, bool charred)
    {
        if (charred && FireSystem.Flammable(t)) return Debris.Char;
        return t switch
        {
            BlockType.Thatch => Debris.Thatch,
            BlockType.RoofTile => Debris.Tile,
            BlockType.Hive => Debris.Hive,
            BlockType.Coal or BlockType.CoalRubble or BlockType.CharredWood => Debris.Char,
            BlockType.Planks or BlockType.Door or BlockType.Gate or BlockType.Palisade or BlockType.Trestle or BlockType.Floor
                or BlockType.Livewood or BlockType.WoodRubble or BlockType.TreeRubble or BlockType.Ladder => Debris.Timber,
            BlockType.Stone or BlockType.StoneBrick or BlockType.Rampart or BlockType.StoneRubble or BlockType.OreRubble
                or BlockType.LooseRock or BlockType.Scree or BlockType.Crystal or BlockType.IronOre or BlockType.GoldOre
                or BlockType.Road => Debris.Stone,
            _ when BlockInfo.IsTrunk(t) => Debris.Timber,
            _ => Debris.Earth,
        };
    }

    /// <summary>The dust a kind of debris raises: where it is thick and in its own shade, and where the light is on it.</summary>
    private static (Color Shade, Color Light) DustOf(Debris d) => d switch
    {
        Debris.Stone => (new Color(0.50f, 0.49f, 0.47f), new Color(0.82f, 0.80f, 0.76f)),
        Debris.Timber => (new Color(0.44f, 0.37f, 0.29f), new Color(0.76f, 0.67f, 0.54f)),
        Debris.Thatch => (new Color(0.52f, 0.45f, 0.29f), new Color(0.85f, 0.77f, 0.54f)),
        Debris.Tile => (new Color(0.50f, 0.38f, 0.32f), new Color(0.80f, 0.65f, 0.56f)),
        Debris.Hive => (new Color(0.31f, 0.25f, 0.20f), new Color(0.57f, 0.47f, 0.38f)),
        Debris.Char => (new Color(0.09f, 0.09f, 0.09f), new Color(0.30f, 0.29f, 0.28f)),
        _ => (new Color(0.42f, 0.36f, 0.30f), new Color(0.72f, 0.64f, 0.53f)),
    };

    /// <summary>The two colours of a kind of debris' chips, for a piece that brings none of its own.</summary>
    private static (Color A, Color B) ChipsOf(Debris d) => d switch
    {
        Debris.Stone => (new Color(0.58f, 0.56f, 0.52f), new Color(0.42f, 0.41f, 0.39f)),
        Debris.Timber => (new Color(0.54f, 0.39f, 0.23f), new Color(0.36f, 0.25f, 0.15f)),
        Debris.Thatch => (new Color(0.80f, 0.68f, 0.38f), new Color(0.60f, 0.50f, 0.27f)),
        Debris.Tile => (new Color(0.64f, 0.31f, 0.23f), new Color(0.45f, 0.22f, 0.17f)),
        Debris.Hive => (new Color(0.37f, 0.29f, 0.22f), new Color(0.26f, 0.20f, 0.15f)),
        Debris.Char => (new Color(0.11f, 0.10f, 0.10f), new Color(0.21f, 0.19f, 0.17f)),
        _ => (new Color(0.46f, 0.37f, 0.27f), new Color(0.34f, 0.27f, 0.20f)),
    };

    private static readonly Color SmokeBlack = new(0.07f, 0.065f, 0.06f), SmokeGrey = new(0.36f, 0.35f, 0.35f),
        SmokePale = new(0.62f, 0.61f, 0.60f);

    private const float Tps = Simulation.TicksPerSecond;

    /// <summary>A piece that came down: where (metres), the ground it raised its dust from, and what it was.</summary>
    private struct Thud
    {
        public Vector3 At;
        public float Ground;
        public int X, Z, Blocks;
        public bool Broke, Splash;
        public Debris Kind;
        public Color A, B;
        public double Born;
        public uint Seed;
        /// <summary>Half its breadth, more or less (metres), and how hard it came down (1: fast enough to break).</summary>
        public float Size, Hard;
    }

    /// <summary>A piece that went over and broke up where it met the ground (see <see cref="Smash"/>).</summary>
    private struct Slam
    {
        /// <summary>Its middle as it lay, the way it went (level, length 1), and half its length and width as it lay (metres).</summary>
        public Vector3 At, Way;
        public float Ground, Half, Wide;
        public int X, Z, Blocks;
        public bool Heavy;
        /// <summary>How far past an ordinary tower it is, 0 to 1 (see <see cref="GreatPiece"/>): a great tower, a citadel's keep tower.</summary>
        public float Great;
        public Debris Kind;
        public Color A, B;
        public double Born;
        public uint Seed;
    }

    /// <summary>
    /// How far past an ordinary tower a piece that went over is, 0 to 1, by its blocks: a stone tower's is none of
    /// it (175 blocks), a great tower's all of it (300).
    /// </summary>
    private static float GreatPiece(int blocks) => Math.Clamp((blocks - 180) / 100f, 0f, 1f);

    /// <summary>A piece going over (see <see cref="TopplingSection"/>): the line it turns about, and where it will land.</summary>
    private struct Tip
    {
        public int Id, X, Z;
        /// <summary>The ends of the line it turns about, the way it goes, and the middle and half sizes of the ground it comes down on (metres).</summary>
        public Vector3 A, B, Way, Land;
        public float LandX, LandZ;
        public bool Heavy;
        public Debris Kind;
        public Color ChipA, ChipB;
        public double Born;
        public float Ticks;
        public uint Seed;
        /// <summary>How far round it is (0 to 1) as last seen, and the tick it broke up (-1 while it turns).</summary>
        public float Turn;
        public double Ended;
    }

    /// <summary>A building coming down, and its heap for a while after (see <see cref="Wreck"/>).</summary>
    private sealed class Fall
    {
        public int Id;
        public Wreck? Wreck;
        public CollapseStyle Style;
        /// <summary>Its footprint (metres), its foot, its eaves and its top, and its ground's level (blocks).</summary>
        public float X0, Z0, X1, Z1, Base, Eaves, Top;
        public int Level, Height;
        /// <summary>The way the blow that brought it down went (level, length 1), or nothing.</summary>
        public Vector3 Push;
        public Debris Kind;
        public Color A, B;
        public double Born, Ended = -1;
        public uint Seed;
        public bool Live;
        /// <summary>
        /// The fire it had on it when it fell (see <see cref="Scar"/>), which goes on in what is left of it, and how
        /// black its smoke was. Nothing for one that had none.
        /// </summary>
        public List<Carried>? Fires;
        public float Dark;
        /// <summary>
        /// How great a building it was, by the room it took up: 0 a house or a hall, 1 a citadel (see
        /// <see cref="GreatFrom"/>). The dust of a great one rolls out wide for as long as it is coming down and
        /// stands high over its heap for a while after, and the ground shakes all the time it falls.
        /// </summary>
        public float Great;
        public Vector3 Mid => new((X0 + X1) * 0.5f, Base, (Z0 + Z1) * 0.5f);
    }

    /// <summary>The room (blocks: its footprint times its height) from which a building that falls is a great one, and that over which it is as great as any.</summary>
    private const float GreatFrom = 600f, GreatSpan = 2400f;
    /// <summary>Ticks between two shakes of the ground while a great building is coming down.</summary>
    private const int RumbleEvery = 3;

    /// <summary>
    /// One of the fires a building had on it when it fell, in its wreck: the block it stood in, how many blocks of
    /// rubble lay on it there, the level (blocks) of what lies on it now, how high its flame (none if 0), its seed
    /// and how thick its smoke (none if 0).
    /// </summary>
    private struct Carried
    {
        public int X, Y, Z, Deep, Top;
        public float Size, Seed, Smoke;
    }

    /// <summary>A timber of a burning wreck that burned through (see <see cref="BurntBlock"/>), or a spit of sparks out of a fire that something landed on.</summary>
    private struct Cinder
    {
        public Vector3 At;
        public int X, Z;
        public double Born;
        public uint Seed;
    }

    /// <summary>
    /// Fire on a building, or on what is left of one: a flame <see cref="Size"/> metres high standing at
    /// <see cref="At"/> (none if 0), and smoke rising from it, <see cref="Smoke"/> thick (none if 0) and
    /// <see cref="Dark"/> black (0 the grey of dust, 1 the black of burning timber). The pall over a whole fire has
    /// no flame of its own: it rises from all over <see cref="Spread"/> metres round the spot, lit from under.
    /// Smoke whose fire is dying thins away where it hangs: <see cref="Fade"/> is how much of it is left to see.
    /// </summary>
    public readonly record struct Blaze(Vector3 At, float Size, float Seed, float Smoke, float Dark, float Spread = 0f, float Fade = 1f);

    /// <summary>Where a damaged building's fire and smoke come from: the breaches in it that are open to the sky.</summary>
    private sealed class Scar
    {
        public int Lost = -1;
        public bool Flammable;
        public readonly List<(Vector3 At, uint H)> Spots = new();
        /// <summary>
        /// What it showed when it was last looked at, on the tick <see cref="Seen"/>: so many of its spots aflame and
        /// so many smoking, the flames this high, the smoke this thick and this black. Its wreck goes on with them.
        /// </summary>
        public int Flames, Smokes;
        public float Size, Smoke, Dark;
        public long Seen = -1;
    }

    private readonly List<Thud> _thuds = new();
    private readonly List<Slam> _slams = new();
    private readonly List<Tip> _tips = new();
    private readonly List<Fall> _falls = new();
    private readonly Dictionary<int, Fall> _fallById = new();
    private readonly List<Cinder> _cinders = new();
    private readonly List<Blaze> _blazes = new();
    private readonly List<(Vector3 At, float Size, float Seed)> _flames = new();
    private readonly Dictionary<int, Scar> _scars = new();
    private readonly List<WreckBlock> _standing = new();
    /// <summary>How many blocks of each kind of <see cref="Debris"/> a piece has, counted to find the commonest.</summary>
    private readonly int[] _kinds = new int[7];
    private readonly Dictionary<(int, int), (int Y, BlockType Block)> _tops = new();
    private readonly List<int> _stale = new();
    private long _collapseTick = -1;
    private long _blazedAt = -1;
    private int _blazeKey;

    /// <summary>Thuds, crashes and falls taken up as effects so far, and the fires and smokes drawn last frame: for scripted tests.</summary>
    private long _thudsTaken, _slamsTaken, _fallsTaken, _tipsTaken, _cindersTaken, _firesCarried, _greatFalls, _rumbles;
    /// <summary>Towers and towers' tops that have gone all the way over, and those that something stopped on the way (they broke up where they were).</summary>
    private long _wentOver, _stoppedShort;
    // Parts of standing buildings that gave way (see PhysicsSystem.GaveWay) taken up so far, those of them fire took
    // (they burn where they stand: see PartFires), and the flames standing on those now.
    private long _gaveWay, _partsAlight;
    private int _partFlames;
    private int _firesDrawn, _smokesDrawn;
    private float _jolted;

    /// <summary>How long (ticks) a landing's dust and chips are drawn, a crash's, and a fallen building's haze and smouldering after the last of it is down.</summary>
    private const float ThudLife = 70f, SlamLife = 90f, HazeLife = 100f, SmoulderLife = 18f * Tps, TipTail = 30f;
    /// <summary>Ticks between two looks at what burns, and the most smokes and flames drawn at once (the nearest).</summary>
    private const int BlazeEvery = 4, MaxSmokes = 48, MaxFlames = 140;
    /// <summary>Seconds a building goes on burning after the last fire that hit it.</summary>
    private const float FireLasts = 9f;
    /// <summary>
    /// How long (ticks) the fire a building had on it when it fell goes on in its heap once that is down, the flames
    /// going out over the first part of it; and how long the smoke that one going over whole leaves behind hangs.
    /// </summary>
    private const float GutterLife = 8f * Tps, DriftLife = 3.5f * Tps;
    /// <summary>Ticks in which the fire under a heap comes up to lick out of the top of it, once the last of the building is down.</summary>
    private const float LickOut = 16f;

    // ---- the light of the hour, and the wind ----

    private float _airBright = 0.9f, _airNight;
    private Color _airGlow = new(0.68f, 0.76f, 0.88f);
    private Vector3 _wind = new(0.3f, 0f, 0.17f);

    /// <summary>
    /// The light dust and smoke are seen in this frame, and the wind they drift on (metres a second): they are drawn
    /// unlit, so by night they take the colour of the moonlit air and are no brighter than the land they hang over.
    /// </summary>
    public void SetAir(DayCycle.Light light, float wind, Vector2 windTo)
    {
        _airBright = Math.Clamp(light.SunEnergy * 0.5f + light.AmbientEnergy * 0.6f, 0.15f, 1.2f);
        _airNight = light.Lanterns;
        _airGlow = light.Ambient;
        _wind = new Vector3(windTo.X, 0, windTo.Y) * (0.25f + 1.9f * wind);
    }

    /// <summary>Colour <paramref name="c"/> as it looks in this hour's light, <paramref name="alpha"/> of it.</summary>
    private Color Lit(Color c, float alpha)
    {
        float day = Math.Min(1.04f, _airBright * 1.1f);
        var night = new Color(c.R * _airGlow.R, c.G * _airGlow.G, c.B * _airGlow.B) * (0.8f * _airBright);
        var lit = (c * day).Lerp(night, _airNight);
        return new Color(lit.R, lit.G, lit.B, Math.Clamp(alpha, 0f, 1f));
    }

    /// <summary>
    /// The flames burning on buildings now (see <see cref="Blaze"/>): where each stands, how high and its own seed,
    /// for the ambience to draw with the rest of its fires and to light the night by.
    /// </summary>
    public IReadOnlyList<(Vector3 At, float Size, float Seed)> BuildingFlames => _flames;

    /// <summary>What drawing them costs a frame (<c>collapse_fx_ms</c>, <c>collapse_fx_worst_ms</c> in <c>print</c>).</summary>
    private readonly FrameCost _collapseCost = new();

    /// <summary>
    /// For <c>print</c>: how many towers of buildings have gone over and how many tops have been shot off and have
    /// fallen (the rules' own counts), how the last building fell, how many towers and tops went all the way over
    /// (<c>went_over</c>) and how many something stopped on the way (<c>stopped_short</c>), what of a collapse has
    /// been taken up as effects so far, what burns and smokes now, and what drawing it costs.
    /// </summary>
    public string DescribeCollapses() =>
        $"towers_fallen={_sim.Physics.TowersFallen} tops_fallen={_sim.Physics.TopsFallen} tops_shot_off={_sim.Combat.TopsShotOff} last_fall={DescribeFall(_lastWreck)} " +
        $"bays_folded={_sim.Combat.BaysGivenWay} roofs_fell_in={_sim.Combat.RoofsGivenWay} parts_burnt={_sim.Physics.PartsBurnt} gave_way={_gaveWay} parts_alight={_partsAlight} part_flames={_partFlames} " +
        $"{DescribeOpened()} " +
        $"thuds={_thudsTaken} crashes={_slamsTaken} falls={_fallsTaken} great_falls={_greatFalls} fall_rumbles={_rumbles} tips={_tipsTaken} went_over={_wentOver} stopped_short={_stoppedShort} cinders={_cindersTaken} " +
        $"collapse_fx={_thuds.Count + _slams.Count + _falls.Count + _tips.Count + _cinders.Count} " +
        $"building_fires={_firesDrawn} building_smokes={_smokesDrawn} blazes={_blazes.Count} fires_carried={_firesCarried} " +
        $"jolt={_jolted:F2} {_collapseCost.Take("collapse_fx")}";

    // ---- taking up what happened ----

    private void ResetCollapses()
    {
        _thuds.Clear();
        _slams.Clear();
        _tips.Clear();
        _falls.Clear();
        _fallById.Clear();
        _cinders.Clear();
        _blazes.Clear();
        _flames.Clear();
        _scars.Clear();
        _blazedAt = -1;
    }

    /// <summary>
    /// A piece came down in the tick just played (see <see cref="PhysicsSystem.Landings"/>): its dust and its chips are
    /// drawn from now on. <paramref name="chips"/> are the colours of the piece as it was drawn, if it has any of its own.
    /// </summary>
    public void Landed(in Landing l, Color[]? chips)
    {
        if (_sim.Tick < _collapseTick) ResetCollapses();
        float bs = ChunkMesher.BlockSize;
        var kind = l.Section == 0 ? Debris.Earth : DebrisOf(l.Of, l.Charred);
        var (a, b) = chips is { Length: > 0 } && kind != Debris.Char ? (chips[0], chips[^1].Darkened(chips.Length == 1 ? 0.25f : 0f)) : ChipsOf(kind);
        var at = new Vector3(l.X + 0.5f, l.Y + 0.5f, l.Z + 0.5f) * bs;
        int level = SurfaceUnder(l.X, l.Y + 1, l.Z, l.Splash);
        float hard = Math.Clamp(l.Speed / (float)PhysicsSystem.BreakSpeed, 0.4f, 1.7f);
        _thuds.Add(new Thud
        {
            At = at, Ground = GroundAt(at.X, at.Z, level), X = l.X, Z = l.Z, Blocks = l.Blocks, Broke = l.Broke, Splash = l.Splash,
            Kind = kind, A = a, B = b, Born = _sim.Tick - 1,
            Seed = Mix((uint)_sim.Tick * 2654435761u ^ (uint)l.Section * 40503u ^ (uint)(l.X * 73856093) ^ (uint)(l.Z * 83492791)),
            Size = Math.Clamp(Mathf.Sqrt(l.Blocks) * 0.5f, 0.7f, 3.2f) * bs, Hard = hard,
        });
        _thudsTaken++;
        if (l.Section != 0) Jolt(at, Mathf.Sqrt(l.Blocks) / 10f * hard);
    }

    /// <summary>
    /// The level (blocks) of what a piece landing at column (x, z) came down on: the top of the first solid block at
    /// or under <paramref name="y"/>, or of the water there for one that fell in it.
    /// </summary>
    private int SurfaceUnder(int x, int y, int z, bool water = false)
    {
        var w = _sim.World;
        if (!w.InBounds(x, 0, z)) return Math.Max(0, y);
        int top = Math.Clamp(y, 0, w.SizeY - 1), low = Math.Max(0, y - 14);
        for (int k = top; k >= low; k--)
        {
            var t = w.Get(x, k, z);
            if (BlockInfo.IsSolid(t) || (water && t == BlockType.Water)) return k + 1;
        }
        return low;
    }

    /// <summary>The ground shakes at <paramref name="at"/> (metres): the camera is jolted by how near it looks and how close in it is.</summary>
    private void Jolt(Vector3 at, float power)
    {
        if (power < 0.06f || _camera.GetParent() is not CameraRig rig) return;
        float d = rig.GlobalPosition.DistanceTo(at);
        float near = 1f / (1f + d * d / (24f * 24f));
        float zoom = Math.Clamp(45f / Math.Max(1f, rig.Distance), 0.2f, 1.25f);
        float jolt = Math.Min(0.9f, power * near * zoom);
        if (jolt < 0.03f) return;
        rig.Jolt(jolt);
        _jolted = Math.Max(_jolted, jolt);
    }

    /// <summary>
    /// After each tick (and after that tick's <see cref="Landed"/>): takes up the pieces that broke up as they went
    /// over, the timbers that burned through, the buildings that fell and the pieces going over, and every few ticks
    /// looks again at what burns.
    /// </summary>
    public void CollapseTick()
    {
        long tick = _sim.Tick;
        if (tick < _collapseTick) ResetCollapses();
        _collapseTick = tick;
        float bs = ChunkMesher.BlockSize;
        var physics = _sim.Physics;

        // A part of a standing building let go (a stretch of wall folding in, the roof falling in): the ground feels
        // it. Its dust and chips are those of its pieces, as they go over and as they land.
        foreach (var g in physics.GaveWay)
        {
            if (!_fog.Sees(g.X, g.Z)) continue;
            _gaveWay++;
            // One that fire took goes block by block where it stands (see PartFires): nothing of it shakes the ground.
            if (g.Burnt) _partsAlight++;
            else Jolt(new Vector3(g.X + 0.5f, g.Y + 0.5f, g.Z + 0.5f) * bs, Mathf.Sqrt(g.Blocks) / 14f);
        }

        foreach (var s in physics.Smashes)
        {
            // What went over is over: its dust stops breaking from its foot.
            for (int k = 0; k < _tips.Count; k++)
                if (_tips[k].Id == s.Piece && _tips[k].Ended < 0) _tips[k] = _tips[k] with { Ended = tick - 1, Turn = s.Turn / (float)PhysicsSystem.FullTurn };
            if (s.Heavy && s.Turn >= PhysicsSystem.FullTurn) _wentOver++;
            else if (s.Heavy) _stoppedShort++;
            if (!_fog.Sees(s.X, s.Z)) continue;
            var kind = DebrisOf(s.Of, false);
            var (a, b) = ChipsOf(kind);
            var at = new Vector3(s.X + 0.5f, s.Y + 0.5f, s.Z + 0.5f) * bs;
            // As far over as it got, it lies that much of its length along the ground.
            float lie = Mathf.Sin(Math.Clamp(s.Turn / (float)PhysicsSystem.FullTurn, 0f, 1f) * Mathf.Pi / 2);
            int level = SurfaceUnder(s.X, s.Y, s.Z);
            _slams.Add(new Slam
            {
                At = at, Way = new Vector3(s.DirX, 0, s.DirZ), Ground = GroundAt(at.X, at.Z, level), X = s.X, Z = s.Z,
                Half = Math.Max(0.5f, s.Length * lie * 0.5f) * bs, Wide = Math.Max(1, s.Width) * 0.5f * bs,
                Blocks = s.Blocks, Heavy = s.Heavy, Great = s.Heavy ? GreatPiece(s.Blocks) : 0f, Kind = kind, A = a, B = b, Born = tick - 1,
                Seed = Mix((uint)tick * 2246822519u ^ (uint)s.Piece * 3266489917u),
            });
            _slamsTaken++;
            Jolt(at, s.Heavy ? 1.2f + 0.9f * GreatPiece(s.Blocks) : Mathf.Sqrt(s.Blocks) / 12f);
        }

        // Timbers burned through: a few of each tick's are enough to see it burn.
        var burnt = physics.BurntOut;
        int every = Math.Max(1, burnt.Count / 4);
        for (int k = (int)(tick % every); k < burnt.Count; k += every)
        {
            var c = burnt[k];
            if (!_fog.Sees(c.X, c.Z)) continue;
            _cinders.Add(new Cinder
            {
                At = new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f) * bs, X = c.X, Z = c.Z, Born = tick - 1,
                Seed = Mix((uint)tick * 2654435761u ^ (uint)(c.X * 73856093) ^ (uint)(c.Y * 19349663) ^ (uint)(c.Z * 83492791)),
            });
            _cindersTaken++;
        }

        TakeFalls(tick);
        TakeTips(tick);
        bool burning = false;
        foreach (var f in _falls) burning |= f.Wreck != null && (f.Style == CollapseStyle.Burnt || f.Fires != null);
        foreach (var piece in physics.Falling) burning |= Alight(piece, tick);
        if (_blazedAt < 0 || tick - _blazedAt >= (burning ? 2 : BlazeEvery)) FindBlazes(tick);
    }

    /// <summary>
    /// For <c>print</c>: of the buildings that stand, how many walls are breached and how many roofs have fallen in
    /// (what their panels say: see <see cref="Hud.GaveWayText"/>), and the words of the first of them that says
    /// anything, with underscores for spaces (<c>none</c> if none does).
    /// </summary>
    private string DescribeOpened()
    {
        int breached = 0, roofless = 0;
        string? says = null;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.State != BuildingState.Active || b.Lost == 0 || b.Shape.Frame is not { } frame) continue;
            breached += frame.Breached(b);
            if (frame.RoofDown(b)) roofless++;
            says ??= Hud.GaveWayText(b);
        }
        return $"walls_breached={breached} roofs_down={roofless} panel_says={(says ?? "none").Replace(' ', '_')}";
    }

    // The building last seen to fall (see DescribeFall).
    private Wreck? _lastWreck;

    /// <summary>
    /// For scripted tests: the building last seen to fall, how it came down, what it fell to and the side of it that
    /// gave way (where it was most broken, or where the blow that felled it came from: see
    /// <see cref="CombatSystem.HowItFalls"/>), as <c>town_hall:CavedIn:Undermine:east</c>, and for one that went over
    /// whole the way it went, as <c>stone_tower:Toppled:Blow:east:to_west</c>; <c>none</c> before any.
    /// </summary>
    private static string DescribeFall(Wreck? w)
    {
        if (w == null) return "none";
        string way = w.DirX > 0 ? ":to_east" : w.DirX < 0 ? ":to_west" : w.DirZ > 0 ? ":to_south" : w.DirZ < 0 ? ":to_north" : "";
        return $"{w.Def.Id}:{w.Style}:{w.Cause}:{SideOf(w)}{way}";
    }

    /// <summary>The side of a wreck's own ground that what brought it down came from: north, east, south or west, or middle.</summary>
    private static string SideOf(Wreck w)
    {
        if (w.FromX2 == int.MinValue) return "middle";
        int dx = w.FromX2 - (w.X + w.MaxX + 1), dz = w.FromZ2 - (w.Z + w.MaxZ + 1);
        if (dx == 0 && dz == 0) return "middle";
        return Math.Abs(dx) >= Math.Abs(dz) ? (dx > 0 ? "east" : "west") : dz > 0 ? "south" : "north";
    }

    /// <summary>The buildings that fell: each taken up when it is first seen, and followed until the last of it is down.</summary>
    private void TakeFalls(long tick)
    {
        float bs = ChunkMesher.BlockSize;
        foreach (var f in _falls) f.Live = false;
        foreach (var w in _sim.Physics.Wrecks)
        {
            if (!_fallById.TryGetValue(w.Id, out var f))
            {
                f = new Fall
                {
                    Id = w.Id, X0 = w.X * bs, Z0 = w.Z * bs, X1 = (w.MaxX + 1) * bs, Z1 = (w.MaxZ + 1) * bs,
                    Base = w.Y * bs, Eaves = (w.Y + Math.Clamp(w.Def.WallHeight, 1, w.Height)) * bs, Top = (w.Y + w.Height) * bs,
                    Level = w.Y, Height = w.Height, Born = w.Started,
                    Seed = Mix((uint)w.Id * 2654435761u ^ (uint)w.Started * 40503u),
                    Great = Math.Clamp(((w.MaxX - w.X + 1) * (w.MaxZ - w.Z + 1) * w.Height - GreatFrom) / GreatSpan, 0f, 1f),
                };
                if (w.FromX2 != int.MinValue)
                {
                    var push = new Vector3((w.X + w.MaxX + 1) * 0.5f - w.FromX2 * 0.5f, 0, (w.Z + w.MaxZ + 1) * 0.5f - w.FromZ2 * 0.5f);
                    if (push.LengthSquared() > 0.01f) f.Push = push.Normalized();
                }
                // What it is made of: the commonest of what stands, and two of its own colours for its chips.
                _standing.Clear();
                w.Standing(_standing);
                var kinds = _kinds;
                Array.Clear(kinds);
                foreach (var c in _standing) kinds[(int)DebrisOf(c.Block, false)]++;
                int best = (int)Debris.Timber;
                for (int k = 0; k < kinds.Length; k++)
                    if (kinds[k] > kinds[best]) best = k;
                f.Kind = (Debris)best;
                (f.A, f.B) = ChipsOf(f.Kind);
                if (BuildingModels.PartsOf(_sim, w.Source) is { } parts)
                {
                    // Of the model it is drawn as: the tones of two of its blocks of that kind, a third and two thirds of the way through it.
                    int found = 0;
                    for (int k = 0; k < _standing.Count && found < 2; k++)
                    {
                        var c = _standing[k];
                        if (k < _standing.Count * (found + 1) / 3 || DebrisOf(c.Block, false) != f.Kind) continue;
                        int at = parts.At(c.X - w.X, c.Y - w.Y, c.Z - w.Z);
                        if (at < 0) continue;
                        if (found++ == 0) f.A = parts.ToneOf(at);
                        else f.B = parts.ToneOf(at);
                    }
                }
                // The fire it had on it a moment ago is not put out by its fall (one that burns down is all fire as it is).
                if (w.Style != CollapseStyle.Burnt && _scars.TryGetValue(w.Source.Building, out var scar)
                    && scar.Flames + scar.Smokes > 0 && tick - scar.Seen <= 3 * BlazeEvery)
                {
                    f.Fires = new();
                    f.Dark = scar.Dark;
                    for (int k = 0; k < scar.Spots.Count && k < Math.Max(scar.Flames, scar.Smokes); k++)
                    {
                        var (at, h) = scar.Spots[k];
                        float r = (h >> 8 & 255) / 255f;
                        int x = (int)MathF.Floor(at.X / bs), y = (int)MathF.Floor(at.Y / bs), z = (int)MathF.Floor(at.Z / bs);
                        int top = FireLevel(x, y, z);
                        f.Fires.Add(new Carried
                        {
                            X = x, Y = y, Z = z, Deep = Math.Max(0, top - y), Top = top,
                            Size = k < scar.Flames ? scar.Size * (0.8f + 0.5f * r) : 0f, Seed = r, Smoke = k < scar.Smokes ? scar.Smoke : 0f,
                        });
                    }
                    _firesCarried++;
                    _blazedAt = -1; // looked at anew this tick: its fire is the wreck's from now on
                }
                _falls.Add(f);
                _fallById[w.Id] = f;
                _fallsTaken++;
                _lastWreck = w;
                if (f.Great > 0f) _greatFalls++;
                if (w.Style == CollapseStyle.Flattened && Seen(f)) Jolt(f.Mid, 1.1f);
            }
            f.Live = true;
            f.Wreck = w;
            f.Style = w.Style;
            // A great building coming down: the ground shakes with it until the last of it is down.
            if (f.Great > 0f && tick % RumbleEvery == 0 && tick < w.Ends && Seen(f))
            {
                Jolt(f.Mid, 0.22f + 0.38f * f.Great);
                _rumbles++;
            }
        }
        foreach (var f in _falls)
            if (!f.Live && f.Wreck != null)
            {
                f.Wreck = null;
                f.Ended = tick - 1;
                // The last of it down on its fire: a spit of sparks and a curl of black smoke out of the heap at each flame.
                if (f.Fires == null || f.Style == CollapseStyle.Toppled) continue;
                foreach (var c in f.Fires)
                    if (c.Size > 0f) Spit(c.X, FireLevel(c.X, c.Y, c.Z), c.Z, tick, f.Seed);
            }
    }

    /// <summary>Sparks spat out of a fire at the top of column (x, z), at the level <paramref name="top"/> (blocks), by what landed on it.</summary>
    private void Spit(int x, int top, int z, long tick, uint seed)
    {
        if (!_fog.Sees(x, z)) return;
        _cinders.Add(new Cinder
        {
            At = new Vector3(x + 0.5f, top + 0.2f, z + 0.5f) * ChunkMesher.BlockSize, X = x, Z = z, Born = tick - 1,
            Seed = Mix(seed ^ (uint)tick * 2654435761u ^ (uint)(x * 73856093) ^ (uint)(top * 19349663) ^ (uint)(z * 83492791)),
        });
    }

    /// <summary>The pieces going over: each taken up when it is first seen.</summary>
    private void TakeTips(long tick)
    {
        float bs = ChunkMesher.BlockSize;
        foreach (var t in _sim.Physics.Toppling)
        {
            int at = -1;
            for (int k = _tips.Count - 1; k >= 0 && at < 0; k--)
                if (_tips[k].Id == t.Id) at = k;
            float turn = t.Turn / (float)PhysicsSystem.FullTurn;
            if (at >= 0)
            {
                _tips[at] = _tips[at] with { Turn = turn };
                continue;
            }
            // The line along its foot on the side it falls to, as wide as it is.
            int lo = int.MaxValue, hi = int.MinValue, sx = 0, sz = 0;
            var kinds = _kinds;
            Array.Clear(kinds);
            foreach (var b in t.Blocks)
            {
                int across = t.DirX != 0 ? b.Z : b.X;
                lo = Math.Min(lo, across);
                hi = Math.Max(hi, across);
                sx += b.X;
                sz += b.Z;
                kinds[(int)DebrisOf(b.Block, false)]++;
            }
            if (t.Blocks.Count == 0) continue;
            int best = 0;
            for (int k = 1; k < kinds.Length; k++)
                if (kinds[k] > kinds[best]) best = k;
            var a = t.DirX != 0 ? new Vector3(t.Plane, t.Level, lo) : new Vector3(lo, t.Level, t.Plane);
            var b2 = t.DirX != 0 ? new Vector3(t.Plane, t.Level, hi + 1) : new Vector3(hi + 1, t.Level, t.Plane);
            var (ca, cb) = ChipsOf((Debris)best);
            _tips.Add(new Tip
            {
                Id = t.Id, X = sx / t.Blocks.Count, Z = sz / t.Blocks.Count, A = a * bs, B = b2 * bs, Way = new Vector3(t.DirX, 0, t.DirZ),
                Land = new Vector3((t.LandX0 + t.LandX1 + 1) * 0.5f, t.LandY, (t.LandZ0 + t.LandZ1 + 1) * 0.5f) * bs,
                LandX = (t.LandX1 - t.LandX0 + 1) * 0.5f * bs, LandZ = (t.LandZ1 - t.LandZ0 + 1) * 0.5f * bs,
                Heavy = t.Heavy, Kind = (Debris)best, ChipA = ca, ChipB = cb, Born = t.Started, Ticks = t.Ticks,
                Seed = Mix((uint)t.Id * 2654435761u ^ (uint)t.Started * 97u), Turn = turn, Ended = -1,
            });
            _tipsTaken++;
        }
        // One that is gone without a crash (it had nothing left to break into) is over too.
        for (int k = 0; k < _tips.Count; k++)
        {
            if (_tips[k].Ended >= 0) continue;
            bool live = false;
            foreach (var t in _sim.Physics.Toppling) live |= t.Id == _tips[k].Id;
            if (!live) _tips[k] = _tips[k] with { Ended = tick - 1 };
        }
    }

    private bool Seen(Fall f)
    {
        float bs = ChunkMesher.BlockSize;
        int x0 = (int)(f.X0 / bs), z0 = (int)(f.Z0 / bs), x1 = (int)(f.X1 / bs) - 1, z1 = (int)(f.Z1 / bs) - 1;
        return _fog.Sees((x0 + x1) / 2, (z0 + z1) / 2) || _fog.Sees(x0, z0) || _fog.Sees(x1, z1) || _fog.Sees(x0, z1) || _fog.Sees(x1, z0);
    }

    private static uint Hash3(int x, int y, int z, int k) =>
        Mix((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)k * 2654435761u);

    // ---- what burns ----

    /// <summary>
    /// Finds what burns and smokes now: the wrecks burning down, alight on top of what still stands of them; their
    /// heaps for a while after; and the standing buildings hurt badly enough, or by fire, at their breaches.
    /// </summary>
    private void FindBlazes(long tick)
    {
        _blazedAt = tick;
        _blazes.Clear();
        float bs = ChunkMesher.BlockSize;
        var world = _sim.World;

        foreach (var f in _falls)
        {
            if (!Seen(f)) continue;
            if (f.Style != CollapseStyle.Burnt)
            {
                if (f.Fires != null) CarryFires(f, tick);
                continue;
            }
            if (f.Wreck is { } w)
            {
                // Alight on top: the highest block of each column that still stands, one column in three.
                _standing.Clear();
                w.Standing(_standing);
                _tops.Clear();
                foreach (var c in _standing)
                {
                    if (world.Get(c.X, c.Y, c.Z) != c.Block) continue; // gone some other way since
                    if (!_tops.TryGetValue((c.X, c.Z), out var top) || c.Y > top.Y) _tops[(c.X, c.Z)] = (c.Y, c.Block);
                }
                int share = _tops.Count > 48 ? 5 : 3, high = int.MinValue;
                foreach (var ((x, z), top) in _tops)
                {
                    high = Math.Max(high, top.Y);
                    uint h = Hash3(x, 0, z, w.Id);
                    if (h % (uint)share != 0) continue;
                    float r = (h >> 8 & 255) / 255f;
                    bool timber = FireSystem.Flammable(top.Block);
                    _blazes.Add(new Blaze(new Vector3(x + 0.5f, top.Y + 1f, z + 0.5f) * bs, (timber ? 1.05f : 0.7f) + 0.75f * r, r,
                        (h >> 16) % 3u == 0 ? 1f : 0f, 1f));
                }
                // And the pall of it over the whole, thicker the bigger the building.
                if (_tops.Count > 0)
                    _blazes.Add(new Blaze(new Vector3(f.Mid.X, (high + 0.5f) * bs, f.Mid.Z), 0f, (f.Seed & 255) / 255f,
                        Math.Clamp(1.7f + 0.02f * _tops.Count, 1.8f, 3f), 1f, Math.Max(f.X1 - f.X0, f.Z1 - f.Z0) * 0.4f));
            }
            else if (f.Ended >= 0 && tick - f.Ended < SmoulderLife)
            {
                // The heap smoulders: a few small fires that die down, and smoke thinning away after them.
                float gone = (float)(tick - f.Ended) / SmoulderLife;
                int n = Math.Clamp((int)((f.X1 - f.X0) * (f.Z1 - f.Z0) / 1.6f), 2, 6);
                for (int k = 0; k < n; k++)
                {
                    float r0 = Rand(f.Seed, 400 + k * 3), r1 = Rand(f.Seed, 401 + k * 3), r2 = Rand(f.Seed, 402 + k * 3);
                    float x = Mathf.Lerp(f.X0 + 0.3f, f.X1 - 0.3f, r0), z = Mathf.Lerp(f.Z0 + 0.3f, f.Z1 - 0.3f, r1);
                    int level = SurfaceUnder((int)(x / bs), f.Level + f.Height + 1, (int)(z / bs));
                    float flame = (0.95f + 0.4f * r2) * (1f - gone * (2.2f + 1.6f * r2));
                    _blazes.Add(new Blaze(new Vector3(x, level * bs, z), flame > 0.3f ? flame : 0f, r2,
                        k % 2 == 0 ? Math.Max(0f, 1f - gone * 1.15f) : 0f, Mathf.Lerp(0.9f, 0.45f, gone)));
                }
                // The pall thins away over the first two thirds of it.
                if (gone < 0.66f)
                {
                    float size = Math.Max(f.X1 - f.X0, f.Z1 - f.Z0), still = 1f - gone / 0.66f;
                    _blazes.Add(new Blaze(new Vector3(f.Mid.X, GroundAt(f.Mid.X, f.Mid.Z, f.Level) + 0.4f, f.Mid.Z), 0f, (f.Seed & 255) / 255f,
                        0.5f + Math.Clamp(1.1f + 0.2f * size, 1.3f, 2.2f) * still, Mathf.Lerp(0.55f, 1f, still), size * 0.4f));
                }
            }
        }

        PartFires(tick);

        // Standing buildings.
        foreach (var b in _sim.Buildings.All)
        {
            if (b.State != BuildingState.Active || !b.Damaged || !_fog.Shows(b)) continue;
            int stage = SiegeRenderer.StageOf(b);
            // A building set ablaze by a torch has its roof fire and smoke drawn by Ambience.AddBuildingFire. The torch's
            // scorching is fire damage too, which drew a second full fire with its own smoke over that one; here it only
            // burns at the holes the damage has opened (none while it is whole).
            bool torched = b.Ablaze > 0;
            if (torched && stage == 0) continue;
            bool alight = !torched && b.LastHitKind == HitKind.Fire && b.LastHurt >= 0 && tick - b.LastHurt < FireLasts * Tps;
            if (stage == 0 && !alight) continue;
            if (!_scars.TryGetValue(b.Id, out var scar)) _scars[b.Id] = scar = new Scar();
            if (scar.Lost != b.Lost) Read(b, scar);
            // A wall of stone only cracks and sheds dust (see SiegeRenderer); timber burns, and anything fire has hold of.
            bool burns = alight || (scar.Flammable && !b.Def.IsRampart);
            if (!burns && (b.Def.IsRampart || stage < 3)) continue;
            int flames = !burns ? 0 : alight ? 2 + stage * 2 : stage == 3 ? 4 : stage == 2 ? 1 : 0;
            if (torched) flames = stage;
            int smokes = torched ? 0 : alight ? 1 + stage : stage;
            float dark = burns ? (alight || stage == 3 ? 1f : 0.7f) : 0.15f;
            float size = 0.7f + 0.22f * stage + (alight ? 0.2f : 0f), smoke = burns ? 0.55f + 0.2f * stage : 0.45f;
            // Remembered for its wreck, should it fall with this on it (see TakeFalls).
            (scar.Flames, scar.Smokes, scar.Size, scar.Smoke, scar.Dark, scar.Seen) = (flames, smokes, size, smoke, dark, tick);
            for (int k = 0; k < scar.Spots.Count && k < Math.Max(flames, smokes); k++)
            {
                var (at, h) = scar.Spots[k];
                float r = (h >> 8 & 255) / 255f;
                _blazes.Add(new Blaze(at, k < flames ? size * (0.8f + 0.5f * r) : 0f, r, k < smokes ? smoke : 0f, dark));
            }
        }
        if (_scars.Count > _sim.Buildings.All.Count * 2 + 64)
        {
            _stale.Clear();
            foreach (int id in _scars.Keys)
                if (_sim.Buildings.Get(id) == null) _stale.Add(id);
            foreach (int id in _stale) _scars.Remove(id);
        }

        // The flames, for the ambience: the nearest to where the camera looks, if there are too many.
        var focus = _camera.GetParent() is Node3D rig ? rig.GlobalPosition : _camera.GlobalPosition;
        if (_blazes.Count > MaxSmokes) _blazes.Sort((p, q) => p.At.DistanceSquaredTo(focus).CompareTo(q.At.DistanceSquaredTo(focus)));
        _flames.Clear();
        int key = _blazes.Count;
        foreach (var z in _blazes)
        {
            if (z.Size <= 0f || _flames.Count >= MaxFlames) continue;
            _flames.Add((z.At, z.Size, z.Seed));
            key = key * 31 + (int)(z.At.X * 8) + (int)(z.At.Y * 8) * 7 + (int)(z.At.Z * 8) * 13 + (int)(z.Size * 16);
        }
        if (key != _blazeKey)
        {
            _blazeKey = key;
            FlamesChanged?.Invoke();
        }
    }

    /// <summary>True if the piece is of a part of a standing building that burns where it stands (see <see cref="PhysicsSystem.BurnPart"/>) and its turn has not come: it hangs there still, alight.</summary>
    private static bool Alight(FallingSection s, long tick) => (s.BurnsAway || s.Charred) && s.From != null && s.Started > tick;

    /// <summary>
    /// The parts of standing buildings that burn where they stand (a timber wall that gave way to fire, a thatch roof:
    /// see <see cref="PhysicsSystem.BurnPart"/>): what is left of each hangs until its turn to burn away or fall, and
    /// is alight on top meanwhile, a flame on every other column of it and smoke off some of those. So the fire is
    /// seen to work down a wall and across a roof as the blocks go.
    /// </summary>
    private void PartFires(long tick)
    {
        float bs = ChunkMesher.BlockSize;
        _tops.Clear();
        foreach (var s in _sim.Physics.Falling)
        {
            if (!Alight(s, tick)) continue;
            foreach (var c in s.Blocks)
                if (!_tops.TryGetValue((c.X, c.Z), out var top) || c.Y > top.Y) _tops[(c.X, c.Z)] = (c.Y, c.Block);
        }
        _partFlames = 0;
        foreach (var ((x, z), top) in _tops)
        {
            if (!_fog.Sees(x, z)) continue;
            uint h = Hash3(x, 7, z, 0x51F1);
            // Every other column, and any that stands alone.
            if ((x + z & 1) != 0 && (_tops.ContainsKey((x + 1, z)) || _tops.ContainsKey((x - 1, z)) || _tops.ContainsKey((x, z + 1)) || _tops.ContainsKey((x, z - 1)))) continue;
            float r = (h >> 8 & 255) / 255f;
            _blazes.Add(new Blaze(new Vector3(x + 0.5f, top.Y + 1f, z + 0.5f) * bs, 0.85f + 0.6f * r, r, (h >> 16) % 3u == 0 ? 0.8f : 0f, 1f));
            _partFlames++;
        }
    }

    /// <summary>
    /// The fire a building had on it when it fell, going on in what is left of it. Each flame stays under the rubble
    /// it burned under and rides down on whatever its column still holds up; what lands on it buries it as deep
    /// again, and sparks spit out of what covers it; it gets lower as more of the building comes down on it. Once
    /// the last of it is down the flame licks out of the top of the heap, gutters and goes out, each in its own
    /// time, and the smoke thins away after it. One that goes over whole takes its fire with it, and only the smoke
    /// it left in the air hangs where it stood and drifts off.
    /// </summary>
    private void CarryFires(Fall f, long tick)
    {
        float bs = ChunkMesher.BlockSize;
        bool over = f.Style == CollapseStyle.Toppled;
        // How far gone it is: not at all while the building comes down, then more and more.
        float gone = over ? (float)(tick - f.Born) / DriftLife : f.Ended < 0 ? 0f : (float)(tick - f.Ended) / GutterLife;
        if (gone >= 1f) return;
        float left = 1f - gone;
        // Smothered as it comes down: the flames are two fifths lower by the time the last of it has landed on them.
        float under = f.Wreck is { } w && w.Ends > f.Born ? Math.Clamp((float)((tick - f.Born) / (w.Ends - f.Born)), 0f, 1f) : 1f;
        // As deep under the rubble as it burned, until the heap is down; then up through it.
        float buried = f.Ended < 0 ? 1f : Math.Clamp(1f - (float)(tick - f.Ended) / LickOut, 0f, 1f);
        var fires = f.Fires!;
        for (int k = 0; k < fires.Count; k++)
        {
            var c = fires[k];
            float flame = over ? 0f : c.Size * (1f - 0.4f * under) * (1f - gone * (2.2f + 1.6f * c.Seed));
            if (flame < 0.3f) flame = 0f;
            if (flame <= 0f && c.Smoke <= 0f) continue;
            float level = c.Y;
            if (!over)
            {
                int top = FireLevel(c.X, c.Y, c.Z);
                if (top != c.Top)
                {
                    // More of the building has landed on it: sparks out of what covers it now.
                    if (top > c.Top && flame > 0f) Spit(c.X, top, c.Z, tick, f.Seed + (uint)k);
                    c.Top = top;
                    fires[k] = c;
                }
                level = top - c.Deep * buried;
            }
            // Greyer as the fire under it dies, and thinner: slowly at first, gone at the end.
            _blazes.Add(new Blaze(new Vector3((c.X + 0.5f) * bs, (level + 0.05f) * bs, (c.Z + 0.5f) * bs), flame, c.Seed, c.Smoke,
                Mathf.Lerp(f.Dark, f.Dark * 0.45f, gone), 0f, left * Mathf.Sqrt(left)));
        }
    }

    /// <summary>
    /// The level (blocks) of what a fire that stood in the block (x, y, z) of a building has to stand on in its
    /// wreck: down on whatever is left under it as that goes, and the top of whatever lies on it. Not the top of
    /// its column, where a roof may still hang over the breach it burns in.
    /// </summary>
    private int FireLevel(int x, int y, int z)
    {
        var w = _sim.World;
        if (!w.InBounds(x, 0, z)) return y;
        int k = Math.Clamp(y, 1, w.SizeY - 1);
        if (BlockInfo.IsSolid(w.Get(x, k, z)))
        {
            for (int top = Math.Min(w.SizeY - 1, k + 10); k < top && BlockInfo.IsSolid(w.Get(x, k, z)); k++) { }
            return k;
        }
        for (int low = Math.Max(1, k - 14); k > low && !BlockInfo.IsSolid(w.Get(x, k - 1, z)); k--) { }
        return k;
    }

    /// <summary>Raised when the flames on buildings change (see <see cref="BuildingFlames"/>), so that they are drawn anew at once.</summary>
    public event Action? FlamesChanged;

    /// <summary>
    /// Where a damaged building's fire and smoke come from: the lowest block missing from each column of it that is
    /// open to the sky above and still has something under it (a breach in a wall, down to the floor; a hole in the
    /// roof). One that has lost nothing yet burns from its top.
    /// </summary>
    private static void Read(Building b, Scar scar)
    {
        float bs = ChunkMesher.BlockSize;
        scar.Lost = b.Lost;
        scar.Spots.Clear();
        var shape = b.Shape;
        var blocks = shape.Blocks;
        int n = Math.Min(b.Placed, blocks.Count), burn = 0, top = 0;
        bool Stands(int k) => k >= 0 && k < n && !b.IsGone(k);
        for (int k = 0; k < n; k++)
        {
            var t = blocks[k];
            if (FireSystem.Flammable(t.Block)) burn++;
            if (!b.IsGone(k))
            {
                top = Math.Max(top, t.Y);
                continue;
            }
            if (Stands(shape.BlockAt(t.X, t.Y + 1, t.Z))) continue;
            if (t.Y > 0 && !Stands(shape.BlockAt(t.X, t.Y - 1, t.Z))) continue;
            scar.Spots.Add((new Vector3(b.X + t.X + 0.5f, b.Y + t.Y + 0.05f, b.Z + t.Z + 0.5f) * bs, Hash3(t.X, t.Y, t.Z, b.Id)));
        }
        scar.Flammable = burn * 3 >= n;
        if (scar.Spots.Count == 0)
            for (int k = 0; k < n; k++)
            {
                var t = blocks[k];
                if (t.Y == top && !b.IsGone(k))
                    scar.Spots.Add((new Vector3(b.X + t.X + 0.5f, b.Y + t.Y + 1f, b.Z + t.Z + 0.5f) * bs, Hash3(t.X, t.Y, t.Z, b.Id)));
            }
        // Always the same few of them, whatever else is knocked out after.
        scar.Spots.Sort((p, q) => p.H.CompareTo(q.H));
    }

    // ---- the frame ----

    /// <summary>Draws every landing, crash, fall and fire as it is now; <paramref name="now"/> is the match time in ticks.</summary>
    private void DrawCollapses(double now)
    {
        if (_sim.Tick < _collapseTick) ResetCollapses();
        _jolted = Math.Max(0f, _jolted - 0.02f);
        // A town coming down all at once: fewer bits to each landing, so the whole stays light to draw.
        float busy = Math.Clamp(90f / Math.Max(1, _thuds.Count + _slams.Count * 4 + _falls.Count * 5), 0.35f, 1f);

        int kept = 0;
        for (int k = 0; k < _falls.Count; k++)
        {
            var f = _falls[k];
            float after = f.Ended < 0 ? -1f : (float)(now - f.Ended);
            float haze = HazeLife * (1f + f.Great);
            if (after >= (f.Style == CollapseStyle.Burnt ? SmoulderLife : f.Fires != null ? Math.Max(haze, GutterLife) : haze))
            {
                _fallById.Remove(f.Id);
                continue;
            }
            _falls[kept++] = f;
            if (!Seen(f)) continue;
            _fade = 1f;
            _detail = busy * (_eye.DistanceSquaredTo(f.Mid) > 60f * 60f ? 0.5f : 1f);
            DrawFall(f, (float)(now - f.Born) / Tps, after < 0 ? -1f : after / Tps);
        }
        _falls.RemoveRange(kept, _falls.Count - kept);

        kept = 0;
        for (int k = 0; k < _tips.Count; k++)
        {
            var t = _tips[k];
            if (t.Ended >= 0 && now - t.Ended >= TipTail) continue;
            _tips[kept++] = t;
            if (!_fog.Sees(t.X, t.Z)) continue;
            _fade = 1f;
            _detail = busy * (_eye.DistanceSquaredTo(t.A) > 60f * 60f ? 0.5f : 1f);
            DrawTip(in t, now);
        }
        _tips.RemoveRange(kept, _tips.Count - kept);

        kept = 0;
        for (int k = 0; k < _slams.Count; k++)
        {
            var s = _slams[k];
            float age = (float)(now - s.Born);
            if (age >= SlamLife || age < -1f) continue;
            _slams[kept++] = s;
            _fade = Math.Clamp((SlamLife - age) / 8f, 0f, 1f);
            _detail = busy * (_eye.DistanceSquaredTo(s.At) > 60f * 60f ? 0.5f : 1f);
            DrawSlam(in s, Math.Max(0f, age) / Tps);
        }
        _slams.RemoveRange(kept, _slams.Count - kept);

        kept = 0;
        for (int k = 0; k < _thuds.Count; k++)
        {
            var th = _thuds[k];
            float age = (float)(now - th.Born);
            if (age >= ThudLife || age < -1f) continue;
            _thuds[kept++] = th;
            _fade = Math.Clamp((ThudLife - age) / 8f, 0f, 1f);
            _detail = busy * (_eye.DistanceSquaredTo(th.At) > 50f * 50f ? 0.5f : 1f);
            DrawThud(in th, Math.Max(0f, age) / Tps);
        }
        _thuds.RemoveRange(kept, _thuds.Count - kept);

        kept = 0;
        for (int k = 0; k < _cinders.Count; k++)
        {
            var c = _cinders[k];
            float age = (float)(now - c.Born);
            if (age >= 22f || age < -1f) continue;
            _cinders[kept++] = c;
            _fade = 1f;
            _detail = busy;
            DrawCinder(in c, Math.Max(0f, age) / Tps);
        }
        _cinders.RemoveRange(kept, _cinders.Count - kept);

        _fade = _detail = 1f;
        DrawBlazes();
    }

    // ---- what dust and debris are made of ----

    /// <summary>
    /// Puffs of a cloud of dust raised at <paramref name="p"/> <paramref name="t"/> seconds ago. Each sets off some
    /// time within <paramref name="over"/> seconds from somewhere within <paramref name="spread"/> metres, rolls
    /// out <paramref name="reach"/> metres along the ground (the way <paramref name="way"/>, fanning out, if that
    /// is given; else all round), fast and then slowing, rises <paramref name="rise"/> metres a second, drifts with
    /// the wind, swells from <paramref name="r0"/> to <paramref name="r1"/> metres and thins away over
    /// <paramref name="life"/> seconds: the lightest of it on top. <paramref name="thick"/> dust is drawn in billows
    /// that keep their body until they are nearly gone (see <see cref="Billow"/>).
    /// </summary>
    private void Cloud(Vector3 p, float t, uint seed, int n, float spread, float reach, float rise, float r0, float r1, float life,
        float alpha, Color shade, Color light, float over = 0f, Vector3 way = default, float fan = 0.6f, bool thick = false)
    {
        bool aimed = way.LengthSquared() > 1e-6f;
        for (int k = 0; k < n; k++)
        {
            float q0 = Rand(seed, k * 7 + 201), q1 = Rand(seed, k * 7 + 202), q2 = Rand(seed, k * 7 + 203),
                q3 = Rand(seed, k * 7 + 204), q4 = Rand(seed, k * 7 + 205);
            float own = t - over * q4;
            float lasts = life * (0.62f + 0.38f * q3);
            if (own <= 0f || own >= lasts) continue;
            float u = own / lasts;
            float turn = (k + q0) * MathF.Tau / n;
            var d = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var from = p + d * (spread * Mathf.Sqrt(q1));
            if (aimed) d = (way + d * fan).Normalized();
            float go = 1f - Mathf.Exp(-3.6f * own);
            float rad = Mathf.Lerp(r0, r1, Mathf.Sqrt(u)) * (0.72f + 0.56f * q2);
            var at = from + d * (reach * (0.3f + 0.7f * q2) * go) + _wind * (0.55f * own * u);
            // It sits on the ground, not half in it, and what rises fastest is on top.
            at.Y += 0.6f * rad + rise * (0.35f + 0.65f * q3) * own * (1f - 0.3f * u);
            if (thick)
            {
                Billow(at, rad, Lit(shade.Lerp(light, 0.15f + 0.7f * q3), alpha * Math.Min(1f, own / 0.1f) * (1f - u * u)), q0 * 8f);
                continue;
            }
            float a = alpha * Math.Min(1f, own / 0.1f) * (1f - u) * Mathf.Sqrt(1f - u);
            Puff(at, rad, Lit(shade.Lerp(light, 0.2f + 0.8f * q3), a), q0 * 8f, 1.05f);
        }
    }

    /// <summary>
    /// Bits of <paramref name="kind"/> thrown from <paramref name="p"/> <paramref name="t"/> seconds ago, up and out all
    /// round (or the way <paramref name="way"/>): they tumble, come down on <paramref name="ground"/>, hop once and
    /// lie where they stop, until they are gone after <paramref name="life"/> seconds. Timber flies as splinters and
    /// the odd board, straw flutters down, tile as flat shards, the rest as lumps.
    /// </summary>
    private void Scatter(Vector3 p, float ground, float t, uint seed, int n, float speed, float size, Color a, Color b, Debris kind,
        Vector3 way = default, float life = 3.4f)
    {
        if (t >= life) return;
        float thin = kind switch { Debris.Timber => 0.34f, Debris.Thatch => 0.2f, Debris.Tile => 0.5f, Debris.Char => 0.45f, _ => 1f };
        float g = kind == Debris.Thatch ? Gravity * 0.38f : Gravity;
        float pace = kind == Debris.Thatch ? 0.6f : 1f;
        bool aimed = way.LengthSquared() > 1e-6f;
        float h = Math.Max(0.02f, p.Y - ground);
        float left = Math.Clamp((life - t) / 0.45f, 0f, 1f);
        for (int k = 0; k < n; k++)
        {
            float q0 = Rand(seed, k * 6 + 301), q1 = Rand(seed, k * 6 + 302), q2 = Rand(seed, k * 6 + 303),
                q3 = Rand(seed, k * 6 + 304), q4 = Rand(seed, k * 6 + 305);
            float turn = (k + q1) * MathF.Tau / n;
            var d = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            var v = aimed ? way * (speed * (0.35f + 0.85f * q0)) + d * (speed * 0.4f * q4) : d * (speed * (0.2f + 0.8f * q0));
            v *= pace;
            v.Y = speed * pace * (0.3f + 0.9f * q2);
            // Most are small; one in a few is a real lump or a length of board.
            float sz = size * (0.5f + 1.5f * q3 * q3 * q3);
            float rest = ground + sz * 0.45f * thin;
            float land = (v.Y + Mathf.Sqrt(v.Y * v.Y + 2f * g * h)) / g;
            var c = Lit((q4 > 0.5f ? a : b) * (0.84f + 0.3f * q1), 1f);
            float whirl = 6f + 9f * q1;
            if (t < land)
            {
                var q = p + v * t;
                q.Y -= 0.5f * g * t * t;
                // Straw rocks from side to side as it comes down.
                if (kind == Debris.Thatch) q += new Vector3(Mathf.Sin(t * 7f + q0 * 9f), 0, Mathf.Cos(t * 6f + q1 * 9f)) * (0.07f * t);
                Tumble(q, sz, c, t * whirl, seed + (uint)k, thin);
                continue;
            }
            // One hop, a quarter as high, and then it lies.
            float t2 = t - land, up = 0.26f * (g * land - v.Y), hop = 2f * up / g;
            var flat = new Vector3(v.X, 0, v.Z) * 0.4f;
            var at = p + new Vector3(v.X, 0, v.Z) * land;
            at.Y = rest;
            if (t2 < hop)
            {
                at += flat * t2;
                at.Y += up * t2 - 0.5f * g * t2 * t2;
                Tumble(at, sz, c, land * whirl + t2 * whirl * 0.5f, seed + (uint)k, thin);
            }
            else Tumble(at + flat * hop, sz * left, c, (land + hop * 0.5f) * whirl, seed + (uint)k, thin);
        }
    }

    // ---- a piece landing ----

    private void DrawThud(in Thud th, float t)
    {
        var (shade, light) = DustOf(th.Kind);
        var g = new Vector3(th.At.X, th.Ground, th.At.Z);
        float s = th.Size, hard = th.Hard;
        if (th.Splash)
        {
            // In the water: a ring running out over it, spray thrown up that falls back, and mist.
            if (t < 0.9f) Ring(g, s * (0.5f + 2.6f * Ease(t / 0.9f)), With(Foam, 0.55f * (1f - t / 0.9f)), 0.16f, 0.5f, 0.5f);
            Cloud(g, t, th.Seed, N(Math.Clamp(2 + th.Blocks / 4, 2, 6)), s * 0.4f, s * 1.2f, 1.1f, s * 0.4f, s * 1.1f, 1.3f, 0.5f,
                Foam.Darkened(0.12f), Foam);
            Scatter(g + Vector3.Up * 0.1f, th.Ground, t, th.Seed + 5, N(Math.Clamp(th.Blocks + 3, 4, 16)), 3.2f + hard, 0.07f, Foam, Foam.Darkened(0.1f),
                Debris.Stone, default, 1.0f);
            return;
        }
        // The thump: a low ring racing out along the ground from under anything of some weight.
        if (th.Blocks >= 6 && t < 0.5f)
            DustRing(g, s * (0.7f + 2.3f * Ease(t / 0.5f)), Lit(light, 0.36f * Math.Min(1.2f, hard) * (1f - t / 0.5f)), 0.4f);
        int n = N(Math.Clamp(2 + th.Blocks / 4, 2, 8));
        Cloud(g, t, th.Seed, n, s * 0.5f, s * (1.0f + 0.9f * hard), 0.3f + 0.3f * hard, s * 0.55f, s * 1.45f + 0.25f, 2.5f + 0.4f * hard,
            0.5f * Math.Min(1f, 0.35f + 0.65f * hard), shade, light);
        // One that broke threw its dust out wider, with the pieces it broke into.
        if (th.Broke)
            Cloud(g, t, th.Seed ^ 0x51edu, N(Math.Clamp(th.Blocks / 3, 3, 8)), s * 0.3f, s * 3.1f, 0.7f, s * 0.5f, s * 1.9f, 2.0f, 0.4f, shade, light);
        int chips = N(Math.Clamp((int)(th.Blocks * (th.Broke ? 1.5f : 0.9f)) + 2, 3, 24));
        float chip = th.Kind switch { Debris.Timber => 0.2f, Debris.Thatch => 0.22f, Debris.Tile => 0.11f, _ => 0.1f };
        Scatter(th.At, th.Ground, t, th.Seed, chips, (1.5f + 1.7f * hard) * (th.Broke ? 1.35f : 1f), chip, th.A, th.B, th.Kind);
    }

    // ---- something going over, and where it lands ----

    private void DrawTip(in Tip tip, double now)
    {
        var (shade, light) = DustOf(tip.Kind);
        float t = (float)(now - tip.Born) / Tps, length = tip.Ticks / Tps;
        float width = tip.A.DistanceTo(tip.B);
        var along = width > 1e-4f ? (tip.B - tip.A) / width : Vector3.Right;
        // Its shadow on the ground it is coming down on, darker and harder the further over it is.
        if (tip.Heavy && tip.Ended < 0)
        {
            float f = Mathf.SmoothStep(0.05f, 0.9f, tip.Turn);
            var c = new Color(0.03f, 0.03f, 0.05f, 0.34f * f);
            float lift = GroundAt(tip.Land.X, tip.Land.Z, Mathf.RoundToInt(tip.Land.Y / ChunkMesher.BlockSize)) + 0.02f;
            _puffs.Add(Vector3.Right * (2.5f * tip.LandX), Vector3.Back * (2.5f * tip.LandZ), Vector3.Up,
                new Vector3(tip.Land.X, lift, tip.Land.Z), c, Disc, 0f, Mathf.Lerp(0.45f, 0.9f, f), 0f);
        }
        // Dust breaking from the line it turns about: little at first, more as it goes faster.
        int n = N(Math.Clamp((int)(width * 5f) + 3, 4, tip.Heavy ? 16 : 9));
        float until = tip.Ended >= 0 ? (float)(tip.Ended - tip.Born) / Tps : length;
        for (int k = 0; k < n; k++)
        {
            float q0 = Rand(tip.Seed, k * 5 + 501), q1 = Rand(tip.Seed, k * 5 + 502), q2 = Rand(tip.Seed, k * 5 + 503), q3 = Rand(tip.Seed, k * 5 + 504);
            float born = length * Mathf.Sqrt((k + q0) / n);
            if (born > until) continue;
            float own = t - born, lasts = 0.9f + 0.6f * q3;
            if (own <= 0f || own >= lasts) continue;
            float u = own / lasts;
            var at = tip.A + along * (width * q1) + tip.Way * ((q2 - 0.35f) * 0.5f * own) + _wind * (0.3f * own * u);
            float rad = (0.16f + 0.5f * Mathf.Sqrt(u)) * (0.7f + 0.6f * q2) * (tip.Heavy ? 1.25f : 1f);
            at.Y += 0.1f - 0.35f * own;
            Puff(at, rad, Lit(shade.Lerp(light, 0.3f + 0.7f * q3), 0.42f * Math.Min(1f, own / 0.08f) * (1f - u)), q0 * 8f, 1.1f);
        }
        // And bits of it, breaking off as the first of it tears.
        var mid = (tip.A + tip.B) * 0.5f;
        float ground = Math.Min(mid.Y, tip.Land.Y) + 0.02f;
        Scatter(mid + Vector3.Up * 0.15f, ground, t - length * 0.25f, tip.Seed + 77, N(tip.Heavy ? 12 : 5), 2.2f, tip.Kind == Debris.Timber ? 0.16f : 0.09f,
            tip.ChipA, tip.ChipB, tip.Kind, tip.Way, 2.6f);
    }

    private void DrawSlam(in Slam s, float t)
    {
        var (shade, light) = DustOf(s.Kind);
        var g = new Vector3(s.At.X, s.Ground, s.At.Z);
        var side = new Vector3(-s.Way.Z, 0, s.Way.X);
        float big = s.Heavy ? 1f : 0.55f;
        // Dust bursting out sideways from under its whole length, the far end a moment after the near one, and
        // straight on from under its head.
        int steps = Math.Clamp((int)(s.Half * 2f / 0.6f), 1, 9);
        for (int j = 0; j < steps; j++)
        {
            float f = steps == 1 ? 0f : (j + 0.5f) / steps * 2f - 1f;
            var p = g + s.Way * (s.Half * f);
            float own = t - 0.035f * j;
            for (int way = -1; way <= 1; way += 2)
                Cloud(p + side * (way * s.Wide * 0.6f), own, s.Seed + (uint)(j * 13 + way + 2), N(s.Heavy ? 3 : 2), s.Wide * 0.4f,
                    (1.6f + 1.9f * big) + s.Wide, 0.5f * big, 0.3f + 0.25f * big, 0.75f + 1.0f * big, 2.2f + 0.8f * big, 0.5f, shade, light, 0.08f, side * way, 0.45f);
        }
        Cloud(g + s.Way * s.Half, t - 0.035f * steps, s.Seed + 991, N(s.Heavy ? 6 : 3), s.Wide * 0.6f, 2.2f + 2.6f * big, 0.6f * big,
            0.35f + 0.3f * big, 0.9f + 1.2f * big, 2.4f + 0.8f * big, 0.5f, shade, light, 0.1f, s.Way, 0.7f);
        if (s.Heavy)
        {
            // The weight of a tower: the ground rings with it, and a tall cloud stands where it lies.
            float reach = s.Half + s.Wide;
            if (t < 0.7f) DustRing(g, reach * (0.8f + 2.6f * Ease(t / 0.7f)), Lit(light, 0.42f * (1f - t / 0.7f)), 0.3f);
            Cloud(g, t - 0.15f, s.Seed + 31, N(Math.Clamp((int)(s.Half * 4f), 5, 12)), s.Half * 0.9f, reach * 0.6f, 1.1f, reach * 0.4f, reach * 0.95f + 0.6f,
                4.2f, 0.4f, shade, light, 0.5f);
            if (s.Great > 0f)
            {
                // A great tower: a second, wider ring, a wall of dust thrown out along its whole length to both
                // sides and on past its head, and the cloud over it thick and high.
                float gr = s.Great;
                if (t > 0.1f && t < 1.1f) DustRing(g, reach * (1.1f + 3.6f * Ease((t - 0.1f))), Lit(light, 0.32f * gr * (1.1f - t)), 0.22f);
                for (int way = -1; way <= 1; way += 2)
                    Cloud(g + side * (way * s.Wide), t, s.Seed + (uint)(way + 71), Many((int)(10 + 8 * gr)), s.Half, 3.4f + 2.6f * gr, 0.5f, 0.5f, 1.6f + 0.9f * gr,
                        3.6f + gr, 0.74f, shade, light, 0.25f, side * way, 0.5f, true);
                Cloud(g + s.Way * s.Half, t - 0.05f, s.Seed + 73, Many((int)(7 + 6 * gr)), s.Wide, 3.8f + 3f * gr, 0.6f, 0.5f, 1.7f + 1.0f * gr, 3.6f + gr, 0.74f,
                    shade, light, 0.2f, s.Way, 0.6f, true);
                Cloud(g + Vector3.Up * 0.4f, t - 0.3f, s.Seed + 79, Many((int)(9 + 7 * gr)), reach * 0.8f, reach * 0.4f, 1.5f + 0.8f * gr, 0.8f, 2.2f + 1.2f * gr,
                    5.5f + 1.5f * gr, 0.6f, shade, light, 0.8f, default, 0.6f, true);
            }
        }
        float chip = s.Kind switch { Debris.Timber => 0.22f, Debris.Thatch => 0.22f, Debris.Tile => 0.12f, _ => 0.12f };
        Scatter(s.At + Vector3.Up * 0.2f, s.Ground, t, s.Seed, N(Math.Clamp(s.Blocks / 2 + 4, 6, s.Heavy ? 40 : 16)), s.Heavy ? 5.2f : 3f, chip * (s.Heavy ? 1.3f : 1f),
            s.A, s.B, s.Kind, s.Way * 0.6f);
    }

    // ---- a building coming down ----

    /// <summary>A point on the edge of a fall's footprint, <paramref name="q"/> of the way round it, and the way out from there.</summary>
    private static (Vector3 P, Vector3 Out) Edge(Fall f, float q)
    {
        float w = f.X1 - f.X0, d = f.Z1 - f.Z0, round = 2f * (w + d), at = q * round;
        if (at < w) return (new Vector3(f.X0 + at, 0, f.Z0), Vector3.Forward);
        at -= w;
        if (at < d) return (new Vector3(f.X1, 0, f.Z0 + at), Vector3.Right);
        at -= d;
        if (at < w) return (new Vector3(f.X1 - at, 0, f.Z1), Vector3.Back);
        return (new Vector3(f.X0, 0, f.Z1 - (at - w)), Vector3.Left);
    }

    /// <summary>
    /// A building that fell <paramref name="t"/> seconds ago, the last of it down <paramref name="done"/> seconds ago
    /// (negative while it is still coming down).
    /// </summary>
    private void DrawFall(Fall f, float t, float done)
    {
        var (shade, light) = DustOf(f.Kind);
        var mid = f.Mid;
        float hx = (f.X1 - f.X0) * 0.5f, hz = (f.Z1 - f.Z0) * 0.5f, r = Math.Max(hx, hz), high = f.Top - f.Base;
        var ground = new Vector3(mid.X, GroundAt(mid.X, mid.Z, f.Level), mid.Z);

        // It shudders: dust jolted out from under its eaves and out of its walls all round, sifting down them
        // (not one that goes over whole: that tears at its foot, see DrawTip).
        if (t < 1.5f && f.Style != CollapseStyle.Toppled)
        {
            float eaves = f.Eaves - f.Base;
            int n = N(Math.Clamp((int)((hx + hz) * 6f), 8, 28));
            for (int k = 0; k < n; k++)
            {
                float q0 = Rand(f.Seed, k * 4 + 601), q1 = Rand(f.Seed, k * 4 + 602), q2 = Rand(f.Seed, k * 4 + 603), q3 = Rand(f.Seed, k * 4 + 604);
                float own = t - 0.22f * q2, lasts = 0.8f + 0.6f * q3;
                if (own <= 0f || own >= lasts) continue;
                float u = own / lasts;
                var (p, away) = Edge(f, (k + q0) / n);
                p.Y = f.Base + eaves * (0.45f + 0.55f * q1) - 0.8f * own * (0.4f + 0.6f * q3);
                // Clear of the wall, or the wall cuts each puff in half and it reads as a pane of glass on it.
                float rad = (0.15f + 0.5f * Mathf.Sqrt(u)) * (0.7f + 0.6f * q3);
                p += away * (rad * 0.8f + 0.7f * (1f - Mathf.Exp(-4f * own)) * (0.5f + 0.5f * q2)) + _wind * (0.25f * own * u);
                Puff(p, rad, Lit(shade.Lerp(light, 0.4f + 0.6f * q1), 0.4f * Math.Min(1f, own / 0.05f) * (1f - u)), q0 * 8f, 1.3f);
            }
            // And the first bits of it shaken loose.
            Scatter(new Vector3(mid.X, f.Eaves, mid.Z), ground.Y, t, f.Seed ^ 0x5dU, N(Math.Clamp((int)((hx + hz) * 2.5f), 4, 12)), 2.6f + r * 0.5f,
                f.Kind == Debris.Timber ? 0.16f : 0.09f, f.A, f.B, f.Kind, default, 2.4f);
        }

        switch (f.Style)
        {
            case CollapseStyle.Blown:
                // Thrown the way the blast went, with what it tore off.
                if (t < 0.6f) DustRing(ground, r * (0.9f + 3.2f * Ease(t / 0.6f)), Lit(light, 0.36f * (1f - t / 0.6f)), 0.3f);
                // (A great building's in more puffs, no bigger: one puff the size of a fortress is a bank of fog.)
                Cloud(mid + Vector3.Up * (high * 0.35f), t, f.Seed ^ 0xb1u, N(13 + (int)(16 * f.Great)), r * 0.6f, r * 2.6f + 2.2f, 1.2f, Math.Min(r * 0.42f, 1f),
                    Math.Min(r * 1.25f + 0.5f, 2.6f), 2.8f, 0.5f, shade, light, 0.15f, f.Push, 0.7f);
                Scatter(mid + Vector3.Up * (high * 0.45f), ground.Y, t, f.Seed ^ 0xb2u, N(28), 6.2f, f.Kind == Debris.Timber ? 0.24f : 0.13f, f.A, f.B, f.Kind,
                    f.Push, 3.8f);
                break;
            case CollapseStyle.Flattened:
                // Pressed out all round from under the weight.
                if (t < 0.55f) DustRing(ground, r * (0.8f + 2.8f * Ease(t / 0.55f)), Lit(light, 0.45f * (1f - t / 0.55f)), 0.34f);
                if (t > 0.12f && t < 0.8f) DustRing(ground, r * (0.6f + 2.2f * Ease((t - 0.12f) / 0.68f)), Lit(shade, 0.3f * (1f - (t - 0.12f) / 0.68f)), 0.5f);
                Cloud(ground, t, f.Seed ^ 0xf1u, N(16 + (int)(16 * f.Great)), r * 0.9f, r * 2.3f + 1f, 0.3f, Math.Min(r * 0.35f, 0.9f), Math.Min(r * 1.05f + 0.4f, 2.6f), 2.6f, 0.5f,
                    shade, light, 0.1f);
                Scatter(mid + Vector3.Up * (high * 0.2f), ground.Y, t, f.Seed ^ 0xf2u, N(22), 4.6f, f.Kind == Debris.Timber ? 0.22f : 0.12f, f.A, f.B, f.Kind);
                break;
            case CollapseStyle.Slumped:
            {
                // Earth pouring down its sides for as long as it slumps.
                float lasts = f.Wreck != null ? Math.Max(0.6f, (float)(f.Wreck.Ends - f.Born) / Tps) : Math.Max(0.6f, (float)(f.Ended - f.Born) / Tps);
                Cloud(ground, t, f.Seed ^ 0x51u, N(14), r * 0.95f, r * 1.1f + 0.5f, 0.35f, r * 0.35f, r * 0.95f + 0.3f, 2.8f, 0.42f, shade, light, lasts);
                break;
            }
            case CollapseStyle.Burnt:
                DrawBurning(f, t, done, mid, r, high);
                break;
        }

        // A great building: billows of dust roll out from under it all round, more and more of them for as long as it
        // is coming down, and when the last of it is down the pall of it stands high over the heap and drifts off.
        if (f.Great > 0f && f.Style != CollapseStyle.Burnt)
        {
            float g = f.Great;
            float lasts = f.Wreck != null ? Math.Max(1f, (float)(f.Wreck.Ends - f.Born) / Tps) : Math.Max(1f, (float)(f.Ended - f.Born) / Tps);
            // (One blown apart throws its dust the way the blast went, above: none wells out from under it all round.)
            if (f.Style != CollapseStyle.Blown) Billows(f, ground.Y, t - 0.5f, lasts, high, shade, light);
            // The haze of it, wide and thin, out past the billows.
            Cloud(ground, t - 0.4f, f.Seed ^ 0x6a1u, N((int)(10 + 12 * g)), r * 0.9f, r * (1.2f + 1.3f * g) + 1.5f, 0.3f + 0.3f * g, r * 0.3f,
                r * (0.7f + 0.5f * g) + 0.4f, 4.2f + 1.4f * g, 0.3f, shade, light, lasts);
            if (done >= 0f)
            {
                Cloud(ground + Vector3.Up * (high * 0.08f), done, f.Seed ^ 0x6a2u, Many((int)(12 + 16 * g)), r * 0.8f, r * 0.5f, 0.8f + 1.0f * g, r * 0.35f,
                    r * (0.6f + 0.35f * g) + 0.5f, HazeLife * (1f + g) / Tps, 0.5f, shade, light, 1.6f);
                if (done < 0.9f) DustRing(ground, r * (1.2f + 2.4f * Ease(done / 0.9f)), Lit(light, 0.3f * g * (1f - done / 0.9f)), 0.25f);
            }
        }

        // The last of it is down: the dust of it hangs over the heap, lifts and drifts off.
        if (done >= 0f && f.Style != CollapseStyle.Burnt)
        {
            int n = N(Math.Clamp((int)(hx * hz * 1.4f) + 4, 5, 12));
            Cloud(ground, done, f.Seed ^ 0x77u, n, r * 0.85f, r * 0.55f, 0.55f, r * 0.5f, r * 1.1f + 0.3f, 4.6f, 0.3f, shade, light, 0.7f);
            if (done < 0.6f) DustRing(ground, r * (1f + 1.2f * Ease(done / 0.6f)), Lit(light, 0.26f * (1f - done / 0.6f)), 0.45f);
        }
    }

    /// <summary>
    /// How many of <paramref name="n"/> puffs the dust of a great fall or a great tower's landing is drawn with: it
    /// is what there is to see of it, so it is thinned less than the small stuff when much comes down at once.
    /// </summary>
    private int Many(int n) => Math.Max(1, (int)(n * Math.Max(_detail, 0.8f) + 0.5f));

    /// <summary>
    /// The billows of a great building coming down: thick dust bursting out from under its walls all round, one
    /// billow after another for the <paramref name="lasts"/> seconds it takes to come down. Three in four roll out
    /// along the ground from the foot of a wall, fast and then slowing, swell, lift a little and thin away: they
    /// keep low, so what is going over above them is seen over them. The fourth wells up through what is coming
    /// down from somewhere inside the walls, as far as half the building's <paramref name="high"/> metres: the
    /// cloud that stands over the heap. More of them come early than late: the first of it going is what raises most.
    /// </summary>
    private void Billows(Fall f, float ground, float t, float lasts, float high, Color shade, Color light)
    {
        if (t <= 0f) return;
        float g = f.Great;
        int n = Many((int)(64 + 76 * g));
        float life = 3.2f + 1.3f * g;
        if (t >= lasts + life) return;
        float hx = (f.X1 - f.X0) * 0.5f, hz = (f.Z1 - f.Z0) * 0.5f;
        for (int k = 0; k < n; k++)
        {
            float q0 = Rand(f.Seed, k * 5 + 701), q1 = Rand(f.Seed, k * 5 + 702), q2 = Rand(f.Seed, k * 5 + 703), q3 = Rand(f.Seed, k * 5 + 704);
            float share = (k + q0) / n;
            float own = t - lasts * share * Mathf.Sqrt(share), mine = life * (0.7f + 0.3f * q3);
            if (own <= 0f || own >= mine) continue;
            float u = own / mine;
            float rad = Mathf.Lerp(0.6f, 1.5f + 1.0f * g, Mathf.Sqrt(u)) * (0.75f + 0.5f * q2);
            bool within = k % 4 == 3;
            Vector3 at;
            float lift;
            if (within)
            {
                at = f.Mid + new Vector3((q1 * 2f - 1f) * hx * 0.75f, 0, (q3 * 2f - 1f) * hz * 0.75f);
                lift = Math.Min((0.7f + 0.9f * q2) * own, high * 0.5f);
            }
            else
            {
                var (p, away) = Edge(f, q1);
                at = p + away * ((1.3f + 2.4f * g) * (0.35f + 0.65f * q3) * (1f - Mathf.Exp(-2.4f * own)) - 0.3f);
                lift = (0.25f + 0.6f * q2) * own;
            }
            at += _wind * (0.5f * own * u);
            at.Y = ground + 0.6f * rad + lift;
            float a = (within ? 0.62f : 0.8f) * Math.Min(1f, own / 0.14f) * (1f - u * u);
            // Pale, the dust of stone and mortar, so it shows against the walls it comes from; the shader shades each billow.
            Billow(at, rad, Lit(shade.Lerp(light, 0.35f + 0.6f * q2), a), q0 * 8f);
        }
    }

    /// <summary>A building burning down: the glow of it, the sparks going up, and when it is down the embers in its heap.</summary>
    private void DrawBurning(Fall f, float t, float done, Vector3 mid, float r, float high)
    {
        float flick = 0.82f + 0.12f * Mathf.Sin(_time * 12f + f.Seed % 7) + 0.06f * Mathf.Sin(_time * 21f);
        if (done < 0f)
        {
            // How much of it is left to burn.
            float left = f.Wreck is { } w && w.Ends > f.Born ? Math.Clamp((float)(w.Ends - (f.Born + t * Tps)) / (float)(w.Ends - f.Born), 0f, 1f) : 0.5f;
            float top = f.Base + high * (0.25f + 0.6f * left);
            var heart = new Vector3(mid.X, top, mid.Z);
            Glow(heart, r * (1.4f + 0.4f * left) * flick, With(Ember, 0.2f + 0.22f * _airNight), 0.15f, 1.5f, 0.3f);
            Lamp(heart + Vector3.Up * 0.5f, Ember, (2.2f + 3.5f * _airNight) * flick, r * 7f);
            // Sparks streaming up off it.
            int n = N(Math.Clamp((int)(r * r * 3f) + 12, 14, 30));
            for (int k = 0; k < n; k++)
            {
                float q0 = Rand(f.Seed, k * 4 + 701), q1 = Rand(f.Seed, k * 4 + 702), q2 = Rand(f.Seed, k * 4 + 703), q3 = Rand(f.Seed, k * 4 + 704);
                float ph = (_time * (0.4f + 0.3f * q3) + q0) % 1f;
                var p = new Vector3(Mathf.Lerp(f.X0, f.X1, q1), top - high * 0.2f * q3, Mathf.Lerp(f.Z0, f.Z1, q2))
                    + Vector3.Up * (ph * (3.2f + 3.4f * q3)) + _wind * (3f * ph * ph)
                    + new Vector3(Mathf.Sin(ph * 9f + q0 * 20f), 0, Mathf.Cos(ph * 8f + q1 * 20f)) * (0.3f * ph);
                Glow(p, 0.055f + 0.045f * q2, With(ph < 0.5f ? Hot.Lerp(Ember, ph * 2f) : Ember, (1f - ph) * 0.95f), 0.9f, 1.6f);
            }
            return;
        }
        // Down: the heap glows through its ash, dimmer and dimmer, and the odd spark still goes up from it.
        float gone = done / (SmoulderLife / Tps);
        if (gone >= 1f) return;
        var bed = new Vector3(mid.X, GroundAt(mid.X, mid.Z, f.Level) + 0.3f, mid.Z);
        Pool(bed, r * 1.25f, With(Ember, (0.5f + 0.25f * _airNight) * (1f - gone) * (1f - gone) * flick), 0.2f, 1.5f, 0.45f);
        Lamp(bed + Vector3.Up * 0.6f, Ember, (1.2f + 2.4f * _airNight) * (1f - gone) * flick, r * 5f);
        int sparks = N(7);
        for (int k = 0; k < sparks; k++)
        {
            float q0 = Rand(f.Seed, k * 4 + 751), q1 = Rand(f.Seed, k * 4 + 752), q2 = Rand(f.Seed, k * 4 + 753), q3 = Rand(f.Seed, k * 4 + 754);
            if (q3 < gone) continue;
            float ph = (_time * (0.3f + 0.25f * q3) + q0) % 1f;
            var p = new Vector3(Mathf.Lerp(f.X0, f.X1, q1), bed.Y, Mathf.Lerp(f.Z0, f.Z1, q2)) + Vector3.Up * (ph * (1.5f + 1.5f * q3)) + _wind * (1.6f * ph * ph);
            Glow(p, 0.04f + 0.03f * q2, With(Ember, (1f - ph) * (1f - gone)), 0.9f, 1.6f);
        }
        // The ash of it settling.
        if (done < 4f) Cloud(bed, done, f.Seed ^ 0x99u, N(7), r * 0.8f, r * 0.5f, 0.7f, r * 0.45f, r * 1.0f + 0.3f, 3.8f, 0.34f, SmokeBlack, SmokeGrey, 0.6f);
    }

    /// <summary>A timber burning through: a spit of sparks, a flash, and a curl of black smoke.</summary>
    private void DrawCinder(in Cinder c, float t)
    {
        if (!_fog.Sees(c.X, c.Z)) return;
        if (t < 0.18f) Glow(c.At, 0.55f * (1f - t / 0.18f) + 0.15f, With(Hot, 0.8f * (1f - t / 0.18f)), 0.8f, 1.8f, 0.3f);
        Shards(c.At, t, c.Seed, N(5), 2.6f, 0.03f, With(Ember, 1f), 0.55f, 3f);
        if (t < 1.0f)
        {
            float u = t / 1.0f;
            Puff(c.At + Vector3.Up * (0.2f + 1.1f * t) + _wind * (0.5f * t * u), 0.22f + 0.45f * Mathf.Sqrt(u), Lit(SmokeBlack, 0.5f * Math.Min(1f, t / 0.08f) * (1f - u)), c.Seed % 8, 1.1f);
        }
    }

    // ---- fire and smoke ----

    /// <summary>The glow, the sparks and the smoke of every fire on a building (the flames are the ambience's).</summary>
    private void DrawBlazes()
    {
        _firesDrawn = _smokesDrawn = 0;
        for (int k = 0; k < _blazes.Count; k++)
        {
            var z = _blazes[k];
            float d2 = _eye.DistanceSquaredTo(z.At);
            if (d2 > 170f * 170f) continue;
            bool far = d2 > 70f * 70f;
            if (z.Size > 0f && _firesDrawn < MaxFlames)
            {
                _firesDrawn++;
                float flick = 0.8f + 0.14f * Mathf.Sin(_time * 13f + z.Seed * 40f) + 0.06f * Mathf.Sin(_time * 7.3f + z.Seed * 9f);
                var heart = z.At + Vector3.Up * (0.4f * z.Size);
                Glow(heart, 0.95f * z.Size * flick, With(Ember, 0.2f + 0.25f * _airNight), 0.15f, 1.7f, 0.25f);
                if (!far)
                    for (int j = 0; j < 3; j++)
                    {
                        float q = (z.Seed * 7.13f + j * 0.371f) % 1f;
                        float ph = (_time * (0.55f + 0.3f * q) + q + j * 0.33f) % 1f;
                        var p = z.At + Vector3.Up * (z.Size * (0.5f + 2.4f * ph)) + _wind * (1.5f * ph * ph)
                            + new Vector3(Mathf.Sin(ph * 8f + q * 30f), 0, Mathf.Cos(ph * 7f + q * 17f)) * (0.14f * ph);
                        Glow(p, 0.04f + 0.03f * q, With(Ember, (1f - ph) * 0.9f), 0.9f, 1.6f);
                    }
            }
            if (z.Smoke > 0f && _smokesDrawn < MaxSmokes)
            {
                _smokesDrawn++;
                Smoke(z.At + Vector3.Up * (0.45f * z.Size), z.Smoke, z.Dark, z.Seed, far, z.Size > 0f || z.Spread > 0f, z.Spread, z.Fade);
            }
        }
    }

    /// <summary>
    /// Smoke rising from <paramref name="p"/> (from all over <paramref name="spread"/> metres round it): puffs one
    /// behind another that climb fast and then slower, swell, are carried off by the wind and thin away.
    /// <paramref name="amount"/> says how much of it there is (under 1 a wisp out of a breach, about 1 a roof alight,
    /// 2 and more the pall over a building burning down) and <paramref name="dark"/> how black it is: black where
    /// it leaves the fire, greyer the higher it gets; lit from under by its fire, if it has one.
    /// <paramref name="fade"/> under 1 is smoke thinning away as its fire dies, the column where it was.
    /// </summary>
    private void Smoke(Vector3 p, float amount, float dark, float seed, bool far, bool fire, float spread = 0f, float fade = 1f)
    {
        float much = Math.Min(amount, 3f);
        int puffs = Math.Clamp((int)(6f + 6f * much), 8, 24);
        if (far) puffs = puffs / 2 + 1;
        float life = 3.4f + 1.5f * much, tall = 3.2f + 3.6f * much, wide = 0.7f + 0.75f * much;
        float thick = Math.Min(0.92f, 0.46f + 0.3f * amount) * (far ? 1.25f : 1f) * fade;
        var low = SmokePale.Lerp(SmokeBlack, dark);
        var high = SmokePale.Lerp(SmokeGrey, dark * 0.85f);
        // Even still air carries smoke off a little, so that a column leans and is not a post.
        float blowing = _wind.Length();
        var blow = blowing < 0.7f ? _wind * (0.7f / Math.Max(0.05f, blowing)) : _wind;
        for (int k = 0; k < puffs; k++)
        {
            float ph = (_time / life + (k + seed * 5.7f) / puffs) % 1f;
            // Each puff its own size and shade, its own place to start from and its own way of rolling off the
            // middle of the column as it climbs.
            float own = Mathf.PosMod(Mathf.Sin(k * 12.9898f + seed * 78.233f) * 43758.547f, 1f);
            float turn = k * 2.399963f + seed * 40f;
            float up = tall * ph * (1.4f - 0.4f * ph) * (0.9f + 0.2f * own);
            var q = p + Vector3.Up * up + blow * (0.75f * life * ph * ph)
                + new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (spread * Mathf.Sqrt((k + 0.5f) / puffs) * (1f - 0.35f * ph))
                + new Vector3(Mathf.Sin(ph * 5f + k * 2.1f + seed * 30f), 0.25f * Mathf.Sin(ph * 7f + k), Mathf.Cos(ph * 4f + k * 1.3f + seed * 11f))
                * (wide * (0.12f + 0.5f * ph));
            float rad = Mathf.Lerp(0.24f, 1f, Mathf.Sqrt(ph)) * wide * (0.75f + 0.5f * own);
            float a = Mathf.SmoothStep(0f, 0.07f, ph) * Mathf.Pow(1f - ph, 1.2f) * thick;
            var c = Lit(low.Lerp(high, Mathf.Sqrt(ph)) * (0.85f + 0.3f * own), a);
            // Lit from under by the fire it rises from.
            if (fire && ph < 0.25f) c = c.Lerp(new Color(0.8f, 0.34f, 0.09f, c.A), (1f - ph / 0.25f) * 0.45f);
            Puff(q, rad, c, k * 0.37f + seed * 8f + 0.1f, 0.62f);
        }
    }
}
