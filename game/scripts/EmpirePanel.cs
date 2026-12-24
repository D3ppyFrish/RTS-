using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Automation;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// The empire panel (F6, issue #328): every town hall of yours, one row each, with its governor's focus and
/// mode, the people and housing in its town, the food in its stores and what it is building and training (see
/// <see cref="AutomationSystem.Towns"/>). The focus buttons change that hall's governor
/// (<see cref="GovernCommand"/>); Go to moves the camera to the hall and selects it. Buttons are named so
/// scripted input can click them: <c>empire_focus_N_FOCUS</c> (FOCUS off, growth, army or defence),
/// <c>empire_goto_N</c> (N the town's number, from 1, in the order shown) and <c>empire_close</c>.
/// </summary>
public partial class EmpirePanel : PanelContainer
{
    private static readonly (GovernorFocus Focus, string Label)[] Foci =
    {
        (GovernorFocus.None, "Off"), (GovernorFocus.Growth, "Growth"), (GovernorFocus.Army, "Army"), (GovernorFocus.Defence, "Defence"),
    };

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private GridContainer _grid = null!;
    private Label _summary = null!;
    private string _shownKey = "";
    private double _sinceRefresh;
    private readonly Dictionary<int, Row> _rows = new();
    private HBoxContainer _sites = null!;
    private string _sitesKey = "";

    private sealed class Row
    {
        public Label Name = null!, Mode = null!, People = null!, Food = null!, Work = null!;
        public readonly List<(Button Button, GovernorFocus Focus)> Buttons = new();
    }

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        Name = "empire_panel";
        AddThemeStyleboxOverride("panel", UiStyle.Panel(0.97f, 18));

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 14);
        column.AddChild(header);
        var title = MakeLabel("Empire", 24);
        title.ThemeTypeVariation = UiStyle.Heading;
        header.AddChild(title);
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var close = new Button { Text = "Close  [F6]", FocusMode = FocusModeEnum.None, Name = "empire_close" };
        close.Pressed += _control.ToggleEmpire;
        header.AddChild(close);

        _summary = MakeLabel("", 14);
        _summary.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(_summary);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(980, 120),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        column.AddChild(scroll);
        _grid = new GridContainer { Columns = 7, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _grid.AddThemeConstantOverride("h_separation", 16);
        _grid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(_grid);

        // The best places you know of for a new town (issue #424), with a Look button each.
        var sitesTitle = MakeLabel("Sites for a new town (marked on the map while this panel is open or you place a town hall)", 14);
        sitesTitle.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(sitesTitle);
        _sites = new HBoxContainer();
        _sites.AddThemeConstantOverride("separation", 18);
        column.AddChild(_sites);

        var hint = MakeLabel("You choose where new towns go: a town hall you finish gets a Growth governor of its own once another of " +
                             "your towns has one. A town is everything of yours within " + AutomationSystem.GovernFar +
                             " columns of its hall (the nearer hall, where two reach).", 13);
        hint.ThemeTypeVariation = UiStyle.Dim;
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(980, 0);
        column.AddChild(hint);
    }

    /// <summary>Called when the panel opens.</summary>
    public void Opened()
    {
        _shownKey = "";
        _sitesKey = "";
        _sinceRefresh = 1;
        Refresh(0);
    }

    /// <summary>Brings the panel up to date with the game, five times a second.</summary>
    public void Refresh(double delta)
    {
        _sinceRefresh += delta;
        if (_sinceRefresh < 0.2) return;
        _sinceRefresh = 0;
        var towns = _sim.Automation.Towns(PlayerControl.LocalPlayer);
        string key = string.Join(",", towns.Select(t => t.Hall.Id));
        if (key != _shownKey)
        {
            _shownKey = key;
            BuildRows(towns);
        }
        RefreshSites();
        int governed = towns.Count(t => t.Focus != GovernorFocus.None);
        _summary.Text = towns.Count == 0
            ? "You have no town hall."
            : $"{towns.Count} town{(towns.Count == 1 ? "" : "s")}, {governed} governed. " +
              $"{_sim.Economy.Population(PlayerControl.LocalPlayer)} of {_sim.Economy.Housing(PlayerControl.LocalPlayer)} people in all; " +
              $"{_sim.Economy.Stock(PlayerControl.LocalPlayer, Good.Food)} food in store.";
        for (int k = 0; k < towns.Count; k++)
        {
            var t = towns[k];
            if (!_rows.TryGetValue(t.Hall.Id, out var row)) continue;
            row.Name.Text = $"Town {k + 1}: {t.Hall.Def.Name}" + (t.Hall.Speciality != Rts.Sim.Economy.Speciality.None ? $" ({SpecialityLook.Title(t.Hall.Speciality, t.Hall.SpecialityRank).ToLowerInvariant()})" : "");
            row.Mode.Text = t.Focus == GovernorFocus.None ? "you run it" : "mode " + t.Mode.ToString().ToLowerInvariant();
            row.People.Text = $"{t.People} {(t.People == 1 ? "person" : "people")}, housing {t.Housing}";
            row.People.Modulate = t.People >= t.Housing ? new Color(1f, 0.75f, 0.55f) : Colors.White;
            row.Food.Text = $"{t.Food} food";
            row.Work.Text = WorkText(t);
            foreach (var (button, focus) in row.Buttons) button.SetPressedNoSignal(t.Focus == focus);
        }
    }

    // The site rows: rebuilt when the sites change. Buttons are named empire_site_N (N from 1, the best first).
    private void RefreshSites()
    {
        var sites = _control.TownSitesNow();
        string key = string.Join(";", sites.Select(t => $"{t.X},{t.Z},{string.Join(',', t.Goods)}"));
        if (key == _sitesKey) return;
        _sitesKey = key;
        foreach (var child in _sites.GetChildren()) child.QueueFree();
        if (sites.Count == 0)
        {
            var none = MakeLabel("None you know of yet: explore further, or the land you know is taken or bare.", 13);
            _sites.AddChild(none);
            return;
        }
        for (int n = 1; n <= sites.Count; n++)
        {
            int k = n;
            var b = new Button
            {
                Text = $"{n}. {TownSites.Describe(sites[n - 1])}",
                FocusMode = FocusModeEnum.None,
                Name = $"empire_site_{n}",
                TooltipText = "Look at this site for a new town. You choose where towns go: place a town hall there, or anywhere else.",
            };
            b.AddThemeFontSizeOverride("font_size", 13);
            b.Pressed += () => _control.GoToTownSite(k);
            _sites.AddChild(b);
        }
    }

    private void BuildRows(List<TownReport> towns)
    {
        foreach (var child in _grid.GetChildren()) child.QueueFree();
        _rows.Clear();
        foreach (var h in new[] { "Town", "Governor", "", "People", "Food", "Building and training", "" })
        {
            var l = MakeLabel(h, 14);
            l.ThemeTypeVariation = UiStyle.Dim;
            _grid.AddChild(l);
        }
        for (int n = 1; n <= towns.Count; n++)
        {
            var t = towns[n - 1];
            int id = t.Hall.Id;
            var row = new Row
            {
                Name = MakeLabel("", 15),
                Mode = MakeLabel("", 13),
                People = MakeLabel("", 14),
                Food = MakeLabel("", 14),
                Work = MakeLabel("", 13),
            };
            row.Mode.ThemeTypeVariation = UiStyle.Dim;
            row.Work.CustomMinimumSize = new Vector2(300, 0);
            row.Work.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _grid.AddChild(row.Name);
            var buttons = new HBoxContainer();
            buttons.AddThemeConstantOverride("separation", 2);
            foreach (var (focus, label) in Foci)
            {
                var f = focus;
                var b = new Button
                {
                    Text = label, ToggleMode = true, FocusMode = FocusModeEnum.None,
                    Name = $"empire_focus_{n}_{(f == GovernorFocus.None ? "off" : f.ToString().ToLowerInvariant())}",
                    TooltipText = f == GovernorFocus.None ? "You run this town yourself" : $"A governor runs this town for {label.ToLowerInvariant()}",
                };
                b.AddThemeFontSizeOverride("font_size", 13);
                b.Pressed += () =>
                {
                    _control.SetGovernorOf(id, f);
                    _sinceRefresh = 1;
                };
                buttons.AddChild(b);
                row.Buttons.Add((b, f));
            }
            _grid.AddChild(buttons);
            _grid.AddChild(row.Mode);
            _grid.AddChild(row.People);
            _grid.AddChild(row.Food);
            _grid.AddChild(row.Work);
            var go = new Button { Text = "Go to", FocusMode = FocusModeEnum.None, Name = $"empire_goto_{n}", TooltipText = "Look at this town and select its hall" };
            go.AddThemeFontSizeOverride("font_size", 13);
            go.Pressed += () => _control.GoToTown(id);
            _grid.AddChild(go);
            _rows[id] = row;
        }
    }

    private static string WorkText(TownReport t)
    {
        var parts = new List<string>();
        if (t.Upgrading != null) parts.Add($"hall growing into a {t.Upgrading.Name.ToLowerInvariant()}");
        parts.AddRange(Counted(t.Sites.Select(d => d.Name.ToLowerInvariant())).Select(s => "building " + s));
        var training = Counted(t.Training.Select(d => d.Name.ToLowerInvariant())).ToList();
        if (training.Count > 0) parts.Add("training " + string.Join(", ", training));
        return parts.Count == 0 ? "nothing" : string.Join("; ", parts);
    }

    /// <summary>Names with how many of each, in the order first seen: "house", "2 x farm".</summary>
    private static IEnumerable<string> Counted(IEnumerable<string> names) =>
        names.GroupBy(n => n).Select(g => g.Count() == 1 ? g.Key : $"{g.Count()} x {g.Key}");

    private static Label MakeLabel(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }
}
