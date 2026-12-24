using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a side has learned (see <see cref="GameEventKind.ArmyLearned"/>).</summary>
public enum ArmyLesson : byte
{
    /// <summary>A rival lies in wait at a place: its armies march round it.</summary>
    Trap,
    /// <summary>A rival keeps coming at one of its towns from the same side.</summary>
    Approach,
    /// <summary>A rival keeps killing its soldiers with one kind of troops (or spells).</summary>
    Bane,
}

/// <summary>
/// A place where a rival has lain in wait for the player's soldiers (see <see cref="ArmySystem.Traps"/>): its middle
/// (column X, Z), how many times it was sprung on them there or found there, and when last.
/// </summary>
public sealed class LearnedTrap
{
    public int Rival { get; internal set; }
    public int X { get; internal set; }
    public int Z { get; internal set; }
    public int Times { get; internal set; }
    public long Last { get; internal set; }
    /// <summary>True once it is <see cref="ArmySystem.TrapTimes"/> or more: the player's armies march round it.</summary>
    public bool Avoided => Times >= ArmySystem.TrapTimes;
}

/// <summary>
/// Battle lessons (see "Battle lessons" under Armies in docs/rules.md): each side keeps, for the match, a short record of
/// what its rivals have done to it, and only what it could see itself: where a rival's ambush was sprung on its soldiers
/// or found by them, which side a rival's raids on its towns come from, and what kinds of the rival's troops did the
/// killing among its soldiers that fell where it saw the killer. Ambushed twice at one place (or found lying in wait
/// there), its armies march round it from then on (it is one more danger for safe marches, <see cref="Perils"/>), and the
/// player is told. Computer players read the rest (AiPlayer.Leader.cs, AiPlayer.Ambush.cs), so that a trick repeated
/// stops working. Old lessons fade: a trap not sprung again for <see cref="TrapForgetSeconds"/> is forgotten, and the
/// tallies halve every <see cref="FadeSeconds"/>. Lessons only change what armies are told through the commands a player
/// could give, so a replay learns the same again. The cost is a look round the town halls every
/// <see cref="ApproachSeconds"/> and the deaths of the last second.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Times ambushed (or found lying in wait) at one place before the player's armies march round it.</summary>
    public const int TrapTimes = 2;
    /// <summary>Ambushes within this many columns of one another are at the same place.</summary>
    public const int TrapMerge = 16;
    /// <summary>How far round a trap (columns) an army that learned it keeps off.</summary>
    public const int TrapPeril = 18;
    /// <summary>A trap not sprung (or found) again for this long (seconds) is forgotten.</summary>
    public const int TrapForgetSeconds = 10 * 60;
    /// <summary>The most traps a player remembers; the oldest goes first.</summary>
    public const int MaxTraps = 8;
    /// <summary>The tallies of raids and losses halve every this many seconds, so the newest habits count most.</summary>
    public const int FadeSeconds = 5 * 60;
    /// <summary>How often (seconds) it looks round its town halls for a rival's raid.</summary>
    public const int ApproachSeconds = 2;
    /// <summary>Soldiers of one rival seen at a town (within <see cref="DefendRadius"/> of its hall) that make a raid.</summary>
    public const int RaidMin = 3;
    /// <summary>A raid on a town by a rival not seen there for this long (seconds) is a new raid.</summary>
    public const int RaidGapSeconds = 60;
    /// <summary>Raids from one side before it counts as that rival's way in (<see cref="Approach"/>).</summary>
    public const int ApproachTimes = 2;
    /// <summary>Losses (after fading) before one kind of troops counts as that rival's bane (<see cref="Bane"/>).</summary>
    public const int BaneMin = 4;
    /// <summary>The share (percent) of the losses one kind of troops must have dealt to be the bane.</summary>
    public const int BanePercent = 40;
    /// <summary>Compass sides a raid comes from.</summary>
    public const int Sides = 8;

    /// <summary>
    /// True (the default) if the sides learn from their battles. Off, nothing is learned; for comparing matches with and
    /// without it (the match runner's <c>--no-lessons</c>).
    /// </summary>
    public bool Learns { get; set; } = LearnInNewMatches;

    /// <summary>
    /// Whether new matches learn (<see cref="Learns"/>): only the match runner's <c>--no-lessons</c> turns it off, once, for
    /// the whole run (the match and its replays alike), so that matches with and without it can be compared.
    /// </summary>
    public static bool LearnInNewMatches { get; set; } = true;

    private sealed class Lessons
    {
        public readonly List<LearnedTrap> Traps = new();
        /// <summary>Losses by the killer's rival (first index) and role (second), times 2 so halving keeps some.</summary>
        public readonly int[,] Banes = new int[Simulation.WildPlayer, CombatRules.RoleCount];
        /// <summary>Raids by rival and the side they came from.</summary>
        public readonly int[,] Raids = new int[Simulation.WildPlayer, Sides];
        /// <summary>The bane and way in last told of, by rival (-1: none).</summary>
        public readonly int[] ToldBane = Filled(-1), ToldApproach = Filled(-1);
        /// <summary>When a rival was last seen raiding a town: key hall id, rival.</summary>
        public readonly SortedDictionary<(int Hall, int Rival), long> RaidSeen = new();

        private static int[] Filled(int v)
        {
            var a = new int[Simulation.WildPlayer];
            Array.Fill(a, v);
            return a;
        }
    }

    private readonly SortedDictionary<int, Lessons> _lessons = new();
    private long _lessonDeathsTo = -1;

    private Lessons LessonsOf(int player)
    {
        if (!_lessons.TryGetValue(player, out var l)) _lessons[player] = l = new Lessons();
        return l;
    }

    private static bool APlayer(int p) => p >= 0 && p < Simulation.WildPlayer;

    /// <summary>The traps the player has learned of (any rival), oldest first.</summary>
    public IReadOnlyList<LearnedTrap> Traps(int player) =>
        _lessons.TryGetValue(player, out var l) ? l.Traps : Array.Empty<LearnedTrap>();

    /// <summary>
    /// The player's soldiers were caught in (or found) <paramref name="rival"/>'s ambush at (x, z). The second time at one
    /// place its armies learn to march round it, and the player is told.
    /// </summary>
    internal void LearnTrap(int player, int rival, int x, int z)
    {
        if (!Learns || !APlayer(player) || !APlayer(rival) || player == rival) return;
        var l = LessonsOf(player);
        long tick = _sim.Tick;
        LearnedTrap? trap = null;
        foreach (var t in l.Traps)
            if (t.Rival == rival && !Far(t.X, t.Z, x, z, TrapMerge)) { trap = t; break; }
        if (trap == null)
        {
            if (l.Traps.Count >= MaxTraps) l.Traps.RemoveAt(0);
            trap = new LearnedTrap { Rival = rival, X = x, Z = z };
            l.Traps.Add(trap);
        }
        else
        {
            // The place drifts toward where it was sprung last.
            trap.X = (trap.X + x) / 2;
            trap.Z = (trap.Z + z) / 2;
            l.Traps.Remove(trap);
            l.Traps.Add(trap);
        }
        trap.Times++;
        trap.Last = tick;
        TrapsLearned++;
        if (trap.Times == TrapTimes) _sim.Events.ArmyLearned(player, rival, ArmyLesson.Trap, trap.X, trap.Z, trap.Times);
    }

    /// <summary>Times any side was caught in (or found) a rival's ambush since the match began.</summary>
    public int TrapsLearned { get; private set; }

    /// <summary>The traps the player avoids as dangers on the way (rivals still hostile).</summary>
    private void AddTraps(int player, List<Peril> list)
    {
        if (!_lessons.TryGetValue(player, out var l)) return;
        foreach (var t in l.Traps)
            if (t.Avoided && _sim.Truces.Hostile(player, t.Rival)) list.Add(new Peril(t.X, t.Z, TrapPeril));
    }

    /// <summary>
    /// The side (0 east, then counterclockwise in eighths: 2 is +Z) <paramref name="rival"/>'s raids on the player's towns
    /// have come from most, and how many came that way, or null while no side has <see cref="ApproachTimes"/>.
    /// </summary>
    public (int Side, int Times)? Approach(int player, int rival)
    {
        if (!APlayer(rival) || !_lessons.TryGetValue(player, out var l)) return null;
        int best = -1, bestN = 0;
        for (int s = 0; s < Sides; s++)
            if (l.Raids[rival, s] > bestN) (best, bestN) = (s, l.Raids[rival, s]);
        return bestN / 2 >= ApproachTimes ? (best, bestN / 2) : null;
    }

    /// <summary>The way (X, Z, out of 100) toward side <paramref name="side"/> of a town.</summary>
    public static (int X, int Z) SideWay(int side) => (side & 7) switch
    {
        0 => (100, 0),
        1 => (71, 71),
        2 => (0, 100),
        3 => (-71, 71),
        4 => (-100, 0),
        5 => (-71, -71),
        6 => (0, -100),
        _ => (71, -71),
    };

    /// <summary>The side (as for <see cref="Approach"/>) that (dx, dz) from a town's middle is on.</summary>
    public static int SideOf(int dx, int dz)
    {
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        if (az * 1000L <= ax * 414L) return dx >= 0 ? 0 : 4;
        if (ax * 1000L <= az * 414L) return dz >= 0 ? 2 : 6;
        if (dx >= 0) return dz >= 0 ? 1 : 7;
        return dz >= 0 ? 3 : 5;
    }

    /// <summary>
    /// The player's losses to all its hostile rivals' troops, by the killer's role (index: <see cref="UnitRole"/>), as
    /// remembered (fading), counting only those it saw the killer of.
    /// </summary>
    public int[] Banes(int player)
    {
        var sum = new int[CombatRules.RoleCount];
        if (!_lessons.TryGetValue(player, out var l)) return sum;
        for (int r = 0; r < Simulation.WildPlayer; r++)
        {
            if (r == player || !_sim.Truces.Hostile(player, r)) continue;
            for (int k = 0; k < sum.Length; k++) sum[k] += l.Banes[r, k] / 2;
        }
        return sum;
    }

    /// <summary>The role of <paramref name="rival"/>'s troops that has killed most of the player's (see <see cref="BanePercent"/>), or null.</summary>
    public UnitRole? Bane(int player, int rival)
    {
        if (!APlayer(rival) || !_lessons.TryGetValue(player, out var l)) return null;
        int all = 0, best = -1, bestN = 0;
        for (int k = 0; k < CombatRules.RoleCount; k++)
        {
            int n = l.Banes[rival, k] / 2;
            all += n;
            if (n > bestN) (best, bestN) = (k, n);
        }
        return bestN >= BaneMin && bestN * 100 >= all * BanePercent ? (UnitRole)best : null;
    }

    /// <summary>Once a second: the deaths since, a look round the town halls now and then, and old lessons fading.</summary>
    private void StepLessons()
    {
        long tick = _sim.Tick;
        if (!Learns || tick % Tps != 3) return;
        TakeLessonDeaths();
        if (tick % (ApproachSeconds * Tps) == 3) LookForRaids();
        if (tick % ((long)FadeSeconds * Tps) == 3)
            foreach (var l in _lessons.Values)
            {
                for (int r = 0; r < Simulation.WildPlayer; r++)
                {
                    for (int k = 0; k < CombatRules.RoleCount; k++) l.Banes[r, k] /= 2;
                    for (int s = 0; s < Sides; s++) l.Raids[r, s] = l.Raids[r, s] / 2 + l.Raids[r, s] % 2 * (l.Raids[r, s] > 2 ? 1 : 0);
                }
            }
        foreach (var l in _lessons.Values)
            l.Traps.RemoveAll(t => tick - t.Last > (long)TrapForgetSeconds * Tps);
    }

    /// <summary>The player's soldiers that fell since last time, by the role of a rival's killer the player saw.</summary>
    private void TakeLessonDeaths()
    {
        var deaths = _sim.Combat.Deaths;
        if (deaths.Count == 0 || deaths[^1].Tick <= _lessonDeathsTo) return;
        int k = deaths.Count;
        while (k > 0 && deaths[k - 1].Tick > _lessonDeathsTo) k--;
        var u = U;
        var content = _sim.Content;
        for (; k < deaths.Count; k++)
        {
            var f = deaths[k];
            if (!APlayer(f.Owner) || f.Killer == 0 || content.Units[f.Def].IsGame) continue;
            int ki = u.IndexOf(f.Killer);
            if (ki < 0 || !APlayer(u.Owner[ki]) || u.Owner[ki] == f.Owner || !_sim.Vision.SeesUnit(f.Owner, ki)) continue;
            var role = content.Units[u.Def[ki]].Role;
            if (role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) continue;
            var l = LessonsOf(f.Owner);
            int rival = u.Owner[ki];
            l.Banes[rival, (int)role] += 2;
            if (Bane(f.Owner, rival) is { } bane && l.ToldBane[rival] != (int)bane)
            {
                l.ToldBane[rival] = (int)bane;
                _sim.Events.ArmyLearned(f.Owner, rival, ArmyLesson.Bane, f.X.FloorToInt(), f.Z.FloorToInt(), (int)bane);
            }
        }
        _lessonDeathsTo = deaths[^1].Tick;
    }

    // Per town hall (index into the list) and rival: soldiers seen there now, and the sum of where they stand.
    private readonly List<Building> _raidHalls = new();
    private int[] _raidCount = Array.Empty<int>();
    private long[] _raidSumX = Array.Empty<long>(), _raidSumZ = Array.Empty<long>();

    /// <summary>
    /// Every player's finished town halls with a rival's soldiers at them that the player sees: a new raid (at least
    /// <see cref="RaidMin"/> of one rival, none seen there for <see cref="RaidGapSeconds"/>) is tallied by the side of the
    /// town they came from.
    /// </summary>
    private void LookForRaids()
    {
        _raidHalls.Clear();
        foreach (var b in _sim.Buildings.All)
            if (b.Active && b.Def.Kind == BuildingKind.TownHall && APlayer(b.Owner)) _raidHalls.Add(b);
        if (_raidHalls.Count == 0) return;
        int n = _raidHalls.Count * Simulation.WildPlayer;
        if (_raidCount.Length < n)
        {
            _raidCount = new int[n];
            _raidSumX = new long[n];
            _raidSumZ = new long[n];
        }
        Array.Clear(_raidCount, 0, n);
        Array.Clear(_raidSumX, 0, n);
        Array.Clear(_raidSumZ, 0, n);
        var u = U;
        var content = _sim.Content;
        for (int t = 0; t < u.Count; t++)
        {
            int owner = u.Owner[t];
            if (!APlayer(owner) || u.Hp[t] <= 0 || u.Aboard[t] != 0) continue;
            var role = content.Units[u.Def[t]].Role;
            if (role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || content.Units[u.Def[t]].IsGame) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            for (int h = 0; h < _raidHalls.Count; h++)
            {
                var b = _raidHalls[h];
                if (b.Owner == owner || b.ColumnDistance(tx, tz) > DefendRadius) continue;
                if (!_sim.Truces.Hostile(b.Owner, owner) || !_sim.Vision.SeesUnit(b.Owner, t)) continue;
                int at = h * Simulation.WildPlayer + owner;
                _raidCount[at]++;
                _raidSumX[at] += tx;
                _raidSumZ[at] += tz;
            }
        }
        long tick = _sim.Tick;
        for (int h = 0; h < _raidHalls.Count; h++)
            for (int r = 0; r < Simulation.WildPlayer; r++)
            {
                int at = h * Simulation.WildPlayer + r, count = _raidCount[at];
                if (count == 0) continue;
                var b = _raidHalls[h];
                var l = LessonsOf(b.Owner);
                var key = (b.Id, r);
                bool fresh = !l.RaidSeen.TryGetValue(key, out long seen) || tick - seen > (long)RaidGapSeconds * Tps;
                if (fresh && count < RaidMin) continue; // a scout or two is not a raid
                l.RaidSeen[key] = tick;
                if (!fresh) continue;
                var (cx, cz) = Centre(b);
                int side = SideOf((int)(_raidSumX[at] / count) - cx, (int)(_raidSumZ[at] / count) - cz);
                l.Raids[r, side] += 2;
                if (Approach(b.Owner, r) is { } way && l.ToldApproach[r] != way.Side)
                {
                    l.ToldApproach[r] = way.Side;
                    _sim.Events.ArmyLearned(b.Owner, r, ArmyLesson.Approach, cx, cz, way.Side);
                }
            }
        // Forget halls gone and raids long over, so the record stays small.
        foreach (var l in _lessons.Values)
        {
            List<(int, int)>? old = null;
            foreach (var (key, seen) in l.RaidSeen)
                if (tick - seen > (long)RaidGapSeconds * Tps) (old ??= new()).Add(key);
            if (old != null) foreach (var key in old) l.RaidSeen.Remove(key);
        }
    }

    /// <summary>
    /// What the army panel says while the army marches round an ambush its player has learned of, in plain words, or null
    /// ("Going round the ambush at 220,310: lain in wait for you there twice").
    /// </summary>
    public string? LessonText(Army a)
    {
        if (a.ViaX < 0 || a.Skirted.Count == 0 || !_lessons.TryGetValue(a.Owner, out var l)) return null;
        var (px, pz) = a.Skirted[^1];
        foreach (var t in l.Traps)
            if (t.X == px && t.Z == pz && t.Avoided)
                return $"Going round the ambush at {t.X},{t.Z}: lain in wait for you there {(t.Times == 2 ? "twice" : $"{t.Times} times")}";
        return null;
    }
}
