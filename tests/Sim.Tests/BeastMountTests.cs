using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Beast mounts, the Orcs' (see "Beast mounts" under "Monsters and taming" in docs/rules.md): each beast an Orc rides
/// gives its rider the beast's own strength. A wolf gives speed, a boar its charge (the tusker gores,
/// <see cref="UnitDef.Gore"/>, <c>CombatSystem.Gore.cs</c>) and a stone giant its hide of stone (the giant rider).
/// </summary>
public class BeastMountTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Orcs, "orcs");
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);
    private static string DefOf(Simulation sim, int id) => sim.Content.Units[sim.Units.Def[Index(sim, id)]].Id;

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void EachBeastGivesItsRiderItsOwnStrength()
    {
        var db = ContentDb.Default;
        var spearman = db.Unit("spearman");
        // The wolf: speed.
        Assert.Equal("wolf_rider", db.Unit("wolf").Ride!.Becomes.Id);
        Assert.True(db.Unit("wolf_rider").Speed > db.Unit("rider").Speed);
        // The boar: its charge.
        var boar = db.Unit("boar").Ride!;
        Assert.Equal((spearman, "tusker"), (boar.Rider, boar.Becomes.Id));
        var tusker = db.Unit("tusker");
        Assert.Equal(("orcs", UnitRole.Cavalry), (tusker.Faction!.Id, tusker.Role));
        Assert.Equal((Fix64.FromInt(6), 100, Tps), (tusker.Gore!.Run, tusker.Gore.Blow, tusker.Gore.DownTicks));
        Assert.Null(db.Unit("rider").Gore);
        Assert.Null(tusker.TrainedAt); // only ever ridden, never trained
        // The stone giant: its stone hide, harder than the giant's own.
        var giant = db.Unit("stone_giant");
        Assert.Equal((spearman, "giant_rider"), (giant.Ride!.Rider, giant.Ride.Becomes.Id));
        var rider = db.Unit("giant_rider");
        Assert.Equal(("orcs", UnitRole.HeavyInfantry), (rider.Faction!.Id, rider.Role));
        foreach (var part in new[] { BodyPart.Head, BodyPart.Torso, BodyPart.Arms, BodyPart.Legs })
            Assert.True(rider.ArmourOn(part) > giant.ArmourOn(part), $"{part}: rider {rider.ArmourOn(part)}, giant {giant.ArmourOn(part)}");
        // A tamed giant under a rider is no longer the pass's boss (issue #308): fewer hit points than the wild one.
        Assert.True(rider.MaxHp < giant.MaxHp && rider.Speed == giant.Speed && !rider.Bleeds);
        Assert.Null(rider.TrainedAt);
    }

    [Theory]
    [InlineData("boar", "tusker")]
    [InlineData("stone_giant", "giant_rider")]
    public void ASpearmanRidesABeatenBeast(string beast, string becomes)
    {
        var sim = Flat();
        int beaten = sim.SpawnUnit(Orcs, beast, 40, 40);
        sim.Units.Subdued[Index(sim, beaten)] = true;
        sim.Units.Hp[Index(sim, beaten)] = 1;
        int spear = sim.SpawnUnit(Orcs, "spearman", 44, 40);
        sim.Schedule(sim.Tick, new TameCommand(Orcs, new[] { beaten }, TameChoice.Ride));
        sim.Step();
        Assert.Equal(-1, Index(sim, beaten)); // the beast is gone: it is the mount now
        Assert.Equal(becomes, DefOf(sim, spear));
        Assert.Equal(sim.Economy.MaxHp(Orcs, sim.Content.Unit(becomes)), sim.Units.Hp[Index(sim, spear)]);
    }

    /// <summary>
    /// A tusker that charges in from a run gores the unit it hits: its first blow deals twice as much and knocks the
    /// unit down, and the blows after it in the melee are a rider's.
    /// </summary>
    [Fact]
    public void AChargingTuskerGoresItsFirstBlowAndKnocksTheStruckDown()
    {
        int Charge(int from, out Simulation sim, out int victim)
        {
            sim = Flat();
            int tusker = sim.SpawnUnit(Orcs, "tusker", from, 40);
            victim = sim.SpawnUnit(Settlers, "worker", 50, 40);
            sim.Units.Hp[Index(sim, victim)] = 10000; // lives through the blows
            sim.Schedule(0, new AttackCommand(Orcs, new[] { tusker }, victim));
            var s = sim;
            int v = victim;
            RunUntil(sim, () => s.Units.Hp[Index(s, v)] < 10000, 10 * Tps, "the tusker strikes");
            return 10000 - sim.Units.Hp[Index(sim, victim)];
        }

        int gored = Charge(30, out var sim, out int victim);
        Assert.Equal(1, sim.Combat.Gores);
        Assert.True(sim.Units.Stunned[Index(sim, victim)] > 0, "knocked down");
        // The melee goes on: no more gores while it stands and fights.
        sim.Run(5 * Tps);
        Assert.Equal(1, sim.Combat.Gores);

        int standing = Charge(49, out var near, out _); // right beside it: no run, no gore
        Assert.Equal(0, near.Combat.Gores);
        Assert.True(gored * 10 >= standing * 17, $"gored {gored}, struck standing {standing}");
    }

    /// <summary>A run is lost by standing still more than half a second, or kept while the tusker goes on running.</summary>
    [Fact]
    public void StandingStillLosesTheRun()
    {
        var sim = Flat();
        int tusker = sim.SpawnUnit(Orcs, "tusker", 20, 40);
        Assert.False(sim.Combat.Charging(Index(sim, tusker)));
        sim.Schedule(0, new MoveCommand(Orcs, new[] { tusker }, 80, 40));
        RunUntil(sim, () => sim.Combat.Charging(Index(sim, tusker)), 3 * Tps, "the tusker runs 6 columns");
        Assert.True(sim.Units.X[Index(sim, tusker)] - Fix64.FromInt(20) >= Fix64.FromInt(6) - Fix64.One);
        sim.Schedule(sim.Tick, new StopCommand(Orcs, new[] { tusker }));
        sim.Run(CombatSystem.GoreRest / 2);
        Assert.True(sim.Combat.Charging(Index(sim, tusker)), "a moment's pause keeps the run");
        sim.Run(CombatSystem.GoreRest + 2);
        Assert.False(sim.Combat.Charging(Index(sim, tusker)));
        Assert.Equal(Fix64.Zero, sim.Units.GoreRun[Index(sim, tusker)]);
    }

    /// <summary>Machines are not knocked down by a gore, though they take the blow.</summary>
    [Fact]
    public void MachinesAreNotKnockedDown()
    {
        var sim = Flat();
        int tusker = sim.SpawnUnit(Orcs, "tusker", 30, 40);
        int catapult = sim.SpawnUnit(Settlers, "catapult", 40, 40);
        sim.Units.Hp[Index(sim, catapult)] = 10000;
        sim.Schedule(0, new AttackCommand(Orcs, new[] { tusker }, catapult));
        RunUntil(sim, () => sim.Combat.Gores > 0, 10 * Tps, "the tusker gores the catapult");
        Assert.Equal(0, sim.Units.Stunned[Index(sim, catapult)]);
    }

    /// <summary>The run is part of the state: two runs alike hash the same, a run without it differs.</summary>
    [Fact]
    public void TheRunIsInTheHash()
    {
        Simulation Run(bool charged)
        {
            var sim = Flat();
            int tusker = sim.SpawnUnit(Orcs, "tusker", 40, 40);
            sim.Run(2);
            if (charged) sim.Units.GoreRun[Index(sim, tusker)] = Fix64.FromInt(6);
            return sim;
        }
        Assert.Equal(Run(true).Units.ComputeHash(), Run(true).Units.ComputeHash());
        Assert.NotEqual(Run(true).Units.ComputeHash(), Run(false).Units.ComputeHash());
    }
}
