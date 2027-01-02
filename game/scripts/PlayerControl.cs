using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Automation;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The local player's mouse and keyboard: selecting units and buildings, giving orders, placing
/// buildings and roads, control groups, the time controls, the height slice and the terrain tool.
/// Selection lives here, outside the simulation; orders go to the simulation as commands, the same way
/// a network peer's would.
///
///   Left click / drag     select a unit or building / box-select your units (Shift adds; double-click
///                         picks every unit of that type on screen)
///   Right click           depends on what is under the cursor: units attack an enemy unit or building,
///                         except an enemy storehouse, which they capture (Ctrl+right click burns it);
///                         workers gather a tree, bush, stone or ore, build a site or work a farm or
///                         smelter; caravans trade with a city-state's town; otherwise move there,
///                         keeping their shape (Ctrl+right click: attack-move, fighting whatever they meet
///                         on the way; Alt+right click on the ground: patrol, walking there and back
///                         again and again, fighting whatever they meet, until given another order; Alt+right
///                         click on one of your units or buildings: guard it). With only your barracks or town
///                         hall selected: set its rally point (on the building itself: clear it)
///   Right drag            draw a line: the selected units spread out along it facing forward from it,
///                         melee in front and ranged behind (with Ctrl, they attack-move there)
///   H G C B M N           place a house, storehouse, farm, barracks, smelter or town hall (the selected
///                         workers build it; Shift keeps placing)
///   L                     lay a road: click where it starts, then where it ends
///   Y                     wall tool: drag a line for the selected workers to wall off (Shift keeps the tool);
///                         O places a gate, which only your units walk through (draw a wall through it)
///   '                     bridge tool: drag from bank to bank for the selected workers to bridge, a level
///                         deck across deep water or a drop (Shift keeps the tool); Ctrl+right click a
///                         bridge to knock that column out
///   U                     train at the selected building (a worker at a town hall, a spearman at a barracks)
///   Shift+U               the selected town hall's governor's mode: off, zones, on, then off again
///   Ctrl+Shift+U          the selected town hall's governor's focus: growth, army, defence, then growth again
///                         (the hall's Paint zones buttons drag out zones round the town for it)
///   F8                    the selected soldiers form an army (or join the one some of them are in); the
///                         selection panel's Army rows give it a goal, its setup and the battle calls
///   K                     open or close the tech tree
///   Ctrl+1..9, 1..9       assign / recall a control group (press twice to centre the camera on it)
///   Space, -, +           pause, slower, faster (0.5x to 4x)
///   PgDn, PgUp, Home      lower / raise / turn off the height slice
///   T                     terrain tool: left click digs, right click places stone (Esc to leave); not in
///                         matches from the start screen (see TerrainTool)
///   X                     tunnel tool: the selected sappers tunnel to the block clicked, or under the
///                         part of a building clicked so that it falls (Shift keeps the tool, Esc to leave)
///   J, Shift+J            the selected workers find their own jobs, or stop doing so / all your workers
///                         and those you train later
///   P                     the selected building repeats its training, or stops
///   Shift+P               rebuild orders: your destroyed buildings are put back where they stood, or not
///   V                     the selected soldiers' stance: aggressive, hold their ground, retreat when hurt
///   .                     select your next idle worker and centre the camera on it (as the HUD's Idle
///                         workers button does)
///   F2                    select all your combat units, leaving workers, caravans, the town guard and scouts out
///                         (as the HUD's Army button does)
///   Shift+F2              select your soldiers set to defend a town (as the HUD's Town guard button does)
///   Ctrl+F2               select your scouts: units exploring or patrolling an area (as the HUD's Scouts button does)
///   F9                    the selected soldiers explore on their own, or stop exploring
///   Shift+F9              mark an area for the selected soldiers to patrol (drag it out), or stop their area patrol
/// Evolving has no key: the selection panel has a button for each form the selected units can take, and
/// one that picks the form your units of that type take on their own (see <see cref="EvolutionSystem"/>).
/// Neither has taming: the selection panel has Ride and Recruit buttons for the beaten monsters selected,
/// and the top bar's Beaten button selects your next one (see <see cref="MonsterSystem"/>). A city-state's
/// town is selected by clicking it, or with its button in the top bar; its panel has buttons for gifts
/// and, for its ally, for hiring its mercenaries (see <see cref="CityStateSystem"/>).
/// </summary>
public partial class PlayerControl : Node
{
    /// <summary>The player you play (0 unless the game was started with --player).</summary>
    public static int LocalPlayer { get; internal set; }

    /// <summary>The action camera Shift+C turns on and off (set by Main).</summary>
    public ActionCamera? ActionCam { get; set; }
    /// <summary>
    /// Whether the terrain tool (T: dig any block, place stone) can be used. It is a sandbox tool for trying
    /// things out, so matches started from the start screen go without it.
    /// </summary>
    public static bool TerrainTool { get; internal set; } = true;
    private const float DragThreshold = 6f;
    private const ulong DoubleTapMs = 350;

    public enum ToolMode { Select, Terrain, Build, Road, Tunnel, Dig, Wall, Bridge, Ramp, Ladder, Dam, EarthWall, IceBridge, Chasm, GrowForest, Flood, Fell, Prospect, Kindle, Stampede, Gaze, ShadowStep, Darkness, Curse, Slumber, Ward, CaveIn, Sabotage, Undermine, Climb, CutRoad, FairyPath, Zone, ArmyGoal, PatrolArea, FleetGoal, Power, GrandSpell, AllyCall, Blueprint, SaveBlueprint, Test }

    /// <summary>Building hotkeys, in the order the HUD lists them; Key.None for a building placed from its button only.</summary>
    public static readonly (Key Key, string Building)[] BuildKeys =
    {
        (Key.H, "house"), (Key.G, "storehouse"), (Key.C, "farm"), (Key.B, "barracks"), (Key.M, "smelter"), (Key.N, "town_hall"),
        (Key.None, "orchard"), (Key.None, "quarry"), (Key.None, "mine"), (Key.None, "fishing_hut"), (Key.None, "forester_lodge"), (Key.None, "hunting_lodge"), (Key.None, "sawmill"), (Key.None, "mason_yard"), (Key.None, "siege_workshop"), (Key.None, "dock"), (Key.None, "shrine"),
        (Key.O, "barrier_gate"), (Key.Slash, "watchtower"), (Key.Backslash, "stone_tower"), (Key.None, "listening_post"), (Key.I, "torch"), (Key.Semicolon, "campfire"), (Key.None, "lightning_rod"), (Key.None, "well"), (Key.None, "market"), (Key.None, "basking_stones"),
    };

    /// <summary>The building the wall tool lays, a column at a time.</summary>
    public const string WallBuilding = "barrier";
    /// <summary>The building the bridge tool lays, a deck column at a time.</summary>
    public const string BridgeBuilding = "bridge";

    /// <summary>What the build tool would place under the cursor, and whether it fits.</summary>
    public readonly record struct Placement(bool Visible, int X, int Y, int Z, PlaceResult Result);

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private GameClock _clock = null!;
    private HeightSlice _slice = null!;
    private SelectionRenderer _rings = null!;

    private readonly List<int> _selected = new();
    private readonly List<int> _preview = new();
    private readonly HashSet<int> _selectedSet = new();

    /// <summary>Whether the player has picked the unit (id).</summary>
    public bool IsPicked(int id) => _selectedSet.Contains(id);
    private readonly List<int>[] _groups = new List<int>[10];
    private bool _leftDown, _dragging;
    private Vector2 _pressPos, _mousePos;
    private int _lastGroup = -1;
    private ulong _lastGroupMs;
    private bool _roadStarted;
    private int _roadX, _roadZ;
    private readonly List<(int X, int Y, int Z)> _roadPreview = new();
    private bool _digDragging;
    private int _digX, _digZ, _digLevel;
    private readonly List<(int X, int Y, int Z)> _digPreview = new();
    private bool _zoneDragging;
    private int _zoneX, _zoneZ;
    private readonly List<(int X, int Y, int Z)> _zonePreview = new();
    private bool _areaDragging;
    private int _areaX, _areaZ;
    private readonly List<(int X, int Y, int Z)> _areaPreview = new();
    // The focus each town hall's governor had before it was turned off, so turning it on again keeps it (UI only).
    private readonly Dictionary<int, GovernorFocus> _lastFocus = new();
    private bool _wallDragging;
    private int _wallX, _wallZ;
    private readonly List<(int X, int Y, int Z, bool Ok)> _wallPreview = new();
    private bool _rightDown, _lineDragging, _rightCtrl, _rightAlt, _rightShift;
    private Vector2 _rightPos;
    private readonly List<Vector3> _formationPreview = new();

    public IReadOnlyList<int> Selected => _selected;
    public IReadOnlyList<int> Preview => _preview;
    public ToolMode Tool { get; private set; }
    /// <summary>The selected building's id, or 0. Selecting units clears it, and the other way round.</summary>
    public int SelectedBuilding { get; private set; }
    /// <summary>The selected city-state town's id, or 0. Selecting units or a building clears it, and the other way round.</summary>
    public int SelectedCity { get; private set; }
    /// <summary>The building the build tool places.</summary>
    public BuildingDef? BuildDef { get; private set; }
    public Placement Ghost { get; private set; }
    /// <summary>
    /// Planner mode (Tab, or the Plan button): what the build tool places is a plan, marked out but not paid for
    /// or built until you start it (right click it). Without it, a building you cannot afford is planned too.
    /// </summary>
    public bool PlanMode { get; private set; }
    /// <summary>The build tool's next click makes a plan rather than a site.</summary>
    public bool Planning => PlanMode || Ghost.Result == PlaceResult.CannotAfford;
    /// <summary>The road the road tool would lay, column by column at ground level (empty until it has a start).</summary>
    public IReadOnlyList<(int X, int Y, int Z)> RoadPreview => _roadPreview;
    public bool RoadStarted => _roadStarted;
    /// <summary>How many levels the dig tool digs down, below the ground where the drag started.</summary>
    public int DigDepth { get; private set; } = 2;
    /// <summary>The columns the dig tool would mark, at ground level (empty until a drag starts).</summary>
    public IReadOnlyList<(int X, int Y, int Z)> DigPreview => _digPreview;
    public bool DigStarted => _digDragging;
    /// <summary>The kind of zone the zone tool paints (<see cref="ZoneKind.None"/> rubs zones out).</summary>
    public ZoneKind PaintZone { get; private set; } = ZoneKind.Homes;
    /// <summary>The columns the zone tool would paint, at ground level (empty until a drag starts).</summary>
    public IReadOnlyList<(int X, int Y, int Z)> ZonePreview => _zonePreview;
    public bool ZoneStarted => _zoneDragging;
    /// <summary>The edge columns of the area the patrol-area tool is marking out, at ground level (empty until a drag starts).</summary>
    public IReadOnlyList<(int X, int Y, int Z)> AreaPreview => _areaPreview;
    public bool AreaStarted => _areaDragging;
    /// <summary>Your painted zones show on the ground: the zone tool is on, or a town hall of yours is selected.</summary>
    public bool ShowZones => Tool == ToolMode.Zone ||
                             _sim.Buildings.Get(SelectedBuilding) is { Def.Kind: BuildingKind.TownHall } hall && hall.Owner == LocalPlayer;
    /// <summary>
    /// The columns the wall tool would wall off along the line being dragged, at ground level, each with
    /// whether a wall goes there (room, and goods enough by then); empty until a drag starts.
    /// </summary>
    public IReadOnlyList<(int X, int Y, int Z, bool Ok)> WallPreview => _wallPreview;
    public bool WallStarted => _wallDragging;
    /// <summary>Where each selected unit would stand in the line being dragged out with the right button (block coordinates; empty when none is).</summary>
    public IReadOnlyList<Vector3> FormationPreview => _formationPreview;
    /// <summary>The tech tree screen is showing.</summary>
    public bool TechTreeOpen { get; private set; }
    public bool Dragging => _dragging;
    public Rect2 DragRect => new Rect2(_pressPos, _mousePos - _pressPos).Abs();

    /// <summary>
    /// Test mode's place tool (see <see cref="TestPanel"/>): with <see cref="ToolMode.Test"/>, a left click on
    /// the map calls this with the column clicked and its ground level (the highest solid block under the
    /// cursor, or the ground under a tree there). It stays on until right click or Esc.
    /// </summary>
    public Action<int, int, int>? TestPlace { get; set; }
    /// <summary>What test mode's place tool puts down, for the tool hint.</summary>
    public string TestPlacing { get; private set; } = "";

    /// <summary>Starts test mode's place tool, placing what <paramref name="what"/> names (see <see cref="TestPlace"/>).</summary>
    public void StartTestPlace(string what)
    {
        SetTool(ToolMode.Test);
        TestPlacing = what;
        Changed?.Invoke();
    }

    /// <summary>Leaves whatever tool is on for plain selecting.</summary>
    public void StopTool() => SetTool(ToolMode.Select);

    /// <summary>Test mode: you play <paramref name="player"/> from now on (the selection is cleared).</summary>
    public void SwitchPlayer(int player)
    {
        LocalPlayer = player;
        SetTool(ToolMode.Select);
        SetSelection(Array.Empty<int>());
    }

    /// <summary>Raised whenever the selection or tool changes, so the HUD can refresh.</summary>
    public event Action? Changed;

    public void Init(Simulation sim, CameraRig rig, GameClock clock, HeightSlice slice, SelectionRenderer rings, FogOfWar fog)
    {
        _sim = sim;
        _rig = rig;
        _clock = clock;
        _slice = slice;
        _rings = rings;
        Fog = fog;
    }

    /// <summary>Fog of war as you see it: what shows, and the world as you know it.</summary>
    public FogOfWar Fog { get; private set; } = null!;

    /// <summary>The world as you know it (under fog of war, as you last saw it): what clicks hit.</summary>
    private VoxelWorld World => Fog.World;

    private readonly Dictionary<int, int> _selectedOwner = new(); // each selected unit's owner when last looked at

    /// <summary>
    /// Drops units and buildings that no longer exist, refreshes the units inside a box being dragged, and
    /// works out what the build or road tool would place under the cursor.
    /// </summary>
    public void UpdateFrame()
    {
        int before = _selected.Count;
        // Units that are gone, and other players' units that have gone out of sight.
        _selected.RemoveAll(id => _sim.Units.IndexOf(id) is var i && (i < 0 || !Fog.Shows(i)));
        // Units that changed hands while selected: taken prisoner (Units/PrisonerSystem.cs), won over or captured.
        // They are no longer the unit picked; one picked as it now stands stays.
        _selected.RemoveAll(id => _selectedOwner.TryGetValue(id, out int was) && _sim.Units.Owner[_sim.Units.IndexOf(id)] != was);
        _selectedOwner.Clear();
        foreach (int id in _selected) _selectedOwner[id] = _sim.Units.Owner[_sim.Units.IndexOf(id)];
        if (_selected.Count != before)
        {
            _selectedSet.Clear();
            _selectedSet.UnionWith(_selected);
            Changed?.Invoke();
        }
        if (SelectedBuilding != 0 && _sim.Buildings.Get(SelectedBuilding) == null)
        {
            SelectedBuilding = 0;
            Changed?.Invoke();
        }
        _preview.Clear();
        if (_dragging) UnitsInRect(DragRect, _preview);
        UpdateGhost();
        UpdateBlueprint();
        UpdateRoadPreview();
        UpdateDigPreview();
        UpdateZonePreview();
        UpdateAreaPreview();
        UpdateWallPreview();
        UpdateFormationPreview();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } mb:
                if (mb.Pressed)
                {
                    _mousePos = mb.Position;
                    switch (Tool)
                    {
                        case ToolMode.Terrain:
                            Dig(mb.Position);
                            return;
                        case ToolMode.Build:
                            PlaceBuilding(mb.ShiftPressed);
                            return;
                        case ToolMode.Blueprint:
                            PlaceBlueprint(mb.ShiftPressed);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Road:
                            RoadClick(mb.Position, mb.ShiftPressed);
                            return;
                        case ToolMode.Tunnel:
                            Tunnel(mb.Position, mb.ShiftPressed);
                            return;
                        case ToolMode.Dig:
                            DigStart(mb.Position);
                            return;
                        case ToolMode.Zone:
                            ZoneStart(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.PatrolArea:
                            AreaStart(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.ArmyGoal:
                            ArmyGoalAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.FleetGoal:
                            FleetGoalAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Wall or ToolMode.Bridge or ToolMode.Ramp or ToolMode.Ladder or ToolMode.Dam or ToolMode.EarthWall or ToolMode.IceBridge or ToolMode.Chasm or ToolMode.GrowForest or ToolMode.Flood or ToolMode.Fell or ToolMode.Prospect or ToolMode.Kindle or ToolMode.Stampede:
                            WallStart(mb.Position);
                            return;
                        case ToolMode.Gaze:
                            GazeAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.ShadowStep:
                            StepAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Darkness:
                            DarkAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.AllyCall:
                            AllyCallAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Power:
                            PowerAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.GrandSpell:
                            GrandSpellAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Slumber:
                            SleepAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Curse:
                            CurseAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Ward:
                            WardAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.CaveIn:
                            CaveInAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Undermine:
                            UndermineAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Sabotage:
                            SabotageAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.FairyPath:
                            PathAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Climb:
                            ClimbAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.CutRoad:
                            CutAt(mb.Position);
                            GetViewport().SetInputAsHandled();
                            return;
                        case ToolMode.Test:
                            if (GroundUnder(mb.Position, out int tx, out int ty, out int tz)) TestPlace?.Invoke(tx, ty - 1, tz);
                            GetViewport().SetInputAsHandled();
                            return;
                    }
                    _leftDown = true;
                    _dragging = false;
                    _pressPos = _mousePos = mb.Position;
                    if (mb.DoubleClick) SelectSameTypeOnScreen(mb.Position);
                }
                else if (Tool == ToolMode.Zone && _zoneDragging)
                {
                    _mousePos = mb.Position;
                    ZoneEnd();
                }
                else if (Tool == ToolMode.PatrolArea && _areaDragging)
                {
                    _mousePos = mb.Position;
                    AreaEnd(mb.ShiftPressed);
                }
                else if (Tool == ToolMode.Dig && _digDragging)
                {
                    _mousePos = mb.Position;
                    DigEnd(mb.ShiftPressed);
                }
                else if (Tool is ToolMode.Wall or ToolMode.Bridge or ToolMode.Ramp or ToolMode.Ladder or ToolMode.Dam or ToolMode.EarthWall or ToolMode.IceBridge or ToolMode.Chasm or ToolMode.GrowForest or ToolMode.Flood or ToolMode.Fell or ToolMode.Prospect or ToolMode.Kindle or ToolMode.Stampede && _wallDragging)
                {
                    _mousePos = mb.Position;
                    WallEnd(mb.ShiftPressed);
                }
                else if (_leftDown)
                {
                    _leftDown = false;
                    _mousePos = mb.Position;
                    if (Tool == ToolMode.SaveBlueprint) { if (_dragging) SaveBlueprintFrom(DragRect); }
                    else if (_dragging) BoxSelect(DragRect, mb.ShiftPressed);
                    else ClickSelect(mb.Position, mb.ShiftPressed);
                    _dragging = false;
                    _preview.Clear();
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb:
                _mousePos = mb.Position;
                if (Tool == ToolMode.Terrain) Place(mb.Position);
                else if (Tool != ToolMode.Select) SetTool(ToolMode.Select);
                else
                {
                    // The order waits for the release: a drag draws a formation line instead.
                    _rightDown = true;
                    _lineDragging = false;
                    _rightPos = mb.Position;
                    _rightCtrl = mb.CtrlPressed;
                    _rightAlt = mb.AltPressed;
                    _rightShift = mb.ShiftPressed;
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false } mb:
                _mousePos = mb.Position;
                if (!_rightDown) break;
                _rightDown = false;
                if ((_rightShift || mb.ShiftPressed) && QueueOrder(_rightPos, _rightCtrl || mb.CtrlPressed)) { }
                else if (_lineDragging) OrderLine(_rightPos, mb.Position, _rightCtrl || mb.CtrlPressed);
                else if (_rightAlt || mb.AltPressed) Patrol(_rightPos);
                else Order(_rightPos, _rightCtrl || mb.CtrlPressed);
                _lineDragging = false;
                _formationPreview.Clear();
                break;
            case InputEventMouseMotion mm:
                _mousePos = mm.Position;
                if (_leftDown && !_dragging && _mousePos.DistanceTo(_pressPos) > DragThreshold) _dragging = true;
                if (_rightDown && !_lineDragging && _mousePos.DistanceTo(_rightPos) > DragThreshold && OwnSelected().Count > 0)
                    _lineDragging = true;
                break;
            case InputEventKey { Pressed: true, Echo: false } key:
                HandleKey(key);
                break;
        }
    }

    private void HandleKey(InputEventKey key)
    {
        var code = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
        if (code >= Key.Key0 && code <= Key.Key9)
        {
            int g = (int)(code - Key.Key0);
            if (key.CtrlPressed) AssignGroup(g);
            else RecallGroup(g);
            return;
        }
        if (code == Key.C && key.ShiftPressed && !key.CtrlPressed)
        {
            ActionCam?.Toggle(); // Shift+C, before C places a farm
            GetViewport().SetInputAsHandled();
            return;
        }
        if (code == Key.B && key.ShiftPressed && !key.CtrlPressed)
        {
            ToggleBlueprints(); // Shift+B, before B places a barracks
            GetViewport().SetInputAsHandled();
            return;
        }
        if (code == Key.T && key.ShiftPressed && Tool == ToolMode.Blueprint && !key.CtrlPressed)
        {
            TurnBlueprint();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (code == Key.M && key.ShiftPressed && !key.CtrlPressed)
        {
            ToggleUndermine(); // Shift+M, before M places a smelter
            GetViewport().SetInputAsHandled();
            return;
        }
        if (code == Key.N && key.ShiftPressed && !key.CtrlPressed)
        {
            ToggleCaveIn(); // Shift+N, before N places a town hall
            GetViewport().SetInputAsHandled();
            return;
        }
        if (code == Key.O && key.ShiftPressed && !key.CtrlPressed)
        {
            ToggleDam(); // Shift+O, before O places a gate
            GetViewport().SetInputAsHandled();
            return;
        }
        foreach (var (buildKey, building) in BuildKeys)
        {
            if (buildKey == Key.None || code != buildKey || key.CtrlPressed) continue;
            StartBuild(building);
            GetViewport().SetInputAsHandled();
            return;
        }
        switch (key.Keycode)
        {
            case Key.A when key.CtrlPressed && key.ShiftPressed: TogglePowerAuto(); break;
            case Key.A when key.CtrlPressed: TogglePower(); break;
            case Key.L when key.ShiftPressed: ToggleGrowForest(); break;
            case Key.L when key.CtrlPressed: WeaveGlamour(); break;
            case Key.L: StartRoad(); break;
            case Key.Comma: Bloom(); break;
            case Key.Y when key.ShiftPressed: ToggleEarthWall(); break;
            case Key.Y when key.CtrlPressed: ToggleFlood(); break;
            case Key.Y: ToggleWall(); break;
            case Key.Apostrophe when key.ShiftPressed: ToggleIceBridge(); break;
            case Key.Apostrophe: ToggleBridge(); break;
            case Key.U:
                if (_sim.Buildings.Get(SelectedBuilding) is { Def.IsWall: true }) UpgradeSelected(stretch: !key.ShiftPressed);
                // Any other building with a bigger one to become: Ctrl+U, or U alone when it trains nothing.
                else if (_sim.Buildings.Get(SelectedBuilding) is { Def.Upgrade: not null } grows && !key.ShiftPressed
                         && (key.CtrlPressed || grows.Def.Trains.Length == 0))
                    UpgradeSelected(stretch: false);
                else if (key.ShiftPressed && _sim.Buildings.Get(SelectedBuilding) is { Def.Kind: BuildingKind.TownHall } hall)
                {
                    if (key.CtrlPressed) SetGovernor(NextFocus(hall));
                    else SetGovernorMode((GovernorMode)(((int)hall.GovernorMode + 1) % Enum.GetValues<GovernorMode>().Length));
                }
                else TrainAtSelected(null);
                break;
            case Key.J:
                if (key.CtrlPressed) TogglePriorities();
                else if (key.ShiftPressed) ToggleAutoAll();
                else ToggleAutoSelected();
                break;
            case Key.P when key.CtrlPressed: ToggleFairyPath(); break;
            case Key.P:
                if (key.ShiftPressed) ToggleRebuild();
                else ToggleRepeat();
                break;
            case Key.Tab: TogglePlanMode(); break;
            case Key.Delete or Key.Backspace: CancelSelectedPlan(); break;
            case Key.V when key.CtrlPressed: ToggleShieldWall(); break;
            case Key.C when key.CtrlPressed: BeatCharge(); break;
            case Key.E when key.CtrlPressed: RingBell(); break;
            case Key.M when key.CtrlPressed: Molt(); break;
            case Key.B when key.CtrlPressed: ThrowSmoke(); break;
            case Key.W when key.CtrlPressed: ForceMarch(); break;
            case Key.F when key.CtrlPressed && key.ShiftPressed: LightFirebrands(); break;
            case Key.F when key.CtrlPressed: ScatterCaltrops(); break;
            case Key.S when key.CtrlPressed: ToggleStampede(); break;
            case Key.G when key.CtrlPressed && key.ShiftPressed: ToggleGrandSpell(); break;
            case Key.H when key.CtrlPressed && key.ShiftPressed: ToggleGrandSpellAuto(); break;
            case Key.G when key.CtrlPressed: ToggleGaze(); break;
            case Key.H when key.CtrlPressed: ToggleShadowStep(); break;
            case Key.T when key.CtrlPressed: ToggleDarkness(); break;
            case Key.R when key.CtrlPressed: ToggleCurse(); break;
            case Key.Q when key.CtrlPressed: ToggleSlumber(); break;
            case Key.O when key.CtrlPressed: ToggleWard(); break;
            case Key.N when key.CtrlPressed: ToggleSabotage(); break;
            case Key.K when key.CtrlPressed: ToggleClimb(); break;
            case Key.D when key.CtrlPressed && key.ShiftPressed: DigIn(); break;
            case Key.D when key.CtrlPressed: ToggleCutRoad(); break;
            case Key.V when key.ShiftPressed: DefendTown(); break;
            case Key.V: CycleStance(); break;
            case Key.K when key.ShiftPressed: ToggleLadder(); break;
            case Key.K: ToggleTechTree(); break;
            case Key.Period when key.ShiftPressed: SelectNextIdleBuilding(); break;
            case Key.Period: SelectNextIdleWorker(); break;
            case Key.F2 when key.ShiftPressed: SelectTownGuard(); break;
            case Key.F2 when key.CtrlPressed: SelectScouts(); break;
            case Key.F9 when key.ShiftPressed: TogglePatrolArea(); break;
            case Key.F9: ToggleExplore(); break;
            case Key.F2: SelectArmy(); break;
            case Key.F6: ToggleEmpire(); break;
            case Key.F8: FormArmy(); break;
            case Key.Space: _clock.TogglePause(); break;
            case Key.Minus or Key.KpSubtract: _clock.Slower(); break;
            case Key.Equal or Key.Plus or Key.KpAdd: _clock.Faster(); break;
            case Key.Pagedown: _slice.Lower(SliceStartLevel()); break;
            case Key.Pageup: _slice.Raise(); break;
            case Key.Home: _slice.Off(); break;
            case Key.End: SliceToSelection(); break;
            case Key.T when TerrainTool:
                SetTool(Tool == ToolMode.Terrain ? ToolMode.Select : ToolMode.Terrain);
                break;
            case Key.X when key.CtrlPressed: ToggleFell(); break;
            case Key.I when key.CtrlPressed: ToggleKindle(); break;
            case Key.X when key.ShiftPressed: ToggleRamp(); break;
            case Key.X:
                SetTool(Tool == ToolMode.Tunnel ? ToolMode.Select : ToolMode.Tunnel);
                break;
            case Key.Z when key.CtrlPressed: ToggleProspect(); break;
            case Key.Z when key.ShiftPressed: ToggleChasm(); break;
            case Key.Z:
                ToggleDig();
                break;
            case Key.Bracketleft when Tool == ToolMode.Dig:
                ChangeDigDepth(-1);
                break;
            case Key.Bracketright when Tool == ToolMode.Dig:
                ChangeDigDepth(+1);
                break;
            case Key.Escape:
                if (TechTreeOpen) ToggleTechTree();
                else if (PrioritiesOpen) TogglePriorities();
                else if (EmpireOpen) ToggleEmpire();
                else if (BlueprintsOpen) ToggleBlueprints();
                else if (Tool != ToolMode.Select) SetTool(ToolMode.Select);
                else SetSelection(Array.Empty<int>());
                break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    /// <summary>Where the slice starts when first lowered: just above head height at the camera focus.</summary>
    /// <summary>
    /// The height slice cut just over the heads of your selected units (the highest of those underground, else of them
    /// all), so a band down in a tunnel or the deep caves is seen and ordered there as on the land: one key in place of
    /// many. With nothing of yours selected, the cut is just over the cave under the camera, if there is one. Pressed
    /// again with the cut already there, it turns the slice off.
    /// </summary>
    public void SliceToSelection()
    {
        int level = SelectionCutLevel();
        if (level < 0 || _slice.Level == level) _slice.Off();
        else _slice.Set(level);
        Changed?.Invoke();
    }

    /// <summary>The cut <see cref="SliceToSelection"/> makes, or -1 if there is nothing under the land to show.</summary>
    public int SelectionCutLevel()
    {
        var u = _sim.Units;
        int under = -1, any = -1;
        foreach (int id in OwnSelected())
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            any = Math.Max(any, u.Y[i]);
            if (VisionSystem.Covered(_sim.World, x, u.Y[i], z)) under = Math.Max(under, u.Y[i]);
        }
        int feet = under >= 0 ? under : any;
        if (feet < 0)
        {
            // Nothing selected: the highest open floor under the roof of the column the camera looks at.
            var focus = _rig.Position / ChunkMesher.BlockSize;
            int x = Math.Clamp(Mathf.FloorToInt(focus.X), 0, _sim.World.SizeX - 1);
            int z = Math.Clamp(Mathf.FloorToInt(focus.Z), 0, _sim.World.SizeZ - 1);
            int ground = Walk.GroundLevel(_sim.World, x, z);
            for (int y = ground - 3; y > 1; y--)
                if (_sim.World.Get(x, y, z) == BlockType.Air && BlockInfo.CanStandOn(_sim.World.Get(x, y - 1, z)) && _sim.World.Get(x, y + 1, z) == BlockType.Air)
                {
                    feet = y;
                    break;
                }
            if (feet < 0) return -1;
        }
        return feet + Walk.Clearance + 1;
    }

    private int SliceStartLevel()
    {
        var focus = _rig.Position / ChunkMesher.BlockSize;
        int x = Math.Clamp(Mathf.FloorToInt(focus.X), 0, _sim.World.SizeX - 1);
        int z = Math.Clamp(Mathf.FloorToInt(focus.Z), 0, _sim.World.SizeZ - 1);
        int ground = Walk.GroundLevel(_sim.World, x, z);
        return ground >= 0 ? ground + Walk.Clearance : _sim.World.SizeY / 2;
    }

    // ---- Selection ----

    private void ClickSelect(Vector2 screen, bool add)
    {
        int id = PickUnit(screen);
        if (id == 0)
        {
            var building = BuildingUnder(screen);
            if (building != null) SelectBuilding(building.Id);
            else if (CityUnder(screen) is { } city) SelectCity(city.Id);
            else if (!add) SetSelection(Array.Empty<int>());
            return;
        }
        bool own = OwnerOf(id) == LocalPlayer;
        if (add && own && _selected.Count > 0 && OwnerOf(_selected[0]) == LocalPlayer)
        {
            // Shift-click toggles one of your units in or out of the selection.
            var next = new List<int>(_selected);
            if (!next.Remove(id)) next.Add(id);
            SetSelection(next);
        }
        else SetSelection(new[] { id });
    }

    private void BoxSelect(Rect2 rect, bool add)
    {
        var inside = new List<int>();
        UnitsInRect(rect, inside);
        var next = new List<int>();
        if (add && _selected.Count > 0 && OwnerOf(_selected[0]) == LocalPlayer) next.AddRange(_selected);
        foreach (int id in inside)
            if (!next.Contains(id)) next.Add(id);
        if (next.Count > 0 || !add) SetSelection(next);
    }

    private void SelectSameTypeOnScreen(Vector2 screen)
    {
        int id = PickUnit(screen);
        if (id == 0 || OwnerOf(id) != LocalPlayer) return;
        int def = _sim.Units.Def[_sim.Units.IndexOf(id)];
        var all = new List<int>();
        UnitsInRect(GetViewport().GetVisibleRect(), all);
        all.RemoveAll(u => _sim.Units.Def[_sim.Units.IndexOf(u)] != def);
        SetSelection(all);
        _leftDown = false; // the release that follows is part of the double click, not a new selection
    }

    public void SetSelection(IReadOnlyList<int> ids)
    {
        _selected.Clear();
        _selectedSet.Clear();
        foreach (int id in ids)
            if (_sim.Units.Exists(id) && _selectedSet.Add(id)) _selected.Add(id);
        SelectedBuilding = 0;
        SelectedCity = 0;
        Changed?.Invoke();
    }

    public void SelectBuilding(int id)
    {
        _selected.Clear();
        _selectedSet.Clear();
        SelectedBuilding = _sim.Buildings.Get(id) != null ? id : 0;
        SelectedCity = 0;
        Changed?.Invoke();
    }

    public void SelectCity(int id)
    {
        _selected.Clear();
        _selectedSet.Clear();
        SelectedBuilding = 0;
        SelectedCity = _sim.Cities.Get(id) != null ? id : 0;
        Changed?.Invoke();
    }

    /// <summary>The unit drawn nearest to a screen point (within its size on screen), or 0.</summary>
    public int PickUnit(Vector2 screen)
    {
        var cam = _rig.Camera;
        var u = _sim.Units;
        float pixelsPerMetre = GetViewport().GetVisibleRect().Size.Y / (2f * Mathf.Tan(Mathf.DegToRad(cam.Fov) / 2f));
        float best = float.MaxValue;
        int bestId = 0;
        for (int i = 0; i < u.Count; i++)
        {
            // Those aboard a ship are picked as the ship.
            if (u.Aboard[i] != 0 || !_slice.Shows(u.Y[i]) || !Fog.Shows(i)) continue;
            var p = Centre(i);
            if (cam.IsPositionBehind(p)) continue;
            float depth = cam.GlobalPosition.DistanceTo(p);
            // A boat is drawn many times a unit's size (UnitModels.BoatScale): click anywhere on its hull.
            float size = _sim.Content.Units[u.Def[i]].IsBoat ? 4f : 0.5f;
            float radius = Mathf.Max(8f, size * pixelsPerMetre / depth);
            float d2 = cam.UnprojectPosition(p).DistanceSquaredTo(screen);
            if (d2 <= radius * radius && d2 < best)
            {
                best = d2;
                bestId = u.Id[i];
            }
        }
        return bestId;
    }

    /// <summary>Your units whose middle is drawn inside a screen rectangle, in id order (a city-state's guards and tribute left out).</summary>
    private void UnitsInRect(Rect2 rect, List<int> result)
    {
        var cam = _rig.Camera;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            // A city-state's guards and tribute caravans go about their own business: they are not boxed.
            // Nor are those aboard a ship: the ship is.
            if (u.Owner[i] != LocalPlayer || u.Town[i] != 0 || u.Aboard[i] != 0 || !_slice.Shows(u.Y[i])) continue;
            var p = Centre(i);
            if (cam.IsPositionBehind(p)) continue;
            if (rect.HasPoint(cam.UnprojectPosition(p))) result.Add(u.Id[i]);
        }
        result.Sort();
    }

    private Vector3 Centre(int i)
    {
        var u = _sim.Units;
        // Climbing, where it is drawn on its way (UnitRenderer.Climbs.cs).
        return (new Vector3(u.X[i].ToFloat(), u.Y[i] + 1f, u.Z[i].ToFloat()) + UnitRenderer.ShiftAt(_sim, i)) * ChunkMesher.BlockSize;
    }

    private int OwnerOf(int id) => _sim.Units.Owner[_sim.Units.IndexOf(id)];

    // ---- Orders ----

    private List<int> OwnSelected()
    {
        var own = new List<int>(_selected.Count);
        foreach (int id in _selected)
            if (_sim.Units.Exists(id) && OwnerOf(id) == LocalPlayer) own.Add(id);
        return own;
    }

    /// <summary>The selected units of yours that are workers, in id order.</summary>
    private List<int> OwnWorkers(List<int> own) => OwnWithRole(own, UnitRole.Worker);

    /// <summary>Those of the units with the role, in the same order.</summary>
    private List<int> OwnWithRole(List<int> own, UnitRole role)
    {
        var list = new List<int>(own.Count);
        foreach (int id in own)
            if (_sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]].Role == role) list.Add(id);
        return list;
    }

    /// <summary>The selected units of yours that are sappers, in id order.</summary>
    public List<int> OwnSappers() => OwnWithRole(OwnSelected(), UnitRole.Sapper);

    /// <summary>The selected workers of yours.</summary>
    public List<int> OwnWorkers() => OwnWorkers(OwnSelected());

    /// <summary>The selected units of yours that can cast the spell (mages), in id order.</summary>
    public List<int> OwnCasters(Spell spell = Spell.EarthWall)
    {
        var list = new List<int>();
        foreach (int id in OwnSelected())
            if (_sim.Spells.Has(_sim.Units.IndexOf(id), spell)) list.Add(id);
        return list;
    }

    /// <summary>
    /// A right click: on an enemy unit, attack it (units that cannot fight go to it); on a building of
    /// yours, workers build it, work it or unload there, and ranged units take posts on top of a wall they
    /// can stand on (the rest go to its door); on an enemy storehouse,
    /// capture it (burn it with Ctrl); on another enemy building, attack it; on a tree, bush, stone or ore,
    /// workers gather it (the rest go next to it); anywhere else, move there, or with Ctrl attack-move there.
    /// </summary>
    private void Order(Vector2 screen, bool ctrl)
    {
        var own = OwnSelected();
        if (own.Count == 0)
        {
            // Right click on a plan of yours starts it, with nobody selected too (automatic workers take it on).
            if (BuildingUnder(screen) is { Planned: true } plan && plan.Owner == LocalPlayer) StartPlan(plan, own);
            else Rally(screen);
            return;
        }
        float bs = ChunkMesher.BlockSize;
        int target = PickUnit(screen);
        // A click on someone aboard a ship is a click on the ship.
        if (target > 0 && _sim.Units.Aboard[_sim.Units.IndexOf(target)] is int ship and > 0 && _sim.Units.Exists(ship)) target = ship;
        if (target > 0 && OwnerOf(target) == LocalPlayer && IsBoat(target) && _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(target)]].Seats > 0)
        {
            // Your own ship: the rest of the selection walks aboard.
            var riders = own.FindAll(id => id != target && !IsBoat(id));
            if (riders.Count > 0)
            {
                var u = _sim.Units;
                int t = u.IndexOf(target);
                _sim.Schedule(_sim.Tick, new BoardCommand(LocalPlayer, riders.ToArray(), target));
                _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Work);
                return;
            }
        }
        if (target > 0 && OwnerOf(target) == LocalPlayer && _sim.Economy.Mendable(LocalPlayer, _sim.Units.IndexOf(target)))
        {
            // Your own damaged catapult or ram, with Craft guilds: the selected workers mend it (field repairs).
            var menders = OwnWorkers(own).FindAll(id => id != target);
            if (menders.Count > 0)
            {
                var u = _sim.Units;
                int t = u.IndexOf(target);
                _sim.Schedule(_sim.Tick, new MendCommand(LocalPlayer, menders.ToArray(), target));
                _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Work);
                own.RemoveAll(menders.Contains);
                if (own.Count == 0) return;
            }
        }
        if (target > 0 && IsBoat(target) && _sim.Truces.Hostile(LocalPlayer, OwnerOf(target)))
        {
            // An enemy boat: your ships and schooners grapple it and send their melee soldiers over to take it.
            var u = _sim.Units;
            var grapplers = own.FindAll(id => id != target && IsBoat(id) && _sim.Content.Units[u.Def[u.IndexOf(id)]].Seats > 0);
            if (grapplers.Count > 0)
            {
                int t = u.IndexOf(target);
                _sim.Schedule(_sim.Tick, new GrappleCommand(LocalPlayer, grapplers.ToArray(), target));
                _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Other);
                own.RemoveAll(grapplers.Contains);
                if (own.Count == 0) return;
            }
        }
        if (target > 0 && _sim.Monsters.CanBefriend(LocalPlayer, _sim.Units.IndexOf(target)))
        {
            // A wild beast, with Friends of the wood: the nearest selected druid goes to win it over with food, and the rest
            // of the selection holds off (blows would only rile it).
            var coaxers = own.FindAll(id => _sim.Monsters.CanCoax(_sim.Units.IndexOf(id)));
            if (coaxers.Count > 0)
            {
                var u = _sim.Units;
                int t = u.IndexOf(target);
                _sim.Schedule(_sim.Tick, new BefriendCommand(LocalPlayer, coaxers.ToArray(), target));
                _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Work);
                return;
            }
        }
        // A treasure chest out in the wilds: opened, or (one you know for a mimic) attacked (MonsterSystem.Mimics.cs).
        if (target <= 0 && ChestUnder(screen) is { } chest && OrderAtChest(own, chest)) return;
        if (target > 0 && OwnerOf(target) != LocalPlayer)
        {
            var u = _sim.Units;
            int t = u.IndexOf(target);
            // Units that cannot fight go to where the enemy stands instead.
            var fighters = own.FindAll(id => _sim.Content.Units[u.Def[u.IndexOf(id)]].CanAttack);
            if (fighters.Count > 0) _sim.Schedule(_sim.Tick, new AttackCommand(LocalPlayer, fighters.ToArray(), target));
            own.RemoveAll(fighters.Contains);
            if (own.Count > 0)
                _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, own.ToArray(), u.X[t].FloorToInt(), u.Z[t].FloorToInt(), u.Y[t]));
            _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Other);
            return;
        }
        var building = BuildingUnder(screen);
        if (building is { Def.IsBridge: true, State: BuildingState.Active } && ctrl)
        {
            // Ctrl+right click on a bridge (yours too): knock that column out, cutting the way across.
            var fighters = own.FindAll(id => _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]].CanAttack);
            if (fighters.Count > 0) _sim.Schedule(_sim.Tick, new AttackBuildingCommand(LocalPlayer, fighters.ToArray(), building.Id));
            _rings.ShowMarker(new Vector3(building.X + 0.5f, building.Y + 1, building.Z + 0.5f) * bs, SelectionRenderer.Other);
            return;
        }
        // A finished bridge is walked onto like ground, whoever built it.
        if (building != null && !(building.Def.IsBridge && building.State == BuildingState.Active))
        {
            OrderAtBuilding(own, building, ctrl);
            return;
        }
        if (CityUnder(screen) is { } city)
        {
            // Caravans trade there; the rest walk to where the click was.
            var caravans = OwnWithRole(own, UnitRole.Trader);
            if (caravans.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new TradeCommand(LocalPlayer, caravans.ToArray(), city.Id));
                _rings.ShowMarker(new Vector3(city.X + 0.5f, city.Y, city.Z + 0.5f) * bs, SelectionRenderer.Work);
                own.RemoveAll(caravans.Contains);
                if (own.Count == 0) return;
            }
        }
        if (DuskTreeUnder(screen))
        {
            // Battle priests heal the dusk tree (the Orcs' fighters hack it down) once its warden is gone.
            var tree = _sim.DuskTree;
            var u = _sim.Units;
            var tending = own.FindAll(id => tree.CanWork(u.IndexOf(id)));
            if (tending.Count > 0 && tree.CanUse(LocalPlayer, tending.ConvertAll(u.IndexOf)))
            {
                _sim.Schedule(_sim.Tick, new DuskTreeCommand(LocalPlayer, tending.ToArray()));
                _rings.ShowMarker(new Vector3(tree.X + 0.5f, tree.Y, tree.Z + 0.5f) * bs, SelectionRenderer.Work);
                own.RemoveAll(tending.Contains);
                if (own.Count == 0) return;
            }
        }
        if (RuinUnder(screen) is { } haunt && haunt.Haunted && _sim.Ruins.Guarded(haunt) && !haunt.Laid)
        {
            // A haunted ruin whose dead still walk: the selected unit nearest each dark wardfire goes to light it (the
            // shades can hardly be hurt until they burn), and the rest go on to fight at the ruin as a plain order does.
            own.RemoveAll(SendToWardfires(haunt, own).Contains);
            if (own.Count == 0) return;
        }
        if (RuinUnder(screen) is { } ruin && !_sim.Ruins.Guarded(ruin)) // a guarded vault: a plain order, at its guardians
        {
            // An old ruin nobody has searched yet: the selected units walk in and search it.
            var u = _sim.Units;
            var searching = own.FindAll(id => _sim.Ruins.CanSearch(u.IndexOf(id)));
            if (searching.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new SearchRuinCommand(LocalPlayer, searching.ToArray(), ruin.Index));
                _rings.ShowMarker(new Vector3(ruin.X + 0.5f, ruin.Y + 1, ruin.Z + 0.5f) * bs, SelectionRenderer.Work);
                own.RemoveAll(searching.Contains);
                if (own.Count == 0) return;
            }
        }
        if (CompanyUnder(screen) is { } company && _sim.Mercs.CanHire(LocalPlayer, company))
        {
            // A mercenary company's camp: hire it (it stands up and comes to defend your towns).
            _sim.Schedule(_sim.Tick, new HireCompanyCommand(LocalPlayer, company.Index));
            _rings.ShowMarker(new Vector3(company.X + 0.5f, company.Y, company.Z + 0.5f) * bs, SelectionRenderer.Work);
            Changed?.Invoke();
            return;
        }
        if (BandUnder(screen) is { } band)
        {
            // A lost band's camp: the selected units walk to the fire and talk the band round to join you.
            var u = _sim.Units;
            var talking = own.FindAll(id => _sim.Bands.CanTalk(u.IndexOf(id)));
            if (talking.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new WelcomeBandCommand(LocalPlayer, talking.ToArray(), band.Index));
                _rings.ShowMarker(new Vector3(band.X + 0.5f, band.Y, band.Z + 0.5f) * bs, SelectionRenderer.Work);
                own.RemoveAll(talking.Contains);
                if (own.Count == 0) return;
            }
        }
        if (ResourceUnder(screen, out int rx, out int ry, out int rz))
        {
            var workers = OwnWorkers(own);
            if (workers.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new GatherCommand(LocalPlayer, workers.ToArray(), rx, ry, rz));
                own.RemoveAll(workers.Contains);
                _rings.ShowMarker(new Vector3(rx + 0.5f, ry, rz + 0.5f) * bs, SelectionRenderer.Work);
                if (own.Count == 0) return;
            }
        }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        // Blood on the ground there: workers clean it up, and the blood around it.
        if (_sim.Blood.At(x, z) > 0 || BloodNear(x, z))
        {
            var cleaners = OwnWorkers(own);
            if (cleaners.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new CleanCommand(LocalPlayer, cleaners.ToArray(), x, z));
                own.RemoveAll(cleaners.Contains);
                _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * bs, SelectionRenderer.Work);
                if (own.Count == 0) return;
            }
        }
        // Both ends the same: they move there keeping their shape.
        _sim.Schedule(_sim.Tick, new FormationMoveCommand(LocalPlayer, own.ToArray(), x, z, x, z, ctrl, y));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * bs, ctrl ? SelectionRenderer.Other : SelectionRenderer.Own);
    }

    /// <summary>
    /// A Shift+right click (issue #378): the order goes to the end of the selected units' queues instead of replacing
    /// what they do. On an enemy unit, those that can fight queue an attack on it (the rest a move to where it stands);
    /// on an enemy building, an attack on it; on the ground, a move there (with Ctrl, an attack-move). False when the
    /// click was on anything else (a resource, your own building...), which is then ordered as a plain right click.
    /// </summary>
    private bool QueueOrder(Vector2 screen, bool ctrl)
    {
        var own = OwnSelected();
        if (own.Count == 0) return false;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        own.RemoveAll(IsBoat); // ships sail on plain orders only
        if (own.Count == 0) return false;
        var fighters = own.FindAll(id => _sim.Content.Units[u.Def[u.IndexOf(id)]].CanAttack);
        int target = PickUnit(screen);
        if (target > 0 && _sim.Units.Aboard[_sim.Units.IndexOf(target)] is int ship and > 0 && _sim.Units.Exists(ship)) target = ship;
        if (target > 0 && OwnerOf(target) != LocalPlayer)
        {
            int t = u.IndexOf(target);
            if (fighters.Count > 0)
                _sim.Schedule(_sim.Tick, new QueueOrderCommand(LocalPlayer, fighters.ToArray(), QueuedOrderKind.Attack, 0, 0, -1, target));
            own.RemoveAll(fighters.Contains);
            if (own.Count > 0)
                _sim.Schedule(_sim.Tick, new QueueOrderCommand(LocalPlayer, own.ToArray(), QueuedOrderKind.Move, u.X[t].FloorToInt(), u.Z[t].FloorToInt(), u.Y[t]));
            _rings.ShowMarker(new Vector3(u.X[t].ToFloat(), u.Y[t], u.Z[t].ToFloat()) * bs, SelectionRenderer.Other);
            return true;
        }
        if (target > 0) return false;
        var building = BuildingUnder(screen);
        if (building != null && !(building.Def.IsBridge && building.State == BuildingState.Active))
        {
            if (building.Owner == LocalPlayer || building.Planned || fighters.Count == 0) return false;
            _sim.Schedule(_sim.Tick, new QueueOrderCommand(LocalPlayer, fighters.ToArray(), QueuedOrderKind.AttackBuilding, 0, 0, -1, building.Id));
            _rings.ShowMarker(new Vector3(building.X + building.Def.SizeX / 2f, building.Y, building.Z + building.Def.SizeZ / 2f) * bs, SelectionRenderer.Other);
            return true;
        }
        if (CityUnder(screen) != null || DuskTreeUnder(screen) || RuinUnder(screen) != null || BandUnder(screen) != null
            || ResourceUnder(screen, out _, out _, out _)) return false;
        if (!GroundUnder(screen, out int x, out int y, out int z)) return true;
        _sim.Schedule(_sim.Tick, new QueueOrderCommand(LocalPlayer, own.ToArray(), ctrl ? QueuedOrderKind.AttackMove : QueuedOrderKind.Move, x, z, y));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * bs, ctrl ? SelectionRenderer.Other : SelectionRenderer.Own);
        return true;
    }

    /// <summary>
    /// An Alt+right click: the selected soldiers patrol between where they stand and the ground clicked
    /// (see <see cref="CombatSystem"/>); the rest of the selection, which cannot fight, just walks there.
    /// </summary>
    private void Patrol(Vector2 screen)
    {
        var own = OwnSelected();
        if (own.Count == 0) return;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        var fighters = own.FindAll(id => _sim.Content.Units[u.Def[u.IndexOf(id)]].CanAttack);
        // On one of your units or buildings: guard it.
        int ward = PickUnit(screen);
        if (ward > 0 && OwnerOf(ward) == LocalPlayer)
        {
            fighters.Remove(ward);
            if (fighters.Count == 0) return;
            _sim.Schedule(_sim.Tick, new GuardCommand(LocalPlayer, fighters.ToArray(), ward));
            int w = u.IndexOf(ward);
            _rings.ShowMarker(new Vector3(u.X[w].ToFloat(), u.Y[w], u.Z[w].ToFloat()) * bs, SelectionRenderer.Own);
            return;
        }
        if (BuildingUnder(screen) is { Planned: false } charge && charge.Owner == LocalPlayer)
        {
            if (fighters.Count == 0) return;
            _sim.Schedule(_sim.Tick, new GuardCommand(LocalPlayer, fighters.ToArray(), 0, charge.Id));
            _rings.ShowMarker(new Vector3(charge.X + charge.Def.SizeX / 2f, charge.Y, charge.Z + charge.Def.SizeZ / 2f) * bs, SelectionRenderer.Own);
            return;
        }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        if (fighters.Count > 0) _sim.Schedule(_sim.Tick, new PatrolCommand(LocalPlayer, fighters.ToArray(), x, z, y));
        own.RemoveAll(fighters.Contains);
        if (own.Count > 0) _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, own.ToArray(), x, z, y));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
    }

    /// <summary>
    /// A right click with your building that trains units selected (and no units): its rally point goes where the
    /// click was, and the units it trains walk there; a right click on the building itself clears it.
    /// </summary>
    private void Rally(Vector2 screen)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Trains.Length == 0 || b.Planned) return;
        if (BuildingUnder(screen) == b)
        {
            _sim.Schedule(_sim.Tick, new RallyCommand(LocalPlayer, b.Id, -1, -1));
            return;
        }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        _sim.Schedule(_sim.Tick, new RallyCommand(LocalPlayer, b.Id, x, z, y));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Own);
    }

    /// <summary>
    /// A right drag on the ground: the selected units line up along the line from where it started to where
    /// it ended (with Ctrl, attack-moving there). A drag that ends where it started is a plain right click.
    /// </summary>
    private void OrderLine(Vector2 from, Vector2 to, bool ctrl)
    {
        var own = OwnSelected();
        if (own.Count == 0) return;
        if (!GroundUnder(from, out int x1, out _, out int z1) || !GroundUnder(to, out int x2, out _, out int z2) || (x1 == x2 && z1 == z2))
        {
            Order(from, ctrl);
            return;
        }
        _sim.Schedule(_sim.Tick, new FormationMoveCommand(LocalPlayer, own.ToArray(), x1, z1, x2, z2, ctrl));
        int mx = (x1 + x2) / 2, mz = (z1 + z2) / 2;
        _rings.ShowMarker(new Vector3(mx + 0.5f, Walk.GroundLevel(World, mx, mz), mz + 0.5f) * ChunkMesher.BlockSize,
            ctrl ? SelectionRenderer.Other : SelectionRenderer.Own);
    }

    /// <summary>While a formation line is being dragged out: where each selected unit would stand on it.</summary>
    private void UpdateFormationPreview()
    {
        _formationPreview.Clear();
        if (!_lineDragging || Tool != ToolMode.Select) return;
        if (!GroundUnder(_rightPos, out int x1, out _, out int z1) || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        if (x1 == x2 && z1 == z2) return;
        var u = _sim.Units;
        var members = new List<Formations.Member>();
        foreach (int id in OwnSelected())
        {
            int i = u.IndexOf(id);
            var def = _sim.Content.Units[u.Def[i]];
            var rank = !def.CanAttack ? FormationRank.Support : def.IsRanged ? FormationRank.Ranged : FormationRank.Melee;
            members.Add(new Formations.Member(id, u.X[i], u.Z[i], rank));
        }
        if (members.Count == 0) return;
        var half = Fix64.Half;
        var slots = Formations.Line(members, Fix64.FromInt(x1) + half, Fix64.FromInt(z1) + half, Fix64.FromInt(x2) + half,
            Fix64.FromInt(z2) + half, out _, out _);
        foreach (var s in slots)
        {
            float sx = s.X.ToFloat(), sz = s.Z.ToFloat();
            _formationPreview.Add(new Vector3(sx, Walk.GroundLevel(World, (int)MathF.Floor(sx), (int)MathF.Floor(sz)), sz));
        }
    }

    private void OrderAtBuilding(List<int> own, Building b, bool burn)
    {
        float bs = ChunkMesher.BlockSize;
        var centre = new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f) * bs;
        // Siege towers clicked onto a wall, a gate or a tower (anyone's) roll up to its foot, where they let their bridge
        // down onto it (see EconomySystem.SiegeTowers.cs).
        var towers = own.FindAll(id => _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]].SiegeTower);
        if (towers.Count > 0)
        {
            _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, towers.ToArray(), b.X, b.Z));
            own.RemoveAll(towers.Contains);
            if (own.Count == 0)
            {
                _rings.ShowMarker(centre, SelectionRenderer.Work);
                return;
            }
        }
        if (b.Owner == LocalPlayer && b.Active)
        {
            // Your own dock: the fishing boats selected go fishing from it.
            var fishers = own.FindAll(id => IsFisher(id) && EconomySystem.FishesFrom(b, _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]]));
            if (fishers.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new FishCommand(LocalPlayer, fishers.ToArray(), b.Id));
                own.RemoveAll(fishers.Contains);
                if (own.Count == 0)
                {
                    _rings.ShowMarker(centre, SelectionRenderer.Work);
                    return;
                }
            }
            // And the schooners selected ship goods between their nearest dock and this one (see ShipGoodsCommand).
            var schooners = own.FindAll(IsSchooner);
            if (schooners.Count > 0 && _sim.Economy.IsDock(b))
            {
                _sim.Schedule(_sim.Tick, new ShipGoodsCommand(LocalPlayer, schooners.ToArray(), b.Id));
                own.RemoveAll(schooners.Contains);
                if (own.Count == 0)
                {
                    _rings.ShowMarker(centre, SelectionRenderer.Work);
                    return;
                }
            }
        }
        if (b.Def.Kind == BuildingKind.Totem && _sim.Cities.TownOfTotem(b) is { } city)
        {
            // A city-state's totem: caravans trade at the town, and soldiers attack it unless it is yours.
            var caravans = OwnWithRole(own, UnitRole.Trader);
            if (caravans.Count > 0) _sim.Schedule(_sim.Tick, new TradeCommand(LocalPlayer, caravans.ToArray(), city.Id));
            own.RemoveAll(caravans.Contains);
            if (own.Count == 0 || b.Owner == LocalPlayer)
            {
                _rings.ShowMarker(centre, SelectionRenderer.Work);
                return;
            }
        }
        if (b.Def.Kind == BuildingKind.TownHall && _sim.Economy.PartnerHall(LocalPlayer, b.Id) != null)
        {
            // A trade partner's town hall (see TradeDealSystem): caravans trade there; soldiers still attack it.
            var caravans = OwnWithRole(own, UnitRole.Trader);
            if (caravans.Count > 0) _sim.Schedule(_sim.Tick, new MarketCommand(LocalPlayer, caravans.ToArray(), b.Id));
            own.RemoveAll(caravans.Contains);
            if (own.Count == 0)
            {
                _rings.ShowMarker(centre, SelectionRenderer.Work);
                return;
            }
        }
        if (b.Owner != LocalPlayer)
        {
            var units = own.ToArray();
            _sim.Schedule(_sim.Tick, !b.Def.Raidable
                ? new AttackBuildingCommand(LocalPlayer, units, b.Id)
                : burn
                    ? new BurnCommand(LocalPlayer, units, b.Id)
                    : new CaptureCommand(LocalPlayer, units, b.Id));
            _rings.ShowMarker(centre, SelectionRenderer.Other);
            return;
        }
        if (b.Planned)
        {
            StartPlan(b, own);
            return;
        }
        var u = _sim.Units;
        // Tamed beasts sent to your finished beast pen go into it and are kept there (see CombatSystem.Stampede.cs).
        if (b.Owner == LocalPlayer && b.Active && b.Def.Pen != null)
        {
            var beasts = own.FindAll(id => _sim.Content.Units[u.Def[u.IndexOf(id)]].Pennable);
            if (beasts.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new PenCommand(LocalPlayer, beasts.ToArray(), b.Id));
                own.RemoveAll(beasts.Contains);
                if (own.Count == 0)
                {
                    _rings.ShowMarker(centre, SelectionRenderer.Work);
                    return;
                }
            }
        }
        // Workers sent to a building of yours marked to take down take it down (Craft guilds).
        if (b.Owner == LocalPlayer && b.Salvaging && b.Active)
        {
            var takers = OwnWorkers(own);
            if (takers.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new SalvageCommand(LocalPlayer, takers.ToArray(), b.Id));
                own.RemoveAll(takers.Contains);
            }
        }
        // Workers sent to a damaged building of yours repair it (every faction, no tech needed).
        var menders = new List<int>();
        if (b.Owner == LocalPlayer && !b.WantsBuilders && _sim.Economy.Repairable(b))
        {
            menders = OwnWorkers(own).FindAll(id => u.CarryAmount[u.IndexOf(id)] == 0 || !b.Def.Storage);
            if (menders.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new RepairCommand(LocalPlayer, menders.ToArray(), b.Id));
                own.RemoveAll(menders.Contains);
            }
        }
        var working = new List<int>();
        // Workers with something to do there: build the site, work the farm or smelter, unload at storage, or
        // go on supply duty at storage with supply rules (carts too).
        if (b.Owner == LocalPlayer)
            foreach (int id in OwnWorkers(own))
                if (b.WantsBuilders || b.Def.WorkerSlots > 0 || (b.Def.Storage && (u.CarryAmount[u.IndexOf(id)] > 0 || b.HasSupply && b.Active)))
                    working.Add(id);
        // Pack ponies run goods out to your sites, and to and from your workshops, smelters, quarries, mines and orchards.
        if (b.Owner == LocalPlayer && (b.State == BuildingState.Site
                || b.Active && (b.Def.Kind is BuildingKind.Workshop or BuildingKind.Smelter or BuildingKind.Orchard || b.Def.IsQuarry)))
            foreach (int id in OwnWithRole(own, UnitRole.Hauler))
                if (_sim.Content.Units[u.Def[u.IndexOf(id)]].Runs)
                    working.Add(id);
        // Carts unload at your storage, or take supply duty at storage with supply rules.
        if (b.Owner == LocalPlayer && b.Def.Storage && b.Active)
            foreach (int id in OwnWithRole(own, UnitRole.Hauler))
                if (u.CarryAmount[u.IndexOf(id)] > 0 || b.HasSupply)
                    working.Add(id);
        if (working.Count > 0) _sim.Schedule(_sim.Tick, new WorkCommand(LocalPlayer, working.ToArray(), b.Id));
        own.RemoveAll(working.Contains);
        // Archers and other ranged units sent at a wall of yours they can stand on take posts on top of it.
        if (b.Def.Walkway && b.Active)
        {
            var posted = own.FindAll(id => _sim.Economy.CanPost(u.IndexOf(id)));
            if (posted.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new PostCommand(LocalPlayer, posted.ToArray(), b.Id));
                own.RemoveAll(posted.Contains);
                working.AddRange(posted);
            }
        }
        if (own.Count > 0 && _sim.Economy.AccessSpot(b, out int ax, out int az, out int ay))
            _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, own.ToArray(), ax, az, ay));
        _rings.ShowMarker(centre, working.Count + menders.Count > 0 ? SelectionRenderer.Work : SelectionRenderer.Own);
    }

    /// <summary>
    /// Starts one of your plans: the workers among <paramref name="own"/> build it (with none, automatic workers
    /// may). If you cannot pay for it yet (or it no longer fits) nothing happens but a red marker.
    /// </summary>
    public void StartPlan(Building b, List<int>? own = null)
    {
        float bs = ChunkMesher.BlockSize;
        var centre = new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f) * bs;
        if (!b.Planned || b.Owner != LocalPlayer || _sim.Economy.CanStart(b) != PlaceResult.Ok)
        {
            _rings.ShowMarker(centre, SelectionRenderer.Other);
            return;
        }
        var workers = own != null ? OwnWorkers(own) : new List<int>();
        _sim.Schedule(_sim.Tick, new WorkCommand(LocalPlayer, workers.ToArray(), b.Id));
        _rings.ShowMarker(centre, SelectionRenderer.Work);
        Changed?.Invoke();
    }

    /// <summary>Starts the selected plan with the selected workers (the selected building's Start button).</summary>
    public void StartSelectedPlan()
    {
        if (_sim.Buildings.Get(SelectedBuilding) is { Planned: true } b) StartPlan(b, OwnSelected());
    }

    /// <summary>Removes the selected plan, if it is one of yours.</summary>
    public void CancelSelectedPlan()
    {
        if (_sim.Buildings.Get(SelectedBuilding) is not { Planned: true } b || b.Owner != LocalPlayer) return;
        _sim.Schedule(_sim.Tick, new CancelPlanCommand(LocalPlayer, b.Id));
        Changed?.Invoke();
    }

    public void TogglePlanMode()
    {
        PlanMode = !PlanMode;
        Changed?.Invoke();
    }

    /// <summary>The building whose blocks (or levelled site, or field, or plan) are under the cursor, or null.</summary>
    public Building? BuildingUnder(Vector2 screen) => SeenBuildingUnder(screen) is { } b && !Fog.Hidden(b) ? b : null; // not a hidden village's

    private Building? SeenBuildingUnder(Vector2 screen)
    {
        if (!VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _) || !Fog.HasSeen(hit.X, hit.Z)) return null;
        var b = _sim.Buildings.At(hit.X, hit.Y, hit.Z);
        if (b != null && !(b.Planned && b.Owner != LocalPlayer)) return b;
        // A site with nothing built yet, or a field: the ground under its footprint.
        b = _sim.Buildings.AtColumn(hit.X, hit.Z);
        if (b != null && b.Planned && b.Owner != LocalPlayer) return null; // others' plans are not seen
        return b != null && hit.Y >= b.Y - 2 && hit.Y < b.Y + Math.Max(b.Shape.Height, 1) ? b : null;
    }

    /// <summary>The city-state town whose square (ground or huts) is under the cursor, or null.</summary>
    public CityState? CityUnder(Vector2 screen)
    {
        if (!VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _) || !Fog.HasSeen(hit.X, hit.Z)) return null;
        var town = _sim.Cities.At(hit.X, hit.Z);
        return town != null && hit.Y >= town.Y - 2 && hit.Y <= town.Y + 5 ? town : null;
    }

    /// <summary>The old ruin under the cursor (its walls, floor or the stone fallen in it), if you have seen it and nobody has searched it yet.</summary>
    public AncientRuin? RuinUnder(Vector2 screen)
    {
        if (!VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _)) return null;
        var ruin = _sim.Ruins.At(hit.X, hit.Y, hit.Z);
        if (ruin is not { Searched: false }) return null;
        // A vault in the deep caves once you know of it (it is found from underground, not seen from above).
        return (ruin.Deep ? _sim.Ruins.Knows(LocalPlayer, ruin) : Fog.HasSeen(hit.X, hit.Z)) ? ruin : null;
    }

    /// <summary>
    /// The treasure chest under the cursor (one that still looks shut, within a column and a half of where the click lands, on
    /// ground you have seen), or null (see <c>MonsterSystem.Mimics.cs</c>).
    /// </summary>
    public TreasureChest? ChestUnder(Vector2 screen)
    {
        var mon = _sim.Monsters;
        if (mon.Chests.Count == 0 || !VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _)) return null;
        TreasureChest? best = null;
        float bestD = 1.6f * 1.6f;
        foreach (var c in mon.Chests)
        {
            if (!mon.LooksShut(c) || !Fog.HasSeen(c.X, c.Z)) continue;
            var (cx, cy, cz) = mon.ChestAt(c);
            if (Math.Abs(hit.Y - cy) > 2) continue;
            float dx = hit.X + 0.5f - cx.ToFloat(), dz = hit.Z + 0.5f - cz.ToFloat(), d = dx * dx + dz * dz;
            if (d < bestD) (best, bestD) = (c, d);
        }
        return best;
    }

    /// <summary>
    /// A right click on a chest: a chest you know for a mimic, the selected fighters attack it where it poses; any other, the
    /// selected units that can open it go and open it. False if none of them can do either.
    /// </summary>
    private bool OrderAtChest(List<int> own, TreasureChest chest)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        var (cx, cy, cz) = _sim.Monsters.ChestAt(chest);
        var at = new Vector3(cx.ToFloat(), cy, cz.ToFloat()) * bs;
        if (chest.IsMimic && chest.Knows(LocalPlayer))
        {
            var fighters = own.FindAll(id => _sim.Content.Units[u.Def[u.IndexOf(id)]].CanAttack);
            if (fighters.Count == 0) return false;
            _sim.Schedule(_sim.Tick, new AttackCommand(LocalPlayer, fighters.ToArray(), chest.Mimic));
            _rings.ShowMarker(at, SelectionRenderer.Other);
            return true;
        }
        var openers = own.FindAll(id => _sim.Ruins.CanSearch(u.IndexOf(id)));
        if (openers.Count == 0) return false;
        _sim.Schedule(_sim.Tick, new OpenChestCommand(LocalPlayer, openers.ToArray(), chest.Index));
        _rings.ShowMarker(at, SelectionRenderer.Work);
        return true;
    }

    /// <summary>The camp of a lost band still waiting under the cursor (its fire or the ground round it), if you have seen it.</summary>
    public LostBand? BandUnder(Vector2 screen)
    {
        if (_sim.Bands.Bands.Count == 0 || !VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _) || !Fog.HasSeen(hit.X, hit.Z)) return null;
        var band = _sim.Bands.At(hit.X, hit.Z);
        return band != null && hit.Y >= band.Y - 3 && hit.Y <= band.Y + 3 ? band : null;
    }

    /// <summary>True if the dusk tree (its wood, or its leaves once healed) is under the cursor.</summary>
    public bool DuskTreeUnder(Vector2 screen)
    {
        var tree = _sim.DuskTree;
        if (!tree.Exists || !VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _)) return false;
        var block = World.Get(hit.X, hit.Y, hit.Z);
        return (BlockInfo.IsDuskTree(block) || block == BlockType.DuskLeaves)
            && Math.Abs(hit.X - tree.X) <= 7 && Math.Abs(hit.Z - tree.Z) <= 7 && Fog.HasSeen(hit.X, hit.Z);
    }

    /// <summary>
    /// The block to gather under the cursor: a tree's trunk (also when the click hits its leaves), a berry
    /// bush, or stone, ore or coal.
    /// </summary>
    private bool ResourceUnder(Vector2 screen, out int x, out int y, out int z)
    {
        x = y = z = 0;
        var w = World;
        if (!VoxelRay.FromScreen(_rig.Camera, screen, w, HiddenFrom, out var hit, out _)) return false;
        var block = w.Get(hit.X, hit.Y, hit.Z);
        if (Harvest.Repeats(block))
        {
            (x, y, z) = (hit.X, hit.Y, hit.Z);
            return true;
        }
        if (!BlockInfo.IsLeaves(block)) return false;
        // The trunk holding up these leaves: the nearest wood below or beside them.
        long best = long.MaxValue;
        for (int dy = -5; dy <= 0; dy++)
        for (int dz = -2; dz <= 2; dz++)
        for (int dx = -2; dx <= 2; dx++)
        {
            if (!BlockInfo.IsTrunk(w.Get(hit.X + dx, hit.Y + dy, hit.Z + dz))) continue;
            long d = dx * dx + dz * dz + dy * dy;
            if (d >= best) continue;
            best = d;
            (x, y, z) = (hit.X + dx, hit.Y + dy, hit.Z + dz);
        }
        return best != long.MaxValue;
    }

    /// <summary>
    /// The standing spot under the cursor: on top of the block clicked (which can be a tunnel floor when
    /// the slice is on). A click on a tree means the ground beside it, not the canopy.
    /// </summary>
    private bool GroundUnder(Vector2 screen, out int x, out int y, out int z)
    {
        x = y = z = 0;
        var w = World;
        if (!VoxelRay.FromScreen(_rig.Camera, screen, w, HiddenFrom, out var hit, out _)) return false;
        (x, y, z) = (hit.X, hit.Y + 1, hit.Z);
        var block = w.Get(hit.X, hit.Y, hit.Z);
        if (!BlockInfo.IsLeaves(block) && !BlockInfo.IsTrunk(block) && !BlockInfo.IsDuskTree(block)) return true;
        for (int r = 0; r <= 3; r++)
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
            int gy = Walk.GroundLevel(w, hit.X + dx, hit.Z + dz);
            if (gy < 0 || !_slice.Shows(gy)) continue;
            (x, y, z) = (hit.X + dx, gy, hit.Z + dz);
            return true;
        }
        return true;
    }

    private int HiddenFrom => _slice.On ? _slice.Level : int.MaxValue;

    // ---- Control groups ----

    private void AssignGroup(int g)
    {
        _groups[g] = OwnSelected();
        _lastGroup = -1;
    }

    private void RecallGroup(int g)
    {
        if (_groups[g] is not { } group) return;
        group.RemoveAll(id => !_sim.Units.Exists(id));
        ulong now = Time.GetTicksMsec();
        if (g == _lastGroup && now - _lastGroupMs <= DoubleTapMs && group.Count > 0) CentreOn(group);
        _lastGroup = g;
        _lastGroupMs = now;
        SetSelection(group);
    }

    private void CentreOn(List<int> ids)
    {
        var sum = Vector3.Zero;
        foreach (int id in ids) sum += Centre(_sim.Units.IndexOf(id));
        var c = sum / ids.Count;
        _rig.Position = new Vector3(c.X, c.Y - ChunkMesher.BlockSize, c.Z);
    }

    // ---- Building, roads and training ----

    private void SetTool(ToolMode tool)
    {
        if (tool != Tool || tool is not (ToolMode.Wall or ToolMode.Bridge or ToolMode.Ramp or ToolMode.Ladder or ToolMode.Dam or ToolMode.EarthWall or ToolMode.IceBridge or ToolMode.Chasm or ToolMode.GrowForest or ToolMode.Flood or ToolMode.Fell or ToolMode.Prospect or ToolMode.Kindle or ToolMode.Stampede)) _wallDragging = false;
        Tool = tool;
        if (tool != ToolMode.Build) BuildDef = null;
        if (tool != ToolMode.Blueprint) PlacingBlueprint = null;
        _blueprintSpots.Clear();
        _blueprintPicked.Clear();
        if (tool != ToolMode.Road) _roadStarted = false;
        if (tool != ToolMode.Dig) _digDragging = false;
        if (tool != ToolMode.Zone) _zoneDragging = false;
        if (tool != ToolMode.PatrolArea) _areaDragging = false;
        if (tool != ToolMode.ArmyGoal) { _roadEnd = null; GeneralTool = false; }
        Ghost = default;
        _roadPreview.Clear();
        _digPreview.Clear();
        _zonePreview.Clear();
        _areaPreview.Clear();
        _wallPreview.Clear();
        Changed?.Invoke();
    }

    /// <summary>Starts placing a building (by definition id); the selected workers will build it.</summary>
    public void StartBuild(string building)
    {
        if (!_sim.Content.TryGetBuilding(building, out var def)) return;
        def = _sim.FactionOf(LocalPlayer).Own(def); // your faction's own in place of everyone's (B: the Deepfolk's brood chamber)
        SetTool(ToolMode.Build);
        BuildDef = def;
        Changed?.Invoke();
    }

    public void StartRoad() => SetTool(ToolMode.Road);

    /// <summary>
    /// Queues a unit at the selected building, if it is yours and trains that unit; with no unit given, the
    /// first one it trains.
    /// </summary>
    public void TrainAtSelected(string? unit)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Trains.Length == 0) return;
        unit ??= b.Def.Trains[0];
        if (Array.IndexOf(b.Def.Trains, unit) < 0) return;
        _sim.Schedule(_sim.Tick, new TrainCommand(LocalPlayer, b.Id, unit));
    }

    /// <summary>
    /// Upgrades the selected wall or gate of yours to its next tier: the whole stretch of that tier it stands
    /// in, as far as the goods go, or with <paramref name="stretch"/> off that column alone.
    /// </summary>
    public void UpgradeSelected(bool stretch)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || _sim.Economy.CanUpgrade(b) != PlaceResult.Ok) return;
        _sim.Schedule(_sim.Tick, new UpgradeCommand(LocalPlayer, System.Array.Empty<int>(), b.Id, stretch));
        _rings.ShowMarker(new Vector3(b.X + 0.5f, b.Y, b.Z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Work);
        Changed?.Invoke();
    }

    // ---- Automation ----

    /// <summary>The selected workers and caravans of yours find their own jobs (caravans their own trade routes); if they all do already, they stop.</summary>
    public void ToggleAutoSelected()
    {
        var own = OwnSelected();
        var workers = OwnWorkers(own);
        workers.AddRange(OwnWithRole(own, UnitRole.Trader));
        if (workers.Count == 0)
        {
            ToggleAutoCast(); // no workers: J switches the selected casters' auto-cast instead
            return;
        }
        bool on = false;
        foreach (int id in workers)
            if (!_sim.Units.Auto[_sim.Units.IndexOf(id)]) on = true;
        _sim.Schedule(_sim.Tick, new AutomateCommand(LocalPlayer, workers.ToArray(), on));
        Changed?.Invoke();
    }

    /// <summary>All your workers, and those you train from now on, find their own jobs; or none of them.</summary>
    public void ToggleAutoAll()
    {
        _sim.Schedule(_sim.Tick, new AutomateAllCommand(LocalPlayer, !_sim.Economy.AutoWorkers(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Your automatic workers take cover from danger, or no longer (see <see cref="TakeCoverCommand"/>).</summary>
    public void ToggleTakeCover()
    {
        _sim.Schedule(_sim.Tick, new TakeCoverCommand(LocalPlayer, !_sim.Automation.TakesCover(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Your governors research what their focus needs themselves, or only recommend it (see <see cref="GovernorResearchCommand"/>).</summary>
    public void ToggleGovernorResearch()
    {
        _sim.Schedule(_sim.Tick, new GovernorResearchCommand(LocalPlayer, !_sim.Automation.GovernorResearches(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Your automatic workers befriend beasts near your towns on their own, or no longer (see <see cref="AutoBefriendCommand"/>).</summary>
    public void ToggleAutoBefriend()
    {
        _sim.Schedule(_sim.Tick, new AutoBefriendCommand(LocalPlayer, !_sim.Economy.AutoBefriends(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Your destroyed buildings are put back where they stood, or no longer (see <see cref="RebuildCommand"/>).</summary>
    public void ToggleRebuild()
    {
        _sim.Schedule(_sim.Tick, new RebuildCommand(LocalPlayer, !_sim.Economy.Rebuilds(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>
    /// The rival's truce button (see <see cref="TruceSystem"/>): at peace, breaks the truce off (it ends after a
    /// warning); with your offer standing, takes it back; otherwise offers one, or accepts the rival's offer.
    /// </summary>
    public void Truce(int rival)
    {
        var truces = _sim.Truces;
        if (truces.AtPeace(LocalPlayer, rival) || truces.Offered(LocalPlayer, rival))
            _sim.Schedule(_sim.Tick, new EndTruceCommand(LocalPlayer, rival));
        else if (truces.CanOffer(LocalPlayer, rival))
            _sim.Schedule(_sim.Tick, new TruceCommand(LocalPlayer, rival));
        Changed?.Invoke();
    }

    /// <summary>
    /// The rival's trade deal button (see <see cref="TradeDealSystem"/>): with a deal, ends it; with your offer
    /// standing, takes it back; otherwise offers one, or accepts the rival's offer.
    /// </summary>
    public void Deal(int rival)
    {
        var deals = _sim.Deals;
        if (deals.Partners(LocalPlayer, rival) || deals.Offered(LocalPlayer, rival))
            _sim.Schedule(_sim.Tick, new EndTradeDealCommand(LocalPlayer, rival));
        else if (deals.CanOffer(LocalPlayer, rival))
            _sim.Schedule(_sim.Tick, new TradeDealCommand(LocalPlayer, rival));
        Changed?.Invoke();
    }

    /// <summary>You give up the match (see <see cref="SurrenderCommand"/>). The game runs on so that it ends at once.</summary>
    public void Surrender()
    {
        _sim.Schedule(_sim.Tick, new SurrenderCommand(LocalPlayer));
        _clock.SetSpeed(_clock.SpeedIndex, resume: true);
        Changed?.Invoke();
    }

    /// <summary>
    /// Gives the selected town hall of yours a governor with that focus, keeping its mode (On if it had none), or
    /// takes it away with <see cref="GovernorFocus.None"/> (see <see cref="GovernCommand"/>).
    /// </summary>
    public void SetGovernor(GovernorFocus focus)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Kind != BuildingKind.TownHall) return;
        SetGovernorOf(b.Id, focus);
    }

    /// <summary>
    /// Sets the selected town hall's governor to Off, Zones or On (see <see cref="GovernorMode"/>), keeping its
    /// focus; one turned on again gets back the focus it had, Growth the first time.
    /// </summary>
    public void SetGovernorMode(GovernorMode mode)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Kind != BuildingKind.TownHall) return;
        var focus = b.Governor != GovernorFocus.None ? b.Governor : _lastFocus.GetValueOrDefault(b.Id, GovernorFocus.Growth);
        if (b.Governor != GovernorFocus.None) _lastFocus[b.Id] = b.Governor;
        SendGovernorBlueprints();
        _sim.Schedule(_sim.Tick, new GovernCommand(LocalPlayer, b.Id, mode == GovernorMode.Off ? GovernorFocus.None : focus, mode));
        if (mode == GovernorMode.Off && Tool == ToolMode.Zone) SetTool(ToolMode.Select);
        Changed?.Invoke();
    }

    /// <summary>Turns the selected governed town hall's town defence off or on (see <see cref="TownDefenceCommand"/>).</summary>
    public void ToggleTownDefence()
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Kind != BuildingKind.TownHall) return;
        _sim.Schedule(_sim.Tick, new TownDefenceCommand(LocalPlayer, b.Id, b.TownDefenceOff));
        Changed?.Invoke();
    }

    /// <summary>The focus after the hall's (Growth, Army, Defence, then Growth again).</summary>
    private static GovernorFocus NextFocus(Building hall) => hall.Governor switch
    {
        GovernorFocus.Growth => GovernorFocus.Army,
        GovernorFocus.Army => GovernorFocus.Defence,
        _ => GovernorFocus.Growth,
    };

    // ---- Zone tool ----

    /// <summary>
    /// A Paint zones button: starts (or stops) dragging out zones of that kind for your governors (see
    /// <see cref="ZoneCommand"/>); <see cref="ZoneKind.None"/> rubs zones out. It stays on for the next zone.
    /// </summary>
    public void TogglePaintZone(ZoneKind kind)
    {
        if (Tool == ToolMode.Zone && PaintZone == kind) { SetTool(ToolMode.Select); return; }
        PaintZone = kind;
        if (Tool != ToolMode.Zone) SetTool(ToolMode.Zone);
        else Changed?.Invoke();
    }

    private void ZoneStart(Vector2 screen)
    {
        if (!GroundUnder(screen, out int x, out _, out int z)) return;
        (_zoneDragging, _zoneX, _zoneZ) = (true, x, z);
        Changed?.Invoke();
    }

    /// <summary>Letting go paints the zone out to the column under the cursor; the tool stays on for the next.</summary>
    private void ZoneEnd()
    {
        _zoneDragging = false;
        if (ZoneCorner(out int x2, out int z2))
        {
            _sim.Schedule(_sim.Tick, new ZoneCommand(LocalPlayer, PaintZone, _zoneX, _zoneZ, x2, z2));
            int y = Walk.GroundLevel(World, (_zoneX + x2) / 2, (_zoneZ + z2) / 2);
            _rings.ShowMarker(new Vector3((_zoneX + x2) / 2f + 0.5f, y, (_zoneZ + z2) / 2f + 0.5f) * ChunkMesher.BlockSize,
                SelectionRenderer.ZoneColor(PaintZone));
        }
        _zonePreview.Clear();
        Changed?.Invoke();
    }

    /// <summary>The column under the cursor, kept within <see cref="Zone.MaxSide"/> of where the drag started.</summary>
    private bool ZoneCorner(out int x2, out int z2)
    {
        x2 = z2 = 0;
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return false;
        int m = Zone.MaxSide - 1;
        x2 = Math.Clamp(x, _zoneX - m, _zoneX + m);
        z2 = Math.Clamp(z, _zoneZ - m, _zoneZ + m);
        return true;
    }

    private void UpdateZonePreview()
    {
        _zonePreview.Clear();
        if (Tool != ToolMode.Zone || !_zoneDragging || !ZoneCorner(out int x2, out int z2)) return;
        var w = World;
        for (int z = Math.Max(0, Math.Min(_zoneZ, z2)); z <= Math.Min(w.SizeZ - 1, Math.Max(_zoneZ, z2)); z++)
        for (int x = Math.Max(0, Math.Min(_zoneX, x2)); x <= Math.Min(w.SizeX - 1, Math.Max(_zoneX, x2)); x++)
            _zonePreview.Add((x, Walk.GroundLevel(w, x, z), z));
    }

    /// <summary>
    /// The town hall whose watch bell Ctrl+E rings: the selected one if it is your town hall, else your first one (see
    /// <see cref="RingBellCommand"/>). Null if you have none.
    /// </summary>
    public Building? BellHall() =>
        _sim.Buildings.Get(SelectedBuilding) is { Def.Kind: BuildingKind.TownHall } b && b.Owner == LocalPlayer ? b : _sim.Economy.TownHall(LocalPlayer);

    /// <summary>Rings the watch bell of <see cref="BellHall"/>, if you have Watch bell and it is not resting.</summary>
    public void RingBell()
    {
        var b = BellHall();
        if (!_sim.Combat.CanRing(LocalPlayer, b)) return;
        _sim.Schedule(_sim.Tick, new RingBellCommand(LocalPlayer, b!.Id));
        Changed?.Invoke();
    }

    /// <summary>The selected building of yours repeats its training, or stops.</summary>
    public void ToggleRepeat()
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Trains.Length == 0) return;
        _sim.Schedule(_sim.Tick, new RepeatCommand(LocalPlayer, b.Id, !b.Repeat));
        Changed?.Invoke();
    }

    /// <summary>Supply rule amounts, in the order a supply button steps through them.</summary>
    public static readonly int[] SupplySteps = { 0, 25, 50, 100, 200 };

    /// <summary>
    /// The selected storage building of yours keeps the next amount of a good (by <see cref="SupplySteps"/>,
    /// back to none after the last), or the one before with <paramref name="back"/>.
    /// </summary>
    /// <summary>The amounts the Keep in reserve buttons step through (see <see cref="ReserveCommand"/>).</summary>
    public static readonly int[] ReserveSteps = { 0, 50, 100, 200, 500 };

    /// <summary>Steps the good your automation keeps in reserve up (or, with <paramref name="back"/>, down), wrapping round.</summary>
    public void CycleReserve(Good good, bool back = false)
    {
        int now = _sim.Economy.Reserve(LocalPlayer, good), n = ReserveSteps.Length;
        int next = back ? ReserveSteps[n - 1] : ReserveSteps[0];
        if (back)
        {
            for (int k = n - 1; k >= 0; k--)
                if (ReserveSteps[k] < now) { next = ReserveSteps[k]; break; }
        }
        else
        {
            foreach (int step in ReserveSteps)
                if (step > now) { next = step; break; }
        }
        _sim.Schedule(_sim.Tick, new ReserveCommand(LocalPlayer, good, next));
        Changed?.Invoke();
    }

    public void CycleSupply(Good good, bool back = false)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || !b.Def.Storage || b.Planned) return;
        int now = b.Supply[(int)good], n = SupplySteps.Length;
        int next = back ? SupplySteps[n - 1] : SupplySteps[0]; // wraps round past either end
        if (back)
        {
            for (int k = n - 1; k >= 0; k--)
                if (SupplySteps[k] < now) { next = SupplySteps[k]; break; }
        }
        else
        {
            foreach (int step in SupplySteps)
                if (step > now) { next = step; break; }
        }
        _sim.Schedule(_sim.Tick, new SupplyCommand(LocalPlayer, b.Id, good, next));
        Changed?.Invoke();
    }

    /// <summary>
    /// Buys or sells lots of a good at the selected market of yours (see <see cref="ExchangeCommand"/>); with Shift held,
    /// five lots in one go.
    /// </summary>
    public void Exchange(Good good, bool buy)
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Market == null || !b.Active) return;
        int lots = Input.IsKeyPressed(Key.Shift) ? 5 : 1;
        _sim.Schedule(_sim.Tick, new ExchangeCommand(LocalPlayer, b.Id, good, buy, lots));
        Changed?.Invoke();
    }

    /// <summary>
    /// Trades a lot of an offer at the travelling fair (see <see cref="FairTradeCommand"/>), with Shift held five.
    /// </summary>
    public void FairTrade(int offer)
    {
        int lots = Input.IsKeyPressed(Key.Shift) ? 5 : 1;
        _sim.Schedule(_sim.Tick, new FairTradeCommand(LocalPlayer, offer, lots));
        Changed?.Invoke();
    }

    /// <summary>Market order levels (issue #433), in the order the buttons step through them: buy below, sell above, gold to keep.</summary>
    public static readonly int[] OrderBuySteps = { 0, 50, 100, 200, 400, 800 };
    public static readonly int[] OrderSellSteps = { 0, 200, 400, 800, 1500, 3000 };
    public static readonly int[] KeepGoldSteps = { 0, 50, 100, 200, 500, 1000 };

    /// <summary>The next level after <paramref name="now"/> in <paramref name="steps"/> (or the one before), wrapping round past either end.</summary>
    private static int NextStep(int[] steps, int now, bool back)
    {
        if (back)
        {
            for (int k = steps.Length - 1; k >= 0; k--)
                if (steps[k] < now) return steps[k];
            return steps[^1];
        }
        foreach (int step in steps)
            if (step > now) return step;
        return steps[0];
    }

    /// <summary>
    /// Steps the local player's standing market order for a good (see <see cref="MarketOrderCommand"/>): its buy level
    /// (<paramref name="buy"/>) or its sell level; for gold, the gold buy orders keep. A right click steps back.
    /// </summary>
    public void CycleMarketOrder(Good good, bool buy, bool back = false)
    {
        var econ = _sim.Economy;
        int buyNow = econ.BuyOrder(LocalPlayer, good), sellNow = econ.SellOrder(LocalPlayer, good);
        if (good == Good.Gold) (buyNow, sellNow) = (NextStep(KeepGoldSteps, buyNow, back), 0);
        else if (buy) buyNow = NextStep(OrderBuySteps, buyNow, back);
        else sellNow = NextStep(OrderSellSteps, sellNow, back);
        _sim.Schedule(_sim.Tick, new MarketOrderCommand(LocalPlayer, good, buyNow, sellNow));
        Changed?.Invoke();
    }

    /// <summary>The selected soldiers of yours take the stance after the first one's: aggressive, hold, retreat.</summary>
    public void CycleStance()
    {
        var soldiers = OwnSoldiers();
        if (soldiers.Count == 0) return;
        var next = (UnitStance)(((int)_sim.Units.Stance[_sim.Units.IndexOf(soldiers[0])] + 1) % 3);
        _sim.Schedule(_sim.Tick, new StanceCommand(LocalPlayer, soldiers.ToArray(), next));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can take up a shield wall (see <see cref="CombatSystem"/>), or stand in one.</summary>
    public List<int> OwnShieldWallers()
    {
        var list = new List<int>();
        foreach (int id in OwnSoldiers())
        {
            int i = _sim.Units.IndexOf(id);
            if (_sim.Units.ShieldWall[i] || _sim.Combat.CanShieldWall(i)) list.Add(id);
        }
        return list;
    }

    /// <summary>The selected building if it is a finished beast pen of yours (see <see cref="BuildingKind.Pen"/>), else null.</summary>
    public Building? SelectedPen() =>
        _sim.Buildings.Get(SelectedBuilding) is { Active: true, Def.Pen: not null } b && b.Owner == LocalPlayer ? b : null;

    /// <summary>The Stampede button and key (Ctrl+S): with your beast pen selected, drag the line its beasts run along.</summary>
    public void ToggleStampede()
    {
        if (Tool == ToolMode.Stampede) SetTool(ToolMode.Select);
        else if (SelectedPen() is { } pen && _sim.Combat.PenCount(pen.Id) > 0) SetTool(ToolMode.Stampede);
    }

    /// <summary>The selected building if it is a finished crystal lens of yours (see <see cref="BuildingKind.Lens"/>), else null.</summary>
    public Building? SelectedLens() =>
        _sim.Buildings.Get(SelectedBuilding) is { Active: true, Def.Lens: not null } b && b.Owner == LocalPlayer ? b : null;

    /// <summary>The Gaze button and key (Ctrl+G): with your crystal lens selected and ready, click where it looks.</summary>
    public void ToggleGaze()
    {
        if (Tool == ToolMode.Gaze) SetTool(ToolMode.Select);
        else if (SelectedLens() is { } lens && _sim.Economy.CanGaze(LocalPlayer, lens) == GazeResult.Ok) SetTool(ToolMode.Gaze);
    }

    /// <summary>The selected crystal lens gazes at the ground under the mouse; then the tool is put away.</summary>
    private void GazeAt(Vector2 screen)
    {
        if (SelectedLens() is { } lens && GroundUnder(screen, out int x, out _, out int z))
        {
            _sim.Schedule(_sim.Tick, new GazeCommand(LocalPlayer, lens.Id, x, z));
            Changed?.Invoke();
        }
        SetTool(ToolMode.Select);
    }

    /// <summary>The Let out button: the selected pen's beasts are let out, free to take orders.</summary>
    public void LetOut()
    {
        if (SelectedPen() is not { } pen || _sim.Combat.PenCount(pen.Id) == 0) return;
        _sim.Schedule(_sim.Tick, new UnpenCommand(LocalPlayer, pen.Id));
        Changed?.Invoke();
    }

    /// <summary>The columns along the stampede's line being dragged (the beasts run from the pen to its start, then along it).</summary>
    private void UpdateStampedePreview()
    {
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        int n = Math.Max(Math.Abs(x2 - _wallX), Math.Abs(z2 - _wallZ));
        for (int k = 0; k <= n; k++)
        {
            int x = n == 0 ? _wallX : _wallX + (int)Math.Round((x2 - _wallX) * k / (double)n);
            int z = n == 0 ? _wallZ : _wallZ + (int)Math.Round((z2 - _wallZ) * k / (double)n);
            int y = Walk.GroundLevel(_sim.World, x, z);
            if (y >= 1) _wallPreview.Add((x, y, z, true));
        }
    }

    /// <summary>The selected war drummers of yours (see <see cref="UnitDef.Drums"/>).</summary>
    public List<int> OwnDrummers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]].Drums == null);
        return list;
    }

    /// <summary>The selected war drummers that are ready beat the charge.</summary>
    public void BeatCharge()
    {
        var ready = OwnDrummers();
        ready.RemoveAll(id => !_sim.Combat.CanCharge(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ChargeCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can be pushed on a forced march (the Settlers' Forced march), ready or not.</summary>
    public List<int> OwnMarchers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanForceMarch(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected units that are ready set off on a forced march, keeping their orders.</summary>
    public void ForceMarch()
    {
        var ready = OwnMarchers();
        ready.RemoveAll(id => !_sim.Combat.ReadyToMarch(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ForcedMarchCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can carry a firebrand (see <see cref="FirebrandCommand"/>), lit or not.</summary>
    public List<int> OwnBrandBearers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !CombatSystem.CanBearBrand(_sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]]));
        return list;
    }

    /// <summary>The selected soldiers without a lit firebrand light one each, a wood apiece (not in the rain).</summary>
    public void LightFirebrands()
    {
        var unlit = OwnBrandBearers();
        unlit.RemoveAll(id => _sim.Combat.Brand(_sim.Units.IndexOf(id)));
        if (unlit.Count == 0) return;
        _sim.Schedule(_sim.Tick, new FirebrandCommand(LocalPlayer, unlit.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can throw smoke bombs (see <see cref="Rts.Sim.Content.TechEffectType.SmokeBombs"/>), ready or not.</summary>
    public List<int> OwnSmokers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanSmoke(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected units that are ready throw a smoke bomb at their feet (one to a cloud's worth of them).</summary>
    public void ThrowSmoke()
    {
        var ready = OwnSmokers();
        ready.RemoveAll(id => !_sim.Combat.ReadyToSmoke(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new SmokeCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The kind of field works the Dig in button throws up: null for whatever suits the enemy in sight.</summary>
    public FieldWorkKind? DigKind { get; private set; }

    /// <summary>The selected foot soldiers of yours that can dig in (see <c>CombatSystem.FieldWorks.cs</c>), ready or not.</summary>
    public List<int> OwnEntrenchers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanDig(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The Dig in button's kind goes on to the next: suited, stakes, trench, barricade, camp, and round again.</summary>
    public void CycleDigKind()
    {
        DigKind = DigKind switch
        {
            null => FieldWorkKind.Stakes,
            FieldWorkKind.Stakes => FieldWorkKind.Trench,
            FieldWorkKind.Trench => FieldWorkKind.Barricade,
            FieldWorkKind.Barricade => FieldWorkKind.Camp,
            _ => null,
        };
        Changed?.Invoke();
    }

    /// <summary>
    /// What the selected diggers would throw up and which way: the kind chosen, or with none the one that suits the enemy
    /// soldiers you see within <see cref="DigLook"/> columns of them; facing the middle of those, or with none in sight the
    /// way the camera looks.
    /// </summary>
    public (FieldWorkKind Kind, int X, int Z) DigPlan(List<int> diggers)
    {
        var u = _sim.Units;
        long mx = 0, mz = 0;
        foreach (int id in diggers)
        {
            int i = u.IndexOf(id);
            mx += u.X[i].FloorToInt();
            mz += u.Z[i].FloorToInt();
        }
        int cx = diggers.Count == 0 ? 0 : (int)(mx / diggers.Count), cz = diggers.Count == 0 ? 0 : (int)(mz / diggers.Count);
        long total = 0, riders = 0, ranged = 0, sx = 0, sz = 0, n = 0;
        for (int t = 0; t < u.Count; t++)
        {
            if (u.Hp[t] <= 0 || !_sim.Truces.Hostile(LocalPlayer, u.Owner[t]) || !_sim.Vision.SeesUnit(LocalPlayer, t)) continue;
            var def = _sim.Content.Units[u.Def[t]];
            if (!def.CanAttack || def.IsGame) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            if ((long)(tx - cx) * (tx - cx) + (long)(tz - cz) * (tz - cz) > (long)DigLook * DigLook) continue;
            long w = Math.Max(1, _sim.MaxHpOf(t));
            total += w;
            if (def.Role == UnitRole.Cavalry) riders += w;
            else if (def.IsRanged) ranged += w;
            sx += tx;
            sz += tz;
            n++;
        }
        var kind = DigKind ?? CombatSystem.SuitedWork(total, riders, ranged);
        if (n > 0) return (kind, (int)(sx / n), (int)(sz / n));
        // No enemy in sight: the way the camera looks.
        var look = -_rig.GlobalTransform.Basis.Z;
        look.Y = 0;
        if (look.LengthSquared() < 1e-4f) look = Vector3.Forward;
        look = look.Normalized();
        return (kind, cx + Mathf.RoundToInt(look.X * 12f), cz + Mathf.RoundToInt(look.Z * 12f));
    }

    /// <summary>How far (columns) from the diggers the Dig in button looks for the enemy to suit and face.</summary>
    public const int DigLook = 30;

    /// <summary>The selected foot soldiers that are ready dig in where they stand, facing the enemy (Ctrl+Shift+D).</summary>
    public void DigIn()
    {
        var ready = OwnEntrenchers();
        ready.RemoveAll(id => !_sim.Combat.ReadyToDig(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        var (kind, x, z) = DigPlan(ready);
        _sim.Schedule(_sim.Tick, new DigInCommand(LocalPlayer, ready.ToArray(), kind, x, z));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can scatter caltrops (see <see cref="Rts.Sim.Content.TechEffectType.Caltrops"/>), ready or not.</summary>
    public List<int> OwnScatterers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanCaltrop(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected units that are ready scatter caltrops at their feet (one patch to a spot), without stopping.</summary>
    public void ScatterCaltrops()
    {
        var ready = OwnScatterers();
        ready.RemoveAll(id => !_sim.Combat.ReadyToCaltrop(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new CaltropsCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that can weave illusions (see <see cref="Rts.Sim.Content.TechEffectType.Glamour"/>), ready or not.</summary>
    public List<int> OwnGlamourers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanGlamour(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected enchanters that are ready weave their illusions round them.</summary>
    public void WeaveGlamour()
    {
        var ready = OwnGlamourers();
        ready.RemoveAll(id => !_sim.Combat.ReadyToGlamour(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new GlamourCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected sappers of yours, who can mine under an enemy wall (see <see cref="Rts.Sim.Economy.Gallery"/>).</summary>
    public List<int> OwnMiners()
    {
        var list = OwnSelected();
        list.RemoveAll(id => _sim.Units.IndexOf(id) is int i && (i < 0 || _sim.Content.Units[_sim.Units.Def[i]].Role != UnitRole.Sapper));
        return list;
    }

    /// <summary>The enemy wall, gate or tower under the mouse if the selected sappers can mine under it, else null; false with nothing under the mouse.</summary>
    public Building? UndermineHere(out bool any)
    {
        var b = BuildingUnder(_mousePos);
        any = b != null;
        return b != null && _sim.Economy.Underminable(LocalPlayer, b) ? b : null;
    }

    /// <summary>The Undermine button and key (Shift+M): with sappers selected, click the enemy wall to mine under.</summary>
    public void ToggleUndermine()
    {
        if (Tool == ToolMode.Undermine) SetTool(ToolMode.Select);
        else if (OwnMiners().Count > 0) SetTool(ToolMode.Undermine);
    }

    /// <summary>
    /// The selected sappers go to dig a gallery under the enemy wall under the mouse, prop it and fire it (or join the one
    /// already being dug there); then the tool is put away. A wall they cannot mine keeps the tool out.
    /// </summary>
    private void UndermineAt(Vector2 screen)
    {
        var miners = OwnMiners();
        if (miners.Count == 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        var b = BuildingUnder(screen);
        if (b == null || !_sim.Economy.Underminable(LocalPlayer, b)) return;
        _sim.Schedule(_sim.Tick, new UndermineCommand(LocalPlayer, miners.ToArray(), b.X, b.Z));
        _rings.ShowMarker(new Vector3(b.X + 0.5f, b.Y, b.Z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected units of yours that can sabotage enemy buildings (see <see cref="Rts.Sim.Content.TechEffectType.Sabotage"/>), ready or not.</summary>
    public List<int> OwnSaboteurs()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Economy.CanSabotage(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected saboteurs of yours that are ready to set out.</summary>
    public List<int> ReadySaboteurs()
    {
        var list = OwnSaboteurs();
        list.RemoveAll(id => !_sim.Economy.ReadyToSabotage(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The building under the mouse if the selected saboteurs can wreck it, else null; false with nothing under the mouse.</summary>
    public Building? SabotageHere(out bool any)
    {
        var b = BuildingUnder(_mousePos);
        any = b != null;
        return b != null && _sim.Economy.Sabotageable(LocalPlayer, b) ? b : null;
    }

    /// <summary>The Sabotage button and key (Ctrl+N): with a ready saboteur selected, click the enemy building to wreck.</summary>
    public void ToggleSabotage()
    {
        if (Tool == ToolMode.Sabotage) SetTool(ToolMode.Select);
        else if (ReadySaboteurs().Count > 0) SetTool(ToolMode.Sabotage);
    }

    /// <summary>
    /// The ready saboteurs selected go to wreck the enemy building under the mouse; then the tool is put away. A building
    /// they cannot wreck keeps the tool out.
    /// </summary>
    private void SabotageAt(Vector2 screen)
    {
        var ready = ReadySaboteurs();
        if (ready.Count == 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        var b = BuildingUnder(screen);
        if (b == null || !_sim.Economy.Sabotageable(LocalPlayer, b)) return;
        _sim.Schedule(_sim.Tick, new SabotageCommand(LocalPlayer, ready.ToArray(), b.Id));
        _rings.ShowMarker(new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>
    /// The selected units of yours that could take the fairy paths (see <see cref="Rts.Sim.Content.TechEffectType.FairyPaths"/>):
    /// none without the tech or with fewer than two finished fairy rings.
    /// </summary>
    public List<int> OwnPathfarers()
    {
        var list = new List<int>();
        if (!_sim.Economy.HasFairyPaths(LocalPlayer)) return list;
        int rings = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && CombatSystem.IsFinishedRing(b)) rings++;
        if (rings < 2) return list;
        list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanTakePath(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected units (indexes) of yours standing by one of your fairy rings that could take the paths.</summary>
    private List<int> PathfarerIndexes()
    {
        var list = new List<int>();
        foreach (int id in OwnPathfarers()) list.Add(_sim.Units.IndexOf(id));
        return list;
    }

    /// <summary>Whether the selected units can take the fairy paths to the building under the mouse, and why not; null with no building there.</summary>
    public PathResult? PathHere()
    {
        var b = BuildingUnder(_mousePos);
        return b == null ? null : _sim.Combat.CheckFairyPath(LocalPlayer, PathfarerIndexes(), b);
    }

    /// <summary>The Fairy path button and key (Ctrl+P): with units that could take the paths selected, click the fairy ring to come out of.</summary>
    public void ToggleFairyPath()
    {
        if (Tool == ToolMode.FairyPath) SetTool(ToolMode.Select);
        else if (OwnPathfarers().Count > 0) SetTool(ToolMode.FairyPath);
    }

    /// <summary>
    /// The selected units standing by your fairy rings step through to the ring under the mouse; then the tool is put
    /// away. A building they cannot go to keeps the tool out.
    /// </summary>
    private void PathAt(Vector2 screen)
    {
        var units = PathfarerIndexes();
        if (units.Count == 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        var b = BuildingUnder(screen);
        if (b == null || _sim.Combat.CheckFairyPath(LocalPlayer, units, b) != PathResult.Ok) return;
        var ids = new int[units.Count];
        for (int k = 0; k < units.Count; k++) ids[k] = _sim.Units.Id[units[k]];
        _sim.Schedule(_sim.Tick, new FairyPathCommand(LocalPlayer, ids, b.Id));
        _rings.ShowMarker(new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected units of yours that can climb walls (see <see cref="Rts.Sim.Content.TechEffectType.WallClimbing"/>), free to or not.</summary>
    public List<int> OwnClimbers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Economy.CanClimb(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected climbers of yours that are free to climb now.</summary>
    public List<int> ReadyClimbers()
    {
        var list = OwnClimbers();
        list.RemoveAll(id => !_sim.Economy.ReadyToClimb(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// The climb the first ready climber selected would make to the spot under the mouse, or null if none; false in
    /// <paramref name="any"/> with nothing under the mouse.
    /// </summary>
    public EconomySystem.ClimbRoute? ClimbHere(out bool any)
    {
        any = GroundUnder(_mousePos, out int x, out _, out int z);
        var ready = ReadyClimbers();
        if (!any || ready.Count == 0) return null;
        int i = _sim.Units.IndexOf(ready[0]);
        var u = _sim.Units;
        return _sim.Economy.PlanClimb(x, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), out var r) ? r : null;
    }

    /// <summary>The Climb button and key (Ctrl+K): with a climber selected, click the top of a wall or cliff (or the ground under one) to climb to.</summary>
    public void ToggleClimb()
    {
        if (Tool == ToolMode.Climb) SetTool(ToolMode.Select);
        else if (ReadyClimbers().Count > 0) SetTool(ToolMode.Climb);
    }

    /// <summary>
    /// The ready climbers selected climb to the spot under the mouse, each up (or down) the face nearest it; then the tool
    /// is put away. A spot none can climb to keeps the tool out.
    /// </summary>
    private void ClimbAt(Vector2 screen)
    {
        var ready = ReadyClimbers();
        if (ready.Count == 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        var u = _sim.Units;
        bool any = false;
        foreach (int id in ready)
        {
            int i = u.IndexOf(id);
            if (_sim.Economy.PlanClimb(x, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), out _)) { any = true; break; }
        }
        if (!any) return;
        _sim.Schedule(_sim.Tick, new ClimbCommand(LocalPlayer, ready.ToArray(), x, z));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected units of yours that can cut roads (see <see cref="Rts.Sim.Content.TechEffectType.CutRoads"/>), ready or not.</summary>
    public List<int> OwnCutters()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Economy.CanCutRoads(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected cutters of yours that are ready to set out.</summary>
    public List<int> ReadyCutters()
    {
        var list = OwnCutters();
        list.RemoveAll(id => !_sim.Economy.ReadyToCutRoads(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// How many road blocks a cut at the spot under the mouse would tear up, or -1 if there is no road there; false in
    /// <paramref name="any"/> with nothing under the mouse.
    /// </summary>
    public int CutHere(out bool any)
    {
        any = GroundUnder(_mousePos, out int x, out _, out int z);
        if (!any || !_sim.Economy.FindRoad(x, z, out int rx, out int rz, out int ry)) return -1;
        return _sim.Economy.RoadsAround(rx, rz, ry);
    }

    /// <summary>The Cut road button and key (Ctrl+D): with a ready cutter selected, click a road to tear it up.</summary>
    public void ToggleCutRoad()
    {
        if (Tool == ToolMode.CutRoad) SetTool(ToolMode.Select);
        else if (ReadyCutters().Count > 0) SetTool(ToolMode.CutRoad);
    }

    /// <summary>
    /// The ready cutters selected go to tear up the road under the mouse; then the tool is put away. A spot with no road
    /// keeps the tool out.
    /// </summary>
    private void CutAt(Vector2 screen)
    {
        var ready = ReadyCutters();
        if (ready.Count == 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || !_sim.Economy.FindRoad(x, z, out int rx, out int rz, out int ry)) return;
        _sim.Schedule(_sim.Tick, new CutRoadCommand(LocalPlayer, ready.ToArray(), rx, rz));
        _rings.ShowMarker(new Vector3(rx + 0.5f, ry, rz + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected shadow casters of yours that can cast darkness (see <see cref="Rts.Sim.Content.TechEffectType.Darkness"/>), ready or not.</summary>
    public List<int> OwnDarkeners()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanDarken(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// Whether one of the selected shadow casters can cast darkness on the ground under the mouse, and if not why (the
    /// best reason among them); null with no ready caster selected or no ground under the mouse.
    /// </summary>
    public DarkResult? DarkHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        DarkResult? best = null;
        foreach (int id in OwnDarkeners())
        {
            int i = _sim.Units.IndexOf(id);
            if (!_sim.Combat.ReadyToDarken(i)) continue;
            var why = _sim.Combat.CanCastDarkness(i, x, z);
            if (why == DarkResult.Ok) return why;
            if (best == null || why == DarkResult.NoMana) best = why;
        }
        return best;
    }

    /// <summary>The Blinding dark button and key (Ctrl+T): with a ready shadow caster selected, click where the dark falls.</summary>
    public void ToggleDarkness()
    {
        if (Tool == ToolMode.Darkness) SetTool(ToolMode.Select);
        else if (OwnDarkeners().Exists(id => _sim.Combat.ReadyToDarken(_sim.Units.IndexOf(id)))) SetTool(ToolMode.Darkness);
    }

    /// <summary>
    /// The nearest ready shadow caster selected casts a pall of darkness on the ground under the mouse; then the tool is
    /// put away. A spot none can reach keeps the tool out.
    /// </summary>
    private void DarkAt(Vector2 screen)
    {
        var casters = OwnDarkeners();
        if (!casters.Exists(id => _sim.Combat.ReadyToDarken(_sim.Units.IndexOf(id))))
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || DarkHere() != DarkResult.Ok) return;
        _sim.Schedule(_sim.Tick, new DarknessCommand(LocalPlayer, casters.ToArray(), x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>Whether your faction's power can be called down on the ground under the mouse now, and if not why; null with no ground under it.</summary>
    public PowerResult? PowerHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        return _sim.Powers.CanCall(LocalPlayer, x, z);
    }

    /// <summary>The ground column under the mouse, if any (for the power's ring under the cursor).</summary>
    public bool MouseGround(out int x, out int y, out int z) => GroundUnder(_mousePos, out x, out y, out z);

    /// <summary>The faction power button and key (Ctrl+A): once it is charged, click where it comes down.</summary>
    public void TogglePower()
    {
        if (Tool == ToolMode.Power) SetTool(ToolMode.Select);
        else if (_sim.Powers.CanCall(LocalPlayer) == PowerResult.Ok) SetTool(ToolMode.Power);
    }

    /// <summary>Auto-cast for your faction's power (Ctrl+Shift+A): called down by itself on the biggest fight once charged.</summary>
    public void TogglePowerAuto()
    {
        _sim.Schedule(_sim.Tick, new PowerAutoCommand(LocalPlayer, !_sim.Powers.Auto(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Whether your grand spell can be worked on the ground under the mouse now, and if not why; null with no ground under it.</summary>
    public GrandSpellResult? GrandSpellHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        return _sim.GrandSpells.CanCast(LocalPlayer, x, z);
    }

    /// <summary>The grand spell button and key (Ctrl+Shift+G): with the mana and a caster, click where it lands.</summary>
    public void ToggleGrandSpell()
    {
        if (Tool == ToolMode.GrandSpell) SetTool(ToolMode.Select);
        else if (_sim.GrandSpells.CanCast(LocalPlayer) == GrandSpellResult.Ok) SetTool(ToolMode.GrandSpell);
    }

    /// <summary>Auto-cast for your grand spell (Ctrl+Shift+H): worked by itself on the biggest fight a caster of yours reaches.</summary>
    public void ToggleGrandSpellAuto()
    {
        _sim.Schedule(_sim.Tick, new GrandSpellAutoCommand(LocalPlayer, !_sim.GrandSpells.Auto(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>Your grand spell is worked on the ground under the mouse; then the tool is put away.</summary>
    private void GrandSpellAt(Vector2 screen)
    {
        if (_sim.GrandSpells.CanCast(LocalPlayer) != GrandSpellResult.Ok)
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || _sim.GrandSpells.CanCast(LocalPlayer, x, z) != GrandSpellResult.Ok) return;
        _sim.Schedule(_sim.Tick, new GrandSpellCommand(LocalPlayer, x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>Your power comes down on the ground under the mouse; then the tool is put away. A spot you do not see keeps it out.</summary>
    private void PowerAt(Vector2 screen)
    {
        if (_sim.Powers.CanCall(LocalPlayer) != PowerResult.Ok)
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || _sim.Powers.CanCall(LocalPlayer, x, z) != PowerResult.Ok) return;
        _sim.Schedule(_sim.Tick, new PowerCommand(LocalPlayer, x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected enchanters of yours that can cast an enchanted sleep (see <see cref="Rts.Sim.Content.TechEffectType.Slumber"/>), ready or not.</summary>
    public List<int> OwnSleepers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanSlumber(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// Whether one of the selected enchanters can cast a sleep on the ground under the mouse, and if not why (the best
    /// reason among them); null with no ready enchanter selected or no ground under the mouse.
    /// </summary>
    public SleepResult? SleepHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        SleepResult? best = null;
        foreach (int id in OwnSleepers())
        {
            int i = _sim.Units.IndexOf(id);
            if (!_sim.Combat.ReadyToSlumber(i)) continue;
            var why = _sim.Combat.CanCastSlumber(i, x, z);
            if (why == SleepResult.Ok) return why;
            if (best == null || why == SleepResult.NoMana) best = why;
        }
        return best;
    }

    /// <summary>The Enchanted sleep button and key (Ctrl+Q): with a ready enchanter selected, click where the sleep falls.</summary>
    public void ToggleSlumber()
    {
        if (Tool == ToolMode.Slumber) SetTool(ToolMode.Select);
        else if (OwnSleepers().Exists(id => _sim.Combat.ReadyToSlumber(_sim.Units.IndexOf(id)))) SetTool(ToolMode.Slumber);
    }

    /// <summary>
    /// The nearest ready enchanter selected casts a sleep on the ground under the mouse; then the tool is put away. A spot
    /// none can reach keeps the tool out.
    /// </summary>
    private void SleepAt(Vector2 screen)
    {
        var casters = OwnSleepers();
        if (!casters.Exists(id => _sim.Combat.ReadyToSlumber(_sim.Units.IndexOf(id))))
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || SleepHere() != SleepResult.Ok) return;
        _sim.Schedule(_sim.Tick, new SlumberCommand(LocalPlayer, casters.ToArray(), x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>What the last roaming boss put on the map (the hydra; in test mode the one placed) is doing, lower case, or "none".</summary>
    private string HydraState() =>
        _sim.Monsters.Lairs.LastOrDefault(l => l.Monster.Lair!.Rampage != null && !l.Cleared) is { } l ? l.Rampage.ToString().ToLowerInvariant() : "none";

    // The newest dragon still alive: its lair, the dragon and what it is doing (asleep on its hoard, awake at home,
    // marching, ravaging, returning, resting; grounded while brought down); none without one.
    private (Rts.Sim.Units.Lair Lair, int Unit)? Dragon() =>
        _sim.Monsters.Lairs.LastOrDefault(l => l.Monster.Dragon != null && !l.Cleared) is { } l && l.Pack.Count > 0
            && _sim.Units.IndexOf(l.Pack[0]) is int i and >= 0 ? (l, i) : null;

    // The newest kraken's state for print, or none.
    private string KrakenState() => _sim.Monsters.Krakens.LastOrDefault(k => !k.Done) is { } k ? k.State.ToString().ToLowerInvariant() : "none";

    // The newest kraken's hit points for print, or 0.
    private int KrakenHp() => _sim.Monsters.Krakens.LastOrDefault(k => !k.Done) is { } k && _sim.Units.IndexOf(k.Unit) is int i and >= 0 ? _sim.Units.Hp[i] : 0;

    private string DragonState() => Dragon() is not { } d ? "none"
        : _sim.Combat.Grounded(d.Unit) ? "grounded"
        : d.Lair.Sleeping ? "asleep"
        : d.Lair.Rampage.ToString().ToLowerInvariant();

    // What the newest pirate cove still raiding is doing: docked, boarding, hunting, landing, ashore or returning; none without one.
    private string PirateState() =>
        _sim.Monsters.Coves.LastOrDefault(c => !c.Done) is { } c ? c.State.ToString().ToLowerInvariant() : "none";

    /// <summary>The barrows not yet consecrated (MonsterSystem.Barrows.cs).</summary>
    private IEnumerable<Rts.Sim.Units.Lair> Barrows() => _sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Barrow != null && !l.Cleared);

    /// <summary>Barrow wights out walking on a town now.</summary>
    private int WalkingDead()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Monsters.WalkingDead(i)) n++;
        return n;
    }

    // The witch covens not yet cleared (MonsterSystem.Covens.cs).
    private IEnumerable<Rts.Sim.Units.Lair> Covens() => _sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Coven != null && !l.Cleared);
    // The necromancers' lairs not yet cleared (MonsterSystem.Necromancers.cs).
    private IEnumerable<Rts.Sim.Units.Lair> Necromancers() => _sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Necro != null && !l.Cleared);

    // The bandit hideouts not yet cleared (MonsterSystem.Bandits.cs).
    /// <summary>The units alive that fly (the harpies), by index.</summary>
    private IEnumerable<int> Flyers() => Enumerable.Range(0, _sim.Units.Count).Where(i => _sim.Content.Units[_sim.Units.Def[i]].Flies);
    private IEnumerable<int> Gargoyles() => Enumerable.Range(0, _sim.Units.Count).Where(i => _sim.Units.Hp[i] > 0 && _sim.Content.Units[_sim.Units.Def[i]].Stone != null);

    private IEnumerable<Rts.Sim.Units.Lair> Hideouts() => _sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Waylay != null && !l.Cleared);

    /// <summary>Monsters of the lairs that hunt by night (the werewolves) going after someone now.</summary>
    private int NightHunters()
    {
        int n = 0;
        foreach (var lair in _sim.Monsters.Lairs)
            if (lair.Monster.Lair!.Hunt > 0)
                foreach (int id in lair.Pack)
                    if (_sim.Units.IndexOf(id) is int i and >= 0 && _sim.Units.Target[i] != 0) n++;
        return n;
    }

    /// <summary>Units of anyone's asleep under an enchanted sleep (the Fey's).</summary>
    private int Sleeping()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.IsAsleep(i)) n++;
        return n;
    }

    /// <summary>The selected shadow casters of yours that can curse buildings (see <see cref="Rts.Sim.Content.TechEffectType.Curse"/>), ready or not.</summary>
    public List<int> OwnCursers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanCurseAtAll(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// Whether one of the selected shadow casters can curse the building under the mouse, and if not why (the best reason
    /// among them); null with no ready caster selected or no building under the mouse.
    /// </summary>
    public CurseResult? CurseHere()
    {
        var b = BuildingUnder(_mousePos);
        if (b == null) return null;
        CurseResult? best = null;
        foreach (int id in OwnCursers())
        {
            int i = _sim.Units.IndexOf(id);
            if (!_sim.Combat.ReadyToCurse(i)) continue;
            var why = _sim.Combat.CanCurse(i, b);
            if (why == CurseResult.Ok) return why;
            if (best == null || why is CurseResult.NoMana or CurseResult.NotRival or CurseResult.Cursed) best = why;
        }
        return best;
    }

    /// <summary>The Curse of ruin button and key (Ctrl+R): with a ready shadow caster selected, click the enemy building to curse.</summary>
    public void ToggleCurse()
    {
        if (Tool == ToolMode.Curse) SetTool(ToolMode.Select);
        else if (OwnCursers().Exists(id => _sim.Combat.ReadyToCurse(_sim.Units.IndexOf(id)))) SetTool(ToolMode.Curse);
    }

    /// <summary>
    /// The nearest ready shadow caster selected curses the enemy building under the mouse; then the tool is put away. A
    /// building none can curse keeps the tool out.
    /// </summary>
    private void CurseAt(Vector2 screen)
    {
        var casters = OwnCursers();
        if (!casters.Exists(id => _sim.Combat.ReadyToCurse(_sim.Units.IndexOf(id))))
        {
            SetTool(ToolMode.Select);
            return;
        }
        var b = BuildingUnder(screen);
        if (b == null || CurseHere() != CurseResult.Ok) return;
        _sim.Schedule(_sim.Tick, new CurseCommand(LocalPlayer, casters.ToArray(), b.Id));
        _rings.ShowMarker(new Vector3(b.X + b.Def.SizeX / 2f, b.Y, b.Z + b.Def.SizeZ / 2f) * ChunkMesher.BlockSize, SelectionRenderer.Other);
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected runesmiths of yours that can carve runes of warding (see <see cref="Rts.Sim.Content.TechEffectType.Ward"/>), ready or not.</summary>
    /// <summary>The selected units of yours with a spell auto-cast can cast for them (see <see cref="AutomationSystem.CanAutoCast"/>).</summary>
    public List<int> OwnAutoCasters()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Automation.CanAutoCast(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// The selected casters cast their targeted spells on their own, or only when told (see <see cref="AutoCastCommand"/>):
    /// on if any of them is off, else off.
    /// </summary>
    public void ToggleAutoCast()
    {
        var casters = OwnAutoCasters();
        if (casters.Count == 0) return;
        bool on = false;
        foreach (int id in casters)
            if (!_sim.Units.AutoCast[_sim.Units.IndexOf(id)]) on = true;
        _sim.Schedule(_sim.Tick, new AutoCastCommand(LocalPlayer, casters.ToArray(), on));
        Changed?.Invoke();
    }

    public List<int> OwnWarders()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanWard(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// Whether one of the selected runesmiths can carve a rune of warding on the ground under the mouse, and if not why
    /// (the best reason among them); null with no ready runesmith selected or no ground under the mouse.
    /// </summary>
    public WardResult? WardHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        WardResult? best = null;
        foreach (int id in OwnWarders())
        {
            int i = _sim.Units.IndexOf(id);
            if (!_sim.Combat.ReadyToWard(i)) continue;
            var why = _sim.Combat.CanCarveWard(i, x, z);
            if (why == WardResult.Ok) return why;
            if (best == null || why == WardResult.NoMana) best = why;
        }
        return best;
    }

    /// <summary>The Rune of warding button and key (Ctrl+O): with a ready runesmith selected, click where the rune is carved.</summary>
    public void ToggleWard()
    {
        if (Tool == ToolMode.Ward) SetTool(ToolMode.Select);
        else if (OwnWarders().Exists(id => _sim.Combat.ReadyToWard(_sim.Units.IndexOf(id)))) SetTool(ToolMode.Ward);
    }

    /// <summary>
    /// The nearest ready runesmith selected carves a rune of warding on the ground under the mouse; then the tool is put
    /// away. A spot none can reach keeps the tool out.
    /// </summary>
    private void WardAt(Vector2 screen)
    {
        var smiths = OwnWarders();
        if (!smiths.Exists(id => _sim.Combat.ReadyToWard(_sim.Units.IndexOf(id))))
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || WardHere() != WardResult.Ok) return;
        _sim.Schedule(_sim.Tick, new WardCommand(LocalPlayer, smiths.ToArray(), x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected sappers of yours that can bring down a roof (see <see cref="Rts.Sim.Content.TechEffectType.CaveIn"/>), ready or not.</summary>
    public List<int> OwnCollapsers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanBringDown(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>
    /// Whether one of the selected sappers can bring down the roof round the column under the mouse, and if not why (the
    /// best reason among them); null with no ready sapper selected or no ground under the mouse.
    /// </summary>
    public CaveInResult? CaveInHere()
    {
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        CaveInResult? best = null;
        foreach (int id in OwnCollapsers())
        {
            int i = _sim.Units.IndexOf(id);
            if (!_sim.Combat.ReadyToCaveIn(i)) continue;
            var why = _sim.Combat.CanCaveIn(i, x, z);
            if (why == CaveInResult.Ok) return why;
            if (best == null || why == CaveInResult.NoRoof) best = why;
        }
        return best;
    }

    /// <summary>The Bring down the roof button and key (Shift+N): with a ready sapper selected, click the stretch of tunnel to bring down.</summary>
    public void ToggleCaveIn()
    {
        if (Tool == ToolMode.CaveIn) SetTool(ToolMode.Select);
        else if (OwnCollapsers().Exists(id => _sim.Combat.ReadyToCaveIn(_sim.Units.IndexOf(id)))) SetTool(ToolMode.CaveIn);
    }

    /// <summary>
    /// The nearest ready sapper selected, standing clear, brings down the roof round the column under the mouse; then the tool
    /// is put away. A spot none can bring down keeps the tool out.
    /// </summary>
    private void CaveInAt(Vector2 screen)
    {
        var sappers = OwnCollapsers();
        if (!sappers.Exists(id => _sim.Combat.ReadyToCaveIn(_sim.Units.IndexOf(id))))
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || CaveInHere() != CaveInResult.Ok) return;
        _sim.Schedule(_sim.Tick, new CaveInCommand(LocalPlayer, sappers.ToArray(), x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>Units of anyone's standing warded on a rune of warding (the Dwarves' Runes of warding).</summary>
    /// <summary>Your units in a swarm frenzy (the Deepfolk's Swarm frenzy) this tick.</summary>
    private int FrenziedUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.FrenzyOf(i) > 0) n++;
        return n;
    }

    /// <summary>Enemy units the local player scents bleeding near their units in the water (the Reptilians' Blood in the water).</summary>
    private int ScentedUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.Scents(LocalPlayer, i)) n++;
        return n;
    }

    /// <summary>Enemy units numbed by venom now (the Reptilians' Numbing venom).</summary>
    private int NumbedUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] != LocalPlayer && _sim.Combat.IsNumbed(i)) n++;
        return n;
    }

    /// <summary>Units of yours standing in the water ready to roll a foe under (the Reptilians' Death roll).</summary>
    private int RollingUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.CanRoll(i)) n++;
        return n;
    }

    /// <summary>Units of yours moving by the trees, striding through the woods now (the Elves' Woodland stride).</summary>
    private int StridingUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Units.Order[i] != UnitOrder.Idle && _sim.Combat.Striding(i)) n++;
        return n;
    }

    /// <summary>Units of yours moving along their side's scent now (the Deepfolk's Pheromone trails).</summary>
    private int TrailingUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Units.Order[i] != UnitOrder.Idle && _sim.Combat.OnTrail(i)) n++;
        return n;
    }

    /// <summary>Units of yours in a blood rage now (the Orcs' Blood rage).</summary>
    private int RagingUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.Raging(i)) n++;
        return n;
    }

    /// <summary>Units of anyone's outlined in faerie fire now (the Fey's Faerie fire).</summary>
    private int GlowingUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.IsGlowing(i)) n++;
        return n;
    }

    /// <summary>Units of anyone's held by grasping roots now (the Elves' Grasping roots).</summary>
    private int EntangledUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.IsEntangled(i)) n++;
        return n;
    }

    /// <summary>Units of anyone's staggered by a hammer blow now (the Dwarves' Staggering blows).</summary>
    private int StaggeredUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.IsStaggered(i)) n++;
        return n;
    }

    /// <summary>Units of anyone's being eaten by acid now (the Deepfolk's Corrosive spit).</summary>
    private int CorrodedUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.IsCorroded(i)) n++;
        return n;
    }

    private int WardedUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.Warded(i)) n++;
        return n;
    }

    /// <summary>The selected shadow casters of yours that can step through the shadows (see <see cref="Rts.Sim.Content.TechEffectType.ShadowStep"/>), ready or not.</summary>
    public List<int> OwnSteppers()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanStep(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The first of the selected shadow casters that is ready to step, as a unit index, or -1.</summary>
    public int ReadyStepper()
    {
        foreach (int id in OwnSteppers())
        {
            int i = _sim.Units.IndexOf(id);
            if (_sim.Combat.ReadyToStep(i)) return i;
        }
        return -1;
    }

    /// <summary>
    /// Whether the selected units can step through the shadows to the ground under the mouse, and if not why; null with
    /// no ready caster selected or no ground under the mouse.
    /// </summary>
    public StepResult? StepHere()
    {
        int i = ReadyStepper();
        if (i < 0 || !GroundUnder(_mousePos, out int x, out _, out int z)) return null;
        return _sim.Combat.CanShadowStep(i, x, z);
    }

    /// <summary>The Shadow step button and key (Ctrl+H): with a ready shadow caster selected, click where they step to.</summary>
    public void ToggleShadowStep()
    {
        if (Tool == ToolMode.ShadowStep) SetTool(ToolMode.Select);
        else if (ReadyStepper() >= 0) SetTool(ToolMode.ShadowStep);
    }

    /// <summary>
    /// The selected units step through the shadows to the ground under the mouse, the first ready caster taking those
    /// round it; then the tool is put away. A spot they cannot step to keeps the tool out.
    /// </summary>
    private void StepAt(Vector2 screen)
    {
        int i = ReadyStepper();
        if (i < 0)
        {
            SetTool(ToolMode.Select);
            return;
        }
        if (!GroundUnder(screen, out int x, out _, out int z) || _sim.Combat.CanShadowStep(i, x, z) != StepResult.Ok) return;
        var ids = new List<int> { _sim.Units.Id[i] };
        foreach (int id in OwnSelected())
            if (id != _sim.Units.Id[i]) ids.Add(id);
        _sim.Schedule(_sim.Tick, new ShadowStepCommand(LocalPlayer, ids.ToArray(), x, z));
        Changed?.Invoke();
        SetTool(ToolMode.Select);
    }

    /// <summary>The selected units of yours that can molt (see <see cref="Rts.Sim.Content.TechEffectType.Molt"/>), hurt or not.</summary>
    public List<int> OwnMolters()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Combat.CanMolt(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The selected units that are hurt badly enough molt.</summary>
    public void Molt()
    {
        var ready = OwnMolters();
        ready.RemoveAll(id => !_sim.Combat.ReadyToMolt(_sim.Units.IndexOf(id)));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new MoltCommand(LocalPlayer, ready.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected line infantry raise their shield wall, or lower it if they all stand in one already.</summary>
    public void ToggleShieldWall()
    {
        var units = OwnShieldWallers();
        if (units.Count == 0) return;
        SetShieldWall(!units.TrueForAll(id => _sim.Units.ShieldWall[_sim.Units.IndexOf(id)]));
    }

    /// <summary>The selected line infantry raise (or lower) their shield wall.</summary>
    public void SetShieldWall(bool raise)
    {
        var units = OwnShieldWallers();
        if (units.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ShieldWallCommand(LocalPlayer, units.ToArray(), raise));
        Changed?.Invoke();
    }

    /// <summary>
    /// The governed town hall of yours nearest the selected soldiers (ties to the lowest id), or null: the one
    /// <see cref="DefendTown"/> hands them to.
    /// </summary>
    public Building? TownToDefend()
    {
        var soldiers = OwnSoldiers();
        if (soldiers.Count == 0) return null;
        int i = _sim.Units.IndexOf(soldiers[0]);
        int x = _sim.Units.X[i].FloorToInt(), z = _sim.Units.Z[i].FloorToInt();
        Building? best = null;
        int bestD = int.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer || b.Planned || b.Def.Kind != BuildingKind.TownHall || b.Governor == GovernorFocus.None) continue;
            int d = b.ColumnDistance(x, z);
            if (d < bestD) (best, bestD) = (b, d);
        }
        return best;
    }

    /// <summary>
    /// The selected soldiers join the town guard of your nearest governed town hall: they guard it, and the
    /// governor sends them after enemies anywhere in its town (the same as Alt+right click on the hall).
    /// </summary>
    public void DefendTown()
    {
        var hall = TownToDefend();
        if (hall == null) return;
        _sim.Schedule(_sim.Tick, new GuardCommand(LocalPlayer, OwnSoldiers().ToArray(), 0, hall.Id));
        float bs = ChunkMesher.BlockSize;
        _rings.ShowMarker(new Vector3(hall.X + hall.Def.SizeX / 2f, hall.Y, hall.Z + hall.Def.SizeZ / 2f) * bs, SelectionRenderer.Own);
        Changed?.Invoke();
    }

    /// <summary>The selected units of yours that fight and are not workers (the ones with a stance), in id order.</summary>
    public List<int> OwnSoldiers()
    {
        var result = OwnSelected();
        result.RemoveAll(id =>
        {
            var def = _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]];
            return !def.CanAttack || def.Role == UnitRole.Worker;
        });
        return result;
    }

    // ---- Evolution ----

    /// <summary>The selected units of yours that can take the form (they have the experience) do.</summary>
    public void EvolveSelected(string form)
    {
        if (!_sim.Content.TryGetUnit(form, out var def)) return;
        var ready = OwnSelected().FindAll(id => _sim.Evolution.CanEvolve(_sim.Units.IndexOf(id), def));
        if (ready.Count == 0) return;
        _sim.Schedule(_sim.Tick, new EvolveCommand(LocalPlayer, ready.ToArray(), def.Id));
        Changed?.Invoke();
    }

    /// <summary>
    /// The next choice of form for your units of a type to take on their own once they can, now and later:
    /// none, then each of its forms in turn, then none again.
    /// </summary>
    public void CycleAutoEvolve(string unit)
    {
        if (!_sim.Content.TryGetUnit(unit, out var def) || def.Forms.Count == 0) return;
        int next = 0;
        if (_sim.Evolution.AutoForm(LocalPlayer, def) is { } current)
            for (int k = 0; k < def.Forms.Count; k++)
                if (def.Forms[k] == current) next = k + 1;
        string? form = next < def.Forms.Count ? def.Forms[next].Id : null;
        _sim.Schedule(_sim.Tick, new AutoEvolveCommand(LocalPlayer, def.Id, form));
        Changed?.Invoke();
    }

    // ---- Hero skills ----

    /// <summary>The highest hero level among your heroes (for print), 0 with none.</summary>
    private int OwnHeroLevel()
    {
        int best = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer) best = Math.Max(best, _sim.Heroes.Level(i));
        return best;
    }

    /// <summary>How many of your heroes wait on a skill pick (for print).</summary>
    private int OwnHeroPick()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Heroes.PickLevel(i) > 0) n++;
        return n;
    }

    /// <summary>Your hero (a unit id) learns the skill it is offered now (see HeroSystem).</summary>
    public void LearnSkill(int hero, string skill)
    {
        _sim.Schedule(_sim.Tick, new LearnSkillCommand(LocalPlayer, hero, skill));
        Changed?.Invoke();
    }

    /// <summary>Turns the game's picking of your heroes' skills on or off.</summary>
    public void ToggleAutoSkills()
    {
        _sim.Schedule(_sim.Tick, new AutoSkillsCommand(LocalPlayer, !_sim.Heroes.Auto(LocalPlayer)));
        Changed?.Invoke();
    }

    /// <summary>
    /// The selected heroes of yours fight the next boldness on from the first one's: Steady, Bold, Cautious, Off, then
    /// Steady again (see "Hero tactics" in docs/rules.md).
    /// </summary>
    public void CycleHeroBoldness()
    {
        var u = _sim.Units;
        var heroes = Selected.Select(u.IndexOf).Where(i => i >= 0 && u.Owner[i] == LocalPlayer && _sim.Heroes.IsHero(i)).ToList();
        if (heroes.Count == 0) return;
        var next = u.Boldness[heroes[0]] switch
        {
            HeroBoldness.Steady => HeroBoldness.Bold,
            HeroBoldness.Bold => HeroBoldness.Cautious,
            HeroBoldness.Cautious => HeroBoldness.Off,
            _ => HeroBoldness.Steady,
        };
        _sim.Schedule(_sim.Tick, new HeroBoldnessCommand(LocalPlayer, heroes.Select(i => u.Id[i]).ToArray(), next));
        Changed?.Invoke();
    }

    // ---- Taming ----

    /// <summary>The selected units of yours that are beaten monsters waiting for your choice, in selection order.</summary>
    public List<int> OwnBeaten()
    {
        var result = OwnSelected();
        result.RemoveAll(id => !_sim.Units.Subdued[_sim.Units.IndexOf(id)] || _sim.Prisoners.Of(id) != null);
        return result;
    }

    // ---- Prisoners (Units/PrisonerSystem.cs) ----

    /// <summary>The selected prisoners you hold (<paramref name="ours"/> false) or the selected soldiers of yours held prisoner (true), in selection order.</summary>
    public List<int> SelectedPrisoners(bool ours)
    {
        var result = new List<int>();
        if (_sim.Prisoners.All.Count == 0) return result;
        foreach (int id in _selected)
            if (_sim.Prisoners.Of(id) is { } p && (ours ? p.From : p.Captor) == LocalPlayer) result.Add(id);
        return result;
    }

    /// <summary>Your choice for the selected prisoners you hold, or (ransom) buying back your own soldiers held prisoner.</summary>
    public void ChoosePrisoners(PrisonerChoice choice)
    {
        var ids = SelectedPrisoners(ours: false);
        if (choice == PrisonerChoice.Ransom) ids.AddRange(SelectedPrisoners(ours: true));
        if (ids.Count == 0) return;
        _sim.Schedule(_sim.Tick, new PrisonerCommand(LocalPlayer, ids.ToArray(), choice));
        Changed?.Invoke();
    }

    /// <summary>The selected beaten monsters of yours are recruited, or ridden by the nearest unit that can.</summary>
    public void TameSelected(TameChoice choice)
    {
        var beaten = OwnBeaten();
        if (beaten.Count == 0) return;
        _sim.Schedule(_sim.Tick, new TameCommand(LocalPlayer, beaten.ToArray(), choice));
        Changed?.Invoke();
    }

    /// <summary>
    /// The cleared, unused den nearest your selected units that your faction can use with them (one of them is
    /// near it), or null. See <see cref="MonsterSystem"/>.
    /// </summary>
    public Lair? UsableDen()
    {
        var own = OwnSelected();
        if (own.Count == 0 || !_sim.Monsters.HasPrizes(LocalPlayer)) return null;
        var indexes = new List<int>(own.Count);
        foreach (int id in own) indexes.Add(_sim.Units.IndexOf(id));
        foreach (var lair in _sim.Monsters.Lairs)
            if (_sim.Monsters.CanUseDen(LocalPlayer, lair, indexes)) return lair;
        return null;
    }

    /// <summary>Your selected units use the den near them for your faction's prize there (the Orcs put up a wolf lodge on a wolf den).</summary>
    public void UseDen()
    {
        if (UsableDen() is not { } lair) return;
        _sim.Schedule(_sim.Tick, new DenCommand(LocalPlayer, OwnSelected().ToArray(), lair.Id));
        Changed?.Invoke();
    }

    /// <summary>Columns from an old ruin within which a selected unit of yours offers to search it (the Search button).</summary>
    public const int RuinOfferRange = 24;

    /// <summary>
    /// The unsearched old ruin you have seen nearest your selected units, with one of them that can search it within
    /// <see cref="RuinOfferRange"/> columns, or null (see <see cref="RuinSystem"/>).
    /// </summary>
    public AncientRuin? NearRuin()
    {
        var own = OwnSelected();
        if (own.Count == 0) return null;
        var u = _sim.Units;
        AncientRuin? best = null;
        long bestD = long.MaxValue;
        foreach (var ruin in _sim.Ruins.Ruins)
        {
            if (ruin.Searched || (ruin.Deep ? !_sim.Ruins.Knows(LocalPlayer, ruin) : !Fog.HasSeen(ruin.X, ruin.Z))) continue;
            foreach (int id in own)
            {
                int i = u.IndexOf(id);
                if (!_sim.Ruins.CanSearch(i)) continue;
                if (ruin.Deep && Math.Abs(u.Y[i] - ruin.Y) > RuinSystem.FindHeight * 2) continue; // not from the land over it
                long dx = u.X[i].FloorToInt() - ruin.X, dz = u.Z[i].FloorToInt() - ruin.Z;
                if (Math.Abs(dx) > RuinOfferRange || Math.Abs(dz) > RuinOfferRange || dx * dx + dz * dz >= bestD) continue;
                best = ruin;
                bestD = dx * dx + dz * dz;
            }
        }
        return best;
    }

    /// <summary>
    /// Your selected units search the old ruin near them (see <see cref="NearRuin"/>); at a haunted ruin whose dead still walk,
    /// the one nearest each dark wardfire goes to stand by it and light it instead (see <see cref="LightWardfires"/>).
    /// </summary>
    public void SearchRuin()
    {
        if (NearRuin() is not { } ruin) return;
        if (ruin.Haunted && _sim.Ruins.Guarded(ruin))
        {
            LightWardfires(ruin);
            return;
        }
        var u = _sim.Units;
        var searching = OwnSelected().FindAll(id => _sim.Ruins.CanSearch(u.IndexOf(id)));
        if (searching.Count == 0) return;
        _sim.Schedule(_sim.Tick, new SearchRuinCommand(LocalPlayer, searching.ToArray(), ruin.Index));
        Changed?.Invoke();
    }

    /// <summary>
    /// For each of the haunted ruin's dark wardfires, the one of your selected units (that can search) nearest it walks to
    /// stand by it, where it kindles it (see <c>World/RuinSystem.Haunts.cs</c>); each unit goes to one fire at most.
    /// </summary>
    public void LightWardfires(AncientRuin ruin)
    {
        SendToWardfires(ruin, OwnSelected());
        Changed?.Invoke();
    }

    /// <summary>
    /// Of <paramref name="units"/>, the one (that can search) nearest each of the haunted ruin's dark wardfires walks to stand
    /// by it; returns the ones sent.
    /// </summary>
    private List<int> SendToWardfires(AncientRuin ruin, List<int> units)
    {
        var u = _sim.Units;
        var free = units.FindAll(id => _sim.Ruins.CanSearch(u.IndexOf(id)));
        var sent = new List<int>();
        float bs = ChunkMesher.BlockSize;
        foreach (var f in ruin.Wardfires)
        {
            if (f.Lit || free.Count == 0) continue;
            int best = 0;
            long bestD = long.MaxValue;
            for (int k = 0; k < free.Count; k++)
            {
                int i = u.IndexOf(free[k]);
                long dx = u.X[i].FloorToInt() - f.X, dz = u.Z[i].FloorToInt() - f.Z;
                if (dx * dx + dz * dz < bestD) (bestD, best) = (dx * dx + dz * dz, k);
            }
            _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, [free[best]], f.X, f.Z, f.Y));
            _rings.ShowMarker(new Vector3(f.X + 0.5f, f.Y, f.Z + 0.5f) * bs, SelectionRenderer.Work);
            sent.Add(free[best]);
            free.RemoveAt(best);
        }
        return sent;
    }

    /// <summary>
    /// The lost band still waiting, whose camp you have seen, nearest your selected units, with one of them that can
    /// talk to it within <see cref="RuinOfferRange"/> columns, or null (see <see cref="BandSystem"/>).
    /// </summary>
    public LostBand? NearBand()
    {
        var own = OwnSelected();
        if (own.Count == 0 || _sim.Bands.Bands.Count == 0) return null;
        var u = _sim.Units;
        LostBand? best = null;
        long bestD = long.MaxValue;
        foreach (var band in _sim.Bands.Bands)
        {
            if (band.Joined || !Fog.HasSeen(band.X, band.Z)) continue;
            foreach (int id in own)
            {
                int i = u.IndexOf(id);
                if (!_sim.Bands.CanTalk(i)) continue;
                long dx = u.X[i].FloorToInt() - band.X, dz = u.Z[i].FloorToInt() - band.Z;
                if (Math.Abs(dx) > RuinOfferRange || Math.Abs(dz) > RuinOfferRange || dx * dx + dz * dz >= bestD) continue;
                best = band;
                bestD = dx * dx + dz * dz;
            }
        }
        return best;
    }

    /// <summary>
    /// The mercenary company the Hire button is about (see <see cref="MercenarySystem"/>): one of yours that a selected unit
    /// serves in (to pay it on), or else the camp you have seen nearest your selected units within
    /// <see cref="RuinOfferRange"/> columns of one of them, or null.
    /// </summary>
    /// <summary>How near a camp (in columns) a selected unit brings up the Hire button: close, so an army marching by keeps its own panel.</summary>
    public const int CompanyOfferRange = 10;

    public MercCompany? NearCompany()
    {
        var own = OwnSelected();
        if (own.Count == 0 || _sim.Mercs.Companies.Count == 0) return null;
        var u = _sim.Units;
        foreach (int id in own)
            if (_sim.Mercs.Of(u.IndexOf(id)) is { State: Rts.Sim.Units.CompanyState.Hired } co && co.Holder == LocalPlayer) return co;
        MercCompany? best = null;
        long bestD = long.MaxValue;
        foreach (var co in _sim.Mercs.Companies)
        {
            if (!Fog.HasSeen(co.X, co.Z)) continue;
            foreach (int id in own)
            {
                int i = u.IndexOf(id);
                if (i < 0) continue;
                long dx = u.X[i].FloorToInt() - co.X, dz = u.Z[i].FloorToInt() - co.Z;
                if (Math.Abs(dx) > CompanyOfferRange || Math.Abs(dz) > CompanyOfferRange || dx * dx + dz * dz >= bestD) continue;
                best = co;
                bestD = dx * dx + dz * dz;
            }
        }
        return best;
    }

    /// <summary>Hires (or pays on) the company the Hire button is about (see <see cref="NearCompany"/>).</summary>
    public void HireCompany()
    {
        if (NearCompany() is not { } co || !_sim.Mercs.CanHire(LocalPlayer, co)) return;
        _sim.Schedule(_sim.Tick, new HireCompanyCommand(LocalPlayer, co.Index));
        Changed?.Invoke();
    }

    /// <summary>The camp of a mercenary company under the cursor (its fire or the ground round it), if you have seen it.</summary>
    public MercCompany? CompanyUnder(Vector2 screen)
    {
        if (_sim.Mercs.Companies.Count == 0 || !VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _) || !Fog.HasSeen(hit.X, hit.Z)) return null;
        var co = _sim.Mercs.At(hit.X, hit.Z);
        return co != null && hit.Y >= co.Y - 3 && hit.Y <= co.Y + 3 ? co : null;
    }

    /// <summary>Your selected units talk round the lost band near them (see <see cref="NearBand"/>).</summary>
    public void WelcomeBand()
    {
        if (NearBand() is not { } band) return;
        var u = _sim.Units;
        var talking = OwnSelected().FindAll(id => _sim.Bands.CanTalk(u.IndexOf(id)));
        if (talking.Count == 0) return;
        _sim.Schedule(_sim.Tick, new WelcomeBandCommand(LocalPlayer, talking.ToArray(), band.Index));
        Changed?.Invoke();
    }

    /// <summary>
    /// The open quest you have not taken whose giver you have seen nearest your selected units, with one of them that can
    /// hear it out within <see cref="RuinOfferRange"/> columns, or null (see <see cref="QuestSystem"/>).
    /// </summary>
    public Quest? NearQuest()
    {
        var own = OwnSelected();
        if (own.Count == 0 || _sim.Quests.Quests.Count == 0) return null;
        var u = _sim.Units;
        Quest? best = null;
        long bestD = long.MaxValue;
        foreach (var q in _sim.Quests.Quests)
        {
            if (!q.Open || q.Has(LocalPlayer) || !Fog.HasSeen(q.X, q.Z)) continue;
            foreach (int id in own)
            {
                int i = u.IndexOf(id);
                if (!_sim.Bands.CanTalk(i)) continue;
                long dx = u.X[i].FloorToInt() - q.X, dz = u.Z[i].FloorToInt() - q.Z;
                if (Math.Abs(dx) > RuinOfferRange || Math.Abs(dz) > RuinOfferRange || dx * dx + dz * dz >= bestD) continue;
                best = q;
                bestD = dx * dx + dz * dz;
            }
        }
        return best;
    }

    /// <summary>The selected units walk to the nearest giver (see <see cref="NearQuest"/>) and hear the quest out.</summary>
    public void HearQuest()
    {
        if (NearQuest() is not { } q) return;
        var u = _sim.Units;
        var going = OwnSelected().FindAll(id => _sim.Bands.CanTalk(u.IndexOf(id)));
        if (going.Count == 0) return;
        _sim.Schedule(_sim.Tick, new MoveCommand(LocalPlayer, going.ToArray(), q.X + 1, q.Z, q.Y));
        _rings.ShowMarker(new Vector3(q.X + 0.5f, q.Y, q.Z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Work);
        Changed?.Invoke();
    }

    /// <summary>The camera looks at the quest's goal as you know it (see <see cref="QuestSystem.Goal"/>).</summary>
    public void FocusQuest(Quest q)
    {
        var (x, y, z) = _sim.Quests.Goal(q, LocalPlayer);
        FocusAt(x, y, z);
    }

    /// <summary>The selected unit of yours that bears the Dusk Staff, or 0.</summary>
    public int StaffSelected()
    {
        foreach (int id in OwnSelected())
            if (_sim.DuskTree.HasStaff(_sim.Units.IndexOf(id))) return id;
        return 0;
    }

    /// <summary>The Dusk Staff's bearer, if selected, uses Dusk Bloom (key ,): every ally near it heals.</summary>
    public void Bloom()
    {
        int id = StaffSelected();
        if (id == 0 || !_sim.DuskTree.CanBloom(_sim.Units.IndexOf(id))) return;
        _sim.Schedule(_sim.Tick, new BloomCommand(LocalPlayer, new[] { id }));
        Changed?.Invoke();
    }

    /// <summary>Your beaten monsters, in id order.</summary>
    public List<int> AllBeaten()
    {
        var u = _sim.Units;
        var ids = new List<int>();
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && u.Subdued[i] && _sim.Prisoners.Of(u.Id[i]) == null) ids.Add(u.Id[i]);
        ids.Sort();
        return ids;
    }

    /// <summary>
    /// Selects your next beaten monster and centres the camera on it, so that you choose for each in turn:
    /// the one after the beaten monster selected now, in id order, or the first. (A box around several
    /// selects them all, to choose for all of them at once.)
    /// </summary>
    public void SelectNextBeaten()
    {
        var ids = AllBeaten();
        if (ids.Count == 0) return;
        int next = _selected.Count == 1 ? ids.IndexOf(_selected[0]) + 1 : 0;
        var one = new List<int> { ids[next % ids.Count] };
        SetSelection(one);
        CentreOn(one);
    }

    // ---- Idle workers and alerts ----

    /// <summary>
    /// Selects your next worker with nothing to do and centres the camera on it: the one after the idle worker
    /// selected now, in id order, or the first (see <see cref="EconomySystem.IdleWorkers"/>).
    /// </summary>
    public void SelectNextIdleWorker()
    {
        var ids = _sim.Economy.IdleWorkers(LocalPlayer);
        if (ids.Count == 0) return;
        int next = 0;
        if (_selected.Count == 1)
        {
            next = ids.Count;
            for (int k = 0; k < ids.Count && next == ids.Count; k++)
                if (ids[k] > _selected[0]) next = k;
        }
        var one = new List<int> { ids[next % ids.Count] };
        SetSelection(one);
        CentreOn(one);
    }

    /// <summary>
    /// Selects your next building that could train but trains nothing and centres the camera on it: the one after
    /// the building selected now, in id order, or the first (see <see cref="EconomySystem.IdleBuildings"/>).
    /// </summary>
    public void SelectNextIdleBuilding()
    {
        var ids = _sim.Economy.IdleBuildings(LocalPlayer);
        if (ids.Count == 0) return;
        int next = 0;
        if (SelectedBuilding != 0)
        {
            next = ids.Count;
            for (int k = 0; k < ids.Count && next == ids.Count; k++)
                if (ids[k] > SelectedBuilding) next = k;
        }
        var b = _sim.Buildings.Get(ids[next % ids.Count]);
        if (b == null) return;
        if (EmpireOpen) EmpireOpen = false; // out of the way of the building
        LookAt((b.X + b.MaxX) / 2, b.Y, (b.Z + b.MaxZ) / 2);
        SelectBuilding(b.Id);
    }

    /// <summary>
    /// Selects every combat unit you own, leaving workers, caravans and the town guard out (see <see cref="CombatSystem.ArmyUnits"/>).
    /// Does nothing if you have none, so the selection you had stays.
    /// </summary>
    public void SelectArmy()
    {
        var ids = _sim.Combat.ArmyUnits(LocalPlayer);
        if (ids.Count > 0) SetSelection(ids);
    }

    /// <summary>
    /// Selects your soldiers set to defend a town (see <see cref="CombatSystem.TownDefenders"/>). Does nothing if
    /// you have none, so the selection you had stays.
    /// </summary>
    public void SelectTownGuard()
    {
        var ids = _sim.Combat.TownDefenders(LocalPlayer);
        if (ids.Count > 0) SetSelection(ids);
    }

    /// <summary>
    /// Selects your scouts: units exploring or patrolling an area (see <see cref="CombatSystem.Scouts"/>). Does nothing
    /// if you have none, so the selection you had stays.
    /// </summary>
    public void SelectScouts()
    {
        var ids = _sim.Combat.Scouts(LocalPlayer);
        if (ids.Count > 0) SetSelection(ids);
    }

    // ---- Scouts (issue #345, rules in #320) ----

    /// <summary>
    /// The selected units of yours that can be sent scouting, in id order: every unit that fights on land, leaving
    /// workers, traders, carts and boats out (as <see cref="ExploreCommand"/> does).
    /// </summary>
    public List<int> OwnScoutable()
    {
        var result = OwnSelected();
        result.RemoveAll(id =>
        {
            var def = _sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]];
            return !def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat;
        });
        return result;
    }

    /// <summary>True if there are selected units that can scout and every one of them is on the order.</summary>
    public bool AllScouting(CombatOrder order)
    {
        var ids = OwnScoutable();
        return ids.Count > 0 && ids.TrueForAll(id => _sim.Units.Combat[_sim.Units.IndexOf(id)] == order);
    }

    /// <summary>
    /// The Explore button and F9: the selected soldiers explore on their own (see <see cref="ExploreCommand"/>), or,
    /// if they all explore already, stop where they are and join the army again.
    /// </summary>
    public void ToggleExplore()
    {
        var ids = OwnScoutable();
        if (ids.Count == 0) return;
        if (Tool == ToolMode.PatrolArea) SetTool(ToolMode.Select);
        _sim.Schedule(_sim.Tick, AllScouting(CombatOrder.Explore)
            ? new StopCommand(LocalPlayer, ids.ToArray())
            : new ExploreCommand(LocalPlayer, ids.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>
    /// The Patrol an area button and Shift+F9: starts (or stops) the tool that marks out an area for the selected
    /// soldiers to patrol (see <see cref="PatrolAreaCommand"/>). If they all patrol an area already, it stops them
    /// instead, and they join the army again.
    /// </summary>
    public void TogglePatrolArea()
    {
        if (Tool == ToolMode.PatrolArea) { SetTool(ToolMode.Select); return; }
        var ids = OwnScoutable();
        if (ids.Count == 0) return;
        if (AllScouting(CombatOrder.PatrolArea))
        {
            _sim.Schedule(_sim.Tick, new StopCommand(LocalPlayer, ids.ToArray()));
            Changed?.Invoke();
            return;
        }
        SetTool(ToolMode.PatrolArea);
    }

    private void AreaStart(Vector2 screen)
    {
        if (!GroundUnder(screen, out int x, out _, out int z)) return;
        (_areaDragging, _areaX, _areaZ) = (true, x, z);
        Changed?.Invoke();
    }

    /// <summary>Letting go sends the selected soldiers to patrol the area out to the column under the cursor (Shift keeps the tool).</summary>
    private void AreaEnd(bool keep)
    {
        _areaDragging = false;
        var ids = OwnScoutable();
        if (ids.Count > 0 && GroundUnder(_mousePos, out int x2, out _, out int z2))
        {
            _sim.Schedule(_sim.Tick, new PatrolAreaCommand(LocalPlayer, ids.ToArray(), _areaX, _areaZ, x2, z2));
            int y = Walk.GroundLevel(World, (_areaX + x2) / 2, (_areaZ + z2) / 2);
            _rings.ShowMarker(new Vector3((_areaX + x2) / 2f + 0.5f, y, (_areaZ + z2) / 2f + 0.5f) * ChunkMesher.BlockSize,
                SelectionRenderer.PatrolRoute);
        }
        _areaPreview.Clear();
        if (!keep) SetTool(ToolMode.Select);
        else Changed?.Invoke();
    }

    private void UpdateAreaPreview()
    {
        _areaPreview.Clear();
        if (Tool != ToolMode.PatrolArea || !_areaDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        AreaEdge(World, _areaX, _areaZ, x2, z2, _areaPreview);
    }

    /// <summary>The columns round the edge of the area between two corners (kept on the map), at ground level, into <paramref name="into"/>.</summary>
    public static void AreaEdge(VoxelWorld w, int ax, int az, int bx, int bz, List<(int X, int Y, int Z)> into)
    {
        int x0 = Math.Max(0, Math.Min(ax, bx)), x1 = Math.Min(w.SizeX - 1, Math.Max(ax, bx));
        int z0 = Math.Max(0, Math.Min(az, bz)), z1 = Math.Min(w.SizeZ - 1, Math.Max(az, bz));
        for (int z = z0; z <= z1; z++)
        for (int x = x0; x <= x1; x++)
        {
            if (x != x0 && x != x1 && z != z0 && z != z1) continue;
            int y = Walk.GroundLevel(w, x, z);
            if (y >= 1) into.Add((x, y, z));
        }
    }

    // ---- Armies (issue #344, rules in #327) ----

    private (int X, int Z)? _roadEnd;

    /// <summary>The goal the army goal tool gives (attack a town, hold a place, guard a road, raid caravans).</summary>
    public ArmyGoal GoalTool { get; private set; } = ArmyGoal.AttackTown;
    /// <summary>The guard-road tool has its first end and waits for the second.</summary>
    public bool RoadEndSet => _roadEnd != null;

    /// <summary>The selected soldiers of yours that can serve in an army (see <see cref="ArmySystem.CanServe"/>), in id order.</summary>
    public List<int> OwnServing()
    {
        var list = OwnSelected();
        list.RemoveAll(id => !_sim.Armies.CanServe(_sim.Units.IndexOf(id)));
        return list;
    }

    /// <summary>The army every selected soldier of yours is in, or null (none selected, some in none, or in different armies).</summary>
    public Army? SelectedArmy()
    {
        Army? army = null;
        foreach (int id in OwnServing())
        {
            var a = _sim.Armies.Of(id);
            if (a == null || army != null && a != army) return null;
            army = a;
        }
        return army;
    }

    /// <summary>
    /// The army <see cref="FormArmy"/> adds the selection to: the one army some of the selected soldiers are in
    /// while the rest are in none. Null if they are in no army, all in one, or in several.
    /// </summary>
    public Army? ArmyToJoin()
    {
        Army? army = null;
        bool loose = false;
        foreach (int id in OwnServing())
        {
            var a = _sim.Armies.Of(id);
            if (a == null) { loose = true; continue; }
            if (army != null && a != army) return null;
            army = a;
        }
        return loose ? army : null;
    }

    /// <summary>
    /// The selected soldiers form a new army (see <see cref="ArmyCommand"/>), or, with some of them in one army and the
    /// rest in none, the rest join it. Soldiers already all in one army form a new one of just them.
    /// </summary>
    public void FormArmy()
    {
        var units = OwnServing();
        if (units.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ArmyCommand(LocalPlayer, units.ToArray(), ArmyToJoin()?.Id ?? 0));
        Changed?.Invoke();
    }

    /// <summary>The armies the selected soldiers of yours are in, in ascending id order.</summary>
    public List<Army> SelectedArmies()
    {
        var list = new List<Army>();
        foreach (int id in OwnServing())
            if (_sim.Armies.Of(id) is { } a && !list.Contains(a)) list.Add(a);
        list.Sort((p, q) => p.Id.CompareTo(q.Id));
        return list;
    }

    /// <summary>
    /// Join forces (see <see cref="ArmyHostCommand"/>): the armies of the selected soldiers, two or more, fight as one; one
    /// army selected leaves its host and fights alone.
    /// </summary>
    public void JoinForces()
    {
        var armies = SelectedArmies();
        if (armies.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ArmyHostCommand(LocalPlayer, armies.Select(a => a.Id).ToArray()));
        Changed?.Invoke();
    }

    /// <summary>The selected soldiers leave their armies.</summary>
    public void LeaveArmy()
    {
        var units = OwnServing().FindAll(id => _sim.Armies.Of(id) != null);
        if (units.Count == 0) return;
        _sim.Schedule(_sim.Tick, new ArmyCommand(LocalPlayer, units.ToArray(), -1));
        if (Tool == ToolMode.ArmyGoal) SetTool(ToolMode.Select);
        Changed?.Invoke();
    }

    /// <summary>Selects the whole army of the first selected soldier that is in one: stragglers, the healing and reinforcements too.</summary>
    public void SelectWholeArmy()
    {
        foreach (int id in OwnServing())
            if (_sim.Armies.Of(id) is { } a)
            {
                SetSelection(a.Members.ToList());
                return;
            }
    }

    /// <summary>
    /// A goal button: <see cref="ArmyGoal.None"/> stands the selected army down at once; any other picks the goal and
    /// starts (or stops) the tool that clicks its spot (two spots, the road's ends, for guarding a road).
    /// </summary>
    public void ToggleArmyGoal(ArmyGoal goal)
    {
        var army = SelectedArmy();
        if (army == null) return;
        GeneralTool = false;
        if (goal == ArmyGoal.None)
        {
            _sim.Schedule(_sim.Tick, new ArmyGoalCommand(LocalPlayer, army.Id, ArmyGoal.None, 0, 0));
            if (Tool == ToolMode.ArmyGoal) SetTool(ToolMode.Select);
            Changed?.Invoke();
            return;
        }
        if (Tool == ToolMode.ArmyGoal && GoalTool == goal) { SetTool(ToolMode.Select); return; }
        GoalTool = goal;
        _roadEnd = null;
        if (Tool != ToolMode.ArmyGoal) SetTool(ToolMode.ArmyGoal);
        else Changed?.Invoke();
    }

    /// <summary>
    /// A click with the army goal tool: the selected army gets its goal at the ground clicked; then the tool is put
    /// away. Guarding a road takes two clicks, one for each end.
    /// </summary>
    private void ArmyGoalAt(Vector2 screen)
    {
        var army = SelectedArmy();
        if (army == null && !GeneralTool) { SetTool(ToolMode.Select); return; }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        var spot = new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize;
        if (GeneralTool)
        {
            // The general's town to take (ArmySystem.General.cs).
            _sim.Schedule(_sim.Tick, new GeneralCommand(LocalPlayer, WarStrategy.TakeTown, x, z));
            _rings.ShowMarker(spot, SelectionRenderer.Other);
            GeneralTool = false;
            SetTool(ToolMode.Select);
            return;
        }
        if (army == null) return;
        if (GoalTool == ArmyGoal.GuardRoad && _roadEnd == null)
        {
            _roadEnd = (x, z);
            _rings.ShowMarker(spot, SelectionRenderer.Own);
            Changed?.Invoke();
            return;
        }
        var (x1, z1) = GoalTool == ArmyGoal.GuardRoad ? _roadEnd!.Value : (x, z);
        if (GoalTool == ArmyGoal.GuardRoad && x1 == x && z1 == z) return;
        _sim.Schedule(_sim.Tick, GoalTool == ArmyGoal.GuardRoad
            ? new ArmyGoalCommand(LocalPlayer, army.Id, ArmyGoal.GuardRoad, x1, z1, x, z)
            : new ArmyGoalCommand(LocalPlayer, army.Id, GoalTool, x, z));
        _rings.ShowMarker(spot, GoalTool == ArmyGoal.AttackTown ? SelectionRenderer.Other : SelectionRenderer.Own);
        SetTool(ToolMode.Select);
    }

    /// <summary>The army goal tool is picking the general's town to take, not a goal (see <see cref="SetStrategy"/>).</summary>
    public bool GeneralTool { get; private set; }

    /// <summary>The selected army goes under the general, or (under it already) comes out (see <see cref="ArmyGeneralCommand"/>).</summary>
    public void ToggleUnderGeneral()
    {
        var army = SelectedArmy();
        if (army == null) return;
        _sim.Schedule(_sim.Tick, new ArmyGeneralCommand(LocalPlayer, new[] { army.Id }, !army.UnderGeneral));
        Changed?.Invoke();
    }

    /// <summary>
    /// The general's strategy (see <see cref="GeneralCommand"/>): defending or wearing them down at once; taking a town
    /// starts (or stops) the tool that clicks the town; None dismisses the general.
    /// </summary>
    public void SetStrategy(WarStrategy strategy)
    {
        if (strategy == WarStrategy.TakeTown)
        {
            if (Tool == ToolMode.ArmyGoal && GeneralTool) { GeneralTool = false; SetTool(ToolMode.Select); return; }
            GeneralTool = true;
            _roadEnd = null;
            if (Tool != ToolMode.ArmyGoal) SetTool(ToolMode.ArmyGoal);
            else Changed?.Invoke();
            return;
        }
        if (Tool == ToolMode.ArmyGoal && GeneralTool) { GeneralTool = false; SetTool(ToolMode.Select); }
        _sim.Schedule(_sim.Tick, new GeneralCommand(LocalPlayer, strategy));
        Changed?.Invoke();
    }

    /// <summary>Sets the selected army's fighting setup (see <see cref="ArmySetupCommand"/>).</summary>
    public void SetArmySetup(bool formation, UnitStance stance, int fallBack)
    {
        var army = SelectedArmy();
        if (army == null) return;
        _sim.Schedule(_sim.Tick, new ArmySetupCommand(LocalPlayer, army.Id, formation, stance, fallBack));
        Changed?.Invoke();
    }

    /// <summary>The fall-back points the Fall back button steps through (percent of full strength; 0 never).</summary>
    public static readonly int[] FallBackSteps = { 0, 25, 50, 75 };

    /// <summary>Steps the selected army's stance: aggressive, hold, retreat when hurt, then aggressive again.</summary>
    public void CycleArmyStance()
    {
        if (SelectedArmy() is not { } a) return;
        SetArmySetup(a.Formation, (UnitStance)(((int)a.Stance + 1) % Enum.GetValues<UnitStance>().Length), a.FallBack);
    }

    /// <summary>Steps when the selected army falls back: never, at 25%, 50%, 75% of its strength, then never again.</summary>
    public void CycleArmyFallBack()
    {
        if (SelectedArmy() is not { } a) return;
        int k = Array.IndexOf(FallBackSteps, a.FallBack);
        SetArmySetup(a.Formation, a.Stance, FallBackSteps[(k + 1) % FallBackSteps.Length]);
    }

    /// <summary>
    /// Keeps the selected army up to strength, or stops (issue #444, see <see cref="ArmyStrengthCommand"/>): the buildings
    /// rallied to it train its losses again.
    /// </summary>
    public void SetArmyKeep(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyStrengthCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>
    /// Steps how the selected army gets into a walled town (see <see cref="ArmySiegeApproachCommand"/>): its own choice, break
    /// through, over the wall, under it, the towers first, and round again; <paramref name="back"/> steps the other way.
    /// </summary>
    public void CycleArmyWay(bool back = false)
    {
        if (SelectedArmy() is not { } a) return;
        int n = Enum.GetValues<SiegeApproach>().Length;
        var next = (SiegeApproach)(((int)a.Approach + (back ? n - 1 : 1)) % n);
        _sim.Schedule(_sim.Tick, new ArmySiegeApproachCommand(LocalPlayer, a.Id, next));
        Changed?.Invoke();
    }

    /// <summary>Turns the siege plan on or off for the selected army (see <see cref="ArmySiegeCommand"/>).</summary>
    public void SetArmySiege(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmySiegeCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>
    /// Turns training counters on or off for the selected army (see <see cref="ArmyCounterCommand"/>): on, it is kept up to
    /// strength and its losses are trained again as the kind that beats the enemies you have seen.
    /// </summary>
    public void SetArmyCounters(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyCounterCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns adapting to the enemy on or off for the selected army (see <see cref="ArmyTacticsCommand"/>).</summary>
    public void SetArmyTactics(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyTacticsCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns learning from past battles on or off for the selected army (see <see cref="ArmyLearnCommand"/>).</summary>
    public void SetArmyLearns(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyLearnCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns swapping out the wounded on or off for the selected army (see <see cref="ArmyRotateCommand"/>).</summary>
    public void SetArmyRotates(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyRotateCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns holding back a reserve on or off for the selected army (see <see cref="ArmyReserveCommand"/>).</summary>
    public void SetArmyReserve(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyReserveCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns answering calls for help on or off for the selected army (see <see cref="ArmyAnswerCommand"/>).</summary>
    public void SetArmyAnswers(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyAnswerCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>Turns reading the battle on or off for the selected army (see <see cref="ArmySenseCommand"/>).</summary>
    public void SetArmySense(bool on)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmySenseCommand(LocalPlayer, a.Id, on));
        Changed?.Invoke();
    }

    /// <summary>
    /// Gives the selected army a fighting style (see <see cref="ArmyStyleCommand"/>): its plan, setup and judgments in one click.
    /// </summary>
    public void SetArmyStyle(ArmyStyle style)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyStyleCommand(LocalPlayer, a.Id, style));
        Changed?.Invoke();
    }

    /// <summary>Gives the selected army a ready-made battle plan, or none (see <see cref="ArmyPlanCommand"/>).</summary>
    public void SetArmyPlan(BattlePlan plan)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyPlanCommand(LocalPlayer, a.Id, plan, Array.Empty<BattleRule>()));
        Changed?.Invoke();
    }

    /// <summary>Gives the selected army its plan with rules changed by hand: a plan of the player's own.</summary>
    private void SetArmyRules(Army a, List<BattleRule> rules)
    {
        // A plan emptied by hand is no plan.
        _sim.Schedule(_sim.Tick, new ArmyPlanCommand(LocalPlayer, a.Id, rules.Count == 0 ? BattlePlan.None : BattlePlan.Custom, rules.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>Steps one part of a rule of the selected army's plan to the next choice (or the one before, <paramref name="by"/> -1).</summary>
    public void StepArmyRule(int k, bool when, int by)
    {
        if (SelectedArmy() is not { } a || k < 0 || k >= a.PlanRules.Count) return;
        var rules = a.PlanRules.ToList();
        var r = rules[k];
        static T Next<T>(T v, int by) where T : struct, Enum
        {
            var all = Enum.GetValues<T>();
            int i = Array.IndexOf(all, v);
            return all[((i + by) % all.Length + all.Length) % all.Length];
        }
        rules[k] = when ? r with { When = Next(r.When, by) } : r with { Do = Next(r.Do, by) };
        SetArmyRules(a, rules);
    }

    /// <summary>Moves a rule of the selected army's plan one up, so it is looked at sooner.</summary>
    public void MoveArmyRule(int k)
    {
        if (SelectedArmy() is not { } a || k <= 0 || k >= a.PlanRules.Count) return;
        var rules = a.PlanRules.ToList();
        (rules[k - 1], rules[k]) = (rules[k], rules[k - 1]);
        SetArmyRules(a, rules);
    }

    /// <summary>Takes a rule out of the selected army's plan.</summary>
    public void DropArmyRule(int k)
    {
        if (SelectedArmy() is not { } a || k < 0 || k >= a.PlanRules.Count) return;
        var rules = a.PlanRules.ToList();
        rules.RemoveAt(k);
        SetArmyRules(a, rules);
    }

    /// <summary>Adds a rule at the bottom of the selected army's plan: one it does not have yet, if there is one.</summary>
    public void AddArmyRule()
    {
        if (SelectedArmy() is not { } a || a.PlanRules.Count >= ArmySystem.MaxRules) return;
        var rules = a.PlanRules.ToList();
        var when = Enum.GetValues<BattleWhen>().FirstOrDefault(w => rules.All(r => r.When != w));
        rules.Add(new BattleRule(when, when switch
        {
            BattleWhen.Outnumbered or BattleWhen.Losing or BattleWhen.Hurt => BattleDo.Regroup,
            BattleWhen.RidersCharge => BattleDo.SpearWall,
            BattleWhen.ArchersShoot => BattleDo.Rush,
            BattleWhen.AreaAttack => BattleDo.Spread,
            BattleWhen.GreatFoe => BattleDo.Abilities,
            BattleWhen.EnemyBreaks => BattleDo.Chase,
            _ => BattleDo.Charge,
        }));
        SetArmyRules(a, rules);
    }

    /// <summary>A battle call to the selected army (see <see cref="ArmyCallCommand"/>).</summary>
    public void CallArmy(ArmyCall call)
    {
        if (SelectedArmy() is not { } a) return;
        _sim.Schedule(_sim.Tick, new ArmyCallCommand(LocalPlayer, a.Id, call));
        float bs = ChunkMesher.BlockSize;
        int y = Walk.GroundLevel(World, a.PosX, a.PosZ);
        _rings.ShowMarker(new Vector3(a.PosX + 0.5f, y, a.PosZ + 0.5f) * bs, call == ArmyCall.Retreat ? SelectionRenderer.Own : SelectionRenderer.Other);
        Changed?.Invoke();
    }

    /// <summary>
    /// The selected building of yours that trains sends what it trains to your next army (by id), after the one it
    /// rallies to now; after the last, to none (see <see cref="ArmyRallyCommand"/>).
    /// </summary>
    public void CycleRallyArmy()
    {
        var b = _sim.Buildings.Get(SelectedBuilding);
        if (b == null || b.Owner != LocalPlayer || b.Def.Trains.Length == 0 || b.Planned) return;
        int next = 0;
        foreach (var a in _sim.Armies.All)
            if (a.Owner == LocalPlayer && a.Id > b.RallyArmy) { next = a.Id; break; }
        _sim.Schedule(_sim.Tick, new ArmyRallyCommand(LocalPlayer, b.Id, next));
        Changed?.Invoke();
    }

    /// <summary>The camera, for the minimap's view of what it looks at.</summary>
    public CameraRig Rig => _rig;

    /// <summary>
    /// A right click on the minimap: the selected units of yours move to column (x, z) keeping their shape, as a
    /// right click on open ground there does; with attack (Ctrl) they attack-move. False if nothing was ordered.
    /// </summary>
    public bool OrderTo(int x, int z, bool attack)
    {
        var own = OwnSelected();
        if (own.Count == 0) return false;
        x = Math.Clamp(x, 0, _sim.World.SizeX - 1);
        z = Math.Clamp(z, 0, _sim.World.SizeZ - 1);
        int y = Walk.GroundLevel(World, x, z);
        if (y < 0) return false;
        _sim.Schedule(_sim.Tick, new FormationMoveCommand(LocalPlayer, own.ToArray(), x, z, x, z, attack, y));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize, attack ? SelectionRenderer.Other : SelectionRenderer.Own);
        return true;
    }

    /// <summary>Moves the camera focus to block (x, y, z), keeping its angle and distance.</summary>
    public void LookAt(int x, int y, int z)
    {
        if (x < 0 || z < 0) return;
        _rig.Position = new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize;
    }

    /// <summary>The block column the camera looks at, for scripted tests.</summary>
    public (int X, int Z) CameraColumn
    {
        get
        {
            var p = _rig.Position / ChunkMesher.BlockSize;
            return (Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Z));
        }
    }

    // ---- City-states ----

    /// <summary>Hires one of the selected town's mercenaries (only whoever holds the town can).</summary>
    public void HireAtSelectedCity(string unit)
    {
        if (_sim.Cities.Get(SelectedCity) is not { } town) return;
        _sim.Schedule(_sim.Tick, new HireCommand(LocalPlayer, town.Id, unit));
        Changed?.Invoke();
    }

    /// <summary>Selects the town and centres the camera on its market.</summary>
    public void FocusCity(int id)
    {
        if (_sim.Cities.Get(id) is not { } town) return;
        SelectCity(town.Id);
        _rig.Position = new Vector3(town.X + 0.5f, town.Y, town.Z + 0.5f) * ChunkMesher.BlockSize;
    }

    /// <summary>Moves the camera to the ancient site (ruin index).</summary>
    public void FocusSite(int index)
    {
        if (index < 0 || index >= _sim.Ruins.Ruins.Count) return;
        var ruin = _sim.Ruins.Ruins[index];
        _rig.Position = new Vector3(ruin.X + 0.5f, ruin.Y + 1, ruin.Z + 0.5f) * ChunkMesher.BlockSize;
    }

    /// <summary>
    /// Moves the camera to (x, y, z), ground in the deep caves maybe: when the land is over it, the height slice is
    /// set to cut it away a little above (a great work, say).
    /// </summary>
    public void FocusAt(int x, int y, int z)
    {
        _rig.Position = new Vector3(x + 0.5f, y + 1, z + 0.5f) * ChunkMesher.BlockSize;
        // The top of the column, land or water.
        int cx = Math.Clamp(x, 0, _sim.World.SizeX - 1), cz = Math.Clamp(z, 0, _sim.World.SizeZ - 1), top = _sim.World.SizeY - 1;
        while (top > 0 && _sim.World.Get(cx, top, cz) == BlockType.Air) top--;
        if (top > y + 12) _slice.Set(y + 10);
    }

    /// <summary>
    /// Starts researching a tech at your town hall, or (with <paramref name="queue"/>, or when it cannot start now) adds it
    /// to the end of your research queue with the techs it needs first (issue #431).
    /// </summary>
    public void Research(TechDef tech, bool queue = false)
    {
        if (!queue && _sim.Economy.CanResearch(LocalPlayer, tech) == ResearchResult.Ok)
            _sim.Schedule(_sim.Tick, new ResearchCommand(LocalPlayer, tech.Id));
        else
            _sim.Schedule(_sim.Tick, new QueueResearchCommand(LocalPlayer, tech.Id));
    }

    /// <summary>Takes a tech out of your research queue, with the queued techs that need it (issue #431).</summary>
    public void Unqueue(TechDef tech) => _sim.Schedule(_sim.Tick, new QueueResearchCommand(LocalPlayer, tech.Id, Remove: true));

    public void ToggleTechTree()
    {
        TechTreeOpen = !TechTreeOpen;
        PickedTech = null;
        if (TechTreeOpen) PrioritiesOpen = EmpireOpen = BlueprintsOpen = false;
        Changed?.Invoke();
    }

    /// <summary>The tech a research alert recommended, picked out in the tech tree while it stays open (issue #329); null if none.</summary>
    public TechDef? PickedTech { get; private set; }

    /// <summary>Opens the tech tree with <paramref name="tech"/> picked out (a research alert was clicked).</summary>
    public void OpenTechTreeOn(TechDef tech)
    {
        TechTreeOpen = true;
        PickedTech = tech;
        PrioritiesOpen = EmpireOpen = false;
        Changed?.Invoke();
    }

    // ---- Work priorities ----

    /// <summary>The work priorities menu (Ctrl+J) is open.</summary>
    public bool PrioritiesOpen { get; private set; }

    public void TogglePriorities()
    {
        PrioritiesOpen = !PrioritiesOpen;
        if (PrioritiesOpen) TechTreeOpen = EmpireOpen = BlueprintsOpen = false;
        Changed?.Invoke();
    }

    // ---- Empire ----

    /// <summary>The empire panel (F6) is open: every town of yours (see <see cref="EmpirePanel"/>).</summary>
    public bool EmpireOpen { get; private set; }

    public void ToggleEmpire()
    {
        EmpireOpen = !EmpireOpen;
        if (EmpireOpen) TechTreeOpen = PrioritiesOpen = BlueprintsOpen = false;
        Changed?.Invoke();
    }

    /// <summary>
    /// Puts a governor with that focus in charge of a town hall of yours (by id), or takes it away; a hall that
    /// already has one keeps its mode (see <see cref="GovernCommand"/>).
    /// </summary>
    public void SetGovernorOf(int hall, GovernorFocus focus)
    {
        var b = _sim.Buildings.Get(hall);
        if (b == null || b.Owner != LocalPlayer || b.Def.Kind != BuildingKind.TownHall) return;
        var mode = b.GovernorMode == GovernorMode.Off ? GovernorMode.On : b.GovernorMode;
        SendGovernorBlueprints();
        _sim.Schedule(_sim.Tick, new GovernCommand(LocalPlayer, b.Id, focus, mode));
        Changed?.Invoke();
    }

    /// <summary>Moves the camera to a town hall of yours (by id) and selects it.</summary>
    public void GoToTown(int hall)
    {
        var b = _sim.Buildings.Get(hall);
        if (b == null || b.Owner != LocalPlayer) return;
        if (EmpireOpen) EmpireOpen = false; // out of the way of the town
        LookAt((b.X + b.MaxX) / 2, b.Y, (b.Z + b.MaxZ) / 2);
        SelectBuilding(b.Id);
    }

    // ---- Town sites (issue #424) ----

    private List<TownSite> _townSites = new();
    private ulong _townSitesAt;
    private bool _townSitesFresh;

    /// <summary>
    /// The town sites are shown (see <see cref="TownSiteRenderer"/>): while the build tool places a town hall, and
    /// while the empire panel is open.
    /// </summary>
    public bool ShowsTownSites => EmpireOpen || Tool == ToolMode.Build && BuildDef is { Kind: BuildingKind.TownHall };

    /// <summary>
    /// The best sites you know of for a new town, the best first (see <see cref="TownSites.Best"/>). Worked out
    /// again at most every 5 seconds, and at once when they are next wanted after they were not shown.
    /// </summary>
    public IReadOnlyList<TownSite> TownSitesNow()
    {
        ulong now = Time.GetTicksMsec();
        if (!_townSitesFresh || now - _townSitesAt > 5000)
        {
            _townSites = TownSites.Best(_sim, LocalPlayer);
            _townSitesAt = now;
            _townSitesFresh = true;
        }
        return _townSites;
    }

    /// <summary>Not shown now: worked out afresh when next wanted.</summary>
    public void TownSitesHidden() => _townSitesFresh = false;

    /// <summary>Moves the camera to the town site (counted from 1, the best first); the empire panel closes.</summary>
    public void GoToTownSite(int n)
    {
        var sites = TownSitesNow();
        if (n < 1 || n > sites.Count) return;
        var site = sites[n - 1];
        var hall = _sim.Content.Building("town_hall");
        int x = site.X + hall.SizeX / 2, z = site.Z + hall.SizeZ / 2;
        if (EmpireOpen) EmpireOpen = false;
        LookAt(x, Math.Max(0, Walk.GroundLevel(_sim.World, x, z)), z);
        Changed?.Invoke();
    }

    /// <summary>Gives the workers (yours, by id) a priority list; <see cref="WorkPriorities.UseDefault"/> puts them back on your default.</summary>
    public void SetPriorities(int[] workers, ulong list)
    {
        if (workers.Length == 0) return;
        _sim.Schedule(_sim.Tick, new PriorityCommand(LocalPlayer, workers, list));
        Changed?.Invoke();
    }

    /// <summary>Sets your default priority list, for workers without one of their own and those you train later.</summary>
    public void SetDefaultPriorities(ulong list)
    {
        _sim.Schedule(_sim.Tick, new DefaultPriorityCommand(LocalPlayer, list));
        Changed?.Invoke();
    }

    /// <summary>All your workers, by id, in the order they came.</summary>
    public List<int> AllOwnWorkers()
    {
        var u = _sim.Units;
        var ids = new List<int>();
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].Role == UnitRole.Worker && !u.Subdued[i]) ids.Add(u.Id[i]);
        ids.Sort();
        return ids;
    }

    /// <summary>Where the building would go with its middle under the cursor.</summary>
    private void UpdateGhost()
    {
        if (Tool != ToolMode.Build || BuildDef is not { } def || !GroundUnder(_mousePos, out int x, out int y, out int z))
        {
            Ghost = default;
            return;
        }
        if (def.IsTower) SnapToWall(ref x, ref z);
        int cx = x - def.SizeX / 2, cz = z - def.SizeZ / 2;
        // A great work stands in the deep caves, under other ground: at the level the cursor is on (the height slice
        // cuts the land over it away), not on top of the ground.
        var result = _sim.Economy.CanPlace(LocalPlayer, def, cx, cz, out int baseY, level: def.Kind == BuildingKind.GreatWork ? y : -1);
        Ghost = new Placement(true, cx, baseY >= 0 ? baseY : y, cz, result);
    }

    /// <summary>
    /// A tower snaps onto a wall: with the cursor on a finished wall of yours, or right beside one, its middle
    /// goes on that wall's column (the nearest, straight across before cornerwise), so it stands in the line.
    /// Two columns or more from a wall it goes where the cursor is, alone or up against the wall.
    /// </summary>
    private void SnapToWall(ref int x, ref int z)
    {
        int best = int.MaxValue, bx = x, bz = z;
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        {
            var b = _sim.Buildings.AtColumn(x + dx, z + dz);
            if (b == null || b.Owner != LocalPlayer || b.Def.Kind != BuildingKind.Wall || !b.Active) continue;
            // The wall of the line itself before its facing, then the nearest.
            int score = (b.Def.FacingOf != null ? 4 : 0) + dx * dx + dz * dz;
            if (score < best) (best, bx, bz) = (score, x + dx, z + dz);
        }
        (x, z) = (bx, bz);
    }

    private void PlaceBuilding(bool keepPlacing)
    {
        if (BuildDef is not { } def || !Ghost.Visible || Ghost.Result is not (PlaceResult.Ok or PlaceResult.CannotAfford)) return;
        bool plan = Planning;
        int level = def.Kind == BuildingKind.GreatWork ? Ghost.Y : -1;
        _sim.Schedule(_sim.Tick, plan
            ? new PlanCommand(LocalPlayer, def.Id, Ghost.X, Ghost.Z, level)
            : new BuildCommand(LocalPlayer, OwnWorkers(OwnSelected()).ToArray(), def.Id, Ghost.X, Ghost.Z, level));
        float bs = ChunkMesher.BlockSize;
        _rings.ShowMarker(new Vector3(Ghost.X + def.SizeX / 2f, Ghost.Y, Ghost.Z + def.SizeZ / 2f) * bs,
            plan ? GhostRenderer.PlannedColor : SelectionRenderer.Work);
        if (!keepPlacing) SetTool(ToolMode.Select);
    }

    /// <summary>The first click sets where the road starts; the second lays it (Shift: carry on from its end).</summary>
    private void RoadClick(Vector2 screen, bool keepLaying)
    {
        if (!GroundUnder(screen, out int x, out _, out int z)) return;
        if (!_roadStarted)
        {
            (_roadStarted, _roadX, _roadZ) = (true, x, z);
            return;
        }
        _sim.Schedule(_sim.Tick, new RoadCommand(LocalPlayer, _roadX, _roadZ, x, z));
        if (keepLaying) (_roadX, _roadZ) = (x, z);
        else SetTool(ToolMode.Select);
    }

    /// <summary>The columns the road would cover, along the same line the simulation lays it.</summary>
    private void UpdateRoadPreview()
    {
        _roadPreview.Clear();
        if (Tool != ToolMode.Road || !_roadStarted || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        var w = World;
        int x = _roadX, z = _roadZ;
        int dx = Math.Abs(x2 - x), dz = -Math.Abs(z2 - z);
        int sx = x < x2 ? 1 : -1, sz = z < z2 ? 1 : -1;
        int err = dx + dz;
        for (int n = 0; n < EconomySystem.MaxRoad; n++)
        {
            int y = Walk.GroundLevel(w, x, z);
            if (y >= 1 && _sim.Buildings.AtColumn(x, z) == null && BlockInfo.IsGround(w.Get(x, y - 1, z)))
                _roadPreview.Add((x, y, z));
            if (x == x2 && z == z2) return;
            int e2 = 2 * err;
            if (e2 >= dz) { err += dz; x += sx; }
            if (e2 <= dx) { err += dx; z += sz; }
        }
    }

    // ---- Terrain tool ----

    private void Dig(Vector2 screen)
    {
        if (VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _))
            _sim.Schedule(_sim.Tick, new DigCommand(LocalPlayer, hit.X, hit.Y, hit.Z));
    }

    private void Place(Vector2 screen)
    {
        if (VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out _, out var before))
            _sim.Schedule(_sim.Tick, new PlaceCommand(LocalPlayer, before.X, before.Y, before.Z, BlockType.Stone));
    }

    // ---- Tunnel tool ----

    /// <summary>
    /// The selected sappers tunnel to the block clicked, so that they end up standing where it was; on a
    /// building, under the column clicked (two levels below its base, so the wall above falls; three under a
    /// field). Shift keeps the tool for another tunnel.
    /// </summary>
    private void Tunnel(Vector2 screen, bool keep)
    {
        var sappers = OwnSappers();
        if (sappers.Count == 0 || !VoxelRay.FromScreen(_rig.Camera, screen, World, HiddenFrom, out var hit, out _)) return;
        int x = hit.X, y = hit.Y, z = hit.Z;
        var b = _sim.Buildings.At(x, y, z);
        if (b != null) y = b.Y - (b.Def.Walkable ? 3 : 2);
        _sim.Schedule(_sim.Tick, new TunnelCommand(LocalPlayer, sappers.ToArray(), x, y, z));
        _rings.ShowMarker(new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize, SelectionRenderer.Work);
        if (!keep) SetTool(ToolMode.Select);
    }

    // ---- Dig tool ----

    /// <summary>The selected workers and sappers: those the dig tool sends.</summary>
    public List<int> OwnDiggers()
    {
        var list = new List<int>();
        foreach (int id in OwnSelected())
            if (_sim.Content.Units[_sim.Units.Def[_sim.Units.IndexOf(id)]].Role is UnitRole.Worker or UnitRole.Sapper) list.Add(id);
        return list;
    }

    /// <summary>The Dig button and key: starts (or stops) marking out an area for the selected workers and sappers.</summary>
    public void ToggleDig() => SetTool(Tool == ToolMode.Dig ? ToolMode.Select : ToolMode.Dig);

    /// <summary>Digs one level deeper or shallower, between 1 and <see cref="DigArea.MaxDepth"/>.</summary>
    public void ChangeDigDepth(int by)
    {
        DigDepth = Math.Clamp(DigDepth + by, 1, DigArea.MaxDepth);
        Changed?.Invoke();
    }

    /// <summary>Pressing the button down on the ground starts the area there.</summary>
    private void DigStart(Vector2 screen)
    {
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        (_digDragging, _digX, _digZ, _digLevel) = (true, x, z, y);
        Changed?.Invoke();
    }

    /// <summary>
    /// Letting go marks the area out to the column under the cursor, dug <see cref="DigDepth"/> levels below
    /// the ground where the drag started (Shift keeps the tool for another area).
    /// </summary>
    private void DigEnd(bool keep)
    {
        _digDragging = false;
        if (DigCorner(out int x2, out int z2))
        {
            var diggers = OwnDiggers();
            if (diggers.Count > 0)
            {
                _sim.Schedule(_sim.Tick, new DigAreaCommand(LocalPlayer, diggers.ToArray(), _digX, _digZ, x2, z2, _digLevel - DigDepth,
                    DigUnderLand ? _digLevel : -1));
                _rings.ShowMarker(new Vector3((_digX + x2) / 2f + 0.5f, _digLevel, (_digZ + z2) / 2f + 0.5f) * ChunkMesher.BlockSize,
                    SelectionRenderer.Work);
            }
        }
        _digPreview.Clear();
        if (!keep) SetTool(ToolMode.Select);
        else Changed?.Invoke();
    }

    /// <summary>The column under the cursor, kept within <see cref="DigArea.MaxSide"/> of where the drag started.</summary>
    private bool DigCorner(out int x2, out int z2)
    {
        x2 = z2 = 0;
        if (!GroundUnder(_mousePos, out int x, out _, out int z)) return false;
        int m = DigArea.MaxSide - 1;
        x2 = Math.Clamp(x, _digX - m, _digX + m);
        z2 = Math.Clamp(z, _digZ - m, _digZ + m);
        return true;
    }

    /// <summary>
    /// True while the drag started under the land (on a cave's floor, with the height slice cutting the land away): the
    /// area is then dug out from the level where it started, as a room under the rock (see <see cref="DigAreaCommand.Top"/>).
    /// </summary>
    private bool DigUnderLand => Walk.GroundLevel(World, _digX, _digZ) > _digLevel;

    private void UpdateDigPreview()
    {
        _digPreview.Clear();
        if (Tool != ToolMode.Dig || !_digDragging || !DigCorner(out int x2, out int z2)) return;
        var w = World;
        bool under = DigUnderLand;
        for (int z = Math.Min(_digZ, z2); z <= Math.Max(_digZ, z2); z++)
        for (int x = Math.Min(_digX, x2); x <= Math.Max(_digX, x2); x++)
        {
            int y = under ? Walk.StandLevelAtOrBelow(w, x, z, _digLevel) : Walk.GroundLevel(w, x, z);
            if (y >= 1) _digPreview.Add((x, y, z));
        }
    }

    // ---- Wall tool ----

    /// <summary>The Wall button and key: starts (or stops) drawing walls for the selected workers to build.</summary>
    public void ToggleWall() => SetTool(Tool == ToolMode.Wall ? ToolMode.Select : ToolMode.Wall);

    /// <summary>The Bridge button and key: starts (or stops) drawing bridges for the selected workers to build.</summary>
    public void ToggleBridge() => SetTool(Tool == ToolMode.Bridge ? ToolMode.Select : ToolMode.Bridge);

    /// <summary>The Ramp button and key (Shift+X): starts (or stops) drawing ramps for the selected workers and sappers to heap up.</summary>
    public void ToggleRamp() => SetTool(Tool == ToolMode.Ramp ? ToolMode.Select : ToolMode.Ramp);

    /// <summary>The Fell tree button and key (Ctrl+X): pick a tree, then drag the way it should fall, for the selected militia to fell.</summary>
    public void ToggleFell() => SetTool(Tool == ToolMode.Fell ? ToolMode.Select : ToolMode.Fell);

    /// <summary>The Sound for ore button and key (Ctrl+Z): click a spot for the selected foremen to sound the ground there.</summary>
    public void ToggleProspect() => SetTool(Tool == ToolMode.Prospect ? ToolMode.Select : ToolMode.Prospect);

    /// <summary>The Set fire button and key (Ctrl+I): click a tree for the selected workers and soldiers to set it alight.</summary>
    public void ToggleKindle() => SetTool(Tool == ToolMode.Kindle ? ToolMode.Select : ToolMode.Kindle);

    /// <summary>The selected units of yours that can set a tree alight (see <see cref="KindleCommand"/>).</summary>
    public List<int> OwnKindlers()
    {
        var list = new List<int>();
        foreach (int id in OwnSelected())
            if (_sim.Economy.CanKindle(_sim.Units.IndexOf(id))) list.Add(id);
        return list;
    }

    /// <summary>The tree the set-fire tool would set alight (its trunk's column), or (-1, -1) if there is none under the cursor.</summary>
    public (int X, int Z) KindleTree { get; private set; } = (-1, -1);

    /// <summary>Marks the trunk of the tree under the cursor that the selected units would set alight.</summary>
    private void UpdateKindlePreview()
    {
        KindleTree = (-1, -1);
        if (!GroundUnder(_mousePos, out int cx, out _, out int cz) || !_sim.Economy.FindTree(cx, cz, out int tx, out int baseY, out int tz)) return;
        KindleTree = (tx, tz);
        var (_, top) = Harvest.Span(World, tx, baseY, tz);
        for (int y = baseY; y <= top; y++) _wallPreview.Add((tx, y, tz, _sim.Fire.CanKindle));
    }

    /// <summary>The selected units of yours that can fell a tree the way you choose (see <see cref="FellCommand"/>).</summary>
    public List<int> OwnFellers()
    {
        var list = new List<int>();
        foreach (int id in OwnSelected())
            if (_sim.Economy.FellTicksOf(_sim.Units.IndexOf(id)) > 0) list.Add(id);
        return list;
    }

    /// <summary>The selected units of yours that can sound the ground (see <see cref="ProspectCommand"/>).</summary>
    public List<int> OwnProspectors()
    {
        var list = new List<int>();
        foreach (int id in OwnSelected())
            if (_sim.Economy.ProspectTicksOf(_sim.Units.IndexOf(id)) > 0) list.Add(id);
        return list;
    }

    /// <summary>Your units doing this job (for the status line).</summary>
    /// <summary>Your finished buildings that have lost hit points.</summary>
    private int OwnDamaged() => _sim.Buildings.All.Count(b => b.Owner == LocalPlayer && b.Damaged);

    /// <summary>Charred stumps on the map (for the screenshot checks).</summary>
    private int CharredNear()
    {
        int n = 0;
        var w = World;
        for (int z = 0; z < w.SizeZ; z++)
        for (int x = 0; x < w.SizeX; x++)
        {
            int y = w.SurfaceHeight(x, z);
            if (y >= 0 && w.Get(x, y, z) == BlockType.CharredWood) n++;
        }
        return n;
    }

    /// <summary>Units of yours standing on top of a wall, gate or tower (anyone's).</summary>
    private int OnWalls()
    {
        int n = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && _sim.Economy.WallUnder(i) != null) n++;
        return n;
    }

    /// <summary>Your units for which <paramref name="test"/> (given the unit's index) is true.</summary>
    private int OwnUnits(Func<int, bool> test)
    {
        int n = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && test(i)) n++;
        return n;
    }

    private int Jobs(UnitJob job)
    {
        int n = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && u.Job[i] == job) n++;
        return n;
    }

    /// <summary>The tree the fell tool picked (its trunk's column), or (-1, -1) while none is picked.</summary>
    public (int X, int Z) FellTree { get; private set; } = (-1, -1);

    /// <summary>The columns the picked tree comes down on, the way it is being dragged (see <see cref="PhysicsSystem.FallColumns"/>).</summary>
    private void UpdateFellPreview()
    {
        FellTree = (-1, -1);
        if (!_wallDragging || !_sim.Economy.FindTree(_wallX, _wallZ, out int tx, out int baseY, out int tz)) return;
        FellTree = (tx, tz);
        if (!GroundUnder(_mousePos, out int x2, out _, out int z2) || (x2 == _wallX && z2 == _wallZ)) return;
        int dx = x2 - _wallX, dz = z2 - _wallZ;
        (dx, dz) = Math.Abs(dx) >= Math.Abs(dz) ? (Math.Sign(dx), 0) : (0, Math.Sign(dz));
        var (_, top) = Harvest.Span(World, tx, baseY, tz);
        int reach = top - baseY + 3;
        for (int k = 1; k <= reach; k++)
        {
            int x = tx + dx * k, z = tz + dz * k;
            if (!World.InBounds(x, 0, z)) break;
            int y = Walk.GroundLevel(World, x, z);
            if (y >= 1) _wallPreview.Add((x, y, z, true));
        }
    }

    /// <summary>The ring of ground the selected prospectors would sound, round the column under the cursor.</summary>
    private void UpdateProspectPreview()
    {
        int r = _sim.Economy.ProspectRadius(LocalPlayer);
        if (r <= 0 || !GroundUnder(_mousePos, out int cx, out _, out int cz)) return;
        for (int dz = -r; dz <= r; dz++)
        for (int dx = -r; dx <= r; dx++)
        {
            int d2 = dx * dx + dz * dz;
            if (d2 > r * r || d2 <= (r - 1) * (r - 1) && (dx != 0 || dz != 0)) continue;
            int x = cx + dx, z = cz + dz;
            if (!World.InBounds(x, 0, z)) continue;
            int y = Walk.GroundLevel(World, x, z);
            if (y >= 1) _wallPreview.Add((x, y, z, true));
        }
    }

    /// <summary>The Ladder button and key (Shift+K): starts (or stops) placing siege ladders for the selected workers and sappers to raise.</summary>
    public void ToggleLadder() => SetTool(Tool == ToolMode.Ladder ? ToolMode.Select : ToolMode.Ladder);

    /// <summary>The Dam button and key (Shift+O): starts (or stops) drawing dams for the selected workers and sappers to build.</summary>
    public void ToggleDam() => SetTool(Tool == ToolMode.Dam ? ToolMode.Select : ToolMode.Dam);

    /// <summary>The Earth Wall button and key (Shift+Y): starts (or stops) drawing an earth wall for a selected mage to raise.</summary>
    public void ToggleEarthWall() => SetTool(Tool == ToolMode.EarthWall ? ToolMode.Select : ToolMode.EarthWall);

    /// <summary>The Ice Bridge button and key (Shift+'): starts (or stops) drawing an ice bridge for a selected mage to freeze.</summary>
    public void ToggleIceBridge() => SetTool(Tool == ToolMode.IceBridge ? ToolMode.Select : ToolMode.IceBridge);

    /// <summary>The Chasm button and key (Shift+Z): starts (or stops) drawing a chasm for a selected mage to open.</summary>
    public void ToggleChasm() => SetTool(Tool == ToolMode.Chasm ? ToolMode.Select : ToolMode.Chasm);

    /// <summary>The Flood button and key (Ctrl+Y): starts (or stops) drawing a flood for a selected marsh shaman to call up.</summary>
    public void ToggleFlood() => SetTool(Tool == ToolMode.Flood ? ToolMode.Select : ToolMode.Flood);

    /// <summary>The Grow Forest button and key (Shift+L): starts (or stops) drawing a grove for a selected mage to grow.</summary>
    public void ToggleGrowForest() => SetTool(Tool == ToolMode.GrowForest ? ToolMode.Select : ToolMode.GrowForest);

    /// <summary>
    /// The selected caster that would raise the next earth wall: the first ready one, or 0. With
    /// <paramref name="soonest"/>, the one ready soonest when none is ready.
    /// </summary>
    public int ReadyCaster(bool soonest = false, Spell spell = Spell.EarthWall)
    {
        int best = 0;
        long at = long.MaxValue;
        foreach (int id in OwnCasters(spell))
        {
            int i = _sim.Units.IndexOf(id);
            if (_sim.Spells.CanCast(i, spell)) return id;
            if (soonest && _sim.Spells.ReadyAt(i) < at) (best, at) = (id, _sim.Spells.ReadyAt(i));
        }
        return best;
    }

    /// <summary>
    /// How many of the selected casters would cast the spell together now (see <see cref="SpellSystem.GroupSize"/>):
    /// the ready ones, at most <see cref="SpellSystem.MaxGroup"/>, or 1 while none is ready (for the preview).
    /// </summary>
    public int GroupCasters(Spell spell = Spell.EarthWall)
    {
        int n = 0;
        foreach (int id in OwnCasters(spell))
            if (_sim.Spells.CanCast(_sim.Units.IndexOf(id), spell)) n++;
        return SpellSystem.GroupSize(n);
    }

    /// <summary>Pressing the button down on the ground starts the wall (or bridge) there.</summary>
    private void WallStart(Vector2 screen)
    {
        if (!GroundUnder(screen, out int x, out _, out int z)) return;
        (_wallDragging, _wallX, _wallZ) = (true, x, z);
        Changed?.Invoke();
    }

    /// <summary>Letting go lays the wall to the column under the cursor (Shift keeps the tool for another stretch).</summary>
    private void WallEnd(bool keep)
    {
        _wallDragging = false;
        if (GroundUnder(_mousePos, out int x2, out int y2, out int z2))
        {
            var workers = OwnWorkers(OwnSelected()).ToArray();
            if (Tool == ToolMode.EarthWall)
                _sim.Schedule(_sim.Tick, new EarthWallCommand(LocalPlayer, OwnCasters().ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.IceBridge)
                _sim.Schedule(_sim.Tick, new IceBridgeCommand(LocalPlayer, OwnCasters(Spell.IceBridge).ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Chasm)
                _sim.Schedule(_sim.Tick, new ChasmCommand(LocalPlayer, OwnCasters(Spell.Chasm).ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Flood)
                _sim.Schedule(_sim.Tick, new FloodCommand(LocalPlayer, OwnCasters(Spell.Flood).ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.GrowForest)
                _sim.Schedule(_sim.Tick, new GrowForestCommand(LocalPlayer, OwnCasters(Spell.GrowForest).ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Ramp)
                _sim.Schedule(_sim.Tick, new RampCommand(LocalPlayer, OwnDiggers().ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Ladder)
                _sim.Schedule(_sim.Tick, new LadderCommand(LocalPlayer, OwnDiggers().ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Dam)
                _sim.Schedule(_sim.Tick, new DamCommand(LocalPlayer, OwnDiggers().ToArray(), _wallX, _wallZ, x2, z2));
            else if (Tool == ToolMode.Fell)
            {
                if (x2 != _wallX || z2 != _wallZ)
                    _sim.Schedule(_sim.Tick, new FellCommand(LocalPlayer, OwnFellers().ToArray(), _wallX, _wallZ, x2 - _wallX, z2 - _wallZ));
            }
            else if (Tool == ToolMode.Prospect)
                _sim.Schedule(_sim.Tick, new ProspectCommand(LocalPlayer, OwnProspectors().ToArray(), x2, z2));
            else if (Tool == ToolMode.Kindle)
                _sim.Schedule(_sim.Tick, new KindleCommand(LocalPlayer, OwnKindlers().ToArray(), x2, z2));
            else if (Tool == ToolMode.Stampede)
            {
                if (SelectedPen() is { } pen) _sim.Schedule(_sim.Tick, new StampedeCommand(LocalPlayer, pen.Id, _wallX, _wallZ, x2, z2));
            }
            else _sim.Schedule(_sim.Tick, Tool == ToolMode.Bridge
                ? new BridgeCommand(LocalPlayer, workers, BridgeBuilding, _wallX, _wallZ, x2, z2)
                : new WallCommand(LocalPlayer, workers, WallBuilding, _wallX, _wallZ, x2, z2));
            _rings.ShowMarker(new Vector3((_wallX + x2) / 2f + 0.5f, y2, (_wallZ + z2) / 2f + 0.5f) * ChunkMesher.BlockSize,
                SelectionRenderer.Work);
        }
        _wallPreview.Clear();
        if (!keep) SetTool(ToolMode.Select);
        else Changed?.Invoke();
    }

    /// <summary>The columns of the line being dragged, as the simulation lays them: a wall where there is room, paid in turn.</summary>
    private void UpdateWallPreview()
    {
        _wallPreview.Clear();
        if (Tool == ToolMode.Bridge)
        {
            UpdateBridgePreview();
            return;
        }
        if (Tool == ToolMode.Ramp)
        {
            UpdateRampPreview();
            return;
        }
        if (Tool == ToolMode.Dam)
        {
            UpdateDamPreview();
            return;
        }
        if (Tool == ToolMode.Ladder)
        {
            UpdateLadderPreview();
            return;
        }
        if (Tool == ToolMode.Fell)
        {
            UpdateFellPreview();
            return;
        }
        if (Tool == ToolMode.Prospect)
        {
            UpdateProspectPreview();
            return;
        }
        if (Tool == ToolMode.Kindle)
        {
            UpdateKindlePreview();
            return;
        }
        if (Tool == ToolMode.Stampede)
        {
            UpdateStampedePreview();
            return;
        }
        if (Tool is ToolMode.EarthWall or ToolMode.IceBridge or ToolMode.Chasm or ToolMode.GrowForest or ToolMode.Flood)
        {
            UpdateEarthWallPreview();
            return;
        }
        if (Tool != ToolMode.Wall || !_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        if (!_sim.Content.TryGetBuilding(WallBuilding, out var def)) return;
        def = _sim.FactionOf(LocalPlayer).Own(def); // your faction's own wall (the Elves' living wall)
        var stock = (int[])_sim.Economy.Stockpile(LocalPlayer).Clone();
        bool broke = false;
        foreach (var (x, z) in EconomySystem.WallLine(_wallX, _wallZ, x2, z2))
        {
            int y = Walk.GroundLevel(World, x, z);
            if (y < 1 || _sim.Buildings.AtColumn(x, z) != null) continue; // a gate or wall there stays
            bool ok = !broke && _sim.Economy.CanPlace(LocalPlayer, def, x, z, out _, checkPlayer: false) == PlaceResult.Ok;
            if (ok)
            {
                foreach (var c in def.Cost) stock[(int)c.Good] -= c.Amount;
                foreach (var c in def.Cost)
                    if (stock[(int)c.Good] < 0) broke = true; // the simulation stops laying here
                ok = !broke;
            }
            _wallPreview.Add((x, y, z, ok));
        }
    }

    private readonly List<BridgeSpan> _bridgePlan = new();
    private readonly List<RampSpan> _rampPlan = new();

    /// <summary>Your ramps still being heaped up.</summary>
    private int OwnRamps()
    {
        int n = 0;
        foreach (var r in _sim.Economy.Ramps)
            if (r.Owner == LocalPlayer) n++;
        return n;
    }

    /// <summary>Your units at work on a ramp.</summary>
    private int RampBuilders()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Units.Job[i] == UnitJob.Ramp) n++;
        return n;
    }

    /// <summary>The top the ramp being dragged reaches, or -1 while it would not get there (see <see cref="EconomySystem.PlanRamp"/>).</summary>
    public int RampTop { get; private set; } = -1;
    /// <summary>Blocks of earth (each a stone) the ramp being dragged takes.</summary>
    public int RampBlocks { get; private set; }

    /// <summary>
    /// The columns of the ramp being dragged, as the simulation plans them (at the level units will stand on each),
    /// each with whether it goes up as planned: room, a top it gets to, and stone enough by then.
    /// </summary>
    private void UpdateRampPreview()
    {
        RampTop = -1;
        RampBlocks = 0;
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        RampTop = _sim.Economy.PlanRamp(_wallX, _wallZ, x2, z2, _rampPlan);
        int stone = _sim.Economy.Stock(LocalPlayer, Good.Stone);
        foreach (var span in _rampPlan)
        {
            RampBlocks += span.Blocks;
            bool ok = RampTop >= 0 && span.Room && RampBlocks * EconomySystem.StonePerRamp <= stone;
            _wallPreview.Add((span.X, span.Top, span.Z, ok));
        }
    }
    /// <summary>The top the ladder being dragged reaches, or -1 while it cannot go up there (see <see cref="EconomySystem.PlanLadder"/>).</summary>
    public int LadderTop { get; private set; } = -1;
    /// <summary>Rungs (each <see cref="EconomySystem.WoodPerRung"/> wood) the ladder being dragged takes.</summary>
    public int LadderRungs { get; private set; }

    /// <summary>
    /// The ladder being dragged: its foot, and the top of what it leans on, each with whether it goes up as planned
    /// (somewhere to lean 2 to 10 levels up, room in the foot column, and wood enough).
    /// </summary>
    private void UpdateLadderPreview()
    {
        LadderTop = -1;
        LadderRungs = 0;
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        LadderTop = _sim.Economy.PlanLadder(_wallX, _wallZ, x2, z2, out int foot);
        var (fx, fz) = EconomySystem.LadderFace(_wallX, _wallZ, x2, z2);
        bool ok = LadderTop >= 0;
        if (ok) LadderRungs = LadderTop - foot;
        ok &= LadderRungs * EconomySystem.WoodPerRung <= _sim.Economy.Stock(LocalPlayer, Good.Wood);
        if (foot >= 1) _wallPreview.Add((_wallX, foot, _wallZ, ok));
        int top = Walk.GroundLevel(World, fx, fz);
        if ((fx != _wallX || fz != _wallZ) && top >= 1) _wallPreview.Add((fx, top, fz, ok));
    }

    /// <summary>Your ladders being raised, and those up.</summary>
    /// <summary>Your siege towers, and how many have their bridge let down onto a wall (for <c>print</c>).</summary>
    /// <summary>
    /// Your units (not the towers) up on the top a tower of yours has its bridge down onto, or gone on over it to the far
    /// side, within 8 columns of it (for <c>print</c>).
    /// </summary>
    private int OverTowers()
    {
        int n = 0;
        var u = _sim.Units;
        foreach (var l in _sim.Economy.Ladders)
        {
            if (l.Tower == 0 || l.Owner != LocalPlayer) continue;
            int dx = l.FaceX - l.X, dz = l.FaceZ - l.Z;
            for (int i = 0; i < u.Count; i++)
            {
                if (u.Owner[i] != LocalPlayer || _sim.Content.Units[u.Def[i]].SiegeTower) continue;
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                if (Math.Abs(x - l.FaceX) > 8 || Math.Abs(z - l.FaceZ) > 8) continue;
                if (u.Y[i] == l.Top || (x - l.FaceX) * dx + (z - l.FaceZ) * dz > 0) n++;
            }
        }
        return n;
    }

    /// <summary>Where your first siege tower stands, its order and the face it would lower its bridge onto (for <c>print</c>).</summary>
    private string TowerAt()
    {
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer || !_sim.Content.Units[u.Def[i]].SiegeTower) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            bool face = _sim.Economy.TowerFace(x, u.Y[i], z, out int fx, out int fz, out _);
            return $"{x},{u.Y[i]},{z},{u.Order[i]},{(face ? $"{fx}:{fz}" : "noface")},{_sim.Economy.TowerDeploying(u.Id[i])}";
        }
        return "none";
    }

    private (int All, int Down) OwnTowers()
    {
        int all = 0, down = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer || !_sim.Content.Units[u.Def[i]].SiegeTower) continue;
            all++;
            if (_sim.Economy.TowerLadder(u.Id[i]) != null) down++;
        }
        return (all, down);
    }

    private (int Raising, int Up) OwnLadders()
    {
        int raising = 0, up = 0;
        foreach (var l in _sim.Economy.Ladders)
            if (l.Owner == LocalPlayer)
            {
                if (l.Done) up++;
                else raising++;
            }
        return (raising, up);
    }

    private readonly List<DamSpan> _damPlan = new();

    /// <summary>The top the dam being dragged runs at, or -1 while it cannot go in (see <see cref="EconomySystem.PlanDam"/>).</summary>
    public int DamTop { get; private set; } = -1;
    /// <summary>Blocks (each a stone) the dam being dragged takes.</summary>
    public int DamBlocks { get; private set; }

    /// <summary>
    /// The columns of the dam being dragged, as the simulation plans them (at the level units will stand on its top),
    /// each with whether it goes in as planned: room, a dam that can go in at all, and stone enough by then.
    /// </summary>
    private void UpdateDamPreview()
    {
        DamTop = -1;
        DamBlocks = 0;
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        DamTop = _sim.Economy.PlanDam(_wallX, _wallZ, x2, z2, _damPlan, out _);
        int stone = _sim.Economy.Stock(LocalPlayer, Good.Stone);
        foreach (var span in _damPlan)
        {
            DamBlocks += span.Blocks;
            bool ok = DamTop >= 0 && span.Room && DamBlocks * EconomySystem.StonePerRamp <= stone;
            _wallPreview.Add((span.X, span.Top, span.Z, ok));
        }
    }

    /// <summary>Your dams still being built, and your finished ones.</summary>
    private (int Building, int Done) OwnDams()
    {
        int building = 0, done = 0;
        foreach (var d in _sim.Economy.Dams)
            if (d.Owner == LocalPlayer)
            {
                if (d.Done) done++;
                else building++;
            }
        return (building, done);
    }

    /// <summary>Your units at work on a dam.</summary>
    private int DamBuilders()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Units.Job[i] == UnitJob.Dam) n++;
        return n;
    }

    /// <summary>Columns from a dam's sluice within which a selected unit of yours offers to open or shut it.</summary>
    public const int SluiceOfferRange = 24;

    /// <summary>
    /// Your finished dam with a sluice nearest your selected units, with one of them within
    /// <see cref="SluiceOfferRange"/> columns of its sluice, or null (see <see cref="Dam"/>).
    /// </summary>
    public Dam? NearDam()
    {
        var own = OwnSelected();
        if (own.Count == 0) return null;
        var u = _sim.Units;
        Dam? best = null;
        long bestD = long.MaxValue;
        foreach (var dam in _sim.Economy.Dams)
        {
            if (dam.Owner != LocalPlayer || !dam.Done || !dam.SluiceColumn(out var s)) continue;
            foreach (int id in own)
            {
                int i = u.IndexOf(id);
                long dx = u.X[i].FloorToInt() - s.X, dz = u.Z[i].FloorToInt() - s.Z;
                if (Math.Abs(dx) > SluiceOfferRange || Math.Abs(dz) > SluiceOfferRange || dx * dx + dz * dz >= bestD) continue;
                best = dam;
                bestD = dx * dx + dz * dz;
            }
        }
        return best;
    }

    /// <summary>Water blocks within 8 columns of the sluice of the dam near your selected units, below its top (for scripted checks).</summary>
    private int SluiceWater()
    {
        if (NearDam() is not { } dam || !dam.SluiceColumn(out var s)) return 0;
        int n = 0;
        for (int x = s.X - 8; x <= s.X + 8; x++)
        for (int z = s.Z - 8; z <= s.Z + 8; z++)
        for (int y = Math.Max(1, s.Top - EconomySystem.MaxDamFill); y < s.Top; y++)
            if (World.InBounds(x, y, z) && World.Get(x, y, z) == BlockType.Water) n++;
        return n;
    }

    private bool IsBoat(int id) => _sim.Units.IndexOf(id) is int i and >= 0 && _sim.Content.Units[_sim.Units.Def[i]].IsBoat;

    private bool IsFisher(int id) => _sim.Units.IndexOf(id) is int i and >= 0 && _sim.Content.Units[_sim.Units.Def[i]].IsFisher;

    private bool IsSchooner(int id) => _sim.Units.IndexOf(id) is int i and >= 0 && _sim.Content.Units[_sim.Units.Def[i]].IsSchooner;

    /// <summary>Your selected fishing boats, and how many of them are fishing.</summary>
    public (int Boats, int Fishing) SelectedFishers()
    {
        int boats = 0, fishing = 0;
        foreach (int id in OwnSelected())
        {
            if (!IsFisher(id)) continue;
            boats++;
            if (_sim.Units.Job[_sim.Units.IndexOf(id)] == UnitJob.Fish) fishing++;
        }
        return (boats, fishing);
    }

    /// <summary>Your selected fishing boats go fishing from their nearest dock (see <see cref="FishCommand"/>).</summary>
    public void GoFishing()
    {
        var boats = OwnSelected().FindAll(IsFisher);
        if (boats.Count == 0) return;
        _sim.Schedule(_sim.Tick, new FishCommand(LocalPlayer, boats.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>Your selected warships (boats that fight), how many are on sea watch and how many of those are pulling back to a dock.</summary>
    public (int Warships, int Watching, int Mending) SelectedWarships()
    {
        int ships = 0, watching = 0, mending = 0;
        foreach (int id in OwnSelected())
        {
            int i = _sim.Units.IndexOf(id);
            if (i < 0 || !BoatSystem.Warship(_sim.Content.Units[_sim.Units.Def[i]])) continue;
            ships++;
            if (_sim.Boats.DutyOf(i) != SeaDuty.None) watching++;
            if (_sim.Boats.PullingBack(i)) mending++;
        }
        return (ships, watching, mending);
    }

    /// <summary>
    /// Sea watch on or off for your selected warships (see <see cref="SeaWatchCommand"/>): off when every one is on watch,
    /// else those not yet on watch keep station where they are.
    /// </summary>
    public void ToggleSeaWatch()
    {
        var u = _sim.Units;
        var ships = OwnSelected().FindAll(id => u.IndexOf(id) is int i and >= 0 && BoatSystem.Warship(_sim.Content.Units[u.Def[i]]));
        if (ships.Count == 0) return;
        var idle = ships.FindAll(id => _sim.Boats.DutyOf(u.IndexOf(id)) == SeaDuty.None);
        if (idle.Count == 0) _sim.Schedule(_sim.Tick, new SeaWatchCommand(LocalPlayer, ships.ToArray(), SeaDuty.None));
        else _sim.Schedule(_sim.Tick, new SeaWatchCommand(LocalPlayer, idle.ToArray(), SeaDuty.Station));
        Changed?.Invoke();
    }

    /// <summary>The fleet goal the fleet goal tool gives (Blockade, Raid or Support).</summary>
    public SeaDuty FleetTool { get; private set; } = SeaDuty.Blockade;

    private List<int> SelectedWarshipIds()
    {
        var u = _sim.Units;
        return OwnSelected().FindAll(id => u.IndexOf(id) is int i and >= 0 && BoatSystem.Warship(_sim.Content.Units[u.Def[i]]));
    }

    /// <summary>A fleet goal button: picks the goal and starts (or stops) the tool that clicks its spot or army.</summary>
    public void ToggleFleetGoal(SeaDuty duty)
    {
        if (SelectedWarshipIds().Count == 0) return;
        if (Tool == ToolMode.FleetGoal && FleetTool == duty) { SetTool(ToolMode.Select); return; }
        FleetTool = duty;
        if (Tool != ToolMode.FleetGoal) SetTool(ToolMode.FleetGoal);
        else Changed?.Invoke();
    }

    /// <summary>
    /// A click with the fleet goal tool: the selected warships blockade or raid the spot clicked, or support the army of
    /// yours nearest it (within 16 columns); then the tool is put away.
    /// </summary>
    private void FleetGoalAt(Vector2 screen)
    {
        var ships = SelectedWarshipIds();
        if (ships.Count == 0) { SetTool(ToolMode.Select); return; }
        if (!GroundUnder(screen, out int x, out int y, out int z)) return;
        var spot = new Vector3(x + 0.5f, y, z + 0.5f) * ChunkMesher.BlockSize;
        if (FleetTool == SeaDuty.Support)
        {
            Army? best = null;
            long bestD = 16 * 16;
            foreach (var a in _sim.Armies.All)
            {
                if (a.Owner != LocalPlayer || a.Count == 0) continue;
                long d = (long)(a.PosX - x) * (a.PosX - x) + (long)(a.PosZ - z) * (a.PosZ - z);
                if (d > bestD) continue;
                (best, bestD) = (a, d);
            }
            if (best == null) return;
            _sim.Schedule(_sim.Tick, new SeaWatchCommand(LocalPlayer, ships.ToArray(), SeaDuty.Support, Unit: best.Id));
        }
        else _sim.Schedule(_sim.Tick, new SeaWatchCommand(LocalPlayer, ships.ToArray(), FleetTool, x, z));
        _rings.ShowMarker(spot, FleetTool == SeaDuty.Raid ? SelectionRenderer.Other : SelectionRenderer.Own);
        SetTool(ToolMode.Select);
    }

    /// <summary>Your selected ships that carry units (not fishing boats), how many units are aboard them and how many seats they have in all.</summary>
    public (int Ships, int Aboard, int Seats) SelectedShips()
    {
        int ships = 0, aboard = 0, seats = 0;
        foreach (int id in OwnSelected())
        {
            if (!IsBoat(id) || IsFisher(id)) continue;
            int i = _sim.Units.IndexOf(id);
            ships++;
            aboard += _sim.Boats.Load(i);
            seats += _sim.Content.Units[_sim.Units.Def[i]].Seats;
        }
        return (ships, aboard, seats);
    }

    /// <summary>Your selected ships put whoever is aboard ashore on the nearest land (see <see cref="UnloadCommand"/>).</summary>
    public void Unload()
    {
        var ships = OwnSelected().FindAll(IsBoat);
        if (ships.Count == 0) return;
        _sim.Schedule(_sim.Tick, new UnloadCommand(LocalPlayer, ships.ToArray()));
        Changed?.Invoke();
    }

    /// <summary>Opens the sluice of the dam near your selected units, or shuts it if it is open (see <see cref="NearDam"/>).</summary>
    /// <summary>Marks the selected building of yours to be taken down (Craft guilds' salvage), or takes the mark off.</summary>
    public void ToggleSalvage()
    {
        if (_sim.Buildings.Get(SelectedBuilding) is not { } b || b.Owner != LocalPlayer) return;
        _sim.Schedule(_sim.Tick, new SalvageCommand(LocalPlayer, System.Array.Empty<int>(), b.Id, Stop: b.Salvaging));
        Changed?.Invoke();
    }

    /// <summary>Brings the selected field's crop in early, while a locust swarm is about (see <c>WorldEventSystem.Locusts.cs</c>).</summary>
    public void HarvestEarly()
    {
        if (_sim.Buildings.Get(SelectedBuilding) is not { } b || b.Owner != LocalPlayer) return;
        _sim.Schedule(_sim.Tick, new HarvestEarlyCommand(LocalPlayer, b.Id));
        Changed?.Invoke();
    }

    public void ToggleSluice()
    {
        if (NearDam() is not { } dam) return;
        _sim.Schedule(_sim.Tick, new SluiceCommand(LocalPlayer, dam.Id, !dam.Open));
        Changed?.Invoke();
    }

    private readonly List<(int X, int Z, int Y, bool Room)> _earthPlan = new();

    /// <summary>The columns the earth wall being dragged covers, as the simulation plans them, each with whether earth rises there.</summary>
    private void UpdateEarthWallPreview()
    {
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        if (Tool == ToolMode.IceBridge) _sim.Spells.PlanIce(_wallX, _wallZ, x2, z2, _earthPlan, GroupCasters(Spell.IceBridge)); // empty if it cannot span
        else if (Tool == ToolMode.Chasm) _sim.Spells.PlanChasm(_wallX, _wallZ, x2, z2, _earthPlan, GroupCasters(Spell.Chasm));
        else if (Tool == ToolMode.Flood) _sim.Spells.PlanFlood(_wallX, _wallZ, x2, z2, _earthPlan, GroupCasters(Spell.Flood));
        else if (Tool == ToolMode.GrowForest) _sim.Spells.PlanGrove(_wallX, _wallZ, x2, z2, _earthPlan, GroupCasters(Spell.GrowForest));
        else _sim.Spells.Plan(_wallX, _wallZ, x2, z2, _earthPlan, GroupCasters());
        foreach (var (x, z, y, room) in _earthPlan)
            if (y >= 1) _wallPreview.Add((x, y, z, room));
    }

    /// <summary>
    /// The deck columns of the bridge being dragged, as the simulation plans them (at the level units would stand
    /// on the deck), each with whether it goes there: room, and goods enough by then. Empty while the ends are
    /// not ground about level with each other.
    /// </summary>
    private void UpdateBridgePreview()
    {
        if (!_wallDragging || !GroundUnder(_mousePos, out int x2, out _, out int z2)) return;
        if (!_sim.Content.TryGetBuilding(BridgeBuilding, out var def)) return;
        if (_sim.Economy.PlanBridge(_wallX, _wallZ, x2, z2, _bridgePlan) < 0) return;
        var stock = (int[])_sim.Economy.Stockpile(LocalPlayer).Clone();
        bool broke = !_sim.Economy.Unlocked(LocalPlayer, def);
        foreach (var span in _bridgePlan)
        {
            bool ok = !broke && span.Room;
            if (ok)
            {
                foreach (var c in def.Cost) stock[(int)c.Good] -= c.Amount;
                foreach (var c in def.Cost)
                    if (stock[(int)c.Good] < 0) broke = true; // the simulation stops laying here
                ok = !broke;
            }
            _wallPreview.Add((span.X, span.DeckY + 1, span.Z, ok));
        }
    }

    /// <summary>Buildings of other players, leaving out city-state totems.</summary>
    /// <summary>Blood on a column next to (x, z): a click a little off a drop still counts as on the blood.</summary>
    private bool BloodNear(int x, int z)
    {
        for (int dx = -1; dx <= 1; dx++)
        for (int dz = -1; dz <= 1; dz++)
            if (_sim.Blood.At(x + dx, z + dz) > 0) return true;
        return false;
    }

    private int Bleeding()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Bleeding[i] != 0) n++;
        return n;
    }

    private int EnemyBuildings()
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner != LocalPlayer && b.Def.Kind != BuildingKind.Totem) n++;
        return n;
    }

    /// <summary>For scripted tests: rivals' buildings of a hidden village (Clan Kage's) you have not found yet.</summary>
    private int HiddenBuildings() => _sim.Buildings.All.Count(b => Fog.Hidden(b));

    /// <summary>One line describing the UI state, for scripted screenshot tests.</summary>
    /// <summary>For scripted tests: how many of your units of each type that hatches in batches you have, as id:count.</summary>
    private string Batches()
    {
        var u = _sim.Units;
        var counts = new List<string>();
        foreach (var def in _sim.Content.Units)
        {
            if (def.Batch <= 1 || def.Faction != _sim.FactionOf(LocalPlayer)) continue;
            int n = 0;
            for (int i = 0; i < u.Count; i++)
                if (u.Owner[i] == LocalPlayer && u.Def[i] == def.Index) n++;
            counts.Add($"{def.Id}:{n}");
        }
        return counts.Count > 0 ? string.Join(',', counts) : "none";
    }

    /// <summary>For scripted tests: how many of your units have just burst out of the ground and strike harder.</summary>
    private int Bursting()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.Bursting(i)) n++;
        return n;
    }

    public string Describe()
    {
        var own = OwnSelected();
        int working = 0;
        foreach (int id in own)
            if (_sim.Units.Job[_sim.Units.IndexOf(id)] != UnitJob.None) working++;
        int buildings = 0, sites = 0, plans = 0, ready = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer) continue;
            if (b.Planned)
            {
                plans++;
                if (_sim.Economy.CanStart(b) == PlaceResult.Ok) ready++;
                continue;
            }
            buildings++;
            if (b.State == BuildingState.Site) sites++;
        }
        var sel = _sim.Buildings.Get(SelectedBuilding);
        string building = sel == null ? "none" : $"{sel.Def.Id}";
        var u = _sim.Units;
        int units = 0, enemies = 0, enemiesShown = 0, drumsHeard = 0, drumming = 0, fighting = 0, routing = 0, tunnelling = 0, digging = 0, cleaning = 0, patrolling = 0, guarding = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer)
            {
                if (u.Owner[i] == Simulation.WildPlayer) continue; // the monsters are counted as wild
                enemies++;
                if (Fog.Shows(i)) enemiesShown++;
                if (_sim.Vision.HearsDrum(LocalPlayer, u.Id[i])) drumsHeard++;
                continue;
            }
            units++;
            if (_sim.Combat.IsDrumming(i)) drumming++;
            if (u.Rout[i] > 0) routing++;
            else if (u.Target[i] != 0 || u.TargetBuilding[i] != 0) fighting++;
            if (u.Job[i] == UnitJob.Tunnel) tunnelling++;
            if (u.Job[i] == UnitJob.Dig) digging++;
            if (u.Job[i] == UnitJob.Clean) cleaning++;
            if (u.Combat[i] == CombatOrder.Patrol) patrolling++;
            if (u.Combat[i] == CombatOrder.Guard) guarding++;
        }
        int inFormation = 0;
        foreach (int id in own)
            if (u.Formation[u.IndexOf(id)]) inFormation++;
        int auto = 0;
        foreach (int id in OwnWorkers(own))
            if (u.Auto[u.IndexOf(id)]) auto++;
        var soldiers = OwnSoldiers();
        string stance = soldiers.Count > 0 ? u.Stance[u.IndexOf(soldiers[0])].ToString() : "none";
        int walled = 0;
        foreach (int id in own)
            if (u.ShieldWall[u.IndexOf(id)]) walled++;
        var evolution = _sim.Evolution;
        int canEvolve = 0, evolved = 0, heroes = 0, denForms = 0, relics = 0;
        foreach (int id in own)
            if (evolution.CanEvolve(u.IndexOf(id))) canEvolve++;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer) continue;
            var unitDef = _sim.Content.Units[u.Def[i]];
            if (unitDef.IsForm) evolved++;
            if (unitDef.Hero) heroes++;
            if (unitDef.FromDen) denForms++;
            if (_sim.BearsRelic(i)) relics++;
        }
        var autoForms = new List<string>();
        foreach (var def in _sim.Content.Units)
            if (evolution.AutoForm(LocalPlayer, def) is { } form) autoForms.Add($"{def.Id}:{form.Id}");
        int beaten = 0, monsters = 0, riders = 0, wild = 0, lairs = 0;
        for (int i = 0; i < u.Count; i++)
        {
            var def = _sim.Content.Units[u.Def[i]];
            // Monsters; a town's guards are counted as guards and the dusk tree's warden as the warden.
            if (u.Owner[i] == Simulation.WildPlayer && u.Town[i] == 0 && def != _sim.Content.DuskWarden) wild++;
            if (u.Owner[i] != LocalPlayer) continue;
            if (u.Subdued[i]) beaten++;
            else if (def.Role == UnitRole.Monster) monsters++;
            foreach (var m in _sim.Content.LairMonsters)
                if (m.Ride?.Becomes == def) riders++;
        }
        int densUsed = 0, lodges = 0;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (!lair.Cleared && lair.Id != _sim.DuskTree.Lair) lairs++;
            if (lair.UsedBy == LocalPlayer) densUsed++;
        }
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.FromDen && b.Active) lodges++;
        int caravans = 0, trading = 0, markets = 0, mercs = 0, autoCaravans = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer || u.Town[i] != 0) continue; // a city-state's own are counted apart
            var def = _sim.Content.Units[u.Def[i]];
            if (def.IsTrader)
            {
                caravans++;
                if (u.Auto[i]) autoCaravans++;
                if (u.Job[i] == UnitJob.Trade) trading++;
                if (u.Job[i] == UnitJob.Market) markets++;
            }
            if (def.HiredFrom != null) mercs++;
        }
        // The selected town, else the first (the goblins'), for the city-state fields.
        var towns = _sim.Cities.Towns;
        var town = _sim.Cities.Get(SelectedCity) ?? (towns.Count > 0 ? towns[0] : null);
        int first = _selected.Count > 0 ? u.IndexOf(_selected[0]) : -1;
        var stock = _sim.Economy.Stockpile(LocalPlayer);
        int techs = 0;
        foreach (var t in _sim.Content.Techs)
            if (_sim.Economy.HasTech(LocalPlayer, t)) techs++;
        var cam = CameraColumn;
        var dusk = _sim.DuskTree;
        string duskState = !dusk.Exists ? "none" : dusk.Razed ? "razed" : dusk.Healed ? "healed" : dusk.Unguarded ? "unguarded" : "guarded";
        string warden = dusk.Lair != 0 ? "dead" : "none";
        for (int w = 0; w < u.Count; w++)
            if (_sim.Content.Units[u.Def[w]] == _sim.Content.DuskWarden)
            {
                warden = u.Owner[w] == Simulation.WildPlayer ? "wild" : u.Subdued[w] ? "beaten" : u.Owner[w] == LocalPlayer ? "own" : "other";
                break;
            }
        int bearer = dusk.StaffBearer != 0 ? u.IndexOf(dusk.StaffBearer) : -1;
        string staff = bearer < 0 ? "none" : u.Owner[bearer] == LocalPlayer ? "own" : "other";
        string staffAt = bearer < 0 ? "none" : $"{u.X[bearer].FloorToInt()},{u.Y[bearer]},{u.Z[bearer].FloorToInt()}";
        int onSupply = 0, carts = 0, cartsOnSupply = 0, cartLoad = 0, ponies = 0, poniesBringing = 0, ponyLoad = 0, due = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.State == BuildingState.Site)
                foreach (int d in b.Due) due += d;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != LocalPlayer) continue;
            if (u.Job[i] == UnitJob.Supply) onSupply++;
            if (_sim.Content.Units[u.Def[i]].Runs)
            {
                ponies++;
                if (u.Job[i] == UnitJob.Bring) poniesBringing++;
                ponyLoad = Math.Max(ponyLoad, u.CarryAmount[i]);
                continue;
            }
            if (!_sim.Content.Units[u.Def[i]].IsHauler) continue;
            carts++;
            if (u.Job[i] == UnitJob.Supply) cartsOnSupply++;
            cartLoad = Math.Max(cartLoad, u.CarryAmount[i]);
        }
        // The selected building's supply rules and what it holds of those goods, as good:held/kept.
        var supply = new List<string>();
        if (sel != null)
            foreach (var g in Goods.All)
                if (sel.Supply[(int)g] > 0) supply.Add($"{g}:{sel.Stock[(int)g]}/{sel.Supply[(int)g]}");
        int tending = 0;
        var ownSet = new HashSet<int>(own);
        foreach (int id in dusk.Tending)
            if (ownSet.Contains(id)) tending++;
        return $"selected={_selected.Count} first_id={(_selected.Count > 0 ? _selected[0] : 0)} own={own.Count} preview={_preview.Count} dragging={(_dragging ? 1 : 0)} " +
               $"paused={(_clock.Paused ? 1 : 0)} speed={_clock.Speed} slice={_slice.Level} tool={Tool} " +
               $"working={working} buildings={buildings} sites={sites} building={building} look={(sel != null ? sel.Look.ToString().ToLowerInvariant() : "none")} queue={sel?.Queue.Count ?? 0} rally={(sel is { HasRally: true } ? $"{sel.RallyX},{sel.RallyZ}" : "none")} " +
               DescribeBlueprints() + $"ghost={(Ghost.Visible ? Ghost.Result.ToString() : "none")} road={_roadPreview.Count} " +
               $"plans={plans} plans_ready={ready} plan_mode={(PlanMode ? 1 : 0)} " +
               $"supply={(supply.Count > 0 ? string.Join(',', supply) : "none")} on_supply={onSupply} carts={carts} carts_on_supply={cartsOnSupply} cart_load={cartLoad} " +
               $"ponies={ponies} ponies_bringing={poniesBringing} pony_load={ponyLoad} due={due} " +
               $"food={stock[(int)Good.Food]} food_rate={_sim.Economy.FoodPerMinute(LocalPlayer)} wood={stock[(int)Good.Wood]} stone={stock[(int)Good.Stone]} iron={stock[(int)Good.Iron]} " +
               $"{EncyclopediaPanel.Describe()} techtree={(TechTreeOpen ? 1 : 0)} picked_tech={PickedTech?.Id ?? "none"} priorities_menu={(PrioritiesOpen ? 1 : 0)} empire={(EmpireOpen ? 1 : 0)} town_sites={(ShowsTownSites ? TownSitesNow().Count : 0)} town_site_goods={(ShowsTownSites && TownSitesNow().Count > 0 ? string.Join(',', TownSitesNow()[0].Goods.Select(TownSites.Name)) : "none")} towns={_sim.Automation.Towns(LocalPlayer).Count} town_roads={TownRoads()} town_foci={string.Join(',', _sim.Automation.Towns(LocalPlayer).Select(t => t.Focus.ToString().ToLowerInvariant()))} speciality_banners={SpecialityRenderer.Shown} town_speciality={(_sim.Economy.TownHall(LocalPlayer) is Rts.Sim.Economy.Building sh ? $"{sh.Speciality.ToString().ToLowerInvariant()}:{sh.SpecialityRank}" : "none")} " +
               $"default_priorities={WorkPriorities.ToLog(_sim.Automation.DefaultPriorities(LocalPlayer))} " +
               $"priorities={(first >= 0 && _sim.Content.Units[u.Def[first]].Role == UnitRole.Worker ? WorkPriorities.ToLog(u.Priorities[first]) : "none")} " +
               $"research={_sim.Economy.Researching(LocalPlayer)?.Id ?? "none"} techs={techs} research_queue={(_sim.Economy.ResearchQueue(LocalPlayer).Count > 0 ? string.Join(',', _sim.Economy.ResearchQueue(LocalPlayer).Select(t => t.Id)) : "none")} " +
               $"units={units} enemies={enemies} enemies_shown={enemiesShown} fog={(Fog.Enabled ? "on" : "off")} gazes={_sim.Economy.Gazes.Count(g => g.Player == LocalPlayer)} lens_selected={(SelectedLens() != null ? 1 : 0)} " +
               $"faction={_sim.FactionOf(LocalPlayer).Id} batches={Batches()} bursting={Bursting()} fairy_rings={FairyRings(out int ringTrees)} ring_trees={ringTrees} " +
               $"seen={_sim.Vision.SeenColumns(LocalPlayer)} fighting={fighting} patrolling={patrolling} queued={Selected.Count(id => _sim.Queues.Of(id).Count > 0)} guarding={guarding} routing={routing} drumming={drumming} drums_heard={drumsHeard} molting={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Molting[i] > 0)} soft={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Soft[i] > 0)} penned={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Penned[i] != 0)} stampeding={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.RunStage[i] != 0)} trampled={_sim.Combat.Trampled} pens={OwnKind(BuildingKind.Pen)} tunnelling={tunnelling} " +
               $"digging={digging} dig_areas={_sim.Economy.DigAreas.Count} dig_preview={_digPreview.Count} dig_depth={DigDepth} " +
               $"casters={OwnCasters().Count} caster_ready={(ReadyCaster() != 0 ? 1 : 0)} casting={OwnCasting()} earth_walls={OwnEarthWalls()} earth_blocks={OwnEarthBlocks()} " +
               $"ice_casters={OwnCasters(Spell.IceBridge).Count} ice_bridges={OwnIce(out int iceBlocks, out int cracking)} ice_blocks={iceBlocks} ice_cracking={cracking} " +
               $"chasm_casters={OwnCasters(Spell.Chasm).Count} chasms={OwnChasms(out int chasmOpen)} chasm_open={chasmOpen} in_chasm={InChasm()} " +
               $"flood_casters={OwnCasters(Spell.Flood).Count} floods={OwnFloods(out int floodWater)} flood_water={floodWater} lurking={OwnLurking()} mired={OwnUnits(i => _sim.Combat.MireOf(i) > 0)} greening={OwnUnits(i => _sim.Combat.Greening(i))} trees_greened={_sim.Combat.TreesGreened} hobbles={_sim.Combat.Hobbles} bewitchings={_sim.Combat.Bewitchings} gores={_sim.Combat.Gores} bloodlusts={_sim.Combat.Bloodlusts} rooted={OwnRooted()} trees_fallen={_sim.Combat.TreesFallen} returned_to_wood={_sim.Combat.ReturnedToWood} starlit_shots={_sim.Combat.StarlitShots} giant_slayer_hits={_sim.Combat.GiantSlayerHits} roofs_brought={_sim.Combat.RoofsBrought} hiding={OwnHiding()} smoke_clouds={_sim.Combat.Clouds.Count} smoke_bombs={_sim.Combat.SmokeBombs} marchers={OwnMarchers().Count} marching={OwnUnits(i => _sim.Units.Marching[i] > 0)} winded={OwnUnits(i => _sim.Units.Winded[i] > 0)} forced_marches={_sim.Combat.ForcedMarches} firebrands_lit={_sim.Combat.BrandsLit} firebrands={_sim.Combat.BrandsOf(LocalPlayer)} searings={_sim.Combat.Searings} seared={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Combat.Seared)} army_tolls={_sim.Armies.TollsPaid},{_sim.Armies.TollsFought},{_sim.Armies.TollsGoneRound} field_works={_sim.Combat.Works.Count} works_finished={_sim.Combat.WorksFinished} works_begun={_sim.Combat.WorksBegun} works_digging={OwnUnits(i => _sim.Combat.Digging(_sim.Units.Id[i]) >= 0)} stake_stops={_sim.Combat.StakeStops} work0={(_sim.Combat.Works.Count == 0 ? "none" : $"{_sim.Combat.Works[0].Kind}@{_sim.Combat.Works[0].X.FloorToInt()},{_sim.Combat.Works[0].Z.FloorToInt()}>{_sim.Combat.Works[0].Dx},{_sim.Combat.Works[0].Dz}")} covered_hits={_sim.Combat.CoveredHits} caltrops={_sim.Combat.Caltrops.Count} caltrops_scattered={_sim.Combat.CaltropsScattered} caltrop_cuts={_sim.Combat.CaltropCuts} plague_struck={_sim.Combat.PlagueStruck} plague_caught={_sim.Combat.PlagueCaught} plague_sick={SickUnits()} illusions={OwnIllusions()} illusions_woven={_sim.Combat.IllusionsWoven} illusions_broken={_sim.Combat.IllusionsBroken} palls={_sim.Combat.Palls.Count} palls_cast={_sim.Combat.PallsCast} dark_casters={OwnDarkeners().Count} blinded={Blinded()} runes={_sim.Combat.Runes.Count} runes_carved={_sim.Combat.RunesCarved} ward_smiths={OwnWarders().Count} auto_casters={OwnAutoCasters().Count} auto_cast_on={OwnUnits(i => _sim.Units.AutoCast[i])} auto_casts={_sim.Automation.AutoCasts} auto_casts_held={_sim.Automation.AutoCastsHeld} warded={WardedUnits()} warded_blows={_sim.Combat.WardedBlows} frenzied={FrenziedUnits()} frenzied_blows={_sim.Combat.FrenziedBlows} raging={RagingUnits()} raging_blows={_sim.Combat.RagingBlows} veterans={OwnUnits(i => _sim.Combat.RankOf(i) > 0)} champions={OwnUnits(i => _sim.Combat.RankOf(i) == CombatSystem.MaxRank)} promotions={_sim.Combat.Promotions} hero_level={OwnHeroLevel()} hero_pick={OwnHeroPick()} skills_learned={_sim.Heroes.SkillsLearned} auto_skills={(_sim.Heroes.Auto(LocalPlayer) ? 1 : 0)} hero_strikes={_sim.Combat.HeroStrikes} finishing_blows={_sim.Combat.FinishingBlows} duels={_sim.Combat.Duels.Count} duels_fought={_sim.Combat.DuelsFought} duels_refused={_sim.Combat.DuelsRefused} duel_falls={_sim.Combat.DuelFalls} duel_yields={_sim.Combat.DuelYields} parries={_sim.Combat.Parries} duel_finishers={_sim.Combat.DuelFinishers} ring_clears={_sim.Combat.RingClears} hero_relics={OwnUnits(i => _sim.Content.Units[_sim.Units.Def[i]].Hero && _sim.BearsRelic(i))} quakes={_sim.Combat.QuakesShaken} wards_turned={_sim.Combat.WardsTurned} relic_thorns={_sim.Combat.RelicThorns} horns_sounded={_sim.Combat.HornsSounded} relic_veiled={OwnUnits(i => _sim.Combat.RelicVeiled(i))} run_down_hits={_sim.Combat.RunDownHits} hide_hits={_sim.Combat.HideHits} hide_turned={_sim.Combat.HideTurned} torpid={OwnUnits(i => _sim.Combat.TorporOf(i) > 0)} torpor_hits={_sim.Combat.TorporHits} torpor_turned={_sim.Combat.TorporTurned} gnawed_hits={_sim.Combat.GnawedHits} gnawed_more={_sim.Combat.GnawedMore} trophies={_sim.Combat.TrophiesTaken} feasts={_sim.Combat.Feasts} tithes={_sim.Combat.TithesTaken} tithe_mana={_sim.Combat.TitheMana} feast_healed={_sim.Combat.FeastHealed} plundered={_sim.Combat.Plundered} torches_lit={_sim.Combat.TorchesLit} fires_spread={_sim.Combat.FiresSpread} ablaze={_sim.Buildings.All.Count(b => b.Ablaze > 0)} sack_sent={_sim.Armies.SackSent} plunder_goods={_sim.Combat.PlunderGoods} larder_eaten={_sim.Combat.LarderEaten} larder_food={_sim.Combat.LarderFood} bequests={_sim.Evolution.Bequests} bequeathed_xp={_sim.Evolution.BequeathedXp} glory_kills={_sim.Evolution.GloryKills} glory_xp={_sim.Evolution.GloryXp} teeming_hatched={_sim.Economy.TeemingHatched} acid_bursts={_sim.Combat.AcidBursts} acid_blood_splashes={_sim.Combat.AcidBloodSplashes} terror_bursts={_sim.Combat.TerrorBursts} terrified={_sim.Combat.Terrified} rollers={RollingUnits()} trailing={TrailingUnits()} trails_laid={_sim.Combat.TrailsLaid} striding={StridingUnits()} night_running={OwnUnits(i => _sim.Units.Order[i] != UnitOrder.Idle && _sim.Combat.NightRunning(i))} licking={OwnUnits(i => _sim.Combat.LickingWounds(i))} wounds_licked={_sim.Combat.WoundsLicked} striking_alone={OwnUnits(i => _sim.Combat.StrikingAlone(i))} lone_blows={_sim.Combat.LoneBlows} shadow_dances={_sim.Combat.ShadowDances} watching={OwnUnits(i => _sim.Combat.Watching(i))} combined_arms={OwnUnits(i => _sim.Combat.InCombinedArms(i))} combined_blows={_sim.Combat.CombinedBlows} in_horde={OwnUnits(i => _sim.Combat.InHorde(i))} horde_blows={_sim.Combat.HordeBlows} avenging={OwnUnits(i => _sim.Combat.VengeanceOf(i) > 0)} avengings={_sim.Combat.Avengings} vengeful_blows={_sim.Combat.VengefulBlows} ring_dancing={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Combat.Dancing)} death_rolls={_sim.Combat.DeathRolls} scented={ScentedUnits()} scentings={_sim.Combat.Scentings} corroded={CorrodedUnits()} corrosions={_sim.Combat.Corrosions} staggered={StaggeredUnits()} staggers={_sim.Combat.Staggers} shield_covers={_sim.Combat.ShieldCovers} spear_checks={_sim.Combat.SpearChecks} counter_charges={_sim.Combat.CounterCharges} pincers={_sim.Combat.Pincers} combo_finishers={_sim.Combat.ComboFinishers} reeling={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Combat.IsReeling)} standing_cover={OwnUnits(i => _sim.Combat.IsCovering(i))} standing_to_charge={OwnUnits(i => _sim.Combat.StandsToCharge(i))} team_moves={_sim.Combat.Combos.Count} conducted={_sim.Combat.Conducted} frozen_fast={_sim.Combat.FrozenFast} frozen_now={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Combat.IsFrozen)} shattered={_sim.Combat.Shattered} melted={_sim.Combat.Melted} braced={OwnUnits(i => _sim.Combat.IsBraced(i))} braced_shots={_sim.Combat.BracedShots} far_shots={_sim.Combat.FarShots} barked={OwnUnits(i => _sim.Combat.Barked(i))} bark_hits={_sim.Combat.BarkHits} bark_turned={_sim.Combat.BarkTurned} heartwood={OwnUnits(i => _sim.Combat.InHeartwood(i))} heartwood_healed={_sim.Combat.HeartwoodHealed} at_hearth={OwnUnits(i => _sim.Combat.AtHearth(i))} hearth_hits={_sim.Combat.HearthHits} hearth_turned={_sim.Combat.HearthTurned} mischiefs={_sim.Combat.Mischiefs} quarry_blows={_sim.Combat.QuarryBlows} wisp_shots={_sim.Combat.WispShots} tunnel_fighters={OwnUnits(i => _sim.Combat.TunnelFightOf(i) > 0)} tunnel_hits={_sim.Combat.TunnelHits} stone_hits={_sim.Combat.StoneHits} stone_turned={_sim.Combat.StoneTurned} sun_warmed={OwnUnits(i => _sim.Combat.SunWarmed(i))} sun_warmed_blows={_sim.Combat.SunWarmedBlows} low_in_water={OwnUnits(i => _sim.Combat.LowInWater(i))} low_water_hits={_sim.Combat.LowWaterHits} low_water_turned={_sim.Combat.LowWaterTurned} swimming={OwnUnits(i => _sim.Units.Order[i] != UnitOrder.Idle && _sim.Combat.Swimming(i))} entangled={EntangledUnits()} entanglements={_sim.Combat.Entanglements} glowing={GlowingUnits()} faerie_fires={_sim.Combat.FaerieFires} numbings={_sim.Combat.Numbings} numbed={NumbedUnits()} tails_shed={_sim.Combat.TailsShed} dashing={OwnUnits(i => _sim.Units.Dashing[i] > 0)} shadow_steps={_sim.Combat.StepsMade} units_stepped={_sim.Combat.UnitsStepped} step_casters={OwnSteppers().Count} fairy_paths={_sim.Combat.PathsTaken} units_pathed={_sim.Combat.UnitsPathed} pathfarers={OwnPathfarers().Count} " +
               $"power_charge={_sim.Powers.Charge(LocalPlayer)} power_ready={(_sim.Powers.CanCall(LocalPlayer) == PowerResult.Ok ? 1 : 0)} power_auto={(_sim.Powers.Auto(LocalPlayer) ? 1 : 0)} power_calls={_sim.Powers.Calls.Count} powers_called={_sim.Powers.Called} power_landings={_sim.Powers.Landings} power_struck={_sim.Powers.Struck} power_aided={_sim.Powers.Aided} power_made={_sim.Powers.Made} power_tool={(Tool == ToolMode.Power ? 1 : 0)} " +
               $"grand_ready={(_sim.GrandSpells.CanCast(LocalPlayer) == GrandSpellResult.Ok ? 1 : 0)} grand_auto={(_sim.GrandSpells.Auto(LocalPlayer) ? 1 : 0)} grand_rituals={_sim.GrandSpells.Rituals.Count} grand_begun={_sim.GrandSpells.Begun} grand_landed={_sim.GrandSpells.Landings} grand_broken={_sim.GrandSpells.BrokenCount} grand_struck={_sim.GrandSpells.Struck} grand_made={_sim.GrandSpells.Made} grand_wait={_sim.GrandSpells.WaitLeft(LocalPlayer) / Simulation.TicksPerSecond} grand_tool={(Tool == ToolMode.GrandSpell ? 1 : 0)} grand_drawn={CombatRenderer.GrandSpellsDrawn} " +
               $"sleep_casters={OwnSleepers().Count} sleeps={_sim.Combat.SleepsCast} slept={_sim.Combat.Slept} woken={_sim.Combat.Woken} asleep={Sleeping()} dens_asleep={_sim.Monsters.Lairs.Count(l => l.Sleeping && l.Monster.Dragon == null)} night_hunters={NightHunters()} barrows={Barrows().Count()} barrows_asleep={Barrows().Count(l => l.Sleeping)} walking_dead={WalkingDead()} barrow_walks={Barrows().Sum(l => l.Walks)} rite={Barrows().Select(l => l.Rite / Simulation.TicksPerSecond).DefaultIfEmpty(0).Max()} consecrated={_sim.Monsters.Lairs.Count(l => l.Consecrated)} hydra_state={HydraState()} hydra_rampages={_sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Rampage != null).Sum(l => l.Rampages)} " +
               $"kraken_state={KrakenState()} kraken_hp={KrakenHp()} kraken_sunk={_sim.Monsters.Krakens.Sum(k => k.Sunk)} kraken_missed={_sim.Monsters.Krakens.Sum(k => k.Missed)} kraken_beaten_off={_sim.Monsters.Krakens.Sum(k => k.BeatenOff)} kraken_lashes={_sim.Monsters.Krakens.Sum(k => k.Lashes)} kraken_gripping={_sim.Monsters.Krakens.Count(k => k.State == Rts.Sim.Units.KrakenState.Gripping)} kraken_evasions={_sim.Boats.Evasions} " +
               $"dragon_state={DragonState()} dragon_flying={(Dragon() is { } dr && _sim.Combat.Aloft(dr.Unit) ? 1 : 0)} dragon_grounding={(Dragon() is { } dg ? _sim.Combat.GroundingPercent(dg.Unit) : 0)} dragon_groundings={_sim.Combat.Groundings} dragon_burned={_sim.Combat.BuildingsBurned} dragon_scorched={_sim.Monsters.DragonScorched} dragon_stolen={_sim.Monsters.DragonGoldStolen} " +
               $"covens={Covens().Count()} coven_state={Covens().Select(l => l.Coven.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} coven_curses={_sim.Monsters.Lairs.Sum(l => l.Curses)} rituals_broken={_sim.Monsters.Lairs.Sum(l => l.Broken)} hexed_now={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Monsters.IsHexed)} towns_cursed={Covens().Count(l => l.CurseUntil > _sim.Tick)} food_rotted={_sim.Monsters.Lairs.Sum(l => l.Rotted)} curse_at={(Covens().LastOrDefault(l => l.HexPlayer >= 0) is { } cl ? $"{cl.HexX},{cl.HexZ}:{cl.HexPlayer}" : "none")} hexed_at={(Enumerable.Range(0, _sim.Units.Count).FirstOrDefault(i => _sim.Monsters.IsHexed(i), -1) is var hx and >= 0 ? $"{_sim.Units.X[hx].FloorToInt()},{_sim.Units.Z[hx].FloorToInt()}:{_sim.Units.Owner[hx]}" : "none")} " +
               $"necromancers={Necromancers().Count()} necro_state={Necromancers().Select(l => l.Necro.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} raisings={_sim.Monsters.Lairs.Sum(l => l.Raisings)} necro_raised={_sim.Monsters.Lairs.Sum(l => l.Raised)} risen={_sim.Monsters.Lairs.Sum(l => l.Risen.Count)} risen_marching={_sim.Monsters.Lairs.Sum(l => l.Marching.Count)} necros_slain={_sim.Monsters.Lairs.Count(l => l.Monster.Lair!.Necro != null && l.Cleared)} " +
               $"colossi_arrived={_sim.Combat.ColossiArrived} colossi_fallen={_sim.Combat.ColossiFallen} topple_hits={_sim.Combat.ToppleHits} toppling={_sim.Combat.Topplings.Count} colossi_hatched={_sim.Combat.ColossusHatched} " +
               $"boss_windups={_sim.Combat.Windups.Count} boss_moves={_sim.Combat.BossMoves} boss_landed={(_sim.Combat.Landings.Count > 0 ? _sim.Tick - _sim.Combat.Landings[^1].Tick : -1)} boss_hits={_sim.Combat.BossMoveHits} dodges={_sim.Combat.Dodges} dives={_sim.Combat.Dives} powers_dodged={_sim.Combat.PowersDodged} kegs_dodged={_sim.Combat.KegsDodged} oozes_dodged={_sim.Combat.OozesDodged} boss_interrupts={_sim.Combat.BossInterrupts} boss_finishers={_sim.Combat.BossFinishers} " +
               $"warlords={_sim.Monsters.Warlords.Count(l => !l.Cleared)} warlord_state={_sim.Monsters.Warlords.Select(l => l.Warlord.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} warlord_escapes={_sim.Monsters.Warlords.Sum(l => l.Escapes)} warband={_sim.Monsters.Warlords.Sum(l => l.Band.Count)} warlord_prepared={_sim.Monsters.Warlords.Select(l => l.Prepared.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} warlord_rival={_sim.Monsters.Warlords.Select(l => l.Rival).LastOrDefault(-1)} warlord_taunts={_sim.Events.All.Count(e => e.Kind == GameEventKind.WarlordTaunt)} " +
               $"hideouts={Hideouts().Count()} bandit_state={Hideouts().Select(l => l.Waylay.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} ambushes={Hideouts().Sum(l => l.Ambushes)} bandits_robbed={Hideouts().Sum(l => l.Robbed)} lying_in_wait={Enumerable.Range(0, _sim.Units.Count).Count(_sim.Monsters.LyingInWait)} " +
               $"hollows={_sim.Monsters.Lairs.Count(l => l.Monster.Lair!.Guise != null && !l.Cleared)} impostors={_sim.Monsters.Impostors.Count(m => m.State != GuiseState.Unmasked)} in_disguise={Enumerable.Range(0, _sim.Units.Count).Count(i => _sim.Units.Guise[i] != 0)} unmasked={_sim.Monsters.Unmaskings} skin_mischiefs={_sim.Monsters.Mischiefs} impostor_state={_sim.Monsters.Impostors.Select(m => m.State.ToString().ToLowerInvariant()).LastOrDefault() ?? "none"} " +
               $"{Main.Locusts?.Describe()} harvested_early={_sim.Happenings.HarvestedEarly} smudge_fires={_sim.Buildings.All.Count(b => b.Def.Smudge > 0 && b.Active)} gov_smudges={_sim.Automation.GovernorSmudges} gov_early={_sim.Automation.GovernorEarlyHarvests} gov_brands={_sim.Automation.GovernorBrands} " +
               $"burrows={_sim.Monsters.Lairs.Count(l => l.Monster.Lair!.Burrow != null && !l.Cleared)} burrowers_under={_sim.Monsters.Delves.Count(d => d.Under)} digging_in={_sim.Monsters.Delves.Count(d => !d.Under)} churn={_sim.Monsters.Churn.Count} bursts={_sim.Monsters.Bursts} driven_up={_sim.Monsters.DrivenUp} rumbles={_sim.Events.All.Count(e => e.Kind == GameEventKind.Rumbling)} burrow_loads={_sim.Monsters.Lairs.Where(l => l.Monster.Lair!.Burrow != null).Sum(l => l.Loads.Count)} " +
               $"flyers={Flyers().Count()} flying={Flyers().Count(_sim.Combat.Aloft)} player_flyers={Flyers().Count(i => _sim.Units.Owner[i] < Simulation.WildPlayer)} player_flying={Flyers().Count(i => _sim.Units.Owner[i] < Simulation.WildPlayer && _sim.Combat.Aloft(i))} snatched={_sim.Monsters.Lairs.Sum(l => l.Snatched)} flyer_loads={_sim.Monsters.Lairs.Where(l => l.Monster.Flies).Sum(l => l.Loads.Count)} flyers_raiding={_sim.Monsters.Lairs.Where(l => l.Monster.Flies).Sum(l => l.Raiders.Count)} " +
               $"gargoyles={Gargoyles().Count()} gargoyles_stone={Gargoyles().Count(_sim.Monsters.IsStone)} gargoyles_cracking={Gargoyles().Count(i => _sim.Units.Crack[i] > 0)} stoops={_sim.Monsters.Stoops} stranded={_sim.Monsters.Stranded} " +
               $"coves={_sim.Monsters.Coves.Count} cove_state={PirateState()} cove_raids={_sim.Monsters.Coves.Sum(c => c.Raids)} " +
               $"cursers={OwnCursers().Count} curses={_sim.Combat.CursesCast} cursed={_sim.Buildings.All.Count(b => b.Cursed > 0)} " +
               $"miners={OwnMiners().Count} undermining={Jobs(UnitJob.Undermine)} saboteurs={OwnSaboteurs().Count} sabotaging={Jobs(UnitJob.Sabotage)} sabotages={_sim.Economy.Sabotages} goods_spoiled={_sim.Economy.GoodsSpoiled} stalled={_sim.Buildings.All.Count(b => _sim.Economy.Stalled(b))} " +
               $"climbers={OwnClimbers().Count} climbing={Jobs(UnitJob.Climb)} climbs={_sim.Economy.Climbs} on_walls={OnWalls()} " +
               $"cutters={OwnCutters().Count} cutting={Jobs(UnitJob.CutRoad)} road_cuts={_sim.Economy.RoadCuts} roads_cut={_sim.Economy.RoadsCut} " +
               $"grove_casters={OwnCasters(Spell.GrowForest).Count} grove_trees={_sim.Spells.GroveTrees} " +
               $"walls={OwnWalls(BuildingKind.Wall)} gates={OwnWalls(BuildingKind.Gate)} bridges={OwnWalls(BuildingKind.Bridge)} wall_preview={_wallPreview.Count} " +
               $"ramps={OwnRamps()} ramp_top={RampTop} ramp_blocks={RampBlocks} ramp_builders={RampBuilders()} " +
               $"ladders={OwnLadders().Raising} ladders_up={OwnLadders().Up} siege_towers={OwnTowers().All} siege_towers_down={OwnTowers().Down} over_siege_tower={OverTowers()} siege_tower_at={TowerAt()} ladder_top={LadderTop} ladder_rungs={LadderRungs} drag_from={_wallX},{_wallZ} " +
               $"dams={OwnDams().Building} dams_done={OwnDams().Done} dam_top={DamTop} dam_blocks={DamBlocks} dam_builders={DamBuilders()} " +
               $"near_dam={NearDam()?.Id ?? 0} sluice_open={(NearDam()?.Open == true ? 1 : 0)} sluice_water={SluiceWater()} " +
               $"tier1={OwnTier(1)} tier2={OwnTier(2)} upgrading={OwnUpgrading()} posted={OwnPosted()} " +
               $"facings={OwnFacings()} towers={OwnWalls(BuildingKind.Tower)} posted_on_towers={OwnPosted(towers: true)} " +
               $"health={sel?.Health ?? 0} max_health={sel?.MaxHealth ?? 0} damaged={OwnDamaged()} repairing={Jobs(UnitJob.Repair)} salvaging={Jobs(UnitJob.Salvage)} mending={Jobs(UnitJob.Mend)} salvage_marked={_sim.Buildings.All.Count(b => b.Owner == LocalPlayer && b.Salvaging)} enemy_buildings={EnemyBuildings()} hidden_buildings={HiddenBuildings()} honour={_sim.Economy.Honour(LocalPlayer)} stones_dropped={_sim.Combat.StonesDropped} " +
               $"blood={_sim.Blood.Count} bleeding={Bleeding()} bled_out={_sim.Combat.BledOut} cleaning={cleaning} " +
               $"fellers={OwnFellers().Count} prospectors={OwnProspectors().Count} soundings={_sim.Economy.Soundings(LocalPlayer)} " +
               $"prospected={_sim.Economy.ProspectedOre(LocalPlayer).Count} felling={Jobs(UnitJob.Fell)} prospecting={Jobs(UnitJob.Prospect)} " +
               $"kindlers={OwnKindlers().Count} kindling={Jobs(UnitJob.Kindle)} burning={_sim.Fire.Count} burnt={_sim.Fire.BurntOut} " +
               $"charred={CharredNear()} struck={_sim.Lightning.Struck} grounded={_sim.Lightning.Grounded} well_doused={_sim.Fire.WellDoused} lots_traded={_sim.Economy.LotsTraded} order_lots={_sim.Economy.OrderLots} gold={_sim.Economy.Stock(LocalPlayer, Good.Gold)} food_price={_sim.Economy.PriceLevel(LocalPlayer, Good.Food)} wood_price={_sim.Economy.PriceLevel(LocalPlayer, Good.Wood)} " +
               $"chilled={OwnUnits(_sim.Combat.Chilled)} warmed={OwnUnits(_sim.Combat.KeptWarm)} " +
               $"falling_trees={_sim.Physics.FallingTrees.Count} aimed_felled={_sim.Physics.AimedLanded} tree_crushed={_sim.Physics.TreeCrushed} " +
               $"auto={auto} auto_all={(_sim.Economy.AutoWorkers(LocalPlayer) ? 1 : 0)} repeat={(sel?.Repeat == true ? 1 : 0)} stance={stance} shield_wall={walled} " +
               $"rebuild={(_sim.Economy.Rebuilds(LocalPlayer) ? 1 : 0)} ruins={OwnRuins()} " +
               $"take_cover={(_sim.Automation.TakesCover(LocalPlayer) ? 1 : 0)} covering={OwnCovering()} " +
               $"governor_task={(sel != null && _sim.Automation.Report(sel.Id) is { } gr ? gr.Task.ToString().ToLowerInvariant() : "none")} reserve_wood={_sim.Economy.Reserve(LocalPlayer, Good.Wood)} " +
               $"governor={(sel?.Governor ?? GovernorFocus.None).ToString().ToLowerInvariant()} governor_mode={(sel?.GovernorMode ?? GovernorMode.Off).ToString().ToLowerInvariant()} " +
               $"zones={_sim.Economy.Zones.Count(zn => zn.Owner == LocalPlayer)} zone_kinds={ZoneKinds()} paint_zone={PaintZone.ToString().ToLowerInvariant()} zone_preview={_zonePreview.Count} in_zones={InZones(out int outside)} outside_zones={outside} town_guard={(sel != null ? _sim.Combat.TownGuardCount(sel) : 0)} town_defence={(sel == null ? "none" : sel.TownDefenceOff ? "off" : "on")} town_alarm={(sel != null && sel.AlarmUntil > _sim.Tick ? 1 : 0)} " +
               $"dressed={BuildingDressing.Count} dressing_tris={BuildingDressing.Triangles} scaffolds={BuildingDressing.Scaffolds} modelled={BuildingDressing.Modelled} broken_models={BuildingDressing.BrokenCount} model_boxes={BuildingDressing.BoxesMade} model_boxes_shared={BuildingDressing.BoxesShared} model_updates={BuildingDressing.BoxUpdates} model_parts={BuildingModels.PartsMade} skin_shut_in={BuildingModels.SkinShutIn} skin_one_sided={BuildingModels.SkinOneSided} room_left_open={BuildingModels.RoomLeftOpen} " +
               $"houses={OwnKind(BuildingKind.House)} quarries={OwnKind(BuildingKind.Quarry)} " +
               $"quarrying={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Quarry)} " +
               $"fishing={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Quarry && _sim.Buildings.Get(u.JobTarget[i])?.Def.Shore == true)} " +
               $"saplings={_sim.Economy.Saplings.Count} trees_grown={_sim.Economy.TreesGrown} " +
               $"orchards={OwnKind(BuildingKind.Orchard)} orchards_grown={_sim.Buildings.All.Count(b => b.Owner == LocalPlayer && b.Active && b.Grown)} " +
               $"baskets={_sim.Buildings.All.Where(b => b.Owner == LocalPlayer).Sum(b => EconomySystem.Baskets(b))} " +
               $"ruin_near={NearRuin()?.Index ?? -1} ruin_searching={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Ruins.Searching(u.Id[i]) >= 0)} " +
               $"ruins_found={_sim.Ruins.Ruins.Count(r => r.SearchedBy == LocalPlayer)} " +
               $"vaults={_sim.Ruins.Vaults.Count} vaults_known={_sim.Ruins.Vaults.Count(v => _sim.Ruins.Knows(LocalPlayer, v))} " +
               $"vaults_guarded={_sim.Ruins.Vaults.Count(_sim.Ruins.Guarded)} vaults_searched={_sim.Ruins.Vaults.Count(v => v.SearchedBy == LocalPlayer)} " +
               $"vault_near={(NearRuin() is { Deep: true } nv ? nv.Index : -1)} slice_to={SelectionCutLevel()} " +
               $"haunts={_sim.Ruins.Haunts.Count} haunts_woken={_sim.Ruins.Haunts.Count(h => h.Guards != RuinSystem.Dormant)} " +
               $"wardfires_lit={_sim.Ruins.Haunts.Sum(h => h.Wardfires.Count(f => f.Lit))} haunts_laid={_sim.Ruins.Haunts.Count(h => h.Laid)} " +
               $"haunts_searched={_sim.Ruins.Haunts.Count(h => h.SearchedBy == LocalPlayer)} haunt_near={(NearRuin() is { Haunted: true } nh ? nh.Index : -1)} " +
               $"shades={Enumerable.Range(0, u.Count).Count(i => u.Hp[i] > 0 && _sim.Content.Units[u.Def[i]].Incorporeal > 0)} " +
               $"coaxing={_sim.Monsters.Coaxings.Count(c => c.Player == LocalPlayer)} coax_ticks={_sim.Monsters.Coaxings.Where(c => c.Player == LocalPlayer).Sum(c => c.Ticks)} " +
               $"befriended={_sim.Monsters.Befriended} beasts_kept={_sim.Monsters.Tamed(LocalPlayer)} auto_befriend={(_sim.Economy.AutoBefriends(LocalPlayer) ? 1 : 0)} " +
               $"bands={_sim.Bands.Bands.Count} band_near={NearBand()?.Index ?? -1} band_talking={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Bands.Talking(u.Id[i]) >= 0)} " +
               $"bands_joined={_sim.Bands.Bands.Count(b => b.JoinedBy == LocalPlayer)} " +
               $"companies={_sim.Mercs.Companies.Count} company_near={NearCompany()?.Index ?? -1} " +
               $"companies_hired={_sim.Mercs.Companies.Count(c => c.State == CompanyState.Hired && c.Holder == LocalPlayer)} " +
               $"company_soldiers={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Company[i] > 0)} " +
               $"company_at={string.Join(";", _sim.Mercs.Companies.Select(c => $"{c.Def.Id}@{c.X},{c.Z}"))} " +
               $"company_state={string.Join(";", _sim.Mercs.Companies.Select(c => c.State))} " +
               $"quests={_sim.Quests.Quests.Count} quest_near={NearQuest()?.Index ?? -1} quests_taken={_sim.Quests.Quests.Count(q => q.Has(LocalPlayer))} " +
               $"quests_done={_sim.Quests.Quests.Count(q => q.DoneBy == LocalPlayer)} " +
               $"sites_active={(_sim.Sites.Active ? 1 : 0)} sites_held={_sim.Sites.Held(LocalPlayer)} sites_leader={_sim.Sites.Leader} " +
               $"great_works={_sim.Ascendancy.Works.Count} great_work_left={(_sim.Ascendancy.Leading is { } gw ? _sim.Ascendancy.TicksLeft(gw) : -1)} " +
               $"great_work_owner={_sim.Ascendancy.Leading?.Owner ?? -1} by_ascendancy={(_sim.Match.ByAscendancy ? 1 : 0)} " +
               $"herds={_sim.Monsters.Herds.Count(h => !h.Cleared)} deer={_sim.Monsters.Herds.Sum(h => h.Pack.Count)} hunted={_sim.Economy.GameHunted} " +
               $"wilds={(_sim.Map.HasWilds ? 1 : 0)} stalker_dens={_sim.Monsters.Lairs.Count(l => l.Monster.Id == "shade_stalker" && !l.Cleared && !_sim.Quests.IsGuardDen(l))} " +
               $"stalkers={_sim.Monsters.Lairs.Where(l => l.Monster.Id == "shade_stalker" && !_sim.Quests.IsGuardDen(l)).Sum(l => l.Pack.Count)} " +
               $"dark_stage={_sim.DarkPower.Stage} dark_radius={_sim.DarkPower.Radius} dark_next={_sim.DarkPower.TicksToNextStage} " +
               $"broods={_sim.DarkPower.Broods.Count} brood_beasts={_sim.DarkPower.Broods.Sum(b => b.Beasts.Count)} " +
               $"omens={_sim.Omens.Past.Count} omen_next={_sim.Omens.NextAt - _sim.Tick} stars_landed={_sim.Omens.Past.Count(o => o.Landed)} " +
               $"world_events={_sim.Happenings.Past.Count} world_event={_sim.Happenings.Current?.Def.Id ?? "none"} event_on={(_sim.Happenings.Current?.On == true ? 1 : 0)} " +
               $"event_left={_sim.Happenings.Current?.Left ?? 0} event_landed={_sim.Happenings.Past.Count(e => e.Landed)} at_fair={(_sim.Happenings.AtFair(LocalPlayer) ? 1 : 0)} fair_check={_sim.Happenings.CheckFair(LocalPlayer, 0)} " +
               $"fair_traded={(_sim.Happenings.Past.Count > 0 ? _sim.Happenings.Past[^1].Traded[LocalPlayer] : 0)} " +
               $"eclipsed={(_sim.Conditions.Eclipsed ? 1 : 0)} omen_crystal={OmenCrystal()} " +
               $"survival={_sim.Survival} waves_came={_sim.Waves.Came} waves_beaten={_sim.Waves.Beaten} wave_warned={(_sim.Waves.Warned ? 1 : 0)} " +
               $"wave_from={_sim.Waves.NextBearing} waves_out={_sim.Waves.Out.Count} wave_monsters={_sim.Waves.MonstersOut} wave_score={_sim.Waves.Score} " +
               $"boons_offered={_sim.Waves.Offer.Count} boons_held={_sim.Waves.Held.Count} next_twists={(_sim.Waves.Warned ? _sim.Waves.TwistsOf(_sim.Waves.Came + 1).Count : 0)} wave_bursts={_sim.Waves.Burst} " +
               $"match_over={(_sim.Match.Over ? 1 : 0)} " +
               $"landfall={(_sim.Landfall ? 1 : 0)} camp_work={_sim.Landings.Camp(LocalPlayer)?.Work ?? -1} landing={_sim.Landings.PartyLeft} " +
               $"aboard={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Aboard[i] != 0)} " +
               $"hall_up={(_sim.Economy.TownHall(LocalPlayer) != null ? 1 : 0)} " +
               $"sites_left={_sim.Sites.TicksLeft} sites_claim={_sim.Ruins.Ruins.Max(r => (int?)r.Claim) ?? 0} " +
               $"ore={stock[(int)Good.IronOre]} coal={stock[(int)Good.Coal]} crystal={stock[(int)Good.Crystal]} gold={stock[(int)Good.Gold]} mining_gold={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Gather && u.JobBlock[i] == BlockType.GoldOre)} mana={_sim.Economy.Player(LocalPlayer).Mana} souls_reaped={_sim.Economy.SoulsReaped} soul_mended={_sim.Combat.SoulMended} risen_again={_sim.Combat.RisenAgain} " +
               $"planks={stock[(int)Good.Planks]} sawmills={OwnWorkshops(Good.Planks)} sawyers={WorkshopWorkers(Good.Planks)} " +
               $"cut_stone={stock[(int)Good.CutStone]} herbs={stock[(int)Good.Herbs]} picking_herbs={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Gather && u.JobBlock[i] == BlockType.Herb)} herbal_heals={(_sim.Combat.HealsWithHerbs(LocalPlayer) ? 1 : 0)} mason_yards={OwnWorkshops(Good.CutStone)} masons={WorkshopWorkers(Good.CutStone)} " +
               $"shrines={OwnKind(BuildingKind.Shrine)} keepers={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Haul && _sim.Buildings.Get(u.JobTarget[i])?.Def.Kind == BuildingKind.Shrine)} " +
               $"farms={OwnKind(BuildingKind.Farm)} barracks={OwnKind(BuildingKind.Barracks)} storehouses={OwnKind(BuildingKind.Storehouse)} " +
               $"catapults={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].Id == "catapult")} " +
               $"rams={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].Id == "battering_ram")} " +
               $"craters={_sim.Combat.Craters} " +
               $"bombers={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].Keg != null)} kegs={_sim.Combat.KegsBlown} " +
               $"siege_workshops={_sim.Buildings.All.Count(b => b.Owner == LocalPlayer && b.Active && b.Def.Id == "siege_workshop")} " +
               $"ships={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].IsBoat)} " +
               $"sea_watch={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Boats.DutyOf(i) != SeaDuty.None)} " +
               $"sea_blockade={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Boats.DutyOf(i) == SeaDuty.Blockade)} " +
               $"sea_raid={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Boats.DutyOf(i) == SeaDuty.Raid)} " +
               $"aboard={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Aboard[i] != 0)} " +
               $"grappling={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Grapple)} " +
               $"grappled={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Boats.GrappledTo(i) >= 0)} " +
               $"boarders_crossed={_sim.Boats.BoardersCrossed} deck_blows={_sim.Combat.DeckBlows} boats_taken={_sim.Boats.BoatsTaken} " +
               $"ship_at={Enumerable.Range(0, u.Count).Where(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].IsBoat).Select(i => $"{u.X[i].FloorToInt()},{u.Z[i].FloorToInt()}").FirstOrDefault() ?? "none"} " +
               $"fishing_boats={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && _sim.Content.Units[u.Def[i]].IsFisher)} " +
               $"boats_fishing={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Fish && u.Phase[i] == JobPhase.Working)} " +
               $"food_caught={_sim.Economy.Player(LocalPlayer).Gathered[(int)Good.Food]} " +
               $"docks={_sim.Buildings.All.Count(b => b.Owner == LocalPlayer && b.Active && b.Def.Id == "dock")} " +
               $"unit={(first >= 0 ? _sim.Content.Units[u.Def[first]].Id : "none")} xp={(first >= 0 ? u.Xp[first] : 0)} " +
               $"can_evolve={canEvolve} evolved={evolved} heroes={heroes} auto_evolve={(autoForms.Count > 0 ? string.Join(',', autoForms) : "none")} " +
               $"beaten={beaten} monsters={monsters} riders={riders} wild={wild} lairs={lairs} " +
               $"prisoners={_sim.Prisoners.Held(LocalPlayer)} captured={_sim.Prisoners.Captured(LocalPlayer)} prisoners_taken={_sim.Prisoners.Taken} " +
               $"prisoners_marching={_sim.Prisoners.All.Count(p => p.Stage == PrisonerStage.Marching)} prisoners_held={_sim.Prisoners.All.Count(p => p.Stage is PrisonerStage.Held or PrisonerStage.Working or PrisonerStage.WinningOver)} " +
               $"prisoner_row={(SelectedPrisoners(false).Count + SelectedPrisoners(true).Count > 0 ? 1 : 0)} " +
               $"wild_feuding={Enumerable.Range(0, u.Count).Count(i => _sim.Monsters.IsWild(i) && u.Target[i] != 0 && _sim.Monsters.Feuds(i, u.IndexOf(u.Target[i])))} " +
               $"wild_kills={_sim.Monsters.Lairs.Sum(l => l.Kills)} dens_taken={_sim.Monsters.Lairs.Count(l => l.TakenBy != 0)} " +
               $"riled_packs={_sim.Monsters.Lairs.Count(l => !l.Cleared && _sim.Monsters.Riled(l))} " +
               $"lair_kinds={string.Join(',', _sim.Monsters.Lairs.Where(l => !l.Cleared).GroupBy(l => l.Monster.Id).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Count()}"))} " +
               $"den_usable={(UsableDen() != null ? 1 : 0)} dens_used={densUsed} den_buildings={lodges} den_forms={denForms} relics={relics} dropped_items={_sim.Items.Items.Count} item0_at={(_sim.Items.Items.Count > 0 ? $"{_sim.Items.Items[0].X},{_sim.Items.Items[0].Y},{_sim.Items.Items[0].Z}" : "none")} " +
               $"city={(_sim.Cities.Get(SelectedCity)?.Def.Id ?? "none")} holder={town?.Holder ?? -1} " +
               $"totem_owner={(town != null ? _sim.Cities.Totem(town)?.Owner ?? -1 : -1)} guards={town?.Guards.Count() ?? 0} " +
               $"guards_owner={(town != null && town.Guards.Any() ? u.Owner[u.IndexOf(town.Guards.First())] : -1)} tribute={town?.Caravans.Count ?? 0} " +
               $"pool={town?.Ready ?? 0} caravans={caravans} auto_caravans={autoCaravans} trading={trading} markets={markets} mercs={mercs} " +
               $"bridge={(town?.HasBridge == true ? 1 : 0)} tolls={town?.Tolls ?? 0} feud={town?.FeudWith(LocalPlayer) ?? 0} " +
               $"orders_posted={town?.OrdersPosted ?? 0} orders_filled={_sim.Cities.OrdersFilled} order={(town?.HasOrder == true ? Goods.Name(town.Want.Good).ToLowerInvariant().Replace(' ', '_') : "none")} " +
               $"idle={_sim.Economy.IdleWorkers(LocalPlayer).Count} idle_buildings={_sim.Economy.IdleBuildings(LocalPlayer).Count} army={_sim.Combat.ArmyUnits(LocalPlayer).Count} defenders={_sim.Combat.TownDefenders(LocalPlayer).Count} " +
               $"scouts={_sim.Combat.Scouts(LocalPlayer).Count} exploring={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Combat[i] == CombatOrder.Explore)} " +
               $"patrolling_area={Enumerable.Range(0, u.Count).Count(i => u.Owner[i] == LocalPlayer && u.Combat[i] == CombatOrder.PatrolArea)} area_preview={_areaPreview.Count} selected_scouts={own.Count(id => _sim.Combat.Scouting(u.IndexOf(id)))} " +
               $"selected_workers={_selected.Count(id => u.IndexOf(id) is int k && k >= 0 && _sim.Content.Units[u.Def[k]].Role == UnitRole.Worker)} camera={cam.X},{cam.Z} " +
               $"dusk_tree={duskState} warden={warden} staff={staff} staff_at={staffAt} tending={tending} bloom_ready={(StaffSelected() is int sb && sb != 0 && dusk.CanBloom(u.IndexOf(sb)) ? 1 : 0)} " +
               $"formation={inFormation} line_preview={_formationPreview.Count} spread={Spread(own)} " +
               DescribeArmies(sel);
    }

    /// <summary>Your units walking into range to raise an earth wall.</summary>
    private int OwnCasting()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Spells.Casting(_sim.Units.Id[i])) n++;
        return n;
    }

    /// <summary>Earth walls of yours standing now.</summary>
    private int OwnEarthWalls()
    {
        int n = 0;
        foreach (var wall in _sim.Spells.Walls)
            if (wall.Owner == LocalPlayer) n++;
        return n;
    }

    /// <summary>Chasms of yours open now, and how many of their blocks are still open (air).</summary>
    private int OwnChasms(out int open)
    {
        int n = 0;
        open = 0;
        foreach (var chasm in _sim.Spells.Chasms)
        {
            if (chasm.Owner != LocalPlayer) continue;
            n++;
            foreach (var (x, y, z) in chasm.Blocks)
                if (_sim.World.Get(x, y, z) == BlockType.Air) open++;
        }
        return n;
    }

    /// <summary>Units (anyone's) standing in an open chasm, below the ground it was cut from.</summary>
    /// <summary>Floods of yours under water now, and how many of their blocks are still water.</summary>
    private int OwnFloods(out int water)
    {
        int n = 0;
        water = 0;
        foreach (var pool in _sim.Spells.Floods)
        {
            if (pool.Owner != LocalPlayer) continue;
            n++;
            foreach (var (x, y, z) in pool.Blocks)
                if (_sim.World.Get(x, y, z) == BlockType.Water) water++;
        }
        return n;
    }

    /// <summary>Your finished fairy rings (the Fey), and the trees they channel from between them.</summary>
    private int FairyRings(out int trees)
    {
        int n = 0;
        trees = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer || b.Def.Nature == null || !b.Active) continue;
            n++;
            trees += _sim.Economy.NatureTrees(b);
        }
        return n;
    }

    /// <summary>Units of yours hiding as they stand still (Clan Kage's shinobi and kunoichi).</summary>
    /// <summary>Illusions of yours (the Fey's Glamour).</summary>
    /// <summary>Units sick with Clan Kage's plague now, anyone's (for the scripted-input print).</summary>
    private int SickUnits()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Plagued[i] > 0) n++;
        return n;
    }

    private int OwnIllusions()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Units.Illusion[i] > 0) n++;
        return n;
    }

        private int OwnHiding()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.Hiding(i)) n++;
        return n;
    }

    /// <summary>Units of anyone's blinded by a pall of darkness (Clan Kage's Blinding dark).</summary>
    private int Blinded()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Combat.Blinded(i)) n++;
        return n;
    }

    /// <summary>Units of yours lying hidden in the water (the Reptilians).</summary>
    private int OwnRooted()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.TakenRoot(i)) n++;
        return n;
    }

    private int OwnLurking()
    {
        int n = 0;
        for (int i = 0; i < _sim.Units.Count; i++)
            if (_sim.Units.Owner[i] == LocalPlayer && _sim.Combat.Lurking(i)) n++;
        return n;
    }

    private int InChasm()
    {
        var u = _sim.Units;
        int n = 0;
        foreach (var chasm in _sim.Spells.Chasms)
        {
            var open = new HashSet<(int, int, int)>(chasm.Blocks);
            for (int i = 0; i < u.Count; i++)
                if (open.Contains((u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()))) n++;
        }
        return n;
    }

    /// <summary>Ice bridges of yours holding now, their ice blocks, and how many of them are cracking.</summary>
    private int OwnIce(out int blocks, out int cracking)
    {
        int n = 0;
        blocks = cracking = 0;
        foreach (var ice in _sim.Spells.IceBridges)
        {
            if (ice.Owner != LocalPlayer) continue;
            n++;
            if (_sim.Spells.Cracking(ice)) cracking++;
            foreach (var (x, y, z) in ice.Blocks)
                if (_sim.World.Get(x, y, z) == BlockType.Ice) blocks++;
        }
        return n;
    }

    /// <summary>Blocks of your standing earth walls still there (not dug away).</summary>
    private int OwnEarthBlocks()
    {
        int n = 0;
        foreach (var wall in _sim.Spells.Walls)
            if (wall.Owner == LocalPlayer)
                foreach (var (x, y, z) in wall.Blocks)
                    if (_sim.World.Get(x, y, z) is BlockType.Soil or BlockType.Grass) n++;
        return n;
    }

    /// <summary>Your walls and gates of a tier (0 the barrier, 1 the wooden wall, 2 the stone wall).</summary>
    private int OwnTier(int tier)
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.IsWall && b.Def.FacingOf == null && b.Def.Tier == tier) n++;
        return n;
    }

    /// <summary>Your buildings of a kind, built or going up (not plans).</summary>
    /// <summary>For the scripted print: crystal blocks in the craters of the stars that landed.</summary>
    private int OmenCrystal()
    {
        int n = 0;
        foreach (var o in _sim.Omens.Past)
        {
            if (!o.Landed) continue;
            int r = o.Def.Radius + 1;
            for (int x = o.X - r; x <= o.X + r; x++)
            for (int z = o.Z - r; z <= o.Z + r; z++)
            for (int y = Math.Max(0, o.Y - 8); y <= o.Y; y++)
                if (_sim.World.InBounds(x, y, z) && _sim.World.Get(x, y, z) == BlockType.Crystal) n++;
        }
        return n;
    }

    private int OwnWorkshops(Good makes)
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.Kind == BuildingKind.Workshop && b.Def.Makes == makes && !b.Planned) n++;
        return n;
    }

    private int WorkshopWorkers(Good makes)
    {
        var u = _sim.Units;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && u.Job[i] == UnitJob.Haul && _sim.Buildings.Get(u.JobTarget[i]) is { } b
                && b.Def.Kind == BuildingKind.Workshop && b.Def.Makes == makes) n++;
        return n;
    }

    /// <summary>
    /// Your buildings other than town halls whose middle column is in a zone of their kind (see
    /// <see cref="EconomySystem.ZoneFor"/>), and in <paramref name="outside"/> those that are not, for the UI print.
    /// </summary>
    private int InZones(out int outside)
    {
        int inside = outside = 0;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != LocalPlayer || b.Def.Kind == BuildingKind.TownHall) continue;
            if (_sim.Economy.ZoneAt(LocalPlayer, (b.X + b.MaxX) / 2, b.Z + b.Def.SizeZ / 2) == EconomySystem.ZoneFor(b.Def.Kind)) inside++;
            else outside++;
        }
        return inside;
    }

    /// <summary>Your armies and the selected one, for the UI print.</summary>
    private string DescribeArmies(Building? sel)
    {
        var a = SelectedArmy();
        string Lower(object o) => o.ToString()!.ToLowerInvariant();
        return $"armies={_sim.Armies.All.Count(x => x.Owner == LocalPlayer)} army_id={a?.Id ?? 0} army_size={a?.Count ?? 0} " +
               $"army_body={(a != null ? a.Members.Count(a.InBody) : 0)} army_goal={(a != null ? Lower(a.Goal) : "none")} " +
               $"army_state={(a != null ? Lower(a.State) : "none")} army_formation={(a?.Formation == true ? 1 : 0)} army_siege={(a?.Siege == true ? 1 : 0)} army_siege_step={(a != null ? Lower(a.Step) : "none")} " +
               $"army_way={(a != null ? Lower(a.Approach) : "none")} army_using={(a != null ? Lower(a.Using) : "none")} army_way_why={(a != null ? Lower(a.Why) : "none")} " +
               $"army_way_dropped={(a is { DroppedWhy: not SiegeWhy.None } ? Lower(a.Dropped) + ":" + Lower(a.DroppedWhy) : "none")} army_way_changes={a?.Changes ?? 0} army_dig={(a != null ? Lower(a.Dig) : "none")} " +
               $"army_counters={(a?.Counters == true ? 1 : 0)} army_counter={(a != null && _sim.Armies.CounterPlan(a).Unit is { } cu ? cu.Id : "none")} " +
               $"army_learns={(a?.Learns == true ? 1 : 0)} army_learned={(a is { Learned: not ArmyTactic.None } ? Lower(a.Learned).Replace(", ", "+") : "none")} " +
               $"army_rotates={(a?.Rotates == true ? 1 : 0)} army_resting={a?.RestingCount ?? 0} army_swaps={a?.Swaps ?? 0} " +
               $"army_reserve={(a?.HoldsReserve == true ? 1 : 0)} army_reserve_step={(a != null ? Lower(a.Reserve) : "none")} army_reserve_count={a?.ReserveCount ?? 0} army_reserve_strikes={a?.ReserveStrikes ?? 0} " +
               $"army_reads={(a?.ReadsBattle == true ? 1 : 0)} army_answers={(a?.AnswersCalls == true ? 1 : 0)} army_rescue={a?.RescueFor ?? 0} army_rescue_step={a?.Rescue.ToString().ToLowerInvariant() ?? "none"} army_calling={a?.Calling.ToString().ToLowerInvariant() ?? "none"} " +
               $"army_adapts={(a?.Adapts == true ? 1 : 0)} army_tactics={(a is { Tactics: not ArmyTactic.None } ? Lower(a.Tactics).Replace(", ", "+") : "none")} " +
               $"army_stance={(a != null ? Lower(a.Stance) : "none")} army_fall_back={a?.FallBack ?? 0} army_kept={(a is { Keep: true } ? a.KeptAt : 0)} " +
               $"army_at={(a != null ? $"{a.PosX},{a.PosZ}" : "none")} army_goal_at={(a is { Goal: not ArmyGoal.None } ? $"{a.X},{a.Z}" : "none")} " +
               $"army_join={ArmyToJoin()?.Id ?? 0} goal_tool={Lower(GoalTool)} road_end={(_roadEnd != null ? 1 : 0)} " +
               $"rally_army={sel?.RallyArmy ?? 0} hosts={_sim.Armies.Hosts.Count(h => h.Owner == LocalPlayer)} army_host={a?.Host ?? 0} " +
               $"general={Lower(_sim.Armies.GeneralOf(LocalPlayer)?.Strategy ?? WarStrategy.None)} general_note={Lower(_sim.Armies.GeneralOf(LocalPlayer)?.Note ?? GeneralNote.None)} " +
               $"under_general={_sim.Armies.Commanded(LocalPlayer).Count} army_under_general={(a?.UnderGeneral == true ? 1 : 0)} army_task={Lower(a?.Task ?? GeneralTask.None)} general_tries={_sim.Armies.GeneralOf(LocalPlayer)?.Tries ?? 0} " +
               $"army_joint={(a != null ? Lower(a.Joint) : "none")} armies_selected={SelectedArmies().Count} " +
               $"army_plan={(a != null ? Lower(a.Plan) : "none")} army_style={(a != null ? Lower(ArmySystem.StyleOf(a)) : "none")} army_rules={a?.PlanRules.Count ?? 0} " +
               $"army_rule_list={(a is { PlanRules.Count: > 0 } ? string.Join("+", a.PlanRules.Select(r => $"{Lower(r.When)}:{Lower(r.Do)}")) : "none")} " +
               $"army_acting={(a != null && ArmySystem.ActingRule(a) is { } ar ? $"{Lower(ar.When)}:{Lower(ar.Do)}" : "none")} " +
               $"army_ambush={(a != null ? Lower(a.Ambush) : "none")} army_hidden={a?.HiddenCount ?? 0} army_springs={a?.Springs ?? 0} " +
               $"army_surprises={a?.Surprises ?? 0} army_slips={a?.Slips ?? 0} army_hide_at={(a is { Ambush: not AmbushStep.None } ? $"{a.HideX},{a.HideZ}" : "none")} army_trap={(a is { Goal: ArmyGoal.Waylay } ? $"{a.X},{a.Z}" : "none")} army_trap_why={(a != null ? Lower(a.TrapWhy) : "none")} army_trap_moves={a?.TrapMoves ?? 0} " +
               $"ambush_blows={_sim.Combat.AmbushBlows}";
    }

    /// <summary>The kinds of your painted zones, for the UI print: "farms,homes", or "none".</summary>
    private string ZoneKinds()
    {
        var kinds = _sim.Economy.Zones.Where(zn => zn.Owner == LocalPlayer).Select(zn => zn.Kind == ZoneKind.KeepClear ? "keep-clear" : zn.Kind.ToString().ToLowerInvariant())
            .Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
        return kinds.Count > 0 ? string.Join(',', kinds) : "none";
    }

    private int OwnKind(BuildingKind kind)
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.Kind == kind && !b.Planned) n++;
        return n;
    }

    /// <summary>Your ruins that rebuild orders will put back.</summary>
    /// <summary>Your workers taking cover now (see <see cref="TakeCoverCommand"/>).</summary>
    private int OwnCovering()
    {
        int n = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && _sim.Automation.TakingCover(u.Id[i], out _)) n++;
        return n;
    }

    private int OwnRuins()
    {
        int n = 0;
        foreach (var r in _sim.Automation.Ruins)
            if (r.Owner == LocalPlayer) n++;
        return n;
    }

    /// <summary>The columns of facing on your stone walls and gates (sites too).</summary>
    private int OwnFacings()
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.FacingOf != null) n++;
        return n;
    }

    /// <summary>Your walls and gates being upgraded.</summary>
    private int OwnUpgrading()
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Upgrade != null) n++;
        return n;
    }

    /// <summary>Your units standing on top of a wall, gate or tower; or on a tower only.</summary>
    private int OwnPosted(bool towers = false)
    {
        int n = 0;
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == LocalPlayer && _sim.Economy.WallUnder(i) is { } b && (!towers || b.Def.IsTower)) n++;
        return n;
    }

    /// <summary>Your buildings of a kind; of walls and gates, those of the line itself, not their facings.</summary>
    private int OwnWalls(BuildingKind kind)
    {
        int n = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == LocalPlayer && b.Def.Kind == kind && b.Def.FacingOf == null) n++;
        return n;
    }

    /// <summary>The columns the units stand in, as min_x,min_z,max_x,max_z ("none" for no units).</summary>
    private string Spread(List<int> ids)
    {
        if (ids.Count == 0) return "none";
        var u = _sim.Units;
        int x0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, z1 = int.MinValue;
        foreach (int id in ids)
        {
            int i = u.IndexOf(id);
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            (x0, z0, x1, z1) = (Math.Min(x0, x), Math.Min(z0, z), Math.Max(x1, x), Math.Max(z1, z));
        }
        return $"{x0},{z0},{x1},{z1}";
    }

    /// <summary>Road blocks on top of the ground within 64 columns of the local player's town halls (for scripted checks).</summary>
    private int TownRoads()
    {
        var w = _sim.World;
        int n = 0;
        var seen = new HashSet<(int, int)>();
        foreach (var t in _sim.Automation.Towns(LocalPlayer))
        {
            int cx = t.Hall.X + t.Hall.Def.SizeX / 2, cz = t.Hall.Z + t.Hall.Def.SizeZ / 2;
            for (int x = Math.Max(0, cx - 64); x < Math.Min(w.SizeX, cx + 64); x++)
                for (int z = Math.Max(0, cz - 64); z < Math.Min(w.SizeZ, cz + 64); z++)
                {
                    int y = Rts.Sim.Units.Walk.GroundLevel(w, x, z);
                    if (y >= 1 && w.Get(x, y - 1, z) == BlockType.Road && seen.Add((x, z))) n++;
                }
        }
        return n;
    }
}
