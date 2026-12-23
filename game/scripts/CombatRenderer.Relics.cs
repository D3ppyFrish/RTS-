using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What hero relics' powers look like (the core's CombatSystem.Relics.cs): a quake throws a ring of dust and earth out
/// from where the felled foe lay, with the ground lit for a moment; a ward turning a blow aside flashes a pale blue
/// shield round its bearer; a war horn's charge sends gold rings rolling out from its bearer while it sounds; your own
/// units hidden by a grave-shroud stand in a thin grey mist.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color WardBlue = new(0.55f, 0.85f, 1f, 1f);
    private static readonly Color HornGold = new(1f, 0.82f, 0.35f, 1f);
    private static readonly Color ShroudGrey = new(0.62f, 0.66f, 0.72f, 1f);

    private void DrawRelicPowers()
    {
        var combat = _sim.Combat;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        foreach (var q in combat.Quakes)
        {
            float age = now - q.Tick;
            const float life = 14f;
            if (age < 0 || age > life || !_fog.Sees(q.X.FloorToInt(), q.Z.FloorToInt())) continue;
            float f = age / life;
            float r = q.Radius * bs;
            var p = new Vector3(q.X.ToFloat() * bs, (q.Y + 0.1f) * bs, q.Z.ToFloat() * bs);
            if (age < 5) Lamp(p + Vector3.Up * bs, WarnHot, 3f * (1 - age / 5f), r * 2.5f);
            Pool(p, r * 0.8f, With(Earth.Darkened(0.4f), 0.6f * (1 - f)), hot: 0f, falloff: 1.4f, body: 1f);
            Ring(p, r * (0.3f + 0.9f * f), With(WarnHot.Lerp(Earth, f), 0.9f * (1 - f)), band: 0.1f, hot: 0.8f * (1 - f), body: 0.4f);
            DustRing(p, r * (0.3f + 1.0f * f), With(Earth, 0.9f * (1 - f * f)), band: 0.45f);
            int n = N(10);
            for (int j = 0; j < n; j++)
            {
                float a = j * Mathf.Tau / n + q.Bearer * 0.41f;
                float d = r * (0.25f + 0.8f * f);
                var at = p + new Vector3(Mathf.Cos(a) * d, (0.15f + 0.9f * f) * bs, Mathf.Sin(a) * d);
                Puff(at, (0.4f + 0.7f * f) * bs, With(Earth, 0.8f * (1 - f * f)), seed: j * 0.17f);
            }
        }
        foreach (var w in combat.WardFlashes)
        {
            float age = now - w.Tick;
            const float life = 8f;
            int k = u.IndexOf(w.Bearer);
            if (age < 0 || age > life || k < 0 || !_fog.Shows(k)) continue;
            float f = age / life;
            var at = new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + 1.2f, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
            if (age < 3) Lamp(at, WardBlue, 1.8f * (1 - age / 3f), 4f * bs);
            Glow(at + _back * (0.6f * bs), (0.9f + 0.5f * f) * bs, With(WardBlue, 0.7f * (1 - f)), hot: 0.6f);
            Halo(at, (0.8f + 0.9f * f) * bs, With(WardBlue.Lerp(Colors.White, 0.5f * (1 - f)), 0.9f * (1 - f)), band: 0.14f);
        }
        foreach (int id in combat.Horning)
        {
            int k = u.IndexOf(id);
            if (k < 0 || !_fog.Shows(k)) continue;
            var feet = new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + 0.08f, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
            for (int wave = 0; wave < 2; wave++)
            {
                float f = ((now + wave * 10f) % 20f) / 20f;
                Ring(feet, (0.8f + 5f * f) * bs, With(HornGold, 0.7f * (1 - f)), band: 0.1f, hot: 0.5f * (1 - f), body: 0.5f);
            }
            Glow(feet + Vector3.Up * (2f * bs) + _back * (0.5f * bs), 0.5f * bs, With(HornGold, 0.6f), hot: 0.7f);
        }
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != PlayerControl.LocalPlayer || !combat.RelicVeiled(i)) continue;
            var feet = new Vector3(Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), u.Y[i] + 0.4f, Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha)) * bs;
            float drift = 0.5f + 0.5f * Mathf.Sin(now * 0.08f + u.Id[i]);
            Puff(feet, (0.9f + 0.2f * drift) * bs, With(ShroudGrey, 0.28f + 0.1f * drift), seed: u.Id[i] * 0.07f, falloff: 1.6f);
        }
    }
}
