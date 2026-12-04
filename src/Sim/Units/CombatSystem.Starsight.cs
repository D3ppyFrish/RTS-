using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// The Elves' Starsight (a <see cref="TechEffectType.Starsight"/> tech, <c>elf_starsight</c>; see "Starsight" in
/// docs/rules.md): a unit of a player who has it (not a machine, cart, ship or illusion) is not held back by the dark.
/// From dusk to dawn it sees as far as by day (<see cref="Conditions.SightPercent"/>, used in <c>VisionSystem</c>,
/// <see cref="Nearest"/> and <see cref="Sight"/>) and its shots miss no more often than by day
/// (<see cref="Conditions.ShotLands"/>). The weather, the swamp's mist and the wilds' gloom still count. It is worked
/// out each time it is asked, so there is nothing to keep from tick to tick.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Shots loosed by units with Starsight at an unlit target from dusk to dawn since the match began.</summary>
    public long StarlitShots { get; private set; }

    /// <summary>True if unit i sees and aims in the dark as by day for its side's Starsight.</summary>
    public bool Starsighted(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        if (!_sim.Economy.Starsight(u.Owner[i])) return false;
        var def = Def(i);
        return !def.Machine && !def.IsBoat && def.Role != UnitRole.Hauler;
    }

    /// <summary>True if unit i has Starsight and it is dusk, night or dawn, so it counts now (the unit panel's note).</summary>
    public bool Starlit(int i) => _sim.DayNight && _sim.Conditions.Part != DayPart.Day && Starsighted(i);

    /// <summary>Counts a shot of unit i at unit t that its Starsight aims as by day (see <see cref="StarlitShots"/>).</summary>
    private void StarlitShot(int i, int t)
    {
        if (Starlit(i) && !_sim.Conditions.Lights.Lit(U.X[t].FloorToInt(), U.Z[t].FloorToInt())) StarlitShots++;
    }
}
