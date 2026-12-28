using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Treasure chests and mimics: chests lie out in the wilds, some of them mimics posing as chests. A real chest is pried open
/// for its goods; a mimic springs on whoever comes to open it, its first bite hard and holding, and it guards its spot, then
/// shuts its lid and poses again. Looking a chest over long enough tells a player which it is; a mimic known for one can be
/// struck while it still poses, caught napping. Killing one pays its hoard.
/// </summary>
public class MimicTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3, P0 = 0, P1 = 1;
    private const int ChestX = 48, ChestZ = 48;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 12, 12);
        sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 80, 80);
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z) => sim.SpawnUnit(owner, unit, x, z, Ground + 1);

    private static int Stock(Simulation sim, int player, Good g) => sim.Economy.NearestStorage(player, ChestX, ChestZ)!.Stock[(int)g];

    private static TreasureChest Chest(Simulation sim, bool mimic) => sim.Monsters.PlaceChestForTest(ChestX, ChestZ, mimic)!;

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

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    [Fact]
    public void TheMimicIsAMonsterThatPosesAsTreasure()
    {
        var db = ContentDb.Default;
        var m = db.Unit("mimic");
        Assert.NotNull(m.Mimic);
        Assert.Equal(UnitRole.Monster, m.Role);
        Assert.Contains(m, db.Mimics);
        Assert.NotEmpty(m.Bounty);
        Assert.NotEmpty(m.Mimic!.Chest);
        // Its hoard is worth more than a real chest holds.
        Assert.True(m.Bounty.Sum(g => g.Amount) > m.Mimic.Chest.Sum(g => g.Amount));
        Assert.True(m.Mimic.Bite > 100 && m.Mimic.Unwary > 100);
        Assert.Null(m.Lair);
    }

    [Fact]
    public void AMimicMayNotFly()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"attack\": \"pierce\", \"body\": \"beast\", \"armor\": { \"body\": 2 },\n    \"mimic\"",
            "\"attack\": \"pierce\", \"body\": \"beast\", \"armor\": { \"body\": 2 }, \"flies\": { \"height\": 5 },\n    \"mimic\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, x => x.Contains("a mimic (\"mimic\")"));
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(7UL)]
    public void GeneratedMapsHaveChestsAndSomeAreMimics(ulong seed)
    {
        Simulation Match(bool events = true)
        {
            var m = new Simulation(seed, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
            m.WorldEvents = events;
            m.PlaceStartingBuildings();
            m.SpawnStartingUnits(24);
            m.SpawnLairs();
            m.SpawnCities();
            return m;
        }
        // Chests come with world events, as gargoyles come with day and night: without them the match is as it was.
        Assert.Empty(Match(events: false).Monsters.Chests);
        var sim = Match();
        var chests = sim.Monsters.Chests;
        Assert.NotEmpty(chests);
        int mimics = chests.Count(c => c.IsMimic);
        Assert.InRange(mimics, 1, chests.Count - 1);
        foreach (var c in chests)
        {
            foreach (var s in sim.Map.Starts) Assert.True(IntMath.Distance(c.X, c.Z, s.X, s.Z) >= MonsterSystem.ChestStartGap);
            Assert.False(c.Opened);
            if (!c.IsMimic) continue;
            int i = Index(sim, c.Mimic);
            Assert.True(sim.Monsters.IsPosing(i));
            Assert.Equal(Simulation.WildPlayer, sim.Units.Owner[i]);
        }
        // The same map deals the same chests.
        var again = Match();
        Assert.Equal(chests.Select(c => (c.X, c.Z, c.IsMimic)), again.Monsters.Chests.Select(c => (c.X, c.Z, c.IsMimic)));
    }

    [Fact]
    public void AWorkerPriesARealChestOpenForItsGoods()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: false);
        int gold = Stock(sim, P0, Good.Gold);
        int worker = Spawn(sim, P0, "worker", ChestX - 8, ChestZ);
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { worker }, chest.Index));
        RunUntil(sim, () => chest.Opened, 30 * Tps, "the chest to be opened");
        Assert.Equal(P0, chest.OpenedBy);
        int want = sim.Content.Unit("mimic").Mimic!.Chest.Where(g => g.Good == Good.Gold).Sum(g => g.Amount);
        Assert.Equal(gold + want, Stock(sim, P0, Good.Gold));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ChestOpened && e.Player == P0);
        Assert.Equal(1, sim.Monsters.ChestsOpened);
        // Once open it cannot be opened again.
        Assert.False(sim.Monsters.CanOpen(P0, chest.Index, new[] { Index(sim, worker) }));
    }

    [Fact]
    public void AMimicBitesWhoeverComesToOpenItAndHoldsThemFast()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        var def = sim.Content.Unit("mimic");
        int m = Index(sim, chest.Mimic);
        Assert.True(sim.Monsters.IsPosing(m));
        int spear = Spawn(sim, P0, "spearman", ChestX - 8, ChestZ);
        int hp = sim.Units.Hp[Index(sim, spear)];
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { spear }, chest.Index));
        RunUntil(sim, () => !sim.Monsters.IsPosing(Index(sim, chest.Mimic)), 30 * Tps, "the mimic to spring");
        Assert.True(chest.Knows(P0));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MimicSprung && e.Player == P0 && e.Subject == spear);
        Assert.Equal(spear, sim.Units.Target[Index(sim, chest.Mimic)]);
        RunUntil(sim, () => sim.Monsters.MimicBites > 0, 5 * Tps, "the first bite");
        int s = Index(sim, spear);
        // The first bite is far harder than a plain one, and holds its prey.
        Assert.True(hp - sim.Units.Hp[s] > def.Damage * 2, $"bite took {hp - sim.Units.Hp[s]}");
        Assert.True(sim.Units.Stunned[s] > 0);
        Assert.False(chest.Opened);
    }

    [Fact]
    public void APartySentToAChestOpensItTogether()
    {
        // A rider gets to the chest long before the spearmen sent with it: it waits for them before it reaches for the lid.
        var sim = Flat();
        var chest = Chest(sim, mimic: false);
        int rider = Spawn(sim, P0, "rider", ChestX - 3, ChestZ);
        int a = Spawn(sim, P0, "spearman", ChestX - 30, ChestZ), b = Spawn(sim, P0, "spearman", ChestX - 30, ChestZ + 2);
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { rider, a, b }, chest.Index));
        RunUntil(sim, () => sim.Monsters.AtChest(Index(sim, rider), chest), 10 * Tps, "the rider to reach the chest");
        Run(sim, 2 * Tps);
        Assert.False(chest.Opened); // the spearmen are still on their way
        Assert.True(sim.Monsters.Opening(Index(sim, rider)));
        RunUntil(sim, () => chest.Opened, 40 * Tps, "the chest to be opened");
        // By then the spearmen are there too.
        Assert.True(sim.Monsters.AtChest(Index(sim, a), chest) || sim.Monsters.AtChest(Index(sim, b), chest)
            || Near(sim, a, 3) || Near(sim, b, 3));
    }

    [Fact]
    public void APartyWaitingAtAMimicFindsItOutAndFallsOnIt()
    {
        // The first of a party there looks the chest over while it waits for the rest, sees it breathe, and the party strikes it
        // while it still poses: nobody reaches into its jaws.
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        int rider = Spawn(sim, P0, "rider", ChestX - 3, ChestZ);
        int a = Spawn(sim, P0, "spearman", ChestX - 34, ChestZ), b = Spawn(sim, P0, "spearman", ChestX - 34, ChestZ + 2);
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { rider, a, b }, chest.Index));
        RunUntil(sim, () => chest.Knows(P0), 15 * Tps, "the mimic to be found out");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MimicSpotted && e.Player == P0);
        Assert.Equal(-1, chest.SprungAt); // found out before anyone reached for it
        Run(sim, 2);
        foreach (int id in new[] { rider, a, b })
        {
            Assert.Equal(chest.Mimic, sim.Units.Target[Index(sim, id)]);
            Assert.False(sim.Monsters.Opening(Index(sim, id)));
        }
    }

    [Fact]
    public void APartyWaitsForItsStragglersOnlySoLong()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: false);
        int rider = Spawn(sim, P0, "rider", ChestX - 3, ChestZ);
        int slow = Spawn(sim, P0, "spearman", ChestX - 3, ChestZ - 40);
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { rider, slow }, chest.Index));
        Run(sim, 2);
        // The straggler is held where it is, still on its way: the rider at the chest gives up waiting and opens it.
        int s = Index(sim, slow);
        sim.Units.Stunned[s] = 60 * Tps;
        RunUntil(sim, () => chest.Opened, MonsterSystem.PartyWaitTicks + 10 * Tps, "the chest to be opened");
        Assert.True(sim.Tick >= MonsterSystem.PartyWaitTicks);
    }

    private static bool Near(Simulation sim, int id, int columns)
    {
        int i = Index(sim, id);
        return Math.Abs(sim.Units.X[i].FloorToInt() - ChestX) <= columns && Math.Abs(sim.Units.Z[i].FloorToInt() - ChestZ) <= columns;
    }

    [Fact]
    public void NobodyFightsAPosingMimicUntilTheyKnowWhatItIs()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        int m = Index(sim, chest.Mimic);
        // A soldier standing by it takes it for a chest: it is not seen as a monster, nor struck.
        int archer = Spawn(sim, P0, "archer", ChestX - 12, ChestZ);
        sim.Fog = true;
        Assert.False(sim.Vision.SeesUnit(P0, m));
        sim.Fog = false;
        Assert.False(sim.Vision.SeesUnit(P0, m));
        Run(sim, MonsterSystem.ChestLookTicks);
        Assert.Equal(0, sim.Units.Target[Index(sim, archer)]);
        Assert.True(sim.Monsters.IsPosing(Index(sim, chest.Mimic)));
        // Too far to look it over: the archer is 12 off. Walked up within its spot, it looks it over and the player learns it.
        Assert.False(chest.Knows(P0));
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { archer }, ChestX - 5, ChestZ));
        int took = RunUntil(sim, () => chest.Knows(P0), 30 * Tps, "the archer to see it is a mimic");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MimicSpotted && e.Player == P0);
        Assert.False(chest.Knows(P1));
        // Now its side shoots it where it poses, and it springs on the archer.
        RunUntil(sim, () => !sim.Monsters.IsPosing(Index(sim, chest.Mimic)), 10 * Tps, "the archer to shoot the mimic");
        Assert.Equal(sim.Units.Id[Index(sim, archer)], sim.Units.Target[Index(sim, chest.Mimic)]);
    }

    [Fact]
    public void APosingMimicIsCaughtNappingByTheFirstBlow()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        var def = sim.Content.Unit("mimic");
        int spear = Spawn(sim, P0, "spearman", ChestX - 1, ChestZ);
        int m = Index(sim, chest.Mimic);
        int hp = sim.Units.Hp[m];
        sim.Schedule(sim.Tick, new AttackCommand(P0, new[] { spear }, chest.Mimic));
        RunUntil(sim, () => sim.Units.Hp[Index(sim, chest.Mimic)] < hp, 10 * Tps, "the first blow");
        m = Index(sim, chest.Mimic);
        Assert.False(sim.Monsters.IsPosing(m));
        // The same blow on it awake deals less.
        var plain = Flat();
        int other = Spawn(plain, Simulation.WildPlayer, "mimic", ChestX, ChestZ);
        int spear2 = Spawn(plain, P0, "spearman", ChestX - 1, ChestZ);
        int hp2 = plain.Units.Hp[Index(plain, other)];
        plain.Schedule(plain.Tick, new AttackCommand(P0, new[] { spear2 }, other));
        RunUntil(plain, () => plain.Units.Hp[Index(plain, other)] < hp2, 10 * Tps, "a plain blow");
        Assert.True(hp - sim.Units.Hp[m] > hp2 - plain.Units.Hp[Index(plain, other)],
            $"napping {hp - sim.Units.Hp[m]} vs awake {hp2 - plain.Units.Hp[Index(plain, other)]}");
    }

    [Fact]
    public void KillingAMimicPaysItsHoard()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        var def = sim.Content.Unit("mimic");
        int crystal = Stock(sim, P0, Good.Crystal);
        var band = Enumerable.Range(0, 8).Select(k => Spawn(sim, P0, "spearman", ChestX - 2, ChestZ - 4 + k)).ToArray();
        sim.Schedule(sim.Tick, new AttackCommand(P0, band, chest.Mimic));
        RunUntil(sim, () => chest.Opened, 60 * Tps, "the mimic to die");
        Assert.Equal(P0, chest.OpenedBy);
        int want = def.Bounty.Where(g => g.Good == Good.Crystal).Sum(g => g.Amount);
        Assert.Equal(crystal + want, Stock(sim, P0, Good.Crystal));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MimicSlain && e.Player == P0);
        Assert.Contains(sim.Monsters.ChestMoments, c => c.Kind == ChestMomentKind.Died);
    }

    [Fact]
    public void LeftAloneItGoesHomeAndPosesAgain()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        var def = sim.Content.Unit("mimic").Mimic!;
        int worker = Spawn(sim, P0, "worker", ChestX - 8, ChestZ);
        sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { worker }, chest.Index));
        RunUntil(sim, () => sim.Monsters.MimicBites > 0, 30 * Tps, "the bite");
        // The worker runs off home, past its leash; the mimic gives up, goes home and shuts its lid.
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { worker }, 14, 20));
        RunUntil(sim, () => sim.Monsters.IsPosing(Index(sim, chest.Mimic)), def.SettleTicks + 60 * Tps, "the mimic to pose again");
        int m = Index(sim, chest.Mimic);
        Assert.True(Math.Abs(sim.Units.X[m].FloorToInt() - ChestX) <= 1 && Math.Abs(sim.Units.Z[m].FloorToInt() - ChestZ) <= 1);
        Assert.Contains(sim.Monsters.ChestMoments, c => c.Kind == ChestMomentKind.Shut);
        // The worker's side still knows it.
        Assert.True(chest.Knows(P0));
    }

    [Fact]
    public void ChestsPlayTheSameEveryTime()
    {
        string Play()
        {
            var sim = Flat();
            var real = sim.Monsters.PlaceChestForTest(30, 48, false)!;
            var chest = Chest(sim, mimic: true);
            int a = Spawn(sim, P0, "spearman", 20, 48);
            int b = Spawn(sim, P1, "archer", 60, 48);
            sim.Schedule(sim.Tick, new OpenChestCommand(P0, new[] { a }, real.Index));
            sim.Schedule(sim.Tick + 40, new OpenChestCommand(P1, new[] { b }, chest.Index));
            Run(sim, 60 * Tps);
            return sim.StateHash().ToString();
        }
        Assert.Equal(Play(), Play());
    }

    private static Army ClearingArmy(Simulation sim, int[] men, int x, int z)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(P0, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All.Where(a => a.Owner == P0));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(P0, army.Id, ArmyGoal.ClearLairs, x, z, 0, 0));
        sim.Step();
        return army;
    }

    [Fact]
    public void AnArmyClearingTheLairsLooksAChestOverAndFallsOnTheMimic()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: true);
        var men = Enumerable.Range(0, 6).Select(k => Spawn(sim, P0, "spearman", 26 + k % 3 * 2, 30 + k / 3 * 2)).ToArray();
        foreach (int id in men) sim.Units.Hp[Index(sim, id)] = 100000;
        ClearingArmy(sim, men, 30, 34);
        // Nobody reaches for it unknown: the army halts short of it and looks it over.
        RunUntil(sim, () => chest.Knows(P0), 90 * Tps, "the army to look the chest over");
        Assert.True(sim.Monsters.IsPosing(Index(sim, chest.Mimic)), "the army found it out before it sprang");
        Assert.Equal(0, sim.Monsters.MimicBites);
        // Then it falls on it, catching it napping, and kills it for its hoard.
        RunUntil(sim, () => chest.Opened, 120 * Tps, "the army to kill the mimic");
        Assert.Equal(P0, chest.OpenedBy);
    }

    [Fact]
    public void AnArmyClearingTheLairsOpensARealChestWithOneSoldier()
    {
        var sim = Flat();
        var chest = Chest(sim, mimic: false);
        int gold = Stock(sim, P0, Good.Gold);
        var men = Enumerable.Range(0, 4).Select(k => Spawn(sim, P0, "spearman", 26 + k % 2 * 2, 30 + k / 2 * 2)).ToArray();
        ClearingArmy(sim, men, 30, 34);
        RunUntil(sim, () => chest.Opened, 120 * Tps, "the army to open the chest");
        Assert.Equal(P0, chest.OpenedBy);
        Assert.True(Stock(sim, P0, Good.Gold) > gold);
    }
}
