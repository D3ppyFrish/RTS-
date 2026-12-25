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
/// Colossi (CombatSystem.Colossi.cs, ArmySystem.Colossi.cs; "Colossi" in docs/rules.md): each faction's one towering late
/// unit, one of a kind, fighting with a boss's telegraphed moves, told to everyone when it comes, weak to something, and
/// toppling onto whoever is under it when it falls.
/// </summary>
public class ColossusTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static readonly string[] Colossi = { "iron_colossus", "war_mammoth", "bone_colossus", "elder_treant", "rune_golem", "brood_mother", "swamp_leviathan", "shadow_oni", "erlking" };

    private static Simulation Flat(string me = "settlers", string them = "orcs", bool test = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        sim.TestMode = test;
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(0, me);
        sim.SetFaction(1, them);
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int ticks, string what)
    {
        for (int t = 0; t < ticks && !done(); t++) sim.Step();
        Assert.True(done(), what);
    }

    [Fact]
    public void EveryColossusIsALateOneOfAKindBossOfItsFaction()
    {
        var db = ContentDb.Default;
        foreach (var id in Colossi)
        {
            var c = db.Unit(id);
            Assert.NotNull(c.Colossus);
            Assert.NotNull(c.Boss);
            Assert.True(c.OneOfAKind);
            Assert.False(c.Hero);
            Assert.NotNull(c.Faction);
            Assert.True(c.MaxHp >= 1500, id);
            Assert.False(c.InStart);
            Assert.NotEmpty(c.Requires);
            Assert.All(c.Requires, t => Assert.Same(c.Faction, t.Faction));
            Assert.All(c.Boss!.Moves, m => Assert.True(m.WindupTicks >= CombatSystem.ReactTicks));
            Assert.Contains(c.Boss.Moves, m => m.ExposedTicks > 0); // an opening to punish
            // Something it is weak to.
            Assert.True(c.Colossus!.Brittle.Any(b => b > 0) || Enum.GetValues<UnitRole>().Any(r => c.WeaknessTo(r) > 0), id);
        }
        Assert.Same(db.Unit("archer"), db.Unit("war_mammoth").Colossus!.Crew);
        Assert.Same(db.Unit("skeleton"), db.Unit("bone_colossus").Colossus!.Crew);
        Assert.Null(db.Unit("spearman").Colossus);
    }

    [Fact]
    public void AColossusIsTrainedAfterItsTechOneAtATime()
    {
        var sim = Flat();
        var hall = Place(sim, 0, "town_hall", 10, 10);
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron, Good.Planks }) hall.Stock[(int)g] = 2000;
        var shop = Place(sim, 0, "siege_workshop", 26, 10);
        var c = sim.Content.Unit("iron_colossus");
        Assert.False(sim.Economy.Unlocked(0, c));
        sim.Economy.Grant(0, sim.Content.Tech("settler_iron_colossus"));
        sim.Schedule(sim.Tick, new TrainCommand(0, shop.Id, "iron_colossus"));
        sim.Schedule(sim.Tick, new TrainCommand(0, shop.Id, "iron_colossus")); // one of a kind
        sim.Step();
        Assert.Single(shop.Queue);
        for (int t = 0; t < 90 * Tps && shop.Queue.Count > 0; t++) sim.Step();
        Assert.True(sim.Combat.ColossusOf(0) >= 0);
        sim.Schedule(sim.Tick, new TrainCommand(0, shop.Id, "iron_colossus"));
        sim.Step();
        Assert.Empty(shop.Queue); // while one lives
        Assert.False(sim.Economy.Unlocked(1, c)); // the Orcs have their own
    }

    [Fact]
    public void EveryoneIsToldWhenAColossusComesAndThoseByItAreKnockedDown()
    {
        var sim = Flat();
        int foe = sim.SpawnUnit(1, "spearman", 50, 48);
        int far = sim.SpawnUnit(1, "spearman", 70, 48);
        sim.Step();
        int c = sim.SpawnUnit(0, "iron_colossus", 48, 48);
        sim.Step();
        Assert.True(sim.Units.Stunned[I(sim, foe)] > 0, "knocked off its feet");
        Assert.Equal(0, sim.Units.Stunned[I(sim, far)]);
        Assert.Contains(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.ColossusComes && e.Subject == c && e.Detail == 0);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.ColossusComes);
        Assert.Single(sim.Combat.Arrivals);
        sim.Run(1);
        Assert.Equal(1, sim.Combat.ColossiArrived); // once only
    }

    [Fact]
    public void AColossusFightsWithTelegraphedMovesAndStandsOpenAfterItsSweep()
    {
        var sim = Flat();
        int c = sim.SpawnUnit(0, "iron_colossus", 48, 48);
        var men = new List<int>();
        for (int n = 0; n < 5; n++) men.Add(sim.SpawnUnit(1, "spearman", 47 + n, 50));
        sim.Step();
        foreach (int id in men)
        {
            sim.Units.Hp[I(sim, id)] = 10_000;
            sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        }
        sim.Units.Hp[I(sim, c)] = 100_000;
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { c }, men[2]));
        RunUntil(sim, () => sim.Combat.Windups.Any(w => w.Boss == c), 20 * Tps, "it winds up a move");
        Assert.True(sim.Combat.IsBoss(I(sim, c)));
        RunUntil(sim, () => sim.Combat.Landings.Any(l => l.Boss == c && l.Struck > 0), 10 * Tps, "the move lands on those in its ring");
        RunUntil(sim, () => sim.Combat.IsOpen(I(sim, c)), 30 * Tps, "it stands open after its sweep");
    }

    /// <summary>
    /// The wounded iron colossus's furnace blast scorches the enemy's buildings in its ring, by its owner, and never its own
    /// side's.
    /// </summary>
    [Fact]
    public void TheIronColossusFurnaceBurnsOnlyEnemyBuildings()
    {
        var sim = Flat();
        var theirs = Place(sim, 1, "house", 56, 46);
        var mine = Place(sim, 0, "house", 56, 51);
        int c = sim.SpawnUnit(0, "iron_colossus", 46, 48);
        var men = new List<int>();
        for (int n = 0; n < 3; n++) men.Add(sim.SpawnUnit(1, "archer", 55 + n * 2, 49));
        sim.Step();
        foreach (int id in men)
        {
            sim.Units.Hp[I(sim, id)] = 10_000;
            sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        }
        int i = I(sim, c);
        sim.Units.Hp[i] = sim.Content.Unit("iron_colossus").MaxHp / 3; // wounded: the furnace blast is open to it
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { c }, men[0]));
        int health = theirs.Health, own = mine.Health;
        RunUntil(sim, () => sim.Combat.BuildingsBurned > 0, 40 * Tps, "the furnace blast lands on the houses");
        sim.Run(1);
        Assert.True(theirs.Health < health, "the enemy house is scorched");
        Assert.Equal(own, mine.Health);
    }

    [Fact]
    public void AColossusNeverRunsOrSleeps()
    {
        var sim = Flat();
        int c = sim.SpawnUnit(0, "war_mammoth", 48, 48);
        sim.Step();
        int i = I(sim, c);
        sim.Units.Morale[i] = 0;
        sim.Run(1);
        Assert.Equal(0, sim.Units.Rout[I(sim, c)]);
        Assert.False(sim.Combat.Sleepable(I(sim, c)));
    }

    [Fact]
    public void TheBoneColossusIsBrittleToCrushingBlowsAndFeedsOnDeathNearIt()
    {
        var sim = Flat("gravebound", "settlers", test: true);
        int c = sim.SpawnUnit(0, "bone_colossus", 48, 48);
        sim.Step();
        var bone = sim.Content.Unit("bone_colossus");
        Assert.Equal(60, bone.Colossus!.Brittle[(int)AttackKind.Crush]);
        Assert.Equal(0, bone.Colossus.Brittle[(int)AttackKind.Slash]);
        // A death with life in it near it gives it back 3% of its life.
        int i = I(sim, c);
        int max = sim.MaxHpOf(i);
        sim.Units.Hp[i] = max / 2;
        int victim = sim.SpawnUnit(1, "spearman", 52, 48);
        sim.Step();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { victim }, SandboxAction.Kill));
        for (int t = 0; t < Tps && sim.Units.Exists(victim); t++) sim.Step();
        Assert.Equal(-1, I(sim, victim));
        Assert.True(sim.Units.Hp[I(sim, c)] >= max / 2 + max * 3 / 100 - 2, "it fed");
        Assert.True(sim.Combat.ColossusFed > 0);
    }

    [Fact]
    public void TheBroodMotherHatchesSkitterlingsRoundHerUpToEight()
    {
        var sim = Flat("deepfolk", "settlers", test: true);
        var mother = sim.Content.Unit("brood_mother");
        Assert.Same(sim.Content.Unit("skitterling"), mother.Colossus!.Spawn);
        int c = sim.SpawnUnit(0, "brood_mother", 48, 48);
        var skitterling = sim.Content.Unit("skitterling").Index;
        int Skitterlings() => Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Def[i] == skitterling && sim.Units.Owner[i] == 0 && sim.Units.Hp[i] > 0);
        for (int t = 0; t < mother.Colossus.SpawnTicks + 2; t++) sim.Step();
        Assert.Equal(mother.Colossus.SpawnCount, Skitterlings());
        Assert.Equal(mother.Colossus.SpawnCount, sim.Combat.BroodOf(I(sim, c)));
        // Up to eight at once, no more however long she stands.
        for (int t = 0; t < mother.Colossus.SpawnTicks * 8; t++) sim.Step();
        Assert.Equal(mother.Colossus.SpawnMost, Skitterlings());
        Assert.Equal(mother.Colossus.SpawnMost, sim.Combat.ColossusHatched);
        // Kill some and she hatches again.
        var some = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Def[i] == skitterling).Take(3).Select(i => sim.Units.Id[i]).ToArray();
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, some, SandboxAction.Kill));
        for (int t = 0; t < mother.Colossus.SpawnTicks * 2 + 2; t++) sim.Step();
        Assert.Equal(mother.Colossus.SpawnMost, Skitterlings());
        Assert.True(sim.Combat.ColossusHatched > mother.Colossus.SpawnMost);
    }

    [Fact]
    public void TheElderTreantTakesRootGrowsAWoodAndIsBrittleToBlades()
    {
        var sim = Flat("elves", "settlers", test: true);
        var treant = sim.Content.Unit("elder_treant");
        Assert.Equal(50, treant.Colossus!.Brittle[(int)AttackKind.Slash]);
        Assert.Same(sim.Content.Unit("treant"), treant.Colossus.Crew);
        Assert.True(treant.Rooted > 0);
        Assert.NotNull(treant.Greening);
        int c = sim.SpawnUnit(0, "elder_treant", 48, 48);
        int before = sim.Combat.TreesGreened;
        for (int t = 0; t < treant.Greening!.EveryTicks * 3 + 2; t++) sim.Step();
        Assert.True(sim.Combat.TreesGreened > before, "trees sprang up round it");
        Assert.True(sim.Combat.TakenRoot(I(sim, c)));
    }

    [Fact]
    public void TheRuneGolemShrugsOffArrowsButNotMagic()
    {
        var db = ContentDb.Default;
        var golem = db.Unit("rune_golem");
        Assert.True(golem.WeaknessTo(UnitRole.Caster) >= 100);
        Assert.Equal(0, golem.WeaknessTo(UnitRole.Ranged));
        Assert.True(golem.DarkSight);
        Assert.True(golem.Armour.Max() >= 5);
        Assert.Null(golem.Colossus!.Crew);
    }

    [Fact]
    public void TheSwampLeviathanWadesHidesInTheWaterHealsInAFightAndHobbles()
    {
        var sim = Flat("reptilians", "settlers", test: true);
        var beast = sim.Content.Unit("swamp_leviathan");
        Assert.True(beast.Amphibious);
        Assert.True(beast.ColdBlooded);
        Assert.True(beast.Regen > 0);
        Assert.NotNull(beast.Hobble);
        Assert.True(beast.WeaknessTo(UnitRole.Cavalry) > 0);
        Assert.Same(sim.Content.Unit("blowpiper"), beast.Colossus!.Crew);
        int c = sim.SpawnUnit(0, "swamp_leviathan", 48, 48);
        int foe = sim.SpawnUnit(1, "spearman", 50, 48);
        int i = I(sim, c);
        Assert.False(sim.Combat.Chilled(i));
        sim.Units.Hp[i] = beast.MaxHp / 2;
        RunUntil(sim, () => sim.Combat.Hobbles > 0, 20 * Tps, "its bite hobbled the spearman");
        Assert.True(sim.Units.Hp[I(sim, c)] > beast.MaxHp / 2 - 100, "it healed through the fight");
    }

    [Fact]
    public void TheShadowOniHidesWhileItStandsStillAndCostsHonour()
    {
        var sim = Flat("kage", "settlers", test: true);
        var oni = sim.Content.Unit("shadow_oni");
        Assert.True(oni.Camouflage);
        Assert.True(oni.Shadowborn);
        Assert.True(oni.Assassin > 0);
        Assert.True(oni.Honour > 0);
        Assert.Same(sim.Content.Unit("kunoichi"), oni.Colossus!.Crew);
        int c = sim.SpawnUnit(0, "shadow_oni", 48, 48);
        RunUntil(sim, () => sim.Combat.Hiding(I(sim, c)), 10 * Tps, "the oni vanished while it stood still");
    }

    [Fact]
    public void TheErlkingBewitchesWhoeverHeStrikesAndCostsMana()
    {
        var sim = Flat("fey", "settlers", test: true);
        var king = sim.Content.Unit("erlking");
        Assert.True(king.Mana > 0);
        Assert.NotNull(king.Bewitch);
        Assert.True(king.WeaknessTo(UnitRole.HeavyInfantry) > 0);
        Assert.Same(sim.Content.Unit("sprite"), king.Colossus!.Crew);
        sim.SpawnUnit(0, "erlking", 48, 48);
        int foe = sim.SpawnUnit(1, "spearman", 50, 48);
        RunUntil(sim, () => sim.Combat.Bewitchings > 0, 20 * Tps, "his spear bewitched the spearman");
        Assert.True(sim.Combat.Bewitchings > 0);
    }

    [Fact]
    public void AFallenColossusTopplesAwayFromItsKillerOntoWhoeverIsUnderIt()
    {
        var sim = Flat("orcs", "settlers");
        int c = sim.SpawnUnit(0, "war_mammoth", 48, 48);
        int killer = sim.SpawnUnit(1, "spearman", 46, 48); // to the west: it falls east
        int under = sim.SpawnUnit(1, "spearman", 52, 48);
        int mine = sim.SpawnUnit(0, "spearman", 51, 48);
        int aside = sim.SpawnUnit(1, "spearman", 48, 56);
        sim.Step();
        foreach (int id in new[] { killer, under, mine, aside })
        {
            sim.Units.Hp[I(sim, id)] = 1000;
            sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        }
        sim.Units.Hp[I(sim, c)] = 1;
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { killer }, c));
        RunUntil(sim, () => I(sim, c) < 0, 10 * Tps, "the mammoth falls");
        var t = Assert.Single(sim.Combat.Topplings);
        Assert.True(t.Dx > Fix64.Zero, "it goes over away from its killer");
        Assert.Contains(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.ColossusFalls);
        int before = sim.Units.Hp[I(sim, under)], mineBefore = sim.Units.Hp[I(sim, mine)], asideBefore = sim.Units.Hp[I(sim, aside)];
        int archers = sim.Units.Count;
        RunUntil(sim, () => sim.Combat.ToppleHits > 0, 3 * Tps, "it lands");
        sim.Step();
        Assert.True(sim.Units.Hp[I(sim, under)] < before, "crushed under it");
        Assert.True(sim.Units.Hp[I(sim, mine)] < mineBefore, "its own side too");
        Assert.Equal(asideBefore, sim.Units.Hp[I(sim, aside)]);
        // The crew leap clear: three archers of its owner.
        Assert.Equal(archers + 3, sim.Units.Count);
        var archer = sim.Content.Unit("archer").Index;
        Assert.Equal(3, Enumerable.Range(0, sim.Units.Count).Count(k => sim.Units.Owner[k] == 0 && sim.Units.Def[k] == archer));
    }

    private static Army Raise(Simulation sim, List<int> ids, int hx, int hz)
    {
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids.ToArray(), 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, hx, hz));
        sim.Step();
        return army;
    }

    [Fact]
    public void AnArmySendsWhatHurtsAnEnemyColossusMostAtIt()
    {
        var sim = Flat("settlers", "orcs");
        int c = sim.SpawnUnit(1, "war_mammoth", 46, 58);
        var spears = new List<int>();
        var riders = new List<int>();
        for (int n = 0; n < 16; n++) spears.Add(sim.SpawnUnit(0, "spearman", 40 + n % 8 * 2, 42 + n / 8));
        for (int n = 0; n < 8; n++) riders.Add(sim.SpawnUnit(0, "rider", 40 + n * 2, 46));
        sim.Step();
        sim.Units.Stance[I(sim, c)] = UnitStance.Hold;
        var army = Raise(sim, spears.Concat(riders).ToList(), 46, 45);
        int foe = I(sim, c);
        // Spears hurt the mammoth most; riders do not.
        Assert.True(sim.Armies.WeaknessOf(foe, I(sim, spears[0])) >= ArmySystem.WeakAtLeast);
        Assert.Equal(0, sim.Armies.WeaknessOf(foe, I(sim, riders[0])));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Topple) != 0, 5 * Tps, "the army takes up bringing it down");
        Assert.Equal(I(sim, c), sim.Armies.EnemyColossus(army));
        sim.Step();
        Assert.All(spears, id => Assert.Equal(c, sim.Units.Target[I(sim, id)]));
    }

    [Fact]
    public void AnArmyTurnsOnTheFoesAtItsOwnColossusThoseItIsWeakToFirst()
    {
        var sim = Flat("settlers", "orcs");
        int c = sim.SpawnUnit(0, "iron_colossus", 48, 48);
        var men = new List<int> { c };
        for (int n = 0; n < 4; n++) men.Add(sim.SpawnUnit(0, "spearman", 44 + n * 2, 44));
        int sapper = sim.SpawnUnit(1, "sapper", 50, 49);
        int spear = sim.SpawnUnit(1, "spearman", 46, 49);
        sim.Step();
        sim.Units.Hp[I(sim, c)] = 100_000;
        foreach (int id in new[] { sapper, spear })
        {
            sim.Units.Hp[I(sim, id)] = 10_000;
            sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        }
        var army = Raise(sim, men, 47, 46);
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { sapper, spear }, c));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Escort) != 0, 5 * Tps, "the army guards its colossus");
        sim.Step();
        // The sapper, whose charges hurt it most, first.
        Assert.All(men.Skip(1), id => Assert.Equal(sapper, sim.Units.Target[I(sim, id)]));
    }

    /// <summary>
    /// A computer player trains its faction's colossus, once, at every level: after its tech and once it has an army
    /// (AiPlayer.ColossusArmy soldiers), at the building that trains it.
    /// </summary>
    [Theory]
    [InlineData("settlers", "iron_colossus", "siege_workshop", "settler_iron_colossus")]
    [InlineData("orcs", "war_mammoth", "barracks", "orc_war_mammoth")]
    [InlineData("gravebound", "bone_colossus", "barracks", "grave_bone_colossus")]
    [InlineData("elves", "elder_treant", "barracks", "elf_elder_treant")]
    [InlineData("dwarves", "rune_golem", "barracks", "dwarf_rune_golem")]
    [InlineData("deepfolk", "brood_mother", "brood_chamber", "deep_brood_mother")]
    [InlineData("reptilians", "swamp_leviathan", "barracks", "reptile_leviathan")]
    [InlineData("kage", "shadow_oni", "barracks", "kage_shadow_oni")]
    [InlineData("fey", "erlking", "barracks", "fey_erlking")]
    public void AComputerPlayerTrainsItsColossusOnceItHasAnArmy(string faction, string unit, string at, string tech)
    {
        foreach (var level in new[] { AI.AiLevel.Classic, AI.AiLevel.Hard })
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
            sim.SetFaction(0, faction);
            sim.Map.Starts.Add(new StartArea(0, 24, 4, 64));
            sim.Map.Starts.Add(new StartArea(1, 104, 4, 64));
            sim.PlaceStartingBuildings();
            var hall = sim.Economy.TownHall(0)!;
            foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron, Good.Planks }) hall.Stock[(int)g] = 3000;
            sim.Economy.Player(0).Mana = 1000;
            sim.Economy.Player(0).Honour = 200;
            Place(sim, 0, at, 24, 84);
            var def = sim.Content.Unit(unit);
            var ai = new AI.AiPlayer(0, 1, level);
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
            sim.Economy.Grant(0, sim.Content.Tech(tech));
            Think(5 * Tps);
            Assert.DoesNotContain(log, c => c is TrainCommand t && t.Unit == unit); // not without an army
            string soldier = sim.Content.Units.First(u => u.Role == UnitRole.LineInfantry && sim.Economy.Unlocked(0, u) && u.Colossus == null).Id;
            for (int k = 0; k < AI.AiPlayer.ColossusArmy; k++) sim.SpawnUnit(0, soldier, 30 + k % 5, 40 + k / 5, 4);
            Think(150 * Tps); // time to finish what was queued before it, and its own long training
            Assert.True(Enumerable.Range(0, sim.Units.Count).Any(i => sim.Units.Def[i] == def.Index && sim.Units.Owner[i] == 0), $"{level}: a {unit} trained");
            Assert.Single(log, c => c is TrainCommand t && t.Unit == unit);
        }
    }
}
