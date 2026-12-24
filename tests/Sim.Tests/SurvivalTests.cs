using System;
using System.IO;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Survival: one player holds a town against growing waves of the wild until it falls.</summary>
public class SurvivalTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4

    /// <summary>A flat world with starts for players 0 and 1, player 0 holding out.</summary>
    private static Simulation Flat(int survivor = 0)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, Ground));
        sim.Survival = survivor;
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, 80));
        sim.Map.Starts.Add(new StartArea(1, 110, Ground + 1, 80));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(4);
        return sim;
    }

    private static int[] Wild(Simulation sim) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == Simulation.WildPlayer).ToArray();

    private static void RunTo(Simulation sim, long tick)
    {
        while (sim.Tick < tick) sim.Step();
    }

    /// <summary>Kills every monster of the waves out now.</summary>
    private static void KillWaves(Simulation sim)
    {
        foreach (var w in sim.Waves.Out)
            foreach (int id in w.Monsters.ToArray())
                sim.Units.Remove(id);
    }

    [Fact]
    public void Only_the_survivor_gets_a_town_and_units_and_the_match_goes_on_with_them_alone()
    {
        var sim = Flat();
        Assert.NotNull(sim.Economy.TownHall(0));
        Assert.Null(sim.Economy.TownHall(1));
        Assert.Equal(new[] { 0 }, sim.Match.Players);
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count), i => sim.Units.Owner[i] == 1);
        sim.Run(10 * Tps);
        Assert.False(sim.Match.Over);
        Assert.True(sim.Match.InPlay(0));
    }

    [Fact]
    public void The_player_is_told_of_a_wave_where_it_comes_from_and_then_it_comes_out_of_the_wild_for_the_town_hall()
    {
        var sim = Flat();
        RunTo(sim, SurvivalSystem.FirstWaveTicks - SurvivalSystem.WarnTicks + 1);
        Assert.True(sim.Waves.Warned);
        var told = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.WaveComing);
        Assert.Equal(1, told.Def);
        Assert.InRange(told.Subject, 0, 7);
        Assert.Equal(SurvivalSystem.WarnTicks, told.Detail);
        Assert.Empty(sim.Waves.Out);
        Assert.Equal("5 wolves", sim.Waves.Describe(1));

        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        var wave = Assert.Single(sim.Waves.Out);
        Assert.Equal(1, wave.Number);
        Assert.Equal("wolves", wave.Def.Id);
        Assert.Equal(5, wave.Monsters.Count);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.WaveCame && e.Def == 1 && e.Detail == 5);
        var hall = sim.Economy.TownHall(0)!;
        Assert.Equal(hall.Id, wave.Building);
        foreach (int id in wave.Monsters)
        {
            int i = sim.Units.IndexOf(id);
            Assert.Equal(Simulation.WildPlayer, sim.Units.Owner[i]);
            Assert.Equal("wolf", sim.Content.Units[sim.Units.Def[i]].Id);
            // Out about Reach columns away (a third of this 160-wide map, 53), where the warning said.
            int d = hall.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt());
            Assert.InRange(d, 30, 70);
            Assert.InRange(System.Math.Abs(sim.Units.X[i].FloorToInt() - told.X), 0, 10);
        }
        // They make for the hall.
        sim.Run(20 * Tps);
        int nearer = wave.Monsters.Count(id => sim.Units.IndexOf(id) is var i && i >= 0
            && hall.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) < 30);
        Assert.True(nearer > 0);
    }

    [Fact]
    public void A_beaten_wave_scores_leaves_its_reward_in_the_town_hall_and_the_next_comes_after_the_quiet()
    {
        var sim = Flat();
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        var hall = sim.Economy.TownHall(0)!;
        int food = hall.Stock[(int)Good.Food];
        KillWaves(sim);
        sim.Run(3 * Tps);
        Assert.Empty(sim.Waves.Out);
        Assert.Equal(1, sim.Waves.Beaten);
        Assert.Equal(5, sim.Waves.Slain);
        int wolf = sim.Content.Unit("wolf").MaxHp / 10;
        Assert.Equal(5 * wolf + SurvivalSystem.WaveScore, sim.Waves.Score);
        Assert.Equal(food + 60, hall.Stock[(int)Good.Food]);
        var beaten = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.WaveBeaten);
        Assert.Equal(1, beaten.Def);
        long quietEnds = beaten.Tick + SurvivalSystem.QuietTicks;
        Assert.Equal(quietEnds, sim.Waves.NextAt);

        RunTo(sim, quietEnds + 1);
        Assert.Equal(2, sim.Waves.Came);
        Assert.Equal("boars_and_wolves", Assert.Single(sim.Waves.Out).Def.Id);
        Assert.Equal(7, sim.Waves.MonstersOut);
    }

    [Fact]
    public void A_wave_not_beaten_does_not_hold_back_the_next()
    {
        var sim = Flat();
        // Bedrock round the hall keeps the wolves off it, and nobody fights them.
        var hall = sim.Economy.TownHall(0)!;
        for (int z = hall.Z - 3; z <= hall.MaxZ + 3; z++)
        for (int x = hall.X - 3; x <= hall.MaxX + 3; x++)
            if (x == hall.X - 3 || x == hall.MaxX + 3 || z == hall.Z - 3 || z == hall.MaxZ + 3)
                for (int y = Ground + 1; y < Ground + 8; y++) sim.World.Set(x, y, z, BlockType.Bedrock);
        foreach (int i in Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == 0)) sim.Units.Hp[i] = 0;
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        // Walled in, the hall cannot be walked to from anywhere out in the wild: the wave has nowhere to come from.
        Assert.Empty(sim.Waves.Out);
        Assert.Equal(1, sim.Waves.Came);
        Assert.Equal(SurvivalSystem.FirstWaveTicks + SurvivalSystem.HoldTicks, sim.Waves.NextAt);
    }

    [Fact]
    public void Waves_out_and_not_beaten_let_the_next_come_on_time_anyway()
    {
        var sim = Flat();
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 1);
        Assert.Single(sim.Waves.Out);
        // Not beaten, the next still comes HoldTicks after the first came.
        Assert.Equal(SurvivalSystem.FirstWaveTicks + SurvivalSystem.HoldTicks, sim.Waves.NextAt);
        Assert.False(sim.Waves.Warned);
    }

    [Fact]
    public void After_the_last_wave_the_repeats_come_round_again_twice_as_many_each_round()
    {
        var sim = Flat();
        var waves = sim.Content.Waves;
        var repeats = waves.Where(w => w.Repeat).ToList();
        Assert.NotEmpty(repeats);
        var (first, units) = sim.Waves.WaveOf(waves.Count + 1);
        Assert.Same(repeats[0], first);
        for (int k = 0; k < units.Length; k++)
            Assert.Equal(Math.Min(repeats[0].Units[k].Count * 2, SurvivalSystem.MostOfAKind), units[k].Count);
        var (again, twice) = sim.Waves.WaveOf(waves.Count + 1 + repeats.Count);
        Assert.Same(repeats[0], again);
        for (int k = 0; k < twice.Length; k++)
            Assert.Equal(Math.Min(units[k].Count * 2, SurvivalSystem.MostOfAKind), twice[k].Count);
        var (far, many) = sim.Waves.WaveOf(waves.Count + 50 * repeats.Count);
        Assert.All(many, u => Assert.True(u.Count <= SurvivalSystem.MostOfAKind));
        Assert.Contains(waves, w => w.Boss);
    }

    [Fact]
    public void The_match_ends_won_by_nobody_when_the_survivor_has_no_town_hall_left()
    {
        var sim = Flat();
        sim.Run(10);
        var hall = sim.Economy.TownHall(0)!;
        foreach (var t in hall.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(0, hall.X + t.X, hall.Y + t.Y, hall.Z + t.Z));
        sim.Run(3);
        Assert.True(sim.Match.Over);
        Assert.Equal(-1, sim.Match.Winner);
        Assert.False(sim.Match.InPlay(0));
    }

    [Fact]
    public void A_survivor_who_surrenders_ends_the_match()
    {
        var sim = Flat();
        sim.Schedule(5, new SurrenderCommand(0));
        sim.Run(10);
        Assert.True(sim.Match.Over);
        Assert.Equal(-1, sim.Match.Winner);
    }

    [Fact]
    public void Survival_is_kept_in_the_replay_and_plays_back_the_same()
    {
        var log = CommandLog.UsualStart(3, 256, 64, 256, survival: 1);
        var sim = log.CreateSimulation();
        Assert.Null(sim.Economy.TownHall(0));
        Assert.NotNull(sim.Economy.TownHall(1));
        sim.Recording = log;
        RunTo(sim, SurvivalSystem.FirstWaveTicks + 10 * Tps);
        Assert.Equal(1, sim.Waves.Came);
        Assert.NotEmpty(sim.Waves.Out);
        var w = new StringWriter();
        log.Write(w);
        Assert.Contains("survival 1", w.ToString());
        var again = CommandLog.Parse(w.ToString());
        Assert.Equal(1, again.Survival);
        var replay = again.CreateSimulation();
        RunTo(replay, sim.Tick);
        Assert.Equal(sim.StateHash(), replay.StateHash());
    }

    [Fact]
    public void Survival_is_set_before_the_first_tick_and_off_by_default()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(32, 16, 32, Ground));
        Assert.Equal(-1, sim.Survival);
        sim.Step();
        Assert.Throws<System.InvalidOperationException>(() => sim.Survival = 0);
        sim.Run((int)SurvivalSystem.FirstWaveTicks + Tps);
        Assert.Equal(0, sim.Waves.Came);
    }

    [Fact]
    public void A_wave_names_only_wild_monsters_that_exist()
    {
        var files = ContentTests.Files();
        files["waves.json"] = files["waves.json"].Replace("\"wolf\": 5", "\"spearman\": 5");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("spearman", e.Message);

        files = ContentTests.Files();
        files["waves.json"] = files["waves.json"].Replace("\"wolf\": 5", "\"phoenix\": 5");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("phoenix", e.Message);
    }
}
