using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The statistics on the match end panel (issue #388): a table with a row per side in their colour (units trained,
/// the biggest army, kills, losses, goods gathered and spent, buildings finished and lost, techs) and a line graph
/// of the match with a button per <see cref="StatKind"/> (Army, Workers, Gathered, Kills). Reads
/// <see cref="Simulation.Stats"/>. The graph's buttons are named stats_army, stats_workers, stats_gathered and
/// stats_kills for scripted input.
/// </summary>
public partial class MatchStatsView : VBoxContainer
{
    private static readonly (StatKind Kind, string Name, string Label)[] Kinds =
    {
        (StatKind.Army, "stats_army", "Army"),
        (StatKind.Workers, "stats_workers", "Workers"),
        (StatKind.Gathered, "stats_gathered", "Goods gathered"),
        (StatKind.Kills, "stats_kills", "Kills"),
    };

    private StatGraph _graph = null!;
    private readonly List<Button> _kindButtons = new();

    public void Init(Simulation sim, int me)
    {
        Name = "end_stats";
        AddThemeConstantOverride("separation", 8);
        var stats = sim.Stats;

        var grid = new GridContainer { Columns = 10, Name = "stats_table" };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 2);
        grid.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        AddChild(grid);
        string[] heads = { "", "Trained", "Biggest army", "Kills", "Losses", "Gathered", "Spent", "Built", "Lost", "Techs" };
        foreach (string h in heads)
        {
            var l = Hud.MakeLabel(h, 13);
            l.ThemeTypeVariation = UiStyle.Dim;
            l.HorizontalAlignment = HorizontalAlignment.Right;
            grid.AddChild(l);
        }
        foreach (int p in sim.Match.Players)
        {
            var samples = stats.Samples(p);
            var last = samples.Count > 0 ? samples[^1] : stats.Take(p);
            string who = sim.FactionOf(p).Name + (p == me ? " (you)" : "");
            var name = Hud.MakeLabel(who, 15);
            name.AddThemeColorOverride("font_color", Colour(p));
            grid.AddChild(name);
            foreach (int n in new[] { stats.Trained(p), stats.PeakArmy(p), last.Kills, last.Losses, last.Gathered, last.Spent,
                         stats.Built(p), stats.Lost(p), last.Techs })
            {
                var l = Hud.MakeLabel(n.ToString(System.Globalization.CultureInfo.InvariantCulture), 15);
                l.HorizontalAlignment = HorizontalAlignment.Right;
                grid.AddChild(l);
            }
        }

        var row = new HBoxContainer { Alignment = AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        AddChild(row);
        _graph = new StatGraph { Name = "stats_graph", CustomMinimumSize = new Vector2(720, 190) };
        foreach (int p in sim.Match.Players) _graph.Lines.Add((Colour(p), stats.Samples(p)));
        foreach (var (kind, id, label) in Kinds)
        {
            var b = Hud.MakeButton(label);
            b.Name = id;
            b.ToggleMode = false;
            b.CustomMinimumSize = new Vector2(120, 30);
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Pressed += () => Show(kind);
            _kindButtons.Add(b);
            row.AddChild(b);
        }
        AddChild(_graph);
        Show(StatKind.Army);
        int most = 0;
        foreach (int p in sim.Match.Players) most = Math.Max(most, stats.Samples(p).Count);
        GD.Print($"Match stats: sides={sim.Match.Players.Count} samples={most} trained={stats.Trained(me)} army={stats.PeakArmy(me)}");
    }

    private void Show(StatKind kind)
    {
        _graph.Kind = kind;
        _graph.QueueRedraw();
        for (int k = 0; k < Kinds.Length; k++)
            Hud.Frame(_kindButtons[k], Kinds[k].Kind == kind ? Hud.AccentColour : Hud.PlainColour);
    }

    private static Color Colour(int player) => UnitRenderer.TeamColors[player & 7].Lightened(0.3f);

    /// <summary>The line graph: one line per side of the chosen statistic against match time.</summary>
    private partial class StatGraph : Control
    {
        public readonly List<(Color Colour, IReadOnlyList<StatSample> Samples)> Lines = new();
        public StatKind Kind;

        public override void _Draw()
        {
            var font = UiStyle.Theme.DefaultFont ?? ThemeDB.FallbackFont;
            const int FontSize = 12;
            float left = 46, bottom = 20, top = 8, right = 10;
            var area = new Rect2(left, top, Size.X - left - right, Size.Y - top - bottom);
            DrawRect(area, new Color(0, 0, 0, 0.25f));
            long end = 1;
            int most = 1;
            foreach (var (_, samples) in Lines)
                foreach (var s in samples)
                {
                    end = Math.Max(end, s.Tick);
                    most = Math.Max(most, MatchStats.Value(s, Kind));
                }
            int step = NiceStep(most);
            int ceiling = (most + step - 1) / step * step;
            var dim = UiStyle.Current.DimText;
            for (int v = 0; v <= ceiling; v += step)
            {
                float y = area.End.Y - area.Size.Y * v / ceiling;
                DrawLine(new Vector2(area.Position.X, y), new Vector2(area.End.X, y), new Color(dim, 0.18f));
                DrawString(font, new Vector2(0, y + 4), Short(v), HorizontalAlignment.Right, left - 6, FontSize, dim);
            }
            int minutes = (int)(end / (60 * Simulation.TicksPerSecond));
            int every = Math.Max(1, NiceStep(Math.Max(1, minutes)));
            for (int m = 0; m <= minutes; m += every)
            {
                float x = area.Position.X + area.Size.X * (m * 60f * Simulation.TicksPerSecond) / end;
                DrawString(font, new Vector2(x - 20, Size.Y - 4), $"{m} min", HorizontalAlignment.Center, 40, FontSize, dim);
            }
            foreach (var (colour, samples) in Lines)
            {
                if (samples.Count == 0) continue;
                var points = new Vector2[samples.Count];
                for (int k = 0; k < samples.Count; k++)
                    points[k] = new Vector2(area.Position.X + area.Size.X * samples[k].Tick / end,
                        area.End.Y - area.Size.Y * MatchStats.Value(samples[k], Kind) / ceiling);
                if (points.Length > 1) DrawPolyline(points, colour, 2.5f, true);
                DrawCircle(points[^1], 3.5f, colour);
            }
        }

        /// <summary>A round step that splits 0..most into about four.</summary>
        private static int NiceStep(int most)
        {
            int raw = Math.Max(1, (most + 3) / 4);
            int pow = 1;
            while (pow * 10 <= raw) pow *= 10;
            foreach (int f in new[] { 1, 2, 5, 10 })
                if (f * pow >= raw) return f * pow;
            return 10 * pow;
        }

        private static string Short(int v) => v >= 10000 ? $"{v / 1000}k" : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
