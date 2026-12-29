using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Curse of ruin (Clan Kage's shadow casters, see "Clan Kage" in docs/rules.md), at every level. Each of its ready casters
// with the mana for it curses the rival building within its reach that has the most of its own fighting units at it
// (within CurseClose columns), if that is at least CurseLeast (one, with mana to spare, see AiPlayer.Surplus.cs; and a
// caster a little out of reach then steps up to it): the gate, wall or building its army is breaking. Cursed, it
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
        // With mana to spare (AiPlayer.Surplus.cs) one fighter at a building is worth a curse, and a caster a little out
        // of reach of it steps up.
        bool rich = ManaRich(sim);
        int least = rich ? 1 : CurseLeast;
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
            if (fighters.Count < least) return;
            int best = 0, far = 0;
            Economy.Building? target = null, farTarget = null;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            foreach (var b in sim.Buildings.All)
            {
                if (!Rival(b.Owner) || cursing.Contains(b.Id)) continue;
                var why = combat.CanCurse(i, b);
                bool near = why == CurseResult.Ok;
                if (!near && !(rich && why == CurseResult.TooFar && b.ColumnDistance(cx, cz) <= rules.Range + CastStep)) continue;
                int at = 0;
                foreach (int f in fighters)
                    if (b.ColumnDistance(u.X[f].FloorToInt(), u.Z[f].FloorToInt()) <= CurseClose) at++;
                if (near) { if (at > best) (best, target) = (at, b); }
                else if (at > far) (far, farTarget) = (at, b);
            }
            if (target == null || best < least)
            {
                if (farTarget != null && far >= least)
                {
                    var (mx, mz) = Middle(farTarget);
                    StepUpToCast(sim, i, rules.Range, mx, mz, issue);
                }
                continue;
            }
            issue(new CurseCommand(Player, new[] { u.Id[i] }, target.Id));
            cursing.Add(target.Id);
            mana -= rules.Mana;
            CursesCast++;
            Note(sim, $"curses a rival building {best} of its units stand at");
        }
    }
}
