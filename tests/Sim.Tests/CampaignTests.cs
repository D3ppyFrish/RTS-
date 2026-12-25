using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;
using Rts.Sim.World;
using Xunit;

namespace Rts.Sim.Tests;

/// <summary>Story missions: the campaign's stages, forces, story and how each mission is won and lost.</summary>
public class CampaignTests
{
    private const int Tps = Simulation.TicksPerSecond;
    private const int Ground = 3; // flat test worlds: grass at 3, units stand at 4
    private const int Size = 200;

    /// <summary>A flat world with starts west and east, set up as the usual start for the mission.</summary>
    private static Simulation Flat(string mission, ContentDb? content = null)
    {
        var sim = new Simulation(new RegionMap(1, TestWorlds.Flat(Size, 16, Size, Ground)), content);
        sim.Map.Starts.Add(new StartArea(0, 50, Ground + 1, Size / 2));
        sim.Map.Starts.Add(new StartArea(1, Size - 50, Ground + 1, Size / 2));
        sim.Mission = sim.Content.Mission(mission) ?? throw new ArgumentException(mission);
        sim.PlaceStartingBuildings();
        sim.SpawnStartingUnits(Simulation.UsualStartUnits(sim.Content));
        return sim;
    }

    private static IEnumerable<int> Own(Simulation sim, int p, Func<UnitDef, bool> which) =>
        Enumerable.Range(0, sim.Units.Count).Where(i => sim.Units.Owner[i] == p && which(sim.Content.Units[sim.Units.Def[i]])).Select(i => sim.Units.Id[i]);

    private static bool IsSoldier(UnitDef d) => d.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat);

    private static void Raze(Simulation sim, Building b)
    {
        foreach (var t in b.Def.Blocks)
            sim.Schedule(sim.Tick, new DigCommand(b.Owner, b.X + t.X, b.Y + t.Y, b.Z + t.Z));
    }

    private static void KillForces(Simulation sim)
    {
        foreach (var f in sim.Campaign.Forces)
            foreach (int id in f.Monsters.ToArray())
                sim.Units.Remove(id);
    }

    private static void Teleport(Simulation sim, int id, int x, int z)
    {
        int i = sim.Units.IndexOf(id);
        sim.Units.X[i] = Fix64.FromInt(x) + Fix64.Half;
        sim.Units.Z[i] = Fix64.FromInt(z) + Fix64.Half;
        sim.Units.Y[i] = Walk.GroundLevel(sim.World, x, z);
    }

    /// <summary>Runs the match until the mission is over or <paramref name="seconds"/> pass, calling <paramref name="each"/> once a second.</summary>
    private static void Play(Simulation sim, int seconds, Action? each = null, Func<bool>? until = null)
    {
        long end = sim.Tick + (long)seconds * Tps;
        while (sim.Tick < end && !sim.Campaign.Over && !sim.Match.Over && !(until?.Invoke() ?? false))
        {
            if (sim.Tick % Tps == 0) each?.Invoke();
            sim.Step();
        }
    }

    /// <summary>A player who sends every soldier at the nearest monster of the mission's forces out now.</summary>
    private static void Defend(Simulation sim)
    {
        if (sim.Tick % (3 * Tps) != 0) return;
        var u = sim.Units;
        var hall = sim.Economy.TownHall(0);
        int best = -1;
        long bestD = long.MaxValue;
        foreach (var f in sim.Campaign.Forces)
            foreach (int id in f.Monsters)
            {
                int i = u.IndexOf(id);
                if (i < 0) continue;
                long d = hall == null ? 0 : (long)(u.X[i].FloorToInt() - hall.X) * (u.X[i].FloorToInt() - hall.X) + (long)(u.Z[i].FloorToInt() - hall.Z) * (u.Z[i].FloorToInt() - hall.Z);
                if (d < bestD) (bestD, best) = (d, i);
            }
        if (best < 0) return;
        var soldiers = Own(sim, 0, IsSoldier).ToArray();
        if (soldiers.Length > 0) sim.Schedule(sim.Tick, new AttackMoveCommand(0, soldiers, u.X[best].FloorToInt(), u.Z[best].FloorToInt()));
    }

    [Fact]
    public void The_campaign_has_five_missions_in_order_each_with_stages_and_a_story()
    {
        var missions = ContentDb.Default.Missions.Where(m => m.Campaign == "The Ashmane War").ToList();
        Assert.Equal(new[] { "ashes_on_the_shore", "the_long_road", "the_greywater_ford", "the_warlords_due", "firstblood" }, missions.Select(m => m.Id));
        Assert.All(missions, m =>
        {
            Assert.NotEmpty(m.Stages);
            Assert.NotEmpty(m.Victory);
            Assert.NotEmpty(m.Stages[0].Lines);
            Assert.Equal("settlers", m.Faction.Id);
            Assert.NotNull(m.Hero);
            Assert.All(m.Stages, s => Assert.False(string.IsNullOrEmpty(s.Text)));
        });
        var last = missions[^1];
        Assert.Equal("orcs", last.Rival!.Id);
        Assert.Equal("korrak", last.RivalLeader!.Id);
        Assert.Equal(MissionGoal.Conquer, last.Stages[^1].Goal);
    }

    [Fact]
    public void A_mission_sets_up_its_factions_and_match_rules_and_gives_its_units_and_hero()
    {
        var sim = Flat("the_greywater_ford");
        Assert.True(sim.Fog);
        Assert.Equal(new[] { 0 }, sim.Match.Players); // played alone: the east start stays empty
        Assert.Null(sim.Economy.TownHall(1));
        int before = Own(sim, 0, IsSoldier).Count();
        int wood = sim.Economy.TownHall(0)!.Stock[(int)Good.Wood];
        sim.Step();
        var c = sim.Campaign;
        Assert.Equal(0, c.Stage);
        Assert.Equal(before + 19, Own(sim, 0, IsSoldier).Count()); // an archmage, 6 knights, 6 longbows, 4 battle mages, 2 healers
        Assert.Equal("archmage", sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(c.Hero)]].Id);
        Assert.Equal(wood + 300, sim.Economy.TownHall(0)!.Stock[(int)Good.Wood]);
        Assert.Equal(3, c.Forces.Count);
        Assert.All(c.Forces, f => Assert.False(f.Came));
        Assert.All(c.Forces, f => Assert.True(f.X > 50)); // east, north-east, south-east of the west start
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionStage && e.Def == 0);
        Assert.Equal(2, sim.Events.All.Count(e => e.Kind == GameEventKind.MissionLine && e.Def == 0));

        var war = Flat("firstblood");
        Assert.Equal(new[] { 0, 1 }, war.Match.Players);
        Assert.Equal("orcs", war.FactionOf(1).Id);
        Assert.Equal("settlers", war.FactionOf(0).Id);
    }

    [Fact]
    public void Ashes_on_the_shore_is_won_by_building_the_camp_and_a_barracks_and_driving_off_the_bandits()
    {
        var sim = Flat("ashes_on_the_shore");
        Assert.True(sim.Landfall);
        var camp = sim.Landings.Camp(0)!;
        var workers = Own(sim, 0, d => d.Role == UnitRole.Worker).ToArray();
        sim.Schedule(0, new WorkCommand(0, workers, camp.Id));
        Play(sim, 120, until: () => sim.Campaign.Stage == 1);
        Assert.NotNull(sim.Economy.TownHall(0));
        Assert.Equal(1, sim.Campaign.Stage);
        // The barracks, south of the hall.
        sim.Schedule(sim.Tick, new BuildCommand(0, workers, "barracks", 46, 112));
        Play(sim, 200, until: () => sim.Campaign.Stage == 2);
        Assert.Equal(2, sim.Campaign.Stage);
        Assert.Contains(sim.Buildings.All, b => b.Owner == 0 && b.Active && b.Def.Kind == BuildingKind.Barracks);
        // The bandits come out of the east 20 seconds on, for the hall, and the soldiers drive them off.
        Play(sim, 21, until: () => sim.Campaign.Forces.Any(f => f.Came));
        var force = Assert.Single(sim.Campaign.Forces, f => f.Stage == 2);
        Assert.True(force.Came);
        Assert.Equal(7, force.Monsters.Count);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionForce && e.Def == 2 && e.Detail == 7);
        int gold = sim.Economy.TownHall(0)!.Stock[(int)Good.Gold];
        Play(sim, 240, () => Defend(sim));
        Assert.True(sim.Campaign.Won);
        Assert.False(sim.Campaign.Lost);
        Assert.True(sim.Match.Over);
        Assert.Equal(0, sim.Match.Winner);
        Assert.Equal(gold + 100, sim.Economy.TownHall(0)!.Stock[(int)Good.Gold]);
        Assert.Equal(2, sim.Events.All.Count(e => e.Kind == GameEventKind.MissionLine && e.Def == -1));
    }

    [Fact]
    public void A_mission_is_lost_when_the_town_falls()
    {
        var sim = Flat("the_greywater_ford");
        sim.Step();
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 10);
        Assert.True(sim.Campaign.Lost);
        Assert.Equal(MissionLoss.TownFell, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
        Assert.Equal(-1, sim.Match.Winner);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionLost && e.Def == (int)MissionLoss.TownFell);
    }

    [Fact]
    public void Surrendering_loses_the_mission()
    {
        var sim = Flat("the_greywater_ford");
        sim.Run(5);
        sim.Schedule(sim.Tick, new SurrenderCommand(0));
        Play(sim, 3);
        Assert.True(sim.Campaign.Lost);
        Assert.Equal(MissionLoss.GaveUp, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void The_long_road_is_won_by_bringing_the_marshal_to_the_waystone_through_the_ambush_and_home_again()
    {
        var sim = Flat("the_long_road");
        sim.Step();
        var c = sim.Campaign;
        int hero = c.Hero;
        Assert.Equal("marshal", sim.Content.Units[sim.Units.Def[sim.Units.IndexOf(hero)]].Id);
        Assert.True(c.PlaceX > c.StartX && c.PlaceZ < c.StartZ); // north-east
        var ambush = Assert.Single(c.Forces);
        Assert.False(ambush.Came);
        Play(sim, 30);
        Assert.False(ambush.Came); // lying in wait until the marshal comes near
        // The marshal and every soldier march on the waystone; the bandits spring out as he passes and go for him.
        var soldiers = Own(sim, 0, IsSoldier).ToArray();
        Play(sim, 400, () =>
        {
            if (sim.Tick % (3 * Tps) != 0) return;
            if (c.Stage == 0 && ambush.Came && ambush.Monsters.Count > 0) Defend(sim);
            else if (c.Stage == 0) sim.Schedule(sim.Tick, new AttackMoveCommand(0, soldiers, c.PlaceX, c.PlaceZ));
        });
        Assert.True(ambush.Came);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionForce && e.Def == 0);
        Assert.Equal(1, c.Stage);
        Assert.Equal((c.StartX, c.StartZ), (c.PlaceX, c.PlaceZ)); // home
        // Wolves on the trail; home again, fighting them off.
        Play(sim, 600, () =>
        {
            if (sim.Tick % (3 * Tps) != 0) return;
            var wolves = c.Forces.Where(f => f.Stage == 1 && f.Came).SelectMany(f => f.Monsters).ToList();
            if (wolves.Count > 0) Defend(sim);
            else sim.Schedule(sim.Tick, new MoveCommand(0, Own(sim, 0, IsSoldier).ToArray(), c.PlaceX, c.PlaceZ));
        });
        Assert.True(c.Won);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void The_long_road_is_lost_when_the_marshal_falls()
    {
        var sim = Flat("the_long_road");
        sim.Step();
        sim.Units.Remove(sim.Campaign.Hero);
        Play(sim, 3);
        Assert.Equal(MissionLoss.HeroFell, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void An_ambush_waits_until_the_hero_comes_near_and_then_goes_for_him()
    {
        var sim = Flat("the_long_road");
        sim.Step();
        var c = sim.Campaign;
        var ambush = c.Forces[0];
        Teleport(sim, c.Hero, ambush.X + 12, ambush.Z);
        Play(sim, 2);
        Assert.True(ambush.Came);
        Assert.Equal(8, ambush.Monsters.Count);
        Play(sim, 2);
        var u = sim.Units;
        Assert.Contains(ambush.Monsters, id => u.Order[u.IndexOf(id)] != UnitOrder.Idle || u.Target[u.IndexOf(id)] == c.Hero);
    }

    [Fact]
    public void The_greywater_ford_is_won_by_holding_out_and_bringing_down_the_stone_giant()
    {
        var sim = Flat("the_greywater_ford");
        var c = sim.Campaign;
        // Three waves, beaten by the soldiers as they come.
        Play(sim, 340, () => Defend(sim));
        Assert.False(c.Lost);
        Assert.Equal(1, c.Stage);
        Assert.All(c.Forces.Where(f => f.Stage == 0), f => Assert.True(f.Came));
        // The giant and its crawlers, fought by the army the mission gives and what the start has.
        Play(sim, 600, () => Defend(sim));
        Assert.True(c.Won, $"stage {c.Stage}, lost {c.Loss}, giant's force left {c.Forces.Where(f => f.Stage == 1).Sum(f => f.Monsters.Count)}");
    }

    [Fact]
    public void A_hold_stage_is_done_when_its_time_is_up_and_a_defeat_stage_when_its_forces_are_beaten()
    {
        var sim = Flat("the_greywater_ford");
        var c = sim.Campaign;
        Play(sim, 100, () => KillForces(sim));
        Assert.Equal(0, c.Stage);
        Assert.InRange(c.TicksLeft, 229 * Tps, 231 * Tps);
        Play(sim, 240, () => KillForces(sim), until: () => c.Stage == 1);
        Assert.Equal(1, c.Stage);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionStageDone && e.Def == 0);
        Play(sim, 16);
        var giant = Assert.Single(c.Forces, f => f.Stage == 1);
        Assert.True(giant.Came);
        Assert.Equal((7, 7), (c.Progress().Need, giant.Monsters.Count));
        KillForces(sim);
        Play(sim, 2);
        Assert.True(c.Won);
    }

    [Fact]
    public void The_warlords_due_is_won_by_knocking_down_his_camp_and_then_killing_him()
    {
        var sim = CommandLog.UsualStart(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize,
            mission: "the_warlords_due").CreateSimulation();
        sim.Run(3 * Tps);
        var c = sim.Campaign;
        var lair = c.Warlord()!;
        Assert.Equal(0, c.Stage);
        Assert.Equal((lair.X, lair.Z), c.Mark());
        var camp = sim.Monsters.TotemOf(lair)!;
        Raze(sim, camp);
        Play(sim, 5);
        Assert.Equal(1, c.Stage);
        Assert.Contains(sim.Events.All, e => e.Kind == GameEventKind.MissionLine && e.Def == 0 && e.Detail == 1);
        Assert.NotEqual("The warlord", c.Speaker(sim.Content.Missions[3].Stages[0].Lines[1])); // the chief by name
        int warlord = lair.Pack[0];
        Assert.True(sim.Monsters.IsWarlord(sim.Units.IndexOf(warlord)));
        sim.Units.Remove(warlord);
        Play(sim, 3);
        Assert.True(c.Won);
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void The_warlord_of_the_warlords_due_waits_at_his_camp_with_his_whole_warband()
    {
        // Played for real, the starting army walked over and killed him and his usual three in a minute, losing a few.
        var sim = CommandLog.UsualStart(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize,
            mission: "the_warlords_due").CreateSimulation();
        sim.Run(3 * Tps);
        var lair = sim.Campaign.Warlord()!;
        var def = sim.Content.Missions[3];
        Assert.Equal(15, def.Warband);
        Assert.Equal(def.Warband, lair.Band.Count);
        foreach (int id in lair.Band)
        {
            int i = sim.Units.IndexOf(id);
            int dx = sim.Units.X[i].FloorToInt() - lair.X, dz = sim.Units.Z[i].FloorToInt() - lair.Z;
            Assert.True(dx * dx + dz * dz <= 20 * 20, $"a recruit at {dx},{dz} from the camp");
        }
        sim.Run(60 * Tps);
        Assert.Equal(def.Warband, lair.Band.Count); // given once: no more join while it is full
        Assert.Equal(WarlordState.Mustering, lair.Warlord);
    }

    [Fact]
    public void Without_a_mission_the_warlord_starts_with_his_usual_few()
    {
        var sim = CommandLog.UsualStart(1234, RegionGenerator.DefaultSize, RegionGenerator.DefaultHeight, RegionGenerator.DefaultSize).CreateSimulation();
        sim.Run(3 * Tps);
        var lair = Assert.Single(sim.Monsters.Warlords);
        Assert.True(lair.Band.Count <= lair.Monster.Lair!.Warlord!.Band);
    }

    [Fact]
    public void Firstblood_is_won_by_beating_the_marauders_and_bringing_down_the_rivals_town()
    {
        var sim = Flat("firstblood");
        var c = sim.Campaign;
        Play(sim, 245);
        var force = Assert.Single(c.Forces);
        Assert.True(force.Came);
        Play(sim, 300, () => Defend(sim));
        Assert.Equal(1, c.Stage);
        Assert.False(c.Won);
        Raze(sim, sim.Economy.TownHall(1)!);
        Play(sim, 5);
        Assert.True(sim.Match.Over);
        Assert.True(c.Won);
        Assert.Equal(0, sim.Match.Winner);
    }

    [Fact]
    public void Firstblood_is_lost_when_the_rival_takes_the_town()
    {
        var sim = Flat("firstblood");
        sim.Step();
        Raze(sim, sim.Economy.TownHall(0)!);
        Play(sim, 5);
        Assert.True(sim.Match.Over);
        Assert.Equal(1, sim.Match.Winner);
        Assert.True(sim.Campaign.Lost);
        Assert.Equal(MissionLoss.TownFell, sim.Campaign.Loss);
    }

    private static ContentDb With(string missions)
    {
        var files = ContentTests.Files();
        files["missions.json"] = missions;
        return ContentLoader.Load(files);
    }

    [Fact]
    public void A_stage_past_its_limit_loses_the_mission_and_an_army_stage_counts_soldiers()
    {
        var content = With("""
            [ { "id": "drill", "name": "Drill", "faction": "settlers", "units": { "marshal": 1 }, "hero": "marshal",
                "stages": [ { "goal": "army", "count": 2, "text": "Have two soldiers" },
                            { "goal": "army", "count": 150, "limit": 30, "text": "Have far too many" } ] } ]
            """);
        var sim = Flat("drill", content);
        Play(sim, 3);
        Assert.Equal(1, sim.Campaign.Stage);
        Play(sim, 40);
        Assert.Equal(MissionLoss.TimeRanOut, sim.Campaign.Loss);
        Assert.True(sim.Match.Over);
    }

    [Fact]
    public void Missions_in_the_data_are_checked()
    {
        var e = Assert.Throws<ContentException>(() => With("""
            [ { "id": "bad", "name": "Bad", "faction": "nobody", "rival": "orcs", "rivalLeader": "noone",
                "stages": [ { "goal": "defeat", "text": "Nothing to defeat" },
                            { "goal": "reach", "bearing": "up", "distance": 50, "text": "Somewhere" },
                            { "goal": "build", "building": "castle_in_the_air", "text": "Build it" },
                            { "goal": "hold", "seconds": 60, "text": "Wait", "forces": [ { "units": { "spearman": 2 }, "bearing": "east", "distance": 30 } ] } ] } ]
            """));
        string all = string.Join("\n", e.Errors);
        Assert.Contains("\"faction\" is \"nobody\"", all);
        Assert.Contains("\"rivalLeader\" is \"noone\"", all);
        Assert.Contains("a \"defeat\" stage needs \"forces\"", all);
        Assert.Contains("\"bearing\" is \"up\"", all);
        Assert.Contains("castle_in_the_air", all);
        Assert.Contains("not a wild monster", all);
        Assert.Contains("needs a \"hero\"", all);
    }

    [Fact]
    public void A_mission_is_kept_in_the_replay_and_plays_back_the_same()
    {
        var log = CommandLog.UsualStart(3, 256, 64, 256, mission: "the_greywater_ford");
        var sim = log.CreateSimulation();
        Assert.Equal("the_greywater_ford", sim.Mission!.Id);
        sim.Recording = log;
        sim.Run(80 * Tps);
        log.Ticks = sim.Tick;
        Assert.True(sim.Campaign.Forces[0].Came);
        var text = new StringWriter();
        log.Write(text);
        Assert.Contains("mission the_greywater_ford", text.ToString());
        var again = CommandLog.Read(new StringReader(text.ToString())).CreateSimulation();
        Assert.Equal("the_greywater_ford", again.Mission!.Id);
        again.Run(80 * Tps);
        Assert.Equal(sim.StateHash(), again.StateHash());
    }
}
