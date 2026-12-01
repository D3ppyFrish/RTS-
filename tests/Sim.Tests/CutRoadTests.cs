using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Cut roads (see "Clan Kage" in docs/rules.md, <c>Economy/EconomySystem.CutRoads.cs</c>): a kunoichi or
/// shinobi standing on a road tears it up, and the road round it, into stone rubble that slows whoever walks it.
/// </summary>
public class CutRoadTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "kage");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("kage_cut_roads"));

    /// <summary>Lays road straight along z = <paramref name="z"/> from x0 to x1 (free of stone).</summary>
    private static void Road(Simulation sim, int x0, int x1, int z)
    {
        for (int x = x0; x <= x1; x++) sim.World.Set(x, Ground, z, BlockType.Road);
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.True(done(), $"not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void CutRoadsIsClanKagesTechForTheirKunoichiAndShinobiAfterSaboteurs()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("kage_cut_roads");
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains(content.Tech("kage_saboteurs"), tech.Requires);
        Assert.Equal(new[] { "kunoichi", "shinobi" },
            tech.Effects.Where(e => e.Type == TechEffectType.CutRoads).Select(e => e.Unit!.Id));
        var rules = content.Combat.CutRoads;
        Assert.Equal((5 * Tps, 2, 3, 30 * Tps), (rules.Ticks, rules.Radius, rules.Guard, rules.WaitTicks));

        var sim = Flat(learn: false);
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        int thrower = sim.SpawnUnit(0, "shuriken_thrower", 22, 20, Stand);
        Assert.False(sim.Economy.CanCutRoads(Index(sim, kunoichi))); // not before the tech
        Learn(sim, 0);
        Assert.True(sim.Economy.ReadyToCutRoads(Index(sim, kunoichi)));
        Assert.False(sim.Economy.CanCutRoads(Index(sim, thrower))); // throwers do not
    }

    [Fact]
    public void ACutTearsUpTheRoadRoundTheCutterIntoStoneRubble()
    {
        var sim = Flat();
        Road(sim, 10, 50, 32);
        int shinobi = sim.SpawnUnit(0, "shinobi", 20, 24, Stand);
        sim.Schedule(0, new CutRoadCommand(0, new[] { shinobi }, 30, 33)); // a column off the road: the road beside it
        sim.Step();
        int s = Index(sim, shinobi);
        Assert.Equal(UnitJob.CutRoad, sim.Units.Job[s]);
        Assert.True(sim.Economy.CutOf(s, out int cx, out int cz, out _));
        Assert.Equal((30, 32), (cx, cz));

        RunUntil(sim, () => sim.Economy.RoadCuts > 0, 30 * Tps, "the road cut");
        // The road within 2 columns of the cutter is rubble; further off it is road still.
        for (int x = 26; x <= 34; x++)
            Assert.Equal(Math.Abs(x - 30) <= 2 ? BlockType.StoneRubble : BlockType.Road, sim.World.Get(x, Ground, 32));
        Assert.Equal(5, sim.Economy.RoadsCut);
        Assert.Equal(UnitJob.None, sim.Units.Job[s]);
        Assert.False(sim.Economy.ReadyToCutRoads(s)); // it waits for the next
        Assert.False(sim.Economy.RoadGoesOn(30, 32, out _)); // the rubble must be cleared before a road goes on again

        sim.Run(30 * Tps);
        Assert.True(sim.Economy.ReadyToCutRoads(s));
    }

    [Fact]
    public void ACutRoadSlowsWhoeverWalksIt()
    {
        int Walk(bool cut)
        {
            var sim = Flat();
            Road(sim, 4, 60, 32);
            if (cut)
                for (int x = 20; x <= 40; x++) sim.World.Set(x, Ground, 32, BlockType.StoneRubble);
            int spear = sim.SpawnUnit(1, "spearman", 10, 32, Stand);
            sim.Schedule(0, new MoveCommand(1, new[] { spear }, 50, 32));
            int t = 0;
            while (sim.Units.X[Index(sim, spear)].FloorToInt() < 45 && t++ < 60 * Tps) sim.Step();
            return t;
        }
        int road = Walk(cut: false), rubble = Walk(cut: true);
        Assert.True(rubble > road * 3 / 2, $"over the cut road {rubble} ticks, over the road {road}");
    }

    [Fact]
    public void AnEnemySoldierByTheCutterHoldsTheWorkOffButAWorkerDoesNot()
    {
        var sim = Flat();
        Road(sim, 10, 50, 32);
        int guard = sim.SpawnUnit(1, "spearman", 30, 35, Stand); // out of a spear's reach, holding its ground
        sim.Schedule(0, new StanceCommand(1, new[] { guard }, UnitStance.Hold));
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 30, 32, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { kunoichi }, UnitStance.Hold));
        sim.Schedule(1, new CutRoadCommand(0, new[] { kunoichi }, 30, 32));
        sim.Run(2);
        Assert.True(sim.Economy.CutWatched(Index(sim, kunoichi)));
        sim.Run(10 * Tps);
        Assert.Equal(0, sim.Economy.RoadCuts);

        sim.Units.Remove(guard);
        int worker = sim.SpawnUnit(1, "worker", 30, 34, Stand);
        Assert.False(sim.Economy.CutWatched(Index(sim, kunoichi)));
        RunUntil(sim, () => sim.Economy.RoadCuts > 0, 10 * Tps, "the road cut");
        Assert.True(sim.Units.Exists(worker));
    }

    [Fact]
    public void NoRoadNoCut()
    {
        var sim = Flat();
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        sim.Schedule(0, new CutRoadCommand(0, new[] { kunoichi }, 30, 30));
        sim.Step();
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, kunoichi)]);
    }

    [Fact]
    public void ACutterThatIsHitDropsTheJobAndFights()
    {
        var sim = Flat();
        Road(sim, 10, 50, 32);
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 24, 24, Stand);
        sim.Schedule(0, new CutRoadCommand(0, new[] { kunoichi }, 40, 32));
        sim.Run(2);
        int archer = sim.SpawnUnit(1, "archer", 28, 24, Stand);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { archer }, kunoichi));
        RunUntil(sim, () => sim.Units.Job[Index(sim, kunoichi)] != UnitJob.CutRoad, 10 * Tps, "the job dropped");
        Assert.Equal(0, sim.Economy.RoadCuts);
    }

    [Fact]
    public void CutRoadGoesInTheCommandLog()
    {
        var log = new CommandLog();
        log.Add(12, new CutRoadCommand(0, new[] { 3, 4 }, 7, 9));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new CutRoadCommand(0, new[] { 3, 4 }, 7, 9), back.Commands.Single().Command);
    }

    [Fact]
    public void SameCutSameHash()
    {
        ulong Play()
        {
            var sim = Flat();
            Road(sim, 10, 50, 32);
            int kunoichi = sim.SpawnUnit(0, "kunoichi", 24, 24, Stand);
            sim.Schedule(0, new CutRoadCommand(0, new[] { kunoichi }, 30, 32));
            sim.Run(20 * Tps);
            Assert.Equal(1, sim.Economy.RoadCuts);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    /// <summary>
    /// Player 0, a Clan Kage computer player with the tech and a wave of kunoichi, against player 1, who gives no orders;
    /// a road of player 1's runs from its hall toward the way between the two halls.
    /// </summary>
    [Fact]
    public void AComputerPlayersWaveSendsACutterToARivalRoadItPasses()
    {
        foreach (var level in new[] { AiLevel.Easy, AiLevel.Normal })
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
            sim.SetFaction(0, "kage");
            sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
            sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
            sim.PlaceStartingBuildings();
            Learn(sim, 0);
            for (int k = 0; k < 18; k++) sim.SpawnUnit(0, "kunoichi", 14 + k, 72 + k % 2 * 2);
            var store = sim.Economy.PlaceFinished(1, sim.Content.Building("storehouse"), 60, 50)!;
            Assert.NotNull(store);
            Road(sim, 58, 96, 56);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            bool done = false;
            for (int t = 0; t < AiPlayer.SmartFirstWaveTicks + 5 * 60 * Tps && !done; t++)
            {
                ai.Think(sim, c =>
                {
                    log.Add(c);
                    sim.Schedule(sim.Tick, c);
                });
                sim.Step();
                done = sim.Economy.RoadCuts > 0;
            }
            Assert.True(done, $"{level}: a road cut (sent {ai.CuttersSent}, waves {ai.Waves})");
            var sent = log.OfType<CutRoadCommand>().First();
            Assert.Single(sent.Units);
            Assert.Equal(56, sent.Z);
        }
    }
}
