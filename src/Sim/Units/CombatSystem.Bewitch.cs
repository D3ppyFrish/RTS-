using System;

namespace Rts.Sim.Units;

/// <summary>
/// The Fey's Wild Hunt (<c>fey_wild_hunt</c>): a wild huntsman's blow that lands (<see cref="UnitDef.Bewitch"/>)
/// bewitches the unit struck. For the bewitching's time that unit's own blows and shots deal its percent less, at
/// units and buildings alike, at least 1 hit point (<see cref="Bewitched(int, int)"/>), a fresh blow starting the time
/// again. Two bewitchings do not add up: the stronger holds. Ships and machines are not bewitched (there is nobody in
/// them to charm), nor a unit whose own blows bewitch. So a hunt that rides into a line of spearmen or onto a rival's
/// archers takes the strength out of whoever it strikes.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Units bewitched since the match began (every blow that bewitched counts).</summary>
    public long Bewitchings { get; private set; }

    /// <summary>True if unit i is bewitched now.</summary>
    public bool IsBewitched(int i) => (uint)i < (uint)U.Count && U.Bewitched[i] > 0;

    /// <summary>True if unit t can be bewitched: no ship, no machine and no unit that bewitches.</summary>
    public bool CanBewitch(UnitDef target) => !target.Machine && !target.IsBoat && target.Bewitch == null;

    /// <summary>Unit i's blow has landed on unit t: bewitches it, if i's blows bewitch and t can be bewitched.</summary>
    private void Bewitch(int i, UnitDef def, int t)
    {
        if (def.Bewitch is not { } charm) return;
        if (!CanBewitch(Def(t))) return;
        var u = U;
        u.BewitchCut[t] = u.Bewitched[t] > 0 ? Math.Max(u.BewitchCut[t], charm.Percent) : charm.Percent;
        u.Bewitched[t] = Math.Max(u.Bewitched[t], charm.Ticks);
        Bewitchings++;
    }

    /// <summary>The attack of unit i, <paramref name="attack"/>, less its bewitching's percent if it is bewitched (at least 1).</summary>
    public int Bewitched(int i, int attack)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Bewitched[i] <= 0 || attack <= 0) return attack;
        return Math.Max(1, attack * (100 - u.BewitchCut[i]) / 100);
    }

    /// <summary>Bewitchings wear off: each tick one less, and the percent goes with the last tick.</summary>
    private void StepBewitch()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Bewitched[i] > 0 && --u.Bewitched[i] == 0) u.BewitchCut[i] = 0;
    }
}
