using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The siege plan (see "Siege plan" under Armies in docs/rules.md, <c>ArmySystem.Siege.cs</c>): an army attacking a walled
/// town works out how to get in with what it has, rather than milling at the wall: one breach, rams on a gate, catapults
/// on the towers covering it, archers standing back to cover it, ladders and siege towers, and the whole army through once
/// it opens. The player can turn it off.
/// </summary>
public class ArmySiegeTests
{
    private const int Tps = Simulation.TicksPerSecond;
    // The enemy town: a town hall with its corner at (68, 60) inside a ring of wall from x 62 to 80 and z 54 to 72.
    private const int West = 62, East = 80, North = 54, South = 72;

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x},{z}");

    /// <summary>Player 0's town at (6, 6), player 1's walled town; <paramref name="gate"/> a gate in the ring, <paramref name="gap"/> a column left open.</summary>
    private static (Simulation Sim, Building Hall) Town(string wall = "wooden_wall", (int X, int Z)? gate = null, (int X, int Z)? gap = null)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        var home = Place(sim, 0, "town_hall", 6, 6);
        home.Stock[(int)Good.Wood] = 500;
        var hall = Place(sim, 1, "town_hall", 68, 60);
        foreach (var (x, z) in Ring())
        {
            if ((x, z) == gap) continue;
            Place(sim, 1, (x, z) == gate ? wall.Replace("wall", "gate") : wall, x, z);
        }
        return (sim, hall);
    }

    private static IEnumerable<(int X, int Z)> Ring()
    {
        for (int x = West; x <= East; x++) { yield return (x, North); yield return (x, South); }
        for (int z = North + 1; z < South; z++) { yield return (West, z); yield return (East, z); }
    }

    private static (Army Army, int[] Ids) Raise(Simulation sim, params string[] kinds)
    {
        var ids = new int[kinds.Length];
        for (int k = 0; k < kinds.Length; k++) ids[k] = sim.SpawnUnit(0, kinds[k], 30 + k % 3 * 2, 60 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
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

    [Fact]
    public void WalledOutTheArmyPicksOneBreachAndBreaksItTogether()
    {
        var (sim, hall) = Town();
        var (army, men) = Raise(sim, Enumerable.Repeat("spearman", 6).ToArray());
        Assert.True(army.Siege, "the siege plan is on for a new army");
        Until(sim, () => army.Step == SiegeStep.Breaching, 40, "breaching");
        var breach = sim.Buildings.Get(army.Breach)!;
        Assert.Equal(West, breach.X); // the face toward the army, on the shortest way to the hall
        Assert.InRange(breach.Z, North + 1, South - 1);
        sim.Step();
        var u = sim.Units;
        Assert.All(men, id => Assert.Equal(army.Breach, u.TargetBuilding[I(sim, id)]));
    }

    [Fact]
    public void WithRamsItGoesForAGateEvenAWayRound()
    {
        // The gate is on the north face, further than the west wall: worth it with rams, not without.
        var (sim, _) = Town(gate: (66, North));
        var (army, ids) = Raise(sim, "spearman", "spearman", "spearman", "battering_ram");
        Until(sim, () => army.Step == SiegeStep.Breaching, 60, "breaching");
        var breach = sim.Buildings.Get(army.Breach)!;
        Assert.Equal(BuildingKind.Gate, breach.Def.Kind);
        Until(sim, () => sim.Units.TargetBuilding[I(sim, ids[3])] == breach.Id, 5, "the ram on the gate");

        var (sim2, _) = Town(gate: (66, North));
        var (army2, _) = Raise(sim2, "spearman", "spearman", "spearman");
        Until(sim2, () => army2.Step == SiegeStep.Breaching, 60, "breaching");
        Assert.Equal(BuildingKind.Wall, sim2.Buildings.Get(army2.Breach)!.Def.Kind);
    }

    [Fact]
    public void ItPicksTheDamagedSectionOfTheWall()
    {
        var (sim, _) = Town("stone_wall");
        // Someone else's spearman has been hacking at one column of the west face.
        int hacker = sim.SpawnUnit(0, "spearman", 58, 69);
        var target = sim.Buildings.AtColumn(West, 69)!;
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { hacker }, target.Id));
        Until(sim, () => target.Health < target.MaxHealth * 9 / 10, 120, "the column damaged");
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { hacker }, 20, 110));
        var (army, _) = Raise(sim, Enumerable.Repeat("spearman", 4).ToArray());
        Until(sim, () => army.Step == SiegeStep.Breaching, 40, "breaching");
        Assert.Equal(target.Id, army.Breach);
    }

    [Fact]
    public void WithAWayRoundItSimplyAttacks()
    {
        var (sim, hall) = Town(gap: (East, 63));
        var (army, men) = Raise(sim, Enumerable.Repeat("spearman", 4).ToArray());
        Until(sim, () => army.Step == SiegeStep.WayIn, 40, "a way in found");
        Assert.Equal(0, army.Breach);
        Until(sim, () => men.Any(id => sim.Units.TargetBuilding[I(sim, id)] == hall.Id), 10, "going for the hall");
    }

    [Fact]
    public void ArchersCoverTheBreachFromBehindAndCatapultsShootTheTowerCoveringIt()
    {
        var (sim, _) = Town();
        var tower = Place(sim, 1, "watchtower", 64, 62);
        var (army, ids) = Raise(sim, "spearman", "spearman", "spearman", "archer", "archer", "catapult");
        Until(sim, () => army.Step == SiegeStep.Breaching, 60, "breaching");
        var breach = sim.Buildings.Get(army.Breach)!;
        Assert.True(breach.ColumnDistance(65, 63) <= ArmySystem.TowerCover, "every west section is covered by the tower");
        var u = sim.Units;
        Until(sim, () => u.TargetBuilding[I(sim, ids[5])] == tower.Id, 60, "the catapult on the tower");
        for (int t = 0; t < 10 * Tps; t++) sim.Step();
        foreach (int id in ids[3..5])
        {
            int i = I(sim, id);
            if (i < 0) continue;
            Assert.NotEqual(breach.Id, u.TargetBuilding[i]);
            Assert.True(breach.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) >= 3, "the archer stands back from the wall");
        }
    }

    [Fact]
    public void WithoutRamsItsSappersRaiseALadderByTheBreachAndTheSoldiersClimbIn()
    {
        var (sim, hall) = Town("stone_wall");
        var (army, ids) = Raise(sim, "spearman", "spearman", "spearman", "spearman", "sapper", "sapper");
        Until(sim, () => sim.Economy.Ladders.Any(l => l.Owner == 0), 60, "a ladder ordered");
        var ladder = sim.Economy.Ladders.First(l => l.Owner == 0);
        Assert.Equal(West, ladder.FaceX);
        Until(sim, () => army.Step == SiegeStep.Escalade, 60, "the ladder up");
        // Over the wall: a spearman gets inside the ring.
        var u = sim.Units;
        Until(sim, () => ids[..4].Any(id => I(sim, id) is var i and >= 0 && u.X[i].FloorToInt() > West && u.X[i].FloorToInt() < East
                                            && u.Z[i].FloorToInt() > North && u.Z[i].FloorToInt() < South && u.Y[i] <= 5), 90, "a spearman inside");
    }

    [Fact]
    public void ASiegeTowerJoinsTheArmyAndRollsUpBesideTheBreach()
    {
        var (sim, _) = Town("stone_wall");
        var (army, ids) = Raise(sim, "spearman", "spearman", "spearman", "siege_tower");
        Assert.Contains(ids[3], army.Members);
        Until(sim, () => sim.Economy.TowerLadder(ids[3]) != null, 120, "the tower's bridge down");
        Assert.Equal(ids[3], army.Tower);
        Until(sim, () => army.Step == SiegeStep.Escalade, 5, "climbing");
        var bridge = sim.Economy.TowerLadder(ids[3])!;
        Assert.True(sim.Buildings.Get(army.Breach)!.ColumnDistance(bridge.FaceX, bridge.FaceZ) <= ArmySystem.TowerReach, "beside the breach");
        var u = sim.Units;
        Until(sim, () => ids[..3].Any(id => I(sim, id) is var i and >= 0 && u.X[i].FloorToInt() > West && u.X[i].FloorToInt() < East
                                            && u.Z[i].FloorToInt() > North && u.Z[i].FloorToInt() < South && u.Y[i] <= 5), 90, "a spearman inside");
    }

    [Fact]
    public void OnceTheBreachFallsTheWholeArmyPoursThrough()
    {
        var (sim, hall) = Town("barrier");
        var (army, men) = Raise(sim, Enumerable.Repeat("spearman", 6).ToArray());
        Until(sim, () => army.Step == SiegeStep.Breaching, 40, "breaching");
        Until(sim, () => army.Step == SiegeStep.Pouring, 120, "pouring through");
        Until(sim, () => men.Count(id => I(sim, id) >= 0 && sim.Units.TargetBuilding[I(sim, id)] == hall.Id) >= 4, 10, "the army at the hall");
    }

    [Fact]
    public void TurnedOffTheArmyAttacksAsBeforeAndTheCommandIsLogged()
    {
        var (sim, hall) = Town();
        var (army, men) = Raise(sim, Enumerable.Repeat("spearman", 4).ToArray());
        sim.Schedule(sim.Tick, new ArmySiegeCommand(0, army.Id, false));
        sim.Step();
        Assert.False(army.Siege);
        for (int t = 0; t < 40 * Tps; t++) sim.Step();
        Assert.Equal(SiegeStep.None, army.Step);
        Assert.Equal(0, army.Breach);

        var log = new CommandLog { Seed = 1, SizeX = 128, SizeY = 16, SizeZ = 128 };
        log.Add(1, new ArmySiegeCommand(0, 1, false));
        log.Add(2, new ArmySiegeCommand(0, 1, true));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(log.Commands.Select(c => c.Command), back.Commands.Select(c => c.Command));
    }

    [Fact]
    public void ASiegeIsTheSameEveryTime()
    {
        ulong Play()
        {
            var (sim, _) = Town(gate: (66, North));
            Raise(sim, "spearman", "spearman", "archer", "battering_ram", "catapult", "sapper");
            for (int t = 0; t < 60 * Tps; t++) sim.Step();
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void ASoldierSentAtTheFarSideOfARingOfWallGoesRoundToItsOuterFace()
    {
        // The north wall seen from the west: its inner face is a column nearer than its outer one, but shut in.
        var (sim, _) = Town("stone_wall");
        int id = sim.SpawnUnit(0, "spearman", 34, 56);
        var wall = sim.Buildings.AtColumn(70, North)!;
        int health = wall.Health;
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, new[] { id }, wall.Id));
        Until(sim, () => wall.Health < health, 60, "the wall struck");
        Assert.True(sim.Units.Z[I(sim, id)].FloorToInt() < North, "from outside the ring");
    }

    [Fact]
    public void ABreachNobodyCanGetAtIsGivenUpForAnother()
    {
        var (sim, _) = Town("stone_wall", gate: (71, North));
        // Rock heaped high all along the gate's outer face: nowhere to stand by it from outside.
        TestWorlds.Box(sim.World, 66, 4, North - 3, 76, 9, North - 1, BlockType.Bedrock);
        var (army, _) = Raise(sim, "spearman", "spearman", "spearman", "spearman", "battering_ram");
        Until(sim, () => army.Step == SiegeStep.Breaching, 60, "breaching");
        int first = army.Breach;
        Until(sim, () => army.Breach != first && army.Breach != 0, ArmySystem.UnreachedSeconds + 30, "another breach");
        Assert.Contains(first, army.Unreached);
        Until(sim, () => sim.Buildings.Get(army.Breach) is { } b && b.LastHitBy == 0, 60, "the new breach struck");
    }
}
