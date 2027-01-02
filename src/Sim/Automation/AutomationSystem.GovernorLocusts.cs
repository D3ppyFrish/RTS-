using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.Automation;

/// <summary>
/// A governor against a locust swarm (see <c>World/WorldEventSystem.Locusts.cs</c>), while one is announced or on and its
/// cloud (or where it will rise) is within <see cref="SwarmWatch"/> columns of the hall:
///
/// 1. <b>Smudge fires.</b> One at a time, it lays a smudge fire by the town's field (farm or orchard) nearest the swarm
///    that no smudge fire of the player's covers, so its smoke takes the field in, up to <see cref="MostSmudges"/> in the
///    town; those that cover two fields first. It pays for them as for any building, and keeps them for the next swarm.
/// 2. <b>Harvesting early.</b> When the swarm on now makes for one of the town's fields that no smoke covers and is within
///    <see cref="EarlyReach"/> columns of it, the governor has the crop brought in early (<see cref="HarvestEarlyCommand"/>),
///    leaving the swarm nothing there.
/// 3. <b>Firebrands.</b> While the swarm is over the town (within <see cref="GovernRadius"/> columns of the hall and
///    <see cref="FireReach"/> more), up to <see cref="SwarmHunters"/> of the town's idle soldiers and town guard light a
///    firebrand each (casters and units whose blows are fire already need none) and go at the cloud, following it about
///    the town. Once it has gone from over the town they go back to where they stood.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Columns from the hall within which a swarm (or where it will rise) has a governor take steps.</summary>
    public const int SwarmWatch = 200;
    /// <summary>Most smudge fires a governor keeps in its town.</summary>
    public const int MostSmudges = 4;
    /// <summary>Columns from a field within which a swarm making for it has it harvested early.</summary>
    public const int EarlyReach = 24;
    /// <summary>Columns beyond the town the swarm may be for its soldiers to go at it with fire.</summary>
    public const int FireReach = 24;
    /// <summary>Most soldiers a governor sends at a swarm.</summary>
    public const int SwarmHunters = 8;

    // Soldiers sent at a swarm, by id: the hall that sent them and where each stood.
    private readonly SortedDictionary<int, (int Hall, int X, int Z)> _swarmHunters = new();

    /// <summary>Soldiers the governors have sent at a swarm (ids).</summary>
    public IEnumerable<int> SwarmHunterIds => _swarmHunters.Keys;

    /// <summary>Smudge fires laid, fields harvested early and firebrands lit by governors since the match began.</summary>
    public int GovernorSmudges { get; private set; }
    public int GovernorEarlyHarvests { get; private set; }
    public int GovernorBrands { get; private set; }

    /// <summary>The governor's answer to a locust swarm (see the top of this file).</summary>
    private void DefendFields(Building hall, int cx, int cz)
    {
        int p = hall.Owner;
        var ev = _sim.Happenings;
        var e = ev.Swarm;
        if (e == null || e.Outcome != SwarmEnd.None)
        {
            CallOffHunters(hall);
            return;
        }
        var (sx, sz) = e.On ? (e.SwarmX, e.SwarmZ) : (e.X, e.Z);
        long watch = (long)SwarmWatch * SwarmWatch;
        if (D2(sx, sz, cx, cz) > watch)
        {
            CallOffHunters(hall);
            return;
        }
        LaySmudge(hall, p, cx, cz, sx, sz);
        if (!e.On) return;
        // Bring in the crop it makes for, if nothing keeps it off.
        if (ev.SwarmField is { } field && field.Owner == p && InSettlement(Mid(field).X, Mid(field).Z, cx, cz)
            && !ev.Smoked(Mid(field).X, Mid(field).Z) && D2(sx, sz, Mid(field).X, Mid(field).Z) <= (long)EarlyReach * EarlyReach)
        {
            Issue(new HarvestEarlyCommand(p, field.Id));
            GovernorEarlyHarvests++;
        }
        long over = (long)(GovernRadius + FireReach) * (GovernRadius + FireReach);
        if (D2(sx, sz, cx, cz) <= over) HuntSwarm(hall, p, cx, cz, sx, sz);
        else CallOffHunters(hall);
    }

    private static long D2(int ax, int az, int bx, int bz) => (long)(ax - bx) * (ax - bx) + (long)(az - bz) * (az - bz);

    private static (int X, int Z) Mid(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    /// <summary>The smudge fire player p may build, or null.</summary>
    internal BuildingDef? SmudgeDef(int p)
    {
        var faction = _sim.FactionOf(p);
        foreach (var everyone in _sim.Content.Buildings)
        {
            var d = faction.Own(everyone);
            if (d.Smudge > 0 && d.UpgradeOf == null && Economy.Unlocked(p, d)) return d;
        }
        return null;
    }

    // One smudge fire at a time, by the uncovered field of the town nearest the swarm.
    private void LaySmudge(Building hall, int p, int cx, int cz, int sx, int sz)
    {
        if (SmudgeDef(p) is not { } def || !Economy.CanAffordKeeping(p, def.Cost)) return;
        int have = 0;
        Building? best = null;
        long bestD = long.MaxValue;
        var ev = _sim.Happenings;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p) continue;
            var (x, z) = Mid(b);
            if (!InSettlement(x, z, cx, cz)) continue;
            if (b.Def.Smudge > 0)
            {
                if (!b.Active) return; // one is going up
                have++;
                continue;
            }
            if (!b.Active || b.Def.Kind is not (BuildingKind.Farm or BuildingKind.Orchard) || ev.Covered(x, z, p)) continue;
            long d = D2(x, z, sx, sz);
            if (d < bestD) (bestD, best) = (d, b);
        }
        if (best == null || have >= MostSmudges) return;
        var (fx, fz) = Mid(best);
        long reach2 = (long)def.Smudge * def.Smudge;
        // Where its smoke takes in the field, the more other uncovered fields too the better: tried nearest the field first.
        int radius = Math.Max(best.Def.SizeX, best.Def.SizeZ) / 2 + def.Smudge / 2;
        if (!FindRoom(p, def, fx, fz, radius, out int bx, out int bz, (x, z) => D2(x + def.SizeX / 2, z + def.SizeZ / 2, fx, fz) <= reach2 * 4 / 9))
            return;
        Issue(new BuildCommand(p, Array.Empty<int>(), def.Id, bx, bz));
        Refresh();
        GovernorSmudges++;
    }

    // The town's soldiers go at the swarm over it with fire.
    private void HuntSwarm(Building hall, int p, int cx, int cz, int sx, int sz)
    {
        var u = U;
        int sent = 0;
        var still = new List<int>();
        foreach (var (id, h) in _swarmHunters)
        {
            if (h.Hall != hall.Id) continue;
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0 || u.Owner[i] != p) continue;
            still.Add(id);
            sent++;
        }
        var fresh = new List<int>();
        var brands = new List<int>();
        for (int i = 0; i < u.Count && sent + fresh.Count < SwarmHunters; i++)
        {
            if (_swarmHunters.ContainsKey(u.Id[i]) || !HuntsSwarm(hall, i, p)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!InSettlement(x, z, cx, cz)) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (!_sim.Combat.SearsWith(i, def))
            {
                if (!CombatSystem.CanBearBrand(def)) continue;
                brands.Add(u.Id[i]);
            }
            fresh.Add(u.Id[i]);
            _swarmHunters[u.Id[i]] = (hall.Id, x, z);
        }
        if (brands.Count > 0)
        {
            Issue(new FirebrandCommand(p, brands.ToArray()));
            GovernorBrands += brands.Count;
        }
        still.AddRange(fresh);
        // Those whose firebrand has burned out light another.
        var relight = new List<int>();
        foreach (int id in still)
        {
            int i = u.IndexOf(id);
            var def = _sim.Content.Units[u.Def[i]];
            if (!_sim.Combat.SearsWith(i, def) && !brands.Contains(id)) relight.Add(id);
        }
        if (relight.Count > 0) Issue(new FirebrandCommand(p, relight.ToArray()));
        if (still.Count > 0) Issue(new MoveCommand(p, still.ToArray(), sx, sz));
    }

    // True if unit i is one of the town's soldiers the governor may send at a swarm: idle, or of the hall's town guard.
    private bool HuntsSwarm(Building hall, int i, int p)
    {
        var u = U;
        if (u.Owner[i] != p || u.Hp[i] <= 0) return false;
        var def = _sim.Content.Units[u.Def[i]];
        if (!(Fights(def.Role) || def.Role == UnitRole.Caster) || def.Hero || def.Machine) return false;
        if (u.Held[i] || u.Formation[i] || u.Called[i] > 0 || u.Aboard[i] != 0 || u.Illusion[i] != 0 || u.Subdued[i] || u.Rout[i] != 0) return false;
        if (_sim.Armies.Of(u.Id[i]) != null) return false;
        bool guard = u.Combat[i] == CombatOrder.Guard && u.GuardUnit[i] == 0 && u.GuardBuilding[i] == hall.Id;
        return guard || Idle(i) && u.Stance[i] != UnitStance.Hold;
    }

    // The soldiers the hall sent at a swarm go back to where they stood.
    private void CallOffHunters(Building hall)
    {
        if (_swarmHunters.Count == 0) return;
        var u = U;
        List<int>? done = null;
        foreach (var (id, h) in _swarmHunters)
        {
            if (h.Hall != hall.Id) continue;
            (done ??= new()).Add(id);
            int i = u.IndexOf(id);
            if (i >= 0 && u.Hp[i] > 0 && u.Owner[i] == hall.Owner) Issue(new MoveCommand(hall.Owner, new[] { id }, h.X, h.Z));
        }
        if (done != null)
            foreach (int id in done) _swarmHunters.Remove(id);
    }
}
