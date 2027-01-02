using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>Why a waylaying army laid its trap where it lies (see <c>ArmySystem.Waylay.cs</c>).</summary>
public enum WaylayWhy : byte
{
    /// <summary>Not waylaying, or not laid yet.</summary>
    None = 0,
    /// <summary>On the ground the enemy it has seen walks most, within reach of its post.</summary>
    Trail,
    /// <summary>It has seen too little of the enemy yet: on the way a rival would come, from the side their raids come from or their town hall.</summary>
    TheirWay,
    /// <summary>No enemy way known: by its post.</summary>
    Post,
    /// <summary>No cover anywhere in reach: it lies on its post in plain sight.</summary>
    NoCover,
}

/// <summary>
/// Waylaying (see "Waylay them" under Armies in docs/rules.md, <see cref="ArmyGoal.Waylay"/>): an ambush that lays its own trap
/// and moves it. The player clicks the ground the army watches over (its post). Every side keeps a trail of where it has seen
/// its enemies walk (<see cref="StepTrails"/>, the counts fading so the newest ways count most), and the army lays its trap
/// within <see cref="WaylayReach"/> of its post on the spot the enemy walks most that has cover by it; having seen too little of
/// them yet it lies on the way a rival would come: from the side their raids keep coming from (<see cref="Approach"/>), or from
/// the nearest of their town halls it has seen. From there it is an ambush like any other (<c>ArmySystem.Ambush.cs</c>). It moves
/// the trap on its own, once the trap is quiet: when it was found there, when a rival has learned the place (met it there
/// twice, so their armies march round it), or when it has waited <see cref="WaylayIdleSeconds"/> with nothing sprung while the
/// enemy walks more somewhere else in reach. A trap it left is spent for <see cref="TrapForgetSeconds"/>: it lays the next
/// elsewhere. Computer players' ambush parties from Hard waylay (AiPlayer.Ambush.cs). All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far from its post (columns, each way) a waylaying army lays its trap.</summary>
    public const int WaylayReach = 24;
    /// <summary>The trap's spots looked at are this many columns apart.</summary>
    public const int WaylayStep = 4;
    /// <summary>The side of a square of the trail grid (columns).</summary>
    public const int TrailCell = 4;
    /// <summary>How often (seconds) each side notes where the enemies it sees are walking.</summary>
    public const int TrailSeconds = 2;
    /// <summary>The trail's counts halve this often (seconds), so the newest ways count most.</summary>
    public const int TrailFadeSeconds = 3 * 60;
    /// <summary>A trap's trail must count this much before the army trusts the trail over the way a rival would come.</summary>
    public const int WaylayTrailMin = 8;
    /// <summary>How long (seconds) a waylaying army waits with nothing sprung before it moves to where the enemy walks more.</summary>
    public const int WaylayIdleSeconds = 2 * 60;
    /// <summary>How often (seconds) a waylaying army lying in wait thinks about moving its trap.</summary>
    public const int WaylayLookSeconds = 10;
    /// <summary>Columns of cover (sampled every other column each way) round a trap that are enough to lie in.</summary>
    public const int WaylayCoverNeeded = 6;
    /// <summary>The most spots a waylaying army looks at for cover when it lays its trap.</summary>
    private const int WaylayCoverLooks = 40;

    // By side: how often it has seen its enemies walk on each square of the trail grid (x / TrailCell + z / TrailCell * width).
    private readonly int[]?[] _trails = new int[Simulation.WildPlayer][];
    private int _trailW, _trailH;
    private long _lastSpring = -1;
    // Where each unit (by id) stood at the last look, so a side notes only those walking (looked up, never walked through).
    private readonly Dictionary<int, int> _trailSeenAt = new();
    private readonly Dictionary<int, int> _trailNow = new();

    /// <summary>True if the army sets an ambush, at a trap the player picked or waylaying.</summary>
    public static bool Ambushes(Army a) => a.Goal is ArmyGoal.Ambush or ArmyGoal.Waylay;

    /// <summary>
    /// The tick the ambush of unit i's army was last sprung with the surprise, if within the last 3 seconds, else -1: its
    /// soldiers leap out of cover (the look).
    /// </summary>
    public long SprangAt(int i)
    {
        if (_lastSpring < 0 || _sim.Tick - _lastSpring > 3 * Tps || (uint)i >= (uint)U.Count) return -1;
        return Of(U.Id[i]) is { } a && a.SprangTick >= 0 && _sim.Tick - a.SprangTick <= 3 * Tps ? a.SprangTick : -1;
    }

    /// <summary>
    /// How often the player has seen their enemies walk round column (x, z), within about <see cref="TrapRadius"/> of it (fading):
    /// its own square of the trail grid counts three times, the squares round it twice, the ring past those once.
    /// </summary>
    public int TrailAt(int player, int x, int z)
    {
        if ((uint)player >= (uint)_trails.Length || _trails[player] is not { } t) return 0;
        int n = 0, r = TrapRadius / TrailCell, mx = x / TrailCell, mz = z / TrailCell;
        for (int cz = Math.Max(0, mz - r); cz <= Math.Min(_trailH - 1, mz + r); cz++)
        for (int cx = Math.Max(0, mx - r); cx <= Math.Min(_trailW - 1, mx + r); cx++)
            n += t[cx + cz * _trailW] * (r + 1 - Math.Max(Math.Abs(cx - mx), Math.Abs(cz - mz)));
        return n;
    }

    /// <summary>
    /// Every <see cref="TrailSeconds"/>: each side notes the enemies it sees walking (a soldier counts two, a worker, caravan or
    /// cart one; not flyers, wild monsters or game), on the square of the trail grid they walk on. Every
    /// <see cref="TrailFadeSeconds"/> the counts halve.
    /// </summary>
    private void StepTrails()
    {
        long tick = _sim.Tick;
        if (tick % (TrailSeconds * Tps) != 5) return;
        var w = _sim.World;
        if (_trailW == 0) (_trailW, _trailH) = ((w.SizeX + TrailCell - 1) / TrailCell, (w.SizeZ + TrailCell - 1) / TrailCell);
        if (tick % ((long)TrailFadeSeconds * Tps) == 5)
            foreach (var t in _trails)
                if (t != null)
                    for (int k = 0; k < t.Length; k++) t[k] >>= 1;
        var u = U;
        var content = _sim.Content;
        _trailNow.Clear();
        for (int i = 0; i < u.Count; i++)
        {
            int o = u.Owner[i];
            if ((uint)o >= Simulation.WildPlayer || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            var def = content.Units[u.Def[i]];
            if (def.Flies || def.IsGame || def.IsBoat) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if ((uint)x >= (uint)w.SizeX || (uint)z >= (uint)w.SizeZ) continue;
            // Walking: on another column than at the last look.
            int at = z << 16 | x;
            _trailNow[u.Id[i]] = at;
            if (!_trailSeenAt.TryGetValue(u.Id[i], out int was) || was == at) continue;
            int cell = x / TrailCell + z / TrailCell * _trailW, weight = CanServe(i) ? 2 : 1;
            for (int p = 0; p < Simulation.WildPlayer; p++)
            {
                if (p == o || !_sim.Truces.Hostile(p, o) || !_sim.Vision.SeesUnit(p, i)) continue;
                var t = _trails[p] ??= new int[_trailW * _trailH];
                t[cell] = Math.Min(t[cell] + weight, 1 << 20);
            }
        }
        _trailSeenAt.Clear();
        foreach (var (id, at) in _trailNow) _trailSeenAt[id] = at;
    }

    /// <summary>The goal is set to waylay: the post is the spot clicked, and the army lays its first trap.</summary>
    private void SetWaylay(Army a)
    {
        (a.PostX, a.PostZ) = (a.X, a.Z);
        a.Spent.Clear();
        a.TrapMoves = 0;
        LayTrap(a);
    }

    /// <summary>Picks the waylaying army's trap (see the class notes) and sets it there: <see cref="Army.X"/>, <see cref="Army.Z"/>.</summary>
    private void LayTrap(Army a)
    {
        var (x, z, why) = ChooseTrap(a, true) ?? ChooseTrap(a, false) ?? (a.PostX, a.PostZ, WaylayWhy.NoCover);
        (a.X, a.Z) = (x, z);
        (a.StandX, a.StandZ) = (x, z);
        a.TrapWhy = why;
        a.TrapLaid = _sim.Tick;
        a.TrapSprings = a.Springs;
    }

    private readonly List<(long Score, int X, int Z)> _trapSpots = new();

    /// <summary>
    /// The waylaying army's best trap within <see cref="WaylayReach"/> of its post that has cover round it, skipping the traps it
    /// left and the places a rival has learned (unless <paramref name="fresh"/> is false), and why; null if none has cover.
    /// </summary>
    private (int X, int Z, WaylayWhy Why)? ChooseTrap(Army a, bool fresh)
    {
        var w = _sim.World;
        var g = _sim.Walkable;
        int px = a.PostX, pz = a.PostZ;
        _trapSpots.Clear();
        int most = 0;
        for (int dz = -WaylayReach; dz <= WaylayReach; dz += WaylayStep)
        for (int dx = -WaylayReach; dx <= WaylayReach; dx += WaylayStep)
        {
            int x = px + dx, z = pz + dz;
            if (x < 1 || z < 1 || x >= w.SizeX - 1 || z >= w.SizeZ - 1) continue;
            most = Math.Max(most, TrailAt(a.Owner, x, z));
        }
        // Too little seen of the enemy yet: the way a rival would come, a ray from the post.
        (int X, int Z)? way = most >= WaylayTrailMin ? null : TheirWay(a.Owner, px, pz);
        for (int dz = -WaylayReach; dz <= WaylayReach; dz += WaylayStep)
        for (int dx = -WaylayReach; dx <= WaylayReach; dx += WaylayStep)
        {
            int x = px + dx, z = pz + dz;
            if (x < 1 || z < 1 || x >= w.SizeX - 1 || z >= w.SizeZ - 1) continue;
            int y = Walk.GroundLevel(w, x, z);
            int n = y < 0 ? -1 : g.Node(x, z, y);
            if (n < 0 || g.IsWet(n) || g.IsHazard(n)) continue;
            if (fresh && (SpentTrap(a, x, z) || LearnedByRival(a.Owner, x, z))) continue;
            long off = IntMath.ISqrt(Dist2(x, z, px, pz));
            long score;
            if (way is var (wx, wz))
            {
                // Along the ray from the post toward them: how far off it a spot lies, and none behind the post.
                long rx = wx - px, rz = wz - pz, len = Math.Max(1, IntMath.ISqrt(rx * rx + rz * rz));
                long along = (dx * rx + dz * rz) / len, aside = Math.Abs(dx * rz - dz * rx) / len;
                score = along < 0 ? -1000 - off : -aside * 4 + along;
            }
            else score = most > 0 ? TrailAt(a.Owner, x, z) * 64L / most * 4 - off : -off;
            _trapSpots.Add((score, x, z));
        }
        _trapSpots.Sort((p, q) => p.Score != q.Score ? q.Score.CompareTo(p.Score) : p.Z != q.Z ? p.Z.CompareTo(q.Z) : p.X.CompareTo(q.X));
        int looks = 0;
        foreach (var (_, x, z) in _trapSpots)
        {
            if (++looks > WaylayCoverLooks) break;
            if (CoverAround(x, z) >= WaylayCoverNeeded)
                return (x, z, way != null ? WaylayWhy.TheirWay : most > 0 ? WaylayWhy.Trail : WaylayWhy.Post);
        }
        return null;
    }

    /// <summary>
    /// A spot on the way the player's nearest rival would come to (x, z): from the side that rival's raids keep coming from
    /// (<see cref="Approach"/>) if there is one, otherwise the nearest of the rivals' town halls the player has seen; null if none.
    /// </summary>
    private (int X, int Z)? TheirWay(int player, int x, int z)
    {
        Building? hall = null;
        long best = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.TownHall || b.Planned || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) continue;
            if (!_sim.Truces.Hostile(player, b.Owner) || !Known(player, b)) continue;
            var (bx, bz) = Centre(b);
            long d = Dist2(bx, bz, x, z);
            if (d >= best) continue;
            best = d;
            hall = b;
        }
        if (hall == null) return null;
        if (Learns && Approach(player, hall.Owner) is { } habit)
        {
            var (sx, sz) = SideWay(habit.Side);
            return (x + sx * WaylayReach * 2 / 100, z + sz * WaylayReach * 2 / 100);
        }
        return Centre(hall);
    }

    /// <summary>Covered columns round (x, z) within an army's reach for hiding, sampled every other column each way (up to <see cref="WaylayCoverNeeded"/>).</summary>
    public int CoverAround(int x, int z)
    {
        var w = _sim.World;
        int r = HideReach, n = 0;
        for (int cz = z - r; cz <= z + r; cz += 2)
        for (int cx = x - r; cx <= x + r; cx += 2)
        {
            if (Math.Max(Math.Abs(cx - x), Math.Abs(cz - z)) < HideGap || !w.InBounds(cx, 0, cz)) continue;
            int y = Walk.GroundLevel(w, cx, cz);
            if (y < 0 || _sim.Walkable.Node(cx, cz, y) < 0) continue;
            if (Covered(cx, y, cz, x, z) && ++n >= WaylayCoverNeeded) return n;
        }
        return n;
    }

    private bool SpentTrap(Army a, int x, int z)
    {
        foreach (var (at, _) in a.Spent)
            if (!Far(at & 0xFFFF, at >> 16, x, z, TrapMerge)) return true;
        foreach (var (owner, at, _) in _leftTraps)
            if (owner == a.Owner && !Far(at & 0xFFFF, at >> 16, x, z, TrapMerge)) return true;
        return false;
    }

    // Traps the player's waylaying armies left, given another goal or disbanded there: its next waylaying army lays elsewhere,
    // as a rival that met one there marches round it (ArmySystem.Lessons.cs). By player, oldest first.
    private readonly List<(int Owner, int At, long Tick)> _leftTraps = new();

    /// <summary>A waylaying army is given another goal or is no more: its trap is spent for its player.</summary>
    private void LeaveWaylay(Army a)
    {
        if (a.Goal != ArmyGoal.Waylay || !Learns) return;
        long tick = _sim.Tick;
        _leftTraps.RemoveAll(t => tick - t.Tick > (long)TrapForgetSeconds * Tps);
        _leftTraps.Add((a.Owner, a.Z << 16 | a.X, tick));
        if (_leftTraps.Count > MaxTraps * 8) _leftTraps.RemoveAt(0);
    }

    /// <summary>For RemoveAll: an army that is no more, its waylaid trap left spent.</summary>
    private bool Gone(Army a)
    {
        if (!Disbanded(a)) return false;
        LeaveWaylay(a);
        return true;
    }

    /// <summary>True if a rival of the player has met the player's ambushes round (x, z) often enough to march round it.</summary>
    private bool LearnedByRival(int player, int x, int z)
    {
        if (!Learns) return false;
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (p == player || !_sim.Truces.Hostile(p, player)) continue;
            foreach (var t in Traps(p))
                if (t.Rival == player && t.Avoided && !Far(t.X, t.Z, x, z, TrapMerge)) return true;
        }
        return false;
    }

    /// <summary>The waylaying army leaves its trap: spent (it lays the next elsewhere) unless the enemy only took another way.</summary>
    private void Spend(Army a)
    {
        long tick = _sim.Tick;
        a.Spent.RemoveAll(s => tick - s.Tick > (long)TrapForgetSeconds * Tps);
        if (!SpentTrap(a, a.X, a.Z)) a.Spent.Add((a.Z << 16 | a.X, tick));
        if (a.Spent.Count > MaxTraps) a.Spent.RemoveAt(0);
    }

    /// <summary>
    /// The waylaying army, with its trap quiet (lying in wait with no enemy round it, or sprung and quiet again), thinks about
    /// moving it (see the class notes). True if it moved: it is on its way into cover by the new trap.
    /// </summary>
    private bool Rethink(Army a, bool quiet)
    {
        if (a.Goal != ArmyGoal.Waylay) return false;
        long tick = _sim.Tick;
        bool spent = SpentTrap(a, a.X, a.Z) && a.Spent.Count > 0 && !Far(a.Spent[^1].At & 0xFFFF, a.Spent[^1].At >> 16, a.X, a.Z, 1);
        WaylayMove why;
        if (spent) why = WaylayMove.Found;
        else if (LearnedByRival(a.Owner, a.X, a.Z)) why = WaylayMove.Learned;
        else
        {
            if (!quiet || a.Springs != a.TrapSprings || tick - a.TrapLaid < (long)WaylayIdleSeconds * Tps) return false;
            // Nothing sprung for a while: where the enemy walks more in reach, if anywhere.
            int here = TrailAt(a.Owner, a.X, a.Z);
            if (ChooseTrap(a, true) is not var (x, z, w) || w != WaylayWhy.Trail) return false;
            int there = TrailAt(a.Owner, x, z);
            if (there < WaylayTrailMin || there <= here * 2 || !Far(x, z, a.X, a.Z, TrapMerge)) return false;
            why = WaylayMove.Walked;
        }
        Spend(a); // found, learned or walked round: not there again for a while
        int ox = a.X, oz = a.Z;
        LayTrap(a);
        if (a.X == ox && a.Z == oz && why == WaylayMove.Walked) return false;
        a.TrapMoves++;
        a.Ambush = AmbushStep.Hiding;
        a.AmbushTick = tick;
        a.Fresh = true;
        a.Lying.Clear();
        a.Hidden.Clear();
        a.Spotter = 0;
        a.LetPass = 0;
        PickHides(a, -1, -1);
        CountLying();
        _sim.Events.ArmyAmbush(a.Owner, a.Id, a.X, a.Z, (int)why, ArmyAmbushNews.Moved);
        return true;
    }

    /// <summary>The ambush is sprung, found or not: noted for the look (its soldiers leap out of cover together).</summary>
    private void NoteSpring(Army a)
    {
        a.SprangTick = _sim.Tick;
        _lastSpring = _sim.Tick;
    }

    private void MixWaylay(Army a, Action<long> mix)
    {
        if (a.Goal != ArmyGoal.Waylay && a.TrapMoves == 0) return;
        mix(a.PostX); mix(a.PostZ); mix((int)a.TrapWhy); mix(a.TrapMoves); mix(a.TrapLaid); mix(a.TrapSprings);
        foreach (var (at, t) in a.Spent) { mix(at); mix(t); }
    }

    private void MixTrails(Action<long> mix)
    {
        foreach (var (owner, at, t) in _leftTraps) { mix(owner); mix(at); mix(t); }
        for (int p = 0; p < _trails.Length; p++)
        {
            if (_trails[p] is not { } t) continue;
            mix(p);
            for (int k = 0; k < t.Length; k++) if (t[k] != 0) { mix(k); mix(t[k]); }
        }
    }
}

/// <summary>Why a waylaying army moved its trap (the count of a <see cref="ArmyAmbushNews.Moved"/> event).</summary>
public enum WaylayMove : byte
{
    /// <summary>It was found there.</summary>
    Found = 0,
    /// <summary>A rival met it there often enough to march round the place.</summary>
    Learned,
    /// <summary>Nothing came by for a while, and the enemy walks more somewhere else in reach.</summary>
    Walked,
}
