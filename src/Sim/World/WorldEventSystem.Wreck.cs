using System;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

// A treasure wreck (WorldEventKind.Wreck): a galleon founders out at sea, its hoard in the hold. It needs a player with a
// finished dock to come at all (nobody else could reach it).
//
// - Where: open sea (every column within 2 water at one level, see EconomySystem.OpenWater) that a deep-draft ship reaches
//   from the sea off the map's west edge, so not the river, a coast channel or a lake; at least WreckEdge columns from the map's edge and BuildingGap from
//   any building; of those tried, the one nearest equally far from every player's town hall (see FairSpot). The sea joins
//   every coast, so every side with a dock can sail there.
// - Hauling: every HaulTicks while it is on, each player's boat with a deck (seats) lying within its radius, not held fast
//   by grapples, hauls up the event's count of goods (the hoard's goods in the order listed) into its owner's storage
//   nearest the wreck. Nobody hauls while a warship that is hostile to them (a pirate sloop too) lies within ContestReach
//   of the wreck: it has to be driven off or sunk first, so the fleets fight over it.
// - Over once the hold is empty, or when its time is up (what is left sinks for good).
public sealed partial class WorldEventSystem
{
    /// <summary>Ticks between hauls at a wreck: 3 seconds.</summary>
    public const int HaulTicks = 3 * Tps;
    /// <summary>Columns round a wreck within which a hostile warship stops a side's boats hauling.</summary>
    public const int ContestReach = 10;
    /// <summary>Nearest a wreck lies to the map's edge (columns).</summary>
    public const int WreckEdge = 12;

    /// <summary>The wreck announced or on now, or null.</summary>
    public WorldEvent? Wreck => Current is { Def.Kind: WorldEventKind.Wreck } e ? e : null;

    private WorldEvent? SinkWreck(WorldEventDef def, int warn)
    {
        if (!AnyDock()) return null;
        // The open sea: the water a deep-draft ship reaches from the sea off the map's west edge (the sea runs all round the
        // land and joins every coast), so no lake or wide reach of river.
        _sea = null;
        var w = _sim.World;
        for (int x0 = 0; x0 < w.SizeX / 4 && _sea == null; x0++)
            if (_sim.Boats.Navigable(x0, w.SizeZ / 2)) _sea = _sim.Boats.WaysTo(x0, w.SizeZ / 2, deep: true);
        if (_sea == null) return null;
        var (found, x, y, z) = FairSpot(0x5EAB0A7UL, WreckFits, afloat: true);
        _sea = null;
        if (!found) return null;
        long t = _sim.Tick;
        var stock = new int[def.Lode.Length];
        for (int k = 0; k < stock.Length; k++) stock[k] = def.Lode[k].Amount;
        return new WorldEvent
        {
            Index = _past.Count, Def = def, Tick = t, StartsAt = t + warn, EndsAt = t + warn + def.Ticks,
            X = x, Y = y, Z = z, Stock = stock, Left = Sum(stock),
        };
    }

    // True if a player has a finished building that builds boats (a dock).
    private bool AnyDock()
    {
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Active || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            foreach (string id in b.Def.Trains)
                if (_sim.Content.TryGetUnit(id, out var d) && d.IsBoat) return true;
        }
        return false;
    }

    // The open sea while a wreck is placed (see SinkWreck): ways by water for a deep-draft ship from the west sea.
    private Rts.Sim.Units.Ways? _sea;

    private bool WreckFits(int x, int z)
    {
        var w = _sim.World;
        if (x < WreckEdge || z < WreckEdge || x >= w.SizeX - WreckEdge || z >= w.SizeZ - WreckEdge) return false;
        if (_sea == null || _sea[z * w.SizeX + x] < 0 || !_sim.Economy.OpenWater(x, z) || _sim.Boats.River(x, z)) return false;
        foreach (var b in _sim.Buildings.All)
            if (b.ColumnDistance(x, z) < BuildingGap) return false;
        foreach (var town in _sim.Cities.Towns)
            if (town.ColumnDistance(x, z) < BuildingGap) return false;
        return true;
    }

    // Every HaulTicks: the boats with a deck at the wreck haul its hoard up, side by side unless a hostile warship is near.
    private void Haul(WorldEvent e)
    {
        var u = _sim.Units;
        var content = _sim.Content;
        long reach2 = (long)e.Def.Radius * e.Def.Radius, contest2 = (long)ContestReach * ContestReach;
        // The warships near it (by owner bits), and the boats lying at it.
        ulong warships = 0;
        int hauling = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0) continue;
            var def = content.Units[u.Def[i]];
            if (!def.IsBoat) continue;
            long dx = u.X[i].FloorToInt() - e.X, dz = u.Z[i].FloorToInt() - e.Z, d2 = dx * dx + dz * dz;
            if (d2 > contest2) continue;
            int p = u.Owner[i];
            if (BoatSystem.Warship(def) && (uint)p < 64) warships |= 1UL << p;
        }
        for (int i = 0; i < u.Count && Sum(e.Stock) > 0; i++)
        {
            int p = u.Owner[i];
            if (u.Hp[i] <= 0 || p < 0 || p >= Simulation.WildPlayer) continue;
            var def = content.Units[u.Def[i]];
            if (!def.IsBoat || def.Seats <= 0 || _sim.Boats.Held(i)) continue;
            long dx = u.X[i].FloorToInt() - e.X, dz = u.Z[i].FloorToInt() - e.Z;
            if (dx * dx + dz * dz > reach2) continue;
            if (Contested(p, warships)) continue;
            if (_sim.Economy.NearestStorage(p, e.X, e.Z) is not { } store) continue;
            int left = e.Def.Count;
            for (int k = 0; k < e.Stock.Length && left > 0; k++)
            {
                int n = Math.Min(left, e.Stock[k]);
                if (n <= 0) continue;
                e.Stock[k] -= n;
                store.Stock[(int)e.Def.Lode[k].Good] += n;
                e.Salvaged[p] += n;
                left -= n;
            }
            hauling |= 1 << p;
        }
        e.Hauling = hauling;
        e.Left = Sum(e.Stock);
    }

    // True if a warship hostile to player p lies near the wreck (the warships' owners as bits).
    private bool Contested(int p, ulong warships)
    {
        for (int q = 0; q < 64 && warships >> q != 0; q++)
            if ((warships >> q & 1) != 0 && q != p && _sim.Truces.Hostile(p, q)) return true;
        return false;
    }

    /// <summary>True if a warship hostile to the player lies within <see cref="ContestReach"/> of the wreck on now.</summary>
    public bool WreckContested(int player)
    {
        if (Wreck is not { On: true } e) return false;
        var u = _sim.Units;
        long contest2 = (long)ContestReach * ContestReach;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Owner[i] == player || !BoatSystem.Warship(_sim.Content.Units[u.Def[i]])) continue;
            long dx = u.X[i].FloorToInt() - e.X, dz = u.Z[i].FloorToInt() - e.Z;
            if (dx * dx + dz * dz <= contest2 && _sim.Truces.Hostile(player, u.Owner[i])) return true;
        }
        return false;
    }
}
