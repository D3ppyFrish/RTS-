using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Armies and colossi (see "Colossi" in docs/rules.md; <see cref="CombatSystem"/>'s <c>CombatSystem.Colossi.cs</c>), two
/// tactics an adapting army takes up on its own (<see cref="ArmyTactic.Topple"/>, <see cref="ArmyTactic.Escort"/>):
/// <list type="bullet">
/// <item><b>Bringing one down</b>: with an enemy colossus it sees within <see cref="ArmySystem.SizeUpRadius"/>, the soldiers
/// whose blows it is weak to (<see cref="UnitDef.WeakTo"/> by role and <see cref="Content.ColossusDef.Brittle"/> by kind of
/// blow, together at least <see cref="WeakAtLeast"/> percent), its archers and its heroes (whose finishers crush a colossus
/// cracked open) go at it; the rest keep to the escort. While it stands cracked open after a move, every soldier of the army
/// within <see cref="PileInRadius"/> piles in. They still step out of its rings on their own.</item>
/// <item><b>Keeping one's own</b>: with its own colossus in the army and enemy soldiers at it (fighting it within
/// <see cref="GuardColossusRadius"/>), the army's other soldiers near it turn on them, those the colossus is weak to first: the
/// sappers at the iron colossus's joints, the spears at the mammoth, the hammers at the bone colossus.</item>
/// </list>
/// Like the army's other tactics these are orders a player could give. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Percent more damage a soldier's blows deal a colossus for it to count as one that hurts it most.</summary>
    public const int WeakAtLeast = 25;

    /// <summary>Columns from an enemy colossus cracked open within which the army's soldiers pile in.</summary>
    public const int PileInRadius = 10;

    /// <summary>Columns from the army's own colossus within which foes at it are fought, and soldiers come to its help.</summary>
    public const int GuardColossusRadius = 8;

    private readonly List<int> _escort = new();

    /// <summary>The enemy colossus (an index) the army's player sees within <see cref="SizeUpRadius"/> of the army, nearest first; -1 for none.</summary>
    public int EnemyColossus(Army a)
    {
        var u = U;
        int best = -1;
        long bestD = long.MaxValue, r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (_sim.Content.Units[u.Def[t]].Colossus == null || !Raider(a.Owner, t)) continue;
            long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ);
            if (d > r2 || d >= bestD || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            (best, bestD) = (t, d);
        }
        return best;
    }

    /// <summary>The army's own colossus among its main body (an index), or -1.</summary>
    private int OwnColossus(Army a, List<int> body)
    {
        foreach (int i in body)
            if (_sim.Content.Units[U.Def[i]].Colossus != null) return i;
        return -1;
    }

    /// <summary>How much more (percent) unit i's blows deal colossus c: what c is weak to by i's role and by its kind of blow.</summary>
    public int WeaknessOf(int c, int i)
    {
        var cd = _sim.Content.Units[U.Def[c]];
        var d = _sim.Content.Units[U.Def[i]];
        if (cd.Colossus == null || !d.CanAttack) return 0;
        return cd.WeaknessTo(d.Role) + cd.Colossus.Brittle[(int)d.Attack];
    }

    /// <summary>True if enemy soldiers are fighting colossus c within <see cref="GuardColossusRadius"/> of it.</summary>
    private bool Beset(Army a, int c)
    {
        var u = U;
        int id = u.Id[c];
        long r2 = (long)GuardColossusRadius * GuardColossusRadius;
        for (int t = 0; t < u.Count; t++)
            if (u.Target[t] == id && Raider(a.Owner, t) && Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), u.X[c].FloorToInt(), u.Z[c].FloorToInt()) <= r2)
                return true;
        return false;
    }

    /// <summary>The army goes at enemy colossus c (see the class notes).</summary>
    private void BringDownColossus(Army a, List<int> body, int c)
    {
        var u = U;
        int id = u.Id[c];
        bool open = _sim.Combat.IsOpen(c);
        long p2 = (long)PileInRadius * PileInRadius;
        var go = new List<int>();
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i])) continue;
            var d = _sim.Content.Units[u.Def[i]];
            if (!d.CanAttack || d.BuildingsOnly || d.Colossus != null) continue;
            bool hurts = WeaknessOf(c, i) >= WeakAtLeast || Skirmisher(d) || d.Hero;
            bool piles = open && !d.IsRanged
                && Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.X[c].FloorToInt(), u.Z[c].FloorToInt()) <= p2;
            if (!hurts && !piles) continue;
            _taken.Add(u.Id[i]);
            if (u.Target[i] != id) go.Add(i);
        }
        if (go.Count > 0) Issue(new AttackCommand(a.Owner, Ids(go), id));
    }

    /// <summary>The army's soldiers near its own colossus c turn on the foes at it (see the class notes).</summary>
    private void EscortColossus(Army a, List<int> body, int c)
    {
        var u = U;
        int id = u.Id[c], cx = u.X[c].FloorToInt(), cz = u.Z[c].FloorToInt();
        long r2 = (long)GuardColossusRadius * GuardColossusRadius;
        // The foe at it that hurts it most, the nearest of those.
        int foe = -1, foeW = -1;
        long foeD = long.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Target[t] != id || !Raider(a.Owner, t)) continue;
            long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), cx, cz);
            if (d > r2) continue;
            int w = WeaknessOf(c, t);
            if (w < foeW || w == foeW && d >= foeD) continue;
            (foe, foeW, foeD) = (t, w, d);
        }
        if (foe < 0) return;
        _escort.Clear();
        int fid = u.Id[foe];
        foreach (int i in body)
        {
            if (i == c || _taken.Contains(u.Id[i])) continue;
            var d = _sim.Content.Units[u.Def[i]];
            if (!d.CanAttack || d.BuildingsOnly) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz) > r2 * 2) continue;
            _taken.Add(u.Id[i]);
            if (u.Target[i] != fid) _escort.Add(i);
        }
        if (_escort.Count > 0) Issue(new AttackCommand(a.Owner, Ids(_escort), fid));
    }
}
