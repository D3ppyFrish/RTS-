using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Wake the wood, the Elves' treants (see "The Elves" in docs/rules.md): heavy fighters of living wood that heal while
/// they stand rooted (<see cref="UnitDef.Rooted"/>) and fall as trees (<see cref="UnitDef.FallsAsTree"/>,
/// <c>CombatSystem.Treants.cs</c>).
/// </summary>
public class TreantTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Elves = 1;

    private static Simulation Flat(int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 24, size, Ground));
        sim.Fog = false;
        sim.SetFaction(Elves, "elves");
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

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
    public void TreantsAreTheElvesHeavyInfantryAndNeedWakeTheWood()
    {
        var db = ContentDb.Default;
        var treant = db.Unit("treant");
        Assert.Equal("elves", treant.Faction!.Id);
        Assert.Equal(UnitRole.HeavyInfantry, treant.Role);
        Assert.Equal(3, treant.Rooted);
        Assert.True(treant.FallsAsTree);
        Assert.False(treant.Bleeds); // wood
        Assert.False(treant.InStart);
        Assert.Equal("barracks", treant.TrainedAt!.Id);
        Assert.True(treant.Speed < db.Unit("glade_warden").Speed);
        Assert.True(treant.MaxHp > db.Unit("glade_warden").MaxHp * 2);
        var wake = db.Tech("elf_treants");
        Assert.Equal("elves", wake.Faction!.Id);
        Assert.Contains(wake, treant.Requires);
        Assert.Contains("elf_treants", AiPlayer.TechOrder);
        Assert.Contains("elf_treants", AiPlayer.HardTechOrder);
        foreach (var u in db.Units)
            if (u != treant && u.Id != "elder_treant") Assert.True(u.Rooted == 0 && !u.FallsAsTree, u.Id); // the elder treant, a colossus, takes root too

        var sim = Flat();
        var hall = sim.Economy.PlaceFinished(Elves, sim.Content.Building("town_hall"), 4, 4)!;
        var barracks = sim.Economy.PlaceFinished(Elves, sim.Content.Building("barracks"), 20, 4)!;
        foreach (var g in Goods.All) hall.Stock[(int)g] = 500;
        treant = sim.Content.Unit("treant");
        Assert.False(sim.Economy.Unlocked(Elves, treant));
        sim.Economy.Grant(Elves, sim.Content.Tech("elf_treants"));
        Assert.True(sim.Economy.Unlocked(Elves, treant));
        Assert.False(sim.Economy.Unlocked(Settlers, treant)); // the Elves' own
        sim.Schedule(0, new TrainCommand(Elves, barracks.Id, "treant"));
        RunUntil(sim, () => Enumerable.Range(0, sim.Units.Count).Any(i => sim.Units.Def[i] == treant.Index), 60 * Tps, "the treant's training");
    }

    /// <summary>
    /// A treant standing its ground takes root and heals 3% a second even in the thick of a fight; one on the move does
    /// not heal at all while it fights.
    /// </summary>
    [Fact]
    public void ATreantStandingItsGroundHealsEvenInAFight()
    {
        var sim = Flat();
        int rooted = sim.SpawnUnit(Elves, "treant", 20, 20);
        int walker = sim.SpawnUnit(Elves, "treant", 20, 60);
        var u = sim.Units;
        u.Hp[Index(sim, rooted)] = u.Hp[Index(sim, walker)] = 100;
        sim.Schedule(0, new MoveCommand(Elves, new[] { walker }, 90, 60));
        sim.Run(2 * Tps); // the rooted one's first look, the walker under way
        int rootedFrom = u.Hp[Index(sim, rooted)], walkerFrom = u.Hp[Index(sim, walker)];
        for (int t = 0; t < 5 * Tps; t++)
        {
            // Both in the fight all along: no resting recovery.
            u.LastFight[Index(sim, rooted)] = u.LastFight[Index(sim, walker)] = sim.Tick;
            sim.Step();
        }
        Assert.True(sim.Combat.TakenRoot(Index(sim, rooted)));
        Assert.False(sim.Combat.TakenRoot(Index(sim, walker)));
        int healed = u.Hp[Index(sim, rooted)] - rootedFrom;
        Assert.InRange(healed, 4 * 6, 5 * 6); // 6 a second (3% of 200), four or five looks in 5 seconds
        Assert.Equal(walkerFrom, u.Hp[Index(sim, walker)]);
        Assert.True(sim.Units.X[Index(sim, walker)] > Fix64.FromInt(30)); // it did walk
    }

    /// <summary>
    /// A treant that falls leaves a full-grown tree where it lay; other units leave none, and none grows where a unit
    /// stands in the way.
    /// </summary>
    [Fact]
    public void ATreantFallsAsATree()
    {
        var sim = Flat();
        int treant = sim.SpawnUnit(Elves, "treant", 40, 40);
        int spearman = sim.SpawnUnit(Settlers, "spearman", 42, 40);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 40, 70);
        int spearman2 = sim.SpawnUnit(Settlers, "spearman", 42, 70);
        Assert.False(BlockInfo.IsTrunk(sim.World.Get(40, Stand, 40)));
        sim.Units.Hp[Index(sim, treant)] = 1;
        sim.Units.Hp[Index(sim, warden)] = 1;
        sim.Units.Hp[Index(sim, spearman)] = sim.Units.Hp[Index(sim, spearman2)] = 10000;
        sim.Schedule(0, new AttackCommand(Settlers, new[] { spearman }, treant));
        sim.Schedule(0, new AttackCommand(Settlers, new[] { spearman2 }, warden));
        RunUntil(sim, () => Index(sim, treant) < 0 && Index(sim, warden) < 0, 20 * Tps, "both fall");
        var (x0, z0, _) = Trees.Footprint(sim.World, 40, 40);
        Assert.True(BlockInfo.IsTrunk(sim.World.Get(x0, Stand, z0)), "a tree where the treant fell");
        Assert.Equal(1, sim.Combat.TreesFallen);
        for (int y = Stand; y < Stand + 4; y++) Assert.Equal(BlockType.Wood, sim.World.Get(x0, y, z0));
        for (int x = 36; x <= 46; x++)
        for (int z = 66; z <= 74; z++)
            Assert.False(BlockInfo.IsTrunk(sim.World.Get(x, Stand, z)), "no tree where the warden fell");

        // A treant that falls with someone standing on its spot leaves no tree then (see AFallenTreantsTreeWaitsForRoom).
        var crowd = Flat();
        int t2 = crowd.SpawnUnit(Elves, "treant", 40, 40);
        crowd.SpawnUnit(Elves, "glade_warden", 40, 40);
        int s3 = crowd.SpawnUnit(Settlers, "spearman", 42, 40);
        crowd.Units.Hp[Index(crowd, t2)] = 1;
        crowd.Units.Hp[Index(crowd, s3)] = 10000;
        crowd.Schedule(0, new AttackCommand(Settlers, new[] { s3 }, t2));
        RunUntil(crowd, () => Index(crowd, t2) < 0, 20 * Tps, "the treant falls");
        Assert.Equal(0, crowd.Combat.TreesFallen);
    }

    /// <summary>A treant cut down with someone standing on its spot springs up as a tree once they move off it.</summary>
    [Fact]
    public void AFallenTreantsTreeWaitsForRoom()
    {
        var sim = Flat();
        int treant = sim.SpawnUnit(Elves, "treant", 40, 40);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 40, 40);
        int spearman = sim.SpawnUnit(Settlers, "spearman", 42, 40);
        sim.Units.Hp[Index(sim, treant)] = 1;
        sim.Units.Hp[Index(sim, spearman)] = sim.Units.Hp[Index(sim, warden)] = 10000;
        sim.Schedule(0, new AttackCommand(Settlers, new[] { spearman }, treant));
        RunUntil(sim, () => Index(sim, treant) < 0, 20 * Tps, "the treant falls");
        Assert.Equal(0, sim.Combat.TreesFallen);
        sim.Schedule(sim.Tick, new MoveCommand(Elves, new[] { warden }, 40, 60));
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { spearman }, 60, 40));
        RunUntil(sim, () => sim.Combat.TreesFallen > 0, CombatSystem.FallenWait, "a tree once the ground clears");
        var (x0, z0, _) = Trees.Footprint(sim.World, 40, 40);
        Assert.True(BlockInfo.IsTrunk(sim.World.Get(x0, Stand, z0)), "a tree where the treant fell");
    }

    /// <summary>Rooting is part of the state: the same runs hash the same.</summary>
    [Fact]
    public void RootingIsDeterministic()
    {
        ulong Run()
        {
            var sim = Flat();
            int t = sim.SpawnUnit(Elves, "treant", 40, 40);
            int s = sim.SpawnUnit(Settlers, "spearman", 42, 40);
            sim.Units.Hp[Index(sim, t)] = 60;
            sim.Schedule(0, new AttackCommand(Settlers, new[] { s }, t));
            sim.Run(15 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
