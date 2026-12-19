using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// The fight on a boarded deck (see BoatSystem.Grapple.cs): a melee fighter aboard a boat that also carries enemies
/// strikes the nearest of them on the same deck (ties to the lowest id) whenever it is ready to strike, wherever on the
/// deck they stand. Its blows are its ordinary blows (armour, shields and everything else count) and share its
/// <see cref="UnitStore.Cooldown"/> with any other fighting, so it never strikes faster than it would on land. Archers
/// and the like aboard shoot as they always do. Counted in <see cref="DeckBlows"/>.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Blows struck in fights on boarded decks since the match began.</summary>
    public long DeckBlows { get; private set; }

    private readonly List<int> _decked = new();

    /// <summary>
    /// The enemy aboard the same boat as unit i that it strikes in a deck fight: the nearest still standing, ties to
    /// the lowest id; -1 if none (or i is not aboard).
    /// </summary>
    public int DeckFoe(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Aboard[i] == 0) return -1;
        int best = -1;
        Fix64 bestD = Fix64.Zero;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Aboard[j] != u.Aboard[i] || j == i || u.Hp[j] <= _pending[j] || u.Subdued[j] || !Hostile(u.Owner[i], u.Owner[j])) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i], d = dx * dx + dz * dz;
            if (best < 0 || d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        return best;
    }

    // Before the units' own fighting: melee fighters on a deck that carries enemies strike them.
    private void StepDeckFights()
    {
        var u = U;
        _decked.Clear();
        for (int i = 0; i < u.Count; i++)
            if (u.Aboard[i] != 0 && u.Hp[i] > 0) _decked.Add(i);
        if (_decked.Count < 2) return;
        foreach (int i in _decked)
        {
            if (u.Cooldown[i] > 0 || u.Rout[i] > 0 || u.Subdued[i] || u.Stunned[i] > 0 || u.Asleep[i] > 0) continue;
            var def = Def(i);
            if (!def.CanAttack || def.IsRanged || def.Machine || def.IsBoat) continue;
            int t = DeckFoe(i);
            if (t < 0) continue;
            if (!Hit(i, def, t, null)) continue;
            // One more tick than its pace: its own fighting counts the cooldown down once this tick.
            u.Cooldown[i] = def.AttackTicks + 1;
            DeckBlows++;
        }
    }
}
