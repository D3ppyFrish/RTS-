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
/// Bandits: hideouts hidden under the trees of the forest, whose parties lie in wait by the roads the players' caravans and
/// carts travel, hidden until a unit comes close, fall on the first that passes without a strong escort and carry its load
/// home to the hideout's hoard. Knocking the hideout down ends the ambushes and pays the hoard back.
/// </summary>
public class BanditTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(200, 16, 120, 3));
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

    [Fact]
    public void BanditsKeepHideoutsInTheForest()
    {
        var db = ContentDb.Default;
        var bandit = db.Unit("bandit");
        Assert.Equal(UnitRole.Monster, bandit.Role);
        var lair = bandit.Lair!;
        Assert.Equal(Biome.Forest, lair.Biome);
        Assert.Same(db.Building("bandit_hideout"), lair.Totem);
        Assert.Equal(BuildingKind.Totem, lair.Totem!.Kind);
        Assert.Equal((4, 60 * Tps, 7), (lair.Pack, lair.GrowTicks, lair.GrowTo));
        var w = lair.Waylay!;
        Assert.Equal((600 * Tps, 180 * Tps, 4, 160, 150 * Tps), (w.FirstTicks, w.EveryTicks, w.Party, w.Range, w.WaitTicks));
        Assert.Equal((10, 8, 40, 50), (w.Spring, w.Escort, w.Carry, w.Strike));
        Assert.Null(lair.Raid);
        Assert.Contains(bandit, db.WildMonsters);
        var hood = db.Relic("bandit_hood");
        Assert.Equal((20, 4), (hood.Hp, hood.Damage));
        Assert.Same(hood, lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Same(hood, lair.PrizeFor(db.Faction("orcs"))!.Relic);
        // No other lair waylays.
        Assert.All(db.WildMonsters.Where(u => u != bandit), u => Assert.Null(u.Lair!.Waylay));
    }

    [Fact]
    public void AnAmbushNeedsAPartyAndSomeoneLeftAtHome()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"party\": 4, \"range\": 160, \"wait\"", "\"party\": 7, \"range\": 160, \"wait\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("units.json: unit 'bandit', lair: a waylaying \"party\" is 7"));
    }

    /// <summary>The way nearest a spot is worked out in whole columns, clamped to the way's ends.</summary>
    [Fact]
    public void TheAmbushGoesWhereTheRoadPassesNearestTheCamp()
    {
        Assert.Equal((100, 20), MonsterSystem.NearestOnWay(20, 20, 180, 20, 100, 80));
        Assert.Equal((20, 20), MonsterSystem.NearestOnWay(20, 20, 180, 20, 0, 80));
        Assert.Equal((180, 20), MonsterSystem.NearestOnWay(20, 20, 180, 20, 199, 0));
        Assert.Equal((5, 5), MonsterSystem.NearestOnWay(0, 0, 10, 10, 10, 0));
        Assert.Equal((7, 7), MonsterSystem.NearestOnWay(7, 7, 7, 7, 50, 50));
    }

    /// <summary>The hideout stands under the trees: unlike the hornets' hive, no glade is cleared round it.</summary>
    [Fact]
    public void TheHideoutIsHiddenUnderTheTrees()
    {
        var sim = Flat();
        TestWorlds.Tree(sim.World, 104, 80, 5);
        TestWorlds.Tree(sim.World, 96, 84, 5);
        var lair = sim.Monsters.Place(sim.Content.Unit("bandit"), 100, 80)!;
        Assert.NotNull(sim.Monsters.TotemOf(lair));
        Assert.True(BlockInfo.IsTrunk(sim.World.Get(104, 4, 80)));
        Assert.True(BlockInfo.IsTrunk(sim.World.Get(96, 4, 84)));
    }

    // A camp at (100, 80) strong enough to send a party (five bandits), and a caravan of the player's carrying 60 food on
    // its way from (20, 20) to (180, 20): the road passes nearest the camp at (100, 20).
    private static (Simulation Sim, Lair Lair, int Caravan) Road(bool send = true, bool fog = false)
    {
        var sim = Flat();
        sim.Fog = fog;
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 100);
        var lair = sim.Monsters.Place(sim.Content.Unit("bandit"), 100, 80)!;
        Assert.Equal(600 * Tps, lair.NextRaid);
        sim.Run(61 * Tps);
        Assert.Equal(5, lair.Pack.Count);
        int caravan = sim.SpawnUnit(Settlers, "caravan", 20, 20);
        int c = Index(sim, caravan);
        sim.Units.Carry[c] = Good.Food;
        sim.Units.CarryAmount[c] = 60;
        if (send) sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { caravan }, 180, 20));
        sim.Step();
        return (sim, lair, caravan);
    }

    /// <summary>
    /// Nothing happens before the tenth minute. Then four bandits go to the road where it passes nearest the camp and lie
    /// in wait there, hidden and going for nobody; they fall on the caravan as it comes by, rob it of its 60 food (40 and
    /// 20) and carry it home to the hoard.
    /// </summary>
    [Fact]
    public void BanditsLieInWaitByTheRoadAndRobACaravan()
    {
        var (sim, lair, caravan) = Road();
        Assert.Equal(WaylayState.Home, lair.Waylay);
        Assert.Empty(lair.Raiders);
        sim.Monsters.CallAmbush(lair);
        RunUntil(sim, () => lair.Raiders.Count > 0, 2 * Tps, "the hideout sends a party");
        Assert.Equal(4, lair.Raiders.Count);
        Assert.Equal(WaylayState.Going, lair.Waylay);
        Assert.Equal((100, 20), (lair.WaylayX, lair.WaylayZ));
        Assert.Equal(-1, lair.RaidPlayer); // nobody knows of it yet

        RunUntil(sim, () => lair.Waylay == WaylayState.Waiting, 30 * Tps, "the party lies in wait");
        Assert.All(lair.Raiders, id => Assert.True(sim.Monsters.LyingInWait(Index(sim, id))));
        Assert.All(lair.Raiders, id => Assert.True(sim.Monsters.Hidden(Index(sim, id))));
        Assert.True(sim.Units.X[Index(sim, caravan)] < Fix64.FromInt(85)); // they got there first

        RunUntil(sim, () => lair.Waylay == WaylayState.Robbing, 40 * Tps, "the bandits fall on the caravan");
        Assert.Equal(1, lair.Ambushes);
        Assert.Equal(Settlers, lair.RaidPlayer);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.Ambushed && ev.Player == Settlers && ev.Subject == lair.Id
            && ev.Detail == sim.Content.Unit("caravan").Index);
        Assert.All(lair.Raiders, id => Assert.False(sim.Monsters.LyingInWait(Index(sim, id))));

        RunUntil(sim, () => lair.Loads.Sum(l => l.Amount) == 60, 30 * Tps, "the bandits rob the caravan bare");
        Assert.Equal(new[] { 20, 40 }, lair.Loads.Select(l => l.Amount).OrderBy(n => n));
        Assert.All(lair.Loads, l => Assert.Equal(Good.Food, l.Good));
        if (Index(sim, caravan) is var ci and >= 0) Assert.Equal(0, sim.Units.CarryAmount[ci]);
        Assert.Equal(60, lair.Robbed);

        RunUntil(sim, () => lair.Raiders.Count == 0, 90 * Tps, "the party gets home");
        Assert.Equal(WaylayState.Home, lair.Waylay);
        Assert.Equal(60, lair.Hoard[(int)Good.Food]);
        Assert.InRange(lair.NextRaid - sim.Tick, 170 * Tps, 180 * Tps);
    }

    /// <summary>
    /// A caravan with four spearmen beside it is let pass: the bandits stay hidden and the spearmen do not see them from
    /// six columns off. Once the escort walks away, the bandits fall on it.
    /// </summary>
    [Fact]
    public void AnEscortedCaravanIsLetPass()
    {
        var (sim, lair, caravan) = Road();
        sim.Monsters.CallAmbush(lair);
        RunUntil(sim, () => lair.Waylay == WaylayState.Waiting, 30 * Tps, "the party lies in wait");
        // A second caravan, guarded, stands six columns from the ambush; the first is stopped far off.
        sim.Schedule(sim.Tick, new StopCommand(Settlers, new[] { caravan }));
        int guarded = sim.SpawnUnit(Settlers, "caravan", 100, 26);
        var guards = new List<int>();
        for (int k = 0; k < 4; k++) guards.Add(sim.SpawnUnit(Settlers, "spearman", 98 + k, 28));
        sim.Run(10 * Tps);
        Assert.Equal(WaylayState.Waiting, lair.Waylay);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.Ambushed);
        Assert.All(guards, g => Assert.Equal(0, sim.Units.Target[Index(sim, g)]));
        Assert.All(lair.Raiders, id => Assert.Equal(0, sim.Units.Target[Index(sim, id)]));

        // The escort leaves.
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, guards.ToArray(), 100, 70));
        RunUntil(sim, () => lair.Waylay == WaylayState.Robbing, 30 * Tps, "the bandits fall on the caravan left alone");
        Assert.Equal(guarded, lair.WaylayPrey);
    }

    /// <summary>A party that waits two and a half minutes with nothing passing goes home empty-handed.</summary>
    [Fact]
    public void APartyWithNothingPassingGoesHome()
    {
        var (sim, lair, caravan) = Road();
        sim.Monsters.CallAmbush(lair);
        RunUntil(sim, () => lair.Waylay == WaylayState.Waiting, 30 * Tps, "the party lies in wait");
        sim.Schedule(sim.Tick, new StopCommand(Settlers, new[] { caravan }));
        long waited = sim.Tick;
        RunUntil(sim, () => lair.Waylay is WaylayState.Returning or WaylayState.Home, 160 * Tps, "the party gives up");
        Assert.InRange(sim.Tick - waited, 148 * Tps, 152 * Tps);
        RunUntil(sim, () => lair.Raiders.Count == 0, 60 * Tps, "the party gets home");
        Assert.Equal(0, lair.Ambushes);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.Ambushed);
    }

    /// <summary>With no caravan or cart on the move in reach, no party goes out.</summary>
    [Fact]
    public void NoTrafficNoAmbush()
    {
        var (sim, lair, _) = Road(send: false);
        sim.Monsters.CallAmbush(lair);
        sim.Run(20 * Tps);
        Assert.Empty(lair.Raiders);
        Assert.Equal(WaylayState.Home, lair.Waylay);
    }

    /// <summary>A player whose unit comes close enough to see a party lying in wait is warned, once, with fog of war on.</summary>
    [Fact]
    public void ScoutsSpotTheAmbush()
    {
        var (sim, lair, caravan) = Road(fog: true);
        sim.Monsters.CallAmbush(lair);
        RunUntil(sim, () => lair.Waylay == WaylayState.Waiting, 30 * Tps, "the party lies in wait");
        sim.Schedule(sim.Tick, new StopCommand(Settlers, new[] { caravan }));
        sim.Run(3 * Tps);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.AmbushSpotted);
        // A scout walks right up to them.
        sim.SpawnUnit(Settlers, "rider", lair.WaylayX + 2, lair.WaylayZ + 2);
        sim.Run(3 * Tps);
        var warned = sim.Events.All.Where(ev => ev.Kind == GameEventKind.AmbushSpotted).ToList();
        Assert.Single(warned);
        Assert.Equal((Settlers, lair.Id, 4), (warned[0].Player, warned[0].Subject, warned[0].Detail));
    }

    /// <summary>
    /// A laden bandit killed on its way home pays its load into the killer's storage; knocking the hideout down pays its
    /// reward and its hoard and no ambush comes after.
    /// </summary>
    [Fact]
    public void KillingTheBanditsAndTheHideoutTakesTheGoodsBack()
    {
        var (sim, lair, _) = Road();
        var hall = sim.Buildings.All.First(b => b.Owner == Settlers);
        Array.Clear(hall.Stock);
        sim.Monsters.CallAmbush(lair);
        RunUntil(sim, () => lair.Loads.Sum(l => l.Amount) == 60, 120 * Tps, "the bandits rob the caravan");
        int laden = lair.Loads.First(l => l.Amount == 40).Id;
        int i = Index(sim, laden);
        sim.Units.Hp[i] = 1;
        int archer = sim.SpawnUnit(Settlers, "archer", sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt() + 3);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { archer }, laden));
        RunUntil(sim, () => Index(sim, laden) < 0, 20 * Tps, "the archer kills the laden bandit");
        sim.Step();
        Assert.Equal(40, hall.Stock[(int)Good.Food]);
        RunUntil(sim, () => lair.Raiders.Count == 0, 120 * Tps, "the others get home");
        Assert.Equal(20, lair.Hoard[(int)Good.Food]);

        var camp = sim.Monsters.TotemOf(lair)!;
        Assert.Equal((Simulation.WildPlayer, "bandit_hideout"), (camp.Owner, camp.Def.Id));
        var ids = new List<int>();
        for (int k = 0; k < 6; k++) ids.Add(sim.SpawnUnit(Settlers, "spearman", lair.X - 4, lair.Z - 3 + k));
        sim.Schedule(sim.Tick, new AttackBuildingCommand(Settlers, ids.ToArray(), camp.Id));
        RunUntil(sim, () =>
        {
            foreach (int id in ids)
            {
                sim.Units.Hp[Index(sim, id)] = 100000;
                sim.Units.Morale[Index(sim, id)] = CombatSystem.MaxMorale;
            }
            foreach (int o in lair.Pack) sim.Units.Hp[Index(sim, o)] = 100000;
            return lair.Cleared;
        }, 180 * Tps, "the spearmen knock the hideout down");
        Assert.Equal(Settlers, lair.ClearedBy);
        sim.Step();
        // The gold: the hideout's, and the bounty on the raider that robbed the caravan (Units/BountySystem.cs).
        Assert.Equal((40 + 60 + 20, 40, 100 + sim.Bounties.GoldOf(Settlers)), (hall.Stock[(int)Good.Food], hall.Stock[(int)Good.Wood], hall.Stock[(int)Good.Gold]));
        Assert.Equal(0, lair.NextRaid);
        sim.Run(300 * Tps);
        Assert.Empty(lair.Raiders);
    }

    /// <summary>A hideout placed in test mode takes in the bandits it needs and waylays the first caravan on the move at once.</summary>
    [Fact]
    public void AHideoutPlacedInTestModeWaylaysAtOnce()
    {
        var sim = Flat();
        sim.TestMode = true;
        sim.Schedule(sim.Tick, new SandboxLairCommand(Settlers, "bandit", 100, 80));
        sim.Step();
        var lair = sim.Monsters.Lairs.Single(l => l.Monster.Id == "bandit");
        Assert.Equal(5, lair.Pack.Count);
        int caravan = sim.SpawnUnit(Settlers, "caravan", 20, 20);
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { caravan }, 180, 20));
        RunUntil(sim, () => lair.Waylay == WaylayState.Going, 7 * Tps, "the hideout sends a party");
    }

    /// <summary>The default map has bandit hideouts in the forest, well away from the towns, the same for the same seed.</summary>
    [Fact]
    public void TheDefaultMapHasBanditHideoutsInTheForest()
    {
        Simulation Match()
        {
            var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
            sim.PlaceStartingBuildings();
            sim.SpawnStartingUnits(24);
            sim.SpawnLairs();
            sim.SpawnCities();
            return sim;
        }
        var a = Match();
        var camps = a.Monsters.Lairs.Where(l => l.Monster.Id == "bandit").ToList();
        Assert.Equal(MonsterSystem.WildCount(1, (long)a.World.SizeX * a.World.SizeZ), camps.Count);
        foreach (var l in camps)
        {
            Assert.Equal(Biome.Forest, a.Map.BiomeAt(l.X, l.Z));
            Assert.NotNull(a.Monsters.TotemOf(l));
            // Well away from the towns: a city-state or a player's start.
            long gap2 = (long)MonsterSystem.HideoutTownGap * MonsterSystem.HideoutTownGap;
            Assert.All(a.Cities.Towns, t => Assert.True((long)(t.X - l.X) * (t.X - l.X) + (long)(t.Z - l.Z) * (t.Z - l.Z) >= gap2));
            Assert.All(a.Buildings.All.Where(b => b.Owner < Simulation.WildPlayer),
                b => Assert.True((long)(b.X - l.X) * (b.X - l.X) + (long)(b.Z - l.Z) * (b.Z - l.Z) >= gap2));
        }
        a.Step();
        Assert.All(camps, l => Assert.Equal(4, l.Pack.Count));
        var b = Match();
        Assert.Equal(camps.Select(l => (l.X, l.Z)), b.Monsters.Lairs.Where(l => l.Monster.Id == "bandit").Select(l => (l.X, l.Z)));
        b.Step();
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
