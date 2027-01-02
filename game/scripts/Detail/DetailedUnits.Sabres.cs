using System;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// The sabre of a rider whose model has an empty hand (the outriders; look only): worn in a scabbard at the hip on its
/// rein hand's side, drawn across its body as a fight or a charge begins, used as any rider's sword is
/// (<c>DetailedUnits.Saddle.cs</c>), and put back a while after the last of it. The sabre and its scabbard are two of
/// the tools of scripts/restyle/machines.py (<see cref="Tool.Sabre"/>, <see cref="Tool.Scabbard"/>).
/// </summary>
public partial class DetailedUnits
{
    /// <summary>Whether riders with nothing in their hands wear a sabre (<c>--sabres=off</c>).</summary>
    public static bool Sabres = true;

    /// <summary>How far a sabre reaches from the fist, and how tall the person it was made for stands (sculpt units).</summary>
    private const float SabreReach = 31f, PersonTall = 62f;

    /// <summary>The seconds it takes to draw it and to put it back, and how long after the fight that is.</summary>
    private const float DrawSeconds = 0.55f, SheatheSeconds = 1.1f, SabreKeep = 2.2f;

    /// <summary>How far through drawing it the blade leaves the scabbard.</summary>
    private const float InHand = 0.45f;

    /// <summary>The way the blade lies in its scabbard on the rider, and its edge: down and back from the hip, a little out from it.</summary>
    private static readonly Vector3 AtHip = new Vector3(0.16f, -0.62f, -0.77f).Normalized(), AtHipEdge = new(0f, -0.78f, 0.62f);

    /// <summary>The way the blade points and its edge faces in the fist, as the model stands, its forearms held out over its mount's neck.</summary>
    private static readonly Vector3 InFistWay = new(0f, 0.94f, 0.34f), InFistEdge = new(0f, -0.34f, 0.94f);

    /// <summary>A rider with an empty hand is given a sabre: where it hangs, and how it is reached.</summary>
    private static void WearSabre(Beast b)
    {
        b.Draws = true;
        float x = SideOf(b.WeaponSide);
        b.Hilt = b.Seat + new Vector3(-x * 0.16f, 0.09f, 0.11f) * b.RiderTall;
        ref var arm = ref b.Arm[b.WeaponSide];
        var to = b.Hilt - arm.Root;
        var way = to.Normalized();
        // The numbers that give that way (see Way), the blade lying as it is worn.
        float pitch = -MathF.Acos(Math.Clamp(-way.Y, -1f, 1f)), sweep = x * MathF.Atan2(way.X, way.Z);
        b.ToHilt = new ArmAt(pitch, 0f, sweep, Math.Min(0.99f, to.Length() / (arm.L1 + arm.L2)), MathF.Atan2(-AtHip.Z, -AtHip.Y));
    }

    /// <summary>The rider being drawn draws its sabre or puts it back, and holds it or does not.</summary>
    private void StepSabre(Beast b, Puppet puppet, in Motion m, bool fresh, bool again)
    {
        if (!again)
        {
            bool wants = m.Fight > 0.05f || m.Charge > 0.2f || m.Ward > 0f || m.Flourish > 0f;
            puppet.SabreIdle = wants ? 0f : fresh ? 99f : puppet.SabreIdle + _delta;
            bool keeps = puppet.SabreIdle < SabreKeep || m.Death != null && puppet.Sabre >= InHand;
            float was = puppet.Sabre;
            // At once when a blow is about to fall.
            float pace = m.Ward > 0f || m.Fight > 0.05f && m.Until > 0f && m.Until < 0.5f ? 8f : 1f / DrawSeconds;
            puppet.Sabre = !Sabres ? 0f : fresh ? (keeps ? 1f : 0f) : Mathf.MoveToward(was, keeps ? 1f : 0f, _delta * (keeps ? pace : 1f / SheatheSeconds));
            if (!fresh && was < InHand != puppet.Sabre < InHand)
            {
                if (puppet.Sabre >= InHand) _sabresDrawn++; else _sabresSheathed++;
            }
        }
        b.Drawn = puppet.Sabre;
        b.Holds = b.Drawn >= InHand;
        b.ItemAxis = InFistWay.Normalized();
        b.ItemReach = SabreReach * b.RiderTall / PersonTall;
    }

    /// <summary>Its hand goes across to the hilt, and comes away with the blade or without it.</summary>
    private static void ReachForSabre(Beast b, ref BeastPose j, ref Feel feel)
    {
        if (b.Drawn <= 0f || b.Drawn >= 1f) return;
        float at = b.Drawn < InHand ? Ease(Seg(b.Drawn, 0f, InHand * 0.75f)) : 1f - Ease(Seg(b.Drawn, InHand, 1f));
        float x = SideOf(b.WeaponSide);
        j.Weapon.Towards(b.ToHilt, at);
        j.RiderYaw -= 0.30f * x * at;
        j.RiderPitch += 0.06f * at;
        j.RiderHeadPitch += 0.10f * at;
        (feel.Hands, feel.HandsDamp) = (Math.Max(feel.Hands, 24f), Math.Max(feel.HandsDamp, 0.55f));
    }

    /// <summary>The fist and the body of the rider last placed, in the world: how each is turned, the fist's grip and the seat.</summary>
    private M3 _sabreFist, _sabreBody;
    private Vector3 _sabreGrip, _sabreSeat;

    /// <summary>Draws the scabbard of the rider just placed and its sabre, in its hand or in there.</summary>
    private void AddSabre(Beast b, Level bearer, Color team, bool again)
    {
        if (!Sabres || !bearer.Skinned || RigOf(ToolModel) is not { Machine: { Loads.Length: ToolCount } c } rig || (bearer.Near ? rig.Levels[0] : rig.Levels[1]) is not { Skinned: true } level) return;
        float size = b.RiderTall / (PersonTall * Sculpt.UnitSize), side = -SideOf(b.WeaponSide);
        var d = new Vector3(AtHip.X * side, AtHip.Y, AtHip.Z);
        var e = Across(AtHipEdge, d, Vector3.Up);
        var worn = _sabreBody.Times(M3.Cols(d.Cross(e), d, e));
        var hip = _sabreSeat + _sabreBody.Of(b.Hilt - b.Seat);
        Piece(level, c.Loads[(int)Tool.Scabbard - (int)Tool.Axe], hip, worn, size, team);
        int blade = c.Loads[(int)Tool.Sabre - (int)Tool.Axe];
        if (b.Holds)
        {
            var way = b.ItemAxis;
            var edge = Across(InFistEdge, way, Vector3.Right);
            Piece(level, blade, _sabreGrip, _sabreFist.Times(M3.Cols(way.Cross(edge), way, edge)), size, team);
        }
        else Piece(level, blade, hip, worn, size, team);
    }

    private long _sabresDrawn, _sabresSheathed;
}
