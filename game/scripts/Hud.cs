using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using Godot;
using Rts.Sim;
using Rts.Sim.Automation;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The minimal HUD: stored goods, population and game clock along the top with research, the switch for
/// automatic workers and the time controls, a PAUSED banner, the build buttons on the left, the height
/// slice control on the right, what is selected along the bottom (with train and repeat buttons for a
/// building that trains units, for units that can evolve, a row of evolve buttons per type with the
/// form that type takes on its own, and for beaten monsters, Ride and Recruit buttons), a Beaten button in
/// the top bar while you have beaten monsters waiting, a button per city-state town in the top bar with
/// who holds it (its panel has hire buttons for its holder), the tech tree screen,
/// the selection box being dragged, and a line of key hints. The Surrender button just under the right
/// end of the top bar asks first (surrender_yes, surrender_no); once the match is over for you it reads
/// Results and opens the end of match panel again (see <see cref="MatchEndPanel"/>). Under the top bar on
/// the left are the Idle workers button and the latest alerts (see <see cref="Alerts"/>); when the column would
/// run down over the open build menu it moves to the menu's right.
/// </summary>
public partial class Hud : CanvasLayer
{
    private Simulation _sim = null!;
    private GameClock _clock = null!;
    private HeightSlice _slice = null!;
    private PlayerControl _control = null!;

    private readonly Label[] _stockLabels = new Label[Goods.Count];
    /// <summary>The goods the local player has had any of this match: shown on the top bar from then on (see <see cref="ShowStock"/>).</summary>
    private readonly bool[] _goodsHad = new bool[Goods.Count];
    private Label _popLabel = null!;
    private Label _manaLabel = null!;
    private Label _honourLabel = null!;
    private Label _foodRateLabel = null!;
    private Label _clockLabel = null!;
    private WorldLighting _lighting = null!;
    private Button _dayButton = null!;
    private bool _dayIsNight;
    private Button _pauseButton = null!;
    private readonly List<Button> _speedButtons = new();
    private Button _soundButton = null!;
    private Button _actionCamButton = null!;
    private ActionCamera? _actionCam;

    /// <summary>The action camera the Action cam button turns on and off (set by Main once both exist).</summary>
    public ActionCamera? ActionCam
    {
        get => _actionCam;
        set
        {
            _actionCam = value;
            if (value != null) value.Toggled += on => _actionCamButton.SetPressedNoSignal(on);
        }
    }
    private Control _pausedBanner = null!;
    private Label _pausedHint = null!;
    private VSlider _slider = null!;
    private Label _sliceLabel = null!;
    private PanelContainer _selectionPanel = null!;
    private ScrollContainer _selectionScroll = null!;
    private VBoxContainer _selectionColumn = null!;
    private Label _selectionLabel = null!;
    private Label _descriptionLabel = null!;
    private BodyChart _bodyChart = null!;
    private VBoxContainer _trainBox = null!;
    private Button _planModeButton = null!;
    private HBoxContainer _planRow = null!;
    private Button _startPlanButton = null!;
    private HBoxContainer _upgradeRow = null!;
    // Supply rules of the selected storage building of yours: a button per good.
    private VBoxContainer _supplyBox = null!;
    private VBoxContainer _governorBox = null!;
    private VBoxContainer _armyBox = null!, _armyOrders = null!;
    private Label _armyLabel = null!, _armyHeadline = null!, _armyStyleNote = null!;
    // Fighting styles (ArmySystem.Styles.cs): one click each; the fine controls they set fold away under More.
    private readonly List<(Button Button, ArmyStyle Style)> _armyStyleButtons = new();
    private VBoxContainer _armyFine = null!;
    private Button _armyMoreButton = null!;
    private static bool _armyFineOpen;
    private Button _armyFormButton = null!, _armyLeaveButton = null!, _armySelectButton = null!, _armyFormationButton = null!,
        _armyStanceButton = null!, _armyFallBackButton = null!, _armyKeepButton = null!, _armyCounterButton = null!, _armySenseButton = null!, _armySiegeButton = null!, _armyWayButton = null!, _armyTacticsButton = null!, _armyLearnButton = null!, _armyRotateButton = null!, _armyReserveButton = null!, _armyAnswerButton = null!, _rallyArmyButton = null!, _armyHostButton = null!;
    private readonly List<(Button Button, ArmyGoal Goal)> _armyGoalButtons = new();
    // The general (ArmySystem.General.cs): the selected army under it or not, and the war it runs.
    private Button _armyGeneralButton = null!, _generalOffButton = null!;
    private readonly List<(Button Button, WarStrategy Strategy)> _strategyButtons = new();
    // Battle plans (ArmySystem.Plans.cs): the ready-made plans, and the rule rows of the plan being edited.
    private readonly List<(Button Button, BattlePlan Plan)> _armyPlanButtons = new();
    private readonly List<(HBoxContainer Row, Button When, Button Do)> _armyRuleRows = new();
    private Button _armyPlanEditButton = null!, _armyRuleAddButton = null!;
    private VBoxContainer _armyRules = null!;
    private PanelContainer _planPanel = null!;
    private Label _planTitle = null!;
    /// <summary>The narrowest an army panel button is, so the flows of goals and settings line up in columns.</summary>
    private const float ArmyButtonWidth = 112;
    /// <summary>
    /// The width of each "How it fights" button: enough for its longest wording ("Stance: aggressive", "Siege plan: off"),
    /// so turning one on or off never changes its width and moves the others along the flow.
    /// </summary>
    private const float SetupButtonWidth = 120;
    private bool _editingPlan;
    private readonly List<(Button Button, GovernorFocus Focus)> _governorButtons = new();
    private readonly List<(Button Button, GovernorMode Mode)> _governorModeButtons = new();
    private HBoxContainer _governorFocusRow = null!;
    private VBoxContainer _zoneBox = null!;
    private readonly List<(Button Button, ZoneKind Kind)> _zoneButtons = new();
    private readonly Button[] _supplyButtons = new Button[Goods.Count];
    private VBoxContainer _marketBox = null!;
    private Label _marketTitle = null!;
    private readonly (Label Price, Button Buy, Button Sell)?[] _marketRows = new (Label, Button, Button)?[Goods.Count];
    private readonly (Button Buy, Button Sell)?[] _orderRows = new (Button, Button)?[Goods.Count];
    private Button _keepGold = null!;
    private Button _upgradeButton = null!;
    private Button _upgradeOneButton = null!;
    private VBoxContainer _evolveBox = null!;
    private readonly List<EvolveRow> _evolveRows = new();
    private string _evolveKey = "";
    private HBoxContainer _skillRow = null!;
    private Label _skillLabel = null!;
    private Button _autoSkillButton = null!;
    private Button _boldnessButton = null!;
    private readonly List<Button> _skillButtons = new();
    private string _skillKey = "";
    private HBoxContainer _tameRow = null!;
    private Label _tameLabel = null!;
    private Button _rideButton = null!, _recruitButton = null!, _beatenButton = null!;
    private HBoxContainer _prisonerRow = null!;
    private Label _prisonerLabel = null!;
    private Button _ransomButton = null!, _workButton = null!, _winOverButton = null!, _releaseButton = null!;
    private Button _denButton = null!;
    private Button _ruinButton = null!;
    private Button _bandButton = null!;
    private Button _companyButton = null!;
    private Button _questButton = null!;
    private Button _questsButton = null!;
    private int _nextQuest;
    private Button _bloomButton = null!;
    private Button _earthWallButton = null!;
    private Button _chasmButton = null!;
    private Button _growForestButton = null!;
    private Button _floodButton = null!;
    private Button _iceBridgeButton = null!;
    private Button _rampButton = null!;
    private Button _ladderButton = null!;
    private Button _damButton = null!;
    private Button _sluiceButton = null!;
    private Button _salvageButton = null!;
    private Button _harvestEarlyButton = null!;
    private Button _unloadButton = null!;
    private Button _fishButton = null!;
    private Button _seaWatchButton = null!;
    private Button _blockadeButton = null!, _raidButton = null!, _supportButton = null!;
    private Button _digButton = null!;
    private readonly List<(Button Button, UnitDef Unit)> _trainButtons = new();
    private readonly List<(Button Button, CityState Town)> _cityButtons = new();
    // A button per rival player in the match, for truces (see TruceSystem).
    private readonly List<(Button Button, int Rival)> _rivalButtons = new();
    // A button per rival player in the match, for trade deals (see TradeDealSystem).
    private readonly List<(Button Button, int Rival)> _dealButtons = new();
    // The ancient sites, with dominion on: who holds how many, and the dominion clock (click to look at the next site).
    private Button _sitesButton = null!;
    // Great works (see AscendancySystem): the one nearest winning, or your site (click to look at it).
    private Button _greatWorkButton = null!;
    private Button _darkPowerButton = null!;
    private int _darkPowerFramed = -1;
    private Button _waveButton = null!;
    private Button _eventButton = null!;
    private BountyBoard _bounties = null!;
    private HFlowContainer _fairRow = null!;
    private readonly List<Button> _fairButtons = new();
    private string _eventIcon = "";
    private int _waveFramed = -1;
    // The owner the great work button was last framed for (-1 nobody, -2 not yet).
    private int _greatWorkFramedFor = -2;
    // The faction power (Rts.Sim.Units.PowerSystem): its button, its auto-cast switch, and the colour it is framed in.
    private Button _powerButton = null!;
    private Button _powerAutoButton = null!;
    private int _powerFramed = -1;
    // The grand spell (Rts.Sim.Units.GrandSpellSystem): its button, its auto-cast switch, and the colour it is framed in.
    private Button _grandButton = null!;
    private Button _grandAutoButton = null!;
    private HBoxContainer _grandRow = null!;
    private int _grandFramed = -1;
    private int _nextSite;
    // The leader the sites button was last framed for (-1 nobody, -2 not yet).
    private int _sitesFramedFor = -2;
    private VBoxContainer _cityBox = null!;
    private HBoxContainer _hireRow = null!;
    private readonly List<(Button Button, UnitDef Unit)> _hireButtons = new();
    private CityStateDef? _cityFor;
    private Button? _repeatButton;
    private BuildingDef? _trainFor;
    private Button _autoButton = null!;
    private Button _rebuildButton = null!;
    private readonly List<(Button Button, BuildingDef? Def, Key Key)> _buildButtons = new();
    private Label _researchLabel = null!;
    private Button _techButton = null!;
    private TechTreePanel _techPanel = null!;
    private HBoxContainer _scoutRow = null!, _fireRow = null!, _digRow = null!;
    private Button _prioritiesButton = null!, _workerPrioritiesButton = null!, _defendTownButton = null!, _exploreButton = null!, _patrolAreaButton = null!, _shieldWallButton = null!, _chargeButton = null!, _smokeButton = null!, _marchButton = null!, _brandButton = null!, _caltropsButton = null!, _digInButton = null!, _digKindButton = null!, _glamourButton = null!, _pathButton = null!, _stepButton = null!, _darkButton = null!, _sleepButton = null!, _curseButton = null!, _wardButton = null!, _autoCastButton = null!, _caveInButton = null!, _sabotageButton = null!, _undermineButton = null!, _cutRoadButton = null!, _climbButton = null!, _moltButton = null!, _stampedeButton = null!, _letOutButton = null!, _gazeButton = null!, _fellButton = null!, _prospectButton = null!, _kindleButton = null!;
    private Label _townGuardLabel = null!;
    private Label _governorReportLabel = null!;
    private VBoxContainer _reserveBox = null!;
    private readonly List<(Button Button, Good Good)> _reserveButtons = new();
    /// <summary>The goods the governor's Keep in reserve buttons offer.</summary>
    private static readonly Good[] ReserveGoods = { Good.Food, Good.Wood, Good.Stone, Good.IronOre, Good.Gold };
    private Button _bellButton = null!;
    private Button _townDefenceButton = null!;
    private Button _governorResearchButton = null!;
    private PrioritiesPanel _prioritiesPanel = null!;
    private EmpirePanel _empirePanel = null!;
    private BlueprintPanel _blueprintPanel = null!;
    private Button _blueprintsButton = null!, _cancelBlueprintButton = null!;
    private Button _empireButton = null!;
    private Label _toolLabel = null!;
    private Minimap _minimap = null!;
    // The tabs under the minimap that open and close the key hints and the build menu (see BuildTabs).
    private HBoxContainer _tabs = null!;
    private Button _controlsTab = null!, _buildTab = null!;
    private Control _buildPanel = null!;
    private const string TabsFile = "user://hud.cfg";
    private SelectionBox _box = null!;
    private bool _updatingSlider;
    private double _textTimer;
    private bool _textDirty = true;
    private Button _surrenderButton = null!;
    private Button _saveButton = null!;
    private Label _savedLabel = null!;
    private double _savedShown;
    private Control _surrenderPanel = null!;
    private Alerts _alerts = null!;
    // The row of city-state, rival and site buttons under the middle of the top bar.
    private Control _underBar = null!;
    private Control _bar = null!, _corner = null!, _slicePanel = null!;
    private HFlowContainer _barFlow = null!;
    // Where the empty left part of the top bar's second line starts and ends (the bar's bottom and the screen's
    // right edge while it is one line): see PlaceTopRows.
    private float _freeTop = 54, _freeRight = 1600;

    /// <summary>How wide the buttons under the top bar are, on one row.</summary>
    private float UnderWidth()
    {
        var shown = _underBar.GetChildren().OfType<Control>().Where(c => c.Visible).ToList();
        return shown.Sum(c => c.GetCombinedMinimumSize().X) + 6 * Math.Max(0, shown.Count - 1);
    }
    private LairClearedPopup _lairPopup = null!;
    private BattleReportPanel _battlePanel = null!;

    /// <summary>The alerts column and idle workers button (see <see cref="Alerts"/>).</summary>
    public Alerts AlertFeed => _alerts;

    /// <summary>The minimap in the bottom right corner (see <see cref="Minimap"/>).</summary>
    public Minimap Map => _minimap;

    /// <summary>
    /// Whether the tabs under the minimap keep their open or closed state between matches (in user://hud.cfg).
    /// Off for scripted and screenshot runs, so those always start the same. Set before <see cref="Init"/>.
    /// </summary>
    public bool RememberTabs { get; set; }

    /// <summary>The key hints along the bottom are open (the Controls tab, F4). Closed, only a tool's own hint shows.</summary>
    public bool ControlsOpen { get; private set; }

    /// <summary>The build menu on the left is open (the Build tab, F5).</summary>
    public bool BuildOpen { get; private set; } = true;

    /// <summary>The match is over for you: the Surrender button reads Results and raises <see cref="ResultsPressed"/>.</summary>
    public bool MatchOver { get; set; }

    /// <summary>A replay is being watched (see <see cref="ReplayBar"/>): nobody plays, so nothing can be given up or saved.</summary>
    public bool Watching { get; set; }

    /// <summary>
    /// With <see cref="Watching"/>: what is watched is a networked match as it is played (issue #409), not a replay,
    /// so the match runs at the players' pace and only they pause it.
    /// </summary>
    public bool WatchingLive { get; set; }

    /// <summary>The Results button was pressed (once the match is over for you).</summary>
    public event Action? ResultsPressed;

    /// <summary>The Save button (or F10) was pressed: save the match to carry on with later (issue #379).</summary>
    public event Action? SaveRequested;

    /// <summary>Why this match cannot be saved (set up other than the usual start, say), or null if it can.</summary>
    public string? CannotSave { get; set; }

    /// <summary>Shows <paramref name="text"/> under the Save button for a few seconds ("Saved at 12:34", say).</summary>
    public void ShowSaved(string text)
    {
        _savedLabel.Text = text;
        _savedLabel.Visible = true;
        _savedShown = 0;
    }

    public void Init(Simulation sim, GameClock clock, HeightSlice slice, PlayerControl control, WorldLighting lighting)
    {
        _lighting = lighting;
        _sim = sim;
        _clock = clock;
        _slice = slice;
        _control = control;

        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UiStyle.Theme };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        _box = new SelectionBox { MouseFilter = Control.MouseFilterEnum.Ignore };
        _box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_box);

        BuildTopBar(root);
        BuildPausedBanner(root);
        BuildSurrenderPanel(root);
        BuildSlicePanel(root);
        BuildBuildPanel(root);
        BuildSelectionPanel(root);

        _alerts = new Alerts();
        _alerts.Init(_sim, _control);
        Place(_alerts, Control.LayoutPreset.TopLeft, AlertsLeft, AlertsTop);
        root.AddChild(_alerts);

        _lairPopup = new LairClearedPopup();
        _lairPopup.Init(_sim, _control);
        Place(_lairPopup, Control.LayoutPreset.Center, 0, -60);
        _lairPopup.GrowHorizontal = Control.GrowDirection.Both;
        _lairPopup.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_lairPopup);
        _alerts.LairPopup = _lairPopup;
        _alerts.Bounties = _bounties;
        Place(_bounties.BannerBox, Control.LayoutPreset.CenterTop, 150, 300); // right of the alerts down the left side
        _bounties.BannerBox.GrowHorizontal = Control.GrowDirection.Both;
        root.AddChild(_bounties.BannerBox);

        _battlePanel = new BattleReportPanel();
        _battlePanel.Init(_sim, _control);
        Place(_battlePanel, Control.LayoutPreset.Center, 0, -40);
        _battlePanel.GrowHorizontal = Control.GrowDirection.Both;
        _battlePanel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_battlePanel);
        _alerts.BattlePanel = _battlePanel;

        _techPanel = new TechTreePanel { Visible = false };
        _techPanel.Init(_sim, _control);
        Place(_techPanel, Control.LayoutPreset.Center, 0, 0);
        _techPanel.GrowHorizontal = Control.GrowDirection.Both;
        _techPanel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_techPanel);

        _prioritiesPanel = new PrioritiesPanel { Visible = false };
        _prioritiesPanel.Init(_sim, _control);
        Place(_prioritiesPanel, Control.LayoutPreset.Center, 0, 0);
        _prioritiesPanel.GrowHorizontal = Control.GrowDirection.Both;
        _prioritiesPanel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_prioritiesPanel);

        _empirePanel = new EmpirePanel { Visible = false };
        _empirePanel.Init(_sim, _control);
        Place(_empirePanel, Control.LayoutPreset.Center, 0, 0);
        _empirePanel.GrowHorizontal = Control.GrowDirection.Both;
        _empirePanel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_empirePanel);

        _blueprintPanel = new BlueprintPanel { Visible = false };
        _blueprintPanel.Init(_sim, _control);
        Place(_blueprintPanel, Control.LayoutPreset.Center, 0, 0);
        _blueprintPanel.GrowHorizontal = Control.GrowDirection.Both;
        _blueprintPanel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(_blueprintPanel);

        _toolLabel = MakeLabel("", 14);
        Place(_toolLabel, Control.LayoutPreset.BottomRight, -14, -10);
        _toolLabel.GrowHorizontal = Control.GrowDirection.Begin;
        _toolLabel.GrowVertical = Control.GrowDirection.Begin;
        _toolLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _toolLabel.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        root.AddChild(_toolLabel);

        _minimap = new Minimap();
        _minimap.Init(_sim, _control, _alerts);
        Place(_minimap, Control.LayoutPreset.BottomRight, -12, -12);
        _minimap.GrowHorizontal = Control.GrowDirection.Begin;
        _minimap.GrowVertical = Control.GrowDirection.Begin;
        root.AddChild(_minimap);
        BuildTabs(root);
        // Every key named on a button or in a tooltip shows the player's own key, and follows it when it changes
        // (text set as the game goes is written with KeyBindings.Keys where it is set).
        KeyBindings.TieAll(root);
        KeyBindings.Changed += OnKeysChanged;
        TreeExiting += () => KeyBindings.Changed -= OnKeysChanged;

        _slice.Changed += SyncSlider;
        _control.Changed += () => _textDirty = true;
        SyncSlider();
    }

    /// <summary>
    /// Two tabs just under the minimap: Controls opens and closes the key hints along the bottom, Build the build
    /// menu on the left, so neither has to be on screen the whole time. The keys still work with either closed.
    /// </summary>
    private void BuildTabs(Control root)
    {
        LoadTabs();
        _tabs = new HBoxContainer { Name = "hud_tabs", MouseFilter = Control.MouseFilterEnum.Ignore };
        _tabs.AddThemeConstantOverride("separation", 4);
        _controlsTab = MakeButton("Controls [F4]");
        _controlsTab.Name = "controls_tab";
        _controlsTab.AddThemeFontSizeOverride("font_size", 14);
        _controlsTab.TooltipText = "Show or hide the key hints along the bottom [F4]";
        _controlsTab.Toggled += on => SetTabs(on, BuildOpen);
        _tabs.AddChild(_controlsTab);
        _buildTab = MakeButton("Build [F5]");
        _buildTab.Name = "build_tab";
        _buildTab.AddThemeFontSizeOverride("font_size", 14);
        _buildTab.TooltipText = "Show or hide the build menu [F5] (the build keys work either way)";
        _buildTab.Toggled += on => SetTabs(ControlsOpen, on);
        _tabs.AddChild(_buildTab);
        Place(_tabs, Control.LayoutPreset.BottomRight, -12, -12);
        _tabs.GrowHorizontal = Control.GrowDirection.Begin;
        _tabs.GrowVertical = Control.GrowDirection.Begin;
        root.AddChild(_tabs);
        SetTabs(ControlsOpen, BuildOpen);
    }

    /// <summary>Steps the sound on, quiet, off (see <see cref="Sound.SoundSettings"/>).</summary>
    private void StepSound()
    {
        Sound.SoundSettings.Step();
        _soundButton.Text = Sound.SoundSettings.Label;
    }

    private void SetTabs(bool controls, bool build)
    {
        bool changed = controls != ControlsOpen || build != BuildOpen;
        ControlsOpen = controls;
        BuildOpen = build;
        _controlsTab.SetPressedNoSignal(controls);
        _buildTab.SetPressedNoSignal(build);
        _buildPanel.Visible = build;
        _textDirty = true;
        if (changed) SaveTabs();
    }

    private void LoadTabs()
    {
        if (!RememberTabs) return;
        var cfg = new ConfigFile();
        if (cfg.Load(TabsFile) != Error.Ok) return;
        ControlsOpen = (bool)cfg.GetValue("tabs", "controls", ControlsOpen);
        BuildOpen = (bool)cfg.GetValue("tabs", "build", BuildOpen);
    }

    private void SaveTabs()
    {
        if (!RememberTabs) return;
        var cfg = new ConfigFile();
        cfg.SetValue("tabs", "controls", ControlsOpen);
        cfg.SetValue("tabs", "build", BuildOpen);
        cfg.Save(TabsFile);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || key.CtrlPressed || key.ShiftPressed || key.AltPressed) return;
        if (key.Keycode == Key.F4) SetTabs(!ControlsOpen, BuildOpen);
        else if (key.Keycode == Key.F5) SetTabs(ControlsOpen, !BuildOpen);
        else if (key.Keycode == Key.F10 && !MatchOver && CannotSave == null) SaveRequested?.Invoke();
        else if (key.Keycode == Key.F12) StepSound();
        else if (key.Keycode == Key.F11) OptionsPanel.Toggle(this);
        // F1 is the test panel's in test mode; the Encyclopedia button still opens it there.
        else if (key.Keycode == Key.F1 && !_sim.TestMode) ToggleEncyclopedia();
        else return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Opens or shuts the Encyclopedia on the local player's faction.</summary>
    public void ToggleEncyclopedia() =>
        EncyclopediaPanel.Toggle(this, _sim.Content, _sim.Economy.Faction(PlayerControl.LocalPlayer));

    /// <summary>The tabs' state for scripted checks.</summary>
    public string DescribeTabs() => $"controls_tab={(ControlsOpen ? 1 : 0)} build_tab={(BuildOpen ? 1 : 0)} " +
                                    $"alerts_left={(int)_alerts.OffsetLeft} alerts_over_build={(AlertsOverBuild() ? 1 : 0)} " +
                                    $"alerts_over_bar={(AlertsOverBar() ? 1 : 0)} controls_tab_key={Bracketed(_controlsTab.Text)} " +
                                    $"techs_key={Bracketed(_techButton.Text)} hints_pause_key={HintsPauseKey()} {DescribeLayout()}";

    /// <summary>
    /// For scripted checks that the HUD fits the window: how many of the buttons under the top bar run off the screen
    /// or under the panels on the left, whether every top bar button is on screen, how far the selection panel
    /// reaches up over the top bar, and whether a battle plan's rules have their own panel open (and overlap nothing).
    /// </summary>
    private string DescribeLayout()
    {
        var view = GetViewport().GetVisibleRect();
        var shown = _underBar.GetChildren().OfType<Control>().Where(c => c.Visible)
            .SelectMany(c => c is HBoxContainer pair ? pair.GetChildren().OfType<Control>().Where(b => b.Visible) : new[] { c }).ToList();
        var left = new[] { _buildPanel, _selectionPanel, _planPanel }.Where(p => p.Visible).Select(p => p.GetGlobalRect()).ToList();
        left.AddRange(_barFlow.GetChildren().OfType<HBoxContainer>().Select(g => g.GetGlobalRect()));
        int under = shown.Count(b => !view.Encloses(b.GetGlobalRect()) || left.Any(r => r.Intersects(b.GetGlobalRect())));
        bool bar = _bar.FindChildren("*", "Button", true, false).OfType<Button>().Where(b => b.IsVisibleInTree())
            .All(b => view.Encloses(b.GetGlobalRect()));
        float over = _selectionPanel.Visible ? Math.Max(0, _freeTop - 2 - _selectionPanel.GetGlobalRect().Position.Y) : 0;
        bool planOver = _planPanel.Visible && (_planPanel.GetGlobalRect().Intersects(_selectionPanel.GetGlobalRect()) ||
                                               _planPanel.GetGlobalRect().Intersects(_minimap.GetGlobalRect()) || !view.Encloses(_planPanel.GetGlobalRect()));
        return $"under_bar_buttons={shown.Count} under_bar_hidden={under} top_bar_fits={(bar ? 1 : 0)} " +
               $"selection_over_bar={(int)over} plan_panel={(_planPanel.Visible ? 1 : 0)} plan_panel_over={(planOver ? 1 : 0)}";
    }

    /// <summary>The key written in brackets on a button ("Controls [F4]": F4), for scripted checks.</summary>
    private static string Bracketed(string text)
    {
        int open = text.LastIndexOf('['), close = text.LastIndexOf(']');
        return open >= 0 && close > open ? text[(open + 1)..close].Replace(' ', '_') : "none";
    }

    /// <summary>The key the shown key hints give for pausing (the first on their second line), for scripted checks.</summary>
    private string HintsPauseKey()
    {
        var lines = _toolLabel.Text.Split('\n');
        return _control.Tool == PlayerControl.ToolMode.Select && lines.Length > 1 ? lines[1].Split(':')[0] : "none";
    }

    /// <summary>Where the alerts column starts, under the top bar on the left (lower when the top bar takes two lines).</summary>
    private const float AlertsLeft = 12, AlertsTop = 54;

    /// <summary>A group of the top bar that stays on one line (the stocks, the clock, the buttons).</summary>
    private static HBoxContainer BarGroup(HFlowContainer flow)
    {
        var group = new HBoxContainer();
        group.AddThemeConstantOverride("separation", 6);
        flow.AddChild(group);
        return group;
    }

    /// <summary>Under the top bar, however many lines it takes: the row of town and rival buttons (between the left
    /// edge and the corner buttons), the corner buttons, the saved note and the height slice. Every frame, before the alerts.</summary>
    private void PlaceTopRows()
    {
        float top = _bar.Size.Y + 6;
        var size = GetViewport().GetVisibleRect().Size;
        float view = size.Y;
        // When the bar takes two lines, its buttons are on the right of the second: left of them the bar is empty, and
        // the row of town and rival buttons, the alerts and the panels on the left may come up into that space, where
        // they sat while the bar was one line (they sit no lower in a window that is a little too narrow).
        _freeTop = top;
        _freeRight = size.X;
        var lower = _barFlow.GetChildren().OfType<HBoxContainer>().Where(g => g.Visible && g.Position.Y > 4).ToList();
        if (lower.Count > 0)
        {
            float right = lower.Min(g => g.GetGlobalRect().Position.X) - 12;
            if (right > 400)
            {
                _freeTop = lower.Min(g => g.GetGlobalRect().Position.Y) + 2;
                _freeRight = right;
            }
        }
        _corner.OffsetTop = top;
        _savedLabel.OffsetTop = _savedLabel.OffsetBottom = top + _corner.Size.Y + 6;
        // The build menu sits a little above the middle of the left side, but never up over the top bar.
        float buildTop = view / 2 - 30 - _buildPanel.Size.Y / 2, buildLeast = _buildPanel.GetRect().End.X < _freeRight ? _freeTop : top;
        _buildPanel.OffsetTop = _buildPanel.OffsetBottom = -30 + Math.Max(0, buildLeast - buildTop);
        // The height slice is centred a little above the middle, but never up over the corner buttons.
        float sliceTop = view / 2 - 100 - _slicePanel.Size.Y / 2, least = top + _corner.Size.Y + 8;
        _slicePanel.OffsetTop = _slicePanel.OffsetBottom = -100 + Math.Max(0, least - sliceTop);
        // The selection panel as tall as what it holds, up to just under the top bar; past that it scrolls.
        _selectionRoom = view - (_selectionPanel.GetRect().End.X < _freeRight ? _freeTop : top) - 12 - (_selectionPanel.Size.Y - _selectionScroll.Size.Y);
        FitSelection();
        // A battle plan's rules open beside the selection panel, lined up with its bottom.
        _planPanel.OffsetLeft = _planPanel.OffsetRight = _selectionPanel.GetRect().End.X + 8;
        if (!_selectionPanel.Visible) _planPanel.Visible = false;
    }

    private float _selectionRoom = 10000;

    /// <summary>
    /// The selection panel's scroll as tall as what it holds, up to the room under the top bar. Also run as soon as
    /// what it holds changes size, so the panel grows in the same frame and no button sits a frame out of place.
    /// </summary>
    private void FitSelection() =>
        _selectionScroll.CustomMinimumSize = new Vector2(0, Math.Max(80, Math.Min(_selectionColumn.GetCombinedMinimumSize().Y, _selectionRoom)));

    /// <summary>
    /// The row of town and rival buttons, after the alerts are placed: between whatever is down the left side under
    /// the top bar (the build menu or a tall selection reaching into the top half, and the alerts column) and the
    /// corner buttons, wrapping onto more rows if it must. Up in the empty part of the bar's second line if it fits there.
    /// </summary>
    private void PlaceUnderBar()
    {
        var size = GetViewport().GetVisibleRect().Size;
        float top = _bar.Size.Y + 6, left = AlertsLeft;
        foreach (var panel in new Control[] { _buildPanel, _selectionPanel })
            if (panel.Visible && panel.GetRect().Position.Y < size.Y / 2) left = Math.Max(left, panel.GetRect().End.X + 8);
        // The corner column on the right is only as wide as Surrender and Save up by the row; the wider buttons
        // under them start lower down, so the row may reach past them while it stays above.
        float rowHeight = _underBar.GetChildren().OfType<Control>().Where(c => c.Visible)
            .Select(c => c.GetCombinedMinimumSize().Y).DefaultIfEmpty(0).Max();
        float RightOf(float from, float to)
        {
            float widest = _corner.GetChildren().OfType<Control>()
                .Where(c => c.Visible && c.GetGlobalRect().Position.Y < to && c.GetGlobalRect().End.Y > from)
                .Select(c => c.Size.X).DefaultIfEmpty(0).Max();
            return size.X - 12 - widest - 12;
        }
        // How tall the row is when it wraps in a given width, worked out from its buttons rather than read off the flow
        // itself: the flow's own height is last frame's, at last frame's width, and going by it let the row and the
        // alerts column swap places every other frame (the row wrapping onto a third line beside the column reached
        // down past the wider corner buttons, so the column went under it, the row unwrapped, and back again).
        var shown = _underBar.GetChildren().OfType<Control>().Where(c => c.Visible).Select(c => c.GetCombinedMinimumSize().X).ToList();
        float HeightAt(float width)
        {
            if (shown.Count == 0) return 0;
            int rows = 1;
            float used = 0;
            foreach (float w in shown)
            {
                if (used > 0 && used + 6 + w > width) { rows++; used = w; }
                else used += used > 0 ? 6 + w : w;
            }
            return rows * rowHeight + (rows - 1) * 4;
        }
        // As wide as the corner buttons beside it let it be, for as many rows as it then takes (narrower reaches lower).
        float WideFrom(float from)
        {
            float w = RightOf(top, top + rowHeight);
            for (int pass = 0; pass < 3; pass++) w = RightOf(top, top + Math.Max(rowHeight, HeightAt(w - from)));
            return w;
        }
        float wide = WideFrom(left);
        float underRight = Math.Min(RightOf(_freeTop, _freeTop + rowHeight), _freeRight);
        // Beside the alerts column too, while that leaves the row room for a few buttons; in a narrow window the row
        // takes the width and the alerts go under it instead.
        bool besideAlerts = _alerts.Visible && _alerts.GetCombinedMinimumSize().Y > 0 && _alerts.GetRect().Position.X <= left + 8;
        float besideLeft = Math.Max(left, _alerts.GetRect().End.X + 8);
        float besideWide = besideAlerts ? WideFrom(besideLeft) : wide;
        if (besideAlerts && besideWide - (_alerts.GetRect().End.X + 8) >= 400)
        {
            left = besideLeft;
            wide = besideWide;
        }
        else if (besideAlerts && HasUnderButtons())
        {
            PlaceAlerts(top + HeightAt(wide - left) + 6);
        }
        bool up = _freeTop < top && UnderWidth() <= underRight - left;
        _underBar.OffsetTop = up ? _freeTop : top;
        _underBar.OffsetLeft = left;
        _underBar.OffsetRight = (up ? underRight : wide) - size.X;
    }

    /// <summary>
    /// Alerts never cover the build menu (issue #315): while the build menu is open and the alerts column, as long as
    /// it is now, would reach down over it, the column moves to the right of the menu; otherwise it sits in the top
    /// left corner (in the empty part of the top bar's second line when it takes two). Call every frame, after the alerts are refreshed.
    /// </summary>
    private void PlaceAlerts(float minTop = 0)
    {
        var size = _alerts.GetCombinedMinimumSize();
        float left = AlertsLeft, top = Math.Max(minTop, _freeTop);
        // Nor the selection panel or a battle plan's rules beside it: the column steps right past each it would reach down over.
        void StepPastPanels()
        {
            foreach (var panel in new Control[] { _buildPanel, _selectionPanel, _planPanel })
            {
                var r = panel.GetRect();
                if (panel.Visible && new Rect2(left, top, size.X, size.Y + 4).Intersects(r) && left < r.End.X) left = r.End.X + 8;
            }
        }
        StepPastPanels();
        // Up in the top bar's empty second line only if the whole column is left of the bar's buttons there.
        if (top < _bar.Size.Y + 6 && left + size.X >= _freeRight)
        {
            top = _bar.Size.Y + 6;
            StepPastPanels();
        }
        // The row of city-state and rival buttons under the top bar keeps clear of the column (see PlaceUnderBar).
        _alerts.OffsetLeft = _alerts.OffsetRight = left;
        _alerts.OffsetTop = _alerts.OffsetBottom = top;
    }

    /// <summary>For scripted tests: whether the alerts column overlaps the open build menu.</summary>
    private bool AlertsOverBuild() => _buildPanel.Visible && _alerts.Visible && _alerts.GetRect().Intersects(_buildPanel.GetRect());

    /// <summary>For scripted tests: whether the alerts column overlaps the row of buttons under the top bar.</summary>
    private bool AlertsOverBar() => HasUnderButtons() && _alerts.GetRect().Intersects(UnderButtons());

    /// <summary>Whether any button under the top bar shows.</summary>
    private bool HasUnderButtons() => _underBar.GetChildren().OfType<Control>().Any(c => c.Visible);

    /// <summary>The span the buttons under the top bar take (the row itself reaches across the screen).</summary>
    private Rect2 UnderButtons()
    {
        Rect2? span = null;
        foreach (var c in _underBar.GetChildren().OfType<Control>())
            if (c.Visible) span = span is { } s ? s.Merge(c.GetGlobalRect()) : c.GetGlobalRect();
        return span ?? new Rect2();
    }

    private void BuildTopBar(Control root)
    {
        var bar = new PanelContainer { ThemeTypeVariation = UiStyle.Bar };
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        root.AddChild(bar);
        _bar = bar;
        // Three groups (the stocks; the clock and the day; the buttons) in a flow: in a window too narrow for them on one
        // line the buttons go onto a second line instead of running off both edges of the screen.
        // Right-aligned, so the buttons' second line sits on the right, clear of the panels down the left side.
        var flow = new HFlowContainer { Alignment = FlowContainer.AlignmentMode.End };
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 2);
        bar.AddChild(flow);
        _barFlow = flow;
        var row = BarGroup(flow);

        foreach (var good in Goods.All)
        {
            _stockLabels[(int)good] = Stat(row, UiIcons.For(good), good == Good.Herbs
                ? $"Herbs: picked from herb plants in the swamps. While you have some, your healers heal twice as much, using up a herb every {Rts.Sim.Units.CombatSystem.HealsPerHerb} heals"
                : Goods.Name(good));
            if (good != Good.Food) continue;
            // Beside the food stock: food gained or lost a minute.
            _foodRateLabel = MakeLabel("", 16);
            _foodRateLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            _foodRateLabel.TooltipText = "Food a minute: what was gathered in the last minute";
            _foodRateLabel.MouseFilter = Control.MouseFilterEnum.Pass;
            _stockLabels[(int)good].GetParent().AddChild(_foodRateLabel);
        }
        _manaLabel = Stat(row, UiIcons.Get("mana"), "Mana: channelled from crystal at your shrines, which draw a little from the ground without it (the Fey: from the woods round their fairy rings), and spent on spells (and the Fey's wisps and enchanters)");
        _honourLabel = Stat(row, UiIcons.Get("honour"), "Clan honour: earned by contracts (assassinating rival workers, casters and heroes, " +
            "sabotage, scouting rival town halls, clearing wild lairs), lost when a building of yours falls or is taken or your hero dies, " +
            "and spent on the master ninja and the Moonless Night");
        _honourLabel.GetParent().Name = "honour_stat";
        _popLabel = Stat(row, UiIcons.Get("people"), "People over housing");
        flow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        row = BarGroup(flow);
        _clockLabel = Stat(row, UiIcons.Get("time"), "Match time and game speed");
        // The time of day (see DayCycle): click to keep it day.
        _dayButton = MakeButton("");
        _dayButton.Name = "day_button";
        _dayButton.Icon = UiIcons.Get("sun");
        _dayButton.CustomMinimumSize = new Vector2(84, 0);
        _dayButton.Alignment = HorizontalAlignment.Left;
        _dayButton.Toggled += on => _lighting.Cycle.AlwaysDay = on;
        row.AddChild(_dayButton);
        flow.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        row = BarGroup(flow);

        _researchLabel = MakeLabel("", 15);
        _researchLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(_researchLabel);
        _techButton = MakeButton("Techs [K]");
        _techButton.Name = "techs_button";
        _techButton.Pressed += () => _control.ToggleTechTree();
        row.AddChild(_techButton);
        _autoButton = MakeButton("Auto workers");
        _autoButton.Name = "auto_button";
        _autoButton.TooltipText = "[Shift+J] All your workers and caravans, and those you train, find their own jobs (caravans their own trade routes); houses and farms go up when needed";
        _autoButton.Pressed += () => _control.ToggleAutoAll();
        row.AddChild(_autoButton);
        _rebuildButton = MakeButton("Rebuild");
        _rebuildButton.Name = "rebuild_button";
        _rebuildButton.TooltipText = "[Shift+P] Rebuild orders: your destroyed buildings are cleared and put back where they stood, once no enemy is near and you can pay";
        _rebuildButton.Pressed += () => _control.ToggleRebuild();
        row.AddChild(_rebuildButton);
        _prioritiesButton = MakeButton("Priorities");
        _prioritiesButton.Name = "priorities_button";
        _prioritiesButton.TooltipText = "Work priorities [Ctrl+J]: what each automatic worker does first, and the default list for new workers";
        _prioritiesButton.Pressed += () => _control.TogglePriorities();
        row.AddChild(_prioritiesButton);
        _empireButton = MakeButton("Empire");
        _empireButton.Name = "empire_button";
        _empireButton.TooltipText = "Empire [F6]: every town of yours with its governor, people, housing, food and what it is building";
        _empireButton.Pressed += () => _control.ToggleEmpire();
        row.AddChild(_empireButton);
        _beatenButton = MakeButton("");
        _beatenButton.Name = "beaten_button";
        _beatenButton.ToggleMode = false;
        _beatenButton.TooltipText = "Monsters your units beat, waiting for you to ride or recruit them: click to select the next one\n" +
                                    "(or drag a box around several to choose for all of them at once)";
        _beatenButton.Pressed += () => _control.SelectNextBeaten();
        row.AddChild(_beatenButton);
        // Under the middle of the top bar, which is full: a button per city-state town, the rivals' truce and trade
        // buttons, and the ancient sites. A flow between the left edge and the corner buttons (see PlaceTopRows), so with
        // many towns and rivals it wraps onto a second row instead of running off the screen.
        var under = new HFlowContainer { Name = "under_bar", MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = FlowContainer.AlignmentMode.Center };
        under.AddThemeConstantOverride("h_separation", 6);
        under.AddThemeConstantOverride("v_separation", 4);
        foreach (var town in _sim.Cities.Towns)
        {
            var b = MakeButton("");
            b.Name = "city_" + town.Def.Id;
            b.ToggleMode = false;
            b.AddThemeFontSizeOverride("font_size", 14);
            b.TooltipText = $"{town.Def.Name}: {town.Def.Description}\nClick to select it and look at it. Whoever breaks the totem " +
                            "on its market holds the town.";
            b.Pressed += () => _control.FocusCity(town.Id);
            under.AddChild(b);
            _cityButtons.Add((b, town));
        }

        BuildAllies(under);
        foreach (int rival in _sim.Match.Players)
        {
            if (rival == PlayerControl.LocalPlayer) continue;
            // An ally has the Allies menu in place of truce and trade buttons (see Hud.Allies.cs).
            if (_sim.Allies.Allied(PlayerControl.LocalPlayer, rival)) continue;
            // A rival's truce and trade buttons side by side, its name on the first only, so they read as one and take less room.
            var pair = new HBoxContainer { Name = $"rival_{rival}", MouseFilter = Control.MouseFilterEnum.Ignore };
            pair.AddThemeConstantOverride("separation", 2);
            under.AddChild(pair);
            var b = MakeButton("");
            b.Name = $"truce_{rival}";
            b.ToggleMode = false;
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Pressed += () => _control.Truce(rival);
            pair.AddChild(b);
            _rivalButtons.Add((b, rival));

            var d = MakeButton("");
            d.Name = $"deal_{rival}";
            d.ToggleMode = false;
            d.AddThemeFontSizeOverride("font_size", 14);
            d.Pressed += () => _control.Deal(rival);
            pair.AddChild(d);
            _dealButtons.Add((d, rival));
        }

        _sitesButton = MakeButton("");
        _sitesButton.Name = "sites_button";
        _sitesButton.ToggleMode = false;
        _sitesButton.Icon = UiIcons.Get("ruin");
        _sitesButton.Visible = false;
        _sitesButton.Pressed += () =>
        {
            int n = _sim.Ruins.Sites.Count;
            if (n == 0) return;
            _control.FocusSite(_nextSite % n);
            _nextSite = (_nextSite + 1) % n;
        };
        under.AddChild(_sitesButton);

        _questsButton = MakeButton("");
        _questsButton.Name = "quests_button";
        _questsButton.ToggleMode = false;
        _questsButton.Icon = UiIcons.Get("quest");
        _questsButton.Visible = false;
        _questsButton.Pressed += () =>
        {
            var mine = MyQuests();
            if (mine.Count == 0) return;
            _control.FocusQuest(mine[_nextQuest % mine.Count]);
            _nextQuest = (_nextQuest + 1) % mine.Count;
        };
        under.AddChild(_questsButton);

        _greatWorkButton = MakeButton("");
        _greatWorkButton.Name = "great_work_button";
        _greatWorkButton.ToggleMode = false;
        _greatWorkButton.Icon = UiIcons.Get("crown");
        _greatWorkButton.Visible = false;
        _greatWorkButton.Pressed += () =>
        {
            if (ShownGreatWork() is { } w) _control.FocusAt(w.X, w.Y, w.Z);
        };
        under.AddChild(_greatWorkButton);

        // The faction power: its charge, then ready to call down (Ctrl+A); the Auto switch beside it (Ctrl+Shift+A).
        _powerButton = MakeButton("");
        _powerButton.Name = "power_button";
        _powerButton.ToggleMode = false;
        _powerButton.Icon = UiIcons.Get("power");
        _powerButton.Visible = false;
        _powerButton.Pressed += () => _control.TogglePower();
        under.AddChild(_powerButton);
        _powerAutoButton = MakeButton("Auto");
        _powerAutoButton.Name = "power_auto";
        _powerAutoButton.ToggleMode = true;
        _powerAutoButton.Visible = false;
        _powerAutoButton.TooltipText = "Auto-cast your faction's power: once it is charged it comes down by itself on the biggest fight you see.  [Ctrl+Shift+A]";
        _powerAutoButton.Pressed += () => _control.TogglePowerAuto();
        under.AddChild(_powerAutoButton);

        // The grand spell: its mana and wait, then ready to work (Ctrl+Shift+G); the Auto switch beside it (Ctrl+Shift+H).
        _grandButton = MakeButton("");
        _grandButton.Name = "grand_spell_button";
        _grandButton.ToggleMode = false;
        _grandButton.Icon = UiIcons.Get("power");
        _grandButton.Visible = false;
        _grandButton.Pressed += () => _control.ToggleGrandSpell();
        // The button and its Auto switch wrap onto the next row of the top bar together.
        _grandRow = new HBoxContainer { Name = "grand_spell_row", Visible = false };
        _grandRow.AddThemeConstantOverride("separation", 6);
        under.AddChild(_grandRow);
        _grandRow.AddChild(_grandButton);
        _grandAutoButton = MakeButton("Auto");
        _grandAutoButton.Name = "grand_spell_auto";
        _grandAutoButton.ToggleMode = true;
        _grandAutoButton.Visible = false;
        _grandAutoButton.TooltipText = "Auto-cast your grand spell: whenever you have the mana and it is ready, it is worked by itself on the biggest fight a caster of yours reaches.  [Ctrl+Shift+H]";
        _grandAutoButton.Pressed += () => _control.ToggleGrandSpellAuto();
        _grandRow.AddChild(_grandAutoButton);

        _darkPowerButton = MakeButton("");
        _darkPowerButton.Name = "dark_power_button";
        _darkPowerButton.ToggleMode = false;
        _darkPowerButton.Icon = UiIcons.Get("dark_heart");
        _darkPowerButton.Visible = false;
        _darkPowerButton.Pressed += () =>
        {
            var dp = _sim.DarkPower;
            _control.LookAt(dp.HeartX, dp.ScarY, dp.HeartZ);
        };
        under.AddChild(_darkPowerButton);

        // Survival (see Rts.Sim.World.SurvivalSystem): the next wave, or the waves out, and the score.
        _waveButton = MakeButton("");
        _waveButton.Name = "wave_button";
        _waveButton.ToggleMode = false;
        _waveButton.Icon = UiIcons.Get("horde");
        _waveButton.Visible = false;
        _waveButton.Pressed += () =>
        {
            var waves = _sim.Waves;
            if (waves.Warned && waves.NextX >= 0)
                _control.LookAt(waves.NextX, Math.Max(0, _sim.World.SurfaceHeight(waves.NextX, waves.NextZ)), waves.NextZ);
            else if (waves.Out.Count > 0 && _sim.Units.IndexOf(waves.Out[^1].Monsters[0]) is int i and >= 0)
                _control.LookAt(_sim.Units.X[i].FloorToInt(), _sim.Units.Y[i], _sim.Units.Z[i].FloorToInt());
        };
        under.AddChild(_waveButton);

        // World events (see Rts.Sim.World.WorldEventSystem): the one coming or on, and while a travelling fair is open
        // and a unit of yours is at it, a button per offer.
        _eventButton = MakeButton("");
        _eventButton.Name = "world_event_button";
        _eventButton.ToggleMode = false;
        _eventButton.Visible = false;
        _eventButton.Pressed += () =>
        {
            if (_sim.Happenings.Current is not { } e) return;
            int x = e.X, z = e.Z;
            if (e.Def.Kind == Rts.Sim.Content.WorldEventKind.Migration && e.Herd.Count > 0 && _sim.Units.IndexOf(e.Herd[0]) is int i and >= 0)
                (x, z) = (_sim.Units.X[i].FloorToInt(), _sim.Units.Z[i].FloorToInt());
            if (x >= 0 && z >= 0) _control.LookAt(x, Math.Max(0, _sim.World.SurfaceHeight(x, z)), z);
        };
        under.AddChild(_eventButton);
        // The bounty board (BountyBoard.cs): the wanted monsters, and the banner when a bounty is claimed.
        _bounties = new BountyBoard();
        AddChild(_bounties);
        _bounties.Init(_sim, _control);
        under.AddChild(_bounties.Button);
        _fairRow = new HFlowContainer { Name = "fair_row", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = FlowContainer.AlignmentMode.Center };
        _fairRow.AddThemeConstantOverride("separation", 4);
        for (int k = 0; k < 6; k++)
        {
            int offer = k;
            var b = MakeToolButton("");
            b.Name = $"fair_offer_{k}";
            b.ToggleMode = false;
            b.Visible = false;
            b.Pressed += () => _control.FairTrade(offer);
            _fairRow.AddChild(b);
            _fairButtons.Add(b);
        }
        under.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        under.OffsetTop = 54;
        bar.GetParent().AddChild(under);
        // The Allies menu (see Hud.Allies.cs) opens under its button, over the row.
        if (_allyMenu != null) bar.GetParent().AddChild(_allyMenu);
        // The fair's offers on a row of their own, under the bar's second row (placed in RefreshWorldEvent).
        // Right of the alerts and left of the height slice, so it covers neither.
        _fairRow.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        _fairRow.OffsetLeft = 760;
        _fairRow.OffsetRight = -280;
        _fairRow.Alignment = FlowContainer.AlignmentMode.Begin;
        bar.GetParent().AddChild(_fairRow);
        _underBar = under;

        _pauseButton = MakeButton("Pause");
        _pauseButton.Pressed += () => _clock.TogglePause();
        row.AddChild(_pauseButton);
        for (int i = 0; i < GameClock.Speeds.Length; i++)
        {
            int index = i;
            var b = MakeButton(GameClock.Label(GameClock.Speeds[i]));
            b.Name = $"speed_{i}"; // for scripted input: speed_3 is 4x
            b.Pressed += () => _clock.SetSpeed(index, resume: true);
            row.AddChild(b);
            _speedButtons.Add(b);
        }
    }

    /// <summary>
    /// The Surrender button, just under the right end of the top bar (which is full), and the panel that
    /// asks before you give up the match.
    /// </summary>
    private void BuildSurrenderPanel(Control root)
    {
        _surrenderButton = MakeButton("Surrender");
        _surrenderButton.Name = "surrender_button";
        _surrenderButton.ToggleMode = false;
        _surrenderButton.AddThemeFontSizeOverride("font_size", 14);
        _surrenderButton.TooltipText = "Give up the match (it asks first)";
        _surrenderButton.Pressed += () =>
        {
            if (MatchOver) ResultsPressed?.Invoke();
            else
            {
                _surrenderPanel.Visible = !_surrenderPanel.Visible;
                // The question is asked over everything else: the alerts column (added to the HUD after this
                // panel) can grow down past the middle of the screen, and its buttons would take the click meant
                // for "Surrender".
                if (_surrenderPanel.Visible) _surrenderPanel.MoveToFront();
            }
        };
        // Save (issue #379) sits under Surrender, at the right end under the top bar (the row of town and site
        // buttons beside them reaches nearly to Surrender).
        _saveButton = MakeButton("Save");
        _saveButton.Name = "save_button";
        _saveButton.ToggleMode = false;
        _saveButton.AddThemeFontSizeOverride("font_size", 14);
        _saveButton.Pressed += () => SaveRequested?.Invoke();
        // Clicks go through the column's empty left part, to the row of town and rival buttons reaching under it.
        var corner = new VBoxContainer { Name = "corner_buttons", MouseFilter = Control.MouseFilterEnum.Ignore };
        corner.AddThemeConstantOverride("separation", 6);
        Place(corner, Control.LayoutPreset.TopRight, -12, 54);
        corner.GrowHorizontal = Control.GrowDirection.Begin;
        root.AddChild(corner);
        _corner = corner;
        _surrenderButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _saveButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        _saveButton.CustomMinimumSize = new Vector2(_surrenderButton.GetCombinedMinimumSize().X, 0);
        corner.AddChild(_surrenderButton);
        corner.AddChild(_saveButton);
        // Sound (issue #386): steps on, quiet and off (also F12), kept between matches.
        Sound.SoundSettings.Load();
        _soundButton = MakeButton(Sound.SoundSettings.Label);
        _soundButton.Name = "sound_button";
        _soundButton.ToggleMode = false;
        _soundButton.AddThemeFontSizeOverride("font_size", 14);
        _soundButton.TooltipText = "[F12] Sound on, quiet or off";
        _soundButton.Pressed += StepSound;
        // Options (issue #398): volume, graphics and camera, also F11; beside Sound, as the height slice is under them.
        var soundRow = new HBoxContainer { Name = "sound_row", SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd };
        soundRow.AddThemeConstantOverride("separation", 6);
        corner.AddChild(soundRow);
        var options = MakeButton("Options");
        options.Name = "options_button";
        options.ToggleMode = false;
        options.AddThemeFontSizeOverride("font_size", 14);
        options.TooltipText = "[F11] Sound volume, graphics and camera";
        options.Pressed += () => OptionsPanel.Toggle(this);
        // Encyclopedia (issue #412), also F1: every unit, building and tech, on your own faction's lists.
        var codex = MakeButton("Encyclopedia");
        codex.Name = "codex_button";
        codex.ToggleMode = false;
        codex.AddThemeFontSizeOverride("font_size", 14);
        codex.TooltipText = "[F1] Look up every unit, building and tech";
        codex.Pressed += ToggleEncyclopedia;
        // The action camera: the game takes the camera to the best of the fighting until you move it or give an order (also Shift+C).
        _actionCamButton = MakeButton("Action cam");
        _actionCamButton.Name = "action_cam_button";
        _actionCamButton.AddThemeFontSizeOverride("font_size", 14);
        _actionCamButton.TooltipText = "[Shift+C] Let the camera follow the action: big fights, bosses, sieges, faction powers.\nMove the camera or give an order to take it back.";
        _actionCamButton.Toggled += on =>
        {
            if (ActionCam == null || on == ActionCam.On) return;
            ActionCam.Toggle();
        };
        soundRow.AddChild(_actionCamButton);
        soundRow.AddChild(codex);
        soundRow.AddChild(options);
        soundRow.AddChild(_soundButton);
        _savedLabel = MakeLabel("", 14);
        _savedLabel.Name = "saved_label";
        _savedLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _savedLabel.Visible = false;
        Place(_savedLabel, Control.LayoutPreset.TopRight, -14, 172);
        _savedLabel.GrowHorizontal = Control.GrowDirection.Begin;
        root.AddChild(_savedLabel);

        var panel = new PanelContainer { Visible = false };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.97f, 18));
        Place(panel, Control.LayoutPreset.Center, 0, 0);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);
        var title = MakeLabel("Give up the match?", 24);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        var text = MakeLabel("It counts as a defeat.", 14);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(text);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        column.AddChild(row);
        var yes = MakeButton("Surrender");
        yes.Name = "surrender_yes";
        yes.ToggleMode = false;
        Frame(yes, MatchEndPanel.DefeatColor.Darkened(0.45f));
        yes.Pressed += () =>
        {
            panel.Visible = false;
            _control.Surrender();
        };
        row.AddChild(yes);
        var no = MakeButton("Keep playing");
        no.Name = "surrender_no";
        no.ToggleMode = false;
        Frame(no, PlainColour);
        no.Pressed += () => panel.Visible = false;
        row.AddChild(no);
        _surrenderPanel = panel;
    }

    private void BuildPausedBanner(Control root)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.85f, 14));
        Place(panel, Control.LayoutPreset.CenterTop, 0, 70);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var label = MakeLabel("PAUSED", 40);
        label.ThemeTypeVariation = UiStyle.Heading;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(label);
        _pausedHint = MakeLabel("", 14);
        _pausedHint.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_pausedHint);
        panel.AddChild(column);
        root.AddChild(panel);
        _pausedBanner = panel;
    }

    private void BuildSlicePanel(Control root)
    {
        var panel = new PanelContainer();
        // A little above the middle, to leave room for the minimap under it (and below the corner buttons: see PlaceTopRows).
        Place(panel, Control.LayoutPreset.CenterRight, -12, -100);
        _slicePanel = panel;
        panel.GrowHorizontal = Control.GrowDirection.Begin;
        panel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        panel.AddChild(column);
        var title = MakeLabel("Height slice", 15);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        _slider = new VSlider
        {
            MinValue = 1,
            MaxValue = _slice.MaxLevel,
            Step = 1,
            CustomMinimumSize = new Vector2(24, 260),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
        };
        _slider.ValueChanged += v =>
        {
            if (!_updatingSlider) _slice.Set((int)v >= _slice.MaxLevel ? -1 : (int)v);
        };
        column.AddChild(_slider);
        _sliceLabel = MakeLabel("", 14);
        _sliceLabel.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_sliceLabel);
        var keys = MakeLabel("", 12);
        keys.HorizontalAlignment = HorizontalAlignment.Center;
        keys.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(keys);
        // Down to the selection: one press cuts the land away just over the heads of the selected units underground.
        var down = new Button { Text = "Below", FocusMode = Control.FocusModeEnum.None, Name = "slice_selection" };
        down.Icon = UiIcons.Get("vault");
        down.Pressed += () => _control.SliceToSelection();
        column.AddChild(down);
        // The slice keys, as the player has them.
        void ShowSliceKeys()
        {
            keys.Text = $"{KeyOf("slice_raise")} / {KeyOf("slice_lower")}\n{KeyOf("slice_off")}: off";
            down.TooltipText = $"Cut the land away just over the heads of your selected units underground, in a tunnel or the deep " +
                               $"caves (or over the cave under the camera), to see and order them there ({KeyOf("slice_selection")}; again: off)";
        }
        ShowSliceKeys();
        KeyBindings.Changed += ShowSliceKeys;
        keys.TreeExiting += () => KeyBindings.Changed -= ShowSliceKeys;
    }

    /// <summary>
    /// One button per building (with its hotkey and cost, or the tech it needs) and one for roads, two abreast
    /// down the left side (one below the other they ran into the selection panel).
    /// </summary>
    private void BuildBuildPanel(Control root)
    {
        var panel = new PanelContainer { Name = "build_panel" };
        Place(panel, Control.LayoutPreset.CenterLeft, 12, -30);
        panel.GrowVertical = Control.GrowDirection.Both;
        root.AddChild(panel);
        _buildPanel = panel;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        panel.AddChild(column);
        var title = MakeLabel("Build", 16);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        _planModeButton = MakeToolButton("Plan mode: off  [Tab]");
        _planModeButton.Name = "plan_mode";
        _planModeButton.TooltipText = "Place buildings as plans: marked out in see-through violet, not paid for or built. " +
                                      "A plan turns cyan once you can pay for it; right click it to start building. " +
                                      "Placing what you cannot afford makes a plan even with this off.";
        _planModeButton.Pressed += () => _control.TogglePlanMode();
        column.AddChild(_planModeButton);
        _blueprintsButton = MakeToolButton("Blueprints  [Shift+B]");
        _blueprintsButton.Name = "blueprints_button";
        _blueprintsButton.Icon = UiIcons.Get("blueprint");
        _blueprintsButton.TooltipText = "Town blueprints: lay down a ready-made part of a town, or one you saved, with one click, " +
                                        "turned as you like; or save part of your town to build again, this match or the next.";
        _blueprintsButton.Pressed += () => _control.ToggleBlueprints();
        column.AddChild(_blueprintsButton);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        column.AddChild(grid);
        foreach (var (key, id) in PlayerControl.BuildKeys)
        {
            if (!_sim.Content.TryGetBuilding(id, out var everyone)) continue;
            // Your faction's own in place of everyone's (the Deepfolk's brood chamber on the barracks' button and key).
            var def = _sim.Economy.Faction(PlayerControl.LocalPlayer).Own(everyone);
            var b = MakeToolButton("");
            b.Name = "build_" + def.Id;
            b.Icon = UiIcons.Get(def.Icon.Length > 0 ? def.Icon : def.Id);
            b.Pressed += () => _control.StartBuild(def.Id);
            if (def.Rod > 0)
                b.TooltipText = $"A tall stone post with an iron rod on top. In a storm, lightning strikes the tallest thing near " +
                                $"where it falls: towers, tall trees, hilltops, and the units on them ({Rts.Sim.World.LightningSystem.UnitDamage} hit points " +
                                $"each) and buildings ({Rts.Sim.World.LightningSystem.BuildingDamage} damage), and sets trees alight. Every bolt that " +
                                $"falls within {def.Rod} columns of a finished rod runs down it into the ground and harms nothing.";
            else if (def.Douse > 0)
                b.TooltipText = $"A stone ring round a deep well, with a bucket on a winch. Once it is dug, a bucket chain puts out " +
                                $"what burns within {def.Douse} columns of it: each burning tree or roof beside a fire goes out " +
                                $"{Rts.Sim.World.FireSystem.WellDouse}% of the time each second, whatever the weather, and what it put out " +
                                $"is too wet to catch again for {Rts.Sim.World.FireSystem.SoakSeconds} seconds. It helps whoever's fire it is, " +
                                "so a well by your wooden houses and the woods beside them keeps a fire from running through your town.";
            else if (def.Warmth > 0)
                b.TooltipText = $"Flat stones round a fire pit that hold its heat. Cold-blooded units of yours within {def.Warmth} columns " +
                                "of finished basking stones are never sluggish in the cold: at night and up in the hills they walk, strike and " +
                                $"heal at full strength. They keep their heat through a storm. Lights the ground {def.Light} columns around from dusk to dawn.";
            else if (def.Kind == BuildingKind.Light)
                b.TooltipText = $"Lights the ground {def.Light} columns around it from dusk to dawn: what stands there is seen from " +
                                "as far as by day and shot at as by day. A storm puts its open flame out until it passes.";
            if (def.IsQuarry)
                b.TooltipText = $"Right click it with workers: up to {def.WorkerSlots} work it, each round of " +
                                $"{def.WorkTicks / Simulation.TicksPerSecond} seconds giving {string.Join(", then ", def.Works.Select(w => $"{w.Amount} {Goods.Name(w.Good).ToLowerInvariant()}"))}, " +
                                "which they carry to storage. " +
                                (def.Shore ? "It must stand at the water's edge, with open water right beside it, and never runs out. "
                                           : "It never runs out, wherever it stands. ") +
                                "Automatic workers work it when its goods are needed.";
            if (def.Plants > 0)
                b.TooltipText = $"Right click it with workers: up to {def.WorkerSlots} foresters work it, each round of " +
                                $"{def.WorkTicks / Simulation.TicksPerSecond} seconds planting a sapling on open grass within {def.Plants} " +
                                $"columns of it, clear of buildings and other trees. A sapling grows into a tree in " +
                                $"{EconomySystem.SaplingGrowTicks / Simulation.TicksPerSecond / 60} minutes, for your wood cutters to fell. " +
                                "Automatic workers leave it to you.";
            if (def.Hunts > 0)
                b.TooltipText = $"Right click it with workers: up to {def.WorkerSlots} hunters work it. Each sets out after the deer " +
                                $"nearest the lodge within {def.Hunts} columns, stalks it, aims for {def.WorkTicks / Simulation.TicksPerSecond} " +
                                "seconds and shoots it, then carries its meat to storage. Hunters leave the last " +
                                $"{EconomySystem.HerdKeep} of a herd to breed, so it grows back; build it near the deer on the grassland. " +
                                "Automatic workers hunt when food is needed.";
            if (def.Kind == BuildingKind.Orchard)
                b.TooltipText = $"Fruit trees, planted as saplings, that grow for {def.GrowTicks / Simulation.TicksPerSecond / 60} minutes. Grown, they bear " +
                                $"{CostText(def.Yield)} every {def.YieldTicks / Simulation.TicksPerSecond} seconds with nobody working them " +
                                $"(up to {EconomySystem.OrchardBaskets} baskets wait there), which automatic workers and carts carry to storage. " +
                                "Grown trees are too thick to see or shoot through: an orchard screens what is behind it, and units push " +
                                "through it at half pace. Raiders can cut it down, and it grows again from saplings.";
            if (def.Kind == BuildingKind.ListeningPost)
                b.TooltipText = $"A watchman listens at the ground: you see enemy units underground (sappers tunnelling, troops in " +
                                $"caves) within {def.Hearing} columns of it. Otherwise nobody on the surface sees units under the ground " +
                                $"unless one of theirs stands within {VisionSystem.HearClose} columns of them. Build one by your walls.";
            if (def.Market is { } market)
                b.TooltipText = $"Traders' stalls round a square. Select it to buy or sell goods for gold, {market.Lot} at a time, " +
                                $"straight from and into your storage nearest it. Each lot you buy of a good raises its price, each lot " +
                                $"you sell lowers it (from {market.Least}% to {market.Most}% of the usual), and prices drift back every " +
                                $"{market.SettleTicks / Simulation.TicksPerSecond} seconds. A lot sells for {market.SellPercent}% of its price, " +
                                "so turn what you have too much of into gold, and gold into what you lack.";
            if (def.Kind == BuildingKind.Infirmary)
                b.TooltipText = $"A hut for the wounded. Your units within {_sim.Content.Combat.HomeRange} columns of it heal as at home: " +
                                $"{_sim.Content.Combat.HomeRecoveryPercent}% of their hit points a second once they have been out of the fight " +
                                $"{_sim.Content.Combat.RecoveryDelayTicks / Simulation.TicksPerSecond} seconds, and their wounds are bound so they stop bleeding. " +
                                "Put one up by the front or a siege camp and a beaten army mends where it stands.";
            if (def.Lens is { } lens)
                b.TooltipText = $"A tower with a great crystal lens on top. Select it and press Gaze (Ctrl+G), then click anywhere on the map: " +
                                $"for {lens.Mana} mana you see {lens.Radius} columns round that spot, through the fog of war, for " +
                                $"{lens.Ticks / Simulation.TicksPerSecond} seconds. It can gaze once every {lens.EveryTicks / Simulation.TicksPerSecond / 60} minutes.";
            if (def.Nature is { } nature)
                b.TooltipText = $"A ring of living wood grown up in the woods. It needs no keeper and no crystal: every " +
                                $"{def.ChannelTicks / Simulation.TicksPerSecond} seconds it channels {def.Mana} mana for each living tree " +
                                $"within {nature.Reach} columns of it, up to {nature.Trees} trees. Fell or burn those trees and it channels less. " +
                                "Your automatic workers leave them standing. Spells, wisps and enchanters cost mana.";
            else if (def.Kind == BuildingKind.Shrine)
                b.TooltipText = $"Right click it with a worker: they bring it crystal from storage, and it channels each crystal " +
                                $"into {def.Mana} mana in {def.ChannelTicks / Simulation.TicksPerSecond} seconds. Spells cost mana. " +
                                "Crystal grows on the cavern walls: send workers to dig it. Automatic workers keep it once you have crystal." +
                                (def.Draw > 0 ? $" With no crystal it draws {def.Draw} mana from the ground every {def.ChannelTicks / Simulation.TicksPerSecond} seconds on its own." : "");
            if (def.Kind == BuildingKind.Workshop)
            {
                string takes = Goods.Name(def.Takes).ToLowerInvariant(), makes = Goods.Name(def.Makes).ToLowerInvariant();
                b.TooltipText = $"Right click it with a worker: they bring it {takes} from storage, it {WorkshopVerb(def)} each {takes} into " +
                                $"{makes} in {def.MakeTicks / Simulation.TicksPerSecond} seconds, and they carry the {makes} back to storage. " +
                                $"{WorkshopUse(def.Makes)} The worker stops fetching {takes} once you have {def.Keep} {makes} in storage. " +
                                $"Automatic workers keep it while you have {takes}.";
            }
            if (def.Kind == BuildingKind.Barracks && def.Trains.Length > 0 &&
                def.Trains.All(t => _sim.Content.TryGetUnit(t, out var u) && u.Role == UnitRole.Siege))
                b.TooltipText = "Builds siege engines: " + string.Join(", ", def.Trains.Select(t => _sim.Content.Unit(t).Name.ToLowerInvariant())) +
                                ". A catapult is built of planks and iron, lobs stones over walls from far off and topples thick " +
                                "walls, but cannot hit anything close beside it: keep soldiers between it and the enemy's riders. " +
                                "A battering ram shrugs off arrows under its roof and goes only at buildings: it strikes at the foot " +
                                "of a wall so the column comes down, and breaks a gate twice as fast; riders wreck it.";
            if (def.Kind == BuildingKind.Barracks && def.Trains.Any(t => _sim.Content.TryGetUnit(t, out var u) && u.Batch > 1))
                b.TooltipText = "Hatches your swarms: " + string.Join(", ", def.Trains.Select(t => _sim.Content.Unit(t)).Select(u =>
                                    u.Batch > 1 ? $"{u.Batch} {u.Name.ToLowerInvariant()}s at a time" : $"a {u.Name.ToLowerInvariant()}")) +
                                $", each batch for one cost, once you have housing for all of it. {def.Housing} of your hive nest in it. " +
                                "Your units strike harder for a few seconds after they burst up out of a tunnel.";
            if (def.IsTower)
                b.TooltipText = $"Stands alone, or on your wall: put it over a finished wall and it snaps onto it, and the wall " +
                                $"stands until the tower is done. It sees {def.Sight} columns around it. Archers and other ranged " +
                                $"units posted on top (right click it with them) aim better: {def.Aim}% of the shots they would " +
                                "miss in the dark or the rain land, and they hit the head more often.";
            grid.AddChild(b);
            _buildButtons.Add((b, def, key));
        }
        if (_sim.Content.TryGetBuilding(PlayerControl.WallBuilding, out var wallDef))
        {
            var everyones = wallDef;
            wallDef = _sim.FactionOf(PlayerControl.LocalPlayer).Own(wallDef); // your faction's own (the Elves' living wall, the Dwarves' stonework)
            var wall = MakeToolButton("");
            wall.Name = "build_wall";
            wall.Icon = UiIcons.Get(wallDef.Icon.Length > 0 ? wallDef.Icon : wallDef.Id);
            wall.TooltipText = wallDef != everyones && wallDef.RegrowTicks == 0
                ? $"Drag a line for the selected workers to lay {wallDef.Name.ToLowerInvariant()}, a column at a time: a rampart of " +
                  $"dressed stone {wallDef.WallHeight} high and thick, that archers and crossbowmen stand on, for little more than a barrier. " +
                  "Walls join up with each other and with gates; a gate lets only your units through. It has no upgrade: it is " +
                  "as strong as it gets from the start. Put a tower onto a wall for a strong point that sees far."
                : wallDef != everyones
                ? $"Drag a line for the selected workers to plant a {wallDef.Name.ToLowerInvariant()}, a column at a time: a hedge of " +
                  $"living wood {wallDef.WallHeight} high that archers stand on. Walls join up with each other and with gates; a gate " +
                  "lets only your units through. It has no upgrade, but what is knocked out of it grows back by itself while " +
                  "nobody is hitting it, and with Thornwood it pricks whoever hacks at it. Put a tower onto a wall for a strong " +
                  "point that sees far."
                : "Drag a line for the selected workers to wall off, a column at a time. " +
                  "Walls join up with each other and with gates; a gate lets only your units through. " +
                  "This is the cheap first tier, easy to knock down: select a column of it to upgrade the " +
                  "stretch to a wooden wall that archers stand on, and that to a stone wall three columns " +
                  "thick. Put a tower onto a wall for a strong point that sees far.";
            wall.Pressed += () => _control.ToggleWall();
            grid.AddChild(wall);
            _buildButtons.Add((wall, wallDef, Key.Y));
        }
        if (_sim.Content.TryGetBuilding(PlayerControl.BridgeBuilding, out var bridgeDef))
        {
            var bridge = MakeToolButton("");
            bridge.Name = "build_bridge";
            bridge.Icon = UiIcons.Get(bridgeDef.Icon.Length > 0 ? bridgeDef.Icon : bridgeDef.Id);
            bridge.TooltipText = "Drag from bank to bank for the selected workers to lay a level deck across deep water, a " +
                                 "chasm or a trench, a column at a time from the ends. Each column takes planks: saw them from wood at a " +
                                 "sawmill. Anyone can walk over it; Ctrl+right " +
                                 "click a bridge with soldiers selected to knock that column out.";
            bridge.Pressed += () => _control.ToggleBridge();
            grid.AddChild(bridge);
            _buildButtons.Add((bridge, bridgeDef, Key.Apostrophe));
        }
        _rampButton = MakeToolButton("");
        _rampButton.Name = "build_ramp";
        _rampButton.Icon = UiIcons.Get("ramp");
        _rampButton.TooltipText = "Drag from the foot of a cliff, a hill or a wall to its face for the selected workers and " +
                                  "sappers to heap a ramp of earth up to its top, a level a column. Units walk up it onto " +
                                  "the cliff or the wall, and from a wall they climb down the far side. Each block costs " +
                                  $"{EconomySystem.StonePerRamp} stone as it goes in. It is plain ground once it is built: the " +
                                  "enemy can walk it too, and anyone can dig it away.";
        _rampButton.Pressed += () => _control.ToggleRamp();
        grid.AddChild(_rampButton);
        _ladderButton = MakeToolButton("");
        _ladderButton.Name = "build_ladder";
        _ladderButton.Icon = UiIcons.Get("ladder");
        _ladderButton.TooltipText = "Drag from the foot of a wall, a tower or a cliff to its face for the selected workers and " +
                                    $"sappers to raise a siege ladder against it, 2 to {Walk.MaxLadder} levels up, a rung at a time. " +
                                    "Units at its foot climb it onto the top, and from a wall they climb down the far side. Each rung " +
                                    $"costs {EconomySystem.WoodPerRung} wood. It is quick and cheap, but an enemy on the top beside it " +
                                    "throws it down unless your units hold the top, and anyone up there can climb down it.";
        _ladderButton.Pressed += () => _control.ToggleLadder();
        grid.AddChild(_ladderButton);
        _damButton = MakeToolButton("");
        _damButton.Name = "build_dam";
        _damButton.Icon = UiIcons.Get("dam");
        _damButton.TooltipText = "Drag from bank to bank across water or a dug channel for the selected workers and sappers to " +
                                 "build a dam of rammed earth from the bed up to the level of the higher bank. It holds the water " +
                                 "back, and units walk across on top. Its deepest column is a timber sluice: select units near the " +
                                 "dam to open it and let the water pour through into lower ground on the far side, or shut it again. " +
                                 $"Each block costs {EconomySystem.StonePerRamp} stone as it goes in. Anyone can dig the earth away " +
                                 "and breach it.";
        _damButton.Pressed += () => _control.ToggleDam();
        grid.AddChild(_damButton);
        var road = MakeToolButton("");
        road.Name = "build_road";
        road.Icon = UiIcons.Get("road");
        road.Pressed += () => _control.StartRoad();
        grid.AddChild(road);
        _buildButtons.Add((road, null, Key.L));
    }

    private void BuildSelectionPanel(Control root)
    {
        _selectionPanel = new PanelContainer();
        Place(_selectionPanel, Control.LayoutPreset.BottomLeft, 12, -12);
        _selectionPanel.GrowVertical = Control.GrowDirection.Begin;
        _selectionPanel.CustomMinimumSize = new Vector2(380, 0);
        root.AddChild(_selectionPanel);
        // In a scroll that only scrolls once the panel would reach up over the top bar (see PlaceTopRows): a big mixed
        // selection in a small window scrolls instead of running off the top of the screen.
        _selectionScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _selectionPanel.AddChild(_selectionScroll);
        var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        _selectionScroll.AddChild(column);
        _selectionColumn = column;
        column.MinimumSizeChanged += FitSelection;
        _selectionLabel = MakeLabel("", 16);
        column.AddChild(_selectionLabel);
        _bodyChart = new BodyChart { Name = "body_chart", Visible = false };
        column.AddChild(_bodyChart);
        _descriptionLabel = MakeLabel("", 13);
        _descriptionLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _descriptionLabel.CustomMinimumSize = new Vector2(360, 0);
        _descriptionLabel.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_descriptionLabel);
        _trainBox = new VBoxContainer();
        _trainBox.AddThemeConstantOverride("separation", 4);
        column.AddChild(_trainBox);
        _planRow = new HBoxContainer { Visible = false };
        _planRow.AddThemeConstantOverride("separation", 4);
        _startPlanButton = MakeToolButton("Start building");
        _startPlanButton.Name = "plan_start";
        _startPlanButton.ToggleMode = false;
        _startPlanButton.TooltipText = "Pay for it and start building, with the selected workers (or right click it).";
        _startPlanButton.Pressed += () => _control.StartSelectedPlan();
        _planRow.AddChild(_startPlanButton);
        var cancel = MakeToolButton("Remove plan  [Del]");
        cancel.Name = "plan_cancel";
        cancel.ToggleMode = false;
        cancel.Pressed += () => _control.CancelSelectedPlan();
        _planRow.AddChild(cancel);
        _cancelBlueprintButton = MakeToolButton("Remove the blueprint's plans");
        _cancelBlueprintButton.Name = "blueprint_cancel";
        _cancelBlueprintButton.ToggleMode = false;
        _cancelBlueprintButton.TooltipText = "Take away every plan of the blueprint this belongs to; what is going up already stays.";
        _cancelBlueprintButton.Pressed += () => _control.CancelBlueprint();
        _planRow.AddChild(_cancelBlueprintButton);
        column.AddChild(_planRow);
        _upgradeRow = new HBoxContainer { Visible = false };
        _upgradeRow.AddThemeConstantOverride("separation", 4);
        _upgradeButton = MakeToolButton("Upgrade");
        _upgradeButton.Name = "wall_upgrade";
        _upgradeButton.ToggleMode = false;
        _upgradeButton.Pressed += () => _control.UpgradeSelected(stretch: true);
        _upgradeRow.AddChild(_upgradeButton);
        _upgradeOneButton = MakeToolButton("Only this one");
        _upgradeOneButton.Name = "wall_upgrade_one";
        _upgradeOneButton.ToggleMode = false;
        _upgradeOneButton.TooltipText = "Upgrade this column only.";
        _upgradeOneButton.Pressed += () => _control.UpgradeSelected(stretch: false);
        _upgradeRow.AddChild(_upgradeOneButton);
        column.AddChild(_upgradeRow);
        BuildSupplyRow(column);
        BuildMarketRow(column);
        BuildGovernorRow(column);
        _rallyArmyButton = MakeToolButton("Reinforce an army: none");
        _rallyArmyButton.Name = "rally_army";
        _rallyArmyButton.ToggleMode = false;
        _rallyArmyButton.TooltipText = "Steps through your armies: the units this building trains join that army and walk out to it, wherever it is, " +
                                       "in place of a rally point. Setting a rally point (right click the ground) takes its place.";
        _rallyArmyButton.Pressed += () => _control.CycleRallyArmy();
        _rallyArmyButton.Visible = false;
        column.AddChild(_rallyArmyButton);
        _evolveBox = new VBoxContainer();
        _evolveBox.AddThemeConstantOverride("separation", 4);
        column.AddChild(_evolveBox);
        BuildSkillRow(column);

        _digButton = MakeToolButton("Dig an area  [Z]");
        _digButton.Name = "dig_button";
        _digButton.TooltipText = "Drag out an area for the selected workers and sappers to dig out, a layer at a time from the top. " +
                                 "Workers carry what they dig to storage; sappers dig twice as fast and leave it.";
        _digButton.Pressed += () => _control.ToggleDig();
        _digButton.Visible = false;
        _digButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        // Undermine goes beside Dig an area (made with the abilities below) rather than a row of its own, so selecting
        // sappers neither grows the panel up over the build panel nor wider over the ground.
        _digRow = new HBoxContainer { Visible = false };
        _digRow.AddThemeConstantOverride("separation", 4);
        _digRow.AddChild(_digButton);
        column.AddChild(_digRow);

        _workerPrioritiesButton = MakeToolButton("Work priorities  [Ctrl+J]");
        _workerPrioritiesButton.Name = "worker_priorities";
        _workerPrioritiesButton.ToggleMode = false;
        _workerPrioritiesButton.TooltipText = "Set what the selected workers do first when they find their own work";
        _workerPrioritiesButton.Pressed += () => _control.TogglePriorities();
        _workerPrioritiesButton.Visible = false;
        column.AddChild(_workerPrioritiesButton);

        _defendTownButton = MakeToolButton("Defend the town  [Shift+V]");
        _defendTownButton.Name = "defend_town";
        _defendTownButton.ToggleMode = false;
        _defendTownButton.TooltipText = "Hand the selected soldiers to the governor of your nearest governed town hall: they guard the hall, " +
                                        $"and the governor sends them after enemies you can see anywhere within {CombatSystem.TownReach} columns of it.";
        _defendTownButton.Pressed += () => _control.DefendTown();
        _defendTownButton.Visible = false;
        column.AddChild(_defendTownButton);

        // Scouts (issue #345, rules in #320): standing orders that keep the selected soldiers busy on their own, apart from the army.
        _exploreButton = MakeToolButton("Explore  [F9]");
        _exploreButton.Name = "explore";
        _exploreButton.TooltipText = "The selected soldiers explore on their own: they walk to ground you have never seen, one place after " +
                                     "another, keep away from enemies and lairs you know of, run from whatever chases them and never stop to fight. " +
                                     "Each enemy town, lair and city-state they find shows as an alert. They leave the army (F2) and are " +
                                     "selected with the Scouts button (Ctrl+F2). Press again to stop them.";
        _exploreButton.Toggled += _ => _control.ToggleExplore();
        _exploreButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        // The two side by side, so the panel grows by one row, not two.
        _scoutRow = new HBoxContainer { Visible = false };
        _scoutRow.AddThemeConstantOverride("separation", 4);
        _scoutRow.AddChild(_exploreButton);
        column.AddChild(_scoutRow);
        _patrolAreaButton = MakeToolButton("Patrol an area  [Shift+F9]");
        _patrolAreaButton.Name = "patrol_area";
        _patrolAreaButton.TooltipText = "Drag out an area for the selected soldiers to patrol: they walk rounds of its corners and the middles " +
                                        "of its sides, fight what they meet and go back to their rounds. They leave the army (F2) and are " +
                                        "selected with the Scouts button (Ctrl+F2). Press again to stop them.";
        _patrolAreaButton.Toggled += _ => _control.TogglePatrolArea();
        _patrolAreaButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _scoutRow.AddChild(_patrolAreaButton);

        BuildArmyRows(column);

        // The abilities, two to a row (one each to a row, a mage or a mixed army made the panel taller than the screen).
        var abilities = AbilityGrid(column);

        _shieldWallButton = MakeToolButton("Shield wall  [Ctrl+V]");
        _shieldWallButton.Name = "shield_wall";
        _shieldWallButton.TooltipText = "The selected line infantry lock shields facing the way they face now: they cannot move, but arrows " +
                                        "and charging riders from the front do little. The sides are open unless the wall is a line, and the back always is. " +
                                        "Any move or attack order lowers it, and they need a second before they can walk.";
        _shieldWallButton.Toggled += on => _control.SetShieldWall(on);
        _shieldWallButton.Visible = false;
        abilities.AddChild(_shieldWallButton);

        _chargeButton = MakeToolButton("Beat the charge  [Ctrl+C]");
        _chargeButton.Name = "beat_charge";
        _chargeButton.ToggleMode = false;
        _chargeButton.Icon = UiIcons.Get("drum");
        _chargeButton.TooltipText = "The selected war drummers beat the charge: for a few seconds every unit of yours in earshot runs faster " +
                                    "and its first blow lands harder. Then the drum needs a while. While it drums, rivals nearby see the drummer through the fog.";
        _chargeButton.Pressed += () => _control.BeatCharge();
        _chargeButton.Visible = false;
        abilities.AddChild(_chargeButton);

        _marchButton = MakeToolButton("Forced march  [Ctrl+W]");
        _marchButton.Name = "forced_march";
        _marchButton.ToggleMode = false;
        _marchButton.Icon = UiIcons.Get("forced_march");
        _marchButton.TooltipText = "Push the selected soldiers on a forced march, keeping their orders: for 20 seconds they march half as fast again, " +
            "then they are winded for 20 seconds, walking at 70% and striking at 75%. Each can be pushed again 90 seconds after it set off. " +
            "For the long road, not the last stretch: an army that arrives winded fights badly. (Settlers, needs Forced march.)";
        _marchButton.Pressed += () => _control.ForceMarch();
        _marchButton.Visible = false;
        abilities.AddChild(_marchButton);

        _brandButton = MakeToolButton("Firebrands  [Ctrl+Shift+F]");
        _brandButton.Name = "firebrands";
        _brandButton.ToggleMode = false;
        _brandButton.Icon = UiIcons.Get("firebrand");
        _brandButton.TooltipText = "Light a firebrand for each selected soldier, a wood apiece: for a minute their blows sear, and a seared troll's " +
            "wounds stop closing for 10 seconds after the last touch of fire. Rain puts them out, and so does wading into water. Fire pots, " +
            "lightning and casters' magic sear as well. (Every faction.)";
        _brandButton.Pressed += () => _control.LightFirebrands();
        _brandButton.Visible = false;
        abilities.AddChild(_brandButton);

        _smokeButton = MakeToolButton("Smoke bomb  [Ctrl+B]");
        _smokeButton.Name = "smoke_bomb";
        _smokeButton.ToggleMode = false;
        _smokeButton.Icon = UiIcons.Get("smoke_bomb");
        _smokeButton.TooltipText = "The selected units throw a smoke bomb at their feet (one for each group standing together): for 8 seconds " +
            "nobody in the cloud is seen by the enemy through the fog, and nobody in it fights or is fought, so walk them out of a losing fight. " +
            "Each thrower then needs 45 seconds before the next. (Clan Kage, needs Smoke bombs.)";
        _smokeButton.Pressed += () => _control.ThrowSmoke();
        _smokeButton.Visible = false;
        abilities.AddChild(_smokeButton);

        var caltrops = _sim.Content.Combat.Caltrops;
        _caltropsButton = MakeToolButton("Caltrops  [Ctrl+F]");
        _caltropsButton.Name = "caltrops";
        _caltropsButton.ToggleMode = false;
        _caltropsButton.Icon = UiIcons.Get("caltrops");
        _caltropsButton.TooltipText = $"The selected units scatter caltrops at their feet (one patch for each group standing together), without stopping: " +
            $"for {caltrops.Ticks / Simulation.TicksPerSecond} seconds every enemy on them, {caltrops.Radius} columns round, loses {caltrops.Damage} hit points a second " +
            $"and limps at {caltrops.Pace}% pace. Your own units walk over them unharmed, and under the fog of war the enemy does not see them. " +
            $"Scatter them on the run and whoever gives chase limps. Each scatterer then needs {caltrops.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage, needs Caltrops.)";
        _caltropsButton.Pressed += () => _control.ScatterCaltrops();
        _caltropsButton.Visible = false;
        abilities.AddChild(_caltropsButton);
        var works = _sim.Content.Combat.FieldWorks;
        int Sec(int ticks) => ticks / Simulation.TicksPerSecond;
        _digInButton = MakeToolButton("Dig in  [Ctrl+Shift+D]");
        _digInButton.Name = "dig_in";
        _digInButton.ToggleMode = false;
        _digInButton.Icon = UiIcons.Get("dig_in");
        _digInButton.TooltipText = "The selected foot soldiers stop and each throws up a field work where it stands, facing the enemy in sight " +
            $"(or the way you look): stakes ({Sec(works.StakesTicks)}s) stop riders and beasts that run onto them, hurting them and breaking their charge; " +
            $"in a trench ({Sec(works.TrenchTicks)}s) your soldiers take {works.TrenchCover}% less from shots; behind a barricade ({Sec(works.BarricadeTicks)}s) " +
            $"{works.BarricadeCover}% less from shots and {works.BarricadeGuard}% less from blows; enemies crossing them are slowed. " +
            $"In a camp ({Sec(works.CampTicks)}s) your soldiers rest as at home. Works stand {Sec(works.LastTicks)} seconds. " +
            "Set to Suited, they throw up what suits the enemy: stakes against riders, a trench against archers, a barricade otherwise. " +
            "Armies holding their ground dig in on their own.";
        _digInButton.Pressed += () => _control.DigIn();
        _digInButton.Visible = false;
        abilities.AddChild(_digInButton);
        _digKindButton = MakeToolButton("Works: suited");
        _digKindButton.Name = "dig_kind";
        _digKindButton.ToggleMode = false;
        _digKindButton.TooltipText = "What Dig in throws up: suited to the enemy, stakes, a trench, a barricade or a camp. Click for the next.";
        _digKindButton.Pressed += () => _control.CycleDigKind();
        _digKindButton.Visible = false;
        abilities.AddChild(_digKindButton);
        var glamour = _sim.Content.Combat.Glamour;
        _glamourButton = MakeToolButton("Glamour  [Ctrl+L]");
        _glamourButton.Name = "glamour";
        _glamourButton.ToggleMode = false;
        _glamourButton.Icon = UiIcons.Get("glamour");
        _glamourButton.TooltipText = $"The selected enchanters each weave {glamour.Count} illusory sprites round them, for {glamour.Mana} mana a weaving. " +
            "The enemy cannot tell them from the real thing and fights them, but they strike for nothing and fade at the first blow, " +
            $"or after {glamour.Ticks / Simulation.TicksPerSecond} seconds. Each enchanter then needs {glamour.WaitTicks / Simulation.TicksPerSecond} seconds before the next. (The Fey, needs Glamour.)";
        _glamourButton.Pressed += () => _control.WeaveGlamour();
        _glamourButton.Visible = false;
        abilities.AddChild(_glamourButton);
        var paths = _sim.Content.Combat.FairyPaths;
        _pathButton = MakeToolButton("Fairy path  [Ctrl+P]");
        _pathButton.Name = "fairy_path";
        _pathButton.Icon = UiIcons.Get("fairy_path");
        _pathButton.TooltipText = $"Click one of your fairy rings: the selected units standing within {paths.Gather} columns of another of your " +
            $"finished rings step through it and out of that one at once, up to {paths.Carry} a ring, {paths.Mana} mana each. " +
            $"The ring they went through then rests {paths.WaitTicks / Simulation.TicksPerSecond} seconds. (The Fey, needs Fairy paths.)";
        _pathButton.Pressed += () => _control.ToggleFairyPath();
        _pathButton.Visible = false;
        abilities.AddChild(_pathButton);
        var step = _sim.Content.Combat.ShadowStep;
        _stepButton = MakeToolButton("Shadow step  [Ctrl+H]");
        _stepButton.Name = "shadow_step";
        _stepButton.Icon = UiIcons.Get("shadow_step");
        _stepButton.TooltipText = $"Click a spot you have seen, up to {step.Range} columns off: the shadow caster takes itself and up to " +
            $"{step.Carry - 1} of the selected units within {step.Gather} columns of it through the shadows, and they step out there at once. " +
            "Both ends must lie out of the daylight: at dusk, by night, underground, under the trees or in the shadowed wilds. " +
            $"{step.Mana} mana; each caster then needs {step.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage, needs Shadow step.)";
        _stepButton.Pressed += () => _control.ToggleShadowStep();
        _stepButton.Visible = false;
        abilities.AddChild(_stepButton);
        var dark = _sim.Content.Combat.Darkness;
        _darkButton = MakeToolButton("Blinding dark  [Ctrl+T]");
        _darkButton.Name = "darkness";
        _darkButton.Icon = UiIcons.Get("darkness");
        _darkButton.TooltipText = $"Click a spot up to {dark.Range} columns from a shadow caster: it casts a pall of darkness there for " +
            $"{dark.Ticks / Simulation.TicksPerSecond} seconds, {dark.Radius} columns round. Enemies in it see nothing further than {dark.Sight} columns, " +
            "so their archers and casters cannot shoot out of it. Your units see in it as ever, and it counts as shadow. " +
            $"{dark.Mana} mana; each caster then needs {dark.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage, needs Blinding dark.)";
        _darkButton.Pressed += () => _control.ToggleDarkness();
        _darkButton.Visible = false;
        abilities.AddChild(_darkButton);
        var sleep = _sim.Content.Combat.Slumber;
        _sleepButton = MakeToolButton("Enchanted sleep  [Ctrl+Q]");
        _sleepButton.Name = "slumber";
        _sleepButton.Icon = UiIcons.Get("slumber");
        _sleepButton.TooltipText = $"Click a spot up to {sleep.Range} columns from an enchanter: up to {sleep.Most} enemy units within " +
            $"{sleep.Radius} columns of it fall asleep for {sleep.Ticks / Simulation.TicksPerSecond} seconds, and neither walk, fight nor work. " +
            "Anything that hurts a sleeper wakes it. Heroes, ships and machines do not sleep. " +
            $"{sleep.Mana} mana; each enchanter then needs {sleep.WaitTicks / Simulation.TicksPerSecond} seconds. (The Fey, needs Enchanted sleep.)";
        _sleepButton.Pressed += () => _control.ToggleSlumber();
        _sleepButton.Visible = false;
        abilities.AddChild(_sleepButton);
        var curse = _sim.Content.Combat.Curse;
        _curseButton = MakeToolButton("Curse of ruin  [Ctrl+R]");
        _curseButton.Name = "curse";
        _curseButton.Icon = UiIcons.Get("curse");
        _curseButton.TooltipText = $"Click an enemy building up to {curse.Range} columns from a shadow caster: it curses it for " +
            $"{curse.Ticks / Simulation.TicksPerSecond} seconds. Every blow, shot and blast on it deals {curse.More}% more, and its owner cannot repair it. " +
            $"{curse.Mana} mana; each caster then needs {curse.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage, needs Curse of ruin.)";
        _curseButton.Pressed += () => _control.ToggleCurse();
        _curseButton.Visible = false;
        abilities.AddChild(_curseButton);
        var ward = _sim.Content.Combat.Ward;
        _wardButton = MakeToolButton("Rune of warding  [Ctrl+O]");
        _wardButton.Name = "ward";
        _wardButton.Icon = UiIcons.Get("ward_rune");
        _wardButton.TooltipText = $"Click a spot up to {ward.Range} columns from a runesmith: it carves a rune of warding there that glows for " +
            $"{ward.Ticks / Simulation.TicksPerSecond} seconds, {ward.Radius} columns round. Every blow and shot landing on your units (or an ally's) " +
            $"standing on it deals {ward.Cut}% less. Enemies on it are not warded, and two runes do not add up. " +
            $"{ward.Mana} mana; each runesmith then needs {ward.WaitTicks / Simulation.TicksPerSecond} seconds. (Dwarves, needs Runes of warding.)";
        _wardButton.Pressed += () => _control.ToggleWard();
        _wardButton.Visible = false;
        abilities.AddChild(_wardButton);
        _autoCastButton = MakeToolButton("Auto-cast: on  [J]");
        _autoCastButton.Name = "auto_cast";
        _autoCastButton.ToggleMode = false;
        _autoCastButton.TooltipText = AutoCastTip;
        _autoCastButton.Pressed += () => _control.ToggleAutoCast();
        _autoCastButton.Visible = false;
        // Beside Set fire rather than a row of its own, so a selection with casters neither grows the panel up over the
        // build panel nor wider over the ground (added to that row below, once Set fire is made).
        _autoCastButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var cave = _sim.Content.Combat.CaveIn;
        _caveInButton = MakeToolButton("Bring down the roof  [Shift+N]");
        _caveInButton.Name = "cave_in";
        _caveInButton.Icon = UiIcons.Get("cave_in");
        _caveInButton.TooltipText = $"Click a spot in a tunnel or cave up to {cave.Range} columns from a sapper, more than {cave.Radius} from where it stands: " +
            $"it knocks the props out and the roof comes down {cave.Radius} columns round, crushing whoever is under it and choking the way " +
            $"with rubble. Only a roof at most {cave.Reach} levels over the floor comes down. Each sapper then needs " +
            $"{cave.WaitTicks / Simulation.TicksPerSecond} seconds. (Dwarves, needs Bring down the roof.)";
        _caveInButton.Pressed += () => _control.ToggleCaveIn();
        _caveInButton.Visible = false;
        abilities.AddChild(_caveInButton);
        _undermineButton = MakeToolButton("Undermine  [Shift+M]");
        _undermineButton.Name = "undermine";
        // No icon, like Dig an area beside it: an icon makes the row taller, and the panel would grow up over the build panel.
        _undermineButton.TooltipText = "Click an enemy wall, gate or tower: the selected sappers dig a mine gallery under it from outside, " +
            $"prop it with timber ({EconomySystem.PropWood} wood a prop) and, once it is dug, fire the props. {EconomySystem.PropBurnTicks / Simulation.TicksPerSecond} " +
            "seconds later they burn through and the wall above comes down. The defenders may hear the digging: if they break into the gallery, " +
            "or water gets in, the props are spoilt. Up to " + EconomySystem.GalleryCrew + " sappers dig one gallery.";
        _undermineButton.Pressed += () => _control.ToggleUndermine();
        _undermineButton.Visible = false;
        _undermineButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _digRow.AddChild(_undermineButton);
        var sabotage = _sim.Content.Combat.Sabotage;
        _sabotageButton = MakeToolButton("Sabotage  [Ctrl+N]");
        _sabotageButton.Name = "sabotage";
        _sabotageButton.Icon = UiIcons.Get("sabotage");
        _sabotageButton.TooltipText = $"Click an enemy building: the selected saboteurs slip in and work {sabotage.Ticks / Simulation.TicksPerSecond} seconds " +
            $"to wreck its works while no soldier of its owner's stands within {sabotage.Guard} columns. Then it trains, researches, smelts and " +
            $"makes nothing for {sabotage.StallTicks / Simulation.TicksPerSecond} seconds, and {sabotage.Spoil}% of the goods in it spoil. Not walls, " +
            $"gates, towers or bridges. Each saboteur then needs {sabotage.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage's kunoichi and shinobi, needs Saboteurs.)";
        _sabotageButton.Pressed += () => _control.ToggleSabotage();
        _sabotageButton.Visible = false;
        abilities.AddChild(_sabotageButton);
        var climb = _sim.Content.Combat.Climb;
        _climbButton = MakeToolButton("Climb  [Ctrl+K]");
        _climbButton.Name = "climb";
        _climbButton.Icon = UiIcons.Get("climb");
        _climbButton.TooltipText = $"Click the top of a wall, gate, tower or cliff: the selected climbers walk to the foot of it and climb its face, " +
            $"2 to {climb.Height} levels, {climb.TicksPerLevel / (float)Simulation.TicksPerSecond:0.#} seconds a level, with no ladder. Click the ground below to climb down. " +
            "One that is hit while climbing lets go and fights. Up on a wall, send them on and they climb down the side they are going to. " +
            "(Clan Kage's kunoichi, shinobi and shuriken throwers, needs Wall climbing.)";
        _climbButton.Pressed += () => _control.ToggleClimb();
        _climbButton.Visible = false;
        abilities.AddChild(_climbButton);
        var cut = _sim.Content.Combat.CutRoads;
        _cutRoadButton = MakeToolButton("Cut road  [Ctrl+D]");
        _cutRoadButton.Name = "cut_road";
        _cutRoadButton.Icon = UiIcons.Get("cut_road");
        _cutRoadButton.TooltipText = $"Click a road: the selected cutters walk onto it and work {cut.Ticks / Simulation.TicksPerSecond} seconds while no enemy soldier " +
            $"stands within {cut.Guard} columns. Then the road {cut.Radius} columns round them is torn up into stone rubble, walked at half pace until " +
            $"it is cleared and laid again. Each cutter then needs {cut.WaitTicks / Simulation.TicksPerSecond} seconds. (Clan Kage's kunoichi and shinobi, needs Cut roads.)";
        _cutRoadButton.Pressed += () => _control.ToggleCutRoad();
        _cutRoadButton.Visible = false;
        abilities.AddChild(_cutRoadButton);

        _moltButton = MakeToolButton("Molt  [Ctrl+M]");
        _moltButton.Name = "molt";
        _moltButton.ToggleMode = false;
        _moltButton.Icon = UiIcons.Get("molt");
        _moltButton.TooltipText = "The selected hive units hurt down to a quarter of their life or less shed their shells: each stands still and " +
                                  "heals back to full over a few seconds, then stays soft for a while (no armour, hit harder, slower). Pull them back first.";
        _moltButton.Pressed += () => _control.Molt();
        _moltButton.Visible = false;
        abilities.AddChild(_moltButton);

        _stampedeButton = MakeToolButton("Stampede  [Ctrl+S]");
        _stampedeButton.Name = "stampede";
        _stampedeButton.Icon = UiIcons.Get("paw");
        _stampedeButton.TooltipText = "Drag a line: the beasts in this pen burst out, run to its start and on along it. Every beast that runs into an enemy " +
                                      "tramples it (damage, and it is knocked down for a moment); they smash palisades and wooden buildings in their way, " +
                                      "and stone stops them. Afterwards they are tired and slow for a while.";
        _stampedeButton.Pressed += () => _control.ToggleStampede();
        _stampedeButton.Visible = false;
        abilities.AddChild(_stampedeButton);

        _gazeButton = MakeToolButton("Gaze  [Ctrl+G]");
        _gazeButton.Name = "gaze";
        _gazeButton.Icon = UiIcons.Get("lens");
        _gazeButton.Pressed += () => _control.ToggleGaze();
        _gazeButton.Visible = false;
        abilities.AddChild(_gazeButton);

        _letOutButton = MakeToolButton("Let the beasts out");
        _letOutButton.Name = "pen_let_out";
        _letOutButton.ToggleMode = false;
        _letOutButton.Icon = UiIcons.Get("paw");
        _letOutButton.TooltipText = "The beasts kept in this pen are let out, free to take orders and fight. Right-click the pen with beasts selected to send them back in.";
        _letOutButton.Pressed += () => _control.LetOut();
        _letOutButton.Visible = false;
        abilities.AddChild(_letOutButton);

        _fellButton = MakeToolButton("Fell tree  [Ctrl+X]");
        _fellButton.Name = "fell_tree";
        _fellButton.Icon = UiIcons.Get("pick");
        _fellButton.TooltipText = "Press on a tree, then drag the way it should fall, for the selected militia to fell it that way. " +
                                  "It comes down hard on whatever is there: units take heavy damage and buildings are hit. " +
                                  "A trunk that lands across a gap or a stream of one or two blocks lies there as a log bridge until it is cleared, " +
                                  "and its wood lies where it fell.";
        _fellButton.Toggled += _ => _control.ToggleFell();
        _fellButton.Visible = false;
        abilities.AddChild(_fellButton);

        _prospectButton = MakeToolButton("Sound for ore  [Ctrl+Z]");
        _prospectButton.Name = "prospect";
        _prospectButton.Icon = UiIcons.Get("iron_ore");
        _prospectButton.TooltipText = "Click a spot for the selected foremen to sound the ground there. After a few seconds every " +
                                      "block of iron ore, coal, gold and crystal round the spot, however deep, shows through the ground.";
        _prospectButton.Toggled += _ => _control.ToggleProspect();
        _prospectButton.Visible = false;
        abilities.AddChild(_prospectButton);

        _kindleButton = MakeToolButton("Set fire  [Ctrl+I]");
        _kindleButton.Name = "set_fire";
        _kindleButton.Icon = UiIcons.Get("flame");
        _kindleButton.TooltipText = "Click a tree for the selected workers or soldiers to set it alight. In dry weather the fire spreads " +
                                    "through the trees round it, burning the units beside it and scorching wooden buildings; rain puts it out, " +
                                    "and a wet spell leaves the woods slow to catch. Nothing can be set alight in rain or a storm. " +
                                    "Burnt trees leave charred stumps that workers dig for charcoal (coal).";
        _kindleButton.Toggled += _ => _control.ToggleKindle();
        _kindleButton.Visible = false;
        _kindleButton.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _fireRow = new HBoxContainer { Visible = false };
        _fireRow.AddThemeConstantOverride("separation", 4);
        _fireRow.AddChild(_kindleButton);
        _fireRow.AddChild(_autoCastButton);
        column.AddChild(_fireRow);

        _tameRow = new HBoxContainer { Visible = false };
        _tameRow.AddThemeConstantOverride("separation", 4);
        _tameLabel = MakeLabel("", 13);
        _tameLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _tameLabel.CustomMinimumSize = new Vector2(170, 0);
        _tameRow.AddChild(_tameLabel);
        _rideButton = MakeToolButton("Ride");
        _rideButton.Name = "tame_ride";
        _rideButton.ToggleMode = false;
        _rideButton.Pressed += () => _control.TameSelected(TameChoice.Ride);
        _tameRow.AddChild(_rideButton);
        _recruitButton = MakeToolButton("Recruit");
        _recruitButton.Name = "tame_recruit";
        _recruitButton.ToggleMode = false;
        _recruitButton.CustomMinimumSize = new Vector2(90, 0);
        _recruitButton.TooltipText = "It joins your army as it is, at half its hit points. You keep only so many tamed beasts at once (tameMost in the faction data, 6 for the Orcs).";
        _recruitButton.Pressed += () => _control.TameSelected(TameChoice.Recruit);
        _tameRow.AddChild(_recruitButton);
        column.AddChild(_tameRow);

        // Prisoners (Units/PrisonerSystem.cs): your choice for the ones you hold, or buying your own back.
        _prisonerRow = new HBoxContainer { Visible = false };
        _prisonerRow.AddThemeConstantOverride("separation", 4);
        _prisonerLabel = MakeLabel("", 13);
        _prisonerLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _prisonerLabel.CustomMinimumSize = new Vector2(170, 0);
        _prisonerRow.AddChild(_prisonerLabel);
        Button PrisonerButton(string text, string name, PrisonerChoice choice, string tip)
        {
            var b = MakeToolButton(text);
            b.Name = name;
            b.ToggleMode = false;
            b.TooltipText = tip;
            b.Pressed += () => _control.ChoosePrisoners(choice);
            _prisonerRow.AddChild(b);
            return b;
        }
        _ransomButton = PrisonerButton("Ransom", "prisoner_ransom", PrisonerChoice.Ransom,
            $"It goes home and its side pays you {PrisonerSystem.RansomPercent}% of what it cost to train ({PrisonerSystem.RansomPerRank}% more for each veteran rank).");
        _workButton = PrisonerButton("Put to work", "prisoner_work", PrisonerChoice.Work,
            $"It works at your town hall: {PrisonerSystem.WorkYield} wood or stone every {PrisonerSystem.WorkTicks / Simulation.TicksPerSecond} seconds. One you leave waiting is put to work.");
        _winOverButton = PrisonerButton("Win over", "prisoner_win_over", PrisonerChoice.WinOver,
            $"Held at your town hall for {PrisonerSystem.WinOverTicks / Simulation.TicksPerSecond} seconds, it comes over to your side at half its health.");
        _releaseButton = PrisonerButton("Let go", "prisoner_release", PrisonerChoice.Release, "It goes home for nothing.");
        column.AddChild(_prisonerRow);
        abilities = AbilityGrid(column);

        _denButton = MakeToolButton("Use the den");
        _denButton.Name = "den_use";
        _denButton.ToggleMode = false;
        _denButton.Visible = false;
        _denButton.Pressed += () => _control.UseDen();
        abilities.AddChild(_denButton);

        _ruinButton = MakeToolButton("Search the ruin");
        _ruinButton.Name = "ruin_search";
        _ruinButton.Icon = UiIcons.Get("ruin");
        _ruinButton.ToggleMode = false;
        _ruinButton.Visible = false;
        _ruinButton.Pressed += () => _control.SearchRuin();
        abilities.AddChild(_ruinButton);

        _bandButton = MakeToolButton("Welcome the band");
        _bandButton.Name = "band_welcome";
        _bandButton.Icon = UiIcons.Get("band");
        _bandButton.ToggleMode = false;
        _bandButton.Visible = false;
        _bandButton.Pressed += () => _control.WelcomeBand();
        abilities.AddChild(_bandButton);
        _companyButton = MakeToolButton("Hire the company");
        _companyButton.Name = "company_hire";
        _companyButton.Icon = UiIcons.Get("company");
        _companyButton.ToggleMode = false;
        _companyButton.Visible = false;
        _companyButton.Pressed += () => _control.HireCompany();
        abilities.AddChild(_companyButton);

        _questButton = MakeToolButton("Hear the quest");
        _questButton.Name = "quest_hear";
        _questButton.Icon = UiIcons.Get("quest");
        _questButton.ToggleMode = false;
        _questButton.Visible = false;
        _questButton.Pressed += () => _control.HearQuest();
        abilities.AddChild(_questButton);

        _sluiceButton = MakeToolButton("Open the sluice");
        _sluiceButton.Name = "dam_sluice";
        _sluiceButton.Icon = UiIcons.Get("dam");
        _sluiceButton.ToggleMode = false;
        _sluiceButton.Visible = false;
        _sluiceButton.Pressed += () => _control.ToggleSluice();
        abilities.AddChild(_sluiceButton);
        _salvageButton = MakeToolButton("Take down");
        _salvageButton.Name = "salvage";
        _salvageButton.Icon = UiIcons.Get("hammer");
        _salvageButton.ToggleMode = false;
        _salvageButton.Visible = false;
        _salvageButton.Pressed += () => _control.ToggleSalvage();
        abilities.AddChild(_salvageButton);
        _harvestEarlyButton = MakeToolButton("Harvest early");
        _harvestEarlyButton.Name = "harvest_early";
        _harvestEarlyButton.Icon = UiIcons.Get("food");
        _harvestEarlyButton.ToggleMode = false;
        _harvestEarlyButton.Visible = false;
        _harvestEarlyButton.Pressed += () => _control.HarvestEarly();
        abilities.AddChild(_harvestEarlyButton);

        _unloadButton = MakeToolButton("Put ashore");
        _unloadButton.Name = "ship_unload";
        _unloadButton.Icon = UiIcons.Get("ship");
        _unloadButton.ToggleMode = false;
        _unloadButton.Visible = false;
        _unloadButton.Pressed += () => _control.Unload();
        abilities.AddChild(_unloadButton);

        _fishButton = MakeToolButton("Go fishing");
        _fishButton.Name = "go_fishing";
        _fishButton.Icon = UiIcons.Get("fish");
        _fishButton.ToggleMode = false;
        _fishButton.Visible = false;
        _fishButton.Pressed += () => _control.GoFishing();
        abilities.AddChild(_fishButton);

        _seaWatchButton = MakeToolButton("Sea watch");
        _seaWatchButton.Name = "sea_watch";
        _seaWatchButton.Icon = UiIcons.Get("ship");
        _seaWatchButton.ToggleMode = false;
        _seaWatchButton.Visible = false;
        _seaWatchButton.Pressed += () => _control.ToggleSeaWatch();
        abilities.AddChild(_seaWatchButton);

        // Fleet goals (BoatSystem.Fleet.cs): each starts a click tool for its spot (Support: the army).
        (_blockadeButton, _raidButton, _supportButton) = (FleetButton("Blockade", "fleet_blockade", SeaDuty.Blockade),
            FleetButton("Raid", "fleet_raid", SeaDuty.Raid), FleetButton("Support army", "fleet_support", SeaDuty.Support));
        foreach (var b in new[] { _blockadeButton, _raidButton, _supportButton }) abilities.AddChild(b);

        _bloomButton = MakeToolButton("Dusk Bloom [,]");
        _bloomButton.Name = "dusk_bloom";
        _bloomButton.Icon = UiIcons.Get("dusk_bloom");
        _bloomButton.ToggleMode = false;
        _bloomButton.Visible = false;
        _bloomButton.Pressed += () => _control.Bloom();
        abilities.AddChild(_bloomButton);

        _earthWallButton = MakeToolButton("Earth Wall  [Shift+Y]");
        _earthWallButton.Name = "earth_wall";
        _earthWallButton.Icon = UiIcons.Get("earth_wall");
        _earthWallButton.Visible = false;
        _earthWallButton.Pressed += () => _control.ToggleEarthWall();
        abilities.AddChild(_earthWallButton);

        _iceBridgeButton = MakeToolButton("Ice Bridge  [Shift+']");
        _iceBridgeButton.Name = "ice_bridge";
        _iceBridgeButton.Icon = UiIcons.Get("ice_bridge");
        _iceBridgeButton.Visible = false;
        _iceBridgeButton.Pressed += () => _control.ToggleIceBridge();
        abilities.AddChild(_iceBridgeButton);

        _chasmButton = MakeToolButton("Chasm  [Shift+Z]");
        _chasmButton.Name = "chasm";
        _chasmButton.Icon = UiIcons.Get("chasm");
        _chasmButton.Visible = false;
        _chasmButton.Pressed += () => _control.ToggleChasm();
        abilities.AddChild(_chasmButton);

        _growForestButton = MakeToolButton("Grow Forest  [Shift+L]");
        _growForestButton.Name = "grow_forest";
        _growForestButton.Icon = UiIcons.Get("grow_forest");
        _growForestButton.Visible = false;
        _growForestButton.Pressed += () => _control.ToggleGrowForest();
        abilities.AddChild(_growForestButton);
        _floodButton = MakeToolButton("Flood  [Ctrl+Y]");
        _floodButton.Name = "flood";
        _floodButton.Icon = UiIcons.Get("flood");
        _floodButton.Visible = false;
        _floodButton.Pressed += () => _control.ToggleFlood();
        abilities.AddChild(_floodButton);

        _cityBox = new VBoxContainer { Visible = false };
        _cityBox.AddThemeConstantOverride("separation", 4);
        _hireRow = new HBoxContainer();
        _hireRow.AddThemeConstantOverride("separation", 4);
        _cityBox.AddChild(_hireRow);
        column.AddChild(_cityBox);
    }

    /// <summary>The selected town's buttons: a hire button per mercenary (hire_UNIT).</summary>
    private void BuildCityButtons(CityStateDef? def)
    {
        _cityFor = def;
        foreach (var (b, _) in _hireButtons) b.QueueFree();
        _hireButtons.Clear();
        if (def == null) return;
        foreach (var unit in def.Mercenaries)
        {
            var b = MakeToolButton("");
            b.Name = "hire_" + unit.Id;
            b.ToggleMode = false;
            b.TooltipText = $"{unit.Description}\nOnly whoever holds the town hires them; one steps out at the market.";
            b.Pressed += () => _control.HireAtSelectedCity(unit.Id);
            _hireRow.AddChild(b);
            _hireButtons.Add((b, unit));
        }
    }

    /// <summary>The hero skill row: which hero picks, a button per skill offered (skill_ID) and the automatic choice (auto_skills).</summary>
    private void BuildSkillRow(VBoxContainer column)
    {
        _skillRow = new HBoxContainer { Name = "skill_row", Visible = false };
        _skillRow.AddThemeConstantOverride("separation", 4);
        _skillLabel = MakeLabel("", 13);
        _skillLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        _skillLabel.CustomMinimumSize = new Vector2(170, 0);
        _skillRow.AddChild(_skillLabel);
        _autoSkillButton = MakeToolButton("Auto skills: off");
        _autoSkillButton.Name = "auto_skills";
        _autoSkillButton.TooltipText = "Let the game pick your heroes' skills as they level, by the fight each is in: fighting skills " +
                                       "with many enemies near, staying alive when hurt, leading with many of your own near.";
        _autoSkillButton.Pressed += () => _control.ToggleAutoSkills();
        _skillRow.AddChild(_autoSkillButton);
        _boldnessButton = MakeToolButton("Steady");
        _boldnessButton.Name = "hero_boldness";
        _boldnessButton.ToggleMode = false;
        _boldnessButton.TooltipText = "How boldly the selected heroes fight on their own. Steady: take on an enemy hero or boss they are a " +
                                      "match for, pull out at a third of their health. Cautious: only fights they clearly win, out at half. " +
                                      "Bold: fights they might win, out at a fifth. Off: fight as any soldier. They come back once healed; " +
                                      "your own orders always come first.";
        _boldnessButton.Pressed += () => _control.CycleHeroBoldness();
        _skillRow.AddChild(_boldnessButton);
        column.AddChild(_skillRow);
    }

    /// <summary>
    /// The hero skill row, for the first hero of yours selected: while it waits on a pick, a button per skill it is offered;
    /// otherwise only the automatic choice, while a hero is selected.
    /// </summary>
    private void RefreshSkillRow()
    {
        int player = PlayerControl.LocalPlayer;
        var u = _sim.Units;
        var heroes = _sim.Heroes;
        int hero = -1;
        foreach (int id in _control.Selected)
        {
            int i = u.IndexOf(id);
            if (i >= 0 && u.Owner[i] == player && heroes.IsHero(i)) { hero = i; break; }
        }
        _skillRow.Visible = hero >= 0;
        if (hero < 0) return;
        int level = heroes.PickLevel(hero);
        var choices = heroes.Choices(hero);
        string key = $"{u.Id[hero]}:{level}";
        if (key != _skillKey)
        {
            _skillKey = key;
            foreach (var b in _skillButtons)
            {
                _skillRow.RemoveChild(b);
                b.QueueFree();
            }
            _skillButtons.Clear();
            int heroId = u.Id[hero];
            foreach (var skill in choices)
            {
                var b = MakeToolButton(skill.Name);
                b.Name = "skill_" + skill.Id;
                b.ToggleMode = false;
                b.CustomMinimumSize = new Vector2(60, 0);
                b.TooltipText = $"{skill.Name} ({SkillKindName(skill.Kind)}): {skill.Description}";
                string id = skill.Id;
                b.Pressed += () => _control.LearnSkill(heroId, id);
                _skillRow.AddChild(b);
                _skillRow.MoveChild(b, _skillRow.GetChildCount() - 2); // before the automatic choice
                _skillButtons.Add(b);
            }
        }
        var def = _sim.Content.Units[u.Def[hero]];
        _skillLabel.Text = level > 0 ? $"{def.Name} reached level {level}, pick a skill:" : $"{def.Name}, hero level {heroes.Level(hero)}:";
        bool auto = heroes.Auto(player);
        _autoSkillButton.Text = auto ? "Auto skills: on" : "Auto skills: off";
        _autoSkillButton.SetPressedNoSignal(auto);
        _boldnessButton.Text = BoldnessName(u.Boldness[hero]);
    }

    /// <summary>A hero's boldness as its button says it.</summary>
    public static string BoldnessName(HeroBoldness b) => b switch
    {
        HeroBoldness.Cautious => "Cautious",
        HeroBoldness.Bold => "Bold",
        HeroBoldness.Off => "Tactics: off",
        _ => "Steady",
    };

    /// <summary>What a kind of hero skill is, in a word or two, for tooltips and the unit panel.</summary>
    public static string SkillKindName(HeroSkillKind kind) => kind switch
    {
        HeroSkillKind.Strikes => "strikes several",
        HeroSkillKind.Finisher => "finishing blow",
        HeroSkillKind.Lifesteal => "lifesteal",
        HeroSkillKind.SecondWind => "second wind",
        HeroSkillKind.Warcry => "warcry",
        HeroSkillKind.Dread => "dread",
        _ => "aura",
    };

    /// <summary>For a hero: its level, renown toward the next and the skills it has learned (HeroSystem).</summary>
    private string DescribeHero(int i)
    {
        var heroes = _sim.Heroes;
        if (!heroes.IsHero(i)) return "";
        int level = heroes.Level(i), next = heroes.NextLevelRenown(i);
        var text = new StringBuilder($"\nHero level {level}    renown {_sim.Units.Renown[i]}");
        if (next > 0) text.Append($" / {next} for level {level + 1}");
        var learned = new List<string>();
        for (int l = 2; l <= HeroSystem.MaxLevel; l++)
            if (heroes.LearnedAt(i, l) is { } s) learned.Add(s.Name);
        if (learned.Count > 0) text.Append("    skills: ").Append(string.Join(", ", learned));
        if (heroes.PickLevel(i) > 0) text.Append("    a skill to pick!");
        // In a duel (CombatSystem.Duels.cs): with whom.
        if (_sim.Combat.DuelFoe(i) is var foe and >= 0)
            text.Append($"\nIn a duel with the enemy {_sim.Content.Units[_sim.Units.Def[foe]].Name.ToLowerInvariant()}: a move or stop order walks out of it, yielding");
        // Its relics (up to three), and what the powers of hero relics do in a fight (CombatSystem.Relics.cs).
        var borne = _sim.RelicsOf(i);
        text.Append($"\nRelics {borne.Count}/{Simulation.HeroRelicSlots}");
        foreach (var r in borne)
            text.Append(r.Power is { } p ? $"    {r.Name} ({PowerText(i, p)})" : $"    {r.Name}");
        return text.ToString();
    }

    /// <summary>What a hero relic's power does, in a few words, and whether it is ready.</summary>
    private string PowerText(int i, RelicPowerDef p)
    {
        var u = _sim.Units;
        long tick = _sim.Tick;
        string Wait(long ready) => ready > tick ? $", ready in {(ready - tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s" : "";
        return p.Kind switch
        {
            RelicPowerKind.Quake => "a felling blow shakes the ground" + Wait(u.QuakeReady[i]),
            RelicPowerKind.Ward => "turns a blow aside" + Wait(u.WardReady[i]),
            RelicPowerKind.Veil => _sim.Combat.RelicVeiled(i) ? "hides those by it: hidden" : "hides those by it",
            RelicPowerKind.Thorns => $"cuts melee strikers for {p.Percent}%",
            RelicPowerKind.Petrify => $"each blow turns {p.Percent}% of a foe to stone",
            _ => u.HornLeft[i] > 0 ? "sounding the charge" : "sounds the charge" + Wait(u.HornReady[i]),
        };
    }

    /// <summary>The evolve buttons for one type of selected unit: what they are, a button per form, and the form they take on their own.</summary>
    private sealed record EvolveRow(UnitDef Unit, HBoxContainer Box, Label Label, List<(Button Button, UnitDef Form)> Forms, Button Auto);

    /// <summary>One row per type: a label, a button per form (evolve_ID) and the automatic choice (auto_evolve_ID).</summary>
    private void BuildEvolveRows(List<UnitDef> types, string key)
    {
        _evolveKey = key;
        foreach (var row in _evolveRows)
        {
            _evolveBox.RemoveChild(row.Box);
            row.Box.QueueFree();
        }
        _evolveRows.Clear();
        foreach (var unit in types)
        {
            var box = new HBoxContainer();
            box.AddThemeConstantOverride("separation", 4);
            var label = MakeLabel("", 13);
            label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            label.CustomMinimumSize = new Vector2(170, 0); // so the rows' buttons line up
            box.AddChild(label);
            var forms = new List<(Button, UnitDef)>();
            foreach (var form in unit.Forms)
            {
                var b = MakeToolButton(form.Name);
                b.Name = "evolve_" + form.Id;
                b.ToggleMode = false;
                b.CustomMinimumSize = new Vector2(60, 0);
                b.TooltipText = FormTooltip(unit, form);
                b.Pressed += () => _control.EvolveSelected(form.Id);
                box.AddChild(b);
                forms.Add((b, form));
            }
            var auto = MakeToolButton("");
            auto.Name = "auto_evolve_" + unit.Id;
            auto.CustomMinimumSize = new Vector2(60, 0);
            auto.TooltipText = $"The form all your {Plural(unit.Name).ToLowerInvariant()}, now and later, take on their own " +
                               "once they have the experience. Click for the next choice.";
            auto.Pressed += () => _control.CycleAutoEvolve(unit.Id);
            box.AddChild(auto);
            _evolveBox.AddChild(box);
            _evolveRows.Add(new EvolveRow(unit, box, label, forms, auto));
        }
    }

    /// <summary>A form's description, then what it gains and gives up against the type it evolves from.</summary>
    private static string FormTooltip(UnitDef from, UnitDef form)
    {
        var lines = new List<string>();
        if (form.Description.Length > 0) lines.Add(form.Description);
        void Change(string what, string a, string b)
        {
            if (a != b) lines.Add($"{what}: {a} to {b}");
        }
        Change("Role", RoleName(from.Role), RoleName(form.Role));
        if (from.Role == UnitRole.Worker && form.Role != UnitRole.Worker) lines.Add("No longer gathers, builds or farms");
        Change("Hit points", $"{from.MaxHp}", $"{form.MaxHp}");
        Change("Damage", $"{from.Damage}", $"{form.Damage}");
        Change("Time between hits", Seconds(from.AttackTicks), Seconds(form.AttackTicks));
        Change("Range", Number(from.Range), Number(form.Range));
        Change("Blast", Number(from.Splash), Number(form.Splash));
        Change("Sight", Number(from.Sight), Number(form.Sight));
        Change("Speed", Number(from.Speed), Number(form.Speed));
        Change("Work speed", $"{from.WorkPercent}%", $"{form.WorkPercent}%");
        if (form.Heal > 0 && (form.Heal != from.Heal || form.HealTicks != from.HealTicks || form.HealRange != from.HealRange))
            lines.Add($"Heals the most hurt ally within {Number(form.HealRange)} blocks by {form.Heal} hit points every {Seconds(form.HealTicks)}");
        foreach (var role in Enum.GetValues<UnitRole>())
            if (form.WeaknessTo(role) != from.WeaknessTo(role))
                lines.Add($"Takes {form.WeaknessTo(role)}% more damage from {RoleName(role)} attacks");
        if (form.Hero && !from.Hero) lines.Add("A hero: you can have only one at a time, and it never breaks and runs");
        if (form.Rally > Fix64.Zero && (form.Steady > 0 || form.Inspire > 1)
            && (form.Rally != from.Rally || form.Steady != from.Steady || form.Inspire != from.Inspire))
            lines.Add($"Steadies your units within {Number(form.Rally)} blocks: they lose {form.Steady}% less morale to deaths " +
                      $"and get {form.Inspire} back a second instead of 1");
        if (form.Rally > Fix64.Zero && form.Volley > 0 && (form.Rally != from.Rally || form.Volley != from.Volley))
            lines.Add($"Calls the volleys: your ranged units within {Number(form.Rally)} blocks deal {form.Volley}% more damage");
        if (form.Rally > Fix64.Zero && form.Spur > 0 && (form.Rally != from.Rally || form.Spur != from.Spur))
            lines.Add($"Leads the charge: your riders within {Number(form.Rally)} blocks move {form.Spur}% faster");
        if (form.Rally > Fix64.Zero && form.Undermine > 0 && (form.Rally != from.Rally || form.Undermine != from.Undermine))
            lines.Add($"Works the breach: your sappers within {Number(form.Rally)} blocks hit buildings and dig {form.Undermine}% faster");
        if (form.Rally > Fix64.Zero && form.Quicken > 0 && (form.Rally != from.Rally || form.Quicken != from.Quicken))
            lines.Add($"Quickens the spells: your casters within {Number(form.Rally)} blocks are ready to cast again {form.Quicken}% sooner");
        if (form.Rally > Fix64.Zero && form.Hasten > 0 && (form.Rally != from.Rally || form.Hasten != from.Hasten))
            lines.Add($"Drives the work: your workers within {Number(form.Rally)} blocks gather, build and farm {form.Hasten}% faster");
        if (form.Rally > Fix64.Zero && form.Mire > 0 && (form.Rally != from.Rally || form.Mire != from.Mire))
            lines.Add($"Carries the mire: your brood within {Number(form.Rally)} blocks regenerate {form.Mire}% faster, as if in the water");
        if (form.Greening is { } green && from.Greening == null)
            lines.Add($"The wood answers it: while it stands still a tree springs up within {green.Radius} blocks every {green.EveryTicks / Simulation.TicksPerSecond} seconds, until {green.Most} stand there");
        var spells = new List<string>();
        if (form.EarthWall && !from.EarthWall) spells.Add("Earth Wall");
        if (form.IceBridge && !from.IceBridge) spells.Add("Ice Bridge");
        if (form.Chasm && !from.Chasm) spells.Add("Chasm");
        if (form.GrowForest && !from.GrowForest) spells.Add("Grow Forest");
        if (form.Flood && !from.Flood) spells.Add("Flood");
        if (spells.Count > 0) lines.Add("Casts " + string.Join(", ", spells));
        var lost = new List<string>();
        if (from.EarthWall && !form.EarthWall) lost.Add("Earth Wall");
        if (from.IceBridge && !form.IceBridge) lost.Add("Ice Bridge");
        if (from.Chasm && !form.Chasm) lost.Add("Chasm");
        if (from.GrowForest && !form.GrowForest) lost.Add("Grow Forest");
        if (from.Flood && !form.Flood) lost.Add("Flood");
        if (lost.Count > 0) lines.Add("No longer casts " + string.Join(", ", lost));
        return string.Join("\n", lines);
    }

    private static string RoleName(UnitRole role) => role switch
    {
        UnitRole.LineInfantry => "line infantry",
        UnitRole.HeavyInfantry => "heavy infantry",
        _ => role.ToString().ToLowerInvariant(),
    };

    private static string Number(Fix64 value) => value.ToFloat().ToString("0.##", CultureInfo.InvariantCulture);

    private static string Seconds(int ticks) =>
        ((float)ticks / Simulation.TicksPerSecond).ToString("0.##", CultureInfo.InvariantCulture) + " s";

    /// <summary>One train button per unit the building trains (the first also on U), and a repeat switch (P).</summary>
    private void BuildTrainButtons(BuildingDef? def)
    {
        _trainFor = def;
        foreach (var (button, _) in _trainButtons) button.QueueFree();
        _trainButtons.Clear();
        _repeatButton?.QueueFree();
        _repeatButton = null;
        if (def == null) return;
        foreach (var id in def.Trains)
        {
            var unit = _sim.Content.Unit(id);
            var b = MakeToolButton("");
            b.Name = "train_" + id;
            b.Icon = UiIcons.For(unit.Role, UnitRenderer.TeamColors[PlayerControl.LocalPlayer]);
            b.ToggleMode = false;
            b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            b.Pressed += () => _control.TrainAtSelected(unit.Id);
            _trainBox.AddChild(b);
            _trainButtons.Add((b, unit));
        }
        _repeatButton = MakeToolButton("Repeat training: off  [P]");
        _repeatButton.Name = "repeat_button";
        _repeatButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _repeatButton.TooltipText = "Each unit it finishes is queued again once you can pay for it";
        _repeatButton.Pressed += () => _control.ToggleRepeat();
        _trainBox.AddChild(_repeatButton);
    }

    /// <summary>
    /// "Keep stocked here": one button per good for the selected storage building's supply rules. A click
    /// steps the amount up (25, 50, 100, 200, then none), a right click steps it down.
    /// </summary>
    private void BuildSupplyRow(VBoxContainer column)
    {
        _supplyBox = new VBoxContainer { Name = "supply_box", Visible = false };
        _supplyBox.AddThemeConstantOverride("separation", 4);
        var title = MakeLabel("Keep stocked here (workers on supply duty fetch it from your other storage):", 13);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(360, 0);
        title.ThemeTypeVariation = UiStyle.Dim;
        _supplyBox.AddChild(title);
        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        _supplyBox.AddChild(grid);
        foreach (var good in Goods.All)
        {
            var g = good;
            var button = MakeToolButton("");
            button.Name = "supply_" + g.ToString().ToLowerInvariant();
            button.Icon = UiIcons.For(g);
            button.CustomMinimumSize = new Vector2(118, 0);
            button.TooltipText = $"How much {Goods.Name(g).ToLowerInvariant()} to keep here. Click for more, right click for less. " +
                                 "Automatic workers with supply on their priority list fetch it from your other storage, " +
                                 "or right click this building with workers to put them on supply duty.";
            button.Pressed += () => _control.CycleSupply(g);
            button.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                    _control.CycleSupply(g, back: true);
            };
            grid.AddChild(button);
            _supplyButtons[(int)g] = button;
        }
        column.AddChild(_supplyBox);
    }

    /// <summary>
    /// "Trade": a row per good the market trades, with its price and Buy and Sell buttons for the selected market of yours
    /// (see <see cref="ExchangeCommand"/>). Shift+click trades five lots.
    /// </summary>
    private void BuildMarketRow(VBoxContainer column)
    {
        _marketBox = new VBoxContainer { Name = "market_box", Visible = false };
        _marketBox.AddThemeConstantOverride("separation", 4);
        _marketTitle = MakeLabel("", 13);
        _marketTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _marketTitle.CustomMinimumSize = new Vector2(360, 0);
        _marketTitle.ThemeTypeVariation = UiStyle.Dim;
        _marketBox.AddChild(_marketTitle);
        var grid = new GridContainer { Columns = 6 }; // two goods a row
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 2);
        _marketBox.AddChild(grid);
        MarketDef? market = null;
        foreach (var d in _sim.Content.Buildings)
            if (d.Market != null) { market = d.Market; break; }
        if (market != null)
            foreach (var good in Goods.All)
            {
                if (market.Prices[(int)good] == 0) continue;
                var g = good;
                var price = MakeLabel("", 13);
                price.CustomMinimumSize = new Vector2(128, 0);
                grid.AddChild(price);
                var buy = MakeToolButton("Buy");
                buy.Name = "market_buy_" + g.ToString().ToLowerInvariant();
                buy.ToggleMode = false;
                buy.CustomMinimumSize = new Vector2(48, 0);
                buy.Pressed += () => _control.Exchange(g, buy: true);
                grid.AddChild(buy);
                var sell = MakeToolButton("Sell");
                sell.Name = "market_sell_" + g.ToString().ToLowerInvariant();
                sell.ToggleMode = false;
                sell.CustomMinimumSize = new Vector2(48, 0);
                sell.Pressed += () => _control.Exchange(g, buy: false);
                grid.AddChild(sell);
                _marketRows[(int)g] = (price, buy, sell);
            }

        // Standing orders (issue #433): per good a buy level and a sell level, and the gold buy orders keep.
        var ordersTitle = MakeLabel($"Orders: every {AutomationSystem.MarketOrderTicks / Simulation.TicksPerSecond} seconds the market " +
                                    "buys a lot of a good below its buy level and sells one above its sell level. Click for more, " +
                                    "right click for less.", 13);
        ordersTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        ordersTitle.CustomMinimumSize = new Vector2(360, 0);
        ordersTitle.ThemeTypeVariation = UiStyle.Dim;
        _marketBox.AddChild(ordersTitle);
        _keepGold = MakeToolButton("");
        _keepGold.Name = "market_keep_gold";
        _keepGold.ToggleMode = false;
        _keepGold.Icon = UiIcons.For(Good.Gold);
        _keepGold.CustomMinimumSize = new Vector2(160, 0);
        _keepGold.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        _keepGold.TooltipText = "Gold to keep: buy orders never spend your gold below this. Click for more, right click for less.";
        _keepGold.Pressed += () => _control.CycleMarketOrder(Good.Gold, buy: true);
        _keepGold.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                _control.CycleMarketOrder(Good.Gold, buy: true, back: true);
        };
        _marketBox.AddChild(_keepGold);
        var orders = new GridContainer { Columns = 6 }; // two goods a row
        orders.AddThemeConstantOverride("h_separation", 4);
        orders.AddThemeConstantOverride("v_separation", 2);
        _marketBox.AddChild(orders);
        if (market != null)
            foreach (var good in Goods.All)
            {
                if (market.Prices[(int)good] == 0) continue;
                var g = good;
                var name = MakeLabel(Goods.Name(g), 13);
                name.CustomMinimumSize = new Vector2(72, 0);
                orders.AddChild(name);
                Button OrderButton(bool buySide)
                {
                    var button = MakeToolButton("");
                    button.Name = $"market_order_{(buySide ? "buy" : "sell")}_" + g.ToString().ToLowerInvariant();
                    button.ToggleMode = false;
                    button.CustomMinimumSize = new Vector2(88, 0);
                    string what = Goods.Name(g).ToLowerInvariant();
                    button.TooltipText = buySide
                        ? $"Buy {what} while you have less than this: a lot every few seconds while its price is at most " +
                          $"{AutomationSystem.OrderBuyCap}% of the usual and your gold to keep allows. Click for more, right click for less."
                        : $"Sell {what} while you have more than this: a lot every few seconds, never going below it, while its " +
                          $"price is at least {AutomationSystem.OrderSellFloor}% of the usual. Click for more, right click for less.";
                    button.Pressed += () => _control.CycleMarketOrder(g, buySide);
                    button.GuiInput += e =>
                    {
                        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                            _control.CycleMarketOrder(g, buySide, back: true);
                    };
                    orders.AddChild(button);
                    return button;
                }
                var buyOrder = OrderButton(true);
                var sellOrder = OrderButton(false);
                _orderRows[(int)g] = (buyOrder, sellOrder);
            }
        column.AddChild(_marketBox);
    }

    /// <summary>Shows the trade buttons and today's prices for a finished market of yours.</summary>
    private void RefreshMarket(Building? b)
    {
        int player = PlayerControl.LocalPlayer;
        bool show = b != null && b.Owner == player && b.Def.Market != null && b.Active;
        _marketBox.Visible = show;
        if (!show) return;
        var m = b!.Def.Market!;
        var econ = _sim.Economy;
        _marketTitle.Text = $"Trade (a lot is {m.Lot}; prices in gold, buy / sell; Shift+click for 5 lots). " +
                            $"You have {econ.Stock(player, Good.Gold)} gold.";
        foreach (var g in Goods.All)
        {
            if (_marketRows[(int)g] is not { } row) continue;
            var (price, buy, sell) = row;
            int level = econ.PriceLevel(player, g);
            string trend = level > 100 ? " dear" : level < 100 ? " cheap" : "";
            price.Text = $"{Goods.Name(g)}: {econ.BuyPrice(player, m, g)} / {econ.SellPrice(player, m, g)}{trend}";
            buy.Disabled = econ.CheckExchange(player, b, g, buy: true) != ExchangeResult.Ok;
            sell.Disabled = econ.CheckExchange(player, b, g, buy: false) != ExchangeResult.Ok;
            buy.TooltipText = $"Pay {econ.BuyPrice(player, m, g)} gold for {m.Lot} {Goods.Name(g).ToLowerInvariant()}. " +
                              $"Each lot you buy raises its price by {m.Step}% of the usual, up to {m.Most}%.";
            sell.TooltipText = $"Sell {m.Lot} {Goods.Name(g).ToLowerInvariant()} for {econ.SellPrice(player, m, g)} gold. " +
                               $"Each lot you sell lowers its price by {m.Step}% of the usual, down to {m.Least}%.";
        }
        int keep = econ.BuyOrder(player, Good.Gold);
        _keepGold.Text = keep > 0 ? $"Keep {keep} gold" : "Keep gold: none";
        foreach (var g in Goods.All)
        {
            if (_orderRows[(int)g] is not { } order) continue;
            int below = econ.BuyOrder(player, g), above = econ.SellOrder(player, g);
            order.Buy.Text = below > 0 ? $"Buy < {below}" : "Buy: off";
            order.Sell.Text = above > 0 ? $"Sell > {above}" : "Sell: off";
            order.Buy.Modulate = below > 0 ? Colors.White : new Color(1, 1, 1, 0.6f);
            order.Sell.Modulate = above > 0 ? Colors.White : new Color(1, 1, 1, 0.6f);
        }
    }

    /// <summary>Two columns of ability buttons, each button half the panel wide.</summary>
    private static GridContainer AbilityGrid(VBoxContainer parent)
    {
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 4);
        parent.AddChild(grid);
        grid.ChildEnteredTree += c =>
        {
            if (c is Control control) control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        };
        return grid;
    }

    /// <summary>A row of buttons that wraps onto the next line when the panel is too narrow for them all.</summary>
    private static HFlowContainer Flow(VBoxContainer parent, string name)
    {
        var flow = new HFlowContainer { Name = name, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 4);
        flow.AddThemeConstantOverride("v_separation", 4);
        parent.AddChild(flow);
        return flow;
    }

    /// <summary>A dim heading at the start of a row of buttons ("Battle calls:").</summary>
    private static Label RowHeading(string text)
    {
        var label = MakeLabel(text, 13);
        label.ThemeTypeVariation = UiStyle.Dim;
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        label.CustomMinimumSize = new Vector2(84, 0);
        return label;
    }

    private static HBoxContainer Row(VBoxContainer parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        parent.AddChild(row);
        return row;
    }

    /// <summary>
    /// "Army" for the selected soldiers (issue #344, rules in #327): form an army of them, join the army some of them are
    /// in, or leave it; and for one army selected, its goal (each a click on the map), its fighting setup and the battle calls.
    /// </summary>
    private void BuildArmyRows(VBoxContainer column)
    {
        _armyBox = new VBoxContainer { Name = "army_box", Visible = false };
        _armyBox.AddThemeConstantOverride("separation", 4);
        column.AddChild(_armyBox);
        _armyHeadline = MakeLabel("", 14);
        _armyHeadline.Name = "army_headline";
        _armyHeadline.ThemeTypeVariation = UiStyle.Heading;
        _armyHeadline.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _armyHeadline.CustomMinimumSize = new Vector2(360, 0);
        _armyBox.AddChild(_armyHeadline);
        _armyLabel = MakeLabel("", 13);
        _armyLabel.Name = "army_label";
        _armyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _armyLabel.CustomMinimumSize = new Vector2(360, 0);
        _armyBox.AddChild(_armyLabel);
        var top = Row(_armyBox);
        _armyFormButton = MakeToolButton("Form an army  [F8]");
        _armyFormButton.Name = "army_form";
        _armyFormButton.ToggleMode = false;
        _armyFormButton.TooltipText = "The selected soldiers form an army: give it a goal and it marches and fights on its own, sends its hurt home " +
                                      "to heal and takes in reinforcements. With some of them in an army already, the rest join it.";
        _armyFormButton.Pressed += () => _control.FormArmy();
        top.AddChild(_armyFormButton);
        _armySelectButton = MakeToolButton("Select all of it");
        _armySelectButton.Name = "army_select";
        _armySelectButton.ToggleMode = false;
        _armySelectButton.CustomMinimumSize = new Vector2(110, 0);
        _armySelectButton.TooltipText = "Selects the whole army, with those on their way out to it and those home healing.";
        _armySelectButton.Pressed += () => _control.SelectWholeArmy();
        top.AddChild(_armySelectButton);
        _armyLeaveButton = MakeToolButton("Leave it");
        _armyLeaveButton.Name = "army_leave";
        _armyLeaveButton.ToggleMode = false;
        _armyLeaveButton.CustomMinimumSize = new Vector2(80, 0);
        _armyLeaveButton.TooltipText = "The selected soldiers leave their army and take your orders only. An army left with nobody is gone.";
        _armyLeaveButton.Pressed += () => _control.LeaveArmy();
        top.AddChild(_armyLeaveButton);
        // Fighting as one (ArmySystem.Joint.cs): soldiers of two or more armies selected join their armies into a host.
        _armyHostButton = MakeToolButton("Join forces");
        _armyHostButton.Name = "army_host";
        _armyHostButton.ToggleMode = false;
        _armyHostButton.CustomMinimumSize = new Vector2(110, 0);
        _armyHostButton.TooltipText = "Select soldiers of two or more armies: their armies fight as one. Give one of them Attack a town and they all go: " +
                                      $"they agree on the building to attack, each marches to a side of its own {ArmySystem.SideDistance} columns out, waits there " +
                                      "until all are in place and then they strike together, war drums beating (early if one is set upon, or after " +
                                      $"{ArmySystem.WaitSeconds} seconds). One that is losing a fight is sent help by the others near it, and armies standing " +
                                      "together count each other when they size up the enemy. With one army selected: it leaves the host and fights alone.";
        _armyHostButton.Pressed += () => _control.JoinForces();
        top.AddChild(_armyHostButton);

        _armyOrders = new VBoxContainer { Name = "army_orders" };
        _armyOrders.AddThemeConstantOverride("separation", 4);
        _armyBox.AddChild(_armyOrders);
        var goalTitle = MakeLabel("Goal (click it on the map):", 13);
        goalTitle.ThemeTypeVariation = UiStyle.Dim;
        _armyOrders.AddChild(goalTitle);
        // The goals wrap in a flow to the panel's width, so a new goal takes the next free place instead of a new row.
        var goalFlow = Flow(_armyOrders, "army_goals");
        foreach (var (goal, label, tip) in new[]
        {
            (ArmyGoal.AttackTown, "Attack a town", $"Click an enemy town: the army forms up {ArmySystem.StageDistance} columns short of it and attacks its town hall, " +
                $"then every other building of theirs within {ArmySystem.TownRadius} columns, fighting whoever comes. Then it holds the place."),
            (ArmyGoal.Hold, "Hold a place", $"Click a place: the army goes there and fights what comes; a soldier that strays more than {ArmySystem.HoldRadius} columns walks back."),
            (ArmyGoal.GuardRoad, "Guard a road", "Click one end of the road, then the other: the army walks up and down between them on patrol, fighting what it meets."),
            (ArmyGoal.RaidCaravans, "Raid caravans", $"Click a spot by a trade road: the army lies in wait there and falls on the enemy caravans and carts it sees within {ArmySystem.RaidRadius} columns."),
            (ArmyGoal.DefendTowns, "Defend the towns", $"Click where the army waits: when an enemy you can see comes within {ArmySystem.DefendRadius} columns of one of your town halls, " +
                "the army marches to that town and fights, seeing one raid off before the next. Once every town is clear it walks back to wait."),
            (ArmyGoal.GuardCaravans, "Guard caravans", $"Click where the army waits, by a trade road: when an enemy you can see comes within {ArmySystem.EscortRadius} columns of one of your " +
                $"caravans or carts within {ArmySystem.GuardReach} columns of that spot, the army marches on it and fights, seeing one attack off before the next. " +
                "Once every caravan is clear it walks back to wait."),
            (ArmyGoal.ClearLairs, "Clear the lairs", $"Click where the army waits: it clears the monster lairs you know of within {ArmySystem.HuntReach} columns of that spot, " +
                "one at a time, nearest first, and walks back to wait once every one is clear, ready for any new lair there."),
            (ArmyGoal.HuntBounties, "Hunt bounties", $"Click where the army waits: it goes after the wanted monsters within {ArmySystem.BountyReach} columns of that spot, " +
                "the richest it can beat first, for their bounty gold. It weighs each one first: its soldiers that can reach it (only shots reach a flyer) " +
                $"must outweigh the beast and the wild ones round it by half again. Too strong a monster it leaves be. Between hunts it walks back to wait."),
            (ArmyGoal.TakeSites, "Take the sites", $"Click where the army waits: it takes the ancient sites you have seen within {ArmySystem.SiteReach} columns of that spot " +
                "that you do not hold, one at a time, nearest first, standing inside each until it is yours. Once it holds them all it walks back " +
                "to wait, ready to take back any a rival takes. Only in a match won by holding the sites."),
            (ArmyGoal.Ambush, "Set an ambush", "Click the trap: a spot on a road or in a pass the enemy will come by. The army hides in cover near it (woods, bushes, " +
                "or behind a rise), each soldier in a covered spot of its own, and holds its fire. Enemies see a soldier in cover only from " +
                $"{Rts.Sim.VisionSystem.SpotSubmerged} columns, or {ArmySystem.KeenSpot} with keen eyes (riders, flyers, heroes, scouts). Once they are well " +
                $"inside the trap it strikes together: each soldier's first blow {ArmySystem.SurprisePercent}% harder and the enemy shaken. Too strong " +
                "an enemy it lets pass. Found, it fights, or slips away to other cover if it is outnumbered and its battle plan says to fall back."),
            (ArmyGoal.Waylay, "Waylay them", $"Click the ground the army watches over: an ambush that lays its own trap within {ArmySystem.WaylayReach} columns of it, " +
                "on the way your scouts and soldiers have seen the enemy walk most, or (having seen too little of them) on the way a rival would come, " +
                "by cover to hide in. It lies in wait there like any ambush, and moves the trap on its own once it is found there, once a rival has met " +
                $"it there often enough to march round it, or after {ArmySystem.WaylayIdleSeconds / 60} minutes with nothing sprung while the enemy walks elsewhere."),
            (ArmyGoal.None, "Stand down", "No goal: the army gathers where it is and waits."),
        })
        {
            var g = goal;
            var button = MakeToolButton(label);
            button.Name = "army_goal_" + (g == ArmyGoal.None ? "none" : g switch
            {
                ArmyGoal.AttackTown => "attack",
                ArmyGoal.Hold => "hold",
                ArmyGoal.GuardRoad => "road",
                ArmyGoal.DefendTowns => "defend",
                ArmyGoal.GuardCaravans => "escort",
                ArmyGoal.ClearLairs => "lairs",
                ArmyGoal.HuntBounties => "bounties",
                ArmyGoal.TakeSites => "sites",
                ArmyGoal.Ambush => "ambush",
                ArmyGoal.Waylay => "waylay",
                _ => "raid",
            });
            button.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
            button.ToggleMode = g != ArmyGoal.None;
            button.TooltipText = tip + (g == ArmyGoal.None ? "" : " A new goal also sends a retreated army out again. Right click or Esc to stop.");
            button.Pressed += () => _control.ToggleArmyGoal(g);
            goalFlow.AddChild(button);
            _armyGoalButtons.Add((button, g));
        }
        BuildStyleRow();
        // The fine controls, folded away under More: its own judgments (the siege plan, how it gets into a walled town,
        // ArmySystem.Siege.cs; adapting to the enemy, ArmySystem.Tactics.cs; learning; swapping the wounded; reading the
        // battle), how it fights, replacing its losses, and the battle plan's rules. A style sets most of them at once.
        _armyFine = new VBoxContainer { Name = "army_fine", Visible = false };
        _armyFine.AddThemeConstantOverride("separation", 4);
        _armySiegeButton = MakeToolButton("Siege plan");
        _armySiegeButton.Name = "army_siege";
        _armySiegeButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armySiegeButton.TooltipText = "On: attacking a walled town, the army works out how to get in. With a way round it simply goes in. Walled out, it picks one " +
                                       "breach (the most damaged section on the shortest way, a gate if it has rams, away from towers) and breaks it together: " +
                                       "rams and sappers at it, catapults on the towers covering it first, a few soldiers screening the engines, archers covering " +
                                       "from behind. Its siege towers roll up beside the breach, or its sappers raise a ladder, and soldiers climb over. Once the " +
                                       "breach falls the whole army pours through. Off: each soldier finds its own way in.";
        _armySiegeButton.Toggled += on => _control.SetArmySiege(on);
        // The way in under the siege plan (ArmySystem.Approach.cs): left to the army, or the player's.
        _armyWayButton = MakeToolButton("Way in: its choice");
        _armyWayButton.Name = "army_way";
        _armyWayButton.ToggleMode = false;
        _armyWayButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyWayButton.TooltipText = "How the army gets into a walled town. Its choice: it picks by what it has and sees, and tries another way when " +
                                     "one fails, telling you why. With catapults and towers covering the way in it brings the towers down first, " +
                                     "waiting out of their reach; before a thick stone wall with sappers it mines under it, props the gallery and fires it to bring the wall down; with a siege tower, or sappers and no rams, it goes over the wall; with burrowers it " +
                                     "tunnels under; otherwise it breaks through where the wall is weakest and least defended. Click to choose a way " +
                                     "yourself (break through, over the wall, under the wall, towers first, undermine): it sticks to it. Right click steps back.";
        _armyWayButton.Pressed += () => _control.CycleArmyWay();
        _armyWayButton.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) _control.CycleArmyWay(back: true);
        };
        _armyTacticsButton = MakeToolButton("Adapts");
        _armyTacticsButton.Name = "army_tactics";
        _armyTacticsButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyTacticsButton.TooltipText = "On: the army reads the enemy in front of it and fights to suit. Against mages, catapults and other area attacks it " +
                                         "spreads out; against a charge of riders it stops, faces them in a line and locks shields if it can; its riders " +
                                         "go for the enemy's casters, healers and engines; a melee army closes fast on archers instead of forming up under " +
                                         "their arrows; its archers step back from slow, heavy foes and shoot again; and against one great monster or " +
                                         "boss everyone fights it at once. Off: it fights the same way whatever it faces.";
        _armyTacticsButton.Toggled += on => _control.SetArmyTactics(on);
        _armyLearnButton = MakeToolButton("Learns");
        _armyLearnButton.Name = "army_learn";
        _armyLearnButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyLearnButton.TooltipText = "On: the army remembers which of a rival's troops did most of the killing among your soldiers, and meets them " +
                                       "sooner the next time it faces that rival: it closes on their archers sooner, braces for their riders sooner, " +
                                       "goes spread out against their mages and engines before any is in sight, and keeps its archers away from their " +
                                       "foot sooner. With Counter on, it also trains against them when none is in sight. It works through Adapts, and " +
                                       "your battle plan's rules come first. Off: it fights every rival alike.";
        _armyLearnButton.Toggled += on => _control.SetArmyLearns(on);
        _armyRotateButton = MakeToolButton("Swaps wounded");
        _armyRotateButton.Name = "army_rotate";
        _armyRotateButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyRotateButton.TooltipText = "On: in a long fight the army changes places in its line. A soldier at the front down to half its health steps " +
                                        "back when a fresh one (out of the fight, four fifths whole or better) stands near: the fresh one takes on its " +
                                        "foe, and the hurt one rests behind a healer, at your field hospital if one is near, or else a few steps behind " +
                                        "the line, until it is fit again (or its rest is up, or the enemy reaches it), then goes back in. Two pairs at " +
                                        "most change places a second, so the line holds. Badly hurt soldiers still leave to heal as before. " +
                                        "Off: each soldier fights where it stands until it is badly hurt.";
        _armyRotateButton.Toggled += on => _control.SetArmyRotates(on);
        _armyReserveButton = MakeToolButton("Holds reserve");
        _armyReserveButton.Name = "army_reserve";
        _armyReserveButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyReserveButton.TooltipText = $"On: an army of {ArmySystem.ReserveFrom} or more holds back its fastest soldiers (riders and the like, a quarter of " +
                                         "it at most) as a reserve that trails behind the line. Once the enemy is drawn into the fight, or the line is " +
                                         "worn down, the reserve swings round to their flank or rear and falls on them with drums, shaking their morale. " +
                                         "A gold flag marks where it is going. Against a stronger enemy coming at it the reserve stays in the line, and " +
                                         "an army with no soldiers faster than its line holds none. Off: the whole army fights as one.";
        _armyReserveButton.Toggled += on => _control.SetArmyReserve(on);
        // How it fights: formation, stance and fall back, wrapped to the panel's width.
        var judgment = Flow(_armyFine, "army_judgment");
        judgment.AddChild(RowHeading("Its judgment:"));
        var setup = Flow(_armyFine, "army_setup");
        setup.AddChild(RowHeading("How it fights:"));
        _armyFormationButton = MakeToolButton("Formation");
        _armyFormationButton.Name = "army_formation";
        _armyFormationButton.CustomMinimumSize = new Vector2(SetupButtonWidth, 0);
        _armyFormationButton.TooltipText = "On: it marches as a line across its way, melee in front and ranged behind, at the pace of the slowest. Off: each walks on its own.";
        _armyFormationButton.Toggled += on =>
        {
            if (_control.SelectedArmy() is { } a) _control.SetArmySetup(on, a.Stance, a.FallBack);
        };
        setup.AddChild(_armyFormationButton);
        _armyStanceButton = MakeToolButton("Stance");
        _armyStanceButton.Name = "army_stance";
        _armyStanceButton.ToggleMode = false;
        _armyStanceButton.CustomMinimumSize = new Vector2(SetupButtonWidth, 0);
        _armyStanceButton.TooltipText = "The stance every soldier of the army takes: aggressive (chases what it sees), hold (fights only what it reaches) " +
                                        "or retreat (walks home once badly hurt).";
        _armyStanceButton.Pressed += () => _control.CycleArmyStance();
        setup.AddChild(_armyStanceButton);
        _armyFallBackButton = MakeToolButton("Fall back");
        _armyFallBackButton.Name = "army_fall_back";
        _armyFallBackButton.ToggleMode = false;
        _armyFallBackButton.CustomMinimumSize = new Vector2(SetupButtonWidth, 0);
        _armyFallBackButton.TooltipText = "When the whole army falls back: once its hit points are down to this share of its full strength it walks home without " +
                                          $"fighting, and goes out again at {ArmySystem.ResumePercent}%. A soldier down to a third goes home to heal on its own either way.";
        _armyFallBackButton.Pressed += () => _control.CycleArmyFallBack();
        setup.AddChild(_armyFallBackButton);
        _armyKeepButton = MakeToolButton("Keep strength");
        _armyKeepButton.Name = "army_keep";
        _armyKeepButton.CustomMinimumSize = new Vector2(SetupButtonWidth, 0);
        _armyKeepButton.TooltipText = "On: the army is kept at the soldiers it has now. The buildings you rally to it (Reinforce army on a barracks) train " +
                                      "each one it loses again, the same kind, one at a time while you can pay and have room in the houses, and send them out " +
                                      "to it. Soldiers you add to the army or take out of it change what it is kept at. A kept army that loses everyone is built up again.";
        _armyKeepButton.Toggled += on => _control.SetArmyKeep(on);
        _armyCounterButton = MakeToolButton("Counter");
        _armyCounterButton.Name = "army_counter";
        _armyCounterButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyCounterButton.TooltipText = "On: the army is kept up to strength, and each soldier it loses is trained again as the kind that best beats the " +
                                         "enemies you have seen lately (spearmen against riders, riders against archers, archers against spear lines), " +
                                         "at the buildings you rally to it, while you can pay and have room. With no such enemy seen, losses are trained in kind.";
        _armyCounterButton.Toggled += on => _control.SetArmyCounters(on);
        judgment.AddChild(_armySiegeButton);
        judgment.AddChild(_armyWayButton);
        judgment.AddChild(_armyTacticsButton);
        judgment.AddChild(_armyLearnButton);
        judgment.AddChild(_armyRotateButton);
        judgment.AddChild(_armyReserveButton);
        var losses = Flow(_armyFine, "army_losses");
        losses.AddChild(RowHeading("Its losses:"));
        losses.AddChild(_armyKeepButton);
        losses.AddChild(_armyCounterButton);
        // Battle calls and plans: the heading on the row itself, so each takes one row, not two.
        var calls = Row(_armyOrders);
        calls.AddChild(RowHeading("Battle calls:"));
        foreach (var (call, label, icon, tip) in new[]
        {
            (ArmyCall.Charge, "Charge!", "drum", $"Every soldier attack-moves at the enemy nearest the army within {ArmySystem.ChargeRadius} columns that you see, " +
                "or else at its goal, war drums beating. It also ends a retreat."),
            (ArmyCall.Retreat, "Retreat", "", "The army walks home to its nearest town hall without fighting, and waits there for a new goal or a charge."),
            (ArmyCall.Abilities, "Abilities", "", "Its soldiers and heroes use the abilities they have ready that need no target: war drums, forced march, " +
                "glamour, caltrops and smoke bombs."),
        })
        {
            var c = call;
            var button = MakeToolButton(label);
            button.Name = "army_" + c.ToString().ToLowerInvariant();
            button.ToggleMode = false;
            button.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
            if (icon.Length > 0) button.Icon = UiIcons.Get(icon);
            button.TooltipText = tip;
            button.Pressed += () => _control.CallArmy(c);
            calls.AddChild(button);
        }
        _armySenseButton = MakeToolButton("Reads battle");
        _armySenseButton.Name = "army_sense";
        _armySenseButton.CustomMinimumSize = new Vector2(SetupButtonWidth, 0);
        _armySenseButton.TooltipText = "On: the army sizes up the fight as it goes. Outmatched two to one, or losing the fight, it falls back in good order " +
                                       "(together, keeping its shape, dropping caltrops and smoke if it has them) to the nearest safe town hall, tower or healer, " +
                                       $"regroups and is reinforced, and goes back in once it is {ArmySystem.ReengagePercent}% of the enemy it fled. Off: it fights on whatever the odds.";
        _armySenseButton.Toggled += on => _control.SetArmySense(on);
        judgment.AddChild(_armySenseButton);
        // Coming to another army's rescue (ArmySystem.Rescue.cs).
        _armyAnswerButton = MakeToolButton("Answers calls");
        _armyAnswerButton.Name = "army_answer";
        _armyAnswerButton.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
        _armyAnswerButton.TooltipText = "On: when another of your armies is losing a fight, pinned in one or has fallen back outmatched, it calls for " +
                                        $"help (a horn, an alert), and this army weighs the call. Within {ArmySystem.RescueReach} columns, free (not in a " +
                                        "fight, a siege, an ambush or defending), it reckons when it would get there and whether it would be in time " +
                                        "and, with the army calling, a match for the enemy. If so it marches round to the enemy's rear or flank without " +
                                        "picking a fight, falls on them (shaking them), and goes back to its own goal once the fight is won. Armies " +
                                        "that do not read the battle (Manual) never answer. Off: it keeps to its own goal.";
        _armyAnswerButton.Toggled += on => _control.SetArmyAnswers(on);
        judgment.AddChild(_armyAnswerButton);
        BuildGeneralRow();
        _armyOrders.AddChild(_armyFine);
        BuildArmyPlanRows();
    }

    /// <summary>What each fighting style is called on its button, and what it does (ArmySystem.Styles.cs).</summary>
    private static (string Label, string Tip) StyleText(ArmyStyle style) => style switch
    {
        ArmyStyle.Smart => ("Smart", "Uses its own judgment in everything: reads the battle and falls back when outmatched, adapts to the enemy, " +
                                     "learns from past battles, swaps out its wounded and plans its sieges. No battle plan. A new army starts like this."),
        ArmyStyle.Cautious => ("Cautious", "Keeps its soldiers alive: the Cautious battle plan (falls back when hurt, outnumbered or losing, braces " +
                                           "for riders, spreads out against area attacks), holds its ground instead of chasing, falls back at 50%, " +
                                           "with all its own judgment on."),
        ArmyStyle.Aggressive => ("Aggressive", "Presses the attack: the Aggressive battle plan (runs down a broken enemy, rushes archers, charges " +
                                               "when winning), chases what it sees, never falls back, each soldier at its own pace and fighting " +
                                               "where it stands rather than swapping out the wounded."),
        ArmyStyle.HoldTheLine => ("Hold the line", "Stands and holds: the Hold the line battle plan (spear wall against riders, spreads out against " +
                                                   "area attacks, holds when outnumbered and when the enemy breaks), holds its ground in its line, " +
                                                   "never falls back, swapping out its wounded."),
        _ => ("Manual", "Does what you tell it and nothing more: no battle plan, no reading the battle, no adapting, no learning, " +
                        "no swapping out the wounded, no siege plan. It still marches to its goal and fights there."),
    };

    /// <summary>
    /// "Style:" for one army selected: the fighting styles, a click each, and More, which opens the fine controls they set.
    /// </summary>
    private void BuildStyleRow()
    {
        var flow = Flow(_armyOrders, "army_styles");
        flow.AddChild(RowHeading("Style:"));
        foreach (var style in ArmySystem.Styles)
        {
            var st = style;
            var (label, tip) = StyleText(st);
            var button = MakeToolButton(label);
            button.Name = "army_style_" + st.ToString().ToLowerInvariant();
            button.CustomMinimumSize = new Vector2(76, 0);
            button.TooltipText = tip + " You can change any of it under More.";
            button.Pressed += () => _control.SetArmyStyle(st);
            flow.AddChild(button);
            _armyStyleButtons.Add((button, st));
        }
        _armyMoreButton = MakeToolButton("More");
        _armyMoreButton.Name = "army_more";
        _armyMoreButton.CustomMinimumSize = new Vector2(64, 0);
        _armyMoreButton.TooltipText = "Shows or hides the fine controls a style sets: the army's own judgments one by one, its formation, stance " +
                                      "and fall back, replacing its losses, and its battle plan's rules.";
        _armyMoreButton.Toggled += on =>
        {
            _armyFineOpen = on;
            _armyFine.Visible = on;
            if (!on) _editingPlan = false;
        };
        flow.AddChild(_armyMoreButton);
        _armyStyleNote = MakeLabel("", 13);
        _armyStyleNote.Name = "army_style_note";
        _armyStyleNote.ThemeTypeVariation = UiStyle.Dim;
        _armyStyleNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _armyStyleNote.CustomMinimumSize = new Vector2(360, 0);
        _armyOrders.AddChild(_armyStyleNote);
    }

    /// <summary>One line under the styles: the style picked and what it means, or what the player's own mix has on.</summary>
    private static string StyleNote(Army a)
    {
        var style = ArmySystem.StyleOf(a);
        var on = new List<string>();
        if (a.Plan != BattlePlan.None) on.Add(a.Plan == BattlePlan.Custom ? "its own battle plan" : $"the {PlanName(a.Plan)} plan");
        else if (a.ReadsBattle) on.Add("reads the battle");
        if (a.Adapts) on.Add("adapts");
        if (a.Learns) on.Add("learns");
        if (a.Rotates) on.Add("swaps wounded");
        if (a.HoldsReserve) on.Add("holds a reserve");
        if (a.Siege) on.Add("plans sieges");
        on.Add(a.Stance switch { UnitStance.Hold => "holds its ground", UnitStance.Retreat => "hurt soldiers walk home", _ => "chases" });
        on.Add(a.FallBack == 0 ? "never falls back" : $"falls back at {a.FallBack}%");
        string what = string.Join(", ", on);
        return style == ArmyStyle.Own ? $"Your own mix: {what}." : $"{StyleText(style).Label}: {what}.";
    }

    /// <summary>
    /// "General:" for one army selected (ArmySystem.General.cs): Under the general, and the general's strategy for every army
    /// under it, wrapped to the panel's width.
    /// </summary>
    private void BuildGeneralRow()
    {
        var flow = Flow(_armyOrders, "army_general_row");
        flow.AddChild(RowHeading("General:"));
        _armyGeneralButton = MakeToolButton("Under the general");
        _armyGeneralButton.Name = "army_general";
        _armyGeneralButton.CustomMinimumSize = new Vector2(ArmyButtonWidth + 20, 0);
        _armyGeneralButton.Icon = UiIcons.Get("crown");
        _armyGeneralButton.TooltipText = "On: your general gives this army its goals, with every other army under it, toward the strategy you pick. " +
                                         "The army still marches, reads the battle and adapts on its own. Give it a goal, a charge or a retreat yourself " +
                                         "and it leaves the general's command until you put it back here.";
        _armyGeneralButton.Pressed += () => _control.ToggleUnderGeneral();
        flow.AddChild(_armyGeneralButton);
        foreach (var (strategy, label, tip) in new[]
        {
            (WarStrategy.Defend, "Defend our lands", "The armies are posted over your towns. A town the enemy outweighs is sent help from the nearest armies, " +
                "an enemy too strong for each is met by all of them together at the town, and an enemy force in your lands " +
                $"(within {ArmySystem.BorderReach} columns of a town hall) that they outweigh is driven off."),
            (WarStrategy.WearDown, "Wear them down", "One army guards home and the rest raid the enemy's outlying buildings, far from their town halls, " +
                "never where more defenders are seen than the raiders weigh. A raid beaten off leaves that building alone for a while " +
                "and raids somewhere weaker. Home is helped first."),
            (WarStrategy.TakeTown, "Take a town", $"Click an enemy town. The armies gather {ArmySystem.StageBack} columns short of it, wait until they are " +
                $"{ArmySystem.AttackPercent}% of its defence and all in place, then strike together as one host. If the attack fails they pull back, " +
                "and the general tries another side, then wears the town down first. Once the town is taken it defends again."),
        })
        {
            var st = strategy;
            var button = MakeToolButton(label);
            button.Name = "army_strategy_" + st.ToString().ToLowerInvariant();
            button.CustomMinimumSize = new Vector2(ArmyButtonWidth, 0);
            button.TooltipText = tip;
            button.Pressed += () => _control.SetStrategy(st);
            flow.AddChild(button);
            _strategyButtons.Add((button, st));
        }
        _generalOffButton = MakeToolButton("Dismiss");
        _generalOffButton.Name = "army_general_off";
        _generalOffButton.ToggleMode = false;
        _generalOffButton.CustomMinimumSize = new Vector2(70, 0);
        _generalOffButton.TooltipText = "Stands the general down: every army under it keeps the goal it has and takes your orders again.";
        _generalOffButton.Pressed += () => _control.SetStrategy(WarStrategy.None);
        flow.AddChild(_generalOffButton);
    }

    /// <summary>For an army under the general, or with a general at war: what the general is doing and why.</summary>
    private string GeneralText(Army a)
    {
        if (_sim.Armies.GeneralOf(PlayerControl.LocalPlayer) is not { } g) return "";
        if (!a.UnderGeneral) return "";
        string task = a.Task switch
        {
            GeneralTask.Guard => "guarding the towns",
            GeneralTask.Reinforce => "sent home to help",
            GeneralTask.StrikeBack => "driving off an enemy force",
            GeneralTask.Raid => "raiding",
            GeneralTask.Border => "holding the border",
            GeneralTask.Gather => "gathering for the attack",
            GeneralTask.Strike => "in the attack",
            _ => "awaiting orders",
        };
        return $"\nGeneral ({task}): {_sim.Armies.Says(g)}";
    }

    /// <summary>
    /// "Battle plan:" for one army selected (ArmySystem.Plans.cs): the ready-made plans, a click each, and Edit rules, which
    /// opens the plan's "when this happens, do that" rules, each part a click to step through the choices (right click back).
    /// </summary>
    private void BuildArmyPlanRows()
    {
        var row = Row(_armyFine);
        row.AddChild(RowHeading("Battle plan:"));
        foreach (var (plan, label, tip) in new[]
        {
            (BattlePlan.None, "No plan", "The army uses its own judgment: it reads the battle (if Reads battle is on) and adapts to the enemy (if Adapts is on)."),
            (BattlePlan.Cautious, "Cautious", PlanTip(BattlePlan.Cautious)),
            (BattlePlan.Aggressive, "Aggressive", PlanTip(BattlePlan.Aggressive)),
            (BattlePlan.HoldTheLine, "Hold the line", PlanTip(BattlePlan.HoldTheLine)),
        })
        {
            var p = plan;
            var button = MakeToolButton(label);
            button.Name = "army_plan_" + p.ToString().ToLowerInvariant();
            button.CustomMinimumSize = new Vector2(80, 0);
            button.TooltipText = tip;
            button.Pressed += () => _control.SetArmyPlan(p);
            row.AddChild(button);
            _armyPlanButtons.Add((button, p));
        }
        _armyPlanEditButton = MakeToolButton("Edit rules");
        _armyPlanEditButton.Name = "army_plan_edit";
        _armyPlanEditButton.CustomMinimumSize = new Vector2(80, 0);
        _armyPlanEditButton.TooltipText = "Opens the plan's rules: when this happens, do that. The army looks at them in order once a second and acts on " +
                                          "the first that holds. Changing a ready-made plan makes it your own.";
        _armyPlanEditButton.Toggled += on => _editingPlan = on;
        row.AddChild(_armyPlanEditButton);

        // The rules open in a panel of their own beside the selection panel (see PlacePlanPanel), so editing a plan
        // does not make the army panel twice as tall.
        _planPanel = new PanelContainer { Name = "army_plan_panel", Visible = false };
        Place(_planPanel, Control.LayoutPreset.BottomLeft, 12, -12);
        _planPanel.GrowVertical = Control.GrowDirection.Begin;
        _selectionPanel.GetParent().AddChild(_planPanel);
        _armyRules = new VBoxContainer { Name = "army_rules" };
        _armyRules.AddThemeConstantOverride("separation", 2);
        _planPanel.AddChild(_armyRules);
        _planTitle = MakeLabel("Battle plan rules", 15);
        _planTitle.ThemeTypeVariation = UiStyle.Heading;
        _armyRules.AddChild(_planTitle);
        var planHint = MakeLabel("Looked at in order once a second; the first that holds wins. Click a part for the next choice, right click for the one before.", 13);
        planHint.ThemeTypeVariation = UiStyle.Dim;
        planHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        planHint.CustomMinimumSize = new Vector2(400, 0);
        _armyRules.AddChild(planHint);
        for (int k = 0; k < ArmySystem.MaxRules; k++)
        {
            int rule = k;
            var r = Row(_armyRules);
            r.Name = $"army_rule_{k}";
            var when = MakeToolButton("When");
            when.Name = $"army_rule_{k}_when";
            when.ToggleMode = false;
            when.CustomMinimumSize = new Vector2(180, 0);
            when.TooltipText = "What the rule watches for: click for the next, right click for the one before.";
            when.Pressed += () => _control.StepArmyRule(rule, when: true, 1);
            when.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) _control.StepArmyRule(rule, when: true, -1);
            };
            r.AddChild(when);
            var does = MakeToolButton("Do");
            does.Name = $"army_rule_{k}_do";
            does.ToggleMode = false;
            does.CustomMinimumSize = new Vector2(200, 0);
            does.TooltipText = "What the army does then: click for the next, right click for the one before.";
            does.Pressed += () => _control.StepArmyRule(rule, when: false, 1);
            does.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) _control.StepArmyRule(rule, when: false, -1);
            };
            r.AddChild(does);
            var up = MakeToolButton("Up");
            up.Name = $"army_rule_{k}_up";
            up.ToggleMode = false;
            up.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            up.CustomMinimumSize = new Vector2(48, 0);
            up.TooltipText = "Looked at sooner: a rule higher up wins when two hold at once.";
            up.Pressed += () => _control.MoveArmyRule(rule);
            r.AddChild(up);
            var drop = MakeToolButton("X");
            drop.Name = $"army_rule_{k}_drop";
            drop.ToggleMode = false;
            drop.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            drop.CustomMinimumSize = new Vector2(40, 0);
            drop.TooltipText = "Takes the rule out of the plan.";
            drop.Pressed += () => _control.DropArmyRule(rule);
            r.AddChild(drop);
            _armyRuleRows.Add((r, when, does));
        }
        _armyRuleAddButton = MakeToolButton("Add a rule");
        _armyRuleAddButton.Name = "army_rule_add";
        _armyRuleAddButton.ToggleMode = false;
        _armyRuleAddButton.TooltipText = $"Adds a rule at the bottom of the plan (at most {ArmySystem.MaxRules}).";
        _armyRuleAddButton.Pressed += () => _control.AddArmyRule();
        _armyRules.AddChild(_armyRuleAddButton);
    }

    /// <summary>A ready-made plan's rules, in words, for its button's tooltip.</summary>
    private static string PlanTip(BattlePlan plan) =>
        string.Join("\n", ArmySystem.Preset(plan).Select(r => $"{Capital(WhenText(r.When))}: {DoText(r.Do)}."));

    /// <summary>What a rule watches for, in plain words.</summary>
    public static string WhenText(BattleWhen w) => w switch
    {
        BattleWhen.Outnumbered => "when outnumbered",
        BattleWhen.Losing => "when losing the fight",
        BattleWhen.Hurt => "when down to half strength",
        BattleWhen.RidersCharge => "when riders charge",
        BattleWhen.ArchersShoot => "when facing archers",
        BattleWhen.AreaAttack => "when mages or catapults hit",
        BattleWhen.GreatFoe => "when a great monster comes",
        BattleWhen.EnemyBreaks => "when the enemy line breaks",
        BattleWhen.Winning => "when it has the upper hand",
        _ => w.ToString(),
    };

    /// <summary>What a rule has the army do, in plain words.</summary>
    public static string DoText(BattleDo d) => d switch
    {
        BattleDo.FallBackTower => "fall back to the nearest tower",
        BattleDo.FallBackTown => "fall back to the nearest town hall",
        BattleDo.Regroup => "fall back to the nearest safe place",
        BattleDo.SpearWall => "form a spear wall",
        BattleDo.Hold => "hold its ground",
        BattleDo.Spread => "spread out",
        BattleDo.Rush => "close in fast",
        BattleDo.Charge => "charge",
        BattleDo.Chase => "chase them down",
        BattleDo.Abilities => "use its abilities",
        _ => d.ToString(),
    };

    /// <summary>What a rule has the army doing now, in plain words, for the panel.</summary>
    private static string DoingText(BattleDo d) => d switch
    {
        BattleDo.FallBackTower => "falling back to the nearest tower",
        BattleDo.FallBackTown => "falling back to the nearest town hall",
        BattleDo.Regroup => "falling back to the nearest safe place",
        BattleDo.SpearWall => "forming a spear wall",
        BattleDo.Hold => "holding its ground",
        BattleDo.Spread => "spreading out",
        BattleDo.Rush => "closing in fast",
        BattleDo.Charge => "charging",
        BattleDo.Chase => "chasing them down",
        BattleDo.Abilities => "using its abilities",
        _ => d.ToString(),
    };

    private static string PlanName(BattlePlan p) => p switch
    {
        BattlePlan.Cautious => "Cautious",
        BattlePlan.Aggressive => "Aggressive",
        BattlePlan.HoldTheLine => "Hold the line",
        BattlePlan.Custom => "your own",
        _ => "none",
    };

    /// <summary>For an army with a battle plan: which plan, and the rule it acts on now, in plain words.</summary>
    private static string PlanText(Army a)
    {
        if (a.Plan == BattlePlan.None) return "";
        string what = ArmySystem.ActingRule(a) is { } r
            ? $"{WhenText(r.When)}, {DoingText(r.Do)} (rule {a.Acting + 1})"
            : a.Goal == ArmyGoal.None ? "waits for a goal" : "no rule acting, going about its goal";
        return $"\nPlan ({PlanName(a.Plan)}): {what}";
    }

    /// <summary>The battle plan rows for the selected army: the plan picked, and its rules while they are being edited.</summary>
    private void RefreshArmyPlan(Army army)
    {
        foreach (var (button, plan) in _armyPlanButtons) button.SetPressedNoSignal(army.Plan == plan);
        _armyPlanEditButton.SetPressedNoSignal(_editingPlan);
        _planPanel.Visible = _editingPlan;
        if (!_editingPlan) return;
        _planTitle.Text = $"Army {army.Id}: battle plan rules ({PlanName(army.Plan)})";
        var rules = army.PlanRules;
        for (int k = 0; k < _armyRuleRows.Count; k++)
        {
            var (row, when, does) = _armyRuleRows[k];
            row.Visible = k < rules.Count;
            if (k >= rules.Count) continue;
            bool acting = army.Acting == k;
            when.Text = (acting ? "> " : "") + Capital(WhenText(rules[k].When));
            does.Text = DoText(rules[k].Do);
            row.GetNode<Button>($"army_rule_{k}_up").Disabled = k == 0;
        }
        _armyRuleAddButton.Visible = rules.Count < ArmySystem.MaxRules;
    }

    private string GoalText(Army a) => a.Goal switch
    {
        ArmyGoal.AttackTown => $"attacking the town at {a.X},{a.Z}",
        ArmyGoal.Hold => $"holding {a.X},{a.Z}",
        ArmyGoal.GuardRoad => $"guarding the road {a.X},{a.Z} to {a.X2},{a.Z2}",
        ArmyGoal.RaidCaravans => $"raiding caravans near {a.X},{a.Z}",
        ArmyGoal.DefendTowns => a.Target != 0 && _sim.Buildings.Get(a.Target) is { } hall
            ? $"defending the town at {(hall.X + hall.MaxX) / 2},{(hall.Z + hall.MaxZ) / 2}"
            : $"waiting at {a.X},{a.Z} to defend the towns",
        ArmyGoal.GuardCaravans => a.Target != 0 && _sim.Units.IndexOf(a.Target) is >= 0 and var c
            ? $"guarding the {_sim.Content.Units[_sim.Units.Def[c]].Name.ToLowerInvariant()} at {_sim.Units.X[c].FloorToInt()},{_sim.Units.Z[c].FloorToInt()}"
            : $"waiting at {a.X},{a.Z} to guard the caravans",
        ArmyGoal.ClearLairs => a.Target != 0 && _sim.Monsters.GetLair(a.Target) is { } lair
            ? $"clearing the {lair.Monster.Name.ToLowerInvariant()} lair at {lair.X},{lair.Z}"
            : $"waiting at {a.X},{a.Z} to clear the lairs",
        ArmyGoal.TakeSites => a.Target > 0 && a.Target <= _sim.Ruins.Ruins.Count && _sim.Ruins.Ruins[a.Target - 1] is var site
            ? $"taking the ancient site at {site.X},{site.Z}"
            : $"waiting at {a.X},{a.Z} to take the sites",
        ArmyGoal.Ambush => AmbushText(a),
        ArmyGoal.Waylay => WaylayText(a) + ": " + AmbushText(a),
        ArmyGoal.HuntBounties => (a.Target != 0 && _sim.Bounties.On(a.Target) is { } bounty
            ? $"hunting the {WantedName(bounty)} for its bounty of {bounty.Gold} gold"
            : $"waiting at {a.X},{a.Z} to hunt the bounties") + HuntReportText(a),
        _ => "no goal, waiting",
    };

    /// <summary>A wanted monster's name: a nemesis by its own ("Gorrath the Arrow-Scarred, the stone giant").</summary>
    private string WantedName(Rts.Sim.Units.Bounty b)
    {
        string kind = _sim.Content.Units[b.Def].Name.ToLowerInvariant();
        return _sim.Nemeses.Of(b.Target) is { } n ? $"{Rts.Sim.Units.NemesisSystem.NameOf(n)}, the {kind}," : kind;
    }

    /// <summary>
    /// For an army hunting the bounties: each wanted monster and why the army is or is not going after it, its weight
    /// against the monster's (a nemesis's scars counted) and what it needs (ArmySystem.Bounties.cs).
    /// </summary>
    private string HuntReportText(Army a)
    {
        var notes = _sim.Armies.HuntReport(a);
        if (notes.Count == 0) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var note in notes)
        {
            var b = note.Bounty;
            string name = _sim.Nemeses.Of(b.Target) is { } n ? Rts.Sim.Units.NemesisSystem.NameOf(n) : Capital(_sim.Content.Units[b.Def].Name.ToLowerInvariant());
            string why = note.Why switch
            {
                HuntWhy.Hunting => $"hunting it, {note.Percent}% of its strength (keeps on above {note.Needed}%)",
                HuntWhy.CanBeat => $"can beat it, {note.Percent}% of its strength (needs {note.Needed}%); goes for the richest first",
                HuntWhy.TooStrong => $"too strong, {note.Percent}% of its strength (needs {note.Needed}%)",
                HuntWhy.TooFar => $"too far from the army's spot (more than {ArmySystem.BountyReach} columns)",
                HuntWhy.Lost => "lost: not where it was last seen",
                HuntWhy.OutOfReach => "out of reach, at sea or under the ground",
                HuntWhy.CannotReach => "flies, and the army has nothing that shoots",
                HuntWhy.TooFewShooters => $"needs {ArmySystem.DragonShooters} shooters to bring it down",
                _ => "no soldiers fit to fight",
            };
            if (_sim.Nemeses.Of(b.Target) is { } nem && note.Why is HuntWhy.TooStrong or HuntWhy.CanBeat or HuntWhy.Hunting)
                why += $"; its scars count: {Rts.Sim.Units.NemesisSystem.WorthPercent(nem) - 100}% harder, most against {Rts.Sim.Units.MonsterSystem.FoeWords(nem.Scar)}";
            sb.Append($"\n  {name} ({b.Gold} gold): {why}");
        }
        return sb.ToString();
    }

    /// <summary>Why a waylaying army's trap lies where it does, for the army panel (ArmySystem.Waylay.cs).</summary>
    private static string WaylayText(Army a) => (a.TrapWhy switch
    {
        WaylayWhy.Trail => $"waylaying by {a.PostX},{a.PostZ}, where the enemy has been seen walking",
        WaylayWhy.TheirWay => $"waylaying by {a.PostX},{a.PostZ}, on the way the enemy would come",
        WaylayWhy.NoCover => $"waylaying by {a.PostX},{a.PostZ}, with no cover in reach",
        _ => $"waylaying by {a.PostX},{a.PostZ}",
    }) + (a.TrapMoves > 0 ? $" (trap moved {a.TrapMoves} time{(a.TrapMoves == 1 ? "" : "s")})" : "");

    /// <summary>What an army setting an ambush is doing, for the army panel (ArmySystem.Ambush.cs).</summary>
    private string AmbushText(Army a) => a.Ambush switch
    {
        AmbushStep.Hiding => $"setting an ambush at {a.X},{a.Z}: getting into cover at {a.HideX},{a.HideZ}",
        AmbushStep.Waiting when a.LetPass > 0 => $"lying in wait at {a.X},{a.Z}, letting {a.LetPass} enemies pass: too strong for it",
        AmbushStep.Waiting => $"lying in wait by {a.X},{a.Z}, {a.HiddenCount} of {a.Count} hidden in cover" +
                              (a.HiddenCount < a.Count ? " (the rest in plain sight)" : ""),
        AmbushStep.Sprung => $"ambush sprung at {a.X},{a.Z}: fighting" + (a.Surprises > 0 ? $" ({a.Surprises} surprises so far)" : ""),
        AmbushStep.Slipping => $"ambush found: slipping away to other cover at {a.HideX},{a.HideZ}",
        _ => $"setting an ambush at {a.X},{a.Z}",
    };

    /// <summary>The Explore and Patrol an area buttons: shown for selected soldiers that can scout, pressed while they all do.</summary>
    private void RefreshScouting()
    {
        bool any = _control.OwnScoutable().Count > 0;
        bool exploring = _control.AllScouting(CombatOrder.Explore);
        bool marking = _control.Tool == PlayerControl.ToolMode.PatrolArea;
        bool patrolling = _control.AllScouting(CombatOrder.PatrolArea);
        _scoutRow.Visible = any || marking;
        _exploreButton.SetPressedNoSignal(exploring);
        _exploreButton.Text = KeyBindings.Keys(exploring ? "Exploring: stop  [F9]" : "Explore  [F9]");
        _patrolAreaButton.SetPressedNoSignal(marking || patrolling);
        _patrolAreaButton.Text = KeyBindings.Keys(marking ? "Patrol: drag the area  [Shift+F9]"
            : patrolling ? "Patrolling: stop  [Shift+F9]" : "Patrol an area  [Shift+F9]");
    }

    private void RefreshArmy()
    {
        var serving = _control.OwnServing();
        bool goalTool = _control.Tool == PlayerControl.ToolMode.ArmyGoal;
        bool any = serving.Exists(id => _sim.Armies.Of(id) != null);
        // A lone soldier in no army is no army to form: the rows wait for two or more, or one already serving. A
        // selection with workers in it is about work, so they wait for the soldiers alone (F8 still forms one).
        _armyBox.Visible = (serving.Count > 1 || any) && _control.OwnWorkers().Count == 0;
        _planPanel.Visible = false; // shown again below while one army's plan is being edited
        if (!_armyBox.Visible) return;
        var army = _control.SelectedArmy();
        var join = _control.ArmyToJoin();
        _armyFormButton.Text = KeyBindings.Keys(join != null ? $"Join army {join.Id}  [F8]" : army != null ? "Form a new army  [F8]" : "Form an army  [F8]");
        _armySelectButton.Visible = any;
        _armyLeaveButton.Visible = any;
        _armyOrders.Visible = army != null;
        var hosting = _control.SelectedArmies();
        _armyHostButton.Visible = hosting.Count >= 2 || army != null && army.Host != 0;
        _armyHostButton.Text = hosting.Count >= 2 ? $"Join forces ({hosting.Count} armies)" : "Fight alone";
        if (army == null)
        {
            _armyHeadline.Text = any ? "Soldiers of more than one army" : "No army";
            _armyLabel.Text = any ? "These soldiers are in different armies, or some in none." : "These soldiers take your orders only. Form an army and it marches and fights on its own.";
            return;
        }
        int body = army.Members.Count(army.InBody), healing = army.Members.Count(army.Healing);
        string state = army.State switch
        {
            ArmyState.FallingBack when army.RegroupUntil > 0 => RegroupText(army),
            ArmyState.FallingBack => ", falling back to heal",
            ArmyState.Retreating => ", retreated home",
            _ => "",
        };
        // The headline says what it is doing; the lines under it why, and how it stands.
        string doing = army.RescueFor != 0 ? $"to the rescue of army {army.RescueFor}" : GoalText(army);
        _armyHeadline.Text = $"Army {army.Id}: {doing}{state}";
        _armyLabel.Text = $"{army.Count} soldiers, {body} with the main body" + (healing > 0 ? $", {healing} home healing" : "") +
                          (army.Count - body - healing > 0 ? $", {army.Count - body - healing} on the way" : "") +
                          KeepText(army) + RescueText(army) + JointText(army) + SiegeText(army) + TacticsText(army) + RotationText(army) + ReserveText(army) + PlanText(army) + GeneralText(army)
                          + (_sim.Armies.LessonText(army) is { } lesson ? "\n" + lesson : "")
                          + (_sim.Armies.LearningText(army) is { } learned ? "\n" + learned : "");
        var general = _sim.Armies.GeneralOf(PlayerControl.LocalPlayer);
        _armyGeneralButton.SetPressedNoSignal(army.UnderGeneral);
        foreach (var (button, st) in _strategyButtons)
            button.SetPressedNoSignal(st == WarStrategy.TakeTown && goalTool && _control.GeneralTool || general != null && general.Strategy == st && !(goalTool && _control.GeneralTool));
        _generalOffButton.Visible = general != null;
        // The general's strategies are for a general at war or an army put under one: otherwise the row is one button.
        foreach (var (button, _) in _strategyButtons) button.Visible = general != null || army.UnderGeneral;
        var style = ArmySystem.StyleOf(army);
        foreach (var (button, st) in _armyStyleButtons) button.SetPressedNoSignal(st == style);
        _armyStyleNote.Text = StyleNote(army);
        _armyMoreButton.SetPressedNoSignal(_armyFineOpen);
        _armyFine.Visible = _armyFineOpen;
        foreach (var (button, goal) in _armyGoalButtons)
        {
            button.SetPressedNoSignal(goalTool && !_control.GeneralTool && goal == _control.GoalTool);
            if (goal == ArmyGoal.TakeSites) button.Visible = _sim.Sites.Active;
        }
        _armyFormationButton.SetPressedNoSignal(army.Formation);
        _armyStanceButton.Text = "Stance: " + army.Stance switch
        {
            UnitStance.Hold => "hold",
            UnitStance.Retreat => "retreat",
            _ => "aggressive",
        };
        _armyFallBackButton.Text = army.FallBack == 0 ? "Fall back: never" : $"Fall back at {army.FallBack}%";
        _armyKeepButton.SetPressedNoSignal(army.Keep);
        _armyKeepButton.Text = army.Keep ? $"Kept at {army.KeptAt}" : "Keep strength";
        _armyCounterButton.SetPressedNoSignal(army.Counters);
        _armyCounterButton.Text = army.Counters ? "Counters" : "Counter";
        _armySiegeButton.SetPressedNoSignal(army.Siege);
        _armySiegeButton.Text = army.Siege ? "Siege plan" : "Siege plan: off";
        _armyWayButton.Visible = army.Siege;
        _armyWayButton.Text = army.Approach switch
        {
            SiegeApproach.Breach => "Way in: break through",
            SiegeApproach.Escalade => "Way in: over the wall",
            SiegeApproach.Tunnel => "Way in: under the wall",
            SiegeApproach.Bombard => "Way in: towers first",
            SiegeApproach.Undermine => "Way in: undermine",
            _ => "Way in: its choice",
        };
        _armyTacticsButton.SetPressedNoSignal(army.Adapts);
        _armyTacticsButton.Text = army.Adapts ? "Adapts" : "Adapts: off";
        _armyLearnButton.SetPressedNoSignal(army.Learns);
        _armyLearnButton.Text = army.Learns ? "Learns" : "Learns: off";
        _armyRotateButton.SetPressedNoSignal(army.Rotates);
        _armyRotateButton.Text = army.Rotates ? "Swaps wounded" : "Swaps wounded: off";
        _armyReserveButton.SetPressedNoSignal(army.HoldsReserve);
        _armyReserveButton.Text = army.HoldsReserve ? "Holds reserve" : "Holds reserve: off";
        _armyAnswerButton.SetPressedNoSignal(army.AnswersCalls);
        _armyAnswerButton.Text = army.AnswersCalls ? "Answers calls" : "Answers calls: off";
        _armyAnswerButton.Disabled = !army.ReadsBattle;
        _armySenseButton.SetPressedNoSignal(army.ReadsBattle);
        _armySenseButton.Text = army.ReadsBattle ? "Reads battle" : "Reads battle: off";
        // With a plan, its rules say when it falls back: reading the battle on its own waits.
        _armySenseButton.Disabled = army.Plan != BattlePlan.None;
        if (!_armyFineOpen) _editingPlan = false; // the rules open from under More
        RefreshArmyPlan(army);
    }

    /// <summary>
    /// Calls for help (see ArmySystem.Rescue.cs): for a rescuer, who it came for, which way it comes at the enemy and when it gets
    /// there; for an army calling, why, and who is coming or why none is.
    /// </summary>
    private string RescueText(Army a)
    {
        if (a.RescueFor != 0 && _sim.Armies.Get(a.RescueFor) is { } ally)
        {
            string side = a.Flank == FlankSide.Rear ? "the enemy's rear" : "the enemy's flank";
            if (a.RescueBeast != 0)
            {
                // A monster: straight at it (ArmySystem.Rescue.cs), named if it is a nemesis.
                string beast = _sim.Nemeses.Of(a.RescueBeast) is { } nem ? NemesisSystem.NameOf(nem) : "the monster";
                int eta = Math.Max(0, a.RescueEta - (int)((_sim.Tick - a.RescueSince) / Rts.Sim.Simulation.TicksPerSecond));
                return a.Rescue == RescueStep.Striking
                    ? $"\nRescue: falling on {beast} to save army {ally.Id}; back to its goal once it is dead or gone"
                    : $"\nRescue: marching on {beast} to save army {ally.Id}" + (eta > 0 ? $", there in about {eta}s" : ", nearly there");
            }
            int left = Math.Max(0, a.RescueEta - (int)((_sim.Tick - a.RescueSince) / Rts.Sim.Simulation.TicksPerSecond));
            string why = ally.Calling == CallWhy.None ? "" : $" ({ArmySystem.CallText(ally.Calling)})";
            return a.Rescue switch
            {
                RescueStep.Waiting => $"\nRescue: round {side}, waiting for army {ally.Id}{why} to go back in, then they strike together",
                RescueStep.Striking => $"\nRescue: falling on the enemy {ArmySystem.FlankWords(a.Flank)} to save army {ally.Id}; back to its goal once it is safe",
                _ => $"\nRescue: marching round to {side} to save army {ally.Id}{why}" + (left > 0 ? $", there in about {left}s" : ", nearly there") +
                     ", without picking a fight on the way",
            };
        }
        if (a.Calling == CallWhy.None) return "";
        var coming = _sim.Armies.RescuersOf(a);
        string answer = a.Answer switch
        {
            CallAnswer.Coming when coming.Count > 0 => (coming.Count == 1 ? $"army {coming[0].Id} is coming" : "armies " + string.Join(", ", coming.Select(b => b.Id)) + " are coming") +
                                                      " to fall on the enemy from the side",
            CallAnswer.TooLate => "none could get here in time",
            CallAnswer.TooWeak => "those that could come would be no match for the enemy",
            CallAnswer.NoneFree => "no army free to answer is near enough",
            _ => "waiting for an answer",
        };
        string callWhy = a.Calling == CallWhy.Beast && _sim.Nemeses.Of(a.Beast) is { } foe
            ? $"is losing its fight with {NemesisSystem.NameOf(foe)}" : ArmySystem.CallText(a.Calling);
        if (a.Calling == CallWhy.Beast) answer = answer.Replace(" to fall on the enemy from the side", " to fall on it");
        return $"\nCalled for help: it {callWhy}; {answer}";
    }

    /// <summary>For an army fighting as one with others (see ArmySystem.Joint.cs): who with, and where it stands with them.</summary>
    private string JointText(Army a)
    {
        if (_sim.Armies.HostOf(a) is not { } h) return "";
        var others = h.Armies.Where(id => id != a.Id).ToList();
        string with = others.Count == 1 ? $"army {others[0]}" : "armies " + string.Join(", ", others);
        int ready = h.Armies.Count(id => _sim.Armies.Get(id) is { Joint: JointStep.Waiting });
        int going = h.Armies.Count(id => _sim.Armies.Get(id) is { Joint: JointStep.Waiting or JointStep.Closing });
        string what = a.State != ArmyState.Advancing ? "fighting as one" : a.Joint switch
        {
            JointStep.Closing => $"marching to its side of the town ({ready} of {going} in place)",
            JointStep.Waiting => $"in place on its side, waiting for the others ({ready} of {going} in place)",
            JointStep.Striking => "striking together",
            JointStep.Helping => $"marching to help army {a.HelpFor}, which is losing",
            _ => "fighting as one",
        };
        return $"\nWith {with}: {what}";
    }

    /// <summary>For an army attacking a town with its siege plan on: how it is getting in (see ArmySystem.Siege.cs).</summary>
    private string SiegeText(Army a)
    {
        if (a.Goal != ArmyGoal.AttackTown || a.State != ArmyState.Advancing) return "";
        var breach = a.Breach != 0 ? _sim.Buildings.Get(a.Breach) : null;
        string what = breach == null ? "the wall" : breach.Def.Kind == BuildingKind.Gate ? $"the gate at {breach.X},{breach.Z}" : $"the wall at {breach.X},{breach.Z}";
        // How it means to get in, and why (ArmySystem.Approach.cs).
        string way = a.Step is SiegeStep.Breaching or SiegeStep.Escalade && ArmySystem.WaySays(a) is { Length: > 0 } says ? $"\nWay in: {says}" : "";
        return way + a.Step switch
        {
            SiegeStep.WayIn => "\nSiege: a way in is open, going straight in",
            SiegeStep.Breaching => a.Using switch
            {
                SiegeApproach.Bombard => $"\nSiege: walled out, catapults on the towers covering {what}, the rest waiting out of their reach",
                SiegeApproach.Tunnel => $"\nSiege: walled out, digging under the wall by {what}, the rest waiting at the mouth",
                SiegeApproach.Undermine => $"\nSiege: walled out, its sappers mining under {what}" + (_sim.Economy.GalleryById(a.Mine) is { } mg
                    ? mg.Stage == GalleryStage.Burning ? ", the props burning" : $", {mg.StepsDone} of {mg.Steps.Count} dug" : "") + ", the rest waiting out of bowshot",
                SiegeApproach.Escalade => $"\nSiege: walled out, going over the wall by {what}" + (a.Tower != 0 ? ", siege tower rolling up" : a.LadderX >= 0 ? ", raising a ladder" : ", waiting for a ladder"),
                _ => $"\nSiege: walled out, breaking through {what}" + (a.Tower != 0 ? ", siege tower rolling up" : a.LadderX >= 0 ? ", raising a ladder" : ""),
            },
            SiegeStep.Escalade => $"\nSiege: over the wall by {(a.Tower != 0 ? "the siege tower" : "the ladder")}, still breaking {what}",
            SiegeStep.Pouring => "\nSiege: the way is open, pouring through",
            _ => "",
        };
    }

    /// <summary>For an army swapping out its wounded: who rests behind the line now, and where (see ArmySystem.Rotation.cs).</summary>
    private string RotationText(Army a)
    {
        if (!a.Rotates || a.RestingCount == 0) return "";
        int healer = a.Members.Count(id => a.Resting(id) == RestKind.Healer), hospital = a.Members.Count(id => a.Resting(id) == RestKind.Hospital);
        int breather = a.RestingCount - healer - hospital;
        var where = new List<string>();
        if (healer > 0) where.Add($"{healer} by a healer");
        if (hospital > 0) where.Add($"{hospital} at the field hospital");
        if (breather > 0) where.Add($"{breather} catching breath");
        return $"\nSwapping out the wounded: {a.RestingCount} resting behind the line ({string.Join(", ", where)}), fresh soldiers in their places";
    }

    /// <summary>For an army holding a reserve: what the reserve is doing (see ArmySystem.Reserve.cs).</summary>
    private string ReserveText(Army a) => _sim.Armies.ReserveText(a) is { Length: > 0 } t ? "\n" + t : "";

    /// <summary>For an army adapting to the enemy: the tactics it fights with now (see ArmySystem.Tactics.cs).</summary>
    private string TacticsText(Army a)
    {
        if (!a.Adapts || a.Tactics == ArmyTactic.None) return "";
        var parts = new List<string>();
        if ((a.Tactics & ArmyTactic.Brace) != 0) parts.Add("bracing for the riders' charge");
        if ((a.Tactics & ArmyTactic.Rush) != 0) parts.Add("closing fast on the archers");
        if ((a.Tactics & ArmyTactic.Bait) != 0)
            parts.Add(a.BaitSprung ? $"fighting them on {ArmySystem.GroundName(a.BaitWhy)} at {a.BaitX},{a.BaitZ}"
                : $"outnumbered: drawing them onto {ArmySystem.GroundName(a.BaitWhy)} at {a.BaitX},{a.BaitZ} ({ArmySystem.GroundWords(a.BaitWhy)})");
        if ((a.Tactics & ArmyTactic.Perch) != 0) parts.Add($"{a.Perched} archer{(a.Perched == 1 ? "" : "s")} on the high ground");
        if ((a.Tactics & ArmyTactic.OpenGround) != 0) parts.Add("riders keeping out of the water and bog");
        if ((a.Tactics & ArmyTactic.GangUp) != 0)
            parts.Add(_sim.Units.IndexOf(a.BigFoe) is >= 0 and var b ? $"all on the {_sim.Content.Units[_sim.Units.Def[b]].Name.ToLowerInvariant()}" : "all on the great foe");
        if ((a.Tactics & ArmyTactic.Topple) != 0) parts.Add("bringing down their colossus");
        if ((a.Tactics & ArmyTactic.Escort) != 0) parts.Add("guarding its colossus");
        if ((a.Tactics & ArmyTactic.Hunt) != 0) parts.Add("riders hunting casters and engines");
        if ((a.Tactics & ArmyTactic.Kite) != 0) parts.Add("archers keeping out of reach");
        if ((a.Tactics & ArmyTactic.Spread) != 0) parts.Add("spread out against area attacks");
        if ((a.Tactics & ArmyTactic.Scorch) != 0) parts.Add("shots and spells on the oozes");
        if ((a.Tactics & ArmyTactic.Skyward) != 0) parts.Add("shooting the harpies down, keeping together");
        if ((a.Tactics & ArmyTactic.DigIn) != 0) parts.Add(a.DigKind == FieldWorkKind.Camp ? "pitching camp for its hurt" : $"digging in ({WorkName(a.DigKind)})");
        return "\nTactics: " + string.Join(", ", parts);
    }

    /// <summary>
    /// For an army regrouping: where it is falling back to, how its odds stand against the enemy it fled, and what it waits
    /// for before it goes back in (issue #650).
    /// </summary>
    private string RegroupText(Army a)
    {
        string where = a.Rally switch
        {
            RallyKind.Tower => "a tower",
            RallyKind.Healer => "a healer",
            RallyKind.Away => "away from the enemy",
            _ => "a town hall",
        };
        var v = _sim.Armies.Regrouping(a);
        static string Secs(long ticks) => $"{(ticks + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond}s";
        string odds = v.Threat == 0 ? "the enemy is gone" : $"at {v.Ours * 100 / v.Threat}% of the enemy it fled";
        string wait = v.Wait switch
        {
            RegroupWait.Time => $"gathering, {Secs(v.WaitLeft)} before it looks to go back",
            RegroupWait.Healing => $"back in at {ArmySystem.EvenPercent}% once healed (or {ArmySystem.ReengagePercent}% now)",
            RegroupWait.Reinforcements => $"waiting for its reinforcements, back in at {v.Need}%",
            RegroupWait.Odds => $"waiting for {v.Need}% of the enemy",
            _ => "going back in",
        };
        if (v.Wait is RegroupWait.Healing or RegroupWait.Reinforcements or RegroupWait.Odds && v.Need > ArmySystem.EvenPercent && v.PatienceLeft > 0)
            wait += $"; {ArmySystem.EvenPercent}% will do in {Secs(v.PatienceLeft)}";
        return $", outmatched: regrouping at {where} ({odds}; {wait})";
    }

    /// <summary>For an army kept up to strength (issue #444): what it is kept at, and what is being trained for it, or why not.</summary>
    private string KeepText(Army a)
    {
        if (!a.Keep) return "";
        var (manned, training) = _sim.Armies.Manned(a);
        bool rallied = _sim.Buildings.All.Any(b => b.Owner == a.Owner && b.RallyArmy == a.Id);
        string kinds = string.Join(", ", a.Makeup.Select(k => $"{_sim.Content.Units[k.Def].Name.ToLowerInvariant()} {k.Count}"));
        string state = !rallied ? "rally a building to it to train its losses"
            : manned >= a.KeptAt ? "up to strength"
            : training > 0 ? $"{training} training, {a.KeptAt - manned} more wanted"
            : $"{a.KeptAt - manned} short, waiting for goods or houses";
        return $"\nKept at {a.KeptAt} ({kinds}): {state}" + CounterText(a);
    }

    /// <summary>For an army training counters (ArmySystem.Counter.cs): what it trains for its losses now, and why.</summary>
    private string CounterText(Army a)
    {
        if (!a.Counters) return "";
        if (!_sim.Buildings.All.Any(b => b.Owner == a.Owner && b.RallyArmy == a.Id)) return "";
        var (unit, foe, foes) = _sim.Armies.CounterPlan(a);
        if (unit != null) return $"\nCountering: losses trained as {ArmySystem.Many(unit)}, who beat the {foes} {ArmySystem.FoeWord(foe)} you have met";
        return _sim.Armies.Seen(a.Owner).Any(n => n > 0)
            ? "\nCountering: nothing it trains beats the enemy seen, so losses are trained in kind"
            : "\nCountering: no enemy seen yet, so losses are trained in kind";
    }

    private void RefreshRallyArmy(Building? b)
    {
        bool show = b != null && b.Owner == PlayerControl.LocalPlayer && b.Def.Trains.Length > 0 && !b.Planned
                    && (b.RallyArmy != 0 || _sim.Armies.All.Any(a => a.Owner == PlayerControl.LocalPlayer));
        _rallyArmyButton.Visible = show;
        if (show) _rallyArmyButton.Text = b!.RallyArmy != 0 ? $"Reinforce army {b.RallyArmy}" : "Reinforce an army: none";
    }

    /// <summary>
    /// "Governor" for the selected town hall of yours: Off, Zones and On buttons for its mode, Growth, Army and
    /// Defence for its focus (see <see cref="GovernCommand"/>), and the Paint zones buttons, which drag out the
    /// zones a governor in Zones mode builds in (see <see cref="ZoneCommand"/>).
    /// </summary>
    private void BuildGovernorRow(VBoxContainer column)
    {
        _governorBox = new VBoxContainer { Name = "governor_box", Visible = false };
        _governorBox.AddThemeConstantOverride("separation", 4);
        var title = MakeLabel("Governor (runs this town for you; Shift+U steps off, zones, on; Ctrl+Shift+U steps the focus):", 13);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(360, 0);
        title.ThemeTypeVariation = UiStyle.Dim;
        _governorBox.AddChild(title);
        // What the governor is doing, in a line (AutomationSystem.Report).
        _governorReportLabel = MakeLabel("", 14);
        _governorReportLabel.Name = "governor_report";
        _governorReportLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _governorReportLabel.CustomMinimumSize = new Vector2(360, 0);
        _governorBox.AddChild(_governorReportLabel);
        var modes = new HBoxContainer();
        modes.AddThemeConstantOverride("separation", 4);
        _governorBox.AddChild(modes);
        foreach (var (mode, label, tip) in new[]
        {
            (GovernorMode.Off, "Off", "No governor: you run this town yourself."),
            (GovernorMode.Zones, "Zones", "The governor builds only inside the zones you paint round the town, each building in a zone of " +
                "its kind, and walls only along wall zones. It still trains for its focus."),
            (GovernorMode.On, "On", "Full control: the governor builds in the town and beyond it where a building is worth it " +
                "(storehouses and mines by ore, outposts toward enemies), walls toward threats and trains troops. It leaves keep-clear zones empty."),
        })
        {
            var m = mode;
            var button = MakeToolButton(label);
            button.Name = "governor_" + m.ToString().ToLowerInvariant();
            button.CustomMinimumSize = new Vector2(100, 0);
            button.TooltipText = tip + (m == GovernorMode.Off ? "" : " It makes idle workers in the town automatic, gives only orders you could give, and recommends research.");
            button.Pressed += () => _control.SetGovernorMode(m);
            modes.AddChild(button);
            _governorModeButtons.Add((button, m));
        }
        _governorFocusRow = new HBoxContainer();
        _governorFocusRow.AddThemeConstantOverride("separation", 4);
        _governorBox.AddChild(_governorFocusRow);
        foreach (var (focus, label, tip) in new[]
        {
            (GovernorFocus.Growth, "Growth", "Houses and farms as needed, workers up to " + AutomationSystem.WorkerTarget(GovernorFocus.Growth) +
                ", a storehouse and a smelter."),
            (GovernorFocus.Army, "Army", "Houses and farms as needed, workers up to " + AutomationSystem.WorkerTarget(GovernorFocus.Army) +
                ", a barracks and a steady stream of mixed soldiers."),
            (GovernorFocus.Defence, "Defence", "Houses and farms as needed, workers up to " + AutomationSystem.WorkerTarget(GovernorFocus.Defence) +
                ", a barracks, a watchtower at each corner of the town, and archers."),
        })
        {
            var f = focus;
            var button = MakeToolButton(label);
            button.Name = "governor_" + f.ToString().ToLowerInvariant();
            button.CustomMinimumSize = new Vector2(100, 0);
            button.TooltipText = "Focus: " + tip + " Picking a focus with the governor off turns it on.";
            button.Pressed += () => _control.SetGovernor(f);
            _governorFocusRow.AddChild(button);
            _governorButtons.Add((button, f));
        }
        _zoneBox = new VBoxContainer { Name = "zone_box" };
        _zoneBox.AddThemeConstantOverride("separation", 4);
        var zoneTitle = MakeLabel("Paint zones (drag on the ground; the last painted wins):", 13);
        zoneTitle.ThemeTypeVariation = UiStyle.Dim;
        _zoneBox.AddChild(zoneTitle);
        HBoxContainer? zoneRow = null;
        int n = 0;
        foreach (var (kind, label, tip) in new[]
        {
            (ZoneKind.Homes, "Homes", "Houses go here."),
            (ZoneKind.Farms, "Farms", "Farms and orchards go here."),
            (ZoneKind.Industry, "Industry", "Storehouses, quarries, mines, smelters and workshops go here."),
            (ZoneKind.Military, "Military", "Barracks, towers and listening posts go here."),
            (ZoneKind.Wall, "Wall", "The governor lays a wall along it, with a gate in the middle of a long one."),
            (ZoneKind.KeepClear, "Keep clear", "Nothing is built here, in Zones mode or On: roads, fields of fire, room to grow."),
            (ZoneKind.None, "Rub out", "Rubs out the zones under it."),
        })
        {
            if (n++ % 4 == 0)
            {
                zoneRow = new HBoxContainer();
                zoneRow.AddThemeConstantOverride("separation", 4);
                _zoneBox.AddChild(zoneRow);
            }
            var k = kind;
            var button = MakeToolButton(label);
            button.Name = "zone_" + (k == ZoneKind.KeepClear ? "keep_clear" : k == ZoneKind.None ? "rub_out" : k.ToString().ToLowerInvariant());
            button.CustomMinimumSize = new Vector2(88, 0);
            button.AddThemeColorOverride("font_color", k == ZoneKind.None ? Colors.White : SelectionRenderer.ZoneColor(k).Lightened(0.25f));
            button.TooltipText = tip + " Zones are yours, for every governor in Zones mode; keep-clear zones count in On mode too. " +
                                 $"Up to {Zone.MaxSide} columns a side. Right click or Esc to stop.";
            button.Pressed += () => _control.TogglePaintZone(k);
            zoneRow!.AddChild(button);
            _zoneButtons.Add((button, k));
        }
        _governorBox.AddChild(_zoneBox);
        BuildReserveRow();
        _townGuardLabel = MakeLabel("", 13);
        _townGuardLabel.Name = "town_guard";
        _townGuardLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _townGuardLabel.CustomMinimumSize = new Vector2(360, 0);
        _townGuardLabel.ThemeTypeVariation = UiStyle.Dim;
        _governorBox.AddChild(_townGuardLabel);
        _townDefenceButton = MakeToolButton("Town defence");
        _townDefenceButton.Name = "town_defence";
        _townDefenceButton.ToggleMode = true;
        _townDefenceButton.TooltipText = "The governor keeps a town guard of soldiers you can spare (idle ones in the town, not in an army or holding), " +
            "gathers it on the side enemies come from, and when they outnumber the town's soldiers calls spare soldiers nearby to help and alerts you. " +
            "Click to turn it off or on for this town.";
        _townDefenceButton.Pressed += () => _control.ToggleTownDefence();
        _governorBox.AddChild(_townDefenceButton);
        _governorResearchButton = MakeToolButton("Governors research");
        _governorResearchButton.Name = "governor_research";
        _governorResearchButton.ToggleMode = true;
        _governorResearchButton.TooltipText = "On: your governors research the techs their focus needs (Farming first) once you can pay, " +
            "keeping your reserves, whenever nothing is being researched. Off: they only recommend them. For all your towns.";
        _governorResearchButton.Pressed += () => _control.ToggleGovernorResearch();
        _governorBox.AddChild(_governorResearchButton);
        _bellButton = MakeToolButton("Ring the bell (Ctrl+E)");
        _bellButton.Name = "ring_bell";
        _bellButton.Visible = false;
        _bellButton.Pressed += () => _control.RingBell();
        _governorBox.AddChild(_bellButton);
        column.AddChild(_governorBox);
    }

    /// <summary>
    /// "Keep in reserve": a button per good with the amount your governors (and rebuild orders, automatic houses and farms,
    /// automatic caravans) leave untouched (see <see cref="ReserveCommand"/>). Click for more, right click for less.
    /// </summary>
    private void BuildReserveRow()
    {
        _reserveBox = new VBoxContainer { Name = "reserve_box" };
        _reserveBox.AddThemeConstantOverride("separation", 4);
        var title = MakeLabel("Keep in reserve (the governor spends none of it; your own orders still may):", 13);
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(360, 0);
        title.ThemeTypeVariation = UiStyle.Dim;
        _reserveBox.AddChild(title);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        _reserveBox.AddChild(row);
        foreach (var good in ReserveGoods)
        {
            var g = good;
            var button = MakeToolButton("");
            button.Name = "reserve_" + g.ToString().ToLowerInvariant();
            button.Icon = UiIcons.For(g);
            button.CustomMinimumSize = new Vector2(70, 0);
            button.TooltipText = $"{Goods.Name(g)} your governors keep in reserve, in every town: they wait rather than spend it on buildings, " +
                                 "upgrades, walls, roads or training, and so do rebuild orders, the houses and farms of automatic workers, " +
                                 "and automatic caravans. Click for more, right click for less.";
            button.Pressed += () => _control.CycleReserve(g);
            button.GuiInput += e =>
            {
                if (e is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
                    _control.CycleReserve(g, back: true);
            };
            row.AddChild(button);
            _reserveButtons.Add((button, g));
        }
        _governorBox.AddChild(_reserveBox);
    }

    /// <summary>"the wolf den at 171,216": a den named for the governor's report.</summary>
    private static string DenWords(Rts.Sim.Units.Lair den) => $"the {den.Monster.Name.ToLowerInvariant()} den at {den.X},{den.Z}";

    /// <summary>The governor's last report as a line: "Building a house: housing is nearly full (12 of 30 workers)".</summary>
    private string GovernorReportText(Building hall)
    {
        if (_sim.Automation.Report(hall.Id) is not { } r) return "The governor is looking the town over.";
        string what = r.Unit != null ? Article(r.Unit.Name.ToLowerInvariant())
            : r.Building == null ? "" : Article(r.Building.Name.ToLowerInvariant());
        string why = r.Unit != null ? ": the town wants more workers"
            : r.Building == null ? "" : r.Building.UpgradeOf != null ? ": the town has its workers, so it grows next"
            : r.Building.Plants > 0 ? (r.Den != null ? $": {DenWords(r.Den)} keeps the workers from the woods" : ": to keep the town in wood")
            : r.Building.IsQuarry ? (r.Building.Gives(Good.Food) ? ": food is short and no farm can be built" : ": the town is short of stone or ore")
            : r.Building.Kind switch
        {
            BuildingKind.House => ": housing is nearly full",
            BuildingKind.Farm => ": food is running short",
            BuildingKind.Storehouse => ": to keep stores near the work",
            BuildingKind.Smelter => ": there is iron ore to smelt",
            BuildingKind.Barracks => ": to train the town's soldiers",
            BuildingKind.Tower => ": to watch the town's corners",
            BuildingKind.ListeningPost => ": to listen toward the enemy",
            _ => "",
        };
        string line = r.Task switch
        {
            GovernorTask.Building => $"Building {what}{why}",
            GovernorTask.Saving => $"Saving for {what}{why}: {r.Need} more {Goods.Name(r.Short).ToLowerInvariant()}" +
                                   (r.Reserved ? " (you keep it in reserve)" : "") +
                                   (r.Short == Good.Wood && r.Den != null ? $" ({DenWords(r.Den)} keeps the workers from the woods)" : ""),
            GovernorTask.Planting => r.Den != null ? $"Planting trees at the forester's lodge: {DenWords(r.Den)} keeps the workers from the woods"
                : "Planting trees at the forester's lodge to keep the town in wood",
            GovernorTask.Blocked => r.Den != null ? $"Short of wood: {DenWords(r.Den)} keeps the workers from the woods. Clear it to cut there"
                : "Short of wood",
            GovernorTask.Cramped => $"No room to grow into {what}: raised ground or a building is in the way beside the hall. Clear it so the town can grow",
            GovernorTask.Rebuilding => $"Putting back the {r.Building?.Name.ToLowerInvariant() ?? "building"} the town lost",
            GovernorTask.Walling => "Walling the town",
            GovernorTask.Upgrading => r.Building != null ? $"Upgrading to {what}" : "Upgrading the town's buildings out of spare goods",
            GovernorTask.Strengthening => "Strengthening the town's wall out of spare goods",
            GovernorTask.Paving => "Paving a road",
            GovernorTask.Blueprint => $"Building your blueprint {r.Blueprint}",
            GovernorTask.Waiting => (_sim.Economy.Researching(hall.Owner) == r.Tech ? $"Waiting for {r.Tech?.Name} to be researched"
                    : _sim.Automation.GovernorResearches(hall.Owner) ? $"Saving to research {r.Tech?.Name ?? "a tech"}"
                    : $"Waiting for you to research {r.Tech?.Name ?? "a tech"}") +
                $": food is short and {(r.Building?.Name.ToLowerInvariant() ?? "farm")}s need it",
            _ => "All is well: the town has what it needs",
        };
        return $"{line} ({r.Workers} of {r.WorkerTarget} workers).";
    }

    /// <summary>The blueprint tool's hint: what goes in where you point, and what is left out and why.</summary>
    private string DescribeBlueprintTool()
    {
        var spots = _control.BlueprintSpots;
        int fit = 0;
        var why = new SortedDictionary<string, int>(System.StringComparer.Ordinal);
        foreach (var s in spots)
        {
            if (s.Fits) { fit++; continue; }
            string reason = s.Result switch
            {
                PlaceResult.Crowded => "too close to another building",
                PlaceResult.Uneven => "the ground is too steep",
                PlaceResult.Blocked => "something is in the way",
                PlaceResult.NoWater => "it must stand beside water",
                PlaceResult.NotDeep => "it must stand in the deep caves",
                PlaceResult.OnlyOne => "you have one already",
                _ => "off the map",
            };
            string key = $"{s.Def.Name.ToLowerInvariant()}: {reason}";
            why[key] = why.GetValueOrDefault(key) + 1;
        }
        int waiting = 0;
        foreach (var s in spots)
            if (s.Result == PlaceResult.Locked) waiting++;
        string name = _control.PlacingBlueprint?.Name ?? "";
        string line = spots.Count == 0 ? $"Placing {name}: point at the ground"
            : fit == 0 ? $"Placing {name}: none of it fits here"
            : $"Placing {name}: left click plans its {fit} buildings, started in order as the goods come in";
        if (waiting > 0) line += $"   ({waiting} wait for research)";
        if (why.Count > 0)
        {
            var parts = new List<string>();
            foreach (var (k, n) in why) parts.Add(n > 1 ? $"{n} x {k}" : k);
            line += "\nLeft out (red): " + string.Join("; ", parts);
        }
        return line + $"\n{KeyOf("blueprint_turn")} turns it (now {_control.BlueprintTurns * 90} degrees), Shift+click to lay another, right click or Esc to stop";
    }

    private static string Article(string name) => (name.Length > 0 && "aeiou".Contains(name[0]) ? "an " : "a ") + name;

    /// <summary>Shows the governor buttons for a town hall of yours.</summary>
    private void RefreshGovernor(Building? b)
    {
        bool show = b != null && b.Owner == PlayerControl.LocalPlayer && b.Def.Kind == BuildingKind.TownHall && !b.Planned;
        _governorBox.Visible = show;
        if (!show) return;
        foreach (var (button, mode) in _governorModeButtons) button.SetPressedNoSignal(b!.GovernorMode == mode);
        foreach (var (button, focus) in _governorButtons) button.SetPressedNoSignal(b!.Governor == focus);
        bool painting = _control.Tool == PlayerControl.ToolMode.Zone;
        _zoneBox.Visible = b!.GovernorMode != GovernorMode.Off || painting;
        _governorReportLabel.Visible = _reserveBox.Visible = b.Governor != GovernorFocus.None;
        if (_governorReportLabel.Visible) _governorReportLabel.Text = GovernorReportText(b);
        foreach (var (button, good) in _reserveButtons)
        {
            int keep = _sim.Economy.Reserve(PlayerControl.LocalPlayer, good);
            button.Text = keep.ToString(System.Globalization.CultureInfo.InvariantCulture);
            button.SetPressedNoSignal(keep > 0);
        }
        foreach (var (button, kind) in _zoneButtons) button.SetPressedNoSignal(painting && _control.PaintZone == kind);
        int guard = _sim.Combat.TownGuardCount(b!);
        _townGuardLabel.Visible = b.Governor != GovernorFocus.None || guard > 0;
        _townGuardLabel.Text = b.Governor == GovernorFocus.None
            ? $"{guard} soldiers guard this hall; with a governor they defend the whole town"
            : guard == 0
                ? KeyBindings.Keys("Town guard: none. Select soldiers and press Shift+V (or Alt+right-click this hall) to hand them to the governor")
                : $"Town guard: {guard} soldier{(guard == 1 ? "" : "s")}, sent after enemies you see within {CombatSystem.TownReach} columns";
        _townDefenceButton.Visible = b.Governor != GovernorFocus.None;
        _townDefenceButton.SetPressedNoSignal(!b.TownDefenceOff);
        _townDefenceButton.Text = b.TownDefenceOff
            ? "Town defence: off (click to turn on)"
            : $"Town defence: on (guard of {AutomationSystem.GuardTarget(b.Governor)}{(b.AlarmUntil > _sim.Tick ? ", alarm raised" : "")})";
        bool researches = _sim.Automation.GovernorResearches(PlayerControl.LocalPlayer);
        _governorResearchButton.Visible = b.Governor != GovernorFocus.None;
        _governorResearchButton.SetPressedNoSignal(researches);
        _governorResearchButton.Text = researches ? "Governors research: on (click to only recommend)" : "Governors research: off (click to let them)";
        RefreshBell(b!);
    }

    /// <summary>The watch bell button of a town hall of yours (see <see cref="RingBellCommand"/>), once you have Watch bell.</summary>
    private void RefreshBell(Building b)
    {
        var bell = _sim.Economy.TownBell(PlayerControl.LocalPlayer);
        _bellButton.Visible = bell != null;
        if (bell == null) return;
        int called = _sim.Combat.CalledCount(b);
        int rest = (b.BellWait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
        _bellButton.Text = called > 0 ? $"Called to arms: {called} worker{(called == 1 ? "" : "s")} (bell rests {rest}s)"
            : rest > 0 ? $"The bell rests {rest}s" : KeyBindings.Keys("Ring the bell (Ctrl+E)");
        _bellButton.Disabled = !_sim.Combat.CanRing(PlayerControl.LocalPlayer, b);
        _bellButton.TooltipText = $"Your workers within {bell.Radius} columns of this hall drop their work and defend the town for " +
                                  $"{bell.Ticks / Simulation.TicksPerSecond} seconds: they gather here and go after the enemies you see in the town, " +
                                  $"their blows land {100 + bell.Percent}% as hard and they do not break. Then they go back to work " +
                                  $"(automatic workers by themselves). The bell rests {bell.Wait / Simulation.TicksPerSecond} seconds from the ringing.";
    }

    /// <summary>Shows the supply buttons for a finished storage building of yours.</summary>
    private void RefreshSupply(Building? b)
    {
        bool show = b != null && b.Owner == PlayerControl.LocalPlayer && b.Def.Storage && b.Active;
        _supplyBox.Visible = show;
        if (!show) return;
        foreach (var g in Goods.All)
        {
            int want = b!.Supply[(int)g];
            var button = _supplyButtons[(int)g];
            button.Text = want > 0 ? $"{Goods.Name(g)}: {want}" : $"{Goods.Name(g)}: -";
            button.SetPressedNoSignal(want > 0);
        }
    }

    /// <summary>Updates the HUD: buttons, banner and selection box every frame, texts ten times a second.</summary>
    private void OnKeysChanged() => _textDirty = true;

    public void Refresh(double delta)
    {
        _pauseButton.SetPressedNoSignal(_clock.Paused);
        _techButton.SetPressedNoSignal(_control.TechTreeOpen);
        _autoButton.SetPressedNoSignal(_sim.Economy.AutoWorkers(PlayerControl.LocalPlayer));
        _rebuildButton.SetPressedNoSignal(_sim.Economy.Rebuilds(PlayerControl.LocalPlayer));
        _techPanel.Visible = _control.TechTreeOpen;
        _prioritiesButton.SetPressedNoSignal(_control.PrioritiesOpen);
        if (_control.PrioritiesOpen && !_prioritiesPanel.Visible)
        {
            _prioritiesPanel.Visible = true;
            _prioritiesPanel.Opened();
        }
        _prioritiesPanel.Visible = _control.PrioritiesOpen;
        _empireButton.SetPressedNoSignal(_control.EmpireOpen);
        if (_control.EmpireOpen && !_empirePanel.Visible)
        {
            _empirePanel.Visible = true;
            _empirePanel.Opened();
        }
        _empirePanel.Visible = _control.EmpireOpen;
        if (_control.EmpireOpen) _empirePanel.Refresh(delta);
        _blueprintPanel.Visible = _control.BlueprintsOpen;
        if (_control.BlueprintsOpen) _blueprintPanel.Refresh();
        for (int i = 0; i < _speedButtons.Count; i++) _speedButtons[i].SetPressedNoSignal(!_clock.Paused && i == _clock.SpeedIndex);
        _pausedBanner.Visible = _clock.Paused;
        string space = KeyBindings.Text("pause");
        _pausedHint.Text = WatchingLive ? "Watching the match: a player has paused it." : Watching ? $"Watching a replay. {space} to play." : MatchOver ? $"The match is over. {space} lets it run on." : $"Orders can still be given. {space} to resume.";
        // Only a player still in a match of two or more can give up; once it is over for them, the button shows the results.
        _surrenderButton.Visible = !Watching && (MatchOver || _sim.Match.Players.Count >= 2 && _sim.Match.InPlay(PlayerControl.LocalPlayer));
        _surrenderButton.Text = MatchOver ? "Results" : "Surrender";
        // Save: until the match is over, and only a match that can be played back (issue #379).
        _saveButton.Visible = !MatchOver && !Watching;
        _saveButton.Disabled = CannotSave != null;
        _saveButton.TooltipText = KeyBindings.Keys(CannotSave == null
            ? "[F10] Save the match, to carry on with it later from the start screen's Saved games"
            : $"This match cannot be saved: {CannotSave}");
        if (_savedLabel.Visible && (_savedShown += delta) > 4) _savedLabel.Visible = false;
        if (MatchOver) _surrenderPanel.Visible = false;
        _box.Active = _control.Dragging;
        _box.Rect = _control.DragRect;
        _box.QueueRedraw();
        _alerts.Refresh(delta, _clock.Paused);
        PlaceTopRows();
        PlaceAlerts();
        PlaceUnderBar();
        // The tabs sit just above the key hints in the bottom right corner, however many lines they take, and the
        // minimap just above the tabs.
        _tabs.OffsetBottom = _tabs.OffsetTop = _toolLabel.Text.Length > 0 ? -10 - _toolLabel.Size.Y - 6 : -12;
        _minimap.OffsetBottom = _minimap.OffsetTop = _tabs.OffsetTop - _tabs.Size.Y - 4;
        _minimap.Refresh();

        _textTimer -= delta;
        if (_textTimer > 0 && !_textDirty) return;
        _textTimer = 0.1;
        _textDirty = false;
        ShowStock();

        long seconds = _sim.Tick / Simulation.TicksPerSecond;
        _clockLabel.Text = $"{seconds / 60:00}:{seconds % 60:00}   {GameClock.Label(_clock.Speed)}";
        float hour = _lighting.Hour;
        var cycle = _lighting.Cycle;
        float trueHour = cycle.TrueHour(_sim.Tick);
        int minutes = (int)(trueHour * 60) / 15 * 15; // a quarter of an hour at a time, so it doesn't flicker
        var weather = cycle.Weather;
        string clock = $"{minutes / 60:00}:{minutes % 60:00}";
        string ground = _sim.Conditions.Wetness >= Conditions.MuddyFrom ? "  Muddy" : _sim.Conditions.Damp ? "  Damp" : "";
        string sky = weather == Weather.Gale ? $"Gale from {QuarterShort(_sim.Conditions.WindFrom)}" : DayCycle.Name(weather);
        _dayButton.Text = !cycle.On ? "Day" : (weather == Weather.Clear ? clock : $"{clock}  {sky}") + ground;
        _dayButton.TooltipText = DescribeConditions(trueHour, weather);
        bool night = DayCycle.IsNight(hour);
        if (night != _dayIsNight)
        {
            _dayIsNight = night;
            _dayButton.Icon = UiIcons.Get(night ? "moon" : "sun");
        }
        _selectionLabel.Text = DescribeSelection();
        _selectionPanel.Visible = _selectionLabel.Text.Length > 0;
        bool one = _control.Selected.Count == 1 && _sim.Buildings.Get(_control.SelectedBuilding) == null && _sim.Cities.Get(_control.SelectedCity) == null;
        _bodyChart.Show(_sim, one ? _control.Selected[0] : 0);
        _descriptionLabel.Text = DescribeUnitType();
        _descriptionLabel.Visible = _descriptionLabel.Text.Length > 0;
        RefreshButtons();
        // A tool's own hint always shows; the list of keys only with the Controls tab open.
        _toolLabel.Text = _control.Tool == PlayerControl.ToolMode.Select && !ControlsOpen ? "" : DescribeTool();
        _researchLabel.Text = DescribeResearch();
        if (_techPanel.Visible) _techPanel.Refresh();
        if (_prioritiesPanel.Visible) _prioritiesPanel.Refresh();
    }

    private string DescribeResearch()
    {
        int player = PlayerControl.LocalPlayer;
        var tech = _sim.Economy.Researching(player);
        return tech == null ? "" : $"Researching {tech.Name} {100L * _sim.Economy.ResearchTicks(player) / tech.ResearchTicks}%";
    }

    /// <summary>The first tech the player still needs for something, as text ("needs Farming"), or null if none.</summary>
    private string? Needs(IReadOnlyList<TechDef> requires, FactionDef? faction)
    {
        int player = PlayerControl.LocalPlayer;
        if (faction != null && faction != _sim.Economy.Faction(player)) return $"{faction.Name} only";
        return _sim.Economy.MissingTech(player, requires) is { } t ? $"needs {t.Name}" : null;
    }

    /// <summary>The tech that allows roads, if roads need one.</summary>
    private TechDef? RoadTech()
    {
        foreach (var t in _sim.Content.Techs)
        foreach (var e in t.Effects)
            if (e.Type == TechEffectType.Roads) return t;
        return null;
    }

    /// <summary>
    /// Greys out what the player cannot afford or lacks the techs for, and shows train buttons for their own
    /// finished building that trains units.
    /// </summary>
    /// <summary>
    /// The tooltip of the time of day button: the time, the weather and what is coming, and what they do to
    /// sight and aim (see <see cref="Conditions"/>).
    /// </summary>
    /// <summary>The short name of a quarter of the compass (0 north, clockwise): N, NE, E and so on.</summary>
    public static string QuarterShort(int from) => new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" }[((from % 8) + 8) % 8];

    /// <summary>What a gale from quarter <paramref name="from"/> does, for the tooltip and the warning.</summary>
    public static string GaleWords(int from) =>
        $"Shots with the wind (toward the {Conditions.Quarters[(from + 4) % 8]}) strike {Conditions.TailwindDamage}% harder; "
        + $"shots into it miss {Conditions.GaleMiss}% more. Fires run downwind";

    private string DescribeConditions(float hour, Weather weather)
    {
        var cycle = _lighting.Cycle;
        var c = _sim.Conditions;
        if (!cycle.On)
            return (cycle.AlwaysDay ? "Always day." : "Day and night are off for this match: it is always a clear day.") +
                   " Units see as far as usual and every shot lands.";
        var sb = new System.Text.StringBuilder();
        sb.Append($"Day {cycle.Day(_sim.Tick)}, {DayCycle.PartOf(hour).ToLowerInvariant()}, {DayCycle.Name(weather).ToLowerInvariant()}.");
        if (c.Next != c.Weather)
        {
            float hours = (c.ChangesAt - _sim.Tick) / (float)Conditions.HourTicks;
            string from = c.Next == Weather.Gale ? $" from the {Conditions.Quarters[c.WindFrom]}" : "";
            sb.Append($" {DayCycle.Name(c.Next)}{from} coming in about {Mathf.Max(1, Mathf.RoundToInt(hours))} h.");
        }
        if (c.Weather == Weather.Gale)
            sb.Append($"\nA gale blows from the {Conditions.Quarters[c.WindFrom]}. {GaleWords(c.WindFrom)}, the swamp's mist is blown away "
                + "and the ground dries fast. Put your archers upwind of the enemy.");
        int dark = c.SightPercent(-1, -1, false), lit = c.SightPercent(-1, -1, true);
        sb.Append($"\nUnits see {dark}% as far as on a clear day");
        if (lit > dark) sb.Append($", and {lit}% into the light of lanterns, torches, campfires and lava");
        sb.Append('.');
        if (c.Part != DayPart.Day && c.Weather is Weather.Storm or Weather.Gale) sb.Append($" The {DayCycle.Name(c.Weather).ToLowerInvariant()} has put out torches and campfires.");
        int hit = c.HitChance(-1, -1);
        sb.Append(hit < 100 ? $"\nArchers and mages hit {hit}% of their shots at targets out of the light." : c.Weather == Weather.Gale ? "" : "\nEvery shot lands.");
        sb.Append("\nIn the swamp, mist cuts sight by a quarter at night and in the morning.");
        int wet = c.Wetness;
        if (c.Damp)
            sb.Append($"\nThe ground is {(wet >= Conditions.MuddyFrom ? "muddy" : "damp")} ({wet}% wet): off the roads, units on grass and soil "
                + $"go {100 - c.MudPace(BlockType.Grass, false)}% slower, carts and siege engines {100 - c.MudPace(BlockType.Grass, true)}%. "
                + $"Farms work {c.FieldPercent - 100}% faster in the wet.");
        else
            sb.Append(wet > 0 ? $"\nThe ground is drying ({wet}% wet). Rain turns it to mud from {Conditions.DampFrom}%." : "\nThe ground is dry. Rain turns it to mud.");
        if (c.Weather == Weather.Storm) sb.Append($"\nFelling trees in the storm takes {Conditions.StormFelling}% longer.");
        sb.Append(cycle.AlwaysDay ? "\nAlways day (the look only): click to show the real time of day."
            : "\nClick to keep the world lit as by day (the look only: units still see as the time and weather allow).");
        return sb.ToString();
    }

    /// <summary>The Beat the charge button: shown with war drummers selected, greyed out with the seconds left until one is ready.</summary>
    private void RefreshCharge()
    {
        var drummers = _control.OwnDrummers();
        _chargeButton.Visible = drummers.Count > 0;
        if (drummers.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue;
        foreach (int id in drummers)
        {
            int i = u.IndexOf(id);
            wait = Math.Min(wait, _sim.Combat.CanCharge(i) ? 0 : Math.Max(1, u.DrumWait[i]));
        }
        _chargeButton.Disabled = wait > 0;
        _chargeButton.Text = KeyBindings.Keys(wait == 0 ? "Beat the charge  [Ctrl+C]"
            : $"Drum ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s");
    }

    /// <summary>
    /// The Forced march button: shown with units that can be pushed on a forced march selected, greyed out with the
    /// seconds left until one of them is ready; says how many are ready.
    /// </summary>
    private void RefreshMarch()
    {
        var marchers = _control.OwnMarchers();
        _marchButton.Visible = marchers.Count > 0;
        if (marchers.Count == 0) return;
        var u = _sim.Units;
        int ready = 0, wait = int.MaxValue;
        foreach (int id in marchers)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToMarch(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.MarchWait[i]));
        }
        _marchButton.Disabled = ready == 0;
        _marchButton.Text = KeyBindings.Keys(ready > 0 ? (ready == marchers.Count ? "Forced march  [Ctrl+W]" : $"Forced march ({ready})  [Ctrl+W]")
            : $"March ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s");
    }

    /// <summary>
    /// The Firebrands button: shown with soldiers who can carry one selected, greyed out when all of them carry one or it is
    /// raining; says how many are lit and how long the first goes on burning.
    /// </summary>
    private void RefreshBrands()
    {
        var bearers = _control.OwnBrandBearers();
        var u = _sim.Units;
        int lit = 0, left = 0;
        foreach (int id in bearers)
        {
            int i = u.IndexOf(id);
            if (!_sim.Combat.Brand(i)) continue;
            lit++;
            left = Math.Max(left, _sim.Combat.BrandFor(i));
        }
        // Shown only when it matters, so it takes no room in the panel otherwise: a firebrand already lit, or a troll
        // (whose wounds fire stops closing) in sight within BrandReach columns of the selection.
        _brandButton.Visible = bearers.Count > 0 && (lit > 0 || TrollInSight(bearers[0]));
        if (!_brandButton.Visible) return;
        bool rain = !_sim.Fire.CanKindle;
        _brandButton.Disabled = rain || lit == bearers.Count;
        int s = (left + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
        _brandButton.Text = rain ? "No firebrands in the rain"
            : lit == 0 ? KeyBindings.Keys("Firebrands  [Ctrl+Shift+F]")
            : lit == bearers.Count ? $"Firebrands lit ({s}s)"
            : KeyBindings.Keys($"Firebrands ({lit}/{bearers.Count} lit)  [Ctrl+Shift+F]");
    }

    /// <summary>How near (columns) a troll in sight has to be to the selection for the Firebrands button to show.</summary>
    private const int BrandReach = 48;

    /// <summary>True if the local player sees a unit fire sears (a troll) not their own within BrandReach of unit id.</summary>
    private bool TrollInSight(int id)
    {
        var u = _sim.Units;
        int b = u.IndexOf(id);
        if (b < 0) return false;
        int bx = u.X[b].FloorToInt(), bz = u.Z[b].FloorToInt(), me = PlayerControl.LocalPlayer;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] == me || u.Hp[i] <= 0 || _sim.Content.Units[u.Def[i]].SearTicks == 0) continue;
            int dx = u.X[i].FloorToInt() - bx, dz = u.Z[i].FloorToInt() - bz;
            if (dx * dx + dz * dz > BrandReach * BrandReach) continue;
            if (_sim.Vision.SeesUnit(me, i)) return true;
        }
        return false;
    }

    /// <summary>
    /// The Smoke bomb button: shown with units that can throw smoke bombs selected, greyed out with the seconds left until
    /// one of them is ready; says how many are ready.
    /// </summary>
    private void RefreshSmoke()
    {
        var smokers = _control.OwnSmokers();
        _smokeButton.Visible = smokers.Count > 0;
        if (smokers.Count == 0) return;
        var u = _sim.Units;
        int ready = 0, wait = int.MaxValue;
        foreach (int id in smokers)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToSmoke(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.SmokeWait[i]));
        }
        _smokeButton.Disabled = ready == 0;
        _smokeButton.Text = KeyBindings.Keys(ready > 0 ? "Smoke bomb  [Ctrl+B]"
            : $"Smoke ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s");
    }

    /// <summary>
    /// The Caltrops button: shown with units that can scatter caltrops selected, greyed out with the seconds left until
    /// one of them is ready.
    /// </summary>
    private void RefreshCaltrops()
    {
        var scatterers = _control.OwnScatterers();
        _caltropsButton.Visible = scatterers.Count > 0;
        if (scatterers.Count == 0) return;
        var u = _sim.Units;
        int ready = 0, wait = int.MaxValue;
        foreach (int id in scatterers)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToCaltrop(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.CaltropWait[i]));
        }
        _caltropsButton.Disabled = ready == 0;
        _caltropsButton.Text = KeyBindings.Keys(ready > 0 ? "Caltrops  [Ctrl+F]"
            : $"Caltrops ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s");
    }

    /// <summary>
    /// The Dig in button and the button for the kind of works: shown with foot soldiers that can dig in selected, the
    /// first naming what they would throw up, greyed out while none of them is ready.
    /// </summary>
    private void RefreshDigIn()
    {
        var diggers = _control.OwnEntrenchers();
        _digInButton.Visible = _digKindButton.Visible = diggers.Count > 0;
        if (diggers.Count == 0) return;
        var ready = diggers.FindAll(id => _sim.Combat.ReadyToDig(_sim.Units.IndexOf(id)));
        _digInButton.Disabled = ready.Count == 0;
        var (kind, _, _) = _control.DigPlan(ready.Count > 0 ? ready : diggers);
        _digInButton.Text = KeyBindings.Keys($"Dig in: {WorkName(kind)}  [Ctrl+Shift+D]");
        _digKindButton.Text = _control.DigKind is { } k ? $"Works: {WorkName(k)}" : "Works: suited";
    }

    /// <summary>A kind of field work as the panels name it.</summary>
    public static string WorkName(FieldWorkKind kind) => kind switch
    {
        FieldWorkKind.Stakes => "stakes",
        FieldWorkKind.Trench => "trench",
        FieldWorkKind.Barricade => "barricade",
        _ => "camp",
    };

    /// <summary>
    /// The Glamour button: shown with enchanters that can weave illusions selected, greyed out with the seconds left until
    /// one of them is ready, or while there is too little mana.
    /// </summary>
    private void RefreshGlamour()
    {
        var casters = _control.OwnGlamourers();
        _glamourButton.Visible = casters.Count > 0;
        if (casters.Count == 0) return;
        var u = _sim.Units;
        int ready = 0, wait = int.MaxValue;
        foreach (int id in casters)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToGlamour(i)) ready++;
            else if (u.GlamourWait[i] > 0) wait = Math.Min(wait, u.GlamourWait[i]);
        }
        _glamourButton.Disabled = ready == 0;
        _glamourButton.Text = KeyBindings.Keys(ready > 0 ? "Glamour  [Ctrl+L]"
            : wait != int.MaxValue ? $"Glamour ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : $"Glamour (needs {_sim.Content.Combat.Glamour.Mana} mana)");
    }

    /// <summary>
    /// The Molt button: shown with hive units that can molt selected, greyed out while none of them is hurt enough;
    /// says how many are molting.
    /// </summary>
    private void RefreshMolt()
    {
        var molters = _control.OwnMolters();
        _moltButton.Visible = molters.Count > 0;
        if (molters.Count == 0) return;
        var u = _sim.Units;
        int ready = 0, molting = 0;
        foreach (int id in molters)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToMolt(i)) ready++;
            if (_sim.Combat.Molting(i)) molting++;
        }
        _moltButton.Disabled = ready == 0;
        _moltButton.Text = KeyBindings.Keys(ready > 0 ? $"Molt {ready}  [Ctrl+M]" : molting > 0 ? $"{molting} molting" : "Molt  [Ctrl+M]");
    }

    /// <summary>The Stampede and Let out buttons: shown with your finished beast pen selected, greyed out while it keeps no beasts.</summary>
    private void RefreshPen()
    {
        var pen = _control.SelectedPen();
        bool show = pen != null || _control.Tool == PlayerControl.ToolMode.Stampede;
        _stampedeButton.Visible = show;
        _letOutButton.Visible = pen != null;
        _stampedeButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Stampede);
        if (pen == null) return;
        int kept = _sim.Combat.PenCount(pen.Id);
        _stampedeButton.Disabled = kept == 0 && _control.Tool != PlayerControl.ToolMode.Stampede;
        _letOutButton.Disabled = kept == 0;
    }

    /// <summary>The Fairy path button: shown with units that could take the paths selected (you know them and have two rings).</summary>
    private void RefreshFairyPath()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.FairyPath;
        _pathButton.Visible = _control.OwnPathfarers().Count > 0 || tool;
        _pathButton.SetPressedNoSignal(tool);
    }

    /// <summary>
    /// The Blinding dark button: shown with shadow casters that can cast darkness selected, greyed out with the seconds
    /// left until the first is ready, or the mana it needs.
    /// </summary>
    private void RefreshDarkness()
    {
        var casters = _control.OwnDarkeners();
        bool tool = _control.Tool == PlayerControl.ToolMode.Darkness;
        _darkButton.Visible = casters.Count > 0 || tool;
        _darkButton.SetPressedNoSignal(tool);
        if (casters.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in casters)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToDarken(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.DarkWait[i]));
        }
        int mana = _sim.Content.Combat.Darkness.Mana;
        bool poor = _sim.Economy.Player(PlayerControl.LocalPlayer).Mana < mana;
        _darkButton.Disabled = (ready == 0 || poor) && !tool;
        _darkButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Dark ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : poor ? $"Blinding dark: needs {mana} mana"
            : "Blinding dark  [Ctrl+T]");
    }

    /// <summary>
    /// The Enchanted sleep button: shown with enchanters that can cast a sleep selected, greyed out with the seconds left
    /// until the first is ready, or the mana it needs.
    /// </summary>
    private void RefreshSlumber()
    {
        var casters = _control.OwnSleepers();
        bool tool = _control.Tool == PlayerControl.ToolMode.Slumber;
        _sleepButton.Visible = casters.Count > 0 || tool;
        _sleepButton.SetPressedNoSignal(tool);
        if (casters.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in casters)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToSlumber(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.SleepWait[i]));
        }
        int mana = _sim.Content.Combat.Slumber.Mana;
        bool poor = _sim.Economy.Player(PlayerControl.LocalPlayer).Mana < mana;
        _sleepButton.Disabled = (ready == 0 || poor) && !tool;
        _sleepButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Sleep ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : poor ? $"Enchanted sleep: needs {mana} mana"
            : "Enchanted sleep  [Ctrl+Q]");
    }

    /// <summary>
    /// The Curse of ruin button: shown with shadow casters that can curse selected, greyed out with the seconds left until
    /// the first is ready, or the mana it needs.
    /// </summary>
    private void RefreshCurse()
    {
        var casters = _control.OwnCursers();
        bool tool = _control.Tool == PlayerControl.ToolMode.Curse;
        _curseButton.Visible = casters.Count > 0 || tool;
        _curseButton.SetPressedNoSignal(tool);
        if (casters.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in casters)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToCurse(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.CurseWait[i]));
        }
        int mana = _sim.Content.Combat.Curse.Mana;
        bool poor = _sim.Economy.Player(PlayerControl.LocalPlayer).Mana < mana;
        _curseButton.Disabled = (ready == 0 || poor) && !tool;
        _curseButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Curse ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : poor ? $"Curse of ruin: needs {mana} mana"
            : "Curse of ruin  [Ctrl+R]");
    }

    private const string AutoCastTip = "The selected casters cast their spells on their own at good moments: a chasm under bunched enemies, " +
        "a flood under enemy soldiers, an enchanted sleep on enemies still coming, a pall of darkness on enemy shooters, a rune of " +
        "warding under your soldiers in a fight. They hold a spell that would be wasted: none on a fight already won, no sleep on " +
        "enemies locked with your soldiers (blows wake them), and the mana kept for a chasm rather than a wall. They pay mana and wait " +
        "as when you cast by hand, never walk into the fight to cast, and leave a caster you sent somewhere to its walk; a spell you " +
        "cast yourself always goes. The last reason any of them cast or held a spell is below. On from the start; J switches it for the selected casters.";

    /// <summary>The auto-cast switch: shown with casters selected that auto-cast can cast for; says whether they do.</summary>
    private void RefreshAutoCast()
    {
        var casters = _control.OwnAutoCasters();
        _autoCastButton.Visible = casters.Count > 0;
        if (casters.Count == 0) return;
        int on = 0;
        foreach (int id in casters)
            if (_sim.Units.AutoCast[_sim.Units.IndexOf(id)]) on++;
        string state = on == casters.Count ? "on" : on == 0 ? "off" : $"{on} of {casters.Count}";
        _autoCastButton.Text = KeyBindings.Keys($"Auto-cast: {state} [J]");
        // Why the casters last cast or held a spell on their own (AutomationSystem.CastNote), newest first.
        string why = "";
        long newest = -1;
        foreach (int id in casters)
            if (_sim.Automation.CastNote(id, out long at) is { } note && at > newest) (newest, why) = (at, note);
        _autoCastButton.TooltipText = AutoCastTip
            + (newest < 0 ? "" : $"\nLast: {why} ({(_sim.Tick - newest) / Simulation.TicksPerSecond}s ago)");
    }

    /// <summary>
    /// The Rune of warding button: shown with runesmiths that can carve runes selected, greyed out with the seconds left
    /// until the first is ready, or the mana it needs.
    /// </summary>
    private void RefreshWard()
    {
        var smiths = _control.OwnWarders();
        bool tool = _control.Tool == PlayerControl.ToolMode.Ward;
        _wardButton.Visible = smiths.Count > 0 || tool;
        _wardButton.SetPressedNoSignal(tool);
        if (smiths.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in smiths)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToWard(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.WardWait[i]));
        }
        int mana = _sim.Content.Combat.Ward.Mana;
        bool poor = _sim.Economy.Player(PlayerControl.LocalPlayer).Mana < mana;
        _wardButton.Disabled = (ready == 0 || poor) && !tool;
        _wardButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Rune ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : poor ? $"Rune of warding: needs {mana} mana"
            : "Rune of warding  [Ctrl+O]");
    }

    /// <summary>
    /// The Bring down the roof button: shown with sappers that can bring down a roof selected, greyed out with the seconds
    /// left until the first is ready.
    /// </summary>
    private void RefreshCaveIn()
    {
        var sappers = _control.OwnCollapsers();
        bool tool = _control.Tool == PlayerControl.ToolMode.CaveIn;
        _caveInButton.Visible = sappers.Count > 0 || tool;
        _caveInButton.SetPressedNoSignal(tool);
        if (sappers.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in sappers)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToCaveIn(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.CaveWait[i]));
        }
        _caveInButton.Disabled = ready == 0 && !tool;
        _caveInButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Roof ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : "Bring down the roof  [Shift+N]");
    }

    /// <summary>
    /// The Shadow step button: shown with shadow casters that can step selected, greyed out with the seconds left until
    /// the first is ready, or the mana it needs.
    /// </summary>
    private void RefreshShadowStep()
    {
        var steppers = _control.OwnSteppers();
        bool tool = _control.Tool == PlayerControl.ToolMode.ShadowStep;
        _stepButton.Visible = steppers.Count > 0 || tool;
        _stepButton.SetPressedNoSignal(tool);
        if (steppers.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in steppers)
        {
            int i = u.IndexOf(id);
            if (_sim.Combat.ReadyToStep(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.StepWait[i]));
        }
        int mana = _sim.Content.Combat.ShadowStep.Mana;
        bool poor = _sim.Economy.Player(PlayerControl.LocalPlayer).Mana < mana;
        _stepButton.Disabled = (ready == 0 || poor) && !tool;
        _stepButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue ? $"Step ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : poor ? $"Shadow step: needs {mana} mana"
            : "Shadow step  [Ctrl+H]");
    }

    /// <summary>The Undermine button: shown with sappers selected, and the mines of yours being dug or burning.</summary>
    private void RefreshUndermine()
    {
        var miners = _control.OwnMiners();
        bool tool = _control.Tool == PlayerControl.ToolMode.Undermine;
        _undermineButton.Visible = miners.Count > 0 || tool;
        _undermineButton.SetPressedNoSignal(tool);
        if (!_undermineButton.Visible) return;
        Gallery? mine = null;
        foreach (var g in _sim.Economy.Galleries)
            if (g.Owner == PlayerControl.LocalPlayer) { mine = g; break; }
        _undermineButton.Text = KeyBindings.Keys(mine == null ? "Undermine  [Shift+M]"
            : mine.Stage == GalleryStage.Burning
            ? $"Mine burning: {Math.Max(0, (mine.BurnsAt - _sim.Tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond)}s"
            : $"Mine dug {mine.StepsDone}/{mine.Steps.Count}  [Shift+M]");
    }

    /// <summary>
    /// The Sabotage button: shown with saboteurs selected, greyed out with the seconds left until the first is ready.
    /// </summary>
    private void RefreshSabotage()
    {
        var saboteurs = _control.OwnSaboteurs();
        bool tool = _control.Tool == PlayerControl.ToolMode.Sabotage;
        _sabotageButton.Visible = saboteurs.Count > 0 || tool;
        _sabotageButton.SetPressedNoSignal(tool);
        if (saboteurs.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in saboteurs)
        {
            int i = u.IndexOf(id);
            if (_sim.Economy.ReadyToSabotage(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.SabotageWait[i]));
        }
        _sabotageButton.Disabled = ready == 0 && !tool;
        _sabotageButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue
            ? $"Sabotage ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : "Sabotage  [Ctrl+N]");
    }

    /// <summary>The Cut road button: shown with cutters selected, greyed out with the seconds left until the first is ready.</summary>
    private void RefreshCutRoad()
    {
        var cutters = _control.OwnCutters();
        bool tool = _control.Tool == PlayerControl.ToolMode.CutRoad;
        _cutRoadButton.Visible = cutters.Count > 0 || tool;
        _cutRoadButton.SetPressedNoSignal(tool);
        if (cutters.Count == 0) return;
        var u = _sim.Units;
        int wait = int.MaxValue, ready = 0;
        foreach (int id in cutters)
        {
            int i = u.IndexOf(id);
            if (_sim.Economy.ReadyToCutRoads(i)) ready++;
            else wait = Math.Min(wait, Math.Max(1, u.CutWait[i]));
        }
        _cutRoadButton.Disabled = ready == 0 && !tool;
        _cutRoadButton.Text = KeyBindings.Keys(ready == 0 && wait != int.MaxValue
            ? $"Cut road ready in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
            : "Cut road  [Ctrl+D]");
    }

    /// <summary>The Climb button: shown with climbers selected, greyed out while none of them is free to climb.</summary>
    private void RefreshClimb()
    {
        int climbers = _control.OwnClimbers().Count;
        bool tool = _control.Tool == PlayerControl.ToolMode.Climb;
        _climbButton.Visible = climbers > 0 || tool;
        _climbButton.SetPressedNoSignal(tool);
        _climbButton.Disabled = climbers > 0 && _control.ReadyClimbers().Count == 0 && !tool;
    }

    /// <summary>The Gaze button: shown with your finished crystal lens selected, greyed out until it is ready and you have the mana.</summary>
    private void RefreshLens()
    {
        var lens = _control.SelectedLens();
        bool show = lens != null || _control.Tool == PlayerControl.ToolMode.Gaze;
        _gazeButton.Visible = show;
        _gazeButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Gaze);
        if (lens == null) return;
        var def = lens.Def.Lens!;
        var why = _sim.Economy.CanGaze(PlayerControl.LocalPlayer, lens);
        long wait = _sim.Economy.LensWait(lens);
        _gazeButton.Disabled = why != GazeResult.Ok && _control.Tool != PlayerControl.ToolMode.Gaze;
        _gazeButton.Text = KeyBindings.Keys(why switch
        {
            GazeResult.NotReady => $"Gaze in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s",
            GazeResult.NoMana => $"Gaze: needs {def.Mana} mana",
            _ => "Gaze  [Ctrl+G]",
        });
        _gazeButton.TooltipText = $"Click anywhere on the map: for {def.Mana} mana you see {def.Radius} columns round that spot, through the " +
                                  $"fog of war, for {def.Ticks / Simulation.TicksPerSecond} seconds. Then the lens needs " +
                                  $"{def.EveryTicks / Simulation.TicksPerSecond / 60} minutes before it can gaze again.";
    }

    private void RefreshButtons()
    {
        var econ = _sim.Economy;
        int player = PlayerControl.LocalPlayer;
        foreach (var (button, def, key) in _buildButtons)
        {
            string? needs;
            if (def is { Kind: BuildingKind.Wall or BuildingKind.Bridge })
            {
                needs = Needs(def.Requires, def.Faction);
                button.Text = $"{def.Name}  [{KeyBindings.TextFor(key)}]\n{needs ?? CostText(def.Cost) + " a column"}";
                button.Disabled = needs != null || !econ.CanAfford(player, def.Cost);
                button.SetPressedNoSignal(_control.Tool == (def.IsBridge ? PlayerControl.ToolMode.Bridge : PlayerControl.ToolMode.Wall));
                continue;
            }
            if (def != null)
            {
                // Another faction's own building (the Reptilians' basking stones) is no button of yours.
                button.Visible = def.Faction == null || def.Faction == econ.Faction(player);
                needs = Needs(def.Requires, def.Faction);
                button.Text = $"{def.Name}{(key == Key.None ? "" : $"  [{KeyBindings.TextFor(key)}]")}\n{needs ?? CostText(def.Cost)}";
                // What you cannot afford yet can still be placed, as a plan.
                button.Disabled = needs != null;
            }
            else
            {
                needs = econ.CanLayRoads(player) ? null : $"needs {RoadTech()?.Name}";
                button.Text = $"Road  [{KeyBindings.TextFor(key)}]\n{needs ?? $"{EconomySystem.StonePerRoad} stone a block"}";
                button.Disabled = needs != null || econ.Stock(player, Good.Stone) < EconomySystem.StonePerRoad;
            }
            button.SetPressedNoSignal(def != null ? _control.BuildDef == def : _control.Tool == PlayerControl.ToolMode.Road);
        }
        _rampButton.Text = KeyBindings.Keys($"Ramp  [Shift+X]\n{EconomySystem.StonePerRamp} stone a block");
        _rampButton.Disabled = econ.Stock(player, Good.Stone) < EconomySystem.StonePerRamp;
        _rampButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Ramp);
        _ladderButton.Text = KeyBindings.Keys($"Ladder  [Shift+K]\n{EconomySystem.WoodPerRung} wood a rung");
        _ladderButton.Disabled = econ.Stock(player, Good.Wood) < EconomySystem.WoodPerRung;
        _ladderButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Ladder);
        _damButton.Text = KeyBindings.Keys($"Dam  [Shift+O]\n{EconomySystem.StonePerRamp} stone a block");
        _damButton.Disabled = econ.Stock(player, Good.Stone) < EconomySystem.StonePerRamp;
        _damButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Dam);
        _planModeButton.SetPressedNoSignal(_control.PlanMode);
        _planModeButton.Text = KeyBindings.Keys(_control.PlanMode ? "Plan mode: on  [Tab]" : "Plan mode: off  [Tab]");
        var b = _sim.Buildings.Get(_control.SelectedBuilding);
        bool plan = b is { Planned: true } && b.Owner == player;
        _planRow.Visible = plan;
        if (plan) _startPlanButton.Disabled = econ.CanStart(b!) != PlaceResult.Ok;
        _cancelBlueprintButton.Visible = plan && b!.Blueprint != 0;
        _blueprintsButton.SetPressedNoSignal(_control.BlueprintsOpen || _control.Tool is PlayerControl.ToolMode.Blueprint or PlayerControl.ToolMode.SaveBlueprint);
        RefreshUpgrade(b);
        RefreshSupply(b);
        RefreshMarket(b);
        RefreshGovernor(b);
        RefreshRallyArmy(b);
        bool trains = b != null && b.Owner == player && b.Active && b.Def.Trains.Length > 0;
        var trainFor = trains ? b!.Def : null;
        if (trainFor != _trainFor) BuildTrainButtons(trainFor);
        if (_repeatButton != null)
        {
            bool on = b?.Repeat == true;
            _repeatButton.SetPressedNoSignal(on);
            _repeatButton.Text = KeyBindings.Keys(on ? "Repeat training: on  [P]" : "Repeat training: off  [P]");
        }
        for (int k = 0; k < _trainButtons.Count; k++)
        {
            var (button, unit) = _trainButtons[k];
            string? needs = Needs(unit.Requires, unit.Faction);
            // A unit or building the faction has its own in place of (the Deepfolk's, in a captured barracks).
            if (needs == null && (econ.Faction(player).Replaces(unit) || econ.Faction(player).Replaces(b!.Def)))
                needs = $"not for the {econ.Faction(player).Name}";
            string key = k == 0 ? $"  [{KeyBindings.Text("train")}]" : "";
            // A batch hatches several at once for the one cost (the Deepfolk's swarms).
            int batch = econ.BatchOf(player, unit); // one more with the Deepfolk's Teeming brood
            string what = batch > 1 ? $"Hatch {batch} {unit.Name.ToLowerInvariant()}s" : $"Train {unit.Name.ToLowerInvariant()}";
            // A hero is one of a kind (the master ninja): not while one lives or is queued.
            if (needs == null && unit.Hero && econ.HeroTaken(player, unit)) needs = "one of a kind, you have one";
            button.Text = needs != null ? $"{unit.Name}: {needs}" : $"{what}{key}   {CostText(unit.Cost, unit.Honour)}{(unit.Mana > 0 ? $", {unit.Mana} mana" : "")}";
            button.Disabled = needs != null || !econ.CanAfford(player, unit.Cost) || !econ.HasHonour(player, unit.Honour) || !econ.HasMana(player, unit.Mana)
                              || b!.Queue.Count >= EconomySystem.MaxQueue;
        }
        _digButton.Visible = _control.OwnDiggers().Count > 0 || _control.Tool == PlayerControl.ToolMode.Dig;
        _digButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Dig);
        _workerPrioritiesButton.Visible = _control.OwnWorkers().Count > 0;
        _defendTownButton.Visible = _control.TownToDefend() != null;
        RefreshScouting();
        RefreshArmy();
        var walls = _control.OwnShieldWallers();
        _shieldWallButton.Visible = walls.Count > 0;
        _shieldWallButton.SetPressedNoSignal(walls.Count > 0 && walls.TrueForAll(id => _sim.Units.ShieldWall[_sim.Units.IndexOf(id)]));
        RefreshCharge();
        RefreshMolt();
        RefreshSmoke();
        RefreshMarch();
        RefreshBrands();
        RefreshCaltrops();
        RefreshDigIn();
        RefreshGlamour();
        RefreshShadowStep();
        RefreshDarkness();
        RefreshSlumber();
        RefreshCurse();
        RefreshWard();
        RefreshAutoCast();
        RefreshCaveIn();
        RefreshFairyPath();
        RefreshSabotage();
        RefreshUndermine();
        RefreshClimb();
        RefreshCutRoad();
        RefreshPen();
        RefreshLens();
        _fellButton.Visible = _control.OwnFellers().Count > 0 || _control.Tool == PlayerControl.ToolMode.Fell;
        _fellButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Fell);
        _prospectButton.Visible = _control.OwnProspectors().Count > 0 || _control.Tool == PlayerControl.ToolMode.Prospect;
        _prospectButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Prospect);
        _kindleButton.Visible = _control.OwnKindlers().Count > 0 || _control.Tool == PlayerControl.ToolMode.Kindle;
        _fireRow.Visible = _kindleButton.Visible || _autoCastButton.Visible;
        _digRow.Visible = _digButton.Visible || _undermineButton.Visible;
        _kindleButton.SetPressedNoSignal(_control.Tool == PlayerControl.ToolMode.Kindle);
        RefreshEvolveRows();
        RefreshSkillRow();
        RefreshTaming();
        RefreshPrisoners();
        RefreshDen();
        RefreshRuin();
        RefreshBand();
        RefreshCompany();
        RefreshQuest();
        RefreshSluice();
        RefreshSalvage();
        RefreshHarvestEarly();
        RefreshShips();
        RefreshBloom();
        RefreshEarthWall();
        RefreshIceBridge();
        RefreshChasm();
        RefreshGrowForest();
        RefreshFlood();
        RefreshCities();
        RefreshSites();
        RefreshQuests();
        RefreshGreatWork();
        RefreshPower();
        RefreshGrandSpell();
        RefreshDarkPower();
        RefreshWaves();
        RefreshWorldEvent();
        _bounties.Refresh(GetProcessDeltaTime());
    }


    /// <summary>
    /// The upgrade buttons while a wall or gate of yours that has a tier above it is selected: the whole
    /// stretch it stands in (as far as the goods go), or it alone. Greyed out while you lack the tech or the
    /// goods for one column, or it is being upgraded already. A stone wall that has lost some of its facing
    /// has the button too: it puts the facing back.
    /// </summary>
    private void RefreshUpgrade(Building? b)
    {
        bool own = b != null && b.Owner == PlayerControl.LocalPlayer && b.Active;
        var to = own ? b!.Def.Upgrade : null;
        if (own && to == null && b!.Def.Facing is { } facing && b.Upgrade == null)
        {
            int missing = _sim.Economy.MissingFacings(b).Count;
            _upgradeRow.Visible = missing > 0;
            if (missing == 0) return;
            _upgradeButton.Text = KeyBindings.Keys($"Put the facing back  [U]   {CostText(facing.Cost)} a column");
            _upgradeButton.TooltipText =
                $"This stretch of {Plural(b.Def.Name).ToLowerInvariant()} has lost some of the facing that makes it three columns thick " +
                $"({missing} column{(missing == 1 ? "" : "s")} beside this one). Workers put it up again, as far as your goods go.";
            _upgradeButton.Disabled = _sim.Economy.CanUpgrade(b) != PlaceResult.Ok;
            _upgradeOneButton.Visible = true;
            _upgradeOneButton.Disabled = _upgradeButton.Disabled;
            return;
        }
        _upgradeRow.Visible = to != null;
        if (to == null) return;
        if (!b!.Def.IsWall)
        {
            RefreshGrow(b, to);
            return;
        }
        var result = _sim.Economy.CanUpgrade(b!);
        string? needs = Needs(to.Requires, to.Faction);
        int stretch = b!.Upgrade != null ? 0 : _sim.Economy.Stretch(b).Count;
        _upgradeButton.Text = KeyBindings.Keys(b.Upgrade != null ? $"Becoming a {to.Name.ToLowerInvariant()}: {100L * b.UpgradeWork / Math.Max(1, to.BuildTicks)}%"
            : needs != null ? $"{to.Name}: {needs}"
            : $"Upgrade to {to.Name.ToLowerInvariant()}  [U]   {CostText(to.Cost)} a column");
        _upgradeButton.TooltipText =
            $"Turns this stretch of {Plural(b.Def.Name).ToLowerInvariant()} ({stretch} joined up here) into {Plural(to.Name).ToLowerInvariant()}, " +
            "nearest first, as far as your goods go. Workers do the work (automatic ones by themselves; or right click the wall with workers), " +
            "and the wall stands as it is until they are done." + (to.Walkway && !b.Def.Walkway ? " Archers can be posted on top of the new wall." : "") +
            (to.Facing != null ? $" A {to.Name.ToLowerInvariant()} is faced on both sides when it is done, at no further cost, so it is three columns thick." : "");
        _upgradeButton.Disabled = result != PlaceResult.Ok;
        _upgradeOneButton.Visible = b.Upgrade == null && needs == null;
        _upgradeOneButton.Disabled = result != PlaceResult.Ok;
    }

    /// <summary>
    /// The upgrade button for a house, hall or other building that has a bigger one to become: what it becomes,
    /// its price and what it does better, greyed out without the tech, the goods or room round it to grow.
    /// </summary>
    private void RefreshGrow(Building b, BuildingDef to)
    {
        var result = _sim.Economy.CanUpgrade(b);
        string? needs = Needs(to.Requires, to.Faction);
        string key = KeyBindings.Text(b.Def.Trains.Length > 0 ? "upgrade" : "train");
        // A tower is raised where it stands; everything else takes more ground.
        bool grows = to.SizeX != b.Def.SizeX || to.SizeZ != b.Def.SizeZ;
        _upgradeButton.Text = b.Upgrade != null
            ? $"Becoming a {to.Name.ToLowerInvariant()}: {100L * Math.Min(b.UpgradeWork, to.BuildTicks) / Math.Max(1, to.BuildTicks)}%"
            : needs != null ? $"{to.Name}: {needs}"
            : result == PlaceResult.Blocked ? (grows ? $"{to.Name}: no room round it to grow" : $"{to.Name}: no room over it")
            : $"Upgrade to {to.Name.ToLowerInvariant()}  [{key}]   {CostText(to.Cost)}";
        var better = new List<string>();
        int housing = to.Housing - b.Def.Housing;
        if (housing > 0) better.Add($"houses {housing} more");
        if (to.Speed > b.Def.Speed) better.Add($"{(to.Kind == BuildingKind.Smelter ? "smelts" : to.Kind == BuildingKind.Shrine ? "channels" : to.Kind == BuildingKind.Workshop ? WorkshopVerb(to) : "trains")} at {to.Speed}% of the usual pace");
        if (to.WorkerSlots > b.Def.WorkerSlots) better.Add($"takes {to.WorkerSlots} workers");
        if (to.Sight > b.Def.Sight) better.Add($"sees {to.Sight} columns round it");
        if (b.Def.Raidable && !to.Raidable) better.Add("cannot be captured or burned");
        if (to.Sturdy > b.Def.Sturdy) better.Add("is sturdier");
        if (to.Aim > b.Def.Aim) better.Add("lets those posted on it aim better still");
        if (to.Parts.Count > b.Def.Parts.Count) better.Add($"has {to.Parts.Count} towers of its own");
        _upgradeButton.TooltipText =
            (grows
                ? $"Turns this {b.Def.Name.ToLowerInvariant()} into a {to.Name.ToLowerInvariant()}, {to.SizeX} by {to.SizeZ} columns: " +
                  "it grows from its middle onto the level, free ground round it. "
                : $"Raises this {b.Def.Name.ToLowerInvariant()} into a {to.Name.ToLowerInvariant()} where it stands, {to.Height} levels high against {b.Def.Height}: " +
                  "those posted on it come up with it. ") +
            $"A {to.Name.ToLowerInvariant()} " +
            (better.Count > 0 ? string.Join(", ", better) : "is bigger") +
            ". Workers do the work (automatic ones by themselves; or right click it with workers), and it keeps working as it is until they are done.";
        _upgradeButton.Disabled = result != PlaceResult.Ok;
        _upgradeOneButton.Visible = false;
    }

    /// <summary>
    /// The rivals' truce buttons in the top bar: at peace (and how long for), an offer standing either way, or
    /// how long until another truce can be agreed.
    /// </summary>
    private void RefreshTruces()
    {
        var truces = _sim.Truces;
        int me = PlayerControl.LocalPlayer;
        long now = _sim.Tick;
        foreach (var (button, rival) in _rivalButtons)
        {
            string name = _sim.Economy.Player(rival).Faction.Name;
            bool inPlay = _sim.Match.InPlay(rival);
            button.Visible = inPlay;
            button.GetParent<Control>().Visible = inPlay;
            if (!inPlay) continue;
            button.Disabled = false;
            Color frame = PlainColour;
            if (truces.AtPeace(me, rival))
            {
                long ends = truces.EndsAt(me, rival);
                bool broken = truces.BrokenBy(me, rival) >= 0;
                button.Text = broken ? $"{name}: truce ends {Countdown(ends - now)}" : $"{name}: truce {Countdown(ends - now)}";
                button.TooltipText = broken
                    ? $"The truce with the {name} was broken off and ends in {Countdown(ends - now)}: then the fighting starts again."
                    : $"At peace with the {name}: neither side's units fight the other's, raid or attack its buildings.\n" +
                      $"Click to break it off: it ends {TruceSystem.WarnTicks / Simulation.TicksPerSecond} seconds later, and both sides are warned.";
                button.Disabled = broken;
                frame = new Color(0.18f, 0.45f, 0.24f);
            }
            else if (truces.Offered(rival, me))
            {
                button.Text = $"{name} offer a truce: accept {Countdown(truces.OfferEnds(rival, me) - now)}";
                button.TooltipText = $"The {name} offer a truce of {TruceSystem.TruceTicks / (60 * Simulation.TicksPerSecond)} minutes. Click to accept it.";
                frame = new Color(0.22f, 0.36f, 0.62f);
            }
            else if (truces.Offered(me, rival))
            {
                button.Text = $"{name}: truce offered {Countdown(truces.OfferEnds(me, rival) - now)}";
                button.TooltipText = $"You offered the {name} a truce: it starts if they accept before the offer runs out. Click to take it back.";
            }
            else if (truces.CanOffer(me, rival))
            {
                button.Text = $"{name}: offer truce";
                button.TooltipText = $"Offer the {name} a truce of {TruceSystem.TruceTicks / (60 * Simulation.TicksPerSecond)} minutes: while it lasts " +
                                     "neither side fights the other. There are no shared victories, and either side can break it off with " +
                                     $"{TruceSystem.WarnTicks / Simulation.TicksPerSecond} seconds' warning.";
            }
            else
            {
                long wait = truces.FreeAt(me, rival) - now;
                button.Text = $"{name}: no truce for {Countdown(wait)}";
                button.TooltipText = $"After a truce ends, the two sides cannot agree another for {TruceSystem.CooldownTicks / (60 * Simulation.TicksPerSecond)} minutes.";
                button.Disabled = true;
            }
            // A computer rival's leader (see LeaderSystem): who leads them, and how they play.
            if (_sim.Leaders.Of(rival) is { } leader)
                button.TooltipText = $"Led by {leader.FullName}: {leader.Description}\n" + button.TooltipText;
            Frame(button, frame);
        }
    }

    /// <summary>The rivals' trade deal buttons in the top bar: a deal on, an offer standing either way, or how long until another.</summary>
    private void RefreshDeals()
    {
        var deals = _sim.Deals;
        int me = PlayerControl.LocalPlayer;
        long now = _sim.Tick;
        string pay = $"Each load of {TradeDealSystem.Load} food your caravans take to their town hall stays theirs, and brings you back " +
                     $"{TradeDealSystem.Price} gold per 100 blocks of the way.";
        foreach (var (button, rival) in _dealButtons)
        {
            string name = _sim.Economy.Player(rival).Faction.Name;
            bool inPlay = _sim.Match.InPlay(rival);
            button.Visible = inPlay;
            if (!inPlay) continue;
            button.Disabled = false;
            Color frame = PlainColour;
            if (deals.Partners(me, rival))
            {
                button.Text = "trading";
                button.TooltipText = $"A trade deal with the {name}: right-click their town hall with caravans selected to trade there. {pay}\n" +
                                     "Neither side's soldiers go after the other's caravans on their own, but a deal is not a truce: " +
                                     "soldiers still fight, and anyone else can raid the caravans.\nClick to end the deal at once.";
                frame = new Color(0.55f, 0.45f, 0.15f);
            }
            else if (deals.Offered(rival, me))
            {
                button.Text = $"they offer trade: accept {Countdown(deals.OfferEnds(rival, me) - now)}";
                button.TooltipText = $"The {name} offer a trade deal. Click to accept it. {pay}";
                frame = new Color(0.22f, 0.36f, 0.62f);
            }
            else if (deals.Offered(me, rival))
            {
                button.Text = $"trade offered {Countdown(deals.OfferEnds(me, rival) - now)}";
                button.TooltipText = $"You offered the {name} a trade deal: it starts if they accept before the offer runs out. Click to take it back.";
            }
            else if (deals.CanOffer(me, rival))
            {
                button.Text = "offer trade";
                button.TooltipText = $"Offer the {name} a trade deal: then each side's caravans can trade at the other's town hall. {pay}";
            }
            else
            {
                button.Text = $"no trade for {Countdown(deals.FreeAt(me, rival) - now)}";
                button.TooltipText = $"After a deal ends, the two sides cannot agree another for {TradeDealSystem.CooldownTicks / (60 * Simulation.TicksPerSecond)} minute.";
                button.Disabled = true;
            }
            Frame(button, frame);
        }
    }

    /// <summary>Ticks as m:ss.</summary>
    private static string Countdown(long ticks)
    {
        long s = Math.Max(0, (ticks + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond);
        return $"{s / 60}:{s % 60:D2}";
    }

    /// <summary>
    /// The town buttons in the top bar (who holds the town), and the selected town's hire buttons, greyed out
    /// when you do not hold it, lack the goods, have no room or nobody is ready.
    /// </summary>
    private void RefreshCities()
    {
        var econ = _sim.Economy;
        int player = PlayerControl.LocalPlayer;
        foreach (var (button, town) in _cityButtons)
        {
            // The race alone (the id, "Goblins"), so three towns' buttons fit in the top bar; the tooltip has the name.
            button.Text = $"{char.ToUpperInvariant(town.Def.Id[0])}{town.Def.Id[1..]}: {HolderText(town, player)}";
            // Only once you have found the town (or someone holds it), so the row under the top bar is not six buttons for
            // places you have never heard of; with fog of war off every town is in sight from the start.
            button.Visible = town.Holder >= 0 || _sim.Vision.At(player, town.X, town.Z) != Rts.Sim.Sight.Unseen;
            button.SetPressedNoSignal(_control.SelectedCity == town.Id);
        }
        RefreshTruces();
        RefreshDeals();
        RefreshAllies();
        var selected = _sim.Cities.Get(_control.SelectedCity);
        if (selected?.Def != _cityFor) BuildCityButtons(selected?.Def);
        _cityBox.Visible = selected != null;
        if (selected == null) return;
        bool yours = selected.Holder == player, room = _sim.Cities.CanHire(player);
        foreach (var (button, unit) in _hireButtons)
        {
            button.Text = !yours ? $"{unit.Name}: break the totem first" : $"Hire {unit.Name.ToLowerInvariant()}   {CostText(unit.Cost)}";
            button.Disabled = !yours || selected.Ready == 0 || !room || !econ.CanAfford(player, unit.Cost);
        }
    }

    /// <summary>
    /// The ancient sites button: how many you hold of how many, or, while someone's dominion clock runs, who wins in
    /// how long. Its tooltip says what everyone holds and how dominion works.
    /// </summary>
    /// <summary>Your quests still open, in the order the givers were placed.</summary>
    private List<Quest> MyQuests()
    {
        var mine = new List<Quest>();
        foreach (var q in _sim.Quests.Quests)
            if (q.Open && q.Has(PlayerControl.LocalPlayer)) mine.Add(q);
        return mine;
    }

    /// <summary>The top bar's quests button: how many quests you hold, each listed in its tooltip with its goal and reward.</summary>
    private void RefreshQuests()
    {
        var mine = MyQuests();
        int done = 0;
        foreach (var q in _sim.Quests.Quests)
            if (q.DoneBy == PlayerControl.LocalPlayer) done++;
        _questsButton.Visible = mine.Count > 0 || done > 0;
        if (!_questsButton.Visible) return;
        _questsButton.Text = mine.Count > 0 ? $"Quests {mine.Count}" : $"Quests done {done}";
        var text = new StringBuilder("Quests: people met out in the wild asked these of you. The first side to do one gets its reward.");
        foreach (var q in mine)
        {
            string progress = q.Def.Kind == QuestKind.Caravan && _sim.Quests.GuardsGone(q)
                ? $" The beasts are gone: reach the wagon ({_sim.Quests.RescueProgress(PlayerControl.LocalPlayer, q) * 100 / QuestSystem.RescueTicks}%)."
                : "";
            text.Append($"\n\n{q.Def.Name}, for {q.Def.Giver}, {q.Def.Who}: {Alerts.QuestGoal(_sim, q)}.{progress}\nReward: {Alerts.QuestReward(q.Def)}.");
        }
        if (done > 0) text.Append($"\n\nDone: {done}.");
        if (mine.Count > 0) text.Append("\nClick to look at the next quest's goal (the marker over it).");
        _questsButton.TooltipText = text.ToString();
    }

    /// <summary>The button to hear out a quest giver your selected units are near (see <see cref="PlayerControl.NearQuest"/>).</summary>
    private void RefreshQuest()
    {
        var q = _control.NearQuest();
        _questButton.Visible = q != null;
        if (q == null) return;
        int done = _sim.Quests.TalkProgress(PlayerControl.LocalPlayer, q) * 100 / QuestSystem.TalkTicks;
        _questButton.Text = done > 0 ? $"Hear out {q.Def.Giver} ({done}%)" : $"Hear out {q.Def.Giver}";
        _questButton.TooltipText = $"{q.Def.Giver}, {q.Def.Who}, has something to ask: {q.Def.Name}.\n" +
                                   $"Your selected units walk over and hear it out ({QuestSystem.TalkTicks / Simulation.TicksPerSecond} s). " +
                                   $"Reward: {Alerts.QuestReward(q.Def)}.";
    }

    private void RefreshSites()
    {
        var sites = _sim.Sites;
        _sitesButton.Visible = sites.Active;
        if (!sites.Active) return;
        int me = PlayerControl.LocalPlayer, count = _sim.Ruins.Sites.Count;
        if (sites.Leader >= 0)
        {
            int left = (sites.TicksLeft + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
            string who = sites.Leader == me ? "You win" : $"{_sim.Economy.Player(sites.Leader).Faction.Name} win";
            _sitesButton.Text = $"{who} in {left / 60}:{left % 60:00}";
        }
        else _sitesButton.Text = $"Sites {sites.Held(me)}/{count}";
        if (_sitesFramedFor != sites.Leader)
        {
            _sitesFramedFor = sites.Leader;
            Frame(_sitesButton, sites.Leader < 0 ? PlainColour
                : sites.Leader == me ? MatchEndPanel.VictoryColor.Darkened(0.45f) : MatchEndPanel.DefeatColor.Darkened(0.45f));
        }
        var held = new StringBuilder();
        foreach (int p in _sim.Match.Players)
            held.Append($"\n{(p == me ? "You" : _sim.Economy.Player(p).Faction.Name)}: {sites.Held(p)}");
        _sitesButton.TooltipText =
            $"Ancient sites: the {count} old ruins. Soldiers standing alone inside one for {DominionSystem.ClaimTicks / Simulation.TicksPerSecond} s take it, " +
            $"and it stays yours until a rival does the same. Hold {sites.Needed} of them for {DominionSystem.DominionTicks / (60 * Simulation.TicksPerSecond)} minutes and you win." +
            $"\nHeld:{held}\nClick to look at the next site.";
    }

    /// <summary>
    /// The great work the top bar shows: the finished one nearest winning, else your own site, else the first site
    /// begun; null while there is none.
    /// </summary>
    private AscendancySystem.Work? ShownGreatWork()
    {
        var asc = _sim.Ascendancy;
        if (asc.Leading is { } lead) return lead;
        AscendancySystem.Work? first = null;
        foreach (var w in asc.Works)
        {
            if (w.Owner == PlayerControl.LocalPlayer) return w;
            first ??= w;
        }
        return first;
    }

    /// <summary>
    /// The great work button, while a great work is being built or stands: who is building one, or, once one is
    /// finished, who wins in how long unless it is brought down. Click it to look at it.
    /// </summary>
    private void RefreshGreatWork()
    {
        var w = ShownGreatWork();
        _greatWorkButton.Visible = w != null;
        if (w == null) return;
        int me = PlayerControl.LocalPlayer;
        string name = _sim.Content.Buildings[w.Def].Name;
        long ticks = _sim.Ascendancy.TicksLeft(w);
        if (ticks >= 0)
        {
            long left = (ticks + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
            string who = w.Owner == me ? "You win" : $"{PlayerName(w.Owner)} win";
            _greatWorkButton.Text = $"{who} in {left / 60}:{left % 60:00}";
        }
        else _greatWorkButton.Text = w.Owner == me ? $"Building the {name}" : $"{PlayerName(w.Owner)} build the {name}";
        int framed = ticks >= 0 ? w.Owner : -1;
        if (_greatWorkFramedFor != framed)
        {
            _greatWorkFramedFor = framed;
            Frame(_greatWorkButton, framed < 0 ? PlainColour
                : framed == me ? MatchEndPanel.VictoryColor.Darkened(0.45f) : MatchEndPanel.DefeatColor.Darkened(0.45f));
        }
        int minutes = AscendancySystem.AscendancyTicks / (60 * Simulation.TicksPerSecond);
        _greatWorkButton.TooltipText =
            $"Great works: each faction's final tech opens its great work, built in the deep caves. Once one is finished, " +
            $"its owner wins if it still stands {minutes} minutes later; bring it down before then and the clock is gone with it." +
            "\nClick to look at it.";
    }

    /// <summary>
    /// The faction power button: the power's name and how charged it is; once it is charged, ready (framed gold) and
    /// pressed or Ctrl+A to aim it; while it comes down or works, that. The Auto switch beside it.
    /// </summary>
    private void RefreshPower()
    {
        int me = PlayerControl.LocalPlayer;
        var powers = _sim.Powers;
        var def = powers.PowerOf(me);
        // Shown once it starts charging (or is called, or set on auto), so it takes no room on the bar before it matters.
        bool show = def != null && !_sim.Match.Over && (powers.Charge(me) > 0 || powers.CallOf(me) != null || powers.Auto(me));
        _powerButton.Visible = show;
        _powerAutoButton.Visible = show;
        if (!show) return;
        var why = powers.CanCall(me);
        int framed;
        if (powers.CallOf(me) is { } call)
        {
            _powerButton.Text = call.Landed ? $"{def!.Name}: working" : $"{def!.Name}: coming down";
            framed = 2;
        }
        else if (why == PowerResult.Ok)
        {
            _powerButton.Text = _control.Tool == PlayerControl.ToolMode.Power ? $"{def!.Name}: click where  [Ctrl+A]" : $"{def!.Name} ready  [Ctrl+A]";
            framed = 1;
        }
        else
        {
            int pct = powers.Charge(me) * 100 / PowerSystem.Full;
            long wake = Math.Max(0, powers.WakeTicks - _sim.Tick) / Simulation.TicksPerSecond;
            _powerButton.Text = why == PowerResult.Asleep && powers.Charged(me) ? $"{def!.Name} in {wake / 60}:{wake % 60:00}" : $"{def!.Name} {pct}%";
            framed = 0;
        }
        if (_powerFramed != framed)
        {
            _powerFramed = framed;
            Frame(_powerButton, framed == 1 ? new Color(0.62f, 0.48f, 0.12f) : framed == 2 ? new Color(0.45f, 0.18f, 0.12f) : PlainColour);
        }
        _powerButton.TooltipText = $"{def!.Name}: {def.Description}\n\nCharged by {ChargedBy(def)}. Once full and {powers.WakeTicks / (60 * Simulation.TicksPerSecond)} minutes into the match, " +
            $"click it (Ctrl+A), then a spot you see. Everyone sees it coming for {def.WarnTicks / Simulation.TicksPerSecond} seconds before it lands, {def.Radius} columns round.";
        _powerAutoButton.SetPressedNoSignal(powers.Auto(me));
    }

    /// <summary>
    /// The grand spell button: shown once the match is awake for it and you have a caster to lead it; its mana or its wait,
    /// then ready to work (Ctrl+Shift+G), then channelling or working. The Auto switch beside it.
    /// </summary>
    private void RefreshGrandSpell()
    {
        int me = PlayerControl.LocalPlayer;
        var g = _sim.GrandSpells;
        var def = g.SpellOf(me);
        bool show = def != null && !_sim.Match.Over && (g.RitualOf(me) != null || g.Auto(me)
            || _sim.Tick + 60 * Simulation.TicksPerSecond >= g.WakeTicks && g.HasCaster(me));
        _grandButton.Visible = show;
        _grandAutoButton.Visible = show;
        _grandRow.Visible = show;
        if (!show) return;
        var why = g.CanCast(me);
        int mana = _sim.Economy.Player(me).Mana;
        int framed;
        if (g.RitualOf(me) is { } r)
        {
            _grandButton.Text = r.Landed ? $"{def!.Name}: working" : $"{def!.Name}: channelling";
            framed = 2;
        }
        else if (why == GrandSpellResult.Ok)
        {
            _grandButton.Text = _control.Tool == PlayerControl.ToolMode.GrandSpell ? $"{def!.Name}: click where  [Ctrl+Shift+G]" : $"{def!.Name} ready  [Ctrl+Shift+G]";
            framed = 1;
        }
        else
        {
            long wait = (why == GrandSpellResult.Asleep ? Math.Max(0, g.WakeTicks - _sim.Tick) : g.WaitLeft(me)) / Simulation.TicksPerSecond;
            _grandButton.Text = why switch
            {
                GrandSpellResult.Asleep or GrandSpellResult.Waiting => $"{def!.Name} in {wait / 60}:{wait % 60:00}",
                GrandSpellResult.NoMana => $"{def!.Name} {mana}/{def.Mana} mana",
                _ => $"{def!.Name}: no caster",
            };
            framed = 0;
        }
        if (_grandFramed != framed)
        {
            _grandFramed = framed;
            Frame(_grandButton, framed == 1 ? new Color(0.42f, 0.25f, 0.62f) : framed == 2 ? new Color(0.45f, 0.18f, 0.12f) : PlainColour);
        }
        _grandButton.TooltipText = $"{def!.Name} (grand spell): {def.Description}\n\nCosts {def.Mana} {(_sim.FactionOf(me).Souls != null ? "souls" : "mana")}. " +
            $"Click it (Ctrl+Shift+G), then a spot within {GrandSpellSystem.Reach} columns of one of your casters: the nearest stands and channels it for " +
            $"{def.ChannelTicks / Simulation.TicksPerSecond} seconds while everyone sees it coming, {def.Radius} columns round. Cut down, put to sleep, " +
            $"frozen or routed before then, the ritual breaks and half the mana is lost. Once it lands, {def.WaitTicks / Simulation.TicksPerSecond} seconds before the next.";
        _grandAutoButton.SetPressedNoSignal(g.Auto(me));
    }

    /// <summary>What fills the power, in words.</summary>
    internal static string ChargedBy(PowerDef def)
    {
        var parts = new List<string>();
        if (def.PerDamage > 0) parts.Add("your units' blows on the enemy");
        if (def.PerRanged > 0) parts.Add("your archers' shots most of all");
        if (def.PerWater > 0) parts.Add("blows struck from the water most of all");
        if (def.PerTaken > 0) parts.Add("every blow your units take (a grudge borne)");
        if (def.PerKill > 0) parts.Add("enemies slain");
        if (def.PerLoss > 0) parts.Add("your own fallen");
        if (def.PerTame > 0) parts.Add("monsters tamed");
        if (def.PerTrained > 0) parts.Add("every unit hatched");
        if (def.PerMana > 0) parts.Add("mana spent");
        if (def.PerHonour > 0) parts.Add("clan honour earned");
        return parts.Count == 0 ? "nothing" : parts.Count == 1 ? parts[0] : string.Join(", ", parts.GetRange(0, parts.Count - 1)) + " and " + parts[^1];
    }

    /// <summary>
    /// The dark power button, in a match with the Awakening: how long until it wakes, then its stage and how long
    /// until the next (red once it is awake). Click it to look at the Heartscar.
    /// </summary>
    private void RefreshDarkPower()
    {
        var dp = _sim.DarkPower;
        _darkPowerButton.Visible = _sim.Awakening && !_sim.Match.Over;
        if (!_darkPowerButton.Visible) return;
        long ticks = dp.TicksToNextStage;
        string Clock(long t)
        {
            long s = (t + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
            return $"{s / 60}:{s % 60:00}";
        }
        _darkPowerButton.Text = dp.Stage == 0 ? $"The dark power wakes in {Clock(ticks)}"
            : ticks >= 0 ? $"Dark power {dp.Stage} of {AwakeningSystem.Stages}: grows in {Clock(ticks)}"
            : "The dark power is awake";
        if (_darkPowerFramed != dp.Stage)
        {
            _darkPowerFramed = dp.Stage;
            Frame(_darkPowerButton, dp.Stage == 0 ? PlainColour : MatchEndPanel.DefeatColor.Darkened(0.45f));
        }
        int first = (int)(AwakeningSystem.FirstStageTicks / (60 * Simulation.TicksPerSecond));
        int gap = (int)(AwakeningSystem.StageGapTicks / (60 * Simulation.TicksPerSecond));
        int brood = (int)(AwakeningSystem.BroodTicks / (60 * Simulation.TicksPerSecond));
        _darkPowerButton.TooltipText =
            $"The dark power sleeps under the Heartscar, at the heart of the land. It wakes {first} minutes in and grows every " +
            $"{gap} minutes after, {AwakeningSystem.Stages} times; digging near its heart wakes it sooner." +
            $"\nAwake, it spreads corrupted ground that hurts your units on it, and every {brood} minutes a brood of corrupted " +
            "beasts claws up out of the Heartscar and comes for your town hall. Each beast killed leaves crystal." +
            (dp.Unrest > 0 ? $"\nDigging near its heart has woken it {Clock(dp.Unrest)} sooner." : "") +
            (_sim.Omens.Coming && _sim.Omens.NextAt > _sim.Tick
                ? $"\nOmens of its waking come every {OmenSystem.OmenGapTicks / (60 * Simulation.TicksPerSecond)} minutes or so until it stirs: falling stars, beasts and folk fleeing the heart, the sun going dark. The next comes in about {Clock(_sim.Omens.NextAt - _sim.Tick)}."
                : "") +
            "\nClick to look at the Heartscar.";
    }

    /// <summary>
    /// The world event button: the event coming and how long until it starts, or the one on, what is left of it and how
    /// long it lasts. Click it to look where it is. While a travelling fair is open, a button per offer: greyed until a
    /// unit of yours stands by its tents, and while you cannot pay.
    /// </summary>
    private void RefreshWorldEvent()
    {
        var e = _sim.Happenings.Current;
        _eventButton.Visible = e != null && !_sim.Match.Over;
        _fairRow.Visible = false;
        if (e == null || !_eventButton.Visible) return;
        string Clock(long t)
        {
            long sec = Math.Max(0, (t + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond);
            return $"{sec / 60}:{sec % 60:00}";
        }
        var def = e.Def;
        string icon = def.Kind switch
        {
            Rts.Sim.Content.WorldEventKind.Starfall => "star",
            Rts.Sim.Content.WorldEventKind.Migration => "paw",
            Rts.Sim.Content.WorldEventKind.BloodMoon => "moon",
            Rts.Sim.Content.WorldEventKind.Wreck => "ship",
            Rts.Sim.Content.WorldEventKind.Locusts => "food",
            _ => "market",
        };
        if (icon != _eventIcon)
        {
            _eventIcon = icon;
            _eventButton.Icon = UiIcons.Get(icon);
        }
        long left = e.EndsAt - _sim.Tick;
        _eventButton.Text = !e.On ? $"{def.Name} in {Clock(e.StartsAt - _sim.Tick)}" : def.Kind switch
        {
            Rts.Sim.Content.WorldEventKind.Starfall => $"Star crater: {e.Left} blocks of ore, {Clock(left)}",
            Rts.Sim.Content.WorldEventKind.Migration => $"The great herd: {e.Left} elk, {Clock(left)}",
            Rts.Sim.Content.WorldEventKind.BloodMoon => $"Blood moon: {Clock(left)}",
            Rts.Sim.Content.WorldEventKind.Wreck => $"Treasure wreck: {e.Left} goods left, {Clock(left)}"
                + (_sim.Happenings.WreckContested(PlayerControl.LocalPlayer) ? " (enemy warships at it)" : ""),
            Rts.Sim.Content.WorldEventKind.Locusts => $"Locust swarm: {e.Fields} fields stripped, {Clock(left)}",
            _ => $"Travelling fair: open {Clock(left)}",
        };
        _eventButton.TooltipText = $"{def.Name}: {def.Hint}." + (def.Lore.Length > 0 ? "\n" + def.Lore : "") +
            (e.On && def.Kind == Rts.Sim.Content.WorldEventKind.Migration && e.Hunted > 0 ? $"\n{e.Hunted} elk hunted so far." : "") +
            (e.On && def.Kind == Rts.Sim.Content.WorldEventKind.Wreck ? $"\nYour boats have hauled up {e.Salvaged[PlayerControl.LocalPlayer]} goods." : "") +
            (e.On && def.Kind == Rts.Sim.Content.WorldEventKind.Locusts ? $"\nIt has stripped {e.Fields} fields and {e.Bushes} bushes and saplings, and lost {e.Lost} of its strength to fire." : "") +
            (def.Kind == Rts.Sim.Content.WorldEventKind.BloodMoon ? "" : "\nClick to look where it is.");
        if (_sim.Happenings.Fair is not { } fair) return;
        int me = PlayerControl.LocalPlayer;
        bool there = _sim.Happenings.AtFair(me);
        _fairRow.Visible = true;
        _fairRow.OffsetTop = _underBar.OffsetTop + _underBar.Size.Y + 4;
        for (int k = 0; k < _fairButtons.Count; k++)
        {
            var b = _fairButtons[k];
            b.Visible = k < def.Offers.Length;
            if (!b.Visible) continue;
            var o = def.Offers[k];
            b.Text = $"{o.Give.Amount} {Goods.Name(o.Give.Good).ToLowerInvariant()} → {o.Get.Amount} {Goods.Name(o.Get.Good).ToLowerInvariant()} ×{fair.Stock[k]}";
            var why = _sim.Happenings.CheckFair(me, k);
            b.Disabled = why != Rts.Sim.World.FairResult.Ok;
            b.TooltipText = why switch
            {
                Rts.Sim.World.FairResult.Ok => "Trade a lot: the goods are taken from your storage nearest the fair, and what you get goes there. Shift+click trades five.",
                Rts.Sim.World.FairResult.SoldOut => "The fair has sold out of this.",
                Rts.Sim.World.FairResult.NobodyThere => there ? "" : $"Bring a unit of yours within {def.Radius} columns of the fair's tents to trade.",
                _ => $"You have not got {o.Give.Amount} {Goods.Name(o.Give.Good).ToLowerInvariant()} to give.",
            };
        }
    }

    /// <summary>
    /// The wave button, in Survival: the next wave and how long until it comes (where from once you are told), or how many
    /// of the waves are still out (red while they are), with the score. Click it to look where the next wave comes from,
    /// or at the last wave out.
    /// </summary>
    private void RefreshWaves()
    {
        var waves = _sim.Waves;
        _waveButton.Visible = _sim.Survival >= 0 && !_sim.Match.Over;
        if (!_waveButton.Visible) return;
        long s = (waves.TicksToNext + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
        string clock = $"{s / 60}:{s % 60:00}";
        int next = waves.Came + 1;
        int left = waves.MonstersOut;
        string from = waves.Warned && waves.NextBearing >= 0 ? $" from the {SurvivalSystem.BearingNames[waves.NextBearing]}" : "";
        bool boss = waves.WaveOf(next).Def.Boss;
        _waveButton.Text = left > 0
            ? $"Wave {waves.Came}: {left} left   ·   next in {clock}   ·   score {waves.Score:N0}"
            : $"{(boss ? "Boss wave" : "Wave")} {next} in {clock}{from}{TwistNames(waves, next)}   ·   score {waves.Score:N0}";
        int framed = left > 0 ? 2 : waves.Warned ? 1 : 0;
        if (_waveFramed != framed)
        {
            _waveFramed = framed;
            Frame(_waveButton, framed == 2 ? MatchEndPanel.DefeatColor.Darkened(0.45f) : framed == 1 ? MatchEndPanel.VictoryColor.Darkened(0.5f) : PlainColour);
        }
        var (def, _) = waves.WaveOf(next);
        _waveButton.TooltipText =
            $"Survival: hold your town against the wild. Wave {next}, {def.Name}{(def.Boss ? " (a boss wave)" : "")}: {waves.Describe(next)}." +
            (waves.Warned && waves.NextBearing >= 0 ? $"\nIt comes{from} in {clock}." : $"\nYou will be told where it comes from {SurvivalSystem.WarnTicks / Simulation.TicksPerSecond} seconds before it comes.") +
            (left > 0 ? $"\n{left} of the waves out are still coming for you; a wave not beaten in {SurvivalSystem.HoldTicks / (60 * Simulation.TicksPerSecond)} minutes does not hold the next back." : "") +
            (waves.Warned && waves.TwistsOf(next).Count > 0 ? "\n" + string.Join("\n", waves.TwistsOf(next).Select(t => $"{t.Name}: {t.Text}")) : "") +
            $"\nBeaten: {waves.Beaten} wave{(waves.Beaten == 1 ? "" : "s")}, {waves.Slain} monsters slain. Score {waves.Score:N0}." +
            (waves.Held.Count > 0 ? $"\nBoons held: {string.Join(", ", waves.Held.Select(b => b.Name))}." : "") +
            "\nEach wave beaten leaves goods in your town hall and a quiet spell before the next. Click to look where it comes from.";
    }

    /// <summary>The next wave's twists once you are told of it, for the wave button: "  ·  Ironhide".</summary>
    private static string TwistNames(SurvivalSystem waves, int next)
    {
        if (!waves.Warned) return "";
        var names = waves.TwistsOf(next).Select(t => t.Name).ToList();
        int hard = waves.HardenedOf(next);
        if (hard > 0) names.Add(hard > 1 ? $"Hardened x{hard}" : "Hardened");
        return names.Count > 0 ? "   ·   " + string.Join(", ", names) : "";
    }

    /// <summary>Who holds the town, as the player sees it: neutral, yours, or another player's.</summary>
    private string HolderText(CityState town, int player) =>
        town.Holder == player ? "yours" : town.Holder >= 0 ? $"held by {PlayerName(town.Holder)}" : "neutral";

    /// <summary>
    /// The Beaten button while you have beaten monsters, and the Ride and Recruit buttons while some are
    /// selected. Ride is greyed out when none of them has a unit near that could climb on.
    /// </summary>
    /// <summary>
    /// The prisoner buttons while prisoners you hold are selected (Ransom greyed out while their side cannot pay), or Buy
    /// back while soldiers of yours held by an enemy are.
    /// </summary>
    private void RefreshPrisoners()
    {
        var held = _control.SelectedPrisoners(ours: false);
        var ours = held.Count == 0 ? _control.SelectedPrisoners(ours: true) : held;
        _prisonerRow.Visible = ours.Count > 0;
        if (ours.Count == 0) return;
        var u = _sim.Units;
        var p = _sim.Prisoners.Of(ours[0])!;
        int i = u.IndexOf(ours[0]);
        string price = CostText(_sim.Prisoners.Ransom(i));
        bool mine = held.Count > 0;
        _prisonerLabel.Text = mine ? $"{ours.Count} prisoner{(ours.Count > 1 ? "s" : "")} of yours:" : $"{ours.Count} of yours held prisoner:";
        _ransomButton.Text = mine ? $"Ransom ({price})" : $"Buy back ({price})";
        bool canPay = false;
        foreach (int id in ours)
            if (_sim.Prisoners.Of(id) is { } q && _sim.Prisoners.CanRansom(q)) canPay = true;
        _ransomButton.Disabled = !canPay;
        _workButton.Visible = _winOverButton.Visible = _releaseButton.Visible = mine;
        _workButton.Disabled = p.Stage == PrisonerStage.Working && ours.Count == 1;
        _winOverButton.Disabled = p.Stage == PrisonerStage.WinningOver && ours.Count == 1;
    }

    private void RefreshTaming()
    {
        int waiting = _control.AllBeaten().Count;
        _beatenButton.Visible = waiting > 0;
        _beatenButton.Text = $"Beaten: {waiting}";
        var beaten = _control.OwnBeaten();
        _tameRow.Visible = beaten.Count > 0;
        if (beaten.Count == 0) return;
        var u = _sim.Units;
        var first = _sim.Content.Units[u.Def[u.IndexOf(beaten[0])]];
        string name = (beaten.Count == 1 ? first.Name : Plural(first.Name)).ToLowerInvariant();
        _tameLabel.Text = $"{beaten.Count} beaten {name}:";
        int canRide = 0;
        foreach (int id in beaten)
            if (_sim.Monsters.RiderFor(u.IndexOf(id)) >= 0) canRide++;
        if (first.Ride is { } ride)
        {
            string rider = ride.Rider.Name.ToLowerInvariant();
            _rideButton.Text = canRide > 0 ? $"Ride: {ride.Becomes.Name.ToLowerInvariant()}" : $"Ride: needs a {rider} near";
            _rideButton.TooltipText = $"The nearest {rider} of yours within {MonsterSystem.RideRange} blocks climbs on and becomes a " +
                                      $"{ride.Becomes.Name.ToLowerInvariant()}, keeping its share of health. The {first.Name.ToLowerInvariant()} is gone.\n" +
                                      ride.Becomes.Description;
        }
        else
        {
            _rideButton.Text = "Ride: nobody can";
            _rideButton.TooltipText = $"Nobody rides a {first.Name.ToLowerInvariant()}.";
        }
        _rideButton.Disabled = canRide == 0;
    }

    /// <summary>
    /// The den button while a cleared den your faction can use is near your selected units: for the Orcs, a
    /// wolf lodge put up on it (greyed out while you cannot pay); for a form, the unit that takes it.
    /// </summary>
    /// <summary>The Dusk Bloom button while the Dusk Staff's bearer is selected (greyed out until it can bloom again).</summary>
    private void RefreshBloom()
    {
        int id = _control.StaffSelected();
        _bloomButton.Visible = id != 0;
        if (id == 0) return;
        var tree = _sim.DuskTree;
        bool ready = tree.CanBloom(_sim.Units.IndexOf(id));
        long wait = Math.Max(0, tree.BloomReady - _sim.Tick);
        _bloomButton.Text = KeyBindings.Keys(ready ? "Dusk Bloom [,]" : $"Dusk Bloom in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _bloomButton.TooltipText = $"The Dusk Staff's bearer heals every ally within {DuskTreeSystem.BloomRange} blocks, itself too, " +
                                   $"by {DuskTreeSystem.BloomHeal}. Then it waits {DuskTreeSystem.BloomCooldownTicks / Simulation.TicksPerSecond} s.";
        _bloomButton.Disabled = !ready;
    }

    /// <summary>The Earth Wall button while a mage of yours is selected (greyed out while none is ready).</summary>
    private void RefreshEarthWall()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.EarthWall;
        _earthWallButton.Visible = _control.OwnCasters().Count > 0 || tool;
        _earthWallButton.SetPressedNoSignal(tool);
        if (!_earthWallButton.Visible) return;
        int ready = _control.ReadyCaster();
        int next = ready != 0 ? ready : _control.ReadyCaster(soonest: true);
        long wait = next == 0 ? 0 : Math.Max(0, _sim.Spells.ReadyAt(_sim.Units.IndexOf(next)) - _sim.Tick);
        _earthWallButton.Text = KeyBindings.Keys(ready != 0 || next == 0 ? "Earth Wall  [Shift+Y]"
            : $"Earth Wall in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _earthWallButton.TooltipText = $"A mage raises a wall of earth {SpellSystem.Height} blocks high along a line of up to " +
                                       $"{SpellSystem.MaxLength} columns, within {SpellSystem.CastRange} blocks of it. " +
                                       $"It crumbles after {SpellSystem.LastsTicks / Simulation.TicksPerSecond} s; workers can dig through it before then. " +
                                       $"Then that mage waits {SpellSystem.CooldownTicks / Simulation.TicksPerSecond} s. " +
                                       $"Up to {SpellSystem.MaxGroup} ready mages selected together cast as one: each extra mage makes the wall " +
                                       $"a column thicker and {SpellSystem.WallPerHelper} columns longer.";
        _earthWallButton.Disabled = ready == 0 && !tool;
        ManaGate(_earthWallButton, Spell.EarthWall, "Earth Wall", tool);
    }

    /// <summary>The Ice Bridge button while a mage of yours is selected (greyed out while none is ready).</summary>
    private void RefreshIceBridge()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.IceBridge;
        _iceBridgeButton.Visible = _control.OwnCasters(Spell.IceBridge).Count > 0 || tool;
        _iceBridgeButton.SetPressedNoSignal(tool);
        if (!_iceBridgeButton.Visible) return;
        int ready = _control.ReadyCaster(spell: Spell.IceBridge);
        int next = ready != 0 ? ready : _control.ReadyCaster(soonest: true, spell: Spell.IceBridge);
        long wait = next == 0 ? 0 : Math.Max(0, _sim.Spells.ReadyAt(_sim.Units.IndexOf(next)) - _sim.Tick);
        _iceBridgeButton.Text = KeyBindings.Keys(ready != 0 || next == 0 ? "Ice Bridge  [Shift+']"
            : $"Ice Bridge in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _iceBridgeButton.TooltipText = $"A mage freezes the water into a level way of ice from bank to bank, up to {SpellSystem.IceLength} columns long " +
                                       $"and {SpellSystem.IceWidth} wide, within {SpellSystem.CastRange} blocks of it, that anyone can walk on, slipping and sliding. " +
                                       $"It cracks, then melts after {SpellSystem.IceLastsTicks / Simulation.TicksPerSecond} s: " +
                                       "whoever is still on it falls, and drowns in deep water. " +
                                       $"Then that mage waits {SpellSystem.CooldownTicks / Simulation.TicksPerSecond} s before its next spell. " +
                                       $"Up to {SpellSystem.MaxGroup} ready mages selected together cast as one: each extra mage makes the bridge " +
                                       $"{SpellSystem.IceWidthPerHelper} columns wider.";
        _iceBridgeButton.Disabled = ready == 0 && !tool;
        ManaGate(_iceBridgeButton, Spell.IceBridge, "Ice Bridge", tool);
    }

    /// <summary>The Chasm button while a mage of yours is selected (greyed out while none is ready).</summary>
    private void RefreshChasm()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.Chasm;
        _chasmButton.Visible = _control.OwnCasters(Spell.Chasm).Count > 0 || tool;
        _chasmButton.SetPressedNoSignal(tool);
        if (!_chasmButton.Visible) return;
        int ready = _control.ReadyCaster(spell: Spell.Chasm);
        int next = ready != 0 ? ready : _control.ReadyCaster(soonest: true, spell: Spell.Chasm);
        long wait = next == 0 ? 0 : Math.Max(0, _sim.Spells.ReadyAt(_sim.Units.IndexOf(next)) - _sim.Tick);
        _chasmButton.Text = KeyBindings.Keys(ready != 0 || next == 0 ? "Chasm  [Shift+Z]"
            : $"Chasm in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _chasmButton.TooltipText = $"A mage opens the ground {SpellSystem.ChasmDepth} blocks deep along a line of up to " +
                                   $"{SpellSystem.MaxLength} columns, within {SpellSystem.CastRange} blocks of it: too deep to climb out of. " +
                                   $"Whoever stands there falls in and takes {SpellSystem.FallDamage} damage. " +
                                   $"It closes after {SpellSystem.ChasmLastsTicks / Simulation.TicksPerSecond} s and lifts them out. " +
                                   "Not under buildings, nor beside water. " +
                                   $"Then that mage waits {SpellSystem.CooldownTicks / Simulation.TicksPerSecond} s before its next spell. " +
                                   $"Up to {SpellSystem.MaxGroup} ready mages selected together cast as one: each extra mage makes the chasm " +
                                   $"a column wider and {SpellSystem.WallPerHelper} columns longer.";
        _chasmButton.Disabled = ready == 0 && !tool;
        ManaGate(_chasmButton, Spell.Chasm, "Chasm", tool);
    }

    /// <summary>The Flood button while a marsh shaman of yours is selected (greyed out while none is ready).</summary>
    private void RefreshFlood()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.Flood;
        _floodButton.Visible = _control.OwnCasters(Spell.Flood).Count > 0 || tool;
        _floodButton.SetPressedNoSignal(tool);
        if (!_floodButton.Visible) return;
        int ready = _control.ReadyCaster(spell: Spell.Flood);
        int next = ready != 0 ? ready : _control.ReadyCaster(soonest: true, spell: Spell.Flood);
        long wait = next == 0 ? 0 : Math.Max(0, _sim.Spells.ReadyAt(_sim.Units.IndexOf(next)) - _sim.Tick);
        _floodButton.Text = KeyBindings.Keys(ready != 0 || next == 0 ? "Flood  [Ctrl+Y]"
            : $"Flood in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _floodButton.TooltipText = $"A marsh shaman calls the water up out of the ground along a line of up to {SpellSystem.MaxLength} columns, " +
                                   $"within {SpellSystem.CastRange} blocks of it: soft ground (grass, soil, sand, mud) turns to a pool a block deep. " +
                                   $"Everyone else wades through it at {UnitMovement.WadePercent}% of their pace; your brood swims it at full pace, " +
                                   "heals twice as fast in it and lies hidden in it. Not on stone, roads or buildings, nor where the water would run off. " +
                                   $"It drains after {SpellSystem.FloodLastsTicks / Simulation.TicksPerSecond} s. " +
                                   $"Then that shaman waits {SpellSystem.CooldownTicks / Simulation.TicksPerSecond} s before its next spell. " +
                                   $"Up to {SpellSystem.MaxGroup} ready shamans selected together cast as one: each extra one makes the pool " +
                                   $"a column wider and {SpellSystem.WallPerHelper} columns longer.";
        _floodButton.Disabled = ready == 0 && !tool;
        ManaGate(_floodButton, Spell.Flood, "Flood", tool);
    }

    /// <summary>The Grow Forest button while a mage of yours is selected (greyed out while none is ready).</summary>
    private void RefreshGrowForest()
    {
        bool tool = _control.Tool == PlayerControl.ToolMode.GrowForest;
        _growForestButton.Visible = _control.OwnCasters(Spell.GrowForest).Count > 0 || tool;
        _growForestButton.SetPressedNoSignal(tool);
        if (!_growForestButton.Visible) return;
        int ready = _control.ReadyCaster(spell: Spell.GrowForest);
        int next = ready != 0 ? ready : _control.ReadyCaster(soonest: true, spell: Spell.GrowForest);
        long wait = next == 0 ? 0 : Math.Max(0, _sim.Spells.ReadyAt(_sim.Units.IndexOf(next)) - _sim.Tick);
        _growForestButton.Text = KeyBindings.Keys(ready != 0 || next == 0 ? "Grow Forest  [Shift+L]"
            : $"Grow Forest in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} s");
        _growForestButton.TooltipText = $"A mage grows full-grown trees along a line of up to {SpellSystem.MaxLength} columns, " +
                                        $"within {SpellSystem.CastRange} blocks of it: a tree on every other spot, with a gap between each two. " +
                                        "Trunks stop arrows and block the way, so the grove is cover for archers and a screen an army must file through. " +
                                        "The trees stay, and woodcutters can fell them for wood. Not on buildings, water or units. " +
                                        $"Then that mage waits {SpellSystem.CooldownTicks / Simulation.TicksPerSecond} s before its next spell. " +
                                        $"Up to {SpellSystem.MaxGroup} ready mages selected together cast as one: each extra mage adds a row of trees " +
                                        "on the gaps of the first and makes it " + $"{SpellSystem.WallPerHelper} columns longer.";
        _growForestButton.Disabled = ready == 0 && !tool;
        ManaGate(_growForestButton, Spell.GrowForest, "Grow Forest", tool);
    }

    /// <summary>
    /// A spell button says what the spell costs, and is greyed out while the local player has too little mana
    /// for one mage to cast it.
    /// </summary>
    private void ManaGate(Button button, Spell spell, string name, bool tool)
    {
        int cost = SpellSystem.ManaCost(spell);
        button.TooltipText += $" Each mage that casts it pays {cost} mana; shrines channel mana from crystal dug in the caverns.";
        if (tool || _sim.Economy.Player(PlayerControl.LocalPlayer).Mana >= cost) return;
        button.Text = $"{name}: needs {cost} mana";
        button.Disabled = true;
    }

    /// <summary>The Take down button (Craft guilds' salvage), for a finished building of yours that is selected.</summary>
    private void RefreshSalvage()
    {
        var b = _sim.Buildings.Get(_control.SelectedBuilding);
        bool show = b != null && b.Owner == PlayerControl.LocalPlayer && (b.Salvaging || _sim.Economy.Salvageable(PlayerControl.LocalPlayer, b));
        _salvageButton.Visible = show;
        if (!show) return;
        _salvageButton.Text = b!.Salvaging ? "Stop taking it down" : "Take down (salvage)";
        _salvageButton.TooltipText = b.Salvaging
            ? "Workers stop taking it down; the work done so far is kept."
            : "Workers (automatic ones too, or right click it with workers) take it down in half the time it took to build. " +
              "Half its cost, less if it is damaged, and every good it holds go to your nearest other storage.";
    }

    /// <summary>Shows the harvest early button on a field of yours while a locust swarm is about.</summary>
    private void RefreshHarvestEarly()
    {
        var b = _sim.Buildings.Get(_control.SelectedBuilding);
        var ev = _sim.Happenings;
        bool show = b != null && b.Owner == PlayerControl.LocalPlayer && ev.SwarmAbout && b.Active
                    && b.Def.Kind is BuildingKind.Farm or BuildingKind.Orchard;
        _harvestEarlyButton.Visible = show;
        if (!show) return;
        int bare = (int)Math.Max(0, (b!.BareUntil - _sim.Tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond);
        _harvestEarlyButton.Disabled = !ev.Crop(b);
        _harvestEarlyButton.Text = bare > 0 ? (b.Stripped ? $"Stripped by locusts ({bare}s)" : $"Harvested early ({bare}s)") : "Harvest early";
        _harvestEarlyButton.TooltipText = "Bring the crop in now, before the locusts reach it: " +
            (b.Def.Kind == BuildingKind.Farm ? $"{Rts.Sim.World.WorldEventSystem.EarlyRounds * _sim.Economy.FarmYieldOf(b.Owner)} food at once" : "a basket at once") +
            $", then the field lies bare for {Rts.Sim.World.WorldEventSystem.EarlyTicks / Simulation.TicksPerSecond} seconds with nothing on it for a swarm. " +
            "Brought in too long before the swarm comes, it grows again in time to be eaten.";
    }

    private void RefreshSluice()
    {
        var dam = _control.NearDam();
        _sluiceButton.Visible = dam != null;
        if (dam == null) return;
        _sluiceButton.Text = dam.Open ? "Shut the dam's sluice" : "Open the dam's sluice";
        _sluiceButton.TooltipText = dam.Open
            ? "The boards go back into the sluice and the dam holds the water back again (not while anyone stands in the gap). " +
              "Water that has already poured through stays where it is."
            : "The sluice's boards under the top one come out, and the water pours through into any lower ground on the far side: " +
              "a dug channel, a pit or the enemy's tunnels. The top board stays, so units still walk across.";
    }

    private Button FleetButton(string text, string name, SeaDuty duty)
    {
        var b = MakeToolButton(text);
        b.Name = name;
        b.Icon = UiIcons.Get("ship");
        b.ToggleMode = false;
        b.Visible = false;
        b.Pressed += () => _control.ToggleFleetGoal(duty);
        return b;
    }

    private void RefreshShips()
    {
        var (boats, fishing) = _control.SelectedFishers();
        _fishButton.Visible = boats > 0;
        if (boats > 0)
        {
            _fishButton.Text = fishing == boats ? $"Fishing ({fishing})" : $"Go fishing ({fishing}/{boats} fishing)";
            _fishButton.TooltipText = "Your selected fishing boats sail out to open water at least " + (EconomySystem.OpenReach + 1) +
                " columns from the shore, within " + EconomySystem.FishReach + " of their nearest dock, fish there and bring the catch " +
                "home to the dock, again and again. Right-click one of your docks to fish from it. Sending them anywhere stops them.";
        }
        var (warships, watching, mending) = _control.SelectedWarships();
        _seaWatchButton.Visible = warships > 0;
        if (warships > 0)
        {
            _seaWatchButton.Text = watching == 0 ? "Sea watch: off" : mending > 0 ? $"Sea watch: on ({watching}/{warships}, {mending} at the dock)"
                : $"Sea watch: on ({watching}/{warships})";
            _seaWatchButton.TooltipText = watching == warships
                ? "Turn the sea watch off: your selected warships stop acting on their own."
                : "Your selected warships act on their own: they keep the water where they are, go after enemy boats within " +
                  BoatSystem.WatchRange + " columns (pirates too), answer whoever hits them, and give up a chase more than " +
                  BoatSystem.WatchLeash + " columns out. Badly hurt (" + BoatSystem.WatchRetreatPercent + "% or less) they pull back to " +
                  "your nearest dock to be mended, then go back. Alt+right-click water to patrol there and back, or one of your boats " +
                  "to escort it. Any other order ends the watch. On watch they fight well: they turn their broadside to what they shoot (" +
                  BoatSystem.BroadsidePercent + "% damage abeam), join their fleet mates' fire, keep at range from foes they outrange, " +
                  "close in under a bombard ship's guns, and board an enemy boat when their boarders can take it.";
        }
        foreach (var b in new[] { _blockadeButton, _raidButton, _supportButton }) b.Visible = warships > 0;
        if (warships > 0)
        {
            var tool = _control.Tool == PlayerControl.ToolMode.FleetGoal ? _control.FleetTool : SeaDuty.None;
            _blockadeButton.Text = tool == SeaDuty.Blockade ? "Blockade: click the water" : "Blockade";
            _blockadeButton.TooltipText = "Click a harbour: your selected warships hold the water off it, sink every enemy boat within " +
                BoatSystem.BlockadeRange + " columns, and with nothing afloat shell the enemy docks there.";
            _raidButton.Text = tool == SeaDuty.Raid ? "Raid: click a spot" : "Raid";
            _raidButton.TooltipText = "Click a spot by the enemy's shore: your selected warships sail there and fall on the boats that do " +
                "not fight (fishing boats, transports), then the buildings they can shoot from the water. They leave warships be, and " +
                "run for home when a stronger fleet comes at them.";
            _supportButton.Text = tool == SeaDuty.Support ? "Support army: click the army" : "Support army";
            _supportButton.TooltipText = "Click one of your armies (or near it): your selected warships keep to the water nearest it and " +
                "shoot the enemies fighting it within " + BoatSystem.SupportRange + " columns, from the water.";
        }
        var (ships, aboard, seats) = _control.SelectedShips();
        _unloadButton.Visible = ships > 0;
        if (ships == 0) return;
        _unloadButton.Disabled = aboard == 0;
        _unloadButton.Text = $"Put ashore ({aboard}/{seats} aboard)";
        _unloadButton.TooltipText = aboard == 0
            ? "Nobody is aboard. Select units and right-click your ship: they walk aboard from the shore beside it."
            : "Your selected ships sail to the nearest land within " + BoatSystem.UnloadReach + " columns and put everyone aboard " +
              "ashore. Right-click land with a ship selected to put them ashore there instead.";
    }

    private void RefreshRuin()
    {
        var ruin = _control.NearRuin();
        _ruinButton.Visible = ruin != null;
        if (ruin == null) return;
        int done = _sim.Ruins.Progress(PlayerControl.LocalPlayer, ruin.Index) * 100 / RuinSystem.SearchTicks;
        if (ruin.Deep)
        {
            bool guarded = _sim.Ruins.Guarded(ruin);
            _ruinButton.Disabled = guarded;
            _ruinButton.Icon = UiIcons.Get("vault");
            _ruinButton.Text = guarded ? "Open the sealed vault (its sentinels stand guard)"
                : done > 0 ? $"Open the sealed vault ({done}% searched)" : "Open the sealed vault";
            _ruinButton.TooltipText = "A vault cut into the deep caves by an older people, holding more than any ruin above. " +
                                      (guarded ? "Its sentinels must all fall before anyone can search it: right click on them to attack. " : "") +
                                      $"Your selected units walk in and search it: {RuinSystem.SearchTicks / Simulation.TicksPerSecond} s for one, " +
                                      $"faster with up to {RuinSystem.MaxHands} together. The first side to finish gets it, once a match.";
            return;
        }
        if (ruin.Haunted && _sim.Ruins.Guarded(ruin))
        {
            int lit = ruin.Wardfires.Length - RuinSystem.DarkFires(ruin);
            _ruinButton.Disabled = ruin.Laid;
            _ruinButton.Icon = UiIcons.Get("wardfire");
            _ruinButton.Text = ruin.Laid ? "Search the haunted ruin (cut down the last of its dead)"
                : $"Light the wardfires ({lit} of {ruin.Wardfires.Length} lit)";
            _ruinButton.TooltipText = "Restless dead haunt this ruin; nobody searches it while they walk. " +
                                      $"Blades and arrows deal them {_sim.Content.HauntGuards[0].Incorporeal}% out of a wardfire's glow (magic bites whole), " +
                                      "and they rise again while any wardfire is dark. " +
                                      $"A unit standing by one lights it in {RuinSystem.KindleTicks / Simulation.TicksPerSecond} s. " +
                                      (ruin.Laid ? "" : "This sends your nearest selected unit to each dark one.");
            return;
        }
        _ruinButton.Disabled = false;
        _ruinButton.Icon = UiIcons.Get(ruin.Haunted ? "wardfire" : "ruin");
        _ruinButton.Text = done > 0 ? $"Search the old ruin ({done}% searched)" : "Search the old ruin";
        _ruinButton.TooltipText = "Your selected units walk into the old ruin and search it for what its builders left behind: " +
                                  $"{RuinSystem.SearchTicks / Simulation.TicksPerSecond} s for one, faster with up to {RuinSystem.MaxHands} together. " +
                                  "The first side to finish gets it, once a match. Right click on the ruin does the same.";
    }

    private void RefreshBand()
    {
        var band = _control.NearBand();
        _bandButton.Visible = band != null;
        if (band == null) return;
        int player = PlayerControl.LocalPlayer;
        int done = _sim.Bands.Progress(player, band.Index) * 100 / BandSystem.TalkTicks;
        bool room = _sim.Bands.HasRoom(player, band);
        _bandButton.Text = !room ? $"Welcome {band.Def.Name} (needs room for {band.Def.Workers})"
            : done > 0 ? $"Welcome {band.Def.Name} ({done}%)" : $"Welcome {band.Def.Name}";
        _bandButton.TooltipText = $"{Capital(band.Def.Name)} camp out here, waiting for a town to take them in. {band.Def.Lore}\n" +
                                  $"Your selected units walk to their fire and talk them round ({BandSystem.TalkTicks / Simulation.TicksPerSecond} s). " +
                                  $"{band.Def.Workers} join you as workers once you have room for them in your houses" +
                                  (band.Def.Goods.Length > 0 ? $", bringing {CostText(band.Def.Goods)}" : "") +
                                  ". The first side to take them in gets them. Right click on the camp does the same.";
    }

    private void RefreshCompany()
    {
        var co = _control.NearCompany();
        _companyButton.Visible = co != null;
        if (co == null) return;
        int player = PlayerControl.LocalPlayer;
        var mercs = _sim.Mercs;
        int price = mercs.PriceFor(player, co);
        string name = co.Def.Name;
        bool mine = co.State == Rts.Sim.Units.CompanyState.Hired && co.Holder == player;
        _companyButton.Disabled = !mercs.CanHire(player, co);
        _companyButton.Text = co.State switch
        {
            _ when mine && price > 0 => $"Pay {name} on   {price} gold ({mercs.SecondsLeft(co)}s left)",
            _ when mine => $"{Capital(name)}: paid two contracts ahead ({mercs.SecondsLeft(co)}s left)",
            Rts.Sim.Units.CompanyState.Hired when price > 0 => $"Buy {name} away   {price} gold",
            Rts.Sim.Units.CompanyState.Broken => $"{Capital(name)} mourn their captain",
            Rts.Sim.Units.CompanyState.Raiding => $"{Capital(name)} are out raiding",
            _ when price > 0 => $"Hire {name}   {price} gold",
            _ => $"{Capital(name)} are on the road",
        };
        int seconds = co.Def.ContractTicks / Simulation.TicksPerSecond;
        _companyButton.TooltipText = $"{Capital(name)}, led by {co.Def.Captain}: {co.Def.Style}. {co.Def.Lore}\n" +
            $"A contract is {co.Def.Fee} gold for {seconds} s. Hired, the captain and {co.AtCamp + co.Out.Count} soldiers come out " +
            "as your own army, set to defend your towns (under your general if you have one); they need no houses. " +
            "Pay them on before the contract runs out, or they " + (co.Def.Temper == Rts.Sim.Content.CompanyTemper.Raid ? "turn on you and raid your town" : "walk home") +
            ". A rival who has seen the camp can buy them away for half again what you paid. If the captain falls, the company breaks. " +
            "Right click on the camp hires them too.";
    }

    private void RefreshDen()
    {
        int player = PlayerControl.LocalPlayer;
        var lair = _control.UsableDen();
        var use = lair != null ? _sim.Monsters.DenUse(player, lair) : null;
        _denButton.Visible = lair != null && use != null;
        if (lair == null || use == null) return;
        string den = $"{lair.Monster.Name.ToLowerInvariant()} den";
        if (use.Building is { } def)
        {
            bool afford = _sim.Economy.CanAfford(player, def.Cost);
            _denButton.Text = $"Make the {den} a {def.Name.ToLowerInvariant()}   {CostText(def.Cost)}";
            _denButton.Icon = UiIcons.Get(def.Icon.Length > 0 ? def.Icon : def.Id);
            string yield = def.YieldTicks > 0
                ? $" Brings in {CostText(def.Yield)} every {def.YieldTicks / Simulation.TicksPerSecond} s once built."
                : "";
            _denButton.TooltipText = $"Your selected workers build a {def.Name.ToLowerInvariant()} on the cleared {den}, which is gone. " +
                                     $"It houses {def.Housing}.{yield}";
            _denButton.Disabled = !afford;
        }
        else if (use.Form is { } form)
        {
            _denButton.Text = $"Make a {form.EvolvesFrom!.Name.ToLowerInvariant()} a {form.Name.ToLowerInvariant()} at the {den}";
            _denButton.Icon = null;
            _denButton.TooltipText = $"The selected {form.EvolvesFrom!.Name.ToLowerInvariant()} nearest the den becomes a " +
                                     $"{form.Name.ToLowerInvariant()}, a form it can get nowhere else. The den is gone.\n{form.Description}";
            _denButton.Disabled = false;
        }
        else if (use.Relic is { } relic)
        {
            _denButton.Text = $"Take up the {relic.Name.ToLowerInvariant()} at the {den}";
            _denButton.Icon = UiIcons.Get(relic.Icon);
            _denButton.TooltipText = $"The selected fighting unit nearest the den, without a relic already, takes up the {relic.Name.ToLowerInvariant()}" +
                                     $"{RelicText(relic)}. It keeps it until it dies, then drops it where it falls for any fighting unit to pick up. The den is gone.\n{relic.Description}";
            _denButton.Disabled = false;
        }
    }

    /// <summary>What a relic gives its bearer, as ": +60 hit points, +2 armour", or "" for nothing.</summary>
    internal static string RelicText(Rts.Sim.Content.RelicDef relic)
    {
        var parts = new List<string>();
        if (relic.Hp > 0) parts.Add($"+{relic.Hp} hit points");
        if (relic.Damage > 0) parts.Add($"+{relic.Damage} damage");
        if (relic.Armour > 0) parts.Add($"+{relic.Armour} armour");
        return parts.Count > 0 ? ": " + string.Join(", ", parts) : "";
    }

    /// <summary>
    /// The evolve rows, one for each type of selected unit of yours that has forms, if one of them can
    /// evolve or the type has a form it takes on its own: how many there are and how many are ready (or
    /// the experience the most seasoned one has and needs), a button per form that is greyed out until one
    /// of them can take it, and the form the type takes on its own.
    /// </summary>
    private void RefreshEvolveRows()
    {
        int player = PlayerControl.LocalPlayer;
        var u = _sim.Units;
        var evolution = _sim.Evolution;
        var types = new List<UnitDef>();
        if (evolution.Rules(player) != null)
        {
            foreach (int id in _control.Selected)
            {
                int i = u.IndexOf(id);
                var def = _sim.Content.Units[u.Def[i]];
                if (u.Owner[i] != player || def.Forms.Count == 0 || types.Contains(def)) continue;
                if (evolution.CanEvolve(i) || evolution.AutoForm(player, def) != null || evolution.WaitsForHero(i)) types.Add(def);
            }
            types.Sort((a, b) => a.Index.CompareTo(b.Index));
        }
        var key = new StringBuilder();
        foreach (var t in types) key.Append(t.Index).Append(',');
        if (key.ToString() != _evolveKey) BuildEvolveRows(types, key.ToString());

        foreach (var row in _evolveRows)
        {
            int count = 0, ready = 0, best = -1;
            var canTake = new bool[row.Forms.Count];
            foreach (int id in _control.Selected)
            {
                int i = u.IndexOf(id);
                if (u.Owner[i] != player || u.Def[i] != row.Unit.Index) continue;
                count++;
                if (best < 0 || u.Xp[i] > u.Xp[best]) best = i;
                bool any = false;
                for (int k = 0; k < row.Forms.Count; k++)
                    if (evolution.CanEvolve(i, row.Forms[k].Form)) any = canTake[k] = true;
                if (any) ready++;
            }
            string name = (count == 1 ? row.Unit.Name : Plural(row.Unit.Name)).ToLowerInvariant();
            int next = best >= 0 ? evolution.NextLevelXp(best) : -1;
            string state = ready > 0 ? $"{ready} ready" : best < 0 ? "" : next > 0 ? $"{u.Xp[best]}/{next} xp" : $"{u.Xp[best]} xp";
            row.Label.Text = $"{count} {name}, {state}:";
            for (int k = 0; k < row.Forms.Count; k++)
            {
                var (button, form) = row.Forms[k];
                string? needs = Needs(form.Requires, form.Faction);
                // A hero is one of a kind: none rises while yours lives.
                if (needs == null && form.Hero && evolution.HasHero(player, form)) needs = "you have one";
                button.Text = needs != null ? $"{form.Name}: {needs}" : form.Name;
                button.Disabled = !canTake[k];
            }
            var auto = evolution.AutoForm(player, row.Unit);
            row.Auto.Text = auto != null ? $"Auto: {auto.Name}" : "Auto: off";
            row.Auto.SetPressedNoSignal(auto != null);
        }
    }

    private string DescribeTool()
    {
        switch (_control.Tool)
        {
            case PlayerControl.ToolMode.Terrain:
                return "Terrain tool: left click digs, right click places stone (T or Esc to leave)";
            case PlayerControl.ToolMode.Test:
                return $"Test mode: left click to place {_control.TestPlacing}\nRight click or Esc to stop";
            case PlayerControl.ToolMode.Build:
            {
                var ghost = _control.Ghost;
                string why = !ghost.Visible ? "" : ghost.Result switch
                {
                    PlaceResult.Ok => "",
                    PlaceResult.Crowded => "   (too close to another building)",
                    PlaceResult.Uneven => "   (the ground is too steep)",
                    PlaceResult.Blocked => "   (something is in the way)",
                    PlaceResult.NoWater => "   (it must stand right beside water)",
                    PlaceResult.NotDeep => "   (it must stand in the deep caves, under the land)",
                    PlaceResult.OnlyOne => "   (you have a great work already)",
                    PlaceResult.CannotAfford => "   (not enough goods)",
                    PlaceResult.Locked when _control.BuildDef is { } def => $"   ({Needs(def.Requires, def.Faction)})",
                    _ => "   (off the map)",
                };
                if (_control.Planning && ghost.Result is PlaceResult.Ok or PlaceResult.CannotAfford)
                    return $"Planning a {_control.BuildDef?.Name.ToLowerInvariant()}: left click marks it out, to start later by right clicking it" +
                           (ghost.Result == PlaceResult.CannotAfford ? "   (not enough goods yet)" : "") +
                           $"\nShift+click to plan more, {KeyOf("plan_mode")} for plan mode, right click or Esc to stop";
                return $"Placing a {_control.BuildDef?.Name.ToLowerInvariant()}: left click builds it with the selected workers{why}\n" +
                       $"Shift+click to place more, {KeyOf("plan_mode")} to plan instead, right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Tunnel:
                return "Tunnel: left click where the selected sappers dig to (on a building: under it, to bring it down)" +
                       (_control.OwnSappers().Count == 0 ? "   (select sappers first)" : "") +
                       "\nShift+click to dig another, right click or Esc to stop";
            case PlayerControl.ToolMode.ArmyGoal when _control.GeneralTool:
                return "Take a town: click the enemy town for your general to take, with every army under it\nRight click or Esc to stop";
            case PlayerControl.ToolMode.ArmyGoal:
            {
                string what = _control.GoalTool switch
                {
                    ArmyGoal.AttackTown => "Attack a town: click the enemy town for the army to attack",
                    ArmyGoal.Hold => "Hold a place: click where the army stands its ground",
                    ArmyGoal.GuardRoad => _control.RoadEndSet ? "Guard a road: click the road's other end" : "Guard a road: click one end of the road",
                    ArmyGoal.DefendTowns => "Defend the towns: click where the army waits for a raid",
                    ArmyGoal.GuardCaravans => "Guard caravans: click where the army waits, by a trade road",
                    ArmyGoal.ClearLairs => "Clear the lairs: click where the army waits, by the lairs to clear",
                    ArmyGoal.TakeSites => "Take the sites: click where the army waits, by the ancient sites to take",
                    ArmyGoal.HuntBounties => "Hunt bounties: click where the army waits for a wanted monster to come near",
                    ArmyGoal.Ambush => "Set an ambush: click the trap, on a road or in a pass the enemy will come by",
                    ArmyGoal.Waylay => "Waylay them: click the ground the army watches over; it lays and moves its own trap",
                    _ => "Raid caravans: click where the army lies in wait",
                };
                return what + (_control.SelectedArmy() is { } a ? $" (army {a.Id})" : "") + "\nThe buttons pick another goal   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Blueprint:
                return DescribeBlueprintTool();
            case PlayerControl.ToolMode.SaveBlueprint:
                return $"Saving a blueprint: draw a box round buildings of yours to keep them" +
                       (_control.BlueprintPicked.Count > 0 ? $"   ({_control.BlueprintPicked.Count} in the box)" : "") +
                       "\nRight click or Esc to stop";
            case PlayerControl.ToolMode.AllyCall:
                return (_control.AllyTool == AllyCallKind.Attack
                           ? "Call your allies to attack: click the enemy town they gather by, to strike once your army comes"
                           : "Call your allies to hold a place: click where they stand with you") +
                       "\nRight click or Esc to stop";
            case PlayerControl.ToolMode.FleetGoal:
                return (_control.FleetTool switch
                {
                    SeaDuty.Blockade => "Blockade: click the harbour or water your warships hold",
                    SeaDuty.Raid => "Raid: click the enemy shore or water your warships raid",
                    _ => "Support army: click one of your armies (or near it) for your warships to support from the water",
                }) + "\nThe buttons pick another goal   Right click or Esc to stop";
            case PlayerControl.ToolMode.PatrolArea:
                return (_control.AreaStarted
                           ? "Patrol an area: let go to send the selected soldiers on rounds of it"
                           : "Patrol an area: drag out the area for the selected soldiers to patrol") +
                       (_control.OwnScoutable().Count == 0 ? "   (select soldiers first)" : "") +
                       "\nShift keeps the tool for another   Right click or Esc to stop";
            case PlayerControl.ToolMode.Zone:
            {
                string kind = _control.PaintZone switch
                {
                    ZoneKind.None => "rub out zones",
                    ZoneKind.KeepClear => "paint a keep-clear zone",
                    var k => $"paint a {k.ToString().ToLowerInvariant()} zone",
                };
                return (_control.ZoneStarted
                           ? $"Zones: let go to {kind} over {_control.ZonePreview.Count} columns"
                           : $"Zones: drag out an area to {kind} for your governors (up to {Zone.MaxSide} a side)") +
                       "\nThe buttons pick another kind   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Dig:
                return (_control.DigStarted
                           ? $"Dig: let go to mark out {_control.DigPreview.Count} columns, dug {_control.DigDepth} deep"
                           : $"Dig: drag out an area for the selected workers and sappers to dig, {_control.DigDepth} deep") +
                       (_control.OwnDiggers().Count == 0 ? "   (select workers or sappers first)" : "") +
                       $"\n{KeyOf("dig_shallower")} and {KeyOf("dig_deeper")}: shallower or deeper   Shift: mark out another   Right click or Esc to stop";
            case PlayerControl.ToolMode.Wall:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                return (_control.WallStarted
                           ? $"Wall: let go to wall off {ok} columns" + (ok < preview.Count ? $" ({preview.Count - ok} have no room or goods)" : "")
                           : "Wall: drag a line for the selected workers to wall off") +
                       (_control.OwnWorkers().Count == 0 ? "   (select workers first)" : "") +
                       $"\nShift: draw another   Right click or Esc to stop   ({KeyOf("build_barrier_gate")}: a gate, which only your units walk through)";
            }
            case PlayerControl.ToolMode.EarthWall:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                return (_control.WallStarted
                           ? $"Earth Wall: let go to raise earth on {ok} columns" + (ok < preview.Count ? $" ({preview.Count - ok} have a unit, a building or water on them)" : "")
                           : $"Earth Wall: drag a line of up to {SpellSystem.WallLength(_control.GroupCasters())} columns for a mage to raise earth along") +
                       (_control.GroupCasters() > 1 ? $"   ({_control.GroupCasters()} mages together: {SpellSystem.WallThickness(_control.GroupCasters())} thick)" : "") +
                       (_control.OwnCasters().Count == 0 ? "   (select a mage first)"
                           : _control.ReadyCaster() == 0 ? "   (no selected mage is ready)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.IceBridge:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                return (!_control.WallStarted
                           ? $"Ice Bridge: drag from bank to bank, across water, for a mage to freeze a way over (up to {SpellSystem.IceLength} columns)" +
                             (_control.GroupCasters(Spell.IceBridge) > 1 ? $"   ({_control.GroupCasters(Spell.IceBridge)} mages together: {SpellSystem.IceWidthFor(_control.GroupCasters(Spell.IceBridge))} wide)" : "")
                           : preview.Count == 0
                               ? "Ice Bridge: both ends must be ground about level with each other, with water between"
                               : $"Ice Bridge: let go to freeze {ok} columns of ice" + (ok < preview.Count ? $" ({preview.Count - ok} have something in the way)" : "")) +
                       (_control.OwnCasters(Spell.IceBridge).Count == 0 ? "   (select a mage first)"
                           : _control.ReadyCaster(spell: Spell.IceBridge) == 0 ? "   (no selected mage is ready)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.Chasm:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                int group = _control.GroupCasters(Spell.Chasm);
                return (_control.WallStarted
                           ? $"Chasm: let go to open {ok} columns" + (ok < preview.Count ? $" ({preview.Count - ok} have a building, water or no ground to open)" : "")
                           : $"Chasm: drag a line of up to {SpellSystem.WallLength(group)} columns for a mage to open the ground along") +
                       (group > 1 ? $"   ({group} mages together: {SpellSystem.WallThickness(group)} wide)" : "") +
                       (_control.OwnCasters(Spell.Chasm).Count == 0 ? "   (select a mage first)"
                           : _control.ReadyCaster(spell: Spell.Chasm) == 0 ? "   (no selected mage is ready)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.Flood:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                int group = _control.GroupCasters(Spell.Flood);
                return (_control.WallStarted
                           ? $"Flood: let go to flood {ok} columns" + (ok < preview.Count ? $" ({preview.Count - ok} are stone, a road, a building or would run off)" : "")
                           : $"Flood: drag a line of up to {SpellSystem.WallLength(group)} columns for a marsh shaman to flood") +
                       (group > 1 ? $"   ({group} shamans together: {SpellSystem.WallThickness(group)} wide)" : "") +
                       (_control.OwnCasters(Spell.Flood).Count == 0 ? "   (select a marsh shaman first)"
                           : _control.ReadyCaster(spell: Spell.Flood) == 0 ? "   (no selected shaman is ready)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.GrowForest:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                int group = _control.GroupCasters(Spell.GrowForest);
                int square = Math.Clamp(_sim.World.TreeScale, 1, Rts.Sim.World.Trees.MaxScale);
                square *= square;
                return (_control.WallStarted
                           ? $"Grow Forest: let go to grow {ok / square} trees" + (ok < preview.Count ? $" ({(preview.Count - ok) / square} have a building, water, a unit or something in the way)" : "")
                           : $"Grow Forest: drag a line of up to {SpellSystem.WallLength(group)} columns for a mage to grow trees along") +
                       (group > 1 ? $"   ({group} mages together: {group} rows)" : "") +
                       (_control.OwnCasters(Spell.GrowForest).Count == 0 ? "   (select a mage first)"
                           : _control.ReadyCaster(spell: Spell.GrowForest) == 0 ? "   (no selected mage is ready)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.Bridge:
            {
                var preview = _control.WallPreview;
                int ok = 0;
                foreach (var c in preview)
                    if (c.Ok) ok++;
                return (!_control.WallStarted ? "Bridge: drag from bank to bank for the selected workers to bridge"
                           : preview.Count == 0 ? "Bridge: both ends must be ground, about level, with deep water or a drop between"
                           : $"Bridge: let go to lay {ok} deck columns" + (ok < preview.Count ? $" ({preview.Count - ok} have no room or goods)" : "")) +
                       (_control.OwnWorkers().Count == 0 ? "   (select workers first)" : "") +
                       "\nShift: draw another   Right click or Esc to stop   (Ctrl+right click a bridge: knock that column out)";
            }
            case PlayerControl.ToolMode.Ramp:
            {
                var preview = _control.WallPreview;
                int stone = _control.RampBlocks * EconomySystem.StonePerRamp;
                return (!_control.WallStarted ? "Ramp: drag from the foot to the face of a cliff, a hill or a wall for the selected workers and sappers to heap a ramp up to its top"
                           : _control.RampTop < 0
                               ? $"Ramp: it must lean on something 2 to {EconomySystem.MaxRampRise} levels higher, with a column of room for each level to climb (up to {EconomySystem.MaxRamp} columns)"
                               : $"Ramp: let go to heap {_control.RampBlocks} blocks of earth up to level {_control.RampTop} ({stone} stone" +
                                 (stone > _sim.Economy.Stock(PlayerControl.LocalPlayer, Good.Stone) ? ", more than you have" : "") + ")") +
                       (_control.OwnDiggers().Count == 0 ? "   (select workers or sappers first)" : "") +
                       "\nShift: draw another   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Fell:
                return (!_control.WallStarted ? "Fell tree: press on a tree, then drag the way it should fall, for the selected militia to fell it"
                           : _control.FellTree.X < 0 ? "Fell tree: there is no tree there"
                           : $"Fell tree: let go to bring it down that way ({_sim.Economy.FellCrush(PlayerControl.LocalPlayer)} damage to each unit under it)") +
                       (_control.OwnFellers().Count == 0 ? "   (select militia first)" : "") +
                       "\nShift: fell another   Right click or Esc to stop";
            case PlayerControl.ToolMode.Stampede:
            {
                var pen = _control.SelectedPen();
                int kept = pen == null ? 0 : _sim.Combat.PenCount(pen.Id);
                return (!_control.WallStarted ? "Stampede: drag the line the pen's beasts run along: they burst out, run to its start and on to its end"
                           : $"Stampede: let go to loose {kept} beast{(kept == 1 ? "" : "s")} along this line") +
                       (kept == 0 ? "   (no beasts in the pen)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.FairyPath:
            {
                var rules = _sim.Content.Combat.FairyPaths;
                return (_control.PathHere() switch
                       {
                           PathResult.Ok => "Fairy path: click to step through to this ring",
                           PathResult.NotRing => "Fairy path: not one of your finished fairy rings",
                           PathResult.NoneNear => $"Fairy path: none of them stands within {rules.Gather} columns of another of your rings",
                           PathResult.Resting => "Fairy path: the rings they stand by are resting",
                           PathResult.NoMana => $"Fairy path: needs {rules.Mana} mana a unit",
                           PathResult.NoGround => "Fairy path: nowhere to come out round this ring",
                           _ => "Fairy path: click one of your fairy rings",
                       }) +
                       $"\nUp to {rules.Carry} a ring, {rules.Mana} mana each; the ring they leave rests {rules.WaitTicks / Simulation.TicksPerSecond}s   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Undermine:
            {
                var target = _control.UndermineHere(out bool any);
                return (target != null ? $"Undermine: click to mine under this {target.Def.Name.ToLowerInvariant()}"
                           : any ? "Undermine: not this one (only an enemy's finished wall, gate or tower, with room to dig in from outside it)"
                           : "Undermine: click an enemy wall, gate or tower") +
                       $"\nThe sappers dig in from outside, prop it ({EconomySystem.PropWood} wood a prop) and fire it   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Sabotage:
            {
                var target = _control.SabotageHere(out bool any);
                return (target != null ? $"Sabotage: click to wreck the works of this {target.Def.Name.ToLowerInvariant()}"
                           : any ? "Sabotage: not this one (only an enemy's finished building, not a wall, gate, tower or bridge, nor one wrecked already)"
                           : "Sabotage: click an enemy building") +
                       $"\nIt works while no soldier of the owner's stands within {_sim.Content.Combat.Sabotage.Guard} columns   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.CutRoad:
            {
                int blocks = _control.CutHere(out bool any);
                return (blocks >= 0 ? $"Cut road: click to tear up {blocks} block{(blocks == 1 ? "" : "s")} of road here"
                           : any ? "Cut road: no road here (click a road)"
                           : "Cut road: click a road") +
                       $"\nThey work while no enemy soldier stands within {_sim.Content.Combat.CutRoads.Guard} columns   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Climb:
            {
                var route = _control.ClimbHere(out bool any);
                return (route is { } r ? $"Climb: click to climb {(r.ToY > r.FootY ? "up" : "down")} {r.Levels} levels here ({r.Levels * _sim.Content.Combat.Climb.TicksPerLevel / Simulation.TicksPerSecond}s)"
                           : any ? $"Climb: no face here (click the top of a wall, gate, tower or cliff 2 to {_sim.Content.Combat.Climb.Height} levels high, or the ground under one)"
                           : "Climb: click the top of a wall, gate, tower or cliff") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.ShadowStep:
            {
                var rules = _sim.Content.Combat.ShadowStep;
                return (_control.StepHere() switch
                       {
                           StepResult.Ok => "Shadow step: click to step through the shadows to here",
                           StepResult.TooFar => $"Shadow step: too far (at most {rules.Range} columns from the caster)",
                           StepResult.Unseen => "Shadow step: you have never seen this ground",
                           StepResult.LitThere => "Shadow step: the daylight lies there; step into shadow (under the trees, underground, in the wilds, or after dusk)",
                           StepResult.InTheLight => "Shadow step: the caster stands in the daylight; it needs shadow to step from",
                           StepResult.NoGround => "Shadow step: nowhere to stand there",
                           StepResult.NoMana => $"Shadow step: needs {rules.Mana} mana",
                           _ => "Shadow step: click a spot you have seen, out of the daylight",
                       }) +
                       $"\nThe caster takes up to {rules.Carry - 1} of the selected units within {rules.Gather} columns of it   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.GrandSpell:
            {
                var def = _sim.GrandSpells.SpellOf(PlayerControl.LocalPlayer);
                string name = def?.Name ?? "Grand spell";
                return (_control.GrandSpellHere() switch
                       {
                           GrandSpellResult.Ok => $"{name}: click to work it here",
                           GrandSpellResult.NotSeen => $"{name}: work it where you can see",
                           GrandSpellResult.TooFar => $"{name}: too far from your casters (within {GrandSpellSystem.Reach} columns)",
                           _ => $"{name}: click a spot near one of your casters",
                       }) + $"\nThe nearest caster channels it for {(def?.ChannelTicks ?? 0) / Simulation.TicksPerSecond} seconds; keep it alive   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Power:
            {
                var def = _sim.Powers.PowerOf(PlayerControl.LocalPlayer);
                string name = def?.Name ?? "Power";
                return (_control.PowerHere() switch
                       {
                           PowerResult.Ok => $"{name}: click to call it down here",
                           PowerResult.NotSeen => $"{name}: call it down where you can see",
                           _ => $"{name}: click a spot you see",
                       }) + $"\nEveryone sees it coming for {(def?.WarnTicks ?? 0) / Simulation.TicksPerSecond} seconds, {def?.Radius ?? 0} columns round   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Darkness:
            {
                var rules = _sim.Content.Combat.Darkness;
                return (_control.DarkHere() switch
                       {
                           DarkResult.Ok => "Blinding dark: click to cast a pall of darkness here",
                           DarkResult.TooFar => $"Blinding dark: too far (at most {rules.Range} columns from a ready caster)",
                           DarkResult.NoMana => $"Blinding dark: needs {rules.Mana} mana",
                           _ => "Blinding dark: click a spot near a shadow caster",
                       }) +
                       $"\nEnemies within {rules.Radius} columns of it see only {rules.Sight} columns for {rules.Ticks / Simulation.TicksPerSecond} seconds   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Slumber:
            {
                var rules = _sim.Content.Combat.Slumber;
                return (_control.SleepHere() switch
                       {
                           SleepResult.Ok => "Enchanted sleep: click to cast it here",
                           SleepResult.TooFar => $"Enchanted sleep: too far (at most {rules.Range} columns from a ready enchanter)",
                           SleepResult.NoMana => $"Enchanted sleep: needs {rules.Mana} mana",
                           _ => "Enchanted sleep: click a spot near an enchanter",
                       }) +
                       $"\nUp to {rules.Most} enemies within {rules.Radius} columns of it sleep for {rules.Ticks / Simulation.TicksPerSecond} seconds, or until hurt   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Curse:
            {
                var rules = _sim.Content.Combat.Curse;
                return (_control.CurseHere() switch
                       {
                           CurseResult.Ok => "Curse of ruin: click to curse this building",
                           CurseResult.TooFar => $"Curse of ruin: too far (at most {rules.Range} columns from a ready caster)",
                           CurseResult.NoMana => $"Curse of ruin: needs {rules.Mana} mana",
                           CurseResult.Cursed => "Curse of ruin: it is cursed already",
                           CurseResult.NotRival => "Curse of ruin: only an enemy's finished building can be cursed",
                           _ => "Curse of ruin: click an enemy building near a shadow caster",
                       }) +
                       $"\nFor {rules.Ticks / Simulation.TicksPerSecond} seconds every hit on it deals {rules.More}% more and it cannot be repaired   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Ward:
            {
                var rules = _sim.Content.Combat.Ward;
                return (_control.WardHere() switch
                       {
                           WardResult.Ok => "Rune of warding: click to carve a rune of warding here",
                           WardResult.TooFar => $"Rune of warding: too far (at most {rules.Range} columns from a ready runesmith)",
                           WardResult.NoMana => $"Rune of warding: needs {rules.Mana} mana",
                           _ => "Rune of warding: click a spot near a runesmith",
                       }) +
                       $"\nBlows on your units within {rules.Radius} columns of it deal {rules.Cut}% less for {rules.Ticks / Simulation.TicksPerSecond} seconds   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.CaveIn:
            {
                var rules = _sim.Content.Combat.CaveIn;
                return (_control.CaveInHere() switch
                       {
                           CaveInResult.Ok => "Bring down the roof: click to bring it down here",
                           CaveInResult.TooFar => $"Bring down the roof: too far (at most {rules.Range} columns from a ready sapper)",
                           CaveInResult.TooClose => $"Bring down the roof: the sapper would be under it (more than {rules.Radius} columns off)",
                           CaveInResult.NoRoof => $"Bring down the roof: no tunnel or cave roof here at the sapper's level (at most {rules.Reach} levels up)",
                           _ => "Bring down the roof: click a tunnel or cave near a sapper",
                       }) +
                       $"\nThe roof comes down {rules.Radius} columns round, crushing whoever is under it   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Gaze:
            {
                var lens = _control.SelectedLens();
                return $"Gaze: click where the crystal lens looks" +
                       (lens?.Def.Lens is { } ld ? $" ({ld.Radius} columns round it, for {ld.Ticks / Simulation.TicksPerSecond} seconds, {ld.Mana} mana)" : "") +
                       "\nRight click or Esc to stop";
            }
            case PlayerControl.ToolMode.Prospect:
                return $"Sound for ore: click where the selected foremen sound the ground (ore shows within {_sim.Economy.ProspectRadius(PlayerControl.LocalPlayer)} blocks, at any depth)" +
                       (_control.OwnProspectors().Count == 0 ? "   (select foremen first)" : "") +
                       "\nShift: sound another spot   Right click or Esc to stop";
            case PlayerControl.ToolMode.Kindle:
                return (!_sim.Fire.CanKindle ? "Set fire: nothing catches in the rain"
                           : _control.KindleTree.X < 0 ? "Set fire: click a tree for the selected units to set it alight"
                           : _sim.Conditions.Wetness > 0 ? $"Set fire: click to set this tree alight (the ground is {_sim.Conditions.Wetness}% wet: the fire spreads slower)"
                           : "Set fire: click to set this tree alight; the fire spreads through the trees round it") +
                       (_control.OwnKindlers().Count == 0 ? "   (select workers or soldiers first)" : "") +
                       "\nShift: set another alight   Right click or Esc to stop";
            case PlayerControl.ToolMode.Ladder:
            {
                int wood = _control.LadderRungs * EconomySystem.WoodPerRung;
                return (!_control.WallStarted ? "Ladder: drag from the foot to the face of a wall, a tower or a cliff for the selected workers and sappers to raise a ladder against it"
                           : _control.LadderTop < 0
                               ? $"Ladder: it must lean on something 2 to {Walk.MaxLadder} levels higher beside its foot, with nothing over the foot"
                               : $"Ladder: let go to raise {_control.LadderRungs} rungs up to level {_control.LadderTop} ({wood} wood" +
                                 (wood > _sim.Economy.Stock(PlayerControl.LocalPlayer, Good.Wood) ? ", more than you have" : "") + ")") +
                       (_control.OwnDiggers().Count == 0 ? "   (select workers or sappers first)" : "") +
                       "\nShift: place another   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Dam:
            {
                int stone = _control.DamBlocks * EconomySystem.StonePerRamp;
                return (!_control.WallStarted ? "Dam: drag from bank to bank across water or a dug channel for the selected workers and sappers to dam it"
                           : _control.DamTop < 0
                               ? $"Dam: both ends must be ground about level with each other, with water or a channel between and room over it (up to {EconomySystem.MaxDam} columns, {EconomySystem.MaxDamFill} deep)"
                               : $"Dam: let go to fill {_control.DamBlocks} blocks up to level {_control.DamTop}, with a sluice in its deepest column ({stone} stone" +
                                 (stone > _sim.Economy.Stock(PlayerControl.LocalPlayer, Good.Stone) ? ", more than you have" : "") + ")") +
                       (_control.OwnDiggers().Count == 0 ? "   (select workers or sappers first)" : "") +
                       "\nShift: draw another   Right click or Esc to stop";
            }
            case PlayerControl.ToolMode.Road:
                return _control.RoadStarted
                    ? $"Road: click where it ends ({_control.RoadPreview.Count} blocks, {_control.RoadPreview.Count * EconomySystem.StonePerRoad} stone; Shift carries on)\nRight click or Esc to stop"
                    : "Road: click where it starts\nRight click or Esc to stop";
            default:
                return KeyHints();
        }
    }

    private static string KeyOf(string id) => KeyBindings.Text(id);

    /// <summary>The key hints along the bottom with the Controls tab open, with the player's own keys.</summary>
    private static string KeyHints()
    {
        string Keys(params string[] ids) => string.Join(" ", ids.Select(KeyOf));
        string groups = KeyOf("group_1") == "1" && KeyOf("group_9") == "9" ? "1-9" : $"{KeyOf("group_1")}-{KeyOf("group_9")}";
        return "Left: select   Right: move, attack, gather, build, work, clean blood, capture, trade   Right-drag: line up   Ctrl+Right: attack-move, burn   Alt+Right: patrol, guard   " +
               $"Ctrl+{groups}: groups\n" +
               $"{KeyOf("pause")}: pause   {KeyOf("slower")}/{KeyOf("faster")}: speed   {KeyOf("slice_raise")}/{KeyOf("slice_lower")}: slice   {(PlayerControl.TerrainTool ? "T: terrain   " : "")}" +
               $"{KeyOf("tunnel")}: tunnel   {KeyOf("dig")}: dig   {KeyOf("chasm")}: chasm   {KeyOf("flood")}: flood   " +
               $"{Keys("build_house", "build_storehouse", "build_farm", "build_barracks", "build_smelter", "build_town_hall", "build_barrier_gate", "build_torch", "build_campfire")}: build   " +
               $"{Keys("build_watchtower", "build_stone_tower")}: towers   {KeyOf("plan_mode")}: plan   {KeyOf("wall")}: wall   {KeyOf("earth_wall")}: earth wall   {KeyOf("bridge")}: bridge   " +
               $"{KeyOf("ice_bridge")}: ice bridge   {KeyOf("ramp")}: ramp   {KeyOf("ladder")}: ladder   {KeyOf("dam")}: dam   {KeyOf("road")}: road   {KeyOf("train")}: train   {KeyOf("tech_tree")}: techs\n" +
               $"{KeyOf("auto")}: automatic workers and caravans ({KeyOf("auto_all")}: all)   {KeyOf("repeat")}: repeat training ({KeyOf("rebuild")}: rebuild)   {KeyOf("stance")}: stance   " +
               $"{KeyOf("shield_wall")}: shield wall   {KeyOf("beat_charge")}: beat the charge   {KeyOf("ring_bell")}: watch bell   {KeyOf("forced_march")}: forced march   " +
               $"{KeyOf("smoke")}: smoke bomb   {KeyOf("caltrops")}: caltrops   {KeyOf("dig_in")}: dig in   {KeyOf("shadow_step")}: shadow step   {KeyOf("darkness")}: blinding dark   {KeyOf("curse")}: curse   " +
               $"{KeyOf("slumber")}: enchanted sleep   {KeyOf("sabotage")}: sabotage   {KeyOf("cut_road")}: cut road   {KeyOf("climb")}: climb   {KeyOf("fell")}: fell tree   " +
               $"{KeyOf("prospect")}: sound for ore   {KeyOf("grow_forest")}: grow forest";
    }

    public static string CostText(GoodAmount[] cost)
    {
        var text = new StringBuilder();
        foreach (var c in cost)
        {
            if (text.Length > 0) text.Append(", ");
            text.Append(c.Amount).Append(' ').Append(Goods.Name(c.Good).ToLowerInvariant());
        }
        return text.Length > 0 ? text.ToString() : "free";
    }

    /// <summary>A cost as text, with the clan honour it also costs (none for 0).</summary>
    public static string CostText(GoodAmount[] cost, int honour) =>
        honour <= 0 ? CostText(cost) : cost.Length == 0 ? $"{honour} honour" : $"{CostText(cost)}, {honour} honour";

    /// <summary>What a siege tower is doing: its bridge down onto a wall, being let down, or what it needs.</summary>
    private string TowerState(int i)
    {
        var u = _sim.Units;
        if (_sim.Economy.TowerLadder(u.Id[i]) is { } bridge) return $"    bridge down onto the top, {bridge.Rungs} blocks up: soldiers climb through it";
        int deploying = _sim.Economy.TowerDeploying(u.Id[i]);
        if (deploying > 0)
            return $"    letting its bridge down ({(EconomySystem.TowerDeployTicks - deploying + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
        return u.Order[i] != UnitOrder.Idle ? "    rolling: stop it beside a wall 2 to 10 blocks high" : "    stand it beside a wall or cliff 2 to 10 blocks high";
    }

    private string DescribeSelection()
    {
        if (_sim.Buildings.Get(_control.SelectedBuilding) is { } building) return DescribeBuilding(building);
        if (_sim.Cities.Get(_control.SelectedCity) is { } town) return DescribeCity(town);
        var sel = _control.Selected;
        if (sel.Count == 0) return "";
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        if (sel.Count == 1)
        {
            int i = u.IndexOf(sel[0]);
            var def = defs[u.Def[i]];
            string load = u.CarryAmount[i] > 0 ? $"    carrying {u.CarryAmount[i]} {Goods.Name(u.Carry[i]).ToLowerInvariant()}" : "";
            string morale = def.CanAttack && u.Rout[i] == 0 ? $"    morale {u.Morale[i]}" : "";
            string rule = def.Role == UnitRole.Worker
                ? (u.Auto[i] ? (u.Held[i] ? "    automatic, waiting for orders" : "    automatic") : "")
                : def.IsTrader
                ? (u.Auto[i] ? (u.Held[i] ? "    automatic, waiting for orders" : KeyBindings.Keys("    automatic: picks its own trade route (J)")) : "")
                : u.ShieldWall[i] ? "    in a shield wall"
                : _sim.Combat.IsDrumming(i) ? (u.DrumLeft[i] > 0 ? "    beating the charge" : "    drumming the rally")
                : u.Penned[i] != 0 ? "    kept in the beast pen"
                : u.RunStage[i] != 0 ? "    stampeding"
                : u.PenFor[i] != 0 ? "    going into the beast pen"
                : u.Tired[i] > 0 ? $"    tired after the stampede ({(u.Tired[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"
                : u.Petrified[i] > 0 ? (_sim.Combat.FreedShare(i) > 0
                    ? $"    turned to stone: being chipped free ({_sim.Combat.FreedShare(i) / 10}%), crumbles in {(u.Petrified[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
                    : $"    turned to stone by a basilisk: crumbles in {(u.Petrified[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s unless a friend chips it free or the basilisk dies")
                : def.Gaze != null && _sim.Combat.GazeWarning(i) ? "    fixing its stare: get out of its eyes!"
                : def.Gaze != null && _sim.Combat.Staring(i) ? "    staring: whoever is in its eyes turns to stone"
                : u.Webbed[i] > 0 ? $"    caught in a web ({(u.Webbed[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"
                : _sim.Combat.Works.Count > 0 && _sim.Combat.Digging(u.Id[i]) is var dw and >= 0
                    ? $"    digging in: {WorkName(_sim.Combat.Works[dw].Kind)} {_sim.Combat.Works[dw].Progress / 10}%"
                : _sim.Combat.CoverOf(i) is { } cover ? (cover == FieldWorkKind.Trench ? "    in a trench" : "    behind a barricade")
                : _sim.Combat.InFieldCamp(i) ? "    resting in camp"
                : _sim.Armies.Of(u.Id[i]) is { } rested && rested.Resting(u.Id[i]) is not RestKind.None and var rest
                    ? rest switch { RestKind.Healer => "    swapped out of the line: resting by a healer", RestKind.Hospital => "    swapped out of the line: resting at the field hospital", _ => "    swapped out of the line: catching its breath" }
                : _sim.Combat.Spiked(i) ? "    on caltrops: cut and limping"
                : u.Hobbled[i] > 0 ? $"    hobbled ({(u.Hobbled[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"
                : _sim.Monsters.IsHexed(i) ? $"    hexed by a witch coven, {u.HexCut[i]}% weaker and slower ({(u.HexUntil[i] - _sim.Tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"
                : u.Bewitched[i] > 0 ? $"    bewitched by the Wild Hunt, {u.BewitchCut[i]}% weaker ({(u.Bewitched[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"
                : _sim.Combat.Charging(i) ? "    charging: its next blow gores"
                : def.SiegeTower ? TowerState(i)
                : def.CanAttack ? $"    {StanceName(u.Stance[i])}" : "";
            string heals = _sim.Economy.YardFor(i) is { } yard ? $" (being mended at the {yard.Def.Name.ToLowerInvariant()})"
                : !_sim.Combat.Healing(i, out bool home) ? "" : !home ? " (healing)"
                : _sim.Cities.HealingTown(u.Owner[i], u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) is { } camp
                    ? $" (healing fast, at {camp.Def.Name.ToLowerInvariant()})"
                : _sim.Combat.InCamp(i) ? " (healing fast, with the camp followers)" : " (healing fast, at home)";
            if (_sim.Combat.Bears(PlayerControl.LocalPlayer, i)) heals += " (marked by your grudge)";
            if (u.Morale[i] <= CombatSystem.BreakMorale && u.Rout[i] == 0 && _sim.Combat.HoldsFirm(i)) heals += " (shaken, holding firm by their kin)";
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Combat.Lurking(i)) heals += _sim.Combat.HidingInWoods(i) ? " (hidden in the woods)" : _sim.Combat.Hiding(i) ? " (hidden)" : " (hidden in the water)";
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Evolution.Mentored(i)) heals += " (learning from a veteran)";
            if (_sim.Combat.TakenRoot(i)) heals += " (rooted)"; // a treant standing its ground heals even in a fight
            if (_sim.Combat.InSmoke(i)) heals += " (in smoke)";
            if (_sim.Combat.Blinded(i)) heals += " (blinded by the dark)";
            if (_sim.Monsters.IsWild(i) && _sim.Monsters.Lairs.FirstOrDefault(l => l.Elder && l.Pack.Contains(u.Id[i])) is { } elder)
                heals += elder.Monster.Lair!.Reward.Length > 0 ? " (of an elder lair of the frontier: a bigger pack, double the reward)" : " (of an elder lair of the frontier: a bigger pack)"; // MonsterSystem.Frontier.cs
            if (u.Asleep[i] > 0 && _sim.Monsters.IsWild(i) && _sim.Monsters.Lairs.FirstOrDefault(l => l.Sleeping && l.Pack.Contains(u.Id[i])) is { } den)
                heals += den.Monster.Lair!.Barrow != null ? " (lying still in its barrow till nightfall)" : " (asleep in its den till nightfall)"; // the werewolves (MonsterSystem.Night.cs), barrow wights (MonsterSystem.Barrows.cs)
            if (_sim.Monsters.WalkingDead(i)) heals += " (walking on a town in the dark)";
            heals += WildsText(i); // the living wilds (MonsterSystem.Wilds.cs)
            // Necromancers and the dead they raise (MonsterSystem.Necromancers.cs).
            if (_sim.Monsters.NecromancerLair(i) is { } necro)
                heals += necro.Necro switch
                {
                    Rts.Sim.Units.NecroState.Going => " (walking to an old battlefield to raise its dead)",
                    Rts.Sim.Units.NecroState.Raising => $" (raising the dead, {Math.Clamp(100 - (int)((necro.RaiseTick - _sim.Tick) * 100 / Math.Max(1, necro.Monster.Lair!.Necro!.CastTicks)), 0, 100)}%)",
                    Rts.Sim.Units.NecroState.Returning => " (going back to his grave-stones)",
                    _ => $" ({necro.Risen.Count} of the dead at his call)",
                };
            else if (_sim.Monsters.RaisedDead(i, out bool marching))
                heals += marching ? " (marching on a town)" : " (guarding the necromancer)";
            // A witch coven's witches (MonsterSystem.Covens.cs).
            if (_sim.Monsters.CovenOf(i) is { } coven)
                heals += coven.Coven == Rts.Sim.Units.CovenState.Brewing
                    ? $" (brewing a curse on {(coven.HexArmy ? "an army" : "a town")}, {Math.Clamp(100 - (int)((coven.CovenTick - _sim.Tick) * 100 / Math.Max(1, coven.Monster.Lair!.Coven!.CastTicks)), 0, 100)}%: hurt them to break it)"
                    : coven.CurseUntil > _sim.Tick ? " (her coven's curse lies on a town: kill all three to lift it)" : " (tending the cauldron)";
            if (_sim.Monsters.LyingInWait(i)) heals += " (lying in wait by the road)"; // bandits (MonsterSystem.Bandits.cs)
            else if (_sim.Armies.Hidden(i)) heals += " (lying in ambush, hidden)"; // an army's ambush (ArmySystem.Ambush.cs)
            else if (_sim.Armies.HoldsFire(i)) heals += " (lying in ambush, in plain sight)";
            else if (_sim.Monsters.IsWild(i) && _sim.Monsters.Lairs.FirstOrDefault(l => l.Monster.Lair!.Waylay != null && l.Raiders.Contains(u.Id[i])) is { } hideout)
                heals += hideout.Loads.Any(ld => ld.Id == u.Id[i]) ? " (running for the hideout with stolen goods)"
                    : hideout.Waylay switch
                    {
                        Rts.Sim.Units.WaylayState.Going => " (slipping off to lie in wait by a road)",
                        Rts.Sim.Units.WaylayState.Robbing => " (robbing a caravan)",
                        _ => " (making for the hideout)",
                    };
            if (_sim.Monsters.IsWild(i) && _sim.Monsters.Lairs.FirstOrDefault(l => l.Monster.Lair!.Barrow is { } b && l.Rite > 0 && l.Pack.Contains(u.Id[i])) is { } rite)
                heals += $" (its barrow being consecrated, {rite.Rite * 100 / rite.Monster.Lair!.Barrow!.RiteTicks}%)";
            if (_sim.Monsters.KrakenOf(i) is { } kraken) // the kraken (MonsterSystem.Kraken.cs)
                heals += kraken.State switch
                {
                    Rts.Sim.Units.KrakenState.Rising => " (its arms rising round its prey)",
                    Rts.Sim.Units.KrakenState.Gripping => $" (crushing a boat in its arms: deal it {kraken.Lair.Monster.Lair!.Kraken!.Break} to beat it off, +{kraken.Lair.Monster.Lair!.Kraken!.OpenPercent}% from every hit)",
                    Rts.Sim.Units.KrakenState.Thrashing => $" (thrashing at the surface: +{kraken.Lair.Monster.Lair!.Kraken!.OpenPercent}% from every hit)",
                    Rts.Sim.Units.KrakenState.Hunting => " (hunting under the water, out of reach)",
                    Rts.Sim.Units.KrakenState.Diving => " (diving back to its deep)",
                    _ => " (deep under the water, out of reach)",
                };
            if (_sim.Monsters.WarlordLair(i) is { } warCamp) heals += WarlordText(warCamp, i); // the warlord (MonsterSystem.Warlord.cs)
            if (_sim.Nemeses.At(i) is { } nemesis) heals += NemesisPanelText(nemesis); // a nemesis (NemesisSystem.cs)
            if (_sim.Monsters.IsWild(i) && _sim.Monsters.Lairs.FirstOrDefault(l => l.Monster.Lair!.Rampage != null && l.Pack.Contains(u.Id[i])) is { } boss)
                heals += boss.Monster.Dragon != null && _sim.Combat.Grounded(i) // the dragon (CombatSystem.Dragon.cs)
                    ? $" (brought down, {(_sim.Combat.GroundedLeft(i) + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s: strike now)"
                    : boss.Monster.Dragon != null && boss.Sleeping ? " (asleep on its hoard)"
                    : (boss.Monster.Dragon != null && _sim.Combat.GroundingPercent(i) > 0 ? $" ({_sim.Combat.GroundingPercent(i)}% of the way to being brought down)" : "")
                    + boss.Rampage switch // a roaming boss (MonsterSystem.Rampage.cs)
                {
                    Rts.Sim.Units.RampageState.Asleep => " (asleep in its lair)",
                    Rts.Sim.Units.RampageState.Marching => " (on the march to smash a town)",
                    Rts.Sim.Units.RampageState.Ravaging => " (smashing a town)",
                    Rts.Sim.Units.RampageState.Returning => " (going home to its lair)",
                    _ => " (resting in its lair)",
                };
            else if (u.Asleep[i] > 0) heals += $" (asleep under a fey spell, {(u.Asleep[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"; // the Fey's Enchanted sleep
            if (_sim.Combat.Warded(i)) heals += " (warded by a rune)";
            if (_sim.Combat.Chilled(i)) heals += " (sluggish in the cold)"; // the cold-blooded at night and in the hills
            else if (_sim.Combat.KeptWarm(i)) heals += " (warmed by basking stones)";
            if (!_sim.Combat.InWater(i) && _sim.Combat.MireOf(i) > 0 && !_sim.Combat.Chilled(i)) heals += " (in the swamp king's mire)"; // healing as if in the water
            if (_sim.Combat.Greening(i)) heals += " (the wood answers her: trees spring up round her)"; // the Elves' Wildwood queen standing still
            if (u.Staggered[i] > 0) heals += " (staggered by a hammer blow)"; // the Dwarves' Staggering blows
            if (u.Reeling[i] > 0) heals += " (reeling, wide open to a finisher)"; // combo moves (CombatSystem.Combos.cs)
            if (u.Covering[i] != 0) heals += " (standing cover for an archer)";
            if (_sim.Combat.StandsToCharge(i)) heals += " (standing to take a charge on its spear)";
            if (u.Stoning[i] > 0 && u.Petrified[i] == 0) heals += $" (turning to stone, {_sim.Combat.StoneOf(i) / 10}%: out of the basilisk's eyes and it wears off)"; // CombatSystem.Gaze.cs
            if (u.Frozen[i] > 0) heals += " (frozen fast in the ice: a heavy blow shatters it)"; // elemental combos (CombatSystem.Elements.cs)
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Combat.IsBraced(i)) heals += " (braced)"; // the Dwarves' Braced crossbows
            if (_sim.Combat.IsGiantTo(PlayerControl.LocalPlayer, i)) heals += $" (a giant to your axes, +{_sim.Economy.GiantSlayer(PlayerControl.LocalPlayer)?.Percent}% from your hits)"; // the Dwarves' Giant-slayers
            if (u.Entangled[i] > 0) heals += " (held by grasping roots)"; // the Elves' Grasping roots
            if (u.Glowing[i] > 0) heals += $" (outlined in faerie fire, {(u.Glowing[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"; // the Fey's Faerie fire
            if (_sim.Combat.IsNumbed(i)) heals += $" (numbed by venom, {u.NumbPace[i]}% pace)"; // the Reptilians' Numbing venom
            if (u.Dashing[i] > 0) heals += " (shed its tail, darting off)"; // the Reptilians' Shed tail
            else if (u.TailWait[i] > 0) heals += $" (tail growing back, {(u.TailWait[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            if (u.Corroded[i] > 0) heals += $" (eaten by acid, {u.CorrodeMore[i]}% more from every hit, {(u.Corroded[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"; // the Deepfolk's Corrosive spit
            if (_sim.Combat.MoonlightOf(i) is > 0 and int moon) heals += u.Hp[i] < _sim.MaxHpOf(i) ? $" (healing under the moon, {moon}% a second)" : " (moonlit)"; // the Fey's Moonlit revels
            if (u.Marching[i] > 0) heals += $" (on a forced march, +{_sim.Combat.MarchOf(i)}%, {(u.Marching[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)"; // the Settlers' Forced march
            else if (u.Winded[i] > 0) heals += $" (winded, {(u.Winded[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            if (_sim.Combat.Brand(i)) heals += $" (carrying a firebrand, {(_sim.Combat.BrandFor(i) + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s: its blows sear)"; // CombatSystem.Searing.cs
            if (_sim.Combat.Seared(i)) heals += $" (seared: its wounds do not close for {(_sim.Combat.SearedFor(i) + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            else if (_sim.Content.Units[u.Def[i]].SearTicks > 0 && u.Hp[i] < _sim.MaxHpOf(i)) heals += " (its wounds close unless it is burned)";
            if (_sim.Combat.HearthOf(i) is > 0 and int hearth) heals += $" (fighting for hearth and home, -{hearth}% from hits)"; // the Settlers' Hearth and home
            if (_sim.Combat.BarkskinOf(i) is > 0 and int bark) heals += $" (barkskin, -{bark}% from hits)"; // the Elves' Barkskin
            if (_sim.Combat.Starlit(i)) heals += " (starsight)"; // the Elves' Starsight
            if (u.Order[i] != UnitOrder.Idle && _sim.Combat.StrideOf(i) is > 0 and int stride) heals += $" (striding through the woods, +{stride}%)"; // the Elves' Woodland stride
            if (_sim.Combat.ThickHidesOf(i) > 0) heals += " (thick hide)"; // the Orcs' Thick hides
            if (u.Order[i] != UnitOrder.Idle && _sim.Combat.Swimming(i)) heals += " (swimming)"; // the Reptilians' Swift swimmers
            if (_sim.Combat.LowWaterOf(i) is > 0 and int low) heals += $" (low in the water, -{low}% from shots)"; // the Reptilians' Low in the water
            if (_sim.Combat.SunWarmedOf(i) is > 0 and int sun) heals += $" (warmed by the sun, +{sun}%)"; // the Reptilians' Sun-warmed blood
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Combat.TunnelFightOf(i) is > 0 and int tunnel) heals += $" (fighting in the tunnels, +{tunnel}%)"; // the Dwarves' Tunnel fighters
            if (_sim.Combat.DanceOf(i) is > 0 and int dance) heals += $" (caught in a fairy ring's dance, {dance}% pace)"; // the Fey's Ring dance
            if (_sim.Combat.LickOf(i) is > 0 and int lick && u.Hp[i] < _sim.MaxHpOf(i)) heals += $" (licking its wounds, {lick}% a second)"; // Clan Kage's Lick their wounds
            if (_sim.Combat.HordeOf(i) is > 0 and int horde) heals += $" (in the horde, +{horde}%)"; // the Orcs' The horde
            if (_sim.Combat.CombinedArmsOf(i) is > 0 and int arms) heals += $" (combined arms, +{arms}%)"; // the Settlers' Combined arms
            if (_sim.Combat.VengeanceOf(i) is > 0 and int vengeance) heals += $" (avenging the fallen, +{vengeance}%)"; // the Dwarves' Avenge the fallen
            if (_sim.Combat.LoneBladeOf(i) is > 0 and int lone) heals += $" (a lone blade, +{lone}%)"; // Clan Kage's Lone blade
            if (_sim.Combat.ShadowDanceOf(i) is > 0 and int shadowDance) heals += $" (dancing in the shadows, {shadowDance}% of hits miss)"; // Clan Kage's Shadow dance
            if (u.Order[i] != UnitOrder.Idle && _sim.Combat.NightRunOf(i) is > 0 and int night) heals += $" (running in the dark, +{night}%)"; // Clan Kage's Night runners
            if (u.Owner[i] != PlayerControl.LocalPlayer && _sim.Combat.Scents(PlayerControl.LocalPlayer, i)) heals += " (blood in the water: scented)"; // the Reptilians' Blood in the water
            if (_sim.Combat.CanRoll(i)) heals += $" (death roll, +{_sim.Economy.DeathRollPercent(_sim.Units.Owner[i])}% in the water)"; // the Reptilians' Death roll
            if (_sim.Combat.RageOf(i) is > 0 and int rage) heals += $" (in a blood rage, +{rage}%)"; // the Orcs' Blood rage
            if (u.Order[i] != UnitOrder.Idle && _sim.Combat.TrailOf(i) is > 0 and int trail) heals += $" (following the hive's scent, +{trail}%)"; // the Deepfolk's Pheromone trails
            if (_sim.Combat.FrenzyOf(i) is > 0 and int frenzy) heals += $" (in a swarm frenzy, +{frenzy}%)"; // the Deepfolk's Swarm frenzy
            // Only its own side knows an illusion for what it is.
            if (u.Owner[i] == PlayerControl.LocalPlayer && u.Illusion[i] > 0)
                heals += $" (an illusion, fades in {(u.Illusion[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            if (u.Poisoned[i] > 0) heals += $" (poisoned, {(u.Poisoned[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            if (u.Plagued[i] > 0) heals += $" (sick with the plague, {(u.Plagued[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
            else if (_sim.Combat.PlagueImmune(i)) heals += " (over the plague)";
            if (_sim.Combat.InBurningOil(i)) heals += " (burning in boiling oil)";
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Combat.CanPourOil(i))
            {
                long oilAt = _sim.Combat.OilReadyAt(i);
                heals += oilAt > 0 ? $" (heating oil, {(oilAt - _sim.Tick + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)" : " (boiling oil ready)";
            }
            int hurt = _sim.Hazards.DamageAt(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt());
            if (hurt > 0) heals += _sim.World.Get(u.X[i].FloorToInt(), u.Y[i] + 1, u.Z[i].FloorToInt()) == BlockType.Water ? " (drowning)"
                : _sim.Fire.HeatAt(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) > 0 ? " (burning in the fire)"
                : hurt >= Rts.Sim.World.HazardSystem.LavaDamage ? " (scorched by lava)"
                : _sim.World.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt()) == BlockType.Quicksand ? " (caught in quicksand)" : " (poisoned by the bog)";
            string staff = _sim.DuskTree.HasStaff(i) ? " with the Dusk Staff" : "";
            var borne = _sim.RelicsOf(i);
            for (int r = 0; r < borne.Count; r++)
                staff += (r == 0 ? " with the " : r == borne.Count - 1 ? " and the " : ", the ") + borne[r].Name;
            int tend = _sim.DuskTree.TendProgress(u.Id[i]);
            int talking = _sim.Bands.Talking(u.Id[i]);
            if (talking >= 0)
                heals += $" (talking to the band, {_sim.Bands.Progress(u.Owner[i], talking) * 100 / BandSystem.TalkTicks}%)";
            int searching = _sim.Ruins.Searching(u.Id[i]);
            if (searching >= 0)
                heals += $" (searching the ruin, {_sim.Ruins.Progress(u.Owner[i], searching) * 100 / RuinSystem.SearchTicks}%)";
            if (tend > 0)
                heals += _sim.DuskTree.Razing(u.Id[i])
                    ? $" (hacking at the dusk tree, {_sim.DuskTree.RazeWork * 100 / DuskTreeSystem.RazeTicks}%)"
                    : $" (healing the dusk tree, {tend * 100 / DuskTreeSystem.TendTicks}%)";
            // A skinchanger in disguise (MonsterSystem.Skinchangers.cs) shows as the worker it poses as, whole and unhurt.
            if (u.Guise[i] != 0 && _sim.Content.Units.FirstOrDefault(d => d.Id == "worker") is { } seen)
                return $"{seen.Name}   ({PlayerName(u.Guise[i] - 1)})   {_sim.Content.Combat.Job(seen.Role)}\n" +
                       $"HP {seen.MaxHp} / {seen.MaxHp}    {(u.Order[i] == UnitOrder.Move ? "walking" : "standing about")}    height {u.Y[i]}";
            return $"{def.Name}{staff}   ({PlayerName(u.Owner[i])})   {_sim.Content.Combat.Job(def.Role)}\n" +
                   $"HP {u.Hp[i]} / {_sim.MaxHpOf(i)}{heals}    {Activity(u, i)}{load}{morale}{rule}    height {u.Y[i]}" +
                   DescribeRank(i) + DescribeHero(i) + DescribeExperience(u, i);
        }
        var counts = new int[defs.Count];
        int moving = 0, working = 0, fighting = 0, routing = 0, automatic = 0, ready = 0, beaten = 0, healing = 0, patrolling = 0, guarding = 0, walled = 0, exploring = 0, rounds = 0, queued = 0, prisoners = 0;
        var stances = new int[3];
        foreach (int id in sel)
        {
            int i = u.IndexOf(id);
            counts[u.Def[i]]++;
            var def = defs[u.Def[i]];
            if (u.Auto[i]) automatic++;
            if (u.Owner[i] == PlayerControl.LocalPlayer && _sim.Evolution.CanEvolve(i)) ready++;
            if (def.CanAttack && def.Role != UnitRole.Worker && (int)u.Stance[i] < stances.Length) stances[(int)u.Stance[i]]++;
            if (_sim.Combat.Healing(i, out _)) healing++;
            if (u.Combat[i] == CombatOrder.Patrol) patrolling++;
            if (u.Combat[i] == CombatOrder.Guard) guarding++;
            if (u.Combat[i] == CombatOrder.Explore) exploring++;
            if (u.Combat[i] == CombatOrder.PatrolArea) rounds++;
            if (u.ShieldWall[i]) walled++;
            if (_sim.Queues.Of(id).Count > 0) queued++;
            if (u.Subdued[i] && _sim.Prisoners.Of(id) != null) prisoners++;
            else if (u.Subdued[i]) beaten++;
            else if (u.Rout[i] > 0) routing++;
            else if (u.Job[i] != UnitJob.None) working++;
            else if (u.Target[i] != 0 || u.TargetBuilding[i] != 0) fighting++;
            else if (u.Order[i] == UnitOrder.Move) moving++;
        }
        var parts = new List<string> { $"{moving} moving" };
        if (working > 0) parts.Add($"{working} at work");
        if (fighting > 0) parts.Add($"{fighting} fighting");
        if (patrolling > 0) parts.Add($"{patrolling} patrolling");
        if (guarding > 0) parts.Add($"{guarding} guarding");
        if (exploring > 0) parts.Add($"{exploring} exploring");
        if (rounds > 0) parts.Add($"{rounds} patrolling an area");
        if (walled > 0) parts.Add($"{walled} in a shield wall");
        if (queued > 0) parts.Add($"{queued} with orders queued (Shift+right click)");
        if (routing > 0) parts.Add($"{routing} running away");
        if (healing > 0) parts.Add($"{healing} healing");
        if (automatic > 0) parts.Add($"{automatic} automatic");
        if (ready > 0) parts.Add($"{ready} can evolve");
        int[] ranks = new int[CombatSystem.MaxRank + 1];
        foreach (int id in sel)
            if (u.IndexOf(id) is int k and >= 0) ranks[_sim.Combat.RankOf(k)]++;
        for (int r = CombatSystem.MaxRank; r >= 1; r--)
            if (ranks[r] > 0) parts.Add($"{ranks[r]} {(ranks[r] > 1 ? Plural(CombatSystem.RankNames[r]) : CombatSystem.RankNames[r]).ToLowerInvariant()}");
        if (beaten > 0) parts.Add($"{beaten} beaten, waiting for you");
        if (prisoners > 0) parts.Add($"{prisoners} prisoners");
        if (stances[(int)UnitStance.Hold] > 0) parts.Add($"{stances[(int)UnitStance.Hold]} holding");
        if (stances[(int)UnitStance.Retreat] > 0) parts.Add($"{stances[(int)UnitStance.Retreat]} retreat when hurt");
        string busy = string.Join(", ", parts);
        var text = new StringBuilder($"{sel.Count} units selected   ({busy})\n");
        int shown = 0;
        for (int d = 0; d < defs.Count; d++)
        {
            if (counts[d] == 0) continue;
            if (shown++ > 0) text.Append("   ");
            text.Append(counts[d]).Append(' ').Append(counts[d] > 1 ? Plural(defs[d].Name) : defs[d].Name);
        }
        return text.ToString();
    }

    /// <summary>
    /// For a soldier that has fought: its veteran rank, what the rank gives and its valour toward the next (CombatSystem.Veterancy.cs).
    /// </summary>
    private string DescribeRank(int i)
    {
        var combat = _sim.Combat;
        if (!combat.Soldier(i)) return "";
        int rank = combat.RankOf(i), next = combat.NextRankValor(i), valor = _sim.Units.Valor[i];
        if (valor == 0) return ""; // a fresh recruit: nothing to say yet, and the panel keeps its size
        var text = new StringBuilder("\n").Append(RankBadge(rank)).Append(CombatSystem.RankNames[rank]);
        if (rank > 0) text.Append($": strikes {rank * CombatSystem.RankAttack}% harder, takes {rank * CombatSystem.RankGuard}% less");
        text.Append($"    valour {valor}");
        if (next > 0) text.Append($" / {next} for {CombatSystem.RankNames[rank + 1]}");
        return text.ToString();
    }

    /// <summary>The chevrons for a rank, as text: none for a recruit.</summary>
    public static string RankBadge(int rank) => rank <= 0 ? "" : new string('^', rank) + " ";

    /// <summary>
    /// For a unit whose player's units earn experience: its level and experience (and what the next level
    /// needs), and whether it can evolve now.
    /// </summary>
    private string DescribeExperience(UnitStore u, int i)
    {
        var evolution = _sim.Evolution;
        if (evolution.Rules(u.Owner[i]) == null) return "";
        int next = evolution.NextLevelXp(i);
        var text = new StringBuilder($"\nLevel {evolution.Level(i)}    experience {u.Xp[i]}");
        if (next > 0) text.Append($" / {next}");
        if (evolution.CanEvolve(i))
            text.Append(u.Owner[i] == PlayerControl.LocalPlayer ? "    ready to evolve: pick a form below" : "    ready to evolve");
        return text.ToString();
    }

    /// <summary>A town's speciality (EconomySystem.Specialities.cs): on a hall what it is and how far along; on a building the bonus it gets.</summary>
    private void AppendSpeciality(StringBuilder text, Building b)
    {
        if (b.Def.Kind == BuildingKind.TownHall && b.Active)
        {
            var spec = b.Speciality;
            if (spec != Speciality.None)
            {
                int work = EconomySystem.SpecialityWork(b, spec);
                text.Append($"{SpecialityLook.Title(spec, b.SpecialityRank)}: {SpecialityLook.Effect(spec, b.SpecialityRank)}");
                if (b.SpecialityRank < 2) text.Append($" ({work} of {EconomySystem.RankTwoWork} seconds to renown)");
                text.Append($"\nEach building of it lost to raiders costs it {EconomySystem.LostPercent}% of its work\n");
            }
            else if (b.Owner == PlayerControl.LocalPlayer)
            {
                var (lead, seconds) = EconomySystem.LeadingWork(b);
                var aim = b.Governor != GovernorFocus.None ? _sim.Automation.SpecialityAim(b) : lead;
                text.Append(seconds > 0
                    ? $"No speciality yet: {seconds} of {EconomySystem.RankOneWork} seconds of {SpecialityLook.Work(lead)} for a {SpecialityLook.Name(lead).ToLowerInvariant()}"
                    : "No speciality yet: a town grows good at what it does");
                if (aim != Speciality.None && b.Governor != GovernorFocus.None) text.Append($"; the governor grows it toward a {SpecialityLook.Name(aim).ToLowerInvariant()}");
                text.Append('\n');
            }
            return;
        }
        if (b.TownBonus > 0 && _sim.Buildings.Get(b.TownHall) is { } hall)
            text.Append($"In a {SpecialityLook.Name(hall.Speciality).ToLowerInvariant()}: {(b.Def.Kind == BuildingKind.Market ? $"sells for {b.TownBonus}% more gold" : $"works {b.TownBonus}% faster")}\n");
    }

    /// <summary>
    /// What of a house has given way while it stands (see <c>CombatSystem.Frames.cs</c>): "Its roof has fallen in",
    /// "A wall is breached", "2 walls are breached", or both; null while it has lost neither.
    /// </summary>
    public static string? GaveWayText(Building b)
    {
        if (b.State != BuildingState.Active || b.Lost == 0 || b.Shape.Frame is not { } frame) return null;
        int breached = frame.Breached(b);
        bool roof = frame.RoofDown(b);
        if (breached == 0 && !roof) return null;
        string walls = breached == 1 ? "a wall is breached" : $"{breached} walls are breached";
        return !roof ? char.ToUpperInvariant(walls[0]) + walls[1..] : breached == 0 ? "Its roof has fallen in" : $"Its roof has fallen in and {walls}";
    }

    private string DescribeBuilding(Building b)
    {
        var u = _sim.Units;
        var text = new StringBuilder($"{b.Def.Name}   ({PlayerName(b.Owner)})");
        if (b.MaxHealth > 0) text.Append($"   health {b.Health} / {b.MaxHealth}");
        text.Append('\n');
        AppendSpeciality(text, b);
        if (GaveWayText(b) is { } gave) text.Append(gave).Append('\n');
        if (b.Owner == PlayerControl.LocalPlayer && _sim.Economy.Repairable(b))
        {
            int repairers = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Job[i] == UnitJob.Repair && u.JobTarget[i] == b.Id) repairers++;
            text.Append(repairers > 0
                ? $"Being repaired by {repairers} worker{(repairers == 1 ? "" : "s")}{(_sim.Economy.UnderFire(b) ? ", slowly under fire" : "")}\n"
                : "Damaged: right click it with workers to repair it\n");
        }
        if (b.Owner == PlayerControl.LocalPlayer && _sim.Vision.Concealed(b) && !b.Planned)
        {
            // Clan Kage's hidden village (VisionSystem.Villages.cs).
            int found = _sim.Vision.FoundBy(b), reach = _sim.Vision.HiddenReach(b);
            text.Append(found == 0
                ? $"Hidden: rivals see it only from within {reach} columns\n"
                : $"Hidden, but found by {found} rival{(found == 1 ? "" : "s")}\n");
        }
        if (b.Owner == PlayerControl.LocalPlayer && b.Salvaging)
        {
            int takers = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Job[i] == UnitJob.Salvage && u.JobTarget[i] == b.Id) takers++;
            text.Append(takers > 0
                ? $"Being taken down by {takers} worker{(takers == 1 ? "" : "s")}: {EconomySystem.SalvagePercent(b)}%\n"
                : $"Marked to take down ({EconomySystem.SalvagePercent(b)}%): right click it with workers\n");
        }
        if (b.Planned)
        {
            var result = _sim.Economy.CanStart(b);
            text.Append(result switch
            {
                PlaceResult.Ok => "Planned: ready to build. Right click it to start",
                PlaceResult.CannotAfford => $"Planned: waiting for goods ({CostText(b.Def.Cost)})",
                PlaceResult.Locked => $"Planned: {Needs(b.Def.Requires, b.Def.Faction)}",
                _ => "Planned: something is in the way now",
            });
            if (b.Blueprint != 0 && _sim.Economy.BlueprintOf(b.Blueprint) is { } order)
                text.Append($"\nPart of the blueprint {order.Name}: started in its turn, {b.BlueprintStep + 1} in its building order");
        }
        else if (b.State == BuildingState.Site)
        {
            int builders = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Job[i] == UnitJob.Build && u.JobTarget[i] == b.Id) builders++;
            text.Append($"Being built: {100L * b.Work / b.Def.BuildTicks}%   {builders} builder{(builders == 1 ? "" : "s")}");
            if (builders == 0) text.Append(" (right click it with workers)");
            if (b.HasDue)
            {
                // Far from storage: goods still to be carried out to it (by its builders, or pack ponies).
                var due = new List<string>();
                foreach (var g in Goods.All)
                    if (b.Due[(int)g] > 0) due.Add($"{b.Due[(int)g]} {Goods.Name(g).ToLowerInvariant()}");
                text.Append($"\nFar from storage, still to be carried out: {string.Join(", ", due)}");
            }
        }
        else
        {
            var parts = new List<string>();
            int housing = _sim.Economy.HousingOf(b);
            if (housing > 0) parts.Add($"Houses {housing}");
            if (b.Def.WorkerSlots > 0)
            {
                var job = EconomySystem.JobAt(b.Def);
                int n = 0;
                for (int i = 0; i < u.Count; i++)
                    if (u.Job[i] == job && u.JobTarget[i] == b.Id) n++;
                parts.Add($"{n} of {b.Def.WorkerSlots} workers (right click it with workers)");
            }
            if (b.Def.Plants > 0) parts.Add($"{_sim.Economy.SaplingsOf(b)} saplings growing");
            if (b.Def.Kind == BuildingKind.Orchard && b.Active)
                parts.Add(b.Grown
                    ? $"grown: {EconomySystem.Baskets(b)} of {EconomySystem.OrchardBaskets} baskets of fruit waiting"
                    : $"saplings growing {_sim.Economy.GrowthPercent(b)}%");
            if (b.Def.Hunts > 0) parts.Add(_sim.Economy.GameInReach(b) is var game and > 0 ? $"{game} deer within reach" : "no deer within reach");
            if (b.Def.Kind == BuildingKind.Smelter && b.SmeltTicks > 0)
                parts.Add($"smelting {100 - 100L * b.SmeltTicks / EconomySystem.SmeltTicks}%");
            if (b.Def.Kind == BuildingKind.Workshop)
                parts.Add(b.SmeltTicks > 0
                    ? $"{WorkshopVerb(b.Def).TrimEnd('s')}ing {Goods.Name(b.Def.Makes).ToLowerInvariant()} {100 - 100L * b.SmeltTicks / Math.Max(1, b.Def.MakeTicks)}%"
                    : !_sim.Economy.WorkshopWants(b)
                        ? $"enough {Goods.Name(b.Def.Makes).ToLowerInvariant()} in storage ({b.Def.Keep})"
                        : $"no {Goods.Name(b.Def.Takes).ToLowerInvariant()} to work");
            if (b.Def.Pen is { } penDef && b.Active)
                parts.Add($"keeps {_sim.Combat.PenCount(b.Id)} of {penDef.Keeps} beasts" +
                          (b.Owner == PlayerControl.LocalPlayer ? KeyBindings.Keys(" (right-click it with tamed wolves or boars selected to pen them; Ctrl+S: stampede)") : ""));
            if (b.Def.Lens is { } lensDef && b.Active)
            {
                long wait = _sim.Economy.LensWait(b);
                bool gazing = _sim.Economy.Gazes.Any(g => g.Building == b.Id);
                parts.Add(gazing ? "gazing" : wait > 0 ? $"ready to gaze in {(wait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s"
                    : $"ready to gaze ({lensDef.Mana} mana)" + (b.Owner == PlayerControl.LocalPlayer ? ": " + KeyBindings.Text("gaze") : ""));
            }
            if (b.Def.Nature is { } ring)
            {
                int trees = _sim.Economy.NatureTrees(b);
                parts.Add(trees == 0 ? $"no trees within {ring.Reach} columns: it channels nothing (plant some with Grow Forest)"
                    : $"channels {trees * b.Def.Mana} mana every {b.Def.ChannelTicks / Simulation.TicksPerSecond}s from {trees} trees" +
                      (trees >= _sim.Economy.MostTrees(b.Def, b.Owner) ? " (the most it counts)" : $" (up to {_sim.Economy.MostTrees(b.Def, b.Owner)})"));
                if (b.Owner == PlayerControl.LocalPlayer && _sim.Economy.HasFairyPaths(b.Owner) && b.State == BuildingState.Active)
                    parts.Add(b.PathWait > 0 ? $"its path rests {(b.PathWait + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s" : KeyBindings.Keys("its path is open (Ctrl+P)"));
            }
            else if (b.Def.Kind == BuildingKind.Shrine)
                parts.Add(b.SmeltTicks > 0
                    ? $"channelling a crystal {100 - 100L * b.SmeltTicks / Math.Max(1, b.Def.ChannelTicks)}% ({b.Def.Mana} mana each)"
                    : b.Def.Draw > 0
                        ? $"drawing {b.Def.Draw} mana from the ground {100 - 100L * b.DrawTicks / Math.Max(1, b.Def.ChannelTicks)}% (crystal gives {b.Def.Mana} each; dig it in the caverns)"
                        : $"no crystal to channel ({b.Def.Mana} mana each; dig crystal in the caverns)");
            text.Append(string.Join("    ", parts));
            if (b.Def.Storage || (b.Def.Kind is BuildingKind.Smelter or BuildingKind.Shrine or BuildingKind.Workshop or BuildingKind.Orchard && b.Def.Nature == null))
            {
                var goods = new List<string>();
                foreach (var g in Goods.All)
                    if (b.Stock[(int)g] > 0) goods.Add($"{b.Stock[(int)g]} {Goods.Name(g).ToLowerInvariant()}");
                if (parts.Count > 0) text.Append('\n');
                // six goods a line, so a well-stocked hall's panel stays narrow
                for (int i = 0; i < goods.Count; i++)
                    text.Append(i == 0 ? "Holds " : i % 6 == 0 ? ",\n" : ", ").Append(goods[i]);
                if (goods.Count == 0) text.Append("Empty");
                if (b.Def.Storage && b.HasSupply) text.Append(DescribeSupply(b));
            }
            if (b.Queue.Count > 0)
            {
                var first = _sim.Content.Units[b.Queue[0]];
                text.Append($"\nTraining a {first.Name.ToLowerInvariant()}: {100L * b.TrainTicks / Math.Max(1, first.TrainTicks)}%");
                if (b.Queue.Count > 1) text.Append($", {b.Queue.Count - 1} more queued");
                if (_sim.Economy.Population(b.Owner) >= _sim.Economy.Housing(b.Owner)) text.Append("   (needs more houses)");
            }
            if (b.Def.IsRampart) text.Append(DescribeWall(b));
            else text.Append(DescribeUpgrade(b));
            if (b.Def.Trains.Length > 0 && b.Owner == PlayerControl.LocalPlayer)
                text.Append(b.HasRally
                    ? "\nRally point set: new units walk to the flag (right click the building to clear it)"
                    : "\nRight click the ground to set a rally point for new units");
            if (b.Governor != GovernorFocus.None)
                text.Append($"\nGoverned for {b.Governor.ToString().ToLowerInvariant()}" +
                            (b.GovernorMode == GovernorMode.Zones ? ", in your zones" : "") +
                            ": the governor builds and trains for this town, and recommends research");
            if (b.Repeat)
            {
                text.Append("\nOn repeat");
                if (b.Owed.Count > 0)
                    text.Append($": {b.Owed.Count} to queue again when there are goods (and a minute's food) for {(b.Owed.Count == 1 ? "it" : "them")}");
            }
        }
        if (b.Cursed > 0)
            text.Append($"\nCursed: hits deal {_sim.Content.Combat.Curse.More}% more, no repairs ({(b.Cursed + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)");
        if (_sim.Combat.HewnStoneOf(b) is > 0 and int hewn) text.Append($"\nDeep-hewn stone: hits deal {hewn}% less"); // the Dwarves' Deep-hewn stone
        if (b.Sabotaged > 0)
            text.Append($"\nSabotaged: no work for {(b.Sabotaged + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s");
        else if (b.SabotagePlayer >= 0 && b.SabotageWork > 0)
            text.Append($"\nBeing sabotaged by {PlayerName(b.SabotagePlayer)}: {100L * b.SabotageWork / Math.Max(1, _sim.Content.Combat.Sabotage.Ticks)}%");
        if (b.Raid != RaidKind.None && b.RaidPlayer >= 0)
        {
            int total = b.Raid == RaidKind.Capture ? EconomySystem.CaptureTicks : EconomySystem.BurnTicks;
            text.Append($"\n{(b.Raid == RaidKind.Capture ? "Being captured" : "Burning")} by {PlayerName(b.RaidPlayer)}: {100L * b.RaidTicks / total}%");
        }
        return text.ToString();
    }

    /// <summary>The building's supply rules: what it keeps, what is still missing, and who is on supply duty.</summary>
    private string DescribeSupply(Building b)
    {
        var u = _sim.Units;
        int duty = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Job[i] == UnitJob.Supply && u.JobTarget[i] == b.Id) duty++;
        var rules = new List<string>();
        foreach (var g in Goods.All)
        {
            int want = b.Supply[(int)g];
            if (want == 0) continue;
            int missing = EconomySystem.Short(b, g);
            rules.Add($"{want} {Goods.Name(g).ToLowerInvariant()}{(missing > 0 ? $" ({missing} short)" : "")}");
        }
        return $"\nKeeps {string.Join(", ", rules)}   {duty} on supply duty";
    }

    /// <summary>
    /// A house's, hall's or other building's upgrade: how it is going, and what the building does better than the
    /// one it came from, or that it is as big as it gets.
    /// </summary>
    private string DescribeUpgrade(Building b)
    {
        var text = new StringBuilder();
        if (b.Def.Speed > 100)
            text.Append($"\n{(b.Def.Kind == BuildingKind.Smelter ? "Smelts" : b.Def.Kind == BuildingKind.Shrine ? "Channels" : b.Def.Kind == BuildingKind.Workshop ? Capital(WorkshopVerb(b.Def)) : "Trains")} at {b.Def.Speed}% of the usual pace");
        if (b.Def.UpgradeOf is { } from && from.Raidable && !b.Def.Raidable) text.Append("\nToo stout to be captured or burned");
        if (b.Upgrade is { } to)
        {
            var u = _sim.Units;
            int builders = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Job[i] == UnitJob.Build && u.JobTarget[i] == b.Id) builders++;
            if (b.UpgradeWork >= to.BuildTicks) text.Append($"\nBecoming a {to.Name.ToLowerInvariant()}: waiting for the ground round it to clear");
            else
            {
                text.Append($"\nBecoming a {to.Name.ToLowerInvariant()}: {100L * b.UpgradeWork / Math.Max(1, to.BuildTicks)}%   " +
                            $"{builders} builder{(builders == 1 ? "" : "s")}");
                if (builders == 0) text.Append(" (right click it with workers)");
            }
        }
        else if (b.Def.Upgrade == null && b.Def.UpgradeOf != null) text.Append("\nAs big as it gets");
        return text.ToString();
    }

    /// <summary>
    /// A wall's, gate's or tower's place among its tiers, who is posted on it, what a tower does for them, and
    /// how its upgrade is going.
    /// </summary>
    private string DescribeWall(Building b)
    {
        var u = _sim.Units;
        var econ = _sim.Economy;
        var text = new StringBuilder();
        if (b.Def.IsTower) text.Append($"Sees {b.Def.Sight} columns around it\n");
        text.Append(!b.Def.Walkway ? "Too low to post anyone on"
            : b.Def.IsTower ? "Ranged units are posted on top (right click it with them)"
            : "Archers and other ranged units can be posted on top (right click it with them)");
        if (b.Def.Walkway)
        {
            int posted = 0, first = -1;
            for (int i = 0; i < u.Count; i++)
                if (u.Y[i] == b.Y + b.Shape.Height && b.Covers(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) && econ.WallUnder(i) == b)
                {
                    if (first < 0) first = i;
                    posted++;
                }
            if (b.Def.IsTower)
            {
                int free = econ.FreePosts(b);
                text.Append($"\n{posted} up there, room for {free} more along its edge");
                if (b.Def.Aim > 0)
                    text.Append($"\nFrom up here {b.Def.Aim}% of the shots that would miss in the dark\nor the rain land, and more hit the head");
            }
            else if (first >= 0) text.Append($": a {_sim.Content.Units[u.Def[first]].Name.ToLowerInvariant()} stands here");
        }
        if (b.Def.FacingOf is { } faced)
            text.Append($"\nThe facing of a {faced.Name.ToLowerInvariant()}: with it the wall is three columns thick");
        else if (b.Def.Facing != null)
        {
            int missing = econ.MissingFacings(b).Count;
            text.Append(missing > 0 ? $"\nIt has lost its facing on {missing} column{(missing == 1 ? "" : "s")} beside it"
                : "\nFaced on its free sides: three columns thick");
        }
        if (b.Upgrade != null)
        {
            int builders = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Job[i] == UnitJob.Build && u.JobTarget[i] == b.Id) builders++;
            text.Append($"\nBeing made a {b.Upgrade.Name.ToLowerInvariant()}: {100L * b.UpgradeWork / Math.Max(1, b.Upgrade.BuildTicks)}%   " +
                        $"{builders} builder{(builders == 1 ? "" : "s")}");
            if (builders == 0) text.Append(" (right click it with workers)");
        }
        else if (b.Def.IsWall && b.Def.Upgrade == null && (b.Def.UpgradeOf != null || b.Def.FacingOf != null)) text.Append("\nThe strongest there is");
        return text.ToString();
    }

    /// <summary>
    /// A city-state's town: who holds it and how to take it, its totem and guards, the tribute and units its
    /// holder gets, and what its trade pays.
    /// </summary>
    private string DescribeCity(CityState town)
    {
        var def = town.Def;
        int player = PlayerControl.LocalPlayer;
        var u = _sim.Units;
        int trading = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == player && u.Job[i] == UnitJob.Trade && u.JobTarget[i] == town.Id) trading++;
        const int tps = Simulation.TicksPerSecond;
        string Seconds(int ticks) => $"{(ticks + tps - 1) / tps} s";
        var totem = _sim.Cities.Totem(town);
        string totemText = totem != null ? $"Totem {totem.Health}/{totem.MaxHealth}" : $"Totem down: it stands again in {Seconds(town.RespawnTimer)}";
        string guards = $"{town.Guards.Count()} of {def.Guards.Count} guards" +
                        (town.Guards.Count() < def.Guards.Count ? $", the next in {Seconds(def.GuardRefillTicks - town.GuardTimer)}" : "");
        string take = town.Holder == player
            ? "Its guards fight your enemies' soldiers in the town; anyone who breaks the totem takes it from you" +
              (def.HealRange >= 0 ? $"\nYour hurt units within {def.HealRange} blocks of the town heal fast there, as at home" : "")
            : town.Holder >= 0
                ? $"Break {PlayerName(town.Holder)}'s totem to take the town: its guards fight your soldiers there"
                : "Break the totem to make them your vassals: the guards fight soldiers that come in, never workers or caravans";
        string tribute = def.TributeCaravan != null && def.TributeAmount > 0
            ? $"Tribute for its holder: {def.TributeAmount} {Goods.Name(def.TributeGood).ToLowerInvariant()} every {Seconds(def.TributeTicks)}" +
              (town.Holder == player ? $", the next in {Seconds(def.TributeTicks - town.TributeTimer)}" : "") + "\n"
            : "";
        string refill = town.Ready < def.Pool ? $", the next in {Seconds(def.RefillTicks - town.RefillTimer)}" : "";
        if (town.Toll)
        {
            string at = town.HasBridge ? "on its bridge and round its square" : "round its square";
            take = town.Holder == player
                ? $"Your units cross free; everyone else's pay you {def.TollGold} gold a unit {at}, or its guards fight them" +
                  $"\nTolls taken for you: {town.Tolls} gold; anyone who breaks the stone takes it from you" +
                  (def.HealRange >= 0 ? $"\nYour hurt units within {def.HealRange} blocks of the town heal fast there, as at home" : "")
                : $"Toll: {def.TollGold} gold a unit {at}, soldiers too; units you cannot pay for are fought" +
                  (town.FeudWith(player) > 0 ? $"\nAt feud with you for {Seconds(town.FeudWith(player))}: its guards fight all your units there" : "") +
                  (town.Holder >= 0 ? $"\nBreak {PlayerName(town.Holder)}'s stone to take the bridge: the toll goes to them"
                                    : "\nBreak the stone to take the bridge: striking it or its guards sets them at feud with you");
        }
        string watch = def.WatchRange > 0
            ? (town.Holder == player
                ? $"Its scouts show you the land within {def.WatchRange} blocks of the town"
                : $"Its scouts show its holder the land within {def.WatchRange} blocks of the town") + "\n"
            : "";
        string fishing = def.FishingBonus > 0
            ? (town.Holder == player
                ? $"Its people drive the fish to your nets: your fishing huts bring in {def.FishingBonus}% more food"
                : $"Its people drive the fish to its holder's nets: their fishing huts bring in {def.FishingBonus}% more food") + "\n"
            : "";
        string order = "";
        if (town.HasOrder)
        {
            var want = town.Want;
            int brought = town.BroughtBy(player), coming = _sim.Economy.OrderOnTheWay(player, town);
            order = $"Order: {want.Amount} {Goods.Name(want.Good).ToLowerInvariant()} for {want.Gold} gold to the first to bring it all, " +
                    $"{Seconds(town.OrderTimer)} left: you have brought {brought}" + (coming > 0 ? $" ({coming} on the way)" : "") +
                    "; your caravans trading here bring it while you can spare it\n";
        }
        else if (def.Wants.Count > 0)
            order = $"Next order in {Seconds(town.OrderTimer)}\n";
        return $"{def.Name}   (city-state)   {HolderText(town, player)}\n" +
               $"{totemText}   {guards}\n" +
               take + "\n" + watch + fishing + tribute + order +
               $"Caravans bring {def.Load} {Goods.Name(def.Buys).ToLowerInvariant()} and get {def.Price} {Goods.Name(def.Sells).ToLowerInvariant()} " +
               $"per 100 blocks from your storage ({def.HolderBonus}% more for its holder): {trading} of yours trading here\n" +
               $"Mercenaries for its holder: {town.Ready} of {def.Pool} ready{refill}";
    }

    /// <summary>A druid winning a beast over, or a beast being won over: what it is at and how far along.</summary>
    private string? CoaxText(UnitStore u, int i)
    {
        if (_sim.Monsters.CoaxingBy(u.Id[i]) is { } c)
        {
            int b = u.IndexOf(c.Beast);
            string beast = b >= 0 ? _sim.Content.Units[u.Def[b]].Name.ToLowerInvariant() : "beast";
            if (c.Ticks == 0) return c.Paid ? $"waiting for the {beast} to calm down" : $"going to win over the {beast} with food";
            return $"winning over the {beast}: {c.Ticks * 100 / Math.Max(1, c.Total)}%";
        }
        if (_sim.Monsters.CoaxingOf(u.Id[i]) is { } w)
            return w.Ticks > 0 ? $"being won over with food: {w.Ticks * 100 / Math.Max(1, w.Total)}%" : "a druid is coming with food for it";
        if (u.Owner[i] == Simulation.WildPlayer && _sim.Monsters.CanBefriend(PlayerControl.LocalPlayer, i) && _sim.Content.Units[u.Def[i]].Befriend is { } f)
            return $"wild: right click it with a druid to win it over for {f.Food} food";
        return null;
    }

    /// <summary>What a prisoner is doing, as its captor or its own side sees it.</summary>
    private string PrisonerText(Prisoner p)
    {
        bool mine = p.Captor == PlayerControl.LocalPlayer;
        string whose = mine ? $"your prisoner (a {_sim.Economy.Player(p.From).Faction.Name} soldier)" : $"held prisoner by the {_sim.Economy.Player(p.Captor).Faction.Name}";
        int Seconds(int ticks) => Math.Max(0, ticks) / Simulation.TicksPerSecond;
        return p.Stage switch
        {
            PrisonerStage.Yielding => $"{whose}: thrown down its weapon",
            PrisonerStage.Marching => $"{whose}: marched to the town hall, hands bound{(p.Choice is { } c ? $" ({ChoiceWord(c)} when it gets there)" : "")}",
            PrisonerStage.Held => mine ? $"{whose}: held at the town hall, put to work in {Seconds(PrisonerSystem.DecideTicks - p.Ticks)}s unless you choose (below)" : $"{whose}: held at their town hall",
            PrisonerStage.Working => $"{whose}: put to work at the town hall",
            _ => $"{whose}: being won over, {Seconds(PrisonerSystem.WinOverTicks - p.Ticks)}s to go",
        };
    }

    private static string ChoiceWord(PrisonerChoice c) => c switch
    {
        PrisonerChoice.Work => "put to work",
        PrisonerChoice.WinOver => "won over",
        PrisonerChoice.Ransom => "ransomed",
        _ => "let go",
    };

    /// <summary>What a unit is doing: running away, its job, fighting or chasing, moving, or idle.</summary>
    private string Activity(UnitStore u, int i)
    {
        if (u.Subdued[i] && _sim.Prisoners.Of(u.Id[i]) is { } captive) return PrisonerText(captive);
        if (u.Subdued[i]) return u.Owner[i] == PlayerControl.LocalPlayer ? "beaten: ride it or recruit it (below)" : "beaten";
        if (u.Rout[i] > 0) return "running away (broken)";
        if (CoaxText(u, i) is { } coax) return coax;
        if (_sim.Automation.TakingCover(u.Id[i], out int shelter))
            return $"taking cover at the {_sim.Buildings.Get(shelter)?.Def.Name.ToLowerInvariant() ?? "town"} until it is safe";
        if (_sim.Boats.Held(i))
        {
            var (crew, boarders) = _sim.Boats.Deck(i);
            return boarders > 0 ? $"held fast by enemy grapples: {crew} of its crew against {boarders} boarders" : "held fast by enemy grapples";
        }
        if (u.Aboard[i] != 0 && u.IndexOf(u.Aboard[i]) is var deck and >= 0 && _sim.Truces.Hostile(u.Owner[i], u.Owner[deck]))
            return $"boarding an enemy {_sim.Content.Units[u.Def[deck]].Name.ToLowerInvariant()}: fighting on its deck";
        if (_sim.Automation.OnWayToTown(u.Id[i], out _)) return "on its way to work in another of your towns";
        if (DescribeJob(u, i) is { } job) return job;
        if (SeaWatchActivity(u, i) is { } watch) return watch;
        int t = u.IndexOf(u.Target[i]);
        string enemy = t >= 0 ? $"a {_sim.Content.Units[u.Def[t]].Name.ToLowerInvariant()}" : "an enemy";
        if (u.Order[i] == UnitOrder.Chase) return u.TargetBuilding[i] != 0 ? "going to attack a building" : $"chasing {enemy}";
        if (u.TargetBuilding[i] != 0) return "attacking a building";
        if (u.Target[i] != 0) return $"fighting {enemy}";
        if (u.Order[i] == UnitOrder.Move) return u.Combat[i] switch
        {
            CombatOrder.AttackMove => "attack-moving",
            CombatOrder.Patrol => "patrolling",
            CombatOrder.PatrolArea => "patrolling an area",
            CombatOrder.Explore => "exploring",
            CombatOrder.Guard => GuardActivity(u, i),
            _ => "moving",
        };
        if (u.Combat[i] == CombatOrder.Guard) return GuardActivity(u, i);
        if (u.Combat[i] == CombatOrder.Explore) return "exploring";
        return "idle";
    }

    /// <summary>What a warship on sea watch is doing (see BoatSystem.Watch.cs), or null if it keeps none.</summary>
    private string? SeaWatchActivity(UnitStore u, int i)
    {
        var duty = _sim.Boats.DutyOf(i);
        if (duty == SeaDuty.None) return null;
        if (_sim.Boats.PullingBack(i))
            return _sim.Economy.YardFor(i) != null ? "sea watch: being mended at the dock" : "sea watch: badly hurt, pulling back to the dock";
        int t = u.IndexOf(u.Target[i]);
        if (t >= 0) return $"sea watch: going after a {_sim.Content.Units[u.Def[t]].Name.ToLowerInvariant()}";
        int w = u.IndexOf(_sim.Boats.EscortOf(i));
        return duty switch
        {
            SeaDuty.Patrol => "sea watch: patrolling",
            SeaDuty.Blockade => "sea watch: blockading",
            SeaDuty.Raid when _sim.Boats.Fleeing(i) => "sea watch: raiding, running from a stronger fleet",
            SeaDuty.Raid => "sea watch: raiding",
            SeaDuty.Support => "sea watch: supporting an army",
            SeaDuty.Escort when w >= 0 => $"sea watch: escorting a {_sim.Content.Units[u.Def[w]].Name.ToLowerInvariant()}",
            _ => "sea watch: keeping station",
        };
    }

    /// <summary>"guarding" and what: a unit by its kind, or a building by its name.</summary>
    private string GuardActivity(UnitStore u, int i)
    {
        int w = u.GuardUnit[i] != 0 ? u.IndexOf(u.GuardUnit[i]) : -1;
        if (w >= 0) return $"guarding a {_sim.Content.Units[u.Def[w]].Name.ToLowerInvariant()}";
        var b = _sim.Buildings.Get(u.GuardBuilding[i]);
        if (_sim.Combat.CalledToArms(i)) return $"called to arms by the bell ({(u.Called[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
        if (_sim.Combat.TownGuard(i)) return "defending the town";
        return b != null ? $"guarding the {b.Def.Name.ToLowerInvariant()}" : "guarding";
    }

    private static string StanceName(UnitStance stance) => stance switch
    {
        UnitStance.Hold => "holds its ground",
        UnitStance.Retreat => "retreats when hurt",
        _ => "aggressive",
    };

    /// <summary>What a unit's job has it doing, or null if it has none.</summary>
    private string? DescribeJob(UnitStore u, int i) => u.Job[i] switch
    {
        UnitJob.Gather => u.JobBlock[i] switch
        {
            BlockType.Wood => "chopping wood",
            BlockType.BerryBush => "picking berries",
            BlockType.Herb => "picking herbs",
            BlockType.Stone or BlockType.LooseRock => "quarrying stone",
            BlockType.IronOre => "mining iron ore",
            BlockType.Coal => "mining coal",
            BlockType.GoldOre => "mining gold",
            _ => "digging",
        },
        UnitJob.Build => "building",
        UnitJob.Farm => "farming",
        UnitJob.Quarry => _sim.Buildings.Get(u.JobTarget[i]) is { } q ? q.Def.Shore ? "fishing" : q.Def.Plants > 0 ? "planting trees" : q.Def.Hunts > 0 ? "hunting" : $"working the {q.Def.Name.ToLowerInvariant()}" : "quarrying",
        UnitJob.Haul => _sim.Buildings.Get(u.JobTarget[i])?.Def.Kind switch
        {
            BuildingKind.Shrine => "keeping the shrine",
            BuildingKind.Orchard => "carrying fruit from the orchard",
            BuildingKind.Workshop => _sim.Buildings.Get(u.JobTarget[i]) is { } w ? $"{WorkshopVerb(w.Def).TrimEnd('s')}ing {Goods.Name(w.Def.Makes).ToLowerInvariant()}" : "working",
            _ => "supplying the smelter",
        },
        UnitJob.Supply => u.Phase[i] switch
        {
            JobPhase.Fetch => "on supply duty: fetching a load",
            JobPhase.Wait => "on supply duty: waiting for goods to fetch",
            _ => "on supply duty: bringing a load",
        },
        UnitJob.Deliver => "taking goods to storage",
        UnitJob.Capture => "capturing a storehouse",
        UnitJob.Burn => "burning a storehouse",
        UnitJob.Sabotage => u.Phase[i] == JobPhase.Working ? "wrecking an enemy building's works" : "slipping into an enemy building",
        UnitJob.CutRoad => u.Phase[i] == JobPhase.Working ? "tearing up the road" : "going to cut the road",
        UnitJob.Climb => u.Phase[i] == JobPhase.Working ? (u.JobY[i] > u.Y[i] ? "climbing the wall" : "climbing down") : "going to the foot of the wall",
        UnitJob.Tunnel => "tunnelling",
        UnitJob.Ramp => u.Phase[i] == JobPhase.Working ? "heaping earth onto a ramp" : "going to the ramp",
        UnitJob.Dam => u.Phase[i] == JobPhase.Working ? "building a dam" : "going to the dam",
        UnitJob.Ladder => u.Phase[i] == JobPhase.Working ? "raising a ladder" : "going to the ladder",
        UnitJob.Kindle => u.Phase[i] == JobPhase.Working ? "setting a tree alight" : "going to set a tree alight",
        UnitJob.Clean => u.Phase[i] == JobPhase.Working ? "scrubbing blood" : "cleaning blood",
        UnitJob.Post => u.Phase[i] == JobPhase.Working ? "climbing a wall" : "going to its post on a wall",
        UnitJob.Dig => u.Phase[i] switch
        {
            JobPhase.ToStore => "digging an area: taking what it dug to storage",
            JobPhase.Wait => "digging an area: waiting for room",
            _ => "digging an area",
        },
        UnitJob.Trade => u.Phase[i] switch
        {
            JobPhase.Fetch => "trading: fetching a load",
            JobPhase.ToWork => "trading: taking a load to market",
            JobPhase.ToStore => "trading: bringing back its pay",
            _ => "trading: waiting for a whole load in storage",
        },
        UnitJob.Market => u.Phase[i] switch
        {
            JobPhase.Fetch => "trading with a rival: fetching a load of food",
            JobPhase.ToWork => "trading with a rival: taking food to their town hall",
            JobPhase.ToStore => "trading with a rival: bringing back gold",
            _ => "trading with a rival: waiting for a whole load in storage",
        },
        UnitJob.Fish => u.Phase[i] switch
        {
            JobPhase.ToWork => "fishing: sailing out to its fishing ground",
            JobPhase.Working => $"fishing: {u.JobTimer[i] * 100 / Math.Max(1, _sim.Content.Units[u.Def[i]].FishTicks)}% of a catch",
            JobPhase.ToStore => $"fishing: bringing {u.CarryAmount[i]} food home to its dock",
            _ => "fishing: waiting for open water in reach, or storage for its catch",
        },
        UnitJob.Ship => u.Phase[i] switch
        {
            JobPhase.ToStore or JobPhase.ToWork => u.CarryAmount[i] > 0
                ? $"shipping goods: carrying {u.CarryAmount[i]} {Goods.Name(u.Carry[i]).ToLowerInvariant()} to the other dock"
                : "shipping goods: sailing empty to the other dock to fetch a load",
            _ => "shipping goods: waiting for something the other dock's storage is short of",
        },
        UnitJob.Grapple => DescribeGrapple(u, i),
        _ => null,
    };

    /// <summary>A grappling boat's boarding action: closing, the grapples going over, or the fight on the enemy's deck.</summary>
    private string DescribeGrapple(UnitStore u, int i)
    {
        int t = u.IndexOf(u.JobTarget[i]);
        if (t < 0) return "grappling";
        string name = _sim.Content.Units[u.Def[t]].Name.ToLowerInvariant();
        if (u.JobX[i] == 0) return $"closing on an enemy {name} to board it";
        if (u.JobX[i] < BoatSystem.GrappleTicks)
            return $"grapples over: hauling the {name} alongside ({(BoatSystem.GrappleTicks - u.JobX[i] + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond}s)";
        var (crew, boarders) = _sim.Boats.Deck(t);
        return boarders > 0 ? $"boarding the {name}: {boarders} of yours against {crew} of its crew" : $"holding the {name} fast with grapples";
    }

    /// <summary>What the game says about the selected unit's type (a form's gains and drawbacks), if one unit is selected.</summary>
    private string DescribeUnitType()
    {
        if (_sim.Cities.Get(_control.SelectedCity) is { } town) return town.Def.Description;
        if (_control.SelectedBuilding != 0 || _control.Selected.Count != 1) return "";
        int i = _sim.Units.IndexOf(_control.Selected[0]);
        return i < 0 ? "" : _sim.Content.Units[_sim.Units.Def[i]].Description;
    }

    /// <summary>The local player's stored goods, and population over housing, each beside its picture.</summary>
    private void ShowStock()
    {
        var econ = _sim.Economy;
        int player = PlayerControl.LocalPlayer;
        var stock = econ.Stockpile(player);
        foreach (var good in Goods.All)
        {
            _stockLabels[(int)good].Text = stock[(int)good].ToString(CultureInfo.InvariantCulture);
            // Food, wood and stone always; every other good (ore, coal, iron, gold, crystal, planks, cut stone, bricks...)
            // from the first time you have any, then for good, so the first minutes' top bar is not a row of zeros for
            // goods you cannot make yet. Herbs only while you have some: most sides never pick any.
            if (stock[(int)good] > 0) _goodsHad[(int)good] = true;
            _stockLabels[(int)good].GetParent<Control>().Visible = good == Good.Herbs ? stock[(int)good] > 0
                : good is Good.Food or Good.Wood or Good.Stone || _goodsHad[(int)good];
        }
        _popLabel.Text = $"{econ.Population(player)} / {econ.Housing(player)}";
        _manaLabel.Text = econ.Player(player).Mana.ToString(CultureInfo.InvariantCulture);
        // The Gravebound's mana is souls, harvested from the dying near them (EconomySystem.Souls.cs).
        if (econ.SoulsOf(player) is { } souls)
            _manaLabel.GetParent<Control>().TooltipText = $"Souls (your mana): every living unit that dies within {souls.Reach} columns of your units or buildings gives you {souls.PerDeath} (a hero {souls.Hero}), whoever killed it, and each town hall {souls.Hall} every {souls.HallTicks / Simulation.TicksPerSecond} seconds. Spent on your soldiers and spells. Souls harvested this match: {econ.SoulsHarvested}";
        // A wellspring: mana from their town halls (the Fey, the Dwarves, Clan Kage; EconomySystem.Nature.cs).
        else if (econ.Faction(player).Wellspring is { } spring)
            _manaLabel.GetParent<Control>().TooltipText = $"Mana: each of your town halls wells up {spring.Mana} every {spring.Ticks / Simulation.TicksPerSecond} seconds, "
                + (_sim.Content.TryGetBuilding("shrine", out var shrine) && econ.Faction(player).Own(shrine).Nature != null
                    ? "and your fairy rings channel it from the trees round them. Spent on wisps, enchanters and spells."
                    : "and a shrine channels far more from crystal. Spent on your casters' spells.");
        // Clan honour, for a faction that keeps it (Clan Kage).
        _honourLabel.GetParent<Control>().Visible = econ.HonourOf(player) != null;
        _honourLabel.Text = econ.Honour(player).ToString(CultureInfo.InvariantCulture);
        int rate = econ.FoodPerMinute(player);
        _foodRateLabel.Text = (rate > 0 ? "+" : "") + rate.ToString(CultureInfo.InvariantCulture) + "/min";
        _foodRateLabel.AddThemeColorOverride("font_color", rate > 0 ? new Color(0.55f, 0.9f, 0.45f) : new Color(0.8f, 0.8f, 0.75f));
    }

    /// <summary>A picture and a number beside it in the top bar; <paramref name="tooltip"/> says what it counts.</summary>
    private static Label Stat(Container row, Texture2D icon, string tooltip)
    {
        var box = new HBoxContainer { TooltipText = tooltip, MouseFilter = Control.MouseFilterEnum.Pass };
        box.AddThemeConstantOverride("separation", 5);
        box.AddChild(new TextureRect { Texture = icon, StretchMode = TextureRect.StretchModeEnum.KeepCentered, MouseFilter = Control.MouseFilterEnum.Ignore });
        var label = MakeLabel("", 19);
        label.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        label.CustomMinimumSize = new Vector2(30, 0);
        box.AddChild(label);
        row.AddChild(box);
        return label;
    }

    public static string Plural(string name) =>
        name.EndsWith("shaman") ? name + "s" : name.EndsWith("man") ? name[..^3] + "men" : name.EndsWith("deer") ? name
        : name.EndsWith("f") ? name[..^1] + "ves" : name + "s";

    /// <summary>What a wild monster is up to among the other kinds (MonsterSystem.Wilds.cs): a feud, a hunt, a riled chase, a fed pack.</summary>
    private string WildsText(int i)
    {
        var u = _sim.Units;
        if (!_sim.Monsters.IsWild(i) || _sim.Monsters.PackOf(i) is not { } pack) return "";
        string text = "";
        int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (t >= 0 && _sim.Monsters.Feuds(i, t))
        {
            var foe = _sim.Content.Units[u.Def[t]];
            text += foe.IsGame ? $" (hunting a {foe.Name.ToLowerInvariant()})" : $" (fighting the {Plural(foe.Name.ToLowerInvariant())} over its ground)";
        }
        else if (_sim.Monsters.Riled(pack)) text += " (riled: giving chase far from its den)";
        if (pack.Pack.Count > pack.Monster.Lair!.Pack && pack.Kills > 0) text += " (of a pack grown on its kills)";
        return text;
    }

    /// <summary>The unit panel's words for a nemesis: its name, rank, what it is ready for, whom it hunts and what it is doing.</summary>
    private string NemesisPanelText(Rts.Sim.Units.Nemesis n)
    {
        string foe = Rts.Sim.Units.MonsterSystem.FoeWords(n.Scar);
        string who = n.Grudge == PlayerControl.LocalPlayer ? "you" : PlayerName(n.Grudge);
        string doing = n.Vendetta switch
        {
            Rts.Sim.Units.VendettaState.Out => $"out for {who}",
            Rts.Sim.Units.VendettaState.Returning => "going home",
            Rts.Sim.Units.VendettaState.Fleeing => "running home to lick its wounds",
            _ => $"bears a grudge against {who}",
        };
        int guard = Rts.Sim.Units.NemesisSystem.GuardMost;
        guard = Math.Min(guard, n.Rank * Rts.Sim.Units.NemesisSystem.RankGuard + Rts.Sim.Units.NemesisSystem.ScarGuard);
        return $" ({Rts.Sim.Units.NemesisSystem.NameOf(n)}, a nemesis of rank {n.Rank}; lived through {n.Fights} fight{(n.Fights == 1 ? "" : "s")}; " +
               $"scarred by {foe}: takes {guard}% less from them and goes for them first; {doing})";
    }

    /// <summary>The unit panel's words for a warlord or one of his warband: who he is, whom he hunts, and what he has learned.</summary>
    private string WarlordText(Rts.Sim.Units.Lair camp, int i)
    {
        var chief = Rts.Sim.Units.MonsterSystem.ChiefOf(camp);
        string name = chief?.FullName ?? "the warlord";
        if (!_sim.Monsters.IsWarlord(i)) return $" (of {chief?.Name ?? "the warlord"}'s warband)";
        string doing = camp.Warlord switch
        {
            Rts.Sim.Units.WarlordState.Hunting => camp.LastStand ? "making his last stand" : $"hunting {(camp.Rival == PlayerControl.LocalPlayer ? "you" : PlayerName(camp.Rival))}",
            Rts.Sim.Units.WarlordState.Fleeing => "running for his camp",
            Rts.Sim.Units.WarlordState.Returning => "going home to his camp",
            _ => _sim.Monsters.TotemDown(camp) ? "at his burnt camp" : "mustering his warband",
        };
        string text = $" ({name}{(chief is { Temper.Length: > 0 } ? $", {chief.Temper}" : "")}; {doing}; {camp.Band.Count} in his warband";
        if (camp.Escapes > 0) text += $"; got away {(camp.Escapes == 1 ? "once" : camp.Escapes == 2 ? "twice" : $"{camp.Escapes} times")}";
        if (camp.Prepared != Rts.Sim.Units.WarbandFoe.None) text += $"; ready for {Rts.Sim.Units.MonsterSystem.FoeWords(camp.Prepared)}";
        if (!_sim.Monsters.CanFlee(camp)) text += "; nowhere left to run";
        return text + ")";
    }

    private static string PlayerName(int owner) =>
        owner == PlayerControl.LocalPlayer ? "you" : owner == Simulation.WildPlayer ? "wild" : $"player {owner + 1}";

    private void SyncSlider()
    {
        _updatingSlider = true;
        _slider.Value = _slice.On ? _slice.Level : _slice.MaxLevel;
        _updatingSlider = false;
        _sliceLabel.Text = _slice.On ? $"cut at {_slice.Level}" : "off";
    }

    /// <summary>Anchors a control to a corner or edge midpoint, offset by (x, y) pixels, at its minimum size.</summary>
    internal static void Place(Control c, Control.LayoutPreset preset, float x, float y)
    {
        c.SetAnchorsPreset(preset);
        c.OffsetLeft = c.OffsetRight = x;
        c.OffsetTop = c.OffsetBottom = y;
    }

    internal static Label MakeLabel(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }

    internal static Button MakeToolButton(string text)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, ToggleMode = true };
        b.AddThemeFontSizeOverride("font_size", 13);
        b.Alignment = HorizontalAlignment.Left;
        b.CustomMinimumSize = new Vector2(150, 0);
        return b;
    }

    internal static Button MakeButton(string text)
    {
        var b = new Button { Text = text, ToggleMode = true, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 16);
        b.CustomMinimumSize = new Vector2(52, 0);
        return b;
    }

    /// <summary>
    /// Gives a button the current look's button style tinted with <paramref name="colour"/> (lighter on hover,
    /// sunken when pressed), for the buttons that must stand out from the usual ones: the start screen's, the
    /// end of match panel's and the alerts.
    /// </summary>
    internal static void Frame(Button b, Color colour)
    {
        var look = UiStyle.Current;
        var frame = colour.Lightened(0.3f);
        b.AddThemeStyleboxOverride("normal", UiStyle.Box(colour, frame, false, 1f, 14, 6));
        b.AddThemeStyleboxOverride("hover", UiStyle.Box(colour.Lightened(0.14f), frame.Lightened(0.15f), false, 1f, 14, 6));
        b.AddThemeStyleboxOverride("pressed", UiStyle.Box(colour.Darkened(0.15f), look.Highlight, true, 1f, 14, 6));
        b.AddThemeStyleboxOverride("hover_pressed", UiStyle.Box(colour.Darkened(0.05f), look.Highlight, true, 1f, 14, 6));
        b.AddThemeColorOverride("font_hover_color", Colors.White);
        b.AddThemeColorOverride("font_pressed_color", Colors.White);
    }

    /// <summary>The colour of a button that starts or confirms something (see <see cref="Frame"/>).</summary>
    internal static Color AccentColour => UiStyle.Current.AccentFill;
    /// <summary>The colour of the other framed buttons (see <see cref="Frame"/>).</summary>
    internal static Color PlainColour => UiStyle.Current.ButtonFill;
    /// <summary>What a workshop does to what it takes: saws wood, cuts stone.</summary>
    private static string WorkshopVerb(BuildingDef def) => def.Makes switch
    {
        Good.Planks => "saws",
        Good.CutStone => "cuts",
        _ => "works",
    };

    /// <summary>What a workshop's good is for, as a sentence for its tooltip.</summary>
    private static string WorkshopUse(Good g) => g switch
    {
        Good.Planks => "Bridges are laid with planks.",
        Good.CutStone => "Stone towers and great works are built of cut stone.",
        _ => "",
    };

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>The rubber-band rectangle while box-selecting.</summary>
public partial class SelectionBox : Control
{
    public bool Active;
    public Rect2 Rect;

    public override void _Draw()
    {
        if (!Active) return;
        DrawRect(Rect, new Color(0.35f, 1f, 0.4f, 0.12f));
        DrawRect(Rect, new Color(0.35f, 1f, 0.4f, 0.9f), filled: false, width: 1.5f);
    }
}
