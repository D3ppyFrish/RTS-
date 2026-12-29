using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Harpies' talons (CombatSystem.Talons.cs): a soldier caught alone is snatched up, carried off kicking and dropped from a
/// height; shot enough while carrying, the harpy lets go; soldiers in company are only raked; heavy ones are too heavy; a
/// fall into water does no harm.
/// </summary>
public class TalonTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;

    private static Simulation Flat(int x = 128, int y = 40, int z = 96) => TestWorlds.Sim(TestWorlds.Flat(x, y, z, 3));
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
    public void HarpiesHaveTalonsThatLift()
    {
        var lift = ContentDb.Default.Unit("harpy").Flight!.Lift!;
        Assert.Equal((120, 35 * Tps / 10, 18, 8, 55, 3), (lift.Most, lift.CarryTicks, lift.LetGo, lift.Fall, lift.Pace, lift.Rise));
        Assert.Null(ContentDb.Default.Unit("gargoyle").Flight!.Lift);
    }

    [Fact]
    public void UnknownLiftKeysAreRefused()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"lift\": { \"most\": 120,", "\"lift\": { \"weight\": 3, \"most\": 120,");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("weight"));
    }

    /// <summary>
    /// A spearman alone is snatched as the harpy's dive lands: it hangs under the harpy out of everyone's reach as it climbs
    /// over its flying height and flies off, is dropped after the carry, falls and lands hurt by the height, and the harpy
    /// comes down on it again.
    /// </summary>
    [Fact]
    public void ALoneSoldierIsCarriedOffAndDropped()
    {
        var sim = Flat();
        int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
        int spear = sim.SpawnUnit(Settlers, "spearman", 60, 50);
        var u = sim.Units;
        RunUntil(sim, () => u.Clutched[Index(sim, spear)] != 0, 20 * Tps, "the harpy snatches the spearman");
        Assert.Equal(harpy, u.Clutched[Index(sim, spear)]);
        Assert.Equal(spear, u.Clutch[Index(sim, harpy)]);
        Assert.Equal(1, sim.Combat.SoldiersSnatched);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.Snatched && e.Player == Settlers && e.Subject == spear);
        Assert.Contains(sim.Combat.TalonMoments, m => m.Kind == TalonMoment.Grab && m.Prey == spear);
        Assert.True(sim.Combat.InTalons(Index(sim, spear)));
        int hpHeld = u.Hp[Index(sim, spear)];
        int highest = 0;
        RunUntil(sim, () =>
        {
            int s = Index(sim, spear), h = Index(sim, harpy);
            if (s >= 0 && h >= 0 && u.Clutched[s] != 0)
            {
                // Hanging under the harpy, never in the ground.
                Assert.Equal(u.X[h], u.X[s]);
                Assert.True(u.Y[s] <= u.Y[h] && u.Y[s] >= 4);
                Assert.Equal(UnitOrder.Idle, u.Order[s]);
                highest = Math.Max(highest, u.Y[s]);
            }
            return s < 0 || u.Clutched[s] == 0;
        }, 10 * Tps, "the harpy drops it");
        Assert.True(highest >= 4 + 6 + 3 - CombatSystem.DangleLevels, $"carried up to {highest}");
        Assert.Equal(1, sim.Combat.SoldiersDropped);
        RunUntil(sim, () => sim.Combat.TalonMoments.Any(m => m.Kind == TalonMoment.Landed && m.Prey == spear), 3 * Tps, "it lands");
        var landed = sim.Combat.TalonMoments.Last(m => m.Kind == TalonMoment.Landed);
        Assert.Equal(4, landed.Y);
        Assert.True(landed.Levels >= 6, $"fell {landed.Levels}");
        Assert.Equal((landed.Levels - CombatSystem.SafeFall) * 8, landed.Hurt);
        sim.Step();
        int i = Index(sim, spear);
        Assert.True(i < 0 || u.Hp[i] <= hpHeld - landed.Hurt, "the fall hurt it");
        if (i >= 0)
        {
            Assert.False(sim.Combat.InTalons(i));
            RunUntil(sim, () => Index(sim, spear) < 0 || u.Target[Index(sim, harpy)] == spear, 5 * Tps, "the harpy goes after it again");
        }
    }

    /// <summary>Two spearmen side by side are only raked: the harpy strikes, but lifts neither.</summary>
    [Fact]
    public void SoldiersTogetherAreNotSnatched()
    {
        var sim = Flat();
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
        int a = sim.SpawnUnit(Settlers, "spearman", 60, 50);
        int b = sim.SpawnUnit(Settlers, "spearman", 61, 51);
        int full = sim.Units.Hp[Index(sim, a)] * 2;
        RunUntil(sim, () => sim.Units.Hp[Index(sim, a)] + sim.Units.Hp[Index(sim, b)] < full, 20 * Tps, "the harpy strikes");
        sim.Run(10 * Tps);
        Assert.Equal(0, sim.Combat.SoldiersSnatched);
    }

    /// <summary>A knight alone is too heavy to lift (more than "most" hit points).</summary>
    [Fact]
    public void HeavySoldiersAreTooHeavy()
    {
        var sim = Flat();
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
        int knight = sim.SpawnUnit(Settlers, "knight", 60, 50);
        int full = sim.Units.Hp[Index(sim, knight)];
        RunUntil(sim, () => sim.Units.Hp[Index(sim, knight)] < full, 20 * Tps, "the harpy strikes");
        sim.Run(5 * Tps);
        Assert.Equal(0, sim.Combat.SoldiersSnatched);
    }

    /// <summary>
    /// Archers a little way off (not close enough to keep the spearman company) turn on the harpy carrying him and shoot it
    /// until it lets go, long before it would have dropped him from the height.
    /// </summary>
    [Fact]
    public void ArchersShootTheHarpyUntilItLetsGo()
    {
        var sim = Flat();
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 30);
        int spear = sim.SpawnUnit(Settlers, "spearman", 60, 44);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(Settlers, "archer", 54 + k * 4, 48);
        var u = sim.Units;
        RunUntil(sim, () => u.Clutched[Index(sim, spear)] != 0, 20 * Tps, "the harpy snatches the spearman");
        RunUntil(sim, () => Index(sim, spear) < 0 || u.Clutched[Index(sim, spear)] == 0, 10 * Tps, "it lets go");
        Assert.Equal(1, sim.Combat.SnatchesShotDown);
        Assert.Equal(0, sim.Combat.SoldiersDropped);
        Assert.Contains(sim.Combat.TalonMoments, m => m.Kind == TalonMoment.Shot && m.Prey == spear);
    }

    /// <summary>A carrying harpy's battle-sense weight for an archer of the carried one's side is far lower than another's.</summary>
    [Fact]
    public void ShootersWeighACarrierFirst()
    {
        var sim = Flat();
        int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
        int spear = sim.SpawnUnit(Settlers, "spearman", 60, 50);
        int archer = sim.SpawnUnit(Settlers, "archer", 40, 50);
        var u = sim.Units;
        int a = Index(sim, archer), h = Index(sim, harpy);
        var d = Fix64.FromInt(100);
        var before = sim.Combat.TargetWeight(a, sim.Content.Units[u.Def[a]], h, d);
        RunUntil(sim, () => u.Clutched[Index(sim, spear)] != 0, 20 * Tps, "the harpy snatches the spearman");
        a = Index(sim, archer);
        h = Index(sim, harpy);
        var after = sim.Combat.TargetWeight(a, sim.Content.Units[u.Def[a]], h, d);
        Assert.True(after * 3 < before, $"{after} vs {before}");
    }

    /// <summary>Over a lake, the harpy drops the spearman into the water: it lands unhurt.</summary>
    [Fact]
    public void AFallIntoWaterDoesNoHarm()
    {
        var sim = Flat();
        var w = sim.World;
        for (int x = 0; x < w.SizeX; x++)
        for (int z = 0; z < w.SizeZ; z++)
            if (Math.Abs(x - 60) > 1 || Math.Abs(z - 50) > 1) w.Set(x, 3, z, BlockType.Water);
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
        int spear = sim.SpawnUnit(Settlers, "spearman", 60, 50);
        var u = sim.Units;
        RunUntil(sim, () => sim.Combat.TalonMoments.Any(m => m.Kind is TalonMoment.Splash or TalonMoment.Landed), 40 * Tps, "it is dropped and lands");
        var m = sim.Combat.TalonMoments.First(m => m.Kind is TalonMoment.Splash or TalonMoment.Landed);
        Assert.Equal(TalonMoment.Splash, m.Kind);
        Assert.Equal(0, m.Hurt);
    }

    /// <summary>The same snatch played twice gives the same state, tick for tick.</summary>
    [Fact]
    public void SnatchingIsDeterministic()
    {
        ulong Play()
        {
            var sim = Flat();
            sim.SpawnUnit(Simulation.WildPlayer, "harpy", 60, 40);
            sim.SpawnUnit(Settlers, "spearman", 60, 50);
            for (int k = 0; k < 2; k++) sim.SpawnUnit(Settlers, "archer", 52 + k * 16, 58);
            ulong h = 0;
            for (int t = 0; t < 20 * Tps; t++)
            {
                sim.Step();
                h = h * 31 + sim.StateHash();
            }
            Assert.True(sim.Combat.SoldiersSnatched > 0);
            return h;
        }
        Assert.Equal(Play(), Play());
    }

    /// <summary>
    /// An army holding a place with harpies about: it reads them (Skyward), its archers go at the harpy, and a spearman
    /// standing off on his own walks back in to the rest.
    /// </summary>
    [Fact]
    public void ArmiesShootHarpiesAndCloseRanks()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 40, 128, 3));
        sim.Fog = false;
        sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 10, 10);
        var kinds = new[] { "spearman", "spearman", "spearman", "archer", "archer", "archer" };
        var ids = new int[kinds.Length];
        for (int k = 0; k < kinds.Length; k++) ids[k] = sim.SpawnUnit(Settlers, kinds[k], 40 + k % 3 * 2, 40 + k / 3 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(Settlers, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Settlers, army.Id, ArmyGoal.Hold, 42, 41));
        sim.Run(4 * Tps);
        // One of the spearmen wanders off on his own.
        var u = sim.Units;
        int stray = ids[0];
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { stray }, 30, 41));
        RunUntil(sim, () => u.X[Index(sim, stray)] < Fix64.FromInt(32), 10 * Tps, "the spearman strays");
        int harpy = sim.SpawnUnit(Simulation.WildPlayer, "harpy", 42, 56);
        u.Stance[Index(sim, harpy)] = UnitStance.Hold;
        u.Y[Index(sim, harpy)] = 10;
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Skyward) != 0, 5 * Tps, "the army reads the harpies");
        RunUntil(sim, () => ids.Skip(3).All(a => Index(sim, a) < 0 || u.Target[Index(sim, a)] == harpy), 3 * Tps, "the archers go at the harpy");
        Assert.True(sim.Armies.ClosedRanks >= 1);
        RunUntil(sim, () => u.X[Index(sim, stray)] > Fix64.FromInt(37), 10 * Tps, "the stray closes up");
    }

    /// <summary>A computer player's archers at home shoot at a harpy carrying one of its spearmen off.</summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ComputerPlayersShootTheCarrier(AiLevel level)
    {
        const int hx = 24, hz = 64;
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 40, 128, 3));
        sim.Map.Starts.Add(new StartArea(0, hx, 4, hz));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "archer", hx - 4 + k * 2, hall.MaxZ + 3);
        sim.SpawnUnit(Simulation.WildPlayer, "harpy", hx + 20, hall.MaxZ + 26);
        int spear = sim.SpawnUnit(Settlers, "spearman", hx + 20, hall.MaxZ + 16);
        var u = sim.Units;
        RunUntil(sim, () => u.Clutched[Index(sim, spear)] != 0, 20 * Tps, "the harpy snatches the spearman");
        var ai = new AiPlayer(0, 1, level);
        for (int t = 0; t < 2 * Tps && ai.HarpyRescues == 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.Equal(1, ai.HarpyRescues);
    }
}
