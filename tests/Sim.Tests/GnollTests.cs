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
/// The gnolls' war camps in the grassland: a totem of hides and skulls that takes in a new gnoll every 60 seconds while it
/// stands, up to seven. From the fifteenth minute, every five minutes, a camp more than four strong sends four gnolls at the
/// storage nearest it within 160 columns: each that gets there carries off up to 25 of the good it holds most of and takes it
/// home to the camp's hoard. A laden gnoll killed on the way pays its load to the killer; knocking the camp down ends the
/// raids and pays the hoard with the camp's reward.
/// </summary>
public class GnollTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat() => TestWorlds.Sim(TestWorlds.Flat(128, 16, 96, 3));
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
    public void GnollsKeepWarCampsInTheGrassland()
    {
        var db = ContentDb.Default;
        var gnoll = db.Unit("gnoll");
        Assert.Equal(UnitRole.Monster, gnoll.Role);
        var lair = gnoll.Lair!;
        Assert.Equal(Biome.Grassland, lair.Biome);
        Assert.Same(db.Building("gnoll_camp"), lair.Totem);
        Assert.Equal(BuildingKind.Totem, lair.Totem!.Kind);
        Assert.Equal((4, 60 * Tps, 7), (lair.Pack, lair.GrowTicks, lair.GrowTo));
        var raid = lair.Raid!;
        Assert.Equal((900 * Tps, 300 * Tps, 4, 160, 25, 180 * Tps), (raid.FirstTicks, raid.EveryTicks, raid.Party, raid.Range, raid.Carry, raid.GiveUpTicks));
        Assert.Contains(gnoll, db.WildMonsters);
        var maul = db.Relic("packlord_flail");
        Assert.Equal((30, 4), (maul.Hp, maul.Damage));
        Assert.Same(maul, lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Same(maul, lair.PrizeFor(db.Faction("orcs"))!.Relic);
        // No other lair raids but the harpies' eyries (HarpyTests), the rockmaws' pits (RockmawTests), the skin hollows (SkinchangerTests) and the ooze pools (OozeTests).
        Assert.All(db.WildMonsters.Where(u => u != gnoll && u.Id != "harpy" && u.Id != "rockmaw" && u.Id != "skinchanger" && u.Id != "great_ooze"), u => Assert.Null(u.Lair!.Raid));
    }

    [Fact]
    public void ARaidNeedsAPartyAndSomeoneLeftAtHome()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"party\": 4,", "\"party\": 7,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.StartsWith("units.json: unit 'gnoll', lair: a raid's \"party\" is 7"));
    }

    /// <summary>
    /// The camp grows to seven, then on the fifteenth minute sends four at the town hall: they carry off 25 food each,
    /// the hall's biggest stock, and bring it home to the hoard. The next raid comes five minutes after the first.
    /// </summary>
    [Fact]
    public void ACampRaidsTheNearestStorageAndHoardsWhatItTakes()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 500;
        hall.Stock[(int)Good.Wood] = 200;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), 100, 48)!;
        Assert.Equal(4, lair.Pack.Count);
        Assert.Equal(900 * Tps, lair.NextRaid);

        RunUntil(sim, () => lair.Raiders.Count > 0, 902 * Tps, "the camp sends a raid");
        Assert.True(sim.Tick >= 900 * Tps);
        Assert.Equal(7, lair.Pack.Count);
        Assert.Equal(4, lair.Raiders.Count);
        Assert.Equal((Settlers, hall.Id), (lair.RaidPlayer, lair.RaidTarget));
        Assert.InRange(lair.NextRaid - sim.Tick, 299 * Tps, 300 * Tps);
        Assert.Contains(sim.Events.All, ev => ev.Kind == GameEventKind.LairRaid && ev.Player == Settlers && ev.Detail == 4 && ev.Subject == lair.Id);

        RunUntil(sim, () => lair.Loads.Count == 4, 120 * Tps, "each raider grabs a load");
        Assert.All(lair.Loads, l => Assert.Equal((Good.Food, 25), (l.Good, l.Amount)));
        Assert.Equal(400, hall.Stock[(int)Good.Food]);
        Assert.Equal(200, hall.Stock[(int)Good.Wood]);

        RunUntil(sim, () => lair.Raiders.Count == 0, 120 * Tps, "the raiders get home");
        Assert.Empty(lair.Loads);
        Assert.Equal(100, lair.Hoard[(int)Good.Food]);
        Assert.Equal(7, lair.Pack.Count);
    }

    /// <summary>
    /// A laden gnoll killed on its way home pays what it carries into the killer's storage; knocking the camp down pays
    /// its reward and its hoard, and no raid comes after.
    /// </summary>
    [Fact]
    public void KillingTheRaidersAndTheCampTakesTheGoodsBack()
    {
        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 500;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), 100, 48)!;
        RunUntil(sim, () => lair.Loads.Count == 4, 1020 * Tps, "the raiders grab their loads");
        Assert.Equal(400, hall.Stock[(int)Good.Food]);

        // An archer shoots down one of them on its way home.
        int laden = lair.Loads[0].Id;
        int i = Index(sim, laden);
        sim.Units.Hp[i] = 1;
        int archer = sim.SpawnUnit(Settlers, "archer", sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt() + 3);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { archer }, laden));
        RunUntil(sim, () => Index(sim, laden) < 0, 20 * Tps, "the archer kills the laden gnoll");
        sim.Step();
        Assert.Equal(425, hall.Stock[(int)Good.Food]);
        RunUntil(sim, () => lair.Raiders.Count == 0, 120 * Tps, "the other three get home");
        Assert.Equal(75, lair.Hoard[(int)Good.Food]);

        // Spearmen who shrug off the flails knock the camp down.
        var camp = sim.Monsters.TotemOf(lair)!;
        Assert.Equal((Simulation.WildPlayer, "gnoll_camp"), (camp.Owner, camp.Def.Id));
        var ids = new List<int>();
        for (int k = 0; k < 6; k++)
        {
            int id = sim.SpawnUnit(Settlers, "spearman", lair.X - 4, lair.Z - 3 + k);
            ids.Add(id);
        }
        sim.Schedule(sim.Tick, new AttackBuildingCommand(Settlers, ids.ToArray(), camp.Id));
        RunUntil(sim, () =>
        {
            foreach (int id in ids)
            {
                sim.Units.Hp[Index(sim, id)] = 100000;
                sim.Units.Morale[Index(sim, id)] = CombatSystem.MaxMorale;
            }
            foreach (int o in lair.Pack) sim.Units.Hp[Index(sim, o)] = 100000; // only the camp is hit
            return lair.Cleared;
        }, 180 * Tps, "the spearmen knock the camp down");
        Assert.Equal(Settlers, lair.ClearedBy);
        sim.Step();
        // The gold: the camp's, and the bounty posted on the raid's leader (Units/BountySystem.cs).
        Assert.Equal((120 + 75, 40, 40 + sim.Bounties.GoldOf(Settlers)), (hall.Stock[(int)Good.Food] - 425, hall.Stock[(int)Good.Wood], hall.Stock[(int)Good.Gold]));
        Assert.Contains(new GoodAmount(Good.Food, 195), lair.Spoils);
        Assert.Equal(0, lair.Hoard[(int)Good.Food]);
        Assert.Equal(0, lair.NextRaid);
        sim.Run(400 * Tps);
        Assert.Empty(lair.Raiders);
    }

    /// <summary>A town further than 160 columns from the camp is never raided, and a camp sends nobody.</summary>
    [Fact]
    public void AFarTownIsLeftAlone()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(220, 16, 64, 3));
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 4, 30)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), 200, 32)!;
        sim.Run(1000 * Tps);
        Assert.Empty(lair.Raiders);
        Assert.DoesNotContain(sim.Events.All, ev => ev.Kind == GameEventKind.LairRaid);
        Assert.True(lair.NextRaid > 900 * Tps);
    }

    /// <summary>The default map has gnoll camps in the grassland, each round its stockade, the same for the same seed.</summary>
    [Fact]
    public void TheDefaultMapHasGnollCampsInTheGrassland()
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
        var camps = a.Monsters.Lairs.Where(l => l.Monster.Id == "gnoll").ToList();
        Assert.Equal(MonsterSystem.WildCount(1, (long)a.World.SizeX * a.World.SizeZ), camps.Count);
        Assert.Equal(2, camps.Count);
        foreach (var l in camps)
        {
            Assert.Equal(Biome.Grassland, a.Map.BiomeAt(l.X, l.Z));
            Assert.NotNull(a.Monsters.TotemOf(l));
            Assert.Equal(4, l.Pack.Count);
        }
        var b = Match();
        Assert.Equal(camps.Select(l => (l.X, l.Z)), b.Monsters.Lairs.Where(l => l.Monster.Id == "gnoll").Select(l => (l.X, l.Z)));
        Assert.Equal(a.StateHash(), b.StateHash());
    }
}
