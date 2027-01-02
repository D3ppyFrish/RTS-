namespace Rts.Sim.Content;

/// <summary>What a faction's grand spell does when it lands (see <see cref="Units.GrandSpellSystem"/> and "Grand spells" in docs/rules.md).</summary>
public enum GrandSpellKind : byte
{
    /// <summary>The Settlers' Meteor Storm: burning stones fall over the ring one after another, crushing whoever stands where each lands and blowing craters.</summary>
    Meteors,
    /// <summary>The Orcs' Call of the Wild: trolls burst up out of the ground at the spot, throwing down whoever stands over them, and fight for a while.</summary>
    Beasts,
    /// <summary>The Deepfolk's Acid Rain: a cloud of acid hangs over the ring, eating at the enemies under it and their armour.</summary>
    Acid,
    /// <summary>The Elves' Grasp of the Old Wood: roots burst up and hold every enemy on dry ground in the ring, thorns cutting them while they are held.</summary>
    Grasp,
    /// <summary>The Dwarves' Great Rune: a rune of the mountain carved over the ring, under which their units and buildings take far less.</summary>
    Rune,
    /// <summary>The Reptilians' Marsh Storm: bolts of lightning strike the enemies in the ring one after another, running on through the water.</summary>
    Storm,
    /// <summary>Clan Kage's Mark of a Thousand Blades: every enemy in the ring is marked for death, the clan striking it far harder.</summary>
    Mark,
    /// <summary>The Fey's Wild Hunt: spectral huntsmen ride out of the air at the spot, and the enemy round it quails.</summary>
    Hunt,
    /// <summary>The Gravebound's Reaping: the life is torn out of every living enemy in the ring, mending the dead there, and those it kills rise for the Gravebound.</summary>
    Reaping,
}

/// <summary>
/// A faction's grand spell (<c>"grandSpell"</c> in <c>data/factions.json</c>): a rare, very costly spell its casters work
/// together in a ritual, paid for in mana, warned of to everyone while one of them channels it, and broken if that caster
/// is struck down, put to sleep, frozen, routed or ordered away (see <see cref="Units.GrandSpellSystem"/>).
/// </summary>
public sealed class GrandSpellDef
{
    public GrandSpellKind Kind { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>Mana (the Gravebound: souls) it costs.</summary>
    public int Mana { get; init; } = 300;
    /// <summary>Columns round the spot it reaches.</summary>
    public int Radius { get; init; } = 10;
    /// <summary>Ticks the caster channels it before it lands, while everyone sees it coming.</summary>
    public int ChannelTicks { get; init; } = 4 * Simulation.TicksPerSecond;
    /// <summary>Ticks it works once it lands (the storm, the cloud, the roots, the rune, the mark, the made fighting).</summary>
    public int Ticks { get; init; } = 10 * Simulation.TicksPerSecond;
    /// <summary>Ticks from its landing before its player can work it again.</summary>
    public int WaitTicks { get; init; } = 180 * Simulation.TicksPerSecond;
    /// <summary>How strong it is: damage (a meteor, a bolt, acid or thorns a second, the reaping), or a percent (the rune, the mark), as its kind says.</summary>
    public int Amount { get; init; }
    /// <summary>How many: meteors, bolts, or the most units it makes.</summary>
    public int Most { get; init; }
    /// <summary>The unit it makes (the trolls, the huntsmen, the risen dead), or null.</summary>
    public string? Unit { get; init; }
    /// <summary>
    /// Unit types besides the faction's casters (role caster) that can lead the ritual (<c>"casters"</c>): the Deepfolk, who
    /// train no casters, have their spitters lead it.
    /// </summary>
    public string[] Casters { get; init; } = System.Array.Empty<string>();
}
