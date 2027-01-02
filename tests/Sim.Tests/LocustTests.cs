using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Locust swarms (World/WorldEventSystem.Locusts.cs): a living cloud that drifts from field to field stripping them,
/// burned by fire, turned away by smoke, left nothing by fields harvested early.
/// </summary>
public class LocustTests
{
    private const int Ground = 8;
    private const int Tps = Simulation.TicksPerSecond;

    private static Simulation Land(ulong seed = 1)
    {
        var w = TestWorlds.Flat(256, 32, 256, Ground);
        var sim = TestWorlds.Sim(w, seed);
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(1, 206, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.WorldEvents = true;
        return sim;
    }

    private static WorldEventDef Def(Simulation sim) => sim.Content.WorldEvents.First(e => e.Kind == WorldEventKind.Locusts);

    /// <summary>The swarm is announced (where it rises is then known), and the fields are laid round it before it rises.</summary>
    private static WorldEvent Announce(Simulation sim)
    {
        var e = sim.Happenings.Announce(Def(sim));
        Assert.NotNull(e);
        return e!;
    }

    private static void Rise(Simulation sim, WorldEvent e)
    {
        sim.Run((int)(e.StartsAt - sim.Tick) + 1);
        Assert.True(e.On);
    }

    private static Building Field(Simulation sim, int owner, int x, int z, string kind = "farm")
    {
        var b = sim.Economy.PlaceFinished(owner, sim.Content.Building(kind), x, z);
        Assert.NotNull(b);
        return b!;
    }

    private static (int X, int Z) Mid(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    private static void RunUntil(Simulation sim, Func<bool> done, int ticks, string what)
    {
        for (int t = 0; t < ticks && !done(); t++) sim.Run(1);
        Assert.True(done(), what);
    }

    [Fact]
    public void TheSwarmIsData()
    {
        var sim = Land();
        var def = Def(sim);
        Assert.Equal("locust_swarm", def.Id);
        Assert.True(def.Radius > 0 && def.Count > 0 && def.Strength > 0);
        Assert.True(sim.Content.Building("smudge_fire").Smudge > 0);
    }

    [Fact]
    public void ItMakesForTheNearestFieldAndStripsIt()
    {
        var sim = Land();
        var e = Announce(sim);
        var near = Field(sim, 0, e.X + 14, e.Z - 3);
        var far = Field(sim, 1, e.X - 40, e.Z - 3);
        Rise(sim, e);
        Assert.Equal(e.Def.Strength, e.Strength);
        sim.Run(Tps);
        Assert.Equal(near.Id, e.Target);
        Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.LocustsHeading && g.Player == 0 && g.Detail == near.Id);
        RunUntil(sim, () => near.Bare(sim.Tick), 30 * Tps, "the near field is stripped");
        Assert.True(near.Stripped);
        Assert.Equal(1, e.Fields);
        Assert.True(e.Strength > e.Def.Strength, "it grows as it feeds");
        Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.FieldStripped && g.Player == 0);
        Assert.False(far.Bare(sim.Tick));
        // It goes on to the next, and tells that side it is coming.
        sim.Run(2 * Tps);
        Assert.Equal(far.Id, e.Target);
        Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.LocustsHeading && g.Player == 1);
        // The stripped field grows again in time.
        Assert.InRange(near.BareUntil, sim.Tick - 3 * Tps + WorldEventSystem.StripTicks, sim.Tick + WorldEventSystem.StripTicks);
    }

    [Fact]
    public void ABareFarmBringsNothingIn()
    {
        var sim = Land();
        var farm = Field(sim, 0, 60, 112);
        int worker = sim.SpawnUnit(0, "worker", 62, 114);
        var store = sim.Economy.NearestStorage(0, 62, 114)!;
        Announce(sim);
        sim.Schedule(sim.Tick, new HarvestEarlyCommand(0, farm.Id));
        sim.Schedule(sim.Tick + 1, new WorkCommand(0, new[] { worker }, farm.Id));
        sim.Run(2);
        Assert.True(farm.Bare(sim.Tick));
        int before = store.Stock[(int)Good.Food];
        sim.Run(50 * Tps);
        Assert.Equal(before, store.Stock[(int)Good.Food]);
        int i = sim.Units.IndexOf(worker);
        Assert.Equal(0, sim.Units.CarryAmount[i]);
        // Once it has grown again the farmer brings food in as ever.
        sim.Run(40 * Tps);
        Assert.True(store.Stock[(int)Good.Food] > before);
    }

    [Fact]
    public void ASmudgeFireKeepsItOffAField()
    {
        var sim = Land();
        var e = Announce(sim);
        var near = Field(sim, 0, e.X + 14, e.Z - 3);
        var far = Field(sim, 1, e.X - 30, e.Z - 3);
        var (nx, nz) = Mid(near);
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("smudge_fire"), nx + 4, nz));
        Assert.True(sim.Happenings.Covered(nx, nz, 0));
        Rise(sim, e);
        sim.Run(Tps);
        Assert.Equal(far.Id, e.Target);
        RunUntil(sim, () => far.Bare(sim.Tick), 40 * Tps, "the other field is stripped");
        Assert.False(near.Bare(sim.Tick));
    }

    [Fact]
    public void SmokeDrivesItOffAndBurnsIt()
    {
        var sim = Land();
        var e = Announce(sim);
        var field = Field(sim, 0, e.X + 14, e.Z - 3);
        Rise(sim, e);
        sim.Run(Tps);
        Assert.Equal(field.Id, e.Target);
        // A smudge fire lit in its way, between it and the field.
        Assert.NotNull(sim.Economy.PlaceFinished(0, sim.Content.Building("smudge_fire"), e.SwarmX + 3, e.SwarmZ));
        int before = e.Strength;
        sim.Run(2 * Tps);
        Assert.True(e.Smoked);
        Assert.True(e.Strength < before);
        int x0 = e.SwarmX;
        sim.Run(2 * Tps);
        Assert.True(e.SwarmX < x0, "driven back away from the smoke");
        Assert.False(field.Bare(sim.Tick));
    }

    [Fact]
    public void FirebrandsBurnItAwayButBladesBarelyTouchIt()
    {
        var sim = Land();
        var e = Announce(sim);
        var field = Field(sim, 0, e.X + 10, e.Z - 3);
        var (fx, fz) = Mid(field);
        var spears = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(0, "spearman", fx - 2 + k % 4, fz - 1 + k / 4)).ToArray();
        Rise(sim, e);
        RunUntil(sim, () => e.Target == field.Id && e.Feeding > 0, 20 * Tps, "it settles on the field over the spearmen");
        int before = e.Strength;
        sim.Run(5 * Tps);
        Assert.True(before - e.Strength <= 12, "blades and spears barely touch it");
        Assert.True(e.Burned[0] > 0);
        // With firebrands lit the same spearmen burn it away before it is done feeding on the next field.
        sim.Schedule(sim.Tick, new FirebrandCommand(0, spears));
        sim.Run(1);
        Assert.True(sim.Combat.Brand(sim.Units.IndexOf(spears[0])));
        RunUntil(sim, () => e.Phase == WorldEventPhase.Over, 20 * Tps, "the swarm is burned away");
        Assert.Equal(SwarmEnd.Burned, e.Outcome);
        Assert.True(e.Burned[0] > e.Def.Strength / 2);
    }

    [Fact]
    public void HarvestingEarlyLeavesItNothing()
    {
        var sim = Land();
        var farm = Field(sim, 0, 80, 60);
        var store = sim.Economy.NearestStorage(0, 83, 63)!;
        int food = store.Stock[(int)Good.Food];
        // With no swarm about there is nothing to harvest early for.
        sim.Schedule(sim.Tick, new HarvestEarlyCommand(0, farm.Id));
        sim.Run(1);
        Assert.False(farm.Bare(sim.Tick));
        var e = Announce(sim);
        var other = Field(sim, 1, e.X - 30, e.Z - 3);
        var near = Field(sim, 0, e.X + 12, e.Z - 3);
        // Brought in a minute early it would only grow again before the swarm rises: it is brought in as it rises.
        sim.Run((int)(e.StartsAt - sim.Tick) - 1);
        sim.Schedule(sim.Tick, new HarvestEarlyCommand(0, near.Id));
        sim.Schedule(sim.Tick, new HarvestEarlyCommand(1, farm.Id)); // not theirs
        sim.Run(1);
        Assert.True(near.Bare(sim.Tick));
        Assert.False(near.Stripped);
        Assert.False(farm.Bare(sim.Tick));
        var nearStore = sim.Economy.NearestStorage(0, Mid(near).X, Mid(near).Z)!;
        Assert.True(nearStore.Stock[(int)Good.Food] >= WorldEventSystem.EarlyRounds * sim.Economy.FarmYieldOf(0) + (nearStore == store ? food : 0));
        Rise(sim, e);
        sim.Run(Tps);
        Assert.Equal(other.Id, e.Target);
    }

    [Fact]
    public void ItFliesOffGorgedOrHungry()
    {
        var sim = Land();
        var e = Announce(sim);
        var field = Field(sim, 0, e.X + 10, e.Z - 3);
        Rise(sim, e);
        RunUntil(sim, () => field.Bare(sim.Tick), 30 * Tps, "stripped");
        // Nothing else to eat: it flies off hungry.
        RunUntil(sim, () => e.Phase == WorldEventPhase.Over, (WorldEventSystem.StarveSeconds + 3) * Tps, "it flies off");
        Assert.Equal(SwarmEnd.Starved, e.Outcome);

        var sim2 = Land(2);
        var e2 = Announce(sim2);
        for (int k = 0; k < e2.Def.Count; k++) Field(sim2, k % 2, e2.X - 24 + (k % 4) * 8 - 3, e2.Z + 6 + (k / 4) * 8);
        Rise(sim2, e2);
        RunUntil(sim2, () => e2.Phase == WorldEventPhase.Over, e2.Def.Ticks, "it strips its fill");
        Assert.Equal(SwarmEnd.Gorged, e2.Outcome);
        Assert.Equal(e2.Def.Count, e2.Fields);
    }

    [Fact]
    public void ItEatsBerryBushesAndSaplings()
    {
        var sim = Land();
        var e = Announce(sim);
        for (int dx = -1; dx <= 1; dx++) sim.World.Set(e.X + dx, Ground + 1, e.Z, BlockType.BerryBush);
        Rise(sim, e);
        sim.Run(2 * Tps);
        Assert.Equal(3, e.Bushes);
        Assert.Equal(BlockType.Air, sim.World.Get(e.X, Ground + 1, e.Z));
    }

    [Fact]
    public void ItNeverHurtsAnyone()
    {
        var sim = Land();
        var e = Announce(sim);
        var field = Field(sim, 0, e.X + 10, e.Z - 3);
        int worker = sim.SpawnUnit(0, "worker", Mid(field).X, Mid(field).Z);
        int hp = sim.Units.Hp[sim.Units.IndexOf(worker)], health = field.Health;
        Rise(sim, e);
        RunUntil(sim, () => field.Bare(sim.Tick), 30 * Tps, "stripped");
        Assert.Equal(hp, sim.Units.Hp[sim.Units.IndexOf(worker)]);
        Assert.Equal(health, field.Health);
    }

    [Fact]
    public void SameInputsSameHash()
    {
        ulong Play()
        {
            var sim = Land();
            var e = Announce(sim);
            Field(sim, 0, e.X + 14, e.Z - 3);
            Field(sim, 1, e.X - 20, e.Z + 6);
            sim.Run(e.Def.WarnTicks + 40 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Play(), Play());
    }

    // --- Town governors and computer players --------------------------------------------------------

    /// <summary>One town in the west of the map (the swarm rises out in the middle), a farm east of its hall toward it.</summary>
    private static (Simulation Sim, Building Hall, Building Farm) Town(int wood = 200)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, Ground));
        sim.Map.Starts.Add(new StartArea(0, 40, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.WorldEvents = true;
        var hall = sim.Economy.TownHall(0)!;
        var store = sim.Economy.NearestStorage(0, 40, 128)!;
        store.Stock[(int)Good.Wood] = wood;
        store.Stock[(int)Good.Stone] = wood;
        store.Stock[(int)Good.Food] = 500;
        var farm = Field(sim, 0, hall.X + hall.Def.SizeX + 6, hall.Z);
        for (int k = 0; k < 4; k++) sim.SpawnUnit(0, "worker", hall.X - 3 + k, hall.Z - 3);
        return (sim, hall, farm);
    }

    private static void Play(Simulation sim, Rts.Sim.AI.AiPlayer? ai, int ticks, Func<bool>? done = null)
    {
        for (int t = 0; t < ticks && (done == null || !done()); t++)
        {
            ai?.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
    }

    [Fact]
    public void AGovernorLaysASmudgeFireByItsFieldWhenASwarmIsAnnounced()
    {
        var (sim, hall, farm) = Town();
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(Tps);
        var (fx, fz) = Mid(farm);
        Assert.False(sim.Happenings.Covered(fx, fz, 0));
        Announce(sim);
        sim.Run(6 * Tps);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Smudge > 0);
        Assert.True(sim.Happenings.Covered(fx, fz, 0));
        Assert.True(sim.Automation.GovernorSmudges >= 1);
        // The workers put it up, and the swarm passes the field by.
        var e = sim.Happenings.Swarm!;
        sim.Run((int)(e.StartsAt - sim.Tick) + 60 * Tps);
        Assert.False(farm.Bare(sim.Tick) && farm.Stripped);
    }

    [Fact]
    public void AGovernorHarvestsEarlyWhereTheSwarmHeadsAndSendsFirebrands()
    {
        var (sim, hall, farm) = Town(wood: 0); // nothing to build a smudge fire with
        var spears = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(0, "spearman", hall.X + k, hall.Z + hall.Def.SizeZ + 3)).ToArray();
        sim.Schedule(0, new GovernCommand(0, hall.Id, GovernorFocus.Growth));
        sim.Run(Tps);
        var store = sim.Economy.NearestStorage(0, 40, 128)!;
        var e = Announce(sim);
        Rise(sim, e);
        store.Stock[(int)Good.Wood] = 20; // enough for firebrands, not a smudge fire
        RunUntil(sim, () => farm.Bare(sim.Tick), 60 * Tps, "the governor brings the crop in before the swarm strips it");
        Assert.False(farm.Stripped);
        Assert.True(sim.Automation.GovernorEarlyHarvests >= 1);
        // With no field left to eat it lingers over the town: the soldiers go at it with firebrands.
        var (hx, hz) = Mid(hall);
        RunUntil(sim, () => sim.Automation.GovernorBrands > 0, 60 * Tps, "firebrands are lit");
        Assert.Contains(spears, id => sim.Combat.Brand(sim.Units.IndexOf(id)));
        RunUntil(sim, () => e.Burned[0] > 30, 60 * Tps, "they burn it");
    }

    [Fact]
    public void AComputerPlayerLaysSmudgeFiresHarvestsEarlyAndBurnsTheSwarm()
    {
        var (sim, hall, farm) = Town();
        for (int k = 0; k < 8; k++) sim.SpawnUnit(0, "spearman", hall.X + k % 4, hall.Z + hall.Def.SizeZ + 3 + k / 4);
        var ai = new Rts.Sim.AI.AiPlayer(0, 1, Rts.Sim.AI.AiLevel.Normal);
        Play(sim, ai, 5 * Tps);
        var e = Announce(sim);
        Play(sim, ai, 20 * Tps);
        Assert.True(ai.SmudgesLaid >= 1);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Def.Smudge > 0);
        Assert.Contains(ai.Journal, j => j.Text.Contains("smudge fire"));

        // Another with nothing to build one with brings its crop in early and sends fire at the cloud.
        var (sim2, hall2, farm2) = Town(wood: 0);
        for (int k = 0; k < 8; k++) sim2.SpawnUnit(0, "spearman", hall2.X + k % 4, hall2.Z + hall2.Def.SizeZ + 3 + k / 4);
        var ai2 = new Rts.Sim.AI.AiPlayer(0, 1, Rts.Sim.AI.AiLevel.Normal);
        Play(sim2, ai2, 5 * Tps);
        var e2 = Announce(sim2);
        Play(sim2, ai2, (int)(e2.StartsAt - sim2.Tick) + 1);
        sim2.Economy.NearestStorage(0, 40, 128)!.Stock[(int)Good.Wood] = 20;
        Play(sim2, ai2, 60 * Tps, () => farm2.Bare(sim2.Tick));
        Assert.True(farm2.Bare(sim2.Tick));
        Assert.False(farm2.Stripped);
        Assert.True(ai2.EarlyHarvests >= 1);
        Play(sim2, ai2, 60 * Tps, () => e2.Burned[0] > 30);
        Assert.True(ai2.SwarmHunts > 0);
        Assert.True(e2.Burned[0] > 30);
    }
}
