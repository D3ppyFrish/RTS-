using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Raid response (issue #51): what a governor with town defence on (see AutomationSystem.TownDefence.cs) does beyond its
/// town guard, alarm and calls for help when raiders or monsters come at its town, and after they are gone.
///
/// 1. <b>The watch bell.</b> Once the player has Watch bell (<see cref="EconomySystem.TownBell"/>), the governor rings
///    its hall's bell (<see cref="RingBellCommand"/>) when the enemies it sees within the bell's reach of the hall
///    outweigh the player's soldiers there, but not the soldiers and the workers the bell would call together, their
///    blows made the bell's percent harder (<see cref="BellWins"/>). A raid the town can beat with its workers' help is
///    beaten at once; against one it cannot, the workers keep to cover (AutomationSystem.Cover.cs) instead of dying with
///    their tools in hand. The bell then rests as it does when the player rings it, and its called workers go back to
///    work by themselves when the call ends (CombatSystem.Bell.cs).
/// 2. <b>Standing down.</b> The spare soldiers it called to help the town (<see cref="SendHelp"/>) go back to where
///    they stood when called, once the alarm is over and each is idle again. One the player gave another order to, or
///    that went into the town guard or an army, is left where it is.
///
/// Workers taking cover go back to work by themselves (AutomationSystem.Cover.cs), and damaged buildings are repaired
/// and ruins rebuilt once no enemy is near (AutomationSystem.cs, AutomationSystem.Rebuild.cs), so with these the town
/// goes back to how it was before the raid on its own.
///
/// Who was called for help, and from where, is automation's own bookkeeping like the rest of it: it only decides which
/// commands are given.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>A soldier no further than this (columns) from where it stood when called is already back.</summary>
    public const int StandDownSlack = 2;

    // Soldiers called to help a town, by unit id: the hall that called them and where each stood.
    private readonly SortedDictionary<int, (int Hall, int X, int Z)> _helpers = new();

    /// <summary>True if the governor of the hall (by id) called the unit (by id) to help its town and it has not stood down yet.</summary>
    public bool CalledToHelp(int unitId, int hallId) => _helpers.TryGetValue(unitId, out var h) && h.Hall == hallId;

    /// <summary>Notes that the hall called unit i to help, and where it stood (the first call counts, if it is called again).</summary>
    private void NoteHelper(Building hall, int i)
    {
        int id = U.Id[i];
        if (!_helpers.ContainsKey(id)) _helpers[id] = (hall.Id, U.X[i].FloorToInt(), U.Z[i].FloorToInt());
    }

    /// <summary>
    /// The soldiers the hall called to help go back to where they stood, once its alarm is over and each is idle again
    /// (see the top of this file). Ones that died, changed hands or took other orders are forgotten.
    /// </summary>
    private void StandDown(Building hall, int p)
    {
        if (_helpers.Count == 0) return;
        bool over = hall.AlarmUntil <= _sim.Tick;
        List<int>? done = null;
        foreach (var (id, h) in _helpers)
        {
            if (h.Hall != hall.Id) continue;
            int i = U.IndexOf(id);
            bool gone = i < 0 || U.Owner[i] != p || U.Hp[i] <= 0;
            if (!gone && U.Combat[i] == CombatOrder.AttackMove) continue; // still on its way, or fighting
            if (!gone && !Spare(i, p))
            {
                (done ??= new()).Add(id); // the player (or the town guard, or an army) has it now
                continue;
            }
            if (!gone && !over) continue; // idle where the fight was; the alarm may yet send it on
            (done ??= new()).Add(id);
            if (gone) continue;
            int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
            if (Math.Abs(x - h.X) > StandDownSlack || Math.Abs(z - h.Z) > StandDownSlack)
                Issue(new MoveCommand(p, new[] { id }, h.X, h.Z));
        }
        if (done != null)
            foreach (int id in done) _helpers.Remove(id);
    }

    /// <summary>Rings the hall's watch bell when its workers' help wins a fight its soldiers alone would lose (see the top of this file).</summary>
    private void RingIfOverrun(Building hall, int p)
    {
        if (!_sim.Combat.CanRing(p, hall)) return;
        var bell = _sim.Economy.TownBell(p)!;
        if (!BellWins(hall, p, bell.Radius, bell.Percent)) return;
        Issue(new RingBellCommand(p, hall.Id));
    }

    /// <summary>
    /// True if the fighting enemies player p sees within <paramref name="radius"/> columns of the hall outweigh p's
    /// soldiers there, but not those soldiers and p's workers there with their blows <paramref name="percent"/> harder.
    /// Weights are hit points times damage a second, as in <see cref="ArmySystem.Power"/>.
    /// </summary>
    private bool BellWins(Building hall, int p, int radius, int percent)
    {
        var u = U;
        long theirs = 0, soldiers = 0, workers = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            if (hall.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > radius) continue;
            if (u.Owner[i] == p)
            {
                var def = _sim.Content.Units[u.Def[i]];
                if (def.Role == UnitRole.Worker && def.CanAttack && !u.Subdued[i])
                    workers += (long)u.Hp[i] * def.Damage * Tps / Math.Max(1, def.AttackTicks);
                else soldiers += _sim.Armies.Power(i);
            }
            else if (Threatens(i, p)) theirs += _sim.Armies.Power(i);
        }
        if (theirs <= soldiers) return false;
        return soldiers + workers * (100 + percent) / 100 >= theirs;
    }

    /// <summary>
    /// True if unit t is an enemy fighter player p sees that threatens a town of theirs: at war with p, not beaten, not
    /// aboard a ship, not in disguise, not a neutral city-state's guard, and dealing damage (game animals do not).
    /// </summary>
    private bool Threatens(int t, int p)
    {
        var u = U;
        int owner = u.Owner[t];
        if (owner == p || u.Hp[t] <= 0 || u.Subdued[t] || u.Aboard[t] != 0 || u.Guise[t] != 0) return false;
        if (u.Town[t] != 0 && owner == Simulation.WildPlayer || !_sim.Truces.Hostile(p, owner)) return false;
        return _sim.Armies.Power(t) > 0 && _sim.Vision.SeesUnit(p, t);
    }
}
