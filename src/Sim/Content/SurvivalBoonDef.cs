using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a boon of Survival does (see <see cref="SurvivalBoonDef"/>, <see cref="World.SurvivalSystem"/>).</summary>
public enum SurvivalBoonKind : byte
{
    /// <summary>Head money: every monster of the waves killed pays <see cref="SurvivalBoonDef.Percent"/> percent of its score in gold.</summary>
    Bounty,
    /// <summary>Blasting powder: every monster of the waves that falls bursts, <see cref="SurvivalBoonDef.Damage"/> to the other monsters within <see cref="SurvivalBoonDef.Radius"/> columns.</summary>
    Burst,
    /// <summary>Gravecaller: every <see cref="SurvivalBoonDef.Every"/>th monster of the waves killed rises as one of the player's <see cref="SurvivalBoonDef.Unit"/> (at most <see cref="SurvivalBoonDef.Count"/> standing).</summary>
    Grave,
    /// <summary>Beast-binder: <see cref="SurvivalBoonDef.Count"/> of every wave's strongest kind come out of the wild on the player's side.</summary>
    Turncoat,
    /// <summary>Call to arms: when a wave comes, <see cref="SurvivalBoonDef.Count"/> of the player's own soldiers (their <see cref="SurvivalBoonDef.Unit"/>) join at the town hall, one more every tenth wave; they go home once the waves out are beaten.</summary>
    Muster,
    /// <summary>Stone ward: the player's buildings take <see cref="SurvivalBoonDef.Percent"/> percent less from the waves.</summary>
    Bulwark,
    /// <summary>Blood oath: the player's units heal <see cref="SurvivalBoonDef.Percent"/> percent of what they deal to the waves.</summary>
    BloodOath,
    /// <summary>Headsman: the player's blows finish off a monster of the waves left at or under <see cref="SurvivalBoonDef.Percent"/> percent (not a boss).</summary>
    Headsman,
    /// <summary>Storm-caller: every <see cref="SurvivalBoonDef.Every"/> seconds a wave is out, a bolt falls on its biggest monster, <see cref="SurvivalBoonDef.Damage"/> within <see cref="SurvivalBoonDef.Radius"/> columns.</summary>
    Storm,
    /// <summary>Gilded horde: every wave after has <see cref="SurvivalBoonDef.Percent"/> percent more monsters, and leaves <see cref="SurvivalBoonDef.Reward"/> percent more goods and score.</summary>
    Greed,
    /// <summary>Hearth: when a wave is beaten every unit of the player's is healed whole, morale and all.</summary>
    Hearth,
    /// <summary>Long horns: warnings twice as early, and the quiet after a wave <see cref="SurvivalBoonDef.Percent"/> percent longer.</summary>
    Respite,
}

/// <summary>
/// A boon of Survival (<c>data/survivalboons.json</c>): after every wave beaten the survivor is dealt three and picks one,
/// which lasts the rest of the run (see "Survival" in docs/rules.md). Boons of a kind held more than once add up.
/// </summary>
public sealed class SurvivalBoonDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>What it does, as the player is told it.</summary>
    public required string Text { get; init; }
    /// <summary>The picture shown for it (see the game's UiIcons).</summary>
    public string Icon { get; init; } = "";
    public SurvivalBoonKind Kind { get; init; }
    /// <summary>Dealt only after a boss wave, three of these.</summary>
    public bool Rare { get; init; }
    /// <summary>Not dealt again once held.</summary>
    public bool Once { get; init; }
    public int Percent { get; init; }
    public int Reward { get; init; }
    public int Damage { get; init; }
    public int Radius { get; init; }
    public int Every { get; init; }
    public int Count { get; init; }
    /// <summary>The unit it raises (<see cref="SurvivalBoonKind.Grave"/>) or calls up (<see cref="SurvivalBoonKind.Muster"/>, the faction's own in its place).</summary>
    public UnitDef? Unit { get; internal set; }
    /// <summary>Position in <see cref="ContentDb.SurvivalBoons"/>.</summary>
    public int Index { get; internal set; }
}

/// <summary>What a twist on a wave of Survival does (see <see cref="WaveTwistDef"/>).</summary>
public enum WaveTwistKind : byte
{
    /// <summary>The wave splits and comes from two bearings at once.</summary>
    Pincer,
    /// <summary>It comes out of the wild half as far out, with half the warning.</summary>
    Close,
    /// <summary>Its monsters take <see cref="WaveTwistDef.Percent"/> percent less.</summary>
    Ironhide,
    /// <summary>Its monsters deal <see cref="WaveTwistDef.Percent"/> percent more.</summary>
    Frenzied,
    /// <summary>Twice as many of its smallest kind.</summary>
    Teeming,
    /// <summary><see cref="WaveTwistDef.Units"/> come with it.</summary>
    Join,
    /// <summary>It carries plunder: <see cref="WaveTwistDef.Percent"/> percent more goods once beaten.</summary>
    Laden,
}

/// <summary>
/// A twist on a wave of Survival (<c>data/wavetwists.json</c>): from the third wave on, every wave but a boss wave comes
/// with one (two from the sixteenth), dealt by the map's seed and told with the warning (see "Survival" in docs/rules.md).
/// </summary>
public sealed class WaveTwistDef
{
    public required string Id { get; init; }
    /// <summary>What the player is told of it ("Ironhide").</summary>
    public required string Name { get; init; }
    public required string Text { get; init; }
    public WaveTwistKind Kind { get; init; }
    /// <summary>The first wave it can come on.</summary>
    public int From { get; init; }
    public int Percent { get; init; }
    /// <summary>The monsters that come with the wave (<see cref="WaveTwistKind.Join"/>).</summary>
    public (UnitDef Unit, int Count)[] Units { get; internal set; } = System.Array.Empty<(UnitDef, int)>();
    /// <summary>Position in <see cref="ContentDb.WaveTwists"/>.</summary>
    public int Index { get; internal set; }
}
