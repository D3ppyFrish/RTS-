using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Keeping an army up to strength (issue #444): the player turns it on and the army's makeup (how many soldiers of each
/// kind it has) is recorded; from then on, once a second, each building of theirs rallied to the army with nothing
/// queued trains one soldier of the kind the army is shortest of, while it is short of its makeup, the player can pay
/// and there is room in the houses. The recruits join the army and walk out to it as any reinforcement does. The
/// player still decides where it is trained (which buildings are rallied to the army); automation only decides when.
/// </summary>
public sealed partial class ArmySystem
{
    internal void Apply(ArmyStrengthCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.Keep = c.On;
        a.Kinds.Clear();
        if (c.On)
        {
            Prune(a);
            foreach (var m in a.Roll) Count(a, U.Def[U.IndexOf(m.Id)], 1);
        }
        _armies.RemoveAll(Disbanded);
    }

    /// <summary>
    /// An army is gone once it has no soldiers left, unless it is kept up to strength at one or more: then its rallied
    /// buildings build it up again.
    /// </summary>
    private static bool Disbanded(Army a) => a.Count == 0 && (!a.Keep || a.KeptAt == 0);

    /// <summary>Adds <paramref name="n"/> (1 or -1) soldiers of a kind to what a kept army is kept at. Heroes, one of a kind, are left out.</summary>
    private void Count(Army a, int def, int n)
    {
        if (_sim.Content.Units[def].OneOfAKind) return;
        for (int k = 0; k < a.Kinds.Count; k++)
        {
            var kind = a.Kinds[k];
            if (kind.Def < def) continue;
            if (kind.Def > def)
            {
                if (n > 0) a.Kinds.Insert(k, new ArmyKind(def, n));
                return;
            }
            if (kind.Count + n <= 0) a.Kinds.RemoveAt(k);
            else a.Kinds[k] = kind with { Count = kind.Count + n };
            return;
        }
        if (n > 0) a.Kinds.Add(new ArmyKind(def, n));
    }

    /// <summary>How many soldiers a kept army has and has on the way, all kinds together, and how many of those are being trained.</summary>
    public (int Have, int Training) Manned(Army a)
    {
        var (have, training) = (0, 0);
        foreach (var m in a.Roll)
            if (U.IndexOf(m.Id) is >= 0 and var i && !_sim.Content.Units[U.Def[i]].OneOfAKind) have++;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != a.Owner || b.RallyArmy != a.Id) continue;
            foreach (int q in b.Queue)
                if (!_sim.Content.Units[q].OneOfAKind) training++;
        }
        return (have + training, training);
    }

    /// <summary>
    /// A kept army short of its makeup: each building rallied to it with nothing queued trains the kind the army is
    /// shortest of among those it can train, while the player can pay and has room in the houses.
    /// </summary>
    private void Refill(Army a)
    {
        int p = a.Owner;
        var (manned, _) = Manned(a);
        int missing = a.KeptAt - manned;
        if (missing <= 0) return;

        var units = _sim.Content.Units;
        var count = new int[units.Count];
        foreach (var m in a.Roll)
            if (U.IndexOf(m.Id) is >= 0 and var i) count[U.Def[i]]++;
        int waiting = 0;
        var all = _sim.Buildings.All;
        foreach (var b in all)
        {
            if (b.Owner != p) continue;
            waiting += b.Queue.Count + b.Owed.Count;
            if (b.RallyArmy != a.Id) continue;
            foreach (int q in b.Queue) count[q]++;
        }
        var economy = _sim.Economy;
        int room = economy.Housing(p) - economy.Population(p) - waiting;
        var seen = a.Counters ? CounterSeen(a) : null;

        for (int k = 0; k < all.Count && missing > 0 && room > 0; k++)
        {
            var b = all[k];
            if (b.Owner != p || b.RallyArmy != a.Id || !b.Active || b.Planned || b.Queue.Count > 0) continue;
            var counter = a.Counters ? CounterAt(a, b, seen!) : null; // training counters (ArmySystem.Counter.cs)
            var pick = counter ?? Shortest(a, b, count);
            if (pick == null || !economy.CanAfford(p, pick.Cost)) continue;
            Issue(new TrainCommand(p, b.Id, pick.Id));
            if (b.Queue.Count == 0) continue; // refused (clan honour, mana): it tries again next second
            if (counter != null) Countering(a, counter, seen!);
            count[pick.Index]++;
            missing--;
            room--;
        }
    }

    /// <summary>Of the kinds the building can train for the player, the one the kept army is shortest of; null if it is short of none of them.</summary>
    private UnitDef? Shortest(Army a, Building b, int[] count)
    {
        UnitDef? pick = null;
        int most = 0;
        foreach (var id in b.Def.Trains)
        {
            if (!_sim.Content.TryGetUnit(id, out var def) || def.Hero || !_sim.Economy.Unlocked(a.Owner, def)) continue;
            int short_ = Kept(a, def.Index) - count[def.Index];
            if (short_ <= most) continue;
            most = short_;
            pick = def;
        }
        return pick;
    }

    /// <summary>How many soldiers of a kind (unit definition index) the kept army is kept at.</summary>
    private static int Kept(Army a, int def)
    {
        foreach (var k in a.Kinds)
            if (k.Def == def) return k.Count;
        return 0;
    }
}
