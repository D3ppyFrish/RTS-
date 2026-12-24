using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Rts.Sim.Content;

namespace Rts.Sim.World;

/// <summary>
/// A soldier or hero who carries over from one conquest battle to the next (the honour guard, see
/// <see cref="ConquestSystem.Survivors"/>): its unit type and everything it earned, given back as it is on the next field.
/// </summary>
/// <param name="Unit">Its unit type's id.</param>
/// <param name="Valor">Its valour (veteran ranks, <see cref="Units.CombatSystem.RankFor"/>).</param>
/// <param name="Xp">Its experience (the Settlers' evolving).</param>
/// <param name="Renown">A hero's renown (hero levels).</param>
/// <param name="Learned">A hero's skills picked (<see cref="Units.UnitStore.Learned"/>).</param>
/// <param name="Relics">The relics it bears, by id, joined with '+' ("" for none): given back to it on the next field.</param>
public sealed record CarriedUnit(string Unit, int Valor, int Xp, int Renown, int Learned, string Relics = "")
{
    internal string Encode() => string.Create(CultureInfo.InvariantCulture,
        $"{Unit}:{Valor}:{Xp}:{Renown}:{Learned}{(Relics.Length > 0 ? ":" + Relics : "")}");

    /// <summary>The relics it bears.</summary>
    public IEnumerable<RelicDef> RelicDefs(ContentDb content)
    {
        foreach (var id in Relics.Split('+', StringSplitOptions.RemoveEmptyEntries))
            if (content.TryGetRelic(id, out var r)) yield return r;
    }

    internal static CarriedUnit? Parse(ContentDb content, string text)
    {
        var p = text.Split(':');
        if (p.Length is not (5 or 6) || !content.TryGetUnit(p[0], out _)) return null;
        static int N(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Max(0, n) : 0;
        // Relics this game no longer has are left out.
        var relics = new List<string>();
        if (p.Length == 6)
            foreach (var id in p[5].Split('+', StringSplitOptions.RemoveEmptyEntries))
                if (content.TryGetRelic(id, out _)) relics.Add(id);
        return new CarriedUnit(p[0], N(p[1]), N(p[2]), N(p[3]), N(p[4]), string.Join("+", relics));
    }
}

/// <summary>
/// One battle of a conquest, as the match is set up for it (<see cref="Simulation.Conquest"/>): the region fought for, the
/// boons picked so far (each given at the start, in order), the honour guard carried over, how many regions were taken
/// before it (the realm rallies: its rivals start richer for each, by <paramref name="Rally"/> percent of
/// <see cref="ConquestSystem.RallyGoods"/>), and the twist the run dealt the region. Kept in the command log as one word
/// (<see cref="Encode"/>), so a replay starts the battle the same way.
/// </summary>
public sealed record ConquestBattle(ConquestRegionDef Region, IReadOnlyList<BoonDef> Boons, IReadOnlyList<CarriedUnit> Guard, int Taken,
    ConquestTwistDef? Twist = null, int Rally = 100)
{
    /// <summary>Played with fog of war: the region's own, or its twist's.</summary>
    public bool Fog => Region.Fog || Twist?.Fog == true;
    public bool DayNight => Region.DayNight || Twist?.DayNight == true;
    public bool Awakening => Region.Awakening || Twist?.Awakening == true;
    public bool WorldEvents => Region.WorldEvents || Twist?.WorldEvents == true;
    public bool Dominion => Region.Dominion;

    /// <summary>
    /// The battle as one word with no spaces: <c>REGION|BOON,BOON|UNIT:V:X:R:L[:RELIC+RELIC],...|TAKEN</c>, then
    /// <c>|TWIST|RALLY</c> if it has a twist or a rally other than 100 (battles written before twists read as none, 100).
    /// </summary>
    public string Encode()
    {
        var b = new List<string>();
        foreach (var boon in Boons) b.Add(boon.Id);
        var g = new List<string>();
        foreach (var c in Guard) g.Add(c.Encode());
        var text = string.Create(CultureInfo.InvariantCulture, $"{Region.Id}|{string.Join(",", b)}|{string.Join(",", g)}|{Taken}");
        if (Twist != null || Rally != 100) text += string.Create(CultureInfo.InvariantCulture, $"|{Twist?.Id ?? ""}|{Rally}");
        return text;
    }

    /// <summary>The battle <see cref="Encode"/> wrote, or null if it names a region, boon, twist or unit this game does not have.</summary>
    public static ConquestBattle? Parse(ContentDb content, string text)
    {
        var p = text.Split('|');
        if (p.Length is not (4 or 6) || content.Region(p[0]) is not { } region) return null;
        var boons = new List<BoonDef>();
        foreach (var id in p[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (content.Boon(id) is not { } boon) return null;
            boons.Add(boon);
        }
        var guard = new List<CarriedUnit>();
        foreach (var u in p[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (CarriedUnit.Parse(content, u) is not { } c) return null;
            guard.Add(c);
        }
        if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int taken) || taken < 0) return null;
        ConquestTwistDef? twist = null;
        int rally = 100;
        if (p.Length == 6)
        {
            if (p[4].Length > 0 && (twist = content.Twist(p[4])) == null) return null;
            if (!int.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out rally) || rally < 0) return null;
        }
        return new ConquestBattle(region, boons, guard, taken, twist, rally);
    }
}

/// <summary>
/// How hard a conquest is, picked when it begins (see <see cref="ConquestRun.Difficulty"/>): the banners it starts with,
/// the rivals' levels moved from the regions' own, and how much the realm rallies for each region taken.
/// </summary>
public enum ConquestDifficulty : byte
{
    /// <summary>5 banners, every rival a level easier (Easy at the least), the realm rallying at half.</summary>
    Squire,
    /// <summary>3 banners and the regions' own rivals: the conquest as it was made.</summary>
    Captain,
    /// <summary>2 banners, every rival a level harder (Hard at the most), the realm rallying half as much again.</summary>
    Warlord,
}

/// <summary>
/// A conquest finished, won or lost, for the chronicle of past conquests (see <see cref="ConquestRun.Record"/>): who
/// marched, how hard, how far they got, in how many battles, the banners left and the heroes and veterans who lived to the
/// end. Kept as one line (<see cref="Encode"/>).
/// </summary>
public sealed record ConquestRecord(string Faction, ConquestDifficulty Difficulty, bool Won, int Regions, int Battles, int Banners,
    int Heroes, int Veterans, ulong Seed)
{
    public string Encode() => string.Create(CultureInfo.InvariantCulture,
        $"{Faction}|{Difficulty.ToString().ToLowerInvariant()}|{(Won ? "won" : "lost")}|{Regions}|{Battles}|{Banners}|{Heroes}|{Veterans}|{Seed}");

    /// <summary>The record <see cref="Encode"/> wrote, or null.</summary>
    public static ConquestRecord? Parse(string text)
    {
        var p = text.Trim().Split('|');
        if (p.Length != 9 || p[0].Length == 0 || !Enum.TryParse<ConquestDifficulty>(p[1], true, out var d) || p[2] is not ("won" or "lost")) return null;
        var n = new int[5];
        for (int k = 0; k < 5; k++)
            if (!int.TryParse(p[3 + k], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[k]) || n[k] < 0) return null;
        if (!ulong.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong seed)) return null;
        return new ConquestRecord(p[0], d, p[2] == "won", n[0], n[1], n[2], n[3], n[4], seed);
    }
}

/// <summary>How a conquest stands (see <see cref="ConquestRun.State"/>).</summary>
public enum ConquestState : byte
{
    /// <summary>Under way: a region to attack, or a reward to pick first.</summary>
    Marching,
    /// <summary>The final region was taken: the conquest is won.</summary>
    Won,
    /// <summary>Every banner was lost: the conquest is over.</summary>
    Lost,
}

/// <summary>
/// A conquest (see "Conquest" in docs/rules.md): a run across the regions of <c>data/conquest.json</c> with one faction,
/// one battle a region. A new run deals the realm afresh from its seed: which peoples hold each region
/// (<see cref="RivalsOf"/>) and the twist each region between the first and the last has (<see cref="TwistOf"/>). A region
/// can be attacked once it borders one taken (or is a start). Taking one offers <see cref="Offered"/> boons
/// (<c>data/boons.json</c>) to pick one from, given at the start of every battle after, and the heroes and best veterans
/// who lived carry over as the honour guard (<see cref="Guard"/>), relics and all. A battle lost costs a banner; with none
/// left the conquest is lost. Taking the final region wins it. Kept between sessions as text (<see cref="Save"/>,
/// <see cref="Load"/>); plain data with no clock or chance but the run's own seed.
/// </summary>
public sealed class ConquestRun
{
    /// <summary>Banners a conquest at the Captain's difficulty starts with: battles that may be lost.</summary>
    public const int StartBanners = 3;
    /// <summary>The most banners a conquest can hold.</summary>
    public const int MostBanners = 5;
    /// <summary>Boons offered to pick one from after a region is taken (more with some twists).</summary>
    public const int Offered = 3;
    /// <summary>The most soldiers (heroes aside) who carry over as the honour guard.</summary>
    public const int GuardSize = 6;

    private readonly ContentDb _content;
    private readonly List<int> _taken = new();
    private readonly List<BoonDef> _boons = new();
    private readonly List<BoonDef> _offer = new();
    private readonly List<CarriedUnit> _guard = new();
    // The realm as this run dealt it, by region index: the factions holding it (null: the region's own) and its twist.
    private readonly FactionDef[]?[] _holders;
    private readonly ConquestTwistDef?[] _twists;

    private ConquestRun(ContentDb content, FactionDef faction, ulong seed, ConquestDifficulty difficulty)
    {
        _content = content;
        Faction = faction;
        Seed = seed;
        Difficulty = difficulty;
        Banners = BannersFor(difficulty);
        _holders = new FactionDef[]?[content.Regions.Count];
        _twists = new ConquestTwistDef?[content.Regions.Count];
    }

    /// <summary>
    /// A new conquest with this faction at this difficulty, the realm dealt from the seed (with <paramref name="deal"/>
    /// false, the regions' own rivals and no twists: the realm as it was made).
    /// </summary>
    public static ConquestRun Begin(ContentDb content, FactionDef faction, ulong seed,
        ConquestDifficulty difficulty = ConquestDifficulty.Captain, bool deal = true)
    {
        var run = new ConquestRun(content, faction, seed, difficulty);
        if (deal) run.Deal();
        return run;
    }

    /// <summary>The banners a conquest at this difficulty starts with.</summary>
    public static int BannersFor(ConquestDifficulty d) => d switch { ConquestDifficulty.Squire => 5, ConquestDifficulty.Warlord => 2, _ => StartBanners };

    /// <summary>Levels every rival plays above (or below) its region's at this difficulty.</summary>
    public static int LevelsFor(ConquestDifficulty d) => d switch { ConquestDifficulty.Squire => -1, ConquestDifficulty.Warlord => 1, _ => 0 };

    /// <summary>How much the realm rallies for each region taken at this difficulty, in percent of <see cref="ConquestSystem.RallyGoods"/>.</summary>
    public static int RallyFor(ConquestDifficulty d) => d switch { ConquestDifficulty.Squire => 50, ConquestDifficulty.Warlord => 150, _ => 100 };

    public FactionDef Faction { get; }
    /// <summary>The run's seed: the realm is dealt from it, and each region's land made from it, the same every time it is fought.</summary>
    public ulong Seed { get; }
    public ConquestDifficulty Difficulty { get; }
    /// <summary>The banners it started with.</summary>
    public int StartingBanners => BannersFor(Difficulty);
    /// <summary>True if the realm was dealt (holders and twists), false for the realm as it was made.</summary>
    public bool Dealt { get; private set; }
    public int Banners { get; private set; }
    /// <summary>Battles fought, won or lost.</summary>
    public int Fought { get; private set; }
    public ConquestState State { get; private set; }
    /// <summary>The region last fought for, and whether it was taken (for the map to say so), or null.</summary>
    public ConquestRegionDef? Last { get; private set; }
    public bool LastWon { get; private set; }

    /// <summary>The regions taken, by index, in the order taken.</summary>
    public IReadOnlyList<int> TakenRegions => _taken;
    /// <summary>The boons picked, in order: all of them given at the start of every battle.</summary>
    public IReadOnlyList<BoonDef> Boons => _boons;
    /// <summary>The boons to pick one from, after a region was taken; empty when there is no choice waiting.</summary>
    public IReadOnlyList<BoonDef> Offer => _offer;
    /// <summary>The honour guard: heroes and veterans carried into the next battle.</summary>
    public IReadOnlyList<CarriedUnit> Guard => _guard;

    public bool Taken(ConquestRegionDef region) => _taken.Contains(region.Index);

    /// <summary>The twist this run dealt the region, or null (the starts, the final region, a realm not dealt).</summary>
    public ConquestTwistDef? TwistOf(ConquestRegionDef region) => _twists[region.Index];

    /// <summary>
    /// The rivals who hold the region in this run: the region's own, with the faction this run dealt in each one's place,
    /// at its level moved by the difficulty and the twist (Easy to Hard), with its leader.
    /// </summary>
    public IReadOnlyList<ConquestRivalDef> RivalsOf(ConquestRegionDef region)
    {
        var holders = _holders[region.Index];
        int levels = LevelsFor(Difficulty) + (TwistOf(region)?.LevelUp ?? 0);
        var list = new List<ConquestRivalDef>(region.Rivals.Count);
        for (int k = 0; k < region.Rivals.Count; k++)
        {
            var rival = region.Rivals[k];
            list.Add(rival.With(holders != null && k < holders.Length ? holders[k] : rival.Faction, levels));
        }
        return list;
    }

    /// <summary>True if the region can be attacked now: not taken, a start or bordering one taken, no reward to pick first.</summary>
    public bool CanAttack(ConquestRegionDef region)
    {
        if (State != ConquestState.Marching || _offer.Count > 0 || Taken(region)) return false;
        if (region.Start) return true;
        foreach (int t in _taken)
            if (_content.Regions[t].Borders(region)) return true;
        return false;
    }

    /// <summary>The battle for the region, as the match is set up for it.</summary>
    public ConquestBattle Battle(ConquestRegionDef region) =>
        new(region, _boons.ToArray(), _guard.ToArray(), _taken.Count, TwistOf(region), RallyFor(Difficulty));

    /// <summary>The seed of the region's land: the same each time it is fought in this run.</summary>
    public ulong BattleSeed(ConquestRegionDef region)
    {
        ulong s = Seed ^ ((ulong)(region.Index + 1) * 0x9E3779B97F4A7C15UL);
        s ^= s >> 31;
        s *= 0xBF58476D1CE4E5B9UL;
        s ^= s >> 29;
        return s % 1_000_000_000UL + 1;
    }

    /// <summary>
    /// Deals the realm from the seed: every rival's faction drawn from the playable factions but the conqueror's (no
    /// region held twice by one people; a start keeps its own unless they are the conqueror's), and a twist for every region but the starts and the final one, none twice while
    /// there are enough.
    /// </summary>
    private void Deal()
    {
        Dealt = true;
        var rng = new DeterministicRandom(Seed ^ 0x5DEECE66DUL ^ ((ulong)(Faction.Index + 1) << 48));
        var pool = new List<FactionDef>();
        foreach (var f in _content.Factions)
            if (!f.Preview && f != Faction) pool.Add(f);
        Shuffle(pool, rng);
        int next = 0;
        foreach (var r in _content.Regions)
        {
            if (pool.Count == 0) break;
            // A start keeps its own holders (the fair first fight it was made as), unless they are the conqueror's people.
            if (r.Start && !r.Rivals.Any(v => v.Faction == Faction)) continue;
            var dealt = new FactionDef[r.Rivals.Count];
            for (int k = 0; k < dealt.Length; k++)
            {
                for (int tries = 0; tries < pool.Count; tries++)
                {
                    var f = pool[next++ % pool.Count];
                    if (Array.IndexOf(dealt, f) < 0) { dealt[k] = f; break; }
                }
                dealt[k] ??= r.Rivals[k].Faction;
            }
            _holders[r.Index] = dealt;
        }
        var twists = new List<ConquestTwistDef>(_content.Twists);
        Shuffle(twists, rng);
        int t = 0;
        foreach (var r in _content.Regions)
            if (!r.Start && !r.Final && twists.Count > 0) _twists[r.Index] = twists[t++ % twists.Count];
    }

    private static void Shuffle<T>(List<T> list, DeterministicRandom rng)
    {
        for (int k = list.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (list[k], list[j]) = (list[j], list[k]);
        }
    }

    /// <summary>
    /// The battle for <paramref name="region"/> was won: it is taken, the survivors carry over as the honour guard, its
    /// twist's banners come back, and <see cref="Offered"/> boons (more with its twist) are offered (none for the final
    /// region: the conquest is won).
    /// </summary>
    public void Win(ConquestRegionDef region, IReadOnlyList<CarriedUnit> survivors)
    {
        if (!CanAttack(region)) throw new InvalidOperationException($"{region.Id} cannot be attacked now");
        _taken.Add(region.Index);
        Fought++;
        (Last, LastWon) = (region, true);
        _guard.Clear();
        _guard.AddRange(survivors);
        if (region.Final)
        {
            State = ConquestState.Won;
            return;
        }
        var twist = TwistOf(region);
        Banners = Math.Min(MostBanners, Banners + (twist?.Banners ?? 0));
        MakeOffer(Offered + (twist?.MoreOffered ?? 0));
    }

    /// <summary>The battle for <paramref name="region"/> was lost: a banner is lost (the conquest too, with the last). The honour guard falls back alive.</summary>
    public void Lose(ConquestRegionDef region)
    {
        if (!CanAttack(region)) throw new InvalidOperationException($"{region.Id} cannot be attacked now");
        Fought++;
        (Last, LastWon) = (region, false);
        Banners--;
        if (Banners <= 0) State = ConquestState.Lost;
    }

    /// <summary>Picks one of the boons offered; false if it is not one of them.</summary>
    public bool Choose(BoonDef boon)
    {
        if (!_offer.Contains(boon)) return false;
        _boons.Add(boon);
        Banners = Math.Min(MostBanners, Banners + boon.Banners);
        _offer.Clear();
        return true;
    }

    /// <summary>The run for the chronicle of past conquests, once it is won or lost (null while under way).</summary>
    public ConquestRecord? Record()
    {
        if (State == ConquestState.Marching) return null;
        int heroes = 0, veterans = 0;
        foreach (var g in _guard)
        {
            if (_content.TryGetUnit(g.Unit, out var def) && def.Hero) heroes++;
            else veterans++;
        }
        return new ConquestRecord(Faction.Id, Difficulty, State == ConquestState.Won, _taken.Count, Fought, Banners, heroes, veterans, Seed);
    }

    private void MakeOffer(int count)
    {
        _offer.Clear();
        var pool = new List<BoonDef>();
        foreach (var b in _content.Boons)
            if (!(b.Once && _boons.Contains(b)) && !(b.Banners > 0 && Banners >= MostBanners)) pool.Add(b);
        var rng = new DeterministicRandom(Seed ^ ((ulong)Fought * 0xD1B54A32D192ED03UL) ^ ((ulong)_taken.Count << 40));
        while (_offer.Count < count && pool.Count > 0)
        {
            int k = rng.Range(0, pool.Count);
            _offer.Add(pool[k]);
            pool.RemoveAt(k);
        }
    }

    /// <summary>The conquest as text, a line a field, for keeping between sessions.</summary>
    public string Save()
    {
        var sb = new StringBuilder();
        var ci = CultureInfo.InvariantCulture;
        string Ids<T>(IEnumerable<T> items, Func<T, string> id)
        {
            var l = new List<string>();
            foreach (var i in items) l.Add(id(i));
            return string.Join(",", l);
        }
        sb.Append("conquest 2\n");
        sb.Append("faction ").Append(Faction.Id).Append('\n');
        sb.Append("seed ").Append(Seed.ToString(ci)).Append('\n');
        sb.Append("difficulty ").Append(Difficulty.ToString().ToLowerInvariant()).Append('\n');
        sb.Append("banners ").Append(Banners.ToString(ci)).Append('\n');
        sb.Append("fought ").Append(Fought.ToString(ci)).Append('\n');
        sb.Append("state ").Append(State.ToString().ToLowerInvariant()).Append('\n');
        if (Last != null) sb.Append("last ").Append(Last.Id).Append(LastWon ? " won" : " lost").Append('\n');
        sb.Append("taken ").Append(Ids(_taken, t => _content.Regions[t].Id)).Append('\n');
        sb.Append("boons ").Append(Ids(_boons, b => b.Id)).Append('\n');
        sb.Append("offer ").Append(Ids(_offer, b => b.Id)).Append('\n');
        sb.Append("guard ").Append(Ids(_guard, g => g.Encode())).Append('\n');
        if (Dealt)
        {
            // The realm as dealt: REGION=FACTION+FACTION, and REGION=TWIST.
            var holders = new List<string>();
            var twists = new List<string>();
            foreach (var r in _content.Regions)
            {
                if (_holders[r.Index] is { } h) holders.Add(r.Id + "=" + Ids(h, f => f.Id).Replace(',', '+'));
                if (_twists[r.Index] is { } t) twists.Add(r.Id + "=" + t.Id);
            }
            sb.Append("holders ").Append(string.Join(",", holders)).Append('\n');
            sb.Append("twists ").Append(string.Join(",", twists)).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// A conquest <see cref="Save"/> wrote, or null if it is not one (or its faction is gone). Regions, boons, twists,
    /// factions and units this game no longer has are left out. A conquest saved before the realm was dealt (version 1)
    /// goes on as it began: the regions' own rivals, no twists, the Captain's difficulty.
    /// </summary>
    public static ConquestRun? Load(ContentDb content, string text)
    {
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            int sp = line.IndexOf(' ');
            if (sp < 0) fields[line] = "";
            else fields[line[..sp]] = line[(sp + 1)..];
        }
        var ci = CultureInfo.InvariantCulture;
        if (!fields.TryGetValue("conquest", out var version) || version is not ("1" or "2")) return null;
        if (!fields.TryGetValue("faction", out var fid) || !content.TryGetFaction(fid, out var faction)) return null;
        if (!fields.TryGetValue("seed", out var seedText) || !ulong.TryParse(seedText, NumberStyles.Integer, ci, out ulong seed)) return null;
        var difficulty = fields.TryGetValue("difficulty", out var dt) && Enum.TryParse<ConquestDifficulty>(dt, true, out var d) ? d : ConquestDifficulty.Captain;
        var run = new ConquestRun(content, faction, seed, difficulty);
        int Num(string key, int fallback) => fields.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, ci, out int n) ? n : fallback;
        run.Banners = Math.Clamp(Num("banners", run.StartingBanners), 0, MostBanners);
        run.Fought = Math.Max(0, Num("fought", 0));
        IEnumerable<string> List(string key) => fields.TryGetValue(key, out var v) ? v.Split(',', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        foreach (var id in List("taken"))
            if (content.Region(id) is { } r && !run._taken.Contains(r.Index)) run._taken.Add(r.Index);
        foreach (var id in List("boons"))
            if (content.Boon(id) is { } b) run._boons.Add(b);
        foreach (var id in List("offer"))
            if (content.Boon(id) is { } b && !run._offer.Contains(b)) run._offer.Add(b);
        foreach (var g in List("guard"))
            if (CarriedUnit.Parse(content, g) is { } c) run._guard.Add(c);
        if (fields.ContainsKey("holders") || fields.ContainsKey("twists"))
        {
            run.Dealt = true;
            foreach (var pair in List("holders"))
            {
                var kv = pair.Split('=');
                if (kv.Length != 2 || content.Region(kv[0]) is not { } r) continue;
                var dealt = new List<FactionDef>();
                foreach (var f in kv[1].Split('+', StringSplitOptions.RemoveEmptyEntries))
                    if (content.TryGetFaction(f, out var fd)) dealt.Add(fd);
                if (dealt.Count == r.Rivals.Count) run._holders[r.Index] = dealt.ToArray();
            }
            foreach (var pair in List("twists"))
            {
                var kv = pair.Split('=');
                if (kv.Length == 2 && content.Region(kv[0]) is { } r && content.Twist(kv[1]) is { } t) run._twists[r.Index] = t;
            }
        }
        if (fields.TryGetValue("last", out var last))
        {
            var p = last.Split(' ');
            if (content.Region(p[0]) is { } r) (run.Last, run.LastWon) = (r, p.Length > 1 && p[1] == "won");
        }
        run.State = fields.TryGetValue("state", out var st) ? st switch { "won" => ConquestState.Won, "lost" => ConquestState.Lost, _ => ConquestState.Marching } : ConquestState.Marching;
        if (run.State == ConquestState.Marching && run.Banners <= 0) run.State = ConquestState.Lost;
        return run;
    }
}
