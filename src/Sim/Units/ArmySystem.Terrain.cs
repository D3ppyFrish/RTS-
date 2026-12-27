using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>What made the ground an army drew the enemy onto good for it (see <c>ArmySystem.Terrain.cs</c>), one bit each.</summary>
[Flags]
public enum GroundWhy : byte
{
    None = 0,
    /// <summary>It stands above the enemy: they must climb to it, and its archers have the high ground.</summary>
    Height = 1,
    /// <summary>The way to it is narrow (a bridge, a gap, a pass): the enemy must come at its line a few at a time.</summary>
    Narrow = 2,
    /// <summary>Woods, water or bog lie before it: the enemy's riders must come through ground they fight badly on.</summary>
    Rough = 4,
}

/// <summary>
/// Choosing the ground (see "Choosing the ground" under Armies in docs/rules.md): part of adapting to the enemy
/// (<see cref="Army.Adapts"/>), so a player's own orders to a soldier still come first and Manual armies leave it alone.
/// <list type="bullet">
/// <item><see cref="ArmyTactic.Perch"/>: with the enemy in sight and its army standing (holding its ground, drawing the
/// enemy in or bracing) or its melee at grips, each of its idle archers below the high ground over the enemy walks to
/// the highest natural column within <see cref="PerchReach"/> that stands <see cref="CombatSystem.HighGround"/> levels or
/// more over the enemy's middle and no further from them, and stands there; those up already stay put.</item>
/// <item><see cref="ArmyTactic.OpenGround"/>: the army's riders keep to the open: one going for a foe on rough ground
/// (<see cref="CombatSystem.RoughAt"/>), not yet at grips, turns on the nearest foe in the open, and an idle one standing
/// on rough ground steps out of it.</item>
/// <item><see cref="ArmyTactic.Bait"/>: an army going about its goal sees a player's enemy coming at it that is stronger
/// (<see cref="BaitPercent"/> of its weight or more, but short of the odds that make it fall back) and still
/// <see cref="BaitNear"/> columns off. Rather than meet them in the open it falls back up to <see cref="BaitReach"/>
/// columns, away from them, onto the best ground there (<see cref="BaitGround"/>: above them, behind a narrow way, or
/// behind woods and bog against their riders) and waits there, facing them, for up to <see cref="BaitSeconds"/>. Once
/// they come on it fights them there (for up to <see cref="BaitFightSeconds"/> more); if they do not come it takes up its
/// goal again, and does not draw back again for <see cref="BaitGapSeconds"/>, so it never sits on a hill for long. Not
/// near the town it attacks (the defenders do not come out), not under a siege plan's breach or a battle plan's rule.</item>
/// </list>
/// The army's player is told when it draws back and why (<see cref="GameEventKind.ArmyGround"/>). All numbers are first
/// guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>How far (columns, each way) from where it stands an archer looks for high ground over the enemy.</summary>
    public const int PerchReach = 8;

    /// <summary>How far (columns, each way) from its main body an army looks for good ground to draw the enemy onto.</summary>
    public const int BaitReach = 16;

    /// <summary>The enemy's weight, in percent of the army's, from which it draws them onto good ground rather than meet them in the open.</summary>
    public const int BaitPercent = 120;

    /// <summary>An enemy this near (columns) to the main body is too near to draw back from; once waiting, it has come on.</summary>
    public const int BaitNear = 8;

    /// <summary>How long (seconds) an army waits on its ground for an enemy that does not come on.</summary>
    public const int BaitSeconds = 20;

    /// <summary>How long (seconds) at most an army fights on its ground once the enemy has come on, before its goal takes over.</summary>
    public const int BaitFightSeconds = 45;

    /// <summary>How long (seconds) after drawing back an army does not draw back again.</summary>
    public const int BaitGapSeconds = 90;

    /// <summary>How long (seconds) after the player gives an army a goal it does not draw back from it on its own.</summary>
    public const int BaitGraceSeconds = 30;

    /// <summary>How long (seconds) an army that found no good ground waits before it looks again.</summary>
    public const int BaitLookSeconds = 10;

    /// <summary>Within this many columns of the town it attacks an army does not draw back: the defenders will not come out.</summary>
    public const int BaitTownReach = 32;

    /// <summary>How good (points) ground must be for an army to draw the enemy onto it (see <see cref="BaitGround"/>).</summary>
    public const int BaitScore = 8;

    /// <summary>How far ahead (columns) of a spot, toward the enemy, the way they come is looked at, and how far it spreads each way.</summary>
    public const int FrontAhead = 4, FrontHalf = 3;

    /// <summary>What an army sees of the enemy for choosing its ground: their middle, their average level, the nearest (squared columns), whether any comes at it, their weight and that of their riders.</summary>
    private readonly record struct Field(int X, int Z, int Level, long Near, bool Coming, int Count, long Riders, long Total);

    /// <summary>What the army's player sees of the enemy round its main body (see <see cref="Field"/>); players' soldiers only if <paramref name="playersOnly"/>.</summary>
    private Field ReadField(Army a, bool playersOnly)
    {
        var u = U;
        long r2 = (long)SizeUpRadius * SizeUpRadius, near = long.MaxValue, sx = 0, sz = 0, sy = 0, riders = 0, total = 0;
        int n = 0;
        bool coming = false;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Rout[t] > 0 || !Raider(a.Owner, t)) continue;
            if (playersOnly && u.Owner[t] >= Simulation.WildPlayer) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long d = Dist2(tx, tz, a.PosX, a.PosZ);
            if (d > r2 || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            long p = Power(t);
            if (p == 0) continue;
            total += p;
            if (CombatSystem.Horsed(_sim.Content.Units[u.Def[t]])) riders += p;
            if (d < near) near = d;
            sx += tx;
            sz += tz;
            sy += u.Y[t];
            n++;
            if (!coming && Charges(a, t)) coming = true;
        }
        if (n == 0) return new Field(a.PosX, a.PosZ, 0, long.MaxValue, false, 0, 0, 0);
        return new Field((int)(sx / n), (int)(sz / n), (int)(sy / n), near, coming, n, riders, total);
    }

    // --- Archers on the high ground ---------------------------------------------------------------

    /// <summary>
    /// The army's idle archers take the high ground over the enemy (see the class notes); true if any stands on it or is on
    /// its way. Archers up there, or walking up, are left be by the goal.
    /// </summary>
    private bool Perch(Army a, List<int> body, Field f)
    {
        var u = U;
        var g = _sim.Walkable;
        int floor = f.Level + CombatSystem.HighGround;
        _perches.Clear();
        int up = 0;
        foreach (int i in body)
        {
            var def = _sim.Content.Units[u.Def[i]];
            if (!Skirmisher(def) || _taken.Contains(u.Id[i])) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            // On its way up already: let it get there.
            if (u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && Far(u.OrderX[i], u.OrderZ[i], x, z, 1)
                && g.NearestNode(u.OrderX[i], u.OrderZ[i], floor) is var on && on >= 0 && g.Level(on) >= floor)
            {
                _taken.Add(u.Id[i]);
                _perches.Add(u.OrderX[i] | u.OrderZ[i] << 16);
                up++;
                continue;
            }
            if (u.Y[i] >= floor)
            {
                if (Idle(i) || u.Target[i] != 0) _taken.Add(u.Id[i]); // up there: it stays and shoots
                _perches.Add(x | z << 16);
                up++;
                continue;
            }
            if (!Idle(i)) continue; // shooting already: it does not stop for a better spot
            var spot = PerchFor(x, z, u.Y[i], f, floor);
            if (spot is not var (px, pz)) continue;
            _perches.Add(px | pz << 16);
            Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, px, pz));
            _taken.Add(u.Id[i]);
            up++;
        }
        a.Perched = up;
        return up > 0;
    }

    // Columns (x | z << 16) archers of the army stand on or walk to at this step, so two do not take one.
    private readonly List<int> _perches = new();

    /// <summary>
    /// The column an archer at (x, z) level y walks to for the high ground over the enemy (see the class notes): the highest
    /// natural, dry, safe column within <see cref="PerchReach"/>, walkable from it, at <paramref name="floor"/> or above and
    /// no further from the enemy's middle than it is (or within its reach of them), not taken; then the nearest. Null for none.
    /// </summary>
    private (int X, int Z)? PerchFor(int x, int z, int y, Field f, int floor)
    {
        var g = _sim.Walkable;
        int start = g.NearestNode(x, z, y);
        if (start < 0) return null;
        long now = Dist2(x, z, f.X, f.Z);
        _groundSeen.Clear();
        _groundOpen.Clear();
        _groundSeen.Add(start);
        _groundOpen.Enqueue(start);
        int best = -1, bestLevel = int.MinValue;
        long bestD = long.MaxValue;
        while (_groundOpen.Count > 0)
        {
            int n = _groundOpen.Dequeue();
            for (int d = 0; d < 8; d++)
            {
                int m = g.Step(n, d);
                if (m < 0) continue;
                int mx = g.ColumnX(m), mz = g.ColumnZ(m);
                if (Math.Abs(mx - x) > PerchReach || Math.Abs(mz - z) > PerchReach) continue;
                if (_groundSeen.Add(m)) _groundOpen.Enqueue(m);
            }
            int level = g.Level(n);
            if (level < floor || level < bestLevel || !Natural(n)) continue;
            int cx = g.ColumnX(n), cz = g.ColumnZ(n);
            if (Dist2(cx, cz, f.X, f.Z) > Math.Max(now, (long)SizeUpRadius * SizeUpRadius / 4)) continue;
            if (_perches.Contains(cx | cz << 16)) continue;
            long dist = Dist2(cx, cz, x, z);
            if (level == bestLevel && (dist > bestD || dist == bestD && n > best)) continue;
            (best, bestLevel, bestD) = (n, level, dist);
        }
        return best < 0 ? null : (g.ColumnX(best), g.ColumnZ(best));
    }

    // --- Riders keep to the open ------------------------------------------------------------------

    /// <summary>True if the army has riders that fight worse on rough ground and some enemy it sees stands on rough ground, or a rider of it does.</summary>
    private bool RoughNear(Army a, List<int> body)
    {
        var u = U;
        bool riders = false;
        foreach (int i in body)
        {
            if (!CombatSystem.Horsed(_sim.Content.Units[u.Def[i]])) continue;
            riders = true;
            if (_sim.Combat.InRough(i)) return true;
        }
        if (!riders) return false;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Rout[t] > 0 || !Raider(a.Owner, t)) continue;
            if (Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ) > r2 || Power(t) == 0) continue;
            if (_sim.Vision.SeesUnit(a.Owner, t) && _sim.Combat.InRough(t)) return true;
        }
        return false;
    }

    /// <summary>
    /// The army's riders keep to the open (see the class notes): one going for a foe on rough ground and not yet at grips
    /// turns on the nearest foe it sees in the open; an idle one on rough ground steps out onto the nearest open column.
    /// </summary>
    private void KeepToOpen(Army a, List<int> body)
    {
        var u = U;
        var c = _sim.Combat;
        long r2 = (long)SizeUpRadius * SizeUpRadius;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || !CombatSystem.Horsed(_sim.Content.Units[u.Def[i]])) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (u.Combat[i] == CombatOrder.Attack) continue; // sent at that foe by name: the order stands
            if (u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var on && on >= 0)
            {
                if (!c.InRough(on) || !Far(u.X[on].FloorToInt(), u.Z[on].FloorToInt(), x, z, 2)) continue;
                int best = -1;
                long bestD = long.MaxValue;
                for (int t = 0; t < u.Count; t++)
                {
                    if (u.Rout[t] > 0 || !Raider(a.Owner, t) || Power(t) == 0) continue;
                    int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                    if (Dist2(tx, tz, a.PosX, a.PosZ) > r2) continue;
                    long d = Dist2(tx, tz, x, z);
                    if (d >= bestD || !_sim.Vision.SeesUnit(a.Owner, t) || c.InRough(t)) continue;
                    (best, bestD) = (t, d);
                }
                if (best < 0) continue; // nobody in the open: it fights where it must
                Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, u.Id[best]));
                _taken.Add(u.Id[i]);
                continue;
            }
            if (!Idle(i) || !c.InRough(i)) continue;
            if (OpenNear(x, z, u.Y[i]) is not var (ox, oz)) continue;
            Issue(new MoveCommand(a.Owner, new[] { u.Id[i] }, ox, oz));
            _taken.Add(u.Id[i]);
        }
    }

    /// <summary>The nearest walkable column within <see cref="PerchReach"/> of (x, z) whose ground is not rough, or null.</summary>
    private (int X, int Z)? OpenNear(int x, int z, int y)
    {
        var g = _sim.Walkable;
        int start = g.NearestNode(x, z, y);
        if (start < 0) return null;
        _groundSeen.Clear();
        _groundOpen.Clear();
        _groundSeen.Add(start);
        _groundOpen.Enqueue(start);
        while (_groundOpen.Count > 0)
        {
            int n = _groundOpen.Dequeue();
            int cx = g.ColumnX(n), cz = g.ColumnZ(n);
            if (!g.IsHazard(n) && !_sim.Combat.RoughAt(cx, g.Level(n), cz)) return (cx, cz);
            for (int d = 0; d < 8; d++)
            {
                int m = g.Step(n, d);
                if (m < 0 || Math.Abs(g.ColumnX(m) - x) > PerchReach || Math.Abs(g.ColumnZ(m) - z) > PerchReach) continue;
                if (_groundSeen.Add(m)) _groundOpen.Enqueue(m);
            }
        }
        return null;
    }

    // --- Drawing a stronger enemy onto good ground ------------------------------------------------

    /// <summary>
    /// Whether the army draws the enemy onto good ground at this step (see the class notes): starts it, keeps it up or ends
    /// it. True while it does.
    /// </summary>
    private bool BaitNow(Army a, bool engaged, long ours, ArmyTactic was)
    {
        long tick = _sim.Tick;
        bool baiting = (was & ArmyTactic.Bait) != 0;
        bool barred = !AdaptsNow(a) || a.Committed || a.Acting >= 0 || a.Step != SiegeStep.None || a.Goal == ArmyGoal.Ambush || a.Joint != JointStep.None;
        if (baiting)
        {
            var f = ReadField(a, false);
            bool over = barred || f.Count == 0 || tick >= a.BaitUntil;
            if (!over && !a.BaitSprung && (engaged || f.Near <= (long)BaitNear * BaitNear))
            {
                // They came on: it fights them here, on its ground.
                a.BaitSprung = true;
                a.BaitUntil = tick + (long)BaitFightSeconds * Tps;
            }
            if (over) EndBait(a);
            return !over;
        }
        if (barred || engaged || tick < a.BaitNext || ours <= 0) return false;
        if (Holds(a.Goal) && !Far(a.PosX, a.PosZ, a.StandX, a.StandZ, HoldRadius)) return false; // on its own chosen ground already
        if (a.Goal == ArmyGoal.AttackTown && !Far(a.PosX, a.PosZ, a.X, a.Z, BaitTownReach)) return false;
        var field = ReadField(a, true);
        if (field.Count == 0 || !field.Coming || field.Near < (long)BaitNear * BaitNear) return false;
        long allies = ours + Allies(a, a.PosX, a.PosZ);
        if (field.Total * 100 < allies * BaitPercent || Outmatched(allies, field.Total)) return false;
        var spot = BaitGround(a, field);
        if (spot is not var (x, z, why))
        {
            a.BaitNext = tick + (long)BaitLookSeconds * Tps;
            return false;
        }
        (a.BaitX, a.BaitZ, a.BaitWhy) = (x, z, why);
        a.BaitSprung = false;
        a.BaitUntil = tick + (long)BaitSeconds * Tps;
        a.BaitNext = tick + (long)BaitGapSeconds * Tps;
        a.Baits++;
        _sim.Events.ArmyGround(a.Owner, a.Id, x, z, why);
        return true;
    }

    /// <summary>The army stops drawing the enemy in: it takes up its goal again at once.</summary>
    private static void EndBait(Army a)
    {
        a.BaitSprung = false;
        a.Fresh = true;
    }

    /// <summary>
    /// The army on the ground it draws the enemy onto: its main body marches there facing them when it starts and walks
    /// back to it when strayed; the rest stand, fighting what comes (once the enemy came on, as far as twice its hold radius).
    /// </summary>
    private void HoldBait(Army a, List<int> body, Field f, bool start)
    {
        var u = U;
        var go = new List<int>();
        int reach = a.BaitSprung ? 2 * HoldRadius : HoldRadius;
        foreach (int i in body)
        {
            if (_taken.Contains(u.Id[i]) || _sim.Content.Units[u.Def[i]].SiegeTower) continue;
            if (u.Combat[i] == CombatOrder.Attack && u.Target[i] != 0) continue; // sent at a foe by name: the order stands
            _taken.Add(u.Id[i]);
            if (start || Idle(i) && Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.BaitX, a.BaitZ, reach)) go.Add(i);
        }
        if (go.Count == 0) return;
        int fx = f.Count > 0 ? f.X : a.BaitX + a.BaitX - a.PosX, fz = f.Count > 0 ? f.Z : a.BaitZ + a.BaitZ - a.PosZ;
        bool formation = a.Formation;
        a.Formation = true; // a line facing them, its foot in front and its archers behind
        March(a, go, a.BaitX, a.BaitZ, fx, fz);
        a.Formation = formation;
    }

    /// <summary>
    /// The best ground within <see cref="BaitReach"/> of the army's main body to draw the enemy onto (see the class notes),
    /// over ground it can walk to, on its own side away from the enemy, natural, dry, safe, with room round it and never
    /// below the enemy. Points: 3 a level up to 5 for standing <see cref="CombatSystem.HighGround"/> or more over the enemy;
    /// for a narrow way in (the columns walkable at its level in the square <see cref="FrontAhead"/> ahead of it toward the
    /// enemy, <see cref="FrontHalf"/> each way), a point for every four fewer than 49, from 14 fewer; against riders (a
    /// fifth of their weight or more), a point for every four rough columns in that square; less a point for every three
    /// columns from the army. The best of at least <see cref="BaitScore"/> before the distance wins, and why; null for none.
    /// </summary>
    private (int X, int Z, GroundWhy Why)? BaitGround(Army a, Field f)
    {
        var g = _sim.Walkable;
        int start = g.NearestNode(a.PosX, a.PosZ, -1);
        if (start < 0) return null;
        bool riders = f.Riders * 5 >= f.Total;
        long ex = f.X - a.PosX, ez = f.Z - a.PosZ;
        _groundSeen.Clear();
        _groundOpen.Clear();
        _groundSeen.Add(start);
        _groundOpen.Enqueue(start);
        int best = -1, bestScore = int.MinValue;
        var bestWhy = GroundWhy.None;
        while (_groundOpen.Count > 0)
        {
            int n = _groundOpen.Dequeue();
            int room = 0;
            for (int d = 0; d < 8; d++)
            {
                int m = g.Step(n, d);
                if (m < 0) continue;
                room++;
                if (Math.Abs(g.ColumnX(m) - a.PosX) > BaitReach || Math.Abs(g.ColumnZ(m) - a.PosZ) > BaitReach) continue;
                if (_groundSeen.Add(m)) _groundOpen.Enqueue(m);
            }
            int level = g.Level(n), cx = g.ColumnX(n), cz = g.ColumnZ(n);
            if (room < GroundRoom || level < f.Level || (cx - a.PosX) * ex + (cz - a.PosZ) * ez > 0 || !Natural(n)) continue;
            var why = GroundWhy.None;
            int height = level - f.Level, score = 0;
            if (height >= CombatSystem.HighGround)
            {
                score += 3 * Math.Min(height, 5);
                why |= GroundWhy.Height;
            }
            var (open, rough) = Front(cx, cz, level, f.X, f.Z, riders);
            int shut = (2 * FrontHalf + 1) * (2 * FrontHalf + 1) - open;
            if (shut >= 14)
            {
                score += shut / 4;
                why |= GroundWhy.Narrow;
            }
            if (riders && rough >= 4)
            {
                score += rough / 4;
                why |= GroundWhy.Rough;
            }
            if (score < BaitScore) continue;
            score -= (int)(IntMath.ISqrt(Dist2(cx, cz, a.PosX, a.PosZ)) / 3);
            if (score < bestScore || score == bestScore && n > best) continue;
            (best, bestScore, bestWhy) = (n, score, why);
        }
        return best < 0 ? null : (g.ColumnX(best), g.ColumnZ(best), bestWhy);
    }

    /// <summary>
    /// The way the enemy at (ex, ez) comes at column (x, z) level y: in the square <see cref="FrontAhead"/> columns ahead of
    /// it toward them, how many columns have ground to stand on within 3 levels of y, and (if <paramref name="rough"/>) how
    /// many of those are rough for a rider.
    /// </summary>
    private (int Open, int Rough) Front(int x, int z, int y, int ex, int ez, bool rough)
    {
        var g = _sim.Walkable;
        long dx = ex - x, dz = ez - z;
        long len = Math.Max(1, IntMath.ISqrt(dx * dx + dz * dz));
        int mx = x + (int)(dx * FrontAhead / len), mz = z + (int)(dz * FrontAhead / len);
        int open = 0, bad = 0;
        for (int oz = -FrontHalf; oz <= FrontHalf; oz++)
        for (int ox = -FrontHalf; ox <= FrontHalf; ox++)
        {
            int n = g.NearestNode(mx + ox, mz + oz, y);
            if (n < 0 || Math.Abs(g.Level(n) - y) > 3) continue;
            open++;
            if (rough && (g.IsWet(n) || _sim.Combat.RoughAt(mx + ox, g.Level(n), mz + oz))) bad++;
        }
        return (open, bad);
    }

    /// <summary>What makes ground good, in a few words for the player ("the high ground", "a narrow way", "woods before it").</summary>
    public static string GroundWords(GroundWhy why)
    {
        var parts = new List<string>();
        if ((why & GroundWhy.Height) != 0) parts.Add("the high ground, so they must fight uphill");
        if ((why & GroundWhy.Narrow) != 0) parts.Add("a narrow way, so they come at its line a few at a time");
        if ((why & GroundWhy.Rough) != 0) parts.Add("rough ground before it, so their riders must charge through woods and bog");
        return parts.Count == 0 ? "better ground" : string.Join(" and ", parts);
    }

    /// <summary>The kind of ground, as a short name ("hill", "gap", "woods"), for the army panel.</summary>
    public static string GroundName(GroundWhy why) =>
        (why & GroundWhy.Height) != 0 ? "the hill" : (why & GroundWhy.Narrow) != 0 ? "the narrow way" : (why & GroundWhy.Rough) != 0 ? "the ground behind the woods" : "its ground";
}
