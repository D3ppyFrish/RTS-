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

/// <summary>Befriending beasts: workers winning wild beasts over with food (Beast handling, see MonsterSystem.Befriend.cs).</summary>
public class BefriendTests
{
    private const int Ground = 3;
    private const int Tps = Simulation.TicksPerSecond;
    private const int Settlers = 0, Orcs = 1, Wild = Simulation.WildPlayer;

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
        sim.Economy.Grant(player, Tech(sim, "beast_handling"));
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
        Hall(sim, Settlers, 10, 40);
        return sim;
    }

    /// <summary>
    /// A worker sent to a wolf of a pack at its den walks up, sets out the wolf's food and coaxes it: the wolf is the
    /// Settlers' at the hit points it had, the rest of the pack stays wild, and the player hears of it.
    /// </summary>
    [Fact]
    public void AWorkerWinsAWolfOverWithFood()
    {
        var sim = World();
        Handling(sim, Settlers);
        var lair = sim.Monsters.Place(sim.Content.Unit("wolf"), 60, 48)!;
        sim.Step();
        int wolf = lair.Pack[0];
        int worker = sim.SpawnUnit(Settlers, "worker", 44, 48);
        int food = Food(sim, Settlers), hp = sim.Units.Hp[Index(sim, wolf)];
        Assert.True(sim.Monsters.CanBefriend(Settlers, Index(sim, wolf)));

        sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { worker }, wolf));
        sim.Step();
        Assert.Equal(wolf, sim.Monsters.CoaxingBy(worker)?.Beast);
        RunUntil(sim, () => sim.Units.Owner[Index(sim, wolf)] == Settlers, 30 * Tps, "the wolf is won over");

        int w = Index(sim, wolf);
        Assert.Equal(food - sim.Content.Unit("wolf").Befriend!.Food, Food(sim, Settlers));
        Assert.Equal(hp, sim.Units.Hp[w]);
        Assert.False(sim.Units.Subdued[w]);
        Assert.Equal(1, sim.Monsters.Tamed(Settlers));
        Assert.Equal(3, lair.Pack.Count(id => sim.Units.Owner[Index(sim, id)] == Wild));
        Assert.Contains(sim.Events.All, e => e.Player == Settlers && e.Kind == GameEventKind.BeastBefriended && e.Subject == wolf && e.Detail == worker);
        Assert.Null(sim.Monsters.CoaxingBy(worker));
        Assert.Equal(1, sim.Monsters.Befriended);
    }

    /// <summary>It takes Beast handling, a worker, and a beast: not a soldier, not without the tech, not a gnoll.</summary>
    [Fact]
    public void OnlyWorkersWithBeastHandlingBefriendBeasts()
    {
        var sim = World();
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int gnoll = sim.SpawnUnit(Wild, "gnoll", 30, 60);
        int worker = sim.SpawnUnit(Settlers, "worker", 26, 48);
        sim.Economy.Grant(Settlers, Tech(sim, "beast_lore"));
        Assert.False(sim.Monsters.CanBefriend(Settlers, Index(sim, wolf)));
        sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { worker }, wolf));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(worker));

        sim.Economy.Grant(Settlers, Tech(sim, "beast_handling"));
        Assert.False(sim.Monsters.CanBefriend(Settlers, Index(sim, gnoll)));
        int spear = sim.SpawnUnit(Settlers, "spearman", 26, 50);
        sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { spear }, wolf));
        sim.Step();
        Assert.Empty(sim.Monsters.Coaxings);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, wolf)]);
    }

    /// <summary>A worker struck while it coaxes runs off: the beast stays wild and the food set out is lost.</summary>
    [Fact]
    public void AStruckWorkerGivesUpAndTheFoodIsLost()
    {
        var sim = World();
        Handling(sim, Settlers);
        int wolf = sim.SpawnUnit(Wild, "rockmaw", 30, 48); // slow to win over
        int worker = sim.SpawnUnit(Settlers, "worker", 28, 48);
        int food = Food(sim, Settlers);
        sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { worker }, wolf));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(worker) is { Paid: true, Ticks: > 0 }, 10 * Tps, "the coaxing starts");
        Assert.Equal(food - 150, Food(sim, Settlers));

        int orc = sim.SpawnUnit(Orcs, "spearman", 26, 48);
        sim.Schedule(sim.Tick, new AttackCommand(Orcs, new[] { orc }, worker));
        RunUntil(sim, () => sim.Monsters.CoaxingBy(worker) == null, 10 * Tps, "the worker gives up");
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, wolf)]);
        Assert.Equal(food - 150, Food(sim, Settlers));
    }

    /// <summary>Another order to the worker stops it coaxing.</summary>
    [Fact]
    public void AnotherOrderStopsTheCoaxing()
    {
        var sim = World();
        Handling(sim, Settlers);
        int wolf = sim.SpawnUnit(Wild, "wolf", 30, 48);
        int worker = sim.SpawnUnit(Settlers, "worker", 20, 48);
        sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { worker }, wolf));
        sim.Run(Tps);
        Assert.NotNull(sim.Monsters.CoaxingBy(worker));
        sim.Schedule(sim.Tick, new MoveCommand(Settlers, new[] { worker }, 10, 60));
        sim.Step();
        Assert.Null(sim.Monsters.CoaxingBy(worker));
    }

    /// <summary>At most four beasts are kept at once (Beast handling's most); the Orcs keep their six.</summary>
    [Fact]
    public void AtMostFourBeastsAreKept()
    {
        var sim = World();
        Handling(sim, Settlers);
        var wolves = Enumerable.Range(0, 5).Select(k => sim.SpawnUnit(Wild, "wolf", 24 + 20 * (k % 5), 20 + 20 * (k % 2) * 3)).ToArray(); // well apart: a won-over wolf goes for the wild ones it sees
        int worker = sim.SpawnUnit(Settlers, "worker", 26, 50);
        for (int k = 0; k < 4; k++)
        {
            int w = wolves[k];
            sim.Schedule(sim.Tick, new BefriendCommand(Settlers, new[] { worker }, w));
            RunUntil(sim, () => sim.Units.Owner[Index(sim, w)] == Settlers, 30 * Tps, $"wolf {k} is won over");
        }
        Assert.Equal(4, sim.Monsters.BefriendMost(Settlers));
        Assert.False(sim.Monsters.CanBefriend(Settlers, Index(sim, wolves[4])));

        sim.SetFaction(Orcs, "orcs");
        Handling(sim, Orcs);
        Assert.Equal(6, sim.Monsters.BefriendMost(Orcs));
    }

    /// <summary>With automatic befriending on, an automatic worker goes to the calm beast near the town on its own.</summary>
    [Fact]
    public void AutomaticWorkersBefriendBeastsNearTheTown()
    {
        var sim = World();
        Handling(sim, Settlers);
        int boar = sim.SpawnUnit(Wild, "boar", 36, 44);
        int far = sim.SpawnUnit(Wild, "wolf", 110, 110);
        int worker = sim.SpawnUnit(Settlers, "worker", 16, 46);
        sim.Schedule(sim.Tick, new AutomateCommand(Settlers, new[] { worker }, true));
        sim.Run(MonsterSystem.AutoTicks + 1);
        Assert.Empty(sim.Monsters.Coaxings); // off from the start

        sim.Schedule(sim.Tick, new AutoBefriendCommand(Settlers, true));
        RunUntil(sim, () => sim.Units.Owner[Index(sim, boar)] == Settlers, 40 * Tps, "the boar is won over");
        sim.Run(2 * MonsterSystem.AutoTicks);
        Assert.Equal(Wild, sim.Units.Owner[Index(sim, far)]); // too far from the town
    }

    /// <summary>A Normal computer player with Beast handling sends a worker to win over a beast near its town.</summary>
    [Fact]
    public void ComputerPlayersBefriendBeasts()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(256, 32, 256, Ground));
        sim.SetFaction(0, "settlers");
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
