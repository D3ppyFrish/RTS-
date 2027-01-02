using System;
using System.Collections.Generic;
using Rts.Sim.Automation;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim;

/// <summary>
/// The authoritative game state, advanced in fixed ticks. Contains no engine code, so it can be
/// tested headless and run identically on every client.
/// </summary>
public sealed class Simulation
{
    public const int TicksPerSecond = 20;
    /// <summary>
    /// The owner of wild monsters (see <see cref="MonsterSystem"/>): no player plays it, and it fights every
    /// player. Players are numbered below it.
    /// </summary>
    public const int WildPlayer = 7;

    public VoxelWorld World { get; }
    public RegionMap Map { get; }
    public long Tick { get; private set; }
    public ulong Seed { get; }
    public ContentDb Content { get; }
    public UnitStore Units { get; } = new();
    /// <summary>Where units can stand and step, kept in step with the world.</summary>
    public WalkGraph Walkable { get; }
    /// <summary>Flow fields for move orders.</summary>
    public PathService Paths { get; }
    public BuildingStore Buildings { get; } = new();
    /// <summary>Goods, buildings, worker jobs and raids.</summary>
    public EconomySystem Economy { get; }
    /// <summary>Fighting, morale, damage to buildings and sapper tunnels.</summary>
    public CombatSystem Combat { get; }
    /// <summary>Optional automation: workers that find their own jobs, repeating training, retreating soldiers.</summary>
    public AutomationSystem Automation { get; }
    /// <summary>Armies with goals that fight on their own (issue #327).</summary>
    public ArmySystem Armies { get; }
    /// <summary>Orders queued with Shift+right click, carried out one after another (issue #378).</summary>
    public OrderQueueSystem Queues { get; }
    /// <summary>Experience and evolution into new forms (the Settlers').</summary>
    public EvolutionSystem Evolution { get; }
    /// <summary>Hero levels and skills (see <see cref="HeroSystem"/>).</summary>
    public HeroSystem Heroes { get; }
    /// <summary>Wild monsters and their lairs, and taming them (the Orcs').</summary>
    public MonsterSystem Monsters { get; }
    /// <summary>The map's dusk tree, its warden, healing it or hacking it down, and the Dusk Staff.</summary>
    public DuskTreeSystem DuskTree { get; }
    /// <summary>The map's old ruins and what players find searching them.</summary>
    public RuinSystem Ruins { get; }
    /// <summary>The lost bands camped out in the wild, waiting for a town to take them in (see <see cref="BandSystem"/>).</summary>
    public BandSystem Bands { get; }
    /// <summary>The mercenary companies camped out in the wild, for hire (see <see cref="MercenarySystem"/>).</summary>
    public MercenarySystem Mercs { get; }
    /// <summary>Bounties on the wild monsters that menace the players (Units/BountySystem.cs).</summary>
    public BountySystem Bounties { get; }
    /// <summary>Big monsters that lived through a fight and come back stronger (Units/NemesisSystem.cs).</summary>
    public NemesisSystem Nemeses { get; }
    /// <summary>The quests given by people met out in the wild (see <see cref="QuestSystem"/>).</summary>
    public QuestSystem Quests { get; }
    /// <summary>Dominion: holding most of the ancient sites (the ruins) to win, with <see cref="Dominion"/> on.</summary>
    public DominionSystem Sites { get; }
    /// <summary>Ascendancy: a faction's great work in the deep caves, standing long enough, wins.</summary>
    public AscendancySystem Ascendancy { get; }
    /// <summary>The dark power under the Heartscar, waking late in the match, with <see cref="Awakening"/> on.</summary>
    public AwakeningSystem DarkPower { get; }
    /// <summary>The omens of the waking through the middle of the match, with <see cref="Awakening"/> on (see <see cref="OmenSystem"/>).</summary>
    public OmenSystem Omens { get; }
    /// <summary>World events: a great starfall, a migration, a blood moon, a travelling fair, with <see cref="WorldEvents"/> on (see <see cref="WorldEventSystem"/>).</summary>
    public WorldEventSystem Happenings { get; }
    /// <summary>Relics and the Dusk Staff lying where their bearers fell, until a unit picks them up.</summary>
    public DroppedItemSystem Items { get; }
    /// <summary>Prisoners of war: broken soldiers who gave up, marched home, ransomed, put to work or won over (see <see cref="PrisonerSystem"/>).</summary>
    public PrisonerSystem Prisoners { get; }
    /// <summary>Terrain magic: earth walls (see <see cref="SpellSystem"/>).</summary>
    public SpellSystem Spells { get; }
    /// <summary>Faction powers: charged, called down, warned of, landing (see <see cref="PowerSystem"/>).</summary>
    public PowerSystem Powers { get; }
    /// <summary>Grand spells: rare, costly spells paid in mana, channelled by a caster and landing on a spot (see <see cref="GrandSpellSystem"/>).</summary>
    public GrandSpellSystem GrandSpells { get; }
    /// <summary>Boats: sailing on water, units boarding them and being put ashore (see <see cref="BoatSystem"/>).</summary>
    public BoatSystem Boats { get; }
    /// <summary>The Landfall start: ships bringing the starting units ashore, and each side's camp, with <see cref="Landfall"/> on.</summary>
    public LandfallSystem Landings { get; }
    /// <summary>Survival: the waves of the wild sent at the player holding out, with <see cref="Survival"/> set.</summary>
    public SurvivalSystem Waves { get; }
    /// <summary>Story missions: the stages, forces and story of the mission played, with <see cref="Mission"/> set.</summary>
    public CampaignSystem Campaign { get; }
    /// <summary>A conquest battle: the honour guard and boons given at the start, with <see cref="ConquestBattle"/> set.</summary>
    public ConquestSystem Conquest { get; }
    /// <summary>City-states' towns: their totems and holders, guards, tribute, caravan trade and mercenaries.</summary>
    public CityStateSystem Cities { get; }
    /// <summary>Short truces between rival players: offers, peace, warnings before it ends.</summary>
    public TruceSystem Truces { get; }
    /// <summary>Teams, allies' calls and gifts (see <see cref="AllianceSystem"/>).</summary>
    public AllianceSystem Allies { get; }
    public TradeDealSystem Deals { get; }
    /// <summary>Who is still in the match and who won: a player whose town halls are all gone is out.</summary>
    public MatchSystem Match { get; }
    /// <summary>What each player sees, with fog of war on (<see cref="Fog"/>).</summary>
    public VisionSystem Vision { get; }
    /// <summary>Ground that falls when nothing holds it up, the rubble it leaves, and water that flows.</summary>
    public PhysicsSystem Physics { get; }
    /// <summary>Blood on the ground: trails, stained fields and pools (see <see cref="BloodSystem"/>).</summary>
    public BloodSystem Blood { get; }
    /// <summary>Natural hazards: poison bog and the heat by lava (see <see cref="HazardSystem"/>).</summary>
    public HazardSystem Hazards { get; }
    /// <summary>Forest fires: burning trees, spreading in dry weather (see <see cref="FireSystem"/>; stepped with the hazards).</summary>
    public FireSystem Fire { get; }
    /// <summary>Lightning in a storm: bolts striking the tallest things, drawn by lightning rods (see <see cref="LightningSystem"/>; stepped with the hazards).</summary>
    public LightningSystem Lightning { get; }
    /// <summary>The time of day, the weather and the light, with <see cref="DayNight"/> on.</summary>
    public Conditions Conditions { get; }
    /// <summary>Test mode's tools and cheats, with <see cref="TestMode"/> on (see <see cref="Sandbox.SandboxSystem"/>).</summary>
    public Sandbox.SandboxSystem Sandbox { get; }
    /// <summary>What players should hear about: attacks, buildings finished, research, training, town halls lost.</summary>
    public EventLog Events { get; }
    /// <summary>Who leads each player, and what their leaders say (see <see cref="LeaderSystem"/>).</summary>
    public LeaderSystem Leaders { get; }
    /// <summary>Match statistics: samples of each player's state through the match (read-only; see <see cref="MatchStats"/>).</summary>
    public MatchStats Stats { get; }
    /// <summary>Battle reports: what each battle came to for each player in it (read-only; see <see cref="BattleReports"/>).</summary>
    public BattleReports Battles { get; }

    private readonly SortedDictionary<long, List<Command>> _scheduled = new();
    private readonly UnitMovement _movement;
    /// <summary>Moves units each tick (see <see cref="UnitMovement"/>).</summary>
    public UnitMovement Movement => _movement;
    private int _nextGroup = 1;
    private Replay.CommandLog? _recording;
    private bool _fog;
    private bool _dayNight;
    private int _dayStart = Conditions.StartMinute;
    private bool _testMode;
    private bool _dominion;
    private bool _awakening;
    private bool _landfall;
    private bool _worldEvents;
    private int _survival = -1;
    private MissionDef? _mission;
    private readonly List<FactionDef?> _factions = new();

    /// <summary>
    /// Starts a match on a freshly generated region, with the game's own data unless given other content, and a start
    /// for each of <paramref name="players"/> players (see <see cref="RegionGenerator.MaxStarts"/>).
    /// </summary>
    public Simulation(ulong seed, int sizeX, int sizeY, int sizeZ, ContentDb? content = null, int treeScale = RegionGenerator.DefaultTreeScale,
        int players = 2)
        : this(RegionGenerator.Generate(seed, sizeX, sizeY, sizeZ, treeScale, players), content) { }

    /// <summary>Starts a match on a generated or loaded map. The simulation takes ownership of it.</summary>
    public Simulation(RegionMap map, ContentDb? content = null)
    {
        Map = map;
        Seed = map.Seed;
        World = map.World;
        World.CountByColumn(); // for wide searches (automatic workers looking for something to gather)
        Content = content ?? ContentDb.Default;
        Walkable = new WalkGraph(World);
        Paths = new PathService(Walkable);
        Paths.GateOwner = Buildings.GateOwner;
        Prisoners = new PrisonerSystem(this);
        Economy = new EconomySystem(this);
        Combat = new CombatSystem(this);
        Evolution = new EvolutionSystem(this);
        Heroes = new HeroSystem(this);
        Monsters = new MonsterSystem(this);
        DuskTree = new DuskTreeSystem(this);
        Ruins = new RuinSystem(this);
        Ruins.Place();
        Bands = new BandSystem(this);
        Mercs = new MercenarySystem(this);
        Bounties = new BountySystem(this);
        Nemeses = new NemesisSystem(this);
        Quests = new QuestSystem(this);
        Sites = new DominionSystem(this);
        Ascendancy = new AscendancySystem(this);
        DarkPower = new AwakeningSystem(this);
        Omens = new OmenSystem(this);
        Happenings = new WorldEventSystem(this);
        Items = new DroppedItemSystem(this);
        Spells = new SpellSystem(this);
        Powers = new PowerSystem(this);
        GrandSpells = new GrandSpellSystem(this);
        Boats = new BoatSystem(this);
        Landings = new LandfallSystem(this);
        Waves = new SurvivalSystem(this);
        Campaign = new CampaignSystem(this);
        Conquest = new ConquestSystem(this);
        Cities = new CityStateSystem(this);
        Match = new MatchSystem(this);
        Truces = new TruceSystem(this);
        Allies = new AllianceSystem(this);
        Deals = new TradeDealSystem(this);
        Automation = new AutomationSystem(this);
        Armies = new ArmySystem(this);
        Queues = new OrderQueueSystem(this);
        Vision = new VisionSystem(this);
        Physics = new PhysicsSystem(this);
        Blood = new BloodSystem(this);
        Hazards = new HazardSystem(this);
        Fire = new FireSystem(this);
        Lightning = new LightningSystem(this);
        Events = new EventLog(this);
        Leaders = new LeaderSystem(this);
        Stats = new MatchStats(this);
        Battles = new BattleReports(this);
        Conditions = new Conditions(this);
        Sandbox = new Sandbox.SandboxSystem(this);
        _movement = new UnitMovement(this);
    }

    /// <summary>
    /// Fog of war: each player sees only what their units and buildings can see (see <see cref="VisionSystem"/>).
    /// Off unless set, before the first tick.
    /// </summary>
    public bool Fog
    {
        get => _fog;
        set
        {
            if (value != _fog && Tick != 0) throw new InvalidOperationException("Fog of war is set before the first tick");
            _fog = value;
        }
    }

    /// <summary>
    /// Day, night and weather: units see less far in the dark and in bad weather, ranged shots can miss, and
    /// lanterns and fires light the ground (see <see cref="Sim.Conditions"/>). Off unless set, before the
    /// first tick; off, it is always a clear day.
    /// </summary>
    public bool DayNight
    {
        get => _dayNight;
        set
        {
            if (value != _dayNight && Tick != 0) throw new InvalidOperationException("Day and night are set before the first tick");
            _dayNight = value;
        }
    }

    /// <summary>
    /// Test mode (see <see cref="Sandbox.SandboxSystem"/>): the Sandbox* commands, which place anything
    /// anywhere and turn on cheats, are carried out. Off unless set, before the first tick; off, they are
    /// ignored, so they cannot change a normal match.
    /// </summary>
    public bool TestMode
    {
        get => _testMode;
        set
        {
            if (value != _testMode && Tick != 0) throw new InvalidOperationException("Test mode is set before the first tick");
            _testMode = value;
        }
    }

    /// <summary>
    /// Dominion (see <see cref="DominionSystem"/>): a player also wins by holding more than half the map's ancient
    /// sites (its old ruins) for three minutes. Off unless set, before the first tick; off, the ruins are only
    /// searched for what they hold.
    /// </summary>
    public bool Dominion
    {
        get => _dominion;
        set
        {
            if (value != _dominion && Tick != 0) throw new InvalidOperationException("Dominion is set before the first tick");
            _dominion = value;
        }
    }

    /// <summary>
    /// The Awakening (see <see cref="AwakeningSystem"/>): the dark power under the Heartscar wakes late in the match,
    /// spreading corrupted ground and sending broods of corrupted beasts at every player. Off unless set, before the
    /// first tick; off, it sleeps all match.
    /// </summary>
    public bool Awakening
    {
        get => _awakening;
        set
        {
            if (value != _awakening && Tick != 0) throw new InvalidOperationException("The Awakening is set before the first tick");
            _awakening = value;
        }
    }

    /// <summary>
    /// World events (see <see cref="WorldEventSystem"/>): rare happenings announced ahead that change what every side
    /// wants for a while (a great starfall, a migration, a blood moon, a travelling fair). Off unless set, before the first
    /// tick; they never come in Survival or a story mission.
    /// </summary>
    public bool WorldEvents
    {
        get => _worldEvents;
        set
        {
            if (value != _worldEvents && Tick != 0) throw new InvalidOperationException("World events are set before the first tick");
            _worldEvents = value;
        }
    }

    /// <summary>
    /// Survival (see <see cref="SurvivalSystem"/>): the player who holds out alone against growing waves of the wild, or
    /// -1 (the usual match). Set before the match is set up (the first tick); with it set, only that player's start gets a
    /// town hall and units, and the match ends when they have no town hall left.
    /// </summary>
    public int Survival
    {
        get => _survival;
        set
        {
            if (value < -1 || value >= WildPlayer) throw new ArgumentOutOfRangeException(nameof(value), "Survival is a player or -1");
            if (value != _survival && Tick != 0) throw new InvalidOperationException("Survival is set before the first tick");
            _survival = value;
        }
    }

    /// <summary>
    /// The story mission played (see <see cref="CampaignSystem"/>), or null (the usual match). Set before the match is set
    /// up (the first tick): it sets the factions (the mission's for <see cref="CampaignSystem.Player"/>, its rival's for the
    /// other start) and its fog of war, day and night, Landfall and Awakening; a mission without a rival sets up only the
    /// player's start.
    /// </summary>
    public MissionDef? Mission
    {
        get => _mission;
        set
        {
            if (value != _mission && Tick != 0) throw new InvalidOperationException("The mission is set before the first tick");
            if (value != null && (value.Index < 0 || value.Index >= Content.Missions.Count || Content.Missions[value.Index] != value))
                throw new ArgumentException($"{value.Id} is not a mission of this game's data", nameof(value));
            _mission = value;
            if (value == null) return;
            if (_survival >= 0) throw new InvalidOperationException("A story mission is not played in Survival");
            SetFaction(CampaignSystem.Player, value.Faction);
            if (value.Rival != null) SetFaction(1 - CampaignSystem.Player, value.Rival);
            Fog = value.Fog;
            DayNight = value.DayNight;
            Landfall = value.Landfall;
            Awakening = value.Awakening;
        }
    }

    /// <summary>
    /// The conquest battle played (see <see cref="ConquestSystem"/>, <see cref="ConquestRun"/>), or null (the usual match).
    /// Set before the first tick, with <see cref="ConquestSystem.Player"/> playing the conquest's faction; the rest of the
    /// match (rivals, fog, night, the Awakening, world events, the ancient sites) is set up as the region says by whoever
    /// starts the match. Not in Survival or a story mission.
    /// </summary>
    public ConquestBattle? ConquestBattle
    {
        get => Conquest.Battle;
        set
        {
            if (value != Conquest.Battle && Tick != 0) throw new InvalidOperationException("The conquest battle is set before the first tick");
            if (value != null && (_survival >= 0 || _mission != null)) throw new InvalidOperationException("A conquest battle is not played in Survival or a story mission");
            Conquest.Battle = value;
        }
    }

    /// <summary>
    /// True if player p's start is set up at match start: every player's, with <see cref="Survival"/> only the survivor's,
    /// and in a story mission the player's and its rival's.
    /// </summary>
    internal bool Plays(int p) =>
        _mission != null ? p == CampaignSystem.Player || _mission.Rival != null && p == 1 - CampaignSystem.Player : _survival < 0 || p == _survival;

    /// <summary>
    /// The Landfall start (see <see cref="LandfallSystem"/>, issue #392): every side but the natives comes ashore from ships
    /// and builds its first town hall, its camp. Off unless set, before the match is set up (the first tick); off, every
    /// side starts with its town hall up and its units beside it.
    /// </summary>
    public bool Landfall
    {
        get => _landfall;
        set
        {
            if (value != _landfall && Tick != 0) throw new InvalidOperationException("Landfall is set before the first tick");
            _landfall = value;
        }
    }

    /// <summary>
    /// The faction <paramref name="player"/> plays: the one set with <see cref="SetFaction"/>, else the factions in data
    /// order (player 0 the first, player 1 the second, and so on round). Wild monsters are the wild side
    /// (<see cref="ContentDb.Wild"/>).
    /// </summary>
    public FactionDef FactionOf(int player)
    {
        if (player == WildPlayer) return Content.Wild;
        if (player >= 0 && player < _factions.Count && _factions[player] is { } chosen) return chosen;
        return Content.Factions[player % Content.Factions.Count];
    }

    /// <summary>
    /// Match setup: <paramref name="player"/> plays <paramref name="faction"/> (any faction, so two players can play
    /// the same one). Before the first tick.
    /// </summary>
    public void SetFaction(int player, FactionDef faction)
    {
        if (player < 0 || player >= WildPlayer) throw new ArgumentOutOfRangeException(nameof(player));
        if (faction.Index < 0 || faction.Index >= Content.Factions.Count || Content.Factions[faction.Index] != faction) throw new ArgumentException($"{faction.Id} is not a faction of this game's data", nameof(faction));
        if (Tick != 0 && FactionOf(player) != faction) throw new InvalidOperationException("Factions are set before the first tick");
        while (_factions.Count <= player) _factions.Add(null);
        _factions[player] = faction;
        Economy.Player(player).Faction = faction;
    }

    /// <summary>Match setup: <paramref name="player"/> plays the faction with that id (see <see cref="SetFaction(int, FactionDef)"/>).</summary>
    public void SetFaction(int player, string factionId) => SetFaction(player, Content.Faction(factionId));

    /// <summary>
    /// Test mode: the clock jumps to <paramref name="minute"/> minutes into the day, and the day goes on from
    /// there (it moves the minute the match is taken to have started at).
    /// </summary>
    internal void SetClock(int minute)
    {
        int now = Conditions.MinuteAt(Tick, 0);
        _dayStart = (((minute - now) % 1440) + 1440) % 1440;
    }

    /// <summary>
    /// The minute of the day the match starts at, with <see cref="DayNight"/> on (8:00 unless set, before the
    /// first tick).
    /// </summary>
    public int DayStart
    {
        get => _dayStart;
        set
        {
            if (value != _dayStart && Tick != 0) throw new InvalidOperationException("The time of day is set before the first tick");
            _dayStart = ((value % 1440) + 1440) % 1440;
        }
    }

    /// <summary>
    /// Creates a unit standing on the ground at (x, z) (under any tree canopy). Used by match setup and tests;
    /// during play units come from buildings. Returns the unit id, or -1 if there is no ground there.
    /// </summary>
    public int SpawnUnit(int owner, string unitId, int x, int z, int y = -1)
    {
        var def = Content.Unit(unitId);
        if (y < 0) y = def.IsBoat ? Boats.FloatLevel(x, z) : Walk.GroundLevel(World, x, z);
        if (y < 0) return -1;
        return Units.Spawn(owner, def.Index, Fix64.FromInt(x) + Fix64.Half, y, Fix64.FromInt(z) + Fix64.Half, Economy.MaxHp(owner, def));
    }

    /// <summary>
    /// Match setup: <paramref name="perPlayer"/> units at every start area, cycling through the unit types
    /// matches start with for that player's faction (see <see cref="FactionDef.StartUnits"/>), in rows of ten just south of the
    /// start point (skipping spots with nowhere to stand, like tree trunks). Returns the new ids in spawn order.
    /// </summary>
    public List<int> SpawnStartingUnits(int perPlayer)
    {
        var ids = new List<int>();
        foreach (var start in Map.Starts)
        {
            if (!Plays(start.Player)) continue;
            var defs = FactionOf(start.Player).StartUnits;
            if (Landings.Lands(start.Player))
            {
                // Landfall: they come in by ship, each to walk to the spot it would have stood on (see LandfallSystem).
                var spots = new List<(int X, int Z)>();
                for (int k = 0; spots.Count < perPlayer && k < perPlayer * 4; k++)
                {
                    int x = Math.Clamp(start.X - 5 + k % 10, 0, World.SizeX - 1);
                    int z = Math.Clamp(start.Z + 4 + k / 10, 0, World.SizeZ - 1);
                    if (Walk.GroundLevel(World, x, z) >= 0) spots.Add((x, z));
                }
                if (Landings.Arrive(start, defs, perPlayer, spots) is { } landed)
                {
                    ids.AddRange(landed);
                    continue;
                }
            }
            int placed = 0;
            for (int k = 0; placed < perPlayer && k < perPlayer * 4; k++)
            {
                int x = Math.Clamp(start.X - 5 + k % 10, 0, World.SizeX - 1);
                int z = Math.Clamp(start.Z + 4 + k / 10, 0, World.SizeZ - 1);
                int id = SpawnUnit(start.Player, defs[placed % defs.Count].Id, x, z);
                if (id < 0) continue;
                ids.Add(id);
                placed++;
            }
        }
        return ids;
    }

    /// <summary>
    /// Match setup: a finished town hall for every player, centred on their start point, holding the
    /// starting goods (<see cref="EconomySystem.StartingGoods"/>). Each player given one is in the match (see
    /// <see cref="MatchSystem"/>). Call before spawning units there.
    /// </summary>
    public void PlaceStartingBuildings()
    {
        var hall = Content.Building("town_hall");
        foreach (var start in Map.Starts)
        {
            if (!Plays(start.Player)) continue;
            if (Landings.Lands(start.Player))
            {
                // Landfall: the town hall is a free site, the camp, that holds the starting goods until it is finished.
                if (Landings.PlaceCamp(start, hall) != null) Match.Join(start.Player);
                continue;
            }
            var b = Economy.PlaceFinished(start.Player, hall, start.X - hall.SizeX / 2, start.Z - hall.SizeZ / 2);
            if (b == null) continue;
            foreach (var g in EconomySystem.StartingGoods) b.Stock[(int)g.Good] += g.Amount;
            Match.Join(start.Player);
        }
    }

    /// <summary>Units each player has at the usual start: four of every unit type matches start with.</summary>
    public static int UsualStartUnits(ContentDb content) => 4 * content.StartUnits.Count;

    /// <summary>
    /// Match setup for the usual start: each player's town hall with the starting goods,
    /// <see cref="UsualStartUnits"/> units at every start area, a monster lair on the way from each start to
    /// the map centre and a town for each city-state. <see cref="Replay.CommandLog.UsualStart"/> is the log
    /// header that sets a match up the same way. Returns the starting units' ids.
    /// </summary>
    public List<int> SetUpUsualStart()
    {
        PlaceStartingBuildings();
        var ids = SpawnStartingUnits(UsualStartUnits(Content));
        SpawnLairs();
        SpawnCities();
        return ids;
    }

    /// <summary>
    /// Match setup: a monster lair on the way from every start area to the map centre, with its pack (see
    /// <see cref="MonsterSystem.PlaceAtStarts"/>), and the Dusk Warden by the map's dusk tree (see
    /// <see cref="DuskTreeSystem.Place"/>). Returns the start areas' lairs. Call after placing the starting buildings and units.
    /// </summary>
    public List<Lair> SpawnLairs()
    {
        var lairs = Monsters.PlaceAtStarts();
        DuskTree.Place();
        _lairsSpawned = true;
        return lairs;
    }

    /// <summary>
    /// Match setup: a town for each city-state, about as far from every start area as from the others, each
    /// with a lair of its monster nearby (see <see cref="CityStateSystem.PlaceAll"/>). Call after spawning the
    /// lairs. When the lairs were spawned, the lairs spread across the map follow, away from the towns (see
    /// <see cref="MonsterSystem.PlaceWild"/>), then those in the cavern (<see cref="MonsterSystem.PlaceCavern"/>), and last the
    /// raiding camps (<see cref="MonsterSystem.PlaceRaiders"/>), the roaming bosses, the pirate coves (<see cref="MonsterSystem.PlaceCoves"/>) the barrows (<see cref="MonsterSystem.PlaceBarrows"/>) the bandit hideouts (<see cref="MonsterSystem.PlaceHideouts"/>) the necromancers (<see cref="MonsterSystem.PlaceNecromancers"/>) and the warlords (<see cref="MonsterSystem.PlaceWarlords"/>); after the quests, the burrowers (<see cref="MonsterSystem.PlaceBurrowers"/>), then the vaults' guardians (<see cref="World.RuinSystem.PlaceGuards"/>), the skinchangers and last the dragons (<see cref="MonsterSystem.PlaceDragons"/>).
    /// </summary>
    public List<CityState> SpawnCities()
    {
        var towns = Cities.PlaceAll();
        if (_lairsSpawned)
        {
            Monsters.PlaceWild();
            Monsters.PlaceCavern();
            Monsters.PlaceHerds();
            Bands.Place();
            Monsters.PlaceRaiders();
            Monsters.PlaceRoamers();
            Monsters.PlaceCoves();
            Monsters.PlaceBarrows();
            Monsters.PlaceHideouts();
            Monsters.PlaceNecromancers();
            if (Survival < 0) Monsters.PlaceWarlords(); // Survival's waves are the hunters there
            Quests.Place(); // so everything else is where it would be without quests
            Monsters.PlaceBurrowers(); // the rockmaws' pits leave the rest where it was before them
            Ruins.PlaceGuards(); // the vaults' guardians after even those, so every other lair is where it was
            Monsters.PlaceSkinchangers(); // the skinchangers' hollows, only marked until they come
            Monsters.PlaceFrontier(); // on a map bigger than the default: motherlodes and elder lairs
            Monsters.PlaceDragons(); // last of all: the dragon's lair, so every other lair is where it was before it
            Mercs.Place(); // the mercenary companies' camps after everything, so nothing else moves
            Monsters.PlaceKrakens(later: true); // the krakens' deeps out at sea after even those, each kraken coming later (MonsterSystem.Kraken.cs)
            // The witch covens last of all, so every other lair and camp is where it was before them; none in a story mission
            // (each is played as it was made) or in Survival (the waves are the threat there).
            if (Mission == null && Survival < 0) Monsters.PlaceCovens();
            // The oozes' pools after even those, for the same reasons (MonsterSystem.Oozes.cs).
            if (Mission == null && Survival < 0) Monsters.PlaceOozes();
            // The gargoyle roosts after even those, and only with day and night on: they are creatures of the night
            // (MonsterSystem.Gargoyles.cs), and a match without it plays as it did before them.
            if (Mission == null && Survival < 0 && DayNight) Monsters.PlaceRoosts();
            // The treasure chests last of all, some of them mimics (MonsterSystem.Mimics.cs), and only with world events on:
            // like the gargoyles with day and night, a match without them plays as it did before them.
            if (Mission == null && Survival < 0 && WorldEvents) Monsters.PlaceChests();
            // The basilisks' lairs after everything else, so that the rest lie where they did before them (CombatSystem.Gaze.cs).
            if (Mission == null && Survival < 0) Monsters.PlaceBasilisks();
        }
        return towns;
    }

    // SpawnLairs was called: SpawnCities then spreads the wild lairs (they keep away from the towns).
    private bool _lairsSpawned;

    /// <summary>
    /// The match as it is played, when set: each scheduled command is added to this log on the tick it is
    /// carried out, and the log's length keeps up with the clock, so replaying the log plays the match so
    /// far. Automation's own orders are left out, since a replay gives them again. Set it before the first
    /// tick, on a simulation set up as the log's header says (see <see cref="Replay.CommandLog.CreateSimulation"/>), or
    /// later to record on into a log of the match so far, played back to the tick it reaches (a saved game, see
    /// <see cref="Replay.MatchResume"/>).
    /// </summary>
    public Replay.CommandLog? Recording
    {
        get => _recording;
        set
        {
            if (value != null && Tick != value.Ticks)
                throw new InvalidOperationException(Tick == 0 ? "Start recording before the first tick" : "Record on only into a log that reaches this tick");
            _recording = value;
        }
    }

    /// <summary>
    /// The commands queued for this tick and later, not yet carried out, in the order they will be: a game saved now
    /// keeps them (see <see cref="Replay.MatchResume.Save"/>), orders given while paused, say.
    /// </summary>
    public IEnumerable<Replay.LoggedCommand> Queued()
    {
        foreach (var (tick, list) in _scheduled)
            foreach (var c in list) yield return new Replay.LoggedCommand(tick, c);
    }

    /// <summary>
    /// In a networked match (see <see cref="Net.LockstepSession"/>), where orders scheduled with
    /// <see cref="Schedule"/> go instead: out to every PC, to be applied on all of them at the same tick.
    /// </summary>
    public Action<Command>? Outbox { get; set; }

    /// <summary>
    /// Told of every command given through <see cref="Schedule"/>, before it is queued or sent; for the game to notice
    /// an order (the action camera hands the camera back). It must not change the game.
    /// </summary>
    public event Action<Command>? Scheduled;

    /// <summary>
    /// Queue a command to run at the start of a future tick; in a networked match it goes out through
    /// <see cref="Outbox"/> instead, and the tick is the session's to choose.
    /// </summary>
    public void Schedule(long tick, Command command)
    {
        Scheduled?.Invoke(command);
        if (Outbox is { } outbox)
        {
            outbox(command);
            return;
        }
        Enqueue(tick, command);
    }

    /// <summary>Queue a command to run at the start of a future tick, past any <see cref="Outbox"/>.</summary>
    internal void Enqueue(long tick, Command command)
    {
        if (tick < Tick) throw new ArgumentOutOfRangeException(nameof(tick), "Cannot schedule a command in the past");
        if (!_scheduled.TryGetValue(tick, out var list)) _scheduled[tick] = list = new List<Command>();
        list.Add(command);
    }

    /// <summary>Names of the systems a tick steps, in order; <see cref="Timings"/> keeps one total for each.</summary>
    public static readonly string[] StepNames = { "Sandbox", "Truces", "Deals", "Conditions", "Automation", "Economy", "Physics", "Hazards", "DarkPower", "Boats", "Combat", "Blood", "Evolution", "Monsters", "DuskTree", "Ruins", "Items", "Spells", "Cities", "Paths", "Movement", "Sites", "Ascendancy", "Match", "Vision", "Events" };

    /// <summary>
    /// When not null, the time each system took, summed over every tick since it was set (Stopwatch ticks,
    /// by <see cref="StepNames"/>). For profiling only: it is never read by the rules and is not part of the hash.
    /// </summary>
    public long[]? Timings { get; set; }

    private long _lapStart;

    private void Lap(int system)
    {
        if (Timings == null) return;
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (system >= 0) Timings[system] += now - _lapStart;
        _lapStart = now;
    }

    public void Step()
    {
        Units.SavePrevious();
        // Claims asked for between ticks (a computer player looking for work) are built afresh in the tick, so the
        // tick goes the same whether or not anyone asked before it: a replay asks nothing.
        Economy.ForgetClaims();
        if (_scheduled.Remove(Tick, out var commands))
            foreach (var c in commands)
            {
                _recording?.Add(Tick, c);
                Apply(c);
            }
        Evolution.GatherMentors(); // where the Settlers' mentors stand this tick, after its commands (evolving among them)
        Lap(-1);
        Sandbox.Step();
        Lap(0);
        Truces.Step();
        Allies.Step();
        Lap(1);
        Deals.Step();
        Lap(2);
        Conditions.Step();
        Lap(3);
        Queues.Step(); // units done with an order start the next one they were given with Shift (issue #378)
        Automation.Step();
        Armies.Step(); // armies give their orders as automation does (issue #327)
        Lap(4);
        Economy.Step();
        Lap(5);
        Physics.Step();
        Lap(6);
        Hazards.Step();
        Lap(7);
        DarkPower.Step();
        Omens.Step();
        Happenings.Step();
        Waves.Step();
        Campaign.Step();
        Conquest.Step();
        Lap(8);
        Boats.Step();
        Landings.Step();
        Powers.Step(); // faction powers landing, their made going back (PowerSystem.cs)
        GrandSpells.Step(); // grand spells channelled, broken or landing, their storms working (GrandSpellSystem.cs)
        Lap(9);
        Combat.Step();
        Lap(10);
        Blood.Step();
        Lap(11);
        Evolution.Step();
        Heroes.Step();
        Combat.StepHeroTactics(); // heroes pulling out of a fight and going back (CombatSystem.HeroTactics.cs)
        Lap(12);
        Monsters.Step();
        Nemeses.Step(); // big monsters that lived through a fight (Units/NemesisSystem.cs)
        Bounties.Step(); // bounties on the monsters that menace the players (Units/BountySystem.cs)
        Lap(13);
        DuskTree.Step();
        Lap(14);
        Ruins.Step();
        Bands.Step();
        Mercs.Step();
        Quests.Step();
        Lap(15);
        Items.Step();
        Prisoners.Step(); // prisoners marched home, held, put to work, rescued (Units/PrisonerSystem.cs)
        Lap(16);
        Spells.Step();
        Lap(17);
        Cities.Step();
        Lap(18);
        Paths.Step(Units, Tick);
        Lap(19);
        _movement.Step();
        Lap(20);
        Sites.Step();
        Lap(21);
        Ascendancy.Step();
        Lap(22);
        Match.Step();
        Lap(23);
        Vision.Step();
        Lap(24);
        Events.Step();
        Stats.Step(); // reads only (issue #388)
        Battles.Step(); // reads only (BattleReports.cs)
        Lap(25);
        Tick++;
        if (_recording != null) _recording.Ticks = Tick;
    }

    public void Run(int ticks)
    {
        for (int i = 0; i < ticks; i++) Step();
    }

    /// <summary>Hash of everything that must match across machines.</summary>
    public ulong StateHash() =>
        World.ComputeHash() ^ Units.ComputeHash() * 0xC2B2AE3D27D4EB4FUL ^ (ulong)Tick * 0x9E3779B97F4A7C15UL
        ^ Buildings.ComputeHash() * 0x165667B19E3779F9UL ^ Economy.ComputeHash() * 0x27D4EB2F165667C5UL
        ^ Combat.ComputeHash() * 0x94D049BB133111EBUL ^ Monsters.ComputeHash() * 0xD6E8FEB86659FD93UL
        ^ Cities.ComputeHash() * 0xA24BAED4963EE407UL ^ Match.ComputeHash() * 0x9FB21C651E98DF25UL
        ^ Truces.ComputeHash() * 0x8CB92BA72F3D8DD7UL ^ Deals.ComputeHash() * 0xE7037ED1A0B428DBUL
        ^ (Allies.Used ? Allies.ComputeHash() * 0xA0761D6478BD642FUL : 0)
        ^ Physics.ComputeHash() * 0x61C8864680B583EBUL
        ^ (Fire.Count > 0 ? Fire.ComputeHash() * 0x4CF5AD432745937FUL : 0)
        ^ (Lightning.Struck > 0 ? Lightning.ComputeHash() * 0x8EBC6AF09C88C6E3UL : 0)
        ^ Blood.ComputeHash() * 0x9E6C63D0676A9A99UL ^ DuskTree.ComputeHash() * 0x3C6EF372FE94F82BUL
        ^ Ruins.ComputeHash() * 0xC6BC279692B5C323UL
        ^ (Bounties.PostedCount > 0 ? Bounties.ComputeHash() * 0x8E3779B97F4A7C17UL : 0)
        ^ (Nemeses.Any ? Nemeses.ComputeHash() * 0x6A09E667F3BCC909UL : 0)
        ^ (Heroes.Active ? Heroes.ComputeHash() * 0x2545F4914F6CDD1DUL : 0)
        ^ (Bands.Bands.Count > 0 ? Bands.ComputeHash() * 0xD6E8FEB86659FD93UL : 0)
        ^ (Mercs.Companies.Count > 0 ? Mercs.ComputeHash() * 0x9FB21C651E98DF25UL : 0)
        ^ (Quests.Quests.Count > 0 ? Quests.ComputeHash() * 0x2545F4914F6CDD1DUL : 0)
        ^ (_dominion ? 0x2B992DDFA23249D6UL ^ Sites.ComputeHash() * 0x9E3779B185EBCA87UL : 0)
        ^ Ascendancy.ComputeHash() * 0xF1357AEA2E62A9C5UL
        ^ (Powers.Called > 0 || Powers.Charging ? Powers.ComputeHash() * 0x7A3F0E1D5C9B2867UL : 0)
        ^ (GrandSpells.Used ? GrandSpells.ComputeHash() * 0x5B1D2C3E4F6A7089UL : 0)
        ^ (_awakening ? 0x3F84D5B5B5470917UL ^ DarkPower.ComputeHash() * 0x9E3779B97F4A7C55UL : 0)
        ^ (_awakening || Omens.Past.Count > 0 ? Omens.ComputeHash() * 0x5DEECE66DUL : 0)
        ^ (_survival >= 0 ? 0x510E527FADE682D1UL ^ (ulong)_survival * 0x9B05688C2B3E6C1FUL ^ Waves.ComputeHash() * 0x1F83D9ABFB41BD6BUL : 0)
        ^ (_mission != null ? 0x3C6EF372FE94F82AUL ^ Campaign.ComputeHash() * 0xA54FF53A5F1D36F1UL : 0)
        ^ (Conquest.Battle != null ? 0x1F83D9ABFB41BD6BUL ^ Conquest.ComputeHash() * 0x5BE0CD19137E2179UL : 0)
        ^ (_landfall ? 0x6A09E667F3BCC909UL ^ Landings.ComputeHash() * 0xBB67AE8584CAA73BUL : 0)
        ^ (_worldEvents || Happenings.Past.Count > 0 ? 0x3E7E4751D0A1B2C5UL ^ Happenings.ComputeHash() * 0x9E3779B97F4A7C51UL : 0)
        ^ (Armies.All.Count > 0 ? Armies.ComputeHash() * 0x9E3779B97F4A7C13UL : 0)
        ^ (Queues.Count > 0 ? Queues.ComputeHash() * 0xA24BAED4963EE407UL : 0)
        ^ (Boats.Watching > 0 || Boats.PullBacks > 0 ? Boats.ComputeHash() * 0x9FB21C651E98DF27UL : 0)
        ^ Spells.ComputeHash() * 0x2127599BF4325C37UL ^ Items.ComputeHash() * 0x5851F42D4C957F2DUL
        ^ (Prisoners.Taken > 0 ? Prisoners.ComputeHash() * 0x6C8E9CF570932BD5UL : 0)
        ^ (_fog ? Vision.ComputeHash() * 0xBF58476D1CE4E5B9UL : 0)
        ^ (_testMode ? 0x7A3E1C5B9D2F4E61UL ^ Sandbox.ComputeHash() * 0xE7037ED1A0B428DBUL : 0)
        ^ (_dayNight ? 0x5851F42D4C957F2DUL ^ (ulong)_dayStart * 0x2545F4914F6CDD1DUL ^ Conditions.ComputeHash() * 0xD1B54A32D192ED03UL : 0);

    private void Apply(Command command)
    {
        if (Sandbox.Apply(command)) return;
        // A new order clears the queued ones, unless it is the next of them being started (issue #378).
        if (command is UnitsCommand queued && !_startingQueued) Queues.Note(queued);
        // Any other order stops units working on the dusk tree.
        if (command is UnitsCommand released and not (DuskTreeCommand or BloomCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            DuskTree.Release(this, released);
        if (command is UnitsCommand opened and not (OpenChestCommand or StanceCommand or HeroBoldnessCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Monsters.ReleaseOpeners(opened);
        if (command is UnitsCommand left and not (SearchRuinCommand or BloomCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Ruins.Release(left);
        if (command is UnitsCommand talked and not (WelcomeBandCommand or BloomCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Bands.Release(talked);
        if (command is UnitsCommand coaxed and not (BefriendCommand or StanceCommand or HeroBoldnessCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Monsters.ReleaseCoaxers(coaxed);
        if (command is UnitsCommand stopped and not (EarthWallCommand or IceBridgeCommand or ChasmCommand or GrowForestCommand or FloodCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Spells.Release(stopped);
        // An order to go somewhere or fight lowers a shield wall first (see CombatSystem.ShieldWall.cs).
        if (command is UnitsCommand lowered and not (ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or StanceCommand or HeroBoldnessCommand or AutomateCommand or AutoCastCommand or PriorityCommand or StopCommand or EvolveCommand))
            Combat.LowerWalls(lowered);
        // Any other order to go somewhere calls off a beast's way into a pen (see CombatSystem.Stampede.cs).
        if (command is UnitsCommand unpenned and not (PenCommand or StanceCommand or HeroBoldnessCommand or ShieldWallCommand or ChargeCommand or ForcedMarchCommand or SmokeCommand or CaltropsCommand or GlamourCommand or DarknessCommand or CurseCommand or SlumberCommand or WardCommand or CaveInCommand or AutomateCommand or AutoCastCommand or PriorityCommand))
            Combat.CallOffPen(unpenned);
        // Any other order to a warship ends its sea watch (Units/BoatSystem.Watch.cs).
        if (command is UnitsCommand watched and not (SeaWatchCommand or StanceCommand or HeroBoldnessCommand or AutomateCommand or AutoCastCommand or PriorityCommand or QueueOrderCommand))
            Boats.CallOffWatch(watched);
        // Any other order to a hero that pulled out of a fight calls off its going back (Units/HeroSystem.Tactics.cs).
        if (command is UnitsCommand rejoined and not (HeroBoldnessCommand or StanceCommand or AutomateCommand or AutoCastCommand or PriorityCommand or QueueOrderCommand))
            Combat.CallOffRejoin(rejoined);
        // A player's own move or stop walks its heroes out of a duel, yielding (Units/CombatSystem.Duels.cs).
        if (command is MoveCommand or StopCommand && _issuing == 0 && !_startingQueued) Combat.Yield((UnitsCommand)command);
        switch (command)
        {
            case DigCommand d when BlockInfo.IsDiggable(World.Get(d.X, d.Y, d.Z)):
                World.Set(d.X, d.Y, d.Z, BlockType.Air);
                break;
            case PlaceCommand p when World.InBounds(p.X, p.Y, p.Z) && World.Get(p.X, p.Y, p.Z) == BlockType.Air:
                World.Set(p.X, p.Y, p.Z, p.Block);
                break;
            case QueueOrderCommand qo: Queues.Apply(qo); break;
            case MoveCommand m:
                ApplyMove(m, m.X, m.Z, m.Y, attack: false);
                break;
            case AttackMoveCommand am:
                ApplyMove(am, am.X, am.Z, am.Y, attack: true);
                break;
            case PatrolCommand pa:
                // Warships go on a sea patrol (Units/BoatSystem.Watch.cs); the rest patrol on foot.
                ApplyMove(Boats.Patrol(pa), pa.X, pa.Z, pa.Y, attack: true, patrol: true);
                break;
            case GuardCommand gd: Combat.Apply(Boats.Escort(gd)); break; // warships guarding a boat escort it
            case SeaWatchCommand sw: Boats.Apply(sw); break;
            case ExploreCommand ex: Combat.Apply(ex); break;
            case PatrolAreaCommand pr: Combat.Apply(pr); break;
            case RallyCommand ra: Economy.Apply(ra); break;
            case ArmyRallyCommand ar: Economy.Apply(ar); break;
            case ArmyStrengthCommand ak: Armies.Apply(ak); break;
            case ArmySenseCommand ase: Armies.Apply(ase); break;
            case ArmyAnswerCommand aan: Armies.Apply(aan); break;
            case ArmyReliefCommand arl: Armies.Apply(arl); break;
            case ArmySiegeCommand asg: Armies.Apply(asg); break;
            case ArmySiegeApproachCommand asa: Armies.Apply(asa); break;
            case ArmyTacticsCommand atc: Armies.Apply(atc); break;
            case ArmyLearnCommand alc: Armies.Apply(alc); break;
            case ArmyRotateCommand arc: Armies.Apply(arc); break;
            case ArmyReserveCommand ars: Armies.Apply(ars); break;
            case StepBackCommand sb: Armies.Apply(sb); break;
            case ArmyCounterCommand acc: Armies.Apply(acc); break;
            case ArmyHostCommand ah: Armies.Apply(ah); break;
            case GeneralCommand gc: Armies.Apply(gc); break;
            case ArmyGeneralCommand agc: Armies.Apply(agc); break;
            case ArmyPlanCommand apl: Armies.Apply(apl); break;
            case ArmyStyleCommand ast: Armies.Apply(ast); break;
            case LeaderCommand ld: Leaders.Apply(ld); break;
            case ComputerCommand cc: Leaders.Apply(cc); break;
            case LeaderSaysCommand ls: Leaders.Apply(ls); break;
            case ArmyCommand am: Armies.Apply(am); break;
            case ArmyGoalCommand ag: Armies.Apply(ag); break;
            case ArmySetupCommand asu: Armies.Apply(asu); break;
            case ArmyCallCommand ac: Armies.Apply(ac); break;
            case FormationMoveCommand fm:
                ApplyFormation(fm);
                break;
            case StopCommand s:
                foreach (int i in OwnedUnits(s))
                {
                    Units.ClearFormation(i);
                    Units.Order[i] = UnitOrder.Idle;
                    Units.Blocked[i] = 0;
                    Units.Field[i] = 0;
                    Units.ClearJob(i);
                    Units.ClearCombat(i);
                }
                break;
            case AttackCommand a: Combat.Apply(a); break;
            case AttackBuildingCommand ab: Combat.Apply(ab); break;
            case TunnelCommand tc: Combat.Apply(tc); break;
            case GatherCommand g: Economy.Apply(g); break;
            case CleanCommand cl: Economy.Apply(cl); break;
            case DigAreaCommand da: Economy.Apply(da); break;
            case RampCommand rc: Economy.Apply(rc); break;
            case LadderCommand lc: Economy.Apply(lc); break;
            case UndermineCommand umc: Economy.Apply(umc); break;
            case DamCommand dc: Economy.Apply(dc); break;
            case SluiceCommand sl: Economy.Apply(sl); break;
            case WorkCommand w: Economy.Apply(w); break;
            case BuildCommand b: Economy.Apply(b); break;
            case PlanCommand pc: Economy.Apply(pc); break;
            case CancelPlanCommand cp: Economy.Apply(cp); break;
            case BlueprintCommand bpc: Economy.Apply(bpc); break;
            case CancelBlueprintCommand cbp: Economy.Apply(cbp); break;
            case GovernorBlueprintsCommand gbp: Automation.Apply(gbp); break;
            case CaptureCommand c: Economy.Apply(c); break;
            case BurnCommand b: Economy.Apply(b); break;
            case SabotageCommand sb: Economy.Apply(sb); break;
            case CutRoadCommand cr: Economy.Apply(cr); break;
            case ClimbCommand cl: Economy.Apply(cl); break;
            case RoadCommand r: Economy.Apply(r); break;
            case WallCommand wc: Economy.Apply(wc); break;
            case UpgradeCommand up: Economy.Apply(up); break;
            case PostCommand po: Economy.Apply(po); break;
            case BridgeCommand bc: Economy.Apply(bc); break;
            case TrainCommand t: Economy.Apply(t); break;
            case ResearchCommand r: Economy.Apply(r); break;
            case QueueResearchCommand q: Economy.Apply(q); break;
            case RepeatCommand r: Economy.Apply(r); break;
            case SupplyCommand sp: Economy.Apply(sp); break;
            case ExchangeCommand ex: Economy.Apply(ex); break;
            case FairTradeCommand ft: Happenings.Apply(ft); break;
            case MarketOrderCommand mo: Economy.Apply(mo); break;
            case StanceCommand st: Combat.Apply(st); break;
            case ShieldWallCommand sw: Combat.Apply(sw); break;
            case MoltCommand mo: Combat.Apply(mo); break;
            case ChargeCommand ch: Combat.Apply(ch); break;
            case SmokeCommand sm: Combat.Apply(sm); break;
            case ForcedMarchCommand fm: Combat.Apply(fm); break;
            case CaltropsCommand ct: Combat.Apply(ct); break;
            case DigInCommand di: Combat.Apply(di); break;
            case ShadowStepCommand ss: Combat.Apply(ss); break;
            case GlamourCommand gl: Combat.Apply(gl); break;
            case DarknessCommand dk: Combat.Apply(dk); break;
            case CurseCommand cu: Combat.Apply(cu); break;
            case SlumberCommand sl: Combat.Apply(sl); break;
            case WardCommand wd: Combat.Apply(wd); break;
            case CaveInCommand cv: Combat.Apply(cv); break;
            case FairyPathCommand fp: Combat.Apply(fp); break;
            case RingBellCommand rb: Combat.Apply(rb); break;
            case HarvestEarlyCommand he: Happenings.Apply(he); break;
            case PenCommand pn: ApplyPen(pn); break;
            case StampedeCommand sd: Combat.Apply(sd); break;
            case GazeCommand gz: Economy.Apply(gz); break;
            case PowerCommand pw: Powers.Apply(pw); break;
            case PowerAutoCommand pa: Powers.Apply(pa); break;
            case GrandSpellCommand gs: GrandSpells.Apply(gs); break;
            case GrandSpellAutoCommand ga: GrandSpells.Apply(ga); break;
            case UnpenCommand up: Combat.Apply(up); break;
            case FellCommand fl: Economy.Apply(fl); break;
            case KindleCommand kc: Economy.Apply(kc); break;
            case FirebrandCommand fb: Combat.Apply(fb); break;
            case ProspectCommand pr: Economy.Apply(pr); break;
            case RepairCommand rp: Economy.Apply(rp); break;
            case SalvageCommand sv: Economy.Apply(sv); break;
            case MendCommand md: Economy.Apply(md); break;
            case AutomateCommand a: Automation.Apply(a); break;
            case AutomateAllCommand a: Automation.Apply(a); break;
            case AutoCastCommand ac: Automation.Apply(ac); break;
            case AutoCastAllCommand ac: Automation.Apply(ac); break;
            case RebuildCommand rb: Automation.Apply(rb); break;
            case ReserveCommand rs: Economy.Apply(rs); break;
            case TakeCoverCommand tc: Automation.Apply(tc); break;
            case GovernorResearchCommand gr: Automation.Apply(gr); break;
            case GovernCommand gv: Automation.Apply(gv); break;
            case TownDefenceCommand td: Automation.Apply(td); break;
            case ZoneCommand zn: Economy.Apply(zn); break;
            case PriorityCommand pr: Automation.Apply(pr); break;
            case DefaultPriorityCommand dp: Automation.Apply(dp); break;
            case EvolveCommand e: Evolution.Apply(e); break;
            case AutoEvolveCommand e: Evolution.Apply(e); break;
            case LearnSkillCommand l: Heroes.Apply(l); break;
            case AutoSkillsCommand a: Heroes.Apply(a); break;
            case HeroBoldnessCommand hb: Combat.Apply(hb); break;
            case TameCommand t: Monsters.Apply(t); break;
            case PrisonerCommand pr: Prisoners.Apply(pr); break;
            case BefriendCommand bf: Monsters.Apply(bf); break;
            case AutoBefriendCommand ab: Monsters.Apply(ab); break;
            case DenCommand d: Monsters.Apply(d); break;
            case DuskTreeCommand dt: DuskTree.Apply(dt); break;
            case BloomCommand bl: DuskTree.Apply(bl); break;
            case SearchRuinCommand sr: Ruins.Apply(sr); break;
            case OpenChestCommand oc: Monsters.Apply(oc); break;
            case WelcomeBandCommand wb: Bands.Apply(wb); break;
            case HireCompanyCommand hc: Mercs.Apply(hc); break;
            case EarthWallCommand ew: Spells.Apply(ew); break;
            case IceBridgeCommand ib: Spells.Apply(ib); break;
            case ChasmCommand ch: Spells.Apply(ch); break;
            case GrowForestCommand gf: Spells.Apply(gf); break;
            case FloodCommand fl: Spells.Apply(fl); break;
            case TradeCommand t: Economy.Apply(t); break;
            case HireCommand h: Cities.Apply(h); break;
            case SurrenderCommand s: Match.Apply(s); break;
            case PickBoonCommand pb: Waves.Apply(pb); break;
            case TruceCommand tr: Truces.Apply(tr); break;
            case EndTruceCommand et: Truces.Apply(et); break;
            case AllyCallCommand acl: Allies.Apply(acl); break;
            case AllyAnswerCommand aan: Allies.Apply(aan); break;
            case GiftCommand gf: Allies.Apply(gf); break;
            case TradeDealCommand td: Deals.Apply(td); break;
            case EndTradeDealCommand ed: Deals.Apply(ed); break;
            case MarketCommand mk: Economy.Apply(mk); break;
            case BoardCommand bo: Boats.Apply(bo); break;
            case UnloadCommand ul: Boats.Apply(ul); break;
            case GrappleCommand gr: Boats.Apply(gr); break;
            case FishCommand fi: Economy.Apply(fi); break;
            case ShipGoodsCommand sg: Economy.Apply(sg); break;
        }
        if (command is UnitsCommand uc) Automation.Note(uc);
    }

    /// <summary>Applies a command at once, as if it had been scheduled for this tick (automation gives its orders this way).</summary>
    internal void Issue(Command command)
    {
        _issuing++;
        try { Apply(command); }
        finally { _issuing--; }
    }

    // Above 0 while the game itself gives an order (armies, hero tactics), not a player: a duel ignores those.
    private int _issuing;

    private bool _startingQueued;
    private int _crowd;

    /// <summary>
    /// Starts a queued order (see <see cref="OrderQueueSystem"/>) as the ordinary order it stands for, leaving the rest
    /// of the units' queues as they are. <paramref name="crowd"/> is how many units it was queued for, so a move's
    /// arrival room is that of the whole group even when they reach it one by one.
    /// </summary>
    internal void IssueQueued(UnitsCommand command, int crowd)
    {
        _startingQueued = true;
        _crowd = crowd;
        try { Apply(command); }
        finally { _startingQueued = false; _crowd = 0; }
    }

    /// <summary>Starts unit i walking alone to level y of column (x, z). Jobs move their units with this.</summary>
    internal void SendUnit(int i, int x, int z, int y)
    {
        if (Content.Units[Units.Def[i]].IsBoat)
        {
            Boats.Sail(i, x, z);
            return;
        }
        var field = Paths.Request(x, z, y, UnitMovement.GateSide(Units, i)); // one in disguise goes by the gates of the side it poses as
        Units.Order[i] = UnitOrder.Move;
        Units.OrderX[i] = x;
        Units.OrderZ[i] = z;
        Units.ClearFormation(i);
        Units.Group[i] = _nextGroup++;
        Units.ArriveRadius[i] = Fix64.FromRatio(3, 10);
        Units.Blocked[i] = 0;
        Units.Field[i] = field.Id;
    }

    /// <summary>
    /// A move order, or with <paramref name="attack"/> an attack-move: the units fight what they meet on the
    /// way (see <see cref="CombatSystem"/>), and with <paramref name="patrol"/> as well a patrol: each unit
    /// walks back to where it stood when it gets there, and so on (a unit already within
    /// <see cref="CombatSystem.PatrolShortest"/> columns of the goal just attack-moves there).
    /// </summary>
    /// <summary>
    /// The tamed beasts among the units walk into the player's finished beast pen, as many as it has room for (those kept
    /// there and those on their way count); each is kept there once it stands in the yard (see CombatSystem.Stampede.cs).
    /// </summary>
    private void ApplyPen(PenCommand c)
    {
        var pen = Buildings.Get(c.Building);
        if (pen == null || pen.Owner != c.PlayerId || !pen.Active || pen.Def.Pen is not { } def) return;
        int room = def.Keeps - Combat.PenCount(pen.Id, coming: true);
        var go = new List<int>();
        foreach (int i in OwnedUnits(c))
        {
            if (room <= 0) break;
            if (!Content.Units[Units.Def[i]].Pennable || Units.PenFor[i] == pen.Id) continue;
            go.Add(Units.Id[i]);
            room--;
        }
        if (go.Count == 0) return;
        var (mx, mz) = (pen.X + pen.Def.SizeX / 2, pen.Z + pen.Def.SizeZ / 2);
        ApplyMove(new MoveCommand(c.PlayerId, go.ToArray(), mx, mz, pen.Y), mx, mz, pen.Y, attack: false);
        foreach (int id in go) Units.PenFor[Units.IndexOf(id)] = pen.Id;
    }

    private void ApplyMove(UnitsCommand m, int x, int z, int y, bool attack, bool patrol = false)
    {
        if (x < 0 || z < 0 || x >= World.SizeX || z >= World.SizeZ) return;
        var indexes = OwnedUnits(m);
        SailBoats(indexes, x, z);
        if (indexes.Count == 0) return;
        // Aim for the nearest spot a unit can stand on (a click on water or a wall snaps to the shore or its foot).
        var (gx, gz, gy) = StandingGoal(x, z, y);
        var field = Paths.Request(gx, gz, gy, m.PlayerId);
        int group = _nextGroup++;
        // A crowd needs room: the arrival radius grows with the square root of the group size (a queued order's whole group).
        int crowd = Math.Max(indexes.Count, _crowd);
        var radius = Fix64.FromRatio(3, 10) + (Fix64.Sqrt(Fix64.FromInt(crowd)) - Fix64.One) * Fix64.FromRatio(55, 100);
        foreach (int i in indexes)
        {
            Units.ClearJob(i);
            Units.ClearCombat(i);
            Units.ClearFormation(i);
            if (attack)
            {
                Units.Combat[i] = CombatOrder.AttackMove;
                (Units.DestX[i], Units.DestZ[i], Units.DestY[i]) = (gx, gz, gy);
                int sx = Units.X[i].FloorToInt(), sz = Units.Z[i].FloorToInt();
                if (patrol && Math.Max(Math.Abs(sx - gx), Math.Abs(sz - gz)) >= CombatSystem.PatrolShortest)
                {
                    Units.Combat[i] = CombatOrder.Patrol;
                    (Units.PatrolX[i], Units.PatrolZ[i], Units.PatrolY[i]) = (sx, sz, Units.Y[i]);
                }
            }
            Units.Order[i] = UnitOrder.Move;
            Units.OrderX[i] = gx;
            Units.OrderZ[i] = gz;
            Units.Group[i] = group;
            Units.ArriveRadius[i] = radius;
            Units.Blocked[i] = 0;
            Units.Field[i] = field.Id;
        }
    }

    /// <summary>
    /// The boats among a move order's units sail to column (x, z) (or, on land, put whoever is aboard ashore by it; see
    /// <see cref="BoatSystem.Sail"/>), and are taken out of the list: the rest walk.
    /// </summary>
    private void SailBoats(List<int> indexes, int x, int z)
    {
        for (int k = indexes.Count - 1; k >= 0; k--)
        {
            int i = indexes[k];
            if (!Content.Units[Units.Def[i]].IsBoat) continue;
            Boats.Sail(i, x, z);
            indexes.RemoveAt(k);
        }
    }

    /// <summary>How close (blocks) a unit on a formation move comes to its place before it stops.</summary>
    public static readonly Fix64 FormationArrive = Fix64.FromRatio(1, 4);

    /// <summary>
    /// A formation move (see <see cref="Formations"/>): every unit gets its own place, snapped to ground it
    /// can stand on near it, and they all follow one flow field to the formation's middle, each keeping its
    /// place relative to it on the way (see <see cref="UnitMovement"/>), at the slowest unit's speed.
    /// </summary>
    private void ApplyFormation(FormationMoveCommand f)
    {
        int last = World.SizeX - 1, lastZ = World.SizeZ - 1;
        if (f.X1 < 0 || f.Z1 < 0 || f.X1 > last || f.Z1 > lastZ || f.X2 < 0 || f.Z2 < 0 || f.X2 > last || f.Z2 > lastZ) return;
        var indexes = OwnedUnits(f);
        SailBoats(indexes, (f.X1 + f.X2) / 2, (f.Z1 + f.Z2) / 2);
        if (indexes.Count == 0) return;
        var members = new Formations.Member[indexes.Count];
        Fix64 cap = Fix64.Zero;
        for (int k = 0; k < indexes.Count; k++)
        {
            int i = indexes[k];
            var def = Content.Units[Units.Def[i]];
            var rank = !def.CanAttack ? FormationRank.Support : def.IsRanged ? FormationRank.Ranged : FormationRank.Melee;
            members[k] = new Formations.Member(Units.Id[i], Units.X[i], Units.Z[i], rank);
            var speed = Economy.SpeedPerTick(Units.Owner[i], def);
            if (k == 0 || speed < cap) cap = speed;
        }
        Fix64 half = Fix64.Half;
        Fix64 x1 = Fix64.FromInt(f.X1) + half, z1 = Fix64.FromInt(f.Z1) + half;
        Fix64 x2 = Fix64.FromInt(f.X2) + half, z2 = Fix64.FromInt(f.Z2) + half;
        bool line = f.X1 != f.X2 || f.Z1 != f.Z2;
        var slots = line
            ? Formations.Line(members, x1, z1, x2, z2, out var faceX, out var faceZ)
            : Formations.KeepShape(members, x1, z1, out faceX, out faceZ);

        // The formation's middle, where its flow field leads.
        var (gx, gz, gy) = StandingGoal((f.X1 + f.X2) / 2, (f.Z1 + f.Z2) / 2, f.Y);
        var field = Paths.Request(gx, gz, gy, f.PlayerId);
        int group = _nextGroup++;
        for (int k = 0; k < indexes.Count; k++)
        {
            int i = indexes[k];
            var (sx, sz) = StandingPlace(slots[k].X, slots[k].Z, gy, gx, gz);
            Units.ClearJob(i);
            Units.ClearCombat(i);
            Units.ClearFormation(i);
            if (f.Attack)
            {
                Units.Combat[i] = CombatOrder.AttackMove;
                (Units.DestX[i], Units.DestZ[i], Units.DestY[i]) = (gx, gz, gy);
            }
            Units.Order[i] = UnitOrder.Move;
            Units.OrderX[i] = gx;
            Units.OrderZ[i] = gz;
            Units.Group[i] = group;
            Units.ArriveRadius[i] = FormationArrive;
            Units.Blocked[i] = 0;
            Units.Field[i] = field.Id;
            Units.Formation[i] = true;
            Units.SlotX[i] = sx;
            Units.SlotZ[i] = sz;
            Units.FaceX[i] = faceX;
            Units.FaceZ[i] = faceZ;
            Units.SpeedCap[i] = cap;
        }
    }

    /// <summary>
    /// A formation place a unit can stand on: (x, z) itself if its column has ground within a few levels of
    /// <paramref name="y"/> (the formation's middle), otherwise the middle of the nearest such column within
    /// 3 blocks, otherwise the formation's middle (gx, gz).
    /// </summary>
    private (Fix64 X, Fix64 Z) StandingPlace(Fix64 x, Fix64 z, int y, int gx, int gz)
    {
        const int maxClimb = 3, range = 3;
        int cx = x.FloorToInt(), cz = z.FloorToInt();
        bool Fits(int px, int pz)
        {
            int node = Walkable.NearestNode(px, pz, y);
            return node >= 0 && Math.Abs(Walkable.Level(node) - y) <= maxClimb;
        }
        if (Fits(cx, cz)) return (x, z);
        int bestD2 = range * range + 1, bx = gx, bz = gz;
        for (int dz = -range; dz <= range; dz++)
        for (int dx = -range; dx <= range; dx++)
        {
            int d2 = dx * dx + dz * dz;
            if (d2 >= bestD2 || !Fits(cx + dx, cz + dz)) continue;
            (bestD2, bx, bz) = (d2, cx + dx, cz + dz);
        }
        return (Fix64.FromInt(bx) + Fix64.Half, Fix64.FromInt(bz) + Fix64.Half);
    }

    /// <summary>
    /// The standing spot for a move target: level y (or the top) of column (x, z) if a unit can stand
    /// there, otherwise the closest column within 8 blocks that has ground.
    /// </summary>
    internal (int X, int Z, int Y) StandingGoal(int x, int z, int y)
    {
        int best = Walkable.NearestNode(x, z, y);
        if (best >= 0) return (x, z, Walkable.Level(best));
        const int range = 8;
        int bestD2 = range * range + 1;
        for (int dz = -range; dz <= range; dz++)
        for (int dx = -range; dx <= range; dx++)
        {
            int d2 = dx * dx + dz * dz;
            if (d2 >= bestD2) continue;
            int node = Walkable.NearestNode(x + dx, z + dz, y);
            if (node < 0) continue;
            best = node;
            bestD2 = d2;
        }
        return best >= 0 ? (Walkable.ColumnX(best), Walkable.ColumnZ(best), Walkable.Level(best)) : (x, z, y);
    }

    /// <summary>
    /// Indexes of the command's units that exist and belong to the commanding player, without duplicates, in
    /// the command's order. Routing units are left out: they do not take orders until they rally. So are
    /// beaten monsters, until the player has them ridden or recruited (see <see cref="MonsterSystem"/>), and a
    /// city-state town's guards and tribute caravans, which go about their own business (see <see cref="CityStateSystem"/>),
    /// and units aboard a boat, until it puts them ashore (see <see cref="BoatSystem"/>).
    /// </summary>
    /// <summary>Unit i's most hit points: its type's for its owner, and the Dusk Staff's and its relic's if it bears them.</summary>
    public int MaxHpOf(int i) =>
        Economy.MaxHp(Units.Owner[i], Content.Units[Units.Def[i]]) + (DuskTree.HasStaff(i) ? DuskTreeSystem.StaffHp : 0)
        + RelicHp(i) + (Nemeses.Any ? Nemeses.ExtraHp(i) : 0);

    /// <summary>The first relic unit i bears (a lair's prize, see <see cref="MonsterSystem"/>), or null. A hero may bear more: see <see cref="RelicsOf"/>.</summary>
    public Content.RelicDef? RelicOf(int i) => RelicIn(i, 0);

    /// <summary>Relics a hero can bear at once; any other unit bears one.</summary>
    public const int HeroRelicSlots = 3;

    /// <summary>How many relics unit i can bear: <see cref="HeroRelicSlots"/> for a hero, else 1.</summary>
    public int RelicSlotsOf(int i) => Content.Units[Units.Def[i]].Hero ? HeroRelicSlots : 1;

    private short[] RelicSlot(int slot) => slot switch { 0 => Units.Relic, 1 => Units.Relic2, _ => Units.Relic3 };

    /// <summary>The relic in unit i's slot (0 to <see cref="HeroRelicSlots"/> - 1), or null.</summary>
    public Content.RelicDef? RelicIn(int i, int slot)
    {
        int r = RelicSlot(slot)[i];
        return r > 0 ? Content.Relics[r - 1] : null;
    }

    /// <summary>The relics unit i bears, first slot first.</summary>
    public List<Content.RelicDef> RelicsOf(int i)
    {
        var list = new List<Content.RelicDef>(1);
        for (int s = 0; s < HeroRelicSlots; s++)
            if (RelicIn(i, s) is { } r) list.Add(r);
        return list;
    }

    /// <summary>True if unit i bears any relic.</summary>
    public bool BearsRelic(int i) => Units.Relic[i] != 0 || Units.Relic2[i] != 0 || Units.Relic3[i] != 0;

    /// <summary>True if unit i bears this relic.</summary>
    public bool Bears(int i, Content.RelicDef relic)
    {
        short r = (short)(relic.Index + 1);
        return Units.Relic[i] == r || Units.Relic2[i] == r || Units.Relic3[i] == r;
    }

    /// <summary>
    /// True if unit i can take up the relic now, as far as what it is goes: a fighting unit (it does damage, and is no
    /// worker) with a slot free, and a hero for a hero relic. Where it stands, and whether it is beaten, is for the caller.
    /// </summary>
    public bool CanBear(int i, Content.RelicDef relic)
    {
        var def = Content.Units[Units.Def[i]];
        if (def.Damage <= 0 || def.Role == UnitRole.Worker || (relic.Hero && !def.Hero) || Bears(i, relic)) return false;
        int slots = RelicSlotsOf(i);
        for (int s = 0; s < slots; s++)
            if (RelicSlot(s)[i] == 0) return true;
        return false;
    }

    /// <summary>Unit i takes up the relic into its first free slot (if <see cref="CanBear"/>) and gets its hit points at once. True if it did.</summary>
    public bool GiveRelic(int i, Content.RelicDef relic)
    {
        if (!CanBear(i, relic)) return false;
        for (int s = 0; s < HeroRelicSlots; s++)
        {
            var slot = RelicSlot(s);
            if (slot[i] != 0) continue;
            slot[i] = (short)(relic.Index + 1);
            break;
        }
        Units.Hp[i] = Math.Min(MaxHpOf(i), Units.Hp[i] + relic.Hp);
        return true;
    }

    /// <summary>Unit i lets go of every relic it bears (they are dropped or gone; the caller says which).</summary>
    internal void ClearRelics(int i) => Units.Relic[i] = Units.Relic2[i] = Units.Relic3[i] = 0;

    private int RelicSum(int i, Func<Content.RelicDef, int> of)
    {
        int sum = 0;
        if (Units.Relic[i] > 0) sum += of(Content.Relics[Units.Relic[i] - 1]);
        if (Units.Relic2[i] > 0) sum += of(Content.Relics[Units.Relic2[i] - 1]);
        if (Units.Relic3[i] > 0) sum += of(Content.Relics[Units.Relic3[i] - 1]);
        return sum;
    }

    /// <summary>Hit points the relics unit i bears add to its most.</summary>
    public int RelicHp(int i) => RelicSum(i, r => r.Hp);
    /// <summary>Damage the relics unit i bears add to each of its hits.</summary>
    public int RelicDamage(int i) => RelicSum(i, r => r.Damage);
    /// <summary>Armour the relics unit i bears add on every part.</summary>
    public int RelicArmour(int i) => RelicSum(i, r => r.Armour);
    /// <summary>Morale each of unit i's blows takes for the relics it bears.</summary>
    public int RelicFear(int i) => RelicSum(i, r => r.Fear);

    /// <summary>The web the relics unit i bears put on its blows (the first that has one), or null.</summary>
    public Units.WebDef? RelicWeb(int i)
    {
        for (int s = 0; s < HeroRelicSlots; s++)
            if (RelicIn(i, s)?.Web is { } web) return web;
        return null;
    }

    /// <summary>The power of this kind among the relics unit i bears (the first slot's if two had one), or null.</summary>
    public Content.RelicPowerDef? RelicPower(int i, Content.RelicPowerKind kind)
    {
        if (!BearsRelic(i)) return null;
        for (int s = 0; s < HeroRelicSlots; s++)
            if (RelicIn(i, s)?.Power is { } p && p.Kind == kind) return p;
        return null;
    }

    internal List<int> OwnedUnits(UnitsCommand c)
    {
        var result = new List<int>(c.Units.Length);
        var seen = new HashSet<int>();
        foreach (int id in c.Units)
        {
            int i = Units.IndexOf(id);
            if (i >= 0 && Units.Owner[i] == c.PlayerId && Units.Rout[i] == 0 && !Units.Subdued[i] && Units.Town[i] == 0 && Units.Company[i] >= 0 && Units.Aboard[i] == 0
                && Units.Penned[i] == 0 && Units.RunStage[i] == 0 && seen.Add(id)) result.Add(i);
        }
        return result;
    }
}
