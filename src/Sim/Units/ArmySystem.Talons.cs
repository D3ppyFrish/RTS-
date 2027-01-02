using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Against flyers that snatch soldiers up (<see cref="ArmyTactic.Skyward"/>; see <c>CombatSystem.Talons.cs</c>): once a second,
/// an army with judgment that sees such a flyer within <see cref="ArmySystem.SizeUpRadius"/> of its main body turns its shots
/// on them, one carrying a soldier of its side first, and closes ranks: a soldier of its main body with nobody of its side
/// within <see cref="CombatSystem.StragglerRadius"/> and no foe of its own to fight walks back in to the soldier of the body
/// nearest it, so the talons find only soldiers in company, which they cannot lift.
/// </summary>
public sealed partial class ArmySystem
{
    private readonly List<int> _nearby = new();

    /// <summary>True if the army's player sees a wild flyer whose talons lift within <see cref="SizeUpRadius"/> of its main body.</summary>
    private bool TalonsNear(Army a)
    {
        var u = U;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (_sim.Content.Units[u.Def[t]].Flight?.Lift == null || !Raider(a.Owner, t)) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Against snatching flyers (see the class notes): the shooters of the main body not already on one attack the nearest
    /// they see (one carrying a soldier of its side first, wherever it is), and its stragglers close up.
    /// </summary>
    private void Skyward(Army a, List<int> body)
    {
        var u = U;
        var c = _sim.Combat;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i])) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (!def.IsRanged || !def.CanAttack || def.IsBoat) continue;
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var on && on >= 0 && _sim.Content.Units[u.Def[on]].Flight?.Lift != null
                && (c.CarriesOneOf(on, a.Owner) || !CarryingOurs(a))) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int best = -1;
            long bestD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (_sim.Content.Units[u.Def[t]].Flight?.Lift == null || !Raider(a.Owner, t)) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (Dist2(tx, tz, a.PosX, a.PosZ) > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                long d = Dist2(tx, tz, x, z);
                if (c.CarriesOneOf(t, a.Owner)) d /= 16; // get them back first
                if (d >= bestD) continue;
                (best, bestD) = (t, d);
            }
            if (best < 0 || u.Target[i] == u.Id[best]) continue;
            Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
            _taken.Add(u.Id[i]);
        }
        // Closing ranks: a straggler with nothing to fight walks in to the nearest of the body.
        long s2 = (long)CombatSystem.StragglerRadius * CombatSystem.StragglerRadius;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || u.Target[i] != 0 || c.InTalons(i)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int near = -1;
            long nearD = long.MaxValue;
            foreach (int j in body)
            {
                if (j == i || c.InTalons(j)) continue;
                long d = Dist2(x, z, u.X[j].FloorToInt(), u.Z[j].FloorToInt());
                if (d < nearD) (near, nearD) = (j, d);
            }
            if (near < 0 || nearD < s2) continue;
            Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, u.X[near].FloorToInt(), u.Z[near].FloorToInt()));
            _taken.Add(u.Id[i]);
            ClosedRanks++;
        }
    }

    /// <summary>Times a soldier of an army closed up on the rest against snatching flyers, since the match began.</summary>
    public int ClosedRanks { get; private set; }

    /// <summary>True if a flyer carries one of the army's player's units off now.</summary>
    private bool CarryingOurs(Army a)
    {
        var u = U;
        foreach (int s in _sim.Combat.Taloned)
            if (u.IndexOf(s) is var t && t >= 0 && u.Owner[t] == a.Owner && u.Clutched[t] != 0) return true;
        return false;
    }
}
