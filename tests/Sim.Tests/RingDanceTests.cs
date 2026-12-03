using System;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The Fey's Ring dance (see "Ring dance" in docs/rules.md): once researched, an enemy within 4 columns of one of their
/// finished fairy rings is caught in the dance and walks at half pace (<see cref="TechEffectType.RingDance"/>,
/// <c>CombatSystem.RingDance.cs</c>).
/// </summary>
public class RingDanceTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Stand = Ground + 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Fey = 0, Rival = 1;
    private const int RingX = 40, RingZ = 30; // a 3 by 3 ring: columns 40 to 42, rows 30 to 32

    private static Simulation Flat(bool learn)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 64, Ground));
        sim.Fog = false;
        sim.SetFaction(Fey, "fey");
        if (learn) sim.Economy.Grant(Fey, sim.Content.Tech("fey_ring_dance"));
        return sim;
    }

    private static Building Ring(Simulation sim, int owner = Fey, int x = RingX, int z = RingZ) =>
        sim.Economy.PlaceFinished(owner, sim.Content.Building("fairy_ring"), x, z) ?? throw new InvalidOperationException("no room");

    /// <summary>How far (whole columns) a unit walks east along row <paramref name="lane"/> in two seconds, past the ring.</summary>
    private static int Walked(bool learn, int lane, int player = Rival, string unit = "spearman")
    {
        var sim = Flat(learn);
        Ring(sim);
        int id = sim.SpawnUnit(player, unit, RingX - 4, lane, Stand);
        sim.Schedule(0, new MoveCommand(player, new[] { id }, 90, lane, Stand));
        sim.Run(2 * Tps);
        return sim.Units.X[sim.Units.IndexOf(id)].FloorToInt() - (RingX - 4);
    }

    [Fact]
    public void RingDanceIsAFeyTech()
    {
        var db = ContentDb.Default;
        var tech = db.Tech("fey_ring_dance");
        Assert.Equal("Ring dance", tech.Name);
        Assert.Equal("fey", tech.Faction?.Id);
        Assert.Contains(db.Tech("fey_wild_woods"), tech.Requires);
        var e = Assert.Single(tech.Effects);
        Assert.Equal(TechEffectType.RingDance, e.Type);
        Assert.Equal(4, e.Radius);
        Assert.Equal(50, e.Percent);
        Assert.Contains("fey_ring_dance", AiPlayer.TechOrder);
        Assert.Contains("fey_ring_dance", AiPlayer.HardTechOrder);

        var sim = Flat(learn: false);
        Assert.Null(sim.Economy.RingDance(Fey));
        sim.Economy.Grant(Fey, sim.Content.Tech("fey_ring_dance"));
        Assert.Equal(50, sim.Economy.RingDance(Fey)!.Percent);
        Assert.Null(sim.Economy.RingDance(Rival)); // only the player who researched it
    }

    [Fact]
    public void AnEnemyByTheRingWalksAtHalfPace()
    {
        const int lane = RingZ + 4; // a row 2 beyond the footprint, inside the reach
        int plain = Walked(learn: false, lane), dancing = Walked(learn: true, lane);
        Assert.True(plain >= 6, $"walked {plain}");
        Assert.InRange(dancing, plain * 40 / 100, plain * 60 / 100 + 1);
    }

    [Fact]
    public void TheirOwnAndThoseOutOfReachWalkAsEver()
    {
        // Their own units dance through their rings unslowed.
        Assert.Equal(Walked(learn: false, RingZ + 4, Fey, "sprite"), Walked(learn: true, RingZ + 4, Fey, "sprite"));
        // An enemy further than 4 columns from the footprint is not caught.
        Assert.Equal(Walked(learn: false, RingZ + 8), Walked(learn: true, RingZ + 8));
    }

    [Fact]
    public void OnlyFinishedRingsOfThePlayerWithTheTechDance()
    {
        var sim = Flat(learn: true);
        var store = sim.Economy.PlaceFinished(Fey, sim.Content.Building("storehouse"), 70, 50)!;
        foreach (var g in Goods.All) store.Stock[(int)g] = 500;
        sim.Schedule(0, new BuildCommand(Fey, Array.Empty<int>(), "fairy_ring", RingX, RingZ));
        sim.Run(1);
        Assert.Contains(sim.Buildings.All, b => b.Owner == Fey && b.State == BuildingState.Site);
        int near = sim.SpawnUnit(Rival, "spearman", RingX + 1, RingZ + 4, Stand);
        sim.Step();
        Assert.Equal(0, sim.Combat.DanceOf(sim.Units.IndexOf(near))); // a ring still being built catches nobody

        // A finished ring of a player without the tech catches nobody either; one of theirs does.
        var other = Flat(learn: false);
        Ring(other);
        int a = other.SpawnUnit(Rival, "spearman", RingX + 1, RingZ + 4, Stand);
        other.Step();
        Assert.Equal(0, other.Combat.DanceOf(other.Units.IndexOf(a)));
        other.Economy.Grant(Fey, other.Content.Tech("fey_ring_dance"));
        other.Step();
        Assert.Equal(50, other.Combat.DanceOf(other.Units.IndexOf(a)));
        Assert.True(other.Combat.Dancing(other.Units.IndexOf(a)));

        // Wild monsters are caught too.
        int wild = other.SpawnUnit(Simulation.WildPlayer, "wolf", RingX - 2, RingZ + 1, Stand);
        other.Step();
        Assert.Equal(50, other.Combat.DanceOf(other.Units.IndexOf(wild)));
    }

    [Fact]
    public void TheRingDanceNumbersAreChecked()
    {
        var files = ContentTests.Files();
        files["techs.json"] = files["techs.json"].Replace("\"type\": \"ring_dance\", \"radius\": 4, \"percent\": 50", "\"type\": \"ring_dance\", \"radius\": 4, \"percent\": 100");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("tech 'fey_ring_dance', effect 1:", e.Message);
    }
}
