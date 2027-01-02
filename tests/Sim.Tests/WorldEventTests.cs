using System;
using System.IO;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>World events: rare happenings announced ahead that shake up a match (see <see cref="WorldEventSystem"/>).</summary>
public class WorldEventTests
{
    private const int Ground = 8; // flat test worlds: grass at 8, units stand at 9
    private const int P0 = 0, P1 = 1;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Size = 256;

    private static Simulation WithStarts(bool events = true, ulong seed = 1)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(Size, 32, Size, Ground), seed);
        sim.Map.Starts.Add(new StartArea(P0, 24, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(P1, 232, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.WorldEvents = events;
        return sim;
    }

    private static WorldEventDef Def(Simulation sim, WorldEventKind kind) => sim.Content.WorldEvents.First(e => e.Kind == kind);

    private static WorldEvent Come(Simulation sim, WorldEventKind kind)
    {
        var e = sim.Happenings.Announce(Def(sim, kind))!;
        Assert.NotNull(e);
        Assert.Equal(WorldEventPhase.Coming, e.Phase);
        sim.Run((int)(e.StartsAt - sim.Tick) + 1);
        Assert.Equal(WorldEventPhase.On, e.Phase);
        return e;
    }

    private static int Stock(Simulation sim, int p, Good g) => sim.Economy.Stock(p, g);

    [Fact]
    public void TheEventsAreData()
    {
        var db = ContentDb.Default;
        Assert.Equal(new[] { "great_starfall", "great_migration", "blood_moon", "travelling_fair", "treasure_wreck", "locust_swarm" }, db.WorldEvents.Select(e => e.Id));
        var herd = db.WorldEvents.First(e => e.Kind == WorldEventKind.Migration);
        Assert.Equal("elk", herd.Beast!.Id);
        Assert.NotEmpty(herd.Beast.Bounty);
        Assert.Contains(db.WorldEvents.First(e => e.Kind == WorldEventKind.Starfall).Lode, g => g.Good == Good.Gold);
        Assert.NotEmpty(db.WorldEvents.First(e => e.Kind == WorldEventKind.Fair).Offers);
        Assert.All(db.WorldEvents, e => Assert.True(e.WarnTicks >= 30 * Tps, $"{e.Id} is announced well ahead"));
    }

    [Fact]
    public void TheWorldEventHintShowsOnceAnEventIsAnnounced()
    {
        var sim = WithStarts();
        var hint = Rts.Sim.Tutorial.Hints.Find("world_events")!;
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, P0, hint, out _));
        Assert.NotNull(sim.Happenings.Announce(Def(sim, WorldEventKind.Fair)));
        Assert.True(Rts.Sim.Tutorial.Hints.Due(sim, P0, hint, out var control));
        Assert.Equal("world_event_button", control);
        Assert.False(Rts.Sim.Tutorial.Hints.Due(sim, P0, Rts.Sim.Tutorial.Hints.Find("treasure_wreck")!, out _));
    }

    [Fact]
    public void BadEventDataIsRefused()
    {
        var files = ContentTests.Files();
        files["events.json"] = files["events.json"].Replace("\"beast\": \"elk\"", "\"beast\": \"wolf\"");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("wolf", e.Message);

        files = ContentTests.Files();
        files["events.json"] = files["events.json"].Replace("\"lode\": { \"gold\": 40,", "\"lode\": { \"wood\": 4, \"gold\": 40,");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("lode", e.Message);

        files = ContentTests.Files();
        files["events.json"] = files["events.json"].Replace("\"percent\": 50,", "\"percent\": 50, \"count\": 3,");
        e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains("not for a bloodmoon event", e.Message);
    }

    [Fact]
    public void EventsComeOnTheClockAnnouncedAheadOnlyWithEventsOn()
    {
        var sim = WithStarts();
        var off = WithStarts(events: false);
        Assert.InRange(sim.Happenings.NextAt, WorldEventSystem.FirstTicks, WorldEventSystem.FirstTicks + WorldEventSystem.JitterTicks);
        int ticks = (int)(WorldEventSystem.FirstTicks + WorldEventSystem.JitterTicks) + 1;
        sim.Run(ticks);
        off.Run(ticks);
        Assert.Single(sim.Happenings.Past);
        var e = sim.Happenings.Past[0];
        Assert.Equal(e.Tick + e.Def.WarnTicks, e.StartsAt);
        foreach (int p in new[] { P0, P1 })
            Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.WorldEventComing && g.Player == p && g.Def == e.Def.Index && g.Detail == e.Def.WarnTicks / Tps);
        Assert.Empty(off.Happenings.Past);
        Assert.DoesNotContain(off.Events.All, g => g.Kind == GameEventKind.WorldEventComing);

        // It comes, ends cleanly, and the next one is announced only a gap after.
        sim.Run((int)(e.EndsAt - sim.Tick) + 1);
        Assert.Equal(WorldEventPhase.Over, e.Phase);
        Assert.Null(sim.Happenings.Current);
        Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.WorldEventBegan && g.Subject == 0);
        Assert.Contains(sim.Events.All, g => g.Kind == GameEventKind.WorldEventEnded && g.Subject == 0);
        Assert.InRange(sim.Happenings.NextAt - e.EndedAt, WorldEventSystem.GapTicks, WorldEventSystem.GapTicks + WorldEventSystem.JitterTicks);
    }

    [Fact]
    public void TheWalksToSharedGroundAreMadeAheadOneATickAndFindTheSameGround()
    {
        // Issue #685: a walk over a big map from each town in the tick the event came made that tick a stutter. They are
        // made one a tick just before, and the event comes on time, where walks made on its own tick put it.
        var ahead = WithStarts();
        var fresh = WithStarts();
        int due = (int)ahead.Happenings.NextAt;
        ahead.Run(due - 2);
        Assert.Equal(0, ahead.Happenings.WalkedAhead);
        ahead.Run(1);
        Assert.Equal(1, ahead.Happenings.WalkedAhead); // the first town's, two ticks before
        ahead.Run(1);
        Assert.Equal(2, ahead.Happenings.WalkedAhead); // the second's, the tick before
        Assert.Empty(ahead.Happenings.Past);
        ahead.Run(1);
        var e = Assert.Single(ahead.Happenings.Past);
        Assert.Equal(due, e.Tick);
        Assert.Equal(0, ahead.Happenings.WalkedAhead); // used

        fresh.Run(due);
        fresh.Happenings.ForgetWalksAhead();
        fresh.Run(1);
        var f = Assert.Single(fresh.Happenings.Past);
        Assert.Equal((e.Def, e.X, e.Y, e.Z), (f.Def, f.X, f.Y, f.Z));
        Assert.Equal(ahead.StateHash(), fresh.StateHash());
    }

    [Fact]
    public void NoEventsComeInSurvival()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(Size, 32, Size, Ground));
        sim.WorldEvents = true;
        sim.Survival = 0;
        Assert.False(sim.Happenings.Coming);
    }

    [Fact]
    public void AGreatStarFallsOnAFairSpotAndLeavesALodeToDig()
    {
        var sim = WithStarts();
        var e = sim.Happenings.Announce(Def(sim, WorldEventKind.Starfall))!;
        Assert.NotNull(e);
        // As near as equally far from both town halls, and well away from them.
        var seats = sim.Happenings.Seats();
        int d0 = IntMath.Distance(e.X, e.Z, seats[0].X, seats[0].Z), d1 = IntMath.Distance(e.X, e.Z, seats[1].X, seats[1].Z);
        Assert.True(Math.Abs(d0 - d1) <= 8, $"fair: {d0} and {d1} columns from the halls");
        Assert.True(Math.Min(d0, d1) >= WorldEventSystem.BuildingGap);
        int unit = sim.SpawnUnit(P0, "spearman", e.X, e.Z);
        int hp = sim.Units.Hp[sim.Units.IndexOf(unit)];
        sim.Run((int)(e.StartsAt - sim.Tick) - 1);
        Assert.False(e.Landed);
        Assert.Equal(BlockType.Grass, sim.World.Get(e.X, Ground, e.Z));
        sim.Run(2);
        Assert.True(e.Landed);
        int gold = e.Def.Lode.First(g => g.Good == Good.Gold).Amount, crystal = e.Def.Lode.First(g => g.Good == Good.Crystal).Amount;
        Assert.Equal(gold, e.Lode.Count(b => b.Block == BlockType.GoldOre));
        Assert.Equal(crystal, e.Lode.Count(b => b.Block == BlockType.Crystal));
        Assert.All(e.Lode, b => Assert.Equal(b.Block, sim.World.Get(b.X, b.Y, b.Z)));
        int i = sim.Units.IndexOf(unit);
        Assert.True(i < 0 || sim.Units.Hp[i] <= hp - e.Def.Damage + 5, "whoever stands where it lands is hurt");
        // Dug out, it is over (the clock does not wait out its time).
        foreach (var b in e.Lode) sim.World.Set(b.X, b.Y, b.Z, BlockType.Air);
        sim.Run(Tps + 1);
        Assert.Equal(WorldEventPhase.Over, e.Phase);
        Assert.True(e.EndedAt < e.EndsAt);
    }

    [Fact]
    public void AGreatHerdCrossesTheLandPaysItsHuntersAndLeaves()
    {
        var sim = WithStarts();
        var e = Come(sim, WorldEventKind.Migration);
        Assert.Equal(WorldEventSystem.BandSize, e.Herd.Count); // it comes in bands
        sim.Run(WorldEventSystem.BandTicks);
        Assert.Equal(2 * WorldEventSystem.BandSize, e.Herd.Count);
        // Its way crosses the line between the halls (west and east), so it runs north to south or the other way.
        Assert.True(Math.Abs(e.FromX - e.ToX) < Math.Abs(e.FromZ - e.ToZ), $"from {e.FromX},{e.FromZ} to {e.ToX},{e.ToZ} by {e.X},{e.Z}");
        var u = sim.Units;
        int First() => u.IndexOf(e.Herd[0]);
        int before = IntMath.Distance(u.X[First()].FloorToInt(), u.Z[First()].FloorToInt(), e.X, e.Z);
        sim.Run(10 * Tps);
        int after = IntMath.Distance(u.X[First()].FloorToInt(), u.Z[First()].FloorToInt(), e.X, e.Z);
        Assert.True(after < before - 20, $"the herd walks on: {before} then {after} columns from the middle");

        // A hunter's spearman attacks an elk: the herd near it turns on him.
        int elk = e.Herd[0];
        int b = u.IndexOf(elk);
        int hunter = sim.SpawnUnit(P0, "spearman", u.X[b].FloorToInt() + 2, u.Z[b].FloorToInt());
        int hhp = u.Hp[u.IndexOf(hunter)];
        sim.Schedule(sim.Tick, new AttackCommand(P0, new[] { hunter }, elk));
        sim.Run(4 * Tps);
        int h = u.IndexOf(hunter);
        Assert.True(h < 0 || u.Hp[h] < hhp, "the herd gores whoever hurts it");

        // An elk killed pays its bounty into the killer's nearest storage.
        int food = Stock(sim, P1, Good.Food);
        int k = u.IndexOf(e.Herd[^1]);
        var killers = Enumerable.Range(0, 12).Select(n => sim.SpawnUnit(P1, "spearman", u.X[k].FloorToInt() + 2 + n % 3, u.Z[k].FloorToInt() + n / 3 - 2)).ToArray();
        sim.Schedule(sim.Tick, new AttackCommand(P1, killers, e.Herd[^1]));
        int hunted = e.Hunted;
        for (int t = 0; t < 60 * Tps && e.Hunted == hunted; t++) sim.Step();
        Assert.True(e.Hunted > hunted);
        Assert.True(Stock(sim, P1, Good.Food) >= food + e.Def.Beast!.Bounty.First(g => g.Good == Good.Food).Amount);

        // When its time is up the rest leave the land: none of it is left behind.
        var herd = e.Herd.ToArray();
        sim.Run((int)(e.EndsAt - sim.Tick) + 1);
        Assert.Equal(WorldEventPhase.Over, e.Phase);
        Assert.Empty(e.Herd);
        Assert.All(herd, id => Assert.True(!u.Exists(id) || u.Owner[u.IndexOf(id)] != Simulation.WildPlayer));
    }

    [Fact]
    public void UnderABloodMoonTheWildStrikesHarderAndComesFurther()
    {
        var sim = WithStarts();
        int wolf = sim.SpawnUnit(Simulation.WildPlayer, "wolf", 128, 60);
        var def = sim.Content.Unit("wolf");
        int calm = sim.Combat.AttackOf(sim.Units.IndexOf(wolf), def);
        int mine = sim.SpawnUnit(P0, "spearman", 40, 128);
        var spear = sim.Content.Unit("spearman");
        int spearCalm = sim.Combat.AttackOf(sim.Units.IndexOf(mine), spear);
        var e = Come(sim, WorldEventKind.BloodMoon);
        Assert.Equal(-1, e.X);
        Assert.Equal(calm * (100 + e.Def.Percent) / 100, sim.Combat.AttackOf(sim.Units.IndexOf(wolf), def));
        Assert.Equal(spearCalm, sim.Combat.AttackOf(sim.Units.IndexOf(mine), spear));
        Assert.Equal(e.Def.Guard, sim.Happenings.GuardPercent);
        Assert.Equal(e.Def.Reward, sim.Happenings.RewardPercent);
        sim.Run((int)(e.EndsAt - sim.Tick) + 1);
        Assert.Equal(calm, sim.Combat.AttackOf(sim.Units.IndexOf(wolf), def));
        Assert.Equal(0, sim.Happenings.RewardPercent);
    }

    [Fact]
    public void ALairClearedUnderABloodMoonPaysMore()
    {
        int Paid(bool moon)
        {
            var sim = WithStarts();
            var lair = sim.Monsters.Place(sim.Content.Unit("boar"), 60, 60)!;
            if (moon) Come(sim, WorldEventKind.BloodMoon);
            int food = Stock(sim, P0, Good.Food);
            // A settler band kills the herd at its wallow.
            var ids = Enumerable.Range(0, 10).Select(k => sim.SpawnUnit(P0, "spearman", 56 + k % 5, 56 + k / 5)).ToArray();
            for (int t = 0; t < 90 * Tps && !lair.Cleared; t++)
            {
                if (t % Tps == 0 && lair.Pack.Count > 0) sim.Schedule(sim.Tick, new AttackCommand(P0, ids.Where(sim.Units.Exists).ToArray(), lair.Pack[0]));
                sim.Step();
            }
            Assert.True(lair.Cleared);
            return Stock(sim, P0, Good.Food) - food;
        }
        int calm = Paid(false), moon = Paid(true);
        Assert.True(calm > 0);
        Assert.Equal(calm * 2, moon);
    }

    [Fact]
    public void AFairTradesOnlyWithThoseThereWhileItsWaresLast()
    {
        var sim = WithStarts();
        var e = Come(sim, WorldEventKind.Fair);
        var offer = e.Def.Offers[0];
        var hall0 = sim.Economy.TownHall(P0)!;
        var hall1 = sim.Economy.TownHall(P1)!;
        hall0.Stock[(int)offer.Give.Good] += offer.Give.Amount * 10;
        hall1.Stock[(int)offer.Give.Good] += offer.Give.Amount * 10;
        Assert.Equal(FairResult.NobodyThere, sim.Happenings.CheckFair(P0, 0));
        sim.SpawnUnit(P0, "spearman", e.X + 2, e.Z);
        sim.SpawnUnit(P1, "spearman", e.X - 2, e.Z);
        Assert.Equal(FairResult.Ok, sim.Happenings.CheckFair(P0, 0));
        int give = Stock(sim, P0, offer.Give.Good), get = Stock(sim, P0, offer.Get.Good);
        sim.Schedule(sim.Tick, new FairTradeCommand(P0, 0, 1));
        sim.Step();
        Assert.Equal(give - offer.Give.Amount, Stock(sim, P0, offer.Give.Good));
        Assert.Equal(get + offer.Get.Amount, Stock(sim, P0, offer.Get.Good));
        Assert.Equal(offer.Lots - 1, e.Stock[0]);
        // The rest of the lots go to whoever is quickest; then it is sold out for everyone.
        sim.Schedule(sim.Tick, new FairTradeCommand(P1, 0, FairTradeCommand.MaxLots));
        sim.Step();
        Assert.Equal(0, e.Stock[0]);
        Assert.Equal(offer.Lots - 1, e.Traded[P1]);
        Assert.Equal(FairResult.SoldOut, sim.Happenings.CheckFair(P0, 0));
        // Over once all its wares are gone.
        for (int k = 1; k < e.Def.Offers.Length; k++) e.Stock[k] = 0;
        sim.Schedule(sim.Tick, new FairTradeCommand(P0, 0, 1)); // refused: nothing changes
        sim.Run(Tps + 1);
        Assert.Equal(WorldEventPhase.Over, e.Phase);
        Assert.Equal(FairResult.NoFair, sim.Happenings.CheckFair(P0, 1));
    }

    [Fact]
    public void TheSettingAndTheTradesAreKeptInTheLog()
    {
        var log = CommandLog.UsualStart(7, 128, 32, 128, worldEvents: true);
        log.Add(3, new FairTradeCommand(1, 2, 3));
        log.Add(4, new SandboxWorldEventCommand(0, 1));
        var w = new StringWriter();
        log.Write(w);
        Assert.Contains("events 1", w.ToString());
        var back = CommandLog.Read(new StringReader(w.ToString()));
        Assert.True(back.WorldEvents);
        Assert.Equal(new FairTradeCommand(1, 2, 3), back.Commands[0].Command);
        Assert.Equal(new SandboxWorldEventCommand(0, 1), back.Commands[1].Command);
        Assert.True(back.CreateSimulation().WorldEvents);
    }

    [Fact]
    public void TheSameEventsComeTheSameWayTwice()
    {
        ulong Run()
        {
            var sim = WithStarts(seed: 5);
            foreach (var def in sim.Content.WorldEvents)
            {
                var e = sim.Happenings.Announce(def);
                if (e != null) sim.Run((int)(e.StartsAt - sim.Tick) + 30 * Tps);
            }
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void OnTheUsualMapEveryEventFindsFairGround()
    {
        // The game's own map, with its seas, wilds and forests: every event can come, and the herd crosses from the
        // wild at one edge to the other, neither end by a town.
        var sim = Rts.Sim.Replay.CommandLog.UsualStart(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight,
            RegionGenerator.DefaultSize, worldEvents: true).CreateSimulation();
        sim.Run(10);
        var seats = sim.Happenings.Seats();
        Assert.Equal(2, seats.Count);
        foreach (var d in sim.Content.WorldEvents)
        {
            // A wreck needs someone with a dock: one on the shore nearest the first town.
            if (d.Kind == WorldEventKind.Wreck) Assert.True(PlaceDockNear(sim, 0, seats[0].X, seats[0].Z));
            var e = sim.Happenings.Announce(d);
            Assert.NotNull(e);
            if (d.Kind == WorldEventKind.BloodMoon) continue;
            int d0 = IntMath.Distance(e!.X, e.Z, seats[0].X, seats[0].Z), d1 = IntMath.Distance(e.X, e.Z, seats[1].X, seats[1].Z);
            // Within a few columns, or a thirtieth of the way (open ground is not everywhere on a real map).
            Assert.True(Math.Abs(d0 - d1) <= Math.Max(WorldEventSystem.FairSlack + 2, (d0 + d1) / 30), $"{d.Id} at {e.X},{e.Z}: {d0} and {d1} from the towns");
            if (d.Kind != WorldEventKind.Migration) continue;
            foreach (var (sx, sz) in seats)
            {
                Assert.True(IntMath.Distance(e.FromX, e.FromZ, sx, sz) >= RegionGenerator.DefaultSize / 6);
                Assert.True(IntMath.Distance(e.ToX, e.ToZ, sx, sz) >= RegionGenerator.DefaultSize / 6);
            }
        }
    }

    // A finished dock for the player on the shore nearest (x, z), within 80 columns.
    private static bool PlaceDockNear(Simulation sim, int player, int x, int z)
    {
        var dock = sim.Content.Building("dock");
        for (int r = 1; r <= 80; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx += dz == -r || dz == r ? 1 : 2 * r)
            if (sim.Economy.CanPlace(player, dock, x + dx, z + dz, out _, checkPlayer: false) == PlaceResult.Ok)
                return sim.Economy.PlaceFinished(player, dock, x + dx, z + dz) != null;
        return false;
    }
}
