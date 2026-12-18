using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Reading the battle (see "Reading the battle" under Armies in docs/rules.md): once a second an army going about its
/// goal sizes up the enemy soldiers its player sees round its main body against its own main body
/// (<see cref="Odds"/>). One that finds itself outmatched (<see cref="OutmatchedPercent"/>) does not throw its soldiers
/// away: it falls back home to regroup, and goes out again once it is fit and has waited <see cref="RegroupSeconds"/>
/// (while reinforcements rallied to it walk out to it). An army the player calls to charge is committed and fights on
/// whatever the odds, until it is given a new goal or called home. A unit's weight in a fight is its hit points times the damage it
/// deals a second (<see cref="Power"/>).
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) round its main body an army sizes up the enemy.</summary>
    public const int SizeUpRadius = 20;

    /// <summary>The enemy's weight, in percent of the army's main body, at which it is outmatched and falls back.</summary>
    public const int OutmatchedPercent = 200;

    /// <summary>How long (seconds) an army that fell back outmatched waits at home before it goes out again.</summary>
    public const int RegroupSeconds = 30;

    /// <summary>A unit's weight in a fight: its hit points times the damage it deals a second; 0 for one that does not fight.</summary>
    public long Power(int i)
    {
        var u = U;
        var def = _sim.Content.Units[u.Def[i]];
        if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || def.IsGame) return 0;
        return (long)u.Hp[i] * def.Damage * Simulation.TicksPerSecond / System.Math.Max(1, def.AttackTicks);
    }

    /// <summary>
    /// The army's main body's weight and the weight of the enemy soldiers its player sees within
    /// <see cref="SizeUpRadius"/> of it (still fighting: not beaten, not running, not aboard a ship).
    /// </summary>
    public (long Ours, long Theirs) Odds(Army a)
    {
        var u = U;
        long ours = 0, theirs = 0;
        foreach (var m in a.Roll)
            if (m.InBody && u.IndexOf(m.Id) is var i && i >= 0) ours += Power(i);
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || u.Subdued[t] || u.Rout[t] > 0 || u.Aboard[t] != 0) continue;
            if (u.Owner[t] >= Simulation.WildPlayer || !_sim.Truces.Hostile(a.Owner, u.Owner[t])) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2) continue;
            if (!_sim.Vision.SeesUnit(a.Owner, t)) continue;
            theirs += Power(t);
        }
        return (ours, theirs);
    }

    /// <summary>True if the army should fall back to regroup: it is outmatched where it stands (see <see cref="Odds"/>).</summary>
    private bool Outmatched(Army a)
    {
        if (a.Goal == ArmyGoal.None || a.Committed) return false;
        var (ours, theirs) = Odds(a);
        return theirs > 0 && theirs * 100 >= ours * OutmatchedPercent;
    }

    /// <summary>The army falls back home outmatched, to regroup until <see cref="Army.RegroupUntil"/>.</summary>
    private void Regroup(Army a, List<int> fit)
    {
        a.State = ArmyState.FallingBack;
        a.RegroupUntil = _sim.Tick + RegroupSeconds * Simulation.TicksPerSecond;
        a.Regroups++;
        GoHome(a, fit);
    }
}
