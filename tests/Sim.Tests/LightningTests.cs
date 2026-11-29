using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Lightning in a storm (see <see cref="LightningSystem"/>): bolts strike the tallest thing, hurt what they hit, set trees alight, and lightning rods take them harmlessly.</summary>
public class LightningTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(Weather weather = Weather.Storm, int size = 64, ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 30, size, Ground), seed);
        sim.DayNight = true;
        sim.Conditions.SetWeather(weather, 2L * Conditions.DayTicks, weather);
        return sim;
    }

    private static int Hp(Simulation sim, int id) => sim.Units.Exists(id) ? sim.Units.Hp[sim.Units.IndexOf(id)] : 0;

    [Fact]
    public void BoltsFallOnlyInAStorm()
    {
        var clear = Flat(Weather.Clear, 256);
        clear.Run(120 * Tps);
        Assert.Equal(0, clear.Lightning.Struck);
        var rain = Flat(Weather.Rain, 256);
        rain.Run(120 * Tps);
        Assert.Equal(0, rain.Lightning.Struck);
        var storm = Flat(Weather.Storm, 256);
        storm.Run(120 * Tps);
        // A 12% chance a second over the one stretch of map: about 14 bolts in two minutes.
        Assert.InRange(storm.Lightning.Struck, 4, 30);
        // Without day, night and weather there is never a storm, so never a bolt.
        var off = TestWorlds.Sim(TestWorlds.Flat(256, 30, 256, Ground));
        off.Run(120 * Tps);
        Assert.Equal(0, off.Lightning.Struck);
    }

    [Fact]
    public void BoltsFallTheSameOnEveryMachine()
    {
        var a = Flat(Weather.Storm, 256, seed: 7);
        var b = Flat(Weather.Storm, 256, seed: 7);
        a.Run(90 * Tps);
        b.Run(90 * Tps);
        Assert.Equal(a.Lightning.Recent.ToArray(), b.Lightning.Recent.ToArray());
        Assert.Equal(a.StateHash(), b.StateHash());
        var c = Flat(Weather.Storm, 256, seed: 8);
        c.Run(90 * Tps);
        Assert.NotEqual(a.Lightning.Recent.ToArray(), c.Lightning.Recent.ToArray());
    }

    [Fact]
    public void ABoltStrikesTheTallestThingNearWhereItAims()
    {
        var sim = Flat();
        var tower = sim.Economy.PlaceFinished(1, sim.Content.Building("stone_tower"), 30, 30)!;
        int health = tower.Health;
        // Aimed five columns off, it comes down on the tower's top, not the open grass under it.
        var s = sim.Lightning.StrikeAt(35, 33)!.Value;
        Assert.False(s.Grounded);
        Assert.Same(tower, sim.Buildings.At(s.X, s.Y, s.Z));
        Assert.Equal(tower.Y + tower.Def.WallHeight - 1, s.Y);
        sim.Run(1);
        Assert.True(tower.Health < health || tower.Damage > 0, "the tower was struck");
        var e = sim.Events.After(-1, 1).Last(ev => ev.Kind == GameEventKind.LightningStruck);
        Assert.Equal(tower.Id, e.Subject);
        Assert.DoesNotContain(sim.Events.After(-1, 1), ev => ev.Kind == GameEventKind.BuildingAttacked);
        // Out on open ground, beyond the tower's reach, it strikes the ground where it aims.
        var open = sim.Lightning.StrikeAt(5, 55)!.Value;
        Assert.Equal(Ground, open.Y);
    }

    [Fact]
    public void ABoltSetsATreeAlight()
    {
        var sim = Flat();
        TestWorlds.Tree(sim.World, 20, 20, 5);
        var s = sim.Lightning.StrikeAt(22, 21)!.Value;
        Assert.True(sim.Fire.Burning(s.X, s.Y, s.Z), "the top of the tree catches, storm or not");
        Assert.True(FireSystem.CanBurn(sim.World.Get(s.X, s.Y, s.Z)));
    }

    [Fact]
    public void UnitsUnderTheBoltAreStruckAndThoseFurtherOffAreNot()
    {
        var sim = Flat();
        int near = sim.SpawnUnit(1, "spearman", 20, 20);
        int far = sim.SpawnUnit(1, "spearman", 24, 20);
        int full = sim.Content.Unit("spearman").MaxHp;
        sim.Lightning.StrikeAt(20, 20);
        sim.Run(1);
        Assert.Equal(full - LightningSystem.UnitDamage, Hp(sim, near));
        Assert.Equal(full, Hp(sim, far));
        Assert.Contains(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.LightningStruck && e.Def == -1);
        Assert.True(sim.Lightning.StruckNear(20, 20, sim.Tick));
    }

    [Fact]
    public void AnArcherOnATowerIsStruckWithIt()
    {
        var sim = Flat();
        var tower = sim.Economy.PlaceFinished(1, sim.Content.Building("stone_tower"), 30, 30)!;
        int archer = sim.SpawnUnit(1, "archer", 30, 30);
        int i = sim.Units.IndexOf(archer);
        sim.Units.Y[i] = tower.Y + tower.Def.WallHeight; // stood on its deck
        int full = sim.Content.Unit("archer").MaxHp;
        sim.Lightning.StrikeAt(31, 31);
        sim.Run(1);
        Assert.True(Hp(sim, archer) <= full - LightningSystem.UnitDamage);
    }

    [Fact]
    public void ALightningRodTakesTheBoltAndNothingIsHarmed()
    {
        var sim = Flat();
        var rod = sim.Economy.PlaceFinished(1, sim.Content.Building("lightning_rod"), 20, 20)!;
        Assert.True(rod.Def.Rod > 0);
        var tower = sim.Economy.PlaceFinished(1, sim.Content.Building("stone_tower"), 28, 20)!;
        int health = tower.Health;
        int unit = sim.SpawnUnit(1, "spearman", 29, 24);
        // Aimed right at the tower, within the rod's reach: the rod takes it.
        var s = sim.Lightning.StrikeAt(29, 21)!.Value;
        Assert.True(s.Grounded);
        Assert.Equal((rod.X, rod.Z), (s.X, s.Z));
        sim.Run(1);
        Assert.Equal(health, tower.Health);
        Assert.Equal(0, tower.Damage);
        Assert.Equal(sim.Content.Unit("spearman").MaxHp, Hp(sim, unit));
        Assert.Equal(1, sim.Lightning.Grounded);
        Assert.DoesNotContain(sim.Events.After(-1, 1), e => e.Kind == GameEventKind.LightningStruck);
        // Beyond its reach a bolt comes down as usual.
        Assert.False(sim.Lightning.StrikeAt(20 + rod.Def.Rod + LightningSystem.Reach + 4, 50)!.Value.Grounded);
    }

    [Fact]
    public void ARodStillBeingBuiltTakesNoBolt()
    {
        var sim = Flat();
        sim.Schedule(0, new PlanCommand(1, "lightning_rod", 20, 20));
        sim.Run(1);
        Assert.Contains(sim.Buildings.All, b => b.Def.Id == "lightning_rod" && b.State != BuildingState.Active);
        Assert.Null(sim.Lightning.Rod(20, 20));
        Assert.False(sim.Lightning.StrikeAt(20, 20)!.Value.Grounded);
    }

    [Fact]
    public void TestModeCallsDownABoltWhateverTheWeather()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 30, 64, Ground));
        sim.TestMode = true;
        int unit = sim.SpawnUnit(0, "spearman", 20, 20);
        sim.Schedule(0, new SandboxLightningCommand(0, 20, 20));
        sim.Run(2);
        Assert.Equal(1, sim.Lightning.Struck);
        Assert.Equal(sim.Content.Unit("spearman").MaxHp - LightningSystem.UnitDamage, Hp(sim, unit));
        var log = Rts.Sim.Replay.CommandLog.UsualStart(1, 64, 30, 64);
        log.Add(5, new SandboxLightningCommand(0, 20, 21));
        var back = Rts.Sim.Replay.CommandLog.Parse(log.ToString()).Commands.Single().Command;
        Assert.Equal(new SandboxLightningCommand(0, 20, 21), back);

        var off = TestWorlds.Sim(TestWorlds.Flat(64, 30, 64, Ground));
        off.Schedule(0, new SandboxLightningCommand(0, 20, 20));
        off.Run(2);
        Assert.Equal(0, off.Lightning.Struck);
    }
}
