using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Bring down the roof (the Dwarves' sappers, see "Bring down the roof" in docs/rules.md), at every level. Each of its ready
// sappers that can brings down the roof of a tunnel or cave on rival units it sees underground within its range: on the
// one of them whose cave-in would come down on the most of them, if that is at least CaveInLeast, and never where it would
// come down on a unit of its own or an ally's (or on the sapper: CanCaveIn keeps it clear).
public sealed partial class AiPlayer
{
    /// <summary>Fewest rival units a cave-in must come down on for its sapper to bring it down.</summary>
    public const int CaveInLeast = 2;

    /// <summary>Roofs its sappers have brought down on rival units.</summary>
    public int RoofsBrought { get; private set; }

    /// <summary>Has its ready sappers bring down roofs on rival units bunched underground within their range.</summary>
    private void CaveIns(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var rules = sim.Content.Combat.CaveIn;
        List<int>? below = null;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToCaveIn(i)) continue;
            if (below == null)
            {
                // The rival units it sees underground (rock or earth over their heads).
                below = new List<int>();
                for (int e = 0; e < u.Count; e++)
                {
                    if (!Rival(u.Owner[e]) || u.Hp[e] <= 0 || u.Aboard[e] != 0 || combat.IsIllusion(e)) continue;
                    if (!VisionSystem.Covered(sim.World, u.X[e].FloorToInt(), u.Y[e], u.Z[e].FloorToInt())) continue;
                    if (!sim.Vision.SeesUnit(Player, e)) continue;
                    below.Add(e);
                }
            }
            if (below.Count < CaveInLeast) return;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            long range2 = (long)rules.Range * rules.Range, radius2 = (long)rules.Radius * rules.Radius;
            int best = 0, bx = 0, bz = 0;
            foreach (int s in below)
            {
                int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
                if (Dist2(cx, cz, sx, sz) > range2) continue;
                int caught = 0;
                foreach (int o in below)
                    if (Math.Abs(u.Y[o] - u.Y[s]) <= 2 && Dist2(sx, sz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2) caught++;
                if (caught <= best || Spares(sim, i, sx, u.Y[s], sz, rules.Radius)) continue;
                if (combat.CanCaveIn(i, sx, sz) != CaveInResult.Ok) continue;
                (best, bx, bz) = (caught, sx, sz);
            }
            if (best < CaveInLeast) continue;
            issue(new CaveInCommand(Player, new[] { u.Id[i] }, bx, bz));
            RoofsBrought++;
            Note(sim, $"brings down a roof on {best} rival units underground");
            // Those it comes down on are taken off the list, so the next sapper picks others.
            below.RemoveAll(o => Dist2(bx, bz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2);
        }
    }

    /// <summary>True if a unit of its own or an ally's, other than the sapper, stands within the cave-in's reach of (x, y, z) (a column further, to be safe).</summary>
    private bool Spares(Simulation sim, int sapper, int x, int y, int z, int radius)
    {
        var u = sim.Units;
        long reach2 = (long)(radius + 1) * (radius + 1);
        for (int o = 0; o < u.Count; o++)
        {
            if (o == sapper || u.Hp[o] <= 0 || u.Owner[o] >= Simulation.WildPlayer || Rival(u.Owner[o])) continue;
            if (Math.Abs(u.Y[o] - y) <= 3 && Dist2(x, z, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= reach2) return true;
        }
        return false;
    }
}
