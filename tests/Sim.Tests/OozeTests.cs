using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Automation;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Oozes (CombatSystem.Oozes.cs, MonsterSystem.Oozes.cs): pools in the swamps well up great oozes that creep on the towns.
/// Killed by a blade, a shot or a blow an ooze splits into smaller ones (great ooze, two oozes, four oozelings); fire and
/// magic hurt it twice over and burn it away whole. It swallows whom it strikes if they are small enough, carries them
/// along and digests them, unless it is killed first and they fall out. It eats through walls.
/// </summary>
public class OozeTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Ground = 6;

    private static Simulation Flat()
    {
        var w = TestWorlds.Flat(96, 24, 96, Ground);
        return TestWorlds.Sim(w);
    }

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z)
    {
        int id = sim.SpawnUnit(owner, unit, x, z);
        Assert.True(id > 0);
        return id;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static int Count(Simulation sim, string unit)
    {
        var u = sim.Units;
        int n = 0, def = sim.Content.Unit(unit).Index;
        for (int i = 0; i < u.Count; i++)
            if (u.Def[i] == def) n++;
        return n;
    }

    [Fact]
    public void GreatOozesSplitIntoOozesAndOozelingsAndPoolInTheSwamp()
    {
        var db = ContentDb.Default;
        var great = db.Unit("great_ooze");
        var ooze = db.Unit("ooze");
        var ling = db.Unit("oozeling");
        Assert.Same(ooze, great.Ooze!.Splits);
        Assert.Same(ling, ooze.Ooze!.Splits);
        Assert.Null(ling.Ooze!.Splits);
        Assert.Equal((2, 90, 4, 400, 200), (great.Ooze.Pieces, great.Ooze.Engulf, great.Ooze.Digest, great.Ooze.Corrode, great.Ooze.Burns));
        Assert.Equal(0, ling.Ooze.Engulf);
        var lair = great.Lair!;
        Assert.Equal(Biome.Swamp, lair.Biome);
        Assert.Same(db.Building("ooze_pool"), lair.Totem);
        Assert.NotNull(lair.Raid);
        Assert.Same(db.Relic("quivering_core"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        Assert.Contains(great, db.WildMonsters);
        Assert.Null(ooze.Lair);
        Assert.Null(ling.Lair);
    }

    [Fact]
    public void AnOozeCannotSplitIntoSomethingThatIsNotAUnit()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"splits\": \"oozeling\"", "\"splits\": \"jelly\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("\"splits\" is \"jelly\", which is not a unit"));
    }

    /// <summary>A blade's kill splits a great ooze into two oozes at full health; theirs into two oozelings each; those just die.</summary>
    [Fact]
    public void BladesSplitOozesSmallerEachTime()
    {
        var sim = Flat();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 40, 40);
        sim.Units.Hp[sim.Units.IndexOf(g)] = 1;
        int spear = Spawn(sim, Settlers, "spearman", 41, 40);
        sim.Units.Hp[sim.Units.IndexOf(spear)] = 100000; // it lives through the fight
        RunUntil(sim, () => sim.Units.IndexOf(g) < 0, 10 * Tps, "the spearman kills the great ooze");
        Assert.Equal(2, Count(sim, "ooze"));
        Assert.Equal(1, sim.Combat.OozesSplit);
        var u = sim.Units;
        int oozeDef = sim.Content.Unit("ooze").Index;
        for (int i = 0; i < u.Count; i++)
            if (u.Def[i] == oozeDef)
            {
                Assert.Equal(sim.MaxHpOf(i), u.Hp[i]);
                Assert.Equal(Simulation.WildPlayer, u.Owner[i]);
            }
        // Cut the oozes down too: four oozelings, then nothing.
        for (int i = 0; i < u.Count; i++)
            if (u.Def[i] == oozeDef) u.Hp[i] = 1;
        RunUntil(sim, () => Count(sim, "ooze") == 0, 90 * Tps, "the spearman kills both oozes");
        Assert.True(Count(sim, "oozeling") >= 1, $"{Count(sim, "oozeling")} oozelings"); // the spearman may have cut some down already
        Assert.Equal(3, sim.Combat.OozesSplit);
    }

    /// <summary>A mage's lightning hurts an ooze twice over, and a great ooze it kills boils away whole.</summary>
    [Fact]
    public void FireAndMagicBurnOozesAwayWhole()
    {
        var sim = Flat();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 40, 40);
        int wolf = Spawn(sim, Simulation.WildPlayer, "wolf", 40, 50);
        int mage = Spawn(sim, Settlers, "mage", 46, 40);
        var u = sim.Units;
        var mageDef = sim.Content.Unit("mage");
        int onOoze = sim.Combat.Damage(u.IndexOf(mage), mageDef, u.IndexOf(g));
        int onWolf = sim.Combat.Damage(u.IndexOf(mage), mageDef, u.IndexOf(wolf));
        Assert.Equal(onWolf * 2, onOoze);
        Assert.True(CombatSystem.Sears(mageDef));
        Assert.False(CombatSystem.Sears(sim.Content.Unit("spearman")));
        u.Remove(wolf);
        u.Hp[u.IndexOf(g)] = 1;
        RunUntil(sim, () => sim.Units.IndexOf(g) < 0, 10 * Tps, "the mage kills the great ooze");
        Assert.Equal(0, Count(sim, "ooze"));
        Assert.Equal(1, sim.Combat.OozesBurnt);
        Assert.Equal(0, sim.Combat.OozesSplit);
    }

    /// <summary>
    /// A great ooze swallows the worker it strikes: sealed in, carried along, out of everyone's reach, digested in about 25
    /// seconds, and the ooze heals.
    /// </summary>
    [Fact]
    public void AGreatOozeSwallowsAWorkerAndDigestsIt()
    {
        var sim = Flat();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 40, 40);
        int worker = Spawn(sim, Settlers, "worker", 41, 40);
        var u = sim.Units;
        RunUntil(sim, () => u.IndexOf(worker) >= 0 && u.Engulfed[u.IndexOf(worker)] == g, 10 * Tps, "the ooze swallows the worker");
        Assert.Equal(1, sim.Combat.UnitsSwallowed);
        Assert.Contains(worker, sim.Combat.Swallowed);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.Swallowed && e.Player == Settlers && e.Subject == worker);
        // Nobody can strike it in there: a spearman of the ooze's side would find no target in it.
        Assert.Equal(-1, sim.Combat.Engulfing(u.IndexOf(worker)));
        Assert.True(sim.Combat.Engulfing(u.IndexOf(g)) == u.IndexOf(worker));
        // It goes where the ooze goes.
        u.Hp[u.IndexOf(g)] = 100;
        sim.Schedule(sim.Tick, new MoveCommand(Simulation.WildPlayer, new[] { g }, 60, 40));
        u.Hp[u.IndexOf(worker)] = sim.MaxHpOf(u.IndexOf(worker)); // whatever its blow took
        sim.Run(5 * Tps);
        int gi = u.IndexOf(g), wi = u.IndexOf(worker);
        Assert.True(wi >= 0);
        Assert.Equal(sim.MaxHpOf(wi) - 5, u.Hp[wi]); // a hit point a second (4% of 40)
        Assert.Equal((u.X[gi], u.Z[gi]), (u.X[wi], u.Z[wi]));
        Assert.Equal(UnitOrder.Idle, u.Order[wi]);
        RunUntil(sim, () => u.IndexOf(worker) < 0, 40 * Tps, "the worker is digested");
        Assert.Equal(1, sim.Combat.SwallowedDigested);
        Assert.True(u.Hp[u.IndexOf(g)] > 100, $"the ooze healed: {u.Hp[u.IndexOf(g)]}");
        Assert.Empty(sim.Combat.Swallowed);
    }

    /// <summary>Kill the ooze and whoever it swallowed falls out alive, and its owner hears of it; heroes are too big to swallow.</summary>
    [Fact]
    public void KillingTheOozeFreesWhoItSwallowed()
    {
        var sim = Flat();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 40, 40);
        int worker = Spawn(sim, Settlers, "worker", 41, 40);
        var u = sim.Units;
        RunUntil(sim, () => u.Engulfed[u.IndexOf(worker)] == g, 10 * Tps, "the ooze swallows the worker");
        u.Hp[u.IndexOf(g)] = 1;
        Spawn(sim, Settlers, "archer", 46, 40);
        RunUntil(sim, () => u.IndexOf(g) < 0, 10 * Tps, "the archer kills the ooze");
        int wi = u.IndexOf(worker);
        Assert.True(wi >= 0, "the worker lived");
        Assert.Equal(0, u.Engulfed[wi]);
        Assert.Equal(1, sim.Combat.SwallowedFreed);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.SwallowedFreed && e.Subject == worker);
        Assert.Equal(2, Count(sim, "ooze")); // the archer's arrow split it
        Assert.Empty(sim.Combat.Swallowed);
    }

    [Fact]
    public void BigUnitsAndHeroesAreNotSwallowed()
    {
        var sim = Flat();
        int o = Spawn(sim, Simulation.WildPlayer, "ooze", 40, 40);
        int spear = Spawn(sim, Settlers, "spearman", 41, 40); // 80 hit points: too big for an ooze (50)
        var u = sim.Units;
        u.Hp[u.IndexOf(spear)] = 10000; // it lives through the fight
        sim.Run(8 * Tps);
        Assert.Equal(0, sim.Combat.UnitsSwallowed);
        Assert.True(u.IndexOf(o) < 0 || u.Engulfed[u.IndexOf(spear)] == 0);
    }

    /// <summary>An ooze's blow eats through a thick wall four times as well as another monster's, the wall's thickness no matter.</summary>
    [Fact]
    public void OozesEatThroughWalls()
    {
        var sim = Flat();
        var combat = sim.Combat;
        var great = sim.Content.Unit("great_ooze");
        var wall = sim.Content.Buildings.First(b => b.Thick);
        Assert.Equal(sim.Content.Combat.StructureMultiplier(UnitRole.Monster) * 4, combat.StructureMultiplier(great, wall));
        Assert.True(combat.StructureMultiplier(great, wall) > combat.StructureMultiplier(sim.Content.Unit("gnoll"), wall) * 4);
    }

    /// <summary>
    /// Battle sense: an archer goes for an ooze before a gnoll as near, a spearman for the gnoll, and both for an ooze that
    /// holds one of theirs.
    /// </summary>
    [Fact]
    public void ShotsGoForOozesBladesLeaveThemAndEveryoneFreesTheirOwn()
    {
        var sim = Flat();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 40, 40);
        int gnoll = Spawn(sim, Simulation.WildPlayer, "gnoll", 40, 44);
        // Far off, so neither is drawn into the fight meanwhile.
        int archer = Spawn(sim, Settlers, "archer", 80, 80);
        int spear = Spawn(sim, Settlers, "spearman", 82, 80);
        var u = sim.Units;
        var c = sim.Combat;
        Fix64 d = Fix64.FromInt(100);
        int a = u.IndexOf(archer), s = u.IndexOf(spear), gi = u.IndexOf(g), ni = u.IndexOf(gnoll);
        Assert.True(c.TargetWeight(a, sim.Content.Units[u.Def[a]], gi, d) < c.TargetWeight(a, sim.Content.Units[u.Def[a]], ni, d));
        Assert.True(c.TargetWeight(s, sim.Content.Units[u.Def[s]], gi, d) > c.TargetWeight(s, sim.Content.Units[u.Def[s]], ni, d));
        int worker = Spawn(sim, Settlers, "worker", 41, 40);
        RunUntil(sim, () => u.IndexOf(worker) >= 0 && u.Engulfed[u.IndexOf(worker)] == g, 10 * Tps, "the ooze swallows the worker");
        s = u.IndexOf(spear);
        gi = u.IndexOf(g);
        ni = u.IndexOf(gnoll);
        Assert.True(c.TargetWeight(s, sim.Content.Units[u.Def[s]], gi, d) < c.TargetWeight(s, sim.Content.Units[u.Def[s]], ni, d));
    }

    /// <summary>The default map has an ooze pool in a swamp, the same for the same seed.</summary>
    [Fact]
    public void PoolsLieInTheSwamps()
    {
        Simulation Match()
        {
            var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
            sim.PlaceStartingBuildings();
            sim.SpawnStartingUnits(24);
            sim.SpawnLairs();
            sim.SpawnCities();
            return sim;
        }
        var a = Match();
        // Only marked at the start, nothing of it in the world, so a match plays as it would without oozes until it wells up.
        Assert.DoesNotContain(a.Monsters.Lairs, l => l.Monster.Ooze != null);
        var coming = a.Monsters.ComingPools.ToList();
        Assert.NotEmpty(coming);
        var raid = a.Content.Unit("great_ooze").Lair!.Raid!;
        foreach (var (x, z, at) in coming)
        {
            Assert.Equal(Biome.Swamp, a.Map.BiomeAt(x, z));
            Assert.Equal(raid.FirstTicks - raid.EveryTicks, at);
        }
        var b = Match();
        Assert.Equal(coming, b.Monsters.ComingPools);
        Assert.Equal(a.StateHash(), b.StateHash());
        // It wells up a raid's wait before its first raid, its great oozes crawling out of it.
        long when = coming.Min(c => c.At);
        a.Run((int)(when - a.Tick) + 1);
        var pools = a.Monsters.Lairs.Where(l => l.Monster.Id == "great_ooze").ToList();
        Assert.NotEmpty(pools);
        foreach (var l in pools)
        {
            Assert.Equal(Biome.Swamp, a.Map.BiomeAt(l.X, l.Z));
            Assert.NotNull(a.Monsters.TotemOf(l));
            Assert.Equal(2, l.Pack.Count);
            Assert.Equal(raid.FirstTicks, l.NextRaid);
        }
    }

    /// <summary>A pool's raid creeps at the town; a blade's kill on a raider sends its pieces on with the raid.</summary>
    [Fact]
    public void APoolRaidsAndItsPiecesKeepRaiding()
    {
        var w = TestWorlds.Flat(160, 24, 96, Ground);
        var sim = TestWorlds.Sim(w);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        var lair = sim.Monsters.Place(sim.Content.Unit("great_ooze"), 100, 46)!;
        sim.Monsters.ReadyRaid(lair, Tps);
        RunUntil(sim, () => lair.Raiders.Count > 0, 10 * Tps, "the pool sends a raid");
        int raider = lair.Raiders[0];
        var u = sim.Units;
        u.Hp[u.IndexOf(raider)] = 1;
        int ri = u.IndexOf(raider);
        Spawn(sim, Settlers, "spearman", u.X[ri].FloorToInt() - 1, u.Z[ri].FloorToInt());
        RunUntil(sim, () => u.IndexOf(raider) < 0, 10 * Tps, "the spearman kills a raider");
        Assert.Equal(2, lair.Raiders.Count(id => u.IndexOf(id) is var i && i >= 0 && u.Def[i] == sim.Content.Unit("ooze").Index));
        Assert.Contains(lair.Pack, id => u.IndexOf(id) is var i && i >= 0 && u.Def[i] == sim.Content.Unit("ooze").Index);
    }
    /// <summary>
    /// An army facing oozes: its archers go at them, it does not gang up on a great ooze with its spears, and its battle
    /// report line says so.
    /// </summary>
    [Fact]
    public void ArmiesMeetOozesWithShots()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 10);
        var kinds = new[] { "spearman", "spearman", "spearman", "spearman", "archer", "archer", "archer", "archer" };
        var ids = new int[kinds.Length];
        for (int k = 0; k < kinds.Length; k++) ids[k] = sim.SpawnUnit(Settlers, kinds[k], 40 + k % 4 * 2, 40 + k / 4 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(Settlers, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Settlers, army.Id, ArmyGoal.Hold, 40, 40));
        sim.Step();
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 42, 56);
        sim.Units.Stance[sim.Units.IndexOf(g)] = UnitStance.Hold;
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Scorch) != 0, 5 * Tps, "the army reads the oozes");
        Assert.Equal(ArmyTactic.None, army.Tactics & ArmyTactic.GangUp);
        sim.Run(2 * Tps);
        var u = sim.Units;
        foreach (int a in ids.Skip(4))
            if (u.IndexOf(a) is >= 0 and var ai) Assert.Equal(g, u.Target[ai]);
    }

    /// <summary>A governor sends spare soldiers, shooters first, to cut a worker of the town out of an ooze.</summary>
    [Fact]
    public void AGovernorSendsSoldiersToCutTheSwallowedOut()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, 3));
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 20)!;
        sim.Schedule(0, new GovernCommand(Settlers, hall.Id, GovernorFocus.Growth));
        // Two archers and two spearmen out of the town, spare: none of them is made town guard.
        int a1 = sim.SpawnUnit(Settlers, "archer", 62, 22), a2 = sim.SpawnUnit(Settlers, "archer", 63, 22);
        sim.SpawnUnit(Settlers, "spearman", 64, 22);
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", 30, 34);
        int worker = Spawn(sim, Settlers, "worker", 31, 34);
        var u = sim.Units;
        RunUntil(sim, () => u.IndexOf(worker) >= 0 && u.Engulfed[u.IndexOf(worker)] == g, 10 * Tps, "the ooze swallows the worker");
        u.Stance[u.IndexOf(g)] = UnitStance.Hold;
        RunUntil(sim, () => u.IndexOf(a1) >= 0 && u.Target[u.IndexOf(a1)] == g && u.Target[u.IndexOf(a2)] == g, 10 * Tps, "the archers go at the ooze");
    }

    /// <summary>A computer player's soldiers at home go for an ooze holding one of its workers, and get it out alive.</summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ComputerPlayersCutTheirOwnOut(AiLevel level)
    {
        const int hx = 24, hz = 128;
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, hx, Ground + 1, hz));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 6; k++) sim.SpawnUnit(0, "archer", hx - 4 + k, hall.MaxZ + 3);
        int g = Spawn(sim, Simulation.WildPlayer, "great_ooze", hx + 8, hall.MaxZ + 12);
        int worker = Spawn(sim, Settlers, "worker", hx + 9, hall.MaxZ + 12);
        var u = sim.Units;
        RunUntil(sim, () => u.IndexOf(worker) >= 0 && u.Engulfed[u.IndexOf(worker)] == g, 10 * Tps, "the ooze swallows the worker");
        u.Hp[u.IndexOf(worker)] = sim.MaxHpOf(u.IndexOf(worker));
        var ai = new AiPlayer(0, 1, level);
        for (int t = 0; t < 30 * Tps && u.IndexOf(g) >= 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(u.IndexOf(g) < 0, "the great ooze is cut open");
        Assert.True(ai.OozeRescues >= 1);
        Assert.True(u.IndexOf(worker) >= 0, "the worker came out alive");
        Assert.Equal(0, u.Engulfed[u.IndexOf(worker)]);
    }
}
