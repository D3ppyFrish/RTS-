using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What an omen does when it comes (see <see cref="World.OmenSystem"/>).</summary>
public enum OmenKind : byte
{
    /// <summary>A star falls on open ground: it blasts a crater, hurts whoever stands there and leaves crystal in its floor.</summary>
    Star,
    /// <summary>A pack of beasts bursts up from the Heartscar and runs out to make a new den in open country.</summary>
    Flight,
    /// <summary>Folk fleeing the heart make camp in the open country as a new lost band.</summary>
    Refugees,
    /// <summary>By day the sun goes dark for a while, and the rules count it as night.</summary>
    Eclipse,
}

/// <summary>
/// One of the omens of the waking (see <see cref="World.OmenSystem"/>): what it does, the words every player is told
/// when it comes, and its numbers. Defined in <c>data/omens.json</c>.
/// </summary>
public sealed class OmenDef
{
    public required string Id { get; init; }
    public OmenKind Kind { get; init; }
    /// <summary>What every player is told when it comes, as the alert says it ("A star falls from the sky").</summary>
    public required string Name { get; init; }
    /// <summary>A line of the land's story, read on hovering the alert.</summary>
    public string Lore { get; init; } = "";
    /// <summary>A star: crystal blocks left in the crater's floor by the first omen.</summary>
    public int Crystal { get; init; }
    /// <summary>
    /// How much stronger it is for each omen that came before it: more crystal in a star's crater, more beasts in a
    /// fleeing pack.
    /// </summary>
    public int Grow { get; init; }
    /// <summary>A star: the crater's reach (columns from where it lands).</summary>
    public int Radius { get; init; }
    /// <summary>A star: hit points lost by everyone within its crater when it lands (by no one).</summary>
    public int Damage { get; init; }
    /// <summary>A flight: the monsters that flee, the first time the first of them, the next time the next, and round again.</summary>
    public UnitDef[] Beasts { get; internal set; } = System.Array.Empty<UnitDef>();
    /// <summary>Folk fleeing: the band that makes camp (one only an omen brings, see <see cref="BandDef.Omen"/>).</summary>
    public BandDef? Band { get; internal set; }
    /// <summary>An eclipse: how long the sun is dark, in ticks.</summary>
    public int Ticks { get; init; }
    /// <summary>Position in <see cref="ContentDb.Omens"/>.</summary>
    public int Index { get; internal set; }
}
