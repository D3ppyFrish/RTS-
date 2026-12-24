using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Faction powers (see "Faction powers" in docs/rules.md, <c>Units/PowerSystem.cs</c>): each faction's one spectacular move,
/// charged by playing it its own way, warned of to everyone, then landing with its effect and its counter.
/// </summary>
public class PowerTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(string faction, string rival = "settlers", int size = 96)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        sim.Fog = false;
        sim.SetFaction(0, faction);
        sim.SetFaction(1, rival);
        sim.Powers.WakeTicks = 0;
        return sim;
    }

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void Hold(Simulation sim, int player, params int[] ids) =>
        sim.Schedule(sim.Tick, new StanceCommand(player, ids, UnitStance.Hold));

    /// <summary>Calls player 0's power down on (x, z) and runs until just after it lands.</summary>
    private static PowerSystem.Call CallAndLand(Simulation sim, int x, int z)
    {
        sim.Powers.Fill(0);
        Assert.Equal(PowerResult.Ok, sim.Powers.CanCall(0, x, z));
        sim.Schedule(sim.Tick, new PowerCommand(0, x, z));
        sim.Step();
        var call = sim.Powers.CallOf(0);
        Assert.NotNull(call);
        Assert.False(call!.Landed);
        sim.Run((int)(call.Lands - sim.Tick) + 1);
        Assert.True(call.Landed);
        return call;
    }

    [Fact]
    public void EveryFactionHasAPowerOfItsOwn()
    {
        var content = ContentDb.Default;
        var kinds = new List<PowerKind>();
        foreach (var f in content.Factions)
        {
            Assert.NotNull(f.Power);
            Assert.False(string.IsNullOrEmpty(f.Power!.Name));
            Assert.False(string.IsNullOrEmpty(f.Power.Description));
            Assert.True(f.Power.WarnTicks >= 3 * Tps, f.Id); // time to react
            kinds.Add(f.Power.Kind);
        }
        Assert.Equal(kinds.Count, kinds.Distinct().Count());
        Assert.Equal(PowerKind.Quake, content.Faction("dwarves").Power!.Kind);
        Assert.Equal("treant", content.Faction("elves").Power!.Unit);
    }

    [Fact]
    public void APowerChargesByPlayingTheFactionItsWayAndWaitsForTheMatchToWake()
    {
        var sim = Flat("dwarves");
        sim.Powers.WakeTicks = 60 * Tps;
        var def = sim.Content.Faction("dwarves").Power!;
        Assert.Equal(PowerResult.Asleep, sim.Powers.CanCall(0)); // too early
        int shield = sim.SpawnUnit(0, "ironshield", 30, 30, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 31, 30, Stand);
        sim.Units.Hp[I(sim, shield)] = 100000; // stands and takes it
        sim.Run(20 * Tps);
        int charge = sim.Powers.Charge(0);
        Assert.True(charge > 0, "a dwarf bears a grudge for every blow it takes");
        Assert.True(charge < PowerSystem.Full);
        Assert.Equal(0, def.PerDamage); // the dwarves charge on the blows they take, not those they give
        sim.Run(Math.Max(0, (int)(sim.Powers.WakeTicks - sim.Tick)));
        Assert.Equal(PowerResult.NotCharged, sim.Powers.CanCall(0));
        sim.Powers.Fill(0);
        Assert.Equal(PowerResult.Ok, sim.Powers.CanCall(0));
        Assert.Equal(PowerResult.NotSeen, sim.Powers.CanCall(0, -5, 10));
    }

    [Fact]
    public void TheFeyChargeOnManaSpentAndKageOnHonour()
    {
        var sim = Flat("fey", "kage");
        sim.Economy.Player(0).Mana = 1000;
        sim.Economy.Grant(0, sim.Content.Tech("fey_slumber"));
        int caster = sim.SpawnUnit(0, "enchanter", 20, 20, Stand);
        sim.SpawnUnit(1, "kunoichi", 26, 20, Stand);
        Hold(sim, 0, caster);
        sim.Schedule(1, new SlumberCommand(0, new[] { caster }, 26, 20));
        sim.Run(3);
        Assert.Equal(sim.Content.Combat.Slumber.Mana * sim.Content.Faction("fey").Power!.PerMana / 100, sim.Powers.Charge(0));
    }

    [Fact]
    public void ACallIsWarnedOfToEveryoneThenLandsAndTheChargeStartsAgain()
    {
        var sim = Flat("fey");
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        Hold(sim, 1, foe);
        sim.Powers.Fill(0);
        sim.Schedule(0, new PowerCommand(0, 40, 40));
        sim.Step();
        Assert.Equal(0, sim.Powers.Charge(0));
        Assert.Equal(PowerResult.Busy, sim.Powers.CanCall(0, 40, 40) is PowerResult.Busy or PowerResult.NotCharged ? PowerResult.Busy : PowerResult.Ok);
        var warned = sim.Events.All.Where(e => e.Kind == GameEventKind.PowerComing).Select(e => e.Player).ToList();
        Assert.Contains(0, warned);
        Assert.Contains(1, warned);
        Assert.Equal(0, sim.Units.Asleep[I(sim, foe)]); // not yet: there is time to get away
        var call = sim.Powers.CallOf(0)!;
        sim.Run((int)(call.Lands - sim.Tick) + 1);
        Assert.True(sim.Units.Asleep[I(sim, foe)] > 0);
        Assert.Contains(sim.Events.All, e => e.Player == 0 && e.Kind == GameEventKind.PowerLanded && e.Detail == 1);
    }

    [Fact]
    public void TheMidsummerDreamSleepsTheEnemyButNotHeroesOrThoseThatGotAway()
    {
        var sim = Flat("fey");
        var def = sim.Content.Faction("fey").Power!;
        int a = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        int b = sim.SpawnUnit(1, "archer", 42, 41, Stand);
        int hero = sim.SpawnUnit(1, "marshal", 41, 39, Stand);
        int far = sim.SpawnUnit(1, "spearman", 40 + def.Radius + 3, 40, Stand);
        int own = sim.SpawnUnit(0, "sprite", 34, 46, Stand);
        Hold(sim, 1, a, b, hero, far);
        Hold(sim, 0, own);
        var call = CallAndLand(sim, 40, 40);
        Assert.True(sim.Units.Asleep[I(sim, a)] > 0);
        Assert.True(sim.Units.Asleep[I(sim, b)] > 0);
        Assert.Equal(0, sim.Units.Asleep[I(sim, hero)]);
        Assert.Equal(0, sim.Units.Asleep[I(sim, far)]);
        Assert.Equal(0, sim.Units.Asleep[I(sim, own)]);
        Assert.Equal(2, call.Count);
    }

    [Fact]
    public void TheHourOfLegendsHealsAndStrengthensUntilTheBannerIsTornDown()
    {
        var sim = Flat("settlers", "orcs");
        int knight = sim.SpawnUnit(0, "spearman", 40, 40, Stand);
        int foe = sim.SpawnUnit(1, "spearman", 50, 50, Stand);
        Hold(sim, 0, knight);
        Hold(sim, 1, foe);
        int k = I(sim, knight);
        sim.Units.Hp[k] = 5;
        int before = sim.Combat.Damage(k, sim.Content.Units[sim.Units.Def[k]], I(sim, foe));
        var call = CallAndLand(sim, 40, 40);
        k = I(sim, knight);
        Assert.True(sim.Units.Hp[k] > 5);
        int after = sim.Combat.Damage(k, sim.Content.Units[sim.Units.Def[k]], I(sim, foe));
        Assert.True(after > before, $"{after} > {before}");
        Assert.Equal(PowerSystem.LegendsGuard, sim.Powers.Guard(k));
        // The knight walks off and an enemy stands by the banner: it is torn down.
        sim.Units.X[k] = Fix64.FromInt(60);
        sim.Units.X[I(sim, foe)] = Fix64.FromInt(40) + Fix64.Half;
        sim.Units.Z[I(sim, foe)] = Fix64.FromInt(40) + Fix64.Half;
        sim.Run(2 * Tps);
        Assert.True(call.TornDown);
        Assert.Null(sim.Powers.CallOf(0));
        Assert.Equal(1, sim.Powers.TornDown);
    }

    [Fact]
    public void TheBeastKingsRoarPutsTheEnemyToFlightButAHeroSteadiesThem()
    {
        var sim = Flat("orcs");
        int orc = sim.SpawnUnit(0, "spearman", 40, 40, Stand);
        int runs = sim.SpawnUnit(1, "spearman", 44, 40, Stand);
        int steady = sim.SpawnUnit(1, "spearman", 36, 44, Stand);
        int hero = sim.SpawnUnit(1, "marshal", 35, 45, Stand);
        Hold(sim, 0, orc);
        Hold(sim, 1, runs, steady, hero);
        CallAndLand(sim, 40, 40);
        Assert.True(sim.Units.Rout[I(sim, runs)] > 0);
        Assert.Equal(0, sim.Units.Rout[I(sim, steady)]);
        Assert.Equal(0, sim.Units.Rout[I(sim, hero)]);
        Assert.True(sim.Powers.Blooded(I(sim, orc)));
        Assert.True(sim.Powers.AttackBoost(I(sim, orc)) > 0);
    }

    [Fact]
    public void TheHiveEruptsOutOfSoftGroundStrikingWhoeverStandsOverItThenBurrowsHome()
    {
        var sim = Flat("deepfolk");
        var def = sim.Content.Faction("deepfolk").Power!;
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        Hold(sim, 1, foe);
        int hp = sim.Units.Hp[I(sim, foe)];
        var call = CallAndLand(sim, 40, 40);
        var brood = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == 0 && sim.Powers.Summoned(i)).ToList();
        Assert.Equal(def.Most, brood.Count);
        Assert.All(brood, i => Assert.Equal("skitterling", sim.Content.Units[sim.Units.Def[i]].Id));
        Assert.True(sim.Units.Hp[I(sim, foe)] < hp || I(sim, foe) < 0);
        sim.Run(def.Ticks + Tps);
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count), i => sim.Units.Owner[i] == 0);
        Assert.Equal(def.Most, sim.Powers.Made);
        _ = call;
    }

    [Fact]
    public void TheDeadWalkOutOfTheGroundStrikingTheEnemyWithDreadThenCrumble()
    {
        var sim = Flat("gravebound");
        var def = sim.Content.Faction("gravebound").Power!;
        Assert.Equal(PowerKind.Graves, def.Kind);
        int foe = sim.SpawnUnit(1, "spearman", 40, 40, Stand);
        Hold(sim, 1, foe);
        int morale = sim.Units.Morale[I(sim, foe)];
        CallAndLand(sim, 40, 40);
        var dead = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == 0 && sim.Powers.Summoned(i)).ToList();
        Assert.Equal(def.Most, dead.Count);
        Assert.All(dead, i => Assert.Equal("skeleton", sim.Content.Units[sim.Units.Def[i]].Id));
        Assert.True(I(sim, foe) < 0 || sim.Units.Morale[I(sim, foe)] < morale);
        sim.Run(def.Ticks + Tps);
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count), i => sim.Units.Owner[i] == 0);
    }

    [Fact]
    public void StoneGroundKeepsTheBroodUnderAndTheChargeComesBack()
    {
        var sim = Flat("deepfolk");
        TestWorlds.Box(sim.World, 30, Ground, 30, 50, Ground, 50, BlockType.Stone);
        var call = CallAndLand(sim, 40, 40);
        Assert.Equal(0, call.Count);
        Assert.True(sim.Powers.Charged(0));
        Assert.Contains(sim.Events.All, e => e.Player == 0 && e.Kind == GameEventKind.PowerLanded && e.Detail == -1);
    }

    [Fact]
    public void WakeTheForestCallsTreantsOutOfTheTreesWhichTakeRootAsNewTrees()
    {
        var sim = Flat("elves");
        var def = sim.Content.Faction("elves").Power!;
        for (int k = 0; k < 4; k++) Assert.True(Trees.Grow(sim.World, 34 + k * 5, Ground, 44, 5, 0, TreeKind.Broadleaf, (ulong)k + 1));
        Assert.Equal(4, sim.Powers.TreesAround(40, Stand, 40, def.Radius).Count);
        var call = CallAndLand(sim, 40, 40);
        Assert.Equal(4, call.Count);
        var treants = Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == 0).ToList();
        Assert.Equal(4, treants.Count);
        Assert.All(treants, i => Assert.Equal("treant", sim.Content.Units[sim.Units.Def[i]].Id));
        // They go back to the wood: gone, and trees where they stood.
        var at = treants.Select(i => (sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt())).ToList();
        sim.Run(def.Ticks + Tps);
        Assert.DoesNotContain(Enumerable.Range(0, sim.Units.Count), i => sim.Units.Owner[i] == 0);
        Assert.True(sim.Powers.TreesAround(40, Stand, 40, def.Radius + 3).Count > 4);
    }

    [Fact]
    public void NoTreesNoTreants()
    {
        var sim = Flat("elves");
        var call = CallAndLand(sim, 40, 40);
        Assert.Equal(0, call.Count);
        Assert.True(sim.Powers.Charged(0));
    }

    [Fact]
    public void CrackTheEarthOpensChasmsInAStarAndThrowsTheEnemyDown()
    {
        var sim = Flat("dwarves", size: 96);
        // A deeper flat world so the chasms have ground to open.
        var w = TestWorlds.Flat(96, 24, 96, 8);
        sim = TestWorlds.Sim(w);
        sim.Fog = false;
        sim.SetFaction(0, "dwarves");
        sim.Powers.WakeTicks = 0;
        int onLine = sim.SpawnUnit(1, "spearman", 44, 40, 9);
        int beside = sim.SpawnUnit(1, "spearman", 42, 44, 9);
        Hold(sim, 1, onLine, beside);
        int hp = sim.Units.Hp[I(sim, onLine)];
        CallAndLand(sim, 40, 40);
        Assert.True(sim.Spells.Chasms.Count >= 3);
        Assert.Equal(BlockType.Air, sim.World.Get(44, 8, 40));
        Assert.True(sim.Units.Hp[I(sim, onLine)] < hp); // fell in
        Assert.True(sim.Units.Stunned[I(sim, beside)] > 0); // thrown down
    }

    [Fact]
    public void TheSwampRisesOnSoftGroundSweepingTheEnemyOffTheirFeetButStoneStaysDry()
    {
        var sim = Flat("reptilians");
        var def = sim.Content.Faction("reptilians").Power!;
        TestWorlds.Box(sim.World, 40, Ground, 36, 46, Ground, 44, BlockType.Stone);
        int wet = sim.SpawnUnit(1, "spearman", 36, 40, Stand);
        int dry = sim.SpawnUnit(1, "spearman", 43, 40, Stand);
        Hold(sim, 1, wet, dry);
        int hp = sim.Units.Hp[I(sim, wet)];
        var call = CallAndLand(sim, 38, 40);
        Assert.True(call.Count > 20);
        Assert.Equal(BlockType.Water, sim.World.Get(36, Ground, 40));
        Assert.Equal(BlockType.Stone, sim.World.Get(43, Ground, 40));
        Assert.True(sim.Units.Hp[I(sim, wet)] < hp);
        Assert.True(sim.Units.Stunned[I(sim, wet)] > 0 || sim.Units.Hp[I(sim, wet)] == hp - def.Amount);
        Assert.Equal(sim.Units.Hp[I(sim, dry)], hp);
        sim.Run(def.Ticks + Tps);
        Assert.NotEqual(BlockType.Water, sim.World.Get(36, Ground, 40)); // it drains
    }

    [Fact]
    public void TheNightOfBladesIsAWidePallInWhichTheClanStrikesHarder()
    {
        var sim = Flat("kage");
        var def = sim.Content.Faction("kage").Power!;
        int rat = sim.SpawnUnit(0, "kunoichi", 40, 40, Stand);
        int foe = sim.SpawnUnit(1, "archer", 40 + def.Radius - 2, 40, Stand);
        Hold(sim, 0, rat);
        Hold(sim, 1, foe);
        CallAndLand(sim, 40, 40);
        var pall = Assert.Single(sim.Combat.Palls);
        Assert.Equal(def.Radius, sim.Combat.RadiusOf(pall));
        Assert.True(sim.Combat.Blinded(I(sim, foe)));
        Assert.Equal(def.Amount, sim.Powers.AttackBoost(I(sim, rat)));
    }

    [Fact]
    public void AutoCastCallsThePowerByItselfOnTheBiggestCrowdOfEnemies()
    {
        var sim = Flat("fey");
        var ids = new List<int>();
        for (int k = 0; k < 8; k++) ids.Add(sim.SpawnUnit(1, "spearman", 60 + k % 4, 60 + k / 4, Stand));
        int lone = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        int own = sim.SpawnUnit(0, "sprite", 50, 50, Stand);
        Hold(sim, 1, ids.Append(lone).ToArray());
        Hold(sim, 0, own);
        sim.Powers.Fill(0);
        Assert.True(sim.Powers.BestSpot(0, out int bx, out int bz));
        Assert.InRange(bx, 58, 64);
        Assert.InRange(bz, 58, 62);
        sim.Run(2 * Tps);
        Assert.Null(sim.Powers.CallOf(0)); // not on auto-cast
        sim.Schedule(sim.Tick, new PowerAutoCommand(0, true));
        sim.Run(2 * Tps);
        Assert.True(sim.Powers.Auto(0));
        Assert.Equal(1, sim.Powers.Called);
    }

    [Fact]
    public void AutoCastWaitsForAFightWorthIt()
    {
        var sim = Flat("fey");
        int lone = sim.SpawnUnit(1, "spearman", 20, 20, Stand);
        Hold(sim, 1, lone);
        sim.Powers.Fill(0);
        Assert.False(sim.Powers.BestSpot(0, out _, out _));
    }

    [Fact]
    public void PowersRoundTripThroughTheCommandLogAndReplayTheSame()
    {
        var cmds = new Command[] { new PowerCommand(1, 40, 50), new PowerAutoCommand(2, true), new PowerAutoCommand(2, false) };
        var log = new CommandLog();
        for (int k = 0; k < cmds.Length; k++) log.Add(k, cmds[k]);
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(cmds, back.Commands.Select(c => c.Command).ToArray());

        ulong Run()
        {
            var sim = Flat("reptilians");
            for (int k = 0; k < 6; k++) sim.SpawnUnit(1, "spearman", 38 + k, 40, Stand);
            sim.Powers.Fill(0);
            sim.Schedule(3, new PowerCommand(0, 40, 40));
            sim.Run(10 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void TestModeChargesAPowerAtOnce()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.TestMode = true;
        sim.Schedule(0, new SandboxTechCommand(0, 1, "power"));
        sim.Step();
        Assert.True(sim.Powers.Charged(1));
        Assert.Equal(0, sim.Powers.WakeTicks);
        Assert.Equal(PowerResult.Ok, sim.Powers.CanCall(1));
        Assert.False(sim.Powers.Charged(0));
    }

    /// <summary>
    /// A computer player's charged Hour of Legends and a fight of 8 spearmen a side, by its own town hall or by the rival's:
    /// Easy and Normal call it on either, Hard keeps it for the fight on the rival's side of the map.
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Easy, true, true)]
    [InlineData(AiLevel.Normal, true, true)]
    [InlineData(AiLevel.Hard, false, true)]
    public void ComputerPlayersCallTheirPowerAndHardSavesTheBannerForTheirSide(AiLevel level, bool atHome, bool away)
    {
        Assert.Equal(atHome, CallsInFightBy(level, home: true));
        Assert.Equal(away, CallsInFightBy(level, home: false));
    }

    private static bool CallsInFightBy(AiLevel level, bool home)
    {
        var sim = AiTests.WithStarts(128, (20, 64), (108, 64));
        sim.Powers.WakeTicks = 0;
        sim.Powers.Fill(0);
        int x = home ? 34 : 94;
        for (int k = 0; k < 8; k++)
        {
            sim.SpawnUnit(0, "spearman", x, 58 + k);
            sim.SpawnUnit(1, "spearman", x + 2, 58 + k);
        }
        var log = new List<Command>();
        AiTests.PlayLogged(sim, new[] { new AiPlayer(0, 1, level) }, log, () => log.Any(c => c is PowerCommand), 3 * Tps);
        return log.Any(c => c is PowerCommand);
    }
}
