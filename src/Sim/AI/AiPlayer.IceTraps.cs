using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Ice traps (see "Elemental combos" in docs/rules.md). From Normal up, in the fighting (see Micro), its ready mages freeze
// an ice bridge over the water where the rival soldiers it sees are wading, if it freezes at least IceTrapLeast of them
// fast in the ice: they stand helpless for a few seconds while its heavy soldiers shatter them and its mages' lightning
// runs through the water round them. Only the mages already in range cast, as many as its mana pays for (up to three).
public sealed partial class AiPlayer
{
    /// <summary>Fewest rival soldiers an ice trap must freeze for its mages to cast it.</summary>
    public const int IceTrapLeast = 2;
    /// <summary>Ice traps its mages have frozen under rival soldiers.</summary>
    public int IceTrapsCast { get; private set; }

    /// <summary>
    /// Its ready mages among <paramref name="ids"/> freeze the water under the <paramref name="enemies"/> (unit indices of
    /// the rival soldiers it sees round them) wading it, if the ice catches at least <see cref="IceTrapLeast"/>. The mages
    /// it sent are added to <paramref name="casting"/>.
    /// </summary>
    public void IceTraps(Simulation sim, List<int> ids, List<int> enemies, List<int> casting, Action<Command> issue)
    {
        if (enemies.Count < IceTrapLeast) return;
        int cost = SpellSystem.ManaCost(Spell.IceBridge);
        int mana = sim.Economy.Player(Player).Mana;
        if (mana < cost) return;
        var u = sim.Units;
        var spells = sim.Spells;
        var mages = new List<int>();
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Aboard[i] != 0 || casting.Contains(id) || !spells.CanCast(i, Spell.IceBridge) || spells.Casting(id)) continue;
            mages.Add(i);
        }
        if (mages.Count == 0) return;
        var wading = new List<int>();
        foreach (int e in enemies)
            if (sim.Combat.InWater(e)) wading.Add(e);
        if (wading.Count < IceTrapLeast) return;
        int most = Math.Min(Math.Min(mages.Count, SpellSystem.MaxGroup), mana / cost);
        int caught = spells.BestFreeze(Player, mages, most, wading, out int x1, out int z1, out int x2, out int z2, out int k);
        if (caught < IceTrapLeast) return;
        int mx = (x1 + x2) / 2, mz = (z1 + z2) / 2;
        mages.Sort((a, b) =>
        {
            long da = Dist2(u.X[a].FloorToInt(), u.Z[a].FloorToInt(), mx, mz);
            long db = Dist2(u.X[b].FloorToInt(), u.Z[b].FloorToInt(), mx, mz);
            return da != db ? da.CompareTo(db) : u.Id[a].CompareTo(u.Id[b]);
        });
        var group = new int[k];
        for (int n = 0; n < k; n++) group[n] = u.Id[mages[n]];
        issue(new IceBridgeCommand(Player, group, x1, z1, x2, z2));
        casting.AddRange(group);
        IceTrapsCast++;
        Note(sim, $"freezes {caught} enemy soldiers fast in the river with {k} mage{(k == 1 ? "" : "s")}");
    }
}
