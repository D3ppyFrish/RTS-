using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Treasure chests for an army clearing the lairs (see <c>MonsterSystem.Mimics.cs</c>): with no lair left in reach, it goes after
/// the chests its player has seen within <see cref="HuntReach"/> of its post, one at a time, nearest first, and never reaches for
/// one it has not looked over:
/// <list type="bullet">
/// <item>a chest its player does not know yet: the army halts <see cref="ChestLookOff"/> columns short of it, inside the reach of
/// its eyes and out of the reach of a mimic's jaws, and looks it over;</item>
/// <item>a known mimic, posing or awake: the whole army falls on it (a posing one is caught napping);</item>
/// <item>a chest known to be real: the soldier nearest it goes and opens it while the rest stand by.</item>
/// </list>
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Columns short of a chest an army halts to look it over.</summary>
    public const int ChestLookOff = 4;

    /// <summary>The chest an army clearing the lairs goes after now, or null (see the top of this file).</summary>
    private TreasureChest? ChestToClear(Army a)
    {
        var mon = _sim.Monsters;
        TreasureChest? best = null;
        long bestD = long.MaxValue;
        foreach (var chest in mon.Chests)
        {
            if (chest.Opened || Far(chest.X, chest.Z, a.X, a.Z, HuntReach)) continue;
            bool awake = chest.IsMimic && !mon.LooksShut(chest);
            if (awake && !chest.Knows(a.Owner)) continue;
            if (_sim.Vision.At(a.Owner, chest.X, chest.Z) == Sight.Unseen) continue;
            long d = Dist2(chest.X, chest.Z, a.PosX, a.PosZ);
            if (d >= bestD) continue;
            (best, bestD) = (chest, d);
        }
        return best;
    }

    /// <summary>The army's idle main body goes after the chest it is clearing (see the top of this file); false if it has none.</summary>
    private bool ChestStep(Army a, List<int> body)
    {
        if (_sim.Monsters.Chests.Count == 0 || ChestToClear(a) is not { } chest) return false;
        if (body.Count == 0) return true;
        var u = U;
        var mon = _sim.Monsters;
        var (fx, _, fz) = mon.ChestAt(chest);
        int x = fx.FloorToInt(), z = fz.FloorToInt();
        if (chest.IsMimic && chest.Knows(a.Owner))
        {
            Issue(new AttackCommand(a.Owner, Ids(body), chest.Mimic));
            return true;
        }
        if (!chest.Knows(a.Owner))
        {
            // Halt short of it, on the side the army comes from, and look it over.
            int dx = a.PosX - x, dz = a.PosZ - z;
            int len = Math.Max(1, IntMath.Distance(x, z, a.PosX, a.PosZ));
            int sx = x + dx * ChestLookOff / len, sz = z + dz * ChestLookOff / len;
            var go = new List<int>();
            foreach (int i in body)
                if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z, ChestLookOff + 2)) go.Add(i);
            if (go.Count > 0) March(a, go, sx, sz, x, z);
            return true;
        }
        // Known for a real chest: the nearest soldier opens it, unless one of the army is on its way already.
        foreach (int i in body)
            if (mon.OpeningChest(i) == chest.Index) return true;
        foreach (var id in a.Members)
            if (u.IndexOf(id) is var j && j >= 0 && mon.OpeningChest(j) == chest.Index) return true;
        int near = -1;
        long nearD = long.MaxValue;
        foreach (int i in body)
        {
            if (!_sim.Ruins.CanSearch(i)) continue;
            long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z);
            if (d < nearD) (near, nearD) = (i, d);
        }
        if (near >= 0) Issue(new OpenChestCommand(a.Owner, new[] { u.Id[near] }, chest.Index));
        return true;
    }
}
