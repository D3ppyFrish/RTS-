using System;
using System.Collections.Generic;
using System.Globalization;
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
public sealed record CarriedUnit(string Unit, int Valor, int Xp, int Renown, int Learned)
{
    internal string Encode() => string.Create(CultureInfo.InvariantCulture, $"{Unit}:{Valor}:{Xp}:{Renown}:{Learned}");

    internal static CarriedUnit? Parse(ContentDb content, string text)
    {
        var p = text.Split(':');
        if (p.Length != 5 || !content.TryGetUnit(p[0], out _)) return null;
        static int N(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Max(0, n) : 0;
        return new CarriedUnit(p[0], N(p[1]), N(p[2]), N(p[3]), N(p[4]));
    }
}

/// <summary>
/// One battle of a conquest, as the match is set up for it (<see cref="Simulation.Conquest"/>): the region fought for, the
/// boons picked so far (each given at the start, in order), the honour guard carried over, and how many regions were
/// taken before it (the realm rallies: its rivals start richer for each). Kept in the command log as one word
/// (<see cref="Encode"/>), so a replay starts the battle the same way.
/// </summary>
public sealed record ConquestBattle(ConquestRegionDef Region, IReadOnlyList<BoonDef> Boons, IReadOnlyList<CarriedUnit> Guard, int Taken)
{
    /// <summary>The battle as one word with no spaces: <c>REGION|BOON,BOON|UNIT:V:X:R:L,...|TAKEN</c>.</summary>
    public string Encode()
    {
        var b = new List<string>();
        foreach (var boon in Boons) b.Add(boon.Id);
        var g = new List<string>();
        foreach (var c in Guard) g.Add(c.Encode());
        return string.Create(CultureInfo.InvariantCulture, $"{Region.Id}|{string.Join(",", b)}|{string.Join(",", g)}|{Taken}");
    }

    /// <summary>The battle <see cref="Encode"/> wrote, or null if it names a region, boon or unit this game does not have.</summary>
    public static ConquestBattle? Parse(ContentDb content, string text)
    {
        var p = text.Split('|');
        if (p.Length != 4 || content.Region(p[0]) is not { } region) return null;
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
        return new ConquestBattle(region, boons, guard, taken);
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
/// one battle a region. A region can be attacked once it borders one taken (or is a start). Taking one offers
/// <see cref="Offered"/> boons (<c>data/boons.json</c>) to pick one from, given at the start of every battle after, and the
/// heroes and best veterans who lived carry over as the honour guard (<see cref="Guard"/>). A battle lost costs a banner;
/// with none left the conquest is lost. Taking the final region wins it. Kept between sessions as text
/// (<see cref="Save"/>, <see cref="Load"/>); plain data with no clock or chance but the run's own seed.
/// </summary>
public sealed class ConquestRun
{
    /// <summary>Banners a conquest starts with: battles that may be lost.</summary>
    public const int StartBanners = 3;
    /// <summary>The most banners a conquest can hold.</summary>
    public const int MostBanners = 5;
    /// <summary>Boons offered to pick one from after a region is taken.</summary>
    public const int Offered = 3;
    /// <summary>The most soldiers (heroes aside) who carry over as the honour guard.</summary>
    public const int GuardSize = 6;

    private readonly ContentDb _content;
    private readonly List<int> _taken = new();
    private readonly List<BoonDef> _boons = new();
    private readonly List<BoonDef> _offer = new();
    private readonly List<CarriedUnit> _guard = new();

    private ConquestRun(ContentDb content, FactionDef faction, ulong seed)
    {
        _content = content;
        Faction = faction;
        Seed = seed;
    }

    /// <summary>A new conquest with this faction.</summary>
    public static ConquestRun Begin(ContentDb content, FactionDef faction, ulong seed) => new(content, faction, seed);

    public FactionDef Faction { get; }
    /// <summary>The run's seed: each region's land is made from it, the same every time it is fought.</summary>
    public ulong Seed { get; }
    public int Banners { get; private set; } = StartBanners;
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
    public ConquestBattle Battle(ConquestRegionDef region) => new(region, _boons.ToArray(), _guard.ToArray(), _taken.Count);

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
    /// The battle for <paramref name="region"/> was won: it is taken, the survivors carry over as the honour guard, and
    /// <see cref="Offered"/> boons are offered (none for the final region: the conquest is won).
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
        MakeOffer();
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

    private void MakeOffer()
    {
        _offer.Clear();
        var pool = new List<BoonDef>();
        foreach (var b in _content.Boons)
            if (!(b.Once && _boons.Contains(b)) && !(b.Banners > 0 && Banners >= MostBanners)) pool.Add(b);
        var rng = new DeterministicRandom(Seed ^ ((ulong)Fought * 0xD1B54A32D192ED03UL) ^ ((ulong)_taken.Count << 40));
        while (_offer.Count < Offered && pool.Count > 0)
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
        sb.Append("conquest 1\n");
        sb.Append("faction ").Append(Faction.Id).Append('\n');
        sb.Append("seed ").Append(Seed.ToString(ci)).Append('\n');
        sb.Append("banners ").Append(Banners.ToString(ci)).Append('\n');
        sb.Append("fought ").Append(Fought.ToString(ci)).Append('\n');
        sb.Append("state ").Append(State.ToString().ToLowerInvariant()).Append('\n');
        if (Last != null) sb.Append("last ").Append(Last.Id).Append(LastWon ? " won" : " lost").Append('\n');
        sb.Append("taken ").Append(Ids(_taken, t => _content.Regions[t].Id)).Append('\n');
        sb.Append("boons ").Append(Ids(_boons, b => b.Id)).Append('\n');
        sb.Append("offer ").Append(Ids(_offer, b => b.Id)).Append('\n');
        sb.Append("guard ").Append(Ids(_guard, g => g.Encode())).Append('\n');
        return sb.ToString();
    }

    /// <summary>A conquest <see cref="Save"/> wrote, or null if it is not one (or its faction is gone). Regions, boons and units this game no longer has are left out.</summary>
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
        if (!fields.TryGetValue("conquest", out var version) || version != "1") return null;
        if (!fields.TryGetValue("faction", out var fid) || !content.TryGetFaction(fid, out var faction)) return null;
        if (!fields.TryGetValue("seed", out var seedText) || !ulong.TryParse(seedText, NumberStyles.Integer, ci, out ulong seed)) return null;
        var run = new ConquestRun(content, faction, seed);
        int Num(string key, int fallback) => fields.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, ci, out int n) ? n : fallback;
        run.Banners = Math.Clamp(Num("banners", StartBanners), 0, MostBanners);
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
