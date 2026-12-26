using System;
using System.Linq;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Befriending beasts: the Elves' druids winning wild beasts of the wood over with food (Friends of the wood, see MonsterSystem.Befriend.cs).</summary>
public class BefriendTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Elves = 0, Orcs = 1, Wild = Simulation.WildPlayer;

    private static int Index(Simulation sim, int id) => sim.Units.IndexOf(id);

    private static TechDef Tech(Simulation sim, string id) => sim.Content.Techs.First(t => t.Id == id);

    private static Building Hall(Simulation sim, int owner, int x, int z)
    {
        var b = sim.Economy.PlaceFinished(owner, sim.Content.Building("town_hall"), x, z) ?? throw new InvalidOperationException("the hall does not fit");
        b.Stock[(int)Good.Food] = 500;
        b.Stock[(int)Good.Wood] = 500;
        return b;
    }

    private static void Handling(Simulation sim, int player) => sim.Economy.Grant(player, Tech(sim, "elf_wood_friends"));

    /// <summary>
    /// A druid sent to a wolf of a pack at its den walks up through the pack, which leaves it be, sets out the wolf's food
    /// and sings to it: the wolf is the Elves' at the hit points it had, the rest of the pack stays wild, and the player
    /// hears of it.
    /// </summary>
    [Fact]
    public void ADruidWinsAWolfOverWithFood()
    {
        var sim = World();
        Handling(sim, Elves);
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 60, 48)!;
        sim.Step();
        int wolf = lair.Pack[0];
        int druid = sim.SpawnUnit(Elves, "druid", 44, 48);
        int food = Food(sim, Elves), hp = sim.Units.Hp[Index(sim, wolf)], druidHp = sim.Units.Hp[Index(sim, druid)];
        Assert.True(sim.Monsters.CanBefriend(Elves, Index(sim, wolf)));

        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { druid }, wolf));
        sim.Step();
        Assert.Equal(wolf, sim.Monsters.CoaxingBy(druid)?.Beast);
        RunUntil(sim, () => sim.Units.Owner[Index(sim, wolf)] == Elves, 30 * Tps, "the wolf is won over");

        int w = Index(sim, wolf);
        Assert.Equal(food - sim.Content.Unit("wolf").Befriend!.Food, Food(sim, Elves));
        Assert.Equal(hp, sim.Units.Hp[w]);
        Assert.Equal(druidHp, sim.Units.Hp[Index(sim, druid)]); // the pack left it be
        Assert.False(sim.Units.Subdued[w]);
        Assert.Equal(1, sim.Monsters.Tamed(Elves));
        Assert.Equal(3, lair.Pack.Count(id => sim.Units.Owner[Index(sim, id)] == Wild));
        Assert.Contains(sim.Events.All, e => e.Player == Elves && e.Kind == GameEventKind.BeastBefriended && e.Subject == wolf && e.Detail == druid);
        Assert.Null(sim.Monsters.CoaxingBy(druid));
        Assert.Equal(1, sim.Monsters.Befriended);
    }

    /// <summary>
    /// The beasts of the wood leave the druids of a side with Friends of the wood be: without the tech, a druid by a wolf
    /// pack's den is set upon; with it, it is not, though an archer beside it still is.
    /// </summary>
    [Fact]
    public void BeastsOfTheWoodLeaveTheDruidsBe()
    {
        var sim = World();
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 60, 48)!;
        sim.Step();
        int wolf = Index(sim, lair.Pack[0]), druid = sim.SpawnUnit(Elves, "druid", 58, 48);
        Assert.False(sim.Monsters.Spares(wolf, Index(sim, druid)));
        Handling(sim, Elves);
        int archer = sim.SpawnUnit(Elves, "elf_archer", 58, 50);
        Assert.True(sim.Monsters.Spares(wolf, Index(sim, druid)));
        Assert.False(sim.Monsters.Spares(wolf, Index(sim, archer)));
        int gnoll = sim.SpawnUnit(Wild, "gnoll", 70, 70);
        Assert.False(sim.Monsters.Spares(Index(sim, gnoll), Index(sim, druid))); // not a beast of the wood
    }

    /// <summary>It takes Friends of the wood, a druid, and a beast of the wood: not a worker or a soldier, not without the tech, not a gnoll or a rockmaw.</summary>
    [Fact]
    public void OnlyDruidsWithFriendsOfTheWoodBefriendBeasts()
    {
        var sim = World();
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int gnoll = sim.SpawnUnit(Wild, "gnoll", 30, 60);
        int druid = sim.SpawnUnit(Elves, "druid", 26, 48);
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, wolf)));
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { druid }, wolf));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(druid));

        Handling(sim, Elves);
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, gnoll)));
        int maw = sim.SpawnUnit(Wild, "rockmaw", 40, 60);
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, maw)));
        int worker = sim.SpawnUnit(Elves, "worker", 26, 50);
        int warden = sim.SpawnUnit(Elves, "glade_warden", 26, 52);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker, warden }, wolf));
        sim.Step();
        Assert.Empty(sim.Monsters.Coaxings);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, wolf)]);
    }

    /// <summary>A druid struck while it coaxes breaks off: the beast stays wild and the food set out is lost.</summary>
    [Fact]
    public void AStruckDruidGivesUpAndTheFoodIsLost()
    {
        var sim = World();
        Handling(sim, Elves);
        int elk = sim.SpawnUnit(Wild, "elk", 30, 48); // slow to win over
        int druid = sim.SpawnUnit(Elves, "druid", 28, 48);
        int food = Food(sim, Elves);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { druid }, elk));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(druid) is { Paid: true, Ticks: > 0 }, 10 * Tps, "the coaxing starts");
        Assert.Equal(food - 70, Food(sim, Elves));

        int orc = sim.SpawnUnit(Orcs, "spearman", 26, 48);
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { orc }, druid));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(druid) == null, 10 * Tps, "the druid gives up");
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, elk)]);
        Assert.Equal(food - 70, Food(sim, Elves));
    }

    /// <summary>Another order to the druid stops it coaxing.</summary>
    [Fact]
    public void AnotherOrderStopsTheCoaxing()
    {
        var sim = World();
        Handling(sim, Elves);
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int druid = sim.SpawnUnit(Elves, "druid", 20, 48);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { druid }, wolf));
        sim.Run(Tps);
        Assert.NotNull(sim.Monsters.CoaxingBy(druid));
        sim.Schedule(sim.Tick, new MoveCommand(Elves, new[] { druid }, 10, 60));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(druid));
    }

    /// <summary>At most four beasts are kept at once (Friends of the wood's most); no one but the Elves can research it.</summary>
    [Fact]
    public void AtMostFourBeastsAreKept()
    {
        var sim = World();
        Handling(sim, Elves);
        var wolves = Enumerable.Range(0, 5).Select(k => sim.SpawnUnit(Wild, "wolf", 24 + 20 * (k % 5), 20 + 20 * (k % 2) * 3)).ToArray(); // well apart: a won-over wolf goes for the wild ones it sees
        int druid = sim.SpawnUnit(Elves, "druid", 26, 50);
        for (int k = 0; k < 4; k++)
        {
            int w = wolves[k];
            sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { druid }, w));
            RunUntil(sim, () => sim.Units.Owner[Index(sim, w)] == Elves, 30 * Tps, $"wolf {k} is won over");
        }
        Assert.Equal(4, sim.Monsters.BefriendMost(Elves));
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, wolves[4])));

        var friends = Tech(sim, "elf_wood_friends");
        Assert.Equal(ResearchResult.OtherFaction, sim.Economy.CanResearch(Orcs, friends, checkCost: false));
        Assert.Equal(ResearchResult.OtherFaction, sim.Economy.CanResearch(2, friends, checkCost: false));
        Assert.Equal(0, sim.Monsters.BefriendMost(Orcs));
    }

    /// <summary>With automatic befriending on, an idle druid goes to the calm beast near the town on its own.</summary>
    [Fact]
    public void IdleDruidsBefriendBeastsNearTheTown()
    {
        var sim = World();
        Handling(sim, Elves);
        int boar = sim.SpawnUnit(Wild, "boar", 36, 44);
        int far = sim.SpawnUnit(Wild, "wolf", 110, 110);
        sim.SpawnUnit(Elves, "druid", 16, 46);
        sim.Run(MonsterSystem.AutoTicks + 1);
        Assert.Empty(sim.Monsters.Coaxings); // off from the start

        sim.Schedule(sim.Tick, new AutoBefriendCommand(Elves, true));
        RunUntil(sim, () => sim.Units.Owner[Index(sim, boar)] == Elves, 40 * Tps, "the boar is won over");
        sim.Run(2 * MonsterSystem.AutoTicks);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, far)]); // too far from the town
    }

    /// <summary>A Normal computer player of the Elves with Friends of the wood sends a druid at home to win over a beast near its town.</summary>
    [Fact]
    public void ComputerPlayersBefriendBeasts()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, Ground));
        sim.SetFaction(0, "elves");
        sim.SetFaction(1, "orcs");
        sim.Map.Starts.Add(new StartArea(0, 60, Ground + 1, 128));
        sim.Map.Starts.Add(new StartArea(1, 230, Ground + 1, 128));
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(12);
        Handling(sim, 0);
        foreach (var b in sim.Buildings.All)
            if (b.Owner == 0 && b.Def.Id == "town_hall") b.Stock[(int)Good.Food] += 500;
        int druid = sim.SpawnUnit(0, "druid", 64, 132);
        int wolf = sim.SpawnUnit(Wild, "wolf", 80, 140);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        for (int t = 0; t < 60 * Tps && sim.Units.Owner[Index(sim, wolf)] != 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.Equal(0, sim.Units.Owner[Index(sim, wolf)]);
        Assert.True(ai.BeastsSought >= 1);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.BeastBefriended && e.Detail == druid);
    }

    private static int Food(Simulation sim, int player) => sim.Economy.Stockpile(player)[(int)Good.Food];

    private static int RunUntil(Simulation sim, Func<bool> done, int maxTicks, string what)
    {
        for (int t = 0; t < maxTicks; t++)
        {
            if (done()) return t;
            sim.Step();
        }
        Assert.Fail($"Not done after {maxTicks} ticks: {what}");
        return maxTicks;
    }

    private static Simulation World()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(128, 16, 128, Ground));
        sim.SetFaction(Elves, "elves");
        sim.SetFaction(Orcs, "orcs");
        sim.SetFaction(2, "settlers");
        Hall(sim, Elves, 10, 40);
        return sim;
    }

    /// <summary>The commands go through the command log and back.</summary>
    [Fact]
    public void TheCommandsRoundTrip()
    {
        var log = new CommandLog();
        log.Add(5, new BefriendCommand(0, new[] { 3, 4 }, 9));
        log.Add(6, new AutoBefriendCommand(1, true));
        Assert.Equal(log.ToString(), CommandLog.Parse(log.ToString()).ToString());
        Assert.Contains("befriend 0 9 3,4", log.ToString());
    }
}
