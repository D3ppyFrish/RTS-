using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The army's way into a walled town (see "Siege plan" under Armies in docs/rules.md, <c>ArmySystem.Approach.cs</c>): left
/// to itself it picks how to get in by what it has and sees (the towers first, over, under or through the wall), says why,
/// and tries another way when one fails; the player can choose the way instead.
/// </summary>
public class ArmyApproachTests
{
    private const int Tps = Simulation.TicksPerSecond;
    // The enemy town: a town hall with its corner at (68, 60) inside a ring of wall from x 62 to 80 and z 54 to 72.
    private const int West = 62, East = 80, North = 54, South = 72;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    private static (Simulation Sim, Building Hall) Town(string wall = "wooden_wall", (int X, int Z)? gate = null, int ground = 3, int height = 16)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, height, 128, ground));
        sim.Fog = false;
        var home = Place(sim, 0, "town_hall", 6, 6);
        home.Stock[(int)Good.Wood] = 500;
        var hall = Place(sim, 1, "town_hall", 68, 60);
        for (int x = West; x <= East; x++)
        {
            Place(sim, 1, (x, North) == gate ? wall.Replace("wall", "gate") : wall, x, North);
            Place(sim, 1, wall, x, South);
        }
        for (int z = North + 1; z < South; z++)
        {
            Place(sim, 1, wall, West, z);
            Place(sim, 1, wall, East, z);
        }
        return (sim, hall);
    }

    private static (Army Army, int[] Ids) Raise(Simulation sim, SiegeApproach? way, params string[] kinds)
    {
        var ids = new int[kinds.Length];
        for (int k = 0; k < kinds.Length; k++) ids[k] = sim.SpawnUnit(0, kinds[k], 30 + k % 3 * 2, 60 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        if (way is { } w) sim.Schedule(sim.Tick, new ArmySiegeApproachCommand(0, army.Id, w));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.AttackTown, 71, 63));
        sim.Step();
        return (army, ids);
    }

    private static void Until(Simulation sim, Func<bool> done, int seconds, string what)
    {
        for (int t = 0; t < seconds * Tps; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"not after {seconds}s: {what}");
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static bool Inside(Simulation sim, int id) =>
        I(sim, id) is var i and >= 0 && sim.Units.X[i].FloorToInt() is var x && x > West && x < East
        && sim.Units.Z[i].FloorToInt() is var z && z > North && z < South;

    [Fact]
    public void WithCatapultsAndTowersCoveringTheWayInItSilencesTheTowersFirstThenBreaksThrough()
    {
        var (sim, _) = Town();
        var tower = Place(sim, 1, "watchtower", 64, 62);
        var (army, ids) = Raise(sim, null, "spearman", "spearman", "spearman", "archer", "catapult", "catapult");
        Assert.Equal(SiegeApproach.Auto, army.Approach);
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Bombard, army.Using);
        Assert.Equal(SiegeWhy.TowersCover, army.Why);
        Assert.Contains("silencing the towers first", ArmySystem.WaySays(army));
        var breach = sim.Buildings.Get(army.Breach)!;
        // The catapults go for the tower; the rest wait out of its reach rather than hacking at the wall under it.
        Until(sim, () => ids[4..].All(id => sim.Units.TargetBuilding[I(sim, id)] == tower.Id), 10, "the catapults on the tower");
        for (int t = 0; t < 15 * Tps; t++) sim.Step();
        if (sim.Buildings.Get(tower.Id) != null)
            foreach (int id in ids[..3])
            {
                int i = I(sim, id);
                Assert.NotEqual(breach.Id, sim.Units.TargetBuilding[i]);
                Assert.True(breach.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) >= ArmySystem.BombardStandOff - 6, "waiting out of the tower's reach");
            }
        Until(sim, () => sim.Buildings.Get(tower.Id) == null, 240, "the tower down");
        // The towers down, it breaks through (or goes straight in, where the stones knocked a gap in the wall too).
        Until(sim, () => army.Using == SiegeApproach.Breach || army.Step is SiegeStep.WayIn or SiegeStep.Pouring, 10, "on to the breach");
        if (army.Step == SiegeStep.Breaching) Assert.Equal(SiegeWhy.TowersDown, army.Why);
        Until(sim, () => ids[..3].Any(id => sim.Units.TargetBuilding[I(sim, id)] is var b && b != 0 && b != tower.Id), 15, "the spearmen going in");
    }

    [Fact]
    public void WithoutRamsItsSappersGoOverTheWallWhileTheSpearmenWaitAtItsFoot()
    {
        var (sim, _) = Town("stone_wall");
        var (army, ids) = Raise(sim, null, "spearman", "spearman", "spearman", "spearman", "sapper", "sapper");
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Escalade, army.Using);
        Assert.Equal(SiegeWhy.Ladders, army.Why);
        for (int t = 0; t < 2 * Tps; t++) sim.Step();
        if (army.Step == SiegeStep.Breaching)
            Assert.All(ids[..4], id => Assert.NotEqual(army.Breach, sim.Units.TargetBuilding[I(sim, id)]));
        Until(sim, () => ids[..4].Any(id => Inside(sim, id)), 150, "a spearman over the wall");
    }

    [Fact]
    public void WhenItsLaddersCannotGoUpItChangesItsWayAndSaysWhy()
    {
        var (sim, _) = Town("stone_wall");
        var (army, ids) = Raise(sim, null, "spearman", "spearman", "spearman", "spearman", "sapper", "sapper");
        Until(sim, () => army.Using == SiegeApproach.Escalade, 60, "going over the wall");
        // The sappers fall before a ladder is up: nobody left to raise one.
        foreach (int id in ids[4..]) sim.Units.Hp[I(sim, id)] = 0;
        Until(sim, () => army.Using != SiegeApproach.Escalade, 60, "another way");
        Assert.Equal(SiegeApproach.Breach, army.Using);
        Assert.Equal(SiegeApproach.Escalade, army.Dropped);
        Assert.Equal(SiegeWhy.NoClimbers, army.DroppedWhy);
        Assert.Equal(1, army.Changes);
        Assert.Contains("gave up going over the wall", ArmySystem.WaySays(army));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.ArmySiegeChange && e.Subject == army.Id
                                             && e.Def == (int)SiegeApproach.Breach && e.Detail == (int)SiegeApproach.Escalade * 256 + (int)SiegeWhy.NoClimbers);
    }

    [Fact]
    public void ABreachThatHoldsWhileTheArmyBleedsIsGivenUpForLadders()
    {
        var (sim, _) = Town("stone_wall", gate: (West + 4, North));
        // The gate does not give at all (test mode: the town's buildings take no harm).
        sim.TestMode = true;
        sim.Schedule(sim.Tick, new SandboxCheatCommand(0, 1, SandboxCheat.Invulnerable, true));
        var (army, ids) = Raise(sim, null, "spearman", "spearman", "spearman", "spearman", "battering_ram", "sapper");
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Breach, army.Using);
        Assert.Equal(SiegeWhy.RamsAtGate, army.Why);
        // The ram is lost at once and the spearmen are cut down to a sliver: the army bleeds.
        sim.Units.Hp[I(sim, ids[4])] = 0;
        sim.Step();
        foreach (int id in ids[..4]) sim.Units.Hp[I(sim, id)] = 2;
        Until(sim, () => army.Using != SiegeApproach.Breach, ArmySystem.BreachTrySeconds + 10, "another way");
        Assert.Equal(SiegeWhy.BreachHeld, army.DroppedWhy);
        Assert.Equal(SiegeApproach.Escalade, army.Using);
    }

    [Fact]
    public void ChosenTheArmyTunnelsUnderTheWallAndGoesThrough()
    {
        // Deep ground, so a tunnel can run under the wall's foot.
        var (sim, _) = Town("stone_wall", ground: 10, height: 24);
        var (army, ids) = Raise(sim, SiegeApproach.Tunnel, "spearman", "spearman", "spearman", "sapper");
        Assert.Equal(SiegeApproach.Tunnel, army.Approach);
        Until(sim, () => army.Using == SiegeApproach.Tunnel, 60, "tunnelling");
        Assert.Equal(SiegeWhy.Chosen, army.Why);
        Until(sim, () => army.Dig is TunnelDig.Down or TunnelDig.Under or TunnelDig.Up, 60, "digging");
        Assert.Equal(ids[3], army.Digger);
        Until(sim, () => army.Dig == TunnelDig.Open || army.Step == SiegeStep.Pouring, 240, "the tunnel through");
        Until(sim, () => ids[..3].Any(id => Inside(sim, id)), 90, "a spearman through the tunnel");
        Assert.NotNull(sim.Buildings.AtColumn(West, 60)); // the wall still stands over the tunnel
    }

    [Fact]
    public void LeftToItselfBeforeAStoneWallItsSappersUndermineItAndTheArmyPoursThroughTheGap()
    {
        // Deep ground, so a gallery can be dug under the wall's foot.
        var (sim, _) = Town("stone_wall", ground: 10, height: 24);
        var (army, ids) = Raise(sim, null, "spearman", "spearman", "spearman", "sapper", "sapper");
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Undermine, army.Using);
        Assert.Equal(SiegeWhy.Mine, army.Why);
        Until(sim, () => army.Mine > 0, 30, "a gallery started");
        Assert.Contains("undermining the wall", ArmySystem.WaySays(army));
        var g = sim.Economy.GalleryById(army.Mine)!;
        Until(sim, () => g.Stage == GalleryStage.Burning, 200, "the props fired");
        // The spearmen wait back, out from under the wall.
        foreach (int id in ids[..3])
        {
            int i = I(sim, id);
            Assert.True(Math.Abs(sim.Units.X[i].FloorToInt() - g.Heart.X) + Math.Abs(sim.Units.Z[i].FloorToInt() - g.Heart.Z) >= 4, "waiting clear of the wall");
        }
        Until(sim, () => sim.Economy.GalleryEnded(g.Id) == GalleryEnd.Brought, 20, "the wall brought down");
        Assert.Null(sim.Buildings.AtColumn(g.Heart.X, g.Heart.Z));
        Until(sim, () => ids[..3].Any(id => Inside(sim, id)), 90, "a spearman in through the gap");
    }

    [Fact]
    public void ChosenToUndermineWithNoSappersItBreaksThroughInstead()
    {
        var (sim, _) = Town("stone_wall", ground: 10, height: 24);
        var (army, _) = Raise(sim, SiegeApproach.Undermine, "spearman", "spearman", "spearman");
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Breach, army.Using);
        Assert.Equal(SiegeWhy.NoDiggers, army.Why);
    }

    [Fact]
    public void AWayItCannotDoItBreaksThroughInsteadAndSaysWhy()
    {
        var (sim, _) = Town();
        var (army, _) = Raise(sim, SiegeApproach.Bombard, "spearman", "spearman", "spearman");
        Until(sim, () => army.Using != SiegeApproach.Auto, 60, "a way in picked");
        Assert.Equal(SiegeApproach.Breach, army.Using);
        Assert.Equal(SiegeWhy.NoCatapults, army.Why);
        Assert.Contains("no catapults", ArmySystem.WaySays(army));
    }

    [Fact]
    public void PickingItsOwnBreachItGoesRoundTheDefenders()
    {
        var (sim, _) = Town();
        // Defenders packed behind the west wall where the straight way would break through.
        var guards = new List<int>();
        for (int k = 0; k < 6; k++) guards.Add(sim.SpawnUnit(1, "spearman", West + 1, 61 + k));
        foreach (int g in guards) sim.Schedule(sim.Tick, new StanceCommand(1, new[] { g }, UnitStance.Hold));
        var (army, _) = Raise(sim, null, "spearman", "spearman", "spearman", "spearman");
        Until(sim, () => army.Step == SiegeStep.Breaching, 60, "breaching");
        var breach = sim.Buildings.Get(army.Breach)!;
        Assert.All(guards, g => Assert.True(breach.ColumnDistance(sim.Units.X[I(sim, g)].FloorToInt(), sim.Units.Z[I(sim, g)].FloorToInt()) > ArmySystem.DefenderReach,
            $"the breach at {breach.X},{breach.Z} is clear of the defenders"));
    }

    [Fact]
    public void TheChoiceIsLoggedAndASiegeIsTheSameEveryTime()
    {
        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        foreach (var w in Enum.GetValues<SiegeApproach>()) log.Add(1, new ArmySiegeApproachCommand(0, 1, w));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));

        ulong Play()
        {
            var (sim, _) = Town(gate: (66, North));
            Place(sim, 1, "watchtower", 64, 62);
            Raise(sim, null, "spearman", "spearman", "archer", "battering_ram", "catapult", "sapper");
            for (int t = 0; t < 60 * Tps; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }
}
