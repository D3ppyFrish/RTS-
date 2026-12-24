using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Town specialities (EconomySystem.Specialities.cs): a town grows good at what it does.</summary>
public class SpecialityTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int P = 0;

    private static Simulation Flat(int size = 64) => TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void Feed(Building smelter, int ingots)
    {
        smelter.Stock[(int)Good.IronOre] += ingots * EconomySystem.OrePerIngot;
        smelter.Stock[(int)Good.Coal] += ingots * EconomySystem.CoalPerIngot;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void EachKindOfWorkCountsTowardItsSpeciality()
    {
        Assert.Equal(Speciality.Forge, EconomySystem.SpecialityOf(BuildingKind.Smelter));
        Assert.Equal(Speciality.Forge, EconomySystem.SpecialityOf(BuildingKind.Workshop));
        Assert.Equal(Speciality.Farm, EconomySystem.SpecialityOf(BuildingKind.Farm));
        Assert.Equal(Speciality.Farm, EconomySystem.SpecialityOf(BuildingKind.Orchard));
        Assert.Equal(Speciality.Trade, EconomySystem.SpecialityOf(BuildingKind.Market));
        Assert.Equal(Speciality.War, EconomySystem.SpecialityOf(BuildingKind.Barracks));
        Assert.Equal(Speciality.Magic, EconomySystem.SpecialityOf(BuildingKind.Shrine));
        Assert.Equal(Speciality.None, EconomySystem.SpecialityOf(BuildingKind.House));
        Assert.False(EconomySystem.Boosted(BuildingKind.Orchard));
        Assert.Equal(0, EconomySystem.RankOf(EconomySystem.RankOneWork - 1));
        Assert.Equal(1, EconomySystem.RankOf(EconomySystem.RankOneWork));
        Assert.Equal(2, EconomySystem.RankOf(EconomySystem.RankTwoWork));
        Assert.Equal(EconomySystem.RankTwoBonus, EconomySystem.BonusOf(2));
    }

    [Fact]
    public void ATownOfSmeltersBecomesAForgeTownAndSmeltsFaster()
    {
        var sim = Flat(128);
        var hall = Place(sim, P, "town_hall", 10, 10);
        var a = Place(sim, P, "smelter", 24, 10);
        var b = Place(sim, P, "smelter", 24, 20);
        var far = Place(sim, P, "smelter", 100, 100); // out of the town: counts for nothing, gets nothing
        foreach (var s in new[] { a, b, far }) Feed(s, 3000);
        Assert.Equal(Speciality.None, hall.Speciality);

        // Two smelters working: the work for rank 1 in half the time, settled at the next look.
        RunUntil(sim, () => hall.Speciality == Speciality.Forge, (EconomySystem.RankOneWork / 2 + 20) * Tps, "a Forge town");
        Assert.Equal(1, hall.SpecialityRank);
        Assert.InRange(EconomySystem.SpecialityWork(hall, Speciality.Forge), EconomySystem.RankOneWork, EconomySystem.RankOneWork + 20);
        Assert.Equal(EconomySystem.RankOneBonus, a.TownBonus);
        Assert.Equal(EconomySystem.RankOneBonus, b.TownBonus);
        Assert.Equal(0, far.TownBonus);
        Assert.Equal(hall, sim.Economy.TownHallOf(a));
        Assert.Null(sim.Economy.TownHallOf(far));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.TownSpeciality && e.Subject == hall.Id
            && e.Def == (int)Speciality.Forge && e.Detail == 1);

        // The town's smelters now smelt a fifth faster than the one out of it.
        int ironA = a.Stock[(int)Good.Iron], ironFar = far.Stock[(int)Good.Iron];
        sim.Run(200 * Tps);
        int townMade = a.Stock[(int)Good.Iron] - ironA, farMade = far.Stock[(int)Good.Iron] - ironFar;
        Assert.Equal(20, farMade);
        Assert.InRange(townMade, 23, 25);
    }

    [Fact]
    public void ATownKeepsItsSpecialityUntilAnotherKindHasHalfAgainAsMuch()
    {
        var sim = Flat(128);
        var hall = Place(sim, P, "town_hall", 10, 10);
        var smelter = Place(sim, P, "smelter", 24, 10);
        Feed(smelter, 3000);
        RunUntil(sim, () => hall.Speciality == Speciality.Forge, (EconomySystem.RankOneWork + 20) * Tps, "a Forge town");
        Feed(smelter, -smelter.Stock[(int)Good.IronOre] / EconomySystem.OrePerIngot); // the smelting stops
        smelter.Stock[(int)Good.Coal] = 0;

        // Barracks training all the time: War catches up, but the town stays a Forge town until War has half again as much.
        var barracks = new[] { Place(sim, P, "barracks", 24, 26), Place(sim, P, "barracks", 36, 26) };
        for (int k = 0; k < 12; k++) Place(sim, P, "house", 50 + (k % 4) * 6, 10 + (k / 4) * 6); // room for all they train
        for (int t = 0; t < (EconomySystem.RankOneWork * EconomySystem.SwitchPercent / 200 + 100) * Tps; t++)
        {
            foreach (var bk in barracks)
                if (bk.Queue.Count == 0) bk.Queue.Add(sim.Content.Unit("spearman").Index); // queued for nothing: it is the work that counts
            sim.Step();
            int forge = EconomySystem.SpecialityWork(hall, Speciality.Forge), war = EconomySystem.SpecialityWork(hall, Speciality.War);
            if (hall.Speciality == Speciality.War) break;
            Assert.True(war * 100 < forge * EconomySystem.SwitchPercent + 100 * 2 * EconomySystem.SpecialityTicks / Tps, "switched only once War had half again as much");
        }
        Assert.Equal(Speciality.War, hall.Speciality);
        Assert.Equal(0, smelter.TownBonus);
        Assert.True(barracks[0].TownBonus > 0);
    }

    [Fact]
    public void ABuildingLostToARaidCostsTheTownItsWork()
    {
        var sim = Flat(128);
        var hall = Place(sim, P, "town_hall", 10, 10);
        var smelter = Place(sim, P, "smelter", 24, 10);
        var store = Place(sim, P, "storehouse", 24, 20);
        Feed(smelter, 3000);
        RunUntil(sim, () => hall.Speciality == Speciality.Forge, (EconomySystem.RankOneWork + 20) * Tps, "a Forge town");
        smelter.Stock[(int)Good.IronOre] = smelter.Stock[(int)Good.Coal] = 0; // the smelting stops
        sim.Run(EconomySystem.SpecialityTicks * 2);
        int before = EconomySystem.SpecialityWork(hall, Speciality.Forge);

        var raiders = new[] { sim.SpawnUnit(1, "spearman", 60, 60), sim.SpawnUnit(1, "rider", 61, 60) };
        sim.Schedule(sim.Tick, new BurnCommand(1, raiders, store.Id));
        RunUntil(sim, () => sim.Buildings.Get(store.Id) == null, 2000, "the storehouse burned");
        int after = EconomySystem.SpecialityWork(hall, Speciality.Forge);
        Assert.InRange(after, before * (100 - EconomySystem.LostPercent) / 100 - 1, before * (100 - EconomySystem.LostPercent) / 100 + 1);
        // Below rank 1 now: the speciality is lost at once, and its owner hears of it.
        Assert.Equal(Speciality.None, hall.Speciality);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.TownSpeciality && e.Subject == hall.Id && e.Detail == 0);
    }

    [Fact]
    public void FarmsInAFarmTownHarvestFaster()
    {
        var sim = Flat();
        var hall = Place(sim, P, "town_hall", 10, 10);
        var farm = Place(sim, P, "farm", 24, 10);
        int w = sim.SpawnUnit(P, "worker", 20, 20);
        sim.Schedule(0, new WorkCommand(P, new[] { w }, farm.Id));
        sim.Run(Tps);
        // One farmer: an eighth of each round counted toward Farm.
        sim.Run(EconomySystem.SpecialityTicks * 6);
        int farm1 = EconomySystem.SpecialityWork(hall, Speciality.Farm);
        Assert.InRange(farm1, 1, EconomySystem.SpecialityTicks * 6 / Tps / EconomySystem.FarmShare + 2);
    }

    [Fact]
    public void AMarketInATradeTownSellsForMore()
    {
        var sim = Flat();
        var hall = Place(sim, P, "town_hall", 10, 10);
        var market = Place(sim, P, "market", 24, 10);
        hall.Stock[(int)Good.Iron] = 100000;
        var m = market.Def.Market!;
        Assert.Equal(sim.Economy.SellPrice(P, m, Good.Iron), sim.Economy.SellPriceAt(market, Good.Iron));
        // Enough lots for a Trade town (each counts ten seconds of work).
        for (int n = 0; n < EconomySystem.RankOneWork / 10 + 1; n++)
        {
            sim.Schedule(sim.Tick, new ExchangeCommand(P, market.Id, Good.Iron, false));
            sim.Step();
        }
        RunUntil(sim, () => hall.Speciality == Speciality.Trade, EconomySystem.SpecialityTicks + 2, "a Trade town");
        Assert.Equal(EconomySystem.RankOneBonus, market.TownBonus);
        int plain = sim.Economy.SellPrice(P, m, Good.Iron), here = sim.Economy.SellPriceAt(market, Good.Iron);
        Assert.True(here > plain, $"{here} for a lot, {plain} elsewhere");
        Assert.True(here <= plain * (100 + EconomySystem.RankOneBonus) / 100);
        // Never as much as buying it back after the sale costs: trading back and forth still loses.
        hall.Stock[(int)Good.Gold] = 100000;
        for (int round = 0; round < 20; round++)
        {
            int gold = sim.Economy.Stock(P, Good.Gold);
            sim.Schedule(sim.Tick, new ExchangeCommand(P, market.Id, Good.Iron, false));
            sim.Step();
            sim.Schedule(sim.Tick, new ExchangeCommand(P, market.Id, Good.Iron, true));
            sim.Step();
            Assert.True(sim.Economy.Stock(P, Good.Gold) < gold, "selling then buying gained gold");
            gold = sim.Economy.Stock(P, Good.Gold);
            sim.Schedule(sim.Tick, new ExchangeCommand(P, market.Id, Good.Iron, true));
            sim.Step();
            sim.Schedule(sim.Tick, new ExchangeCommand(P, market.Id, Good.Iron, false));
            sim.Step();
            Assert.True(sim.Economy.Stock(P, Good.Gold) < gold, "buying then selling gained gold");
        }
    }

    [Fact]
    public void AGovernorPicksItsTownsSpecialityAndGrowsIt()
    {
        var sim = Flat(128);
        var hall = Place(sim, P, "town_hall", 60, 60);
        hall.Stock[(int)Good.Wood] = hall.Stock[(int)Good.Stone] = hall.Stock[(int)Good.Food] = 5000;
        hall.Stock[(int)Good.IronOre] = 100;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;
        Place(sim, P, "storehouse", cx + 20, cz - 2);
        var smelter = Place(sim, P, "smelter", cx - 16, cz - 16);
        Feed(smelter, 3000);
        var ids = new int[AutomationSystem.SpecialityWorkers];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(P, "worker", cx - 10 + k, cz + 12);
        sim.Schedule(0, new StopCommand(P, ids)); // held: they build nothing, so the sites stay as laid
        sim.Schedule(0, new GovernCommand(P, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        sim.Schedule(0, new QueueResearchCommand(P, "smelting")); // a smelter needs it, and the techs before it
        sim.Step();
        // Before it has one, it aims for the work the town does most.
        Assert.Equal(Speciality.Forge, sim.Automation.SpecialityAim(hall));

        int Smelters() => sim.Buildings.All.Count(b => b.Owner == P && b.Def.Kind == BuildingKind.Smelter && !b.Planned);
        Assert.Equal(1, Smelters());
        RunUntil(sim, () => hall.Speciality == Speciality.Forge, (EconomySystem.RankOneWork + 20) * Tps, "a Forge town");
        Assert.Equal(1, Smelters()); // nothing before the speciality is earned
        RunUntil(sim, () => Smelters() == 2, 120 * Tps, "a second smelter for the Forge town");
        sim.Run(60 * Tps);
        Assert.Equal(AutomationSystem.SpecialityMost(Speciality.Forge), Smelters()); // and no more
    }

    [Fact]
    public void AnEmptyGovernedTownAimsByItsFocus()
    {
        var sim = Flat();
        var hall = Place(sim, P, "town_hall", 10, 10);
        sim.Schedule(0, new GovernCommand(P, hall.Id, GovernorFocus.Army, GovernorMode.On));
        sim.Step();
        Assert.Equal(Speciality.War, sim.Automation.SpecialityAim(hall));
        sim.Schedule(sim.Tick, new GovernCommand(P, hall.Id, GovernorFocus.Growth, GovernorMode.On));
        sim.Step();
        Assert.Equal(Speciality.Farm, sim.Automation.SpecialityAim(hall)); // no smelter yet
    }

    [Fact]
    public void ComputerPlayersGoForARivalsValuableTown()
    {
        var sim = Flat(128);
        Place(sim, 0, "town_hall", 10, 10);
        var near = Place(sim, 1, "town_hall", 50, 10);
        var rich = Place(sim, 1, "town_hall", 62, 10);
        var ai = new Rts.Sim.AI.AiPlayer(0, 1);
        Assert.Equal(near.Id, ai.HallToHit(sim, 13, 13)); // nearest first

        // The further town grows into a Forge town: worth going a little further for.
        Feed(Place(sim, 1, "smelter", 64, 22), 3000);
        Feed(Place(sim, 1, "smelter", 70, 22), 3000);
        RunUntil(sim, () => rich.Speciality == Speciality.Forge, (EconomySystem.RankOneWork / 2 + 50) * Tps, "a Forge town");
        Assert.Equal(rich.Id, ai.HallToHit(sim, 13, 13));
        // But not one much further than the nearest: from beside the near town, it is still the near one.
        Assert.Equal(near.Id, ai.HallToHit(sim, 40, 13));
    }

    [Fact]
    public void TestModeMakesATownRenowned()
    {
        var sim = Flat();
        sim.TestMode = true;
        var hall = Place(sim, P, "town_hall", 10, 10);
        var barracks = Place(sim, P, "barracks", 24, 10);
        sim.Schedule(0, new SandboxTechCommand(P, P, "speciality-war"));
        sim.Step();
        Assert.Equal((Speciality.War, 2), (hall.Speciality, hall.SpecialityRank));
        sim.Run(EconomySystem.SpecialityTicks);
        Assert.Equal(EconomySystem.RankTwoBonus, barracks.TownBonus);
    }

    [Fact]
    public void SpecialitiesAreTheSameOnEveryMachine()
    {
        Simulation Run()
        {
            var sim = Flat(128);
            Place(sim, P, "town_hall", 10, 10);
            Feed(Place(sim, P, "smelter", 24, 10), 3000);
            sim.Run(320 * Tps);
            return sim;
        }
        Assert.Equal(Run().StateHash(), Run().StateHash());
    }
}
