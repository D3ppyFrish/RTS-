using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>
/// A block of a falling section, where it was when the section started to fall. (<see cref="HomeX"/>,
/// <see cref="HomeY"/>, <see cref="HomeZ"/>) is where it stood when it first came away, which it keeps through every
/// piece it is part of as they break up: for drawing a piece as what it was a piece of, nothing the rules read.
/// </summary>
public readonly record struct SectionBlock(int X, int Y, int Z, BlockType Block, int HomeX, int HomeY, int HomeZ)
{
    /// <summary>A block coming away now: it stood where it is.</summary>
    public SectionBlock(int x, int y, int z, BlockType block) : this(x, y, z, block, x, y, z) { }
}

/// <summary>
/// The building a falling piece came off, for drawing it as a piece of that building (nothing the rules read):
/// which it was, of what kind, in which look, whose, where it stood, whether it was finished and in use (not a
/// site, nor being taken down), and the <see cref="World.Wreck"/> it is left of (0 for a piece knocked off a
/// building that still stands).
/// </summary>
public sealed record PieceSource(int Building, BuildingDef Def, BuildingLook Look, int Owner, int X, int Y, int Z, bool Finished, int Wreck = 0);

/// <summary>
/// A piece of ground or of a building that is falling, or flying apart, as one rigid piece. Its blocks are
/// out of the world while it moves. Positions and speeds are in 64ths of a block (see
/// <see cref="PhysicsSystem.SubSteps"/>), measured from where the blocks were when it started.
/// </summary>
public sealed class FallingSection
{
    public int Id { get; }
    /// <summary>The blocks, where they were when it started, in ascending key order.</summary>
    public IReadOnlyList<SectionBlock> Blocks => _blocks;
    /// <summary>0 for a piece that broke off whole, one more for each time it broke apart in a hard landing.</summary>
    public int Generation { get; }
    /// <summary>
    /// The tick it started. One still in the future (see <see cref="PhysicsSystem.FallIn"/>: a roof falling in, chunk
    /// after chunk) hangs where it was until then: out of the world already, and not yet moving.
    /// </summary>
    public long Started { get; }
    /// <summary>
    /// True for a piece of a wall or gate: its rubble does not heap, each block sliding off any step down
    /// (see <see cref="PhysicsSystem.Release"/>), so a gap in a wall is not filled as high as the wall was.
    /// </summary>
    public bool Spreads { get; internal set; }
    /// <summary>
    /// Rocks thrown down from a cliff (see <see cref="HazardSystem.Dislodge"/>): a player's unit they kill is reported
    /// as lost to the ground (<see cref="GameEventKind.UnitLostToHazard"/>).
    /// </summary>
    public bool Rockfall { get; internal set; }
    /// <summary>
    /// A stretch of thick wall toppled by a blast (see <see cref="PhysicsSystem.Topple"/>): it crushes those it
    /// comes down on harder (<see cref="PhysicsSystem.ToppleCrush"/>).
    /// </summary>
    public bool Toppled { get; internal set; }
    /// <summary>
    /// For a piece of a building caving in (see <see cref="PhysicsSystem.Crumble"/>), the building's middle in
    /// half blocks (doubled coordinates); otherwise <see cref="int.MinValue"/>. Its rubble only slides off a heap
    /// toward there, so it stays on the building's ground.
    /// </summary>
    public int InX { get; internal set; } = int.MinValue;
    public int InZ { get; internal set; } = int.MinValue;
    /// <summary>
    /// For a piece of a building coming down on its own ground (see <see cref="PhysicsSystem.BringDown"/>): the
    /// columns it is held to, <see cref="PenX0"/>..<see cref="PenX1"/> by <see cref="PenZ0"/>..<see cref="PenZ1"/>.
    /// It never moves out of them and its rubble never slides out of them, so what stands round the building is
    /// not hurt. None while <see cref="Penned"/> is false.
    /// </summary>
    public int PenX0 { get; internal set; }
    public int PenZ0 { get; internal set; }
    public int PenX1 { get; internal set; } = -1;
    public int PenZ1 { get; internal set; } = -1;
    /// <summary>True if the piece is held to its building's ground (see <see cref="PenX0"/>), or to a fallen tower's lane (see <see cref="Lane"/>).</summary>
    public bool Penned => PenX1 >= PenX0;
    /// <summary>
    /// True for a piece of a tower that went over: the columns it is held to (see <see cref="PenX0"/>) are the lane
    /// the tower comes down in (see <see cref="TopplingSection.LaneX0"/>), not its building's ground. It never flies
    /// out of them, and is thrown on the way the tower fell more than to the sides, so whoever stepped out of the
    /// lane is out of its way; its rubble still slides off the heap out of them, as any rubble does, harming no one.
    /// </summary>
    public bool Lane { get; internal set; }
    /// <summary>Burnt timber of a building that burned down: it lands as charcoal (<see cref="BlockType.CoalRubble"/>).</summary>
    public bool Charred { get; internal set; }
    /// <summary>
    /// Timber or thatch of a part of a standing building that fire has taken (see <see cref="PhysicsSystem.BurnPart"/>):
    /// it hangs where it was until <see cref="Started"/> and then burns away to nothing; it never falls.
    /// </summary>
    public bool BurnsAway { get; internal set; }
    /// <summary>
    /// Masonry or timber of a tower that went over (see <see cref="TopplingSection"/>): each of its blocks that comes
    /// down on another building is spent on it, as damage of the block's own toughness, and leaves no rubble there.
    /// </summary>
    public bool Wrecks { get; internal set; }
    /// <summary>The player whose blow set it falling (-1 for no one): who a building it wrecks is hit by.</summary>
    public int By { get; internal set; } = -1;
    /// <summary>The building it came off, for drawing it (see <see cref="PieceSource"/>); null for ground, trees and the like.</summary>
    public PieceSource? From { get; internal set; }
    /// <summary>
    /// For a piece of something that went over (see <see cref="TopplingSection"/>), for drawing only: how far round it
    /// had gone when it broke up (<see cref="Tilt"/>, out of <see cref="PhysicsSystem.FullTurn"/>), turning
    /// <see cref="TiltRate"/> a tick, the way (<see cref="TiltX"/>, <see cref="TiltZ"/>); (0, 0) for any other piece.
    /// Where its blocks stood before it turned is their homes (see <see cref="SectionBlock"/>); <see cref="Blocks"/>
    /// is where the rules have them: the nearest whole blocks.
    /// </summary>
    public int Tilt { get; internal set; }
    public int TiltRate { get; internal set; }
    public int TiltX { get; internal set; }
    public int TiltZ { get; internal set; }

    /// <summary>Whole blocks moved, along x, y (up) and z.</summary>
    public int OffX { get; internal set; }
    public int OffY { get; internal set; }
    public int OffZ { get; internal set; }
    // 64ths of a block moved past the whole blocks, (-64, 64) on each axis.
    internal int SubX, SubY, SubZ;
    /// <summary>Velocity in 64ths of a block per tick (y up).</summary>
    public int VelX { get; internal set; }
    public int VelY { get; internal set; }
    public int VelZ { get; internal set; }

    /// <summary>Where it is now, in 64ths of a block from where it started.</summary>
    public int PosX => OffX * PhysicsSystem.SubSteps + SubX;
    public int PosY => OffY * PhysicsSystem.SubSteps + SubY;
    public int PosZ => OffZ * PhysicsSystem.SubSteps + SubZ;
    /// <summary>Where it was at the start of the last tick (for drawing).</summary>
    public int PrevX { get; internal set; }
    public int PrevY { get; internal set; }
    public int PrevZ { get; internal set; }
    /// <summary>How far it has dropped, in 64ths of a block (0 if it has gone up).</summary>
    public int Fall => Math.Max(0, -PosY);

    internal readonly List<SectionBlock> _blocks;
    // Ids of the units it has hit, so each is hit once.
    internal readonly List<int> Hit = new();
    internal readonly int MinX, MaxX, MinZ, MaxZ;

    internal FallingSection(int id, long started, int generation, List<SectionBlock> blocks)
    {
        Id = id;
        Started = started;
        Generation = generation;
        _blocks = blocks;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (var b in blocks)
        {
            MinX = Math.Min(MinX, b.X); MaxX = Math.Max(MaxX, b.X);
            MinZ = Math.Min(MinZ, b.Z); MaxZ = Math.Max(MaxZ, b.Z);
        }
    }
}

/// <summary>
/// A tree a worker felled, toppling over (see <see cref="PhysicsSystem.FellTree"/>): it has left the world
/// and lands as tree rubble <see cref="PhysicsSystem.TreeFallTicks"/> ticks after <see cref="Started"/>.
/// </summary>
public sealed class FallingTree
{
    public int Id { get; }
    /// <summary>The tick it was felled.</summary>
    public long Started { get; }
    /// <summary>The stump: the column it stood in and the level its trunk started at.</summary>
    public int X { get; }
    public int BaseY { get; }
    public int Z { get; }
    /// <summary>The way it falls: one of (1, 0), (-1, 0), (0, 1), (0, -1).</summary>
    public int DirX { get; }
    public int DirZ { get; }
    /// <summary>Blocks of its trunk; it lands as that many blocks of tree rubble.</summary>
    public int Logs { get; }
    /// <summary>The blocks it stood as, trunk and crown, where they were (for drawing it as it falls).</summary>
    public IReadOnlyList<SectionBlock> Blocks { get; }
    /// <summary>
    /// Felled the way a player chose (see <see cref="FellCommand"/>): it falls straight that way, crushing what it
    /// lands on (<see cref="Crush"/>), and lies across a narrow gap as a log bridge.
    /// </summary>
    public bool Aimed { get; }
    /// <summary>For an aimed tree: the damage it does to each unit and building it comes down on.</summary>
    public int Crush { get; }
    /// <summary>For an aimed tree: the player whose unit felled it.</summary>
    public int By { get; }

    internal FallingTree(int id, long started, int x, int baseY, int z, int dirX, int dirZ, int logs, List<SectionBlock> blocks,
        bool aimed = false, int crush = 0, int by = -1)
    {
        Id = id; Started = started; X = x; BaseY = baseY; Z = z; DirX = dirX; DirZ = dirZ; Logs = logs; Blocks = blocks;
        Aimed = aimed; Crush = crush; By = by;
    }
}

/// <summary>
/// Where a section came down this tick (for dust, and a splash if it came down in water). With
/// <see cref="Broke"/> it hit hard and broke into pieces that fly on. For what flies up from it: <see cref="Of"/> is
/// what most of it was made of, <see cref="Building"/> whether it came off a building, <see cref="Charred"/> whether
/// it was burnt timber, and <see cref="Speed"/> how fast it came down (64ths of a block a tick).
/// </summary>
public readonly record struct Landing(int Section, int X, int Y, int Z, int Blocks, bool Splash, bool Broke,
    BlockType Of = BlockType.Air, bool Building = false, bool Charred = false, int Speed = 0);

/// <summary>
/// Ground that falls, buildings that come apart and water that flows, worked out exactly (integers only),
/// so every machine agrees.
///
/// <para><b>Collapses.</b> When a block is taken out, the ground around it is checked: a piece of loose
/// ground (see <see cref="BlockInfo.CanFall"/>) no longer joined, face to face, to bedrock, the bottom of
/// the world or a building breaks off and falls as one piece, speeding up as it goes. Only blocks next to a
/// change are checked, so the caves and overhangs the map was made with stand until someone digs at them.
/// A piece bigger than <see cref="MaxSection"/> blocks is held up by its own bulk. Trees and bushes growing
/// on a piece that breaks off go with it. Buildings hand their own falling blocks over with
/// <see cref="Release"/>.</para>
///
/// <para><b>Breaking apart.</b> A piece of <see cref="BreakBlocks"/> or more blocks that comes down at
/// <see cref="BreakSpeed"/> or faster breaks into fragments (by octant around its middle) that bounce up and
/// fly outwards, and land in turn; they can break again, up to <see cref="MaxGenerations"/> times. Pieces
/// move as rigid bodies along all three axes and stop against anything solid.</para>
///
/// <para><b>Rubble.</b> Where a piece settles each block drops down its column and slides off any step of
/// two or more, so it ends up as a heap, and turns to rubble that remembers what it was made of (see
/// <see cref="BlockInfo.RubbleOf"/>): workers clear it for that. Units walk over rubble at half speed. Units
/// a piece moves into, or comes straight down on, are hurt (<see cref="CrushDamage"/>); rubble sliding off a heap
/// only buries them. A unit buried climbs out to the nearest open ground, and one with nowhere to go dies.</para>
///
/// <para><b>Felled trees.</b> A tree a worker fells leaves the world and topples over, away from the
/// worker, for <see cref="TreeFallTicks"/> ticks; then it lands as a line of tree rubble along the ground,
/// one block for each block of its trunk (see <see cref="Economy.Harvest.LayFelled"/>).</para>
///
/// <para><b>Water.</b> Water next to an opening flows into it a block at a time, every
/// <see cref="WaterTicks"/> ticks: down if it can, otherwise sideways, never up. Water stands at one level
/// across the map, so a channel or a hole dug from a lake fills up to the lake's level and no higher. A unit
/// the water rises over (its head under water) is swept out to the nearest ground where its head is clear, and
/// hurt; one with no such ground near drowns (see <see cref="FreeUnits"/>).</para>
/// </summary>
public sealed partial class PhysicsSystem
{
    /// <summary>Most blocks in a piece that can break off; a bigger one is held up by its own bulk.</summary>
    public const int MaxSection = 1024;
    /// <summary>Fractions of a block that positions and speeds are measured in.</summary>
    public const int SubSteps = 64;
    /// <summary>How much faster a falling piece goes each tick, in 64ths of a block per tick (about 1 g).</summary>
    public const int Gravity = 3;
    /// <summary>The fastest a piece moves on any axis, in 64ths of a block per tick (a block a tick).</summary>
    public const int MaxSpeed = SubSteps;
    /// <summary>Least blocks in a piece that breaks apart in a hard landing.</summary>
    public const int BreakBlocks = 6;
    /// <summary>Least landing speed (64ths of a block per tick) that breaks a piece: a drop of about three blocks.</summary>
    public const int BreakSpeed = 32;
    /// <summary>Most times a piece breaks apart (its fragments' fragments, and so on).</summary>
    public const int MaxGenerations = 2;
    /// <summary>Most blocks a settling block slides off steps, one column at a time.</summary>
    public const int MaxSlides = 4;
    /// <summary>Damage to a unit a piece moves into or settles on.</summary>
    public const int CrushDamage = 30;
    /// <summary>Water flows a block every this many ticks.</summary>
    public const int WaterTicks = 5;
    /// <summary>Most water blocks that flow each time; the rest flow the next time.</summary>
    public const int MaxWaterPerRound = 512;
    /// <summary>Most taken-out blocks checked for collapses in a tick; the rest are checked the next tick.</summary>
    public const int MaxChecksPerTick = 4096;
    /// <summary>How far (columns) a unit buried in rubble looks for open ground.</summary>
    public const int EscapeRange = 3;
    /// <summary>Hit points a unit loses when a flood goes over its head and sweeps it out.</summary>
    public const int FloodDamage = 10;
    /// <summary>How many levels up (or down) a unit a flood goes over can come up to stand, as it swims for the edge.</summary>
    public const int FloodClimb = 5;
    /// <summary>Units swept out of a flood so far (for the screenshot checks).</summary>
    public int Swept { get; private set; }
    /// <summary>Ticks a felled tree takes to topple over and land.</summary>
    public const int TreeFallTicks = 16;

    private readonly Simulation _sim;
    private readonly VoxelWorld _w;
    // Blocks that turned to air since they were last looked at (keys, see Key).
    private readonly List<long> _opened = new();
    private readonly List<long> _batch = new();
    // Water that may flow on its next round.
    private readonly SortedSet<long> _water = new();
    private readonly List<long> _flowing = new();
    private readonly List<FallingSection> _falling = new();
    private readonly List<FallingSection> _started = new();
    private int _nextSection = 1;
    private readonly List<FallingTree> _trees = new();
    private int _nextTree = 1;
    private readonly List<(int X, int Y, int Z)> _laid = new();

    // Scratch for the support search: membership only, never iterated.
    private readonly HashSet<long> _supported = new();
    private readonly HashSet<long> _seen = new();
    private readonly List<long> _found = new();
    private readonly Stack<long> _stack = new();
    // Where the last piece to settle put its blocks, and whether each slid there off a heap.
    private readonly List<(int X, int Y, int Z, bool Slid)> _placed = new();

    /// <summary>The sections moving now, oldest first.</summary>
    public IReadOnlyList<FallingSection> Falling => _falling;

    /// <summary>The felled trees toppling over now, oldest first.</summary>
    public IReadOnlyList<FallingTree> FallingTrees => _trees;

    /// <summary>Where sections (and felled trees, with section 0) came down in the last tick.</summary>
    public List<Landing> Landings { get; } = new();

    /// <summary>Water blocks waiting to flow.</summary>
    public int ActiveWater => _water.Count;

    public PhysicsSystem(Simulation sim)
    {
        _sim = sim;
        _w = sim.World;
        _w.BlockChanged += OnBlockChanged;
    }

    private void OnBlockChanged(int x, int y, int z)
    {
        if (_w.Get(x, y, z) == BlockType.Air) _opened.Add(Key(x, y, z));
    }

    internal static long Key(int x, int y, int z) => ((long)y << 40) | ((long)z << 20) | (long)x;
    private static int KX(long k) => (int)(k & 0xFFFFF);
    private static int KZ(long k) => (int)((k >> 20) & 0xFFFFF);
    private static int KY(long k) => (int)(k >> 40);

    /// <summary>The six face neighbours, down first and up last.</summary>
    private static readonly (int X, int Y, int Z)[] Faces =
    {
        (0, -1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, 1, 0),
    };

    /// <summary>
    /// True if taking out block (hx, hy, hz) would leave every loose block around it still held up, so nothing
    /// breaks off and falls (the same test the collapse check makes, without changing the world).
    /// </summary>
    public static bool HoldsWithout(VoxelWorld w, int hx, int hy, int hz)
    {
        var seen = new HashSet<long>();
        var stack = new Stack<long>();
        for (int f = 0; f < Faces.Length; f++)
        {
            int sx = hx + Faces[f].X, sy = hy + Faces[f].Y, sz = hz + Faces[f].Z;
            if (!w.InBounds(sx, sy, sz) || !BlockInfo.CanFall(w.Get(sx, sy, sz))) continue;
            seen.Clear();
            stack.Clear();
            long start = Key(sx, sy, sz);
            seen.Add(start);
            stack.Push(start);
            bool held = false;
            while (stack.Count > 0 && !held)
            {
                long k = stack.Pop();
                int bx = KX(k), by = KY(k), bz = KZ(k);
                if (by == 0 || seen.Count > MaxSection) { held = true; break; }
                for (int g = Faces.Length - 1; g >= 0; g--)
                {
                    int nx = bx + Faces[g].X, ny = by + Faces[g].Y, nz = bz + Faces[g].Z;
                    if (!w.InBounds(nx, ny, nz) || (nx == hx && ny == hy && nz == hz)) continue;
                    var t = w.Get(nx, ny, nz);
                    if (t == BlockType.Bedrock || BlockInfo.IsBuilt(t)) { held = true; break; }
                    if (!BlockInfo.CanFall(t)) continue;
                    long n = Key(nx, ny, nz);
                    if (seen.Add(n)) stack.Push(n);
                }
            }
            if (!held) return false;
        }
        return true;
    }

    public void Step()
    {
        Landings.Clear();
        Smashes.Clear();
        BurntOut.Clear();
        GaveWay.Clear();
        if (_opened.Count > 0) CheckOpened();
        StepWrecks();
        StepToppling();
        for (int k = 0; k < _falling.Count; k++)
            if (StepSection(_falling[k])) _falling.RemoveAt(k--);
        LandDebris(); // what a fallen tower came down on
        for (int k = 0; k < _trees.Count; k++)
        {
            if (_sim.Tick - _trees[k].Started < TreeFallTicks) continue;
            LandTree(_trees[k]);
            _trees.RemoveAt(k--);
        }
        _falling.AddRange(_started); // fragments of pieces that broke this tick move from the next
        _started.Clear();
        if (_sim.Tick % WaterTicks == 0 && _water.Count > 0) Flow();
        FreeUnits();
    }

    // --- Felled trees -----------------------------------------------------------------------------------

    /// <summary>
    /// Fells the tree whose trunk spans levels [baseY, topY] of column (x, z), cut by a unit standing in
    /// column (fromX, fromZ): it leaves the world now (see <see cref="Harvest.FellTree"/>) and falls away from
    /// the unit, landing as tree rubble <see cref="TreeFallTicks"/> ticks later. Returns its trunk blocks.
    /// </summary>
    public int FellTree(int x, int baseY, int topY, int z, int fromX, int fromZ)
    {
        var taken = new List<SectionBlock>();
        int logs = Harvest.FellTree(_w, x, baseY, topY, z, taken);
        if (logs == 0) return 0;
        int dx = x - fromX, dz = z - fromZ, dirX, dirZ;
        if (dx != 0 && Math.Abs(dx) >= Math.Abs(dz)) (dirX, dirZ) = (Math.Sign(dx), 0);
        else if (dz != 0) (dirX, dirZ) = (0, Math.Sign(dz));
        else
        {
            // Cut from on top of the stump: a way of its own.
            uint h = DeterministicRandom.Hash(x, z, (ulong)_sim.Tick);
            (dirX, dirZ) = (h & 3) switch { 0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), _ => (0, -1) };
        }
        _trees.Add(new FallingTree(_nextTree++, _sim.Tick, x, baseY, z, dirX, dirZ, logs, taken));
        return logs;
    }

    /// <summary>
    /// Fells the tree whose trunk spans levels [baseY, topY] of column (x, z) the way (dirX, dirZ) (one of the four
    /// sides) a player chose (see <see cref="FellCommand"/>): it falls straight that way, and when it lands every unit
    /// under it takes <paramref name="crush"/> damage, so does every building it comes down on, and a trunk that lands
    /// across a gap or stream of up to <see cref="Harvest.MaxLogSpan"/> columns lies there as a log bridge. Returns its
    /// trunk blocks.
    /// </summary>
    public int FellTreeAimed(int x, int baseY, int topY, int z, int dirX, int dirZ, int crush, int by)
    {
        var taken = new List<SectionBlock>();
        int logs = Harvest.FellTree(_w, x, baseY, topY, z, taken);
        if (logs == 0) return 0;
        _trees.Add(new FallingTree(_nextTree++, _sim.Tick, x, baseY, z, dirX, dirZ, logs, taken, aimed: true, crush: crush, by: by));
        return logs;
    }

    /// <summary>Most columns past its stump an aimed tree comes down on: its trunk and the crown at its end.</summary>
    public static int FallReach(FallingTree t, int scale) => FallReach(t.Logs, scale);

    /// <summary>Most columns past its stump a tree of that many logs and that scale comes down on.</summary>
    public static int FallReach(int logs, int scale) => Math.Max(1, logs / Math.Max(1, scale * scale)) + 2 * Math.Max(1, scale);

    /// <summary>
    /// The columns an aimed tree comes down on, from its stump out: <see cref="FallReach"/> along the way it falls,
    /// as wide as its trunk, and a column more to each side for the crown over the last three.
    /// </summary>
    public List<(int X, int Z)> FallColumns(FallingTree t) => FallColumns(t.X, t.Z, t.Logs, t.DirX, t.DirZ);

    /// <summary>
    /// The columns a standing tree would come down on if felled along (dirX, dirZ), before it is (for the computer
    /// players' aim): <paramref name="x"/>, <paramref name="z"/> a trunk column, its trunk from baseY to topY.
    /// </summary>
    public List<(int X, int Z)> FallColumnsOf(int x, int baseY, int topY, int z, int dirX, int dirZ) =>
        FallColumns(x, z, Harvest.TrunkBlocks(_w, x, baseY, topY, z), dirX, dirZ);

    private List<(int X, int Z)> FallColumns(int tx, int tz, int logs, int dirX, int dirZ)
    {
        var cols = new List<(int X, int Z)>();
        var (x0, z0, s) = Trees.Footprint(_w, tx, tz);
        if (s == 1) (x0, z0) = (tx, tz);
        int reach = FallReach(logs, s);
        // The trunk's square, then stepping out from its far edge.
        int sideX = dirZ != 0 ? 1 : 0, sideZ = dirX != 0 ? 1 : 0;
        int startX = dirX > 0 ? x0 + s - 1 : x0;
        int startZ = dirZ > 0 ? z0 + s - 1 : z0;
        for (int k = 1; k <= reach; k++)
        {
            int cx = startX + dirX * k, cz = startZ + dirZ * k;
            int wide = k > reach - 3 ? 1 : 0;
            for (int w = -wide; w < s + wide; w++)
            {
                int x = cx + sideX * w, z = cz + sideZ * w;
                if (_w.InBounds(x, 0, z)) cols.Add((x, z));
            }
        }
        return cols;
    }

    /// <summary>An aimed tree lands: each unit near the ground in the columns it comes down on is crushed, and each building there hit once.</summary>
    private void CrushUnder(FallingTree t)
    {
        AimedLanded++;
        if (t.Crush <= 0) return;
        var cols = FallColumns(t);
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || Math.Abs(u.Y[i] - t.BaseY) > FallHeight) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            if (!cols.Contains((ux, uz))) continue;
            _sim.Combat.Crush(i, t.Crush);
            TreeCrushed++;
        }
        var hit = new List<int>();
        foreach (var (x, z) in cols)
        {
            var b = _sim.Buildings.AtColumn(x, z);
            if (b == null || hit.Contains(b.Id) || b.Y > t.BaseY + FallHeight) continue;
            hit.Add(b.Id);
            _sim.Combat.HitByTree(b, t.Crush, x, z, t.By);
        }
    }

    /// <summary>Aimed trees landed so far, and units they came down on (for the screenshot checks; not part of the state).</summary>
    public int AimedLanded { get; private set; }
    public int TreeCrushed { get; private set; }

    /// <summary>Levels above or below its stump a unit or building can stand and still be under a falling tree.</summary>
    public const int FallHeight = 3;

    /// <summary>True if a felled tree is falling from the stump at (x, baseY, z).</summary>
    public bool TreeFallingFrom(int x, int baseY, int z)
    {
        foreach (var t in _trees)
            if (t.X == x && t.BaseY == baseY && t.Z == z) return true;
        return false;
    }

    /// <summary>The tree lands: its logs lie down as tree rubble, and dust goes up where it came down.</summary>
    private void LandTree(FallingTree t)
    {
        _laid.Clear();
        if (t.Aimed) CrushUnder(t);
        var (x0, z0, s) = Trees.Footprint(_w, t.X, t.Z);
        if (s == 1 && t.Aimed) Harvest.LayAimed(_w, t.X, t.BaseY, t.Z, t.Logs, t.DirX, t.DirZ, _laid);
        else if (s == 1) Harvest.LayFelled(_w, t.X, t.BaseY, t.Z, t.Logs, t.DirX, t.DirZ, _laid);
        else
        {
            // A bigger tree's trunk (see VoxelWorld.TreeScale) lies down as a log from each of its columns, a log
            // block for every s of trunk: a tree of scale 2 gives four times the wood of a first-size tree, so
            // felling it, twice as slow, and its forests, with fewer trees, keep up the first trees' wood.
            int logs = Math.Max(1, t.Logs / s);
            int each = logs / (s * s), rest = logs % (s * s);
            for (int k = 0; k < s; k++)
            for (int i = 0; i < s; i++)
            {
                int logsHere = each + (rest-- > 0 ? 1 : 0);
                if (t.Aimed) Harvest.LayAimed(_w, x0 + i, t.BaseY, z0 + k, logsHere, t.DirX, t.DirZ, _laid);
                else Harvest.LayFelled(_w, x0 + i, t.BaseY, z0 + k, logsHere, t.DirX, t.DirZ, _laid);
            }
        }
        if (_laid.Count == 0) return;
        long sx = 0, sy = 0, sz = 0;
        foreach (var (x, y, z) in _laid) { sx += x; sy += y; sz += z; }
        int n = _laid.Count;
        Landings.Add(new Landing(0, (int)(sx / n), (int)(sy / n), (int)(sz / n), n, false, false));
    }

    // --- Starting pieces --------------------------------------------------------------------------------

    /// <summary>
    /// The blocks at these places come away from the world and fall, one piece for each group joined face to
    /// face, each pushed away from (fromX, fromZ) at <paramref name="push"/> 64ths of a block per tick (straight
    /// down from there). Buildings use this for blocks that lose their support, are knocked out, or collapse.
    /// Places that hold nothing solid are skipped. With <paramref name="spread"/> the pieces' rubble spreads
    /// out when it settles (see <see cref="FallingSection.Spreads"/>). With <paramref name="hop"/> the pieces start
    /// off upwards at that many 64ths of a block per tick, so what rests on the ground is thrown off it (rockfall).
    /// </summary>
    public void Release(IReadOnlyList<(int X, int Y, int Z)> cells, int fromX, int fromZ, int push, bool spread = false, int hop = 0, PieceSource? of = null) =>
        ReleaseFrom(cells, fromX * 2 + 1, fromZ * 2 + 1, push, spread, hop: hop, of: of);

    /// <summary>Speed (64ths of a block per tick) a toppling stretch of wall is thrown out at, away from the blast.</summary>
    public const int ToppleSpeed = 12;

    /// <summary>Speed (64ths of a block per tick) a toppling stretch of wall is thrown up at, so it comes off what is left under it.</summary>
    public const int ToppleHop = 30;

    /// <summary>Damage a toppling stretch of wall does to each unit it comes down on (more than <see cref="CrushDamage"/>).</summary>
    public const int ToppleCrush = 80;

    /// <summary>
    /// A stretch of thick wall blown off by a blast from (fromX, fromZ) topples away from it: the blocks come
    /// away as pieces thrown up off what is left under them and out at <see cref="ToppleSpeed"/>, so they come
    /// down past the far side of the wall, crushing whoever they land on (<see cref="ToppleCrush"/>), and their
    /// rubble spreads (see <see cref="FallingSection.Spreads"/>).
    /// </summary>
    public void Topple(IReadOnlyList<(int X, int Y, int Z)> cells, int fromX, int fromZ, PieceSource? of = null) =>
        ReleaseFrom(cells, fromX * 2 + 1, fromZ * 2 + 1, ToppleSpeed, spread: true, hop: ToppleHop, topple: true, of: of);

    /// <summary>
    /// <see cref="Release"/>, pushed from a point given in half blocks (doubled coordinates, so it can lie
    /// between blocks: the middle of block x is 2x + 1).
    /// </summary>
    private void ReleaseFrom(IReadOnlyList<(int X, int Y, int Z)> cells, int fromX2, int fromZ2, int push, bool spread, bool caveIn = false, int hop = 0, bool topple = false, PieceSource? of = null)
    {
        _seen.Clear();
        foreach (var c in cells)
            if (_w.InBounds(c.X, c.Y, c.Z) && BlockInfo.IsSolid(_w.Get(c.X, c.Y, c.Z))) _seen.Add(Key(c.X, c.Y, c.Z));
        var order = new List<long>(_seen);
        order.Sort();
        var taken = new HashSet<long>();
        foreach (long start in order)
        {
            if (!taken.Add(start)) continue;
            _found.Clear();
            _stack.Clear();
            _stack.Push(start);
            while (_stack.Count > 0)
            {
                long k = _stack.Pop();
                _found.Add(k);
                foreach (var f in Faces)
                {
                    long n = Key(KX(k) + f.X, KY(k) + f.Y, KZ(k) + f.Z);
                    if (_seen.Contains(n) && taken.Add(n)) _stack.Push(n);
                }
            }
            var s = Start(0);
            s.Spreads = spread;
            s.VelY = hop;
            s.Rockfall = hop > 0 && !topple;
            s.Toppled = topple;
            s.From = of;
            if (caveIn) (s.InX, s.InZ) = (fromX2, fromZ2);
            long cx = 0, cz = 0;
            foreach (var b in s._blocks) { cx += b.X; cz += b.Z; }
            (s.VelX, s.VelZ) = Away((int)((cx * 2 + s._blocks.Count) / s._blocks.Count) - fromX2, (int)((cz * 2 + s._blocks.Count) / s._blocks.Count) - fromZ2, push);
        }
    }

    /// <summary>Speed (64ths of a block per tick) the chunks of a crumbling building are pushed outwards at.</summary>
    public const int CrumbleSpeed = 10;

    /// <summary>What a piece that comes off <paramref name="b"/> is drawn as a piece of (see <see cref="PieceSource"/>).</summary>
    public static PieceSource Source(Building b, int wreck = 0) => new(b.Id, b.Def, b.Look, b.Owner, b.X, b.Y, b.Z, b.Active && !b.Salvaging, wreck);

    /// <summary>
    /// What is left of a building that is destroyed comes apart: its blocks break into chunks (3 x 2 x 3
    /// blocks of the building's plan, split further where they are not joined) that are pulled in toward its
    /// middle and fall, so it caves in: the roof drops into the room, the walls tip in after it and it comes
    /// down as heaps of rubble on its own ground, not on whoever stands round it. A wall's or gate's pieces are
    /// pushed out and spread instead (see <see cref="FallingSection.Spreads"/>).
    /// A field's blocks under the ground turn to soil.
    /// </summary>
    public void Crumble(Building b)
    {
        var blocks = b.Shape.Blocks;
        var chunks = new SortedDictionary<int, List<(int X, int Y, int Z)>>();
        for (int k = 0; k < b.Placed; k++)
        {
            var t = blocks[k];
            int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
            if (_w.Get(x, y, z) != t.Block) continue;
            if (t.Y < 0)
            {
                _w.Set(x, y, z, BlockType.Soil);
                continue;
            }
            int chunk = ((t.Y / 2) * 64 + t.Z / 3) * 64 + t.X / 3;
            if (!chunks.TryGetValue(chunk, out var list)) chunks[chunk] = list = new List<(int, int, int)>();
            list.Add((x, y, z));
        }
        // Its middle in half blocks; the chunks are pushed toward it (a negative push), so it caves in. A wall's
        // or gate's pieces are pushed out instead, and spread, so the gap it leaves can be walked through.
        int mx = b.X * 2 + b.Def.SizeX, mz = b.Z * 2 + b.Def.SizeZ;
        bool wall = b.Def.IsWall;
        var of = Source(b);
        foreach (var list in chunks.Values) ReleaseFrom(list, mx, mz, wall ? CrumbleSpeed : -CrumbleSpeed, wall, caveIn: !wall, of: of);
    }

    /// <summary>A velocity of about <paramref name="speed"/> in the direction (dx, dz); none if that is zero.</summary>
    private static (int X, int Z) Away(int dx, int dz, int speed)
    {
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        int m = Math.Max(ax, az);
        if (m == 0 || speed == 0) return (0, 0);
        return (Math.Sign(dx) * speed * ax / m, Math.Sign(dz) * speed * az / m);
    }

    /// <summary>
    /// The blocks in <see cref="_found"/> leave the world as a new piece, which moves from the next time pieces move,
    /// or with <paramref name="delay"/> that many ticks later (see <see cref="FallingSection.Started"/>).
    /// </summary>
    private FallingSection Start(int generation, int delay = 0)
    {
        _found.Sort();
        var blocks = new List<SectionBlock>(_found.Count);
        foreach (long k in _found)
        {
            int x = KX(k), y = KY(k), z = KZ(k);
            blocks.Add(new SectionBlock(x, y, z, _w.Get(x, y, z)));
        }
        foreach (var b in blocks) _w.Set(b.X, b.Y, b.Z, BlockType.Air);
        var s = new FallingSection(_nextSection++, _sim.Tick + delay, generation, blocks);
        _falling.Add(s);
        return s;
    }

    // --- Collapses --------------------------------------------------------------------------------------

    /// <summary>
    /// Looks around the blocks that opened up since the last tick: water next to them is set flowing, and
    /// loose ground next to them that nothing holds up any more breaks off.
    /// </summary>
    private void CheckOpened()
    {
        _batch.Clear();
        _opened.Sort();
        long last = -1;
        int taken = 0;
        foreach (long key in _opened)
        {
            taken++;
            if (key == last) continue;
            last = key;
            _batch.Add(key);
            if (_batch.Count == MaxChecksPerTick) break;
        }
        _opened.RemoveRange(0, taken);
        _supported.Clear();
        foreach (long key in _batch)
        {
            int x = KX(key), y = KY(key), z = KZ(key);
            if (BlockInfo.IsSolid(_w.Get(x, y, z))) continue; // filled again since
            for (int f = 0; f < Faces.Length; f++)
            {
                int nx = x + Faces[f].X, ny = y + Faces[f].Y, nz = z + Faces[f].Z;
                if (!_w.InBounds(nx, ny, nz)) continue;
                var t = _w.Get(nx, ny, nz);
                if (t == BlockType.Water)
                {
                    if (ny >= y) _water.Add(Key(nx, ny, nz)); // water never flows up into it
                    continue;
                }
                if (!BlockInfo.CanFall(t)) continue;
                long n = Key(nx, ny, nz);
                if (_supported.Contains(n)) continue;
                if (!Unsupported(nx, ny, nz)) continue;
                BreakOff();
            }
        }
    }

    /// <summary>
    /// True if the loose block at (x, y, z) is part of a piece that nothing holds up; the piece is left in
    /// <see cref="_found"/>. Otherwise everything looked at is remembered as held up for the rest of the tick.
    /// The search goes down first, so ground over solid rock finds its footing in a few steps.
    /// </summary>
    private bool Unsupported(int x, int y, int z)
    {
        _seen.Clear();
        _found.Clear();
        _stack.Clear();
        long start = Key(x, y, z);
        _seen.Add(start);
        _stack.Push(start);
        bool held = false;
        while (_stack.Count > 0 && !held)
        {
            long k = _stack.Pop();
            _found.Add(k);
            int bx = KX(k), by = KY(k), bz = KZ(k);
            if (by == 0 || _found.Count > MaxSection || _supported.Contains(k))
            {
                held = true;
                break;
            }
            // Pushed up first and down last, so down is looked at first.
            for (int f = Faces.Length - 1; f >= 0; f--)
            {
                int nx = bx + Faces[f].X, ny = by + Faces[f].Y, nz = bz + Faces[f].Z;
                if (!_w.InBounds(nx, ny, nz)) continue;
                var t = _w.Get(nx, ny, nz);
                if (t == BlockType.Bedrock || BlockInfo.IsBuilt(t))
                {
                    held = true;
                    break;
                }
                if (!BlockInfo.CanFall(t)) continue;
                long n = Key(nx, ny, nz);
                if (_seen.Add(n)) _stack.Push(n);
            }
        }
        if (!held) return true;
        foreach (long k in _found) _supported.Add(k);
        while (_stack.Count > 0) _supported.Add(_stack.Pop());
        return false;
    }

    /// <summary>The piece in <see cref="_found"/> breaks off, with any plants growing on it, and starts to fall.</summary>
    private void BreakOff()
    {
        foreach (long k in _found)
        {
            int x = KX(k), y = KY(k) + 1, z = KZ(k);
            if (y >= _w.SizeY) continue;
            var above = _w.Get(x, y, z);
            if (BlockInfo.IsTrunk(above))
            {
                var (baseY, topY) = Harvest.Span(_w, x, y, z);
                Harvest.FellTree(_w, x, baseY, topY, z);
            }
            else if (BlockInfo.IsBush(above)) _w.Set(x, y, z, BlockType.Air);
        }
        HoldToGround(Start(0)); // loose rubble of a wreck stays on the wreck's ground
    }

    // --- Moving pieces ----------------------------------------------------------------------------------

    /// <summary>Moves a piece on a tick: gravity, then along x, z and y. True if it came down (settled or broke).</summary>
    private bool StepSection(FallingSection s)
    {
        (s.PrevX, s.PrevY, s.PrevZ) = (s.PosX, s.PosY, s.PosZ);
        if (_sim.Tick < s.Started) return false; // not yet: it hangs where it was
        if (s.BurnsAway)
        {
            // Its turn to burn: nothing of it comes down.
            foreach (var b in s._blocks) BurntOut.Add(new BurntBlock(b.X, b.Y, b.Z, b.Block));
            return true;
        }
        s.VelY = Math.Max(s.VelY - Gravity, -MaxSpeed);
        int impact = -s.VelY;
        MoveX(s);
        MoveZ(s);
        bool down = MoveY(s);
        if (!down && s.VelY <= 0 && !Fits(s, 0, -1, 0)) down = true; // resting on something, between whole blocks
        if (!down) return false;
        Land(s, impact);
        return true;
    }

    private void MoveX(FallingSection s)
    {
        s.SubX += s.VelX;
        while (Math.Abs(s.SubX) >= SubSteps)
        {
            int d = Math.Sign(s.SubX);
            if (!Fits(s, d, 0, 0)) { s.SubX = 0; s.VelX = 0; return; }
            s.OffX += d;
            s.SubX -= d * SubSteps;
            CrushUnits(s);
        }
    }

    private void MoveZ(FallingSection s)
    {
        s.SubZ += s.VelZ;
        while (Math.Abs(s.SubZ) >= SubSteps)
        {
            int d = Math.Sign(s.SubZ);
            if (!Fits(s, 0, 0, d)) { s.SubZ = 0; s.VelZ = 0; return; }
            s.OffZ += d;
            s.SubZ -= d * SubSteps;
            CrushUnits(s);
        }
    }

    /// <summary>Moves the piece up or down; true if it hit something on the way down.</summary>
    private bool MoveY(FallingSection s)
    {
        s.SubY += s.VelY;
        while (Math.Abs(s.SubY) >= SubSteps)
        {
            int d = Math.Sign(s.SubY);
            if (!Fits(s, 0, d, 0))
            {
                s.SubY = 0;
                if (d < 0) return true;
                s.VelY = 0;
                return false;
            }
            s.OffY += d;
            s.SubY -= d * SubSteps;
            CrushUnits(s);
        }
        return false;
    }

    /// <summary>True if every block of the piece has room, moved (dx, dy, dz) from where it is.</summary>
    private bool Fits(FallingSection s, int dx, int dy, int dz)
    {
        foreach (var b in s._blocks)
        {
            int x = b.X + s.OffX + dx, y = b.Y + s.OffY + dy, z = b.Z + s.OffZ + dz;
            if (y < 0 || y >= _w.SizeY || x < 0 || z < 0 || x >= _w.SizeX || z >= _w.SizeZ) return false;
            if (s.Penned && (x < s.PenX0 || x > s.PenX1 || z < s.PenZ0 || z > s.PenZ1)) return false; // held to its building's ground
            if (BlockInfo.IsSolid(_w.Get(x, y, z))) return false;
        }
        return true;
    }

    /// <summary>Units whose body the piece has just moved into are hurt, once per piece.</summary>
    private void CrushUnits(FallingSection s)
    {
        var u = _sim.Units;
        int minX = s.MinX + s.OffX, maxX = s.MaxX + s.OffX, minZ = s.MinZ + s.OffZ, maxZ = s.MaxZ + s.OffZ;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            if (x < minX || x > maxX || z < minZ || z > maxZ || s.Hit.Contains(u.Id[i])) continue;
            foreach (var b in s._blocks)
            {
                int by = b.Y + s.OffY;
                if (b.X + s.OffX != x || b.Z + s.OffZ != z || by < y || by > y + 1) continue;
                s.Hit.Add(u.Id[i]);
                Hurt(s, i);
                break;
            }
        }
    }

    // --- Coming down ------------------------------------------------------------------------------------

    /// <summary>
    /// What most of <paramref name="blocks"/> are (the block that comes first in <see cref="BlockType"/> where two
    /// are as common): for the dust and chips a piece throws up where it lands, not for the rules.
    /// </summary>
    internal static BlockType MostOf(List<SectionBlock> blocks)
    {
        Span<int> counts = stackalloc int[256];
        foreach (var b in blocks) counts[(byte)b.Block]++;
        int best = 0;
        for (int k = 1; k < 256; k++)
            if (counts[k] > counts[best]) best = k;
        return counts[best] == 0 ? BlockType.Air : (BlockType)best;
    }

    /// <summary>
    /// The piece comes down at <paramref name="impact"/> (64ths of a block per tick): a big enough piece
    /// coming down hard enough breaks into fragments that fly on; otherwise it settles as rubble.
    /// </summary>
    private void Land(FallingSection s, int impact)
    {
        if (s._blocks.Count >= BreakBlocks && impact >= BreakSpeed && s.Generation < MaxGenerations)
        {
            Break(s, impact);
            return;
        }
        Settle(s, impact);
    }

    /// <summary>
    /// The piece breaks by octant around its middle (or in two along its longest side, if it all lies in
    /// one): each fragment bounces up and flies outwards, a little faster for a harder landing.
    /// </summary>
    private void Break(FallingSection s, int impact)
    {
        long sx = 0, sy = 0, sz = 0;
        int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
        foreach (var b in s._blocks)
        {
            sx += b.X; sy += b.Y; sz += b.Z;
            minX = Math.Min(minX, b.X); maxX = Math.Max(maxX, b.X);
            minY = Math.Min(minY, b.Y); maxY = Math.Max(maxY, b.Y);
            minZ = Math.Min(minZ, b.Z); maxZ = Math.Max(maxZ, b.Z);
        }
        int n = s._blocks.Count;
        // Doubled coordinates, so the middle of an even span falls between blocks.
        int mx = (int)(sx * 2 / n), my = (int)(sy * 2 / n), mz = (int)(sz * 2 / n);
        var groups = new List<SectionBlock>[8];
        int used = 0;
        foreach (var b in s._blocks)
        {
            int g = (b.X * 2 + 1 > mx ? 1 : 0) | (b.Y * 2 + 1 > my ? 2 : 0) | (b.Z * 2 + 1 > mz ? 4 : 0);
            if (groups[g] == null) { groups[g] = new List<SectionBlock>(); used++; }
            groups[g].Add(b);
        }
        if (used < 2)
        {
            // All in one octant: halve it along its longest side.
            Array.Clear(groups);
            int spanX = maxX - minX, spanY = maxY - minY, spanZ = maxZ - minZ;
            foreach (var b in s._blocks)
            {
                bool high = spanX >= spanY && spanX >= spanZ ? b.X * 2 > minX + maxX
                    : spanZ >= spanY ? b.Z * 2 > minZ + maxZ : b.Y * 2 > minY + maxY;
                int g = high ? 1 : 0;
                (groups[g] ??= new List<SectionBlock>()).Add(b);
            }
        }
        int bx = 0, by = 0, bz = 0;
        foreach (var b in s._blocks) { bx += b.X + s.OffX; by += b.Y + s.OffY; bz += b.Z + s.OffZ; }
        Landings.Add(new Landing(s.Id, bx / n, by / n, bz / n, n, false, true, MostOf(s._blocks), s.From != null, s.Charred, impact));
        var rng = new DeterministicRandom(_sim.Seed ^ ((ulong)s.Id * 0x9E3779B97F4A7C15UL) ^ (ulong)_sim.Tick);
        int spread = Math.Max(4, impact / 3);
        foreach (var group in groups)
        {
            if (group == null) continue;
            var blocks = new List<SectionBlock>(group.Count);
            long gx = 0, gz = 0;
            foreach (var b in group)
            {
                blocks.Add(new SectionBlock(b.X + s.OffX, b.Y + s.OffY, b.Z + s.OffZ, b.Block, b.HomeX, b.HomeY, b.HomeZ));
                gx += b.X; gz += b.Z;
            }
            blocks.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
            var f = new FallingSection(_nextSection++, _sim.Tick, s.Generation + 1, blocks) { Spreads = s.Spreads, Toppled = s.Toppled, InX = s.InX, InZ = s.InZ,
                PenX0 = s.PenX0, PenZ0 = s.PenZ0, PenX1 = s.PenX1, PenZ1 = s.PenZ1, Lane = s.Lane, Charred = s.Charred, Wrecks = s.Wrecks, By = s.By,
                From = s.From, Tilt = s.Tilt + s.TiltRate * (int)(_sim.Tick - s.Started), TiltRate = s.TiltRate / 2, TiltX = s.TiltX, TiltZ = s.TiltZ };
            var (vx, vz) = Away((int)(gx * 2 / group.Count) - mx, (int)(gz * 2 / group.Count) - mz, spread);
            vx += rng.Range(-spread / 3, spread / 3 + 1);
            vz += rng.Range(-spread / 3, spread / 3 + 1);
            if (s.Lane) (vx, vz) = AlongLane(s, vx, vz, spread);
            f.VelX = Math.Clamp(vx, -MaxSpeed, MaxSpeed);
            f.VelZ = Math.Clamp(vz, -MaxSpeed, MaxSpeed);
            f.VelY = impact / 3 + rng.Range(0, impact / 6 + 1);
            f.Hit.AddRange(s.Hit);
            _started.Add(f);
        }
    }

    /// <summary>
    /// The speed of a fragment of a fallen tower's piece (see <see cref="FallingSection.Lane"/>), from the speed
    /// (vx, vz) any fragment would fly out at: half of that along the way the tower fell and a quarter of
    /// <paramref name="spread"/> more on that way, and a third of it across, so the tower's wreck lies along the
    /// way it fell, thrown on past where its top came down, and little of it to the sides.
    /// </summary>
    private static (int X, int Z) AlongLane(FallingSection s, int vx, int vz, int spread)
    {
        int on = spread / 4;
        return s.TiltX != 0 ? (vx / 2 + s.TiltX * on, vz / 3) : (vx / 3, vz / 2 + s.TiltZ * on);
    }

    /// <summary>
    /// The piece settles as rubble, lowest blocks first: each drops straight down its column onto whatever is
    /// there and slides off any step of two or more (up to <see cref="MaxSlides"/> columns), so it ends up as
    /// a heap. A piece that spreads (see <see cref="FallingSection.Spreads"/>) slides off any step at all, the
    /// way it was going where it has the choice, so it ends up as flat as there is room for. Units it settles
    /// on are hurt. Rubble of a building coming down on its own ground never slides off that ground (see
    /// <see cref="FallingSection.PenX0"/>); a fallen tower's slides out of its lane like any other (see
    /// <see cref="FallingSection.Lane"/>).
    /// </summary>
    private void Settle(FallingSection s, int impact = 0)
    {
        var order = new List<SectionBlock>(s._blocks);
        order.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : Key(a.X, 0, a.Z).CompareTo(Key(b.X, 0, b.Z)));
        bool splash = false;
        long sx = 0, sy = 0, sz = 0;
        _placed.Clear();
        foreach (var b in order)
        {
            int x = b.X + s.OffX, y = b.Y + s.OffY, z = b.Z + s.OffZ;
            while (y < _w.SizeY - 1 && BlockInfo.IsSolid(_w.Get(x, y, z))) y++; // something moved in
            y = Floor(x, y, z);
            if (s.Wrecks && SpentOnBuilding(s, b.Block, x, y, z))
            {
                // Spent on the building it came down on: no rubble, but dust where it hit.
                _placed.Add((x, y, z, true));
                sx += x; sy += y; sz += z;
                continue;
            }
            int step = s.Spreads ? 1 : 2;
            bool slid = false;
            for (int slide = 0; slide < MaxSlides; slide++)
            {
                int bestX = x, bestZ = z, bestY = y;
                bool bestOnward = false;
                for (int f = 1; f <= 4; f++)
                {
                    int nx = x + Faces[f].X, nz = z + Faces[f].Z;
                    if (s.InX != int.MinValue && (Math.Abs(nx * 2 + 1 - s.InX) > Math.Abs(x * 2 + 1 - s.InX)
                        || Math.Abs(nz * 2 + 1 - s.InZ) > Math.Abs(z * 2 + 1 - s.InZ))) continue; // caving in: only inwards
                    if (!_w.InBounds(nx, y, nz) || BlockInfo.IsSolid(_w.Get(nx, y, nz))) continue;
                    if (s.Penned && !s.Lane && (nx < s.PenX0 || nx > s.PenX1 || nz < s.PenZ0 || nz > s.PenZ1)) continue; // never off its building's ground
                    int ny = Floor(nx, y, nz);
                    if (ny > y - step) continue;
                    bool onward = s.Spreads && Faces[f].X * s.VelX + Faces[f].Z * s.VelZ > 0;
                    if (ny < bestY || (ny == bestY && onward && !bestOnward)) (bestX, bestY, bestZ, bestOnward) = (nx, ny, nz, onward);
                }
                if (bestY == y) break;
                (x, y, z) = (bestX, bestY, bestZ);
                slid = true;
            }
            if (_w.Get(x, y, z) == BlockType.Water) splash = true;
            var rubble = s.Charred && FireSystem.Flammable(b.Block) ? BlockType.CoalRubble : BlockInfo.RubbleOf(b.Block);
            _w.Set(x, y, z, rubble);
            _placed.Add((x, y, z, slid));
            sx += x; sy += y; sz += z;
        }
        int n = order.Count;
        Landings.Add(new Landing(s.Id, (int)(sx / n), (int)(sy / n), (int)(sz / n), n, splash, false, MostOf(s._blocks), s.From != null, s.Charred, impact));
        CrushSettled(s);
    }

    /// <summary>The lowest open level a block dropped at level y of column (x, z) comes to rest at.</summary>
    private int Floor(int x, int y, int z)
    {
        while (y > 0 && !BlockInfo.IsSolid(_w.Get(x, y - 1, z))) y--;
        return y;
    }

    /// <summary>
    /// Units whose body a piece's rubble came straight down on are hurt (unless the piece already hit them).
    /// Not by rubble that slid off a heap onto them, nor by a wall's rubble as it spreads over the ground (see
    /// <see cref="FallingSection.Spreads"/>): that slides round their feet, and they climb out of it (see
    /// <see cref="FreeUnits"/>). So what is under a falling piece is crushed, and what stands beside the heap
    /// it makes is not.
    /// </summary>
    private void CrushSettled(FallingSection s)
    {
        if (s.Spreads) return;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (s.Hit.Contains(u.Id[i])) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            foreach (var p in _placed)
            {
                if (p.Slid || p.X != x || p.Z != z || p.Y < y || p.Y > y + 1) continue;
                s.Hit.Add(u.Id[i]);
                Hurt(s, i);
                break;
            }
        }
    }

    /// <summary>A piece hits unit <paramref name="i"/>; one killed by falling rocks is reported as lost to the ground.</summary>
    private void Hurt(FallingSection s, int i)
    {
        var u = _sim.Units;
        if (s.Rockfall && u.Hp[i] > 0 && CrushDamage >= u.Hp[i])
            _sim.Events.UnitLostToHazard(u.Owner[i], u.Id[i], u.Def[i], u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt());
        _sim.Combat.Crush(i, s.Toppled ? ToppleCrush : CrushDamage);
    }

    /// <summary>
    /// Units buried in rubble climb out to the nearest open ground; one with nowhere to go dies. Units a flood
    /// has gone over (water at their heads) are swept out to the nearest ground where their heads are clear,
    /// taking <see cref="FloodDamage"/>; one with nowhere to go stays under and drowns (see
    /// <see cref="HazardSystem.DrownDamage"/>).
    /// </summary>
    private void FreeUnits()
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            if (_w.Get(x, y + 1, z) == BlockType.Water && u.Hp[i] > 0)
            {
                SweepOut(i, x, y, z);
                continue;
            }
            if (!BlockInfo.IsRubble(_w.Get(x, y, z)) && !BlockInfo.IsRubble(_w.Get(x, y + 1, z))) continue;
            if (Escape(x, y, z, out int ex, out int ey, out int ez))
            {
                u.X[i] = Fix64.FromInt(ex) + Fix64.Half;
                u.Z[i] = Fix64.FromInt(ez) + Fix64.Half;
                u.Y[i] = ey;
            }
            else _sim.Combat.Crush(i, Math.Max(1, u.Hp[i]));
        }
    }

    /// <summary>
    /// Unit i, whose head is under water, is swept out to the nearest ground within <see cref="EscapeRange"/>
    /// columns where it can stand with its feet no lower than the water's top over it (wading in a bank's
    /// shallows is fine), so it is not swept to a spot the flood is about to reach, and takes <see cref="FloodDamage"/>
    /// (by no one). A unit the sweep kills dies where it was, under water. With nowhere to go it stays where it
    /// is, and the water drowns it a little every second (<see cref="HazardSystem"/>).
    /// </summary>
    private void SweepOut(int i, int x, int y, int z)
    {
        var u = _sim.Units;
        int surface = y + 1;
        while (surface < _w.SizeY && _w.Get(x, surface, z) == BlockType.Water) surface++;
        if (!Escape(x, y, z, out int ex, out int ey, out int ez, FloodClimb, surface)) return;
        if (FloodDamage >= u.Hp[i])
        {
            _sim.Events.UnitLostToHazard(u.Owner[i], u.Id[i], u.Def[i], x, y, z);
            _sim.Combat.Crush(i, FloodDamage);
            return;
        }
        u.X[i] = Fix64.FromInt(ex) + Fix64.Half;
        u.Z[i] = Fix64.FromInt(ez) + Fix64.Half;
        u.Y[i] = ey;
        _sim.Combat.Crush(i, FloodDamage);
        Swept++;
    }

    /// <summary>The nearest open ground to (x, y, z) within <see cref="EscapeRange"/> columns, nearest level first.</summary>
    private bool Escape(int x, int y, int z, out int ex, out int ey, out int ez, int levels = 3, int lowest = 0)
    {
        for (int r = 0; r <= EscapeRange; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                int level = lowest > 0 ? HighStand(x + dx, z + dz, y, levels, lowest) : Walk.NearestStandLevel(_w, x + dx, z + dz, y, levels);
                if (level < 0) continue;
                (ex, ey, ez) = (x + dx, level, z + dz);
                return true;
            }
        }
        (ex, ey, ez) = (x, y, z);
        return false;
    }

    /// <summary>The nearest level within <paramref name="levels"/> of y in column (x, z) a unit can stand at with its feet at <paramref name="lowest"/> or higher, or -1.</summary>
    private int HighStand(int x, int z, int y, int levels, int lowest)
    {
        for (int d = 0; d <= levels; d++)
        {
            if (y + d >= lowest && Walk.CanStand(_w, x, y + d, z)) return y + d;
            if (d > 0 && y - d >= lowest && Walk.CanStand(_w, x, y - d, z)) return y - d;
        }
        return -1;
    }

    // --- Water ------------------------------------------------------------------------------------------

    /// <summary>
    /// A round of flowing: each water block waiting to flow fills the block under it if that is open (and waits to
    /// flow again, so a pit fills to the brim rather than only its floor), otherwise the open blocks beside it.
    /// </summary>
    private void Flow()
    {
        _flowing.Clear();
        foreach (long k in _water)
        {
            _flowing.Add(k);
            if (_flowing.Count == MaxWaterPerRound) break;
        }
        foreach (long k in _flowing) _water.Remove(k);
        foreach (long k in _flowing)
        {
            int x = KX(k), y = KY(k), z = KZ(k);
            if (_w.Get(x, y, z) != BlockType.Water) continue;
            if (y > 0 && _w.Get(x, y - 1, z) == BlockType.Air)
            {
                Fill(x, y - 1, z);
                _water.Add(k); // once what is under it has filled, it spreads sideways too
                continue;
            }
            for (int f = 1; f <= 4; f++)
            {
                int nx = x + Faces[f].X, nz = z + Faces[f].Z;
                if (_w.InBounds(nx, y, nz) && _w.Get(nx, y, nz) == BlockType.Air) Fill(nx, y, nz);
            }
        }
    }

    /// <summary>Test mode: water put down at (x, y, z) flows on its next round, as if something beside it had opened.</summary>
    internal void WakeWater(int x, int y, int z)
    {
        if (_w.Get(x, y, z) == BlockType.Water) _water.Add(Key(x, y, z));
    }

    private void Fill(int x, int y, int z)
    {
        _w.Set(x, y, z, BlockType.Water);
        _water.Add(Key(x, y, z));
    }

    /// <summary>Hash of the moving pieces and the water waiting to flow.</summary>
    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) => h = (h ^ (ulong)v) * 1099511628211UL;
        Mix(_nextSection);
        HashWrecks(Mix);
        foreach (var s in _falling) MixSection(s);
        foreach (var s in _started) MixSection(s);
        foreach (long k in _water) Mix(k);
        foreach (long k in _opened) Mix(k);
        Mix(_nextTree);
        foreach (var t in _trees)
        {
            Mix(t.Id); Mix(t.Started); Mix(Key(t.X, t.BaseY, t.Z)); Mix(t.DirX * 3 + t.DirZ); Mix(t.Logs);
            if (t.Aimed) { Mix(t.Crush); Mix(t.By); }
        }
        return h;

        void MixSection(FallingSection s)
        {
            Mix(s.Id); Mix(s.Generation); Mix(s.Spreads ? 1 : 0); Mix(s.InX); Mix(s.InZ); Mix(s.PosX); Mix(s.PosY); Mix(s.PosZ);
            if (s.Started > _sim.Tick) Mix(s.Started);
            if (s.Penned) { Mix(s.PenX0); Mix(s.PenZ0); Mix(s.PenX1); Mix(s.PenZ1); Mix(s.Lane ? 1 : 0); }
            if (s.Charred || s.Wrecks) { Mix(s.Charred ? 1 : 2); Mix(s.Wrecks ? 1 : 2); Mix(s.By); }
            if (s.BurnsAway) Mix(7);
            Mix(s.VelX); Mix(s.VelY); Mix(s.VelZ); Mix(s._blocks.Count);
            foreach (var b in s._blocks) Mix(Key(b.X, b.Y, b.Z) * 31 + (long)b.Block);
            foreach (int id in s.Hit) Mix(id);
        }
    }
}
