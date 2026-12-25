using Rts.Sim.Economy;

namespace Rts.Sim.Content;

/// <summary>
/// A ready-made town blueprint (<c>data/blueprints.json</c>): offered to every player, or only to one faction's, beside
/// the blueprints the player saves (see <see cref="Blueprint"/>).
/// </summary>
public sealed class BlueprintDef
{
    public int Index { get; internal set; }
    public required string Id { get; init; }
    /// <summary>What it is, as the player reads it.</summary>
    public string Text { get; init; } = "";
    /// <summary>The faction it is offered to, or null for every faction.</summary>
    public FactionDef? Faction { get; internal set; }
    public required Blueprint Blueprint { get; init; }
}
