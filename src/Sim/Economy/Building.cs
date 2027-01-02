using System;
using System.Collections.Generic;

namespace Rts.Sim.Economy;

public enum BuildingState : byte
{
    /// <summary>Placed and paid for; workers are building it, and its blocks go up as they work.</summary>
    Site,
    /// <summary>Finished and working.</summary>
    Active,
    /// <summary>
    /// A plan: the player's mark for a building to come, neither paid for nor worked on, its ground untouched.
    /// It keeps its footprint free of other buildings; a <see cref="WorkCommand"/> on it pays and turns it into a
    /// <see cref="Site"/> (see <see cref="PlanCommand"/>).
    /// </summary>
    Planned,
}

public enum RaidKind : byte
{
    None,
    Capture,
    Burn,
}

/// <summary>
/// A placed building. Its footprint is columns [X, X + SizeX) by [Z, Z + SizeZ); Y is the level units
/// stand at around it, so its first layer of blocks is at Y (a farm's field is at Y - 1).
/// </summary>
/// <summary>What a town hall's governor builds and trains for, beyond keeping the settlement housed and fed (see <see cref="GovernCommand"/>).</summary>
public enum GovernorFocus : byte
{
    /// <summary>No governor: the player runs the settlement.</summary>
    None,
    /// <summary>More workers, a storehouse and a smelter: a bigger economy.</summary>
    Growth,
    /// <summary>A barracks and a steady stream of mixed soldiers.</summary>
    Army,
    /// <summary>A barracks, watchtowers around the hall, and archers.</summary>
    Defence,
}

/// <summary>
/// How much of a town the governor of a town hall runs (issue #326, see <see cref="GovernCommand"/>). Its focus
/// (<see cref="GovernorFocus"/>) applies in both Zones and On.
/// </summary>
public enum GovernorMode : byte
{
    /// <summary>No governor.</summary>
    Off,
    /// <summary>
    /// The governor builds only inside the zones the player paints round the town (<see cref="ZoneCommand"/>),
    /// each building in a zone of its kind, and walls only along wall zones.
    /// </summary>
    Zones,
    /// <summary>
    /// Full control: it builds in the town and beyond it where a building is worth it (storehouses and mines by
    /// ore, outposts toward threats), walls toward threats and trains troops.
    /// </summary>
    On,
}

public sealed class Building
{
    public int Id { get; }
    public int Owner { get; internal set; }
    /// <summary>What it is. Changes only when an upgrade is finished (see <see cref="Upgrade"/>).</summary>
    public BuildingDef Def { get => _def; internal set { _def = value; Store?.Reindex(this); } }
    private BuildingDef _def = null!;
    /// <summary>
    /// The shape it was put up in: its owner's faction's (see <see cref="Content.FactionDef.Look"/>) when it was placed.
    /// It keeps it when it is captured, and grows in it when it is upgraded.
    /// </summary>
    public BuildingLook Look { get; }
    /// <summary>
    /// What its blocks are (<see cref="BuildingDef.Blocks"/>), with their toughness and its height: <see cref="Def"/> in
    /// its <see cref="Look"/> (see <see cref="BuildingDef.Shaped"/>). Everything else about it is <see cref="Def"/>'s.
    /// </summary>
    public BuildingDef Shape => Def.Shaped(Look);
    /// <summary>The footprint's corner. Moves only when an upgrade that grows it is finished (see <see cref="CornerOf"/>).</summary>
    public int X { get => _x; internal set { _x = value; Store?.Reindex(this); } }
    public int Y { get; internal set; }
    public int Z { get => _z; internal set { _z = value; Store?.Reindex(this); } }
    private int _x, _z;
    // The store it is in, which files it by where it stands (see BuildingStore.AtColumn), and the cells it is filed in.
    internal BuildingStore? Store;
    internal (int X0, int Z0, int X1, int Z1) Filed;
    public BuildingState State { get; internal set; }
    /// <summary>Worker-ticks of building work done (a site is finished at <see cref="BuildingDef.BuildTicks"/>).</summary>
    public int Work { get; internal set; }
    /// <summary>Template blocks placed so far.</summary>
    public int Placed { get; internal set; }
    /// <summary>Goods inside, by <see cref="Good"/>: a store's stock, or a smelter's inputs and output.</summary>
    public int[] Stock { get; } = new int[Goods.Count];
    /// <summary>
    /// Supply rules, by <see cref="Good"/>: how much of each good a storage building should keep (0 for no rule).
    /// Workers on supply duty fill it from the owner's other storage (see <see cref="SupplyCommand"/>).
    /// </summary>
    public int[] Supply { get; } = new int[Goods.Count];
    /// <summary>
    /// A site far from storage: goods of its cost, by <see cref="Good"/>, paid and set aside at storage but not yet carried
    /// out to it. Its work goes only as far as the goods carried out so far allow (see <see cref="Economy.EconomySystem.MaxWork"/>).
    /// </summary>
    public int[] Due { get; } = new int[Goods.Count];
    /// <summary>True if goods of its cost still have to be carried out to it.</summary>
    public bool HasDue => Array.Exists(Due, a => a > 0);
    /// <summary>True if it has a supply rule for any good.</summary>
    public bool HasSupply => Array.Exists(Supply, a => a > 0);

    /// <summary>The player capturing or burning it, or -1.</summary>
    public int RaidPlayer { get; internal set; } = -1;
    public RaidKind Raid { get; internal set; }
    public int RaidTicks { get; internal set; }

    /// <summary>
    /// Ticks it still does no work, sabotaged (see <see cref="SabotageCommand"/>): no training, research, smelting,
    /// making or yield. 0 when it works.
    /// </summary>
    public int Sabotaged { get; internal set; }
    /// <summary>Ticks of sabotage work done at it so far by <see cref="SabotagePlayer"/>'s saboteurs.</summary>
    public int SabotageWork { get; internal set; }
    /// <summary>The player sabotaging it, or -1.</summary>
    public int SabotagePlayer { get; internal set; } = -1;

    /// <summary>
    /// Ticks it is still cursed (Clan Kage's Curse of ruin, see <see cref="CurseCommand"/>): every hit on it lands harder
    /// and its owner cannot repair it. 0 when it is not.
    /// </summary>
    public int Cursed { get; internal set; }
    /// <summary>The player who cursed it, or -1.</summary>
    public int CursePlayer { get; internal set; } = -1;

    /// <summary>
    /// A farm or orchard bare of crop until this tick (see <c>World/WorldEventSystem.Locusts.cs</c>): stripped by a locust
    /// swarm, or harvested early to leave one nothing. Its farmers bring nothing (an orchard bears nothing) until then.
    /// </summary>
    public long BareUntil { get; internal set; }
    /// <summary>True if the field was last laid bare by locusts, false if harvested early (the look differs).</summary>
    public bool Stripped { get; internal set; }
    /// <summary>True if the field has no crop on it at the tick.</summary>
    public bool Bare(long tick) => BareUntil > tick;
    /// <summary>
    /// Ticks it still burns, set alight by a torch (see <c>CombatSystem.Torches.cs</c>): once a second it loses a share of
    /// its health to the fire. 0 when it is not burning.
    /// </summary>
    public int Ablaze { get; internal set; }
    /// <summary>The player whose torch set it alight, or -1.</summary>
    public int AblazeBy { get; internal set; } = -1;

    /// <summary>
    /// Fairy paths (the Fey's, see <see cref="FairyPathCommand"/>): ticks a fairy ring still rests, after units went
    /// through it, before it takes more. 0 when it is ready.
    /// </summary>
    public int PathWait { get; internal set; }

    /// <summary>
    /// The watch bell (the Settlers', see <see cref="RingBellCommand"/>): ticks until a town hall's bell can be rung again.
    /// 0 when it is ready.
    /// </summary>
    public int BellWait { get; internal set; }

    /// <summary>Ticks left on the ingot being smelted (at a shrine, the crystal being channelled), or 0.</summary>
    public int SmeltTicks { get; internal set; }

    /// <summary>A crystal shrine with no crystal to channel: ticks left until it next draws mana from the ground (<see cref="BuildingDef.Draw"/>), or 0.</summary>
    public int DrawTicks { get; internal set; }

    /// <summary>Units waiting to be trained (unit definition indexes), first in front.</summary>
    public List<int> Queue { get; } = new();
    public int TrainTicks { get; internal set; }
    /// <summary>It repeats its training: each unit it finishes is owed to the queue again (see <see cref="RepeatCommand"/>).</summary>
    public bool Repeat { get; internal set; }
    /// <summary>
    /// Units (definition indexes) finished while on repeat and not yet queued again, oldest first; automation
    /// queues them as the player can pay.
    /// </summary>
    public List<int> Owed { get; } = new();

    /// <summary>
    /// Where its trained units walk when they step out (see <see cref="RallyCommand"/>): column RallyX, RallyZ at
    /// level RallyY. RallyX is -1 while it has none.
    /// </summary>
    public int RallyX { get; internal set; } = -1;
    public int RallyZ { get; internal set; }
    public int RallyY { get; internal set; }
    /// <summary>True if it has a rally point.</summary>
    public bool HasRally => RallyX >= 0;

    /// <summary>The army (id) its trained units join and walk out to, in place of a rally point (see <see cref="ArmyRallyCommand"/>); 0 for none.</summary>
    public int RallyArmy { get; internal set; }

    /// <summary>An orchard: the tick its saplings were (last) planted, when it was finished or cut down.</summary>
    public long Planted { get; internal set; }
    /// <summary>An orchard whose trees have grown: they screen sight and shots, and bear fruit.</summary>
    public bool Grown { get; internal set; }

    /// <summary>A town hall's governor and its focus, or <see cref="GovernorFocus.None"/> (see <see cref="GovernCommand"/>).</summary>
    public GovernorFocus Governor { get; internal set; }
    /// <summary>A town hall's governor's mode: <see cref="GovernorMode.Off"/> exactly when <see cref="Governor"/> is none.</summary>
    public GovernorMode GovernorMode { get; internal set; }
    /// <summary>
    /// The player turned off the governor's town defence for this hall (see <see cref="TownDefenceCommand"/> and
    /// AutomationSystem.TownDefence.cs): it keeps no town guard, rallies none and calls for no help. On by default.
    /// </summary>
    public bool TownDefenceOff { get; internal set; }
    /// <summary>
    /// The governor's alarm (AutomationSystem.TownDefence.cs): the column (X, Z) of the nearest enemy it saw coming at
    /// the town, and the tick the alarm lasts until (0 for none). Its town guard gathers on that side of the town.
    /// </summary>
    public int AlarmX { get; internal set; }
    public int AlarmZ { get; internal set; }
    public long AlarmUntil { get; internal set; }
    /// <summary>
    /// The hue and cry (see <c>MonsterSystem.Skinchangers.cs</c>): mischief was done in a governed town at column (X, Z),
    /// and until the tick <see cref="SearchUntil"/> (0 for none) its town guard searches round there for whoever did it.
    /// </summary>
    public int SearchX { get; internal set; }
    public int SearchZ { get; internal set; }
    public long SearchUntil { get; internal set; }
    /// <summary>The tick the governor last called for help (AutomationSystem.TownDefence.cs), or 0.</summary>
    public long HelpCalled { get; internal set; }

    /// <summary>
    /// A town hall's speciality (EconomySystem.Specialities.cs): what its town has grown good at, and how far (rank 1 or
    /// 2); <see cref="Economy.Speciality.None"/> and 0 until it has earned one.
    /// </summary>
    public Speciality Speciality { get; internal set; }
    public int SpecialityRank { get; internal set; }
    /// <summary>A town hall's ticks of work counted toward each speciality (by <see cref="Economy.Speciality"/>), or null while none.</summary>
    internal int[]? SpecialityTicks;
    /// <summary>Percent faster it works for its town's speciality (0 for none; a market's sales bring that much more gold).</summary>
    public int TownBonus { get; internal set; }
    /// <summary>The town hall (id) whose town it was in at the last look (EconomySystem.Specialities.cs), or 0.</summary>
    public int TownHall { get; internal set; }
    /// <summary>Ticks of work done at it since the last look, toward its town's speciality.</summary>
    internal int TownWork;

    /// <summary>
    /// The toughness of its placed blocks that are gone: knocked out, dug away or fallen. It collapses once
    /// that is half of what was built (see <see cref="Units.CombatSystem"/>).
    /// </summary>
    public int Lost { get; internal set; }
    /// <summary>Damage dealt toward knocking out its next block.</summary>
    public int Damage { get; internal set; }
    /// <summary>
    /// The part of <see cref="Lost"/> that no blow has paid for: the toughness of blocks that gave way with a part of
    /// it (a stretch of wall folding in, the roof falling in: see <c>Units/CombatSystem.Frames.cs</c>) and not
    /// knocked out one by one. It does not count toward the building's fall until blows have paid it off, half of
    /// each blow going to that, so a part giving way takes nothing from its <see cref="Health"/>: it is as hard to
    /// bring down as ever, however it comes apart on the way.
    /// </summary>
    public int Unpaid { get; internal set; }
    /// <summary>Which of its blocks (by index in the template) are counted in <see cref="Lost"/>; null while none are.</summary>
    internal bool[]? Gone;
    /// <summary>True if block k (by index in the template) is counted in <see cref="Lost"/>: knocked out, and not put back.</summary>
    public bool IsGone(int k) => Gone != null && k >= 0 && k < Gone.Length && Gone[k];

    /// <summary>How many kinds of blow there are (see <see cref="HitKind"/>).</summary>
    public const int HitKinds = 5;
    /// <summary>
    /// What took each of its blocks counted in <see cref="Lost"/> (by index in the template): 1 + the
    /// <see cref="HitKind"/> of the blow that knocked it out, or knocked out what it stood on; 0 for one that went
    /// some other way (dug away, fallen with the ground), and for one that stands. Null while no blow has taken any.
    /// </summary>
    internal byte[]? GoneBy;
    /// <summary>
    /// The toughness of its blocks that each kind of blow has taken (see <see cref="GoneBy"/>) since it was last whole,
    /// by <see cref="HitKind"/>; null while none has. A block a repair puts back no longer counts. When it falls, what
    /// took the most of it says how it comes down (see <c>Units/CombatSystem.Broken.cs</c>).
    /// </summary>
    internal int[]? HurtBy;
    /// <summary>The toughness of its blocks that blows of this kind have taken since it was last whole (see <see cref="HurtBy"/>).</summary>
    public int TakenBy(HitKind kind) => HurtBy?[(int)kind] ?? 0;

    /// <summary>Block k (by index in the template), just counted in <see cref="Lost"/>, was taken by a blow of this kind.</summary>
    internal void NoteTaken(int k, HitKind kind)
    {
        GoneBy ??= new byte[Shape.Blocks.Count];
        if (k < 0 || k >= GoneBy.Length || GoneBy[k] != 0) return;
        GoneBy[k] = (byte)(1 + (int)kind);
        (HurtBy ??= new int[HitKinds])[(int)kind] += Shape.BlockToughness(k);
    }

    /// <summary>Block k (by index in the template) stands again, or is no longer counted in <see cref="Lost"/>: whatever took it has taken that much less.</summary>
    internal void NoteBack(int k)
    {
        if (GoneBy == null || k < 0 || k >= GoneBy.Length || GoneBy[k] == 0) return;
        HurtBy![GoneBy[k] - 1] -= Shape.BlockToughness(k);
        GoneBy[k] = 0;
    }

    /// <summary>It is whole again (repaired, or built anew as what it was upgraded to): none of its blocks are counted gone.</summary>
    internal void NoneGone()
    {
        Gone = null;
        GoneBy = null;
        HurtBy = null;
    }

    /// <summary>
    /// Hit points put back by repairs since it was last whole (see <see cref="RepairCommand"/>): what has been paid for
    /// so far, so each mend pays its exact share of the cost.
    /// </summary>
    public int Mended { get; internal set; }
    /// <summary>The tick it was last hit by another side, or -1: for a while after, repairs to it go slowly.</summary>
    public long LastHit { get; internal set; } = -1;
    /// <summary>The player who last hit it, if not its owner, or -1 (see the Orcs' Plunder, <c>Units/CombatSystem.Plunder.cs</c>).</summary>
    public int LastHitBy { get; internal set; } = -1;
    /// <summary>
    /// What last hurt it (see <see cref="HitKind"/>), and where that came from in half blocks (doubled coordinates:
    /// the middle of column x is 2x + 1), or <see cref="int.MinValue"/> while nothing has. When it falls, this
    /// decides how it comes down and which way (see <see cref="World.PhysicsSystem.BringDown"/>).
    /// </summary>
    public HitKind LastHitKind { get; internal set; }
    public int LastFromX2 { get; internal set; } = int.MinValue;
    public int LastFromZ2 { get; internal set; } = int.MinValue;
    /// <summary>
    /// The force of the blast, or of the great weight, that last landed on it: its damage, with that of every other of
    /// its kind that landed within <c>CombatSystem.BlowSpan</c> ticks of the first of them. Those are one blow: the
    /// stones of a volley, the pieces of a tower coming down on it one after another. How hard that is for a building
    /// of its size says whether it throws the building about when it falls (see <c>CombatSystem.HeavyBlow</c>).
    /// </summary>
    public int Force { get; private set; }
    /// <summary>The kind of blow <see cref="Force"/> is of: a blast or a crushing weight.</summary>
    public HitKind ForceKind { get; private set; }
    /// <summary>The tick the first part of <see cref="Force"/> landed, or -1 while no blast or weight has.</summary>
    public long ForceSince { get; private set; } = -1;

    /// <summary>A blast or a great weight of that kind lands on it for that much: one blow with those of its kind that landed in the last <paramref name="span"/> ticks, or a new one.</summary>
    internal void NoteForce(HitKind kind, int damage, long tick, int span)
    {
        if (kind != ForceKind || ForceSince < 0 || tick - ForceSince > span) (Force, ForceKind, ForceSince) = (0, kind, tick);
        Force = (int)Math.Min(int.MaxValue, (long)Force + damage);
    }
    /// <summary>The tick it last took damage from anything, its owner's own side too, or -1 (for the look: fire and smoke).</summary>
    public long LastHurt { get; internal set; } = -1;
    /// <summary>True if its owner has marked it to be salvaged (see <see cref="SalvageCommand"/>): workers take it down.</summary>
    public bool Salvaging { get; internal set; }
    /// <summary>Work (ticks times work percent) put into taking it down so far; it is gone at <see cref="Economy.EconomySystem.SalvageWork"/>.</summary>
    public int Salvaged { get; internal set; }
    /// <summary>True if it is finished and has lost hit points: blocks knocked out, or damage toward the next.</summary>
    public bool Damaged => State == BuildingState.Active && (Lost > 0 || Damage > 0);

    /// <summary>
    /// What it is being turned into, paid for and waiting for its builders, or null (see <see cref="UpgradeCommand"/>).
    /// Until the work is done it stands as it is.
    /// </summary>
    public BuildingDef? Upgrade { get => _upgrade; internal set { _upgrade = value; Store?.Reindex(this); } }
    private BuildingDef? _upgrade;
    /// <summary>Worker-ticks of work done on its upgrade (finished at the upgrade's <see cref="BuildingDef.BuildTicks"/>).</summary>
    public int UpgradeWork { get; internal set; }
    /// <summary>
    /// Ticks its finished upgrade has waited for units to step off the ground it grows onto (see
    /// <see cref="Economy.EconomySystem.UpgradeWaitTicks"/>).
    /// </summary>
    public int UpgradeWait { get; internal set; }
    /// <summary>True if builders have work to do on it: a site going up, or a building being upgraded whose work is not done.</summary>
    public bool WantsBuilders => State == BuildingState.Site || (Upgrade != null && UpgradeWork < Upgrade.BuildTicks);

    /// <summary>
    /// The footprint corner it has once it is turned into <paramref name="to"/>: a bigger building grows from
    /// its middle, half the extra on each side (the odd column on the far side).
    /// </summary>
    public (int X, int Z) CornerOf(BuildingDef to) => (X - (to.SizeX - Def.SizeX) / 2, Z - (to.SizeZ - Def.SizeZ) / 2);

    /// <summary>
    /// The columns it takes up: its footprint, and while it is being upgraded to a bigger building, the ground
    /// that building grows onto too, which nothing else may be put on meanwhile.
    /// </summary>
    public (int X0, int Z0, int X1, int Z1) Claim
    {
        get
        {
            if (Upgrade == null) return (X, Z, MaxX, MaxZ);
            var (x, z) = CornerOf(Upgrade);
            return (Math.Min(X, x), Math.Min(Z, z), Math.Max(MaxX, x + Upgrade.SizeX - 1), Math.Max(MaxZ, z + Upgrade.SizeZ - 1));
        }
    }

    /// <summary>The toughness of the blocks placed so far.</summary>
    public int Built => Shape.ToughnessOf(Placed);
    /// <summary>What it can take before it collapses, from <see cref="MaxHealth"/> down to 0.</summary>
    public int Health => Math.Max(0, Built / 2 - Lost - Damage + Unpaid);
    /// <summary>Half the toughness of what is built: a building collapses when it has lost that much.</summary>
    public int MaxHealth => Built / 2;

    internal Building(int id, int owner, BuildingDef def, int x, int y, int z, BuildingLook look)
    {
        Id = id;
        Owner = owner;
        Def = def;
        Look = look;
        X = x;
        Y = y;
        Z = z;
    }

    public int MaxX => X + Def.SizeX - 1;
    public int MaxZ => Z + Def.SizeZ - 1;
    public bool Active => State == BuildingState.Active;
    public bool Planned => State == BuildingState.Planned;
    /// <summary>The blueprint order it was laid by (see EconomySystem.Blueprints.cs), or 0.</summary>
    public int Blueprint { get; internal set; }
    /// <summary>Its place in that order's building order: the lowest is started first.</summary>
    public int BlueprintStep { get; internal set; }

    /// <summary>True if column (x, z) is inside the footprint.</summary>
    public bool Covers(int x, int z) => x >= X && x <= MaxX && z >= Z && z <= MaxZ;

    /// <summary>Columns from (x, z) to the footprint, counting diagonal steps as one (0 inside).</summary>
    public int ColumnDistance(int x, int z)
    {
        int dx = x < X ? X - x : x > MaxX ? x - MaxX : 0;
        int dz = z < Z ? Z - z : z > MaxZ ? z - MaxZ : 0;
        return Math.Max(dx, dz);
    }

    /// <summary>True if block (x, y, z) is inside the building's box (footprint by its full height).</summary>
    public bool Contains(int x, int y, int z) =>
        Covers(x, z) && y >= Y + (Def.Walkable ? -1 : 0) && y < Y + Math.Max(Shape.Height, 1);

    /// <summary>Squared horizontal distance from (x, z) to the footprint's centre, in half blocks.</summary>
    public long CentreDistance2(int x, int z)
    {
        long dx = 2L * x - (X + MaxX), dz = 2L * z - (Z + MaxZ);
        return dx * dx + dz * dz;
    }
}

/// <summary>
/// What a building was hurt by. The last of these decides how it comes down when it falls (see
/// <see cref="World.PhysicsSystem.BringDown"/>): hacked or shot down it caves in on its own ground, a blast blows it
/// apart away from the blast, fire burns it down, and what is crushed is flattened; a tower goes over.
/// </summary>
public enum HitKind : byte
{
    /// <summary>Hand weapons, arrows and anything else not named below.</summary>
    Blow,
    /// <summary>A blast: siege shots, powder kegs and strong magic (<c>"blast"</c> on a unit).</summary>
    Blast,
    /// <summary>Fire: a forest fire beside it, dragon fire, raiders burning it, lightning.</summary>
    Fire,
    /// <summary>A great weight: a colossus, a stampede, a felled tree, a tower coming down on it.</summary>
    Crush,
    /// <summary>Sappers and rams, at its foot.</summary>
    Undermine,
}

/// <summary>All buildings, in ascending id order (the order every system visits them in).</summary>
public sealed class BuildingStore
{
    private readonly List<Building> _list = new();
    private readonly Dictionary<int, Building> _byId = new();
    private int _nextId = 1;

    public IReadOnlyList<Building> All => _list;
    public int Count => _list.Count;

    public Building? Get(int id) => _byId.TryGetValue(id, out var b) ? b : null;

    internal Building Add(int owner, BuildingDef def, int x, int y, int z, BuildingLook look = BuildingLook.Standard)
    {
        var b = new Building(_nextId++, owner, def, x, y, z, look);
        _list.Add(b);
        _byId.Add(b.Id, b);
        b.Store = this;
        File(b);
        return b;
    }

    internal void Remove(Building b)
    {
        _list.Remove(b);
        _byId.Remove(b.Id);
        Unfile(b);
        b.Store = null;
    }

    // Buildings filed by the cells of 8 by 8 columns their claims (footprint, and the ground an upgrade grows onto)
    // touch, each cell's in ascending id order (the order of All), so that a question about a few columns asks only the
    // buildings near them and gets the answer a walk through All would. Late on there are thousands of buildings
    // (every piece of wall is one), and a computer player asked about thousands of columns a turn.
    private const int CellShift = 3;
    private readonly Dictionary<long, List<Building>> _cells = new();

    private static long CellKey(int cx, int cz) => ((long)cz << 32) | (uint)cx;

    private List<Building>? CellAt(int x, int z) => _cells.TryGetValue(CellKey(x >> CellShift, z >> CellShift), out var c) ? c : null;

    private void File(Building b)
    {
        var (x0, z0, x1, z1) = b.Claim;
        var f = (x0 >> CellShift, z0 >> CellShift, x1 >> CellShift, z1 >> CellShift);
        b.Filed = f;
        for (int cz = f.Item2; cz <= f.Item4; cz++)
        for (int cx = f.Item1; cx <= f.Item3; cx++)
        {
            long k = CellKey(cx, cz);
            if (!_cells.TryGetValue(k, out var cell)) _cells[k] = cell = new List<Building>();
            // Mostly the newest building, at the end; a building moved by an upgrade goes back in its place by id.
            int at = cell.Count;
            while (at > 0 && cell[at - 1].Id > b.Id) at--;
            cell.Insert(at, b);
        }
    }

    private void Unfile(Building b)
    {
        var f = b.Filed;
        for (int cz = f.Z0; cz <= f.Z1; cz++)
        for (int cx = f.X0; cx <= f.X1; cx++)
            if (_cells.TryGetValue(CellKey(cx, cz), out var cell)) cell.Remove(b);
    }

    /// <summary>Files the building again where it stands now: its corner or its size changed (an upgrade).</summary>
    internal void Reindex(Building b)
    {
        Unfile(b);
        File(b);
    }

    /// <summary>
    /// The buildings whose claims (see <see cref="Building.Claim"/>) may touch the columns x0..x1 by z0..z1, in ascending
    /// id order, into <paramref name="into"/> (cleared first): every one that does, and perhaps a few near them.
    /// </summary>
    public List<Building> Near(int x0, int z0, int x1, int z1, List<Building> into)
    {
        into.Clear();
        int cx0 = x0 >> CellShift, cz0 = z0 >> CellShift, cx1 = x1 >> CellShift, cz1 = z1 >> CellShift;
        for (int cz = cz0; cz <= cz1; cz++)
        for (int cx = cx0; cx <= cx1; cx++)
            if (_cells.TryGetValue(CellKey(cx, cz), out var cell)) into.AddRange(cell);
        if (cx0 != cx1 || cz0 != cz1)
        {
            // From more than one cell: put in id order, each once.
            into.Sort((a, b) => a.Id.CompareTo(b.Id));
            int n = 0;
            for (int i = 0; i < into.Count; i++)
                if (n == 0 || into[n - 1] != into[i]) into[n++] = into[i];
            into.RemoveRange(n, into.Count - n);
        }
        return into;
    }

    /// <summary>The building whose box contains block (x, y, z), or null.</summary>
    public Building? At(int x, int y, int z)
    {
        if (CellAt(x, z) is { } cell)
            foreach (var b in cell)
                if (b.Contains(x, y, z)) return b;
        return null;
    }

    /// <summary>
    /// The owner of the gate on column (x, z), or -1 if there is none: their units walk through it, everyone
    /// else's find it shut (see <see cref="BlockType.Gate"/>).
    /// </summary>
    public int GateOwner(int x, int z)
    {
        if (CellAt(x, z) is { } cell)
            foreach (var b in cell)
                if (b.Def.Kind == BuildingKind.Gate && b.Covers(x, z)) return b.Owner;
        return -1;
    }

    /// <summary>The building whose footprint covers column (x, z), or null.</summary>
    public Building? AtColumn(int x, int z)
    {
        if (CellAt(x, z) is { } cell)
            foreach (var b in cell)
                if (b.Covers(x, z)) return b;
        return null;
    }

    /// <summary>FNV-1a over every field that affects the game.</summary>
    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_list.Count);
        Mix(_nextId);
        foreach (var b in _list)
        {
            Mix(b.Id); Mix(b.Owner); Mix(b.Def.Index); Mix((int)b.Look); Mix(b.X); Mix(b.Y); Mix(b.Z);
            Mix((int)b.State); Mix(b.Work); Mix(b.Placed);
            foreach (int s in b.Stock) Mix(s);
            foreach (int s in b.Supply) Mix(s);
            foreach (int s in b.Due) Mix(s);
            Mix(b.RaidPlayer); Mix((int)b.Raid); Mix(b.RaidTicks); Mix(b.SmeltTicks); Mix(b.DrawTicks);
            Mix(b.Sabotaged); Mix(b.SabotageWork); Mix(b.SabotagePlayer); Mix(b.Cursed); Mix(b.CursePlayer); Mix(b.Ablaze); Mix(b.AblazeBy); Mix(b.BareUntil); Mix(b.Stripped ? 1 : 0); Mix(b.PathWait); Mix(b.BellWait);
            Mix(b.Queue.Count);
            foreach (int q in b.Queue) Mix(q);
            Mix(b.TrainTicks);
            Mix(b.Repeat ? 1 : 0);
            Mix(b.Owed.Count);
            foreach (int o in b.Owed) Mix(o);
            Mix(b.Lost); Mix(b.Damage);
            if (b.Unpaid != 0) Mix(b.Unpaid);
            Mix(b.Upgrade?.Index ?? -1); Mix(b.UpgradeWork); Mix(b.UpgradeWait);
            Mix(b.RallyX); Mix(b.RallyZ); Mix(b.RallyY); Mix(b.RallyArmy);
            Mix((int)b.Governor); Mix((int)b.GovernorMode); Mix(b.TownDefenceOff ? 1 : 0); Mix(b.AlarmX); Mix(b.AlarmZ); Mix(b.AlarmUntil); Mix(b.HelpCalled);
            if (b.SearchUntil != 0) { Mix(b.SearchX); Mix(b.SearchZ); Mix(b.SearchUntil); }
            Mix(b.Planted); Mix(b.Grown ? 1 : 0);
            Mix(b.Mended); Mix(b.LastHit); Mix(b.LastHitBy);
            if (b.LastHurt >= 0) { Mix((int)b.LastHitKind); Mix(b.LastFromX2); Mix(b.LastFromZ2); Mix(b.LastHurt); }
            if (b.ForceSince >= 0) { Mix(b.Force); Mix((int)b.ForceKind); Mix(b.ForceSince); }
            if (b.HurtBy != null) foreach (int t in b.HurtBy) Mix(t);
            Mix(b.Salvaging ? 1 : 0); Mix(b.Salvaged);
            Mix((int)b.Speciality); Mix(b.SpecialityRank); Mix(b.TownBonus); Mix(b.TownHall); Mix(b.TownWork);
            if (b.SpecialityTicks != null) foreach (int w in b.SpecialityTicks) Mix(w);
        }
        return h;
    }
}
