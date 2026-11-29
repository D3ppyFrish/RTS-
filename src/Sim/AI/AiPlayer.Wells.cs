using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.AI;

// Wells (see World.FireSystem), at the smart levels (Easy and up). Once a fire has burned within FireWatch columns of
// its town hall and it has a finished barracks (its town is past the opening), it digs a well by its town hall, whose
// reach takes in the hall. After FiresForMore such fires it also digs one by the wooden building of its (timber or
// thatch) nearest its hall that no well of its own reaches, MostWells in all. One at a time; the hall's well as soon as
// it can pay for it, the other only while it has three times the price in hand (see Rich). Hard lays them out like the
// rest of its town, and only while its town is calm. Classic never does.
public sealed partial class AiPlayer
{
    /// <summary>Wells it keeps at most.</summary>
    public const int MostWells = 2;
    /// <summary>Fires near its town it has seen before it digs a well by a wooden building too, not just its town hall.</summary>
    public const int FiresForMore = 2;
    /// <summary>A fire burning within this many columns of its town hall's middle counts as one near its town.</summary>
    public const int FireWatch = 40;
    /// <summary>Columns out from a building's side in which it looks for room for its well.</summary>
    public const int WellRoom = 4;

    private int _fires;
    private bool _fireNear;

    /// <summary>Fires it has seen near its town (counted as each one begins).</summary>
    public int FiresSeen => _fires;

    /// <summary>Wells it has laid out.</summary>
    public int WellsLaid { get; private set; }

    /// <summary>Counts the fires near its town hall as they begin (called on every look at its economy).</summary>
    private void WatchFires(Simulation sim, Building hall)
    {
        bool near = false;
        if (sim.Fire.Count > 0)
        {
            var (hx, hz) = Middle(hall);
            long r2 = (long)FireWatch * FireWatch;
            foreach (var (x, _, z) in sim.Fire.All())
                if (Dist2(x, z, hx, hz) <= r2)
                {
                    near = true;
                    break;
                }
        }
        if (near && !_fireNear) _fires++;
        _fireNear = near;
    }

    /// <summary>The smart levels: wells by its town hall and a wooden building after fires near its town (see the top of this file).</summary>
    private void Wells(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        WatchFires(sim, hall);
        if (!Smart || !calm || _fires == 0 || !hall.Active) return;
        var def = WellDef(sim);
        if (def == null) return;
        var wells = new List<Building>();
        bool barracks = false;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player) continue;
            if (b.Def.Douse > 0)
            {
                if (!b.Active) return; // one is on its way
                wells.Add(b);
            }
            else if (IsBarracks(sim, b.Def) && b.Active) barracks = true;
        }
        if (!barracks || wells.Count >= MostWells) return;
        Building? target = null;
        if (!Watered(wells, hall)) target = hall;
        else if (_fires >= FiresForMore)
        {
            var (hx, hz) = Middle(hall);
            long bestD = long.MaxValue;
            foreach (var b in sim.Buildings.All)
            {
                if (b.Owner != Player || !b.Active || !Wooden(b) || Watered(wells, b)) continue;
                var (mx, mz) = Middle(b);
                long d = Dist2(mx, mz, hx, hz);
                if (d >= bestD) continue;
                bestD = d;
                target = b;
            }
        }
        if (target == null) return;
        if (target == hall ? !Affordable(sim, def.Cost) : !Rich(sim, def.Cost)) return;
        var at = Middle(target);
        int radius = Math.Max(target.Def.SizeX, target.Def.SizeZ) / 2 + WellRoom;
        long reach2 = (long)def.Douse * def.Douse;
        int x, z;
        bool found = Hard
            ? Room(sim, def, at, radius, out x, out z)
            : sim.Automation.FindRoom(Player, def, at.X, at.Z, radius, out x, out z, (bx, bz) => SafeGround(sim, def, bx, bz));
        if (!found || Dist2(x + def.SizeX / 2, z + def.SizeZ / 2, at.X, at.Z) > reach2) return;
        issue(new BuildCommand(Player, Array.Empty<int>(), def.Id, x, z));
        if (Hard) Spend(def.Cost);
        WellsLaid++;
        Note(sim, target == hall
            ? $"digs a well by its town hall at {x},{z} after a fire near its town"
            : $"digs a well by its {target.Def.Name.ToLowerInvariant()} at {x},{z}");
    }

    /// <summary>True for a building of its with timber or thatch in its walls or roof, so fire scorches it (not a well or a stretch of wall).</summary>
    private static bool Wooden(Building b) =>
        b.Def.Douse == 0 && !b.Def.IsWall && b.Def.Kind is not (BuildingKind.Light or BuildingKind.Bridge)
        && (FireSystem.Flammable(b.Def.Wall) || FireSystem.Flammable(b.Def.Roof));

    /// <summary>True if one of the wells reaches the building's middle.</summary>
    private static bool Watered(List<Building> wells, Building b)
    {
        var (mx, mz) = Middle(b);
        foreach (var w in wells)
        {
            var (wx, wz) = Middle(w);
            if (Dist2(wx, wz, mx, mz) <= (long)w.Def.Douse * w.Def.Douse) return true;
        }
        return false;
    }

    /// <summary>The well its faction builds, if it may build one, or null.</summary>
    private BuildingDef? WellDef(Simulation sim)
    {
        var faction = sim.FactionOf(Player);
        foreach (var everyone in sim.Content.Buildings)
        {
            var d = faction.Own(everyone);
            if (d.Douse > 0 && d.UpgradeOf == null && sim.Economy.Unlocked(Player, d)) return d;
        }
        return null;
    }
}
