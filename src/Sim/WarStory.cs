using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim;

/// <summary>What a chapter of the war's story is (see <see cref="StoryBeat"/>).</summary>
public enum StoryBeatKind : byte
{
    /// <summary>One of the biggest battles of the war (<see cref="StoryBeat.Battle"/> is its place in <see cref="WarStory.Battles"/>).</summary>
    Battle,
    /// <summary><see cref="StoryBeat.Player"/> became the strongest side, ahead of <see cref="StoryBeat.Other"/>.</summary>
    Lead,
    /// <summary><see cref="StoryBeat.Player"/> lost at least half their strength within a minute.</summary>
    Broken,
    /// <summary>A town hall of <see cref="StoryBeat.Player"/>'s fell, to <see cref="StoryBeat.Other"/> (-1 if to no one).</summary>
    HallFell,
    /// <summary><see cref="StoryBeat.Player"/> went out of the war (lost their last town hall or gave up), in a war of three or more.</summary>
    Out,
}

/// <summary>A chapter of the war's story: when, what, who (and against whom, or -1), where, and how many fell, with its line of text.</summary>
public readonly record struct StoryBeat(long Tick, StoryBeatKind Kind, int Player, int Other, int X, int Z, int Fallen, int Battle, string Text);

/// <summary>
/// One of the war's battles as all its sides saw it (the battle reports of each side, see <see cref="BattleReports"/>, put
/// together): when and where, its name (<c>the battle in the north-west</c>), the sides in it, how many fell and who won it
/// (-1 if no one clearly did).
/// </summary>
public readonly record struct WarBattle(long Start, long End, int X, int Y, int Z, string Name, IReadOnlyList<int> Sides, int Fallen, int Winner);

/// <summary>A unit that stood out over the whole war: its valour, kills and rank, whether it is a hero, still alive, and in how many battles it stood out.</summary>
public readonly record struct WarStandout(int Id, int Def, int Owner, int Kills, int Valor, int Rank, bool Hero, bool Alive, int Battles);

/// <summary>Where the war ended, for the camera's last shot: what happened there, and a caption for it.</summary>
public enum FinaleKind : byte
{
    /// <summary>The last town hall fell (<see cref="WarStory.FinalX"/> etc. is where it stood).</summary>
    HallFell,
    /// <summary>The loser gave up: their town hall.</summary>
    Surrender,
    /// <summary>The winner held the ancient sites or their great work stood: their town hall.</summary>
    Triumph,
    /// <summary>Survival: the horde took the town.</summary>
    Overrun,
    /// <summary>A story mission's objectives done, or failed, or nothing else fits: the last big fight, or the player's town.</summary>
    Other,
}

/// <summary>
/// The story of the war, told when the match ends (see "The story of the war" in docs/rules.md): its name, how each side's
/// strength rose and fell (from <see cref="MatchStats"/>; <see cref="StatKind.Strength"/>), the turning points (who took the
/// lead, whose army was broken, which town halls fell, who went out), the biggest battles and the heroes and veterans who
/// stood out (from <see cref="BattleReports"/>), and what finally decided it. It only reads the match, so telling it
/// changes nothing. <see cref="Tell"/> works for any match that has sides: an ordinary or free-for-all match, a team match,
/// a conquest battle, a story mission and Survival (one side, nobody wins).
/// </summary>
public sealed class WarStory
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>At most this many chapters, battles and standouts are told.</summary>
    public const int MaxBeats = 7, MaxBattles = 3, MaxStandouts = 4;
    /// <summary>A lead counts as taken only if the new leader is this much stronger (percent) than the side behind them.</summary>
    public const int LeadPercent = 115;
    /// <summary>Columns from a town hall within which a battle is fought at that town.</summary>
    public const int TownReach = 30;
    /// <summary>The least strength a side must have had for its fall to half to be a broken army.</summary>
    public const int MinBroken = 200;
    /// <summary>The fewest fallen for a battle to be the one that decided the war.</summary>
    public const int MinTurnFallen = 20;

    /// <summary>The war's name, such as <c>The Twelve-Minute War</c>.</summary>
    public string Name { get; private init; } = "";
    /// <summary>The sides in the war, by player number.</summary>
    public IReadOnlyList<int> Sides { get; private init; } = Array.Empty<int>();
    /// <summary>Who won, or -1 (a draw, Survival, or no result).</summary>
    public int Winner { get; private init; } = -1;
    /// <summary>The side the winner beat last (the last rival out), or -1.</summary>
    public int Rival { get; private init; } = -1;
    public long EndTick { get; private init; }
    /// <summary>The chapters, in the order they happened.</summary>
    public IReadOnlyList<StoryBeat> Beats { get; private init; } = Array.Empty<StoryBeat>();
    /// <summary>The biggest battles, most fallen first.</summary>
    public IReadOnlyList<WarBattle> Battles { get; private init; } = Array.Empty<WarBattle>();
    /// <summary>The heroes and veterans who stood out, most valour first.</summary>
    public IReadOnlyList<WarStandout> Standouts { get; private init; } = Array.Empty<WarStandout>();
    /// <summary>What decided the war, in a sentence or two.</summary>
    public string Decided { get; private init; } = "";
    /// <summary>The tick of the moment that decided it (the decisive battle, the turn of the tide), or -1.</summary>
    public long DecidedAt { get; private init; } = -1;
    /// <summary>Where the camera ends the war, and what happened there.</summary>
    public FinaleKind Finale { get; private init; }
    public int FinalX { get; private init; }
    public int FinalY { get; private init; }
    public int FinalZ { get; private init; }
    /// <summary>A few words for the last shot, such as <c>The Elves' last town hall falls</c>.</summary>
    public string FinalCaption { get; private init; } = "";

    /// <summary>A match clock, such as <c>12:05</c>.</summary>
    public static string Clock(long tick)
    {
        long s = Math.Max(0, tick) / Tps;
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : $"{s / 60}:{s % 60:00}";
    }

    /// <summary>The side's name with "the" (<c>the Orcs</c>).</summary>
    public static string The(Simulation sim, int p) => p >= 0 && p < Simulation.WildPlayer ? "the " + sim.FactionOf(p).Name : "the wild";

    /// <summary>The side's name, possessive, with "the" (<c>the Orcs'</c>, <c>the Clan Kage's</c>).</summary>
    public static string Of(Simulation sim, int p)
    {
        string n = The(sim, p);
        return n.EndsWith('s') ? n + "'" : n + "'s";
    }

    /// <summary>The same with a capital letter.</summary>
    /// <summary>A side as a whole: <c>the Settlers</c>, or in a team match <c>the Settlers and their allies</c>.</summary>
    public static string Side(Simulation sim, int p)
    {
        foreach (int q in sim.Match.Players)
            if (sim.Allies.Allied(p, q)) return The(sim, p) + " and their allies";
        return The(sim, p);
    }

    public static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>Tells the story of the match as it stands (meant for when it is over).</summary>
    public static WarStory Tell(Simulation sim)
    {
        var match = sim.Match;
        var stats = sim.Stats;
        var sides = new List<int>(match.Players);
        long end = match.EndTick >= 0 ? match.EndTick : sim.Tick;
        int winner = match.Over ? match.Winner : -1;
        int rival = -1;
        long rivalOut = -1;
        foreach (int p in sides)
            if (p != winner && (winner < 0 || !sim.Allies.Allied(winner, p)) && match.OutAt(p) >= rivalOut)
                (rival, rivalOut) = (p, match.OutAt(p));

        var halls = Halls(sim);
        var battles = FindBattles(sim, sides, halls, end, winner);
        var top = new List<WarBattle>(battles);
        top.Sort((a, b) => b.Fallen != a.Fallen ? b.Fallen.CompareTo(a.Fallen) : a.Start.CompareTo(b.Start));
        if (top.Count > MaxBattles) top.RemoveRange(MaxBattles, top.Count - MaxBattles);

        // The strength of each side at each sample (samples are taken for every side on the same ticks).
        var ticks = new List<long>();
        foreach (int p in sides)
            if (stats.Samples(p).Count > ticks.Count)
            {
                ticks.Clear();
                foreach (var s in stats.Samples(p)) ticks.Add(s.Tick);
            }
        int Strength(int p, int k)
        {
            var list = stats.Samples(p);
            return k < list.Count ? list[k].Strength : 0;
        }
        bool InAt(int p, long tick) => match.OutAt(p) < 0 || match.OutAt(p) > tick;

        var beats = new List<(int Weight, StoryBeat Beat)>();
        // Turning points: the lead changing hands, and armies broken.
        int leader = -1;
        for (int k = 0; k < ticks.Count; k++)
        {
            int best = -1, bestS = 0, second = 0, secondP = -1;
            foreach (int p in sides)
            {
                if (!InAt(p, ticks[k]) && k > 0) continue;
                int s = Strength(p, k);
                if (best < 0 || s > bestS) (second, secondP, best, bestS) = (best < 0 ? 0 : bestS, best, p, s);
                else if (s > second || secondP < 0) (second, secondP) = (s, p);
            }
            if (sides.Count >= 2 && best >= 0 && secondP >= 0 && best != leader && bestS * 100 >= Math.Max(1, second) * LeadPercent && k > 0)
            {
                // The first leader is just who started strongest; a change is a turning point. In a team match a lead
                // passing between allies is not: they are on the same side.
                if (leader >= 0 && !sim.Allies.Allied(best, leader))
                {
                    var near = Near(battles, ticks[k - 1], ticks[k], best);
                    string why = near is { } nb ? $" after {nb.Name}" : "";
                    beats.Add((2, new StoryBeat(ticks[k], StoryBeatKind.Lead, best, leader, near?.X ?? -1, near?.Z ?? -1, near?.Fallen ?? 0, -1,
                        $"{Cap(The(sim, best))} took the lead from {The(sim, leader)}{why}.")));
                }
                leader = best;
            }
            else if (leader < 0 && best >= 0 && bestS > 0) leader = best;
            foreach (int p in sides)
            {
                if (k == 0) break;
                int was = Strength(p, k - 1), now = Strength(p, k);
                if (was >= MinBroken && now * 2 <= was && InAt(p, ticks[k - 1]))
                {
                    var near = Near(battles, ticks[k - 1], ticks[k], -1);
                    string where = near is { } nb ? $" in {nb.Name}" : "";
                    beats.Add((2, new StoryBeat(ticks[k], StoryBeatKind.Broken, p, near?.Winner ?? -1, near?.X ?? -1, near?.Z ?? -1, near?.Fallen ?? 0, -1,
                        $"{Cap(Of(sim, p))} army was broken{where}: {100 - now * 100 / was}% of their strength gone.")));
                }
            }
        }
        // The town halls that fell.
        foreach (var f in stats.HallFalls)
        {
            bool last = match.OutAt(f.Owner) == f.Tick;
            string to = f.By >= 0 && f.By < Simulation.WildPlayer ? $" to {The(sim, f.By)}" : f.By >= 0 ? " to the wild" : "";
            beats.Add((last ? 4 : 3, new StoryBeat(f.Tick, StoryBeatKind.HallFell, f.Owner, f.By, f.X, f.Z, 0, -1,
                $"{Cap(Of(sim, f.Owner))} {(last ? "last " : "")}town hall fell{to}.")));
        }
        // Sides out of a war of three or more (the last one out is the end itself).
        if (sides.Count >= 3)
            foreach (int p in sides)
            {
                long at = match.OutAt(p);
                if (at < 0 || at == end && winner >= 0) continue;
                bool fell = stats.HallFalls is var hf && Exists(hf, f => f.Owner == p && f.Tick == at);
                if (fell) continue; // its last town hall falling says it
                beats.Add((3, new StoryBeat(at, StoryBeatKind.Out, p, -1, -1, -1, 0, -1, $"{Cap(The(sim, p))} gave up the war.")));
            }
        // The biggest battles.
        for (int b = 0; b < top.Count; b++)
        {
            var wb = top[b];
            string how = wb.Winner >= 0
                ? $"{The(sim, wb.Winner)} won it, {wb.Fallen} fell"
                : $"no one came out ahead, {wb.Fallen} fell";
            beats.Add((1, new StoryBeat(wb.End, StoryBeatKind.Battle, wb.Winner, -1, wb.X, wb.Z, wb.Fallen, b, $"{Cap(wb.Name)}: {how}.")));
        }
        beats.Sort((a, b) => b.Weight != a.Weight ? b.Weight.CompareTo(a.Weight) : a.Beat.Tick.CompareTo(b.Beat.Tick));
        if (beats.Count > MaxBeats) beats.RemoveRange(MaxBeats, beats.Count - MaxBeats);
        var told = beats.ConvertAll(b => b.Beat);
        told.Sort((a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Kind.CompareTo(b.Kind));

        var (decided, decidedAt) = Decide(sim, sides, winner, rival, ticks, battles, Strength);
        var (finale, fx, fy, fz, caption) = FinaleOf(sim, winner, rival, end, battles);
        return new WarStory
        {
            Name = NameOf(sim, winner, end, battles),
            Sides = sides,
            Winner = winner,
            Rival = rival,
            EndTick = end,
            Beats = told,
            Battles = top,
            Standouts = FindStandouts(sim, sides, winner),
            Decided = decided,
            DecidedAt = decidedAt,
            Finale = finale,
            FinalX = fx,
            FinalY = fy,
            FinalZ = fz,
            FinalCaption = caption,
        };
    }

    private static bool Exists<T>(IReadOnlyList<T> list, Predicate<T> match)
    {
        foreach (var x in list)
            if (match(x)) return true;
        return false;
    }

    /// <summary>The war's name: how long it lasted, in words (<c>The Twelve-Minute War</c>), or its own for Survival and a draw.</summary>
    private static string NameOf(Simulation sim, int winner, long end, List<WarBattle> battles)
    {
        if (sim.Survival >= 0) return $"The Last Stand of {The(sim, sim.Survival)}";
        int minutes = (int)Math.Max(1, (end + 30 * Tps) / (60 * Tps));
        int fallen = 0;
        foreach (var b in battles) fallen += b.Fallen;
        if (fallen >= 400) return "The Great War";
        if (minutes > 90) return "The Long War";
        string length = minutes <= 20 ? Words[minutes] : minutes % 5 == 0 || minutes > 60 ? Tens(minutes) : Tens(minutes);
        return winner < 0 && sim.Match.Over ? $"The {length}-Minute War That No One Won" : $"The {length}-Minute War";
    }

    private static readonly string[] Words =
    {
        "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen",
        "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen", "Twenty",
    };

    private static string Tens(int n)
    {
        string[] tens = { "", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety" };
        return n % 10 == 0 ? tens[n / 10] : $"{tens[n / 10]}-{Words[n % 10]}";
    }

    /// <summary>Every town hall's middle and owner: those standing, and those that fell.</summary>
    private static List<(int Owner, int X, int Z)> Halls(Simulation sim)
    {
        var list = new List<(int, int, int)>();
        foreach (var b in sim.Buildings.All)
            if (b.Def.Kind == BuildingKind.TownHall && (uint)b.Owner < Simulation.WildPlayer)
                list.Add((b.Owner, b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2));
        foreach (var f in sim.Stats.HallFalls) list.Add((f.Owner, f.X, f.Z));
        return list;
    }

    /// <summary>Where a place is, in words: at a side's town, or by where it lies on the map (<c>in the north-west</c>).</summary>
    public static string Place(Simulation sim, int x, int z) => Place(sim, x, z, Halls(sim));

    private static string Place(Simulation sim, int x, int z, List<(int Owner, int X, int Z)> halls)
    {
        int bestD = int.MaxValue, owner = -1;
        foreach (var h in halls)
        {
            int dx = h.X - x, dz = h.Z - z, d = dx * dx + dz * dz;
            if (d < bestD) (bestD, owner) = (d, h.Owner);
        }
        if (owner >= 0 && bestD <= TownReach * TownReach) return $"at {Of(sim, owner)} town";
        int w = sim.World.SizeX, h2 = sim.World.SizeZ;
        int ox = x - w / 2, oz = z - h2 / 2;
        bool middleX = Math.Abs(ox) * 6 < w, middleZ = Math.Abs(oz) * 6 < h2;
        if (middleX && middleZ) return "in the heart of the land";
        // The map's north is up on the minimap: lower z.
        string ns = middleZ || Math.Abs(oz) * 5 < Math.Abs(ox) * 2 ? "" : oz < 0 ? "north" : "south";
        string ew = middleX || Math.Abs(ox) * 5 < Math.Abs(oz) * 2 ? "" : ox < 0 ? "west" : "east";
        return $"in the {(ns.Length > 0 && ew.Length > 0 ? ns + "-" + ew : ns + ew)}";
    }

    /// <summary>The battles of the war: each side's reports of them put together (two reports are the same battle if they overlap in time and place).</summary>
    private static List<WarBattle> FindBattles(Simulation sim, List<int> sides, List<(int Owner, int X, int Z)> halls, long end, int warWinner)
    {
        var found = new List<(long Start, long End, int X, int Y, int Z, List<int> Sides, int Fallen, int Winner, int Loser)>();
        int reach = BattleReports.JoinRadius * 2;
        foreach (int p in sides)
            foreach (var r in sim.Battles.Of(p))
            {
                int fallen = r.LostCount + r.KilledCount + r.AlliesLost;
                int k = found.FindIndex(f => f.Start <= r.End && r.Start <= f.End && Math.Abs(f.X - r.X) <= reach && Math.Abs(f.Z - r.Z) <= reach);
                if (k < 0)
                {
                    var list = new List<int> { p };
                    foreach (int foe in r.Foes)
                        if (!list.Contains(foe)) list.Add(foe);
                    found.Add((r.Start, r.End, r.X, r.Y, r.Z, list, fallen, r.Outcome == BattleOutcome.Won ? p : -1, r.Outcome == BattleOutcome.Lost ? p : -1));
                    continue;
                }
                var f = found[k];
                if (!f.Sides.Contains(p)) f.Sides.Add(p);
                foreach (int foe in r.Foes)
                    if (!f.Sides.Contains(foe)) f.Sides.Add(foe);
                found[k] = (Math.Min(f.Start, r.Start), Math.Max(f.End, r.End), f.X, f.Y, f.Z, f.Sides, Math.Max(f.Fallen, fallen),
                    f.Winner >= 0 ? f.Winner : r.Outcome == BattleOutcome.Won ? p : -1, f.Loser >= 0 ? f.Loser : r.Outcome == BattleOutcome.Lost ? p : -1);
            }
        var battles = new List<WarBattle>();
        foreach (var f in found)
        {
            // Won by the side that says it won, or, if only the loser filed a report, by the one foe it fought.
            int winner = f.Winner;
            if (winner < 0 && f.Loser >= 0)
            {
                var foes = f.Sides.FindAll(s => s != f.Loser && s < Simulation.WildPlayer);
                if (foes.Count == 1) winner = foes[0];
            }
            // Still being fought when the war ended: won by the side that won the war, whoever held the field.
            if (warWinner >= 0 && f.End >= end - Tps && f.Sides.Exists(s => s == warWinner || sim.Allies.Allied(warWinner, s)))
                winner = f.Sides.Contains(warWinner) ? warWinner : f.Sides.Find(s => sim.Allies.Allied(warWinner, s));
            f.Sides.Sort();
            battles.Add(new WarBattle(f.Start, f.End, f.X, f.Y, f.Z, "the battle " + Place(sim, f.X, f.Z, halls), f.Sides, f.Fallen, winner));
        }
        battles.Sort((a, b) => a.Start.CompareTo(b.Start));
        return battles;
    }

    /// <summary>The biggest battle that ended between two samples (or a little before), won by <paramref name="by"/> if that is not -1.</summary>
    private static WarBattle? Near(List<WarBattle> battles, long from, long to, int by)
    {
        WarBattle? best = null;
        foreach (var b in battles)
            if (b.End > from - MatchStats.SampleTicks && b.End <= to && (by < 0 || b.Winner == by) && (best == null || b.Fallen > best.Value.Fallen))
                best = b;
        return best;
    }

    /// <summary>The units that stood out most over the war: each one's standing in the battle reports added up, and the living by their valour now.</summary>
    private static List<WarStandout> FindStandouts(Simulation sim, List<int> sides, int winner)
    {
        var u = sim.Units;
        var by = new SortedDictionary<int, WarStandout>();
        foreach (int p in sides)
            foreach (var r in sim.Battles.Of(p))
                foreach (var s in r.Standouts)
                {
                    by.TryGetValue(s.Id, out var had);
                    by[s.Id] = new WarStandout(s.Id, s.Def, s.Owner, had.Kills + s.Kills, had.Valor + s.Valor, Math.Max(had.Rank, s.RankAfter),
                        s.Hero, s.Alive, had.Battles + 1);
                }
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !sides.Contains(u.Owner[i])) continue;
            int id = u.Id[i];
            var def = sim.Content.Units[u.Def[i]];
            bool known = by.TryGetValue(id, out var had);
            if (!known && u.Valor[i] < CombatSystem.RankValor[0] && !def.Hero) continue;
            by[id] = new WarStandout(id, u.Def[i], u.Owner[i], had.Kills, Math.Max(had.Valor, u.Valor[i]), Math.Max(had.Rank, sim.Combat.RankOf(i)),
                def.Hero, true, had.Battles);
        }
        var list = new List<WarStandout>();
        foreach (var kv in by)
        {
            var s = kv.Value;
            // Gone from the units: fell (or left the war).
            if (u.IndexOf(s.Id) is var i && (i < 0 || u.Hp[i] <= 0)) s = s with { Alive = false };
            if (s.Valor > 0 || s.Kills > 0 || s.Hero) list.Add(s);
        }
        // Heroes first, then by valour.
        list.Sort((a, b) => a.Hero != b.Hero ? b.Hero.CompareTo(a.Hero) : b.Valor != a.Valor ? b.Valor.CompareTo(a.Valor) : a.Id.CompareTo(b.Id));
        if (winner < 0)
        {
            if (list.Count > MaxStandouts) list.RemoveRange(MaxStandouts, list.Count - MaxStandouts);
            return list;
        }
        // The winners' side first; of the losers only the one who stood out most, as the foe they will remember.
        bool Won(int owner) => owner == winner || sim.Allies.Allied(winner, owner);
        var told = new List<WarStandout>();
        foreach (var s in list)
            if (Won(s.Owner) && told.Count < MaxStandouts - 1) told.Add(s);
        foreach (var s in list)
            if (!Won(s.Owner)) { told.Add(s); break; }
        foreach (var s in list)
            if (Won(s.Owner) && told.Count < MaxStandouts && !told.Contains(s)) told.Add(s);
        return told;
    }

    /// <summary>What decided the war, and when.</summary>
    private static (string, long) Decide(Simulation sim, List<int> sides, int winner, int rival, List<long> ticks, List<WarBattle> battles,
        Func<int, int, int> strength)
    {
        var match = sim.Match;
        if (sim.Survival >= 0)
        {
            var waves = sim.Waves;
            var big = Biggest(battles);
            return ($"{Cap(The(sim, sim.Survival))} held out through {waves.Beaten} wave{(waves.Beaten == 1 ? "" : "s")} and slew {waves.Slain} of the horde"
                + (big is { } b ? $"; their hardest fight was {b.Name} at {Clock(b.End)}, where {b.Fallen} fell." : "."), big?.End ?? -1);
        }
        if (winner < 0)
            return (match.Over ? "The last sides went out together: nobody was left to claim the land." : "The war was not over.", -1);
        if (sim.Mission != null && sim.Campaign.Won && match.ByDominion == false && rival >= 0 && match.InPlay(rival))
            return ($"{Cap(The(sim, winner))} did all that was asked of them.", -1);
        string tail = "";
        if (rival >= 0 && match.OutAt(rival) >= 0 && !Exists(sim.Stats.HallFalls, f => f.Owner == rival && f.Tick == match.OutAt(rival)) && !match.ByDominion && !match.ByAscendancy)
        {
            int k = ticks.Count - 1, mine = k >= 0 ? strength(winner, k) : 0, theirs = k >= 0 ? strength(rival, k) : 0;
            int pct = mine > 0 ? theirs * 100 / mine : 0;
            tail = pct >= 100 ? $" {Cap(The(sim, rival))} gave up while still as strong as {The(sim, winner)}."
                : $" {Cap(The(sim, rival))} gave up with {pct}% of {Of(sim, winner)} strength.";
        }
        if (match.ByDominion) tail = $" In the end {The(sim, winner)} held most of the ancient sites until the land was theirs.";
        if (match.ByAscendancy) tail = $" In the end {Of(sim, winner)} great work stood in the deep caves until none could stop it.";
        if (rival < 0 || ticks.Count < 2) return ($"{Cap(The(sim, winner))} won." + tail, -1);

        // The margin: the winner's strength over the strongest rival still in.
        int Margin(int k)
        {
            int most = 0;
            foreach (int p in sides)
                if (p != winner && !sim.Allies.Allied(winner, p) && (match.OutAt(p) < 0 || match.OutAt(p) >= ticks[k])) most = Math.Max(most, strength(p, k));
            // In a team match the winner's side is the winner and their allies together.
            int mine = strength(winner, k);
            foreach (int p in sides)
                if (sim.Allies.Allied(winner, p)) mine += strength(p, k);
            return mine - most;
        }
        int swingAt = -1, swing = 0, behindUntil = -1;
        int early = Math.Min((ticks.Count - 1) / 2, 3 * 60 * Tps / MatchStats.SampleTicks);
        for (int k = 1; k < ticks.Count; k++)
        {
            int d = Margin(k) - Margin(k - 1);
            if (d > swing) (swing, swingAt) = (d, k);
            if (k >= early && Margin(k) < 0) behindUntil = k;
        }
        // The battle that swung it: the biggest one the winner's side won as the margin grew most, if it was a real fight.
        // A swing with no such battle (the winner's army simply grew) is told some other way.
        WarBattle? turn = null;
        if (swingAt > 0)
            foreach (var b in battles)
                if (b.End > ticks[swingAt - 1] - MatchStats.SampleTicks && b.End <= ticks[swingAt] && b.Fallen >= MinTurnFallen
                    && b.Winner >= 0 && (b.Winner == winner || sim.Allies.Allied(winner, b.Winner)) && (turn == null || b.Fallen > turn.Value.Fallen))
                    turn = b;
        if (behindUntil >= 0 && behindUntil + 1 < ticks.Count)
        {
            long back = ticks[behindUntil + 1];
            var b = Near(battles, ticks[behindUntil], back, winner);
            return ($"A comeback: {The(sim, winner)} were behind {The(sim, rival)} until {Clock(back)}" + (b is { } bb ? $", when they won {bb.Name}" : "")
                + ", and from then on the war was theirs." + tail, back);
        }
        if (turn is { } t)
        {
            int lost = t.Fallen;
            return ($"{Cap(t.Name)} at {Clock(t.End)} decided it: {lost} fell there, and {Side(sim, rival)} never matched {Side(sim, winner)} again." + tail, t.End);
        }
        int ahead = 0;
        for (int k = 0; k < ticks.Count; k++)
            if (Margin(k) > 0) ahead++;
        if (ahead * 2 > ticks.Count)
            return ($"{Cap(The(sim, winner))} were the stronger side for most of the war and never let it go." + tail, -1);
        return (tail.Length > 0 ? tail.TrimStart() : $"{Cap(The(sim, winner))} won, though neither side was ever far ahead.", -1);
    }

    private static WarBattle? Biggest(List<WarBattle> battles)
    {
        WarBattle? best = null;
        foreach (var b in battles)
            if (best == null || b.Fallen > best.Value.Fallen) best = b;
        return best;
    }

    /// <summary>Where the war ended, for the camera.</summary>
    private static (FinaleKind, int, int, int, string) FinaleOf(Simulation sim, int winner, int rival, long end, List<WarBattle> battles)
    {
        var match = sim.Match;
        var falls = sim.Stats.HallFalls;
        if (falls.Count > 0 && falls[^1].Tick >= end - 20 * Tps)
        {
            var f = falls[^1];
            string caption = sim.Survival >= 0 ? $"The horde takes {Of(sim, f.Owner)} town" : $"{Cap(Of(sim, f.Owner))} last town hall falls";
            return (sim.Survival >= 0 ? FinaleKind.Overrun : FinaleKind.HallFell, f.X, f.Y, f.Z, caption);
        }
        Building? HallOf(int p) => p >= 0 ? sim.Economy.TownHall(p) : null;
        if (winner >= 0 && (match.ByDominion || match.ByAscendancy) && HallOf(winner) is { } wh)
            return (FinaleKind.Triumph, wh.X + wh.Def.SizeX / 2, wh.Y, wh.Z + wh.Def.SizeZ / 2,
                match.ByDominion ? $"The ancient sites are {Of(sim, winner)}" : $"{Cap(Of(sim, winner))} great work stands");
        int loser = sim.Survival >= 0 ? sim.Survival : rival;
        if (loser >= 0 && match.OutAt(loser) >= 0 && HallOf(loser) is { } lh)
            return (FinaleKind.Surrender, lh.X + lh.Def.SizeX / 2, lh.Y, lh.Z + lh.Def.SizeZ / 2, $"{Cap(The(sim, loser))} lay down their arms");
        WarBattle? last = null;
        foreach (var b in battles)
            if (b.End >= end - 60 * Tps && (last == null || b.Fallen > last.Value.Fallen)) last = b;
        if (last is { } lb) return (FinaleKind.Other, lb.X, lb.Y, lb.Z, winner >= 0 ? $"{Cap(Of(sim, winner))} victory" : "The war is over");
        int at = winner >= 0 ? winner : sim.Match.Players.Count > 0 ? sim.Match.Players[0] : -1;
        if (HallOf(at) is { } h)
            return (FinaleKind.Other, h.X + h.Def.SizeX / 2, h.Y, h.Z + h.Def.SizeZ / 2, winner >= 0 ? $"{Cap(Of(sim, winner))} victory" : "The war is over");
        return (FinaleKind.Other, sim.World.SizeX / 2, 0, sim.World.SizeZ / 2, "The war is over");
    }
}
