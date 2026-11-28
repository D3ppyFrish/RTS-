using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Fairy paths (see "The Fey" in docs/rules.md, <c>Units/CombatSystem.FairyPaths.cs</c>): units standing by
/// one of their fairy rings step through it and come out round another of theirs, for mana, and the ring then rests.
/// </summary>
public class FairyPathTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 96, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.SetFaction(0, "fey");
        if (learn) Learn(sim, 0);
        sim.Economy.Player(0).Mana = 100;
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("fey_fairy_paths"));

    private static Building Ring(Simulation sim, int owner, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building("fairy_ring"), x, z) ?? throw new InvalidOperationException("no room");

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>Columns from unit id to ring b's footprint (the larger of the two ways).</summary>
    private static int Off(Simulation sim, int id, Building b)
    {
        var u = sim.Units;
        int i = Index(sim, id), x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        return Math.Max(Math.Max(0, Math.Max(b.X - x, x - b.MaxX)), Math.Max(0, Math.Max(b.Z - z, z - b.MaxZ)));
    }

    [Fact]
    public void FairyPathsIsTheFeysTech()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("fey_fairy_paths");
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(tech.Effects, e => e.Type == TechEffectType.FairyPaths);
        var rules = content.Combat.FairyPaths;
        Assert.Equal((3, 12, 3, 2, 30 * Tps), (rules.Gather, rules.Carry, rules.Spread, rules.Mana, rules.WaitTicks));

        var sim = Flat(learn: false);
        Assert.False(sim.Economy.HasFairyPaths(0));
        var a = Ring(sim, 0, 10, 10);
        var b = Ring(sim, 0, 70, 70);
        int sprite = sim.SpawnUnit(0, "sprite", 14, 11, Stand);
        Assert.Equal(PathResult.NoTech, sim.Combat.CheckFairyPath(0, new List<int> { Index(sim, sprite) }, b));
        Learn(sim, 0);
        Assert.True(sim.Economy.HasFairyPaths(0));
        Assert.Equal(PathResult.Ok, sim.Combat.CheckFairyPath(0, new List<int> { Index(sim, sprite) }, b));
        Assert.Same(a, sim.Combat.RingBy(Index(sim, sprite)));
    }

    [Fact]
    public void UnitsByARingStepOutOfAnotherForManaAndTheRingRests()
    {
        var sim = Flat();
        var a = Ring(sim, 0, 10, 10);
        var b = Ring(sim, 0, 70, 70);
        int s1 = sim.SpawnUnit(0, "sprite", 14, 11, Stand);
        int s2 = sim.SpawnUnit(0, "wisp", 11, 8, Stand);
        int far = sim.SpawnUnit(0, "sprite", 30, 30, Stand); // by no ring: stays
        sim.Schedule(0, new MoveCommand(0, new[] { s1 }, 40, 40));
        sim.Schedule(1, new FairyPathCommand(0, new[] { s1, s2, far }, b.Id));
        sim.Run(2);
        Assert.True(Off(sim, s1, b) is >= 1 and <= 3, $"{Off(sim, s1, b)} off the far ring");
        Assert.True(Off(sim, s2, b) is >= 1 and <= 3);
        Assert.True(Off(sim, far, a) > 3 && Off(sim, far, b) > 3);
        var u = sim.Units;
        Assert.Equal(UnitOrder.Idle, u.Order[Index(sim, s1)]); // no orders after the step
        Assert.Equal(100 - 2 * 2, sim.Economy.Player(0).Mana);
        Assert.Equal(30 * Tps - 1, a.PathWait);
        Assert.Equal(0, b.PathWait); // the far ring does not rest
        Assert.Equal((1, 2), (sim.Combat.PathsTaken, sim.Combat.UnitsPathed));
        Assert.Single(sim.Combat.FairyPaths);

        // While the first ring rests, nobody else goes through it; once it is ready again they do.
        int s3 = sim.SpawnUnit(0, "sprite", 13, 13, Stand);
        Assert.Equal(PathResult.Resting, sim.Combat.CheckFairyPath(0, new List<int> { Index(sim, s3) }, b));
        sim.Schedule(sim.Tick, new FairyPathCommand(0, new[] { s3 }, b.Id));
        sim.Run(1);
        Assert.True(Off(sim, s3, a) <= 3);
        sim.Run(30 * Tps);
        Assert.Equal(0, a.PathWait);
        sim.Schedule(sim.Tick, new FairyPathCommand(0, new[] { s3 }, b.Id));
        sim.Run(1);
        Assert.True(Off(sim, s3, b) <= 3);
    }

    [Fact]
    public void ARingTakesAtMostItsCarryAndOnlyWhileTheManaLasts()
    {
        var sim = Flat();
        Ring(sim, 0, 10, 10);
        var b = Ring(sim, 0, 70, 70);
        var ids = new List<int>();
        for (int k = 0; k < 14; k++) ids.Add(sim.SpawnUnit(0, "sprite", 8 + k % 7, 14 + k / 7, Stand));
        sim.Schedule(0, new FairyPathCommand(0, ids.ToArray(), b.Id));
        sim.Run(1);
        Assert.Equal(12, ids.Count(id => Off(sim, id, b) <= 3)); // the lowest ids first
        Assert.True(ids.Take(12).All(id => Off(sim, id, b) <= 3));

        var poor = Flat();
        Ring(poor, 0, 10, 10);
        var pb = Ring(poor, 0, 70, 70);
        poor.Economy.Player(0).Mana = 5; // for two, not three
        var three = new[] { poor.SpawnUnit(0, "sprite", 9, 14, Stand), poor.SpawnUnit(0, "sprite", 10, 14, Stand), poor.SpawnUnit(0, "sprite", 11, 14, Stand) };
        poor.Schedule(0, new FairyPathCommand(0, three, pb.Id));
        poor.Run(1);
        Assert.Equal(2, three.Count(id => Off(poor, id, pb) <= 3));
        Assert.Equal(1, poor.Economy.Player(0).Mana);
        // By another ring, ready, but with too little mana for even one.
        Ring(poor, 0, 40, 10);
        int last = poor.SpawnUnit(0, "sprite", 44, 11, Stand);
        Assert.Equal(PathResult.NoMana, poor.Combat.CheckFairyPath(0, new List<int> { Index(poor, last) }, pb));
    }

    [Fact]
    public void OnlyFinishedRingsOfTheirOwnAndOnlyUnitsFreeToGo()
    {
        var sim = Flat();
        sim.SetFaction(1, "fey");
        Learn(sim, 1);
        var a = Ring(sim, 0, 10, 10);
        var theirs = Ring(sim, 1, 70, 70);
        var store = sim.Economy.PlaceFinished(0, sim.Content.Building("storehouse"), 40, 40)!;
        foreach (var g in Goods.All) store.Stock[(int)g] = 500;
        sim.Schedule(0, new BuildCommand(0, Array.Empty<int>(), "fairy_ring", 40, 70));
        sim.Run(1);
        var site = sim.Buildings.All.Single(x => x.Owner == 0 && x.State == BuildingState.Site);
        int sprite = sim.SpawnUnit(0, "sprite", 14, 11, Stand);
        var list = new List<int> { Index(sim, sprite) };
        Assert.Equal(PathResult.NotRing, sim.Combat.CheckFairyPath(0, list, theirs)); // a rival's ring
        Assert.Equal(PathResult.NotRing, sim.Combat.CheckFairyPath(0, list, site)); // not finished
        Assert.Equal(PathResult.NoneNear, sim.Combat.CheckFairyPath(0, list, a)); // the ring they stand by takes them nowhere
        Assert.Equal(PathResult.NotRing, sim.Combat.CheckFairyPath(0, list, store));

        // Standing by a rival's ring is standing by none.
        var b = Ring(sim, 0, 70, 20);
        int byTheirs = sim.SpawnUnit(0, "sprite", 74, 69, Stand);
        Assert.Equal(PathResult.NoneNear, sim.Combat.CheckFairyPath(0, new List<int> { Index(sim, byTheirs) }, b));

        // A beaten or routed unit stays.
        var u = sim.Units;
        u.Rout[Index(sim, sprite)] = 10;
        Assert.False(sim.Combat.CanTakePath(Index(sim, sprite)));
        Assert.Equal(PathResult.NoneNear, sim.Combat.CheckFairyPath(0, list, b));
    }

    [Fact]
    public void FairyPathCommandsGoThroughTheLog()
    {
        var log = new CommandLog();
        log.Add(12, new FairyPathCommand(1, new[] { 7, 9 }, 42));
        var back = CommandLog.Parse(log.ToString()).Commands.Single().Command as FairyPathCommand;
        Assert.NotNull(back);
        Assert.Equal((1, 42), (back!.PlayerId, back.Ring));
        Assert.Equal(new[] { 7, 9 }, back.Units);
    }

    [Fact]
    public void TheSameCrossingsGiveTheSameHash()
    {
        ulong Play()
        {
            var sim = Flat();
            Ring(sim, 0, 10, 10);
            var b = Ring(sim, 0, 70, 70);
            var ids = new[] { sim.SpawnUnit(0, "sprite", 14, 11, Stand), sim.SpawnUnit(0, "wisp", 12, 14, Stand) };
            sim.Schedule(5, new FairyPathCommand(0, ids, b.Id));
            sim.Run(3 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ComputerPlayersBringTheirSoldiersHomeThroughTheRings()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(128, (20, 64));
            sim.SetFaction(0, "fey");
            Learn(sim, 0);
            var hall = sim.Economy.TownHall(0)!;
            var home = Ring(sim, 0, hall.X + 10, hall.Z + 12);
            var away = Ring(sim, 0, hall.X + 70, hall.Z + 40);
            sim.Economy.Player(0).Mana = 100;
            int sprite = sim.SpawnUnit(0, "sprite", away.X - 2, away.Z + 1);
            sim.SpawnUnit(1, "spearman", hall.X + 14, hall.Z + 20);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            Assert.True(AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<FairyPathCommand>().Any(), 5 * Tps),
                $"{level}: takes the paths");
            var path = log.OfType<FairyPathCommand>().First();
            Assert.Equal(home.Id, path.Ring);
            Assert.Contains(sprite, path.Units);
        }
    }
}
