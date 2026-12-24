using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The story mission's panel (see <see cref="CampaignSystem"/>), on the right in a mission's match: the mission's name,
/// the objective now (with its count, or the time left of a hold stage or a limit), the objectives done above it, and the
/// story the stage tells, a line for each speaker. Look moves the camera to where the objective is (the place to reach,
/// the warlord's camp, the force out nearest); Hide folds it to its title bar. Once the mission is won it tells the
/// victory's story. Named mission_panel, with mission_title, mission_objective, mission_story, mission_look and
/// mission_hide, for scripted input.
/// </summary>
public partial class MissionPanel : CanvasLayer
{
    private const float Width = 400;

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private bool _folded;
    private int _shownStage = -2;
    private int _shownLines = -1;
    /// <summary>Story lines shown at most: the latest said.</summary>
    private const int MostLines = 4;
    private string _shownObjective = "";
    private double _since;

    private PanelContainer _panel = null!;
    private Label _title = null!, _count = null!, _done = null!, _objective = null!;
    private VBoxContainer _story = null!;
    private Control _body = null!;
    private Button _look = null!, _hide = null!;

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        Layer = 3;
        var def = sim.Mission!;

        _panel = new PanelContainer { Name = "mission_panel" };
        _panel.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, new Color(0.85f, 0.68f, 0.3f), alpha: 0.94f, margin: 14));
        _panel.CustomMinimumSize = new Vector2(Width, 0);
        _panel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _panel.GrowHorizontal = Control.GrowDirection.Begin;
        // Where the tutorial's panel goes: under the top right buttons, left of the height slice slider.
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
        _title = Hud.MakeLabel(def.Name, 18);
        _title.Name = "mission_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(_title);
        _count = Hud.MakeLabel("", 14);
        _count.ThemeTypeVariation = UiStyle.Dim;
        _count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        top.AddChild(_count);
        _hide = Hud.MakeButton("Hide");
        _hide.Name = "mission_hide";
        _hide.ToggleMode = false;
        _hide.TooltipText = "Fold the mission panel down to its title, or open it again.";
        Hud.Frame(_hide, Hud.PlainColour);
        _hide.Pressed += () =>
        {
            _folded = !_folded;
            Refresh(force: true);
        };
        top.AddChild(_hide);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 8);
        column.AddChild(body);
        _body = body;
        _done = Wrapped(13);
        _done.ThemeTypeVariation = UiStyle.Dim;
        body.AddChild(_done);
        _objective = Wrapped(19);
        _objective.Name = "mission_objective";
        _objective.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        body.AddChild(_objective);
        _story = new VBoxContainer { Name = "mission_story" };
        _story.AddThemeConstantOverride("separation", 6);
        body.AddChild(_story);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        body.AddChild(row);
        _look = Hud.MakeButton("Look");
        _look.Name = "mission_look";
        _look.ToggleMode = false;
        _look.TooltipText = "Look at where the objective is: the place to reach, the vault, the town to take, the warlord or his camp, or the enemies out now.";
        Hud.Frame(_look, Hud.PlainColour);
        _look.Pressed += Look;
        row.AddChild(_look);
        Refresh(force: true);
    }

    private static Label Wrapped(int size)
    {
        var label = Hud.MakeLabel("", size);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(Width - 28, 0);
        return label;
    }

    private void Look()
    {
        if (_sim.Campaign.Mark() is not { } m) return;
        // A vault deep under the land: looked at with the height slice cut over it.
        if (_sim.Campaign.Vault != null && _sim.Campaign.PlaceY >= 0)
        {
            _control.FocusAt(m.X, _sim.Campaign.PlaceY, m.Z);
            return;
        }
        _control.LookAt(m.X, System.Math.Max(0, _sim.World.SurfaceHeight(m.X, m.Z)), m.Z);
    }

    public override void _Process(double delta)
    {
        _since += delta;
        if (_since < 0.25) return;
        _since = 0;
        Refresh(force: false);
    }

    /// <summary>The objective as it stands: its text and count, or the time left.</summary>
    private string Objective()
    {
        var c = _sim.Campaign;
        if (c.Won) return "Mission won";
        if (c.Lost) return "Mission failed: " + LossText(c.Loss, _sim.Mission!);
        if (c.Current is not { } s) return "";
        string text = $"{c.Stage + 1}. {s.Text}";
        var (have, need) = c.Progress();
        if (need > 1) text += $"  {have}/{need}";
        long left = c.TicksLeft;
        if (left >= 0)
        {
            long secs = (left + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond;
            text += s.Goal == MissionGoal.Hold ? $"  ({secs / 60}:{secs % 60:00} to go)" : $"  ({secs / 60}:{secs % 60:00} left)";
        }
        return text;
    }

    /// <summary>Why a mission was lost, as the player reads it.</summary>
    public static string LossText(MissionLoss loss, MissionDef def) => loss switch
    {
        MissionLoss.TownFell => "your last town hall fell.",
        MissionLoss.HeroFell => $"{(def.HeroName.Length > 0 ? def.HeroName : "your hero")} fell.",
        MissionLoss.TimeRanOut => "you ran out of time.",
        MissionLoss.GaveUp => "you surrendered.",
        _ => "your rival won.",
    };

    private void Refresh(bool force)
    {
        var c = _sim.Campaign;
        var def = _sim.Mission!;
        _hide.Text = _folded ? "Show" : "Hide";
        _body.Visible = !_folded;
        int stage = c.Won ? def.Stages.Count : c.Stage;
        _count.Text = c.Won ? "Won" : $"{System.Math.Min(stage + 1, def.Stages.Count)} of {def.Stages.Count}";
        string objective = Objective();
        if (objective != _shownObjective)
        {
            _shownObjective = objective;
            _objective.Text = objective;
        }
        _look.Visible = !c.Over && c.Mark() != null;
        var lines = c.Story();
        if (!force && stage == _shownStage && lines.Count == _shownLines) return;
        _shownStage = stage;
        _shownLines = lines.Count;
        var done = new List<string>();
        for (int k = 0; k < stage && k < def.Stages.Count; k++) done.Add("✓ " + def.Stages[k].Text);
        _done.Text = string.Join("\n", done);
        _done.Visible = done.Count > 0;
        foreach (var child in _story.GetChildren()) child.QueueFree();
        // The last few said, the newest at the bottom: a long stage's earlier lines give way.
        for (int k = System.Math.Max(0, lines.Count - MostLines); k < lines.Count; k++)
        {
            var line = lines[k];
            var box = new VBoxContainer();
            box.AddThemeConstantOverride("separation", 0);
            var who = Hud.MakeLabel(c.Speaker(line), 13);
            who.AddThemeColorOverride("font_color", line.By == "{warlord}" || line.By == "{rival}" ? new Color(0.95f, 0.45f, 0.35f) : new Color(0.7f, 0.85f, 1f));
            box.AddChild(who);
            var said = Wrapped(14);
            said.Text = $"\u201c{line.Text}\u201d";
            box.AddChild(said);
            _story.AddChild(box);
        }
    }

    /// <summary>For scripted tests.</summary>
    public string Describe()
    {
        var c = _sim.Campaign;
        return $"mission={_sim.Mission!.Id} mission_stage={c.Stage} mission_won={(c.Won ? 1 : 0)} mission_lost={(c.Lost ? 1 : 0)} " +
               $"mission_loss={c.Loss} mission_forces={c.Forces.Count} mission_forces_out={System.Linq.Enumerable.Count(c.Forces, f => f.Came)} " +
               $"mission_hero={(c.Hero != 0 && _sim.Units.Exists(c.Hero) ? 1 : 0)} mission_folded={(_folded ? 1 : 0)} mission_lines={_story.GetChildCount()}";
    }
}
