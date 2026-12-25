using System;
using Godot;

namespace Rts.Game;

/// <summary>
/// Soft focus up close. Bring the camera down among the houses and the land far behind what it looks at goes softly
/// out of focus, as it does through a lens held close to a model: the town in front of you is sharp, the woods on
/// the far side of the valley are not, and the picture has depth. It is there only for the close view: it fades
/// away as the camera pulls back and is gone before the heights the game is played from
/// (<see cref="FocusGoneAt"/>), where everything on the screen is to be seen sharp.
///
/// The engine's depth of field on the camera (<see cref="CameraAttributesPractical"/>), far side only: what is
/// nearer than the place looked at stays sharp. Full renderer, Lighting at High or Ultra, and the Options panel's
/// Soft focus up close (<see cref="GameSettings.SoftFocus"/>); <c>--soft-focus=off</c> and the scripted
/// <c>softfocus off</c> turn it off for a run.
/// </summary>
public partial class WorldLighting
{
    /// <summary>Whether the far distance may go out of focus at all (<c>--soft-focus=off</c>).</summary>
    public static bool SoftFocusWanted = true;

    /// <summary>The camera's distance (metres) from what it looks at up to which the focus is at its softest, and from which there is none.</summary>
    private const float FocusFullAt = 12f, FocusGoneAt = 30f;
    /// <summary>
    /// In camera distances: how far beyond the place looked at everything is still sharp, and how much further on
    /// it is as soft as it gets.
    /// </summary>
    private const float SharpFor = 0.7f, SoftOver = 3f;
    /// <summary>How soft that is (the engine's blur amount).</summary>
    private const float Softest = 0.06f;

    private CameraAttributesPractical? _lens;
    private bool _focusOn = true;

    /// <summary>How much of the soft focus the picture has now, 0 to 1.</summary>
    public float SoftFocus { get; private set; }

    private void InitFocus()
    {
        if (!_full) return;
        _lens = new CameraAttributesPractical { DofBlurFarEnabled = false, DofBlurNearEnabled = false };
        _rig.Camera.Attributes = _lens;
        // Smooth discs of blur, not the boxes the fastest setting leaves.
        RenderingServer.CameraAttributesSetDofBlurBokehShape(RenderingServer.DofBokehShape.Circle);
        RenderingServer.CameraAttributesSetDofBlurQuality(RenderingServer.DofBlurQuality.Medium, true);
        _focusOn = SoftFocusWanted;
    }

    /// <summary>Turns the soft focus on or off (a scripted run's "softfocus" step).</summary>
    public void SetSoftFocus(bool on) => _focusOn = on;

    private void UpdateFocus()
    {
        if (_lens == null) return;
        float distance = _rig.Distance;
        bool wanted = _focusOn && GameSettings.SoftFocus && GameSettings.Lighting >= LightingQuality.High;
        SoftFocus = wanted ? 1f - Mathf.SmoothStep(FocusFullAt, FocusGoneAt, distance) : 0f;
        bool on = SoftFocus > 0.02f;
        if (_lens.DofBlurFarEnabled != on) _lens.DofBlurFarEnabled = on;
        if (!on) return;
        _lens.DofBlurFarDistance = distance * (1f + SharpFor);
        _lens.DofBlurFarTransition = distance * SoftOver;
        _lens.DofBlurAmount = Softest * SoftFocus;
    }

    private string DescribeFocus() => FormattableString.Invariant($"soft_focus={SoftFocus:0.00}");
}
