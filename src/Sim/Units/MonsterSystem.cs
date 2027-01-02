using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>A monster lair: a den in the wild and the pack that guards it (see <see cref="MonsterSystem"/>).</summary>
public sealed class Lair
{
    internal Lair(int id, UnitDef monster, int x, int y, int z)
    {
        Id = id;
        Monster = monster;
        X = x;
        Y = y;
        Z = z;
        HomeX = x;
        HomeY = y;
        HomeZ = z;
    }

    public int Id { get; }
    /// <summary>The kind of monster that lives here; its <see cref="UnitDef.Lair"/> says how the lair works.</summary>
    public UnitDef Monster { get; }
    /// <summary>The den's column.</summary>
    public int X { get; }
    public int Z { get; }
    /// <summary>The level a unit standing at the den has its feet at.</summary>
    public int Y { get; }
    /// <summary>The pack's monsters (ids) still in the wild, in spawn order.</summary>
    public IReadOnlyList<int> Pack => PackIds;
    /// <summary>The pack is gone: each of its monsters was killed or beaten.</summary>
    public bool Cleared { get; internal set; }
    /// <summary>The player whose unit got the last of the pack, once the lair is cleared; otherwise -1.</summary>
    public int ClearedBy { get; internal set; } = -1;
    /// <summary>
    /// The goods the lair paid <see cref="ClearedBy"/> when it was cleared (its <see cref="LairDef.Reward"/>), or none: a
    /// faction that tames monsters keeps the beaten beasts instead, and with no storage there is nowhere to put them.
    /// </summary>
    public GoodAmount[] Spoils { get; internal set; } = Array.Empty<GoodAmount>();
    /// <summary>A player used the den once the lair was cleared (see <see cref="MonsterSystem"/>): it is gone from the map.</summary>
    public bool Used { get; internal set; }
    /// <summary>The player who used the den, or -1.</summary>
    public int UsedBy { get; internal set; } = -1;
    /// <summary>
    /// The players (a bit each) who tamed a beast of this pack rather than killing it: they keep the beast
    /// instead of the den's relic (see <see cref="MonsterSystem.DenUse"/>).
    /// </summary>
    public long TamedBy { get; internal set; }
    /// <summary>True if the player tamed a beast of this pack.</summary>
    public bool Tamed(int player) => player >= 0 && player < 64 && (TamedBy & (1L << player)) != 0;
    /// <summary>The building put up on the den when it was used, or 0.</summary>
    public int Building { get; internal set; }
    /// <summary>
    /// The wild side's totem at the den (see <see cref="LairDef.Totem"/>), a building id, or 0 for a lair with none.
    /// It stays set once the totem is down; the lair is cleared then.
    /// </summary>
    public int Totem { get; internal set; }
    /// <summary>
    /// An elder lair of the frontier (see MonsterSystem.Frontier.cs): its pack is bigger than its monster's usual one and
    /// clearing it pays more.
    /// </summary>
    public bool Elder { get; internal set; }
    // The player whose unit last struck the totem, or -1.
    internal int TotemHitBy = -1;

    /// <summary>
    /// How far from the den (blocks) the pack roams (see <see cref="LairDef.Roam"/>), or 0 if it stays home: only
    /// the lairs spread across the map roam.
    /// </summary>
    public int Roam { get; internal set; }
    /// <summary>
    /// Where the pack is at home now: the den, or for a pack that roams the spot it wandered to last. It guards
    /// round here, and its leash is measured from here.
    /// </summary>
    public int HomeX { get; internal set; }
    public int HomeY { get; internal set; }
    public int HomeZ { get; internal set; }
    // The tick a roaming pack next moves on, if it is not fighting.
    internal long NextRoam;
    /// <summary>The tick the next monster is born to a growing pack (see <see cref="LairDef.GrowTicks"/>), or 0 if it never grows.</summary>
    public long NextBirth { get; internal set; }
    /// <summary>
    /// The tick this lair next tries to found a new one (see <see cref="LairDef.SpreadTicks"/>), or 0 if it never does:
    /// only lairs spread across the map, and those they founded, spread.
    /// </summary>
    public long NextSpread { get; internal set; }
    /// <summary>The lair whose pack founded this one (see <see cref="LairDef.SpreadTicks"/>), or 0 for one placed at match start.</summary>
    public int Parent { get; internal set; }

    internal readonly List<int> PackIds = new();
    /// <summary>The pack's monsters (ids) following a blood trail, in the order they picked it up.</summary>
    internal readonly List<int> TrackerIds = new();
    /// <summary>The pack's monsters (ids) following a blood trail (see <see cref="UnitDef.TracksBlood"/>), in the order they picked it up.</summary>
    public IReadOnlyList<int> Trackers => TrackerIds;
    // The player whose unit last killed or beat one of the pack, or -1.
    internal int LastBeatenBy = -1;
    /// <summary>The lair whose pack killed the last of this one's, if a wild one did (see MonsterSystem.Wilds.cs); 0 if not.</summary>
    internal int LastBeatenByLair;
    /// <summary>The tick the pack is riled until, struck by a player's unit (see <see cref="MonsterSystem.Riled"/>).</summary>
    public long RiledUntil { get; internal set; }
    /// <summary>Rivals and prey the pack has killed (see MonsterSystem.Wilds.cs).</summary>
    public int Kills { get; internal set; }
    /// <summary>The lair of the pack that took over or moved into this cleared den (its den gone), or 0.</summary>
    public int TakenBy { get; internal set; }
    /// <summary>The tick the lair was cleared.</summary>
    public long ClearedAt { get; internal set; }
    /// <summary>True while the pack is in a fight it picked with a rival kind (see MonsterSystem.Wilds.cs).</summary>
    public bool Feuding { get; internal set; }
    /// <summary>The tick before which the pack picks no new fight with a rival kind: it licks its wounds after one.</summary>
    public long NextFeud { get; internal set; }
    /// <summary>
    /// For a lair that lurks (see <see cref="LairDef.Lurk"/>): the shallow-water columns by the den its pack waits in,
    /// nearest the den first, one for each monster of the pack (the k-th of <see cref="Pack"/> waits in the k-th, round
    /// again if there are fewer); empty if there is no water near enough, and then the pack waits on the bank.
    /// </summary>
    public IReadOnlyList<(int X, int Y, int Z)> Pools => PoolSpots;
    internal readonly List<(int X, int Y, int Z)> PoolSpots = new();
    /// <summary>
    /// For a gargoyle roost (its monster <see cref="UnitDef.Stone"/>; see <c>MonsterSystem.Gargoyles.cs</c>): the plinth each
    /// of its pack perches on, where its feet are (the k-th of <see cref="Pack"/> spawned on the k-th).
    /// </summary>
    public IReadOnlyList<(int X, int Y, int Z)> Perches => PerchSpots;
    internal readonly List<(int X, int Y, int Z)> PerchSpots = new();
    /// <summary>For a gargoyle roost: true once night has fallen on it and until the next dawn (see <c>MonsterSystem.Gargoyles.cs</c>).</summary>
    public bool RoostNight { get; internal set; }

    /// <summary>
    /// For a lair that raids (see <see cref="LairDef.Raid"/>): the tick it next sends a raiding party out, or 0 if it
    /// never does.
    /// </summary>
    public long NextRaid { get; internal set; }
    /// <summary>The tick the raid out now gives up (its raiders still on their way turn for home), or 0 with none out.</summary>
    public long RaidEnds { get; internal set; }
    /// <summary>The player the raid out now is after, or -1.</summary>
    public int RaidPlayer { get; internal set; } = -1;
    /// <summary>The storage building the raid out now is after, or 0.</summary>
    public int RaidTarget { get; internal set; }
    /// <summary>The pack's monsters (ids) out on a raid, in the order they were sent; the lair's guarding leaves them be.</summary>
    public IReadOnlyList<int> Raiders => RaiderIds;
    internal readonly List<int> RaiderIds = new();
    /// <summary>What each raider carries home (raider id, good, amount), by raider id.</summary>
    public IReadOnlyList<(int Id, Good Good, int Amount)> Loads => LoadList;
    internal readonly List<(int Id, Good Good, int Amount)> LoadList = new();
    /// <summary>
    /// A burrowing lair's raiders a listening post drove up on this raid (ids, ascending): they walk the rest of it (see
    /// <c>MonsterSystem.Burrows.cs</c>).
    /// </summary>
    public IReadOnlyList<int> Walkers => WalkerIds;
    internal readonly List<int> WalkerIds = new();
    /// <summary>True once the ground has rumbled under the town a burrowing lair's raid is coming for (this raid).</summary>
    public bool Rumbled { get; internal set; }
    /// <summary>
    /// Goods the raiders brought home, by <see cref="Good"/>: whoever clears the lair takes them back with its reward.
    /// </summary>
    public int[] Hoard { get; } = new int[Goods.Count];

    /// <summary>
    /// For a lair that hunts by night (see <see cref="LairDef.Hunt"/>): its pack lies asleep at the den now (by day, with
    /// nobody having hurt it since it lay down).
    /// </summary>
    public bool Sleeping { get; internal set; }
    /// <summary>The tick a pack woken by day lies down again if nothing more rouses it, or 0.</summary>
    public long RousedUntil { get; internal set; }

    /// <summary>For a roaming boss (see <see cref="LairDef.Rampage"/>): what it is doing now.</summary>
    public RampageState Rampage { get; internal set; }
    /// <summary>The tick the boss next sets out (asleep or resting), gives up its march, or leaves the town it smashes; or 0.</summary>
    public long RampageTick { get; internal set; }
    /// <summary>The player whose town the boss is going for or smashing now, or last did; -1 before its first rampage.</summary>
    public int RampagePlayer { get; internal set; } = -1;
    /// <summary>The building the boss is going for or smashing now (an id), or 0.</summary>
    public int RampageTarget { get; internal set; }
    /// <summary>Towns the boss has reached and smashed.</summary>
    public int Rampages { get; internal set; }
    /// <summary>For a dragon's lair (see <see cref="UnitDef.Dragon"/>): gold the players' workers have stolen from its hoard.</summary>
    public int Stolen { get; internal set; }
    /// <summary>For a dragon's lair: the player who robbed it while it slept, whose town it goes for when it wakes; -1 for none.</summary>
    public int Thief { get; internal set; } = -1;
    /// <summary>For a dragon's lair: everyone has been warned it is about to set out (this time).</summary>
    public bool Stirred { get; internal set; }

    /// <summary>For a barrow (see <see cref="LairDef.Barrow"/>): the storage building (an id) its dead walk on tonight, or 0.</summary>
    public int WalkTarget { get; internal set; }
    /// <summary>For a barrow: the player whose storage its dead walk on tonight, or last did; -1 before they first walk.</summary>
    public int WalkPlayer { get; internal set; } = -1;
    /// <summary>For a barrow: nights its dead have set out on a town.</summary>
    public int Walks { get; internal set; }
    /// <summary>For a barrow: the player whose unit is saying the rite at it now, or -1.</summary>
    public int RiteBy { get; internal set; } = -1;
    /// <summary>For a barrow: ticks of the rite said so far without a break (see <see cref="BarrowDef.RiteTicks"/>).</summary>
    public int Rite { get; internal set; }
    /// <summary>For a barrow: the rite was said to the end and it is laid to rest; it is cleared, and its dead crumble.</summary>
    public bool Consecrated { get; internal set; }
    /// <summary>For a barrow: the tick from which its dead walk by night (its <see cref="BarrowDef.FirstTicks"/>, sooner in test mode).</summary>
    public long WalkFrom { get; internal set; }
    /// <summary>For a bandit hideout: what its party is doing now (see <see cref="LairDef.Waylay"/>).</summary>
    public WaylayState Waylay { get; internal set; }
    /// <summary>For a bandit hideout: where its party lies in wait, or last did.</summary>
    public int WaylayX { get; internal set; }
    public int WaylayY { get; internal set; }
    public int WaylayZ { get; internal set; }
    /// <summary>For a bandit hideout: the caravan or cart (unit id) its party fell on, while robbing it; 0 otherwise.</summary>
    public int WaylayPrey { get; internal set; }
    /// <summary>For a bandit hideout: how many caravans and carts its parties have fallen on.</summary>
    public int Ambushes { get; internal set; }
    /// <summary>For a bandit hideout: goods its parties have taken off caravans and carts, in all.</summary>
    public int Robbed { get; internal set; }
    /// <summary>Loads its flyers have snatched off the players' workers and carts (see <c>MonsterSystem.Flyers.cs</c>).</summary>
    public int Snatched { get; internal set; }
    // For a bandit hideout: the players (one bit each) told of the party lying in wait now.
    internal int Warned;
    /// <summary>For a necromancer's lair: what the necromancer is doing now (see <see cref="LairDef.Necro"/>).</summary>
    public NecroState Necro { get; internal set; }
    /// <summary>For a necromancer's lair: the tick he next looks for a battlefield to raise, while at home.</summary>
    public long NextRaise { get; internal set; }
    /// <summary>For a necromancer's lair: the battlefield he is going to or raising, or last did.</summary>
    public int FieldX { get; internal set; }
    public int FieldY { get; internal set; }
    public int FieldZ { get; internal set; }
    /// <summary>For a necromancer's lair: the tick the dead rise while he raises them, or he gives up going to the battlefield.</summary>
    public long RaiseTick { get; internal set; }
    /// <summary>For a necromancer's lair: the dead he raised still standing (ids), in the order they rose.</summary>
    public IReadOnlyList<int> Risen => RisenIds;
    internal readonly List<int> RisenIds = new();
    /// <summary>For a necromancer's lair: those of <see cref="Risen"/> marching on a town (ids), in the order they rose; the rest guard him.</summary>
    public IReadOnlyList<int> Marching => MarchIds;
    internal readonly List<int> MarchIds = new();
    /// <summary>For a necromancer's lair: the storage building (an id) his marching dead go for, or 0.</summary>
    public int MarchTarget { get; internal set; }
    /// <summary>For a necromancer's lair: the player whose storage his dead march on, or last did; -1 before they first march.</summary>
    public int MarchPlayer { get; internal set; } = -1;
    /// <summary>For a necromancer's lair: how many times he has raised the dead.</summary>
    public int Raisings { get; internal set; }
    /// <summary>For a necromancer's lair: how many of the dead he has raised, in all.</summary>
    public int Raised { get; internal set; }
    /// <summary>For a witch coven: what the witches are doing now (see <see cref="LairDef.Coven"/>).</summary>
    public CovenState Coven { get; internal set; }
    /// <summary>For a witch coven: the tick it next brews a curse (at home), or the curse it brews lands (brewing).</summary>
    public long CovenTick { get; internal set; }
    /// <summary>For a witch coven: the witches' hit points, all told, as the ritual began.</summary>
    public int BrewHp { get; internal set; }
    /// <summary>For a witch coven: how many witches stood round the cauldron as the ritual began.</summary>
    public int BrewWitches { get; internal set; }
    /// <summary>For a witch coven: the player the curse it brews now is for, or its last was; -1 before its first.</summary>
    public int HexPlayer { get; internal set; } = -1;
    /// <summary>For a witch coven: true if the curse it brews now (or its last) is on an army, false if on a town.</summary>
    public bool HexArmy { get; internal set; }
    /// <summary>For a witch coven: the cursed storage (an id) while a curse lies on a town, the one it brews against while brewing; else 0.</summary>
    public int HexTarget { get; internal set; }
    /// <summary>For a witch coven: where its curse lies or is aimed (the army's middle, or the storage's).</summary>
    public int HexX { get; internal set; }
    public int HexZ { get; internal set; }
    /// <summary>For a witch coven: the tick the curse lying on a town lifts; 0 with none.</summary>
    public long CurseUntil { get; internal set; }
    /// <summary>For a witch coven: curses it has laid, rituals of its broken, food its curses rotted, and units they hexed.</summary>
    public int Curses { get; internal set; }
    public int Broken { get; internal set; }
    public int Rotted { get; internal set; }
    public int Hexed { get; internal set; }
    /// <summary>For a warlord's camp: what the warlord is doing now (see <see cref="LairDef.Warlord"/>).</summary>
    public WarlordState Warlord { get; internal set; }
    /// <summary>For a warlord's camp: the tick he next sets out (at his camp), or his hunt ends (out on one).</summary>
    public long WarlordTick { get; internal set; }
    /// <summary>For a warlord's camp: which of the data's <see cref="WarlordDef.Chiefs"/> he is (picked from the map's seed).</summary>
    public int Chief { get; internal set; }
    /// <summary>For a warlord's camp: the player he hunts, or -1 before his first hunt.</summary>
    public int Rival { get; internal set; } = -1;
    /// <summary>For a warlord's camp: his warband (ids), in the order they joined.</summary>
    public IReadOnlyList<int> Band => BandIds;
    internal readonly List<int> BandIds = new();
    /// <summary>For a warlord's camp: how many times he got away.</summary>
    public int Escapes { get; internal set; }
    /// <summary>For a warlord's camp: how many hunts he has set out on.</summary>
    public int Hunts { get; internal set; }
    /// <summary>For a warlord's camp: the troops his warband learned to stand against, from the hunts it came home from.</summary>
    public WarbandFoe Prepared { get; internal set; }
    /// <summary>For a warlord's camp: hits his warband and he took this hunt, by <see cref="WarbandFoe"/>.</summary>
    public int[] Tally { get; } = new int[4];
    /// <summary>For a warlord's camp: the player whose unit last hurt him or his warband, or -1.</summary>
    public int HurtBy { get; internal set; } = -1;
    /// <summary>For a warlord's camp: he is cornered (hurt with nowhere to run, or run out of escapes) and fights to the death.</summary>
    public bool LastStand { get; internal set; }
    /// <summary>For a warlord's camp: the tick the next recruit joins, while the camp stands.</summary>
    public long NextRecruit { get; internal set; }
    /// <summary>For a warlord's camp: recruits mustered in all.</summary>
    public int Recruited { get; internal set; }
    /// <summary>For a warlord's camp: what he is going after on his hunt: a unit's id, or a building's as its negative; 0 for nothing.</summary>
    public int Prey { get; internal set; }
    // A barrow placed with the map raises its dead at its first step (see MonsterSystem.Barrows.cs), so the units spawned
    // while a match is set up keep the ids they would have without barrows.
    internal bool Unrisen;
}

/// <summary>What a warlord is doing (see <see cref="LairDef.Warlord"/>).</summary>
public enum WarlordState : byte
{
    /// <summary>At his war camp, mustering his warband and healing, till it is time to hunt.</summary>
    Mustering,
    /// <summary>Out after his rival with his warband.</summary>
    Hunting,
    /// <summary>Beaten: running for his camp, his warband covering him.</summary>
    Fleeing,
    /// <summary>The hunt is over: going home to his camp, fighting on the way.</summary>
    Returning,
}

/// <summary>What a roaming boss is doing (see <see cref="LairDef.Rampage"/>).</summary>
public enum RampageState : byte
{
    /// <summary>Asleep at its den, waiting for its first rampage; it guards the den as any pack does.</summary>
    Asleep,
    /// <summary>Crossing the map to a player's town, fighting whatever it meets on the way.</summary>
    Marching,
    /// <summary>Smashing the buildings of the town it reached.</summary>
    Ravaging,
    /// <summary>Going home to its den.</summary>
    Returning,
    /// <summary>Resting at its den between rampages, healing; it guards the den as any pack does.</summary>
    Resting,
}

/// <summary>
/// Wild monsters, and the Orcs' taming of them. Monsters belong to no player: they are the wild side,
/// <see cref="Simulation.WildPlayer"/>, which fights everyone. They live in lairs: every match has one on the
/// way from each start area to the map centre (<see cref="PlaceAtStarts"/>), and more are spread across the map by
/// biome (<see cref="PlaceWild"/>): a den with a pack around it. The
/// pack guards its den: a monster with nothing to do goes after the unit nearest the den within the lair's
/// guard radius (<see cref="LairDef.Guard"/>), workers included, and walks back to the den when there is none.
/// One lured further than the leash (<see cref="LairDef.Leash"/>) breaks off and goes home. Monsters never break
/// and rout (see <see cref="CombatSystem"/>).
///
/// A faction that tames monsters (<see cref="Content.FactionDef.TamesMonsters"/>, the Orcs) does not kill
/// them: a wild monster one of its units would kill is beaten instead (<see cref="UnitStore.Subdued"/>). It
/// is the player's now, with 1 hit point left, but it takes no orders and does not fight until the player
/// chooses (<see cref="TameCommand"/>): recruit it, and it joins the army at half its hit points; or ride it, and the
/// nearest of the player's units that can (<see cref="UnitDef.Ride"/>), within <see cref="RideRange"/>, climbs
/// on and becomes the rider type, keeping its share of hit points, while the monster is gone. Nobody goes
/// after a beaten monster on their own, though an attack order or a stray blast can still kill it.
///
/// A lair is cleared when its pack is gone. If the player whose unit got the last of the pack does not tame
/// monsters, they get the lair's reward (<see cref="LairDef.Reward"/>) in their storage nearest the den. A lair with a
/// totem (<see cref="LairDef.Totem"/>, the giant spiders' at the bottom of their hill caves) is cleared only when the
/// totem is knocked down, and its reward goes to the player who struck it last.
///
/// A cleared den can then be used, once, by any player with a unit within <see cref="DenRange"/> of it whose
/// faction has a prize for beating that monster (<see cref="LairDef.Prizes"/>, see <see cref="DenCommand"/>):
/// a building put up on the den, a site their workers build (the Orcs' wolf lodge at a wolf den, anyone's boar
/// pen at a boar wallow); a form, which the nearest of the units that can take it takes (the Settlers'
/// Wolfheart); or a relic, which the nearest of the fighting units without one takes up (anyone's giant's
/// heart; not for a side that tamed a beast of the pack, see <see cref="NoteTamed"/>). The den is gone from the map either way.
/// All numbers are starting guesses to be tuned in playtests.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Ticks between a lair's looks at its pack and the units near it (spread over lairs by id).</summary>
    public const int GuardInterval = 4;
    /// <summary>Most levels between a den and a unit its pack goes after.</summary>
    public const int GuardHeight = 4;
    /// <summary>A monster with nothing to do further than this from its den (blocks) walks back to it.</summary>
    public const int HomeRadius = 4;
    /// <summary>How near a beaten monster (blocks) a unit has to be to climb on and ride it.</summary>
    public const int RideRange = 12;
    /// <summary>The furthest a start area's lair is from it (blocks), toward the map centre and at most two thirds of the way.</summary>
    public const int LairDistance = 40;
    /// <summary>The nearest a start area's lair can be to it (blocks); with no ground for a den further out, there is no lair.</summary>
    public const int MinLairDistance = 20;
    /// <summary>The fewest columns between a den and a building.</summary>
    public const int BuildingGap = 10;
    /// <summary>How near a cleared den (blocks) one of a player's units has to be for them to use it.</summary>
    public const int DenRange = 8;
    /// <summary>
    /// How far from its den (blocks) a monster that tracks blood (<see cref="UnitDef.TracksBlood"/>) follows a trail
    /// before it gives up and goes home: well past its usual leash.
    /// </summary>
    public const int TrackRange = 48;

    // Where a pack's monsters spawn around the den: every other column out to 8 blocks, nearest first.
    private static readonly (int X, int Z)[] PackSpots = MakePackSpots();

    private readonly Simulation _sim;
    private readonly List<Lair> _lairs = new();
    private readonly List<Lair> _herds = new();
    private readonly List<int> _home = new();
    // Lurking monsters (ids, ascending) that came up out of the water at someone and have not struck their first blow.
    private readonly List<int> _ambush = new();
    private int _nextId = 1;

    public MonsterSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;
    private VoxelWorld World => _sim.World;
    private EconomySystem Economy => _sim.Economy;
    private UnitDef Def(int i) => _sim.Content.Units[U.Def[i]];

    /// <summary>Every lair, cleared ones too, in the order they were placed.</summary>
    public IReadOnlyList<Lair> Lairs => _lairs;

    /// <summary>
    /// The herds of wild game (see <see cref="UnitDef.Game"/>, <see cref="PlaceHerds"/>), kept apart from the monster
    /// lairs: a herd guards nothing, pays no reward, leaves no den and counts for nothing that clearing a lair does.
    /// A herd shot out to the last is <see cref="Lair.Cleared"/> and gone for good.
    /// </summary>
    public IReadOnlyList<Lair> Herds => _herds;

    /// <summary>The herd wild game unit i belongs to, or null.</summary>
    public Lair? HerdOf(int i)
    {
        int id = U.Id[i];
        foreach (var herd in _herds)
            if (!herd.Cleared && herd.PackIds.Contains(id)) return herd;
        return null;
    }

    public Lair? GetLair(int id)
    {
        foreach (var lair in _lairs)
            if (lair.Id == id) return lair;
        return null;
    }

    /// <summary>True if unit i is a wild monster (it belongs to no player).</summary>
    public bool IsWild(int i) => U.Owner[i] == Simulation.WildPlayer;

    /// <summary>
    /// True if wild monster i leaves unit j alone: j is a worker whose player has a tech that spares workers (Beast
    /// lore, see <see cref="Content.TechEffectType.SpareWorkers"/>), or it knows the deep caves and is in them (the delver,
    /// see <see cref="UnitDef.CaveWise"/>), or a beast of the wood and j a druid of the Elves with Friends of the wood or of the
    /// side whose druid is winning the beast over (see <see cref="Calls(int, int)"/>). The monster does not pick it, track its blood or
    /// go after it at the den, though it still answers a worker that hits it. A city-state's guards are not monsters.
    /// </summary>
    public bool Spares(int i, int j) => IsWild(i) && U.Town[i] == 0 && (Spared(j) || Calls(i, j));

    /// <summary>
    /// True if unit j leaves wild beast i be as the beast leaves it (see <see cref="Calls(int, int)"/>): the Elves' druids do not go
    /// after the beasts of the wood on their own, nor anyone of theirs after a beast a druid of theirs is winning over. An explicit order still attacks one.
    /// </summary>
    public bool LeavesBe(int j, int i) => IsWild(i) && U.Town[i] == 0 && Calls(i, j);

    /// <summary>
    /// True if wild beast i is a beast of the wood and unit j one of those its side sends to befriend such beasts (the
    /// Elves' druids with Friends of the wood), or any unit of the side whose druid is winning the beast over now: the beast
    /// leaves it be (see <c>MonsterSystem.Befriend.cs</c>).
    /// </summary>
    private bool Calls(int i, int j) => Calls(Def(i), j) || Coaxed(i, j);

    /// <summary>True if a beast of this kind leaves unit j be (see <see cref="Calls(int, int)"/>), at its den too.</summary>
    private bool Calls(UnitDef beast, int j) => beast.Befriend != null && Def(j) == Economy.BefriendBy(U.Owner[j]);

    /// <summary>
    /// True if the wild monsters leave unit j alone (see <see cref="Spares"/>): a worker of a player with Beast lore, or a
    /// unit that knows the deep caves (<see cref="UnitDef.CaveWise"/>) while it is in them.
    /// </summary>
    private bool Spared(int j)
    {
        var def = Def(j);
        return def.Role == UnitRole.Worker && Economy.SparesWorkers(U.Owner[j]) || def.CaveWise && Economy.DeepGround(U.Y[j]);
    }

    /// <summary>Hash of the lairs (the monsters themselves are units and hash with them).</summary>
    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_nextId);
        Mix(_lairs.Count);
        foreach (var lair in _lairs)
        {
            Mix(lair.Id); Mix(lair.Monster.Index); Mix(lair.X); Mix(lair.Y); Mix(lair.Z);
            Mix(lair.Cleared ? 1 : 0); Mix(lair.ClearedBy); Mix(lair.LastBeatenBy);
            Mix(lair.Used ? 1 : 0); Mix(lair.UsedBy); Mix(lair.TamedBy); Mix(lair.Building); Mix(lair.Totem); Mix(lair.TotemHitBy);
            Mix(lair.Roam); Mix(lair.HomeX); Mix(lair.HomeY); Mix(lair.HomeZ); Mix(lair.NextRoam); Mix(lair.NextBirth);
            Mix(lair.NextSpread); Mix(lair.Parent);
            Mix(lair.LastBeatenByLair); Mix(lair.RiledUntil); Mix(lair.Kills); Mix(lair.TakenBy); Mix(lair.ClearedAt); Mix(lair.Feuding ? 1 : 0); Mix(lair.NextFeud);
            Mix(lair.PackIds.Count);
            foreach (int id in lair.PackIds) Mix(id);
            Mix(lair.TrackerIds.Count);
            foreach (int id in lair.TrackerIds) Mix(id);
            Mix(lair.PoolSpots.Count);
            foreach (var (px, py, pz) in lair.PoolSpots) { Mix(px); Mix(py); Mix(pz); }
            Mix(lair.NextRaid); Mix(lair.RaidEnds); Mix(lair.RaidPlayer); Mix(lair.RaidTarget);
            Mix(lair.RaiderIds.Count);
            foreach (int id in lair.RaiderIds) Mix(id);
            Mix(lair.LoadList.Count);
            foreach (var (id, g, n) in lair.LoadList) { Mix(id); Mix((int)g); Mix(n); }
            if (lair.Monster.Lair!.Burrow != null)
            {
                Mix(lair.Rumbled ? 1 : 0);
                Mix(lair.WalkerIds.Count);
                foreach (int id in lair.WalkerIds) Mix(id);
            }
            foreach (int n in lair.Hoard) Mix(n);
            Mix(lair.Sleeping ? 1 : 0); Mix(lair.RousedUntil);
            if (lair.Monster.Stone != null)
            {
                Mix(lair.RoostNight ? 1 : 0);
                foreach (var (px, py, pz) in lair.PerchSpots) { Mix(px); Mix(py); Mix(pz); }
            }
            Mix((int)lair.Rampage); Mix(lair.RampageTick); Mix(lair.RampagePlayer); Mix(lair.RampageTarget); Mix(lair.Rampages);
            if (lair.Monster.Dragon != null) { Mix(lair.Stolen); Mix(lair.Thief); Mix(lair.Stirred ? 1 : 0); }
            if (lair.Monster.Lair!.Waylay != null)
            {
                Mix((int)lair.Waylay); Mix(lair.WaylayX); Mix(lair.WaylayY); Mix(lair.WaylayZ); Mix(lair.WaylayPrey);
                Mix(lair.Ambushes); Mix(lair.Robbed); Mix(lair.Snatched); Mix(lair.Warned); Mix(lair.Unrisen ? 1 : 0);
            }
            if (lair.Monster.Lair!.Barrow != null)
            {
                Mix(lair.WalkTarget); Mix(lair.WalkPlayer); Mix(lair.Walks); Mix(lair.RiteBy); Mix(lair.Rite);
                Mix(lair.Consecrated ? 1 : 0); Mix(lair.Unrisen ? 1 : 0); Mix(lair.WalkFrom);
            }
            if (lair.Monster.Lair!.Necro != null)
            {
                Mix((int)lair.Necro); Mix(lair.NextRaise); Mix(lair.FieldX); Mix(lair.FieldY); Mix(lair.FieldZ); Mix(lair.RaiseTick);
                Mix(lair.RisenIds.Count);
                foreach (int id in lair.RisenIds) Mix(id);
                Mix(lair.MarchIds.Count);
                foreach (int id in lair.MarchIds) Mix(id);
                Mix(lair.MarchTarget); Mix(lair.MarchPlayer); Mix(lair.Raisings); Mix(lair.Raised); Mix(lair.Unrisen ? 1 : 0);
            }
            if (lair.Monster.Lair!.Coven != null)
            {
                Mix((int)lair.Coven); Mix(lair.CovenTick); Mix(lair.BrewHp); Mix(lair.BrewWitches); Mix(lair.HexPlayer); Mix(lair.HexArmy ? 1 : 0);
                Mix(lair.HexTarget); Mix(lair.HexX); Mix(lair.HexZ); Mix(lair.CurseUntil); Mix(lair.Curses); Mix(lair.Broken); Mix(lair.Rotted); Mix(lair.Hexed);
            }
            if (lair.Monster.Lair!.Warlord != null)
            {
                Mix((int)lair.Warlord); Mix(lair.WarlordTick); Mix(lair.Chief); Mix(lair.Rival); Mix(lair.BandIds.Count);
                foreach (int id in lair.BandIds) Mix(id);
                Mix(lair.Escapes); Mix(lair.Hunts); Mix((int)lair.Prepared);
                foreach (int n in lair.Tally) Mix(n);
                Mix(lair.HurtBy); Mix(lair.LastStand ? 1 : 0); Mix(lair.NextRecruit); Mix(lair.Recruited); Mix(lair.Prey); Mix(lair.Unrisen ? 1 : 0);
            }
        }
        Mix(_ambush.Count);
        foreach (int id in _ambush) Mix(id);
        Mix(_fed.Count);
        foreach (int id in _fed) Mix(id);
        Mix(_waiting.Count);
        foreach (int id in _waiting) Mix(id);
        MixCoves(Mix);
        HashBurrows(Mix);
        HashImpostors(Mix);
        HashPools(Mix);
        HashBefriend(Mix);
        if (_chests.Count > 0) HashChests(Mix);
        if (_comingKrakens.Count > 0) HashComingKrakens(Mix);
        if (_krakens.Count > 0) HashKrakens(Mix);
        Mix(_herds.Count);
        foreach (var herd in _herds)
        {
            Mix(herd.Id); Mix(herd.Monster.Index); Mix(herd.X); Mix(herd.Y); Mix(herd.Z); Mix(herd.Cleared ? 1 : 0);
            Mix(herd.Roam); Mix(herd.HomeX); Mix(herd.HomeY); Mix(herd.HomeZ); Mix(herd.NextRoam); Mix(herd.NextBirth);
            Mix(herd.PackIds.Count);
            foreach (int id in herd.PackIds) Mix(id);
        }
        return h;
    }

    // --- Lairs -------------------------------------------------------------------------------------

    /// <summary>
    /// Match setup: a lair for every start area, in the order of the starts, of each lair monster in turn
    /// (<see cref="Content.ContentDb.LairMonsters"/>). The den goes <see cref="LairDistance"/> blocks from the start
    /// toward the map centre (no more than two thirds of the way), or nearer where that spot is under water,
    /// too close to a building or off the map, but no nearer than <see cref="MinLairDistance"/>. Call after
    /// placing the starting buildings. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceAtStarts()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.LairMonsters;
        if (monsters.Count == 0) return placed;
        var starts = _sim.Map.Starts;
        int cx = World.SizeX / 2, cz = World.SizeZ / 2;
        for (int k = 0; k < starts.Count; k++)
        {
            var s = starts[k];
            long dx = cx - s.X, dz = cz - s.Z;
            long len = IntMath.ISqrt(dx * dx + dz * dz);
            if (len == 0) (dx, dz, len) = (1, 0, 1);
            int far = (int)Math.Min(LairDistance, len * 2 / 3);
            for (int d = far; d >= MinLairDistance; d--)
            {
                int x = s.X + (int)(dx * d / len), z = s.Z + (int)(dz * d / len);
                if (!SiteFits(x, z)) continue;
                if (Place(monsters[k % monsters.Count], x, z) is { } lair) placed.Add(lair);
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// How many times as many lairs for its size the land beyond the default map's area has
    /// (<see cref="Rts.Sim.World.RegionGenerator.DefaultSize"/>): a bigger map is not only bigger but wilder, its far reaches
    /// thick with dens.
    /// </summary>
    public const int BeyondWildness = 2;

    /// <summary>
    /// How many lairs of a monster with <paramref name="perMap"/> for each 512 by 512 blocks (<see cref="LairDef.Count"/>)
    /// a map of <paramref name="area"/> columns gets (rounded down): that many for each 512 by 512 blocks up to the
    /// default map's area, and <see cref="BeyondWildness"/> times as many for the land beyond it. The default map
    /// and smaller ones get the same as ever.
    /// </summary>
    public static int WildCount(int perMap, long area)
    {
        long usual = (long)Rts.Sim.World.RegionGenerator.DefaultSize * Rts.Sim.World.RegionGenerator.DefaultSize;
        long weighted = area <= usual ? area : usual + (area - usual) * BeyondWildness;
        return (int)(perMap * weighted / (512L * 512L));
    }

    /// <summary>The nearest a lair spread across the map (see <see cref="PlaceWild"/>) is to a start area (blocks).</summary>
    public const int WildStartGap = 100;
    /// <summary>The nearest a lair spread across the map is to any other lair or to a city-state's town (blocks).</summary>
    public const int WildGap = 40;
    /// <summary>Columns tried for each lair spread across the map before it is given up.</summary>
    private const int WildTries = 600;

    /// <summary>
    /// Match setup: the lairs spread across the map (issue #45), for each monster with a
    /// <see cref="LairDef.Biome"/> in data order, <see cref="LairDef.Count"/> of them for each 512 by 512 blocks of
    /// map (rounded down; <see cref="WildCount"/>, more beyond the default map's area). Each den is on dry ground of its biome where <see cref="SiteFits"/>, at least
    /// <see cref="WildStartGap"/> from every start and <see cref="WildGap"/> from every other lair and town, at a
    /// column picked from a random stream of the map's seed; a lair with no such column in
    /// <see cref="WildTries"/> tries is left out. Call after placing the starts' lairs and the city-states.
    /// Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceWild() => PlaceWild(raiders: false);

    /// <summary>
    /// Match setup, last of all (after the herds and the lost bands, so they are put where they were before raiding camps
    /// came): the lairs that raid (<see cref="LairDef.Raid"/>, the gnolls' war camps), spread as <see cref="PlaceWild()"/>
    /// spreads the rest, and <see cref="WildGap"/> from the herds too. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceRaiders() => PlaceWild(raiders: true);

    /// <summary>
    /// Match setup, after everything else (the quests too): the lairs that raid from under the ground
    /// (<see cref="LairDef.Burrow"/>, the rockmaws' maw pits), spread as <see cref="PlaceRaiders"/> spreads the raiding
    /// camps. Last, so every other lair, herd, band and quest is where it was before burrowers came. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceBurrowers() => PlaceWild(raiders: true, burrowers: true);

    /// <summary>
    /// Match setup, after the burrowers: the lairs whose raiders go in disguise (<see cref="LairDef.Guise"/>, the
    /// skinchangers' hollows), spread as <see cref="PlaceRaiders"/> spreads the raiding camps. Last, so everything else is
    /// where it was before them. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceSkinchangers() => PlaceWild(raiders: true, guisers: true);

    /// <summary>
    /// Match setup, last of all: the oozes' pools (<see cref="UnitDef.Ooze"/> on the lair's monster), spread as
    /// <see cref="PlaceRaiders"/> spreads the raiding camps. Last, so everything else is where it was before them. Returns
    /// the lairs placed.
    /// </summary>
    public List<Lair> PlaceOozes() => PlaceWild(raiders: true, oozes: true);

    /// <summary>Match setup, last of all: the basilisks' lairs (a monster with <see cref="UnitDef.Gaze"/>, CombatSystem.Gaze.cs), spread as the rest are. Returns the lairs placed.</summary>
    public List<Lair> PlaceBasilisks() => PlaceWild(raiders: false, gazers: true);

    private List<Lair> PlaceWild(bool raiders, bool burrowers = false, bool guisers = false, bool oozes = false, bool roosts = false, bool gazers = false)
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if ((monster.Gaze != null) != gazers || (monster.Stone != null) != roosts || (def.Raid != null) != raiders || (def.Burrow != null) != burrowers || (def.Guise != null) != guisers || (monster.Ooze != null) != oozes || def.Rampage != null || def.Sea != null || def.Barrow != null || def.Waylay != null || def.Necro != null || def.Coven != null || def.Warlord != null || def.Kraken != null) continue;
            int count = WildCount(def.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x3A1D5EEDUL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            if (def.Pass && PlaceInPasses(monster, placed) > 0) continue;
            if (def.Cave && PlaceInCaves(monster, count, placed) > 0) continue;
            var starts = _sim.Map.Starts;
            int aimed = AimedRaidCamps(def.Count, count, starts.Count);
            for (int n = 0; n < count; n++)
            {
                // A raiding camp is put in reach of each start in turn (the n-th camp the n-th start's, round again), so
                // every side is raided alike; with no ground in reach of that start it goes anywhere in its biome. On a map
                // bigger than the default one, the camps past those a start gets on it go out to the frontier instead
                // (MonsterSystem.Frontier.cs), out of reach of every start, so a bigger map is wilder without more raids at home.
                int aim = raiders && def.Raid != null && starts.Count > 0 && n < aimed ? n % starts.Count : -1;
                if (aim >= 0 && TryWild(aim)) continue;
                if (raiders && def.Raid != null && n >= aimed && TryWild(-1, far: def.Raid.Range)) continue;
                TryWild(-1);
            }

            bool TryWild(int aim, int far = 0)
            {
                for (int t = 0; t < WildTries; t++)
                {
                    int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                    if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || (raiders && NearHerd(x, z))) continue;
                    if (far > 0 && NearestStart(x, z) <= far) continue;
                    // A skin hollow keeps deep in its wood, the biome all round it, and is only marked now: it comes into
                    // the world with its first skinchanger (MonsterSystem.Skinchangers.cs).
                    if (def.Guise != null)
                    {
                        if (!DeepIn(x, z, def.Biome!.Value) || _hollows.Exists(h => IntMath.Distance(x, z, h.X, h.Z) < WildGap)) continue;
                        _hollows.Add((k, x, z, Math.Max(1, (def.Raid?.FirstTicks ?? 0) - (long)def.Pack * def.GrowTicks)));
                        return true;
                    }
                    if (aim >= 0 && !InRaidReach(x, z, aim, def.Raid!)) continue;
                    // An ooze pool is only marked now: it wells up in its swamp, the great oozes crawling out, a raid's wait before
                    // its first raid (MonsterSystem.Oozes.cs), so until then the match is played as it would be without it.
                    if (monster.Ooze != null)
                    {
                        if (_pools.Exists(h => IntMath.Distance(x, z, h.X, h.Z) < WildGap)) continue;
                        _pools.Add((k, x, z, Math.Max(1, (def.Raid?.FirstTicks ?? 0) - (def.Raid?.EveryTicks ?? 0))));
                        return true;
                    }
                    // An eyrie goes up on the hilltop: the highest ground round where it would be (MonsterSystem.Flyers.cs).
                    if (def.Perch && !Perch(ref x, ref z, def.Biome!.Value, aim, def.Raid)) continue;
                    if (Place(monster, x, z) is { } lair)
                    {
                        placed.Add(lair);
                        if (def.Roam > 0) StartRoaming(lair);
                        if (def.SpreadTicks > 0) StartSpreading(lair);
                    }
                    return true;
                }
                return false;
            }
        }
        return placed;
    }

    /// <summary>How far (blocks) the biome reaches every way round a skin hollow: it keeps deep in the wood.</summary>
    public const int HollowDepth = 12;

    // True if biome reaches HollowDepth every way (and on the diagonals) round column (x, z).
    private bool DeepIn(int x, int z, World.Biome biome)
    {
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int bx = x + dx * HollowDepth, bz = z + dz * HollowDepth;
                if (!World.InBounds(bx, 0, bz) || _sim.Map.BiomeAt(bx, bz) != biome) return false;
            }
        return true;
    }

    /// <summary>How far inside a raiding camp's range (blocks) the start it is put for lies, so the start's storage is in reach.</summary>
    public const int RaidReachMargin = 24;

    /// <summary>
    /// True if column (x, z) is nearer start <paramref name="k"/> than any other start, and no further from it than the
    /// raid's range less <see cref="RaidReachMargin"/>: a camp there raids that start.
    /// </summary>
    private bool InRaidReach(int x, int z, int k, RaidDef raid)
    {
        var starts = _sim.Map.Starts;
        int d = IntMath.Distance(x, z, starts[k].X, starts[k].Z);
        if (d > raid.Range - RaidReachMargin) return false;
        for (int j = 0; j < starts.Count; j++)
            if (j != k && IntMath.Distance(x, z, starts[j].X, starts[j].Z) <= d) return false;
        return true;
    }

    /// <summary>
    /// The giant spiders' nests in the hill caves (<see cref="RegionMap.HillCaves"/>): a lair of the monster at the bottom
    /// of each cave in map order, up to <paramref name="count"/>, its den at the back of the chamber, away from the way in,
    /// where its totem stands (<see cref="LairDef.Totem"/>). A cave within <see cref="WildStartGap"/> of a start, or within
    /// <see cref="WildGap"/> of another lair or a town, is passed over. Returns how many caves are taken (none on a map with no hill cave, and the
    /// monster is then spread over its biome instead).
    /// </summary>
    private int PlaceInCaves(UnitDef monster, int count, List<Lair> placed)
    {
        int got = 0;
        var caves = _sim.Map.HillCaves;
        for (int k = 0; k < caves.Count && got < count; k++)
        {
            var (x, y, z) = caves[k];
            if (!WildGapsFit(x, z)) continue;
            // The den at the back of the chamber: from its middle, away from the mouth.
            int dx = 0, dz = 0;
            if (k < _sim.Map.HillCaveMouths.Count)
            {
                var m = _sim.Map.HillCaveMouths[k];
                dx = Math.Sign(m.X - x);
                dz = Math.Sign(m.Z - z);
            }
            int back = Math.Max(0, Rts.Sim.World.RegionGenerator.HillCaveChamber / 2);
            if (Place(monster, x - dx * back, z - dz * back, near: y) is not { } lair) continue;
            placed.Add(lair);
            got++;
        }
        return got;
    }

    /// <summary>
    /// The wild side's totem (see <see cref="LairDef.Totem"/>) put up on the lair's den, its middle column on the den: the
    /// ground under it made solid and the room it takes cleared. Before the pack spawns, which stands round it.
    /// </summary>
    /// <summary>The glade (columns from the den) round a totem out in the open, where no tree stands.</summary>
    public const int TotemGlade = 7;
    // How far (columns) a tree's crown spreads from its trunk, for clearing a glade's leaves.
    private const int GladeCrown = 4;

    private void RaiseTotem(Lair lair, Economy.BuildingDef def)
    {
        var w = World;
        int x0 = lair.X - def.SizeX / 2, z0 = lair.Z - def.SizeZ / 2;
        int x1 = x0 + def.SizeX - 1, z1 = z0 + def.SizeZ - 1;
        if (!w.InBounds(x0, 0, z0) || !w.InBounds(x1, 0, z1) || lair.Y + def.Height >= w.SizeY) return;
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            if (!BlockInfo.IsSolid(w.Get(x, lair.Y - 1, z))) w.Set(x, lair.Y - 1, z, BlockType.Soil);
            for (int y = lair.Y; y <= lair.Y + def.Height; y++)
                if (w.Get(x, y, z) != BlockType.Air) w.Set(x, y, z, BlockType.Air);
        }
        // A totem out in the open (the giant hornets' hive in the forests) stands in a glade: no tree within
        // TotemGlade columns of the den, nor any tree's crown over it, so it is seen. One underground (the spiders') is left as it is.
        // A bandit hideout lies hidden under the trees: no glade (see MonsterSystem.Bandits.cs).
        bool open = lair.Monster.Lair!.Waylay == null;
        for (int y = lair.Y; y < w.SizeY && open; y++)
        {
            var t = w.Get(lair.X, y, lair.Z);
            open = !BlockInfo.IsSolid(t) || BlockInfo.IsTrunk(t) || BlockInfo.IsLeaves(t);
        }
        if (open)
        {
            // Trunks within the glade go, and the leaves within it; so do the crowns of the trees felled (leaves within
            // GladeCrown columns of a trunk gone), but not the leaves hard by a trunk left standing.
            int reach = TotemGlade + GladeCrown;
            var felled = new List<(int X, int Z)>();
            var kept = new List<(int X, int Z)>();
            for (int z = lair.Z - reach - 1; z <= lair.Z + reach + 1; z++)
            for (int x = lair.X - reach - 1; x <= lair.X + reach + 1; x++)
            {
                if (!w.InBounds(x, 0, z)) continue;
                bool inGlade = (x - lair.X) * (x - lair.X) + (z - lair.Z) * (z - lair.Z) <= TotemGlade * TotemGlade;
                bool any = false;
                for (int y = Math.Max(1, lair.Y - 1); y < w.SizeY; y++)
                {
                    if (!BlockInfo.IsTrunk(w.Get(x, y, z))) continue;
                    any = true;
                    if (inGlade) w.Set(x, y, z, BlockType.Air);
                }
                if (any) (inGlade ? felled : kept).Add((x, z));
            }
            for (int z = lair.Z - reach; z <= lair.Z + reach; z++)
            for (int x = lair.X - reach; x <= lair.X + reach; x++)
            {
                if (!w.InBounds(x, 0, z)) continue;
                bool clear = (x - lair.X) * (x - lair.X) + (z - lair.Z) * (z - lair.Z) <= TotemGlade * TotemGlade;
                if (!clear)
                    foreach (var (fx, fz) in felled)
                        if (Math.Abs(fx - x) <= GladeCrown && Math.Abs(fz - z) <= GladeCrown) { clear = true; break; }
                if (clear)
                    foreach (var (kx, kz) in kept)
                        if (Math.Abs(kx - x) <= 1 && Math.Abs(kz - z) <= 1) { clear = false; break; }
                if (!clear) continue;
                for (int y = Math.Max(1, lair.Y - 1); y < w.SizeY; y++)
                    if (BlockInfo.IsLeaves(w.Get(x, y, z))) w.Set(x, y, z, BlockType.Air);
            }
        }
        var b = _sim.Buildings.Add(Simulation.WildPlayer, def, x0, lair.Y, z0);
        foreach (var t in def.Blocks) w.Set(b.X + t.X, b.Y + t.Y, b.Z + t.Z, t.Block);
        b.Placed = def.Blocks.Count;
        b.Work = def.BuildTicks;
        b.State = BuildingState.Active;
        lair.Totem = b.Id;
    }

    /// <summary>True if the lair has a totem (see <see cref="Lair.Totem"/>) and it is down.</summary>
    public bool TotemDown(Lair lair) => lair.Totem != 0 && _sim.Buildings.Get(lair.Totem) == null;

    /// <summary>The lair's totem while it stands, or null.</summary>
    public Building? TotemOf(Lair lair) => lair.Totem != 0 ? _sim.Buildings.Get(lair.Totem) : null;

    /// <summary>A unit of the player's struck building b: if it is a lair's totem, the player is the one who struck it last.</summary>
    internal void TotemHit(Building b, int player)
    {
        if (player < 0 || player >= Simulation.WildPlayer || b.Owner != Simulation.WildPlayer) return;
        foreach (var lair in _lairs)
            if (lair.Totem == b.Id && !lair.Cleared) lair.TotemHitBy = player;
    }

    /// <summary>
    /// The design doc's stone giants that "guard passes": a lair of the monster in the middle of each of the map's
    /// mountain passes (<see cref="RegionMap.Passes"/>), so the short way over the hills goes past it. A pass already
    /// held by a lair of the monster (a city-state's own, within <see cref="PassHeld"/> columns) keeps that one; a
    /// pass is otherwise taken whatever towns or lairs are near, but not within <see cref="WildStartGap"/> of a start.
    /// Returns how many passes are guarded (none on a map with no pass, and the monster is then spread over its biome
    /// instead).
    /// </summary>
    private int PlaceInPasses(UnitDef monster, List<Lair> placed)
    {
        int got = 0;
        foreach (var (x, _, z) in _sim.Map.Passes)
        {
            bool held = false;
            foreach (var other in _lairs)
                if (other.Monster == monster && IntMath.Distance(x, z, other.X, other.Z) <= PassHeld) held = true;
            if (held) { got++; continue; }
            bool nearStart = false;
            foreach (var s in _sim.Map.Starts)
                if (IntMath.Distance(x, z, s.X, s.Z) < WildStartGap) nearStart = true;
            if (nearStart || !SiteFits(x, z) || Place(monster, x, z) is not { } lair) continue;
            placed.Add(lair);
            got++;
        }
        return got;
    }

    /// <summary>Columns from a pass's middle within which a lair of the pass's monster already guards it.</summary>
    public const int PassHeld = 8;

    /// <summary>The nearest a herd of wild game is placed to a start (blocks): near enough to hunt from a first town.</summary>
    public const int HerdStartGap = 48;
    /// <summary>The nearest a herd is placed to another herd, a lair or a town (blocks).</summary>
    public const int HerdGap = 32;

    /// <summary>How much further than <see cref="HerdStartGap"/> from its start a start's own herd may graze (blocks).</summary>
    public const int HerdStartSpread = 40;

    /// <summary>
    /// Match setup: the herds of wild game (<see cref="Content.ContentDb.GameAnimals"/>, in data order). First one
    /// herd of each for every start, on dry ground of its biome between <see cref="HerdStartGap"/> and
    /// <see cref="HerdStartGap"/> + <see cref="HerdStartSpread"/> blocks from it, so every town has game to hunt; then,
    /// like <see cref="PlaceWild"/>, <see cref="LairDef.Count"/> for each 512 by 512 blocks of map anywhere on their
    /// biome. Every herd keeps <see cref="HerdGap"/> from the others, the lairs and the towns, and the spots come from
    /// a random stream of their own. Every herd roams. Call last, after every lair is placed. Returns the herds placed.
    /// </summary>
    public List<Lair> PlaceHerds()
    {
        var placed = new List<Lair>();
        var game = _sim.Content.GameAnimals;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < game.Count; k++)
        {
            var animal = game[k];
            var def = animal.Lair!;
            int count = (int)(def.Count * area / (512L * 512L));
            var rng = new DeterministicRandom(_sim.Seed ^ 0x4E3D7A11UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            foreach (var start in _sim.Map.Starts)
            for (int t = 0; t < WildTries; t++)
            {
                int r = HerdStartGap + HerdStartSpread;
                int x = start.X + rng.Range(-r, r + 1), z = start.Z + rng.Range(-r, r + 1);
                if (IntMath.Distance(x, z, start.X, start.Z) > r || !World.InBounds(x, 0, z)) continue;
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !HerdSiteFits(x, z)) continue;
                if (Place(animal, x, z) is { } herd)
                {
                    placed.Add(herd);
                    if (def.Roam > 0) StartRoaming(herd);
                }
                break;
            }
            for (int n = 0; n < count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !HerdSiteFits(x, z)) continue;
                if (Place(animal, x, z) is { } herd)
                {
                    placed.Add(herd);
                    if (def.Roam > 0) StartRoaming(herd);
                }
                break;
            }
        }
        return placed;
    }

    private bool HerdSiteFits(int x, int z)
    {
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < HerdStartGap) return false;
        foreach (var lair in _lairs)
            if (IntMath.Distance(x, z, lair.X, lair.Z) < HerdGap) return false;
        foreach (var herd in _herds)
            if (IntMath.Distance(x, z, herd.X, herd.Z) < HerdGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (!town.Deep && IntMath.Distance(x, z, town.X, town.Z) < HerdGap) return false;
        if (!SiteFits(x, z)) return false;
        int y = Walk.GroundLevel(World, x, z);
        return World.Get(x, y - 1, z) is not (BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Crust or BlockType.Quicksand or BlockType.Scree or BlockType.LooseRock);
    }

    /// <summary>The smallest map (blocks across) whose cavern has monsters in it.</summary>
    public const int CavernMapSize = 384;
    /// <summary>The furthest a cavern lair is from the cavern's way in, walking (columns), and the most cells looked at.</summary>
    private const int CavernReach = 160, CavernCells = 200_000;

    /// <summary>
    /// Match setup: the lairs in the map's cavern (issue #65), for each monster with a <see cref="LairDef.Cavern"/>
    /// in data order, <see cref="LairDef.Count"/> of them. The cavern's floor is walked from its first chamber (where
    /// the way in from the surface comes down) under the roof only; a monster that lives along the cavern has its
    /// dens spread out along the walk, at (n + 1) / (count + 1) of the way to the cell furthest in, and a boss (deepest)
    /// is at that furthest cell. The den and pack stand on the cave floor. A bigger map's further caverns (issue #67,
    /// see <see cref="RegionMap.Caverns"/>) get the same, bar the boss, who lives in the main one only. No cavern, or a map smaller than
    /// <see cref="CavernMapSize"/> across (test and scripted maps), no lairs. Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceCavern()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.CavernMonsters;
        if (monsters.Count == 0 || _sim.Map.Caverns.Count == 0) return placed;
        if (World.SizeX < CavernMapSize || World.SizeZ < CavernMapSize) return placed;
        for (int c = 0; c < _sim.Map.Caverns.Count; c++)
        {
            var cave = _sim.Map.Caverns[c];
            // On a deep map the cavern's tunnel down to the deep caves is not the cavern: its lairs stay in it.
            var floor = CavernFloor(cave.X, cave.Y, cave.Z, _sim.Map.Deeps.Count > 0 ? cave.Y - CavernDrop : int.MinValue);
            _groundCache = null;
            if (floor.Count == 0) continue;
            int deepest = floor[^1].Steps;
            foreach (var monster in monsters)
            {
                var def = monster.Lair!;
                // The boss (deepest) keeps to the main cavern; a further one (issue #67) has only the others.
                if (c > 0 && def.Cavern == CavernSpot.Deepest) continue;
                for (int n = 0; n < def.Count; n++)
                {
                    int want = def.Cavern == CavernSpot.Deepest ? deepest : deepest * (n + 1) / (def.Count + 1);
                    // The first cell that far in (the floor is in walking order).
                    int k = floor.FindIndex(f => f.Steps >= want);
                    var (x, y, z, _) = floor[k < 0 ? floor.Count - 1 : k];
                    if (Place(monster, x, z, near: y) is { } lair) placed.Add(lair);
                }
            }
        }
        PlaceDeeps(monsters, placed);
        return placed;
    }

    /// <summary>How far below its first chamber (layers) a hill cavern's lairs may be, on a map with deep caves.</summary>
    public const int CavernDrop = 8;

    /// <summary>
    /// The nests in the deep caves (see <see cref="RegionMap.Deeps"/>): in every
    /// <see cref="Rts.Sim.World.RegionGenerator.DeepNestEvery"/>th chamber, a lair of a monster that lives along a cavern, taking
    /// those monsters in turn, bar a chamber under a start (within <see cref="WildStartGap"/>).
    /// </summary>
    private void PlaceDeeps(IReadOnlyList<UnitDef> monsters, List<Lair> placed)
    {
        var along = new List<UnitDef>();
        foreach (var m in monsters) if (m.Lair!.Cavern == CavernSpot.Along) along.Add(m);
        if (along.Count == 0) return;
        for (int k = 0, n = 0; k < _sim.Map.Deeps.Count; k += Rts.Sim.World.RegionGenerator.DeepNestEvery)
        {
            var (x, y, z) = _sim.Map.Deeps[k];
            bool underStart = false;
            foreach (var s in _sim.Map.Starts)
                if (IntMath.Distance(x, z, s.X, s.Z) < WildStartGap) underStart = true;
            if (underStart) continue;
            if (Place(along[n++ % along.Count], x, z, near: y) is { } lair) placed.Add(lair);
        }
    }

    /// <summary>
    /// The cave floor reachable on foot from the cavern's first chamber, staying under the roof (a solid block
    /// above, so not up the way in) and no lower than <paramref name="lowest"/>, in walking order: each cell with its
    /// steps from the start.
    /// </summary>
    public List<(int X, int Y, int Z, int Steps)> CavernFloor(int cx, int cy, int cz, int lowest = int.MinValue)
    {
        var cells = new List<(int X, int Y, int Z, int Steps)>();
        int sy = Walk.NearestStandLevel(World, cx, cz, cy, GuardHeight * 2);
        if (sy < 0 || !Roofed(cx, sy, cz)) return cells;
        var seen = new HashSet<long>();
        long Key(int x, int y, int z) => ((long)x * World.SizeY + y) * World.SizeZ + z;
        cells.Add((cx, sy, cz, 0));
        seen.Add(Key(cx, sy, cz));
        for (int head = 0; head < cells.Count && cells.Count < CavernCells; head++)
        {
            var (x, y, z, steps) = cells[head];
            if (steps >= CavernReach) continue;
            foreach (var (dx, dz) in Steps4)
            {
                int nx = x + dx, nz = z + dz;
                if (!World.InBounds(nx, 0, nz) || !Walk.TryStep(World, x, z, y, nx, nz, out int ny)) continue;
                if (ny < lowest || !Roofed(nx, ny, nz) || !seen.Add(Key(nx, ny, nz))) continue;
                cells.Add((nx, ny, nz, steps + 1));
            }
        }
        return cells;
    }

    private static readonly (int X, int Z)[] Steps4 = { (1, 0), (0, 1), (-1, 0), (0, -1) };

    // Underground: the column's ground (not counting tree tops) is well above a unit standing with its feet at y.
    private int[]? _groundCache;
    private bool Roofed(int x, int y, int z)
    {
        _groundCache ??= Array.ConvertAll(new int[World.SizeX * World.SizeZ], _ => int.MinValue);
        ref int g = ref _groundCache[x * World.SizeZ + z];
        if (g == int.MinValue) g = Walk.GroundLevel(World, x, z);
        return g > y + 2;
    }

    private bool WildSiteFits(int x, int z)
    {
        if (!WildGapsFit(x, z) || !SiteFits(x, z)) return false;
        int y = Walk.GroundLevel(World, x, z);
        return World.Get(x, y - 1, z) is not (BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Crust or BlockType.Quicksand or BlockType.Scree or BlockType.LooseRock);
    }

    // True if column (x, z) is nearer than WildGap to a herd of wild game.
    private bool NearHerd(int x, int z)
    {
        foreach (var herd in _herds)
            if (IntMath.Distance(x, z, herd.X, herd.Z) < WildGap) return true;
        return false;
    }

    /// <summary>True if column (x, z) is <see cref="WildStartGap"/> from every start and <see cref="WildGap"/> from every lair and town on the land.</summary>
    private bool WildGapsFit(int x, int z)
    {
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < WildStartGap) return false;
        foreach (var lair in _lairs)
            if (IntMath.Distance(x, z, lair.X, lair.Z) < WildGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (!town.Deep && IntMath.Distance(x, z, town.X, town.Z) < WildGap) return false;
        return true;
    }

    /// <summary>
    /// Puts a lair of the monster with its den at column (x, z), on the ground there, and spawns its pack on
    /// the ground around it (every other column, nearest first, skipping columns more than
    /// <see cref="GuardHeight"/> levels off the den's). With <paramref name="near"/>, the den and pack stand at
    /// the levels nearest it rather than on the highest ground (under the dusk tree's branches, say). Null if
    /// there is no ground at (x, z).
    /// </summary>
    public Lair? Place(UnitDef monster, int x, int z, int near = -1, bool pack = true)
    {
        if (monster.Lair is not { } def) throw new ArgumentException($"'{monster.Id}' keeps no lair", nameof(monster));
        if (!World.InBounds(x, 0, z)) return null;
        int Ground(int gx, int gz) => near >= 0 ? Walk.NearestStandLevel(World, gx, gz, near, GuardHeight) : Walk.GroundLevel(World, gx, gz);
        int y = Ground(x, z);
        if (y < 0) return null;
        var lair = new Lair(_nextId++, monster, x, y, z);
        if (def.Totem is { } totem) RaiseTotem(lair, totem);
        if (monster.Stone != null && pack) { RaisePlinths(lair); return Perched(lair, monster); } // a gargoyle roost (MonsterSystem.Gargoyles.cs)
        if (def.Lurk)
        {
            FindPools(lair, def.Guard, def.Pack);
            foreach (var (px, py, pz) in lair.PoolSpots)
            {
                int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, px, pz, py);
                if (id > 0) lair.PackIds.Add(id);
            }
        }
        foreach (var (ox, oz) in PackSpots)
        {
            if (!pack || lair.PackIds.Count == def.Pack) break;
            int px = x + ox, pz = z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Ground(px, pz);
            if (py < 0 || Math.Abs(py - y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, px, pz, py);
            if (id > 0) lair.PackIds.Add(id);
        }
        if (def.GrowTicks > 0) lair.NextBirth = _sim.Tick + def.GrowTicks;
        if (def.Raid is { } raid) lair.NextRaid = Math.Max(_sim.Tick + raid.EveryTicks, raid.FirstTicks);
        if (def.Rampage is { } rampage) StartRampage(lair, rampage);
        if (monster.Dragon is { } hoard) lair.Hoard[(int)Good.Gold] += hoard.Hoard; // the dragon sleeps on its gold
        if (def.Barrow is { } barrow) lair.WalkFrom = barrow.FirstTicks;
        if (def.Waylay is { } waylay) lair.NextRaid = Math.Max(_sim.Tick + waylay.EveryTicks, waylay.FirstTicks);
        if (def.Necro is { } necro)
        {
            lair.NextRaise = Math.Max(_sim.Tick + necro.EveryTicks, necro.FirstTicks);
            if (pack) RaiseGuards(lair, necro);
        }
        if (def.Warlord is { } warlord && pack) StartWarlord(lair, warlord);
        if (def.Coven is { } coven) lair.CovenTick = Math.Max(_sim.Tick + coven.EveryTicks, coven.FirstTicks);
        (monster.IsGame ? _herds : _lairs).Add(lair);
        return lair;
    }

    /// <summary>
    /// A lurking lair's pools (see <see cref="Lair.Pools"/>): up to <paramref name="most"/> columns within
    /// <paramref name="radius"/> of the den where a unit stands with its feet in shallow water, no more than
    /// <see cref="GuardHeight"/> levels off the den's, nearest the den first (ties by row, then column), each at least
    /// two columns from the others so the pack spreads round the water.
    /// </summary>
    private void FindPools(Lair lair, int radius, int most)
    {
        var found = new List<(int D, int X, int Y, int Z)>();
        for (int z = lair.Z - radius; z <= lair.Z + radius; z++)
        for (int x = lair.X - radius; x <= lair.X + radius; x++)
        {
            int dx = x - lair.X, dz = z - lair.Z, d = dx * dx + dz * dz;
            if (d > radius * radius || !World.InBounds(x, 0, z)) continue;
            int y = Walk.GroundLevel(World, x, z);
            if (y < 0 || Math.Abs(y - lair.Y) > GuardHeight || World.Get(x, y, z) != BlockType.Water) continue;
            found.Add((d, x, y, z));
        }
        found.Sort((a, b) => a.D != b.D ? a.D.CompareTo(b.D) : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
        foreach (var (_, x, y, z) in found)
        {
            if (lair.PoolSpots.Count == most) break;
            bool apart = true;
            foreach (var (px, _, pz) in lair.PoolSpots)
                if (Math.Abs(px - x) < 2 && Math.Abs(pz - z) < 2) apart = false;
            if (apart) lair.PoolSpots.Add((x, y, z));
        }
    }

    /// <summary>
    /// True if unit i is a lurking monster lying in the water (see <see cref="LairDef.Lurk"/>): wild, with nothing to
    /// fight, its feet in water. Players with fog of war on see it only from close by (see
    /// <see cref="VisionSystem.SpotSubmerged"/>), and the game draws it sunk to its eyes.
    /// </summary>
    public bool Submerged(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || !IsWild(i) || u.Target[i] != 0 || u.Subdued[i]) return false;
        if (Def(i).Lair is not { Lurk: true }) return false;
        return World.Get(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) == BlockType.Water;
    }

    /// <summary>
    /// Unit i strikes a blow: if it is a lurking monster that came up out of the water at its target and has not
    /// struck yet, the extra percent of damage its first blow does (<see cref="LairDef.Ambush"/>), and it has
    /// sprung its ambush; otherwise 0.
    /// </summary>
    internal int Spring(int i)
    {
        if (_ambush.Count == 0) return 0;
        int k = _ambush.BinarySearch(U.Id[i]);
        if (k < 0) return 0;
        _ambush.RemoveAt(k);
        var lair = Def(i).Lair;
        // A bandit's first blow out of an ambush by the road (see MonsterSystem.Bandits.cs).
        return lair?.Waylay is { } waylay ? waylay.Strike : lair?.Ambush ?? 0;
    }

    /// <summary>True if unit i came up out of the water at someone and has not struck its first blow yet.</summary>
    public bool Ambushing(int i) => _ambush.Count > 0 && _ambush.BinarySearch(U.Id[i]) >= 0;

    /// <summary>
    /// True if a den can go at column (x, z): ground that is not under water, well inside the map and away from
    /// buildings and city-state towns.
    /// </summary>
    internal bool SiteFits(int x, int z)
    {
        const int margin = 8;
        if (x < margin || z < margin || x >= World.SizeX - margin || z >= World.SizeZ - margin) return false;
        int y = Walk.GroundLevel(World, x, z);
        if (y < 0 || World.Get(x, y, z) != BlockType.Air) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) <= BuildingGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (!town.Deep && town.ColumnDistance(x, z) <= BuildingGap) return false;
        return true;
    }

    private static (int X, int Z)[] MakePackSpots()
    {
        var spots = new List<(int X, int Z)>();
        for (int z = -8; z <= 8; z += 2)
        for (int x = -8; x <= 8; x += 2)
            if (x != 0 || z != 0) spots.Add((x, z));
        spots.Sort((a, b) =>
        {
            int c = (a.X * a.X + a.Z * a.Z).CompareTo(b.X * b.X + b.Z * b.Z);
            if (c != 0) return c;
            c = a.Z.CompareTo(b.Z);
            return c != 0 ? c : a.X.CompareTo(b.X);
        });
        return spots.ToArray();
    }

    // --- The tick ----------------------------------------------------------------------------------

    /// <summary>
    /// After the fighting: each lair forgets the monsters it lost, is cleared when none are left (paying out
    /// its reward), and every <see cref="GuardInterval"/> ticks sets its pack on intruders or sends it home.
    /// </summary>
    public void Step()
    {
        if (_sim.Content.AnyStone) StepStone(); // gargoyles cracking awake and turning to stone (MonsterSystem.Gargoyles.cs)
        if (_chests.Count > 0) StepChests(); // treasure chests and the mimics posing as them (MonsterSystem.Mimics.cs)
        StepBefriend(); // workers winning beasts over with food (MonsterSystem.Befriend.cs)
        if (_delves.Count > 0 || _churn.Count > 0 || _ups.Count > 0) StepBurrows(); // burrowers under the ground (MonsterSystem.Burrows.cs)
        if (_impostors.Count > 0) StepImpostors(); // skinchangers in disguise (MonsterSystem.Skinchangers.cs)
        if (_herds.Count > 0) StepHerds();
        if (_comingKrakens.Count > 0) KrakensCome(_sim.Tick); // krakens coming into the world (MonsterSystem.Kraken.cs)
        if (_krakens.Count > 0) StepKrakens(); // the krakens out at sea (MonsterSystem.Kraken.cs)
        if (_lairs.Count == 0) return;
        long tick = _sim.Tick;
        if (_fed.Count > 0) Feed(); // packs fed by the rivals and prey they killed (MonsterSystem.Wilds.cs)
        // An ambusher that died, was beaten, or came out of the water with nobody to fight springs no ambush.
        if (_ambush.Count > 0) _ambush.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i) || (U.Target[i] == 0 && !Submerged(i))));
        // A bandit lying in wait that died or was beaten lies in wait no more.
        if (_waiting.Count > 0) _waiting.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        if (_hollows.Count > 0) ComeHome(tick); // skin hollows coming into the world (MonsterSystem.Skinchangers.cs)
        if (_pools.Count > 0) WellUp(tick); // ooze pools welling up in the swamps (MonsterSystem.Oozes.cs)
        _founded.Clear();
        foreach (var lair in _lairs)
        {
            // A necromancer's dead that fell are forgotten, his lair cleared or not (see MonsterSystem.Necromancers.cs).
            if (lair.RisenIds.Count > 0) ForgetRisen(lair);
            // A warlord's warband that fell is forgotten, and the hits on it counted (see MonsterSystem.Warlord.cs).
            if (lair.Monster.Lair!.Warlord != null && !lair.Cleared) WatchWarband(lair);
            // A lair cleared by knocking its totem down (see LairDef.Totem) still guards its den while any of its pack is left.
            if (lair.Cleared && lair.PackIds.Count == 0) continue;
            if (lair.Unrisen) Rise(lair); // a barrow placed with the map raises its dead (see MonsterSystem.Barrows.cs)
            lair.PackIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
            // A tracker that lost its quarry (it died, or the tracker gave up the fight) is a plain guard again.
            lair.TrackerIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i) || U.Target[i] == 0));
            var barrow = lair.Monster.Lair!.Barrow;
            // A barrow is cleared only by the rite (see MonsterSystem.Barrows.cs), however often its dead are killed.
            if (barrow != null && !lair.Cleared && (tick + lair.Id) % Simulation.TicksPerSecond == 0) Barrow(lair, barrow);
            // A warlord's camp is cleared only by killing him (see MonsterSystem.Warlord.cs); knocking it down leaves him nowhere to run.
            bool warlord = lair.Monster.Lair!.Warlord != null;
            // A haunted ruin's dead are cleared once its wardfires all burn and the last is beaten (World/RuinSystem.Haunts.cs).
            bool haunt = lair.Monster.Lair!.Haunt;
            if (!lair.Cleared && (haunt ? lair.Consecrated && lair.PackIds.Count == 0 : barrow != null ? lair.Consecrated : warlord ? lair.PackIds.Count == 0 : lair.Totem != 0 ? TotemDown(lair) : lair.PackIds.Count == 0)) Clear(lair);
            // A nest whose totem stands (the giant hornets' hive) hatches its swarm again even once every one of it is dead,
            // and a barrow raises its dead.
            if (lair.PackIds.Count == 0 && !lair.Cleared && (lair.Totem != 0 || barrow != null || haunt && !lair.Consecrated) && lair.NextBirth > 0 && tick >= lair.NextBirth) Grow(lair);
            if (lair.PackIds.Count > 0)
            {
                Rile(lair); // struck by a player, or by a rival kind (MonsterSystem.Wilds.cs)
                if (lair.Monster.Lair!.Ambush > 0) LieInWait(lair);
                if (!lair.Cleared && !(haunt && lair.Consecrated) && lair.NextBirth > 0 && tick >= lair.NextBirth) Grow(lair);
                if (!lair.Cleared && lair.NextSpread > 0 && tick >= lair.NextSpread) Spread(lair);
                if (lair.Waylay == WaylayState.Robbing && !lair.Cleared) Rob(lair);
                if (lair.NextRaid > 0 && (tick + lair.Id) % Simulation.TicksPerSecond == 0)
                {
                    if (lair.Monster.Lair!.Waylay != null) Waylay(lair);
                    else Raid(lair);
                }
                if (!lair.Cleared && lair.Monster.Lair!.Rampage != null && (tick + lair.Id) % Simulation.TicksPerSecond == 0)
                {
                    if (lair.Monster.Dragon is { } dragon) Dragon(lair, dragon); // a dragon's hoard, warning and fire (MonsterSystem.Dragon.cs)
                    Rampage(lair);
                }
                if (!lair.Cleared && lair.Monster.Lair!.Necro is { } necro && (tick + lair.Id) % Simulation.TicksPerSecond == 0) Necromance(lair, necro);
                if (!lair.Cleared && lair.Monster.Lair!.Warlord is { } war && (tick + lair.Id) % Simulation.TicksPerSecond == 0) Hunt(lair, war);
                if (!lair.Cleared && lair.Monster.Lair!.Coven is { } coven && (tick + lair.Id) % Simulation.TicksPerSecond == 0) Brew(lair, coven);
                if ((tick + lair.Id) % GuardInterval == 0) Guard(lair);
            }
        }
        if (tick % ResettleEvery == 0) Resettle(); // new tenants for the dens left empty (MonsterSystem.Wilds.cs)
        if (_founded.Count > 0) _lairs.AddRange(_founded);
        if (_coves.Count > 0) StepCoves();
    }

    // --- Spreading ---------------------------------------------------------------------------------

    /// <summary>The furthest a new lair is founded from the den of the lair it spread from (blocks).</summary>
    public const int SpreadRange = 64;
    /// <summary>The nearest a new lair is founded to any player's building (blocks): packs spread through the wild, not into towns.</summary>
    public const int SpreadBuildingGap = 40;
    /// <summary>Columns tried each time a lair spreads; with none that fits it tries again next time.</summary>
    private const int SpreadTries = 40;
    // Lairs founded this tick, added to the list once the tick's look at every lair is done.
    private readonly List<Lair> _founded = new();

    /// <summary>
    /// The most lairs of the monster spread across the map that stand at once (see <see cref="LairDef.SpreadTo"/>), for
    /// the map's size: at least one more than were placed at match start.
    /// </summary>
    public int SpreadCap(UnitDef monster)
    {
        var def = monster.Lair!;
        long area = (long)World.SizeX * World.SizeZ;
        int placed = Math.Max(1, (int)(def.Count * area / (512L * 512L)));
        return Math.Max(placed + 1, (int)(def.SpreadTo * area / (512L * 512L)));
    }

    /// <summary>
    /// The lair founds new ones from now on (see <see cref="LairDef.SpreadTicks"/>), the first once twice that time has
    /// passed (a lair settles in before it spreads), then every time; nothing for a monster whose lairs do not spread.
    /// </summary>
    public void StartSpreading(Lair lair)
    {
        int every = lair.Monster.Lair!.SpreadTicks;
        if (every > 0) lair.NextSpread = _sim.Tick + 2L * every;
    }

    /// <summary>The lairs of the monster spread across the map (placed there or founded since) that are not cleared.</summary>
    public int Standing(UnitDef monster)
    {
        int n = 0;
        foreach (var lair in _lairs)
            if (lair.Monster == monster && !lair.Cleared && lair.NextSpread > 0) n++;
        foreach (var lair in _founded)
            if (lair.Monster == monster) n++;
        return n;
    }

    /// <summary>
    /// A lair's time to spread has come (see <see cref="LairDef.SpreadTicks"/>): if its pack is at full strength (at
    /// least <see cref="LairDef.Pack"/> of it in the wild), none of it is fighting, and fewer than
    /// <see cref="SpreadCap"/> lairs of its monster stand, a new pack of <see cref="LairDef.Pack"/> is born by its den
    /// and sets off for a new den of its own: a column within <see cref="SpreadRange"/> of the old den, in the same
    /// biome, that fits as a lair spread across the map does at match start (well away from the starts, other lairs and
    /// towns) and is at least <see cref="SpreadBuildingGap"/> from every building. The new lair roams, grows and spreads
    /// as its monster's do. It tries again a while later either way.
    /// </summary>
    private void Spread(Lair lair)
    {
        var def = lair.Monster.Lair!;
        lair.NextSpread = _sim.Tick + def.SpreadTicks;
        if (lair.PackIds.Count < def.Pack) return;
        foreach (int id in lair.PackIds)
            if (U.Target[U.IndexOf(id)] != 0) return;
        if (Standing(lair.Monster) >= SpreadCap(lair.Monster)) return;
        for (int t = 0; t < SpreadTries; t++)
        {
            const int r = SpreadRange, w = 2 * r + 1;
            uint h = DeterministicRandom.Hash(lair.Id * SpreadTries + t, (int)(_sim.Tick & 0x7FFFFFFF), _sim.Seed ^ 0x5E7D0A11UL);
            int x = lair.X + (int)(h % w) - r, z = lair.Z + (int)(h / w % w) - r;
            if (IntMath.Distance(x, z, lair.X, lair.Z) > r || !World.InBounds(x, 0, z)) continue;
            if (_sim.Map.BiomeAt(x, z) != def.Biome || !SpreadSiteFits(x, z)) continue;
            int y = Walk.GroundLevel(World, x, z);
            if (Math.Abs(y - lair.Y) > GuardHeight * 3) continue;
            Found(lair, x, y, z);
            return;
        }
    }

    private bool SpreadSiteFits(int x, int z)
    {
        if (!WildSiteFits(x, z)) return false;
        foreach (var other in _founded)
            if (IntMath.Distance(x, z, other.X, other.Z) < WildGap) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) < SpreadBuildingGap) return false;
        return true;
    }

    /// <summary>
    /// A new lair of the parent's monster with its den at (x, y, z): its pack is born round the parent's den, on the
    /// first of the pack's spots there that are no more than <see cref="GuardHeight"/> levels off it, and walks to the
    /// new den.
    /// </summary>
    private Lair? Found(Lair parent, int x, int y, int z)
    {
        var monster = parent.Monster;
        var def = monster.Lair!;
        var lair = new Lair(_nextId++, monster, x, y, z) { Parent = parent.Id };
        foreach (var (ox, oz) in PackSpots)
        {
            if (lair.PackIds.Count == def.Pack) break;
            int px = parent.X + ox, pz = parent.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - parent.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, px, pz, py);
            if (id > 0) lair.PackIds.Add(id);
        }
        if (lair.PackIds.Count == 0) return null;
        Settle(lair, def);
        return lair;
    }

    /// <summary>
    /// An omen of the waking (see <see cref="World.OmenSystem"/>): a pack of <paramref name="pack"/> of the monster
    /// rises at the spots given (in turn) and runs to a new den of its own at (x, y, z), a lair like any other of its
    /// monster's (it roams and grows back as theirs do, but spreads no further). Null if none of it could rise.
    /// </summary>
    public Lair? Flee(UnitDef monster, int pack, IReadOnlyList<(int X, int Y, int Z)> rise, int x, int y, int z)
    {
        var def = monster.Lair;
        if (def == null || rise.Count == 0 || pack <= 0) return null;
        var lair = new Lair(_nextId++, monster, x, y, z);
        for (int k = 0; k < pack; k++)
        {
            var (px, py, pz) = rise[k % rise.Count];
            int id = _sim.SpawnUnit(Simulation.WildPlayer, monster.Id, px, pz, py);
            if (id > 0) lair.PackIds.Add(id);
        }
        if (lair.PackIds.Count == 0) return null;
        if (def.GrowTicks > 0) lair.NextBirth = _sim.Tick + def.GrowTicks;
        if (def.Roam > 0) StartRoaming(lair);
        _lairs.Add(lair);
        _sim.Issue(new MoveCommand(Simulation.WildPlayer, lair.PackIds.ToArray(), x, z, y));
        return lair;
    }

    /// <summary>
    /// True if a fleeing pack (see <see cref="Flee"/>) can make its den at column (x, z): open dry ground away from the
    /// map's edge and every building and town, <paramref name="startGap"/> from every start and half of
    /// <see cref="WildGap"/> from every other lair.
    /// </summary>
    public bool FleeDenFits(int x, int z, int startGap)
    {
        if (!SiteFits(x, z)) return false;
        int y = Walk.GroundLevel(World, x, z);
        if (World.Get(x, y - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Crust or BlockType.Quicksand or BlockType.Scree or BlockType.LooseRock)
            return false;
        foreach (var s in _sim.Map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < startGap) return false;
        foreach (var lair in _lairs)
            if (!lair.Cleared && IntMath.Distance(x, z, lair.X, lair.Z) < WildGap / 2) return false;
        return true;
    }

    /// <summary>
    /// The herds of wild game: each forgets the animals it lost and is gone for good once none are left; the rest
    /// grow back (see <see cref="LairDef.GrowTicks"/>), wander on together and call home any that strayed past the
    /// leash. Game never fights and goes after no one.
    /// </summary>
    private void StepHerds()
    {
        long tick = _sim.Tick;
        foreach (var herd in _herds)
        {
            if (herd.Cleared) continue;
            herd.PackIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
            if (herd.PackIds.Count == 0)
            {
                herd.Cleared = true;
                continue;
            }
            if (herd.NextBirth > 0 && tick >= herd.NextBirth) Grow(herd);
            if ((tick + herd.Id) % GuardInterval == 0) Graze(herd);
        }
    }

    /// <summary>A herd with nothing chasing it home wanders on when its time comes; strays past the leash walk back.</summary>
    private void Graze(Lair herd)
    {
        var u = U;
        Fix64 leash = Fix64.FromInt(herd.Monster.Lair!.Leash);
        _home.Clear();
        foreach (int id in herd.PackIds)
        {
            int i = u.IndexOf(id);
            bool goingHome = u.Order[i] == UnitOrder.Move && u.OrderX[i] == herd.HomeX && u.OrderZ[i] == herd.HomeZ;
            if (!goingHome && Distance2(i, herd) > leash * leash) _home.Add(id);
        }
        if (herd.Roam > 0 && _sim.Tick >= herd.NextRoam && MoveOn(herd))
        {
            _home.Clear();
            _home.AddRange(herd.PackIds);
        }
        if (_home.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _home.ToArray(), herd.HomeX, herd.HomeZ, herd.HomeY));
    }

    /// <summary>
    /// A growing pack's time has come (see <see cref="LairDef.GrowTicks"/>): one more of its monster is born on the
    /// ground by the den, at the first of the pack's spots round it that is no more than <see cref="GuardHeight"/>
    /// levels off the den's, unless the pack is already <see cref="LairDef.GrowTo"/> strong. The next birth is
    /// due a while later either way.
    /// </summary>
    private void Grow(Lair lair)
    {
        var def = lair.Monster.Lair!;
        lair.NextBirth = _sim.Tick + def.GrowTicks;
        if (lair.PackIds.Count >= def.GrowTo) return;
        for (int k = 0; k < PackSpots.Length; k++)
        {
            var (ox, oz) = PackSpots[(lair.PackIds.Count + k) % PackSpots.Length];
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, lair.Monster.Id, px, pz, py);
            if (id > 0) lair.PackIds.Add(id);
            return;
        }
    }

    /// <summary>
    /// The lair's pack is gone, or for a lair with a totem (see <see cref="LairDef.Totem"/>) the totem is down: whoever got
    /// the last of the pack, or struck the totem last, gets its reward, unless they tame monsters, and influence with the
    /// city-states it was near (see <see cref="Economy.CityStateSystem"/>).
    /// </summary>
    private void Clear(Lair lair)
    {
        lair.Cleared = true;
        lair.ClearedAt = _sim.Tick;
        bool warlord = lair.Monster.Lair!.Warlord != null;
        lair.ClearedBy = warlord ? lair.LastBeatenBy : lair.Totem != 0 ? lair.TotemHitBy : lair.Consecrated && lair.Monster.Lair!.Barrow != null ? lair.RiteBy : lair.LastBeatenBy;
        // The warlord is dead: his bounty, and his warband left to guard the camp (see MonsterSystem.Warlord.cs).
        if (warlord) Slain(lair);
        // No more raids: those out now are plain guards again, and keep what they carry till they fall (see Raid).
        lair.NextRaid = 0;
        foreach (int id in lair.RaiderIds) Unwait(id);
        lair.RaiderIds.Clear();
        lair.Waylay = WaylayState.Home;
        lair.WaylayPrey = 0;
        // The necromancer is dead: the dead he raised fall where they stand (see MonsterSystem.Necromancers.cs).
        if (lair.Monster.Lair!.Necro != null) Unraise(lair);
        // The coven is dead: its curses lift (see MonsterSystem.Covens.cs).
        if (lair.Monster.Lair!.Coven != null) LiftCurses(lair);
        int p = lair.ClearedBy;
        Economy.Discover(p, Rts.Sim.Content.Discovery.Lair);
        if (lair.Monster.Lair!.Pass) Economy.Discover(p, Rts.Sim.Content.Discovery.Giant);
        if (lair.Monster.Stone != null) Economy.Discover(p, Rts.Sim.Content.Discovery.Gargoyles); // gargoyles for the walls (MonsterSystem.Gargoyles.cs)
        // Emptied by a rival kind: the victors may take the den (MonsterSystem.Wilds.cs).
        if (p == Simulation.WildPlayer) TakeOver(lair);
        if (p < 0 || p == Simulation.WildPlayer) return;
        Economy.LairBounty(p); // Clan Kage's bounty on a den: honour (EconomySystem.Honour.cs)
        var reward = WithHoard(lair);
        if (lair.Elder) // an elder lair of the frontier pays more (MonsterSystem.Frontier.cs)
        {
            var paid = new GoodAmount[reward.Length];
            for (int k = 0; k < reward.Length; k++) paid[k] = reward[k] with { Amount = reward[k].Amount * (100 + ElderRewardPercent) / 100 };
            reward = paid;
        }
        if (_sim.Happenings.RewardPercent is var more and > 0) // a blood moon pays more (World/WorldEventSystem.cs)
        {
            var paid = new GoodAmount[reward.Length];
            for (int k = 0; k < reward.Length; k++) paid[k] = reward[k] with { Amount = reward[k].Amount * (100 + more) / 100 };
            reward = paid;
        }
        // A faction that tames monsters keeps the beaten beasts instead of the reward; the undead it cannot tame (see UnitDef.Undead).
        if ((!Economy.Faction(p).TamesMonsters || lair.Monster.Undead || warlord || lair.Monster.Dragon != null || lair.Monster.Lair!.Kraken != null) && reward.Length > 0 && Economy.NearestStorage(p, lair.X, lair.Z) is { } store)
        {
            foreach (var g in reward) store.Stock[(int)g.Good] += g.Amount;
            lair.Spoils = reward;
            Array.Clear(lair.Hoard);
        }
        _sim.Events.LairCleared(p, lair);
    }

    /// <summary>
    /// The pack's monsters with nothing to do go after the intruder nearest the den, or walk back to the den
    /// if there is none; those past the leash break off and go home.
    /// </summary>
    private void Guard(Lair lair)
    {
        var u = U;
        var def = lair.Monster.Lair!;
        // A pack that hunts by night sleeps by day and hunts by night (see MonsterSystem.Night.cs).
        if (def.Hunt > 0 && KeepHours(lair)) return;
        // A gargoyle roost is stone by day and hunts by night (see MonsterSystem.Gargoyles.cs).
        if (lair.Monster.Stone is { } stone && KeepRoost(lair, stone)) return;
        // A barrow's dead lie still by day and walk on a town by night (see MonsterSystem.Barrows.cs).
        if (def.Barrow != null && KeepBarrowHours(lair, def.Barrow)) return;
        // A necromancer out raising the dead goes where that takes him (see MonsterSystem.Necromancers.cs), not home.
        if (def.Necro != null && lair.Necro != NecroState.Home) return;
        // A roaming boss out on a rampage goes where the rampage drives it (see MonsterSystem.Rampage.cs), not home.
        if (lair.Rampage is not (RampageState.Asleep or RampageState.Resting)) return;
        // A warlord out on a hunt goes where it takes him (see MonsterSystem.Warlord.cs), not home.
        if (def.Warlord != null && lair.Warlord != WarlordState.Mustering) return;
        int leashCols = def.Leash;
        if (_sim.Happenings.GuardPercent is var bold and > 0) leashCols = Math.Max(leashCols, def.Guard * (100 + bold) / 100 + def.Leash - def.Guard); // a blood moon
        // Riled by a player's blow, the pack gives chase much further (MonsterSystem.Wilds.cs).
        bool riled = Riled(lair) && lair.PackIds.Count > 0 && U.Town[U.IndexOf(lair.PackIds[0])] == 0;
        if (riled) leashCols = Math.Max(leashCols, RileLeash);
        Fix64 leash = Fix64.FromInt(leashCols), home = Fix64.FromInt(HomeRadius);
        Fix64 trackLeash = Fix64.FromInt(Math.Max(leashCols, TrackRange));
        int intruder = -2; // not looked for yet
        int foe = -2; // the intruder, or a rival kind nearer home (MonsterSystem.Wilds.cs)
        bool fighting = false;
        _home.Clear();
        for (int k = 0; k < lair.PackIds.Count; k++)
        {
            int id = lair.PackIds[k];
            // Out on a raid: the raid drives it (see Raid), not the leash.
            if (lair.RaiderIds.Count > 0 && lair.RaiderIds.Contains(id)) continue;
            // A nemesis out on its vendetta: its grudge drives it (NemesisSystem.cs), not the leash.
            if (_sim.Nemeses.Away(id)) continue;
            int i = u.IndexOf(id);
            Fix64 d2 = Distance2(i, lair);
            bool goingHome = u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i)
                && ((u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ) || HeadedForPool(lair, k, i));
            if (u.Target[i] != 0) fighting = true;
            Fix64 reach = lair.TrackerIds.Contains(id) ? trackLeash : leash;
            if (d2 > reach * reach)
            {
                lair.TrackerIds.Remove(id);
                if (!goingHome) _home.Add(id);
                continue;
            }
            // Busy: fighting, or chasing something it spotted itself.
            if (u.Target[i] != 0 || (u.Order[i] != UnitOrder.Idle && !goingHome)) continue;
            if (intruder == -2) intruder = Intruder(lair);
            if (foe == -2)
            {
                foe = intruder;
                // It looks for rivals once a second, all the lairs in the same few ticks so the wild grid is built
                // at most GuardInterval times a second (MonsterSystem.Wilds.cs).
                if (_sim.Tick % Simulation.TicksPerSecond < GuardInterval && Rival(lair) is var rival and >= 0 && (foe < 0 || Distance2(rival, lair) < Distance2(foe, lair)))
                {
                    foe = rival;
                    if (!Def(rival).IsGame) lair.Feuding = true;
                }
            }
            if (foe >= 0) Attack(i, foe);
            else if (Track(lair, i) is int quarry and >= 0)
            {
                Attack(i, quarry);
                lair.TrackerIds.Add(id);
            }
            else if (lair.PoolSpots.Count > 0)
            {
                // A lurker goes back to its own pool and lies in the water there.
                var (px, py, pz) = lair.PoolSpots[k % lair.PoolSpots.Count];
                bool there = u.X[i].FloorToInt() == px && u.Z[i].FloorToInt() == pz;
                bool headed = u.Order[i] == UnitOrder.Move && u.OrderX[i] == px && u.OrderZ[i] == pz;
                // Not a plain move order: that would stop at the water's edge.
                if (!there && !headed) _sim.SendUnit(i, px, pz, py);
                continue;
            }
            // Riled, it stays out where it lost its quarry, ready for whoever it sees, until it calms down.
            else if (!goingHome && d2 > home * home && !riled) _home.Add(id);
        }
        // A feud fought out, the pack licks its wounds before it picks another (MonsterSystem.Wilds.cs).
        if (lair.Feuding && !fighting && foe < 0) EndFeud(lair);
        if (lair.Roam > 0 && !fighting && !riled && foe < 0 && _sim.Tick >= lair.NextRoam && MoveOn(lair))
        {
            // The pack wanders on together: all of it heads for the new spot.
            _home.Clear();
            _home.AddRange(lair.PackIds);
        }
        if (_home.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _home.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
    }

    // --- Roaming -----------------------------------------------------------------------------------

    /// <summary>Seconds a roaming pack stays at a spot before it wanders on, unless it is fighting.</summary>
    public const int RoamSeconds = 20;
    /// <summary>Spots tried each time a roaming pack wanders on; with none that fits it stays where it is.</summary>
    private const int RoamTries = 8;

    /// <summary>The lair's pack roams from now on, as far as its monster's <see cref="LairDef.Roam"/> from the den.</summary>
    public void StartRoaming(Lair lair)
    {
        lair.Roam = lair.Monster.Lair!.Roam;
        lair.NextRoam = _sim.Tick + RoamSeconds * Simulation.TicksPerSecond + lair.Id % GuardInterval;
    }

    /// <summary>
    /// A roaming pack picks the next spot it wanders to: a column within its roam of the den, on dry ground no
    /// further than <see cref="GuardHeight"/> levels from the den and away from buildings, picked from the map's
    /// seed, the lair and the tick. False if none of <see cref="RoamTries"/> fits (it tries again later).
    /// </summary>
    private bool MoveOn(Lair lair)
    {
        lair.NextRoam = _sim.Tick + RoamSeconds * Simulation.TicksPerSecond;
        int r = lair.Roam;
        for (int t = 0; t < RoamTries; t++)
        {
            uint h = DeterministicRandom.Hash(lair.Id * RoamTries + t, (int)(_sim.Tick & 0x7FFFFFFF), _sim.Seed ^ 0x2B0A3F17UL);
            int x = lair.X + (int)(h % (uint)(2 * r + 1)) - r, z = lair.Z + (int)(h / (uint)(2 * r + 1) % (uint)(2 * r + 1)) - r;
            if (IntMath.Distance(x, z, lair.X, lair.Z) > r || !SiteFits(x, z)) continue;
            int y = Walk.GroundLevel(World, x, z);
            if (Math.Abs(y - lair.Y) > GuardHeight * 3) continue;
            if (World.Get(x, y - 1, z) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Crust or BlockType.Quicksand or BlockType.Scree or BlockType.LooseRock) continue;
            lair.HomeX = x;
            lair.HomeY = y;
            lair.HomeZ = z;
            return true;
        }
        return false;
    }

    /// <summary>
    /// For a monster that tracks blood: the unit whose fresh trail (see <see cref="World.BloodSystem.FreshTrail"/>)
    /// is the freshest within the monster's sight, if that unit is still within <see cref="TrackRange"/> of the
    /// den and is not wild or beaten; or -1.
    /// </summary>
    private int Track(Lair lair, int i)
    {
        var def = Def(i);
        if (!def.TracksBlood || _sim.Blood.Count == 0) return -1;
        var u = U;
        Fix64 range = Fix64.FromInt(TrackRange);
        int id = _sim.Blood.FreshTrail(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), def.Sight.FloorToInt(), source =>
        {
            int j = u.IndexOf(source);
            return j >= 0 && !IsWild(j) && !u.Subdued[j] && !Spares(i, j) && Distance2(j, lair) <= range * range;
        });
        return id == 0 ? -1 : u.IndexOf(id);
    }

    /// <summary>The unit nearest the den (ties to the lowest id) within its guard radius that is not wild or beaten, or -1.</summary>
    private int Intruder(Lair lair)
    {
        var u = U;
        int g = lair.Monster.Lair!.Guard;
        if (_sim.Happenings.GuardPercent is var bold and > 0 && !lair.Monster.IsGame) g = g * (100 + bold) / 100; // a blood moon
        Fix64 guard = Fix64.FromInt(g);
        Fix64 r2 = guard * guard;
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        // Only the squares round where the pack is at home can hold a unit within its guard radius.
        var grid = Players();
        var (x0, z0, x1, z1) = grid.Cells(lair.HomeX - g - 1, lair.HomeZ - g - 1, lair.HomeX + g + 1, lair.HomeZ + g + 1);
        for (int cz = z0; cz <= z1; cz++)
        for (int cx = x0; cx <= x1; cx++)
        for (int j = grid.First(cx, cz); j >= 0; j = grid.Next(j))
        {
            if (u.Subdued[j] || Spared(j) || Calls(lair.Monster, j) || Math.Abs(u.Y[j] - lair.HomeY) > GuardHeight) continue;
            Fix64 d = Distance2(j, lair);
            if (d > r2) continue;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }

    // Players' units (every unit that is not wild) by where they stand, built at most once a tick when a pack first looks
    // for intruders. A tick's guarding moves nobody and removes nobody, and the units born in it are wild.
    private CoarseGrid? _players;
    private long _playersTick = -1;
    private Func<int, bool>? _notWild;

    private CoarseGrid Players()
    {
        _players ??= new CoarseGrid(World.SizeX, World.SizeZ);
        if (_playersTick != _sim.Tick)
        {
            _notWild ??= j => !IsWild(j);
            _players.Build(U, _notWild);
            _playersTick = _sim.Tick;
        }
        return _players;
    }

    /// <summary>True if unit i, the k-th of a lurking lair's pack, is walking back to its pool.</summary>
    private bool HeadedForPool(Lair lair, int k, int i)
    {
        if (lair.PoolSpots.Count == 0) return false;
        var (px, _, pz) = lair.PoolSpots[k % lair.PoolSpots.Count];
        return U.OrderX[i] == px && U.OrderZ[i] == pz;
    }

    /// <summary>
    /// Each of a lurking lair's pack lying in the water now lies in wait: whatever it goes after first, whether the
    /// lair sent it or it saw someone itself, its first blow coming up out of the water is an ambush.
    /// </summary>
    private void LieInWait(Lair lair)
    {
        foreach (int id in lair.PackIds)
        {
            if (!Submerged(U.IndexOf(id))) continue;
            int k = _ambush.BinarySearch(id);
            if (k < 0) _ambush.Insert(~k, id);
        }
    }

    /// <summary>Monster i goes after unit t until one of them dies (or the leash pulls it home).</summary>
    private void Attack(int i, int t)
    {
        var u = U;
        u.ClearCombat(i);
        u.Combat[i] = CombatOrder.Attack;
        u.Target[i] = u.Id[t];
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
    }

    /// <summary>Squared distance from unit i to where the lair's pack is at home now (the den, unless it roams).</summary>
    private Fix64 Distance2(int i, Lair lair)
    {
        Fix64 dx = U.X[i] - (Fix64.FromInt(lair.HomeX) + Fix64.Half), dz = U.Z[i] - (Fix64.FromInt(lair.HomeZ) + Fix64.Half);
        return dx * dx + dz * dz;
    }

    /// <summary>Squared distance from unit i to the lair's den itself.</summary>
    private Fix64 DenDistance2(int i, Lair lair)
    {
        Fix64 dx = U.X[i] - (Fix64.FromInt(lair.X) + Fix64.Half), dz = U.Z[i] - (Fix64.FromInt(lair.Z) + Fix64.Half);
        return dx * dx + dz * dz;
    }

    // --- Beating monsters --------------------------------------------------------------------------

    /// <summary>Unit i, a wild monster, was killed or beaten by a unit of the player's (in this tick's fighting).</summary>
    internal void Beaten(int i, int player, int killer = -1)
    {
        int id = U.Id[i];
        // Killed by the wild itself: a feud's kill or a hunt's (MonsterSystem.Wilds.cs).
        if (killer >= 0 && IsWild(killer)) KilledInTheWild(i, killer);
        // A monster with a bounty (the dark power's corrupted beasts) pays it into the player's storage nearest it.
        if (Def(i).Mimic != null && ChestOf(i) is { } chest && !chest.Opened) Slain(i, chest, player); // a mimic's hoard (MonsterSystem.Mimics.cs)
        var bounty = Def(i).Bounty;
        if (bounty.Length > 0 && player >= 0 && player < Simulation.WildPlayer
            && Economy.NearestStorage(player, U.X[i].FloorToInt(), U.Z[i].FloorToInt()) is { } store)
            foreach (var g in bounty) store.Stock[(int)g.Good] += g.Amount;
        foreach (var lair in _lairs)
        {
            if (!lair.Cleared && lair.PackIds.Contains(id))
            {
                lair.LastBeatenBy = player;
                if (killer < 0 || !IsWild(killer)) lair.LastBeatenByLair = 0;
            }
            if (lair.LoadList.Count > 0) TakeBack(lair, i, player);
        }
        foreach (var k in _krakens)
            if (!k.Lair.Cleared && k.Unit == id) k.Lair.LastBeatenBy = player;
    }

    /// <summary>True if the blow that kills unit <paramref name="dead"/> beats it instead: it is a wild monster and the killer's faction tames monsters.</summary>
    /// <remarks>Not while the killer's side keeps as many tamed beasts as its faction may (<see cref="Content.FactionDef.TameMost"/>),
    /// counting <paramref name="pending"/> more beaten this tick and not yet its own.</remarks>
    internal bool Tames(int dead, int killer, int pending = 0) =>
        IsWild(dead) && U.Town[dead] == 0 && !Def(dead).IsGame && !Def(dead).Undead && !Untamed(dead) && !IsWild(killer) && Economy.Faction(U.Owner[killer]).TamesMonsters
        && Economy.Faction(U.Owner[killer]).TameMost is var most && (most <= 0 || Tamed(U.Owner[killer]) + pending < most);

    /// <summary>
    /// The player's tamed beasts: the monsters it owns, recruited or beaten and waiting (not those ridden, which are
    /// gone). Kept to <see cref="Content.FactionDef.TameMost"/> at once (see <see cref="Tames"/>).
    /// </summary>
    public int Tamed(int player)
    {
        var u = U;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Town[i] == 0 && Def(i).Role == UnitRole.Monster) n++;
        return n;
    }

    /// <summary>Unit i, a wild monster, is beaten: it is the player's now, with 1 hit point, and waits for their choice.</summary>
    internal void Subdue(int i, int player)
    {
        var u = U;
        u.Owner[i] = player;
        u.Subdued[i] = true;
        u.Hp[i] = 1;
        u.StopBleeding(i); // a beaten monster is bound up, or it would bleed out before its owner chooses
        u.ClearJob(i);
        u.ClearCombat(i);
        u.ClearFormation(i);
        u.Order[i] = UnitOrder.Idle;
        u.OrderX[i] = u.OrderZ[i] = 0;
        u.Group[i] = 0;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
        u.Cooldown[i] = u.Rout[i] = u.HitBy[i] = 0;
        u.Morale[i] = CombatSystem.MaxMorale;
        u.Stance[i] = UnitStance.Aggressive;
        u.Auto[i] = u.Held[i] = false;
    }

    /// <summary>
    /// The unit that would climb on beaten monster i if the player chose to ride it: the nearest of its owner's
    /// units of the monster's rider type within <see cref="RideRange"/> (ties to the lowest id) that is neither
    /// beaten nor running away; -1 if there is none or nobody rides that monster.
    /// </summary>
    public int RiderFor(int i)
    {
        var u = U;
        if (i < 0 || !u.Subdued[i] || Def(i).Ride is not { } ride) return -1;
        Fix64 r2 = Fix64.FromInt(RideRange * RideRange);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != u.Owner[i] || u.Def[j] != ride.Rider.Index || u.Subdued[j] || u.Rout[j] > 0) continue;
            if (Math.Abs(u.Y[j] - u.Y[i]) > GuardHeight) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            Fix64 d = dx * dx + dz * dz;
            if (d > r2) continue;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>The player's beaten monsters among the command's units are recruited or ridden, in the command's order.</summary>
    internal void Apply(TameCommand c)
    {
        if (!Enum.IsDefined(c.Choice)) return;
        var u = U;
        var seen = new HashSet<int>();
        foreach (int id in c.Units)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Owner[i] != c.PlayerId || !u.Subdued[i] || _sim.Prisoners.IsPrisoner(i) || !seen.Add(id)) continue;
            if (c.Choice == TameChoice.Recruit) Recruit(i);
            else Ride(i);
        }
    }

    /// <summary>Share of its hit points, in percent, a recruited beast joins with (faction balance: it heals the rest as any unit does).</summary>
    public const int RecruitHpPercent = 50;

    /// <summary>Beaten monster i joins its owner's army at <see cref="RecruitHpPercent"/> of its hit points.</summary>
    private void Recruit(int i)
    {
        var u = U;
        u.Subdued[i] = false;
        u.Hp[i] = Math.Max(1, Economy.MaxHp(u.Owner[i], Def(i)) * RecruitHpPercent / 100);
    }

    /// <summary>The nearest unit that can climbs on beaten monster i and becomes its rider type; the monster is gone.</summary>
    private void Ride(int i)
    {
        int r = RiderFor(i);
        if (r < 0) return;
        var u = U;
        var ride = Def(i).Ride!;
        int owner = u.Owner[r];
        long oldMax = Math.Max(1, Economy.MaxHp(owner, ride.Rider)), newMax = Math.Max(1, Economy.MaxHp(owner, ride.Becomes));
        u.Def[r] = ride.Becomes.Index;
        u.Hp[r] = (int)Math.Clamp(u.Hp[r] * newMax / oldMax, 1, newMax);
        if (ride.Rider.Role == UnitRole.Worker && ride.Becomes.Role != UnitRole.Worker)
        {
            // A worker who rides off to fight drops its work, as one that evolves into a soldier does.
            if (u.Job[r] != UnitJob.None)
            {
                u.ClearJob(r);
                u.Order[r] = UnitOrder.Idle;
                u.Blocked[r] = 0;
                u.Field[r] = 0;
            }
            u.CarryAmount[r] = 0;
            u.Auto[r] = u.Held[r] = false;
        }
        // A relic the mount bore falls where it stood (its rider, if it has none, picks it up there).
        _sim.Items.DropFrom(i);
        u.RemoveAt(i);
    }

    // --- Dens --------------------------------------------------------------------------------------

    /// <summary>What the player's faction makes of the lair's den once it is cleared, its prize there, or null if nothing.</summary>
    /// <remarks>A player who tamed a beast of the pack (the Orcs) keeps the beast instead of the den's relic.</remarks>
    public Content.DenUse? DenUse(int player, Lair lair) =>
        player >= 0 && player != Simulation.WildPlayer && lair.Monster.Lair!.PrizeFor(Economy.Faction(player)) is { } use
        && !(use.Relic != null && lair.Tamed(player)) ? use : null;

    /// <summary>Unit <paramref name="i"/>, a wild monster, is tamed by the player rather than killed: its pack's den keeps its relic from them.</summary>
    internal void NoteTamed(int i, int player)
    {
        if (player < 0 || player >= 64) return;
        int id = U.Id[i];
        foreach (var lair in _lairs)
            if (lair.PackIds.Contains(id)) lair.TamedBy |= 1L << player;
    }

    /// <summary>True if the player's faction has a prize at any monster's den.</summary>
    public bool HasPrizes(int player)
    {
        if (player < 0 || player == Simulation.WildPlayer) return false;
        var faction = Economy.Faction(player);
        foreach (var m in _sim.Content.Units)
            if (m.Lair?.PrizeFor(faction) != null) return true;
        return false;
    }

    /// <summary>
    /// The unit among <paramref name="units"/> (indexes) nearest the den within <see cref="DenRange"/> (ties to
    /// the lowest id) that can use it: any unit for a building, one that can take the form for a form, a
    /// fighting unit without a relic for a relic. -1 if none.
    /// </summary>
    public int DenUser(Lair lair, IEnumerable<int> units, Content.DenUse use)
    {
        var u = U;
        Fix64 r2 = Fix64.FromInt(DenRange * DenRange);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int j in units)
        {
            if (j < 0 || u.Subdued[j] || u.Rout[j] > 0 || IsWild(j) || u.Town[j] != 0) continue;
            if (use.Form is { } form && form.EvolvesFrom != Def(j)) continue;
            if (use.Relic != null && !_sim.CanBear(j, use.Relic)) continue;
            if (Math.Abs(u.Y[j] - lair.Y) > GuardHeight) continue;
            Fix64 d = DenDistance2(j, lair);
            if (d > r2) continue;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>True if the player can use the den now: it is cleared and unused, their faction has a use for it, and a unit of theirs among the units can.</summary>
    public bool CanUseDen(int player, Lair lair, IEnumerable<int> units) =>
        lair.Cleared && !lair.Used && DenUse(player, lair) is { } use && DenUser(lair, Owned(player, units), use) >= 0;

    private IEnumerable<int> Owned(int player, IEnumerable<int> units)
    {
        foreach (int j in units)
            if (j >= 0 && U.Owner[j] == player) yield return j;
    }

    /// <summary>The player uses the den, if they can (see the class notes); it is gone from the map.</summary>
    internal void Apply(DenCommand c)
    {
        if (GetLair(c.Lair) is not { } lair || !lair.Cleared || lair.Used || DenUse(c.PlayerId, lair) is not { } use) return;
        var units = _sim.OwnedUnits(c);
        int user = DenUser(lair, units, use);
        if (user < 0) return;
        if (use.Building is { } def)
        {
            if (Economy.BuildOnDen(c, def, lair.X, lair.Z) is not { } b) return;
            lair.Building = b.Id;
        }
        else if (use.Form is { } form)
        {
            if (form.Faction != null && form.Faction != Economy.Faction(c.PlayerId)) return;
            if (Economy.MissingTech(c.PlayerId, form.Requires) != null) return;
            _sim.Evolution.Evolve(user, form);
        }
        else if (use.Relic is { } relic)
        {
            _sim.GiveRelic(user, relic);
        }
        lair.Used = true;
        lair.UsedBy = c.PlayerId;
    }
}
