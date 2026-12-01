using System;
using System.Collections.Generic;

namespace Rts.Sim.AI;

// The Settlers' Forced march, at every level. A wave on its way to a building still at least MarchFar columns from it
// pushes its ready soldiers on a forced march, so that the march and the windedness after it are both over well
// before it gets there: it never brings an army in winded.
public sealed partial class AiPlayer
{
    /// <summary>A wave this far (columns) or more from its target pushes its soldiers on a forced march.</summary>
    public const int MarchFar = 200;

    /// <summary>
    /// The smart levels' wave on its way to its staging point (<see cref="StageDistance"/> columns short of its target):
    /// far enough off, its ready soldiers march.
    /// </summary>
    private void MarchToStage(Simulation sim, Action<Command> issue)
    {
        if (_stage is not var (sx, sz) || !sim.Economy.CanForceMarch(Player)) return;
        var (cx, cz) = Centroid(sim, _wave);
        ForceMarch(sim, (int)IntMath.ISqrt(Dist2(cx, cz, sx, sz)) + StageDistance, issue);
    }

    /// <summary>The wave on a building, (far) columns from its target: far enough off, its ready soldiers march.</summary>
    private void ForceMarch(Simulation sim, int far, Action<Command> issue)
    {
        if (far < MarchFar || !sim.Economy.CanForceMarch(Player)) return;
        var u = sim.Units;
        List<int>? ready = null;
        foreach (int id in _wave)
        {
            int i = u.IndexOf(id);
            if (i >= 0 && u.Rout[i] == 0 && sim.Combat.ReadyToMarch(i)) (ready ??= new()).Add(id);
        }
        if (ready == null) return;
        issue(new ForcedMarchCommand(Player, ready.ToArray()));
        Note(sim, $"pushes {ready.Count} soldier{(ready.Count == 1 ? "" : "s")} on a forced march {far} columns from its target");
    }
}
