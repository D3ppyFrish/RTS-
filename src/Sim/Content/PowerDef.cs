namespace Rts.Sim.Content;

/// <summary>
/// What a faction's power does when it lands (see <see cref="Units.PowerSystem"/> and "Faction powers" in docs/rules.md).
/// </summary>
public enum PowerKind : byte
{
    /// <summary>The Settlers' Hour of Legends: a banner that heals and rallies their units round it and makes them strike harder and stand firmer.</summary>
    Legends,
    /// <summary>The Orcs' Beast-King's roar: enemies round it break and run (but near their own hero), and the Orcs there strike harder.</summary>
    Roar,
    /// <summary>The Deepfolk's hive eruption: a brood bursts out of the soft ground, striking whoever stands over it.</summary>
    Brood,
    /// <summary>The Elves' wake the forest: treants step out of the trees round it and fight, then take root as new trees.</summary>
    Forest,
    /// <summary>The Dwarves' crack the earth: chasms split the ground in a star, and whoever stands round it is thrown down.</summary>
    Quake,
    /// <summary>The Reptilians' swamp rises: the soft ground round it floods, sweeping enemies off their feet.</summary>
    Swamp,
    /// <summary>Clan Kage's night of blades: a great pall of darkness in which the clan strikes harder.</summary>
    Night,
    /// <summary>The Fey's midsummer dream: every enemy round it falls asleep.</summary>
    Dream,
    /// <summary>The Gravebound's the dead walk: the dead claw up out of the ground round it and fight, and the enemy there is struck with dread.</summary>
    Graves,
}

/// <summary>
/// A faction's power (<c>"power"</c> in <c>data/factions.json</c>): one spectacular move, charged by playing the faction its
/// own way, aimed at a spot, warned of to everyone, then landing (see <see cref="Units.PowerSystem"/>). The charge sources
/// are in charge points (<see cref="Units.PowerSystem.Full"/> fills it): per 100 hit points or 100 mana, or per event.
/// </summary>
public sealed class PowerDef
{
    public PowerKind Kind { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>Columns round the spot it reaches.</summary>
    public int Radius { get; init; } = 12;
    /// <summary>Ticks between the casting and its landing, while everyone sees it coming.</summary>
    public int WarnTicks { get; init; } = 5 * Simulation.TicksPerSecond;
    /// <summary>Ticks its effect lasts once it lands (the banner, the blood up, the brood, the flood, the dark, the sleep).</summary>
    public int Ticks { get; init; } = 20 * Simulation.TicksPerSecond;
    /// <summary>How strong it is: a percent (heal, attack), or damage (brood, swamp), as its kind says.</summary>
    public int Amount { get; init; }
    /// <summary>Most units it makes (brood, treants); 0 for kinds that make none.</summary>
    public int Most { get; init; }
    /// <summary>The unit it makes (brood, treants), or null.</summary>
    public string? Unit { get; init; }

    /// <summary>Charge per 100 hit points its units take off enemy units.</summary>
    public int PerDamage { get; init; }
    /// <summary>Charge per 100 hit points its ranged units take off enemy units (on top of <see cref="PerDamage"/>).</summary>
    public int PerRanged { get; init; }
    /// <summary>Charge per 100 hit points its units take off enemy units while standing in water (on top of <see cref="PerDamage"/>).</summary>
    public int PerWater { get; init; }
    /// <summary>Charge per 100 hit points its units lose to enemies.</summary>
    public int PerTaken { get; init; }
    /// <summary>Charge per enemy unit its units kill.</summary>
    public int PerKill { get; init; }
    /// <summary>Charge per unit of its own lost to enemies.</summary>
    public int PerLoss { get; init; }
    /// <summary>Charge per monster its units beat and tame.</summary>
    public int PerTame { get; init; }
    /// <summary>Charge per unit trained (each of a batch counting).</summary>
    public int PerTrained { get; init; }
    /// <summary>Charge per 100 mana spent.</summary>
    public int PerMana { get; init; }
    /// <summary>Charge per point of clan honour earned.</summary>
    public int PerHonour { get; init; }
}
