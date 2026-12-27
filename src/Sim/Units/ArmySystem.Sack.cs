using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Sacking a town (see "Sacking a town" in docs/rules.md): an army attacking a town whose defence is broken (the player
/// sees no enemy soldier still fighting within <see cref="TownRadius"/> of the building it is attacking) no longer has
/// every soldier hack at that one building. Its soldiers there with nothing to do spread out over the enemy buildings round
/// it: the building it is after (the town hall first, see <see cref="PickTarget"/>) keeps up to half of the army, at
/// least <see cref="SackHall"/>, and each other building it has seen within <see cref="TownRadius"/> of the town takes up
/// to <see cref="SackEach"/>, the nearest first, each soldier going to the nearest that has room. Its machines and siege
/// towers stay on the building it is after. On timber buildings their torches take (<c>CombatSystem.Torches.cs</c>), so a
/// town falls in a ring of fires while the army works through it. Defenders seen again, it closes up on the one building
/// as before.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Soldiers an army sacking a town sends to each building round the one it is after.</summary>
    public const int SackEach = 4;
    /// <summary>The building it is after keeps at least this many (and up to half the army): an army this small does not spread out.</summary>
    public const int SackHall = 12;

    /// <summary>Armies' soldiers sent to another building of a town being sacked since the match began.</summary>
    public long SackSent { get; private set; }

    private readonly List<Building> _sackTargets = new();
    private readonly List<int> _sackCount = new();

    /// <summary>
    /// True if army a's town is being sacked (see the top of this file): its idle soldiers by the town (indexes in
    /// <paramref name="attack"/>) have been sent out over its buildings, and none is left for the building it is after.
    /// False, with <paramref name="attack"/> as it was, while the town is still defended or there is only that building.
    /// </summary>
    private bool Sack(Army a, Building target, List<int> attack)
    {
        var u = U;
        int tx = (target.X + target.MaxX) / 2, tz = (target.Z + target.MaxZ) / 2;
        if (attack.Count == 0 || a.Count <= SackHall || Enemy(a.Owner, tx, tz, TownRadius, out _, out _) > 0) return false;
        _sackTargets.Clear();
        foreach (var b in _sim.Buildings.All)
        {
            if (b == target || b.Planned || (uint)b.Owner >= Simulation.WildPlayer || !_sim.Truces.Hostile(a.Owner, b.Owner)) continue;
            if (b.Def.Kind == BuildingKind.Totem || b.ColumnDistance(tx, tz) > TownRadius) continue;
            if (_sim.Vision.At(a.Owner, (b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) == Sight.Unseen || _sim.Vision.HiddenFrom(a.Owner, b)) continue;
            _sackTargets.Add(b);
        }
        if (_sackTargets.Count == 0) return false;
        _sackTargets.Sort((p, q) =>
        {
            int c = p.CentreDistance2(tx, tz).CompareTo(q.CentreDistance2(tx, tz));
            return c != 0 ? c : p.Id.CompareTo(q.Id);
        });
        // Who of the army is on what already (the target is the list's last).
        _sackTargets.Add(target);
        _sackCount.Clear();
        for (int k = 0; k < _sackTargets.Count; k++) _sackCount.Add(0);
        foreach (var m in a.Roll)
        {
            int i = u.IndexOf(m.Id);
            if (i < 0 || u.TargetBuilding[i] == 0 || attack.Contains(i)) continue;
            int k = _sackTargets.FindIndex(b => b.Id == u.TargetBuilding[i]);
            if (k >= 0) _sackCount[k]++;
        }
        int hall = _sackTargets.Count - 1, hallCap = Math.Max(SackHall, a.Count / 2);
        var sent = new SortedDictionary<int, List<int>>(); // building index -> soldiers (indexes)
        foreach (int i in attack)
        {
            var def = _sim.Content.Units[u.Def[i]];
            int pick = -1;
            if (def.Machine || def.SiegeTower || _sackCount[hall] < hallCap) pick = hall;
            else
            {
                long best = long.MaxValue;
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                for (int k = 0; k < hall; k++)
                {
                    if (_sackCount[k] >= SackEach) continue;
                    long d = _sackTargets[k].CentreDistance2(x, z);
                    if (d < best) (best, pick) = (d, k);
                }
                if (pick < 0) pick = hall; // every building round it has its share: the rest go for the one it is after
            }
            _sackCount[pick]++;
            if (!sent.TryGetValue(pick, out var list)) sent[pick] = list = new List<int>();
            list.Add(i);
        }
        foreach (var (k, list) in sent)
        {
            Issue(new AttackBuildingCommand(a.Owner, Ids(list), _sackTargets[k].Id));
            if (k != hall) SackSent += list.Count;
        }
        return true;
    }
}
