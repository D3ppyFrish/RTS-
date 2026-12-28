using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Computer players go after treasure chests (issue #686, see <c>AiPlayer.Chests.cs</c>): the smart levels send a party to a seen
/// chest by their level's plan, open a real one, fight or leave a mimic they find out, can be fooled by one they have not, and
/// never use what they do not know.
/// </summary>
public class AiChestTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3;
    private const int HallX = 24, HallZ = 128;

    /// <summary>A flat 256 by 256 world with one start (a town hall at (24, 128)), that many spearmen by it, and no fog.</summary>
    private static Simulation World(int spearmen)
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 16, 256, Ground));
        sim.Fog = false;
        sim.Map.Starts.Add(new StartArea(0, HallX, Ground + 1, HallZ));
        sim.PlaceStartingBuildings();
        var hall = sim.Economy.TownHall(0)!;
        for (int k = 0; k < spearmen; k++) sim.SpawnUnit(0, "spearman", HallX - 4 + k % 8, hall.MaxZ + 2 + k / 8);
        return sim;
    }

    private static bool Play(Simulation sim, AiPlayer ai, Func<bool> done, int maxTicks)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return true;
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        return done();
    }

    private static int StockOf(Simulation sim)
    {
        int sum = 0;
        foreach (int n in sim.Economy.TownHall(0)!.Stock) sum += n;
        return sum;
    }

    [Fact]
    public void EachSmartLevelHasAPlanAndClassicLeavesChestsBe()
    {
        Assert.Null(AiPlayer.ChestPlan(AiLevel.Classic));
        var easy = AiPlayer.ChestPlan(AiLevel.Easy)!.Value;
        var normal = AiPlayer.ChestPlan(AiLevel.Normal)!.Value;
        var hard = AiPlayer.ChestPlan(AiLevel.Hard)!.Value;
        Assert.True(easy.From > normal.From && normal.From > hard.From, "the harder, the sooner");
        Assert.True(easy.Party < normal.Party && normal.Party < hard.Party, "the harder, the bigger the party");
        Assert.True(hard.Party >= 3 && normal.Party >= 3);
        Assert.True(easy.Reach < normal.Reach && normal.Reach < hard.Reach);
        Assert.True(hard.LookFirst && !normal.LookFirst && !easy.LookFirst);
        Assert.True(hard.FightMimics && normal.FightMimics && !easy.FightMimics);
    }

    [Theory]
    [InlineData(AiLevel.Easy)]
    [InlineData(AiLevel.Normal)]
    [InlineData(AiLevel.Hard)]
    public void APartyOpensTheNearestRealChestAndComesHome(AiLevel level)
    {
        var plan = AiPlayer.ChestPlan(level)!.Value;
        var sim = World(10);
        var far = sim.Monsters.PlaceChestForTest(HallX + 120, HallZ + 40, mimic: false)!;
        var near = sim.Monsters.PlaceChestForTest(HallX + 70, HallZ - 20, mimic: false)!;
        var ai = new AiPlayer(0, 1, level);

        Assert.False(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, plan.From - 5 * Tps), "no chest party before its time");
        Assert.True(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, 20 * Tps), "a chest party to set out");
        Assert.Equal(near.Index, ai.ChestTarget);
        Assert.Equal(plan.Party, ai.ChestPartyIds.Count);

        int before = StockOf(sim);
        Assert.True(Play(sim, ai, () => near.Opened, 2 * 60 * Tps), "the party to open the chest");
        Assert.Equal(0, near.OpenedBy);
        Assert.True(StockOf(sim) > before, "the chest's goods in its storage");
        Play(sim, ai, () => false, 2 * Tps);
        Assert.Equal(1, ai.ChestsTaken);
        Assert.Equal(-1, ai.ChestTarget);
        if (plan.LookFirst) Assert.True(near.Knows(0), "Hard looks a chest over before it opens it");

        Assert.True(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, AiPlayer.ChestRetryTicks + 20 * Tps), "a party for the other chest");
        Assert.Equal(far.Index, ai.ChestTarget);
    }

    [Fact]
    public void ClassicNeverGoesForAChest()
    {
        var sim = World(10);
        sim.Monsters.PlaceChestForTest(HallX + 60, HallZ, mimic: false);
        var ai = new AiPlayer(0, 1, AiLevel.Classic);
        Assert.False(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, AiPlayer.ChestPlan(AiLevel.Easy)!.Value.From + 20 * Tps));
    }

    [Fact]
    public void HardSeesThroughAMimicAndKillsItForItsHoard()
    {
        var sim = World(12);
        var chest = sim.Monsters.PlaceChestForTest(HallX + 60, HallZ, mimic: true)!;
        var ai = new AiPlayer(0, 1, AiLevel.Hard);
        Assert.True(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, AiPlayer.ChestPlan(AiLevel.Hard)!.Value.From + 20 * Tps));
        Assert.True(Play(sim, ai, () => chest.Knows(0), 90 * Tps), "Hard looks it over and finds it out");
        Assert.True(chest.SprungAt < 0, "found out before anyone reached for its lid");
        Assert.True(Play(sim, ai, () => chest.Opened, 90 * Tps), "the party kills the mimic");
        Assert.Equal(0, chest.OpenedBy);
        Play(sim, ai, () => false, 2 * Tps);
        Assert.Equal(1, ai.MimicsSeenThrough);
        Assert.Equal(1, ai.MimicsKilled);
        Assert.Equal(0, ai.MimicsFellFor);
    }

    [Fact]
    public void NormalCanBeFooledByAMimicAndFightsIt()
    {
        var sim = World(12);
        var chest = sim.Monsters.PlaceChestForTest(HallX + 60, HallZ, mimic: true)!;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Assert.True(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, AiPlayer.ChestPlan(AiLevel.Normal)!.Value.From + 20 * Tps));
        // Sent together and arriving together, it reaches for the lid with no time to look it over.
        Assert.True(Play(sim, ai, () => chest.Opened || ai.ChestTarget < 0, 3 * 60 * Tps), "the errand to end");
        Assert.Equal(1, ai.MimicsFellFor + ai.MimicsSeenThrough);
        if (chest.Opened) Assert.Equal(0, chest.OpenedBy);
    }

    [Fact]
    public void EasyLeavesAKnownMimicAlone()
    {
        var sim = World(10);
        var chest = sim.Monsters.PlaceChestForTest(HallX + 60, HallZ, mimic: true)!;
        // Found out by its scouts already.
        typeof(TreasureChest).GetProperty(nameof(TreasureChest.KnownBy))!.SetValue(chest, 1);
        var ai = new AiPlayer(0, 1, AiLevel.Easy);
        Assert.False(Play(sim, ai, () => ai.ChestPartyIds.Count > 0, AiPlayer.ChestPlan(AiLevel.Easy)!.Value.From + 20 * Tps));
    }

    [Fact]
    public void NoPartyForAChestItHasNotSeenNorOneHeldByAStrongerForce()
    {
        var sim = World(10);
        sim.Fog = true;
        var unseen = sim.Monsters.PlaceChestForTest(HallX + 200, HallZ + 100, mimic: false)!;
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        int from = AiPlayer.ChestPlan(AiLevel.Normal)!.Value.From;
        Assert.False(Play(sim, ai, () => ai.ChestPartyIds.Count > 0 && ai.ChestTarget == unseen.Index, from + 20 * Tps), "not for a chest it never saw");

        var sim2 = World(10);
        var held = sim2.Monsters.PlaceChestForTest(HallX + 70, HallZ, mimic: false)!;
        for (int k = 0; k < 6; k++) sim2.SpawnUnit(Simulation.WildPlayer, "wolf", HallX + 72 + k % 3, HallZ + 3 + k / 3);
        var ai2 = new AiPlayer(0, 1, AiLevel.Normal);
        Assert.False(Play(sim2, ai2, () => ai2.ChestPartyIds.Count > 0, from + 20 * Tps), "not into a stronger force");
        Assert.False(held.Opened);
    }
    [Fact]
    public void AChestSeenOpenedByAnotherIsNotGoneAfterAgainOnceOutOfSight()
    {
        // Playtest, seed 2: a Normal party watched a rival kill the mimic it was after, walked home, and with the chest out of
        // sight again sent a party back to it every minute.
        var sim = World(10);
        sim.Fog = true;
        var chest = sim.Monsters.PlaceChestForTest(HallX + 90, HallZ, mimic: false)!;
        // A scout of its own looks at it once, then is gone: the chest is remembered, not in sight.
        int scout = sim.SpawnUnit(0, "spearman", HallX + 86, HallZ);
        sim.Run(2);
        sim.Units.Remove(scout);
        sim.Run(2 * Tps);
        Assert.NotEqual(Sight.Visible, sim.Vision.At(0, chest.X, chest.Z));
        Assert.NotEqual(Sight.Unseen, sim.Vision.At(0, chest.X, chest.Z));

        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        Assert.True(Play(sim, ai, () => ai.ChestTarget == chest.Index, AiPlayer.ChestPlan(AiLevel.Normal)!.Value.From + 20 * Tps), "a party for the chest");
        // Just before the party gets there, a rival opens it under its eyes.
        Assert.True(Play(sim, ai, () => sim.Vision.At(0, chest.X, chest.Z) == Sight.Visible, 2 * 60 * Tps), "the party to come in sight of it");
        typeof(TreasureChest).GetProperty(nameof(TreasureChest.Opened))!.SetValue(chest, true);
        typeof(TreasureChest).GetProperty(nameof(TreasureChest.OpenedBy))!.SetValue(chest, 1);
        Assert.True(Play(sim, ai, () => ai.ChestTarget < 0, 10 * Tps), "the errand over: taken by another");

        // Home again, the chest out of sight: no party goes back for it.
        Assert.False(Play(sim, ai, () => ai.ChestTarget == chest.Index, AiPlayer.ChestRetryTicks + 90 * Tps), "no party for a chest it saw lying open");
    }
}
