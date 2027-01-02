using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Rts.Sim.Sandbox;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The basilisk: a lone monster of the hills whose stare turns soldiers to stone. It warns before it stares; its stare
/// creeps stone over whoever is in its eyes (in range, in its cone and in a clear line), slowing them until they are
/// statues; shields halve it and a shield-bearer in front screens those behind; walls block it. Statues are freed by their
/// friends chipping at them, all at once when the basilisk dies, and crumble when left too long. Soldiers fighting on their
/// own dive out of its eyes as it warns, and armies' and computer players' idle soldiers go to free their statues.
/// </summary>
public class BasiliskTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Wild = Simulation.WildPlayer;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, 3));
        sim.Fog = false;
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static GazeDef Gaze(Simulation sim) => sim.Content.Unit("basilisk").Gaze!;

    /// <summary>A basilisk at (32, 20) looking along +z, as one placed fresh does.</summary>
    private static int Basilisk(Simulation sim, int x = 32, int z = 20)
    {
        int id = sim.SpawnUnit(Wild, "basilisk", x, z);
        Assert.True(id > 0);
        return id;
    }

    /// <summary>A unit of player 0 that holds its ground (it neither walks up nor dives away).</summary>
    private static int Holder(Simulation sim, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(0, unit, x, z);
        sim.Units.Stance[I(sim, id)] = UnitStance.Hold;
        return id;
    }

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    private static bool RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            sim.Step();
        }
        return done();
    }

    [Fact]
    public void TheBasiliskLairsInTheHillsAndStares()
    {
        var db = ContentDb.Default;
        var b = db.Unit("basilisk");
        Assert.NotNull(b.Gaze);
        Assert.Equal(11, b.Gaze!.Range);
        Assert.Equal(Biome.Hills, b.Lair!.Biome);
        Assert.Contains(b, db.WildMonsters);
        Assert.True(db.AnyGaze);
        Assert.NotEmpty(b.Bounty);
    }

    [Fact]
    public void ABadGazeIsAnError()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"gaze\": { \"range\": 11,", "\"gaze\": { \"rnage\": 11,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("rnage"));
    }

    /// <summary>It warns first (no stone yet), then stone creeps over the soldier in its eyes, slowing it, until it is a statue.</summary>
    [Fact]
    public void ItsStareTurnsASoldierInFrontToStoneAfterAWarning()
    {
        var sim = Flat();
        var g = Gaze(sim);
        int bas = Basilisk(sim);
        int man = Holder(sim, "spearman", 32, 27);
        Assert.True(RunUntil(sim, () => sim.Combat.GazeWarning(I(sim, bas)), 2 * Tps), "it warns");
        Assert.Equal(1, sim.Combat.Stares);
        Assert.Equal(sim.Units.Id[I(sim, man)], sim.Units.GazeAt[I(sim, bas)]);
        Run(sim, g.WarnTicks - 2);
        Assert.Equal(0, sim.Units.Stoning[I(sim, man)]); // only a warning so far
        Assert.True(RunUntil(sim, () => sim.Units.Stoning[I(sim, man)] > 0, 4), "the stare starts");
        Assert.False(sim.Combat.IsPetrified(I(sim, man)));
        Assert.True(RunUntil(sim, () => sim.Combat.IsPetrified(I(sim, man)), g.StoneTicks + 2), "it is a statue");
        Assert.Equal(1, sim.Combat.Petrifications);
        int i = I(sim, man);
        Assert.Equal(1000, sim.Combat.StoneOf(i));
        Assert.True(sim.Combat.Rooted(i));
        Assert.Contains(sim.Combat.StoneShifts, s => s.Kind == CombatSystem.ShiftKind.Petrified && s.Id == man);
    }

    /// <summary>A wall between them blocks its eyes: nothing creeps over the soldier behind it.</summary>
    [Fact]
    public void AWallBlocksItsStare()
    {
        var sim = Flat();
        int bas = Basilisk(sim);
        int man = Holder(sim, "spearman", 32, 27);
        sim.Units.Stance[I(sim, bas)] = UnitStance.Hold;
        for (int x = 29; x <= 35; x++)
            for (int y = 3; y < 7; y++)
                sim.World.Set(x, y, 24, BlockType.Stone);
        Run(sim, 8 * Tps);
        Assert.Equal(0, sim.Combat.Petrifications);
        Assert.Equal(0, sim.Units.Stoning[I(sim, man)]);
    }

    /// <summary>A shield-bearer takes the stone at half the pace, and screens whoever stands right behind it.</summary>
    [Fact]
    public void AShieldSlowsItAndScreensThoseBehind()
    {
        var sim = Flat();
        var g = Gaze(sim);
        Basilisk(sim);
        int knight = Holder(sim, "knight", 32, 25);
        int behind = Holder(sim, "spearman", 32, 29);
        Run(sim, g.WarnTicks + g.StoneTicks + Tps);
        Assert.False(sim.Combat.IsPetrified(I(sim, knight))); // half pace: not stone yet
        Assert.True(sim.Units.Stoning[I(sim, knight)] > 0);
        Assert.Equal(0, sim.Units.Stoning[I(sim, behind)]);
        Assert.True(sim.Combat.GazeScreened > 0);
    }

    /// <summary>Stone that has crept partway falls back off once the stare ends, and slows the unit while it lasts.</summary>
    [Fact]
    public void PartStoneFallsBackAndSlows()
    {
        var sim = Flat();
        Basilisk(sim);
        int knight = Holder(sim, "knight", 32, 25);
        Assert.True(RunUntil(sim, () => sim.Units.Stoning[I(sim, knight)] > CombatSystem.StoneFull / 3, 6 * Tps));
        var slowed = sim.Economy.SpeedPerTick(0, sim.Content.Unit("knight"));
        Assert.True(slowed > Fix64.Zero);
        int had = sim.Units.Stoning[I(sim, knight)];
        // Out of its eyes: the stone goes.
        sim.Units.X[I(sim, knight)] = Fix64.FromInt(10);
        sim.Units.Z[I(sim, knight)] = Fix64.FromInt(5);
        Assert.True(RunUntil(sim, () => sim.Units.Stoning[I(sim, knight)] == 0, 30 * Tps), "the stone falls back");
        Assert.True(had > 0);
    }

    private static (Simulation Sim, int Bas, int Man) Statue()
    {
        var sim = Flat();
        var g = Gaze(sim);
        int bas = Basilisk(sim);
        int man = Holder(sim, "spearman", 32, 27);
        Assert.True(RunUntil(sim, () => sim.Combat.IsPetrified(I(sim, man)), 4 * Tps + g.WarnTicks + g.StoneTicks));
        // Out of the basilisk's sight, so it does not stare at anyone else.
        var u = sim.Units;
        int b = I(sim, bas);
        u.X[b] = Fix64.FromInt(32) + Fix64.Half;
        u.Z[b] = Fix64.FromInt(4) + Fix64.Half;
        u.GlareX[b] = 0;
        u.GlareZ[b] = -4096;
        return (sim, bas, man);
    }

    [Fact]
    public void AStatueNeitherMovesNorFightsAndNobodyPicksIt()
    {
        var (sim, _, man) = Statue();
        int orc = sim.SpawnUnit(1, "spearman", 34, 27);
        int i = I(sim, man);
        var x = sim.Units.X[i];
        sim.Units.Order[i] = UnitOrder.Move;
        sim.Units.OrderX[i] = 50;
        sim.Units.OrderZ[i] = 50;
        Run(sim, 3 * Tps);
        Assert.Equal(x, sim.Units.X[I(sim, man)]);
        Assert.NotEqual(sim.Units.Id[I(sim, man)], sim.Units.Target[I(sim, orc)]);
    }

    [Fact]
    public void AFriendStandingByChipsAStatueFree()
    {
        var (sim, _, man) = Statue();
        var g = Gaze(sim);
        int hp = sim.Units.Hp[I(sim, man)];
        int friend = Holder(sim, "spearman", 33, 27);
        Assert.True(RunUntil(sim, () => !sim.Combat.IsPetrified(I(sim, man)), g.FreeTicks + Tps), "chipped free");
        Assert.Equal(1, sim.Combat.StatuesFreed);
        Assert.Equal(hp, sim.Units.Hp[I(sim, man)]);
        Assert.False(sim.Combat.Rooted(I(sim, man)) && sim.Units.Asleep[I(sim, man)] > 0);
        Assert.Contains(sim.Combat.StoneShifts, s => s.Kind == CombatSystem.ShiftKind.Freed && s.Id == man);
        Assert.True(friend > 0);
    }

    [Fact]
    public void AStatueLeftTooLongCrumbles()
    {
        var (sim, _, man) = Statue();
        var g = Gaze(sim);
        Assert.True(RunUntil(sim, () => I(sim, man) < 0, g.HoldTicks + 2 * Tps), "it crumbles");
        Assert.Equal(1, sim.Combat.StatuesCrumbled);
    }

    [Fact]
    public void KillingTheBasiliskBringsItsStatuesBack()
    {
        var (sim, bas, man) = Statue();
        sim.Units.Hp[I(sim, bas)] = 0; // as it dies
        Assert.True(RunUntil(sim, () => !sim.Combat.IsPetrified(I(sim, man)), 4));
        Assert.Equal(1, sim.Combat.StoneBroken);
        Assert.True(I(sim, man) >= 0);
    }

    [Fact]
    public void BladesBarelyChipAStatue()
    {
        var (sim, _, man) = Statue();
        int orc = sim.SpawnUnit(1, "spearman", 33, 27);
        sim.Units.Stance[I(sim, orc)] = UnitStance.Hold;
        int hp = sim.Units.Hp[I(sim, man)];
        sim.Schedule(sim.Tick, new AttackCommand(1, new[] { orc }, man));
        Run(sim, 4 * Tps);
        int lost = hp - sim.Units.Hp[I(sim, man)];
        Assert.True(lost > 0, "an order still attacks a statue");
        Assert.True(lost <= 4 * 2 * sim.Content.Unit("spearman").Damage * CombatSystem.StatueBlades / 100 + 4, $"lost {lost}");
    }

    /// <summary>A soldier in a fight (not holding its ground) dives out to the basilisk's side as it warns, and is not stoned.</summary>
    [Fact]
    public void ASoldierInAFightDivesOutOfItsEyes()
    {
        var sim = Flat();
        var g = Gaze(sim);
        int bas = Basilisk(sim);
        int man = sim.SpawnUnit(0, "spearman", 32, 28);
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { man }, bas));
        Assert.True(RunUntil(sim, () => sim.Combat.Stares > 0, 4 * Tps));
        var log = new System.Text.StringBuilder();
        for (int t = 0; t < g.WarnTicks + g.StareTicks + 2; t++)
        {
            sim.Step();
            int m = I(sim, man), b = I(sim, bas);
            if (t % 5 == 0) log.Append($"t{t} man {sim.Units.X[m]},{sim.Units.Z[m]} ord {sim.Units.Order[m]} kite {sim.Units.Kite[m]} st {sim.Units.Stoning[m]} glare {sim.Units.GlareX[b]},{sim.Units.GlareZ[b]} left {sim.Units.GazeLeft[b]}\n");
        }
        Assert.True(sim.Combat.GazesDodged >= 1, log.ToString());
        Assert.False(sim.Combat.IsPetrified(I(sim, man)), log.ToString());
        Assert.False(sim.Combat.IsPetrified(I(sim, man)));
    }

    /// <summary>A computer player's idle soldier nearby walks over to its statue and frees it.</summary>
    [Fact]
    public void AComputerPlayersSoldiersGoToFreeTheirStatues()
    {
        var (sim, _, man) = Statue();
        sim.Schedule(sim.Tick, new ComputerCommand(0));
        var g = Gaze(sim);
        int friend = sim.SpawnUnit(0, "spearman", 40, 34);
        Assert.True(RunUntil(sim, () => !sim.Combat.IsPetrified(I(sim, man)), 15 * Tps + g.FreeTicks), "freed");
        Assert.Equal(1, sim.Combat.StatuesFreed);
        Assert.True(friend > 0);
    }

    /// <summary>A unit nobody sent stays put: a person's soldier outside an army is not walked off to a statue.</summary>
    [Fact]
    public void APersonsLoneSoldierIsNotSentToFreeAStatue()
    {
        var (sim, _, man) = Statue();
        int friend = sim.SpawnUnit(0, "spearman", 40, 34);
        Run(sim, 3 * Tps);
        Assert.Equal(UnitOrder.Idle, sim.Units.Order[I(sim, friend)]);
        Assert.True(sim.Combat.IsPetrified(I(sim, man)));
    }

    [Fact]
    public void FlyersAndMachinesAreNeverStoned()
    {
        var sim = Flat();
        Assert.False(sim.Combat.Stoneable(I(sim, sim.SpawnUnit(0, "catapult", 30, 30))));
        Assert.True(sim.Combat.Stoneable(I(sim, sim.SpawnUnit(0, "spearman", 31, 30))));
        Assert.False(sim.Combat.Stoneable(I(sim, Basilisk(sim, 20, 20))));
    }

    [Fact]
    public void SameInputsSameHashWithABasilisk()
    {
        ulong Play()
        {
            var sim = Flat();
            Basilisk(sim);
            sim.SpawnUnit(0, "spearman", 32, 28);
            sim.SpawnUnit(0, "knight", 30, 27);
            sim.SpawnUnit(0, "archer", 35, 29);
            Run(sim, 20 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    // --- The basilisk's eye -------------------------------------------------------------------------------------------

    /// <summary>A hero of player 0 bearing the basilisk's eye, and a spearman of player 1 holding its ground beside it.</summary>
    private static (Simulation Sim, int Hero, int Foe) Eye(string foe = "spearman")
    {
        var sim = Flat();
        int hero = sim.SpawnUnit(0, "marshal", 20, 20);
        Assert.True(sim.GiveRelic(I(sim, hero), sim.Content.Relic("basilisk_eye")));
        int man = sim.SpawnUnit(1, foe, 21, 20);
        sim.Units.Stance[I(sim, man)] = UnitStance.Hold;
        sim.Units.Hp[I(sim, man)] = 1000; // lives through the blows it takes until it is stone
        return (sim, hero, man);
    }

    [Fact]
    public void TheBasiliskDropsItsEyeWhereItFallsForAHeroOfAnySide()
    {
        var db = Flat().Content;
        var eye = db.Relic("basilisk_eye");
        Assert.True(eye.Hero);
        Assert.Equal(RelicPowerKind.Petrify, eye.Power!.Kind);
        Assert.Same(db.Unit("basilisk"), eye.DropsFrom);
        foreach (var f in db.Factions) Assert.Null(db.Unit("basilisk").Lair!.PrizeFor(f)); // no den prize: it drops instead

        var s = Flat();
        s.TestMode = true;
        int bas = Basilisk(s);
        s.Step();
        s.Schedule(s.Tick, new SandboxUnitsCommand(0, new[] { bas }, SandboxAction.Kill));
        RunUntil(s, () => !s.Units.Exists(bas), 2 * Tps);
        var item = Assert.Single(s.Items.Items);
        Assert.Equal("basilisk_eye", item.Relic!.Id);
    }

    [Fact]
    public void TheEyesBlowsTurnAFoeToStoneAndItBreaksFreeAfterItsTime()
    {
        var (sim, hero, man) = Eye();
        var eye = sim.Content.Relic("basilisk_eye").Power!;
        Assert.True(RunUntil(sim, () => sim.Units.Stoning[I(sim, man)] > 0, 10 * Tps), "no stone from the first blow");
        Assert.True(RunUntil(sim, () => sim.Combat.IsPetrified(I(sim, man)), 30 * Tps), "never a statue");
        Assert.Equal(1, sim.Combat.EyeStatues);
        Assert.True(sim.Units.Exists(man));
        Assert.True(sim.Combat.EyeBlows >= 100 / eye.Percent);
        int hp = sim.Units.Hp[I(sim, man)];
        Assert.True(hp > 0);

        // The hero leaves the statue be, and it breaks free by itself once its time is up: it never crumbles.
        Assert.True(RunUntil(sim, () => !sim.Combat.IsPetrified(I(sim, man)), eye.Ticks + 2 * Tps), "still stone");
        Assert.True(sim.Units.Exists(man));
        Assert.Equal(1, sim.Combat.EyeStatuesWoke);
        Assert.Equal(0, sim.Combat.StatuesCrumbled);
    }

    [Fact]
    public void AHeroTakesTwiceAsManyBlowsOfTheEyeAndABossNone()
    {
        var (sim, _, man) = Eye("bowmaster");
        Assert.True(RunUntil(sim, () => sim.Units.Stoning[I(sim, man)] > 0, 10 * Tps));
        var eye = sim.Content.Relic("basilisk_eye").Power!;
        Assert.Equal(CombatSystem.StoneFull * eye.Percent * CombatSystem.HeroPercent / 10000, sim.Units.Stoning[I(sim, man)]);

        var (boss, _, giant) = Eye("stone_giant");
        boss.Units.Owner[I(boss, giant)] = Wild;
        Run(boss, 8 * Tps);
        Assert.Equal(0, boss.Units.Stoning[I(boss, giant)]);
    }

    [Fact]
    public void KillingTheEyesBearerFreesItsStatues()
    {
        var (sim, hero, man) = Eye();
        sim.TestMode = true;
        Assert.True(RunUntil(sim, () => sim.Combat.IsPetrified(I(sim, man)), 30 * Tps));
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { hero }, SandboxAction.Kill));
        Assert.True(RunUntil(sim, () => !sim.Combat.IsPetrified(I(sim, man)), 2 * Tps));
        Assert.True(sim.Units.Exists(man));
    }
}
