using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Automatic workers keep clear of dens they know of (AutomationSystem.Dens.cs): found playtesting issue #702, where a
/// governed town lost a worker every 20 to 30 seconds to the wolves by its start, walking past their den to far trees.
/// </summary>
public class DenKeepClearTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int DenX = 50, DenZ = 24;

    /// <summary>A hall at (10, 20), a wood at columns 80..90 east of it, and (with <paramref name="den"/>) a wolf den between them.</summary>
    private static (Simulation Sim, int[] Workers, Lair? Den) Town(bool den, bool seen = true)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 64, Ground));
        sim.Fog = true;
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 20) ?? throw new InvalidOperationException("no room");
        hall.Stock[(int)Good.Food] = 500;
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Food, ReserveCommand.Most)); // nobody trained
        for (int x = 80; x <= 90; x += 3)
            for (int z = 18; z <= 30; z += 3) TestWorlds.Tree(sim.World, x, z, 6);
        Lair? lair = null;
        if (den)
        {
            lair = sim.Monsters.Place(sim.Content.Unit("wolf"), DenX, DenZ)!;
            if (seen)
            {
                int scout = sim.SpawnUnit(0, "worker", DenX, DenZ - 4);
                sim.Run(VisionSystem.UpdateTicks + 1);
                sim.Units.Remove(scout);
            }
        }
        var ids = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "worker", 18 + k, 24)).ToArray();
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        return (sim, ids, lair);
    }

    private static int CuttingEast(Simulation sim, int[] ids) => ids.Count(id =>
        sim.Units.IndexOf(id) is var i and >= 0 && sim.Units.Job[i] == UnitJob.Gather && sim.Units.JobX[i] >= 80);

    [Fact]
    public void WorkersAreNotSentPastADenTheyKnowOf()
    {
        var (sim, ids, _) = Town(den: true);
        sim.Run(10 * Tps);
        Assert.Equal(0, CuttingEast(sim, ids));
        Assert.All(ids, id => Assert.True(sim.Units.IndexOf(id) >= 0, "nobody was killed"));
    }

    [Fact]
    public void WithoutTheDenTheyCutTheWood()
    {
        var (sim, ids, _) = Town(den: false);
        sim.Run(10 * Tps);
        Assert.Equal(ids.Length, CuttingEast(sim, ids));
    }

    [Fact]
    public void ADenNeverSeenOrClearedIsNotShunned()
    {
        var (sim, ids, _) = Town(den: true, seen: false);
        sim.Run(3 * Tps);
        Assert.True(CuttingEast(sim, ids) > 0, "an unseen den is not known");

        var (sim2, ids2, den) = Town(den: true);
        foreach (int id in den!.Pack.ToArray()) sim2.Units.Remove(id);
        sim2.Run(10 * Tps);
        Assert.True(CuttingEast(sim2, ids2) > 0, "a den whose pack is gone is not shunned");
    }
}
