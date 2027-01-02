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

    // --- Saving a spell when it would be wasted, and saying why ----------------------------------

    [Fact]
    public void ACastLeavesANoteOfWhyInTheCastersPanel()
    {
        var (sim, mage, _) = MageField(4);
        Assert.Null(sim.Automation.CastNote(mage, out _));
        sim.Run(3 * Tps);
        Assert.Single(sim.Spells.Chasms);
        string? note = sim.Automation.CastNote(mage, out long tick);
        Assert.NotNull(note);
        Assert.Contains("chasm", note);
        Assert.InRange(tick, 0, sim.Tick);
    }

    [Fact]
    public void MagesSaveTheirManaWhenTheFightIsAlreadyWon()
    {
        var (sim, mage, foes) = MageField(4);
        foreach (int id in foes) sim.Units.Hp[sim.Units.IndexOf(id)] = 5; // nearly beaten
        foreach (int x in new[] { 24, 26, 34, 36 }) sim.SpawnUnit(0, "spearman", x, 30, Stand); // and outnumbered
        sim.Run(3 * Tps);
        Assert.Empty(sim.Spells.Chasms);
        Assert.Equal(500, sim.Economy.Player(0).Mana);
        Assert.True(sim.Automation.AutoCastsHeld > 0);
        Assert.Contains("won", sim.Automation.CastNote(mage, out _));
    }

    [Fact]
    public void AnEvenFightIsNotCountedAsWon()
    {
        var sim = Flat();
        var friends = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "spearman", 30 + k, 30, Stand)).ToList();
        var enemies = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(1, "spearman", 30 + k, 40, Stand)).ToList();
        var u = sim.Units;
        var fi = friends.Select(u.IndexOf).ToList();
        var ei = enemies.Select(u.IndexOf).ToList();
        Assert.False(CastSense.Won(sim, fi, ei));
        foreach (int i in ei) u.Hp[i] = 10;
        Assert.True(CastSense.Won(sim, fi, ei));
        Assert.False(CastSense.Won(sim, fi, new List<int>()), "no enemies: nothing to win");
    }

    /// <summary>An enchanter of player 0 behind its sprites, and enemy spearmen: three in the brawl right on the sprites, and (when asked) three more coming 8 columns behind.</summary>
    private static (Simulation Sim, int Caster, int[] Brawl, int[] Coming) Brawl(bool coming)
    {
        var sim = Flat("fey");
        sim.Economy.Grant(0, sim.Content.Tech("fey_slumber"));
        int caster = sim.SpawnUnit(0, "enchanter", 30, 30, Stand);
        foreach (int x in new[] { 29, 30, 31 }) sim.SpawnUnit(0, "sprite", x, 34, Stand);
        var brawl = new[] { 29, 30, 31 }.Select(x => sim.SpawnUnit(1, "spearman", x, 35, Stand)).ToArray();
        var far = coming ? new[] { 29, 30, 31 }.Select(x => sim.SpawnUnit(1, "spearman", x, 39, Stand)).ToArray() : new int[0];
        sim.Schedule(0, new StanceCommand(1, brawl.Concat(far).ToArray(), UnitStance.Hold));
        sim.Schedule(0, new AutoCastCommand(0, new[] { caster }, true));
        return (sim, caster, brawl, far);
    }

    [Fact]
    public void AnEnchanterHoldsItsSleepOnEnemiesAlreadyInTheBrawl()
    {
        var (sim, caster, _, _) = Brawl(coming: false);
        sim.Run(Tps);
        Assert.Equal(0, sim.Combat.SleepsCast);
        Assert.True(sim.Automation.AutoCastsHeld > 0);
        Assert.Contains("holding the sleep", sim.Automation.CastNote(caster, out _));
    }

    [Fact]
    public void AnEnchanterSleepsTheEnemiesStillComingRatherThanTheBrawl()
    {
        var (sim, caster, brawl, coming) = Brawl(coming: true);
        var given = new List<(long, Command)>();
        sim.Automation.Record = given;
        sim.Run(Tps);
        var sleep = given.Select(g => g.Item2).OfType<SlumberCommand>().FirstOrDefault();
        Assert.True(sleep != null, "a sleep on those coming");
        Assert.True(sleep!.Z >= 38, $"on the second rank, not the brawl (z {sleep.Z})");
        Assert.True(sim.Combat.Slept >= 2, "those coming fell asleep");
        Assert.Contains("sleep", sim.Automation.CastNote(caster, out _));
    }

    /// <summary>Two mages and two archers of player 0, enemy spearmen charging them from 16 to 22 columns off, too spread out for a chasm, and (when asked) the player's own spearmen in front.</summary>
    private static (Simulation Sim, int[] Mages) WallField(int screen, int screenZ = 34)
    {
        var sim = Flat();
        var mages = new[] { sim.SpawnUnit(0, "mage", 29, 30, Stand), sim.SpawnUnit(0, "mage", 31, 30, Stand) };
        sim.SpawnUnit(0, "archer", 27, 30, Stand);
        sim.SpawnUnit(0, "archer", 33, 30, Stand);
        for (int k = 0; k < screen; k++) sim.SpawnUnit(0, "spearman", 28 + 2 * k, screenZ, Stand);
        var foes = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(1, "spearman", 26 + 4 * k, 46 + 3 * k, Stand)).ToArray(); // spread: no chasm catches them
        sim.Schedule(0, new StanceCommand(0, Enumerable.Range(0, sim.Units.Count).Select(i => sim.Units.Id[i]).Where(id => sim.Units.Owner[sim.Units.IndexOf(id)] == 0).ToArray(), UnitStance.Hold));
        sim.Schedule(0, new AttackMoveCommand(1, foes, 30, 30));
        sim.Schedule(0, new AutoCastCommand(0, mages, true));
        return (sim, mages);
    }

    [Fact]
    public void MagesKeepTheirManaForAChasmRatherThanWallOffACharge()
    {
        // In open-field lab fights a wall shut off the shooters' own shots while the charge walked round it; the mana
        // did far more as a chasm (see "Auto-cast" in docs/rules.md).
        var (sim, mages) = WallField(screen: 0);
        var given = new List<(long, Command)>();
        sim.Automation.Record = given;
        sim.Run(4 * Tps);
        Assert.DoesNotContain(given, g => g.Item2 is EarthWallCommand);
        string? note = sim.Automation.CastNote(mages[0], out _);
        Assert.True(note != null && note.Contains("chasm"), note ?? "no note");
    }

    [Fact]
    public void CastSenseCountsTheBladesScreeningTheShooters()
    {
        var sim = Flat();
        var u = sim.Units;
        int front = sim.SpawnUnit(0, "spearman", 30, 34, Stand); // between shooters at z 30 and the charge at z 44
        int behind = sim.SpawnUnit(0, "spearman", 30, 10, Stand); // far behind: no screen
        var melee = new List<int> { u.IndexOf(front), u.IndexOf(behind) };
        int n = CastSense.Screen(sim, melee, 30, 30, 30, 44, AutomationSystem.ChargeReach);
        Assert.Equal(1, n);
        Assert.True(CastSense.Screened(n, 2));
        Assert.False(CastSense.Screened(n, 3));
    }

    [Fact]
    public void NoWallWhileTheirOwnBladesStandBeforeTheShooters()
    {
        var (sim, mages) = WallField(screen: 2);
        var given = new List<(long, Command)>();
        sim.Automation.Record = given;
        sim.Run(4 * Tps);
        Assert.DoesNotContain(given, g => g.Item2 is EarthWallCommand);
        string? note = sim.Automation.CastNote(mages[0], out _);
        Assert.True(note != null && note.Contains("earth wall"), note ?? "no note");
    }

    [Fact]
    public void CastSenseCountsOwnFightersOnAWallsLine()
    {
        var sim = Flat();
        int near = sim.SpawnUnit(0, "spearman", 30, 41, Stand);
        int far = sim.SpawnUnit(0, "spearman", 30, 45, Stand);
        var u = sim.Units;
        Assert.Equal(1, CastSense.OnLine(sim, new List<int> { u.IndexOf(near), u.IndexOf(far) }, 25, 40, 35, 40));
        Assert.Equal(0, CastSense.OnLine(sim, new List<int> { u.IndexOf(far) }, 25, 40, 35, 40));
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
