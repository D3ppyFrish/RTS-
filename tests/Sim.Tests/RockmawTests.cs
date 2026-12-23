using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Rockmaws: the enemy that goes under the walls (MonsterSystem.Burrows.cs). A burrow in the hills sends its raiders under
/// the ground: they dig in at the den, tunnel straight for the storage they raid, under walls and all, unseen and out of
/// reach but for the churned earth over them, and burst up beside it (or under an army on the way), striking and throwing
/// down everyone round them. The town feels the ground rumble first; a listening post that hears one drives it up dazed,
/// and it walks the rest of the raid.
/// </summary>
public class RockmawTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0;
    private const int Ground = 6;

    /// <summary>A flat map with a town hall in the west and a rockmaw burrow in the east, ready to raid in a second.</summary>
    private static (Simulation Sim, Building Hall, Lair Lair) Setup(bool wall = true)
    {
        var w = TestWorlds.Flat(160, 24, 96, Ground);
        if (wall)
            // A cliff of stone from edge to edge between them, too high to climb: no one gets past on foot.
            TestWorlds.Box(w, 60, Ground + 1, 0, 62, Ground + 10, 95, BlockType.Stone);
        var sim = TestWorlds.Sim(w);
        var hall = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("town_hall"), 20, 40)!;
        Array.Clear(hall.Stock);
        hall.Stock[(int)Good.Food] = 400;
        var lair = sim.Monsters.Place(sim.Content.Unit("rockmaw"), 130, 46)!;
        sim.Monsters.ReadyRaid(lair, Tps);
        return (sim, hall, lair);
    }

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
    public void RockmawsDenInTheHillsAndRaidFromBelow()
    {
        var db = ContentDb.Default;
        var maw = db.Unit("rockmaw");
        Assert.Equal(UnitRole.Monster, maw.Role);
        var lair = maw.Lair!;
        Assert.Equal(Biome.Hills, lair.Biome);
        Assert.Same(db.Building("maw_pit"), lair.Totem);
        Assert.NotNull(lair.Raid);
        var b = lair.Burrow!;
        Assert.Equal((Fix64.FromInt(3), 4 * Tps, 30, 3, 3, 40), (b.Speed, b.DigTicks, b.Burst, b.Radius, b.Army, b.Warn));
        Assert.Contains(maw, db.WildMonsters);
        Assert.Same(db.Relic("maw_tooth"), lair.PrizeFor(db.Faction("settlers"))!.Relic);
        // Only the rockmaws burrow.
        Assert.All(db.WildMonsters.Where(u => u != maw), u => Assert.Null(u.Lair!.Burrow));
    }

    [Fact]
    public void ABurrowNeedsARaid()
    {
        var files = ContentTests.Files();
        files["units.json"] = files["units.json"].Replace("\"raid\": { \"first\": 1080, \"every\": 300, \"party\": 2, \"range\": 200, \"carry\": 25, \"give\": 200 },", "");
        var e = Assert.Throws<ContentException>(() => ContentLoader.Load(files));
        Assert.Contains(e.Errors, m => m.Contains("a lair that \"burrow\"s needs a \"raid\""));
    }

    /// <summary>
    /// The raiders dig in, go under the ground (out of reach, the churned earth over them), cross under a cliff no one can
    /// climb, the town feels the ground rumble, and they burst up by the hall, throw down a spearman standing there, take
    /// their loads and go home the same way.
    /// </summary>
    [Fact]
    public void RaidersTunnelUnderTheWallsAndBurstUpByTheStorage()
    {
        var (sim, hall, lair) = Setup();
        var u = sim.Units;
        int guard = sim.SpawnUnit(Settlers, "worker", 29, 44);
        int braced = sim.SpawnUnit(Settlers, "spearman", 29, 42);
        u.Stance[u.IndexOf(braced)] = UnitStance.Hold;

        RunUntil(sim, () => lair.Raiders.Count > 0, 5 * Tps, "the burrow sends a raid");
        Assert.Equal(2, lair.Raiders.Count);
        Assert.All(lair.Raiders, id => Assert.False(sim.Monsters.DelveOf(id)!.Under)); // digging in first
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.LairRaid && e.Player == Settlers);

        RunUntil(sim, () => lair.Raiders.All(id => u.Delving[u.IndexOf(id)]), 6 * Tps, "they go under the ground");
        Assert.NotEmpty(sim.Monsters.Churn);
        Assert.DoesNotContain(sim.Events.All, e => e.Kind == GameEventKind.Rumbling);

        int hpGuard = u.Hp[u.IndexOf(guard)], hpBraced = u.Hp[u.IndexOf(braced)];
        RunUntil(sim, () => sim.Events.All.Any(e => e.Kind == GameEventKind.Rumbling), 60 * Tps, "the ground rumbles");
        var rumble = sim.Events.All.Last(e => e.Kind == GameEventKind.Rumbling);
        Assert.Equal((Settlers, lair.Id, 2), (rumble.Player, rumble.Subject, rumble.Detail));
        // From now on the town knows where they are, though it cannot see them.
        int first = u.IndexOf(lair.Raiders[0]);
        Assert.True(u.Delving[first]);
        Assert.True(sim.Monsters.Felt(Settlers, first));

        RunUntil(sim, () => sim.Monsters.Bursts > 0, 30 * Tps, "they burst up");
        Assert.True(sim.Tick > 0);
        var burst = sim.Events.All.First(e => e.Kind == GameEventKind.BurstUp);
        Assert.Equal(Settlers, burst.Player);
        Assert.True(hall.ColumnDistance(burst.X, burst.Z) <= MonsterSystem.SurfaceRoom, "it came up by the hall, past the cliff");
        int h0 = u.Hp[u.IndexOf(guard)];
        sim.Step(); // the burst lands with the next tick's blows
        int ig = u.IndexOf(guard), ib = u.IndexOf(braced);
        Assert.True(ig < 0 || u.Stunned[ig] > 0, "the worker by the hall is thrown down");
        Assert.True(ig < 0 || u.Hp[ig] < hpGuard, $"the worker by the hall is struck: burst at {burst.X},{burst.Z}, he is at {u.X[ig]},{u.Z[ig]}, hall {hall.X}..{hall.MaxX},{hall.Z}..{hall.MaxZ}");
        if (ig >= 0 && ib >= 0 && sim.Monsters.Bursts == 1)
            Assert.True(hpBraced - u.Hp[ib] < hpGuard - u.Hp[ig], "the spearman holding its ground takes less");

        RunUntil(sim, () => lair.Loads.Count > 0, 60 * Tps, "a raider takes a load");
        RunUntil(sim, () => sim.Monsters.Delves.Any(d => d.Home && d.Under), 30 * Tps, "it goes home under the ground");
        RunUntil(sim, () => lair.Hoard[(int)Good.Food] > 0, 90 * Tps, "the load gets home");
    }

    /// <summary>Under the ground nobody strikes a burrower or is struck by it, and it shoves nobody.</summary>
    [Fact]
    public void UnderTheGroundABurrowerIsOutOfReach()
    {
        var (sim, _, lair) = Setup(wall: false);
        var u = sim.Units;
        RunUntil(sim, () => lair.Raiders.Count > 0 && lair.Raiders.All(id => u.Delving[u.IndexOf(id)]), 10 * Tps, "they go under");
        sim.Run(10 * Tps); // well away from the den
        int maw = u.IndexOf(lair.Raiders[0]);
        // An archer right beside its way.
        int archer = sim.SpawnUnit(Settlers, "archer", u.X[maw].FloorToInt() - 3, u.Z[maw].FloorToInt());
        for (int t = 0; t < 3 * Tps; t++)
        {
            sim.Step();
            Assert.Equal(0, u.Target[u.IndexOf(archer)]);
        }
        Assert.True(u.Delving[u.IndexOf(lair.Raiders[0])]);
    }

    /// <summary>A listening post that hears a burrower drives it up there, dazed and with no burst; it walks the rest of the way.</summary>
    [Fact]
    public void AListeningPostDrivesABurrowerUp()
    {
        var (sim, hall, lair) = Setup(wall: false);
        var u = sim.Units;
        var post = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("listening_post"), 50, 44)!;
        RunUntil(sim, () => sim.Monsters.DrivenUp > 0, 60 * Tps, "a listening post drives one up");
        var up = sim.Events.All.First(e => e.Kind == GameEventKind.DrivenUp);
        Assert.Equal(Settlers, up.Player);
        Assert.True(post.ColumnDistance(up.X, up.Z) <= post.Def.Hearing + 1, "it came up where the post heard it");
        Assert.Equal(0, sim.Monsters.Bursts);
        int walker = u.IndexOf(lair.Walkers[0]);
        Assert.False(u.Delving[walker]);
        Assert.True(u.Stunned[walker] > 0, "dazed");
        // It does not go under the ground again on this raid.
        for (int t = 0; t < 15 * Tps; t++)
        {
            sim.Step();
            int i = u.IndexOf(lair.Walkers[0]);
            if (i < 0) break;
            Assert.Null(sim.Monsters.DelveOf(u.Id[i]) is { Home: false } d ? d : null);
        }
        Assert.True(hall.Active);
    }

    /// <summary>An army marching in its way: it bursts up under the soldiers, throwing them down.</summary>
    [Fact]
    public void ABurrowerBurstsUpUnderAnArmyInItsWay()
    {
        var (sim, hall, lair) = Setup(wall: false);
        var u = sim.Units;
        var army = new int[6];
        for (int k = 0; k < army.Length; k++) army[k] = sim.SpawnUnit(Settlers, "spearman", 42 + k % 3, 42 + k / 3 * 2);
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, army, 116, 44));
        RunUntil(sim, () => sim.Monsters.Bursts > 0, 60 * Tps, "it bursts up");
        var burst = sim.Events.All.First(e => e.Kind == GameEventKind.BurstUp);
        Assert.True(burst.Detail >= 1, "it threw some of the marching army down");
        Assert.Contains(army, id => u.IndexOf(id) is var i && i >= 0 && u.Order[i] != UnitOrder.Idle);
        Assert.Contains(army, id => u.IndexOf(id) is var i && i >= 0 && u.Stunned[i] > 0);
        Assert.True(hall.ColumnDistance(burst.X, burst.Z) > 20, "out on the way, not at the hall");
    }

    /// <summary>An army that adapts braces where it stands for a burrower it sees coming at it: shields locked.</summary>
    [Fact]
    public void AnArmyBracesForABurrowerComingAtIt()
    {
        var (sim, _, lair) = Setup(wall: false);
        sim.Fog = false;
        sim.Economy.Grant(Settlers, sim.Content.Tech("settler_drill")); // the shield wall
        var u = sim.Units;
        var ids = new int[8];
        for (int k = 0; k < ids.Length; k++) ids[k] = sim.SpawnUnit(Settlers, "spearman", 80 + k % 4 * 2, 42 + k / 4 * 2);
        sim.Schedule(sim.Tick, new ArmyCommand(Settlers, ids, 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        sim.Schedule(sim.Tick, new ArmyGoalCommand(Settlers, army.Id, ArmyGoal.Hold, 82, 43));
        RunUntil(sim, () => (army.Tactics & ArmyTactic.Brace) != 0, 60 * Tps, "the army braces");
        Assert.Contains(sim.Monsters.Delves, d => d.Under);
        RunUntil(sim, () => ids.Any(id => u.IndexOf(id) is var i && i >= 0 && u.ShieldWall[i]), 15 * Tps, "shields locked");
    }

    /// <summary>Burrowers raid, burst and go home the same way given the same start.</summary>
    [Fact]
    public void BurrowingIsDeterministic()
    {
        ulong Run()
        {
            var (sim, _, _) = Setup();
            sim.SpawnUnit(Settlers, "spearman", 26, 44);
            sim.Run(70 * Tps);
            return sim.StateHash();
        }
        Assert.Equal(Run(), Run());
    }

    /// <summary>A computer player hears burrowers tunnelling at it as diggers, and puts listening posts out.</summary>
    [Fact]
    public void AComputerHearsBurrowersAsDiggers()
    {
        var (sim, hall, lair) = Setup(wall: false);
        sim.Fog = true;
        var ai = new AiPlayer(Settlers, 1, AiLevel.Normal);
        for (int t = 0; t < 60 * Tps && !ai.Diggers(sim); t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.True(ai.Diggers(sim), "it heard them");
    }

    /// <summary>
    /// A storehouse a burrowing camp comes for, far out from the town hall, gets a listening post of its own by it from a
    /// computer player (AiPlayer.Listening.cs), so the next raiders are driven up before they burst.
    /// </summary>
    [Theory]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void AComputerPutsAListeningPostByTheStorehouseRaidedFromBelow(AiLevel level)
    {
        var (sim, hall, lair) = Setup(wall: false);
        var store = sim.Economy.PlaceFinished(Settlers, sim.Content.Building("storehouse"), 100, 40)!;
        store.Stock[(int)Good.Food] = 300;
        foreach (var (good, n) in new[] { (Good.Wood, 800), (Good.Stone, 600), (Good.Food, 800) }) hall.Stock[(int)good] = n;
        var ai = new AiPlayer(Settlers, 1, level);
        Building? post = null;
        for (int t = 0; t < 90 * Tps && post == null; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
            post = sim.Buildings.All.FirstOrDefault(b => b.Owner == Settlers && b.Def.Kind == BuildingKind.ListeningPost);
        }
        Assert.Equal(store.Id, lair.RaidTarget);
        Assert.NotNull(post);
        Assert.True(store.ColumnDistance(post!.X, post.Z) <= AiPlayer.PostRoom + 2, $"the post at {post.X},{post.Z} is by the storehouse at {store.X},{store.Z}");
        Assert.Contains(ai.Journal, j => j.Text.Contains("raided from under the ground"));
    }
}
