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
/// The Dwarves' Runes of warding (see "The Dwarves" in docs/rules.md, <c>Units/CombatSystem.Wards.cs</c>): a runesmith
/// carves a rune of warding on a spot near it, and blows landing on its side's units standing on it deal less.
/// </summary>
public class WardTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 96, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "dwarves");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("dwarf_wards"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void RunesOfWardingIsTheDwarvesTechForTheirRunesmiths()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("dwarf_wards");
        Assert.Equal("dwarves", tech.Faction?.Id);
        Assert.Contains("dwarf_grudges", tech.Requires.Select(r => r.Id));
        Assert.Contains("basic_magic", tech.Requires.Select(r => r.Id));
        Assert.Equal(new[] { "runesmith" }, tech.Effects.Where(e => e.Type == TechEffectType.Ward).Select(e => e.Unit!.Id));
        var rules = content.Combat.Ward;
        Assert.Equal((8, 3, 2, 15 * Tps, 35, 25, 50 * Tps),
            (rules.Range, rules.Radius, rules.Height, rules.Ticks, rules.Cut, rules.Mana, rules.WaitTicks));

        var sim = Flat(learn: false);
        int smith = sim.SpawnUnit(0, "runesmith", 20, 20, Stand);
        int shield = sim.SpawnUnit(0, "ironshield", 22, 20, Stand);
        Assert.False(sim.Combat.CanWard(Index(sim, smith))); // not before the tech
        Assert.Equal(WardResult.NoCarver, sim.Combat.CanCarveWard(Index(sim, smith), 24, 20));
        Learn(sim, 0);
        Assert.True(sim.Combat.ReadyToWard(Index(sim, smith)));
        Assert.False(sim.Combat.CanWard(Index(sim, shield))); // only runesmiths carve runes
    }

    [Fact]
    public void ARunesmithCarvesARuneOnASpotInRangeForMana()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Ward;
        int smith = sim.SpawnUnit(0, "runesmith", 20, 20, Stand);
        int c = Index(sim, smith);
        Assert.Equal(WardResult.TooFar, sim.Combat.CanCarveWard(c, 20 + rules.Range + 1, 20));
        Assert.Equal(WardResult.Ok, sim.Combat.CanCarveWard(c, 26, 24));
        int mana = sim.Economy.Player(0).Mana;
        sim.Schedule(0, new WardCommand(0, new[] { smith }, 40, 40)); // too far: nothing
        sim.Schedule(1, new WardCommand(0, new[] { smith }, 26, 24));
        sim.Run(2);
        Assert.Equal(1, sim.Combat.RunesCarved);
        var rune = Assert.Single(sim.Combat.Runes);
        Assert.Equal((26, Stand, 24), (rune.X, rune.Y, rune.Z));
        Assert.Equal(mana - rules.Mana, sim.Economy.Player(0).Mana);
        Assert.True(sim.Combat.OnRune(26 + rules.Radius, Stand, 24));
        Assert.False(sim.Combat.OnRune(26 + rules.Radius + 1, Stand, 24));
        Assert.False(sim.Combat.OnRune(26, Stand + rules.Height + 1, 24));

        // The runesmith waits before the next; the rune fades in time.
        Assert.Equal(WardResult.NotReady, sim.Combat.CanCarveWard(c, 26, 24));
        sim.Run(rules.Ticks);
        Assert.Empty(sim.Combat.Runes);
        sim.Run(rules.WaitTicks);
        Assert.True(sim.Combat.ReadyToWard(Index(sim, smith)));
        sim.Economy.Player(0).Mana = rules.Mana - 1;
        Assert.Equal(WardResult.NoMana, sim.Combat.CanCarveWard(Index(sim, smith), 26, 24));
    }

    [Fact]
    public void OfManyRunesmithsOnlyTheNearestReadyOneCarves()
    {
        var sim = Flat();
        int far = sim.SpawnUnit(0, "runesmith", 20, 20, Stand);
        int near = sim.SpawnUnit(0, "runesmith", 24, 20, Stand);
        sim.Schedule(0, new WardCommand(0, new[] { far, near }, 27, 20));
        sim.Run(1);
        Assert.Equal(1, sim.Combat.RunesCarved);
        Assert.True(sim.Combat.ReadyToWard(Index(sim, far)));
        Assert.False(sim.Combat.ReadyToWard(Index(sim, near)));
    }

    /// <summary>
    /// Hit points an ironshield of the Dwarves loses to an enemy spearman in 6 seconds, with a rune under them or not;
    /// and whether the spearman is warded by it.
    /// </summary>
    private static (int Lost, int EnemyLost, Simulation Sim, int Spear) Duel(bool rune)
    {
        var sim = Flat();
        int smith = sim.SpawnUnit(0, "runesmith", 30, 38, Stand);
        int shield = sim.SpawnUnit(0, "ironshield", 31, 30, Stand);
        int spear = sim.SpawnUnit(1, "spearman", 30, 30, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { smith }, UnitStance.Hold));
        if (rune) sim.Schedule(0, new WardCommand(0, new[] { smith }, 30, 30));
        int hp = sim.Units.Hp[Index(sim, shield)], enemy = sim.Units.Hp[Index(sim, spear)];
        sim.Run(6 * Tps);
        return (hp - sim.Units.Hp[Index(sim, shield)], enemy - sim.Units.Hp[Index(sim, spear)], sim, spear);
    }

    [Fact]
    public void BlowsOnAWardedUnitDealLess()
    {
        var (plain, plainDealt, _, _) = Duel(rune: false);
        var (warded, dealt, sim, spear) = Duel(rune: true);
        Assert.True(plain > 0);
        Assert.True(warded < plain, $"warded {warded}, plain {plain}");
        Assert.True(warded <= plain * (100 - sim.Content.Combat.Ward.Cut) / 100 + 2, $"warded {warded}, plain {plain}");
        Assert.True(sim.Combat.WardedBlows > 0);
        Assert.True(sim.Combat.WardedDamage > 0);
        // The enemy on the same rune is not warded: the ironshield hits it as hard as ever.
        Assert.True(sim.Combat.OnRune(30, Stand, 30));
        Assert.False(sim.Combat.Warded(Index(sim, spear)));
        Assert.Equal(plainDealt, dealt);
    }

    [Fact]
    public void AnAllysUnitIsWardedButNoWildMonster()
    {
        var sim = Flat();
        sim.Schedule(0, new TruceCommand(0, 1));
        sim.Schedule(1, new TruceCommand(1, 0));
        int smith = sim.SpawnUnit(0, "runesmith", 30, 36, Stand);
        int friend = sim.SpawnUnit(1, "spearman", 30, 30, Stand);
        int wolf = sim.SpawnUnit(Simulation.WildPlayer, "wolf", 31, 31, Stand);
        sim.Run(2);
        Assert.False(sim.Truces.Hostile(0, 1));
        sim.Schedule(sim.Tick, new WardCommand(0, new[] { smith }, 30, 30));
        sim.Run(1);
        Assert.True(sim.Combat.Warded(Index(sim, friend)));
        Assert.False(sim.Combat.Warded(Index(sim, wolf)));
    }

    [Fact]
    public void WardsAreLoggedAndReplay()
    {
        var log = new CommandLog();
        log.Add(12, new WardCommand(1, new[] { 7, 9 }, 40, 55));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new WardCommand(1, new[] { 7, 9 }, 40, 55), back.Commands.Single().Command);
    }

    [Fact]
    public void TheSameRuneGivesTheSameHash()
    {
        ulong Play()
        {
            var (_, _, sim, _) = Duel(rune: true);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersCarveRunesUnderTheirSoldiersInAFight()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.SetFaction(0, "dwarves");
            Learn(sim, 0);
            var hall = sim.Economy.TownHall(0)!;
            int smith = sim.SpawnUnit(0, "runesmith", hall.X + 30, hall.Z + 4);
            for (int n = 0; n < 3; n++) sim.SpawnUnit(0, "ironshield", hall.X + 36, hall.Z - 1 + n);
            for (int n = 0; n < 3; n++) sim.SpawnUnit(1, "spearman", hall.X + 37, hall.Z - 1 + n);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<WardCommand>().Any(), 5 * Tps);
            var ward = log.OfType<WardCommand>().FirstOrDefault();
            Assert.True(ward != null, $"{level}: a rune carved");
            Assert.Equal(new[] { smith }, ward!.Units);
            sim.Run(2);
            int warded = Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0 && sim.Combat.Warded(i));
            Assert.True(warded >= AiPlayer.WardLeast, $"{level}: under its soldiers ({warded} warded)");
            Assert.True(ai.RunesCarved >= 1);
        }
    }
}
