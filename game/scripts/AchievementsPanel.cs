using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;

namespace Rts.Game;

/// <summary>
/// The Achievements list (issue #407), opened by the start screen's Achievements button: every achievement in the data
/// with its picture, name and how to earn it, the earned ones lit with the day they were first earned, the rest dimmed.
/// Esc or Close shuts it. Its rows are named achievement_ID (with _earned when earned) for scripted input.
/// </summary>
public partial class AchievementsPanel : CanvasLayer
{
    private static AchievementsPanel? _open;
    private IReadOnlyList<AchievementDef> _all = new List<AchievementDef>();

    /// <summary>Whether the panel is showing.</summary>
    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

    /// <summary>Opens the list of <paramref name="all"/>, or shuts it if it is open.</summary>
    public static void Toggle(Node from, IReadOnlyList<AchievementDef> all)
    {
        if (IsOpen)
        {
            _open!.QueueFree();
            _open = null;
            return;
        }
        _open = new AchievementsPanel { Name = "AchievementsPanel", _all = all };
        var tree = from.GetTree();
        (tree.CurrentScene ?? tree.Root).AddChild(_open);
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

        var panel = new PanelContainer { Name = "achievements_panel" };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.98f, 22));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);

        var title = Hud.MakeLabel("Achievements", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        var count = Hud.MakeLabel($"{AchievementBook.Count(_all)} of {_all.Count} earned", 15);
        count.Name = "achievements_count";
        count.ThemeTypeVariation = UiStyle.Dim;
        count.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(count);

        // Two columns of rows, scrolling in a short window.
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(0, Mathf.Min(620, GetViewport().GetVisibleRect().Size.Y - 220)),
        };
        column.AddChild(scroll);
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 8);
        scroll.AddChild(grid);
        foreach (var a in _all) grid.AddChild(Row(a, AchievementBook.EarnedOn(a)));

        var close = Hud.MakeButton("Close");
        close.Name = "achievements_close";
        close.ToggleMode = false;
        close.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        close.CustomMinimumSize = new Vector2(140, 0);
        close.TooltipText = "[Esc] Back";
        Hud.Frame(close, Hud.AccentColour);
        close.Pressed += () => Toggle(this, _all);
        column.AddChild(close);
    }

    /// <summary>One achievement: its picture, name and how to earn it, with the day it was earned or "Not yet".</summary>
    internal static Control Row(AchievementDef a, string? earnedOn, int width = 400)
    {
        bool earned = earnedOn != null;
        var box = new PanelContainer { Name = "achievement_" + a.Id + (earned ? "_earned" : ""), CustomMinimumSize = new Vector2(width, 0) };
        var look = UiStyle.Current;
        box.AddThemeStyleboxOverride("panel", UiStyle.Box(earned ? look.Fill.Lightened(0.08f) : look.Fill.Darkened(0.25f),
            earned ? MatchEndPanel.VictoryColor.Darkened(0.15f) : look.Fill.Lightened(0.15f), alpha: 1f, margin: 8));
        box.TooltipText = earned ? $"{a.Name}: earned on {earnedOn}" : $"{a.Name}: {a.Description}";
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        var icon = new TextureRect
        {
            Texture = UiIcons.Get(a.Icon),
            CustomMinimumSize = new Vector2(32, 32),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Modulate = earned ? Colors.White : new Color(0.45f, 0.45f, 0.45f, 0.8f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        row.AddChild(icon);
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        text.AddThemeConstantOverride("separation", 0);
        row.AddChild(text);
        var name = Hud.MakeLabel(a.Name, 17);
        if (earned) name.AddThemeColorOverride("font_color", MatchEndPanel.VictoryColor);
        else name.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(name);
        var how = Hud.MakeLabel(a.Description, 13);
        how.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        how.ThemeTypeVariation = UiStyle.Dim;
        text.AddChild(how);
        var when = Hud.MakeLabel(earned ? earnedOn! : "Not yet", 12);
        when.ThemeTypeVariation = UiStyle.Dim;
        when.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(when);
        return box;
    }

    /// <summary>
    /// A small chip for the end of match panel: the picture and name, "New!" for one earned for the first time, and how
    /// to earn it on hovering. Named achievement_ID.
    /// </summary>
    internal static Control Chip(AchievementDef a, string when)
    {
        bool fresh = when == "New!";
        var box = new PanelContainer { Name = "achievement_" + a.Id, CustomMinimumSize = new Vector2(232, 0), MouseFilter = Control.MouseFilterEnum.Pass };
        box.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill.Lightened(0.08f),
            fresh ? MatchEndPanel.VictoryColor.Darkened(0.15f) : UiStyle.Current.Fill.Lightened(0.2f), alpha: 1f, margin: 6));
        box.TooltipText = $"{a.Name}: {a.Description}" + (fresh ? "" : $" (first earned on {when})");
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 8);
        box.AddChild(row);
        row.AddChild(new TextureRect
        {
            Texture = UiIcons.Get(a.Icon),
            CustomMinimumSize = new Vector2(24, 24),
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        var name = Hud.MakeLabel(a.Name, 15);
        name.AddThemeColorOverride("font_color", MatchEndPanel.VictoryColor);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(name);
        if (fresh)
        {
            var tag = Hud.MakeLabel("New!", 12);
            tag.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(tag);
        }
        return box;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Toggle(this, _all);
        }
    }
}
