using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Caltrops (Clan Kage's, see "Clan Kage" in docs/rules.md), at every level. A player whose units can scatter them has
// each ready one with a rival foot or mounted fighter it can see within CaltropClose columns (one that fights hand to
// hand, not a shooter or a machine) scatter them at its feet, so whoever comes at it, or chases it as it slips away in
// its smoke, walks onto them.
public sealed partial class AiPlayer
{
    /// <summary>A unit scatters its caltrops with a rival hand-to-hand fighter it can see this close (columns).</summary>
    public const int CaltropClose = 5;

    /// <summary>Has each ready scatterer with a rival hand-to-hand fighter close scatter its caltrops.</summary>
    private void Caltrops(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        List<int>? scatter = null;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || !sim.Combat.ReadyToCaltrop(i)) continue;
            if (!FighterClose(sim, i, CaltropClose)) continue;
            (scatter ??= new()).Add(u.Id[i]);
        }
        if (scatter != null) issue(new CaltropsCommand(Player, scatter.ToArray()));
    }

    /// <summary>True if a rival hand-to-hand fighter it can see stands within <paramref name="reach"/> columns of unit i.</summary>
    private bool FighterClose(Simulation sim, int i, int reach)
    {
        var u = sim.Units;
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        long r2 = (long)reach * reach;
        for (int e = 0; e < u.Count; e++)
        {
            if (!Rival(u.Owner[e]) || u.Subdued[e] || u.Aboard[e] != 0) continue;
            var def = sim.Content.Units[u.Def[e]];
            if (!def.CanAttack || def.IsRanged || def.Machine || def.IsBoat || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
            if (Dist2(ux, uz, u.X[e].FloorToInt(), u.Z[e].FloorToInt()) > r2 || !sim.Vision.SeesUnit(Player, e)) continue;
            return true;
        }
        return false;
    }
}
