using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Boss fights (see "Boss fights" under Monsters and taming in docs/rules.md; <c>"boss"</c> on a monster in
/// data/units.json, <see cref="BossDef"/>): the stone giant, the cave wyrm, the hydra and the warlord fight with
/// telegraphed moves, change as they weaken, and can be answered.
/// <list type="bullet">
/// <item><b>Telegraphed moves</b> (<see cref="BossDef.Moves"/>): now and then a wild boss in a fight stops and winds up
/// (<see cref="BossMoveDef.WindupTicks"/>) while a ring on the ground shows where its move will land: round the foe it
/// fights, round itself, or on the furthest foe within its reach (the archers at the back). Then every foe standing in the
/// ring takes the move's blow, and may be knocked down.</item>
/// <item><b>Cracked open</b>: a move with <see cref="BossMoveDef.ExposedTicks"/> leaves the boss standing spent for that
/// long, neither walking nor striking; its armour counts for nothing then and it takes <see cref="BossDef.OpenPercent"/>
/// more damage. That is the moment to pile in.</item>
/// <item><b>Wounded</b>: at <see cref="BossDef.WoundedAt"/> percent of its hit points the boss changes for good: it strikes
/// faster, may lose armour, may call up others (<see cref="BossDef.Summon"/>) and uses its moves kept for the end. The
/// players with units near it are told (<see cref="GameEventKind.BossWounded"/>).</item>
/// <item><b>Answers</b>: a player's soldier standing in a ring steps out of it on its own once it has seen the wind-up
/// (<see cref="ReactTicks"/>; battle sense, as archers step back from melee), unless holding its ground, in a shield wall,
/// on a wall, or walking where it was sent. A boss staggered while it winds up (the Dwarves' Staggering blows) loses the
/// move. A hero's finisher on a boss that is cracked open or under the finisher's mark is a crushing blow
/// (<see cref="BossFinishPercent"/> of its hit points, at most once every <see cref="BossFinishTicks"/> for each boss),
/// not a kill: it breaks the boss's wind-up and staggers it.</item>
/// </list>
/// A boss a player tamed or keeps fights as an ordinary unit. All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Ticks a soldier needs to see a boss winding up before it steps out of the ring.</summary>
    public const int ReactTicks = 6;

    /// <summary>Columns beyond the ring's edge a soldier steps out to.</summary>
    public static readonly Fix64 DodgeMargin = Fix64.FromRatio(3, 2);

    /// <summary>Levels up or down from the ring's middle a move reaches.</summary>
    public const int MoveHeight = 3;

    /// <summary>A "far" move lands on a foe at least this many columns from the boss.</summary>
    public const int FarAtLeast = 6;

    /// <summary>Percent of a boss's hit points a hero's finisher takes off at once.</summary>
    public const int BossFinishPercent = 8;

    /// <summary>Ticks between one hero finisher on a boss and the next (by any hero).</summary>
    public const int BossFinishTicks = 10 * Tps;

    /// <summary>Ticks a hero's finisher staggers a boss.</summary>
    public const int BossFinishStun = Tps;

    /// <summary>How far (columns) from a boss as it is wounded a player's units have to be for the player to be told.</summary>
    public const int BossTellRadius = 32;

    /// <summary>A boss's fight as it stands (see the class notes).</summary>
    private sealed class BossState
    {
        public required int Id;
        /// <summary>The tick each move can next be used; 0 until the boss first fights.</summary>
        public required long[] Ready;
        public bool Wounded;
        /// <summary>The move it winds up now (index in <see cref="BossDef.Moves"/>), or -1.</summary>
        public int Move = -1;
        public Fix64 X, Z;
        public int Y;
        public long Began, Lands;
        /// <summary>The tick it is no longer cracked open.</summary>
        public long OpenUntil;
        /// <summary>The tick a hero's finisher can next land a crushing blow on it.</summary>
        public long FinishReady;
    }

    /// <summary>A boss winding up a move: where it will land and when (for drawing and for the soldiers stepping out).</summary>
    public readonly record struct BossWindup(int Boss, BossMoveDef Move, Fix64 X, int Y, Fix64 Z, long Began, long Lands);

    /// <summary>A boss's move that landed: where, and how many it struck (for drawing; not part of the state).</summary>
    public readonly record struct BossLanding(long Tick, int Boss, BossMoveDef Move, Fix64 X, int Y, Fix64 Z, int Struck);

    // By the boss's unit id, so they are worked through in the same order everywhere.
    private readonly SortedDictionary<int, BossState> _bosses = new();
    private readonly List<BossWindup> _windups = new();
    private readonly List<BossLanding> _landings = new();
    private readonly List<int> _inRing = new();
    private readonly List<int> _goneBosses = new();

    /// <summary>The bosses winding up a move now.</summary>
    public IReadOnlyList<BossWindup> Windups => _windups;

    /// <summary>Ticks a boss's move that landed is kept in <see cref="Landings"/> (for drawing its blast and dust settling).</summary>
    public const int LandingTicks = 30;

    /// <summary>The bosses' moves that landed in the last <see cref="LandingTicks"/> ticks, oldest first.</summary>
    public IReadOnlyList<BossLanding> Landings => _landings;

    /// <summary>Bosses' moves that landed since the match began.</summary>
    public long BossMoves { get; private set; }
    /// <summary>Units struck by bosses' moves since the match began.</summary>
    public long BossMoveHits { get; private set; }
    /// <summary>Times a player's soldier stepped out of a boss's ring since the match began.</summary>
    public long Dodges { get; private set; }
    /// <summary>Bosses' moves broken off by a stagger or a hero's finisher since the match began.</summary>
    public long BossInterrupts { get; private set; }
    /// <summary>Crushing blows heroes' finishers dealt bosses since the match began.</summary>
    public long BossFinishers { get; private set; }

    /// <summary>True if unit i is a boss fighting as one: a wild monster with a <see cref="BossDef"/>, or a colossus (CombatSystem.Colossi.cs).</summary>
    public bool IsBoss(int i) => (uint)i < (uint)U.Count && Def(i) is { Boss: not null } d && (U.Owner[i] == Simulation.WildPlayer || d.Colossus != null);

    /// <summary>True if boss i stands cracked open after a move now.</summary>
    public bool IsOpen(int i) => (uint)i < (uint)U.Count && _bosses.TryGetValue(U.Id[i], out var b) && b.OpenUntil > _sim.Tick;

    /// <summary>True if boss i has been wounded (its last stand).</summary>
    public bool IsWounded(int i) => (uint)i < (uint)U.Count && _bosses.TryGetValue(U.Id[i], out var b) && b.Wounded;

    /// <summary>The move boss i winds up now, or null.</summary>
    public BossMoveDef? WindingUp(int i) =>
        (uint)i < (uint)U.Count && _bosses.TryGetValue(U.Id[i], out var b) && b.Move >= 0 ? Def(i).Boss!.Moves[b.Move] : null;

    /// <summary>True if unit i is stepping out of a boss's ring now (the army leaves it be).</summary>
    public bool Dodging(int i) => (uint)i < (uint)U.Count && U.Kite[i] > 0 && U.Order[i] == UnitOrder.Move && _windups.Count > 0;

    /// <summary>Unit i's armour on a part after its boss fight: less once wounded.</summary>
    private int BossArmour(int i, int armour)
    {
        if (armour <= 0 || _bosses.Count == 0 || !_bosses.TryGetValue(U.Id[i], out var b)) return armour;
        return b.Wounded ? Math.Max(0, armour - Def(i).Boss!.WoundedArmour) : armour;
    }

    /// <summary>A hit's damage on unit t after its boss fight: more while cracked open.</summary>
    private int Opened(int t, int damage)
    {
        if (damage <= 0 || _bosses.Count == 0 || !_bosses.TryGetValue(U.Id[t], out var b) || b.OpenUntil <= _sim.Tick) return damage;
        return damage * (100 + Def(t).Boss!.OpenPercent) / 100;
    }

    /// <summary>The ticks until unit i strikes again after a blow: fewer for a wounded boss.</summary>
    private int BossPace(int i, int ticks)
    {
        if (_bosses.Count == 0 || !_bosses.TryGetValue(U.Id[i], out var b) || !b.Wounded) return ticks;
        return Math.Max(1, ticks * 100 / (100 + Def(i).Boss!.WoundedFaster));
    }

    /// <summary>
    /// A hero's finisher on boss t (see <see cref="FinishOff"/>): a crushing blow if the boss is cracked open or left at or
    /// under the finisher's mark, and none has landed on it lately; it breaks the boss's wind-up and staggers it. Returns
    /// the damage the blow deals.
    /// </summary>
    private int FinishBoss(int i, int t, int damage, int left, int percent)
    {
        var u = U;
        if (!_bosses.TryGetValue(u.Id[t], out var b) || b.FinishReady > _sim.Tick) return damage;
        int max = _sim.MaxHpOf(t);
        if (b.OpenUntil <= _sim.Tick && (long)left * 100 > (long)max * percent) return damage;
        b.FinishReady = _sim.Tick + BossFinishTicks;
        if (b.Move >= 0)
        {
            b.Move = -1;
            BossInterrupts++;
        }
        u.Stunned[t] = Math.Max(u.Stunned[t], BossFinishStun);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], BossFinishStun);
        BossFinishers++;
        _finishes.Add(new Finish(_sim.Tick, u.Id[i], u.Id[t], u.X[t], u.Y[t], u.Z[t], Boss: true));
        return damage + max * BossFinishPercent / 100;
    }

    /// <summary>
    /// Each tick, before the units fight: every wild boss is wounded once it is low, winds up a move when one is ready and
    /// a foe is where it lands, lands the move it wound up, and the player's soldiers in its ring step out.
    /// </summary>
    private void StepBosses()
    {
        var u = U;
        long tick = _sim.Tick;
        int old = 0;
        while (old < _landings.Count && _landings[old].Tick <= tick - LandingTicks) old++;
        _landings.RemoveRange(0, old);
        _windups.Clear();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || Def(i).Boss is not { } boss) continue;
            if (Def(i).Colossus is { } colossus) Arrived(i, colossus); // its first step (CombatSystem.Colossi.cs)
            else if (u.Owner[i] != Simulation.WildPlayer) continue;
            if (!_bosses.TryGetValue(u.Id[i], out var b))
            {
                _bosses[u.Id[i]] = b = new BossState { Id = u.Id[i], Ready = new long[boss.Moves.Length] };
                // One already low when first met (a test, a scenario) is wounded quietly: nothing called up, nobody told.
                b.Wounded = boss.WoundedAt > 0 && (long)u.Hp[i] * 100 <= (long)_sim.MaxHpOf(i) * boss.WoundedAt;
            }
            StepBoss(i, boss, b, tick);
            if (b.Move >= 0) _windups.Add(new BossWindup(b.Id, boss.Moves[b.Move], b.X, b.Y, b.Z, b.Began, b.Lands));
        }
        // Forget bosses that died or are no longer wild.
        if (tick % Tps == 0)
        {
            _goneBosses.Clear();
            foreach (var (id, _) in _bosses)
                if (u.IndexOf(id) is var k && (k < 0 || u.Hp[k] <= 0 || !IsBoss(k))) _goneBosses.Add(id);
            foreach (int id in _goneBosses) _bosses.Remove(id);
        }
        if (_grounding.Count > 0 && tick % Tps == 0) StepGrounding(); // flyers brought down (CombatSystem.Dragon.cs)
        foreach (var w in _windups) Dodge(w, tick);
    }

    private void StepBoss(int i, BossDef boss, BossState b, long tick)
    {
        var u = U;
        if (!b.Wounded && boss.WoundedAt > 0 && (long)u.Hp[i] * 100 <= (long)_sim.MaxHpOf(i) * boss.WoundedAt) Wounded(i, boss, b);
        bool fighting = u.Target[i] != 0 || u.TargetBuilding[i] != 0;
        if (u.Subdued[i] || u.Rout[i] > 0 || u.Asleep[i] > 0 || u.Penned[i] != 0 || u.Molting[i] > 0)
        {
            b.Move = -1;
            return;
        }
        if (b.Move >= 0)
        {
            if (u.Staggered[i] > 0)
            {
                // Staggered in its wind-up (the Dwarves' Staggering blows): the move is lost.
                b.Move = -1;
                BossInterrupts++;
                return;
            }
            if (tick < b.Lands)
            {
                u.Stunned[i] = Math.Max(u.Stunned[i], 2);
                u.Cooldown[i] = Math.Max(u.Cooldown[i], 2);
                return;
            }
            var move = boss.Moves[b.Move];
            b.Move = -1;
            Land(i, move, b);
            if (move.ExposedTicks > 0)
            {
                b.OpenUntil = tick + move.ExposedTicks;
                u.Stunned[i] = Math.Max(u.Stunned[i], move.ExposedTicks);
                u.Cooldown[i] = Math.Max(u.Cooldown[i], move.ExposedTicks);
            }
            return;
        }
        if (!fighting || b.OpenUntil > tick || u.Stunned[i] > 0) return;
        for (int m = 0; m < boss.Moves.Length; m++)
        {
            var move = boss.Moves[m];
            if (move.Wounded && !b.Wounded) continue;
            if (b.Ready[m] == 0) b.Ready[m] = tick + move.FirstTicks;
            if (tick < b.Ready[m]) continue;
            if (!Aim(i, move, out var x, out int y, out var z)) continue;
            b.Move = m;
            (b.X, b.Y, b.Z) = (x, y, z);
            b.Began = tick;
            b.Lands = tick + move.WindupTicks;
            b.Ready[m] = tick + move.EveryTicks;
            u.Stunned[i] = Math.Max(u.Stunned[i], move.WindupTicks);
            u.Cooldown[i] = Math.Max(u.Cooldown[i], move.WindupTicks);
            return;
        }
    }

    /// <summary>Where boss i's move lands now, if a foe is there to take it.</summary>
    private bool Aim(int i, BossMoveDef move, out Fix64 x, out int y, out Fix64 z)
    {
        var u = U;
        // A flyer's moves land on the ground under it, not up in the air where it is.
        int floor = Def(i).Flies ? _sim.Movement.GroundUnder(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) : u.Y[i];
        (x, y, z) = (u.X[i], floor, u.Z[i]);
        if (move.At == BossAim.Self)
        {
            Near(x, y, z, move.Radius, MoveHeight, u.Owner[i], allies: false, _inRing);
            _inRing.RemoveAll(j => Spared(j));
            return _inRing.Count > 0;
        }
        Fix64 reach = move.Range + move.Radius;
        if (move.At == BossAim.Foe && u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var t && t >= 0 && !Spared(t) && Within(i, t, reach))
        {
            (x, y, z) = Clamped(i, u.X[t], u.Y[t], u.Z[t], move.Range);
            return true;
        }
        // Fire with no foe to aim at falls on the building it batters (CombatSystem.Dragon.cs).
        if (move.Burns > 0 && u.Target[i] == 0 && u.TargetBuilding[i] != 0 && _sim.Buildings.Get(u.TargetBuilding[i]) is { } tb
            && tb.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= reach.FloorToInt())
        {
            (x, y, z) = Clamped(i, Fix64.FromInt(tb.X + tb.MaxX + 1) / 2, tb.Y, Fix64.FromInt(tb.Z + tb.MaxZ + 1) / 2, move.Range);
            return true;
        }
        Near(u.X[i], floor, u.Z[i], reach, MoveHeight + 2, u.Owner[i], allies: false, _inRing);
        int best = -1;
        Fix64 bestD = Fix64.Zero;
        Fix64 far2 = Fix64.FromInt(FarAtLeast * FarAtLeast);
        foreach (int j in _inRing)
        {
            if (Spared(j)) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            Fix64 d = dx * dx + dz * dz;
            if (move.At == BossAim.Far && d < far2) continue;
            bool better = best < 0 || (move.At == BossAim.Far ? d > bestD : d < bestD) || (d == bestD && u.Id[j] < u.Id[best]);
            if (!better) continue;
            best = j;
            bestD = d;
        }
        if (best < 0) return false;
        (x, y, z) = Clamped(i, u.X[best], u.Y[best], u.Z[best], move.Range);
        return true;
    }

    /// <summary>The point (x, z) brought within <paramref name="range"/> of boss i.</summary>
    private (Fix64 X, int Y, Fix64 Z) Clamped(int i, Fix64 x, int y, Fix64 z, Fix64 range)
    {
        var u = U;
        Fix64 dx = x - u.X[i], dz = z - u.Z[i];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= range || len <= Fix64.Zero) return (x, y, z);
        return (u.X[i] + dx * range / len, y, u.Z[i] + dz * range / len);
    }

    /// <summary>
    /// True if a boss's move passes unit j by: up in the air, aboard, an illusion, or a hero fighting a duel (its ring is
    /// let be, as it is by everyone else: see CombatSystem.Duels.cs).
    /// </summary>
    private bool Spared(int j)
    {
        var u = U;
        return u.Hp[j] <= 0 || Aloft(j) || u.Aboard[j] != 0 || u.Illusion[j] > 0 || u.Subdued[j] || InDuel(j);
    }

    /// <summary>Boss i's move lands: every foe in its ring takes the blow.</summary>
    private void Land(int i, BossMoveDef move, BossState b)
    {
        var u = U;
        Near(b.X, b.Y, b.Z, move.Radius, MoveHeight, u.Owner[i], allies: false, _inRing);
        int struck = 0;
        foreach (int j in _inRing)
        {
            if (Spared(j)) continue;
            var target = Def(j);
            var part = Location(i, j);
            int damage = Tender(j, Body.Damage(move.Damage, target.Body, part, move.Attack, Armour(j, part)));
            damage = Warded(j, damage);
            damage = RankedGuard(j, damage);
            _pending[j] += damage;
            int w = j * Body.Parts + (int)part;
            u.Wounds[w] = (byte)Math.Min(255, u.Wounds[w] + damage);
            if (Body.Bleeds(move.Attack) && target.Bleeds)
            {
                Cut(j, (int)part, damage);
                u.Cutter[j] = u.Id[i];
            }
            if (move.DownTicks > 0 && !target.Machine && !target.IsBoat)
            {
                // Away from the middle of the ring, or from the boss for one right under the blow.
                Fix64 dx = u.X[j] - b.X, dz = u.Z[j] - b.Z;
                bool under = dx * dx + dz * dz < Fix64.Half * Fix64.Half;
                KnockDown(j, move.DownTicks, under ? u.X[i] : b.X, under ? u.Z[i] : b.Z, move);
            }
            if (_hitBy[j] == 0) _hitBy[j] = u.Id[i];
            struck++;
        }
        if (move.Burns > 0) Burn(move, b.X, b.Y, b.Z, U.Owner[i]); // fire (CombatSystem.Dragon.cs)
        BossMoves++;
        BossMoveHits += struck;
        _landings.Add(new BossLanding(_sim.Tick, u.Id[i], move, b.X, b.Y, b.Z, struck));
    }

    /// <summary>Boss i is low: it is wounded for good, calls up its kin and the players near are told.</summary>
    private void Wounded(int i, BossDef boss, BossState b)
    {
        var u = U;
        b.Wounded = true;
        if (boss.Summon is { } kin && boss.SummonCount > 0)
        {
            var called = new List<int>();
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            for (int n = 0; n < boss.SummonCount; n++)
            {
                // Round the boss, two or three columns off, spread evenly.
                int angle = n * 8 / boss.SummonCount;
                int sx = x + (int)SummonRing[angle * 2], sz = z + (int)SummonRing[angle * 2 + 1];
                if (sx < 0 || sz < 0 || sx >= _sim.World.SizeX || sz >= _sim.World.SizeZ) continue;
                int id = _sim.SpawnUnit(Simulation.WildPlayer, kin.Id, sx, sz, u.Y[i]);
                if (id > 0) called.Add(id);
            }
            if (called.Count > 0 && u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var t && t >= 0)
                _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, called.ToArray(), u.X[t].FloorToInt(), u.Z[t].FloorToInt()));
        }
        // The players with units near are told.
        var told = new bool[Simulation.WildPlayer];
        Fix64 r = Fix64.FromInt(BossTellRadius);
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p >= Simulation.WildPlayer || told[p] || u.Hp[j] <= 0 || !Within(i, j, r)) continue;
            told[p] = true;
            _sim.Events.BossWounded(p, i);
        }
    }

    private static readonly int[] SummonRing = { 3, 0, 2, 2, 0, 3, -2, 2, -3, 0, -2, -2, 0, -3, 2, -2 };

    /// <summary>
    /// A boss winds up a move: once they have seen it (<see cref="ReactTicks"/>), the player's units in its ring that are
    /// free to step out of it walk to just past its edge, straight away from its middle, and stay out until it lands.
    /// </summary>
    private void Dodge(BossWindup w, long tick)
    {
        long seen = tick - w.Began;
        if (seen < ReactTicks || (seen - ReactTicks) % 4 != 0 || tick >= w.Lands) return;
        var u = U;
        int boss = u.IndexOf(w.Boss);
        if (boss < 0) return;
        Near(w.X, w.Y, w.Z, w.Move.Radius + Fix64.Half, MoveHeight, u.Owner[boss], allies: false, _inRing);
        foreach (int j in _inRing)
        {
            if (!FreeToDodge(j)) continue;
            Fix64 dx = u.X[j] - w.X, dz = u.Z[j] - w.Z;
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            if (len < Fix64.Half)
            {
                // Right under it: away from the boss, or any way if it is the boss's own ring.
                (dx, dz) = (u.X[j] - u.X[boss], u.Z[j] - u.Z[boss]);
                len = Fix64.Sqrt(dx * dx + dz * dz);
                if (len < Fix64.Half) (dx, dz, len) = ((u.Id[j] & 1) == 0 ? Fix64.One : -Fix64.One, Fix64.Zero, Fix64.One);
            }
            Fix64 reach = w.Move.Radius + DodgeMargin;
            if (!Dive(j, w.X, w.Z, dx / len, dz / len, reach)) continue;
            u.Kite[j] = (int)Math.Min(int.MaxValue, w.Lands - tick + 2);
            Dodges++;
        }
    }

    /// <summary>True if the player's unit j steps out of a boss's ring on its own: free, on its feet, not holding or sent somewhere.</summary>
    private bool FreeToDodge(int j)
    {
        var u = U;
        if (!Sensible(j) || Spared(j) || u.Rout[j] > 0 || Rooted(j) || u.Penned[j] != 0 || u.RunStage[j] != 0) return false;
        var def = Def(j);
        if (def.Machine || def.IsBoat || def.Speed <= Fix64.Zero) return false;
        if (u.Kite[j] > 0 && u.Order[j] == UnitOrder.Move) return false; // already stepping out
        if (u.Order[j] == UnitOrder.Move && !u.FightsOnTheWay(j)) return false; // walking where it was sent
        if (u.Job[j] == UnitJob.Tunnel || u.Stance[j] == UnitStance.Hold || HoldsGround(j, u.Combat[j]) || _sim.Economy.WallUnder(j) != null) return false;
        return true;
    }

    /// <summary>Sends unit j to <paramref name="reach"/> columns from (cx, cz) along (nx, nz), or a turn either side if it cannot stand there.</summary>
    private bool StepOut(int j, Fix64 cx, Fix64 cz, Fix64 nx, Fix64 nz, Fix64 reach)
    {
        var u = U;
        // Straight out, then an eighth of a turn either way, then a quarter.
        Fix64 c = Fix64.FromRatio(707, 1000);
        Span<(Fix64, Fix64)> ways = stackalloc (Fix64, Fix64)[]
        {
            (nx, nz),
            (nx * c - nz * c, nx * c + nz * c),
            (nx * c + nz * c, nz * c - nx * c),
            (-nz, nx),
            (nz, -nx),
        };
        foreach (var (wx, wz) in ways)
        {
            int gx = (cx + wx * reach).FloorToInt(), gz = (cz + wz * reach).FloorToInt();
            if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) continue;
            var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[j]);
            if (Math.Abs(sy - u.Y[j]) > 2 || Math.Abs(sx - gx) > 1 || Math.Abs(sz - gz) > 1) continue;
            _sim.SendUnit(j, sx, sz, sy);
            return true;
        }
        return false;
    }

    private void HashBosses(Action<long> mix)
    {
        mix(_bosses.Count);
        foreach (var (id, b) in _bosses)
        {
            mix(id);
            mix(b.Wounded ? 1 : 0);
            mix(b.Move);
            mix(b.X.Raw);
            mix(b.Z.Raw);
            mix(b.Y);
            mix(b.Lands);
            mix(b.OpenUntil);
            mix(b.FinishReady);
            foreach (long r in b.Ready) mix(r);
        }
        mix(Dodges);
        mix(BossMoves);
    }
}
