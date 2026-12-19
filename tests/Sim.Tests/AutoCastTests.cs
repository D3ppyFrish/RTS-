using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Automation;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Auto-cast (<c>Automation/AutomationSystem.AutoCast.cs</c>): a player's casters cast their targeted spells on their own
/// at good moments, through the same commands a click gives.
/// </summary>
public class AutoCastTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string faction = "settlers")
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Fog = false;
        if (faction != "settlers") sim.SetFaction(0, faction);
        sim.Economy.Player(0).Mana = 500;
        return sim;
    }

    /// <summary>A mage of player 0, and enemy spearmen holding their ground in a row 9 columns off.</summary>
    private static (Simulation Sim, int Mage, int[] Foes) MageField(int enemies, bool autoCast = true)
    {
        var sim = Flat();
        int mage = sim.SpawnUnit(0, "mage", 30, 30, Stand);
        var foes = Enumerable.Range(0, enemies).Select(k => sim.SpawnUnit(1, "spearman", 29 + k, 39, Stand)).ToArray();
        sim.Schedule(0, new StanceCommand(1, foes, UnitStance.Hold));
        if (autoCast) sim.Schedule(0, new AutoCastCommand(0, new[] { mage }, true));
        return (sim, mage, foes);
    }

    [Fact]
    public void AMageOnAutoCastOpensAChasmUnderBunchedEnemies()
    {
        var (sim, mage, foes) = MageField(4);
        var given = new List<(long, Command)>();
        sim.Automation.Record = given;
        sim.Run(3 * Tps);
        var cast = given.Select(g => g.Item2).OfType<ChasmCommand>().FirstOrDefault();
        Assert.True(cast != null, "a chasm under the enemy");
        Assert.Equal(new[] { mage }, cast!.Units);
        var chasm = Assert.Single(sim.Spells.Chasms);
        Assert.Equal(0, chasm.Owner);
        var u = sim.Units;
        int down = foes.Count(id => u.Exists(id) && u.Y[u.IndexOf(id)] < Stand);
        Assert.True(down >= AutomationSystem.ChasmLeast, $"{down} enemies in the chasm");
        Assert.True(u.Y[u.IndexOf(mage)] >= Stand, "the mage stays out of it");
        Assert.True(sim.Economy.Player(0).Mana < 500, "it paid mana");
        Assert.True(sim.Automation.AutoCasts >= 1);
    }

    [Fact]
    public void NothingIsCastWithAutoCastOffOrForTooFewEnemies()
    {
        var (off, _, _) = MageField(4, autoCast: false);
        off.Run(3 * Tps);
        Assert.Empty(off.Spells.Chasms);

        var (few, _, _) = MageField(AutomationSystem.ChasmLeast - 1);
        few.Run(3 * Tps);
        Assert.Empty(few.Spells.Chasms);
        Assert.Equal(500, few.Economy.Player(0).Mana);
    }

    [Fact]
    public void NoChasmCatchesTheCastersOwnSide()
    {
        var (sim, _, foes) = MageField(4);
        // A worker of its own standing among the enemies: every line through them would catch it.
        foreach (int x in Enumerable.Range(27, 10)) sim.SpawnUnit(0, "worker", x, 38, Stand);
        foreach (int x in Enumerable.Range(27, 10)) sim.SpawnUnit(0, "worker", x, 40, Stand);
        foreach (int z in Enumerable.Range(33, 12)) sim.SpawnUnit(0, "worker", 28, z, Stand);
        sim.Run(3 * Tps);
        Assert.Empty(sim.Spells.Chasms);
        Assert.Equal(4, foes.Count(id => sim.Units.Exists(id)));
    }

    [Fact]
    public void AMageWalkingWhereItWasSentIsLeftToItsWalk()
    {
        var (sim, mage, _) = MageField(4);
        sim.Schedule(0, new MoveCommand(0, new[] { mage }, 30, 5));
        sim.Run(3 * Tps);
        Assert.Empty(sim.Spells.Chasms);
        Assert.True(sim.Units.Z[sim.Units.IndexOf(mage)].FloorToInt() < 28, "it kept walking");
    }

    [Fact]
    public void AnEnchanterSleepsBunchedEnemies()
    {
        var sim = Flat("fey");
        sim.Economy.Grant(0, sim.Content.Tech("fey_slumber"));
        int caster = sim.SpawnUnit(0, "enchanter", 30, 30, Stand);
        var foes = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "spearman", 29 + k, 37, Stand)).ToArray();
        sim.Schedule(0, new StanceCommand(1, foes, UnitStance.Hold));
        sim.Schedule(0, new AutoCastCommand(0, new[] { caster }, true));
        sim.Run(Tps);
        // One sleep caught all three (the enchanter's own bolts may wake one again: that is the spell's rule).
        Assert.Equal(1, sim.Combat.SleepsCast);
        Assert.Equal(3, sim.Combat.Slept);
        Assert.True(sim.Economy.Player(0).Mana <= 500 - sim.Content.Combat.Slumber.Mana, "it paid for the sleep");
    }

    [Fact]
    public void ARunesmithCarvesARuneUnderItsSoldiersInAFight()
    {
        var sim = Flat("dwarves");
        sim.Economy.Grant(0, sim.Content.Tech("dwarf_wards"));
        int smith = sim.SpawnUnit(0, "runesmith", 30, 26, Stand);
        var own = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "ironshield", 29 + k, 30, Stand)).ToArray();
        var foes = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "spearman", 29 + k, 31, Stand)).ToArray();
        sim.Schedule(0, new AutoCastCommand(0, new[] { smith }, true));
        sim.Run(3 * Tps);
        Assert.Single(sim.Combat.Runes);
        Assert.True(own.Count(id => sim.Units.Exists(id) && sim.Combat.Warded(sim.Units.IndexOf(id))) >= AutomationSystem.WardLeast - 1);
    }

    [Fact]
    public void TrainedUnitsTakeThePlayersDefaultAndComputerPlayersTurnItOff()
    {
        var sim = Flat();
        Assert.True(sim.Economy.Player(0).AutoCast, "on from the start");
        int a = sim.SpawnUnit(0, "mage", 30, 30, Stand);
        sim.Schedule(0, new AutoCastAllCommand(0, true));
        sim.Run(1);
        Assert.True(sim.Units.AutoCast[sim.Units.IndexOf(a)]);
        sim.Schedule(sim.Tick, new AutoCastCommand(0, new[] { a }, false));
        sim.Run(1);
        Assert.False(sim.Units.AutoCast[sim.Units.IndexOf(a)]);
        sim.Schedule(sim.Tick, new AutoCastAllCommand(0, false));
        sim.Run(1);
        Assert.False(sim.Economy.Player(0).AutoCast);

        var ai = AiTests.WithStarts(96, (30, 48));
        var log = new List<Command>();
        AiTests.PlayLogged(ai, new[] { new AiPlayer(0, 1, AiLevel.Normal) }, log, () => false, 2);
        Assert.Contains(log, c => c is AutoCastAllCommand { PlayerId: 0, On: false });
        Assert.False(ai.Economy.Player(0).AutoCast);
    }

    [Fact]
    public void ReplayingWhatAutoCastGaveWithAutomationOffEndsTheSame()
    {
        var (first, _, _) = MageField(4);
        var given = new List<(long Tick, Command Command)>();
        first.Automation.Record = given;
        first.Run(4 * Tps);
        Assert.Contains(given, g => g.Command is ChasmCommand);

        var (second, _, _) = MageField(4);
        second.Automation.Enabled = false;
        foreach (var (tick, c) in given) second.Schedule(tick, c);
        second.Run(4 * Tps);
        Assert.Equal(first.StateHash(), second.StateHash());
    }

    [Fact]
    public void AutoCastCommandsRoundTripThroughTheLog()
    {
        var log = Replay.CommandLog.Parse("rts-log 1\nseed 1\nworld 32 16 32\nticks 10\n5 auto-cast 0 on 3,4\n6 auto-cast-all 1 off\n");
        Assert.Equal(new AutoCastCommand(0, new[] { 3, 4 }, true), log.Commands[0].Command);
        Assert.Equal(new AutoCastAllCommand(1, false), log.Commands[1].Command);
        Assert.Equal(log.ToString(), Replay.CommandLog.Parse(log.ToString()).ToString());
    }
}
