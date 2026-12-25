using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a colossus looks like coming and going (the core's CombatSystem.Colossi.cs): its first step throws out a ring of
/// dust and shakes the ground round it, a ring at the reach that knocks foes off their feet; as it goes over, a shadow
/// grows along the strip it will land on; when it lands, dust bursts up along the whole length of it and a flash runs
/// down it. The fall itself is the corpse going over slowly (UnitRenderer.Topple).
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color ColossusDust = new(0.62f, 0.55f, 0.45f, 1f);

    private void DrawColossi()
    {
        var combat = _sim.Combat;
        var defs = _sim.Content.Units;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        foreach (var a in combat.Arrivals)
        {
            float age = now - a.Tick;
            if (age < 0 || age > LandingTicks || !_fog.Sees(a.X.FloorToInt(), a.Z.FloorToInt())) continue;
            float f = age / LandingTicks;
            float r = (defs[a.Def].Colossus?.ArriveRadius ?? 4) * bs;
            var p = new Vector3(a.X.ToFloat() * bs, (a.Y + 0.1f) * bs, a.Z.ToFloat() * bs);
            if (age < 5) Lamp(p + Vector3.Up * bs, WarnHot, 3f * (1 - age / 5f), r * 2.5f);
            Ring(p, r * (0.3f + 1.1f * f), With(WarnHot.Lerp(ColossusDust, f), 0.85f * (1 - f)), band: 0.1f, hot: 0.6f * (1 - f), body: 0.4f);
            DustRing(p, r * (0.4f + 1.2f * f), With(ColossusDust, 0.9f * (1 - f * f)), band: 0.45f);
            int n = N(18);
            for (int j = 0; j < n; j++)
            {
                float ang = j * Mathf.Tau / n + a.Id * 0.41f;
                float d = r * (0.35f + 0.9f * f);
                Puff(p + new Vector3(Mathf.Cos(ang) * d, (0.3f + 1.4f * f) * bs, Mathf.Sin(ang) * d), (0.6f + 1.1f * f) * bs, With(ColossusDust, 0.8f * (1 - f * f)), seed: j * 0.17f);
            }
        }
        foreach (var t in combat.Topplings)
        {
            var def = defs[t.Def].Colossus;
            if (def == null || !_fog.Sees(t.X.FloorToInt(), t.Z.FloorToInt())) continue;
            float dx = t.Dx.ToFloat(), dz = t.Dz.ToFloat();
            float len = def.FallLength, width = def.FallWidth.ToFloat();
            var foot = new Vector3(t.X.ToFloat() * bs, (t.Y + 0.08f) * bs, t.Z.ToFloat() * bs);
            float going = now - t.Tick, span = Math.Max(1f, t.Lands - t.Tick), age = now - t.Lands;
            if (age < 0)
            {
                // Going over: its shadow darkens and lengthens along the strip it will land on.
                float f = Math.Clamp(going / span, 0f, 1f);
                int steps = N(8);
                for (int k = 0; k < steps; k++)
                {
                    float s = (k + 0.5f) / steps * len * (0.3f + 0.7f * f);
                    Pool(foot + new Vector3(dx * s, 0, dz * s) * bs, width * bs, With(Colors.Black, 0.12f + 0.3f * f), hot: 0f, falloff: 1.3f, body: 1f);
                }
                continue;
            }
            if (age > LandingTicks * 2) continue;
            float g = age / (LandingTicks * 2);
            // Landed: a flash down its length, and dust bursting up all along it and rolling out.
            var mid = foot + new Vector3(dx, 0, dz) * (len * 0.5f * bs);
            if (age < 6) Lamp(mid + Vector3.Up * (1.5f * bs), WarnHot.Lerp(ColossusDust, 0.5f), 5f * (1 - age / 6f), len * 1.5f * bs);
            int m = N(Math.Max(6, (int)(len * 2)));
            for (int k = 0; k < m; k++)
            {
                float s = (k + 0.5f) / m * len;
                var q = foot + new Vector3(dx * s, 0, dz * s) * bs;
                Pool(q, width * 1.2f * bs, With(ColossusDust.Darkened(0.4f), 0.5f * (1 - g)), hot: 0f, falloff: 1.4f, body: 1f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float out_ = width * (0.6f + 1.6f * g);
                    var o = new Vector3(-dz * side * out_, (0.3f + 1.6f * g + (k % 3) * 0.2f), dx * side * out_) * bs;
                    Puff(q + o, (0.7f + 1.3f * g) * bs, With(ColossusDust, 0.85f * (1 - g * g)), seed: k * 0.23f + side);
                }
            }
            DustRing(mid, len * 0.5f * (0.8f + 0.5f * g) * bs, With(ColossusDust, 0.6f * (1 - g)), band: 0.25f);
        }
    }
}
