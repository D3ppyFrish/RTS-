using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Fleet goals and fleet tactics (sea watch, see BoatSystem.Watch.cs): the goals a fleet can be given beyond station, patrol
/// and escort, and how a warship on watch fights once it is at grips.
/// <list type="bullet">
/// <item><b>Blockade</b> (<see cref="SeaDuty.Blockade"/>): it holds the water nearest the spot clicked (within
/// <see cref="FleetReach"/> columns), goes after every enemy boat within <see cref="BlockadeRange"/> of it, and with no boat to
/// fight shells the enemy docks it sees there.</item>
/// <item><b>Raid</b> (<see cref="SeaDuty.Raid"/>): it sails to the water nearest the spot and falls on the enemy boats there that
/// do not fight (fishing boats, transports) first, then on the buildings it can shoot from the water (not walls, gates or
/// towers). It never seeks out a warship, and once the enemy warships round it outweigh its side it runs for where it set out
/// from for <see cref="RaidFleeTicks"/>, fighting nothing, then goes back.</item>
/// <item><b>Support</b> (<see cref="SeaDuty.Support"/>): it keeps to the water nearest one of its owner's armies (within
/// <see cref="SupportReach"/> columns of where the army's main body stands) and shoots the enemies it sees within
/// <see cref="SupportRange"/> of the army that it can reach from the water, those attacking the army first.</item>
/// <item><b>Focus fire</b>: an enemy its fleet mates (its owner's warships within <see cref="OddsRange"/>) already shoot at
/// counts as nearer (see <see cref="FocusShare"/>), and one shooting at something else that nobody else is on switches to it,
/// unless what it shoots at is hitting it.</item>
/// <item><b>Keeping at range</b>: a warship that outranges its foe by 3 or more stands off once the foe comes within 2 of its
/// own reach (or a grappler closes to board it), sailing back to its own range less one; a ship with a least range (the
/// bombard ship) backs off the same way from anything inside it. Against a ship with a least range it cannot shoot inside,
/// one that can closes in under its guns.</item>
/// <item><b>Broadsides</b>: in reach and lying still, it turns to put its target abeam; a warship's shot at a unit abeam (60 to
/// 120 degrees off its bow) deals <see cref="BroadsidePercent"/> percent (see <see cref="Abeam"/>, CombatSystem.Damage).</item>
/// <item><b>Boarding</b>: a warship with melee fighters aboard grapples the enemy boat it fights instead of shooting it when
/// that wins: the boat has no deck to fight on (it strikes its colours), or its boarders' hit points are at least
/// <see cref="BoardOdds"/> percent of the crew's, and no stronger enemy fleet lies round the boat. It tries each boat once.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class BoatSystem
{
    /// <summary>Columns from the spot clicked that the water a blockade holds or a raid sails to may be.</summary>
    public const int FleetReach = 12;
    /// <summary>Columns from its post a blockading warship goes after enemy boats.</summary>
    public const int BlockadeRange = 18;
    /// <summary>Columns from the raid's spot a raider goes after enemy boats and buildings.</summary>
    public const int RaidRange = 16;
    /// <summary>Ticks a raider runs from a stronger fleet before it goes back: 20 seconds.</summary>
    public const int RaidFleeTicks = 20 * Simulation.TicksPerSecond;
    /// <summary>Columns from where its army stands the water a supporting warship keeps to may be.</summary>
    public const int SupportReach = 12;
    /// <summary>Columns from where its army stands a supporting warship goes after enemies on land.</summary>
    public const int SupportRange = 12;
    /// <summary>
    /// Focus fire: each fleet mate already shooting at an enemy makes it count as this many hundredths of the way it was plus
    /// one whole (one mate: a third as far; two: a fifth).
    /// </summary>
    public const int FocusShare = 50;
    /// <summary>A shot at a unit abeam deals this share (percent) of its damage.</summary>
    public const int BroadsidePercent = 125;
    /// <summary>It boards a boat with a deck once its boarders' hit points are at least this share (percent) of the crew's.</summary>
    public const int BoardOdds = 150;

    /// <summary>Times a warship on watch went to board an enemy boat on its own.</summary>
    public int Boardings { get; private set; }
    /// <summary>Times a warship on watch stood off from (or closed in under the guns of) its foe.</summary>
    public int StandOffs { get; private set; }
    /// <summary>Times a raider ran from a stronger fleet.</summary>
    public int Flights { get; private set; }

    /// <summary>The army (id) warship i supports, or 0.</summary>
    public int SupportOf(int i) => (uint)i < (uint)U.Count && _watches.TryGetValue(U.Id[i], out var w) && w.Duty == SeaDuty.Support ? w.Army : 0;

    /// <summary>True if raider i is running from a stronger fleet.</summary>
    public bool Fleeing(int i) => (uint)i < (uint)U.Count && _watches.TryGetValue(U.Id[i], out var w) && w.FleeUntil > _sim.Tick;

    // A blockade or a raid at the water nearest (cx, cz) it can sail to; with none, station where it is.
    private void StartAt(int i, SeaDuty duty, int cx, int cz)
    {
        var u = U;
        var def = Def(i);
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if (NearestWater(def, cx, cz, FleetReach, out int bx, out int bz) && Reaches(def, x, z, bx, bz))
        {
            Start(i, duty == SeaDuty.Blockade
                ? new Watch { Duty = SeaDuty.Blockade, AX = bx, AZ = bz }
                : new Watch { Duty = SeaDuty.Raid, AX = x, AZ = z, BX = bx, BZ = bz });
            return;
        }
        Start(i, new Watch { Duty = SeaDuty.Station, AX = x, AZ = z });
    }

    // Whether a boat of the kind at (x, z) can sail to water (gx, gz).
    private bool Reaches(UnitDef def, int x, int z, int gx, int gz) =>
        Navigable(x, z) && WaysTo(gx, gz, def.Deep) is { } dist && dist[z * SizeX + x] >= 0;

    /// <summary>
    /// True if raider i is running (or starts to run) from a stronger fleet: the enemy warships round it outweigh its side's.
    /// </summary>
    private bool Outmatched(int i, Watch w)
    {
        var u = U;
        if (w.FleeUntil > _sim.Tick) return true;
        int owner = u.Owner[i];
        if (FleetHp(owner, u.X[i], u.Z[i], ally: false) <= FleetHp(owner, u.X[i], u.Z[i], ally: true)) return false;
        w.FleeUntil = _sim.Tick + RaidFleeTicks;
        Flights++;
        u.ClearCombat(i);
        return true;
    }

    // Warship i fights unit t well: boards it if that wins, joins its fleet mates' fire, keeps at range, turns its broadside.
    private void Fight(int i, UnitDef def, Watch w, int t, int ward, Army? army, int px, int pz, int range)
    {
        var u = U;
        if (u.Kite[i] > 0 && u.Order[i] == UnitOrder.Move) return; // standing off: it gets there first
        if (Board(i, def, w, t)) return;
        if (u.HitBy[i] != u.Id[t] && Focused(i, t) == 0)
        {
            int better = Threat(i, def, w.Duty, ward, army, px, pz, range);
            if (better >= 0 && better != t && Focused(i, better) > 0)
            {
                u.Target[i] = u.Id[better];
                u.ChaseRetry[i] = 0;
                return;
            }
        }
        if (StandOff(i, def, t)) return;
        Broadside(i, def, u.X[t], u.Z[t]);
    }

    // Lying still within reach of the building it shells, it turns its broadside to it.
    private void FaceBuilding(int i, UnitDef def, Building b) =>
        Broadside(i, def, Fix64.FromInt(b.X + b.MaxX + 1) / 2, Fix64.FromInt(b.Z + b.MaxZ + 1) / 2);

    /// <summary>How many of the owner's other warships within <see cref="OddsRange"/> of warship i shoot at unit j.</summary>
    private int Focused(int i, int j)
    {
        var u = U;
        int n = 0, id = u.Id[j], owner = u.Owner[i];
        Fix64 r = Fix64.FromInt(OddsRange);
        for (int k = 0; k < u.Count; k++)
        {
            if (k == i || u.Target[k] != id || u.Owner[k] != owner || u.Hp[k] <= 0 || !Warship(Def(k))) continue;
            if (Fix64.Abs(u.X[k] - u.X[i]) > r || Fix64.Abs(u.Z[k] - u.Z[i]) > r) continue;
            n++;
        }
        return n;
    }

    /// <summary>
    /// True if boat i boarding enemy boat t wins, by the odds alone: i has seats and melee fighters aboard, t is a boat
    /// (not a kraken) that i is not already held by, and either t has no deck (it strikes its colours) or the boarders' hit
    /// points are at least <see cref="BoardOdds"/> percent of its crew's. The sea watch (with the fleets round it) and
    /// pirate sloops (MonsterSystem.Pirates.cs) go by it.
    /// </summary>
    public bool BoardingWins(int i, int t)
    {
        var u = U;
        var td = Def(t);
        if (i == t || Def(i).Seats == 0 || !td.IsBoat || td.Lair?.Kraken != null || Held(i)) return false;
        long ours = 0, theirs = 0;
        int id = u.Id[i], tid = u.Id[t];
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0) continue;
            if (u.Aboard[j] == id && u.Owner[j] == u.Owner[i] && IsBoarder(j)) ours += u.Hp[j];
            else if (u.Aboard[j] == tid && !_sim.Truces.Hostile(u.Owner[j], u.Owner[t])) theirs += u.Hp[j];
        }
        return ours > 0 && (td.Seats == 0 || ours * 100 >= theirs * BoardOdds);
    }

    // Boards boat t if that wins (see the top of this file): true if it went to.
    private bool Board(int i, UnitDef def, Watch w, int t)
    {
        var u = U;
        var td = Def(t);
        if (w.Boarded == u.Id[t] || !BoardingWins(i, t)) return false;
        int tid = u.Id[t];
        // Not alongside a boat its friends' guns cover.
        long cover = FleetHp(u.Owner[i], u.X[t], u.Z[t], ally: false) - (Warship(td) ? u.Hp[t] : 0);
        if (cover > FleetHp(u.Owner[i], u.X[i], u.Z[i], ally: true)) return false;
        w.Boarded = tid;
        Boardings++;
        u.ClearCombat(i);
        u.Job[i] = UnitJob.Grapple;
        u.JobTarget[i] = tid;
        u.JobX[i] = u.JobRetry[i] = 0;
        u.Order[i] = UnitOrder.Idle;
        return true;
    }

    // Stands off from unit t, or closes in under its guns (see the top of this file): true if it set sail.
    private bool StandOff(int i, UnitDef def, int t)
    {
        var u = U;
        var td = Def(t);
        Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
        Fix64 dist = Fix64.Sqrt(dx * dx + dz * dz);
        if (dist <= Fix64.Zero) return false;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        int gx, gz;
        if (td.IsBoat && td.CanAttack && td.MinRange > Fix64.Zero && def.MinRange == Fix64.Zero && def.Range >= td.MinRange)
        {
            // Under its guns: inside its least range, where it cannot hit back.
            if (dist <= td.MinRange - Fix64.One) return false;
            Fix64 keep = Fix64.Max(Fix64.One, td.MinRange - Fix64.FromInt(2));
            (gx, gz) = ((u.X[t] + dx * keep / dist).FloorToInt(), (u.Z[t] + dz * keep / dist).FloorToInt());
        }
        else
        {
            Fix64 theirs = td.CanAttack ? td.Range : Fix64.Zero;
            if (u.Job[t] == UnitJob.Grapple && u.JobTarget[t] == u.Id[i]) theirs = Fix64.Max(theirs, GrappleReach);
            bool inside = def.MinRange > Fix64.Zero && dist < def.MinRange + Fix64.One;
            bool outranged = theirs > Fix64.Zero && def.Range >= theirs + Fix64.FromInt(3) && dist < theirs + Fix64.FromInt(2);
            if (!inside && !outranged) return false;
            Fix64 keep = def.Range - Fix64.One;
            (gx, gz) = ((u.X[t] + dx * keep / dist).FloorToInt(), (u.Z[t] + dz * keep / dist).FloorToInt());
        }
        if (!NearestWater(def, gx, gz, 3, out int wx, out int wz) || (wx == x && wz == z) || !Reaches(def, x, z, wx, wz)) return false;
        Steer(i, wx, wz);
        u.Kite[i] = 2 * WatchInterval;
        StandOffs++;
        return true;
    }

    // The nearest enemy boat that fights (or grapples) inside ship i's least range, or -1.
    private int Crowding(int i, UnitDef def)
    {
        var u = U;
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Hp[j] <= 0 || !_sim.Truces.Hostile(u.Owner[i], u.Owner[j])) continue;
            var dj = Def(j);
            if (!dj.IsBoat || !dj.CanAttack && dj.Seats == 0 || !_sim.Combat.TooClose(i, def, j)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i], d = dx * dx + dz * dz;
            if (d >= bestD) continue;
            (best, bestD) = (j, d);
        }
        return best;
    }

    // Lying still within reach of (tx, tz), it turns to put it abeam, whichever way round is the smaller turn.
    private void Broadside(int i, UnitDef def, Fix64 tx, Fix64 tz)
    {
        var u = U;
        if (u.Order[i] != UnitOrder.Idle || Held(i)) return;
        Fix64 dx = tx - u.X[i], dz = tz - u.Z[i];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero || len > def.Range + Fix64.One) return;
        var (fx, fz) = Facing(i);
        Fix64 px = -dz / len, pz = dx / len;
        if (px * fx + pz * fz < Fix64.Zero) (px, pz) = (-px, -pz);
        u.FaceX[i] = px;
        u.FaceZ[i] = pz;
    }

    /// <summary>
    /// True if (tx, tz) lies abeam of boat i: 60 to 120 degrees off its bow, either side, so its broadside bears (a boat that
    /// has never moved faces east).
    /// </summary>
    public bool Abeam(int i, Fix64 tx, Fix64 tz)
    {
        var u = U;
        Fix64 dx = tx - u.X[i], dz = tz - u.Z[i];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero) return false;
        var (fx, fz) = Facing(i);
        return Fix64.Abs(fx * dx + fz * dz) * 2 <= len;
    }

    // The enemy building nearest warship i it sees within range of its post that it can shoot from the water: docks only
    // for a blockade, anything but walls, gates, towers and lights for a raid; or null.
    private Building? ShoreTarget(int i, UnitDef def, int px, int pz, int range, bool docks)
    {
        var u = U;
        int owner = u.Owner[i], x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || !_sim.Truces.Hostile(owner, b.Owner)) continue;
            if (docks ? !IsDock(b.Def) : b.Def.Kind is BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Tower or BuildingKind.Light) continue;
            int mx = (b.X + b.MaxX) / 2, mz = (b.Z + b.MaxZ) / 2;
            if (Math.Max(Math.Abs(mx - px), Math.Abs(mz - pz)) > range || !_sim.Vision.Sees(owner, mx, mz)) continue;
            long d = (long)(mx - x) * (mx - x) + (long)(mz - z) * (mz - z);
            if (d >= bestD) continue;
            int r = ReachOf(def) + Math.Max(b.Def.SizeX, b.Def.SizeZ) / 2;
            if (!NearestWater(def, mx, mz, r, out int wx, out int wz) || !Reaches(def, x, z, wx, wz)) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>True if the building trains boats only: a dock.</summary>
    public bool IsDock(BuildingDef def)
    {
        if (def.Trains.Length == 0) return false;
        foreach (string id in def.Trains)
            if (!_sim.Content.TryGetUnit(id, out var d) || !d.IsBoat) return false;
        return true;
    }

    // A supporting warship keeps to the water nearest its army's main body (px, pz).
    private void SupportStation(int i, UnitDef def, Watch w, int px, int pz)
    {
        var u = U;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if (!NearestWater(def, px, pz, SupportReach, out int wx, out int wz)) return;
        if (Math.Max(Math.Abs(x - wx), Math.Abs(z - wz)) <= 2) return;
        if (u.Order[i] != UnitOrder.Idle && Math.Max(Math.Abs(u.OrderX[i] - wx), Math.Abs(u.OrderZ[i] - wz)) <= 2) return;
        if (Reaches(def, x, z, wx, wz)) Steer(i, wx, wz);
    }
}
