using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;
using Xunit.Abstractions;

namespace Rts.Sim.Tests;

/// <summary>
/// Hero tactics (see "Hero tactics" in docs/rules.md, <c>CombatSystem.HeroTactics.cs</c>): heroes size up enemy heroes and
/// bosses, finish the wounded, guard each other, pull out of a fight before they fall and go back once fit, as boldly as
/// their player sets them; direct orders win.
/// </summary>
public class HeroTacticsTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Me = 0, Rival = 1;

    private readonly ITestOutputHelper _out;


    public HeroTacticsTests(ITestOutputHelper output) => _out = output;

    private static Simulation Flat(int size = 64)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Me, "settlers");
        sim.SetFaction(Rival, "settlers");
        return sim;
    }

    private static void Steps(Simulation sim, int n)
    {
        for (int t = 0; t < n; t++) sim.Step();
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Wound(Simulation sim, int id, int percent)
    {
        int i = I(sim, id);
        sim.Units.Hp[i] = Math.Max(1, sim.MaxHpOf(i) * percent / 100);
    }

    private static void Bold(Simulation sim, int owner, int id, HeroBoldness b)
    {
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(owner, new[] { id }, b));
        sim.Step();
    }

    private static int Hold(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(owner, new[] { id }, UnitStance.Hold));
        return id;
    }

    /// <summary>The first enemy the hero goes for on its own: an enemy hero further off than a soldier.</summary>
    private static (int Target, int Soldier, int Hero) FirstPick(HeroBoldness boldness)
    {
        var sim = Flat();
        int marshal = sim.SpawnUnit(Me, "marshal", 20, 20, Stand);
        int soldier = Hold(sim, Rival, "spearman", 26, 20);
        int hero = Hold(sim, Rival, "breachmaster", 20, 30);
        Bold(sim, Me, marshal, boldness);
        for (int t = 0; t < 2 * Tps && sim.Units.Target[I(sim, marshal)] == 0; t++) sim.Step();
        return (sim.Units.Target[I(sim, marshal)], soldier, hero);
    }

    [Fact]
    public void AHeroGoesForAnEnemyHeroItBeats()
    {
        var (target, soldier, hero) = FirstPick(HeroBoldness.Steady);
        Assert.Equal(hero, target);
        // Without tactics it takes the nearer soldier, as any soldier would.
        (target, soldier, _) = FirstPick(HeroBoldness.Off);
        Assert.Equal(soldier, target);
    }

    /// <summary>The first enemy the hero picks with a wild stone giant (a boss) nearer than a rival's soldier.</summary>
    private static (int Target, int Soldier, int Giant) BossPick(HeroBoldness boldness, int knights, int giantHp = 100)
    {
        var sim = Flat();
        int marshal = sim.SpawnUnit(Me, "marshal", 20, 20, Stand);
        for (int k = 0; k < knights; k++)
        {
            int id = sim.SpawnUnit(Me, "knight", 17 + k % 4, 17 + k / 4, Stand);
            sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { id }, UnitStance.Hold));
        }
        int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 25, 20, Stand);
        Wound(sim, giant, giantHp);
        int soldier = Hold(sim, Rival, "spearman", 20, 29);
        Bold(sim, Me, marshal, boldness);
        for (int t = 0; t < 2 * Tps && sim.Units.Target[I(sim, marshal)] == 0; t++) sim.Step();
        return (sim.Units.Target[I(sim, marshal)], soldier, giant);
    }

    [Fact]
    public void AHeroLeavesABossItCannotBeatToTheOthers()
    {
        var (target, soldier, giant) = BossPick(HeroBoldness.Steady, 0);
        Assert.Equal(soldier, target);
        (target, _, giant) = BossPick(HeroBoldness.Off, 0);
        Assert.Equal(giant, target);
    }

    [Fact]
    public void WithItsSideRoundItAHeroGoesInForTheKillOnAWoundedBoss()
    {
        var (target, _, giant) = BossPick(HeroBoldness.Bold, 12, giantHp: 25);
        Assert.Equal(giant, target);
        // Whole, the giant is still too much for them.
        var (whole, soldier, _) = BossPick(HeroBoldness.Bold, 12);
        Assert.Equal(soldier, whole);
        // A cautious one wants the odds well in its favour.
        var (cautious, spearman, _) = BossPick(HeroBoldness.Cautious, 2, giantHp: 25);
        Assert.Equal(spearman, cautious);
    }

    [Fact]
    public void AHeroWithAFinisherGoesForTheWounded()
    {
        var sim = Flat();
        int marshal = sim.SpawnUnit(Me, "marshal", 20, 20, Stand);
        sim.Heroes.Earn(I(sim, marshal), HeroSystem.LevelRenown[^1]);
        var fin = sim.Content.HeroSkills.First(s => s.Kind == Content.HeroSkillKind.Finisher && s.Hero.Id == "marshal");
        sim.Schedule(sim.Tick, new LearnSkillCommand(Me, marshal, sim.Content.SkillsAt(sim.Content.Unit("marshal"), 2).First().Id));
        sim.Step();
        // Learn levels in order until the finisher is learned.
        for (int level = 3; level <= fin.Level; level++)
        {
            sim.Schedule(sim.Tick, new LearnSkillCommand(Me, marshal, sim.Content.SkillsAt(sim.Content.Unit("marshal"), level)
                .First(s => level == fin.Level ? s == fin : true).Id));
            sim.Step();
        }
        Assert.NotNull(sim.Heroes.Skill(I(sim, marshal), Content.HeroSkillKind.Finisher));
        int near = Hold(sim, Rival, "spearman", 26, 20);
        int hurt = Hold(sim, Rival, "spearman", 20, 29);
        Wound(sim, hurt, fin.Percent / 2);
        for (int t = 0; t < 2 * Tps && sim.Units.Target[I(sim, marshal)] == 0; t++) sim.Step();
        Assert.Equal(hurt, sim.Units.Target[I(sim, marshal)]);
    }

    /// <summary>My Marshal fighting three rival knights (no faster than it), wounded to the percent; my town hall 30 columns off.</summary>
    private static (Simulation Sim, int Hero, int[] Foes) Hurt(HeroBoldness boldness, int percent, bool hall = true)
    {
        var sim = Flat(80);
        if (hall) sim.Economy.PlaceFinished(Me, sim.Content.Building("town_hall"), 6, 50);
        int marshal = sim.SpawnUnit(Me, "marshal", 40, 20, Stand);
        var foes = new[] { Hold(sim, Rival, "knight", 41, 20), Hold(sim, Rival, "knight", 41, 21), Hold(sim, Rival, "knight", 39, 21) };
        Bold(sim, Me, marshal, boldness);
        Steps(sim, Tps);
        Wound(sim, marshal, percent);
        return (sim, marshal, foes);
    }

    [Fact]
    public void AHurtHeroPullsOutOfTheFightAndGoesBackOnceFit()
    {
        var (sim, hero, foes) = Hurt(HeroBoldness.Steady, 30);
        var u = sim.Units;
        Steps(sim, Tps);
        int i = I(sim, hero);
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Assert.NotEqual(0, u.Rejoin[i]);
        Assert.Equal(1, sim.Combat.HeroPullOuts);
        Steps(sim, 8 * Tps);
        i = I(sim, hero);
        Assert.True(u.Z[i] > Fix64.FromInt(30), "on its way home");
        // Healed, it goes back where it left the fight, fighting on the way.
        u.Hp[i] = sim.MaxHpOf(i);
        for (int t = 0; t < 40 * Tps && u.Rejoin[I(sim, hero)] != 0; t++) sim.Step();
        i = I(sim, hero);
        Assert.Equal(0, u.Rejoin[i]);
        Assert.Equal(1, sim.Combat.HeroRejoins);
        Assert.Equal(CombatOrder.AttackMove, u.Combat[i]);
        Assert.Equal(40, u.DestX[i]);
        Assert.Equal(20, u.DestZ[i]);
        _ = foes;
    }

    [Fact]
    public void ItDoesNotTurnItsBackOnAFasterEnemyWithNowhereToGo()
    {
        var sim = Flat(80);
        sim.Economy.PlaceFinished(Me, sim.Content.Building("town_hall"), 6, 50);
        int marshal = sim.SpawnUnit(Me, "marshal", 40, 20, Stand);
        Hold(sim, Rival, "spearman", 41, 20);
        Hold(sim, Rival, "spearman", 41, 21);
        Hold(sim, Rival, "spearman", 40, 21);
        Steps(sim, Tps);
        Wound(sim, marshal, 30);
        Steps(sim, Tps);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        // With its own soldiers round it, it pulls out behind them instead.
        for (int k = 0; k < 3; k++) sim.SpawnUnit(Me, "spearman", 38, 18 + k, Stand);
        Steps(sim, Tps);
        Assert.Equal(1, sim.Combat.HeroPullOuts);
        var u = sim.Units;
        Assert.Equal(UnitOrder.Move, u.Order[I(sim, marshal)]);
        Assert.True(u.OrderX[I(sim, marshal)] < 38, "behind its soldiers, away from the enemy");
    }

    [Fact]
    public void WithNoHallNearItStepsAwayFromTheEnemy()
    {
        var (sim, hero, foes) = Hurt(HeroBoldness.Steady, 30, hall: false);
        Steps(sim, Tps);
        var u = sim.Units;
        int i = I(sim, hero);
        Assert.Equal(UnitOrder.Move, u.Order[i]);
        Steps(sim, 4 * Tps);
        i = I(sim, hero);
        int f = I(sim, foes[0]);
        Fix64 dx = u.X[i] - u.X[f], dz = u.Z[i] - u.Z[f];
        Assert.True(dx * dx + dz * dz > Fix64.FromInt(36), "out of the fight");
    }

    [Fact]
    public void BoldnessSetsHowHurtAHeroGetsBeforeItPullsOut()
    {
        // At 46%: a cautious hero pulls out, a steady one fights on.
        var (sim, hero, _) = Hurt(HeroBoldness.Cautious, 46);
        Steps(sim, CombatSystem.TacticsTicks + 1);
        Assert.Equal(1, sim.Combat.HeroPullOuts);
        (sim, hero, _) = Hurt(HeroBoldness.Steady, 46);
        Steps(sim, CombatSystem.TacticsTicks + 1);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        // At 30%: a bold hero still fights on; with tactics off it fights to the end.
        (sim, hero, _) = Hurt(HeroBoldness.Bold, 30);
        Steps(sim, CombatSystem.TacticsTicks + 1);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        (sim, hero, _) = Hurt(HeroBoldness.Off, 25);
        Steps(sim, CombatSystem.TacticsTicks + 1);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        Assert.Equal(0, sim.Units.Rejoin[I(sim, hero)]);
        // The marks themselves, which armies and patching up read too.
        Assert.Equal(50, CombatSystem.PullOutPercent(HeroBoldness.Cautious));
        Assert.Equal(CombatSystem.RetreatPercent, CombatSystem.PullOutPercent(HeroBoldness.Steady));
        Assert.Equal(20, CombatSystem.PullOutPercent(HeroBoldness.Bold));
    }

    [Fact]
    public void DirectOrdersWin()
    {
        // Told to attack, it attacks however hurt.
        var (sim, hero, foes) = Hurt(HeroBoldness.Cautious, 30);
        sim.Schedule(sim.Tick, new AttackCommand(Me, new[] { hero }, foes[0]));
        Steps(sim, 2 * Tps);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        // Told to hold its ground, it holds.
        (sim, hero, _) = Hurt(HeroBoldness.Cautious, 30);
        sim.Schedule(sim.Tick, new StanceCommand(Me, new[] { hero }, UnitStance.Hold));
        Steps(sim, 2 * Tps);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        // Pulled out, then sent elsewhere: it does not go back on its own.
        (sim, hero, _) = Hurt(HeroBoldness.Steady, 30);
        Steps(sim, Tps);
        Assert.NotEqual(0, sim.Units.Rejoin[I(sim, hero)]);
        sim.Schedule(sim.Tick, new MoveCommand(Me, new[] { hero }, 70, 70, Stand));
        sim.Step();
        Assert.Equal(0, sim.Units.Rejoin[I(sim, hero)]);
    }

    [Fact]
    public void AnArmysHeroIsSentHomeAtItsOwnMark()
    {
        var (sim, hero, _) = Hurt(HeroBoldness.Bold, 25);
        Assert.False(sim.Combat.Hurt(I(sim, hero)));
        (sim, hero, _) = Hurt(HeroBoldness.Cautious, 45);
        Assert.True(sim.Combat.Hurt(I(sim, hero)));
        // A soldier keeps the usual mark, whatever it is set to.
        int man = sim.SpawnUnit(Me, "spearman", 60, 60, Stand);
        Bold(sim, Me, man, HeroBoldness.Cautious);
        Wound(sim, man, 45);
        Assert.False(sim.Combat.Hurt(I(sim, man)));
    }

    [Fact]
    public void TheCommandGoesThroughTheCommandLog()
    {
        var log = new CommandLog { Seed = 1, SizeX = 64, SizeY = 16, SizeZ = 64, Ticks = 10 };
        log.Add(5, new HeroBoldnessCommand(0, new[] { 12, 14 }, HeroBoldness.Cautious));
        string text = log.ToString();
        Assert.Contains("\n5 hero-boldness 0 cautious 12,14\n", text);
        Assert.Equal(log.Commands, CommandLog.Parse(text).Commands);
    }

    /// <summary>
    /// Holding a town: my Marshal and four spearmen by my town hall against waves of a rival's spearmen (one more each
    /// wave, the last led by the rival's Marshal, whose hero fights as any soldier), every 30 seconds, two spearmen
    /// joining mine at each. Returns whether my Marshal lived, the renown it earned and how many rival units fell.
    /// </summary>
    public static (bool Lived, int Renown, int Killed) Waves(HeroBoldness boldness, int seed, int waves = 6)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.Prisoners.Enabled = false; // the heroes' tactics alone: broken rivals giving up by the town hall and freed by the next wave would muddy the count
        sim.SetFaction(Me, "settlers");
        sim.SetFaction(Rival, "settlers");
        sim.Economy.PlaceFinished(Me, sim.Content.Building("town_hall"), 14, 40);
        int marshal = sim.SpawnUnit(Me, "marshal", 30 + seed % 3, 44, Stand);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(Me, "spearman", 29 + k % 2, 42 + k / 2 * 4 + seed % 2, Stand);
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(Me, new[] { marshal }, boldness));
        var theirs = new System.Collections.Generic.List<int>();
        for (int w = 0; w < waves; w++)
        {
            var wave = Enumerable.Range(0, 3 + w).Select(k => sim.SpawnUnit(Rival, "spearman", 80 + k % 3, 40 + k / 3 * 2 + (seed + w) % 5, Stand)).ToList();
            if (w == waves - 1)
            {
                int hero = sim.SpawnUnit(Rival, "marshal", 84, 44, Stand);
                sim.Schedule(sim.Tick, new HeroBoldnessCommand(Rival, new[] { hero }, HeroBoldness.Off));
                wave.Add(hero);
            }
            theirs.AddRange(wave);
            sim.Schedule(sim.Tick, new AttackMoveCommand(Rival, wave.ToArray(), 17, 43));
            if (w > 0) for (int k = 0; k < 2; k++) sim.SpawnUnit(Me, "spearman", 22, 42 + k * 2, Stand);
            Steps(sim, 30 * Tps);
        }
        Steps(sim, 30 * Tps);
        int i = I(sim, marshal);
        return (i >= 0, i >= 0 ? sim.Units.Renown[i] : -1, theirs.Count(id => I(sim, id) < 0));
    }

    [Fact]
    public void HeroesWithTacticsDoBetterThanWithout()
    {
        int seeds = 6;
        int livedOn = 0, livedOff = 0, killedOn = 0, killedOff = 0;
        for (int s = 0; s < seeds; s++)
        {
            var on = Waves(HeroBoldness.Steady, s);
            var off = Waves(HeroBoldness.Off, s);
            livedOn += on.Lived ? 1 : 0;
            livedOff += off.Lived ? 1 : 0;
            killedOn += on.Killed;
            killedOff += off.Killed;
        }
        _out.WriteLine($"tactics on:  marshal lived {livedOn}/{seeds}, rivals killed {killedOn}");
        _out.WriteLine($"tactics off: marshal lived {livedOff}/{seeds}, rivals killed {killedOff}");
        Assert.True(livedOn > livedOff, $"on {livedOn} off {livedOff}");
        // It is out of the fight for a while, but its side still kills about as many.
        Assert.True(killedOn * 100 >= killedOff * 90, $"on {killedOn} off {killedOff}");
    }
}
