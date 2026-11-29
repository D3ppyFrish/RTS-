using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Runes of warding (the Dwarves' runesmiths, see "The Dwarves" in docs/rules.md), at every level. Each of its ready
// runesmiths with the mana for it carves a rune of warding under its own soldiers in a fight (with a target) within its
// range: on the one of them whose rune would ward the most of them, if that is at least WardLeast. Those already warded
// are not counted, so two runes are not carved on the same spot.
public sealed partial class AiPlayer
{
    /// <summary>Fewest of its fighting soldiers a rune must ward for its runesmith to carve it.</summary>
    public const int WardLeast = 3;

    /// <summary>Runes of warding its runesmiths have carved under its soldiers.</summary>
    public int RunesCarved { get; private set; }

    /// <summary>Has its ready runesmiths carve runes of warding under its soldiers bunched in a fight within their range.</summary>
    private void Wards(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var rules = sim.Content.Combat.Ward;
        int mana = sim.Economy.Player(Player).Mana;
        if (mana < rules.Mana) return;
        List<int>? fighting = null;
        for (int i = 0; i < u.Count && mana >= rules.Mana; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToWard(i)) continue;
            if (fighting == null)
            {
                // Its soldiers in a fight now, not warded already.
                fighting = new List<int>();
                for (int s = 0; s < u.Count; s++)
                {
                    if (u.Owner[s] != Player || u.Target[s] == 0 || u.Subdued[s] || u.Aboard[s] != 0) continue;
                    var def = sim.Content.Units[u.Def[s]];
                    if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Boat) continue;
                    if (combat.Warded(s)) continue;
                    fighting.Add(s);
                }
            }
            if (fighting.Count < WardLeast) return;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            long range2 = (long)rules.Range * rules.Range, radius2 = (long)rules.Radius * rules.Radius;
            int best = 0, bx = 0, bz = 0;
            foreach (int s in fighting)
            {
                int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
                if (Dist2(cx, cz, sx, sz) > range2) continue;
                int kept = 0;
                foreach (int o in fighting)
                    if (Math.Abs(u.Y[o] - u.Y[s]) <= rules.Height && Dist2(sx, sz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2) kept++;
                if (kept > best) (best, bx, bz) = (kept, sx, sz);
            }
            if (best < WardLeast) continue;
            issue(new WardCommand(Player, new[] { u.Id[i] }, bx, bz));
            mana -= rules.Mana;
            RunesCarved++;
            Note(sim, $"carves a rune of warding under {best} of its soldiers");
            // Those it wards are taken off the list, so the next runesmith picks others.
            fighting.RemoveAll(o => Dist2(bx, bz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2);
        }
    }
}
