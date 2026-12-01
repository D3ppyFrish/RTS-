namespace Rts.Sim.Units;

/// <summary>
/// The Reptilians' Shed tail (a <see cref="Content.TechEffectType.ShedTail"/> tech, <c>reptile_shed_tail</c>; see "Shed
/// tail" in docs/rules.md): a blow or shot (not a blast's splash) that would kill an amphibious unit of a player who has
/// it (the brood's own: scale guards, blowpipers, marsh shamans, raptor riders) takes only its tail, if its tail has grown.
/// The blow deals nothing, cuts nothing and carries no venom, web or stagger with it, and the unit dashes off at the
/// effect's pace for its ticks (<see cref="UnitStore.Dashing"/>, used in <see cref="UnitMovement"/>). Its tail grows back
/// the effect's wait later (<see cref="UnitStore.TailWait"/>); until then the next killing blow kills. It is worked out
/// blow by blow against the hit points the tick's earlier blows have already taken, so a second blow in the same moment
/// still kills. Machines, ships and illusions shed no tails; bleeding, poison and the rest are no blow and are not shed.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Tails shed since the match began (every killing blow a tail took counts).</summary>
    public long TailsShed { get; private set; }

    /// <summary>True if unit i would shed its tail at a killing blow now: its side has Shed tail, it is one of the brood and its tail has grown.</summary>
    public bool CanShedTail(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.TailWait[i] > 0 || u.Illusion[i] > 0) return false;
        if (u.Owner[i] >= Simulation.WildPlayer || _sim.Economy.ShedTail(u.Owner[i]) == null) return false;
        var def = Def(i);
        return def.Amphibious && !def.Machine && !def.IsBoat;
    }

    /// <summary>The pace, in percent of its own, unit i dashes at after shedding its tail; 0 if it is not dashing.</summary>
    public int DashOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Dashing[i] == 0) return 0;
        return _sim.Economy.ShedTail(u.Owner[i])?.Percent ?? 0;
    }

    /// <summary>
    /// A blow dealing damage is landing on unit t: if it would kill t (with the tick's earlier blows) and t can shed its
    /// tail, the tail takes it: t dashes and its tail starts growing back. True if it did.
    /// </summary>
    private bool ShedsTail(int t, int damage)
    {
        var u = U;
        if (damage <= 0 || _pending[t] + damage < u.Hp[t] || !CanShedTail(t)) return false;
        var tail = _sim.Economy.ShedTail(u.Owner[t])!;
        u.Dashing[t] = tail.Ticks;
        u.TailWait[t] = tail.Wait;
        TailsShed++;
        return true;
    }

    /// <summary>Dashes run out and shed tails grow back, a tick at a time.</summary>
    private void StepTails()
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Dashing[i] > 0) u.Dashing[i]--;
            if (u.TailWait[i] > 0) u.TailWait[i]--;
        }
    }
}
