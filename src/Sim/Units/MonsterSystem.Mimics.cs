using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// A treasure chest lying out in the wilds (see <c>MonsterSystem.Mimics.cs</c>): a real one, holding goods, or a mimic posing
/// as one (<see cref="Mimic"/>).
/// </summary>
public sealed class TreasureChest
{
    /// <summary>Its index in <see cref="MonsterSystem.Chests"/>.</summary>
    public int Index { get; internal set; }
    /// <summary>Where it lies (the column, and the level its bottom stands on): for a mimic, the spot it goes home to.</summary>
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>Which way its lid faces, 0 to 3 (looks only: the game turns it by this).</summary>
    public int Facing { get; internal set; }
    /// <summary>What a real chest holds; empty for a mimic (its hoard is its <see cref="UnitDef.Bounty"/>).</summary>
    public GoodAmount[] Goods { get; internal set; } = Array.Empty<GoodAmount>();
    /// <summary>The mimic posing as this chest (a unit id), or 0 for a real chest.</summary>
    public int Mimic { get; internal set; }
    public bool IsMimic => Mimic != 0;
    /// <summary>True once it is opened (a real chest), or its mimic is dead (or no longer the wild's).</summary>
    public bool Opened { get; internal set; }
    /// <summary>The player who opened it or killed its mimic, or -1.</summary>
    public int OpenedBy { get; internal set; } = -1;
    /// <summary>The tick it was opened, or its mimic died; -1 while it is shut.</summary>
    public long OpenedAt { get; internal set; } = -1;
    /// <summary>The players (a bit each) who have looked it over long enough to know whether it is a mimic.</summary>
    public int KnownBy { get; internal set; }
    /// <summary>For a mimic: the tick it last sprung, or -1 if it never has.</summary>
    public long SprungAt { get; internal set; } = -1;
    /// <summary>For a mimic: the tick until which it stays awake with nobody to fight, before it poses again.</summary>
    public long CalmUntil { get; internal set; }
    // Ticks each player's units have spent looking it over, all told.
    internal readonly int[] Watch = new int[Simulation.WildPlayer + 1];
    // Ticks each player's openers have spent prying the lid.
    internal readonly int[] Pry = new int[Simulation.WildPlayer + 1];
    // Ticks each player's first opener there has stood at it waiting for the rest of its party (MonsterSystem.PartyWaitTicks).
    internal readonly int[] Wait = new int[Simulation.WildPlayer + 1];

    /// <summary>True if the player knows whether it is a mimic (they looked it over, or it sprang on them or in their sight).</summary>
    public bool Knows(int player) => (uint)player < 31 && (KnownBy & (1 << player)) != 0;
}

/// <summary>What a treasure chest or its mimic just did (looks only, see <see cref="MonsterSystem.ChestMoments"/>).</summary>
public enum ChestMomentKind : byte
{
    /// <summary>A real chest was opened: its lid thrown back on its goods.</summary>
    Opened,
    /// <summary>A mimic sprang: its lid flew open on teeth and it lunged at whoever came for it.</summary>
    Sprung,
    /// <summary>A mimic's first bite closed on its prey and held it.</summary>
    Bite,
    /// <summary>A mimic shut its lid and went back to posing.</summary>
    Shut,
    /// <summary>A mimic died: its lid fell open on its hoard.</summary>
    Died,
}

/// <summary>
/// Mimics (a monster with <see cref="UnitDef.Mimic"/>; see "Treasure chests and mimics" in docs/rules.md): treasure chests lie
/// out in the wilds, <see cref="MimicDef.Chests"/> for each 512 by 512 blocks of map, and <see cref="MimicDef.Share"/> percent of
/// them are mimics posing as chests.
/// <list type="bullet">
/// <item><b>A real chest</b> holds goods (<see cref="MimicDef.Chest"/>). Any player's units sent to it (<see cref="OpenChestCommand"/>)
/// walk up and pry it open, <see cref="PryTicks"/> of work; the goods go into the opener's storage nearest it.</item>
/// <item><b>A mimic posing</b> (<see cref="UnitStore.Posing"/>) neither moves nor fights, and is seen by nobody as anything but a
/// chest (<see cref="VisionSystem.SeesUnit"/>). Nobody picks it to fight on their own unless their side knows what it is; it takes
/// <see cref="MimicDef.Unwary"/> percent of a blow while it poses, and mends <see cref="MimicDef.Mend"/> a second.</item>
/// <item><b>It springs</b> on the first unit that comes to open it, or on whoever hurts it: its first bite deals
/// <see cref="MimicDef.Bite"/> percent of its damage and holds its prey fast for <see cref="MimicDef.HoldTicks"/>. Awake, it goes
/// for foes within <see cref="MimicDef.Guard"/> columns of its spot, chases no further than <see cref="MimicDef.Leash"/>, and once
/// it has had nobody to fight for <see cref="MimicDef.SettleTicks"/> it scuttles home, shuts its lid and poses again.</item>
/// <item><b>The tell</b>: a player's unit within <see cref="MimicDef.Spot"/> columns looks a chest over; after
/// <see cref="MimicDef.NoticeTicks"/> of that, all told (keen eyes twice as fast), the player knows whether it is a mimic
/// (<see cref="TreasureChest.KnownBy"/>): scouting first is the way to tell. (The game also shows a mimic's lid breathing now and
/// then, for those who watch closely.)</item>
/// <item>Killing one pays its <see cref="UnitDef.Bounty"/>, its hoard: more than a real chest holds.</item>
/// </list>
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>
    /// Ticks at most that a player's opener at a chest waits for the rest of its party (others sent with it, still on their way)
    /// before it reaches for the lid: units sent together open together, so the fastest of them does not face a mimic alone, and
    /// while they wait the first there looks the chest over (and may find a mimic out, see <see cref="MimicDef.NoticeTicks"/>).
    /// </summary>
    public const int PartyWaitTicks = 20 * Simulation.TicksPerSecond;
    /// <summary>Ticks of prying a chest's lid takes (one unit; more do not make it quicker).</summary>
    public const int PryTicks = 2 * Simulation.TicksPerSecond;
    /// <summary>Columns from a chest within which a unit opens it (or is bitten).</summary>
    public const int ChestReach = 1;
    /// <summary>The nearest a chest is put to a start area (columns).</summary>
    public const int ChestStartGap = 60;
    /// <summary>The nearest two chests are put to each other (columns).</summary>
    public const int ChestGap = 36;
    /// <summary>The nearest a chest is put to a lair or a town (columns).</summary>
    public const int ChestLairGap = 18;
    /// <summary>Ticks between looks over the chests by the players' units.</summary>
    public const int ChestLookTicks = 8;
    /// <summary>Ticks a mimic's first bite waits to land once it springs, before it is a plain bite.</summary>
    public const int SnapTicks = 3 * Simulation.TicksPerSecond;
    // Ticks of sleep a posing mimic is kept in each tick, so it never stirs while it poses.
    private const int PoseSleep = 4;

    private readonly List<TreasureChest> _chests = new();
    // Units on their way to open a chest: (unit id, chest index, player).
    private readonly List<(int Id, int Chest, int Player)> _openers = new();
    private readonly List<int> _near = new();

    /// <summary>The treasure chests on the map, real and mimics, by index.</summary>
    public IReadOnlyList<TreasureChest> Chests => _chests;
    /// <summary>Mimics sprung on someone since the match began.</summary>
    public long MimicsSprung { get; private set; }
    /// <summary>Mimics' first bites landed since the match began.</summary>
    public long MimicBites { get; private set; }
    /// <summary>Real chests opened since the match began.</summary>
    public long ChestsOpened { get; private set; }

    /// <summary>
    /// Looks only, not part of the state: what the chests and their mimics did in the last <see cref="ChestMomentTicks"/> ticks
    /// (oldest first), for the game to draw.
    /// </summary>
    public IReadOnlyList<ChestMoment> ChestMoments => _chestMoments;
    private readonly List<ChestMoment> _chestMoments = new();
    /// <summary>A chest's moment: which chest, when, what, where, and the unit (id) it was done to, or 0.</summary>
    public readonly record struct ChestMoment(int Chest, long Tick, ChestMomentKind Kind, Fix64 X, int Y, Fix64 Z, int Other);
    /// <summary>Ticks a moment is kept in <see cref="ChestMoments"/>.</summary>
    public const int ChestMomentTicks = 4 * Simulation.TicksPerSecond;

    private void Moment(TreasureChest chest, ChestMomentKind kind, Fix64 x, int y, Fix64 z, int other = 0) =>
        _chestMoments.Add(new ChestMoment(chest.Index, _sim.Tick, kind, x, y, z, other));

    /// <summary>True if unit i is a mimic posing as a chest now.</summary>
    public bool IsPosing(int i) => (uint)i < (uint)U.Count && U.Posing[i] > 0;

    /// <summary>The chest unit i (a mimic) poses as, or null.</summary>
    public TreasureChest? ChestOf(int i)
    {
        if ((uint)i >= (uint)U.Count || Def(i).Mimic == null) return null;
        int id = U.Id[i];
        foreach (var c in _chests)
            if (c.Mimic == id) return c;
        return null;
    }

    /// <summary>True if the player knows unit i is a mimic (it is not posing, or they looked its chest over).</summary>
    public bool KnowsMimic(int player, int i) => U.Posing[i] == 0 || ChestOf(i) is { } c && c.Knows(player);

    /// <summary>Where the chest is now: its mimic's feet while it lives, else where it lies.</summary>
    public (Fix64 X, int Y, Fix64 Z) ChestAt(TreasureChest chest)
    {
        if (chest.Mimic != 0 && U.IndexOf(chest.Mimic) is var i && i >= 0) return (U.X[i], U.Y[i], U.Z[i]);
        return (Fix64.FromInt(chest.X) + Fix64.Half, chest.Y, Fix64.FromInt(chest.Z) + Fix64.Half);
    }

    /// <summary>
    /// True if the chest looks shut and full to everyone: a real one not opened, or a mimic posing. A mimic awake, or dead, does
    /// not look like a chest any more.
    /// </summary>
    public bool LooksShut(TreasureChest chest)
    {
        if (chest.Opened) return false;
        if (chest.Mimic == 0) return true;
        int i = U.IndexOf(chest.Mimic);
        return i >= 0 && U.Posing[i] > 0;
    }

    /// <summary>
    /// Match setup, last of all: the treasure chests, <see cref="MimicDef.Chests"/> of the first mimic's for each 512 by 512
    /// blocks of map (<see cref="WildCount"/>), on open dry ground <see cref="ChestStartGap"/> from every start, <see cref="ChestGap"/>
    /// from each other and <see cref="ChestLairGap"/> from every lair and town; the chests are dealt mimic or real from the map's
    /// seed so that <see cref="MimicDef.Share"/> percent of them (rounded down, at least one if any) are mimics. Returns how many
    /// were placed.
    /// </summary>
    public int PlaceChests()
    {
        if (_sim.Content.Mimics.Count == 0) return 0;
        var monster = _sim.Content.Mimics[0];
        var def = monster.Mimic!;
        int count = WildCount(def.Chests, (long)World.SizeX * World.SizeZ);
        if (count <= 0) return 0;
        var rng = new DeterministicRandom(_sim.Seed ^ 0x6D1A1C5EC4E57UL);
        var spots = new List<(int X, int Z)>();
        for (int t = 0; t < WildTries * 2 && spots.Count < count; t++)
        {
            int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
            if (!ChestSiteFits(x, z, spots)) continue;
            spots.Add((x, z));
        }
        int mimics = spots.Count == 0 || def.Share == 0 ? 0 : Math.Max(1, spots.Count * def.Share / 100);
        // Deal which are mimics: shuffle the places, the first so many are.
        var order = new int[spots.Count];
        for (int k = 0; k < order.Length; k++) order[k] = k;
        for (int k = order.Length - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (order[k], order[j]) = (order[j], order[k]);
        }
        var mimic = new bool[spots.Count];
        for (int k = 0; k < mimics; k++) mimic[order[k]] = true;
        int placed = 0;
        for (int k = 0; k < spots.Count; k++)
            if (AddChest(spots[k].X, spots[k].Z, mimic[k] ? monster : null, rng.Range(0, 4)) != null) placed++;
        return placed;
    }

    private bool ChestSiteFits(int x, int z, List<(int X, int Z)> spots)
    {
        if (!SiteFits(x, z)) return false;
        int y = Walk.GroundLevel(World, x, z);
        if (World.Get(x, y - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Crust or BlockType.Quicksand or BlockType.Scree or BlockType.LooseRock or BlockType.Ice)
            return false;
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < ChestStartGap) return false;
        foreach (var (sx, sz) in spots)
            if (IntMath.Distance(x, z, sx, sz) < ChestGap) return false;
        foreach (var c in _chests)
            if (IntMath.Distance(x, z, c.X, c.Z) < ChestGap) return false;
        foreach (var lair in _lairs)
            if (IntMath.Distance(x, z, lair.X, lair.Z) < ChestLairGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (!town.Deep && IntMath.Distance(x, z, town.X, town.Z) < ChestLairGap) return false;
        return true;
    }

    /// <summary>
    /// A chest at column (x, z) on the ground: a mimic of <paramref name="mimic"/>'s kind posing there, or a real chest holding what
    /// the first mimic's data says a chest holds. Null if there is no ground there or no mimic in the data.
    /// </summary>
    internal TreasureChest? AddChest(int x, int z, UnitDef? mimic, int facing = 0)
    {
        if (_sim.Content.Mimics.Count == 0 || !World.InBounds(x, 0, z)) return null;
        int y = Walk.GroundLevel(World, x, z);
        if (y < 1 || y >= World.SizeY - 2) return null;
        var chest = new TreasureChest { Index = _chests.Count, X = x, Y = y, Z = z, Facing = facing & 3 };
        if (mimic != null)
        {
            int id = _sim.SpawnUnit(Simulation.WildPlayer, mimic.Id, x, z, y);
            if (id <= 0) return null;
            chest.Mimic = id;
            Pose(U.IndexOf(id), chest, quiet: true);
        }
        else chest.Goods = _sim.Content.Mimics[0].Mimic!.Chest;
        _chests.Add(chest);
        return chest;
    }

    /// <summary>Mimic i shuts its lid where it stands and poses as its chest again.</summary>
    private void Pose(int i, TreasureChest chest, bool quiet = false)
    {
        var u = U;
        u.ClearCombat(i);
        u.Order[i] = UnitOrder.Idle;
        u.Posing[i] = 1;
        u.Snap[i] = 0;
        u.Asleep[i] = Math.Max(u.Asleep[i], PoseSleep);
        if (!quiet) Moment(chest, ChestMomentKind.Shut, u.X[i], u.Y[i], u.Z[i]);
    }

    /// <summary>
    /// Mimic i springs on unit <paramref name="t"/> (an index, or -1 for nobody in particular): it is awake, its first bite ready,
    /// and goes for t. Whoever sees it spring knows it from then on.
    /// </summary>
    private void Spring(int i, int t)
    {
        var u = U;
        if (u.Posing[i] == 0) return;
        var chest = ChestOf(i);
        u.Posing[i] = 0;
        u.Asleep[i] = 0;
        u.Snap[i] = SnapTicks;
        u.Cooldown[i] = 0;
        MimicsSprung++;
        if (chest == null) return;
        chest.SprungAt = _sim.Tick;
        chest.CalmUntil = _sim.Tick + (Def(i).Mimic?.SettleTicks ?? 0);
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        for (int p = 0; p < Simulation.WildPlayer; p++)
            if (!_sim.Fog || _sim.Vision.Sees(p, x, z)) chest.KnownBy |= 1 << p;
        Moment(chest, ChestMomentKind.Sprung, u.X[i], u.Y[i], u.Z[i], t >= 0 ? u.Id[t] : 0);
        if (t >= 0)
        {
            Attack(i, t);
            int owner = u.Owner[t];
            if ((uint)owner < Simulation.WildPlayer)
            {
                chest.KnownBy |= 1 << owner;
                _sim.Events.Chest(owner, GameEventKind.MimicSprung, chest, x, u.Y[i], z, u.Id[t]);
            }
        }
    }

    /// <summary>Posing mimic i was hurt (by unit <paramref name="by"/>, an index or -1): it springs on whoever hurt it (the combat system calls this).</summary>
    internal void Stung(int i, int by)
    {
        if (U.Posing[i] == 0) return;
        Spring(i, by >= 0 && by < U.Count && U.Hp[by] > 0 && !IsWild(by) ? by : -1);
    }

    /// <summary>
    /// Mimic i is striking unit t: true while its first bite since it sprang is still to land, so it bites harder
    /// (<see cref="MimicDef.Bite"/>).
    /// </summary>
    internal static bool Snapping(UnitStore u, int i, UnitDef def) => def.Mimic != null && u.Snap[i] > 0;

    /// <summary>Mimic i's blow landed on unit t: its first bite holds t fast in its jaws (<see cref="MimicDef.HoldTicks"/>).</summary>
    internal void Bit(int i, UnitDef def, int t)
    {
        var u = U;
        if (u.Snap[i] == 0 || def.Mimic is not { } mimic) return;
        u.Snap[i] = 0;
        MimicBites++;
        if (ChestOf(i) is { } chest) Moment(chest, ChestMomentKind.Bite, u.X[t], u.Y[t], u.Z[t], u.Id[t]);
        if (mimic.HoldTicks > 0 && _sim.Combat.Staggerable(t)) u.Stunned[t] = Math.Max(u.Stunned[t], mimic.HoldTicks);
    }

    /// <summary>True if the player can send any of these units (indexes) to open the chest (index) now.</summary>
    public bool CanOpen(int player, int chest, IEnumerable<int> units)
    {
        if (chest < 0 || chest >= _chests.Count || !LooksShut(_chests[chest])) return false;
        foreach (int i in units)
            if (i >= 0 && i < U.Count && U.Owner[i] == player && _sim.Ruins.CanSearch(i)) return true;
        return false;
    }

    /// <summary>The player's units that can open chests walk to the chest to open it.</summary>
    internal void Apply(OpenChestCommand c)
    {
        if (c.Chest < 0 || c.Chest >= _chests.Count) return;
        var chest = _chests[c.Chest];
        if (!LooksShut(chest)) return; // opened already, or its mimic is awake (or dead)
        var u = U;
        var (cx, cy, cz) = ChestAt(chest);
        int x = cx.FloorToInt(), z = cz.FloorToInt();
        if ((uint)c.PlayerId <= Simulation.WildPlayer) chest.Wait[c.PlayerId] = 0;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!_sim.Ruins.CanSearch(i)) continue;
            _openers.RemoveAll(o => o.Id == u.Id[i]);
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            _openers.Add((u.Id[i], chest.Index, c.PlayerId));
            if (!AtChest(i, chest)) _sim.SendUnit(i, x, z, cy);
            else u.Order[i] = UnitOrder.Idle;
        }
    }

    /// <summary>The player's units among the command's stop going to open a chest (they were given another order).</summary>
    internal void ReleaseOpeners(UnitsCommand c)
    {
        if (_openers.Count == 0) return;
        foreach (int i in _sim.OwnedUnits(c))
        {
            int id = U.Id[i];
            _openers.RemoveAll(o => o.Id == id);
        }
    }

    /// <summary>True if unit i (one of the player's) is on its way to open a chest, or prying one.</summary>
    public bool Opening(int i) => (uint)i < (uint)U.Count && _openers.Exists(o => o.Id == U.Id[i]);

    /// <summary>The chest (index) unit i is on its way to open, or -1.</summary>
    public int OpeningChest(int i)
    {
        if ((uint)i >= (uint)U.Count) return -1;
        int id = U.Id[i];
        foreach (var o in _openers)
            if (o.Id == id) return o.Chest;
        return -1;
    }

    /// <summary>How far the player's prying of the chest has got, in percent.</summary>
    public int PryPercent(int player, TreasureChest chest) => (uint)player <= Simulation.WildPlayer ? chest.Pry[player] * 100 / PryTicks : 0;

    /// <summary>True if unit i stands within <see cref="ChestReach"/> of the chest (and a level of it).</summary>
    public bool AtChest(int i, TreasureChest chest)
    {
        var u = U;
        var (cx, cy, cz) = ChestAt(chest);
        return Math.Abs(u.X[i].FloorToInt() - cx.FloorToInt()) <= ChestReach && Math.Abs(u.Z[i].FloorToInt() - cz.FloorToInt()) <= ChestReach
            && Math.Abs(u.Y[i] - cy) <= 1;
    }

    /// <summary>
    /// Each tick: posing mimics sleep on and mend, awake ones guard their spot and go back to posing once calm; openers walk up to
    /// their chest and pry it (or are bitten); every <see cref="ChestLookTicks"/> the players' units look the chests near them over.
    /// </summary>
    private void StepChests()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _chestMoments.Count && tick - _chestMoments[old].Tick > ChestMomentTicks) old++;
        if (old > 0) _chestMoments.RemoveRange(0, old);
        foreach (var chest in _chests)
        {
            if (chest.Opened || chest.Mimic == 0) continue;
            int i = u.IndexOf(chest.Mimic);
            if (i < 0 || u.Hp[i] <= 0 || !IsWild(i))
            {
                // Dead (or tamed): the chest lies open, its hoard paid to whoever killed it.
                chest.Opened = true;
                chest.OpenedAt = tick;
                if (i >= 0) u.Posing[i] = u.Snap[i] = 0;
                continue;
            }
            StepMimic(i, chest, tick);
        }
        if (_openers.Count > 0) StepOpeners();
        if (tick % ChestLookTicks == 3) LookOverChests();
    }

    private void StepMimic(int i, TreasureChest chest, long tick)
    {
        var u = U;
        var mimic = Def(i).Mimic!;
        if (u.Snap[i] > 0) u.Snap[i]--;
        if (u.Posing[i] > 0)
        {
            u.Asleep[i] = Math.Max(u.Asleep[i], PoseSleep);
            if (mimic.Mend > 0 && (tick + u.Id[i]) % Simulation.TicksPerSecond == 0)
                u.Hp[i] = Math.Min(_sim.MaxHpOf(i), u.Hp[i] + mimic.Mend);
            return;
        }
        Fix64 dx = u.X[i] - Fix64.FromInt(chest.X), dz = u.Z[i] - Fix64.FromInt(chest.Z);
        Fix64 d2 = dx * dx + dz * dz, leash = Fix64.FromInt(mimic.Leash);
        if (u.Target[i] != 0)
        {
            // Fighting: too far from home it gives up and scuttles back.
            if (d2 > leash * leash) GoHome(i, chest);
            else chest.CalmUntil = tick + mimic.SettleTicks;
            return;
        }
        if (u.Order[i] == UnitOrder.Chase) return;
        int foe = MimicFoe(i, chest, mimic);
        if (foe >= 0)
        {
            Attack(i, foe);
            chest.CalmUntil = tick + mimic.SettleTicks;
            return;
        }
        bool home = Math.Abs(u.X[i].FloorToInt() - chest.X) <= 0 && Math.Abs(u.Z[i].FloorToInt() - chest.Z) <= 0;
        if (!home)
        {
            GoHome(i, chest);
            return;
        }
        if (u.Order[i] == UnitOrder.Idle && tick >= chest.CalmUntil) Pose(i, chest);
    }

    private void GoHome(int i, TreasureChest chest)
    {
        var u = U;
        if (u.Order[i] == UnitOrder.Move && u.OrderX[i] == chest.X && u.OrderZ[i] == chest.Z) return;
        u.ClearCombat(i);
        _sim.SendUnit(i, chest.X, chest.Z, chest.Y);
        u.ArriveRadius[i] = Fix64.FromRatio(3, 10);
    }

    /// <summary>The foe nearest awake mimic i within its <see cref="MimicDef.Guard"/> of its spot (not beaten, aboard or game), or -1.</summary>
    private int MimicFoe(int i, TreasureChest chest, MimicDef mimic)
    {
        var u = U;
        _sim.Combat.Near(Fix64.FromInt(chest.X), chest.Y, Fix64.FromInt(chest.Z), Fix64.FromInt(mimic.Guard), GuardHeight, u.Owner[i], allies: false, _near);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int j in _near)
        {
            if (u.Subdued[j] || u.Hp[j] <= 0 || u.Aboard[j] != 0 || IsWild(j) || Spared(j) || u.Guise[j] != 0 || Def(j).IsGame) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i], d = dx * dx + dz * dz;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best])) (best, bestD) = (j, d);
        }
        return best;
    }

    /// <summary>
    /// Openers walk up to their chest; one that has another order, is fighting, can no longer open it, or stopped short gives up.
    /// A chest its player has found out for a mimic is no chest to them: their openers fall on it instead (caught napping, if it
    /// still poses). At the chest, the first of a party there waits for the rest still on their way, up to
    /// <see cref="PartyWaitTicks"/>. Then a mimic springs on the first to reach for it; a real chest is pried by each player's
    /// openers, one tick of work a tick, and opens for the first player to reach <see cref="PryTicks"/> (in chest order, then
    /// opener order).
    /// </summary>
    private void StepOpeners()
    {
        var u = U;
        Span<bool> pried = stackalloc bool[Simulation.WildPlayer + 1];
        Span<int> waited = stackalloc int[Simulation.WildPlayer + 1]; // the chest (index + 1) each player's wait was counted on this tick
        for (int k = 0; k < _openers.Count; k++)
        {
            var (id, c, player) = _openers[k];
            var chest = _chests[c];
            int i = u.IndexOf(id);
            if (i >= 0 && chest.IsMimic && chest.Knows(player) && u.Owner[i] == player && LooksShut(chest)
                && u.IndexOf(chest.Mimic) is var m && m >= 0)
            {
                // Found out: strike it rather than reach for its lid.
                _openers.RemoveAt(k--);
                _sim.Combat.Apply(new AttackCommand(player, new[] { id }, chest.Mimic));
                continue;
            }
            var (cx, _, cz) = ChestAt(chest);
            bool walking = i >= 0 && u.Order[i] == UnitOrder.Move && u.OrderX[i] == cx.FloorToInt() && u.OrderZ[i] == cz.FloorToInt();
            bool at = i >= 0 && AtChest(i, chest);
            bool stays = i >= 0 && u.Owner[i] == player && _sim.Ruins.CanSearch(i) && LooksShut(chest) && u.Target[i] == 0
                && u.Job[i] == UnitJob.None && (walking || (u.Order[i] == UnitOrder.Idle && at));
            if (!stays)
            {
                _openers.RemoveAt(k--);
                continue;
            }
            if (!at) continue;
            if (walking) u.Order[i] = UnitOrder.Idle; // close enough: it stops and reaches for the lid
            if (chest.Wait[player] < PartyWaitTicks && PartyComing(chest, player))
            {
                // The rest of its party is on its way: it stands by the chest (looking it over) until they come.
                if (waited[player] != c + 1)
                {
                    waited[player] = c + 1;
                    chest.Wait[player]++;
                }
                continue;
            }
            if (chest.Mimic != 0)
            {
                // The lid flies open on teeth.
                _openers.RemoveAt(k--);
                Spring(u.IndexOf(chest.Mimic), i);
                continue;
            }
            if (pried[player]) continue; // another of theirs is at the lid this tick
            pried[player] = true;
            if (++chest.Pry[player] >= PryTicks) OpenChest(chest, i, player);
        }
        if (_openers.Count > 0) _openers.RemoveAll(o => _chests[o.Chest].Opened);
    }

    /// <summary>True if one of the player's openers of the chest is still walking to it.</summary>
    private bool PartyComing(TreasureChest chest, int player)
    {
        var u = U;
        foreach (var (id, c, p) in _openers)
        {
            if (c != chest.Index || p != player) continue;
            int j = u.IndexOf(id);
            if (j >= 0 && u.Hp[j] > 0 && u.Order[j] == UnitOrder.Move && !AtChest(j, chest)) return true;
        }
        return false;
    }

    /// <summary>The player's unit i pried the real chest open: its goods go into their storage nearest it.</summary>
    private void OpenChest(TreasureChest chest, int i, int player)
    {
        chest.Opened = true;
        chest.OpenedBy = player;
        chest.OpenedAt = _sim.Tick;
        chest.KnownBy |= 1 << player;
        ChestsOpened++;
        if (_sim.Economy.NearestStorage(player, chest.X, chest.Z) is { } store)
            foreach (var g in chest.Goods) store.Stock[(int)g.Good] += g.Amount;
        var (x, y, z) = ChestAt(chest);
        Moment(chest, ChestMomentKind.Opened, x, y, z, U.Id[i]);
        _sim.Events.Chest(player, GameEventKind.ChestOpened, chest, chest.X, chest.Y, chest.Z, U.Id[i]);
    }

    /// <summary>
    /// Every <see cref="ChestLookTicks"/>: each player's units (not beaten, aboard or underground) within a chest's
    /// <see cref="MimicDef.Spot"/> columns and <see cref="GuardHeight"/> levels look it over, the keenest of them for each player
    /// (keen eyes, see <see cref="ArmySystem.Keen"/>, twice as fast); at <see cref="MimicDef.NoticeTicks"/> all told the player
    /// knows whether it is a mimic, and is told if it is.
    /// </summary>
    private void LookOverChests()
    {
        if (_chests.Count == 0 || _sim.Content.Mimics.Count == 0) return;
        var u = U;
        var mimicDef = _sim.Content.Mimics[0].Mimic!;
        var grid = Players();
        Span<int> look = stackalloc int[Simulation.WildPlayer];
        Span<int> by = stackalloc int[Simulation.WildPlayer];
        foreach (var chest in _chests)
        {
            if (!LooksShut(chest)) continue;
            var def = chest.Mimic != 0 && u.IndexOf(chest.Mimic) is var m && m >= 0 ? Def(m).Mimic ?? mimicDef : mimicDef;
            var (fx, cy, fz) = ChestAt(chest);
            int cx = fx.FloorToInt(), cz = fz.FloorToInt(), r = def.Spot;
            look.Clear();
            int r2 = r * r;
            var (x0, z0, x1, z1) = grid.Cells(cx - r, cz - r, cx + r, cz + r);
            for (int gz = z0; gz <= z1; gz++)
            for (int gx = x0; gx <= x1; gx++)
            for (int j = grid.First(gx, gz); j >= 0; j = grid.Next(j))
            {
                int p = u.Owner[j];
                if ((uint)p >= Simulation.WildPlayer || chest.Knows(p) || look[p] == 2) continue;
                if (u.Subdued[j] || u.Hp[j] <= 0 || u.Aboard[j] != 0 || u.Delving[j] || Math.Abs(u.Y[j] - cy) > GuardHeight) continue;
                int dx = u.X[j].FloorToInt() - cx, dz = u.Z[j].FloorToInt() - cz;
                if (dx * dx + dz * dz > r2) continue;
                int eyes = ArmySystem.Keen(Def(j)) ? 2 : 1;
                if (eyes > look[p]) (look[p], by[p]) = (eyes, u.Id[j]);
            }
            for (int p = 0; p < Simulation.WildPlayer; p++)
            {
                if (look[p] == 0) continue;
                chest.Watch[p] += ChestLookTicks * look[p];
                if (chest.Watch[p] < def.NoticeTicks) continue;
                chest.KnownBy |= 1 << p;
                if (chest.Mimic != 0) _sim.Events.Chest(p, GameEventKind.MimicSpotted, chest, cx, cy, cz, by[p]);
            }
        }
    }

    /// <summary>Mimic i, posing as the chest, was killed by the player's units: its lid falls open on its hoard (paid as its bounty).</summary>
    private void Slain(int i, TreasureChest chest, int player)
    {
        var u = U;
        chest.Opened = true;
        chest.OpenedAt = _sim.Tick;
        chest.OpenedBy = player;
        u.Posing[i] = u.Snap[i] = 0;
        Moment(chest, ChestMomentKind.Died, u.X[i], u.Y[i], u.Z[i]);
        if ((uint)player < Simulation.WildPlayer)
        {
            chest.KnownBy |= 1 << player;
            _sim.Events.Chest(player, GameEventKind.MimicSlain, chest, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), 0);
        }
    }

    /// <summary>Test mode: a chest at column (x, z), a mimic posing as one if <paramref name="mimic"/>.</summary>
    public TreasureChest? PlaceChestForTest(int x, int z, bool mimic) =>
        _sim.Content.Mimics.Count == 0 ? null : AddChest(x, z, mimic ? _sim.Content.Mimics[0] : null);

    private void HashChests(Action<long> mix)
    {
        mix(_chests.Count);
        foreach (var c in _chests)
        {
            mix(c.X); mix(c.Y); mix(c.Z); mix(c.Mimic); mix(c.Opened ? 1 : 0); mix(c.OpenedBy); mix(c.OpenedAt); mix(c.KnownBy);
            mix(c.SprungAt); mix(c.CalmUntil);
            foreach (int w in c.Watch) mix(w);
            foreach (int w in c.Pry) mix(w);
            foreach (int w in c.Wait) mix(w);
        }
        mix(_openers.Count);
        foreach (var (id, chest, player) in _openers) { mix(id); mix(chest); mix(player); }
        mix(MimicsSprung); mix(MimicBites); mix(ChestsOpened);
    }
}
