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
/// Clan Kage's Curse of ruin (see "Clan Kage" in docs/rules.md, <c>Units/CombatSystem.Curse.cs</c>): a shadow caster
/// curses a rival building near it, and for a while every hit on it lands harder and its owner cannot repair it.
/// </summary>
public class CurseTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(int size = 96, bool learn = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.SetFaction(0, "kage");
        if (learn) Learn(sim, 0);
        return sim;
    }

    private static void Learn(Simulation sim, int player) => sim.Economy.Grant(player, sim.Content.Tech("kage_curse"));

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new InvalidOperationException($"{def} does not fit at {x}, {z}");

    [Fact]
    public void CurseOfRuinIsClanKagesTechForTheirShadowCasters()
    {
        var content = ContentDb.Default;
        var tech = content.Tech("kage_curse");
        Assert.Equal("kage", tech.Faction?.Id);
        Assert.Contains("kage_darkness", tech.Requires.Select(r => r.Id));
        Assert.Equal(new[] { "shadow_caster" }, tech.Effects.Where(e => e.Type == TechEffectType.Curse).Select(e => e.Unit!.Id));
        var rules = content.Combat.Curse;
        Assert.Equal((10, 30 * Tps, 50, 25, 60 * Tps), (rules.Range, rules.Ticks, rules.More, rules.Mana, rules.WaitTicks));

        var sim = Flat(learn: false);
        var store = Place(sim, 1, "storehouse", 26, 18);
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int kunoichi = sim.SpawnUnit(0, "kunoichi", 22, 20, Stand);
        Assert.Equal(CurseResult.NoCaster, sim.Combat.CanCurse(Index(sim, caster), store)); // not before the tech
        Learn(sim, 0);
        Assert.Equal(CurseResult.Ok, sim.Combat.CanCurse(Index(sim, caster), store));
        Assert.Equal(CurseResult.NoCaster, sim.Combat.CanCurse(Index(sim, kunoichi), store)); // only casters curse
    }

    [Fact]
    public void ACasterCursesARivalBuildingInReachForMana()
    {
        var sim = Flat();
        var rules = sim.Content.Combat.Curse;
        var near = Place(sim, 1, "storehouse", 26, 18);
        var far = Place(sim, 1, "storehouse", 60, 60);
        var own = Place(sim, 0, "storehouse", 12, 26);
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int c = Index(sim, caster);
        Assert.Equal(CurseResult.TooFar, sim.Combat.CanCurse(c, far));
        Assert.Equal(CurseResult.NotRival, sim.Combat.CanCurse(c, own));
        int mana = sim.Economy.Player(0).Mana;
        sim.Schedule(0, new CurseCommand(0, new[] { caster }, far.Id)); // too far: nothing
        sim.Schedule(0, new CurseCommand(0, new[] { caster }, own.Id)); // its own: nothing
        sim.Schedule(1, new CurseCommand(0, new[] { caster }, near.Id));
        sim.Run(2);
        Assert.Equal(1, sim.Combat.CursesCast);
        Assert.True(near.Cursed > 0);
        Assert.Equal(0, far.Cursed);
        Assert.Equal(0, own.Cursed);
        Assert.Equal(0, near.CursePlayer);
        Assert.Equal(mana - rules.Mana, sim.Economy.Player(0).Mana);

        // The caster waits before the next; the curse lifts in time.
        Assert.Equal(CurseResult.NotReady, sim.Combat.CanCurse(Index(sim, caster), near));
        sim.Run(rules.Ticks);
        Assert.Equal(0, near.Cursed);
        Assert.Equal(-1, near.CursePlayer);
        sim.Run(rules.WaitTicks);
        Assert.True(sim.Combat.ReadyToCurse(Index(sim, caster)));
        sim.Economy.Player(0).Mana = rules.Mana - 1;
        Assert.Equal(CurseResult.NoMana, sim.Combat.CanCurse(Index(sim, caster), near));
    }

    [Fact]
    public void ACursedBuildingCannotBeCursedAgain()
    {
        var sim = Flat();
        var store = Place(sim, 1, "storehouse", 26, 18);
        int one = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        int two = sim.SpawnUnit(0, "shadow_caster", 20, 22, Stand);
        sim.Schedule(0, new CurseCommand(0, new[] { one }, store.Id));
        sim.Run(1);
        Assert.Equal(CurseResult.Cursed, sim.Combat.CanCurse(Index(sim, two), store));
        sim.Schedule(sim.Tick, new CurseCommand(0, new[] { two }, store.Id));
        sim.Run(1);
        Assert.Equal(1, sim.Combat.CursesCast);
        Assert.True(sim.Combat.ReadyToCurse(Index(sim, two)));
    }

    [Fact]
    public void OfManyCastersOnlyTheNearestReadyOneCurses()
    {
        var sim = Flat();
        var store = Place(sim, 1, "storehouse", 30, 18);
        int far = sim.SpawnUnit(0, "shadow_caster", 22, 20, Stand);
        int near = sim.SpawnUnit(0, "shadow_caster", 27, 20, Stand);
        sim.Schedule(0, new CurseCommand(0, new[] { far, near }, store.Id));
        sim.Run(1);
        Assert.Equal(1, sim.Combat.CursesCast);
        Assert.True(sim.Combat.ReadyToCurse(Index(sim, far)));
        Assert.False(sim.Combat.ReadyToCurse(Index(sim, near)));
    }

    [Fact]
    public void EveryHitOnACursedBuildingLandsHarder()
    {
        var sim = Flat();
        var store = Place(sim, 1, "storehouse", 26, 18);
        Assert.Equal(10, sim.Combat.CursedDamage(store, 10));
        int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
        sim.Schedule(0, new CurseCommand(0, new[] { caster }, store.Id));
        sim.Run(1);
        Assert.Equal(15, sim.Combat.CursedDamage(store, 10));
    }

    /// <summary>Hit points player 1's storehouse loses to six Kage kunoichi in 20 seconds, cursed or not.</summary>
    private static int Lost(bool cursed)
    {
        var sim = Flat();
        sim.Combat.Torching = false; // no torches: the blows alone are measured
        var store = Place(sim, 1, "storehouse", 30, 30);
        int caster = sim.SpawnUnit(0, "shadow_caster", 24, 22, Stand);
        sim.Schedule(0, new StanceCommand(0, new[] { caster }, UnitStance.Hold));
        var squad = new List<int>();
        for (int n = 0; n < 6; n++) squad.Add(sim.SpawnUnit(0, "kunoichi", 26 + n, 26, Stand));
        if (cursed) sim.Schedule(0, new CurseCommand(0, new[] { caster }, store.Id));
        sim.Schedule(1, new AttackBuildingCommand(0, squad.ToArray(), store.Id));
        int health = store.Health;
        sim.Run(20 * Tps);
        return health - store.Health;
    }

    [Fact]
    public void ACursedBuildingFallsSoonerToTheSameBlows()
    {
        int plain = Lost(cursed: false), cursed = Lost(cursed: true);
        Assert.True(plain > 0);
        Assert.True(cursed * 100 >= plain * 130, $"cursed {cursed} against {plain}");
    }

    [Fact]
    public void ItsOwnerCannotRepairACursedBuilding()
    {
        var sim = Flat();
        sim.SetFaction(1, "settlers");
        var hall = Place(sim, 1, "town_hall", 60, 60);
        for (int g = 0; g < hall.Stock.Length; g++) hall.Stock[g] = 500;
        var wall = Place(sim, 1, "stone_wall", 30, 30);
        int top = wall.Y + wall.Shape.Height - 1;
        sim.World.Set(30, top, 30, BlockType.Air);
        sim.World.Set(30, top - 1, 30, BlockType.Air);
        sim.Step();
        Assert.True(wall.Damaged);
        Assert.True(sim.Economy.Repairable(wall));

        int caster = sim.SpawnUnit(0, "shadow_caster", 30, 38, Stand);
        sim.Schedule(sim.Tick, new StanceCommand(0, new[] { caster }, UnitStance.Hold));
        sim.Schedule(sim.Tick, new CurseCommand(0, new[] { caster }, wall.Id));
        sim.Run(1);
        Assert.True(wall.Cursed > 0);
        Assert.False(sim.Economy.Repairable(wall));
        Assert.False(sim.Economy.WantsRepair(wall));

        int worker = sim.SpawnUnit(1, "worker", 32, 30, Stand);
        sim.Schedule(sim.Tick, new RepairCommand(1, new[] { worker }, wall.Id));
        int health = wall.Health;
        sim.Run(10 * Tps);
        Assert.Equal(health, wall.Health); // nothing mended while cursed
        Assert.NotEqual(UnitJob.Repair, sim.Units.Job[Index(sim, worker)]);

        // Once the curse lifts it can be mended again.
        sim.Run(wall.Cursed + 1);
        Assert.True(sim.Economy.Repairable(wall));
        sim.Schedule(sim.Tick, new RepairCommand(1, new[] { worker }, wall.Id));
        sim.Run(30 * Tps);
        Assert.True(wall.Health > health);
    }

    [Fact]
    public void CurseIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new CurseCommand(1, new[] { 7, 9 }, 40));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new CurseCommand(1, new[] { 7, 9 }, 40), back.Commands.Single().Command);
    }

    [Fact]
    public void TheSameCurseGivesTheSameHash()
    {
        ulong Play(bool curse)
        {
            var sim = Flat();
            var store = Place(sim, 1, "storehouse", 26, 18);
            int caster = sim.SpawnUnit(0, "shadow_caster", 20, 20, Stand);
            if (curse) sim.Schedule(0, new CurseCommand(0, new[] { caster }, store.Id));
            sim.Run(3 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(true), Play(true));
        Assert.NotEqual(Play(true), Play(false));
    }

    [Fact]
    public void ComputerPlayersCurseTheRivalBuildingTheirArmyStandsAt()
    {
        foreach (var level in new[] { AiLevel.Classic, AiLevel.Normal, AiLevel.Hard })
        {
            var sim = AiTests.WithStarts(96, (30, 48));
            sim.SetFaction(0, "kage");
            Learn(sim, 0);
            var hall = sim.Economy.TownHall(0)!;
            var store = Place(sim, 1, "storehouse", hall.X + 34, hall.Z);
            int caster = sim.SpawnUnit(0, "shadow_caster", hall.X + 28, hall.Z + 2);
            var squad = new List<int>();
            for (int n = 0; n < 3; n++) squad.Add(sim.SpawnUnit(0, "kunoichi", store.X - 1, store.Z + n));
            var ai = new AiPlayer(0, 1, level);
            var log = new List<Command>();
            AiTests.PlayLogged(sim, new[] { ai }, log, () => log.OfType<CurseCommand>().Any(), 5 * Tps);
            var curse = log.OfType<CurseCommand>().FirstOrDefault();
            Assert.True(curse != null, $"{level}: a curse cast");
            Assert.Equal(new[] { caster }, curse!.Units);
            Assert.Equal(store.Id, curse.Building);
            Assert.True(ai.CursesCast >= 1);
        }
    }
}
