using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Elves' hero, the Wildwood queen (see "The Elves" in docs/rules.md): one of a kind, trained at the barracks after
/// Wake the wood; the wood answers her (<see cref="UnitDef.Greening"/>, <c>CombatSystem.Greening.cs</c>): while she
/// stands still, trees spring up round her.
/// </summary>
public class WildwoodQueenTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 24, size, Ground));
        sim.SetFaction(0, "elves");
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    /// <summary>Tree squares with a trunk standing within r columns of (x, z).</summary>
    private static int TreesNear(Simulation sim, int x, int z, int r)
    {
        int n = 0;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
            if (dx * dx + dz * dz <= r * r && BlockInfo.IsTrunk(sim.World.Get(x + dx, Stand, z + dz))) n++;
        return n;
    }

    [Fact]
    public void TheWildwoodQueenIsTheElvesHeroAndTheWoodAnswersHer()
    {
        var content = ContentDb.Default;
        var queen = content.Unit("wildwood_queen");
        Assert.Equal("elves", queen.Faction?.Id);
        Assert.True(queen.Hero && queen.IsRanged && queen.Rally > Fix64.Zero && queen.Volley > 0);
        Assert.NotNull(queen.Greening);
        Assert.Equal(4 * Tps, queen.Greening!.EveryTicks);
        Assert.Equal(8, queen.Greening.Radius);
        Assert.Equal(8, queen.Greening.Most);
        Assert.Equal(new[] { "elf_treants" }, queen.Requires.Select(t => t.Id));
        Assert.Equal(6, content.HeroSkills.Count(s => s.Hero == queen));
        Assert.All(content.Units.Where(u => u.Id is not ("wildwood_queen" or "elder_treant")), u => Assert.Null(u.Greening)); // the elder treant, a colossus, too
    }

    [Fact]
    public void TreesSpringUpRoundTheQueenWhileSheStandsStillUpToTheMost()
    {
        var sim = Flat();
        int id = sim.SpawnUnit(0, "wildwood_queen", 32, 32, Stand);
        sim.Run(9 * Tps); // two looks or more: the first only sees where she stands
        int i = sim.Units.IndexOf(id);
        Assert.True(sim.Combat.Greening(i));
        Assert.InRange(sim.Combat.TreesGreened, 1, 2);
        Assert.InRange(TreesNear(sim, 32, 32, 8), 1, 2);
        sim.Run(60 * Tps);
        Assert.Equal(8, sim.Combat.TreesGreened); // until 8 stand round her
        Assert.Equal(8, TreesNear(sim, 32, 32, 8));
        Assert.Equal(0, TreesNear(sim, 32, 32, 2)); // never hemming her in
        Assert.Equal(sim.Units.X[i], Fix64.FromInt(32) + Fix64.Half); // and she was never pushed off it

        // Felled, they grow back while she stands there.
        for (int z = 24; z <= 40; z++)
        for (int x = 24; x <= 40; x++)
        for (int y = Stand; y < 20; y++)
            if (BlockInfo.IsTrunk(sim.World.Get(x, y, z)) || BlockInfo.IsLeaves(sim.World.Get(x, y, z))) sim.World.Set(x, y, z, BlockType.Air);
        sim.Run(10 * Tps);
        Assert.InRange(TreesNear(sim, 32, 32, 8), 1, 3);
    }

    [Fact]
    public void NoTreesSpringUpWhileSheWalksNorForAnyoneElse()
    {
        var sim = Flat();
        int queen = sim.SpawnUnit(0, "wildwood_queen", 10, 32, Stand);
        sim.SpawnUnit(0, "elf_archer", 32, 10, Stand); // another elf standing still grows nothing
        sim.SpawnUnit(0, "druid", 50, 50, Stand);
        sim.Step();
        // Walking up and down the map, she never stands still at a look.
        for (int leg = 0; leg < 6; leg++)
        {
            sim.Schedule(sim.Tick, new MoveCommand(0, new[] { queen }, leg % 2 == 0 ? 54 : 10, 32));
            sim.Run(8 * Tps);
        }
        Assert.Equal(0, sim.Combat.TreesGreened);
    }

    [Fact]
    public void TheQueensTreesKeepOffBuildingsWaterAndUnits()
    {
        var sim = Flat();
        Place(sim, 0, "house", 28, 26);
        for (int z = 34; z <= 40; z++)
        for (int x = 26; x <= 38; x++)
            sim.World.Set(x, Ground, z, BlockType.Water);
        var others = new List<int>();
        for (int k = 0; k < 4; k++) others.Add(sim.SpawnUnit(0, "glade_warden", 36 + k % 2, 30 + k / 2, Stand));
        sim.SpawnUnit(0, "wildwood_queen", 32, 32, Stand);
        sim.Run(40 * Tps);
        Assert.True(sim.Combat.TreesGreened > 0);
        for (int z = 34; z <= 40; z++)
        for (int x = 26; x <= 38; x++)
            Assert.False(BlockInfo.IsTrunk(sim.World.Get(x, Ground + 1, z)), $"a tree in the water at {x},{z}");
        for (int z = 22; z <= 42; z++)
        for (int x = 22; x <= 42; x++)
            if (BlockInfo.IsTrunk(sim.World.Get(x, Stand, z))) Assert.Null(sim.Buildings.AtColumn(x, z));
        foreach (int id in others)
        {
            int i = sim.Units.IndexOf(id);
            Assert.False(BlockInfo.IsTrunk(sim.World.Get(sim.Units.X[i].FloorToInt(), Stand, sim.Units.Z[i].FloorToInt())));
        }
    }

    [Fact]
    public void TheWildwoodQueenIsTrainedAfterWakeTheWoodOneAtATime()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 10, 10);
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone }) hall.Stock[(int)g] = 1000;
        var barracks = Place(sim, 0, "barracks", 24, 10);
        var queen = sim.Content.Unit("wildwood_queen");
        Assert.False(sim.Economy.Unlocked(0, queen));
        sim.Economy.Grant(0, sim.Content.Tech("elf_treants"));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "wildwood_queen"));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "wildwood_queen")); // one of a kind
        sim.Step();
        Assert.Single(barracks.Queue);
        for (int t = 0; t < 40 * Tps && barracks.Queue.Count > 0; t++) sim.Step();
        Assert.True(sim.Evolution.HasHero(0, queen));
        sim.Economy.Grant(1, sim.Content.Tech("elf_treants"));
        Assert.False(sim.Economy.Unlocked(1, queen)); // the Settlers have none
    }

    /// <summary>An Elf computer player with a barracks and Wake the wood trains its queen, once, at every level.</summary>
    [Fact]
    public void AComputerPlayerTrainsItsQueenOnceItCan()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Easy, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
            sim.SetFaction(0, "elves");
            sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
            sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
            sim.PlaceStartingBuildings();
            var hall = sim.Economy.TownHall(0)!;
            foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 2000;
            Place(sim, 0, "barracks", 24, 80);
            var queen = sim.Content.Unit("wildwood_queen");
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            void Think(int ticks)
            {
                for (int t = 0; t < ticks; t++)
                {
                    ai.Think(sim, c =>
                    {
                        log.Add(c);
                        sim.Schedule(sim.Tick, c);
                    });
                    sim.Step();
                }
            }
            sim.Economy.Grant(0, sim.Content.Tech("elf_treants"));
            Think(60 * Tps);
            Assert.True(sim.Evolution.HasHero(0, queen), $"{level}: a queen trained");
            Think(30 * Tps);
            Assert.Single(log, c => c is TrainCommand { Unit: "wildwood_queen" });
        }
    }

    /// <summary>From Normal up, an Elf computer player short of wood has its queen stand by the town for the wood to grow.</summary>
    [Fact]
    public void AComputerPlayerShortOfWoodHasItsQueenGrowTheWoodsBack()
    {
        foreach (var level in new[] { AiLevel.Normal, AiLevel.Hard })
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(128, 24, 128, Ground));
            sim.SetFaction(0, "elves");
            sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 64));
            sim.Map.Starts.Add(new StartArea(1, 104, Ground + 1, 64));
            sim.PlaceStartingBuildings();
            var hall = sim.Economy.TownHall(0)!;
            hall.Stock[(int)Good.Food] = 500;
            int queen = sim.SpawnUnit(0, "wildwood_queen", 30, 64, Stand);
            var ai = new AiPlayer(0, 1, level);
            for (int t = 0; t < 90 * Tps; t++)
            {
                ai.Think(sim, c => sim.Schedule(sim.Tick, c));
                sim.Step();
            }
            Assert.Equal(queen, ai.QueenTending);
            Assert.True(ai.QueenGroves >= 1, $"{level}: sent to grow the woods");
            Assert.True(sim.Combat.TreesGreened >= 5, $"{level}: {sim.Combat.TreesGreened} trees grown");
        }
    }
}
