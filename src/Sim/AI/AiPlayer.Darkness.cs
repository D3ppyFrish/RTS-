using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Blinding dark (Clan Kage's shadow casters, see "Clan Kage" in docs/rules.md), at every level. Each of its ready casters
// with the mana for it casts a pall of darkness on the rival shooters (ranged units and casters) it sees within its range:
// on the one of them whose pall would blind the most of them, if that is at least DarkLeast. With mana to spare (see
// AiPlayer.Surplus.cs) one shooter will do, or a crowd of RichDarkCrowd rival soldiers of any kind, and a caster with
// such a spot a little out of range steps up to it. Blinded, they cannot shoot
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
        // With mana to spare (AiPlayer.Surplus.cs) one shooter is worth a pall, and so is a crowd of any rival soldiers.
        bool rich = ManaRich(sim);
        int least = rich ? 1 : DarkLeast;
        List<int>? foes = null; // the rival soldiers it sees, not blinded already
        List<bool>? shoots = null; // for each of them, whether it is a shooter
        for (int i = 0; i < u.Count && mana >= rules.Mana; i++)
        {
            if (u.Owner[i] != Player || !combat.ReadyToDarken(i)) continue;
            if (foes == null)
            {
                foes = new List<int>();
                shoots = new List<bool>();
                for (int e = 0; e < u.Count; e++)
                {
                    if (!Rival(u.Owner[e]) || u.Subdued[e] || u.Aboard[e] != 0 || combat.IsIllusion(e)) continue;
                    var def = sim.Content.Units[u.Def[e]];
                    if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
                    if (!def.IsRanged && !rich) continue;
                    if (combat.Blinded(e) || !sim.Vision.SeesUnit(Player, e)) continue;
                    foes.Add(e);
                    shoots.Add(def.IsRanged);
                }
            }
            if (foes.Count < least) return;
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            long range2 = (long)rules.Range * rules.Range, radius2 = (long)rules.Radius * rules.Radius;
            long reach2 = rich ? (long)(rules.Range + CastStep) * (rules.Range + CastStep) : range2;
            // The best spot in range, and (rich) the best a little past it; a shooter counts for RichDarkCrowd soldiers.
            int best = 0, bshot = 0, bx = 0, bz = 0, far = 0, fx = 0, fz = 0;
            foreach (int s in foes)
            {
                int sx = u.X[s].FloorToInt(), sz = u.Z[s].FloorToInt();
                long d2 = Dist2(cx, cz, sx, sz);
                if (d2 > reach2) continue;
                int shot = 0, all = 0;
                for (int k = 0; k < foes.Count; k++)
                {
                    int o = foes[k];
                    if (Math.Abs(u.Y[o] - u.Y[s]) > rules.Height || Dist2(sx, sz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) > radius2) continue;
                    all++;
                    if (shoots![k]) shot++;
                }
                if (shot < least && (!rich || all < RichDarkCrowd)) continue;
                int worth = shot * RichDarkCrowd + (all - shot);
                if (d2 <= range2) { if (worth > best) (best, bshot, bx, bz) = (worth, shot, sx, sz); }
                else if (worth > far) (far, fx, fz) = (worth, sx, sz);
            }
            if (best == 0)
            {
                if (far > 0) StepUpToCast(sim, i, rules.Range, fx, fz, issue);
                continue;
            }
            issue(new DarknessCommand(Player, new[] { u.Id[i] }, bx, bz));
            mana -= rules.Mana;
            PallsCast++;
            Note(sim, bshot > 0 ? $"casts a pall of darkness on {bshot} rival shooters" : "casts a pall of darkness on a crowd of rival soldiers");
            // Those it blinds are taken off the list, so the next caster picks others.
            for (int k = foes.Count - 1; k >= 0; k--)
            {
                int o = foes[k];
                if (Dist2(bx, bz, u.X[o].FloorToInt(), u.Z[o].FloorToInt()) > radius2) continue;
                foes.RemoveAt(k);
                shoots!.RemoveAt(k);
            }
        }
    }
}
