using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

// Hunting the bounties (ArmyGoal.HuntBounties; see "Bounties" under Monsters and taming in docs/rules.md): an army waits at
// its spot and goes after the monsters with a bounty on them (BountySystem) within BountyReach of it, the richest it can
// beat first (ties to the nearest), one at a time. It weighs each before it goes: its soldiers that can reach the monster
// (only shots reach a flyer; a dragon wants DragonShooters of them), their hit points together times their damage a second
// together, against the monster's and the wild beasts' round it, by BountyOdds percent; once on a hunt it keeps on while it
// still outweighs them at all. It goes where it sees the monster, else where the notice says it was last seen; got there
// and seeing nothing, it gives that one up until the monster is seen doing harm somewhere else. Nothing to hunt that it
// can beat: back to its spot, as an army holding a place.
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) from an army's spot a bounty's monster can be for the army to hunt it.</summary>
    public const int BountyReach = 64;

    /// <summary>An army sets out on a hunt only outweighing the monster and the beasts round it by this many percent.</summary>
    public const int BountyOdds = 150;

    /// <summary>How near the monster (columns) the wild beasts are counted with it.</summary>
    public const int BountyEscort = 10;

    /// <summary>
    /// For an army hunting the bounties: the monster (unit id) it goes after at this step, or 0 (see the notes at the top).
    /// </summary>
    private int BountyToHunt(Army a)
    {
        var u = U;
        int best = 0, bestGold = -1;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Bounties.Posted)
        {
            int i = u.IndexOf(b.Target);
            if (i < 0 || u.Delving[i] || u.Aboard[i] != 0) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Lair?.Kraken != null || def.IsBoat) continue; // out at sea: not for soldiers on foot
            bool kept = b.Target == a.Target;
            var (x, z, seen) = WhereIs(a, b, i);
            if (!kept && Far(x, z, a.X, a.Z, BountyReach)) continue;
            // Looked where the notice says and it is not there: given up until it is seen doing harm elsewhere.
            if (!seen && !Far(x, z, a.PosX, a.PosZ, HoldRadius * 2)) continue;
            if (!CanBeat(a, i, kept ? 100 : BountyOdds)) continue;
            long d = kept ? -1 : Dist2(x, z, a.PosX, a.PosZ);
            int gold = kept ? int.MaxValue : b.Gold;
            if (gold < bestGold || gold == bestGold && (d > bestD || d == bestD && b.Target > best)) continue;
            (best, bestGold, bestD) = (b.Target, gold, d);
        }
        return best;
    }

    /// <summary>Where the army goes after bounty b's monster i: where it is if the army's player sees it, else where it was last seen.</summary>
    private (int X, int Z, bool Seen) WhereIs(Army a, Bounty b, int i)
    {
        var u = U;
        return _sim.Vision.SeesUnit(a.Owner, i) ? (u.X[i].FloorToInt(), u.Z[i].FloorToInt(), true) : (b.X, b.Z, false);
    }

    /// <summary>
    /// True if the army's soldiers not off healing that can reach monster i outweigh it and the wild beasts within
    /// <see cref="BountyEscort"/> of it by <paramref name="odds"/> percent (see the notes at the top).
    /// </summary>
    public bool CanBeat(Army a, int i, int odds = BountyOdds)
    {
        var u = U;
        var def = _sim.Content.Units[u.Def[i]];
        bool flies = def.Flight != null;
        int shooters = 0;
        long hp = 0, dps = 0;
        foreach (var m in a.Roll)
        {
            if (m.Healing || u.IndexOf(m.Id) is not (var j and >= 0)) continue;
            var mine = _sim.Content.Units[u.Def[j]];
            if (!mine.CanAttack || mine.Damage <= 0) continue;
            bool shoots = mine.IsRanged || mine.Role == UnitRole.Siege;
            if (flies && !shoots) continue; // up in the air only shots reach it
            if (shoots) shooters++;
            hp += u.Hp[j];
            dps += (long)mine.Damage * Simulation.TicksPerSecond / Math.Max(1, mine.AttackTicks);
        }
        if (def.Dragon != null && shooters < DragonShooters) return false;
        long theirHp = 0, theirDps = 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        for (int k = 0; k < u.Count; k++)
        {
            if (u.Owner[k] != Simulation.WildPlayer || u.Town[k] != 0 || u.Hp[k] <= 0) continue;
            if (k != i && Far(u.X[k].FloorToInt(), u.Z[k].FloorToInt(), x, z, BountyEscort)) continue;
            var them = _sim.Content.Units[u.Def[k]];
            if (!them.CanAttack || them.IsGame) continue;
            theirHp += u.Hp[k];
            theirDps += (long)them.Damage * Simulation.TicksPerSecond / Math.Max(1, them.AttackTicks);
        }
        // Many at once: hit points together times damage a second together (a crowd outlasts a lone giant).
        return hp * dps * 100 > theirHp * theirDps * odds;
    }

    /// <summary>The army hunting the bounties marches on its quarry (<see cref="Army.Target"/>), or back to its spot.</summary>
    private void HuntStep(Army a, List<int> body)
    {
        var u = U;
        if (a.Target != 0 && _sim.Bounties.On(a.Target) is { } b && u.IndexOf(a.Target) is var i and >= 0)
        {
            var (x, z, _) = WhereIs(a, b, i);
            if (body.Count > 0) March(a, body, x, z, x + x - a.PosX, z + z - a.PosZ);
            return;
        }
        var back = new List<int>();
        foreach (int j in body)
            if (Far(u.X[j].FloorToInt(), u.Z[j].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) back.Add(j);
        if (back.Count > 0) March(a, back, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
    }
}
