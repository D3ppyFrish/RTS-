using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>A burrowing monster going under the ground (see <c>MonsterSystem.Burrows.cs</c>).</summary>
public sealed class Delve
{
    /// <summary>The monster (unit id).</summary>
    public int Id { get; internal set; }
    /// <summary>The lair whose raid it is on (lair id).</summary>
    public int Lair { get; internal set; }
    /// <summary>False while it digs in (still, and open to blows), true once it is under the ground.</summary>
    public bool Under { get; internal set; }
    /// <summary>Ticks of digging in left (while not <see cref="Under"/>).</summary>
    public int Timer { get; internal set; }
    /// <summary>The column it tunnels for.</summary>
    public int GoalX { get; internal set; }
    public int GoalZ { get; internal set; }
    /// <summary>True if it is going home to its den (laden, or the raid is over), not at a town.</summary>
    public bool Home { get; internal set; }
    /// <summary>The tick it started digging in.</summary>
    public long Since { get; internal set; }
}

/// <summary>
/// Burrowers (<see cref="LairDef.Burrow"/>, the rockmaws' raids; see "Rockmaws burrow under the walls" in docs/rules.md): a
/// lair whose raiders burrow sends them under the ground, not over it. A raider sent off digs in where it stands for
/// <see cref="BurrowDef.DigTicks"/> (still, and open to blows), then is under the ground (<see cref="UnitStore.Delving"/>):
/// out of everyone's reach and sight, moved here and not by walking, straight for where it is going at
/// <see cref="BurrowDef.Speed"/> blocks a second, under walls, water and buildings alike. Only the churned earth it heaves
/// up over itself (<see cref="Churn"/>) shows where it is: anyone who sees that column sees it coming, and a listening post
/// hears it as it hears a sapper. It comes up:
/// <list type="bullet">
/// <item>beside the storage it raids, bursting up (<see cref="Burst"/>): a crater where it comes up, and every enemy within
/// <see cref="BurrowDef.Radius"/> takes <see cref="BurrowDef.Burst"/> and is thrown down for <see cref="BurrowDef.KnockTicks"/>
/// (one holding its ground, in a shield wall or on the hold stance, takes half and keeps its feet);</item>
/// <item>under an army on the way: <see cref="BurrowDef.Army"/> or more enemy soldiers within its radius, the same burst;</item>
/// <item>where a listening post of an enemy's hears it (within the post's hearing): driven up, dazed for
/// <see cref="BurrowDef.DazeTicks"/> and with no burst, and it walks the rest of the raid, there and home;</item>
/// <item>at its den, going home, quietly.</item>
/// </list>
/// The player it raids feels the ground rumble (<see cref="GameEventKind.Rumbling"/>) once one of the party is within
/// <see cref="BurrowDef.Warn"/> columns of the storage, and from then on knows where they are. Once it has its load, or the
/// raid is over, a raider on the surface digs in again and goes home under the ground: catch it while it digs in.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Seconds the churned earth over a burrower's way stays heaped up before it settles.</summary>
    public const int ChurnSeconds = 20;
    /// <summary>Columns from where it is going (the storage's footprint, or the den) at which a burrower comes up.</summary>
    public const int SurfaceReach = 2;
    /// <summary>Columns round where it would come up that it looks for open ground to come up on.</summary>
    public const int SurfaceRoom = 6;
    /// <summary>A raider on the surface further than this (columns) from the storage goes under the ground again to get there.</summary>
    public const int DelveAgain = 10;
    /// <summary>Levels off the ground over a burrower that units still count as over it (a burst reaches them, an army is felt).</summary>
    public const int BurstHeight = 3;

    // The burrowers digging in or under the ground, by unit id (ascending).
    private readonly List<Delve> _delves = new();
    // The churned earth: each column a burrower went under and the tick it did, oldest first.
    private readonly List<(int X, int Z, long Tick)> _churn = new();
    // Where burrowers burst or were driven up (column, level, tick, burst or not), newest last, for the look.
    private readonly List<(int X, int Y, int Z, long Tick, bool Burst)> _ups = new();
    private readonly List<int> _burstHit = new(), _burstStruck = new();

    /// <summary>The burrowers digging in or under the ground now, by unit id.</summary>
    public IReadOnlyList<Delve> Delves => _delves;

    /// <summary>The churned earth over the burrowers' ways in the last <see cref="ChurnSeconds"/>: column and when, oldest first.</summary>
    public IReadOnlyList<(int X, int Z, long Tick)> Churn => _churn;

    /// <summary>Where burrowers came up lately (oldest first): column, level, tick, and whether it burst up (or was driven up).</summary>
    public IReadOnlyList<(int X, int Y, int Z, long Tick, bool Burst)> Ups => _ups;

    /// <summary>Times a burrower burst up since the match began.</summary>
    public int Bursts { get; private set; }
    /// <summary>Times a listening post drove a burrower up since the match began.</summary>
    public int DrivenUp { get; private set; }

    private static bool Burrows(Lair lair) => lair.Monster.Lair!.Burrow != null;

    private int FindDelve(int id)
    {
        int lo = 0, hi = _delves.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2, m = _delves[mid].Id;
            if (m == id) return mid;
            if (m < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return ~lo;
    }

    /// <summary>The burrower with unit id <paramref name="id"/> digging in or under the ground, or null.</summary>
    public Delve? DelveOf(int id) => _delves.Count > 0 && FindDelve(id) is var k && k >= 0 ? _delves[k] : null;

    /// <summary>True if unit i is digging in to go under the ground.</summary>
    public bool DiggingIn(int i) => (uint)i < (uint)U.Count && DelveOf(U.Id[i]) is { Under: false };

    /// <summary>
    /// True if the player knows where burrower i is under the ground without seeing or hearing it: it is on a raid at them
    /// and the ground has rumbled under their town (see <see cref="GameEventKind.Rumbling"/>).
    /// </summary>
    public bool Felt(int player, int i)
    {
        if (DelveOf(U.Id[i]) is not { Home: false } d) return false;
        var lair = LairById(d.Lair);
        return lair != null && lair.Rumbled && lair.RaidPlayer == player;
    }

    private Lair? LairById(int id)
    {
        foreach (var lair in _lairs)
            if (lair.Id == id) return lair;
        return null;
    }

    /// <summary>
    /// Raider id of the burrowing lair goes under the ground for column (x, z), home or at a town: it digs in where it stands
    /// first. One under the ground already turns for (x, z).
    /// </summary>
    private void StartDelve(Lair lair, int id, int x, int z, bool home)
    {
        int k = FindDelve(id);
        if (k >= 0)
        {
            var d = _delves[k];
            (d.GoalX, d.GoalZ, d.Home) = (x, z, home);
            return;
        }
        int i = U.IndexOf(id);
        if (i < 0) return;
        _delves.Insert(~k, new Delve { Id = id, Lair = lair.Id, Timer = lair.Monster.Lair!.Burrow!.DigTicks, GoalX = x, GoalZ = z, Home = home, Since = _sim.Tick });
        Still(i);
    }

    // Unit i stops where it is: no order, no fight.
    private void Still(int i)
    {
        var u = U;
        u.ClearCombat(i);
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
    }

    /// <summary>Every tick: burrowers dig in, tunnel on, and come up where they come up.</summary>
    private void StepBurrows()
    {
        long tick = _sim.Tick;
        if (_churn.Count > 0 && _churn[0].Tick < tick - ChurnSeconds * Simulation.TicksPerSecond)
            _churn.RemoveAll(c => c.Tick < tick - ChurnSeconds * Simulation.TicksPerSecond);
        if (_ups.Count > 0 && _ups[0].Tick < tick - 10 * Simulation.TicksPerSecond)
            _ups.RemoveAll(c => c.Tick < tick - 10 * Simulation.TicksPerSecond);
        var u = U;
        for (int k = 0; k < _delves.Count; k++)
        {
            var d = _delves[k];
            int i = u.IndexOf(d.Id);
            var lair = LairById(d.Lair);
            if (i < 0 || !IsWild(i) || u.Hp[i] <= 0 || lair == null)
            {
                if (i >= 0) u.Delving[i] = false;
                _delves.RemoveAt(k--);
                continue;
            }
            var def = lair.Monster.Lair!.Burrow!;
            if (!d.Under)
            {
                // Digging in: it stands still and strikes nobody, open to blows, then it is gone under the ground.
                u.Stunned[i] = Math.Max(u.Stunned[i], 2);
                u.Cooldown[i] = Math.Max(u.Cooldown[i], 2);
                if (--d.Timer > 0) continue;
                d.Under = true;
                u.Delving[i] = true;
                Still(i);
                Bury(i);
                AddChurn(u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                continue;
            }
            if (Tunnel(lair, def, d, i)) _delves.RemoveAt(k--);
        }
    }

    // Unit i, under the ground, has its feet in the ground under its column (out of the water, the lava and the light).
    private void Bury(int i)
    {
        int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
        int top = World.SurfaceHeight(x, z);
        U.Y[i] = Math.Max(1, top - 1);
    }

    private void AddChurn(int x, int z)
    {
        if (_churn.Count > 0 && _churn[^1].X == x && _churn[^1].Z == z) return;
        _churn.Add((x, z, _sim.Tick));
    }

    /// <summary>Burrower i tunnels a tick's way on, and comes up if it is time. True if it came up.</summary>
    private bool Tunnel(Lair lair, BurrowDef def, Delve d, int i)
    {
        var u = U;
        Fix64 gx = Fix64.FromInt(d.GoalX) + Fix64.Half, gz = Fix64.FromInt(d.GoalZ) + Fix64.Half;
        Fix64 dx = gx - u.X[i], dz = gz - u.Z[i];
        Fix64 dist = Fix64.Sqrt(dx * dx + dz * dz);
        Fix64 step = def.Speed / Simulation.TicksPerSecond;
        int ox = u.X[i].FloorToInt(), oz = u.Z[i].FloorToInt();
        if (dist > step)
        {
            u.X[i] += dx * step / dist;
            u.Z[i] += dz * step / dist;
            u.FaceX[i] = dx / dist;
            u.FaceZ[i] = dz / dist;
        }
        else (u.X[i], u.Z[i]) = (gx, gz);
        int x = Math.Clamp(u.X[i].FloorToInt(), 0, World.SizeX - 1), z = Math.Clamp(u.Z[i].FloorToInt(), 0, World.SizeZ - 1);
        u.X[i] = Fix64.Clamp(u.X[i], Fix64.Zero, Fix64.FromInt(World.SizeX) - Fix64.Half);
        u.Z[i] = Fix64.Clamp(u.Z[i], Fix64.Zero, Fix64.FromInt(World.SizeZ) - Fix64.Half);
        if (x != ox || z != oz)
        {
            Bury(i);
            AddChurn(x, z);
        }
        // A listening post that hears it drives it up where it is, dazed (it walks the rest of the raid).
        if (HeardBy(x, z) is { } post)
        {
            Surface(lair, def, i, x, z, burst: false);
            u.Stunned[i] = Math.Max(u.Stunned[i], def.DazeTicks);
            u.Cooldown[i] = Math.Max(u.Cooldown[i], def.DazeTicks);
            int at = lair.WalkerIds.BinarySearch(u.Id[i]);
            if (at < 0) lair.WalkerIds.Insert(~at, u.Id[i]);
            DrivenUp++;
            _ups.Add((u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), _sim.Tick, false));
            _sim.Events.DrivenUp(post.Owner, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), lair);
            return true;
        }
        if (d.Home)
        {
            if (Math.Max(Math.Abs(x - d.GoalX), Math.Abs(z - d.GoalZ)) > SurfaceReach) return false;
            Surface(lair, def, i, x, z, burst: false);
            return true;
        }
        var target = lair.RaidTarget != 0 ? _sim.Buildings.Get(lair.RaidTarget) : null;
        if (target != null && !lair.Rumbled && target.ColumnDistance(x, z) <= def.Warn)
        {
            // The ground rumbles under the town it is coming for: from now on its owner knows where the party is.
            lair.Rumbled = true;
            int n = 0;
            foreach (var other in _delves) if (other.Lair == lair.Id && !other.Home) n++;
            _sim.Events.Rumbling(target.Owner, target, lair, n);
        }
        bool there = target != null ? target.ColumnDistance(x, z) <= SurfaceReach : Math.Max(Math.Abs(x - d.GoalX), Math.Abs(z - d.GoalZ)) <= SurfaceReach;
        // Under an army only once it has gone a way under the ground (not the moment it digs in by one it just fought).
        bool away = _sim.Tick - d.Since > def.DigTicks + 3 * Simulation.TicksPerSecond;
        if (there || away && ArmyOver(def, i))
        {
            Surface(lair, def, i, x, z, burst: true);
            return true;
        }
        return false;
    }

    // An enemy's listening post (finished) that hears column (x, z), the lowest id first, or null.
    private Building? HeardBy(int x, int z)
    {
        Building? best = null;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Hearing <= 0 || !b.Active || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            if (b.ColumnDistance(x, z) > b.Def.Hearing) continue;
            if (best == null || b.Id < best.Id) best = b;
        }
        return best;
    }

    /// <summary>True if <see cref="BurrowDef.Army"/> or more enemy soldiers stand within its radius over burrower i.</summary>
    private bool ArmyOver(BurrowDef def, int i)
    {
        var u = U;
        int top = u.Y[i] + 2, n = 0;
        Fix64 r2 = Fix64.FromInt(def.Radius * def.Radius);
        for (int j = 0; j < u.Count; j++)
        {
            if (!Soldier(j)) continue;
            if (Math.Abs(u.Y[j] - top) > BurstHeight + 1) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            if (dx * dx + dz * dz > r2) continue;
            if (++n >= def.Army) return true;
        }
        return false;
    }

    // Unit j is a player's soldier on the land (not a worker, hauler, trader, boat or flyer, not aboard).
    private bool Soldier(int j)
    {
        var u = U;
        if (u.Owner[j] < 0 || u.Owner[j] >= Simulation.WildPlayer || u.Hp[j] <= 0 || u.Aboard[j] != 0 || u.Subdued[j]) return false;
        var def = Def(j);
        return def.CanAttack && !def.IsBoat && !def.Flies && def.Role is not (UnitRole.Worker or UnitRole.Hauler or UnitRole.Trader);
    }

    /// <summary>
    /// Burrower i comes up out of the ground on the open ground nearest column (x, z): bursting up (a crater, everyone round
    /// it struck and thrown down) or quietly.
    /// </summary>
    private void Surface(Lair lair, BurrowDef def, int i, int x, int z, bool burst)
    {
        var u = U;
        var (sx, sy, sz) = OpenGround(x, z);
        u.Delving[i] = false;
        u.X[i] = Fix64.FromInt(sx) + Fix64.Half;
        u.Z[i] = Fix64.FromInt(sz) + Fix64.Half;
        u.Y[i] = sy;
        Still(i);
        if (!burst) return;
        Bursts++;
        _sim.Combat.Crater(u.X[i], sy, u.Z[i], 1);
        int ny = Walk.NearestStandLevel(World, sx, sz, sy, 3);
        if (ny >= 0) u.Y[i] = ny;
        _ups.Add((sx, u.Y[i], sz, _sim.Tick, true));
        _burstHit.Clear();
        _burstStruck.Clear();
        Fix64 r2 = Fix64.FromInt(def.Radius * def.Radius);
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Owner[j] < 0 || u.Owner[j] >= Simulation.WildPlayer || u.Hp[j] <= 0 || u.Aboard[j] != 0 || u.Delving[j]) continue;
            var jd = Def(j);
            if (jd.IsBoat || jd.Flies || Math.Abs(u.Y[j] - sy) > BurstHeight) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            if (dx * dx + dz * dz > r2) continue;
            // Holding its ground (a shield wall, the hold stance, a soldier standing still), it takes half and keeps its feet.
            bool braced = u.ShieldWall[j] || _sim.Combat.Holding(j) || StandsBraced(j, jd);
            _sim.Combat.Crush(j, braced ? def.Burst / 2 : def.Burst);
            _burstStruck.Add(j);
            if (braced || jd.Machine || jd.Hero) continue;
            u.Stunned[j] = Math.Max(u.Stunned[j], def.KnockTicks);
            u.Cooldown[j] = Math.Max(u.Cooldown[j], def.KnockTicks);
            _burstHit.Add(j);
        }
        // Each player it came up among, or by whose storage, hears of it, with how many of theirs it threw down.
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            int n = 0;
            bool struck = false;
            foreach (int j in _burstHit) if (u.Owner[j] == p) n++;
            foreach (int j in _burstStruck) struck |= u.Owner[j] == p;
            bool raided = lair.RaidPlayer == p && lair.RaidTarget != 0 && _sim.Buildings.Get(lair.RaidTarget) is { } t && t.ColumnDistance(sx, sz) <= SurfaceRoom;
            if (!struck && !raided) continue;
            _sim.Events.BurstUp(p, sx, u.Y[i], sz, lair, n);
        }
    }

    // Unit j, a soldier (no worker, hauler or trader) standing still with no order, braced for what comes up under it.
    private bool StandsBraced(int j, UnitDef def) =>
        U.Order[j] == UnitOrder.Idle && def.CanAttack && def.Role is not (UnitRole.Worker or UnitRole.Hauler or UnitRole.Trader);

    /// <summary>
    /// The open ground nearest column (x, z) within <see cref="SurfaceRoom"/> where a monster can stand: dry, no building on
    /// it (ties to the nearest, then by row, then column); (x, z) itself, on its ground, if there is none.
    /// </summary>
    private (int X, int Y, int Z) OpenGround(int x, int z)
    {
        for (int r = 0; r <= SurfaceRoom; r++)
        {
            int best = -1, bx = 0, bz = 0, by = 0;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                int cx = x + dx, cz = z + dz;
                if (!World.InBounds(cx, 0, cz) || _sim.Buildings.AtColumn(cx, cz) != null) continue;
                int y = Walk.GroundLevel(World, cx, cz);
                if (y < 0) continue;
                var under = World.Get(cx, y - 1, cz);
                if (World.Get(cx, y, cz) != BlockType.Air || under is BlockType.Lava or BlockType.Water) continue;
                int d = dx * dx + dz * dz;
                if (best >= 0 && d >= best) continue;
                (best, bx, bz, by) = (d, cx, cz, y);
            }
            if (best >= 0) return (bx, by, bz);
        }
        int gy = Walk.GroundLevel(World, x, z);
        return (x, Math.Max(1, gy), z);
    }

    /// <summary>
    /// Called by <see cref="DriveRaid"/> for raider id of a burrowing lair, with nothing else to do: goes under the ground for
    /// column (x, z) (home, or at the raided storage when it is further than <see cref="DelveAgain"/> off). False if it should
    /// walk instead: a listening post drove it up on this raid, or the storage is near enough to walk to.
    /// </summary>
    private bool DelveFor(Lair lair, int id, int x, int z, bool home, Building? target)
    {
        if (lair.WalkerIds.BinarySearch(id) >= 0) return false;
        int i = U.IndexOf(id);
        if (!home && target != null && target.ColumnDistance(U.X[i].FloorToInt(), U.Z[i].FloorToInt()) <= DelveAgain) return false;
        if (U.Stunned[i] > 2) return true; // dazed: it waits
        StartDelve(lair, id, x, z, home);
        return true;
    }

    private void HashBurrows(Action<long> mix)
    {
        mix(_delves.Count);
        foreach (var d in _delves)
        {
            mix(d.Id); mix(d.Lair); mix(d.Under ? 1 : 0); mix(d.Timer); mix(d.GoalX); mix(d.GoalZ); mix(d.Home ? 1 : 0);
        }
        mix(Bursts); mix(DrivenUp);
    }
}
