using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Heroes and colossi trained at a barracks or siege workshop (Clan Kage's master ninja, paid for in clan honour; the Reptilians' swamp king), at every
// level. Honour comes on its own as its waves kill rival workers and casters, its saboteurs sabotage and its scouts find
// rival town halls. It trains no such hero by the usual weights (see Train and Weight); instead, a barracks that can
// train one trains it as soon as the player has it unlocked, the honour (if any) and the goods for it and has none living
// or queued, before anything else there. The hero then fights in the army as any soldier does (and for itself, see
// hero tactics).
public sealed partial class AiPlayer
{
    /// <summary>
    /// The hero (or other unit costing honour) that barracks b should train now, if any: unlocked, a hero the player
    /// has none of (living or queued), with the honour (and mana) for it in hand and its goods affordable.
    /// </summary>
    private UnitDef? HonourHero(Simulation sim, Building b)
    {
        var econ = sim.Economy;
        bool honour = econ.HonourOf(Player) != null;
        foreach (string id in b.Def.Trains)
        {
            if (!sim.Content.TryGetUnit(id, out var d) || !TrainedAlone(d) || !econ.Unlocked(Player, d)) continue;
            if (d.Honour > 0 && !honour) continue;
            if (d.Colossus != null && Soldiers(sim).Count < ColossusArmy) continue; // a colossus goes with an army, not instead of one
            if (!econ.HasHonour(Player, d.Honour) || (d.OneOfAKind && econ.HeroTaken(Player, d)) || !Affordable(sim, d.Cost)
                || d.Mana > econ.Player(Player).Mana) continue; // the lich is raised for souls (mana) too
            return d;
        }
        return null;
    }

    /// <summary>Trains the hero costing honour at barracks b if it should (see <see cref="HonourHero"/>); true if it did.</summary>
    private bool TrainHonourHero(Simulation sim, Building b, Action<Command> issue)
    {
        if (HonourHero(sim, b) is not { } hero) return false;
        issue(new TrainCommand(Player, b.Id, hero.Id));
        if (Hard) Spend(hero.Cost);
        Note(sim, hero.Honour > 0 ? $"trains its {hero.Name.ToLowerInvariant()} for honour" : $"trains its {hero.Name.ToLowerInvariant()}");
        return true;
    }

    /// <summary>Soldiers it has before it trains its faction's colossus (see <see cref="HonourHero"/>).</summary>
    public const int ColossusArmy = 10;

    /// <summary>True for a unit it trains on its own (see <see cref="TrainHonourHero"/>), not by the usual weights: one costing honour, a hero or a colossus.</summary>
    private static bool TrainedAlone(UnitDef d) => d.Honour > 0 || d.OneOfAKind;
}
