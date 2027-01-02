using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim;

/// <summary>What a match's highlight is, least dramatic first (a moment that is several of these is the last of them).</summary>
public enum HighlightKind : byte
{
    /// <summary>Two sides' soldiers clashing (from <see cref="ActionDirector"/>).</summary>
    Battle,
    /// <summary>A fight at a town's walls, gates, towers or town hall.</summary>
    Siege,
    /// <summary>Riders' charges landing, foes struck and bowled over.</summary>
    Charge,
    /// <summary>A harpy carrying a soldier off in its talons.</summary>
    Snatch,
    /// <summary>A faction power coming down.</summary>
    Power,
    /// <summary>Heroes of two sides fighting it out.</summary>
    Duel,
    /// <summary>A boss winding up its moves in a fight.</summary>
    Boss,
    /// <summary>A grand spell channelled and landing.</summary>
    GrandSpell,
    /// <summary>A siege at a side's last town hall.</summary>
    LastStand,
    /// <summary>Walls, gates or towers brought down.</summary>
    WallsDown,
    /// <summary>A town hall brought down or taken.</summary>
    HallFalls,
    /// <summary>A boss killed.</summary>
    BossSlain,
}

/// <summary>
/// One of a match's best moments (see "Highlights" in docs/playing.md): what it was, when it began, when it was at its
/// height (<see cref="Peak"/>: the blow, the fall, the biggest moment of the fight) and when it went quiet, where it was
/// at its height (columns, and the ground's level there), how far across it reached (<see cref="Span"/>, for framing),
/// how good it is (<see cref="Score"/>) and a caption, such as <c>The Orcs' walls come down</c>. <see cref="ClipStart"/>
/// to <see cref="ClipEnd"/> is the stretch of the match the highlights reel shows of it.
/// </summary>
public readonly record struct Highlight(HighlightKind Kind, long Start, long Peak, long End, long ClipStart, long ClipEnd,
    int X, int Y, int Z, int Span, int Score, string Caption);

/// <summary>
/// Notes a match's best moments as it is played, for the highlights reel at its end (see "Highlights" in
/// docs/playing.md): the game calls <see cref="Observe"/> once a match second (<see cref="ObserveTicks"/>) and, when the
/// match is over, <see cref="Reel"/> picks the best few, far enough apart in time to show each, in the order they
/// happened. It only reads the game, never changes it, and is not part of the state hash, so a match plays the same
/// whether it is noted or not; it sees the whole map (the reel is shown once the fog has lifted).
/// <para>
/// What it notes: the fights <see cref="ActionDirector"/> finds (battles, sieges, hero duels, bosses winding up, faction
/// powers), riders' charges landing (<see cref="CombatSystem.ChargeImpacts"/>), bosses killed, walls, gates and towers
/// brought down, town halls falling, and a siege at a side's last town hall (a last stand). Each second's finds join the
/// moment they belong to (the same place, while it has not been quiet for <see cref="MergeSeconds"/>); a moment's score
/// is the most it was worth in one second, more the longer it lasted, and more again for each blow it held.
/// </para>
/// </summary>
public sealed class HighlightRecorder
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Ticks between looks: once a match second.</summary>
    public const int ObserveTicks = Tps;
    /// <summary>Seconds a moment may go quiet and still go on (the next find there is the same moment).</summary>
    public const int MergeSeconds = 8;
    /// <summary>Columns within which a find is the moment it is near.</summary>
    public const int Reach = ActionDirector.SameReach;
    /// <summary>The most highlights in a reel.</summary>
    public const int MaxReel = 6;
    /// <summary>The least score a moment needs to be in the reel at all.</summary>
    public const int MinScore = 14;
    /// <summary>Seconds of the match a clip shows before its height and after it, and the least and most a clip lasts.</summary>
    public const int LeadSeconds = 6, AfterSeconds = 4, MinClipSeconds = 8, MaxClipSeconds = 12;
    /// <summary>Seconds that must lie between two clips of the reel (it plays on between them).</summary>
    public const int GapSeconds = 2;
    /// <summary>Bonuses: a boss slain, a town hall falling, a last stand, the first and each further piece of wall brought down (at most <see cref="MaxWalls"/>), and each foe struck or bowled over by a charge.</summary>
    public const int SlainBonus = 120, HallBonus = 100, LastStandBonus = 30, WallBonus = 30, MoreWallBonus = 10, MaxWalls = 80, ChargeBonus = 6;
    /// <summary>Bonuses: a grand spell landing (and for each foe it struck, at most <see cref="MaxGrandStruck"/>), and a wall brought down by a mine.</summary>
    public const int GrandBonus = 60, GrandStruckBonus = 3, MaxGrandStruck = 20, UndermineBonus = 40;
    /// <summary>Columns from a burning mine's heart within which a wall coming down is its doing.</summary>
    public const int MineReach = 8;
    /// <summary>The most moments kept: past it the least are dropped.</summary>
    public const int MaxMoments = 240;

    private readonly Simulation _sim;
    private readonly ActionDirector _director;
    private readonly List<Moment> _moments = new();
    // The walls, gates, towers and town halls standing at the last look: where, whose and which.
    private readonly SortedDictionary<int, (int X, int Y, int Z, int Owner, bool Hall, bool Gate)> _keys = new();
    private long _deathsSeen = -1, _impactsSeen, _bowledSeen, _next;
    // Grand spells seen landing (by when they began and whose), and mines seen burning: where, against whom, when they give way.
    private readonly List<(long Started, int Owner)> _grandLanded = new();
    private readonly List<(int X, int Z, int Against, long BurnsAt)> _mines = new();

    private sealed class Moment
    {
        public HighlightKind Kind;
        public long Start, Peak, Last;
        public int X, Y, Z, Span, Best, Bonus, NowX, NowZ, Walls;
        public bool Event; // its height is a blow (a fall, a kill), not just the most fighting
        public string Caption = "";

        public int Score => Best + Bonus + (int)Math.Min(30, (Last - Start) / Tps) / 2;
    }

    public HighlightRecorder(Simulation sim)
    {
        _sim = sim;
        _director = new ActionDirector(sim);
        _impactsSeen = sim.Combat.ChargeImpacts;
        _bowledSeen = sim.Combat.BowledOver;
        _deathsSeen = sim.Tick;
        foreach (var b in sim.Buildings.All) Remember(b);
    }

    /// <summary>Moments noted so far, in the order they began.</summary>
    public int Count => _moments.Count;

    /// <summary>Looks at the match if a second has gone by since the last look (call it after every tick, or now and then).</summary>
    public void Tick()
    {
        if (_sim.Tick < _next) return;
        _next = _sim.Tick + ObserveTicks;
        Observe();
    }

    /// <summary>Looks at the match now: what is going on, and what has fallen since the last look.</summary>
    public void Observe()
    {
        long tick = _sim.Tick;
        var defs = _sim.Content.Units;
        var u = _sim.Units;

        // The fights going on.
        foreach (var s in _director.Find())
        {
            var kind = s.Kind switch
            {
                ActionKind.Siege => HighlightKind.Siege,
                ActionKind.Duel => HighlightKind.Duel,
                ActionKind.Boss => HighlightKind.Boss,
                ActionKind.Power => HighlightKind.Power,
                // A grand spell's channelling is the build-up to its landing (noted below); a mine burning is the siege at its wall.
                ActionKind.GrandSpell => HighlightKind.GrandSpell,
                ActionKind.Snatch => HighlightKind.Snatch,
                ActionKind.Mine => HighlightKind.Siege,
                _ => HighlightKind.Battle,
            };
            int score = s.Score, bonus = 0;
            string caption = _director.Caption(s);
            if (kind == HighlightKind.Battle && s.Fighting >= 30) caption = $"A great battle: {s.Fighting} fighting";
            if (kind == HighlightKind.Siege && LastHallNear(s.X, s.Z) is int side)
            {
                kind = HighlightKind.LastStand;
                bonus = LastStandBonus;
                caption = $"{WarStory.Cap(Of(side))} last stand";
            }
            if (kind == HighlightKind.Boss && s.Subject >= 0) caption = $"The {Name(s.Subject)} strikes";
            Note(kind, tick, s.X, s.Y, s.Z, s.Span, score, bonus, caption, blow: false);
        }

        // Riders' charges landing: where the riders who just fought are thickest.
        long impacts = _sim.Combat.ChargeImpacts - _impactsSeen, bowled = _sim.Combat.BowledOver - _bowledSeen;
        _impactsSeen = _sim.Combat.ChargeImpacts;
        _bowledSeen = _sim.Combat.BowledOver;
        if (impacts > 0 && Riders(tick) is { } at)
        {
            long struck = impacts + bowled;
            Note(HighlightKind.Charge, tick, at.X, at.Y, at.Z, 24, 10 + (int)Math.Min(60, struck * ChargeBonus), 0,
                struck >= 2 ? $"Cavalry charge: {struck} struck down" : "Cavalry charge", blow: false);
        }

        // Grand spells landing: a blow, worth more the more it struck.
        foreach (var r in _sim.GrandSpells.Rituals)
        {
            if (!r.Landed || r.Broken || _grandLanded.Contains((r.Started, r.Owner))) continue;
            _grandLanded.Add((r.Started, r.Owner));
            string name = _sim.FactionOf(r.Owner).GrandSpell?.Name ?? "a grand spell";
            Note(HighlightKind.GrandSpell, r.Lands, r.X, r.Y, r.Z, Math.Max(14, r.Radius * 2 + 6), 0,
                GrandBonus + Math.Min(MaxGrandStruck, r.Count) * GrandStruckBonus, $"{WarStory.Cap(WarStory.The(_sim, r.Owner))} work {name}", blow: true);
        }
        if (_grandLanded.Count > 32) _grandLanded.RemoveAt(0);

        // Mines burning under walls: remembered, so the wall coming down over one is told as undermined.
        _mines.RemoveAll(m => m.BurnsAt < tick - 3 * Tps);
        foreach (var g in _sim.Economy.Galleries)
        {
            if (g.Stage != GalleryStage.Burning) continue;
            var (hx, _, hz) = g.Heart;
            if (!_mines.Exists(m => m.X == hx && m.Z == hz)) _mines.Add((hx, hz, g.Against, g.BurnsAt));
        }

        // Bosses killed since the last look.
        foreach (var f in _sim.Combat.Deaths)
        {
            if (f.Tick <= _deathsSeen) continue;
            var def = defs[f.Def];
            if (def.Boss == null) continue;
            int killer = u.IndexOf(f.Killer);
            int by = killer >= 0 ? u.Owner[killer] : -1;
            string caption = by >= 0 && by < Simulation.WildPlayer ? $"{WarStory.Cap(WarStory.The(_sim, by))} slay the {def.Name}" : $"The {def.Name} falls";
            Note(HighlightKind.BossSlain, f.Tick, f.X.FloorToInt(), f.Y, f.Z.FloorToInt(), 16, 0, SlainBonus, caption, blow: true);
        }
        _deathsSeen = tick;

        // Walls, gates, towers and town halls gone (or taken) since the last look.
        List<int>? gone = null;
        foreach (var (id, k) in _keys)
        {
            var b = _sim.Buildings.Get(id);
            if (b != null && b.Owner == k.Owner && b.State == BuildingState.Active) continue;
            (gone ??= new()).Add(id);
            if (k.Hall)
                Note(HighlightKind.HallFalls, tick, k.X, k.Y, k.Z, 24, 0, HallBonus,
                    b != null && b.Owner != k.Owner ? $"{WarStory.Cap(WarStory.The(_sim, b.Owner))} take {Of(k.Owner)} town hall" : $"{WarStory.Cap(Of(k.Owner))} town hall falls",
                    blow: true);
            else Wall(tick, k.X, k.Y, k.Z, k.Owner, k.Gate);
        }
        if (gone != null) foreach (int id in gone) _keys.Remove(id);
        foreach (var b in _sim.Buildings.All)
            if (!_keys.ContainsKey(b.Id)) Remember(b);

        if (_moments.Count > MaxMoments)
        {
            // Too many: drop the least (each dropped one was worth less than every one kept).
            int worst = 0;
            for (int i = 1; i < _moments.Count; i++)
                if (_moments[i].Score < _moments[worst].Score) worst = i;
            _moments.RemoveAt(worst);
        }
    }

    private void Remember(Building b)
    {
        if (b.State != BuildingState.Active || b.Owner < 0 || b.Owner >= Simulation.WildPlayer) return;
        bool hall = b.Def.Kind == BuildingKind.TownHall;
        if (!hall && !b.Def.IsRampart) return;
        _keys[b.Id] = (b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2, b.Owner, hall, b.Def.Kind == BuildingKind.Gate);
    }

    /// <summary>A piece of wall, a gate or a tower down: the walls coming down there, one more piece.</summary>
    private void Wall(long tick, int x, int y, int z, int owner, bool gate)
    {
        var m = Open(tick, x, z);
        if (m != null && m.Kind == HighlightKind.WallsDown)
        {
            m.Walls++;
            m.Bonus = Math.Min(MaxWalls, m.Bonus + MoreWallBonus);
            m.Last = tick;
            return;
        }
        bool mined = _mines.Exists(g => g.Against == owner && Math.Abs(g.X - x) <= MineReach && Math.Abs(g.Z - z) <= MineReach && tick >= g.BurnsAt - Tps);
        string caption = mined ? $"{WarStory.Cap(Of(owner))} {(gate ? "gate is" : "walls are")} undermined"
            : $"{WarStory.Cap(Of(owner))} {(gate ? "gate is" : "walls are")} broken";
        Note(HighlightKind.WallsDown, tick, x, y, z, 20, 0, WallBonus + (mined ? UndermineBonus : 0), caption, blow: true);
    }

    /// <summary>The moment going on near (x, z), if any: the newest.</summary>
    private Moment? Open(long tick, int x, int z)
    {
        for (int i = _moments.Count - 1; i >= 0; i--)
        {
            var m = _moments[i];
            if (tick - m.Last > MergeSeconds * Tps) continue;
            if (Math.Abs(m.NowX - x) <= Reach && Math.Abs(m.NowZ - z) <= Reach) return m;
        }
        return null;
    }

    private void Note(HighlightKind kind, long tick, int x, int y, int z, int span, int score, int bonus, string caption, bool blow)
    {
        var m = Open(tick, x, z);
        if (m == null)
        {
            _moments.Add(new Moment
            {
                Kind = kind, Start = tick, Peak = tick, Last = tick, X = x, Y = y, Z = z, NowX = x, NowZ = z, Span = span,
                Best = score, Bonus = bonus, Event = blow, Caption = caption,
            });
            return;
        }
        m.Last = Math.Max(m.Last, tick);
        m.NowX = x;
        m.NowZ = z;
        m.Bonus = Math.Min(m.Bonus + bonus, SlainBonus + HallBonus + MaxWalls);
        bool better = false;
        if (blow)
        {
            // A blow is the moment's height, unless it holds a bigger one already.
            if (!m.Event || kind >= m.Kind) (m.Peak, m.X, m.Y, m.Z, m.Event, better) = (tick, x, y, z, true, true);
            m.Span = Math.Max(m.Span, span);
        }
        else if (score > m.Best)
        {
            m.Best = score;
            better = true;
            if (!m.Event) (m.Peak, m.X, m.Y, m.Z) = (tick, x, y, z);
            m.Span = Math.Max(m.Span, span);
        }
        // Named for the most dramatic thing in it; within that, for its height.
        if (kind > m.Kind || kind == m.Kind && better && (blow || !m.Event)) (m.Kind, m.Caption) = (kind, caption);
    }

    /// <summary>The middle of the riders who fought in the last second, where most of them are (null if none).</summary>
    private (int X, int Y, int Z)? Riders(long tick)
    {
        var u = _sim.Units;
        var cells = new SortedDictionary<long, (int N, long X, long Y, long Z)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.LastFight[i] < tick - ObserveTicks || !CombatSystem.Charger(_sim.Content.Units[u.Def[i]])) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long key = (long)(Math.Max(0, x) / Reach) << 20 | (uint)(Math.Max(0, z) / Reach);
            cells.TryGetValue(key, out var c);
            cells[key] = (c.N + 1, c.X + x, c.Y + u.Y[i], c.Z + z);
        }
        (int N, long X, long Y, long Z) best = default;
        foreach (var c in cells.Values)
            if (c.N > best.N) best = c;
        return best.N == 0 ? null : ((int)(best.X / best.N), (int)(best.Y / best.N), (int)(best.Z / best.N));
    }

    /// <summary>The side whose last town hall stands within <see cref="Reach"/> columns of (x, z), if any.</summary>
    private int? LastHallNear(int x, int z)
    {
        int? near = null;
        var halls = new int[Simulation.WildPlayer];
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.TownHall || b.State != BuildingState.Active || b.Owner < 0 || b.Owner >= halls.Length) continue;
            halls[b.Owner]++;
            if (Math.Abs(b.X + b.Def.SizeX / 2 - x) <= Reach && Math.Abs(b.Z + b.Def.SizeZ / 2 - z) <= Reach) near = b.Owner;
        }
        return near is int p && halls[p] == 1 && _sim.Match.InPlay(p) ? p : null;
    }

    private string Of(int p) => WarStory.Of(_sim, p);

    private string Name(int def) => (uint)def < (uint)_sim.Content.Units.Count ? _sim.Content.Units[def].Name : "boss";

    /// <summary>
    /// The highlights reel: the best moments (at most <paramref name="max"/>, each worth at least <see cref="MinScore"/>),
    /// their clips no closer than <see cref="GapSeconds"/> apart, in the order they happened. Picked greedily, best
    /// first; each moment of a kind already picked counts for less, so the reel is not five of the same. Moments that
    /// end after <paramref name="end"/> (the match's last tick, -1 for now) are cut off there.
    /// </summary>
    public List<Highlight> Reel(int max = MaxReel, long end = -1)
    {
        if (end < 0) end = _sim.Tick;
        var all = new List<Highlight>();
        foreach (var m in _moments)
        {
            if (m.Score < MinScore || m.Peak > end) continue;
            all.Add(ToHighlight(m, end));
        }
        var picked = new List<Highlight>();
        var kinds = new int[(int)HighlightKind.BossSlain + 1];
        while (picked.Count < max)
        {
            int best = -1, bestValue = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var h = all[i];
                if (Overlaps(h, picked)) continue;
                int value = h.Score * 100 / (100 + 45 * kinds[(int)h.Kind]);
                if (best < 0 || value > bestValue || value == bestValue && h.Peak < all[best].Peak) (best, bestValue) = (i, value);
            }
            if (best < 0) break;
            picked.Add(all[best]);
            kinds[(int)all[best].Kind]++;
            all.RemoveAt(best);
        }
        picked.Sort((a, b) => a.ClipStart.CompareTo(b.ClipStart));
        return picked;
    }

    private static bool Overlaps(Highlight h, List<Highlight> picked)
    {
        foreach (var p in picked)
            if (h.ClipStart < p.ClipEnd + GapSeconds * Tps && p.ClipStart < h.ClipEnd + GapSeconds * Tps) return true;
        return false;
    }

    private static Highlight ToHighlight(Moment m, long end)
    {
        long from = Math.Max(m.Start - Tps, m.Peak - LeadSeconds * Tps);
        long to = Math.Min(m.Last + 2 * Tps, m.Peak + AfterSeconds * Tps);
        to = Math.Max(to, m.Peak + 2 * Tps);
        // At least the shortest clip: more of the build-up first; at most the longest: less of it.
        if (to - from < MinClipSeconds * Tps) from = to - MinClipSeconds * Tps;
        if (to - from > MaxClipSeconds * Tps) from = to - MaxClipSeconds * Tps;
        if (to > end) { from = Math.Max(0, from - (to - end)); to = end; }
        from = Math.Max(0, from);
        return new Highlight(m.Kind, m.Start, m.Peak, m.Last, from, to, m.X, m.Y, m.Z, m.Span, m.Score, m.Caption);
    }
}
