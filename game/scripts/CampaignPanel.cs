using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The campaign (story missions, see <see cref="Rts.Sim.World.CampaignSystem"/>), opened by the start screen's Campaign
/// button: every mission in the campaign's order with its name, its story in a few lines, who it is against and whether it
/// is won, open or locked (each opens once the one before it is won, see <see cref="CampaignBook"/>). Play starts an open
/// one. Esc or Close shuts it. Named campaign_panel, campaign_count, campaign_close, and a row campaign_ID (with _won,
/// _open or _locked) holding campaign_play_ID, for scripted input.
/// </summary>
public partial class CampaignPanel : CanvasLayer
{
    private static CampaignPanel? _open;
    private IReadOnlyList<MissionDef> _all = new List<MissionDef>();
    private Action<MissionDef>? _play;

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
        return $"campaign_open={(IsOpen ? 1 : 0)} campaign={string.Join(",", states)}";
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

        var title = Hud.MakeLabel("Campaign: The Ashmane War", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        var count = Hud.MakeLabel($"Queen Ysolde's settlers come to the wild coast, and Korrak Ashmane means to drive them back into the sea.   " +
                                  $"{CampaignBook.Count(_all)} of {_all.Count} won", 15);
        count.Name = "campaign_count";
        count.ThemeTypeVariation = UiStyle.Dim;
        count.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(count);

        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(820, Mathf.Min(600, GetViewport().GetVisibleRect().Size.Y - 220)),
        };
        column.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(rows);
        foreach (var m in _all) rows.AddChild(Row(m));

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

        var number = Hud.MakeLabel($"{m.Index + 1}", 30);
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
