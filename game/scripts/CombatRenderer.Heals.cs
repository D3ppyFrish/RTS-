using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a heal looks like: the light a healer has gathered at its staff (see <see cref="UnitRenderer.Tending"/>)
/// crosses to the one it heals in a soft arc, lesser lights winding round it, and where it lands a ring opens on
/// the ground under them, a glow passes over them and motes wind up round them and go out. One left whole again
/// gets a wink of gold over its head. All of it follows the healed as they walk. Nothing here is part of the
/// game state: it is drawn from the rules' notes of their heals (<see cref="CombatSystem.Heals"/>).
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color HealLight = new(0.5f, 1f, 0.6f), HealGold = new(1f, 0.92f, 0.58f);

    /// <summary>Ticks a heal's light takes to cross from the healer to the healed.</summary>
    private const float HealFlight = 5f;

    /// <summary>Heals drawn so far, and frames a healer was drawn with the light of its next gathering at its staff: for scripted tests.</summary>
    private long _heals, _gathered;
    private long _healsSeen = -1;

    /// <summary>Takes up the heals given since last frame.</summary>
    private void TakeHeals()
    {
        var heals = _sim.Combat.Heals;
        for (int k = 0; k < heals.Count; k++)
            if (heals[k].Tick > _healsSeen)
            {
                _fx.Add(MakeHeal(heals[k]));
                _heals++;
            }
        if (heals.Count > 0) _healsSeen = Math.Max(_healsSeen, heals[^1].Tick);
    }

    private Fx MakeHeal(in Healing h)
    {
        float bs = ChunkMesher.BlockSize;
        // From the head of the healer's staff, for one drawn with a staff; else from its hands.
        var from = new Vector3(h.FromX.ToFloat(), h.FromY + 1.25f, h.FromZ.ToFloat()) * bs;
        if (_units != null && _units.WeaponTip(h.Healer, out var tip)) from = tip;
        var to = new Vector3(h.ToX.ToFloat(), h.ToY + 1f, h.ToZ.ToFloat()) * bs;
        return new Fx
        {
            Born = h.Tick,
            Seed = Mix((uint)h.Tick * 2654435761u ^ (uint)h.Healer * 40503u ^ (uint)h.Target * 977u),
            Look = new Look(Missile.Heal, HealLight),
            From = from,
            To = to,
            Level = h.ToY,
            Ground = GroundAt(to.X, to.Z, h.ToY),
            Flight = HealFlight,
            Life = HealFlight + 30f,
            Arc = 0.25f * bs + 0.12f * from.DistanceTo(to),
            Whole = h.Whole,
            // For the fog (seen from either end) and to follow the healed by.
            Shot = new Shot(h.Tick, h.Healer, h.FromX, h.FromY, h.FromZ, h.ToX, h.ToY, h.ToZ, true, false, Target: h.Target),
        };
    }

    /// <summary>Where the one healed by <paramref name="fx"/> stands now as drawn (its feet; metres): where it was healed, if it is gone.</summary>
    private Vector3 HealedAt(in Fx fx)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        int i = fx.Shot.Target > 0 ? u.IndexOf(fx.Shot.Target) : -1;
        if (i < 0) return new Vector3(fx.To.X, fx.Ground, fx.To.Z);
        float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
        (x, z) = UnitRenderer.DrawnAt(_sim, i, x, z, _alpha);
        float y = SpellRenderer.Carried(x, z, u.Y[i], Mathf.Lerp(u.PrevY[i], u.Y[i], _alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z));
        return new Vector3(x, y, z) * bs;
    }

    /// <summary>The heal of <paramref name="fx"/>, <paramref name="a"/> ticks after it was given.</summary>
    private void DrawHeal(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        var feet = HealedAt(fx);
        var chest = feet + Vector3.Up * (1.05f * bs);
        float r0 = Rand(fx.Seed, 1), r1 = Rand(fx.Seed, 2);

        // The light on its way over: slow off the staff, quick into the one it is for, in an arc bowed up and to one side.
        var span = chest - fx.From;
        var side = Flat(span).Cross(Vector3.Up) * (r0 < 0.5f ? -1f : 1f);
        float curl = 0.1f * span.Length() * (0.5f + r1), arc = fx.Arc;
        var from = fx.From;
        Vector3 Path(float s)
        {
            s = Math.Clamp(s, 0f, 1f);
            float e = s * s * (1.6f - 0.6f * s), bow = 4f * e * (1f - e);
            return from + span * e + Vector3.Up * (arc * bow) + side * (curl * bow);
        }
        float gone = a / fx.Flight;
        if (gone < 1.5f)
        {
            // Its tail thins away behind it, and is drawn in after it once it has arrived.
            const int Tail = 7;
            const float Gap = 0.075f;
            for (int k = 0; k < N(Tail); k++)
            {
                float s = gone - k * Gap, f = 1f - k / (float)Tail;
                if (s < 0f || s - Gap > 1f) continue;
                var p = Path(s);
                Streak(Path(s - Gap), p, 0.09f * bs * f, With(tint, 0.75f * f), 0.6f, 0.25f);
                if (s <= 1f) Glow(p, (0.07f + 0.12f * f) * bs, With(k == 0 ? HealGold : tint, 0.85f * f), k == 0 ? 0.95f : 0.6f, 1.5f, k == 0 ? 0.3f : 0f);
            }
            if (gone <= 1f)
            {
                var head = Path(gone);
                Glint(head, 0.3f * bs, With(HealGold, 0.8f), _time * 3f + r0 * 6f);
                Lamp(head, tint, 0.7f, 2.5f * bs);
                // Two lesser lights winding round the path, a little behind.
                for (int k = 0; k < N(2); k++)
                {
                    float s = gone - 0.1f - 0.1f * k;
                    if (s < 0f) continue;
                    float turn = s * 11f + k * MathF.PI + r1 * 6f;
                    var q = Path(s) + (side * Mathf.Cos(turn) + Vector3.Up * Mathf.Sin(turn)) * (0.16f * bs);
                    Glow(q, 0.05f * bs, With(HealGold, 0.8f), 0.9f, 1.5f);
                }
            }
            // The staff it left: a last wink at its head.
            if (a < 3f) Glint(fx.From, 0.34f * bs * (1f - a / 3f), With(HealGold, 0.8f * (1f - a / 3f)), r0 * 6f);
        }

        float b = a - fx.Flight;
        if (b < 0f) return;
        float t = b / Simulation.TicksPerSecond;
        // Where it lands: a ring opening on the ground under them, and a second after it.
        for (int k = 0; k < 2; k++)
        {
            float rb = b - k * 4f, life = 15f - 2f * k;
            if (rb < 0f || rb >= life) continue;
            float open = Ease(Math.Min(1f, rb / life)), left = 1f - rb / life;
            Ring(feet + Vector3.Up * 0.03f, (0.3f + (0.95f - 0.2f * k) * open) * bs, With(tint, (0.8f - 0.25f * k) * left), 0.2f, 0.45f, 0.5f);
        }
        if (b < 18f) Pool(feet + Vector3.Up * 0.025f, 0.85f * bs, With(tint, 0.3f * Math.Min(1f, b / 2f) * (1f - b / 18f)), 0.1f, 1.5f, 0.4f);
        // A glow passing up over them.
        if (b < 16f)
        {
            float up = b / 16f, f = Math.Min(1f, b / 2.5f) * (1f - up);
            Glow(feet + Vector3.Up * ((0.6f + 1.1f * up) * bs), 0.7f * bs, With(tint, 0.4f * f), 0.15f, 1.7f, 0.35f);
            Lamp(chest, tint, 0.9f * f, 3f * bs);
        }
        // Motes winding up round them, each going out as it clears their head.
        int n = N(fx.Whole ? 10 : 7);
        for (int k = 0; k < n; k++)
        {
            float m0 = Rand(fx.Seed, 10 + k * 3), m1 = Rand(fx.Seed, 11 + k * 3), m2 = Rand(fx.Seed, 12 + k * 3);
            float own = 0.75f + 0.45f * m1, s = (t - 0.04f * k - 0.12f * m0) / own;
            if (s <= 0f || s >= 1f) continue;
            Vector3 At(float w)
            {
                float turn = (k + m0) * MathF.Tau / n + w * (3.2f + 1.5f * m2), far = (0.52f - 0.2f * w) * bs;
                return feet + new Vector3(Mathf.Cos(turn) * far, (0.15f + 2.0f * MathF.Pow(w, 0.85f)) * bs, Mathf.Sin(turn) * far);
            }
            float f = MathF.Sin(MathF.PI * MathF.Pow(s, 0.7f)), twinkle = 0.75f + 0.25f * Mathf.Sin(t * 19f + m2 * 12f);
            var c = k % 3 == 0 ? HealGold : tint;
            var p = At(s);
            Streak(At(Math.Max(0f, s - 0.07f)), p, 0.035f * bs, With(c, 0.55f * f), 0.7f);
            Glow(p, (0.045f + 0.03f * m1) * bs, With(c, 0.95f * f * twinkle), 0.9f, 1.5f);
        }
        // Whole again: a wink of gold over their head, and a few sparks of it let go.
        if (fx.Whole && b >= 3f && b < 15f)
        {
            float wb = b - 3f, f = Math.Min(1f, wb / 2f) * (1f - wb / 12f);
            var crown = feet + Vector3.Up * (2.15f * bs);
            Glint(crown, 0.6f * bs * (0.5f + 0.5f * f), With(HealGold, 0.9f * f), wb * 0.1f);
            Glow(crown, 0.28f * bs, With(HealGold, 0.5f * f), 0.7f, 1.6f, 0.3f);
            Shards(crown, wb / Simulation.TicksPerSecond, fx.Seed, N(6), 1.1f, 0.03f * bs, With(HealGold, 0.85f), 0.5f, 0.8f);
        }
    }
}
