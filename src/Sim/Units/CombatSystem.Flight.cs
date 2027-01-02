using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Flyers in a fight (<see cref="UnitDef.Flight"/>, the harpies; how they fly is in <c>UnitMovement.Flight.cs</c>). Up in
/// the air a flyer is out of reach of blows struck hand to hand: nobody fighting on foot picks it, and no blow reaches it
/// (<see cref="MeleeHeight"/>), so only shots, spells and the archers on towers bring it down. It strikes by diving at its
/// prey; after each blow it stays down <see cref="FlightDef.LowTicks"/>, when whoever stands by may strike back, then
/// climbs away until it is ready again. A wild flyer picks off the easy prey first (<see cref="PreyWeight"/>): workers,
/// carts and soldiers alone go before soldiers in company. One that snatches (<see cref="FlightDef.Snatch"/>) takes what
/// a worker it strikes carries and flies it home (see <see cref="MonsterSystem.Snatch"/>).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How many times further off a wild flyer weighs a soldier with company as it weighs easy prey.</summary>
    public const int GuardedPrey = 2;
    /// <summary>Columns round a soldier within which another of its side makes it company, not a straggler, to a wild flyer.</summary>
    public const int StragglerRadius = 4;

    private readonly List<int> _company = new();

    /// <summary>
    /// The weight (squared distance <paramref name="d"/>) a wild flyer gives unit j as its prey: as near as it is for a
    /// worker, a cart, anything that cannot fight back and a soldier alone, <see cref="GuardedPrey"/> times as far for a
    /// soldier with another of its side within <see cref="StragglerRadius"/>.
    /// </summary>
    internal Fix64 PreyWeight(int j, Fix64 d)
    {
        var def = Def(j);
        if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Hauler) return d;
        var u = U;
        Near(u.X[j], u.Y[j], u.Z[j], Fix64.FromInt(StragglerRadius), MeleeSearchHeight, u.Owner[j], allies: true, _company);
        foreach (int k in _company)
            if (k != j) return d * (GuardedPrey * GuardedPrey);
        return d;
    }

    /// <summary>Flyer i has just struck unit t (or building b): it stays down a moment, and may snatch what t carries.</summary>
    private void Swooped(int i, FlightDef flight, int t, Building? b)
    {
        // A gargoyle's first blow from a dive is a stoop: it knocks its prey down (MonsterSystem.Gargoyles.cs).
        if (b == null && t >= 0 && MonsterSystem.Stooping(U, i, Def(i))) _sim.Monsters.Stooped(i, Def(i), t);
        U.Low[i] = flight.LowTicks;
        // Talons that lift: a soldier alone is snatched up into the air and carried off (CombatSystem.Talons.cs).
        if (b == null && t >= 0 && flight.Lift is { } lift && Lift(i, lift, t)) return;
        if (b == null && t >= 0 && flight.Snatch) _sim.Monsters.Snatch(i, t);
    }

    /// <summary>True if unit i is a flyer up in the air, out of reach of blows struck hand to hand.</summary>
    public bool Aloft(int i) => _sim.Movement.Aloft(i);
}
