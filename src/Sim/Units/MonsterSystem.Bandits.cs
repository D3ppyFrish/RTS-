using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a bandit hideout's party is doing (see <see cref="LairDef.Waylay"/>).</summary>
public enum WaylayState : byte
{
    /// <summary>At the camp, waiting for the next ambush.</summary>
    Home,
    /// <summary>On its way to the spot by the road where it will lie in wait.</summary>
    Going,
    /// <summary>Lying in wait by the road, hidden, for a caravan or cart to come by.</summary>
    Waiting,
    /// <summary>Fallen on a caravan or cart: robbing it, and cutting it down.</summary>
    Robbing,
    /// <summary>Making for the camp with what it took, or empty-handed.</summary>
    Returning,
}

/// <summary>
/// Bandit hideouts (a lair with <see cref="LairDef.Waylay"/>, the bandits; see "Bandits" in docs/rules.md): outlaws' camps
/// hidden under the trees, whose parties waylay the roads the players' caravans and carts take.
/// <list type="bullet">
/// <item>The hideout's camp (its totem) stands under the trees with no glade cleared round it (see
/// <see cref="RaiseTotem"/>), so the forest hides it from afar (VisionSystem.Forest.cs): it is found by walking into the
/// woods, or seen from high ground.</item>
/// <item>From <see cref="WaylayDef.FirstTicks"/>, and <see cref="WaylayDef.EveryTicks"/> after each ambush ends, a hideout
/// more than a <see cref="WaylayDef.Party"/> strong with none of it fighting looks at the players' caravans and carts on the
/// move within <see cref="WaylayDef.Range"/> of the camp, and picks the road nearest the camp: the spot on the straight way
/// from where such a one is to where it is going that lies nearest the camp (<see cref="AmbushSpot"/>), at least
/// <see cref="AmbushTownGap"/> columns from every player's building. A party of the newest goes there and lies in wait.</item>
/// <item>Lying in wait with nobody to fight, a bandit is hidden as a bog horror in its pool is (<see cref="LyingInWait"/>):
/// players see it only from <see cref="VisionSystem.SpotSubmerged"/> columns, and nobody's units go for it on their own from
/// further. A player whose unit spots a party lying in wait is warned (<see cref="GameEventKind.AmbushSpotted"/>).</item>
/// <item>The first caravan or cart of a player's to come within <see cref="WaylayDef.Spring"/> columns of the ambush is
/// fallen on, unless it has an escort: at least as many of its owner's fighting units within <see cref="WaylayDef.Escort"/>
/// columns of it as there are bandits in the party, in which case the bandits let it pass and keep hidden. Each bandit's
/// first blow out of the ambush is <see cref="WaylayDef.Strike"/> percent harder (as the bog horrors', see
/// <see cref="Spring"/>), and the owner hears of it (<see cref="GameEventKind.Ambushed"/>).</item>
/// <item>A bandit that comes within <see cref="RobReach"/> of the caravan or cart takes up to <see cref="WaylayDef.Carry"/>
/// of what it carries and makes for the camp with it, fighting nobody; the rest cut it down. When it is down or robbed bare,
/// or after <see cref="RobTicks"/>, the party goes home. Brought home, the goods go on the hoard, which whoever knocks the
/// camp down gets back with its reward; a laden bandit killed on the way pays its load to the killer (as the gnolls').</item>
/// </list>
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>The nearest an ambush is laid to any player's building (columns): bandits waylay the roads, not the towns.</summary>
    public const int AmbushTownGap = 20;
    /// <summary>Columns from its spot within which a bandit going there counts as arrived and lies in wait.</summary>
    public const int AmbushArrive = 3;
    /// <summary>Blocks from a caravan or cart within which a bandit robs it.</summary>
    public static readonly Fix64 RobReach = Fix64.FromRatio(5, 2);
    /// <summary>The longest a party goes on falling on one caravan or cart before it goes home (ticks).</summary>
    public const int RobTicks = 30 * Simulation.TicksPerSecond;
    /// <summary>The longest a party takes to reach its spot before it gives the ambush up (ticks).</summary>
    public const int GoingTicks = 90 * Simulation.TicksPerSecond;

    // The bandits lying in wait now, by id, sorted.
    private readonly List<int> _waiting = new();
    private readonly List<int> _waylayHome = new(), _waylayAttack = new();

    /// <summary>
    /// True if unit i is a bandit lying in wait by a road with nobody to fight (see <see cref="WaylayState.Waiting"/>):
    /// players with fog of war on see it only from close by, as a monster lying in the water, and the game draws it crouched.
    /// </summary>
    public bool LyingInWait(int i) =>
        _waiting.Count > 0 && (uint)i < (uint)U.Count && U.Target[i] == 0 && _waiting.BinarySearch(U.Id[i]) >= 0;

    /// <summary>True if unit i hides from other players until they are close: lying in the water or lying in wait.</summary>
    public bool Hidden(int i) => Submerged(i) || LyingInWait(i);

    /// <summary>
    /// Match setup, after the barrows: the bandit hideouts (<see cref="LairDef.Waylay"/>), <see cref="LairDef.Count"/> of each
    /// monster's for each 512 by 512 blocks of map (<see cref="WildCount"/>), spread as <see cref="PlaceWild()"/> spreads the
    /// rest and <see cref="WildGap"/> from the herds too. Their bandits come at the hideout's first step (as the barrows'
    /// dead rise, see <see cref="Lair.Unrisen"/>). Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceHideouts()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Waylay == null) continue;
            int count = WildCount(def.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0xBA4D17E5UL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z) || NearTown(x, z)) continue;
                if (Place(monster, x, z, pack: false) is { } lair)
                {
                    lair.Unrisen = true;
                    placed.Add(lair);
                }
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// How near a city-state or a player's start bandits keep their hideout, in columns: far enough that its guards are
    /// not met on the first roads out of a town, so the bandits come to the traffic by their ambushes.
    /// </summary>
    public const int HideoutTownGap = 72;

    // True if column (x, z) is within HideoutTownGap of a city-state or of any building standing (the players' starts).
    private bool NearTown(int x, int z)
    {
        long gap2 = (long)HideoutTownGap * HideoutTownGap;
        foreach (var town in _sim.Cities.Towns)
            if (Dist2(x, z, town.X, town.Z) < gap2) return true;
        foreach (var b in _sim.Buildings.All)
            if ((uint)b.Owner < Simulation.WildPlayer && Dist2(x, z, b.X, b.Z) < gap2) return true;
        return false;
    }

    private static long Dist2(int ax, int az, int bx, int bz) => (long)(ax - bx) * (ax - bx) + (long)(az - bz) * (az - bz);

    /// <summary>True if unit c is a caravan or cart of a player's on land, alive: what bandits waylay.</summary>
    private bool Waylayable(int c)
    {
        var u = U;
        if ((uint)u.Owner[c] >= Simulation.WildPlayer || u.Hp[c] <= 0 || u.Aboard[c] != 0) return false;
        var def = Def(c);
        return def.IsTrader || def.IsCart;
    }

    /// <summary>
    /// Where the hideout lays its next ambush, for the players' caravans and carts on the move within the waylay's range of
    /// the camp: on each one's straight way from where it is to where it is going, the column nearest the camp; of those,
    /// the one nearest the camp (ties to the lower unit id) on dry ground at least <see cref="AmbushTownGap"/> from every
    /// player's building. Null if there is none.
    /// </summary>
    public (int X, int Y, int Z)? AmbushSpot(Lair lair)
    {
        var w = lair.Monster.Lair!.Waylay!;
        var u = U;
        (int X, int Y, int Z)? best = null;
        long bestD = long.MaxValue;
        int bestId = int.MaxValue;
        long range2 = (long)w.Range * w.Range;
        for (int c = 0; c < u.Count; c++)
        {
            if (!Waylayable(c) || u.Order[c] != UnitOrder.Move) continue;
            int ax = u.X[c].FloorToInt(), az = u.Z[c].FloorToInt();
            long ddx = ax - lair.X, ddz = az - lair.Z;
            if (ddx * ddx + ddz * ddz > range2) continue;
            var (px, pz) = NearestOnWay(ax, az, u.OrderX[c], u.OrderZ[c], lair.X, lair.Z);
            long dx = px - lair.X, dz = pz - lair.Z, d = dx * dx + dz * dz;
            if (d > bestD || (d == bestD && u.Id[c] >= bestId)) continue;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || World.Get(px, py, pz) == BlockType.Water) continue;
            bool clear = true;
            foreach (var b in _sim.Buildings.All)
                if ((uint)b.Owner < Simulation.WildPlayer && b.ColumnDistance(px, pz) < AmbushTownGap) { clear = false; break; }
            if (!clear) continue;
            (best, bestD, bestId) = ((px, py, pz), d, u.Id[c]);
        }
        return best;
    }

    /// <summary>The column on the straight way from (ax, az) to (bx, bz) nearest (x, z), in whole numbers.</summary>
    public static (int X, int Z) NearestOnWay(int ax, int az, int bx, int bz, int x, int z)
    {
        long vx = bx - ax, vz = bz - az, len2 = vx * vx + vz * vz;
        if (len2 == 0) return (ax, az);
        long t = (x - ax) * vx + (z - az) * vz; // over len2
        if (t <= 0) return (ax, az);
        if (t >= len2) return (bx, bz);
        // Rounded to the nearest column.
        return ((int)(ax + (2 * t * vx + (t * vx >= 0 ? len2 : -len2)) / (2 * len2)),
                (int)(az + (2 * t * vz + (t * vz >= 0 ? len2 : -len2)) / (2 * len2)));
    }

    /// <summary>Once a second for a bandit hideout not cleared: lays an ambush when it is time, and drives the one laid.</summary>
    private void Waylay(Lair lair)
    {
        var w = lair.Monster.Lair!.Waylay!;
        var u = U;
        lair.RaiderIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        lair.LoadList.RemoveAll(l => U.IndexOf(l.Id) is var i && (i < 0 || !IsWild(i)));
        if (lair.RaiderIds.Count == 0)
        {
            if (lair.Waylay != WaylayState.Home) EndAmbush(lair, w);
            if (_sim.Tick >= lair.NextRaid) LayAmbush(lair, w);
            if (lair.RaiderIds.Count == 0) return;
        }
        switch (lair.Waylay)
        {
            case WaylayState.Going:
                StepGoing(lair, w);
                break;
            case WaylayState.Waiting:
                StepWaiting(lair, w);
                break;
        }
        if (lair.Waylay == WaylayState.Returning) StepReturning(lair);
    }

    /// <summary>
    /// Every tick while a hideout's party is falling on a caravan or cart (after the fighting, so a bandit that reaches it
    /// robs it before the next blows land).
    /// </summary>
    private void Rob(Lair lair)
    {
        lair.RaiderIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        lair.LoadList.RemoveAll(l => U.IndexOf(l.Id) is var i && (i < 0 || !IsWild(i)));
        if (lair.RaiderIds.Count == 0) return; // the next look ends the ambush
        StepRobbing(lair, lair.Monster.Lair!.Waylay!);
    }

    private void LayAmbush(Lair lair, WaylayDef w)
    {
        var u = U;
        if (lair.PackIds.Count <= w.Party) return;
        foreach (int id in lair.PackIds)
            if (u.Target[u.IndexOf(id)] != 0) return; // fighting at home: not now
        // Nobody on the roads: look again in a few seconds.
        if (AmbushSpot(lair) is not { } spot)
        {
            lair.NextRaid = _sim.Tick + 5 * Simulation.TicksPerSecond;
            return;
        }
        for (int k = lair.PackIds.Count - w.Party; k < lair.PackIds.Count; k++) lair.RaiderIds.Add(lair.PackIds[k]);
        (lair.WaylayX, lair.WaylayY, lair.WaylayZ) = spot;
        lair.Waylay = WaylayState.Going;
        lair.RaidEnds = _sim.Tick + GoingTicks;
        lair.RaidPlayer = -1;
        lair.WaylayPrey = 0;
        lair.Warned = 0;
        _sim.Issue(new MoveCommand(Simulation.WildPlayer, lair.RaiderIds.ToArray(), spot.X, spot.Z, spot.Y));
    }

    /// <summary>The ambush is over (the party is home, or gone): the next one is laid <see cref="WaylayDef.EveryTicks"/> later.</summary>
    private void EndAmbush(Lair lair, WaylayDef w)
    {
        foreach (int id in lair.RaiderIds) Unwait(id);
        lair.Waylay = WaylayState.Home;
        lair.RaidEnds = 0;
        lair.WaylayPrey = 0;
        lair.NextRaid = Math.Max(lair.NextRaid, _sim.Tick + w.EveryTicks);
    }

    private void Unwait(int id)
    {
        int k = _waiting.BinarySearch(id);
        if (k >= 0) _waiting.RemoveAt(k);
    }

    private void StepGoing(Lair lair, WaylayDef w)
    {
        var u = U;
        bool there = true;
        foreach (int id in lair.RaiderIds)
        {
            int i = u.IndexOf(id);
            if (Math.Abs(u.X[i].FloorToInt() - lair.WaylayX) > AmbushArrive || Math.Abs(u.Z[i].FloorToInt() - lair.WaylayZ) > AmbushArrive)
            {
                there = false;
                // Fought on the way (or stopped short): on to the spot once free.
                if (u.Target[i] == 0 && u.Order[i] == UnitOrder.Idle) _sim.SendUnit(i, lair.WaylayX, lair.WaylayZ, lair.WaylayY);
            }
        }
        if (there)
        {
            lair.Waylay = WaylayState.Waiting;
            lair.RaidEnds = _sim.Tick + w.WaitTicks;
            foreach (int id in lair.RaiderIds)
            {
                int k = _waiting.BinarySearch(id);
                if (k < 0) _waiting.Insert(~k, id);
            }
        }
        else if (_sim.Tick >= lair.RaidEnds) MakeOff(lair);
    }

    private void StepWaiting(Lair lair, WaylayDef w)
    {
        var u = U;
        WarnSpotters(lair, w);
        int prey = -1;
        long preyD = long.MaxValue;
        long spring2 = (long)w.Spring * w.Spring;
        for (int c = 0; c < u.Count; c++)
        {
            if (!Waylayable(c)) continue;
            long dx = u.X[c].FloorToInt() - lair.WaylayX, dz = u.Z[c].FloorToInt() - lair.WaylayZ, d = dx * dx + dz * dz;
            if (d > spring2 || d > preyD || (d == preyD && u.Id[c] > u.Id[prey])) continue;
            if (Escorted(c, w, lair.RaiderIds.Count)) continue; // too well guarded: let it pass and keep hidden
            (prey, preyD) = (c, d);
        }
        if (prey >= 0)
        {
            FallOn(lair, prey);
            return;
        }
        if (_sim.Tick >= lair.RaidEnds) MakeOff(lair);
    }

    /// <summary>True if at least <paramref name="party"/> of caravan c's owner's fighting units are within the escort's reach of it.</summary>
    private bool Escorted(int c, WaylayDef w, int party)
    {
        var u = U;
        int owner = u.Owner[c], cx = u.X[c].FloorToInt(), cz = u.Z[c].FloorToInt(), n = 0;
        long reach2 = (long)w.Escort * w.Escort;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != owner || u.Hp[j] <= 0 || u.Aboard[j] != 0) continue;
            var def = Def(j);
            if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || def.IsBoat) continue;
            long dx = u.X[j].FloorToInt() - cx, dz = u.Z[j].FloorToInt() - cz;
            if (dx * dx + dz * dz <= reach2 && ++n >= party) return true;
        }
        return false;
    }

    /// <summary>
    /// Tells each player who has a caravan or cart within the waylay's range of the camp, the first time one of their
    /// units sees the party lying in wait (from close by, with fog of war on), where it lies.
    /// </summary>
    private void WarnSpotters(Lair lair, WaylayDef w)
    {
        var u = U;
        long range2 = (long)w.Range * w.Range;
        for (int p = 0; p < Simulation.WildPlayer && p < 31; p++)
        {
            if ((lair.Warned & (1 << p)) != 0) continue;
            bool atRisk = false;
            for (int c = 0; c < u.Count && !atRisk; c++)
            {
                if (u.Owner[c] != p || !Waylayable(c)) continue;
                long dx = u.X[c].FloorToInt() - lair.X, dz = u.Z[c].FloorToInt() - lair.Z;
                atRisk = dx * dx + dz * dz <= range2;
            }
            if (!atRisk) continue;
            foreach (int id in lair.RaiderIds)
            {
                if (!_sim.Vision.SeesUnit(p, u.IndexOf(id))) continue;
                lair.Warned |= 1 << p;
                _sim.Events.AmbushSpotted(p, lair, lair.RaiderIds.Count);
                break;
            }
        }
    }

    /// <summary>The party falls on caravan or cart c: each strikes its first blow harder, and c's owner hears of it.</summary>
    private void FallOn(Lair lair, int c)
    {
        var u = U;
        lair.Waylay = WaylayState.Robbing;
        lair.WaylayPrey = u.Id[c];
        lair.RaidPlayer = u.Owner[c];
        lair.RaidEnds = _sim.Tick + RobTicks;
        lair.Ambushes++;
        foreach (int id in lair.RaiderIds)
        {
            Unwait(id);
            int i = u.IndexOf(id);
            Attack(i, c);
            int k = _ambush.BinarySearch(id);
            if (k < 0) _ambush.Insert(~k, id);
        }
        _sim.Events.Ambushed(u.Owner[c], c, lair, lair.RaiderIds.Count);
    }

    private void StepRobbing(Lair lair, WaylayDef w)
    {
        var u = U;
        int c = lair.WaylayPrey != 0 ? u.IndexOf(lair.WaylayPrey) : -1;
        if (c >= 0 && !Waylayable(c)) c = -1;
        _waylayHome.Clear();
        _waylayAttack.Clear();
        bool anyEmpty = false;
        foreach (int id in lair.RaiderIds)
        {
            int i = u.IndexOf(id);
            if (LoadOf(lair, id) >= 0) continue; // laden: on its way home (see StepReturning)
            if (c >= 0 && u.CarryAmount[c] > 0)
            {
                Fix64 dx = u.X[i] - u.X[c], dz = u.Z[i] - u.Z[c];
                if (dx * dx + dz * dz <= RobReach * RobReach)
                {
                    int n = Math.Min(w.Carry, u.CarryAmount[c]);
                    var good = u.Carry[c];
                    u.CarryAmount[c] -= n;
                    if (u.CarryAmount[c] == 0) Economy.Robbed(c);
                    lair.LoadList.Insert(~SearchLoad(lair, id), (id, good, n));
                    lair.Robbed += n;
                    _waylayHome.Add(id);
                    continue;
                }
            }
            anyEmpty = true;
            if (c >= 0 && u.Target[i] == 0) _waylayAttack.Add(i);
        }
        if (_waylayHome.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _waylayHome.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
        foreach (int i in _waylayAttack) Attack(i, c);
        // The caravan is down, gone, or the robbing has lasted long enough: home with whatever was taken.
        if (!anyEmpty || c < 0 || _sim.Tick >= lair.RaidEnds) MakeOff(lair);
    }

    /// <summary>The whole party makes for the camp, fighting nobody.</summary>
    private void MakeOff(Lair lair)
    {
        foreach (int id in lair.RaiderIds) Unwait(id);
        lair.Waylay = WaylayState.Returning;
        lair.WaylayPrey = 0;
        lair.RaidEnds = 0;
        StepReturning(lair);
    }

    private void StepReturning(Lair lair)
    {
        var u = U;
        Fix64 home = Fix64.FromInt(HomeRadius);
        _waylayHome.Clear();
        for (int k = 0; k < lair.RaiderIds.Count; k++)
        {
            int id = lair.RaiderIds[k];
            int i = u.IndexOf(id);
            if (Distance2(i, lair) <= home * home)
            {
                // Home: what it carries goes on the hoard, and it guards the camp again.
                int load = LoadOf(lair, id);
                if (load >= 0)
                {
                    var (_, g, n) = lair.LoadList[load];
                    lair.Hoard[(int)g] += n;
                    lair.LoadList.RemoveAt(load);
                }
                lair.RaiderIds.RemoveAt(k--);
                continue;
            }
            bool headed = u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.HomeX && u.OrderZ[i] == lair.HomeZ && !u.FightsOnTheWay(i);
            if (!headed) _waylayHome.Add(id);
        }
        if (_waylayHome.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _waylayHome.ToArray(), lair.HomeX, lair.HomeZ, lair.HomeY));
        if (lair.RaiderIds.Count == 0) EndAmbush(lair, lair.Monster.Lair!.Waylay!);
    }

    /// <summary>The hideout lays its next ambush as soon as it can (test mode; see also <see cref="ReadyAmbush"/>).</summary>
    public void CallAmbush(Lair lair)
    {
        if (lair.Monster.Lair?.Waylay == null || lair.Cleared) return;
        lair.NextRaid = Math.Min(lair.NextRaid, _sim.Tick + 1);
    }

    /// <summary>Test mode: a hideout just placed takes in the bandits it needs to send a party, and lays an ambush as soon as it can.</summary>
    public void ReadyAmbush(Lair lair)
    {
        if (lair.Monster.Lair?.Waylay is not { } w || lair.Cleared) return;
        for (int tries = 0; lair.PackIds.Count <= w.Party && tries < w.Party + 1; tries++)
        {
            lair.NextBirth = 0;
            Grow(lair);
        }
        CallAmbush(lair);
    }
}
