using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Herbal healing (issue #414): herbs picked from the swamps' herb plants (<see cref="Good.Herbs"/>) make a side's healers
/// heal twice as much while it has any in storage, and every <see cref="HealsPerHerb"/> such heals use one up. A side with
/// no herbs heals as usual, so a map without a swamp loses nothing.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>What a heal gives (percent of the healer's usual) while its side has herbs in storage.</summary>
    public const int HerbHealPercent = 200;
    /// <summary>Herbal heals a side gives for each herb it uses up.</summary>
    public const int HealsPerHerb = 4;

    private static readonly GoodAmount[] OneHerb = { new(Good.Herbs, 1) };

    // Per player: herbal heals given since the last herb was used up.
    private readonly int[] _herbHeals = new int[Simulation.WildPlayer];

    /// <summary>Herbal heals the player has given since their last herb was used up (0 to <see cref="HealsPerHerb"/> - 1).</summary>
    public int HerbHealsPending(int player) => (uint)player < (uint)_herbHeals.Length ? _herbHeals[player] : 0;

    /// <summary>True if the player's healers heal with herbs now: they have some in storage.</summary>
    public bool HealsWithHerbs(int player) =>
        (uint)player < (uint)_herbHeals.Length && _sim.Economy.Stock(player, Good.Herbs) > 0;

    /// <summary>
    /// Hit points healer i gives in one heal: its usual (see <see cref="DuskTreeSystem.HealOf"/>), or
    /// <see cref="HerbHealPercent"/> of it with herbs in its side's storage, counting the heal towards the next herb used up
    /// (taken from the storage nearest the healer).
    /// </summary>
    private int HealGiven(int i)
    {
        var u = U;
        int heal = _sim.DuskTree.HealOf(i), owner = u.Owner[i];
        if (!HealsWithHerbs(owner)) return heal;
        if (++_herbHeals[owner] >= HealsPerHerb)
        {
            _herbHeals[owner] = 0;
            _sim.Economy.TrySpend(owner, OneHerb, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
        }
        return heal * HerbHealPercent / 100;
    }

    private void HashHerbs(Action<long> mix)
    {
        foreach (int n in _herbHeals) mix(n);
    }
}
