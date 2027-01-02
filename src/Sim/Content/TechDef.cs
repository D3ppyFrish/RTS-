using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>A playable faction. Players are given them in order until a start screen lets them choose.</summary>
public sealed class FactionDef
{
    /// <summary>Position in <see cref="ContentDb.Factions"/>.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>The look of the UI while playing it (see the game's <c>UiStyle</c>): timber, stone or crystal; empty for the default.</summary>
    public string UiLook { get; init; } = "";
    /// <summary>How the faction's units earn experience and level up to evolve; null if they do not.</summary>
    public ExperienceRules? Experience { get; init; }
    /// <summary>
    /// Its units beat wild monsters instead of killing them; the player then has each one ridden or
    /// recruited (see <see cref="Units.MonsterSystem"/>). Factions that do not tame get a lair's reward
    /// for clearing it.
    /// </summary>
    public bool TamesMonsters { get; init; }
    /// <summary>
    /// With <see cref="TamesMonsters"/>: the most tamed beasts (recruited or beaten, see <see cref="Units.MonsterSystem.Tamed"/>)
    /// a player of the faction keeps at once; a monster beaten while it has that many is killed instead. 0: no limit.
    /// </summary>
    public int TameMost { get; init; }
    /// <summary>What its players can do to the dusk tree once its warden is gone (see <see cref="Units.DuskTreeSystem"/>).</summary>
    public DuskTreeUse DuskTree { get; init; }
    /// <summary>How a computer player plays it (see <see cref="AI.AiPlayer"/>).</summary>
    public AiStyle AiStyle { get; init; }
    /// <summary>
    /// The shape its players' buildings take (<c>"look"</c> in the data; see <see cref="BuildingDef.Shaped"/>): the
    /// usual houses and walls, or the Deepfolk's mounds of hive earth.
    /// </summary>
    public BuildingLook Look { get; init; }
    /// <summary>
    /// Clan Kage's hidden villages (<c>"hiddenVillage"</c> in the data, columns; 0 for none): with fog of war on, a rival
    /// sees its players' buildings (but walls, gates, towers, bridges and great works) only once one of the rival's units or
    /// buildings has come within this many columns of one (see <see cref="VisionSystem.HiddenFrom"/>).
    /// </summary>
    public int HiddenVillage { get; init; }
    /// <summary>
    /// Natives of the continent (<c>"native": true</c> in the data; Clan Kage): with <see cref="Simulation.Landfall"/> on
    /// they do not land by ship but start as usual, town hall up (see <see cref="LandfallSystem"/>).
    /// </summary>
    public bool Native { get; init; }
    /// <summary>
    /// Clan Kage's clan honour (<c>"honour"</c> in the data; null for none): its players earn honour by contracts carried
    /// out (assassinations, sabotage, scouting), lose it by dishonourable defeats, and spend it on what costs honour (see
    /// <see cref="Economy.EconomySystem.Honour"/>).
    /// </summary>
    public HonourRules? Honour { get; init; }
    /// <summary>
    /// The Gravebound's harvest of souls (<c>"souls"</c> in the data; null for none): every death near its players' units
    /// and buildings gives them mana, their souls (see <see cref="Economy.EconomySystem.HarvestSouls"/>).
    /// </summary>
    public SoulRules? Souls { get; init; }
    /// <summary>
    /// The Fey's wellspring (<c>"wellspring"</c> in the data; null for none): each finished town hall of its players
    /// gives them mana every so often, the old magic of the court welling up under it, so their wisps and enchanters
    /// can be called up before the first fairy ring grows (see <c>Economy/EconomySystem.Nature.cs</c>).
    /// </summary>
    public WellspringRules? Wellspring { get; init; }
    /// <summary>
    /// Still being made (<c>"preview": true</c> in the data): the start screen, the conquest and the campaign do not offer
    /// it, but a match set up with it (the match runner's --factions, test mode, a saved match) plays it as any other.
    /// </summary>
    public bool Preview { get; init; }
    /// <summary>
    /// The faction's power (<c>"power"</c> in the data; null for none): one spectacular move charged by playing the faction its
    /// own way (see <see cref="Units.PowerSystem"/>).
    /// </summary>
    public PowerDef? Power { get; init; }
    /// <summary>
    /// The faction's grand spell (<c>"grandSpell"</c> in the data; null for none): a rare, very costly spell paid in mana that
    /// its casters work in a ritual (see <see cref="Units.GrandSpellSystem"/>).
    /// </summary>
    public GrandSpellDef? GrandSpell { get; init; }
    /// <summary>
    /// The units it has its own in place of (<c>"replaces"</c> in the data), from the replaced one to its own, in data
    /// order: its players cannot train the replaced one, and its matches start with its own instead (see
    /// <see cref="StartUnits"/>).
    /// </summary>
    public IReadOnlyList<(Units.UnitDef From, Units.UnitDef To)> UnitReplacements { get; internal set; } = Array.Empty<(Units.UnitDef, Units.UnitDef)>();
    /// <summary>
    /// The buildings it has its own in place of, in data order: its players cannot build the replaced one, nor train
    /// anything in one of them (or an upgrade of one) they capture.
    /// </summary>
    public IReadOnlyList<(Economy.BuildingDef From, Economy.BuildingDef To)> BuildingReplacements { get; internal set; } = Array.Empty<(Economy.BuildingDef, Economy.BuildingDef)>();

    /// <summary>
    /// The units its matches start with, in turn (see <see cref="Simulation.SpawnStartingUnits"/>): everyone's
    /// (<see cref="ContentDb.StartUnits"/>) with its own in place of those it replaces.
    /// </summary>
    public IReadOnlyList<Units.UnitDef> StartUnits { get; internal set; } = Array.Empty<Units.UnitDef>();

    /// <summary>True if the faction has its own unit in place of this one.</summary>
    public bool Replaces(Units.UnitDef def)
    {
        foreach (var r in UnitReplacements)
            if (r.From == def) return true;
        return false;
    }

    /// <summary>True if the faction has its own building in place of this one, or of the building it is an upgrade of.</summary>
    public bool Replaces(Economy.BuildingDef def)
    {
        for (var d = def; d != null; d = d.UpgradeOf)
            foreach (var r in BuildingReplacements)
                if (r.From == d) return true;
        return false;
    }

    /// <summary>The unit the faction has in place of this one: its own if it replaces it, else the same.</summary>
    public Units.UnitDef Own(Units.UnitDef def)
    {
        foreach (var r in UnitReplacements)
            if (r.From == def) return r.To;
        return def;
    }

    /// <summary>The building the faction has in place of this one: its own if it replaces it, else the same.</summary>
    public Economy.BuildingDef Own(Economy.BuildingDef def)
    {
        foreach (var r in BuildingReplacements)
            if (r.From == def) return r.To;
        return def;
    }
}

/// <summary>
/// How a computer player plays a faction. What each level makes of it is in <see cref="AI.AiPlayer"/>: the
/// levels that can build a wall (Normal and Hard) do so only for a balanced faction.
/// </summary>
public enum AiStyle : byte
{
    /// <summary>It masses its soldiers and sends nearly all of them as one big wave, and builds no walls.</summary>
    Waves,
    /// <summary>
    /// It walls its town, and when it attacks it keeps a good part of its soldiers at home behind the wall
    /// and sends the rest: smaller attacks than a wave, from a town that is not left open.
    /// </summary>
    Balanced,
}

/// <summary>What a faction can do to the dusk tree once its warden is gone (see <see cref="Units.DuskTreeSystem"/>).</summary>
public enum DuskTreeUse : byte
{
    /// <summary>Nothing.</summary>
    None,
    /// <summary>Heal it with a unit that heals, which takes up the Dusk Staff.</summary>
    Heal,
    /// <summary>Hack it down, so nobody gets the staff.</summary>
    Raze,
}

/// <summary>
/// What a faction makes of a cleared monster den, its prize for beating that monster (a lair's
/// <see cref="Units.LairDef.Prizes"/>, see <see cref="Units.MonsterSystem"/>): the den is used up either way.
/// Exactly one of the three is set.
/// </summary>
public sealed class DenUse
{
    /// <summary>A building put up on the den as a site the player's workers build, paid for as usual (a <see cref="Economy.BuildingDef.FromDen"/> building).</summary>
    public Economy.BuildingDef? Building { get; init; }
    /// <summary>A form one of the player's units near the den takes at once, a form it can get no other way (a <see cref="Units.UnitDef.FromDen"/> form).</summary>
    public Units.UnitDef? Form { get; init; }
    /// <summary>A relic the nearest of the player's fighting units without one takes up.</summary>
    public RelicDef? Relic { get; init; }
}

/// <summary>
/// Clan Kage's clan honour (see "Clan Kage" in docs/rules.md and <c>Economy/EconomySystem.Honour.cs</c>): what each
/// contract earns and each dishonour costs.
/// </summary>
public sealed class HonourRules
{
    /// <summary>For a rival's worker or caster killed by one of the player's units (an assassination).</summary>
    public int Assassination { get; init; } = 2;
    /// <summary>For a rival's hero killed by one of the player's units.</summary>
    public int HeroSlain { get; init; } = 10;
    /// <summary>For a rival's building sabotaged.</summary>
    public int Sabotage { get; init; } = 10;
    /// <summary>For each rival town hall one of the player's units first comes within <see cref="ScoutRange"/> columns of.</summary>
    public int Scouting { get; init; } = 15;
    /// <summary>Columns from a rival town hall's footprint within which a unit scouts it.</summary>
    public int ScoutRange { get; init; } = 12;
    /// <summary>Lost for each finished building of the player's destroyed or captured (but walls, gates, towers and bridges).</summary>
    public int BuildingLost { get; init; } = 5;
    /// <summary>
    /// For each wild lair the player clears (a bounty: the contract on a den of beasts or raiders; see
    /// <c>MonsterSystem.Clear</c>). 0 for none.
    /// </summary>
    public int Bounty { get; init; }
    /// <summary>Lost for a town hall of the player's destroyed or captured.</summary>
    public int HallLost { get; init; } = 20;
    /// <summary>Lost when a hero of the player's is killed.</summary>
    public int HeroLost { get; init; } = 20;
}

/// <summary>
/// The Fey's wellspring (see "The Fey" in docs/rules.md and <c>Economy/EconomySystem.Nature.cs</c>): the mana each
/// finished town hall of theirs gives, and how often.
/// </summary>
public sealed class WellspringRules
{
    /// <summary>Mana each finished town hall gives every <see cref="Ticks"/>.</summary>
    public int Mana { get; init; } = 1;
    /// <summary>Ticks between a town hall's mana.</summary>
    public int Ticks { get; init; } = 3 * Simulation.TicksPerSecond;
}

/// <summary>
/// The Gravebound's harvest of souls (see "The Gravebound" in docs/rules.md and <c>Economy/EconomySystem.Souls.cs</c>):
/// the souls (mana) each death near them gives, and the trickle from their town halls.
/// </summary>
public sealed class SoulRules
{
    /// <summary>Columns from one of the player's units or finished buildings within which a death gives souls.</summary>
    public int Reach { get; init; } = 10;
    /// <summary>Souls for each death of a unit that bleeds (not one of the dead, a machine, a ship or an illusion).</summary>
    public int PerDeath { get; init; } = 3;
    /// <summary>Souls for the death of a hero, instead of <see cref="PerDeath"/>.</summary>
    public int Hero { get; init; } = 15;
    /// <summary>Souls each finished town hall of the player's gives every <see cref="HallTicks"/>.</summary>
    public int Hall { get; init; } = 1;
    /// <summary>Ticks between a town hall's souls.</summary>
    public int HallTicks { get; init; } = 5 * Simulation.TicksPerSecond;
}

/// <summary>
/// How a faction's units earn experience, and the experience each level needs. At each level a unit can
/// take its next form (see <see cref="Units.EvolutionSystem"/>).
/// </summary>
public sealed class ExperienceRules
{
    /// <summary>The experience each level needs, rising: level 1 at Levels[0], level 2 at Levels[1], and so on.</summary>
    public IReadOnlyList<int> Levels { get; init; } = Array.Empty<int>();
    /// <summary>Per hit point of damage dealt to enemy units and buildings.</summary>
    public int PerDamage { get; init; }
    /// <summary>Per enemy unit killed (a death counts for the nearest unit that hit it).</summary>
    public int PerKill { get; init; }
    /// <summary>Per second spent building.</summary>
    public int PerBuildSecond { get; init; }
    /// <summary>Per minute alive.</summary>
    public int PerMinute { get; init; }

    /// <summary>The level that much experience gives: how many of <see cref="Levels"/> it reaches.</summary>
    public int Level(int xp)
    {
        int level = 0;
        while (level < Levels.Count && xp >= Levels[level]) level++;
        return level;
    }
}

/// <summary>
/// What a researched tech changes for its player. Research gives tools, not small stat buffs (issue #10): the old
/// small buffs (<see cref="ContentLoader.RetiredEffects"/>) are refused, and the two number effects left
/// (<see cref="Housing"/>, <see cref="UnitHp"/>) are for the few large buffs the design allows.
/// </summary>
public enum TechEffectType : byte
{
    /// <summary>
    /// Each of the player's <see cref="TechEffect.Building"/> houses <see cref="TechEffect.Amount"/> more people, or
    /// <see cref="TechEffect.Percent"/> percent more of its own number.
    /// </summary>
    Housing,
    /// <summary>
    /// Matching units have <see cref="TechEffect.Amount"/> more hit points, or <see cref="TechEffect.Percent"/> percent
    /// more of their own number, those already alive too.
    /// </summary>
    UnitHp,
    /// <summary>The player can lay roads. If no tech has this effect, roads need no tech.</summary>
    Roads,
    /// <summary>
    /// When it is researched, every <see cref="TechEffect.Reveal"/> on the map (all the old ruins, monster lairs or
    /// city-state towns) comes out of the player's fog as seen ground, as if marked on a chart.
    /// </summary>
    Reveal,
    /// <summary>Wild monsters leave the player's workers alone: they do not go after them, though they still answer one that hits them.</summary>
    SpareWorkers,
    /// <summary>
    /// A gargoyle carved on each of the player's finished towers, up to <see cref="Units.MonsterSystem.WardensMost"/>: stone by
    /// day, it wakes when a foe comes near the tower or night falls, and falls on foes round the walls (see
    /// <c>MonsterSystem.Gargoyles.cs</c>).
    /// </summary>
    WallGargoyles,
    /// <summary>
    /// Matching units can take up a shield wall (see <see cref="ShieldWallCommand"/>): they stand still and shots
    /// and charges from the front do much less. The numbers are in the role table (<see cref="CombatRules.Wall"/>).
    /// </summary>
    ShieldWall,
    /// <summary>
    /// Matching units can fell a tree the way they choose (see <see cref="FellCommand"/>), taking
    /// <see cref="TechEffect.Ticks"/> of work: it comes down on whatever is there, units taking
    /// <see cref="TechEffect.Amount"/> damage, and a trunk that lands across a narrow gap lies there as a log bridge.
    /// </summary>
    Felling,
    /// <summary>
    /// Matching units can sound the ground (see <see cref="ProspectCommand"/>), taking <see cref="TechEffect.Ticks"/>
    /// of work: every ore, coal, gold and crystal block within <see cref="TechEffect.Amount"/> columns, at any depth,
    /// then shows to their player through the ground.
    /// </summary>
    Prospecting,
    /// <summary>
    /// The player's gates with murder holes (<see cref="Economy.BuildingDef.MurderHoles"/>) drop stones on enemies
    /// in the gateway while they are held (see <see cref="Units.CombatSystem"/>).
    /// </summary>
    MurderHoles,
    /// <summary>
    /// The player's workers can salvage their own finished buildings (see <see cref="SalvageCommand"/>): take one down
    /// and bring back half its cost (less for a damaged one), and the goods it held.
    /// </summary>
    Salvage,
    /// <summary>
    /// The player's workers can mend their damaged siege machines (catapults, battering rams: units with
    /// <see cref="Units.UnitDef.Machine"/> that do not sail) in the field, even mid-fight (see <see cref="MendCommand"/>).
    /// </summary>
    FieldRepairs,
    /// <summary>
    /// Matching units can molt when badly hurt (see <see cref="MoltCommand"/>): they stop, shed their shells and heal
    /// back to full, then stay soft for a while. The numbers are in the role table (<see cref="CombatRules.Molt"/>).
    /// </summary>
    Molt,
    /// <summary>
    /// The player's units cut themselves out of webs: the giant spiders' bites and the blows of a spider silk's bearer
    /// (see <see cref="Units.CombatSystem"/>, webs) no longer slow them.
    /// </summary>
    CutWebs,
    /// <summary>
    /// The player's units of the effect's <see cref="TechEffect.Unit"/> (the Elves' druids) can win wild beasts over with
    /// food (Friends of the wood, see <c>MonsterSystem.Befriend.cs</c>): a beast with <see cref="Units.BefriendDef"/> that
    /// one of them coaxes long enough joins the player's side, and such beasts leave those units be. The effect's
    /// <see cref="TechEffect.Most"/> is the most beasts the player keeps at once.
    /// </summary>
    Befriend,
    /// <summary>
    /// The player's buildings with thorns (<see cref="Economy.BuildingDef.Thorns"/>, the Elves' living walls) prick whoever
    /// strikes them from close up (see <see cref="Units.CombatSystem"/>).
    /// </summary>
    Thorns,
    /// <summary>
    /// The player's units bind their own wounds (Field dressings): one that has been out of the fight for the effect's
    /// time (<see cref="TechEffect.Ticks"/>) stops bleeding, grievous wounds too (see <see cref="Units.CombatSystem"/>, bleeding).
    /// </summary>
    BindWounds,
    /// <summary>
    /// The Dwarves' Book of Grudges: an enemy unit that kills one of the player's units is marked with a grudge for the
    /// rest of its life (<see cref="Units.UnitStore.Grudged"/>); the player's units deal it the effect's
    /// <see cref="TechEffect.Percent"/> more, and the player sees it through the fog of war (see <see cref="Units.CombatSystem"/>).
    /// </summary>
    Grudges,
    /// <summary>
    /// The Fey's Wild woods: the player's fairy rings (see <see cref="Economy.BuildingDef.Nature"/>) count the effect's
    /// <see cref="TechEffect.Percent"/> more trees at most.
    /// </summary>
    WildWoods,
    /// <summary>
    /// The Reptilians' Lurkers' strike and Clan Kage's Strike from the shadows: a unit of the player's lying in wait,
    /// hidden in the water or standing still with camouflage (see <see cref="Units.CombatSystem.Lurking"/>), deals the
    /// effect's <see cref="TechEffect.Percent"/> more with its first blow out of hiding at someone.
    /// </summary>
    Ambush,
    /// <summary>
    /// Clan Kage's Smoke bombs: matching units can throw a smoke bomb at their feet (see <see cref="SmokeCommand"/>):
    /// for a few seconds nobody in the cloud can be seen through the fog of war by its enemies, nor fight or be fought
    /// unit to unit. The numbers are in the role table (<see cref="CombatRules.Smoke"/>).
    /// </summary>
    SmokeBombs,
    /// <summary>
    /// Clan Kage's Caltrops: matching units can scatter caltrops at their feet (see <see cref="CaltropsCommand"/>): for a
    /// while, enemy units on them are cut and hobbled, and with fog of war on their enemies do not see them. The numbers
    /// are in the role table (<see cref="CombatRules.Caltrops"/>).
    /// </summary>
    Caltrops,
    /// <summary>
    /// Clan Kage's Shadow step: matching units can step through the shadows, with the units of theirs round them, to a
    /// spot their side has seen (see <see cref="ShadowStepCommand"/>). The numbers are in the role table
    /// (<see cref="CombatRules.ShadowStep"/>).
    /// </summary>
    ShadowStep,
    /// <summary>
    /// Clan Kage's Saboteurs: matching units can sabotage an enemy building, so it does no work for a while and goods in
    /// it spoil (see <see cref="SabotageCommand"/>). The numbers are in the role table (<see cref="CombatRules.Sabotage"/>).
    /// </summary>
    Sabotage,
    /// <summary>
    /// Clan Kage's Wall climbing: matching units can climb up or down a wall, gate, tower or cliff without a ladder (see
    /// <see cref="ClimbCommand"/>). The numbers are in the role table (<see cref="CombatRules.Climb"/>).
    /// </summary>
    WallClimbing,
    /// <summary>
    /// Clan Kage's Cut roads: matching units can tear up a stretch of road into stone rubble, so it slows whoever walks it
    /// instead of speeding them (see <see cref="CutRoadCommand"/>). The numbers are in the role table
    /// (<see cref="CombatRules.CutRoads"/>).
    /// </summary>
    CutRoads,
    /// <summary>
    /// Clan Kage's Plague: matching units' blows that land make the enemy unit struck sick; it loses hit points and passes
    /// the sickness to its own side's units beside it (see <c>Units/CombatSystem.Plague.cs</c>). The numbers are in the
    /// role table (<see cref="CombatRules.Plague"/>).
    /// </summary>
    Plague,
    /// <summary>
    /// The Fey's Glamour: matching units can weave illusions round them (see <see cref="GlamourCommand"/>), decoys that
    /// look like one of the player's units, strike for nothing and fade at the first blow. The numbers are in the role
    /// table (<see cref="CombatRules.Glamour"/>).
    /// </summary>
    Glamour,
    /// <summary>
    /// The Fey's Fairy paths: the player's units standing by one of their finished fairy rings can step through it to
    /// another (see <see cref="FairyPathCommand"/>). The numbers are in the role table (<see cref="CombatRules.FairyPaths"/>).
    /// </summary>
    FairyPaths,
    /// <summary>
    /// Clan Kage's Blinding dark: matching units can cast a pall of darkness on a spot near them (see
    /// <see cref="DarknessCommand"/>): enemies in it see and fight nothing further than right beside them, and it counts
    /// as shadow. The numbers are in the role table (<see cref="CombatRules.Darkness"/>).
    /// </summary>
    Darkness,
    /// <summary>
    /// Clan Kage's Curse of ruin: matching units can curse a rival building near them (see <see cref="CurseCommand"/>):
    /// for a while every hit on it lands harder and its owner cannot repair it. The numbers are in the role table
    /// (<see cref="CombatRules.Curse"/>).
    /// </summary>
    Curse,
    /// <summary>
    /// The Fey's Enchanted sleep: matching units can cast a sleep on a spot near them (see <see cref="SlumberCommand"/>):
    /// enemy units there neither walk, fight nor work until it wears off or they are hurt. The numbers are in the role
    /// table (<see cref="CombatRules.Slumber"/>).
    /// </summary>
    Slumber,
    /// <summary>
    /// The Dwarves' Runes of warding: matching units can carve a rune of warding on a spot near them (see
    /// <see cref="WardCommand"/>): blows landing on their side's units standing on it deal less. The numbers are in the
    /// role table (<see cref="CombatRules.Ward"/>).
    /// </summary>
    Ward,
    /// <summary>
    /// The Deepfolk's Swarm frenzy: each matching unit of the player's strikes the effect's <see cref="TechEffect.Percent"/>
    /// harder for each other matching unit of theirs within <see cref="TechEffect.Radius"/> columns of it, up to
    /// <see cref="TechEffect.Most"/> percent (see <c>Units/CombatSystem.Swarm.cs</c>).
    /// </summary>
    Swarm,
    /// <summary>
    /// The Settlers' Watch bell: the player's town halls can ring the bell (see <see cref="RingBellCommand"/>): for the
    /// effect's <see cref="TechEffect.Ticks"/> the player's workers within <see cref="TechEffect.Radius"/> columns of the hall
    /// drop their work and defend the town, their blows dealing <see cref="TechEffect.Percent"/> more, and they do not
    /// break; then they go back to work. The hall's bell then rests <see cref="TechEffect.Wait"/> ticks, counted from the
    /// ringing (see <c>Units/CombatSystem.Bell.cs</c>).
    /// </summary>
    TownBell,
    /// <summary>
    /// The Elves' Forest veil: a unit of the player's standing still within the effect's <see cref="TechEffect.Radius"/>
    /// columns of a tree trunk is hidden, as Clan Kage's shinobi are (see <see cref="Units.CombatSystem.Veiled"/>): with
    /// fog of war on, its enemies see it only from close by, and their soldiers do not go after it from further off.
    /// </summary>
    Veil,
    /// <summary>
    /// The Dwarves' Shoulder to shoulder: a unit of the player's with at least the effect's <see cref="TechEffect.Amount"/>
    /// others of theirs standing within its <see cref="TechEffect.Radius"/> columns does not break, however low its morale
    /// falls (see <c>Units/CombatSystem.Stubborn.cs</c>); left with fewer, it breaks as any unit does.
    /// </summary>
    Stubborn,
    /// <summary>
    /// The Deepfolk's Corrosive spit: a shot of a matching unit of the player's that lands on an enemy unit splashes it
    /// with acid, and for the effect's <see cref="TechEffect.Ticks"/> every blow and shot landing on it deals
    /// <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.Acid.cs</c>).
    /// </summary>
    Acid,
    /// <summary>
    /// The Orcs' Blood rage: a unit of the player's (not a machine or ship) at or below the effect's
    /// <see cref="TechEffect.Amount"/> percent of its hit points strikes <see cref="TechEffect.Percent"/> harder, on units
    /// and buildings alike (see <c>Units/CombatSystem.BloodRage.cs</c>).
    /// </summary>
    BloodRage,
    /// <summary>
    /// The Fey's Moonlit revels: by night (not at dawn or dusk), a unit of the player's (not a machine or ship) under
    /// the open sky gets back the effect's <see cref="TechEffect.Percent"/> of its most hit points every second, even in
    /// a fight (see <c>Units/CombatSystem.Moonlight.cs</c>).
    /// </summary>
    Moonlight,
    /// <summary>
    /// The Settlers' Veterans' school: a unit the player trains whose type can evolve (it has forms) comes out with the
    /// effect's <see cref="TechEffect.Amount"/> experience (see <see cref="Units.EvolutionSystem.TrainedXp"/>).
    /// </summary>
    Veterans,
    /// <summary>
    /// The Settlers' Mentors: a unit of the player's whose type can evolve (it has forms) earns <see cref="TechEffect.Percent"/>
    /// more experience while another of the player's units that is a form (it evolved from another type) stands within
    /// <see cref="TechEffect.Radius"/> columns (and 4 levels) (see <see cref="Units.EvolutionSystem.Mentored"/>).
    /// </summary>
    Mentors,
    /// <summary>
    /// The Settlers' Heirs of the fallen: when a unit of the player's with experience dies, <see cref="TechEffect.Percent"/>
    /// of its experience passes to the nearest other living unit of theirs whose type can still evolve (it has forms)
    /// within <see cref="TechEffect.Radius"/> columns (and 4 levels) (see <see cref="Units.EvolutionSystem.Bequeath"/>).
    /// </summary>
    Heirs,
    /// <summary>
    /// The Settlers' Shared glory: when a unit of the player's kills an enemy unit, every other living unit of theirs whose
    /// type can still evolve (it has forms) within <see cref="TechEffect.Radius"/> columns (and 4 levels) of the killer
    /// earns <see cref="TechEffect.Amount"/> experience (see <see cref="Units.EvolutionSystem.ShareGlory"/>).
    /// </summary>
    Glory,
    /// <summary>
    /// The Reptilians' Death roll: a melee blow of a unit of the player's (not a machine or ship) standing in the water,
    /// landing on an enemy unit that is in the water too and not amphibious, deals <see cref="TechEffect.Percent"/> more
    /// (see <c>Units/CombatSystem.DeathRoll.cs</c>).
    /// </summary>
    DeathRoll,
    /// <summary>
    /// The Elves' Woodland stride: a unit of the player's (not a machine, cart or ship) within the effect's
    /// <see cref="TechEffect.Radius"/> columns of a tree trunk moves <see cref="TechEffect.Percent"/> faster (see
    /// <c>Units/CombatSystem.Stride.cs</c>).
    /// </summary>
    Stride,
    /// <summary>
    /// The Reptilians' Blood in the water: an enemy unit that is bleeding, within the effect's <see cref="TechEffect.Radius"/>
    /// columns of a unit of the player's standing in the water, is seen by the player through the fog (hidden or not), and
    /// the player's units lying in wait in the water go after it as far as they see (see <c>Units/CombatSystem.Scent.cs</c>).
    /// </summary>
    BloodScent,
    /// <summary>
    /// The Settlers' Forced march: the player's units that fight (not machines or ships) can be pushed on a forced
    /// march (see <see cref="ForcedMarchCommand"/>): for a while they walk faster, then they are winded, walking slower
    /// and striking softer, until they get their breath back. The numbers are in the role table
    /// (<see cref="CombatRules.March"/>; see <c>Units/CombatSystem.March.cs</c>).
    /// </summary>
    ForcedMarch,
    /// <summary>
    /// The Dwarves' Staggering blows: a blow of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>) that lands on an enemy unit staggers it for <see cref="TechEffect.Ticks"/>: it can
    /// neither walk nor strike. Then it cannot be staggered again for <see cref="TechEffect.Wait"/> ticks (see
    /// <c>Units/CombatSystem.Stagger.cs</c>).
    /// </summary>
    Stagger,
    /// <summary>
    /// The Elves' Grasping roots: a hit of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the druids) that lands on an enemy unit standing on dry ground roots it to the spot
    /// for <see cref="TechEffect.Ticks"/>: it cannot walk, but still strikes and shoots what it reaches. Then it cannot be
    /// rooted again for <see cref="TechEffect.Wait"/> ticks (see <c>Units/CombatSystem.Roots.cs</c>).
    /// </summary>
    Entangle,
    /// <summary>
    /// The Fey's Faerie fire: a shot of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the wisps) that lands on an enemy unit outlines it in witchfire for
    /// <see cref="TechEffect.Ticks"/>: it cannot hide or lie in wait, the player sees it through the fog of war, and in the
    /// dark it is seen as far as by day (see <c>Units/CombatSystem.FaerieFire.cs</c>).
    /// </summary>
    FaerieFire,
    /// <summary>
    /// The Orcs' Grisly trophies: an enemy unit killed by a unit of the player's (by a blow, a shot or the bleeding it cut)
    /// shakes its own side's units near it <see cref="TechEffect.Percent"/> more than a death would (see
    /// <c>Units/CombatSystem.Trophies.cs</c>).
    /// </summary>
    Trophies,
    /// <summary>
    /// The Orcs' Feast of the fallen: a unit of the player's (not a machine, ship or illusion) that kills an enemy unit
    /// that bleeds (by a blow, a shot or the bleeding it cut) gets back <see cref="TechEffect.Percent"/> of its most hit
    /// points at once (see <c>Units/CombatSystem.Feast.cs</c>).
    /// </summary>
    Feast,
    /// <summary>
    /// The Orcs' Plunder: a finished enemy building (not a wall, tower or bridge) that falls within a while of the player's
    /// last blow on it gives them <see cref="TechEffect.Percent"/> of each good it cost, into their storage nearest it (see
    /// <c>Units/CombatSystem.Plunder.cs</c>).
    /// </summary>
    Plunder,
    /// <summary>
    /// The Reptilians' Shed tail: a blow or shot (not a splash) that would kill an amphibious unit of the player's whose
    /// tail has grown takes only its tail. It deals nothing, and the unit dashes at <see cref="TechEffect.Percent"/> of its
    /// pace for <see cref="TechEffect.Ticks"/>; its tail grows back <see cref="TechEffect.Wait"/> ticks later (see
    /// <c>Units/CombatSystem.ShedTail.cs</c>).
    /// </summary>
    ShedTail,
    /// <summary>
    /// The Reptilians' Numbing venom: an enemy unit poisoned by a unit of the player's walks at
    /// <see cref="TechEffect.Percent"/> of its pace for as long as the poison lasts (see <c>Units/CombatSystem.Webs.cs</c>).
    /// </summary>
    Numbing,
    /// <summary>
    /// The Deepfolk's Pheromone trails: a unit of the player's (not a machine, cart or ship) leaves its scent on the column
    /// it stands on, and one of theirs on a column another of theirs scented in the last <see cref="TechEffect.Ticks"/>
    /// moves <see cref="TechEffect.Percent"/> faster (see <c>Units/CombatSystem.Trails.cs</c>).
    /// </summary>
    Trails,
    /// <summary>
    /// The Dwarves' Braced crossbows: a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the crossbowmen) that has not moved for <see cref="TechEffect.Ticks"/> is braced, and
    /// its shots deal <see cref="TechEffect.Percent"/> more until it moves again (see <c>Units/CombatSystem.Brace.cs</c>).
    /// </summary>
    Brace,
    /// <summary>
    /// The Elves' Far shot: a shot of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the elf archers) that lands on an enemy unit at least <see cref="TechEffect.Radius"/>
    /// columns away deals <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.FarShot.cs</c>).
    /// </summary>
    FarShot,
    /// <summary>
    /// The Deepfolk's Hive larder: a unit of the player's that dies in a fight and cost food to train (not an illusion)
    /// gives back <see cref="TechEffect.Percent"/> of the food one of it cost (its batch's food over the batch) into the
    /// player's storage nearest where it fell (see <c>Units/CombatSystem.Larder.cs</c>).
    /// </summary>
    Larder,
    /// <summary>
    /// Clan Kage's Night runners: a shadowborn unit of the player's (not a machine, cart or ship) out of the daylight (by
    /// night, at dawn or dusk, underground, in the shadowed wilds or in a pall of darkness) moves
    /// <see cref="TechEffect.Percent"/> faster (see <c>Units/CombatSystem.NightRun.cs</c>).
    /// </summary>
    NightRun,
    /// <summary>
    /// The Fey's Mischief: a blow of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the sprites) that lands on an enemy unit fighting another unit deals
    /// <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.Mischief.cs</c>).
    /// </summary>
    Mischief,
    /// <summary>
    /// The Settlers' Camp followers: a unit of the player's out of the fight within <see cref="TechEffect.Radius"/> columns
    /// (and 4 levels) of one of the player's carts heals as at home, at the home rate, its wounds bound (see
    /// <c>Units/CombatSystem.Camp.cs</c>).
    /// </summary>
    CampFollowers,
    /// <summary>
    /// The Dwarves' Tunnel fighters: a blow or shot of a unit of the player's (not a machine, cart or ship) standing
    /// underground (something solid over it) that lands on an enemy unit deals <see cref="TechEffect.Percent"/> more (see
    /// <c>Units/CombatSystem.TunnelFight.cs</c>).
    /// </summary>
    TunnelFight,
    /// <summary>
    /// The Reptilians' Sun-warmed blood: a cold-blooded unit of the player's (not a machine, cart or ship) standing in the
    /// daylight and not chilled strikes <see cref="TechEffect.Percent"/> harder (see <c>Units/CombatSystem.SunWarmed.cs</c>).
    /// </summary>
    SunWarmed,
    /// <summary>
    /// The Elves' Barkskin: a unit of the player's (not a machine, cart or ship) within the effect's
    /// <see cref="TechEffect.Radius"/> columns of a tree trunk takes <see cref="TechEffect.Percent"/> less from every hit
    /// (see <c>Units/CombatSystem.Barkskin.cs</c>).
    /// </summary>
    Barkskin,
    /// <summary>
    /// The Settlers' Hearth and home: a unit of the player's (not a machine, cart or ship) within the effect's
    /// <see cref="TechEffect.Radius"/> columns of one of their finished town halls or houses takes
    /// <see cref="TechEffect.Percent"/> less from every hit (see <c>Units/CombatSystem.Hearth.cs</c>).
    /// </summary>
    Hearth,
    /// <summary>
    /// The Deepfolk's Teeming brood: every batch of a unit of the player's that hatches several at once
    /// (<see cref="UnitDef.Batch"/> more than 1) hatches <see cref="TechEffect.Amount"/> more, for the same cost and time
    /// (see <c>EconomySystem.BatchOf</c>).
    /// </summary>
    Teeming,
    /// <summary>
    /// The Fey's Ring dance: a unit hostile to the player (not a ship) standing within <see cref="TechEffect.Radius"/>
    /// columns of the footprint of one of the player's finished fairy rings, and within 3 levels of it, is caught in the
    /// dance and walks at <see cref="TechEffect.Percent"/> of its pace (see <c>Units/CombatSystem.RingDance.cs</c>).
    /// </summary>
    RingDance,
    /// <summary>
    /// The Dwarves' Deep-hewn stone: every hit on a building of the player's deals <see cref="TechEffect.Percent"/> less
    /// (see <c>Units/CombatSystem.HewnStone.cs</c>).
    /// </summary>
    HewnStone,
    /// <summary>
    /// Clan Kage's Lick their wounds: a unit of the player's that is hiding (<c>CombatSystem.Hiding</c>: standing still
    /// with camouflage) gets back <see cref="TechEffect.Percent"/> of its most hit points every second, without waiting
    /// out the recovery delay (see <c>Units/CombatSystem.LickWounds.cs</c>).
    /// </summary>
    LickWounds,
    /// <summary>
    /// Clan Kage's Shadow dance: a blow or shot (not a blast's splash) on a unit of the player's with camouflage that stands
    /// out of the daylight misses <see cref="TechEffect.Percent"/> of the time (see <c>Units/CombatSystem.ShadowDance.cs</c>).
    /// </summary>
    ShadowDance,
    /// <summary>
    /// Clan Kage's Watchers in the dark: a unit of the player's that is hiding (<c>CombatSystem.Hiding</c>: standing still
    /// with camouflage) sees <see cref="TechEffect.Percent"/> further, through the fog of war and for finding enemies (see
    /// <c>Units/CombatSystem.Watchers.cs</c>).
    /// </summary>
    Watchers,
    /// <summary>
    /// The Orcs' Run them down: a blow or shot of a unit of the player's on an enemy unit that is routing (its morale
    /// broken, running home) deals <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.RunDown.cs</c>).
    /// </summary>
    RunDown,
    /// <summary>
    /// The Dwarves' Giant-slayers: a blow or shot of a unit of the player's on an enemy unit whose kind has
    /// <see cref="TechEffect.Amount"/> or more hit points (not a machine or ship) deals <see cref="TechEffect.Percent"/>
    /// more (see <c>Units/CombatSystem.GiantSlayer.cs</c>).
    /// </summary>
    GiantSlayer,
    /// <summary>
    /// The Dwarves' Bring down the roof: units of these types (a <see cref="TechEffect.Role"/> or <see cref="TechEffect.Unit"/>)
    /// knock the props out from under the roof of a tunnel or cave near them, and it comes down on whoever is under it (see
    /// <c>Units/CombatSystem.CaveIn.cs</c>, <see cref="CaveInRules"/>).
    /// </summary>
    CaveIn,
    /// <summary>
    /// The Fey's Fairy tithe: an enemy unit that bleeds (not a machine, ship, golem, illusion or wild monster) killed by a
    /// unit of the player's gives the player <see cref="TechEffect.Amount"/> mana (see <c>Units/CombatSystem.Tithe.cs</c>).
    /// </summary>
    Tithe,
    /// <summary>
    /// Clan Kage's Lone blade: a unit of the player's with no other unit of theirs within <see cref="TechEffect.Radius"/>
    /// columns strikes <see cref="TechEffect.Percent"/> harder (see <c>Units/CombatSystem.LoneBlade.cs</c>).
    /// </summary>
    LoneBlade,
    /// <summary>
    /// The Orcs' The horde: a unit of the player's (not a machine, cart or ship) with at least <see cref="TechEffect.Amount"/>
    /// other units of theirs within <see cref="TechEffect.Radius"/> columns strikes <see cref="TechEffect.Percent"/> harder
    /// (see <c>Units/CombatSystem.Horde.cs</c>).
    /// </summary>
    Horde,
    /// <summary>
    /// The Settlers' Combined arms: a fighting unit of the player's (not a machine or ship) with units of theirs of at
    /// least <see cref="TechEffect.Amount"/> other fighting roles within <see cref="TechEffect.Radius"/> columns strikes
    /// <see cref="TechEffect.Percent"/> harder (see <c>Units/CombatSystem.CombinedArms.cs</c>).
    /// </summary>
    CombinedArms,
    /// <summary>
    /// The Dwarves' Avenge the fallen: when a unit of the player's (not a machine, cart or ship) falls, every unit of theirs
    /// (not a machine, cart or ship) within <see cref="TechEffect.Radius"/> columns strikes <see cref="TechEffect.Percent"/>
    /// harder for <see cref="TechEffect.Ticks"/> (see <c>Units/CombatSystem.Vengeance.cs</c>).
    /// </summary>
    Vengeance,
    /// <summary>
    /// The Orcs' Bloodlust: a unit of the player's (not a machine, cart or ship) that kills an enemy unit moves
    /// <see cref="TechEffect.Percent"/> faster for <see cref="TechEffect.Ticks"/> (see <c>Units/CombatSystem.Bloodlust.cs</c>).
    /// </summary>
    Bloodlust,
    /// <summary>
    /// The Reptilians' Low in the water: a shot (or a shot's splash) of a ranged unit that lands on an amphibious unit of
    /// the player's standing with its feet in the water deals <see cref="TechEffect.Percent"/> less (see
    /// <c>Units/CombatSystem.LowWater.cs</c>).
    /// </summary>
    LowWater,
    /// <summary>
    /// The Orcs' Thick hides: a shot (or a shot's splash) of a ranged unit that lands on a unit of the player's deals
    /// <see cref="TechEffect.Percent"/> less (see <c>Units/CombatSystem.ThickHides.cs</c>).
    /// </summary>
    ThickHides,
    /// <summary>
    /// The Reptilians' Swift swimmers: an amphibious unit of the player's (not a machine, cart or ship) moving with its
    /// feet in the water moves <see cref="TechEffect.Percent"/> faster (see <c>Units/CombatSystem.Swim.cs</c>).
    /// </summary>
    Swim,
    /// <summary>
    /// The Reptilians' Torpor: a cold-blooded unit of the player's that is chilled (<c>CombatSystem.Chilled</c>: in the
    /// cold of the night or the hills and not by their basking stones) takes <see cref="TechEffect.Percent"/> less from
    /// every blow and shot (see <c>Units/CombatSystem.Torpor.cs</c>).
    /// </summary>
    Torpor,
    /// <summary>
    /// The Elves' Starsight: a unit of the player's (not a machine, cart or ship) is not held back by the dark: from dusk
    /// to dawn it sees as far as by day and its shots miss no more often than by day (see
    /// <c>Units/CombatSystem.Starsight.cs</c>).
    /// </summary>
    Starsight,
    /// <summary>
    /// The Deepfolk's Terror from below: a unit of the player's that bursts up out of the ground (see
    /// <see cref="Units.CombatSystem.Bursting"/>) shakes every hostile unit within the effect's
    /// <see cref="TechEffect.Radius"/> columns: each loses <see cref="TechEffect.Amount"/> morale, up to
    /// <see cref="TechEffect.Most"/> from all the hive's units coming up in the same tick (see
    /// <c>Units/CombatSystem.Terror.cs</c>).
    /// </summary>
    Terror,
    /// <summary>
    /// The Elves' Return to the wood: a unit of the player's (not a machine, cart or ship) that falls leaves a full-grown
    /// tree where it lay, as a treant does, if the ground has room (see <c>Units/CombatSystem.Treants.cs</c>).
    /// </summary>
    ReturnToWood,
    /// <summary>
    /// The Deepfolk's Acid blood: a fighting unit of the player's (not a worker, machine, cart or ship) that dies in a fight
    /// bursts, splashing every hostile unit within the effect's <see cref="TechEffect.Radius"/> columns (and 1 level) with
    /// acid as Corrosive spit does: for the effect's <see cref="TechEffect.Ticks"/> every hit on them deals
    /// <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.AcidBlood.cs</c>).
    /// </summary>
    AcidBlood,
    /// <summary>
    /// The Fey's quarry: a blow of a matching unit of the player's (its <see cref="TechEffect.Unit"/> or
    /// <see cref="TechEffect.Role"/>, the wild huntsmen) that lands on an enemy unit at or below
    /// <see cref="TechEffect.Amount"/> percent of its hit points deals <see cref="TechEffect.Percent"/> more (see
    /// <c>Units/CombatSystem.HuntQuarry.cs</c>).
    /// </summary>
    HuntQuarry,
    /// <summary>
    /// The Fey's Will-o'-the-wisp: by night (not at dawn or dusk, and only with day and night on), a shot of a matching
    /// unit of the player's (its <see cref="TechEffect.Unit"/> or <see cref="TechEffect.Role"/>, the wisps) that lands on
    /// an enemy unit deals <see cref="TechEffect.Percent"/> more (see <c>Units/CombatSystem.WillOWisp.cs</c>).
    /// </summary>
    WillOWisp,
    /// <summary>
    /// The Elves' Heartwood: a unit of the player's (not a machine, cart or ship) within the effect's
    /// <see cref="TechEffect.Radius"/> columns of a tree trunk gets back <see cref="TechEffect.Percent"/> of its most hit
    /// points every second, even in a fight (see <c>Units/CombatSystem.Heartwood.cs</c>).
    /// </summary>
    Heartwood,
    /// <summary>
    /// The Deepfolk's Gnawing jaws: a blow struck close up by a unit of the player's at an enemy building (not a shot or a
    /// blast) lands <see cref="TechEffect.Percent"/> harder (see <c>Units/CombatSystem.Gnaw.cs</c>).
    /// </summary>
    Gnaw,
    /// <summary>
    /// The Gravebound's The reaping: their harvest of souls (<see cref="FactionDef.Souls"/>) reaches
    /// <see cref="TechEffect.Percent"/> further (see <c>Economy/EconomySystem.Souls.cs</c>).
    /// </summary>
    Reaping,
    /// <summary>
    /// The Gravebound's Soul-mending: each <see cref="TechEffect.Unit"/> of the player's, every <see cref="TechEffect.Ticks"/>,
    /// gives <see cref="TechEffect.Amount"/> hit points back to the most hurt of the player's dead within
    /// <see cref="TechEffect.Radius"/> blocks, for <see cref="TechEffect.Most"/> souls (mana) a mending (see
    /// <c>Units/CombatSystem.SoulMending.cs</c>).
    /// </summary>
    SoulMending,
    /// <summary>
    /// The Gravebound's Rise again: an enemy soldier with life in it killed by a unit of the player's within
    /// <see cref="TechEffect.Radius"/> columns of one of the player's casters that is one of the dead rises where it fell as a
    /// <see cref="TechEffect.Unit"/> of the player's, while they have the housing (see <c>Units/CombatSystem.SoulMending.cs</c>).
    /// </summary>
    RiseAgain,
}

/// <summary>What a <see cref="TechEffectType.Reveal"/> effect shows on the map.</summary>
public enum MapFeature : byte
{
    /// <summary>The old ruins (the ancient sites).</summary>
    Ruins,
    /// <summary>The monsters' lairs, the caverns' and the deeps' too.</summary>
    Lairs,
    /// <summary>The city-states' towns.</summary>
    Towns,
}

/// <summary>
/// What a player has to do before they can research a discovery tech (the design doc's discovery techs, unlocked
/// only by exploring). Once done, it stays done for the rest of the match.
/// </summary>
public enum Discovery : byte
{
    /// <summary>Not a discovery tech: anyone can research it.</summary>
    None,
    /// <summary>The player's units finished searching an old ruin.</summary>
    Ruin,
    /// <summary>The player's unit got the last of a monster lair's pack.</summary>
    Lair,
    /// <summary>The player broke a city-state's totem and took the town.</summary>
    Town,
    /// <summary>The player's units beat a stone giant guarding a mountain pass (a lair with <see cref="Units.LairDef.Pass"/>).</summary>
    Giant,
    /// <summary>One of the player's units set foot in the deep caves (see <see cref="Economy.EconomySystem.DeepGround"/>).</summary>
    Deeps,
    /// <summary>One of the player's units dug a block of crystal.</summary>
    Crystal,
    /// <summary>The player's unit got the last of a gargoyle roost (a lair whose monster is <see cref="Units.UnitDef.Stone"/>).</summary>
    Gargoyles,
}

/// <summary>One effect of a tech.</summary>
public sealed class TechEffect
{
    public TechEffectType Type { get; init; }
    /// <summary>A percentage for the speed effects, otherwise a count.</summary>
    public int Amount { get; init; }
    /// <summary>
    /// For a housing effect: percent more of the building's own number (besides <see cref="Amount"/>); for a hit point
    /// effect, percent more of the unit's own hit points.
    /// </summary>
    public int Percent { get; init; }
    /// <summary>For unit effects: only units that fight (<see cref="Fights"/>), within the role or unit if one is given.</summary>
    public bool Fighters { get; init; }
    /// <summary>The building type a housing effect applies to.</summary>
    public BuildingDef? Building { get; init; }
    /// <summary>For unit effects: only units of this role.</summary>
    public UnitRole? Role { get; init; }
    /// <summary>For unit effects: only this unit type. With neither a role nor a unit, every unit.</summary>
    public UnitDef? Unit { get; init; }
    /// <summary>For a reveal effect: what it shows.</summary>
    public MapFeature Reveal { get; init; }
    /// <summary>For unit effects: only for players of this faction (null: every faction).</summary>
    public FactionDef? Faction { get; internal set; }
    /// <summary>For felling and prospecting: the ticks of work it takes; for binding wounds, the ticks out of the fight first.</summary>
    public int Ticks { get; init; }
    /// <summary>For a swarm effect: the most percent more it gives, however many are near.</summary>
    public int Most { get; init; }
    /// <summary>For a swarm effect: how many columns off the units it counts may stand.</summary>
    public int Radius { get; init; }
    /// <summary>For the watch bell: ticks, from the ringing, before a hall's bell can be rung again.</summary>
    public int Wait { get; init; }

    /// <summary>True if a unit effect applies to units of this type.</summary>
    public bool AppliesTo(UnitDef def) =>
        (Unit != null ? Unit == def : Role == null || Role == def.Role) && (!Fighters || Fights(def));

    /// <summary>True for a unit that fights: one that can attack, and is no worker, caravan, cart or transport ship.</summary>
    public static bool Fights(UnitDef def) =>
        def.CanAttack && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);

    /// <summary>For a hit point effect: how many more hit points a unit of this type gets.</summary>
    public int HpFor(UnitDef def) => Amount + def.MaxHp * Percent / 100;
}

/// <summary>
/// Static description of a tech: researched once per player at a town hall, one at a time, after the
/// techs it requires. Units and buildings name the techs that unlock them in their own requirements.
/// </summary>
public sealed class TechDef
{
    /// <summary>Position in <see cref="ContentDb.Techs"/>; what research state stores.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>The name of the picture the game shows for it (see the game's <c>UiIcons</c>); the id if not given.</summary>
    public string Icon { get; init; } = "";
    /// <summary>The only faction that can research it; null for every faction.</summary>
    public FactionDef? Faction { get; internal set; }
    /// <summary>What the player must have done before they can research it; <see cref="Discovery.None"/> for most techs.</summary>
    public Discovery Discovery { get; init; }
    /// <summary>What researching it costs, paid when it starts.</summary>
    public GoodAmount[] Cost { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>Clan honour researching it costs, paid when it starts (<c>"honour"</c> in the data; see <see cref="FactionDef.Honour"/>); 0 for none.</summary>
    public int Honour { get; init; }
    /// <summary>Ticks of research at a town hall.</summary>
    public int ResearchTicks { get; init; } = 20 * Simulation.TicksPerSecond;
    /// <summary>Techs the player must have first.</summary>
    public IReadOnlyList<TechDef> Requires { get; internal set; } = Array.Empty<TechDef>();
    public IReadOnlyList<TechEffect> Effects { get; internal set; } = Array.Empty<TechEffect>();
    /// <summary>The longest chain of prerequisites under it: 0 for a tech that needs none. For laying out the tree.</summary>
    public int Depth { get; internal set; }
}
