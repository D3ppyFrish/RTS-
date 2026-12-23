using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>
/// One wave of Survival (see <see cref="World.SurvivalSystem"/>): its name, the wild monsters in it, whether it is a
/// boss wave, the goods it leaves when beaten, and whether it comes round again after the last. Defined in
/// <c>data/waves.json</c>.
/// </summary>
public sealed class WaveDef
{
    public required string Id { get; init; }
    /// <summary>What the player is told of it ("Wolves out of the woods").</summary>
    public required string Name { get; init; }
    /// <summary>The monsters in it and how many of each, in the order written.</summary>
    public (UnitDef Unit, int Count)[] Units { get; internal set; } = System.Array.Empty<(UnitDef, int)>();
    /// <summary>A boss wave: a longer quiet after it and more score.</summary>
    public bool Boss { get; init; }
    /// <summary>Comes round again, stronger, after the last wave.</summary>
    public bool Repeat { get; init; }
    /// <summary>Goods put in the town hall once it is beaten.</summary>
    public GoodAmount[] Reward { get; init; } = System.Array.Empty<GoodAmount>();
    /// <summary>Position in <see cref="ContentDb.Waves"/>.</summary>
    public int Index { get; internal set; }
}
