using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Hard's wave stopped short of a walled-in target (issue #614). On its way, a wave is sent on at its target's door with
// attack-moves (see StepWave) until most of it is within SiegeRadius of it; only then does it attack the building itself.
// A town hall behind its owner's wall has no way to its door: the wave walked up to the wall, stopped there (as near as
// it could get), was sent on at the door again, and stood there. On seeds 2 and 8 of ai-ffa, waves of 150 and 220 stood
// at the last town hall's wall, or round the hall inside it, for the last ten minutes of the match. Now, once most of the
// wave stands idle within StoppedReach of its target, by a wall of theirs it knows of, it is sent at the building itself:
// units sent at a building they cannot get to break through its owner's wall on the way (CombatSystem's Breach), and
// those that can get to it hit it. Held up by ground it cannot cross, with no wall by it, the wave gives up as before.
public sealed partial class AiPlayer
{
    /// <summary>A wave stopped this near (columns) its target, most of it idle, is sent at the building itself.</summary>
    public const int StoppedReach = SiegeReach + 8;

    // The building its stopped wave has been sent at (0: none), and when it last sent the idle among them at it again.
    private int _breachOn;
    private long _breachSent;

    /// <summary>
    /// Hard: true while its wave, stopped short of the building it is after, is sent at the building itself (see the top
    /// of this file); its siege works (catapults, tunnels, ladders, climbers) carry on as they would at the target. False
    /// when the wave is not after a building, is still on its way, or is at its target (StepWave goes on as before).
    /// </summary>
    private bool BreakThrough(Simulation sim, Action<Command> issue)
    {
        if (!Hard || _wave.Count == 0 || _waveLair != 0 || _stage != null
            || Target(sim, _waveBuilding) is not { } foe || sim.Buildings.Get(foe.Id) is not { } target)
        {
            _breachOn = 0;
            return false;
        }
        var (cx, cz) = Centroid(sim, _wave);
        long d2 = Dist2(cx, cz, foe.AX, foe.AZ);
        // A ladder or siege tower of the wave's up the wall is its way over (AiPlayer.Ladders.cs): left to that.
        if (d2 <= (long)SiegeRadius * SiegeRadius || d2 > (long)StoppedReach * StoppedReach || MostAt(sim, foe.AX, foe.AZ)
            || WaveLadder(sim) != null)
        {
            _breachOn = 0;
            return false;
        }
        var u = sim.Units;
        if (_breachOn != target.Id)
        {
            // Not yet: only once most of it stands idle, as near as it can get.
            var idle = NotFighting(sim, _wave);
            idle.RemoveAll(id => u.Order[u.IndexOf(id)] != UnitOrder.Idle);
            if (2 * idle.Count <= _wave.Count || !WallBy(cx, cz, foe.Owner)) return false;
            _breachOn = target.Id;
            _breachSent = long.MinValue / 2;
            Note(sim, $"its wave of {_wave.Count} has stopped short of their {foe.Kind} at {foe.X},{foe.Z}, {IntMath.ISqrt(d2)} columns off, and goes at it, through the wall");
        }
        _engines.Clear();
        _shield.Clear();
        int far = (int)IntMath.ISqrt(d2);
        Bombard(sim, foe, issue);
        if (!Mine(sim, foe, cx, cz, issue) && !Undermine(sim, foe, cx, cz, issue)) Escalade(sim, foe, cx, cz, far, issue);
        ClimbWalls(sim, foe, cx, cz, issue);
        if (sim.Tick - _breachSent < 5 * ArmyTicks) return true;
        _breachSent = sim.Tick;
        var go = new List<int>();
        foreach (int id in _wave)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Rout[i] > 0 || _engines.Contains(id) || _shield.Contains(id) || Crewed(id)) continue;
            if (u.Combat[i] == CombatOrder.Attack && u.TargetBuilding[i] == target.Id) continue; // on it already
            if (u.Order[i] == UnitOrder.Idle && u.Target[i] == 0) go.Add(id);
        }
        if (go.Count > 0) issue(new AttackBuildingCommand(Player, go.ToArray(), target.Id));
        return true;
    }

    /// <summary>How near the wave (columns) a wall, gate or tower of theirs it knows of holds it up.</summary>
    public const int WallByReach = 16;

    // True if it knows of a wall, gate or tower of the owner's within WallByReach of (x, z): what holds the wave up is a
    // wall it can break through, not ground it cannot cross (a wave held up by that gives up, see WaveStuckTicks).
    private bool WallBy(int x, int z, int owner)
    {
        long r2 = (long)WallByReach * WallByReach;
        foreach (var k in _known.Values)
            if (k.Owner == owner && k.Kind is BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Tower
                && Dist2(k.X, k.Z, x, z) <= r2) return true;
        return false;
    }
}
