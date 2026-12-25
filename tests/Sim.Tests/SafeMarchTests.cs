using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Safe marches (see "Safe marches" under Armies in docs/rules.md, <c>ArmySystem.Route.cs</c>): an army marching far goes
/// round the lairs, camps and enemy towns its player knows of rather than through them; the general gathers and falls back
/// clear of them, and after a failed attack recovers at a safe place and comes back stronger.
/// </summary>
public class SafeMarchTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation World(bool fog = false)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 200, 3));
        sim.Fog = fog;
        sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 96);
        return sim;
    }

    private static Army Form(Simulation sim, int men, int x, int z, string unit = "spearman")
    {
        var ids = new int[men];
        for (int k = 0; k < men; k++) ids[k] = sim.SpawnUnit(0, unit, x + k % 3 * 2, z + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(0, ids, 0));
        sim.Step();
        return sim.Armies.Of(ids[0])!;
    }

    private static void Goal(Simulation sim, Army a, ArmyGoal goal, int x, int z)
    {
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, a.Id, goal, x, z));
        sim.Run(2 * Tps);
    }

    private static long Dist2(int x0, int z0, int x1, int z1) => (long)(x0 - x1) * (x0 - x1) + (long)(z0 - z1) * (z0 - z1);

    [Fact]
    public void AnArmyMarchingPastALairItKnowsOfGoesRoundItAndGetsThere()
    {
        var sim = World();
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 100, 100)!;
        var peril = sim.Armies.Perils(0).Single(p => p.X == lair.X && p.Z == lair.Z);
        var a = Form(sim, 6, 30, 100);
        Goal(sim, a, ArmyGoal.Hold, 175, 100);
        Assert.True(a.ViaX >= 0, "a waypoint round the lair");
        Assert.True(Dist2(a.ViaX, a.ViaZ, lair.X, lair.Z) > (long)peril.R * peril.R);
        long nearest = long.MaxValue;
        for (int t = 0; t < 150 * Tps && Dist2(a.PosX, a.PosZ, a.StandX, a.StandZ) > 8 * 8; t++)
        {
            sim.Step();
            nearest = Math.Min(nearest, Dist2(a.PosX, a.PosZ, lair.X, lair.Z));
        }
        Assert.True(Dist2(a.PosX, a.PosZ, a.StandX, a.StandZ) <= 8 * 8, $"got there (at {a.PosX},{a.PosZ})");
        // It never came within the pack's chase of the den, and lost nobody to it.
        Assert.True(nearest > (long)lair.Monster.Lair!.Leash * lair.Monster.Lair.Leash, $"came within {Math.Sqrt(nearest):0} of the den");
        Assert.Equal(6, a.Count);
    }

    [Fact]
    public void ALairItHasNotSeenOrIsGoingToIsNotGoneRound()
    {
        var sim = World(fog: true);
        sim.Monsters.Place(sim.Content.Unit("wolf"), 100, 100);
        var a = Form(sim, 4, 30, 100);
        Assert.Empty(sim.Armies.Perils(0)); // never seen
        Goal(sim, a, ArmyGoal.Hold, 175, 100);
        Assert.Equal(-1, a.ViaX);

        var open = World();
        var lair = open.Monsters.Place(open.Content.Unit("wolf"), 100, 100)!;
        var b = Form(open, 4, 30, 100);
        Goal(open, b, ArmyGoal.ClearLairs, lair.X, lair.Z);
        Assert.Equal(-1, b.ViaX); // where it is going
    }

    [Fact]
    public void AnEnemyTownOnTheWayIsGoneRoundUnlessItIsTheTownItAttacks()
    {
        var sim = World();
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 98, 98)!;
        var a = Form(sim, 4, 30, 100);
        Goal(sim, a, ArmyGoal.Hold, 175, 100);
        Assert.True(a.ViaX >= 0);
        Assert.True(Dist2(a.ViaX, a.ViaZ, 100, 100) > (long)ArmySystem.TownPeril * ArmySystem.TownPeril);
        var b = Form(sim, 4, 30, 110);
        Goal(sim, b, ArmyGoal.AttackTown, 100, 100);
        Assert.Equal(-1, b.ViaX);
    }

    [Fact]
    public void TheDetourIsClearOfEveryDangerAndNoneIsNeededForAClearWay()
    {
        var sim = World();
        var perils = new System.Collections.Generic.List<Peril> { new(100, 100, 30), new(100, 150, 20) };
        Assert.Null(sim.Armies.Detour(perils, 20, 20, 180, 20, out _));
        var via = sim.Armies.Detour(perils, 20, 100, 180, 100, out int round);
        Assert.Equal(0, round);
        Assert.NotNull(via);
        Assert.False(ArmySystem.InPeril(perils, via!.Value.X, via.Value.Z));
        // The way round the first danger goes to the side away from the second.
        Assert.True(via.Value.Z < 100);
        // Too short a march goes straight.
        Assert.Null(sim.Armies.Detour(perils, 60, 100, 75, 100, out _));
    }

    [Fact]
    public void TheGeneralsArmiesGatherClearOfALairByTheWayToTheTown()
    {
        var sim = World();
        var theirs = sim.Economy.PlaceFinished(1, sim.Content.Building("town_hall"), 160, 96)!;
        int tx = (theirs.X + theirs.MaxX) / 2, tz = (theirs.Z + theirs.MaxZ) / 2;
        // A lair right where they would gather, 56 columns short of the town.
        sim.Monsters.Place(sim.Content.Unit("wolf"), tx - ArmySystem.StageBack, tz);
        var a = Form(sim, 4, 40, 90);
        var b = Form(sim, 4, 40, 110);
        sim.Schedule(sim.Tick, new ArmyGeneralCommand(0, new[] { a.Id, b.Id }, true));
        sim.Schedule(sim.Tick, new GeneralCommand(0, WarStrategy.TakeTown, tx, tz));
        sim.Run(3 * Tps);
        var g = sim.Armies.GeneralOf(0)!;
        var perils = sim.Armies.Perils(0).Where(p => Dist2(p.X, p.Z, tx, tz) > ArmySystem.TownRadius * ArmySystem.TownRadius).ToList();
        Assert.NotEmpty(perils);
        Assert.False(ArmySystem.InPeril(perils, g.StageX, g.StageZ), $"gathers at {g.StageX},{g.StageZ}");
    }

    [Fact]
    public void WithTheLastArmyGoneTheGeneralSaysSo()
    {
        var sim = World();
        var a = Form(sim, 2, 40, 90);
        sim.Schedule(sim.Tick, new ArmyGeneralCommand(0, new[] { a.Id }, true));
        sim.Run(3 * Tps);
        var g = sim.Armies.GeneralOf(0)!;
        Assert.Equal(GeneralNote.Guarding, g.Note);
        // Its soldiers taken out of it: the army is gone, and with it the last army anywhere.
        sim.Schedule(sim.Tick, new ArmyCommand(0, a.Members.ToArray(), -1));
        sim.Run(5 * Tps);
        Assert.Empty(sim.Armies.All);
        Assert.Equal(GeneralNote.NoArmies, g.Note);
    }

    [Fact]
    public void BeastsThatFallOnAMarchMeetTheWholeArmyAndTheSpotIsGoneRoundAfter()
    {
        // A wolf pack nobody has seen, by the way: the army marches into it blind.
        var sim = World(fog: true);
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 100, 104)!;
        var a = Form(sim, 9, 30, 100);
        Goal(sim, a, ArmyGoal.Hold, 175, 100);
        Assert.Equal(-1, a.ViaX); // nothing known on the way
        bool closed = false;
        for (int t = 0; t < 150 * Tps && Dist2(a.PosX, a.PosZ, a.StandX, a.StandZ) > 8 * 8; t++)
        {
            sim.Step();
            closed |= a.ClosingRanks;
        }
        // Set upon, it closed ranks and fought the pack together, then marched on and got there.
        Assert.True(closed, "closed ranks against the pack");
        Assert.True(Dist2(a.PosX, a.PosZ, a.StandX, a.StandZ) <= 8 * 8, $"got there (at {a.PosX},{a.PosZ})");
        Assert.False(a.ClosingRanks);
        // The spot is remembered: the next army sent that way goes round it.
        Assert.Equal(1, sim.Armies.FeltCount(0));
        var felt = sim.Armies.Perils(0).Single();
        Assert.True(Dist2(felt.X, felt.Z, lair.X, lair.Z) <= 20 * 20, $"felt at {felt.X},{felt.Z}");
        var b = Form(sim, 4, 30, 100);
        Goal(sim, b, ArmyGoal.Hold, 175, 100);
        Assert.True(b.ViaX >= 0, "a waypoint round where the beasts struck");
        Assert.True(Dist2(b.ViaX, b.ViaZ, felt.X, felt.Z) > (long)felt.R * felt.R);
        // Forgotten after a while.
        sim.Run(ArmySystem.FeltSeconds * Tps);
        Assert.Equal(0, sim.Armies.FeltCount(0));
    }

    [Fact]
    public void SoldiersMarchedByHandAreLeftToTheirFate()
    {
        // The frontier stays dangerous for a player who marches blind: only armies' own marches close ranks and remember.
        var sim = World(fog: true);
        sim.Monsters.Place(sim.Content.Unit("wolf"), 100, 104);
        var ids = new int[9];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(0, "spearman", 30 + k % 3 * 2, 100 + k / 3 * 2);
        sim.Schedule(sim.Tick, new MoveCommand(0, ids, 175, 100));
        sim.Run(60 * Tps);
        Assert.Equal(0, sim.Armies.FeltCount(0));
        Assert.Empty(sim.Armies.Perils(0).Where(p => p.R == ArmySystem.FeltRadius));
    }
}
