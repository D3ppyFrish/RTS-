using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>Shared combat roles from the design doc. Every faction fills the same roles.</summary>
public enum UnitRole : byte
{
    Worker,
    LineInfantry,
    HeavyInfantry,
    Ranged,
    Cavalry,
    Sapper,
    Caster,
    Siege,
    Monster,
    /// <summary>A caravan: trades with city-states (see <see cref="Economy.CityStateSystem"/>) and does not fight.</summary>
    Trader,
    /// <summary>A cart: hauls goods between storage on supply duty, a big load at a time (see <see cref="UnitDef.Carry"/>), and does not fight.</summary>
    Hauler,
    /// <summary>A boat: sails on water and carries units across it (see <see cref="UnitDef.Seats"/> and <see cref="BoatSystem"/>), and does not fight.</summary>
    Boat,
    /// <summary>
    /// A flyer a player trains (the glider, the skyreaver): it flies over walls and water (see <see cref="UnitDef.Flight"/>),
    /// scouts and raids, and is shot down by archers and towers. Wild flyers (the harpies) stay monsters.
    /// </summary>
    Flyer,
}

/// <summary>Static description of a unit type, loaded from <c>data/units.json</c>.</summary>
public sealed class UnitDef
{
    /// <summary>Position in <see cref="ContentDb.Units"/>; what unit arrays store.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public UnitRole Role { get; init; }
    /// <summary>What the game says about it (for forms: what it gains and gives up).</summary>
    public string Description { get; init; } = "";
    /// <summary>Walking speed in blocks per second.</summary>
    public Fix64 Speed { get; init; } = Fix64.FromInt(4);
    public int MaxHp { get; init; } = 50;
    /// <summary>Visual model name for the renderer.</summary>
    public string Model { get; init; } = "humanoid";
    /// <summary>What training one costs, paid when it is queued.</summary>
    public GoodAmount[] Cost { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>Clan honour training one costs, paid when it is queued (<c>"honour"</c> in the data; see <see cref="Content.FactionDef.Honour"/>); 0 for none.</summary>
    public int Honour { get; init; }
    /// <summary>Mana training one costs, paid from its player's pool when it is queued (<c>"mana"</c> in the data; the Fey's wisps and enchanters); 0 for none.</summary>
    public int Mana { get; init; }
    /// <summary>Ticks of training at a building that trains it.</summary>
    public int TrainTicks { get; init; } = 200;
    /// <summary>The building type that trains it; null if it cannot be trained.</summary>
    public BuildingDef? TrainedAt { get; internal set; }
    /// <summary>Techs the player must have before training it.</summary>
    public IReadOnlyList<TechDef> Requires { get; internal set; } = Array.Empty<TechDef>();
    /// <summary>The only faction that can train it; null for every faction.</summary>
    public FactionDef? Faction { get; internal set; }

    /// <summary>Hit points one hit takes off, before counters and terrain (see <see cref="CombatSystem"/>); 0 if it cannot attack.</summary>
    public int Damage { get; init; }
    /// <summary>Ticks between hits.</summary>
    public int AttackTicks { get; init; } = Simulation.TicksPerSecond;
    /// <summary>How far it hits, in blocks from its middle to the target's (or to a building's side).</summary>
    public Fix64 Range { get; init; } = Fix64.FromRatio(5, 4);
    /// <summary>How far it spots enemies to fight on its own, in blocks.</summary>
    public Fix64 Sight { get; init; } = Fix64.FromInt(8);
    /// <summary>Enemies this close (blocks) to its target are hit too; 0 for a single target.</summary>
    public Fix64 Splash { get; init; }
    /// <summary>
    /// How close (blocks, middle to middle) an enemy unit can be and still be hit (<c>"minRange"</c> in the data):
    /// a catapult cannot drop a stone on what stands right beside it. 0 for no such limit. Buildings are hit at any distance.
    /// </summary>
    public Fix64 MinRange { get; init; }
    /// <summary>
    /// Its shots go up in a high arc (<c>"lobs"</c> in the data): it needs no clear line to its target, so it hits
    /// what stands behind a wall or a hill it can see over (see <see cref="CombatSystem"/>).
    /// </summary>
    public bool Lobs { get; init; }
    /// <summary>
    /// A machine (<c>"machine"</c> in the data), such as a catapult: it never breaks and runs however its morale falls,
    /// and has no blood in it (it does not bleed unless the data says so).
    /// </summary>
    public bool Machine { get; init; }
    /// <summary>
    /// A ram (<c>"ram"</c> in the data), such as the battering ram: it attacks buildings only, never units, even when
    /// ordered to, and its blows land at the foot of a wall, knocking out a column's bottom block as a sapper's do, so
    /// the rest of the column falls (see <see cref="CombatSystem"/>).
    /// </summary>
    public bool Ram { get; init; }
    /// <summary>
    /// What its blows on a gate deal, in percent of a blow on any other building (<c>"gates"</c> in the data; 100 for
    /// no difference): a ram swung at the timbers of a gate breaks it far sooner than solid wall.
    /// </summary>
    public int Gates { get; init; } = 100;
    /// <summary>
    /// How much less, in percent, arrows and other ranged piercing shots hurt it (<c>"cover"</c> in the data; 0 for
    /// none): the battering ram's roof of hides. Blows, blasts and stones land as usual.
    /// </summary>
    public int Cover { get; init; }
    /// <summary>
    /// A siege tower (<c>"siegeTower"</c> in the data; needs <c>"machine"</c> and no attack): pushed up beside a wall, a
    /// tower or a cliff 2 to <see cref="Walk.MaxLadder"/> levels high and left standing, it lowers its bridge onto the top
    /// after <see cref="Economy.EconomySystem.TowerDeployTicks"/>, and units climb through it onto the top as they would up
    /// a ladder, but nobody up there can throw it down: it stays until it moves, dies or the top goes (see
    /// <see cref="Economy.EconomySystem.TowerLadder"/>).
    /// </summary>
    public bool SiegeTower { get; init; }
    /// <summary>
    /// How far (blocks) the crater its shots blow in the ground reaches round where they land (<c>"crater"</c> in the
    /// data; 0 for none): the ground there is thrown out onto the rim (see <see cref="CombatSystem.Crater"/>).
    /// </summary>
    public int Crater { get; init; }
    /// <summary>
    /// Its shots set trees alight where they land (<c>"ignites"</c> in the data: the siege engineer's fire pots; see
    /// <see cref="World.FireSystem.IgniteAround"/>).
    /// </summary>
    public bool Ignites { get; init; }
    /// <summary>
    /// Its hits are charged with lightning (<c>"lightning"</c> in the data: the mages' blasts): one that lands on a unit
    /// standing in water runs through the water to the enemies wading near it (see <see cref="CombatSystem.Conduct"/>).
    /// </summary>
    public bool Lightning { get; init; }
    /// <summary>
    /// Extra damage it takes from attacks by each role, in percent (indexed by <see cref="UnitRole"/>), or
    /// null if it has no weakness beyond the role table's.
    /// </summary>
    public int[]? WeakTo { get; init; }

    /// <summary>How its attack hurts (see <see cref="Body"/>): what armour stops and whether the wound bleeds.</summary>
    public AttackKind Attack { get; init; } = AttackKind.Slash;
    /// <summary>The shape of its body: the parts a hit can land on.</summary>
    public BodyPlan Body { get; init; } = BodyPlan.Humanoid;
    /// <summary>Armour on each part (indexed by <see cref="BodyPart"/>): points taken off each hit there, before the attack's kind.</summary>
    public int[] Armour { get; init; } = new int[Units.Body.Parts];
    /// <summary>
    /// Percent chance that its shield stops a whole hit from in front of it (see <see cref="CombatSystem"/>);
    /// 0 for no shield.
    /// </summary>
    public int Shield { get; init; }
    /// <summary>Whether its slash and pierce wounds bleed (see <see cref="CombatSystem"/>); off for bodies with no blood in them.</summary>
    public bool Bleeds { get; init; } = true;
    /// <summary>
    /// One of the undead (the barrow wights, see <see cref="MonsterSystem"/>, "Barrows"): a faction that tames monsters
    /// cannot tame it, so its blow kills it as anyone's does. <c>undead</c> in the data.
    /// </summary>
    public bool Undead { get; init; }
    /// <summary>
    /// A shade with no body to cut (the restless shades of the haunted ruins, see <c>World/RuinSystem.Haunts.cs</c>): the blows
    /// and shots of anything but a caster deal it only this many percent of their damage, unless it stands in a lit wardfire's
    /// glow or other light (see <see cref="World.RuinSystem.Bared"/>). 0 (the default) for a unit with a body.
    /// <c>incorporeal</c> in the data.
    /// </summary>
    public int Incorporeal { get; init; }
    /// <summary>A wild monster that picks up a fresh blood trail follows it to the bleeding unit (see <see cref="MonsterSystem"/>).</summary>
    public bool TracksBlood { get; init; }
    /// <summary>
    /// A tamed beast its owner can keep in a beast pen and loose from it as a stampede (<c>"pen": true</c>; a monster;
    /// see <c>CombatSystem.Stampede.cs</c>).
    /// </summary>
    public bool Pennable { get; init; }
    /// <summary>It can raise earth walls (see <see cref="SpellSystem"/>).</summary>
    public bool EarthWall { get; init; }
    /// <summary>
    /// Its attack is a blast (a siege engine's shot, a boulder, strong magic; <c>"blast"</c> in the data): it deals
    /// full damage to a thick wall, gate or tower (see <see cref="BuildingDef.Thick"/>), and a block it knocks out
    /// of one brings down what stands above and beside it, toppling away from the blast onto whoever is behind.
    /// </summary>
    public bool Blast { get; init; }
    /// <summary>It can freeze ice bridges over water (see <see cref="SpellSystem"/>).</summary>
    public bool IceBridge { get; init; }
    /// <summary>It can open chasms in the ground (see <see cref="SpellSystem"/>).</summary>
    public bool Chasm { get; init; }
    /// <summary>It can grow forests (see <see cref="SpellSystem"/>).</summary>
    public bool GrowForest { get; init; }
    /// <summary>It can flood the ground (<c>"flood"</c> in the data; see <see cref="SpellSystem"/>, the Reptilians' marsh shaman).</summary>
    public bool Flood { get; init; }

    /// <summary>
    /// It is at home in the water (<c>"amphibious"</c> in the data; the Reptilians): it wades as fast as it walks and mud
    /// does not slow it, its <see cref="Regen"/> is doubled with its feet in water, and while it lies in the water with
    /// nothing to fight it is hidden like a bog horror, seen by its enemies only from close by (see
    /// <c>CombatSystem.Lurking</c>, <see cref="Rts.Sim.VisionSystem.SpotSubmerged"/>).
    /// </summary>
    public bool Amphibious { get; init; }

    /// <summary>
    /// It is cold-blooded (<c>"coldBlooded"</c> in the data; the Reptilians): in the cold, at night or up in the hills
    /// (see <c>Conditions.Cold</c>), it walks a quarter slower, strikes a quarter softer and does not regenerate
    /// (see <c>CombatSystem.Chilled</c>).
    /// </summary>
    public bool ColdBlooded { get; init; }

    /// <summary>
    /// It hides while it stands still (<c>"camouflage"</c> in the data; Clan Kage's shinobi and kunoichi): a player's unit
    /// with no order to go anywhere, nothing to fight and not running is hidden, as an amphibious unit lying in the water
    /// is, seen by its enemies only from close by (see <c>CombatSystem.Lurking</c>, <c>CombatSystem.Hiding</c>).
    /// </summary>
    public bool Camouflage { get; init; }

    /// <summary>
    /// It is at home in the dark (<c>"shadowborn"</c> in the data; Clan Kage): out in the daylight it strikes softer, and
    /// in the shadowed wilds harder, at any hour (see <c>CombatSystem.ShadowPercent</c>).
    /// </summary>
    public bool Shadowborn { get; init; }

    /// <summary>
    /// How much more (percent) its blows deal workers, casters and heroes (<c>"assassin"</c> in the data; Clan Kage's
    /// kunoichi); 0 for none.
    /// </summary>
    public int Assassin { get; init; }

    /// <summary>Hit points it gives back to the most hurt ally near it (<see cref="HealRange"/>) every <see cref="HealTicks"/>; 0 if it does not heal.</summary>
    public int Heal { get; init; }
    public int HealTicks { get; init; } = 2 * Simulation.TicksPerSecond;
    public Fix64 HealRange { get; init; } = Fix64.FromInt(5);

    /// <summary>
    /// Percent of its hit points it heals each second even in a fight (ogres shrug off wounds); 0 for none.
    /// Out of the fight it heals at this rate or the usual one, whichever is faster (see <c>CombatSystem.StepRecovery</c>).
    /// </summary>
    public int Regen { get; init; }

    /// <summary>
    /// Its <see cref="Regen"/> works only out of the daylight (the trolls): by night, at dawn and dusk, or under a roof
    /// of rock or anything else, but not under the open sky by day (see <c>Conditions.InDaylight</c>).
    /// </summary>
    public bool NightRegen { get; init; }

    /// <summary>
    /// Ticks its <see cref="Regen"/> stops for once fire touches it (<c>"seared"</c> in the data, in seconds: the trolls);
    /// 0 for a unit fire does not stop healing (see <c>CombatSystem.Searing.cs</c>).
    /// </summary>
    public int SearTicks { get; init; }

    /// <summary>
    /// Percent of its hit points it heals each second while it stands rooted, not having moved since the last tick,
    /// even in a fight (<c>"rooted"</c> in the data; the Elves' treants); 0 for none. It heals at the fastest of this,
    /// its <see cref="Regen"/> and, out of the fight, the usual rate (see <c>CombatSystem.Rooted</c>).
    /// </summary>
    public int Rooted { get; init; }

    /// <summary>
    /// When it dies a full-grown tree springs up where it fell, if the ground there has room for one
    /// (<c>"fallsAsTree"</c> in the data; the Elves' treants; see <c>CombatSystem.Treants.cs</c>).
    /// </summary>
    public bool FallsAsTree { get; init; }

    /// <summary>
    /// A hero (the Settlers' last forms): one of a kind, so a player has at most one living unit of this type
    /// and none evolves into it while one lives, and it never breaks and runs (see <see cref="EvolutionSystem"/>,
    /// <c>CombatSystem</c>).
    /// </summary>
    public bool Hero { get; init; }
    /// <summary>
    /// How near (blocks) its own side's units have to be for it to steady them; 0 if it steadies nobody.
    /// Steadied units lose <see cref="Steady"/> percent less morale to deaths near them and get
    /// <see cref="Inspire"/> morale back a second instead of one, and ranged ones deal <see cref="Volley"/>
    /// percent more damage, cavalry ones move <see cref="Spur"/> percent faster, sappers work
    /// <see cref="Undermine"/> percent faster, casters are ready to cast again <see cref="Quicken"/> percent
    /// sooner and workers work <see cref="Hasten"/> percent faster (see <c>CombatSystem</c>).
    /// </summary>
    public Fix64 Rally { get; init; }
    /// <summary>Percent less morale the units it steadies lose to deaths (see <see cref="Rally"/>).</summary>
    public int Steady { get; init; }
    /// <summary>Morale the units it steadies get back each second (see <see cref="Rally"/>); the usual is 1.</summary>
    public int Inspire { get; init; } = 1;
    /// <summary>
    /// Percent more damage its own side's ranged units (<see cref="UnitRole.Ranged"/>, itself included) deal
    /// while within its <see cref="Rally"/> range: the Bowmaster calls the volleys (see <c>CombatSystem</c>).
    /// </summary>
    public int Volley { get; init; }
    /// <summary>
    /// Percent faster its own side's cavalry (<see cref="UnitRole.Cavalry"/>, itself included) moves while
    /// within its <see cref="Rally"/> range: the Horselord leads the charge (see <c>CombatSystem.SpurOf</c>).
    /// </summary>
    public int Spur { get; init; }
    /// <summary>
    /// Percent faster its own side's sappers (<see cref="UnitRole.Sapper"/>, itself included) work while within
    /// its <see cref="Rally"/> range: their blows on buildings land that much harder and they dig tunnels and
    /// dig areas that much faster. The Breachmaster works the breach (see <c>CombatSystem.UndermineOf</c>).
    /// </summary>
    public int Undermine { get; init; }
    /// <summary>
    /// Percent sooner its own side's casters (<see cref="UnitRole.Caster"/>, itself included) are ready to cast
    /// again after a spell cast while within its <see cref="Rally"/> range: the wait after a spell is divided by
    /// 1 + Quicken / 100, so 100 halves it. The Archmage quickens the spells (see <c>CombatSystem.QuickenOf</c>).
    /// </summary>
    public int Quicken { get; init; }
    /// <summary>
    /// Percent faster its own side's workers (<see cref="UnitRole.Worker"/>, itself included) work while within
    /// its <see cref="Rally"/> range: gathering, building, farming, quarrying, digging and cleaning take
    /// 1 + Hasten / 100 times less long, on top of their own <see cref="WorkPercent"/>. The Master Builder drives
    /// the work (see <c>CombatSystem.HasteOf</c>).
    /// </summary>
    public int Hasten { get; init; }
    /// <summary>
    /// Percent faster its own side's amphibious units (itself included) regenerate while within its
    /// <see cref="Rally"/> range, as if they stood in the water (which doubles it, so 100 matches the water; the
    /// better of the two counts, not both). The cold still stops it. The Reptilians' Swamp king carries its mire with
    /// it (see <c>CombatSystem.MireOf</c>).
    /// </summary>
    public int Mire { get; init; }
    /// <summary>
    /// The wood answers it (<c>"greening"</c>, the Elves' Wildwood queen; see <c>CombatSystem.Greening.cs</c>): while it
    /// stands still, trees spring up round it. Null for every other unit.
    /// </summary>
    public GreeningDef? Greening { get; init; }

    /// <summary>
    /// A war drummer (<c>"drums"</c> in the data; the Orcs'): its own side's broken units within its
    /// <see cref="Rally"/> range (its earshot) run to it instead of home and rally there, and it can beat a charge
    /// (see <see cref="ChargeCommand"/>, <see cref="DrumDef"/>, <c>CombatSystem.Drums.cs</c>). Null for every other unit.
    /// </summary>
    public DrumDef? Drums { get; init; }
    /// <summary>
    /// The giant spider's web (see <c>CombatSystem.Webs.cs</c>): spat at the unit it fights from up to the web's
    /// <see cref="WebDef.Range"/>, wrapping it in silk and slowing it for a while (with no range, each of its blows that
    /// lands does). Null for a unit that does not web.
    /// </summary>
    public WebDef? Web { get; init; }
    /// <summary>
    /// The Reptilians' raptor's bite (<c>"hobble"</c>, see <c>CombatSystem.Webs.cs</c>): each of its blows that lands
    /// hobbles the unit struck, which walks at the bite's <see cref="WebDef.Pace"/> for its time, so nobody it catches
    /// outruns it. Not a web: silk knives do not cut it, and webbed units are hobbled too. Null for every other unit.
    /// </summary>
    public WebDef? Hobble { get; init; }
    /// <summary>
    /// The Fey's wild huntsman's elf-struck blow (<c>"bewitch"</c>, see <c>CombatSystem.Bewitch.cs</c>): each of its
    /// blows that lands bewitches the unit struck, whose own blows deal <see cref="BewitchDef.Percent"/> less for its
    /// time. Null for every other unit.
    /// </summary>
    public BewitchDef? Bewitch { get; init; }
    /// <summary>
    /// The Orcs' tusker's charge (<c>"gore"</c>, see <c>CombatSystem.Gore.cs</c>): once it has run its
    /// <see cref="GoreDef.Run"/> columns without striking or resting, its next blow at a unit gores it, dealing
    /// <see cref="GoreDef.Blow"/> percent more and knocking it down. Null for every other unit.
    /// </summary>
    public GoreDef? Gore { get; init; }
    /// <summary>
    /// A wild beast of the wood the Elves can win over with food once they have Friends of the wood (<c>"befriend"</c>, see
    /// <c>MonsterSystem.Befriend.cs</c>): the food it takes and how long a druid coaxes it. Null for a monster that
    /// cannot be befriended (beasts not of the wood, people, the undead, bosses) and every other unit.
    /// </summary>
    public BefriendDef? Befriend { get; init; }
    /// <summary>
    /// Flight (<c>"flies"</c>, the harpies; see <c>UnitMovement.Flight.cs</c>): it flies straight wherever it goes, over
    /// walls, water and cliffs, <see cref="FlightDef.Height"/> blocks over the ground, out of reach of blows struck
    /// hand to hand, and comes down to strike, staying low <see cref="FlightDef.LowTicks"/> after. Null for every other unit.
    /// </summary>
    public FlightDef? Flight { get; init; }
    /// <summary>True if the unit flies (see <see cref="Flight"/>).</summary>
    public bool Flies => Flight != null;
    /// <summary>
    /// Living stone (<c>"stone"</c>, the gargoyles; see <c>MonsterSystem.Gargoyles.cs</c>): by day it is a statue on its
    /// perch, hard to hurt but for a hammer, and it wakes by night or when someone comes too close. Null for every other unit.
    /// </summary>
    public StoneDef? Stone { get; init; }
    /// <summary>
    /// A stare that turns to stone (<c>"gaze"</c>, the basilisk; see <c>CombatSystem.Gaze.cs</c>): every so often it fixes
    /// its eyes on a foe in front of it, and stone creeps over whoever it looks at until they are statues. Null for every
    /// other unit.
    /// </summary>
    public GazeDef? Gaze { get; init; }
    /// <summary>
    /// A mimic (<c>"mimic"</c>; see <c>MonsterSystem.Mimics.cs</c>): it lies out in the wilds posing as a treasure chest, and
    /// bites whoever comes to open it. Null for every other unit.
    /// </summary>
    public MimicDef? Mimic { get; init; }
    /// <summary>
    /// An ooze's ways (<c>"ooze"</c>, see <c>CombatSystem.Oozes.cs</c>): it splits into smaller oozes when a blade, a shot
    /// or a blow kills it (fire and magic burn it away whole), swallows those it strikes, eats through walls and buildings,
    /// and burns. Null for every other unit.
    /// </summary>
    public OozeDef? Ooze { get; internal set; }
    /// <summary>
    /// A boss's fight (<c>"boss"</c> on a monster, see <c>CombatSystem.Bosses.cs</c>): its telegraphed moves, how long it
    /// stands cracked open after one, and how it changes once wounded. Null for every other unit.
    /// </summary>
    public BossDef? Boss { get; init; }
    /// <summary>
    /// A colossus (<c>"colossus"</c>; see <c>CombatSystem.Colossi.cs</c> and "Colossi" in docs/rules.md): each faction's one
    /// towering late unit. One of a kind as a hero is, it fights with a boss's telegraphed moves (<see cref="Boss"/>), never
    /// runs, sleeps or is thrown about, everyone is told when it comes, and when it dies it topples, crushing whoever is under
    /// it. Null for every other unit.
    /// </summary>
    public ColossusDef? Colossus { get; init; }
    /// <summary>True if a player has at most one living unit of this type at once: a hero or a colossus.</summary>
    public bool OneOfAKind => Hero || Colossus != null;
    /// <summary>
    /// The monster is a dragon (<c>"dragon"</c>; see <c>MonsterSystem.Dragon.cs</c>): its den is a hoard that can be robbed,
    /// it wakes with warning and scorches the forests it flies over. Null for any other unit.
    /// </summary>
    public DragonDef? Dragon { get; init; }
    /// <summary>
    /// A powder keg it carries (<c>"keg"</c>, the goblins' gadget; see <c>CombatSystem.Kegs.cs</c>): its first blow at a
    /// building lights it, and it blows up there and dies with it. Null for every other unit.
    /// </summary>
    public KegDef? Keg { get; init; }
    /// <summary>It goes only at buildings, and only when sent at one (a battering ram, a keg bomber).</summary>
    public bool BuildingsOnly => Ram || Keg != null;
    /// <summary>
    /// The giant spider's bite (see <c>CombatSystem.Webs.cs</c>): each of its blows that lands poisons the unit struck,
    /// which loses hit points every second for a while. Null for a unit whose blows do not poison.
    /// </summary>
    public PoisonDef? Poison { get; init; }
    /// <summary>
    /// The giant hornet's sting (see <c>CombatSystem.Fear.cs</c>): morale each of its blows that lands takes from the unit
    /// struck, so a swarm breaks a squad before it kills it. 0 for a unit whose blows frighten no one.
    /// </summary>
    public int Fear { get; init; }

    /// <summary>How fast it gathers, builds, farms and digs tunnels, in percent of the usual.</summary>
    public int WorkPercent { get; init; } = 100;

    /// <summary>
    /// For a form (see <see cref="EvolutionSystem"/>): the unit type it evolves from. Null for a unit that is
    /// trained (or spawned) as it is.
    /// </summary>
    public UnitDef? EvolvesFrom { get; internal set; }
    /// <summary>
    /// A form taken only at a cleared monster den, by a faction whose den use names it (see
    /// <see cref="Content.DenUse"/>), never through experience.
    /// </summary>
    public bool FromDen { get; init; }
    /// <summary>The forms it can evolve into through experience, in data order (not those taken at a den, <see cref="FromDen"/>).</summary>
    public IReadOnlyList<UnitDef> Forms { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>How many evolutions it is from a trained unit: 0 for those, 1 for their forms, and so on.</summary>
    public int Tier { get; internal set; }

    /// <summary>For a monster: the lairs its kind keeps in the wild (see <see cref="MonsterSystem"/>); null for other units.</summary>
    public LairDef? Lair { get; init; }

    /// <summary>
    /// For a corrupted beast of the dark power (see <see cref="World.AwakeningSystem"/>): the stage of its waking from
    /// which broods of this kind rise out of the Heartscar (1 to <see cref="World.AwakeningSystem.Stages"/>); 0 for
    /// other units.
    /// </summary>
    public int Awakening { get; init; }
    /// <summary>How many of this kind rise in each brood sent at a player, once its <see cref="Awakening"/> stage has come.</summary>
    public int Brood { get; init; }
    /// <summary>Goods a player's storage nearest the spot gets when one of their units kills or beats this monster; none for most.</summary>
    public GoodAmount[] Bounty { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>
    /// Wild game (see <see cref="MonsterSystem.Herds"/>): what a hunter brings home from one it shoots (one good, see
    /// <see cref="Economy.EconomySystem"/>'s hunting); none for every other unit. Game never fights, nobody goes after
    /// it on their own, and a faction that tames monsters kills it rather than beating it.
    /// </summary>
    public GoodAmount[] Game { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>Wild game: hunters shoot it for <see cref="Game"/>.</summary>
    public bool IsGame => Game.Length > 0;
    /// <summary>
    /// For a monster a taming faction beats (see <see cref="MonsterSystem"/>): who can ride it and what they
    /// become; null if nobody rides it (it can still be recruited).
    /// </summary>
    public RideDef? Ride { get; internal set; }

    /// <summary>For a mercenary: the city-state whose ally hires it (see <see cref="Economy.CityStateSystem"/>); null for other units.</summary>
    public CityStateDef? HiredFrom { get; internal set; }

    public bool CanAttack => Damage > 0;

    /// <summary>Whether matches start with some (<c>"start"</c> in the data, default true; see <see cref="Content.ContentDb.StartUnits"/>).</summary>
    public bool InStart { get; init; } = true;

    /// <summary>How many hatch from one training, all for its cost and train time (<c>"batch"</c>, default 1; the Deepfolk's swarms).</summary>
    public int Batch { get; init; } = 1;

    /// <summary>
    /// For <see cref="Units.CombatSystem.BurstSeconds"/> after it comes up out of the ground (see
    /// <see cref="VisionSystem.Covered"/>), its blows deal this many percent more damage (<c>"burst"</c>; 0 for none).
    /// </summary>
    public int Burst { get; init; }

    /// <summary>A caravan, which trades with city-states (role <see cref="UnitRole.Trader"/>).</summary>
    public bool IsTrader => Role == UnitRole.Trader;

    /// <summary>A cart, which hauls goods between storage on supply duty (role <see cref="UnitRole.Hauler"/>).</summary>
    public bool IsHauler => Role == UnitRole.Hauler;

    /// <summary>
    /// How many goods one load of a cart is (<c>"carry"</c> in the data; only for role hauler); 0 for every other
    /// unit, which carries what a worker does (<see cref="Economy.EconomySystem.Capacity"/>).
    /// </summary>
    public int Carry { get; init; }

    /// <summary>
    /// A pack pony (<c>"runs"</c> in the data; only for role hauler): it runs goods to building sites and workshops and
    /// carries what workshops, quarries and mines make back to storage (see <see cref="Economy.EconomySystem.StepBring"/>),
    /// and takes no supply duty between storehouses, which is the cart's work.
    /// </summary>
    public bool Runs { get; init; }
    /// <summary>
    /// It sees in the dark (<c>"darkSight"</c> in the data; the delver): night, weather and mist do not shorten its sight,
    /// and underground (see <see cref="VisionSystem.Covered"/>) it sees twice as far (see <see cref="VisionSystem"/>).
    /// </summary>
    public bool DarkSight { get; init; }
    /// <summary>
    /// Columns round it in which it hears units underground, as a listening post does (<c>"hearing"</c> in the data;
    /// see <see cref="VisionSystem.Hears"/>); 0 for only <see cref="VisionSystem.HearClose"/>, as every unit does.
    /// </summary>
    public int Hearing { get; init; }
    /// <summary>
    /// It knows the deep caves (<c>"caveWise"</c> in the data; the delver): lava's heat does not hurt it (see
    /// <see cref="World.HazardSystem"/>), and in the deep caves (see <see cref="Economy.EconomySystem.DeepGround"/>) wild
    /// monsters do not go after it, though they still answer it if it hits them (see <see cref="MonsterSystem.Spares"/>).
    /// </summary>
    public bool CaveWise { get; init; }

    /// <summary>A cart: a hauler on supply duty between storage (role <see cref="UnitRole.Hauler"/>, not a pack pony).</summary>
    public bool IsCart => IsHauler && !Runs;

    /// <summary>
    /// A schooner: a boat (role <see cref="UnitRole.Boat"/>) with seats and a hold (<see cref="Carry"/>), which ships
    /// goods between its owner's docks (see <see cref="ShipGoodsCommand"/>) and can be armed.
    /// </summary>
    public bool IsSchooner => Role == UnitRole.Boat && Seats > 0 && Carry > 0;

    /// <summary>
    /// For a boat (role <see cref="UnitRole.Boat"/>, <c>"seats"</c> in the data): how many units it carries. It sails
    /// only on open water and never sets foot on land (see <see cref="BoatSystem"/>); 0 for every other unit.
    /// </summary>
    public int Seats { get; init; }

    /// <summary>
    /// A ship of another role (<c>"sails"</c> in the data), such as the siege role's bombard ship: it sails on the water
    /// as a boat does (see <see cref="BoatSystem"/>) but carries nobody (it has no <see cref="Seats"/>).
    /// </summary>
    public bool Sails { get; init; }

    /// <summary>
    /// For a fishing boat (a boat with <c>"catch"</c> in the data and no seats): the food a round of fishing out on open
    /// water brings in, which it sails home to its dock (see <see cref="Economy.EconomySystem"/>, fishing). 0 for every
    /// other unit.
    /// </summary>
    public int Catch { get; init; }

    /// <summary>For a fishing boat: ticks a round of fishing takes, out on the fishing ground.</summary>
    public int FishTicks { get; init; }

    /// <summary>A fishing boat: a boat that fishes rather than carrying units (see <see cref="Catch"/>).</summary>
    public bool IsFisher => Catch > 0;

    /// <summary>A ship, which sails on water (role <see cref="UnitRole.Boat"/>, which carries units, or <see cref="Sails"/>).</summary>
    public bool IsBoat => Role == UnitRole.Boat || Sails;

    /// <summary>
    /// A deep-draft ship (<c>"deep": true</c> in the data; the big siege ships): it sails the sea but never the river or
    /// the coast channels (<see cref="World.Biome.River"/>), so it goes the long way round the land, and only a dock
    /// with sea beside it builds one (see <see cref="BoatSystem.Launch(Economy.Building, UnitDef?, out int, out int, out int)"/>).
    /// </summary>
    public bool Deep { get; init; }

    /// <summary>A form units evolve into rather than one that is trained.</summary>
    public bool IsForm => EvolvesFrom != null;

    /// <summary>The extra damage it takes from an attack by the role, in percent.</summary>
    public int WeaknessTo(UnitRole attacker) => WeakTo?[(int)attacker] ?? 0;

    /// <summary>Its armour on the part, from the data (a unit can have more, see <see cref="UnitStore.ExtraArmour"/>).</summary>
    public int ArmourOn(BodyPart part) => Armour[(int)part];

    /// <summary>It hits from further off than melee reach: it shoots, needs a clear line, and gains from high ground.</summary>
    public bool IsRanged => Range > CombatSystem.MeleeReach;

    /// <summary>Blocks moved per simulation tick.</summary>
    public Fix64 SpeedPerTick => Speed / Simulation.TicksPerSecond;
}

/// <summary>
/// A war drummer's drums (see <see cref="UnitDef.Drums"/>): the charge it beats, and how far off rivals hear it.
/// </summary>
public sealed class DrumDef
{
    /// <summary>Percent faster its own side's units within its earshot walk while it beats the charge.</summary>
    public int Speed { get; init; } = 40;
    /// <summary>Percent more damage the first blow deals that each unit in earshot strikes during the charge.</summary>
    public int Blow { get; init; } = 50;
    /// <summary>Ticks a charge lasts (<c>"time"</c> in the data, seconds).</summary>
    public int ChargeTicks { get; init; } = 6 * Simulation.TicksPerSecond;
    /// <summary>Ticks from beating a charge until it can beat the next (<c>"wait"</c> in the data, seconds).</summary>
    public int WaitTicks { get; init; } = 60 * Simulation.TicksPerSecond;
    /// <summary>
    /// Columns (<c>"heard"</c>): while drumming (beating the charge or rallying broken units), it shows through the fog
    /// of war to every rival with a unit or building this near it (see <see cref="VisionSystem.SeesUnit"/>).
    /// </summary>
    public int Heard { get; init; } = 40;
}

/// <summary>
/// Webbing blows (see <see cref="UnitDef.Web"/>, <see cref="Content.RelicDef.Web"/>): a unit struck walks at
/// <see cref="Pace"/> percent of its pace for <see cref="Ticks"/>.
/// </summary>
public sealed class WebDef
{
    /// <summary>Percent of its pace a webbed unit walks at.</summary>
    public int Pace { get; init; } = 40;
    /// <summary>Ticks a web holds (<c>"time"</c> in the data, seconds).</summary>
    public int Ticks { get; init; } = 3 * Simulation.TicksPerSecond;
    /// <summary>
    /// How far (blocks) a unit spits its web at the unit it is fighting (see <c>CombatSystem.Webs.cs</c>): the giant
    /// spider's. 0 for a web its blows wrap the struck in (a relic of spider silk). <c>"range"</c> in the data.
    /// </summary>
    public Fix64 Range { get; init; }
    /// <summary>Ticks between two webs spat (<c>"every"</c> in the data, seconds).</summary>
    public int EveryTicks { get; init; }
}

/// <summary>
/// Trees springing up round a unit that stands still (see <see cref="UnitDef.Greening"/>): every <see cref="EveryTicks"/>
/// one grows on the nearest tree square with room within <see cref="Radius"/> columns, until <see cref="Most"/> stand that near.
/// </summary>
public sealed class GreeningDef
{
    /// <summary>Ticks between two trees (<c>"every"</c> in the data, seconds).</summary>
    public int EveryTicks { get; init; } = 4 * Simulation.TicksPerSecond;
    /// <summary>Columns from the unit within which a tree may spring up, and within which they are counted.</summary>
    public int Radius { get; init; } = 8;
    /// <summary>Trees standing within <see cref="Radius"/> at which no more spring up.</summary>
    public int Most { get; init; } = 8;
}

/// <summary>A bewitching blow (<c>"bewitch"</c> on a unit): the struck unit's blows deal less for a while.</summary>
public sealed class BewitchDef
{
    /// <summary>Percent less a bewitched unit's blows deal (<c>"percent"</c> in the data).</summary>
    public int Percent { get; init; } = 40;
    /// <summary>Ticks the bewitching lasts (<c>"time"</c> in the data, seconds).</summary>
    public int Ticks { get; init; } = 3 * Simulation.TicksPerSecond;
}

/// <summary>Flight (<c>"flies"</c> on a unit): how high it flies and how long it stays low after a blow.</summary>
public sealed class FlightDef
{
    /// <summary>Blocks over the highest ground under it and ahead that it flies at (<c>"height"</c>).</summary>
    public int Height { get; init; } = 6;
    /// <summary>Ticks it stays down after striking a blow before it climbs again (<c>"low"</c> in the data, tenths of a second).</summary>
    public int LowTicks { get; init; } = 3 * Simulation.TicksPerSecond / 2;
    /// <summary>
    /// True if it snatches what a worker it strikes carries (<c>"snatch"</c>) and flies it home to its lair's hoard,
    /// as a raider does (see <c>MonsterSystem.Raids.cs</c>).
    /// </summary>
    public bool Snatch { get; init; }
    /// <summary>
    /// Shots that bring it down out of the air (<c>"ground"</c>; 0 never): a shot that lands on it counts 1, a flyer's
    /// blow 2 and a siege engine's 4, and the count wanes by a quarter each second (see <c>CombatSystem.Dragon.cs</c>).
    /// </summary>
    public int Ground { get; init; }
    /// <summary>Ticks it is held down on the ground once brought down (<c>"grounded"</c>, in seconds).</summary>
    public int GroundedTicks { get; init; }
    /// <summary>
    /// Snatching soldiers up into the air (<c>"lift"</c>; null for a flyer that does not; see <c>CombatSystem.Talons.cs</c>).
    /// </summary>
    public LiftDef? Lift { get; init; }
}

/// <summary>
/// A flyer's talons (<c>"lift": { "most": 120, "carry": 35, "letGo": 18, "fall": 8, "pace": 70, "rise": 3 }</c> under
/// <c>"flies"</c>; see <c>CombatSystem.Talons.cs</c>): a soldier on foot it dives on with nobody of its side near is snatched up,
/// carried off and dropped from a height.
/// </summary>
public sealed class LiftDef
{
    /// <summary>The most hit points a soldier it can lift has at full health (<c>"most"</c>): heavier ones it only rakes.</summary>
    public int Most { get; init; } = 120;
    /// <summary>Ticks it carries one before it lets go (<c>"carry"</c>, tenths of a second).</summary>
    public int CarryTicks { get; init; } = 35 * Simulation.TicksPerSecond / 10;
    /// <summary>Hit points it loses while carrying one that make it let go (<c>"letGo"</c>): shoot it and it drops its prey.</summary>
    public int LetGo { get; init; } = 18;
    /// <summary>Hit points one dropped loses for each level it falls beyond a safe drop (<c>"fall"</c>); none into water.</summary>
    public int Fall { get; init; } = 8;
    /// <summary>Percent of its pace it flies at, carrying one (<c>"pace"</c>).</summary>
    public int Pace { get; init; } = 70;
    /// <summary>Levels over its flying height it climbs to, carrying one (<c>"rise"</c>).</summary>
    public int Rise { get; init; } = 3;
}

/// <summary>
/// Living stone (<c>"stone": { "blades": 25, "crush": 150, "wake": 3, "crack": 30, "mend": 4, "dive": 60, "down": 10, "prowl": 80 }</c>
/// on a unit; see <c>MonsterSystem.Gargoyles.cs</c>).
/// </summary>
public sealed class StoneDef
{
    /// <summary>Percent of a slashing or piercing blow's damage it takes while it is stone (<c>"blades"</c>): blades and arrows chip it.</summary>
    public int Blades { get; init; } = 25;
    /// <summary>Percent of a crushing blow's damage it takes while it is stone (<c>"crush"</c>): hammers, clubs and siege stones break it.</summary>
    public int Crush { get; init; } = 150;
    /// <summary>Columns within which a foe that comes near stirs it while it is stone (<c>"wake"</c>).</summary>
    public int Wake { get; init; } = 3;
    /// <summary>Ticks it takes to crack awake once stirred (<c>"crack"</c>, tenths of a second); it is still stone meanwhile.</summary>
    public int CrackTicks { get; init; } = 3 * Simulation.TicksPerSecond;
    /// <summary>Hit points a second it mends while it is stone (<c>"mend"</c>).</summary>
    public int Mend { get; init; }
    /// <summary>Percent more its first blow from a dive deals (<c>"dive"</c>, the stoop).</summary>
    public int Dive { get; init; }
    /// <summary>Ticks the stoop knocks its prey down for (<c>"down"</c>, tenths of a second).</summary>
    public int DownTicks { get; init; }
    /// <summary>Columns from its roost it hunts by night (<c>"prowl"</c>); 0 for one that only guards (the wall wardens).</summary>
    public int Prowl { get; init; }
}

/// <summary>
/// A mimic's ways (<c>"mimic": { "bite": 250, "hold": 15, "unwary": 150, "spot": 7, "notice": 6, "guard": 6, "leash": 14,
/// "settle": 20, "mend": 3, "chests": 5, "share": 35, "chest": { "gold": 60, "wood": 40 } }</c> on a unit; see
/// <c>MonsterSystem.Mimics.cs</c>).
/// </summary>
public sealed class MimicDef
{
    /// <summary>Percent of its damage its first bite deals once it springs (<c>"bite"</c>).</summary>
    public int Bite { get; init; } = 250;
    /// <summary>Ticks its first bite holds its prey fast in its jaws, unable to move or strike (<c>"hold"</c>, tenths of a second).</summary>
    public int HoldTicks { get; init; } = 15;
    /// <summary>Percent of a blow's damage it takes while it still poses as a chest (<c>"unwary"</c>): caught napping.</summary>
    public int Unwary { get; init; } = 150;
    /// <summary>Columns within which a player's unit looks a chest over (<c>"spot"</c>).</summary>
    public int Spot { get; init; } = 7;
    /// <summary>Ticks of looking a chest over, all told, before a player knows whether it is a mimic (<c>"notice"</c>, seconds).</summary>
    public int NoticeTicks { get; init; } = 6 * Simulation.TicksPerSecond;
    /// <summary>Columns from its chest's spot within which an awake mimic goes for a foe (<c>"guard"</c>).</summary>
    public int Guard { get; init; } = 6;
    /// <summary>Columns from its chest's spot it chases a foe at most before it scuttles home (<c>"leash"</c>).</summary>
    public int Leash { get; init; } = 14;
    /// <summary>Ticks with nobody to fight, home on its spot, before it shuts its lid and poses again (<c>"settle"</c>, seconds).</summary>
    public int SettleTicks { get; init; } = 20 * Simulation.TicksPerSecond;
    /// <summary>Hit points a second it mends while it poses (<c>"mend"</c>).</summary>
    public int Mend { get; init; }
    /// <summary>Treasure chests on the map for each 512 by 512 blocks (<c>"chests"</c>), mimics among them.</summary>
    public int Chests { get; init; }
    /// <summary>Percent of the chests that are mimics (<c>"share"</c>).</summary>
    public int Share { get; init; }
    /// <summary>What a real chest holds (<c>"chest"</c>); a mimic's hoard is its <see cref="UnitDef.Bounty"/>.</summary>
    public GoodAmount[] Chest { get; init; } = Array.Empty<GoodAmount>();
}

/// <summary>
/// A basilisk's stare (<c>"gaze": { "range": 11, "cone": 70, "warn": 15, "stare": 30, "every": 70, "turn": 120, "track": 40,
/// "stone": 25, "hold": 45, "free": 6 }</c> on a unit; see <c>CombatSystem.Gaze.cs</c>).
/// </summary>
public sealed class GazeDef
{
    /// <summary>Columns its stare reaches (<c>"range"</c>).</summary>
    public int Range { get; init; } = 11;
    /// <summary>
    /// How wide its stare is (<c>"cone"</c>): a foe is in it if the way to it is within this much of the way the eyes look,
    /// as a percent of straight ahead (the cosine of the half-angle; 70 is about 45 degrees either side).
    /// </summary>
    public int Cone { get; init; } = 70;
    /// <summary>Ticks of warning before the stare starts (<c>"warn"</c>, tenths of a second): it rears up, its eyes kindling.</summary>
    public int WarnTicks { get; init; } = 3 * Simulation.TicksPerSecond / 2;
    /// <summary>Ticks the stare itself lasts (<c>"stare"</c>, tenths of a second).</summary>
    public int StareTicks { get; init; } = 3 * Simulation.TicksPerSecond;
    /// <summary>Ticks after a stare before the next (<c>"every"</c>, tenths of a second).</summary>
    public int EveryTicks { get; init; } = 7 * Simulation.TicksPerSecond;
    /// <summary>Degrees a second it turns its head round to what it fights (<c>"turn"</c>).</summary>
    public int Turn { get; init; } = 120;
    /// <summary>Degrees a second its eyes follow its prey while it warns and stares, while the prey is still in them (<c>"track"</c>); 0: fixed once it rears up, so a quick step aside gets out.</summary>
    public int Track { get; init; } = 0;
    /// <summary>Ticks of its stare that turn a unit wholly to stone (<c>"stone"</c>, tenths of a second).</summary>
    public int StoneTicks { get; init; } = 5 * Simulation.TicksPerSecond / 2;
    /// <summary>Ticks a statue stands before it crumbles, unless freed (<c>"hold"</c>, seconds).</summary>
    public int HoldTicks { get; init; } = 45 * Simulation.TicksPerSecond;
    /// <summary>Ticks of one friend's chipping that free a statue (<c>"free"</c>, seconds); a worker or a healer chips twice as fast.</summary>
    public int FreeTicks { get; init; } = 6 * Simulation.TicksPerSecond;
}

/// <summary>
/// An ooze's ways (<c>"ooze": { "splits": "ooze", "pieces": 2, "engulf": 90, "digest": 4, "corrode": 400, "burns": 200, "feed": 40 }</c>
/// on a unit; see <c>CombatSystem.Oozes.cs</c>).
/// </summary>
public sealed class OozeDef
{
    /// <summary>What it splits into when killed by anything but fire or magic (<c>"splits"</c>); null if it does not split.</summary>
    public UnitDef? Splits { get; internal set; }
    /// <summary>How many of <see cref="Splits"/> it splits into (<c>"pieces"</c>).</summary>
    public int Pieces { get; init; } = 2;
    /// <summary>The most hit points (at full health) of a unit it swallows when it strikes it (<c>"engulf"</c>; 0 swallows nobody).</summary>
    public int Engulf { get; init; }
    /// <summary>Percent of a swallowed unit's most hit points it digests a second (<c>"digest"</c>).</summary>
    public int Digest { get; init; } = 4;
    /// <summary>Percent of its blow's usual damage to a building it deals as it eats through it (<c>"corrode"</c>); thick walls do not slow it.</summary>
    public int Corrode { get; init; } = 100;
    /// <summary>Percent of a hit's damage it takes from fire and magic (<c>"burns"</c>): torches, fire pots, lightning, casters.</summary>
    public int Burns { get; init; } = 100;
    /// <summary>Hit points it heals when someone it swallowed is digested (<c>"feed"</c>).</summary>
    public int Feed { get; init; }
}

/// <summary>Where a boss's move lands (see <see cref="BossMoveDef.At"/>).</summary>
public enum BossAim : byte
{
    /// <summary>Round the foe it is fighting (or the nearest within reach).</summary>
    Foe,
    /// <summary>Round the boss itself.</summary>
    Self,
    /// <summary>Round the furthest foe within reach, at least a few columns off: the archers at the back.</summary>
    Far,
}

/// <summary>
/// One of a boss's telegraphed moves (an entry of <c>"moves"</c> in <c>"boss"</c>): the boss stops and winds up for
/// <see cref="WindupTicks"/> while a ring on the ground shows where it will land, then everyone of its foes standing in
/// the ring takes the blow. A move with <see cref="ExposedTicks"/> leaves the boss cracked open after.
/// </summary>
public sealed class BossMoveDef
{
    /// <summary>Its id (<c>"id"</c>), for the looks.</summary>
    public required string Id { get; init; }
    /// <summary>What the player is told it is (<c>"name"</c>): "Ground slam".</summary>
    public required string Name { get; init; }
    /// <summary>Where it lands (<c>"at"</c>: <c>"foe"</c>, <c>"self"</c> or <c>"far"</c>).</summary>
    public BossAim At { get; init; }
    /// <summary>How far from the boss the ring's middle can be (<c>"range"</c>, columns; 0 round itself).</summary>
    public Fix64 Range { get; init; }
    /// <summary>The ring's radius (<c>"radius"</c>, columns).</summary>
    public Fix64 Radius { get; init; } = Fix64.FromInt(3);
    /// <summary>Ticks the boss winds up before it lands (<c>"windup"</c> in the data, tenths of a second).</summary>
    public int WindupTicks { get; init; } = 2 * Simulation.TicksPerSecond;
    /// <summary>The blow everyone in the ring takes, before armour (<c>"damage"</c>).</summary>
    public int Damage { get; init; }
    /// <summary>How it hurts (<c>"attack"</c>, the boss's own if not given).</summary>
    public AttackKind Attack { get; init; }
    /// <summary>Ticks between one of these moves and the next (<c>"every"</c>, seconds).</summary>
    public int EveryTicks { get; init; } = 10 * Simulation.TicksPerSecond;
    /// <summary>Ticks after the boss first fights before it first uses it (<c>"first"</c>, seconds).</summary>
    public int FirstTicks { get; init; } = 4 * Simulation.TicksPerSecond;
    /// <summary>Ticks the boss stands cracked open after it lands (<c>"exposed"</c>, tenths of a second; 0 for none).</summary>
    public int ExposedTicks { get; init; }
    /// <summary>True if it uses it only once wounded (<c>"wounded"</c>).</summary>
    public bool Wounded { get; init; }
    /// <summary>Ticks the struck are knocked down (<c>"down"</c>, tenths of a second; 0 for none).</summary>
    public int DownTicks { get; init; }
    /// <summary>
    /// Fire (<c>"burns"</c>): the damage the move does to each building in its ring, and every block of tree in it catches
    /// alight (in weather a fire can be lit in); 0 for a move that does not burn.
    /// </summary>
    public int Burns { get; init; }
}

/// <summary>
/// A colossus (<c>"colossus"</c> on a unit; see <see cref="UnitDef.Colossus"/> and <c>CombatSystem.Colossi.cs</c>): how it
/// falls, what comes out of it then, and what it does that the others do not.
/// </summary>
public sealed class ColossusDef
{
    /// <summary>Columns it reaches as it topples over (from where it stood, away from its killer): whoever is there is crushed.</summary>
    public int FallLength { get; init; } = 6;
    /// <summary>Columns either side of its line of fall that it crushes.</summary>
    public Fix64 FallWidth { get; init; } = Fix64.FromRatio(3, 2);
    /// <summary>Damage (crushing) to each unit it falls on, its own side's too.</summary>
    public int FallDamage { get; init; } = 120;
    /// <summary>Ticks from its death until it hits the ground (as long as it takes to topple).</summary>
    public int FallTicks { get; init; } = 2 * Simulation.TicksPerSecond;
    /// <summary>Ticks those it falls on are knocked down.</summary>
    public int FallDown { get; init; } = 2 * Simulation.TicksPerSecond;
    /// <summary>Who comes out of it once it has fallen (its crew, or its bones getting up), on its owner's side; null for nobody.</summary>
    public UnitDef? Crew { get; internal set; }
    /// <summary>How many of <see cref="Crew"/> come out.</summary>
    public int CrewCount { get; init; }
    /// <summary>Percent of its hit points it gets back for each death with life in it within <see cref="FeedRadius"/> (the Bone colossus).</summary>
    public int Feeds { get; init; }
    /// <summary>Columns a death has to be within to feed it (see <see cref="Feeds"/>).</summary>
    public int FeedRadius { get; init; } = 8;
    /// <summary>Percent more damage it takes from each kind of blow (slash, pierce, crush): what it is weak to, beside <see cref="UnitDef.WeakTo"/>.</summary>
    public int[] Brittle { get; init; } = new int[3];
    /// <summary>Columns round it that enemy soldiers are knocked down as it first comes into the world (its arrival).</summary>
    public int ArriveRadius { get; init; } = 4;
    /// <summary>What it hatches round itself while it lives (<c>"spawn"</c>'s <c>"unit"</c>; the Deepfolk's brood mother), or null.</summary>
    public UnitDef? Spawn { get; internal set; }
    /// <summary>How many of <see cref="Spawn"/> it hatches at a time.</summary>
    public int SpawnCount { get; init; }
    /// <summary>Ticks between its hatchings (<c>"every"</c>, in seconds, in <c>"spawn"</c>).</summary>
    public int SpawnTicks { get; init; } = 15 * Simulation.TicksPerSecond;
    /// <summary>Most of its hatchlings living at once (<c>"most"</c>): it hatches no more until some die.</summary>
    public int SpawnMost { get; init; } = 8;
}

/// <summary>A boss's fight (<c>"boss"</c> on a monster): see <see cref="UnitDef.Boss"/> and <c>CombatSystem.Bosses.cs</c>.</summary>
public sealed class BossDef
{
    /// <summary>Its telegraphed moves (<c>"moves"</c>), in the order it tries them.</summary>
    public required BossMoveDef[] Moves { get; init; }
    /// <summary>Percent more damage it takes while cracked open after a move (<c>"open"</c>).</summary>
    public int OpenPercent { get; init; } = 50;
    /// <summary>The percent of its hit points at or under which it is wounded for good (<c>"wounded"</c>, in <c>"at"</c>).</summary>
    public int WoundedAt { get; init; } = 50;
    /// <summary>Armour it loses on every part once wounded (<c>"armour"</c> in <c>"wounded"</c>).</summary>
    public int WoundedArmour { get; init; }
    /// <summary>Percent faster it strikes once wounded (<c>"faster"</c> in <c>"wounded"</c>).</summary>
    public int WoundedFaster { get; init; }
    /// <summary>The monster it calls up once wounded (<c>"summon"</c>'s <c>"unit"</c> in <c>"wounded"</c>), or null.</summary>
    public UnitDef? Summon { get; internal set; }
    /// <summary>How many it calls up (<c>"summon"</c>'s <c>"count"</c>).</summary>
    public int SummonCount { get; init; }
    /// <summary>What the players near are told as it is wounded (<c>"say"</c> in <c>"wounded"</c>).</summary>
    public string Say { get; init; } = "";
}

/// <summary>A charge that gores (<c>"gore"</c> on a unit): the run it needs, the blow it lands and how long it knocks down.</summary>
public sealed class BefriendDef
{
    /// <summary>Food the coaxing worker sets out for the beast (<c>"food"</c>), paid when it starts.</summary>
    public int Food { get; init; } = 50;
    /// <summary>Ticks of calm coaxing in reach it takes (<c>"seconds"</c> in the data).</summary>
    public int Ticks { get; init; } = 6 * Simulation.TicksPerSecond;
}

public sealed class GoreDef
{
    /// <summary>Columns the unit runs without striking or resting before its next blow gores (<c>"run"</c>).</summary>
    public Fix64 Run { get; init; } = Fix64.FromInt(6);
    /// <summary>Percent more the goring blow deals (<c>"blow"</c>).</summary>
    public int Blow { get; init; } = 100;
    /// <summary>Ticks the gored unit is knocked down (<c>"down"</c> in the data, seconds; 0 for none).</summary>
    public int DownTicks { get; init; } = Simulation.TicksPerSecond;
}

/// <summary>
/// A powder keg (<c>"keg"</c> on a unit, see <see cref="UnitDef.Keg"/>): where it blows up, the building struck takes
/// <see cref="Damage"/> as a blast and every other building of its enemies within <see cref="Radius"/> half as a
/// plain blow, every enemy unit there takes a blow of
/// the carrier's damage, and open ground is blown out in a crater reaching <see cref="Crater"/> blocks.
/// </summary>
public sealed class KegDef
{
    /// <summary>Damage the building struck takes, as a blast (<c>"damage"</c>); the others in reach take half.</summary>
    public int Damage { get; init; } = 120;
    /// <summary>How far (blocks) the blast reaches (<c>"radius"</c>).</summary>
    public Fix64 Radius { get; init; } = Fix64.FromInt(3);
    /// <summary>How far (blocks) the crater it blows in open ground reaches (<c>"crater"</c>; 0 for none).</summary>
    public int Crater { get; init; } = 2;
}

/// <summary>A poisoning bite (<c>"poison"</c> on a unit): hit points a second for a while.</summary>
public sealed class PoisonDef
{
    /// <summary>Hit points the poisoned unit loses a second (<c>"damage"</c> in the data).</summary>
    public int PerSecond { get; init; } = 2;
    /// <summary>Ticks the poison works (<c>"time"</c> in the data, seconds).</summary>
    public int Ticks { get; init; } = 6 * Simulation.TicksPerSecond;
}

/// <summary>A monster's lairs: the pack that guards each, how far they guard and chase, and what clearing one gives.</summary>
public sealed class LairDef
{
    /// <summary>Monsters in each lair's pack.</summary>
    public int Pack { get; init; } = 4;
    /// <summary>The pack goes after other players' units this close to the den (blocks).</summary>
    public int Guard { get; init; } = 12;
    /// <summary>A monster this far from its den (blocks) breaks off and goes back.</summary>
    public int Leash { get; init; } = 20;
    /// <summary>What the player who clears a lair reads of it (<c>"lore"</c> in the data): the den and what was in it.</summary>
    public string Lore { get; init; } = "";
    /// <summary>Goods a player gets for clearing the lair, if their faction does not tame monsters.</summary>
    public GoodAmount[] Reward { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>
    /// The monster guards the map's dusk tree (see <see cref="DuskTreeSystem"/>) instead of a den on the way
    /// from each start: it has no lair at the starts and leaves no den to use.
    /// </summary>
    public bool DuskTree { get; init; }
    /// <summary>
    /// The monster guards a sealed vault in the deep caves (see <see cref="World.RuinSystem.Vaults"/>): a lair of it
    /// stands in each vault's doorway, it has no lair at the starts, and the vault cannot be searched while it lives.
    /// </summary>
    public bool Vault { get; init; }
    /// <summary>
    /// The monster haunts the map's haunted ruins (see <c>World/RuinSystem.Haunts.cs</c>): a pack of it rises in each one the
    /// first time a player's unit comes near, rises again while any of the ruin's wardfires is dark, and the ruin cannot be
    /// searched until every wardfire is lit and the pack is gone. No lair at the starts. <c>haunt</c> in the data.
    /// </summary>
    public bool Haunt { get; init; }
    /// <summary>
    /// Where lairs of this monster are spread across the map besides the starts' (see
    /// <see cref="MonsterSystem.PlaceWild"/>): the biome their dens are in, or null for none.
    /// </summary>
    public World.Biome? Biome { get; init; }
    /// <summary>Lairs of this monster spread over its <see cref="Biome"/> for each 512 by 512 blocks of map.</summary>
    public int Count { get; init; }
    /// <summary>A lair of this monster lies on the way from every start (see <see cref="MonsterSystem.PlaceAtStarts"/>).</summary>
    public bool AtStarts { get; init; } = true;
    /// <summary>
    /// Where in the map's cavern lairs of this monster lie (see <see cref="MonsterSystem.PlaceCavern"/>), <see cref="Count"/>
    /// of them (one map has one cavern): <see cref="CavernSpot.None"/> for none.
    /// </summary>
    public CavernSpot Cavern { get; init; }
    /// <summary>
    /// How far from its den (blocks) a pack spread across the map roams (see <see cref="MonsterSystem.PlaceWild"/>):
    /// it wanders the land round its den and goes after whoever comes near it, workers too; 0 for a pack that stays home.
    /// The starts' lairs and the city-states' never roam.
    /// </summary>
    public int Roam { get; init; }
    /// <summary>
    /// The pack grows the longer it is left (the shadowed wilds' corrupted beasts, see <see cref="MonsterSystem"/>):
    /// every this many ticks while the lair is not cleared, one more of the monster is born at the den, until the
    /// pack is <see cref="GrowTo"/> strong; 0 for a pack that never grows. <c>grow</c> in the data, in seconds.
    /// </summary>
    public int GrowTicks { get; init; }
    /// <summary>The most monsters a growing pack (see <see cref="GrowTicks"/>) grows to.</summary>
    public int GrowTo { get; init; }
    /// <summary>
    /// The pack waits in the shallow water by its den (the swamp's bog horrors), one monster to a pool column, and a
    /// monster lying there with nothing to fight is unseen by other players until one of their units comes within
    /// <see cref="Rts.Sim.VisionSystem.SpotSubmerged"/> columns (see <see cref="MonsterSystem.Submerged"/>).
    /// </summary>
    public bool Lurk { get; init; }
    /// <summary>
    /// The lair stands in a mountain pass (the stone giant, see <see cref="World.RegionMap.Passes"/>): one in each of
    /// the map's passes rather than <see cref="Count"/> spread over its <see cref="Biome"/>, which it falls back to on a
    /// map with no pass. <c>pass</c> in the data.
    /// </summary>
    public bool Pass { get; init; }
    /// <summary>
    /// How many percent harder the first blow is that a lurking monster strikes coming up out of the water (see
    /// <see cref="Lurk"/>); 0 for none.
    /// </summary>
    public int Ambush { get; init; }
    /// <summary>
    /// The lairs are in the hill caves (the giant spiders, see <see cref="World.RegionMap.HillCaves"/>): one in the
    /// chamber at the bottom of each cave, up to <see cref="Count"/> for each 512 by 512 blocks of map, rather than spread
    /// over the <see cref="Biome"/>, which they fall back to on a map with no hill caves. <c>cave</c> in the data.
    /// </summary>
    public bool Cave { get; init; }
    /// <summary>
    /// True if its den is put on high ground (<c>perch</c> in the data, the harpies' eyries): of the columns of its
    /// biome that would do, only one at least as high as the ground for <see cref="MonsterSystem.PerchRadius"/> round it.
    /// </summary>
    public bool Perch { get; init; }
    /// <summary>
    /// A totem the wild side raises at each lair spread across the map (see <see cref="MonsterSystem"/>): at the back
    /// of a hill cave's chamber, else beside the den. The lair is cleared, and its reward paid, only when the totem is
    /// knocked down, to the player who struck it last; until then a pack killed to the last leaves the lair standing.
    /// Null for none. <c>totem</c> in the data, a building of kind totem.
    /// </summary>
    public Economy.BuildingDef? Totem { get; internal set; }
    /// <summary>
    /// The other kinds of monster this one fights over the land (<c>rivals</c> in the data, see MonsterSystem.Wilds.cs):
    /// a pack at home goes after one of them that comes within its guard radius as it would a player's unit, and wild
    /// game named here is its prey, hunted while the pack is hungry. Empty for none.
    /// </summary>
    public IReadOnlyList<UnitDef> Rivals { get; internal set; } = Array.Empty<UnitDef>();
    /// <summary>
    /// The packs spread across the map found new lairs the longer they are left (see <see cref="MonsterSystem"/>,
    /// "Spreading"): every this many ticks a lair whose pack is at full strength and not fighting has a new pack born
    /// at its den, which goes off to a new den of its own in the same biome; 0 for a monster whose lairs never spread.
    /// <c>spread</c> in the data, in seconds.
    /// </summary>
    public int SpreadTicks { get; init; }
    /// <summary>
    /// The most lairs of this monster spread across the map that stand at once for each 512 by 512 blocks of map
    /// (see <see cref="SpreadTicks"/>); a lair stops founding new ones while there are that many. <c>spreadTo</c>.
    /// </summary>
    public int SpreadTo { get; init; }
    /// <summary>
    /// What each faction gets for beating this monster: what it makes of the den a cleared lair leaves (see
    /// <see cref="MonsterSystem"/>), in data order. Two factions can share a prize; one not listed gets none.
    /// </summary>
    public IReadOnlyList<LairPrize> Prizes { get; internal set; } = Array.Empty<LairPrize>();
    /// <summary>
    /// The lair sends raiding parties at the towns round it (the ogres' war camps, see <see cref="MonsterSystem"/>,
    /// "Raids"), or null if it never does. <c>raid</c> in the data.
    /// </summary>
    public RaidDef? Raid { get; init; }
    /// <summary>
    /// The lair's raiders go under the ground (the rockmaws, see <see cref="MonsterSystem"/>, "Burrowers"): they dig in at
    /// the den, tunnel straight at the storage they raid under walls and all, and burst up beside it, or under an army in
    /// their way; null for raiders that walk or fly. Needs <see cref="Raid"/>. <c>burrow</c> in the data.
    /// </summary>
    public BurrowDef? Burrow { get; init; }
    /// <summary>
    /// The lair's raiders go in disguise (the skinchangers, see <c>MonsterSystem.Skinchangers.cs</c>): each takes the shape of
    /// a worker of the player it raids at the den, walks into their town as one of theirs, does mischief there and slips
    /// away with what it stole, until someone catches it; null for raiders that come as they are. Needs <see cref="Raid"/>.
    /// <c>guise</c> in the data.
    /// </summary>
    public GuiseDef? Guise { get; init; }
    /// <summary>
    /// The pack hunts by night (the werewolves, see <see cref="MonsterSystem"/>, "Night hunters"): by day it sleeps at its
    /// den, and by night it goes after units this far (blocks) from the den that stand out of the light; 0 for a pack that
    /// guards its den day and night. <c>hunt</c> in the data.
    /// </summary>
    public int Hunt { get; init; }
    /// <summary>
    /// The monster is a roaming boss (the hydra, see <see cref="MonsterSystem"/>, "Rampages"): from the rampage's first
    /// tick it leaves its den, crosses the map to the players' towns in turn and smashes them, then goes home to lick its
    /// wounds; null for a lair that keeps to its den. <c>rampage</c> in the data.
    /// </summary>
    public RampageDef? Rampage { get; init; }
    /// <summary>
    /// The lair is a pirate cove on the coast (the pirates, see <see cref="MonsterSystem"/>, "Pirates"): its den is on
    /// the shore of open water, a ship of its own lies at its berth, and from time to time it sails out with a party of
    /// the pack to sink the players' boats and land on their harbour towns; null for a lair that keeps to the land.
    /// <c>sea</c> in the data.
    /// </summary>
    public SeaRaidDef? Sea { get; init; }
    /// <summary>
    /// The lair is a kraken's deep out in the open sea (see <c>MonsterSystem.Kraken.cs</c>): its den is a column of deep
    /// water far from every start, and from <see cref="KrakenDef.FirstTicks"/> it hunts the players' boats under the water,
    /// rises round one, grips it and drags it down; null for any other lair. <c>kraken</c> in the data.
    /// </summary>
    public KrakenDef? Kraken { get; init; }
    /// <summary>
    /// The lair is a barrow of the walking dead (the barrow wights, see <see cref="MonsterSystem"/>, "Barrows"): by day
    /// its pack lies still in it, by night it walks on the nearest town, it raises its dead again however often they are
    /// killed, and only a rite of a unit that heals, said at it, clears it; null for any other lair. <c>barrow</c> in the data.
    /// </summary>
    public BarrowDef? Barrow { get; init; }
    /// <summary>
    /// The lair is a bandit hideout (the bandits, see <see cref="MonsterSystem"/>, "Bandits"): its camp lies hidden under the
    /// trees, and from time to time it sends a party out to lie in wait by the road a player's caravan or cart is on, fall on
    /// the next one that passes without a strong escort and carry its load home; null for any other lair. <c>waylay</c>.
    /// </summary>
    public WaylayDef? Waylay { get; init; }
    /// <summary>
    /// The lair is a necromancer's (see <see cref="MonsterSystem"/>, "Necromancers"): its pack is the necromancer alone, who
    /// from time to time walks out to the place nearby where most blood was spilled and raises the dead there, sending them
    /// on the nearest town; killing the necromancer clears it and every one of the dead it raised falls; null for any other
    /// lair. <c>necro</c> in the data.
    /// </summary>
    public NecroDef? Necro { get; init; }
    /// <summary>
    /// The lair is a warlord's war camp (see <see cref="MonsterSystem"/>, "The warlord"): its pack is the warlord alone, a
    /// named raider chief who musters a warband at the camp, picks a rival player to hunt, runs home when beaten and comes
    /// back stronger and ready for the troops that beat him, until he is killed; null for any other lair. <c>warlord</c>.
    /// </summary>
    public WarlordDef? Warlord { get; init; }
    /// <summary>
    /// The lair is a witch coven's (see <see cref="MonsterSystem"/>, "Witch covens"): a pack of witches round a cauldron in
    /// the forest who from time to time brew a curse at it and lay it on the players' nearest town, or on an army of theirs
    /// that comes near; a ritual hurt enough is broken, and killing the coven lifts its curses; null for any other lair.
    /// <c>coven</c> in the data.
    /// </summary>
    public CovenDef? Coven { get; init; }
    /// <summary>A cleared lair leaves a den some faction can use once: the lair has a prize. Never the dusk tree's.</summary>
    public bool Den => Prizes.Count > 0;

    /// <summary>The faction's prize for this monster, or null if it has none.</summary>
    public Content.DenUse? PrizeFor(Content.FactionDef faction)
    {
        foreach (var p in Prizes)
            if (p.Faction == faction) return p.Use;
        foreach (var p in Prizes) // everyone's prize, "any" in the data
            if (p.Faction == null) return p.Use;
        return null;
    }
}

/// <summary>
/// How a lair raids (see <see cref="LairDef.Raid"/>): from <see cref="FirstTicks"/> into the match, and every
/// <see cref="EveryTicks"/> after, a lair at full strength sends <see cref="Party"/> of its pack at the players' storage
/// nearest its den within <see cref="Range"/> columns. Each raider that reaches it carries off up to <see cref="Carry"/>
/// of the good it holds most of, back to the den.
/// </summary>
public sealed class RaidDef
{
    /// <summary>Ticks into the match before the first raid (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks from one raid to the next (<c>every</c>, in seconds).</summary>
    public int EveryTicks { get; init; }
    /// <summary>Monsters sent on each raid; the lair keeps at least one more at home, so it raids only that much stronger.</summary>
    public int Party { get; init; }
    /// <summary>How far from the den (columns) a storage may be and still be raided.</summary>
    public int Range { get; init; }
    /// <summary>The most goods each raider carries off.</summary>
    public int Carry { get; init; }
    /// <summary>Ticks a raid may last before the raiders who have not reached the storage give up and go home (<c>give</c>, in seconds).</summary>
    public int GiveUpTicks { get; init; }
}

/// <summary>
/// How a lair's raiders go in disguise (see <see cref="LairDef.Guise"/>, the skinchangers): each takes the shape of a worker
/// of the player it raids, does <see cref="Acts"/> acts of mischief in their town (wrecking a workshop, then stealing from
/// the storage), each taking <see cref="WorkTicks"/>, and slips away home. A soldier of theirs that keeps within
/// <see cref="Spot"/> columns of it for <see cref="WatchTicks"/> unmasks it, and so does any blow; right after an act it is
/// caught in the act by any of theirs who sees it near.
/// </summary>
public sealed class GuiseDef
{
    /// <summary>Columns from it within which a soldier of the player it fools watches it (<c>spot</c>).</summary>
    public int Spot { get; init; }
    /// <summary>Ticks of being watched (a soldier within <see cref="Spot"/>) that unmask it (<c>watch</c>, in seconds); a guard watches twice as hard.</summary>
    public int WatchTicks { get; init; }
    /// <summary>Acts of mischief it does in the town before it slips away home (<c>acts</c>); the last is always a theft.</summary>
    public int Acts { get; init; }
    /// <summary>Ticks each act takes, standing at the building (<c>work</c>, in seconds).</summary>
    public int WorkTicks { get; init; }
    /// <summary>Ticks a workshop it wrecks stands idle (<c>stall</c>, in seconds).</summary>
    public int StallTicks { get; init; }
    /// <summary>Percent of each good in a workshop it wrecks that is spoiled (<c>spoil</c>).</summary>
    public int Spoil { get; init; }
    /// <summary>Ticks after an act it is caught in the act: any soldier of theirs within twice <see cref="Spot"/> that sees it unmasks it at once (<c>caught</c>, in seconds).</summary>
    public int CaughtTicks { get; init; }
    /// <summary>Columns from the storage it goes for beyond which a worker of theirs seen walking in from the wilds is a stranger to them (<c>town</c>).</summary>
    public int Town { get; init; }
}

/// <summary>
/// How a lair's raiders burrow (see <see cref="LairDef.Burrow"/>): each digs in where it stands for <see cref="DigTicks"/>
/// (still, and open to blows), then goes under the ground and tunnels straight for where it is going at
/// <see cref="Speed"/> blocks a second, unseen but for the churned earth over it, under walls, water and buildings
/// alike. It bursts up beside the storage it raids, or under <see cref="Army"/> or more enemy soldiers within
/// <see cref="Radius"/> of it on the way: everyone within <see cref="Radius"/> takes <see cref="Burst"/> damage and is
/// thrown down for <see cref="KnockTicks"/>, those holding their ground half the damage and keeping their feet. A
/// listening post that hears it drives it up where it is, dazed for <see cref="DazeTicks"/>, with no burst. The player
/// it is coming for feels the ground rumble once it is within <see cref="Warn"/> columns of the storage.
/// </summary>
public sealed class BurrowDef
{
    /// <summary>Blocks a second it tunnels (<c>speed</c> in the data).</summary>
    public Fix64 Speed { get; init; }
    /// <summary>Ticks it takes to dig in (<c>dig</c>, in seconds).</summary>
    public int DigTicks { get; init; }
    /// <summary>Damage to each enemy within <see cref="Radius"/> when it bursts up (<c>burst</c>).</summary>
    public int Burst { get; init; }
    /// <summary>Columns round it that a burst reaches, and that it feels an army in (<c>radius</c>).</summary>
    public int Radius { get; init; }
    /// <summary>Enemy soldiers within <see cref="Radius"/> it bursts up under on the way (<c>army</c>).</summary>
    public int Army { get; init; }
    /// <summary>Columns from the storage it is coming for at which its owner feels the ground rumble (<c>warn</c>).</summary>
    public int Warn { get; init; }
    /// <summary>Ticks those it bursts under lie thrown down (<c>knock</c>, in tenths of a second).</summary>
    public int KnockTicks { get; init; }
    /// <summary>Ticks it lies dazed when a listening post drives it up (<c>daze</c>, in seconds).</summary>
    public int DazeTicks { get; init; }
}

/// <summary>
/// How a pirate cove raids by sea (see <see cref="LairDef.Sea"/>): from <see cref="FirstTicks"/> into the match, and every
/// <see cref="EveryTicks"/> after, a cove more than <see cref="Party"/> strong whose <see cref="Ship"/> lies at its berth
/// sends that many of its pack aboard and sails for the players' boats within <see cref="Range"/> columns of the den, then
/// their storage by the water, where it lands them to carry off up to <see cref="Carry"/> each. A lost ship is built again
/// <see cref="RebuildTicks"/> later while the cove stands.
/// </summary>
public sealed class SeaRaidDef
{
    /// <summary>The cove's ship (<c>ship</c> in the data, a unit id): a boat with seats and a hold.</summary>
    public UnitDef Ship { get; internal set; } = null!;
    /// <summary>Ticks into the match before the first raid (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks from the ship's coming home to its next raid (<c>every</c>, in seconds).</summary>
    public int EveryTicks { get; init; }
    /// <summary>Pirates sent aboard on each raid; the cove keeps at least one more at home.</summary>
    public int Party { get; init; }
    /// <summary>How far from the den (columns) a boat or a storage may be and still be raided.</summary>
    public int Range { get; init; }
    /// <summary>The most goods each pirate carries off a storage.</summary>
    public int Carry { get; init; }
    /// <summary>Ticks a raid may last before the ship turns for home with whoever is aboard (<c>give</c>, in seconds).</summary>
    public int GiveUpTicks { get; init; }
    /// <summary>Ticks after the ship is lost before the cove has a new one at its berth (<c>rebuild</c>, in seconds).</summary>
    public int RebuildTicks { get; init; }
}

/// <summary>
/// How a kraken hunts (see <see cref="LairDef.Kraken"/> and <c>MonsterSystem.Kraken.cs</c>): it lies in its deep until
/// <see cref="FirstTicks"/>, then goes after the players' boats under the water, rises round one in a ring of
/// <see cref="Radius"/> columns for <see cref="RiseTicks"/> (the boat can still get out), grips whatever is left in the
/// ring and drags it under after <see cref="GripTicks"/>, unless it is dealt <see cref="Break"/> damage first.
/// </summary>
public sealed class KrakenDef
{
    /// <summary>Ticks into the match before it first hunts (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>How far from its deep (columns) a boat may be and still be hunted (<c>range</c>).</summary>
    public int Range { get; init; }
    /// <summary>Ticks from the tentacles breaking the surface to their closing on what is in the ring (<c>rise</c>, in tenths of a second).</summary>
    public int RiseTicks { get; init; }
    /// <summary>Columns from where it rises within which a boat is caught (<c>radius</c>).</summary>
    public int Radius { get; init; }
    /// <summary>Ticks it holds a boat before it drags it under (<c>grip</c>, in seconds).</summary>
    public int GripTicks { get; init; }
    /// <summary>Damage a second the boat it holds takes, crushed in its arms (<c>crush</c>).</summary>
    public int Crush { get; init; }
    /// <summary>Damage it has to take while it rises or holds a boat for it to let go and dive (<c>break</c>).</summary>
    public int Break { get; init; }
    /// <summary>Percent more it takes from every hit while it is up at the surface (<c>open</c>).</summary>
    public int OpenPercent { get; init; }
    /// <summary>Ticks it thrashes at the surface after a miss or being beaten off, before it dives (<c>thrash</c>, in seconds).</summary>
    public int ThrashTicks { get; init; }
    /// <summary>Damage its arms lash the nearest other enemy boat with while it holds one (<c>lash</c>), every <see cref="LashTicks"/>.</summary>
    public int Lash { get; init; }
    /// <summary>Ticks between lashes (<c>lashEvery</c>, in seconds), and the columns they reach (<c>lashReach</c>).</summary>
    public int LashTicks { get; init; }
    public int LashReach { get; init; }
    /// <summary>Boats it drags under on one hunt before it goes home (<c>hunger</c>).</summary>
    public int Hunger { get; init; }
    /// <summary>Times its prey may slip out of the ring on one hunt before it gives up and goes home (<c>misses</c>).</summary>
    public int Misses { get; init; }
    /// <summary>Ticks a hunt may last before it goes home (<c>give</c>, in seconds).</summary>
    public int GiveUpTicks { get; init; }
    /// <summary>Ticks it lies in its deep between hunts (<c>rest</c>, in seconds).</summary>
    public int RestTicks { get; init; }
    /// <summary>Hit points a second it heals lying in its deep (<c>heal</c>).</summary>
    public int Heal { get; init; }
    /// <summary>Percent of its hit points at or under which it gives up the hunt and goes home to heal (<c>flee</c>).</summary>
    public int FleePercent { get; init; }
    /// <summary>The relic it bears and drops where it dies (<c>relic</c>, an id in relics.json), or null.</summary>
    public Content.RelicDef? Relic { get; internal set; }
}

/// <summary>
/// A dragon's ways (see <see cref="UnitDef.Dragon"/> and <c>MonsterSystem.Dragon.cs</c>): the gold heaped in its den, what a
/// thief takes of it, how long it takes to wake once robbed, the warning everyone has before it sets out, and how its
/// flights set the forests under it alight.
/// </summary>
public sealed class DragonDef
{
    /// <summary>Gold heaped in its den at match start (<c>hoard</c>); whoever kills it takes what is left.</summary>
    public int Hoard { get; init; }
    /// <summary>Gold a worker of a player's standing in the hoard takes each second it sleeps (<c>steal</c>).</summary>
    public int Steal { get; init; }
    /// <summary>Columns from the den within which a worker is in the hoard (<c>reach</c>).</summary>
    public int Reach { get; init; }
    /// <summary>Ticks from the first theft to its waking (<c>wake</c>, in seconds).</summary>
    public int WakeTicks { get; init; }
    /// <summary>Ticks before it sets out on a rampage that every player is warned (<c>warn</c>, in seconds).</summary>
    public int WarnTicks { get; init; }
    /// <summary>Percent chance each second, flying out on a rampage, that it sets the tree under it alight (<c>scorch</c>).</summary>
    public int Scorch { get; init; }
}

/// <summary>
/// How a roaming boss rampages (see <see cref="LairDef.Rampage"/>): it sleeps at its den until <see cref="FirstTicks"/>,
/// then walks to a player's storage, fighting whatever it meets on the way, smashes the buildings round it for
/// <see cref="StayTicks"/>, and goes home to rest for <see cref="RestTicks"/> before the next player's town. Whoever kills
/// it finds <see cref="Relic"/> where it fell.
/// </summary>
public sealed class RampageDef
{
    /// <summary>Ticks into the match before it first wakes (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks it smashes a town once it gets there (<c>stay</c>, in seconds).</summary>
    public int StayTicks { get; init; }
    /// <summary>Ticks it rests at its den between rampages (<c>rest</c>, in seconds).</summary>
    public int RestTicks { get; init; }
    /// <summary>Ticks a march on a town may take before it gives up and goes home (<c>give</c>, in seconds).</summary>
    public int GiveUpTicks { get; init; }
    /// <summary>The relic each of the pack bears and drops where it falls (<c>relic</c>, an id in relics.json), or null.</summary>
    public Content.RelicDef? Relic { get; internal set; }
}

/// <summary>
/// How a barrow's dead walk and how it is laid to rest (see <see cref="LairDef.Barrow"/>): from <see cref="FirstTicks"/>
/// into the match its pack walks by night on the players' storage nearest the barrow within <see cref="Range"/> columns,
/// and a unit that heals standing at it for <see cref="RiteTicks"/> lays it to rest.
/// </summary>
public sealed class BarrowDef
{
    /// <summary>Ticks into the match before the dead first walk (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>How far from the barrow (columns) a storage may be and still be walked on.</summary>
    public int Range { get; init; }
    /// <summary>Ticks a unit that heals has to stand at the barrow to lay it to rest (<c>rite</c>, in seconds).</summary>
    public int RiteTicks { get; init; }
}

/// <summary>
/// How a bandit hideout waylays the roads (see <see cref="LairDef.Waylay"/>): from <see cref="FirstTicks"/> into the match,
/// and <see cref="EveryTicks"/> after each ambush is over, a hideout more than <see cref="Party"/> strong sends that many to
/// lie in wait on the route of a player's caravan or cart within <see cref="Range"/> columns of the camp. Lying there they are
/// hidden; the first caravan or cart to come within <see cref="Spring"/> columns of them with fewer than a party's worth of
/// fighting units within <see cref="Escort"/> columns of it is fallen on (first blows <see cref="Strike"/> percent harder),
/// and each bandit that reaches it takes up to <see cref="Carry"/> of its load home. A party that waits
/// <see cref="WaitTicks"/> with nothing passing goes home.
/// </summary>
public sealed class WaylayDef
{
    /// <summary>Ticks into the match before the first ambush is laid (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks from one ambush's end to the next one's laying (<c>every</c>, in seconds).</summary>
    public int EveryTicks { get; init; }
    /// <summary>Bandits sent each time; the hideout keeps at least one more at home.</summary>
    public int Party { get; init; }
    /// <summary>How far from the camp (columns) a caravan or cart may be for its road to be waylaid.</summary>
    public int Range { get; init; }
    /// <summary>Ticks a party lies in wait before it gives up and goes home (<c>wait</c>, in seconds).</summary>
    public int WaitTicks { get; init; }
    /// <summary>Columns from the ambush a caravan or cart has to come for the party to fall on it.</summary>
    public int Spring { get; init; }
    /// <summary>Columns from a caravan or cart within which its owner's fighting units count as its escort.</summary>
    public int Escort { get; init; }
    /// <summary>The most goods each bandit takes from what a caravan or cart carries.</summary>
    public int Carry { get; init; }
    /// <summary>How many percent harder each bandit's first blow out of the ambush is.</summary>
    public int Strike { get; init; }
}

/// <summary>
/// How a necromancer raises the dead (see <see cref="LairDef.Necro"/>): from <see cref="FirstTicks"/> into the match, and
/// <see cref="EveryTicks"/> after each raising, the necromancer looks for the battlefield within <see cref="Range"/> columns
/// of the lair: the spot with the most blood on the ground within <see cref="Field"/> columns of it, at least
/// <see cref="Blood"/>. He walks there, stands over it for <see cref="CastTicks"/>, and raises one of <see cref="Risen"/> for
/// each <see cref="Units.MonsterSystem.RisenBlood"/> of blood, up to <see cref="Party"/> at a time and <see cref="Most"/> of
/// them standing at once; the blood is gone. The first <see cref="Guards"/> keep by him; the rest march on the players'
/// storage nearest the battlefield within <see cref="March"/> columns.
/// </summary>
public sealed class NecroDef
{
    /// <summary>Ticks into the match before the first raising (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks from one raising to the next (<c>every</c>, in seconds).</summary>
    public int EveryTicks { get; init; }
    /// <summary>How far from the lair (columns) a battlefield may be.</summary>
    public int Range { get; init; }
    /// <summary>The least blood on the ground within <see cref="Field"/> of a spot for it to be a battlefield worth raising.</summary>
    public int Blood { get; init; }
    /// <summary>Columns from a battlefield's middle whose blood counts, and whose dead rise.</summary>
    public int Field { get; init; }
    /// <summary>Ticks the necromancer stands over the battlefield before the dead rise (<c>cast</c>, in seconds).</summary>
    public int CastTicks { get; init; }
    /// <summary>The most dead raised at one time.</summary>
    public int Party { get; init; }
    /// <summary>The most dead of the necromancer's standing at once; at that many he raises no more.</summary>
    public int Most { get; init; }
    /// <summary>How many of the dead keep by the necromancer as his guard (and rise with him at the start); the rest march.</summary>
    public int Guards { get; init; }
    /// <summary>How far from the battlefield (columns) a storage may be and still be marched on.</summary>
    public int March { get; init; }
    /// <summary>What the dead rise as (<c>risen</c>, a unit id): a monster with no lair.</summary>
    public UnitDef Risen { get; internal set; } = null!;
}

/// <summary>
/// How a witch coven curses (see <see cref="LairDef.Coven"/> and "Witch covens" in docs/rules.md): from
/// <see cref="FirstTicks"/> into the match, and <see cref="EveryTicks"/> after each ritual, the witches gather round their
/// cauldron and brew a curse for <see cref="CastTicks"/> against the players' army (at least <see cref="Army"/> soldiers
/// together) or else their storage nearest the cauldron within <see cref="Range"/> columns. The ritual is broken if the
/// coven takes <see cref="Break"/> damage or loses a witch meanwhile. A curse on an army hexes its soldiers within
/// <see cref="Radius"/> for <see cref="HexTicks"/>; a curse on a town lies over it that long, hexing the player's units
/// within <see cref="Radius"/> of the storage while they stand there, and rotting <see cref="Rot"/> percent of the food in
/// their storage there every <see cref="RotTicks"/>. A hexed unit's blows deal <see cref="Cut"/> percent less and it walks
/// at <see cref="Pace"/> percent of its pace.
/// </summary>
public sealed class CovenDef
{
    /// <summary>Ticks into the match before the first ritual (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks from the end of one ritual (cast, broken or with nobody to curse) to the next (<c>every</c>, in seconds).</summary>
    public int EveryTicks { get; init; }
    /// <summary>How far from the cauldron (columns) an army or a storage may be and still be cursed.</summary>
    public int Range { get; init; }
    /// <summary>Ticks the witches brew the curse before it lands (<c>cast</c>, in seconds).</summary>
    public int CastTicks { get; init; }
    /// <summary>Damage the coven may take while brewing before the ritual is broken.</summary>
    public int Break { get; init; }
    /// <summary>Ticks a curse lasts (<c>hex</c>, in seconds).</summary>
    public int HexTicks { get; init; }
    /// <summary>Percent less that a hexed unit's blows deal.</summary>
    public int Cut { get; init; }
    /// <summary>Percent of its pace that a hexed unit walks at.</summary>
    public int Pace { get; init; }
    /// <summary>Columns round the cursed army's middle, or the cursed storage, that the curse reaches.</summary>
    public int Radius { get; init; }
    /// <summary>The fewest of a player's soldiers standing together (within <see cref="Radius"/> of one) for the coven to curse them rather than a town.</summary>
    public int Army { get; init; }
    /// <summary>Percent of the food in a cursed town's storage that rots each time.</summary>
    public int Rot { get; init; }
    /// <summary>Ticks between the rottings of a cursed town's food (<c>rotEvery</c>, in seconds).</summary>
    public int RotTicks { get; init; }
}

/// <summary>
/// How a warlord hunts (see <see cref="LairDef.Warlord"/> and "The warlord" in docs/rules.md): at his camp he musters a
/// recruit every <see cref="MusterTicks"/> while the camp stands, up to <see cref="Band"/> and <see cref="Grow"/> more for
/// each time he got away (at most <see cref="Most"/>). From <see cref="FirstTicks"/>, and <see cref="RestTicks"/> after each
/// hunt, he sets out with them after his rival. Hurt to <see cref="Flee"/> percent of his hit points he runs for his camp,
/// up to <see cref="Escapes"/> times while it stands; each time he gets home he is harder to hurt
/// (<see cref="Hardened"/>), his warband is ready for the kind of troops that hurt it most
/// (<see cref="Prepared"/>), and his bounty grows (<see cref="Bounty"/>).
/// </summary>
public sealed class WarlordDef
{
    /// <summary>Ticks into the match before his first hunt (<c>first</c> in the data, in seconds).</summary>
    public int FirstTicks { get; init; }
    /// <summary>Ticks he rests at his camp after a hunt (<c>rest</c>, in seconds).</summary>
    public int RestTicks { get; init; }
    /// <summary>Ticks between recruits joining at the camp (<c>muster</c>, in seconds).</summary>
    public int MusterTicks { get; init; }
    /// <summary>The warband he musters before his first hunt, and sets out with at least (if the camp stands).</summary>
    public int Band { get; init; }
    /// <summary>More recruits the warband grows to for each time he got away (<c>grow</c>).</summary>
    public int Grow { get; init; }
    /// <summary>The most the warband grows to.</summary>
    public int Most { get; init; }
    /// <summary>Percent of his hit points at or below which he runs for his camp.</summary>
    public int Flee { get; init; }
    /// <summary>How many times he can get away; after that he fights to the death.</summary>
    public int Escapes { get; init; }
    /// <summary>Ticks a hunt lasts before he turns for home (<c>give</c>, in seconds).</summary>
    public int GiveUpTicks { get; init; }
    /// <summary>Percent less his warband and he take from the kind of troops they are ready for.</summary>
    public int Prepared { get; init; }
    /// <summary>Percent less he and his warband take from everything for each time he got away.</summary>
    public int Hardened { get; init; }
    /// <summary>Percent more of the lair's reward he is worth for each time he got away.</summary>
    public int Bounty { get; init; }
    /// <summary>His recruits: the plain axe and the three he trains against riders, bowmen and foot soldiers (unit ids <c>band</c>).</summary>
    public UnitDef Axe { get; internal set; } = null!;
    /// <summary>Shield-bearers: ready for bowmen and casters.</summary>
    public UnitDef Shield { get; internal set; } = null!;
    /// <summary>Pikemen: ready for riders.</summary>
    public UnitDef Pike { get; internal set; } = null!;
    /// <summary>Bowmen: ready for foot soldiers.</summary>
    public UnitDef Bow { get; internal set; } = null!;
    /// <summary>The relic he bears, dropped where he dies (<c>relic</c>), or null.</summary>
    public Content.RelicDef? Relic { get; internal set; }
    /// <summary>The warlords he can be, one picked for each map from its seed (<c>chiefs</c>).</summary>
    public IReadOnlyList<WarlordChief> Chiefs { get; init; } = Array.Empty<WarlordChief>();

    /// <summary>The recruit trained to stand against that kind of foe, or the plain axe.</summary>
    public UnitDef Against(WarbandFoe foe) => foe switch
    {
        WarbandFoe.Ranged => Shield,
        WarbandFoe.Riders => Pike,
        WarbandFoe.Foot => Bow,
        _ => Axe,
    };
}

/// <summary>Which of a player's troops a warlord's warband learned to stand against (see <see cref="WarlordDef"/>).</summary>
public enum WarbandFoe : byte
{
    /// <summary>Nothing yet.</summary>
    None,
    /// <summary>Foot soldiers and anything else that fights close up.</summary>
    Foot,
    /// <summary>Bowmen, gunners and casters: anything that strikes from afar.</summary>
    Ranged,
    /// <summary>Riders (the cavalry role).</summary>
    Riders,
}

/// <summary>What a warlord goes after on a hunt (see <see cref="WarlordChief.Prey"/>).</summary>
public enum WarlordPrey : byte
{
    /// <summary>The rival's units out on their own, away from their buildings: workers at the far woods, scouts.</summary>
    Stragglers,
    /// <summary>The rival's soldiers, nearest first: he wants a fight.</summary>
    Army,
    /// <summary>The rival's storage nearest him: he wants to burn it.</summary>
    Town,
}

/// <summary>A moment a warlord says something to the players (see <see cref="WarlordChief.Taunts"/>).</summary>
public enum WarlordMoment : byte
{
    Hunt,
    Flee,
    Escaped,
    Return,
    Cornered,
    Fallen,
}

/// <summary>One of the warlords a map can have: name, temper, and what he says (see <see cref="WarlordDef.Chiefs"/>).</summary>
public sealed class WarlordChief
{
    public required string Name { get; init; }
    /// <summary>What he is called after his name ("the Grinning").</summary>
    public string Title { get; init; } = "";
    /// <summary>His temper in a word, for the unit panel.</summary>
    public string Temper { get; init; } = "";
    /// <summary>What he hunts (<c>prey</c>).</summary>
    public WarlordPrey Prey { get; init; }
    /// <summary>What he says, by <see cref="WarlordMoment"/>: one or more lines each. "{foe}" stands for the troops his warband is ready for.</summary>
    public IReadOnlyList<string>[] Taunts { get; init; } = Array.Empty<IReadOnlyList<string>>();
    /// <summary>His name with his title.</summary>
    public string FullName => Title.Length == 0 ? Name : Title.StartsWith("the ", StringComparison.Ordinal) ? $"{Name} {Title}" : $"{Name}, {Title}";
}

/// <summary>Where in the map's cavern a monster's lairs lie (see <see cref="LairDef.Cavern"/>).</summary>
public enum CavernSpot : byte
{
    /// <summary>Not in the cavern.</summary>
    None,
    /// <summary>Spread along the cavern, from near the way in to near its far end.</summary>
    Along,
    /// <summary>In the chamber furthest from the way in (a boss).</summary>
    Deepest,
}

/// <summary>One faction's prize for beating a lair's monster (see <see cref="LairDef.Prizes"/>).</summary>
/// <summary>A faction's prize at a den (<see cref="LairDef.Prizes"/>); a null faction is everyone's ("any" in the data) but those with a prize of their own there.</summary>
public sealed record LairPrize(Content.FactionDef? Faction, Content.DenUse Use);

/// <summary>Riding a beaten monster: a unit of type <see cref="Rider"/> near it climbs on and becomes a <see cref="Becomes"/>.</summary>
public sealed class RideDef
{
    public required UnitDef Rider { get; init; }
    public required UnitDef Becomes { get; init; }
}
