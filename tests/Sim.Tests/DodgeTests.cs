using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Seeing it coming (see "Seeing it coming" in docs/rules.md, <c>CombatSystem.Dodge.cs</c>): alert soldiers fighting on
/// their own dive out from under an enemy's power, clear of a keg about to blow and out of an ooze's reach, and a
/// soldier taken by surprise, held to its ground or too slow takes it.
/// </summary>
public class DodgeTests
{
    private const int Ground = 3;
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string faction = "fey")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        sim.SetFaction(0, faction);
        sim.SetFaction(1, "settlers");
        sim.Powers.WakeTicks = 0;
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Player 1's archers round (40, 40), shooting a player-0 spearman holding its ground 8 off (so they are in a fight).</summary>
    private static int[] Archers(Simulation sim, bool fighting, UnitStance stance = UnitStance.Aggressive)
    {
        var ids = new int[4];
        for (int k = 0; k < 4; k++)
        {
            ids[k] = sim.SpawnUnit(1, "archer", 40 + (k & 1), 40 + k / 2, Stand);
            sim.Units.Stance[I(sim, ids[k])] = stance;
        }
        if (fighting)
        {
            int foe = sim.SpawnUnit(0, "spearman", 40, 48, Stand);
            sim.Units.Stance[I(sim, foe)] = UnitStance.Hold;
            sim.Units.Hp[I(sim, foe)] = 100000;
        }
        return ids;
    }

    /// <summary>Calls player 0's power (the Fey's dream) down on (x, z) and runs until just after it lands.</summary>
    private static void Dream(Simulation sim, int x, int z)
    {
        sim.Run(Tps); // the archers take up the fight
        sim.Powers.Fill(0);
        Assert.Equal(PowerResult.Ok, sim.Powers.CanCall(0, x, z));
        sim.Schedule(sim.Tick, new PowerCommand(0, x, z));
        sim.Step();
        var call = sim.Powers.CallOf(0)!;
        sim.Run((int)(call.Lands - sim.Tick) + 1);
        Assert.True(call.Landed);
    }

    private static int Asleep(Simulation sim, int[] ids)
    {
        int n = 0;
        foreach (int id in ids)
            if (I(sim, id) is var i && i >= 0 && sim.Units.Asleep[i] > 0) n++;
        return n;
    }

    [Fact]
    public void ArchersInAFightDiveOutFromUnderAnEnemysPower()
    {
        var sim = Flat();
        var ids = Archers(sim, fighting: true);
        Dream(sim, 40, 40);
        Assert.True(sim.Combat.PowersDodged >= 3, $"{sim.Combat.PowersDodged} dodged");
        Assert.True(Asleep(sim, ids) <= 1, $"{Asleep(sim, ids)} asleep");
        Assert.True(sim.Combat.Dives >= sim.Combat.PowersDodged);
    }

    [Fact]
    public void SoldiersStandingAboutAreTakenBySurprise()
    {
        var sim = Flat();
        var ids = Archers(sim, fighting: false);
        Dream(sim, 40, 40);
        Assert.Equal(0, sim.Combat.PowersDodged);
        Assert.Equal(4, Asleep(sim, ids));
    }

    [Fact]
    public void SoldiersHoldingTheirGroundStayPut()
    {
        var sim = Flat();
        var ids = Archers(sim, fighting: true, UnitStance.Hold);
        Dream(sim, 40, 40);
        Assert.Equal(0, sim.Combat.PowersDodged);
        Assert.Equal(4, Asleep(sim, ids));
    }

    [Fact]
    public void ADiveIsAQuickBurstThenItRests()
    {
        var sim = Flat();
        int id = sim.SpawnUnit(1, "archer", 40, 40, Stand);
        sim.Step();
        int i = I(sim, id);
        Assert.Equal(0, sim.Combat.DiveOf(i));
        sim.Units.Dived[i] = sim.Tick;
        Assert.True(sim.Combat.Diving(i));
        Assert.Equal(CombatSystem.DivePace, sim.Combat.DiveOf(i));
        sim.Run(CombatSystem.DiveTicks);
        Assert.False(sim.Combat.Diving(I(sim, id)));
    }

    [Fact]
    public void SoldiersByTheBuildingGetClearOfAKegAboutToBlow()
    {
        var sim = Flat("settlers");
        var house = sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 20, 20) ?? throw new InvalidOperationException();
        // Player 0's archers standing by the house, shooting at a far foe so they are alert.
        var ids = new int[3];
        for (int k = 0; k < 3; k++)
        {
            ids[k] = sim.SpawnUnit(0, "archer", house.MaxX + 2, house.Z + k, Stand);
        }
        int far = sim.SpawnUnit(1, "spearman", house.MaxX + 9, house.Z + 1, Stand);
        sim.Units.Stance[I(sim, far)] = UnitStance.Hold;
        sim.Units.Hp[I(sim, far)] = 100000;
        sim.Run(Tps);
        int bomber = sim.SpawnUnit(1, "goblin_bomber", house.MaxX + 1, house.Z + 14, Stand);
        sim.Schedule(sim.Tick, new AttackBuildingCommand(1, new[] { bomber }, house.Id));
        for (int t = 0; t < 10 * Tps && I(sim, bomber) >= 0; t++) sim.Step();
        Assert.True(I(sim, bomber) < 0, "the keg went off");
        Assert.True(sim.Combat.KegsDodged > 0, "someone dived clear");
    }

    [Fact]
    public void AnArcherDivesOutOfAnOozesReachAsItIsAboutToSwallowIt()
    {
        var sim = Flat("settlers");
        int archer = sim.SpawnUnit(0, "archer", 40, 40, Stand);
        int ooze = sim.SpawnUnit(Simulation.WildPlayer, "ooze", 42, 40, Stand);
        Assert.True(ooze > 0);
        for (int t = 0; t < 10 * Tps && sim.Combat.OozesDodged == 0; t++) sim.Step();
        Assert.True(sim.Combat.OozesDodged > 0);
        Assert.Equal(0, sim.Units.Engulfed[I(sim, archer)]); // it got away this time
    }

    [Fact]
    public void ASoldierThatCannotGetClearInTimeStandsAndTakesIt()
    {
        var sim = Flat();
        var ids = Archers(sim, fighting: true);
        sim.Run(Tps);
        // All just dived (resting), so none goes until the last moment, when none can get out of the ring at its pace.
        foreach (int id in ids) sim.Units.Dived[I(sim, id)] = sim.Tick;
        sim.Powers.Fill(0);
        sim.Schedule(sim.Tick, new PowerCommand(0, 40, 40));
        sim.Step();
        var call = sim.Powers.CallOf(0)!;
        sim.Run((int)(call.Lands - sim.Tick) - 4);
        foreach (int id in ids) sim.Units.Dived[I(sim, id)] = 0;
        sim.Run(5);
        Assert.Equal(0, sim.Combat.PowersDodged);
        Assert.Equal(4, Asleep(sim, ids));
    }
}
