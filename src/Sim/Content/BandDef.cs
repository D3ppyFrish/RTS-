using Rts.Sim.Economy;

namespace Rts.Sim.Content;

/// <summary>
/// One of the lost bands camped out in the wild (see <see cref="World.BandSystem"/>): who they are, what they tell,
/// how many join the player whose units talk them round (as workers of that player's faction) and the goods they
/// bring. Defined in <c>data/bands.json</c>.
/// </summary>
public sealed class BandDef
{
    public required string Id { get; init; }
    /// <summary>Who they are, as the alert names them ("a band of woodcutters").</summary>
    public required string Name { get; init; }
    /// <summary>What they tell of how they came to be out here.</summary>
    public string Lore { get; init; } = "";
    /// <summary>How many join, as workers of the player's own faction.</summary>
    public int Workers { get; init; }
    /// <summary>Goods they bring, put into the player's storage nearest the camp.</summary>
    public GoodAmount[] Goods { get; init; } = System.Array.Empty<GoodAmount>();
    /// <summary>
    /// Only an omen brings them (see <see cref="OmenKind.Refugees"/>): no camp of theirs is put out at match setup.
    /// </summary>
    public bool Omen { get; init; }
    /// <summary>Position in <see cref="ContentDb.Bands"/>.</summary>
    public int Index { get; internal set; }
}
