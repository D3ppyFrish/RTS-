using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Raids (<see cref="LairDef.Raid"/>, the ogres' war camps): a lair that raids sends a party of its pack at the players'
/// towns round it. From the raid's first tick, and every <see cref="RaidDef.EveryTicks"/> after, a lair whose pack is
/// more than <see cref="RaidDef.Party"/> strong and not fighting sends that many of it (the newest) at the storage
/// building of any player's nearest its den within <see cref="RaidDef.Range"/> columns, fighting whatever it meets on the
/// way. A raider that comes within <see cref="StealReach"/> columns of the storage takes up to <see cref="RaidDef.Carry"/>
/// of the good it holds most of and makes for home, fighting nobody; one that finds it empty batters it. Brought home,
/// the goods go on the lair's <see cref="Lair.Hoard"/>, which whoever clears the lair gets back with its reward. A laden
/// raider killed or beaten on the way pays what it carries to the killer's storage nearest it. A raid lasting
/// <see cref="RaidDef.GiveUpTicks"/> turns the raiders still on their way for home.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from a storage's footprint that a raider takes goods from it.</summary>
    public const int StealReach = 3;

    private readonly List<int> _raidWalk = new(), _raidBatter = new(), _raidHome = new();

    /// <summary>Once a second for a lair that raids: forgets raiders gone, sends a new raid when it is time, drives the one out.</summary>
    private void Raid(Lair lair)
    {
        var raid = lair.Monster.Lair!.Raid!;
        lair.RaiderIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        lair.LoadList.RemoveAll(l => U.IndexOf(l.Id) is var i && (i < 0 || !IsWild(i)));
        if (lair.RaiderIds.Count == 0)
        {
            lair.RaidEnds = 0;
            lair.RaidPlayer = -1;
            lair.RaidTarget = 0;
            lair.Rumbled = false;
            lair.WalkerIds.Clear();
            if (!lair.Cleared && _sim.Tick >= lair.NextRaid) SendRaid(lair, raid);
        }
        if (lair.RaiderIds.Count == 0) return;
        if (Guises(lair)) DriveGuise(lair, raid); // they go in disguise (MonsterSystem.Skinchangers.cs)
        else DriveRaid(lair, raid);
    }

    /// <summary>The storage of any player's nearest (x, z) within the raid's range of the lair's den (ties to the lowest id), or null.</summary>
    private Building? RaidTargetNear(Lair lair, RaidDef raid, int x, int z, int player = -1)
    {
        Building? best = null;
        long bestD = long.MaxValue, range2 = 4L * raid.Range * raid.Range; // CentreDistance2 is in half blocks
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner < 0 || b.Owner >= Simulation.WildPlayer || (player >= 0 && b.Owner != player)) continue;
            if (!b.Active || !b.Def.Storage || b.CentreDistance2(lair.X, lair.Z) > range2) continue;
            long d = b.CentreDistance2(x, z);
            if (d < bestD || (d == bestD && best != null && b.Id < best.Id)) (bestD, best) = (d, b);
        }
        return best;
    }

    private void SendRaid(Lair lair, RaidDef raid)
    {
        var u = U;
        if (lair.PackIds.Count <= raid.Party) return;
        foreach (int id in lair.PackIds)
            if (u.Target[u.IndexOf(id)] != 0) return; // fighting at home: not now
        lair.NextRaid = _sim.Tick + raid.EveryTicks;
        if (RaidTargetNear(lair, raid, lair.X, lair.Z) is not { } target) return;
        for (int k = lair.PackIds.Count - raid.Party; k < lair.PackIds.Count; k++) lair.RaiderIds.Add(lair.PackIds[k]);
        lair.RaidPlayer = target.Owner;
        lair.RaidTarget = target.Id;
        lair.RaidEnds = _sim.Tick + raid.GiveUpTicks;
        var (gx, gz) = (target.X + target.Def.SizeX / 2, target.Z + target.Def.SizeZ / 2);
        if (Guises(lair))
            foreach (int id in lair.RaiderIds) Disguise(lair, id, target.Owner); // they take a worker's shape (MonsterSystem.Skinchangers.cs)
        else if (Burrows(lair))
            foreach (int id in lair.RaiderIds) StartDelve(lair, id, gx, gz, home: false); // they dig in at the den (MonsterSystem.Burrows.cs)
        else GoRaid(lair, lair.RaiderIds.ToArray(), gx, gz);
        // Nobody hears of a raid in disguise: they see only a worker walking in (MonsterSystem.Skinchangers.cs).
        if (!Guises(lair)) _sim.Events.LairRaid(target.Owner, target, lair, lair.RaiderIds.Count);
    }

    private void DriveRaid(Lair lair, RaidDef raid)
    {
        var u = U;
        var target = lair.RaidTarget != 0 ? _sim.Buildings.Get(lair.RaidTarget) : null;
        if (target == null || target.Owner != lair.RaidPlayer || !target.Active)
        {
            // Its storage is down or taken: the raid goes for the same player's next one, if there is one in range.
            int first = u.IndexOf(lair.RaiderIds[0]);
            target = RaidTargetNear(lair, raid, u.X[first].FloorToInt(), u.Z[first].FloorToInt(), lair.RaidPlayer);
            lair.RaidTarget = target?.Id ?? 0;
        }
        bool givenUp = target == null || _sim.Tick >= lair.RaidEnds;
        bool burrow = Burrows(lair);
        Fix64 home = Fix64.FromInt(HomeRadius);
        _raidWalk.Clear();
        _raidBatter.Clear();
        _raidHome.Clear();
        for (int k = 0; k < lair.RaiderIds.Count; k++)
        {
            int id = lair.RaiderIds[k];
            int i = u.IndexOf(id);
            int load = LoadOf(lair, id);
            // A burrower under the ground (or digging in) goes on where it was going; once laden or the raid is over it
            // turns for home under the ground (MonsterSystem.Burrows.cs).
            if (burrow && DelveOf(id) is { } delve)
            {
                if ((load >= 0 || givenUp) && !delve.Home) StartDelve(lair, id, lair.HomeX, lair.HomeZ, home: true);
                else if (!delve.Home && target != null && delve.GoalX != target.X + target.Def.SizeX / 2) StartDelve(lair, id, target.X + target.Def.SizeX / 2, target.Z + target.Def.SizeZ / 2, home: false);
                continue;
            }
            if (load >= 0 || givenUp)
            {
                if (Distance2(i, lair) <= home * home)
                {
                    // Home: what it carries goes on the hoard, and it guards the camp again.
                    if (load >= 0)
                    {
                        var (_, g, n) = lair.LoadList[load];
                        lair.Hoard[(int)g] += n;
                        lair.LoadList.RemoveAt(load);
                    }
                    lair.RaiderIds.RemoveAt(k--);
                    continue;
                }
                if (burrow && DelveFor(lair, id, lair.HomeX, lair.HomeZ, home: true, target)) continue;
                bool headed = u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ && !u.FightsOnTheWay(i);
                if (!headed) _raidHome.Add(id);
                continue;
            }
            if (u.Target[i] != 0) continue; // fighting someone on the way
            if (target!.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= StealReach)
            {
                var good = MostHeld(target);
                int n = Math.Min(raid.Carry, target.Stock[(int)good]);
                if (n > 0)
                {
                    target.Stock[(int)good] -= n;
                    int at = ~SearchLoad(lair, id);
                    lair.LoadList.Insert(at, (id, good, n));
                    _raidHome.Add(id);
                }
                else if (u.TargetBuilding[i] != target.Id) _raidBatter.Add(id);
                continue;
            }
            if (u.TargetBuilding[i] != 0 || u.Order[i] != UnitOrder.Idle) continue; // on its way
            if (burrow && DelveFor(lair, id, target.X + target.Def.SizeX / 2, target.Z + target.Def.SizeZ / 2, home: false, target)) continue;
            _raidWalk.Add(id);
        }
        if (_raidHome.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _raidHome.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
        if (_raidBatter.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, _raidBatter.ToArray(), target!.Id));
        if (_raidWalk.Count > 0)
            GoRaid(lair, _raidWalk.ToArray(), target!.X + target.Def.SizeX / 2, target.Z + target.Def.SizeZ / 2);
    }

    /// <summary>
    /// Sends raiders at the storage at (x, z): walkers fight their way there; flyers (harpies) fly straight over whoever
    /// is in the way, after the goods and not a fight.
    /// </summary>
    private void GoRaid(Lair lair, int[] ids, int x, int z)
    {
        if (lair.Monster.Flies) _sim.Issue(new MoveCommand(Simulation.WildPlayer, ids, x, z));
        else _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, ids, x, z));
    }

    /// <summary>The good building b holds most of (the first in <see cref="Goods.All"/> on a tie).</summary>
    private static Good MostHeld(Building b)
    {
        Good best = Goods.All[0];
        foreach (var g in Goods.All)
            if (b.Stock[(int)g] > b.Stock[(int)best]) best = g;
        return best;
    }

    // Where raider id's load is in the lair's loads (sorted by id), or the complement of where it would go.
    private static int SearchLoad(Lair lair, int id)
    {
        int lo = 0, hi = lair.LoadList.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2, m = lair.LoadList[mid].Id;
            if (m == id) return mid;
            if (m < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    private static int LoadOf(Lair lair, int id) => lair.LoadList.Count == 0 ? -1 : Math.Max(-1, SearchLoad(lair, id));

    /// <summary>A raider of the lair's, unit i, fell to the player's units: what it carried goes to their storage nearest it.</summary>
    private void TakeBack(Lair lair, int i, int player)
    {
        int at = LoadOf(lair, U.Id[i]);
        if (at < 0) return;
        var (_, g, n) = lair.LoadList[at];
        lair.LoadList.RemoveAt(at);
        if (player >= 0 && player < Simulation.WildPlayer && Economy.NearestStorage(player, U.X[i].FloorToInt(), U.Z[i].FloorToInt()) is { } store)
            store.Stock[(int)g] += n;
    }

    /// <summary>The lair's reward and what its raiders hoarded, together, in the order of <see cref="Goods.All"/> after the reward's own.</summary>
    private static GoodAmount[] WithHoard(Lair lair)
    {
        var reward = lair.Monster.Lair!.Reward;
        bool any = false;
        foreach (int n in lair.Hoard) any |= n > 0;
        if (!any) return reward;
        var list = new List<GoodAmount>();
        foreach (var r in reward) list.Add(new GoodAmount(r.Good, r.Amount + lair.Hoard[(int)r.Good]));
        foreach (var g in Goods.All)
        {
            if (lair.Hoard[(int)g] == 0) continue;
            bool listed = false;
            foreach (var r in reward) listed |= r.Good == g;
            if (!listed) list.Add(new GoodAmount(g, lair.Hoard[(int)g]));
        }
        return list.ToArray();
    }

    /// <summary>
    /// A raiding lair placed in test mode (<see cref="Sandbox.SandboxSystem"/>): a pack that grows hatches at once until it is
    /// strong enough to send a raid (more than <see cref="RaidDef.Party"/>, as it would be in the middle of a match), and
    /// the first raid goes out after <paramref name="ticks"/>, so it can be watched.
    /// </summary>
    public void ReadyRaid(Lair lair, int ticks)
    {
        var def = lair.Monster.Lair!;
        while (def.GrowTicks > 0 && lair.PackIds.Count <= def.Raid!.Party && lair.PackIds.Count < def.GrowTo)
        {
            int had = lair.PackIds.Count;
            Grow(lair);
            if (lair.PackIds.Count == had) break; // no ground by the den for another
        }
        lair.NextRaid = _sim.Tick + ticks;
    }
}
