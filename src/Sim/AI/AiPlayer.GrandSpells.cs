using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Grand spells (Units/GrandSpellSystem.cs), at the smart levels (Easy and up). It works its own on the best fight one of its
// casters reaches (GrandSpellSystem.BestSpot), from Normal up waiting for a bigger fight, and it saves the mana for it: while
// its grand spell is awake and nearly ready, the mana it costs is kept back from "mana to spare" (AiPlayer.Surplus.cs), so
// the smaller spells do not eat it. From Normal up it also answers a rival's: its fighters near a rival caster channelling one
// go for the caster to break it (the nearest ones, shooters first), and its units standing in the ring of one that strikes
// get out of it before it lands.
public sealed partial class AiPlayer
{
    /// <summary>From Normal up, enemy fighters a grand spell that strikes wants in its ring before it is worked.</summary>
    public const int SkilledGrandLeast = 9;
    /// <summary>From Normal up, fighters of its own and of the enemy's each the rune wants.</summary>
    public const int SkilledGrandAid = 6;
    /// <summary>Most of its fighters it sends at a rival caster channelling a grand spell.</summary>
    public const int RitualParty = 6;
    /// <summary>Columns from a rival caster channelling a grand spell within which its fighters go for it.</summary>
    public const int RitualCall = 18;
    /// <summary>Seconds before its grand spell is ready from which it keeps the mana for it back.</summary>
    public const int GrandSaveSeconds = 45;

    /// <summary>Grand spells it began.</summary>
    public int GrandSpellsCast { get; private set; }
    /// <summary>Rival rituals it sent fighters to break.</summary>
    public int RitualsAnswered { get; private set; }

    // Rival rituals it has answered, by when they were begun and who began them.
    private readonly List<(long Started, int Owner)> _ritualsAnswered = new();

    /// <summary>
    /// The mana it keeps back for its grand spell: what it costs, while the spell is awake (or nearly), its wait nearly over,
    /// and it has a caster to lead it; else nothing.
    /// </summary>
    private int GrandReserve(Simulation sim)
    {
        if (!Smart) return 0;
        var g = sim.GrandSpells;
        if (g.SpellOf(Player) is not { } spell) return 0;
        if (sim.Tick + GrandSaveSeconds * Tps < g.WakeTicks || g.WaitLeft(Player) > GrandSaveSeconds * Tps) return 0;
        return g.HasCaster(Player) ? spell.Mana : 0;
    }

    /// <summary>Its own grand spell worked, and its answer to a rival's (see the top of this file).</summary>
    private void GrandSpells(Simulation sim, Action<Command> issue)
    {
        var g = sim.GrandSpells;
        if (g.CanCast(Player) == GrandSpellResult.Ok
            && g.BestSpot(Player, out int x, out int z, Skilled ? SkilledGrandLeast : 0, Skilled ? SkilledGrandAid : 0))
        {
            issue(new GrandSpellCommand(Player, x, z));
            GrandSpellsCast++;
            Note(sim, $"works {g.SpellOf(Player)!.Name} at {x},{z}");
        }
        if (!Skilled) return;
        _ritualsAnswered.RemoveAll(a => a.Started < sim.Tick - 60 * Tps);
        foreach (var r in g.Rituals)
        {
            if (r.Landed || !Rival(r.Owner) || _ritualsAnswered.Contains((r.Started, r.Owner))) continue;
            _ritualsAnswered.Add((r.Started, r.Owner));
            var sent = BreakRitual(sim, r, issue);
            if (!GrandSpellSystem.Aids(r.Kind)) DodgeRitual(sim, r, sent, issue);
        }
    }

    /// <summary>Its nearest fighters that can get at a rival's channelling caster go for it, shooters first.</summary>
    private List<int> BreakRitual(Simulation sim, GrandSpellSystem.Ritual r, Action<Command> issue)
    {
        var u = sim.Units;
        var ids = new List<int>();
        int c = u.IndexOf(r.Caster);
        if (c < 0 || sim.Fog && !sim.Vision.SeesUnit(Player, c)) return ids;
        var near = new List<(long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Hp[i] <= 0 || u.Aboard[i] != 0 || u.Illusion[i] > 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role is UnitRole.Worker or UnitRole.Hauler or UnitRole.Trader || def.IsBoat || def.Machine) continue;
            if (sim.GrandSpells.Channelling(i)) continue;
            long dx = u.X[i].FloorToInt() - u.X[c].FloorToInt(), dz = u.Z[i].FloorToInt() - u.Z[c].FloorToInt(), d = dx * dx + dz * dz;
            if (d > (long)RitualCall * RitualCall) continue;
            // Shooters reach it soonest: they count as half as far.
            near.Add((def.IsRanged ? d / 4 : d, u.Id[i]));
        }
        if (near.Count == 0) return ids;
        near.Sort();
        for (int k = 0; k < near.Count && k < RitualParty; k++) ids.Add(near[k].Id);
        issue(new AttackCommand(Player, ids.ToArray(), r.Caster));
        RitualsAnswered++;
        Note(sim, $"sends {ids.Count} to break {sim.FactionOf(r.Owner).GrandSpell?.Name} at {r.X},{r.Z}");
        return ids;
    }

    /// <summary>Its units in the ring of a rival grand spell that strikes (but those sent to break it) run out of it.</summary>
    private void DodgeRitual(Simulation sim, GrandSpellSystem.Ritual r, List<int> sent, Action<Command> issue)
    {
        var u = sim.Units;
        int reach = r.Radius + 1, run = reach + DodgeMargin;
        int moved = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Hp[i] <= 0 || u.Aboard[i] != 0 || !sim.GrandSpells.Within(r, i, reach)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.IsBoat) continue;
            // Those going for the caster keep at it.
            if (sent.Contains(u.Id[i])) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            int dx = ux - r.X, dz = uz - r.Z;
            if (dx == 0 && dz == 0) dx = (u.Id[i] & 1) == 0 ? 1 : -1;
            int len = Math.Max(1, (int)IntMath.ISqrt((long)dx * dx + (long)dz * dz));
            int tx = Math.Clamp(r.X + dx * run / len, 0, sim.World.SizeX - 1), tz = Math.Clamp(r.Z + dz * run / len, 0, sim.World.SizeZ - 1);
            issue(new MoveCommand(Player, new[] { u.Id[i] }, tx, tz));
            moved++;
        }
        if (moved > 0) Note(sim, $"gets {moved} out from under {sim.FactionOf(r.Owner).GrandSpell?.Name}");
    }
}
