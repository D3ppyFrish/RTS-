using System;
using System.Collections.Generic;
using System.Diagnostics;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Tools.MatchRunner;

/// <summary>
/// --conquest: a whole conquest (see "Conquest" in docs/rules.md) played headless, a computer player standing in for
/// the conqueror (player 0) in every battle, as the game sets it up (MatchSetup.ForConquest): the region's rivals at
/// their levels with their leaders, its twists, the honour guard and boons. Prints each battle, the reward picked and
/// the guard carried (relics too), and how the run ended; for checking that the difficulty climbs and that what carries over works.
/// </summary>
internal static class ConquestPlay
{
    /// <param name="level">The conqueror's level (a stand-in for the player).</param>
    /// <param name="faction">The conqueror's faction id.</param>
    /// <param name="full">Take every region before the final one (else march on it as soon as it can be attacked).</param>
    public static int Run(ulong seed, string faction, AiLevel level, int size, long maxTicks, bool full, ConquestDifficulty difficulty, bool deal)
    {
        var content = ContentDb.Default;
        if (!content.TryGetFaction(faction, out var f)) { Console.Error.WriteLine($"No faction {faction}"); return 2; }
        var run = ConquestRun.Begin(content, f, seed, difficulty, deal);
        var pick = new DeterministicRandom(seed * 31 + 7);
        var clock = Stopwatch.StartNew();
        while (run.State == ConquestState.Marching)
        {
            if (run.Offer.Count > 0)
            {
                var boon = run.Offer[pick.Range(0, run.Offer.Count)];
                Console.WriteLine($"  offered {string.Join(", ", Names(run.Offer))}: picked {boon.Name}");
                run.Choose(boon);
                continue;
            }
            ConquestRegionDef? target = null;
            foreach (var r in content.Regions)
                if (run.CanAttack(r) && (target == null || (full ? !r.Final && target.Final : r.Final))) target = r;
            if (target == null) { Console.WriteLine("No region can be attacked"); return 1; }
            var battle = run.Battle(target);
            var factions = new List<string?> { f.Id };
            var levels = new List<AiLevel> { level };
            var leaders = new List<string?> { "" };
            foreach (var rival in run.RivalsOf(target))
            {
                factions.Add(rival.Faction.Id);
                levels.Add(rival.Level);
                leaders.Add(rival.Leader?.Id);
            }
            long t0 = clock.ElapsedMilliseconds;
            var result = AiMatch.Play(run.BattleSeed(target), size, Rts.Sim.World.RegionGenerator.DefaultHeight, size, maxTicks, content,
                levels, fog: battle.Fog, dayNight: battle.DayNight, dominion: battle.Dominion, awakening: battle.Awakening,
                factions: factions, players: factions.Count, leaders: leaders, worldEvents: battle.WorldEvents, conquest: battle.Encode(),
                aiSeed: run.BattleSeed(target) + (ulong)run.Fought * 7919);
            var sim = result.Final!;
            bool won = result.Winner == ConquestSystem.Player;
            string when = result.EndTick >= 0 ? Clock(result.EndTick) : "time ran out";
            Console.WriteLine($"battle {run.Fought + 1}: {target.Name} vs {Rivals(run.RivalsOf(target))} [{target.Twist}{(battle.Twist != null ? "; " + battle.Twist.Name : "")}] guard {battle.Guard.Count} boons {battle.Boons.Count}: " +
                $"{(won ? "WON" : "LOST")} at {when} ({(clock.ElapsedMilliseconds - t0) / 1000} s)");
            if (won)
            {
                var guard = ConquestSystem.Survivors(sim, ConquestSystem.Player);
                run.Win(target, guard);
                Console.WriteLine($"  guard carried: {guard.Count} ({string.Join(", ", GuardText(guard))})");
            }
            else
            {
                run.Lose(target);
                Console.WriteLine($"  banners left: {run.Banners}");
            }
        }
        Console.WriteLine($"Conquest {run.State.ToString().ToLowerInvariant()}: seed {seed}, {f.Id} at {level}, {difficulty}{(deal ? "" : " (as made)")}, {run.Fought} battles, {run.TakenRegions.Count} regions, {run.Banners} banners, {clock.ElapsedMilliseconds / 1000} s");
        return 0;
    }

    private static IEnumerable<string> Names(IReadOnlyList<BoonDef> boons)
    {
        foreach (var b in boons) yield return b.Name;
    }

    private static string Rivals(IReadOnlyList<ConquestRivalDef> rivals)
    {
        var l = new List<string>();
        foreach (var r in rivals) l.Add($"{r.Faction.Id}/{r.Level.ToString().ToLowerInvariant()}{(r.Leader != null ? "/" + r.Leader.Id : "")}");
        return string.Join(" + ", l);
    }

    private static IEnumerable<string> GuardText(IReadOnlyList<CarriedUnit> guard)
    {
        foreach (var g in guard) yield return $"{g.Unit} v{g.Valor}{(g.Renown > 0 ? " r" + g.Renown : "")}{(g.Relics.Length > 0 ? " [" + g.Relics + "]" : "")}";
    }

    private static string Clock(long tick) => $"{tick / (60 * Simulation.TicksPerSecond)}:{tick / Simulation.TicksPerSecond % 60:D2}";
}
