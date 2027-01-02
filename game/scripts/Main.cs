using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.AI;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Replay;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The game: the start screen, then a match. A match generates a voxel world from the simulation core,
/// draws it and runs the simulation; mouse and keyboard controls are in <see cref="PlayerControl"/>. When
/// the match is over for you (you won, lost or surrendered, see <see cref="MatchSystem"/>), the clock stops,
/// the match's command log is saved as a replay (see <see cref="Replays"/>) and the end of match panel
/// (<see cref="MatchEndPanel"/>) leads back to the start screen.
///
/// Started with no command-line options, the game shows the start screen (<see cref="StartScreen"/>);
/// matches started from it have no terrain tool. With options, it starts a match at once as they say
/// (seed 1234 unless given, the computer player only with --ai), which is how the tests run it.
///
/// Command-line options (after "--"):
///   --menu               show the start screen even with other options (--seed and --player fill it in)
///   --ui-look=NAME       the UI's look for this run: timber, stone or crystal (see UiStyle); otherwise each
///                        faction's own
///   --replays=DIR        save replays in DIR instead of user://replays
///   --seed=N             world seed
///   --screenshot=PATH    render a few frames, save a PNG and quit (used for automated playtests)
///   --input="STEPS"      scripted mouse and keyboard input (see InputScript); with --input-file=PATH
///                        the steps come from a file. The script's "shot" steps save screenshots.
///   --draw=all           with --input: draw every frame, as a played game does. Without it a scripted run draws
///                        only the frames its screenshots are taken from and keeps a steady pace (see HoldFrame)
///   --cam-yaw=DEG --cam-pitch=DEG --cam-distance=M   starting camera view
///   --lighting=LEVEL     how much the lighting does for this run: low, medium, high (the default) or ultra (see
///                        LightingQuality); all but low only show with the Forward+ renderer
///   --grade=off          the picture as the renderer leaves it: no colour grade, no vignette (WorldLighting.Grade.cs)
///   --soft-focus=off     the far distance sharp even with the camera brought in close (WorldLighting.Focus.cs)
///   --debug-draw=MODE    draw one of the renderer's own debug views instead of the picture (Viewport.DebugDrawEnum:
///                        Sdfgi, SdfgiProbes, Ssao, Ssil, DirectionalShadowAtlas, ...), to see what the lighting is doing
///   --benchmark[=SECONDS] dig 100 blocks per second while slowly orbiting, log frame times and quit
///   --benchmark-digs=off  no digging in the benchmark (with --scenario, a big battle from the match runner's
///                         --battle --record, say: the scenario then plays on from where it was saved, not paused)
///   --benchmark-out=PATH  file the benchmark result line is appended to (default user://benchmark.txt)
///   --world=NxHxN         world size in blocks (default 768x128x768; the start screen picks 768 or 1024 across)
///   --terrain=LOOK        how the ground and water are drawn: lowpoly (the default; smoothed, flat-shaded land
///                         and water with soft waves, see LowPolyMesher), voxel (the old block look, the ground
///                         near the camera in blocks half the size, 0.25 m, its steps split in two: see
///                         Rts.Sim.World.FineTerrain) or blocks (whole blocks, 0.5 m, everywhere); the rules
///                         always run on whole blocks
///   --plants=off          with the low-poly ground, trees and bushes as voxels and no grass, flowers or
///                         stones on the ground (see LowPolyFoliage)
///   --buildings=voxel     draw timber walls, doors and roofs in fine voxels as before, not low-poly (see
///                         LowPolyBuildings; low-poly only goes with --terrain=lowpoly)
///   --dressing=off        no dressing round the low-poly buildings: the props of each one's trade, banners,
///                         flags and scaffolding on sites (see BuildingDressing)
///   --construction=off    building drawn as before: no blocks set in place, hoists, scaffolding in each people's
///                         style, scaffolding coming down or finishing flare (see ConstructionRenderer)
///   --styles=off          every low-poly building in plain boards under a hipped roof: no gable roofs, half-
///                         timbering, log walls or roof colours of each kind's own (see BuildingStyles)
///   --models=off          every building in low-poly blocks, none drawn as its sculpted model (see BuildingModels)
///   --models=cut          every sculpted model drawn cut up by its blocks, as a damaged building is, though it is
///                         whole: for checking that a cut model shows all the whole one does
///   --model-lod=off       every building model drawn as made however far away (see BuildingModels.LevelFrom)
///   --lod=off             draw every chunk as finely as the nearest (see ChunkRenderer): otherwise far trees
///                         and buildings are drawn in bigger voxels, and the horizon in plain blocks
///   --lod-reach=A,B,C     how far from the camera (metres) half-size ground, full detail and bigger voxels
///                         reach (default 90,100,250)
///   --map=PATH            load a saved map (RegionMap format) instead of generating one
///   --maps=DIR            keep handmade maps in DIR instead of user://maps (see Maps)
///   --net-map=NAME        with --net-host: host the match on the handmade map NAME from the maps folder (issue #429)
///   --map-editor[=NAME]   open the map editor (issue #389) on the saved map NAME, or on a map generated from --seed
///                         (--world sets its size)
///   --data=DIR            load the game data (factions.json, techs.json, buildings.json, units.json, roles.json,
///                         citystates.json) from DIR instead of the files built into the game; problems are
///                         printed and the game quits
///   --focus=WHERE         starting camera focus: centre, start0, start1, cavern, swamp, lava, dusk (the dusk
///                         tree) or X,Z in blocks
///   --blood=N             stain N columns around the camera focus with blood, and make every unit bleed
///                         (stress test for drawing blood)
///   --units=N             spawn N units of yours around the camera focus (stress test; all on one side,
///                         so they walk instead of fighting); otherwise a small group of every unit type
///                         that is trained (not the forms units evolve into) stands at each start area,
///                         a wolf lair lies on the way from each start area to the map centre, and each
///                         city-state has a town (with a lair of its own) about as far from every start
///   --goods=N             every town hall starts with N more of every good, and its player with N more mana
///                         (for trying things out)
///   --houses=N            N finished houses of yours behind your town hall (the start has more people than
///                         room, so this makes room to try out training and hiring)
///   --raid=N              N of player 1's sappers stand beside your house nearest your start (with --houses)
///                         and are ordered to knock it down (to try out rebuild orders)
///   --music-demo=PATH     write two minutes of the music to a WAV file at PATH, rising through a made-up battle with
///                         its stingers and easing back (Sound/MusicDemo.cs), print its levels and quit
///   --battle=N            two armies of N soldiers each (every soldier type matches start with, in turn) face each other at
///                         the camera focus, yours to the west, with an enemy house to the north; both sides
///                         have 500 mana, so the mages can cast
///   --lineup              every unit type each of the first two players can have (its faction's own, the
///                         shared ones, monsters, caravans and mercenaries) stands in a row at the camera
///                         focus, player 0's north of player 1's and too far apart to fight; no usual start
///   --dusk-party=N        N of each of your soldier types (and two of each healer, if your faction heals the
///                         dusk tree) stand fifteen columns from the dusk tree, out of its warden's reach
///   --xp=N                your units start with N experience (150 is enough for Settlers to evolve)
///   --player=N            play as player N: 0 (the default) is the Settlers at start0, 1 the Orcs at start1
///   --ai                  the other players in the match are computer players (see AiPlayer)
///   --ai-level=L          how well they play: easy, normal (the default), hard or classic (see AiLevel)
///   --ai-levels=A,B,..    each computer player's level, in player order (--ai-level for any not given)
///   --players=N           a map with a start for each of N sides (2 to 7, default 2): a free-for-all
///   --teams=T0,T1,..      each player's team, in player order: players on one team are allies (see
///                         Rts.Sim.AllianceSystem), sharing sight and winning together; 0,1,0,1 is two against two
///   --daynight[=off]      day, night and weather (see Rts.Sim.Conditions): night, bad weather and mist shorten
///                         sight and make ranged shots miss. A match started from the command line has them only
///                         with --daynight or --time-of-day; on the start screen they are ticked unless --daynight=off
///   --dominion[=off]      the old ruins are ancient sites, and holding more than half of them for 3 minutes wins
///                         (see Rts.Sim.World.DominionSystem). A match started from the command line has it only with
///                         --dominion; on the start screen it is ticked unless --dominion=off
///   --awakening[=off]     the dark power under the Heartscar wakes late in the match, spreading corrupted ground
///                         and sending broods of corrupted beasts at everyone (see Rts.Sim.World.AwakeningSystem). A
///                         match started from the command line has it only with --awakening; on the start screen it
///                         is ticked unless --awakening=off
///   --survival[=off]      Survival: you alone hold your town against growing waves of the wild until it falls (see
///                         Rts.Sim.World.SurvivalSystem). Off unless given, on the start screen too
///   --landfall[=off]      the Landfall start: every side but the natives comes ashore by ship and builds its first
///                         town hall (see Rts.Sim.World.LandfallSystem). Off unless given, on the start screen too
///   --awaken=N            with the Awakening on, the dark power is at stage N (1 to 3) from the first tick
///   --omen=ID             the omen of the waking with that id in data/omens.json (falling_star, beasts_flee,
///                         folk_flee, eclipse) comes 5 seconds into the match (see Rts.Sim.World.OmenSystem)
///   --events[=off]        world events: a great starfall, a migration, a blood moon or a travelling fair now and
///                         then, each announced ahead (see Rts.Sim.World.WorldEventSystem). On the start screen it
///                         is ticked unless --events=off; a match from the command line has them only with --events
///   --event=ID            the world event with that id in data/events.json (great_starfall, great_migration,
///                         blood_moon, travelling_fair) is announced 5 seconds into the match
///   --great-work          your faction's great work stands finished in the deep caves' chamber nearest your
///                         start, in a hall dug out for it, its clock running (see Rts.Sim.World.AscendancySystem)
///   --lights=N            N torches around your town hall and a campfire south of it, all finished
///   --time-of-day=H       the match starts at hour H (0 to 24; 8 is morning, 13 noon, 19.5 dusk, 0 midnight),
///                         with day and night on
///   --weather=W           the weather is W (clear, cloudy, rain, storm or fog) for the first day of the match,
///                         or, with day and night off, the sky only looks it
///   --mission=ID          play the story mission with that id (data/missions.json, see Rts.Sim.World.CampaignSystem) at
///                         once, as its Play button on the start screen's Campaign list does
///   --tutorial            the tutorial's steps panel (issue #402; the start screen's Tutorial button also sets up
///                         its match: one easy computer rival and fog of war)
///   --test-mode           test mode (see TestPanel): the test panel, cheats and saving scenarios; also a
///                         tickbox on the start screen
///   --scenario=PATH       start from a saved scenario (a test mode match's command log), played back to the
///                         moment it was saved, paused
///   --scenarios=DIR       save and list scenarios in DIR instead of user://scenarios
///   --load=PATH           carry on with a saved game (issue #379): played back to where it was saved, paused
///   --saves=DIR           save and list saved games in DIR instead of user://saves
///   --autosave=off        no autosave every five minutes of a match
///   --sound=on|quiet|off  the volume for this run, not saved (F12 and the Sound button step it in a match; see Sound/Sounds;
///                        the Options panel, F11, has a volume slider and the graphics and camera options: GameSettings)
///   --hints              first-time hints in a scripted run too (they are off there), none counted seen
///   --edge-scroll        edge scrolling in a scripted run too (it is off there, so the mouse can't scroll the view)
///   --detail[=off]        detailed, animated units near the camera (on unless =off; F7 toggles it in a match;
///                         see Detail/DetailedUnits)
///   --detail-distance=M   how near the camera (metres, default 40) units are drawn detailed
///   --detail-near=M       how near the camera (metres, default 16) sculpted units are drawn in their finest voxels;
///                         --detail-fine=off draws them no finer than the middle level
///                         --streaks=off leaves out the streak a rigged unit's weapon leaves in the air as it cuts
///                         --beasts=off draws the beasts on four legs in one stiff piece, as before they had bones
///                         --wings=off holds wings on the back (the Fey's) still, as before they had bones
///                         --downs=off leaves units knocked off their feet standing where they are (UnitRenderer.Downs.cs); --lab-down=SECONDS is how long --lab=down has each down
///                         --panic=off leaves units whose nerve breaks walking away as if nothing were the matter (UnitRenderer.Panic.cs)
///                         --ails=off only turns those off balance from side to side, and shows nothing on the winded, the sick, the cold and the blinded (UnitRenderer.Ails.cs)
///                         --chores=off leaves soldiers standing between fights: no wounds bound, torches thrown, doors kicked in or talk (UnitRenderer.Chores.cs)
///                         --hunters=off leaves hunters without a bow, standing by the deer until it drops, its meat gone into a sack (UnitRenderer.Hunters.cs)
///                         --snares=off shows nothing on units caught in a web and only a wobble on those held by roots (UnitRenderer.Snares.cs)
///                         --hive=off leaves the Deepfolk walking out of the ground they burst from and only shuddering as they molt (UnitRenderer.Hive.cs)
///                         --rooting=off leaves treants that take root just standing there (UnitRenderer.Rooting.cs)
///                         --arrivals=off has units be there, changed or aboard at once, not walk out, climb out or jump (UnitRenderer.Arrivals.cs)
///                         --burns=off shows nothing on units that fire burns, as before (UnitRenderer.Burns.cs)
///                         --camp-folk=off leaves the camps of companies, bands and quest givers and the fair without their people (ItemRenderer.Folk.cs)
///                         --gore=off leaves blood off bodies and weapons, and the wounded walking and standing as the whole do (Detail/DetailedUnits.Gore.cs)
///                         --tails=off holds tails (the lizardfolk's, ratfolk's, dragon's) as the models have them, and a shed one is just gone (Detail/DetailedUnits.Tails.cs)
///                         --moves=off shows bosses' telegraphed moves only as the ring on the ground, not in their bodies
///                         --maws=off draws the rockmaws as the plain model sinking into the ground (Detail/DetailedUnits.Maws.cs)
///                         --rider-arms=off draws riders in one piece from the saddle up, as before their arms were their own
///                         --sabres=off leaves the outriders with the empty hands they are modelled with
///                         --elbows=off draws units just where the rules have them, in and through each other
///                         --astride=off holds a rider astride a neck (the giant rider's orc) as the model has him
///                         --crawlers=off does the same for those on many legs (the Deepfolk, the giant spider and crab)
///                         (see Detail/DetailedUnits.Beasts.cs)
///                         --parries=off draws every blow in close getting through, as before blows met weapons and
///                         shields (see UnitRenderer.Meetings.cs)
///   --golems=N            N stone golems with orc riders (scenery, not units of the rules) north-east of the
///                         camera focus, to look at and measure detailed models (--golem-yaw=DEGREES turns them)
///   --showcase[=X,Z]      a golem, orcs and wolves (scenery, in player 1's colour) at block (X, Z), by default
///                         six columns east and twelve south of the camera focus (see Detail/Sculpted)
///   --poses[=X,Z]         every unit type whose model has arms of its own (see Detail/Sculpted.Limbs), striking over
///                         and over (scenery, in player 1's colour) in rows of ten facing south from block (X, Z), by
///                         default four columns south of the camera focus, those with a shield blocking a blow
///                         between their own (issue #352)
///   --lab=MODE[:M,M...]   unit models put through their motions (scenery, in player 1's colour) in a row facing
///                         south, four columns south of the camera focus: MODE is idle, walk, fly (on the wing,
///                         diving now and then), land (landing, walking and taking off again), strike, work
///                         (hammering, chopping, hoeing and fishing, one after another along the row), die, cut
///                         (limbs held out and tinted, to see how a model is cut), bend (a rigged model put through
///                         its joints, each part tinted, to see what goes with which bone) or reel (standing,
///                         walking, fighting, blocking, struck and dying in turn); with no models named,
///                         every fighting unit type's; on level ground if there is any within 48 columns;
///                         --lab-speed=N walks them at N blocks a second rather than four
///   --hud=off             nothing drawn over the world (for captures)
///   --falls[=X,Z]         unit models dying over and over (scenery, in player 1's colour) in rows of eight facing
///                         south from block (X, Z), by default four columns south of the camera focus: rocked by a
///                         blow, then falling back, forwards, onto the side, or with the head struck off, in turn
///   --keeps=N             N detailed stone castles (scenery, not buildings of the rules) on flat ground round the
///                         camera focus, the first one next to it (see Detail/DetailedKeep); --keep-lod=off draws
///                         them all at full detail however far away
///   --fog[=off]           fog of war (see FogOfWar): a match started from the command line has it only with
///                         --fog, and on the start screen it is ticked unless --fog=off
/// A match from the usual start is recorded as it is played and saved as a replay at its end; --map,
/// --units, --battle, --lineup, --goods, --houses, --raid and --xp set a match up otherwise, so it is not.
/// </summary>
public partial class Main : Node3D
{
    private int WorldX = Rts.Sim.World.RegionGenerator.DefaultSize, WorldY = Rts.Sim.World.RegionGenerator.DefaultHeight,
        WorldZ = Rts.Sim.World.RegionGenerator.DefaultSize;

    /// <summary>Most simulation ticks run in one frame; at 4x on a slow frame the game slows down instead.</summary>
    private const int MaxTicksPerFrame = 8;

    /// <summary>Options that set a match up other than the usual start, so that its log would not replay it.</summary>
    private static readonly string[] TestSetups = { "map", "units", "battle", "duels", "lineup", "goods", "houses", "raid", "xp", "weather", "lights", "blood", "dusk-party", "great-work", "awaken", "omen", "event" };

    private Dictionary<string, string> _args = new();
    private ContentDb _content = null!;
    // The match being played and everything that belongs to it, or null (the start screen).
    private Node3D? _match;
    private MatchSetup? _setup;
    private StartScreen? _startScreen;
    /// <summary>The map editor while it is open (issue #389), and the start screen's choices to go back to.</summary>
    private MapEditorScreen? _editor;
    private MatchSetup? _editorFrom;
    private int _editorFrames;
    /// <summary>The hash of the handmade map the match is played on, as loaded (see <see cref="CommandLog.MapHash"/>).</summary>
    private ulong _mapHash;
    // A match about to start, once the start screen has had a frame to say so.
    private MatchSetup? _starting;
    private int _startFrames;
    private MatchEndPanel? _endPanel;
    private bool _ended;
    private string? _replayPath;
    private string _noReplay = "";
    private Action<Command> _issue = null!;
    // A saved scenario the next match starts from, played back to where it was saved.
    private CommandLog? _scenario;
    private TestPanel? _testPanel;
    /// <summary>The tutorial's steps panel, in a match from the start screen's Tutorial button (issue #402).</summary>
    private TutorialPanel? _tutorial;
    /// <summary>The story mission's panel, in a mission's match (see Rts.Sim.World.CampaignSystem).</summary>
    private MissionPanel? _mission;
    private const string ScenarioFolder = "user://scenarios";
    // A saved game being played back to where it was saved (issue #379), a few ticks a frame, and the screen saying so.
    private MatchResume? _resume;
    private CanvasLayer? _resumeScreen;
    private Label? _resumeText;
    private ProgressBar? _resumeBar;
    // A saved game played back, for the next match to carry on from.
    private MatchResume? _resumed;
    /// <summary>A match autosaves every this many ticks of match time (five minutes).</summary>
    private const long AutosaveTicks = 5 * 60 * Simulation.TicksPerSecond;
    private long _nextAutosave;
    // A replay being watched: the log playing back, its file and comment line, the bar with its controls, and the tick
    // Skip is heading for. The start screen's choices to go back to, and a replay about to start once the screen says so.
    private ReplayPlayback? _playback;
    private ReplayPlayback? _watching;
    private string? _watchPath;
    private string _watchComment = "";
    private ReplayBar? _replayBar;
    private long _skipTo;
    private MatchSetup? _menuSetup;
    private string? _watchNext;
    private int _watchFrames;

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private ActionCamera _actionCam = null!;
    private ChunkRenderer _chunks = null!;
    private TerrainMaterials _terrain = null!;
    private FogOfWar _fog = null!;
    private WorldLighting _lighting = null!;
    private Ambience _ambience = null!;
    private Atmosphere _atmosphere = null!;
    private OuterSea _outerSea = null!;
    private UnitRenderer _unitRenderer = null!;
    /// <summary>Where units stand under the trees, for see-through canopies; null with --canopy=off.</summary>
    private CanopyMask? _canopy;
    private SelectionRenderer _selectionRenderer = null!;
    private GhostRenderer _ghostRenderer = null!;
    private CombatRenderer _combatRenderer = null!;
    private BloodRenderer _bloodRenderer = null!;
    private BurrowRenderer _burrowRenderer = null!;
    private WaveBlastRenderer _waveBlastRenderer = null!;
    private WakeRenderer _wakeRenderer = null!;
    private SplashRenderer _splashRenderer = null!;
    private GrappleRenderer _grappleRenderer = null!;
    private KrakenRenderer _krakenRenderer = null!;
    private OozeRenderer _oozeRenderer = null!;
    private MimicRenderer _mimicRenderer = null!;
    private CorruptionRenderer _corruptionRenderer = null!;
    private IceRenderer _iceRenderer = null!;
    private SmokeRenderer _smokeRenderer = null!;
    private LocustRenderer _locustRenderer = null!;
    /// <summary>The locust swarm's look, for scripted checks.</summary>
    public static LocustRenderer? Locusts { get; private set; }
    private SiegeRenderer _siegeRenderer = null!;
    private ItemRenderer _itemRenderer = null!;
    private PenRenderer _penRenderer = null!;
    private FieldWorksRenderer _worksRenderer = null!;
    private FieldRenderer _fieldRenderer = null!;
    private BuildingDressing _dressing = null!;
    private ConstructionRenderer _construction = null!;
    private DoorRenderer _doors = null!;
    private TownLife _townLife = null!;
    private bool _lifeCheck;
    private int _lifeFrame, _lifeChecks, _lifeChanged;
    private OreRenderer _oreRenderer = null!;
    private TownSiteRenderer _townSiteRenderer = null!;
    private SpecialityRenderer _specialityRenderer = null!;
    private BountyRenderer _bountyRenderer = null!;
    private NemesisRenderer _nemesisRenderer = null!;
    private UnitIcons _unitIcons = null!;
    private FallingRenderer _fallingRenderer = null!;
    private SpellRenderer _spellRenderer = null!;
    /// <summary>The ground that magic moves, as it is drawn, once a match is on.</summary>
    public SpellRenderer? GroundMagic => _match != null ? _spellRenderer : null;
    private Sound.Sounds _sounds = null!;
    private PlayerControl _control = null!;
    private Hud _hud = null!;
    private GameClock _clock = new();
    private HeightSlice _slice = null!;
    private InputScript? _script;
    // --draw=all: a scripted run that draws every frame (see HoldFrame).
    private bool _drawEveryFrame;
    private readonly List<(int Owner, int Id)> _spawned = new();
    private readonly List<AiPlayer> _computer = new();
    private string? _screenshotPath;
    private int _frames;
    private double _accumulator;
    private Benchmark? _benchmark;

    /// <summary>The match's simulation, or null while the start screen shows.</summary>
    public Simulation? Sim => _match != null ? _sim : null;
    /// <summary>The match's lighting, for scripted runs.</summary>
    public WorldLighting? Lighting => _match != null ? _lighting : null;
    /// <summary>The match being played is over for you (see <see cref="EndMatch"/>).</summary>
    public bool MatchEnded => _match != null && _ended;
    /// <summary>A replay being watched has played to the end of its match.</summary>
    public bool ReplayEnded => _match != null && _playback is { AtEnd: true };
    public string? ScreenshotPath => _screenshotPath;

    public override void _Ready()
    {
        _args = ParseArgs();
        if (_args.TryGetValue("music-demo", out var demoPath))
        {
            // The music rising and easing through a made-up battle, written to a WAV file (no match, no sound card).
            GD.Print(Sound.MusicDemo.Write(demoPath));
            GetTree().Quit();
            return;
        }
        TooltipWrap.Install(GetTree());
        UiStyle.Override = _args.TryGetValue("ui-look", out var look) ? look : null;
        _args.TryGetValue("screenshot", out _screenshotPath);
        Maps.Use(_args.TryGetValue("maps", out var mapsDir) ? mapsDir : null);
        if (_args.TryGetValue("world", out var size))
        {
            var parts = size.Split('x');
            if (parts.Length == 3 && int.TryParse(parts[0], out var wx) && int.TryParse(parts[1], out var wy) && int.TryParse(parts[2], out var wz))
                (WorldX, WorldY, WorldZ) = (wx, wy, wz);
        }

        try
        {
            _content = _args.TryGetValue("data", out var dataDir) ? ContentLoader.LoadDirectory(dataDir) : ContentDb.Default;
        }
        catch (ContentException e)
        {
            GD.PrintErr(e.Message);
            SetProcess(false);
            GetTree().Quit(1);
            return;
        }
        if (_args.TryGetValue("input-file", out var inputFile))
            _script = new InputScript(System.IO.File.ReadAllText(inputFile));
        else if (_args.TryGetValue("input", out var input))
            _script = new InputScript(input);
        _drawEveryFrame = _args.TryGetValue("draw", out var draw) && draw == "all";
        // The Options panel's choices (issue #398): scripted, screenshot and benchmark runs keep to the defaults
        // and save nothing, so what they show doesn't depend on what a player picked.
        GameSettings.Init(useSaved: _script == null && _screenshotPath == null && !_args.ContainsKey("benchmark"));
        GameSettings.EdgeScrollTest = _args.ContainsKey("edge-scroll");
        if (_args.ContainsKey("hints")) GameSettings.ForceHints();
        if (_args.TryGetValue("lighting", out var lightingArg) && Enum.TryParse<LightingQuality>(lightingArg, ignoreCase: true, out var lightingQuality))
            GameSettings.ForceLighting(lightingQuality);
        if (_args.TryGetValue("grade", out var gradeArg)) WorldLighting.GradeWanted = gradeArg != "off";
        if (_args.TryGetValue("soft-focus", out var focusArg)) WorldLighting.SoftFocusWanted = focusArg != "off";
        if (_args.TryGetValue("debug-draw", out var debugDraw) && Enum.TryParse<Viewport.DebugDrawEnum>(debugDraw, ignoreCase: true, out var debugMode))
            GetViewport().DebugDraw = debugMode;
        // The player's hotkeys, kept the same way, and the node that turns each key pressed into its action's.
        KeyBindings.Init(GameSettings.UseSaved);
        AddChild(new KeyRemap { Name = "KeyRemap" });

        ulong? seed = _args.TryGetValue("seed", out var s) && ulong.TryParse(s, out var v) ? v : null;
        int player = _args.TryGetValue("player", out var ps) && int.TryParse(ps, out var p) && p >= 0 && p < Simulation.WildPlayer ? p : 0;
        bool? fog = _args.TryGetValue("fog", out var fs) ? fs is not ("off" or "0" or "false") : null;
        var level = _args.TryGetValue("ai-level", out var ls) && Enum.TryParse<AiLevel>(ls, ignoreCase: true, out var l) ? l : AiLevel.Normal;
        bool? dayNight = _args.TryGetValue("daynight", out var ds) ? ds is not ("off" or "0" or "false")
            : _args.ContainsKey("time-of-day") ? true : null;
        bool test = _args.ContainsKey("test-mode");
        // --ai-leader=vessa,bram: each player's leader if a computer plays it, in player order (an id, random or none).
        string?[]? leaders = _args.TryGetValue("ai-leader", out var lds)
            ? Array.ConvertAll(lds.Split(','), x => x.Trim() == "none" ? "" : x.Trim() == "random" || _content.Leader(x.Trim()) != null ? x.Trim() : null)
            : null;
        // --teams=0,1,0,1: each player's team, in player order (as the match runner takes it); those on one team are allies.
        int[]? teams = _args.TryGetValue("teams", out var tms)
            ? Array.ConvertAll(tms.Split(','), t => int.TryParse(t.Trim(), out var n) ? n : 0)
            : null;
        // --factions=orcs,orcs: each player's faction, in player order (as the match runner takes it).
        string?[]? factions = _args.TryGetValue("factions", out var fcs)
            ? Array.ConvertAll(fcs.Split(','), f => _content.TryGetFaction(f.Trim(), out _) ? f.Trim() : null)
            : null;
        bool? dominion = _args.TryGetValue("dominion", out var dms) ? dms is not ("off" or "0" or "false") : null;
        bool? awakening = _args.TryGetValue("awakening", out var aws) ? aws is not ("off" or "0" or "false") : _args.ContainsKey("awaken") ? true : null;
        bool landfall = _args.TryGetValue("landfall", out var lfs) && lfs is not ("off" or "0" or "false");
        bool survival = _args.TryGetValue("survival", out var svs) && svs is not ("off" or "0" or "false");
        // --events[=off]: world events (great starfall, migration, blood moon, travelling fair; see
        // Rts.Sim.World.WorldEventSystem). On by default on the start screen, off for a match from the command line
        // unless given; --event=ID brings it on too.
        bool? worldEvents = _args.TryGetValue("events", out var evs) ? evs is not ("off" or "0" or "false") : _args.ContainsKey("event") ? true : null;
        // --automation=off|on: start with your workers automatic and a Growth governor in your town hall (issue
        // #325). On by default from the start screen; off by default for a match started from the command line.
        bool? automation = _args.TryGetValue("automation", out var aus) ? aus is not ("off" or "0" or "false") : null;
        // --players=N: a map with a start for each of N sides, a free-for-all (issue #342); --ai-levels=hard,easy,...:
        // each computer player's level, in player order (--ai-level for any not given).
        int players = _args.TryGetValue("players", out var pls) && int.TryParse(pls, out var pn)
            ? Math.Clamp(pn, 2, Rts.Sim.World.RegionGenerator.MaxStarts) : 2;
        AiLevel[]? levels = _args.TryGetValue("ai-levels", out var als)
            ? Array.ConvertAll(als.Split(','), a => Enum.TryParse<AiLevel>(a.Trim(), ignoreCase: true, out var al) ? al : level)
            : null;
        if (_args.TryGetValue("load", out var loadPath))
        {
            if (!BeginResume(loadPath))
            {
                SetProcess(false);
                GetTree().Quit(1);
            }
            return;
        }
        if (_args.TryGetValue("scenario", out var scenarioPath))
        {
            _scenario = ReadScenario(scenarioPath);
            if (_scenario == null)
            {
                SetProcess(false);
                GetTree().Quit(1);
                return;
            }
        }
        if (_args.TryGetValue("map-editor", out var editorMap))
        {
            var from = new MatchSetup(seed ?? 1234UL, player, Computer: true, Fog: true, Size: WorldX == WorldZ ? WorldX : 0,
                Map: editorMap.Length > 0 && editorMap != "true" ? editorMap : null);
            OpenEditor(from);
        }
        else if (_scenario != null)
            StartMatch(new MatchSetup(_scenario.Seed, player, _args.ContainsKey("ai"), _scenario.Fog, level, _scenario.DayNight, TestMode: true,
                Dominion: _scenario.Dominion, Awakening: _scenario.Awakening), fromMenu: false);
        else if (_args.ContainsKey("net-host") || _args.ContainsKey("net-join") || _args.ContainsKey("net-watch"))
        {
            // A networked match from the command line (issue #382): --net-host waits in the lobby and starts the
            // match once --net-peers (2) PCs in all are in; --net-join=ADDRESS[:PORT] joins one; --net-watch=ADDRESS[:PORT]
            // watches one as a spectator (issue #409).
            // --net-map=NAME hosts it on the handmade map NAME from the maps folder, a side for each start (issue #429).
            string? netMap = _args.TryGetValue("net-map", out var nm) && nm != "true" ? nm : null;
            if (netMap != null)
            {
                if (Maps.Load(netMap, out var netMapProblem) is { } hostedMap) players = hostedMap.Starts.Count;
                else
                {
                    GD.PrintErr($"Could not load the map {netMap}: {netMapProblem}");
                    netMap = null;
                }
            }
            var hosted = new MatchSetup(seed ?? StartScreen.RandomSeed(), player, Computer: true, Fog: fog ?? true, level, DayNight: dayNight ?? true, false,
                dominion ?? true, awakening ?? true, factions, WorldX == WorldZ ? WorldX : 0, automation ?? true, players, levels, netMap, Landfall: landfall, WorldEvents: worldEvents ?? true);
            int peers = _args.TryGetValue("net-peers", out var nps) && int.TryParse(nps, out var np) ? np : 2;
            ShowLobby(hosted, _args.TryGetValue("net-join", out var address) ? address : null, autoStart: peers - 1,
                watch: _args.ContainsKey("net-watch"));
        }
        else if (_args.Count == 0 || _args.ContainsKey("menu"))
            ShowStartScreen(new MatchSetup(seed ?? StartScreen.RandomSeed(), player, Computer: true, Fog: fog ?? true, level, DayNight: dayNight ?? true, test, dominion ?? true, awakening ?? true, factions,
                WorldX == WorldZ ? WorldX : 0, automation ?? true, players, levels, Landfall: landfall, Survival: survival, Leaders: leaders, WorldEvents: worldEvents ?? true, Teams: teams));
        else if (_args.TryGetValue("mission", out var missionId) && _content.Mission(missionId) is { } missionDef)
            StartMatch(MatchSetup.ForMission(missionDef, seed ?? 1234UL), fromMenu: false);
        else
            StartMatch(new MatchSetup(seed ?? 1234UL, player, _args.ContainsKey("ai"), Fog: fog ?? false, level, DayNight: dayNight ?? false, test, dominion ?? false, awakening ?? false, factions,
                Automation: automation ?? false, Players: players, Levels: levels, Tutorial: _args.ContainsKey("tutorial"), Landfall: landfall, Survival: survival,
                Leaders: leaders, WorldEvents: worldEvents ?? false, Teams: teams), fromMenu: false);
    }

    public override void _Process(double delta)
    {
        long workStart = Stopwatch.GetTimestamp();
        _script?.Update(this);
        // A scripted run draws only the frames a screenshot is taken from: see HoldFrame.
        if (_script != null && !_drawEveryFrame)
        {
            RenderingServer.RenderLoopEnabled = _script.WantsDrawing;
            // What a screenshot shows of the land is finished first, whatever the PC's speed.
            ChunkRenderer.Settling = _script.WantsDrawing;
        }
        else if (_script != null) RenderingServer.RenderLoopEnabled = !_script.DrawingOff;
        if (_resume != null)
        {
            ContinueResume();
        }
        else if (_highlightsNext != null)
        {
            ContinueHighlights();
        }
        else if (_watchNext != null && --_watchFrames <= 0)
        {
            string path = _watchNext;
            _watchNext = null;
            if (!BeginWatch(path)) _startScreen?.ShowFailed($"Could not watch {System.IO.Path.GetFileName(path)}: see the log.");
        }
        else if (_starting != null && --_startFrames <= 0)
        {
            var setup = _starting;
            _starting = null;
            _startScreen?.QueueFree();
            _startScreen = null;
            StartMatch(setup, fromMenu: true);
        }
        else if (_match != null)
        {
            RunMatch(delta, workStart);
        }
        else if (_editorFrom != null && _editor == null && --_editorFrames <= 0)
        {
            OpenEditor(_editorFrom);
        }

        if (_script != null)
        {
            if (_script.Finished) GetTree().Quit(0);
            else if (!_drawEveryFrame) HoldFrame(workStart);
        }
        else if (_screenshotPath != null && (_match != null || _editor != null) && ++_frames == 10)
        {
            bool ok = SaveScreenshot(_screenshotPath);
            GetTree().Quit(ok ? 0 : 1);
        }
    }

    /// <summary>Frames a second of a scripted run that does not draw every frame, with the world showing.</summary>
    private const int ScriptWorldFps = 7;
    /// <summary>The same on the start screen and its panels, where there is no world to draw.</summary>
    private const int ScriptMenuFps = 30;

    /// <summary>
    /// Keeps a scripted run's frames at the pace its scripts were written to. Drawing the world without a graphics
    /// card takes over a second a frame, and nearly all of a scripted run's frames are never looked at, so only
    /// the frames a screenshot is taken from are drawn (<see cref="InputScript.WantsDrawing"/>). Left at that, the
    /// frames would come many times faster and each would carry less of the match with it: the scripts count
    /// frames ("wait 5") knowing that a frame with the world showing takes the engine's longest step, 8 physics
    /// steps or 2/15 s of the match, which any frame slower than that gets. So a frame that is not drawn is held
    /// until it has lasted 1/7 s, just over that step, and gets the same; on the start screen, where frames were
    /// quick already, until 1/30 s. --draw=all turns both off.
    /// </summary>
    private void HoldFrame(long frameStart)
    {
        int fps = _match != null || _editor != null ? ScriptWorldFps : ScriptMenuFps;
        long left = frameStart + Stopwatch.Frequency / fps - Stopwatch.GetTimestamp();
        if (left > 0) System.Threading.Thread.Sleep(TimeSpan.FromSeconds((double)left / Stopwatch.Frequency));
    }

    /// <summary>Shows the start screen, filled in with <paramref name="setup"/>; Start match starts the match it sets up.</summary>
    private void ShowStartScreen(MatchSetup setup)
    {
        var screen = new StartScreen { Name = "StartScreen" };
        AddChild(screen);
        screen.Init(_content, setup);
        _menuSetup = setup;
        screen.ShowSaves(Replays.ListSaves(SavesDir));
        screen.ShowReplays(Replays.ListReplays(ReplaysDir));
        screen.WatchPressed += path =>
        {
            if (_starting != null || _resume != null || _watchNext != null || _highlightsNext != null) return;
            QueueWatch(path);
        };
        screen.ShowMaps(Maps.List());
        screen.EditorPressed += chosen =>
        {
            if (_starting != null || _editorFrom != null) return;
            screen.ShowLoadingText(chosen.Map != null ? $"Opening {chosen.Map} in the map editor…" : $"Making world {chosen.Seed} for the map editor…");
            _editorFrom = chosen;
            _editorFrames = 2; // let the message be drawn before the world is made
        };
        screen.ContinuePressed += path =>
        {
            if (_starting != null || _resume != null) return;
            if (!BeginResume(path)) screen.Say($"Could not carry on with {System.IO.Path.GetFileName(path)}: see the log.");
        };
        screen.LookChanged += chosen =>
        {
            if (_starting != null) return;
            screen.QueueFree();
            ShowStartScreen(chosen);
        };
        screen.StartPressed += chosen =>
        {
            if (_starting != null) return;
            screen.ShowLoading(chosen.Seed);
            _starting = chosen;
            _startFrames = 2; // let the loading message be drawn before the world is made
        };
        // Multiplayer (issue #382): host these choices, or join a match someone else hosts.
        screen.HostPressed += chosen => { if (_starting == null) ShowLobby(chosen, null); };
        screen.JoinPressed += (address, chosen) => { if (_starting == null) ShowLobby(chosen, address); };
        screen.WatchNetPressed += (address, chosen) => { if (_starting == null) ShowLobby(chosen, address, watch: true); };
        _startScreen = screen;
    }

    /// <summary>
    /// Opens the map editor (issue #389, see <see cref="MapEditorScreen"/>) in place of the start screen: on the handmade
    /// map <paramref name="origin"/> picks, or on a map generated from its seed and size. Back goes to the start screen
    /// with the same choices (and the map last saved picked).
    /// </summary>
    private void OpenEditor(MatchSetup origin)
    {
        _startScreen?.QueueFree();
        _startScreen = null;
        _editorFrom = origin;
        Rts.Sim.World.RegionMap? map = null;
        string name = "new_map";
        if (origin.Map != null)
        {
            map = Maps.Load(origin.Map, out var problem);
            if (map == null) GD.PrintErr($"Could not open the map {origin.Map}: {problem}");
            else name = origin.Map;
        }
        if (map == null)
        {
            int size = origin.Size > 0 ? origin.Size : WorldX;
            map = Rts.Sim.World.RegionGenerator.Generate(origin.Seed, size, WorldY, size);
            name = $"seed_{origin.Seed}";
        }
        var editor = new MapEditorScreen { Name = "MapEditor" };
        AddChild(editor);
        editor.Init(_content, map, name);
        editor.BackPressed += () =>
        {
            var back = origin with { Map = Rts.Sim.Replay.CommandLog.IsMapName(editor.MapName) && Maps.Load(editor.MapName, out _) != null ? editor.MapName : origin.Map };
            editor.QueueFree();
            _editor = null;
            _editorFrom = null;
            ShowStartScreen(back);
        };
        _editor = editor;
    }

    /// <summary>
    /// Makes the world and sets the match up: from the start screen's choices, or from the command line
    /// (whose other options apply either way).
    /// </summary>
    private void StartMatch(MatchSetup setup, bool fromMenu)
    {
        _setup = setup;
        PlayerControl.LocalPlayer = setup.Player;
        PlayerControl.TerrainTool = !fromMenu || setup.TestMode;
        GameClock.Fast = setup.TestMode;
        _clock = new GameClock();
        _accumulator = 0;
        _match = new Node3D { Name = "Match" };
        AddChild(_match);

        var loadTimer = Stopwatch.StartNew();
        var scenario = _scenario;
        _scenario = null;
        var resumed = _resumed;
        _resumed = null;
        var watching = _watching;
        _watching = null;
        _playback = watching;
        if (watching != null)
        {
            // A replay: the match as its log sets it up, played back by the replay (see ReplayPlayback).
            _sim = watching.Sim;
            (WorldX, WorldY, WorldZ) = (_sim.World.SizeX, _sim.World.SizeY, _sim.World.SizeZ);
            PlayerControl.TerrainTool = false;
            GameClock.Fast = true; // 8x too
            _clock = new GameClock();
            _skipTo = 0;
        }
        else if (NetSimulation() is { } netSim) _sim = netSim; // a networked match: the host's setup (issue #382)
        else if (resumed != null)
        {
            _sim = resumed.Sim;
            (WorldX, WorldY, WorldZ) = (_sim.World.SizeX, _sim.World.SizeY, _sim.World.SizeZ);
        }
        else if (scenario != null)
        {
            _sim = scenario.CreateSimulation(_content);
            (WorldX, WorldY, WorldZ) = (_sim.World.SizeX, _sim.World.SizeY, _sim.World.SizeZ);
        }
        else if (setup.Map != null && Maps.Load(setup.Map, out var mapProblem) is { } handmade)
        {
            // A handmade map from the maps folder (issue #389): its hash, as loaded, goes in the replay.
            _mapHash = handmade.ComputeHash();
            _sim = new Simulation(handmade, _content);
            (WorldX, WorldY, WorldZ) = (_sim.World.SizeX, _sim.World.SizeY, _sim.World.SizeZ);
            GD.Print($"Playing on the handmade map {setup.Map} ({WorldX}x{WorldY}x{WorldZ}, {handmade.Starts.Count} starts)");
        }
        else if (_args.TryGetValue("map", out var mapPath))
        {
            using var file = System.IO.File.OpenRead(mapPath);
            _sim = new Simulation(Rts.Sim.World.RegionMap.Load(file), _content);
            (WorldX, WorldY, WorldZ) = (_sim.World.SizeX, _sim.World.SizeY, _sim.World.SizeZ);
        }
        else
        {
            // The start screen's map size (see StartScreen), keeping the height --world gave.
            if (setup.Size > 0) WorldX = WorldZ = setup.Size;
            // --trees=1 grows the first, smaller trees, --trees=3 bigger ones still (see VoxelWorld.TreeScale).
            int treeScale = _args.TryGetValue("trees", out var ts) && int.TryParse(ts, out var tv) ? tv : Rts.Sim.World.RegionGenerator.DefaultTreeScale;
            _sim = new Simulation(setup.Seed, WorldX, WorldY, WorldZ, _content, treeScale, setup.Players);
        }
        if (watching == null)
        {
            _sim.Fog = setup.Fog;
            _sim.DayNight = setup.DayNight;
            _sim.TestMode = setup.TestMode;
            _sim.Dominion = setup.Dominion;
            _sim.Awakening = setup.Awakening;
            _sim.Landfall = setup.Landfall;
            _sim.WorldEvents = setup.WorldEvents;
            _sim.Survival = setup.Survival ? setup.Player : -1;
            // A story mission sets its own factions and rules (see Rts.Sim.Simulation.Mission).
            if (setup.Mission != null && resumed == null && scenario == null && _content.Mission(setup.Mission) is { } mission) _sim.Mission = mission;
            // A conquest battle: the honour guard and boons given at the start (see Rts.Sim.World.ConquestSystem).
            if (setup.Conquest != null && resumed == null && scenario == null && Rts.Sim.World.ConquestBattle.Parse(_content, setup.Conquest) is { } battle)
                _sim.ConquestBattle = battle;
        }
        // Each player's faction, from the start screen or --factions (a scenario's come from its header).
        if (scenario == null && resumed == null && watching == null && _netStart == null && setup.Factions != null)
            for (int p = 0; p < setup.Factions.Count; p++)
                if (setup.Factions[p] is { } factionId && _content.TryGetFaction(factionId, out var faction))
                    _sim.SetFaction(p, faction);
        // Each player's team, from the start screen's sides or --teams (see Rts.Sim.AllianceSystem).
        if (scenario == null && resumed == null && watching == null && _netStart == null && setup.Teams != null)
            for (int p = 0; p < setup.Teams.Count && p < Rts.Sim.Simulation.WildPlayer; p++)
                _sim.Allies.SetTeam(p, setup.Teams[p]);
        if (scenario == null && resumed == null && watching == null && _netStart == null && _args.ContainsKey("time-of-day"))
            _sim.DayStart = (int)(Mathf.PosMod(ArgFloat(_args, "time-of-day", 8f), 24f) * 60f);
        _issue = c => _sim.Schedule(_sim.Tick, c);
        double generateMs = loadTimer.Elapsed.TotalMilliseconds;

        _terrain = new TerrainMaterials();
        _chunks = new ChunkRenderer();
        _match.AddChild(_chunks);

        _rig = new CameraRig();
        _match.AddChild(_rig);
        var (fx, fz) = FocusPoint(_args.TryGetValue("focus", out var focus) ? focus : fromMenu ? $"start{setup.Player}" : "centre");
        _rig.Position = new Vector3(fx, Mathf.Max(0, _sim.World.SurfaceHeight(fx, fz)), fz) * ChunkMesher.BlockSize;
        _rig.SetView(ArgFloat(_args, "cam-yaw", 45f), ArgFloat(_args, "cam-pitch", 50f), ArgFloat(_args, "cam-distance", 60f));

        if (scenario != null) PlayScenario(scenario);
        else if (watching != null) _noReplay = "it is a replay";
        else if (resumed != null) _noReplay = ""; // played back already, and recording on
        else
        {
            if (_netStart != null) StartSession();
            else SetUpMatch(setup, fx, fz);
            // Your workers automatic and a Growth governor in your town hall (issue #325): your own orders on the
            // first tick, so they show in the replay and turn off as any order does.
            if (setup.Automation)
                foreach (var order in Rts.Sim.Automation.AutomationSystem.AutomatedStart(_sim, setup.Player))
                    _sim.Schedule(_sim.Tick, order);
        }
        // What is drawn is the world as you know it: with fog of war, the land as the match was set up, and
        // after that what you have seen of it.
        _fog = new FogOfWar(_sim, PlayerControl.LocalPlayer);
        // The ground's look: low-poly (the default), voxel (half-size blocks near the camera) or plain blocks.
        string terrainLook = _args.TryGetValue("terrain", out var terrainArg) ? terrainArg : "lowpoly";
        ChunkRenderer.LowPoly = terrainLook is not ("voxel" or "blocks");
        ChunkRenderer.UseFineTerrain = terrainLook == "voxel";
        _terrain.SetLowPoly(ChunkRenderer.LowPoly);
        // Low-poly trees, bushes, grass, flowers and stones (only with the low-poly ground): --plants=off for voxel trees and bare ground.
        LowPolyFoliage.On = ChunkRenderer.LowPoly && !(_args.TryGetValue("plants", out var plantsArg) && plantsArg == "off");
        // Timber walls, doors and thatch and tiled roofs: low-poly with the low-poly ground, unless --buildings=voxel.
        LowPolyBuildings.On = ChunkRenderer.LowPoly && !(_args.TryGetValue("buildings", out var buildingsArg) && buildingsArg == "voxel");
        BuildingDressing.On = !(_args.TryGetValue("dressing", out var dressingArg) && dressingArg == "off");
        ConstructionRenderer.On = !(_args.TryGetValue("construction", out var constructionArg) && constructionArg == "off");
        BuildingStyles.On = !(_args.TryGetValue("styles", out var stylesArg) && stylesArg == "off");
        BuildingModels.On = !(_args.TryGetValue("models", out var modelsArg) && modelsArg == "off");
        BuildingModels.AlwaysCut = modelsArg is "cut" or "cut-keep";
        BuildingModels.AsSculpted = modelsArg == "cut-keep";
        BuildingModels.Lod = !(_args.TryGetValue("model-lod", out var modelLod) && modelLod == "off");
        ChunkRenderer.Lod = !(_args.TryGetValue("lod", out var lodArg) && lodArg == "off");
        if (_args.TryGetValue("lod-reach", out var reachArg))
        {
            var reach = reachArg.Split(',');
            for (int i = 0; i < reach.Length && i < ChunkRenderer.Reach.Length; i++)
                if (float.TryParse(reach[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var metres))
                    ChunkRenderer.Reach[i] = metres;
        }
        // The sea beyond the map's edge (OuterSea, made below): the map's water goes on into it.
        _chunks.SeaBeyond = OuterSea.SeaLevelAtEdge(_sim.World);
        _chunks.Init(_fog.World, _terrain, () => _rig.Camera.GlobalPosition);
        _terrain.SetFog(_fog.Texture, new Vector2(WorldX, WorldZ) * ChunkMesher.BlockSize);
        if (watching != null || Spectating)
        {
            // A replay shows the whole match, every side's doings, and so does a networked match to a spectator (issue #409).
            _fog.Reveal();
            _terrain.SetFog(null, default);
        }
        if (resumed != null) _computer.AddRange(resumed.Computers); // caught up as the match played back
        else if (setup.Computer)
            foreach (int p in _sim.Match.Players)
                if (p != PlayerControl.LocalPlayer && PlaysHere(p))
                {
                    _computer.Add(new AiPlayer(p, setup.Seed, setup.LevelOf(p), setup.LeaderOf(p) is { Length: > 0 } leader ? leader : null));
                    GD.Print($"Player {p} ({_sim.Economy.Player(p).Faction.Name}) is a computer player ({setup.LevelOf(p)})");
                }
        var cycle = new DayCycle(_sim);
        // Screenshots: the quarter a gale blows from (0 north, clockwise to 7 north-west).
        if (_args.TryGetValue("wind", out var windArg) && int.TryParse(windArg, out int windFrom)) _sim.Conditions.SetWind(windFrom);
        if (_args.TryGetValue("weather", out var weather) && Enum.TryParse<Weather>(weather, ignoreCase: true, out var w))
        {
            // With day and night, the match has this weather for a day; without, the sky only looks it.
            if (_sim.DayNight) _sim.Conditions.SetWeather(w, Conditions.DayTicks);
            else cycle.WeatherOverride = w;
        }
        // Screenshots: the ground starts this wet (percent), as after a long rain.
        if (_args.TryGetValue("wet", out var wetArg) && int.TryParse(wetArg, out int wetPercent) && _sim.DayNight)
            _sim.Conditions.SetWetness(wetPercent);
        _lighting = new WorldLighting(cycle);
        _match.AddChild(_lighting);
        _lighting.Init(_sim, _fog, _rig);
        _ambience = new Ambience();
        _match.AddChild(_ambience);
        _ambience.Init(_sim, _fog, _rig, _lighting, _terrain);
        // Clouds and their shadows, rolling mist, birds and blown leaves (the look only).
        _atmosphere = new Atmosphere();
        _match.AddChild(_atmosphere);
        _atmosphere.Init(_sim, _rig, _lighting, _terrain);
        // The sea beyond the map's edge, out to the horizon (the look only).
        _outerSea = new OuterSea();
        _match.AddChild(_outerSea);
        _outerSea.Init(_sim.World, _terrain);
        _lighting.SeaAt(_outerSea.Level, _sim.World.SizeX, _sim.World.SizeZ);
        // Sound (issue #386): --sound=off, quiet or on sets the volume for this run.
        if (_args.TryGetValue("sound", out var soundArg)) Sound.SoundSettings.FromArgs(soundArg);
        _sounds = new Sound.Sounds();
        _match.AddChild(_sounds);
        _sounds.Init(_sim, _fog, _rig);
        Detail.DetailedUnits.Pop = ArgFloat(_args, "unit-pop", 1f); // before the unit renderer makes its materials
        // Before the rigs are made: beasts in one piece, as they were, to compare with (--beasts=off).
        Detail.Sculpted.Beasts = !(_args.TryGetValue("beasts", out var beastsArg) && beastsArg == "off");
        Detail.Sculpted.Crawlers = !(_args.TryGetValue("crawlers", out var crawlersArg) && crawlersArg == "off");
        Detail.Sculpted.Serpents = !(_args.TryGetValue("serpents", out var serpentsArg) && serpentsArg == "off");
        Detail.Sculpted.Hoverers = !(_args.TryGetValue("hoverers", out var hoverersArg) && hoverersArg == "off");
        // --machines=off: the siege engines in one piece, as they were; --crews=off: nobody at them.
        Detail.Sculpted.Machines = !(_args.TryGetValue("machines", out var machinesArg) && machinesArg == "off");
        Detail.DetailedUnits.Crews = !(_args.TryGetValue("crews", out var crewsArg) && crewsArg == "off");
        // --sailing=off: ships in one piece, as they were, with nobody at the helm.
        Detail.Sculpted.Sailing = !(_args.TryGetValue("sailing", out var sailingArg) && sailingArg == "off");
        // --maws=off: the rockmaws in one piece, as they were, sinking into the ground and rising out of it.
        Detail.Sculpted.Maws = !(_args.TryGetValue("maws", out var mawsArg) && mawsArg == "off");
        if (_args.TryGetValue("lab-crew", out var labCrew)) UnitRenderer.LabCrew = labCrew;
        // --wings=off: wings on the back (the Fey's) held as the model has them, not fanned and beaten.
        Detail.DetailedUnits.Wings = !(_args.TryGetValue("wings", out var wingsArg) && wingsArg == "off");
        // --downs=off: units knocked down stay standing until it is over. --lab-down=SECONDS: how long the lab's are down.
        UnitRenderer.Downs = !(_args.TryGetValue("downs", out var downsArg) && downsArg == "off");
        UnitRenderer.LabDown = Math.Max(0.4f, ArgFloat(_args, "lab-down", UnitRenderer.LabDown));
        // --snares=off: a web shows nothing on whom it holds, and roots only a wobble.
        ItemRenderer.CampFolk = !(_args.TryGetValue("camp-folk", out var folkArg) && folkArg == "off");
        UnitRenderer.Burns = !(_args.TryGetValue("burns", out var burnsArg) && burnsArg == "off");
        UnitRenderer.Snares = !(_args.TryGetValue("snares", out var snaresArg) && snaresArg == "off");
        // --hive=off: the Deepfolk neither leap out of the ground nor climb out of their shells. --rooting=off: treants put down no roots.
        UnitRenderer.Hive = !(_args.TryGetValue("hive", out var hiveArg) && hiveArg == "off");
        UnitRenderer.Rooting = !(_args.TryGetValue("rooting", out var rootingArg) && rootingArg == "off");
        // --arrivals=off: whoever is trained, raised, evolved, or put aboard or ashore is there at once.
        UnitRenderer.Arrivals = !(_args.TryGetValue("arrivals", out var arrivalsArg) && arrivalsArg == "off");
        // --ails=off: units off balance only turn from side to side, and nothing shows the winded, the sick, the cold and the blinded.
        UnitRenderer.Ails = !(_args.TryGetValue("ails", out var ailsArg) && ailsArg == "off");
        // --chores=off: soldiers only stand, march and fight.
        UnitRenderer.Chores = !(_args.TryGetValue("chores", out var choresArg) && choresArg == "off");
        // --panic=off: units whose nerve breaks just walk away, and nobody wavers.
        UnitRenderer.Panics = !(_args.TryGetValue("panic", out var panicArg) && panicArg == "off");
        // --trades=off: workers at every trade with what their models hold, in the three motions there were.
        Detail.DetailedUnits.Trades = !(_args.TryGetValue("trades", out var tradesArg) && tradesArg == "off");
        // --hunters=off: hunters have no bow, and bring a deer home in a sack.
        UnitRenderer.Hunting = !(_args.TryGetValue("hunters", out var huntersArg) && huntersArg == "off");
        // --fields=off: farms are bare soil, and their farmers stand at the edge.
        FieldRenderer.On = !(_args.TryGetValue("fields", out var fieldsArg) && fieldsArg == "off");
        // --posts=off: fishers, foresters, quarrymen and miners stay by the wall of the building they work at.
        FieldRenderer.Posts = !(_args.TryGetValue("posts", out var postsArg) && postsArg == "off");
        UnitRenderer.LabTradeSeconds = Math.Max(3f, ArgFloat(_args, "lab-trade", UnitRenderer.LabTradeSeconds));
        UnitRenderer.LabFirstTrade = (int)ArgFloat(_args, "lab-first-trade", 0f);
        // --gore=off: no blood on bodies and blades, and nobody limps or holds a wound (the drops and stains stay).
        Detail.DetailedUnits.Wounds = !(_args.TryGetValue("gore", out var goreArg) && goreArg == "off");
        // --tails=off: tails held as the models have them, as before they had bones.
        Detail.DetailedUnits.Tails = !(_args.TryGetValue("tails", out var tailsArg) && tailsArg == "off");
        // --moves=off: bosses stand on guard as they wind up their telegraphed moves, only the ring on the ground to say so.
        Detail.DetailedUnits.Moves = !(_args.TryGetValue("moves", out var movesArg) && movesArg == "off");
        // --rider-arms=off: riders in one piece from the saddle up, arms, lance and all.
        Detail.DetailedUnits.RiderArms = !(_args.TryGetValue("rider-arms", out var riderArmsArg) && riderArmsArg == "off");
        // --sabres=off: outriders with nothing in their hands.
        Detail.DetailedUnits.Sabres = Detail.DetailedUnits.RiderArms && !(_args.TryGetValue("sabres", out var sabresArg) && sabresArg == "off");
        // --elbows=off: units drawn just where the rules have them, in and through each other, and walking straight ahead whichever way they go.
        UnitRenderer.Elbows = !(_args.TryGetValue("elbows", out var elbowsArg) && elbowsArg == "off");
        // --astride=off: a rider astride a neck (the giant rider's orc) held as the model has him.
        Detail.DetailedUnits.Astride = !(_args.TryGetValue("astride", out var astrideArg) && astrideArg == "off");
        _unitRenderer = new UnitRenderer();
        _match.AddChild(_unitRenderer);
        _unitRenderer.Init(_sim, _fog);
        Detail.DetailedUnits.Enabled = !(_args.TryGetValue("detail", out var detail) && detail == "off");
        Detail.DetailedUnits.Distance = ArgFloat(_args, "detail-distance", 40f);
        Detail.DetailedUnits.NearDistance = ArgFloat(_args, "detail-near", 16f);
        Detail.DetailedUnits.Fine = !(_args.TryGetValue("detail-fine", out var fine) && fine == "off");
        Detail.DetailedUnits.Streaks = !(_args.TryGetValue("streaks", out var streaks) && streaks == "off");
        // --climbs=off: units at the top of a ladder or a wall (or the foot of it) at once, as the rules have it.
        UnitRenderer.Climbing = !(_args.TryGetValue("climbs", out var climbsArg) && climbsArg == "off");
        // --wading=off: units walking along the bottom through water that does not stir, to compare with.
        UnitRenderer.Wading = !(_args.TryGetValue("wading", out var wadingArg) && wadingArg == "off");
        // Blows in close all getting through, as they were drawn before they met weapons and shields, to compare with.
        UnitRenderer.Parries = !(_args.TryGetValue("parries", out var parries) && parries == "off");
        GD.Print($"Detailed units built in {Detail.DetailedUnits.BuildMs:F0} ms; triangles (finest/middle/far): " +
                 string.Join(" ", Detail.DetailedUnits.Triangles.Select(t => $"{t.Key}={t.Value}")));
        if (_args.TryGetValue("golems", out var golemArg) && int.TryParse(golemArg, out var golems) && golems > 0)
            PlaceGolems(golems, fx, fz);
        if (_args.TryGetValue("showcase", out var showArg)) PlaceShowcase(showArg, fx, fz);
        if (_args.TryGetValue("poses", out var posesArg)) PlacePosers(posesArg, fx, fz);
        if (_args.TryGetValue("falls", out var fallsArg)) PlaceFallers(fallsArg, fx, fz);
        if (_args.TryGetValue("lab", out var labArg)) PlaceLab(labArg, fx, fz);
        if (_args.TryGetValue("keeps", out var keepArg) && int.TryParse(keepArg, out var keepCount) && keepCount > 0)
        {
            Detail.DetailedKeep.Lod = !(_args.TryGetValue("keep-lod", out var keepLod) && keepLod == "off");
            var keeps = new Detail.DetailedKeep();
            _match.AddChild(keeps);
            var spots = keeps.Place(_sim, keepCount, fx, fz, UnitRenderer.TeamColors[PlayerControl.LocalPlayer & 7]);
            GD.Print($"Keeps: {spots.Count} placed, first at {(spots.Count > 0 ? spots[0].ToString() : "-")}, " +
                     $"{Detail.DetailedKeep.Voxels} voxels and {Detail.DetailedKeep.Triangles} triangles each ({Detail.DetailedKeep.FarTriangles} far out), built in {Detail.DetailedKeep.BuildMs:F0} ms");
        }
        // Townsfolk, their animals and goods piles (the look only): --town-life=off|low|full for this run.
        if (_args.TryGetValue("town-life", out var lifeArg) && Enum.TryParse<TownLifeLevel>(lifeArg, ignoreCase: true, out var life))
            GameSettings.ForceTownLife(life);
        _lifeCheck = _args.ContainsKey("town-life-check");
        _townLife = new TownLife();
        _match.AddChild(_townLife);
        _townLife.Init(_sim, _fog, _unitRenderer);
        _selectionRenderer = new SelectionRenderer();
        _match.AddChild(_selectionRenderer);
        _selectionRenderer.Init(_sim);
        _ghostRenderer = new GhostRenderer();
        _match.AddChild(_ghostRenderer);
        _ghostRenderer.Init(_sim);
        _combatRenderer = new CombatRenderer();
        _match.AddChild(_combatRenderer);
        _combatRenderer.Init(_sim, _rig.Camera, _selectionRenderer.Material.Shader, _fog);
        _combatRenderer.Follow(_unitRenderer);
        _bloodRenderer = new BloodRenderer();
        _match.AddChild(_bloodRenderer);
        _bloodRenderer.Init(_sim, _fog);
        _burrowRenderer = new BurrowRenderer();
        _match.AddChild(_burrowRenderer);
        _burrowRenderer.Init(_sim, _fog);
        _burrowRenderer.Units = _unitRenderer;
        _combatRenderer.Burrows = _burrowRenderer;
        _waveBlastRenderer = new WaveBlastRenderer();
        _match.AddChild(_waveBlastRenderer);
        _waveBlastRenderer.Init(_sim, _fog);
        _wakeRenderer = new WakeRenderer();
        _match.AddChild(_wakeRenderer);
        _wakeRenderer.Init(_sim, _fog);
        _splashRenderer = new SplashRenderer();
        _match.AddChild(_splashRenderer);
        _splashRenderer.Init(_unitRenderer, new Aabb(new Vector3(-8, -8, -8), new Vector3(_sim.World.SizeX + 16, _sim.World.SizeY + 16, _sim.World.SizeZ + 16) * ChunkMesher.BlockSize));
        _grappleRenderer = new GrappleRenderer();
        _match.AddChild(_grappleRenderer);
        _grappleRenderer.Init(_sim, _fog);
        _krakenRenderer = new KrakenRenderer();
        _match.AddChild(_krakenRenderer);
        _krakenRenderer.Init(_sim, _fog, _splashRenderer);
        _oozeRenderer = new OozeRenderer();
        _match.AddChild(_oozeRenderer);
        _oozeRenderer.Init(_sim, _fog);
        _unitRenderer.Oozes = _combatRenderer.Oozes = _oozeRenderer;
        _mimicRenderer = new MimicRenderer();
        _match.AddChild(_mimicRenderer);
        _mimicRenderer.Init(_sim, _fog);
        _corruptionRenderer = new CorruptionRenderer();
        _match.AddChild(_corruptionRenderer);
        _corruptionRenderer.Init(_sim, _fog);
        _iceRenderer = new IceRenderer();
        _match.AddChild(_iceRenderer);
        _iceRenderer.Init(_sim, _fog);
        _smokeRenderer = new SmokeRenderer();
        _match.AddChild(_smokeRenderer);
        _smokeRenderer.Init(_sim, _fog);
        _locustRenderer = new LocustRenderer();
        _match.AddChild(_locustRenderer);
        _locustRenderer.Init(_sim, _fog);
        Locusts = _locustRenderer;
        _siegeRenderer = new SiegeRenderer();
        _match.AddChild(_siegeRenderer);
        _siegeRenderer.Init(_sim, _fog, _rig);
        _itemRenderer = new ItemRenderer();
        _match.AddChild(_itemRenderer);
        _itemRenderer.Init(_sim, _fog);
        _ambience.CampFires = _itemRenderer.Fires;
        _penRenderer = new PenRenderer();
        _match.AddChild(_penRenderer);
        _penRenderer.Init(_sim, _fog);
        _worksRenderer = new FieldWorksRenderer();
        _match.AddChild(_worksRenderer);
        _worksRenderer.Init(_sim, _fog);
        _fieldRenderer = new FieldRenderer();
        _match.AddChild(_fieldRenderer);
        _fieldRenderer.Init(_sim, _fog, _terrain.Opaque);
        _dressing = new BuildingDressing();
        _match.AddChild(_dressing);
        _dressing.Init(_sim, _fog, _terrain.Opaque, _terrain.Broken);
        _construction = new ConstructionRenderer();
        _match.AddChild(_construction);
        _construction.Init(_sim, _fog, _terrain.Opaque);
        _doors = new DoorRenderer();
        _match.AddChild(_doors);
        _doors.Init(_sim, _terrain.Opaque);
        _oreRenderer = new OreRenderer();
        _match.AddChild(_oreRenderer);
        _oreRenderer.Init(_sim);
        _townSiteRenderer = new TownSiteRenderer();
        _match.AddChild(_townSiteRenderer);
        _townSiteRenderer.Init(_sim);
        _specialityRenderer = new SpecialityRenderer();
        _match.AddChild(_specialityRenderer);
        _specialityRenderer.Init(_sim, _fog);
        _bountyRenderer = new BountyRenderer();
        _match.AddChild(_bountyRenderer);
        _bountyRenderer.Init(_sim, _fog);
        _nemesisRenderer = new NemesisRenderer();
        _match.AddChild(_nemesisRenderer);
        _nemesisRenderer.Init(_sim, _fog);
        _unitIcons = new UnitIcons();
        _match.AddChild(_unitIcons);
        _unitIcons.Init(_sim, _rig, _fog);
        _fallingRenderer = new FallingRenderer();
        _match.AddChild(_fallingRenderer);
        _fallingRenderer.Init(_sim, _fog, _terrain);
        // What comes down raises its dust, throws its chips and burns in the combat renderer's effects; the flames are the ambience's.
        _fallingRenderer.Follow(_combatRenderer);
        _ambience.BuildingFlames = _combatRenderer.BuildingFlames;
        _sounds.BuildingFlames = _combatRenderer.BuildingFlames;
        _combatRenderer.FlamesChanged += _ambience.RebuildSoon;
        _spellRenderer = new SpellRenderer();
        _match.AddChild(_spellRenderer);
        _spellRenderer.Init(_sim, _fog, _terrain);
        _combatRenderer.Follow(_spellRenderer);
        _unitRenderer.Follow(_spellRenderer);
        _sounds.Follow(_spellRenderer);
        _sounds.Follow(_splashRenderer);

        _slice = new HeightSlice(WorldY);
        _slice.Changed += ApplySlice;
        if (!(_args.TryGetValue("canopy", out var canopyArg) && canopyArg == "off"))
            _canopy = new CanopyMask(_sim, _fog, _slice);
        _control = new PlayerControl();
        _combatRenderer.Control = _control; // the power's ring under the mouse (CombatRenderer.Powers.cs)
        _match.AddChild(_control);
        _control.Init(_sim, _rig, _clock, _slice, _selectionRenderer, _fog);
        _unitRenderer.Picked = _control.IsPicked; // whoever the player picks stands to attention (UnitRenderer.Chores.cs)
        UiStyle.UseFor(_sim.Economy.Faction(PlayerControl.LocalPlayer));
        _hud = new Hud { RememberTabs = _script == null && _screenshotPath == null };
        _match.AddChild(_hud);
        _hud.Init(_sim, _clock, _slice, _control, _lighting);
        _hud.ResultsPressed += () => ShowEndPanel(true);
        // --hud=off: nothing over the picture, for captures of the world alone.
        if (_args.TryGetValue("hud", out var hudArg) && hudArg == "off") _hud.Visible = false;
        ShowNetStatus();
        _hud.CannotSave = _session != null ? "a networked match cannot be saved yet" : _sim.Recording != null ? null : _noReplay.Length > 0 ? _noReplay : "it is not recorded";
        _hud.SaveRequested += () => SaveGame(autosave: false);
        // The action camera (Shift+C, the Action cam button): the game takes the camera to the action until you take it back.
        _actionCam = new ActionCamera { Name = "ActionCamera" };
        _match.AddChild(_actionCam);
        _actionCam.Init(_sim, _rig, _fog, () => _hud.Watching);
        _hud.ActionCam = _actionCam;
        _control.ActionCam = _actionCam;
        if (Spectating)
        {
            // A spectator (issue #409): nobody to surrender or save for; the players pause and set the pace.
            _hud.Watching = true;
            _hud.WatchingLive = true;
        }
        if (watching != null)
        {
            _hud.Watching = true;
            _replayBar = new ReplayBar { Name = "ReplayBar" };
            _match.AddChild(_replayBar);
            _replayBar.Init(_clock, _watchComment);
            _replayBar.RestartPressed += RestartWatch;
            _replayBar.SkipPressed += () => _skipTo = Math.Min(watching.End, Math.Max(_skipTo, _sim.Tick) + ReplayBar.SkipTicks);
            _replayBar.LeavePressed += LeaveWatch;
            BeginReel();
        }
        // The tutorial (issue #402): its steps panel, counting from the match as it starts. A saved game carries on
        // without it, and a networked match never has it.
        if (setup.Tutorial && resumed == null && scenario == null && _session == null)
        {
            _tutorial = new TutorialPanel { Name = "Tutorial" };
            _match.AddChild(_tutorial);
            _tutorial.Init(_sim, PlayerControl.LocalPlayer, _rig, _control);
        }
        // First-time hints (see HintPopup): for whoever plays, not for a replay or a spectator.
        if (watching == null && !Spectating)
        {
            var hints = new HintPopup { Name = "Hints" };
            _match.AddChild(hints);
            hints.Init(_sim, PlayerControl.LocalPlayer, _hud);
        }
        // Survival: the boons dealt to take one from, those held and the next wave's twists.
        if (_sim.Survival >= 0 && watching == null && !Spectating)
        {
            var survival = new SurvivalPanel { Name = "Survival" };
            _match.AddChild(survival);
            survival.Init(_sim, PlayerControl.LocalPlayer);
        }
        // A story mission: its objectives and story (a saved mission carries on with them too).
        if (_sim.Mission != null && watching == null)
        {
            _mission = new MissionPanel { Name = "Mission" };
            _match.AddChild(_mission);
            _mission.Init(_sim, _control);
        }
        _nextAutosave = (_sim.Tick / AutosaveTicks + 1) * AutosaveTicks;
        if (resumed != null)
        {
            _clock.Pause();
            _hud.ShowSaved(resumed.Matches ? $"Carried on from {Clock(_sim.Tick)}, paused"
                : "Saved with another version of the game: it plays on, but not as it would have");
        }
        if (setup.TestMode)
        {
            _testPanel = new TestPanel { Name = "TestPanel" };
            _match.AddChild(_testPanel);
            _testPanel.Init(_sim, _control, _clock, setup.Fog, ScenarioDir);
            _testPanel.SaveRequested += SaveScenario;
            _testPanel.LoadRequested += LoadScenario;
            if (scenario != null && !_args.ContainsKey("benchmark"))
            {
                _clock.Pause();
                _testPanel.Say($"Loaded the scenario at {Clock(_sim.Tick)} (tick {_sim.Tick}), paused.");
            }
            else if (_sim.Recording == null) _testPanel.Say($"This match cannot be saved as a scenario: {_noReplay}.");
        }

        BuildingStyles.Clear();
        BuildingStyles.Update(_sim, (_, _, _) => { });
        double meshMs = _chunks.LoadAll();
        GD.Print($"Loaded {WorldX}x{WorldY}x{WorldZ} world: generate {generateMs:F0} ms, mesh {meshMs:F0} ms, " +
                 $"total {loadTimer.Elapsed.TotalMilliseconds:F0} ms, {_chunks.ChunkNodeCount} chunk meshes; {_chunks.Describe()}");

        StartHighlights();
        if (_args.TryGetValue("benchmark", out var bench))
        {
            double seconds = double.TryParse(bench, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var secs) ? secs : 10.0;
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            // --benchmark-draw=off: nothing is drawn, so a machine without a graphics card (the cloud dev container) times the
            // main thread's own work per frame at a real frame rate. The FPS figures then say nothing about drawing.
            if (_args.GetValueOrDefault("benchmark-draw", "on") == "off") RenderingServer.RenderLoopEnabled = false;
            _benchmark = new Benchmark(seconds, setup.Seed, loadTimer.Elapsed.TotalMilliseconds,
                _args.TryGetValue("benchmark-out", out var outPath) ? outPath : "user://benchmark.txt");
            _benchmark.Extra = () => $"{_chunks.Describe()} detail={(Detail.DetailedUnits.Enabled ? "on" : "off")} detailed_units={_unitRenderer.DetailedCount} unit_draw_ms={_unitRenderer.AverageUpdateMs:F2} detail_place_upload_ms={_unitRenderer.DetailSplit} " +
                $"keeps={_args.GetValueOrDefault("keeps", "0")} keep_tris={Detail.DetailedKeep.Triangles}/{Detail.DetailedKeep.FarTriangles} keep_lod={(Detail.DetailedKeep.Lod ? "on" : "off")} " +
                $"unit_build_ms={Detail.DetailedUnits.BuildMs:F0} unit_tris={string.Join(",", Detail.DetailedUnits.Triangles.Select(t => $"{t.Key}:{t.Value}"))} " +
                $"detail_fine={(Detail.DetailedUnits.Fine ? "on" : "off")} fine_units={_unitRenderer.FineCount} golems={_unitRenderer.Showpieces.Count} " +
                $"dressed={BuildingDressing.Count} modelled={BuildingDressing.Modelled} broken_models={BuildingDressing.BrokenCount} model_boxes={BuildingDressing.BoxesMade} model_parts={BuildingModels.PartsMade} dressing_tris={BuildingDressing.Triangles} model_meshes={BuildingModels.SharedMeshes} model_lod={(BuildingModels.Lod ? "on" : "off")} units_alive={_sim.Units.Count} {_townLife.Describe()} town_folk={_townLife.FolkOut} frame_parts={PartCosts()}";
        }
    }

    // For --benchmark: how long each part of a match frame's work takes on the main thread, averaged (PartCosts).
    private readonly SortedDictionary<string, double> _partMs = new(StringComparer.Ordinal);
    private long _partAt;
    private int _partFrames;

    /// <summary>With a benchmark running, counts the time since the last part (or the frame's start) to <paramref name="name"/>.</summary>
    private void Part(string name)
    {
        if (_benchmark == null) return;
        long now = Stopwatch.GetTimestamp();
        _partMs[name] = _partMs.GetValueOrDefault(name) + (now - _partAt) * 1000.0 / Stopwatch.Frequency;
        _partAt = now;
    }

    /// <summary>For the benchmark line: the costliest parts of a match frame, milliseconds a frame on average, costliest first.</summary>
    private string PartCosts() => _partFrames == 0 ? "-" : string.Join(",", _partMs.OrderByDescending(p => p.Value).Take(16)
        .Select(p => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{p.Key}:{p.Value / _partFrames:F2}")));

    /// <summary>A frame of the match: the simulation ticks the clock allows, then the renderers and the HUD.</summary>
    private void RunMatch(double delta, long workStart)
    {
        _partAt = workStart;
        if (_benchmark != null) _partFrames++;
        // Fixed-rate simulation ticks, independent of frame rate; the clock sets pause and speed.
        _accumulator += _clock.Scale(delta);
        double step = 1.0 / Simulation.TicksPerSecond;
        if (_clock.StepPending)
        {
            // Test mode's single tick, while paused.
            _clock.StepPending = false;
            if (_clock.Paused && !_ended) _accumulator = step;
        }
        int ticks = 0;
        bool skipping = false;
        if (_playback != null && _skipTo > _sim.Tick && !_playback.AtEnd)
        {
            // Skip: as many of the replay's ticks as fit in a few milliseconds a frame, until there.
            var watch = Stopwatch.StartNew();
            while (_sim.Tick < _skipTo && watch.ElapsedMilliseconds < (_reelView != null ? 70 : 30) && _playback.Step())
            {
                _fallingRenderer.AfterTick();
                _spellRenderer.AfterTick();
            }
            skipping = _sim.Tick < _skipTo && !_playback.AtEnd;
            _accumulator = 0;
        }
        else if (_playback != null)
        {
            while (_accumulator >= step && ticks < MaxTicksPerFrame && _playback.Step())
            {
                _fallingRenderer.AfterTick();
                _spellRenderer.AfterTick();
                _sounds.AfterTick();
                _accumulator -= step;
                ticks++;
            }
        }
        else if (_session != null) RunNetTicks(step);
        else while (_accumulator >= step && ticks < MaxTicksPerFrame)
        {
            if (_args.GetValueOrDefault("benchmark-digs", "on") != "off") _benchmark?.ScheduleDigs(_sim, _rig.Position / ChunkMesher.BlockSize);
            _benchmark?.ScheduleMoves(_sim, _spawned, _rig.Position / ChunkMesher.BlockSize);
            foreach (var ai in _computer) ai.Think(_sim, _issue);
            if (_pendingOmen != null && _sim.Tick >= OmenAtTick)
            {
                if (_sim.Omens.Call(_pendingOmen) == null) GD.PrintErr($"The omen {_pendingOmen.Id} cannot come now");
                _pendingOmen = null;
            }
            if (_pendingEvent != null && _sim.Tick >= OmenAtTick)
            {
                if (_sim.Happenings.Announce(_pendingEvent) == null) GD.PrintErr($"The world event {_pendingEvent.Id} cannot come now");
                _pendingEvent = null;
            }
            _sim.Step();
            _fallingRenderer.AfterTick();
            _spellRenderer.AfterTick();
            _sounds.AfterTick();
            _accumulator -= step;
            ticks++;
            if (!_ended && Decided())
            {
                EndMatch();
                break;
            }
        }
        if (ticks == MaxTicksPerFrame) _accumulator = Math.Min(_accumulator, step);
        Part("sim");
        NoteHighlights();
        if (_playback != null)
        {
            // At the end of the match the replay stops, paused.
            if (_playback.AtEnd && !_clock.Paused)
            {
                _clock.Pause();
                _accumulator = 0;
            }
            _replayBar?.Refresh(_sim.Tick, _playback.End, _playback.Permille, skipping);
        }
        if (!_ended && _sim.Tick >= _nextAutosave)
        {
            _nextAutosave = (_sim.Tick / AutosaveTicks + 1) * AutosaveTicks;
            if (_session == null && _sim.Recording != null && !(_args.TryGetValue("autosave", out var autosave) && autosave is "off" or "0" or "false"))
                SaveGame(autosave: true);
        }
        _fog.Update();
        Part("fog");
        float alpha = (float)Math.Clamp(_accumulator / step, 0, 1);
        _lighting.UpdateFrame(alpha);
        Part("lighting");
        _ambience.UpdateFrame((float)delta);
        Part("ambience");
        _atmosphere.UpdateFrame((float)delta);
        Part("atmosphere");
        _actionCam.UpdateFrame((float)delta);
        Part("actionCam");
        _sounds.UpdateFrame((float)delta, _clock.Paused || _ended);
        Part("sounds");
        if (_lifeCheck && ++_lifeFrame % 20 == 0)
        {
            // --town-life-check: the match's checksum before and after town life's frame, to show it changes nothing.
            ulong before = _sim.StateHash();
            _townLife.UpdateFrame((float)_clock.Scale(delta), (float)delta);
            _lifeChecks++;
            if (_sim.StateHash() != before) _lifeChanged++;
        }
        else _townLife.UpdateFrame((float)_clock.Scale(delta), (float)delta);
        Part("townLife");
        _itemRenderer.AddFolk((float)_clock.Scale(delta), _unitRenderer); // the people at the camps out in the wild
        Part("folk");
        _oozeRenderer.UpdateFrame((float)_clock.Scale(delta), alpha); // before the units: who is in one is drawn where it has them
        Part("ooze");
        _unitRenderer.Wind = Ambience.WindTo * _lighting.Look.Wind;
        _fieldRenderer.UpdateFrame((float)_clock.Scale(delta), alpha); // before the units: where the farmers are on their rows
        Part("fields");
        _unitRenderer.UpdateInstances(alpha, (float)delta);
        Part("units");
        if (_canopy != null)
        {
            _canopy.Update(_rig.Position, alpha);
            _terrain.SetCanopy(_canopy.Texture, _canopy.Origin);
        }
        _control.UpdateFrame();
        Part("control");
        _selectionRenderer.UpdateRings(_control.Selected, _control.Preview, PlayerControl.LocalPlayer, alpha, delta);
        Part("selectionRings");
        _selectionRenderer.UpdateTools(_control);
        Part("selectionTools");
        _ghostRenderer.UpdateGhosts(_control);
        Part("ghost");
        _burrowRenderer.UpdateFrame((float)delta, alpha);
        Part("burrow");
        _combatRenderer.SetAir(_lighting.Light, _lighting.Look.Wind, Ambience.WindTo);
        _combatRenderer.UpdateFrame(alpha, _control.Selected);
        Part("combat");
        _bloodRenderer.UpdateFrame(alpha, _unitRenderer, _rig.Camera.GlobalPosition);
        Part("blood");
        _waveBlastRenderer.UpdateFrame(alpha);
        Part("waveBlast");
        _wakeRenderer.UpdateFrame(alpha, (float)delta);
        Part("wake");
        _krakenRenderer.UpdateFrame(alpha, (float)delta);
        Part("kraken");
        _splashRenderer.UpdateFrame((float)delta, _rig.Camera.GlobalPosition);
        Part("splash");
        _grappleRenderer.UpdateFrame(alpha);
        Part("grapple");
        _mimicRenderer.UpdateFrame((float)delta, alpha);
        Part("mimic");
        _corruptionRenderer.UpdateFrame();
        Part("corruption");
        _iceRenderer.UpdateFrame();
        Part("ice");
        _smokeRenderer.UpdateFrame();
        Part("smoke");
        _locustRenderer.UpdateFrame((float)delta, alpha);
        Part("locust");
        _siegeRenderer.UpdateFrame((float)delta);
        Part("siege");
        _itemRenderer.UpdateFrame((float)delta);
        Part("item");
        _penRenderer.UpdateFrame();
        Part("pen");
        _worksRenderer.UpdateFrame((float)delta, alpha);
        Part("works");
        _doors.UpdateFrame(_unitRenderer, (float)delta); // open for those who walk out
        Part("doors");
        _construction.UpdateFrame(alpha); // before the dressing, so a model settles the frame it first shows
        Part("construction");
        _dressing.UpdateFrame((float)delta);
        Part("dressing");
        BuildingStyles.Update(_sim, _chunks.MarkDirty);
        Part("buildingStyles");
        _oreRenderer.UpdateFrame((float)delta, OreRenderer.Wanted(_control, _slice.CutHeight != null));
        Part("ore");
        _townSiteRenderer.UpdateFrame(_control, (float)delta);
        Part("townSite");
        _specialityRenderer.UpdateFrame((float)delta);
        Part("speciality");
        _bountyRenderer.UpdateFrame((float)delta);
        Part("bounty");
        _nemesisRenderer.UpdateFrame((float)delta);
        Part("nemesis");
        _unitIcons.UpdateFrame(alpha);
        Part("unitIcons");
        _fallingRenderer.UpdateFrame(alpha, (float)delta, (float)_clock.Scale(1.0));
        Part("falling");
        _spellRenderer.UpdateFrame(alpha);
        Part("spell");
        _hud.Refresh(delta);
        Part("hud");

        if (_benchmark != null)
        {
            _rig.Yaw += (float)delta * 6f;
            double workMs = (Stopwatch.GetTimestamp() - workStart) * 1000.0 / Stopwatch.Frequency;
            if (_benchmark.Record(delta, workMs, _chunks)) GetTree().Quit(0);
        }
    }

    /// <summary>The match is over, or over for you: you were in a match of two or more and are out.</summary>
    private bool Decided()
    {
        var match = _sim.Match;
        int me = PlayerControl.LocalPlayer;
        if (Spectating) return match.Over; // a spectator watches to the end
        return match.Over || match.Players.Count >= 2 && match.Players.Contains(me) && !match.InPlay(me);
    }

    /// <summary>
    /// The match is over for you: the clock stops, the replay is saved (if the match was recorded) and the
    /// end of match panel says how it went.
    /// </summary>
    private void EndMatch()
    {
        _ended = true;
        _accumulator = 0;
        // With the finale (MatchFinale) the match plays on a few seconds in slow motion; the clock stops after it.
        bool finale = FinaleWanted();
        if (!finale) _clock.Pause();
        // The fog of war lifts.
        _fog.Reveal();
        _terrain.SetFog(null, default);
        var match = _sim.Match;
        int me = PlayerControl.LocalPlayer;
        bool playing = match.Players.Contains(me) && !Spectating;
        long at = playing && !match.InPlay(me) ? match.OutAt(me) : match.EndTick;
        string time = Clock(at);
        string Name(int p) => _sim.Economy.Player(p).Faction.Name;
        const int DominionMinutes = Rts.Sim.World.DominionSystem.DominionTicks / (60 * Simulation.TicksPerSecond);
        const int AscendancyMinutes = Rts.Sim.World.AscendancySystem.AscendancyTicks / (60 * Simulation.TicksPerSecond);
        string Work(int p) => _sim.Ascendancy.Finished(p) is { } w ? _sim.Content.Buildings[w.Def].Name : "great work";
        // Out with a town hall still standing means they gave up.
        string Fall(int p) => p == me
            ? _sim.Economy.TownHall(p) != null ? "You surrendered." : "You have lost your last town hall."
            : _sim.Economy.TownHall(p) != null ? $"The {Name(p)} surrendered." : $"The {Name(p)} have lost their last town hall.";
        var others = new List<int>();
        foreach (int p in match.Players)
            if (p != me) others.Add(p);

        string title, summary;
        Color color;
        if (_sim.Mission is { } mission && playing)
        {
            // A story mission (see Rts.Sim.World.CampaignSystem): won, it opens the next one in the campaign.
            var story = _sim.Campaign;
            if (story.Won)
            {
                bool first = !_hud.Watching && CampaignBook.Record(mission);
                (title, color) = ("Mission won", MatchEndPanel.VictoryColor);
                summary = $"{mission.Name}: every objective done." + (mission.Victory.Count > 0 ? $" {story.Speaker(mission.Victory[^1])}: “{mission.Victory[^1].Text}”" : "") +
                          (mission.Next is { } next ? $"{(first ? " The next mission is open" : " Next")}: {next.Name}, in the Campaign list." : $" {(mission.Campaign.Length > 0 ? mission.Campaign : "The campaign")} is won.");
            }
            else
            {
                (title, color) = ("Mission failed", MatchEndPanel.DefeatColor);
                summary = $"{mission.Name}: {MissionPanel.LossText(story.Loss, mission)} Try it again from the Campaign list.";
            }
        }
        else if (_sim.ConquestBattle is { } battle && playing)
        {
            // A conquest battle (see Rts.Sim.World.ConquestRun): taken, it offers a reward on the conquest map; lost, a banner.
            bool won = match.Over && match.Winner == me;
            var survivors = won ? Rts.Sim.World.ConquestSystem.Survivors(_sim, me) : Array.Empty<Rts.Sim.World.CarriedUnit>();
            bool counted = !_hud.Watching && ConquestBook.Record(_content, battle, _sim.FactionOf(me), won, survivors);
            var run = ConquestBook.Run(_content);
            if (counted) ConquestPanel.ReopenOnMenu = true;
            string guard = survivors.Count == 0 ? "" : $" {survivors.Count} of your heroes and veterans march on with you.";
            if (won && run?.State == Rts.Sim.World.ConquestState.Won)
            {
                (title, color) = ("The realm is yours", MatchEndPanel.VictoryColor);
                summary = $"{battle.Region.Name} has fallen, and with it the last of the Sundered Realm. The conquest is won in {run.Fought} battles, and written in the chronicle.";
            }
            else if (won)
            {
                (title, color) = ("Region taken", MatchEndPanel.VictoryColor);
                string cry = battle.Twist is { Banners: > 0 } ? " The folk rally to you: a banner comes back." : "";
                string more = battle.Twist is { MoreOffered: > 0 } t ? $" Its champion beaten, you choose from {Rts.Sim.World.ConquestRun.Offered + t.MoreOffered} rewards." : "";
                summary = $"{battle.Region.Name} is yours.{guard}{cry}{more} Choose your reward on the conquest map.";
            }
            else if (run?.State == Rts.Sim.World.ConquestState.Lost && counted)
            {
                (title, color) = ("The conquest is over", MatchEndPanel.DefeatColor);
                summary = $"Driven back from {battle.Region.Name}, and that was the last banner. The conquest is written in the chronicle.";
            }
            else
            {
                (title, color) = ("Battle lost", MatchEndPanel.DefeatColor);
                summary = $"Driven back from {battle.Region.Name}. A banner is lost" + (run != null && counted ? $": {run.Banners} left." : ".") + " Your honour guard falls back alive.";
            }
        }
        else if (_sim.Survival >= 0)
        {
            // Survival (see Rts.Sim.World.SurvivalSystem): nobody wins; how long the town held is the result.
            var waves = _sim.Waves;
            bool gaveUp = _sim.Economy.TownHall(_sim.Survival) != null;
            string who = _sim.Survival == me ? (gaveUp ? "You gave up" : "The horde took your town") : (gaveUp ? $"The {Name(_sim.Survival)} gave up" : $"The horde took the {Name(_sim.Survival)}' town");
            string when = waves.Came == 0 ? " before the first wave came" : $" in wave {waves.Came}";
            (title, color) = ("Overrun", MatchEndPanel.DefeatColor);
            summary = $"{who}{when}. {waves.Beaten} wave{(waves.Beaten == 1 ? "" : "s")} beaten, {waves.Slain} monster{(waves.Slain == 1 ? "" : "s")} slain: score {waves.Score:N0}.";
            if (waves.Held.Count > 0) summary += $" Boons: {string.Join(", ", System.Linq.Enumerable.Select(waves.Held, b => b.Name))}.";
            // The best runs kept on this PC (not for a replay or a spectator).
            if (_sim.Survival == me && !_hud.Watching)
            {
                int place = SurvivalBook.Record(Rts.Sim.World.SurvivalRecord.Of(_sim));
                summary += place == 1 ? " Your best run yet!" : place > 1 ? $" Your best runs: number {place}." : $" Your best: score {SurvivalBook.Best[0].Score:N0}.";
            }
        }
        else if (!playing)
        {
            (title, color) = ("Match over", MatchEndPanel.DrawColor);
            summary = match.Winner >= 0 ? $"The {Name(match.Winner)} (player {match.Winner}) won{(match.ByDominion ? " by holding the ancient sites" : match.ByAscendancy ? " by their great work" : "")}."
                : "It ended in a draw.";
        }
        else if (match.Won(me) && _sim.Allies.AlliesOf(me).Count + (match.InPlay(me) ? 0 : 1) > 0 && !match.ByDominion && !match.ByAscendancy)
        {
            // A team match (see Rts.Sim.AllianceSystem): you win with your allies, even if your own town fell.
            (title, color) = ("Victory", MatchEndPanel.VictoryColor);
            summary = match.InPlay(me) ? "You and your allies stand alone: every enemy town is down." : "Your town fell, but your allies fought on and won for your side.";
        }
        else if (match.InPlay(me))
        {
            (title, color) = ("Victory", MatchEndPanel.VictoryColor);
            summary = match.ByDominion ? $"You held most of the ancient sites for {DominionMinutes} minutes."
                : match.ByAscendancy ? $"Your {Work(me)} stood in the deep caves for {AscendancyMinutes} minutes."
                : others.Count == 1 ? Fall(others[0]) : "You are the last one left in the match.";
        }
        else if (match.Over && match.Winner < 0)
        {
            (title, color) = ("Draw", MatchEndPanel.DrawColor);
            summary = others.Count == 1 ? $"You and the {Name(others[0])} went out at the same moment."
                : "The last players in the match went out at the same moment.";
        }
        else
        {
            (title, color) = ("Defeat", MatchEndPanel.DefeatColor);
            summary = match.ByDominion && match.OutAt(me) == match.EndTick && match.Winner >= 0
                ? $"The {Name(match.Winner)} held most of the ancient sites for {DominionMinutes} minutes."
                : match.ByAscendancy && match.OutAt(me) == match.EndTick && match.Winner >= 0
                ? $"The {Name(match.Winner)}' {Work(match.Winner)} stood in the deep caves for {AscendancyMinutes} minutes." : Fall(me);
        }
        string outcome = _sim.Mission != null ? $"mission {_sim.Mission.Id} {(_sim.Campaign.Won ? "won" : $"lost ({_sim.Campaign.Loss})")}"
            : _sim.ConquestBattle is { } fought && playing ? $"conquest {fought.Region.Id} {(match.Over && match.Winner == me ? "won" : "lost")}"
            : _sim.Survival >= 0 ? $"survival, {_sim.Waves.Beaten} waves beaten, score {_sim.Waves.Score}"
            : !match.Over ? $"player {me} is out" : match.Winner >= 0 ? $"player {match.Winner} won{(match.ByDominion ? " by dominion" : match.ByAscendancy ? " by ascendancy" : "")}" : "a draw";

        if (_sim.Recording is { } log)
        {
            _replayPath = Replays.Save(log, $"{Sides()}: {outcome} at {time}",
                _args.TryGetValue("replays", out var folder) ? folder : null);
            if (_replayPath == null) _noReplay = "it could not be saved";
        }
        GD.Print($"Match over at {time}: {title}, {outcome}; tick {_sim.Tick}, state hash {_sim.StateHash():X16}");
        if (_replayPath != null) GD.Print($"Replay saved to {_replayPath}");

        var achievements = EarnAchievements(me);

        _endPanel = new MatchEndPanel { Name = "MatchEnd" };
        _match!.AddChild(_endPanel);
        var war = Rts.Sim.WarStory.Tell(_sim);
        var highlights = PrepareHighlights(war);
        _endPanel.Init(title, color, summary, $"Match time {time}   ·   Seed {_sim.Seed}", _replayPath, _noReplay, _sim, me, achievements, war, highlights.Count);
        _endPanel.HighlightsPressed += WatchHighlights;
        // Back from a conquest battle to its map, not a new match.
        if (ConquestPanel.ReopenOnMenu && _endPanel.FindChild("end_new", true, false) is Button toMap) toMap.Text = "To the conquest map";
        _endPanel.NewMatchPressed += NewMatch;
        _endPanel.WatchPressed += () =>
        {
            if (_replayPath is not { } path) return;
            var last = _setup!;
            LeaveMatch();
            ShowStartScreen(last with { Seed = StartScreen.RandomSeed() });
            QueueWatch(path);
        };
        _endPanel.Closed += () => ShowEndPanel(false);
        _hud.MatchOver = true;
        if (finale) PlayFinale(war, title, color);
        else ShowEndPanel(true);
    }

    private MatchFinale? _finale;

    /// <summary>
    /// The finale plays unless <c>--finale=off</c>; in scripted input runs (<c>--input</c>) only with <c>--finale=on</c>, so
    /// their end of match panel comes up at once as before.
    /// </summary>
    private bool FinaleWanted() =>
        _args.TryGetValue("finale", out var f) ? f is not ("off" or "0" or "false") : !_args.ContainsKey("input");

    /// <summary>
    /// The camera sweeps to where the war ended while the winners cheer (see <see cref="MatchFinale"/>), then the end of
    /// match panel tells the story of the war. The HUD and the controls are off meanwhile.
    /// </summary>
    private void PlayFinale(Rts.Sim.WarStory story, string title, Color color)
    {
        _actionCam.TurnOff("the match is over");
        _endPanel!.Visible = false;
        _hud.Visible = false;
        _control.SetProcessUnhandledInput(false);
        int winner = story.Winner;
        Func<int, bool>? cheer = winner >= 0 ? p => _sim.Match.Won(p) : null;
        _unitRenderer.Cheering = cheer;
        _finale = new MatchFinale { Name = "Finale" };
        _match!.AddChild(_finale);
        _finale.Init(_sim, _rig, _clock, story, title, color, cheer, slow: _session == null);
        _finale.Finished += () =>
        {
            _clock.Pause();
            _accumulator = 0;
            _finale?.QueueFree();
            _finale = null;
            ShowEndPanel(true);
        };
    }

    /// <summary>Skips the finale if it is playing (scripted input's <c>skipfinale</c>).</summary>
    public void SkipFinale() => _finale?.Finish();

    /// <summary>How long the finale has played, or -1 when none is playing (scripted <c>untilfinale</c>).</summary>
    public double FinaleTime => _finale != null && !_finale.Done ? _finale.Time : -1;

    /// <summary>
    /// The achievements the match earned for the player at the keyboard (issue #407; see <see cref="Achievements"/>),
    /// noted in <see cref="AchievementBook"/>, each with the day it was first earned or "New!". None for a watched
    /// replay, the tutorial, or a match where a rival is played by nobody (no computer player and no person).
    /// </summary>
    private List<(Rts.Sim.Content.AchievementDef, string)> EarnAchievements(int me)
    {
        var shown = new List<(Rts.Sim.Content.AchievementDef, string)>();
        if (_hud.Watching || _tutorial != null || _sim.Mission != null) return shown; // a replay, a spectator (issue #409) or the tutorial
        foreach (int p in _sim.Match.Players)
            if (p != me && _session == null && _computer.Find(ai => ai.Player == p) == null) return shown;
        var earned = Achievements.Earned(_sim, me, p => _computer.Find(ai => ai.Player == p)?.Level);
        var fresh = AchievementBook.Record(earned);
        foreach (var a in earned) shown.Add((a, fresh.Contains(a) ? "New!" : AchievementBook.EarnedOn(a) ?? ""));
        if (earned.Count > 0)
            GD.Print($"Achievements earned: {string.Join(", ", earned.ConvertAll(a => a.Id + (fresh.Contains(a) ? " (new)" : "")))}");
        return shown;
    }

    /// <summary>Shows or hides the end of match panel; the HUD and the mouse and keyboard controls are off while it shows.</summary>
    private void ShowEndPanel(bool show)
    {
        if (_endPanel == null) return;
        _endPanel.Visible = show;
        _hud.Visible = !show;
        _control.SetProcessUnhandledInput(!show);
    }

    /// <summary>Leaves the match for the start screen, filled in as it was but with a new seed.</summary>
    private void NewMatch()
    {
        var last = _setup!;
        LeaveMatch();
        ShowStartScreen(last with { Seed = StartScreen.RandomSeed() });
    }

    /// <summary>Takes the match down, and everything that belongs to it.</summary>
    private void LeaveMatch()
    {
        LeaveNet();
        _fog.Detach();
        _match?.QueueFree();
        _match = null;
        _sim = null!;
        _computer.Clear();
        _spawned.Clear();
        _endPanel = null;
        _finale = null;
        _testPanel = null;
        _tutorial = null;
        _mission = null;
        _ended = false;
        _replayPath = null;
        _noReplay = "";
        _playback = null;
        _replayBar = null;
        DropPreroll();
        _highlights = null;
        _reelView = null;
    }

    /// <summary>Who plays whom, for a replay's or a saved game's first line.</summary>
    private string Sides()
    {
        var sides = new List<string>();
        int me = PlayerControl.LocalPlayer;
        foreach (int p in _sim.Match.Players)
        {
            var computer = _computer.Find(ai => ai.Player == p);
            sides.Add($"{_sim.Economy.Player(p).Faction.Name} (player {p}{(p == me ? ", you" : computer != null ? ", computer" : "")})");
        }
        return string.Join(" against ", sides);
    }

    private string? SavesDir => _args.TryGetValue("saves", out var dir) ? dir : null;
    private string? ReplaysDir => _args.TryGetValue("replays", out var dir) ? dir : null;

    /// <summary>Starts watching the replay in <paramref name="path"/> once the start screen has had a frame to say so.</summary>
    private void QueueWatch(string path)
    {
        _startScreen?.ShowLoadingText($"Loading the replay {System.IO.Path.GetFileName(path)}…");
        _watchNext = path;
        _watchFrames = 2;
    }

    /// <summary>
    /// Starts watching the replay of a finished match in <paramref name="path"/>: its log played back on a fresh
    /// simulation (see <see cref="ReplayPlayback"/>), with the whole map shown and <see cref="ReplayBar"/>'s controls.
    /// The view is the side the player who saved it played. False if it cannot be (the problem is printed).
    /// </summary>
    private bool BeginWatch(string path)
    {
        CommandLog log;
        string comment;
        try
        {
            string text = System.IO.File.ReadAllText(path);
            log = CommandLog.Parse(text);
            string first = text.Split('\n', 2)[0];
            comment = first.StartsWith('#') ? first[1..].Trim() : System.IO.Path.GetFileName(path);
            _watching = new ReplayPlayback(log, _content);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or ArgumentException)
        {
            GD.PrintErr($"Could not watch {path}: {e.Message}");
            return false;
        }
        _watchPath = path;
        _watchComment = comment;
        var you = System.Text.RegularExpressions.Regex.Match(comment, @"\(player (\d+), you\)");
        int viewer = log.You ?? (you.Success ? int.Parse(you.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0);
        GD.Print($"Watching {path}: {log.Ticks} ticks, from player {viewer}'s side");
        _startScreen?.QueueFree();
        _startScreen = null;
        StartMatch(WatchSetup(log, comment), fromMenu: true);
        return true;
    }

    /// <summary>The setup a replay is watched with: the match as its log has it, from the side of whoever saved it.</summary>
    private static MatchSetup WatchSetup(CommandLog log, string comment)
    {
        var you = System.Text.RegularExpressions.Regex.Match(comment, @"\(player (\d+), you\)");
        int viewer = log.You ?? (you.Success ? int.Parse(you.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0);
        return new MatchSetup(log.Seed, viewer, Computer: false, log.Fog, DayNight: log.DayNight, Dominion: log.Dominion,
            Awakening: log.Awakening, Factions: log.Factions, Size: log.SizeX == log.SizeZ ? log.SizeX : 0, Players: log.Players, Teams: log.Teams);
    }

    /// <summary>Watches the replay again from the start: a fresh simulation, since the match only plays forward.</summary>
    private void RestartWatch()
    {
        if (_watchPath is not { } path) return;
        LeaveMatch();
        ShowStartScreen(_menuSetup ?? new MatchSetup(StartScreen.RandomSeed(), 0, Computer: true, Fog: true));
        QueueWatch(path);
    }

    /// <summary>Stops watching, back to the start screen as it was.</summary>
    private void LeaveWatch()
    {
        LeaveMatch();
        _watchPath = null;
        ShowStartScreen((_menuSetup ?? new MatchSetup(0, 0, Computer: true, Fog: true)) with { Seed = StartScreen.RandomSeed() });
    }

    /// <summary>
    /// Saves the match to carry on with later (issue #379): its log so far, with who plays, the computer players and
    /// the state hash, in the saves folder; an autosave goes over the one autosave file.
    /// </summary>
    private void SaveGame(bool autosave)
    {
        if (_sim.Recording == null || _ended) return;
        var log = MatchResume.Save(_sim, PlayerControl.LocalPlayer, _computer);
        string time = Clock(_sim.Tick);
        string? path = Replays.SaveGame(log, $"{Sides()} at {time}", SavesDir, autosave);
        GD.Print(path != null ? $"Game saved to {path} at tick {_sim.Tick}, state hash {log.StateHash:X16}" : "The game could not be saved");
        _hud.ShowSaved(path == null ? "The game could not be saved" : autosave ? $"Autosaved at {time}" : $"Saved at {time}");
    }

    /// <summary>
    /// Starts carrying on with the saved game in <paramref name="path"/>: it is played back from the start, a few ticks a
    /// frame, with a screen saying how far (see <see cref="ContinueResume"/>), and the match starts once it is there.
    /// False if it cannot be (the problem is printed).
    /// </summary>
    private bool BeginResume(string path)
    {
        CommandLog log;
        try
        {
            log = CommandLog.Parse(System.IO.File.ReadAllText(path));
            if (log.You == null) throw new FormatException("it is a replay, not a saved game");
            _resume = new MatchResume(log, _content);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            GD.PrintErr($"Could not carry on with {path}: {e.Message}");
            return false;
        }
        GD.Print($"Carrying on with {path}: playing it back to tick {_resume.Target}");
        _startScreen?.QueueFree();
        _startScreen = null;
        _resumeScreen = new CanvasLayer { Layer = 20, Name = "ResumeScreen" };
        AddChild(_resumeScreen);
        var backdrop = new Panel { Theme = UiStyle.Theme };
        var fill = UiStyle.Current.Fill.Darkened(0.45f);
        backdrop.AddThemeStyleboxOverride("panel", UiStyle.Box(fill, fill));
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _resumeScreen.AddChild(backdrop);
        var center = new CenterContainer { Theme = UiStyle.Theme };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _resumeScreen.AddChild(center);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        center.AddChild(column);
        _resumeText = Hud.MakeLabel("", 26);
        _resumeText.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_resumeText);
        _resumeBar = new ProgressBar { Name = "resume_bar", MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(420, 22) };
        column.AddChild(_resumeBar);
        ShowResumeProgress();
        return true;
    }

    /// <summary>A frame of playing a saved game back: as many ticks as fit in a few milliseconds, then the match once there.</summary>
    private void ContinueResume()
    {
        var resume = _resume!;
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 40 && !resume.Advance(20)) { }
        ShowResumeProgress();
        if (!resume.Done) return;
        var log = resume.Sim.Recording!;
        GD.Print($"Saved game played back to tick {resume.Sim.Tick}, state hash {resume.Sim.StateHash():X16} ({(resume.Matches ? "as saved" : "NOT as saved: the game changed since")})");
        var levels = new AiLevel[Math.Max(log.Players, Rts.Sim.Simulation.WildPlayer)];
        Array.Fill(levels, AiLevel.Normal);
        foreach (var (player, level, _) in log.Computers) levels[player] = level;
        var setup = new MatchSetup(log.Seed, log.You ?? 0, Computer: log.Computers.Count > 0, log.Fog,
            log.Computers.Count > 0 ? log.Computers[0].Level : AiLevel.Normal, log.DayNight, log.TestMode, log.Dominion, log.Awakening,
            log.Factions, log.SizeX == log.SizeZ ? log.SizeX : 0, Automation: false, log.Players, levels, Landfall: log.Landfall, Survival: log.Survival >= 0, Mission: log.Mission,
            WorldEvents: log.WorldEvents, Conquest: log.Conquest, Teams: log.Teams);
        _resume = null;
        _resumeScreen?.QueueFree();
        _resumeScreen = null;
        _resumed = resume;
        StartMatch(setup, fromMenu: true);
    }

    private void ShowResumeProgress()
    {
        var resume = _resume!;
        double done = resume.Target > 0 ? 100.0 * resume.Sim.Tick / resume.Target : 100;
        _resumeText!.Text = $"Carrying on from {Clock(resume.Target)}: playing the match back… {done:F0}%";
        _resumeBar!.Value = done;
    }

    private string ScenarioDir => _args.TryGetValue("scenarios", out var dir) ? dir : ScenarioFolder;

    /// <summary>A saved scenario read from a file, or null (the problem is printed).</summary>
    private static CommandLog? ReadScenario(string path)
    {
        try
        {
            var log = CommandLog.Parse(System.IO.File.ReadAllText(path));
            if (!log.TestMode) GD.Print($"{path} is not a test mode match: it is loaded in test mode");
            return log;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or FormatException)
        {
            GD.PrintErr($"Could not read the scenario {path}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// A new match's setup, as the command-line options say (the usual start otherwise), and its recording,
    /// unless an option set it up other than the usual start, so that the log would not replay it.
    /// </summary>
    private void SetUpMatch(MatchSetup setup, int fx, int fz)
    {
        int unitCount = _args.TryGetValue("units", out var uc) && int.TryParse(uc, out var n) ? Math.Max(0, n) : -1;
        int battle = _args.TryGetValue("battle", out var bc) && int.TryParse(bc, out var nb) ? Math.Max(0, nb) : 0;
        if (_args.ContainsKey("lineup") && unitCount < 0) unitCount = 0;
        SpawnUnits(unitCount, fx, fz);
        if (battle > 0) SpawnBattle(battle, fx, fz);
        if (_args.TryGetValue("duels", out var duels)) SpawnDuels(duels, fx, fz);
        if (_args.ContainsKey("lineup")) SpawnLineup(fx, fz);
        if (_args.TryGetValue("mesh-test", out var mt)) MeshTest(mt);
        if (_args.TryGetValue("goods", out var gs) && int.TryParse(gs, out var goods) && goods > 0) GiveGoods(goods);
        if (_args.TryGetValue("houses", out var hs) && int.TryParse(hs, out var houses) && houses > 0) GiveHouses(houses);
        if (_args.TryGetValue("raid", out var rs) && int.TryParse(rs, out var raiders) && raiders > 0) SpawnRaid(raiders);
        if (_args.TryGetValue("lights", out var ls) && int.TryParse(ls, out var lights) && lights > 0) GiveLights(lights);
        if (_args.TryGetValue("xp", out var xs) && int.TryParse(xs, out var xp) && xp > 0) GiveExperience(xp);
        if (_args.TryGetValue("dusk-party", out var ds) && int.TryParse(ds, out var party) && party > 0) SpawnDuskParty(party);
        if (_args.ContainsKey("great-work")) GiveGreatWork();
        if (_args.TryGetValue("awaken", out var aw) && int.TryParse(aw, out var stage) && stage > 0) _sim.DarkPower.WakeTo(stage);
        _pendingOmen = _args.TryGetValue("omen", out var om) ? _sim.Omens.Find(om) : null;
        _pendingEvent = _args.TryGetValue("event", out var we) ? _content.WorldEvents.FirstOrDefault(d => d.Id == we) : null;
        if (_args.ContainsKey("event") && _pendingEvent == null) GD.PrintErr($"No world event {we}");
        if (_args.TryGetValue("blood", out var bls) && int.TryParse(bls, out var stains) && stains > 0) SpillBlood(stains, fx, fz);
        // A match from the usual start is recorded as it is played, to be saved as a replay at its end.
        var odd = new List<string>();
        foreach (var option in TestSetups)
            if (_args.ContainsKey(option)) odd.Add("--" + option);
        _noReplay = odd.Count > 0 ? $"the match was set up with {string.Join(", ", odd)}" : "";
        bool handmade = setup.Map != null && _mapHash != 0;
        if (odd.Count == 0) _sim.Recording = CommandLog.UsualStart(setup.Seed, WorldX, WorldY, WorldZ, _content, setup.Fog,
            setup.DayNight, _sim.DayStart, setup.TestMode, _sim.World.TreeScale, setup.Dominion, setup.Awakening, ChosenFactions(),
            handmade ? _sim.Map.Starts.Count : setup.Players, handmade ? setup.Map : null, handmade ? _mapHash : 0, setup.Landfall, setup.Survival ? setup.Player : -1, _sim.Mission?.Id,
            setup.WorldEvents, _sim.ConquestBattle?.Encode(), TeamsOf(setup));
    }

    /// <summary>Each player's team as set for the match, for its replay (null without teams).</summary>
    private int[]? TeamsOf(MatchSetup setup)
    {
        if (!_sim.Allies.Any) return null;
        var teams = new int[setup.Players];
        for (int p = 0; p < teams.Length; p++) teams[p] = _sim.Allies.Team(p);
        return teams;
    }

    /// <summary>Each player's faction as set for the match, for its replay (null when every player has the one in data order).</summary>
    private string?[]? ChosenFactions()
    {
        var ids = new string?[Rts.Sim.Simulation.WildPlayer];
        bool any = false;
        for (int p = 0; p < ids.Length; p++)
        {
            var f = _sim.FactionOf(p);
            if (f != _content.Factions[p % _content.Factions.Count]) { ids[p] = f.Id; any = true; }
        }
        if (!any) return null;
        int last = Array.FindLastIndex(ids, id => id != null);
        return ids[..(last + 1)];
    }

    /// <summary>
    /// Plays a saved scenario back on the new simulation, set up from its header, to the tick it was saved at,
    /// recording it again as it goes so that it can be saved on from there.
    /// </summary>
    private void PlayScenario(CommandLog scenario)
    {
        var watch = Stopwatch.StartNew();
        _sim.Recording = new CommandLog
        {
            Seed = scenario.Seed, SizeX = scenario.SizeX, SizeY = scenario.SizeY, SizeZ = scenario.SizeZ, StartUnits = scenario.StartUnits,
            StartBuildings = scenario.StartBuildings, StartLairs = scenario.StartLairs, StartCities = scenario.StartCities,
            ContentHash = scenario.ContentHash, Fog = scenario.Fog, DayNight = scenario.DayNight, DayStart = scenario.DayStart, TestMode = true,
            TreeScale = scenario.TreeScale, Dominion = scenario.Dominion, Awakening = scenario.Awakening, Factions = scenario.Factions,
        };
        int next = 0;
        while (_sim.Tick < scenario.Ticks)
        {
            while (next < scenario.Commands.Count && scenario.Commands[next].Tick <= _sim.Tick)
                _sim.Schedule(_sim.Tick, scenario.Commands[next++].Command);
            _sim.Step();
        }
        GD.Print($"Scenario played back to tick {_sim.Tick} in {watch.Elapsed.TotalMilliseconds:F0} ms, state hash {_sim.StateHash():X16}");
    }

    /// <summary>Test mode's Save: the match so far, as a scenario file in the scenarios folder.</summary>
    private void SaveScenario()
    {
        if (_sim.Recording is not { } log)
        {
            _testPanel?.Say($"This match cannot be saved as a scenario: {_noReplay}.");
            return;
        }
        log.Ticks = _sim.Tick;
        string? path = Replays.Save(log, $"Test mode scenario at {Clock(_sim.Tick)}", ScenarioDir, "scenario");
        GD.Print(path != null ? $"Scenario saved to {path} at tick {_sim.Tick}" : "Scenario could not be saved");
        _testPanel?.Say(path != null ? $"Saved {System.IO.Path.GetFileName(path)} at {Clock(_sim.Tick)}." : "The scenario could not be saved.");
        _testPanel?.ListScenarios();
    }

    /// <summary>Test mode's Load: the match is left for the scenario, played back to where it was saved.</summary>
    private void LoadScenario(string path)
    {
        var scenario = ReadScenario(path);
        if (scenario == null)
        {
            _testPanel?.Say($"Could not read {System.IO.Path.GetFileName(path)}.");
            return;
        }
        var last = _setup!;
        // The camera stays where it was, if the scenario's world is the same size.
        var (cx, cz) = _control.CameraColumn;
        var (yaw, pitch, distance) = (_rig.Yaw, _rig.Pitch, _rig.Distance);
        bool sameWorld = scenario.SizeX == WorldX && scenario.SizeZ == WorldZ;
        LeaveMatch();
        _scenario = scenario;
        StartMatch(last with { Seed = scenario.Seed, Fog = scenario.Fog, DayNight = scenario.DayNight, TestMode = true,
            Dominion = scenario.Dominion, Awakening = scenario.Awakening }, fromMenu: true);
        if (sameWorld) FocusCamera(cx, cz, yaw, pitch, distance);
    }

    private static string Clock(long ticks)
    {
        long seconds = Math.Max(0, ticks) / Simulation.TicksPerSecond;
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>Saves the last drawn frame as a PNG.</summary>
    public bool SaveScreenshot(string path)
    {
        var image = GetViewport().GetTexture().GetImage();
        var err = image.SavePng(path);
        GD.Print(err == Error.Ok ? $"Saved screenshot to {path}" : $"Screenshot failed: {err}");
        return err == Error.Ok;
    }

    /// <summary>Moves the camera focus to block column (x, z), optionally with a new view.</summary>
    // --omen=ID: the omen to call once the match has run OmenAtTick ticks (so its alert and its look show).
    private Rts.Sim.Content.OmenDef? _pendingOmen;
    // --event=ID: the world event to announce once the match has run OmenAtTick ticks.
    private Rts.Sim.Content.WorldEventDef? _pendingEvent;
    private const int OmenAtTick = 5 * Simulation.TicksPerSecond;

    public void FocusCamera(int x, int z, float? yaw, float pitch, float distance)
    {
        x = Math.Clamp(x, 0, WorldX - 1);
        z = Math.Clamp(z, 0, WorldZ - 1);
        // With the height slice on, the ground showing under the cut (a cave's floor), not the land cut away.
        int top = _sim.World.SurfaceHeight(x, z);
        if (_slice.On)
            for (top = Math.Min(top, _slice.Level - 1); top > 0 && !BlockInfo.IsSolid(_sim.World.Get(x, top, z)); top--) { }
        // Out at sea, the water the ships ride on, not the bed under it.
        else if (_sim.Boats.Surface(x, z) is >= 0 and var sea) top = sea;
        _rig.Position = new Vector3(x, Mathf.Max(0, top), z) * ChunkMesher.BlockSize;
        if (yaw != null) _rig.SetView(yaw.Value, pitch, distance);
    }

    /// <summary>
    /// Where the middle of the top of block (x, y, z) is drawn on screen, for scripted input: half a block
    /// lower where the block is a lowered step of the half-size ground.
    /// </summary>
    public Vector2 BlockOnScreen(int x, int y, int z) =>
        _rig.Camera.UnprojectPosition(new Vector3(x + 0.5f, y + 1f + ChunkRenderer.GroundDrop(x + 0.5f, y + 1, z + 0.5f), z + 0.5f) * ChunkMesher.BlockSize);

    /// <summary>The Options panel and what it has set (issue #398), for scripted tests.</summary>
    private static string DescribeOptions() =>
        $"options={(OptionsPanel.IsOpen ? 1 : 0)} hotkeys_page={(OptionsPanel.HotkeysShown ? 1 : 0)} {GameSettings.Describe()} {KeyBindings.Describe()} {HintPopup.Describe()}";

    // Oozes alive now, of every size (CombatSystem.Oozes.cs).
    /// <summary>Units standing as statues now, turned to stone by a basilisk (CombatSystem.Gaze.cs).</summary>
    private int StatuesNow()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Hp[i] > 0 && _sim.Units.Petrified[i] > 0) n++;
        return n;
    }

    /// <summary>Basilisks staring now (CombatSystem.Gaze.cs).</summary>
    private int StaringNow()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Hp[i] > 0 && _sim.Combat.Staring(i)) n++;
        return n;
    }

    private int OozeCount()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Content.Units[_sim.Units.Def[i]].Ooze != null) n++;
        return n;
    }

    /// <summary>UI state for scripted tests.</summary>
    public string DescribeUi()
    {
        if (_editor != null) return $"screen=editor {_editor.Describe()}";
        if (_match == null) return _lobby != null ? $"screen=lobby lobby_talk={_lobby.TalkCount}" : $"screen=start {_startScreen?.Describe()} {DescribeOptions()}";
        string screen = _endPanel is { Visible: true } ? "end" : _playback != null ? "replay" : "match";
        var lairs = _sim.Monsters.Lairs.GroupBy(l => l.Monster.Id).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Count()}");
        return $"tick={_sim.Tick} hash={_sim.StateHash():X16} computers={_computer.Count} paused={(_clock.Paused ? 1 : 0)} screen={screen} player={PlayerControl.LocalPlayer} result={Result()} " +
               $"world={_sim.World.SizeX}x{_sim.World.SizeY}x{_sim.World.SizeZ} lair_kinds={string.Join(",", lairs)} elder_lairs={_sim.Monsters.Lairs.Count(l => l.Elder)} motherlodes={string.Join(";", _sim.Monsters.Motherlodes.Select(m => $"{m.X},{m.Z}"))} dens={_unitRenderer.DenCount} den_looks={_unitRenderer.DenLooks} " +
               $"replay={(_replayPath != null ? "saved" : "none")} {(_playback != null ? $"replay_end={_playback.End} " : "")}terrain_tool={(PlayerControl.TerrainTool ? 1 : 0)} {_actionCam.Describe()} {(_finale != null ? _finale.Describe() : "finale=none")} {DescribeHighlights()} " +
               $"truce={TruceState()} deal={DealState()} {_hud.AlliesState()} {NemesisState()} " +
               $"falling={_sim.Physics.Falling.Count} going_over={_sim.Physics.Toppling.Count} wrecks={_sim.Physics.Wrecks.Count} collapses={string.Join(",", _sim.Physics.Collapses)} toppled={_sim.Physics.Toppled} tower_riders={_sim.Physics.Riders} tower_dodges={_sim.Combat.TowerDodges} debris_hits={_sim.Combat.DebrisHits} skin_pieces={_fallingRenderer.SkinPieces} {_fallingRenderer.Cost.Take("falling")} {_dressing.Cost.Take("dressing")} {_construction.Describe()} trees_falling={_sim.Physics.FallingTrees.Count} swept={_sim.Physics.Swept} dust={_fallingRenderer.Effects} stumps={_fallingRenderer.Stumps} stumps_standing={_fallingRenderer.StumpsStanding} icons={_unitIcons.Shown} icons_fighting={_unitIcons.ShownFighting} {_combatRenderer.Describe()} {_siegeRenderer.Describe()} {_spellRenderer.Describe()} {_oozeRenderer.Describe()} {_combatRenderer.DescribeOozes()} {_mimicRenderer.Describe()} ooze_pools={_sim.Monsters.Lairs.Count(l => l.Monster.Ooze != null && !l.Cleared)} oozes={OozeCount()} conjured={_unitRenderer.Conjured} dive_rolls={_unitRenderer.Rolling} leaping={_unitRenderer.Leaping} coax_poses={_unitRenderer.CoaxPoses} {_unitRenderer.DescribeBeasts()} {_unitRenderer.DescribeCrawlers()} {_unitRenderer.DescribeSerpents()} {_unitRenderer.DescribeHoverers()} {_unitRenderer.DescribeMachines()} {_unitRenderer.DescribeShips()} {_unitRenderer.DescribeMaws()} {_combatRenderer.DescribeBurrows()} {_combatRenderer.DescribeGalleries()} {_combatRenderer.DescribeDowns()} {_combatRenderer.DescribePanic()} {_unitRenderer.DescribeAils()} {_unitRenderer.DescribeChores()} {_unitRenderer.DescribeHunters()} {_combatRenderer.DescribeChores()} {_combatRenderer.DescribeSnares()} {_unitRenderer.DescribeBurns()} {_combatRenderer.DescribeBurns()} {_ambience.DescribeFires()} {_itemRenderer.DescribeFolk()} {_burrowRenderer.DescribeEarth()} {_unitRenderer.DescribeCarts()} {_unitRenderer.DescribeBurdens()} {_unitRenderer.DescribeTrades()} {_fieldRenderer.Describe()} {_unitRenderer.DescribeClimbs()} {_unitRenderer.DescribeWater()} {_splashRenderer.Describe()} {_krakenRenderer.Describe()} {_unitRenderer.DescribeWings()} {_unitRenderer.DescribeTails()} {_unitRenderer.DescribeGore()} {_bloodRenderer.DescribeDrops()} {_unitRenderer.DescribeDowns()} {_unitRenderer.DescribePanic()} {_unitRenderer.DescribeSnares()} {_unitRenderer.DescribeHive()} {_combatRenderer.DescribeHive()} {_unitRenderer.DescribeRooting()} {_combatRenderer.DescribeRooting()} {_unitRenderer.DescribeArrivals()} {_combatRenderer.DescribeArrivals()} {_doors.Describe()} {_unitRenderer.DescribeDead()} {_unitRenderer.DescribeJelly()} {_unitRenderer.DescribeTalons()} {_unitRenderer.DescribeAmbush()} {_combatRenderer.DescribeAmbush()} talon_effects={_combatRenderer.TalonEffects} soldiers_snatched={_sim.Combat.SoldiersSnatched} snatches_shot={_sim.Combat.SnatchesShotDown} soldiers_dropped={_sim.Combat.SoldiersDropped} fall_kills={_sim.Combat.KilledByFalls} {_unitRenderer.DescribeAstride()} {_unitRenderer.DescribeMoves()} {_combatRenderer.DescribeThrows()} {_unitRenderer.DescribeMelee()} {_unitRenderer.DescribeElbows()} {_lighting.Describe()} {_outerSea.Describe()} {_townLife.Describe()} life_checks={_lifeChecks} life_changed={_lifeChanged} {_sounds.Describe()} {_hud.AlertFeed.Describe()} {_hud.Map.Describe()} {_hud.DescribeTabs()} {_control.Describe()} {_combatRenderer.DescribeGazes()} {_unitRenderer.DescribeGlares()} basilisk_stares={_sim.Combat.Stares} stares_broken={_sim.Combat.StaresBroken} petrified_total={_sim.Combat.Petrifications} statues_freed={_sim.Combat.StatuesFreed} statues_crumbled={_sim.Combat.StatuesCrumbled} gazes_dodged={_sim.Combat.GazesDodged} gazes_screened={_sim.Combat.GazeScreened} statues_now={StatuesNow()} staring_now={StaringNow()}" +
               (_testPanel != null ? " " + _testPanel.Describe() : "") + (_tutorial != null ? " " + _tutorial.Describe() : " tutorial=0") + (_mission != null ? " " + _mission.Describe() : " mission=none") + $" conquest_battle={_sim.ConquestBattle?.Region.Id ?? "none"} conquest_given={_sim.Conquest.GuardIds.Count + _sim.Conquest.BoonUnits}" + " " + DescribeOptions() + DescribeNet();
    }

    /// <summary>For scripted tests: nemeses alive, the first one's rank, scar and what it is doing, and how many are drawn (NemesisSystem.cs).</summary>
    private string NemesisState()
    {
        var all = _sim.Nemeses.All;
        var first = all.Count > 0 ? all[0] : null;
        return $"nemeses={all.Count} nemeses_risen={_sim.Nemeses.Risen} nemesis_rank={first?.Rank ?? 0} nemesis_scar={first?.Scar.ToString().ToLowerInvariant() ?? "none"} " +
               $"nemesis_doing={first?.Vendetta.ToString().ToLowerInvariant() ?? "none"} nemesis_bounty={(first != null ? _sim.Bounties.On(first.Target)?.Gold ?? 0 : 0)} nemeses_drawn={NemesisRenderer.Shown}";
    }

    /// <summary>
    /// For scripted tests: the truce with your first rival in the match: peace, ending (broken off), offered (by
    /// you), asked (by them), open (one can be offered), wait (not yet after the last one) or none (no rival).
    /// </summary>
    private string TruceState()
    {
        int me = PlayerControl.LocalPlayer;
        int rival = _sim.Match.Players.FirstOrDefault(p => p != me, -1);
        if (rival < 0) return "none";
        var t = _sim.Truces;
        if (t.AtPeace(me, rival)) return t.BrokenBy(me, rival) >= 0 ? "ending" : "peace";
        if (t.Offered(me, rival)) return "offered";
        if (t.Offered(rival, me)) return "asked";
        return t.CanOffer(me, rival) ? "open" : "wait";
    }

    /// <summary>For scripted tests: the trade deal with your first rival: on, offered, asked, open, wait or none.</summary>
    private string DealState()
    {
        int me = PlayerControl.LocalPlayer;
        int rival = _sim.Match.Players.FirstOrDefault(p => p != me, -1);
        if (rival < 0) return "none";
        var d = _sim.Deals;
        if (d.Partners(me, rival)) return "on";
        if (d.Offered(me, rival)) return "offered";
        if (d.Offered(rival, me)) return "asked";
        return d.CanOffer(me, rival) ? "open" : "wait";
    }

    /// <summary>How the match went for you, for scripted tests: none while it goes on.</summary>
    private string Result()
    {
        if (!_ended) return "none";
        var match = _sim.Match;
        int me = PlayerControl.LocalPlayer;
        if (!match.Players.Contains(me)) return "over";
        if (match.InPlay(me) || match.Won(me)) return "victory";
        return match.Over && match.Winner < 0 ? "draw" : "defeat";
    }

    private void ApplySlice()
    {
        var cut = _slice.CutHeight;
        _terrain.SetSlice(cut);
        _chunks.SetSliced(cut != null);
        _lighting.LandChanged();
        float y = cut ?? 100000f;
        _unitRenderer.Material.SetShaderParameter("slice_y", y);
        _unitRenderer.SetDetailSlice(y);
        _selectionRenderer.Material.SetShaderParameter("slice_y", y);
        _ghostRenderer.SetSlice(y);
        _combatRenderer.SetSlice(y);
        _bloodRenderer.Material.SetShaderParameter("slice_y", y);
        _wakeRenderer.Material.SetShaderParameter("slice_y", y);
        _splashRenderer.Material.SetShaderParameter("slice_y", y);
        _krakenRenderer.SetSlice(y);
        _oozeRenderer.SetSlice(y);
        _corruptionRenderer.Material.SetShaderParameter("slice_y", y);
        _iceRenderer.Material.SetShaderParameter("slice_y", y);
        _smokeRenderer.Material.SetShaderParameter("slice_y", y);
        _locustRenderer.Material.SetShaderParameter("slice_y", y);
        _siegeRenderer.SetSlice(y);
        _itemRenderer.SetSlice(y);
        _ambience.SetSlice(y);
        _penRenderer.SetSlice(y);
        _worksRenderer.SetSlice(y);
        _fieldRenderer.SetSlice(y);
        _construction.SetSlice(y);
        _oreRenderer.SetSlice(y);
        _unitIcons.Material.SetShaderParameter("slice_y", y);
    }

    /// <summary>
    /// Match setup. Default: the usual start (see <see cref="Simulation.SetUpUsualStart"/>), a town hall at
    /// each start area with four of every unit type that is trained in front of it, a wolf lair with its
    /// pack on the way from each start to the map centre, and a town for each city-state. Stress mode
    /// (count >= 0): the town halls, then that many units of yours in a square around the focus (columns
    /// without ground, such as deep water, are skipped); they are all on one side so that the walking
    /// benchmark measures walking, not a battle.
    /// </summary>
    /// <summary>
    /// --golems=N: N stone golems (see Detail/Sculpted; scenery, not units of the rules) in rows of four, eight
    /// columns apart, from six columns east and north of block (fx, fz), each on the ground under it, in the
    /// colour of player 1 (--golem-yaw=DEGREES turns them; 0 faces south, +Z).
    /// </summary>
    private void PlaceGolems(int count, int fx, int fz)
    {
        float bs = ChunkMesher.BlockSize;
        float yaw = Mathf.DegToRad(ArgFloat(_args, "golem-yaw", 0f));
        for (int k = 0; k < count; k++)
        {
            int x = Math.Clamp(fx + 6 + k % 4 * 8, 1, WorldX - 2), z = Math.Clamp(fz + 6 + k / 4 * 8, 1, WorldZ - 2);
            int y = _sim.World.SurfaceHeight(x, z) + 1;
            _unitRenderer.Showpieces.Add(("golem", new Vector3(x + 0.5f, y, z + 0.5f) * bs, yaw, UnitRenderer.TeamColors[1]));
        }
        GD.Print($"Golems: {count} from {fx + 6},{fz + 6}");
    }

    /// <summary>
    /// --poses[=X,Z]: every unit type (each model once) whose detailed model has arms, striking where it stands, in rows
    /// of ten 1.6 columns apart, eight columns between rows, facing south (+z) from block (X, Z). Prints each
    /// row's models and where its middle is, so a script can look at them.
    /// </summary>
    private void PlacePosers(string at, int fx, int fz)
    {
        int cx = fx, cz = fz + 4;
        var parts = at.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0], out var px) && int.TryParse(parts[1], out var pz)) (cx, cz) = (px, pz);
        float bs = ChunkMesher.BlockSize;
        var team = UnitRenderer.TeamColors[1];
        var seen = new HashSet<string>();
        var row = new List<string>();
        int n = 0;
        foreach (var def in _sim.Content.Units)
        {
            if (!def.CanAttack || !seen.Add(def.Model)) continue;
            if (!Detail.Sculpted.Rigs.TryGetValue(def.Model, out var rig) || rig.Bones == null && Array.IndexOf(rig.Roles, Detail.Role.ArmB) < 0) continue;
            float x = cx + 0.5f + (n % 10 - 4.5f) * 1.6f, z = cz + 0.5f + n / 10 * 8f;
            int y = _sim.World.SurfaceHeight(Math.Clamp((int)x, 0, WorldX - 1), Math.Clamp((int)z, 0, WorldZ - 1)) + 1;
            _unitRenderer.Posers.Add(new UnitRenderer.Poser(def.Model, new Vector3(x, y, z) * bs, 0f, team, UnitRenderer.StrikeOf(def), def.Shield > 0));
            row.Add($"{def.Model}:{UnitRenderer.StrikeOf(def)}");
            n++;
            if (n % 10 == 0 || n == 0)
            {
                GD.Print($"Poses row {n / 10 - 1} at {cx},{cz + (n / 10 - 1) * 8}: {string.Join(" ", row)}");
                row.Clear();
            }
        }
        if (row.Count > 0) GD.Print($"Poses row {n / 10} at {cx},{cz + n / 10 * 8}: {string.Join(" ", row)}");
        // A row of workers at work after the fighters: hammering, chopping, hoeing and fishing.
        int workZ = cz + ((n + 9) / 10) * 8;
        var works = Works;
        for (int k = 0; k < works.Length; k++)
        {
            float x = cx + 0.5f + (k - 1.5f) * 1.6f, z = workZ + 0.5f;
            int y = _sim.World.SurfaceHeight(Math.Clamp((int)x, 0, WorldX - 1), Math.Clamp((int)z, 0, WorldZ - 1)) + 1;
            _unitRenderer.Posers.Add(new UnitRenderer.Poser("worker", new Vector3(x, y, z) * bs, 0f, team, works[k], false, Period: UnitRenderer.WorkBeat(works[k])));
        }
        GD.Print($"Poses work row at {cx},{workZ}: {string.Join(" ", works)}");
        GD.Print($"Poses: {n} models with arms of their own");
    }

    private static readonly Detail.Strike[] Works = { Detail.Strike.Hammer, Detail.Strike.Chop, Detail.Strike.Hoe, Detail.Strike.Fish };

    /// <summary>
    /// --lab=MODE[:MODEL,MODEL...]: unit models put through their motions (scenery, in player 1's colour) in a row two
    /// and a half columns apart facing south (+z), four columns south of the camera focus, twelve to a row: MODE is
    /// idle, walk, paces (from a slow walk up to the lab's speed in four steps, each gait of a beast in turn), charge (a rider gathering speed, its lance coming down, and its blows as it gets there), footwork (stepping round a square with its guard up and its face one way), fly, land, strike, work (hammering, chopping, hoeing and fishing, one after another along the row), tend (a
    /// healer's heal every two seconds), carry (every kind of goods in turn lifted, borne, laid by and thrown off), climb (up a face, over the edge and down again, slowly and fast), wade and swim (through water to the waist, none of it to be seen), moves (a boss's telegraphed moves, each kind wound up and landed in turn), hunt (a hunter stalking, shooting and bringing its deer home), die,
    /// down (knocked flat, lying dazed and getting up, on its back and its face by turns), burrow (a rockmaw digging itself in, going along under the turf, bursting up or driven up), reel (everything in turn, see UnitRenderer.Poser), cut or bend (how a model is cut into limbs and rigged); with
    /// no models named, every fighting unit type's model. A model striking strikes as its unit type does, at its own pace.
    /// --lab-gap=COLUMNS sets how far apart they stand and --lab-turn=DEGREES turns each where it stands.
    /// </summary>
    private void PlaceLab(string spec, int fx, int fz)
    {
        var bits = spec.Split(':', 2);
        string mode = bits[0].Length > 0 ? bits[0] : "reel";
        // cut: standing with their limbs held out and each part tinted, to see how each model is cut into limbs.
        if (mode == "cut") (mode, Detail.DetailedUnits.Splay) = ("idle", 0.7f);
        // bend: put through their joints with each part tinted, to see what goes with which bone (rigged models).
        if (mode == "bend") (mode, Detail.DetailedUnits.Bend) = ("idle", true);
        bool work = mode == "work", tend = mode == "tend";
        if (work || tend) mode = "strike";
        var wanted = bits.Length > 1 ? bits[1].Split(',', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();
        var byModel = new Dictionary<string, UnitDef>();
        foreach (var def in _sim.Content.Units)
            if (def.CanAttack && Detail.DetailedUnits.Has(def.Model)) byModel.TryAdd(def.Model, def);
        var models = wanted.Length > 0 ? new List<string>(wanted) : new List<string>(byModel.Keys);
        float bs = ChunkMesher.BlockSize;
        var team = UnitRenderer.TeamColors[mode == "hurt" ? 0 : 1];
        int n = 0;
        // --lab-gap=COLUMNS apart along the row, --lab-turn=DEGREES turned from facing south (90 nose to tail along
        // the row, to see beasts side on from the south).
        _labGap = Math.Max(1f, ArgFloat(_args, "lab-gap", 2.5f));
        float labTurn = Mathf.DegToRad(ArgFloat(_args, "lab-turn", 0f));
        // On level ground if there is any near, so feet can be seen to stand on it; and looked at from close up. A row
        // of big models far apart is a long one: where no level ground is as wide, on open ground within a block or
        // two of level with nothing standing south of it, where it is looked at from; failing that, on the widest
        // level ground there is.
        int across = (int)(Math.Min(models.Count, 12) * _labGap) + 4, deep = 6 + (models.Count - 1) / 12 * 7;
        int found = 0;
        for (int slack = 0; found == 0 && slack <= 2; slack++)
            if (LevelNear(fx, fz, across, deep, slack) is { } open) ((fx, fz), found) = (open, across);
        for (int wide = across * 3 / 4; found == 0 && wide >= 6; wide = wide * 3 / 4)
            if (LevelNear(fx, fz, wide, deep, 0) is { } level) ((fx, fz), found) = (level, wide);
        _labAt = new Vector3(fx + 0.5f, _sim.World.SurfaceHeight(fx, fz + 4) + 1, fz + 4.5f) * bs;
        _labAcross = Math.Min(models.Count, 12);
        _rig.MinDistance = Math.Min(_rig.MinDistance, 1.2f);
        if (_args.TryGetValue("lab-speed", out var labSpeed) && float.TryParse(labSpeed, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float blocksASecond))
            UnitRenderer.LabSpeed = blocksASecond * bs;
        var onBones = new List<string>();
        foreach (string model in models)
        {
            if (!Detail.DetailedUnits.Has(model)) { GD.Print($"Lab: no detailed model {model}"); continue; }
            if (Detail.Sculpted.Rigs.TryGetValue(model, out var rig) && rig.Bones != null) onBones.Add(model);
            byModel.TryGetValue(model, out var def);
            float x = fx + 0.5f + (n % 12 - Math.Min(models.Count, 12) / 2f + 0.5f) * _labGap, z = fz + 4.5f + n / 12 * 7f;
            int y = _sim.World.SurfaceHeight(Math.Clamp((int)x, 0, WorldX - 1), Math.Clamp((int)z, 0, WorldZ - 1)) + 1;
            var style = def != null ? UnitRenderer.StrikeOf(def) : Detail.Strike.Swing;
            float period = def != null ? def.AttackTicks / (float)Simulation.TicksPerSecond : UnitRenderer.PoseSeconds;
            // work: hammering, chopping, hoeing and fishing, one after another along the row.
            if (work) (style, period) = (Works[n % Works.Length], UnitRenderer.WorkBeat(Works[n % Works.Length]));
            if (tend) (style, period) = (Detail.Strike.Tend, 2f);
            _unitRenderer.Posers.Add(new UnitRenderer.Poser(model, new Vector3(x, y, z) * bs, labTurn, team, style, def is { Shield: > 0 }, mode, period, n % 4,
                mode == "moves" ? def?.Boss?.Moves : null));
            n++;
        }
        GD.Print($"Lab: {n} models, {mode}, from {fx},{fz + 4}, on ground for {found} of {across} columns");
        // For scripted checks: the models of the row that move on bones of a rig file (Sculpted.Rigged).
        GD.Print($"Lab on bones: {string.Join(",", onBones)}");
    }

    private Vector3 _labAt;

    /// <summary>Whether <see cref="_labAt"/> is the first lane of --duels, the lanes four columns apart southward.</summary>
    private bool _labLanes;
    private int _labAcross;
    private float _labGap = 2.5f;

    /// <summary>
    /// The camera on the lab's row (--lab) from <paramref name="distance"/> metres: on the model <paramref name="slot"/>
    /// places along its first row (0 the first; negative, the row's middle), <paramref name="height"/> metres up it.
    /// </summary>
    public void LookAtLab(float yaw, float pitch, float distance, float slot, float height)
    {
        float along = slot < 0f ? 0f : (slot - _labAcross / 2f + 0.5f) * _labGap * ChunkMesher.BlockSize;
        _rig.Position = _labLanes ? _labAt + new Vector3(0f, height, Mathf.Max(0f, slot) * 4f * ChunkMesher.BlockSize)
            : _labAt + new Vector3(along, height, 0f);
        _rig.SetView(yaw, pitch, distance);
    }

    /// <summary>How many wounds of a kind have been drawn, for scripted input: bloodied, red, limping, clutching, spurts or necks.</summary>
    public long WoundsSeen(string what) => what switch
    {
        "spurts" => _bloodRenderer.Spurts, "necks" => _bloodRenderer.NecksSpurting, _ => _unitRenderer.WoundsSeen(what),
    };

    /// <summary>How many units have been drawn knocked off their feet, for scripted input (see <see cref="UnitRenderer.DownsSeen"/>).</summary>
    public int DownsSeen(string what) => _unitRenderer.DownsSeen(what);

    /// <summary>The camera on the neck of whoever's head was struck off last, if any is drawn now, for scripted input.</summary>
    public void LookAtNeck(float yaw, float pitch, float distance)
    {
        if (_unitRenderer.Stumps.Count == 0) return;
        _rig.Position = _unitRenderer.Stumps.MinBy(s => s.Since).At;
        _rig.SetView(yaw, pitch, distance);
    }

    /// <summary>How many units have been drawn losing their nerve, for scripted input (see <see cref="UnitRenderer.PanicSeen"/>).</summary>
    public int PanicSeen(string what) => _unitRenderer.PanicSeen(what);
    /// <summary>How many units have been drawn off balance, winded, coughing and so on, for scripted input (see <see cref="UnitRenderer.AilSeen"/>).</summary>
    public int AilSeen(string what) => _unitRenderer.AilSeen(what);

    /// <summary>How much of what soldiers do between fights has been seen, for scripted input (see <see cref="UnitRenderer.ChoreSeen"/>).</summary>
    public int ChoreSeen(string what) => _unitRenderer.ChoreSeen(what);

    /// <summary>The camera on a unit that is at it now (see <see cref="UnitRenderer.ChoreUnit"/>); false when nobody is.</summary>
    public bool LookAtChore(string what, float yaw, float pitch, float distance)
    {
        int i = _unitRenderer.ChoreUnit(what);
        if (i < 0) return false;
        LookAtBody(i, yaw, pitch, distance);
        return true;
    }

    /// <summary>What hunters have been seen at, for scripted input (see <see cref="UnitRenderer.HuntSeen"/>).</summary>
    public int HuntSeen(string what) => _unitRenderer.HuntSeen(what);

    /// <summary>The camera on a hunter that is at it now (see <see cref="UnitRenderer.HunterAt"/>), YAW from behind its back; false when nobody is.</summary>
    public bool LookAtHunter(string what, float yaw, float pitch, float distance)
    {
        int i = _unitRenderer.HunterAt(what);
        if (i < 0) return false;
        LookAtBody(i, yaw, pitch, distance);
        return true;
    }

    /// <summary>Ripens the wheat on every field, for scripted input (see <see cref="FieldRenderer.Ripen"/>).</summary>
    public void RipenFields() => _fieldRenderer.Ripen();

    /// <summary>The camera on the body of whoever broke last, if they are still there, for scripted input.</summary>
    public void LookAtPanic(float yaw, float pitch, float distance)
    {
        int unit = _sim.Units.IndexOf(_unitRenderer.PanicLast);
        if (unit >= 0) LookAtBody(unit, yaw, pitch, distance);
    }

    /// <summary>How many units have been drawn caught or coming free, for scripted input (see <see cref="UnitRenderer.SnareSeen"/>).</summary>
    public int SnareSeen(string what) => _unitRenderer.SnareSeen(what);

    /// <summary>The camera on the body of whoever was caught last (see <see cref="UnitRenderer.SnareLast"/>), if they are still there, for scripted input.</summary>
    public void LookAtSnared(float yaw, float pitch, float distance)
    {
        int unit = _sim.Units.IndexOf(_unitRenderer.SnareLast);
        if (unit >= 0) LookAtBody(unit, yaw, pitch, distance);
    }

    /// <summary>How many units have been drawn catching fire, putting it out or burning to death, for scripted input (see <see cref="UnitRenderer.BurnSeen"/>).</summary>
    public int BurnSeen(string what) => _unitRenderer.BurnSeen(what);

    /// <summary>How many units have been drawn coming out of a door or a grave, changing, or jumping aboard or ashore, for scripted input (see <see cref="UnitRenderer.ComingSeen"/>).</summary>
    public int ComingSeen(string what) => _unitRenderer.ComingSeen(what);

    /// <summary>The camera on the body of whoever caught fire last (see <see cref="UnitRenderer.BurnLast"/>), or on where the last one burnt to death if they are gone or <paramref name="dead"/> says so, for scripted input.</summary>
    public void LookAtBurning(float yaw, float pitch, float distance, bool dead)
    {
        int unit = dead ? -1 : _sim.Units.IndexOf(_unitRenderer.BurnLast);
        if (unit >= 0) LookAtBody(unit, yaw, pitch, distance);
        else if (_unitRenderer.BurntAt is { } at)
        {
            _rig.Position = at + Vector3.Up * 0.3f;
            _rig.SetView(yaw, pitch, distance);
        }
    }

    /// <summary>The camera on the body of whoever was knocked off their feet last, if they are still there, for scripted input.</summary>
    public void LookAtDown(float yaw, float pitch, float distance)
    {
        int unit = _sim.Units.IndexOf(_unitRenderer.DownLast);
        if (unit >= 0) LookAtBody(unit, yaw, pitch, distance);
    }

    /// <summary>The camera on the body of the unit at <paramref name="unit"/> rather than on the ground under it, for scripted input.</summary>
    public void LookAtBody(int unit, float yaw, float pitch, float distance)
    {
        var u = _sim.Units;
        LookAtBody((new Vector3(u.X[unit].ToFloat(), u.Y[unit], u.Z[unit].ToFloat()) + UnitRenderer.ShiftAt(_sim, unit)) * ChunkMesher.BlockSize, yaw, pitch, distance);
    }

    /// <summary>The same of somebody standing at <paramref name="feet"/> (metres).</summary>
    public void LookAtBody(Vector3 feet, float yaw, float pitch, float distance)
    {
        _rig.Position = feet + Vector3.Up * (1.1f * ChunkMesher.BlockSize);
        _rig.SetView(yaw, pitch, distance);
    }

    /// <summary>
    /// The column nearest (<paramref name="fx"/>, <paramref name="fz"/>), within 48 of it, south of which the ground is
    /// level and open for <paramref name="across"/> columns east to west and <paramref name="deep"/> north to south;
    /// null if there is none. With <paramref name="slack"/>, the ground may be that many blocks higher or lower than
    /// in the middle, and nothing (a tree, a building, a hill) may stand in the 24 columns south of it, where the
    /// lab is looked at from.
    /// </summary>
    private (int X, int Z)? LevelNear(int fx, int fz, int across, int deep, int slack)
    {
        var world = _sim.World;
        int view = slack > 0 ? 24 : 0;
        bool Level(int cx, int cz)
        {
            int x0 = cx - across / 2, x1 = x0 + across, z0 = cz + 1, z1 = cz + 2 + deep;
            if (x0 < 1 || z0 < 1 || x1 >= WorldX - 1 || z1 + view >= WorldZ - 1) return false;
            int h = world.SurfaceHeight(cx, cz + 4);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int top = world.SurfaceHeight(x, z);
                if (Math.Abs(top - h) > slack || world.Get(x, top, z) is not (BlockType.Grass or BlockType.Soil or BlockType.Sand)
                    || world.Get(x, top + 1, z) != BlockType.Air) return false;
            }
            for (int z = z1 + 1; z <= z1 + view; z++)
            for (int x = x0; x <= x1; x++)
                if (world.SurfaceHeight(x, z) > h + 2) return false;
            return true;
        }
        for (int r = 0; r <= 48; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) == r && Level(fx + dx, fz + dz)) return (fx + dx, fz + dz);
        return null;
    }

    /// <summary>
    /// --falls[=X,Z]: the models of every unit type that can fight (each model once), dying over and over where they
    /// stand in rows of eight 1.6 columns apart, six columns between rows, facing south (+z) from block (X, Z): each in
    /// turn falls back, forwards (bled out), onto its side, or with its head struck off (see UnitRenderer.Poser).
    /// </summary>
    private void PlaceFallers(string at, int fx, int fz)
    {
        int cx = fx, cz = fz + 4;
        var parts = at.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0], out var px) && int.TryParse(parts[1], out var pz)) (cx, cz) = (px, pz);
        float bs = ChunkMesher.BlockSize;
        var team = UnitRenderer.TeamColors[1];
        var seen = new HashSet<string>();
        int n = 0;
        foreach (var def in _sim.Content.Units)
        {
            if (!def.CanAttack || !seen.Add(def.Model) || !Detail.DetailedUnits.Has(def.Model)) continue;
            float x = cx + 0.5f + (n % 8 - 3.5f) * 1.6f, z = cz + 0.5f + n / 8 * 6f;
            int y = _sim.World.SurfaceHeight(Math.Clamp((int)x, 0, WorldX - 1), Math.Clamp((int)z, 0, WorldZ - 1)) + 1;
            _unitRenderer.Posers.Add(new UnitRenderer.Poser(def.Model, new Vector3(x, y, z) * bs, 0f, team, UnitRenderer.StrikeOf(def), def.Shield > 0, "die", Kind: n % 4));
            n++;
        }
        GD.Print($"Falls: {n} models from {cx},{cz}");
    }

    /// <summary>
    /// --showcase[=X,Z]: a scene to look at the sculpted models (see Detail/Sculpted), all showpieces in player 1's
    /// colour rather than units of the rules: a golem with an orc on its back at block (X, Z) (by default six
    /// columns east and twelve south of the camera focus), an orc spearman and an orc worker in front of it,
    /// two wolves and a wolf rider about it, two knights, and a Dusk Warden to its west.
    /// </summary>
    private void PlaceShowcase(string at, int fx, int fz)
    {
        int cx = fx + 6, cz = fz + 12;
        var parts = at.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0], out var px) && int.TryParse(parts[1], out var pz)) (cx, cz) = (px, pz);
        float bs = ChunkMesher.BlockSize;
        var team = UnitRenderer.TeamColors[1];
        void Put(string model, float dx, float dz, float yawDegrees)
        {
            float x = cx + 0.5f + dx, z = cz + 0.5f + dz;
            int y = _sim.World.SurfaceHeight(Math.Clamp((int)x, 0, WorldX - 1), Math.Clamp((int)z, 0, WorldZ - 1)) + 1;
            _unitRenderer.Showpieces.Add((model, new Vector3(x, y, z) * bs, Mathf.DegToRad(yawDegrees), team));
        }
        Put("stone_giant", 0, 0, 0); // Sawyer's model, as the hills' stone giants are drawn
        Put("orcs/spearman", -2.6f, 4.2f, 15);
        Put("orcs/worker", 2.8f, 3.6f, -20);
        Put("wolf", -5.2f, 2, 35);
        Put("wolf", 5.6f, 5.4f, -50);
        Put("wolf_rider", 0.4f, 6.4f, 5);
        Put("tusker", -4.4f, 6.8f, 20);
        Put("knight", -1.6f, 8.6f, 0);
        Put("knight", 1.8f, 8.4f, -35);
        // Sawyer's Meshy AI troops in a row behind the knights.
        Put("worker", -6f, 11.5f, 0);
        Put("militia", -4f, 11.5f, 0);
        Put("spearman", -2f, 11.5f, 0);
        Put("pathfinder", 0f, 11.5f, 0);
        Put("archer", 2f, 11.5f, 0);
        Put("mage", 4f, 11.5f, 0);
        Put("healer", 5.3f, 9.8f, 0);
        Put("foreman", -3f, 9.8f, 0);
        Put("battle_mage", 1f, 9.8f, 0);
        Put("rider", 6.5f, 11.5f, 0);
        // The evolved forms in a row in front, with a shot of their own.
        Put("tunneller", -8f, 15.5f, 0);
        Put("demolisher", -6f, 15.5f, 0);
        Put("longbowman", -4f, 15.5f, 0);
        Put("ranger", -2f, 15.5f, 0);
        Put("lancer", -6.5f, 18f, 0);
        Put("outrider", -3f, 18f, 0);
        Put("battle_priest", 0f, 15.5f, 0);
        Put("seer", -3.5f, 22f, 0);
        Put("dusk_warden", -8.5f, -1.5f, 40);
        GD.Print($"Showcase at {cx},{cz}");
    }

    private void SpawnUnits(int count, int fx, int fz)
    {
        if (count < 0)
        {
            foreach (int id in _sim.SetUpUsualStart())
                _spawned.Add((_sim.Units.Owner[_sim.Units.IndexOf(id)], id));
            foreach (var lair in _sim.Monsters.Lairs)
                GD.Print($"Wolf lair {lair.Id}: {lair.Monster.Id} den at {lair.X},{lair.Z}, pack of {lair.Pack.Count}");
            foreach (var town in _sim.Cities.Towns)
                GD.Print($"City-state {town.Def.Id}: town {town.Id} with its market at {town.X},{town.Y},{town.Z}, lair {town.LairId}");
            return;
        }
        _sim.PlaceStartingBuildings();
        var defs = _sim.Content.StartUnits;
        int side = (int)Math.Ceiling(Math.Sqrt(count));
        for (int k = 0; _spawned.Count < count && k < count * 4; k++)
        {
            int x = Math.Clamp(fx - side / 2 + k % side, 0, WorldX - 1);
            int z = Math.Clamp(fz - side / 2 + k / side, 0, WorldZ - 1);
            int id = _sim.SpawnUnit(PlayerControl.LocalPlayer, defs[k % defs.Count].Id, x, z);
            if (id > 0) _spawned.Add((PlayerControl.LocalPlayer, id));
        }
    }

    /// <summary>
    /// --dusk-party=N: N of each soldier type that is trained and, if your faction heals the dusk tree, two of
    /// each of its healers, yours, in ranks of eight two columns apart from fifteen columns off the dusk tree
    /// (east if the ground there is about level with it, else west, south or north), out of its warden's
    /// reach. Nobody moves until ordered.
    /// </summary>
    private void SpawnDuskParty(int n)
    {
        var tree = _sim.DuskTree;
        if (!tree.Exists) return;
        int me = PlayerControl.LocalPlayer;
        var kinds = new List<UnitDef>();
        foreach (var d in _sim.Content.StartUnits)
            if (d.Role != UnitRole.Worker && d.CanAttack)
                for (int k = 0; k < n; k++) kinds.Add(d);
        if (tree.UseFor(me) == DuskTreeUse.Heal)
            foreach (var d in _sim.Content.Units)
                if (d.Heal > 0 && d.Faction == _sim.Economy.Faction(me)) { kinds.Add(d); kinds.Add(d); }
        // The first side (east, west, south, north) whose ground fifteen columns out is about level with the tree's.
        int dx = 1, dz = 0;
        foreach (var (sx, sz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            int g = Walk.GroundLevel(_sim.World, tree.X + 15 * sx, tree.Z + 15 * sz);
            if (g >= 0 && Math.Abs(g - tree.Y) <= 3) { (dx, dz) = (sx, sz); break; }
        }
        for (int k = 0, placed = 0; placed < kinds.Count && k < kinds.Count * 4; k++)
        {
            int along = 15 + k / 8 * 2, across = -7 + k % 8 * 2;
            int x = Math.Clamp(tree.X + dx * along - dz * across, 0, WorldX - 1);
            int z = Math.Clamp(tree.Z + dz * along + dx * across, 0, WorldZ - 1);
            int id = _sim.SpawnUnit(me, kinds[placed].Id, x, z);
            if (id > 0) { _spawned.Add((me, id)); placed++; }
        }
    }

    /// <summary>
    /// --battle: n soldiers a side, every soldier type its faction starts with in turn, in ranks of eight two columns apart: yours
    /// six columns west of the focus facing east, the enemy's six columns east of it, and an enemy house
    /// about fourteen columns north of the focus where the ground allows. Nobody moves until ordered (or
    /// attacked). Both sides get <see cref="BattleMana"/> mana, so their mages can cast without a shrine.
    /// </summary>
    private void SpawnBattle(int n, int fx, int fz)
    {
        for (int side = 0; side < 2; side++) _sim.Economy.Player(side).Mana = Math.Max(_sim.Economy.Player(side).Mana, BattleMana);
        for (int side = 0; side < 2; side++)
        {
            // Each side's own soldiers: its faction's units in place of those it replaces (--factions).
            var soldiers = new List<string>();
            foreach (var d in _sim.FactionOf(side).StartUnits)
                if (d.Role != UnitRole.Worker && d.CanAttack) soldiers.Add(d.Id);
            if (soldiers.Count == 0) continue;
            int dir = side == 0 ? -1 : 1;
            for (int k = 0, placed = 0; placed < n && k < n * 4; k++)
            {
                int x = Math.Clamp(fx + dir * (6 + k / 8), 0, WorldX - 1);
                int z = Math.Clamp(fz - 7 + k % 8 * 2, 0, WorldZ - 1);
                if (_sim.SpawnUnit(side, soldiers[placed % soldiers.Count], x, z) > 0) placed++;
            }
        }
        var house = _sim.Content.Building("house");
        for (int k = 0; k < 64; k++)
            if (_sim.Economy.PlaceFinished(1, house, fx - 4 + k % 8, fz - 14 - k / 8) != null) break;
    }

    /// <summary>
    /// --duels=A:B,C:D:N,...: a pair for each entry, one behind the other from the focus southward, four columns apart:
    /// one of A for you on the west, and one of B for the enemy on the east, standing its ground as far off as A
    /// reaches less one (at most ten columns, or N if given; a column for one that strikes close up). So every kind of
    /// blow, shot and spell can be seen side by side. Either may be given company, as A+E: an E of its side two columns
    /// behind it and one to the south (a healer to tend it, say), the two of them standing their ground.
    /// Both sides get <see cref="BattleMana"/> mana. The camera may come as close as in the lab, and the scripted
    /// <c>lab YAW PITCH DISTANCE [LANE [HEIGHT]]</c> looks at the middle of a lane (the first if none is given) from
    /// that far, HEIGHT metres over the ground.
    /// </summary>
    private void SpawnDuels(string spec, int fx, int fz)
    {
        _labAt = new Vector3(fx + 0.5f, _sim.World.SurfaceHeight(fx, fz) + 1, fz + 0.5f) * ChunkMesher.BlockSize;
        _labLanes = true;
        _rig.MinDistance = Math.Min(_rig.MinDistance, 1.2f);
        for (int side = 0; side < 2; side++) _sim.Economy.Player(side).Mana = Math.Max(_sim.Economy.Player(side).Mana, BattleMana);
        UnitDef? Find(string id)
        {
            foreach (var d in _sim.Content.Units)
                if (d.Id == id) return d;
            return null;
        }
        void Hold(int id)
        {
            if (id > 0) _sim.Units.Stance[_sim.Units.IndexOf(id)] = UnitStance.Hold;
        }
        int lane = 0;
        foreach (var entry in spec.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = entry.Split(':');
            var west = parts[0].Split('+');
            var east = parts.Length > 1 ? parts[1].Split('+') : Array.Empty<string>();
            UnitDef? a = Find(west[0]), b = east.Length > 0 ? Find(east[0]) : null;
            if (a == null || b == null || (west.Length > 1 && Find(west[1]) == null) || (east.Length > 1 && Find(east[1]) == null))
            {
                GD.PrintErr($"--duels: no such pair of unit types: {entry}");
                continue;
            }
            int gap = parts.Length > 2 && int.TryParse(parts[2], out int given) ? given
                : a.IsRanged ? Math.Clamp(a.Range.FloorToInt() - 1, 3, 10) : 1;
            int z = Math.Clamp(fz + lane++ * 4, 0, WorldZ - 1);
            int x = Math.Clamp(fx - gap / 2, 0, WorldX - 1);
            int mine = _sim.SpawnUnit(0, a.Id, x, z);
            int theirs = _sim.SpawnUnit(1, b.Id, Math.Clamp(x + gap, 0, WorldX - 1), z);
            if (a.IsRanged || east.Length > 1) Hold(theirs);
            if (west.Length > 1)
            {
                Hold(mine);
                Hold(_sim.SpawnUnit(0, west[1], Math.Clamp(x - 2, 0, WorldX - 1), Math.Clamp(z + 1, 0, WorldZ - 1)));
            }
            if (east.Length > 1) Hold(_sim.SpawnUnit(1, east[1], Math.Clamp(x + gap + 2, 0, WorldX - 1), Math.Clamp(z + 1, 0, WorldZ - 1)));
        }
    }

    /// <summary>
    /// --lineup: for players 0 and 1, every unit type their faction can have (but boats), in data order, one every
    /// three columns from west to east centred on the focus, in rows of <see cref="LineupRow"/>
    /// <see cref="LineupGap"/> apart: player 0's from nine columns north of it on northward, player 1's from nine
    /// south on southward, 18 apart, more than any unit sees, and on the hold stance, so that nobody walks off to fight.
    /// </summary>
    private const int LineupRow = 24, LineupGap = 8;

    private void SpawnLineup(int fx, int fz)
    {
        for (int player = 0; player < 2; player++)
        {
            var faction = _sim.Economy.Faction(player);
            var types = new List<UnitDef>();
            // --lineup-units=a,b,c: only these types, in this order (a close look at a few models side by side)
            var only = _args.TryGetValue("lineup-units", out var list) ? list.Split(',') : null;
            if (only != null)
            {
                foreach (var id in only)
                    foreach (var d in _sim.Content.Units)
                        if (d.Id == id && (d.Faction == null || d.Faction == faction)) types.Add(d);
            }
            else
                foreach (var d in _sim.Content.Units)
                    if (d.Faction == null || d.Faction == faction) types.Add(d);
            // Boats stand on water, so they are left out (a ship's looks: --units or the harbour scripts).
            types.RemoveAll(d => d.IsBoat);
            int z = Math.Clamp(fz + (player == 0 ? -9 : 9), 0, WorldZ - 1);
            int perRow = Math.Min(types.Count, LineupRow);
            for (int k = 0; k < types.Count; k++)
            {
                // Rows of LineupRow, each further from the other player's than the last.
                int x = Math.Clamp(fx - perRow * 3 / 2 + 3 * (k % LineupRow), 0, WorldX - 1);
                int rz = Math.Clamp(z + (player == 0 ? -1 : 1) * LineupGap * (k / LineupRow), 0, WorldZ - 1);
                int id = _sim.SpawnUnit(player, types[k].Id, x, rz);
                if (id > 0)
                {
                    _spawned.Add((player, id));
                    _sim.Units.Stance[_sim.Units.IndexOf(id)] = UnitStance.Hold;
                }
                else GD.Print($"Lineup: no room for {faction.Id} {types[k].Id} at {x},{rz}");
            }
            GD.Print($"Lineup: {types.Count} {faction.Name} unit types in a row at z={z}");
        }
    }

    /// <summary>
    /// --mesh-test=PATH.glb@x,z[;...]: a low-poly model (linear vertex colours as glTF has them, flat shaded) stood on the ground at each
    /// column, two blocks tall, facing the camera's default view; a look trial for units drawn as meshes, not voxels.
    /// </summary>
    private void MeshTest(string spec)
    {
        float bs = ChunkMesher.BlockSize;
        foreach (var one in spec.Split(';'))
        {
            var parts = one.Split('@'); var xz = parts[1].Split(',');
            int x = int.Parse(xz[0]), z = int.Parse(xz[1]);
            var doc = new GltfDocument(); var state = new GltfState();
            if (doc.AppendFromFile(parts[0], state) != Error.Ok) { GD.Print($"Mesh test: cannot read {parts[0]}"); continue; }
            var root = doc.GenerateScene(state) as Node3D;
            if (root == null) continue;
            var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.85f };
            Aabb box = default; bool first = true;
            foreach (var mi in root.FindChildren("*", "MeshInstance3D", true, false))
            {
                var m = (MeshInstance3D)mi; m.MaterialOverride = mat;
                var b = m.GetAabb(); box = first ? b : box.Merge(b); first = false;
            }
            float scale = 2f * bs / box.Size.Y;
            // stood level with the first unit put down (the lineup's ground)
            int y = _spawned.Count > 0 ? _sim.Units.Y[_sim.Units.IndexOf(_spawned[0].Item2)] : 0;
            root.Scale = Vector3.One * scale;
            root.Position = new Vector3((x + 0.5f) * bs - (box.Position.X + box.Size.X / 2) * scale, y * bs - box.Position.Y * scale,
                (z + 0.5f) * bs - (box.Position.Z + box.Size.Z / 2) * scale);
            AddChild(root);
            GD.Print($"Mesh test: {parts[0]} at {x},{y},{z}");
        }
    }

    /// <summary>Mana each side of a --battle has.</summary>
    private const int BattleMana = 500;

    /// <summary>--goods: every town hall gets this much more of every good, and its player as much more mana (match setup, before the first tick).</summary>
    private void GiveGoods(int amount)
    {
        var given = new HashSet<int>();
        foreach (var b in _sim.Buildings.All)
            if (b.Def.Kind == Rts.Sim.Economy.BuildingKind.TownHall && given.Add(b.Owner)) _sim.Economy.Player(b.Owner).Mana += amount;
        foreach (var b in _sim.Buildings.All)
            if (b.Def.Kind == Rts.Sim.Economy.BuildingKind.TownHall)
                for (int g = 0; g < b.Stock.Length; g++) b.Stock[g] += amount;
    }

    /// <summary>
    /// --houses: up to this many finished houses of yours, on the free sites nearest your start point that
    /// are not south of it, where the town hall's door and the starting units are (every fifth column,
    /// nearest first, then north to south and west to east; match setup, before the first tick).
    /// </summary>
    /// <summary>
    /// --great-work: your faction's great work stands finished in the deep caves' chamber nearest your start, in a
    /// hall dug out for it (13 by 13, 14 high, paved with stone), so its clock is running from the first tick (see
    /// Rts.Sim.World.AscendancySystem). Nothing on a map with no deep caves.
    /// </summary>
    private void GiveGreatWork()
    {
        int player = PlayerControl.LocalPlayer;
        var faction = _sim.Economy.Faction(player);
        BuildingDef? def = null;
        foreach (var b in _content.Buildings)
            if (b.Kind == BuildingKind.GreatWork && b.Faction == faction) def = b;
        int sx = -1, sz = -1;
        foreach (var start in _sim.Map.Starts)
            if (start.Player == player) (sx, sz) = (start.X, start.Z);
        if (def == null || sx < 0) return;
        (int X, int Y, int Z) best = (-1, -1, -1);
        long bestD = long.MaxValue;
        foreach (var n in _sim.Map.Deeps)
        {
            long d = (long)(n.X - sx) * (n.X - sx) + (long)(n.Z - sz) * (n.Z - sz);
            if (_sim.Economy.DeepGround(n.Y) && n.Y > _sim.World.SizeY / 4 && d < bestD) (bestD, best) = (d, n);
        }
        if (best.X < 0) return;
        int floor = best.Y - 2, half = 6;
        var w = _sim.World;
        for (int x = best.X - half; x <= best.X + half; x++)
        for (int z = best.Z - half; z <= best.Z + half; z++)
        {
            w.Set(x, floor - 1, z, BlockType.Stone);
            for (int y = floor; y < floor + 14; y++) w.Set(x, y, z, BlockType.Air);
        }
        _sim.Economy.PlaceFinished(player, def, best.X - def.SizeX / 2, best.Z - def.SizeZ / 2, floor);
    }

    private void GiveHouses(int count)
    {
        int player = PlayerControl.LocalPlayer;
        var house = _sim.Content.Building("house");
        int sx = -1, sz = -1;
        foreach (var start in _sim.Map.Starts)
            if (start.Player == player) (sx, sz) = (start.X, start.Z);
        if (sx < 0) return;
        const int Reach = 30;
        var sites = new List<(int D, int X, int Z)>();
        for (int dz = -Reach; dz <= 0; dz += 5)
        for (int dx = -Reach; dx <= Reach; dx += 5)
            sites.Add((dx * dx + dz * dz, sz + dz - house.SizeZ / 2, sx + dx - house.SizeX / 2));
        sites.Sort();
        int placed = 0;
        foreach (var (_, z, x) in sites)
        {
            if (placed == count) break;
            if (_sim.Economy.PlaceFinished(player, house, x, z) != null) placed++;
        }
    }

    /// <summary>
    /// --raid: this many of player 1's sappers on the free columns just east of your house nearest your start,
    /// ordered (at the first tick) to knock it down.
    /// </summary>
    private void SpawnRaid(int count)
    {
        int player = PlayerControl.LocalPlayer, enemy = player == 1 ? 0 : 1;
        int sx = -1, sz = -1;
        foreach (var start in _sim.Map.Starts)
            if (start.Player == player) (sx, sz) = (start.X, start.Z);
        Rts.Sim.Economy.Building? house = null;
        long best = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || b.Def.Kind != Rts.Sim.Economy.BuildingKind.House) continue;
            long d = b.CentreDistance2(sx, sz);
            if (d < best) (house, best) = (b, d);
        }
        if (house == null)
        {
            GD.Print("Raid: you have no house to raid (add --houses)");
            return;
        }
        var ids = new List<int>();
        for (int k = 0; k < count * 8 && ids.Count < count; k++)
        {
            int id = _sim.SpawnUnit(enemy, "sapper", house.MaxX + 2 + k / 4, house.Z + k % 4);
            if (id > 0) ids.Add(id);
        }
        _sim.Schedule(0, new AttackBuildingCommand(enemy, ids.ToArray(), house.Id));
        GD.Print($"Raid: {ids.Count} sappers on your house at {house.X},{house.Z}");
    }

    /// <summary>
    /// --lights: this many finished torches in a ring around your town hall, and a campfire south of it
    /// (match setup, before the first tick).
    /// </summary>
    private void GiveLights(int count)
    {
        int player = PlayerControl.LocalPlayer;
        int sx = -1, sz = -1;
        foreach (var start in _sim.Map.Starts)
            if (start.Player == player) (sx, sz) = (start.X, start.Z);
        if (sx < 0) return;
        var torch = _sim.Content.Building("torch");
        _sim.Economy.PlaceFinished(player, _sim.Content.Building("campfire"), sx + 2, sz + 9);
        int placed = 0;
        for (int k = 0; k < count * 4 && placed < count; k++)
        {
            float a = Mathf.Tau * k / (count * 2) + 0.4f;
            int r = 7 + k % 3;
            if (_sim.Economy.PlaceFinished(player, torch, sx + Mathf.RoundToInt(Mathf.Cos(a) * r), sz + Mathf.RoundToInt(Mathf.Sin(a) * r)) != null) placed++;
        }
    }

    /// <summary>--xp: every unit of yours starts with this much experience (match setup, before the first tick).</summary>
    /// <summary>--blood: N columns stained in a square around (fx, fz), more toward the middle, and every unit bleeding.</summary>
    private void SpillBlood(int stains, int fx, int fz)
    {
        int side = (int)Math.Ceiling(Math.Sqrt(stains));
        for (int k = 0; k < stains; k++)
        {
            int x = Math.Clamp(fx - side / 2 + k % side, 0, WorldX - 1), z = Math.Clamp(fz - side / 2 + k / side, 0, WorldZ - 1);
            int top = _sim.World.SurfaceHeight(x, z);
            _sim.Blood.Spill(x, top, z, 20 + (k * 37 % 230), 0);
        }
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            u.Bleeding[i] = 1 << (int)BodyPart.Legs;
            u.BleedLeft[i * Body.Parts + (int)BodyPart.Legs] = 12; // about 12 seconds of bleeding, never a death
        }
    }

    private void GiveExperience(int xp)
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == PlayerControl.LocalPlayer) u.Xp[i] = Math.Min(xp, EvolutionSystem.MaxXp);
    }

    private BlockType TopBlock(int x, int z)
    {
        for (int y = WorldY - 1; y >= 0; y--)
            if (_sim.World.Get(x, y, z) is var t && t != BlockType.Air) return t;
        return BlockType.Air;
    }

    /// <summary>Camera focus from --focus: centre, start0, start1, cavern, swamp, lava, or X,Z in blocks.</summary>
    /// <summary>The block column of a place by name (as --focus takes), or of the camera's focus for "here"; for scripted runs.</summary>
    public Vector2 NamedFocus(string where)
    {
        if (where == "here") return new Vector2(Mathf.Floor(_rig.Position.X / ChunkMesher.BlockSize), Mathf.Floor(_rig.Position.Z / ChunkMesher.BlockSize));
        var (x, z) = FocusPoint(where);
        return new Vector2(x, z);
    }

    private (int X, int Z) FocusPoint(string focus)
    {
        var map = _sim.Map;
        if (focus.StartsWith("start") && int.TryParse(focus[5..], out var p) && p >= 0 && p < map.Starts.Count)
            return (map.Starts[p].X, map.Starts[p].Z);
        if (focus == "cavern" && map.Cavern is { } c) return (c.X, c.Z);
        if (focus.StartsWith("vault") && int.TryParse(focus[5..], out var v) && v >= 0 && v < map.Vaults.Count)
            return (map.Vaults[v].X, map.Vaults[v].Z);
        if (focus.StartsWith("haunt") && int.TryParse(focus[5..], out var h) && h >= 0 && h < _sim.Ruins.Haunts.Count)
            return (_sim.Ruins.Haunts[h].X, _sim.Ruins.Haunts[h].Z);
        if (focus == "dusk" && _sim.DuskTree.Exists) return (_sim.DuskTree.X, _sim.DuskTree.Z);
        if (focus is "swamp" or "lava")
        {
            // The middle of the swamp, or the first pool of lava.
            long sumX = 0, sumZ = 0, n = 0;
            for (int bz = 0; bz < WorldZ; bz++)
            for (int bx = 0; bx < WorldX; bx++)
            {
                bool hit = focus == "swamp" ? map.BiomeAt(bx, bz) == Rts.Sim.World.Biome.Swamp
                    : TopBlock(bx, bz) == BlockType.Lava;
                if (!hit) continue;
                if (focus == "lava") return (bx, bz);
                sumX += bx; sumZ += bz; n++;
            }
            if (n > 0) return ((int)(sumX / n), (int)(sumZ / n));
        }
        var parts = focus.Split(',');
        if (parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var z))
            return (Mathf.Clamp(x, 0, WorldX - 1), Mathf.Clamp(z, 0, WorldZ - 1));
        return (WorldX / 2, WorldZ / 2);
    }

    private static float ArgFloat(Dictionary<string, string> args, string key, float fallback) =>
        args.TryGetValue(key, out var v) && float.TryParse(v, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : fallback;

    private static Dictionary<string, string> ParseArgs()
    {
        var result = new Dictionary<string, string>();
        void Add(string arg)
        {
            var trimmed = arg.TrimStart('-');
            int eq = trimmed.IndexOf('=');
            if (eq > 0) result[trimmed[..eq]] = trimmed[(eq + 1)..];
            else result[trimmed] = "true";
        }
        // More arguments from the environment (space-separated; the command line wins), so a script that
        // starts the game can be run with, say, RTS_ARGS=--terrain=blocks.
        var extra = System.Environment.GetEnvironmentVariable("RTS_ARGS") ?? "";
        foreach (var arg in extra.Split(' ', StringSplitOptions.RemoveEmptyEntries)) Add(arg);
        foreach (var arg in OS.GetCmdlineUserArgs()) Add(arg);
        return result;
    }
}
