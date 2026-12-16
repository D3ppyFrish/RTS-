using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Siege towers (<see cref="UnitDef.SiegeTower"/>): a tall timber tower on wheels, built at a siege workshop. Pushed up
/// beside a wall, a tower or a cliff 2 to <see cref="Walk.MaxLadder"/> levels high and left standing there, it lowers
/// its bridge onto the top after <see cref="TowerDeployTicks"/>: a <see cref="Ladder"/> whose rungs fill the tower's
/// own column (see <see cref="Ladder.Tower"/>), so units at its foot climb through it onto the top, and anyone up there
/// climbs down it, the enemy too. Unlike a ladder it costs no wood and no builders, and an enemy holding the top
/// cannot throw it down: it stays until the tower moves on (the bridge comes up at once), the tower is destroyed, or
/// the top it rests on, or the ground under it, is gone (as for any ladder, see <see cref="StepLadders"/>).
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>Ticks a siege tower stands still beside a face before its bridge is down.</summary>
    public const int TowerDeployTicks = 3 * Tps;

    // Siege towers standing still beside a face, bridge not yet down: unit id → ticks so far. Sorted, for the hash.
    private readonly SortedDictionary<int, int> _towerDeploy = new();

    /// <summary>The bridge of the siege tower with unit id <paramref name="unitId"/>, or null while it is not down.</summary>
    public Ladder? TowerLadder(int unitId)
    {
        if (unitId == 0) return null;
        foreach (var l in _ladders)
            if (l.Tower == unitId) return l;
        return null;
    }

    /// <summary>How far (ticks) the siege tower with this id is through lowering its bridge, or 0 if it is not.</summary>
    public int TowerDeploying(int unitId) => _towerDeploy.TryGetValue(unitId, out int t) ? t : 0;

    /// <summary>
    /// The face a siege tower standing at level <paramref name="y"/> in column (x, z) lowers its bridge onto: of the four
    /// columns beside it (never a diagonal), the one with the highest top a ladder could be raised against from there
    /// (see <see cref="PlanLadder"/>), the first in the order east, west, south, north on a tie. False if none.
    /// </summary>
    public bool TowerFace(int x, int y, int z, out int fx, out int fz, out int top)
    {
        fx = fz = top = -1;
        foreach (var (dx, dz) in TowerSides)
        {
            int t = PlanLadder(x, z, x + dx, z + dz, out int foot);
            if (t < 0 || foot != y || t <= top) continue;
            (fx, fz, top) = (x + dx, z + dz, t);
        }
        return top >= 0;
    }

    /// <summary>
    /// A column beside (x, z) (the four sides first, then the corners, in a fixed order) that a siege tower standing at
    /// level y there could step into level, and lower its bridge from (see <see cref="TowerFace"/>). False if none.
    /// </summary>
    public bool TowerStepTo(int x, int y, int z, out int sx, out int sz)
    {
        foreach (var (dx, dz) in TowerSteps)
        {
            (sx, sz) = (x + dx, z + dz);
            if (Walk.CanStand(World, sx, y, sz) && Walk.GroundLevel(World, sx, sz) == y && TowerFace(sx, y, sz, out _, out _, out _)) return true;
        }
        sx = sz = -1;
        return false;
    }

    private static readonly (int Dx, int Dz)[] TowerSteps = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) };

    private static readonly (int Dx, int Dz)[] TowerSides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>True if siege tower unit i stands still: alive, on land, with no order to go anywhere.</summary>
    private bool TowerStill(int i) => U.Hp[i] > 0 && U.Order[i] == UnitOrder.Idle && U.Aboard[i] == 0;

    /// <summary>
    /// Once a tick: a bridge whose tower has gone, moved or been given an order to go comes up; a siege tower standing
    /// still beside a face counts toward <see cref="TowerDeployTicks"/>, then lowers its bridge onto it.
    /// </summary>
    private void StepTowers()
    {
        var u = U;
        for (int k = _ladders.Count - 1; k >= 0; k--)
        {
            var l = _ladders[k];
            if (l.Tower == 0) continue;
            int i = u.IndexOf(l.Tower);
            if (i < 0 || !TowerStill(i) || u.X[i].FloorToInt() != l.X || u.Z[i].FloorToInt() != l.Z || u.Y[i] != l.Foot)
                TakeDown(l);
        }
        List<int>? gone = null;
        foreach (var (id, _) in _towerDeploy)
            if (u.IndexOf(id) < 0) (gone ??= new()).Add(id);
        if (gone != null) foreach (int id in gone) _towerDeploy.Remove(id);

        for (int i = 0; i < u.Count; i++)
        {
            if (!Content.Units[u.Def[i]].SiegeTower) continue;
            int id = u.Id[i];
            if (!TowerStill(i) || TowerLadder(id) != null)
            {
                _towerDeploy.Remove(id);
                continue;
            }
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (!TowerFace(x, u.Y[i], z, out int fx, out int fz, out int top))
            {
                _towerDeploy.Remove(id);
                // Stopped a column short of a face (sent at the wall itself, say): it rolls the last step up to it.
                if (TowerStepTo(x, u.Y[i], z, out int sx, out int sz)) _sim.SendUnit(i, sx, sz, u.Y[i]);
                continue;
            }
            int t = TowerDeploying(id) + 1;
            if (t < TowerDeployTicks)
            {
                _towerDeploy[id] = t;
                continue;
            }
            _towerDeploy.Remove(id);
            int foot = u.Y[i];
            // Leaves in the way are pushed aside, as for a ladder.
            for (int y = foot; y < top + Walk.Clearance; y++)
                if (BlockInfo.IsLeaves(World.Get(x, y, z))) World.Set(x, y, z, BlockType.Air);
            var bridge = new Ladder(_nextLadder++, u.Owner[i], x, z, fx, fz, foot, top) { Tower = id };
            for (int y = foot; y < top; y++) World.Set(x, y, z, BlockType.Ladder);
            bridge.Built = bridge.Rungs;
            _ladders.Add(bridge);
        }
    }

    private void MixTowers(ref ulong h)
    {
        foreach (var (id, t) in _towerDeploy)
        {
            h = (h ^ (ulong)id) * 1099511628211UL;
            h = (h ^ (ulong)t) * 1099511628211UL;
        }
    }
}
