using Godot;

/// <summary>
/// Wraps long tooltips. Godot draws a tooltip on one line as wide as its text, so the long explanations on the HUD's
/// buttons ran off the right of the screen. This catches each tooltip's label as Godot adds it and, when its text is
/// wider than <see cref="MaxWidth"/>, breaks its lines at the spaces to fit; short tooltips stay as they were.
/// </summary>
public static class TooltipWrap
{
    /// <summary>The widest a tooltip grows before its words wrap, in pixels.</summary>
    public const float MaxWidth = 620f;

    private static bool _installed;

    public static void Install(SceneTree tree)
    {
        if (_installed) return;
        _installed = true;
        tree.NodeAdded += Fit;
    }

    private static void Fit(Node node)
    {
        if (node is not Label label || (label.Name != "TooltipLabel" && label.ThemeTypeVariation != "TooltipLabel") || label.Text.Length == 0) return;
        var font = label.GetThemeFont("font", "TooltipLabel");
        int size = label.GetThemeFontSize("font_size", "TooltipLabel");
        float Width(string s) => font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
        bool changed = false;
        var lines = new System.Collections.Generic.List<string>();
        foreach (var line in label.Text.Split('\n'))
        {
            if (Width(line) <= MaxWidth)
            {
                lines.Add(line);
                continue;
            }
            // Break it at the spaces, as many words to a line as fit. The breaks go into the text itself, so the popup is
            // sized to the lines as they are drawn.
            changed = true;
            var current = new System.Text.StringBuilder();
            foreach (var word in line.Split(' '))
            {
                if (current.Length > 0 && Width(current + " " + word) > MaxWidth)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }
                if (current.Length > 0) current.Append(' ');
                current.Append(word);
            }
            if (current.Length > 0) lines.Add(current.ToString());
        }
        if (changed) label.Text = string.Join("\n", lines);
    }
}
