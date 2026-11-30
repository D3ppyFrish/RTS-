using System;
using System.Collections.Generic;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players and the goblins' keg bombers: holding the goblins' town they hire bombers only while they know of
/// an enemy wall or gate, keep them for a wave, and send them at the gate when the wave gets there.
/// </summary>
public class AiKegTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation WithStarts(int size, params (int X, int Z)[] starts)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(size, 16, size, Ground));
        for (int p = 0; p < starts.Length; p++) sim.Map.Starts.Add(new StartArea(p, starts[p].X, Ground + 1, starts[p].Z));
        sim.PlaceStartingBuildings();
        return sim;
    }

    private static bool Play(Simulation sim, IReadOnlyList<AiPlayer> players, Func<bool> done, int maxTicks, List<Command>? log = null)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            foreach (var ai in players) ai.Think(sim, c =>
            {
                log?.Add(c);
                sim.Schedule(sim.Tick, c);
            });
            sim.Step();
        }
        return done();
    }

    private static bool IsBomber(Simulation sim, string id) => sim.Content.Unit(id).Keg != null;

    /// <summary>A stone gate of player 1's, with stone wall either side, 10 columns west of its town hall.</summary>
    private static Building Gate(Simulation sim)
    {
        var hall = sim.Economy.TownHall(1)!;
        var gate = sim.Economy.PlaceFinished(1, sim.Content.Building("stone_gate"), hall.X - 10, hall.Z);
        Assert.NotNull(gate);
        for (int dz = 1; dz <= 4; dz++)
        {
            sim.Economy.PlaceFinished(1, sim.Content.Building("stone_wall"), hall.X - 10, gate!.Z - dz);
            sim.Economy.PlaceFinished(1, sim.Content.Building("stone_wall"), hall.X - 10, gate.Z + gate.Def.SizeZ - 1 + dz);
        }
        return gate!;
    }

    [Fact]
    public void HoldingTheGoblinsTownItHiresKegBombersOnlyOnceItKnowsOfAnEnemyWall()
    {
        var sim = WithStarts(192, (24, 96), (168, 96));
        var town = sim.Cities.Place(sim.Content.CityState("goblins"), 70, 96)!;
        Assert.NotNull(town);
        var hall = sim.Economy.TownHall(0)!;
        // Player 0's squad breaks the totem: it holds the town.
        var squad = Enumerable.Range(0, 12).Select(k => sim.SpawnUnit(0, "spearman", town.X - 2 + k % 4, town.Z + 3 + k / 4)).ToArray();
        sim.Schedule(sim.Tick, new AttackBuildingCommand(0, squad, town.TotemId));
        for (int t = 0; t < 90 * Tps && town.Holder != 0; t++) sim.Step();
        Assert.Equal(0, town.Holder);
        for (int k = 0; k < 3; k++) Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 8 + 6 * k, hall.Z - 14));

        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        var players = new[] { ai };
        var log = new List<Command>();
        void Stock()
        {
            foreach (var (good, n) in new[] { (Good.Food, 2000), (Good.Wood, 1000), (Good.Gold, 500), (Good.Iron, 200) })
                hall.Stock[(int)good] = Math.Max(hall.Stock[(int)good], n);
        }
        // No wall known: it hires the other goblins, never a bomber.
        Play(sim, players, () => { Stock(); return log.OfType<HireCommand>().Count() >= 2; }, 60 * Tps, log);
        var hires = log.OfType<HireCommand>().ToList();
        Assert.NotEmpty(hires);
        Assert.DoesNotContain(hires, h => IsBomber(sim, h.Unit));
        Assert.Equal(0, ai.Bombers(sim));

        // It sees a gate (a spearman of its stands by it): bombers first, up to KegsWanted.
        var gate = Gate(sim);
        Assert.True(sim.SpawnUnit(0, "spearman", gate.X - 4, gate.Z) > 0);
        Assert.True(Play(sim, players, () => { Stock(); return ai.Bombers(sim) >= AiPlayer.KegsWanted; }, 4 * 60 * Tps, log),
            $"bombers to be hired (has {ai.Bombers(sim)}, knows walls {ai.KnowsWalls(sim)})");
        Play(sim, players, () => { Stock(); return false; }, 60 * Tps, log);
        Assert.True(ai.Bombers(sim) <= AiPlayer.KegsWanted);
    }

    [Fact]
    public void KegBombersInAWaveGoForTheGateAndBlowItDown()
    {
        var sim = WithStarts(128, (24, 64), (100, 64));
        var gate = Gate(sim);
        var u = sim.Units;
        for (int k = 0; k < 8; k++) sim.SpawnUnit(0, "spearman", 18 + k, 72);
        var bombers = new[] { sim.SpawnUnit(0, "goblin_bomber", 20, 76), sim.SpawnUnit(0, "goblin_bomber", 24, 76) };
        Assert.All(bombers, id => Assert.True(id > 0));
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        var players = new[] { ai };
        Assert.True(Play(sim, players, () => ai.Waves > 0, AiPlayer.SmartFirstWaveTicks + 3 * 60 * Tps), "a wave to set out");
        Assert.All(bombers, id => Assert.Contains(id, ai.Wave));
        bool atGate = false;
        Assert.True(Play(sim, players, () =>
        {
            atGate |= bombers.Any(id => u.IndexOf(id) is var i && i >= 0 && u.TargetBuilding[i] == gate.Id);
            return sim.Combat.KegsBlown > 0;
        }, 4 * 60 * Tps), "a keg to blow");
        Assert.True(atGate, "the bombers to be sent at the gate");
        Assert.True(sim.Buildings.Get(gate.Id) is not { } g || g.Health < g.MaxHealth, "the gate to be hurt");
    }
}
