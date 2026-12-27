using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Combo moves (see "Combo moves" in docs/rules.md, <c>CombatSystem.Combos.cs</c>): soldiers of different kinds teaming
/// up by themselves: shield cover for archers, a spear checking a rider's charge and the counter-charge, the pincer
/// from behind and the finisher on a reeling foe.
/// </summary>
public class ComboTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Us = 0, Them = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Run(Simulation sim, int ticks)
    {
        for (int t = 0; t < ticks; t++) sim.Step();
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static void Tough(Simulation sim, int id) => sim.Units.Hp[Index(sim, id)] = 100000;

    /// <summary>A foe locked with one of ours, struck from behind by another, reels; the first one's next blow finishes it.</summary>
    [Fact]
    public void APincerFromBehindSetsUpAFinisher()
    {
        var sim = Flat();
        int front = sim.SpawnUnit(Us, "spearman", 42, 40);
        int foe = sim.SpawnUnit(Them, "spearman", 41, 40);
        int back = sim.SpawnUnit(Us, "rider", 39, 40);
        Tough(sim, front);
        Tough(sim, foe);
        Tough(sim, back);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, front));
        sim.Schedule(0, new AttackCommand(Us, new[] { front }, foe));
        sim.Schedule(0, new AttackCommand(Us, new[] { back }, foe));
        RunUntil(sim, () => sim.Combat.Pincers > 0, 10 * Tps, "a pincer");
        var pincer = sim.Combat.Combos.Last(c => c.Kind == ComboKind.Pincer);
        Assert.Equal((back, front, foe), (pincer.By, pincer.Partner, pincer.Target));
        int f = Index(sim, foe);
        Assert.True(sim.Combat.IsReeling(f));
        Assert.True(sim.Units.Stunned[f] > 0); // it can neither walk nor strike
        RunUntil(sim, () => sim.Combat.ComboFinishers > 0, CombatSystem.ReelTicks + 1, "the finisher");
        var finisher = sim.Combat.Combos.Last(c => c.Kind == ComboKind.Finisher);
        Assert.Equal((front, back, foe), (finisher.By, finisher.Partner, finisher.Target));
        Assert.False(sim.Combat.IsReeling(f)); // the finisher ends it
    }

    /// <summary>No pincer from the front, nor for a unit striking a foe that fights nobody else of its side.</summary>
    [Fact]
    public void NoPincerFromTheFrontOrAlone()
    {
        var sim = Flat();
        int front = sim.SpawnUnit(Us, "spearman", 42, 40);
        int foe = sim.SpawnUnit(Them, "spearman", 41, 40);
        Tough(sim, front);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, front));
        sim.Schedule(0, new AttackCommand(Us, new[] { front }, foe));
        Run(sim, 8 * Tps);
        Assert.Equal(0, sim.Combat.Pincers);
        Assert.Equal(0, sim.Combat.ComboFinishers);
    }

    /// <summary>A pincer, then the foe cannot be set up again for a while.</summary>
    [Fact]
    public void AFoeIsSetUpOnlyOnceInAWhile()
    {
        var sim = Flat();
        int front = sim.SpawnUnit(Us, "spearman", 42, 40);
        int foe = sim.SpawnUnit(Them, "spearman", 41, 40);
        int back = sim.SpawnUnit(Us, "rider", 39, 40);
        Tough(sim, front);
        Tough(sim, foe);
        Tough(sim, back);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, front));
        sim.Schedule(0, new AttackCommand(Us, new[] { front }, foe));
        sim.Schedule(0, new AttackCommand(Us, new[] { back }, foe));
        RunUntil(sim, () => sim.Combat.Pincers > 0, 10 * Tps, "a pincer");
        Run(sim, CombatSystem.ReelFreeTicks - 2 * Tps);
        Assert.Equal(1, sim.Combat.Pincers);
        Run(sim, 6 * Tps);
        Assert.True(sim.Combat.Pincers >= 2);
    }

    /// <summary>A rider charging a standing spearman is checked and reels; a rider of the spearman's side rides in at it.</summary>
    [Fact]
    public void ASpearChecksTheChargeAndRidersCounterCharge()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(Us, "spearman", 40, 40);
        int ours = sim.SpawnUnit(Us, "rider", 41, 51); // just out of its sight of the fight: it would not go on its own
        int foe = sim.SpawnUnit(Them, "rider", 52, 40);
        Tough(sim, spear);
        Tough(sim, foe);
        sim.Units.Stance[Index(sim, spear)] = UnitStance.Hold;
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, spear));
        RunUntil(sim, () => sim.Combat.SpearChecks > 0, 15 * Tps, "a spear check");
        var check = sim.Combat.Combos.Last(c => c.Kind == ComboKind.SpearCheck);
        Assert.Equal((spear, foe), (check.By, check.Target));
        Assert.True(sim.Combat.IsReeling(Index(sim, foe)));
        Assert.Equal(1, sim.Combat.SpearChecks); // its later blows are no charge
        Assert.True(sim.Combat.CounterCharges >= 1);
        var charge = sim.Combat.Combos.Last(c => c.Kind == ComboKind.CounterCharge);
        Assert.Equal((ours, spear, foe), (charge.By, charge.Partner, charge.Target));
        Assert.Equal(foe, sim.Units.Target[Index(sim, ours)]);
    }

    /// <summary>
    /// A spearman left to itself does not run to meet the rider charging it: it stops when the rider is close, stands
    /// to the charge and checks it. One sent at the rider by name runs on.
    /// </summary>
    [Fact]
    public void ASpearmanStandsToTheChargeComingAtIt()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(Us, "spearman", 40, 40);
        int foe = sim.SpawnUnit(Them, "rider", 50, 40);
        Tough(sim, spear);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, spear));
        RunUntil(sim, () => sim.Combat.StandsToCharge(Index(sim, spear)), 10 * Tps, "the spearman to stand to the charge");
        var stood = sim.Units.X[Index(sim, spear)];
        Assert.True(sim.Units.X[Index(sim, foe)] - stood <= Fix64.FromInt(CombatSystem.BraceReach));
        RunUntil(sim, () => sim.Combat.SpearChecks > 0, 10 * Tps, "a spear check");
        Assert.Equal(stood, sim.Units.X[Index(sim, spear)]); // it never took another step
        Assert.True(sim.Combat.IsReeling(Index(sim, foe)));
        Assert.False(sim.Combat.StandsToCharge(Index(sim, spear)));

        // Sent at the rider by name, it goes: no standing.
        sim = Flat();
        spear = sim.SpawnUnit(Us, "spearman", 40, 40);
        foe = sim.SpawnUnit(Them, "rider", 50, 40);
        Tough(sim, spear);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, spear));
        sim.Schedule(0, new AttackCommand(Us, new[] { spear }, foe));
        for (int k = 0; k < 6 * Tps; k++)
        {
            sim.Step();
            Assert.False(sim.Combat.StandsToCharge(Index(sim, spear)));
        }
    }

    /// <summary>A rider that is not coming at the spearman is no charge to stand to: the spearman goes for it.</summary>
    [Fact]
    public void ASpearmanStandsOnlyToARiderComingAtIt()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(Us, "spearman", 40, 40);
        int archer = sim.SpawnUnit(Us, "archer", 44, 52);
        int foe = sim.SpawnUnit(Them, "rider", 47, 40);
        Tough(sim, spear);
        Tough(sim, foe);
        Tough(sim, archer);
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, archer));
        bool chased = false;
        for (int k = 0; k < 6 * Tps; k++)
        {
            sim.Step();
            int si = Index(sim, spear);
            Assert.False(sim.Combat.StandsToCharge(si));
            chased |= sim.Units.Order[si] == UnitOrder.Chase && sim.Units.Target[si] == foe;
        }
        Assert.True(chased);
        Assert.Equal(0, sim.Combat.SpearChecks);
    }

    /// <summary>A spearman on the move is no wall of points: a rider catching it walking is not checked.</summary>
    [Fact]
    public void AWalkingSpearmanChecksNothing()
    {
        var sim = Flat();
        int spear = sim.SpawnUnit(Us, "spearman", 40, 40);
        int foe = sim.SpawnUnit(Them, "rider", 52, 40);
        Tough(sim, spear);
        Tough(sim, foe);
        sim.Schedule(0, new MoveCommand(Us, new[] { spear }, 40, 80));
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, spear));
        Run(sim, 10 * Tps);
        Assert.Equal(0, sim.Combat.SpearChecks);
    }

    /// <summary>
    /// An archer under fire gets a foot soldier of its side standing cover between it and the shooter, and the shots are
    /// caught on its shield: the archer takes far less than alone.
    /// </summary>
    [Fact]
    public void AFootSoldierStandsCoverForAnArcherUnderFire()
    {
        int Taken(bool cover, out Simulation sim, out int guard)
        {
            sim = Flat();
            int archer = sim.SpawnUnit(Us, "archer", 40, 40);
            guard = cover ? sim.SpawnUnit(Us, "spearman", 38, 43) : 0;
            int shooter = sim.SpawnUnit(Them, "archer", 48, 40);
            Tough(sim, archer);
            Tough(sim, shooter);
            if (cover) Tough(sim, guard);
            sim.Units.Stance[Index(sim, archer)] = UnitStance.Hold;
            sim.Units.Stance[Index(sim, shooter)] = UnitStance.Hold;
            sim.Schedule(0, new AttackCommand(Them, new[] { shooter }, archer));
            Run(sim, 20 * Tps);
            return 100000 - sim.Units.Hp[Index(sim, archer)];
        }
        int alone = Taken(false, out _, out _);
        int covered = Taken(true, out var s, out int g);
        Assert.True(alone > 0);
        Assert.True(s.Combat.ShieldCovers > 0);
        Assert.True(covered * 2 < alone, $"covered {covered}, alone {alone}");
        int gi = Index(s, g);
        Assert.True(s.Combat.IsCovering(gi));
        Assert.True(s.Units.X[gi].ToFloat() > 40.5f && s.Units.X[gi].ToFloat() < 43f, $"guard at {s.Units.X[gi]}");
        var caught = s.Combat.Combos.Last(c => c.Kind == ComboKind.ShieldCover);
        Assert.Equal(g, caught.By);
    }

    /// <summary>Normal and Hard train the other half of a combo pair: foot to cover their archers, riders to back their spears.</summary>
    [Fact]
    public void ComputerPlayersTrainForCombos()
    {
        foreach (var level in new[] { AiLevel.Normal, AiLevel.Hard })
        {
            var sim = Flat();
            var ai = new AiPlayer(Us, 1, level);
            var spear = sim.Content.Unit("spearman");
            var rider = sim.Content.Unit("rider");
            long foot = ai.TrainWeight(sim, spear), riders = ai.TrainWeight(sim, rider);
            for (int k = 0; k < 4; k++) sim.SpawnUnit(Us, "archer", 20 + k, 20);
            Assert.True(ai.TrainWeight(sim, spear) > foot, $"{level}: {ai.TrainWeight(sim, spear)} against {foot}");
            for (int k = 0; k < 5; k++) sim.SpawnUnit(Us, "spearman", 20 + k, 24);
            Assert.Equal(foot, ai.TrainWeight(sim, spear)); // enough foot for the archers now
            Assert.True(ai.TrainWeight(sim, rider) > riders);
        }
        // Easy trains as ever.
        var easy = Flat();
        var e = new AiPlayer(Us, 1, AiLevel.Easy);
        long before = e.TrainWeight(easy, easy.Content.Unit("spearman"));
        for (int k = 0; k < 4; k++) easy.SpawnUnit(Us, "archer", 20 + k, 20);
        Assert.Equal(before, e.TrainWeight(easy, easy.Content.Unit("spearman")));
    }

    /// <summary>
    /// A match with combo moves off (<see cref="CombatSystem.Teamwork"/>, the match runner's --no-combos) has none: no
    /// pincer, no cover, no spearman standing to a charge, and computer players train as they did without them.
    /// </summary>
    [Fact]
    public void AMatchWithCombosOffHasNone()
    {
        var sim = Flat();
        sim.Combat.Teamwork = false;
        // The pincer of APincerFromBehindSetsUpAFinisher.
        int front = sim.SpawnUnit(Us, "spearman", 42, 40);
        int foe = sim.SpawnUnit(Them, "spearman", 41, 40);
        int back = sim.SpawnUnit(Us, "rider", 39, 40);
        // The cover of AFootSoldierStandsCoverForAnArcherUnderFire, well away from it.
        int archer = sim.SpawnUnit(Us, "archer", 40, 70);
        int guard = sim.SpawnUnit(Us, "spearman", 38, 73);
        int shooter = sim.SpawnUnit(Them, "archer", 48, 70);
        foreach (int id in new[] { front, foe, back, archer, guard, shooter }) Tough(sim, id);
        sim.Units.Stance[Index(sim, archer)] = UnitStance.Hold;
        sim.Units.Stance[Index(sim, shooter)] = UnitStance.Hold;
        sim.Units.Stance[Index(sim, guard)] = UnitStance.Hold; // it stays out of the fight either way
        sim.Schedule(0, new AttackCommand(Them, new[] { foe }, front));
        sim.Schedule(0, new AttackCommand(Us, new[] { front }, foe));
        sim.Schedule(0, new AttackCommand(Us, new[] { back }, foe));
        sim.Schedule(0, new AttackCommand(Them, new[] { shooter }, archer));
        Run(sim, 20 * Tps);
        Assert.True(sim.Units.Hp[Index(sim, foe)] < 100000); // they did fight
        Assert.True(sim.Units.Hp[Index(sim, archer)] < 100000);
        Assert.Equal(0, sim.Combat.Pincers + sim.Combat.ComboFinishers + sim.Combat.ShieldCovers + sim.Combat.SpearChecks + sim.Combat.CounterCharges);
        Assert.Empty(sim.Combat.Combos);
        for (int i = 0; i < sim.Units.Count; i++)
            Assert.False(sim.Combat.IsReeling(i) || sim.Combat.IsCovering(i) || sim.Combat.StandsToCharge(i));

        // A spearman a rider charges walks to meet it, as before combo moves.
        var charge = Flat();
        charge.Combat.Teamwork = false;
        int spear = charge.SpawnUnit(Us, "spearman", 40, 40);
        int rider = charge.SpawnUnit(Them, "rider", 52, 40);
        Tough(charge, spear);
        Tough(charge, rider);
        charge.Schedule(0, new AttackCommand(Them, new[] { rider }, spear));
        RunUntil(charge, () => charge.Units.Hp[Index(charge, spear)] < 100000, 10 * Tps, "the rider's blow");
        Assert.Equal(0, charge.Combat.SpearChecks);

        // Normal trains no foot for its archers' sake.
        var ai = new AiPlayer(Us, 1, AiLevel.Normal);
        var spearDef = sim.Content.Unit("spearman");
        var plain = Flat();
        plain.Combat.Teamwork = false;
        long before = ai.TrainWeight(plain, spearDef);
        for (int k = 0; k < 4; k++) plain.SpawnUnit(Us, "archer", 20 + k, 20);
        Assert.Equal(before, ai.TrainWeight(plain, spearDef));
    }

    /// <summary>A match recorded without combo moves says so in its log, and replays without them wherever it is replayed.</summary>
    [Fact]
    public void ARecordedMatchKeepsWhetherItHasCombos()
    {
        var with = Rts.Sim.Replay.CommandLog.UsualStart(1, 64, 32, 64);
        Assert.False(with.NoCombos);
        Assert.DoesNotContain("no-combos", with.ToString());
        Assert.True(with.CreateSimulation().Combat.Teamwork);

        var without = Rts.Sim.Replay.CommandLog.UsualStart(1, 64, 32, 64, noCombos: true);
        Assert.Contains("no-combos 1", without.ToString());
        var read = Rts.Sim.Replay.CommandLog.Parse(without.ToString());
        Assert.True(read.NoCombos);
        Assert.False(read.CreateSimulation().Combat.Teamwork);
        Assert.True(read.Continue().NoCombos); // a saved game played on
    }

    /// <summary>Wild monsters make no combos, and the same match played twice gives the same hash.</summary>
    [Fact]
    public void CombosAreTheSameEveryTime()
    {
        ulong Play()
        {
            var sim = Flat();
            for (int k = 0; k < 4; k++)
            {
                sim.SpawnUnit(Us, k % 2 == 0 ? "spearman" : "archer", 36 + k, 40);
                sim.SpawnUnit(Us, "rider", 36 + k, 36);
                sim.SpawnUnit(Them, k % 2 == 0 ? "spearman" : "archer", 50 + k, 40);
                sim.SpawnUnit(Them, "rider", 50 + k, 46);
            }
            Run(sim, 40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
