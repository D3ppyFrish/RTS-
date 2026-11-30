using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Curse of ruin (Clan Kage's shadow casters, see "Clan Kage" in docs/rules.md), at every level. Each of its ready casters
// with the mana for it curses the rival building within its reach that has the most of its own fighting units at it
// (within CurseClose columns), if that is at least CurseLeast: the gate, wall or building its army is breaking. Cursed, it
// falls sooner and cannot be mended.
public sealed partial class AiPlayer
{
    /// <summary>Fewest of its fighting units that must stand at a building for a caster to curse it.</summary>
    public const int CurseLeast = 2;

    /// <summary>Columns from a building within which its units count as at it.</summary>
    public const int CurseClose = 2;

    /// <summary>Buildings its casters have cursed.</summary>
    public int CursesCast { get; private set; }

    /// <summary>Has its ready casters curse the rival buildings its army stands at within their reach.</summary>
    private void Curse(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var rules = sim.Content.Combat.Curse;
        int mana = sim.Economy.Player(Player).Mana;
        if (mana < rules.Mana) return;
        List<int>? fighters = null;
        var cursing = new List<int>(); // buildings its casters curse this time round, so a second caster picks another
        for (int i = 0; i < u.Count && mana >= rules.Mana; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToCurse(i)) continue;
            if (fighters == null)
            {
                // Its fighting units (no workers, carts or caravans), alive and on foot.
                fighters = new List<int>();
                for (int a = 0; a < u.Count; a++)
                {
                    if (u.Owner[a] != Player || u.Hp[a] <= 0 || u.Aboard[a] != 0 || combat.IsIllusion(a)) continue;
                    var def = sim.Content.Units[u.Def[a]];
                    if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
                    fighters.Add(a);
                }
            }
            if (fighters.Count < CurseLeast) return;
            int best = 0;
            Economy.Building? target = null;
            foreach (var b in sim.Buildings.All)
            {
                if (!Rival(b.Owner) || cursing.Contains(b.Id) || combat.CanCurse(i, b) != CurseResult.Ok) continue;
                int at = 0;
                foreach (int f in fighters)
                    if (b.ColumnDistance(u.X[f].FloorToInt(), u.Z[f].FloorToInt()) <= CurseClose) at++;
                if (at > best) (best, target) = (at, b);
            }
            if (target == null || best < CurseLeast) continue;
            issue(new CurseCommand(Player, new[] { u.Id[i] }, target.Id));
            cursing.Add(target.Id);
            mana -= rules.Mana;
            CursesCast++;
            Note(sim, $"curses a rival building {best} of its units stand at");
        }
    }
}
