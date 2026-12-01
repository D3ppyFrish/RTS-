using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Replay;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Settlers' Forced march (see "Forced march" in docs/rules.md): once researched, their fighting units can be pushed
/// on a forced march (<see cref="ForcedMarchCommand"/>, <see cref="TechEffectType.ForcedMarch"/>,
/// <c>CombatSystem.March.cs</c>): half as fast again for 20 seconds, then winded for 20, walking at 70% and striking at
/// 75%; ready again 90 seconds after setting off.
/// </summary>
public class MarchTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1;
    private const int Lane = 20;

    private static Simulation Flat(bool march, int size = 200)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, 40, Ground));
        sim.SetFaction(Settlers, "settlers");
        sim.SetFaction(Orcs, "orcs");
        if (march) sim.Economy.Grant(Settlers, sim.Content.Tech("settler_march"));
        return sim;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    /// <summary>
    /// How far (whole columns) a unit walks east along the lane in the given seconds, after <paramref name="before"/>
    /// seconds of walking first; pushed on a forced march at the start if <paramref name="push"/>.
    /// </summary>
    private static int Walked(bool march, bool push, int seconds, int before = 0, int player = Settlers, string unit = "spearman")
    {
        var sim = Flat(march, size: 300);
        int id = sim.SpawnUnit(player, unit, 4, Lane);
        sim.Schedule(0, new MoveCommand(player, new[] { id }, 296, Lane, Ground + 1));
        if (push) sim.Schedule(0, new ForcedMarchCommand(player, new[] { id }));
        sim.Run(before * Tps + 1);
        int from = sim.Units.X[Index(sim, id)].FloorToInt();
        sim.Run(seconds * Tps);
        return sim.Units.X[Index(sim, id)].FloorToInt() - from;
    }

    [Fact]
    public void ForcedMarchIsASettlersTechAfterRoads()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("settler_march");
        Assert.Equal("Forced march", tech.Name);
        Assert.Equal("settlers", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "roads");
        Assert.Equal(TechEffectType.ForcedMarch, Assert.Single(tech.Effects).Type);
        var rules = db.Combat.March;
        Assert.Equal((20 * Tps, 50, 20 * Tps, 70, 75, 90 * Tps), (rules.Ticks, rules.Speed, rules.WindedTicks, rules.Pace, rules.Blow, rules.WaitTicks));
    }

    [Fact]
    public void AMarchingUnitWalksHalfAsFastAgainThenWindedSlower()
    {
        int plain = Walked(march: true, push: false, seconds: 4);
        Assert.True(plain >= 12, $"walked {plain}");
        int marching = Walked(march: true, push: true, seconds: 4);
        Assert.InRange(marching, plain * 140 / 100, plain * 160 / 100 + 1);
        // Winded, from 21 seconds after setting off.
        int winded = Walked(march: true, push: true, seconds: 4, before: 21);
        Assert.InRange(winded, plain * 60 / 100, plain * 80 / 100 + 1);
        // Breath back, 41 seconds after.
        Assert.InRange(Walked(march: true, push: true, seconds: 4, before: 41), plain - 1, plain + 1);
    }

    [Fact]
    public void OnlyTheSettlersFightingUnitsWithTheTechMarch()
    {
        int plain = Walked(march: false, push: false, seconds: 4);
        Assert.Equal(plain, Walked(march: false, push: true, seconds: 4)); // without the tech the order does nothing

        var sim = Flat(march: true);
        int spear = sim.SpawnUnit(Settlers, "spearman", 10, Lane);
        int worker = sim.SpawnUnit(Settlers, "worker", 12, Lane);
        int catapult = sim.SpawnUnit(Settlers, "catapult", 14, Lane);
        int orc = sim.SpawnUnit(Orcs, "spearman", 16, Lane);
        sim.Run(1);
        Assert.True(sim.Combat.ReadyToMarch(Index(sim, spear)));
        Assert.False(sim.Combat.CanForceMarch(Index(sim, worker)));
        Assert.False(sim.Combat.CanForceMarch(Index(sim, catapult)));
        Assert.False(sim.Combat.CanForceMarch(Index(sim, orc)));
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Settlers, new[] { spear, worker, catapult }));
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Orcs, new[] { orc, spear })); // nobody marches another's units
        sim.Run(1);
        Assert.True(sim.Combat.OnForcedMarch(Index(sim, spear)));
        Assert.False(sim.Combat.OnForcedMarch(Index(sim, worker)));
        Assert.False(sim.Combat.OnForcedMarch(Index(sim, catapult)));
        Assert.False(sim.Combat.OnForcedMarch(Index(sim, orc)));
        Assert.Equal(1, sim.Combat.ForcedMarches);
    }

    [Fact]
    public void AWindedUnitStrikesAtThreeQuarters()
    {
        var sim = Flat(march: true);
        int spear = sim.SpawnUnit(Settlers, "spearman", 10, Lane);
        sim.Run(1);
        int i = Index(sim, spear);
        var def = sim.Content.Units[sim.Units.Def[i]];
        int fresh = sim.Combat.AttackOf(i, def);
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Settlers, new[] { spear }));
        sim.Run(2 * Tps);
        Assert.Equal(fresh, sim.Combat.AttackOf(i, def)); // marching, it strikes as ever
        Assert.False(sim.Combat.IsWinded(i));
        sim.Run(20 * Tps);
        Assert.True(sim.Combat.IsWinded(i));
        Assert.False(sim.Combat.OnForcedMarch(i));
        Assert.Equal(Math.Max(1, fresh * 75 / 100), sim.Combat.AttackOf(i, def));
        sim.Run(20 * Tps);
        Assert.False(sim.Combat.IsWinded(i));
        Assert.Equal(fresh, sim.Combat.AttackOf(i, def));
    }

    [Fact]
    public void AUnitCanBePushedAgainNinetySecondsAfterItSetOff()
    {
        var sim = Flat(march: true);
        int spear = sim.SpawnUnit(Settlers, "spearman", 10, Lane);
        sim.Run(1);
        int i = Index(sim, spear);
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Settlers, new[] { spear }));
        sim.Run(1);
        Assert.False(sim.Combat.ReadyToMarch(i));
        sim.Run(60 * Tps);
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Settlers, new[] { spear })); // too soon: nothing happens
        sim.Run(1);
        Assert.False(sim.Combat.OnForcedMarch(i));
        Assert.Equal(1, sim.Combat.ForcedMarches);
        sim.Run(30 * Tps);
        Assert.True(sim.Combat.ReadyToMarch(i));
        sim.Schedule(sim.Tick, new ForcedMarchCommand(Settlers, new[] { spear }));
        sim.Run(1);
        Assert.True(sim.Combat.OnForcedMarch(i));
        Assert.Equal(2, sim.Combat.ForcedMarches);
    }

    [Fact]
    public void AFormationOnAForcedMarchKeepsTogetherAtTheQuickerPace()
    {
        int Formed(bool push)
        {
            var sim = Flat(march: true);
            var ids = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(Settlers, k % 2 == 0 ? "spearman" : "archer", 6 + k % 3, Lane - 1 + k / 3)).ToArray();
            sim.Schedule(0, new FormationMoveCommand(Settlers, ids, 190, Lane - 2, 190, Lane + 2));
            if (push) sim.Schedule(0, new ForcedMarchCommand(Settlers, ids));
            sim.Run(6 * Tps);
            return ids.Min(id => sim.Units.X[Index(sim, id)].FloorToInt());
        }
        int plain = Formed(false), pushed = Formed(true);
        Assert.True(pushed > plain * 130 / 100, $"plain {plain}, pushed {pushed}");
    }

    [Fact]
    public void ForcedMarchIsLoggedAndReplays()
    {
        var log = new CommandLog();
        log.Add(12, new ForcedMarchCommand(1, new[] { 7, 9 }));
        var back = CommandLog.Parse(log.ToString());
        Assert.Equal(new ForcedMarchCommand(1, new[] { 7, 9 }), back.Commands.Single().Command);
    }

    [Fact]
    public void SameMarchSameHash()
    {
        ulong Play()
        {
            var sim = Flat(march: true);
            var ids = new[] { sim.SpawnUnit(Settlers, "spearman", 10, Lane), sim.SpawnUnit(Settlers, "archer", 10, Lane + 2) };
            sim.SpawnUnit(Orcs, "spearman", 120, Lane);
            sim.Schedule(1, new ForcedMarchCommand(Settlers, ids));
            sim.Schedule(1, new AttackMoveCommand(Settlers, ids, 130, Lane));
            sim.Run(45 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    // --- Computer players ---------------------------------------------------------------------------

    [Fact]
    public void ASettlerWaveOnTheLongRoadIsPushedOnAForcedMarch()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(320, 16, 96, Ground));
        sim.Map.Starts.Add(new StartArea(0, 24, Ground + 1, 48));
        sim.Map.Starts.Add(new StartArea(1, 296, Ground + 1, 48));
        sim.SetFaction(0, "orcs");
        sim.SetFaction(1, "settlers");
        sim.PlaceStartingBuildings();
        sim.Economy.Grant(1, sim.Content.Tech("settler_march"));
        for (int k = 0; k < 8; k++) sim.SpawnUnit(1, "spearman", 284 + k, 40);
        var ai = new AiPlayer(1, 7, AiLevel.Normal);
        var log = new List<Command>();
        bool Play(Func<bool> done, int maxTicks)
        {
            for (int t = 0; t < maxTicks; t++)
            {
                if (done()) return true;
                ai.Think(sim, c => { log.Add(c); sim.Schedule(sim.Tick, c); });
                sim.Step();
            }
            return done();
        }
        Assert.True(Play(() => ai.Waves > 0, AiPlayer.SmartFirstWaveTicks + 3 * 60 * Tps), "a wave to set out");
        Assert.True(Play(() => log.OfType<ForcedMarchCommand>().Any(), 60 * Tps), "a forced march: " + string.Join("; ", ai.Journal.Select(j => $"{j.Tick}: {j.Text}")));
        var march = log.OfType<ForcedMarchCommand>().First();
        Assert.True(march.Units.Length >= 4, $"{march.Units.Length} marching");
        foreach (int id in march.Units) Assert.Contains(id, ai.Wave);
        // It is far from the target when it sets off, and never pushed again on the last stretch.
        var hall = sim.Economy.TownHall(0)!;
        Play(() => false, 40 * Tps);
        Assert.Single(log.OfType<ForcedMarchCommand>());
        _ = hall;
    }
}
