using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>A known danger on the way (see <see cref="ArmySystem.Perils"/>): its middle (column X, Z) and how far round it (columns) to keep off.</summary>
public readonly record struct Peril(int X, int Z, int R);

/// <summary>
/// Safe marches (see "Safe marches" under Armies in docs/rules.md): an army marching far plans its way round the dangers
/// its player knows of, rather than straight through them. The dangers (<see cref="Perils"/>) are the monster lairs and
/// camps the player has seen that are not cleared (the warlord's camp among them), out to how far their pack roams and
/// chases, and the enemy's town halls the player has seen, out to their towers. When the straight way from the army to
/// where it is going passes within one of them, and neither end is inside it, the army marches first to a waypoint beside
/// it (<see cref="Detour"/>), clear of every danger, and from there on to its goal, planning again for anything else on the
/// way. Planned once for each place it is sent to (and again when it goes out after falling back), so it stays cheap.
/// Direct orders to soldiers never go through it; an army clearing lairs still goes to the lair it is after, as that lair
/// is where it is going.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>A march shorter than this (columns) goes straight.</summary>
    public const int RouteMin = 40;
    /// <summary>Columns beyond how far a lair's pack roams and chases that an army keeps off.</summary>
    public const int PerilMargin = 10;
    /// <summary>How far (columns) round an enemy town hall it keeps off when not going there: out of reach of its towers.</summary>
    public const int TownPeril = DefendRadius + 16;
    /// <summary>The army is at its waypoint once its main body is this near it (columns).</summary>
    public const int ViaRadius = 10;
    /// <summary>An army that has got no nearer its waypoint for this long (seconds) gives it up (it cannot get there) and goes on.</summary>
    public const int ViaStuckSeconds = 20;
    /// <summary>A plan is for the place it was made for: a goal moved further than this (columns) is planned again.</summary>
    private const int ReplanAfter = 16;
    /// <summary>How far round (columns) the spot where wild beasts fell on a marching army it keeps off afterwards.</summary>
    public const int FeltRadius = 36;
    /// <summary>How long (seconds) that spot is remembered as a danger.</summary>
    public const int FeltSeconds = 600;
    /// <summary>An army closing ranks against wild beasts goes on with its march once none has been at it for this long (seconds).</summary>
    public const int BesetSeconds = 5;
    /// <summary>The longest (seconds) an army closes ranks at a time before it marches on regardless.</summary>
    public const int BesetMostSeconds = 30;
    /// <summary>How far (columns) from the beasts' spot an army's soldiers turn back to fight them together.</summary>
    public const int BesetReach = 40;

    // Where wild beasts fell on a player's marching armies, and until when (ticks) it is a danger: (owner, x, z, until),
    // in the order felt.
    private readonly List<(int Owner, int X, int Z, long Until)> _felt = new();

    /// <summary>The spots where wild beasts fell on the player's marching armies, still remembered (see <see cref="Beset"/>).</summary>
    public int FeltCount(int player)
    {
        int n = 0;
        foreach (var f in _felt)
            if (f.Owner == player) n++;
        return n;
    }

    /// <summary>
    /// The dangers the player knows of (see the class notes), in a fixed order: lairs in lair order, the spots where wild
    /// beasts fell on its marching armies in the order felt (<see cref="Beset"/>), then enemy town halls in building order,
    /// then the rivals' ambushes it has learned to march round (<see cref="Traps"/>), oldest first.
    /// </summary>
    public List<Peril> Perils(int player)
    {
        var list = new List<Peril>();
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Cleared || lair.Monster.IsGame || lair.Monster.Lair is not { } def) continue;
            if (_sim.Vision.At(player, lair.X, lair.Z) == Sight.Unseen) continue;
            list.Add(new Peril(lair.X, lair.Z, Math.Max(def.Guard, def.Leash) + lair.Roam + PerilMargin));
        }
        // Where wild beasts fell on its marching armies (see Beset).
        foreach (var f in _felt)
            if (f.Owner == player) list.Add(new Peril(f.X, f.Z, FeltRadius));
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || b.Def.Kind != BuildingKind.TownHall || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            if (!_sim.Truces.Hostile(player, b.Owner) || !Known(player, b)) continue;
            var (x, z) = Centre(b);
            list.Add(new Peril(x, z, TownPeril));
        }
        AddTraps(player, list); // ambushes it has learned of (ArmySystem.Lessons.cs)
        AddShunned(player, list); // toll towns it chose to go round (ArmySystem.Tolls.cs)
        return list;
    }

    /// <summary>True if (x, z) is within one of the dangers.</summary>
    public static bool InPeril(List<Peril> perils, int x, int z)
    {
        foreach (var p in perils)
            if (!Far(x, z, p.X, p.Z, p.R)) return true;
        return false;
    }

    /// <summary>
    /// The waypoint for a march from (fx, fz) to (tx, tz) round the first of the dangers the straight way passes within (a
    /// danger either end is inside does not count, nor those of <paramref name="skip"/>, by index), or null when the way is
    /// clear or there is no good way round. The waypoint is beside the danger, to the side the way already leans to first,
    /// as near as keeps both legs and itself clear of every danger, and on ground soldiers can stand on. <paramref name="round"/>
    /// is the danger (index) it goes round, or -1.
    /// </summary>
    public (int X, int Z)? Detour(List<Peril> perils, int fx, int fz, int tx, int tz, out int round, List<int>? skip = null)
    {
        round = -1;
        long dx = tx - fx, dz = tz - fz;
        long len2 = dx * dx + dz * dz;
        if (len2 < (long)RouteMin * RouteMin) return null;
        // The first danger along the way.
        long bestT = long.MaxValue;
        for (int k = 0; k < perils.Count; k++)
        {
            var p = perils[k];
            if (skip != null && skip.Contains(k)) continue;
            if (!Far(fx, fz, p.X, p.Z, p.R) || !Far(tx, tz, p.X, p.Z, p.R)) continue;
            if (!Crosses(fx, fz, tx, tz, p)) continue;
            long t = (p.X - fx) * dx + (p.Z - fz) * dz;
            if (t >= bestT) continue;
            (bestT, round) = (t, k);
        }
        if (round < 0) return null;
        var peril = perils[round];
        long len = Math.Max(1, IntMath.ISqrt(len2));
        // Which side of the way the danger's middle is on: go round on the other.
        long cross = dx * (peril.Z - fz) - dz * (peril.X - fx);
        int first = cross > 0 ? -1 : 1;
        var g = _sim.Walkable;
        (int X, int Z)? fallback = null;
        int fallbackHits = int.MaxValue;
        for (int step = 2; step <= 5; step++) // out to 1, 1.5, 2 and 2.5 times its reach
            for (int s = 0; s < 2; s++)
            {
                int side = s == 0 ? first : -first;
                long off = (long)peril.R * step / 2 + PerilMargin;
                int wx = (int)(peril.X + -dz * side * off / len), wz = (int)(peril.Z + dx * side * off / len);
                if (wx < 1 || wz < 1 || wx > _sim.World.SizeX - 2 || wz > _sim.World.SizeZ - 2) continue;
                int n = g.NearestNode(wx, wz, -1);
                if (n < 0 || g.IsWet(n) || g.IsHazard(n)) continue;
                if (!Far(wx, wz, peril.X, peril.Z, peril.R) || Crosses(fx, fz, wx, wz, peril) || Crosses(wx, wz, tx, tz, peril)) continue;
                int hits = 0;
                for (int k = 0; k < perils.Count; k++)
                {
                    if (k == round) continue;
                    var p = perils[k];
                    if (!Far(wx, wz, p.X, p.Z, p.R)) hits += 2;
                    else if (Far(tx, tz, p.X, p.Z, p.R) && Far(fx, fz, p.X, p.Z, p.R) && (Crosses(fx, fz, wx, wz, p) || Crosses(wx, wz, tx, tz, p))) hits++;
                }
                if (hits == 0) return (wx, wz);
                if (hits < fallbackHits) (fallback, fallbackHits) = ((wx, wz), hits);
            }
        // Only a way that is still better than straight through: one that does not stand inside another danger.
        return fallbackHits == 1 ? fallback : null;
    }

    /// <summary>True if the straight way from (x0, z0) to (x1, z1) passes within the danger.</summary>
    private static bool Crosses(int x0, int z0, int x1, int z1, Peril p)
    {
        long dx = x1 - x0, dz = z1 - z0;
        long len2 = dx * dx + dz * dz;
        long t = len2 == 0 ? 0 : Math.Clamp((p.X - x0) * dx + (p.Z - z0) * dz, 0, len2);
        // The nearest point of the way to the danger's middle, to the nearest column.
        long nx = len2 == 0 ? x0 : x0 + dx * t / len2, nz = len2 == 0 ? z0 : z0 + dz * t / len2;
        long ex = p.X - nx, ez = p.Z - nz;
        return ex * ex + ez * ez <= (long)p.R * p.R;
    }

    /// <summary>
    /// Where the army marches now on its way to (x, z): its waypoint round a danger while it has one, else (x, z) itself
    /// (see the class notes). Plans the way when (x, z) is new, and moves on to the next leg once at a waypoint.
    /// </summary>
    private (int X, int Z) Route(Army a, int x, int z)
    {
        if (a.RouteSet && Far(a.RouteX, a.RouteZ, x, z, ReplanAfter)) a.RouteSet = false;
        // A danger it did not know of when it planned (a lair seen on the way, the wilds' edge, beasts that fell on it or on
        // another army): planned again from where it stands.
        if (a.RouteSet && Perils(a.Owner).Count != a.PerilsKnown) a.RouteSet = false;
        if (!a.RouteSet)
        {
            a.RouteSet = true;
            (a.RouteX, a.RouteZ) = (x, z);
            a.Skirted.Clear();
            PlanLeg(a);
        }
        else if (a.ViaX >= 0 && !Far(a.PosX, a.PosZ, a.ViaX, a.ViaZ, ViaRadius))
        {
            // At the waypoint: on to the next leg, every soldier of the main body with it.
            PlanLeg(a);
            a.Fresh = true;
        }
        else if (a.ViaX >= 0)
        {
            // No nearer it for a while (water or a cliff in the way): it gives the waypoint up and goes on from where it is.
            long d = Dist2(a.PosX, a.PosZ, a.ViaX, a.ViaZ);
            if (d + 4 * 4 < a.ViaBest) (a.ViaBest, a.ViaTick) = (d, _sim.Tick);
            else if (_sim.Tick - a.ViaTick > (long)ViaStuckSeconds * Tps)
            {
                PlanLeg(a);
                a.Fresh = true;
            }
        }
        return a.ViaX >= 0 ? (a.ViaX, a.ViaZ) : (x, z);
    }

    /// <summary>
    /// Once a second for each army on the march: a soldier of it struck by a wild beast, far from where the
    /// army is going, marks the beast's spot as a danger to its player for <see cref="FeltSeconds"/> (one spot for all
    /// within <see cref="FeltRadius"/> of it), so its marches, and every other army's of the same player, go round it from
    /// then on. The army closes ranks there: the whole of it near the fight turns on the beasts together, rather than
    /// marching on and leaving those set upon to be pulled down one by one, until no beast has been at it for
    /// <see cref="BesetSeconds"/> (or for at most <see cref="BesetMostSeconds"/>); then it marches on. True while it is closing ranks.
    /// </summary>
    private bool Beset(Army a, List<int> fit)
    {
        if (!a.RouteSet || a.Goal is ArmyGoal.ClearLairs or ArmyGoal.Ambush or ArmyGoal.Waylay) return EndBeset(a);
        var u = U;
        int bx = -1, bz = -1;
        foreach (int i in fit)
        {
            if (u.HitBy[i] == 0 || u.IndexOf(u.HitBy[i]) is var j && (j < 0 || u.Owner[j] != Simulation.WildPlayer)) continue;
            int x = u.X[j].FloorToInt(), z = u.Z[j].FloorToInt();
            if (!Far(x, z, a.RouteX, a.RouteZ, FeltRadius * 2)) continue; // the fight it is going to
            (bx, bz) = (x, z);
            break;
        }
        if (bx >= 0)
        {
            long until = _sim.Tick + (long)FeltSeconds * Tps;
            int k = _felt.FindIndex(f => f.Owner == a.Owner && !Far(f.X, f.Z, bx, bz, FeltRadius));
            if (k >= 0) _felt[k] = (a.Owner, _felt[k].X, _felt[k].Z, until);
            else _felt.Add((a.Owner, bx, bz, until));
            // At most BesetMostSeconds at a time, and not again until as long after: beasts it cannot pull down (out of
            // reach, or coming on without end) do not hold it up for good.
            if (a.BesetUntil == 0 && _sim.Tick >= a.BesetSince + 2L * BesetMostSeconds * Tps) a.BesetSince = _sim.Tick;
            if (_sim.Tick < a.BesetSince + (long)BesetMostSeconds * Tps)
                (a.BesetX, a.BesetZ, a.BesetUntil) = (bx, bz, _sim.Tick + (long)BesetSeconds * Tps);
        }
        if (a.BesetUntil <= _sim.Tick) return EndBeset(a);
        var close = new List<int>();
        foreach (int i in fit)
        {
            if (u.Id[i] == a.Tower && a.Tower != 0 || _taken.Contains(u.Id[i])) continue;
            if (!Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.BesetX, a.BesetZ, BesetReach)) close.Add(i);
        }
        if (close.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(close), a.BesetX, a.BesetZ));
        return true;
    }

    /// <summary>Done closing ranks (see <see cref="Beset"/>): on with the march, every soldier given its orders again. False.</summary>
    private static bool EndBeset(Army a)
    {
        if (a.BesetUntil == 0) return false;
        a.BesetUntil = 0;
        a.Fresh = true;
        return false;
    }

    /// <summary>Forgets the spots felt longer ago than <see cref="FeltSeconds"/>.</summary>
    private void ForgetFelt()
    {
        long tick = _sim.Tick;
        _felt.RemoveAll(f => f.Until <= tick);
    }

    /// <summary>The next waypoint from where the army stands to where its route goes, round the dangers it has not gone round yet.</summary>
    private void PlanLeg(Army a)
    {
        (a.ViaX, a.ViaZ) = (-1, -1);
        var perils = Perils(a.Owner);
        a.PerilsKnown = perils.Count;
        if (a.Skirted.Count >= 4) return; // four waypoints is enough planning for one march
        var skip = new List<int>();
        foreach (var (px, pz) in a.Skirted)
            for (int k = 0; k < perils.Count; k++)
                if (perils[k].X == px && perils[k].Z == pz) skip.Add(k);
        if (Detour(perils, a.PosX, a.PosZ, a.RouteX, a.RouteZ, out int round, skip) is not var (vx, vz)) return;
        (a.ViaX, a.ViaZ) = (vx, vz);
        (a.ViaBest, a.ViaTick) = (long.MaxValue, _sim.Tick);
        a.Skirted.Add((perils[round].X, perils[round].Z));
    }

    private void MixRoutes(Action<long> mix)
    {
        foreach (var a in _armies)
        {
            if (!a.RouteSet) continue;
            mix(a.Id); mix(a.RouteX); mix(a.RouteZ); mix(a.ViaX); mix(a.ViaZ); mix(a.Skirted.Count); mix(a.ViaBest); mix(a.ViaTick);
            mix(a.PerilsKnown); mix(a.BesetX); mix(a.BesetZ); mix(a.BesetUntil); mix(a.BesetSince);
        }
        mix(_felt.Count);
        foreach (var f in _felt) { mix(f.Owner); mix(f.X); mix(f.Z); mix(f.Until); }
    }
}
