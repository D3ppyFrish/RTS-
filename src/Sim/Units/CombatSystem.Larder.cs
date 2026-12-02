using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Deepfolk's Hive larder (a <see cref="Content.TechEffectType.Larder"/> tech, <c>deep_larder</c>; see "Hive larder"
/// in docs/rules.md): a unit of a player who has it that dies in a fight (a blow, a shot, or bleeding out) gives back the
/// effect's <see cref="Content.TechEffect.Percent"/> of the food one of it cost to train (its training cost's food over its
/// batch, rounded down) into its owner's storage nearest where it fell. Nothing comes back for a machine, a cart or a ship (nothing
/// in them to eat), for a unit that cost no food, for an illusion, for a wild monster, or when the player has no storage standing.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units of a hive's eaten by its larder since the match began.</summary>
    public long LarderEaten { get; private set; }

    /// <summary>Food given back since the match began by Hive larder.</summary>
    public long LarderFood { get; private set; }

    /// <summary>
    /// The food unit d gives back to its owner if it dies now, for their Hive larder; 0 if it gives none (it does not
    /// look for a storehouse to put it in).
    /// </summary>
    public int LarderOf(int d)
    {
        var u = U;
        if ((uint)d >= (uint)u.Count || u.Illusion[d] > 0) return 0;
        int owner = u.Owner[d];
        if (owner >= Simulation.WildPlayer || _sim.Monsters.IsWild(d)) return 0;
        int percent = _sim.Economy.LarderPercent(owner);
        if (percent == 0) return 0;
        var def = Def(d);
        if (def.Machine || def.IsBoat || def.IsCart) return 0; // nothing in them to eat
        int food = 0;
        foreach (var c in def.Cost)
            if (c.Good == Good.Food) food += c.Amount;
        return food * percent / (100 * System.Math.Max(1, def.Batch));
    }

    /// <summary>Unit d has just died in a fight: its share of food goes back to its owner (see <see cref="LarderOf"/>).</summary>
    private void Larder(int d)
    {
        int food = LarderOf(d);
        if (food <= 0) return;
        var u = U;
        var store = _sim.Economy.NearestStorage(u.Owner[d], u.X[d].FloorToInt(), u.Z[d].FloorToInt());
        if (store == null) return;
        store.Stock[(int)Good.Food] += food;
        LarderEaten++;
        LarderFood += food;
    }
}
