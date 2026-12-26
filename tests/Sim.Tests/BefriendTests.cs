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

/// <summary>Befriending beasts: workers winning wild beasts over with food (Friends of the wood, see MonsterSystem.Befriend.cs).</summary>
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

    private static void Handling(Simulation sim, int player)
    {
        sim.Economy.Grant(player, Tech(sim, "beast_lore"));
        sim.Economy.Grant(player, Tech(sim, "elf_wood_friends"));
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

    /// <summary>
    /// A worker sent to a wolf of a pack at its den walks up, sets out the wolf's food and coaxes it: the wolf is the
    /// Elves' at the hit points it had, the rest of the pack stays wild, and the player hears of it.
    /// </summary>
    [Fact]
    public void AWorkerWinsAWolfOverWithFood()
    {
        var sim = World();
        Handling(sim, Elves);
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 60, 48)!;
        sim.Step();
        int wolf = lair.Pack[0];
        int worker = sim.SpawnUnit(Elves, "worker", 44, 48);
        int food = Food(sim, Elves), hp = sim.Units.Hp[Index(sim, wolf)];
        Assert.True(sim.Monsters.CanBefriend(Elves, Index(sim, wolf)));

        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker }, wolf));
        sim.Step();
        Assert.Equal(wolf, sim.Monsters.CoaxingBy(worker)?.Beast);
        RunUntil(sim, () => sim.Units.Owner[Index(sim, wolf)] == Elves, 30 * Tps, "the wolf is won over");

        int w = Index(sim, wolf);
        Assert.Equal(food - sim.Content.Unit("wolf").Befriend!.Food, Food(sim, Elves));
        Assert.Equal(hp, sim.Units.Hp[w]);
        Assert.False(sim.Units.Subdued[w]);
        Assert.Equal(1, sim.Monsters.Tamed(Elves));
        Assert.Equal(3, lair.Pack.Count(id => sim.Units.Owner[Index(sim, id)] == Wild));
        Assert.Contains(sim.Events.All, e => e.Player == Elves && e.Kind == GameEventKind.BeastBefriended && e.Subject == wolf && e.Detail == worker);
        Assert.Null(sim.Monsters.CoaxingBy(worker));
        Assert.Equal(1, sim.Monsters.Befriended);
    }

    /// <summary>It takes Friends of the wood, a worker, and a beast: not a soldier, not without the tech, not a gnoll or a beast not of the wood.</summary>
    [Fact]
    public void OnlyElfWorkersWithFriendsOfTheWoodBefriendBeasts()
    {
        var sim = World();
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int gnoll = sim.SpawnUnit(Wild, "gnoll", 30, 60);
        int worker = sim.SpawnUnit(Elves, "worker", 26, 48);
        sim.Economy.Grant(Elves, Tech(sim, "beast_lore"));
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, wolf)));
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker }, wolf));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(worker));

        sim.Economy.Grant(Elves, Tech(sim, "elf_wood_friends"));
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, gnoll)));
        int maw = sim.SpawnUnit(Wild, "rockmaw", 40, 60);
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, maw)));
        int spear = sim.SpawnUnit(Elves, "spearman", 26, 50);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { spear }, wolf));
        sim.Step();
        Assert.Empty(sim.Monsters.Coaxings);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, wolf)]);
    }

    /// <summary>A worker struck while it coaxes runs off: the beast stays wild and the food set out is lost.</summary>
    [Fact]
    public void AStruckWorkerGivesUpAndTheFoodIsLost()
    {
        var sim = World();
        Handling(sim, Elves);
        int wolf = sim.SpawnUnit(Wild, "elk", 30, 48); // slow to win over
        int worker = sim.SpawnUnit(Elves, "worker", 28, 48);
        int food = Food(sim, Elves);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker }, wolf));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(worker) is { Paid: true, Ticks: > 0 }, 10 * Tps, "the coaxing starts");
        Assert.Equal(food - 70, Food(sim, Elves));

        int orc = sim.SpawnUnit(Orcs, "spearman", 26, 48);
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { orc }, worker));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(worker) == null, 10 * Tps, "the worker gives up");
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, wolf)]);
        Assert.Equal(food - 70, Food(sim, Elves));
    }

    /// <summary>Another order to the worker stops it coaxing.</summary>
    [Fact]
    public void AnotherOrderStopsTheCoaxing()
    {
        var sim = World();
        Handling(sim, Elves);
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int worker = sim.SpawnUnit(Elves, "worker", 20, 48);
        sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker }, wolf));
        sim.Run(Tps);
        Assert.NotNull(sim.Monsters.CoaxingBy(worker));
        sim.Schedule(sim.Tick, new MoveCommand(Elves, new[] { worker }, 10, 60));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(worker));
    }

    /// <summary>At most four beasts are kept at once (Friends of the wood's most); no one but the Elves can research it, and only beasts of the wood are won over.</summary>
    [Fact]
    public void AtMostFourBeastsAreKept()
    {
        var sim = World();
        Handling(sim, Elves);
        var wolves = Enumerable.Range(0, 5).Select(k => sim.SpawnUnit(Wild, "wolf", 24 + 20 * (k % 5), 20 + 20 * (k % 2) * 3)).ToArray(); // well apart: a won-over wolf goes for the wild ones it sees
        int worker = sim.SpawnUnit(Elves, "worker", 26, 50);
        for (int k = 0; k < 4; k++)
        {
            int w = wolves[k];
            sim.Schedule(sim.Tick, new BefriendCommand(Elves, new[] { worker }, w));
            RunUntil(sim, () => sim.Units.Owner[Index(sim, w)] == Elves, 30 * Tps, $"wolf {k} is won over");
        }
        Assert.Equal(4, sim.Monsters.BefriendMost(Elves));
        Assert.False(sim.Monsters.CanBefriend(Elves, Index(sim, wolves[4])));

        var friends = Tech(sim, "elf_wood_friends");
        Assert.Equal(ResearchResult.OtherFaction, sim.Economy.CanResearch(Orcs, friends, checkCost: false));
        Assert.Equal(ResearchResult.OtherFaction, sim.Economy.CanResearch(2, friends, checkCost: false));
        Assert.Equal(0, sim.Monsters.BefriendMost(Orcs));
    }

    /// <summary>With automatic befriending on, an automatic worker goes to the calm beast near the town on its own.</summary>
    [Fact]
    public void AutomaticWorkersBefriendBeastsNearTheTown()
    {
        var sim = World();
        Handling(sim, Elves);
        int boar = sim.SpawnUnit(Wild, "boar", 36, 44);
        int far = sim.SpawnUnit(Wild, "wolf", 110, 110);
        int worker = sim.SpawnUnit(Elves, "worker", 16, 46);
        sim.Schedule(sim.Tick, new AutomateCommand(Elves, new[] { worker }, true));
        sim.Run(MonsterSystem.AutoTicks + 1);
        Assert.Empty(sim.Monsters.Coaxings); // off from the start

        sim.Schedule(sim.Tick, new AutoBefriendCommand(Elves, true));
        RunUntil(sim, () => sim.Units.Owner[Index(sim, boar)] == Elves, 40 * Tps, "the boar is won over");
        sim.Run(2 * MonsterSystem.AutoTicks);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, far)]); // too far from the town
    }

    /// <summary>A Normal computer player with Friends of the wood sends a worker to win over a beast near its town.</summary>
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
        int wolf = sim.SpawnUnit(Wild, "wolf", 80, 140);
        var ai = new AiPlayer(0, 1, AiLevel.Normal);
        for (int t = 0; t < 60 * Tps && sim.Units.Owner[Index(sim, wolf)] != 0; t++)
        {
            ai.Think(sim, c => sim.Schedule(sim.Tick, c));
            sim.Step();
        }
        Assert.Equal(0, sim.Units.Owner[Index(sim, wolf)]);
        Assert.True(ai.BeastsSought >= 1);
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
