using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>
/// Survival (a match setting, <see cref="Simulation.Survival"/>; see "Survival" in docs/rules.md): one player holds a
/// town against growing waves of the wild, the waves of <c>data/waves.json</c> (<see cref="WaveDef"/>), until it falls.
///
/// <para><b>The waves.</b> Wave 1 comes <see cref="FirstWaveTicks"/> into the match. The player is told of each wave
/// <see cref="WarnTicks"/> before it comes: its name, what is in it and where from (one of eight bearings round their
/// town hall, a spot about <see cref="Reach"/> columns out that can be walked to from the hall, picked by the map's
/// seed and never the bearing the last wave came from when another will do). Then the wave's monsters come out of the
/// wild there and go for the town hall nearest them, fighting everything on the way, and batter it once within
/// <see cref="BatterRange"/> columns (another of the player's buildings once it is down).</para>
///
/// <para><b>Quiet.</b> A wave is beaten when the last of it is killed or beaten (the Orcs beat monsters rather than
/// kill them): its <see cref="WaveDef.Reward"/> goes into the town hall, and with no other wave out the next one comes
/// <see cref="QuietTicks"/> later (<see cref="BossQuietTicks"/> after a boss wave). A wave not beaten
/// <see cref="HoldTicks"/> after it came does not hold the next back; with <see cref="MostOut"/> monsters of the waves
/// already out, the next waits until fewer are.</para>
///
/// <para><b>After the last.</b> The waves marked <see cref="WaveDef.Repeat"/> come round again in order, each round
/// twice as many of every kind as the round before (at most <see cref="MostOfAKind"/> of a kind), so however strong the
/// town grows, the horde outgrows it in the end.</para>
///
/// <para><b>Score.</b> Each monster of the waves killed or beaten scores a tenth of its most hit points (at least 1); each
/// wave beaten scores 100 times its number, a boss wave 500 more. The match ends when the player has no town hall left
/// or surrenders (see <see cref="MatchSystem"/>). All numbers are first guesses for playtesting.</para>
///
/// <para><b>Every run its own.</b> Each wave beaten deals the survivor three boons of <c>data/survivalboons.json</c>
/// (<see cref="Offer"/>; rare ones after a boss wave) to pick one from with a <see cref="PickBoonCommand"/>; boons last
/// the run and add up (<see cref="Held"/>). From the third wave every wave but a boss wave has a twist of
/// <c>data/wavetwists.json</c> (two from the sixteenth: <see cref="TwistsOf"/>), dealt by the seed and told with the
/// warning. See SurvivalSystem.Boons.cs for what the boons do.</para>
/// </summary>
public sealed partial class SurvivalSystem
{
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>Ticks into the match that wave 1 comes: 3 minutes.</summary>
    public const long FirstWaveTicks = 3L * 60 * Tps;
    /// <summary>Ticks before a wave comes that the player is told of it: 40 seconds.</summary>
    public const long WarnTicks = 40L * Tps;
    /// <summary>Quiet ticks after a wave is beaten before the next comes: 75 seconds.</summary>
    public const long QuietTicks = 75L * Tps;
    /// <summary>Quiet ticks after a boss wave is beaten: 2 minutes.</summary>
    public const long BossQuietTicks = 2L * 60 * Tps;
    /// <summary>Ticks after a wave came that the next one comes even if it is not beaten: 4 minutes.</summary>
    public const long HoldTicks = 4L * 60 * Tps;
    /// <summary>Ticks the next wave waits while too many of the waves are out: 10 seconds.</summary>
    public const long WaitTicks = 10L * Tps;
    /// <summary>Monsters of the waves out beyond which the next one waits.</summary>
    public const int MostOut = 120;
    /// <summary>Most of one kind of monster in a wave, however many rounds the repeats have come.</summary>
    public const int MostOfAKind = 60;
    /// <summary>How much harder each hardening of the late rounds strikes, in percent (<see cref="HardenedOf"/>).</summary>
    public const int HardenEdge = 40;
    /// <summary>How much less each hardening of the late rounds takes, in percent.</summary>
    public const int HardenGuard = 15;
    /// <summary>The most less the monsters of a wave take, in percent, twists and hardening together.</summary>
    public const int MostGuard = 70;
    /// <summary>Columns from the town hall that a wave comes out of the wild (fewer on a small map).</summary>
    public const int Reach = 70;
    /// <summary>Columns from its building that a wave stops walking and batters it.</summary>
    public const int BatterRange = 10;
    /// <summary>Score for each wave beaten, times its number.</summary>
    public const int WaveScore = 100;
    /// <summary>Score more for a boss wave beaten.</summary>
    public const int BossScore = 500;

    /// <summary>The eight bearings round the town hall, north (-z) first, clockwise.</summary>
    public static readonly string[] BearingNames = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
    private static readonly (int X, int Z)[] Bearings = { (0, -10), (7, -7), (10, 0), (7, 7), (0, 10), (-7, 7), (-10, 0), (-7, -7) };

    /// <summary>A wave that came and is not yet beaten.</summary>
    public sealed class Wave
    {
        /// <summary>Its number, from 1.</summary>
        public int Number { get; internal set; }
        public required WaveDef Def { get; init; }
        /// <summary>The building it is going for, or 0 if the player has none left.</summary>
        public int Building { get; internal set; }
        internal readonly List<int> MonsterIds = new();
        // What each of MonsterIds scores when killed or beaten.
        internal readonly List<int> Worth = new();
        /// <summary>Its monsters still in the wild (ids), in the order they came.</summary>
        public IReadOnlyList<int> Monsters => MonsterIds;
        /// <summary>Its twists (see <see cref="TwistsOf"/>).</summary>
        public IReadOnlyList<WaveTwistDef> Twists { get; internal set; } = Array.Empty<WaveTwistDef>();
        /// <summary>Percent more its monsters deal (Blood-mad), and less they take (Ironhide).</summary>
        public int Edge { get; internal set; }
        public int Guard { get; internal set; }
        /// <summary>Percent more goods it leaves once beaten (Laden with plunder, the Gilded horde), and more score.</summary>
        public int RewardPercent { get; internal set; }
        public int ScorePercent { get; internal set; }
    }

    private readonly Simulation _sim;
    private readonly List<Wave> _out = new();
    private int[] _seen = Array.Empty<int>();
    private int _stamp;

    public SurvivalSystem(Simulation sim) => _sim = sim;

    /// <summary>The waves out now, oldest first.</summary>
    public IReadOnlyList<Wave> Out => _out;
    /// <summary>The number of the last wave that came, 0 before the first.</summary>
    public int Came { get; private set; }
    /// <summary>Waves beaten so far.</summary>
    public int Beaten { get; private set; }
    /// <summary>Monsters of the waves killed or beaten so far.</summary>
    public int Slain { get; private set; }
    public long Score { get; private set; }
    /// <summary>The tick the next wave comes.</summary>
    public long NextAt { get; private set; } = FirstWaveTicks;
    /// <summary>True once the player has been told of the next wave (and where it comes from is settled).</summary>
    public bool Warned { get; private set; }
    /// <summary>Where the next wave comes from, once <see cref="Warned"/>: its bearing (see <see cref="BearingNames"/>), or -1.</summary>
    public int NextBearing { get; private set; } = -1;
    /// <summary>Where the next wave comes out of the wild, once <see cref="Warned"/>.</summary>
    public int NextX { get; private set; } = -1;
    public int NextZ { get; private set; } = -1;
    /// <summary>With the next wave From two sides (see <see cref="WaveTwistKind.Pincer"/>), the second bearing it comes from, or -1, and where.</summary>
    public int SecondBearing { get; private set; } = -1;
    public int SecondX { get; private set; } = -1;
    public int SecondZ { get; private set; } = -1;
    private int _lastBearing = -1;
    // Every monster of the waves out now, by id, and its wave.
    private readonly Dictionary<int, Wave> _waveOf = new();
    private readonly List<(int X, int Y, int Z)> _spots = new();

    /// <summary>Ticks left until the next wave comes.</summary>
    public long TicksToNext => Math.Max(0, NextAt - _sim.Tick);

    /// <summary>Monsters of the waves out now.</summary>
    public int MonstersOut
    {
        get
        {
            int n = 0;
            foreach (var w in _out) n += w.MonsterIds.Count;
            return n;
        }
    }

    /// <summary>The wave that comes as number <paramref name="number"/> (from 1), and how many of each kind are in it.</summary>
    public (WaveDef Def, (UnitDef Unit, int Count)[] Units) WaveOf(int number)
    {
        var all = _sim.Content.Waves;
        if (all.Count == 0) throw new InvalidOperationException("Survival needs waves in data/waves.json");
        if (number <= all.Count) return (all[number - 1], all[number - 1].Units);
        var repeats = new List<WaveDef>();
        foreach (var w in all)
            if (w.Repeat) repeats.Add(w);
        if (repeats.Count == 0) repeats.Add(all[^1]);
        int k = number - all.Count - 1, round = k / repeats.Count + 1;
        var def = repeats[k % repeats.Count];
        var units = new (UnitDef, int)[def.Units.Length];
        for (int i = 0; i < units.Length; i++)
        {
            int n = def.Units[i].Count;
            for (int r = 0; r < round && n < MostOfAKind; r++) n *= 2;
            units[i] = (def.Units[i].Unit, Math.Min(n, MostOfAKind));
        }
        return (def, units);
    }

    /// <summary>
    /// How many times wave <paramref name="number"/> is hardened: none before the repeats, once in their first round, one
    /// more every round after. By then its counts are near <see cref="MostOfAKind"/>, so the horde grows in strength in place
    /// of numbers: each hardening strikes <see cref="HardenEdge"/>% harder and takes <see cref="HardenGuard"/>% less
    /// (at most <see cref="MostGuard"/>% less, twists and all).
    /// </summary>
    public int HardenedOf(int number)
    {
        var all = _sim.Content.Waves;
        if (number <= all.Count) return 0;
        int repeats = 0;
        foreach (var w in all)
            if (w.Repeat) repeats++;
        int round = (number - all.Count - 1) / Math.Max(1, repeats) + 1;
        return round;
    }

    /// <summary>What is in the wave, as the player is told it: "5 wolves and 3 gnolls".</summary>
    public string Describe(int number)
    {
        var units = UnitsOf(number);
        var parts = new List<string>();
        foreach (var (u, n) in units) parts.Add(n == 1 ? $"a {u.Name.ToLowerInvariant()}" : $"{n} {Plural(u.Name.ToLowerInvariant())}");
        if (parts.Count == 1) return parts[0];
        return string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[^1];
    }

    private static string Plural(string name) =>
        name.EndsWith("wolf") ? name[..^1] + "ves" : name == "risen dead" ? name : name.EndsWith("s") ? name + "es" : name + "s";

    internal void Step()
    {
        int p = _sim.Survival;
        if (p < 0 || _sim.Match.Over) return;
        long t = _sim.Tick;
        Fallen(p); // the boons that work on the waves' dead (SurvivalSystem.Boons.cs)
        if (t % Tps == 0)
        {
            Prune(p);
            Drive(p);
            CallStorm(p);
        }
        if (!Warned && t >= NextAt - WarnFor(Came + 1)) Warn(p);
        if (t < NextAt) return;
        if (MonstersOut >= MostOut)
        {
            NextAt = t + WaitTicks;
            return;
        }
        if (!Warned) Warn(p);
        Send(p);
    }

    /// <summary>Settles where the next wave comes from and tells the player of it.</summary>
    private void Warn(int p)
    {
        Warned = true;
        var hall = _sim.Economy.TownHall(p);
        int number = Came + 1;
        NextBearing = -1;
        SecondBearing = -1;
        if (hall != null) PickGate(hall, number);
        _sim.Events.WaveComing(p, NextX, NextX >= 0 ? Math.Max(0, Walk.GroundLevel(_sim.World, NextX, NextZ)) : -1, NextZ,
            number, NextBearing, (int)Math.Max(0, NextAt - _sim.Tick));
    }

    private void Send(int p)
    {
        int number = ++Came;
        Warned = false;
        NextAt = _sim.Tick + HoldTicks;
        var def = WaveOf(number).Def;
        var units = UnitsOf(number);
        var hall = _sim.Economy.TownHall(p);
        if (hall == null || NextBearing < 0) return; // nowhere to come from: the wave is lost in the wild
        _lastBearing = NextBearing;
        int total = 0;
        foreach (var (_, n) in units) total += n;
        bool split = SecondBearing >= 0;
        var spots = Spots(NextX, NextZ, split ? (total + 1) / 2 : total);
        var other = split ? Spots(SecondX, SecondZ, total / 2) : spots;
        if (spots.Count == 0) return;
        if (other.Count == 0) (other, split) = (spots, false);
        var goal = Goal(p, NextX, NextZ);
        var twists = TwistsOf(number);
        var wave = new Wave { Number = number, Def = def, Building = goal?.Id ?? 0, Twists = twists };
        foreach (var tw in twists)
        {
            if (tw.Kind == WaveTwistKind.Frenzied) wave.Edge += tw.Percent;
            if (tw.Kind == WaveTwistKind.Ironhide) wave.Guard += tw.Percent;
            if (tw.Kind == WaveTwistKind.Laden) wave.RewardPercent += tw.Percent;
        }
        int hardened = HardenedOf(number);
        wave.Edge += hardened * HardenEdge;
        wave.Guard = Math.Min(MostGuard, wave.Guard + hardened * HardenGuard);
        int greed = Sum(SurvivalBoonKind.Greed, b => b.Reward);
        wave.RewardPercent += greed;
        wave.ScorePercent += greed;
        // Beast-binder: of the strongest kind (not a boss), so many come over to the survivor's side.
        int turn = Sum(SurvivalBoonKind.Turncoat, b => b.Count);
        UnitDef? strongest = null;
        foreach (var (u, _) in units)
            if (u.Boss == null && (strongest == null || u.MaxHp > strongest.MaxHp)) strongest = u;
        int next = 0, a = 0, b2 = 0;
        var turned = new List<int>();
        foreach (var (u, n) in units)
            for (int k = 0; k < n; k++)
            {
                bool second = split && (next++ & 1) == 1;
                var (x, y, z) = second ? other[b2++ % other.Count] : spots[a++ % spots.Count];
                if (u == strongest && turn > 0)
                {
                    turn--;
                    int mine = _sim.SpawnUnit(p, u.Id, x, z, y);
                    if (mine > 0) { turned.Add(mine); _mustered.Add(mine); Turned++; }
                    continue;
                }
                int id = _sim.SpawnUnit(Simulation.WildPlayer, u.Id, x, z, y);
                if (id <= 0) continue;
                wave.MonsterIds.Add(id);
                wave.Worth.Add(Math.Max(1, u.MaxHp / 10));
                _waveOf[id] = wave;
            }
        Muster(p, hall, number);
        if (wave.MonsterIds.Count == 0) return;
        _out.Add(wave);
        if (goal != null)
        {
            var (gx, gz) = Middle(goal);
            _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, wave.MonsterIds.ToArray(), gx, gz));
        }
        if (turned.Count > 0) _sim.Issue(new AttackMoveCommand(p, turned.ToArray(), NextX, NextZ));
        _sim.Events.WaveCame(p, NextX, spots[0].Y, NextZ, number, NextBearing, wave.MonsterIds.Count);
    }

    /// <summary>
    /// Picks where wave <paramref name="number"/> comes from: of the eight bearings round the hall, those with a spot about
    /// <see cref="Reach"/> columns out that can be walked to from it, one by the seed (not the last wave's if another will do).
    /// </summary>
    private void PickGate(Building hall, int number)
    {
        var w = _sim.World;
        var g = _sim.Walkable;
        var (hx, hz) = Middle(hall);
        int reach = Math.Clamp(Math.Min(w.SizeX, w.SizeZ) / 3, 16, Reach);
        var twists = TwistsOf(number);
        if (Has(twists, WaveTwistKind.Close)) reach = Math.Max(16, reach / 2);
        Reachable(hall, reach + 12);
        var found = new List<(int Bearing, int X, int Z)>();
        for (int b = 0; b < Bearings.Length; b++)
        {
            int tx = hx + Bearings[b].X * reach / 10, tz = hz + Bearings[b].Z * reach / 10;
            int best = -1, bx = 0, bz = 0;
            for (int z = tz - 12; z <= tz + 12; z++)
            for (int x = tx - 12; x <= tx + 12; x++)
            {
                if (!w.InBounds(x, 0, z) || _seen[z * w.SizeX + x] != _stamp) continue;
                int y = Walk.GroundLevel(w, x, z);
                int node = y < 0 ? -1 : g.Node(x, z, y);
                if (node < 0 || g.IsWet(node) || g.IsHazard(node) || _sim.Buildings.At(x, y, z) != null) continue;
                int d = (x - tx) * (x - tx) + (z - tz) * (z - tz);
                if (best < 0 || d < best) (best, bx, bz) = (d, x, z);
            }
            if (best >= 0) found.Add((b, bx, bz));
        }
        if (found.Count == 0) return;
        if (found.Count > 1) found.RemoveAll(f => f.Bearing == _lastBearing);
        var rng = new DeterministicRandom(_sim.Seed ^ 0x5D1A7E0BADC0FFEEUL ^ (ulong)number * 0x9E3779B97F4A7C15UL);
        var pick = found[rng.Range(0, found.Count)];
        (NextBearing, NextX, NextZ) = pick;
        if (!Has(twists, WaveTwistKind.Pincer)) return;
        // From two sides: the second gate as far round from the first as there is one (opposite at best).
        int bestGap = 0;
        foreach (var f in found)
        {
            int gap = Math.Abs(f.Bearing - pick.Bearing);
            gap = Math.Min(gap, Bearings.Length - gap);
            if (gap > bestGap) (bestGap, SecondBearing, SecondX, SecondZ) = (gap, f.Bearing, f.X, f.Z);
        }
        if (bestGap < 2) SecondBearing = -1;
    }

    /// <summary>Marks (with <see cref="_stamp"/>) the columns that can be walked to from round the hall, within <paramref name="range"/> columns of it.</summary>
    private void Reachable(Building hall, int range)
    {
        var w = _sim.World;
        var g = _sim.Walkable;
        if (_seen.Length != w.SizeX * w.SizeZ) _seen = new int[w.SizeX * w.SizeZ];
        _stamp++;
        var (hx, hz) = Middle(hall);
        var open = new Queue<int>();
        var nodes = new HashSet<int>();
        // Start from every standing column just outside the footprint.
        for (int z = hall.Z - 2; z <= hall.MaxZ + 2; z++)
        for (int x = hall.X - 2; x <= hall.MaxX + 2; x++)
        {
            if (x >= hall.X - 1 && x <= hall.MaxX + 1 && z >= hall.Z - 1 && z <= hall.MaxZ + 1) continue;
            int y = w.InBounds(x, 0, z) ? Walk.GroundLevel(w, x, z) : -1;
            int n = y < 0 ? -1 : g.Node(x, z, y);
            if (n >= 0 && nodes.Add(n)) open.Enqueue(n);
        }
        while (open.Count > 0)
        {
            int a = open.Dequeue();
            int cx = g.ColumnX(a), cz = g.ColumnZ(a);
            _seen[cz * w.SizeX + cx] = _stamp;
            for (int d = 0; d < 8; d++)
            {
                int b = g.Step(a, d);
                if (b < 0) continue;
                int bx = g.ColumnX(b), bz = g.ColumnZ(b);
                if (Math.Abs(bx - hx) > range || Math.Abs(bz - hz) > range || !nodes.Add(b)) continue;
                open.Enqueue(b);
            }
        }
    }

    /// <summary>Dry, open columns round (x, z) that can be walked to from the hall, nearest first.</summary>
    private List<(int X, int Y, int Z)> Spots(int cx, int cz, int count)
    {
        var w = _sim.World;
        var g = _sim.Walkable;
        _spots.Clear();
        int want = Math.Max(4, count);
        for (int r = 0; r <= 10 && _spots.Count < want; r++)
        for (int dz = -r; dz <= r && _spots.Count < want; dz++)
        for (int dx = -r; dx <= r && _spots.Count < want; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            int x = cx + dx, z = cz + dz;
            if (!w.InBounds(x, 0, z) || _seen[z * w.SizeX + x] != _stamp) continue;
            int y = Walk.GroundLevel(w, x, z);
            int node = y < 0 ? -1 : g.Node(x, z, y);
            if (node < 0 || g.IsWet(node) || g.IsHazard(node) || _sim.Buildings.At(x, y, z) != null) continue;
            _spots.Add((x, y, z));
        }
        return new List<(int, int, int)>(_spots);
    }

    /// <summary>The player's town hall nearest (x, z), or with none left their building nearest it (not a plan); null if none.</summary>
    private Building? Goal(int player, int x, int z)
    {
        Building? hall = null, any = null;
        long hallD = long.MaxValue, anyD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || b.State == BuildingState.Planned) continue;
            var (mx, mz) = Middle(b);
            long d = (long)(mx - x) * (mx - x) + (long)(mz - z) * (mz - z);
            if (b.Def.Kind == BuildingKind.TownHall && b.Active && d < hallD) (hallD, hall) = (d, b);
            if (d < anyD) (anyD, any) = (d, b);
        }
        return hall ?? any;
    }

    private static (int X, int Z) Middle(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    /// <summary>Forgets the monsters killed or beaten (scoring them), and settles the waves with none left.</summary>
    private void Prune(int p)
    {
        var u = _sim.Units;
        for (int k = 0; k < _out.Count; k++)
        {
            var wave = _out[k];
            for (int m = 0; m < wave.MonsterIds.Count; m++)
            {
                int i = u.IndexOf(wave.MonsterIds[m]);
                if (i >= 0 && u.Owner[i] == Simulation.WildPlayer && !u.Subdued[i]) continue;
                Score += wave.Worth[m];
                Slain++;
                _waveOf.Remove(wave.MonsterIds[m]);
                wave.MonsterIds.RemoveAt(m);
                wave.Worth.RemoveAt(m--);
            }
            if (wave.MonsterIds.Count > 0) continue;
            _out.RemoveAt(k--);
            BeatWave(p, wave);
        }
    }

    private void BeatWave(int p, Wave wave)
    {
        Beaten++;
        Score += ((long)WaveScore * wave.Number + (wave.Def.Boss ? BossScore : 0)) * (100 + wave.ScorePercent) / 100;
        if (_sim.Economy.TownHall(p) is { } hall)
            foreach (var g in wave.Def.Reward) hall.Stock[(int)g.Good] += g.Amount * (100 + wave.RewardPercent) / 100;
        long quiet = (wave.Def.Boss ? BossQuietTicks : QuietTicks) * (100 + Sum(SurvivalBoonKind.Respite, b => b.Percent)) / 100;
        if (_out.Count == 0) NextAt = Math.Min(NextAt, _sim.Tick + quiet);
        _sim.Events.WaveBeaten(p, wave.Number, wave.Def.Index, (int)Math.Max(0, NextAt - _sim.Tick));
        if (_out.Count == 0) SendHome(p); // Call to arms (SurvivalSystem.Boons.cs)
        Rest(p); // Hearth fires (SurvivalSystem.Boons.cs)
        Deal(p, wave);
    }

    /// <summary>
    /// Once a second: each wave's monsters with nothing to do go on for its building, and batter it once near; a wave
    /// whose building is down goes for the next of the player's.
    /// </summary>
    private void Drive(int p)
    {
        var u = _sim.Units;
        var walk = new List<int>();
        var batter = new List<int>();
        foreach (var wave in _out)
        {
            var goal = wave.Building != 0 ? _sim.Buildings.Get(wave.Building) : null;
            if (goal == null || goal.Owner != p || goal.State == BuildingState.Planned)
            {
                int first = u.IndexOf(wave.MonsterIds[0]);
                goal = Goal(p, u.X[first].FloorToInt(), u.Z[first].FloorToInt());
                wave.Building = goal?.Id ?? 0;
                if (goal == null) continue;
            }
            var (gx, gz) = Middle(goal);
            walk.Clear();
            batter.Clear();
            foreach (int id in wave.MonsterIds)
            {
                int i = u.IndexOf(id);
                if (u.Target[i] != 0 || u.TargetBuilding[i] != 0 || u.Order[i] != UnitOrder.Idle) continue;
                if (goal.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= BatterRange) batter.Add(id);
                else walk.Add(id);
            }
            if (batter.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, batter.ToArray(), goal.Id));
            if (walk.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, walk.ToArray(), gx, gz));
        }
    }

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(Came); Mix(Beaten); Mix(Slain); Mix(Score); Mix(NextAt); Mix(Warned ? 1 : 0); Mix(NextBearing); Mix(NextX); Mix(NextZ);
        Mix(SecondBearing); Mix(SecondX); Mix(SecondZ);
        MixBoons(Mix);
        foreach (var w in _out)
        {
            Mix(w.Number); Mix(w.Building); Mix(w.Edge); Mix(w.Guard); Mix(w.RewardPercent);
            foreach (int id in w.MonsterIds) Mix(id);
        }
        return h;
    }
}
