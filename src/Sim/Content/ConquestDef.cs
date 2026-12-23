using System;
using System.Collections.Generic;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>A computer rival that holds a region of the conquest (see <see cref="ConquestRegionDef.Rivals"/>).</summary>
public sealed class ConquestRivalDef
{
    public FactionDef Faction { get; internal set; } = null!;
    public AiLevel Level { get; init; } = AiLevel.Normal;
    /// <summary>Its leader, or null for one left to chance.</summary>
    public LeaderDef? Leader { get; internal set; }
}

/// <summary>
/// A region of the conquest map (<c>data/conquest.json</c>, see <see cref="World.ConquestRun"/> and "Conquest" in
/// docs/rules.md): one battle, against the rivals who hold it, on its own land (the run's seed and the region's place
/// make its map, the same each time it is fought), with its own twist (fog, night, the Awakening, world events,
/// ancient sites). Taking it opens the regions it borders.
/// </summary>
public sealed class ConquestRegionDef
{
    /// <summary>Position in <see cref="ContentDb.Regions"/>.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>A few lines on the region for the conquest map.</summary>
    public string Description { get; init; } = "";
    /// <summary>What is different about the battle there, in a few words ("Thick fog and long nights").</summary>
    public string Twist { get; init; } = "";
    /// <summary>Where it is drawn on the map, in percent of its width and height.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    /// <summary>The regions it borders (both ways: a link is read from either end).</summary>
    public IReadOnlyList<ConquestRegionDef> Links { get; internal set; } = Array.Empty<ConquestRegionDef>();
    /// <summary>A region that can be attacked from the start, with nothing taken.</summary>
    public bool Start { get; init; }
    /// <summary>The last region: taking it wins the conquest.</summary>
    public bool Final { get; init; }
    public IReadOnlyList<ConquestRivalDef> Rivals { get; internal set; } = Array.Empty<ConquestRivalDef>();
    public bool Fog { get; init; }
    public bool DayNight { get; init; }
    public bool Awakening { get; init; }
    public bool WorldEvents { get; init; }
    /// <summary>The ancient sites: holding most of them wins (see <see cref="World.DominionSystem"/>).</summary>
    public bool Dominion { get; init; }
    /// <summary>Goods the rivals start with besides the usual (a rich region, a dug-in foe).</summary>
    public GoodAmount[] RivalGoods { get; init; } = Array.Empty<GoodAmount>();

    /// <summary>True if this region borders <paramref name="other"/>.</summary>
    public bool Borders(ConquestRegionDef other)
    {
        foreach (var l in Links)
            if (l == other) return true;
        foreach (var l in other.Links)
            if (l == this) return true;
        return false;
    }
}

/// <summary>
/// A lasting reward of the conquest (<c>data/boons.json</c>): taking a region offers three, and the one picked is given at
/// the start of every battle after (goods in the town hall, units beside it, already at a veteran rank with
/// <see cref="Valor"/>), or once, for good (<see cref="Banners"/>).
/// </summary>
public sealed class BoonDef
{
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>What it gives, as the player reads it.</summary>
    public string Text { get; init; } = "";
    /// <summary>The icon drawn for it (see the game's UiIcons), or "".</summary>
    public string Icon { get; init; } = "";
    /// <summary>Goods put in the town hall at the start of each battle.</summary>
    public GoodAmount[] Goods { get; init; } = Array.Empty<GoodAmount>();
    /// <summary>Units given beside the start of each battle (base units: the faction's own in their place).</summary>
    public (UnitDef Unit, int Count)[] Units { get; internal set; } = Array.Empty<(UnitDef, int)>();
    /// <summary>Valour the given soldiers start with (see <see cref="CombatSystem.RankValor"/>).</summary>
    public int Valor { get; init; }
    /// <summary>Banners it gives back, once, when picked (see <see cref="World.ConquestRun.Banners"/>).</summary>
    public int Banners { get; init; }
    /// <summary>It can be picked only once in a conquest.</summary>
    public bool Once { get; init; }
}
