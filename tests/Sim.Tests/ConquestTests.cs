using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>The conquest: regions taken one battle at a time, boons, banners, the honour guard and its saving.</summary>
public class ConquestTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Size = 200;

    private static ContentDb Db => ContentDb.Default;
    private static ConquestRegionDef R(string id) => Db.Region(id) ?? throw new ArgumentException(id);

    private static ConquestRun NewRun(ulong seed = 7) => ConquestRun.Begin(Db, Db.Faction("settlers"), seed);

    private static Simulation Flat(ConquestBattle battle)
    {
        var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(Size, 16, Size, Ground)));
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, Size / 2));
        sim.Map.Starts.Add(new StartArea(1, Size - 50, Ground + 1, Size / 2));
        sim.ConquestBattle = battle;
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(Simulation.UsualStartUnits(sim.Content));
        return sim;
    }

    [Fact]
    public void TheMapLoadsWithAStartAFinalAndEveryRegionReachable()
    {
        Assert.True(Db.Regions.Count >= 5);
        Assert.Contains(Db.Regions, r => r.Start);
        Assert.Single(Db.Regions, r => r.Final);
        Assert.True(Db.Boons.Count >= ConquestRun.Offered);
        foreach (var r in Db.Regions) Assert.NotEmpty(r.Rivals);
        // Links are read both ways.
        Assert.True(R("mistfen").Borders(R("border_marches")) && R("border_marches").Borders(R("mistfen")));
    }

    [Fact]
    public void BrokenConquestDataIsRefused()
    {
        var files = ContentTests.Files();
        files["conquest.json"] = files["conquest.json"].Replace("\"final\": true", "\"final\": false");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("\"final\""));

        files = ContentTests.Files();
        files["conquest.json"] = files["conquest.json"].Replace("\"links\": [\"border_marches\", \"old_crown\", \"heartscar_hollow\"]", "\"links\": [\"nowhere\"]");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("nowhere"));
    }

    [Fact]
    public void OnlyStartsAndRegionsBorderingATakenOneCanBeAttacked()
    {
        var run = NewRun();
        Assert.True(run.CanAttack(R("border_marches")));
        Assert.False(run.CanAttack(R("mistfen")));
        Assert.False(run.CanAttack(R("ashen_throne")));
        run.Win(R("border_marches"), Array.Empty<CarriedUnit>());
        Assert.True(run.Taken(R("border_marches")));
        // A reward to pick first.
        Assert.Equal(ConquestRun.Offered, run.Offer.Count);
        Assert.Equal(ConquestRun.Offered, run.Offer.Distinct().Count());
        Assert.False(run.CanAttack(R("mistfen")));
        Assert.True(run.Choose(run.Offer[0]));
        Assert.Empty(run.Offer);
        Assert.True(run.CanAttack(R("mistfen")) && run.CanAttack(R("ironcrag")));
        Assert.False(run.CanAttack(R("border_marches")));
        Assert.False(run.CanAttack(R("ashen_throne")));
        Assert.Throws<InvalidOperationException>(() => run.Win(R("ashen_throne"), Array.Empty<CarriedUnit>()));
    }

    [Fact]
    public void TakingTheFinalRegionWinsAndLosingEveryBannerLoses()
    {
        var run = NewRun();
        foreach (var id in new[] { "border_marches", "ironcrag", "old_crown" })
        {
            run.Win(R(id), Array.Empty<CarriedUnit>());
            Assert.Equal(ConquestState.Marching, run.State);
            Assert.True(run.Choose(run.Offer.First(b => b.Banners == 0)));
        }
        run.Win(R("ashen_throne"), Array.Empty<CarriedUnit>());
        Assert.Equal(ConquestState.Won, run.State);
        Assert.Empty(run.Offer);
        Assert.Equal(4, run.Fought);

        var lost = NewRun();
        for (int k = 0; k < ConquestRun.StartBanners; k++)
        {
            Assert.Equal(ConquestState.Marching, lost.State);
            lost.Lose(R("border_marches"));
        }
        Assert.Equal(0, lost.Banners);
        Assert.Equal(ConquestState.Lost, lost.State);
        Assert.False(lost.CanAttack(R("border_marches")));
    }

    [Fact]
    public void AFreshBannerGivesOneBackAndOnceBoonsAreNotOfferedAgain()
    {
        var run = NewRun();
        run.Lose(R("border_marches"));
        Assert.Equal(ConquestRun.StartBanners - 1, run.Banners);
        // Find a seed's offer with the banner in it by winning until it comes up; every offer is drawn by the run's seed.
        var banner = Db.Boon("fresh_banner")!;
        var once = Db.Boon("elite_captains")!;
        bool gotBanner = false, gotOnce = false;
        foreach (var id in new[] { "border_marches", "mistfen", "ironcrag", "old_crown", "heartscar_hollow", "burning_steppe" })
        {
            run.Win(R(id), Array.Empty<CarriedUnit>());
            if (gotOnce) Assert.DoesNotContain(once, run.Offer);
            var pick = !gotBanner && run.Offer.Contains(banner) ? banner : !gotOnce && run.Offer.Contains(once) ? once : run.Offer[0];
            int before = run.Banners;
            Assert.True(run.Choose(pick));
            if (pick == banner) { gotBanner = true; Assert.Equal(before + 1, run.Banners); }
            if (pick == once) gotOnce = true;
        }
        Assert.Equal(6, run.Boons.Count);
        Assert.False(run.Choose(banner)); // nothing offered
    }

    [Fact]
    public void OffersAndBattleSeedsAreTheSameForTheSameRun()
    {
        var a = NewRun(99);
        var b = NewRun(99);
        a.Win(R("border_marches"), Array.Empty<CarriedUnit>());
        b.Win(R("border_marches"), Array.Empty<CarriedUnit>());
        Assert.Equal(a.Offer, b.Offer);
        Assert.Equal(a.BattleSeed(R("mistfen")), b.BattleSeed(R("mistfen")));
        Assert.NotEqual(a.BattleSeed(R("mistfen")), a.BattleSeed(R("ironcrag")));
        Assert.NotEqual(a.BattleSeed(R("mistfen")), NewRun(100).BattleSeed(R("mistfen")));
    }

    [Fact]
    public void ARunIsSavedAndLoadedAsItWas()
    {
        var run = NewRun(1234);
        run.Lose(R("border_marches"));
        run.Win(R("border_marches"), new[] { new CarriedUnit("marshal", 50, 300, 420, 5), new CarriedUnit("spearman", 200, 10, 0, 0) });
        var offer = run.Offer.ToArray();
        var text = run.Save();
        var back = ConquestRun.Load(Db, text)!;
        Assert.Equal(run.Faction, back.Faction);
        Assert.Equal(run.Seed, back.Seed);
        Assert.Equal(run.Banners, back.Banners);
        Assert.Equal(run.Fought, back.Fought);
        Assert.Equal(run.TakenRegions, back.TakenRegions);
        Assert.Equal(offer, back.Offer);
        Assert.Equal(run.Guard, back.Guard);
        Assert.Equal((R("border_marches"), true), (back.Last, back.LastWon));
        Assert.Equal(text, back.Save());
        Assert.True(back.Choose(offer[1]));
        Assert.Equal(offer[1], ConquestRun.Load(Db, back.Save())!.Boons.Single());
        Assert.Null(ConquestRun.Load(Db, "nonsense"));
        Assert.Null(ConquestRun.Load(Db, text.Replace("faction settlers", "faction nobody")));
        // A region this game no longer has is left out, not fatal.
        Assert.Empty(ConquestRun.Load(Db, text.Replace("taken border_marches", "taken gone_now"))!.TakenRegions);
    }

    [Fact]
    public void ABattleIsWrittenAsOneWordAndReadBack()
    {
        var battle = new ConquestBattle(R("ironcrag"), new[] { Db.Boon("war_chest")!, Db.Boon("sellswords")! },
            new[] { new CarriedUnit("knight", 330, 120, 0, 0) }, 2);
        var text = battle.Encode();
        Assert.DoesNotContain(' ', text);
        var back = ConquestBattle.Parse(Db, text)!;
        Assert.Equal(battle.Region, back.Region);
        Assert.Equal(battle.Boons, back.Boons);
        Assert.Equal(battle.Guard, back.Guard);
        Assert.Equal(2, back.Taken);
        Assert.Null(ConquestBattle.Parse(Db, text.Replace("ironcrag", "nowhere")));
        Assert.Null(ConquestBattle.Parse(Db, text.Replace("knight", "nobody")));
    }

    [Fact]
    public void TheGuardAndBoonsAreGivenAtTheStartAndTheRivalsRally()
    {
        var plain = Flat(new ConquestBattle(R("ironcrag"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0));
        plain.Step();
        var guard = new[] { new CarriedUnit("marshal", 40, 500, 420, 0), new CarriedUnit("spearman", 330, 0, 0, 0) };
        var boons = new[] { Db.Boon("war_chest")!, Db.Boon("sellswords")! };
        var sim = Flat(new ConquestBattle(R("ironcrag"), boons, guard, 2));
        int before = sim.Units.Count;
        long gold = sim.Economy.TownHall(0)!.Stock[(int)Good.Gold];
        sim.Step();
        Assert.Equal(before + 2 + 4, sim.Units.Count);
        Assert.Equal(2, sim.Conquest.GuardIds.Count);
        Assert.Equal(4, sim.Conquest.BoonUnits);
        Assert.Equal(gold + 200, sim.Economy.TownHall(0)!.Stock[(int)Good.Gold]);

        int marshal = sim.Units.IndexOf(sim.Conquest.GuardIds[0]);
        Assert.Equal("marshal", sim.Content.Units[sim.Units.Def[marshal]].Id);
        Assert.True(sim.Heroes.IsHero(marshal));
        Assert.Equal(420, sim.Units.Renown[marshal]);
        Assert.Equal(3, sim.Heroes.Level(marshal));
        Assert.Equal(500, sim.Units.Xp[marshal]);
        int spear = sim.Units.IndexOf(sim.Conquest.GuardIds[1]);
        Assert.Equal(2, sim.Combat.RankOf(spear)); // Elite, as it was
        // The sellswords at the Veteran rank.
        int vets = Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0 && sim.Combat.RankOf(i) == 1);
        Assert.Equal(4, vets);

        // The rival gets the region's goods and the rally for two regions taken.
        var theirs = sim.Economy.TownHall(1)!;
        var plainTheirs = plain.Economy.TownHall(1)!;
        Assert.Equal(plainTheirs.Stock[(int)Good.Stone] + 2 * ConquestSystem.RallyGoods, theirs.Stock[(int)Good.Stone]);
        Assert.Equal(plainTheirs.Stock[(int)Good.Gold] + 2 * ConquestSystem.RallyGoods, theirs.Stock[(int)Good.Gold]);
        Assert.True(plainTheirs.Stock[(int)Good.Stone] >= 300); // ironcrag's own rivalGoods, with none taken
    }

    [Fact]
    public void SurvivorsAreTheHeroesAndTheBestVeterans()
    {
        var sim = Flat(new ConquestBattle(R("border_marches"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0));
        sim.Step();
        int hero = sim.SpawnUnit(0, "marshal", 60, 100);
        var spears = Enumerable.Range(0, 9).Select(k => sim.SpawnUnit(0, "spearman", 40 + k, 110)).ToArray();
        for (int k = 0; k < spears.Length; k++) sim.Combat.AddValor(sim.Units.IndexOf(spears[k]), 10 * (k + 1));
        sim.SpawnUnit(0, "spearman", 40, 112); // no valour: stays home
        sim.SpawnUnit(1, "spearman", 140, 112); // the rival's
        var survivors = ConquestSystem.Survivors(sim, 0);
        Assert.Equal(1 + ConquestRun.GuardSize, survivors.Count);
        Assert.Equal("marshal", survivors[0].Unit);
        Assert.Equal(90, survivors[1].Valor);
        Assert.Equal(40, survivors[^1].Valor);
        Assert.All(survivors.Skip(1), c => Assert.Equal("spearman", c.Unit));
        _ = hero;
    }

    [Fact]
    public void AConquestBattleReplaysToTheSameHash()
    {
        var battle = new ConquestBattle(R("border_marches"), new[] { Db.Boon("longbows")! }, new[] { new CarriedUnit("spearman", 150, 0, 0, 0) }, 1);
        var log = CommandLog.UsualStart(42, 96, 48, 96, conquest: battle.Encode(), factions: new string?[] { "settlers", "orcs" });
        var text = log.ToString();
        Assert.Contains("conquest border_marches|longbows|spearman:150:0:0:0|1", text);
        var read = CommandLog.Parse(text);
        Assert.Equal(log.Conquest, read.Conquest);
        var a = log.CreateSimulation();
        var b = read.CreateSimulation();
        for (int t = 0; t < 60; t++) { a.Step(); b.Step(); }
        Assert.Equal(a.StateHash(), b.StateHash());
        Assert.Single(a.Conquest.GuardIds);
        Assert.NotEqual(a.StateHash(), CommandLog.UsualStart(42, 96, 48, 96, factions: new string?[] { "settlers", "orcs" }).CreateSimulation().StateHash());
    }
}
