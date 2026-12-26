using System;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>
/// The design doc's role table, loaded from <c>data/roles.json</c>: which roles each role is strong
/// against, and so which attacks deal extra damage. A role is strong against another if its own row says
/// so, or if the other's row lists it as a weakness. The same file says how fast units out of the fight
/// heal on their own (see <see cref="CombatSystem"/>).
/// </summary>
public sealed class CombatRules
{
    /// <summary>Number of <see cref="UnitRole"/> values; the table has a row and a column for each.</summary>
    public static readonly int RoleCount = Enum.GetValues<UnitRole>().Length;

    private readonly bool[] _strong = new bool[RoleCount * RoleCount];
    private readonly bool[] _structures = new bool[RoleCount];
    private readonly string[] _jobs = new string[RoleCount];

    internal CombatRules()
    {
        Array.Fill(_jobs, "");
    }

    /// <summary>Damage multiplier for an attack on a role it is strong against.</summary>
    public Fix64 Strong { get; internal set; } = Fix64.FromInt(2);

    /// <summary>Damage multiplier for attacks on buildings by roles not strong against structures.</summary>
    public Fix64 Structures { get; internal set; } = Fix64.FromRatio(1, 4);

    /// <summary>
    /// What a close-up blow on a thick wall, gate or tower (see <see cref="Economy.BuildingDef.Thick"/>) is
    /// multiplied by on top of <see cref="Structures"/>, for every role not strong against structures: hacking at
    /// solid stone or timber gets little done.
    /// </summary>
    public Fix64 Thick { get; internal set; } = Fix64.One;

    /// <summary>Ticks a unit must go without hitting anything or being hit before it heals on its own.</summary>
    public int RecoveryDelayTicks { get; internal set; } = 10 * Simulation.TicksPerSecond;

    /// <summary>Percentage of its most hit points a unit out of the fight gets back each second.</summary>
    public Fix64 RecoveryPercent { get; internal set; } = Fix64.FromRatio(1, 4);

    /// <summary>The same for a unit at home: near a town hall or house of its own (see <see cref="HomeRange"/>).</summary>
    public Fix64 HomeRecoveryPercent { get; internal set; } = Fix64.FromInt(2);

    /// <summary>A unit at most this many columns from a town hall or house of its own is at home.</summary>
    public int HomeRange { get; internal set; } = 12;

    /// <summary>
    /// A slash or pierce wound bleeds away this percentage of the hit's damage again, over time, unless it is
    /// stemmed first (see <see cref="CombatSystem"/>).
    /// </summary>
    public int BleedShare { get; internal set; } = 40;

    /// <summary>Hit points each bleeding wound loses a second (a deep wound more, see <see cref="CombatSystem.BleedLoss"/>).</summary>
    public int BleedRate { get; internal set; } = 1;

    /// <summary>Whether bleeding can kill; if not, it stops at 1 hit point.</summary>
    public bool BleedKills { get; internal set; } = true;

    /// <summary>In-game days (see <see cref="Conditions.DayTicks"/>) a full stain of blood takes to fade on a clear day.</summary>
    public Fix64 BloodDays { get; internal set; } = Fix64.One;

    /// <summary>How a shield wall stands up to shots and charges (see <see cref="ShieldWallRules"/>).</summary>
    public ShieldWallRules Wall { get; internal set; } = new();

    /// <summary>How molting heals a hive unit and leaves it soft (see <see cref="MoltRules"/>).</summary>
    public MoltRules Molt { get; internal set; } = new();

    /// <summary>How Clan Kage's smoke bombs hang about (see <see cref="SmokeRules"/>).</summary>
    public SmokeRules Smoke { get; internal set; } = new();

    /// <summary>How far and how hard the Settlers' forced march pushes units (see <see cref="MarchRules"/>).</summary>
    public MarchRules March { get; internal set; } = new();

    /// <summary>How defenders on the walls pour boiling oil (see <see cref="OilRules"/>).</summary>
    public OilRules Oil { get; internal set; } = new();

    /// <summary>How Clan Kage's caltrops cut and hobble (see <see cref="CaltropRules"/>).</summary>
    public CaltropRules Caltrops { get; internal set; } = new();

    /// <summary>How soldiers' field works go up and what they do (see <see cref="FieldWorkRules"/>).</summary>
    public FieldWorkRules FieldWorks { get; internal set; } = new();

    /// <summary>How far and with how many Clan Kage's shadow casters step through the shadows (see <see cref="ShadowStepRules"/>).</summary>
    public ShadowStepRules ShadowStep { get; internal set; } = new();

    /// <summary>How the Fey's enchanters weave illusions (see <see cref="GlamourRules"/>).</summary>
    public GlamourRules Glamour { get; internal set; } = new();

    /// <summary>How the Fey's units step from one fairy ring to another (see <see cref="FairyPathRules"/>).</summary>
    public FairyPathRules FairyPaths { get; internal set; } = new();

    /// <summary>How Clan Kage's saboteurs wreck enemy buildings (see <see cref="SabotageRules"/>).</summary>
    public SabotageRules Sabotage { get; internal set; } = new();

    /// <summary>How Clan Kage's climbers scale walls and cliffs (see <see cref="ClimbRules"/>).</summary>
    public ClimbRules Climb { get; internal set; } = new();

    /// <summary>How Clan Kage's road cutters tear up roads (see <see cref="CutRoadRules"/>).</summary>
    public CutRoadRules CutRoads { get; internal set; } = new();

    /// <summary>How Clan Kage's plague sickens and spreads (see <see cref="PlagueRules"/>).</summary>
    public PlagueRules Plague { get; internal set; } = new();

    /// <summary>How far, how wide and how long Clan Kage's shadow casters cast darkness (see <see cref="DarknessRules"/>).</summary>
    public DarknessRules Darkness { get; internal set; } = new();
    /// <summary>How far, how hard and how long Clan Kage's shadow casters curse buildings (see <see cref="CurseRules"/>).</summary>
    public CurseRules Curse { get; internal set; } = new();
    /// <summary>How far, how wide and how long the Fey's enchanters cast an enchanted sleep (see <see cref="SlumberRules"/>).</summary>
    public SlumberRules Slumber { get; internal set; } = new();
    /// <summary>How far, how wide, how long and how much the Dwarves' runes of warding ward (see <see cref="WardRules"/>).</summary>
    public WardRules Ward { get; internal set; } = new();
    /// <summary>How far, how wide and how often the Dwarves' sappers bring down a roof (see <see cref="CaveInRules"/>).</summary>
    public CaveInRules CaveIn { get; internal set; } = new();

    public bool StrongAgainst(UnitRole attacker, UnitRole target) => _strong[(int)attacker * RoleCount + (int)target];

    public bool StrongAgainstStructures(UnitRole role) => _structures[(int)role];

    /// <summary>The role's job, from the table.</summary>
    public string Job(UnitRole role) => _jobs[(int)role];

    /// <summary>What an attack by one role on another is multiplied by.</summary>
    public Fix64 Multiplier(UnitRole attacker, UnitRole target) => StrongAgainst(attacker, target) ? Strong : Fix64.One;

    /// <summary>What an attack by this role on a building is multiplied by.</summary>
    public Fix64 StructureMultiplier(UnitRole attacker) => StrongAgainstStructures(attacker) ? Fix64.One : Structures;

    internal void SetStrong(UnitRole attacker, UnitRole target) => _strong[(int)attacker * RoleCount + (int)target] = true;

    internal void SetStrongAgainstStructures(UnitRole role) => _structures[(int)role] = true;

    internal void SetJob(UnitRole role, string job) => _jobs[(int)role] = job;
}

/// <summary>
/// The numbers of the shield wall (<c>shieldWall</c> in <c>data/roles.json</c>; see <see cref="CombatSystem"/>):
/// first guesses, for playtesting.
/// </summary>
public sealed class ShieldWallRules
{
    /// <summary>Percent of its damage a shot from the wall's front (or from a side another wall unit covers) deals.</summary>
    public int Front { get; internal set; } = 25;
    /// <summary>Percent of its damage a rider's blow on the wall's front deals.</summary>
    public int Charge { get; internal set; } = 25;
    /// <summary>Percent of that blow's full damage the rider takes itself, thrown back onto the spears.</summary>
    public int Repel { get; internal set; } = 100;
    /// <summary>Ticks a rider thrown back by the wall stands stopped dead, before it can walk or strike again.</summary>
    public int StaggerTicks { get; internal set; } = 2 * Simulation.TicksPerSecond;
    /// <summary>Ticks a unit takes to lower its shield wall before it can walk.</summary>
    public int DropTicks { get; internal set; } = Simulation.TicksPerSecond;
    /// <summary>A wall unit this close (blocks) beside another covers that side of it.</summary>
    public Fix64 Cover { get; internal set; } = Fix64.FromRatio(3, 2);
}

/// <summary>
/// The numbers of molting (<c>molt</c> in <c>data/roles.json</c>; see <see cref="CombatSystem"/>): first guesses, for
/// playtesting.
/// </summary>
/// <summary>
/// Smoke bombs (a tech's <see cref="TechEffectType.SmokeBombs"/> effect, Clan Kage's): a cloud thrown at the thrower's
/// feet hides everyone in it and keeps them out of the fight (see <c>Units/CombatSystem.Smoke.cs</c>).
/// </summary>
public sealed class SmokeRules
{
    /// <summary>How far (columns) the cloud spreads round where it was thrown.</summary>
    public int Radius { get; internal set; } = 3;
    /// <summary>How many levels up or down from where it was thrown the cloud reaches.</summary>
    public int Height { get; internal set; } = 2;
    /// <summary>Ticks the cloud hangs about.</summary>
    public int Ticks { get; internal set; } = 8 * Simulation.TicksPerSecond;
    /// <summary>Ticks a thrower waits, from the throw, before it can throw the next.</summary>
    public int WaitTicks { get; internal set; } = 45 * Simulation.TicksPerSecond;
}

/// <summary>
/// The Settlers' Forced march (a tech's <see cref="TechEffectType.ForcedMarch"/> effect): units pushed on a march walk
/// faster for a while, then are winded, walking slower and striking softer (see <c>Units/CombatSystem.March.cs</c>).
/// </summary>
public sealed class MarchRules
{
    /// <summary>Ticks the march lasts.</summary>
    public int Ticks { get; internal set; } = 20 * Simulation.TicksPerSecond;
    /// <summary>Percent faster a marching unit walks.</summary>
    public int Speed { get; internal set; } = 50;
    /// <summary>Ticks a unit is winded once its march is over.</summary>
    public int WindedTicks { get; internal set; } = 20 * Simulation.TicksPerSecond;
    /// <summary>Percent of its pace a winded unit walks at.</summary>
    public int Pace { get; internal set; } = 70;
    /// <summary>Percent of their damage a winded unit's blows and shots deal.</summary>
    public int Blow { get; internal set; } = 75;
    /// <summary>Ticks a unit waits, from the start of its march, before it can be pushed on the next.</summary>
    public int WaitTicks { get; internal set; } = 90 * Simulation.TicksPerSecond;
}

/// <summary>
/// Boiling oil (every faction, no tech): a unit on its side's wall, gate or tower tips a pot of it onto the enemy at the
/// foot of the wall (see <c>Units/CombatSystem.Oil.cs</c>).
/// </summary>
public sealed class OilRules
{
    /// <summary>Columns from the pourer's column the patch's middle may be.</summary>
    public int Reach { get; internal set; } = 2;
    /// <summary>Columns round its middle the patch covers (a square).</summary>
    public int Radius { get; internal set; } = 1;
    /// <summary>The least crowd worth a pot: a unit counts 1, one raising a ladder 2, a machine 3.</summary>
    public int Least { get; internal set; } = 2;
    /// <summary>Wood each pot costs, from the pourer's side's storage.</summary>
    public int Wood { get; internal set; } = 4;
    /// <summary>Ticks the pot tips before the oil lands.</summary>
    public int WindupTicks { get; internal set; } = Simulation.TicksPerSecond;
    /// <summary>Hit points everyone hostile in the patch loses as the oil lands (no armour stops it).</summary>
    public int Scald { get; internal set; } = 18;
    /// <summary>Hit points a second anyone hostile standing in the burning oil loses.</summary>
    public int Burn { get; internal set; } = 7;
    /// <summary>Ticks the oil burns.</summary>
    public int Ticks { get; internal set; } = 6 * Simulation.TicksPerSecond;
    /// <summary>Percent of the scald and the burn a machine takes.</summary>
    public int Machines { get; internal set; } = 300;
    /// <summary>Ticks a pourer waits, from its pour, before the next.</summary>
    public int WaitTicks { get; internal set; } = 20 * Simulation.TicksPerSecond;
}

/// <summary>
/// Field works (every faction's foot soldiers, no tech): stakes, trenches, barricades and camps a soldier throws up
/// where it stands (see <c>Units/CombatSystem.FieldWorks.cs</c>). Times are ticks, paces and covers percent.
/// </summary>
public sealed class FieldWorkRules
{
    /// <summary>Ticks a soldier takes to drive in a row of sharpened stakes.</summary>
    public int StakesTicks { get; internal set; } = 6 * Simulation.TicksPerSecond;
    /// <summary>Ticks a soldier takes to dig a trench and heap its earth into a bank.</summary>
    public int TrenchTicks { get; internal set; } = 10 * Simulation.TicksPerSecond;
    /// <summary>Ticks a soldier takes to put up a barricade of timber and wicker.</summary>
    public int BarricadeTicks { get; internal set; } = 8 * Simulation.TicksPerSecond;
    /// <summary>Ticks a soldier takes to pitch a camp: a tent, a fire and a ring of stakes.</summary>
    public int CampTicks { get; internal set; } = 12 * Simulation.TicksPerSecond;
    /// <summary>Ticks a finished work stands before it falls into disrepair and is gone.</summary>
    public int LastTicks { get; internal set; } = 240 * Simulation.TicksPerSecond;
    /// <summary>The most works a player has standing (and going up) at once; the oldest goes first.</summary>
    public int Most { get; internal set; } = 32;
    /// <summary>Hit points a work has; enemies standing in it and riders it stops wear it down.</summary>
    public int Hp { get; internal set; } = 30;
    /// <summary>Hit points a rider or a beast that runs onto stakes loses (no armour stops it).</summary>
    public int StakeDamage { get; internal set; } = 12;
    /// <summary>Percent of its pace a rider or beast stopped by stakes moves at while it struggles free.</summary>
    public int StakePace { get; internal set; } = 20;
    /// <summary>Ticks a rider or beast stopped by stakes struggles to get free.</summary>
    public int StakeHobbleTicks { get; internal set; } = 2 * Simulation.TicksPerSecond;
    /// <summary>Percent of its pace a foot soldier picking its way through stakes moves at.</summary>
    public int StakeFootPace { get; internal set; } = 60;
    /// <summary>Hit points stakes lose each time they stop a rider or a beast.</summary>
    public int StakeWear { get; internal set; } = 8;
    /// <summary>Percent less a unit standing in its side's trench takes from shots and blasts.</summary>
    public int TrenchCover { get; internal set; } = 40;
    /// <summary>Percent of its pace an enemy climbing in and out of a trench moves at.</summary>
    public int TrenchPace { get; internal set; } = 55;
    /// <summary>Percent less a unit behind its side's barricade takes from shots and blasts.</summary>
    public int BarricadeCover { get; internal set; } = 30;
    /// <summary>Percent less a unit behind its side's barricade takes from blows in close.</summary>
    public int BarricadeGuard { get; internal set; } = 15;
    /// <summary>Percent of its pace an enemy clambering over a barricade moves at.</summary>
    public int BarricadePace { get; internal set; } = 45;
    /// <summary>Columns round a camp its side's units rest in as if at home.</summary>
    public int CampRadius { get; internal set; } = 4;
}

/// <summary>
/// Caltrops (a tech's <see cref="TechEffectType.Caltrops"/> effect, Clan Kage's): iron spikes scattered at the
/// scatterer's feet that cut and hobble the enemy walking over them (see <c>Units/CombatSystem.Caltrops.cs</c>).
/// </summary>
public sealed class CaltropRules
{
    /// <summary>How far (columns) the spikes lie round where they were scattered.</summary>
    public int Radius { get; internal set; } = 2;
    /// <summary>How many levels up or down from where they were scattered a unit still treads on them.</summary>
    public int Height { get; internal set; } = 1;
    /// <summary>Ticks the spikes lie there.</summary>
    public int Ticks { get; internal set; } = 60 * Simulation.TicksPerSecond;
    /// <summary>Hit points an enemy unit on them loses each second (no armour stops it).</summary>
    public int Damage { get; internal set; } = 3;
    /// <summary>Percent of its pace an enemy unit cut by them walks at while hobbled.</summary>
    public int Pace { get; internal set; } = 50;
    /// <summary>Ticks an enemy unit cut by them stays hobbled (from the last cut).</summary>
    public int HobbleTicks { get; internal set; } = 4 * Simulation.TicksPerSecond;
    /// <summary>Ticks a scatterer waits, from the scattering, before it can scatter more.</summary>
    public int WaitTicks { get; internal set; } = 40 * Simulation.TicksPerSecond;
}

/// <summary>
/// Shadow step (a tech's <see cref="TechEffectType.ShadowStep"/> effect, Clan Kage's shadow casters): a caster takes the
/// units of its side round it through the shadows to a spot its side has seen (see <c>Units/CombatSystem.ShadowStep.cs</c>).
/// </summary>
/// <summary>
/// Glamour (a tech's <see cref="TechEffectType.Glamour"/> effect, the Fey's): a caster weaves illusions of a unit round it,
/// decoys that strike for nothing and fade at the first blow (see <c>Units/CombatSystem.Glamour.cs</c>).
/// </summary>
public sealed class GlamourRules
{
    /// <summary>Illusions a caster weaves at once.</summary>
    public int Count { get; internal set; } = 3;
    /// <summary>The unit (id in <c>data/units.json</c>) the illusions look like.</summary>
    public string Unit { get; internal set; } = "sprite";
    /// <summary>Columns round the caster within which they appear.</summary>
    public int Spread { get; internal set; } = 2;
    /// <summary>Ticks an illusion lasts, if no blow ends it first.</summary>
    public int Ticks { get; internal set; } = 20 * Simulation.TicksPerSecond;
    /// <summary>Mana a weaving costs.</summary>
    public int Mana { get; internal set; } = 15;
    /// <summary>Ticks a caster waits, from the weaving, before it can weave again.</summary>
    public int WaitTicks { get; internal set; } = 40 * Simulation.TicksPerSecond;
}

/// <summary>
/// Fairy paths (a tech's <see cref="TechEffectType.FairyPaths"/> effect, the Fey's): units standing by one of their
/// player's finished fairy rings step through it and out of another (see <c>Units/CombatSystem.FairyPaths.cs</c>).
/// </summary>
public sealed class FairyPathRules
{
    /// <summary>Most columns off a ring's footprint a unit may stand and still step through it.</summary>
    public int Gather { get; internal set; } = 3;
    /// <summary>Most units a ring takes through at once.</summary>
    public int Carry { get; internal set; } = 12;
    /// <summary>Columns round the far ring's footprint within which they come out.</summary>
    public int Spread { get; internal set; } = 3;
    /// <summary>Mana each unit taken through costs.</summary>
    public int Mana { get; internal set; } = 2;
    /// <summary>Ticks a ring rests, once units have gone through it, before it takes more.</summary>
    public int WaitTicks { get; internal set; } = 30 * Simulation.TicksPerSecond;
}

public sealed class ShadowStepRules
{
    /// <summary>Most columns from the caster to where it steps.</summary>
    public int Range { get; internal set; } = 80;
    /// <summary>Columns round the caster within which its side's units step with it.</summary>
    public int Gather { get; internal set; } = 5;
    /// <summary>Most units that step at once, the caster too.</summary>
    public int Carry { get; internal set; } = 8;
    /// <summary>Columns round the spot within which they come out of the shadows.</summary>
    public int Spread { get; internal set; } = 3;
    /// <summary>Mana a step costs.</summary>
    public int Mana { get; internal set; } = 30;
    /// <summary>Ticks a caster waits, from the step, before it can step again.</summary>
    public int WaitTicks { get; internal set; } = 90 * Simulation.TicksPerSecond;
}

/// <summary>
/// Sabotage (a tech's <see cref="TechEffectType.Sabotage"/> effect, Clan Kage's Saboteurs): a saboteur at an enemy
/// building wrecks its works, and it does no work for a while (see <c>Economy/EconomySystem.Sabotage.cs</c>).
/// </summary>
public sealed class SabotageRules
{
    /// <summary>Ticks of work at the building a sabotage takes.</summary>
    public int Ticks { get; internal set; } = 6 * Simulation.TicksPerSecond;
    /// <summary>Columns round the building within which a soldier of its owner's holds the saboteurs off.</summary>
    public int Guard { get; internal set; } = 3;
    /// <summary>Ticks a sabotaged building does no work.</summary>
    public int StallTicks { get; internal set; } = 45 * Simulation.TicksPerSecond;
    /// <summary>Percent of each good inside it that is spoiled.</summary>
    public int Spoil { get; internal set; } = 25;
    /// <summary>Ticks a saboteur waits, from the sabotage, before the next.</summary>
    public int WaitTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

/// <summary>
/// Wall climbing (a tech's <see cref="TechEffectType.WallClimbing"/> effect, Clan Kage's Wall climbing): a climber at the
/// foot of a wall, gate, tower or cliff climbs its face onto the top, or down it, with no ladder (see
/// <c>Economy/EconomySystem.Climb.cs</c>).
/// </summary>
public sealed class ClimbRules
{
    /// <summary>Ticks a climber takes for each level it climbs.</summary>
    public int TicksPerLevel { get; internal set; } = Simulation.TicksPerSecond;
    /// <summary>Most levels a climb goes up or down (at least 2: a single level is a step).</summary>
    public int Height { get; internal set; } = 10;
    /// <summary>Columns round the spot clicked within which a climber looks for a face to climb.</summary>
    public int Reach { get; internal set; } = 2;
}

/// <summary>
/// Cut roads (a tech's <see cref="TechEffectType.CutRoads"/> effect, Clan Kage's Cut roads): a cutter standing on a road
/// tears it up into stone rubble, and the road round it (see <c>Economy/EconomySystem.CutRoads.cs</c>).
/// </summary>
public sealed class CutRoadRules
{
    /// <summary>Ticks of work on the road a cut takes.</summary>
    public int Ticks { get; internal set; } = 5 * Simulation.TicksPerSecond;
    /// <summary>Columns round the cutter's column (a square) whose road is torn up.</summary>
    public int Radius { get; internal set; } = 2;
    /// <summary>Columns round the cutter within which a soldier hostile to it holds the work off.</summary>
    public int Guard { get; internal set; } = 3;
    /// <summary>Ticks a cutter waits, from the cut, before the next.</summary>
    public int WaitTicks { get; internal set; } = 30 * Simulation.TicksPerSecond;
}

/// <summary>
/// The plague (a tech's <see cref="TechEffectType.Plague"/> effect, Clan Kage's Plague): a blow of a carrier's that lands
/// makes the enemy struck sick, and the sick pass it to their own side's units beside them (see
/// <c>Units/CombatSystem.Plague.cs</c>).
/// </summary>
public sealed class PlagueRules
{
    /// <summary>Ticks a unit stays sick.</summary>
    public int Ticks { get; internal set; } = 24 * Simulation.TicksPerSecond;
    /// <summary>Hit points a sick unit loses each second.</summary>
    public int Damage { get; internal set; } = 1;
    /// <summary>Columns within which a sick unit passes the sickness on.</summary>
    public int Spread { get; internal set; } = 2;
    /// <summary>Ticks between a sick unit's passing it on.</summary>
    public int EveryTicks { get; internal set; } = 4 * Simulation.TicksPerSecond;
    /// <summary>Ticks a unit over the sickness (or cured) cannot catch it again.</summary>
    public int ImmuneTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

/// <summary>
/// Blinding dark (a tech's <see cref="TechEffectType.Darkness"/> effect, Clan Kage's shadow casters): a caster casts a pall
/// of darkness on a spot near it, in which its enemies see and fight nothing further off than <see cref="Sight"/> (see
/// <c>Units/CombatSystem.Darkness.cs</c>).
/// </summary>
public sealed class DarknessRules
{
    /// <summary>Most columns from the caster to the spot it casts on.</summary>
    public int Range { get; internal set; } = 10;
    /// <summary>Columns round the spot the pall reaches.</summary>
    public int Radius { get; internal set; } = 4;
    /// <summary>Levels up and down from the spot the pall reaches.</summary>
    public int Height { get; internal set; } = 2;
    /// <summary>Ticks the pall hangs there.</summary>
    public int Ticks { get; internal set; } = 12 * Simulation.TicksPerSecond;
    /// <summary>Columns an enemy in the pall sees (and fights) at most.</summary>
    public int Sight { get; internal set; } = 2;
    /// <summary>Mana a pall costs.</summary>
    public int Mana { get; internal set; } = 20;
    /// <summary>Ticks a caster waits, from the casting, before it can cast again.</summary>
    public int WaitTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

/// <summary>
/// Curse of ruin (a tech's <see cref="TechEffectType.Curse"/> effect, Clan Kage's shadow casters): a caster curses a rival
/// building near it, and for <see cref="Ticks"/> every hit on it deals <see cref="More"/> percent more and its owner cannot
/// repair it (see <c>Units/CombatSystem.Curse.cs</c>).
/// </summary>
public sealed class CurseRules
{
    /// <summary>Most columns from the caster to the building's nearest column.</summary>
    public int Range { get; internal set; } = 10;
    /// <summary>Ticks the curse lasts.</summary>
    public int Ticks { get; internal set; } = 30 * Simulation.TicksPerSecond;
    /// <summary>Percent more that every hit on the cursed building deals.</summary>
    public int More { get; internal set; } = 50;
    /// <summary>Mana a curse costs.</summary>
    public int Mana { get; internal set; } = 25;
    /// <summary>Ticks a caster waits, from the casting, before it can curse again.</summary>
    public int WaitTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

/// <summary>
/// Enchanted sleep (a tech's <see cref="TechEffectType.Slumber"/> effect, the Fey's enchanters): a caster casts a sleep on
/// a spot near it, and up to <see cref="Most"/> units hostile to its side within <see cref="Radius"/> columns and
/// <see cref="Height"/> levels of it fall asleep for <see cref="Ticks"/> (see <c>Units/CombatSystem.Slumber.cs</c>).
/// </summary>
public sealed class SlumberRules
{
    /// <summary>Most columns from the caster to the spot.</summary>
    public int Range { get; internal set; } = 10;
    /// <summary>Columns round the spot within which units fall asleep.</summary>
    public int Radius { get; internal set; } = 3;
    /// <summary>Levels up and down from the spot within which units fall asleep.</summary>
    public int Height { get; internal set; } = 2;
    /// <summary>Ticks the sleep lasts, unless the sleeper is hurt.</summary>
    public int Ticks { get; internal set; } = 10 * Simulation.TicksPerSecond;
    /// <summary>Most units one casting puts to sleep, the nearest the spot first.</summary>
    public int Most { get; internal set; } = 12;
    /// <summary>Mana a casting costs.</summary>
    public int Mana { get; internal set; } = 30;
    /// <summary>Ticks a caster waits, from the casting, before it can cast again.</summary>
    public int WaitTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

/// <summary>
/// Runes of warding (a tech's <see cref="TechEffectType.Ward"/> effect, the Dwarves' runesmiths): a runesmith carves a rune
/// on a spot near it, and every blow landing on a unit of its side (or an ally's) standing on it deals <see cref="Cut"/>
/// percent less (see <c>Units/CombatSystem.Wards.cs</c>).
/// </summary>
public sealed class WardRules
{
    /// <summary>Most columns from the runesmith to the spot it carves on.</summary>
    public int Range { get; internal set; } = 8;
    /// <summary>Columns round the spot the rune wards.</summary>
    public int Radius { get; internal set; } = 3;
    /// <summary>Levels up and down from the spot the rune wards.</summary>
    public int Height { get; internal set; } = 2;
    /// <summary>Ticks the rune glows.</summary>
    public int Ticks { get; internal set; } = 15 * Simulation.TicksPerSecond;
    /// <summary>Percent less a blow on a warded unit deals (after armour and shields).</summary>
    public int Cut { get; internal set; } = 35;
    /// <summary>Mana a rune costs.</summary>
    public int Mana { get; internal set; } = 25;
    /// <summary>Ticks a runesmith waits, from the carving, before it can carve again.</summary>
    public int WaitTicks { get; internal set; } = 50 * Simulation.TicksPerSecond;
}

/// <summary>
/// Bring down the roof (a tech's <see cref="TechEffectType.CaveIn"/> effect, the Dwarves' sappers): a sapper knocks the props
/// out from under the roof of a tunnel or cave near it, and the rock over it falls on whoever is under it (see
/// <c>Units/CombatSystem.CaveIn.cs</c>).
/// </summary>
public sealed class CaveInRules
{
    /// <summary>Most columns from the sapper to the middle of the stretch it brings down.</summary>
    public int Range { get; internal set; } = 8;
    /// <summary>Columns round the middle whose roof comes down.</summary>
    public int Radius { get; internal set; } = 2;
    /// <summary>Most levels from the floor up to the roof that still comes down (a higher roof stays up).</summary>
    public int Reach { get; internal set; } = 4;
    /// <summary>Blocks of rock that come down in each column, from the roof up.</summary>
    public int Depth { get; internal set; } = 2;
    /// <summary>Ticks a sapper waits, from bringing a roof down, before it can bring down the next.</summary>
    public int WaitTicks { get; internal set; } = 60 * Simulation.TicksPerSecond;
}

public sealed class MoltRules
{
    /// <summary>A unit can molt only with at most this percent of its most hit points left.</summary>
    public int Below { get; internal set; } = 25;
    /// <summary>Ticks it takes to shed the shell, standing still and healing back to full.</summary>
    public int Ticks { get; internal set; } = 15 * Simulation.TicksPerSecond;
    /// <summary>Ticks it stays soft after: no armour, slower, hit harder.</summary>
    public int SoftTicks { get; internal set; } = 30 * Simulation.TicksPerSecond;
    /// <summary>Percent of its pace it walks at while soft.</summary>
    public int Pace { get; internal set; } = 60;
    /// <summary>Percent of a hit's damage (after armour, which it has none of) a molting or soft unit takes.</summary>
    public int Tender { get; internal set; } = 150;
}
