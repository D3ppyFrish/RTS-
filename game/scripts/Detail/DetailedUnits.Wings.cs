using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Wings on the back (the Fey's sprite, wisp, thorn knight, enchanter, worker, healer and sapper;
/// <see cref="Skeleton.HasWing"/>): a bone for each side's,
/// which the chest carries and which turns about where the wings grow from the back, so they sweep back and forward
/// as an insect's do. What they do follows what the unit is doing: a slow fan as it stands, with a shiver now and
/// then; a fast beat as it moves, wider the faster it goes; drawn back as it winds up a blow and thrown open as the
/// blow lands; thrown back by a blow that gets through; spread wide over a foe cut down; a last flutter as it dies,
/// then still. One with no legs (the wisp) is held up by them: it beats them slowly and widely all the time.
/// A look only: the rules know nothing of wings.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether wings on the back move (--wings=off holds them as the model has them).</summary>
    public static bool Wings = true;

    /// <summary>Beats a second of wings on the back: one on legs, and one the wings hold up.</summary>
    public const float WingBeats = 7.5f, HoverBeats = 2.6f;

    /// <summary>Winged models drawn with their wings moving and wing beats begun, since the start (for <see cref="DescribeWings"/>).</summary>
    private int _winged, _wingBeats;
    private int _wingedFrame = -1, _wingedNow;

    /// <summary>
    /// Where the wings on the back of a unit doing <paramref name="m"/> aim to be (<see cref="Pose.WingFold"/>) and how
    /// wide they beat (<see cref="Pose.WingBeat"/>); <paramref name="run"/> is how much of a run its walk is (0..1).
    /// </summary>
    private static void AimWings(Skel sk, in Motion m, float time, int id, float run, ref Pose j)
    {
        if (!Wings) return;
        float s = Math.Clamp(m.Stride, 0f, 1f), still = 1f - s, fight = Math.Clamp(m.Fight, 0f, 1f);
        bool hovers = !sk.HasLegs;
        // Standing: fanned slowly shut and open, each in its own time, with a shiver now and then.
        float fan = 0.5f + 0.5f * MathF.Sin(time * MathF.Tau * 0.42f + id * 2.3f);
        float shiver = Math.Max(0f, MathF.Sin(time * 0.83f + id * 1.7f) - 0.82f) / 0.18f;
        float fold = Mix(0.06f, 0.34f, fan) * still * (1f - fight);
        float beat = 0.16f * shiver * still * (1f - fight);
        // On the move: beating, wider the faster it goes, and swept a little back.
        fold += 0.1f * s;
        beat += Mix(0.14f, 0.3f, run) * s;
        // Held up by them: a slow wide beat all the time.
        if (hovers) (fold, beat) = (0.05f + 0.1f * s, 0.34f + 0.1f * s);
        if (fight > 0f && m.Period > 0f)
        {
            // Drawn back as the blow is wound up, thrown open as it lands, buzzing on after it.
            float wind = m.Until > 0f ? 1f - Math.Clamp(m.Until / Math.Min(0.45f, m.Period * 0.5f), 0f, 1f) : 0f;
            float landed = MathF.Exp(-Math.Max(0f, m.Since) * 5f);
            fold += fight * (0.3f * wind - 0.28f * landed);
            beat += fight * (hovers ? 0.12f : 0.26f) * landed;
        }
        // Tucked behind a raised shield; thrown back by a blow that gets through; spread wide over a foe cut down.
        fold += 0.2f * Math.Max(m.Guard, m.Jolt) + 0.45f * m.Flinch;
        beat += 0.18f * m.Flinch;
        if (m.Flourish > 0f) (fold, beat) = (Mix(fold, -0.3f, m.Flourish), Mix(beat, 0.1f, m.Flourish));
        if (m.Death is { } death && death.Seconds > 0f)
        {
            // A last flutter, then still: half raised off the ground under one on its back, laid back on one face down.
            float t = death.Seconds;
            beat = 0.32f * MathF.Exp(-t * 2.4f);
            fold = Mix(0.5f, death.Forward ? 0.3f : -0.42f, Mathf.SmoothStep(StaggerSeconds, StaggerSeconds + FallSeconds, t));
        }
        (j.WingFold, j.WingBeat) = (fold, beat);
    }

    /// <summary>
    /// The wings' beat this frame on top of where they have come to (<paramref name="pose"/>'s
    /// <see cref="Pose.WingFold"/> is where they are drawn): the beat runs on, at its own rate, and is counted.
    /// </summary>
    private void Beat(Skel sk, Puppet puppet, ref Pose pose, bool again, bool fresh, int id)
    {
        if (!Wings) { (pose.WingFold, pose.WingBeat) = (0f, 0f); return; }
        if (fresh) puppet.WingPhase = Chance(id, 11) * MathF.Tau;
        else if (!again) puppet.WingPhase = Mathf.PosMod(puppet.WingPhase + _delta * MathF.Tau * (sk.HasLegs ? WingBeats : HoverBeats), MathF.Tau);
        float stroke = MathF.Sin(puppet.WingPhase);
        if (!again)
        {
            if (_wingedFrame != _frameNo) (_wingedFrame, _wingedNow) = (_frameNo, 0);
            _wingedNow++;
            _winged = Math.Max(_winged, _wingedNow);
            // A beat begun: the stroke turning back, while they beat wide enough to see.
            bool down = stroke < 0f;
            if (down && !puppet.WingDown && pose.WingBeat > 0.05f) _wingBeats++;
            puppet.WingDown = down;
        }
        pose.WingFold += pose.WingBeat * stroke;
    }

    /// <summary>For scripted tests: the most winged models drawn in one frame with their wings on bones, and the wing beats begun.</summary>
    public string DescribeWings() => $"winged={_winged} wing_beats={_wingBeats}";
}
