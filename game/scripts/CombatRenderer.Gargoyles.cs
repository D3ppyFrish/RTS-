using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Gargoyles as a look (the core's MonsterSystem.Gargoyles.cs). While a statue cracks awake, grit trickles off it and a
/// thin dust rises, more as the stone gives. The moment it wakes its stone skin bursts: pale chips fly out all round, a
/// puff of dust, and an ember flash from its eyes. Turned to stone (at dawn, or a warden back on its tower), a grey puff
/// settles over it and a ring of dust spreads at its feet. A stoop that knocks its prey down throws up a ring of dust and
/// clods round the struck. Looks only: the rules' record of each moment is MonsterSystem.Changes.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color GargoyleGrit = new(0.66f, 0.65f, 0.62f, 1f);
    private static readonly Color GargoyleGritDark = new(0.42f, 0.43f, 0.42f, 1f);
    private static readonly Color GargoyleDust = new(0.7f, 0.68f, 0.63f, 1f);
    private static readonly Color GargoyleEmber = new(1f, 0.5f, 0.15f, 1f);
    private static readonly Color StoopDust = new(0.58f, 0.5f, 0.4f, 1f);
    private static readonly Color StoopClod = new(0.36f, 0.28f, 0.2f, 1f);

    private void DrawGargoyles()
    {
        var monsters = _sim.Monsters;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        float tps = Simulation.TicksPerSecond;
        // Cracking awake: grit trickling down its sides and a thin dust, more as the stone gives.
        if (_sim.Content.AnyStone)
            for (int i = 0; i < u.Count; i++)
            {
                if (u.Stone[i] == 0 || u.Crack[i] == 0 || u.Hp[i] <= 0) continue;
                if (!_fog.Sees(u.X[i].FloorToInt(), u.Z[i].FloorToInt())) continue;
                int total = _sim.Content.Units[u.Def[i]].Stone?.CrackTicks ?? 1;
                float f = Math.Clamp(1f - u.Crack[i] / (float)Math.Max(1, total), 0f, 1f);
                float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
                var p = new Vector3(x * bs, (u.Y[i] + 1.2f) * bs, z * bs);
                int n = N(2 + (int)(5 * f));
                for (int k = 0; k < n; k++)
                {
                    float t = (now / (0.5f * tps) + k / (float)n + u.Id[i] * 0.13f) % 1f;
                    float ang = k * 2.4f + u.Id[i];
                    var q = p + new Vector3(Mathf.Cos(ang) * 0.35f * bs, -t * 1.1f * bs, Mathf.Sin(ang) * 0.35f * bs);
                    float m = (0.05f + 0.04f * f) * bs;
                    _ready.Add(Vector3.Right * m, Vector3.Up * m, Vector3.Back * m, q, k % 2 == 0 ? GargoyleGrit : GargoyleGritDark);
                }
                Puff(p + Vector3.Up * (0.2f * bs), (0.5f + 0.6f * f) * bs, With(GargoyleDust, 0.25f + 0.35f * f), seed: u.Id[i] * 0.31f + now * 0.01f);
            }
        foreach (var c in monsters.Changes)
        {
            float age = (now - c.Tick) / tps;
            if (age < 0f || !_fog.Sees(c.X.FloorToInt(), c.Z.FloorToInt())) continue;
            var feet = new Vector3(c.X.ToFloat() * bs, (c.Y + 0.05f) * bs, c.Z.ToFloat() * bs);
            var fx = new Fx { Level = c.Y, Ground = GroundAt(feet.X, feet.Z, c.Y) };
            uint seed = Mix((uint)c.Tick * 2654435761u ^ (uint)c.Id * 40503u ^ (uint)c.Kind);
            switch (c.Kind)
            {
                case StoneChangeKind.Woke:
                {
                    if (age > 3f) break;
                    var chest = feet + Vector3.Up * (1.1f * bs);
                    _fade = Math.Clamp((3f - age) / 0.8f, 0f, 1f);
                    // The stone skin bursting off it, all round.
                    Chips(chest, Vector3.Forward, age, seed, N(16), 3.2f * bs, 0.12f * bs, in fx, GargoyleGrit, GargoyleGritDark, round: true);
                    if (age < 1.4f)
                    {
                        float g = age / 1.4f;
                        Puff(chest, (0.7f + 1.2f * g) * bs, With(GargoyleDust, 0.75f * (1 - g) * (1 - g)), seed: c.Id * 0.21f);
                        DustRing(feet, (0.5f + 1.6f * g) * bs, With(GargoyleDust, 0.55f * (1 - g)), band: 0.35f);
                    }
                    // The ember light waking in its eyes.
                    if (age < 0.9f) Lamp(chest + Vector3.Up * (0.6f * bs), GargoyleEmber, 2.6f * (1 - age / 0.9f), 3f * bs);
                    _fade = 1f;
                    break;
                }
                case StoneChangeKind.Petrified:
                {
                    if (age > 1.6f) break;
                    float g = age / 1.6f;
                    // The grey creeping over it and settling: a puff that sinks, and dust at its feet.
                    Puff(feet + Vector3.Up * ((1.3f - 0.6f * g) * bs), (0.9f - 0.3f * g) * bs, With(GargoyleDust, 0.6f * (1 - g)), seed: c.Id * 0.17f);
                    DustRing(feet, (0.4f + 1.1f * g) * bs, With(GargoyleDust, 0.5f * (1 - g)), band: 0.3f);
                    break;
                }
                case StoneChangeKind.Stoop:
                {
                    if (age > 2.5f) break;
                    _fade = Math.Clamp((2.5f - age) / 0.6f, 0f, 1f);
                    Chips(feet + Vector3.Up * (0.2f * bs), Vector3.Forward, age, seed, N(10), 2.4f * bs, 0.1f * bs, in fx, StoopClod, StoopDust, round: true);
                    if (age < 1f)
                    {
                        float g = age;
                        DustRing(feet, (0.6f + 1.8f * g) * bs, With(StoopDust, 0.7f * (1 - g)), band: 0.4f);
                        Puff(feet + Vector3.Up * (0.4f * bs), (0.6f + 0.8f * g) * bs, With(StoopDust, 0.5f * (1 - g)), seed: c.Id * 0.29f);
                    }
                    _fade = 1f;
                    break;
                }
            }
        }
    }
}
