using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Computer players and world events (see <see cref="AiPlayer"/>, AiPlayer.WorldEvents.cs).</summary>
public class AiWorldEventTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>One town in the west of a flat map with soldiers and workers at home, world events on.</summary>
    private static (Simulation Sim, Building Hall) Town(int soldiers = 10, int workers = 6)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.WorldEvents = true;
        for (int k = 0; k < soldiers; k++) sim.SpawnUnit(0, "spearman", 48 + k % 5, 120 + k / 5);
        for (int k = 0; k < workers; k++) sim.SpawnUnit(0, "worker", 48 + k % 3, 136 + k / 3);
        return (sim, sim.Economy.TownHall(0)!);
    }

    private static void Play(Simulation sim, AiPlayer ai, int ticks, Func<bool>? done = null)
    {
        for (int t = 0; t < ticks && (done == null || !done()); t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
    }

    private static WorldEventDef Def(Simulation sim, WorldEventKind kind) => sim.Content.WorldEvents.First(e => e.Kind == kind);

    [Fact]
    public void ItHoldsTheFallenStarAndDigsItsLode()
    {
        var (sim, hall) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 5 * Tps);
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Starfall))!;
        Play(sim, ai, (int)(e.StartsAt - sim.Tick) - 1);
        Assert.Equal(1, ai.EventParties);
        Assert.NotEmpty(ai.EventPartyIds);
        // Waiting off the crater, out of the blast.
        var u = sim.Units;
        Assert.All(ai.EventPartyIds, id => Assert.True(IntMath.Distance(u.X[u.IndexOf(id)].FloorToInt(), u.Z[u.IndexOf(id)].FloorToInt(), e.X, e.Z) > e.Def.Radius + 1));
        Play(sim, ai, 90 * Tps);
        Assert.True(e.Landed);
        Assert.NotEmpty(ai.StarDiggerIds);
        Assert.True(e.Left < e.Lode.Count, "its workers dig the lode");
        Assert.Contains(ai.EventPartyIds, id => IntMath.Distance(u.X[u.IndexOf(id)].FloorToInt(), u.Z[u.IndexOf(id)].FloorToInt(), e.X, e.Z) <= e.Def.Radius + 6);
    }

    [Fact]
    public void EvenEasyWalksItsUnitsOutOfWhereAStarWillFall()
    {
        var (sim, _) = Town(soldiers: 0, workers: 0);
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Starfall))!;
        int worker = sim.SpawnUnit(0, "worker", e.X, e.Z);
        int hp = sim.Units.Hp[sim.Units.IndexOf(worker)];
        Play(sim, ai, (int)(e.StartsAt - sim.Tick) + 2);
        Assert.True(e.Landed);
        int i = sim.Units.IndexOf(worker);
        Assert.True(i >= 0 && sim.Units.Hp[i] == hp, "it walked out before the star struck");
    }

    [Fact]
    public void ItTradesAtATravellingFair()
    {
        var (sim, hall) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        hall.Stock[(int)Good.Food] = 1000;
        hall.Stock[(int)Good.Wood] = 1000;
        int iron = sim.Economy.Stock(0, Good.Iron);
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Fair))!;
        Play(sim, ai, (int)(e.StartsAt - sim.Tick) + 30 * Tps);
        Assert.NotEmpty(ai.EventPartyIds);
        Assert.True(sim.Happenings.AtFair(0));
        Assert.True(ai.FairLots > 0);
        Assert.True(sim.Economy.Stock(0, Good.Iron) > iron);
    }

    [Fact]
    public void ItHuntsTheHerdAsItPasses()
    {
        var (sim, _) = Town(soldiers: 15);
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Migration))!;
        var log = new System.Text.StringBuilder();
        for (int s = 0; s < 40 && e.Hunted == 0 && sim.Tick < e.EndsAt; s++)
        {
            Play(sim, ai, 5 * Tps, () => e.Hunted > 0);
            var u = sim.Units;
            log.Append($" t{sim.Tick / Tps}:");
            foreach (int id in ai.EventPartyIds.Take(2)) { int i = u.IndexOf(id); log.Append($" p{u.X[i].FloorToInt()},{u.Z[i].FloorToInt()} {u.Order[i]} {u.Combat[i]} {u.Target[i]}"); }
            foreach (int id in e.Herd.Take(2)) { int i = u.IndexOf(id); log.Append($" e{id}@{u.X[i].FloorToInt()},{u.Z[i].FloorToInt()} hp{u.Hp[i]} {u.Order[i]}"); }
        }
        Assert.True(e.Hunted > 0, log.ToString());
        Assert.True(ai.EventParties > 0, string.Join("; ", ai.Journal.Select(j => $"{j.Tick / Tps}: {j.Text}")));
        Assert.True(e.Hunted > 0, string.Join("; ", ai.Journal.Select(j => $"{j.Tick / Tps}: {j.Text}")));
    }

    [Fact]
    public void TheClassicPlayerPaysEventsNoHeed()
    {
        var (sim, _) = Town();
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Fair))!;
        Play(sim, ai, (int)(e.StartsAt - sim.Tick) + 10 * Tps);
        Assert.Equal(0, ai.EventParties);
    }
}
