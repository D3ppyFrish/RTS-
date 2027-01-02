using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Rts.Sim.AI;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// A match as the start screen sets it up: the world seed, the player you play (and so your start), each
/// player's faction (<see cref="Factions"/>, by player; null, or a null entry, for the faction in data order), whether a computer plays the other side and how well (see <see cref="AiLevel"/>), whether there
/// is fog of war (see <see cref="FogOfWar"/>) and whether there are day, night and weather (see
/// <see cref="Rts.Sim.Conditions"/>), whether it is a test mode match (see <see cref="TestPanel"/>), and the map's width and
/// depth in blocks (<see cref="Size"/>: 0 keeps the size the game was started with), and whether you start with your
/// workers automatic and a Growth governor in your town hall (<see cref="Automation"/>, issue #325; see
/// <see cref="Rts.Sim.Automation.AutomationSystem.AutomatedStart"/>). <see cref="Players"/> is how many sides the map has
/// starts for (2, or more for a free-for-all against several computer rivals, issue #342), and <see cref="Levels"/> each
/// computer player's level, by player (null, or a missing entry, for <see cref="Level"/>). <see cref="Map"/> is a handmade
/// map's name in the maps folder (issue #389, see <see cref="Maps"/>), played in place of a generated one; null for a
/// generated map. <see cref="Tutorial"/> is a guided first match (issue #402, see <see cref="TutorialPanel"/>).
/// <see cref="Teams"/> is each player's team (see <see cref="Rts.Sim.AllianceSystem"/>), by player: those on one team are
/// allies; null for every side on its own.
/// </summary>
public sealed record MatchSetup(ulong Seed, int Player, bool Computer, bool Fog, AiLevel Level = AiLevel.Normal, bool DayNight = false,
    bool TestMode = false, bool Dominion = false, bool Awakening = false, IReadOnlyList<string?>? Factions = null, int Size = 0,
    bool Automation = false, int Players = 2, IReadOnlyList<AiLevel>? Levels = null, string? Map = null, bool Tutorial = false, bool Landfall = false,
    bool Survival = false, IReadOnlyList<string?>? Leaders = null, string? Mission = null, bool WorldEvents = false,
    string? Conquest = null, IReadOnlyList<int>? Teams = null)
{
    /// <summary>
    /// The match for a conquest battle (see <see cref="Rts.Sim.World.ConquestRun"/>, <see cref="ConquestPanel"/>): you are
    /// player 0, the west, playing the conquest's faction against the rivals the run dealt the region at their levels with
    /// their leaders, on the region's own land (<see cref="Rts.Sim.World.ConquestRun.BattleSeed"/>) with its own twist
    /// and the one the run dealt it; <see cref="Conquest"/> is the battle written as one word (<see cref="Rts.Sim.World.ConquestBattle.Encode"/>).
    /// </summary>
    public static MatchSetup ForConquest(Rts.Sim.World.ConquestRun run, Rts.Sim.Content.ConquestRegionDef r)
    {
        var factions = new List<string?> { run.Faction.Id };
        var levels = new List<AiLevel> { AiLevel.Normal };
        var leaders = new List<string?> { "" };
        var battle = run.Battle(r);
        var rivals = run.RivalsOf(r);
        foreach (var rival in rivals)
        {
            factions.Add(rival.Faction.Id);
            levels.Add(rival.Level);
            leaders.Add(rival.Leader?.Id);
        }
        return new MatchSetup(run.BattleSeed(r), 0, Computer: true, battle.Fog, rivals[0].Level, battle.DayNight, Dominion: battle.Dominion,
            Awakening: battle.Awakening, Factions: factions, Players: 1 + rivals.Count, Levels: levels, Leaders: leaders,
            WorldEvents: battle.WorldEvents, Conquest: battle.Encode());
    }

    /// <summary>
    /// The match for a story mission (see <see cref="Rts.Sim.World.CampaignSystem"/>): you are player 0, the west, playing the
    /// mission's faction, its computer rival (if any) in the east at its level with its leader, and its own fog of war, day and
    /// night, Landfall and Awakening.
    /// </summary>
    public static MatchSetup ForMission(Rts.Sim.Content.MissionDef m, ulong seed) =>
        new(seed, 0, Computer: m.Rival != null, m.Fog, m.RivalLevel, m.DayNight, Awakening: m.Awakening,
            Factions: new string?[] { m.Faction.Id, m.Rival?.Id }, Landfall: m.Landfall,
            Leaders: new string?[] { "", m.RivalLeader?.Id ?? "" }, Mission: m.Id);

    /// <summary>The level player <paramref name="p"/> plays at, if a computer plays it.</summary>
    /// <summary>Player <paramref name="p"/>'s team: its own number when there are no teams.</summary>
    public int TeamOf(int p) => Teams is { } teams && p >= 0 && p < teams.Count ? teams[p] : p;

    public AiLevel LevelOf(int p) => Levels is { } levels && p >= 0 && p < levels.Count ? levels[p] : Level;

    /// <summary>
    /// The leader of player <paramref name="p"/> if a computer plays it (see <see cref="AiPlayer.Leader"/>): a leader's id, ""
    /// for none, or <see cref="AiPlayer.AnyLeader"/> for one by chance (also when <see cref="Leaders"/> gives nothing).
    /// </summary>
    public string? LeaderOf(int p) => Leaders is { } leaders && p >= 0 && p < leaders.Count && leaders[p] is { } id ? id : AiPlayer.AnyLeader;
}

/// <summary>
/// The start screen: pick your faction and your rivals' (one to six of them, a free-for-all with more than one, issue
/// #342), each rival's faction and computer level (any faction for any side, so two can play the same one), the world seed,
/// whether computer players play the rivals and whether there is fog of war, then start the match. A generated map has a
/// start for each side: with two, player 0's in the west and player 1's in the east; with more, the even players along
/// the west coast and the odd ones along the east (see <see cref="Rts.Sim.World.RegionGenerator"/>). Picking your
/// faction puts you at that faction's usual start (player 0, the west, for the first faction in the data, player 1, the
/// east, for the second; see <see cref="Rts.Sim.Simulation.FactionOf"/>), and the rivals take the other starts in order,
/// keeping the factions picked for them. Shown when the game starts without command-line options (or with --menu), and
/// again from the end of a match. Its controls are named for scripted input: start_ plus the faction id (start_settlers,
/// start_orcs) for yours; start_rivalN_faction, start_rivalN_level and start_rivalN_remove for rival N (from 1), and
/// start_add_rival; start_seed, start_new_seed, start_size, start_computer, start_fog, start_daynight, start_dominion,
/// start_automation, start_test, start_button and start_quit; start_host, start_join_address, start_join and start_watch (issue #409) for multiplayer;
/// start_editor for the map editor (issue #389); save_continue_N for a saved game and replay_watch_N for a replay; start_tutorial for the tutorial (issue #402); start_achievements for the Achievements list (issue #407). The Map list (start_size) holds the generated sizes, then every saved
/// handmade map (see <see cref="ShowMaps"/>): picking one gives the match as many sides as the map has starts.
/// </summary>
public partial class StartScreen : CanvasLayer
{
    /// <summary>Factions with a usual start of their own: the first two in the data (player 0 in the west, player 1 in the east).</summary>
    private const int Starts = 2;

    /// <summary>The most rivals a match can have: a start for every player on the map (see <see cref="Rts.Sim.World.RegionGenerator.MaxStarts"/>).</summary>
    public const int MaxRivals = Rts.Sim.World.RegionGenerator.MaxStarts - 1;

    /// <summary>Raised when Start match is pressed, with the choices made.</summary>
    public event Action<MatchSetup>? StartPressed;

    /// <summary>Raised when a saved game's Continue is pressed, with its file (issue #379).</summary>
    public event Action<string>? ContinuePressed;

    private VBoxContainer _saves = null!;

    /// <summary>Raised when a replay's Watch is pressed, with its file.</summary>
    public event Action<string>? WatchPressed;
    /// <summary>Intro was pressed: the intro film again (see <see cref="IntroCinematic"/>).</summary>
    public event Action? IntroPressed;

    private VBoxContainer _replays = null!;
    private VBoxContainer _third = null!;

    /// <summary>Host match was pressed: play these choices with others over the network, each joining player taking a rival's side (issue #382).</summary>
    public event Action<MatchSetup>? HostPressed;

    /// <summary>Join was pressed, with the host's address as typed (an address or name, and :port if not the usual one) and the choices here.</summary>
    public event Action<string, MatchSetup>? JoinPressed;

    /// <summary>Watch was pressed (issue #409): watch the match hosted at the address as typed, as a spectator.</summary>
    public event Action<string, MatchSetup>? WatchNetPressed;

    private LineEdit _joinAddress = null!;

    /// <summary>Map editor was pressed, with the choices here (the map picked is opened, or one is generated from the seed).</summary>
    public event Action<MatchSetup>? EditorPressed;

    /// <summary>The saved handmade maps, after the generated sizes in the Map list, and the map the screen was set up with.</summary>
    private readonly List<(string Name, int Starts)> _maps = new();
    private string? _initialMap;

    /// <summary>A faction with another look was picked (see <see cref="UiStyle"/>): the screen is to be made again with these choices.</summary>
    public event Action<MatchSetup>? LookChanged;

    private readonly List<Button> _factionButtons = new();
    /// <summary>Each faction's card on the start screen (its button, with its name and description over it), in data order.</summary>
    private readonly List<Control> _factionCards = new();
    /// <summary>Each faction's name on its card, in data order, coloured for the side that has it.</summary>
    private readonly List<Label> _factionNames = new();
    /// <summary>Each faction's description on its card, in data order.</summary>
    private readonly List<Label> _factionDescriptions = new();
    private GridContainer _factionGrid = null!;
    private Label _where = null!;
    /// <summary>Your faction, as picked.</summary>
    private FactionDef _mine = null!;
    /// <summary>Each rival's faction and computer level, as picked, in the order they take the starts that are not yours.</summary>
    private readonly List<(FactionDef Faction, AiLevel Level, string Leader)> _rivals = new();
    /// <summary>Each rival's side, beside <see cref="_rivals"/>: <see cref="Alone"/>, <see cref="Ally"/> or <see cref="EnemyTeam"/>.</summary>
    private readonly List<int> _sides = new();
    private const int Alone = 0, Ally = 1, EnemyTeam = 2;
    private static readonly (string Name, string Tip)[] SideNames =
    {
        ("Enemy", "Against you and every other side"),
        ("Ally", "On your side: you share sight, call each other to arms, trade goods and win together"),
        ("Enemy team", "Allied with the other rivals on the enemy team, against you and your allies"),
    };
    private int SideOf(int k) => k < _sides.Count ? _sides[k] : Alone;
    private void SetSide(int k, int side)
    {
        while (_sides.Count <= k) _sides.Add(Alone);
        _sides[k] = side;
    }
    /// <summary>The rows of rivals (one per rival), and the Add rival button under them.</summary>
    private GridContainer _rivalRows = null!;
    private Button _addRival = null!;
    private Label _hint = null!;
    private Control _panel = null!;
    private LineEdit _seed = null!;
    private CheckButton _computer = null!;
    private CheckButton _fog = null!;
    private CheckButton _dayNight = null!;
    private CheckButton _test = null!;
    private CheckButton _dominion = null!;
    private CheckButton _awakening = null!;
    private CheckButton _landfall = null!;
    private CheckButton _worldEvents = null!;
    private CheckButton _survival = null!;
    private CheckButton _automation = null!;
    private OptionButton _size = null!;

    /// <summary>The map sizes on the start screen, in the order shown.</summary>
    private static readonly (int Size, string Name, string Tip)[] Sizes =
    {
        (Rts.Sim.World.RegionGenerator.DefaultSize, "Standard", "768 by 768 blocks: the usual map."),
        (Rts.Sim.World.RegionGenerator.LargeSize, "Large", "1024 by 1024 blocks: nearly twice the land, farther apart, and the land beyond the usual map's " +
            "is twice as thick with monster lairs, its far reaches a frontier of elder lairs and guarded gold. Takes longer to make and to cross."),
        (Rts.Sim.World.RegionGenerator.VastSize, "Vast (needs more memory)", "Needs more memory than the large map: about 4 GB at its peak. 1536 by 1536 blocks: four times the usual land, most of it a perilous frontier far from every town, " +
            "where elder lairs keep bigger packs and pay double, and motherlodes of gold and crystal lie under their keepers' eyes. " +
            "Takes much longer to make and to cross; best for 4 or more sides."),
    };

    /// <summary>The computer player's levels on the start screen, in the order shown.</summary>
    private static readonly (AiLevel Level, string Name, string Tip)[] Levels =
    {
        (AiLevel.Easy, "Easy", "Scouts, plays by the fog of war, trains counters to what it sees and pulls its wounded back to heal."),
        (AiLevel.Normal, "Normal", "As Easy, and focuses its fire, builds more, settles new ground, and as the Settlers walls its town hall."),
        (AiLevel.Hard, "Hard", "The best it can play with no more than you have: it knows only what it has seen and spends only what it gathers. A big town and an army kept ahead of yours. As the Orcs it attacks in big waves, as the Settlers from a walled town."),
        (AiLevel.Classic, "Classic", "The first computer player: it sees through the fog of war and fights simply."),
    };
    private Label _loading = null!;
    private int _player;
    private ContentDb _content = null!;

    /// <summary>The faction a player has unless one is picked for them: the factions in data order.</summary>
    private FactionDef UsualFaction(int player) => _content.Factions[player % _content.Factions.Count];

    /// <summary>How many sides the match has: you and your rivals.</summary>
    private int Players => _rivals.Count + 1;

    /// <summary>The player rival <paramref name="k"/> (from 0) plays: the starts that are not yours, in order.</summary>
    private int RivalPlayer(int k) => k < _player ? k : k + 1;

    /// <summary>The faction player <paramref name="p"/> has, as picked.</summary>
    private FactionDef FactionOf(int p) => p == _player ? _mine : _rivals[p < _player ? p : p - 1].Faction;

    /// <summary>Which coast player <paramref name="p"/> starts on (see <see cref="Rts.Sim.World.RegionGenerator"/>).</summary>
    private static string Coast(int p) => p % 2 == 0 ? "west" : "east";

    /// <summary>Where player <paramref name="p"/> starts: a coast on a generated map, a numbered start on a handmade one.</summary>
    private string Where(int p) => SelectedMap != null ? $"start {p + 1}" : Coast(p);

    /// <summary>The handmade map picked in the Map list (its name and starts), or null for a generated map.</summary>
    private (string Name, int Starts)? SelectedMap =>
        _size != null && _size.Selected >= Sizes.Length && _size.Selected - Sizes.Length < _maps.Count ? _maps[_size.Selected - Sizes.Length] : null;

    public void Init(ContentDb content, MatchSetup setup)
    {
        Layer = 10;
        int players = Math.Clamp(setup.Players, 2, MaxRivals + 1);
        _player = Math.Clamp(setup.Player, 0, Starts - 1);
        _content = content;
        _initialMap = setup.Map;
        FactionDef Picked(int p) =>
            setup.Factions is { } chosen && p < chosen.Count && chosen[p] is { } id && content.TryGetFaction(id, out var f) ? f : UsualFaction(p);
        _mine = Picked(_player);
        for (int p = 0; p < players; p++)
            if (p != _player)
            {
                _rivals.Add((Picked(p), setup.LevelOf(p), setup.LeaderOf(p) is { Length: > 0 } id ? id : AiPlayer.AnyLeader));
                int team = setup.TeamOf(p);
                _sides.Add(team == setup.TeamOf(_player) ? Ally : team != p || Enumerable.Range(0, players).Any(q => q != p && setup.TeamOf(q) == team) ? EnemyTeam : Alone);
            }
        UiStyle.UseFor(_mine);

        var look = UiStyle.Current;
        var backdrop = new Panel();
        backdrop.AddThemeStyleboxOverride("panel", UiStyle.Box(look.Fill.Darkened(0.45f), look.Fill.Darkened(0.45f)));
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.Theme = UiStyle.Theme;
        AddChild(backdrop);
        // In a window too small for it, the screen scrolls instead of running off the edge.
        var scroll = new ScrollContainer { Theme = UiStyle.Theme };
        scroll.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(scroll);
        // Options (issue #398): volume, graphics and camera, in the top right corner over the scrolling page.
        var optionsButton = Hud.MakeButton("Options");
        optionsButton.Name = "start_options";
        optionsButton.ToggleMode = false;
        optionsButton.Theme = UiStyle.Theme;
        optionsButton.TooltipText = "Sound volume, graphics and camera";
        Hud.Frame(optionsButton, Hud.PlainColour);
        optionsButton.Pressed += () => OptionsPanel.Toggle(this);
        // Achievements (issue #407) beside it: the list of every achievement, earned or still to earn.
        var achievementsButton = Hud.MakeButton("Achievements");
        achievementsButton.Name = "start_achievements";
        achievementsButton.ToggleMode = false;
        achievementsButton.TooltipText = $"Goals to earn across matches: {AchievementBook.Count(content.Achievements)} of {content.Achievements.Count} earned";
        Hud.Frame(achievementsButton, Hud.PlainColour);
        achievementsButton.Pressed += () => AchievementsPanel.Toggle(this, content.Achievements);
        // Encyclopedia (issue #412): every unit, building and tech, opened on the faction picked.
        var codexButton = Hud.MakeButton("Encyclopedia");
        codexButton.Name = "start_codex";
        codexButton.ToggleMode = false;
        codexButton.TooltipText = "Look up every unit, building and tech: what it costs, what it does and what it is good against";
        Hud.Frame(codexButton, Hud.PlainColour);
        codexButton.Pressed += () => EncyclopediaPanel.Toggle(this, content, _mine);
        // The intro film again, whenever it is wanted.
        var introButton = Hud.MakeButton("Intro");
        introButton.Name = "start_intro";
        introButton.ToggleMode = false;
        introButton.TooltipText = "Watch the intro film again";
        Hud.Frame(introButton, Hud.PlainColour);
        introButton.Pressed += () => IntroPressed?.Invoke();
        var corner = new HBoxContainer { Theme = UiStyle.Theme };
        corner.AddThemeConstantOverride("separation", 10);
        corner.AddChild(introButton);
        corner.AddChild(codexButton);
        corner.AddChild(achievementsButton);
        corner.AddChild(optionsButton);
        Hud.Place(corner, Control.LayoutPreset.TopRight, -40, 28);
        corner.GrowHorizontal = Control.GrowDirection.Begin;
        var center = new CenterContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        scroll.AddChild(center);

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(1f, 28));
        center.AddChild(panel);
        _panel = panel;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 14);
        panel.AddChild(column);

        var title = Hud.MakeLabel(IntroCinematic.GameTitle, 56);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);

        column.AddChild(Hud.MakeLabel("Play as", 16));
        _factionGrid = new GridContainer();
        _factionGrid.AddThemeConstantOverride("h_separation", Gap);
        _factionGrid.AddThemeConstantOverride("v_separation", Gap);
        column.AddChild(_factionGrid);
        foreach (var faction in content.Factions)
        {
            if (faction.Preview) continue; // still being made (the Gravebound): offered once it is (see FactionDef.Preview)
            var card = FactionCard(faction, out var b);
            _factionGrid.AddChild(card);
            _factionCards.Add(card);
            _factionButtons.Add(b);
        }
        _where = Hud.MakeLabel("", 13);
        _where.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_where);

        // Against, with Add rival beside it, then the rivals two to a line.
        var against = new HBoxContainer();
        against.AddThemeConstantOverride("separation", 16);
        column.AddChild(against);
        var againstLabel = Hud.MakeLabel("Against", 16);
        againstLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        against.AddChild(againstLabel);
        _rivalRows = new GridContainer { Columns = 2 };
        _rivalRows.AddThemeConstantOverride("h_separation", 40);
        _rivalRows.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(_rivalRows);
        _addRival = Hud.MakeButton("Add rival");
        _addRival.Name = "start_add_rival";
        _addRival.ToggleMode = false;
        _addRival.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _addRival.TooltipText = $"Another computer rival, for a free-for-all: every side against every other (up to {MaxRivals} rivals)";
        Hud.Frame(_addRival, Hud.PlainColour);
        _addRival.Pressed += AddRival;
        against.AddChild(_addRival);

        // The match's options in two columns side by side, so the screen fits a 900 pixel high window.
        var optionColumns = new HBoxContainer();
        optionColumns.AddThemeConstantOverride("separation", 64);
        column.AddChild(optionColumns);
        var options = new VBoxContainer();
        options.AddThemeConstantOverride("separation", 12);
        optionColumns.AddChild(options);
        var rules = new VBoxContainer();
        rules.AddThemeConstantOverride("separation", 12);
        optionColumns.AddChild(rules);
        // Saved games (issue #379) in a third column beside them, filled in by ShowSaves; hidden while there are none.
        // Under them the replays of finished matches, filled in by ShowReplays; the column shows while either has any.
        _third = new VBoxContainer { Name = "saves_and_replays", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _third.AddThemeConstantOverride("separation", 20);
        optionColumns.AddChild(_third);
        _saves = new VBoxContainer { Name = "saved_games", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _saves.AddThemeConstantOverride("separation", 8);
        _third.AddChild(_saves);
        _replays = new VBoxContainer { Name = "replays", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _replays.AddThemeConstantOverride("separation", 8);
        _third.AddChild(_replays);

        var seedRow = new HBoxContainer();
        seedRow.AddThemeConstantOverride("separation", 10);
        options.AddChild(seedRow);
        var seedLabel = Hud.MakeLabel("World seed", 16);
        seedLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        seedRow.AddChild(seedLabel);
        _seed = new LineEdit
        {
            Name = "start_seed",
            Text = setup.Seed.ToString(CultureInfo.InvariantCulture),
            MaxLength = 18,
            CustomMinimumSize = new Vector2(180, 0),
            TooltipText = "The same seed makes the same world",
        };
        _seed.AddThemeFontSizeOverride("font_size", 16);
        _seed.TextChanged += KeepDigits;
        _seed.TextSubmitted += _ => PressStart();
        seedRow.AddChild(_seed);
        var newSeed = Hud.MakeButton("New seed");
        newSeed.Name = "start_new_seed";
        newSeed.ToggleMode = false;
        Hud.Frame(newSeed, Hud.PlainColour);
        newSeed.Pressed += () => _seed.Text = RandomSeed().ToString(CultureInfo.InvariantCulture);
        seedRow.AddChild(newSeed);

        var sizeRow = new HBoxContainer();
        sizeRow.AddThemeConstantOverride("separation", 10);
        sizeRow.AddChild(Hud.MakeLabel("Map", 16));
        _size = new OptionButton { Name = "start_size", FocusMode = Control.FocusModeEnum.None };
        _size.AddThemeFontSizeOverride("font_size", 16);
        for (int k = 0; k < Sizes.Length; k++)
        {
            _size.AddItem(Sizes[k].Name, k);
            _size.SetItemTooltip(k, Sizes[k].Tip);
        }
        _size.Select(Math.Max(0, Array.FindIndex(Sizes, z => z.Size == setup.Size)));
        _size.ItemSelected += _ => FitRivalsToMap();
        sizeRow.AddChild(_size);
        var editor = Hud.MakeButton("Map editor");
        editor.Name = "start_editor";
        editor.ToggleMode = false;
        editor.TooltipText = "Make or change a handmade map: shape the ground, paint biomes, flood lakes, plant woods and set " +
                             "each side's start. Opens the map picked here, or one generated from the seed.";
        Hud.Frame(editor, Hud.PlainColour);
        editor.Pressed += () => EditorPressed?.Invoke(CurrentSetup());
        sizeRow.AddChild(editor);
        options.AddChild(sizeRow);

        _computer = new CheckButton
        {
            Name = "start_computer",
            Text = "Computer opponent",
            ButtonPressed = setup.Computer,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Computer players play your rivals, each at the level picked for it. Off: they stay where they start and do nothing.",
        };
        _computer.AddThemeFontSizeOverride("font_size", 16);
        options.AddChild(_computer);
        _computer.Toggled += _ => ShowRivals();


        _fog = new CheckButton
        {
            Name = "start_fog",
            Text = "Fog of war",
            ButtonPressed = setup.Fog,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "You see only what your units and buildings can see: ground you have not explored is dark, " +
                          "and ground you have seen shows as it was when you last saw it. Off: you see the whole map.",
        };
        _fog.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_fog);

        _dayNight = new CheckButton
        {
            Name = "start_daynight",
            Text = "Day, night and weather",
            ButtonPressed = setup.DayNight,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Night, rain, storms and fog shorten how far units see, and archers and mages miss more. " +
                          "Lanterns, torches and campfires light the ground so it is seen and shot at as by day. " +
                          "Off: it is always a clear day.",
        };
        _dayNight.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_dayNight);

        _dominion = new CheckButton
        {
            Name = "start_dominion",
            Text = "Win by holding the ancient sites",
            ButtonPressed = setup.Dominion,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "The old ruins are ancient sites. Soldiers standing alone in one for 15 seconds take it, and it stays yours " +
                          "until a rival takes it. Hold more than half of them for 3 minutes and you win. " +
                          "Off: only knocking down every rival town hall wins.",
        };
        _dominion.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_dominion);

        _awakening = new CheckButton
        {
            Name = "start_awakening",
            Text = "The dark power wakes",
            ButtonPressed = setup.Awakening,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Something sleeps under the Heartscar, at the heart of the land. It wakes 45 minutes in, sooner if you dig " +
                          "near it, and grows twice more: corrupted ground spreads from it, and broods of corrupted beasts claw up " +
                          "and come for every town hall. Off: it sleeps all match.",
        };
        _awakening.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_awakening);

        _landfall = new CheckButton
        {
            Name = "start_landfall",
            Text = "Landfall: arrive by ship",
            ButtonPressed = setup.Landfall,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Every side sails in from the sea: its first people come ashore from ships off its coast, and its town hall " +
                          "starts as a camp its workers have to build, holding the starting goods until it is up. Clan Kage, natives of " +
                          "this land, start with their town hall up. Off: everyone starts with a town hall.",
        };
        _landfall.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_landfall);

        _worldEvents = new CheckButton
        {
            Name = "start_world_events",
            Text = "World events",
            ButtonPressed = setup.WorldEvents,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Now and then something happens to the whole land, announced ahead so every side can get ready: a great " +
                          "star falls with gold and crystal in its crater, a herd of elk crosses the map, a blood moon rouses the " +
                          "monsters (and doubles the spoils of their lairs), or a travelling fair sets up between the towns. " +
                          "Off: none of them come.",
        };
        _worldEvents.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_worldEvents);

        _survival = new CheckButton
        {
            Name = "start_survival",
            Text = "Survival: hold out against the horde",
            ButtonPressed = setup.Survival,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "You alone, with no rivals: waves of the wild's monsters and raiders come for your town hall, bigger each " +
                          "time, with a boss every fifth wave. You are told of each wave 40 seconds before it comes and where from, " +
                          "and each one beaten leaves goods and a quiet spell to rebuild. It goes on until your town falls; your score " +
                          "is the waves beaten and the monsters killed. Every run is its own: each wave beaten deals you three boons to " +
                          "take one from (rare ones after a boss), and from the third wave each wave comes with a twist. " +
                          "Off: the usual match against your rivals.\n\nYour best runs:\n" + SurvivalBook.Describe(),
        };
        _survival.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_survival);

        _automation = new CheckButton
        {
            Name = "start_automation",
            Text = "Automatic workers and governor",
            ButtonPressed = setup.Automation,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "Your workers start automatic, finding work for themselves, and so does every worker you train; " +
                          "your town hall starts with a governor on Growth, building houses and farms and training workers. " +
                          "Turn either off at any time in the match. Off: your workers wait for orders and nobody governs.",
        };
        _automation.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_automation);

        _test = new CheckButton
        {
            Name = "start_test",
            Text = "Test mode",
            ButtonPressed = setup.TestMode,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "For trying things out: a test panel to put any unit, building, tree, block, lair or blood where you click, " +
                          "cheats, weather and time of day, single ticks, and saving and loading scenarios. F1 hides the panel.",
        };
        _test.AddThemeFontSizeOverride("font_size", 16);
        rules.AddChild(_test);

        var start = Hud.MakeButton("Start match");
        start.Name = "start_button";
        start.ToggleMode = false;
        start.AddThemeFontSizeOverride("font_size", 22);
        start.CustomMinimumSize = new Vector2(260, 52);
        start.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        Hud.Frame(start, Hud.AccentColour);
        start.Pressed += PressStart;
        // The tutorial (issue #402) beside it: a guided first match against one easy rival, whatever else is ticked.
        var startRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        startRow.AddThemeConstantOverride("separation", 16);
        startRow.AddChild(start);
        column.AddChild(startRow);
        var tutorial = Hud.MakeButton("Tutorial");
        tutorial.Name = "start_tutorial";
        tutorial.ToggleMode = false;
        tutorial.AddThemeFontSizeOverride("font_size", 18);
        tutorial.CustomMinimumSize = new Vector2(150, 52);
        tutorial.TooltipText = "New to the game? A guided match with your faction against one easy computer rival, fog of war on: " +
                               "a panel shows one step at a time, from moving the camera to winning, and ticks each off as you do it.";
        Hud.Frame(tutorial, Hud.PlainColour);
        tutorial.Pressed += () => StartPressed?.Invoke(TutorialSetup());
        startRow.AddChild(tutorial);
        // The campaign: story missions played in order, each won opening the next.
        var campaign = Hud.MakeButton("Campaign");
        campaign.Name = "start_campaign";
        campaign.ToggleMode = false;
        campaign.AddThemeFontSizeOverride("font_size", 18);
        campaign.CustomMinimumSize = new Vector2(150, 52);
        campaign.TooltipText = "Two campaigns of story missions played in order, each with its own objectives and a twist: The Ashmane War, " +
                               "the settlers' landfall on the wild coast and their war with Korrak Ashmane; and The Hollow Crown, the Gravebound " +
                               "rising from the barrows to crown a dead king. Each mission won opens the next.";
        Hud.Frame(campaign, Hud.PlainColour);
        campaign.Pressed += () => CampaignPanel.Toggle(this, _content.Missions, m => StartPressed?.Invoke(MatchSetup.ForMission(m, CurrentSetup().Seed)));
        startRow.AddChild(campaign);
        // The conquest: a map of regions taken one battle at a time, rewards and veterans carried from one to the next.
        var conquest = Hud.MakeButton("Conquest");
        conquest.Name = "start_conquest";
        conquest.ToggleMode = false;
        conquest.AddThemeFontSizeOverride("font_size", 18);
        conquest.CustomMinimumSize = new Vector2(150, 52);
        conquest.TooltipText = "Conquer the Sundered Realm one region at a time: every region its own land, rival and twist. " +
                               "Each region taken gives a lasting reward of your choice, and your heroes and best veterans march on to the next battle.";
        Hud.Frame(conquest, Hud.PlainColour);
        conquest.Pressed += () => ConquestPanel.Toggle(this, _content, chosen => StartPressed?.Invoke(chosen));
        startRow.AddChild(conquest);

        // Multiplayer (issue #382): host these choices for others to join, or join someone else's match.
        var net = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        net.AddThemeConstantOverride("separation", 10);
        net.AddChild(Hud.MakeLabel("Multiplayer", 16));
        var host = Hud.MakeButton("Host match");
        host.Name = "start_host";
        host.ToggleMode = false;
        host.TooltipText = "Play this match with others over the network: each player who joins takes a rival's side, " +
                           "and computer players keep the rest. On a handmade map, your map is sent to each of them. Your port is " + Rts.Sim.Net.TcpHost.DefaultPort + ".";
        Hud.Frame(host, Hud.PlainColour);
        // On a handmade map too (issue #429): the host sends the map to everyone who joins.
        host.Pressed += () => HostPressed?.Invoke(CurrentSetup() with { TestMode = false });
        net.AddChild(host);
        _joinAddress = new LineEdit
        {
            Name = "start_join_address",
            Text = "127.0.0.1",
            PlaceholderText = "host address",
            CustomMinimumSize = new Vector2(190, 0),
            TooltipText = "The address of the PC hosting the match, with :port if it is not " + Rts.Sim.Net.TcpHost.DefaultPort + ".",
        };
        _joinAddress.AddThemeFontSizeOverride("font_size", 16);
        _joinAddress.TextSubmitted += address => JoinPressed?.Invoke(address.Trim(), CurrentSetup());
        net.AddChild(_joinAddress);
        var join = Hud.MakeButton("Join");
        join.Name = "start_join";
        join.ToggleMode = false;
        join.TooltipText = "Join the match hosted at that address. The host picks the map, the sides and the rules.";
        Hud.Frame(join, Hud.PlainColour);
        join.Pressed += () => JoinPressed?.Invoke(_joinAddress.Text.Trim(), CurrentSetup());
        net.AddChild(join);
        var watchNet = Hud.MakeButton("Watch");
        watchNet.Name = "start_watch";
        watchNet.ToggleMode = false;
        watchNet.TooltipText = "Watch the match hosted at that address without playing: the whole map, every side, " +
                               "in the lobby or once it has started.";
        Hud.Frame(watchNet, Hud.PlainColour);
        watchNet.Pressed += () => WatchNetPressed?.Invoke(_joinAddress.Text.Trim(), CurrentSetup());
        net.AddChild(watchNet);
        column.AddChild(net);

        _hint = Hud.MakeLabel("", 14);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_hint);

        var quit = Hud.MakeButton("Quit");
        quit.Name = "start_quit";
        quit.ToggleMode = false;
        quit.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        quit.CustomMinimumSize = new Vector2(120, 0);
        Hud.Frame(quit, Hud.PlainColour);
        quit.Pressed += () => GetTree().Quit();
        column.AddChild(quit);

        _loading = Hud.MakeLabel("", 26);
        _loading.Visible = false;
        center.AddChild(_loading);
        AddChild(corner);

        ShowRivals();
        Relayout();
        GetViewport().SizeChanged += Relayout;
        // Back from a conquest battle: straight to the conquest map.
        if (ConquestPanel.ReopenOnMenu)
        {
            ConquestPanel.ReopenOnMenu = false;
            Callable.From(() => ConquestPanel.Toggle(this, _content, chosen => StartPressed?.Invoke(chosen))).CallDeferred();
        }
    }

    public override void _ExitTree()
    {
        if (_factionGrid != null) GetViewport().SizeChanged -= Relayout;
    }

    /// <summary>Space between the faction cards.</summary>
    private const int Gap = 14;

    /// <summary>The widest the rows of factions get, in a big window.</summary>
    private const int MaxRowWidth = 1540;

    /// <summary>
    /// Sizes the faction cards to the window: the factions in up to 4 columns (two rows of them when there are more
    /// than 4), each card as tall as its description needs. Done again when the window is resized.
    /// </summary>
    private void Relayout()
    {
        int count = Math.Max(1, _factionCards.Count);
        int columns = count <= 4 ? count : (count + 1) / 2;
        // The panel's own margins (28 a side) and a little room round it.
        int window = (int)GetViewport().GetVisibleRect().Size.X - 2 * 28 - 2 * 16;
        int row = Math.Clamp(window, 600, MaxRowWidth);
        _factionGrid.Columns = columns;
        int cardWidth = (row - Gap * (columns - 1)) / columns;
        foreach (var card in _factionCards) card.CustomMinimumSize = new Vector2(cardWidth, 0);
    }

    /// <summary>Hides the choices and says the world is being made (shown for a frame or two before the match starts).</summary>
    public void ShowLoading(ulong seed)
    {
        _panel.Visible = false;
        _loading.Text = $"Making world {seed}…";
        _loading.Visible = true;
    }

    /// <summary>Most saved games listed, newest first.</summary>
    public const int MaxSavesShown = 5;

    /// <summary>
    /// Lists the saved games (newest first), each with a Continue button that raises <see cref="ContinuePressed"/>
    /// (issue #379); the list is hidden when there are none.
    /// </summary>
    public void ShowSaves(IReadOnlyList<Replays.SavedGame> saves)
    {
        foreach (var child in _saves.GetChildren()) child.QueueFree();
        _saves.Visible = saves.Count > 0;
        _third.Visible = _saves.Visible || _replays.Visible;
        if (saves.Count == 0) return;
        var heading = Hud.MakeLabel("Saved games", 16);
        _saves.AddChild(heading);
        for (int i = 0; i < saves.Count && i < MaxSavesShown; i++)
        {
            var save = saves[i];
            var row = new HBoxContainer { Name = $"save_{i}" };
            row.AddThemeConstantOverride("separation", 12);
            var go = Hud.MakeButton("Continue");
            go.Name = $"save_continue_{i}";
            go.ToggleMode = false;
            go.CustomMinimumSize = new Vector2(120, 0);
            Hud.Frame(go, Hud.AccentColour);
            go.TooltipText = save.Path;
            go.Pressed += () => ContinuePressed?.Invoke(save.Path);
            row.AddChild(go);
            string when = save.Written.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
            var text = Hud.MakeLabel($"{(save.Autosave ? "Autosave: " : "")}{save.Comment}   ·   {when}", 14);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            text.CustomMinimumSize = new Vector2(360, 0);
            row.AddChild(text);
            _saves.AddChild(row);
        }
    }

    /// <summary>Most replays listed, newest first.</summary>
    public const int MaxReplaysShown = 4;

    /// <summary>
    /// Lists the replays of finished matches (newest first), each with a Watch button that raises <see cref="WatchPressed"/>;
    /// the list is hidden when there are none.
    /// </summary>
    public void ShowReplays(IReadOnlyList<Replays.SavedGame> replays)
    {
        foreach (var child in _replays.GetChildren()) child.QueueFree();
        _replays.Visible = replays.Count > 0;
        _third.Visible = _saves.Visible || _replays.Visible;
        if (replays.Count == 0) return;
        _replays.AddChild(Hud.MakeLabel("Replays", 16));
        for (int i = 0; i < replays.Count && i < MaxReplaysShown; i++)
        {
            var replay = replays[i];
            var row = new HBoxContainer { Name = $"replay_{i}" };
            row.AddThemeConstantOverride("separation", 12);
            var go = Hud.MakeButton("Watch");
            go.Name = $"replay_watch_{i}";
            go.ToggleMode = false;
            go.CustomMinimumSize = new Vector2(120, 0);
            Hud.Frame(go, Hud.PlainColour);
            go.TooltipText = replay.Path;
            go.Pressed += () => WatchPressed?.Invoke(replay.Path);
            row.AddChild(go);
            string when = replay.Written.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
            var text = Hud.MakeLabel($"{replay.Comment}   ·   {when}", 14);
            text.VerticalAlignment = VerticalAlignment.Center;
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            text.CustomMinimumSize = new Vector2(360, 0);
            row.AddChild(text);
            _replays.AddChild(row);
        }
    }

    /// <summary>Says <paramref name="text"/> under Start match (a saved game that could not be read, say).</summary>
    public void Say(string text) => _hint.Text = text;

    /// <summary>Shows the choices again after a loading message, saying <paramref name="text"/> (a replay that could not be watched, say).</summary>
    public void ShowFailed(string text)
    {
        _loading.Visible = false;
        _panel.Visible = true;
        Say(text);
    }

    /// <summary>Hides the choices and shows <paramref name="text"/> instead (a saved game being played back, say).</summary>
    public void ShowLoadingText(string text)
    {
        _panel.Visible = false;
        _loading.Text = text;
        _loading.Visible = true;
    }

    /// <summary>The choices as they stand, for scripted tests.</summary>
    public string Describe() =>
        $"player={_player} faction={_mine.Id} rival={_rivals[0].Faction.Id} rivals={_rivals.Count} sides={Sides()} teams={(Teams() is { } t ? string.Join(",", t) : "none")} seed={(_seed.Text.Length > 0 ? _seed.Text : "random")} size={SelectedSize} computer={(_computer.ButtonPressed ? 1 : 0)} " +
        $"level={_rivals[0].Level.ToString().ToLowerInvariant()} leader={_rivals[0].Leader} leaders={_content.Leaders.Count} fog={(_fog.ButtonPressed ? 1 : 0)} test={(_test.ButtonPressed ? 1 : 0)} dominion={(_dominion.ButtonPressed ? 1 : 0)} awakening={(_awakening.ButtonPressed ? 1 : 0)} landfall={(_landfall.ButtonPressed ? 1 : 0)} events={(_worldEvents.ButtonPressed ? 1 : 0)} survival={(_survival.ButtonPressed ? 1 : 0)} automation={(_automation.ButtonPressed ? 1 : 0)} " +
        $"cards_fit={(CardsFit() ? 1 : 0)} map={SelectedMap?.Name ?? "generated"} achievements={AchievementBook.Count(_content.Achievements)}/{_content.Achievements.Count} " +
        $"achievements_open={(AchievementsPanel.IsOpen ? 1 : 0)} {CampaignPanel.Describe(_content.Missions)} {ConquestPanel.Describe(_content)} {EncyclopediaPanel.Describe()}";

    /// <summary>Whether every faction card is inside the window's width and every description inside its card.</summary>
    private bool CardsFit()
    {
        float window = GetViewport().GetVisibleRect().Size.X;
        for (int k = 0; k < _factionCards.Count; k++)
        {
            var card = _factionCards[k].GetGlobalRect();
            var text = _factionDescriptions[k];
            if (card.Position.X < 0 || card.End.X > window) return false;
            if (text.GetGlobalRect().Position.Y + text.GetLineCount() * text.GetLineHeight() > card.End.Y) return false;
        }
        return true;
    }

    /// <summary>Every side, by player, for scripted tests: its faction, and you or its level (orcs:you,settlers:hard).</summary>
    private string Sides()
    {
        var sides = new string[Players];
        for (int p = 0; p < Players; p++)
            sides[p] = FactionOf(p).Id + ":" + (p == _player ? "you" : _rivals[p < _player ? p : p - 1].Level.ToString().ToLowerInvariant());
        return string.Join(",", sides);
    }

    private int SelectedSize => _size.Selected >= 0 && _size.Selected < Sizes.Length ? Sizes[_size.Selected].Size : Rts.Sim.World.RegionGenerator.DefaultSize;

    /// <summary>A seed for a new match: short enough to read out and type in.</summary>
    public static ulong RandomSeed() => (ulong)Random.Shared.Next(1, 100000);

    private void PressStart()
    {
        if (SelectedMap is { } map && map.Starts != Players)
        {
            Say($"{map.Name} has {map.Starts} starts: the match needs {map.Starts - 1} rivals.");
            return;
        }
        StartPressed?.Invoke(CurrentSetup());
    }

    /// <summary>
    /// Adds the saved handmade maps to the Map list, after the generated sizes, as "name (N sides)"; the map the
    /// screen was set up with is picked if it is among them.
    /// </summary>
    public void ShowMaps(IReadOnlyList<(string Name, int Starts)> maps)
    {
        _maps.Clear();
        while (_size.ItemCount > Sizes.Length) _size.RemoveItem(_size.ItemCount - 1);
        foreach (var m in maps)
        {
            if (m.Starts < 2) continue; // not playable yet
            _maps.Add(m);
            int k = _size.ItemCount;
            _size.AddItem($"{m.Name} ({m.Starts} sides)", k);
            _size.SetItemTooltip(k, $"The handmade map {m.Name}, with a start for each of {m.Starts} sides");
            if (m.Name == _initialMap) _size.Select(k);
        }
        FitRivalsToMap();
    }

    /// <summary>On a handmade map, as many rivals as it has starts for (less you), keeping those picked; then shows them.</summary>
    private void FitRivalsToMap()
    {
        if (SelectedMap is { } map)
        {
            _player = Math.Min(_player, map.Starts - 1);
            while (_rivals.Count > map.Starts - 1) _rivals.RemoveAt(_rivals.Count - 1);
            while (_rivals.Count < map.Starts - 1) _rivals.Add((UsualFaction(RivalPlayer(_rivals.Count)), _rivals[0].Level, AiPlayer.AnyLeader));
        }
        ShowRivals();
    }

    /// <summary>The match the choices set up (a random seed if the seed box is empty).</summary>
    private MatchSetup CurrentSetup()
    {
        ulong seed = ulong.TryParse(_seed.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : RandomSeed();
        var levels = new AiLevel[Players];
        var leaders = new string?[Players];
        for (int p = 0; p < Players; p++) levels[p] = p == _player ? _rivals[0].Level : _rivals[p < _player ? p : p - 1].Level;
        for (int p = 0; p < Players; p++) leaders[p] = p == _player ? null : _rivals[p < _player ? p : p - 1].Leader;
        return new MatchSetup(seed, _player, _computer.ButtonPressed, _fog.ButtonPressed, _rivals[0].Level, _dayNight.ButtonPressed, _test.ButtonPressed,
            _dominion.ButtonPressed, _awakening.ButtonPressed, Factions(), SelectedSize, _automation.ButtonPressed, Players, levels, SelectedMap?.Name, Landfall: _landfall.ButtonPressed,
            Survival: _survival.ButtonPressed, Leaders: leaders, WorldEvents: _worldEvents.ButtonPressed, Teams: Teams());
    }

    /// <summary>
    /// Each player's team from the rivals' sides: allies on yours (your number), the enemy team on the first of its
    /// rivals' numbers, the rest each alone; null when no rival is on a team, or none is left to fight.
    /// </summary>
    private int[]? Teams()
    {
        if (_rivals.Count < 2) return null;
        var teams = new int[Players];
        int enemyTeam = -1;
        bool any = false, foe = false;
        for (int p = 0; p < Players; p++)
        {
            teams[p] = p;
            if (p == _player) continue;
            int side = SideOf(p < _player ? p : p - 1);
            if (side == Ally) { teams[p] = _player; any = true; continue; }
            foe = true;
            if (side == EnemyTeam)
            {
                if (enemyTeam < 0) enemyTeam = p;
                teams[p] = enemyTeam;
                any = true;
            }
        }
        return any && foe ? teams : null;
    }

    /// <summary>
    /// The tutorial's match (issue #402): your faction against the first rival's, on Easy, on a standard generated map with
    /// fog of war and nothing else ticked, from the seed in the box.
    /// </summary>
    private MatchSetup TutorialSetup()
    {
        var setup = CurrentSetup();
        int me = Math.Min(_player, Starts - 1);
        var factions = new string?[Starts];
        factions[me] = _mine.Id;
        factions[1 - me] = _rivals[0].Faction.Id;
        return new MatchSetup(setup.Seed, me, Computer: true, Fog: true, AiLevel.Easy, Factions: factions, Tutorial: true);
    }

    /// <summary>Each player's faction as picked, for the match; null when every side has its usual one.</summary>
    private string?[]? Factions()
    {
        var ids = new string?[Players];
        bool usual = true;
        for (int p = 0; p < Players; p++)
        {
            ids[p] = FactionOf(p).Id;
            usual &= FactionOf(p) == UsualFaction(p);
        }
        return usual ? null : ids;
    }

    /// <summary>
    /// A faction to play, as a card: its button (<paramref name="b"/>) with the faction's name and description over
    /// it, the card as tall as the wrapped description needs (see <see cref="Relayout"/> for its width). Picking it
    /// puts you at its usual start, if it has one (the other side moves to the other start), and the menus take its look.
    /// </summary>
    private Control FactionCard(FactionDef faction, out Button b)
    {
        var card = new MarginContainer { Name = "card_" + faction.Id, MouseFilter = Control.MouseFilterEnum.Ignore };
        b = new Button
        {
            Name = "start_" + faction.Id,
            ToggleMode = true,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0, 96),
            TooltipText = $"Play the {faction.Name}",
        };
        card.AddChild(b);
        b.Pressed += () =>
        {
            // The first rival keeps its faction, unless it is the one you take: then it takes yours (pick it again
            // under Against for a mirror match). The rivals keep their order, taking the starts that are not yours.
            var first = _rivals[0];
            if (first.Faction == faction && _mine != faction) _rivals[0] = (_mine, first.Level, first.Leader);
            if (faction.Index < Starts) _player = faction.Index;
            _mine = faction;
            ShowRivals();
            if (UiStyle.For(faction) != UiStyle.Current) LookChanged?.Invoke(CurrentSetup());
        };

        // The name and description lie over the button (clicks go through them to it) with a margin round them.
        var pad = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" })
            pad.AddThemeConstantOverride(side, 12);
        card.AddChild(pad);
        var inner = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        inner.AddThemeConstantOverride("separation", 4);
        pad.AddChild(inner);
        var name = Hud.MakeLabel(faction.Name, 24);
        name.ThemeTypeVariation = UiStyle.Heading;
        name.MouseFilter = Control.MouseFilterEnum.Ignore;
        inner.AddChild(name);
        _factionNames.Add(name);
        var description = Hud.MakeLabel(faction.Description, 14);
        description.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        description.MouseFilter = Control.MouseFilterEnum.Ignore;
        inner.AddChild(description);
        _factionDescriptions.Add(description);
        return card;
    }

    /// <summary>Adds a rival (up to <see cref="MaxRivals"/>): the faction in data order for its start, at the first rival's level.</summary>
    private void AddRival()
    {
        if (_rivals.Count >= MaxRivals) return;
        int p = RivalPlayer(_rivals.Count);
        _rivals.Add((UsualFaction(p), _rivals[0].Level, AiPlayer.AnyLeader));
        ShowRivals();
    }

    /// <summary>
    /// Makes the rivals again, two to a line (each its colour and number, faction, computer level, coast and a
    /// Remove button while there is more than one), then <see cref="ShowWhere"/>.
    /// </summary>
    private void ShowRivals()
    {
        foreach (var child in _rivalRows.GetChildren()) { _rivalRows.RemoveChild(child); child.QueueFree(); }
        while (_sides.Count > _rivals.Count) _sides.RemoveAt(_sides.Count - 1);
        for (int k = 0; k < _rivals.Count; k++) _rivalRows.AddChild(RivalRow(k));
        _addRival.Disabled = _rivals.Count >= MaxRivals || SelectedMap is { } map && _rivals.Count >= map.Starts - 1;
        ShowWhere();
    }

    /// <summary>Shows your faction's card picked in your colour, where you start, and how the match is won.</summary>
    private void ShowWhere()
    {
        for (int k = 0; k < _factionButtons.Count; k++)
        {
            var b = _factionButtons[k];
            var team = UnitRenderer.TeamColors[_player];
            b.SetPressedNoSignal(_content.Factions[k] == _mine);
            b.AddThemeStyleboxOverride("normal", FactionStyle(team, chosen: false, hover: false));
            b.AddThemeStyleboxOverride("hover", FactionStyle(team, chosen: false, hover: true));
            b.AddThemeStyleboxOverride("pressed", FactionStyle(team, chosen: true, hover: false));
            b.AddThemeStyleboxOverride("hover_pressed", FactionStyle(team, chosen: true, hover: true));
            _factionNames[k].AddThemeColorOverride("font_color", team.Lightened(0.45f));
        }
        if (SelectedMap is { } handmade)
        {
            _where.Text = $"On the handmade map {handmade.Name}: you start at start {_player + 1}, " +
                          (_rivals.Count == 1 ? $"the {_rivals[0].Faction.Name} at start {RivalPlayer(0) + 1}" : $"a free-for-all of {Players}");
            _hint.Text = _rivals.Count == 1 ? "Win by destroying the other side's town hall." : "Win by destroying every rival's town hall.";
        }
        else if (_rivals.Count == 1)
        {
            var theirs = _rivals[0].Faction;
            _where.Text = $"You start in the {Coast(_player)}, the {theirs.Name} in the {Coast(RivalPlayer(0))}" + (_mine == theirs ? ": a mirror match" : "");
            _hint.Text = "Win by destroying the other side's town hall.";
        }
        else if (Teams() is { } teams)
        {
            int allies = 0;
            for (int p = 0; p < Players; p++) if (p != _player && teams[p] == _player) allies++;
            _where.Text = $"A team match of {Players}: you start on the {Coast(_player)} coast" +
                          (allies > 0 ? $" with {allies} {(allies == 1 ? "ally" : "allies")}" : "") + ", sharing sight with your team";
            _hint.Text = "Win, with your allies, by destroying every enemy town hall.";
        }
        else
        {
            _where.Text = $"A free-for-all of {Players}: you start on the {Coast(_player)} coast, every side against every other";
            _hint.Text = _rivals.Count > 1 && Enumerable.Range(0, _rivals.Count).All(k => SideOf(k) == Ally)
                ? "Every rival is your ally: put at least one on the enemy side to have a match."
                : "Win by destroying every rival's town hall.";
        }
    }

    /// <summary>Rival <paramref name="k"/>'s row (from 0; named for scripted input from 1).</summary>
    private Control RivalRow(int k)
    {
        int p = RivalPlayer(k);
        var team = UnitRenderer.TeamColors[p];
        var row = new HBoxContainer { Name = $"rival{k + 1}" };
        row.AddThemeConstantOverride("separation", 10);

        var swatch = new Panel { CustomMinimumSize = new Vector2(16, 16), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        swatch.AddThemeStyleboxOverride("panel", UiStyle.Box(team, team.Lightened(0.3f), margin: 0));
        row.AddChild(swatch);
        var name = Hud.MakeLabel($"Rival {k + 1}", 16);
        name.CustomMinimumSize = new Vector2(64, 0);
        name.TooltipText = SelectedMap != null ? $"Starts at {Where(p)}" : $"Starts on the {Coast(p)} coast";
        name.MouseFilter = Control.MouseFilterEnum.Pass;
        name.AddThemeColorOverride("font_color", team.Lightened(0.45f));
        row.AddChild(name);

        // With sides to choose (two rivals or more) the row's choices are kept narrower, so two rows still fit on a line.
        bool sides = _rivals.Count > 1;
        var faction = new OptionButton { Name = $"start_rival{k + 1}_faction", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(sides ? 150 : 170, 0), FitToLongestItem = !sides };
        faction.AddThemeFontSizeOverride("font_size", 16);
        for (int f = 0; f < _content.Factions.Count; f++)
        {
            // A faction still being made is not offered. Those come last in the data, so each item's index stays its faction's.
            if (_content.Factions[f].Preview) continue;
            faction.AddItem(_content.Factions[f].Name, f);
            faction.SetItemTooltip(f, $"Rival {k + 1} plays the {_content.Factions[f].Name}" + (_content.Factions[f] == _mine ? ", as you do" : ""));
        }
        faction.Select(_rivals[k].Faction.Index);
        faction.TooltipText = "This rival's faction: the same as yours makes a mirror match";
        faction.ItemSelected += f =>
        {
            _rivals[k] = (_content.Factions[(int)f], _rivals[k].Level, _rivals[k].Leader);
            ShowWhere();
        };
        row.AddChild(faction);

        var level = new OptionButton { Name = $"start_rival{k + 1}_level", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(sides ? 110 : 130, 0), FitToLongestItem = !sides };
        level.AddThemeFontSizeOverride("font_size", 16);
        for (int l = 0; l < Levels.Length; l++)
        {
            level.AddItem(Levels[l].Name, l);
            level.SetItemTooltip(l, Levels[l].Tip);
            if (Levels[l].Level == _rivals[k].Level) level.Select(l);
        }
        level.TooltipText = "How well the computer plays this rival";
        level.Disabled = !_computer.ButtonPressed;
        // Its leader (data/leaders.json): by chance, or one picked; how it plays is in the tooltip.
        var leader = new OptionButton { Name = $"start_rival{k + 1}_leader", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(150, 0), FitToLongestItem = !sides };
        leader.AddThemeFontSizeOverride("font_size", 16);
        leader.AddItem("Any leader", 0);
        leader.SetItemTooltip(0, "A leader picked by chance as the match starts");
        for (int l = 0; l < _content.Leaders.Count; l++)
        {
            var def = _content.Leaders[l];
            leader.AddItem($"{def.Name} ({def.Temperament.ToString().ToLowerInvariant()})", l + 1);
            leader.SetItemTooltip(l + 1, $"{def.FullName}: {def.Description}");
            if (def.Id == _rivals[k].Leader) leader.Select(l + 1);
        }
        if (_rivals[k].Leader == AiPlayer.AnyLeader) leader.Select(0);
        leader.TooltipText = "Who leads this rival, and so how it plays: a raider harasses early, a builder walls in and holds its ground, " +
            "a schemer strikes where your army is not, a steady leader plays a straight game. Its leader also speaks to you through your alerts.";
        leader.Disabled = !_computer.ButtonPressed || _rivals[k].Level == AiLevel.Classic;
        leader.ItemSelected += l =>
        {
            _rivals[k] = (_rivals[k].Faction, _rivals[k].Level, l == 0 ? AiPlayer.AnyLeader : _content.Leaders[(int)l - 1].Id);
        };
        level.ItemSelected += l =>
        {
            _rivals[k] = (_rivals[k].Faction, Levels[(int)l].Level, _rivals[k].Leader);
            leader.Disabled = !_computer.ButtonPressed || Levels[(int)l].Level == AiLevel.Classic;
        };
        row.AddChild(level);
        row.AddChild(leader);

        // Its side, once there are two or more rivals: against everyone, your ally, or on the enemy team.
        if (_rivals.Count > 1)
        {
            var side = new OptionButton { Name = $"start_rival{k + 1}_side", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(110, 0), FitToLongestItem = false };
            side.AddThemeFontSizeOverride("font_size", 16);
            for (int t = 0; t < SideNames.Length; t++)
            {
                side.AddItem(SideNames[t].Name, t);
                side.SetItemTooltip(t, SideNames[t].Tip);
            }
            side.Select(SideOf(k));
            side.TooltipText = "Whose side this rival is on: an ally fights beside you, and you win or lose together";
            side.ItemSelected += t =>
            {
                SetSide(k, (int)t);
                ShowWhere();
            };
            row.AddChild(side);
        }

        var where = Hud.MakeLabel(Where(p), 14);
        where.Visible = !sides; // the name's tooltip still says where
        where.ThemeTypeVariation = UiStyle.Dim;
        where.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        where.CustomMinimumSize = new Vector2(36, 0);
        row.AddChild(where);

        if (_rivals.Count > 1 && SelectedMap == null)
        {
            var remove = Hud.MakeButton("X");
            remove.Name = $"start_rival{k + 1}_remove";
            remove.ToggleMode = false;
            remove.TooltipText = $"Take rival {k + 1} out of the match";
            Hud.Frame(remove, Hud.PlainColour);
            remove.Pressed += () =>
            {
                _rivals.RemoveAt(k);
                if (k < _sides.Count) _sides.RemoveAt(k);
                ShowRivals();
            };
            row.AddChild(remove);
        }
        return row;
    }

    private static StyleBox FactionStyle(Color team, bool chosen, bool hover)
    {
        var look = UiStyle.Current;
        var fill = chosen ? look.ButtonFill.Lerp(team, 0.3f) : hover ? look.ButtonFill.Lightened(0.1f) : look.ButtonFill;
        var frame = chosen ? team.Lightened(0.25f) : look.Frame;
        return UiStyle.Box(fill, frame, sunken: chosen, margin: 0);
    }

    /// <summary>Only digits in the seed box.</summary>
    private void KeepDigits(string text)
    {
        var digits = new System.Text.StringBuilder(text.Length);
        foreach (char c in text)
            if (c is >= '0' and <= '9') digits.Append(c);
        if (digits.Length == text.Length) return;
        _seed.Text = digits.ToString();
        _seed.CaretColumn = digits.Length;
    }
}
