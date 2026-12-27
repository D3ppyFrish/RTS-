using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What a warship on sea watch does (see <see cref="BoatSystem"/>, BoatSystem.Watch.cs).</summary>
public enum SeaDuty : byte
{
    /// <summary>No sea watch: it does what it is told and nothing more.</summary>
    None,
    /// <summary>It keeps the water round where it was put on watch, and goes after enemy boats that come near.</summary>
    Station,
    /// <summary>It sails back and forth between two points, fighting the enemy boats it meets.</summary>
    Patrol,
    /// <summary>It sails with one of its owner's boats and fights whatever comes at it.</summary>
    Escort,
    /// <summary>
    /// It holds the water off a spot (an enemy harbour), sinks every enemy boat that comes within
    /// <see cref="BoatSystem.BlockadeRange"/> of it and, with no boat to fight, shells the enemy docks there (BoatSystem.Fleet.cs).
    /// </summary>
    Blockade,
    /// <summary>
    /// It sails to a spot and falls on the enemy's boats that do not fight and on the buildings it can shoot from the water
    /// there, shunning warships; met by a stronger fleet it runs for where it set out from (BoatSystem.Fleet.cs).
    /// </summary>
    Raid,
    /// <summary>
    /// It keeps to the water nearest one of its owner's armies and shoots the enemies fighting it near the shore
    /// (BoatSystem.Fleet.cs). With the army gone it keeps station where it is.
    /// </summary>
    Support,
}

/// <summary>
/// Sea watch (fleet automation): a warship (a boat that fights: the schooner, the bombard ship, a taken pirate sloop) can be
/// left to act on its own, on a <see cref="SeaWatchCommand"/> (the Sea watch button), a patrol order on the water
/// (<see cref="PatrolCommand"/>) or a guard order on one of its owner's boats (<see cref="GuardCommand"/>):
/// <list type="bullet">
/// <item><b>Station</b>: it keeps the water where it was put on watch, and goes back there when it has nothing to fight.</item>
/// <item><b>Patrol</b>: it sails back and forth between where it was and the water clicked.</item>
/// <item><b>Escort</b>: it keeps within <see cref="EscortKeep"/> columns of its charge, wherever the charge sails, and goes
/// for whoever attacks it first. With its charge gone it keeps station where it is.</item>
/// <item><b>Threats</b>: every <see cref="WatchInterval"/> ticks it looks for enemy boats it sees within
/// <see cref="WatchRange"/> columns of its post (its station, the patrol line, its charge) and for whoever hits it or its
/// charge, and goes for the one that matters most: those hitting it or its charge first, then the nearest, a badly hurt
/// one sooner. It does not go looking for a fight with a fleet more than <see cref="Outgunned"/> times its own and its
/// friends' strength nearby, but always answers whoever hits it or its charge. A chase that takes it more than
/// <see cref="WatchLeash"/> columns from its post is given up, and it goes back.</item>
/// <item><b>Pulling back</b>: down to <see cref="WatchRetreatPercent"/> percent of its hit points it breaks off, sails for
/// its owner's nearest dock that mends it (see <see cref="Economy.EconomySystem.YardFor"/>) it can reach by water, and does not
/// fight on the way or while it lies there; once whole it goes back to its watch. With no such dock in reach it fights on.</item>
/// </list>
/// Any other order to it ends the watch. Boats that do not fight ignore the watch orders.
/// </summary>
public sealed partial class BoatSystem
{
    /// <summary>Ticks between a watching warship's looks round.</summary>
    public const int WatchInterval = 10;
    /// <summary>Columns from its post (station, patrol line or charge) a watching warship goes after enemy boats.</summary>
    public const int WatchRange = 14;
    /// <summary>Columns from its post past which a watching warship gives up a chase and goes back.</summary>
    public const int WatchLeash = 22;
    /// <summary>Columns from its charge an escort keeps within.</summary>
    public const int EscortKeep = 3;
    /// <summary>A watching warship at this share (percent) of its hit points or less pulls back to a dock to be mended.</summary>
    public const int WatchRetreatPercent = 35;
    /// <summary>It does not seek out a fleet with more than this many times the hit points of its own side nearby.</summary>
    public const int Outgunned = 2;
    /// <summary>Columns round a threat (or the warship) whose warships count toward the odds.</summary>
    public const int OddsRange = 10;
    /// <summary>Ticks a warship that gave up a chase waits before it looks for a fight on its own again.</summary>
    public const int LeashWait = 40;

    private sealed class Watch
    {
        public SeaDuty Duty;
        public int Owner;
        // Station: A. Patrol: from A to B and back (Out: on its way to B).
        public int AX, AZ, BX, BZ;
        public bool Out;
        public int Charge;
        // Pulling back to the dock to be mended.
        public bool Mending;
        public int Dock;
        // Support: the army (its id). Raid: running from a stronger fleet until this tick.
        public int Army;
        public long FleeUntil;
        // The enemy boat (unit id) it last went to board: it does not try that one again.
        public int Boarded;
    }

    // Watching warships by unit id: sorted, so they are seen to in the same order everywhere.
    private readonly SortedDictionary<int, Watch> _watches = new();
    private List<int>? _gone;

    /// <summary>Times a watching warship has pulled back to a dock to be mended.</summary>
    public int PullBacks { get; private set; }

    /// <summary>True if the kind of boat fights, so it can be put on sea watch.</summary>
    public static bool Warship(UnitDef def) => def.IsBoat && def.CanAttack;

    /// <summary>Unit i's sea watch duty (<see cref="SeaDuty.None"/> if it keeps none).</summary>
    public SeaDuty DutyOf(int i) => (uint)i < (uint)U.Count && _watches.TryGetValue(U.Id[i], out var w) ? w.Duty : SeaDuty.None;

    /// <summary>True if watching warship i is pulling back to a dock (or lying there) to be mended.</summary>
    public bool PullingBack(int i) => (uint)i < (uint)U.Count && _watches.TryGetValue(U.Id[i], out var w) && w.Mending;

    /// <summary>The boat (unit id) warship i escorts, or 0.</summary>
    public int EscortOf(int i) => (uint)i < (uint)U.Count && _watches.TryGetValue(U.Id[i], out var w) && w.Duty == SeaDuty.Escort ? w.Charge : 0;

    /// <summary>Where watching warship i's patrol runs between (or its station, twice), or false if it keeps none.</summary>
    public bool WatchPost(int i, out int ax, out int az, out int bx, out int bz)
    {
        ax = az = bx = bz = -1;
        if ((uint)i >= (uint)U.Count || !_watches.TryGetValue(U.Id[i], out var w) || w.Duty is SeaDuty.None or SeaDuty.Escort or SeaDuty.Support) return false;
        (ax, az) = (w.AX, w.AZ);
        (bx, bz) = w.Duty is SeaDuty.Patrol or SeaDuty.Raid ? (w.BX, w.BZ) : (w.AX, w.AZ);
        return true;
    }

    /// <summary>How many warships are on sea watch.</summary>
    public int Watching => _watches.Count;

    // --- Orders ------------------------------------------------------------------------------------

    internal void Apply(SeaWatchCommand c)
    {
        var u = U;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!Warship(Def(i))) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            switch (c.Duty)
            {
                case SeaDuty.None:
                    _watches.Remove(u.Id[i]);
                    break;
                case SeaDuty.Station:
                    Start(i, new Watch { Duty = SeaDuty.Station, AX = x, AZ = z });
                    break;
                case SeaDuty.Patrol:
                    StartPatrol(i, c.X, c.Z);
                    break;
                case SeaDuty.Escort:
                    int ward = u.IndexOf(c.Unit);
                    if (ward < 0 || ward == i || u.Owner[ward] != c.PlayerId || !Def(ward).IsBoat) continue;
                    Start(i, new Watch { Duty = SeaDuty.Escort, Charge = c.Unit, AX = x, AZ = z });
                    break;
                case SeaDuty.Blockade:
                case SeaDuty.Raid:
                    StartAt(i, c.Duty, c.X, c.Z);
                    break;
                case SeaDuty.Support:
                    if (_sim.Armies.Get(c.Unit) is not { } army || army.Owner != c.PlayerId) continue;
                    Start(i, new Watch { Duty = SeaDuty.Support, Army = army.Id, AX = x, AZ = z });
                    break;
            }
        }
    }

    /// <summary>
    /// A patrol order: the warships among the units go on a sea patrol from where they are to the water nearest column
    /// (x, z) (see <see cref="StartPatrol"/>). Returns the order for the rest of the units.
    /// </summary>
    internal PatrolCommand Patrol(PatrolCommand c)
    {
        var rest = TakeWarships(c, i => StartPatrol(i, c.X, c.Z));
        return rest == null ? c : c with { Units = rest };
    }

    /// <summary>
    /// A guard order on one of the player's boats: the warships among the units escort it. Returns the order for the
    /// rest of the units (all of them when the charge is not a boat of theirs).
    /// </summary>
    internal GuardCommand Escort(GuardCommand c)
    {
        var u = U;
        int ward = c.Unit != 0 ? u.IndexOf(c.Unit) : -1;
        if (ward < 0 || u.Owner[ward] != c.PlayerId || !Def(ward).IsBoat) return c;
        var rest = TakeWarships(c, i =>
        {
            if (i != ward) Start(i, new Watch { Duty = SeaDuty.Escort, Charge = c.Unit, AX = u.X[i].FloorToInt(), AZ = u.Z[i].FloorToInt() });
        });
        return rest == null ? c : c with { Units = rest };
    }

    // Runs start on each of the player's warships among the units; the ids of the rest, or null if there were none to take.
    private int[]? TakeWarships(UnitsCommand c, Action<int> start)
    {
        var u = U;
        List<int>? rest = null;
        bool any = false;
        var own = _sim.OwnedUnits(c);
        foreach (int i in own)
        {
            if (Warship(Def(i))) { start(i); any = true; }
            else (rest ??= new()).Add(u.Id[i]);
        }
        if (!any) return null;
        return rest?.ToArray() ?? Array.Empty<int>();
    }

    /// <summary>
    /// Warship i patrols from where it is to the water it floats on nearest column (x, z) (within
    /// <see cref="UnloadReach"/> columns of it) and back; with no such water, or none it can sail to, it keeps station.
    /// </summary>
    private void StartPatrol(int i, int x, int z)
    {
        var u = U;
        var def = Def(i);
        int ax = u.X[i].FloorToInt(), az = u.Z[i].FloorToInt();
        var w = new Watch { Duty = SeaDuty.Station, AX = ax, AZ = az };
        if (NearestWater(def, x, z, out int bx, out int bz) && Math.Max(Math.Abs(bx - ax), Math.Abs(bz - az)) > 2
            && WaysTo(bx, bz, def.Deep) is { } dist && Navigable(ax, az) && dist[az * SizeX + ax] >= 0)
        {
            w.Duty = SeaDuty.Patrol;
            (w.BX, w.BZ, w.Out) = (bx, bz, true);
        }
        Start(i, w);
    }

    // The column a boat of the kind floats on nearest (x, z), within UnloadReach columns (ties in a fixed order).
    private bool NearestWater(UnitDef def, int x, int z, out int wx, out int wz) => NearestWater(def, x, z, UnloadReach, out wx, out wz);

    // The column a boat of the kind floats on nearest (x, z), within r columns (ties in a fixed order).
    private bool NearestWater(UnitDef def, int x, int z, int r, out int wx, out int wz)
    {
        wx = wz = -1;
        int best = int.MaxValue;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int d = dx * dx + dz * dz;
            if (d >= best || !Floats(def, x + dx, z + dz)) continue;
            (best, wx, wz) = (d, x + dx, z + dz);
        }
        return wx >= 0;
    }

    private void Start(int i, Watch w)
    {
        var u = U;
        u.ClearJob(i);
        u.ClearCombat(i);
        u.ClearFormation(i);
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        w.Owner = u.Owner[i];
        _watches[u.Id[i]] = w;
        StepWatch(i, w);
    }

    /// <summary>Any other order to the player's warships ends their sea watch.</summary>
    internal void CallOffWatch(UnitsCommand c)
    {
        if (_watches.Count == 0) return;
        foreach (int id in c.Units)
            if (_watches.TryGetValue(id, out var w) && w.Owner == c.PlayerId) _watches.Remove(id);
    }

    // --- Each tick -----------------------------------------------------------------------------------

    private void StepWatches()
    {
        if (_watches.Count == 0) return;
        var u = U;
        _gone?.Clear();
        foreach (var (id, w) in _watches)
        {
            int i = u.IndexOf(id);
            // Sunk, taken by boarders, or no longer a warship: the watch is over.
            if (i < 0 || u.Owner[i] != w.Owner || !Warship(Def(i))) { (_gone ??= new()).Add(id); continue; }
            if (w.Mending || w.FleeUntil > _sim.Tick) Calm(i);
            if ((_sim.Tick + id) % WatchInterval == 0) StepWatch(i, w);
        }
        if (_gone != null) foreach (int id in _gone) _watches.Remove(id);
    }

    // A warship pulling back does not fight: no target, and it does not look for one.
    private void Calm(int i)
    {
        var u = U;
        u.Target[i] = u.TargetBuilding[i] = 0;
        u.CombatWait[i] = Math.Max(u.CombatWait[i], 2);
        if (u.Order[i] == UnitOrder.Chase) u.Order[i] = UnitOrder.Idle;
    }

    private void StepWatch(int i, Watch w)
    {
        var u = U;
        var def = Def(i);
        if (Held(i)) return; // held fast by an enemy's grapples: nothing to do but fight off the boarders
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        int max = _sim.MaxHpOf(i);

        // Pulling back to be mended.
        if (!w.Mending && u.Hp[i] * 100 <= max * WatchRetreatPercent && NearestMendingDock(i, out var dock, out _, out _))
        {
            w.Mending = true;
            w.Dock = dock!.Id;
            PullBacks++;
            u.ClearCombat(i);
            Calm(i);
        }
        if (w.Mending)
        {
            if (u.Hp[i] >= max)
            {
                w.Mending = false;
                u.CombatWait[i] = 0;
            }
            else
            {
                var at = _sim.Buildings.Get(w.Dock);
                int lx = -1, lz = -1;
                if (at == null || at.Owner != u.Owner[i] || !at.Active || at.Def.Mends <= 0 || !Launch(at, def, out lx, out lz, out _))
                {
                    if (!NearestMendingDock(i, out at, out lx, out lz)) { w.Mending = false; u.CombatWait[i] = 0; return; }
                    w.Dock = at!.Id;
                }
                if (Math.Max(Math.Abs(x - lx), Math.Abs(z - lz)) > 1 && (u.Order[i] == UnitOrder.Idle || u.OrderX[i] != lx || u.OrderZ[i] != lz))
                    Steer(i, lx, lz);
                return;
            }
        }

        // Its post: where it keeps watch from.
        int px = w.AX, pz = w.AZ, slack = 0;
        int ward = -1;
        Army? army = null;
        if (w.Duty == SeaDuty.Escort)
        {
            ward = u.IndexOf(w.Charge);
            if (ward < 0 || u.Owner[ward] != u.Owner[i])
            {
                // Its charge is sunk or taken: it keeps station where it is.
                (w.Duty, w.Charge, w.AX, w.AZ) = (SeaDuty.Station, 0, x, z);
                (px, pz) = (x, z);
                ward = -1;
            }
            else (px, pz) = (u.X[ward].FloorToInt(), u.Z[ward].FloorToInt());
        }
        else if (w.Duty == SeaDuty.Patrol)
        {
            // The middle of the patrol line, with room for half its length.
            (px, pz) = ((w.AX + w.BX) / 2, (w.AZ + w.BZ) / 2);
            slack = (Math.Max(Math.Abs(w.BX - w.AX), Math.Abs(w.BZ - w.AZ)) + 1) / 2;
        }
        else if (w.Duty == SeaDuty.Raid) (px, pz) = (w.BX, w.BZ);
        else if (w.Duty == SeaDuty.Support)
        {
            army = _sim.Armies.Get(w.Army);
            if (army == null || army.Owner != u.Owner[i] || army.Count == 0)
            {
                // Its army is gone: it keeps station where it is.
                (w.Duty, w.Army, w.AX, w.AZ) = (SeaDuty.Station, 0, x, z);
                (px, pz) = (x, z);
                army = null;
            }
            else (px, pz) = (army.PosX, army.PosZ);
        }

        // A raider met by a stronger fleet runs for where it set out from, and fights nothing on the way.
        if (w.Duty == SeaDuty.Raid && Outmatched(i, w))
        {
            Calm(i);
            if (Math.Max(Math.Abs(x - w.AX), Math.Abs(z - w.AZ)) > 2 && (u.Order[i] == UnitOrder.Idle || u.OrderX[i] != w.AX || u.OrderZ[i] != w.AZ))
                Steer(i, w.AX, w.AZ);
            return;
        }

        // A ship with a least range crowded by an enemy boat inside it backs off first (BoatSystem.Fleet.cs).
        if (def.MinRange > Fix64.Zero && !(u.Kite[i] > 0 && u.Order[i] == UnitOrder.Move) && Crowding(i, def) is var near && near >= 0 && StandOff(i, def, near))
            return;

        // Boarding: the grapples go on until the enemy boat is taken or sunk, unless it has been led too far off.
        if (u.Job[i] == UnitJob.Grapple)
        {
            int g = u.IndexOf(u.JobTarget[i]);
            if (g < 0 || Math.Max(Math.Abs(u.X[g].FloorToInt() - px), Math.Abs(u.Z[g].FloorToInt() - pz)) <= WatchLeash + slack) return;
            u.ClearJob(i);
            u.CombatWait[i] = LeashWait;
            if (u.Order[i] is UnitOrder.Chase or UnitOrder.Move) u.Order[i] = UnitOrder.Idle;
        }

        int range = (w.Duty == SeaDuty.Blockade ? BlockadeRange : w.Duty == SeaDuty.Raid ? RaidRange : WatchRange) + slack;

        // Fighting: let the fight go on unless it has taken it too far from its post, and fight it well (BoatSystem.Fleet.cs).
        if (u.Target[i] != 0 || u.TargetBuilding[i] != 0)
        {
            int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
            var b = u.TargetBuilding[i] != 0 ? _sim.Buildings.Get(u.TargetBuilding[i]) : null;
            int tx = t >= 0 ? u.X[t].FloorToInt() : b != null ? (b.X + b.MaxX) / 2 : x;
            int tz = t >= 0 ? u.Z[t].FloorToInt() : b != null ? (b.Z + b.MaxZ) / 2 : z;
            int far = Math.Max(Math.Max(Math.Abs(tx - px), Math.Abs(tz - pz)), Math.Max(Math.Abs(x - px), Math.Abs(z - pz)));
            if (far <= WatchLeash + slack)
            {
                if (t >= 0) Fight(i, def, w, t, ward, army, px, pz, range);
                else if (b != null) FaceBuilding(i, def, b);
                return;
            }
            u.ClearCombat(i);
            u.CombatWait[i] = LeashWait;
            if (u.Order[i] == UnitOrder.Chase) u.Order[i] = UnitOrder.Idle;
        }

        // A threat to go for.
        int threat = Threat(i, def, w.Duty, ward, army, px, pz, range);
        if (threat >= 0)
        {
            int ttx = u.X[threat].FloorToInt(), ttz = u.Z[threat].FloorToInt();
            if (Math.Max(Math.Abs(ttx - x), Math.Abs(ttz - z)) > WatchRange && u.HitBy[i] != u.Id[threat])
            {
                // Far off yet (a raid's or a blockade's spot): it sails that way first, and takes it on once near.
                if (u.Order[i] == UnitOrder.Idle || Math.Max(Math.Abs(u.OrderX[i] - ttx), Math.Abs(u.OrderZ[i] - ttz)) > 4) Steer(i, ttx, ttz);
                return;
            }
            u.Target[i] = u.Id[threat];
            u.ChaseRetry[i] = 0;
            u.CombatWait[i] = 0;
            if (u.Order[i] == UnitOrder.Move) u.Order[i] = UnitOrder.Idle; // the fight takes it from here
            return;
        }
        if (u.Order[i] == UnitOrder.Chase) return;

        // Nothing afloat to fight: a blockade shells the docks by its post, a raid what it can hit from the water there.
        if (w.Duty is SeaDuty.Blockade or SeaDuty.Raid && u.CombatWait[i] == 0 && ShoreTarget(i, def, px, pz, range, w.Duty == SeaDuty.Blockade) is { } shore)
        {
            u.TargetBuilding[i] = shore.Id;
            u.ChaseRetry[i] = 0;
            if (u.Order[i] == UnitOrder.Move) u.Order[i] = UnitOrder.Idle;
            return;
        }

        // On with its duty.
        switch (w.Duty)
        {
            case SeaDuty.Station:
            case SeaDuty.Blockade:
                if (Math.Max(Math.Abs(x - w.AX), Math.Abs(z - w.AZ)) > 2 && u.Order[i] == UnitOrder.Idle) Steer(i, w.AX, w.AZ);
                break;
            case SeaDuty.Raid:
                if (Math.Max(Math.Abs(x - w.BX), Math.Abs(z - w.BZ)) > 2 && (u.Order[i] == UnitOrder.Idle || u.OrderX[i] != w.BX || u.OrderZ[i] != w.BZ))
                    Steer(i, w.BX, w.BZ);
                break;
            case SeaDuty.Patrol:
            {
                var (ex, ez) = w.Out ? (w.BX, w.BZ) : (w.AX, w.AZ);
                if (Math.Max(Math.Abs(x - ex), Math.Abs(z - ez)) <= 1)
                {
                    w.Out = !w.Out;
                    (ex, ez) = w.Out ? (w.BX, w.BZ) : (w.AX, w.AZ);
                }
                if (u.Order[i] == UnitOrder.Idle || u.OrderX[i] != ex || u.OrderZ[i] != ez) Steer(i, ex, ez);
                break;
            }
            case SeaDuty.Escort:
            {
                int off = Math.Max(Math.Abs(x - px), Math.Abs(z - pz));
                if (off > EscortKeep)
                {
                    // Astern of its charge, where it floats there; else on the charge's own water.
                    var (gx, gz) = Astern(ward, def);
                    if (u.Order[i] == UnitOrder.Idle || Math.Max(Math.Abs(u.OrderX[i] - gx), Math.Abs(u.OrderZ[i] - gz)) > 1) Steer(i, gx, gz);
                }
                else if (u.Order[i] == UnitOrder.Move && off <= 1) u.Order[i] = UnitOrder.Idle;
                break;
            }
            case SeaDuty.Support:
                SupportStation(i, def, w, px, pz);
                break;
        }
    }

    // The water two columns astern of boat b that a boat of the kind floats on, else b's own column.
    private (int X, int Z) Astern(int b, UnitDef def)
    {
        var u = U;
        int bx = u.X[b].FloorToInt(), bz = u.Z[b].FloorToInt();
        int sx = (u.X[b] - u.FaceX[b] * 2).FloorToInt(), sz = (u.Z[b] - u.FaceZ[b] * 2).FloorToInt();
        return Floats(def, sx, sz) ? (sx, sz) : (bx, bz);
    }

    /// <summary>
    /// The enemy watching warship i should go for, or -1: whoever hits it or its charge (<paramref name="ward"/>) and is
    /// within the leash of its post, else an enemy boat its owner sees within <paramref name="range"/> columns of its post
    /// (px, pz), on water it floats on; those hitting it or its charge count as four times nearer, a badly hurt one as twice,
    /// and one its fleet mates already shoot at nearer again (focus fire, see <see cref="FocusShare"/>).
    /// A boat in a fleet that outguns its side (see <see cref="Outgunned"/>) is let be unless it is hitting them.
    /// A raider seeks out only boats that do not fight (four times nearer); one supporting an army (<paramref name="army"/>)
    /// also goes for the enemies on land round it that it can shoot from the water, those hitting the army four times nearer.
    /// </summary>
    private int Threat(int i, UnitDef def, SeaDuty duty, int ward, Army? army, int px, int pz, int range)
    {
        var u = U;
        int owner = u.Owner[i];
        int by = u.HitBy[i] != 0 ? u.IndexOf(u.HitBy[i]) : -1;
        int wardBy = ward >= 0 && u.HitBy[ward] != 0 ? u.IndexOf(u.HitBy[ward]) : -1;
        int best = -1;
        long bestD = long.MaxValue;
        long mine = -1;
        int reach = ReachOf(def);
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || u.Subdued[j] || u.Aboard[j] != 0 || !_sim.Truces.Hostile(owner, u.Owner[j])) continue;
            // A kraken under the water is out of reach; one up at the surface holding a boat of its side's is the first to go after.
            if (u.Delving[j]) continue;
            bool hitting = j == by || j == wardBy || _sim.Monsters.KrakenOf(j) is { Gripped: not 0 } kraken && u.IndexOf(kraken.Gripped) is var held && held >= 0 && !_sim.Truces.Hostile(owner, u.Owner[held])
                // Repelling boarders: an enemy grappling a boat of its side's (or closing to) counts as hitting it.
                || Grappling(j, owner);
            var dj = Def(j);
            int jx = u.X[j].FloorToInt(), jz = u.Z[j].FloorToInt();
            int fromPost = Math.Max(Math.Abs(jx - px), Math.Abs(jz - pz));
            bool ashore = !dj.IsBoat;
            if (hitting) { if (fromPost > WatchLeash) continue; }
            else if (ashore)
            {
                // Supporting an army: the enemies round it it can shoot from the water.
                if (army == null || fromPost > SupportRange || !_sim.Vision.SeesUnit(owner, j) || dj.Role == UnitRole.Monster && u.Target[j] == 0) continue;
                if (!NearestWater(def, jx, jz, reach, out _, out _)) continue;
            }
            else
            {
                if (fromPost > range || !Floats(def, jx, jz) || !_sim.Vision.SeesUnit(owner, j)) continue;
                // A raider leaves warships be.
                if (duty == SeaDuty.Raid && Warship(dj)) continue;
            }
            if (def.MinRange > Fix64.Zero && _sim.Combat.TooClose(i, def, j) && !hitting) continue;
            long dx = (u.X[j] - u.X[i]).Raw >> 16, dz = (u.Z[j] - u.Z[i]).Raw >> 16;
            long d = dx * dx + dz * dz + 1;
            if (hitting) d /= 4;
            else if (u.Hp[j] * 3 <= _sim.MaxHpOf(j)) d /= 2;
            if (duty == SeaDuty.Raid && !dj.CanAttack) d /= 4;
            if (ashore && army != null && u.Target[j] != 0 && army.Find(u.Target[j]) >= 0) d /= 4;
            int focus = Focused(i, j);
            if (focus > 0) d = d * FocusShare / (FocusShare + 100L * focus);
            if (d > bestD || (d == bestD && u.Id[j] >= u.Id[best])) continue;
            if (!hitting && !ashore)
            {
                if (mine < 0) mine = FleetHp(owner, u.X[i], u.Z[i], ally: true);
                if (FleetHp(owner, u.X[j], u.Z[j], ally: false) > mine * Outgunned) continue;
            }
            best = j;
            bestD = d;
        }
        return best;
    }

    /// <summary>
    /// True if boat j is out to board a boat of <paramref name="player"/>'s side (one not hostile to them): grappling it, or
    /// closing on it to (see BoatSystem.Grapple.cs). A warship on watch goes for it as for one hitting its charge.
    /// </summary>
    public bool Grappling(int j, int player)
    {
        var u = U;
        if ((uint)j >= (uint)u.Count || u.Job[j] != UnitJob.Grapple || u.IndexOf(u.JobTarget[j]) is not (>= 0 and var t)) return false;
        return !_sim.Truces.Hostile(player, u.Owner[t]) && _sim.Truces.Hostile(player, u.Owner[j]);
    }

    // The hit points of the warships within OddsRange columns of (x, z): the player's own (ally) or their enemies'.
    private long FleetHp(int player, Fix64 x, Fix64 z, bool ally)
    {
        var u = U;
        long hp = 0;
        Fix64 r = Fix64.FromInt(OddsRange);
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || !Warship(Def(j))) continue;
            if (ally ? u.Owner[j] != player : !_sim.Truces.Hostile(player, u.Owner[j])) continue;
            if (Fix64.Abs(u.X[j] - x) > r || Fix64.Abs(u.Z[j] - z) > r) continue;
            hp += u.Hp[j];
        }
        return hp;
    }

    // The player's finished dock nearest boat i by water that mends its kind (see EconomySystem.YardFor), and its launch water.
    private bool NearestMendingDock(int i, out Economy.Building? dock, out int lx, out int lz)
    {
        var u = U;
        var def = Def(i);
        dock = null;
        lx = lz = -1;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), best = int.MaxValue;
        if (!Navigable(x, z)) return false;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != u.Owner[i] || !b.Active || b.Def != def.TrainedAt || b.Def.Mends <= 0) continue;
            if (!Launch(b, def, out int bx, out int bz, out _)) continue;
            var dist = WaysTo(bx, bz, def.Deep);
            int d = dist == null ? -1 : dist[z * SizeX + x];
            if (d < 0 || d >= best) continue;
            (best, dock, lx, lz) = (d, b, bx, bz);
        }
        return dock != null;
    }

    /// <summary>A hash of the sea watches, for the determinism check.</summary>
    public ulong ComputeHash()
    {
        ulong h = 1469598103934665603UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        foreach (var (id, w) in _watches)
        {
            Mix(id); Mix((int)w.Duty); Mix(w.Owner); Mix(w.AX); Mix(w.AZ); Mix(w.BX); Mix(w.BZ);
            Mix(w.Out ? 1 : 0); Mix(w.Charge); Mix(w.Mending ? 1 : 0); Mix(w.Dock); Mix(w.Army); Mix(w.FleeUntil); Mix(w.Boarded);
        }
        Mix(PullBacks); Mix(Boardings); Mix(StandOffs); Mix(Flights);
        return h;
    }
}
