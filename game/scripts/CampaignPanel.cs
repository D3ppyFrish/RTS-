using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The campaigns (story missions, see <see cref="Rts.Sim.World.CampaignSystem"/>), opened by the start screen's Campaign
/// button: a tab for each campaign, and under the one picked every mission in its order with its name, its story in a few
/// lines, who it is against and whether it is won, open or locked (each opens once the one before it in its campaign is
/// won, see <see cref="CampaignBook"/>). Play starts an open one. Esc or Close shuts it. Named campaign_panel,
/// campaign_count, campaign_close, a tab campaign_tab_N (from 0), and a row campaign_ID (with _won, _open or _locked)
/// holding campaign_play_ID, for scripted input.
/// </summary>
public partial class CampaignPanel : CanvasLayer
{
    private static CampaignPanel? _open;
    private IReadOnlyList<MissionDef> _all = new List<MissionDef>();
    private Action<MissionDef>? _play;
    /// <summary>The campaign shown (an index into <see cref="Campaigns"/>), kept while the game runs.</summary>
    private static int _tab;
    private VBoxContainer _rows = null!;
    private Label _title = null!, _count = null!;
    private readonly List<Button> _tabs = new();

    /// <summary>The campaigns, in the order their first missions are written, each with its missions in order.</summary>
    public static List<List<MissionDef>> Campaigns(IReadOnlyList<MissionDef> all)
    {
        var list = new List<List<MissionDef>>();
        foreach (var m in all)
        {
            if (m.Previous == null) list.Add(new List<MissionDef> { m });
            else list.Find(c => c[0] == First(m))?.Add(m);
        }
        return list;
    }

    private static MissionDef First(MissionDef m)
    {
        while (m.Previous != null) m = m.Previous;
        return m;
    }

    /// <summary>Opens the campaigns at the given one (an index into <see cref="Campaigns"/>), for scripted input.</summary>
    public static void ShowTab(int tab)
    {
        _tab = Math.Max(0, tab);
        if (IsOpen) _open!.Fill();
    }

    /// <summary>Whether the panel is showing.</summary>
    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

    /// <summary>Opens the campaign, or shuts it if it is open; <paramref name="play"/> starts a mission picked.</summary>
    public static void Toggle(Node from, IReadOnlyList<MissionDef> all, Action<MissionDef> play)
    {
        if (IsOpen)
        {
            _open!.QueueFree();
            _open = null;
            return;
        }
        _open = new CampaignPanel { Name = "CampaignPanel", _all = all, _play = play };
        var tree = from.GetTree();
        (tree.CurrentScene ?? tree.Root).AddChild(_open);
    }

    /// <summary>For scripted tests: whether it is open, and each mission's state in order (won, open, locked).</summary>
    public static string Describe(IReadOnlyList<MissionDef> all)
    {
        var states = new List<string>();
        foreach (var m in all) states.Add(CampaignBook.WonOn(m) != null ? "won" : CampaignBook.Open(m, all) ? "open" : "locked");
        return $"campaign_open={(IsOpen ? 1 : 0)} campaign_tab={_tab} campaigns={Campaigns(all).Count} campaign={string.Join(",", states)}";
    }

    public override void _Ready()
    {
        Layer = 30;
        var guard = new ColorRect { Color = new Color(0, 0, 0, 0.35f), MouseFilter = Control.MouseFilterEnum.Stop };
        guard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(guard);
        var center = new CenterContainer { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { Name = "campaign_panel" };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.98f, 22));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);

        var campaigns = Campaigns(_all);
        if (campaigns.Count > 1)
        {
            var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            tabs.AddThemeConstantOverride("separation", 10);
            column.AddChild(tabs);
            for (int k = 0; k < campaigns.Count; k++)
            {
                int tab = k;
                var first = campaigns[k][0];
                var b = Hud.MakeButton($"{(first.Campaign.Length > 0 ? first.Campaign : "Campaign")}  ·  the {first.Faction.Name}");
                b.Name = $"campaign_tab_{k}";
                b.ToggleMode = false;
                b.CustomMinimumSize = new Vector2(300, 40);
                b.TooltipText = first.CampaignStory;
                b.Pressed += () => ShowTab(tab);
                _tabs.Add(b);
                tabs.AddChild(b);
            }
        }
        _title = Hud.MakeLabel("", 26);
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_title);
        _count = Hud.MakeLabel("", 15);
        _count.Name = "campaign_count";
        _count.ThemeTypeVariation = UiStyle.Dim;
        _count.HorizontalAlignment = HorizontalAlignment.Center;
        _count.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _count.CustomMinimumSize = new Vector2(820, 0);
        column.AddChild(_count);

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(820, Mathf.Min(600, GetViewport().GetVisibleRect().Size.Y - 220)),
        };
        column.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_rows);
        Fill();

        var close = Hud.MakeButton("Close");
        close.Name = "campaign_close";
        close.ToggleMode = false;
        close.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        close.CustomMinimumSize = new Vector2(140, 0);
        close.TooltipText = "[Esc] Back";
        Hud.Frame(close, Hud.PlainColour);
        close.Pressed += () => Toggle(this, _all, _play!);
        column.AddChild(close);
    }

    /// <summary>The campaign picked: its name, story and how much is won, and its missions.</summary>
    private void Fill()
    {
        var campaigns = Campaigns(_all);
        if (campaigns.Count == 0) return;
        _tab = Math.Clamp(_tab, 0, campaigns.Count - 1);
        var shown = campaigns[_tab];
        var first = shown[0];
        _title.Text = $"Campaign: {(first.Campaign.Length > 0 ? first.Campaign : "Story missions")}";
        _count.Text = (first.CampaignStory.Length > 0 ? first.CampaignStory + "   " : "") + $"{CampaignBook.Count(shown)} of {shown.Count} won";
        for (int k = 0; k < _tabs.Count; k++) Hud.Frame(_tabs[k], k == _tab ? Hud.AccentColour : Hud.PlainColour);
        foreach (var child in _rows.GetChildren()) child.Free();
        foreach (var m in shown) _rows.AddChild(Row(m));
    }

    private Control Row(MissionDef m)
    {
        string? won = CampaignBook.WonOn(m);
        bool open = CampaignBook.Open(m, _all);
        string state = won != null ? "won" : open ? "open" : "locked";
        var look = UiStyle.Current;
        var box = new PanelContainer { Name = $"campaign_{m.Id}_{state}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeStyleboxOverride("panel", UiStyle.Box(open ? look.Fill.Lightened(0.08f) : look.Fill.Darkened(0.25f),
            won != null ? MatchEndPanel.VictoryColor.Darkened(0.15f) : open ? new Color(0.85f, 0.68f, 0.3f) : look.Fill.Lightened(0.15f), alpha: 1f, margin: 10));
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 14);
        box.AddChild(row);

        var number = Hud.MakeLabel($"{m.Part + 1}", 30);
        number.ThemeTypeVariation = UiStyle.Heading;
        number.CustomMinimumSize = new Vector2(34, 0);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        number.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        if (!open) number.ThemeTypeVariation = UiStyle.Dim;
        row.AddChild(number);

        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 2);
        row.AddChild(text);
        var name = Hud.MakeLabel(m.Name, 19);
        if (won != null) name.AddThemeColorOverride("font_color", MatchEndPanel.VictoryColor);
        else if (open) name.AddThemeColorOverride("font_color", new Color(1f, 0.86f, 0.5f));
        else name.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(name);
        var story = Hud.MakeLabel(open ? m.Description : "Win the mission before this one to open it.", 14);
        story.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        story.CustomMinimumSize = new Vector2(560, 0);
        if (!open) story.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(story);
        var parts = new List<string> { $"You: the {m.Faction.Name}" };
        parts.Add(m.Rival != null ? $"against {m.RivalLeader?.Name ?? "the " + m.Rival.Name} ({m.Rival.Name}, {m.RivalLevel})" : "no rival town: the wild");
        parts.Add($"{m.Stages.Count} objective{(m.Stages.Count == 1 ? "" : "s")}");
        if (m.KeepHero && m.HeroName.Length > 0) parts.Add($"{m.HeroName} must live");
        if (m.Landfall) parts.Add("you land by ship");
        if (won != null) parts.Add($"won on {won}");
        var facts = Hud.MakeLabel(string.Join("   ·   ", parts), 12);
        facts.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(facts);

        var play = Hud.MakeButton(won != null ? "Play again" : "Play");
        play.Name = "campaign_play_" + m.Id;
        play.ToggleMode = false;
        play.Disabled = !open;
        play.CustomMinimumSize = new Vector2(130, 44);
        play.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        play.TooltipText = open ? $"Start {m.Name}." : "Locked: win the mission before this one first.";
        Hud.Frame(play, open && won == null ? Hud.AccentColour : Hud.PlainColour);
        play.Pressed += () =>
        {
            var start = _play;
            Toggle(this, _all, _play!);
            start?.Invoke(m);
        };
        row.AddChild(play);
        return box;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Toggle(this, _all, _play!);
        }
    }
}
