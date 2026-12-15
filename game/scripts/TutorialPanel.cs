using Godot;
using Rts.Sim;
using Rts.Sim.Tutorial;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The tutorial's steps panel (issue #402): in a match started with the start screen's Tutorial button, a panel on the
/// right shows the step to take now (what to do and which keys or buttons do it, with a count where the step has one),
/// the steps done above it ticked and the next one under it, and a line of how many are done. Each step is checked
/// off from the match by <see cref="TutorialGuide"/>; this panel tells it when the camera has moved and when one of your
/// workers is selected. Skip passes over a step, Hide folds the panel down to its title bar (Show opens it again). When
/// every step is done it says so and offers Close. Named tutorial_panel, with tutorial_title, tutorial_step,
/// tutorial_text, tutorial_skip and tutorial_hide, for scripted input.
/// </summary>
public partial class TutorialPanel : CanvasLayer
{
    private const float Width = 380;

    private Simulation _sim = null!;
    private CameraRig _rig = null!;
    private PlayerControl _control = null!;
    private TutorialGuide _guide = null!;
    private Vector3 _startPosition;
    private Vector3 _startView;
    private bool _cameraMoved;
    private bool _folded;
    private bool _closed;

    private PanelContainer _panel = null!;
    private Label _title = null!, _count = null!, _done = null!, _step = null!, _text = null!, _next = null!;
    private Control _body = null!;
    private Button _skip = null!, _hide = null!;

    public TutorialGuide Guide => _guide;

    public void Init(Simulation sim, int player, CameraRig rig, PlayerControl control)
    {
        _sim = sim;
        _rig = rig;
        _control = control;
        _guide = new TutorialGuide(sim, player);
        _startPosition = rig.Position;
        _startView = View();
        Layer = 3;

        _panel = new PanelContainer { Name = "tutorial_panel" };
        _panel.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, new Color(0.85f, 0.68f, 0.3f), alpha: 0.94f, margin: 14));
        _panel.CustomMinimumSize = new Vector2(Width, 0);
        _panel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _panel.GrowHorizontal = Control.GrowDirection.Begin;
        // Under the Surrender, Save, Sound and Options buttons in the top right corner, left of the height slice slider.
        _panel.OffsetRight = -112;
        _panel.OffsetLeft = -112 - Width;
        _panel.OffsetTop = 180;
        AddChild(_panel);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        _panel.AddChild(column);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 8);
        column.AddChild(top);
        _title = Hud.MakeLabel("Tutorial", 18);
        _title.Name = "tutorial_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(_title);
        _count = Hud.MakeLabel("", 14);
        _count.ThemeTypeVariation = UiStyle.Dim;
        top.AddChild(_count);
        _hide = Hud.MakeButton("Hide");
        _hide.Name = "tutorial_hide";
        _hide.ToggleMode = false;
        _hide.TooltipText = "Fold the tutorial down to its title, or open it again. The steps are still checked off.";
        Hud.Frame(_hide, Hud.PlainColour);
        _hide.Pressed += ToggleFold;
        top.AddChild(_hide);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        column.AddChild(body);
        _body = body;
        _done = Wrapped(13);
        _done.ThemeTypeVariation = UiStyle.Dim;
        body.AddChild(_done);
        _step = Hud.MakeLabel("", 20);
        _step.Name = "tutorial_step";
        _step.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        body.AddChild(_step);
        _text = Wrapped(15);
        _text.Name = "tutorial_text";
        body.AddChild(_text);
        _next = Wrapped(13);
        _next.ThemeTypeVariation = UiStyle.Dim;
        body.AddChild(_next);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        body.AddChild(row);
        _skip = Hud.MakeButton("Skip step");
        _skip.Name = "tutorial_skip";
        _skip.ToggleMode = false;
        _skip.TooltipText = "Pass over this step and go on to the next one.";
        Hud.Frame(_skip, Hud.PlainColour);
        _skip.Pressed += SkipOrClose;
        row.AddChild(_skip);
        Refresh();
        // The steps name keys: they follow the player's own.
        KeyBindings.Changed += Refresh;
        TreeExiting += () => KeyBindings.Changed -= Refresh;
    }

    private static Label Wrapped(int size)
    {
        var label = Hud.MakeLabel("", size);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Width - 28, 0);
        return label;
    }

    private Vector3 View() => new(_rig.Yaw, _rig.Pitch, _rig.Distance);

    private void ToggleFold()
    {
        _folded = !_folded;
        Refresh();
    }

    private void SkipOrClose()
    {
        if (_guide.Finished)
        {
            _closed = true;
            _panel.Visible = false;
            return;
        }
        _guide.Skip();
        Refresh();
    }

    public override void _Process(double delta)
    {
        if (_closed) return;
        if (!_cameraMoved)
            _cameraMoved = _rig.Position.DistanceTo(_startPosition) > 2f || (View() - _startView).Length() > 3f;
        if (_guide.Update(_cameraMoved, WorkerSelected())) Refresh();
        else if (Counted(_guide.Step)) Refresh(); // the count moves on its own
    }

    private static bool Counted(TutorialStep step) =>
        step is TutorialStep.GatherWood or TutorialStep.TrainSoldiers or TutorialStep.WinFight;

    /// <summary>True if one of the player's workers is selected now.</summary>
    private bool WorkerSelected()
    {
        var u = _sim.Units;
        foreach (int id in _control.Selected)
        {
            if (!u.Exists(id)) continue;
            int i = u.IndexOf(id);
            if (u.Owner[i] == _guide.Player && _sim.Content.Units[u.Def[i]].Role == UnitRole.Worker) return true;
        }
        return false;
    }

    private void Refresh()
    {
        var step = _guide.Step;
        int done = (int)step;
        _count.Text = $"{done} of {TutorialGuide.StepCount}";
        _hide.Text = _folded ? "Show" : "Hide";
        _body.Visible = !_folded;
        if (_guide.Finished)
        {
            _done.Text = "";
            _step.Text = "Tutorial complete";
            _text.Text = "You have played a whole match, from the first house to the rival's fall. There is much more to find: " +
                         "walls and towers, digging and tunnels, monsters and their lairs, city-states, magic and each faction's own techs. " +
                         $"The Controls tab under the minimap ({K("controls_tab")}) lists every key.";
            _next.Text = "";
            _done.Visible = false;
            _skip.Text = "Close";
            return;
        }
        _done.Text = done == 0 ? "" : "Done: " + Title(step - 1) + (_guide.Skipped(step - 1) ? " (skipped)" : "");
        var (have, need) = _guide.Progress(step);
        _step.Text = $"{done + 1}. {Title(step)}" + (need > 1 ? $"  {have}/{need}" : "");
        _text.Text = Text(step);
        _next.Text = step + 1 < TutorialStep.Done ? "Next: " + Title(step + 1) : "Last step";
        _skip.Text = "Skip step";
        _done.Visible = _done.Text.Length > 0;
    }

    /// <summary>The faction's own name for a shared building (the Deepfolk's brood chamber for the barracks).</summary>
    private string Building(string id) =>
        _sim.Economy.Faction(_guide.Player).Own(_sim.Content.Building(id)).Name.ToLowerInvariant();

    /// <summary>The key an action is on now (the player may have put it on another).</summary>
    private static string K(string id) => KeyBindings.Text(id);

    private string Title(TutorialStep step) => step switch
    {
        TutorialStep.LookAround => "Look around",
        TutorialStep.SelectWorkers => "Select your workers",
        TutorialStep.GatherWood => "Gather wood",
        TutorialStep.BuildHouse => $"Build a {Building("house")}",
        TutorialStep.BuildFarm => $"Build a {Building("farm")}",
        TutorialStep.TrainWorker => "Train a worker",
        TutorialStep.BuildBarracks => $"Build a {Building("barracks")}",
        TutorialStep.TrainSoldiers => "Train soldiers",
        TutorialStep.Research => "Research Farming",
        TutorialStep.FindRival => "Find your rival",
        TutorialStep.WinFight => "Win a fight",
        TutorialStep.Win => "Win the match",
        _ => "",
    };

    private string Text(TutorialStep step) => step switch
    {
        TutorialStep.LookAround =>
            $"{K("camera_up")}{K("camera_left")}{K("camera_down")}{K("camera_right")} or the arrow keys pan the camera, {K("camera_turn_left")} and {K("camera_turn_right")} turn it, " +
            $"{K("camera_tilt_up")} and {K("camera_tilt_down")} tilt it and the mouse wheel zooms. " +
            "Middle-drag orbits. Your town hall is in front of you.",
        TutorialStep.SelectWorkers =>
            "Left-drag a box around some of your workers to select them, or click one. The panel at the bottom shows what is " +
            $"selected. The Idle workers button (or {K("idle_worker")}) picks one with nothing to do.",
        TutorialStep.GatherWood =>
            $"With workers selected, right-click a tree. They chop it and carry the wood to your town hall. Gather {TutorialGuide.WoodGoal} wood. " +
            "Your goods are counted along the top bar.",
        TutorialStep.BuildHouse =>
            $"Houses make room for more people (the number beside your goods: people over room). Select workers, press {K("build_house")}, " +
            $"and click open ground to place a {Building("house")}. The selected workers build it.",
        TutorialStep.BuildFarm =>
            $"Food feeds your people and pays for soldiers. Once Farming is researched, select workers, press {K("build_farm")} and place a " +
            $"{Building("farm")} near your town hall; workers with nothing else to do farm it.",
        TutorialStep.TrainWorker =>
            $"Click your town hall and press {K("train")} (or its Train button) to train a worker. More workers gather faster. " +
            $"{K("auto")} makes the selected workers automatic, so they find work on their own.",
        TutorialStep.BuildBarracks =>
            $"Soldiers come from a {Building("barracks")}. Select workers, press {K("build_barracks")} and place one.",
        TutorialStep.TrainSoldiers =>
            $"Click the finished {Building("barracks")} and train {TutorialGuide.SoldierGoal} soldiers with its buttons (or {K("train")}). " +
            "Right-click the ground with the barracks selected to set where they gather.",
        TutorialStep.Research =>
            $"Farms need Farming. Press {K("tech_tree")} to open the tech tree and click Farming (or click the alert that suggests it). " +
            "Techs open new buildings and make better tools, soldiers and walls; a build button that says needs names its tech.",
        TutorialStep.FindRival =>
            $"The dark is ground you have not seen. Select a soldier, press {K("explore")} to send it exploring, or right-click far " +
            "across the map, until you see the rival's town hall. The minimap (bottom right) shows what you have found.",
        TutorialStep.WinFight =>
            $"{K("select_army")} selects your whole army. Ctrl+right-click sends it on an attack-move: it fights whatever it meets. " +
            $"Kill {TutorialGuide.KillGoal} enemies. Hurt units heal at home, and units that break run away.",
        TutorialStep.Win =>
            "Knock down the rival's town hall to win. Right-click it with your army selected. Build up first if you need to: " +
            $"more barracks, archers to shoot over your spearmen, and walls ({K("wall")}) to hold your own town.",
        _ => "",
    };

    /// <summary>For scripted tests.</summary>
    public string Describe() =>
        $"tutorial=1 tutorial_step={_guide.Step} tutorial_done={(int)_guide.Step} tutorial_folded={(_folded ? 1 : 0)} " +
        $"tutorial_shown={(_panel.Visible && !_closed ? 1 : 0)} tutorial_camera={(_cameraMoved ? 1 : 0)}";
}
