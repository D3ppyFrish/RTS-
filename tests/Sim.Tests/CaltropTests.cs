using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Clan Kage's caltrops (see "Clan Kage" in docs/rules.md, <c>Units/CombatSystem.Caltrops.cs</c>): iron spikes scattered
/// at a unit's feet that cut and hobble the enemy on them, and that the enemy does not see under the fog of war.
/// </summary>
public class CaltropTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 64, bool fog = false, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = fog;
        sim.SetFaction(0, "kage");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("kage_caltrops"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    [Fact]
    public void CaltropsAreClanKagesTechForTheirSkirmishers()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("kage_caltrops");
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains("kage_smoke_bombs", tech.Requires.Select(t => t.Id));
        Assert.Equal(new[] { "kunoichi", "shinobi", "shuriken_thrower" },
            tech.Effects.Where(e => e.Type == TechEffectType.Caltrops).Select(e => e.Unit!.Id));
        var rules = content.Combat.Caltrops;
        Assert.Equal((2, 1, 60 * Tps, 3, 50, 4 * Tps, 40 * Tps),
            (rules.Radius, rules.Height, rules.Ticks, rules.Damage, rules.Pace, rules.HobbleTicks, rules.WaitTicks));

        var sim = Flat(learn: false);
        int shinobi = sim.SpawnUnit(0, "shinobi", 20, 20, Stand);
        int caster = sim.SpawnUnit(0, "shadow_caster", 22, 20, Stand);
        Assert.False(sim.Combat.CanCaltrop(Index(sim, shinobi))); // not before the tech
        Learn(sim, 0);
        Assert.True(sim.Combat.ReadyToCaltrop(Index(sim, shinobi)));
        Assert.False(sim.Combat.CanCaltrop(Index(sim, caster))); // casters carry none
    }

    [Fact]
    public void CaltropsLieAMinuteAndTheScattererWaitsForTheNext()
    {
        var sim = Flat();
        int a = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        int b = sim.SpawnUnit(0, "kunoichi", 21, 20, Stand); // standing on the same spot: keeps its own
        int far = sim.SpawnUnit(0, "kunoichi", 30, 20, Stand);
        sim.Schedule(0, new CaltropsCommand(0, new[] { a, b, far }));
        sim.Run(1);
        Assert.Equal(2, sim.Combat.Caltrops.Count);
        Assert.Equal(2, sim.Combat.CaltropsScattered);
        Assert.False(sim.Combat.ReadyToCaltrop(Index(sim, a)));
        Assert.True(sim.Combat.ReadyToCaltrop(Index(sim, b)));
        Assert.False(sim.Combat.ReadyToCaltrop(Index(sim, far)));

        // Not ready again: nothing more is scattered.
        sim.Schedule(sim.Tick, new CaltropsCommand(0, new[] { a }));
        sim.Run(1);
        Assert.Equal(2, sim.Combat.CaltropsScattered);

        sim.Run(sim.Content.Combat.Caltrops.WaitTicks);
        Assert.True(sim.Combat.ReadyToCaltrop(Index(sim, a)));
        sim.Run(sim.Content.Combat.Caltrops.Ticks - sim.Content.Combat.Caltrops.WaitTicks);
        Assert.Empty(sim.Combat.Caltrops);
    }

    [Fact]
    public void TheyCutAndHobbleTheEnemyOnThemButNotTheirOwnSide()
    {
        var sim = Flat();
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        sim.Schedule(0, new CaltropsCommand(0, new[] { kunoichi }));
        sim.Schedule(0, new MoveCommand(0, new[] { kunoichi }, 20, 56, Stand)); // scattered on the run, and gone
        sim.Run(1);
        var patch = sim.Combat.Caltrops.Single();
        Assert.Equal((20, 20), (patch.X.FloorToInt(), patch.Z.FloorToInt()));
        sim.Run(4 * Tps); // well out of the way

        int spear = sim.SpawnUnit(1, "spearman", 20, 21, Stand);
        int off = sim.SpawnUnit(1, "spearman", 26, 21, Stand); // beside the spikes, not on them
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { spear, off }, UnitStance.Hold));
        sim.Run(1);
        int hp = sim.Units.Hp[Index(sim, spear)], offHp = sim.Units.Hp[Index(sim, off)];
        sim.Run(3 * Tps);
        int s = Index(sim, spear);
        Assert.True(sim.Combat.Spiked(s));
        Assert.InRange(hp - sim.Units.Hp[s], 3 * 3 - 3, 3 * 3 + 3); // about 3 a second
        Assert.True(sim.Combat.IsHobbled(s));
        Assert.Equal(sim.Content.Combat.Caltrops.Pace, sim.Units.HobblePace[s]);
        Assert.True(sim.Combat.CaltropCuts >= 2);
        Assert.Equal(offHp, sim.Units.Hp[Index(sim, off)]);

        // Their own side stands on them unharmed.
        var own = Flat();
        int k = own.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        own.Schedule(0, new CaltropsCommand(0, new[] { k }));
        own.Run(3 * Tps);
        Assert.False(own.Combat.Spiked(Index(own, k)));
        Assert.Equal(own.MaxHpOf(Index(own, k)), own.Units.Hp[Index(own, k)]);
        Assert.False(own.Combat.IsHobbled(Index(own, k)));
    }

    [Fact]
    public void AHobbledChaserFallsBehind()
    {
        // The same chase twice, once over caltrops: the spearman sent through them gets less far.
        var reached = new int[2];
        for (int run = 0; run < 2; run++)
        {
            var sim = Flat();
            int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 40, Stand);
            if (run == 1) sim.Schedule(0, new CaltropsCommand(0, new[] { kunoichi }));
            sim.Schedule(1, new MoveCommand(0, new[] { kunoichi }, 56, 40, Stand));
            sim.Run(4 * Tps);
            int spear = sim.SpawnUnit(1, "spearman", 20, 46, Stand);
            sim.Schedule(sim.Tick, new MoveCommand(1, new[] { spear }, 20, 2, Stand)); // straight over the spikes
            sim.Run(5 * Tps);
            reached[run] = sim.Units.Z[Index(sim, spear)].FloorToInt();
        }
        Assert.True(reached[1] > reached[0] + 1, $"through the caltrops at {reached[1]}, without at {reached[0]}");
    }

    [Fact]
    public void MachinesAndShipsDoNotFeelThem()
    {
        var sim = Flat();
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
        sim.Schedule(0, new CaltropsCommand(0, new[] { kunoichi }));
        sim.Schedule(0, new MoveCommand(0, new[] { kunoichi }, 20, 56, Stand));
        sim.Run(4 * Tps);
        int catapult = sim.SpawnUnit(1, "catapult", 20, 20, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(1, new[] { catapult }, UnitStance.Hold));
        sim.Run(1);
        int hp = sim.Units.Hp[Index(sim, catapult)];
        sim.Run(3 * Tps);
        Assert.False(sim.Combat.Spiked(Index(sim, catapult)));
        Assert.Equal(hp, sim.Units.Hp[Index(sim, catapult)]);
    }

    [Fact]
    public void UnderTheFogTheEnemyDoesNotSeeThem()
    {
        foreach (bool fog in new[] { true, false })
        {
            var sim = Flat(fog: fog);
            int kunoichi = sim.SpawnUnit(0, "kunoichi", 20, 20, Stand);
            sim.Schedule(0, new CaltropsCommand(0, new[] { kunoichi }));
            sim.Run(1);
            var patch = sim.Combat.Caltrops.Single();
            Assert.True(sim.Combat.SeesCaltrops(0, patch));
            Assert.Equal(!fog, sim.Combat.SeesCaltrops(1, patch));
        }
    }

    [Fact]
    public void CaltropsAreLoggedAndReplay()
    {
        var log = new CommandLog();
        log.Add(12, new CaltropsCommand(1, new[] { 7, 9 }));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new CaltropsCommand(1, new[] { 7, 9 }), back.Commands.Single().Command);
    }

    [Fact]
    public void ComputerPlayersScatterThemBeforeRivalFightersComingAtThem()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.SetFaction(0, "kage");
            Learn(sim, 0);
            var hall = sim.Economy.TownHall(0)!;
            int thrower = sim.SpawnUnit(0, "shuriken_thrower", hall.X + 30, hall.Z);
            int enemy = sim.SpawnUnit(1, "spearman", hall.X + 34, hall.Z);
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<CaltropsCommand>().Any(), 5 * Tps);
            var scatter = log.OfType<CaltropsCommand>().FirstOrDefault();
            Assert.True(scatter != null, $"{level}: caltrops");
            Assert.Contains(thrower, scatter!.Units);
            _ = enemy;
        }
    }

    [Fact]
    public void ComputerPlayersDoNotScatterThemBeforeShooters()
    {
        var sim = AiTests.WithStarts(96, (30, 48));
        sim.SetFaction(0, "kage");
        Learn(sim, 0);
        var hall = sim.Economy.TownHall(0)!;
        sim.SpawnUnit(0, "shuriken_thrower", hall.X + 30, hall.Z);
        sim.SpawnUnit(1, "archer", hall.X + 34, hall.Z);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<CaltropsCommand>().Any(), 3 * Tps);
        Assert.Empty(log.OfType<CaltropsCommand>());
    }
}
