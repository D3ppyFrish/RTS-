using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

// Haunted ruins (World/RuinSystem.Haunts.cs): an army clearing the lairs takes on a haunted ruin's dead as it would any
// pack (LairToClear), but killing them is not enough while a wardfire is dark, since the fallen rise again. So for each
// dark wardfire with nobody of the army at it or on the way, the free soldier nearest it is sent to stand by it and kindle
// it (taken out of the army's other orders this step), while the rest fight round the ruin. Once every wardfire burns the
// dead are beaten as any pack is.
public sealed partial class ArmySystem
{
    /// <summary>The army's soldiers sent to kindle a haunted ruin's wardfires, since the match began.</summary>
    public int Kindlers { get; private set; }

    /// <summary>True if the lair is a haunted ruin's dead with a wardfire still dark (so it is still to clear, pack or none).</summary>
    private bool DarkHaunt(Lair lair) =>
        lair.Monster.Lair!.Haunt && !lair.Cleared && _sim.Ruins.HauntOf(lair.Id) is { Laid: false };

    /// <summary>For an army clearing a haunted ruin's dead: its soldiers to the dark wardfires (see the notes above).</summary>
    private void KindleWardfires(Army a, Lair lair, List<int> fit)
    {
        if (!DarkHaunt(lair) || _sim.Ruins.HauntOf(lair.Id) is not { } ruin) return;
        var u = U;
        // Only once the army is there: within its hunting reach of the ruin.
        if (Far(ruin.X, ruin.Z, a.PosX, a.PosZ, World.RuinSystem.WakeReach * 2)) return;
        foreach (var f in ruin.Wardfires)
        {
            if (f.Lit) continue;
            int best = -1;
            long bestD = long.MaxValue;
            bool manned = false;
            foreach (int i in fit)
            {
                if (i < 0 || u.Hp[i] <= 0) continue;
                bool going = u.Order[i] == UnitOrder.Move && u.OrderX[i] == f.X && u.OrderZ[i] == f.Z;
                bool there = u.Target[i] == 0 && Math.Abs(u.X[i].FloorToInt() - f.X) <= World.RuinSystem.KindleReach
                    && Math.Abs(u.Z[i].FloorToInt() - f.Z) <= World.RuinSystem.KindleReach;
                if (going || there)
                {
                    manned = true;
                    _taken.Add(u.Id[i]);
                    continue;
                }
                if (_taken.Contains(u.Id[i]) || u.Target[i] != 0 || !_sim.Ruins.CanSearch(i)) continue;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), f.X, f.Z);
                if (d < bestD || d == bestD && u.Id[i] < u.Id[best]) (bestD, best) = (d, i);
            }
            if (manned || best < 0) continue;
            _taken.Add(u.Id[best]);
            Kindlers++;
            Issue(new MoveCommand(a.Owner, [u.Id[best]], f.X, f.Z, f.Y));
        }
    }
}
