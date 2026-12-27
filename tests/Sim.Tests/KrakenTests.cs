using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// The kraken (MonsterSystem.Kraken.cs): it lies under the water out of everyone's reach, hunts the players' boats, rises
/// round one in a ring that can be sailed out of, grips what is left in it and drags it under, unless enough damage makes it
/// let go; killing it pays its deep's reward and leaves the kraken pearl.
/// </summary>
public class KrakenTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int Settlers = 0;

    /// <summary>A strip of land along the west edge (x &lt; 20) and open deep water east of it.</summary>
    private static Simulation Sea()
    {
        var w = TestWorlds.Flat(160, 16, 120, Ground);
        TestWorlds.Box(w, 20, 1, 0, 159, Ground, 119, BlockType.Water);
        return TestWorlds.Sim(w);
    }

    private static Kraken Kraken(Simulation sim, int x, int z, bool rouse = true)
    {
        var k = sim.Monsters.PlaceKraken(sim.Content.Unit("kraken"), x, z);
        Assert.NotNull(k);
        if (rouse) sim.Monsters.RouseKraken(k!);
        return k!;
    }

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    [Fact]
    public void TheKrakenLoadsAsADeepSeaMonsterThatCannotBeTamed()
    {
        var sim = Sea();
        var def = sim.Content.Unit("kraken");
        Assert.True(def.Sails && def.Deep && def.IsBoat);
        Assert.False(def.CanAttack);
        var kraken = def.Lair!.Kraken!;
        Assert.Equal(Biome.Ocean, def.Lair.Biome);
        Assert.Equal("kraken_pearl", kraken.Relic!.Id);
        Assert.Contains(sim.Content.WildMonsters, m => m.Id == "kraken");
        var k = Kraken(sim, 120, 60, rouse: false);
        Assert.DoesNotContain(sim.Monsters.Lairs, l => l == k.Lair); // no army or computer player walks to its deep
    }

    [Fact]
    public void UnderTheWaterNothingReachesIt()
    {
        var sim = Sea();
        var k = Kraken(sim, 100, 60, rouse: false);
        int schooner = sim.SpawnUnit(Settlers, "schooner", 104, 60);
        sim.Run(5 * Tps);
        int i = Index(sim, k.Unit);
        Assert.True(sim.Units.Delving[i]);
        Assert.Equal(KrakenState.Slumber, k.State);
        Assert.Equal(0, sim.Units.Target[Index(sim, schooner)]);
        Assert.Equal(sim.MaxHpOf(i), sim.Units.Hp[i]);
        // Ordered at it, the schooner cannot keep it as a target either.
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { schooner }, k.Unit));
        sim.Run(3 * Tps);
        Assert.Equal(sim.MaxHpOf(i), sim.Units.Hp[i]);
    }

    [Fact]
    public void ItHuntsABoatRisesGripsAndDragsItUnder()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Hunting, 10 * Tps, "the kraken to set out");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenHunts && e.Player == Settlers && e.Subject == boat);
        Assert.True(sim.Units.Delving[Index(sim, k.Unit)]);

        RunUntil(sim, () => k.State == KrakenState.Rising, 30 * Tps, "the kraken to rise round the boat");
        Assert.False(sim.Units.Delving[Index(sim, k.Unit)]);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenRises && e.Player == Settlers && e.Subject == boat);

        RunUntil(sim, () => k.State == KrakenState.Gripping, 5 * Tps, "the kraken to grip the boat");
        Assert.Equal(boat, k.Gripped);
        Assert.True(sim.Monsters.Gripped(Index(sim, boat)));
        // Held fast: ordered away, it does not sail.
        int bx = sim.Units.X[Index(sim, boat)].FloorToInt();
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { boat }, 40, 60));
        sim.Run(3 * Tps);
        Assert.Equal(bx, sim.Units.X[Index(sim, boat)].FloorToInt());
        Assert.True(sim.Units.Hp[Index(sim, boat)] < sim.MaxHpOf(Index(sim, boat))); // crushed in its arms

        RunUntil(sim, () => !sim.Units.Exists(boat), 12 * Tps, "the boat to be dragged under");
        Assert.Equal(1, k.Sunk);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenDragsDown && e.Player == Settlers && e.Subject == boat);
        Assert.Contains(sim.Monsters.DraggedUnder, d => d.Boat == boat);
        // Nothing more afloat: it goes home and rests.
        RunUntil(sim, () => k.State == KrakenState.Resting, 60 * Tps, "the kraken to go home");
        Assert.True(sim.Units.Delving[Index(sim, k.Unit)]);
    }

    [Fact]
    public void ABoatThatSailsOutOfTheRingInTimeIsMissed()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "schooner", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Rising, 40 * Tps, "the kraken to rise round the schooner");
        int i = Index(sim, boat);
        var rx = k.RiseX.FloorToInt();
        // Away from the ring's middle, at the schooner's pace.
        int away = sim.Units.X[i].FloorToInt() <= rx ? 30 : 150;
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { boat }, away, 60));
        RunUntil(sim, () => k.State != KrakenState.Rising, 5 * Tps, "the arms to close");
        Assert.Equal(KrakenState.Thrashing, k.State);
        Assert.Equal(1, k.Missed);
        Assert.Equal(0, k.Gripped);
        Assert.True(sim.Units.Exists(boat));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenBeatenOff && e.Detail == 1);
    }

    [Fact]
    public void MissedThreeTimesOnOneHuntItGivesUpAndGoesHome()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "schooner", 70, 60);
        var k = Kraken(sim, 120, 60);
        Assert.Equal(3, sim.Content.Unit("kraken").Lair!.Kraken!.Misses);
        for (int miss = 1; miss <= 3; miss++)
        {
            RunUntil(sim, () => k.State == KrakenState.Rising, 60 * Tps, $"the kraken to rise round the schooner ({miss})");
            int i = Index(sim, boat);
            // Out of the ring, away from its middle and from the shores.
            int bx = sim.Units.X[i].FloorToInt(), bz = sim.Units.Z[i].FloorToInt();
            int dx = bx <= k.RiseX.FloorToInt() ? -1 : 1, dz = bz <= k.RiseZ.FloorToInt() ? -1 : 1;
            if (bx + dx * 20 is < 30 or > 150) dx = 0;
            if (bz + dz * 20 is < 10 or > 110) dz = 0;
            if (dx == 0 && dz == 0) dz = bz < 60 ? 1 : -1;
            sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { boat }, bx + dx * 20, bz + dz * 20));
            RunUntil(sim, () => k.State != KrakenState.Rising, 5 * Tps, "the arms to close");
            Assert.Equal(KrakenState.Thrashing, k.State);
            Assert.Equal(miss, k.HuntMissed);
        }
        // The third miss ends the hunt, long before it would give up for time: it dives and goes home to rest.
        RunUntil(sim, () => k.State != KrakenState.Thrashing, 10 * Tps, "the kraken to stop thrashing");
        Assert.Equal(KrakenState.Diving, k.State);
        RunUntil(sim, () => k.State == KrakenState.Resting, 60 * Tps, "the kraken to go home");
        for (int t = 0; t < 30 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(KrakenState.Resting, k.State);
        }
        Assert.Equal(3, k.Missed);
        Assert.True(sim.Units.Exists(boat));
    }

    [Fact]
    public void EnoughDamageWhileItHoldsABoatMakesItLetGo()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 40 * Tps, "the kraken to grip the boat");
        int i = Index(sim, k.Unit);
        sim.Units.Hp[i] -= sim.Content.Unit("kraken").Lair!.Kraken!.Break;
        sim.Step();
        Assert.Equal(KrakenState.Thrashing, k.State);
        Assert.Equal(1, k.BeatenOff);
        Assert.False(sim.Units.Delving[Index(sim, k.Unit)]); // still up and open to blows
        Assert.False(sim.Monsters.Gripped(Index(sim, boat)));
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenBeatenOff && e.Detail == 0 && e.Player == Settlers);
        // Then it dives and comes again.
        RunUntil(sim, () => k.State == KrakenState.Hunting, 10 * Tps, "the kraken to dive and hunt on");
        Assert.True(sim.Units.Delving[Index(sim, k.Unit)]);
        Assert.True(sim.Units.Exists(boat));
        // Free again, the boat sails.
        int bx = sim.Units.X[Index(sim, boat)].FloorToInt();
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { boat }, 40, 60));
        sim.Run(4 * Tps);
        Assert.True(sim.Units.X[Index(sim, boat)].FloorToInt() < bx - 5);
    }

    [Fact]
    public void UpAtTheSurfaceItIsShotAtAndTakesMoreFromEveryHit()
    {
        var sim = Sea();
        int bait = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 40 * Tps, "the kraken to grip the boat");
        int i = Index(sim, k.Unit);
        int x = sim.Units.X[i].FloorToInt(), z = sim.Units.Z[i].FloorToInt();
        int schooner = sim.SpawnUnit(Settlers, "schooner", x, z + 6);
        int before = sim.Units.Hp[i];
        RunUntil(sim, () => sim.Units.Hp[Index(sim, k.Unit)] < before, 5 * Tps, "the schooner to shoot the kraken");
        Assert.Equal(k.Unit, sim.Units.Target[Index(sim, schooner)]);
        // The schooner's bolt is 8 piercing; through armour 2 and half again for being up at the surface.
        Assert.InRange(before - sim.Units.Hp[Index(sim, k.Unit)], 7, 14);
        Assert.True(sim.Units.Exists(bait));
    }

    [Fact]
    public void KillingItPaysItsDeepsRewardAndLeavesThePearl()
    {
        var sim = Sea();
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 4, 50)!;
        Array.Clear(hall.Stock);
        int bait = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 40 * Tps, "the kraken to grip the boat");
        // Hurt to its flee mark it goes home once...
        int i = Index(sim, k.Unit);
        sim.Units.Hp[i] = sim.MaxHpOf(i) / 5;
        RunUntil(sim, () => k.State == KrakenState.Resting, 60 * Tps, "the kraken to go home to heal");
        Assert.True(k.Fled);
        // ...and the next time it fights to the death.
        sim.Monsters.RouseKraken(k);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 60 * Tps, "the kraken to come back for the boat");
        i = Index(sim, k.Unit);
        sim.Units.Hp[i] = 1;
        int x = sim.Units.X[i].FloorToInt(), z = sim.Units.Z[i].FloorToInt();
        int schooner = sim.SpawnUnit(Settlers, "schooner", x, z + 5);
        sim.Schedule(sim.Tick, new AttackCommand(Settlers, new[] { schooner }, k.Unit));
        RunUntil(sim, () => k.Done, 6 * Tps, "the schooner to kill the kraken");
        sim.Step();
        Assert.True(k.Lair.Cleared);
        Assert.Equal(Settlers, k.Lair.ClearedBy);
        Assert.Equal((500, 150, 200), (hall.Stock[(int)Good.Gold], hall.Stock[(int)Good.Iron], hall.Stock[(int)Good.Planks]));
        Assert.Single(sim.Items.Items, it => it.Relic?.Id == "kraken_pearl");
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.LairCleared && e.Subject == k.Lair.Id);
        Assert.True(sim.Units.Exists(bait));
    }

    [Fact]
    public void HurtToItsFleeMarkItLetsGoAndGoesHomeToHeal()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 40 * Tps, "the kraken to grip the boat");
        int i = Index(sim, k.Unit);
        sim.Units.Hp[i] = sim.MaxHpOf(i) / 5;
        sim.Step();
        Assert.Equal(KrakenState.Diving, k.State);
        Assert.True(sim.Units.Delving[Index(sim, k.Unit)]);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.KrakenBeatenOff && e.Detail == 2);
        RunUntil(sim, () => k.State == KrakenState.Resting, 60 * Tps, "the kraken to get home");
        int hp = sim.Units.Hp[Index(sim, k.Unit)];
        sim.Run(10 * Tps);
        Assert.True(sim.Units.Hp[Index(sim, k.Unit)] >= hp + 9 * sim.Content.Unit("kraken").Lair!.Kraken!.Heal);
        Assert.True(k.Fled);
        Assert.True(sim.Units.Exists(boat));
    }

    [Fact]
    public void AWarshipOnWatchSailsOutOfTheRingOnItsOwn()
    {
        var sim = Sea();
        int schooner = sim.SpawnUnit(Settlers, "schooner", 70, 60);
        sim.Schedule(0, new SeaWatchCommand(Settlers, new[] { schooner }, SeaDuty.Station));
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State is KrakenState.Gripping or KrakenState.Thrashing, 60 * Tps, "the kraken's arms to close");
        Assert.True(sim.Boats.Evasions > 0);
        Assert.Equal(KrakenState.Thrashing, k.State);
        Assert.True(k.Missed >= 1);
        Assert.True(sim.Units.Exists(schooner));
    }

    [Fact]
    public void AWarshipOnWatchGoesToTheRescueOfABoatInItsArms()
    {
        var sim = Sea();
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", 70, 60);
        var k = Kraken(sim, 120, 60);
        RunUntil(sim, () => k.State == KrakenState.Gripping, 40 * Tps, "the kraken to grip the boat");
        int i = Index(sim, k.Unit);
        int x = sim.Units.X[i].FloorToInt(), z = sim.Units.Z[i].FloorToInt();
        // Out of its sight (11) but within its watch's reach.
        int schooner = sim.SpawnUnit(Settlers, "schooner", x, z + 13);
        sim.Schedule(sim.Tick, new SeaWatchCommand(Settlers, new[] { schooner }, SeaDuty.Station));
        int before = sim.Units.Hp[i];
        RunUntil(sim, () => sim.Units.Target[Index(sim, schooner)] == k.Unit, 3 * Tps, "the schooner to go for the kraken");
        RunUntil(sim, () => sim.Units.Hp[Index(sim, k.Unit)] < before, 6 * Tps, "the schooner to hit it");
    }

    [Fact]
    public void TheKrakenNeedsOpenSeaForItsDeep()
    {
        var sim = Sea();
        Assert.True(sim.Monsters.KrakenSite(120, 60));
        Assert.False(sim.Monsters.KrakenSite(22, 60)); // by the shore
        Assert.False(sim.Monsters.KrakenSite(10, 60)); // on land
    }

    [Fact]
    public void TheDefaultMapHasAKrakenOutAtSea()
    {
        Simulation Match()
        {
            var sim = new Simulation(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize);
            sim.PlaceStartingBuildings();
            sim.SpawnStartingUnits(24);
            sim.SpawnLairs();
            sim.SpawnCities();
            return sim;
        }
        var a = Match();
        Assert.Empty(a.Monsters.Krakens); // only its deep is marked: the kraken itself comes a minute before its first hunt
        var k = Assert.Single(a.Monsters.ComingKrakens.Take(1));
        Assert.Equal(Biome.Ocean, a.Map.BiomeAt(k.X, k.Z));
        Assert.All(a.Monsters.ComingKrakens, kr => Assert.All(a.Map.Starts, s => Assert.True(IntMath.Distance(kr.X, kr.Z, s.X, s.Z) >= MonsterSystem.KrakenStartGap)));
        var b = Match();
        Assert.Equal(k, b.Monsters.ComingKrakens.First());
        Assert.Equal(a.StateHash(), b.StateHash());
    }

    [Fact]
    public void AMarkedDeepsKrakenComesOnceABoatSailsWithinReach()
    {
        var w = TestWorlds.Flat(512, 12, 512, Ground); // a whole map's worth of sea, the count of deeps being per 512 by 512
        TestWorlds.Box(w, 20, 1, 0, 511, Ground, 511, BlockType.Water);
        var sim = TestWorlds.Sim(w);
        var def = sim.Content.Unit("kraken").Lair!.Kraken!;
        sim.Monsters.PlaceKrakens(later: true);
        var (x, z, at) = Assert.Single(sim.Monsters.ComingKrakens);
        Assert.Equal(def.FirstTicks - MonsterSystem.KrakenWarnSeconds * Tps, at);
        int units = sim.Units.Count;
        while (sim.Tick < at + 2 * Tps) sim.Step();
        // Nobody sails its sea: nothing of it is in the world.
        Assert.Empty(sim.Monsters.Krakens);
        Assert.Equal(units, sim.Units.Count);
        int boat = sim.SpawnUnit(Settlers, "fishing_boat", Math.Clamp(x + 20, 25, 500), z);
        Assert.True(boat > 0);
        RunUntil(sim, () => sim.Monsters.Krakens.Count > 0, 2 * Tps, "a boat in reach brings the kraken");
        var k = Assert.Single(sim.Monsters.Krakens);
        Assert.Empty(sim.Monsters.ComingKrakens);
        Assert.Equal((x, z), (k.Lair.X, k.Lair.Z));
        Assert.True(sim.Units.Delving[Index(sim, k.Unit)]);
        // Come late, it still warns everyone a minute before it hunts.
        Assert.Equal(Math.Max(def.FirstTicks, sim.Tick - 1 + MonsterSystem.KrakenWarnSeconds * Tps), k.NextHunt);
    }
}
