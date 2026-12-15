using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>
/// The Landfall start (the design doc's first phase, issue #392), with <see cref="Simulation.Landfall"/> on: every side that
/// comes by sea starts with its starting units aboard ships out at sea off its coast, and its first town hall laid out as a
/// free building site, its camp, at its start. The ships sail in on their own and put everyone ashore at the shore nearest
/// the start; the workers set to building the camp, and the others walk up to where they would have stood at the usual
/// start. Until the camp is finished, a side whose camp site still stands is in the match (see <see cref="MatchSystem"/>).
/// Natives (<see cref="FactionDef.Native"/>, Clan Kage) start as usual. A start with no sea a ship can reach near it has
/// its units stand by the camp as usual.
/// </summary>
public sealed class LandfallSystem
{
    /// <summary>How far (columns, square) from a start its ships look for water to come in by.</summary>
    public const int SeaSearch = 96;
    /// <summary>Water reachable by ship from the landing spot that counts as open water: no pond or puddle (columns).</summary>
    public const int OpenWater = 300;
    /// <summary>How far out the ships start, by water from the landing spot (10 a straight step, so 40 columns).</summary>
    public const int SailIn = 400;
    /// <summary>Columns at least between the ships at the start, so they do not start on top of each other.</summary>
    public const int ShipSpacing = 4;

    private readonly Simulation _sim;
    // Each player's camp (a building id; 0 for none).
    private readonly int[] _camp = new int[Simulation.WildPlayer];
    // The landing party still to be set to work once ashore: unit id, and where it walks to (a soldier's usual start spot).
    private readonly List<(int Id, int X, int Z)> _party = new();

    public LandfallSystem(Simulation sim)
    {
        _sim = sim;
    }

    /// <summary>True if the player comes by sea with Landfall on (their faction is not native).</summary>
    public bool Lands(int player) =>
        _sim.Landfall && (uint)player < Simulation.WildPlayer && !_sim.FactionOf(player).Native;

    /// <summary>The player's camp: their first town hall, while it is still being built; null once it is finished or gone.</summary>
    public Building? Camp(int player)
    {
        if ((uint)player >= Simulation.WildPlayer || _camp[player] == 0) return null;
        var b = _sim.Buildings.Get(_camp[player]);
        return b != null && b.Owner == player && b.State == BuildingState.Site ? b : null;
    }

    /// <summary>The landing party still aboard or not yet set to work.</summary>
    public int PartyLeft => _party.Count;

    /// <summary>
    /// Match setup: the player's town hall as a free site (their camp) centred on the start, holding the starting goods,
    /// which can be used once it is finished. Null if it does not fit.
    /// </summary>
    internal Building? PlaceCamp(StartArea start, BuildingDef hall)
    {
        var b = _sim.Economy.PlaceFreeSite(start.Player, hall, start.X - hall.SizeX / 2, start.Z - hall.SizeZ / 2);
        if (b == null) return null;
        foreach (var g in EconomySystem.StartingGoods) b.Stock[(int)g.Good] += g.Amount;
        _camp[start.Player] = b.Id;
        return b;
    }

    /// <summary>
    /// Match setup: the player's starting units (<paramref name="defs"/>, in turn, <paramref name="count"/> of them) aboard
    /// their ships out at sea off the start, which sail in to the shore nearest it. Each unit is given the spot it would
    /// have stood on at the usual start (<paramref name="spots"/>, in order). Null, with nothing spawned, if there is no
    /// open water a ship can reach near the start.
    /// </summary>
    internal List<int>? Arrive(StartArea start, IReadOnlyList<UnitDef> defs, int count, IReadOnlyList<(int X, int Z)> spots)
    {
        if (count <= 0 || spots.Count == 0) return null;
        var boats = _sim.Boats;
        var ship = _sim.FactionOf(start.Player).Own(_sim.Content.Unit("ship"));
        if (ship.Seats <= 0) return null;
        if (!Shore(start, out int wx, out int wz, out int landX, out int landZ)) return null;
        var dist = boats.WaysTo(wx, wz);
        if (dist == null) return null;
        // Where the ships start: the water within SailIn of the landing spot furthest from the start, a few columns apart.
        int sx = _sim.World.SizeX;
        var spotsAtSea = new List<(long Far, int C)>();
        for (int c = 0; c < dist.Length; c++)
        {
            if (dist[c] < 0 || dist[c] > SailIn) continue;
            int x = c % sx, z = c / sx;
            long far = (long)(x - start.X) * (x - start.X) + (long)(z - start.Z) * (z - start.Z);
            spotsAtSea.Add((-far, c));
        }
        spotsAtSea.Sort();
        int ships = (count + ship.Seats - 1) / ship.Seats;
        var at = new List<(int X, int Z)>();
        foreach (var (_, c) in spotsAtSea)
        {
            int x = c % sx, z = c / sx;
            bool clear = true;
            foreach (var (ax, az) in at) clear &= Math.Max(Math.Abs(ax - x), Math.Abs(az - z)) >= ShipSpacing;
            if (!clear) continue;
            at.Add((x, z));
            if (at.Count == ships) break;
        }
        if (at.Count == 0) return null;

        var u = _sim.Units;
        var ids = new List<int>();
        int k = 0;
        foreach (var (x, z) in at)
        {
            int boat = _sim.SpawnUnit(start.Player, ship.Id, x, z);
            if (boat < 0) continue;
            int bi = u.IndexOf(boat);
            int y = u.Y[bi];
            for (int seat = 0; seat < ship.Seats && k < count; seat++, k++)
            {
                var spot = spots[k % spots.Count];
                int id = _sim.SpawnUnit(start.Player, defs[k % defs.Count].Id, x, z, y);
                if (id < 0) continue;
                u.Aboard[u.IndexOf(id)] = boat;
                _party.Add((id, spot.X, spot.Z));
                ids.Add(id);
            }
            boats.Land(bi, landX, landZ);
        }
        return ids;
    }

    /// <summary>
    /// The open water nearest the start a ship can come in by (wx, wz), and the land beside it nearest the start
    /// (landX, landZ). False if there is none within <see cref="SeaSearch"/> columns.
    /// </summary>
    private bool Shore(StartArea start, out int wx, out int wz, out int landX, out int landZ)
    {
        wx = wz = landX = landZ = -1;
        var boats = _sim.Boats;
        var world = _sim.World;
        for (int r = 1; r <= SeaSearch; r++)
        {
            // The ring r out, nearest the start first (then in a fixed order): the first with open water and land beside it.
            long best = long.MaxValue;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                int x = start.X + dx, z = start.Z + dz;
                if (!world.InBounds(x, 0, z) || !boats.Navigable(x, z)) continue;
                long d = (long)dx * dx + (long)dz * dz;
                if (d >= best) continue;
                if (!boats.Ashore(x, z, start.X, start.Z, out int ax, out int az, out _)) continue;
                if (!Open(x, z)) continue;
                (best, wx, wz, landX, landZ) = (d, x, z, ax, az);
            }
            if (wx >= 0) return true;
        }
        return false;
    }

    // True if at least OpenWater columns can be sailed to from water column (x, z).
    private bool Open(int x, int z)
    {
        var dist = _sim.Boats.WaysTo(x, z);
        if (dist == null) return false;
        int n = 0;
        foreach (int d in dist)
            if (d >= 0 && ++n >= OpenWater) return true;
        return false;
    }

    /// <summary>
    /// Each tick, after the ships: those of the landing party put ashore are set to work: workers build their camp (while
    /// it is still a site), the others walk to their spot by it.
    /// </summary>
    public void Step()
    {
        if (_party.Count == 0) return;
        var u = _sim.Units;
        for (int k = 0; k < _party.Count; k++)
        {
            var (id, x, z) = _party[k];
            int i = u.IndexOf(id);
            if (i >= 0 && u.Aboard[i] != 0) continue;
            _party.RemoveAt(k--);
            if (i < 0 || u.Order[i] != UnitOrder.Idle || u.Job[i] != UnitJob.None) continue;
            var camp = Camp(u.Owner[i]);
            if (camp != null && _sim.Content.Units[u.Def[i]].Role == UnitRole.Worker)
            {
                _sim.Economy.SendToBuild(i, camp);
                continue;
            }
            int y = Walk.GroundLevel(_sim.World, x, z);
            if (y >= 0) _sim.SendUnit(i, x, z, y);
        }
    }

    public ulong ComputeHash()
    {
        ulong h = 0x84222325CBF29CE4UL;
        for (int p = 0; p < _camp.Length; p++)
            h = (h ^ (ulong)_camp[p] << (p % 8 * 4)) * 0x100000001B3UL;
        foreach (var (id, x, z) in _party)
            h = (h ^ (ulong)id ^ (ulong)x << 20 ^ (ulong)z << 40) * 0x100000001B3UL;
        return h;
    }
}
