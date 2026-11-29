using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.AI;

// Lightning rods (see World.LightningSystem), at the smart levels (Easy and up). With day, night and weather on, once
// it has lived through a storm and has a finished barracks (its town is past the opening), it puts up a lightning rod
// by its town hall, whose reach takes in the hall. Storms come again, so after StormsForMore of them it also puts rods
// by its tall buildings (TallFrom levels or more: towers, a keep, a great work) that no rod of its own reaches yet,
// MostRods in all. One at a time; the hall's rod as soon as it can pay for it, the others only while it has three
// times the price in hand (see Rich), so the stone and iron go to soldiers and walls first. Hard lays them out like the
// rest of its town, and only while its town is calm. Without weather there are no storms, so it builds none; Classic
// never does.
public sealed partial class AiPlayer
{
    /// <summary>Lightning rods it keeps at most.</summary>
    public const int MostRods = 3;
    /// <summary>Storms it has lived through before it puts rods by its tall buildings too, not just its town hall.</summary>
    public const int StormsForMore = 2;
    /// <summary>A building at least this many levels high draws lightning, so it wants a rod's reach over it.</summary>
    public const int TallFrom = 6;
    /// <summary>Columns out from a building's side in which it looks for room for its rod.</summary>
    public const int RodRoom = 4;

    private int _storms;
    private bool _inStorm;

    /// <summary>Storms it has lived through (counted as each one begins).</summary>
    public int StormsSeen => _storms;

    /// <summary>Counts the storms as they begin (called on every look at its economy).</summary>
    private void WatchStorms(Simulation sim)
    {
        bool storm = sim.DayNight && sim.Conditions.Weather == Weather.Storm;
        if (storm && !_inStorm) _storms++;
        _inStorm = storm;
    }

    /// <summary>The smart levels: lightning rods over its town hall and tall buildings (see the top of this file).</summary>
    private void Rods(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        WatchStorms(sim);
        if (!Smart || !calm || !sim.DayNight || _storms == 0 || !hall.Active) return;
        var def = RodDef(sim);
        if (def == null) return;
        var rods = new List<Building>();
        bool barracks = false;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player) continue;
            if (b.Def.Rod > 0)
            {
                if (!b.Active) return; // one is on its way
                rods.Add(b);
            }
            else if (IsBarracks(sim, b.Def) && b.Active) barracks = true;
        }
        if (!barracks || rods.Count >= MostRods) return;
        Building? target = null;
        if (!Covered(rods, hall)) target = hall;
        else if (_storms >= StormsForMore)
            foreach (var b in sim.Buildings.All)
                if (b.Owner == Player && b.Active && Draws(b) && !Covered(rods, b))
                {
                    target = b;
                    break;
                }
        if (target == null) return;
        if (target == hall ? !Affordable(sim, def.Cost) : !Rich(sim, def.Cost)) return;
        var at = Middle(target);
        int radius = Math.Max(target.Def.SizeX, target.Def.SizeZ) / 2 + RodRoom;
        long reach2 = (long)def.Rod * def.Rod;
        int x, z;
        bool found = Hard
            ? Room(sim, def, at, radius, out x, out z)
            : sim.Automation.FindRoom(Player, def, at.X, at.Z, radius, out x, out z, (bx, bz) => SafeGround(sim, def, bx, bz));
        if (!found || Dist2(x, z, at.X, at.Z) > reach2) return;
        issue(new BuildCommand(Player, Array.Empty<int>(), def.Id, x, z));
        if (Hard) Spend(def.Cost);
        RodsLaid++;
        Note(sim, target == hall
            ? $"puts up a lightning rod by its town hall at {x},{z} after {_storms} storm{(_storms == 1 ? "" : "s")}"
            : $"puts up a lightning rod by its {target.Def.Name.ToLowerInvariant()} at {x},{z}");
    }

    /// <summary>Lightning rod sites it has laid out.</summary>
    public int RodsLaid { get; private set; }

    /// <summary>True for a building of its that stands tall enough to draw lightning (not a rod or a stretch of wall).</summary>
    private static bool Draws(Building b) =>
        b.Def.WallHeight >= TallFrom && b.Def.Rod == 0 && !b.Def.IsWall && b.Def.Kind is not (BuildingKind.Light or BuildingKind.Bridge);

    /// <summary>True if one of the rods reaches the building's middle.</summary>
    private static bool Covered(List<Building> rods, Building b)
    {
        var (mx, mz) = Middle(b);
        foreach (var r in rods)
            if (Dist2(r.X, r.Z, mx, mz) <= (long)r.Def.Rod * r.Def.Rod) return true;
        return false;
    }

    /// <summary>The lightning rod its faction builds, if it may build one, or null.</summary>
    private BuildingDef? RodDef(Simulation sim)
    {
        var faction = sim.FactionOf(Player);
        foreach (var everyone in sim.Content.Buildings)
        {
            var d = faction.Own(everyone);
            if (d.Rod > 0 && d.UpgradeOf == null && sim.Economy.Unlocked(Player, d)) return d;
        }
        return null;
    }
}
