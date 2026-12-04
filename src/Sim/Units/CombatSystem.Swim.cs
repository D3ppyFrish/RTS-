using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Swift swimmers (a <see cref="TechEffectType.Swim"/> tech, <c>reptile_swift_swimmers</c>; see "Swift
/// swimmers" in docs/rules.md): an amphibious unit (<see cref="UnitDef.Amphibious"/>) of a player who has it moves the
/// effect's <see cref="TechEffect.Percent"/> faster while it stands with its feet in the water (<see cref="InWater"/>;
/// see <see cref="SwimOf"/>, used in <c>UnitMovement.Steer</c>). Machines, carts, ships, illusions, wild monsters and
/// anyone aboard a ship gain nothing. It is worked out from where the unit stands each tick, so there is nothing to keep
/// from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Percent faster unit i moves now for its side's Swift swimmers, 0 if it is out of the water or gains nothing.</summary>
    public int SwimOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0 || u.Aboard[i] != 0) return 0;
        int percent = _sim.Economy.SwimPercent(u.Owner[i]);
        if (percent <= 0) return 0;
        var def = Def(i);
        if (!def.Amphibious || def.Machine || def.IsBoat || def.Role == UnitRole.Hauler) return 0;
        return InWater(i) ? percent : 0;
    }

    /// <summary>True if unit i swims swiftly now (see <see cref="SwimOf"/>).</summary>
    public bool Swimming(int i) => SwimOf(i) > 0;
}
