using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The story of the war on the match end panel (see <see cref="WarStory"/>): its name, a graph of each side's strength
/// over the match with the turning points marked and numbered, the chapters beside it (the same numbers), the heroes
/// and veterans who stood out, and what decided it. Named end_story; its parts story_name, story_graph, story_beats,
/// story_heroes and story_decided, for scripted input.
/// </summary>
public partial class WarStoryView : VBoxContainer
{
    public static readonly Color Gold = new(1f, 0.82f, 0.36f);

    public void Init(Simulation sim, WarStory story, int me)
    {
        Name = "end_story";
        AddThemeConstantOverride("separation", 10);

        var name = Hud.MakeLabel(story.Name, 30);
        name.Name = "story_name";
        name.ThemeTypeVariation = UiStyle.Heading;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.AddThemeColorOverride("font_color", Gold);
        AddChild(name);
        var sides = new List<string>();
        foreach (int p in story.Sides) sides.Add(sim.FactionOf(p).Name + (p == me ? " (you)" : ""));
        var sub = Hud.MakeLabel(string.Join("  ·  ", sides) + $"  ·  {WarStory.Clock(story.EndTick)}", 14);
        sub.ThemeTypeVariation = UiStyle.Dim;
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        AddChild(sub);

        var top = new HBoxContainer();
        top.AddThemeConstantOverride("separation", 16);
        AddChild(top);
        var graphColumn = new VBoxContainer();
        graphColumn.AddThemeConstantOverride("separation", 4);
        top.AddChild(graphColumn);
        graphColumn.AddChild(Section("Strength through the war"));
        var graph = new StrengthGraph { Name = "story_graph", CustomMinimumSize = new Vector2(600, 230), Story = story };
        foreach (int p in story.Sides) graph.Lines.Add((Colour(p), sim.Stats.Samples(p), p == me));
        graphColumn.AddChild(graph);
        var legend = new HFlowContainer();
        legend.AddThemeConstantOverride("h_separation", 14);
        foreach (int p in story.Sides)
        {
            var l = Hud.MakeLabel("■ " + sim.FactionOf(p).Name + (p == me ? " (you)" : ""), 13);
            l.AddThemeColorOverride("font_color", Colour(p));
            legend.AddChild(l);
        }
        graphColumn.AddChild(legend);

        var beatColumn = new VBoxContainer { Name = "story_beats", CustomMinimumSize = new Vector2(430, 0) };
        beatColumn.AddThemeConstantOverride("separation", 5);
        top.AddChild(beatColumn);
        beatColumn.AddChild(Section("How it went"));
        if (story.Beats.Count == 0)
        {
            var none = Hud.MakeLabel("A quiet war: no great battles, and no side ever pulled ahead.", 14);
            none.ThemeTypeVariation = UiStyle.Dim;
            none.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            beatColumn.AddChild(none);
        }
        for (int k = 0; k < story.Beats.Count; k++)
        {
            var b = story.Beats[k];
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            beatColumn.AddChild(row);
            var badge = new BeatBadge { Number = k + 1, Colour = BeatColour(b, Colour), CustomMinimumSize = new Vector2(22, 22) };
            row.AddChild(badge);
            var when = Hud.MakeLabel(WarStory.Clock(b.Tick), 13);
            when.ThemeTypeVariation = UiStyle.Dim;
            when.CustomMinimumSize = new Vector2(40, 0);
            row.AddChild(when);
            var text = Hud.MakeLabel(b.Text, 14);
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            text.CustomMinimumSize = new Vector2(340, 0);
            row.AddChild(text);
        }

        var bottom = new HBoxContainer();
        bottom.AddThemeConstantOverride("separation", 16);
        AddChild(bottom);
        var heroes = new VBoxContainer { Name = "story_heroes", CustomMinimumSize = new Vector2(600, 0) };
        heroes.AddThemeConstantOverride("separation", 4);
        bottom.AddChild(heroes);
        heroes.AddChild(Section("Heroes and veterans"));
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 8);
        chips.AddThemeConstantOverride("v_separation", 6);
        heroes.AddChild(chips);
        if (story.Standouts.Count == 0)
        {
            var none = Hud.MakeLabel("No one stood out: it was won by many hands.", 14);
            none.ThemeTypeVariation = UiStyle.Dim;
            chips.AddChild(none);
        }
        foreach (var s in story.Standouts) chips.AddChild(Standout(sim, s, me));

        var decided = new VBoxContainer { Name = "story_decided", CustomMinimumSize = new Vector2(430, 0) };
        decided.AddThemeConstantOverride("separation", 4);
        bottom.AddChild(decided);
        decided.AddChild(Section("What decided it"));
        var why = Hud.MakeLabel(story.Decided, 15);
        why.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        why.CustomMinimumSize = new Vector2(430, 0);
        why.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.85f));
        decided.AddChild(why);

        GD.Print($"War story: \"{story.Name}\" beats={story.Beats.Count} battles={story.Battles.Count} standouts={story.Standouts.Count} decided=\"{story.Decided}\"");
    }

    private static Label Section(string text)
    {
        var l = Hud.MakeLabel(text, 16);
        l.ThemeTypeVariation = UiStyle.Heading;
        return l;
    }

    public static Color Colour(int player) => UnitRenderer.TeamColors[player & 7].Lightened(0.3f);

    private static Color BeatColour(StoryBeat b, Func<int, Color> colour) => b.Kind switch
    {
        StoryBeatKind.Battle => b.Player >= 0 ? colour(b.Player) : new Color(0.85f, 0.85f, 0.85f),
        StoryBeatKind.Lead => colour(b.Player),
        StoryBeatKind.HallFell => new Color(0.95f, 0.4f, 0.3f),
        StoryBeatKind.Broken => new Color(0.95f, 0.55f, 0.3f),
        _ => new Color(0.7f, 0.7f, 0.75f),
    };

    /// <summary>A unit that stood out: its badge in its side's colour, its kind and side, its kills and rank, and whether it lived.</summary>
    private static Control Standout(Simulation sim, WarStandout s, int me)
    {
        var def = sim.Content.Units[s.Def];
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill.Darkened(0.15f), s.Hero ? Gold.Darkened(0.2f) : Colour(s.Owner).Darkened(0.35f), alpha: 0.9f, margin: 6));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        box.AddChild(row);
        var icon = new TextureRect
        {
            Texture = UiIcons.For(def.Role, UnitRenderer.TeamColors[s.Owner & 7]),
            CustomMinimumSize = new Vector2(30, 30),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        row.AddChild(icon);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 0);
        row.AddChild(col);
        string rank = s.Hero ? "Hero" : s.Rank > 0 ? CombatSystem.RankNames[Math.Min(s.Rank, CombatSystem.RankNames.Length - 1)] : "";
        var title = Hud.MakeLabel((rank.Length > 0 ? rank + " " : "") + def.Name, 14);
        title.AddThemeColorOverride("font_color", s.Hero ? Gold : Colour(s.Owner));
        col.AddChild(title);
        string who = sim.FactionOf(s.Owner).Name + (s.Owner == me ? " (yours)" : "");
        var line = Hud.MakeLabel($"{who} · {s.Kills} kill{(s.Kills == 1 ? "" : "s")} · {(s.Alive ? "lived" : "fell")}", 12);
        line.ThemeTypeVariation = UiStyle.Dim;
        col.AddChild(line);
        box.TooltipText = $"{def.Name} of the {sim.FactionOf(s.Owner).Name}: {s.Valor} valour, {s.Kills} kills" +
                          (s.Battles > 0 ? $", stood out in {s.Battles} battle{(s.Battles == 1 ? "" : "s")}" : "") + (s.Alive ? "." : ", and fell.");
        return box;
    }

    /// <summary>A round badge with a number, as on the graph.</summary>
    private partial class BeatBadge : Control
    {
        public int Number;
        public Color Colour;

        public override void _Draw() => DrawBadge(this, Size / 2, 10f, Number, Colour);
    }

    internal static void DrawBadge(CanvasItem c, Vector2 at, float r, int number, Color colour)
    {
        var font = UiStyle.Theme.DefaultFont ?? ThemeDB.FallbackFont;
        c.DrawCircle(at, r + 1.5f, new Color(0, 0, 0, 0.7f));
        c.DrawCircle(at, r, colour.Darkened(0.35f));
        c.DrawArc(at, r, 0, Mathf.Tau, 24, colour, 1.5f, true);
        string s = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        c.DrawString(font, at + new Vector2(-r, 4.5f), s, HorizontalAlignment.Center, 2 * r, 13, Colors.White);
    }

    /// <summary>Each side's strength against match time, filled beneath; the chapters marked where they happened, and the moment that decided it.</summary>
    private partial class StrengthGraph : Control
    {
        public readonly List<(Color Colour, IReadOnlyList<StatSample> Samples, bool Mine)> Lines = new();
        public WarStory Story = null!;

        public override void _Draw()
        {
            var font = UiStyle.Theme.DefaultFont ?? ThemeDB.FallbackFont;
            const int FontSize = 12;
            float left = 46, bottom = 20, top = 30, right = 12;
            var area = new Rect2(left, top, Size.X - left - right, Size.Y - top - bottom);
            DrawRect(area, new Color(0, 0, 0, 0.3f));
            long end = Math.Max(1, Story.EndTick);
            int most = 1;
            foreach (var (_, samples, _) in Lines)
                foreach (var s in samples) most = Math.Max(most, s.Strength);
            int step = NiceStep(most), ceiling = (most + step - 1) / step * step;
            var dim = UiStyle.Current.DimText;
            for (int v = 0; v <= ceiling; v += step)
            {
                float y = area.End.Y - area.Size.Y * v / ceiling;
                DrawLine(new Vector2(area.Position.X, y), new Vector2(area.End.X, y), new Color(dim, 0.15f));
                DrawString(font, new Vector2(0, y + 4), v >= 10000 ? $"{v / 1000}k" : v.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    HorizontalAlignment.Right, left - 6, FontSize, dim);
            }
            int minutes = (int)(end / (60 * Simulation.TicksPerSecond));
            int every = Math.Max(1, NiceStep(Math.Max(1, minutes)));
            for (int m = 0; m <= minutes; m += every)
            {
                float x = X(area, m * 60L * Simulation.TicksPerSecond, end);
                DrawString(font, new Vector2(x - 20, Size.Y - 4), $"{m} min", HorizontalAlignment.Center, 40, FontSize, dim);
            }
            // The moment that decided it: a band of gold.
            if (Story.DecidedAt >= 0)
            {
                float x = X(area, Story.DecidedAt, end);
                DrawRect(new Rect2(x - 5, area.Position.Y, 10, area.Size.Y), new Color(Gold, 0.16f));
                DrawLine(new Vector2(x, area.Position.Y), new Vector2(x, area.End.Y), new Color(Gold, 0.7f), 1.5f);
            }
            // Filled beneath each line, yours last so it sits on top.
            var order = new List<int>();
            for (int k = 0; k < Lines.Count; k++) if (!Lines[k].Mine) order.Add(k);
            for (int k = 0; k < Lines.Count; k++) if (Lines[k].Mine) order.Add(k);
            foreach (int k in order)
            {
                var (colour, samples, mine) = Lines[k];
                if (samples.Count == 0) continue;
                var points = new Vector2[samples.Count];
                for (int j = 0; j < samples.Count; j++)
                    points[j] = new Vector2(X(area, samples[j].Tick, end), area.End.Y - area.Size.Y * samples[j].Strength / ceiling);
                if (points.Length > 1)
                {
                    var fill = new Vector2[points.Length + 2];
                    points.CopyTo(fill, 0);
                    fill[^2] = new Vector2(points[^1].X, area.End.Y);
                    fill[^1] = new Vector2(points[0].X, area.End.Y);
                    var colours = new Color[fill.Length];
                    for (int j = 0; j < colours.Length; j++) colours[j] = new Color(colour, j < points.Length ? 0.22f : 0.04f);
                    DrawPolygon(fill, colours);
                    DrawPolyline(points, new Color(0, 0, 0, 0.5f), mine ? 5f : 4f, true);
                    DrawPolyline(points, colour, mine ? 3f : 2.2f, true);
                }
                DrawCircle(points[^1], 4f, colour);
            }
            // The chapters: a tick at the time and a numbered badge over the graph.
            // Badges at the same time stand side by side, leftward from the latest, so none hides another.
            int n = Story.Beats.Count;
            var at = new float[n];
            for (int k = n - 1; k >= 0; k--)
            {
                at[k] = X(area, Story.Beats[k].Tick, end);
                if (k < n - 1) at[k] = Math.Min(at[k], at[k + 1] - 22f);
            }
            for (int k = 0; k < n; k++)
            {
                var b = Story.Beats[k];
                float x = X(area, b.Tick, end);
                var c = BeatColour(b, WarStoryView.Colour);
                DrawDashed(new Vector2(x, area.Position.Y), new Vector2(x, area.End.Y), new Color(c, 0.5f));
                if (Math.Abs(at[k] - x) > 1f) DrawLine(new Vector2(at[k], 20), new Vector2(x, area.Position.Y), new Color(c, 0.5f), 1f, true);
                DrawBadge(this, new Vector2(at[k], 12), 10f, k + 1, c);
            }
        }

        private static float X(Rect2 area, long tick, long end) => area.Position.X + area.Size.X * Math.Clamp(tick, 0, end) / end;

        private void DrawDashed(Vector2 a, Vector2 b, Color c)
        {
            float len = a.DistanceTo(b);
            var dir = (b - a) / Math.Max(1, len);
            for (float s = 0; s < len; s += 8) DrawLine(a + dir * s, a + dir * Math.Min(len, s + 4), c, 1f);
        }

        private static int NiceStep(int most)
        {
            int raw = Math.Max(1, (most + 3) / 4), pow = 1;
            while (pow * 10 <= raw) pow *= 10;
            foreach (int f in new[] { 1, 2, 5, 10 })
                if (f * pow >= raw) return f * pow;
            return 10 * pow;
        }
    }
}
