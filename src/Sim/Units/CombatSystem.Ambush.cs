using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// An army's ambush sprung (see <c>ArmySystem.Ambush.cs</c>): each of its soldiers' first blow out of it, within a few
/// seconds, is <see cref="ArmySystem.SurprisePercent"/> harder, and the enemy caught in the trap is shaken.
/// </summary>
public sealed partial class CombatSystem
{
    // Soldiers (ids, sorted) whose next blow is a surprise out of an ambush, and until when (tick), side by side.
    private readonly List<int> _primed = new();
    private readonly List<long> _primedUntil = new();

    /// <summary>Blows struck as a surprise out of an army's ambush since the match began.</summary>
    public long AmbushBlows { get; private set; }

    /// <summary>True if unit i's next blow is a surprise out of an army's ambush.</summary>
    public bool Primed(int i) => _primed.Count > 0 && (uint)i < (uint)U.Count && _primed.BinarySearch(U.Id[i]) >= 0;

    /// <summary>The soldiers (ids) have sprung an ambush: their next blow, until the tick given, is a surprise.</summary>
    internal void PrimeAmbush(int[] ids, long until)
    {
        for (int k = _primed.Count - 1; k >= 0; k--)
            if (_primedUntil[k] < _sim.Tick)
            {
                _primed.RemoveAt(k);
                _primedUntil.RemoveAt(k);
            }
        foreach (int id in ids)
        {
            int k = _primed.BinarySearch(id);
            if (k >= 0) _primedUntil[k] = until;
            else
            {
                _primed.Insert(~k, id);
                _primedUntil.Insert(~k, until);
            }
        }
    }

    /// <summary>The units (indexes) caught in a sprung ambush lose this much morale (not monsters, heroes, ships or machines).</summary>
    internal void ShakeAmbushed(List<int> caught, int morale)
    {
        var u = U;
        foreach (int t in caught)
            if (u.Hp[t] > 0 && Frightened(t)) u.Morale[t] = Math.Max(0, u.Morale[t] - morale);
    }

    /// <summary>
    /// Unit i strikes a blow: if it is its first out of an ambush and still in time, the extra percent of damage it deals
    /// (<see cref="ArmySystem.SurprisePercent"/>), and the surprise is spent; otherwise 0.
    /// </summary>
    private int SpringAmbush(int i)
    {
        if (_primed.Count == 0) return 0;
        int k = _primed.BinarySearch(U.Id[i]);
        if (k < 0) return 0;
        bool inTime = _sim.Tick <= _primedUntil[k];
        _primed.RemoveAt(k);
        _primedUntil.RemoveAt(k);
        if (!inTime) return 0;
        AmbushBlows++;
        return ArmySystem.SurprisePercent;
    }
}
