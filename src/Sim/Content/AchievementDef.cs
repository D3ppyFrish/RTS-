using Rts.Sim.AI;

namespace Rts.Sim.Content;

/// <summary>How a match was won, for an achievement that asks for one way (see <see cref="AchievementDef.Way"/>).</summary>
public enum WinWay : byte
{
    /// <summary>Any way.</summary>
    Any,
    /// <summary>Every rival out: town halls lost or surrendered.</summary>
    Conquest,
    /// <summary>Most of the ancient sites held long enough (see <see cref="World.DominionSystem"/>).</summary>
    Dominion,
    /// <summary>A great work standing long enough (see <see cref="World.AscendancySystem"/>).</summary>
    Ascendancy,
}

/// <summary>
/// One achievement (issue #407): a goal earned across matches, checked for the player at the keyboard when a match ends
/// (see <see cref="Achievements"/>). Defined in <c>data/achievements.json</c>. Everything it asks for must hold at once;
/// a field the data leaves out asks for nothing. Achievements only read a finished match, so they are not part of the
/// game data's hash.
/// </summary>
public sealed class AchievementDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>How to earn it, as the list says it ("Win a match against a Hard computer player").</summary>
    public string Description { get; init; } = "";
    /// <summary>The picture the game shows for it (a <c>UiIcons</c> name).</summary>
    public string Icon { get; init; } = "star";
    /// <summary>Its place in <see cref="ContentDb.Achievements"/>.</summary>
    public int Index { get; internal set; }

    /// <summary>The player must win the match.</summary>
    public bool Win { get; init; }
    /// <summary>With <see cref="Win"/>: the way they must win.</summary>
    public WinWay Way { get; init; }
    /// <summary>The faction the player must play, or null for any.</summary>
    public FactionDef? Faction { get; init; }
    /// <summary>Every computer rival must play at this level or harder (people count as any level), or null for any.</summary>
    public AiLevel? Level { get; init; }
    /// <summary>At least this many rivals in the match.</summary>
    public int Rivals { get; init; }
    /// <summary>The match must end within this many minutes of match time; 0 for no limit.</summary>
    public int Minutes { get; init; }
    /// <summary>At least this many units killed (rivals' and monsters).</summary>
    public int Kills { get; init; }
    /// <summary>At least this many soldiers at once (by the match statistics' samples).</summary>
    public int PeakArmy { get; init; }
    /// <summary>At least this many buildings finished.</summary>
    public int Built { get; init; }
    /// <summary>At least this many goods gathered from the world, all goods together.</summary>
    public int Gathered { get; init; }
    /// <summary>At least this many techs researched.</summary>
    public int Techs { get; init; }
    /// <summary>At least this many units trained.</summary>
    public int Trained { get; init; }
    /// <summary>At most this many finished buildings lost; -1 for no limit.</summary>
    public int MaxLost { get; init; } = -1;
}
