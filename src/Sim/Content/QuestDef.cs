using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a quest asks for (see <see cref="World.QuestSystem"/>).</summary>
public enum QuestKind : byte
{
    /// <summary>Clear a monster lair already out on the map, the nearest to the giver of the kinds the quest names.</summary>
    Lair,
    /// <summary>A caravan is stranded out in the wild with beasts round its wagon: drive them off and reach the wagon.</summary>
    Caravan,
    /// <summary>A relic lies out in the wild with beasts round it: take it up and bring its bearer back to the giver.</summary>
    Relic,
}

/// <summary>
/// One of the quests given by people met out in the wild (see <see cref="World.QuestSystem"/>): who gives it, its
/// words, its goal and its reward. Defined in <c>data/quests.json</c>.
/// </summary>
public sealed class QuestDef
{
    public required string Id { get; init; }
    public QuestKind Kind { get; init; }
    /// <summary>The quest's title, as the quest list names it ("The Howling Hollow").</summary>
    public required string Name { get; init; }
    /// <summary>The giver's name ("Old Maren").</summary>
    public required string Giver { get; init; }
    /// <summary>Who the giver is ("a shepherd").</summary>
    public string Who { get; init; } = "";
    /// <summary>What the giver tells on giving the quest; "{way}" stands for the way to the goal ("north-east").</summary>
    public string Story { get; init; } = "";
    /// <summary>What the giver says once it is done.</summary>
    public string Thanks { get; init; } = "";
    /// <summary>A lair quest: the monsters whose lairs it may ask to clear.</summary>
    public UnitDef[] Beasts { get; internal set; } = System.Array.Empty<UnitDef>();
    /// <summary>A caravan or relic quest: the monster whose pack guards the goal (it makes its den there).</summary>
    public UnitDef? Guards { get; internal set; }
    /// <summary>A relic quest: the relic to bring back (one only quests use).</summary>
    public RelicDef? Relic { get; internal set; }
    /// <summary>Goods the giver pays, put into the player's storage nearest the giver.</summary>
    public GoodAmount[] Goods { get; init; } = System.Array.Empty<GoodAmount>();
    /// <summary>A unit type that joins the player (as their own faction's), by the giver; null for none.</summary>
    public UnitDef? Joins { get; internal set; }
    /// <summary>How many of <see cref="Joins"/> join.</summary>
    public int Count { get; init; }
    /// <summary>Position in <see cref="ContentDb.Quests"/>.</summary>
    public int Index { get; internal set; }
}
