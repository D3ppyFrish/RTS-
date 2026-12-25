using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// The grade: the last thing done to the picture, as a film is graded. The light of each hour and weather already
/// has its colours (<see cref="DayCycle"/>); the grade gives each its mood on top. It draws the picture's dark
/// tones toward one colour and its bright tones toward another (cool shade under a warm sun, blue night round
/// warm lamps), gives it more or less contrast, makes dull colours richer or thinner, and lifts or deepens the
/// blacks. A look for noon, for the golden hours, for night, for storm and for fog, blended by the hour and the
/// weather as they change.
///
/// It is one table of colours (a 3D texture the tone mapper looks every pixel up in:
/// <see cref="Godot.Environment.AdjustmentColorCorrection"/>), so it costs the same whatever it does. The table
/// is written again only when the look has moved on. With it comes a soft darkening toward the corners of the
/// screen (the vignette), under the HUD. Full renderer only: the compatibility renderer, which the screenshot
/// scripts draw with, keeps the picture it had. <c>--grade=off</c> and the scripted <c>grade off</c> turn both off.
/// </summary>
public partial class WorldLighting
{
    /// <summary>Whether the picture is graded at all (<c>--grade=off</c>).</summary>
    public static bool GradeWanted = true;

    /// <summary>
    /// A look. <paramref name="Shade"/> and <paramref name="Glow"/> are the colours the dark and the bright tones are
    /// drawn toward, by <paramref name="ShadeBy"/> and <paramref name="GlowBy"/>; <paramref name="Contrast"/> steepens the
    /// middle tones (or flattens them, below 0); <paramref name="Vibrance"/> enriches the colours that are dull
    /// (thins them, below 0); <paramref name="Lift"/> raises the blacks toward grey; <paramref name="Gamma"/> below 1
    /// brightens the middle tones and above 1 deepens them.
    /// </summary>
    public readonly record struct Grade(Color Shade, float ShadeBy, Color Glow, float GlowBy, float Contrast, float Vibrance, float Lift, float Gamma)
    {
        public Grade Lerp(Grade b, float t) => new(
            Shade.Lerp(b.Shade, t), Mathf.Lerp(ShadeBy, b.ShadeBy, t), Glow.Lerp(b.Glow, t), Mathf.Lerp(GlowBy, b.GlowBy, t),
            Mathf.Lerp(Contrast, b.Contrast, t), Mathf.Lerp(Vibrance, b.Vibrance, t), Mathf.Lerp(Lift, b.Lift, t), Mathf.Lerp(Gamma, b.Gamma, t));

        /// <summary>How far apart two looks are: the most any of their numbers differ by.</summary>
        public float Apart(Grade b) => Mathf.Max(
            Mathf.Max(Mathf.Max(Away(Shade, b.Shade), Away(Glow, b.Glow)), Mathf.Max(Mathf.Abs(ShadeBy - b.ShadeBy), Mathf.Abs(GlowBy - b.GlowBy))),
            Mathf.Max(Mathf.Max(Mathf.Abs(Contrast - b.Contrast), Mathf.Abs(Vibrance - b.Vibrance)), Mathf.Max(Mathf.Abs(Lift - b.Lift), Mathf.Abs(Gamma - b.Gamma))));

        private static float Away(Color a, Color b) => Mathf.Max(Mathf.Abs(a.R - b.R), Mathf.Max(Mathf.Abs(a.G - b.G), Mathf.Abs(a.B - b.B)));
    }

    /// <summary>No grade: the picture as it comes.</summary>
    public static readonly Grade Plain = new(Colors.White, 0f, Colors.White, 0f, 0f, 0f, 0f, 1f);

    // The looks. Noon: clean and vivid, the shade a little blue. The golden hours: orange light, violet shade,
    // the richest colours of the day. Night: deep blue shade, the lamps' and windows' light kept warm against it.
    // Storm: steel and teal, hard contrast, the colour drained. Fog: soft and pale, the blacks a little grey.
    private static readonly Grade NoonGrade = new(new Color(0.50f, 0.66f, 1f), 0.10f, new Color(1f, 0.94f, 0.80f), 0.06f, 0.14f, 0.12f, 0f, 1f);
    private static readonly Grade GoldenGrade = new(new Color(0.46f, 0.50f, 1f), 0.18f, new Color(1f, 0.74f, 0.46f), 0.14f, 0.16f, 0.26f, 0f, 1f);
    private static readonly Grade NightGrade = new(new Color(0.24f, 0.44f, 1f), 0.21f, new Color(1f, 0.80f, 0.55f), 0.14f, 0.24f, 0.10f, 0f, 1.08f);
    private static readonly Grade StormGrade = new(new Color(0.30f, 0.52f, 0.70f), 0.24f, new Color(0.84f, 0.93f, 1f), 0.10f, 0.40f, -0.05f, 0f, 1.15f);
    private static readonly Grade FogGrade = new(new Color(0.62f, 0.68f, 0.76f), 0.10f, new Color(1f, 0.98f, 0.94f), 0.04f, 0f, -0.06f, 0.02f, 1f);
    // The two skies that are omens: an eclipse (a cold violet dusk at midday, the colour gone out of things) and a
    // blood moon (red in the shade, hard and hot).
    private static readonly Grade EclipseGrade = new(new Color(0.46f, 0.30f, 0.84f), 0.20f, new Color(1f, 0.86f, 0.70f), 0.10f, 0.20f, -0.16f, 0f, 1f);
    private static readonly Grade BloodMoonGrade = new(new Color(0.92f, 0.20f, 0.24f), 0.22f, new Color(1f, 0.62f, 0.46f), 0.12f, 0.24f, 0.10f, 0f, 1f);

    /// <summary>The look for a light and a weather at an hour.</summary>
    public static Grade GradeFor(float hour, DayCycle.Light light, DayCycle.WeatherLook look, float eclipse = 0f, float bloodMoon = 0f)
    {
        // The golden hours are the hours of a low sun; night comes in with the lanterns.
        float day = (hour - DayCycle.Sunrise) / (DayCycle.Sunset - DayCycle.Sunrise);
        float elevation = day is > 0f and < 1f ? Mathf.Sin(day * Mathf.Pi) * 68f : 0f;
        float golden = 1f - Mathf.SmoothStep(8f, 40f, elevation);
        var g = NoonGrade.Lerp(GoldenGrade, golden).Lerp(NightGrade, light.Lanterns * light.Lanterns);
        g = g.Lerp(StormGrade, Mathf.Clamp(Mathf.Max(look.Rain, look.Cloud * 0.35f), 0f, 1f));
        g = g.Lerp(FogGrade, Mathf.SmoothStep(0.4f, 1f, look.Mist));
        return g.Lerp(EclipseGrade, eclipse).Lerp(BloodMoonGrade, bloodMoon);
    }

    /// <summary>A colour of the picture (as it is shown, 0 to 1) under a look.</summary>
    public static Vector3 Graded(in Grade g, Vector3 c)
    {
        float l = Luma(c);
        // The dark tones toward one colour, the bright toward another: by each colour's hue alone (its own
        // brightness taken out), so neither lightens nor darkens the picture. Pure black stays black.
        float dark = (1f - l) * (1f - l) * Mathf.SmoothStep(0f, 0.08f, l), bright = l * l;
        c = Pushed(Pushed(c, Hue(g.Shade), g.ShadeBy * dark), Hue(g.Glow), g.GlowBy * bright);
        // Contrast: an S through the middle, the ends held.
        c = new Vector3(Curve(c.X, g.Contrast), Curve(c.Y, g.Contrast), Curve(c.Z, g.Contrast));
        if (g.Gamma != 1f) c = new Vector3(Mathf.Pow(Mathf.Max(c.X, 0f), g.Gamma), Mathf.Pow(Mathf.Max(c.Y, 0f), g.Gamma), Mathf.Pow(Mathf.Max(c.Z, 0f), g.Gamma));
        // Vibrance: the duller a colour is, the more of it; a colour already strong is left alone.
        float most = Mathf.Max(c.X, Mathf.Max(c.Y, c.Z)), least = Mathf.Min(c.X, Mathf.Min(c.Y, c.Z));
        float grey = Luma(c);
        c = new Vector3(grey, grey, grey) + (c - new Vector3(grey, grey, grey)) * (1f + g.Vibrance * (1f - Mathf.Clamp(most - least, 0f, 1f)));
        c += (Vector3.One - c) * g.Lift;
        return new Vector3(Mathf.Clamp(c.X, 0f, 1f), Mathf.Clamp(c.Y, 0f, 1f), Mathf.Clamp(c.Z, 0f, 1f));
    }

    private static float Luma(Vector3 c) => c.X * 0.299f + c.Y * 0.587f + c.Z * 0.114f;

    /// <summary>A colour's hue as a push with no brightness of its own.</summary>
    private static Vector3 Hue(Color c)
    {
        var v = new Vector3(c.R, c.G, c.B);
        float l = Luma(v);
        return v - new Vector3(l, l, l);
    }

    /// <summary>
    /// A colour pushed toward a hue, less the more it is that hue already: a grey shadow takes the night's blue
    /// whole, the sea by night (as blue as can be shown) takes none, where it would only lose what red and green
    /// it has left and turn to ink.
    /// </summary>
    private static Vector3 Pushed(Vector3 c, Vector3 hue, float by)
    {
        float l = Luma(c);
        var own = c - new Vector3(l, l, l);
        float most = Mathf.Max(c.X, Mathf.Max(c.Y, c.Z)), least = Mathf.Min(c.X, Mathf.Min(c.Y, c.Z));
        float rich = most > 0.0001f ? (most - least) / most : 0f;
        float ownLength = own.Length(), hueLength = hue.Length();
        float along = ownLength > 0.00001f && hueLength > 0.00001f ? Mathf.Max(0f, own.Dot(hue) / (ownLength * hueLength)) : 0f;
        return c + hue * (by * (1f - along * rich));
    }

    private static float Curve(float v, float by)
    {
        float x = Mathf.Clamp(v, 0f, 1f), s = x * x * (3f - 2f * x);
        return by >= 0f ? Mathf.Lerp(x, s, by) : x + by * (s - x);
    }

    /// <summary>Texels a side of the table: the tone mapper blends between them.</summary>
    private const int GradeSize = 32;
    /// <summary>The table is written again once the look is this far from the one written, and no sooner than this (seconds) after the last time.</summary>
    private const float GradeStep = 0.012f, GradeEvery = 0.4f;

    private ImageTexture3D? _gradeTable;
    private readonly byte[][] _gradeSlices = new byte[GradeSize][];
    private Grade _graded = Plain;
    private bool _gradeOn, _gradeWritten;
    private float _gradeWait;
    private ColorRect? _vignette;
    private ShaderMaterial? _vignetteMaterial;

    /// <summary>The look the picture has now, and how often the table has been written.</summary>
    public Grade GradeNow => _graded;
    public int GradeWrites { get; private set; }
    /// <summary>Whether the picture is graded (the full renderer, and not turned off).</summary>
    public bool Grading => _gradeOn;

    private void InitGrade()
    {
        for (int i = 0; i < GradeSize; i++) _gradeSlices[i] = new byte[GradeSize * GradeSize * 3];
        _vignetteMaterial = new ShaderMaterial { Shader = new Shader { Code = VignetteCode } };
        _vignette = new ColorRect { Material = _vignetteMaterial, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _vignette.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        // Under everything else drawn flat on the screen (the HUD, the panels), over the world.
        var layer = new CanvasLayer { Layer = -10 };
        layer.AddChild(_vignette);
        AddChild(layer);
        SetGrading(GradeWanted);
    }

    /// <summary>Turns the grade and the vignette on or off (they are only ever on with the full renderer).</summary>
    public void SetGrading(bool on)
    {
        _gradeOn = on && _full;
        _gradeWritten = false;
        if (!_gradeOn) _env.AdjustmentColorCorrection = null;
        if (_vignette != null) _vignette.Visible = _gradeOn;
    }

    private void UpdateGrade(DayCycle.Light light, double delta)
    {
        if (!_gradeOn) return;
        var want = GradeFor(Hour, light, Look, Eclipse, BloodMoon);
        _gradeWait -= (float)delta;
        if (!_gradeWritten || (_gradeWait <= 0f && want.Apart(_graded) > GradeStep))
        {
            WriteGrade(want);
            _gradeWait = GradeEvery;
        }
        // The corners darken more by night, when the eye is drawn to the lamps, and under heavy weather.
        _vignetteMaterial!.SetShaderParameter("strength", Mathf.Lerp(0.2f, 0.34f, Mathf.Max(light.Lanterns, Look.Rain)));
    }

    private void WriteGrade(Grade g)
    {
        const int n = GradeSize;
        var images = new Godot.Collections.Array<Image>();
        for (int b = 0; b < n; b++)
        {
            var slice = _gradeSlices[b];
            int i = 0;
            for (int gr = 0; gr < n; gr++)
            for (int r = 0; r < n; r++)
            {
                var c = Graded(g, new Vector3(At(r), At(gr), At(b)));
                slice[i++] = (byte)Mathf.RoundToInt(c.X * 255f);
                slice[i++] = (byte)Mathf.RoundToInt(c.Y * 255f);
                slice[i++] = (byte)Mathf.RoundToInt(c.Z * 255f);
            }
            images.Add(Image.CreateFromData(n, n, false, Image.Format.Rgb8, slice));
        }
        if (_gradeTable == null)
        {
            _gradeTable = new ImageTexture3D();
            _gradeTable.Create(Image.Format.Rgb8, n, n, n, false, images);
        }
        else _gradeTable.Update(images);
        foreach (var image in images) image.Dispose();
        _env.AdjustmentColorCorrection = _gradeTable;
        _graded = g;
        _gradeWritten = true;
        GradeWrites++;
    }

    /// <summary>
    /// The colour a texel of the table stands for: the one at its middle, which is where the tone mapper reads it
    /// unblended, but black and white themselves at the two ends, so the grade leaves them be (the tone mapper
    /// reads nothing past the middle of an end texel).
    /// </summary>
    private static float At(int texel) => texel == 0 ? 0f : texel == GradeSize - 1 ? 1f : (texel + 0.5f) / GradeSize;

    private string DescribeGrade() => _gradeOn
        ? FormattableString.Invariant($"grade=on grade_writes={GradeWrites} grade_contrast={_graded.Contrast:0.00} grade_vibrance={_graded.Vibrance:0.00}")
        : "grade=off";

    // The vignette: nothing in the middle of the screen, a soft dark blue toward its corners.
    private const string VignetteCode = @"
shader_type canvas_item;
uniform float strength = 0.2;
void fragment() {
    vec2 d = (UV - 0.5) * vec2(1.0, 0.82);
    float edge = smoothstep(0.32, 0.78, length(d));
    COLOR = vec4(0.01, 0.012, 0.03, edge * edge * strength);
}
";
}
