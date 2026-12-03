using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Deepfolk's Teeming brood (see "Teeming brood" in docs/rules.md): once researched, every batch of theirs that
/// hatches several units at once hatches one more, for the same cost and time (<see cref="TechEffectType.Teeming"/>,
/// <see cref="EconomySystem.BatchOf"/>).
/// </summary>
public class TeemingTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(64, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(0, "deepfolk");
        if (learn) sim.Economy.Grant(0, sim.Content.Tech("deep_teeming"));
        return sim;
    }

    private static Building Place(Simulation sim, int owner, string def, int x, int z) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building(def), x, z) ?? throw new System.InvalidOperationException($"{def} does not fit");

    private static int Count(Simulation sim, int owner, string unit)
    {
        int def = sim.Content.Unit(unit).Index, n = 0;
        for (int i = 0; i < sim.Units.Count; i++)
            if (sim.Units.Owner[i] == owner && sim.Units.Def[i] == def) n++;
        return n;
    }

    [Fact]
    public void TeemingBroodIsADeepfolkTechAfterBroodWarrens()
    {
        var db = TestWorlds.Sim(TestWorlds.Flat(16, 8, 16, Ground)).Content;
        var tech = db.Tech("deep_teeming");
        Assert.Equal("Teeming brood", tech.Name);
        Assert.Equal("deepfolk", tech.Faction?.Id);
        Assert.Contains(tech.Requires, t => t.Id == "deep_warrens");
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.Teeming, e.Type);
        Assert.Equal(1, e.Amount);
    }

    [Fact]
    public void BatchesHatchOneMoreButSingleUnitsStayOne()
    {
        var sim = Flat(learn: true);
        var econ = sim.Economy;
        Assert.Equal(5, econ.BatchOf(0, sim.Content.Unit("skitterling")));
        Assert.Equal(4, econ.BatchOf(0, sim.Content.Unit("spitter")));
        Assert.Equal(1, econ.BatchOf(0, sim.Content.Unit("burrower")));
        Assert.Equal(1, econ.BatchOf(0, sim.Content.Unit("worker")));
        // Another player without it hatches the usual batch.
        Assert.Equal(4, econ.BatchOf(1, sim.Content.Unit("skitterling")));
    }

    [Theory]
    [InlineData(false, 4, 0)]
    [InlineData(true, 5, 1)]
    public void ABatchOfSkitterlingsCostsTheSameAndHatchesOneMore(bool learn, int hatched, int extra)
    {
        var sim = Flat(learn);
        var hall = Place(sim, 0, "town_hall", 10, 10);
        var brood = Place(sim, 0, "brood_chamber", 30, 10);
        var skitter = sim.Content.Unit("skitterling");
        hall.Stock[(int)Good.Food] = skitter.Cost.Single(c => c.Good == Good.Food).Amount;
        sim.Schedule(0, new TrainCommand(0, brood.Id, "skitterling"));
        sim.Run(skitter.TrainTicks + 2);
        Assert.Equal(hatched, Count(sim, 0, "skitterling"));
        Assert.Equal(0, hall.Stock[(int)Good.Food]);
        Assert.Empty(brood.Queue);
        Assert.Equal(extra, sim.Economy.TeemingHatched);
        Assert.All(Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Def[i] == skitter.Index),
            i => Assert.True(brood.ColumnDistance(sim.Units.X[i].FloorToInt(), sim.Units.Z[i].FloorToInt()) <= 3));
    }

    [Fact]
    public void ABurrowerStillHatchesAlone()
    {
        var sim = Flat(learn: true);
        var hall = Place(sim, 0, "town_hall", 10, 10);
        var brood = Place(sim, 0, "brood_chamber", 30, 10);
        foreach (var g in new[] { Good.Food, Good.Wood, Good.Stone, Good.Iron }) hall.Stock[(int)g] = 500;
        var burrower = sim.Content.Unit("burrower");
        sim.Schedule(0, new TrainCommand(0, brood.Id, "burrower"));
        sim.Run(burrower.TrainTicks + 2);
        Assert.Equal(1, Count(sim, 0, "burrower"));
        Assert.Equal(0, sim.Economy.TeemingHatched);
    }

    [Fact]
    public void TheBiggerBatchWaitsForHousingForAllOfIt()
    {
        var sim = Flat(learn: true);
        var hall = Place(sim, 0, "town_hall", 10, 10);
        var brood = Place(sim, 0, "brood_chamber", 30, 10);
        hall.Stock[(int)Good.Food] = 500;
        int housing = sim.Economy.Housing(0);
        // Room for four more, not five.
        for (int k = 0; k < housing - 4; k++) Assert.True(sim.SpawnUnit(0, "worker", 4 + k % 40, 30 + k / 40 * 2) > 0);
        var skitter = sim.Content.Unit("skitterling");
        sim.Schedule(0, new TrainCommand(0, brood.Id, "skitterling"));
        sim.Run(skitter.TrainTicks * 2);
        Assert.Equal(0, Count(sim, 0, "skitterling"));
        Assert.Single(brood.Queue);

        Place(sim, 0, "house", 10, 50);
        sim.Run(skitter.TrainTicks + Tps);
        Assert.Equal(5, Count(sim, 0, "skitterling"));
    }
}
