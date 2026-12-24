using System;
using System.Collections.Generic;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a stage of a story mission asks for (see <see cref="MissionStageDef"/>, <see cref="World.CampaignSystem"/>).</summary>
public enum MissionGoal : byte
{
    /// <summary>Have <see cref="MissionStageDef.Count"/> finished buildings of <see cref="MissionStageDef.Building"/>.</summary>
    Build,
    /// <summary>Have <see cref="MissionStageDef.Count"/> soldiers alive (every fighting unit: not workers, caravans, carts or ships).</summary>
    Army,
    /// <summary>Kill or beat every unit of the stage's forces, once all of them have come.</summary>
    Defeat,
    /// <summary>Bring the mission's hero within <see cref="MissionStageDef.Radius"/> columns of the stage's place.</summary>
    Reach,
    /// <summary>Hold out for <see cref="MissionStageDef.Seconds"/> seconds (the town still standing).</summary>
    Hold,
    /// <summary>Knock down the war camp of the map's warlord (see <see cref="MonsterSystem.Warlords"/>).</summary>
    RazeCamp,
    /// <summary>Kill the map's warlord himself.</summary>
    SlayWarlord,
    /// <summary>Win the match: every rival out (or a great work of the player's standing long enough, see <see cref="World.AscendancySystem"/>).</summary>
    Conquer,
    /// <summary>Reap <see cref="MissionStageDef.Count"/> souls from the dying (a faction that harvests souls, the Gravebound) during the stage.</summary>
    Souls,
    /// <summary>The mission's hero bears <see cref="MissionStageDef.Relic"/>.</summary>
    Relic,
    /// <summary>Open (search) a sealed vault in the deep caves: the one nearest the start, made known to the player as the stage starts.</summary>
    Vault,
    /// <summary>Hold <see cref="MissionStageDef.Count"/> city-states' towns at once.</summary>
    Cities,
}

/// <summary>Where a force of a story mission comes after the hero or the town (see <see cref="MissionForceDef.Target"/>).</summary>
public enum MissionTarget : byte
{
    /// <summary>The player's town hall nearest it (another of their buildings once none is left).</summary>
    Hall,
    /// <summary>The mission's hero, wherever they are (the town once the hero is gone).</summary>
    Hero,
}

/// <summary>A line of a story mission's story, said by one of its characters (see <see cref="MissionStageDef.Lines"/>).</summary>
/// <param name="By">Who says it: a name, or "{warlord}" for the map's warlord chief and "{rival}" for the rival's leader.</param>
/// <param name="At">Seconds into its stage that it is said (0: as the stage starts); a line of a force is said as the force comes.</param>
public sealed record MissionLine(string By, string Text, int At = 0);

/// <summary>
/// A force of wild monsters a stage of a story mission sends (see <see cref="MissionStageDef.Forces"/>): what is in it,
/// where it comes from, when, and what it comes for.
/// </summary>
public sealed class MissionForceDef
{
    /// <summary>The monsters in it and how many of each (wild monsters, role monster), in the order written.</summary>
    public (UnitDef Unit, int Count)[] Units { get; internal set; } = Array.Empty<(UnitDef, int)>();
    /// <summary>
    /// Where it comes from: one of the eight bearings round the player's start (0 north, clockwise, as
    /// <see cref="World.SurvivalSystem.BearingNames"/>), <see cref="Distance"/> columns out; or -1 for a place
    /// <see cref="Along"/> percent of the way from the start to the stage's place (an ambush on the road there).
    /// </summary>
    public int Bearing { get; init; } = -1;
    /// <summary>Columns from the start it comes from, with a <see cref="Bearing"/>.</summary>
    public int Distance { get; init; }
    /// <summary>Percent of the way from the start to the stage's place it lies in wait at, without a bearing.</summary>
    public int Along { get; init; }
    /// <summary>Seconds after the stage starts that it comes (with no <see cref="Trigger"/>).</summary>
    public int Delay { get; init; }
    /// <summary>
    /// With more than 0, it lies in wait instead: it comes out once the mission's hero (or any unit of the player's,
    /// with no hero) is within this many columns of where it waits.
    /// </summary>
    public int Trigger { get; init; }
    public MissionTarget Target { get; init; }
    /// <summary>What the player is told as it comes ("Bandits burst from the trees!").</summary>
    public string Text { get; init; } = "";
    /// <summary>The story told as it comes: someone calling it out, or its leader's threat.</summary>
    public IReadOnlyList<MissionLine> Lines { get; init; } = Array.Empty<MissionLine>();
}

/// <summary>One stage of a story mission: what it asks for, what it says as it starts, and the forces it sends.</summary>
public sealed class MissionStageDef
{
    public MissionGoal Goal { get; init; }
    /// <summary>The objective as the player reads it ("Build a barracks").</summary>
    public required string Text { get; init; }
    /// <summary>The building to have, for <see cref="MissionGoal.Build"/>.</summary>
    public BuildingDef? Building { get; internal set; }
    /// <summary>How many, for <see cref="MissionGoal.Build"/>, <see cref="MissionGoal.Army"/>, <see cref="MissionGoal.Souls"/> and <see cref="MissionGoal.Cities"/>.</summary>
    public int Count { get; init; }
    /// <summary>For <see cref="MissionGoal.Army"/>: only units of this type count (the faction's own in its place), or null for every soldier.</summary>
    public UnitDef? Unit { get; internal set; }
    /// <summary>The relic the hero must bear, for <see cref="MissionGoal.Relic"/>.</summary>
    public RelicDef? Relic { get; internal set; }
    /// <summary>Seconds to hold out, for <see cref="MissionGoal.Hold"/>.</summary>
    public int Seconds { get; init; }
    /// <summary>
    /// The stage's place, for <see cref="MissionGoal.Reach"/> (and where a <see cref="MissionGoal.Relic"/> stage's
    /// foe is, if it names one): one of the eight bearings round the start, <see cref="Distance"/>
    /// columns out, or -1 for the start itself (home).
    /// </summary>
    public int Bearing { get; init; } = -1;
    public int Distance { get; init; }
    /// <summary>How near the hero must come to the place, for <see cref="MissionGoal.Reach"/>.</summary>
    public int Radius { get; init; } = 6;
    /// <summary>What the place is called ("the old waystone"), for <see cref="MissionGoal.Reach"/>.</summary>
    public string Place { get; init; } = "";
    /// <summary>Seconds the stage may take; past that the mission is lost (0: no limit).</summary>
    public int Limit { get; init; }
    /// <summary>Goods put in the player's town hall when the stage is done.</summary>
    public GoodAmount[] Reward { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>The story told as the stage starts, in order.</summary>
    public IReadOnlyList<MissionLine> Lines { get; init; } = Array.Empty<MissionLine>();
    /// <summary>The forces the stage sends.</summary>
    public IReadOnlyList<MissionForceDef> Forces { get; init; } = Array.Empty<MissionForceDef>();
}

/// <summary>
/// A story mission of the campaign (<c>data/missions.json</c>, see <see cref="World.CampaignSystem"/> and "Story missions"
/// in docs/rules.md): who the player plays and against whom, how the match is set up, what the player is given, and its
/// stages in order. Winning one opens the next.
/// </summary>
public sealed class MissionDef
{
    /// <summary>Position in <see cref="ContentDb.Missions"/>: the campaign's order.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>A few lines on the mission for the campaign list.</summary>
    public string Description { get; init; } = "";
    /// <summary>The faction the player plays.</summary>
    public FactionDef Faction { get; internal set; } = null!;
    /// <summary>The computer rival's faction, or null for a mission played alone (the rival's start stays empty).</summary>
    public FactionDef? Rival { get; internal set; }
    /// <summary>The computer rival's level.</summary>
    public AiLevel RivalLevel { get; init; } = AiLevel.Normal;
    /// <summary>The computer rival's leader, or null.</summary>
    public LeaderDef? RivalLeader { get; internal set; }
    public bool Fog { get; init; }
    public bool DayNight { get; init; }
    public bool Landfall { get; init; }
    public bool Awakening { get; init; }
    /// <summary>The units given beside the player's start besides the usual (base units, the faction's own in their place).</summary>
    public (UnitDef Unit, int Count)[] Units { get; internal set; } = Array.Empty<(UnitDef, int)>();
    /// <summary>The hero the mission is about (the first of the given units of this type), or null.</summary>
    public UnitDef? Hero { get; internal set; }
    /// <summary>What the hero is called in the story ("Marshal Corwin Hale").</summary>
    public string HeroName { get; init; } = "";
    /// <summary>The mission is lost if the hero falls.</summary>
    public bool KeepHero { get; init; }
    /// <summary>
    /// The warlord's warband at the start (<c>"warband"</c>, 0 for his usual first few): his camp musters this many at once
    /// as he rises, beyond the usual cap, so a mission against him is not won by walking the starting army over to him.
    /// </summary>
    public int Warband { get; init; }
    /// <summary>Goods put in the player's town hall at the start besides the usual.</summary>
    public GoodAmount[] Goods { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>Techs the player knows from the start (and every tech they need before them).</summary>
    public IReadOnlyList<TechDef> Techs { get; internal set; } = Array.Empty<TechDef>();
    /// <summary>A world event announced <see cref="EventAt"/> seconds in (see <see cref="World.WorldEventSystem"/>), or null.</summary>
    public WorldEventDef? Event { get; internal set; }
    public int EventAt { get; init; }
    /// <summary>The campaign it belongs to (its name, "The Ashmane War"); missions of one campaign are played in order.</summary>
    public string Campaign { get; init; } = "";
    /// <summary>The campaign's story in a line or two, for the campaign list (written on its first mission).</summary>
    public string CampaignStory { get; init; } = "";
    /// <summary>The mission before it in its campaign, which opens it once won; null for a campaign's first.</summary>
    public MissionDef? Previous { get; internal set; }
    /// <summary>The mission after it in its campaign, or null for a campaign's last.</summary>
    public MissionDef? Next { get; internal set; }
    /// <summary>Its place in its campaign, from 0.</summary>
    public int Part { get; internal set; }
    public IReadOnlyList<MissionStageDef> Stages { get; init; } = Array.Empty<MissionStageDef>();
    /// <summary>The story told when it is won.</summary>
    public IReadOnlyList<MissionLine> Victory { get; init; } = Array.Empty<MissionLine>();
}
