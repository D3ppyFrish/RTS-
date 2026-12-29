using System;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// A governed town keeps itself in wood (issue #720, AutomationSystem.GovernorWood.cs): on seed 3 the only woods in
/// reach lay past a wolf den the player had seen, so no automatic worker would go there and the town stood idle for 20
/// minutes. Now the governor grows its own trees at a forester's lodge, staffs it, and says which den is in the way.
/// </summary>
public class GovernorWoodTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int DenX = 70, DenZ = 40;

    /// <summary>
    /// A governed hall at (20, 36) with little wood, room round it, a wood at columns 100..110 east of it and (with
    /// <paramref name="den"/>) a seen wolf den between them.
    /// </summary>
    private static (Simulation Sim, Building Hall, Lair? Den) Town(bool den, int wood = 80)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 96, Ground));
        sim.Fog = true;
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 20, 36) ?? throw new InvalidOperationException("no room");
        sim.Economy.PlaceFinished(0, sim.Content.Building("house"), 20, 50);
        hall.Stock[(int)Good.Food] = 600;
        hall.Stock[(int)Good.Wood] = wood;
        hall.Stock[(int)Good.Stone] = 100;
        sim.Schedule(sim.Tick, new ReserveCommand(0, Good.Food, ReserveCommand.Most)); // nobody trained
        for (int x = 100; x <= 110; x += 3)
            for (int z = 34; z <= 46; z += 3) TestWorlds.Tree(sim.World, x, z, 6);
        Lair? lair = null;
        if (den)
        {
            lair = sim.Monsters.Place(sim.Content.Unit("wolf"), DenX, DenZ)!;
            int scout = sim.SpawnUnit(0, "worker", DenX, DenZ - 4);
            sim.Run(VisionSystem.UpdateTicks + 1);
            sim.Units.Remove(scout);
        }
        var ids = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(0, "worker", 26 + k, 44)).ToArray();
        sim.Schedule(sim.Tick, new AutomateCommand(0, ids, true));
        sim.Schedule(sim.Tick, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        return (sim, hall, lair);
    }

    private static Building? Lodge(Simulation sim) => sim.Buildings.All.FirstOrDefault(b => b.Owner == 0 && b.Def.Plants > 0 && !b.Planned);

    private static int AtLodge(Simulation sim, Building lodge)
    {
        int n = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == 0 && sim.Units.Job[i] == UnitJob.Quarry && sim.Units.JobTarget[i] == lodge.Id) n++;
        return n;
    }

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks && !done(); t++) sim.Step();
    }

    [Fact]
    public void ADenKeepingTheTownFromTheWoodsGetsALodgeStaffedWithForesters()
    {
        var (sim, hall, den) = Town(den: true);
        RunUntil(sim, () => Lodge(sim) is { Active: true } l && AtLodge(sim, l) >= l.Def.WorkerSlots, 150 * Tps);
        var lodge = Lodge(sim);
        Assert.NotNull(lodge);
        Assert.True(lodge!.Active, "the lodge was built");
        Assert.Equal(lodge.Def.WorkerSlots, AtLodge(sim, lodge));
        // Out of the den's way, by the town.
        long dx = lodge.X - DenX, dz = lodge.Z - DenZ;
        Assert.True(dx * dx + dz * dz > 20L * 20, "the lodge keeps clear of the den");
        Assert.Same(den, sim.Automation.DenBlockingWood(0));
        Assert.Same(den, sim.Automation.Report(hall.Id)!.Value.Den);
        Assert.Contains(sim.Events.After(0, 0), e => e.Kind == GameEventKind.DenBlocksWood && e.Subject == den!.Id);
        Assert.All(Enumerable.Range(0, sim.Units.Count), i => Assert.False(sim.Units.Owner[i] == 0 && sim.Units.JobX[i] >= 100
            && sim.Units.Job[i] == UnitJob.Gather, "nobody was sent past the den"));
    }

    [Fact]
    public void ForestersGoBackToOtherWorkOnceWoodIsPlenty()
    {
        var (sim, hall, _) = Town(den: true);
        RunUntil(sim, () => Lodge(sim) is { Active: true } l && AtLodge(sim, l) > 0, 150 * Tps);
        var lodge = Lodge(sim)!;
        Assert.True(AtLodge(sim, lodge) > 0);
        hall.Stock[(int)Good.Wood] = AutomationSystem.ForestWoodPlenty + 100;
        sim.Run(AutomationSystem.GovernTicks * 2);
        Assert.Equal(0, AtLodge(sim, lodge));
    }

    [Fact]
    public void WithoutADenInTheWayNoLodgeIsBuilt()
    {
        var (sim, hall, _) = Town(den: false);
        sim.Run(60 * Tps);
        Assert.Null(Lodge(sim));
        Assert.Null(sim.Automation.DenBlockingWood(0));
        Assert.Null(sim.Automation.Report(hall.Id)!.Value.Den);
    }

    [Fact]
    public void WithPlentyOfWoodNoLodgeIsBuilt()
    {
        var (sim, _, _) = Town(den: true, wood: AutomationSystem.ForestWoodShort + 300);
        sim.Run(60 * Tps);
        Assert.Null(Lodge(sim));
    }
}
