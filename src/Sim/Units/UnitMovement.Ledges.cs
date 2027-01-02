using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Ledges a unit dropped onto and could not walk off again (#319): a river bank's sandy strip under a bank
/// two blocks high, the floor of a hole. A unit steps up one block and drops three, so a drop of two or three
/// is a way down with no way back up. Two rules keep units out of that:
/// <list type="bullet">
/// <item>Sent somewhere it cannot get to, a unit goes as near as it can (see <see cref="UnitMovement.GiveUp"/>),
/// but never onto a ledge it could not walk off again (<see cref="WalksBackFrom"/>).</item>
/// <item>A unit that is on one anyway (it was sent there, shoved off, or the ground changed) and has no way to where
/// it is going scrambles up the bank, at most <see cref="ScrambleHeight"/> blocks of natural ground (never a wall,
/// a building or a chasm's sides), onto ground it can walk on from, and carries on (<see cref="ScrambleOut"/>).
/// When the nearest such bank is not beside it, it walks to the foot of it first, and scrambles up there when it is
/// next sent somewhere it cannot walk to. A pit inside a pit (ground cratered twice on one spot: a pack of rockmaws
/// bursting up together, catapult stones landing on each other) has no bank that leads straight out: there it scrambles
/// up onto the ledge that leads out in the fewest scrambles, <see cref="ScrambleStages"/> at most, and on from there
/// the same way.</item>
/// </list>
/// </summary>
public sealed partial class UnitMovement
{
    /// <summary>
    /// A unit that can walk to no more than this many places stands on a ledge or in a hole (a trap) rather
    /// than out on open ground. A river bank's strip between two fords is a few hundred.
    /// </summary>
    public const int TrapLimit = 1024;

    /// <summary>
    /// Most blocks a trapped unit scrambles up: one more than a step. A chasm (<see cref="SpellSystem.ChasmDepth"/>)
    /// is deeper, so whoever falls in stays there until it closes.
    /// </summary>
    public const int ScrambleHeight = 2;

    /// <summary>
    /// Most banks a trapped unit scrambles up one after the other to get out, from ledge to ledge: a pit inside a pit
    /// takes two.
    /// </summary>
    public const int ScrambleStages = 3;

    /// <summary>Times a unit scrambled up out of a trap since the match began.</summary>
    public long Scrambles { get; private set; }

    private readonly NodeSet _trap = new();
    private readonly HashSet<int> _beyond = new();
    private readonly HashSet<int> _notOut = new();
    private readonly List<int> _trapOrder = new();
    private readonly List<int> _trapDepth = new();
    private readonly Queue<int> _trapOpen = new();
    // Scrambling out in stages: the ledges beside the trap that are traps themselves (the first scramble that gets to
    // each, and where it would stand then), those a scramble further on, every place looked at, and one ledge's places.
    private readonly List<(int Foot, int Top, int At)> _ledges = new(), _ledgesOn = new();
    private readonly HashSet<int> _staged = new();
    private readonly List<int> _ledge = new();

    /// <summary>True if a unit at <paramref name="node"/> can walk to more than <see cref="TrapLimit"/> places: it is not in a trap.</summary>
    private bool OutInTheOpen(int node, HashSet<int> found)
    {
        // Out in the open is remembered until the ground changes: a crowd stuck in the same hole all looked at the same
        // banks, and each bank leading out was a search of a thousand nodes for every one of them. What a trap reaches
        // (found) is only wanted for one that is not out, so that is still searched every time.
        var g = _sim.Walkable;
        if (_openVersion != g.Version)
        {
            _openNodes.Clear();
            _openVersion = g.Version;
        }
        if (_openNodes.Contains(node)) return true;
        if (!g.ReachesMoreThan(node, TrapLimit, found)) return false;
        _openNodes.Add(node);
        return true;
    }

    /// <summary>Nodes found out in the open (see <see cref="OutInTheOpen"/>) since the walk graph was last changed (its <see cref="WalkGraph.Version"/>).</summary>
    private readonly NodeSet _openNodes = new();
    private int _openVersion = -1;

    /// <summary>
    /// True if a unit that can walk from <paramref name="start"/> to <paramref name="node"/> could walk back from there,
    /// as far as a trap goes: <paramref name="start"/> is in one itself, or <paramref name="node"/> is not. Nodes found
    /// to be in a trap go in <paramref name="trapped"/>, so the search can skip them.
    /// </summary>
    private bool WalksBackFrom(int node, bool startTrapped, HashSet<int> trapped)
    {
        if (startTrapped) return true;
        if (trapped.Contains(node)) return false;
        if (OutInTheOpen(node, _beyond)) return true;
        trapped.UnionWith(_beyond); // all it reaches is in the trap too
        return false;
    }

    /// <summary>
    /// True if a unit standing at level <paramref name="fy"/> in (fx, fz) can scramble up into the column beside it
    /// (tx, tz), never a diagonal, and stand there at level <paramref name="ty"/>: two to <see cref="ScrambleHeight"/>
    /// blocks up a face of natural ground, with room over its head in its own column all the way up.
    /// </summary>
    public static bool Scrambleable(VoxelWorld w, int fx, int fz, int fy, int tx, int tz, int ty)
    {
        if (Math.Abs(fx - tx) + Math.Abs(fz - tz) != 1) return false;
        int up = ty - fy;
        if (up < Walk.MaxClimb + 1 || up > ScrambleHeight) return false;
        if (ty + Walk.Clearance > w.SizeY - 1 || !Walk.CanStand(w, fx, fy, fz) || !Walk.CanStand(w, tx, ty, tz)) return false;
        for (int y = fy; y < ty; y++)
        {
            var face = w.Get(tx, y, tz);
            if (Walk.Passable(face) || !BlockInfo.IsDiggable(face) || BlockInfo.IsBuilt(face)) return false;
        }
        for (int y = fy + Walk.Clearance; y <= ty + 1; y++)
            if (!Walk.Headroom(w.Get(fx, y, fz))) return false;
        return true;
    }

    private static readonly (int X, int Z)[] Sides = { (1, 0), (-1, 0), (0, 1), (0, -1) };

    /// <summary>
    /// Unit i has no way to where it is going and stands in a trap (see <see cref="TrapLimit"/>): it scrambles up
    /// out of it (see the class summary). Beside the bank it climbs at once and keeps its order; otherwise it is sent
    /// to the bank's foot, to scramble up there when it is next sent on. False if it is not in a trap, or there is no bank it can scramble up.
    /// </summary>
    private bool ScrambleOut(UnitStore u, int i)
    {
        var kind = _sim.Content.Units[u.Def[i]];
        if (kind.Role == UnitRole.Boat || u.Aboard[i] != 0 || u.Penned[i] != 0) return false;
        var g = _sim.Walkable;
        var w = _sim.World;
        int start = g.Node(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.Y[i]);
        if (start < 0) return false;
        // The trap, nearest places first (in steps), so the bank it scrambles up is the nearest one.
        _trap.Clear();
        _trapOrder.Clear();
        _trapDepth.Clear();
        _trapOpen.Clear();
        _trap.Add(start);
        _trapOrder.Add(start);
        _trapDepth.Add(0);
        for (int k = 0; k < _trapOrder.Count; k++)
        {
            int a = _trapOrder[k];
            for (int d = 0; d < 8; d++)
            {
                int b = g.Step(a, d);
                if (b < 0 || !_trap.Add(b)) continue;
                if (_trap.Count > TrapLimit) return false; // out in the open
                _trapOrder.Add(b);
                _trapDepth.Add(_trapDepth[k] + 1);
            }
        }
        // The nearest foot of a bank up out of it, then the top nearest where it is going.
        _notOut.Clear();
        _ledges.Clear();
        int bestFoot = -1, bestTop = -1, bestDepth = int.MaxValue;
        long bestScore = long.MaxValue;
        for (int k = 0; k < _trapOrder.Count && _trapDepth[k] <= bestDepth; k++)
        {
            int a = _trapOrder[k];
            int fx = g.ColumnX(a), fz = g.ColumnZ(a), fy = g.Level(a);
            foreach (var (sx, sz) in Sides)
            {
                int tx = fx + sx, tz = fz + sz;
                for (int ty = fy + Walk.MaxClimb + 1; ty <= fy + ScrambleHeight; ty++)
                {
                    int top = g.Node(tx, tz, ty);
                    if (top < 0 || _trap.Contains(top) || _notOut.Contains(top)) continue;
                    long dx = tx - u.OrderX[i], dz = tz - u.OrderZ[i], score = dx * dx + dz * dz;
                    if (score > bestScore || (score == bestScore && top >= bestTop)) continue;
                    if (!Scrambleable(w, fx, fz, fy, tx, tz, ty)) continue;
                    if (!OutInTheOpen(top, _beyond))
                    {
                        // A ledge that is a trap itself: the way out may go on from it (see ScrambleInStages).
                        _notOut.UnionWith(_beyond);
                        _ledges.Add((a, top, top));
                        continue;
                    }
                    (bestFoot, bestTop, bestDepth, bestScore) = (a, top, _trapDepth[k], score);
                }
            }
        }
        if (bestFoot < 0) (bestFoot, bestTop) = ScrambleInStages();
        if (bestFoot < 0) return false;
        if (bestFoot != start)
        {
            // Not beside it: to the foot first, as near as it gets to where it was going, and up from there.
            u.Order[i] = UnitOrder.Move;
            u.OrderX[i] = g.ColumnX(bestFoot);
            u.OrderZ[i] = g.ColumnZ(bestFoot);
            var foot = _sim.Paths.Request(u.OrderX[i], u.OrderZ[i], g.Level(bestFoot), GateSide(u, i));
            foot.Fallback = true;
            u.Field[i] = foot.Id;
            u.ArriveRadius[i] = Fix64.Min(u.ArriveRadius[i], Fix64.Half);
            u.Blocked[i] = 0;
            return true;
        }
        u.X[i] = Fix64.FromInt(g.ColumnX(bestTop)) + Fix64.Half;
        u.Z[i] = Fix64.FromInt(g.ColumnZ(bestTop)) + Fix64.Half;
        u.Y[i] = g.Level(bestTop);
        u.Blocked[i] = 0;
        Scrambles++;
        return true;
    }

    /// <summary>
    /// No bank of the trap (in <see cref="_trap"/>) leads straight out, but it has ledges a unit could scramble up onto
    /// that are traps themselves (in <see cref="_ledges"/>, nearest foot first): the first scramble, its foot in the
    /// trap and its top, of the fewest that lead out from ledge to ledge, <see cref="ScrambleStages"/> at most; (-1, -1)
    /// if none does. Each ledge is looked at once, for the scramble that got to it first.
    /// </summary>
    private (int Foot, int Top) ScrambleInStages()
    {
        if (_ledges.Count == 0) return (-1, -1);
        var g = _sim.Walkable;
        var w = _sim.World;
        _staged.Clear();
        _staged.UnionWith(_trap);
        var now = _ledges;
        var next = _ledgesOn;
        for (int stage = 2; stage <= ScrambleStages && now.Count > 0; stage++)
        {
            next.Clear();
            foreach (var (foot, top, at) in now)
            {
                if (!_staged.Add(at)) continue;
                // Everywhere it could walk to from up there (few places: the ledge is a trap), and the banks beside them.
                _ledge.Clear();
                _ledge.Add(at);
                for (int k = 0; k < _ledge.Count; k++)
                    for (int d = 0; d < 8; d++)
                        if (g.Step(_ledge[k], d) is >= 0 and int b && _staged.Add(b)) _ledge.Add(b);
                foreach (int a in _ledge)
                {
                    int fx = g.ColumnX(a), fz = g.ColumnZ(a), fy = g.Level(a);
                    foreach (var (sx, sz) in Sides)
                        for (int ty = fy + Walk.MaxClimb + 1; ty <= fy + ScrambleHeight; ty++)
                        {
                            int on = g.Node(fx + sx, fz + sz, ty);
                            if (on < 0 || _staged.Contains(on) || !Scrambleable(w, fx, fz, fy, fx + sx, fz + sz, ty)) continue;
                            if (OutInTheOpen(on, _beyond)) return (foot, top);
                            next.Add((foot, top, on));
                        }
                }
            }
            (now, next) = (next, now);
        }
        return (-1, -1);
    }
}
