using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.World;

/// <summary>How a building that has fallen comes down (see <see cref="PhysicsSystem.BringDown"/>).</summary>
public enum CollapseStyle : byte
{
    /// <summary>A wall, a gate or a bridge: its pieces are pushed out and spread, all at once (see <see cref="PhysicsSystem.Crumble"/>).</summary>
    Crumbled,
    /// <summary>The roof falls in, from where the building was struck, and the walls fold in after it, the nearest first.</summary>
    CavedIn,
    /// <summary>Blown apart by a blast: thrown up and away from it, onto whatever stands behind.</summary>
    Blown,
    /// <summary>Flattened by a great weight: driven straight down onto its own ground.</summary>
    Flattened,
    /// <summary>Burnt down from the roof: most of its timber burns away and the rest falls charred, as charcoal.</summary>
    Burnt,
    /// <summary>A mound of earth, or something squat and solid, slumping from the top down.</summary>
    Slumped,
    /// <summary>A tower, or anything as tall: it goes over whole, away from the blow, and breaks up where it lands, in a lane its pieces keep to.</summary>
    Toppled,
}

/// <summary>A block of a wreck: where it stands, and what it is.</summary>
public readonly record struct WreckBlock(int X, int Y, int Z, BlockType Block);

internal enum WreckAct : byte
{
    /// <summary>The blocks come away as one falling piece.</summary>
    Drop,
    /// <summary>The blocks go over as one piece the way given (a stretch of wall folding in, a chimney).</summary>
    Tip,
    /// <summary>The blocks go over as one piece, away from the blow if there is room (a tower).</summary>
    Tower,
    /// <summary>The blocks burn away to nothing.</summary>
    Burn,
    /// <summary>The blocks turn to rubble where they are (what is left standing at the foot).</summary>
    Stump,
}

/// <summary>One step of a wreck coming down: at tick <see cref="At"/>, <see cref="Act"/> happens to <see cref="Cells"/>.</summary>
internal sealed class WreckMove
{
    public long At;
    public int Order;
    public WreckAct Act;
    public readonly List<WreckBlock> Cells = new();
    public int VelX, VelY, VelZ;
    public bool Penned, Charred;
    public int DirX, DirZ, Ticks;
    /// <summary>For <see cref="WreckAct.Tower"/>: 0 for the building going over whole, or 1 + the index of the tower of its own that goes (see <see cref="BuildingDef.Parts"/>).</summary>
    public int Piece;
}

/// <summary>
/// What is left standing of a building that has fallen, coming down over the next seconds (see
/// <see cref="PhysicsSystem.BringDown"/>). The building itself is gone at once, with its goods and its place on the
/// map; its blocks stand on in the world, nobody's, until their turn to fall.
/// </summary>
public sealed class Wreck
{
    public int Id { get; }
    /// <summary>What it was (the building's kind from the data).</summary>
    public BuildingDef Def { get; }
    public int Owner { get; }
    /// <summary>Its footprint and base level, as the building's.</summary>
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public int MaxX { get; }
    public int MaxZ { get; }
    /// <summary>Levels it stood, roof and all.</summary>
    public int Height { get; }
    public CollapseStyle Style { get; internal set; }
    /// <summary>What the blow that brought it down was.</summary>
    public HitKind Cause { get; }
    /// <summary>Where that blow came from, in half blocks.</summary>
    public int FromX2 { get; }
    public int FromZ2 { get; }
    /// <summary>The player whose blow it was (-1 for no one).</summary>
    public int By { get; }
    /// <summary>The tick it fell, and the tick the last of it is let go.</summary>
    public long Started { get; }
    public long Ends { get; internal set; }
    /// <summary>For one that goes over (<see cref="CollapseStyle.Toppled"/>), the way it goes once it has started: one of the four sides. (0, 0) before, and for the rest.</summary>
    public int DirX { get; internal set; }
    public int DirZ { get; internal set; }
    /// <summary>Blocks of it standing when it fell.</summary>
    public int Blocks { get; internal set; }
    /// <summary>
    /// How many towers of its own (see <see cref="BuildingDef.Parts"/>) go over one after another as it comes down;
    /// 0 for a building that comes down as one.
    /// </summary>
    public int Towers { get; internal set; }
    /// <summary>What its pieces are drawn as pieces of (see <see cref="PieceSource"/>): the building it was.</summary>
    public PieceSource Source { get; }
    /// <summary>How many of its moves have happened: it changes whenever some of it is let go (for drawing what still stands).</summary>
    public int Done => Next;

    internal readonly List<WreckMove> Moves = new();
    internal int Next;
    internal int Orders;

    /// <summary>
    /// Adds to <paramref name="into"/> the blocks of it that have not had their turn yet, as they stood when it fell
    /// (for drawing: one of them may since have gone some other way, which the world says).
    /// </summary>
    public void Standing(List<WreckBlock> into)
    {
        for (int k = Next; k < Moves.Count; k++) into.AddRange(Moves[k].Cells);
    }

    internal Wreck(int id, Building b, HitKind cause, int fromX2, int fromZ2, int by, long started)
    {
        Id = id;
        Def = b.Def;
        Owner = b.Owner;
        (X, Y, Z, MaxX, MaxZ) = (b.X, b.Y, b.Z, b.MaxX, b.MaxZ);
        Height = Math.Max(1, b.Shape.Height);
        Cause = cause;
        (FromX2, FromZ2) = (fromX2, fromZ2);
        By = by;
        Started = Ends = started;
        Source = PhysicsSystem.Source(b, id);
    }
}

/// <summary>
/// A piece of a building going over as one rigid piece: a tower toppling, a stretch of wall folding in, a chimney.
/// It turns a quarter turn about a line along its foot on the side it falls to, slowly at first and then fast
/// (see <see cref="PhysicsSystem.TurnAt"/>). Its blocks are out of the world while it turns. Where it meets
/// something solid on the way, or when it lies flat, it breaks up into falling pieces that carry on with the speed
/// they had (see <see cref="FallingSection.Tilt"/>).
/// </summary>
public sealed class TopplingSection
{
    public int Id { get; }
    /// <summary>The <see cref="Wreck"/> it is part of.</summary>
    public int Wreck { get; }
    /// <summary>The blocks, where they stood, in ascending key order.</summary>
    public IReadOnlyList<SectionBlock> Blocks => _blocks;
    /// <summary>The tick it began to go.</summary>
    public long Started { get; }
    /// <summary>Ticks it takes to lie flat, if nothing stops it.</summary>
    public int Ticks { get; }
    /// <summary>The way it goes over: one of (1, 0), (-1, 0), (0, 1), (0, -1).</summary>
    public int DirX { get; }
    public int DirZ { get; }
    /// <summary>The block boundary, along the way it goes, that it turns about: the face of the piece on that side.</summary>
    public int Plane { get; }
    /// <summary>The level it turns about: the foot of its lowest blocks.</summary>
    public int Level { get; }
    /// <summary>How far round it is, out of <see cref="PhysicsSystem.FullTurn"/> for a quarter turn, and how far it was a tick ago (for drawing).</summary>
    public int Turn { get; internal set; }
    public int PrevTurn { get; internal set; }
    /// <summary>
    /// True for the bulk of a tower: it crushes those it comes down on harder (<see cref="PhysicsSystem.ToppleCrush"/>),
    /// wrecks the buildings it lands on (see <see cref="FallingSection.Wrecks"/>), and soldiers in its way step out of it.
    /// </summary>
    public bool Heavy { get; internal set; }
    /// <summary>The player whose blow brought it down (-1 for no one).</summary>
    public int By { get; internal set; } = -1;
    /// <summary>The building it is a piece of, for drawing it (see <see cref="PieceSource"/>).</summary>
    public PieceSource? From { get; internal set; }
    /// <summary>The columns it is held to, as <see cref="FallingSection.PenX0"/>; none while <see cref="Penned"/> is false.</summary>
    public int PenX0 { get; internal set; }
    public int PenZ0 { get; internal set; }
    public int PenX1 { get; internal set; } = -1;
    public int PenZ1 { get; internal set; } = -1;
    public bool Penned => PenX1 >= PenX0;
    /// <summary>The columns it comes down on if nothing stops it, and the level of the ground it stood on.</summary>
    public int LandX0 { get; internal set; }
    public int LandZ0 { get; internal set; }
    public int LandX1 { get; internal set; }
    public int LandZ1 { get; internal set; }
    public int LandY { get; internal set; }
    /// <summary>
    /// Its lane: the columns it stands on and those it comes down on, <see cref="PhysicsSystem.LaneAhead"/> further on
    /// the way it falls and <see cref="PhysicsSystem.LaneMargin"/> wider on each side (inside the map). The pieces a
    /// tower (<see cref="Heavy"/>) breaks into never fly out of it (see <see cref="FallingSection.Lane"/>), so it is
    /// where the tower is a danger: soldiers in it step out of it, and what stands outside it is not hit.
    /// </summary>
    public int LaneX0 { get; internal set; }
    public int LaneZ0 { get; internal set; }
    public int LaneX1 { get; internal set; }
    public int LaneZ1 { get; internal set; }

    internal readonly List<SectionBlock> _blocks;
    internal readonly int MinX, MaxX, MinY, MaxY, MinZ, MaxZ;

    internal TopplingSection(int id, int wreck, long started, List<SectionBlock> blocks, int dirX, int dirZ, int plane, int level, int ticks)
    {
        Id = id;
        Wreck = wreck;
        Started = started;
        _blocks = blocks;
        (DirX, DirZ, Plane, Level, Ticks) = (dirX, dirZ, plane, level, Math.Max(1, ticks));
        MinX = MinY = MinZ = int.MaxValue;
        MaxX = MaxY = MaxZ = int.MinValue;
        foreach (var b in blocks)
        {
            MinX = Math.Min(MinX, b.X); MaxX = Math.Max(MaxX, b.X);
            MinY = Math.Min(MinY, b.Y); MaxY = Math.Max(MaxY, b.Y);
            MinZ = Math.Min(MinZ, b.Z); MaxZ = Math.Max(MaxZ, b.Z);
        }
    }
}

/// <summary>
/// Where a toppling piece broke up this tick (for dust, the shake and the crash): its middle as it lay, how many
/// blocks, whether it was the bulk of a tower, the way it went, and how far round it had gone (out of
/// <see cref="PhysicsSystem.FullTurn"/>); how long it was (its levels as it stood) and how wide, what most of it
/// was made of, and where it turned about (<see cref="Plane"/>, <see cref="Level"/>: see <see cref="TopplingSection"/>).
/// </summary>
public readonly record struct Smash(int Piece, int X, int Y, int Z, int Blocks, bool Heavy, int DirX, int DirZ, int Turn,
    int Length = 1, int Width = 1, BlockType Of = BlockType.Air, int Plane = 0, int Level = 0);

/// <summary>A block of a burning wreck that burned away to nothing this tick (for the flames).</summary>
public readonly record struct BurntBlock(int X, int Y, int Z, BlockType Block);

public sealed partial class PhysicsSystem
{
    /// <summary>A quarter turn, in the units a toppling piece's turn is measured in.</summary>
    public const int FullTurn = 1024;
    /// <summary>Ticks between a roof starting to fall in where the blow came and its falling half a column further off.</summary>
    public const int RoofWave = 1;
    /// <summary>Most ticks the far end of a roof waits.</summary>
    public const int MaxWave = 30;
    /// <summary>Speed (64ths of a block per tick) a falling roof's pieces are pulled in toward the middle at.</summary>
    public const int RoofPull = 5;
    /// <summary>Ticks after the roof starts to fall that the wall nearest the blow starts to fold in.</summary>
    public const int PanelDelay = 8;
    /// <summary>Ticks between one side's walls starting to fold in and the next side's.</summary>
    public const int PanelGap = 5;
    /// <summary>
    /// Where a building is cut from under (see <see cref="PlanCaveIn"/>): ticks after the wall by the breach starts to
    /// fold in that the roof starts to go after it, and ticks between one stretch of that wall starting to fold and
    /// the next one along, from the breach.
    /// </summary>
    public const int UndercutLead = 10;
    public const int UndercutRun = 3;
    /// <summary>Speed (64ths of a block per tick) the roof of a building cut from under slides toward the breach at as it falls.</summary>
    public const int UndercutPull = 12;
    /// <summary>Ticks a stretch of wall takes to fold in flat, plus <see cref="TicksPerLevel"/> for each level of its height.</summary>
    public const int PanelTicks = 8;
    /// <summary>Speed (64ths of a block per tick) the pieces of a wall folding in go on inwards at, at least, where it is stopped short.</summary>
    public const int PanelPush = 10;
    /// <summary>Most columns in a stretch of wall that folds in as one piece.</summary>
    public const int PanelWidth = 4;
    /// <summary>Ticks a tower takes to go over, plus <see cref="TicksPerLevel"/> for each level of the part that goes.</summary>
    public const int TowerTicks = 24;
    /// <summary>Ticks more a toppling piece takes for each level of its height.</summary>
    public const int TicksPerLevel = 2;
    /// <summary>Ticks after the last of a wreck is let go that what stands at its foot turns to rubble.</summary>
    public const int StumpDelay = 6;
    /// <summary>Ticks a burning wreck's fire takes to come down a level, and the most a block's own turn varies by.</summary>
    public const int BurnTicks = 8;
    public const int BurnJitter = 16;
    /// <summary>Of a burning wreck's timber, one block in this many falls charred; the rest burns away.</summary>
    public const int CharredOneIn = 3;
    /// <summary>Ticks between one level of a slumping mound letting go and the next one down.</summary>
    public const int SlumpTicks = 3;
    /// <summary>Speed (64ths of a block per tick) a slumping mound's pieces are pulled in at.</summary>
    public const int SlumpPull = 4;
    /// <summary>Speed (64ths of a block per tick) a flattened building is driven down at, and pulled in at.</summary>
    public const int FlattenSpeed = 20;
    public const int FlattenPull = 6;
    /// <summary>Speed (64ths of a block per tick) the pieces of a building blown apart are thrown out and up at, at least; the nearest to the blast go faster.</summary>
    public const int BlastPush = 6;
    public const int BlastHop = 10;
    /// <summary>Hit points a unit standing on something that goes over loses as it goes.</summary>
    public const int RideFall = 40;
    /// <summary>Least blocks in a toppling piece that counts as the bulk of a tower (see <see cref="TopplingSection.Heavy"/>).</summary>
    public const int HeavyBlocks = 8;
    /// <summary>How far round (out of <see cref="FullTurn"/>) a tower must be able to go a way, unhindered, to go over that way at all.</summary>
    public const int ClearTurn = 256;
    /// <summary>
    /// Loose rubble gives way under a tower going over; a heap of it does not: the tower is stopped by rubble once more
    /// than one in this many of its blocks are in it (see <see cref="Touches"/>).
    /// </summary>
    public const int RubbleStops = 4;
    /// <summary>Ticks after the last of a wreck is down that rubble coming loose on its ground is still held to it (see <see cref="HoldToGround"/>).</summary>
    public const int GroundTicks = 20;
    /// <summary>Columns a falling tower's lane is wider than the tower on each side (see <see cref="TopplingSection.LaneX0"/>).</summary>
    public const int LaneMargin = 1;
    /// <summary>Columns a falling tower's lane goes on past where its top comes down: as far as its pieces are thrown on.</summary>
    public const int LaneAhead = 4;
    /// <summary>Ticks between one tower of a building that has fallen starting to go over and the next (see <see cref="BuildingDef.Parts"/>).</summary>
    public const int TowerGap = 10;
    /// <summary>The same where the building was blown apart: its towers go in quick succession.</summary>
    public const int TowerRush = 6;
    /// <summary>Ticks after the first tower of a building that caves in starts to go over that its roof starts to fall in.</summary>
    public const int BodyDelay = 16;
    /// <summary>Ticks a tower standing inside the building stands on alone, once the last of the walls round it is down, before it starts to go over.</summary>
    public const int InnerPause = 8;

    private readonly List<Wreck> _wrecks = new();
    private readonly List<TopplingSection> _toppling = new();
    // The ground of wrecks that came down on their own ground, until a little after the last of each is down.
    private readonly List<(int X0, int Z0, int X1, int Z1, int Y, long Until)> _grounds = new();
    private int _nextWreck = 1, _nextTopple = 1;
    // Scratch: the cells of a piece (membership only, never iterated).
    private readonly HashSet<long> _own = new();
    // What a fallen tower's pieces came down on this tick, by building id: the damage, where, and by whom.
    private readonly SortedDictionary<int, (int Damage, int X, int Z, int By)> _debris = new();
    private readonly List<(int Id, int Damage, int X, int Z, int By)> _debrisNow = new();

    /// <summary>The wrecks coming down now, oldest first.</summary>
    public IReadOnlyList<Wreck> Wrecks => _wrecks;

    /// <summary>The pieces going over now, oldest first.</summary>
    public IReadOnlyList<TopplingSection> Toppling => _toppling;

    /// <summary>Where toppling pieces broke up in the last tick.</summary>
    public List<Smash> Smashes { get; } = new();

    /// <summary>The blocks of burning wrecks that burned away in the last tick.</summary>
    public List<BurntBlock> BurntOut { get; } = new();

    /// <summary>True when nothing is falling, going over or waiting to come down.</summary>
    public bool Settled => _falling.Count == 0 && _started.Count == 0 && _toppling.Count == 0 && _wrecks.Count == 0;

    /// <summary>Buildings brought down so far, by <see cref="CollapseStyle"/>, and pieces that went over and broke up (for the screenshot checks; not part of the state).</summary>
    public int[] Collapses { get; } = new int[7];
    public int Toppled { get; private set; }
    /// <summary>Towers of fallen buildings that went over one by one, and tops of towers shot off buildings that stood on (for the screenshot checks; not part of the state).</summary>
    public int TowersFallen { get; private set; }
    public int TopsFallen { get; private set; }

    private static readonly Comparison<WreckMove> MoveOrder = (a, c) => a.At != c.At ? a.At.CompareTo(c.At) : a.Order.CompareTo(c.Order);

    // --- Bringing a building down -----------------------------------------------------------------------

    /// <summary>
    /// What is left of a building that is destroyed comes down, the way it was brought down: by a blow of kind
    /// <paramref name="cause"/> from the point (<paramref name="fromX2"/>, <paramref name="fromZ2"/>) in half blocks
    /// (<see cref="int.MinValue"/> for none: its own middle), struck by player <paramref name="by"/>. The building
    /// is the caller's to remove; its blocks stand on as a <see cref="Wreck"/> and come down over the next seconds:
    ///
    /// <list type="bullet">
    /// <item>a tower, a totem's pole or anything as tall goes over whole, away from the blow where there is room
    /// (to one side of that, or back toward it, where there is not), from a hinge a quarter of the way up, and
    /// breaks up where it lands: on units, crushed (<see cref="ToppleCrush"/>), and on buildings, wrecked by the
    /// weight of what lands on them (see <see cref="FallingSection.Wrecks"/>). It comes down in a lane (see
    /// <see cref="TopplingSection.LaneX0"/>): its pieces are thrown on the way it fell and never out of the lane
    /// to either side, so what stands beside the lane is safe. Soldiers in the lane who are free to step out of
    /// it do (see <c>CombatSystem.ClearTheWay</c>); those standing on the tower fall with it (<see cref="RideFall"/>);</item>
    /// <item>a building that fire brought down, half or more of it timber or thatch, burns down from the roof: two
    /// blocks in three of what burns are gone, the third falls as charcoal; so does one that was ablaze (see
    /// <see cref="Building.Ablaze"/>) when blows or digging brought it down;</item>
    /// <item>one blown up is thrown apart, up and away from the blast, onto whatever is behind it;</item>
    /// <item>one a great weight came down on is driven flat onto its own ground;</item>
    /// <item>a mound of earth slumps from the top down;</item>
    /// <item>any other caves in: the roof falls into the room in a wave from where the blow came, then the walls fold
    /// in on top of it, the side nearest the blow first and the far side last, then the chimney. One that rams or
    /// sappers cut from under goes the other way about, the wall by the breach first and the roof sliding after it
    /// (see <see cref="PlanCaveIn"/>).</item>
    /// </list>
    ///
    /// What it fell to and where that came from are the caller's to say: for a building brought down in a fight,
    /// not only its last blow but the whole fight (see <c>Units/CombatSystem.Broken.cs</c>): where it is most
    /// broken, and what took the most of it.
    ///
    /// A building with towers of its own (see <see cref="BuildingDef.Parts"/>: a citadel's corner towers and great
    /// tower, a fortress's two) comes down in stages (see <see cref="PlanStaged"/>): each tower that still stands
    /// over the roof goes over by itself as a tower does, one after another from the nearest to the blow, the rest
    /// comes down the way above, and a tower standing inside the building goes last, across what has fallen. One
    /// that burns down, or is so tall that it goes over whole, goes as one all the same.
    ///
    /// All but the tower and the blast come down on the building's own ground and nowhere else (see
    /// <see cref="FallingSection.Penned"/>), and so does rubble of theirs that comes loose again as the rest goes
    /// (see <see cref="HoldToGround"/>). What is left at the foot turns to rubble where it stands, last. A wall, a
    /// gate, a bridge or a field goes as it always did (see <see cref="Crumble"/>). Returns the wreck, or null if
    /// there is none.
    /// </summary>
    public Wreck? BringDown(Building b, HitKind cause, int fromX2 = int.MinValue, int fromZ2 = int.MinValue, int by = -1)
    {
        if (b.Def.IsWall || b.Def.IsBridge || b.Def.Walkable)
        {
            Crumble(b);
            Collapses[(int)CollapseStyle.Crumbled]++;
            return null;
        }
        var shape = b.Shape;
        int sx = shape.SizeX, sz = shape.SizeZ;
        if (fromX2 == int.MinValue || fromZ2 == int.MinValue) (fromX2, fromZ2) = (b.X * 2 + sx, b.Z * 2 + sz);
        var s = new Standing(b);
        var blocks = shape.Blocks;
        for (int k = 0; k < b.Placed; k++)
        {
            var t = blocks[k];
            int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
            if (_w.Get(x, y, z) != t.Block) continue;
            if (t.Y < 0) _w.Set(x, y, z, BlockType.Soil);
            else s.Put(t.X, t.Y, t.Z, t.Block);
        }
        if (s.Count == 0) return null;
        // The run of blocks standing one on another from level 1 of each column (its wall): what stands higher,
        // over open air, is the roof over the room.
        var run = new int[sx * sz];
        int above = 0, burns = 0, roof = 0;
        for (int z = 0; z < sz; z++)
        for (int x = 0; x < sx; x++)
        {
            int top = 0;
            while (s.Get(x, top + 1, z) != BlockType.Air) top++;
            run[x + z * sx] = top;
            for (int y = 1; y < s.Height; y++)
            {
                var block = s.Get(x, y, z);
                if (block == BlockType.Air) continue;
                above++;
                if (FireSystem.Flammable(block)) burns++;
                if (y > top) roof++;
            }
        }
        bool tall = b.Def.IsTower || b.Def.Kind == BuildingKind.Totem || shape.WallHeight >= 2 * Math.Min(sx, sz);
        bool earth = shape.Mound || !shape.IsBase;
        // A building ablaze (a torch was put to it, CombatSystem.Torches.cs) that falls to a blow or to digging burns
        // down: the fire has it, whichever of the fire and the blows came last. One blown up or crushed while it burns
        // still goes that way.
        if (b.Ablaze > 0 && cause is HitKind.Blow or HitKind.Undermine) cause = HitKind.Fire;
        var style = above == 0 ? CollapseStyle.Slumped
            : cause == HitKind.Fire && burns * 2 >= above ? CollapseStyle.Burnt
            : tall ? CollapseStyle.Toppled
            : cause == HitKind.Blast ? CollapseStyle.Blown
            : cause == HitKind.Crush ? CollapseStyle.Flattened
            : earth || sx < 3 || sz < 3 || (roof == 0 && !shape.Framed) ? CollapseStyle.Slumped
            : CollapseStyle.CavedIn;
        var w = new Wreck(_nextWreck++, b, cause, fromX2, fromZ2, by, _sim.Tick) { Style = style, Blocks = s.Count };
        long t0 = _sim.Tick + 1;
        bool chimney = shape.Chimney && shape.PartAt(sx - 1, 0) == null;
        // The towers of its own that still stand over its roof go over one at a time (see PlanStaged), unless all of
        // it burns down or goes over as one.
        var towers = style is CollapseStyle.Burnt or CollapseStyle.Toppled ? null : SplitTowers(w, s, shape, run);
        if (towers != null) PlanStaged(w, s, run, chimney, towers, t0);
        else if (style == CollapseStyle.Toppled) PlanTopple(w, s, roof > 0 || b.Def.Kind == BuildingKind.Totem ? 1 : Math.Max(1, s.Height / 4), t0);
        else PlanStyle(w, s, run, chimney, t0);
        w.Moves.Sort(MoveOrder);
        if (w.Moves.Count == 0) return null;
        w.Ends = w.Moves[^1].At;
        Collapses[(int)style]++;
        _wrecks.Add(w);
        return w;
    }

    /// <summary>What stands of a building as it falls, by its own columns and levels.</summary>
    private sealed class Standing
    {
        public readonly int X, Y, Z, SizeX, SizeZ, Height;
        public int Count;
        private readonly BlockType[] _at;

        public Standing(Building b)
        {
            (X, Y, Z) = (b.X, b.Y, b.Z);
            (SizeX, SizeZ, Height) = (b.Shape.SizeX, b.Shape.SizeZ, Math.Max(1, b.Shape.Height));
            _at = new BlockType[SizeX * SizeZ * Height];
        }

        public void Put(int x, int y, int z, BlockType block)
        {
            _at[(y * SizeZ + z) * SizeX + x] = block;
            Count++;
        }

        /// <summary>The block standing at (x, y, z) of the building's own columns and levels; air for none.</summary>
        public BlockType Get(int x, int y, int z) =>
            x < 0 || y < 0 || z < 0 || x >= SizeX || y >= Height || z >= SizeZ ? BlockType.Air : _at[(y * SizeZ + z) * SizeX + x];

        /// <summary>Takes the block at (x, y, z) out of what stands, and returns it; air for none.</summary>
        public BlockType Take(int x, int y, int z)
        {
            var block = Get(x, y, z);
            if (block == BlockType.Air) return block;
            _at[(y * SizeZ + z) * SizeX + x] = BlockType.Air;
            Count--;
            return block;
        }

        /// <summary>Its standing blocks from level <paramref name="from"/> up (below <paramref name="below"/>), where they are in the world, bottom up.</summary>
        public List<WreckBlock> Above(int from, int below = int.MaxValue)
        {
            var list = new List<WreckBlock>();
            for (int y = from; y < Math.Min(Height, below); y++)
            for (int z = 0; z < SizeZ; z++)
            for (int x = 0; x < SizeX; x++)
                if (Get(x, y, z) is var block && block != BlockType.Air) list.Add(new WreckBlock(X + x, Y + y, Z + z, block));
            return list;
        }
    }

    private static WreckMove Add(Wreck w, long at, WreckAct act)
    {
        var m = new WreckMove { At = at, Order = w.Orders++, Act = act };
        w.Moves.Add(m);
        return m;
    }

    /// <summary>A number from 0 up to (not including) <paramref name="range"/> for part (a, b) of the wreck: the same every time, on every machine.</summary>
    private int Jitter(Wreck w, int a, int b, int range) =>
        range <= 1 ? 0 : (int)(DeterministicRandom.Hash(a, b, _sim.Seed ^ ((ulong)w.Id * 0x9E3779B97F4A7C15UL)) % (uint)range);

    /// <summary>The middle of the blocks, in half blocks.</summary>
    private static (int X2, int Z2) Middle(List<WreckBlock> cells)
    {
        long x = 0, z = 0;
        foreach (var c in cells) { x += c.X; z += c.Z; }
        int n = Math.Max(1, cells.Count);
        return ((int)((x * 2 + n) / n), (int)((z * 2 + n) / n));
    }

    /// <summary>Where the blow came in: the point it came from, brought onto the wreck's footprint (half blocks).</summary>
    private static (int X2, int Z2) Entry(Wreck w) =>
        (Math.Clamp(w.FromX2, w.X * 2, w.MaxX * 2 + 2), Math.Clamp(w.FromZ2, w.Z * 2, w.MaxZ * 2 + 2));

    /// <summary>What stands of the wreck in <paramref name="s"/> comes down the way its style says, from tick <paramref name="t0"/>: every way but going over whole.</summary>
    private void PlanStyle(Wreck w, Standing s, int[] run, bool chimney, long t0)
    {
        switch (w.Style)
        {
            case CollapseStyle.CavedIn: PlanCaveIn(w, s, run, chimney, t0); break;
            case CollapseStyle.Blown: PlanBlown(w, s, t0); break;
            case CollapseStyle.Flattened: PlanFlattened(w, s, t0); break;
            case CollapseStyle.Burnt: PlanBurnt(w, s, t0); break;
            default: PlanStump(w, s, PlanSlump(w, s.Above(1), t0) + StumpDelay, false); break;
        }
    }

    /// <summary>A tower of a wreck: the part it is, its blocks as they stood (bottom up), and how far its middle is from the blow (squared, half blocks).</summary>
    private readonly record struct WreckTower(BuildingPart Part, List<WreckBlock> Cells, long Far);

    /// <summary>
    /// The towers of a building that is coming down (see <see cref="BuildingDef.Parts"/>): each part that is a tower
    /// (<see cref="BuildingPart.Tall"/>) and still stands over the roof round it, with enough of it there to go over
    /// (<see cref="HeavyBlocks"/>), is taken out of what stands (<paramref name="s"/>, and its columns out of
    /// <paramref name="run"/>) to go over by itself. One broken off at the roof already comes down with the walls. Null
    /// if there are none.
    /// </summary>
    private static List<WreckTower>? SplitTowers(Wreck w, Standing s, BuildingDef shape, int[] run)
    {
        List<WreckTower>? towers = null;
        foreach (var p in shape.Parts)
        {
            if (!p.Tall(shape)) continue;
            int over = 0;
            for (int y = shape.FreeFrom(p); y < s.Height; y++)
            for (int z = p.Z; z <= p.MaxZ; z++)
            for (int x = p.X; x <= p.MaxX; x++)
                if (s.Get(x, y, z) != BlockType.Air) over++;
            if (over < HeavyBlocks) continue;
            var cells = new List<WreckBlock>();
            for (int y = 0; y < s.Height; y++)
            for (int z = p.Z; z <= p.MaxZ; z++)
            for (int x = p.X; x <= p.MaxX; x++)
                if (s.Take(x, y, z) is var block && block != BlockType.Air) cells.Add(new WreckBlock(s.X + x, s.Y + y, s.Z + z, block));
            for (int z = p.Z; z <= p.MaxZ; z++)
            for (int x = p.X; x <= p.MaxX; x++)
                run[x + z * s.SizeX] = 0;
            long dx2 = (s.X + p.X) * 2 + p.SizeX - w.FromX2, dz2 = (s.Z + p.Z) * 2 + p.SizeZ - w.FromZ2;
            (towers ??= new List<WreckTower>()).Add(new WreckTower(p, cells, dx2 * dx2 + dz2 * dz2));
        }
        return towers;
    }

    /// <summary>
    /// A building with towers of its own comes down in stages. Its towers on the edge of the footprint go over one
    /// after another, the nearest to the blow first (<see cref="PlanTower"/>); what is left of it in <paramref name="s"/>
    /// comes down the way its style says; and a tower standing inside it goes last, across what has fallen.
    ///
    /// Its towers start first, <see cref="TowerGap"/> ticks apart, while the building still stands at their backs: so
    /// those on the side the blow came from go over sideways, along the wall, and those on the far side away from it,
    /// all of them outwards, clear of the building's own ground. The rest starts to come down <see cref="BodyDelay"/>
    /// ticks after the first tower starts to lean. A tower inside it stands on alone over the ruin for
    /// <see cref="InnerPause"/> ticks once the last of the walls is down, and then goes over whole, with nothing left
    /// standing in its way. A building blown apart goes first itself, and its towers after it in quick succession
    /// (<see cref="TowerRush"/>), the way the blast went now that nothing stands in their way.
    /// </summary>
    private void PlanStaged(Wreck w, Standing s, int[] run, bool chimney, List<WreckTower> towers, long t0)
    {
        var shape = w.Def;
        towers.Sort((a, c) =>
        {
            bool ai = a.Part.Inner(shape), ci = c.Part.Inner(shape);
            if (ai != ci) return ai ? 1 : -1;
            return a.Far != c.Far ? a.Far.CompareTo(c.Far) : a.Part.Index.CompareTo(c.Part.Index);
        });
        w.Towers = towers.Count;
        int edge = 0;
        while (edge < towers.Count && !towers[edge].Part.Inner(shape)) edge++;
        bool towersFirst = w.Style != CollapseStyle.Blown;
        long down, gone, next;
        int gap;
        if (towersFirst)
        {
            gap = TowerGap;
            next = t0;
            for (int k = 0; k < edge; k++, next += gap) PlanTower(w, towers[k], next);
            int before = w.Moves.Count;
            PlanStyle(w, s, run, chimney, edge > 0 ? t0 + BodyDelay : t0);
            (down, gone) = Span(w, before);
            next = Math.Max(next, down + InnerPause);
        }
        else
        {
            gap = TowerRush;
            PlanStyle(w, s, run, chimney, t0);
            (down, gone) = Span(w, 0);
            next = gone + 2;
            for (int k = 0; k < edge; k++, next += gap) PlanTower(w, towers[k], next);
        }
        for (int k = edge; k < towers.Count; k++, next += gap) PlanTower(w, towers[k], next);
    }

    /// <summary>Of the wreck's moves from <paramref name="first"/> on, but for the foot: the tick the last of them is done (down), and the tick the last starts.</summary>
    private static (long Down, long Gone) Span(Wreck w, int first)
    {
        long down = 0, gone = 0;
        for (int k = first; k < w.Moves.Count; k++)
        {
            var m = w.Moves[k];
            if (m.Act == WreckAct.Stump) continue;
            down = Math.Max(down, m.At + m.Ticks);
            gone = Math.Max(gone, m.At);
        }
        return (down, gone);
    }

    /// <summary>
    /// A tower of the wreck goes over by itself at tick <paramref name="at"/>, as a tower does (see
    /// <see cref="PlanTopple"/>): everything of it from a quarter of the way up as one piece (see
    /// <see cref="StartTower"/>), what is under that crumbling on the building's ground as the rest tears away, and
    /// its foot turning to rubble once it is down.
    /// </summary>
    private void PlanTower(Wreck w, WreckTower t, long at)
    {
        int top = 0;
        foreach (var c in t.Cells) top = Math.Max(top, c.Y - w.Y + 1);
        int hinge = Math.Max(1, top / 4);
        var tower = Add(w, at, WreckAct.Tower);
        var under = new List<WreckBlock>();
        var foot = new List<WreckBlock>();
        foreach (var c in t.Cells)
            (c.Y - w.Y >= hinge ? tower.Cells : c.Y > w.Y ? under : foot).Add(c);
        tower.Ticks = TowerTicks + TicksPerLevel * (top - hinge);
        tower.Piece = t.Part.Index + 1;
        foreach (var m in Chunks(w, under, 2, at + tower.Ticks / 2)) m.Penned = true;
        if (foot.Count == 0) return;
        var stump = Add(w, at + tower.Ticks + StumpDelay, WreckAct.Stump);
        stump.Cells.AddRange(foot);
    }

    /// <summary>What stands at the wreck's foot (level 0) turns to rubble where it is, at tick <paramref name="at"/>.</summary>
    private static void PlanStump(Wreck w, Standing s, long at, bool charred)
    {
        var cells = s.Above(0, 1);
        if (cells.Count == 0) return;
        var m = Add(w, at, WreckAct.Stump);
        m.Cells.AddRange(cells);
        m.Charred = charred;
    }

    /// <summary>
    /// A cave-in: the roof over the room falls in chunks of three columns by three, in a wave from where the blow
    /// came in; the walls, with the eaves on them, fold in after it in stretches of up to <see cref="PanelWidth"/>
    /// columns, each side in turn from the nearest to the blow (a corner goes with the later of its two walls); a
    /// chimney stands a moment longer and goes over inwards, last.
    ///
    /// One cut from under (its <see cref="Wreck.Cause"/> is <see cref="HitKind.Undermine"/>: rams and sappers, at its
    /// foot) goes the other way about. The wall on the side of the breach folds in first, stretch by stretch from the
    /// breach (<see cref="UndercutRun"/>); the roof goes after it (<see cref="UndercutLead"/>), in the same wave but
    /// sliding toward the gap and not toward the middle; and the other walls fold in after the roof, as above.
    /// </summary>
    private void PlanCaveIn(Wreck w, Standing s, int[] run, bool chimney, long t0)
    {
        int sx = s.SizeX, sz = s.SizeZ;
        int mx2 = s.X * 2 + sx, mz2 = s.Z * 2 + sz;
        var (ex2, ez2) = Entry(w);
        long last = t0;
        bool undercut = w.Cause == HitKind.Undermine;

        // The four sides, north (z = 0), east, south, west: nearest the blow first, as the crow flies from where
        // it came to the middle of each (so the far side is last, after the two beside the blow).
        static long Far(int dx2, int dz2) => (long)dx2 * dx2 + (long)dz2 * dz2;
        var dist = new[]
        {
            Far(mx2 - w.FromX2, s.Z * 2 + 1 - w.FromZ2),
            Far((s.X + sx) * 2 - 1 - w.FromX2, mz2 - w.FromZ2),
            Far(mx2 - w.FromX2, (s.Z + sz) * 2 - 1 - w.FromZ2),
            Far(s.X * 2 + 1 - w.FromX2, mz2 - w.FromZ2),
        };
        var rank = new int[4];
        for (int a = 0; a < 4; a++)
        for (int c = 0; c < 4; c++)
            if (dist[c] < dist[a] || (dist[c] == dist[a] && c < a)) rank[a]++;
        // The side each column's wall goes with: -1 for a column that is not on the edge, 4 for the chimney's.
        var side = new int[sx * sz];
        for (int z = 0; z < sz; z++)
        for (int x = 0; x < sx; x++)
        {
            int best = -1;
            if (z == 0) best = 0;
            if (x == sx - 1 && (best < 0 || rank[1] > rank[best])) best = 1;
            if (z == sz - 1 && (best < 0 || rank[2] > rank[best])) best = 2;
            if (x == 0 && (best < 0 || rank[3] > rank[best])) best = 3;
            if (chimney && x == sx - 1 && z == 0) best = 4;
            side[x + z * sx] = best;
        }
        // Cut from under, the roof waits for the wall by the breach to go: for as much of that wall as still stands
        // (a wall the rams have already had out of it leaves nothing to wait for).
        long roof0 = t0;
        if (undercut)
        {
            int columns = 0, stand = 0;
            for (int col = 0; col < side.Length; col++)
            {
                if (side[col] is < 0 or > 3 || rank[side[col]] != 0) continue;
                columns++;
                if (run[col] > 0) stand++;
            }
            if (columns > 0) roof0 = t0 + UndercutLead * stand / columns;
        }

        var chunks = new SortedDictionary<int, WreckMove>();
        for (int z = 0; z < sz; z++)
        for (int x = 0; x < sx; x++)
        for (int y = (side[x + z * sx] < 0 ? 0 : run[x + z * sx]) + 1; y < s.Height; y++)
        {
            var block = s.Get(x, y, z);
            if (block == BlockType.Air) continue;
            int key = (z / 3) * 64 + x / 3;
            if (!chunks.TryGetValue(key, out var m)) chunks[key] = m = Add(w, t0, WreckAct.Drop);
            m.Cells.Add(new WreckBlock(s.X + x, s.Y + y, s.Z + z, block));
        }
        // The wave runs from the part of the roof nearest where it gave way: with the roof there already gone, what is
        // left does not wait for the wave to cross the gap.
        int near2 = int.MaxValue;
        foreach (var m in chunks.Values)
        {
            var (cx2, cz2) = Middle(m.Cells);
            near2 = Math.Min(near2, Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2)));
        }
        foreach (var (key, m) in chunks)
        {
            var (cx2, cz2) = Middle(m.Cells);
            int d2 = Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2)) - near2;
            m.At = roof0 + Math.Min(d2 * RoofWave, MaxWave) + Jitter(w, key, 1, 2);
            (m.VelX, m.VelZ) = undercut ? Away(ex2 - cx2, ez2 - cz2, UndercutPull) : Away(mx2 - cx2, mz2 - cz2, RoofPull);
            m.Penned = true;
            last = Math.Max(last, m.At);
        }

        for (int a = 0; a < 4; a++)
        {
            bool alongX = a is 0 or 2;
            int n = alongX ? sx : sz, from = -1;
            for (int i = 0; i <= n; i++)
            {
                if (i < n)
                {
                    int col = alongX ? i + (a == 0 ? 0 : sz - 1) * sx : (a == 1 ? sx - 1 : 0) + i * sx;
                    if (side[col] == a && run[col] > 0)
                    {
                        if (from < 0) from = i;
                        continue;
                    }
                }
                if (from < 0) continue;
                // The columns from..i-1 stand side by side: in even stretches of at most PanelWidth.
                int count = i - from, panels = (count + PanelWidth - 1) / PanelWidth;
                for (int p = 0; p < panels; p++)
                {
                    var m = Add(w, 0, WreckAct.Tip);
                    int top = 0;
                    int c0 = from + count * p / panels, c1 = from + count * (p + 1) / panels;
                    for (int c = c0; c < c1; c++)
                    {
                        int x = alongX ? c : a == 1 ? sx - 1 : 0, z = alongX ? (a == 0 ? 0 : sz - 1) : c;
                        top = Math.Max(top, run[x + z * sx]);
                        for (int y = 1; y <= run[x + z * sx]; y++) m.Cells.Add(new WreckBlock(s.X + x, s.Y + y, s.Z + z, s.Get(x, y, z)));
                    }
                    (m.DirX, m.DirZ) = a switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };
                    m.Ticks = PanelTicks + TicksPerLevel * top;
                    if (undercut && rank[a] == 0)
                    {
                        // The wall by the breach leads: each stretch of it as far along from the breach as it lies.
                        int along2 = (alongX ? s.X : s.Z) * 2 + c0 + c1 - (alongX ? ex2 : ez2);
                        m.At = t0 + Math.Abs(along2) / (2 * PanelWidth) * UndercutRun + Jitter(w, a * 64 + p, 2, 2);
                    }
                    else m.At = roof0 + PanelDelay + rank[a] * PanelGap + Jitter(w, a * 64 + p, 2, 3);
                    m.Penned = true;
                    last = Math.Max(last, m.At + m.Ticks);
                }
                from = -1;
            }
        }

        if (chimney && run[sx - 1] > 0)
        {
            // The stack at the corner (x = sx - 1, z = 0) goes over inwards, the way that is more away from the blow.
            var m = Add(w, roof0 + PanelDelay + 4 * PanelGap, WreckAct.Tip);
            for (int y = 1; y <= run[sx - 1]; y++) m.Cells.Add(new WreckBlock(s.X + sx - 1, s.Y + y, s.Z, s.Get(sx - 1, y, 0)));
            (m.DirX, m.DirZ) = -(mx2 - w.FromX2) > mz2 - w.FromZ2 ? (-1, 0) : (0, 1);
            m.Ticks = PanelTicks + TicksPerLevel * run[sx - 1];
            m.Penned = true;
            last = Math.Max(last, m.At + m.Ticks);
        }
        PlanStump(w, s, last + StumpDelay, false);
    }

    /// <summary>The blocks in chunks of three columns by three, <paramref name="levels"/> levels deep: a move for each, in order, at tick <paramref name="t0"/>.</summary>
    private static List<WreckMove> Chunks(Wreck w, List<WreckBlock> cells, int levels, long t0)
    {
        var chunks = new SortedDictionary<int, WreckMove>();
        foreach (var c in cells)
        {
            int key = (((c.Y - w.Y) / levels) * 64 + (c.Z - w.Z) / 3) * 64 + (c.X - w.X) / 3;
            if (!chunks.TryGetValue(key, out var m)) chunks[key] = m = Add(w, t0, WreckAct.Drop);
            m.Cells.Add(c);
        }
        return new List<WreckMove>(chunks.Values);
    }

    /// <summary>
    /// Blown apart: every chunk is thrown up and away from where the blast came from, the nearest to it first and
    /// hardest, a column a tick; nothing holds the pieces to the building's ground.
    /// </summary>
    private void PlanBlown(Wreck w, Standing s, long t0)
    {
        var (ex2, ez2) = Entry(w);
        int mx2 = s.X * 2 + s.SizeX, mz2 = s.Z * 2 + s.SizeZ;
        long last = t0;
        int k = 0;
        foreach (var m in Chunks(w, s.Above(1), 2, t0))
        {
            var (cx2, cz2) = Middle(m.Cells);
            int d2 = Math.Max(Math.Abs(cx2 - ex2), Math.Abs(cz2 - ez2));
            m.At = t0 + d2 / 2;
            int push = BlastPush + Math.Max(0, 10 - d2) + Jitter(w, k, 3, 6);
            (m.VelX, m.VelZ) = Away(cx2 - w.FromX2, cz2 - w.FromZ2, push);
            if (m.VelX == 0 && m.VelZ == 0) (m.VelX, m.VelZ) = Away(cx2 - mx2, cz2 - mz2, push); // blown up from its own middle
            m.VelY = BlastHop + Jitter(w, k, 4, 13) + (m.Cells[0].Y - s.Y >= s.Height / 2 ? 6 : 0);
            last = Math.Max(last, m.At);
            k++;
        }
        PlanStump(w, s, last + StumpDelay, false);
    }

    /// <summary>Flattened: every chunk is driven straight down at once, pulled in a little, on the building's own ground.</summary>
    private void PlanFlattened(Wreck w, Standing s, long t0)
    {
        int mx2 = s.X * 2 + s.SizeX, mz2 = s.Z * 2 + s.SizeZ;
        foreach (var m in Chunks(w, s.Above(1), 2, t0))
        {
            var (cx2, cz2) = Middle(m.Cells);
            (m.VelX, m.VelZ) = Away(mx2 - cx2, mz2 - cz2, FlattenPull);
            m.VelY = -FlattenSpeed;
            m.Penned = true;
        }
        PlanStump(w, s, t0 + StumpDelay, false);
    }

    /// <summary>
    /// Slumping: the blocks let go a level at a time from the top down, in chunks of three columns by three, pulled
    /// in a little, on the wreck's own ground. Returns the tick the last of them goes.
    /// </summary>
    private long PlanSlump(Wreck w, List<WreckBlock> cells, long t0)
    {
        int top = int.MinValue;
        foreach (var c in cells) top = Math.Max(top, c.Y);
        int mx2 = w.X * 2 + (w.MaxX - w.X + 1), mz2 = w.Z * 2 + (w.MaxZ - w.Z + 1);
        long last = t0;
        int k = 0;
        foreach (var m in Chunks(w, cells, 1, t0))
        {
            var (cx2, cz2) = Middle(m.Cells);
            m.At = t0 + (top - m.Cells[0].Y) * SlumpTicks + Jitter(w, k++, 5, 3);
            (m.VelX, m.VelZ) = Away(mx2 - cx2, mz2 - cz2, SlumpPull);
            m.Penned = true;
            last = Math.Max(last, m.At);
        }
        return last;
    }

    /// <summary>
    /// Burning down: the fire works down from the top, a level every <see cref="BurnTicks"/> ticks, each block in a
    /// turn of its own. Timber and thatch burn away, but for one block in <see cref="CharredOneIn"/>, which falls
    /// charred; stone falls as it is. At the foot, last, the same.
    /// </summary>
    private void PlanBurnt(Wreck w, Standing s, long t0)
    {
        var cells = s.Above(1);
        int top = int.MinValue;
        foreach (var c in cells) top = Math.Max(top, c.Y);
        long last = t0;
        var burns = new SortedDictionary<long, WreckMove>();
        foreach (var c in cells)
        {
            int column = (c.Z - w.Z) * 64 + (c.X - w.X);
            long at = t0 + (top - c.Y) * BurnTicks + Jitter(w, column, c.Y, BurnJitter);
            last = Math.Max(last, at);
            bool timber = FireSystem.Flammable(c.Block);
            if (timber && Jitter(w, column, c.Y + 4096, CharredOneIn) != 0)
            {
                if (!burns.TryGetValue(at, out var burn)) burns[at] = burn = Add(w, at, WreckAct.Burn);
                burn.Cells.Add(c);
                continue;
            }
            var m = Add(w, at, WreckAct.Drop);
            m.Cells.Add(c);
            m.Charred = timber;
            m.Penned = true;
        }
        PlanStump(w, s, last + StumpDelay, true);
    }

    /// <summary>
    /// Going over: everything from level <paramref name="hinge"/> up goes as one piece (see <see cref="StartTower"/>);
    /// what is under it crumbles where it stands as the rest tears away, and the foot turns to rubble once it is down.
    /// </summary>
    private void PlanTopple(Wreck w, Standing s, int hinge, long t0)
    {
        var cells = s.Above(hinge);
        if (cells.Count == 0)
        {
            PlanStump(w, s, PlanSlump(w, s.Above(1), t0) + StumpDelay, false);
            w.Style = CollapseStyle.Slumped;
            return;
        }
        int top = cells[^1].Y;
        var tower = Add(w, t0, WreckAct.Tower);
        tower.Cells.AddRange(cells);
        tower.Ticks = TowerTicks + TicksPerLevel * (top - (s.Y + hinge) + 1);
        foreach (var m in Chunks(w, s.Above(1, hinge), 2, t0 + tower.Ticks / 2)) m.Penned = true;
        PlanStump(w, s, t0 + tower.Ticks + StumpDelay, false);
    }

    // --- Letting go -------------------------------------------------------------------------------------

    /// <summary>Each wreck's moves that are due happen, in order; a wreck with none left is done.</summary>
    private void StepWrecks()
    {
        long tick = _sim.Tick;
        for (int k = 0; k < _grounds.Count; k++)
            if (tick > _grounds[k].Until) _grounds.RemoveAt(k--);
        for (int k = 0; k < _wrecks.Count; k++)
        {
            var w = _wrecks[k];
            while (w.Next < w.Moves.Count && w.Moves[w.Next].At <= tick) Do(w, w.Moves[w.Next++]);
            if (w.Next < w.Moves.Count) continue;
            if (KeepsToItsGround(w)) _grounds.Add((w.X, w.Z, w.MaxX, w.MaxZ, w.Y, tick + GroundTicks));
            _wrecks.RemoveAt(k--);
        }
    }

    /// <summary>True if the wreck comes down on its own ground and nowhere else: all but one blown apart and one that goes over.</summary>
    private static bool KeepsToItsGround(Wreck w) => w.Style is not (CollapseStyle.Blown or CollapseStyle.Toppled);

    /// <summary>
    /// Rubble that comes loose again on the ground of a wreck that is coming down there, or has just come down (what
    /// it lay on has since gone: a wall that folded in under it, a beam that burned away), is held to that ground as
    /// the rest of the wreck is (see <see cref="FallingSection.Penned"/>), so it never ends up outside the walls.
    /// </summary>
    private void HoldToGround(FallingSection s)
    {
        foreach (var w in _wrecks)
            if (KeepsToItsGround(w) && Hold(s, w.X, w.Z, w.MaxX, w.MaxZ, w.Y)) return;
        foreach (var g in _grounds)
            if (Hold(s, g.X0, g.Z0, g.X1, g.Z1, g.Y)) return;
    }

    /// <summary>Holds the piece to those columns if every block of it is on them, at their level or above. True if it did.</summary>
    private static bool Hold(FallingSection s, int x0, int z0, int x1, int z1, int y)
    {
        foreach (var b in s._blocks)
            if (b.X < x0 || b.X > x1 || b.Z < z0 || b.Z > z1 || b.Y < y) return false;
        (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = (x0, z0, x1, z1);
        return true;
    }

    /// <summary>The move happens to those of its blocks that still stand as they did.</summary>
    private void Do(Wreck w, WreckMove m)
    {
        switch (m.Act)
        {
            case WreckAct.Drop:
                _found.Clear();
                foreach (var c in m.Cells)
                    if (_w.Get(c.X, c.Y, c.Z) == c.Block) _found.Add(Key(c.X, c.Y, c.Z));
                if (_found.Count == 0) return;
                var s = Start(0);
                (s.VelX, s.VelY, s.VelZ) = (m.VelX, m.VelY, m.VelZ);
                s.Charred = m.Charred;
                s.By = w.By;
                s.From = w.Source;
                if (m.Penned) (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = (w.X, w.Z, w.MaxX, w.MaxZ);
                break;
            case WreckAct.Burn:
                foreach (var c in m.Cells)
                {
                    if (_w.Get(c.X, c.Y, c.Z) != c.Block) continue;
                    _w.Set(c.X, c.Y, c.Z, BlockType.Air);
                    BurntOut.Add(new BurntBlock(c.X, c.Y, c.Z, c.Block));
                }
                break;
            case WreckAct.Stump:
                foreach (var c in m.Cells)
                {
                    if (_w.Get(c.X, c.Y, c.Z) != c.Block) continue;
                    if (!m.Charred || !FireSystem.Flammable(c.Block)) _w.Set(c.X, c.Y, c.Z, BlockInfo.RubbleOf(c.Block));
                    else if (Jitter(w, (c.Z - w.Z) * 64 + (c.X - w.X), 8192, CharredOneIn) == 0) _w.Set(c.X, c.Y, c.Z, BlockType.CoalRubble);
                    else
                    {
                        _w.Set(c.X, c.Y, c.Z, BlockType.Air);
                        BurntOut.Add(new BurntBlock(c.X, c.Y, c.Z, c.Block));
                    }
                }
                break;
            case WreckAct.Tip:
                StartTip(w, m);
                break;
            case WreckAct.Tower:
                StartTower(w, m);
                break;
        }
    }

    /// <summary>Those of the blocks that still stand as they did leave the world, in key order.</summary>
    private List<SectionBlock> Take(List<WreckBlock> cells)
    {
        var blocks = new List<SectionBlock>(cells.Count);
        foreach (var c in cells)
            if (_w.Get(c.X, c.Y, c.Z) == c.Block) blocks.Add(new SectionBlock(c.X, c.Y, c.Z, c.Block));
        blocks.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
        foreach (var b in blocks) _w.Set(b.X, b.Y, b.Z, BlockType.Air);
        return blocks;
    }

    /// <summary>The blocks leave the world, in key order (the order they are left in).</summary>
    private List<SectionBlock> TakeAll(List<SectionBlock> blocks)
    {
        blocks.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
        foreach (var b in blocks) _w.Set(b.X, b.Y, b.Z, BlockType.Air);
        return blocks;
    }

    /// <summary>
    /// What lies loose on a piece about to go over goes over with it: the rubble of its own knocked-out blocks heaped
    /// on what is left of them, mostly. Every loose block (<see cref="BlockInfo.CanFall"/>) straight over one of the
    /// piece's <paramref name="blocks"/> (their cells in <see cref="_own"/>), and whatever is heaped on that, is
    /// added to both. Left where it lay it would stop the piece as its back rose under it (see <see cref="Touches"/>):
    /// a tower that had been hacked at broke up where it stood, a few degrees over.
    /// </summary>
    private void AddLoose(List<SectionBlock> blocks)
    {
        int n = blocks.Count;
        for (int k = 0; k < n; k++)
        {
            var b = blocks[k];
            for (int y = b.Y + 1; y < _w.SizeY; y++)
            {
                long key = Key(b.X, y, b.Z);
                if (_own.Contains(key)) break; // a block of its own, or what lies on it already taken
                var t = _w.Get(b.X, y, b.Z);
                if (!BlockInfo.CanFall(t)) break;
                blocks.Add(new SectionBlock(b.X, y, b.Z, t));
                _own.Add(key);
            }
        }
    }

    /// <summary>
    /// A stretch of wall (or a chimney) starts to go over the way its move says, held to the wreck's ground (see
    /// <see cref="Tip"/>).
    /// </summary>
    private void StartTip(Wreck w, WreckMove m) =>
        Tip(m.Cells, m.DirX, m.DirZ, w.Id, w.By, w.Source, w.Y, m.Penned ? (w.X, w.Z, w.MaxX, w.MaxZ) : null);

    /// <summary>
    /// A stretch of wall (or a chimney), those of <paramref name="cells"/> that still stand as they did, starts to go
    /// over the way (dirX, dirZ): of wreck <paramref name="wreck"/> (0 for a piece of a building that still stands),
    /// by player <paramref name="by"/>'s blow, drawn as a piece of <paramref name="from"/>, off ground at level
    /// <paramref name="landY"/>, held to the columns <paramref name="pen"/> if given, <paramref name="delay"/> ticks from
    /// now (it is out of the world at once). It breaks where what has already fallen props it: the part of it above
    /// the heap lying against its foot on that side goes over, and the part behind the heap crumbles where it stands,
    /// pushed in a little. With <paramref name="loose"/>, what lies loose on it goes over with it (see
    /// <see cref="AddLoose"/>). Returns the piece that goes over, or null if nothing of it does.
    /// </summary>
    private TopplingSection? Tip(List<WreckBlock> cells, int dirX, int dirZ, int wreck, int by, PieceSource? from, int landY,
        (int X0, int Z0, int X1, int Z1)? pen, int delay = 0, bool loose = false)
    {
        int foot = int.MaxValue, top = int.MinValue;
        foreach (var c in cells)
        {
            if (_w.Get(c.X, c.Y, c.Z) != c.Block) continue;
            foot = Math.Min(foot, c.Y);
            top = Math.Max(top, c.Y);
        }
        if (top < foot) return null;
        int prop = foot;
        foreach (var c in cells)
        {
            if (c.Y != foot) continue;
            int x = c.X + dirX, z = c.Z + dirZ;
            if (!_w.InBounds(x, foot, z)) continue;
            for (int y = top; y >= prop; y--)
                if (BlockInfo.IsSolid(_w.Get(x, y, z))) { prop = y + 1; break; }
        }
        if (prop > foot)
        {
            _found.Clear();
            foreach (var c in cells)
                if (c.Y < prop && _w.Get(c.X, c.Y, c.Z) == c.Block) _found.Add(Key(c.X, c.Y, c.Z));
            if (_found.Count > 0)
            {
                var s = Start(0, delay);
                (s.VelX, s.VelZ) = (dirX * PanelPush, dirZ * PanelPush);
                s.By = by;
                s.From = from;
                if (pen is { } held) (s.PenX0, s.PenZ0, s.PenX1, s.PenZ1) = held;
            }
        }
        var blocks = Take(cells); // what is left of it: from the prop up
        if (blocks.Count == 0) return null;
        if (loose)
        {
            _own.Clear();
            foreach (var b in blocks) _own.Add(Key(b.X, b.Y, b.Z));
            int n = blocks.Count;
            AddLoose(blocks);
            for (int k = n; k < blocks.Count; k++) _w.Set(blocks[k].X, blocks[k].Y, blocks[k].Z, BlockType.Air);
            blocks.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
        }
        var t = NewToppling(wreck, by, from, landY, blocks, dirX, dirZ, PanelTicks + TicksPerLevel * (top - prop + 1), delay);
        if (pen is { } ground) (t.PenX0, t.PenZ0, t.PenX1, t.PenZ1) = ground;
        _toppling.Add(t);
        return t;
    }

    /// <summary>
    /// A piece that starts to go over the way (dirX, dirZ) now, or <paramref name="delay"/> ticks from now (it stands
    /// as it stood until then, see <see cref="TurnAt"/>): of wreck <paramref name="wreck"/> (0 for a piece of a
    /// building that still stands), by player <paramref name="by"/>'s blow, drawn as a piece of <paramref name="from"/>,
    /// off ground at level <paramref name="landY"/>.
    /// </summary>
    private TopplingSection NewToppling(int wreck, int by, PieceSource? from, int landY, List<SectionBlock> blocks, int dirX, int dirZ, int ticks, int delay = 0)
    {
        int level = int.MaxValue;
        foreach (var b in blocks) level = Math.Min(level, b.Y);
        var t = new TopplingSection(_nextTopple++, wreck, _sim.Tick + delay, blocks, dirX, dirZ, PlaneOf(blocks, dirX, dirZ), level, ticks) { By = by, From = from };
        // Where it lies if nothing stops it: as far out from its foot as it is high, as wide as it is.
        int reach = t.MaxY - level + 1;
        if (dirX > 0) (t.LandX0, t.LandX1, t.LandZ0, t.LandZ1) = (t.Plane, t.Plane + reach - 1, t.MinZ, t.MaxZ);
        else if (dirX < 0) (t.LandX0, t.LandX1, t.LandZ0, t.LandZ1) = (t.Plane - reach, t.Plane - 1, t.MinZ, t.MaxZ);
        else if (dirZ > 0) (t.LandX0, t.LandX1, t.LandZ0, t.LandZ1) = (t.MinX, t.MaxX, t.Plane, t.Plane + reach - 1);
        else (t.LandX0, t.LandX1, t.LandZ0, t.LandZ1) = (t.MinX, t.MaxX, t.Plane - reach, t.Plane - 1);
        t.LandY = landY;
        // Its lane: from where it stands to there and further on the way it falls, and a little wider.
        int aheadX = dirX * LaneAhead, aheadZ = dirZ * LaneAhead, sideX = dirX != 0 ? 0 : LaneMargin, sideZ = dirX != 0 ? LaneMargin : 0;
        t.LaneX0 = Math.Max(0, Math.Min(t.MinX, t.LandX0 + Math.Min(0, aheadX)) - sideX);
        t.LaneX1 = Math.Min(_w.SizeX - 1, Math.Max(t.MaxX, t.LandX1 + Math.Max(0, aheadX)) + sideX);
        t.LaneZ0 = Math.Max(0, Math.Min(t.MinZ, t.LandZ0 + Math.Min(0, aheadZ)) - sideZ);
        t.LaneZ1 = Math.Min(_w.SizeZ - 1, Math.Max(t.MaxZ, t.LandZ1 + Math.Max(0, aheadZ)) + sideZ);
        return t;
    }

    /// <summary>The block boundary a piece going over the way (dirX, dirZ) turns about: its face on that side.</summary>
    private static int PlaneOf(List<SectionBlock> blocks, int dirX, int dirZ)
    {
        int min = int.MaxValue, max = int.MinValue;
        foreach (var b in blocks)
        {
            int c = dirX != 0 ? b.X : b.Z;
            min = Math.Min(min, c);
            max = Math.Max(max, c);
        }
        return dirX + dirZ > 0 ? max + 1 : min;
    }

    /// <summary>
    /// A tower starts to go over: away from the blow that brought it down, along whichever of x and z that is
    /// more; if something stands in its way that way (it could not turn <see cref="ClearTurn"/> without meeting it),
    /// to one side instead, and failing both sides back toward the blow. With no way to go at all it slumps where
    /// it stands. Units standing on it go with it (<see cref="RideFall"/>). A tower of a bigger building (see
    /// <see cref="PlanTower"/>) goes the same way, away from the blow as it lies from the tower itself: one on the
    /// side the blow came from, with the building at its back, goes over sideways along the wall.
    /// </summary>
    private void StartTower(Wreck w, WreckMove m)
    {
        var standing = new List<SectionBlock>(m.Cells.Count);
        _own.Clear();
        foreach (var c in m.Cells)
        {
            if (_w.Get(c.X, c.Y, c.Z) != c.Block) continue;
            standing.Add(new SectionBlock(c.X, c.Y, c.Z, c.Block));
            _own.Add(Key(c.X, c.Y, c.Z));
        }
        if (standing.Count == 0) return;
        AddLoose(standing);
        // From the blow to its middle, in half blocks: the building's, or for a tower of its own the tower's.
        int ax = w.X + w.MaxX + 1 - w.FromX2, az = w.Z + w.MaxZ + 1 - w.FromZ2;
        uint h = DeterministicRandom.Hash(w.X, w.Z, _sim.Seed ^ (ulong)w.Id);
        if (m.Piece > 0)
        {
            (ax, az) = FromBlow(standing, w.FromX2, w.FromZ2);
            h = DeterministicRandom.Hash(w.X + m.Piece, w.Z, _sim.Seed ^ (ulong)w.Id);
        }
        var (dx, dz) = WayOver(standing, ax, az, h);
        if (dx != 0 || dz != 0)
        {
            var t = NewToppling(w.Id, w.By, w.Source, w.Y, TakeAll(standing), dx, dz, m.Ticks);
            t.Heavy = t._blocks.Count >= HeavyBlocks;
            if (m.Piece == 0) (w.DirX, w.DirZ) = (dx, dz);
            else TowersFallen++;
            _toppling.Add(t);
            ThrowRiders(t);
            return;
        }
        // Hemmed in on every side: it comes down where it stands.
        if (m.Piece == 0) w.Style = CollapseStyle.Slumped;
        long last = PlanSlump(w, m.Cells, _sim.Tick + 1);
        w.Moves.Sort(w.Next, w.Moves.Count - w.Next, Comparer<WreckMove>.Create(MoveOrder));
        w.Ends = Math.Max(w.Ends, last);
    }

    /// <summary>From the point (fromX2, fromZ2), in half blocks, to the middle of the blocks, in half blocks.</summary>
    private static (int X2, int Z2) FromBlow(List<SectionBlock> blocks, int fromX2, int fromZ2)
    {
        int x0 = int.MaxValue, x1 = int.MinValue, z0 = int.MaxValue, z1 = int.MinValue;
        foreach (var b in blocks)
        {
            x0 = Math.Min(x0, b.X); x1 = Math.Max(x1, b.X);
            z0 = Math.Min(z0, b.Z); z1 = Math.Max(z1, b.Z);
        }
        return (x0 + x1 + 1 - fromX2, z0 + z1 + 1 - fromZ2);
    }

    /// <summary>
    /// The way a piece standing as <paramref name="standing"/> (its cells in <see cref="_own"/>) goes over, the blow
    /// having come (<paramref name="ax"/>, <paramref name="az"/>) half blocks short of its middle: away from the blow
    /// along whichever of x and z that is more, then to either side, then back toward it, the first way it can turn
    /// <see cref="ClearTurn"/> without meeting anything; <paramref name="h"/> settles what the blow leaves open.
    /// (0, 0) if it is hemmed in on every side.
    /// </summary>
    private (int X, int Z) WayOver(List<SectionBlock> standing, int ax, int az, uint h)
    {
        int level = int.MaxValue;
        foreach (var b in standing) level = Math.Min(level, b.Y);
        int signX = ax != 0 ? Math.Sign(ax) : (h & 1) == 0 ? 1 : -1, signZ = az != 0 ? Math.Sign(az) : (h & 2) == 0 ? 1 : -1;
        bool alongX = Math.Abs(ax) > Math.Abs(az) || (Math.Abs(ax) == Math.Abs(az) && (h & 4) == 0);
        Span<(int X, int Z)> ways = stackalloc (int, int)[]
        {
            alongX ? (signX, 0) : (0, signZ),
            alongX ? (0, signZ) : (signX, 0),
            alongX ? (0, -signZ) : (-signX, 0),
            alongX ? (-signX, 0) : (0, -signZ),
        };
        foreach (var (dx, dz) in ways)
        {
            int plane = PlaneOf(standing, dx, dz);
            bool clear = true;
            for (int turn = ClearTurn / 4; turn <= ClearTurn && clear; turn += ClearTurn / 4)
            {
                int inRubble = 0;
                foreach (var b in standing)
                {
                    Turned(dx, dz, plane, level, b, turn, out int x, out int y, out int z);
                    if (Open(x, y, z) || _own.Contains(Key(x, y, z))) continue;
                    if (GivesWay(x, y, z) && ++inRubble * RubbleStops <= standing.Count) continue;
                    clear = false;
                    break;
                }
            }
            if (clear) return (dx, dz);
        }
        return (0, 0);
    }

    /// <summary>
    /// The top of a tower of a building that stands (a part of it, see <see cref="BuildingDef.Parts"/>) goes over:
    /// what stands of the part from the level it rises free of the building (<see cref="BuildingDef.FreeFrom"/>), as
    /// one piece and as a tower goes (see <see cref="StartTower"/>): away from the blow at (fromX2, fromZ2), in half
    /// blocks, where there is room, in a lane, crushing whoever and wrecking whatever it comes down on. The building
    /// stands on without it; its blocks are gone from the world at once, for the caller to count against the
    /// building (see <c>CombatSystem.Parts.cs</c>). False if nothing of it stands there, or it has no way to go.
    /// </summary>
    internal bool ToppleTop(Building b, BuildingPart p, int fromX2, int fromZ2, int by)
    {
        var shape = b.Shape;
        int free = shape.FreeFrom(p);
        var standing = new List<SectionBlock>();
        _own.Clear();
        foreach (int k in shape.PartBlocks(p.Index))
        {
            if (k >= b.Placed) continue;
            var t = shape.Blocks[k];
            int x = b.X + t.X, y = b.Y + t.Y, z = b.Z + t.Z;
            if (t.Y < free || _w.Get(x, y, z) != t.Block) continue;
            standing.Add(new SectionBlock(x, y, z, t.Block));
            _own.Add(Key(x, y, z));
        }
        if (standing.Count == 0) return false;
        AddLoose(standing);
        // Struck from nowhere (the ground went from under it): as from the building's own middle, so it goes outwards.
        if (fromX2 == int.MinValue || fromZ2 == int.MinValue) (fromX2, fromZ2) = (b.X * 2 + shape.SizeX, b.Z * 2 + shape.SizeZ);
        var (ax, az) = FromBlow(standing, fromX2, fromZ2);
        var (dx, dz) = WayOver(standing, ax, az, DeterministicRandom.Hash(b.X + p.Index + 1, b.Z, _sim.Seed ^ (ulong)b.Id));
        if (dx == 0 && dz == 0) return false;
        standing.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
        int foot = int.MaxValue, top = int.MinValue;
        foreach (var c in standing)
        {
            _w.Set(c.X, c.Y, c.Z, BlockType.Air);
            foot = Math.Min(foot, c.Y);
            top = Math.Max(top, c.Y);
        }
        var piece = NewToppling(0, by, Source(b), b.Y, standing, dx, dz, TowerTicks + TicksPerLevel * (top - foot + 1));
        piece.Heavy = standing.Count >= HeavyBlocks;
        _toppling.Add(piece);
        ThrowRiders(piece);
        TopsFallen++;
        return true;
    }

    /// <summary>Units standing on a piece as it starts to go over fall with it: each loses <see cref="RideFall"/>.</summary>
    private void ThrowRiders(TopplingSection t)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0 || x < t.MinX || x > t.MaxX || z < t.MinZ || z > t.MaxZ || y <= t.Level) continue;
            foreach (var b in t._blocks)
            {
                if (b.X != x || b.Z != z || b.Y != y - 1) continue;
                _sim.Combat.Crush(i, RideFall);
                Riders++;
                break;
            }
        }
    }

    /// <summary>Units that went over with a tower so far (for the screenshot checks; not part of the state).</summary>
    public int Riders { get; private set; }

    // --- Going over -------------------------------------------------------------------------------------

    // sin(k / 64 of a quarter turn) * 16384, k = 0..64.
    private static readonly short[] Sines =
    {
        0, 402, 804, 1205, 1606, 2006, 2404, 2801, 3196, 3590, 3981, 4370, 4756, 5139, 5520, 5897, 6270, 6639, 7005, 7366, 7723,
        8076, 8423, 8765, 9102, 9434, 9760, 10080, 10394, 10702, 11003, 11297, 11585, 11866, 12140, 12406, 12665, 12916, 13160,
        13395, 13623, 13842, 14053, 14256, 14449, 14635, 14811, 14978, 15137, 15286, 15426, 15557, 15679, 15791, 15893, 15986,
        16069, 16143, 16207, 16261, 16305, 16340, 16364, 16379, 16384,
    };

    private const int Unit = 16384;

    /// <summary>The sine of <paramref name="turn"/> (0 to <see cref="FullTurn"/>, a quarter turn), times 16384.</summary>
    internal static int Sin(int turn)
    {
        turn = Math.Clamp(turn, 0, FullTurn);
        int k = turn >> 4, rest = turn & 15;
        return k >= 64 ? Unit : Sines[k] + (Sines[k + 1] - Sines[k]) * rest / 16;
    }

    /// <summary>
    /// How far round a piece that takes <paramref name="ticks"/> to go over is, <paramref name="age"/> ticks after it
    /// started: out of <see cref="FullTurn"/>, slowly at first and faster and faster, as a thing falling over goes
    /// (two fifths of the way as the square of the time, three fifths as its cube).
    /// </summary>
    public static int TurnAt(int age, int ticks)
    {
        if (age <= 0) return 0;
        if (age >= ticks) return FullTurn;
        long a = age, t = ticks;
        return (int)(FullTurn * (2 * a * a * t + 3 * a * a * a) / (5 * t * t * t));
    }

    /// <summary>
    /// Where block b of a piece going over the way (dirX, dirZ), about the line where block boundary
    /// <paramref name="plane"/> crosses level <paramref name="level"/>, is when it has turned <paramref name="turn"/>: the
    /// whole block its middle is in.
    /// </summary>
    internal static void Turned(int dirX, int dirZ, int plane, int level, in SectionBlock b, int turn, out int x, out int y, out int z)
    {
        int sin = Sin(turn), cos = Sin(FullTurn - turn);
        int d = dirX + dirZ;
        long u2 = d * (2L * (dirX != 0 ? b.X : b.Z) + 1 - 2L * plane); // half blocks past the hinge the way it falls (behind it: below zero)
        long v2 = 2L * b.Y + 1 - 2L * level; // half blocks above it
        long along = FloorDiv(2L * plane * Unit + d * (u2 * cos + v2 * sin), 2 * Unit);
        y = (int)FloorDiv(2L * level * Unit - u2 * sin + v2 * cos, 2 * Unit);
        (x, z) = dirX != 0 ? ((int)along, b.Z) : (b.X, (int)along);
    }

    private static long FloorDiv(long a, long b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    /// <summary>True if a block of a moving piece can be at (x, y, z): inside the map (over its top is fine) and nothing solid there.</summary>
    private bool Open(int x, int y, int z)
    {
        if (x < 0 || z < 0 || y < 0 || x >= _w.SizeX || z >= _w.SizeZ) return false;
        return y >= _w.SizeY || !BlockInfo.IsSolid(_w.Get(x, y, z));
    }

    /// <summary>True if what is at (x, y, z) is loose rubble, which gives way under a tower going over (see <see cref="Touches"/>).</summary>
    private bool GivesWay(int x, int y, int z) => _w.InBounds(x, y, z) && BlockInfo.IsRubble(_w.Get(x, y, z));

    /// <summary>
    /// True if the piece, turned that far, would be stopped: in something solid, off the map, or out of the ground it
    /// is held to. Loose rubble gives way under a tower going over (any piece not held to its building's ground): the
    /// odd block lying in its way, or come down into it since it began to go (what was knocked out of it by the last
    /// blows is still in the air then, and lands where the tower was), does not stop it. A heap does: it is stopped
    /// once more than one in <see cref="RubbleStops"/> of its blocks are in rubble. What it goes through lies where
    /// it lay; the piece breaks up on top of it (see <see cref="Shatter"/>).
    /// </summary>
    private bool Touches(TopplingSection t, int turn)
    {
        int inRubble = 0;
        foreach (var b in t._blocks)
        {
            Turned(t.DirX, t.DirZ, t.Plane, t.Level, b, turn, out int x, out int y, out int z);
            if (t.Penned)
            {
                if (!Open(x, y, z) || x < t.PenX0 || x > t.PenX1 || z < t.PenZ0 || z > t.PenZ1) return true;
            }
            else if (!Open(x, y, z) && !(GivesWay(x, y, z) && ++inRubble * RubbleStops <= t._blocks.Count)) return true;
        }
        return false;
    }

    /// <summary>
    /// Each piece going over turns on (see <see cref="TurnAt"/>). One that would turn into something solid stops
    /// just short of it and breaks up there; one that has come all the way round breaks up as it lies.
    /// </summary>
    private void StepToppling()
    {
        long tick = _sim.Tick;
        for (int k = 0; k < _toppling.Count; k++)
        {
            var t = _toppling[k];
            t.PrevTurn = t.Turn;
            int turn = TurnAt((int)(tick - t.Started), t.Ticks);
            int rate = turn - t.PrevTurn;
            if (Touches(t, turn))
            {
                // As far as it gets: halfway, and halfway again.
                int low = t.PrevTurn, high = turn;
                for (int n = 0; n < 5 && high - low > 1; n++)
                {
                    int mid = (low + high) / 2;
                    if (Touches(t, mid)) high = mid;
                    else low = mid;
                }
                t.Turn = low;
                Shatter(t, rate);
                _toppling.RemoveAt(k--);
                continue;
            }
            t.Turn = turn;
            if (turn >= FullTurn)
            {
                Shatter(t, rate);
                _toppling.RemoveAt(k--);
                continue;
            }
            if (t.Heavy) _sim.Combat.ClearTheWay(t);
        }
    }

    /// <summary>
    /// The piece breaks up where it has got to, turning <paramref name="rate"/> a tick: into chunks of its own
    /// (two blocks a side, three for a big piece), each a falling piece at the whole blocks nearest where its blocks
    /// are, going on with the speed the turn gave it. A block with no room where it should be goes on top of
    /// what is there. Heavy pieces crush harder and wreck what they land on (see <see cref="TopplingSection.Heavy"/>).
    /// </summary>
    private void Shatter(TopplingSection t, int rate)
    {
        int n = t._blocks.Count, size = n > 64 ? 3 : 2, d = t.DirX + t.DirZ;
        var groups = new SortedDictionary<long, List<SectionBlock>>();
        foreach (var b in t._blocks)
        {
            long g = Key((b.X - t.MinX) / size, (b.Y - t.MinY) / size, (b.Z - t.MinZ) / size);
            if (!groups.TryGetValue(g, out var list)) groups[g] = list = new List<SectionBlock>();
            list.Add(b);
        }
        _own.Clear();
        long sx = 0, sy = 0, sz = 0;
        int placed = 0;
        foreach (var stood in groups.Values)
        {
            var blocks = new List<SectionBlock>(stood.Count);
            long along2 = 0, up2 = 0;
            foreach (var b in stood)
            {
                Turned(t.DirX, t.DirZ, t.Plane, t.Level, b, t.Turn, out int x, out int y, out int z);
                x = Math.Clamp(x, 0, _w.SizeX - 1);
                z = Math.Clamp(z, 0, _w.SizeZ - 1);
                y = Math.Max(0, y);
                while (y < _w.SizeY && (_own.Contains(Key(x, y, z)) || BlockInfo.IsSolid(_w.Get(x, y, z)))) y++;
                if (y >= _w.SizeY) continue; // no room up to the sky: lost
                _own.Add(Key(x, y, z));
                blocks.Add(new SectionBlock(x, y, z, b.Block, b.HomeX, b.HomeY, b.HomeZ));
                along2 += d * (2L * (t.DirX != 0 ? x : z) + 1 - 2L * t.Plane);
                up2 += 2L * y + 1 - 2L * t.Level;
                sx += x; sy += y; sz += z;
                placed++;
            }
            if (blocks.Count == 0) continue;
            blocks.Sort((a, c) => Key(a.X, a.Y, a.Z).CompareTo(Key(c.X, c.Y, c.Z)));
            // Round a hinge, what is high goes forward and what is far out goes down: speed = turn rate x distance.
            int forward = (int)(rate * (up2 / blocks.Count) * 25 / 512), down = (int)(rate * (along2 / blocks.Count) * 25 / 512);
            forward = Math.Clamp(forward, t.Penned ? PanelPush : 0, MaxSpeed); // a wall folding in keeps going in, however soon it is stopped
            var f = new FallingSection(_nextSection++, _sim.Tick, 1, blocks)
            {
                VelX = t.DirX * forward, VelZ = t.DirZ * forward, VelY = Math.Clamp(-down, -MaxSpeed, 16),
                Toppled = t.Heavy, Wrecks = t.Heavy, By = t.By,
                PenX0 = t.PenX0, PenZ0 = t.PenZ0, PenX1 = t.PenX1, PenZ1 = t.PenZ1,
                From = t.From, Tilt = t.Turn, TiltRate = rate, TiltX = t.DirX, TiltZ = t.DirZ,
            };
            // A tower's pieces keep to its lane (a wall folding in keeps to its building's ground).
            if (t.Heavy && !t.Penned) (f.PenX0, f.PenZ0, f.PenX1, f.PenZ1, f.Lane) = (t.LaneX0, t.LaneZ0, t.LaneX1, t.LaneZ1, true);
            _started.Add(f);
        }
        Toppled++;
        if (placed > 0)
            Smashes.Add(new Smash(t.Id, (int)(sx / placed), (int)(sy / placed), (int)(sz / placed), n, t.Heavy, t.DirX, t.DirZ, t.Turn,
                t.MaxY - t.MinY + 1, t.DirX != 0 ? t.MaxZ - t.MinZ + 1 : t.MaxX - t.MinX + 1, MostOf(t._blocks), t.Plane, t.Level));
    }

    // --- What a fallen tower lands on ---------------------------------------------------------------------

    /// <summary>
    /// A block of a fallen tower comes to rest at (x, y, z): if that is on a standing building (not a field), it is
    /// spent on it, and counts against it by the block's own toughness once every piece has moved this tick (see
    /// <see cref="LandDebris"/>). False if it lands on no building, and lies as rubble like any other.
    /// </summary>
    private bool SpentOnBuilding(FallingSection s, BlockType block, int x, int y, int z)
    {
        var b = _sim.Buildings.AtColumn(x, z);
        if (b == null || b.Def.Walkable || b.State == BuildingState.Planned || y < b.Y) return false;
        int damage = BlockInfo.Toughness(block);
        if (damage <= 0) return false;
        _debris[b.Id] = _debris.TryGetValue(b.Id, out var d) ? (d.Damage + damage, d.X, d.Z, d.By) : (damage, x, z, s.By);
        return true;
    }

    /// <summary>The buildings a fallen tower's pieces came down on this tick take the weight of what landed on them, in id order.</summary>
    private void LandDebris()
    {
        if (_debris.Count == 0) return;
        _debrisNow.Clear();
        foreach (var (id, d) in _debris) _debrisNow.Add((id, d.Damage, d.X, d.Z, d.By));
        _debris.Clear();
        foreach (var (id, damage, x, z, by) in _debrisNow)
            if (_sim.Buildings.Get(id) is { } b) _sim.Combat.HitByDebris(b, damage, x, z, by);
    }

    private void HashWrecks(Action<long> mix)
    {
        mix(_nextWreck);
        mix(_nextTopple);
        foreach (var w in _wrecks)
        {
            mix(w.Id); mix(w.Started); mix(w.Ends); mix((int)w.Style); mix(w.Next); mix(w.Moves.Count);
        }
        foreach (var g in _grounds)
        {
            mix(g.X0); mix(g.Z0); mix(g.X1); mix(g.Z1); mix(g.Y); mix(g.Until);
        }
        foreach (var t in _toppling)
        {
            mix(t.Id); mix(t.Started); mix(t.Ticks); mix(t.DirX * 3 + t.DirZ); mix(t.Plane); mix(t.Level); mix(t.Turn);
            mix(t.Heavy ? 1 : 0); mix(t._blocks.Count);
            foreach (var b in t._blocks) mix(Key(b.X, b.Y, b.Z) * 31 + (long)b.Block);
        }
    }
}
