using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The town guard's watch (issue #316): soldiers handed to a governor (a guard order on a governed town hall, see
/// <see cref="TownGuard"/>) do not stand about the hall in a group while the town is quiet. Those that shoot are
/// posted on the towers in the town (within <see cref="TownReach"/> columns of the hall), as a post order would put
/// them there, and hold them; the rest, and the archers the towers have no room for, walk rounds of the town: a ring
/// of <see cref="RoundPoints"/> points <see cref="RoundOut"/> columns out from the hall's sides, each guard starting
/// at its own point and going on to the next round the ring, so the town guard spreads round the town. An archer
/// on its rounds looks for a free post at each point it reaches. They still answer raids as before: an enemy in
/// the town draws the walkers off their rounds, and those on a tower shoot what comes within their reach.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>How far (columns) out from the sides of its hall the town guard walks its rounds.</summary>
    public const int RoundOut = 8;

    /// <summary>How many points the ring of the town guard's rounds has: its corners and the middles of its sides.</summary>
    public const int RoundPoints = 8;

    /// <summary>The ring's points in order round it (clockwise seen from above): steps of -1, 0 or 1 from the hall's middle.</summary>
    private static readonly (int X, int Z)[] RoundSteps =
        { (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1) };

    /// <summary>
    /// Town guard i of the governed <paramref name="hall"/>, with nothing to fight: it holds a tower of the town
    /// it is on, climbs one that has room if it shoots, or walks on with its rounds. Its point on the ring is
    /// kept in <see cref="UnitStore.PatrolState"/> (0 before its first, else the point plus one).
    /// </summary>
    private void KeepWatch(int i, Building hall)
    {
        var u = U;
        // Up on a tower of the town: it holds it.
        if (_sim.Economy.WallUnder(i) is { } on && on.Def.IsTower && on.Owner == u.Owner[i]
            && hall.ColumnDistance(on.X + on.Def.SizeX / 2, on.Z + on.Def.SizeZ / 2) <= TownReach) return;
        // On its way somewhere: it goes on.
        if (u.Order[i] == UnitOrder.Move) return;
        // At a point of its rounds (or before its first): an archer climbs a tower with room, else on to the next point.
        if (_sim.Economy.PostTownGuard(i, hall, TownReach)) return;
        int at = u.PatrolState[i];
        int next = at == 0 ? (int)((uint)u.Id[i] % RoundPoints) : at % RoundPoints;
        for (int k = 0; k < RoundPoints; k++, next = (next + 1) % RoundPoints)
        {
            if (!RoundSpot(hall, next, out int x, out int z, out int y)) continue;
            u.PatrolState[i] = next + 1;
            _sim.SendUnit(i, x, z, y);
            u.ArriveRadius[i] = GuardArrive;
            return;
        }
    }

    /// <summary>
    /// Point <paramref name="k"/> of the ring of the hall's rounds: open ground (no building on it) a unit can
    /// stand on, at the point or the nearest such column within 2 of it. False if there is none.
    /// </summary>
    private bool RoundSpot(Building hall, int k, out int x, out int z, out int y)
    {
        var (sx, sz) = RoundSteps[k];
        int cx = sx < 0 ? hall.X - RoundOut : sx > 0 ? hall.MaxX + RoundOut : hall.X + hall.Def.SizeX / 2;
        int cz = sz < 0 ? hall.Z - RoundOut : sz > 0 ? hall.MaxZ + RoundOut : hall.Z + hall.Def.SizeZ / 2;
        for (int r = 0; r <= 2; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            x = cx + dx;
            z = cz + dz;
            if (!World.InBounds(x, 0, z) || Buildings.AtColumn(x, z) != null) continue;
            y = Walk.NearestStandLevel(World, x, z, hall.Y, 4);
            if (y >= 0) return true;
        }
        x = z = y = -1;
        return false;
    }
}
