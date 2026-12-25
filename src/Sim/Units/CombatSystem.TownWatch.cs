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
        // The governor raised the alarm (AutomationSystem.TownDefence.cs): it gathers on the side the enemy comes from.
        if (hall.AlarmUntil > _sim.Tick && Rally(i, hall)) return;
        // The hue and cry (MonsterSystem.Skinchangers.cs): mischief was done in the town, and it searches round where.
        if (hall.SearchUntil > _sim.Tick && Search(i, hall)) return;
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

    /// <summary>How far (columns) from where mischief was done the town guard spreads out to search for whoever did it.</summary>
    public const int SearchSpread = 3;

    /// <summary>
    /// Town guard i of <paramref name="hall"/> during the hue and cry: it walks to (or holds) its own point on a ring
    /// <see cref="SearchSpread"/> columns round where the mischief was done (each guard's by its id), so the guard spreads
    /// over the spot and looks over everyone there. False if there is no ground to stand on there.
    /// </summary>
    private bool Search(int i, Building hall)
    {
        var u = U;
        var (sx, sz) = RoundSteps[(int)((uint)u.Id[i] % RoundPoints)];
        int x = hall.SearchX + sx * SearchSpread, z = hall.SearchZ + sz * SearchSpread;
        if (!World.InBounds(x, 0, z)) return false;
        if (u.Order[i] == UnitOrder.Move && Math.Max(Math.Abs(u.OrderX[i] - x), Math.Abs(u.OrderZ[i] - z)) <= 1) return true;
        if (Math.Max(Math.Abs(u.X[i].FloorToInt() - x), Math.Abs(u.Z[i].FloorToInt() - z)) <= 2) return true;
        int y = Walk.NearestStandLevel(World, x, z, u.Y[i], 6);
        if (y < 0) return false;
        _sim.SendUnit(i, x, z, y);
        u.ArriveRadius[i] = GuardArrive;
        return true;
    }

    /// <summary>
    /// Town guard i of <paramref name="hall"/> while the governor's alarm is up: an archer climbs a tower with room if it
    /// stands still; otherwise it walks to (or holds) the point of the ring of rounds on the side of the town facing the
    /// alarm, and goes on with its rounds from there once the alarm is over. False if there is no such point.
    /// </summary>
    private bool Rally(int i, Building hall)
    {
        var u = U;
        if (u.Order[i] != UnitOrder.Move && _sim.Economy.PostTownGuard(i, hall, TownReach)) return true;
        int dx = hall.AlarmX - (hall.X + hall.Def.SizeX / 2), dz = hall.AlarmZ - (hall.Z + hall.Def.SizeZ / 2);
        int sx = 2 * Math.Abs(dx) >= Math.Abs(dz) ? Math.Sign(dx) : 0;
        int sz = 2 * Math.Abs(dz) >= Math.Abs(dx) ? Math.Sign(dz) : 0;
        int k = Array.IndexOf(RoundSteps, (sx, sz));
        if (k < 0 || !RoundSpot(hall, k, out int x, out int z, out int y)) return false;
        u.PatrolState[i] = k + 1;
        if (u.Order[i] == UnitOrder.Move && Math.Max(Math.Abs(u.OrderX[i] - x), Math.Abs(u.OrderZ[i] - z)) <= 1) return true;
        if (Math.Max(Math.Abs(u.X[i].FloorToInt() - x), Math.Abs(u.Z[i].FloorToInt() - z)) <= 2) return true;
        _sim.SendUnit(i, x, z, y);
        u.ArriveRadius[i] = GuardArrive;
        return true;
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
