using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The action camera's eye (<c>ActionDirector.cs</c>, "Action camera" in docs/playing.md): it finds the exciting moments
/// of a match, picks one to watch with holds and cuts, and only reads the game.
/// </summary>
public class ActionDirectorTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(160, 16, 160, 3));
        sim.Fog = false;
        sim.DayNight = false;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 140, 140);
        return sim;
    }

    private static int[] Spawn(Simulation sim, int owner, int n, string kind, int x, int z)
    {
        var ids = new int[n];
        for (int k = 0; k < n; k++) ids[k] = sim.SpawnUnit(owner, kind, x + k % 3 * 2, z + k / 3 * 2);
        return ids;
    }

    private static void Clash(Simulation sim, int n0, int n1, int x, int z)
    {
        var a = Spawn(sim, 0, n0, "spearman", x - 5, z);
        var b = Spawn(sim, 1, n1, "spearman", x + 5, z);
        sim.Schedule(sim.Tick, new AttackMoveCommand(0, a, x + 7, z));
        sim.Schedule(sim.Tick, new AttackMoveCommand(1, b, x - 7, z));
    }

    private static void Run(Simulation sim, int seconds)
    {
        for (int t = 0; t < seconds * Tps; t++) sim.Step();
    }

    [Fact]
    public void NothingHappeningIsNothingToWatch()
    {
        var sim = World();
        Spawn(sim, 0, 4, "spearman", 40, 40);
        Run(sim, 2);
        Assert.Empty(new ActionDirector(sim).Find());
    }

    [Fact]
    public void AFightIsFoundWhereItIsAndTheBiggerOneComesFirst()
    {
        var sim = World();
        Clash(sim, 3, 3, 40, 100);
        Clash(sim, 9, 9, 110, 40);
        List<ActionShot> found = new();
        var director = new ActionDirector(sim);
        for (int s = 0; s < 20 && found.Count < 2; s++)
        {
            Run(sim, 1);
            found = director.Find();
        }
        Assert.True(found.Count >= 2, "both fights are found");
        var big = found[0];
        Assert.Equal(ActionKind.Battle, big.Kind);
        Assert.InRange(big.X, 95, 125);
        Assert.InRange(big.Z, 30, 50);
        Assert.True(big.Fighting > found[1].Fighting);
        Assert.Contains(found, s => s.X is >= 25 and <= 55 && s.Z is >= 90 and <= 110);
        Assert.StartsWith("Battle: ", director.Caption(big));
    }

    [Fact]
    public void WhatThePlayerCannotSeeIsNotShown()
    {
        var sim = World();
        Clash(sim, 6, 6, 110, 40);
        Run(sim, 8);
        var director = new ActionDirector(sim);
        Assert.NotEmpty(director.Find());
        Assert.Empty(director.Find((x, z) => x < 80)); // the fight is out of sight
    }

    [Fact]
    public void WatchingChangesNothing()
    {
        var watched = World();
        var alone = World();
        Clash(watched, 8, 8, 80, 80);
        Clash(alone, 8, 8, 80, 80);
        var director = new ActionDirector(watched);
        for (int t = 0; t < 20 * Tps; t++)
        {
            watched.Step();
            alone.Step();
            if (t % 10 == 0) director.Find(); // asked a couple of times a second, as the game does
        }
        Assert.Equal(alone.StateHash(), watched.StateHash());
    }

    [Fact]
    public void ABossWindingUpIsAMomentOfItsOwn()
    {
        var sim = World();
        sim.SetFaction(0, "settlers");
        int giant = sim.SpawnUnit(Simulation.WildPlayer, "stone_giant", 80, 80);
        var men = Spawn(sim, 0, 6, "spearman", 78, 83);
        sim.Step();
        sim.Units.Hp[sim.Units.IndexOf(giant)] = 100_000;
        foreach (int id in men) sim.Units.Hp[sim.Units.IndexOf(id)] = 10_000;
        sim.Schedule(sim.Tick, new AttackCommand(0, men, giant));
        for (int t = 0; t < 30 * Tps && sim.Combat.Windups.Count == 0; t++) sim.Step();
        Assert.NotEmpty(sim.Combat.Windups);
        var director = new ActionDirector(sim);
        var top = director.Find()[0];
        Assert.Equal(ActionKind.Boss, top.Kind);
        Assert.Equal(sim.Units.Def[sim.Units.IndexOf(giant)], top.Subject);
        Assert.Contains("winds up", director.Caption(top));
    }

    private static ActionShot Shot(ActionKind kind, int x, int z, int score) => new(kind, x, 4, z, 16, score, score);

    [Fact]
    public void AShotIsHeldThenGivesWayToABetterOne()
    {
        var here = Shot(ActionKind.Battle, 50, 50, 10);
        var better = Shot(ActionKind.Battle, 120, 120, 20);
        var found = new[] { better, here };
        // Nothing watched: the best is cut to.
        Assert.Equal((better, true), ActionDirector.Choose(null, 0, 0, found));
        // Held for a moment only: it stays, followed where it moved.
        var moved = here with { X = 55 };
        var (keep, cut) = ActionDirector.Choose(here, 1000, 0, new[] { better, moved });
        Assert.False(cut);
        Assert.Equal(55, keep!.Value.X);
        // Held long enough: the much better one cuts in; a little better does not.
        Assert.Equal((better, true), ActionDirector.Choose(here, ActionDirector.MinHoldMs, 0, found));
        var slightly = better with { Score = 12 };
        Assert.False(ActionDirector.Choose(here, ActionDirector.MinHoldMs, 0, new[] { slightly, here }).Cut);
        // Held a long while: anything half as good is a change of scene.
        var lesser = better with { Score = 6 };
        Assert.True(ActionDirector.Choose(here, ActionDirector.MaxHoldMs, 0, new[] { here, lesser }).Cut);
    }

    [Fact]
    public void ABossOrAPowerCutsInAtOnce()
    {
        var here = Shot(ActionKind.Battle, 50, 50, 80);
        var boss = Shot(ActionKind.Boss, 120, 120, 40);
        Assert.Equal((boss, true), ActionDirector.Choose(here, 100, 0, new[] { here, boss }));
        // But not over another boss.
        var other = Shot(ActionKind.Power, 120, 120, 60);
        Assert.False(ActionDirector.Choose(boss with { X = 50, Z = 50 }, 100, 0, new[] { other, boss with { X = 50, Z = 50 } }).Cut);
    }

    [Fact]
    public void AQuietMomentLingersThenMovesOn()
    {
        var here = Shot(ActionKind.Battle, 50, 50, 10);
        var elsewhere = Shot(ActionKind.Battle, 120, 120, 5);
        Assert.Equal((here, false), ActionDirector.Choose(here, 9000, 1000, new[] { elsewhere }));
        Assert.Equal((elsewhere, true), ActionDirector.Choose(here, 9000, ActionDirector.LingerMs, new[] { elsewhere }));
        Assert.Equal((null, false), ActionDirector.Choose(here, 9000, ActionDirector.LingerMs, new ActionShot[0]));
    }
}
