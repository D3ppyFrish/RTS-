using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The Encyclopedia (issue #412): every unit, building, tech and wild monster in the data, read from the core's
/// <see cref="Codex"/>. Tabs along the top, a faction picker and a search box; the list on the left, the chosen page on
/// the right (the Guide tab: how each system works, the first-time hints' pages, see <see cref="HintPopup"/>), whose links (trained at, needs, unlocks, evolves into) open that page, with Back to return. Opened by the
/// start screen's Encyclopedia button, and in a match by the button beside Options or F1, on the player's own faction.
/// It changes nothing in a match. Esc or Close shuts it. For scripted input its controls are named codex_tab_SECTION,
/// codex_faction, codex_search, codex_entry_ID, codex_link_ID, codex_back and codex_close.
/// </summary>
public partial class EncyclopediaPanel : CanvasLayer
{
    private static EncyclopediaPanel? _open;

    private ContentDb _db = null!;
    private CodexSection _section = CodexSection.Units;
    private FactionDef? _faction;
    private string _query = "";
    private CodexEntry? _page;
    private readonly List<CodexLink> _back = new();

    private readonly Dictionary<CodexSection, Button> _tabs = new();
    private OptionButton _factionPick = null!;
    private LineEdit _search = null!;
    private VBoxContainer _list = null!;
    private ScrollContainer _listScroll = null!;
    private VBoxContainer _pageBox = null!;
    private ScrollContainer _pageScroll = null!;
    private Button _backButton = null!;
    private Label _count = null!;

    /// <summary>Whether the panel is showing.</summary>
    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

    /// <summary>
    /// Opens the encyclopedia on <paramref name="faction"/>'s lists (null: every faction's), or shuts it if it is open.
    /// <paramref name="section"/> and <paramref name="id"/> pick the page to open on.
    /// </summary>
    public static void Toggle(Node from, ContentDb db, FactionDef? faction, CodexSection section = CodexSection.Units, string? id = null)
    {
        if (IsOpen)
        {
            _open!.QueueFree();
            _open = null;
            return;
        }
        _open = new EncyclopediaPanel { Name = "EncyclopediaPanel", _db = db, _faction = faction, _section = section };
        if (id != null) _open._page = Codex.Find(db, section, id);
        var tree = from.GetTree();
        (tree.CurrentScene ?? tree.Root).AddChild(_open);
    }

    /// <summary>What it shows, for scripted checks.</summary>
    public static string Describe() => !IsOpen ? "codex=0"
        : $"codex=1 codex_tab={_open!._section.ToString().ToLowerInvariant()} codex_faction={_open._faction?.Id ?? "all"} " +
          $"codex_entries={_open._list.GetChildCount()} codex_page={_open._page?.Id ?? "none"}";

    public override void _Ready()
    {
        Layer = 30;
        var guard = new ColorRect { Color = new Color(0, 0, 0, 0.35f), MouseFilter = Control.MouseFilterEnum.Stop };
        guard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(guard);
        var center = new CenterContainer { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var screen = GetViewport().GetVisibleRect().Size;
        var size = new Vector2(Mathf.Min(1180, screen.X - 60), Mathf.Min(760, screen.Y - 60));
        var panel = new PanelContainer { Name = "codex_panel", CustomMinimumSize = size };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.98f, 18));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);

        // Title, Back and Close.
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        column.AddChild(header);
        var title = Hud.MakeLabel("Encyclopedia", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        header.AddChild(title);
        header.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
        _backButton = Hud.MakeButton("Back");
        _backButton.Name = "codex_back";
        _backButton.ToggleMode = false;
        _backButton.TooltipText = "Back to the page you came from";
        _backButton.Pressed += GoBack;
        header.AddChild(_backButton);
        var close = Hud.MakeButton("Close");
        close.Name = "codex_close";
        close.ToggleMode = false;
        close.CustomMinimumSize = new Vector2(120, 0);
        close.TooltipText = "[Esc] Close";
        Hud.Frame(close, Hud.AccentColour);
        close.Pressed += () => Toggle(this, _db, _faction);
        header.AddChild(close);

        // Tabs, faction and search.
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 8);
        column.AddChild(bar);
        var group = new ButtonGroup();
        foreach (var (section, label, tip) in new[]
                 {
                     (CodexSection.Units, "Units", "Everything you can train, evolve, tame into or hire"),
                     (CodexSection.Buildings, "Buildings", "Everything you can build or upgrade to"),
                     (CodexSection.Techs, "Techs", "Everything you can research"),
                     (CodexSection.Wilds, "Wilds", "The monsters and game of the wilds"),
                     (CodexSection.Guide, "Guide", "How the game's systems work: armies, battle plans, ambushes, spell combos, bosses, governors, heroes, flyers..."),
                 })
        {
            var tab = Hud.MakeButton(label);
            tab.Name = "codex_tab_" + section.ToString().ToLowerInvariant();
            tab.ButtonGroup = group;
            tab.TooltipText = tip;
            tab.CustomMinimumSize = new Vector2(110, 0);
            var s = section;
            tab.Pressed += () => ShowSection(s);
            bar.AddChild(tab);
            _tabs[section] = tab;
        }
        bar.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0), MouseFilter = Control.MouseFilterEnum.Ignore });
        _factionPick = new OptionButton { Name = "codex_faction", FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(170, 0) };
        _factionPick.TooltipText = "Show what one faction can have (its own units in place of those it replaces), or every faction's";
        _factionPick.AddItem("Every faction");
        foreach (var f in _db.Factions) _factionPick.AddItem(f.Name);
        _factionPick.Selected = _faction == null ? 0 : _faction.Index + 1;
        _factionPick.ItemSelected += i =>
        {
            _faction = i <= 0 ? null : _db.Factions[(int)i - 1];
            Fill();
        };
        bar.AddChild(_factionPick);
        _search = new LineEdit
        {
            Name = "codex_search",
            PlaceholderText = "Search",
            ClearButtonEnabled = true,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        _search.TextChanged += text =>
        {
            _query = text;
            Fill();
        };
        bar.AddChild(_search);
        _count = Hud.MakeLabel("", 13);
        _count.ThemeTypeVariation = UiStyle.Dim;
        _count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        bar.AddChild(_count);

        // The list and the page.
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 14);
        column.AddChild(body);
        _listScroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(320, 0),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        body.AddChild(_listScroll);
        _list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", 4);
        _listScroll.AddChild(_list);
        var pageFrame = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        pageFrame.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill.Darkened(0.2f), UiStyle.Current.Fill.Lightened(0.15f), true, 1f, 14));
        body.AddChild(pageFrame);
        _pageScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        pageFrame.AddChild(_pageScroll);
        _pageBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _pageBox.AddThemeConstantOverride("separation", 8);
        _pageScroll.AddChild(_pageBox);

        _tabs[_section].SetPressedNoSignal(true);
        Fill();
    }

    private void ShowSection(CodexSection section)
    {
        if (section == _section) return;
        _section = section;
        _page = null;
        _back.Clear();
        Fill();
    }

    /// <summary>Lists the tab's entries for the faction and search, and shows the page (the first entry if none is open).</summary>
    private void Fill()
    {
        Clear(_list);
        var entries = Codex.Entries(_db, _section, _faction);
        int shown = 0;
        foreach (var e in entries)
        {
            if (!Codex.Matches(e, _query)) continue;
            _list.AddChild(Row(e));
            shown++;
        }
        _count.Text = shown == entries.Count ? $"{shown}" : $"{shown} of {entries.Count}";
        if (_page == null || _page.Section != _section || !Codex.Matches(_page, _query))
        {
            _page = null;
            foreach (var e in entries)
                if (Codex.Matches(e, _query))
                {
                    _page = e;
                    break;
                }
        }
        ShowPage();
        // Bring the open page's row into view once the list is laid out.
        if (_page != null && _list.FindChild("codex_entry_" + _page.Id, recursive: false, owned: false) is Control row)
            ScrollTo(row);
    }

    private async void ScrollTo(Control row)
    {
        for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (IsInstanceValid(row) && IsInstanceValid(_listScroll)) _listScroll.EnsureControlVisible(row);
    }

    /// <summary>A button in the list: the picture, the name and the summary under it.</summary>
    private Control Row(CodexEntry e)
    {
        var b = new Button
        {
            Name = "codex_entry_" + e.Id,
            ToggleMode = true,
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 44),
            ButtonPressed = _page?.Id == e.Id,
            TooltipText = e.Description.Length > 0 ? e.Description : e.Summary,
        };
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        row.OffsetLeft = 8;
        b.AddChild(row);
        row.AddChild(Picture(e, 24));
        var text = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        text.AddThemeConstantOverride("separation", -2);
        row.AddChild(text);
        text.AddChild(Hud.MakeLabel(e.Name, 15));
        var summary = Hud.MakeLabel(e.Summary, 12);
        summary.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(summary);
        b.Pressed += () => Open(e, remember: false);
        return b;
    }

    private static void Clear(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static TextureRect Picture(CodexEntry e, int size) => new()
    {
        Texture = e.Section is CodexSection.Units or CodexSection.Wilds
            ? UiIcons.For(e.Role, UnitRenderer.TeamColors[PlayerControl.LocalPlayer & 7])
            : UiIcons.Get(e.Icon),
        CustomMinimumSize = new Vector2(size, size),
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private void Open(CodexEntry e, bool remember)
    {
        if (remember && _page != null) _back.Add(_page.Link);
        else if (!remember) _back.Clear();
        _page = e;
        foreach (var child in _list.GetChildren())
            if (child is Button b) b.SetPressedNoSignal(b.Name == "codex_entry_" + e.Id);
        ShowPage();
    }

    /// <summary>Follows a link on a page: to its tab, keeping the page it came from for Back.</summary>
    private void Follow(CodexLink link)
    {
        if (Codex.Find(_db, link.Section, link.Id) is not { } target) return;
        if (_page != null) _back.Add(_page.Link);
        Jump(target);
    }

    private void GoBack()
    {
        if (_back.Count == 0) return;
        var link = _back[^1];
        _back.RemoveAt(_back.Count - 1);
        if (Codex.Find(_db, link.Section, link.Id) is { } target) Jump(target);
    }

    /// <summary>Shows a page, switching tab if it is in another, and clearing a search that would hide it.</summary>
    private void Jump(CodexEntry target)
    {
        _page = target;
        if (!Codex.Matches(target, _query)) _search.Text = _query = "";
        _section = target.Section;
        foreach (var (section, tab) in _tabs) tab.SetPressedNoSignal(section == _section);
        Fill();
    }

    /// <summary>The open page: picture and name, summary, description, then each fact with its links.</summary>
    private void ShowPage()
    {
        _backButton.Visible = _back.Count > 0;
        Clear(_pageBox);
        _pageScroll.ScrollVertical = 0;
        if (_page is not { } e)
        {
            var none = Hud.MakeLabel("Nothing matches the search.", 15);
            none.ThemeTypeVariation = UiStyle.Dim;
            _pageBox.AddChild(none);
            return;
        }
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 12);
        _pageBox.AddChild(head);
        head.AddChild(Picture(e, 40));
        var names = new VBoxContainer();
        names.AddThemeConstantOverride("separation", 0);
        head.AddChild(names);
        var title = Hud.MakeLabel(e.Name, 24);
        title.Name = "codex_page_title";
        title.ThemeTypeVariation = UiStyle.Heading;
        names.AddChild(title);
        var summary = Hud.MakeLabel(e.Summary, 14);
        summary.ThemeTypeVariation = UiStyle.Dim;
        names.AddChild(summary);
        if (e.Description.Length > 0)
        {
            var about = Hud.MakeLabel(e.Description, 15);
            about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            about.CustomMinimumSize = new Vector2(400, 0);
            _pageBox.AddChild(about);
        }
        _pageBox.AddChild(new HSeparator());
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 16);
        grid.AddThemeConstantOverride("v_separation", 6);
        _pageBox.AddChild(grid);
        foreach (var f in e.Facts)
        {
            var label = Hud.MakeLabel(f.Label, 14);
            label.ThemeTypeVariation = UiStyle.Dim;
            label.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            grid.AddChild(label);
            var flow = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 4);
            grid.AddChild(flow);
            if (f.Text.Length > 0)
            {
                var text = Hud.MakeLabel(f.Text, 14);
                text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                text.CustomMinimumSize = new Vector2(f.Links.Count > 0 ? 0 : 360, 0);
                if (f.Links.Count > 0) text.AutowrapMode = TextServer.AutowrapMode.Off;
                flow.AddChild(text);
            }
            foreach (var link in f.Links)
            {
                var b = new Button
                {
                    Name = "codex_link_" + link.Id,
                    Text = link.Name,
                    FocusMode = Control.FocusModeEnum.None,
                    TooltipText = $"Open {link.Name}",
                    MouseDefaultCursorShape = Control.CursorShape.PointingHand,
                };
                b.AddThemeFontSizeOverride("font_size", 13);
                var l = link;
                b.Pressed += () => Follow(l);
                flow.AddChild(b);
            }
        }
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Toggle(this, _db, _faction);
        }
    }
}
