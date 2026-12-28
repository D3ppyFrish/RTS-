using System;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>
/// Bounties on monsters (Units/BountySystem.cs): a wild monster that menaces the players gets a price on its head that
/// grows with the harm it does; whoever kills it takes the gold, and everyone is told. Armies hunting the bounties go
/// after those they can beat.
/// </summary>
public class BountyTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Wild = Simulation.WildPlayer;

    private static int I(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static (Simulation Sim, Building Hall) Town()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, 3));
        var hall = sim.Economy.PlaceFinished(0, sim.Content.Building("town_hall"), 10, 10)!;
        return (sim, hall);
    }

    [Fact]
    public void AMonsterThatHarmsThePlayersIsPostedItsBountyGrowsAndItsKillerTakesTheGold()
    {
        var (sim, hall) = Town();
        int wolf = sim.SpawnUnit(Wild, "werewolf", 40, 40);
        sim.Units.Hp[I(sim, wolf)] = 100000; // it fights on long enough to do real harm
        var men = Enumerable.Range(0, 3).Select(k => sim.SpawnUnit(0, "spearman", 38 + k * 2, 37)).ToArray();
        foreach (int id in men) sim.Units.Hp[I(sim, id)] = 100000;
        sim.Schedule(sim.Tick, new AttackMoveCommand(0, men, 40, 40));

        RunUntil(sim, () => sim.Bounties.On(wolf) != null, 120 * Tps, "the werewolf is posted");
        var b = sim.Bounties.On(wolf)!;
        int werewolfHp = sim.Content.Unit("werewolf").MaxHp;
        Assert.Equal(BountySystem.BaseGold + werewolfHp / BountySystem.GoldPerHp, b.Base);
        Assert.True(b.Harm >= BountySystem.PostAtHarm, $"harm {b.Harm}");
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.BountyPosted && e.Subject == wolf);

        // It grows with the harm done since.
        int posted = b.Gold;
        sim.Run(5 * Tps);
        Assert.True(b.Gold > posted, $"{b.Gold} after {posted}");
        Assert.Equal(Math.Min(BountySystem.MostGold, b.Base + b.Harm / BountySystem.HarmPerGold + b.Kills * BountySystem.GoldPerKill), b.Gold);

        // Killed by the spearmen: the gold goes into the town hall, and everyone hears who took it.
        int before = hall.Stock[(int)Good.Gold];
        sim.Units.Hp[I(sim, wolf)] = 1;
        RunUntil(sim, () => !sim.Units.Exists(wolf), 20 * Tps, "the werewolf is killed");
        var claim = Assert.Single(sim.Bounties.Claims);
        Assert.Equal(0, claim.Player);
        Assert.True(claim.Gold >= posted);
        Assert.Equal(before + claim.Gold, hall.Stock[(int)Good.Gold]);
        Assert.Equal(1, sim.Bounties.ClaimedBy(0));
        Assert.Equal(claim.Gold, sim.Bounties.GoldOf(0));
        Assert.Empty(sim.Bounties.Posted);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.BountyClaimed && e.Detail == 0 && e.Subject == claim.Gold);
    }

    [Fact]
    public void ABountyNobodyTakesIsWithdrawn()
    {
        var (sim, _) = Town();
        int wolf = sim.SpawnUnit(Wild, "werewolf", 40, 40);
        sim.Units.Hp[I(sim, wolf)] = 100000;
        int man = sim.SpawnUnit(0, "spearman", 38, 38);
        sim.Units.Hp[I(sim, man)] = 100000;
        RunUntil(sim, () => sim.Bounties.On(wolf) != null, 120 * Tps, "the werewolf is posted");
        sim.Units.RemoveAt(I(sim, wolf)); // gone off the map, as a kraken that flees
        sim.Run(Tps);
        Assert.Empty(sim.Bounties.Posted);
        Assert.Empty(sim.Bounties.Claims);
        Assert.Equal(1, sim.Bounties.Withdrawn);
        Assert.Contains(sim.Events.After(-1, 0), e => e.Kind == GameEventKind.BountyWithdrawn && e.Subject == wolf);
    }

    [Fact]
    public void MonstersThatDoNoHarmAndCityGuardsAreNeverPosted()
    {
        var (sim, _) = Town();
        sim.SpawnUnit(Wild, "wolf", 100, 100);
        sim.Run(30 * Tps);
        Assert.Empty(sim.Bounties.Posted);
        Assert.Equal(0, sim.Bounties.PostedCount);
    }

    [Fact]
    public void AtMostFiveAreUpAndARicherOneTakesTheCheapestOnesPlace()
    {
        var (sim, _) = Town();
        var wolves = Enumerable.Range(0, 5).Select(k => sim.SpawnUnit(Wild, "wolf", 30 + k * 12, 60)).ToArray();
        var men = wolves.Select(w => sim.SpawnUnit(0, "spearman", sim.Units.X[I(sim, w)].FloorToInt(), 62)).ToArray();
        foreach (int id in wolves.Concat(men)) sim.Units.Hp[I(sim, id)] = 100000;
        RunUntil(sim, () => sim.Bounties.Posted.Count == BountySystem.MostPosted, 200 * Tps, "five wolves are posted");
        // Their bounties stop growing once the fighting stops (the spearmen are taken off).
        foreach (int id in men) sim.Units.RemoveAt(I(sim, id));
        sim.Run(2 * Tps);
        int cheapest = sim.Bounties.Posted.Min(b => b.Gold);

        // A giant does more harm than any wolf: it is posted at more than the cheapest, which is withdrawn.
        int giant = sim.SpawnUnit(Wild, "stone_giant", 60, 100);
        sim.Units.Hp[I(sim, giant)] = 100000;
        int bait = sim.SpawnUnit(0, "spearman", 60, 102);
        sim.Units.Hp[I(sim, bait)] = 100000;
        RunUntil(sim, () => sim.Bounties.On(giant) != null, 120 * Tps, "the giant is posted");
        Assert.Equal(BountySystem.MostPosted, sim.Bounties.Posted.Count);
        Assert.True(sim.Bounties.On(giant)!.Gold > cheapest);
        Assert.Equal(1, sim.Bounties.Withdrawn);
    }

    [Fact]
    public void AnArmyHuntingTheBountiesGoesAfterOneItCanBeatAndLeavesOneItCannot()
    {
        var (sim, _) = Town();
        var men = Enumerable.Range(0, 8).Select(k => sim.SpawnUnit(0, "spearman", 26 + k % 4 * 2, 26 + k / 4 * 2)).ToArray();
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        var army = Assert.Single(sim.Armies.All);

        // A werewolf posted out by the post: the eight spearmen outweigh it.
        int wolf = sim.SpawnUnit(Wild, "werewolf", 70, 40);
        int victim = sim.SpawnUnit(0, "worker", 71, 40);
        sim.Units.Hp[I(sim, victim)] = 100000;
        RunUntil(sim, () => sim.Bounties.On(wolf) != null, 120 * Tps, "the werewolf is posted");
        Assert.True(sim.Armies.CanBeat(army, I(sim, wolf)));
        sim.Schedule(sim.Tick, new ArmyGoalCommand(0, army.Id, ArmyGoal.HuntBounties, 30, 30));
        RunUntil(sim, () => army.Target == wolf, 3 * Tps, "the army goes after the werewolf");
        RunUntil(sim, () => !sim.Units.Exists(wolf), 120 * Tps, "the army kills it");
        Assert.Equal(0, Assert.Single(sim.Bounties.Claims).Player);
        RunUntil(sim, () => army.Target == 0, 3 * Tps, "nothing is left to hunt");

        // A stone giant posted as near: far too strong for them, so they leave it be.
        int giant = sim.SpawnUnit(Wild, "stone_giant", 70, 30);
        int bait = sim.SpawnUnit(0, "worker", 71, 30);
        sim.Units.Hp[I(sim, bait)] = 100000;
        sim.Units.Hp[I(sim, giant)] = 100000;
        RunUntil(sim, () => sim.Bounties.On(giant) != null, 120 * Tps, "the giant is posted");
        Assert.False(sim.Armies.CanBeat(army, I(sim, giant)));
        sim.Run(5 * Tps);
        Assert.Equal(0, army.Target);
    }

    [Fact]
    public void AnArmyWeighsAMonstersArmourSweepAndBossMovesAndHowManyCanStrikeIt()
    {
        // Weighed by the bare damage on the cards, 14 spearmen looked a match for a stone giant: they hardly scratched
        // it (armour 4, a sweeping blow, a ground slam) and none came home. Spearmen alone never take it on now.
        var (sim, _) = Town();
        int giant = sim.SpawnUnit(Wild, "stone_giant", 100, 100);
        var men = Enumerable.Range(0, 60).Select(k => sim.SpawnUnit(0, "spearman", 20 + k % 10 * 2, 40 + k / 10 * 2)).ToArray();
        sim.Schedule(sim.Tick, new ArmyCommand(0, men.Take(14).ToArray(), 0));
        sim.Step();
        var army = sim.Armies.All.Last();
        Assert.False(sim.Armies.CanBeat(army, I(sim, giant)));
        sim.Schedule(sim.Tick, new ArmyCommand(0, men, 0));
        sim.Step();
        Assert.False(sim.Armies.CanBeat(sim.Armies.All.Last(), I(sim, giant)), "no room round it for 60 blades");

        // Its armour counts: a spearman's thrust does less to it than to a wolf, and its sweep strikes several at once.
        var c = sim.Content;
        Assert.True(sim.Armies.BlowsOn(c.Unit("spearman"), c.Unit("stone_giant")) < sim.Armies.BlowsOn(c.Unit("spearman"), c.Unit("wolf")));
        Assert.Equal(5, ArmySystem.SplashHits(c.Unit("stone_giant").Splash, 20));
        Assert.Equal(1, ArmySystem.SplashHits(c.Unit("wolf").Splash, 20));

        // A werewolf is still a fair hunt for a handful.
        int wolf = sim.SpawnUnit(Wild, "werewolf", 60, 100);
        sim.Schedule(sim.Tick, new ArmyCommand(0, men.Take(8).ToArray(), 0));
        sim.Step();
        Assert.True(sim.Armies.CanBeat(sim.Armies.All.Last(), I(sim, wolf)));
    }

    [Fact]
    public void AGrowingDenHasOneBountyUpThatTheWholePacksHarmFeeds()
    {
        // Issue #665: a bounty on every shade stalker that grew up flooded the board. One for the den at a time now.
        var (sim, _) = Town();
        var lair = sim.Monsters.Place(sim.Content.Unit("shade_stalker"), 70, 70)!;
        Assert.True(lair.Pack.Count >= 3);
        var men = Enumerable.Range(0, 6).Select(k => sim.SpawnUnit(0, "spearman", 64 + k % 3 * 2, 66 + k / 3 * 2)).ToArray();
        foreach (int id in men) sim.Units.Hp[I(sim, id)] = 100000; // nobody dies, so the pack keeps doing harm
        foreach (int id in lair.Pack) sim.Units.Hp[I(sim, id)] = 100000;
        sim.Schedule(sim.Tick, new AttackMoveCommand(0, men, 70, 70));

        RunUntil(sim, () => sim.Bounties.Posted.Count > 0, 120 * Tps, "a stalker is posted");
        var b = Assert.Single(sim.Bounties.Posted);
        Assert.Contains(b.Target, lair.Pack);
        int harm = b.Harm;
        sim.Run(30 * Tps);
        Assert.Single(sim.Bounties.Posted);
        Assert.Same(b, sim.Bounties.Posted[0]);
        Assert.True(b.Harm > harm + BountySystem.PostAtHarm, $"the pack's harm feeds it: {harm} then {b.Harm}");
        Assert.Equal(1, sim.Bounties.PostedCount);
    }

    [Fact]
    public void AGnollRaidIsNotPostedAsItSetsOut()
    {
        // Raids come often; a bounty on every one paid a steady trickle of gold. A raider is posted only once it has
        // done real harm, as any other wild monster is.
        var (sim, hall) = Town();
        hall.Stock[(int)Good.Food] = 500;
        var lair = sim.Monsters.Place(sim.Content.Unit("gnoll"), 100, 48)!;
        RunUntil(sim, () => lair.Raiders.Count > 0, 20 * 60 * Tps, "the camp sends a raid");
        sim.Run(2 * Tps);
        Assert.Empty(sim.Bounties.Posted);
    }
}
