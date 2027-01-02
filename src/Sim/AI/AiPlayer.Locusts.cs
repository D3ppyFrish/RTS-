using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

/// <summary>
/// A locust swarm (see <c>World/WorldEventSystem.Locusts.cs</c>) as the smart levels play it, while one is announced or on
/// and its cloud (or where it will rise) is within <see cref="SwarmNear"/> columns of the town hall:
/// <list type="bullet">
/// <item><b>Smudge fires</b> (Easy and up): one at a time it lays a smudge fire by its field (farm or orchard) within
/// <see cref="FieldReach"/> of the hall nearest the swarm that none of its smudge fires covers, up to
/// <see cref="AiSmudges"/>, while it can pay for one.</item>
/// <item><b>Harvesting early</b> (Easy and up): a field of its the swarm makes for that no smoke covers has its crop
/// brought in early once the swarm is within <see cref="Automation.AutomationSystem.EarlyReach"/> of it.</item>
/// <item><b>Firebrands</b> (Normal and up): while the cloud is within <see cref="FieldReach"/> of the hall, up to
/// <see cref="AiSwarmHunters"/> of its soldiers at home light firebrands (casters and units of fire need none) and go at
/// it, following it; once it is gone or away they are home again with the rest.</item>
/// </list>
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>Columns from its hall within which a swarm has it take steps.</summary>
    public const int SwarmNear = 200;
    /// <summary>Columns from its hall that its fields are looked after, and the swarm is gone at with fire.</summary>
    public const int FieldReach = 64;
    /// <summary>Most smudge fires it keeps.</summary>
    public const int AiSmudges = 3;
    /// <summary>Most soldiers it sends at a swarm.</summary>
    public const int AiSwarmHunters = 8;

    private readonly List<int> _swarmParty = new();

    /// <summary>Its soldiers out after a swarm now (ids).</summary>
    public IReadOnlyList<int> SwarmPartyIds => _swarmParty;
    /// <summary>Smudge fires it laid, fields it harvested early, and soldiers it sent at swarms.</summary>
    public int SmudgesLaid { get; private set; }
    public int EarlyHarvests { get; private set; }
    public int SwarmHunts { get; private set; }

    private void LocustStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        _swarmParty.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || u.Hp[i] <= 0 || u.Owner[i] != Player));
        var ev = sim.Happenings;
        var e = ev.Swarm;
        var (hx, hz) = Middle(hall);
        var (sx, sz) = e == null ? (0, 0) : e.On ? (e.SwarmX, e.SwarmZ) : (e.X, e.Z);
        if (!Smart || e == null || e.Outcome != SwarmEnd.None || Dist2(sx, sz, hx, hz) > (long)SwarmNear * SwarmNear)
        {
            EndSwarmHunt(issue);
            return;
        }
        LaySmudge(sim, hall, hx, hz, sx, sz, issue);
        if (!e.On) return;
        if (ev.SwarmField is { } field && field.Owner == Player && Middle(field) is var (fx, fz)
            && Dist2(fx, fz, hx, hz) <= (long)FieldReach * FieldReach && !ev.Smoked(fx, fz)
            && Dist2(sx, sz, fx, fz) <= (long)Automation.AutomationSystem.EarlyReach * Automation.AutomationSystem.EarlyReach)
        {
            issue(new HarvestEarlyCommand(Player, field.Id));
            EarlyHarvests++;
            Note(sim, $"brings in the crop of its {field.Def.Name.ToLowerInvariant()} early, before the locusts reach it");
        }
        if (!Skilled || Dist2(sx, sz, hx, hz) > (long)FieldReach * FieldReach)
        {
            EndSwarmHunt(issue);
            return;
        }
        // Soldiers at home go at the cloud with fire.
        var brands = new List<int>();
        foreach (int id in home)
        {
            if (_swarmParty.Count >= AiSwarmHunters) break;
            int i = u.IndexOf(id);
            if (i < 0 || u.Aboard[i] != 0 || _swarmParty.Contains(id)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Hero || def.Machine) continue;
            if (!sim.Combat.SearsWith(i, def))
            {
                if (!CombatSystem.CanBearBrand(def)) continue;
                brands.Add(id);
            }
            _swarmParty.Add(id);
        }
        if (_swarmParty.Count == 0) return;
        foreach (int id in _swarmParty)
        {
            int i = u.IndexOf(id);
            var def = sim.Content.Units[u.Def[i]];
            if (!sim.Combat.SearsWith(i, def) && !brands.Contains(id) && CombatSystem.CanBearBrand(def)) brands.Add(id);
        }
        if (brands.Count > 0) issue(new FirebrandCommand(Player, brands.ToArray()));
        home.RemoveAll(_swarmParty.Contains);
        if (SwarmHunts == 0 || brands.Count > 0) Note(sim, $"sends {_swarmParty.Count} soldiers with fire at the locust swarm over its fields");
        SwarmHunts++;
        issue(new MoveCommand(Player, _swarmParty.ToArray(), sx, sz));
    }

    private void EndSwarmHunt(Action<Command> issue)
    {
        if (_swarmParty.Count == 0) return;
        issue(new StopCommand(Player, _swarmParty.ToArray()));
        _swarmParty.Clear();
    }

    // One smudge fire at a time, by its uncovered field nearest the swarm.
    private void LaySmudge(Simulation sim, Building hall, int hx, int hz, int sx, int sz, Action<Command> issue)
    {
        if (sim.Automation.SmudgeDef(Player) is not { } def) return;
        int have = 0;
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player) continue;
            if (b.Def.Smudge > 0)
            {
                if (!b.Active) return;
                have++;
                continue;
            }
            var (x, z) = Middle(b);
            if (!b.Active || b.Def.Kind is not (BuildingKind.Farm or BuildingKind.Orchard)) continue;
            if (Dist2(x, z, hx, hz) > (long)FieldReach * FieldReach || sim.Happenings.Covered(x, z, Player)) continue;
            long d = Dist2(x, z, sx, sz);
            if (d < bestD) (bestD, best) = (d, b);
        }
        if (best == null || have >= AiSmudges || !Affordable(sim, def.Cost)) return;
        var (fx, fz) = Middle(best);
        long reach2 = (long)def.Smudge * def.Smudge;
        int radius = Math.Max(best.Def.SizeX, best.Def.SizeZ) / 2 + def.Smudge / 2;
        if (!sim.Automation.FindRoom(Player, def, fx, fz, radius, out int x0, out int z0,
                (x, z) => Dist2(x + def.SizeX / 2, z + def.SizeZ / 2, fx, fz) <= reach2 * 4 / 9 && SafeGround(sim, def, x, z)))
            return;
        issue(new BuildCommand(Player, Array.Empty<int>(), def.Id, x0, z0));
        if (Hard) Spend(def.Cost);
        SmudgesLaid++;
        Note(sim, $"lays a smudge fire by its {best.Def.Name.ToLowerInvariant()} against the locust swarm");
    }
}
