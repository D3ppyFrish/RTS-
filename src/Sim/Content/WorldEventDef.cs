using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a world event does (see <see cref="World.WorldEventSystem"/>).</summary>
public enum WorldEventKind : byte
{
    /// <summary>A great star falls on the marked spot: a crater with a rich lode of ore in its floor, to fight over.</summary>
    Starfall,
    /// <summary>A great herd crosses the land from one edge to the other, meat for whoever hunts it; it turns on its hunters.</summary>
    Migration,
    /// <summary>A blood moon: the wild's beasts strike harder and come further from their dens, and pay more when cleared.</summary>
    BloodMoon,
    /// <summary>A travelling fair camps on the marked spot: whoever has someone there trades at its good rates while its stock lasts.</summary>
    Fair,
    /// <summary>
    /// A treasure galleon founders out at sea: boats with a deck lying at the wreck haul its hoard up while no enemy
    /// warship is near it, so fleets fight over it.
    /// </summary>
    Wreck,
    /// <summary>
    /// A locust swarm: a living cloud rises on the marked spot and drifts from field to field, stripping farms, orchards,
    /// berry bushes and saplings. Blows and arrows barely touch it; smoke and fire drive it off and burn it
    /// (see <c>World/WorldEventSystem.Locusts.cs</c>).
    /// </summary>
    Locusts,
}

/// <summary>One trade a travelling fair offers (see <see cref="WorldEventDef.Offers"/>): give this, get that, while its lots last.</summary>
public sealed class FairOffer
{
    /// <summary>What the player gives for one lot.</summary>
    public required GoodAmount Give { get; init; }
    /// <summary>What the player gets for one lot.</summary>
    public required GoodAmount Get { get; init; }
    /// <summary>Lots the fair has of it for everyone together.</summary>
    public int Lots { get; init; }
}

/// <summary>
/// One of the world events (see <see cref="World.WorldEventSystem"/>): what it does, what every player is told, and its
/// numbers. Defined in <c>data/events.json</c>.
/// </summary>
public sealed class WorldEventDef
{
    public required string Id { get; init; }
    public WorldEventKind Kind { get; init; }
    /// <summary>Its name as the alerts and the top bar say it ("A great star falls").</summary>
    public required string Name { get; init; }
    /// <summary>A line on what it means for the players, said when it is announced.</summary>
    public string Hint { get; init; } = "";
    /// <summary>A line of the land's story, read on hovering the alert.</summary>
    public string Lore { get; init; } = "";
    /// <summary>Ticks it is announced before it comes.</summary>
    public int WarnTicks { get; init; }
    /// <summary>Ticks it lasts, at the most, once it has come.</summary>
    public int Ticks { get; init; }
    /// <summary>A starfall: the crater's reach (columns); a fair: how near (columns) a unit must be to trade; a wreck: how near (columns) a boat must lie to haul; a locust swarm: how far (columns) the cloud reaches round its middle.</summary>
    public int Radius { get; init; }
    /// <summary>A starfall: hit points lost by everyone in the crater when it lands (by no one).</summary>
    public int Damage { get; init; }
    /// <summary>
    /// A starfall: the blocks of ore left in the crater's floor (gold ore, crystal and iron ore), the first listed nearest the
    /// middle; a wreck: the hoard in its hold, hauled up in the order listed.
    /// </summary>
    public GoodAmount[] Lode { get; init; } = System.Array.Empty<GoodAmount>();
    /// <summary>A migration: the beast the herd is made of (a monster with no lair, and a bounty).</summary>
    public UnitDef? Beast { get; internal set; }
    /// <summary>A migration: beasts in the herd; a wreck: goods each boat at it hauls up every <see cref="World.WorldEventSystem.HaulTicks"/>; a locust swarm: fields it strips before it is gorged and flies off.</summary>
    public int Count { get; init; }
    /// <summary>A blood moon: percent more that wild monsters' blows deal.</summary>
    public int Percent { get; init; }
    /// <summary>A blood moon: percent further the lairs' packs come out after intruders (their guard radius).</summary>
    public int Guard { get; init; }
    /// <summary>A blood moon: percent more a lair cleared while it lasts pays.</summary>
    public int Reward { get; init; }
    /// <summary>A locust swarm: its strength when it rises (what smoke and fire have to burn away).</summary>
    public int Strength { get; init; }
    /// <summary>A fair: what it trades.</summary>
    public FairOffer[] Offers { get; init; } = System.Array.Empty<FairOffer>();
    /// <summary>Position in <see cref="ContentDb.WorldEvents"/>.</summary>
    public int Index { get; internal set; }
}
