using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The mercenary companies camped out in the wild, hired for gold (see <see cref="MercenarySystem"/>).</summary>
public class MercenaryTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int CampX = 64, CampZ = 64;

    // Two short-contract companies on the game's own soldiers: one that leaves unpaid and one that raids.
    private const string Companies = """
        [ { "id": "ravens", "name": "the Ravens", "captain": "Orla", "leader": "raven_captain",
            "troops": { "raven_shield": 2, "raven_crossbow": 2 }, "fee": 100, "contract": 20,
            "plan": "hold_the_line", "stance": "hold", "formation": true, "temper": "leave" },
          { "id": "sashes", "name": "the Sashes", "captain": "Brannoc", "leader": "sash_captain",
            "troops": { "sash_blade": 3 }, "fee": 80, "contract": 20, "plan": "aggressive", "formation": false, "temper": "raid" } ]
        """;

    private static Dictionary<string, string> Files()
    {
        var files = new Dictionary<string, string>();
        foreach (var f in ContentLoader.Files) files[f] = ContentLoader.EmbeddedText(f)!;
        files["companies.json"] = Companies;
        return files;
    }

    /// <summary>A flat world with fog of war, one company's camp in the middle, a town hall each far from it, gold, and a scout of each at the camp.</summary>
    private static Simulation WithCompany(int company = 0, bool scouts = true)
    {
        var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(128, 16, 128, Ground)), ContentLoader.Load(Files())) { Fog = true };
        var h0 = sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 6, 6)!;
        var h1 = sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 114, 114)!;
        h0.Stock[(int)Good.Gold] = 1000;
        h1.Stock[(int)Good.Gold] = 1000;
        sim.Mercs.Add(CampX, Ground + 1, CampZ, sim.Content.Companies[company]);
        if (scouts)
        {
            sim.SpawnUnit(P0, "worker", CampX - 6, CampZ, Ground + 1);
            sim.SpawnUnit(P1, "worker", CampX + 6, CampZ, Ground + 1);
        }
        Run(sim, 2 * Tps);
        return sim;
    }

    private static MercCompany Co(Simulation sim) => sim.Mercs.Companies[0];

    private static int Gold(Simulation sim, int p) => sim.Economy.Stockpile(p)[(int)Good.Gold];

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    private static void Hire(Simulation sim, int p)
    {
        sim.Schedule(sim.Tick, new HireCompanyCommand(p, 0));
        Run(sim, 1);
    }

    private static int RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return t;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
        return maxTicks;
    }

    private static List<int> Owned(Simulation sim, MercCompany co, int owner) =>
        co.Out.Where(id => sim.Units.IndexOf(id) is >= 0 and var i && sim.Units.Owner[i] == owner).ToList();

    [Fact]
    public void TheGamesCompaniesLoad()
    {
        var db = ContentDb.Default;
        Assert.True(db.Companies.Count >= 4);
        foreach (var c in db.Companies)
        {
            Assert.True(c.Leader.Hero, $"{c.Id}'s captain should be a hero");
            Assert.True(c.Soldiers >= 4);
            Assert.True(c.Fee > 0 && c.ContractTicks > 0);
        }
        Assert.Contains(db.Companies, c => c.Temper == CompanyTemper.Raid);
    }

    [Fact]
    public void ACompanyThatIsNoFightingUnitIsAnError()
    {
        var files = Files();
        files["companies.json"] = """[ { "id": "x", "name": "x", "captain": "x", "leader": "spearman", "troops": { "worker": 2 }, "fee": 10, "contract": 20 } ]""";
        var e = Assert.ThrowsAny<Exception>(() => ContentLoader.Load(files));
        Assert.Contains("fighting unit", e.Message);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(7UL)]
    public void AUsualMatchPutsCampsFarFromTheStarts(ulong seed)
    {
        var sim = new Simulation(seed, 1024, 64, 1024);
        sim.SetUpUsualStart();
        var camps = sim.Mercs.Companies;
        Assert.InRange(camps.Count, 1, 6);
        Assert.Equal(Math.Min(camps.Count, sim.Content.Companies.Count), camps.Select(c => c.Def.Id).Distinct().Count());
        foreach (var c in camps)
        {
            Assert.All(sim.Map.Starts, s => Assert.True(IntMath.Distance(c.X, c.Z, s.X, s.Z) >= MercenarySystem.StartGap));
            Assert.Equal(c.Y, Walk.GroundLevel(sim.World, c.X, c.Z));
            Assert.Equal(CompanyState.Camped, c.State);
        }
    }

    [Fact]
    public void HiringPaysGoldAndTheCompanyStandsUpAsAnArmyThatNeedsNoHousing()
    {
        var sim = WithCompany();
        var co = Co(sim);
        int pop = sim.Economy.Population(P0);
        Assert.Equal(100, sim.Mercs.PriceFor(P0, co));
        Hire(sim, P0);
        Assert.Equal(CompanyState.Hired, co.State);
        Assert.Equal(P0, co.Holder);
        Assert.Equal(900, Gold(sim, P0));
        Assert.Equal(5, Owned(sim, co, P0).Count); // the captain and four soldiers
        Assert.Equal(sim.Content.Unit("raven_captain").Index, sim.Units.Def[sim.Units.IndexOf(co.Captain)]);
        Assert.Equal(pop, sim.Economy.Population(P0));
        var army = sim.Armies.Get(co.Army)!;
        Assert.Equal(P0, army.Owner);
        Assert.Equal(5, co.Out.Count(id => sim.Armies.Of(id) == army));
        Assert.Equal(BattlePlan.HoldTheLine, army.Plan);
        Assert.Equal(UnitStance.Hold, army.Stance);
        Assert.Equal(ArmyGoal.DefendTowns, army.Goal);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CompanyHired && e.Player == P0);
        // They take orders like any of the player's units.
        int captain = co.Captain;
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { captain }, 30, 30));
        Run(sim, 1);
        Assert.Equal(UnitOrder.Move, sim.Units.Order[sim.Units.IndexOf(captain)]);
    }

    [Fact]
    public void NobodyHiresACampTheyHaveNotSeenOrCannotPayFor()
    {
        var sim = WithCompany(scouts: false);
        var co = Co(sim);
        Assert.Equal(-1, sim.Mercs.PriceFor(P0, co));
        Hire(sim, P0);
        Assert.Equal(CompanyState.Camped, co.State);
        Assert.Equal(1000, Gold(sim, P0));

        var poor = WithCompany();
        poor.Buildings.All.First(b => b.Owner == P0).Stock[(int)Good.Gold] = 50;
        Hire(poor, P0);
        Assert.Equal(CompanyState.Camped, Co(poor).State);
        Assert.Equal(50, Gold(poor, P0));
    }

    [Fact]
    public void ARivalBuysTheCompanyAwayForHalfAgainWhatWasPaid()
    {
        var sim = WithCompany();
        var co = Co(sim);
        Hire(sim, P0);
        int oldArmy = co.Army;
        Assert.Equal(150, sim.Mercs.PriceFor(P1, co));
        Hire(sim, P1);
        Assert.Equal(P1, co.Holder);
        Assert.Equal(850, Gold(sim, P1));
        Assert.Equal(5, Owned(sim, co, P1).Count);
        Assert.Null(sim.Armies.Get(oldArmy));
        Assert.Equal(P1, sim.Armies.Get(co.Army)!.Owner);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CompanyLost && e.Player == P0 && e.Subject == P1);
        // And back again costs half again what P1 paid.
        Assert.Equal(225, sim.Mercs.PriceFor(P0, co));
    }

    [Fact]
    public void TheHolderRunsTheContractOnForTheFee()
    {
        var sim = WithCompany();
        var co = Co(sim);
        Hire(sim, P0);
        long until = co.Until;
        Hire(sim, P0);
        Assert.Equal(until + co.Def.ContractTicks, co.Until);
        Assert.Equal(800, Gold(sim, P0));
        Assert.Equal(-1, sim.Mercs.PriceFor(P0, co)); // two contracts ahead is the most
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CompanyHired && e.Detail == 1);
    }

    [Fact]
    public void UnpaidItWalksHomeTakingNoOrdersAndCanBeHiredAgain()
    {
        var sim = WithCompany();
        var co = Co(sim);
        Hire(sim, P0);
        int captain = co.Captain;
        sim.Schedule(sim.Tick, new MoveCommand(P0, co.Out.ToArray(), 20, 20));
        RunUntil(sim, () => co.State == CompanyState.Leaving, co.Def.ContractTicks + 2 * Tps, "the contract runs out");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ContractEnding && e.Player == P0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CompanyLeft && e.Player == P0);
        Assert.Equal(0, co.Army);
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { captain }, 5, 5));
        Run(sim, 2);
        Assert.NotEqual(5, sim.Units.OrderX[sim.Units.IndexOf(captain)]);
        RunUntil(sim, () => co.State == CompanyState.Camped, MercenarySystem.HomeTicks + 2 * Tps, "home at the camp");
        Assert.Equal(-1, sim.Units.IndexOf(captain));
        Assert.Equal(co.Def.Soldiers, co.AtCamp);
        Hire(sim, P1);
        Assert.Equal(P1, co.Holder);
    }

    [Fact]
    public void ARaidingCompanyTurnsOnTheEmployerWhoStoppedPaying()
    {
        var sim = WithCompany(company: 1);
        var co = Co(sim);
        Hire(sim, P0);
        RunUntil(sim, () => co.State == CompanyState.Raiding, co.Def.ContractTicks + 2 * Tps, "the contract runs out");
        var raid = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.CompanyRaids);
        Assert.Equal(P0, raid.Player);
        Assert.Equal(sim.Buildings.All.First(b => b.Owner == P0).Id, raid.Subject);
        Assert.All(co.Out, id => Assert.Equal(Simulation.WildPlayer, sim.Units.Owner[sim.Units.IndexOf(id)]));
        Assert.All(co.Out, id => Assert.Equal(CombatOrder.AttackMove, sim.Units.Combat[sim.Units.IndexOf(id)]));
        Assert.Equal(-1, sim.Mercs.PriceFor(P1, co));
    }

    [Fact]
    public void ItBreaksWhenItsCaptainFallsAndIsNotForHireForAWhile()
    {
        var sim = WithCompany();
        var co = Co(sim);
        Hire(sim, P0);
        sim.Units.Hp[sim.Units.IndexOf(co.Captain)] = 0;
        RunUntil(sim, () => co.State == CompanyState.Leaving, 3 * Tps, "the company breaks");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.CompanyBroken && e.Player == P0);
        Assert.Equal(-1, sim.Mercs.PriceFor(P1, co));
        RunUntil(sim, () => co.State == CompanyState.Broken, MercenarySystem.HomeTicks + 2 * Tps, "home and mourning");
        Assert.Equal(-1, sim.Mercs.PriceFor(P1, co));
        RunUntil(sim, () => co.State == CompanyState.Camped, MercenarySystem.BrokenTicks + 2 * Tps, "a new captain");
        Assert.Equal(co.Def.Fee, sim.Mercs.PriceFor(P1, co));
    }

    [Fact]
    public void LostSoldiersComeBackOneAtATimeAtTheCamp()
    {
        var sim = WithCompany();
        var co = Co(sim);
        Hire(sim, P0);
        int shield = co.Out.First(id => sim.Units.Def[sim.Units.IndexOf(id)] == sim.Content.Unit("raven_shield").Index);
        sim.Units.Hp[sim.Units.IndexOf(shield)] = 0;
        RunUntil(sim, () => co.State == CompanyState.Camped, co.Def.ContractTicks + MercenarySystem.HomeTicks + 4 * Tps, "back at the camp");
        Assert.Equal(co.Def.Soldiers - 1, co.AtCamp);
        RunUntil(sim, () => co.AtCamp == co.Def.Soldiers, MercenarySystem.RefillTicks + 2 * Tps, "the camp takes one in");
    }

    [Fact]
    public void SameInputsSameHash()
    {
        ulong Play()
        {
            var sim = WithCompany(company: 1);
            Hire(sim, P0);
            Run(sim, 5 * Tps);
            Hire(sim, P1);
            Run(sim, 40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void HiresAreLoggedForReplays()
    {
        var log = Replay.CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 hire-company 1 2\n");
        Assert.Equal(new HireCompanyCommand(1, 2), log.Commands[0].Command);
        Assert.Contains("5 hire-company 1 2", log.ToString());
    }
}
