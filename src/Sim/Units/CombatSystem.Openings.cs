using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Reading the fight (see "Reading the fight" under Combat in docs/rules.md): a player's soldier fighting on its own
/// (computer players' too) keeps out of harm it can see coming and goes for the enemy that has left itself open.
/// <list type="bullet">
/// <item><b>Openings</b> (<see cref="OpeningWeight"/> in <see cref="TargetWeight"/>): an enemy that cannot fight back
/// for a moment (staggered, knocked down, rooted, frozen, asleep, a boss cracked open) or that has just swung a slow,
/// heavy blow and is still recovering from it (<see cref="Spent"/>) counts as nearer, and so does an enemy standing
/// alone with no other unit of its side near it (<see cref="IsolatedWeight"/>).</item>
/// <item><b>Punishing</b> (<see cref="Seize"/>): a soldier already fighting an enemy that can fight back, with a
/// helpless enemy within its reach (staggered, knocked down and the like; not one only recovering from a blow), turns on that one, a few times a second. Not on an attack order or a guard.</item>
/// <item><b>Harmful ground</b> (<see cref="Shun"/>): a soldier in a fight standing where the ground hurts it (bog,
/// quicksand, beside lava or a burning tree) steps to the nearest safe column within <see cref="ShunReach"/>, the one
/// nearest its foe, and fights on from there. A melee soldier whose foe stands in the same harm fights it there.</item>
/// <item><b>Big shots</b> (<see cref="Scatter"/>): when an enemy siege engine or other slow splash shooter is about to
/// loose (<see cref="ScatterTicks"/> before its shot), the soldiers standing round its target, not locked in a melee
/// of their own, step out of the splash. The target itself is struck all the same.</item>
/// </list>
/// Stepping out uses the same rule as stepping out of a boss's ring (<see cref="FreeToDodge"/>): never when holding
/// ground, in a shield wall, on a wall, on the hold stance or walking where it was sent. All is worked out from the
/// state of the tick; only the counters are kept. The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy that has left itself open.</summary>
    public const int OpeningWeight = 50;

    /// <summary>Weight of an enemy standing alone: no other unit of its side within <see cref="IsolatedRadius"/>.</summary>
    public const int IsolatedWeight = 70;

    /// <summary>Columns within which another unit of its side keeps an enemy from standing alone.</summary>
    public const int IsolatedRadius = 5;

    /// <summary>A melee blow this slow (ticks between blows) or slower leaves the striker open as it recovers.</summary>
    public const int SpentAttackTicks = 3 * Tps / 2;

    /// <summary>Ticks after such a blow lands that the striker stands open.</summary>
    public const int SpentTicks = Tps / 2;

    /// <summary>Ticks between a soldier's looks at the ground under it in a fight (spread over units by id).</summary>
    public const int ShunInterval = 8;

    /// <summary>Most columns a soldier steps to get off harmful ground.</summary>
    public const int ShunReach = 3;

    /// <summary>Ticks before a slow splash shooter looses that the soldiers round its target step out of the splash.</summary>
    public const int ScatterTicks = Tps / 2;

    /// <summary>A ranged splash attack this slow (ticks between shots) or slower is a big shot worth stepping out of.</summary>
    public const int BigShotTicks = 3 * Tps;

    /// <summary>Columns beyond the splash a soldier steps out to.</summary>
    public static readonly Fix64 ScatterMargin = Fix64.One;

    /// <summary>Times a soldier turned on an enemy that had left itself open, since the match began.</summary>
    public long Punishes { get; private set; }

    /// <summary>Times a soldier stepped off harmful ground in a fight, since the match began.</summary>
    public long GroundShunned { get; private set; }

    /// <summary>Times a soldier stepped out of a big shot's splash, since the match began.</summary>
    public long ShotsDodged { get; private set; }

    // Per unit: open this tick (marked once a tick by MarkOpenings), and how many are.
    // 0: no opening; Recovering: just swung a heavy blow; Helpless: cannot fight back for a moment.
    private byte[] _opened = Array.Empty<byte>();
    private const byte Recovering = 1, Helpless = 2;
    private int _openCount;
    // Per unit: the tick its standing alone was last worked out, and the answer (worked out only when asked).
    private long[] _aloneTick = Array.Empty<long>();
    private bool[] _alone = Array.Empty<bool>();
    private readonly List<int> _scatter = new();

    /// <summary>True if unit j has left itself open this tick (see the class notes).</summary>
    public bool Opened(int j) => (uint)j < (uint)_opened.Length && j < U.Count && _opened[j] != 0;

    /// <summary>True if unit j cannot fight back for a moment this tick (staggered, knocked down, frozen, asleep, a boss cracked open).</summary>
    public bool IsHelpless(int j) => (uint)j < (uint)_opened.Length && j < U.Count && _opened[j] == Helpless;

    /// <summary>Marks the units that have left themselves open, from the state the tick starts with.</summary>
    private void MarkOpenings()
    {
        var u = U;
        if (_opened.Length < u.Capacity)
        {
            _opened = new byte[u.Capacity];
            _aloneTick = new long[u.Capacity];
            _alone = new bool[u.Capacity];
            Array.Fill(_aloneTick, -1L);
        }
        _openCount = 0;
        for (int k = 0; k < u.Count; k++)
        {
            byte o = u.Hp[k] > 0 ? Exposed(k) : (byte)0;
            _opened[k] = o;
            if (o == Helpless) _openCount++;
        }
    }

    /// <summary>Whether unit j cannot fight back for a moment, is recovering from a heavy blow, or neither (0).</summary>
    private byte Exposed(int j)
    {
        var u = U;
        if (u.Stone[j] > 0) return 0; // a gargoyle in stone is no opening: it is stone (MonsterSystem.Gargoyles.cs)
        if (u.Frozen[j] > 0 || u.Asleep[j] > 0) return Helpless;
        bool boss = _bosses.Count > 0 && _bosses.ContainsKey(u.Id[j]);
        // A boss winding up stands still, but it is no opening: get out of its ring (CombatSystem.Bosses.cs).
        if (boss && WindingUp(j) != null) return 0;
        if (u.Stunned[j] > 0) return Helpless;
        if (boss && IsOpen(j)) return Helpless;
        return Spent(j) ? Recovering : (byte)0;
    }

    /// <summary>True if melee unit j has just landed a slow, heavy blow and is still recovering from it.</summary>
    private bool Spent(int j)
    {
        var d = Def(j);
        return d.CanAttack && !d.IsRanged && d.AttackTicks >= SpentAttackTicks && U.Target[j] != 0
            && U.Cooldown[j] > d.AttackTicks - SpentTicks;
    }

    /// <summary>True if unit j stands alone: no other living unit of its side within <see cref="IsolatedRadius"/>.</summary>
    private bool Alone(int j)
    {
        var u = U;
        long tick = _sim.Tick;
        if (j >= _aloneTick.Length) return false;
        if (_aloneTick[j] == tick) return _alone[j];
        bool alone = true;
        int owner = u.Owner[j];
        Fix64 r = Fix64.FromInt(IsolatedRadius), r2 = r * r;
        Cells(u.X[j], u.Z[j], r, out int x0, out int z0, out int x1, out int z1);
        if (owner < _players)
        {
            for (int cz = z0; cz <= z1 && alone; cz++)
            for (int cx = x0; cx <= x1 && alone; cx++)
            for (int k = _head[(cz * _cellsX + cx) * _players + owner]; k >= 0; k = _next[k])
            {
                if (k == j || u.Hp[k] <= 0 || Math.Abs(u.Y[k] - u.Y[j]) > 3) continue;
                Fix64 dx = u.X[k] - u.X[j], dz = u.Z[k] - u.Z[j];
                if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r || dx * dx + dz * dz > r2) continue;
                alone = false;
                break;
            }
        }
        _aloneTick[j] = tick;
        _alone[j] = alone;
        return alone;
    }

    /// <summary>The weight (percent) reading the fight puts on enemy j: less for one open or standing alone.</summary>
    private int OpeningPercent(int j)
    {
        int w = 100;
        if (Opened(j)) w = w * OpeningWeight / 100;
        if (Alone(j)) w = w * IsolatedWeight / 100;
        return w;
    }

    /// <summary>
    /// For unit i fighting target t that can fight back: a helpless enemy (not one only recovering from a blow) it can hit from where it stands, to turn on
    /// instead, or -1. Only on its own fights (not an attack order or a guard), a few times a second.
    /// </summary>
    private int Seize(int i, UnitDef def, int t)
    {
        var u = U;
        if (_openCount == 0 || !Sensible(i) || IsHelpless(t) || (_sim.Tick + u.Id[i]) % AcquireInterval != 0) return -1;
        if (u.Combat[i] is CombatOrder.Attack or CombatOrder.Guard || def.BuildingsOnly) return -1;
        Fix64 reach = def.Range + Fix64.Half;
        Near(u.X[i], u.Y[i], u.Z[i], reach, def.IsRanged ? MeleeSearchHeight : MeleeHeight, u.Owner[i], allies: false, _near);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int j in _near)
        {
            if (j == t || !IsHelpless(j) || u.Subdued[j] || u.Delving[j] || TooClose(i, def, j) || !Within(i, j, Reach(i, def, j))) continue;
            if (def.IsRanged && !def.Lobs && !ClearShot(i, j)) continue;
            if (Veiled(i, j) || BlindedFrom(i, j)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            Fix64 d = dx * dx + dz * dz;
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best]))
            {
                best = j;
                bestD = d;
            }
        }
        if (best >= 0) Punishes++;
        return best;
    }

    /// <summary>
    /// Unit i, in a fight, steps off harmful ground to the nearest safe column within <see cref="ShunReach"/>, the one
    /// nearest its foe (see the class notes). True if it stepped.
    /// </summary>
    private bool Shun(int i, UnitDef def)
    {
        var u = U;
        if (u.Target[i] == 0 || (_sim.Tick + u.Id[i]) % ShunInterval != 0 || !Sensible(i)) return false;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
        if (Harm(def, x, y, z) <= 0 || !FreeToDodge(i)) return false;
        int t = u.IndexOf(u.Target[i]);
        if (t < 0) return false;
        // A melee soldier whose foe stands in the same harm fights it there.
        if (!def.IsRanged && Harm(def, u.X[t].FloorToInt(), u.Y[t], u.Z[t].FloorToInt()) > 0) return false;
        int bestX = 0, bestZ = 0, bestY = 0;
        long bestScore = long.MaxValue;
        var w = _sim.World;
        for (int r = 1; r <= ShunReach && bestScore == long.MaxValue; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            int gx = x + dx, gz = z + dz;
            if (gx < 0 || gz < 0 || gx >= w.SizeX || gz >= w.SizeZ) continue;
            var (sx, sz, sy) = _sim.StandingGoal(gx, gz, y);
            if (sx != gx || sz != gz || Math.Abs(sy - y) > 1 || Harm(def, sx, sy, sz) > 0) continue;
            // Nearest the foe, so it fights on; a ranged unit keeps within its reach where it can.
            Fix64 fx = Fix64.FromInt(sx) + Fix64.Half - u.X[t], fz = Fix64.FromInt(sz) + Fix64.Half - u.Z[t];
            Fix64 fd = fx * fx + fz * fz;
            if (def.IsRanged && fd > def.Range * def.Range) fd += Fix64.FromInt(1000);
            long score = fd.Raw;
            if (score < bestScore)
            {
                bestScore = score;
                (bestX, bestZ, bestY) = (sx, sz, sy);
            }
        }
        if (bestScore == long.MaxValue) return false;
        _sim.SendUnit(i, bestX, bestZ, bestY);
        u.Kite[i] = ShunInterval * ShunReach;
        GroundShunned++;
        return true;
    }

    /// <summary>Hit points a second unit of type def loses with its feet at (x, y, z).</summary>
    private int Harm(UnitDef def, int x, int y, int z) =>
        Rts.Sim.World.HazardSystem.DamageAt(_sim.World, x, y, z, lava: !def.CaveWise) + _sim.Fire.HeatAt(x, y, z);

    /// <summary>
    /// Every other tick: each slow splash shooter about to loose at a unit (see the class notes) has the soldiers
    /// round its target that are free to step out of the splash.
    /// </summary>
    private void Scatter(long tick)
    {
        if ((tick & 1) != 0) return;
        var u = U;
        for (int m = 0; m < u.Count; m++)
        {
            int cd = u.Cooldown[m];
            if (cd <= 0 || cd > ScatterTicks || u.Target[m] == 0 || u.Hp[m] <= 0) continue;
            var def = Def(m);
            if (!def.IsRanged || def.Splash <= Fix64.Zero || def.AttackTicks < BigShotTicks) continue;
            int t = u.IndexOf(u.Target[m]);
            if (t < 0 || !Within(m, t, Reach(m, def, t))) continue;
            Fix64 cx = u.X[t], cz = u.Z[t];
            Near(cx, u.Y[t], cz, def.Splash + Fix64.Half, 2, u.Owner[m], allies: false, _scatter);
            foreach (int j in _scatter)
            {
                if (j == t || Spared(j) || !FreeToDodge(j) || Locked(j)) continue;
                Fix64 dx = u.X[j] - cx, dz = u.Z[j] - cz;
                Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
                if (len < Fix64.FromRatio(1, 4)) (dx, dz, len) = ((u.Id[j] & 1) == 0 ? Fix64.One : -Fix64.One, Fix64.Zero, Fix64.One);
                if (!Dive(j, cx, cz, dx / len, dz / len, def.Splash + ScatterMargin)) continue;
                u.Kite[j] = ScatterTicks + 4;
                ShotsDodged++;
            }
        }
    }

    /// <summary>True if melee unit j is locked in a fight of its own: its foe within its reach.</summary>
    private bool Locked(int j)
    {
        var def = Def(j);
        if (def.IsRanged || U.Target[j] == 0) return false;
        int f = U.IndexOf(U.Target[j]);
        return f >= 0 && Within(j, f, Reach(j, def, f) + Fix64.One);
    }
}
