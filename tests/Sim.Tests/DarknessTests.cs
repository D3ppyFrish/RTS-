using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's Blinding dark (see "Clan Kage" in docs/rules.md, <c>Units/CombatSystem.Darkness.cs</c>): a shadow caster
/// casts a pall of darkness on a spot near it, in which the clan's enemies see and fight nothing further than right
/// beside them, and which counts as shadow.
/// </summary>
public class DarknessTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 96, bool fog = false, bool learn = true, int? dayStart = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = fog;
        if (dayStart is { } start)
        {
            sim.DayNight = true;
            sim.DayStart = start;
        }
        sim.SetFaction(0, "kage");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("kage_darkness"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void BlindingDarkIsClanKagesTechForTheirShadowCasters()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("kage_darkness");
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains("kage_shadow_step", tech.Requires.Select(r => r.Id));
        Assert.Equal(new[] { "shadow_caster" }, tech.Effects.Where(e => e.Type == TechEffectType.Darkness).Select(e => e.Unit!.Id));
        var rules = content.Combat.Darkness;
        Assert.Equal((10, 4, 2, 12 * Tps, 2, 20, 60 * Tps),
            (rules.Range, rules.Radius, rules.Height, rules.Ticks, rules.Sight, rules.Mana, rules.WaitTicks));

        var sim = Flat(learn: false);
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int worker = sim.SpawnUnit(0, "kunoichi", 22, 20, Stand);
        Assert.False(sim.Combat.CanDarken(Index(sim, caster))); // not before the tech
        Assert.Equal(DarkResult.NoCaster, sim.Combat.CanCastDarkness(Index(sim, caster), 25, 20));
        Learn(sim, 0);
        Assert.True(sim.Combat.ReadyToDarken(Index(sim, caster)));
        Assert.False(sim.Combat.CanDarken(Index(sim, worker))); // only casters call down the dark
    }

    [Fact]
    public void ACasterCastsAPallOnASpotInRangeForMana()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Darkness;
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int c = Index(sim, caster);
        Assert.Equal(DarkResult.TooFar, sim.Combat.CanCastDarkness(c, 20 + rules.Range + 1, 20));
        Assert.Equal(DarkResult.Ok, sim.Combat.CanCastDarkness(c, 28, 24));
        int mana = sim.Economy.Player(0).Mana;
        sim.Schedule(0, new DarknessCommand(0, new[] { caster }, 40, 40)); // too far: nothing
        sim.Schedule(1, new DarknessCommand(0, new[] { caster }, 28, 24));
        sim.Run(2);
        Assert.Equal(1, sim.Combat.PallsCast);
        var pall = Assert.Single(sim.Combat.Palls);
        Assert.Equal((28, Stand, 24), (pall.X, pall.Y, pall.Z));
        Assert.Equal(mana - rules.Mana, sim.Economy.Player(0).Mana);
        Assert.True(sim.Combat.InDarkness(28 + rules.Radius, Stand, 24));
        Assert.False(sim.Combat.InDarkness(28 + rules.Radius + 1, Stand, 24));
        Assert.False(sim.Combat.InDarkness(28, Stand + rules.Height + 1, 24));

        // The caster waits before the next; the pall lifts in time.
        Assert.Equal(DarkResult.NotReady, sim.Combat.CanCastDarkness(c, 28, 24));
        sim.Run(rules.Ticks);
        Assert.Empty(sim.Combat.Palls);
        sim.Run(rules.WaitTicks);
        Assert.True(sim.Combat.ReadyToDarken(Index(sim, caster)));
        sim.Economy.Player(0).Mana = rules.Mana - 1;
        Assert.Equal(DarkResult.NoMana, sim.Combat.CanCastDarkness(Index(sim, caster), 28, 24));
    }

    [Fact]
    public void OfManyCastersOnlyTheNearestReadyOneCasts()
    {
        var sim = Flat();
        int far = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int near = sim.SpawnUnit(0, "shadow_caster", 24, 20, Stand);
        sim.Schedule(0, new DarknessCommand(0, new[] { far, near }, 27, 20));
        sim.Run(1);
        Assert.Equal(1, sim.Combat.PallsCast);
        Assert.True(sim.Combat.ReadyToDarken(Index(sim, far)));
        Assert.False(sim.Combat.ReadyToDarken(Index(sim, near)));
    }

    /// <summary>An enemy archer 6 columns from a worker of the clan, with a pall cast on the archer or not.</summary>
    private static (Simulation Sim, int Archer, int Worker, int Caster) Archers(bool dark, bool fog = false)
    {
        var sim = Flat(fog: fog);
        int caster = sim.SpawnUnit(0, "shadow_caster", 30, 40, Stand);
        int worker = sim.SpawnUnit(0, "worker", 36, 30, Stand);
        int archer = sim.SpawnUnit(1, "archer", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { worker, caster }, UnitStance.Hold));
        if (dark) sim.Schedule(0, new DarknessCommand(0, new[] { caster }, 30, 30));
        return (sim, archer, worker, caster);
    }

    [Fact]
    public void ABlindedArcherCannotShootOutOfTheDark()
    {
        var (lit, litArcher, _, _) = Archers(dark: false);
        lit.Run(Tps);
        Assert.NotEqual(0, lit.Units.Target[Index(lit, litArcher)]); // in the open it shoots her

        var (sim, archer, worker, caster) = Archers(dark: true);
        sim.Run(Tps);
        int a = Index(sim, archer);
        Assert.True(sim.Combat.Blinded(a));
        Assert.Equal(0, sim.Units.Target[a]);
        int hp = sim.Units.Hp[Index(sim, worker)];
        sim.Run(5 * Tps);
        Assert.Equal(0, sim.Units.Target[Index(sim, archer)]);
        Assert.Equal(hp, sim.Units.Hp[Index(sim, worker)]);

        // Once the dark lifts it sees the worker again.
        sim.Run(sim.Content.Combat.Darkness.Ticks - 6 * Tps + Tps);
        Assert.False(sim.Combat.Blinded(Index(sim, archer)));
        Assert.NotEqual(0, sim.Units.Target[Index(sim, archer)]);
    }

    [Fact]
    public void ABlindedUnitStillFightsWhatIsRightBesideIt()
    {
        var sim = Flat();
        int caster = sim.SpawnUnit(0, "shadow_caster", 30, 36, Stand);
        int worker = sim.SpawnUnit(0, "worker", 31, 30, Stand);
        int spearman = sim.SpawnUnit(1, "spearman", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { caster }, UnitStance.Hold));
        sim.Schedule(0, new DarknessCommand(0, new[] { caster }, 30, 30));
        sim.Run(Tps);
        int s = Index(sim, spearman);
        Assert.True(sim.Combat.Blinded(s));
        Assert.Equal(worker, sim.Units.Target[s]);
    }

    [Fact]
    public void AnOrderToAttackIsKeptForWhenTheDarkLifts()
    {
        var sim = Flat();
        int caster = sim.SpawnUnit(0, "shadow_caster", 30, 36, Stand);
        int worker = sim.SpawnUnit(0, "worker", 37, 30, Stand);
        int archer = sim.SpawnUnit(1, "archer", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { caster, worker }, UnitStance.Hold));
        sim.Schedule(0, new DarknessCommand(0, new[] { caster }, 30, 30));
        sim.Schedule(1, new AttackCommand(1, new[] { archer }, worker));
        int hp0 = sim.Units.Hp[Index(sim, worker)];
        sim.Run(4 * Tps);
        Assert.Equal(hp0, sim.Units.Hp[Index(sim, worker)]); // it cannot see the worker to shoot
        Assert.Equal(worker, sim.Units.Target[Index(sim, archer)]); // but keeps the order
        sim.Run(sim.Content.Combat.Darkness.Ticks);
        Assert.True(sim.Units.Hp[Index(sim, worker)] < hp0);
    }

    [Fact]
    public void ABlindedUnitSeesNoFurtherThroughTheFog()
    {
        var (lit, _, litWorker, _) = Archers(dark: false, fog: true);
        lit.Run(Tps);
        Assert.True(lit.Vision.SeesUnit(1, Index(lit, litWorker)));
        var (sim, _, worker, _) = Archers(dark: true, fog: true);
        sim.Run(Tps);
        Assert.False(sim.Vision.SeesUnit(1, Index(sim, worker)));
    }

    [Fact]
    public void ThePallCountsAsShadow()
    {
        var sim = Flat(dayStart: 12 * 60);
        var step = sim.Content.Tech("kage_shadow_step");
        sim.Economy.Grant(0, step);
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int worker = sim.SpawnUnit(0, "kunoichi", 22, 20, Stand);
        int k = Index(sim, worker);
        Assert.Equal(CombatSystem.LightPercent, sim.Combat.ShadowPercent(k)); // noon, open ground
        Assert.Equal(StepResult.InTheLight, sim.Combat.CanShadowStep(Index(sim, caster), 60, 60));
        sim.Schedule(0, new DarknessCommand(0, new[] { caster }, 21, 20));
        sim.Run(1);
        Assert.Equal(100, sim.Combat.ShadowPercent(Index(sim, worker))); // the dark keeps the daylight off
        Assert.True(sim.Combat.InDarkness(22, Stand, 20));
        Assert.False(sim.Combat.Blinded(Index(sim, worker))); // the clan sees in its own dark
        Assert.Equal(StepResult.LitThere, sim.Combat.CanShadowStep(Index(sim, caster), 60, 60)); // it may step from it
    }

    [Fact]
    public void DarknessIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new DarknessCommand(1, new[] { 7, 9 }, 40, 55));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new DarknessCommand(1, new[] { 7, 9 }, 40, 55), back.Commands.Single().Command);
    }

    [Fact]
    public void TheSameDarkGivesTheSameHash()
    {
        ulong Play()
        {
            var (sim, _, _, _) = Archers(dark: true);
            sim.Run(3 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersCastDarknessOnBunchedRivalShooters()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.SetFaction(0, "kage");
            Learn(sim, 0);
            var hall = sim.Economy.TownHall(0)!;
            int caster = sim.SpawnUnit(0, "shadow_caster", hall.X + 30, hall.Z);
            for (int n = 0; n < 3; n++) sim.SpawnUnit(1, "archer", hall.X + 38, hall.Z - 1 + n);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<DarknessCommand>().Any(), 5 * Tps);
            var dark = log.OfType<DarknessCommand>().FirstOrDefault();
            Assert.True(dark != null, $"{level}: a pall cast");
            Assert.Equal(new[] { caster }, dark!.Units);
            Assert.True(Math.Abs(dark.X - (hall.X + 38)) <= 1, $"{level}: on the archers");
            Assert.True(ai.PallsCast >= 1);
        }
    }
}
