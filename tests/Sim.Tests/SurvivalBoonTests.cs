using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Survival's boons, the waves' twists and the best runs kept: what makes every run its own.</summary>
public class SurvivalBoonTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;

    /// <summary>A flat world with player 0 holding out, on the game's data, or with only these boons (as JSON objects).</summary>
    private static Simulation Flat(ulong seed = 1, params string[] boons)
    {
        ContentDb? content = null;
        if (boons.Length > 0)
        {
            var files = ContentTests.Files();
            files["survivalboons.json"] = "[" + string.Join(",", boons) + "]";
            content = ContentLoader.Load(files);
        }
        var sim = new Simulation(new RegionMap(seed, TestWorlds.Flat(160, 16, 160, Ground)), content);
        sim.Survival = 0;
        sim.TestMode = true; // to kill monsters off (SandboxUnitsCommand)
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, 80));
        sim.Map.Starts.Add(new StartArea(1, 110, Ground + 1, 80));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(4);
        return sim;
    }

    private static void RunTo(Simulation sim, long tick)
    {
        while (sim.Tick < tick) sim.Step();
    }

    /// <summary>The units with these ids die in a fight next tick (test mode's kill).</summary>
    private static void Kill(Simulation sim, params int[] ids) =>
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, ids, SandboxAction.Kill));

    private static void KillWaves(Simulation sim)
    {
        foreach (var w in sim.Waves.Out)
            foreach (int id in w.Monsters.ToArray())
                sim.Units.Remove(id);
    }

    /// <summary>Wave 1 comes and is beaten; the survivor takes the first boon dealt.</summary>
    private static SurvivalBoonDef BeatFirstAndTake(Simulation sim)
    {
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        KillWaves(sim);
        sim.Run(2 * Tps);
        var boon = sim.Waves.Offer[0];
        sim.Schedule(sim.Tick, new PickBoonCommand(0, boon.Index));
        sim.Run(1);
        return boon;
    }

    private static int[] Owned(Simulation sim, int player, string unit) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == player && sim.Content.Units[sim.Units.Def[i]].Id == unit).ToArray();

    private const string HeadMoney = """{ "id": "head_money", "name": "Head money", "kind": "bounty", "percent": 100, "text": "t" }""";
    private const string Powder = """{ "id": "powder", "name": "Powder", "kind": "burst", "damage": 500, "radius": 3, "text": "t" }""";
    private const string Grave = """{ "id": "grave", "name": "Grave", "kind": "grave", "every": 1, "count": 2, "unit": "skeleton", "text": "t" }""";
    private const string Binder = """{ "id": "binder", "name": "Binder", "kind": "turncoat", "count": 2, "text": "t" }""";
    private const string Muster = """{ "id": "muster", "name": "Muster", "kind": "muster", "count": 3, "unit": "spearman", "text": "t" }""";
    private const string Greed = """{ "id": "greed", "name": "Greed", "kind": "greed", "percent": 100, "reward": 200, "text": "t" }""";
    private const string Horns = """{ "id": "horns", "name": "Horns", "kind": "respite", "percent": 50, "text": "t" }""";
    private const string Hearth = """{ "id": "hearth", "name": "Hearth", "kind": "hearth", "text": "t" }""";
    private const string Storm = """{ "id": "storm", "name": "Storm", "kind": "storm", "every": 5, "damage": 40, "radius": 2, "text": "t" }""";
    private const string Ward = """{ "id": "ward", "name": "Ward", "kind": "bulwark", "percent": 50, "text": "t" }""";

    [Fact]
    public void The_game_has_boons_rare_ones_and_twists_and_new_waves_of_the_newer_monsters()
    {
        var db = ContentDb.Default;
        Assert.True(db.SurvivalBoons.Count(b => !b.Rare) >= 8);
        Assert.True(db.SurvivalBoons.Count(b => b.Rare) >= SurvivalSystem.Dealt);
        Assert.True(db.WaveTwists.Count >= 8);
        Assert.Contains(db.WaveTwists, t => t.Kind == WaveTwistKind.Join && t.Units.Any(u => u.Unit.Id == "harpy"));
        Assert.Contains(db.Waves, w => w.Units.Any(u => u.Unit.Id == "marauder"));
        Assert.Equal("skeleton", db.SurvivalBoon("gravecaller")!.Unit!.Id);
    }

    [Fact]
    public void A_beaten_wave_deals_three_boons_and_the_one_picked_is_held()
    {
        var sim = Flat();
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        Assert.Empty(sim.Waves.Offer);
        KillWaves(sim);
        sim.Run(2 * Tps);
        Assert.Equal(SurvivalSystem.Dealt, sim.Waves.Offer.Count);
        Assert.Equal(SurvivalSystem.Dealt, sim.Waves.Offer.Distinct().Count());
        Assert.All(sim.Waves.Offer, b => Assert.False(b.Rare));
        Assert.Equal(1, sim.Waves.OfferedAfter);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BoonOffered && e.Def == 1 && e.Detail == 3);
        // One not dealt is no pick.
        var other = sim.Content.SurvivalBoons.First(b => !sim.Waves.Offer.Contains(b));
        sim.Schedule(sim.Tick, new PickBoonCommand(0, other.Index));
        sim.Run(1);
        Assert.Empty(sim.Waves.Held);
        var pick = sim.Waves.Offer[1];
        sim.Schedule(sim.Tick, new PickBoonCommand(0, pick.Index));
        sim.Run(1);
        Assert.Equal(new[] { pick }, sim.Waves.Held);
        Assert.Empty(sim.Waves.Offer);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BoonTaken && e.Def == pick.Index);
    }

    [Fact]
    public void The_same_seed_deals_the_same_boons_and_another_seed_other_runs()
    {
        string Deal(ulong seed)
        {
            var sim = Flat(seed);
            RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
            KillWaves(sim);
            sim.Run(2 * Tps);
            return string.Join(",", sim.Waves.Offer.Select(b => b.Id));
        }
        Assert.Equal(Deal(5), Deal(5));
        var deals = Enumerable.Range(1, 6).Select(s => Deal((ulong)s)).Distinct().Count();
        Assert.True(deals > 1);
    }

    [Fact]
    public void Twists_come_from_the_third_wave_never_on_a_boss_wave_never_twice_running_and_two_late_on()
    {
        var sim = Flat(7);
        Assert.Empty(sim.Waves.TwistsOf(1));
        Assert.Empty(sim.Waves.TwistsOf(2));
        for (int n = 3; n <= 40; n++)
        {
            var twists = sim.Waves.TwistsOf(n);
            if (sim.Waves.WaveOf(n).Def.Boss) { Assert.Empty(twists); continue; }
            Assert.Equal(n >= SurvivalSystem.TwoTwistsFrom ? 2 : 1, twists.Count);
            Assert.All(twists, t => Assert.True(t.From <= n));
            Assert.Empty(twists.Intersect(sim.Waves.TwistsOf(n - 1)));
        }
        var again = Flat(7);
        Assert.Equal(sim.Waves.TwistsOf(12).Select(t => t.Id), again.Waves.TwistsOf(12).Select(t => t.Id));
    }

    [Fact]
    public void A_teeming_wave_has_twice_its_smallest_kind_and_a_join_twist_brings_its_monsters()
    {
        var sim = Flat();
        var teeming = Enumerable.Range(3, 40).First(n => sim.Waves.TwistsOf(n).Count == 1 && sim.Waves.TwistsOf(n)[0].Kind == WaveTwistKind.Teeming);
        var (_, plain) = sim.Waves.WaveOf(teeming);
        var small = plain.MinBy(u => u.Unit.MaxHp);
        Assert.Equal(Math.Min(SurvivalSystem.MostOfAKind, small.Count * 2), sim.Waves.UnitsOf(teeming).First(u => u.Unit == small.Unit).Count);

        int join = Enumerable.Range(3, 40).First(n => sim.Waves.TwistsOf(n).Any(t => t.Kind == WaveTwistKind.Join));
        foreach (var (u, n) in sim.Waves.TwistsOf(join).First(t => t.Kind == WaveTwistKind.Join).Units)
            Assert.True(sim.Waves.UnitsOf(join).First(e => e.Unit == u).Count >= n);
    }

    [Fact]
    public void Ironhide_monsters_take_less_and_blood_mad_ones_deal_more()
    {
        var sim = Flat();
        int iron = Enumerable.Range(3, 40).First(n => sim.Waves.TwistsOf(n).Any(t => t.Kind == WaveTwistKind.Ironhide));
        int mad = Enumerable.Range(3, 40).First(n => sim.Waves.TwistsOf(n).Any(t => t.Kind == WaveTwistKind.Frenzied));
        foreach (int n in new[] { iron, mad }.Order())
        {
            while (sim.Waves.Came < n)
            {
                KillWaves(sim);
                sim.Run(Tps);
            }
            var w = sim.Waves.Out.Last();
            Assert.Equal(n, w.Number);
            int m = sim.Units.IndexOf(w.Monsters[0]);
            var md = sim.Content.Units[sim.Units.Def[m]];
            // The same monster out of no wave, beside it.
            int twin = sim.Units.IndexOf(sim.SpawnUnit(Simulation.WildPlayer, md.Id, sim.Units.X[m].FloorToInt(), sim.Units.Z[m].FloorToInt()));
            m = sim.Units.IndexOf(w.Monsters[0]);
            int spear = Enumerable.Range(0, sim.Units.Count).First(i => sim.Units.Owner[i] == 0 && sim.Combat.Soldier(i));
            var sd = sim.Content.Units[sim.Units.Def[spear]];
            if (n == iron)
            {
                Assert.Equal(w.Guard, sim.Waves.GuardOf(w.Monsters[0]));
                Assert.True(sim.Combat.Damage(spear, sd, m) < sim.Combat.Damage(spear, sd, twin));
            }
            if (n == mad)
            {
                Assert.Equal(w.Edge, sim.Waves.EdgeOf(w.Monsters[0]));
                Assert.True(sim.Combat.Damage(m, md, spear) > sim.Combat.Damage(twin, md, spear));
            }
            sim.Units.Remove(sim.Units.Id[twin]);
        }
    }

    [Fact]
    public void A_wave_from_two_sides_comes_from_two_bearings_far_apart()
    {
        var sim = Flat();
        int n = Enumerable.Range(3, 40).First(k => sim.Waves.TwistsOf(k).Any(t => t.Kind == WaveTwistKind.Pincer));
        while (sim.Waves.Came < n - 1)
        {
            KillWaves(sim);
            sim.Run(Tps);
        }
        while (!sim.Waves.Warned) sim.Step();
        Assert.True(sim.Waves.SecondBearing >= 0);
        int gap = Math.Abs(sim.Waves.SecondBearing - sim.Waves.NextBearing);
        Assert.True(Math.Min(gap, 8 - gap) >= 2);
        while (sim.Waves.Came < n) sim.Step();
        var w = sim.Waves.Out.Last();
        int nearFirst = 0, nearSecond = 0;
        foreach (int id in w.Monsters)
        {
            int i = sim.Units.IndexOf(id);
            int x = sim.Units.X[i].FloorToInt(), z = sim.Units.Z[i].FloorToInt();
            if (Math.Abs(x - sim.Waves.NextX) <= 12 && Math.Abs(z - sim.Waves.NextZ) <= 12) nearFirst++;
            if (Math.Abs(x - sim.Waves.SecondX) <= 12 && Math.Abs(z - sim.Waves.SecondZ) <= 12) nearSecond++;
        }
        Assert.True(nearFirst > 0 && nearSecond > 0);
    }

    [Fact]
    public void Head_money_pays_gold_for_every_monster_of_the_waves_killed()
    {
        var sim = Flat(1, HeadMoney);
        BeatFirstAndTake(sim);
        var hall = sim.Economy.TownHall(0)!;
        while (sim.Waves.Out.Count == 0) sim.Step();
        int gold = hall.Stock[(int)Good.Gold];
        var w = sim.Waves.Out[0];
        int id = w.Monsters[0], i = sim.Units.IndexOf(id);
        int worth = Math.Max(1, sim.Content.Units[sim.Units.Def[i]].MaxHp / 10);
        Kill(sim, id);
        sim.Run(3);
        Assert.Equal(gold + worth, hall.Stock[(int)Good.Gold]);
        Assert.Equal(worth, sim.Waves.Bounty);
    }

    [Fact]
    public void Blasting_powder_bursts_the_fallen_on_the_monsters_round_them_in_chains()
    {
        var sim = Flat(1, Powder);
        BeatFirstAndTake(sim);
        while (sim.Waves.Out.Count == 0) sim.Step();
        var w = sim.Waves.Out[0];
        int before = w.Monsters.Count;
        Assert.True(before >= 3);
        // Worn down, so one burst (at most SurvivalSystem.MostBurst) finishes the next.
        foreach (int id in w.Monsters)
            if (sim.Units.IndexOf(id) is int i and >= 0) sim.Units.Hp[i] = Math.Min(sim.Units.Hp[i], 20);
        Kill(sim, w.Monsters[0]);
        sim.Run(10);
        Assert.True(sim.Waves.Burst >= 2); // the first set off the next
        Assert.NotEmpty(sim.Waves.Blasts);
        Assert.True(w.Monsters.Count(id => sim.Units.IndexOf(id) >= 0) < before - 1);
    }

    [Fact]
    public void A_gravecaller_raises_the_fallen_as_the_survivors_skeletons_up_to_its_most()
    {
        var sim = Flat(1, Grave);
        BeatFirstAndTake(sim);
        while (sim.Waves.Out.Count == 0) sim.Step();
        int skeletons = Owned(sim, 0, "skeleton").Length;
        Kill(sim, sim.Waves.Out[0].Monsters.Take(3).ToArray());
        sim.Run(3);
        Assert.Equal(skeletons + 2, Owned(sim, 0, "skeleton").Length);
        Assert.Equal(2, sim.Waves.Raised);
    }

    [Fact]
    public void A_beast_binder_brings_two_of_the_strongest_kind_over_and_call_to_arms_musters_at_the_hall()
    {
        var sim = Flat(1, Binder, Muster);
        var binder = BeatFirstAndTake(sim);
        // Take the other at wave 2.
        while (sim.Waves.Came < 2) sim.Step();
        int boars = Owned(sim, 0, "boar").Length + Owned(sim, 0, "wolf").Length;
        int strongest = binder.Kind == SurvivalBoonKind.Turncoat ? 2 : 0;
        Assert.Equal(strongest, sim.Waves.Turned);
        Assert.Equal(strongest == 2 ? 2 : 0, Owned(sim, 0, "boar").Length);
        KillWaves(sim);
        sim.Run(2 * Tps);
        sim.Schedule(sim.Tick, new PickBoonCommand(0, sim.Waves.Offer[0].Index));
        sim.Run(1);
        Assert.Equal(2, sim.Waves.Held.Count);
        int spears = Owned(sim, 0, "spearman").Length;
        while (sim.Waves.Came < 3) sim.Step();
        Assert.Equal(3, sim.Waves.Mustered);
        Assert.Equal(spears + 3, Owned(sim, 0, "spearman").Length);
        var hall = sim.Economy.TownHall(0)!;
        Assert.All(Owned(sim, 0, "spearman").TakeLast(3), i => Assert.InRange(hall.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()), 0, 9));
        // They go home once the wave is beaten.
        KillWaves(sim);
        sim.Run(2 * Tps);
        Assert.Equal(spears, Owned(sim, 0, "spearman").Length);
        Assert.True(sim.Waves.Turned >= 2 && boars >= 0);
        // And the bound beasts slink back into the wild.
        Assert.Empty(Owned(sim, 0, "boar"));
    }

    [Fact]
    public void The_repeated_rounds_harden_round_by_round()
    {
        var sim = Flat(1);
        var all = sim.Content.Waves;
        int repeats = all.Count(w => w.Repeat);
        Assert.Equal(0, sim.Waves.HardenedOf(all.Count));
        Assert.Equal(1, sim.Waves.HardenedOf(all.Count + 1));
        Assert.Equal(1, sim.Waves.HardenedOf(all.Count + repeats));
        Assert.Equal(2, sim.Waves.HardenedOf(all.Count + repeats + 1));
    }

    [Fact]
    public void Boons_are_dealt_after_every_wave_at_first_and_every_second_wave_later()
    {
        for (int n = 1; n <= SurvivalSystem.EveryWaveTo; n++) Assert.True(SurvivalSystem.DealsAfter(n));
        Assert.False(SurvivalSystem.DealsAfter(SurvivalSystem.EveryWaveTo + 1));
        Assert.True(SurvivalSystem.DealsAfter(SurvivalSystem.EveryWaveTo + 2));
    }

    [Fact]
    public void The_gilded_horde_brings_more_monsters_and_leaves_more_goods_and_score()
    {
        var sim = Flat(1, Greed);
        var plain = sim.Waves.UnitsOf(2);
        BeatFirstAndTake(sim);
        // Twice as many, and 4% more for the boon held: the horde grows with every boon.
        int more = plain.Sum(u => (u.Count * (200 + SurvivalSystem.HordePerBoon) + 99) / 100);
        Assert.Equal(more, sim.Waves.UnitsOf(2).Sum(u => u.Count));
        while (sim.Waves.Came < 2) sim.Step();
        Assert.Equal(more, sim.Waves.MonstersOut);
        var hall = sim.Economy.TownHall(0)!;
        int food = hall.Stock[(int)Good.Food];
        long worth = sim.Waves.Out[0].Monsters.Sum(id => Math.Max(1, sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(id)]].MaxHp / 10));
        long score = sim.Waves.Score;
        KillWaves(sim);
        sim.Run(2 * Tps);
        Assert.Equal(food + 80 * 3, hall.Stock[(int)Good.Food]); // the wave's 80 food, 200% more
        Assert.Equal(score + worth + SurvivalSystem.WaveScore * 2 * 3, sim.Waves.Score);
    }

    [Fact]
    public void Long_horns_warn_twice_as_early_and_lengthen_the_quiet()
    {
        var sim = Flat(1, Horns);
        Assert.Equal(SurvivalSystem.WarnTicks, sim.Waves.WarnFor(2));
        BeatFirstAndTake(sim);
        Assert.Equal(SurvivalSystem.WarnTicks * 2, sim.Waves.WarnFor(2));
        while (sim.Waves.Came < 2) sim.Step();
        KillWaves(sim);
        sim.Run(2 * Tps);
        var beaten = sim.Events.All.Last(e => e.Kind == GameEventKind.WaveBeaten);
        Assert.Equal(beaten.Tick + SurvivalSystem.QuietTicks * 3 / 2, sim.Waves.NextAt);
    }

    [Fact]
    public void Hearth_fires_heal_every_unit_whole_once_a_wave_is_beaten()
    {
        var sim = Flat(1, Hearth);
        BeatFirstAndTake(sim);
        int i = Enumerable.Range(0, sim.Units.Count).First(k => sim.Units.Owner[k] == 0 && sim.Combat.Soldier(k));
        while (sim.Waves.Came < 2) sim.Step();
        sim.Units.Hp[i] = 5;
        KillWaves(sim);
        sim.Run(2 * Tps);
        Assert.Equal(sim.MaxHpOf(i), sim.Units.Hp[i]);
        Assert.True(sim.Waves.Rested >= 1);
    }

    [Fact]
    public void A_storm_caller_strikes_the_biggest_monster_of_the_waves()
    {
        var sim = Flat(1, Storm);
        BeatFirstAndTake(sim);
        while (sim.Waves.Out.Count == 0) sim.Step();
        int struck = sim.Lightning.Struck;
        var hp = sim.Waves.Out[0].Monsters.Sum(id => sim.Units.Hp[sim.Units.IndexOf(id)]);
        sim.Run(2 * Tps);
        Assert.True(sim.Waves.Bolts >= 1);
        Assert.True(sim.Lightning.Struck > struck);
        Assert.True(sim.Waves.Out.Count == 0 || sim.Waves.Out[0].Monsters.Sum(id => Math.Max(0, sim.Units.Hp[sim.Units.IndexOf(id)])) < hp);
    }

    [Fact]
    public void A_stone_ward_softens_what_the_waves_do_to_the_survivors_buildings()
    {
        int Lost(string boon)
        {
            var sim = Flat(1, boon);
            BeatFirstAndTake(sim);
            var hall = sim.Economy.TownHall(0)!;
            foreach (int i in Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == 0).ToArray()) sim.Units.Hp[i] = 0;
            while (sim.Waves.Came < 2) sim.Step();
            var monsters = sim.Waves.Out.SelectMany(w => w.Monsters).ToArray();
            for (int k = 0; k < 120 * Tps && sim.Economy.TownHall(0) != null; k++) sim.Step();
            return hall.MaxHealth - hall.Health;
        }
        Assert.True(Lost(Ward) < Lost(Hearth));
    }

    [Fact]
    public void A_computer_survivor_takes_a_boon_when_dealt()
    {
        var sim = Flat();
        var ai = new Rts.Sim.AI.AiPlayer(0, 1, Rts.Sim.AI.AiLevel.Normal);
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        KillWaves(sim);
        for (int k = 0; k < 3 * Tps; k++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.Single(sim.Waves.Held);
    }

    [Fact]
    public void Boons_picked_are_kept_in_the_replay_and_play_back_the_same()
    {
        var log = CommandLog.UsualStart(3, 256, 64, 256, survival: 0);
        var sim = log.CreateSimulation();
        sim.Recording = log;
        // The starting soldiers beat the wolves of wave 1 by themselves.
        while (sim.Waves.Offer.Count == 0 && sim.Tick < SurvivalSystem.FirstWaveTicks + 120 * Tps) sim.Step();
        Assert.NotEmpty(sim.Waves.Offer);
        sim.Schedule(sim.Tick, new PickBoonCommand(0, sim.Waves.Offer[2].Index));
        sim.Run(30 * Tps);
        Assert.Single(sim.Waves.Held);
        var text = new StringWriter();
        log.Write(text);
        Assert.Contains(" boon 0 ", text.ToString());
        var parsed = CommandLog.Parse(text.ToString());
        Assert.Equal(sim.Tick, parsed.Ticks);
        MatchReplay.Run(parsed, 1000, out var replay);
        Assert.Equal(sim.Waves.Beaten, replay.Waves.Beaten);
        Assert.Equal(sim.Waves.Held.Select(b => b.Id), replay.Waves.Held.Select(b => b.Id));
        Assert.Equal(sim.StateHash(), replay.StateHash());
    }

    [Fact]
    public void A_run_is_kept_as_a_line_and_the_best_ten_are_kept_best_first()
    {
        var r = new SurvivalRecord("orcs", 14, 23456, 2400, new[] { "head_money", "storm_caller" }, 99);
        var back = SurvivalRecord.Parse(r.Encode())!;
        Assert.Equal(r.Faction, back.Faction);
        Assert.Equal(r.Score, back.Score);
        Assert.Equal(r.Boons, back.Boons);
        Assert.Equal(r.Seed, back.Seed);
        Assert.Null(SurvivalRecord.Parse("nonsense"));
        Assert.Null(SurvivalRecord.Parse("orcs|x|1|1||1"));
        Assert.Empty(SurvivalRecord.Parse("orcs|1|1|1||1")!.Boons);

        var best = new List<SurvivalRecord>();
        for (int k = 0; k < 12; k++) SurvivalRecord.Keep(best, r with { Score = 100 * k });
        Assert.Equal(SurvivalRecord.Kept, best.Count);
        Assert.Equal(1100, best[0].Score);
        Assert.Equal(1, SurvivalRecord.Keep(best, r with { Score = 5000 }));
        Assert.Equal(0, SurvivalRecord.Keep(best, r with { Score = 1 }));
        Assert.Equal(5000, best[0].Score);
    }

    [Fact]
    public void A_boon_must_say_what_it_does_with_the_numbers_its_kind_takes()
    {
        var files = ContentTests.Files();
        files["survivalboons.json"] = """[ { "id": "x", "name": "X", "kind": "bounty", "text": "t" } ]""";
        Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        files["survivalboons.json"] = """[ { "id": "x", "name": "X", "kind": "grave", "every": 2, "count": 3, "unit": "nothing", "text": "t" } ]""";
        Assert.Contains("nothing", Assert.Throws<ContentException>(() => ContentLoader.Load(files)).Message);
        files = ContentTests.Files();
        files["wavetwists.json"] = """[ { "id": "x", "name": "X", "kind": "join", "units": { "spearman": 2 }, "text": "t" } ]""";
        Assert.Contains("spearman", Assert.Throws<ContentException>(() => ContentLoader.Load(files)).Message);
    }
}
