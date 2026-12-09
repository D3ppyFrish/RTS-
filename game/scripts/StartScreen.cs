using System;
using System.Collections.Generic;
using System.Globalization;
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
/// <see cref="Rts.Sim.Automation.AutomationSystem.AutomatedStart"/>).
/// </summary>
public sealed record MatchSetup(ulong Seed, int Player, bool Computer, bool Fog, AiLevel Level = AiLevel.Normal, bool DayNight = false,
    bool TestMode = false, bool Dominion = false, bool Awakening = false, IReadOnlyList<string?>? Factions = null, int Size = 0,
    bool Automation = false);

/// <summary>
/// The start screen: pick your faction and the other side's (any faction for either, so both can play the same
/// one), the world seed, whether a computer player plays the other side and
/// whether there is fog of war, then start the match. Generated maps have two start areas, player 0's in the west and player 1's in the
/// east. Picking your faction puts you at that faction's usual start (player 0, the west, for the first faction in
/// the data, player 1, the east, for the second; see <see cref="Rts.Sim.Simulation.FactionOf"/>), and the other side
/// keeps the faction picked for it. Shown when the game starts without command-line options (or with
/// --menu), and again from the end of a match. Its controls are named for scripted input: start_ plus the
/// faction id (start_settlers, start_orcs) for yours, start_vs_ plus the faction id (start_vs_settlers, start_vs_orcs) for the
/// other side's, start_seed, start_new_seed, start_size, start_computer, start_level, start_fog, start_daynight, start_dominion, start_automation, start_test,
/// start_button and start_quit.
/// </summary>
public partial class StartScreen : CanvasLayer
{
    /// <summary>Start areas on a generated map (see <see cref="Rts.Sim.World.RegionGenerator"/>).</summary>
    private const int Starts = 2;

    /// <summary>Raised when Start match is pressed, with the choices made.</summary>
    public event Action<MatchSetup>? StartPressed;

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
    private readonly List<Button> _rivalButtons = new();
    private Label _where = null!;
    /// <summary>Each start's faction (by player), as picked.</summary>
    private readonly FactionDef[] _factions = new FactionDef[Starts];
    private Control _panel = null!;
    private LineEdit _seed = null!;
    private CheckButton _computer = null!;
    private CheckButton _fog = null!;
    private CheckButton _dayNight = null!;
    private CheckButton _test = null!;
    private CheckButton _dominion = null!;
    private CheckButton _awakening = null!;
    private CheckButton _automation = null!;
    private OptionButton _level = null!;
    private OptionButton _size = null!;

    /// <summary>The map sizes on the start screen, in the order shown.</summary>
    private static readonly (int Size, string Name, string Tip)[] Sizes =
    {
        (Rts.Sim.World.RegionGenerator.DefaultSize, "Standard", "768 by 768 blocks: the usual map."),
        (Rts.Sim.World.RegionGenerator.LargeSize, "Large", "1024 by 1024 blocks: nearly twice the land, farther apart, and the land beyond the usual map's " +
            "is twice as thick with monster lairs. Takes longer to make and to cross."),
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

    private FactionDef FactionOf(int player) => _factions[player];

    private int Rival => 1 - _player;

    public void Init(ContentDb content, MatchSetup setup)
    {
        Layer = 10;
        _player = Math.Clamp(setup.Player, 0, Starts - 1);
        _content = content;
        for (int p = 0; p < Starts; p++)
            _factions[p] = setup.Factions is { } chosen && p < chosen.Count && chosen[p] is { } id && content.TryGetFaction(id, out var f)
                ? f : UsualFaction(p);
        UiStyle.UseFor(FactionOf(_player));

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

        var title = Hud.MakeLabel("RTS", 56);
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
            var card = FactionCard(faction, out var b);
            _factionGrid.AddChild(card);
            _factionCards.Add(card);
            _factionButtons.Add(b);
        }
        _where = Hud.MakeLabel("", 13);
        _where.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_where);

        column.AddChild(Hud.MakeLabel("Against", 16));
        var rivals = new HBoxContainer();
        rivals.AddThemeConstantOverride("separation", Gap);
        column.AddChild(rivals);
        foreach (var faction in content.Factions)
        {
            var b = RivalButton(faction);
            rivals.AddChild(b);
            _rivalButtons.Add(b);
        }
        ShowChoice();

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
        sizeRow.AddChild(Hud.MakeLabel("Map size", 16));
        _size = new OptionButton { Name = "start_size", FocusMode = Control.FocusModeEnum.None };
        _size.AddThemeFontSizeOverride("font_size", 16);
        for (int k = 0; k < Sizes.Length; k++)
        {
            _size.AddItem(Sizes[k].Name, k);
            _size.SetItemTooltip(k, Sizes[k].Tip);
        }
        _size.Select(Math.Max(0, Array.FindIndex(Sizes, z => z.Size == setup.Size)));
        sizeRow.AddChild(_size);
        options.AddChild(sizeRow);

        _computer = new CheckButton
        {
            Name = "start_computer",
            Text = "Computer opponent",
            ButtonPressed = setup.Computer,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
            TooltipText = "A computer player plays the other side. Off: the other side stays where it starts and does nothing.",
        };
        _computer.AddThemeFontSizeOverride("font_size", 16);
        options.AddChild(_computer);

        var levelRow = new HBoxContainer();
        levelRow.AddThemeConstantOverride("separation", 10);
        levelRow.AddChild(Hud.MakeLabel("Computer level", 16));
        _level = new OptionButton { Name = "start_level", FocusMode = Control.FocusModeEnum.None };
        _level.AddThemeFontSizeOverride("font_size", 16);
        for (int k = 0; k < Levels.Length; k++)
        {
            _level.AddItem(Levels[k].Name, k);
            _level.SetItemTooltip(k, Levels[k].Tip);
            if (Levels[k].Level == setup.Level) _level.Select(k);
        }
        levelRow.AddChild(_level);
        options.AddChild(levelRow);
        _computer.Toggled += on => _level.Disabled = !on;
        _level.Disabled = !setup.Computer;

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
        column.AddChild(start);

        var hint = Hud.MakeLabel("Win by destroying the other side's town hall.", 14);
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        hint.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(hint);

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

        Relayout();
        GetViewport().SizeChanged += Relayout;
    }

    public override void _ExitTree()
    {
        if (_factionGrid != null) GetViewport().SizeChanged -= Relayout;
    }

    /// <summary>Space between the faction cards, and between the buttons under Against.</summary>
    private const int Gap = 14;

    /// <summary>The widest the rows of factions get, in a big window.</summary>
    private const int MaxRowWidth = 1540;

    /// <summary>
    /// Sizes the faction cards and the Against buttons to the window: the factions in up to 4 columns (two rows of
    /// them when there are more than 4), each card as tall as its description needs, and the Against buttons in one
    /// row as wide as the cards. Done again when the window is resized.
    /// </summary>
    private void Relayout()
    {
        int count = Math.Max(1, _content.Factions.Count);
        int columns = count <= 4 ? count : (count + 1) / 2;
        // The panel's own margins (28 a side) and a little room round it.
        int window = (int)GetViewport().GetVisibleRect().Size.X - 2 * 28 - 2 * 16;
        int row = Math.Clamp(window, 600, MaxRowWidth);
        _factionGrid.Columns = columns;
        int cardWidth = (row - Gap * (columns - 1)) / columns;
        foreach (var card in _factionCards) card.CustomMinimumSize = new Vector2(cardWidth, 0);
        int rivalWidth = (row - Gap * (count - 1)) / count;
        foreach (var b in _rivalButtons) b.CustomMinimumSize = new Vector2(rivalWidth, 40);
    }

    /// <summary>Hides the choices and says the world is being made (shown for a frame or two before the match starts).</summary>
    public void ShowLoading(ulong seed)
    {
        _panel.Visible = false;
        _loading.Text = $"Making world {seed}…";
        _loading.Visible = true;
    }

    /// <summary>The choices as they stand, for scripted tests.</summary>
    public string Describe() =>
        $"player={_player} faction={FactionOf(_player).Id} rival={FactionOf(Rival).Id} seed={(_seed.Text.Length > 0 ? _seed.Text : "random")} size={SelectedSize} computer={(_computer.ButtonPressed ? 1 : 0)} " +
        $"level={SelectedLevel.ToString().ToLowerInvariant()} fog={(_fog.ButtonPressed ? 1 : 0)} test={(_test.ButtonPressed ? 1 : 0)} dominion={(_dominion.ButtonPressed ? 1 : 0)} awakening={(_awakening.ButtonPressed ? 1 : 0)} automation={(_automation.ButtonPressed ? 1 : 0)} " +
        $"cards_fit={(CardsFit() ? 1 : 0)}";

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

    private AiLevel SelectedLevel => _level.Selected >= 0 ? Levels[_level.Selected].Level : AiLevel.Normal;
    private int SelectedSize => _size.Selected >= 0 ? Sizes[_size.Selected].Size : Rts.Sim.World.RegionGenerator.DefaultSize;

    /// <summary>A seed for a new match: short enough to read out and type in.</summary>
    public static ulong RandomSeed() => (ulong)Random.Shared.Next(1, 100000);

    private void PressStart() => StartPressed?.Invoke(CurrentSetup());

    /// <summary>The match the choices set up (a random seed if the seed box is empty).</summary>
    private MatchSetup CurrentSetup()
    {
        ulong seed = ulong.TryParse(_seed.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var s) ? s : RandomSeed();
        return new MatchSetup(seed, _player, _computer.ButtonPressed, _fog.ButtonPressed, SelectedLevel, _dayNight.ButtonPressed, _test.ButtonPressed,
            _dominion.ButtonPressed, _awakening.ButtonPressed, Factions(), SelectedSize, _automation.ButtonPressed);
    }

    /// <summary>Each player's faction as picked, for the match; null when both have their usual ones.</summary>
    private string?[]? Factions()
    {
        bool usual = true;
        for (int p = 0; p < Starts; p++) usual &= _factions[p] == UsualFaction(p);
        return usual ? null : Array.ConvertAll(_factions, f => (string?)f.Id);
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
            // The other side keeps its faction, unless it is the one you take: then it takes yours (pick it again
            // under Against for a mirror match).
            var mine = FactionOf(_player);
            var rival = FactionOf(Rival);
            if (rival == faction && mine != faction) rival = mine;
            if (faction.Index < Starts) _player = faction.Index;
            _factions[_player] = faction;
            _factions[Rival] = rival;
            ShowChoice();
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

    /// <summary>A faction for the other side to play: the same as yours makes a mirror match.</summary>
    private Button RivalButton(FactionDef faction)
    {
        var b = new Button
        {
            Name = "start_vs_" + faction.Id,
            Text = faction.Name,
            ToggleMode = true,
            FocusMode = Control.FocusModeEnum.None,
            TooltipText = $"The other side plays the {faction.Name}",
        };
        b.AddThemeFontSizeOverride("font_size", 18);
        b.Pressed += () =>
        {
            _factions[Rival] = faction;
            ShowChoice();
        };
        return b;
    }

    /// <summary>Shows which faction each side has (one at a time), in that side's colour, and where you start.</summary>
    private void ShowChoice()
    {
        Colour(_factionButtons, FactionOf(_player), UnitRenderer.TeamColors[_player]);
        Colour(_rivalButtons, FactionOf(Rival), UnitRenderer.TeamColors[Rival]);
        var mine = FactionOf(_player);
        var theirs = FactionOf(Rival);
        _where.Text = $"You start in the {(_player == 0 ? "west" : "east")}, the {theirs.Name} in the {(_player == 0 ? "east" : "west")}" +
                      (mine == theirs ? ": a mirror match" : "");
    }

    private void Colour(List<Button> buttons, FactionDef picked, Color team)
    {
        for (int k = 0; k < buttons.Count; k++)
        {
            var b = buttons[k];
            b.SetPressedNoSignal(_content.Factions[k] == picked);
            b.AddThemeStyleboxOverride("normal", FactionStyle(team, chosen: false, hover: false));
            b.AddThemeStyleboxOverride("hover", FactionStyle(team, chosen: false, hover: true));
            b.AddThemeStyleboxOverride("pressed", FactionStyle(team, chosen: true, hover: false));
            b.AddThemeStyleboxOverride("hover_pressed", FactionStyle(team, chosen: true, hover: true));
            if (buttons == _factionButtons)
                _factionNames[k].AddThemeColorOverride("font_color", team.Lightened(0.45f));
        }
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
