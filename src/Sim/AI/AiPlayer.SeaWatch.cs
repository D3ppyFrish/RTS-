using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Warships on sea watch at the smart levels (see Units/BoatSystem.Watch.cs and BoatSystem.Fleet.cs): the computer player's
// warships fight by the same fleet automation a player's do.
//
// Warships: from Normal up, once it has seen a rival's dock or an enemy boat (pirates too), its docks keep WarshipsWanted
// warships that are not bombard ships (schooners).
//
// Their duty, every WatchLookTicks: while a ferry is under way its warships escort the ferry's lead ship. Otherwise, while a
// treasure wreck is announced or on, they all hold it (a blockade at the wreck: they haul its hoard while no enemy warship
// is near, and fight off those that come), and its docks keep warships for it even with no rival met at sea yet. Otherwise
// Hard blockades the rival dock it knows nearest its own, and the rest blockade the water off their own dock (holding it
// against raiders and pirates, out to the blockade's range). Bombard ships at home and not out with a wave are put on
// the same watch off their own dock, and left to it: on watch they pull back to be mended by themselves.
public sealed partial class AiPlayer
{
    /// <summary>Warships (not bombard ships) its docks keep from Normal up once it has met rivals at sea.</summary>
    public const int WarshipsWanted = 2;
    /// <summary>Ticks between its looks at its warships' duties.</summary>
    public const int WatchLookTicks = 5 * Tps;

    private long _watchLook;
    private bool _seaFoes;
    private int _boatsLost;

    /// <summary>True once it has met rivals at sea: a rival dock it knows, an enemy boat it saw, or a boat of its own lost.</summary>
    public bool SeaFoes => _seaFoes;

    // A warship that is not a bombard ship: a schooner, a taken pirate sloop.
    private static bool Cruiser(UnitDef def) => BoatSystem.Warship(def) && !Bombarder(def);

    private bool WantsWarships => Skilled && (_seaFoes || _wreckNear);
    // Set at each look at its warships: a treasure wreck announced or on (see WatchTheSea).
    private bool _wreckNear;

    /// <summary>Its units of the kind and those its docks are training.</summary>
    private int Count(Simulation sim, Func<UnitDef, bool> kind)
    {
        int n = Own(sim, kind).Count;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player || !Docks(sim, b.Def)) continue;
            foreach (int q in b.Queue)
                if (kind(sim.Content.Units[q])) n++;
        }
        return n;
    }

    // Once met, rivals at sea are not forgotten: a pirate sloop that sank a fishing boat by the dock and sailed off out of
    // sight is still out there (looked at only every SeaLookTicks, it was seldom in sight at the look, and the docks went on
    // building fishing boats for it to sink). Its own boats sunk count too (see BoatSunk).
    private void LookForSeaFoes(Simulation sim)
    {
        if (_seaFoes) return;
        if (_boatsLost > 0 || RivalDock(sim, 0, 0) != null) { _seaFoes = true; return; }
        var u = sim.Units;
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Hp[j] <= 0 || !sim.Content.Units[u.Def[j]].IsBoat || !sim.Truces.Hostile(Player, u.Owner[j])) continue;
            if (!sim.Vision.SeesUnit(Player, j)) continue;
            _seaFoes = true;
            return;
        }
    }

    /// <summary>The rival dock it knows nearest (x, z), or null.</summary>
    private Building? RivalDock(Simulation sim, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var k in _known.Values)
        {
            if (!Rival(k.Owner) || sim.Buildings.Get(k.Id) is not { } b || b.Owner != k.Owner || b.Planned || !Docks(sim, b.Def)) continue;
            long d = Dist2(k.X, k.Z, x, z);
            if (d >= bestD) continue;
            (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>The smart levels: its warships' sea watch (see the top of this file).</summary>
    private void WatchTheSea(Simulation sim, Building dock, Action<Command> issue)
    {
        if (sim.Tick < _watchLook) return;
        _watchLook = sim.Tick + WatchLookTicks;
        var u = sim.Units;
        var (hx, hz) = Middle(dock);
        var (gx, gz) = (hx, hz);
        if (Hard && RivalDock(sim, hx, hz) is { } rival) (gx, gz) = Middle(rival);
        // A treasure wreck announced or on: every warship but the ferry's escort goes to hold it (they haul while they lie
        // there with no enemy warship near, see WorldEventSystem.Wreck.cs); its docks build warships for it.
        var wreck = sim.Happenings.Wreck;
        _wreckNear = wreck != null;
        bool forWreck = wreck != null && sim.Boats.Navigable(wreck.X, wreck.Z);
        if (forWreck) (gx, gz) = (wreck!.X, wreck.Z);
        int lead = 0;
        if (_ferry != null)
            foreach (int id in _ferry.Ships)
                if (u.Exists(id)) { lead = id; break; }

        List<int>? escort = null, blockade = null, home = null;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Hp[i] <= 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (!BoatSystem.Warship(def)) continue;
            if (u.Id[i] == _marineShip) continue; // putting in for marines (AiPlayer.Marines.cs)
            var duty = sim.Boats.DutyOf(i);
            if (Bombarder(def))
            {
                // At home and not out with a wave: the watch off its own dock.
                if (duty != SeaDuty.None || u.Order[i] != UnitOrder.Idle || u.Combat[i] == CombatOrder.Attack) continue;
                if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz) > (long)(BoatSystem.UnloadReach + 4) * (BoatSystem.UnloadReach + 4)) continue;
                (home ??= new()).Add(u.Id[i]);
                continue;
            }
            if (lead != 0)
            {
                if (sim.Boats.EscortOf(i) != lead) (escort ??= new()).Add(u.Id[i]);
                continue;
            }
            if (duty == SeaDuty.Blockade && sim.Boats.WatchPost(i, out int ax, out int az, out _, out _)
                && Dist2(ax, az, gx, gz) <= (long)BoatSystem.FleetReach * BoatSystem.FleetReach * 2) continue;
            (blockade ??= new()).Add(u.Id[i]);
        }
        if (escort != null)
        {
            issue(new SeaWatchCommand(Player, escort.ToArray(), SeaDuty.Escort, Unit: lead));
            Note(sim, $"has {escort.Count} warships escort its ferry");
        }
        if (blockade != null)
        {
            issue(new SeaWatchCommand(Player, blockade.ToArray(), SeaDuty.Blockade, gx, gz));
            Note(sim, forWreck ? $"sends {blockade.Count} warships to hold the treasure wreck at {gx},{gz}"
                : (gx, gz) == (hx, hz) ? $"puts {blockade.Count} warships on watch off its dock" : $"sends {blockade.Count} warships to blockade a rival dock at {gx},{gz}");
        }
        if (home != null) issue(new SeaWatchCommand(Player, home.ToArray(), SeaDuty.Blockade, hx, hz));
    }
}
