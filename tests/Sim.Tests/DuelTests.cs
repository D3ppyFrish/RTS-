using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Hero duels (see "Hero duels" in docs/rules.md, <c>CombatSystem.Duels.cs</c>): enemy heroes that meet in a fight call each
/// other out by their odds and boldness, fight one-on-one in a ring the soldiers leave clear, parry, and end with a finishing
/// move; the result moves both sides' morale.
/// </summary>
public class DuelTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Me = 0, Rival = 1;

    private static Simulation Flat(string rivalFaction = "settlers")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.DayNight = false;
        sim.SetFaction(Me, "settlers");
        sim.SetFaction(Rival, rivalFaction);
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Bold(Simulation sim, int owner, int id, HeroBoldness b)
    {
        sim.Schedule(sim.Tick, new HeroBoldnessCommand(owner, new[] { id }, b));
        sim.Step();
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int ticks)
    {
        for (int t = 0; t < ticks && !done(); t++) sim.Step();
    }

    /// <summary>A bold Marshal of ours and a steady one of the rival's, six columns apart.</summary>
    private static (Simulation Sim, int Mine, int Theirs) Marshals(HeroBoldness mine = HeroBoldness.Bold, Action<Simulation, int, int>? first = null)
    {
        var sim = Flat();
        int a = sim.SpawnUnit(Me, "marshal", 20, 30, Stand);
        int b = sim.SpawnUnit(Rival, "marshal", 26, 30, Stand);
        first?.Invoke(sim, a, b);
        Bold(sim, Me, a, mine);
        return (sim, a, b);
    }

    [Fact]
    public void ABoldHeroCallsOutAnEqualAndItIsTakenUp()
    {
        var (sim, a, b) = Marshals();
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        var d = Assert.Single(sim.Combat.Duels);
        Assert.Equal(a, d.A);
        Assert.Equal(b, d.B);
        Assert.True(sim.Combat.InDuel(I(sim, a)) && sim.Combat.InDuel(I(sim, b)));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DuelBegun && e.Player == Rival && e.Subject == b);
    }

    [Fact]
    public void ACautiousHeroDoesNotCallOutAnEqual()
    {
        var (sim, _, _) = Marshals(HeroBoldness.Cautious,
            (sim, _, b) => sim.Schedule(sim.Tick, new HeroBoldnessCommand(Rival, new[] { b }, HeroBoldness.Cautious)));
        sim.Run(3 * Tps);
        Assert.Equal(0, sim.Combat.DuelsFought);
        Assert.Equal(0, sim.Combat.DuelsRefused);
    }

    /// <summary>Two Steady heroes that are equals duel (issue #613: Steady needed a tenth more might, so near-equal champions never did).</summary>
    [Fact]
    public void TwoSteadyEqualsDuel()
    {
        var (sim, _, _) = Marshals(HeroBoldness.Steady);
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        Assert.Single(sim.Combat.Duels);
        Assert.Equal(0, sim.Combat.DuelsRefused);
    }

    [Fact]
    public void HeroesWithTacticsOffNeverDuel()
    {
        var (sim, _, _) = Marshals(first: (sim, _, b) => sim.Schedule(sim.Tick, new HeroBoldnessCommand(Rival, new[] { b }, HeroBoldness.Off)));
        sim.Run(3 * Tps);
        Assert.Equal(0, sim.Combat.DuelsFought + sim.Combat.DuelsRefused);
    }

    [Fact]
    public void AnOutmatchedHeroRefusesAndItsSideIsShamed()
    {
        var sim = Flat();
        int marshal = sim.SpawnUnit(Me, "marshal", 20, 30, Stand);
        int breach = sim.SpawnUnit(Rival, "breachmaster", 27, 30, Stand);
        // A rival soldier near, holding back, to feel the shame.
        int spear = sim.SpawnUnit(Rival, "spearman", 34, 34, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(Rival, new[] { spear }, UnitStance.Hold));
        RunUntil(sim, () => sim.Combat.DuelsRefused > 0, 3 * Tps);
        Assert.Equal(1, sim.Combat.DuelsRefused);
        Assert.Empty(sim.Combat.Duels);
        Assert.True(sim.Units.Morale[I(sim, spear)] <= CombatSystem.MaxMorale - CombatSystem.RefuseMorale);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DuelRefused && e.Player == Rival && e.Detail >= 10000);
        // Neither calls out again while resting.
        sim.Run(2 * Tps);
        Assert.Equal(1, sim.Combat.DuelsRefused);
        Assert.Equal(0, sim.Combat.DuelsFought);
    }

    [Fact]
    public void RangedHeroesDoNotDuel()
    {
        var sim = Flat();
        sim.SpawnUnit(Me, "marshal", 20, 30, Stand);
        sim.SpawnUnit(Rival, "bowmaster", 27, 30, Stand);
        sim.Run(3 * Tps);
        Assert.Equal(0, sim.Combat.DuelsFought + sim.Combat.DuelsRefused);
    }

    [Fact]
    public void AHurtHeroDoesNotCallOut()
    {
        var (sim, _, _) = Marshals(first: (sim, a, _) => sim.Units.Hp[I(sim, a)] = sim.MaxHpOf(I(sim, a)) / 4);
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.DuelsFought);
    }

    [Fact]
    public void TheDuelIsFoughtAloneToAFinishAndMovesBothSides()
    {
        var (sim, a, b) = Marshals();
        // Soldiers of both sides round them, fighting each other.
        var mine = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(Me, "spearman", 21 + k, 26, Stand)).ToArray();
        var theirs = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(Rival, "spearman", 21 + k, 34, Stand)).ToArray();
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        Assert.Single(sim.Combat.Duels);
        int renownBefore = sim.Units.Renown[I(sim, a)];
        bool outsider = false;
        for (int t = 0; t < CombatSystem.DuelTicks && sim.Combat.Duels.Count > 0; t++)
        {
            sim.Step();
            foreach (var s in sim.Combat.Shots)
                if (s.Tick == sim.Tick - 1 && (s.Target == a || s.Target == b) && s.Attacker != a && s.Attacker != b) outsider = true;
        }
        Assert.False(outsider, "nobody but the two struck either hero");
        Assert.Empty(sim.Combat.Duels);
        Assert.Equal(1, sim.Combat.DuelFalls);
        Assert.True(sim.Combat.Parries > 0);
        Assert.Equal(1, sim.Combat.DuelFinishers);
        var end = Assert.Single(sim.Combat.DuelEnds);
        Assert.Equal(DuelOutcome.Fell, end.Outcome);
        int w = I(sim, end.Winner);
        Assert.True(w >= 0 && sim.Units.Hp[w] > 0);
        Assert.Equal(CombatSystem.MaxMorale, sim.Units.Morale[w]);
        Assert.True(I(sim, end.Loser) < 0 || sim.Units.Hp[I(sim, end.Loser)] <= 0);
        if (end.Winner == a) Assert.True(sim.Units.Renown[I(sim, a)] >= renownBefore + CombatSystem.WinRenown);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DuelEnded && e.Subject == end.Winner && e.Detail / 10000 == 0);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.DuelEnded && e.Subject == end.Loser && e.Detail / 10000 == 1);
    }

    [Fact]
    public void SoldiersStepOutOfTheRing()
    {
        var (sim, a, b) = Marshals();
        int spear = sim.SpawnUnit(Me, "spearman", 23, 31, Stand);
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        Assert.Single(sim.Combat.Duels);
        RunUntil(sim, () => sim.Combat.RingClears > 0, Tps);
        Assert.True(sim.Combat.RingClears > 0);
        // Nobody but the duelists picks the duelists.
        for (int t = 0; t < 2 * Tps; t++)
        {
            sim.Step();
            int s = I(sim, spear);
            if (s >= 0) Assert.NotEqual(b, sim.Units.Target[s]);
        }
    }

    [Fact]
    public void APlayersMoveOrderYieldsTheDuel()
    {
        var (sim, a, b) = Marshals();
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        Assert.Single(sim.Combat.Duels);
        sim.Schedule(sim.Tick, new MoveCommand(Me, new[] { a }, 5, 30));
        sim.Step();
        Assert.Empty(sim.Combat.Duels);
        Assert.Equal(1, sim.Combat.DuelYields);
        var end = Assert.Single(sim.Combat.DuelEnds);
        Assert.Equal(b, end.Winner);
        Assert.Equal(a, end.Loser);
        Assert.Equal(UnitOrder.Move, sim.Units.Order[I(sim, a)]);
    }

    [Fact]
    public void AHurtDuelistDoesNotPullOutOfIt()
    {
        var (sim, a, b) = Marshals();
        RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
        sim.Units.Hp[I(sim, a)] = sim.MaxHpOf(I(sim, a)) / 4; // under its pull-out mark
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.HeroPullOuts);
        Assert.True(sim.Combat.Duels.Count == 1 || sim.Combat.DuelFalls == 1);
    }

    [Fact]
    public void AColossusBesideADuelLetsItsRingBe()
    {
        // The Marshal against a master ninja by the clan's shadow oni, with and without our iron colossus sweeping beside
        // them: its moves pass the two duelists by, so the duel goes the same way, ending on the same tick.
        (long End, int Winner) Duel(bool colossus)
        {
            var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
            sim.Fog = false;
            sim.DayNight = false;
            sim.SetFaction(Me, "settlers");
            sim.SetFaction(Rival, "kage");
            int a = sim.SpawnUnit(Me, "marshal", 40, 40, Stand);
            sim.SpawnUnit(Rival, "master_ninja", 46, 40, Stand);
            sim.SpawnUnit(Rival, "shadow_oni", 50, 46, Stand); // theirs, a little way off
            if (colossus) sim.SpawnUnit(Me, "iron_colossus", 38, 43, Stand);
            for (int k = 0; k < 6; k++) // the fight round them
            {
                sim.SpawnUnit(Me, "spearman", 36 + k, 34, Stand);
                sim.SpawnUnit(Rival, "spearman", 48 + k, 34, Stand);
            }
            Bold(sim, Me, a, HeroBoldness.Bold);
            RunUntil(sim, () => sim.Combat.Duels.Count > 0, 3 * Tps);
            Assert.Single(sim.Combat.Duels);
            RunUntil(sim, () => sim.Combat.Duels.Count == 0, 45 * Tps);
            var end = Assert.Single(sim.Combat.DuelEnds);
            return (end.Tick, end.Winner);
        }
        Assert.Equal(Duel(false), Duel(true));
    }

    [Fact]
    public void DuelsPlayTheSameEveryTime()
    {
        ulong Run()
        {
            var (sim, _, _) = Marshals();
            for (int k = 0; k < 3; k++)
            {
                sim.SpawnUnit(Me, "spearman", 18 + k, 26, Stand);
                sim.SpawnUnit(Rival, "spearman", 26 + k, 34, Stand);
            }
            sim.Run(20 * Tps);
            Assert.True(sim.Combat.DuelsFought > 0);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
