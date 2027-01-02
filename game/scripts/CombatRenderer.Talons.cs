using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Harpies' talons as a look (the core's CombatSystem.Talons.cs). The grab: a burst of storm-grey feathers off the harpy's
/// wings as they beat to lift, and a ring of dust kicked up where the soldier's feet leave the ground. Shot so it lets go: a
/// cloud of feathers bursting off it, drifting down slowly and swaying on the air. Dropped on purpose: a few feathers.
/// The landing: the ground thumped, a dust ring and clods thrown up, more the further it fell; into water, a ring of spray.
/// Looks only: the rules' record of each moment is CombatSystem.TalonMoments.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color Feather = new(0.42f, 0.46f, 0.53f, 1f);
    private static readonly Color FeatherDark = new(0.24f, 0.25f, 0.3f, 1f);
    private static readonly Color FeatherPale = new(0.78f, 0.79f, 0.8f, 1f);
    private static readonly Color FallDust = new(0.6f, 0.52f, 0.42f, 1f);
    private static readonly Color FallClod = new(0.35f, 0.27f, 0.19f, 1f);
    private static readonly Color TalonSpray = new(0.82f, 0.9f, 0.96f, 1f);

    /// <summary>Talon moments drawn in the last frame, for scripted checks.</summary>
    public int TalonEffects { get; private set; }

    private void DrawTalons()
    {
        var moments = _sim.Combat.TalonMoments;
        TalonEffects = 0;
        if (moments.Count == 0) return;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        float tps = Simulation.TicksPerSecond;
        foreach (var m in moments)
        {
            float age = (now - m.Tick) / tps;
            if (age < 0f || !_fog.Sees(m.X.FloorToInt(), m.Z.FloorToInt())) continue;
            var at = new Vector3(m.X.ToFloat() * bs, (m.Y + 0.05f) * bs, m.Z.ToFloat() * bs);
            var fx = new Fx { Level = m.Y, Ground = GroundAt(at.X, at.Z, m.Y) };
            uint seed = Mix((uint)m.Tick * 2654435761u ^ (uint)m.Prey * 40503u ^ (uint)m.Kind);
            TalonEffects++;
            switch (m.Kind)
            {
                case TalonMoment.Grab:
                {
                    if (age > 2.5f) break;
                    if (age < 0.8f)
                    {
                        float g = age / 0.8f;
                        DustRing(at, (0.5f + 1.5f * g) * bs, With(FallDust, 0.6f * (1 - g)), band: 0.4f);
                        Puff(at + Vector3.Up * (0.3f * bs), (0.5f + 0.7f * g) * bs, With(FallDust, 0.4f * (1 - g)), seed: m.Prey * 0.27f);
                    }
                    Feathers(at + Vector3.Up * (2.2f * bs), age, seed, N(8), 1.6f * bs);
                    break;
                }
                case TalonMoment.Shot:
                case TalonMoment.Drop:
                {
                    if (age > 3f) break;
                    // From the harpy, a little over where its prey hung.
                    var p = at + Vector3.Up * (CombatSystem.DangleLevels * bs + 0.6f * bs);
                    bool shot = m.Kind == TalonMoment.Shot;
                    Feathers(p, age, seed, N(shot ? 18 : 5), (shot ? 2.6f : 1.2f) * bs);
                    if (shot && age < 0.35f) Puff(p, (0.4f + 1.2f * age) * bs, With(FeatherPale, 0.5f * (1 - age / 0.35f)), seed: m.Prey * 0.19f);
                    break;
                }
                case TalonMoment.Landed:
                {
                    if (age > 2.5f) break;
                    float hard = Math.Clamp(m.Levels / 10f, 0.3f, 1.4f);
                    _fade = Math.Clamp((2.5f - age) / 0.6f, 0f, 1f);
                    Chips(at + Vector3.Up * (0.15f * bs), Vector3.Up, age, seed, N((int)(8 * hard) + 2), 2.6f * hard * bs, 0.09f * bs, in fx, FallClod, FallDust, round: true);
                    if (age < 1.1f)
                    {
                        float g = age / 1.1f;
                        DustRing(at, (0.6f + 2.2f * hard * g) * bs, With(FallDust, 0.75f * (1 - g)), band: 0.45f);
                        Puff(at + Vector3.Up * (0.35f * bs), (0.6f + 1.1f * hard * g) * bs, With(FallDust, 0.55f * (1 - g)), seed: m.Prey * 0.31f);
                    }
                    _fade = 1f;
                    break;
                }
                case TalonMoment.Splash:
                {
                    if (age > 1.6f) break;
                    float g = age / 1.6f;
                    DustRing(at, (0.4f + 2.4f * g) * bs, With(TalonSpray, 0.7f * (1 - g)), band: 0.25f);
                    _fade = Math.Clamp((1.6f - age) / 0.5f, 0f, 1f);
                    Chips(at + Vector3.Up * (0.1f * bs), Vector3.Up, age, seed, N(12), 3.2f * bs, 0.07f * bs, in fx, TalonSpray, FeatherPale, round: true);
                    _fade = 1f;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// <paramref name="n"/> feathers burst from <paramref name="p"/> (metres) <paramref name="age"/> seconds ago: thrown out
    /// fast, caught by the air at once, then drifting slowly down, rocking side to side and turning as they go.
    /// </summary>
    private void Feathers(Vector3 p, float age, uint seed, int n, float burst)
    {
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < n; k++)
        {
            uint h = Mix(seed + (uint)k * 7919u);
            float a = (h & 1023) / 1023f * MathF.Tau, up = ((h >> 10) & 255) / 255f, rate = 0.5f + ((h >> 18) & 63) / 63f;
            float out_ = burst * (1f - MathF.Exp(-age * 5f)) * (0.4f + 0.6f * rate);
            float sink = (0.35f + 0.3f * rate) * bs * Math.Max(0f, age - 0.15f);
            float rock = MathF.Sin(age * (3f + 2f * rate) + a) * 0.35f * bs;
            var q = p + new Vector3(MathF.Cos(a) * out_ + rock, (up - 0.3f) * out_ * 0.6f - sink, MathF.Sin(a) * out_);
            if (q.Y < GroundAt(q.X, q.Z, (int)(p.Y / bs)) + 0.02f * bs) q.Y = GroundAt(q.X, q.Z, (int)(p.Y / bs)) + 0.02f * bs;
            float spin = age * (2f + 3f * rate) + a, tilt = MathF.Sin(age * 4f + a) * 0.8f;
            var along = new Vector3(MathF.Cos(spin), 0.25f * tilt, MathF.Sin(spin)) * (0.13f * bs);
            var across = new Vector3(-MathF.Sin(spin), 0f, MathF.Cos(spin)) * (0.045f * bs);
            float fade = Math.Clamp((3f - age) / 1f, 0f, 1f);
            var c = k % 3 == 0 ? FeatherDark : k % 3 == 1 ? Feather : FeatherPale;
            _ready.Add(along, Vector3.Up * (0.008f * bs), across, q, With(c, fade));
        }
    }
}
