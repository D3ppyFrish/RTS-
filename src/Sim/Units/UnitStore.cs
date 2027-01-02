using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>How a unit is moving. Jobs (<see cref="UnitJob"/>) move their units with Move orders too.</summary>
public enum UnitOrder : byte
{
    Idle = 0,
    Move = 1,
    /// <summary>
    /// Walking after its combat target (see <see cref="CombatSystem"/>): like Move, but it does not end on
    /// arrival; the combat system stops it once the target is in reach.
    /// </summary>
    Chase = 2,
}

/// <summary>What a unit does about enemies (see <see cref="CombatSystem"/>). Units on a job or a plain move do not fight.</summary>
public enum CombatOrder : byte
{
    /// <summary>A soldier's default: when it stands, it fights enemies it spots or that hit it.</summary>
    Auto = 0,
    /// <summary>Attacks <see cref="UnitStore.Target"/> or <see cref="UnitStore.TargetBuilding"/>, wherever it goes, until it is gone.</summary>
    Attack,
    /// <summary>Walks to <see cref="UnitStore.DestX"/>, Y, Z, fighting the enemies it spots on the way.</summary>
    AttackMove,
    /// <summary>
    /// Patrols: walks to <see cref="UnitStore.DestX"/>, Y, Z as on an attack-move, then back to
    /// <see cref="UnitStore.PatrolX"/>, Y, Z, and so on, until it is given another order.
    /// </summary>
    Patrol,
    /// <summary>
    /// Guards a unit (<see cref="UnitStore.GuardUnit"/>) or a building (<see cref="UnitStore.GuardBuilding"/>) of
    /// its owner: it keeps near it, follows it, and fights the enemies that come near it (see
    /// <see cref="Rts.Sim.Units.CombatSystem"/>), until it is given another order or the charge is gone.
    /// </summary>
    Guard,
    /// <summary>Explores on its own: walks to ground its player has never seen, keeping away from danger (see CombatSystem.Scouting.cs).</summary>
    Explore,
    /// <summary>
    /// Patrols an area: walks rounds of the area from (<see cref="UnitStore.PatrolX"/>, <see cref="UnitStore.PatrolZ"/>)
    /// to (<see cref="UnitStore.AreaX"/>, <see cref="UnitStore.AreaZ"/>), fighting what it meets (see CombatSystem.Scouting.cs).
    /// </summary>
    PatrolArea,
}

/// <summary>
/// How a soldier fights when it has no attack order: its standing rule, set by the player
/// (see <see cref="CombatSystem"/> and <see cref="Automation.AutomationSystem"/>).
/// </summary>
public enum UnitStance : byte
{
    /// <summary>Goes after enemies it sees and those that hit it (the default).</summary>
    Aggressive = 0,
    /// <summary>Holds its ground: fights only enemies it can reach from where it stands, and never chases.</summary>
    Hold,
    /// <summary>
    /// Retreat when hurt: fights like an aggressive unit until a hit leaves it with a third of its health or
    /// less; then it walks back to its town hall, and from then on holds its ground.
    /// </summary>
    Retreat,
}

/// <summary>
/// How boldly a hero fights on its own (see "Hero tactics" in docs/rules.md, <c>HeroSystem.Tactics.cs</c>): which enemy
/// heroes and bosses it takes on and how hurt it lets itself get before it pulls out. Steady is the default.
/// </summary>
public enum HeroBoldness : byte
{
    /// <summary>Takes on a hero or boss it is a match for; pulls out at a third of its hit points.</summary>
    Steady = 0,
    /// <summary>Takes on only one it clearly beats; pulls out at half its hit points.</summary>
    Cautious,
    /// <summary>Takes on one it might beat; fights on to a fifth of its hit points.</summary>
    Bold,
    /// <summary>No hero tactics: it fights as any soldier does.</summary>
    Off,
}

/// <summary>Work a unit is doing, on top of its movement (see <see cref="Economy.EconomySystem"/>).</summary>
public enum UnitJob : byte
{
    None = 0,
    /// <summary>Dig, chop or pick a block (<see cref="UnitStore.JobX"/>, Y, Z), carry the goods to storage, repeat nearby.</summary>
    Gather,
    /// <summary>Build the site <see cref="UnitStore.JobTarget"/>.</summary>
    Build,
    /// <summary>Work the farm <see cref="UnitStore.JobTarget"/> and carry the food to storage.</summary>
    Farm,
    /// <summary>Supply the smelter <see cref="UnitStore.JobTarget"/> from storage and carry its iron back.</summary>
    Haul,
    /// <summary>Take what it carries to the storage <see cref="UnitStore.JobStore"/>, then stop.</summary>
    Deliver,
    /// <summary>Capture the enemy building <see cref="UnitStore.JobTarget"/>.</summary>
    Capture,
    /// <summary>Burn the enemy building <see cref="UnitStore.JobTarget"/>.</summary>
    Burn,
    /// <summary>A sapper digs a tunnel to level <see cref="UnitStore.JobY"/> of column (JobX, JobZ) (see <see cref="CombatSystem"/>).</summary>
    Tunnel,
    /// <summary>
    /// A caravan trades with the city-state town <see cref="UnitStore.JobTarget"/>: it fetches a load from
    /// storage, sells it at the town's market and brings back what it got (see <see cref="Economy.CityStateSystem"/>).
    /// While it carries a load, <see cref="UnitStore.JobX"/> is the length of its route.
    /// </summary>
    Trade,
    /// <summary>
    /// Dig out the dig area <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.DigArea"/>), working on
    /// block (<see cref="UnitStore.JobX"/>, Y, Z) of kind <see cref="UnitStore.JobBlock"/>. Workers and sappers.
    /// </summary>
    Dig,
    /// <summary>
    /// Clean blood off the ground (see <see cref="World.BloodSystem"/>) around column <see cref="UnitStore.JobTarget"/>
    /// (x * SizeZ + z), scrubbing the stain on column (<see cref="UnitStore.JobX"/>, JobZ) at level JobY. Workers.
    /// </summary>
    Clean,
    /// <summary>
    /// Go up onto the wall or gate <see cref="UnitStore.JobTarget"/> (see <see cref="PostCommand"/>): walk to its
    /// foot, then climb. The job ends on top. Ranged units.
    /// </summary>
    Post,
    /// <summary>
    /// Supply duty at the storage building <see cref="UnitStore.JobTarget"/> (see <see cref="SupplyCommand"/>):
    /// fetch the good it is shortest of from the owner's other storage (<see cref="UnitStore.JobStore"/>, the good
    /// in <see cref="UnitStore.JobX"/>) and carry it there, again and again. Workers.
    /// </summary>
    Supply,
    /// <summary>
    /// Work the quarry or mine <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.BuildingKind.Quarry"/>) and
    /// carry what each round gives to storage; <see cref="UnitStore.JobX"/> counts its rounds there, which says
    /// which of the building's goods the next round gives.
    /// </summary>
    Quarry,
    /// <summary>
    /// Heap up the ramp <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.Ramp"/>): fill its next block with
    /// earth from a spot beside it, again and again. Workers and sappers.
    /// </summary>
    Ramp,
    /// <summary>
    /// A caravan trades at the town hall <see cref="UnitStore.JobTarget"/> of a trade partner (see
    /// <see cref="TradeDealSystem"/>): it fetches a load of food from storage, sells it at the hall and brings back
    /// gold. While it carries a load, <see cref="UnitStore.JobX"/> is the length of its route.
    /// </summary>
    Market,
    /// <summary>
    /// Build the dam <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.Dam"/>): fill its next block with
    /// earth (or the sluice's boards) from a spot beside it, again and again. Workers and sappers.
    /// </summary>
    Dam,
    /// <summary>
    /// Raise the siege ladder <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.Ladder"/>): put in its next rung
    /// from its foot, again and again until it is up. Workers and sappers.
    /// </summary>
    Ladder,
    /// <summary>
    /// Walk aboard the boat <see cref="UnitStore.JobTarget"/> (see <see cref="BoatSystem"/>): to the shore spot
    /// (<see cref="UnitStore.JobX"/>, JobZ) beside it, then step aboard. JobY is the boat's column when that spot was chosen.
    /// </summary>
    Board,
    /// <summary>
    /// A boat sails to the water by column (<see cref="UnitStore.JobX"/>, JobZ) nearest to it and puts whoever is aboard
    /// ashore there (see <see cref="BoatSystem"/>).
    /// </summary>
    Land,
    /// <summary>
    /// Fell the tree standing in column (<see cref="UnitStore.JobX"/>, JobZ), its trunk starting at level JobY, so it
    /// falls the way <see cref="UnitStore.JobTarget"/> says (0 +x, 1 -x, 2 +z, 3 -z; see <see cref="FellCommand"/>).
    /// </summary>
    Fell,
    /// <summary>Sound the ground at column (<see cref="UnitStore.JobX"/>, JobZ) (see <see cref="ProspectCommand"/>).</summary>
    Prospect,
    /// <summary>
    /// A pack pony brings goods out to the far site <see cref="UnitStore.JobTarget"/> (see <see cref="Economy.EconomySystem.StepBring"/>):
    /// fetches the good in <see cref="UnitStore.JobX"/> from storage <see cref="UnitStore.JobStore"/>, then carries it out.
    /// JobStore stays set while it carries goods for the site.
    /// </summary>
    Bring,
    /// <summary>
    /// Repair the damaged building <see cref="UnitStore.JobTarget"/> (see <see cref="RepairCommand"/>): mend it a block
    /// at a time from beside it, paying a share of its cost for each, until it is whole.
    /// </summary>
    Repair,
    /// <summary>
    /// Take down the player's own building <see cref="UnitStore.JobTarget"/>, marked for salvage (see
    /// <see cref="SalvageCommand"/>): work beside it until it is gone and half its cost is back in storage.
    /// </summary>
    Salvage,
    /// <summary>
    /// Mend the player's damaged siege machine, the unit <see cref="UnitStore.JobTarget"/> (an id; see
    /// <see cref="MendCommand"/>): walk up to it and give back its hit points a step at a time, paying a share of its cost.
    /// </summary>
    Mend,
    /// <summary>
    /// A fishing boat fishes from the dock <see cref="UnitStore.JobTarget"/> (see <see cref="UnitDef.Catch"/>): it sails
    /// to its fishing ground, column (<see cref="UnitStore.JobX"/>, JobZ), fishes there, and sails the catch home to the
    /// dock, again and again.
    /// </summary>
    Fish,
    /// <summary>
    /// Set the tree standing in column (<see cref="UnitStore.JobX"/>, JobZ), its trunk starting at level JobY, alight
    /// (see <see cref="KindleCommand"/> and <see cref="World.FireSystem"/>).
    /// </summary>
    Kindle,
    /// <summary>
    /// Sabotage the enemy building <see cref="UnitStore.JobTarget"/> (see <see cref="SabotageCommand"/>): walk to it and
    /// wreck its works. Clan Kage's saboteurs.
    /// </summary>
    Sabotage,
    /// <summary>
    /// Climb a wall, gate, tower or cliff without a ladder (see <see cref="ClimbCommand"/>): walk to its foot, column
    /// <see cref="UnitStore.JobTarget"/> (x * SizeZ + z), and climb its face onto column (<see cref="UnitStore.JobX"/>,
    /// JobZ) at level JobY. Clan Kage's climbers.
    /// </summary>
    Climb,
    /// <summary>
    /// Cut the road in column <see cref="UnitStore.JobTarget"/> (x * SizeZ + z), its road block under level
    /// <see cref="UnitStore.JobY"/> (see <see cref="CutRoadCommand"/>): walk onto it and tear it up, and the road round it.
    /// Clan Kage's road cutters.
    /// </summary>
    CutRoad,
    /// <summary>
    /// A schooner ships goods between two of its owner's docks (see <see cref="ShipGoodsCommand"/>): the dock
    /// <see cref="UnitStore.JobStore"/> and the dock <see cref="UnitStore.JobTarget"/>, carrying to each what the storage
    /// nearest it is short of under its supply rules from the storage nearest the other, back and forth. JobPhase
    /// ToStore heads for JobTarget, ToWork for JobStore.
    /// </summary>
    Ship,
    /// <summary>
    /// A boat with seats grapples the enemy boat <see cref="UnitStore.JobTarget"/> (see <see cref="GrappleCommand"/>,
    /// BoatSystem.Grapple.cs): it sails alongside, throws its grapples and holds it fast while its melee soldiers cross
    /// over to take it. <see cref="UnitStore.JobX"/> counts the ticks the grapples have held, JobRetry its tries to close.
    /// </summary>
    Grapple,
    /// <summary>
    /// Dig the mine gallery <see cref="UnitStore.JobTarget"/> under an enemy wall (see <see cref="Economy.Gallery"/>): take its
    /// next step, digging and propping, again and again. <see cref="UnitStore.JobX"/> is one more than the step it is on
    /// (0 for none yet). Sappers.
    /// </summary>
    Undermine,
}

/// <summary>Where a unit is in its job's cycle.</summary>
public enum JobPhase : byte
{
    /// <summary>Walking to the work: the block, or the job's building.</summary>
    ToWork = 0,
    /// <summary>At the work, working (or holding position for a raid).</summary>
    Working,
    /// <summary>Walking to storage <see cref="UnitStore.JobStore"/> to drop off what it carries.</summary>
    ToStore,
    /// <summary>Walking to storage <see cref="UnitStore.JobStore"/> to pick up goods for the job's building.</summary>
    Fetch,
    /// <summary>Nothing to do right now; checks again shortly.</summary>
    Wait,
}

/// <summary>
/// All units, stored as parallel arrays (structure of arrays) so the per-tick systems walk memory
/// in order and thousands of units stay cheap. A unit keeps the same <see cref="Id"/> for life;
/// its array index can change when another unit is removed (the last unit moves into the gap).
///
/// Positions: <see cref="X"/>/<see cref="Z"/> are horizontal block coordinates in fixed point
/// (a block's centre is at +0.5); <see cref="Y"/> is the level the unit's feet occupy, i.e. it
/// stands on the solid block at Y - 1.
/// </summary>
public sealed class UnitStore
{
    public int Count { get; private set; }

    public int[] Id = Array.Empty<int>();
    public int[] Owner = Array.Empty<int>();
    public int[] Def = Array.Empty<int>();
    public Fix64[] X = Array.Empty<Fix64>();
    public Fix64[] Z = Array.Empty<Fix64>();
    public int[] Y = Array.Empty<int>();
    /// <summary>Position at the start of the current tick, for smooth drawing between ticks. Not part of the state hash.</summary>
    public Fix64[] PrevX = Array.Empty<Fix64>();
    public Fix64[] PrevZ = Array.Empty<Fix64>();
    public int[] PrevY = Array.Empty<int>();
    public int[] Hp = Array.Empty<int>();
    public UnitOrder[] Order = Array.Empty<UnitOrder>();
    public int[] OrderX = Array.Empty<int>();
    public int[] OrderZ = Array.Empty<int>();
    /// <summary>Units ordered together share a group; used to settle crowds at the destination.</summary>
    public int[] Group = Array.Empty<int>();
    public Fix64[] ArriveRadius = Array.Empty<Fix64>();
    /// <summary>Ticks in a row the unit could not make progress.</summary>
    public int[] Blocked = Array.Empty<int>();
    /// <summary>Flow field the unit's move order follows (see <see cref="PathService"/>), or 0.</summary>
    public int[] Field = Array.Empty<int>();

    // Formations (see Formations and UnitMovement).
    /// <summary>
    /// The unit's last move was a formation move: it walks to its own place (<see cref="SlotX"/>, <see cref="SlotZ"/>)
    /// rather than to the order's column, which is where the formation's middle is. Stays set after it gets
    /// there, for the way it faces, until it is given another order.
    /// </summary>
    public bool[] Formation = Array.Empty<bool>();
    /// <summary>Where the unit's place in its formation is (block coordinates, a block's centre at +0.5).</summary>
    public Fix64[] SlotX = Array.Empty<Fix64>();
    public Fix64[] SlotZ = Array.Empty<Fix64>();
    /// <summary>Which way the formation faces (a unit vector), or zero.</summary>
    public Fix64[] FaceX = Array.Empty<Fix64>();
    public Fix64[] FaceZ = Array.Empty<Fix64>();
    /// <summary>
    /// Which way the unit last looked (whole numbers, the larger of the two 1024 long), or zero while it has not yet looked
    /// any way: what its sight's cone points along under fog of war (issue #305, see <see cref="VisionSystem"/>).
    /// </summary>
    public int[] LookX = Array.Empty<int>();
    public int[] LookZ = Array.Empty<int>();
    /// <summary>Fastest the unit walks on its formation move (blocks per tick, before roads): the slowest unit's speed.</summary>
    public Fix64[] SpeedCap = Array.Empty<Fix64>();
    /// <summary>
    /// How far (blocks per tick, across) the unit slid last tick on ice: on ice it keeps most of it, so it is
    /// slow to get going, to turn and to stop (see <see cref="UnitMovement"/>). Zero off ice.
    /// </summary>
    public Fix64[] SlideX = Array.Empty<Fix64>(), SlideZ = Array.Empty<Fix64>();
    /// <summary>Ticks left in which a formation unit that got stuck keeping its place follows its own way instead.</summary>
    public int[] Loose = Array.Empty<int>();

    public UnitJob[] Job = Array.Empty<UnitJob>();
    public JobPhase[] Phase = Array.Empty<JobPhase>();
    /// <summary>The job's building id (site, farm, smelter, raid target), the town a caravan trades with, or 0.</summary>
    public int[] JobTarget = Array.Empty<int>();
    /// <summary>Gather: the block being worked. Haul while fetching: X is the good to fetch. Trade: X is the route's length.</summary>
    public int[] JobX = Array.Empty<int>();
    public int[] JobY = Array.Empty<int>();
    public int[] JobZ = Array.Empty<int>();
    /// <summary>Gather: the kind of block being gathered, so the worker can find more of it nearby.</summary>
    public BlockType[] JobBlock = Array.Empty<BlockType>();
    /// <summary>Ticks of work done on the current block or harvest, or ticks left to wait.</summary>
    public int[] JobTimer = Array.Empty<int>();
    /// <summary>Storage building the unit is heading to, or 0.</summary>
    public int[] JobStore = Array.Empty<int>();
    /// <summary>Times in a row the unit's walk to its work ended short of it.</summary>
    public int[] JobRetry = Array.Empty<int>();
    /// <summary>Gather: blocks in a row the unit could not get to (see <see cref="Economy.EconomySystem.MaxMisses"/>).</summary>
    public int[] JobMisses = Array.Empty<int>();
    public Good[] Carry = Array.Empty<Good>();
    public int[] CarryAmount = Array.Empty<int>();

    // Combat (see CombatSystem).
    public CombatOrder[] Combat = Array.Empty<CombatOrder>();
    /// <summary>The unit it is fighting (id), or 0.</summary>
    public int[] Target = Array.Empty<int>();
    /// <summary>The building it is attacking (id), or 0.</summary>
    public int[] TargetBuilding = Array.Empty<int>();
    /// <summary>Where an attack-move ends: column (DestX, DestZ) at level DestY.</summary>
    public int[] DestX = Array.Empty<int>();
    public int[] DestZ = Array.Empty<int>();
    public int[] DestY = Array.Empty<int>();
    /// <summary>On a patrol, the other end of it (where it walks back to from DestX, DestZ, DestY).</summary>
    public int[] PatrolX = Array.Empty<int>();
    public int[] PatrolZ = Array.Empty<int>();
    public int[] PatrolY = Array.Empty<int>();
    /// <summary>Patrolling an area: the far corner of it (PatrolX, PatrolZ is the near one).</summary>
    public int[] AreaX = Array.Empty<int>();
    public int[] AreaZ = Array.Empty<int>();
    /// <summary>
    /// On a patrol: 1 once its walk to the end it is heading for has ended (it turns round), plus 2 for every
    /// walk in a row that ended short of its end (see <see cref="CombatSystem"/>). 0 otherwise.
    /// </summary>
    public int[] PatrolState = Array.Empty<int>();
    /// <summary>On a guard order, the unit (id) it guards, or 0.</summary>
    public int[] GuardUnit = Array.Empty<int>();
    /// <summary>On a guard order, the building (id) it guards, or 0.</summary>
    public int[] GuardBuilding = Array.Empty<int>();
    /// <summary>Ticks until it can hit again.</summary>
    public int[] Cooldown = Array.Empty<int>();
    /// <summary>0 to <see cref="CombatSystem.MaxMorale"/>: falls when allies die nearby; the unit routs when it breaks.</summary>
    public int[] Morale = Array.Empty<int>();
    /// <summary>Ticks of routing left: it runs and ignores orders until then. 0 when it is not routing.</summary>
    public int[] Rout = Array.Empty<int>();
    /// <summary>Chases in a row that ended out of reach of the target.</summary>
    public int[] ChaseRetry = Array.Empty<int>();
    /// <summary>
    /// The enemy (id) it last gave up chasing, out of its reach or its leash (a werewolf up a cliff, a crawler in the
    /// caves far below): it does not pick that one again on its own, only answers it if it hits it, so it
    /// no longer turns back and forth between that enemy and where it was going. Cleared once it takes on another
    /// enemy, so the one it let be can be picked again later. 0 for none.
    /// </summary>
    public int[] Spurned = Array.Empty<int>();
    /// <summary>
    /// The first enemy it gave up on as out of its reach since it last landed a blow, let be until it lands one: with two
    /// out of its reach (two giant spiders in a cave under a hill) <see cref="Spurned"/> alone had it turn from one to the
    /// other for minutes, and a computer player's final push stood there (issue #614). 0 for none.
    /// </summary>
    public int[] Spurned2 = Array.Empty<int>();
    /// <summary>
    /// The building (id) it was sent to attack and could not get to, while it breaks through a wall in the way
    /// (see <see cref="CombatSystem"/>): it goes back to that building when the wall is down. 0 otherwise.
    /// </summary>
    public int[] BreachFor = Array.Empty<int>();
    /// <summary>Ticks before it looks for a fight again, after giving up on one.</summary>
    public int[] CombatWait = Array.Empty<int>();
    /// <summary>The nearest unit (id) that hit it in the last tick, or 0.</summary>
    public int[] HitBy = Array.Empty<int>();
    /// <summary>Its last look at its target found no clear line to shoot along.</summary>
    public bool[] LosBlocked = Array.Empty<bool>();
    /// <summary>Badly wounded, it has pulled back to a healer of its side to be patched up (see CombatSystem.PatchUp.cs).</summary>
    public bool[] PatchingUp = Array.Empty<bool>();
    /// <summary>Swapped out of its army's line, it rests behind it and chases nobody (see ArmySystem.Rotation.cs).</summary>
    public bool[] SteppedBack = Array.Empty<bool>();
    public UnitStance[] Stance = Array.Empty<UnitStance>();
    /// <summary>The tick it last hit something or was hit, or 0 if it never has: once out of the fight for a while, it heals on its own.</summary>
    public long[] LastFight = Array.Empty<long>();
    /// <summary>Hundredths of a hit point it has healed on its own toward the next whole one.</summary>
    public Fix64[] Mending = Array.Empty<Fix64>();

    // Automation (see Automation.AutomationSystem).
    /// <summary>A worker that takes the nearest needed job on its own whenever it has nothing to do.</summary>
    public bool[] Auto = Array.Empty<bool>();
    /// <summary>
    /// The player has moved, stopped or sent it to fight since its last job: automation leaves the worker
    /// where it is until it is given a job or switched to automatic again.
    /// </summary>
    public bool[] Held = Array.Empty<bool>();
    /// <summary>
    /// Auto-cast: automation casts its targeted spells for it at good moments (see <c>AutomationSystem.AutoCast.cs</c>).
    /// Trained units take their player's default (<see cref="Economy.PlayerEconomy.AutoCast"/>).
    /// </summary>
    public bool[] AutoCast = Array.Empty<bool>();
    /// <summary>
    /// Its priority list (see <see cref="Automation.WorkPriorities"/>), or
    /// <see cref="Automation.WorkPriorities.UseDefault"/> to follow its player's default list.
    /// </summary>
    public ulong[] Priorities = Array.Empty<ulong>();

    // Evolution (see EvolutionSystem).
    /// <summary>Experience earned from fighting, building and staying alive, for factions whose units earn it.</summary>
    public int[] Xp = Array.Empty<int>();
    /// <summary>
    /// The unit's valour: what it has earned in battle toward its veteran rank (see <see cref="CombatSystem.RankOf"/>,
    /// CombatSystem.Veterancy.cs). Every faction's soldiers earn it.
    /// </summary>
    public int[] Valor = Array.Empty<int>();

    /// <summary>A hero's renown: what it has earned toward its hero levels since it became a hero (see <see cref="HeroSystem"/>).</summary>
    public int[] Renown = Array.Empty<int>();

    /// <summary>How boldly a hero fights on its own (see <c>HeroSystem.Tactics.cs</c>): Steady unless its player said otherwise.</summary>
    public HeroBoldness[] Boldness = Array.Empty<HeroBoldness>();
    /// <summary>
    /// A hero that pulled out of a fight to heal: where it goes back to once it is fit, packed as x * 65536 + z + 1, or 0
    /// (see <c>HeroSystem.Tactics.cs</c>).
    /// </summary>
    public int[] Rejoin = Array.Empty<int>();

    /// <summary>
    /// The skills a hero has learned, one to a hero level from level 2: the skill's index in
    /// <see cref="Content.ContentDb.HeroSkills"/> plus 1, <see cref="HeroSystem.SlotBits"/> bits a level, 0 for none yet.
    /// </summary>
    public int[] Learned = Array.Empty<int>();

    /// <summary>The tick a hero's second wind can come again (see <see cref="HeroSystem"/>).</summary>
    public long[] WindReady = Array.Empty<long>();

    // Monsters (see MonsterSystem).
    /// <summary>
    /// A wild monster a taming faction beat: it is its new owner's, but lies low (no orders, no fighting)
    /// until they have it ridden or recruited.
    /// </summary>
    public bool[] Subdued = Array.Empty<bool>();
    /// <summary>The relic the unit bears (its index in <see cref="Content.ContentDb.Relics"/> plus one), or 0 for none.</summary>
    public short[] Relic = Array.Empty<short>();
    /// <summary>A hero's second and third relics, as <see cref="Relic"/> (see <see cref="Simulation.RelicSlotsOf"/>); 0 for none.</summary>
    public short[] Relic2 = Array.Empty<short>(), Relic3 = Array.Empty<short>();
    /// <summary>True if unit i bears any relic.</summary>
    public bool BearsAnyRelic(int i) => Relic[i] != 0 || Relic2[i] != 0 || Relic3[i] != 0;
    /// <summary>The ticks a relic's power can come again: a quake, a ward, a war horn (see <see cref="CombatSystem"/>'s Relics part).</summary>
    public long[] QuakeReady = Array.Empty<long>(), WardReady = Array.Empty<long>(), HornReady = Array.Empty<long>();
    /// <summary>Ticks left of the charge a war horn relic's bearer is sounding (0 if none).</summary>
    public int[] HornLeft = Array.Empty<int>();
    /// <summary>
    /// The boat the unit rides in (its id, see <see cref="BoatSystem"/>), or 0 on foot. A unit aboard goes where the boat
    /// goes and takes no orders until it is put ashore.
    /// </summary>
    public int[] Aboard = Array.Empty<int>();

    // City-states (see Economy.CityStateSystem).
    /// <summary>
    /// The city-state town the unit serves (its id), or 0 for a player's own unit: one of the town's guards,
    /// or a caravan carrying its tribute. Such units belong to whoever holds the town (the wild side while
    /// nobody does), take no orders, need no housing and eat nothing.
    /// </summary>
    public int[] Town = Array.Empty<int>();

    /// <summary>
    /// The mercenary company the unit serves (see <see cref="MercenarySystem"/>): its index plus one while it fights for
    /// its employer, minus that while it is leaving (walking home, taking no orders), 0 for any other unit. A company's
    /// soldiers need no housing.
    /// </summary>
    public int[] Company = Array.Empty<int>();

    /// <summary>
    /// How hurt each part of each unit is: the hit points lost there and not yet mended, at most 255, at
    /// <c>i * Body.Parts + (int)part</c> (see <see cref="Wound(int, BodyPart)"/>). Healing mends them.
    /// </summary>
    public byte[] Wounds = Array.Empty<byte>();
    /// <summary>Which of the unit's parts have a bleeding wound: bit <c>1 &lt;&lt; (int)part</c>, set by slash and pierce hits, cleared when the part mends.</summary>
    public byte[] Bleeding = Array.Empty<byte>();
    /// <summary>
    /// Hit points each part's bleeding wound has still to lose before it clots on its own, at
    /// <c>i * Body.Parts + (int)part</c>; above 0 exactly when the part's <see cref="Bleeding"/> bit is set.
    /// </summary>
    public byte[] BleedLeft = Array.Empty<byte>();
    /// <summary>
    /// Which of its bleeding wounds are grievous (bit <c>1 &lt;&lt; (int)part</c>): a lost limb or the like (#73).
    /// They bleed fast and never clot on their own; only a healer or getting home stops them.
    /// </summary>
    public byte[] Grievous = Array.Empty<byte>();
    /// <summary>The unit (id) whose blow last made it bleed, or 0: it gets the credit if the unit bleeds to death.</summary>
    public int[] Cutter = Array.Empty<int>();
    /// <summary>
    /// Armour the unit has on each part on top of its type's (<see cref="UnitDef.Armour"/>), at
    /// <c>i * Body.Parts + (int)part</c>: a piece found or given to this one unit. It keeps it when it evolves.
    /// </summary>
    public byte[] ExtraArmour = Array.Empty<byte>();
    /// <summary>
    /// For a unit that bursts out of the ground (<see cref="UnitDef.Burst"/>): whether it was underground at the last
    /// look (<see cref="CombatSystem.StepBurst"/>), and the ticks its blows still deal more since it came up.
    /// </summary>
    public bool[] Burrowed = Array.Empty<bool>();
    /// <summary>
    /// True while a burrowing monster tunnels under the ground (see <c>MonsterSystem.Burrows.cs</c>): it is off the land,
    /// moved by the monsters and not by walking, nobody can strike it or be struck by it, and only the churned earth
    /// over it shows where it is.
    /// </summary>
    public bool[] Delving = Array.Empty<bool>();
    /// <summary>
    /// The id of the ooze that has swallowed this unit, or 0 (see <c>CombatSystem.Oozes.cs</c>): sealed inside it, it is
    /// carried along with it, does nothing, cannot be struck, and is digested until the ooze dies and it falls out.
    /// </summary>
    public int[] Engulfed = Array.Empty<int>();
    /// <summary>
    /// For a skinchanger in disguise (see <c>MonsterSystem.Skinchangers.cs</c>): the player whose worker it looks like,
    /// plus one; 0 for a unit in its own shape. Nobody picks a unit in disguise to fight on their own, and it fights nobody.
    /// </summary>
    public byte[] Guise = Array.Empty<byte>();
    public int[] BurstLeft = Array.Empty<int>();
    /// <summary>
    /// The players who bear the unit a grudge, a bit (1 &lt;&lt; player) each (the Dwarves' Book of Grudges, see
    /// <see cref="CombatSystem.BearGrudge"/>): it killed one of their units while they kept grudges. It keeps them for life.
    /// </summary>
    public byte[] Grudged = Array.Empty<byte>();
    /// <summary>
    /// The unit stands in a shield wall (see <see cref="CombatSystem"/>, <see cref="ShieldWallCommand"/>), facing
    /// (<see cref="WallX"/>, <see cref="WallZ"/>), a unit vector or near enough, fixed when it raised the wall.
    /// </summary>
    public bool[] ShieldWall = Array.Empty<bool>();
    public Fix64[] WallX = Array.Empty<Fix64>(), WallZ = Array.Empty<Fix64>();
    /// <summary>
    /// Ticks left in which the unit cannot walk: it is lowering its shield wall, or a rider thrown back by one.
    /// </summary>
    public int[] Stunned = Array.Empty<int>();
    /// <summary>Ticks left stepping back from a melee enemy between shots (skirmishing, see <c>CombatSystem.BattleSense.cs</c>), or a healer walking to tend an ally (<c>CombatSystem.BackLine.cs</c>).</summary>
    public int[] Kite = Array.Empty<int>();
    /// <summary>
    /// For a war drummer (<see cref="UnitDef.Drums"/>): ticks left of the charge it is beating, and ticks until it can
    /// beat the next (see <see cref="ChargeCommand"/>).
    /// </summary>
    public int[] DrumLeft = Array.Empty<int>(), DrumWait = Array.Empty<int>();

    /// <summary>
    /// Smoke bombs (Clan Kage's, see <see cref="SmokeCommand"/>): ticks the unit waits before it can throw the next.
    /// </summary>
    public int[] SmokeWait = Array.Empty<int>();

    /// <summary>
    /// Caltrops (Clan Kage's, see <see cref="CaltropsCommand"/>): ticks the unit waits before it can scatter more.
    /// </summary>
    public int[] CaltropWait = Array.Empty<int>();

    /// <summary>
    /// Shadow step (Clan Kage's, see <see cref="ShadowStepCommand"/>): ticks the caster waits before it can step again.
    /// </summary>
    public int[] StepWait = Array.Empty<int>();

    /// <summary>
    /// Glamour (the Fey's, see <see cref="GlamourCommand"/>): for an illusion, the ticks it has left before it fades (0 for
    /// a real unit); for a caster, <see cref="GlamourWait"/> is the ticks it waits before it can weave the next.
    /// </summary>
    public int[] Illusion = Array.Empty<int>(), GlamourWait = Array.Empty<int>();

    /// <summary>
    /// Blinding dark (Clan Kage's, see <see cref="DarknessCommand"/>): ticks the caster waits before it can cast the next.
    /// </summary>
    public int[] DarkWait = Array.Empty<int>();
    /// <summary>
    /// Curse of ruin (Clan Kage's, see <see cref="CurseCommand"/>): ticks the caster waits before it can curse the next building.
    /// </summary>
    public int[] CurseWait = Array.Empty<int>();
    /// <summary>
    /// Enchanted sleep (the Fey's, see <see cref="SlumberCommand"/>): ticks the enchanter waits before it can cast the next.
    /// </summary>
    public int[] SleepWait = Array.Empty<int>();
    /// <summary>
    /// The Settlers' Forced march (see <see cref="ForcedMarchCommand"/>): ticks of the march the unit has left
    /// (<see cref="Marching"/>), ticks it is winded after it (<see cref="Winded"/>), and ticks before it can be pushed on
    /// the next (<see cref="MarchWait"/>, from the start of the march).
    /// </summary>
    public int[] Marching = Array.Empty<int>(), Winded = Array.Empty<int>(), MarchWait = Array.Empty<int>();
    /// <summary>
    /// Ticks the unit has left asleep under a Fey enchanter's spell: it neither walks, fights nor works, and anything that
    /// hurts it wakes it (see <c>Units/CombatSystem.Slumber.cs</c>).
    /// </summary>
    public int[] Asleep = Array.Empty<int>();

    /// <summary>
    /// Runes of warding (the Dwarves', see <see cref="WardCommand"/>): ticks the runesmith waits before it can carve the next.
    /// </summary>
    public int[] WardWait = Array.Empty<int>();

    /// <summary>
    /// Bring down the roof (the Dwarves', see <see cref="CaveInCommand"/>): ticks the sapper waits before it can bring down the next.
    /// </summary>
    public int[] CaveWait = Array.Empty<int>();

    /// <summary>
    /// The watch bell (the Settlers', see <see cref="RingBellCommand"/>): ticks the worker is still called to arms, guarding
    /// the town hall that rang for it (<see cref="GuardBuilding"/>). 0 when it is not.
    /// </summary>
    public int[] Called = Array.Empty<int>();

    /// <summary>Sabotage (Clan Kage's, see <see cref="SabotageCommand"/>): ticks the saboteur waits before the next.</summary>
    public int[] SabotageWait = Array.Empty<int>();
    /// <summary>Cut roads (Clan Kage's, see <see cref="CutRoadCommand"/>): ticks the cutter waits before the next.</summary>
    public int[] CutWait = Array.Empty<int>();
    /// <summary>
    /// A unit a charge was beaten for (see <c>CombatSystem.Drums.cs</c>): the charge it was last armed by (the tick
    /// that charge ends), the ticks its next blow still deals more, and how many percent more.
    /// </summary>
    public int[] ChargeMark = Array.Empty<int>(), ChargeLeft = Array.Empty<int>(), ChargeBlow = Array.Empty<int>();
    /// <summary>
    /// Beast pens (see <c>CombatSystem.Stampede.cs</c>): the pen (building id) the beast is kept in (0: none; a penned beast
    /// takes no orders and does not fight), and the pen it is on its way into (0: none).
    /// </summary>
    public int[] Penned = Array.Empty<int>(), PenFor = Array.Empty<int>();
    /// <summary>
    /// A beast in a stampede: 1 running to the line's start (<see cref="RunAX"/>, <see cref="RunAZ"/>), 2 on along it to its
    /// end (<see cref="RunBX"/>, <see cref="RunBZ"/>), 0 not running; the columns it may still run; and the pen type
    /// (<see cref="Economy.BuildingDef.Index"/>) whose numbers it runs by, kept while it is tired.
    /// </summary>
    public int[] RunStage = Array.Empty<int>(), RunDef = Array.Empty<int>();
    public Fix64[] RunAX = Array.Empty<Fix64>(), RunAZ = Array.Empty<Fix64>(), RunBX = Array.Empty<Fix64>(), RunBZ = Array.Empty<Fix64>(),
        RunLeft = Array.Empty<Fix64>();
    /// <summary>Ticks left in which a beast is tired after a stampede and walks slower.</summary>
    public int[] Tired = Array.Empty<int>();
    /// <summary>
    /// Webs (a giant spider's bite, see <c>CombatSystem.Webs.cs</c>): ticks left caught in silk, and the percent of its
    /// pace it walks at meanwhile. 0 ticks: not webbed.
    /// </summary>
    public int[] Webbed = Array.Empty<int>(), WebPace = Array.Empty<int>();
    /// <summary>
    /// Hobbled (a raptor's bite, see <c>CombatSystem.Webs.cs</c>): ticks left hobbled, and the percent of its pace it
    /// walks at meanwhile. 0 ticks: not hobbled.
    /// </summary>
    public int[] Hobbled = Array.Empty<int>(), HobblePace = Array.Empty<int>();
    /// <summary>
    /// Bewitched (a wild huntsman's blow, see <c>CombatSystem.Bewitch.cs</c>): ticks left bewitched, and the percent less
    /// its own blows deal meanwhile. 0 ticks: not bewitched.
    /// </summary>
    public int[] Bewitched = Array.Empty<int>(), BewitchCut = Array.Empty<int>();
    /// <summary>
    /// Hexed (a witch coven's curse, see <c>MonsterSystem.Covens.cs</c>): the tick the hex lifts (none from then on), the
    /// coven (lair id) that laid it, the percent less its blows deal and the percent of its pace it walks at meanwhile.
    /// </summary>
    public long[] HexUntil = Array.Empty<long>();
    public int[] HexBy = Array.Empty<int>(), HexCut = Array.Empty<int>(), HexPace = Array.Empty<int>();
    /// <summary>Ticks left of the acid eating at the unit (the Deepfolk's Corrosive spit), and how many percent more every
    /// hit on it deals meanwhile; 0 for none (see <c>CombatSystem.Acid.cs</c>).</summary>
    public int[] Corroded = Array.Empty<int>(), CorrodeMore = Array.Empty<int>();
    /// <summary>Ticks left of the stagger a blow put the unit in (the Dwarves' Staggering blows), and ticks until it can be
    /// staggered again; 0 for none (see <c>CombatSystem.Stagger.cs</c>).</summary>
    public int[] Staggered = Array.Empty<int>(), StaggerFree = Array.Empty<int>();
    /// <summary>
    /// Combo moves (see <c>CombatSystem.Combos.cs</c>): ticks left reeling from a set-up (it neither walks nor strikes,
    /// and a blow from another of the setter's side finishes it), ticks until it can be set up again, and the setter's
    /// unit id and player; 0 for none.
    /// </summary>
    public int[] Reeling = Array.Empty<int>(), ReelFree = Array.Empty<int>(), ReelBy = Array.Empty<int>(), ReelOwner = Array.Empty<int>();
    /// <summary>
    /// Shield cover (see <c>CombatSystem.Combos.cs</c>): the unit id of the archer of its side this soldier covers, the
    /// unit id of the shooter it covers it from, ticks left of the cover, and ticks before it covers again; 0 for none.
    /// </summary>
    public int[] Covering = Array.Empty<int>(), CoverFrom = Array.Empty<int>(), CoverLeft = Array.Empty<int>(), CoverWait = Array.Empty<int>();
    /// <summary>Ticks left frozen fast in the ice (see CombatSystem.Elements.cs): it neither walks nor strikes; 0 when not.</summary>
    public int[] Frozen = Array.Empty<int>();
    /// <summary>Ticks left of the unit's thirst for vengeance after one of its kin fell near it (the Dwarves' Avenge the
    /// fallen), and how many percent harder it strikes meanwhile; 0 for none (see <c>CombatSystem.Vengeance.cs</c>).</summary>
    public int[] Avenging = Array.Empty<int>(), AvengeMore = Array.Empty<int>();
    /// <summary>Ticks left of the unit's bloodlust after it killed an enemy (the Orcs' Bloodlust), and how many percent
    /// faster it moves meanwhile; 0 for none (see <c>CombatSystem.Bloodlust.cs</c>).</summary>
    public int[] Lusting = Array.Empty<int>(), LustPace = Array.Empty<int>();
    /// <summary>Ticks left of the roots holding the unit to the spot (the Elves' Grasping roots), and ticks until it can be
    /// rooted again; 0 for none (see <c>CombatSystem.Roots.cs</c>).</summary>
    public int[] Entangled = Array.Empty<int>(), EntangleFree = Array.Empty<int>();
    /// <summary>Ticks left of the faerie fire outlining the unit (the Fey's Faerie fire); 0 for none. <see cref="GlowBy"/>
    /// holds a bit for each player whose units lit it, who see it wherever it goes (see <c>CombatSystem.FaerieFire.cs</c>).</summary>
    public int[] Glowing = Array.Empty<int>();
    /// <summary>A bit (1 &lt;&lt; player) for each player whose wisps lit the faerie fire on the unit; 0 once it goes out.</summary>
    public byte[] GlowBy = Array.Empty<byte>();
    /// <summary>Ticks left of the dash after the unit shed its tail (the Reptilians' Shed tail), and ticks until its tail
    /// has grown back; 0 for none (see <c>CombatSystem.ShedTail.cs</c>).</summary>
    public int[] Dashing = Array.Empty<int>(), TailWait = Array.Empty<int>();
    /// <summary>The tick the unit last dived out of harm's way it saw coming; 0 if it never has (see <c>CombatSystem.Dodge.cs</c>).</summary>
    public long[] Dived = Array.Empty<long>();
    /// <summary>
    /// Where a rooted unit (a treant, <see cref="UnitDef.Rooted"/>) stood at its last once-a-second look: if it still
    /// stands there it has taken root (see <c>CombatSystem.Treants.cs</c>).
    /// </summary>
    public Fix64[] RootX = Array.Empty<Fix64>(), RootZ = Array.Empty<Fix64>();
    /// <summary>
    /// A goring unit's run (a tusker, <see cref="UnitDef.Gore"/>; see <c>CombatSystem.Gore.cs</c>): where it stood at the
    /// last look, the columns it has run since its last blow or rest, and the ticks it has stood still since it last moved.
    /// </summary>
    public Fix64[] GoreX = Array.Empty<Fix64>(), GoreZ = Array.Empty<Fix64>(), GoreRun = Array.Empty<Fix64>();
    /// <summary>Ticks a goring unit has stood still (see <see cref="GoreRun"/>).</summary>
    public int[] GoreStill = Array.Empty<int>();
    /// <summary>
    /// A cavalry charge's knock (see <c>CombatSystem.Charges.cs</c>): ticks the unit is still down after a charging rider
    /// bowled it over (0 when it is on its feet), and which way the blow threw it (hundredths of a column, rider to struck).
    /// </summary>
    public int[] Downed = Array.Empty<int>(), DownX = Array.Empty<int>(), DownZ = Array.Empty<int>();
    /// <summary>
    /// A rider wheeling out of a melee to charge again (see <c>CombatSystem.Charges.cs</c>): ticks the wheel has left (0 when
    /// it is not wheeling), and the blows it has struck since it last came in.
    /// </summary>
    public int[] Wheel = Array.Empty<int>(), RiderBlows = Array.Empty<int>();
    /// <summary>
    /// A bracing unit (the Dwarves' Braced crossbows, see <c>CombatSystem.Brace.cs</c>): where it stood at the last look,
    /// and the ticks it has stood there unmoved since.
    /// </summary>
    public Fix64[] BraceX = Array.Empty<Fix64>(), BraceZ = Array.Empty<Fix64>();
    public int[] Braced = Array.Empty<int>();
    /// <summary>
    /// Poison (a giant spider's bite, see <c>CombatSystem.Webs.cs</c>): ticks left poisoned, and the hit points it loses
    /// a second meanwhile. 0 ticks: not poisoned.
    /// </summary>
    public int[] Poisoned = Array.Empty<int>(), PoisonRate = Array.Empty<int>();
    /// <summary>
    /// The pace (percent of its own) a poisoned unit walks at while the poison lasts, for venom that numbs (the Reptilians'
    /// Numbing venom, see <c>CombatSystem.Webs.cs</c>); 0 for poison that does not numb.
    /// </summary>
    public int[] NumbPace = Array.Empty<int>();
    /// <summary>
    /// The plague (Clan Kage's, see <c>CombatSystem.Plague.cs</c>): ticks left sick, and ticks left after it (or a cure)
    /// in which it cannot catch it again. Both 0: well, and can catch it.
    /// </summary>
    public int[] Plagued = Array.Empty<int>(), PlagueFree = Array.Empty<int>();
    /// <summary>Ticks until a unit that spits webs (<see cref="WebDef.Range"/>) can spit again; 0 when it can.</summary>
    public int[] SpitWait = Array.Empty<int>();
    /// <summary>
    /// Molting (see <see cref="CombatSystem"/>, <see cref="MoltCommand"/>): ticks left shedding its shell, standing still
    /// and healing back to full, then ticks left soft after it, slower and with no armour. Both 0: not molting.
    /// </summary>
    public int[] Molting = Array.Empty<int>(), Soft = Array.Empty<int>();
    /// <summary>
    /// A flyer (see <see cref="UnitDef.Flight"/>, <c>UnitMovement.Flight.cs</c>): ticks left that it stays down after a
    /// blow before it climbs again; 0 when it is not held low.
    /// </summary>
    public int[] Low = Array.Empty<int>();
    /// <summary>
    /// Talons (see <see cref="FlightDef.Lift"/>, <c>CombatSystem.Talons.cs</c>). On a flyer: the unit (id) it has snatched up
    /// and carries (0 for none), ticks it still carries it before it lets go, and its hit points when it took hold (hurt
    /// enough since, it lets go). On the one carried: the flyer (id) that has it (0 for none). On one let go: ticks it has
    /// been falling (0 when it is on its feet), the level it was let go from, the flyer (id) that dropped it, and the hit points it loses a level it falls beyond a safe drop.
    /// </summary>
    public int[] Clutch = Array.Empty<int>(), ClutchLeft = Array.Empty<int>(), ClutchHp = Array.Empty<int>(), Clutched = Array.Empty<int>(),
        Plunge = Array.Empty<int>(), PlungeFrom = Array.Empty<int>(), PlungeBy = Array.Empty<int>(), PlungeHurt = Array.Empty<int>();
    /// <summary>
    /// A gargoyle (see <see cref="UnitDef.Stone"/>, <c>MonsterSystem.Gargoyles.cs</c>): 1 while it is stone (a statue that
    /// neither moves nor fights, hard to hurt but for a hammer), 0 while it is awake.
    /// </summary>
    public int[] Stone = Array.Empty<int>();
    /// <summary>A gargoyle cracking awake: ticks left until it is flesh again; 0 when it is not waking.</summary>
    public int[] Crack = Array.Empty<int>();
    /// <summary>
    /// A mimic (see <see cref="UnitDef.Mimic"/>, <c>MonsterSystem.Mimics.cs</c>): 1 while it poses as a treasure chest (it
    /// neither moves nor fights, and nobody sees it as anything but a chest), 0 while it is awake.
    /// </summary>
    public int[] Posing = Array.Empty<int>();
    /// <summary>A mimic just sprung: ticks left in which its first bite lands harder and holds its prey; 0 once it has bitten.</summary>
    public int[] Snap = Array.Empty<int>();
    /// <summary>
    /// A basilisk's stare (see <see cref="UnitDef.Gaze"/>, <c>CombatSystem.Gaze.cs</c>): how far the stone has crept over the
    /// unit, 0 (none) to <see cref="CombatSystem.StoneFull"/> (stone all over: it is petrified). It slows the unit, and falls
    /// back once nothing stares at it.
    /// </summary>
    public int[] Stoning = Array.Empty<int>();
    /// <summary>The last tick a basilisk's stare crept stone over the unit; 0 if none ever did.</summary>
    public long[] StonedAt = Array.Empty<long>();
    /// <summary>Petrified by a basilisk's stare: ticks left before the statue crumbles; 0 while it is not stone.</summary>
    public int[] Petrified = Array.Empty<int>();
    /// <summary>The basilisk (unit id) whose stare petrified the unit; its death breaks the stone.</summary>
    public int[] PetrifiedBy = Array.Empty<int>();
    /// <summary>A statue being chipped free by its friends: the work done so far (ticks of one friend's chipping).</summary>
    public int[] FreeWork = Array.Empty<int>();
    /// <summary>A basilisk: the unit (id) it is staring at now, or 0.</summary>
    public int[] GazeAt = Array.Empty<int>();
    /// <summary>A basilisk: ticks left of its stare (the warning first, then the stare itself); 0 when it is not staring.</summary>
    public int[] GazeLeft = Array.Empty<int>();
    /// <summary>A basilisk: ticks before it can stare again.</summary>
    public int[] GazeWait = Array.Empty<int>();
    /// <summary>A basilisk: which way its eyes look (whole numbers, 4096 long), or zero before it has looked any way.</summary>
    public int[] GlareX = Array.Empty<int>(), GlareZ = Array.Empty<int>();

    public int Wound(int i, BodyPart part) => Wounds[i * Body.Parts + (int)part];
    public bool IsBleeding(int i, BodyPart part) => (Bleeding[i] & (1 << (int)part)) != 0;
    public int Extra(int i, BodyPart part) => ExtraArmour[i * Body.Parts + (int)part];
    public int Bleed(int i, BodyPart part) => BleedLeft[i * Body.Parts + (int)part];

    /// <summary>The part stops bleeding (it clotted, mended or was stemmed).</summary>
    public void StopBleeding(int i, int part)
    {
        Bleeding[i] &= (byte)~(1 << part);
        Grievous[i] &= (byte)~(1 << part);
        BleedLeft[i * Body.Parts + part] = 0;
    }

    /// <summary>All of the unit's wounds stop bleeding.</summary>
    public void StopBleeding(int i)
    {
        Bleeding[i] = 0;
        Grievous[i] = 0;
        Array.Clear(BleedLeft, i * Body.Parts, Body.Parts);
    }

    private int[] _indexById = new int[64];
    private int _nextId = 1;

    public int Capacity => Id.Length;

    /// <summary>Adds a unit and returns its id.</summary>
    public int Spawn(int owner, int def, Fix64 x, int y, Fix64 z, int hp)
    {
        if (Count == Capacity) Grow(Math.Max(64, Capacity * 2));
        int i = Count++;
        int id = _nextId++;
        if (id >= _indexById.Length) Array.Resize(ref _indexById, Math.Max(id + 1, _indexById.Length * 2));
        _indexById[id] = i + 1; // stored +1 so 0 means "no unit"
        Id[i] = id;
        Owner[i] = owner;
        Def[i] = def;
        X[i] = PrevX[i] = x;
        Z[i] = PrevZ[i] = z;
        Y[i] = PrevY[i] = y;
        Hp[i] = hp;
        Order[i] = UnitOrder.Idle;
        OrderX[i] = OrderZ[i] = 0;
        Group[i] = 0;
        ArriveRadius[i] = Fix64.Zero;
        Blocked[i] = 0;
        Field[i] = 0;
        ClearFormation(i);
        Job[i] = UnitJob.None;
        Phase[i] = JobPhase.ToWork;
        JobTarget[i] = JobX[i] = JobY[i] = JobZ[i] = JobTimer[i] = JobStore[i] = JobRetry[i] = JobMisses[i] = 0;
        JobBlock[i] = BlockType.Air;
        Carry[i] = Good.Food;
        CarryAmount[i] = 0;
        Combat[i] = CombatOrder.Auto;
        Target[i] = TargetBuilding[i] = DestX[i] = DestZ[i] = DestY[i] = 0;
        PatrolX[i] = PatrolZ[i] = PatrolY[i] = PatrolState[i] = AreaX[i] = AreaZ[i] = 0;
        GuardUnit[i] = GuardBuilding[i] = 0;
        Cooldown[i] = Rout[i] = ChaseRetry[i] = CombatWait[i] = HitBy[i] = BreachFor[i] = Spurned[i] = Spurned2[i] = 0;
        Morale[i] = CombatSystem.MaxMorale;
        LosBlocked[i] = PatchingUp[i] = SteppedBack[i] = false;
        Stance[i] = UnitStance.Aggressive;
        LastFight[i] = 0;
        Mending[i] = Fix64.Zero;
        Auto[i] = Held[i] = AutoCast[i] = false;
        Priorities[i] = 0;
        Xp[i] = 0;
        Valor[i] = 0;
        Renown[i] = Learned[i] = 0;
        Boldness[i] = HeroBoldness.Steady;
        Rejoin[i] = 0;
        WindReady[i] = 0;
        Subdued[i] = false;
        Relic[i] = Relic2[i] = Relic3[i] = 0;
        QuakeReady[i] = WardReady[i] = HornReady[i] = 0;
        HornLeft[i] = 0;
        Aboard[i] = 0;
        Town[i] = 0;
        Company[i] = 0;
        Array.Clear(Wounds, i * Body.Parts, Body.Parts);
        Array.Clear(ExtraArmour, i * Body.Parts, Body.Parts);
        StopBleeding(i);
        Cutter[i] = 0;
        Burrowed[i] = false;
        Delving[i] = false;
        Engulfed[i] = 0;
        Guise[i] = 0;
        BurstLeft[i] = 0;
        Grudged[i] = 0;
        ShieldWall[i] = false;
        WallX[i] = WallZ[i] = Fix64.Zero;
        RootX[i] = x;
        RootZ[i] = z;
        GoreX[i] = x;
        GoreZ[i] = z;
        GoreRun[i] = Fix64.Zero;
        GoreStill[i] = 0;
        Downed[i] = DownX[i] = DownZ[i] = Wheel[i] = RiderBlows[i] = 0;
        BraceX[i] = x;
        BraceZ[i] = z;
        Braced[i] = 0;
        Stunned[i] = 0;
        Kite[i] = 0;
        DrumLeft[i] = DrumWait[i] = ChargeMark[i] = ChargeLeft[i] = ChargeBlow[i] = 0;
        SmokeWait[i] = CaltropWait[i] = StepWait[i] = SabotageWait[i] = CutWait[i] = 0;
        Illusion[i] = GlamourWait[i] = DarkWait[i] = CurseWait[i] = SleepWait[i] = Asleep[i] = WardWait[i] = CaveWait[i] = Called[i] = 0;
        Marching[i] = Winded[i] = MarchWait[i] = 0;
        Penned[i] = PenFor[i] = RunStage[i] = RunDef[i] = Tired[i] = Webbed[i] = WebPace[i] = Hobbled[i] = HobblePace[i] = Bewitched[i] = BewitchCut[i] = HexBy[i] = HexCut[i] = HexPace[i] = Corroded[i] = CorrodeMore[i] = Staggered[i] = StaggerFree[i] = Reeling[i] = ReelFree[i] = ReelBy[i] = ReelOwner[i] = Covering[i] = CoverFrom[i] = CoverLeft[i] = CoverWait[i] = Frozen[i] = Avenging[i] = AvengeMore[i] = Lusting[i] = LustPace[i] = Entangled[i] = EntangleFree[i] = Glowing[i] = Dashing[i] = TailWait[i] = Poisoned[i] = PoisonRate[i] = NumbPace[i] = SpitWait[i] = 0;
        Plagued[i] = PlagueFree[i] = 0;
        HexUntil[i] = 0;
        Dived[i] = 0;
        GlowBy[i] = 0;
        Molting[i] = Soft[i] = 0;
        Low[i] = 0;
        Clutch[i] = ClutchLeft[i] = ClutchHp[i] = Clutched[i] = Plunge[i] = PlungeFrom[i] = PlungeBy[i] = PlungeHurt[i] = 0;
        Stone[i] = Crack[i] = 0;
        Posing[i] = Snap[i] = 0;
        Stoning[i] = Petrified[i] = PetrifiedBy[i] = FreeWork[i] = GazeAt[i] = GazeLeft[i] = GazeWait[i] = GlareX[i] = GlareZ[i] = 0;
        StonedAt[i] = 0;
        RunAX[i] = RunAZ[i] = RunBX[i] = RunBZ[i] = RunLeft[i] = Fix64.Zero;
        SlideX[i] = SlideZ[i] = Fix64.Zero;
        LookX[i] = LookZ[i] = 0;
        return id;
    }

    /// <summary>The unit is no longer on a formation move: it walks to its order's column and faces where it walks.</summary>
    public void ClearFormation(int i)
    {
        Formation[i] = false;
        SlotX[i] = SlotZ[i] = FaceX[i] = FaceZ[i] = SpeedCap[i] = Fix64.Zero;
        Loose[i] = 0;
    }

    /// <summary>True if the unit walks somewhere fighting what it meets: an attack-move or a patrol.</summary>
    public bool FightsOnTheWay(int i) => Combat[i] is CombatOrder.AttackMove or CombatOrder.Patrol or CombatOrder.PatrolArea or CombatOrder.Guard;

    /// <summary>Back to the default of fighting what it meets while it stands: no target and no attack order.</summary>
    public void ClearCombat(int i)
    {
        Combat[i] = CombatOrder.Auto;
        Target[i] = TargetBuilding[i] = BreachFor[i] = 0;
        ChaseRetry[i] = CombatWait[i] = 0;
        Kite[i] = 0;
        PatrolX[i] = PatrolZ[i] = PatrolY[i] = PatrolState[i] = AreaX[i] = AreaZ[i] = 0;
        GuardUnit[i] = GuardBuilding[i] = 0;
        LosBlocked[i] = PatchingUp[i] = SteppedBack[i] = false;
    }

    /// <summary>Ends the unit's job (what it carries stays with it).</summary>
    public void ClearJob(int i)
    {
        Job[i] = UnitJob.None;
        Phase[i] = JobPhase.ToWork;
        JobTarget[i] = JobX[i] = JobY[i] = JobZ[i] = JobTimer[i] = JobStore[i] = JobRetry[i] = JobMisses[i] = 0;
        JobBlock[i] = BlockType.Air;
    }

    /// <summary>Array index of a unit, or -1 if it does not exist (never did, or was removed).</summary>
    public int IndexOf(int id) => id > 0 && id < _indexById.Length ? _indexById[id] - 1 : -1;

    public bool Exists(int id) => IndexOf(id) >= 0;

    /// <summary>Removes the unit at an index; the last unit takes its place.</summary>
    public void RemoveAt(int index)
    {
        if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
        _indexById[Id[index]] = 0;
        int last = --Count;
        if (index != last)
        {
            CopySlot(last, index);
            _indexById[Id[index]] = index + 1;
        }
    }

    public void Remove(int id)
    {
        int i = IndexOf(id);
        if (i >= 0) RemoveAt(i);
    }

    /// <summary>Remembers this tick's starting positions for interpolation.</summary>
    public void SavePrevious()
    {
        Array.Copy(X, PrevX, Count);
        Array.Copy(Z, PrevZ, Count);
        Array.Copy(Y, PrevY, Count);
    }

    /// <summary>FNV-1a over every field that affects the game.</summary>
    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(Count);
        Mix(_nextId);
        for (int i = 0; i < Count; i++)
        {
            Mix(Id[i]); Mix(Owner[i]); Mix(Def[i]);
            Mix(X[i].Raw); Mix(Z[i].Raw); Mix(Y[i]);
            Mix(Hp[i]); Mix((int)Order[i]); Mix(OrderX[i]); Mix(OrderZ[i]);
            Mix(Group[i]); Mix(ArriveRadius[i].Raw); Mix(Blocked[i]); Mix(Field[i]);
            Mix(Formation[i] ? 1 : 0); Mix(SlotX[i].Raw); Mix(SlotZ[i].Raw); Mix(FaceX[i].Raw); Mix(FaceZ[i].Raw); Mix(LookX[i]); Mix(LookZ[i]);
            Mix(SpeedCap[i].Raw); Mix(Loose[i]); Mix(SlideX[i].Raw); Mix(SlideZ[i].Raw);
            Mix((int)Job[i]); Mix((int)Phase[i]); Mix(JobTarget[i]); Mix(JobX[i]); Mix(JobY[i]); Mix(JobZ[i]);
            Mix((int)JobBlock[i]); Mix(JobTimer[i]); Mix(JobStore[i]); Mix(JobRetry[i]); Mix(JobMisses[i]);
            Mix((int)Carry[i]); Mix(CarryAmount[i]);
            Mix((int)Combat[i]); Mix(Target[i]); Mix(TargetBuilding[i]); Mix(DestX[i]); Mix(DestZ[i]); Mix(DestY[i]);
            Mix(PatrolX[i]); Mix(PatrolZ[i]); Mix(PatrolY[i]); Mix(PatrolState[i]); Mix(AreaX[i]); Mix(AreaZ[i]); Mix(GuardUnit[i]); Mix(GuardBuilding[i]);
            Mix(Cooldown[i]); Mix(Morale[i]); Mix(Rout[i]); Mix(ChaseRetry[i]); Mix(Spurned[i]); Mix(Spurned2[i]); Mix(CombatWait[i]); Mix(HitBy[i]); Mix(BreachFor[i]);
            Mix(LosBlocked[i] ? 1 : 0); Mix((int)Stance[i]); Mix(LastFight[i]); Mix(Mending[i].Raw); Mix(PatchingUp[i] ? 1 : 0); Mix(SteppedBack[i] ? 1 : 0);
            Mix(Auto[i] ? 1 : 0); Mix(Held[i] ? 1 : 0); Mix(AutoCast[i] ? 1 : 0); Mix((long)Priorities[i]);
            Mix(Xp[i]); Mix(Valor[i]); Mix(Renown[i]); Mix(Learned[i]); Mix(WindReady[i]); Mix(Subdued[i] ? 1 : 0); Mix(Town[i]); Mix(Company[i]); Mix(Relic[i]); Mix(Aboard[i]);
            if (Boldness[i] != HeroBoldness.Steady || Rejoin[i] != 0) { Mix((int)Boldness[i] + 77); Mix(Rejoin[i]); }
            if (Relic2[i] != 0 || Relic3[i] != 0 || HornLeft[i] != 0) { Mix(Relic2[i]); Mix(Relic3[i]); Mix(HornLeft[i]); }
            if (QuakeReady[i] != 0 || WardReady[i] != 0 || HornReady[i] != 0) { Mix(QuakeReady[i]); Mix(WardReady[i]); Mix(HornReady[i]); }
            if (Reeling[i] != 0 || ReelFree[i] != 0 || ReelBy[i] != 0 || ReelOwner[i] != 0 || Covering[i] != 0 || CoverFrom[i] != 0 || CoverLeft[i] != 0 || CoverWait[i] != 0) { Mix(9091); Mix(Reeling[i]); Mix(ReelFree[i]); Mix(ReelBy[i]); Mix(ReelOwner[i]); Mix(Covering[i]); Mix(CoverFrom[i]); Mix(CoverLeft[i]); Mix(CoverWait[i]); }
            for (int p = 0; p < Body.Parts; p++)
                Mix(Wounds[i * Body.Parts + p] | ExtraArmour[i * Body.Parts + p] << 8 | BleedLeft[i * Body.Parts + p] << 16);
            Mix(Bleeding[i]); Mix(Grievous[i]); Mix(Cutter[i]);
            Mix(Burrowed[i] ? 1 : 0); Mix(Delving[i] ? 1 : 0); Mix(BurstLeft[i]); Mix(Engulfed[i]);
            if (Guise[i] != 0) Mix(Guise[i] + 1000); Mix(Grudged[i]);
            Mix(ShieldWall[i] ? 1 : 0); Mix(WallX[i].Raw); Mix(WallZ[i].Raw); Mix(RootX[i].Raw); Mix(RootZ[i].Raw); Mix(Stunned[i]); Mix(Kite[i]);
            Mix(GoreX[i].Raw); Mix(GoreZ[i].Raw); Mix(GoreRun[i].Raw); Mix(GoreStill[i]); Mix(Downed[i]); Mix(DownX[i]); Mix(DownZ[i]); Mix(Wheel[i]); Mix(RiderBlows[i]); Mix(BraceX[i].Raw); Mix(BraceZ[i].Raw); Mix(Braced[i]);
            Mix(DrumLeft[i]); Mix(DrumWait[i]); Mix(ChargeMark[i]); Mix(ChargeLeft[i]); Mix(ChargeBlow[i]);
            Mix(SmokeWait[i]); Mix(CaltropWait[i]); Mix(StepWait[i]); Mix(SabotageWait[i]); Mix(CutWait[i]);
            Mix(Illusion[i]); Mix(GlamourWait[i]); Mix(DarkWait[i]); Mix(CurseWait[i]); Mix(SleepWait[i]); Mix(Asleep[i]); Mix(WardWait[i]); Mix(CaveWait[i]); Mix(Called[i]);
            Mix(Marching[i]); Mix(Winded[i]); Mix(MarchWait[i]);
            Mix(Penned[i]); Mix(PenFor[i]); Mix(RunStage[i]); Mix(RunDef[i]); Mix(Tired[i]); Mix(Webbed[i]); Mix(WebPace[i]); Mix(Hobbled[i]); Mix(HobblePace[i]); Mix(Bewitched[i]); Mix(BewitchCut[i]); Mix(HexUntil[i]); Mix(HexBy[i]); Mix(HexCut[i]); Mix(HexPace[i]); Mix(Corroded[i]); Mix(CorrodeMore[i]); Mix(Staggered[i]); Mix(StaggerFree[i]); Mix(Frozen[i]); Mix(Avenging[i]); Mix(AvengeMore[i]); Mix(Lusting[i]); Mix(LustPace[i]); Mix(Entangled[i]); Mix(EntangleFree[i]); Mix(Glowing[i]); Mix(GlowBy[i]); Mix(Dashing[i]); Mix(TailWait[i]); Mix(Dived[i]); Mix(Poisoned[i]); Mix(PoisonRate[i]); Mix(NumbPace[i]); Mix(SpitWait[i]);
            Mix(Plagued[i]); Mix(PlagueFree[i]);
            Mix(Molting[i]); Mix(Soft[i]);
            Mix(Clutch[i]); Mix(ClutchLeft[i]); Mix(ClutchHp[i]); Mix(Clutched[i]); Mix(Plunge[i]); Mix(PlungeFrom[i]); Mix(PlungeBy[i]); Mix(PlungeHurt[i]);
            Mix(Low[i]); Mix(Stone[i]); Mix(Crack[i]); Mix(Posing[i]); Mix(Snap[i]);
            Mix(Stoning[i]); Mix(StonedAt[i]); Mix(Petrified[i]); Mix(PetrifiedBy[i]); Mix(FreeWork[i]); Mix(GazeAt[i]); Mix(GazeLeft[i]); Mix(GazeWait[i]); Mix(GlareX[i]); Mix(GlareZ[i]);
            Mix(RunAX[i].Raw); Mix(RunAZ[i].Raw); Mix(RunBX[i].Raw); Mix(RunBZ[i].Raw); Mix(RunLeft[i].Raw);
        }
        return h;
    }

    private void CopySlot(int from, int to)
    {
        Id[to] = Id[from]; Owner[to] = Owner[from]; Def[to] = Def[from];
        X[to] = X[from]; Z[to] = Z[from]; Y[to] = Y[from];
        PrevX[to] = PrevX[from]; PrevZ[to] = PrevZ[from]; PrevY[to] = PrevY[from];
        Hp[to] = Hp[from]; Order[to] = Order[from]; OrderX[to] = OrderX[from]; OrderZ[to] = OrderZ[from];
        Group[to] = Group[from]; ArriveRadius[to] = ArriveRadius[from]; Blocked[to] = Blocked[from];
        Field[to] = Field[from];
        Formation[to] = Formation[from]; SlotX[to] = SlotX[from]; SlotZ[to] = SlotZ[from];
        FaceX[to] = FaceX[from]; FaceZ[to] = FaceZ[from]; LookX[to] = LookX[from]; LookZ[to] = LookZ[from]; SpeedCap[to] = SpeedCap[from]; Loose[to] = Loose[from]; SlideX[to] = SlideX[from]; SlideZ[to] = SlideZ[from];
        Job[to] = Job[from]; Phase[to] = Phase[from]; JobTarget[to] = JobTarget[from];
        JobX[to] = JobX[from]; JobY[to] = JobY[from]; JobZ[to] = JobZ[from]; JobBlock[to] = JobBlock[from];
        JobTimer[to] = JobTimer[from]; JobStore[to] = JobStore[from]; JobRetry[to] = JobRetry[from]; JobMisses[to] = JobMisses[from];
        Carry[to] = Carry[from]; CarryAmount[to] = CarryAmount[from];
        Combat[to] = Combat[from]; Target[to] = Target[from]; TargetBuilding[to] = TargetBuilding[from];
        DestX[to] = DestX[from]; DestZ[to] = DestZ[from]; DestY[to] = DestY[from];
        PatrolX[to] = PatrolX[from]; PatrolZ[to] = PatrolZ[from]; PatrolY[to] = PatrolY[from]; PatrolState[to] = PatrolState[from]; AreaX[to] = AreaX[from]; AreaZ[to] = AreaZ[from];
        GuardUnit[to] = GuardUnit[from]; GuardBuilding[to] = GuardBuilding[from];
        Cooldown[to] = Cooldown[from]; Morale[to] = Morale[from]; Rout[to] = Rout[from];
        ChaseRetry[to] = ChaseRetry[from]; Spurned[to] = Spurned[from]; Spurned2[to] = Spurned2[from]; CombatWait[to] = CombatWait[from]; HitBy[to] = HitBy[from]; BreachFor[to] = BreachFor[from];
        LosBlocked[to] = LosBlocked[from]; Stance[to] = Stance[from]; LastFight[to] = LastFight[from]; Mending[to] = Mending[from]; PatchingUp[to] = PatchingUp[from]; SteppedBack[to] = SteppedBack[from];
        Auto[to] = Auto[from]; Held[to] = Held[from]; AutoCast[to] = AutoCast[from]; Priorities[to] = Priorities[from];
        Xp[to] = Xp[from]; Valor[to] = Valor[from]; Renown[to] = Renown[from]; Boldness[to] = Boldness[from]; Rejoin[to] = Rejoin[from]; Learned[to] = Learned[from]; WindReady[to] = WindReady[from]; Subdued[to] = Subdued[from]; Town[to] = Town[from]; Company[to] = Company[from]; Relic[to] = Relic[from]; Aboard[to] = Aboard[from];
        Relic2[to] = Relic2[from]; Relic3[to] = Relic3[from]; HornLeft[to] = HornLeft[from];
        QuakeReady[to] = QuakeReady[from]; WardReady[to] = WardReady[from]; HornReady[to] = HornReady[from];
        Array.Copy(Wounds, from * Body.Parts, Wounds, to * Body.Parts, Body.Parts);
        Array.Copy(ExtraArmour, from * Body.Parts, ExtraArmour, to * Body.Parts, Body.Parts);
        Bleeding[to] = Bleeding[from]; Grievous[to] = Grievous[from]; Cutter[to] = Cutter[from];
        Burrowed[to] = Burrowed[from]; Delving[to] = Delving[from]; Engulfed[to] = Engulfed[from]; Guise[to] = Guise[from]; BurstLeft[to] = BurstLeft[from]; Grudged[to] = Grudged[from];
        ShieldWall[to] = ShieldWall[from]; WallX[to] = WallX[from]; WallZ[to] = WallZ[from]; RootX[to] = RootX[from]; RootZ[to] = RootZ[from]; Stunned[to] = Stunned[from]; Kite[to] = Kite[from];
        GoreX[to] = GoreX[from]; GoreZ[to] = GoreZ[from]; GoreRun[to] = GoreRun[from]; GoreStill[to] = GoreStill[from]; Downed[to] = Downed[from]; DownX[to] = DownX[from]; DownZ[to] = DownZ[from]; Wheel[to] = Wheel[from]; RiderBlows[to] = RiderBlows[from]; BraceX[to] = BraceX[from]; BraceZ[to] = BraceZ[from]; Braced[to] = Braced[from];
        DrumLeft[to] = DrumLeft[from]; DrumWait[to] = DrumWait[from];
        SmokeWait[to] = SmokeWait[from]; CaltropWait[to] = CaltropWait[from]; StepWait[to] = StepWait[from]; SabotageWait[to] = SabotageWait[from]; CutWait[to] = CutWait[from];
        Illusion[to] = Illusion[from]; GlamourWait[to] = GlamourWait[from]; DarkWait[to] = DarkWait[from]; CurseWait[to] = CurseWait[from]; SleepWait[to] = SleepWait[from]; Asleep[to] = Asleep[from]; WardWait[to] = WardWait[from]; CaveWait[to] = CaveWait[from]; Called[to] = Called[from];
        Marching[to] = Marching[from]; Winded[to] = Winded[from]; MarchWait[to] = MarchWait[from];
        ChargeMark[to] = ChargeMark[from]; ChargeLeft[to] = ChargeLeft[from]; ChargeBlow[to] = ChargeBlow[from];
        Penned[to] = Penned[from]; PenFor[to] = PenFor[from]; RunStage[to] = RunStage[from]; RunDef[to] = RunDef[from]; Tired[to] = Tired[from]; Webbed[to] = Webbed[from]; WebPace[to] = WebPace[from]; Hobbled[to] = Hobbled[from]; HobblePace[to] = HobblePace[from]; Bewitched[to] = Bewitched[from]; BewitchCut[to] = BewitchCut[from]; HexUntil[to] = HexUntil[from]; HexBy[to] = HexBy[from]; HexCut[to] = HexCut[from]; HexPace[to] = HexPace[from]; Corroded[to] = Corroded[from]; CorrodeMore[to] = CorrodeMore[from]; Staggered[to] = Staggered[from]; StaggerFree[to] = StaggerFree[from]; Reeling[to] = Reeling[from]; ReelFree[to] = ReelFree[from]; ReelBy[to] = ReelBy[from]; ReelOwner[to] = ReelOwner[from]; Covering[to] = Covering[from]; CoverFrom[to] = CoverFrom[from]; CoverLeft[to] = CoverLeft[from]; CoverWait[to] = CoverWait[from]; Frozen[to] = Frozen[from]; Avenging[to] = Avenging[from]; AvengeMore[to] = AvengeMore[from]; Lusting[to] = Lusting[from]; LustPace[to] = LustPace[from]; Entangled[to] = Entangled[from]; EntangleFree[to] = EntangleFree[from]; Glowing[to] = Glowing[from]; GlowBy[to] = GlowBy[from]; Dashing[to] = Dashing[from]; TailWait[to] = TailWait[from]; Dived[to] = Dived[from]; Poisoned[to] = Poisoned[from]; PoisonRate[to] = PoisonRate[from]; NumbPace[to] = NumbPace[from]; SpitWait[to] = SpitWait[from];
        Plagued[to] = Plagued[from]; PlagueFree[to] = PlagueFree[from];
        Molting[to] = Molting[from]; Soft[to] = Soft[from];
        Low[to] = Low[from];
        Clutch[to] = Clutch[from]; ClutchLeft[to] = ClutchLeft[from]; ClutchHp[to] = ClutchHp[from]; Clutched[to] = Clutched[from];
        Plunge[to] = Plunge[from]; PlungeFrom[to] = PlungeFrom[from]; PlungeBy[to] = PlungeBy[from]; PlungeHurt[to] = PlungeHurt[from];
        Stone[to] = Stone[from]; Crack[to] = Crack[from];
        Posing[to] = Posing[from]; Snap[to] = Snap[from];
        Stoning[to] = Stoning[from]; StonedAt[to] = StonedAt[from]; Petrified[to] = Petrified[from]; PetrifiedBy[to] = PetrifiedBy[from]; FreeWork[to] = FreeWork[from];
        GazeAt[to] = GazeAt[from]; GazeLeft[to] = GazeLeft[from]; GazeWait[to] = GazeWait[from]; GlareX[to] = GlareX[from]; GlareZ[to] = GlareZ[from];
        RunAX[to] = RunAX[from]; RunAZ[to] = RunAZ[from]; RunBX[to] = RunBX[from]; RunBZ[to] = RunBZ[from]; RunLeft[to] = RunLeft[from];
        Array.Copy(BleedLeft, from * Body.Parts, BleedLeft, to * Body.Parts, Body.Parts);
    }

    private void Grow(int capacity)
    {
        Array.Resize(ref Id, capacity); Array.Resize(ref Owner, capacity); Array.Resize(ref Def, capacity);
        Array.Resize(ref X, capacity); Array.Resize(ref Z, capacity); Array.Resize(ref Y, capacity);
        Array.Resize(ref PrevX, capacity); Array.Resize(ref PrevZ, capacity); Array.Resize(ref PrevY, capacity);
        Array.Resize(ref Hp, capacity); Array.Resize(ref Order, capacity);
        Array.Resize(ref OrderX, capacity); Array.Resize(ref OrderZ, capacity);
        Array.Resize(ref Group, capacity); Array.Resize(ref ArriveRadius, capacity); Array.Resize(ref Blocked, capacity);
        Array.Resize(ref Field, capacity);
        Array.Resize(ref Formation, capacity); Array.Resize(ref SlotX, capacity); Array.Resize(ref SlotZ, capacity);
        Array.Resize(ref FaceX, capacity); Array.Resize(ref FaceZ, capacity); Array.Resize(ref LookX, capacity); Array.Resize(ref LookZ, capacity); Array.Resize(ref SpeedCap, capacity); Array.Resize(ref SlideX, capacity); Array.Resize(ref SlideZ, capacity);
        Array.Resize(ref Loose, capacity);
        Array.Resize(ref Job, capacity); Array.Resize(ref Phase, capacity); Array.Resize(ref JobTarget, capacity);
        Array.Resize(ref JobX, capacity); Array.Resize(ref JobY, capacity); Array.Resize(ref JobZ, capacity);
        Array.Resize(ref JobBlock, capacity); Array.Resize(ref JobTimer, capacity); Array.Resize(ref JobStore, capacity);
        Array.Resize(ref JobRetry, capacity); Array.Resize(ref JobMisses, capacity); Array.Resize(ref Carry, capacity); Array.Resize(ref CarryAmount, capacity);
        Array.Resize(ref Combat, capacity); Array.Resize(ref Target, capacity); Array.Resize(ref TargetBuilding, capacity);
        Array.Resize(ref DestX, capacity); Array.Resize(ref DestZ, capacity); Array.Resize(ref DestY, capacity);
        Array.Resize(ref PatrolX, capacity); Array.Resize(ref PatrolZ, capacity); Array.Resize(ref PatrolY, capacity);
        Array.Resize(ref PatrolState, capacity); Array.Resize(ref AreaX, capacity); Array.Resize(ref AreaZ, capacity); Array.Resize(ref GuardUnit, capacity); Array.Resize(ref GuardBuilding, capacity);
        Array.Resize(ref Cooldown, capacity); Array.Resize(ref Morale, capacity); Array.Resize(ref Rout, capacity);
        Array.Resize(ref ChaseRetry, capacity); Array.Resize(ref Spurned, capacity); Array.Resize(ref Spurned2, capacity); Array.Resize(ref CombatWait, capacity); Array.Resize(ref HitBy, capacity);
        Array.Resize(ref BreachFor, capacity);
        Array.Resize(ref LosBlocked, capacity); Array.Resize(ref PatchingUp, capacity); Array.Resize(ref SteppedBack, capacity); Array.Resize(ref Stance, capacity); Array.Resize(ref Boldness, capacity); Array.Resize(ref Rejoin, capacity);
        Array.Resize(ref LastFight, capacity); Array.Resize(ref Mending, capacity);
        Array.Resize(ref Auto, capacity); Array.Resize(ref Held, capacity); Array.Resize(ref AutoCast, capacity); Array.Resize(ref Priorities, capacity);
        Array.Resize(ref Xp, capacity); Array.Resize(ref Valor, capacity);
        Array.Resize(ref Renown, capacity); Array.Resize(ref Learned, capacity); Array.Resize(ref WindReady, capacity); Array.Resize(ref Subdued, capacity); Array.Resize(ref Town, capacity); Array.Resize(ref Company, capacity);
        Array.Resize(ref Relic, capacity); Array.Resize(ref Relic2, capacity); Array.Resize(ref Relic3, capacity);
        Array.Resize(ref QuakeReady, capacity); Array.Resize(ref WardReady, capacity); Array.Resize(ref HornReady, capacity); Array.Resize(ref HornLeft, capacity);
        Array.Resize(ref Aboard, capacity);
        Array.Resize(ref Wounds, capacity * Body.Parts); Array.Resize(ref ExtraArmour, capacity * Body.Parts);
        Array.Resize(ref Bleeding, capacity); Array.Resize(ref BleedLeft, capacity * Body.Parts);
        Array.Resize(ref Cutter, capacity); Array.Resize(ref Grievous, capacity);
        Array.Resize(ref Burrowed, capacity); Array.Resize(ref Delving, capacity); Array.Resize(ref Engulfed, capacity); Array.Resize(ref Guise, capacity); Array.Resize(ref BurstLeft, capacity); Array.Resize(ref Grudged, capacity);
        Array.Resize(ref ShieldWall, capacity); Array.Resize(ref WallX, capacity); Array.Resize(ref WallZ, capacity); Array.Resize(ref RootX, capacity); Array.Resize(ref RootZ, capacity);
        Array.Resize(ref Stunned, capacity);
        Array.Resize(ref Kite, capacity);
        Array.Resize(ref GoreX, capacity); Array.Resize(ref GoreZ, capacity); Array.Resize(ref GoreRun, capacity); Array.Resize(ref GoreStill, capacity); Array.Resize(ref Downed, capacity); Array.Resize(ref DownX, capacity); Array.Resize(ref DownZ, capacity); Array.Resize(ref Wheel, capacity); Array.Resize(ref RiderBlows, capacity); Array.Resize(ref BraceX, capacity); Array.Resize(ref BraceZ, capacity); Array.Resize(ref Braced, capacity);
        Array.Resize(ref DrumLeft, capacity); Array.Resize(ref DrumWait, capacity);
        Array.Resize(ref SmokeWait, capacity); Array.Resize(ref CaltropWait, capacity); Array.Resize(ref StepWait, capacity); Array.Resize(ref SabotageWait, capacity); Array.Resize(ref CutWait, capacity);
        Array.Resize(ref Illusion, capacity); Array.Resize(ref GlamourWait, capacity); Array.Resize(ref DarkWait, capacity); Array.Resize(ref CurseWait, capacity); Array.Resize(ref SleepWait, capacity); Array.Resize(ref Asleep, capacity); Array.Resize(ref WardWait, capacity); Array.Resize(ref CaveWait, capacity); Array.Resize(ref Called, capacity);
        Array.Resize(ref Marching, capacity); Array.Resize(ref Winded, capacity); Array.Resize(ref MarchWait, capacity);
        Array.Resize(ref ChargeMark, capacity); Array.Resize(ref ChargeLeft, capacity); Array.Resize(ref ChargeBlow, capacity);
        Array.Resize(ref Penned, capacity); Array.Resize(ref PenFor, capacity); Array.Resize(ref RunStage, capacity);
        Array.Resize(ref RunDef, capacity); Array.Resize(ref Tired, capacity); Array.Resize(ref Webbed, capacity); Array.Resize(ref WebPace, capacity); Array.Resize(ref Hobbled, capacity); Array.Resize(ref HobblePace, capacity); Array.Resize(ref Bewitched, capacity); Array.Resize(ref BewitchCut, capacity); Array.Resize(ref HexUntil, capacity); Array.Resize(ref HexBy, capacity); Array.Resize(ref HexCut, capacity); Array.Resize(ref HexPace, capacity); Array.Resize(ref Corroded, capacity); Array.Resize(ref CorrodeMore, capacity); Array.Resize(ref Staggered, capacity); Array.Resize(ref StaggerFree, capacity); Array.Resize(ref Reeling, capacity); Array.Resize(ref ReelFree, capacity); Array.Resize(ref ReelBy, capacity); Array.Resize(ref ReelOwner, capacity); Array.Resize(ref Covering, capacity); Array.Resize(ref CoverFrom, capacity); Array.Resize(ref CoverLeft, capacity); Array.Resize(ref CoverWait, capacity); Array.Resize(ref Frozen, capacity); Array.Resize(ref Avenging, capacity); Array.Resize(ref AvengeMore, capacity); Array.Resize(ref Lusting, capacity); Array.Resize(ref LustPace, capacity); Array.Resize(ref Entangled, capacity); Array.Resize(ref EntangleFree, capacity); Array.Resize(ref Glowing, capacity); Array.Resize(ref GlowBy, capacity); Array.Resize(ref Dashing, capacity); Array.Resize(ref TailWait, capacity); Array.Resize(ref Dived, capacity); Array.Resize(ref Poisoned, capacity); Array.Resize(ref PoisonRate, capacity); Array.Resize(ref NumbPace, capacity); Array.Resize(ref SpitWait, capacity);
        Array.Resize(ref Plagued, capacity); Array.Resize(ref PlagueFree, capacity);
        Array.Resize(ref Molting, capacity); Array.Resize(ref Soft, capacity);
        Array.Resize(ref Low, capacity);
        Array.Resize(ref Clutch, capacity); Array.Resize(ref ClutchLeft, capacity); Array.Resize(ref ClutchHp, capacity); Array.Resize(ref Clutched, capacity);
        Array.Resize(ref Plunge, capacity); Array.Resize(ref PlungeFrom, capacity); Array.Resize(ref PlungeBy, capacity); Array.Resize(ref PlungeHurt, capacity);
        Array.Resize(ref Stone, capacity); Array.Resize(ref Crack, capacity);
        Array.Resize(ref Posing, capacity); Array.Resize(ref Snap, capacity);
        Array.Resize(ref Stoning, capacity); Array.Resize(ref StonedAt, capacity); Array.Resize(ref Petrified, capacity); Array.Resize(ref PetrifiedBy, capacity); Array.Resize(ref FreeWork, capacity);
        Array.Resize(ref GazeAt, capacity); Array.Resize(ref GazeLeft, capacity); Array.Resize(ref GazeWait, capacity); Array.Resize(ref GlareX, capacity); Array.Resize(ref GlareZ, capacity);
        Array.Resize(ref RunAX, capacity); Array.Resize(ref RunAZ, capacity); Array.Resize(ref RunBX, capacity);
        Array.Resize(ref RunBZ, capacity); Array.Resize(ref RunLeft, capacity);
    }
}
