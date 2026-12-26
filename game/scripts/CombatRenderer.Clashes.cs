using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// What is seen where a blow in close is stopped (see <c>UnitRenderer.Meetings.cs</c>): sparks where steel meets
/// steel, thrown off across the blow and falling as they fade, more of them where two swings meet each other; and
/// where either is wood, bone or hide a dull knock: a few pale ticks jumping out, a puff of dust and a few splinters. No blood: the blow did not
/// get through.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color Splinter = new(0.72f, 0.56f, 0.36f), SplinterDark = new(0.42f, 0.3f, 0.2f);

    /// <summary>Ticks the sparks of steel on steel fly, and the dust of a knock hangs.</summary>
    private const float ClashTicks = 7f, KnockTicks = 6f;

    private void DrawMeeting(in Fx fx, float age)
    {
        if (fx.Quiet || age < 0f) return;
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        var at = fx.MeetAt;
        var dir = Flat(fx.To - fx.From);
        var side = dir.Cross(Vector3.Up);
        bool clash = fx.Met == MeetKind.Clashed;
        if (!fx.Sparks)
        {
            // Wood on wood, or steel into wood: nothing to see but what is knocked off it.
            if (age < KnockTicks)
            {
                float f = 1f - age / KnockTicks;
                Puff(at + Vector3.Up * (0.015f * age * bs), (0.1f + 0.035f * age) * bs, With(DustTan, 0.4f * f), fx.Seed % 16);
            }
            if (age < 1.4f) Glint(at, 0.22f * bs, With(Blow, 0.45f * (1f - age / 1.4f)), fx.Seed % 6);
            if (age < 2.6f)
            {
                // The knock itself: a few pale ticks jumping out from the place, gone at once.
                float f = 1f - age / 2.6f, near = (0.07f + 0.05f * age) * bs, far = near + (clash ? 0.2f : 0.15f) * bs * (0.5f + 0.5f * f);
                for (int k = 0; k < 5; k++)
                {
                    float turn = (k + Rand(fx.Seed, k + 91) * 0.6f) * (Mathf.Tau / 5f);
                    var d = side * Mathf.Cos(turn) + Vector3.Up * Mathf.Sin(turn) - dir * 0.2f;
                    Streak(at + d * near, at + d * far, 0.03f * bs, With(Powder, 0.7f * f), 0.2f);
                }
            }
            Chips(at, -dir, t, fx.Seed, N(clash ? 4 : 3), 1.25f, 0.035f * bs, fx, Splinter, SplinterDark, round: clash, thin: 0.5f);
            return;
        }
        if (age >= ClashTicks) return;
        float big = clash ? 1.3f : 1f;
        if (age < 2.4f)
        {
            // The flash where they meet, lighting the two of them for a moment.
            float f = 1f - age / 2.4f;
            Glint(at, 0.7f * bs * big * (0.45f + 0.55f * f), With(Hot, f), fx.Seed % 6);
            Glow(at, 0.13f * bs * big, With(Colors.White, f), 1f, 1.2f);
            Lamp(at, Spark, 0.7f * big * f, 2.2f * bs);
        }
        // Thrown off across the blow, both ways and up, a few back along it; quick, then slowing and falling.
        float left = 1f - age / ClashTicks;
        int n = N(clash ? 12 : 8);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(fx.Seed, k * 3 + 61), r1 = Rand(fx.Seed, k * 3 + 62), r2 = Rand(fx.Seed, k * 3 + 63);
            var v = side * ((r1 - 0.5f) * 4.6f) + Vector3.Up * (0.3f + 2.4f * r2) + dir * ((r0 - 0.65f) * 1.8f);
            v *= big;
            Vector3 At(float s) => at + v * ((1f - Mathf.Exp(-2.6f * s)) / 2.6f) - Vector3.Up * (0.5f * Gravity * s * s);
            Streak(At(Math.Max(0f, t - 0.04f)), At(t), 0.05f * bs, With(Spark, left), 0.9f);
        }
    }
}
