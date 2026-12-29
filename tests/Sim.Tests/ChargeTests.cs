using System;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Cavalry charges (see "Cavalry charges" in docs/rules.md, <c>CombatSystem.Charges.cs</c>): a rider's run and gallop,
/// the impact that knocks the struck down and bowls over those beside it, braced spears stopping it, riders picking
/// their charge and wheeling out of a melee to charge again.
/// </summary>
public class ChargeTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Us = 0, Them = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        return sim;
    }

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

    private static void Tough(Simulation sim, int id) => sim.Units.Hp[Index(sim, id)] = 100000;

    /// <summary>A rider that rides at a foe from far off gallops, and its first blow is a charge: harder, and the struck goes down.</summary>
    [Fact]
    public void ARunningRiderGallopsAndItsChargeKnocksTheStruckDown()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int foe = sim.SpawnUnit(Them, "archer", 50, 40);
        Tough(sim, foe);
        sim.Units.Combat[Index(sim, foe)] = CombatOrder.Auto;
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        int galloped = 0;
        RunUntil(sim, () =>
        {
            galloped = Math.Max(galloped, sim.Combat.GallopOf(Index(sim, rider)));
            return sim.Combat.ChargeImpacts > 0;
        }, 10 * Tps, "a charge");
        Assert.Equal(CombatSystem.GallopPercent, galloped);
        var impact = sim.Combat.Combos.Last(c => c.Kind == ComboKind.ChargeImpact);
        Assert.Equal((rider, foe), (impact.By, impact.Target));
        int f = Index(sim, foe);
        Assert.True(sim.Combat.IsDowned(f));
        Assert.True(sim.Units.Stunned[f] > 0);
        Assert.True(sim.Units.DownX[f] > 50); // thrown away from the rider, east
        Assert.True(sim.Units.Morale[f] < CombatSystem.MaxMorale);
        // The blow was the charge's: a plain rider blow is 12, the charge's 75% more before armour.
        var shot = sim.Combat.Shots.Last(s => s.Attacker == rider);
        Assert.True(shot.Damage > 12, $"charge dealt {shot.Damage}");
    }

    /// <summary>A boss takes a charge as an ordinary blow: no knock-down, nothing extra.</summary>
    [Fact]
    public void ABossShrugsOffACharge()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 50, 40);
        Tough(sim, giant);
        Tough(sim, rider);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, giant));
        RunUntil(sim, () => sim.Combat.Shots.Any(s => s.Attacker == rider), 10 * Tps, "a blow on the giant");
        Assert.Equal(0, sim.Combat.ChargeImpacts);
        Assert.False(sim.Combat.IsDowned(Index(sim, giant)));
    }

    /// <summary>A treant is a tree: a charge still lands with its weight, but it is neither knocked down nor shaken.</summary>
    [Fact]
    public void ATreantStandsFirmAgainstACharge()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int treant = sim.SpawnUnit(Them, "treant", 50, 40);
        Tough(sim, treant);
        Tough(sim, rider);
        int morale = sim.Units.Morale[Index(sim, treant)];
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, treant));
        RunUntil(sim, () => sim.Combat.ChargeImpacts > 0, 10 * Tps, "a charge on the treant");
        Assert.False(sim.Combat.IsDowned(Index(sim, treant)));
        Assert.Equal(morale, sim.Units.Morale[Index(sim, treant)]);
    }

    /// <summary>Without a run there is no charge: a rider that starts beside its foe just fights.</summary>
    [Fact]
    public void NoChargeWithoutARun()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 40, 40);
        int foe = sim.SpawnUnit(Them, "archer", 41, 40);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        for (int t = 0; t < 3 * Tps; t++) sim.Step();
        Assert.True(sim.Units.Hp[Index(sim, foe)] < 100000);
        Assert.Equal(0, sim.Combat.ChargeImpacts);
    }

    /// <summary>A charge bowls over the foes on foot beside the struck, up to two of them.</summary>
    [Fact]
    public void AChargeBowlsOverThoseBesideTheStruck()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int foe = sim.SpawnUnit(Them, "archer", 50, 40);
        int[] beside = { sim.SpawnUnit(Them, "archer", 50, 41), sim.SpawnUnit(Them, "archer", 51, 39), sim.SpawnUnit(Them, "archer", 51, 41) };
        Tough(sim, foe);
        foreach (int b in beside) Tough(sim, b);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        RunUntil(sim, () => sim.Combat.ChargeImpacts > 0, 10 * Tps, "a charge");
        var bowled = sim.Combat.Combos.Where(c => c.Kind == ComboKind.Trampled).ToList();
        Assert.Equal(CombatSystem.BowlMost, bowled.Count);
        Assert.All(bowled, c => Assert.Equal(foe, c.Partner));
        Assert.All(bowled, c => Assert.True(sim.Combat.IsDowned(Index(sim, c.Target))));
    }

    /// <summary>A charge into a standing spearman, or onto the hedge of spears beside its target, is stopped: no impact.</summary>
    [Fact]
    public void BracedSpearsStopTheCharge()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int foe = sim.SpawnUnit(Them, "archer", 50, 40);
        int spear = sim.SpawnUnit(Them, "spearman", 51, 41);
        Tough(sim, foe);
        Tough(sim, spear);
        Tough(sim, rider);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        sim.Schedule(0, new StanceCommand(Them, new[] { spear }, UnitStance.Hold));
        RunUntil(sim, () => sim.Combat.ChargesStopped > 0, 10 * Tps, "the charge stopped");
        Assert.Equal(0, sim.Combat.ChargeImpacts);
        Assert.False(sim.Combat.IsDowned(Index(sim, foe)));
    }

    /// <summary>Riders and other big foes keep their feet: the charge lands, but nobody goes down.</summary>
    [Fact]
    public void RidersKeepTheirFeet()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int foe = sim.SpawnUnit(Them, "rider", 50, 40);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        sim.Schedule(0, new StanceCommand(Them, new[] { foe }, UnitStance.Hold));
        RunUntil(sim, () => sim.Combat.ChargeImpacts > 0, 10 * Tps, "a charge");
        Assert.False(sim.Combat.IsDowned(Index(sim, foe)));
    }

    /// <summary>A rider fighting on its own picks an archer over a braced spearman just as near.</summary>
    [Fact]
    public void ARiderChargesAroundBracedSpears()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 40, 40);
        int spear = sim.SpawnUnit(Them, "spearman", 47, 37);
        int archer = sim.SpawnUnit(Them, "knight", 47, 47);
        sim.Schedule(0, new StanceCommand(Them, new[] { spear, archer }, UnitStance.Hold));
        RunUntil(sim, () => sim.Units.Target[Index(sim, rider)] != 0, 3 * Tps, "a target");
        Assert.Equal(archer, sim.Units.Target[Index(sim, rider)]);
    }

    /// <summary>Held in a melee after its blows, a rider fighting on its own wheels out, then comes back with a charge.</summary>
    [Fact]
    public void ARiderWheelsOutAndChargesAgain()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 40, 40);
        int foe = sim.SpawnUnit(Them, "knight", 42, 40);
        Tough(sim, rider);
        Tough(sim, foe);
        RunUntil(sim, () => sim.Combat.Wheels > 0, 15 * Tps, "a wheel");
        int r = Index(sim, rider);
        Assert.True(sim.Combat.IsWheeling(r));
        Assert.Equal(0, sim.Units.Target[r]);
        RunUntil(sim, () => sim.Combat.ChargeImpacts > 0, 15 * Tps, "the charge again");
    }

    /// <summary>On an attack order it stays in: it was sent at that foe.</summary>
    [Fact]
    public void NoWheelOnAnAttackOrder()
    {
        var sim = Flat();
        int rider = sim.SpawnUnit(Us, "rider", 40, 40);
        int foe = sim.SpawnUnit(Them, "knight", 42, 40);
        Tough(sim, rider);
        Tough(sim, foe);
        sim.Schedule(0, new AttackCommand(Us, new[] { rider }, foe));
        for (int t = 0; t < 10 * Tps; t++) sim.Step();
        Assert.Equal(0, sim.Combat.Wheels);
    }

    /// <summary>With charges off there is no gallop, no impact and no wheel.</summary>
    [Fact]
    public void ChargesOff()
    {
        var sim = Flat();
        sim.Combat.Charges = false;
        int rider = sim.SpawnUnit(Us, "rider", 30, 40);
        int foe = sim.SpawnUnit(Them, "knight", 50, 40);
        Tough(sim, rider);
        Tough(sim, foe);
        for (int t = 0; t < 15 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, sim.Combat.GallopOf(Index(sim, rider)));
        }
        Assert.Equal(0, sim.Combat.ChargeImpacts + sim.Combat.Wheels);
    }
}
