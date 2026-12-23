using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hero levels and skills (see "Hero levels and skills" in docs/rules.md, <c>HeroSystem.cs</c>,
/// <c>CombatSystem.HeroSkills.cs</c>): heroes earn renown, rise to level 4, and at each level learn one of two or three
/// skills that change how they fight; the game can pick for the player, and computer players let it.
/// </summary>
public class HeroSkillTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Me = 0, Rival = 1;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Me, "settlers");
        sim.SetFaction(Rival, "orcs");
        return sim;
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Step();
        return id;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>A hero of mine with the given skills learned, level by level, through the command.</summary>
    private static int Hero(Simulation sim, string unit, int x, int z, params string[] skills)
    {
        int id = Spawn(sim, Me, unit, x, z);
        sim.Heroes.Earn(I(sim, id), HeroSystem.LevelRenown[^1]);
        foreach (var s in skills)
        {
            sim.Schedule(sim.Tick, new LearnSkillCommand(Me, id, s));
            sim.Step();
        }
        Assert.Equal(skills.Length, Enumerable.Range(2, HeroSystem.MaxLevel - 1).Count(l => sim.Heroes.LearnedAt(I(sim, id), l) != null));
        return id;
    }

    [Fact]
    public void EveryHeroIsOfferedAChoiceAtEveryLevel()
    {
        var db = ContentDb.Default;
        var heroes = db.Units.Where(u => u.Hero).ToList();
        Assert.True(heroes.Count >= 7);
        foreach (var hero in heroes)
            for (int level = 2; level <= HeroSystem.MaxLevel; level++)
            {
                var skills = db.SkillsAt(hero, level);
                Assert.InRange(skills.Count, 2, 3);
                // A real choice: two skills of one level do different things.
                Assert.True(skills.Select(s => (s.Kind, s.Radius, s.Percent)).Distinct().Count() == skills.Count, $"{hero.Id} {level}");
            }
        Assert.Equal(1, HeroSystem.LevelFor(0));
        Assert.Equal(1, HeroSystem.LevelFor(149));
        Assert.Equal(2, HeroSystem.LevelFor(150));
        Assert.Equal(3, HeroSystem.LevelFor(400));
        Assert.Equal(4, HeroSystem.LevelFor(800));
        Assert.Equal(4, HeroSystem.LevelFor(HeroSystem.MaxRenown));
    }

    [Fact]
    public void ABadSkillFileIsRefused()
    {
        var files = ContentTests.Files();
        files["heroskills.json"] = "[ { \"id\": \"x\", \"hero\": \"knight\", \"level\": 2, \"kind\": \"dread\", \"amount\": 5, \"name\": \"X\" } ]";
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("not a hero", e.Message);
        files["heroskills.json"] = "[ { \"id\": \"x\", \"hero\": \"marshal\", \"level\": 2, \"kind\": \"dread\", \"amount\": 5, \"name\": \"X\" } ]";
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("one skill at level 2", e.Message);
        files["heroskills.json"] = "[ { \"id\": \"x\", \"hero\": \"marshal\", \"level\": 2, \"kind\": \"dread\", \"percent\": 5, \"name\": \"X\" } ]";
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("\"percent\" is not for a dread skill", e.Message);
    }

    [Fact]
    public void HeroesEarnRenownByFightingAndRiseInLevel()
    {
        var sim = Flat();
        int hero = Spawn(sim, Me, "marshal", 30, 30);
        int knight = Spawn(sim, Me, "knight", 30, 34);
        Assert.Equal(1, sim.Heroes.Level(I(sim, hero)));
        Assert.Equal(0, sim.Heroes.Level(I(sim, knight))); // not a hero
        Assert.Equal(150, sim.Heroes.NextLevelRenown(I(sim, hero)));
        int foe = Spawn(sim, Rival, "spearman", 31, 30);
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
        for (int t = 0; t < 40 * Tps && sim.Units.Exists(foe); t++) sim.Step();
        Assert.False(sim.Units.Exists(foe));
        int renown = sim.Units.Renown[I(sim, hero)];
        Assert.True(renown >= HeroSystem.RenownPerKill + 50, $"renown {renown}");

        sim.Heroes.Earn(I(sim, knight), 1000); // a knight earns none
        Assert.Equal(0, sim.Units.Renown[I(sim, knight)]);
        sim.Units.Morale[I(sim, hero)] = 10;
        sim.Heroes.Earn(I(sim, hero), 400);
        Assert.Equal(3, sim.Heroes.Level(I(sim, hero)));
        Assert.Equal(100, sim.Units.Morale[I(sim, hero)]); // it takes heart
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.HeroLevelled && e.Subject == hero && e.Detail == 3);
        Assert.Contains(sim.Heroes.Recent, l => l.Id == hero && l.Level == 3);
    }

    [Fact]
    public void ThePlayerPicksOneSkillALevelInOrder()
    {
        var sim = Flat();
        int hero = Spawn(sim, Me, "marshal", 30, 30);
        int i = I(sim, hero);
        Assert.Equal(0, sim.Heroes.PickLevel(i)); // level 1 picks nothing
        sim.Heroes.Earn(i, 400); // level 3: two picks wait
        Assert.Equal(2, sim.Heroes.PickLevel(i));
        Assert.Equal(new[] { "marshal_sweep", "marshal_banner" }, sim.Heroes.Choices(i).Select(s => s.Id));

        // Not yet a level 3 skill, not another hero's, not a rival's command.
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, "marshal_cry"));
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, "bowmaster_split"));
        sim.Schedule(sim.Tick, new LearnSkillCommand(Rival, hero, "marshal_sweep"));
        sim.Step();
        Assert.Null(sim.Heroes.LearnedAt(i, 2));

        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, "marshal_sweep"));
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, "marshal_banner")); // the level is taken: ignored
        sim.Step();
        i = I(sim, hero);
        Assert.Equal("marshal_sweep", sim.Heroes.LearnedAt(i, 2)!.Id);
        Assert.Equal(3, sim.Heroes.PickLevel(i));
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, hero, "marshal_stand"));
        sim.Step();
        Assert.Equal("marshal_stand", sim.Heroes.LearnedAt(I(sim, hero), 3)!.Id);
        Assert.Equal(0, sim.Heroes.PickLevel(I(sim, hero))); // level 4 is not reached yet
        Assert.Equal(2, sim.Heroes.SkillsLearned);
    }

    [Fact]
    public void StrikesCutIntoTheEnemiesBesideTheStruck()
    {
        int Hurt(bool skill)
        {
            var sim = Flat();
            int hero = skill ? Hero(sim, "marshal", 30, 30, "marshal_sweep") : Spawn(sim, Me, "marshal", 30, 30);
            int foe = Spawn(sim, Rival, "spearman", 31, 30);
            int a = Spawn(sim, Rival, "spearman", 32, 31), b = Spawn(sim, Rival, "spearman", 32, 29);
            foreach (int f in new[] { foe, a, b })
            {
                sim.Units.Hp[I(sim, f)] = 10_000;
                sim.Units.Stance[I(sim, f)] = UnitStance.Hold;
            }
            sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
            sim.Run(6 * Tps);
            return 20_000 - sim.Units.Hp[I(sim, a)] - sim.Units.Hp[I(sim, b)];
        }
        Assert.Equal(0, Hurt(skill: false));
        Assert.True(Hurt(skill: true) > 0);
    }

    [Fact]
    public void AFinisherKillsAnEnemyItLeavesLow()
    {
        var sim = Flat();
        int hero = Hero(sim, "marshal", 30, 30, "marshal_sweep", "marshal_cry", "marshal_execute");
        int foe = Spawn(sim, Rival, "spearman", 31, 30);
        sim.Units.Hp[I(sim, foe)] = 40; // a blow of 14 or so leaves it under a quarter of its 100
        sim.Units.Stance[I(sim, foe)] = UnitStance.Hold;
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
        for (int t = 0; t < 10 * Tps && sim.Units.Exists(foe); t++) sim.Step();
        Assert.False(sim.Units.Exists(foe));
        Assert.Equal(1, sim.Combat.FinishingBlows);
    }

    [Fact]
    public void LifestealHealsTheHeroAsItStrikes()
    {
        var sim = Flat();
        int hero = Hero(sim, "marshal", 30, 30, "marshal_sweep", "marshal_cry", "marshal_blood");
        sim.Units.Hp[I(sim, hero)] = 100;
        int foe = Spawn(sim, Rival, "spearman", 31, 30);
        sim.Units.Hp[I(sim, foe)] = 10_000;
        sim.Units.Stance[I(sim, foe)] = UnitStance.Hold;
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
        sim.Run(6 * Tps);
        Assert.True(sim.Units.Hp[I(sim, hero)] > 100);
        Assert.True(sim.Combat.HeroLifeDrunk > 0);
    }

    [Fact]
    public void ASecondWindComesOnceAndThenWaits()
    {
        var sim = Flat();
        int hero = Hero(sim, "marshal", 30, 30, "marshal_sweep", "marshal_stand");
        int max = sim.MaxHpOf(I(sim, hero));
        int foe = Spawn(sim, Rival, "spearman", 31, 30);
        sim.Units.Hp[I(sim, foe)] = 10_000;
        sim.Units.Hp[I(sim, hero)] = max / 4 + 3; // the next hit takes it under a quarter
        sim.Run(5 * Tps);
        Assert.Equal(1, sim.Combat.SecondWinds);
        Assert.True(sim.Units.Hp[I(sim, hero)] > max / 2);
        sim.Units.Hp[I(sim, hero)] = max / 4 + 3;
        sim.Run(5 * Tps);
        Assert.Equal(1, sim.Combat.SecondWinds); // not again for 90 seconds
    }

    [Fact]
    public void AWarcryLiftsTheHerosSideAndShakesTheEnemy()
    {
        var sim = Flat();
        int hero = Hero(sim, "marshal", 30, 30, "marshal_sweep", "marshal_cry");
        int friend = Spawn(sim, Me, "spearman", 26, 30);
        int other = Spawn(sim, Rival, "spearman", 34, 34);
        sim.Units.Stance[I(sim, other)] = UnitStance.Hold;
        sim.Units.Stance[I(sim, friend)] = UnitStance.Hold;
        int foe = Spawn(sim, Rival, "spearman", 31, 30);
        sim.Units.Hp[I(sim, foe)] = 5;
        sim.Units.Morale[I(sim, friend)] = 40;
        int before = sim.Units.Morale[I(sim, other)];
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
        for (int t = 0; t < 10 * Tps && sim.Units.Exists(foe); t++) sim.Step();
        Assert.False(sim.Units.Exists(foe));
        Assert.Equal(1, sim.Combat.Warcries);
        Assert.True(sim.Units.Morale[I(sim, friend)] >= 40 + 15 - 2, $"friend {sim.Units.Morale[I(sim, friend)]}");
        Assert.True(sim.Units.Morale[I(sim, other)] < before);
    }

    [Fact]
    public void DreadTakesMoraleWithEveryBlow()
    {
        int Morale(bool skill)
        {
            var sim = Flat();
            int hero = skill ? Hero(sim, "bowmaster", 30, 30, "bowmaster_split", "bowmaster_harrow") : Spawn(sim, Me, "bowmaster", 30, 30);
            int foe = Spawn(sim, Rival, "spearman", 36, 30);
            sim.Units.Hp[I(sim, foe)] = 10_000;
            sim.Units.Stance[I(sim, foe)] = UnitStance.Hold;
            sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foe));
            sim.Run(4 * Tps);
            return sim.Units.Morale[I(sim, foe)];
        }
        Assert.True(Morale(skill: true) < Morale(skill: false));
    }

    [Fact]
    public void AnAuraReachesFurtherAndGivesMore()
    {
        var sim = Flat();
        int plain = Spawn(sim, Me, "horselord", 10, 10);
        int rider = Spawn(sim, Me, "rider", 10, 25); // 15 blocks off: beyond the spur's 12
        sim.Step();
        Assert.Equal(0, sim.Combat.SpurOf(I(sim, rider)));
        int lord = I(sim, plain);
        sim.Heroes.Earn(lord, 150);
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, plain, "horselord_host"));
        sim.Run(2);
        Assert.Equal(25 * 140 / 100, sim.Combat.SpurOf(I(sim, rider)));
    }

    [Fact]
    public void TheGameCanPickForThePlayerWeighingTheFight()
    {
        var sim = Flat();
        int hero = Spawn(sim, Me, "marshal", 30, 30);
        sim.Heroes.Earn(I(sim, hero), 800);
        sim.Run(2 * Tps);
        Assert.Equal(2, sim.Heroes.PickLevel(I(sim, hero))); // the player picks: it waits
        // Hurt badly, it would rather live: at level 3 it takes the second wind over the warcry.
        sim.Units.Hp[I(sim, hero)] = 30;
        sim.Schedule(sim.Tick, new AutoSkillsCommand(Me, true));
        sim.Run(2 * Tps);
        int i = I(sim, hero);
        Assert.True(sim.Heroes.Auto(Me));
        Assert.Equal(0, sim.Heroes.PickLevel(i));
        Assert.Equal("marshal_stand", sim.Heroes.LearnedAt(i, 3)!.Id);
        Assert.Contains(sim.Heroes.LearnedAt(i, 4)!.Kind, new[] { HeroSkillKind.Lifesteal });

        // With enemies crowding round, a fresh hero takes the sweep.
        var sim2 = Flat();
        int h2 = Spawn(sim2, Me, "master_ninja", 30, 30);
        for (int k = 0; k < 5; k++) Spawn(sim2, Rival, "spearman", 34 + k, 34);
        Assert.Null(sim2.Heroes.AutoPick(I(sim2, h2))); // level 1: nothing to pick
        sim2.Heroes.Earn(I(sim2, h2), 150);
        Assert.Equal("ninja_whirl", sim2.Heroes.AutoPick(I(sim2, h2))!.Id);
    }

    [Fact]
    public void ComputerPlayersLetTheGamePick()
    {
        var sim = AiTests.WithStarts(96, (20, 48), (76, 48));
        var ai = new Rts.Sim.AI.AiPlayer(Rival, 1);
        ai.Think(sim, c => sim.Schedule(sim.Tick, c));
        sim.Step();
        Assert.True(sim.Heroes.Auto(Rival));
        Assert.False(sim.Heroes.Auto(Me));
    }

    [Fact]
    public void TheCommandsGoThroughTheCommandLog()
    {
        var log = new CommandLog { Seed = 1, SizeX = 64, SizeY = 16, SizeZ = 64, Ticks = 10 };
        log.Add(5, new LearnSkillCommand(0, 12, "marshal_sweep"));
        log.Add(6, new AutoSkillsCommand(1, true));
        string text = log.ToString();
        Assert.Contains("\n5 learn-skill 0 12 marshal_sweep\n", text);
        Assert.Contains("\n6 auto-skills 1 on\n", text);
        var copy = CommandLog.Parse(text);
        Assert.Equal(log.Commands, copy.Commands);
    }
}
