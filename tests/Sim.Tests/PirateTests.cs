using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Pirates: a cove on the coast round a driftwood lookout, its sloop at the berth. From the twelfth minute, every five
/// minutes after the sloop comes home, a cove more than four strong sends four aboard: the sloop sinks the players' boats in
/// reach and takes half their cargo, then lands the crew by a storage near the water to rob it. Everything comes home to the
/// cove's hoard; knocking the lookout down pays it back and hands over the sloop. A map with no open water has no cove.
/// </summary>
public class PirateTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Ground = 3;
    private const int SeaX = 60;

    /// <summary>Flat ground west of x = 60, the sea east of it (68 by 96 columns).</summary>
    private static Simulation Coast()
    {
        var w = TestWorlds.Flat(128, 16, 96, Ground);
        TestWorlds.Box(w, SeaX, 1, 0, 127, Ground, 95, BlockType.Water);
        return TestWorlds.Sim(w);
    }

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

    private static (Lair Lair, Cove Cove) PlaceCove(Simulation sim, int x = SeaX - 5, int z = 20)
    {
        var pirate = sim.Content.Unit("pirate");
        Assert.True(sim.Monsters.CoveSite(x, z, out int bx, out int bz));
        var lair = sim.Monsters.PlaceCove(pirate, x, z, bx, bz)!;
        return (lair, sim.Monsters.CoveOf(lair)!);
    }

    [Fact]
    public void PiratesKeepACoveAndASloop()
    {
        var db = ContentDb.Default;
        var pirate = db.Unit("pirate");
        Assert.Equal(UnitRole.Monster, pirate.Role);
        var lair = pirate.Lair!;
        Assert.Equal(Biome.Beach, lair.Biome);
        Assert.Same(db.Building("pirate_cove"), lair.Totem);
        Assert.Equal(BuildingKind.Totem, lair.Totem!.Kind);
        Assert.Null(lair.Raid);
        var sea = lair.Sea!;
        Assert.Same(db.Unit("pirate_sloop"), sea.Ship);
        Assert.Equal((720 * Tps, 300 * Tps, 4, 200, 30, 240 * Tps, 240 * Tps),
            (sea.FirstTicks, sea.EveryTicks, sea.Party, sea.Range, sea.Carry, sea.GiveUpTicks, sea.RebuildTicks));
        var sloop = db.Unit("pirate_sloop");
        Assert.True(sloop.IsBoat && sloop.IsSchooner && sloop.CanAttack && sloop.IsRanged);
        Assert.Null(sloop.TrainedAt);
        Assert.True(sloop.Seats >= sea.Party);
        Assert.Contains(pirate, db.WildMonsters);
        Assert.Same(db.Relic("captains_cutlass"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        // No other lair raids by sea.
        Assert.All(db.WildMonsters.Where(u => u != pirate), u => Assert.Null(u.Lair!.Sea));
    }

    [Fact]
    public void ACoveShipNeedsSeatsForTheWholeParty()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"ship\": \"pirate_sloop\"", "\"ship\": \"fishing_boat\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("\"ship\" is \"fishing_boat\", which is not a boat with seats and a hold"));
    }

    [Fact]
    public void ACoveNeedsOpenWaterAndHasItsSloopAtTheBerth()
    {
        var sim = Coast();
        Assert.False(sim.Monsters.CoveSite(20, 20, out _, out _), "inland, far from the sea");
        var (lair, cove) = PlaceCove(sim);
        Assert.InRange(cove.BerthX, SeaX, SeaX + MonsterSystem.CoveShore);
        Assert.True(sim.Boats.Navigable(cove.BerthX, cove.BerthZ));
        int s = Index(sim, cove.Ship);
        Assert.Equal(("pirate_sloop", Simulation.WildPlayer), (sim.Content.Units[sim.Units.Def[s]].Id, sim.Units.Owner[s]));
        Assert.Equal(CoveState.Docked, cove.State);
        Assert.Equal(720 * Tps, cove.NextRaid);
        Assert.Equal(4, lair.Pack.Count);
        Assert.NotNull(sim.Monsters.TotemOf(lair));

        // A pond is no place for pirates.
        var w = TestWorlds.Flat(64, 16, 64, Ground);
        TestWorlds.Box(w, 30, 1, 30, 37, Ground, 37, BlockType.Water);
        var pond = TestWorlds.Sim(w);
        Assert.False(pond.Monsters.CoveSite(26, 33, out _, out _));
    }

    [Fact]
    public void AMapWithNoSeaHasNoCove()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(512, 16, 512, Ground));
        Assert.Empty(sim.Monsters.PlaceCoves());
        Assert.Empty(sim.Monsters.Coves);
    }

    [Fact]
    public void TheGeneratedMapsHavePirateCovesOnTheCoast()
    {
        var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
        var map = sim.Map;
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(24);
        sim.SpawnLairs();
        sim.SpawnCities();
        Assert.NotEmpty(sim.Monsters.Coves);
        // The crews come at the coves' first step, after whatever else is put down while the match is set up.
        int setUp = sim.SpawnUnit(Settlers, "spearman", map.Starts[0].X, map.Starts[0].Z);
        Assert.All(sim.Monsters.Coves, c => Assert.False(c.Manned));
        Assert.All(sim.Monsters.Coves, c => Assert.Equal(0, c.Ship));
        for (int t = 0; t < Simulation.TicksPerSecond; t++) sim.Step();
        foreach (var cove in sim.Monsters.Coves)
        {
            var lair = sim.Monsters.GetLair(cove.Lair)!;
            Assert.Equal("pirate", lair.Monster.Id);
            Assert.True(cove.Manned);
            Assert.True(sim.Boats.Navigable(cove.BerthX, cove.BerthZ));
            Assert.True(Index(sim, cove.Ship) >= 0);
            Assert.True(cove.Ship > setUp);
            Assert.Equal(lair.Monster.Lair!.Pack, lair.Pack.Count);
            Assert.All(lair.Pack, id => Assert.True(id > setUp));
            foreach (var s in map.Starts) Assert.True(IntMath.Distance(lair.X, lair.Z, s.X, s.Z) >= MonsterSystem.WildStartGap);
        }
    }

    /// <summary>
    /// The sloop sails out after a fishing boat in reach, sinks it and takes half its catch; with no more boats in reach, it
    /// comes home and the catch goes on the hoard.
    /// </summary>
    [Fact]
    public void TheSloopSinksABoatAndHoardsItsCargo()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 5, 80);
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", 100, 70);
        int b = Index(sim, boat);
        sim.Units.Carry[b] = Good.Food;
        sim.Units.CarryAmount[b] = 12;
        RunUntil(sim, () => lair.Pack.Count > 4, 80 * Tps, "the cove takes in a fifth pirate");
        sim.Monsters.CallRaid(cove);
        RunUntil(sim, () => cove.State == CoveState.Hunting, 60 * Tps, "the sloop sets out after the boat");
        Assert.Equal(4, lair.Raiders.Count);
        Assert.Equal(boat, cove.TargetBoat);
        Assert.All(lair.Raiders, id => Assert.Equal(cove.Ship, sim.Units.Aboard[Index(sim, id)]));
        RunUntil(sim, () => Index(sim, boat) < 0, 120 * Tps, "the sloop sinks the boat");
        int s = Index(sim, cove.Ship);
        Assert.Equal((Good.Food, 6), (sim.Units.Carry[s], sim.Units.CarryAmount[s]));
        RunUntil(sim, () => cove.State == CoveState.Docked, 120 * Tps, "the sloop comes home");
        Assert.Equal(6, lair.Hoard[(int)Good.Food]);
        Assert.Equal(1, cove.Raids);
        Assert.Empty(lair.Raiders);
        Assert.InRange(cove.NextRaid - sim.Tick, 299 * Tps, 300 * Tps);
        sim.Step();
        sim.Step();
        Assert.All(lair.Pack, id => Assert.Equal(0, sim.Units.Aboard[Index(sim, id)]));
    }

    /// <summary>
    /// A boat with a deck that the raiders outfight is boarded, not shot: the sloop grapples it, the pirates cross and cut
    /// down its crew, then strip it of its cargo, come back aboard and scuttle it.
    /// </summary>
    [Fact]
    public void TheSloopBoardsAWeaklyCrewedSchoonerStripsItAndScuttlesIt()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 5, 80);
        int boat = sim.SpawnUnit(Settlers, "schooner", 100, 70);
        int b = Index(sim, boat);
        sim.Units.Carry[b] = Good.Wood;
        sim.Units.CarryAmount[b] = 20;
        int sailor = sim.SpawnUnit(Settlers, "spearman", 10, 70);
        sim.Units.Aboard[Index(sim, sailor)] = boat;
        RunUntil(sim, () => lair.Pack.Count > 4, 80 * Tps, "the cove takes in a fifth pirate");
        sim.Monsters.CallRaid(cove);
        RunUntil(sim, () => cove.State == CoveState.Hunting, 60 * Tps, "the sloop sets out after the schooner");
        Assert.Equal(boat, cove.TargetBoat);
        Assert.Equal(boat, cove.Prize);
        sim.Step();
        int s = Index(sim, cove.Ship);
        Assert.Equal(UnitJob.Grapple, sim.Units.Job[s]);
        Assert.Equal(boat, sim.Units.JobTarget[s]);

        RunUntil(sim, () => Index(sim, boat) < 0, 120 * Tps, "the pirates take the schooner and scuttle it");
        Assert.False(sim.Units.Exists(sailor), "its crew fell on its deck");
        Assert.Equal(1, cove.PrizesTaken);
        Assert.Equal(1, sim.Monsters.PrizesTaken);
        Assert.True(sim.Boats.BoardersCrossed > 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BoatLost && e.Player == Settlers);
        s = Index(sim, cove.Ship);
        Assert.Equal((Good.Wood, 20), (sim.Units.Carry[s], sim.Units.CarryAmount[s]));
        // The raiders still standing came back aboard the sloop before the prize went down.
        Assert.NotEmpty(lair.Raiders);
        Assert.All(lair.Raiders, id => Assert.Equal(cove.Ship, sim.Units.Aboard[Index(sim, id)]));
    }

    /// <summary>A deck too well manned to take is shot at instead.</summary>
    [Fact]
    public void TheSloopGunsASchoonerTooStronglyCrewedToBoard()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("house"), 5, 80);
        int boat = sim.SpawnUnit(Settlers, "schooner", 100, 70);
        for (int k = 0; k < 4; k++)
        {
            int guard = sim.SpawnUnit(Settlers, "spearman", 10, 70 + k);
            sim.Units.Aboard[Index(sim, guard)] = boat;
        }
        RunUntil(sim, () => lair.Pack.Count > 4, 80 * Tps, "the cove takes in a fifth pirate");
        sim.Monsters.CallRaid(cove);
        RunUntil(sim, () => cove.State == CoveState.Hunting, 60 * Tps, "the sloop sets out after the schooner");
        Assert.Equal(0, cove.Prize);
        sim.Step();
        int s = Index(sim, cove.Ship);
        Assert.NotEqual(UnitJob.Grapple, sim.Units.Job[s]);
        Assert.Equal(boat, sim.Units.Target[s]);
    }

    /// <summary>
    /// With no boat in reach the sloop lands the crew by a storehouse near the water: each carries off 30 of what it holds
    /// most of, walks back aboard and the sloop brings it home to the hoard.
    /// </summary>
    [Fact]
    public void TheCrewLandsByAHarbourStoreAndRobsIt()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        var def = sim.Content.Building("storehouse");
        var store = sim.Economy.PlaceFinished(Settlers, def, SeaX - def.SizeX - 1, 75)!;
        Assert.NotNull(store);
        Array.Clear(store.Stock);
        store.Stock[(int)Good.Wood] = 300;
        store.Stock[(int)Good.Food] = 100;
        RunUntil(sim, () => lair.Pack.Count > 4, 80 * Tps, "the cove takes in a fifth pirate");
        sim.Monsters.CallRaid(cove);
        RunUntil(sim, () => cove.State == CoveState.Landing, 60 * Tps, "the sloop sails for the storehouse");
        Assert.Equal(store.Id, cove.TargetStore);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.LairRaid && ev.Player == Settlers && ev.Subject == lair.Id);
        RunUntil(sim, () => lair.Loads.Count == 4, 120 * Tps, "each pirate grabs a load");
        Assert.All(lair.Loads, l => Assert.Equal((Good.Wood, 30), (l.Good, l.Amount)));
        Assert.Equal(180, store.Stock[(int)Good.Wood]);
        RunUntil(sim, () => cove.State == CoveState.Returning, 120 * Tps, "the crew walks back aboard");
        RunUntil(sim, () => cove.State == CoveState.Docked, 120 * Tps, "the sloop comes home");
        Assert.Equal(120, lair.Hoard[(int)Good.Wood]);
        Assert.Empty(lair.Loads);
    }

    /// <summary>A sunk sloop drowns its crew and the cove builds another in time; knocking the lookout down hands the sloop over with the hoard.</summary>
    [Fact]
    public void SinkingTheSloopAndTakingTheCove()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        sim.Units.Remove(cove.Ship);
        RunUntil(sim, () => cove.Ship == 0, 2 * Tps, "the cove knows its sloop is lost");
        Assert.InRange(cove.NextShip - sim.Tick, 238 * Tps, 240 * Tps);
        RunUntil(sim, () => cove.Ship != 0, 242 * Tps, "a new sloop at the berth");

        lair.Hoard[(int)Good.Gold] = 50;
        var lookout = sim.Monsters.TotemOf(lair)!;
        Assert.Equal((Simulation.WildPlayer, "pirate_cove"), (lookout.Owner, lookout.Def.Id));
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("storehouse"), 10, 10);
        var ids = new List<int>();
        for (int k = 0; k < 16; k++) ids.Add(sim.SpawnUnit(Settlers, "knight", lair.X - 5 - k / 8, lair.Z - 4 + k % 8));
        sim.Schedule(sim.Tick, new AttackBuildingCommand(Settlers, ids.ToArray(), lookout.Id));
        RunUntil(sim, () => lair.Cleared, 300 * Tps, "the lookout comes down");
        Assert.Equal(Settlers, lair.ClearedBy);
        Assert.Contains(lair.Spoils, g => g.Good == Good.Gold && g.Amount == 170);
        int ship = cove.Ship;
        RunUntil(sim, () => cove.Done, 3 * Tps, "the sloop strikes its colours");
        Assert.Equal(Settlers, sim.Units.Owner[Index(sim, ship)]);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.BoatTaken && ev.Player == Settlers && ev.Subject == ship);
    }

    [Fact]
    public void ACoveWithNothingInReachWaits()
    {
        var sim = Coast();
        var (lair, cove) = PlaceCove(sim);
        RunUntil(sim, () => lair.Pack.Count > 4, 80 * Tps, "the cove takes in a fifth pirate");
        sim.Monsters.CallRaid(cove);
        for (int t = 0; t < 5 * Tps; t++) sim.Step();
        Assert.Equal(CoveState.Docked, cove.State);
        Assert.Empty(lair.Raiders);
        Assert.InRange(cove.NextRaid - sim.Tick, 25 * Tps, 30 * Tps);
    }

    [Fact]
    public void TestModePutsACoveOnlyByTheSea()
    {
        var sim = Coast();
        sim.TestMode = true;
        sim.Schedule(sim.Tick, new SandboxLairCommand(Settlers, "pirate", 20, 20));
        sim.Schedule(sim.Tick, new SandboxLairCommand(Settlers, "pirate", SeaX - 5, 60));
        sim.Step();
        var cove = Assert.Single(sim.Monsters.Coves);
        Assert.Equal(60, sim.Monsters.GetLair(cove.Lair)!.Z);
        Assert.Equal(sim.Tick - 1 + MonsterSystem.CallSeconds * Tps, cove.NextRaid);
    }
}
