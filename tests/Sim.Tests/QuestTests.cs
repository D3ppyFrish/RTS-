using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Quests given by people out in the wild (see <see cref="QuestSystem"/>).</summary>
public class QuestTests
{
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Tps = Simulation.TicksPerSecond;
    private const int P0 = 0, P1 = 1;
    private const int GiverX = 40, GiverZ = 80;

    private static Simulation Flat()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(200, 16, 160, Ground));
        sim.Economy.PlaceFinished(P0, sim.Content.Building("town_hall"), 10, 10);
        sim.Economy.PlaceFinished(P1, sim.Content.Building("town_hall"), 180, 140);
        return sim;
    }

    private static QuestDef Def(Simulation sim, string id) => sim.Content.Quests.Single(q => q.Id == id);

    private static int Spawn(Simulation sim, int owner, string unit, int x, int z) => sim.SpawnUnit(owner, unit, x, z, Ground + 1);

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static int[] Squad(Simulation sim, int owner, string unit, int x, int z, int count) =>
        Enumerable.Range(0, count).Select(k => Spawn(sim, owner, unit, x + k % 4, z + k / 4)).ToArray();

    private static void RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
    }

    private static void Take(Simulation sim, Quest q, int player)
    {
        int scout = Spawn(sim, player, "spearman", q.X + 1, q.Z);
        RunUntil(sim, () => q.Has(player), 10 * Tps, "the quest to be taken");
        sim.Units.Remove(scout); // out of the way
        sim.Step();
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(7UL)]
    [InlineData(1234UL)]
    public void AUsualMatchPutsGiversOutWithGoalsTheSameEachTime(ulong seed)
    {
        var sim = new Simulation(seed, 512, 64, 512);
        sim.SetUpUsualStart();
        var quests = sim.Quests.Quests;
        Assert.InRange(quests.Count, 2, QuestSystem.GiversPer512);
        Assert.Equal(quests.Count, quests.Select(q => q.Def.Id).Distinct().Count());
        foreach (var q in quests)
        {
            Assert.All(sim.Map.Starts, s => Assert.True(IntMath.Distance(q.X, q.Z, s.X, s.Z) >= QuestSystem.StartGap));
            Assert.Equal(q.Y, Walk.GroundLevel(sim.World, q.X, q.Z));
            Assert.True(q.Open);
            var lair = sim.Quests.LairOf(q);
            Assert.NotNull(lair);
            Assert.False(lair!.Cleared);
            if (q.Def.Kind == QuestKind.Lair) Assert.Contains(lair.Monster, q.Def.Beasts);
            else
            {
                Assert.Equal(q.Def.Guards, lair.Monster);
                Assert.InRange(IntMath.Distance(q.X, q.Z, lair.X, lair.Z), QuestSystem.MinGoal, QuestSystem.MaxGoal);
            }
            if (q.Def.Kind == QuestKind.Relic) Assert.Contains(sim.Items.Items, i => i.Relic == q.Def.Relic);
            Assert.DoesNotContain("{way}", q.Story);
        }
        var again = new Simulation(seed, 512, 64, 512);
        again.SetUpUsualStart();
        Assert.Equal(quests.Select(q => (q.X, q.Z, q.Def.Id, q.GoalX, q.GoalZ)), again.Quests.Quests.Select(q => (q.X, q.Z, q.Def.Id, q.GoalX, q.GoalZ)));
        Assert.Equal(sim.StateHash(), again.StateHash());
        Assert.Empty(new Simulation(seed, 512, 64, 512).Quests.Quests);
    }

    [Theory]
    [InlineData(1, 0, "east")]
    [InlineData(0, -3, "north")]
    [InlineData(-5, 5, "south-west")]
    [InlineData(10, -3, "east")]
    [InlineData(10, -6, "north-east")]
    public void TheWayIsACompassPoint(int dx, int dz, string way) => Assert.Equal(way, QuestSystem.Way(dx, dz));

    [Fact]
    public void AUnitByTheGiverTakesTheQuestAndClearingTheLairPaysIt()
    {
        var sim = Flat();
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), GiverX + 60, GiverZ)!;
        var q = sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "howling_hollow"))!;
        Assert.Equal(lair.Id, q.Lair);
        Assert.Equal("east", q.Way);

        // Not yet: a unit walking past for a moment takes nothing; standing there 3 seconds does.
        int spear = Spawn(sim, P0, "spearman", GiverX + 1, GiverZ);
        sim.Run(QuestSystem.TalkTicks - QuestSystem.Every * 2);
        Assert.False(q.Has(P0));
        RunUntil(sim, () => q.Has(P0), 2 * Tps, "the quest to be taken");
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestTaken && e.Player == P0 && e.Def == q.Index);
        Assert.False(q.Has(P1));

        int food = sim.Economy.Stock(P0, Good.Food), gold = sim.Economy.Stock(P0, Good.Gold);
        var squad = Squad(sim, P0, "spearman", lair.X - 20, lair.Z - 2, 8);
        sim.Schedule(sim.Tick, new AttackMoveCommand(P0, squad, lair.X, lair.Z));
        RunUntil(sim, () => !q.Open, 60 * Tps, "the lair to be cleared");
        Assert.Equal(P0, q.DoneBy);
        Assert.Equal(food + 100 + 150, sim.Economy.Stock(P0, Good.Food)); // the quest's reward and the lair's own
        Assert.Equal(gold + 20, sim.Economy.Stock(P0, Good.Gold));
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestDone && e.Player == P0);
        Assert.Null(sim.Quests.At(GiverX, GiverZ));
        Assert.True(Index(sim, spear) >= 0);
    }

    [Fact]
    public void ALairClearedByOneWhoDidNotTakeTheQuestEndsItForTheOthers()
    {
        var sim = Flat();
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), GiverX + 60, GiverZ)!;
        var q = sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "howling_hollow"))!;
        Take(sim, q, P0);
        int gold = sim.Economy.Stock(P1, Good.Gold);
        var squad = Squad(sim, P1, "spearman", lair.X + 20, lair.Z - 2, 8);
        sim.Schedule(sim.Tick, new AttackMoveCommand(P1, squad, lair.X, lair.Z));
        RunUntil(sim, () => !q.Open, 60 * Tps, "the lair to be cleared");
        Assert.True(q.Failed);
        Assert.Equal(-1, q.DoneBy);
        Assert.Equal(gold, sim.Economy.Stock(P1, Good.Gold));
        var lost = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestLost);
        Assert.Equal((P0, P1), (lost.Player, lost.Subject));
    }

    [Fact]
    public void TheCaravanIsRescuedOnceItsWolvesAreGoneAndItsDroversJoin()
    {
        var sim = Flat();
        var q = sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "lost_caravan"), 5)!;
        Assert.NotNull(q);
        var lair = sim.Quests.LairOf(q)!;
        Assert.Equal("wolf", lair.Monster.Id);
        Assert.Equal(QuestSystem.WagonOffset, q.GoalX - lair.X);
        Take(sim, q, P0);

        // Standing at the wagon does nothing while the wolves are about.
        var squad = Squad(sim, P0, "spearman", q.GoalX - 1, q.GoalZ + 6, 8);
        sim.Schedule(sim.Tick, new AttackMoveCommand(P0, squad, lair.X, lair.Z));
        RunUntil(sim, () => lair.Cleared, 60 * Tps, "the wolves to be gone");
        Assert.True(q.Open);
        int workers = Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == P0 && sim.Content.Units[sim.Units.Def[i]].Role == UnitRole.Worker);
        int stone = sim.Economy.Stock(P0, Good.Stone);
        sim.Schedule(sim.Tick, new MoveCommand(P0, squad.Where(sim.Units.Exists).Take(1).ToArray(), q.GoalX, q.GoalZ, q.GoalY));
        RunUntil(sim, () => !q.Open, 30 * Tps, "the caravan to be rescued");
        Assert.Equal(P0, q.DoneBy);
        Assert.Equal(QuestSystem.RescueTicks, sim.Quests.RescueProgress(P0, q));
        Assert.Equal(stone + 60, sim.Economy.Stock(P0, Good.Stone));
        Assert.Equal(workers + 2, Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == P0 && sim.Content.Units[sim.Units.Def[i]].Role == UnitRole.Worker));
    }

    [Fact]
    public void TheRelicBroughtBackToTheGiverFinishesTheQuestAndItsBearerKeepsIt()
    {
        var sim = Flat();
        var q = sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "wardens_horn"), 3)!;
        var relic = q.Def.Relic!;
        var item = Assert.Single(sim.Items.Items);
        Assert.Equal(relic, item.Relic);
        Assert.Equal((item.X, item.Z), (q.GoalX, q.GoalZ));
        // The guards are werewolves: kill them first with what their pack's den holds.
        var lair = sim.Quests.LairOf(q)!;
        foreach (int id in lair.Pack.ToArray()) sim.Units.Remove(id);
        int spear = Spawn(sim, P0, "spearman", item.X + 3, item.Z);
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { spear }, item.X, item.Z, item.Y));
        RunUntil(sim, () => sim.Units.Relic[Index(sim, spear)] == relic.Index + 1, 20 * Tps, "the relic to be taken up");
        // Its marker follows the bearer, or for the bearer's own side points back to the giver.
        Assert.Equal((q.X, q.Y, q.Z), sim.Quests.Goal(q, P0));
        Assert.NotEqual((q.X, q.Y, q.Z), sim.Quests.Goal(q, P1));
        // Brought to the giver before taking the quest, it takes the quest first, then finishes it.
        int gold = sim.Economy.Stock(P0, Good.Gold);
        sim.Schedule(sim.Tick, new MoveCommand(P0, new[] { spear }, q.X + 1, q.Z, q.Y));
        RunUntil(sim, () => !q.Open, 120 * Tps, "the relic to be brought back");
        Assert.True(q.Has(P0));
        Assert.Equal(P0, q.DoneBy);
        Assert.Equal(gold + 30, sim.Economy.Stock(P0, Good.Gold));
        Assert.Equal(relic.Index + 1, sim.Units.Relic[Index(sim, spear)]);
        Assert.Equal(spear, Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestDone).Subject);
    }

    [Fact]
    public void TheFirstToFinishGetsItOnceAndTheOthersAreTold()
    {
        var sim = Flat();
        var q = sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "salt_wagon"), 9)!;
        Take(sim, q, P0);
        Take(sim, q, P1);
        var lair = sim.Quests.LairOf(q)!;
        foreach (int id in lair.Pack.ToArray()) sim.Units.Remove(id);
        sim.Run(2 * Tps);
        Assert.True(lair.Cleared);
        Spawn(sim, P1, "spearman", q.GoalX, q.GoalZ);
        RunUntil(sim, () => !q.Open, 10 * Tps, "the wagon to be reached");
        Assert.Equal(P1, q.DoneBy);
        var lost = Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestLost);
        Assert.Equal((P0, P1), (lost.Player, lost.Subject));
        // Nothing more for anyone after.
        Spawn(sim, P0, "spearman", q.GoalX, q.GoalZ + 1);
        sim.Run(10 * Tps);
        Assert.Equal(P1, q.DoneBy);
        Assert.Single(sim.Events.All, e => e.Kind == GameEventKind.QuestDone);
    }

    [Fact]
    public void AQuestWithNoGoalOnTheMapIsNotPlaced()
    {
        var sim = Flat();
        Assert.Null(sim.Quests.Add(GiverX, Ground + 1, GiverZ, Def(sim, "giants_toll")));
        Assert.Empty(sim.Quests.Quests);
    }
}
