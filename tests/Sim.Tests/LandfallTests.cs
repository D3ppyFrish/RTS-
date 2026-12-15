using System.IO;
using System.Linq;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Issue #392: the Landfall start, every side but the natives coming ashore by ship to build its first camp.</summary>
public class LandfallTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4

    private static CommandLog Header(string?[]? factions = null) =>
        CommandLog.UsualStart(3, 256, 64, 256, landfall: true, factions: factions);

    private static int[] Own(Simulation sim, int player) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == player).ToArray();

    private static bool IsShip(Simulation sim, int i) => sim.Content.Units[sim.Units.Def[i]].IsBoat;

    private static StartArea StartOf(Simulation sim, int player) => sim.Map.Starts.First(s => s.Player == player);

    [Fact]
    public void Every_side_starts_aboard_ships_out_at_sea_with_its_town_hall_a_free_camp_holding_the_starting_goods()
    {
        var sim = Header().CreateSimulation();
        foreach (int p in new[] { 0, 1 })
        {
            var mine = Own(sim, p);
            var ships = mine.Where(i => IsShip(sim, i)).ToArray();
            var people = mine.Where(i => !IsShip(sim, i)).ToArray();
            Assert.Equal(Simulation.UsualStartUnits(sim.Content), people.Length);
            Assert.Equal((people.Length + 9) / 10, ships.Length);
            Assert.All(people, i => Assert.Contains(sim.Units.Aboard[i], ships.Select(s => sim.Units.Id[s])));
            Assert.All(ships, s => Assert.True(sim.Boats.Navigable(sim.Units.X[s].FloorToInt(), sim.Units.Z[s].FloorToInt())));

            var camp = sim.Landings.Camp(p);
            Assert.NotNull(camp);
            Assert.Equal(BuildingKind.TownHall, camp!.Def.Kind);
            Assert.Equal(BuildingState.Site, camp.State);
            Assert.All(camp.Due, d => Assert.Equal(0, d)); // nothing to carry out to it
            Assert.Null(sim.Economy.TownHall(p));
            // The starting goods wait in the camp: none to spend until it is up.
            Assert.Equal(EconomySystem.StartingGoods.First().Amount, camp.Stock[(int)EconomySystem.StartingGoods.First().Good]);
            Assert.Equal(0, sim.Economy.Stock(p, EconomySystem.StartingGoods.First().Good));
            Assert.True(sim.Match.InPlay(p));
        }
    }

    [Fact]
    public void The_ships_put_everyone_ashore_the_workers_build_the_camp_and_the_rest_walk_up_to_it()
    {
        var sim = Header().CreateSimulation();
        var start = StartOf(sim, 0);
        var people = Own(sim, 0).Where(i => !IsShip(sim, i)).Select(i => sim.Units.Id[i]).ToArray();
        sim.Run(20 * Tps);
        var u = sim.Units;
        Assert.All(people, id => Assert.Equal(0, u.Aboard[u.IndexOf(id)]));
        Assert.Equal(0, sim.Landings.PartyLeft);
        var camp = sim.Landings.Camp(0)!;
        Assert.True(camp.Work > 0, "the workers are building the camp");
        foreach (int id in people)
        {
            int i = u.IndexOf(id);
            if (sim.Content.Units[u.Def[i]].Role == UnitRole.Worker) Assert.Equal(UnitJob.Build, u.Job[i]);
        }

        sim.Run(60 * Tps);
        var hall = sim.Economy.TownHall(0);
        Assert.NotNull(hall);
        Assert.Same(camp, hall);
        Assert.Null(sim.Landings.Camp(0));
        var first = EconomySystem.StartingGoods.First();
        Assert.True(sim.Economy.Stock(0, first.Good) >= first.Amount - 50, "the starting goods can be spent once the camp is up");
        // The soldiers walked up from the beach to the start.
        foreach (int id in people)
        {
            int i = u.IndexOf(id);
            if (i < 0 || sim.Content.Units[u.Def[i]].Role == UnitRole.Worker) continue;
            int dx = u.X[i].FloorToInt() - start.X, dz = u.Z[i].FloorToInt() - start.Z;
            Assert.True(dx * dx + dz * dz <= 20 * 20, $"unit {id} stands {dx},{dz} from the start");
        }
    }

    [Fact]
    public void With_an_automated_start_the_workers_come_ashore_build_the_camp_and_it_gets_the_governor()
    {
        var sim = Header().CreateSimulation();
        foreach (var order in Rts.Sim.Automation.AutomationSystem.AutomatedStart(sim, 0)) sim.Schedule(sim.Tick, order);
        var camp = sim.Landings.Camp(0)!;
        sim.Run(90 * Tps);
        Assert.Equal(0, Enumerable.Range(0, sim.Units.Count).Count(i => sim.Units.Owner[i] == 0 && sim.Units.Aboard[i] != 0));
        Assert.Same(camp, sim.Economy.TownHall(0));
        Assert.Equal(GovernorFocus.Growth, camp.Governor);
    }

    [Fact]
    public void A_side_whose_camp_still_stands_is_in_and_one_whose_camp_is_gone_is_out()
    {
        var header = Header();
        var sim = new CommandLog
        {
            Seed = header.Seed, SizeX = header.SizeX, SizeY = header.SizeY, SizeZ = header.SizeZ, StartUnits = header.StartUnits,
            StartBuildings = true, Landfall = true, TestMode = true,
        }.CreateSimulation();
        sim.Run(5 * Tps);
        Assert.True(sim.Match.InPlay(0));
        Assert.True(sim.Match.InPlay(1));
        Assert.False(sim.Match.Over);

        var camp = sim.Landings.Camp(1)!;
        sim.Schedule(sim.Tick, new SandboxClearCommand(1, camp.X + camp.Def.SizeX / 2, camp.Z + camp.Def.SizeZ / 2, 1));
        sim.Step();
        sim.Step();
        Assert.False(sim.Match.InPlay(1));
        Assert.True(sim.Match.Over);
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void Natives_start_as_usual_with_their_town_hall_up_and_their_units_on_land()
    {
        var sim = Header(new string?[] { "kage", "orcs" }).CreateSimulation();
        Assert.True(sim.FactionOf(0).Native);
        Assert.False(sim.Landings.Lands(0));
        Assert.NotNull(sim.Economy.TownHall(0));
        Assert.Null(sim.Landings.Camp(0));
        var kage = Own(sim, 0);
        Assert.DoesNotContain(kage, i => IsShip(sim, i));
        Assert.All(kage, i => Assert.Equal(0, sim.Units.Aboard[i]));

        // The Orcs still come by sea.
        Assert.True(sim.Landings.Lands(1));
        Assert.NotNull(sim.Landings.Camp(1));
        Assert.Contains(Own(sim, 1), i => IsShip(sim, i));
    }

    [Fact]
    public void With_no_sea_near_the_start_the_units_stand_by_the_camp_as_usual()
    {
        var sim = TestWorlds.Sim(TestWorlds.Flat(96, 16, 96, Ground));
        sim.Landfall = true;
        sim.Map.Starts.Add(new StartArea(0, 30, Ground + 1, 48));
        sim.Map.Starts.Add(new StartArea(1, 66, Ground + 1, 48));
        sim.PlaceStartingBuildings();
        var ids = sim.SpawnStartingUnits(12);
        Assert.Equal(24, ids.Count);
        Assert.All(ids, id => Assert.Equal(0, sim.Units.Aboard[sim.Units.IndexOf(id)]));
        Assert.DoesNotContain(ids, id => IsShip(sim, sim.Units.IndexOf(id)));
        Assert.NotNull(sim.Landings.Camp(0));
        Assert.NotNull(sim.Landings.Camp(1));
        Assert.True(sim.Match.InPlay(0));
    }

    [Fact]
    public void Off_by_default_every_side_starts_with_its_town_hall_and_no_ships()
    {
        var sim = CommandLog.UsualStart(3, 256, 64, 256).CreateSimulation();
        Assert.False(sim.Landfall);
        foreach (int p in new[] { 0, 1 })
        {
            Assert.NotNull(sim.Economy.TownHall(p));
            Assert.DoesNotContain(Own(sim, p), i => IsShip(sim, i));
        }
    }

    [Fact]
    public void Landfall_is_kept_in_the_replay_and_plays_back_the_same()
    {
        var log = Header();
        var sim = log.CreateSimulation();
        sim.Recording = log;
        sim.Run(40 * Tps);
        var w = new StringWriter();
        log.Write(w);
        Assert.Contains("landfall 1", w.ToString());
        var again = CommandLog.Parse(w.ToString());
        Assert.True(again.Landfall);
        var replay = again.CreateSimulation();
        replay.Run(40 * Tps);
        Assert.Equal(sim.StateHash(), replay.StateHash());
        Assert.NotEqual(sim.StateHash(), CommandLog.UsualStart(3, 256, 64, 256).CreateSimulation().StateHash());
    }

    [Fact]
    public void Landfall_is_set_before_the_first_tick()
    {
        var sim = Header().CreateSimulation();
        sim.Step();
        Assert.Throws<System.InvalidOperationException>(() => sim.Landfall = false);
    }
}
