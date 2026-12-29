using System;
using Godot;

namespace Rts.Game.Detail;

// The basilisk's stare (CombatSystem.Gaze.cs in the core), in its body: as it fixes on its prey it rears up on its
// forelegs, its neck lifted and its head level so its eyes look straight down the line, its forefeet planted wide and
// its tail lashing; while it stares it holds there, its head trembling with the effort. Those it stares at are drawn
// turning to stone by the shader (DetailShader.Stone) and held stiff as statues by Stiffen (DetailedUnits.Snares.cs).
public partial class DetailedUnits
{
    // The most beasts drawn in one frame rearing to stare.
    private static int _glaring, _glaringNow;

    /// <summary>For scripted tests: the most beasts drawn in one frame rearing up to stare.</summary>
    public string DescribeGlares() => $"glaring={_glaring}";

    /// <summary>A beast rearing to stare (<see cref="Motion.Glare"/>), and trembling as it holds it (<see cref="Motion.Stare"/>).</summary>
    private static void Glare(Beast b, in Motion m, float time, int id, ref BeastPose j)
    {
        float g = Ease(Math.Clamp(m.Glare, 0f, 1f)), held = Math.Clamp(m.Stare, 0f, 1f), leg = b.LegLength;
        if (g <= 0f) return;
        _glaring = Math.Max(_glaring, ++_glaringNow);
        float tremble = held * MathF.Sin(time * 41f + id * 1.3f);
        j.Pitch = Mix(j.Pitch, -0.24f, g);
        j.Y += 0.12f * leg * g;
        j.NeckPitch = Mix(j.NeckPitch, -0.5f, g);
        j.HeadPitch = Mix(j.HeadPitch, 0.28f + 0.03f * tremble, g);
        j.HeadYaw = Mix(j.HeadYaw, 0f, g);
        j.HeadRoll += 0.035f * tremble * g;
        j.TailPitch += 0.25f * g;
        j.TailYaw += 0.35f * MathF.Sin(time * 5.5f + id) * g * (1f - 0.6f * held);
        // Its forefeet planted out wide and a little ahead.
        var feet = System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref j.FootX0, 12);
        for (int k = 0; k < 2; k++)
        {
            feet[3 * k] += MathF.Sign(b.Square[k].X) * 0.18f * leg * g;
            feet[3 * k + 2] += 0.12f * leg * g;
        }
    }
}
