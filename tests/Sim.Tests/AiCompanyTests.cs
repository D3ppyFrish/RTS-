using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Computer players hire the mercenary companies they have seen (see AiPlayer.Companies.cs).</summary>
public class AiCompanyTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int CampX = 110, CampZ = 128;

    private static Simulation Map(int gold)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, Ground));
        sim.Fog = true;
        sim.SetFaction(0, "settlers");
        sim.SetFaction(1, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 60, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(1, 230, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(12);
        sim.Mercs.Add(CampX, Ground + 1, CampZ, sim.Content.Companies.First(c => c.Id == "grey_cowls"));
        sim.SpawnUnit(0, "worker", CampX - 4, CampZ);
        foreach (var b in sim.Buildings.All.Where(b => b.Owner == 0 && b.Def.Storage)) { b.Stock[(int)Good.Gold] = gold; break; }
        sim.Run(2);
        return sim;
    }

    private static void Play(Simulation sim, AiPlayer ai, int ticks, Func<bool> done)
    {
        for (int t = 0; t < ticks && !done(); t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
    }

    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void ARichComputerPlayerHiresACompanyItHasSeen(AiLevel level)
    {
        var sim = Map(gold: 600);
        var co = sim.Mercs.Companies[0];
        var ai = new AiPlayer(0, 1, level);
        Play(sim, ai, 30 * Tps, () => co.State == CompanyState.Hired);
        Assert.Equal(CompanyState.Hired, co.State);
        Assert.Equal(0, co.Holder);
        Assert.Equal(1, ai.CompaniesHired);
    }

    [Fact]
    public void ItKeepsItsGoldWhenItIsNeitherRichNorThreatened()
    {
        var sim = Map(gold: 150);
        var co = sim.Mercs.Companies[0];
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Play(sim, ai, 30 * Tps, () => false);
        Assert.Equal(CompanyState.Camped, co.State);
    }

    [Fact]
    public void TheClassicLevelLeavesThemBe()
    {
        var sim = Map(gold: 2000);
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        Play(sim, ai, 30 * Tps, () => false);
        Assert.Equal(CompanyState.Camped, sim.Mercs.Companies[0].State);
    }
}
