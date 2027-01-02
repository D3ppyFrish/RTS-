using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Linq;
using Rts.Sim.Automation;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Replay;

/// <summary>One command scheduled on one tick.</summary>
public readonly record struct LoggedCommand(long Tick, Command Command);

/// <summary>
/// Everything needed to reproduce a match: seed, world size, length and every command in order.
/// Because the simulation is deterministic, a command log is also a replay.
///
/// Text format, one entry per line (lines starting with # are comments):
/// <code>
/// rts-log 1
/// seed 1234
/// world 512 64 512
/// content 3f2a9c0d81e4b7a6    (optional: hash of the game data it was played with)
/// map river_fork 9a0c11e2d3f4a5b6 (optional: a handmade map from the maps folder and its hash, issue #389)
/// ticks 12000
/// start-units 100
/// 40 dig 0 10 12 30
/// 41 place 1 10 13 30 Stone
/// 42 move 0 200 260 1,2,3
/// 42 move 0 200 260 4,5 17      (optional last field: the level to stand at, e.g. inside a tunnel)
/// 43 stop 1 101,102
/// 44 gather 0 30 12 41 1,2          (dig, chop or pick block (30, 12, 41))
/// 45 build 0 house 60 70 3,4        (place a house with its corner at column (60, 70); units 3 and 4 build it)
/// 46 work 0 7 5,6                   (work at building 7: build, farm, supply a smelter, unload, or start a plan)
/// 46 plan 0 house 60 70             (plan a house with its corner at column (60, 70), not yet paid for)
/// 46 unplan 0 7                     (remove plan 7)
/// 47 blueprint 0 60 70 1 0 4,9 Walled~gate watchtower:0:0,barrier:3:1   (lay a blueprint, its middle on (60, 70),
///                                   turned once, hall 0 (a governor's town hall, else 0), for workers 4 and 9 ("-" for
///                                   none); the name with ~ for its spaces)
/// 48 unblueprint 0 3                (remove blueprint 3's plans)
/// 49 governor-blueprints 0 Cottage~row house:0:0,house:5:0   (the blueprints player 0's governors build, a name and
///                                   pieces for each; "-" for none)
/// 47 capture 1 2 101,102            (or burn: raid building 2)
/// 48 road 0 10 10 30 10
/// 49 train 0 1 worker               (queue a worker at building 1)
/// 50 research 0 farming
/// 51 attack 0 57 1,2,3               (attack unit 57)
/// 52 attack-building 0 4 1,2,3      (attack building 4)
/// 53 attack-move 0 200 260 1,2,3    (optional last field: the level, as for move)
/// 53 queue 0 move 200 260 1,2,3   (Shift: queued after their other orders; move or attack-move X Z, optional level;
///                                   attack T or attack-building B)
/// 54 tunnel 0 30 9 41 8,9           (sappers dig a tunnel to column (30, 41), feet at level 9)
/// 55 automate 0 on 5,6              (workers 5 and 6 find their own jobs; off: they wait for orders)
/// 56 automate-all 0 on              (all of player 0's workers, and those trained later)
/// 57 repeat 0 1 on                  (building 1 repeats its training)
/// 57 governor 0 1 army             (a governor runs town hall 1 for an army; none, growth, army or defence;
///                                   a last field, zones, off or on, gives its mode: on if there is none)
/// 57 zone 0 farms 10 10 20 14       (player 0 paints a farms zone; homes, farms, industry, military, wall, keep-clear or none)
/// 58 stance 0 hold 1,2,3            (hold, aggressive or retreat)
/// 58 army 0 0 1,2,3                 (units 1, 2 and 3 form a new army; an army's id adds them to it, -1 takes them out)
/// 58 army-goal 0 1 attack-town 90 40 (army 1 attacks the town at 90,40; none, attack-town, hold, guard-road (two ends:
///                                   army-goal 0 1 guard-road 10 10 40 10) or raid-caravans)
/// 58 army-setup 0 1 formation hold 30 (army 1 marches in formation (or loose), holds its ground, falls back at 30%)
/// 58 army-call 0 1 charge           (a battle call to army 1: charge, retreat or abilities)
/// 58 army-rally 0 4 1               (building 4's trained units join army 1; 0: none)
/// 58 army-strength 0 1 on          (army 1 is kept up to strength: its rallied buildings train its losses again; off: not)
/// 58 army-sense 0 1 off            (army 1 stops reading the battle: it fights on whatever the odds; on: falls back to regroup)
/// 59 shieldwall 0 on 1,2,3          (a shield wall raised; off: lowered)
/// 59 molt 0 1,2,3                    (badly hurt units molt)
/// 59 charge 1 7                     (player 1's war drummer 7 beats the charge)
/// 59 bell 0 1                       (player 0's town hall 1 rings its watch bell)
/// 59 pen 1 12 7,8                   (player 1's beasts 7 and 8 go into beast pen 12)
/// 59 stampede 1 12 40 50 60 50      (player 1 looses beast pen 12's beasts along the line from 40,50 to 60,50)
/// 59 unpen 1 12                     (player 1 lets beast pen 12's beasts out)
/// 59 fell 0 40 52 1 0 7             (unit 7 fells the tree at 40,52 to fall towards +x)
/// 59 prospect 0 40 52 8             (unit 8 sounds the ground at 40,52)
/// 59 evolve 0 knight 1,2            (units 1 and 2 take the form "knight", if they can)
/// 60 auto-evolve 0 spearman knight  (player 0's spearmen become knights on their own; off: the player picks)
/// 60 learn-skill 0 7 marshal_sweep  (player 0's hero, unit 7, learns the skill "marshal_sweep")
/// 60 auto-skills 0 on               (the game picks player 0's heroes' skills from now on; off: the player picks)
/// 61 tame 1 ride 90,91              (player 1's beaten monsters 90 and 91 are ridden; recruit: they join the army)
/// 62 den 1 2 5,6                   (player 1 uses cleared den 2, with units 5 and 6 near it)
/// 63 trade 0 1 7,8                  (caravans 7 and 8 trade with town 1)
/// 64 market 0 12 7,8                 (caravans 7 and 8 trade at a deal partner's town hall, building 12)
/// 64 hire 0 1 goblin_slinger        (player 0, who holds town 1, hires a goblin slinger there)
/// 65 surrender 1                    (player 1 gives up the match)
/// 66 prisoner 0 Ransom 12,13         (player 0's choice for prisoners 12 and 13: Ransom, Work, WinOver or Release)
/// </code>
/// Test mode's commands (carried out only with "test-mode 1", see <see cref="Simulation.TestMode"/>):
/// <code>
/// 70 sandbox-unit 0 7 wolf 120 80 3       (player 0 puts 3 wolves of the wild player at column (120, 80))
/// 71 sandbox-building 0 1 barracks 90 60  (a finished barracks of player 1's with its corner at (90, 60))
/// 72 sandbox-tree 0 Pine 100 70
/// 73 sandbox-blocks 0 Water 10 20 10 14 22 14   (fill a box; Air clears it)
/// 74 sandbox-lair 0 wolf 150 150
/// 75 sandbox-blood 0 100 100 3 120        (radius 3, 120 on each column)
/// 76 sandbox-weather 0 Storm 2            (a storm for two hours)
/// 77 sandbox-time 0 1260                  (the clock jumps to 21:00)
/// 78 sandbox-goods 0 0 500                (500 more of every good for player 0)
/// 79 sandbox-tech 0 0 all                 (every tech, or one by id)
/// 80 sandbox-cheat 0 0 Invulnerable on    (InstantBuild, InstantTrain, InstantResearch or Invulnerable)
/// 81 sandbox-units 0 Heal 5,6             (Heal, Kill, Remove, Bleed, Veteran or Wound)
/// 82 sandbox-clear 0 100 100 4            (remove the units and buildings within 4 columns)
/// </code>
/// "start-units" (optional, default 0) spawns that many units per start area before the first tick,
/// "start-buildings 1" (optional) first places each player's town hall with the starting goods,
/// "start-lairs 1" (optional) then puts a monster lair on the way from each start to the map centre, and
/// "start-cities 1" (optional) then places a town for each city-state, and "fog 1" (optional) plays it with
/// fog of war (see <see cref="Simulation.Fog"/>), and "daynight 1" (optional) with day, night and weather
/// (see <see cref="Simulation.DayNight"/>), starting at minute M of the day with "daystart M" (optional, 480 if not given), and
/// "test-mode 1" (optional) in test mode, "dominion 1" (optional) with dominion, the ancient sites' win (see
/// <see cref="Simulation.Dominion"/>), "landfall 1" (optional) with the Landfall start (see <see cref="Simulation.Landfall"/>), "events 1" (optional) with world events (see <see cref="Simulation.WorldEvents"/>), "no-combos 1" (optional) without combo moves (see <see cref="Rts.Sim.Units.CombatSystem.Teamwork"/>), "survival P" (optional) with player P holding out in Survival (see <see cref="Simulation.Survival"/>), "mission ID" (optional) played as that story mission (see <see cref="Simulation.Mission"/>), "conquest BATTLE" (optional) played as that conquest battle (see <see cref="Simulation.ConquestBattle"/>, <see cref="Rts.Sim.World.ConquestBattle.Encode"/>), and "trees N" for trees N times the first size (optional, 1 if not
/// given, see <see cref="VoxelWorld.TreeScale"/>), and "faction P id" (optional, one line a player) has player P play the
/// faction with that id (see <see cref="Simulation.SetFaction(int, string)"/>; players without one play the factions in data
/// order), and "players N" (optional, 2 if not given) generates the map with a start for each of N players, a free-for-all
/// (see <see cref="Rts.Sim.World.RegionGenerator.MaxStarts"/>). A log with a "content" line only replays with the same data
/// (see <see cref="ContentDb.Hash"/>). A saved game (issue #379) is a log cut where it was saved, with "you P" (the player at
/// the keyboard), "computer P level" (one line a computer player) and "hash H" (the state hash at "ticks"), which a replay
/// leaves out and plays back without (see <see cref="MatchResume"/>).
/// </summary>
public sealed class CommandLog
{
    public const int FormatVersion = 1;

    public ulong Seed { get; init; }
    public int SizeX { get; init; }
    public int SizeY { get; init; }
    public int SizeZ { get; init; }
    public long Ticks { get; set; }
    /// <summary>Units each player starts with (see <see cref="Simulation.SpawnStartingUnits"/>).</summary>
    public int StartUnits { get; init; }
    /// <summary>Each player starts with a town hall (see <see cref="Simulation.PlaceStartingBuildings"/>).</summary>
    public bool StartBuildings { get; init; }
    /// <summary>The match has a monster lair for each start area (see <see cref="Simulation.SpawnLairs"/>).</summary>
    public bool StartLairs { get; init; }
    /// <summary>The match has a town for each city-state (see <see cref="Simulation.SpawnCities"/>).</summary>
    public bool StartCities { get; init; }
    /// <summary>The match is played with fog of war (see <see cref="Simulation.Fog"/>).</summary>
    public bool Fog { get; init; }
    /// <summary>The match is played with day, night and weather (see <see cref="Simulation.DayNight"/>).</summary>
    public bool DayNight { get; init; }
    /// <summary>The minute of the day the match starts at (see <see cref="Simulation.DayStart"/>).</summary>
    public int DayStart { get; init; } = Conditions.StartMinute;
    /// <summary>The match is played in test mode (see <see cref="Simulation.TestMode"/>).</summary>
    public bool TestMode { get; init; }
    /// <summary>The match is played with dominion, the ancient sites' win (see <see cref="Simulation.Dominion"/>).</summary>
    public bool Dominion { get; init; }
    /// <summary>The match is played with the Awakening, the dark power waking late on (see <see cref="Simulation.Awakening"/>).</summary>
    public bool Awakening { get; init; }
    /// <summary>The match is played with the Landfall start, every side but the natives coming ashore by ship (see <see cref="Simulation.Landfall"/>).</summary>
    public bool Landfall { get; init; }
    /// <summary>The match is played with world events ("events 1" in the log; see <see cref="Simulation.WorldEvents"/>).</summary>
    public bool WorldEvents { get; init; }
    /// <summary>The match is played without combo moves ("no-combos 1" in the log; see <see cref="Rts.Sim.Units.CombatSystem.Teamwork"/>).</summary>
    public bool NoCombos { get; init; }
    /// <summary>The player holding out in Survival, or -1 for the usual match (see <see cref="Simulation.Survival"/>).</summary>
    public int Survival { get; init; } = -1;
    /// <summary>The story mission played ("mission ID" in the log), or null (see <see cref="Simulation.Mission"/>).</summary>
    public string? Mission { get; init; }
    /// <summary>The conquest battle played ("conquest BATTLE" in the log, <see cref="Rts.Sim.World.ConquestBattle.Encode"/>), or null.</summary>
    public string? Conquest { get; init; }
    /// <summary>
    /// How big the map's trees grow (see <see cref="VoxelWorld.TreeScale"/>): "trees N" in the log, and 1, the
    /// first trees, for logs recorded before trees grew bigger.
    /// </summary>
    public int TreeScale { get; init; } = 1;
    /// <summary>
    /// The faction each player plays, by player ("faction P id" in the log): null, or a null entry, for the faction
    /// in data order (see <see cref="Simulation.FactionOf"/>).
    /// </summary>
    public IReadOnlyList<string?>? Factions { get; init; }

    /// <summary>
    /// Each player's team, by player id ("teams T0 T1 ..." in the log), or null for a free-for-all (see
    /// <see cref="AllianceSystem.SetTeam"/>); players on one team are allies.
    /// </summary>
    public IReadOnlyList<int>? Teams { get; init; }
    /// <summary>
    /// How many players the map has starts for ("players N" in the log, 2 if not given): each start's player is in the
    /// match once given a town hall (see <see cref="Simulation.PlaceStartingBuildings"/>).
    /// </summary>
    public int Players { get; init; } = 2;
    /// <summary>Hash of the game data the match was played with, if recorded.</summary>
    public ulong? ContentHash { get; init; }
    /// <summary>
    /// A saved game's player at the keyboard ("you P" in the log, issue #379): null in a replay or a scenario, which
    /// say nothing of who played.
    /// </summary>
    public int? You { get; set; }
    /// <summary>
    /// A saved game's computer players, the level each plays at and its leader's id (null for none), in player order
    /// ("computer P level [leader]" in the log, issue #379): resuming the match puts them back (see <see cref="MatchResume"/>).
    /// </summary>
    public List<(int Player, AI.AiLevel Level, string? Leader)> Computers { get; } = new();
    /// <summary>
    /// A saved game's state hash at <see cref="Ticks"/> ("hash H" in the log, issue #379): resuming checks that playing
    /// the log back reaches the same state (see <see cref="MatchResume.Matches"/>).
    /// </summary>
    public ulong? StateHash { get; set; }
    public List<LoggedCommand> Commands { get; } = new();

    /// <summary>
    /// A handmade map the match is played on ("map NAME HASH" in the log, issue #389), by its name in the maps folder,
    /// in place of the map generated from <see cref="Seed"/>; null on a generated map. <see cref="MapHash"/> is the
    /// map's <see cref="Rts.Sim.World.RegionMap.ComputeHash"/> before the match, so a map changed since is noticed.
    /// </summary>
    public string? MapName { get; init; }
    /// <summary>The handmade map's hash (see <see cref="MapName"/>).</summary>
    public ulong MapHash { get; init; }

    /// <summary>
    /// Where handmade maps come from (see <see cref="MapName"/>): the map with a name, freshly loaded, or null if there is
    /// none. The game sets it to its maps folder; with none set, a log on a handmade map cannot be played back.
    /// </summary>
    public static Func<string, Rts.Sim.World.RegionMap?>? MapLoader { get; set; }

    /// <summary>True for a name a handmade map can have in a log: 1 to 64 letters, digits, '-' and '_'.</summary>
    public static bool IsMapName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 64 && name.All(c => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_');

    /// <summary>
    /// The handmade map this log is played on, freshly loaded (see <see cref="MapLoader"/>), or null on a generated map.
    /// Throws if it cannot be found or has changed since the match was played.
    /// </summary>
    public Rts.Sim.World.RegionMap? LoadMap()
    {
        if (MapName == null) return null;
        var map = (MapLoader ?? throw new InvalidOperationException($"This match was played on the map {MapName}, and no maps can be loaded here"))(MapName)
            ?? throw new InvalidOperationException($"This match was played on the map {MapName}, which is not in the maps folder");
        if (map.ComputeHash() != MapHash)
            throw new InvalidOperationException($"This match was played on the map {MapName}, which has been changed since");
        return map;
    }

    /// <summary>
    /// The header for a match from the usual start (see <see cref="Simulation.SetUpUsualStart"/>) on a
    /// generated map, with the game's own data unless given other content. Add the commands as the match is
    /// played (see <see cref="Simulation.Recording"/>).
    /// </summary>
    public static CommandLog UsualStart(ulong seed, int sizeX, int sizeY, int sizeZ, ContentDb? content = null, bool fog = false, bool dayNight = false,
        int dayStart = Conditions.StartMinute, bool testMode = false, int treeScale = Rts.Sim.World.RegionGenerator.DefaultTreeScale,
        bool dominion = false, bool awakening = false, IReadOnlyList<string?>? factions = null, int players = 2,
        string? mapName = null, ulong mapHash = 0, bool landfall = false, int survival = -1, string? mission = null, bool worldEvents = false, string? conquest = null,
        IReadOnlyList<int>? teams = null, bool noCombos = false)
    {
        content ??= ContentDb.Default;
        return new CommandLog
        {
            NoCombos = noCombos,
            Seed = seed, SizeX = sizeX, SizeY = sizeY, SizeZ = sizeZ, StartUnits = Simulation.UsualStartUnits(content),
            StartBuildings = true, StartLairs = true, StartCities = true, ContentHash = content.Hash, Fog = fog, DayNight = dayNight, DayStart = dayStart,
            TestMode = testMode, TreeScale = treeScale, Dominion = dominion, Awakening = awakening, Landfall = landfall, Survival = survival, Mission = mission, WorldEvents = worldEvents, Conquest = conquest,
            Factions = factions is { Count: > 0 } ? factions.ToArray() : null, Players = players,
            MapName = mapName, MapHash = mapHash, Teams = teams is { Count: > 0 } ? teams.ToArray() : null,
        };
    }

    /// <summary>
    /// A fresh simulation set up for this match, with the game's own data unless given other content.
    /// Throws if the log was recorded with different data, which would not replay the same.
    /// </summary>
    public Simulation CreateSimulation(ContentDb? content = null) => CreateSimulation(content, null);

    /// <summary>
    /// As <see cref="CreateSimulation(ContentDb?)"/>, on <paramref name="map"/> in place of the maps folder's when the log
    /// is played on a handmade map (a networked match's, sent by its host: issue #429). The map must be the one the
    /// header names by its hash.
    /// </summary>
    public Simulation CreateSimulation(ContentDb? content, Rts.Sim.World.RegionMap? map)
    {
        content ??= ContentDb.Default;
        if (ContentHash is { } hash && hash != content.Hash)
            throw new InvalidOperationException(
                $"This match was played with different game data (content {hash:x16}, this game has {content.Hash:x16})");
        if (map != null && (MapName == null || map.ComputeHash() != MapHash))
            throw new InvalidOperationException(MapName == null ? "This match is played on a generated map" : $"The map given is not the map {MapName} this match is played on");
        map ??= LoadMap();
        var sim = map != null ? new Simulation(map, content) : new Simulation(Seed, SizeX, SizeY, SizeZ, content, TreeScale, Players);
        sim.Fog = Fog;
        sim.DayNight = DayNight;
        sim.DayStart = DayStart;
        sim.TestMode = TestMode;
        sim.Dominion = Dominion;
        sim.Awakening = Awakening;
        sim.Landfall = Landfall;
        sim.WorldEvents = WorldEvents;
        sim.Combat.Teamwork = !NoCombos;
        sim.Survival = Survival;
        if (Mission != null)
            sim.Mission = content.Mission(Mission) ?? throw new InvalidOperationException($"This match was played as a story mission this game does not have: {Mission}");
        if (Conquest != null)
            sim.ConquestBattle = Rts.Sim.World.ConquestBattle.Parse(content, Conquest)
                ?? throw new InvalidOperationException($"This match was played as a conquest battle this game cannot set up: {Conquest}");
        if (Factions != null)
            for (int p = 0; p < Factions.Count; p++)
                if (Factions[p] is { } id)
                {
                    if (!content.TryGetFaction(id, out var faction))
                        throw new InvalidOperationException($"This match was played with a faction this game does not have: {id}");
                    sim.SetFaction(p, faction);
                }
        if (Teams != null)
            for (int p = 0; p < Teams.Count && p < Simulation.WildPlayer; p++) sim.Allies.SetTeam(p, Teams[p]);
        if (StartBuildings) sim.PlaceStartingBuildings();
        if (StartUnits > 0) sim.SpawnStartingUnits(StartUnits);
        if (StartLairs) sim.SpawnLairs();
        if (StartCities) sim.SpawnCities();
        return sim;
    }

    /// <summary>
    /// A copy of this log, header and commands, to record a match on into from the tick it reaches (see
    /// <see cref="Simulation.Recording"/>, <see cref="MatchResume"/>), so that saving the copy later holds the whole match.
    /// Only the commands before tick <paramref name="before"/> are copied, if given: those from it on are still to be
    /// carried out, and are recorded when they are.
    /// </summary>
    public CommandLog Continue(long before = long.MaxValue)
    {
        var copy = new CommandLog
        {
            Seed = Seed, SizeX = SizeX, SizeY = SizeY, SizeZ = SizeZ, Ticks = Ticks, StartUnits = StartUnits,
            StartBuildings = StartBuildings, StartLairs = StartLairs, StartCities = StartCities, Fog = Fog, DayNight = DayNight,
            DayStart = DayStart, TestMode = TestMode, Dominion = Dominion, Awakening = Awakening, Landfall = Landfall, WorldEvents = WorldEvents, Survival = Survival, Mission = Mission, Conquest = Conquest, TreeScale = TreeScale,
            Factions = Factions, Players = Players, ContentHash = ContentHash, You = You, StateHash = StateHash,
            MapName = MapName, MapHash = MapHash, Teams = Teams,
            NoCombos = NoCombos,
        };
        copy.Computers.AddRange(Computers);
        foreach (var c in Commands)
            if (c.Tick < before) copy.Commands.Add(c);
        return copy;
    }

    public void Add(long tick, Command command)
    {
        if (Commands.Count > 0 && tick < Commands[^1].Tick)
            throw new ArgumentException("Commands must be added in tick order", nameof(tick));
        Commands.Add(new LoggedCommand(tick, command));
    }

    public void Write(TextWriter w)
    {
        var ci = CultureInfo.InvariantCulture;
        w.WriteLine($"rts-log {FormatVersion}");
        w.WriteLine(string.Create(ci, $"seed {Seed}"));
        w.WriteLine(string.Create(ci, $"world {SizeX} {SizeY} {SizeZ}"));
        if (ContentHash is { } hash) w.WriteLine(string.Create(ci, $"content {hash:x16}"));
        w.WriteLine(string.Create(ci, $"ticks {Ticks}"));
        if (StartUnits > 0) w.WriteLine(string.Create(ci, $"start-units {StartUnits}"));
        if (StartBuildings) w.WriteLine("start-buildings 1");
        if (StartLairs) w.WriteLine("start-lairs 1");
        if (StartCities) w.WriteLine("start-cities 1");
        if (Fog) w.WriteLine("fog 1");
        if (DayNight) w.WriteLine("daynight 1");
        if (DayStart != Conditions.StartMinute) w.WriteLine($"daystart {DayStart}");
        if (TestMode) w.WriteLine("test-mode 1");
        if (Dominion) w.WriteLine("dominion 1");
        if (Awakening) w.WriteLine("awakening 1");
        if (Landfall) w.WriteLine("landfall 1");
        if (WorldEvents) w.WriteLine("events 1");
        if (NoCombos) w.WriteLine("no-combos 1");
        if (Survival >= 0) w.WriteLine(string.Create(ci, $"survival {Survival}"));
        if (Mission != null) w.WriteLine($"mission {Mission}");
        if (Conquest != null) w.WriteLine($"conquest {Conquest}");
        if (TreeScale != 1) w.WriteLine(string.Create(ci, $"trees {TreeScale}"));
        if (Players != 2) w.WriteLine(string.Create(ci, $"players {Players}"));
        if (MapName != null) w.WriteLine(string.Create(ci, $"map {MapName} {MapHash:x16}"));
        if (Teams != null) w.WriteLine("teams " + string.Join(" ", Teams.Select(t => t.ToString(ci))));
        if (Factions != null)
            for (int p = 0; p < Factions.Count; p++)
                if (Factions[p] is { } id) w.WriteLine(string.Create(ci, $"faction {p} {id}"));
        if (You is { } you) w.WriteLine(string.Create(ci, $"you {you}"));
        foreach (var (player, level, leader) in Computers)
            w.WriteLine(string.Create(ci, $"computer {player} {level}") + (leader != null ? " " + leader : ""));
        if (StateHash is { } stateHash) w.WriteLine(string.Create(ci, $"hash {stateHash:x16}"));
        foreach (var (tick, cmd) in Commands)
        {
            w.WriteLine(cmd switch
            {
                DigCommand d => string.Create(ci, $"{tick} dig {d.PlayerId} {d.X} {d.Y} {d.Z}"),
                PlaceCommand p => string.Create(ci, $"{tick} place {p.PlayerId} {p.X} {p.Y} {p.Z} {p.Block}"),
                MoveCommand m => m.Y < 0
                    ? string.Create(ci, $"{tick} move {m.PlayerId} {m.X} {m.Z} {Ids(m.Units)}")
                    : string.Create(ci, $"{tick} move {m.PlayerId} {m.X} {m.Z} {Ids(m.Units)} {m.Y}"),
                FormationMoveCommand fm => string.Create(ci,
                    $"{tick} {(fm.Attack ? "attack-formation" : "formation")} {fm.PlayerId} {fm.X1} {fm.Z1} {fm.X2} {fm.Z2} {Ids(fm.Units)}{(fm.Y < 0 ? "" : $" {fm.Y}")}"),
                StopCommand s => string.Create(ci, $"{tick} stop {s.PlayerId} {Ids(s.Units)}"),
                GatherCommand g => string.Create(ci, $"{tick} gather {g.PlayerId} {g.X} {g.Y} {g.Z} {Ids(g.Units)}"),
                CleanCommand cl => string.Create(ci, $"{tick} clean {cl.PlayerId} {cl.X} {cl.Z} {Ids(cl.Units)}"),
                BuildCommand b => string.Create(ci, $"{tick} build {b.PlayerId} {Name(b.Building)} {b.X} {b.Z} {Ids(b.Units)}{(b.Y >= 0 ? $" {b.Y}" : "")}"),
                PlanCommand pl => string.Create(ci, $"{tick} plan {pl.PlayerId} {Name(pl.Building)} {pl.X} {pl.Z}{(pl.Y >= 0 ? $" {pl.Y}" : "")}"),
                CancelPlanCommand cp => string.Create(ci, $"{tick} unplan {cp.PlayerId} {cp.Building}"),
                BlueprintCommand bpc => string.Create(ci, $"{tick} blueprint {bpc.PlayerId} {bpc.X} {bpc.Z} {bpc.Turns} {bpc.Hall} {Ids(bpc.Units)} {BlueprintField(bpc.Blueprint)}"),
                CancelBlueprintCommand cbp => string.Create(ci, $"{tick} unblueprint {cbp.PlayerId} {cbp.Blueprint}"),
                GovernorBlueprintsCommand gbp => string.Create(ci, $"{tick} governor-blueprints {gbp.PlayerId} {(gbp.Blueprints.Length == 0 ? "-" : string.Join(' ', gbp.Blueprints.Select(BlueprintField)))}"),
                WorkCommand wk => string.Create(ci, $"{tick} work {wk.PlayerId} {wk.Building} {Ids(wk.Units)}"),
                CaptureCommand c => string.Create(ci, $"{tick} capture {c.PlayerId} {c.Building} {Ids(c.Units)}"),
                BurnCommand bn => string.Create(ci, $"{tick} burn {bn.PlayerId} {bn.Building} {Ids(bn.Units)}"),
                SabotageCommand sb => string.Create(ci, $"{tick} sabotage {sb.PlayerId} {sb.Building} {Ids(sb.Units)}"),
                ClimbCommand cl => string.Create(ci, $"{tick} climb {cl.PlayerId} {cl.X} {cl.Z} {Ids(cl.Units)}"),
                CutRoadCommand cr => string.Create(ci, $"{tick} cutroad {cr.PlayerId} {cr.X} {cr.Z} {Ids(cr.Units)}"),
                WallCommand wc => string.Create(ci, $"{tick} wall {wc.PlayerId} {Name(wc.Building)} {wc.X1} {wc.Z1} {wc.X2} {wc.Z2} {Ids(wc.Units)}"),
                BridgeCommand bc => string.Create(ci, $"{tick} bridge {bc.PlayerId} {Name(bc.Building)} {bc.X1} {bc.Z1} {bc.X2} {bc.Z2} {Ids(bc.Units)}"),
                UpgradeCommand up => string.Create(ci, $"{tick} upgrade {up.PlayerId} {up.Building} {(up.Stretch ? "stretch" : "one")} {Ids(up.Units)}"),
                PostCommand po => string.Create(ci, $"{tick} post {po.PlayerId} {po.Building} {Ids(po.Units)}"),
                BoardCommand bo => string.Create(ci, $"{tick} board {bo.PlayerId} {bo.Boat} {Ids(bo.Units)}"),
                UnloadCommand ul => string.Create(ci, $"{tick} unload {ul.PlayerId} {Ids(ul.Units)}"),
                GrappleCommand gr => string.Create(ci, $"{tick} grapple {gr.PlayerId} {gr.Boat} {Ids(gr.Units)}"),
                FishCommand fi => string.Create(ci, $"{tick} fish {fi.PlayerId} {fi.Dock} {Ids(fi.Units)}"),
                ShipGoodsCommand sg => string.Create(ci, $"{tick} shipgoods {sg.PlayerId} {sg.Dock} {Ids(sg.Units)}"),
                SeaWatchCommand sw => string.Create(ci, $"{tick} seawatch {sw.PlayerId} {sw.Duty.ToString().ToLowerInvariant()} {sw.X} {sw.Z} {sw.Unit} {Ids(sw.Units)}"),
                RoadCommand r => string.Create(ci, $"{tick} road {r.PlayerId} {r.X1} {r.Z1} {r.X2} {r.Z2}"),
                TrainCommand t => string.Create(ci, $"{tick} train {t.PlayerId} {t.Building} {Name(t.Unit)}"),
                ResearchCommand rs => string.Create(ci, $"{tick} research {rs.PlayerId} {Name(rs.Tech)}"),
                QueueResearchCommand qr => string.Create(ci, $"{tick} queue-research {qr.PlayerId} {(qr.Remove ? "remove" : "add")} {Name(qr.Tech)}"),
                AttackCommand a => string.Create(ci, $"{tick} attack {a.PlayerId} {a.Target} {Ids(a.Units)}"),
                AttackBuildingCommand ab => string.Create(ci, $"{tick} attack-building {ab.PlayerId} {ab.Building} {Ids(ab.Units)}"),
                QueueOrderCommand qo => qo.Kind switch
                {
                    QueuedOrderKind.Attack => string.Create(ci, $"{tick} queue {qo.PlayerId} attack {qo.Target} {Ids(qo.Units)}"),
                    QueuedOrderKind.AttackBuilding => string.Create(ci, $"{tick} queue {qo.PlayerId} attack-building {qo.Target} {Ids(qo.Units)}"),
                    _ => string.Create(ci, $"{tick} queue {qo.PlayerId} {(qo.Kind == QueuedOrderKind.AttackMove ? "attack-move" : "move")} {qo.X} {qo.Z} {Ids(qo.Units)}{(qo.Y < 0 ? "" : " " + qo.Y.ToString(ci))}"),
                },
                AttackMoveCommand am => am.Y < 0
                    ? string.Create(ci, $"{tick} attack-move {am.PlayerId} {am.X} {am.Z} {Ids(am.Units)}")
                    : string.Create(ci, $"{tick} attack-move {am.PlayerId} {am.X} {am.Z} {Ids(am.Units)} {am.Y}"),
                PatrolCommand pa => pa.Y < 0
                    ? string.Create(ci, $"{tick} patrol {pa.PlayerId} {pa.X} {pa.Z} {Ids(pa.Units)}")
                    : string.Create(ci, $"{tick} patrol {pa.PlayerId} {pa.X} {pa.Z} {Ids(pa.Units)} {pa.Y}"),
                ExploreCommand ex => string.Create(ci, $"{tick} explore {ex.PlayerId} {Ids(ex.Units)}"),
                PatrolAreaCommand pr => string.Create(ci, $"{tick} patrol-area {pr.PlayerId} {pr.X1} {pr.Z1} {pr.X2} {pr.Z2} {Ids(pr.Units)}"),
                GuardCommand gd => string.Create(ci, $"{tick} guard {gd.PlayerId} {gd.Unit} {gd.Building} {Ids(gd.Units)}"),
                RallyCommand ra => string.Create(ci, $"{tick} rally {ra.PlayerId} {ra.Building} {ra.X} {ra.Z} {ra.Y}"),
                RampCommand rc => string.Create(ci, $"{tick} ramp {rc.PlayerId} {rc.X1} {rc.Z1} {rc.X2} {rc.Z2} {Ids(rc.Units)}"),
                LadderCommand lc => string.Create(ci, $"{tick} ladder {lc.PlayerId} {lc.X1} {lc.Z1} {lc.X2} {lc.Z2} {Ids(lc.Units)}"),
                UndermineCommand um => string.Create(ci, $"{tick} undermine {um.PlayerId} {um.X} {um.Z} {Ids(um.Units)}"),
                DamCommand dc => string.Create(ci, $"{tick} dam {dc.PlayerId} {dc.X1} {dc.Z1} {dc.X2} {dc.Z2} {Ids(dc.Units)}"),
                SluiceCommand sl => string.Create(ci, $"{tick} sluice {sl.PlayerId} {sl.Dam} {OnOff(sl.Open)}"),
                DigAreaCommand da => string.Create(ci, $"{tick} dig-area {da.PlayerId} {da.X1} {da.Z1} {da.X2} {da.Z2} {da.Y} {Ids(da.Units)}{(da.Top >= 0 ? $" {da.Top}" : "")}"),
                TunnelCommand tn => string.Create(ci, $"{tick} tunnel {tn.PlayerId} {tn.X} {tn.Y} {tn.Z} {Ids(tn.Units)}"),
                ShieldWallCommand sw => string.Create(ci, $"{tick} shieldwall {sw.PlayerId} {OnOff(sw.Raise)} {Ids(sw.Units)}"),
                MoltCommand mo => string.Create(ci, $"{tick} molt {mo.PlayerId} {Ids(mo.Units)}"),
                ChargeCommand ch => string.Create(ci, $"{tick} charge {ch.PlayerId} {Ids(ch.Units)}"),
                SmokeCommand sm => string.Create(ci, $"{tick} smoke {sm.PlayerId} {Ids(sm.Units)}"),
                ForcedMarchCommand fm => string.Create(ci, $"{tick} march {fm.PlayerId} {Ids(fm.Units)}"),
                CaltropsCommand ct => string.Create(ci, $"{tick} caltrops {ct.PlayerId} {Ids(ct.Units)}"),
                DigInCommand di => string.Create(ci, $"{tick} dig-in {di.PlayerId} {di.Kind} {di.FaceX} {di.FaceZ} {Ids(di.Units)}"),
                GlamourCommand gl => string.Create(ci, $"{tick} glamour {gl.PlayerId} {Ids(gl.Units)}"),
                DarknessCommand dk => string.Create(ci, $"{tick} darkness {dk.PlayerId} {dk.X} {dk.Z} {Ids(dk.Units)}"),
                CurseCommand cu => string.Create(ci, $"{tick} curse {cu.PlayerId} {cu.Building} {Ids(cu.Units)}"),
                SlumberCommand sl => string.Create(ci, $"{tick} slumber {sl.PlayerId} {sl.X} {sl.Z} {Ids(sl.Units)}"),
                WardCommand wd => string.Create(ci, $"{tick} ward {wd.PlayerId} {wd.X} {wd.Z} {Ids(wd.Units)}"),
                CaveInCommand cv => string.Create(ci, $"{tick} cavein {cv.PlayerId} {cv.X} {cv.Z} {Ids(cv.Units)}"),
                FairyPathCommand fp => string.Create(ci, $"{tick} fairypath {fp.PlayerId} {fp.Ring} {Ids(fp.Units)}"),
                RingBellCommand rb => string.Create(ci, $"{tick} bell {rb.PlayerId} {rb.Building}"),
                HarvestEarlyCommand he => string.Create(ci, $"{tick} harvest-early {he.PlayerId} {he.Building}"),
                ShadowStepCommand ss => string.Create(ci, $"{tick} shadowstep {ss.PlayerId} {ss.X} {ss.Z} {Ids(ss.Units)}"),
                FellCommand fl => string.Create(ci, $"{tick} fell {fl.PlayerId} {fl.X} {fl.Z} {fl.DirX} {fl.DirZ} {Ids(fl.Units)}"),
                KindleCommand kc => string.Create(ci, $"{tick} kindle {kc.PlayerId} {kc.X} {kc.Z} {Ids(kc.Units)}"),
                FirebrandCommand fb => string.Create(ci, $"{tick} firebrand {fb.PlayerId} {Ids(fb.Units)}"),
                ProspectCommand pr => string.Create(ci, $"{tick} prospect {pr.PlayerId} {pr.X} {pr.Z} {Ids(pr.Units)}"),
                RepairCommand rp => string.Create(ci, $"{tick} repair {rp.PlayerId} {rp.Building} {Ids(rp.Units)}"),
                MendCommand md => string.Create(ci, $"{tick} mend {md.PlayerId} {md.Target} {Ids(md.Units)}"),
                SalvageCommand sv => string.Create(ci, $"{tick} salvage {sv.PlayerId} {sv.Building} {OnOff(!sv.Stop)} {Ids(sv.Units)}"),
                PenCommand pn => string.Create(ci, $"{tick} pen {pn.PlayerId} {pn.Building} {Ids(pn.Units)}"),
                StampedeCommand sd => string.Create(ci, $"{tick} stampede {sd.PlayerId} {sd.Building} {sd.X1} {sd.Z1} {sd.X2} {sd.Z2}"),
                GazeCommand gz => string.Create(ci, $"{tick} gaze {gz.PlayerId} {gz.Building} {gz.X} {gz.Z}"),
                PowerCommand pw => string.Create(ci, $"{tick} power {pw.PlayerId} {pw.X} {pw.Z}"),
                PowerAutoCommand pa => string.Create(ci, $"{tick} power-auto {pa.PlayerId} {OnOff(pa.On)}"),
                GrandSpellCommand gs => string.Create(ci, $"{tick} grand-spell {gs.PlayerId} {gs.X} {gs.Z}"),
                GrandSpellAutoCommand ga => string.Create(ci, $"{tick} grand-spell-auto {ga.PlayerId} {OnOff(ga.On)}"),
                UnpenCommand up => string.Create(ci, $"{tick} unpen {up.PlayerId} {up.Building}"),
                AutomateCommand au => string.Create(ci, $"{tick} automate {au.PlayerId} {OnOff(au.On)} {Ids(au.Units)}"),
                AutomateAllCommand aa => string.Create(ci, $"{tick} automate-all {aa.PlayerId} {OnOff(aa.On)}"),
                AutoCastCommand ac => string.Create(ci, $"{tick} auto-cast {ac.PlayerId} {OnOff(ac.On)} {Ids(ac.Units)}"),
                AutoCastAllCommand ca => string.Create(ci, $"{tick} auto-cast-all {ca.PlayerId} {OnOff(ca.On)}"),
                GovernCommand gv => string.Create(ci, $"{tick} governor {gv.PlayerId} {gv.Building} {gv.Focus.ToString().ToLowerInvariant()}{(gv.Mode == Economy.GovernorMode.On ? "" : " " + gv.Mode.ToString().ToLowerInvariant())}"),
                ZoneCommand zn => string.Create(ci, $"{tick} zone {zn.PlayerId} {ZoneName(zn.Kind)} {zn.X1} {zn.Z1} {zn.X2} {zn.Z2}"),
                RebuildCommand rb => string.Create(ci, $"{tick} rebuild {rb.PlayerId} {OnOff(rb.On)}"),
                ReserveCommand rs => string.Create(ci, $"{tick} reserve {rs.PlayerId} {rs.Good} {rs.Amount}"),
                TakeCoverCommand tc => string.Create(ci, $"{tick} take-cover {tc.PlayerId} {OnOff(tc.On)}"),
                GovernorResearchCommand gr => string.Create(ci, $"{tick} governor-research {gr.PlayerId} {OnOff(gr.On)}"),
                TownDefenceCommand td => string.Create(ci, $"{tick} town-defence {td.PlayerId} {td.Building} {OnOff(td.On)}"),
                PriorityCommand pr => string.Create(ci, $"{tick} priority {pr.PlayerId} {WorkPriorities.ToLog(pr.List)} {Ids(pr.Units)}"),
                DefaultPriorityCommand dp => string.Create(ci, $"{tick} default-priority {dp.PlayerId} {WorkPriorities.ToLog(dp.List)}"),
                RepeatCommand rp => string.Create(ci, $"{tick} repeat {rp.PlayerId} {rp.Building} {OnOff(rp.On)}"),
                SupplyCommand sp => string.Create(ci, $"{tick} supply {sp.PlayerId} {sp.Building} {sp.Good} {sp.Amount}"),
                FairTradeCommand ft => string.Create(ci, $"{tick} fair-trade {ft.PlayerId} {ft.Offer} {ft.Lots}"),
                SandboxWorldEventCommand se => string.Create(ci, $"{tick} sandbox-event {se.PlayerId} {se.Event}"),
                ExchangeCommand ex => string.Create(ci, $"{tick} exchange {ex.PlayerId} {ex.Building} {ex.Good} {(ex.Buy ? "buy" : "sell")} {ex.Lots}"),
                MarketOrderCommand mo => string.Create(ci, $"{tick} market-order {mo.PlayerId} {mo.Good} {mo.BuyBelow} {mo.SellAbove}"),
                StanceCommand st => string.Create(ci, $"{tick} stance {st.PlayerId} {StanceName(st.Stance)} {Ids(st.Units)}"),
                ArmyCommand am => string.Create(ci, $"{tick} army {am.PlayerId} {am.Army} {Ids(am.Units)}"),
                ArmyGoalCommand ag => string.Create(ci, $"{tick} army-goal {ag.PlayerId} {ag.Army} {GoalName(ag.Goal)} {ag.X1} {ag.Z1}{(ag.Goal == ArmyGoal.GuardRoad ? $" {ag.X2} {ag.Z2}" : "")}"),
                ArmySetupCommand asu => string.Create(ci, $"{tick} army-setup {asu.PlayerId} {asu.Army} {(asu.Formation ? "formation" : "loose")} {StanceName(asu.Stance)} {asu.FallBack}"),
                ArmyCallCommand ac => string.Create(ci, $"{tick} army-call {ac.PlayerId} {ac.Army} {ac.Call.ToString().ToLowerInvariant()}"),
                ArmyRallyCommand ar => string.Create(ci, $"{tick} army-rally {ar.PlayerId} {ar.Building} {ar.Army}"),
                ArmyStrengthCommand ak => string.Create(ci, $"{tick} army-strength {ak.PlayerId} {ak.Army} {OnOff(ak.On)}"),
                ArmySenseCommand ase => string.Create(ci, $"{tick} army-sense {ase.PlayerId} {ase.Army} {OnOff(ase.On)}"),
                ArmyAnswerCommand aan => string.Create(ci, $"{tick} army-answer {aan.PlayerId} {aan.Army} {OnOff(aan.On)}"),
                ArmyReliefCommand arl => string.Create(ci, $"{tick} army-relief {arl.PlayerId} {arl.Army} {arl.X} {arl.Z}"),
                ArmySiegeCommand asg => string.Create(ci, $"{tick} army-siege {asg.PlayerId} {asg.Army} {OnOff(asg.On)}"),
                ArmySiegeApproachCommand asa => string.Create(ci, $"{tick} army-way {asa.PlayerId} {asa.Army} {asa.Approach.ToString().ToLowerInvariant()}"),
                ArmyTacticsCommand atc => string.Create(ci, $"{tick} army-tactics {atc.PlayerId} {atc.Army} {OnOff(atc.On)}"),
                ArmyLearnCommand alc => string.Create(ci, $"{tick} army-learn {alc.PlayerId} {alc.Army} {OnOff(alc.On)}"),
                ArmyRotateCommand arc => string.Create(ci, $"{tick} army-rotate {arc.PlayerId} {arc.Army} {OnOff(arc.On)}"),
                ArmyReserveCommand ars => string.Create(ci, $"{tick} army-reserve {ars.PlayerId} {ars.Army} {OnOff(ars.On)}"),
                StepBackCommand sb => string.Create(ci, $"{tick} step-back {sb.PlayerId} {OnOff(sb.On)} {Ids(sb.Ids)}"),
                ArmyCounterCommand acc => string.Create(ci, $"{tick} army-counter {acc.PlayerId} {acc.Army} {OnOff(acc.On)}"),
                LeaderCommand ld => string.Create(ci, $"{tick} leader {ld.PlayerId} {ld.Leader}"),
                ComputerCommand cp => string.Create(ci, $"{tick} computer {cp.PlayerId}"),
                LeaderSaysCommand ls => string.Create(ci, $"{tick} leader-says {ls.PlayerId} {ls.Line}"),
                ArmyHostCommand ah => string.Create(ci, $"{tick} army-host {ah.PlayerId} {Ids(ah.Armies)}"),
                GeneralCommand gc => string.Create(ci, $"{tick} general {gc.PlayerId} {gc.Strategy} {gc.X} {gc.Z}"),
                ArmyGeneralCommand agc => string.Create(ci, $"{tick} army-general {agc.PlayerId} {OnOff(agc.On)} {Ids(agc.Armies)}"),
                ArmyPlanCommand apl => string.Create(ci, $"{tick} army-plan {apl.PlayerId} {apl.Army} {apl.Plan} {PlanRules(apl.Rules)}"),
                ArmyStyleCommand ast => string.Create(ci, $"{tick} army-style {ast.PlayerId} {ast.Army} {ast.Style}"),
                EvolveCommand ev => string.Create(ci, $"{tick} evolve {ev.PlayerId} {ev.Form} {Ids(ev.Units)}"),
                AutoEvolveCommand ae => string.Create(ci, $"{tick} auto-evolve {ae.PlayerId} {ae.Unit} {ae.Form ?? "off"}"),
                LearnSkillCommand ls => string.Create(ci, $"{tick} learn-skill {ls.PlayerId} {ls.Unit} {ls.Skill}"),
                AutoSkillsCommand ask => string.Create(ci, $"{tick} auto-skills {ask.PlayerId} {OnOff(ask.On)}"),
                HeroBoldnessCommand hb => string.Create(ci, $"{tick} hero-boldness {hb.PlayerId} {hb.Boldness.ToString().ToLowerInvariant()} {Ids(hb.Units)}"),
                TameCommand tm => string.Create(ci, $"{tick} tame {tm.PlayerId} {ChoiceName(tm.Choice)} {Ids(tm.Units)}"),
                PrisonerCommand pc => string.Create(ci, $"{tick} prisoner {pc.PlayerId} {pc.Choice} {Ids(pc.Units)}"),
                BefriendCommand bf => string.Create(ci, $"{tick} befriend {bf.PlayerId} {bf.Beast} {Ids(bf.Units)}"),
                AutoBefriendCommand ab => string.Create(ci, $"{tick} auto-befriend {ab.PlayerId} {OnOff(ab.On)}"),
                TradeCommand tr => string.Create(ci, $"{tick} trade {tr.PlayerId} {tr.City} {Ids(tr.Units)}"),
                MarketCommand mk => string.Create(ci, $"{tick} market {mk.PlayerId} {mk.Hall} {Ids(mk.Units)}"),
                DenCommand dn => string.Create(ci, $"{tick} den {dn.PlayerId} {dn.Lair} {Ids(dn.Units)}"),
                DuskTreeCommand dt => string.Create(ci, $"{tick} dusk-tree {dt.PlayerId} {Ids(dt.Units)}"),
                BloomCommand bl => string.Create(ci, $"{tick} bloom {bl.PlayerId} {Ids(bl.Units)}"),
                SearchRuinCommand sr => string.Create(ci, $"{tick} search-ruin {sr.PlayerId} {sr.Ruin} {Ids(sr.Units)}"),
                OpenChestCommand oc => string.Create(ci, $"{tick} open-chest {oc.PlayerId} {oc.Chest} {Ids(oc.Units)}"),
                WelcomeBandCommand wb => string.Create(ci, $"{tick} welcome-band {wb.PlayerId} {wb.Band} {Ids(wb.Units)}"),
                HireCompanyCommand hc => string.Create(ci, $"{tick} hire-company {hc.PlayerId} {hc.Company}"),
                EarthWallCommand ew => string.Create(ci, $"{tick} earthwall {ew.PlayerId} {ew.X1} {ew.Z1} {ew.X2} {ew.Z2} {Ids(ew.Units)}"),
                IceBridgeCommand ib => string.Create(ci, $"{tick} icebridge {ib.PlayerId} {ib.X1} {ib.Z1} {ib.X2} {ib.Z2} {Ids(ib.Units)}"),
                ChasmCommand ch => string.Create(ci, $"{tick} chasm {ch.PlayerId} {ch.X1} {ch.Z1} {ch.X2} {ch.Z2} {Ids(ch.Units)}"),
                FloodCommand fl => string.Create(ci, $"{tick} flood {fl.PlayerId} {fl.X1} {fl.Z1} {fl.X2} {fl.Z2} {Ids(fl.Units)}"),
                GrowForestCommand gf => string.Create(ci, $"{tick} growforest {gf.PlayerId} {gf.X1} {gf.Z1} {gf.X2} {gf.Z2} {Ids(gf.Units)}"),
                HireCommand hr => string.Create(ci, $"{tick} hire {hr.PlayerId} {hr.City} {Name(hr.Unit)}"),
                SurrenderCommand su => string.Create(ci, $"{tick} surrender {su.PlayerId}"),
                PickBoonCommand pb => string.Create(ci, $"{tick} boon {pb.PlayerId} {pb.Boon}"),
                TruceCommand tr => string.Create(ci, $"{tick} truce {tr.PlayerId} {tr.Other}"),
                AllyCallCommand acl => string.Create(ci, $"{tick} allycall {acl.PlayerId} {acl.Ally} {acl.Kind} {acl.X} {acl.Z} {acl.Good} {acl.Amount}"),
                AllyAnswerCommand aan => string.Create(ci, $"{tick} allyanswer {aan.PlayerId} {aan.Call} {(aan.Yes ? 1 : 0)} {aan.Reason} {aan.Line}"),
                GiftCommand gf => string.Create(ci, $"{tick} gift {gf.PlayerId} {gf.To} {gf.Good} {gf.Amount}"),
                EndTruceCommand et => string.Create(ci, $"{tick} endtruce {et.PlayerId} {et.Other}"),
                TradeDealCommand td => string.Create(ci, $"{tick} deal {td.PlayerId} {td.Other}"),
                EndTradeDealCommand ed => string.Create(ci, $"{tick} enddeal {ed.PlayerId} {ed.Other}"),
                SandboxUnitCommand x => string.Create(ci, $"{tick} sandbox-unit {x.PlayerId} {x.Owner} {Name(x.Unit)} {x.X} {x.Z} {x.Count}"),
                SandboxBuildingCommand x => string.Create(ci, $"{tick} sandbox-building {x.PlayerId} {x.Owner} {Name(x.Building)} {x.X} {x.Z}"),
                SandboxTreeCommand x => string.Create(ci, $"{tick} sandbox-tree {x.PlayerId} {EnumName(x.Kind)} {x.X} {x.Z}"),
                SandboxBlocksCommand x => string.Create(ci,
                    $"{tick} sandbox-blocks {x.PlayerId} {EnumName(x.Block)} {x.X1} {x.Y1} {x.Z1} {x.X2} {x.Y2} {x.Z2}"),
                SandboxLairCommand x => string.Create(ci, $"{tick} sandbox-lair {x.PlayerId} {Name(x.Monster)} {x.X} {x.Z}"),
                SandboxChestCommand x => string.Create(ci, $"{tick} sandbox-chest {x.PlayerId} {x.X} {x.Z} {(x.Mimic ? 1 : 0)}"),
                SandboxBloodCommand x => string.Create(ci, $"{tick} sandbox-blood {x.PlayerId} {x.X} {x.Z} {x.Radius} {x.Amount}"),
                SandboxWeatherCommand x => x.Wind >= 0
                    ? string.Create(ci, $"{tick} sandbox-weather {x.PlayerId} {EnumName(x.Weather)} {x.Hours} {x.Wind}")
                    : string.Create(ci, $"{tick} sandbox-weather {x.PlayerId} {EnumName(x.Weather)} {x.Hours}"),
                SandboxTimeCommand x => string.Create(ci, $"{tick} sandbox-time {x.PlayerId} {x.Minute}"),
                SandboxGoodsCommand x => string.Create(ci, $"{tick} sandbox-goods {x.PlayerId} {x.Owner} {x.Amount}"),
                SandboxDamageCommand x => x.Kind == Economy.HitKind.Blow && x.FromX == int.MinValue && x.FromZ == int.MinValue
                    ? string.Create(ci, $"{tick} sandbox-damage {x.PlayerId} {x.X} {x.Z} {x.Damage}")
                    : string.Create(ci, $"{tick} sandbox-damage {x.PlayerId} {x.X} {x.Z} {x.Damage} {EnumName(x.Kind)} {x.FromX} {x.FromZ}"),
                SandboxLightningCommand x => string.Create(ci, $"{tick} sandbox-lightning {x.PlayerId} {x.X} {x.Z}"),
                SandboxOmenCommand x => string.Create(ci, $"{tick} sandbox-omen {x.PlayerId} {x.Omen}"),
                SandboxTechCommand x => string.Create(ci, $"{tick} sandbox-tech {x.PlayerId} {x.Owner} {Name(x.Tech)}"),
                SandboxCheatCommand x => string.Create(ci, $"{tick} sandbox-cheat {x.PlayerId} {x.Owner} {EnumName(x.Cheat)} {OnOff(x.On)}"),
                SandboxUnitsCommand x => string.Create(ci, $"{tick} sandbox-units {x.PlayerId} {EnumName(x.Action)} {Ids(x.Units)}"),
                SandboxClearCommand x => string.Create(ci, $"{tick} sandbox-clear {x.PlayerId} {x.X} {x.Z} {x.Radius}"),
                _ => throw new NotSupportedException($"No log format for {cmd.GetType().Name}"),
            });
        }
    }

    public override string ToString()
    {
        var sb = new StringWriter(new StringBuilder(), CultureInfo.InvariantCulture) { NewLine = "\n" };
        Write(sb);
        return sb.ToString();
    }

    public static CommandLog Read(TextReader r)
    {
        ulong? seed = null;
        string? mapName = null;
        ulong mapHash = 0;
        int[]? world = null;
        long ticks = 0;
        int startUnits = 0;
        bool startBuildings = false, startLairs = false, startCities = false, fog = false, dayNight = false, testMode = false, dominion = false, awakening = false, landfall = false, worldEvents = false, noCombos = false;
        int survival = -1;
        string? mission = null;
        string? conquest = null;
        int treeScale = 1;
        int players = 2;
        var factions = new List<string?>();
        List<int>? teams = null;
        int? you = null;
        ulong? stateHash = null;
        var computers = new List<(int, AI.AiLevel, string?)>();
        int dayStart = Conditions.StartMinute;
        ulong? content = null;
        int? version = null;
        var commands = new List<LoggedCommand>();
        int lineNo = 0;
        string? line;
        while ((line = r.ReadLine()) != null)
        {
            lineNo++;
            line = line.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            try
            {
                switch (f[0])
                {
                    case "rts-log":
                        version = Int(f[1]);
                        if (version != FormatVersion) throw new FormatException($"Unsupported log version {version}");
                        break;
                    case "seed": seed = ulong.Parse(f[1], CultureInfo.InvariantCulture); break;
                    case "world": world = new[] { Int(f[1]), Int(f[2]), Int(f[3]) }; break;
                    case "content": content = ulong.Parse(f[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture); break;
                    case "ticks": ticks = long.Parse(f[1], CultureInfo.InvariantCulture); break;
                    case "start-units":
                        startUnits = Int(f[1]);
                        if (startUnits < 0) throw new FormatException("start-units cannot be negative");
                        break;
                    case "start-buildings": startBuildings = Flag(f); break;
                    case "start-lairs": startLairs = Flag(f); break;
                    case "start-cities": startCities = Flag(f); break;
                    case "fog": fog = Flag(f); break;
                    case "daynight": dayNight = Flag(f); break;
                    case "daystart": dayStart = Int(f[1]); break;
                    case "test-mode": testMode = Flag(f); break;
                    case "dominion": dominion = Flag(f); break;
                    case "awakening": awakening = Flag(f); break;
                    case "landfall": landfall = Flag(f); break;
                    case "events": worldEvents = Flag(f); break;
                    case "no-combos": noCombos = Flag(f); break;
                    case "survival": survival = Int(f[1]); break;
                    case "mission":
                        if (!ContentLoader.IsId(f[1])) throw new FormatException($"mission: bad mission id {f[1]}");
                        mission = f[1];
                        break;
                    case "conquest":
                        if (f[1].Length == 0 || f[1].Length > 4000) throw new FormatException("conquest: bad battle");
                        conquest = f[1];
                        break;
                    case "trees": treeScale = Int(f[1]); break;
                    case "map":
                        if (!IsMapName(f[1])) throw new FormatException($"map: bad map name {f[1]}");
                        mapName = f[1];
                        mapHash = ulong.Parse(f[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
                        break;
                    case "teams":
                        teams = new List<int>();
                        for (int k = 1; k < f.Length; k++)
                        {
                            int t = Int(f[k]);
                            if (t < 0 || t >= Simulation.WildPlayer) throw new FormatException($"teams: no team {t}");
                            teams.Add(t);
                        }
                        break;
                    case "players":
                        players = Int(f[1]);
                        if (players < 2 || players > Rts.Sim.World.RegionGenerator.MaxStarts)
                            throw new FormatException($"players: a map has 2 to {Rts.Sim.World.RegionGenerator.MaxStarts} starts");
                        break;
                    case "you":
                        you = Int(f[1]);
                        if (you < 0 || you >= Simulation.WildPlayer) throw new FormatException($"you: no player {you}");
                        break;
                    case "computer":
                    {
                        int player = Int(f[1]);
                        if (player < 0 || player >= Simulation.WildPlayer) throw new FormatException($"computer: no player {player}");
                        computers.Add((player, ParseEnum<AI.AiLevel>(f[2]), f.Length > 3 ? f[3] : null));
                        break;
                    }
                    case "hash": stateHash = ulong.Parse(f[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture); break;
                    case "faction":
                    {
                        int player = Int(f[1]);
                        if (player < 0 || player >= Simulation.WildPlayer) throw new FormatException($"faction: no player {player}");
                        while (factions.Count <= player) factions.Add(null);
                        factions[player] = Name(f[2]);
                        break;
                    }
                    default:
                        long tick = long.Parse(f[0], CultureInfo.InvariantCulture);
                        Command cmd = f[1] switch
                        {
                            "dig" => new DigCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "place" => new PlaceCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]),
                                ParseBlock(f[6])),
                            "move" => new MoveCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4]),
                                f.Length > 6 ? Int(f[6]) : -1),
                            "formation" or "attack-formation" => new FormationMoveCommand(Int(f[2]), ParseIds(f[7]),
                                Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), f[1] == "attack-formation", f.Length > 8 ? Int(f[8]) : -1),
                            "stop" => new StopCommand(Int(f[2]), ParseIds(f[3])),
                            "gather" => new GatherCommand(Int(f[2]), ParseIds(f[6]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "clean" => new CleanCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "build" => new BuildCommand(Int(f[2]), ParseIds(f[6]), Name(f[3]), Int(f[4]), Int(f[5]), f.Length > 7 ? Int(f[7]) : -1),
                            "plan" => new PlanCommand(Int(f[2]), Name(f[3]), Int(f[4]), Int(f[5]), f.Length > 6 ? Int(f[6]) : -1),
                            "unplan" => new CancelPlanCommand(Int(f[2]), Int(f[3])),
                            "blueprint" => new BlueprintCommand(Int(f[2]), ParseIds(f[7]), ParseBlueprint(f[8], f[9]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "unblueprint" => new CancelBlueprintCommand(Int(f[2]), Int(f[3])),
                            "governor-blueprints" => new GovernorBlueprintsCommand(Int(f[2]), ParseBlueprints(f, 3)),
                            "work" => new WorkCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "capture" => new CaptureCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "burn" => new BurnCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "sabotage" => new SabotageCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "climb" => new ClimbCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "cutroad" => new CutRoadCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "wall" => new WallCommand(Int(f[2]), ParseIds(f[8]), Name(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), Int(f[7])),
                            "bridge" => new BridgeCommand(Int(f[2]), ParseIds(f[8]), Name(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), Int(f[7])),
                            "upgrade" => new UpgradeCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), ParseStretch(f[4])),
                            "post" => new PostCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "board" => new BoardCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "unload" => new UnloadCommand(Int(f[2]), ParseIds(f[3])),
                            "grapple" => new GrappleCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "fish" => new FishCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "shipgoods" => new ShipGoodsCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "seawatch" => new SeaWatchCommand(Int(f[2]), ParseIds(f[7]), ParseDuty(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "road" => new RoadCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "train" => new TrainCommand(Int(f[2]), Int(f[3]), Name(f[4])),
                            "research" => new ResearchCommand(Int(f[2]), Name(f[3])),
                            "queue-research" => new QueueResearchCommand(Int(f[2]), Name(f[4]), f[3] == "remove"),
                            "attack" => new AttackCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "attack-building" => new AttackBuildingCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "queue" => f[3] switch
                            {
                                "attack" => new QueueOrderCommand(Int(f[2]), ParseIds(f[5]), QueuedOrderKind.Attack, 0, 0, -1, Int(f[4])),
                                "attack-building" => new QueueOrderCommand(Int(f[2]), ParseIds(f[5]), QueuedOrderKind.AttackBuilding, 0, 0, -1, Int(f[4])),
                                "attack-move" => new QueueOrderCommand(Int(f[2]), ParseIds(f[6]), QueuedOrderKind.AttackMove, Int(f[4]), Int(f[5]), f.Length > 7 ? Int(f[7]) : -1),
                                "move" => new QueueOrderCommand(Int(f[2]), ParseIds(f[6]), QueuedOrderKind.Move, Int(f[4]), Int(f[5]), f.Length > 7 ? Int(f[7]) : -1),
                                _ => throw new FormatException($"line {lineNo}: unknown queued order '{f[3]}'"),
                            },
                            "attack-move" => new AttackMoveCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4]),
                                f.Length > 6 ? Int(f[6]) : -1),
                            "patrol" => new PatrolCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4]),
                                f.Length > 6 ? Int(f[6]) : -1),
                            "explore" => new ExploreCommand(Int(f[2]), ParseIds(f[3])),
                            "patrol-area" => new PatrolAreaCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "ramp" => new RampCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "ladder" => new LadderCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "undermine" => new UndermineCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "dam" => new DamCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "sluice" => new SluiceCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "dig-area" => new DigAreaCommand(Int(f[2]), ParseIds(f[8]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), Int(f[7]), f.Length > 9 ? Int(f[9]) : -1),
                            "tunnel" => new TunnelCommand(Int(f[2]), ParseIds(f[6]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "shieldwall" => new ShieldWallCommand(Int(f[2]), ParseIds(f[4]), ParseOnOff(f[3])),
                            "molt" => new MoltCommand(Int(f[2]), ParseIds(f[3])),
                            "charge" => new ChargeCommand(Int(f[2]), ParseIds(f[3])),
                            "smoke" => new SmokeCommand(Int(f[2]), ParseIds(f[3])),
                            "march" => new ForcedMarchCommand(Int(f[2]), ParseIds(f[3])),
                            "caltrops" => new CaltropsCommand(Int(f[2]), ParseIds(f[3])),
                            "dig-in" => new DigInCommand(Int(f[2]), ParseIds(f[6]), ParseEnum<Units.FieldWorkKind>(f[3]), Int(f[4]), Int(f[5])),
                            "glamour" => new GlamourCommand(Int(f[2]), ParseIds(f[3])),
                            "darkness" => new DarknessCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "curse" => new CurseCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "slumber" => new SlumberCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "ward" => new WardCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "cavein" => new CaveInCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "fairypath" => new FairyPathCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "bell" => new RingBellCommand(Int(f[2]), Int(f[3])),
                            "harvest-early" => new HarvestEarlyCommand(Int(f[2]), Int(f[3])),
                            "shadowstep" => new ShadowStepCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "fell" => new FellCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "kindle" => new KindleCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "firebrand" => new FirebrandCommand(Int(f[2]), ParseIds(f[3])),
                            "prospect" => new ProspectCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "repair" => new RepairCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "mend" => new MendCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "salvage" => new SalvageCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), !ParseOnOff(f[4])),
                            "pen" => new PenCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "stampede" => new StampedeCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), Int(f[7])),
                            "gaze" => new GazeCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "power" => new PowerCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "power-auto" => new PowerAutoCommand(Int(f[2]), ParseOnOff(f[3])),
                            "grand-spell" => new GrandSpellCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "grand-spell-auto" => new GrandSpellAutoCommand(Int(f[2]), ParseOnOff(f[3])),
                            "unpen" => new UnpenCommand(Int(f[2]), Int(f[3])),
                            "automate" => new AutomateCommand(Int(f[2]), ParseIds(f[4]), ParseOnOff(f[3])),
                            "automate-all" => new AutomateAllCommand(Int(f[2]), ParseOnOff(f[3])),
                            "auto-cast" => new AutoCastCommand(Int(f[2]), ParseIds(f[4]), ParseOnOff(f[3])),
                            "auto-cast-all" => new AutoCastAllCommand(Int(f[2]), ParseOnOff(f[3])),
                            "governor" => new GovernCommand(Int(f[2]), Int(f[3]), ParseFocus(f[4]), f.Length > 5 ? ParseMode(f[5]) : Economy.GovernorMode.On),
                            "zone" => new ZoneCommand(Int(f[2]), ParseZone(f[3]), Int(f[4]), Int(f[5]), Int(f[6]), Int(f[7])),
                            "rebuild" => new RebuildCommand(Int(f[2]), ParseOnOff(f[3])),
                            "reserve" => new ReserveCommand(Int(f[2]), Goods.Parse(f[3]), Int(f[4])),
                            "take-cover" => new TakeCoverCommand(Int(f[2]), ParseOnOff(f[3])),
                            "governor-research" => new GovernorResearchCommand(Int(f[2]), ParseOnOff(f[3])),
                            "town-defence" => new TownDefenceCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "priority" => new PriorityCommand(Int(f[2]), ParseIds(f[4]), WorkPriorities.ParseLog(f[3])),
                            "default-priority" => new DefaultPriorityCommand(Int(f[2]), WorkPriorities.ParseLog(f[3])),
                            "repeat" => new RepeatCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "supply" => new SupplyCommand(Int(f[2]), Int(f[3]), Goods.Parse(f[4]), Int(f[5])),
                            "exchange" => new ExchangeCommand(Int(f[2]), Int(f[3]), Goods.Parse(f[4]), f[5] switch
                            {
                                "buy" => true,
                                "sell" => false,
                                _ => throw new FormatException($"exchange: \"{f[5]}\" should be buy or sell"),
                            }, Int(f[6])),
                            "fair-trade" => new FairTradeCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "sandbox-event" => new SandboxWorldEventCommand(Int(f[2]), Int(f[3])),
                            "market-order" => new MarketOrderCommand(Int(f[2]), Goods.Parse(f[3]), Int(f[4]), Int(f[5])),
                            "guard" => new GuardCommand(Int(f[2]), ParseIds(f[5]), Int(f[3]), Int(f[4])),
                            "rally" => new RallyCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "stance" => new StanceCommand(Int(f[2]), ParseIds(f[4]), ParseStance(f[3])),
                            "army" => new ArmyCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "army-goal" => ParseGoal(f[4]) is var goal && goal == ArmyGoal.GuardRoad
                                ? new ArmyGoalCommand(Int(f[2]), Int(f[3]), goal, Int(f[5]), Int(f[6]), Int(f[7]), Int(f[8]))
                                : new ArmyGoalCommand(Int(f[2]), Int(f[3]), goal, Int(f[5]), Int(f[6])),
                            "army-setup" => new ArmySetupCommand(Int(f[2]), Int(f[3]), f[4] switch
                            {
                                "formation" => true,
                                "loose" => false,
                                _ => throw new FormatException($"army-setup: \"{f[4]}\" should be formation or loose"),
                            }, ParseStance(f[5]), Int(f[6])),
                            "army-call" => new ArmyCallCommand(Int(f[2]), Int(f[3]), ParseCall(f[4])),
                            "army-rally" => new ArmyRallyCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "army-strength" => new ArmyStrengthCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-sense" => new ArmySenseCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-answer" => new ArmyAnswerCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-relief" => new ArmyReliefCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "army-siege" => new ArmySiegeCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-way" => new ArmySiegeApproachCommand(Int(f[2]), Int(f[3]), Enum.Parse<Units.SiegeApproach>(f[4], true)),
                            "army-tactics" => new ArmyTacticsCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-learn" => new ArmyLearnCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-rotate" => new ArmyRotateCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "army-reserve" => new ArmyReserveCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "step-back" => new StepBackCommand(Int(f[2]), ParseIds(f[4]), ParseOnOff(f[3])),
                            "army-counter" => new ArmyCounterCommand(Int(f[2]), Int(f[3]), ParseOnOff(f[4])),
                            "leader" => new LeaderCommand(Int(f[2]), Int(f[3])),
                            "computer" => new ComputerCommand(Int(f[2])),
                            "leader-says" => new LeaderSaysCommand(Int(f[2]), Int(f[3])),
                            "army-host" => new ArmyHostCommand(Int(f[2]), ParseIds(f[3])),
                            "general" => new GeneralCommand(Int(f[2]), ParseEnum<WarStrategy>(f[3]), Int(f[4]), Int(f[5])),
                            "army-general" => new ArmyGeneralCommand(Int(f[2]), ParseIds(f[4]), ParseOnOff(f[3])),
                            "army-plan" => new ArmyPlanCommand(Int(f[2]), Int(f[3]), ParseEnum<BattlePlan>(f[4]), ParsePlanRules(f[5])),
                            "army-style" => new ArmyStyleCommand(Int(f[2]), Int(f[3]), ParseEnum<ArmyStyle>(f[4])),
                            "evolve" => new EvolveCommand(Int(f[2]), ParseIds(f[4]), Name(f[3])),
                            "auto-evolve" => new AutoEvolveCommand(Int(f[2]), Name(f[3]), f[4] == "off" ? null : Name(f[4])),
                            "learn-skill" => new LearnSkillCommand(Int(f[2]), Int(f[3]), Name(f[4])),
                            "auto-skills" => new AutoSkillsCommand(Int(f[2]), ParseOnOff(f[3])),
                            "hero-boldness" => new HeroBoldnessCommand(Int(f[2]), ParseIds(f[4]), Enum.Parse<HeroBoldness>(f[3], ignoreCase: true)),
                            "tame" => new TameCommand(Int(f[2]), ParseIds(f[4]), ParseChoice(f[3])),
                            "prisoner" => new PrisonerCommand(Int(f[2]), ParseIds(f[4]), ParseEnum<Units.PrisonerChoice>(f[3])),
                            "befriend" => new BefriendCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "auto-befriend" => new AutoBefriendCommand(Int(f[2]), ParseOnOff(f[3])),
                            "trade" => new TradeCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "market" => new MarketCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "den" => new DenCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "dusk-tree" => new DuskTreeCommand(Int(f[2]), ParseIds(f[3])),
                            "bloom" => new BloomCommand(Int(f[2]), ParseIds(f[3])),
                            "search-ruin" => new SearchRuinCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "open-chest" => new OpenChestCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "welcome-band" => new WelcomeBandCommand(Int(f[2]), ParseIds(f[4]), Int(f[3])),
                            "hire-company" => new HireCompanyCommand(Int(f[2]), Int(f[3])),
                            "earthwall" => new EarthWallCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "icebridge" => new IceBridgeCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "chasm" => new ChasmCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "flood" => new FloodCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "growforest" => new GrowForestCommand(Int(f[2]), ParseIds(f[7]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "hire" => new HireCommand(Int(f[2]), Int(f[3]), Name(f[4])),
                            "surrender" => new SurrenderCommand(Int(f[2])),
                            "boon" => new PickBoonCommand(Int(f[2]), Int(f[3])),
                            "truce" => new TruceCommand(Int(f[2]), Int(f[3])),
                            "allycall" => new AllyCallCommand(Int(f[2]), Int(f[3]), ParseEnum<AllyCallKind>(f[4]), Int(f[5]), Int(f[6]), ParseEnum<Good>(f[7]), Int(f[8])),
                            "allyanswer" => new AllyAnswerCommand(Int(f[2]), Int(f[3]), Int(f[4]) != 0, ParseEnum<AllyReason>(f[5]), Int(f[6])),
                            "gift" => new GiftCommand(Int(f[2]), Int(f[3]), ParseEnum<Good>(f[4]), Int(f[5])),
                            "endtruce" => new EndTruceCommand(Int(f[2]), Int(f[3])),
                            "deal" => new TradeDealCommand(Int(f[2]), Int(f[3])),
                            "enddeal" => new EndTradeDealCommand(Int(f[2]), Int(f[3])),
                            "sandbox-unit" => new SandboxUnitCommand(Int(f[2]), Int(f[3]), Name(f[4]), Int(f[5]), Int(f[6]), Int(f[7])),
                            "sandbox-building" => new SandboxBuildingCommand(Int(f[2]), Int(f[3]), Name(f[4]), Int(f[5]), Int(f[6])),
                            "sandbox-tree" => new SandboxTreeCommand(Int(f[2]), ParseEnum<Rts.Sim.World.TreeKind>(f[3]), Int(f[4]), Int(f[5])),
                            "sandbox-blocks" => new SandboxBlocksCommand(Int(f[2]), ParseBlock(f[3]), Int(f[4]), Int(f[5]), Int(f[6]),
                                Int(f[7]), Int(f[8]), Int(f[9])),
                            "sandbox-lair" => new SandboxLairCommand(Int(f[2]), Name(f[3]), Int(f[4]), Int(f[5])),
                            "sandbox-chest" => new SandboxChestCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]) != 0),
                            "sandbox-blood" => new SandboxBloodCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]), Int(f[6])),
                            "sandbox-weather" => new SandboxWeatherCommand(Int(f[2]), ParseEnum<Weather>(f[3]), Int(f[4]), f.Length > 5 ? Int(f[5]) : -1),
                            "sandbox-time" => new SandboxTimeCommand(Int(f[2]), Int(f[3])),
                            "sandbox-goods" => new SandboxGoodsCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "sandbox-damage" => f.Length > 8
                                ? new SandboxDamageCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5]), ParseEnum<Economy.HitKind>(f[6]), Int(f[7]), Int(f[8]))
                                : new SandboxDamageCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5])),
                            "sandbox-lightning" => new SandboxLightningCommand(Int(f[2]), Int(f[3]), Int(f[4])),
                            "sandbox-omen" => new SandboxOmenCommand(Int(f[2]), Int(f[3])),
                            "sandbox-tech" => new SandboxTechCommand(Int(f[2]), Int(f[3]), Name(f[4])),
                            "sandbox-cheat" => new SandboxCheatCommand(Int(f[2]), Int(f[3]), ParseEnum<SandboxCheat>(f[4]), ParseOnOff(f[5])),
                            "sandbox-units" => new SandboxUnitsCommand(Int(f[2]), ParseIds(f[4]), ParseEnum<SandboxAction>(f[3])),
                            "sandbox-clear" => new SandboxClearCommand(Int(f[2]), Int(f[3]), Int(f[4]), Int(f[5])),
                            _ => throw new FormatException($"Unknown command '{f[1]}'"),
                        };
                        if (commands.Count > 0 && tick < commands[^1].Tick) throw new FormatException("Commands are out of tick order");
                        commands.Add(new LoggedCommand(tick, cmd));
                        break;
                }
            }
            catch (Exception e) when (e is FormatException or IndexOutOfRangeException or OverflowException or ArgumentException)
            {
                throw new FormatException($"Command log line {lineNo}: {e.Message}", e);
            }
        }
        if (version == null) throw new FormatException("Missing 'rts-log' header");
        if (seed == null || world == null) throw new FormatException("Command log needs 'seed' and 'world' lines");
        var log = new CommandLog
        {
            Seed = seed.Value, SizeX = world[0], SizeY = world[1], SizeZ = world[2], Ticks = ticks, StartUnits = startUnits,
            StartBuildings = startBuildings, StartLairs = startLairs, StartCities = startCities, ContentHash = content,
            Fog = fog,
            DayNight = dayNight,
            DayStart = dayStart,
            TestMode = testMode,
            Dominion = dominion,
            Awakening = awakening,
            Landfall = landfall,
            WorldEvents = worldEvents,
            NoCombos = noCombos,
            Survival = survival,
            Mission = mission,
            Conquest = conquest,
            TreeScale = treeScale,
            Players = players,
            MapName = mapName,
            MapHash = mapHash,
            Factions = factions.Count > 0 ? factions.ToArray() : null,
            Teams = teams,
            You = you,
            StateHash = stateHash,
        };
        log.Computers.AddRange(computers);
        log.Commands.AddRange(commands);
        return log;
    }

    public static CommandLog Parse(string text) => Read(new StringReader(text));

    private static int Int(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>A header line that switches something on (1) or leaves it off (0).</summary>
    private static bool Flag(string[] f) => Int(f[1]) switch
    {
        0 => false,
        1 => true,
        _ => throw new FormatException($"{f[0]} is 0 or 1"),
    };

    private static string ChoiceName(TameChoice choice) => choice switch
    {
        TameChoice.Recruit => "recruit",
        TameChoice.Ride => "ride",
        _ => throw new NotSupportedException($"No log name for tame choice {(int)choice}"),
    };

    private static TameChoice ParseChoice(string s) => s switch
    {
        "recruit" => TameChoice.Recruit,
        "ride" => TameChoice.Ride,
        _ => throw new FormatException($"Unknown tame choice '{s}'"),
    };

    private static string GoodName(Good good) =>
        Enum.IsDefined(good) ? good.ToString() : throw new NotSupportedException($"No log name for good {(int)good}");

    private static BlockType ParseBlock(string s) =>
        Enum.TryParse<BlockType>(s, ignoreCase: false, out var b) && Enum.IsDefined(b) && !int.TryParse(s, out _)
            ? b : throw new FormatException($"Unknown block '{s}'");

    /// <summary>An enum value by its name, as in the log (never a bare number).</summary>
    private static string EnumName<T>(T value) where T : struct, Enum =>
        Enum.IsDefined(value) ? value.ToString() : throw new NotSupportedException($"No log name for {typeof(T).Name} {value}");

    private static T ParseEnum<T>(string s) where T : struct, Enum =>
        Enum.TryParse<T>(s, ignoreCase: false, out var v) && Enum.IsDefined(v) && !int.TryParse(s, out _)
            ? v : throw new FormatException($"Unknown {typeof(T).Name} '{s}'");

    /// <summary>A battle plan's rules as "when:do,when:do" ("-" with none).</summary>
    private static string PlanRules(BattleRule[] rules) =>
        rules.Length == 0 ? "-" : string.Join(',', rules.Select(r => $"{r.When}:{r.Do}"));

    private static BattleRule[] ParsePlanRules(string s)
    {
        if (s == "-") return Array.Empty<BattleRule>();
        return s.Split(',').Select(r =>
        {
            var p = r.Split(':');
            if (p.Length != 2) throw new FormatException($"army-plan: \"{r}\" should be when:do");
            return new BattleRule(ParseEnum<BattleWhen>(p[0]), ParseEnum<BattleDo>(p[1]));
        }).ToArray();
    }

    private static string Ids(int[] ids) => ids.Length == 0 ? "-" : string.Join(',', ids);

    private static string OnOff(bool on) => on ? "on" : "off";

    private static bool ParseOnOff(string s) => s switch
    {
        "on" => true,
        "off" => false,
        _ => throw new FormatException($"Expected on or off, not '{s}'"),
    };

    private static bool ParseStretch(string s) => s switch
    {
        "stretch" => true,
        "one" => false,
        _ => throw new FormatException($"Expected stretch or one, not '{s}'"),
    };

    private static string StanceName(UnitStance stance) => stance switch
    {
        UnitStance.Aggressive => "aggressive",
        UnitStance.Hold => "hold",
        UnitStance.Retreat => "retreat",
        _ => throw new NotSupportedException($"No log name for stance {(int)stance}"),
    };

    private static Economy.GovernorMode ParseMode(string s) =>
        Enum.TryParse<Economy.GovernorMode>(s, ignoreCase: true, out var m) && Enum.IsDefined(m) && !char.IsDigit(s[0]) ? m : throw new FormatException($"Unknown governor mode '{s}'");

    private static string ZoneName(Economy.ZoneKind k) => k == Economy.ZoneKind.KeepClear ? "keep-clear" : k.ToString().ToLowerInvariant();

    private static Economy.ZoneKind ParseZone(string s) =>
        s == "keep-clear" ? Economy.ZoneKind.KeepClear
        : Enum.TryParse<Economy.ZoneKind>(s, ignoreCase: true, out var k) && Enum.IsDefined(k) && !char.IsDigit(s[0]) && k != Economy.ZoneKind.KeepClear ? k
        : throw new FormatException($"Unknown zone kind '{s}'");

    private static Economy.GovernorFocus ParseFocus(string s) =>
        Enum.TryParse<Economy.GovernorFocus>(s, ignoreCase: true, out var f) && Enum.IsDefined(f) && !char.IsDigit(s[0]) ? f : throw new FormatException($"Unknown governor focus '{s}'");

    private static string GoalName(ArmyGoal g) => g switch
    {
        ArmyGoal.None => "none",
        ArmyGoal.AttackTown => "attack-town",
        ArmyGoal.Hold => "hold",
        ArmyGoal.GuardRoad => "guard-road",
        ArmyGoal.RaidCaravans => "raid-caravans",
        ArmyGoal.DefendTowns => "defend-towns",
        ArmyGoal.GuardCaravans => "guard-caravans",
        ArmyGoal.ClearLairs => "clear-lairs",
        ArmyGoal.TakeSites => "take-sites",
        ArmyGoal.Ambush => "ambush",
        ArmyGoal.HuntBounties => "hunt-bounties",
        ArmyGoal.Waylay => "waylay",
        _ => throw new NotSupportedException($"No log name for army goal {(int)g}"),
    };

    private static ArmyGoal ParseGoal(string s) => s switch
    {
        "none" => ArmyGoal.None,
        "attack-town" => ArmyGoal.AttackTown,
        "hold" => ArmyGoal.Hold,
        "guard-road" => ArmyGoal.GuardRoad,
        "raid-caravans" => ArmyGoal.RaidCaravans,
        "defend-towns" => ArmyGoal.DefendTowns,
        "guard-caravans" => ArmyGoal.GuardCaravans,
        "clear-lairs" => ArmyGoal.ClearLairs,
        "take-sites" => ArmyGoal.TakeSites,
        "ambush" => ArmyGoal.Ambush,
        "hunt-bounties" => ArmyGoal.HuntBounties,
        "waylay" => ArmyGoal.Waylay,
        _ => throw new FormatException($"Unknown army goal '{s}'"),
    };

    private static SeaDuty ParseDuty(string s) =>
        Enum.TryParse<SeaDuty>(s, ignoreCase: true, out var d) && Enum.IsDefined(d) && s == s.ToLowerInvariant() && !char.IsDigit(s[0])
            ? d : throw new FormatException($"Unknown sea duty '{s}'");

    private static ArmyCall ParseCall(string s) => s switch
    {
        "charge" => ArmyCall.Charge,
        "retreat" => ArmyCall.Retreat,
        "abilities" => ArmyCall.Abilities,
        _ => throw new FormatException($"Unknown army call '{s}'"),
    };

    private static UnitStance ParseStance(string s) => s switch
    {
        "aggressive" => UnitStance.Aggressive,
        "hold" => UnitStance.Hold,
        "retreat" => UnitStance.Retreat,
        _ => throw new FormatException($"Unknown stance '{s}'"),
    };

    /// <summary>A content id (building, unit or tech): letters, digits and underscores, so it stays one field.</summary>
    private static string Name(string id)
    {
        if (id.Length == 0) throw new FormatException("Empty content id");
        foreach (char ch in id)
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_') throw new FormatException($"Bad content id '{id}'");
        return id;
    }

    /// <summary>A blueprint as two fields: its name with '~' for each space, then its pieces (see <see cref="Economy.Blueprint.PiecesText"/>).</summary>
    private static string BlueprintField(Economy.Blueprint bp) => bp.Name.Replace(' ', '~') + " " + bp.PiecesText();

    private static Economy.Blueprint ParseBlueprint(string name, string pieces) => Economy.Blueprint.Parse(name.Replace('~', ' '), pieces);

    private static Economy.Blueprint[] ParseBlueprints(string[] f, int from)
    {
        if (f.Length == from + 1 && f[from] == "-") return Array.Empty<Economy.Blueprint>();
        if ((f.Length - from) % 2 != 0) throw new FormatException("governor-blueprints: each blueprint is a name and its pieces");
        var list = new Economy.Blueprint[(f.Length - from) / 2];
        for (int k = 0; k < list.Length; k++) list[k] = ParseBlueprint(f[from + 2 * k], f[from + 2 * k + 1]);
        return list;
    }

    private static int[] ParseIds(string s)
    {
        if (s == "-") return Array.Empty<int>();
        var parts = s.Split(',');
        var ids = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++) ids[i] = Int(parts[i]);
        return ids;
    }
}
