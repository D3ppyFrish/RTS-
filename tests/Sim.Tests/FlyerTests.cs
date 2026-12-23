using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The players' flyers (see "Flyers" under Combat in docs/rules.md): the glider, anyone's scout over the walls, and the
/// Orcs' skyreaver, a raider from the sky. They are trained at the barracks, fly over walls as the harpies do, dive on
/// workers, casters and siege engines, and are shot down by archers at double damage; archers turn on them first, an army's
/// flyers hunt the enemy's soft targets, and an army set to counter answers them with archers.
/// </summary>
public class FlyerTests
{
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int x = 128, int y = 32, int z = 128) => TestWorlds.Sim(TestWorlds.Flat(x, y, z, 3));
    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static Building Place(Simulation sim, int player, string def, int x, int z) =>
        sim.Economy.PlaceFinished(player, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit");

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    /// <summary>A stone ring 8 high round (40..88, 40..88), every column of it.</summary>
    private static void Ring(Simulation sim)
    {
        var w = sim.World;
        for (int a = 40; a <= 88; a++)
        for (int y = 3; y <= 10; y++)
        {
            w.Set(a, y, 40, BlockType.Stone);
            w.Set(a, y, 88, BlockType.Stone);
            w.Set(40, y, a, BlockType.Stone);
            w.Set(88, y, a, BlockType.Stone);
        }
    }

    [Fact]
    public void GlidersAndSkyreaversAreTrainedFlyers()
    {
        var db = ContentDb.Default;
        var glider = db.Unit("glider");
        var reaver = db.Unit("skyreaver");
        foreach (var d in new[] { glider, reaver })
        {
            Assert.Equal(UnitRole.Flyer, d.Role);
            Assert.True(d.Flies);
            Assert.False(d.Flight!.Snatch);
            Assert.Equal("barracks", d.TrainedAt?.Id);
        }
        Assert.Null(glider.Faction);
        Assert.Equal("orcs", reaver.Faction?.Id);
        Assert.Equal("gliding", glider.Requires.Single().Id);
        Assert.Equal("orc_skyreavers", reaver.Requires.Single().Id);
        Assert.Equal("gliding", db.Tech("orc_skyreavers").Requires.Single().Id);
        // Archers beat flyers; flyers beat workers, casters and siege engines, and are no good against buildings.
        var rules = db.Combat;
        Assert.True(rules.StrongAgainst(UnitRole.Ranged, UnitRole.Flyer));
        Assert.True(rules.StrongAgainst(UnitRole.Flyer, UnitRole.Caster));
        Assert.True(rules.StrongAgainst(UnitRole.Flyer, UnitRole.Siege));
        Assert.True(rules.StrongAgainst(UnitRole.Flyer, UnitRole.Worker));
        Assert.False(rules.StrongAgainst(UnitRole.Flyer, UnitRole.LineInfantry));
        Assert.False(rules.StrongAgainstStructures(UnitRole.Flyer));
    }

    [Fact]
    public void OnlyOrcsTrainSkyreaversAndGlidersNeedGliding()
    {
        var sim = Flat();
        sim.SetFaction(0, "settlers");
        sim.SetFaction(1, "orcs");
        var db = sim.Content;
        Assert.False(sim.Economy.Unlocked(0, db.Unit("glider")));
        sim.Economy.Grant(0, db.Tech("tools"));
        sim.Economy.Grant(0, db.Tech("gliding"));
        Assert.True(sim.Economy.Unlocked(0, db.Unit("glider")));
        Assert.False(sim.Economy.Unlocked(0, db.Unit("skyreaver")));
        sim.Economy.Grant(1, db.Tech("tools"));
        sim.Economy.Grant(1, db.Tech("gliding"));
        Assert.False(sim.Economy.Unlocked(1, db.Unit("skyreaver")));
        sim.Economy.Grant(1, db.Tech("orc_skyreavers"));
        Assert.True(sim.Economy.Unlocked(1, db.Unit("skyreaver")));
    }

    /// <summary>A glider trained at the barracks takes off and flies over a stone ring to where it was sent, a spearman gets nowhere.</summary>
    [Fact]
    public void AGliderTrainedAtTheBarracksFliesOverTheWalls()
    {
        var sim = Flat();
        sim.TestMode = true;
        var hall = Place(sim, 0, "town_hall", 8, 8);
        for (int g = 0; g < Goods.Count; g++) hall.Stock[g] = 1000;
        var barracks = Place(sim, 0, "barracks", 8, 24);
        Ring(sim);
        sim.Economy.Grant(0, sim.Content.Tech("tools"));
        sim.Economy.Grant(0, sim.Content.Tech("gliding"));
        sim.Schedule(sim.Tick, new TrainCommand(0, barracks.Id, "glider"));
        int glider = 0;
        RunUntil(sim, () =>
        {
            var u = sim.Units;
            for (int i = 0; i < u.Count; i++)
                if (u.Owner[i] == 0 && sim.Content.Units[u.Def[i]].Id == "glider") glider = u.Id[i];
            return glider != 0;
        }, 40 * Tps, "a glider is trained");
        int spear = sim.SpawnUnit(0, "spearman", 20, 36);
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { glider }, 64, 64));
        sim.Schedule(sim.Tick, new MoveCommand(0, new[] { spear }, 64, 64));
        int highest = 0;
        RunUntil(sim, () =>
        {
            int i = Index(sim, glider);
            highest = Math.Max(highest, sim.Units.Y[i]);
            return sim.Units.Order[i] == UnitOrder.Idle && Math.Abs(sim.Units.X[i].FloorToInt() - 64) <= 2;
        }, 40 * Tps, "the glider flies into the ring");
        Assert.True(highest > 11, $"flew at {highest}"); // over the wall's top
        int s = Index(sim, spear);
        Assert.True(sim.Units.X[s] < Fix64.FromInt(40) || sim.Units.Z[s] < Fix64.FromInt(40), "the spearman stays outside");
    }

    /// <summary>Archers shoot a glider down passing over them at double damage; spearmen cannot touch it.</summary>
    [Fact]
    public void ArchersShootGlidersDownSpearmenCannotReachThem()
    {
        int Flown(string troop)
        {
            var sim = Flat();
            for (int k = 0; k < 4; k++) sim.SpawnUnit(1, troop, 60 + (k % 2) * 2, 40 + k * 4);
            int glider = sim.SpawnUnit(0, "glider", 61, 10);
            sim.Units.Y[Index(sim, glider)] = 10;
            sim.Schedule(sim.Tick, new MoveCommand(0, new[] { glider }, 61, 100));
            for (int t = 0; t < 14 * Tps && Index(sim, glider) >= 0; t++) sim.Step();
            int j = Index(sim, glider);
            return j < 0 ? 0 : sim.Units.Hp[j];
        }
        int max = ContentDb.Default.Unit("glider").MaxHp;
        Assert.Equal(max, Flown("spearman"));
        Assert.True(Flown("archer") < max / 2, "archers bring it down or nearly");
    }

    /// <summary>Sent at a worker inside a stone ring, a skyreaver flies over the wall, dives on it and kills it.</summary>
    [Fact]
    public void ASkyreaverRaidsWorkersBehindTheWalls()
    {
        var sim = Flat();
        sim.SetFaction(0, "orcs");
        Ring(sim);
        int worker = sim.SpawnUnit(1, "worker", 64, 64);
        int reaver = sim.SpawnUnit(0, "skyreaver", 20, 20);
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { reaver }, worker));
        int lowest = int.MaxValue;
        RunUntil(sim, () =>
        {
            int i = Index(sim, reaver);
            if (sim.Units.X[i] > Fix64.FromInt(42)) lowest = Math.Min(lowest, sim.Units.Y[i]);
            return !sim.Units.Exists(worker);
        }, 40 * Tps, "the skyreaver kills the worker behind the wall");
        Assert.Equal(4, lowest); // it came down to the worker's level (on the ground at 3) to strike
        Assert.True(sim.Units.Exists(reaver));
    }

    /// <summary>After a blow a skyreaver stays down a moment, long enough for the spearmen it dives on to strike back.</summary>
    [Fact]
    public void AFlyerStaysLowAfterABlow()
    {
        var sim = Flat();
        sim.SetFaction(0, "orcs");
        int spear = sim.SpawnUnit(1, "spearman", 64, 64);
        sim.SpawnUnit(1, "spearman", 65, 64);
        int reaver = sim.SpawnUnit(0, "skyreaver", 64, 40);
        sim.Units.Y[Index(sim, reaver)] = 10;
        sim.Schedule(sim.Tick, new AttackCommand(0, new[] { reaver }, spear));
        int max = sim.MaxHpOf(Index(sim, reaver));
        bool low = false;
        RunUntil(sim, () =>
        {
            int i = Index(sim, reaver);
            if (sim.Units.Low[i] > 0) low = true;
            return sim.Units.Hp[i] < max;
        }, 30 * Tps, "the spearmen strike the skyreaver");
        Assert.True(low, "it stayed low after its blow");
    }

    /// <summary>With battle sense an archer turns on a flyer overhead before a spearman nearer to it on the ground.</summary>
    [Fact]
    public void ArchersShootTheFlyerFirst()
    {
        var sim = Flat();
        int archer = sim.SpawnUnit(0, "archer", 60, 60);
        sim.Schedule(sim.Tick, new StanceCommand(0, new[] { archer }, UnitStance.Hold));
        int spear = sim.SpawnUnit(1, "spearman", 60, 64);
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { spear }, UnitStance.Hold));
        // The glider flies over, on its way somewhere else, 9 levels up.
        int glider = sim.SpawnUnit(1, "glider", 60, 66);
        sim.Units.Y[Index(sim, glider)] = 12;
        sim.Schedule(sim.Tick, new MoveCommand(1, new[] { glider }, 60, 120));
        RunUntil(sim, () => sim.Units.Target[Index(sim, archer)] != 0, Tps, "the archer picks a target");
        Assert.Equal(glider, sim.Units.Target[Index(sim, archer)]);
    }

    /// <summary>An army set to counter that has seen enemy flyers trains its losses again as archers.</summary>
    [Fact]
    public void ACounterArmyAnswersFlyersWithArchers()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.TestMode = true;
        var hall = Place(sim, 0, "town_hall", 10, 10);
        for (int g = 0; g < Goods.Count; g++) hall.Stock[g] = 5000;
        var barracks = Place(sim, 0, "barracks", 10, 30);
        sim.Economy.Grant(0, sim.Content.Tech("archery"));
        sim.Economy.Grant(0, sim.Content.Tech("horse_breeding"));
        var men = new int[4];
        for (int k = 0; k < men.Length; k++) men[k] = sim.SpawnUnit(0, "spearman", 30 + k * 2, 30);
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All);
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.Hold, 30, 30));
        sim.Schedule(sim.Tick, new ArmyRallyCommand(0, barracks.Id, army.Id));
        sim.Schedule(sim.Tick, new ArmyCounterCommand(0, army.Id, true));
        sim.Step();
        for (int k = 0; k < 4; k++) sim.SpawnUnit(1, "glider", 110 + k, 115);
        sim.Run(2 * Tps);
        Assert.Equal(4, sim.Armies.Seen(0)[(int)UnitRole.Flyer]);
        sim.Schedule(sim.Tick, new SandboxUnitsCommand(0, new[] { men[0] }, SandboxAction.Kill));
        RunUntil(sim, () => barracks.Queue.Count > 0, 4 * Tps, "a loss is trained again");
        Assert.Equal("archer", sim.Content.Units[barracks.Queue[0]].Id);
        Assert.Equal((UnitRole.Flyer, 4), sim.Armies.BeatenBy(UnitRole.Ranged, sim.Armies.Seen(0)));
    }

    /// <summary>The flight rules are the same every run: a glider raid over a wall gives the same hash.</summary>
    [Fact]
    public void FlyersAreDeterministic()
    {
        ulong Run()
        {
            var sim = Flat();
            Ring(sim);
            for (int k = 0; k < 3; k++) sim.SpawnUnit(1, "worker", 60 + k * 3, 64);
            sim.SpawnUnit(1, "archer", 70, 70);
            var gliders = Enumerable.Range(0, 4).Select(k => sim.SpawnUnit(0, "glider", 20 + k * 2, 20)).ToArray();
            sim.Schedule(sim.Tick, new AttackMoveCommand(0, gliders, 64, 64));
            sim.Run(30 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }
}
