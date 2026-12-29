using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The end of a match: Victory, Defeat or a draw, how it came about, the match time and seed, each side's statistics
/// with a graph of the match (<see cref="MatchStatsView"/>, issue #388), and where its
/// achievements the match earned (issue #407, new ones marked New!), where its
/// replay was saved (or why it was not), with a button that opens the replays folder. New match goes back to
/// the start screen, Watch replay plays the match back from its start (see <see cref="ReplayBar"/>), Look around closes the panel (the HUD's Results button opens it again) and Quit leaves
/// the game. Watch highlights shows the match's best moments (see <see cref="HighlightReel"/>). Its buttons are named end_highlights, end_new, end_watch, end_look, end_quit and end_open_folder for scripted input.
/// </summary>
public partial class MatchEndPanel : CanvasLayer
{
    public static readonly Color VictoryColor = new(1f, 0.82f, 0.3f);
    public static readonly Color DefeatColor = new(0.95f, 0.36f, 0.3f);
    public static readonly Color DrawColor = new(0.85f, 0.87f, 0.9f);

    /// <summary>New match was pressed.</summary>
    public event Action? NewMatchPressed;
    /// <summary>Watch replay was pressed: the match's saved replay is to be watched.</summary>
    public event Action? WatchPressed;
    /// <summary>Watch highlights was pressed: the match's best moments are to be shown (see <see cref="HighlightReel"/>).</summary>
    public event Action? HighlightsPressed;
    /// <summary>Look around was pressed: the panel is hidden.</summary>
    public event Action? Closed;

    /// <param name="title">Victory, Defeat, Draw or Match over.</param>
    /// <param name="summary">How it came about, e.g. "The Orcs surrendered."</param>
    /// <param name="details">The match time and seed.</param>
    /// <param name="replayPath">Where the replay was saved, or null.</param>
    /// <param name="noReplay">Why there is no replay, when there is none.</param>
    /// <param name="sim">The match, for its statistics (see <see cref="MatchStatsView"/>), or null for none.</param>
    /// <param name="me">The player at the keyboard, marked "(you)" in the statistics.</param>
    /// <param name="achievements">The achievements the match earned (issue #407), each with the day it was first earned, or "New!".</param>
    /// <param name="highlights">How many of the match's best moments there are to watch (0 for no Watch highlights button).</param>
    public void Init(string title, Color color, string summary, string details, string? replayPath, string noReplay,
        Rts.Sim.Simulation? sim = null, int me = -1, IReadOnlyList<(Rts.Sim.Content.AchievementDef Def, string When)>? achievements = null,
        Rts.Sim.WarStory? story = null, int highlights = 0)
    {
        Layer = 5;
        var backdrop = new ColorRect { Color = new Color(0, 0, 0, 0.45f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);
        var center = new CenterContainer { Theme = UiStyle.Theme };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(story != null ? 1100 : sim != null ? 780 : 560, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, color.Darkened(0.2f), alpha: 0.96f, margin: 26));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        panel.AddChild(column);

        var heading = Hud.MakeLabel(title, story != null ? 52 : 60);
        heading.Name = "end_title";
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        heading.ThemeTypeVariation = UiStyle.Heading;
        heading.AddThemeColorOverride("font_color", color);
        column.AddChild(heading);
        column.AddChild(Centered(Hud.MakeLabel(summary, 20)));
        var info = Centered(Hud.MakeLabel(details, 15));
        info.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(info);

        if (sim != null && sim.Match.Players.Count > 0)
        {
            var stats = new MatchStatsView();
            if (story != null)
            {
                // Two pages: the story of the war first, the numbers a click away.
                var tabs = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
                tabs.AddThemeConstantOverride("separation", 8);
                column.AddChild(tabs);
                var view = new WarStoryView();
                var storyTab = MakeButton("end_tab_story", "The war", () => { }, Hud.AccentColour);
                var statsTab = MakeButton("end_tab_stats", "Statistics", () => { }, Hud.PlainColour);
                foreach (var t in new[] { storyTab, statsTab })
                {
                    t.CustomMinimumSize = new Vector2(140, 32);
                    t.AddThemeFontSizeOverride("font_size", 15);
                    tabs.AddChild(t);
                }
                void Page(bool war)
                {
                    view.Visible = war;
                    stats.Visible = !war;
                    Hud.Frame(storyTab, war ? Hud.AccentColour : Hud.PlainColour);
                    Hud.Frame(statsTab, war ? Hud.PlainColour : Hud.AccentColour);
                }
                storyTab.Pressed += () => Page(true);
                statsTab.Pressed += () => Page(false);
                column.AddChild(view);
                view.Init(sim, story, me);
                column.AddChild(stats);
                stats.Init(sim, me);
                Page(true);
            }
            else
            {
                column.AddChild(stats);
                stats.Init(sim, me);
            }
        }

        if (achievements is { Count: > 0 })
        {
            var heading2 = Centered(Hud.MakeLabel(achievements.Count == 1 ? "Achievement earned" : "Achievements earned", 17));
            heading2.ThemeTypeVariation = UiStyle.Heading;
            column.AddChild(heading2);
            var flow = new HFlowContainer { Name = "end_achievements", Alignment = FlowContainer.AlignmentMode.Center };
            flow.AddThemeConstantOverride("h_separation", 10);
            flow.AddThemeConstantOverride("v_separation", 6);
            column.AddChild(flow);
            foreach (var (def, when) in achievements) flow.AddChild(AchievementsPanel.Chip(def, when));
        }

        if (replayPath != null)
        {
            var saved = Centered(Hud.MakeLabel($"Replay saved as {System.IO.Path.GetFileName(replayPath)}", 14));
            saved.Name = "end_replay";
            saved.MouseFilter = Control.MouseFilterEnum.Pass;
            saved.TooltipText = replayPath + "\nWatch it with Watch replay, or later from the start screen's Replays";
            column.AddChild(saved);
            var open = MakeButton("end_open_folder", "Open the replays folder", () =>
                OS.ShellOpen(System.IO.Path.GetDirectoryName(replayPath) ?? replayPath), Hud.PlainColour);
            open.AddThemeFontSizeOverride("font_size", 14);
            open.CustomMinimumSize = Vector2.Zero;
            open.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
            column.AddChild(open);
        }
        else
        {
            var none = Centered(Hud.MakeLabel($"No replay: {noReplay}.", 14));
            none.ThemeTypeVariation = UiStyle.Dim;
            column.AddChild(none);
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 14);
        column.AddChild(buttons);
        if (highlights > 0 && replayPath != null)
        {
            var reel = MakeButton("end_highlights", "Watch highlights", () => HighlightsPressed?.Invoke(), Hud.AccentColour);
            reel.TooltipText = $"The {highlights} best moments of the match, from its replay";
            buttons.AddChild(reel);
        }
        buttons.AddChild(MakeButton("end_new", "New match", () => NewMatchPressed?.Invoke(), highlights > 0 && replayPath != null ? Hud.PlainColour : Hud.AccentColour));
        if (replayPath != null)
            buttons.AddChild(MakeButton("end_watch", "Watch replay", () => WatchPressed?.Invoke(), Hud.PlainColour));
        buttons.AddChild(MakeButton("end_look", "Look around", () =>
        {
            Visible = false;
            Closed?.Invoke();
        }, Hud.PlainColour));
        buttons.AddChild(MakeButton("end_quit", "Quit", () => GetTree().Quit(), Hud.PlainColour));
    }

    private static Label Centered(Label label)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(500, 0);
        return label;
    }

    private static Button MakeButton(string name, string text, Action pressed, Color colour)
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        b.CustomMinimumSize = new Vector2(150, 42);
        b.AddThemeFontSizeOverride("font_size", 18);
        Hud.Frame(b, colour);
        b.Pressed += pressed;
        return b;
    }
}
