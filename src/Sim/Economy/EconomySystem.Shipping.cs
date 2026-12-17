using System;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Schooners shipping goods (a boat with seats and a hold, <see cref="UnitDef.IsSchooner"/>; the small half of the
/// two-tier navy). Given a <see cref="ShipGoodsCommand"/>, a schooner plies between its home dock (the player's dock
/// nearest it by water when the order was given) and the dock the order names, on the <see cref="UnitJob.Ship"/> job:
///
/// <list type="bullet">
/// <item>At either dock's launch water it puts what it carries into its owner's storage nearest that dock, then takes
/// aboard, from that storage, the good the storage nearest the other dock is shortest of under its supply rules (less what
/// other schooners are already shipping there), as much as that storage can spare (<see cref="Spare"/>) up to its hold
/// (<see cref="UnitDef.Carry"/>), and sails it there.</item>
/// <item>With nothing to take, it still sails to the other dock if the storage there can spare something the storage by
/// this dock is short of, to fetch it; otherwise it waits and looks again.</item>
/// <item>With either dock gone or out of its reach by water, it stops, keeping what it carries.</item>
/// </list>
///
/// Goods go between the storage nearest each dock, like a fishing boat's catch. A schooner sunk with goods aboard loses
/// them, half to the boat that sank it if it has room (see <see cref="Units.CombatSystem"/>'s plunder at sea).
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>The player's schooners among the command's units start shipping goods to the dock it names.</summary>
    internal void Apply(ShipGoodsCommand c)
    {
        var to = Buildings.Get(c.Dock);
        if (to == null || to.Owner != c.PlayerId || !to.Active || !IsDock(to)) return;
        foreach (int i in OwnedUnits(c))
        {
            var def = Content.Units[U.Def[i]];
            if (!def.IsSchooner || DockDistance(i, to) < 0) continue;
            var home = NearestOtherDock(i, to);
            if (home == null) continue;
            int carry = U.CarryAmount[i];
            var good = U.Carry[i];
            StartJob(i, UnitJob.Ship, to.Id);
            U.JobStore[i] = home.Id;
            U.Carry[i] = good;
            U.CarryAmount[i] = carry;
            // It starts at home: unloading there first if it holds anything.
            SetPhase(i, JobPhase.ToWork);
        }
    }

    /// <summary>True if the building is a dock: one that launches boats.</summary>
    public bool IsDock(Building b) => Array.Exists(b.Def.Trains, id => Content.TryGetUnit(id, out var d) && d.IsBoat);

    // How far (by water, 10 a column) boat i is from the dock's launch water, or -1 if it cannot get there.
    private int DockDistance(int i, Building dock)
    {
        if (!dock.Active || !_sim.Boats.Launch(dock, out int lx, out int lz, out _)) return -1;
        var dist = _sim.Boats.WaysTo(lx, lz);
        int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
        if (dist == null || !World.InBounds(x, 0, z)) return -1;
        return dist[z * World.SizeX + x];
    }

    /// <summary>The owner's dock nearest boat i by water other than <paramref name="not"/>, or null if none is in reach.</summary>
    public Building? NearestOtherDock(int i, Building not)
    {
        Building? best = null;
        int bestD = int.MaxValue;
        foreach (var b in Buildings.All)
        {
            if (b == not || b.Owner != U.Owner[i] || !b.Active || !IsDock(b)) continue;
            int d = DockDistance(i, b);
            if (d < 0 || d >= bestD) continue;
            bestD = d;
            best = b;
        }
        return best;
    }

    /// <summary>The storage nearest the dock's middle that its owner has, or null.</summary>
    public Building? StorageByDock(Building dock) =>
        NearestStorage(dock.Owner, dock.X + dock.Def.SizeX / 2, dock.Z + dock.Def.SizeZ / 2);

    private void StepShip(int i)
    {
        var u = U;
        var to = Buildings.Get(u.JobTarget[i]);
        var home = Buildings.Get(u.JobStore[i]);
        if (to == null || home == null || to.Owner != u.Owner[i] || home.Owner != u.Owner[i] || !to.Active || !home.Active)
        {
            StopShipping(i);
            return;
        }
        // Where it is heading, and the other end.
        var (here, there) = u.Phase[i] == JobPhase.ToStore ? (to, home) : (home, to);
        switch (u.Phase[i])
        {
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) SetPhase(i, u.JobY[i] == 1 ? JobPhase.ToStore : JobPhase.ToWork);
                return;
            case JobPhase.ToWork:
            case JobPhase.ToStore:
                break;
            default:
                SetPhase(i, JobPhase.ToWork);
                return;
        }
        if (!_sim.Boats.Launch(here, out int lx, out int lz, out _)) { StopShipping(i); return; }
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        if (Math.Abs(x - lx) > 1 || Math.Abs(z - lz) > 1)
        {
            if (u.Order[i] != UnitOrder.Idle) return;
            if (u.JobRetry[i] == 0)
            {
                u.JobRetry[i] = 1;
                _sim.Boats.Steer(i, lx, lz);
            }
            else if (DockDistance(i, here) < 0) StopShipping(i);
            else u.JobRetry[i] = 0; // stopped short: on again
            return;
        }
        // At this dock: unload, load for the other end, and go.
        var store = StorageByDock(here);
        var far = StorageByDock(there);
        if (store == null || far == null || store == far)
        {
            WaitAt(i, here == to);
            return;
        }
        if (u.CarryAmount[i] > 0)
        {
            store.Stock[(int)u.Carry[i]] += u.CarryAmount[i];
            u.CarryAmount[i] = 0;
        }
        int cap = Content.Units[u.Def[i]].Carry;
        Good best = default;
        int bestShort = 0;
        foreach (var g in Goods.All)
        {
            int need = Short(far, g) - Shipping(far, g, i);
            if (need <= bestShort || Spare(store, g) == 0) continue;
            bestShort = need;
            best = g;
        }
        bool goEmpty = false;
        if (bestShort > 0)
        {
            int take = Math.Min(cap, Math.Min(bestShort, Spare(store, best)));
            store.Stock[(int)best] -= take;
            u.Carry[i] = best;
            u.CarryAmount[i] = take;
        }
        else
        {
            // Nothing for the other end: fetch from it what this end is short of, if it has some to spare.
            foreach (var g in Goods.All)
                if (Short(store, g) > 0 && Spare(far, g) > 0) { goEmpty = true; break; }
            if (!goEmpty)
            {
                WaitAt(i, here == to);
                return;
            }
        }
        SetPhase(i, here == to ? JobPhase.ToWork : JobPhase.ToStore);
    }

    // Waits at the dock it is at (at JobTarget when atTarget), then looks again from there.
    private void WaitAt(int i, bool atTarget)
    {
        Wait(i);
        U.JobY[i] = atTarget ? 1 : 0;
    }

    // Goods of a kind other schooners (not unit except) are carrying to storage building store's dock end.
    private int Shipping(Building store, Good good, int except)
    {
        var u = U;
        int n = 0;
        for (int k = 0; k < u.Count; k++)
        {
            if (k == except || u.Job[k] != UnitJob.Ship || u.CarryAmount[k] == 0 || u.Carry[k] != good) continue;
            var dock = Buildings.Get(u.Phase[k] == JobPhase.ToStore ? u.JobTarget[k] : u.JobStore[k]);
            if (dock != null && StorageByDock(dock) == store) n += u.CarryAmount[k];
        }
        return n;
    }

    // Stops shipping, keeping what it carries aboard.
    private void StopShipping(int i)
    {
        int carry = U.CarryAmount[i];
        var good = U.Carry[i];
        EndJob(i);
        U.Carry[i] = good;
        U.CarryAmount[i] = carry;
    }
}
