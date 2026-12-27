using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Training counters (see "Training counters" under Armies in docs/rules.md): an army kept up to strength
/// (<see cref="ArmySystem.Refill"/>) can be set to counter the enemy (<see cref="ArmyCounterCommand"/>). From then on its
/// player remembers the enemy soldiers and monsters they have seen, by role, for <see cref="ForgetSeconds"/> after each was
/// last seen (<see cref="Seen"/>). When a rallied building trains one of the army's losses again it trains the kind that
/// best beats what was seen (<see cref="CounterScore"/>: roles it is strong against count for it, roles strong against it
/// count against it) instead of the kind the army is shortest of. Only a kind that comes out ahead is a counter; with no
/// enemy seen, or none that any trainable kind beats, losses are trained again in kind as before. The rest of keeping
/// strength holds: one at a time per building, only while the player can pay (nothing paid in honour, no mana they have
/// not got) and has room in the houses, and only at the buildings the player rallied to the army. The player is told
/// what it trains and why (<see cref="GameEventKind.ArmyCounters"/>, and the army panel). All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How long (seconds) after an enemy was last seen it still counts in what to train against.</summary>
    public const int ForgetSeconds = 180;

    /// <summary>What a kind gains for each enemy seen of a role it is strong against.</summary>
    public const int BeatsWeight = 6;

    /// <summary>What a kind loses for each enemy seen of a role strong against it.</summary>
    public const int BeatenWeight = 4;

    /// <summary>An enemy soldier a player saw: its role and the tick they last saw it.</summary>
    private readonly record struct Spotted(UnitRole Role, long Tick);

    /// <summary>Enemies seen, by player and unit id (key: player &lt;&lt; 32 | id), for players with an army set to counter.</summary>
    private readonly SortedDictionary<long, Spotted> _spotted = new();
    private readonly List<long> _forget = new();

    /// <summary>The enemy roles a player's counters weigh: those that fight.</summary>
    private static bool Counted(UnitRole r) => r is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);

    /// <summary>Turns training counters on or off for the player's army. On also keeps it up to strength, if it was not.</summary>
    internal void Apply(ArmyCounterCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        if (c.On && !a.Keep) Apply(new ArmyStrengthCommand(c.PlayerId, c.Army, true));
        a.Counters = c.On;
        a.CounterDef = -1;
        a.CounterFoe = UnitRole.Worker;
    }

    /// <summary>
    /// Once a second: each player with an army set to counter notes the enemy soldiers and monsters they see, and forgets
    /// those not seen for <see cref="ForgetSeconds"/>. A player with no such army forgets them all.
    /// </summary>
    private void StepSightings()
    {
        long tick = _sim.Tick;
        if (tick % Tps != 0) return;
        var u = U;
        int players = _sim.Economy.PlayerCount;
        for (int p = 0; p < players; p++)
        {
            bool counters = false;
            foreach (var a in _armies)
                if (a.Owner == p && a.Counters) { counters = true; break; }
            if (counters)
            {
                for (int t = 0; t < u.Count; t++)
                {
                    if (!Raider(p, t) || !_sim.Vision.SeesUnit(p, t)) continue;
                    var role = _sim.Content.Units[u.Def[t]].Role;
                    if (Counted(role)) _spotted[(long)p << 32 | (uint)u.Id[t]] = new Spotted(role, tick);
                }
            }
            long forgetBefore = counters ? tick - (long)ForgetSeconds * Tps : long.MaxValue;
            foreach (var (key, s) in _spotted)
                if (key >> 32 == p && s.Tick < forgetBefore) _forget.Add(key);
        }
        foreach (long key in _forget) _spotted.Remove(key);
        _forget.Clear();
    }

    /// <summary>How many enemies of each role (index: <see cref="UnitRole"/>) the player remembers seeing.</summary>
    public int[] Seen(int player)
    {
        var seen = new int[CombatRules.RoleCount];
        foreach (var (key, s) in _spotted)
            if (key >> 32 == player) seen[(int)s.Role]++;
        return seen;
    }

    /// <summary>
    /// How well a role does against the enemies seen: <see cref="BeatsWeight"/> for each it is strong against, less
    /// <see cref="BeatenWeight"/> for each strong against it.
    /// </summary>
    public int CounterScore(UnitRole role, int[] seen)
    {
        var combat = _sim.Content.Combat;
        int score = 0;
        for (int e = 0; e < seen.Length; e++)
        {
            if (seen[e] == 0) continue;
            if (combat.StrongAgainst(role, (UnitRole)e)) score += BeatsWeight * seen[e];
            if (combat.StrongAgainst((UnitRole)e, role)) score -= BeatenWeight * seen[e];
        }
        return score;
    }

    /// <summary>The enemy role seen that a role beats most of, and how many of it were seen; (Worker, 0) if none.</summary>
    public (UnitRole Foe, int Count) BeatenBy(UnitRole role, int[] seen)
    {
        var combat = _sim.Content.Combat;
        var (foe, most) = (UnitRole.Worker, 0);
        for (int e = 0; e < seen.Length; e++)
            if (seen[e] > most && combat.StrongAgainst(role, (UnitRole)e)) (foe, most) = ((UnitRole)e, seen[e]);
        return (foe, most);
    }

    /// <summary>
    /// The kind a building trains for a counter army: of the soldiers it can train for the player (no hero, nothing paid in
    /// honour, no more mana than they have), the one with the best <see cref="CounterScore"/> above 0; ties go to the kind
    /// the army is kept at most of, then to the building's order. Null when none comes out ahead.
    /// </summary>
    private UnitDef? CounterAt(Army a, Building b, int[] seen)
    {
        var economy = _sim.Economy;
        int p = a.Owner;
        UnitDef? pick = null;
        int best = 0, kept = -1;
        foreach (var id in b.Def.Trains)
        {
            if (!_sim.Content.TryGetUnit(id, out var def) || def.Hero || def.Honour > 0 || def.Mana > economy.Player(p).Mana) continue;
            if (!Counted(def.Role) || !economy.Unlocked(p, def)) continue;
            int score = CounterScore(def.Role, seen);
            int k = Kept(a, def.Index);
            if (score < best || score == best && (pick == null || k <= kept)) continue;
            (pick, best, kept) = (def, score, k);
        }
        return best > 0 ? pick : null;
    }

    /// <summary>
    /// What a counter army trains now and why, for the panel: the kind its rallied buildings would train for it, the enemy
    /// role that kind beats most of and how many were seen. Unit null when no enemy seen gives a counter.
    /// </summary>
    public (UnitDef? Unit, UnitRole Foe, int Foes) CounterPlan(Army a)
    {
        if (!a.Counters) return (null, UnitRole.Worker, 0);
        var seen = CounterSeen(a);
        UnitDef? pick = null;
        int best = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != a.Owner || b.RallyArmy != a.Id || !b.Active || b.Planned) continue;
            var d = CounterAt(a, b, seen);
            if (d == null) continue;
            int score = CounterScore(d.Role, seen);
            if (score <= best) continue;
            (pick, best) = (d, score);
        }
        if (pick == null) return (null, UnitRole.Worker, 0);
        var (foe, n) = BeatenBy(pick.Role, seen);
        return (pick, foe, n);
    }

    /// <summary>A counter army starts training a new kind: tell its player what and why (once, until it changes).</summary>
    private void Countering(Army a, UnitDef pick, int[] seen)
    {
        var (foe, n) = BeatenBy(pick.Role, seen);
        if (a.CounterDef == pick.Index && a.CounterFoe == foe) return;
        a.CounterDef = pick.Index;
        a.CounterFoe = foe;
        _sim.Events.ArmyCounters(a.Owner, a.Id, a.PosX, a.PosZ, pick.Index, foe, n);
    }

    /// <summary>A role as the player would call a crowd of them: "riders", "archers".</summary>
    public static string FoeWord(UnitRole role) => role switch
    {
        UnitRole.LineInfantry => "spear lines",
        UnitRole.HeavyInfantry => "heavy infantry",
        UnitRole.Ranged => "archers",
        UnitRole.Cavalry => "riders",
        UnitRole.Sapper => "sappers",
        UnitRole.Caster => "casters",
        UnitRole.Siege => "siege engines",
        UnitRole.Monster => "monsters",
        UnitRole.Flyer => "flyers",
        _ => "enemies",
    };

    /// <summary>Many of a unit: "spearmen", "riders".</summary>
    public static string Many(UnitDef def)
    {
        string n = def.Name.ToLowerInvariant();
        return n.EndsWith("man") ? n[..^3] + "men" : n.EndsWith('s') ? n : n + "s";
    }

    private void MixSightings(Action<long> mix)
    {
        mix(_spotted.Count);
        foreach (var (key, s) in _spotted)
        {
            mix(key);
            mix((long)s.Role << 48 ^ s.Tick);
        }
    }
}
