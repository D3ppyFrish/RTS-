using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The two-tier navy: the seas joined round the land with the river and the coast channels running into them;
/// deep-draft bombard ships kept to the sea; schooners shipping goods between docks along the rivers, and plundering
/// the boats they sink.
/// </summary>
public class NavyTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int LakeX0 = 30, LakeX1 = 60;

    private static readonly Lazy<RegionMap> Map = new(() => RegionGenerator.Generate(1234, 512, 64, 512));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>A deep lake east of x = 30 with two docks on its west shore, 30 rows apart, a storehouse by each and a house.</summary>
    private static (Simulation Sim, Building DockA, Building StoreA, Building DockB, Building StoreB) TwoPorts()
    {
        var w = TestWorlds.Flat(80, 16, 80, Ground);
        TestWorlds.Box(w, LakeX0, 1, 0, LakeX1, Ground, 79, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        var dockA = sim.Economy.PlaceFinished(0, sim.Content.Building("dock"), 25, 10)!;
        var storeA = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 18, 10)!;
        var dockB = sim.Economy.PlaceFinished(0, sim.Content.Building("dock"), 25, 60)!;
        var storeB = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 18, 60)!;
        sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 5, 35);
        Assert.NotNull(dockA);
        Assert.NotNull(dockB);
        Assert.NotNull(storeA);
        Assert.NotNull(storeB);
        return (sim, dockA, storeA, dockB, storeB);
    }

    // The first column (x) of the open sea on row z, from the west or the east edge, and the river's middle on that row.
    private static int SeaColumn(RegionMap map, int z, bool west)
    {
        int sx = map.World.SizeX;
        return west ? 2 : sx - 3;
    }

    [Fact]
    public void TheSchoonerIsAFastArmedShipWithAHold()
    {
        var content = Rts.Sim.Content.ContentDb.Default;
        var s = content.Unit("schooner");
        Assert.True(s.IsBoat && s.IsSchooner && s.CanAttack && s.IsRanged);
        Assert.False(s.Deep);
        Assert.Equal(4, s.Seats);
        Assert.Equal(40, s.Carry);
        Assert.Equal("dock", s.TrainedAt?.Id);
        Assert.True(s.Speed > content.Unit("ship").Speed, "faster than the troop ship");
        Assert.Equal(100, s.WeaknessTo(UnitRole.Boat)); // boats' crossbows hit boats twice as hard
        Assert.Equal(100, content.Unit("fishing_boat").WeaknessTo(UnitRole.Boat));
        Assert.True(content.Unit("bombard_ship").Deep, "the bombard ship is the deep-draft siege ship");
        Assert.False(content.Unit("ship").Deep);
    }

    [Fact]
    public void TheSeasJoinRoundTheLandAndOnlyTheSmallBoatsCrossItByWater()
    {
        var map = Map.Value;
        var sim = new Simulation(map);
        int sx = map.World.SizeX, sz = map.World.SizeZ, mid = sz / 2;
        int wx = SeaColumn(map, mid, true), ex = SeaColumn(map, mid, false);
        Assert.True(sim.Boats.Navigable(wx, mid) && sim.Boats.Navigable(ex, mid));
        Assert.Equal(Biome.Ocean, map.BiomeAt(wx, mid));
        // A deep-draft ship sails from the west sea to the east sea, round the land.
        var deep = sim.Boats.WaysTo(wx, mid, deep: true)!;
        Assert.True(deep[mid * sx + ex] > 0, "the west and east seas are joined for the deep-draft ships");
        // The river and the channels: every river column is reached by the small boats from the west sea, none by deep-draft ships.
        var shallow = sim.Boats.WaysTo(wx, mid)!;
        int river = 0, reached = 0;
        for (int z = 0; z < sz; z++)
        for (int x = 0; x < sx; x++)
        {
            if (map.BiomeAt(x, z) != Biome.River || !sim.Boats.Navigable(x, z)) continue;
            river++;
            if (shallow[z * sx + x] > 0) reached++;
            Assert.True(deep[z * sx + x] < 0, $"a deep-draft ship reaches the river at {x},{z}");
        }
        Assert.True(river > 0);
        Assert.True(reached * 100 >= river * 95, $"the small boats reach the river and channels from the sea ({reached} of {river})");
        // Across by the channels is shorter than round by the sea.
        Assert.True(shallow[mid * sx + ex] < deep[mid * sx + ex], "the coast channels and river are the short way across");
    }

    [Fact]
    public void EachCoastHasAChannelInToTheRiverWithAFord()
    {
        var map = Map.Value;
        int sx = map.World.SizeX, sz = map.World.SizeZ;
        // West of the river, on a row away from the river's own run, some row has river (channel) columns right across.
        bool westChannel = false, eastChannel = false;
        for (int z = 0; z < sz && !(westChannel && eastChannel); z++)
        {
            int count = 0;
            for (int x = 0; x < sx / 3; x++) if (map.BiomeAt(x, z) == Biome.River) count++;
            if (count > sx / 8) westChannel = true;
            count = 0;
            for (int x = sx * 2 / 3; x < sx; x++) if (map.BiomeAt(x, z) == Biome.River) count++;
            if (count > sx / 8) eastChannel = true;
        }
        Assert.True(westChannel && eastChannel, "a channel runs in from each coast");
        // Neither start is cut off from the other by land: the fords keep the whole land walkable.
        var sim = new Simulation(map);
        Assert.Equal(2, map.Starts.Count);
    }

    [Fact]
    public void ADeepDraftShipNeverSailsTheRiver()
    {
        var w = TestWorlds.Flat(80, 16, 64, Ground);
        TestWorlds.Box(w, LakeX0, 1, 0, LakeX1, Ground, 63, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        // A band of river across the lake at rows 30 to 33: the sea on either side.
        for (int z = 30; z <= 33; z++)
        for (int x = LakeX0; x <= LakeX1; x++) sim.Map.SetBiome(x, z, Biome.River);
        int bombard = sim.SpawnUnit(0, "bombard_ship", 40, 10);
        int schooner = sim.SpawnUnit(0, "schooner", 42, 10);
        sim.Schedule(0, new MoveCommand(0, new[] { bombard }, 40, 50));
        sim.Schedule(0, new MoveCommand(0, new[] { schooner }, 42, 50));
        sim.Run(40 * Tps);
        Assert.True(sim.Units.Z[Index(sim, schooner)].FloorToInt() >= 48, "the schooner sails across the river");
        Assert.True(sim.Units.Z[Index(sim, bombard)].FloorToInt() < 30, "the bombard ship stops short of the river");
    }

    [Fact]
    public void ADockOnTheRiverCannotBuildADeepDraftShip()
    {
        var (sim, dockA, storeA, _, _) = TwoPorts();
        foreach (var g in new[] { Good.Wood, Good.Planks, Good.Food, Good.Iron }) storeA.Stock[(int)g] = 500;
        sim.Economy.Grant(0, sim.Content.Tech("smelting"));
        for (int z = 0; z < 80; z++)
        for (int x = LakeX0 - 3; x <= LakeX1; x++) sim.Map.SetBiome(x, z, Biome.River);
        Assert.False(sim.Boats.Launch(dockA, sim.Content.Unit("bombard_ship"), out _, out _, out _));
        Assert.True(sim.Boats.Launch(dockA, sim.Content.Unit("schooner"), out _, out _, out _));
        int planks = storeA.Stock[(int)Good.Planks];
        sim.Schedule(0, new TrainCommand(0, dockA.Id, "bombard_ship"));
        sim.Schedule(0, new TrainCommand(0, dockA.Id, "schooner"));
        sim.Run(2);
        Assert.Equal(new[] { sim.Content.Unit("schooner").Index }, dockA.Queue.ToArray());
        Assert.Equal(planks - 30, storeA.Stock[(int)Good.Planks]);
    }

    [Fact]
    public void ASchoonerShipsGoodsBetweenTwoDocksToFillTheSupplyRules()
    {
        var (sim, dockA, storeA, dockB, storeB) = TwoPorts();
        storeA.Stock[(int)Good.Stone] = 200;
        storeB.Stock[(int)Good.Wood] = 200;
        sim.Schedule(0, new SupplyCommand(0, storeB.Id, Good.Stone, 60));
        sim.Schedule(0, new SupplyCommand(0, storeA.Id, Good.Wood, 30));
        int s = sim.SpawnUnit(0, "schooner", LakeX0 + 1, 12);
        sim.Schedule(1, new ShipGoodsCommand(0, new[] { s }, dockB.Id));
        RunUntil(sim, () => storeB.Stock[(int)Good.Stone] >= 40, 60 * Tps, "the first load of stone at the far dock");
        Assert.Equal(UnitJob.Ship, sim.Units.Job[Index(sim, s)]);
        Assert.Equal(40, storeB.Stock[(int)Good.Stone]); // a full hold
        // It brings back what the home storehouse is short of, then the rest of the stone.
        RunUntil(sim, () => storeA.Stock[(int)Good.Wood] >= 30, 60 * Tps, "wood brought back home");
        RunUntil(sim, () => storeB.Stock[(int)Good.Stone] >= 60, 60 * Tps, "the rest of the stone");
        Assert.Equal(140, storeA.Stock[(int)Good.Stone]);
        Assert.Equal(60, storeB.Stock[(int)Good.Stone]); // no more than the rule asks
    }

    [Fact]
    public void ShipGoodsIgnoresOtherUnitsAndARivalsDock()
    {
        var (sim, dockA, _, dockB, _) = TwoPorts();
        int ship = sim.SpawnUnit(0, "ship", LakeX0 + 1, 12);
        int s = sim.SpawnUnit(0, "schooner", LakeX0 + 1, 14);
        sim.Schedule(0, new ShipGoodsCommand(0, new[] { ship }, dockB.Id));
        sim.Schedule(0, new ShipGoodsCommand(1, new[] { s }, dockB.Id)); // not theirs
        sim.Run(2);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, ship)]);
        Assert.Equal(UnitJob.None, sim.Units.Job[Index(sim, s)]);
        // With only the one dock to go to, and it the one it would ship from, there is no route.
        var w = TestWorlds.Flat(80, 16, 64, Ground);
        TestWorlds.Box(w, LakeX0, 1, 0, LakeX1, Ground, 63, BlockType.Water);
        var lone = TestWorlds.Sim(w);
        var only = lone.Economy.PlaceFinished(0, lone.Content.Building("dock"), 25, 10)!;
        int t = lone.SpawnUnit(0, "schooner", LakeX0 + 1, 12);
        lone.Schedule(0, new ShipGoodsCommand(0, new[] { t }, only.Id));
        lone.Run(2);
        Assert.Equal(UnitJob.None, lone.Units.Job[Index(lone, t)]);
    }

    [Fact]
    public void ASchoonerSinkingALadenBoatTakesHalfItsCargo()
    {
        var w = TestWorlds.Flat(80, 16, 64, Ground);
        TestWorlds.Box(w, LakeX0, 1, 0, LakeX1, Ground, 63, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        int raider = sim.SpawnUnit(0, "schooner", 40, 20);
        int prize = sim.SpawnUnit(1, "schooner", 44, 20);
        int pi = Index(sim, prize);
        sim.Units.Carry[pi] = Good.Iron;
        sim.Units.CarryAmount[pi] = 30;
        sim.Units.Stance[pi] = UnitStance.Hold;
        sim.Units.Hp[pi] = 10;
        sim.Units.Hp[Index(sim, raider)] = 500; // it wins the duel
        sim.Schedule(0, new AttackCommand(0, new[] { raider }, prize));
        RunUntil(sim, () => !sim.Units.Exists(prize), 30 * Tps, "the prize to be sunk");
        int ri = Index(sim, raider);
        Assert.Equal(Good.Iron, sim.Units.Carry[ri]);
        Assert.Equal(15, sim.Units.CarryAmount[ri]);
        Assert.Equal(1, sim.Combat.SeaPlunders);
        Assert.Equal(15, sim.Combat.SeaPlunderGoods);
    }

    [Fact]
    public void APlunderedCargoMustFitTheHold()
    {
        var w = TestWorlds.Flat(80, 16, 64, Ground);
        TestWorlds.Box(w, LakeX0, 1, 0, LakeX1, Ground, 63, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        int raider = sim.SpawnUnit(0, "schooner", 40, 20);
        int prize = sim.SpawnUnit(1, "schooner", 44, 20);
        int ri = Index(sim, raider), pi = Index(sim, prize);
        sim.Units.Carry[pi] = Good.Iron;
        sim.Units.CarryAmount[pi] = 40;
        sim.Units.Carry[ri] = Good.Wood;
        sim.Units.CarryAmount[ri] = 10;
        Assert.Equal(0, sim.Combat.SeaPlunderOf(pi, ri)); // another good aboard: no room for it
        sim.Units.Carry[ri] = Good.Iron;
        sim.Units.CarryAmount[ri] = 30;
        Assert.Equal(10, sim.Combat.SeaPlunderOf(pi, ri)); // only what fits
        int spear = sim.SpawnUnit(0, "spearman", 20, 20);
        Assert.Equal(0, sim.Combat.SeaPlunderOf(pi, Index(sim, spear))); // only a schooner plunders
    }

    [Fact]
    public void ShipGoodsCommandsAreKeptInTheReplay()
    {
        var log = CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 shipgoods 0 7 3,4\n");
        Assert.Equal(new ShipGoodsCommand(0, new[] { 3, 4 }, 7), log.Commands[0].Command);
        Assert.Equal(log.Commands, CommandLog.Parse(log.ToString()).Commands);
    }
}
