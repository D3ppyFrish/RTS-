using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Replay;

// Headless match runner: plays a match from a seed (scripted players, or computer players with --ai) or
// from a command log, at full speed with no Godot, records the state hash every N ticks, and checks
// repeated runs agree.
//
//   dotnet run -c Release --project tools/MatchRunner -- [options]
//     --log=FILE          replay this command log instead of generating a match (a replay the game saved,
//                         say); prints who won
//     --ai                computer players (AiPlayer) play each other from the usual start until one of
//                         them wins or time runs out; the replays must end with the same winner; after the result it says how
//                         many armies were walled out of a town and laid siege to it, and how many of them got in
//     --levels=A,B        with --ai: each player's level, in player order (classic, easy, normal or hard;
//                         default classic for all; the last one given goes for the rest)
//     --factions=A,B      with --ai: each player's faction id, in player order (default: the factions in data
//                         order, player 0 the first; settlers,settlers or orcs,orcs plays a mirror match)
//     --leaders=A,B       with --ai: each computer player's leader, in player order: a leader's id from
//                         data/leaders.json, random (the default, one by chance as in the game) or none
//     --fog               with --ai: play with fog of war
//     --dominion          with --ai: play with dominion (holding most of the ancient sites for 3 minutes wins)
//     --awakening         with --ai: play with the Awakening (the dark power wakes from 45 minutes and sends broods)
//     --events            with --ai: play with world events (great starfall, migration, blood moon, travelling fair);
//                         with --story, --trace or --standings prints each event and how it went at the end
//     --landfall          with --ai: play with the Landfall start (every side but the natives comes ashore by ship)
//     --survival          with --ai: play Survival, the first computer player holding out alone against the waves;
//                         prints each wave as it comes and is beaten, and how far the survivor got
//     --daynight          with --ai: play with day, night and weather
//     --no-lessons        nobody learns from their battles (Units/ArmySystem.Lessons.cs), for comparing matches with
//                         and without it; the replays too
//     --no-combos         with --ai: nobody makes combo moves (Units/CombatSystem.Combos.cs), for comparing matches
//                         with and without them; kept in the match's log ("no-combos 1"), so it replays the same
//                         anywhere. CI's AI matches play without them (scripts/ai-matches.sh)
//     --lessons           with --ai: print at the end what each side learned (ambushes met, raids' sides, banes)
//     --profile           with --ai: print where the time went, by system, each 5 game minutes and at the end
//     --story             with --ai: print what each computer player from Easy up decided, as it decides
//                         it (its journal; Hard's says the most)
//     --standings         with --ai: print at the end each player's faction, when it went out (or that it
//                         is still in), and its workers, soldiers, their power and its buildings (for
//                         balancing several factions in a free-for-all, issue #324), then how often
//                         soldiers teamed up on each combo move in the match
//     --stats             print each player's match statistics at the end of the first run (units
//                         trained, biggest army, kills, losses, goods gathered and spent, buildings
//                         finished and lost, techs; issue #388)
//     --trace             with --ai: print every minute what each player has (workers, soldiers and their
//                         worth, goods, buildings, housing) and what its army is doing (where its wave is, and
//                         whose soldiers and buildings its soldiers hit: pN, outN for a side already out, wild)
//     --seed=N            seed for a generated match (default 1234)
//     --world=XxYxZ       world size for a generated match (default 512x64x512; with --ai, the game's
//                         default map, 768x64x768)
//     --minutes=M         generated match length in game minutes (default 10; with --ai, at most this
//                         long, default 40)
//     --teams=T0,T1,...   with --ai: each player's team, in player order (players on one team are allies and
//                         win together; see AllianceSystem); the result says who won and what the allies said
//     --players=N         scripted players (default 2); with --ai, computer players in a free-for-all, the
//                         map getting a start for each (2 to 7, default 2)
//     --apm=N             dig/build commands per player per minute (default 600)
//     --units=N           units each player starts with; they get new orders every second (default 100)
//     --record=FILE       save the generated match as a command log (a replay)
//     --runs=N            replay the log N times and require identical hashes (default 2)
//     --hash-every=N      ticks between hash samples (default 1200 = one game minute)
//     --hashes=FILE       write the hash trace of the first run
//     --net-host=PORT     a networked match (issue #382): host it on PORT (0 for any free one) and wait for
//                         --peers=N (default 2) PCs in all to join; each PC's computer players play its own
//                         players (peer k plays player k, the host the players past the last peer, of
//                         --players, default one a peer); --seed, --world (default 256x64x256), --fog,
//                         --minutes (default 5) and --levels (one level) as above. Prints the final state hash,
//                         which every PC's must match; exit code 1 on a desync or a lost host
//     --net-join=ADDR:PORT  a networked match: join the host there (waiting up to 30 s for it to listen)
//     --net-watch=ADDR:PORT a networked match: watch the host's match there as a spectator (issue #409), after
//                         --watch-after=SECONDS if given (a late spectator, who catches up); exit code 1 on a desync
//     --net-map=FILE      with --net-host: play on this handmade map file (NAME.rtsmap) instead of a generated
//                         map, a side for each of its starts; it is sent to every PC that joins (issue #429)
//     --conquest          a whole conquest (see "Conquest" in docs/rules.md), a computer player standing in for the
//                         conqueror at --level (default normal) with --faction (default settlers), --seed the run's
//                         seed, --difficulty squire, captain (default) or warlord, --route full (every region before
//                         the last, the default) or short, --minutes a battle at most (default 60, then lost), --size
//                         the map, --as-made the realm as it was made (no dealing); prints each battle and how it ended
//     --battle            a stress match (BattleBench): --players (default 6) sides from the usual start in test mode,
//                         each with a big town of finished buildings and --soldiers=N (default 80) soldiers sent into
//                         one battle in the middle; --minutes default 3. With --profile, prints where the time
//                         went, by system, each game minute; --record saves it for the game's --scenario
//     --make-map=FILE     write a small playable handmade map (two starts on a field with a lake and a wood
//                         between them) to FILE and stop, for the --net-map checks
// Exit code 0 when every run matches, 1 on a mismatch, 2 on bad arguments, 3 when an --ai match ends
// with no winner.

var opts = new Dictionary<string, string>();
foreach (var a in args)
{
    var t = a.TrimStart('-');
    int eq = t.IndexOf('=');
    if (eq > 0) opts[t[..eq]] = t[(eq + 1)..]; else opts[t] = "true";
}

string Opt(string key, string fallback) => opts.TryGetValue(key, out var v) ? v : fallback;
var ci = CultureInfo.InvariantCulture;
if (opts.ContainsKey("no-lessons")) Rts.Sim.Units.ArmySystem.LearnInNewMatches = false;

if (opts.ContainsKey("conquest"))
{
    // --conquest: a whole conquest played headless, a computer player standing in for the conqueror.
    var conquerorLevel = Enum.Parse<AiLevel>(Opt("level", "normal"), ignoreCase: true);
    int conquestSize = int.Parse(Opt("size", Rts.Sim.World.RegionGenerator.DefaultSize.ToString(ci)), ci);
    long conquestTicks = long.Parse(Opt("minutes", "60"), ci) * 60 * Simulation.TicksPerSecond;
    return Rts.Tools.MatchRunner.ConquestPlay.Run(ulong.Parse(Opt("seed", "1234"), ci), Opt("faction", "settlers"), conquerorLevel,
        conquestSize, conquestTicks, Opt("route", "full") == "full",
        Enum.Parse<Rts.Sim.World.ConquestDifficulty>(Opt("difficulty", "captain"), ignoreCase: true), !opts.ContainsKey("as-made"));
}

List<int> told = new();
// --trace: one line a minute for each player still in the match.
void Trace(Simulation sim, IReadOnlyList<AiPlayer> players)
{
    if (opts.ContainsKey("story"))
    {
        // --story: each computer player's journal, as it is written.
        while (told.Count < players.Count) told.Add(0);
        for (int k = 0; k < players.Count; k++)
        {
            var journal = players[k].Journal;
            for (; told[k] < journal.Count; told[k]++)
            {
                var (tick, text) = journal[told[k]];
                Console.WriteLine($"{tick / (60 * Simulation.TicksPerSecond),2}:{tick / Simulation.TicksPerSecond % 60:D2} p{players[k].Player} {text}");
            }
        }
    }
    if (!opts.ContainsKey("trace") || sim.Tick % (60 * Simulation.TicksPerSecond) != 0) return;
    var u = sim.Units;
    // The dragon (MonsterSystem.Dragon.cs): where it is, what it is doing and whom it is after.
    foreach (var lair in sim.Monsters.Lairs)
    {
        if (lair.Monster.Dragon == null || lair.Pack.Count == 0 || u.IndexOf(lair.Pack[0]) is not (int d and >= 0)) continue;
        Console.WriteLine($"{sim.Tick / (60 * Simulation.TicksPerSecond),2}m dragon {(lair.Sleeping ? "asleep" : lair.Rampage.ToString().ToLowerInvariant())} " +
            $"at {u.X[d].FloorToInt()},{u.Z[d].FloorToInt()} hp {u.Hp[d]} after p{lair.RampagePlayer} visits {lair.Rampages} groundings {sim.Combat.Groundings} burned {sim.Combat.BuildingsBurned}");
    }
    // The living wilds (MonsterSystem.Wilds.cs): kills in the wild, dens taken or resettled, and the lairs standing by kind.
    {
        int kills = 0, taken = 0;
        var standing = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var lair in sim.Monsters.Lairs)
        {
            kills += lair.Kills;
            if (lair.TakenBy != 0) taken++;
            if (!lair.Cleared) standing[lair.Monster.Id] = standing.GetValueOrDefault(lair.Monster.Id) + 1;
        }
        var kinds = new List<string>();
        foreach (var (k, v) in standing) kinds.Add($"{k}:{v}");
        Console.WriteLine($"{sim.Tick / (60 * Simulation.TicksPerSecond),2}m wilds kills {kills} dens_taken {taken} lairs {string.Join(" ", kinds)}");
    }
    foreach (var ai in players)
    {
        int p = ai.Player;
        if (!sim.Match.InPlay(p)) continue;
        int workers = 0, soldiers = 0;
        long power = 0;
        var roles = new SortedDictionary<string, int>();
        var jobs = new SortedDictionary<string, int>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Subdued[i] || u.Town[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role == Rts.Sim.Units.UnitRole.Worker)
            {
                workers++;
                string job = u.Job[i] switch
                {
                    Rts.Sim.Units.UnitJob.Gather => u.JobBlock[i].ToString().ToLowerInvariant(),
                    Rts.Sim.Units.UnitJob.None => "idle",
                    var j => j.ToString().ToLowerInvariant(),
                };
                jobs[job] = jobs.GetValueOrDefault(job) + 1;
                continue;
            }
            if (!def.CanAttack || def.Role == Rts.Sim.Units.UnitRole.Trader) continue;
            soldiers++;
            power += (long)u.Hp[i] * def.Damage * Simulation.TicksPerSecond / Math.Max(1, def.AttackTicks);
            roles[def.Id] = roles.GetValueOrDefault(def.Id) + 1;
        }
        var kinds = new SortedDictionary<string, int>();
        foreach (var b in sim.Buildings.All)
            if (b.Owner == p && b.Active) kinds[b.Def.Id] = kinds.GetValueOrDefault(b.Def.Id) + 1;
        var stock = sim.Economy.Stockpile(p);
        var g = sim.Economy.Player(p).Gathered;
        string Join(SortedDictionary<string, int> d) { var l = new List<string>(); foreach (var (k, v) in d) l.Add($"{k}:{v}"); return string.Join(" ", l); }
        // Where its wave is and whose buildings and soldiers its soldiers are hitting (pN, "out" for a player who is out).
        string wave = "";
        if (ai.Wave.Count > 0)
        {
            long wx = 0, wz = 0;
            int n = 0;
            var hits = new SortedDictionary<string, int>();
            foreach (int id in ai.Wave)
            {
                int i = u.IndexOf(id);
                if (i < 0) continue;
                wx += u.X[i].FloorToInt(); wz += u.Z[i].FloorToInt(); n++;
                int owner = u.TargetBuilding[i] != 0 && sim.Buildings.Get(u.TargetBuilding[i]) is { } tb ? tb.Owner
                    : u.Target[i] != 0 && u.IndexOf(u.Target[i]) is var t && t >= 0 ? u.Owner[t] : int.MinValue;
                if (owner == int.MinValue) continue;
                string key = (u.TargetBuilding[i] != 0 ? "b" : "u") + (owner == Simulation.WildPlayer ? "wild" : sim.Match.InPlay(owner) ? $"p{owner}" : $"out{owner}");
                hits[key] = hits.GetValueOrDefault(key) + 1;
            }
            if (n > 0) wave = $" at {wx / n},{wz / n} hitting [{Join(hits)}]";
        }
        Console.WriteLine(string.Create(ci,
            $"{sim.Tick / (60 * Simulation.TicksPerSecond),2}m p{p} {ai.Level,-7} workers {workers,2} soldiers {soldiers,2} power {power / 1000,4}k pop {sim.Economy.Population(p)}/{sim.Economy.Housing(p)} food {stock[0]} wood {stock[1]} stone {stock[2]} mana {sim.Economy.Player(p).Mana} honour {sim.Economy.Player(p).Honour} (got {g[0]} {g[1]} {g[2]}) | wave {ai.Wave.Count} waves {ai.Waves} {ai.Doing}{wave} | {Join(jobs)} | {Join(roles)} | {Join(kinds)}"));
    }
}

// --profile: time spent in each system of the tick (Simulation.Timings); the rest of the wall time is the
// computer players' thinking and the commands they gave.
long[]? lastTimings = null;
long profileWall = 0, profileStart = 0, lastExpansions = 0;
Simulation? profiled = null;
IReadOnlyList<AiPlayer> profiledAis = Array.Empty<AiPlayer>();
// --standings: the match as it last stood.
Simulation? watched = null;
long combosSeen = -1;
// One column per kind of combo move, and the finishers that killed after them (cavalry charges, #716, added kinds 5 and 6).
int finisherKills = Enum.GetValues<Rts.Sim.Units.ComboKind>().Length;
int[,] combosBy = new int[Simulation.WildPlayer, finisherKills + 1];
int survivalCame = 0, survivalBeaten = 0;
(int Workers, int Soldiers, long Power, int Buildings) Strength(Simulation sim, int p)
{
    var u = sim.Units;
    int workers = 0, soldiers = 0, buildings = 0;
    long power = 0;
    for (int i = 0; i < u.Count; i++)
    {
        if (u.Owner[i] != p || u.Subdued[i] || u.Town[i] != 0) continue;
        var def = sim.Content.Units[u.Def[i]];
        if (def.Role == Rts.Sim.Units.UnitRole.Worker) { workers++; continue; }
        if (!def.CanAttack || def.Role == Rts.Sim.Units.UnitRole.Trader) continue;
        soldiers++;
        power += (long)u.Hp[i] * def.Damage * Simulation.TicksPerSecond / Math.Max(1, def.AttackTicks);
    }
    foreach (var b in sim.Buildings.All)
        if (b.Owner == p && b.Active) buildings++;
    return (workers, soldiers, power, buildings);
}
// --armies: every 5 game minutes, each player's soldiers by kind (most first), and how many monsters it has tamed.
void Armies(Simulation sim)
{
    if (sim.Tick % (5 * 60 * Simulation.TicksPerSecond) != 0) return;
    var u = sim.Units;
    foreach (int p in sim.Match.Players)
    {
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int tamed = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Town[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role == Rts.Sim.Units.UnitRole.Worker || !def.CanAttack || def.Role == Rts.Sim.Units.UnitRole.Trader) continue;
            if (def.Role == Rts.Sim.Units.UnitRole.Monster) tamed++;
            kinds[def.Id] = kinds.GetValueOrDefault(def.Id) + 1;
        }
        var list = new List<KeyValuePair<string, int>>(kinds);
        list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
        Console.WriteLine(string.Create(ci, $"{MinSec(sim.Tick)} army p{p} {sim.FactionOf(p).Id}: monsters {tamed}; ") +
            string.Join(", ", list.ConvertAll(k => $"{k.Key} {k.Value}")));
    }
}
// --lessons: what each side learned from its battles (Units/ArmySystem.Lessons.cs), and how the ambushes went.
void Lessons(Simulation sim)
{
    var armies = sim.Armies;
    Console.WriteLine(string.Create(ci, $"Lessons ({(armies.Learns ? "on" : "off")}): {sim.Combat.AmbushBlows} blows struck out of ambushes, {armies.TrapsLearned} times caught in or finding one"));
    foreach (int p in sim.Match.Players)
    {
        var parts = new List<string>();
        foreach (var t in armies.Traps(p)) parts.Add(string.Create(ci, $"trap of P{t.Rival} at {t.X},{t.Z} x{t.Times}{(t.Avoided ? " (avoided)" : "")}"));
        foreach (int r in sim.Match.Players)
        {
            if (r == p) continue;
            if (armies.Approach(p, r) is { } way) parts.Add(string.Create(ci, $"P{r} raids from side {way.Side} x{way.Times}"));
            if (armies.Bane(p, r) is { } bane) parts.Add($"P{r}'s bane {bane}");
        }
        Console.WriteLine($"  P{p}: {(parts.Count == 0 ? "nothing" : string.Join("; ", parts))}");
    }
}

// Each new combo move counted for the side that made it (the core keeps them a couple of seconds, for drawing).
void CountCombos(Simulation sim)
{
    foreach (var m in sim.Combat.Combos)
    {
        if (m.Tick <= combosSeen) continue;
        int i = sim.Units.IndexOf(m.By);
        if (i < 0 || sim.Units.Owner[i] >= Simulation.WildPlayer) continue;
        int p = sim.Units.Owner[i];
        // Charges (ChargeImpact, Trampled) are counted with the charges, not here: the columns are the five teamwork moves.
        if (m.Kind > Rts.Sim.Units.ComboKind.Finisher) continue;
        combosBy[p, (int)m.Kind]++;
        if (m.Kind == Rts.Sim.Units.ComboKind.Finisher && m.Killed) combosBy[p, finisherKills]++;
    }
    if (sim.Combat.Combos.Count > 0) combosSeen = Math.Max(combosSeen, sim.Combat.Combos[^1].Tick);
}
void Standings(Simulation sim)
{
    foreach (int p in sim.Match.Players)
    {
        long out_ = sim.Match.OutAt(p);
        var (w, s, pw, b) = Strength(sim, p);
        string when = out_ >= 0 ? string.Create(ci, $"out at {out_ / (60 * Simulation.TicksPerSecond)}:{out_ / Simulation.TicksPerSecond % 60:D2}") : "in";
        Console.WriteLine(string.Create(ci,
            $"standing p{p} {sim.FactionOf(p).Id,-10} {when,-12} workers {w,3} soldiers {s,3} power {pw / 1000,5}k buildings {b,3}"));
    }
    // Prisoners taken and what became of them (Units/PrisonerSystem.cs).
    var pr = sim.Prisoners;
    Console.WriteLine(string.Create(ci,
        $"prisoners taken {pr.Taken} held {pr.All.Count} rescued {pr.Rescued} ransomed {pr.Ransomed} worked {pr.Worked} won over {pr.WonOver} released {pr.Released}"));
    // How often soldiers teamed up on each combo move (CombatSystem.Combos.cs): all sides together, then each side's own.
    var c = sim.Combat;
    Console.WriteLine(string.Create(ci,
        $"combos covers {c.ShieldCovers} checks {c.SpearChecks} charges {c.CounterCharges} pincers {c.Pincers} finishers {c.ComboFinishers}"));
    foreach (int p in sim.Match.Players)
        Console.WriteLine(string.Create(ci,
            $"combos p{p} {sim.FactionOf(p).Id,-10} covers {combosBy[p, 0],3} checks {combosBy[p, 1],3} charges {combosBy[p, 2],3} pincers {combosBy[p, 3],3} finishers {combosBy[p, 4],3} kills {combosBy[p, finisherKills],3}"));
}
void Profile(Simulation sim, IReadOnlyList<AiPlayer> players, bool end = false)
{
    long now = Stopwatch.GetTimestamp();
    if (sim.Timings == null)
    {
        sim.Timings = new long[Simulation.StepNames.Length];
        profileStart = now;
        profiled = sim;
        foreach (var ai in players) ai.Timings = new AiTimings();
        profiledAis = players;
        return;
    }
    if (!end && sim.Tick % (5 * 60 * Simulation.TicksPerSecond) != 0) return;
    AiThinking(end);
    long wall = now - profileStart;
    long[] t = sim.Timings;
    if (end) { lastTimings = null; profileWall = 0; lastExpansions = 0; }
    var last = lastTimings ?? new long[t.Length];
    long sum = 0, span = wall - profileWall;
    for (int i = 0; i < t.Length; i++) sum += t[i] - last[i];
    double Ms(long x) => x * 1000.0 / Stopwatch.Frequency;
    var order = new List<int>();
    for (int i = 0; i < t.Length; i++) order.Add(i);
    order.Sort((a, b) => (t[b] - last[b]).CompareTo(t[a] - last[a]));
    var parts = new List<string>();
    foreach (int i in order.GetRange(0, 6)) parts.Add(string.Create(ci, $"{Simulation.StepNames[i]} {Ms(t[i] - last[i]):F0}"));
    int alive = 0;
    for (int i = 0; i < sim.Units.Count; i++) if (sim.Units.Hp[i] > 0) alive++;
    long exp = sim.Paths.Expansions - lastExpansions;
    lastExpansions = sim.Paths.Expansions;
    string when = end ? "total" : $"{sim.Tick / (60 * Simulation.TicksPerSecond),3}m";
    Console.WriteLine(string.Create(ci,
        $"{when} units {alive,5}: {Ms(span),7:F0} ms (sim {Ms(sum):F0}, AI and commands {Ms(span - sum):F0}) paths {exp / 1000}k nodes, {sim.Paths.FieldCount} fields | {string.Join(", ", parts)}"));
    if (end)
    {
        var all = new List<string>();
        foreach (int i in order) if (t[i] > 0) all.Add(string.Create(ci, $"{Simulation.StepNames[i]} {Ms(t[i]):F0}"));
    Console.WriteLine("  by system (ms): " + string.Join(", ", all));
        return;
    }
    profileWall = wall;
    lastTimings = (long[])t.Clone();
}
// --profile with --ai: each computer player's slowest think in the span (and the part that took most of it); at the
// end, its thinking by part (AiTimings).
void AiThinking(bool end)
{
    double Ms(long x) => x * 1000.0 / Stopwatch.Frequency;
    if (!end)
    {
        var slow = new List<string>();
        foreach (var ai in profiledAis)
        {
            var t = ai.Timings!;
            string sub = t.SlowestSub.Length > 0 ? string.Create(ci, $", {t.SlowestSub[(t.SlowestSub.IndexOf(':') + 2)..]} {Ms(t.SlowestSubTicks):F1}") : "";
            slow.Add(string.Create(ci, $"p{ai.Player} {Ms(t.Slowest):F1} ({t.SlowestPart}{sub})"));
            t.ClearSlowest();
        }
        Console.WriteLine("  slowest think (ms): " + string.Join(", ", slow));
        return;
    }
    var parts = new SortedDictionary<string, (long Total, long Slowest)>();
    long all = 0;
    foreach (var ai in profiledAis)
    {
        all += ai.Timings!.Total;
        foreach (var (k, v) in ai.Timings.Parts)
            parts[k] = parts.TryGetValue(k, out var p) ? (p.Total + v.Total, Math.Max(p.Slowest, v.Slowest)) : v;
    }
    var order = new List<KeyValuePair<string, (long Total, long Slowest)>>(parts);
    order.Sort((a, b) => b.Value.Total.CompareTo(a.Value.Total));
    Console.WriteLine(string.Create(ci, $"  computer players' thinking {Ms(all):F0} ms, by part (in all / slowest once; a part after a colon is within the one before it):"));
    foreach (var (k, v) in order) Console.WriteLine(string.Create(ci, $"    {k,-28} {Ms(v.Total),8:F0} / {Ms(v.Slowest),6:F1}"));
}
// --profile on a replay: per game minute, the wall time of the ticks, the slowest tick, units alive, by system.
long replaySum = 0, replaySlowest = 0, replayTick = 0, replayAllocated = 0, replayStarted = 0, lateSum = 0, lateTicks = 0, lateSlowest = 0;
long[]? replayTimings = null, tickBefore = null;
string slowestParts = "";
void ReplayTotals(Simulation sim)
{
    var t = sim.Timings!;
    var order = new List<int>();
    for (int i = 0; i < t.Length; i++) if (t[i] > 0) order.Add(i);
    order.Sort((a, b) => t[b].CompareTo(t[a]));
    Console.WriteLine("  by system (ms): " + string.Join(", ", order.ConvertAll(i => string.Create(ci, $"{Simulation.StepNames[i]} {t[i] * 1000.0 / Stopwatch.Frequency:F0}"))));
}
void ReplayProfile(Simulation sim, bool before)
{
    long now = Stopwatch.GetTimestamp();
    if (sim.Timings == null)
        Console.WriteLine(string.Create(ci, $"  match built in {(now - replayStarted) * 1000.0 / Stopwatch.Frequency:F0} ms (map, walk graph, wilds)"));
    if (sim.Timings == null) { sim.Timings = new long[Simulation.StepNames.Length]; replayTimings = new long[sim.Timings.Length]; tickBefore = new long[sim.Timings.Length]; }
    if (before) { replayTick = now; Array.Copy(sim.Timings, tickBefore!, sim.Timings.Length); return; }
    replaySum += now - replayTick;
    if (sim.Tick > 60 * Simulation.TicksPerSecond)
    {
        // After the first game minute (the code warming up), for --max-tick-ms and --max-slowest-ms.
        lateSum += now - replayTick;
        lateTicks++;
        lateSlowest = Math.Max(lateSlowest, now - replayTick);
    }
    if (now - replayTick > replaySlowest)
    {
        // The slowest tick so far this minute: its biggest systems.
        replaySlowest = now - replayTick;
        var worst = new List<(long, string)>();
        for (int i = 0; i < sim.Timings.Length; i++) worst.Add((sim.Timings[i] - tickBefore![i], Simulation.StepNames[i]));
        worst.Sort((a, b) => b.Item1.CompareTo(a.Item1));
        slowestParts = string.Join(" ", worst.GetRange(0, 3).ConvertAll(w => string.Create(ci, $"{w.Item2} {w.Item1 * 1000.0 / Stopwatch.Frequency:F1}")));
    }
    if (sim.Tick % (60 * Simulation.TicksPerSecond) != 0) return;
    double Ms(long x) => x * 1000.0 / Stopwatch.Frequency;
    var t = sim.Timings;
    var order = new List<int>();
    for (int i = 0; i < t.Length; i++) order.Add(i);
    var last = replayTimings!;
    order.Sort((a, b) => (t[b] - last[b]).CompareTo(t[a] - last[a]));
    var parts = new List<string>();
    foreach (int i in order) if (t[i] - last[i] > 0 && parts.Count < 6) parts.Add(string.Create(ci, $"{Simulation.StepNames[i]} {Ms(t[i] - last[i]):F0}"));
    int alive = 0;
    for (int i = 0; i < sim.Units.Count; i++) if (sim.Units.Hp[i] > 0) alive++;
    long span = replaySum;
    // Memory: what the managed heap holds (after a full collection), and what was allocated this minute.
    long allocated = GC.GetTotalAllocatedBytes();
    string memory = string.Create(ci, $"heap {GC.GetTotalMemory(true) / 1048576.0:F0} MB, made {(allocated - replayAllocated) / 1048576.0:F0} MB");
    replayAllocated = allocated;
    Console.WriteLine(string.Create(ci,
        $"{sim.Tick / (60 * Simulation.TicksPerSecond),3}m units {alive,5}: {Ms(span),7:F0} ms, {Ms(span) / (60 * Simulation.TicksPerSecond):F2} ms a tick, slowest {Ms(replaySlowest):F1} ms ({slowestParts}), {memory} | {string.Join(", ", parts)}"));
    replaySum = 0;
    replaySlowest = 0;
    replayTimings = (long[])t.Clone();
}
// With --ai: the armies that were walled out of a town they attacked and laid siege to it (issue #651), and of those the
// ones that got in (the breach fell, or they went over the wall), by army id.
var besieging = new SortedSet<int>();
var gotIn = new SortedSet<int>();
void CountSieges(Simulation sim, IReadOnlyList<AiPlayer> _)
{
    foreach (var a in sim.Armies.All)
    {
        if (a.Step is Rts.Sim.Units.SiegeStep.Breaching or Rts.Sim.Units.SiegeStep.Escalade) besieging.Add(a.Id);
        else if (a.Step == Rts.Sim.Units.SiegeStep.Pouring && besieging.Contains(a.Id)) gotIn.Add(a.Id);
    }
}
void Watch(Simulation sim, IReadOnlyList<AiPlayer> players)
{
    CountSieges(sim, players);
    watched = sim;
    if (opts.ContainsKey("standings")) CountCombos(sim);
    if (opts.ContainsKey("profile")) Profile(sim, players);
    if (opts.ContainsKey("trace") || opts.ContainsKey("story")) Trace(sim, players);
    if (sim.Survival >= 0) SurvivalReport(sim);
    if (opts.ContainsKey("armies")) Armies(sim);
}
string MinSec(long ticks) => string.Create(ci, $"{ticks / (60 * Simulation.TicksPerSecond)}:{ticks / Simulation.TicksPerSecond % 60:D2}");
// --survival: each wave as it comes and as it is beaten.
void SurvivalReport(Simulation sim)
{
    var w = sim.Waves;
    if (w.Came == survivalCame && w.Beaten == survivalBeaten) return;
    for (int n = survivalCame + 1; n <= w.Came; n++)
        Console.WriteLine(string.Create(ci, $"{MinSec(sim.Tick)} wave {n} comes: {w.WaveOf(n).Def.Name}"));
    if (w.Beaten > survivalBeaten) Console.WriteLine(string.Create(ci, $"{MinSec(sim.Tick)} {w.Beaten} waves beaten, score {w.Score}"));
    (survivalCame, survivalBeaten) = (w.Came, w.Beaten);
}

try
{
    if (opts.TryGetValue("make-map", out var makeMap))
    {
        var made = Rts.Sim.World.MapEditor.Flat(29, 192, 64, 192, treeScale: 1);
        Rts.Sim.World.MapEditor.Level(made, 96, 96, 14, Rts.Sim.World.MapEditor.WaterLevel(made) - 3);
        Rts.Sim.World.MapEditor.Flood(made, 96, 96, 14);
        Rts.Sim.World.MapEditor.Plant(made, 96, 50, 16, 12);
        Rts.Sim.World.MapEditor.PlaceStart(made, 0, 32, 96);
        Rts.Sim.World.MapEditor.PlaceStart(made, 1, 160, 96);
        if (Path.GetDirectoryName(Path.GetFullPath(makeMap)) is { } dir) Directory.CreateDirectory(dir);
        using (var file = File.Create(makeMap)) made.Save(file);
        Console.WriteLine($"Made the map {makeMap} ({made.Starts.Count} starts, hash {made.ComputeHash():x16})");
        return 0;
    }
    if (opts.ContainsKey("net-host") || opts.ContainsKey("net-join") || opts.ContainsKey("net-watch")) return Rts.Tools.MatchRunner.NetMatch.Run(opts);
    int runs = int.Parse(Opt("runs", "2"), ci);
    int hashEvery = int.Parse(Opt("hash-every", "1200"), ci);
    // --runs=0 with --ai plays the match without replaying it (balance sweeps: scripts/ai-pairs.sh).
    if ((runs < 1 && !(runs == 0 && opts.ContainsKey("ai"))) || hashEvery < 1)
        throw new ArgumentException("--runs and --hash-every must be at least 1 (--runs may be 0 with --ai)");

    var total = Stopwatch.StartNew();
    CommandLog log;
    // With --ai: who won (-1 for nobody) and when.
    int? aiWinner = null;
    long aiEnd = -1;
    string Clock(long ticks) => string.Create(ci, $"{ticks / (60 * Simulation.TicksPerSecond)}:{ticks / Simulation.TicksPerSecond % 60:D2}");
    if (opts.TryGetValue("log", out var logPath))
    {
        using var reader = File.OpenText(logPath);
        log = CommandLog.Read(reader);
        Console.WriteLine($"Loaded {logPath}: {log.Commands.Count} commands, {log.Ticks} ticks");
    }
    else if (opts.ContainsKey("ai"))
    {
        // Computer players play on the game's default map (issue #67).
        var size = Opt("world", $"{Rts.Sim.World.RegionGenerator.DefaultSize}x{Rts.Sim.World.RegionGenerator.DefaultHeight}x{Rts.Sim.World.RegionGenerator.DefaultSize}").Split('x');
        if (size.Length != 3) throw new ArgumentException("--world must look like 512x64x512");
        double minutes = double.Parse(Opt("minutes", "40"), ci);
        long ticks = (long)Math.Round(minutes * 60 * Simulation.TicksPerSecond);
        var sw = Stopwatch.StartNew();
        var levels = new List<AiLevel>();
        foreach (var name in Opt("levels", "classic").Split(','))
            levels.Add(Enum.TryParse<AiLevel>(name.Trim(), ignoreCase: true, out var level)
                ? level : throw new ArgumentException($"--levels: unknown level '{name}' (classic, easy, normal or hard)"));
        int players = int.Parse(Opt("players", "2"), ci);
        if (players < 2 || players > Rts.Sim.World.RegionGenerator.MaxStarts)
            throw new ArgumentException($"--players: 2 to {Rts.Sim.World.RegionGenerator.MaxStarts} computer players");
        string?[]? factions = opts.TryGetValue("factions", out var fs)
            ? Array.ConvertAll(fs.Split(','), f => (string?)f.Trim())
            : null;
        if (factions != null)
            foreach (var id in factions)
                if (!Rts.Sim.Content.ContentDb.Default.TryGetFaction(id!, out _))
                    throw new ArgumentException($"--factions: unknown faction '{id}'");
        string?[]? leaders = opts.TryGetValue("leaders", out var ls)
            ? Array.ConvertAll(ls.Split(','), l => l.Trim() == "none" ? null : (string?)l.Trim())
            : null;
        if (leaders != null)
            foreach (var id in leaders)
                if (id != null && id != AiPlayer.AnyLeader && Rts.Sim.Content.ContentDb.Default.Leader(id) == null)
                    throw new ArgumentException($"--leaders: unknown leader '{id}' (an id from data/leaders.json, random or none)");
        int[]? teams = opts.TryGetValue("teams", out var ts) ? Array.ConvertAll(ts.Split(','), t => int.Parse(t.Trim(), ci)) : null;
        var result = AiMatch.Play(ulong.Parse(Opt("seed", "1234"), ci),
            int.Parse(size[0], ci), int.Parse(size[1], ci), int.Parse(size[2], ci), ticks, levels: levels, fog: opts.ContainsKey("fog"),
            watch: opts.ContainsKey("trace") || opts.ContainsKey("story") || opts.ContainsKey("profile") || opts.ContainsKey("standings") || opts.ContainsKey("survival") || opts.ContainsKey("armies") || opts.ContainsKey("lessons") ? Watch : CountSieges,
            dayNight: opts.ContainsKey("daynight"), dominion: opts.ContainsKey("dominion"),
            awakening: opts.ContainsKey("awakening"), factions: factions, players: players,
            landfall: opts.ContainsKey("landfall"), leaders: leaders, survival: opts.ContainsKey("survival") ? 0 : -1,
            mission: opts.TryGetValue("mission", out var mission) ? mission : null, worldEvents: opts.ContainsKey("events"), teams: teams,
            noCombos: opts.ContainsKey("no-combos"));
        if (profiled != null) Profile(profiled, Array.Empty<AiPlayer>(), end: true);
        if (opts.ContainsKey("standings") && watched != null) Standings(watched);
        if (opts.ContainsKey("lessons") && watched != null) Lessons(watched);
        if (watched != null && opts.ContainsKey("events"))
            foreach (var e in watched.Happenings.Past)
                Console.WriteLine(string.Create(ci, $"World event {e.Index}: {e.Def.Id} at {e.StartsAt / Simulation.TicksPerSecond / 60}:{e.StartsAt / Simulation.TicksPerSecond % 60:00} " +
                    $"({e.Phase}) spot {e.X},{e.Z} left {e.Left} came {e.Came} hunted {e.Hunted} traded {string.Join("/", System.Linq.Enumerable.Take(e.Traded, players))}"));
        if (watched is { Survival: >= 0 } held)
            Console.WriteLine(string.Create(ci, $"Survival: {held.Waves.Came} waves came, {held.Waves.Beaten} beaten, {held.Waves.Slain} monsters slain, score {held.Waves.Score}"));
        if (teams != null && result.Final is { } final)
        {
            var al = final.Allies;
            var won = new List<int>();
            foreach (int p in final.Match.Players)
                if (final.Match.Won(p)) won.Add(p);
            string who = won.Count > 0 ? "players " + string.Join(",", won) + " won together" : "no team won";
            Console.WriteLine("Teams " + string.Join(",", teams) + ": " + who + "; " + al.CallsMade + " ally calls, " + al.Agreed + " agreed, "
                + al.Refused + " refused, " + al.Gifts + " gifts of " + al.GoodsGiven + " goods");
        }
        log = result.Log;
        aiWinner = result.Winner;
        aiEnd = result.EndTick;
        string outcome = result.Winner >= 0 ? $"player {result.Winner} won at {Clock(result.EndTick)}"
            : result.EndTick >= 0 ? $"a draw at {Clock(result.EndTick)}" : $"nobody had won after {Clock(log.Ticks)}";
        Console.WriteLine(string.Create(ci,
            $"AI match: seed {log.Seed}, world {log.SizeX}x{log.SizeY}x{log.SizeZ}: {outcome}; {log.Commands.Count} commands in {sw.ElapsedMilliseconds} ms"));
        Console.WriteLine($"Sieges: {besieging.Count} armies walled out of a town laid siege to it, {gotIn.Count} of them got in");
    }
    else if (opts.ContainsKey("battle"))
    {
        var size = Opt("world", $"{Rts.Sim.World.RegionGenerator.DefaultSize}x{Rts.Sim.World.RegionGenerator.DefaultHeight}x{Rts.Sim.World.RegionGenerator.DefaultSize}").Split('x');
        if (size.Length != 3) throw new ArgumentException("--world must look like 512x64x512");
        double minutes = double.Parse(Opt("minutes", "3"), ci);
        var sw = Stopwatch.StartNew();
        string?[]? factions = opts.TryGetValue("factions", out var bf) ? Array.ConvertAll(bf.Split(','), f => (string?)f.Trim()) : null;
        log = BattleBench.Generate(ulong.Parse(Opt("seed", "1234"), ci), int.Parse(size[0], ci), int.Parse(size[1], ci), int.Parse(size[2], ci),
            (long)Math.Round(minutes * 60 * Simulation.TicksPerSecond), out int benchBuildings, out int benchArmy, out var benchField, players: int.Parse(Opt("players", "6"), ci),
            soldiers: int.Parse(Opt("soldiers", "80"), ci), factions: factions);
        Console.WriteLine(string.Create(ci,
            $"Battle bench: seed {log.Seed}, world {log.SizeX}x{log.SizeY}x{log.SizeZ}, {log.Players} sides, {benchBuildings} buildings, {benchArmy} soldiers, battlefield {benchField.X},{benchField.Z}, {log.Ticks} ticks ({minutes} min), {log.Commands.Count} commands in {sw.ElapsedMilliseconds} ms"));
    }
    else
    {
        var size = Opt("world", "512x64x512").Split('x');
        if (size.Length != 3) throw new ArgumentException("--world must look like 512x64x512");
        double minutes = double.Parse(Opt("minutes", "10"), ci);
        long ticks = (long)Math.Round(minutes * 60 * Simulation.TicksPerSecond);
        int apm = int.Parse(Opt("apm", "600"), ci);
        var sw = Stopwatch.StartNew();
        log = ScriptedMatch.Generate(ulong.Parse(Opt("seed", "1234"), ci),
            int.Parse(size[0], ci), int.Parse(size[1], ci), int.Parse(size[2], ci), ticks,
            players: int.Parse(Opt("players", "2"), ci), actionsPerSecond: Math.Max(1, apm / 60),
            startUnits: int.Parse(Opt("units", "100"), ci));
        Console.WriteLine(string.Create(ci,
            $"Generated match: seed {log.Seed}, world {log.SizeX}x{log.SizeY}x{log.SizeZ}, {log.StartUnits} units per player, {log.Ticks} ticks ({minutes} min), {log.Commands.Count} commands in {sw.ElapsedMilliseconds} ms"));
    }

    if (opts.TryGetValue("record", out var recordPath))
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(recordPath))!);
        using var w = new StreamWriter(recordPath) { NewLine = "\n" };
        log.Write(w);
        Console.WriteLine($"Recorded command log to {recordPath}");
    }

    // Replay through the text format so the saved log is what gets checked.
    var replayLog = CommandLog.Parse(log.ToString());
    List<HashSample>? first = null;
    for (int r = 1; r <= runs; r++)
    {
        var sw = Stopwatch.StartNew();
        replayStarted = Stopwatch.GetTimestamp();
        // --profile without --ai: the first run's replay timed by system, each game minute.
        bool timed = r == 1 && opts.ContainsKey("profile") && !opts.ContainsKey("ai");
        var samples = MatchReplay.Run(replayLog, hashEvery, out var sim, timed ? ReplayProfile : null);
        if (timed) ReplayTotals(sim);
        double secs = sw.Elapsed.TotalSeconds;
        if (timed && lateTicks > 0)
        {
            // A speed check (CI): the rules' time a tick after the first minute, on average and at most.
            double avg = lateSum * 1000.0 / Stopwatch.Frequency / lateTicks, slowest = lateSlowest * 1000.0 / Stopwatch.Frequency;
            Console.WriteLine(string.Create(ci, $"  after the first minute: {avg:F2} ms a tick on average, slowest {slowest:F1} ms"));
            string? tooSlow = null;
            if (opts.TryGetValue("max-tick-ms", out var maxAvg) && avg > double.Parse(maxAvg, ci))
                tooSlow = string.Create(ci, $"{avg:F2} ms a tick on average, over the limit of {maxAvg}");
            else if (opts.TryGetValue("max-slowest-ms", out var maxSlow) && slowest > double.Parse(maxSlow, ci))
                tooSlow = string.Create(ci, $"slowest tick {slowest:F1} ms, over the limit of {maxSlow}");
            if (tooSlow != null)
            {
                Console.Error.WriteLine("TOO SLOW: " + tooSlow);
                return 1;
            }
        }
        Console.WriteLine(string.Create(ci,
            $"Run {r}: {samples[^1].Tick} ticks in {secs:F2} s ({samples[^1].Tick / Math.Max(secs, 1e-9):F0} ticks/s), final hash {samples[^1].Hash:X16}"));
        if (r == 1)
        {
            var m = sim.Match;
            Console.WriteLine("Result: " + (m.Winner >= 0 ? $"player {m.Winner} won{(m.ByDominion ? " by dominion" : m.ByAscendancy ? " by ascendancy" : "")} at {Clock(m.EndTick)}"
                : m.Over ? $"a draw at {Clock(m.EndTick)}" : "nobody has won"));
            if (opts.ContainsKey("stats")) Console.Write(sim.Stats.Report());
        }
        if (aiWinner is int won && (sim.Match.Winner != won || sim.Match.EndTick != aiEnd))
        {
            Console.Error.WriteLine(string.Create(ci,
                $"DESYNC: run {r} ended with winner {sim.Match.Winner} at tick {sim.Match.EndTick}, the match with winner {won} at tick {aiEnd}"));
            return 1;
        }
        if (first == null)
        {
            first = samples;
            if (opts.TryGetValue("hashes", out var hashPath))
            {
                using var hw = new StreamWriter(hashPath) { NewLine = "\n" };
                foreach (var s in samples) hw.WriteLine(string.Create(ci, $"{s.Tick} {s.Hash:X16}"));
            }
            continue;
        }
        int bad = MatchReplay.FirstMismatch(first, samples);
        if (bad >= 0)
        {
            string Show(List<HashSample> l) => bad < l.Count ? string.Create(ci, $"tick {l[bad].Tick} hash {l[bad].Hash:X16}") : "no sample";
            Console.Error.WriteLine($"DESYNC: run {r} differs from run 1 at sample {bad}: run 1 {Show(first)}, run {r} {Show(samples)}");
            return 1;
        }
    }
    if (runs > 0) Console.WriteLine(string.Create(ci,
        $"OK: {runs} runs, {first!.Count} hash samples every {hashEvery} ticks all match. Total {total.Elapsed.TotalSeconds:F1} s"));
    if (aiWinner < 0)
    {
        Console.Error.WriteLine("NO WINNER: the AI match ended without one");
        return 3;
    }
    return 0;
}
catch (Exception e) when (e is ArgumentException or FormatException or IOException or OverflowException)
{
    Console.Error.WriteLine($"Error: {e.Message}");
    return 2;
}
