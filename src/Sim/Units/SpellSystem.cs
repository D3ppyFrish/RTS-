using System;
using System.Collections.Generic;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>A wall of earth raised by <see cref="SpellSystem"/>: its blocks, and when it crumbles away.</summary>
public sealed class EarthWall
{
    /// <summary>Who raised it.</summary>
    public int Owner { get; internal set; }
    /// <summary>The tick it was raised.</summary>
    public long Raised { get; internal set; }
    /// <summary>The tick it crumbles back into the ground.</summary>
    public long Crumbles { get; internal set; }
    /// <summary>Its blocks, column by column along the line, each column bottom to top.</summary>
    public List<(int X, int Y, int Z)> Blocks { get; } = new();
}

/// <summary>
/// Water frozen by <see cref="SpellSystem"/>'s Ice Bridge: its blocks (each the top of a column of water, now
/// <see cref="BlockType.Ice"/>), and when it thaws.
/// </summary>
public sealed class IceBridge
{
    /// <summary>Who froze it.</summary>
    public int Owner { get; internal set; }
    /// <summary>The tick it was frozen.</summary>
    public long Frozen { get; internal set; }
    /// <summary>The tick it thaws back into water.</summary>
    public long Thaws { get; internal set; }
    /// <summary>Its blocks, in the order they froze.</summary>
    public List<(int X, int Y, int Z)> Blocks { get; } = new();
    /// <summary>For each block, whether it was water before it froze (it thaws back into water, else into air).</summary>
    public List<bool> Water { get; } = new();
}

/// <summary>
/// A chasm opened by <see cref="SpellSystem"/>'s Chasm: the ground it took out, and when it closes again.
/// </summary>
public sealed class Chasm
{
    /// <summary>Who opened it.</summary>
    public int Owner { get; internal set; }
    /// <summary>The tick it opened.</summary>
    public long Opened { get; internal set; }
    /// <summary>The tick the ground closes over it again.</summary>
    public long Closes { get; internal set; }
    /// <summary>The blocks it took out, column by column along the line, each column top down.</summary>
    public List<(int X, int Y, int Z)> Blocks { get; } = new();
    /// <summary>For each block, what it was: the ground closes back as it was.</summary>
    public List<BlockType> Was { get; } = new();
}

/// <summary>
/// Ground flooded by <see cref="SpellSystem"/>'s Flood: the top block of each column it took, now water, and when the
/// water drains away again.
/// </summary>
public sealed class FloodPool
{
    /// <summary>Who flooded it.</summary>
    public int Owner { get; internal set; }
    /// <summary>The tick it flooded.</summary>
    public long Flooded { get; internal set; }
    /// <summary>The tick the water drains and the ground comes back.</summary>
    public long Drains { get; internal set; }
    /// <summary>The blocks it turned to water, in the order they flooded.</summary>
    public List<(int X, int Y, int Z)> Blocks { get; } = new();
    /// <summary>For each block, what it was: the ground comes back as it was.</summary>
    public List<BlockType> Was { get; } = new();
}

/// <summary>A terrain spell (see <see cref="SpellSystem"/>).</summary>
public enum Spell
{
    EarthWall,
    IceBridge,
    Chasm,
    GrowForest,
    Flood,
}

/// <summary>
/// Terrain magic (design doc: "Shape with magic"): spells that change the ground, made with the same blocks
/// digging and building use. The first spell is <b>Earth Wall</b> (<see cref="EarthWallCommand"/>): a unit
/// whose type has it (<see cref="UnitDef.EarthWall"/>, the mage) raises a wall of earth along a line of up to
/// <see cref="MaxLength"/> columns, <see cref="Height"/> blocks high, so nobody walks through or over it.
/// The line's middle must be within <see cref="CastRange"/> blocks of the caster, which walks into range
/// first if it is not. A column is skipped where a building, a city-state's town, water or a unit stands.
/// The wall lasts <see cref="LastsTicks"/>, then crumbles back into the ground; until then workers can dig
/// through it and sappers tunnel it like any earth.
/// <para>The second is <b>Ice Bridge</b> (<see cref="IceBridgeCommand"/>, <see cref="UnitDef.IceBridge"/>):
/// the caster freezes the water into a level deck of ice from bank to bank, like a bridge, up to
/// <see cref="IceLength"/> columns long and <see cref="IceWidth"/> wide, that anyone can walk on. It melts after
/// <see cref="IceLastsTicks"/>; a unit still on it then falls, and drowns where only deep water is under it.</para>
/// <para>The third is <b>Chasm</b> (<see cref="ChasmCommand"/>, <see cref="UnitDef.Chasm"/>): the ground along
/// a line as long and thick as an earth wall's opens <see cref="ChasmDepth"/> blocks deep, deeper than a unit
/// climbs out of. Units standing on it fall in and take <see cref="FallDamage"/>, as from falling ground; they
/// are stuck in it until it closes after <see cref="ChasmLastsTicks"/>, when the ground comes back as it was
/// and lifts them out. Not under a building or a city-state's town, nor where water or ice is.</para>
/// <para>The fourth is <b>Grow Forest</b> (<see cref="GrowForestCommand"/>, <see cref="UnitDef.GrowForest"/>):
/// full-grown trees spring up along a line as long as an earth wall's, a trunk on every other square of the tree
/// grid, so the line becomes a row of trees with a gap between each two. Trunks stop arrows and feet, so a grove
/// is cover for archers and a screen an army files through; the trees stay, and wood cutters fell them like any
/// other. Not on a building or a city-state's town, water, ice or a unit, nor where something is already in the
/// way above the ground.</para>
/// <para>The fifth is <b>Flood</b> (<see cref="FloodCommand"/>, <see cref="UnitDef.Flood"/>, the Reptilians' marsh
/// shaman): the top block of soft ground (grass, soil, sand, mud, moss) along a line as long and thick as an earth wall's
/// turns to water a block deep, a shallow pool everyone else wades through slowly (see <see cref="UnitMovement.WadePercent"/>)
/// and the amphibious swim and hide in (see <see cref="CombatSystem.Lurking"/>). The pool's sides must hold water (no
/// open air beside it), so it does not run off down a slope. After <see cref="FloodLastsTicks"/> it drains and the
/// ground comes back as it was, lifting whoever stands in it.</para>
/// A caster that cast any spell waits <see cref="CooldownTicks"/> before it casts again.
/// <para><b>Group spells</b>: every ready caster among the command's units (up to <see cref="MaxGroup"/>) casts
/// together. The ones out of range walk up while the others wait, and the spell goes off once all of them are in
/// range. Each helper beyond the first makes an earth wall one column thicker and <see cref="WallPerHelper"/>
/// columns longer (<see cref="WallLength"/>, <see cref="WallThickness"/>), and an ice bridge
/// <see cref="IceWidthPerHelper"/> columns wider (<see cref="IceWidthFor"/>). Every caster in the group then
/// waits. All numbers are starting guesses to be tuned in playtests.</para>
/// </summary>
public sealed partial class SpellSystem
{
    /// <summary>Most columns one earth wall covers.</summary>
    public const int MaxLength = 8;
    /// <summary>Blocks high an earth wall stands from the ground: more than a unit climbs.</summary>
    public const int Height = 3;
    /// <summary>How far (blocks, across) from the caster the middle of the line may be.</summary>
    public const int CastRange = 12;
    /// <summary>Ticks a caster waits after raising a wall before it can raise another: 40 seconds.</summary>
    public const int CooldownTicks = 40 * Simulation.TicksPerSecond;
    /// <summary>Ticks an earth wall stands before it crumbles: 45 seconds.</summary>
    public const int LastsTicks = 45 * Simulation.TicksPerSecond;
    /// <summary>Most columns along its line that one ice bridge covers: enough to span the river and its banks.</summary>
    public const int IceLength = 16;
    /// <summary>Columns across an ice bridge: its line and one on each side, so an army crosses three abreast.</summary>
    public const int IceWidth = 3;
    /// <summary>Ticks an ice bridge holds before it thaws: 30 seconds.</summary>
    public const int IceLastsTicks = 30 * Simulation.TicksPerSecond;
    /// <summary>Ticks before it thaws that an ice bridge shows cracks: the last 5 seconds.</summary>
    public const int CrackTicks = 5 * Simulation.TicksPerSecond;
    /// <summary>Blocks deep a chasm opens: more than a unit climbs, so whoever falls in is stuck.</summary>
    public const int ChasmDepth = 3;
    /// <summary>Damage to a unit that falls into a chasm as it opens.</summary>
    public const int FallDamage = 15;
    /// <summary>Ticks a chasm stays open before the ground closes over it: 30 seconds.</summary>
    public const int ChasmLastsTicks = 30 * Simulation.TicksPerSecond;
    /// <summary>Ticks flooded ground stays under water before it drains: 40 seconds.</summary>
    public const int FloodLastsTicks = 40 * Simulation.TicksPerSecond;

    /// <summary>Columns across between the rows of a grove grown by several casters, in tree-grid squares (so a square's gap between rows).</summary>
    public const int GroveRowStep = 2;

    /// <summary>Most casters that join one group spell.</summary>
    public const int MaxGroup = 3;
    /// <summary>Columns each caster beyond the first adds to an earth wall's length.</summary>
    public const int WallPerHelper = 4;
    /// <summary>
    /// Mana each caster pays to cast the spell, from its player's pool (see <see cref="Economy.PlayerEconomy.Mana"/>):
    /// a group spell costs this for each caster in it. Mana is channelled from crystal at a shrine.
    /// </summary>
    public static int ManaCost(Spell spell) => spell switch
    {
        Spell.IceBridge => 25,
        Spell.Chasm => 30,
        _ => 20, // Earth Wall, Grow Forest, Flood
    };

    /// <summary>Columns each caster beyond the first adds to an ice bridge's width (one on each side).</summary>
    public const int IceWidthPerHelper = 2;

    /// <summary>Casters that count for a group spell of <paramref name="casters"/>: 1 to <see cref="MaxGroup"/>.</summary>
    public static int GroupSize(int casters) => Math.Clamp(casters, 1, MaxGroup);

    /// <summary>Most columns along its line an earth wall raised by <paramref name="casters"/> together covers.</summary>
    public static int WallLength(int casters) => MaxLength + WallPerHelper * (GroupSize(casters) - 1);

    /// <summary>Columns thick an earth wall raised by <paramref name="casters"/> together is: one per caster.</summary>
    public static int WallThickness(int casters) => GroupSize(casters);

    /// <summary>Columns across an ice bridge frozen by <paramref name="casters"/> together.</summary>
    public static int IceWidthFor(int casters) => IceWidth + IceWidthPerHelper * (GroupSize(casters) - 1);

    private readonly Simulation _sim;
    // Casters (unit id) and the tick each can cast again; sorted, so the hash is the same everywhere.
    private readonly SortedDictionary<int, long> _ready = new();
    // Casters walking into range of a line to raise a wall on it, in the order they were told.
    private readonly List<Pending> _pending = new();
    private readonly List<EarthWall> _walls = new();
    private readonly List<IceBridge> _ice = new();
    private readonly List<Chasm> _chasms = new();
    private readonly List<FloodPool> _floods = new();

    private sealed class Pending
    {
        public int Id;
        // The group it casts with: the id of the group's first caster.
        public int Group;
        // In range, waiting for the rest of its group.
        public bool Waiting;
        public Spell Spell;
        public int X1, Z1, X2, Z2;
        // Where it walks to: the line's middle.
        public int GoX, GoY, GoZ;
    }

    public SpellSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;
    private VoxelWorld World => _sim.World;

    /// <summary>Earth walls standing now, oldest first.</summary>
    public IReadOnlyList<EarthWall> Walls => _walls;

    /// <summary>Ice bridges holding now, oldest first.</summary>
    public IReadOnlyList<IceBridge> IceBridges => _ice;

    /// <summary>Chasms open now, oldest first.</summary>
    public IReadOnlyList<Chasm> Chasms => _chasms;

    /// <summary>Flooded ground under water now, oldest first.</summary>
    public IReadOnlyList<FloodPool> Floods => _floods;

    /// <summary>The tick of the last ground flooded, or -1.</summary>
    public long LastFlood { get; private set; } = -1;

    /// <summary>Unit i's type can flood the ground.</summary>
    public bool HasFlood(int i) => i >= 0 && _sim.Content.Units[U.Def[i]].Flood;

    /// <summary>The tick of the last chasm opened, or -1.</summary>
    public long LastChasm { get; private set; } = -1;

    /// <summary>The tick of the last earth wall raised, or -1 (for drawing it going up).</summary>
    public long LastCast { get; private set; } = -1;

    /// <summary>The tick of the last ice bridge frozen, or -1.</summary>
    public long LastFreeze { get; private set; } = -1;

    /// <summary>Unit i's type can raise earth walls.</summary>
    public bool HasEarthWall(int i) => i >= 0 && _sim.Content.Units[U.Def[i]].EarthWall;

    /// <summary>Unit i's type can freeze ice bridges.</summary>
    public bool HasIceBridge(int i) => i >= 0 && _sim.Content.Units[U.Def[i]].IceBridge;

    /// <summary>Unit i's type can open chasms.</summary>
    public bool HasChasm(int i) => i >= 0 && _sim.Content.Units[U.Def[i]].Chasm;

    /// <summary>Unit i's type can grow forests.</summary>
    public bool HasGrowForest(int i) => i >= 0 && _sim.Content.Units[U.Def[i]].GrowForest;

    /// <summary>The tick of the last grove grown, or -1.</summary>
    public long LastGrove { get; private set; } = -1;

    /// <summary>Trees grown by the spell this match.</summary>
    public int GroveTrees { get; private set; }

    /// <summary>Unit i's type has the spell.</summary>
    public bool Has(int i, Spell spell) => spell switch
    {
        Spell.GrowForest => HasGrowForest(i),
        Spell.IceBridge => HasIceBridge(i),
        Spell.Chasm => HasChasm(i),
        Spell.Flood => HasFlood(i),
        _ => HasEarthWall(i),
    };

    /// <summary>
    /// Ticks unit i waits after casting a spell now: <see cref="CooldownTicks"/>, cut near a hero that quickens
    /// the spells (see <see cref="UnitDef.Quicken"/>).
    /// </summary>
    public int WaitAfterSpell(int i) => CooldownTicks * 100 / (100 + _sim.Combat.QuickenOf(i));

    /// <summary>The tick unit i can next cast a spell (now or earlier if it is ready).</summary>
    public long ReadyAt(int i) => i >= 0 && _ready.TryGetValue(U.Id[i], out long t) ? t : 0;

    /// <summary>Unit i can raise an earth wall now: it has the spell, is not on its cooldown, and is not running or beaten.</summary>
    public bool CanCast(int i) => CanCast(i, Spell.EarthWall);

    /// <summary>Unit i can cast the spell now: it has it, is not waiting after its last spell, and is not running or beaten.</summary>
    public bool CanCast(int i, Spell spell) =>
        Has(i, spell) && _sim.Tick >= ReadyAt(i) && U.Rout[i] == 0 && !U.Subdued[i] && U.Owner[i] != Simulation.WildPlayer;

    /// <summary>The ice bridge is in its last <see cref="CrackTicks"/>: it shows cracks before it thaws.</summary>
    public bool Cracking(IceBridge ice) => _sim.Tick >= ice.Thaws - CrackTicks;

    /// <summary>Unit (id) is walking into range to raise a wall.</summary>
    public bool Casting(int id)
    {
        foreach (var p in _pending)
            if (p.Id == id) return true;
        return false;
    }

    /// <summary>
    /// The columns an earth wall from (x1, z1) to (x2, z2) covers, raised by <paramref name="casters"/> together:
    /// the line a wall is laid along, at most <see cref="WallLength"/> columns, and as many columns thick as
    /// <see cref="WallThickness"/> (the line, then one on each side in turn, across the line's longer axis). Each
    /// column has its ground level and whether earth can rise there. The game previews the same plan.
    /// </summary>
    public void Plan(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters = 1) =>
        Line(x1, z1, x2, z2, columns, casters, Room);

    /// <summary>
    /// The columns a chasm from (x1, z1) to (x2, z2) opens, by <paramref name="casters"/> together: the same
    /// columns as an earth wall (<see cref="Plan"/>). Each has its ground level and whether the ground there
    /// opens: natural ground (not a building's, not a tree's trunk) down to <see cref="ChasmDepth"/> under it,
    /// with no water or ice on or beside it, no building or city-state's town in the column. Units may stand on
    /// it: they fall in. The game previews the same plan.
    /// </summary>
    public void PlanChasm(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters = 1) =>
        Line(x1, z1, x2, z2, columns, casters, ChasmRoom);

    /// <summary>
    /// The columns a flood from (x1, z1) to (x2, z2) takes, by <paramref name="casters"/> together: the same columns as
    /// an earth wall (<see cref="Plan"/>). Each has its ground level (where units stand now) and whether its top block
    /// turns to water (see <see cref="FloodRoom"/>). The game previews the same plan.
    /// </summary>
    public void PlanFlood(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters = 1) =>
        Line(x1, z1, x2, z2, columns, casters, FloodRoom);

    /// <summary>
    /// The top block of column (x, z), under ground level g, can flood: soft natural ground (grass, soil, sand, mud,
    /// gloom moss, not stone, a road or a building's) with ground to hold the water under it, nothing but air or
    /// leaves over it, no building or city-state's town in the column, and no open air beside it at its level (so the
    /// water stays in the pool).
    /// </summary>
    private bool FloodRoom(int x, int z, int g)
    {
        var w = World;
        if (g < 3 || x < 1 || z < 1 || x > w.SizeX - 2 || z > w.SizeZ - 2) return false;
        if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) return false;
        if (!Soaks(w.Get(x, g - 1, z)) || !BlockInfo.CanStandOn(w.Get(x, g - 2, z))) return false;
        if (!Fits(w.Get(x, g, z))) return false;
        if (HazardSystem.IsHazard(w, x, g, z)) return false;
        foreach (var (dx, dz) in Around)
        {
            var side = w.Get(x + dx, g - 1, z + dz);
            if (side != BlockType.Water && !BlockInfo.CanStandOn(side)) return false;
        }
        return true;
    }

    /// <summary>Ground that floods: soft natural ground, as wet weather turns to mud (see <see cref="Conditions.Soft"/>), and sand.</summary>
    private static bool Soaks(BlockType b) => Conditions.Soft(b) || b == BlockType.Sand;

    /// <summary>
    /// The trees a grove from (x1, z1) to (x2, z2), grown by <paramref name="casters"/> together, would have: the
    /// squares of the tree grid (see <see cref="Trees.Footprint"/>: one column, or 2 by 2 on the default map) the
    /// line passes through, at most <see cref="WallLength"/> columns of it, every other one taking a tree. Each
    /// caster beyond the first adds a row beside it, <see cref="GroveRowStep"/> squares across (one side, then the
    /// other), its trees on the squares between the first row's, so the grove is staggered. Every column of each
    /// tree's trunk square goes into <paramref name="columns"/>, with its ground level (where units stand) and whether the tree grows
    /// (see <see cref="GroveRoom"/>; a square grows all or nothing). The game previews the same plan.
    /// </summary>
    public void PlanGrove(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters = 1)
    {
        columns.Clear();
        var w = World;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale), length = WallLength(casters), n = 0;
        bool alongX = Math.Abs(x2 - x1) >= Math.Abs(z2 - z1);
        var squares = new List<(int X, int Z)>();
        foreach (var (lx, lz) in Economy.EconomySystem.WallLine(x1, z1, x2, z2))
        {
            if (n++ == length) break;
            var (sx, sz, _) = Trees.Footprint(w, lx, lz);
            if (!squares.Contains((sx, sz))) squares.Add((sx, sz));
        }
        var seen = new HashSet<long>();
        for (int r = 0; r < WallThickness(casters); r++)
        {
            int off = Side(r) * GroveRowStep * s;
            for (int k = r % 2; k < squares.Count; k += 2)
            {
                int x0 = alongX ? squares[k].X : squares[k].X + off, z0 = alongX ? squares[k].Z + off : squares[k].Z;
                if (!seen.Add(((long)x0 << 32) | (uint)z0)) continue;
                bool room = GroveRoom(x0, z0, s);
                for (int dz = 0; dz < s; dz++)
                for (int dx = 0; dx < s; dx++)
                {
                    int x = x0 + dx, z = z0 + dz;
                    columns.Add((x, z, w.InBounds(x, 1, z) ? Walk.GroundLevel(w, x, z) : -1, room));
                }
            }
        }
    }

    /// <summary>
    /// A tree's s-by-s trunk square at (x, z) can grow: every column natural ground (earth, sand, stone, ore; not
    /// a trunk, building, water or ice) at one level g, with air or leaves over it for a unit's height, no building
    /// or city-state's town on it, no hazard, nobody standing on it, and room for the tree under the top of the world.
    /// </summary>
    private bool GroveRoom(int x, int z, int s)
    {
        var w = World;
        if (x < 1 || z < 1 || x + s > w.SizeX - 1 || z + s > w.SizeZ - 1) return false;
        int level = Walk.GroundLevel(w, x, z) - 1;
        if (level < 1 || level + 7 * s + 4 >= w.SizeY) return false;
        for (int cz = z; cz < z + s; cz++)
        for (int cx = x; cx < x + s; cx++)
        {
            if (Walk.GroundLevel(w, cx, cz) - 1 != level || !Opens(w.Get(cx, level, cz))) return false;
            for (int y = level + 1; y <= level + Walk.Clearance; y++)
                if (w.Get(cx, y, cz) is var b && b != BlockType.Air && !BlockInfo.IsLeaves(b)) return false;
            if (HazardSystem.IsHazard(w, cx, level + 1, cz)) return false;
            if (_sim.Buildings.AtColumn(cx, cz) != null) return false;
        }
        if (_sim.Cities.Crowds(x, z, x + s - 1, z + s - 1)) return false;
        var u = U;
        Fix64 lo = Fix64.FromInt(x) - Fix64.FromRatio(1, 4), hi = Fix64.FromInt(x + s) + Fix64.FromRatio(1, 4);
        Fix64 loZ = Fix64.FromInt(z) - Fix64.FromRatio(1, 4), hiZ = Fix64.FromInt(z + s) + Fix64.FromRatio(1, 4);
        for (int i = 0; i < u.Count; i++)
            if (u.X[i] > lo && u.X[i] < hi && u.Z[i] > loZ && u.Z[i] < hiZ && u.Y[i] >= level - 1 && u.Y[i] <= level + 1 + Walk.Clearance)
                return false;
        return true;
    }

    private void Line(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters,
        Func<int, int, int, bool> room)
    {
        columns.Clear();
        int length = WallLength(casters), thick = WallThickness(casters), n = 0;
        bool alongX = Math.Abs(x2 - x1) >= Math.Abs(z2 - z1);
        var seen = new HashSet<long>();
        foreach (var (lx, lz) in Economy.EconomySystem.WallLine(x1, z1, x2, z2))
        {
            if (n++ == length) break;
            for (int s = 0; s < thick; s++)
            {
                int side = Side(s);
                int x = alongX ? lx : lx + side, z = alongX ? lz + side : lz;
                if (!seen.Add(((long)x << 32) | (uint)z)) continue;
                int g = World.InBounds(x, 1, z) ? Walk.GroundLevel(World, x, z) : -1;
                columns.Add((x, z, g, room(x, z, g)));
            }
        }
    }

    /// <summary>The s-th row of a spell across its line: the line itself, then one side, then the other, and so on out.</summary>
    private static int Side(int s) => s == 0 ? 0 : s % 2 == 1 ? -(s + 1) / 2 : s / 2;

    private bool Room(int x, int z, int g)
    {
        var w = World;
        if (g < 1 || x < 1 || z < 1 || x > w.SizeX - 2 || z > w.SizeZ - 2 || g + Height >= w.SizeY) return false;
        if (w.Get(x, g - 1, z) is BlockType.Water or BlockType.Ice || w.Get(x, g, z) == BlockType.Water) return false;
        if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) return false;
        if (!Fits(w.Get(x, g, z))) return false;
        // Nobody standing in (or right at the edge of) the column, from the ground to the wall's top.
        var u = U;
        Fix64 lo = Fix64.FromInt(x) - Fix64.FromRatio(1, 4), hi = Fix64.FromInt(x + 1) + Fix64.FromRatio(1, 4);
        Fix64 loZ = Fix64.FromInt(z) - Fix64.FromRatio(1, 4), hiZ = Fix64.FromInt(z + 1) + Fix64.FromRatio(1, 4);
        for (int i = 0; i < u.Count; i++)
            if (u.X[i] > lo && u.X[i] < hi && u.Z[i] > loZ && u.Z[i] < hiZ && u.Y[i] >= g - 1 && u.Y[i] <= g + Height)
                return false;
        return true;
    }

    private static bool Fits(BlockType b) => b == BlockType.Air || BlockInfo.IsLeaves(b);

    private bool ChasmRoom(int x, int z, int g)
    {
        var w = World;
        if (g - ChasmDepth < 1 || x < 1 || z < 1 || x > w.SizeX - 2 || z > w.SizeZ - 2) return false;
        if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) return false;
        for (int y = g - ChasmDepth; y < g; y++)
            if (!Opens(w.Get(x, y, z))) return false;
        // No water or ice on the ground or around the pit: a chasm is not a channel from the river.
        for (int y = g - ChasmDepth; y <= g; y++)
        {
            if (w.Get(x, y, z) is BlockType.Water or BlockType.Ice) return false;
            foreach (var (dx, dz) in Around)
                if (w.Get(x + dx, y, z + dz) is BlockType.Water or BlockType.Ice) return false;
        }
        return true;
    }

    private static readonly (int X, int Z)[] Around = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>Natural ground a chasm opens through: earth, sand, stone, ore and rubble, but no trunk or building.</summary>
    private static bool Opens(BlockType b) => BlockInfo.CanFall(b) && !BlockInfo.IsBuilt(b);

    /// <summary>
    /// Plans an ice bridge from column (x1, z1) to (x2, z2), frozen by <paramref name="casters"/> together, into
    /// <paramref name="columns"/>, as the bridge tool plans a deck: both ends must be ground to stand on, at most
    /// a climb apart, and the ice runs level at the higher end's standing level, one block under it. It covers the
    /// line (at most <see cref="IceLength"/> columns that need ice) and columns on each side (across the line's
    /// longer axis), <see cref="IceWidthFor"/> in all: a column gets ice
    /// where its ground is lower than the deck. Each column has the level units would stand at on the ice and
    /// whether ice forms there (open air or water where the ice goes and above it, no building or city-state's
    /// town). Returns that level, or -1 (and no columns) if the ends are not ground, too far apart in height, or
    /// no column of the line has water under it: the ice is frozen out of water. The game previews the same plan.
    /// </summary>
    public int PlanIce(int x1, int z1, int x2, int z2, List<(int X, int Z, int Y, bool Room)> columns, int casters = 1)
    {
        columns.Clear();
        var w = World;
        if (!w.InBounds(x1, 1, z1) || !w.InBounds(x2, 1, z2)) return -1;
        int a = Walk.GroundLevel(w, x1, z1), b = Walk.GroundLevel(w, x2, z2);
        if (a < 0 || b < 0 || Math.Abs(a - b) > Walk.MaxClimb) return -1;
        int stand = Math.Max(a, b), deckY = stand - 1;
        if (stand + Walk.Clearance > w.SizeY - 1) return -1;
        bool alongX = Math.Abs(x2 - x1) >= Math.Abs(z2 - z1);
        var seen = new HashSet<long>();
        bool water = false;
        int n = 0;
        foreach (var (lx, lz) in Economy.EconomySystem.WallLine(x1, z1, x2, z2))
        {
            if (!Needs(lx, lz, stand)) continue;
            if (n++ == IceLength) break;
            if (OverWater(lx, lz, deckY)) water = true;
            for (int s = 0, width = IceWidthFor(casters); s < width; s++)
            {
                int side = Side(s);
                int x = alongX ? lx : lx + side, z = alongX ? lz + side : lz;
                if (!seen.Add(((long)x << 32) | (uint)z) || !Needs(x, z, stand)) continue;
                columns.Add((x, z, stand, IceRoom(x, z, deckY)));
            }
        }
        if (!water)
        {
            columns.Clear();
            return -1;
        }
        return stand;
    }

    /// <summary>Column (x, z) needs ice to walk across at <paramref name="stand"/>: its ground is lower.</summary>
    private bool Needs(int x, int z, int stand) => World.InBounds(x, 1, z) && Walk.GroundLevel(World, x, z) < stand;

    /// <summary>Column (x, z) has water at or below <paramref name="deckY"/> with open air or water above it.</summary>
    private bool OverWater(int x, int z, int deckY)
    {
        var w = World;
        for (int y = deckY; y >= 1; y--)
        {
            var b = w.Get(x, y, z);
            if (b == BlockType.Water) return true;
            if (b != BlockType.Air) return false;
        }
        return false;
    }

    private bool IceRoom(int x, int z, int deckY)
    {
        var w = World;
        if (x < 1 || z < 1 || x > w.SizeX - 2 || z > w.SizeZ - 2) return false;
        if (_sim.Buildings.AtColumn(x, z) != null || _sim.Cities.Crowds(x, z, x, z)) return false;
        if (w.Get(x, deckY, z) is not (BlockType.Air or BlockType.Water) && !BlockInfo.IsLeaves(w.Get(x, deckY, z))) return false;
        for (int y = deckY + 1; y <= deckY + Walk.Clearance; y++)
            if (w.Get(x, y, z) is var r && r != BlockType.Air && !BlockInfo.IsLeaves(r)) return false;
        return true;
    }

    /// <summary>
    /// The player's units that can raise an earth wall now (up to <see cref="MaxGroup"/>, ones already in range
    /// first) raise it together on the command's line, walking into range first where they are not.
    /// </summary>
    internal void Apply(EarthWallCommand c) => Order(c, Spell.EarthWall, c.X1, c.Z1, c.X2, c.Z2);

    /// <summary>
    /// The player's units that can freeze an ice bridge now (up to <see cref="MaxGroup"/>, ones already in range
    /// first) freeze the water along the command's line together, walking into range first where they are not.
    /// </summary>
    internal void Apply(IceBridgeCommand c) => Order(c, Spell.IceBridge, c.X1, c.Z1, c.X2, c.Z2);

    /// <summary>
    /// The player's units that can open a chasm now (up to <see cref="MaxGroup"/>, ones already in range first)
    /// open it together along the command's line, walking into range first where they are not.
    /// </summary>
    internal void Apply(ChasmCommand c) => Order(c, Spell.Chasm, c.X1, c.Z1, c.X2, c.Z2);

    /// <summary>
    /// The player's units that can grow a forest now (up to <see cref="MaxGroup"/>, ones already in range first)
    /// grow it together along the command's line, walking into range first where they are not.
    /// </summary>
    internal void Apply(GrowForestCommand c) => Order(c, Spell.GrowForest, c.X1, c.Z1, c.X2, c.Z2);

    /// <summary>
    /// The player's units that can flood the ground now (up to <see cref="MaxGroup"/>, ones already in range first)
    /// flood it together along the command's line, walking into range first where they are not.
    /// </summary>
    internal void Apply(FloodCommand c) => Order(c, Spell.Flood, c.X1, c.Z1, c.X2, c.Z2);

    private void Order(UnitsCommand c, Spell spell, int x1, int z1, int x2, int z2)
    {
        int mx = (x1 + x2) / 2, mz = (z1 + z2) / 2;
        var near = new List<int>();
        var far = new List<int>();
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanCast(i, spell) || Casting(U.Id[i])) continue;
            (InRange(i, mx, mz) ? near : far).Add(i);
        }
        var group = new List<int>(near);
        group.AddRange(far);
        // As many casters as the player has mana for, up to a full group.
        int afford = Math.Min(MaxGroup, _sim.Economy.Player(c.PlayerId).Mana / ManaCost(spell));
        if (group.Count > afford) group.RemoveRange(afford, group.Count - afford);
        if (group.Count == 0) return;
        if (far.Count == 0 || group.Count == near.Count)
        {
            foreach (int i in group) U.Order[i] = UnitOrder.Idle;
            Cast(group, spell, x1, z1, x2, z2);
            return;
        }
        if (!World.InBounds(mx, 1, mz)) return;
        // Walk to the line's middle, or (over water) to the nearest ground beside it.
        int gy = Walk.GroundLevel(World, mx, mz), gx = mx, gz = mz;
        if ((gy < 0 || World.Get(mx, gy, mz) == BlockType.Water) && !Shore(mx, mz, out gx, out gy, out gz)) return;
        int lead = U.Id[group[0]];
        foreach (int i in group)
        {
            bool waiting = InRange(i, mx, mz);
            U.ClearJob(i);
            U.ClearCombat(i);
            U.ClearFormation(i);
            if (waiting) U.Order[i] = UnitOrder.Idle;
            _pending.Add(new Pending
            {
                Id = U.Id[i], Group = lead, Waiting = waiting, Spell = spell, X1 = x1, Z1 = z1, X2 = x2, Z2 = z2,
                GoX = gx, GoY = gy, GoZ = gz,
            });
            if (!waiting) _sim.SendUnit(i, gx, gz, gy);
        }
    }

    /// <summary>The nearest column to (x, z), within cast range, with ground to stand on out of the water.</summary>
    private bool Shore(int x, int z, out int sx, out int sy, out int sz)
    {
        var w = World;
        for (int r = 1; r < CastRange; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r || !w.InBounds(x + dx, 1, z + dz)) continue;
            int g = Walk.GroundLevel(w, x + dx, z + dz);
            if (g < 1 || w.Get(x + dx, g, z + dz) == BlockType.Water) continue;
            (sx, sy, sz) = (x + dx, g, z + dz);
            return true;
        }
        (sx, sy, sz) = (x, -1, z);
        return false;
    }

    /// <summary>The player's units among the command's stop walking to (or waiting to) cast (they were given another order).</summary>
    internal void Release(UnitsCommand c)
    {
        if (_pending.Count == 0) return;
        foreach (int i in _sim.OwnedUnits(c))
            _pending.RemoveAll(p => p.Id == U.Id[i]);
    }

    private bool InRange(int i, int x, int z)
    {
        var u = U;
        Fix64 dx = u.X[i] - (Fix64.FromInt(x) + Fix64.Half), dz = u.Z[i] - (Fix64.FromInt(z) + Fix64.Half);
        Fix64 r = Fix64.FromInt(CastRange);
        return dx * dx + dz * dz <= r * r;
    }

    /// <summary>The casters (unit indices, the first leading) cast the spell together; each then waits.</summary>
    private void Cast(List<int> casters, Spell spell, int x1, int z1, int x2, int z2)
    {
        // Each caster pays its mana; those the pool no longer covers (it was spent while they walked) drop out.
        int owner = U.Owner[casters[0]], cost = ManaCost(spell);
        int afford = _sim.Economy.Player(owner).Mana / cost;
        if (afford <= 0) return;
        if (casters.Count > afford) casters.RemoveRange(afford, casters.Count - afford);
        int i = casters[0], n = casters.Count;
        // A plan that spans nothing (no ground at its ends, no water between) freezes nothing and costs nothing.
        if (spell == Spell.IceBridge && !Freeze(i, n, x1, z1, x2, z2)) return;
        if (spell == Spell.Chasm && !Open(i, n, x1, z1, x2, z2)) return;
        if (spell == Spell.GrowForest && !Grow(i, n, x1, z1, x2, z2)) return;
        if (spell == Spell.Flood && !Drown(i, n, x1, z1, x2, z2)) return;
        if (spell == Spell.EarthWall) Raise(i, n, x1, z1, x2, z2);
        _sim.Economy.SpendMana(owner, cost * n);
        // A caster near a hero that quickens the spells (as it stood when the tick began) waits less.
        foreach (int k in casters) _ready[U.Id[k]] = _sim.Tick + WaitAfterSpell(k);
    }

    private void Raise(int i, int casters, int x1, int z1, int x2, int z2)
    {
        var w = World;
        var wall = new EarthWall { Owner = U.Owner[i], Raised = _sim.Tick, Crumbles = _sim.Tick + LastsTicks };
        var plan = new List<(int X, int Z, int Y, bool Room)>();
        Plan(x1, z1, x2, z2, plan, casters);
        foreach (var (x, z, g, room) in plan)
        {
            if (!room) continue;
            for (int y = g; y < g + Height && Fits(w.Get(x, y, z)); y++)
            {
                w.Set(x, y, z, y == g + Height - 1 ? BlockType.Grass : BlockType.Soil);
                wall.Blocks.Add((x, y, z));
            }
        }
        LastCast = _sim.Tick;
        if (wall.Blocks.Count > 0) _walls.Add(wall);
    }

    private readonly List<(int X, int Z, int Y, bool Room)> _icePlan = new();

    /// <summary>
    /// A full-grown tree springs up on each square of the grove's plan with room (broad-leaved, its trunk 4 or 5
    /// tall and its crown a hash of the square, as a forester's grown sapling); leaves in the way are pushed aside.
    /// False (nothing grows, nothing is spent) if no square has room.
    /// </summary>
    private bool Grow(int i, int casters, int x1, int z1, int x2, int z2)
    {
        var w = World;
        int owner = U.Owner[i];
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale), grown = 0;
        PlanGrove(x1, z1, x2, z2, _icePlan, casters);
        for (int k = 0; k < _icePlan.Count; k += s * s)
        {
            var (x, z, stand, room) = _icePlan[k];
            if (!room) continue;
            int g = stand - 1; // the ground block the tree stands on
            WatchTree(x, g, z);
            for (int dz = 0; dz < s; dz++)
            for (int dx = 0; dx < s; dx++)
            for (int y = g + 1; y <= g + Walk.Clearance; y++)
                if (BlockInfo.IsLeaves(w.Get(x + dx, y, z + dz))) w.Set(x + dx, y, z + dz, BlockType.Air);
            uint h = DeterministicRandom.Hash(x, z, _sim.Seed + 34);
            if (!Trees.Grow(w, x, g, z, 4 + (int)(h & 1), (int)(h >> 1 & 3), TreeKind.Broadleaf, _sim.Seed)) continue;
            grown++;
            NoteTree(x, g, z, Sprout.Grove, owner);
        }
        if (grown == 0) return false;
        GroveTrees += grown;
        LastGrove = _sim.Tick;
        return true;
    }

    /// <summary>
    /// A full-grown broadleaf tree springs up on the tree-grid square that holds column (x, z), if the square has
    /// room for one (<see cref="GroveRoom"/>): where a fallen treant lay (see <c>CombatSystem.Treants.cs</c>). False
    /// if nothing grew.
    /// </summary>
    internal bool GrowTreeAt(int x, int z)
    {
        var w = World;
        if (!w.InBounds(x, 1, z)) return false;
        int s = Math.Clamp(w.TreeScale, 1, Trees.MaxScale);
        var (x0, z0, _) = Trees.Footprint(w, x, z);
        if (!GroveRoom(x0, z0, s)) return false;
        int g = Walk.GroundLevel(w, x0, z0) - 1; // the ground block the tree stands on
        WatchTree(x0, g, z0);
        for (int dz = 0; dz < s; dz++)
        for (int dx = 0; dx < s; dx++)
        for (int y = g + 1; y <= g + Walk.Clearance; y++)
            if (BlockInfo.IsLeaves(w.Get(x0 + dx, y, z0 + dz))) w.Set(x0 + dx, y, z0 + dz, BlockType.Air);
        uint h = DeterministicRandom.Hash(x0, z0, _sim.Seed + 35);
        if (!Trees.Grow(w, x0, g, z0, 4 + (int)(h & 1), (int)(h >> 1 & 3), TreeKind.Broadleaf, _sim.Seed)) return false;
        NoteTree(x0, g, z0, Sprout.Wild, -1);
        return true;
    }

    /// <summary>
    /// The ground of each column of the plan with room opens <see cref="ChasmDepth"/> deep, top down. Units
    /// standing on it fall in and take <see cref="FallDamage"/>. False (nothing opens, nothing is spent) if no
    /// column has room.
    /// </summary>
    private bool Open(int i, int casters, int x1, int z1, int x2, int z2) => OpenChasm(U.Owner[i], casters, x1, z1, x2, z2);

    /// <summary>
    /// A chasm of <paramref name="owner"/>'s opens along the line, as a group spell of <paramref name="casters"/> opens one (the
    /// Dwarves' Crack the Earth, <see cref="PowerSystem"/>, opens three at once). False if no column has room.
    /// </summary>
    internal bool OpenChasm(int owner, int casters, int x1, int z1, int x2, int z2)
    {
        var w = World;
        PlanChasm(x1, z1, x2, z2, _icePlan, casters);
        var chasm = new Chasm { Owner = owner, Opened = _sim.Tick, Closes = _sim.Tick + ChasmLastsTicks };
        var opened = new HashSet<long>();
        foreach (var (x, z, g, room) in _icePlan)
        {
            if (!room) continue;
            for (int y = g - 1; y >= g - ChasmDepth; y--)
            {
                chasm.Blocks.Add((x, y, z));
                chasm.Was.Add(w.Get(x, y, z));
                w.Set(x, y, z, BlockType.Air);
            }
            opened.Add(((long)z << 20) | (long)x);
        }
        if (chasm.Blocks.Count == 0) return false;
        LastChasm = _sim.Tick;
        _chasms.Add(chasm);
        // Whoever stood on the ground that opened falls in (they drop with the movement's falling, tick by tick).
        var u = U;
        for (int k = 0; k < u.Count; k++)
        {
            int x = u.X[k].FloorToInt(), z = u.Z[k].FloorToInt();
            if (opened.Contains(((long)z << 20) | (long)x) && !Walk.CanStand(w, x, u.Y[k], z)) _sim.Combat.Crush(k, FallDamage);
        }
        return true;
    }

    /// <summary>
    /// The top block of each column of the flood's plan with room turns to water. Units standing there sink into it
    /// and wade. False (nothing floods, nothing is spent) if no column has room.
    /// </summary>
    private bool Drown(int i, int casters, int x1, int z1, int x2, int z2)
    {
        var w = World;
        PlanFlood(x1, z1, x2, z2, _icePlan, casters);
        var pool = new FloodPool { Owner = U.Owner[i], Flooded = _sim.Tick, Drains = _sim.Tick + FloodLastsTicks };
        foreach (var (x, z, g, room) in _icePlan)
        {
            if (!room) continue;
            pool.Blocks.Add((x, g - 1, z));
            pool.Was.Add(w.Get(x, g - 1, z));
        }
        if (pool.Blocks.Count == 0) return false;
        var flooded = new HashSet<long>();
        foreach (var (x, y, z) in pool.Blocks)
        {
            w.Set(x, y, z, BlockType.Water);
            flooded.Add(((long)z << 20) | (long)x);
        }
        LastFlood = _sim.Tick;
        _floods.Add(pool);
        // Whoever stood there sinks in, its feet in the water.
        var u = U;
        for (int k = 0; k < u.Count; k++)
        {
            int x = u.X[k].FloorToInt(), z = u.Z[k].FloorToInt(), y = u.Y[k];
            if (flooded.Contains(((long)z << 20) | (long)x) && w.Get(x, y - 1, z) == BlockType.Water && Walk.CanStand(w, x, y - 1, z)) u.Y[k] = y - 1;
        }
        return true;
    }

    /// <summary>True if the top block of column (x, z) is soft natural ground (what floods: grass, soil, sand, mud, gloom moss).</summary>
    internal bool SoftGround(int x, int z)
    {
        var w = World;
        if (!w.InBounds(x, 1, z)) return false;
        int g = Walk.GroundLevel(w, x, z);
        return g >= 1 && Soaks(w.Get(x, g - 1, z));
    }

    /// <summary>
    /// The swamp rises (the Reptilians' power, <see cref="PowerSystem"/>): every column within <paramref name="radius"/> of
    /// (x, z) that floods (<see cref="FloodRoom"/>) turns to water for <paramref name="ticks"/>, and whoever stands there sinks
    /// into it. The columns flooded go into <paramref name="flooded"/>; false if none did.
    /// </summary>
    internal bool FloodArea(int owner, int x, int z, int radius, int ticks, HashSet<long> flooded)
    {
        var w = World;
        var pool = new FloodPool { Owner = owner, Flooded = _sim.Tick, Drains = _sim.Tick + Math.Max(1, ticks) };
        var cols = new List<(int X, int Z, int G)>();
        for (int dz = -radius; dz <= radius; dz++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (dx * dx + dz * dz > radius * radius || !w.InBounds(x + dx, 1, z + dz)) continue;
            int g = Walk.GroundLevel(w, x + dx, z + dz);
            if (FloodRoom(x + dx, z + dz, g)) cols.Add((x + dx, z + dz, g));
        }
        foreach (var (cx, cz, g) in cols)
        {
            pool.Blocks.Add((cx, g - 1, cz));
            pool.Was.Add(w.Get(cx, g - 1, cz));
        }
        if (pool.Blocks.Count == 0) return false;
        foreach (var (bx, by, bz) in pool.Blocks)
        {
            w.Set(bx, by, bz, BlockType.Water);
            flooded.Add(((long)bz << 20) | (long)bx);
        }
        LastFlood = _sim.Tick;
        _floods.Add(pool);
        var u = U;
        for (int k = 0; k < u.Count; k++)
        {
            int ux = u.X[k].FloorToInt(), uz = u.Z[k].FloorToInt(), y = u.Y[k];
            if (flooded.Contains(((long)uz << 20) | (long)ux) && w.Get(ux, y - 1, uz) == BlockType.Water && Walk.CanStand(w, ux, y - 1, uz)) u.Y[k] = y - 1;
        }
        return true;
    }

    /// <summary>
    /// The flood drains: each block of it still water comes back as the ground it was, and whoever stands in it is
    /// lifted onto the ground.
    /// </summary>
    private void Drain(FloodPool pool)
    {
        var w = World;
        var drained = new HashSet<long>();
        for (int k = 0; k < pool.Blocks.Count; k++)
        {
            var (x, y, z) = pool.Blocks[k];
            if (w.Get(x, y, z) != BlockType.Water) continue;
            w.Set(x, y, z, pool.Was[k]);
            drained.Add(((long)z << 20) | (long)x);
        }
        if (drained.Count == 0) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            if (!drained.Contains(((long)z << 20) | (long)x) || Walk.CanStand(w, x, y, z)) continue;
            for (int up = y + 1; up <= y + 1 + Walk.Clearance && up < w.SizeY - 1; up++)
                if (Walk.CanStand(w, x, up, z))
                {
                    u.Y[i] = up;
                    break;
                }
        }
    }

    /// <summary>
    /// The ground closes over the chasm as it was: each block it took out that is open again (air, or water that
    /// ran in) comes back, bottom up; ground that fell in stays. Units in it are lifted out onto the ground over them,
    /// however deep they are.
    /// </summary>
    private void Close(Chasm chasm)
    {
        var w = World;
        var closed = new HashSet<long>();
        for (int k = chasm.Blocks.Count - 1; k >= 0; k--)
        {
            var (x, y, z) = chasm.Blocks[k];
            if (w.Get(x, y, z) is not (BlockType.Air or BlockType.Water)) continue;
            if (_sim.Buildings.At(x, y, z) != null) continue;
            w.Set(x, y, z, chasm.Was[k]);
            closed.Add(((long)z << 20) | (long)x);
        }
        if (closed.Count == 0) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
            if (!closed.Contains(((long)z << 20) | (long)x) || Walk.CanStand(w, x, y, z)) continue;
            // All the way up: under chasms opened one in another's floor (and closed oldest first), the ground
            // over the deepest has closed already, and a lift of one chasm's depth left them in the rock (issue #614).
            for (int up = y + 1; up < w.SizeY - 1; up++)
                if (Walk.CanStand(w, x, up, z))
                {
                    u.Y[i] = up;
                    break;
                }
        }
    }

    /// <summary>Ice forms in each column of the plan with room, level with the deck; leaves in the way are pushed aside.</summary>
    private bool Freeze(int i, int casters, int x1, int z1, int x2, int z2)
    {
        var w = World;
        int stand = PlanIce(x1, z1, x2, z2, _icePlan, casters);
        if (stand < 0) return false;
        LastFreeze = _sim.Tick;
        var ice = new IceBridge { Owner = U.Owner[i], Frozen = _sim.Tick, Thaws = _sim.Tick + IceLastsTicks };
        foreach (var (x, z, _, room) in _icePlan)
        {
            if (!room) continue;
            for (int y = stand; y < stand + Walk.Clearance; y++)
                if (BlockInfo.IsLeaves(w.Get(x, y, z))) w.Set(x, y, z, BlockType.Air);
            bool wet = w.Get(x, stand - 1, z) == BlockType.Water;
            w.Set(x, stand - 1, z, BlockType.Ice);
            ice.Blocks.Add((x, stand - 1, z));
            ice.Water.Add(wet);
        }
        if (ice.Blocks.Count > 0)
        {
            _ice.Add(ice);
            FreezeWaders(ice, stand);
        }
        return true;
    }

    /// <summary>Units frozen fast in ice bridges since the match began (see <see cref="CombatSystem.Freeze"/>).</summary>
    public long FrozenIn { get; private set; }

    /// <summary>
    /// Whoever was wading where the ice has just formed (its feet in a block that is ice now) is lifted onto it; the
    /// caster's enemies are frozen fast in it (see "Elemental combos" in docs/rules.md).
    /// </summary>
    private void FreezeWaders(IceBridge ice, int stand)
    {
        var u = U;
        var frozen = new SortedSet<long>();
        foreach (var (x, y, z) in ice.Blocks) frozen.Add(Key(x, y, z));
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Aboard[t] != 0 || u.Hp[t] <= 0 || u.Y[t] != stand - 1) continue;
            if (!frozen.Contains(Key(u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt()))) continue;
            u.Y[t] = stand;
            if (_sim.Combat.Freeze(ice.Owner, t)) FrozenIn++;
        }
    }

    private readonly List<(int X, int Z, int Y, bool Room)> _trapPlan = new();

    /// <summary>
    /// For automation and the computer players: the ice bridge, from bank to bank across or along the water through one
    /// of the <paramref name="targets"/> wading (unit indices), that would freeze the most of them fast (see
    /// <see cref="CombatSystem.Freeze"/>), cast by as many of <paramref name="free"/> (caster indices) as stand within
    /// range of its middle now, at most <paramref name="most"/>. How many it would freeze (0 for none), its ends and
    /// how many casters cast it.
    /// </summary>
    public int BestFreeze(int owner, List<int> free, int most, List<int> targets, out int x1, out int z1, out int x2, out int z2, out int casters)
    {
        (x1, z1, x2, z2, casters) = (0, 0, 0, 0, 0);
        var u = U;
        var w = World;
        var combat = _sim.Combat;
        long range2 = (long)(CastRange - 1) * (CastRange - 1);
        int best = 0;
        var cols = new SortedSet<long>();
        foreach (int t in targets)
        {
            if (!combat.InWater(t) || !combat.Freezable(t) || !_sim.Truces.Hostile(owner, u.Owner[t])) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt(), feet = u.Y[t];
            for (int axis = 0; axis < 2; axis++)
            {
                int dx = axis == 0 ? 1 : 0, dz = 1 - dx;
                // The bank each way: the first column whose ground is higher than the wader's feet.
                int Bank(int sign)
                {
                    for (int n = 1; n <= IceLength; n++)
                    {
                        int x = tx + sign * dx * n, z = tz + sign * dz * n;
                        if (!w.InBounds(x, 1, z)) return -1;
                        if (Walk.GroundLevel(w, x, z) > feet) return n;
                    }
                    return -1;
                }
                int a = Bank(-1), b = Bank(1);
                if (a < 0 || b < 0 || a + b - 1 > IceLength) continue;
                int ax = tx - dx * a, az = tz - dz * a, bx = tx + dx * b, bz = tz + dz * b;
                int mx = (ax + bx) / 2, mz = (az + bz) / 2;
                int k = 0;
                foreach (int c in free)
                {
                    long ddx = u.X[c].FloorToInt() - mx, ddz = u.Z[c].FloorToInt() - mz;
                    if (ddx * ddx + ddz * ddz <= range2) k++;
                }
                k = Math.Min(k, most);
                if (k == 0) continue;
                int stand = PlanIce(ax, az, bx, bz, _trapPlan, k);
                if (stand < 0) continue;
                cols.Clear();
                foreach (var col in _trapPlan)
                    if (col.Room) cols.Add(((long)col.X << 32) | (uint)col.Z);
                int caught = 0;
                foreach (int o in targets)
                    if (u.Y[o] == stand - 1 && combat.Freezable(o) && _sim.Truces.Hostile(owner, u.Owner[o])
                        && cols.Contains(((long)u.X[o].FloorToInt() << 32) | (uint)u.Z[o].FloorToInt())) caught++;
                if (caught <= best) continue;
                (best, x1, z1, x2, z2, casters) = (caught, ax, az, bx, bz, k);
            }
        }
        return best;
    }

    private static long Key(int x, int y, int z) => ((long)y << 40) | ((long)z << 20) | (long)x;

    /// <summary>
    /// Fire landed on (x, y, z): the ice of every ice bridge within <paramref name="radius"/> columns (and 2 levels) of it
    /// melts at once, as it does when the bridge thaws, dropping whoever stands on it. How many blocks melted.
    /// </summary>
    public int MeltAround(int x, int y, int z, int radius)
    {
        var w = World;
        var melted = new HashSet<long>();
        foreach (var ice in _ice)
            for (int k = ice.Blocks.Count - 1; k >= 0; k--)
            {
                var (bx, by, bz) = ice.Blocks[k];
                if (Math.Abs(bx - x) > radius || Math.Abs(bz - z) > radius || Math.Abs(by - y) > 2) continue;
                if (w.Get(bx, by, bz) == BlockType.Ice)
                {
                    w.Set(bx, by, bz, ice.Water[k] ? BlockType.Water : BlockType.Air);
                    if (ice.Water[k]) _sim.Physics.WakeWater(bx, by, bz);
                    melted.Add(Key(bx, by, bz));
                }
                ice.Blocks.RemoveAt(k);
                ice.Water.RemoveAt(k);
            }
        _ice.RemoveAll(i => i.Blocks.Count == 0);
        if (melted.Count > 0) DropFrom(melted);
        return melted.Count;
    }

    /// <summary>
    /// After the dusk tree: casters walking into range stop and wait there (one that was given another order,
    /// stopped short or can no longer cast drops out of its group), a group whose casters are all in range casts,
    /// and walls and ice whose time is up crumble and thaw.
    /// </summary>
    public void Step()
    {
        var u = U;
        DropOldSprouts();
        for (int k = 0; k < _pending.Count; k++)
        {
            var p = _pending[k];
            int i = u.IndexOf(p.Id);
            if (i < 0 || !CanCast(i, p.Spell) || u.Target[i] != 0 || u.Job[i] != UnitJob.None)
            {
                _pending.RemoveAt(k--);
                continue;
            }
            if (p.Waiting) continue;
            bool walking = u.Order[i] == UnitOrder.Move && u.OrderX[i] == p.GoX && u.OrderZ[i] == p.GoZ;
            if (InRange(i, (p.X1 + p.X2) / 2, (p.Z1 + p.Z2) / 2))
            {
                p.Waiting = true;
                u.Order[i] = UnitOrder.Idle;
            }
            else if (!walking) _pending.RemoveAt(k--);
        }
        // Groups whose casters are all in range cast, in the order they were told.
        for (int k = 0; k < _pending.Count; k++)
        {
            int group = _pending[k].Group;
            bool first = true, ready = true;
            for (int j = 0; j < _pending.Count; j++)
            {
                if (_pending[j].Group != group) continue;
                if (j < k) first = false;
                if (!_pending[j].Waiting) ready = false;
            }
            if (!first || !ready) continue;
            var p = _pending[k];
            var casters = new List<int>();
            foreach (var q in _pending)
                if (q.Group == group) casters.Add(u.IndexOf(q.Id));
            _pending.RemoveAll(q => q.Group == group);
            Cast(casters, p.Spell, p.X1, p.Z1, p.X2, p.Z2);
            k = -1;
        }
        for (int k = 0; k < _walls.Count; k++)
        {
            if (_sim.Tick < _walls[k].Crumbles) continue;
            Crumble(_walls[k]);
            _walls.RemoveAt(k--);
        }
        for (int k = 0; k < _ice.Count; k++)
        {
            if (_sim.Tick < _ice[k].Thaws) continue;
            Thaw(_ice[k]);
            _ice.RemoveAt(k--);
        }
        for (int k = 0; k < _floods.Count; k++)
        {
            if (_sim.Tick < _floods[k].Drains) continue;
            Drain(_floods[k]);
            _floods.RemoveAt(k--);
        }
        for (int k = 0; k < _chasms.Count; k++)
        {
            if (_sim.Tick < _chasms[k].Closes) continue;
            Close(_chasms[k]);
            _chasms.RemoveAt(k--);
        }
        if (_sim.Tick % (60 * Simulation.TicksPerSecond) == 0) Forget();
    }

    /// <summary>The wall's earth that is still there sinks back into the ground, top down.</summary>
    private void Crumble(EarthWall wall)
    {
        var w = World;
        for (int k = wall.Blocks.Count - 1; k >= 0; k--)
        {
            var (x, y, z) = wall.Blocks[k];
            if (w.Get(x, y, z) is BlockType.Soil or BlockType.Grass) w.Set(x, y, z, BlockType.Air);
        }
    }

    /// <summary>
    /// The ice still there melts: back into water where it was frozen out of water, into air above it. A unit
    /// standing on it falls to whatever is under it; one with only deep water under it drowns (nobody gets the
    /// kill), one over shallow water wades on.
    /// </summary>
    private void Thaw(IceBridge ice)
    {
        var w = World;
        var thawed = new HashSet<long>();
        for (int k = 0; k < ice.Blocks.Count; k++)
        {
            var (x, y, z) = ice.Blocks[k];
            if (w.Get(x, y, z) != BlockType.Ice) continue;
            w.Set(x, y, z, ice.Water[k] ? BlockType.Water : BlockType.Air);
            if (ice.Water[k]) _sim.Physics.WakeWater(x, y, z);
            thawed.Add(((long)y << 40) | ((long)z << 20) | (long)x);
        }
        if (thawed.Count == 0) return;
        DropFrom(thawed);
    }

    /// <summary>Units standing on the blocks just melted fall to whatever is under them; one with only deep water under it drowns.</summary>
    private void DropFrom(HashSet<long> thawed)
    {
        var w = World;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i] - 1;
            if (y < 0 || !thawed.Contains(((long)y << 40) | ((long)z << 20) | (long)x)) continue;
            // It sinks through air and water to the first solid block under it.
            int feet = y;
            while (feet > 1 && Walk.Passable(w.Get(x, feet - 1, z))) feet--;
            if (Walk.CanStand(w, x, feet, z)) u.Y[i] = feet;
            else _sim.Combat.Crush(i, Math.Max(1, u.Hp[i]));
        }
    }

    /// <summary>Cooldowns of casters that are gone.</summary>
    private void Forget()
    {
        List<int>? gone = null;
        foreach (var id in _ready.Keys)
            if (U.IndexOf(id) < 0) (gone ??= new()).Add(id);
        if (gone != null)
            foreach (int id in gone) _ready.Remove(id);
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(LastCast);
        Mix(_ready.Count);
        foreach (var (id, t) in _ready)
        {
            Mix(id); Mix(t);
        }
        Mix(LastFreeze);
        Mix(FrozenIn);
        Mix(_pending.Count);
        foreach (var p in _pending)
        {
            Mix(p.Id); Mix(p.Group); Mix(p.Waiting ? 1 : 0); Mix((int)p.Spell); Mix(p.X1); Mix(p.Z1); Mix(p.X2); Mix(p.Z2); Mix(p.GoX); Mix(p.GoY); Mix(p.GoZ);
        }
        Mix(_walls.Count);
        foreach (var wall in _walls)
        {
            Mix(wall.Owner); Mix(wall.Raised); Mix(wall.Crumbles); Mix(wall.Blocks.Count);
            foreach (var (x, y, z) in wall.Blocks)
            {
                Mix(x); Mix(y); Mix(z);
            }
        }
        Mix(LastGrove);
        Mix(GroveTrees);
        Mix(LastChasm);
        Mix(_chasms.Count);
        foreach (var chasm in _chasms)
        {
            Mix(chasm.Owner); Mix(chasm.Opened); Mix(chasm.Closes); Mix(chasm.Blocks.Count);
            for (int k = 0; k < chasm.Blocks.Count; k++)
            {
                var (x, y, z) = chasm.Blocks[k];
                Mix(x); Mix(y); Mix(z); Mix((int)chasm.Was[k]);
            }
        }
        Mix(LastFlood);
        Mix(_floods.Count);
        foreach (var pool in _floods)
        {
            Mix(pool.Owner); Mix(pool.Flooded); Mix(pool.Drains); Mix(pool.Blocks.Count);
            for (int k = 0; k < pool.Blocks.Count; k++)
            {
                var (x, y, z) = pool.Blocks[k];
                Mix(x); Mix(y); Mix(z); Mix((int)pool.Was[k]);
            }
        }
        Mix(_ice.Count);
        foreach (var ice in _ice)
        {
            Mix(ice.Owner); Mix(ice.Frozen); Mix(ice.Thaws); Mix(ice.Blocks.Count);
            for (int k = 0; k < ice.Blocks.Count; k++)
            {
                var (x, y, z) = ice.Blocks[k];
                Mix(x); Mix(y); Mix(z); Mix(ice.Water[k] ? 1 : 0);
            }
        }
        return h;
    }
}
