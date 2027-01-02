using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim;

public enum GameEventKind : byte
{
    /// <summary>The player's units are being hit by another side's (at most once per place every few seconds).</summary>
    UnitsAttacked,
    /// <summary>The player's building is being hit, captured or burned by another side (throttled like <see cref="UnitsAttacked"/>).</summary>
    BuildingAttacked,
    /// <summary>A building site of the player's is finished.</summary>
    BuildingFinished,
    /// <summary>The player finished researching a tech (<see cref="GameEvent.Def"/> is its index).</summary>
    ResearchDone,
    /// <summary>A unit stepped out of the player's building (<see cref="GameEvent.Def"/> is its unit type).</summary>
    UnitTrained,
    /// <summary>The player's town hall is gone: knocked down, burned or fallen in.</summary>
    TownHallDestroyed,
    /// <summary>The player's town hall was captured by another side.</summary>
    TownHallCaptured,
    /// <summary>An enemy town hall the player last attacked is gone.</summary>
    EnemyTownHallDestroyed,
    /// <summary>The player captured an enemy town hall.</summary>
    EnemyTownHallTaken,
    /// <summary>The player's units destroyed a city-state's totem, and the town is theirs (<see cref="GameEvent.Def"/> is the city-state).</summary>
    TownConquered,
    /// <summary>Another side destroyed the totem of the player's city-state town and holds it now.</summary>
    TownLost,
    /// <summary>A city-state town the player holds sent them a tribute caravan.</summary>
    TributeSent,
    /// <summary>
    /// A unit of the player's was killed by the ground alone: poison bog, lava's heat or a sinkhole giving way
    /// (see <see cref="World.HazardSystem"/>). <see cref="GameEvent.Def"/> is its unit type.
    /// </summary>
    UnitLostToHazard,
    /// <summary>
    /// The player's units searched an old ruin and found what it held (see <see cref="World.RuinSystem"/>).
    /// <see cref="GameEvent.Subject"/> is the unit that found it, <see cref="GameEvent.Def"/> the ruin's index.
    /// </summary>
    RuinSearched,
    /// <summary>
    /// The player's fighting units took an ancient site (see <see cref="World.DominionSystem"/>), or (for the player
    /// who held it) a rival took it from them. <see cref="GameEvent.Subject"/> is the player who took it,
    /// <see cref="GameEvent.Def"/> the ruin's index.
    /// </summary>
    SiteTaken,
    /// <summary>The player lost an ancient site they held to a rival (<see cref="GameEvent.Subject"/> took it).</summary>
    SiteLost,
    /// <summary>
    /// A player (<see cref="GameEvent.Subject"/>, maybe this one) now holds more than half the ancient sites: the
    /// dominion clock is running. <see cref="GameEvent.Def"/> is the ticks it runs for.
    /// </summary>
    DominionStarted,
    /// <summary>
    /// The player made a discovery (searched a ruin, cleared a lair, took a town) that lets them research a discovery
    /// tech (<see cref="GameEvent.Def"/> is its index; see <see cref="Content.TechDef.Discovery"/>).
    /// </summary>
    TechDiscovered,
    /// <summary>
    /// A player (<see cref="GameEvent.Subject"/>, maybe this one) began building their great work (see
    /// <see cref="World.AscendancySystem"/>) at (x, y, z). <see cref="GameEvent.Def"/> is the building type.
    /// </summary>
    GreatWorkBegun,
    /// <summary>
    /// A player's (<see cref="GameEvent.Subject"/>) great work is finished: if it still stands
    /// <see cref="World.AscendancySystem.AscendancyTicks"/> from now, they win. <see cref="GameEvent.Def"/> is the building type.
    /// </summary>
    GreatWorkFinished,
    /// <summary>A player's (<see cref="GameEvent.Subject"/>) great work was brought down. <see cref="GameEvent.Def"/> is the building type.</summary>
    GreatWorkLost,
    /// <summary>
    /// The dark power under the Heartscar (see <see cref="World.AwakeningSystem"/>) will wake in
    /// <see cref="World.AwakeningSystem.WarnTicks"/> or less; (x, y, z) is the ground over its heart.
    /// </summary>
    AwakeningNear,
    /// <summary>A stage of the dark power's waking came (<see cref="GameEvent.Def"/>, from 1); (x, y, z) is the ground over its heart.</summary>
    AwakeningStage,
    /// <summary>
    /// An omen of the waking came (see <see cref="World.OmenSystem"/>): <see cref="GameEvent.Def"/> is the omen's
    /// index in the data, <see cref="GameEvent.Subject"/> its index in <see cref="World.OmenSystem.Past"/>,
    /// <see cref="GameEvent.Detail"/> its strength; (x, y, z) is where it is, or -1 for an eclipse.
    /// </summary>
    OmenCame,
    /// <summary>A brood of corrupted beasts (<see cref="GameEvent.Def"/> of them) rose out of the Heartscar at (x, y, z) and is coming for the player.</summary>
    BroodRising,
    /// <summary>
    /// A unit of the player's (<see cref="GameEvent.Subject"/>) came onto a toll town's ground and they could not pay
    /// the toll, or are at feud with it, so its guards fight it. <see cref="GameEvent.Def"/> is the city-state. Only
    /// when none of the player's units already owed that town.
    /// </summary>
    TollUnpaid,
    /// <summary>
    /// A rival (<see cref="GameEvent.Subject"/>) offers the player a truce (see <see cref="TruceSystem"/>); it stands
    /// for <see cref="GameEvent.Def"/> ticks.
    /// </summary>
    TruceOffered,
    /// <summary>The player and a rival (<see cref="GameEvent.Subject"/>) are at peace for <see cref="GameEvent.Def"/> ticks.</summary>
    TruceStarted,
    /// <summary>
    /// The truce with a rival (<see cref="GameEvent.Subject"/>) ends in <see cref="TruceSystem.WarnTicks"/>;
    /// <see cref="GameEvent.Def"/> is the player who broke it off, or -1 if its time is up.
    /// </summary>
    TruceEnding,
    /// <summary>The truce with a rival (<see cref="GameEvent.Subject"/>) is over; <see cref="GameEvent.Def"/> as for <see cref="TruceEnding"/>.</summary>
    TruceEnded,
    /// <summary>
    /// A rival (<see cref="GameEvent.Subject"/>) offers the player a trade deal (see <see cref="TradeDealSystem"/>); it
    /// stands for <see cref="GameEvent.Def"/> ticks.
    /// </summary>
    DealOffered,
    /// <summary>The player and a rival (<see cref="GameEvent.Subject"/>) are trade partners now.</summary>
    DealStarted,
    /// <summary>
    /// The trade deal with a rival (<see cref="GameEvent.Subject"/>) is over; <see cref="GameEvent.Def"/> is the player
    /// who ended it, or -1 if one of the two is out of the match.
    /// </summary>
    DealEnded,
    /// <summary>
    /// The player's prospector sounded the ground at (x, y, z) (see <see cref="Economy.EconomySystem.Sound"/>) and
    /// found <see cref="GameEvent.Def"/> blocks of ore, coal, gold and crystal they did not know of.
    /// </summary>
    Prospected,
    /// <summary>
    /// Lightning struck the player's building or units in a storm (see <see cref="World.LightningSystem"/>).
    /// <see cref="GameEvent.Subject"/> is the building or a unit struck, <see cref="GameEvent.Def"/> the building's
    /// type, or -1 for units.
    /// </summary>
    LightningStruck,
    /// <summary>
    /// A lost band joined the player (see <see cref="World.BandSystem"/>). <see cref="GameEvent.Subject"/> is the unit
    /// that talked it round, <see cref="GameEvent.Def"/> the band's index.
    /// </summary>
    BandJoined,
    /// <summary>
    /// The player cleared a monster's lair (see <see cref="Units.MonsterSystem"/>): its pack is gone, or its totem is
    /// down. (x, y, z) is the den, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the
    /// monster's unit type; what it paid is the lair's <see cref="Units.Lair.Spoils"/>.
    /// </summary>
    LairCleared,
    /// <summary>
    /// A lost band is willing to join the player but waits for room in their houses for all of it.
    /// <see cref="GameEvent.Def"/> is the band's index.
    /// </summary>
    BandNeedsRoom,
    /// <summary>
    /// Nothing is being researched and a tech is worth getting (see <see cref="Automation.AutomationSystem.Recommend"/>,
    /// issue #329). <see cref="GameEvent.Def"/> is the tech, <see cref="GameEvent.Subject"/> the
    /// <see cref="Economy.GovernorFocus"/> of the governor the recommendation follows (0 for none), and
    /// <see cref="GameEvent.Detail"/> what it leads to (see <see cref="EventLog.AdviceUnit"/> and
    /// <see cref="EventLog.AdviceBuilding"/>). (x, y, z) is the player's town hall.
    /// </summary>
    ResearchRecommended,
    /// <summary>
    /// A monster lair sent a raiding party at the player's storage (see <see cref="Units.MonsterSystem"/>, raids).
    /// (x, y, z) is the storage, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the monster's
    /// unit type and <see cref="GameEvent.Detail"/> how many raiders come.
    /// </summary>
    LairRaid,
    /// <summary>
    /// The player's boarders took an enemy boat (see BoatSystem.Grapple.cs). (x, y, z) is where it lies,
    /// <see cref="GameEvent.Subject"/> the boat, <see cref="GameEvent.Def"/> its unit type.
    /// </summary>
    BoatTaken,
    /// <summary>The player's boat was taken by enemy boarders. As <see cref="BoatTaken"/>.</summary>
    BoatLost,
    /// <summary>
    /// A roaming boss (see <see cref="Units.MonsterSystem"/>, rampages) set out for the player's town. (x, y, z) is the
    /// storage it is going for, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the monster's unit type.
    /// </summary>
    BossRampage,
    /// <summary>
    /// The player's units came upon something worth knowing for the first time (a scout report, see
    /// EventLog.Sightings.cs): <see cref="GameEvent.Detail"/> is its <see cref="Sighting"/> kind, (x, y, z) where it is,
    /// <see cref="GameEvent.Subject"/> its id (building, lair or town; the site's score for a town site) and
    /// <see cref="GameEvent.Def"/> its type (building type, monster unit type, city-state; -1 for a town site).
    /// </summary>
    Sighted,
    /// <summary>
    /// A city-state town posted an order (see <c>CityStateSystem.Orders.cs</c>). (x, y, z) is its market,
    /// <see cref="GameEvent.Subject"/> the town's id, <see cref="GameEvent.Def"/> its city-state's index.
    /// </summary>
    OrderPosted,
    /// <summary>A town's order was filled. As <see cref="OrderPosted"/>; <see cref="GameEvent.Detail"/> is the player who filled it.</summary>
    OrderFilled,
    /// <summary>A town's order ran out unfilled. As <see cref="OrderPosted"/>.</summary>
    OrderLapsed,
    /// <summary>
    /// The governor of the player's town hall sees enemies coming at the town that outmatch its defenders and calls for
    /// help (see AutomationSystem.TownDefence.cs). (x, y, z) is the nearest enemy, <see cref="GameEvent.Subject"/> the
    /// hall's id, <see cref="GameEvent.Def"/> the spare soldiers it sent for and <see cref="GameEvent.Detail"/> the
    /// enemy's weight in percent of the defenders' (0 with no defenders).
    /// </summary>
    TownNeedsHelp,
    /// <summary>
    /// A soldier of the player's rose to a veteran rank (see CombatSystem.Veterancy.cs). (x, y, z) is where it stands,
    /// <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> its new rank.
    /// </summary>
    UnitPromoted,
    /// <summary>
    /// Bandits lying in wait fell on the player's caravan or cart (see <see cref="Units.MonsterSystem"/>, bandits). (x, y, z)
    /// is where it was, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the bandits' unit type and
    /// <see cref="GameEvent.Detail"/> the caravan's or cart's unit type.
    /// </summary>
    Ambushed,
    /// <summary>
    /// The player's units spotted a party of bandits lying in wait by a road. (x, y, z) is where it lies,
    /// <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the bandits' unit type and
    /// <see cref="GameEvent.Detail"/> how many lie there.
    /// </summary>
    AmbushSpotted,
    /// <summary>
    /// A necromancer is raising the dead of a battlefield, and they will march on the player's town, or are setting out
    /// for it (see <see cref="Units.MonsterSystem"/>, necromancers). (x, y, z) is the battlefield, <see cref="GameEvent.Subject"/>
    /// the lair's id, <see cref="GameEvent.Def"/> the risen's unit type and <see cref="GameEvent.Detail"/> how many march
    /// (0 while they are still being raised).
    /// </summary>
    DeadRaised,
    /// <summary>
    /// Survival: wave <see cref="GameEvent.Def"/> is coming in <see cref="GameEvent.Detail"/> ticks from bearing
    /// <see cref="GameEvent.Subject"/> (see <see cref="World.SurvivalSystem.BearingNames"/>; -1 if it has nowhere to come
    /// from), out of the wild at (x, y, z).
    /// </summary>
    WaveComing,
    /// <summary>Survival: wave <see cref="GameEvent.Def"/> came out of the wild at (x, y, z) from bearing <see cref="GameEvent.Subject"/>, <see cref="GameEvent.Detail"/> monsters strong.</summary>
    WaveCame,
    /// <summary>Survival: wave <see cref="GameEvent.Def"/> (its wave in the data <see cref="GameEvent.Subject"/>) is beaten; the next comes in <see cref="GameEvent.Detail"/> ticks.</summary>
    WaveBeaten,
    /// <summary>Survival: after wave <see cref="GameEvent.Def"/> the player is dealt <see cref="GameEvent.Detail"/> boons to pick one from (see <see cref="World.SurvivalSystem.Offer"/>); <see cref="GameEvent.Subject"/> is 1 for rare ones.</summary>
    BoonOffered,
    /// <summary>Survival: the player took boon <see cref="GameEvent.Def"/> (its index in <see cref="Content.ContentDb.SurvivalBoons"/>), their <see cref="GameEvent.Detail"/>th.</summary>
    BoonTaken,
    /// <summary>
    /// The player's army training counters (see ArmySystem.Counter.cs) starts training a new kind to beat the enemy seen.
    /// (x, z) is where the army stands, <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> the unit
    /// type it trains and <see cref="GameEvent.Detail"/> the enemy role it beats (<see cref="Units.UnitRole"/>) times 1000
    /// plus how many of that role were seen.
    /// </summary>
    ArmyCounters,
    /// <summary>
    /// The player took a quest from its giver out in the wild (see <see cref="World.QuestSystem"/>). (x, y, z) is the
    /// giver, <see cref="GameEvent.Def"/> the quest's index.
    /// </summary>
    QuestTaken,
    /// <summary>
    /// The player finished a quest and has its reward. (x, y, z) is the giver, <see cref="GameEvent.Subject"/> the unit
    /// that brought a relic back (0 for none), <see cref="GameEvent.Def"/> the quest's index.
    /// </summary>
    QuestDone,
    /// <summary>
    /// A quest the player took is gone: another finished it, or it can no longer be done. (x, y, z) is the goal,
    /// <see cref="GameEvent.Subject"/> the player who ended it (-1 for nobody), <see cref="GameEvent.Def"/> the quest's index.
    /// </summary>
    QuestLost,
    /// <summary>
    /// The player's hero reached a new hero level (see <see cref="Units.HeroSystem"/>). (x, y, z) is where it stands,
    /// <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> its type and <see cref="GameEvent.Detail"/> the level.
    /// </summary>
    HeroLevelled,
    /// <summary>
    /// A warlord says his piece to the player (see MonsterSystem.Warlord.cs): he sets out to hunt them, runs, got away,
    /// comes back ready for their troops, is cornered, or falls. (x, y, z) is where he is, <see cref="GameEvent.Subject"/>
    /// the camp's id, <see cref="GameEvent.Def"/> the warlord's unit type and <see cref="GameEvent.Detail"/> the moment
    /// (<see cref="Units.WarlordMoment"/>) times 100 plus the line; <see cref="Units.MonsterSystem.TauntText"/> words it.
    /// </summary>
    WarlordTaunt,
    /// <summary>
    /// A battle the player fought in is over and they have its report (see <see cref="BattleReports"/>). (x, y, z) is the
    /// middle of its ground, <see cref="GameEvent.Subject"/> the report's number, <see cref="GameEvent.Def"/> how it went
    /// (<see cref="BattleOutcome"/>) and <see cref="GameEvent.Detail"/> the player's own units lost.
    /// </summary>
    BattleReported,
    /// <summary>
    /// A boss near the player's units was wounded and changed how it fights (see <c>CombatSystem.Bosses.cs</c>). (x, y, z)
    /// is where it stands, <see cref="GameEvent.Subject"/> its unit id, <see cref="GameEvent.Def"/> its unit type.
    /// </summary>
    BossWounded,
    /// <summary>
    /// A rival's leader (see <see cref="LeaderSystem"/>) says something to the player: <see cref="GameEvent.Subject"/> is the
    /// rival, <see cref="GameEvent.Def"/> the leader's index and <see cref="GameEvent.Detail"/> the line's (see
    /// <see cref="Content.LeaderDef.Lines"/>); (x, y, z) is the rival's town hall, or 0s with none.
    /// </summary>
    LeaderSays,
    /// <summary>
    /// The ground rumbles under the player's town: burrowing raiders (see <see cref="Units.MonsterSystem"/>, burrowers) are
    /// tunnelling close under it. (x, y, z) is the storage they are coming for, <see cref="GameEvent.Subject"/> the lair's
    /// id, <see cref="GameEvent.Def"/> the monster's unit type and <see cref="GameEvent.Detail"/> how many come.
    /// </summary>
    Rumbling,
    /// <summary>
    /// A burrowing monster burst up out of the ground among the player's units or buildings. (x, y, z) is where,
    /// <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the monster's unit type and
    /// <see cref="GameEvent.Detail"/> how many of the player's units it threw down.
    /// </summary>
    BurstUp,
    /// <summary>
    /// One of the player's listening posts heard a burrowing monster and drove it up out of the ground, dazed. (x, y, z) is
    /// where it came up, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the monster's unit type.
    /// </summary>
    DrivenUp,
    /// <summary>
    /// News of the player's army setting an ambush (see Units/ArmySystem.Ambush.cs). (x, z) is its trap,
    /// <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> what happened (<see cref="Units.ArmyAmbushNews"/>)
    /// and <see cref="GameEvent.Detail"/> how many enemies were in the trap.
    /// </summary>
    ArmyAmbush,
    /// <summary>
    /// The player's units found an enemy army lying in wait in cover. (x, y, z) is the unit that found it,
    /// <see cref="GameEvent.Subject"/> the army's owner, <see cref="GameEvent.Detail"/> how many lay there.
    /// </summary>
    ArmyAmbushFound,
    /// <summary>Story missions: stage <see cref="GameEvent.Def"/> of the mission starts, its place (a reach stage's) at (x, y, z) or -1.</summary>
    MissionStage,
    /// <summary>Story missions: stage <see cref="GameEvent.Def"/> is done.</summary>
    MissionStageDone,
    /// <summary>Story missions: line <see cref="GameEvent.Detail"/> of stage <see cref="GameEvent.Def"/>'s story (-1: of the mission's victory) is told.</summary>
    MissionLine,
    /// <summary>Story missions: force <see cref="GameEvent.Subject"/> of stage <see cref="GameEvent.Def"/> came out at (x, y, z), <see cref="GameEvent.Detail"/> monsters strong.</summary>
    MissionForce,
    /// <summary>Story missions: the mission is lost (<see cref="GameEvent.Def"/> is the <see cref="World.MissionLoss"/>).</summary>
    MissionLost,
    /// <summary>
    /// The player's general (see Units/ArmySystem.General.cs) says what it is doing now: an attack, a pull back, a change of
    /// approach, help sent home, a town taken, an army the player took over. (x, z) is the place it is about,
    /// <see cref="GameEvent.Subject"/> the army it names (or 0), <see cref="GameEvent.Def"/> the news
    /// (<see cref="Units.GeneralNote"/>); <see cref="Units.ArmySystem.NewsText"/> words it.
    /// </summary>
    GeneralNews,
    /// <summary>
    /// World events (see <see cref="World.WorldEventSystem"/>): event <see cref="GameEvent.Subject"/> (its index in
    /// <see cref="World.WorldEventSystem.Past"/>), of <see cref="GameEvent.Def"/> in the data, comes in
    /// <see cref="GameEvent.Detail"/> seconds, at (x, y, z) or -1 for one that is everywhere.
    /// </summary>
    WorldEventComing,
    /// <summary>World events: event <see cref="GameEvent.Subject"/> of <see cref="GameEvent.Def"/> has come, at (x, y, z) or -1.</summary>
    WorldEventBegan,
    /// <summary>World events: event <see cref="GameEvent.Subject"/> of <see cref="GameEvent.Def"/> is over.</summary>
    WorldEventEnded,
    /// <summary>
    /// A locust swarm (see <see cref="World.WorldEventSystem"/>) turned toward one of the player's fields: (x, y, z) is where
    /// the field, <see cref="GameEvent.Subject"/> the event's index, <see cref="GameEvent.Def"/> its kind of event and
    /// <see cref="GameEvent.Detail"/> the field (building id).
    /// </summary>
    LocustsHeading,
    /// <summary>A locust swarm stripped one of the player's fields bare: as <see cref="LocustsHeading"/>.</summary>
    FieldStripped,
    /// <summary>
    /// A faction's power is coming down at (x, y, z) (<see cref="Units.PowerSystem"/>): <see cref="GameEvent.Subject"/> is the
    /// player who called it (the player told may be that one), <see cref="GameEvent.Def"/> its <see cref="Content.PowerKind"/>,
    /// <see cref="GameEvent.Detail"/> the ticks before it lands.
    /// </summary>
    PowerComing,
    /// <summary>
    /// The player's power landed at (x, y, z): <see cref="GameEvent.Def"/> its kind, <see cref="GameEvent.Detail"/> what it
    /// did (see <see cref="Units.PowerSystem.Call.Count"/>), or -1 if it found nothing to work on and its charge came back.
    /// </summary>
    PowerLanded,
    /// <summary>The player's Hour of Legends banner at (x, y, z) was torn down by the enemy.</summary>
    PowerEnded,
    /// <summary>
    /// The player learned where a sealed vault lies in the deep caves (see <see cref="World.RuinSystem.Vaults"/>): one of
    /// their units underground came near it, or (<see cref="GameEvent.Detail"/> 1) the writing in an old ruin they searched
    /// told of it. (x, y, z) is the vault's floor, <see cref="GameEvent.Def"/> its index in <see cref="World.RuinSystem.Ruins"/>.
    /// </summary>
    VaultFound,
    /// <summary>
    /// The player saw one of their workers walking in from the wilds that they never trained: a skinchanger in disguise
    /// (see <c>Units/MonsterSystem.Skinchangers.cs</c>). (x, y, z) is where it was seen, <see cref="GameEvent.Subject"/> the
    /// lair's id, <see cref="GameEvent.Def"/> the monster's unit type.
    /// </summary>
    StrangerSeen,
    /// <summary>
    /// Mischief in the player's town by someone who looked like one of their workers (a skinchanger in disguise). (x, y, z)
    /// is the building, <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> the monster's unit type and
    /// <see cref="GameEvent.Detail"/> what was done (<see cref="Units.MischiefKind"/>).
    /// </summary>
    Mischief,
    /// <summary>
    /// A skinchanger posing as one of the player's workers was unmasked. (x, y, z) is where, <see cref="GameEvent.Subject"/>
    /// the lair's id, <see cref="GameEvent.Def"/> the monster's unit type and <see cref="GameEvent.Detail"/> how: 0 watched
    /// too long by a soldier, 1 caught in the act, 2 struck.
    /// </summary>
    Unmasked,
    /// <summary>
    /// A town of the player's earned, grew or lost its speciality (see EconomySystem.Specialities.cs). (x, y, z) is its
    /// hall, <see cref="GameEvent.Subject"/> the hall's id, <see cref="GameEvent.Def"/> the speciality
    /// (<see cref="Economy.Speciality"/>) and <see cref="GameEvent.Detail"/> its rank now (0: lost).
    /// </summary>
    TownSpeciality,
    /// <summary>
    /// A dragon is about to wake and set out (see MonsterSystem.Dragon.cs): every player with a storage is told.
    /// (x, y, z) is its den, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the monster's unit
    /// type and <see cref="GameEvent.Detail"/> the seconds until it sets out.
    /// </summary>
    DragonStirs,
    /// <summary>
    /// A player's worker stole from a sleeping dragon's hoard and woke it. As <see cref="DragonStirs"/>, with
    /// <see cref="GameEvent.Detail"/> the thief (a player), who is the one it comes for.
    /// </summary>
    DragonRobbed,
    /// <summary>
    /// A dragon was brought down out of the air near the player's units (see CombatSystem.Dragon.cs): (x, y, z) is where,
    /// <see cref="GameEvent.Subject"/> its unit id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> the seconds it is held down.
    /// </summary>
    DragonGrounded,
    /// <summary>
    /// The player's side learned something from its battles (see Units/ArmySystem.Lessons.cs). (x, y, z) is where,
    /// <see cref="GameEvent.Subject"/> the rival it is about, <see cref="GameEvent.Def"/> what (<see cref="Units.ArmyLesson"/>)
    /// and <see cref="GameEvent.Detail"/> for a trap the times met there, for a way in the side (<see cref="Units.ArmySystem.Approach"/>),
    /// for a bane the role (<see cref="Units.UnitRole"/>).
    /// </summary>
    ArmyLearned,
    /// <summary>
    /// The player hired a mercenary company (see <see cref="Units.MercenarySystem"/>). (x, y, z) is its camp,
    /// <see cref="GameEvent.Def"/> its index, <see cref="GameEvent.Detail"/> 1 for a contract run on, 0 for a new one.
    /// </summary>
    CompanyHired,
    /// <summary>A rival bought the player's mercenary company away. <see cref="GameEvent.Subject"/> is the rival.</summary>
    CompanyLost,
    /// <summary>The player's mercenary company's contract runs out soon (<see cref="Units.MercenarySystem.WarnTicks"/>).</summary>
    ContractEnding,
    /// <summary>The player's mercenary company left, its contract run out.</summary>
    CompanyLeft,
    /// <summary>
    /// The player's mercenary company, unpaid, turned on them and raids their town. (x, y, z) is the building it goes for,
    /// <see cref="GameEvent.Subject"/> its id.
    /// </summary>
    CompanyRaids,
    /// <summary>The captain of the player's mercenary company fell: it broke and goes home.</summary>
    CompanyBroken,
    /// <summary>
    /// An ally (<see cref="GameEvent.Subject"/>) calls on the player (see <see cref="AllianceSystem"/>): <see cref="GameEvent.Def"/>
    /// is what they ask (<see cref="AllyCallKind"/>), <see cref="GameEvent.Detail"/> the call's id; (x, z) is the spot, or for
    /// goods the good (x) and how many (z), with y -1.
    /// </summary>
    AllyCalled,
    /// <summary>
    /// An ally (<see cref="GameEvent.Subject"/>) answered the player's call: <see cref="GameEvent.Def"/> is the call's kind
    /// (<see cref="AllyCallKind"/>) times 256 plus the reason (<see cref="AllyReason"/>), plus 65536 for yes;
    /// <see cref="GameEvent.Detail"/> the ally leader's line said with it, or -1; (x, z) the call's spot.
    /// </summary>
    AllyAnswered,
    /// <summary>
    /// An ally (<see cref="GameEvent.Subject"/>) gave the player goods: <see cref="GameEvent.Def"/> the good
    /// (<see cref="Economy.Good"/>), <see cref="GameEvent.Detail"/> how many; (x, y, z) the storage they went into.
    /// </summary>
    GiftReceived,
    /// <summary>
    /// A colossus came into the world (see <c>CombatSystem.Colossi.cs</c>); every player is told. (x, y, z) is where it
    /// stands, <see cref="GameEvent.Subject"/> its unit id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> its owner.
    /// </summary>
    ColossusComes,
    /// <summary>
    /// A colossus fell (see <c>CombatSystem.Colossi.cs</c>); every player is told. (x, y, z) is where it fell,
    /// <see cref="GameEvent.Subject"/> its unit id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> its owner.
    /// </summary>
    ColossusFalls,
    /// <summary>
    /// The player's hero and an enemy hero began a duel (see <c>Units/CombatSystem.Duels.cs</c>). (x, y, z) is the ring,
    /// <see cref="GameEvent.Subject"/> the player's hero's id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> the enemy hero's unit type.
    /// </summary>
    DuelBegun,
    /// <summary>
    /// A duel was refused: <see cref="GameEvent.Detail"/> is the other hero's unit type plus 10000 if the player's hero
    /// (<see cref="GameEvent.Subject"/>, of type <see cref="GameEvent.Def"/>) was the one that refused.
    /// </summary>
    DuelRefused,
    /// <summary>
    /// A duel of the player's hero ended: <see cref="GameEvent.Detail"/> is the other hero's unit type plus 10000 times the
    /// outcome for the player: 0 won by a fall, 1 lost by a fall, 2 drawn, 3 won by a yield, 4 lost by a yield.
    /// </summary>
    DuelEnded,
    /// <summary>
    /// The kraken is about to wake in its deep (see <c>Units/MonsterSystem.Kraken.cs</c>): every player with a boat or a dock
    /// is told. (x, y, z) is its deep, <see cref="GameEvent.Subject"/> its unit id, <see cref="GameEvent.Def"/> its unit type
    /// and <see cref="GameEvent.Detail"/> the seconds until it hunts.
    /// </summary>
    KrakenStirs,
    /// <summary>
    /// The kraken is hunting one of the player's boats under the water. (x, y, z) is the boat, <see cref="GameEvent.Subject"/>
    /// the boat's id, <see cref="GameEvent.Def"/> the kraken's unit type and <see cref="GameEvent.Detail"/> the boat's unit type.
    /// </summary>
    KrakenHunts,
    /// <summary>
    /// The kraken's arms broke the surface round one of the player's boats: it has <see cref="GameEvent.Detail"/> tenths of a
    /// second to get out of the ring. As <see cref="KrakenHunts"/> otherwise, (x, y, z) the ring's middle.
    /// </summary>
    KrakenRises,
    /// <summary>The kraken gripped one of the player's boats: <see cref="GameEvent.Detail"/> is the seconds before it drags it under.</summary>
    KrakenGrips,
    /// <summary>The kraken dragged one of the player's boats under, and whoever was aboard: <see cref="GameEvent.Detail"/> is the boat's unit type.</summary>
    KrakenDragsDown,
    /// <summary>
    /// The kraken let go and dived (players with units near are told): <see cref="GameEvent.Detail"/> 0 beaten off by the
    /// damage dealt it, 1 missed its prey, 2 hurt too badly and going home to heal.
    /// </summary>
    KrakenBeatenOff,
    /// <summary>
    /// One of the player's workers won a wild beast over with food (Friends of the wood): <see cref="GameEvent.Subject"/> is
    /// the beast, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> the worker (an id).
    /// </summary>
    BeastBefriended,
    /// <summary>
    /// A witch coven has begun brewing a curse on the player (see <c>Units/MonsterSystem.Covens.cs</c>), told wherever the
    /// coven is: (x, y, z) is its cauldron, <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the
    /// witches' unit type, <see cref="GameEvent.Detail"/> 1 if the curse is for an army, 0 for a town.
    /// </summary>
    CurseBrewing,
    /// <summary>
    /// A witch coven's curse has landed on the player: (x, y, z) is where (the army's middle, or the cursed storage),
    /// <see cref="GameEvent.Subject"/> the lair's id, <see cref="GameEvent.Def"/> the witches' unit type,
    /// <see cref="GameEvent.Detail"/> how many units it hexed on an army, or -1 on a town.
    /// </summary>
    CurseLanded,
    /// <summary>The ritual of a witch coven brewing a curse on the player was broken: (x, y, z) is its cauldron, as for <see cref="CurseBrewing"/>.</summary>
    CurseBroken,
    /// <summary>A witch coven that cursed the player is slain, and its curses lift: (x, y, z) is its cauldron, as for <see cref="CurseBrewing"/>.</summary>
    CurseLifted,
    /// <summary>
    /// One of the player's soldiers threw down its weapon and gave up (see <c>Units/PrisonerSystem.cs</c>): (x, y, z) where,
    /// <see cref="GameEvent.Subject"/> the unit, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> its captor.
    /// The prisoner events below are the same, <see cref="GameEvent.Detail"/> being the other side.
    /// </summary>
    SoldierCaptured,
    /// <summary>An enemy soldier gave up to the player's units: their prisoner now.</summary>
    PrisonerTaken,
    /// <summary>A prisoner was freed by its own side's soldiers (told to both sides).</summary>
    PrisonerRescued,
    /// <summary>A prisoner went home, its ransom paid (told to both sides).</summary>
    PrisonerRansomed,
    /// <summary>A prisoner was let go, or freed because its captor has no town hall left (told to both sides).</summary>
    PrisonerReleased,
    /// <summary>A prisoner of the player's was won over: it fights for them now.</summary>
    PrisonerWonOver,
    /// <summary>One of the player's soldiers held prisoner was won over by its captor.</summary>
    PrisonerTurned,
    /// <summary>
    /// One of the player's armies fights a rival the way an earlier lesson taught (see Units/ArmySystem.Learning.cs), told
    /// once for each rival and lesson. (x, z) is where the army stands, <see cref="GameEvent.Subject"/> the army's id,
    /// <see cref="GameEvent.Def"/> the rival, <see cref="GameEvent.Detail"/> the kind of the rival's troops it is about
    /// (<see cref="Units.UnitRole"/>) times 1000 plus how many of the player's soldiers that kind killed (remembered, fading).
    /// </summary>
    ArmyUsesLesson,
    /// <summary>
    /// The player's unit woke the restless dead of a haunted ruin (see <c>World/RuinSystem.Haunts.cs</c>): (x, y, z) is the
    /// ruin's floor, <see cref="GameEvent.Def"/> its index in <see cref="World.RuinSystem.Ruins"/>.
    /// </summary>
    HauntWoken,
    /// <summary>
    /// The player's units lit one of a haunted ruin's wardfires: (x, y, z) is the wardfire, <see cref="GameEvent.Def"/> the
    /// ruin's index, <see cref="GameEvent.Subject"/> the wardfire's, <see cref="GameEvent.Detail"/> how many of them burn now.
    /// </summary>
    WardfireLit,
    /// <summary>
    /// One of the player's armies gave up its way into a walled town and took up another (see <c>Units/ArmySystem.Approach.cs</c>):
    /// (x, z) is where the army stands, <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> the new way
    /// (<see cref="Units.SiegeApproach"/>), <see cref="GameEvent.Detail"/> the way given up times 256 plus why (<see cref="Units.SiegeWhy"/>).
    /// </summary>
    ArmySiegeChange,
    /// <summary>
    /// An ooze swallowed one of the player's units (see <c>Units/CombatSystem.Oozes.cs</c>): (x, y, z) is where,
    /// <see cref="GameEvent.Subject"/> the swallowed unit's id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> the ooze's id.
    /// </summary>
    Swallowed,
    /// <summary>
    /// One of the player's units swallowed by an ooze fell out alive when the ooze was killed: (x, y, z) is where,
    /// <see cref="GameEvent.Subject"/> its id and <see cref="GameEvent.Def"/> its unit type.
    /// </summary>
    SwallowedFreed,
    /// <summary>
    /// One of the player's armies that fell back to regroup goes back in (see <c>Units/ArmySystem.Sense.cs</c>, issue #650):
    /// (x, z) is where it stands, <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> why
    /// (<see cref="Units.BackInWhy"/>) and <see cref="GameEvent.Detail"/> its weight in percent of the enemy it fled.
    /// </summary>
    ArmyBackIn,
    /// <summary>
    /// One of the player's armies, a stronger enemy coming at it, drew back onto good ground to meet them there (see
    /// <c>Units/ArmySystem.Terrain.cs</c>): (x, z) is the ground, <see cref="GameEvent.Subject"/> the army's id,
    /// <see cref="GameEvent.Def"/> what makes it good (<see cref="Units.GroundWhy"/>).
    /// </summary>
    ArmyGround,
    /// <summary>
    /// One of the player's armies calls for help (see <c>Units/ArmySystem.Rescue.cs</c>): (x, z) is where it stands,
    /// <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> why (<see cref="Units.CallWhy"/>) times 16 plus
    /// the answer (<see cref="Units.CallAnswer"/>), and <see cref="GameEvent.Detail"/>, when armies are coming, the first to get
    /// there (its id) times 10000, plus how many are coming (up to 9) times 1000, plus when it gets there (seconds, up to 999).
    /// </summary>
    ArmyCallsHelp,
    /// <summary>
    /// One of the player's armies come to a rescue falls on the enemy from the flank or rear: (x, z) is the enemy's middle,
    /// <see cref="GameEvent.Subject"/> the rescuer's id, <see cref="GameEvent.Def"/> the side (<see cref="Units.FlankSide"/>),
    /// <see cref="GameEvent.Detail"/> the army it came for.
    /// </summary>
    ArmyFlankStrike,
    /// <summary>
    /// One of the player's armies was saved: the enemy round it is beaten off and its rescuer goes back to its goal. (x, z) is
    /// where the rescuer stands, <see cref="GameEvent.Subject"/> the army saved, <see cref="GameEvent.Def"/> the rescuer,
    /// <see cref="GameEvent.Detail"/> the side it came from (<see cref="Units.FlankSide"/>).
    /// </summary>
    ArmyRescued,
    /// <summary>
    /// A bounty was posted on a wild monster (see <c>Units/BountySystem.cs</c>); every player is told. (x, y, z) is where it
    /// was, <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> the gold.
    /// </summary>
    BountyPosted,
    /// <summary>
    /// A bounty was claimed; every player is told. (x, y, z) is where the monster fell, <see cref="GameEvent.Def"/> its unit
    /// type, <see cref="GameEvent.Subject"/> the gold and <see cref="GameEvent.Detail"/> the player who claimed it.
    /// </summary>
    BountyClaimed,
    /// <summary>
    /// A bounty was withdrawn, nobody having claimed it (the monster died to the wild, left, or a richer bounty took its
    /// place); every player is told. (x, y, z) is where it was last seen, <see cref="GameEvent.Subject"/> its id,
    /// <see cref="GameEvent.Def"/> its unit type.
    /// </summary>
    BountyWithdrawn,
    /// <summary>
    /// A big wild monster lived through a fight with the players and became a nemesis, or rose a rank (see
    /// <c>Units/NemesisSystem.cs</c>); every player is told. (x, y, z) is where it was, <see cref="GameEvent.Subject"/> its
    /// id, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> its rank times 16, plus twice the player
    /// it bears the grudge against, plus 1 if it rose (0 if it was at its highest rank already).
    /// </summary>
    NemesisRose,
    /// <summary>
    /// A nemesis set out for the player it bears a grudge against; that player is told. (x, y, z) is the storage it goes for,
    /// <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> its unit type, <see cref="GameEvent.Detail"/> its rank.
    /// </summary>
    NemesisVendetta,
    /// <summary>
    /// The player's units opened a treasure chest out in the wilds (see <c>Units/MonsterSystem.Mimics.cs</c>): (x, y, z) is the
    /// chest, <see cref="GameEvent.Subject"/> the unit (id) that opened it, <see cref="GameEvent.Def"/> the chest's index in
    /// <see cref="Units.MonsterSystem.Chests"/>.
    /// </summary>
    ChestOpened,
    /// <summary>
    /// A chest the player's unit went to open was a mimic, and it bit: (x, y, z) is where, <see cref="GameEvent.Subject"/> the
    /// unit (id) it bit, <see cref="GameEvent.Def"/> the chest's index.
    /// </summary>
    MimicSprung,
    /// <summary>
    /// The player's units looked a chest over and saw it breathe: a mimic. (x, y, z) is the chest, <see cref="GameEvent.Subject"/>
    /// the unit (id) that saw it, <see cref="GameEvent.Def"/> the chest's index.
    /// </summary>
    MimicSpotted,
    /// <summary>
    /// The player's units killed a mimic, and its hoard went into their storage: (x, y, z) is where it fell,
    /// <see cref="GameEvent.Def"/> the chest's index.
    /// </summary>
    MimicSlain,
    /// <summary>
    /// A storm, a gale or a fog is coming (see <see cref="Conditions.WarnTicks"/>): <see cref="GameEvent.Def"/> is the
    /// <see cref="Weather"/>, <see cref="GameEvent.Detail"/> the quarter a gale blows from (<see cref="Conditions.WindFrom"/>),
    /// <see cref="GameEvent.Subject"/> the ticks until it comes. It has no place: (x, y, z) are -1.
    /// </summary>
    WeatherComing,
    /// <summary>
    /// A rival who sees a fight hears the enemy's horn: an army of theirs sets out to its relief (see
    /// <c>Units/ArmySystem.Relief.cs</c>). (x, z) is the fight, <see cref="GameEvent.Subject"/> the relief army's id,
    /// <see cref="GameEvent.Def"/> the player it belongs to.
    /// </summary>
    EnemyReliefHorn,
    /// <summary>
    /// A rival first sees an enemy relief on its way to a fight: (x, z) is where the relief is, <see cref="GameEvent.Subject"/>
    /// its army's id, <see cref="GameEvent.Def"/> the player it belongs to, <see cref="GameEvent.Detail"/> the fight it makes for
    /// (column X times 4096 plus Z).
    /// </summary>
    EnemyReliefSighted,
    /// <summary>
    /// An enemy relief falls on a fight a rival sees from the flank or rear: (x, z) is where it strikes,
    /// <see cref="GameEvent.Subject"/> its army's id, <see cref="GameEvent.Def"/> the side (<see cref="Units.FlankSide"/>),
    /// <see cref="GameEvent.Detail"/> the player it belongs to.
    /// </summary>
    EnemyFlankStrike,
    /// <summary>
    /// The player's army (<see cref="GameEvent.Subject"/>) on the march chose what to do about a toll town on its way:
    /// <see cref="GameEvent.Def"/> is the city-state, <see cref="GameEvent.Detail"/> the choice (<see cref="Units.TollChoice"/>)
    /// times 100000 plus the whole toll in gold (see <c>ArmySystem.Tolls.cs</c>).
    /// </summary>
    ArmyToll,
    /// <summary>
    /// The player's army's reserve (see <c>ArmySystem.Reserve.cs</c>) sets out round the enemy or falls on them: (x, z) is the
    /// enemy's middle, <see cref="GameEvent.Subject"/> the army's id, <see cref="GameEvent.Def"/> what happened
    /// (<see cref="Units.ReserveNews"/>) times 16 plus the side (<see cref="Units.FlankSide"/>), <see cref="GameEvent.Detail"/>
    /// how many soldiers the reserve has.
    /// </summary>
    ArmyReserve,
    /// <summary>
    /// A basilisk has fixed its stare on the player's unit (see <c>Units/CombatSystem.Gaze.cs</c>): (x, y, z) is the unit,
    /// <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> the basilisk's unit type.
    /// </summary>
    BasiliskStare,
    /// <summary>The player's unit was turned to stone by a basilisk: (x, y, z) is the statue, <see cref="GameEvent.Subject"/> its id, <see cref="GameEvent.Def"/> its unit type.</summary>
    TurnedToStone,
    /// <summary>One of the player's statues was left too long and crumbled: (x, y, z) is where, <see cref="GameEvent.Def"/> its unit type.</summary>
    StatueCrumbled,
    /// A den the player knows of keeps their automatic workers from the only woods in reach (see
    /// AutomationSystem.GovernorWood.cs): told once per den, while a governed town of theirs is short of wood. (x, y, z) is
    /// the den, <see cref="GameEvent.Subject"/> the lair's id and <see cref="GameEvent.Def"/> the monster's unit type.
    /// </summary>
    DenBlocksWood,
    /// <summary>
    /// The player hears a mine gallery being dug under a wall (see <see cref="Economy.Gallery"/>): a unit or listening post of
    /// theirs is near enough to hear the diggers. (x, y, z) is where the wall would come down, <see cref="GameEvent.Subject"/>
    /// the gallery's id and <see cref="GameEvent.Def"/> its owner.
    /// </summary>
    GalleryHeard,
    /// <summary>
    /// A mine gallery's props were set alight: to its owner, and to the wall's owner (smoke pours from the ground). Same
    /// fields as <see cref="GalleryHeard"/>; <see cref="GameEvent.Detail"/> is the seconds until it gives way.
    /// </summary>
    GalleryFired,
    /// <summary>
    /// A mine gallery came to an end: told to its owner, and to the wall's owner. Same fields as <see cref="GalleryHeard"/>;
    /// <see cref="GameEvent.Detail"/> is how (<see cref="Economy.GalleryEnd"/>).
    /// </summary>
    GalleryEnded,
    /// <summary>
    /// A flyer snatched one of the player's soldiers up into the air (see <c>Units/CombatSystem.Talons.cs</c>): (x, y, z) is
    /// where, <see cref="GameEvent.Subject"/> the soldier's id, <see cref="GameEvent.Def"/> its unit type and
    /// <see cref="GameEvent.Detail"/> the flyer's unit type.
    /// </summary>
    Snatched,
    /// <summary>
    /// A grand spell is being channelled at (x, y, z) (<see cref="Units.GrandSpellSystem"/>): <see cref="GameEvent.Subject"/> is the
    /// player whose caster works it (the player told may be that one), <see cref="GameEvent.Def"/> its
    /// <see cref="Content.GrandSpellKind"/>, <see cref="GameEvent.Detail"/> the ticks before it lands.
    /// </summary>
    GrandSpellComing,
    /// <summary>
    /// The player's grand spell landed at (x, y, z): <see cref="GameEvent.Def"/> its kind, <see cref="GameEvent.Detail"/> what it
    /// did (see <see cref="Units.GrandSpellSystem.Ritual.Count"/>).
    /// </summary>
    GrandSpellLanded,
    /// <summary>
    /// A grand spell at (x, y, z) was broken before it landed: its caster was struck down, put to sleep, frozen, routed or
    /// ordered away. <see cref="GameEvent.Subject"/> is the player whose spell it was, <see cref="GameEvent.Def"/> its kind.
    /// </summary>
    GrandSpellBroken,
}

/// <summary>What a <see cref="GameEventKind.Sighted"/> scout report found.</summary>
public enum Sighting
{
    /// <summary>A rival's town hall.</summary>
    EnemyTown,
    /// <summary>A monster lair.</summary>
    Lair,
    /// <summary>A roaming boss's lair (the hydra's).</summary>
    BossLair,
    /// <summary>A city-state town.</summary>
    CityState,
    /// <summary>A good place for a new town (see <see cref="Automation.TownSites"/>), found by exploring scouts.</summary>
    TownSite,
}

/// <summary>
/// Something that happened in the simulation that a player should hear about. <see cref="Player"/> is the
/// player it is for; (X, Y, Z) is where it happened. <see cref="Subject"/> is the unit or building id
/// (0 for research), <see cref="Def"/> the unit, building or tech definition index. <see cref="Detail"/> is more
/// for some kinds (-1 if none).
/// </summary>
public readonly record struct GameEvent(long Seq, long Tick, int Player, GameEventKind Kind, int X, int Y, int Z, int Subject, int Def, int Detail = -1);

/// <summary>
/// The events of the last while, for alerts: under attack, buildings finished, research done, units trained
/// and town halls lost or taken. The systems report them as they happen; the log keeps the newest
/// <see cref="Capacity"/>, each with a sequence number that only grows, so a reader asks for those after
/// the last one it saw. Nothing in the simulation reads the log, so it is not part of the state hash, but
/// it is filled deterministically like everything else.
///
/// Under attack events for one player are throttled by place: none within <see cref="AttackRadius"/>
/// columns of the last one there for <see cref="AttackRepeatTicks"/>. Town halls are watched at the end of
/// every tick: one that is gone or has changed hands tells its old owner, and the player who took it (or
/// last hit it).
/// </summary>
public sealed partial class EventLog
{
    public const int Capacity = 256;
    /// <summary>Columns: an attack this close to a recent one is the same fight.</summary>
    public const int AttackRadius = 16;
    /// <summary>Ticks before an attack in the same place is reported again.</summary>
    public const int AttackRepeatTicks = 5 * Simulation.TicksPerSecond;

    private readonly Simulation _sim;
    private readonly List<GameEvent> _events = new();
    private long _nextSeq = 1;
    // The latest under attack event in each place, per player: (x, z, tick).
    private readonly List<(int Player, int X, int Z, long Tick)> _attacks = new();
    // Active town halls at the end of the last tick, by id: owner and place.
    private readonly SortedDictionary<int, (int Owner, int X, int Y, int Z, int Def)> _halls = new();
    // The player who last hit, captured or burned each building, by building id.
    private readonly SortedDictionary<int, int> _lastAttacker = new();

    public EventLog(Simulation sim)
    {
        _sim = sim;
    }

    /// <summary>The kept events, oldest first.</summary>
    public IReadOnlyList<GameEvent> All => _events;

    /// <summary>The sequence number the next event will get (one more than the last one's).</summary>
    public long NextSeq => _nextSeq;

    /// <summary>The kept events with a sequence number above <paramref name="seq"/>, oldest first.</summary>
    public List<GameEvent> After(long seq, int player = -1)
    {
        var result = new List<GameEvent>();
        foreach (var e in _events)
            if (e.Seq > seq && (player < 0 || e.Player == player)) result.Add(e);
        return result;
    }

    private void Add(int player, GameEventKind kind, int x, int y, int z, int subject, int def, int detail = -1)
    {
        if (player < 0 || player >= Simulation.WildPlayer) return;
        _events.Add(new GameEvent(_nextSeq++, _sim.Tick, player, kind, x, y, z, subject, def, detail));
        if (_events.Count > Capacity) _events.RemoveRange(0, _events.Count - Capacity);
    }

    /// <summary>Weather <paramref name="w"/> comes in <paramref name="ticks"/> (a gale from quarter <paramref name="wind"/>): every player is told.</summary>
    internal void WeatherComing(Weather w, int wind, long ticks)
    {
        for (int p = 0; p < Simulation.WildPlayer; p++)
            Add(p, GameEventKind.WeatherComing, -1, -1, -1, (int)Math.Min(ticks, int.MaxValue), (int)w, wind);
    }

    /// <summary>A prisoner event (see <see cref="GameEventKind.SoldierCaptured"/>) for the player.</summary>
    internal void Prisoner(int player, GameEventKind kind, int x, int y, int z, int unit, int def, int other) =>
        Add(player, kind, x, y, z, unit, def, other);

    /// <summary>Colossus i (an index) came into the world, or fell (<paramref name="fell"/>): every player is told.</summary>
    internal void Colossus(int i, bool fell)
    {
        var u = _sim.Units;
        for (int p = 0; p < Simulation.WildPlayer; p++)
            Add(p, fell ? GameEventKind.ColossusFalls : GameEventKind.ColossusComes, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(),
                u.Id[i], u.Def[i], u.Owner[i]);
    }

    /// <summary>Boss i (an index) was wounded near the player's units.</summary>
    internal void BossWounded(int player, int i)
    {
        var u = _sim.Units;
        Add(player, GameEventKind.BossWounded, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), u.Id[i], u.Def[i]);
    }

    /// <summary>Player <paramref name="speaker"/>'s leader says line <paramref name="line"/> to <paramref name="player"/>.</summary>
    internal void AllyCalled(int player, AllyCall c)
    {
        if (c.Kind == AllyCallKind.Goods) Add(player, GameEventKind.AllyCalled, (int)c.Good, -1, c.Amount, c.From, (int)c.Kind, c.Id);
        else Add(player, GameEventKind.AllyCalled, c.X, _sim.World.SurfaceHeight(c.X, c.Z), c.Z, c.From, (int)c.Kind, c.Id);
    }

    internal void AllyAnswered(AllyCall c, int line) =>
        Add(c.From, GameEventKind.AllyAnswered, c.X, c.Kind == AllyCallKind.Goods ? -1 : _sim.World.SurfaceHeight(c.X, c.Z), c.Z, c.To,
            (int)c.Kind * 256 + (int)c.Reason + (c.Yes ? 65536 : 0), line);

    internal void GiftReceived(int player, int from, Economy.Good good, int amount, Economy.Building store) =>
        Add(player, GameEventKind.GiftReceived, (store.X + store.MaxX) / 2, store.Y, (store.Z + store.MaxZ) / 2, from, (int)good, amount);

    internal void LeaderSays(int player, int speaker, int leader, int line)
    {
        var hall = _sim.Economy.TownHall(speaker);
        Add(player, GameEventKind.LeaderSays, hall != null ? hall.X : 0, hall != null ? hall.Y : 0, hall != null ? hall.Z : 0, speaker, leader, line);
    }

    /// <summary>Unit i (an index) of the player's rose to <paramref name="rank"/>.</summary>
    internal void HeroLevelled(int i, int level)
    {
        var u = _sim.Units;
        Add(u.Owner[i], GameEventKind.HeroLevelled, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), u.Id[i], u.Def[i], level);
    }

    internal void DuelBegun(int player, Fix64 x, int y, Fix64 z, int hero, int def, int foeDef) =>
        Add(player, GameEventKind.DuelBegun, x.FloorToInt(), y, z.FloorToInt(), hero, def, foeDef);

    internal void DuelRefused(int player, Fix64 x, int y, Fix64 z, int hero, int def, int foeDef, int refused) =>
        Add(player, GameEventKind.DuelRefused, x.FloorToInt(), y, z.FloorToInt(), hero, def, foeDef + 10000 * refused);

    internal void DuelEnded(int player, Fix64 x, int y, Fix64 z, int hero, int def, int foeDef, int outcome) =>
        Add(player, GameEventKind.DuelEnded, x.FloorToInt(), y, z.FloorToInt(), hero, def, Math.Max(0, foeDef) + 10000 * outcome);

    internal void BattleReported(BattleReport r) =>
        Add(r.Player, GameEventKind.BattleReported, r.X, r.Y, r.Z, r.Number, (int)r.Outcome, r.LostCount);

    internal void UnitPromoted(int i, int rank)
    {
        var u = _sim.Units;
        Add(u.Owner[i], GameEventKind.UnitPromoted, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), u.Id[i], u.Def[i], rank);
    }

    /// <summary>A unit of <paramref name="player"/>'s was hit by <paramref name="attacker"/>'s at (x, y, z).</summary>
    internal void UnitAttacked(int player, int attacker, int x, int y, int z, int unitId, int def)
    {
        if (attacker == player || !Throttle(player, x, z)) return;
        Add(player, GameEventKind.UnitsAttacked, x, y, z, unitId, def);
    }

    /// <summary>A building was hit, or a capture or burning of it began, by <paramref name="attacker"/>.</summary>
    internal void BuildingAttacked(Building b, int attacker)
    {
        if (attacker == b.Owner) return;
        _lastAttacker[b.Id] = attacker;
        int x = (b.X + b.MaxX) / 2, z = (b.Z + b.MaxZ) / 2;
        if (!Throttle(b.Owner, x, z)) return;
        Add(b.Owner, GameEventKind.BuildingAttacked, x, b.Y, z, b.Id, b.Def.Index);
    }

    internal void BuildingFinished(Building b)
    {
        _sim.Stats.BuildingFinished(b);
        Add(b.Owner, GameEventKind.BuildingFinished, (b.X + b.MaxX) / 2, b.Y, (b.Z + b.MaxZ) / 2, b.Id, b.Def.Index);
    }

    /// <summary>The player took the town; <paramref name="old"/> (-1 for nobody) lost it.</summary>
    internal void TownConquered(CityState town, int player, int old)
    {
        Add(player, GameEventKind.TownConquered, town.X, town.Y, town.Z, town.Id, town.Def.Index);
        if (old >= 0 && old != player) Add(old, GameEventKind.TownLost, town.X, town.Y, town.Z, town.Id, town.Def.Index);
    }

    internal void BoatTaken(int boat, int player, int old)
    {
        var u = _sim.Units;
        int x = u.X[boat].FloorToInt(), z = u.Z[boat].FloorToInt();
        Add(player, GameEventKind.BoatTaken, x, u.Y[boat], z, u.Id[boat], u.Def[boat]);
        if (old >= 0 && old != player) Add(old, GameEventKind.BoatLost, x, u.Y[boat], z, u.Id[boat], u.Def[boat]);
    }

    internal void ArmyToll(Units.Army a, CityState town, Units.TollChoice choice, int toll) =>
        Add(a.Owner, GameEventKind.ArmyToll, town.X, town.Y, town.Z, a.Id, town.Def.Index, (int)choice * 100000 + Math.Min(toll, 99999));

    internal void TollUnpaid(CityState town, int player, int unit) =>
        Add(player, GameEventKind.TollUnpaid, town.X, town.Y, town.Z, unit, town.Def.Index);

    internal void OrderPosted(CityState town, int player) =>
        Add(player, GameEventKind.OrderPosted, town.X, town.Y, town.Z, town.Id, town.Def.Index, town.Order);

    internal void OrderFilled(CityState town, int player, int filler) =>
        Add(player, GameEventKind.OrderFilled, town.X, town.Y, town.Z, town.Id, town.Def.Index, filler);

    internal void OrderLapsed(CityState town, int player) =>
        Add(player, GameEventKind.OrderLapsed, town.X, town.Y, town.Z, town.Id, town.Def.Index, town.Order);

    internal void TributeSent(CityState town, int player) =>
        Add(player, GameEventKind.TributeSent, town.X, town.Y, town.Z, town.Id, town.Def.Index);

    internal void ResearchDone(int player, int tech)
    {
        var hall = _sim.Economy.TownHall(player);
        if (hall != null) Add(player, GameEventKind.ResearchDone, (hall.X + hall.MaxX) / 2, hall.Y, (hall.Z + hall.MaxZ) / 2, 0, tech);
        else Add(player, GameEventKind.ResearchDone, -1, -1, -1, 0, tech);
    }

    /// <summary>Recommends the tech to the player (issue #329).</summary>
    internal void ResearchRecommended(int player, Automation.TechAdvice advice)
    {
        int detail = advice.Unit != null ? advice.Unit.Index : advice.Building != null ? -2 - advice.Building.Index : -1;
        var hall = _sim.Economy.TownHall(player);
        int x = hall != null ? (hall.X + hall.MaxX) / 2 : -1, y = hall?.Y ?? -1, z = hall != null ? (hall.Z + hall.MaxZ) / 2 : -1;
        Add(player, GameEventKind.ResearchRecommended, x, y, z, (int)advice.Focus, advice.Tech.Index, detail);
    }

    /// <summary>The unit type a <see cref="GameEventKind.ResearchRecommended"/> event's tech leads to, or -1.</summary>
    public static int AdviceUnit(GameEvent e) => e.Detail >= 0 ? e.Detail : -1;

    /// <summary>The building type a <see cref="GameEventKind.ResearchRecommended"/> event's tech leads to, or -1.</summary>
    public static int AdviceBuilding(GameEvent e) => e.Detail <= -2 ? -2 - e.Detail : -1;

    internal void PowerComing(int player, int caller, int x, int y, int z, Content.PowerKind kind, int ticks) =>
        Add(player, GameEventKind.PowerComing, x, y, z, caller, (int)kind, ticks);

    internal void PowerLanded(int player, int x, int y, int z, Content.PowerKind kind, int count, bool did) =>
        Add(player, GameEventKind.PowerLanded, x, y, z, player, (int)kind, did ? count : -1);

    internal void PowerEnded(int player, int x, int y, int z, Content.PowerKind kind) =>
        Add(player, GameEventKind.PowerEnded, x, y, z, player, (int)kind);

    internal void GrandSpellComing(int player, int caster, int x, int y, int z, Content.GrandSpellKind kind, int ticks) =>
        Add(player, GameEventKind.GrandSpellComing, x, y, z, caster, (int)kind, ticks);

    internal void GrandSpellLanded(int player, int x, int y, int z, Content.GrandSpellKind kind, int count) =>
        Add(player, GameEventKind.GrandSpellLanded, x, y, z, player, (int)kind, count);

    internal void GrandSpellBroken(int player, int caster, int x, int y, int z, Content.GrandSpellKind kind) =>
        Add(player, GameEventKind.GrandSpellBroken, x, y, z, caster, (int)kind);

    internal void TechDiscovered(int player, int tech) =>
        Add(player, GameEventKind.TechDiscovered, -1, -1, -1, 0, tech);

    internal void UnitTrained(int player, int unitId, int def, int x, int y, int z)
    {
        _sim.Stats.UnitTrained(player);
        Add(player, GameEventKind.UnitTrained, x, y, z, unitId, def);
    }

    /// <summary>The ground killed a unit of the player's at (x, y, z) (see <see cref="World.HazardSystem"/>).</summary>
    internal void UnitLostToHazard(int player, int unitId, int def, int x, int y, int z) =>
        Add(player, GameEventKind.UnitLostToHazard, x, y, z, unitId, def);

    /// <summary>Lightning struck the player's building (def its type) or units (def -1) at (x, y, z).</summary>
    internal void LightningStruck(int player, int x, int y, int z, int subject, int def) =>
        Add(player, GameEventKind.LightningStruck, x, y, z, subject, def);

    /// <summary>The player's unit (id) found what the ruin held.</summary>
    internal void RuinSearched(int player, World.AncientRuin ruin, int unitId) =>
        Add(player, GameEventKind.RuinSearched, ruin.X, ruin.Y + 1, ruin.Z, unitId, ruin.Index);

    /// <summary>The player learned where the vault lies, from the writing in a ruin (<paramref name="told"/>) or by coming near it.</summary>
    internal void HauntWoken(int player, World.AncientRuin ruin) =>
        Add(player, GameEventKind.HauntWoken, ruin.X, ruin.Y + 1, ruin.Z, 0, ruin.Index);

    internal void WardfireLit(int player, World.AncientRuin ruin, int fire, int lit) =>
        Add(player, GameEventKind.WardfireLit, ruin.Wardfires[fire].X, ruin.Wardfires[fire].Y, ruin.Wardfires[fire].Z, fire, ruin.Index, lit);

    internal void VaultFound(int player, World.AncientRuin vault, bool told) =>
        Add(player, GameEventKind.VaultFound, vault.X, vault.Y + 1, vault.Z, 0, vault.Index, told ? 1 : 0);

    /// <summary>A basilisk's stare on the player's unit <paramref name="unit"/> (Units/CombatSystem.Gaze.cs): fixed on it, turning it to stone, or its statue crumbling.</summary>
    internal void Stone(int player, GameEventKind kind, int x, int y, int z, int unit, int def)
    {
        // A stare is told as an attack is, once a place every few seconds.
        if (kind == GameEventKind.BasiliskStare && !Throttle(player, x, z)) return;
        Add(player, kind, x, y, z, unit, def);
    }

    /// <summary>A treasure chest's moment for the player (Units/MonsterSystem.Mimics.cs): opened, sprung, spotted or a mimic slain.</summary>
    internal void Chest(int player, GameEventKind kind, Units.TreasureChest chest, int x, int y, int z, int unitId) =>
        Add(player, kind, x, y, z, unitId, chest.Index);

    /// <summary>The player hired the mercenary company (or ran its contract on).</summary>
    internal void CompanyHired(int player, Units.MercCompany c, bool renewed) =>
        Add(player, GameEventKind.CompanyHired, c.X, c.Y, c.Z, 0, c.Index, renewed ? 1 : 0);

    /// <summary>A rival bought the player's mercenary company away.</summary>
    internal void CompanyLost(int player, Units.MercCompany c, int rival) =>
        Add(player, GameEventKind.CompanyLost, c.X, c.Y, c.Z, rival, c.Index);

    /// <summary>The player's mercenary company's contract runs out soon.</summary>
    internal void ContractEnding(int player, Units.MercCompany c) =>
        Add(player, GameEventKind.ContractEnding, c.X, c.Y, c.Z, 0, c.Index);

    /// <summary>The player's mercenary company left them.</summary>
    internal void CompanyLeft(int player, Units.MercCompany c) =>
        Add(player, GameEventKind.CompanyLeft, c.X, c.Y, c.Z, 0, c.Index);

    /// <summary>The player's unpaid mercenary company raids their building.</summary>
    internal void CompanyRaids(int player, Units.MercCompany c, Economy.Building target) =>
        Add(player, GameEventKind.CompanyRaids, target.X, target.Y, target.Z, target.Id, c.Index);

    /// <summary>The captain of the player's mercenary company fell.</summary>
    internal void CompanyBroken(int player, Units.MercCompany c) =>
        Add(player, GameEventKind.CompanyBroken, c.X, c.Y, c.Z, 0, c.Index);

    /// <summary>The lost band joined the player; the unit (id) talked it round.</summary>
    internal void BandJoined(int player, World.LostBand band, int unitId) =>
        Add(player, GameEventKind.BandJoined, band.X, band.Y, band.Z, unitId, band.Index);

    /// <summary>The player's worker (an id) won beast b over.</summary>
    internal void BeastBefriended(int player, int b, int druid)
    {
        var u = _sim.Units;
        Add(player, GameEventKind.BeastBefriended, u.X[b].FloorToInt(), u.Y[b], u.Z[b].FloorToInt(), u.Id[b], u.Def[b], druid);
    }

    /// <summary>The lost band waits for the player to have room for it.</summary>
    internal void BandNeedsRoom(int player, World.LostBand band) =>
        Add(player, GameEventKind.BandNeedsRoom, band.X, band.Y, band.Z, 0, band.Index);

    /// <summary>The player took the quest.</summary>
    internal void QuestTaken(int player, World.Quest q) =>
        Add(player, GameEventKind.QuestTaken, q.X, q.Y, q.Z, 0, q.Index);

    /// <summary>The player finished the quest (the unit, an id or 0, brought its relic back).</summary>
    internal void QuestDone(int player, World.Quest q, int unitId) =>
        Add(player, GameEventKind.QuestDone, q.X, q.Y, q.Z, unitId, q.Index);

    /// <summary>The quest the player took is gone; <paramref name="by"/> ended it (-1 for nobody).</summary>
    internal void QuestLost(int player, World.Quest q, int by) =>
        Add(player, GameEventKind.QuestLost, q.GoalX, q.GoalY, q.GoalZ, by, q.Index);

    /// <summary>The player hears the gallery being dug (see <see cref="GameEventKind.GalleryHeard"/>).</summary>
    internal void GalleryHeard(int player, Economy.Gallery g, int x, int y, int z) =>
        Add(player, GameEventKind.GalleryHeard, x, y, z, g.Id, g.Owner);

    /// <summary>The gallery's props were fired (see <see cref="GameEventKind.GalleryFired"/>).</summary>
    internal void GalleryFired(int player, Economy.Gallery g, int x, int y, int z) =>
        Add(player, GameEventKind.GalleryFired, x, y, z, g.Id, g.Owner, Economy.EconomySystem.PropBurnTicks / Simulation.TicksPerSecond);

    /// <summary>The gallery came to an end (see <see cref="GameEventKind.GalleryEnded"/>).</summary>
    internal void GalleryEnded(int player, Economy.Gallery g, Economy.GalleryEnd end, int x, int y, int z) =>
        Add(player, GameEventKind.GalleryEnded, x, y, z, g.Id, g.Owner, (int)end);

    /// <summary>The den keeps the player's automatic workers from the woods (see <see cref="GameEventKind.DenBlocksWood"/>).</summary>
    internal void DenBlocksWood(int player, Units.Lair lair) =>
        Add(player, GameEventKind.DenBlocksWood, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index);

    /// <summary>The player cleared the lair.</summary>
    internal void LairCleared(int player, Units.Lair lair) =>
        Add(player, GameEventKind.LairCleared, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index);

    /// <summary>The player took the site; <paramref name="old"/> (-1 for nobody) held it.</summary>
    internal void SiteTaken(int player, int old, World.AncientRuin ruin)
    {
        Add(player, GameEventKind.SiteTaken, ruin.X, ruin.Y + 1, ruin.Z, player, ruin.Index);
        if (old >= 0 && old != player) Add(old, GameEventKind.SiteLost, ruin.X, ruin.Y + 1, ruin.Z, player, ruin.Index);
    }

    /// <summary>Tells the player that <paramref name="leader"/>'s dominion clock has started.</summary>
    internal void DominionStarted(int player, int leader) =>
        Add(player, GameEventKind.DominionStarted, -1, -1, -1, leader, World.DominionSystem.DominionTicks);

    /// <summary>Tells the player about a great work: begun, finished or brought down (one of the GreatWork kinds).</summary>
    internal void GreatWork(int player, GameEventKind kind, World.AscendancySystem.Work work) =>
        Add(player, kind, work.X, work.Y, work.Z, work.Owner, work.Def);

    /// <summary>Tells the player about the dark power's waking (<see cref="GameEventKind.AwakeningNear"/> or <see cref="GameEventKind.AwakeningStage"/>).</summary>
    internal void Awakening(int player, GameEventKind kind, int x, int y, int z, int stage) =>
        Add(player, kind, x, y, z, 0, stage);

    /// <summary>Tells the player of a world event: announced, come, or over.</summary>
    internal void WorldEvent(int player, GameEventKind kind, World.WorldEvent e, int detail = -1) =>
        Add(player, kind, e.X, e.Y, e.Z, e.Index, e.Def.Index, detail);

    /// <summary>Tells the player what a locust swarm is doing to their field (at the field, detail its id).</summary>
    internal void SwarmField(int player, GameEventKind kind, World.WorldEvent e, Economy.Building field) =>
        Add(player, kind, field.X + field.Def.SizeX / 2, field.Y, field.Z + field.Def.SizeZ / 2, e.Index, e.Def.Index, field.Id);

    /// <summary>Tells the player an omen came.</summary>
    internal void OmenCame(int player, World.Omen omen) =>
        Add(player, GameEventKind.OmenCame, omen.X, omen.Y, omen.Z, omen.Index, omen.Def.Index, omen.Strength);

    /// <summary>A raiding party of <paramref name="count"/> from the lair is coming for the player's storage b.</summary>
    internal void LairRaid(int player, Economy.Building b, Units.Lair lair, int count) =>
        Add(player, GameEventKind.LairRaid, b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2, lair.Id, lair.Monster.Index, count);

    /// <summary>Tells the player the ground rumbles: <paramref name="count"/> of the lair's burrowers are close under their storage b.</summary>
    internal void Rumbling(int player, Economy.Building b, Units.Lair lair, int count) =>
        Add(player, GameEventKind.Rumbling, b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2, lair.Id, lair.Monster.Index, count);

    /// <summary>Tells the player one of the lair's burrowers burst up at (x, y, z), throwing down <paramref name="thrown"/> of theirs.</summary>
    internal void BurstUp(int player, int x, int y, int z, Units.Lair lair, int thrown) =>
        Add(player, GameEventKind.BurstUp, x, y, z, lair.Id, lair.Monster.Index, thrown);

    /// <summary>Tells the player their listening post drove one of the lair's burrowers up at (x, y, z).</summary>
    internal void DrivenUp(int player, int x, int y, int z, Units.Lair lair) =>
        Add(player, GameEventKind.DrivenUp, x, y, z, lair.Id, lair.Monster.Index);

    /// <summary>Tells the player an ooze of type <paramref name="ooze"/> swallowed their unit <paramref name="id"/> (of type <paramref name="def"/>) at (x, y, z).</summary>
    internal void Swallowed(int player, int x, int y, int z, int id, int def, int ooze) =>
        Add(player, GameEventKind.Swallowed, x, y, z, id, def, ooze);

    /// <summary>Tells the player a flyer of type <paramref name="flyer"/> snatched their soldier <paramref name="id"/> (of type <paramref name="def"/>) up at (x, y, z).</summary>
    internal void Snatched(int player, int x, int y, int z, int id, int def, int flyer) =>
        Add(player, GameEventKind.Snatched, x, y, z, id, def, flyer);

    /// <summary>Tells the player their unit <paramref name="id"/> (of type <paramref name="def"/>) fell out of a killed ooze alive at (x, y, z).</summary>
    internal void SwallowedFreed(int player, int x, int y, int z, int id, int def) =>
        Add(player, GameEventKind.SwallowedFreed, x, y, z, id, def);

    /// <summary>Tells the player they saw a worker they never trained walking in from the wilds at (x, y, z).</summary>
    internal void StrangerSeen(int player, int x, int y, int z, Units.Lair lair) =>
        Add(player, GameEventKind.StrangerSeen, x, y, z, lair.Id, lair.Monster.Index);

    /// <summary>Tells the player of mischief done to their building b by one of the lair's skinchangers in disguise.</summary>
    internal void Mischief(Economy.Building b, Units.Lair lair, Units.MischiefKind kind) =>
        Add(b.Owner, GameEventKind.Mischief, b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2, b.Id, lair.Monster.Index, (int)kind);

    /// <summary>Tells the player a skinchanger of the lair's posing as one of their workers was unmasked at (x, y, z).</summary>
    internal void Unmasked(int player, int x, int y, int z, Units.Lair lair, int how) =>
        Add(player, GameEventKind.Unmasked, x, y, z, lair.Id, lair.Monster.Index, how);

    /// <summary>The lair's bandits fell on the player's caravan or cart, unit c.</summary>
    internal void Ambushed(int player, int c, Units.Lair lair, int count)
    {
        var u = _sim.Units;
        Add(player, GameEventKind.Ambushed, u.X[c].FloorToInt(), u.Y[c], u.Z[c].FloorToInt(), lair.Id, lair.Monster.Index, u.Def[c]);
    }

    /// <summary>The player's units spotted <paramref name="count"/> of the lair's bandits lying in wait.</summary>
    internal void AmbushSpotted(int player, Units.Lair lair, int count) =>
        Add(player, GameEventKind.AmbushSpotted, lair.WaylayX, lair.WaylayY, lair.WaylayZ, lair.Id, lair.Monster.Index, count);

    /// <summary>The lair's necromancer raises the dead of his battlefield against the player's town: <paramref name="count"/> march (0: rising now).</summary>
    internal void WarlordTaunt(int player, Units.Lair lair, int x, int y, int z, int detail) =>
        Add(player, GameEventKind.WarlordTaunt, x, y, z, lair.Id, lair.Monster.Index, detail);

    internal void DeadRaised(int player, Units.Lair lair, Units.NecroDef necro, int count) =>
        Add(player, GameEventKind.DeadRaised, lair.FieldX, lair.FieldY, lair.FieldZ, lair.Id, necro.Risen.Index, count);

    /// <summary>The lair's witches begin brewing a curse on the player's army or town.</summary>
    internal void CurseBrewing(int player, Units.Lair lair) =>
        Add(player, GameEventKind.CurseBrewing, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index, lair.HexArmy ? 1 : 0);

    /// <summary>The lair's curse lands on the player: <paramref name="hexed"/> units of an army hexed, or on a town.</summary>
    internal void CurseLanded(int player, Units.Lair lair, int hexed) =>
        Add(player, GameEventKind.CurseLanded, lair.HexX, _sim.World.SurfaceHeight(lair.HexX, lair.HexZ), lair.HexZ, lair.Id, lair.Monster.Index, lair.HexArmy ? hexed : -1);

    /// <summary>The ritual of the lair's witches against the player is broken.</summary>
    internal void CurseBroken(int player, Units.Lair lair) =>
        Add(player, GameEventKind.CurseBroken, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index, lair.HexArmy ? 1 : 0);

    /// <summary>The lair's witches are slain and their curses on the player lift.</summary>
    internal void CurseLifted(int player, Units.Lair lair) =>
        Add(player, GameEventKind.CurseLifted, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index, 0);

    /// <summary>The player's army <paramref name="army"/> trains <paramref name="def"/> against the <paramref name="foes"/> enemies of role <paramref name="foe"/> seen.</summary>
    internal void ArmyAmbush(int player, int army, int x, int z, int foes, Units.ArmyAmbushNews news) =>
        Add(player, GameEventKind.ArmyAmbush, x, _sim.World.SurfaceHeight(x, z), z, army, (int)news, foes);

    internal void AmbushFound(int player, int owner, int army, int x, int z, int count) =>
        Add(player, GameEventKind.ArmyAmbushFound, x, _sim.World.SurfaceHeight(x, z), z, owner, army, count);

    internal void ArmyLearned(int player, int rival, Units.ArmyLesson lesson, int x, int z, int detail) =>
        Add(player, GameEventKind.ArmyLearned, x, _sim.World.SurfaceHeight(x, z), z, rival, (int)lesson, detail);

    internal void ArmyUsesLesson(int player, int army, int x, int z, int rival, Units.UnitRole foe, int losses) =>
        Add(player, GameEventKind.ArmyUsesLesson, x, _sim.World.SurfaceHeight(x, z), z, army, rival, (int)foe * 1000 + Math.Min(losses, 999));

    internal void ArmySiegeChange(int player, int army, int x, int z, Units.SiegeApproach way, Units.SiegeApproach was, Units.SiegeWhy why) =>
        Add(player, GameEventKind.ArmySiegeChange, x, _sim.World.SurfaceHeight(x, z), z, army, (int)way, (int)was * 256 + (int)why);

    internal void ArmyBackIn(int player, int army, int x, int z, Units.BackInWhy why, int percent) =>
        Add(player, GameEventKind.ArmyBackIn, x, _sim.World.SurfaceHeight(x, z), z, army, (int)why, percent);

    internal void ArmyCallsHelp(int player, int army, int x, int z, Units.CallWhy why, Units.CallAnswer answer, int lead, int count, int eta) =>
        Add(player, GameEventKind.ArmyCallsHelp, x, _sim.World.SurfaceHeight(x, z), z, army, (int)why * 16 + (int)answer,
            lead * 10000 + System.Math.Min(9, count) * 1000 + System.Math.Clamp(eta, 0, 999));

    internal void ArmyFlankStrike(int player, int army, int ally, int x, int z, Units.FlankSide side) =>
        Add(player, GameEventKind.ArmyFlankStrike, x, _sim.World.SurfaceHeight(x, z), z, army, (int)side, ally);

    internal void ArmyRescued(int player, int ally, int rescuer, int x, int z, Units.FlankSide side) =>
        Add(player, GameEventKind.ArmyRescued, x, _sim.World.SurfaceHeight(x, z), z, ally, rescuer, (int)side);

    internal void EnemyReliefHorn(int player, int owner, int army, int x, int z) =>
        Add(player, GameEventKind.EnemyReliefHorn, x, _sim.World.SurfaceHeight(x, z), z, army, owner);

    internal void EnemyReliefSighted(int player, int owner, int army, int x, int z, int fx, int fz) =>
        Add(player, GameEventKind.EnemyReliefSighted, x, _sim.World.SurfaceHeight(x, z), z, army, owner, fx * 4096 + fz);

    internal void ArmyReserve(int player, int army, int x, int z, Units.ReserveNews news, Units.FlankSide side, int count) =>
        Add(player, GameEventKind.ArmyReserve, x, _sim.World.SurfaceHeight(x, z), z, army, (int)news * 16 + (int)side, count);

    internal void EnemyFlankStrike(int player, int owner, int army, int x, int z, Units.FlankSide side) =>
        Add(player, GameEventKind.EnemyFlankStrike, x, _sim.World.SurfaceHeight(x, z), z, army, (int)side, owner);

    internal void ArmyGround(int player, int army, int x, int z, Units.GroundWhy why) =>
        Add(player, GameEventKind.ArmyGround, x, _sim.World.SurfaceHeight(x, z), z, army, (int)why);

    internal void ArmyCounters(int player, int army, int x, int z, int def, Units.UnitRole foe, int foes) =>
        Add(player, GameEventKind.ArmyCounters, x, _sim.World.SurfaceHeight(x, z), z, army, def, (int)foe * 1000 + Math.Min(foes, 999));

    /// <summary>The governor of town hall <paramref name="hall"/> calls for help against enemies at (x, z) (see <see cref="GameEventKind.TownNeedsHelp"/>).</summary>
    /// <summary>The player's general has news (see <see cref="GameEventKind.GeneralNews"/>).</summary>
    internal void GeneralNews(int player, int x, int y, int z, Units.GeneralNote note, int army, int detail) =>
        Add(player, GameEventKind.GeneralNews, x, y, z, army, (int)note, detail);

    internal void TownSpeciality(Economy.Building hall, Economy.Speciality speciality, int rank) =>
        Add(hall.Owner, GameEventKind.TownSpeciality, hall.X + hall.Def.SizeX / 2, hall.Y, hall.Z + hall.Def.SizeZ / 2, hall.Id, (int)speciality, rank);

    internal void TownNeedsHelp(Economy.Building hall, int x, int z, int sent, int percent) =>
        Add(hall.Owner, GameEventKind.TownNeedsHelp, x, hall.Y, z, hall.Id, sent, percent);

    internal void Kraken(int player, GameEventKind kind, int x, int y, int z, int subject, int def, int detail) =>
        Add(player, kind, x, y, z, subject, def, detail);

    internal void BountyPosted(int player, int x, int y, int z, int id, int def, int gold) =>
        Add(player, GameEventKind.BountyPosted, x, y, z, id, def, gold);

    internal void BountyClaimed(int player, int x, int y, int z, int def, int by, int gold) =>
        Add(player, GameEventKind.BountyClaimed, x, y, z, gold, def, by);

    internal void NemesisRose(int player, int x, int y, int z, int id, int def, int detail) =>
        Add(player, GameEventKind.NemesisRose, x, y, z, id, def, detail);

    internal void NemesisVendetta(int player, int x, int y, int z, int id, int def, int rank) =>
        Add(player, GameEventKind.NemesisVendetta, x, y, z, id, def, rank);

    internal void BountyWithdrawn(int player, int x, int y, int z, int id, int def) =>
        Add(player, GameEventKind.BountyWithdrawn, x, y, z, id, def);

    internal void DragonStirs(int player, Units.Lair lair, int seconds) =>
        Add(player, GameEventKind.DragonStirs, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index, seconds);

    internal void DragonRobbed(int player, Units.Lair lair, int thief) =>
        Add(player, GameEventKind.DragonRobbed, lair.X, lair.Y, lair.Z, lair.Id, lair.Monster.Index, thief);

    internal void DragonGrounded(int player, int x, int y, int z, int id, int def, int seconds) =>
        Add(player, GameEventKind.DragonGrounded, x, y, z, id, def, seconds);

    /// <summary>The lair's roaming boss is coming for the player's storage b.</summary>
    internal void BossRampage(int player, Economy.Building b, Units.Lair lair) =>
        Add(player, GameEventKind.BossRampage, b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2, lair.Id, lair.Monster.Index);

    /// <summary>A brood of <paramref name="count"/> corrupted beasts rose at (x, y, z) and is coming for the player.</summary>
    internal void BroodRising(int player, int x, int y, int z, int count) =>
        Add(player, GameEventKind.BroodRising, x, y, z, 0, count);

    internal void WaveComing(int player, int x, int y, int z, int number, int bearing, int ticks) =>
        Add(player, GameEventKind.WaveComing, x, y, z, bearing, number, ticks);

    internal void WaveCame(int player, int x, int y, int z, int number, int bearing, int count) =>
        Add(player, GameEventKind.WaveCame, x, y, z, bearing, number, count);

    internal void MissionStage(int player, int stage, int x, int y, int z) => Add(player, GameEventKind.MissionStage, x, y, z, -1, stage);
    internal void MissionStageDone(int player, int stage) => Add(player, GameEventKind.MissionStageDone, -1, -1, -1, -1, stage);
    internal void MissionLine(int player, int stage, int line) => Add(player, GameEventKind.MissionLine, -1, -1, -1, -1, stage, line);
    internal void MissionForce(int player, int stage, int force, int x, int y, int z, int count) =>
        Add(player, GameEventKind.MissionForce, x, y, z, force, stage, count);
    internal void MissionLost(int player, int loss) => Add(player, GameEventKind.MissionLost, -1, -1, -1, -1, loss);

    internal void WaveBeaten(int player, int number, int wave, int ticks) =>
        Add(player, GameEventKind.WaveBeaten, -1, -1, -1, wave, number, ticks);

    internal void BoonOffered(int player, int number, int count, bool rare) =>
        Add(player, GameEventKind.BoonOffered, -1, -1, -1, rare ? 1 : 0, number, count);

    internal void BoonTaken(int player, int boon, int held) =>
        Add(player, GameEventKind.BoonTaken, -1, -1, -1, 0, boon, held);

    /// <summary>The player's prospector sounded the ground at (x, y, z) and found <paramref name="found"/> new blocks of ore.</summary>
    internal void Prospected(int player, int x, int y, int z, int found) =>
        Add(player, GameEventKind.Prospected, x, y, z, 0, found);

    /// <summary>Tells the player about a truce with <paramref name="rival"/> (one of the Truce kinds).</summary>
    internal void Truce(int player, GameEventKind kind, int rival, int def) =>
        Add(player, kind, -1, -1, -1, rival, def);

    /// <summary>True (and remembered) if no attack on the player was reported near (x, z) lately.</summary>
    private bool Throttle(int player, int x, int z)
    {
        if (player < 0 || player >= Simulation.WildPlayer) return false;
        long now = _sim.Tick;
        _attacks.RemoveAll(a => now - a.Tick >= AttackRepeatTicks);
        foreach (var a in _attacks)
            if (a.Player == player && Math.Abs(a.X - x) <= AttackRadius && Math.Abs(a.Z - z) <= AttackRadius) return false;
        _attacks.Add((player, x, z, now));
        return true;
    }

    /// <summary>End of tick: town halls that are gone or changed hands since the last tick.</summary>
    internal void Step()
    {
        var seen = new SortedDictionary<int, (int Owner, int X, int Y, int Z, int Def)>();
        foreach (var b in _sim.Buildings.All)
            if (b.Active && b.Def.Kind == BuildingKind.TownHall)
                seen[b.Id] = (b.Owner, (b.X + b.MaxX) / 2, b.Y, (b.Z + b.MaxZ) / 2, b.Def.Index);
        foreach (var (id, was) in _halls)
        {
            if (seen.TryGetValue(id, out var now))
            {
                if (now.Owner == was.Owner) continue;
                Add(was.Owner, GameEventKind.TownHallCaptured, was.X, was.Y, was.Z, id, was.Def);
                Add(now.Owner, GameEventKind.EnemyTownHallTaken, was.X, was.Y, was.Z, id, was.Def);
                continue;
            }
            Add(was.Owner, GameEventKind.TownHallDestroyed, was.X, was.Y, was.Z, id, was.Def);
            if (_lastAttacker.TryGetValue(id, out int by) && by != was.Owner)
                Add(by, GameEventKind.EnemyTownHallDestroyed, was.X, was.Y, was.Z, id, was.Def);
        }
        _halls.Clear();
        foreach (var (id, hall) in seen) _halls[id] = hall;
        StepSightings();
        // Forget attackers of buildings that are gone.
        if (_lastAttacker.Count > 0 && _sim.Tick % Simulation.TicksPerSecond == 0)
        {
            var gone = new List<int>();
            foreach (var id in _lastAttacker.Keys)
                if (_sim.Buildings.Get(id) == null) gone.Add(id);
            foreach (int id in gone) _lastAttacker.Remove(id);
        }
    }
}
