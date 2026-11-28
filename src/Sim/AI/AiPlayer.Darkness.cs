using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Blinding dark (Clan Kage's shadow casters, see "Clan Kage" in docs/rules.md), at every level. Each of its ready casters
// with the mana for it casts a pall of darkness on the rival shooters (ranged units and casters) it sees within its range:
// on the one of them whose pall would blind the most of them, if that is at least DarkLeast. Blinded, they cannot shoot
// out of the dark, so the clan's frail soldiers can close in on them.
public sealed partial class AiPlayer
{
    /// <summary>Fewest rival shooters a pall must blind for its caster to cast it.</summary>
    public const int DarkLeast = 2;

    /// <summary>Palls of darkness its casters have cast on rival shooters.</summary>
    public int PallsCast { get; private set; }

    /// <summary>Has its ready casters cast darkness on the rival shooters they see bunched within their range.</summary>
    private void Darkness(Simulation sim, Action<Command> issue)
    {
        var u = sim.Units;
        var combat = sim.Combat;
        var rules = sim.Content.Combat.Darkness;
        int mana = sim.Economy.Player(Player).Mana;
        if (mana < rules.Mana) return;
        List<int>? shooters = null;
        for (int i = 0; i < u.Count && mana >= rules.Mana; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToDarken(i)) continue;
            if (shooters == null)
            {
                // The rival shooters it sees, not blinded already.
                shooters = new List<int>();
                for (int e = 0; e < u.Count; e++)
                {
                    if (!Rival(u.Owner[e]) || u.Subdued[e] || u.Aboard[e] != 0 || combat.IsIllusion(e)) continue;
                    var def = sim.Content.Units[u.Def[e]];
                    if (!def.CanAttack || !def.IsRanged || def.Role is UnitRole.Worker or UnitRole.Trader) continue;
                    if (combat.Blinded(e) || !sim.Vision.SeesUnit(Player, e)) continue;
                    shooters.Add(e);
                }
            }
            if (shooters.Count < DarkLeast) return;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            long range2 = (long)rules.Range * rules.Range, radius2 = (long)rules.Radius * rules.Radius;
            int best = 0, bx = 0, bz = 0;
            foreach (int s in shooters)
            {
                int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
                if (Dist2(cx, cz, sx, sz) > range2) continue;
                int caught = 0;
                foreach (int o in shooters)
                    if (Math.Abs(u.Y[o] - u.Y[s]) <= rules.Height && Dist2(sx, sz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2) caught++;
                if (caught > best) (best, bx, bz) = (caught, sx, sz);
            }
            if (best < DarkLeast) continue;
            issue(new DarknessCommand(Player, new[] { u.Id[i] }, bx, bz));
            mana -= rules.Mana;
            PallsCast++;
            Note(sim, $"casts a pall of darkness on {best} rival shooters");
            // Those it blinds are taken off the list, so the next caster picks others.
            shooters.RemoveAll(o => Dist2(bx, bz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) <= radius2);
        }
    }
}
