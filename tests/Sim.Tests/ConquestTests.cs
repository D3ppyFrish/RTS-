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

/// <summary>The conquest: regions taken one battle at a time, boons, banners, the honour guard and its saving.</summary>
public class ConquestTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Size = 200;

    private static ContentDb Db => ContentDb.Default;
    private static ConquestRegionDef R(string id) => Db.Region(id) ?? throw new ArgumentException(id);

    private static ConquestRun NewRun(ulong seed = 7) => ConquestRun.Begin(Db, Db.Faction("settlers"), seed);
    private static ConquestRun AsMade(ulong seed = 7) => ConquestRun.Begin(Db, Db.Faction("settlers"), seed, deal: false);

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
        var run = AsMade();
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

    [Fact]
    public void AConquestBattleSavedPartwayResumesExactlyAsIfItHadNeverStopped()
    {
        // Playtest: a dealt battle with everything that carries over (a hero bearing a relic, a veteran, boons, a twist
        // and the rally), both sides played by computer players, saved at 3 minutes and resumed from the file.
        const int Tps = Simulation.TicksPerSecond;
        long saveAt = 3 * 60 * Tps, endAt = 5 * 60 * Tps;
        var guard = new[] { new CarriedUnit("marshal", 300, 400, 120, 1, "giant_heart"), new CarriedUnit("spearman", 320, 0, 0, 0) };
        var battle = new ConquestBattle(R("mistfen"), new[] { Db.Boon("war_chest")!, Db.Boon("longbows")! }, guard, 2,
            Db.Twist("second_warband"), 150);
        var log = CommandLog.UsualStart(3, 256, 64, 256, fog: true, conquest: battle.Encode(), factions: new string?[] { "settlers", "orcs" });
        var sim = log.CreateSimulation();
        sim.Recording = log;
        var levels = new[] { AiLevel.Hard, AiLevel.Normal };
        var ais = new[] { 0, 1 }.Select(p => new AiPlayer(p, log.Seed, levels[p])).ToList();
        Assert.Equal(new[] { 0, 1 }, sim.Match.Players);
        void Issue(Command c) => sim.Schedule(sim.Tick, c);
        string? saved = null;
        while (sim.Tick < endAt)
        {
            if (sim.Tick == saveAt) saved = MatchResume.Save(sim, 0, ais.Skip(1)).ToString();
            foreach (var ai in ais) ai.Think(sim, Issue);
            sim.Step();
        }
        Assert.NotNull(saved);
        Assert.Contains("conquest mistfen|", saved);
        Assert.Equal(2, sim.Conquest.GuardIds.Count); // the hero and the veteran were given at the start

        var resume = new MatchResume(CommandLog.Parse(saved!)).PlayAll();
        Assert.True(resume.Matches);
        var again = resume.Sim;
        Assert.Equal(battle.Encode(), again.ConquestBattle!.Encode());
        var computer = Assert.Single(resume.Computers);
        var yours = log.Commands.Where(c => c.Tick >= saveAt && c.Command.PlayerId == 0).ToList();
        int next = 0;
        void IssueAgain(Command c) => again.Schedule(again.Tick, c);
        while (again.Tick < endAt)
        {
            while (next < yours.Count && yours[next].Tick == again.Tick) again.Schedule(again.Tick, yours[next++].Command);
            computer.Think(again, IssueAgain);
            again.Step();
        }
        Assert.Equal(sim.StateHash(), again.StateHash());
        // The hero still bears its relic, so it carries on to the next battle.
        var marshal = ConquestSystem.Survivors(again, 0).FirstOrDefault(c => c.Unit == "marshal");
        if (marshal != null) Assert.Equal("giant_heart", marshal.Relics);
    }

    [Fact]
    public void EachRunDealsTheRealmAfresh()
    {
        var a = NewRun(1);
        var b = NewRun(2);
        Assert.True(a.Dealt);
        bool differ = false;
        foreach (var r in Db.Regions)
        {
            var rivals = a.RivalsOf(r);
            Assert.Equal(r.Rivals.Count, rivals.Count);
            // Never the conqueror's own people, never a faction still being made, never one people twice in a region.
            Assert.All(rivals, v => Assert.NotEqual(a.Faction, v.Faction));
            Assert.All(rivals, v => Assert.False(v.Faction.Preview));
            Assert.Equal(rivals.Count, rivals.Select(v => v.Faction).Distinct().Count());
            // Their levels and leaders are the region's (the Captain's difficulty).
            for (int k = 0; k < rivals.Count; k++)
            {
                Assert.Equal(r.Rivals[k].Leader, rivals[k].Leader);
                if (a.TwistOf(r)?.LevelUp is null or 0) Assert.Equal(r.Rivals[k].Level, rivals[k].Level);
            }
            // A start keeps its own holders, the fair first fight it was made as.
            if (r.Start) Assert.Equal(r.Rivals.Select(v => v.Faction), rivals.Select(v => v.Faction));
            // A twist for every region but the starts and the last.
            Assert.Equal(!r.Start && !r.Final, a.TwistOf(r) != null);
            differ |= a.TwistOf(r) != b.TwistOf(r) || rivals[0].Faction != b.RivalsOf(r)[0].Faction;
        }
        Assert.True(differ);
        // Unless they are the conqueror's own people.
        var orcs = ConquestRun.Begin(Db, Db.Faction("orcs"), 1);
        Assert.NotEqual(Db.Faction("orcs"), orcs.RivalsOf(R("border_marches"))[0].Faction);
        var twists = Db.Regions.Select(a.TwistOf).Where(t => t != null).ToList();
        Assert.Equal(twists.Count, twists.Distinct().Count());
        // The same seed deals the same realm; a realm as made keeps the regions' own rivals and has no twists.
        var again = NewRun(1);
        Assert.All(Db.Regions, r => Assert.Equal(a.RivalsOf(r).Select(v => v.Faction), again.RivalsOf(r).Select(v => v.Faction)));
        var made = AsMade(1);
        Assert.All(Db.Regions, r => Assert.Equal(r.Rivals.Select(v => v.Faction), made.RivalsOf(r).Select(v => v.Faction)));
        Assert.All(Db.Regions, r => Assert.Null(made.TwistOf(r)));
    }

    [Fact]
    public void TheDifficultySetsTheBannersTheRivalsLevelsAndTheRally()
    {
        var squire = ConquestRun.Begin(Db, Db.Faction("orcs"), 3, ConquestDifficulty.Squire, deal: false);
        var captain = ConquestRun.Begin(Db, Db.Faction("orcs"), 3, ConquestDifficulty.Captain, deal: false);
        var warlord = ConquestRun.Begin(Db, Db.Faction("orcs"), 3, ConquestDifficulty.Warlord, deal: false);
        Assert.Equal((5, 3, 2), (squire.Banners, captain.Banners, warlord.Banners));
        var mist = R("mistfen"); // Normal
        Assert.Equal(AI.AiLevel.Easy, squire.RivalsOf(mist)[0].Level);
        Assert.Equal(AI.AiLevel.Normal, captain.RivalsOf(mist)[0].Level);
        Assert.Equal(AI.AiLevel.Hard, warlord.RivalsOf(mist)[0].Level);
        Assert.Equal(AI.AiLevel.Easy, squire.RivalsOf(R("border_marches"))[0].Level); // Easy at the least
        Assert.Equal(AI.AiLevel.Hard, warlord.RivalsOf(R("ashen_throne"))[0].Level); // Hard at the most
        Assert.Equal(50, squire.Battle(R("border_marches")).Rally);
        Assert.Equal(150, warlord.Battle(R("border_marches")).Rally);
        // Two banners lost and a Warlord's conquest is over.
        warlord.Lose(R("border_marches"));
        warlord.Lose(R("border_marches"));
        Assert.Equal(ConquestState.Lost, warlord.State);
    }

    [Fact]
    public void ATwistChangesTheBattleAndWhatTakingTheRegionPays()
    {
        var champion = Db.Twist("champion")!;
        var cry = Db.Twist("rallying_cry")!;
        // Find runs whose second region has each twist (every twist is dealt somewhere, by the seed).
        ConquestRun Find(ConquestTwistDef twist, out ConquestRegionDef region)
        {
            for (ulong seed = 1; ; seed++)
            {
                var run = NewRun(seed);
                foreach (var r in new[] { R("mistfen"), R("ironcrag") })
                    if (run.TwistOf(r) == twist) { region = r; return run; }
            }
        }
        var a = Find(champion, out var ra);
        Assert.Equal(ra.Rivals[0].Level + 1, a.RivalsOf(ra)[0].Level);
        a.Win(R("border_marches"), Array.Empty<CarriedUnit>());
        a.Choose(a.Offer.First(b => b.Banners == 0));
        a.Win(ra, Array.Empty<CarriedUnit>());
        Assert.Equal(ConquestRun.Offered + 1, a.Offer.Count); // four rewards to pick from

        var b = Find(cry, out var rb);
        b.Lose(R("border_marches"));
        b.Win(R("border_marches"), Array.Empty<CarriedUnit>());
        b.Choose(b.Offer.First(x => x.Banners == 0));
        int before = b.Banners;
        b.Win(rb, Array.Empty<CarriedUnit>());
        Assert.Equal(before + 1, b.Banners);

        // Its match settings join the region's own.
        var night = new ConquestBattle(R("ironcrag"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 1, Db.Twist("long_night"));
        Assert.True(night.Fog && night.DayNight);
        Assert.False(new ConquestBattle(R("ironcrag"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 1).Fog);
    }

    [Fact]
    public void ATwistGivesTheRivalsSoldiersValourAndGoodsAndThePlayerTheirs()
    {
        var plain = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0));
        plain.Step();
        int Soldiers(Simulation s, int p) => Enumerable.Range(0, s.Units.Count).Count(i => s.Units.Owner[i] == p && s.Combat.Soldier(i));
        var warband = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0, Db.Twist("second_warband")));
        warband.Step();
        Assert.Equal(8, warband.Conquest.TwistUnits);
        Assert.Equal(Soldiers(plain, 1) + 8, Soldiers(warband, 1));
        Assert.Equal(Soldiers(plain, 0), Soldiers(warband, 0));

        var garrison = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0, Db.Twist("veteran_garrison")));
        garrison.Step();
        var u = garrison.Units;
        Assert.All(Enumerable.Range(0, u.Count).Where(i => u.Owner[i] == 1 && garrison.Combat.Soldier(i)), i => Assert.Equal(1, garrison.Combat.RankOf(i)));
        Assert.All(Enumerable.Range(0, u.Count).Where(i => u.Owner[i] == 0), i => Assert.Equal(0, u.Valor[i]));

        var rich = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0, Db.Twist("rich_land")));
        rich.Step();
        Assert.Equal(plain.Economy.TownHall(0)!.Stock[(int)Good.Gold] + 250, rich.Economy.TownHall(0)!.Stock[(int)Good.Gold]);
        var dug = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0, Db.Twist("dug_in")));
        dug.Step();
        Assert.Equal(plain.Economy.TownHall(1)!.Stock[(int)Good.Stone] + 300, dug.Economy.TownHall(1)!.Stock[(int)Good.Stone]);

        // Half the rally for a Squire.
        var squire = Flat(new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 2, Rally: 50));
        squire.Step();
        Assert.Equal(plain.Economy.TownHall(1)!.Stock[(int)Good.Wood] + ConquestSystem.RallyGoods, squire.Economy.TownHall(1)!.Stock[(int)Good.Wood]);
    }

    [Fact]
    public void HeroesCarryTheirRelicsIntoTheNextBattle()
    {
        var sim = Flat(new ConquestBattle(R("border_marches"), Array.Empty<BoonDef>(), Array.Empty<CarriedUnit>(), 0));
        sim.Step();
        int hero = sim.Units.IndexOf(sim.SpawnUnit(0, "marshal", 60, 100));
        var relics = Db.Relics.Where(r => sim.CanBear(hero, r)).Take(2).ToArray();
        Assert.Equal(2, relics.Length);
        foreach (var r in relics) Assert.True(sim.GiveRelic(hero, r));
        var survivors = ConquestSystem.Survivors(sim, 0);
        var carried = survivors.Single(c => c.Unit == "marshal");
        Assert.Equal(string.Join("+", relics.Select(r => r.Id)), carried.Relics);

        // Written into the battle and read back, then borne again on the next field.
        var next = new ConquestBattle(R("mistfen"), Array.Empty<BoonDef>(), survivors, 1, Db.Twist("dug_in"), 100);
        var back = ConquestBattle.Parse(Db, next.Encode())!;
        Assert.Equal(next.Guard, back.Guard);
        Assert.Equal(next.Twist, back.Twist);
        var field = Flat(back);
        field.Step();
        int again = field.Units.IndexOf(field.Conquest.GuardIds.Single());
        Assert.All(relics, r => Assert.True(field.Bears(again, r)));
        // A relic this game no longer has is left out.
        Assert.Equal("", ConquestBattle.Parse(Db, "border_marches||marshal:0:0:0:0:no_such_relic|0")!.Guard.Single().Relics);
    }

    [Fact]
    public void ADealtRunAndItsRecordAreSavedAndAnOldSaveGoesOnAsMade()
    {
        var run = ConquestRun.Begin(Db, Db.Faction("dwarves"), 77, ConquestDifficulty.Warlord);
        run.Win(R("border_marches"), new[] { new CarriedUnit("marshal", 0, 0, 300, 1, Db.Relics.First(r => r.Hero).Id) });
        var text = run.Save();
        Assert.StartsWith("conquest 2\n", text);
        var back = ConquestRun.Load(Db, text)!;
        Assert.Equal(ConquestDifficulty.Warlord, back.Difficulty);
        Assert.True(back.Dealt);
        Assert.All(Db.Regions, r => Assert.Equal(run.TwistOf(r), back.TwistOf(r)));
        Assert.All(Db.Regions, r => Assert.Equal(run.RivalsOf(r).Select(v => (v.Faction, v.Level)), back.RivalsOf(r).Select(v => (v.Faction, v.Level))));
        Assert.Equal(run.Guard, back.Guard);
        Assert.Equal(text, back.Save());

        // A conquest saved before the realm was dealt goes on as it began.
        var old = "conquest 1\nfaction settlers\nseed 5\nbanners 2\nfought 2\nstate marching\nlast border_marches won\ntaken border_marches\nboons war_chest\noffer \nguard spearman:150:0:0:0\n";
        var loaded = ConquestRun.Load(Db, old)!;
        Assert.False(loaded.Dealt);
        Assert.Equal(ConquestDifficulty.Captain, loaded.Difficulty);
        Assert.Equal(2, loaded.Banners);
        Assert.Equal(R("mistfen").Rivals.Select(v => v.Faction), loaded.RivalsOf(R("mistfen")).Select(v => v.Faction));
        Assert.True(loaded.CanAttack(R("mistfen")));
        Assert.Equal("mistfen|war_chest|spearman:150:0:0:0|1", loaded.Battle(R("mistfen")).Encode());

        // The record of a finished run.
        Assert.Null(run.Record());
        var lost = ConquestRun.Begin(Db, Db.Faction("elves"), 9, ConquestDifficulty.Warlord);
        lost.Lose(R("border_marches"));
        lost.Lose(R("border_marches"));
        var rec = lost.Record()!;
        Assert.Equal(new ConquestRecord("elves", ConquestDifficulty.Warlord, false, 0, 2, 0, 0, 0, 9), rec);
        Assert.Equal(rec, ConquestRecord.Parse(rec.Encode()));
        Assert.Null(ConquestRecord.Parse("nonsense"));
    }
}
