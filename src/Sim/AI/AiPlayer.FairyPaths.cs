using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Fairy paths (the Fey's, see "The Fey" in docs/rules.md), at every level. With a rival soldier within DefendRadius of
// its town hall, a player that knows the paths sends its soldiers standing by one of its fairy rings, at least PathFar
// columns from that rival and fighting nothing, through to its finished ring nearest the rival, if that ring is within
// DefendRadius of it: so a ring out in the woods brings the army home at once. The defence then sends them at the rival.
public sealed partial class AiPlayer
{
    /// <summary>Soldiers this far from the rival (columns) or further take the paths home; nearer ones walk.</summary>
    public const int PathFar = 40;

    /// <summary>Sends its soldiers far from a rival at home through its fairy rings to the ring nearest the rival.</summary>
    private void FairyPaths(Simulation sim, Building hall, Action<Command> issue)
    {
        if (!sim.Economy.HasFairyPaths(Player)) return;
        var (hx, hz) = Middle(hall);
        int threat = NearestEnemy(sim, hx, hz, DefendRadius, soldiersOnly: true);
        if (threat < 0) return;
        var u = sim.Units;
        int tx = u.X[threat].FloorToInt(), tz = u.Z[threat].FloorToInt();
        Building? ring = null;
        long best = (long)DefendRadius * DefendRadius + 1;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player || !CombatSystem.IsFinishedRing(b)) continue;
            var (rx, rz) = Middle(b);
            long d = Dist2(rx, rz, tx, tz);
            if (d < best) (ring, best) = (b, d);
        }
        if (ring == null) return;
        long far = (long)PathFar * PathFar;
        var go = new List<int>();
        foreach (int id in Soldiers(sim))
        {
            int i = u.IndexOf(id);
            if (u.Target[i] != 0 || Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), tx, tz) < far) continue;
            if (sim.Combat.CanTakePath(i) && sim.Combat.RingBy(i, ring) is { PathWait: 0 }) go.Add(i);
        }
        if (go.Count == 0 || sim.Combat.CheckFairyPath(Player, go, ring) != PathResult.Ok) return;
        var ids = new int[go.Count];
        for (int k = 0; k < go.Count; k++) ids[k] = u.Id[go[k]];
        issue(new FairyPathCommand(Player, ids, ring.Id));
    }
}
