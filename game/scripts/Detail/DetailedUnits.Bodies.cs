using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game.Detail;

/// <summary>
/// How much ground a model's body covers, so that units are drawn standing beside one another and not inside one
/// another (see <c>UnitRenderer.Elbow.cs</c>). Taken from the bones of each model: nothing is to be set for a new one.
/// </summary>
public partial class DetailedUnits
{
    /// <summary>
    /// The ground a body covers: everything within <see cref="Half"/> of a line along it, which goes from
    /// <see cref="Rear"/> to <see cref="Front"/> ahead of its middle (metres; both 0 for a person, who is as deep as wide).
    /// </summary>
    public readonly record struct Bulk(float Front, float Rear, float Half)
    {
        /// <summary>How far from its middle the farthest of it is.</summary>
        public float Most => Math.Max(Math.Abs(Front), Math.Abs(Rear)) + Half;
    }

    /// <summary>A man's, for a model that is not on bones.</summary>
    private static readonly Bulk Man = new(0f, 0f, 0.19f);

    private readonly Dictionary<string, Bulk> _bodies = new();

    /// <summary>The ground <paramref name="model"/> covers as it stands.</summary>
    public Bulk BodyOf(string model)
    {
        if (!_bodies.TryGetValue(model, out var body)) _bodies[model] = body = Measured(RigOf(model));
        return body;
    }

    private static Bulk Measured(Rig? rig)
    {
        switch (rig)
        {
            case { Skel: { } sk }:
            {
                // Across the shoulders, and no less than it is deep; on a wyvern's wings or a fish's tail, as long as it is.
                float wide = Math.Max(sk.HasArm[0] ? Math.Abs(sk.Arm[0].Root.X) : 0f, sk.HasArm[1] ? Math.Abs(sk.Arm[1].Root.X) : 0f) + 0.04f * sk.Height;
                float half = Math.Clamp(Math.Max(wide, (sk.FrontZ - sk.RearZ) / 2f), 0.17f * sk.Height, 0.3f * sk.Height);
                return rig.Fours ? new Bulk(0.25f * sk.Height, -0.35f * sk.Height, half) : new Bulk(0f, 0f, half);
            }
            case { Beast: { } b }:
            {
                // Its trunk, and its neck as far as the throat: a head hangs over what is before it. A two-legged one's tail is clear of the ground.
                float half = Math.Clamp(b.Flank, 0.2f * b.Spine, 0.6f * b.Spine + 0.1f);
                // A rider's knees, shield and elbows stick out past its mount's flanks.
                if (b.Rider >= 0) half += 0.06f;
                float chest = Math.Max(b.Waist.Z, (b.Leg[0].Root.Z + b.Leg[1].Root.Z) / 2f), rump = (b.Leg[2].Root.Z + b.Leg[3].Root.Z) / 2f;
                float front = b.Upright ? chest : Math.Max(chest, Mix(chest, b.Nose.Z, 0.55f) - 0.5f * half);
                return new Bulk(front, Math.Min(rump, front), half);
            }
            case { Crawler: { } c }:
            {
                // Its legs reach out past others' feet: its body and half of that.
                float front = float.MinValue, rear = float.MaxValue;
                foreach (var leg in c.Leg) (front, rear) = (Math.Max(front, leg.Root.Z), Math.Min(rear, leg.Root.Z));
                float half = Mix(c.Flank, c.HalfWidth, 0.5f);
                return front < rear ? new Bulk(0f, 0f, half) : new Bulk(Math.Max(0f, front), Math.Min(0f, rear), half);
            }
            case { Serpent: { } s }:
                return new Bulk(0f, -0.6f * s.Lying, s.Flank);
            case { Hoverer: { } h }:
                return new Bulk(0.15f * h.Size, -0.25f * h.Size, 0.25f * h.Size);
            case { Machine: { } m }:
                return new Bulk(m.FrontAxle, m.BackAxle, Math.Max(0.2f, m.Track));
            default:
                return Man;
        }
    }
}
