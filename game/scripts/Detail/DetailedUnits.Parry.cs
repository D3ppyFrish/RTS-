using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// Blows in close that meet something before they get through (look only; see <c>UnitRenderer.Meetings.cs</c> for which
/// do): a rigged unit's blow stopped on a foe's weapon or shield lands on the point where the two meet and bounces
/// back off it (<see cref="StoppedAt"/>, <see cref="Bounced"/>), and one warding a blow off with its weapon brings
/// its hand to where its blade crosses that point (<see cref="Warding"/>); both blades are turned at the wrist to
/// pass through the point (see <c>PlaceSkel</c>), so they are drawn meeting.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>
    /// What a model fights with, for working out where two weapons meet: a weapon in its hand that it swings or
    /// thrusts (<see cref="Rod"/>), a shield on its arm, how tall it stands, how long its weapon arm is and how far
    /// its weapon reaches from the grip (metres), which side its weapon arm is on (-1 or 1 along its own x), and its
    /// weapon shoulder up from its feet and out from its middle (metres). One in the saddle
    /// (<see cref="Mounted"/>) is that from the saddle up: as tall as it would stand, lifted
    /// <see cref="Lift"/> off the ground and sitting <see cref="Ahead"/> of its mount's middle (metres), with a lance
    /// (<see cref="Lance"/>) or something it cuts with.
    /// </summary>
    public readonly record struct Fighter(bool Rod, bool Shield, float Height, float Arm, float Reach, float Side, float ShoulderUp, float ShoulderOut,
        float Lift = 0f, float Ahead = 0f, bool Mounted = false, bool Lance = false);

    private static readonly Dictionary<string, Fighter?> Fighters = new();

    /// <summary>
    /// What <paramref name="model"/> fights with; false for a model with no bones of a person's (a beast without a rider
    /// whose arms are its own, a machine, a model drawn stiff-limbed or on all fours), which neither wards a blow off nor
    /// has its own stopped.
    /// </summary>
    public static bool FighterOf(string model, out Fighter fighter)
    {
        if (!Fighters.TryGetValue(model, out var found))
        {
            found = null;
            if (Sculpted.Rigs.TryGetValue(model, out var def) && def.Bones is { } s && !def.Fours && s.HasLeg[0] && s.HasLeg[1] && s.HasArm[s.Weapon])
            {
                const float u = Sculpt.UnitSize;
                int w = s.Weapon;
                float arm = (s.Elbow[w] - s.Shoulder[w]).Length() + (s.Wrist[w] - s.Elbow[w]).Length();
                bool shield = s.Item[1 - w] == Held.Shield && s.HasArm[1 - w];
                found = new Fighter(s.Item[w] == Held.Rod, shield, s.Height * u, arm * u, s.ItemReach[w] * u, SideOf(w),
                    s.Shoulder[w].Y * u, Math.Abs(s.Shoulder[w].X) * u);
            }
            else if (def?.Beast is { } beast) found = FromTheWaist(def) ?? FromTheSaddle(beast);
            Fighters[model] = found;
        }
        fighter = found ?? default;
        return found != null;
    }

    /// <summary>
    /// How far from wound up to landed a blow is when it is stopped on what it meets, and how far back towards wound
    /// up it is thrown off that.
    /// </summary>
    private const float StopShare = 0.74f, ThrustStopShare = 0.82f, BounceShare = 0.26f;

    /// <summary>Seconds a stopped blow stays on what stopped it, and that it then takes to be thrown back off it.</summary>
    private const float StopHold = 0.05f, BounceTime = 0.14f;

    /// <summary>How stiffly the weapon arm follows a blow that is stopped onto the place it is stopped at.</summary>
    private const float StopSnap = 46f;

    /// <summary>A blow as it is stopped: short of where it would have landed, the body not yet thrown all the way into it.</summary>
    private static Guard2 StoppedAt(in Guard2 wound, in Guard2 hit, Strike style) =>
        Guard2.Between(wound, hit, style is Strike.Thrust or Strike.Lance ? ThrustStopShare : StopShare);

    /// <summary>
    /// A blow that was stopped (<see cref="Motion.Stopped"/>), <paramref name="m"/>.Since seconds on: held on what
    /// stopped it for a moment, thrown back off it the way it came, the arm jarred and the body rocked onto its back
    /// foot, then brought back to the ready.
    /// </summary>
    private static Guard2 Bounced(in Motion m, in Guard2 ready, in Guard2 wound, in Guard2 hit, float follow, ref Feel feel)
    {
        var at = StoppedAt(wound, hit, m.Style);
        if (m.Since < StopHold)
        {
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp, feel.Root) = (40f, 0.6f, 26f, 0.65f, 30f);
            return at;
        }
        var back = Guard2.Between(wound, hit, BounceShare);
        back.Lean -= 0.07f;
        back.Z -= 0.035f;
        back.Nod -= 0.06f;
        back.W = back.W with { Reach = back.W.Reach * 0.88f, Blade = back.W.Blade - 0.3f };
        if (m.Since < StopHold + BounceTime)
        {
            // Quick off the mark and a little loose: it shakes as it comes back.
            (feel.Arms, feel.ArmsDamp, feel.Body, feel.BodyDamp) = (32f, 0.45f, 22f, 0.6f);
            float t = Seg(m.Since, StopHold, StopHold + BounceTime);
            return Guard2.Between(at, back, 1f - (1f - t) * (1f - t));
        }
        (feel.Arms, feel.ArmsDamp) = (22f, 0.6f);
        return Guard2.Between(back, ready, Ease(Seg(m.Since, StopHold + BounceTime, Math.Max(follow, StopHold + BounceTime + 0.15f))));
    }

    /// <summary>
    /// Warding a blow off with the weapon (<see cref="Motion.Ward"/>): the weapon arm brought across before it, set
    /// back a little on its heels with its weapon's shoulder turned in behind the blade; the blow it stops
    /// (<see cref="Motion.Knock"/>) rocks it back. Where the hand goes exactly is found in <c>PlaceSkel</c>, from where
    /// the blades are to meet.
    /// </summary>
    private static void Warding(Skel sk, Rig rig, in Motion m, float wside, ref Pose j, ref Feel feel)
    {
        float w = m.Ward, size = rig.Size;
        // Near enough where the hand will be put, so the elbow starts from a sound place.
        var across = new ArmAt(-1.3f, 0.12f, -0.2f, 0.62f, -2.7f, -0.5f, 0.25f);
        SetArm(ref j.ArmB, ref j.SpreadB, ref j.SweepB, ref j.ReachB, ref j.ElbowB, ref j.AimB, ref j.BladeB, ref j.YawB, across, w);
        j.Parry = w;
        j.Twist -= wside * 0.16f * w;
        j.Lean -= 0.04f * w + 0.11f * m.Knock;
        j.Nod += 0.05f * w - 0.08f * m.Knock;
        j.Z -= (0.015f * w + 0.05f * m.Knock) * size;
        j.Y -= 0.012f * size * w;
        // The other hand out and low for balance, thrown wider as the blow lands.
        j.SpreadA += 0.18f * w + 0.2f * m.Knock;
        feel.Arms = Math.Max(feel.Arms, 30f);
        if (m.Knock > 0f) (feel.Body, feel.BodyDamp) = (24f, 0.6f);
    }
}
