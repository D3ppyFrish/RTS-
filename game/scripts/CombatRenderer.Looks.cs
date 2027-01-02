using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The effects themselves (see <c>CombatRenderer.Effects.cs</c> for what they are made of): each kind of missile
/// in flight, what each does where it lands, a blow close up, blood, sparks off a shield, a spell's burst, a
/// boulder's crash, powder going up, a stone dropped through a murder hole, and the light a caster gathers.
/// Each is worked out from the effect's age alone, so nothing is kept from frame to frame.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>Where the missile of <paramref name="fx"/> is <paramref name="t"/> of its way along, and the way it is going.</summary>
    private static Vector3 Along(in Fx fx, float t, out Vector3 dir)
    {
        dir = fx.To - fx.From + new Vector3(0, 4 * fx.Arc * (1 - 2 * t), 0);
        return fx.From.Lerp(fx.To, t) + new Vector3(0, 4 * fx.Arc * t * (1 - t), 0);
    }

    /// <summary>The streak a missile leaves: from <paramref name="length"/> of its way back to where it is.</summary>
    private void Trail(in Fx fx, float t, float length, float width, Color c, float hot = 0.5f, float body = 0f)
    {
        var head = Along(fx, t, out _);
        Streak(Along(fx, Math.Max(0f, t - length), out _), head, width, c, hot, body);
    }

    private void DrawFx(in Fx fx, float age)
    {
        switch (fx.Look.Kind)
        {
            case Missile.Stone: DrawDropped(fx, age); return;
            case Missile.Blow: DrawBlow(fx, age); return;
            case Missile.Slam: DrawSlam(fx, age); return;
            case Missile.Boom: Explosion(fx, age, fx.Look.Size); return;
            case Missile.Work: DrawStroke(fx, age); return;
            case Missile.Tail: DrawTail(fx, age); return;
            case Missile.Raised: DrawRaised(fx, age); return;
            case Missile.Heal: DrawHeal(fx, age); return;
            case Missile.Terrain: DrawSpell(fx, age); return;
        }
        if (age < fx.Flight) DrawMissile(fx, age);
        else DrawImpact(fx, age - fx.Flight);
        // Let go: a flash at the staff, the smoke of the gun.
        if (age < 3f)
        {
            float bs = ChunkMesher.BlockSize, f = 1f - age / 3f;
            switch (fx.Look.Kind)
            {
                case Missile.Orb:
                case Missile.Leaf:
                case Missile.Shade:
                    Glow(fx.From, 0.55f * bs * fx.Look.Size * (0.6f + 0.4f * f), With(fx.Look.Tint, 0.5f * f), 0.9f, 1.8f, 1.6f);
                    Glint(fx.From, 0.9f * bs * fx.Look.Size * f, With(fx.Look.Tint.Lerp(Colors.White, 0.4f), 0.6f * f), fx.Seed % 7);
                    break;
                case Missile.Ball:
                {
                    // The gun going off: a tongue of fire out of its mouth.
                    var way = Flat(fx.To - fx.From);
                    Glow(fx.From + way * (0.5f * bs), 1.7f * bs * (0.5f + 0.5f * f), With(Hot, f), 1f, 1.5f);
                    Glow(fx.From + way * (1.3f * bs), 1.2f * bs * (0.4f + 0.6f * f), With(Ember, 0.9f * f), 0.5f, 1.6f, 0.8f);
                    Streak(fx.From, fx.From + way * ((1.5f + 2.5f * (1f - f)) * bs), 1.3f * bs, With(Ember, 0.8f * f), 0.9f, 0.6f);
                    Glint(fx.From + way * (0.4f * bs), 2.6f * bs * f, With(Hot, 0.8f * f), fx.Seed % 6);
                    Lamp(fx.From + way * bs, Ember, 5f * f, 9f * bs);
                    break;
                }
            }
        }
        if (fx.Look.Kind == Missile.Ball && age < 36f)
        {
            // Powder smoke rolling out of the gun and hanging over the bow.
            float bs = ChunkMesher.BlockSize, f = age / 36f;
            var way = Flat(fx.To - fx.From);
            for (int k = 0; k < N(9); k++)
            {
                float r = Rand(fx.Seed, 70 + k), r1 = Rand(fx.Seed, 80 + k);
                float far = (0.4f + 3.2f * r) * bs * Ease(Math.Min(1f, age / (8f + 10f * r)));
                Puff(fx.From + way * far + new Vector3(r1 - 0.5f, 0, r - 0.5f) * (0.9f * bs) + Vector3.Up * ((0.1f + 1.3f * f * (0.4f + r1)) * bs),
                    (0.6f + 1.1f * Ease(f)) * bs * (0.7f + 0.6f * r1), With(Powder.Lerp(Soot, 0.1f + 0.35f * r), 0.85f * (1f - f) * Math.Min(1f, age / 1.5f)), r);
            }
        }
    }

    private void DrawMissile(in Fx fx, float age)
    {
        float bs = ChunkMesher.BlockSize, t = age / fx.Flight, size = fx.Look.Size;
        var p = Along(fx, t, out var dir);
        var d = dir.LengthSquared() > 1e-8f ? dir.Normalized() : Vector3.Forward;
        var tint = fx.Look.Tint;
        uint seed = fx.Seed;
        switch (fx.Look.Kind)
        {
            case Missile.Arrow:
                Shafted(p, d, 1.3f, 0.07f, Shaft, Steel, Arrow);
                Trail(fx, t, 0.32f, 0.11f * bs, With(Colors.White, 0.2f), 0.2f);
                break;
            case Missile.Bolt:
                Shafted(p, d, 0.85f, 0.09f, BoltWood, Steel, Arrow);
                Trail(fx, t, 0.4f, 0.12f * bs, With(Colors.White, 0.26f), 0.3f);
                break;
            case Missile.Dart:
                Shafted(p, d, 0.55f, 0.05f, Arrow, AcidGreen, new Color(0, 0, 0, 0));
                Trail(fx, t, 0.3f, 0.09f * bs, With(Acid, 0.22f), 0.2f);
                break;
            case Missile.Harpoon:
                Shafted(p, d, 1.9f, 0.08f, Shaft, Steel, new Color(0, 0, 0, 0));
                Trail(fx, t, 0.35f, 0.14f * bs, With(Frost, 0.26f), 0.3f);
                break;
            case Missile.Star:
            {
                // Spinning flat, its points catching the light.
                float turn = age * 2.6f + seed % 6;
                var ax = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
                var az = new Vector3(-ax.Z, 0, ax.X);
                _shots.Add(ax * (0.5f * bs), Vector3.Up * (0.05f * bs), az * (0.13f * bs), p, Steel);
                _shots.Add(az * (0.5f * bs), Vector3.Up * (0.05f * bs), ax * (0.13f * bs), p, Steel);
                Trail(fx, t, 0.35f, 0.16f * bs, With(Colors.White, 0.3f), 0.5f);
                Glint(p, 0.3f * bs, With(Colors.White, 0.35f + 0.3f * Mathf.Sin(age * 5f)), turn);
                break;
            }
            case Missile.Pebble:
                Tumble(p, 0.2f * bs, Rock, age * 1.7f, seed);
                Trail(fx, t, 0.25f, 0.1f * bs, With(DustTan, 0.18f), 0f);
                break;
            case Missile.Silk:
                Tumble(p, 0.3f * bs, Silk, age * 1.1f, seed);
                Trail(fx, t, 0.5f, 0.12f * bs, With(Silk, 0.35f), 0.2f);
                break;
            case Missile.Glob:
            {
                Tumble(p, 0.24f * bs, AcidGreen, age * 1.3f, seed);
                Glow(p, 0.42f * bs, With(Acid, 0.55f), 0.2f, 2f, 0.7f);
                Trail(fx, t, 0.4f, 0.2f * bs, With(Acid, 0.45f), 0.1f, 0.8f);
                // Drips falling behind it.
                for (int k = 0; k < 3; k++)
                {
                    float back = t - 0.12f * (k + 1) - 0.05f * Rand(seed, k);
                    if (back <= 0f) continue;
                    float fell = (t - back) * fx.Flight / Simulation.TicksPerSecond;
                    var q = Along(fx, back, out _) - Vector3.Up * (0.5f * Gravity * fell * fell);
                    Cube(q, 0.09f * bs, AcidGreen);
                }
                break;
            }
            case Missile.Spark:
            {
                // A point of light that wavers as it comes.
                var side = d.Cross(Vector3.Up);
                var q = p + (side * Mathf.Sin(age * 2.4f + seed % 5) + Vector3.Up * Mathf.Cos(age * 3.1f + seed % 3)) * (0.14f * bs * (1f - t));
                Glint(q, 0.55f * bs, With(tint, 0.95f), age * 0.9f);
                Glow(q, 0.32f * bs, With(tint, 0.9f), 1f, 1.5f, 0.7f);
                Streak(Along(fx, Math.Max(0f, t - 0.45f), out _), q, 0.18f * bs, With(tint, 0.6f), 0.5f, 0.7f);
                Lamp(q, tint, 0.7f, 3f * bs);
                break;
            }
            case Missile.Flame:
            {
                Shafted(p, d, 1.3f, 0.07f, Shaft, Iron, Arrow);
                var tip = p + d * (0.6f * bs);
                float flick = 0.85f + 0.15f * Mathf.Sin(age * 9f + seed % 4);
                Glow(tip, 0.42f * bs * flick, With(Ember, 0.95f), 0.8f, 2f, 0.8f);
                Trail(fx, t, 0.5f, 0.26f * bs, With(Ember, 0.6f), 0.3f, 0.8f);
                Lamp(tip, Ember, 0.8f, 3f * bs);
                break;
            }
            case Missile.Leaf:
            {
                Glow(p, 0.62f * bs, With(tint, 0.45f), 0f, 2.2f, 0.8f);
                Trail(fx, t, 0.5f, 0.26f * bs, With(tint, 0.65f), 0.4f, 0.8f);
                Glow(p, 0.28f * bs, With(tint, 1f), 0.9f, 1.4f, 0.9f);
                // Leaves turning round it as it goes.
                var side = d.Cross(Vector3.Up).Normalized();
                var over = side.Cross(d);
                for (int k = 0; k < 3; k++)
                {
                    float turn = age * 1.9f + k * MathF.Tau / 3f;
                    var q = Along(fx, Math.Max(0f, t - 0.08f * (k + 1)), out _) + (side * Mathf.Cos(turn) + over * Mathf.Sin(turn)) * (0.2f * bs);
                    Tumble(q, 0.09f * bs, tint == Leaf ? LeafGreen : tint, turn * 2f, seed + (uint)k);
                }
                Lamp(p, tint, 0.7f, 3f * bs);
                break;
            }
            case Missile.Shade:
            {
                // A knot of dark with a violet edge.
                Puff(p, 0.34f * bs, With(Night, 0.95f), seed % 16, 0.8f);
                Halo(p, 0.46f * bs, With(tint, 0.75f), 0.45f, 0.3f);
                Glow(p, 0.8f * bs, With(tint, 0.3f), 0f, 2.2f, 0.9f);
                Trail(fx, t, 0.55f, 0.3f * bs, With(tint, 0.5f), 0.1f, 0.9f);
                for (int k = 0; k < 3; k++)
                {
                    float back = t - 0.13f * (k + 1);
                    if (back <= 0f) continue;
                    Puff(Along(fx, back, out _), (0.26f - 0.05f * k) * bs, With(Night, 0.6f - 0.15f * k), k, 1f);
                }
                break;
            }
            case Missile.Orb:
            {
                float pulse = 0.9f + 0.1f * Mathf.Sin(age * 4.2f + seed % 5);
                // The orb: white hot in the middle, its own colour round it, and the air lit about it.
                Glow(p, 0.85f * bs * size, With(tint, 0.3f), 0f, 1.8f, 2f);
                Trail(fx, t, 0.6f, 0.42f * bs * size, With(tint, 0.4f), 0.4f, 1.9f);
                Glow(p, 0.38f * bs * size * pulse, With(tint, 0.6f), 1f, 1.2f, 1.6f);
                Glint(p, 0.7f * bs * size * pulse, With(tint.Lerp(Colors.White, 0.4f), 0.45f), age * 0.7f);
                // What it sheds as it goes.
                for (int k = 0; k < N(6); k++)
                {
                    float at = (k + Rand(seed, 20 + k)) / 6f;
                    if (at >= t) continue;
                    float since = (t - at) * fx.Flight / Simulation.TicksPerSecond;
                    var q = Along(fx, at, out _) + new Vector3(Rand(seed, 30 + k) - 0.5f, Rand(seed, 40 + k) - 0.6f, Rand(seed, 50 + k) - 0.5f) * (since * 1.6f);
                    Glow(q, 0.07f * bs * size, With(tint, 1f - since * 2.2f), 0.9f, 1.5f);
                }
                if (fx.Look.Stuff == Stuff.Fire)
                    for (int k = 0; k < 2; k++)
                    {
                        float back = t - 0.18f * (k + 1);
                        if (back > 0f) Puff(Along(fx, back, out _) + Vector3.Up * (0.1f * bs * (k + 1)), (0.2f + 0.06f * k) * bs, With(Soot, 0.28f - 0.08f * k), k);
                    }
                Lamp(p, tint, 1.6f * size, 4.5f * bs);
                break;
            }
            case Missile.Boulder:
            {
                float turn = age * 0.9f + seed % 4;
                Tumble(p, 0.62f * bs * size, Rock, turn, seed);
                Tumble(p + new Vector3(0.12f, 0.1f, -0.08f) * (bs * size), 0.42f * bs * size, RockDark, turn * 1.3f, seed + 5);
                StreakOn(_puffs, Along(fx, Math.Max(0f, t - 0.3f), out _), p, 0.6f * bs * size, With(DustTan, 0.45f), 0f);
                break;
            }
            case Missile.Ball:
            {
                // Iron still hot from the gun, a streak of its smoke behind it.
                StreakOn(_puffs, Along(fx, Math.Max(0f, t - 0.5f), out _), p, 0.9f * bs, With(Soot, 0.8f), 0f);
                Trail(fx, t, 0.22f, 0.5f * bs, With(Ember, 0.6f), 0.5f, 0.6f);
                Tumble(p, 0.44f * bs, Iron, age * 1.4f, seed);
                Glow(p, 0.5f * bs, With(Ember, 0.55f), 0.4f, 1.8f, 0.8f);
                break;
            }
        }
    }

    private void DrawImpact(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var s = fx.Shot;
        var tint = fx.Look.Tint;
        var c = fx.To;
        var way = Flat(fx.To - fx.From);
        switch (fx.Look.Kind)
        {
            case Missile.Arrow:
            case Missile.Bolt:
            case Missile.Dart:
            case Missile.Harpoon:
                if (s.Blocked) Sparks(fx.From, fx.To, a, fx.Seed);
                else if (fx.Hit)
                {
                    Bleed(fx, a, fx.Look.Kind == Missile.Harpoon ? 1.1f : 0.65f);
                    if (fx.Look.Kind == Missile.Dart && a < 8f) Puff(c + Vector3.Up * (0.02f * a), (0.18f + 0.03f * a) * bs, With(AcidGreen, 0.5f * (1f - a / 8f)), 1f);
                }
                else if (s.Target == 0) Stuck(fx, a);
                break;
            case Missile.Star:
                if (s.Blocked) Sparks(fx.From, fx.To, a, fx.Seed);
                else if (fx.Hit) Bleed(fx, a, 0.6f);
                else if (a < 2.5f) Glint(c, 0.4f * bs * (1f - a / 2.5f), With(Colors.White, 1f - a / 2.5f), fx.Seed % 5);
                break;
            case Missile.Pebble:
                if (s.Blocked) Sparks(fx.From, fx.To, a, fx.Seed);
                else if (fx.Hit) Bleed(fx, a, 0.5f);
                if (a < 5f) Puff(c, (0.16f + 0.05f * a) * bs, With(DustTan, 0.5f * (1f - a / 5f)), 2f);
                break;
            case Missile.Glob:
            {
                var g = new Vector3(c.X, fx.Ground + Lift, c.Z);
                if (a < 3f) Glow(c, 0.7f * bs * (0.6f + 0.4f * a / 3f), With(Acid, 0.85f * (1f - a / 3f)), 0.4f, 2f, 0.8f);
                Droplets(c, way, t, fx.Seed, N(7), 1.5f, 0.075f * bs, fx, AcidGreen, AcidGreen.Darkened(0.25f));
                // What it lands on fizzes.
                Pool(g, 0.75f * bs, With(Acid, 0.42f * _fade * (0.8f + 0.2f * Mathf.Sin(a * 3f))));
                for (int k = 0; k < N(3); k++)
                {
                    float r = Rand(fx.Seed, 80 + k), up = Mathf.PosMod(a * 0.07f + r, 1f);
                    Puff(g + new Vector3((r - 0.5f) * 0.8f * bs, up * 0.9f * bs, (Rand(fx.Seed, 85 + k) - 0.5f) * 0.8f * bs), (0.1f + 0.1f * up) * bs,
                        With(new Color(0.8f, 1f, 0.7f), 0.3f * (1f - up) * _fade), r);
                }
                break;
            }
            case Missile.Spark:
                if (a < 3f)
                {
                    float f = 1f - a / 3f;
                    Glint(c, 0.95f * bs * (0.5f + 0.5f * f), With(tint, f), fx.Seed % 5);
                    Glow(c, 0.45f * bs, With(tint, f), 1f, 1.5f);
                    Lamp(c, tint, 1.8f * f, 4f * bs);
                }
                Shards(c, t, fx.Seed, N(7), 3.2f, 0.07f * bs, With(tint, 0.95f), 0.32f, 2f, false);
                break;
            case Missile.Flame:
            {
                if (a < 4f)
                {
                    float f = 1f - a / 4f;
                    Glow(c, 0.8f * bs * (0.6f + 0.4f * (1f - f)), With(Ember, f), 0.8f, 2f, 0.8f);
                    Lamp(c, Ember, 2f * f, 4f * bs);
                }
                Motes(c, t, fx.Seed, N(5), 0.25f * bs, 0.06f * bs, With(Ember, 0.95f), 0.7f, 1.1f);
                if (a is > 2f and < 16f) Puff(c + Vector3.Up * (0.06f * (a - 2f)), (0.2f + 0.03f * a) * bs, With(Soot, 0.4f * (1f - (a - 2f) / 14f)), 3f);
                if (s.Blocked) Sparks(fx.From, fx.To, a, fx.Seed);
                else if (fx.Hit) Bleed(fx, a, 0.5f);
                else if (s.Target == 0)
                {
                    Stuck(fx, a);
                    // Still burning where it stuck.
                    Glow(c + Vector3.Up * (0.25f * bs), 0.3f * bs * (0.8f + 0.2f * Mathf.Sin(a * 2.3f)) * _fade, With(Ember, 0.8f), 0.8f);
                }
                break;
            }
            case Missile.Leaf:
            {
                if (a < 3.5f)
                {
                    float f = 1f - a / 3.5f;
                    Glow(c, 0.8f * bs * (0.5f + 0.5f * (1f - f)), With(tint, 0.9f * f), 0.7f, 2f, 0.7f);
                    Lamp(c, tint, 1.6f * f, 4f * bs);
                }
                if (a < 6f) Halo(c, (0.3f + 0.75f * Ease(a / 6f)) * bs, With(tint, 0.7f * (1f - a / 6f)), 0.22f);
                // Leaves let go, fluttering down.
                for (int k = 0; k < N(6); k++)
                {
                    float r0 = Rand(fx.Seed, 60 + k), r1 = Rand(fx.Seed, 66 + k);
                    float turn = (k + r0) * MathF.Tau / 6f, out_ = (0.25f + 0.55f * r1) * bs * Ease(Math.Min(1f, t * 4f));
                    var q = c + new Vector3(Mathf.Cos(turn) * out_, 0.3f * bs * Math.Min(1f, t * 5f) - 0.45f * t, Mathf.Sin(turn) * out_)
                        + new Vector3(Mathf.Sin(t * 7f + r0 * 6f), 0, Mathf.Cos(t * 6f + r1 * 6f)) * (0.06f * bs);
                    if (q.Y < fx.Ground) q.Y = fx.Ground;
                    Tumble(q, 0.09f * bs * _fade, tint == Leaf ? LeafGreen : tint, t * 7f + r0 * 5f, fx.Seed + (uint)k);
                }
                break;
            }
            case Missile.Shade:
            {
                // The dark draws in on its mark, then bursts.
                if (a < 4f) Halo(c, (1.25f - 1.0f * Ease(a / 4f)) * bs, With(tint, 0.3f + 0.6f * a / 4f), 0.3f, 0.2f);
                if (a is >= 3f and < 7f)
                {
                    float f = 1f - (a - 3f) / 4f;
                    Glow(c, 0.7f * bs, With(tint, 0.9f * f), 0.4f, 2f, 0.8f);
                    Lamp(c, tint, 1.5f * f, 4f * bs);
                }
                for (int k = 0; k < N(5); k++)
                {
                    float r0 = Rand(fx.Seed, 60 + k), r1 = Rand(fx.Seed, 66 + k);
                    float turn = (k + r0) * MathF.Tau / 5f, out_ = (0.15f + 0.65f * Ease(Math.Min(1f, a / 10f))) * bs * (0.5f + r1);
                    Puff(c + new Vector3(Mathf.Cos(turn) * out_, (r1 - 0.3f) * 0.5f * bs + 0.02f * a, Mathf.Sin(turn) * out_), (0.3f + 0.02f * a) * bs * (0.7f + 0.5f * r0),
                        With(Night, 0.75f * _fade), r0);
                }
                Shards(c, t, fx.Seed, N(6), 2.4f, 0.06f * bs, With(tint, 0.9f), 0.35f, 0f, false);
                break;
            }
            case Missile.Orb:
                Burst(fx, a);
                break;
            case Missile.Boulder:
                Crash(fx, a, true);
                if (fx.Hit) Bleed(fx, a, 1.4f);
                break;
            case Missile.Ball:
                Explosion(fx, a, 0.9f);
                if (fx.Hit) Bleed(fx, a, 1.4f);
                break;
            case Missile.Silk:
            {
                // The web flung open over its mark.
                float open = Ease(Math.Min(1f, a / 3f));
                if (a < 4f) Puff(c, (0.3f + 0.1f * a) * bs, With(Silk, 0.5f * (1f - a / 4f)), 4f);
                for (int k = 0; k < N(8); k++)
                {
                    float r0 = Rand(fx.Seed, 60 + k), r1 = Rand(fx.Seed, 70 + k);
                    float turn = (k + 0.5f * r0) * MathF.Tau / 8f;
                    var d = (new Vector3(Mathf.Cos(turn), r1 * 1.2f - 0.6f, Mathf.Sin(turn))).Normalized();
                    float len = (0.5f + 0.5f * r0) * bs * open * _fade;
                    Stick(c + d * (len * 0.5f), d, len, 0.035f * bs, Silk);
                }
                break;
            }
        }
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    /// <summary>A blow close up: the knock of it, and what it lets out of the struck.</summary>
    private void DrawBlow(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var s = fx.Shot;
        var way = Flat(fx.To - fx.From);
        if (fx.Met != MeetKind.Through)
        {
            DrawMeeting(fx, a);
            return;
        }
        if (s.Blocked)
        {
            Sparks(fx.From, fx.To, a, fx.Seed);
            return;
        }
        var at = fx.To - way * (0.3f * bs);
        if (fx.Hit)
        {
            float hard = Math.Clamp(0.75f + s.Damage / 28f, 0.75f, 1.5f) * (fx.Kill ? 1.3f : 1f);
            if (a < 2.4f)
            {
                float f = 1f - a / 2.4f;
                Glint(at, 0.5f * bs * hard * (0.55f + 0.45f * f), With(Blow, 0.9f * f), fx.Seed % 6);
                Glow(at, 0.24f * bs * hard, With(Blow, 0.7f * f), 0.9f, 1.6f);
            }
            Bleed(fx, a, 1f);
        }
        else if (s.Target == 0)
        {
            // On a wall: dust and chips knocked off it.
            if (a < 6f) Puff(at + Vector3.Up * (0.02f * a), (0.2f + 0.05f * a) * bs, With(DustTan, 0.45f * (1f - a / 6f)), fx.Seed % 16);
            if (a < 1.6f) Glint(at, 0.3f * bs, With(Blow, 0.6f * (1f - a / 1.6f)), fx.Seed % 6);
            Chips(at, -way, t, fx.Seed, N(3), 1.5f, 0.07f * bs, fx, DustTan, RockDark);
        }
    }

    /// <summary>What a hit lets out of the unit it wounds: blood thrown on the way the blow went, or chips off a thing that does not bleed.</summary>
    private void Bleed(in Fx fx, float a, float amount)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var way = Flat(fx.To - fx.From);
        if (!fx.Bleeds)
        {
            Chips(fx.To, way, t, fx.Seed, N(4), 1.7f, 0.07f * bs, fx, Rock, RockDark);
            if (a < 5f) Puff(fx.To, (0.18f + 0.05f * a) * bs, With(DustTan, 0.45f * (1f - a / 5f)), fx.Seed % 16);
            return;
        }
        float much = amount * (fx.Kill ? 1.9f : 1f) * Math.Clamp(0.55f + fx.Shot.Damage / 18f, 0.6f, 1.6f);
        Droplets(fx.To, way, t, fx.Seed, N((int)(8f * much + 0.5f)), 1.1f + 0.45f * much, 0.042f * bs, fx, BloodRed, BloodDark);
        // The spray of it in the air for a moment, carried on the way the blow went.
        if (a < 5f)
        {
            float f = 1f - a / 5f, wide = (0.16f + 0.055f * a) * bs * Mathf.Sqrt(much);
            Puff(fx.To + way * (0.06f * bs * a), wide, With(BloodRed, 0.7f * f), fx.Seed % 16);
            Puff(fx.To + way * (0.13f * bs * a) + Vector3.Up * (0.03f * bs * a), wide * 0.7f, With(BloodDark, 0.6f * f), fx.Seed % 16 + 3);
        }
    }

    /// <summary>An arrow that struck no one, standing in what it hit and quivering.</summary>
    private void Stuck(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize;
        Along(fx, 1f, out var dir);
        var d = dir.Normalized();
        var side = d.Cross(Vector3.Up);
        if (side.LengthSquared() > 1e-6f) d = (d + side.Normalized() * (0.16f * Mathf.Sin(a * 2.6f) * Mathf.Exp(-a * 0.45f))).Normalized();
        float keep = _fade;
        switch (fx.Look.Kind)
        {
            case Missile.Bolt: Shafted(fx.To - d * (0.3f * bs), d, 0.85f * keep, 0.09f, BoltWood, Steel, Arrow); break;
            case Missile.Dart: Shafted(fx.To - d * (0.2f * bs), d, 0.55f * keep, 0.05f, Arrow, AcidGreen, new Color(0, 0, 0, 0)); break;
            case Missile.Harpoon: Shafted(fx.To - d * (0.7f * bs), d, 1.9f * keep, 0.08f, Shaft, Steel, new Color(0, 0, 0, 0)); break;
            default: Shafted(fx.To - d * (0.45f * bs), d, 1.3f * keep, 0.07f, Shaft, fx.Look.Kind == Missile.Flame ? Iron : Steel, Arrow); break;
        }
        if (a < 4f) Puff(fx.To, (0.14f + 0.05f * a) * bs, With(DustTan, 0.5f * (1f - a / 4f)), fx.Seed % 16);
    }

    /// <summary>
    /// Sparks off the shield of the unit at <paramref name="to"/> struck from <paramref name="from"/>, <paramref name="age"/>
    /// ticks after the hit: a flash on the shield's face and sparks flying off it, falling as they fade.
    /// </summary>
    private void Sparks(Vector3 from, Vector3 to, float age, uint seed)
    {
        const float Lasts = 6f;
        if (age < 0 || age >= Lasts) return;
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        var dir = Flat(to - from);
        var side = dir.Cross(Vector3.Up);
        var face = to - dir * (0.4f * bs) + Vector3.Up * (0.15f * bs); // the shield's face, in front of the struck unit
        if (age < 2.6f)
        {
            float f = 1f - age / 2.6f;
            Glint(face, 0.85f * bs * (0.45f + 0.55f * f), With(Hot, f), seed % 6);
            Glow(face, 0.16f * bs, With(Colors.White, f), 1f, 1.2f);
            Lamp(face, Spark, 0.8f * f, 2.5f * bs);
        }
        float left = 1f - age / Lasts;
        for (int k = 0; k < N(8); k++)
        {
            float r0 = Rand(seed, k * 3 + 1), r1 = Rand(seed, k * 3 + 2), r2 = Rand(seed, k * 3 + 3);
            var v = -dir * (0.7f + 1.8f * r0) + side * ((r1 - 0.5f) * 3.6f) + Vector3.Up * (0.5f + 2.6f * r2);
            Vector3 At(float s) => face + v * s - Vector3.Up * (0.5f * Gravity * s * s);
            Streak(At(Math.Max(0f, t - 0.04f)), At(t), 0.06f * bs, With(Spark, left), 0.9f);
        }
    }

    /// <summary>A spell bursting over its mark.</summary>
    private void Burst(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond, size = fx.Look.Size;
        var tint = fx.Look.Tint;
        var c = fx.To;
        var g = new Vector3(c.X, fx.Ground + Lift, c.Z);
        float r = Math.Max(fx.Radius, 1.2f * bs);
        // The flash: white hot, gone in a moment.
        if (a < 3.5f)
        {
            float f = 1f - a / 3.5f;
            Glow(c, r * (0.8f + 0.5f * (1f - f)), With(tint, 0.5f * f), 0f, 1.5f, 1.7f);
            Glow(c, r * 0.4f, With(tint, f), 1f, 1.3f);
            Glint(c, r * 1.4f * (0.4f + 0.6f * f), With(tint.Lerp(Colors.White, 0.4f), 0.6f * f), fx.Seed % 6);
        }
        if (a < 6f) Lamp(c + Vector3.Up * (0.4f * bs), tint, 3.2f * size * (1f - a / 6f), r * 3.2f);
        // The shock of it running out over the ground as far as the blast reaches.
        if (a < 7f)
        {
            float f = a / 7f;
            Ring(g, r * (0.2f + 0.9f * Ease(f)), With(tint, 0.5f * (1f - f)), 0.36f - 0.2f * f, 0.12f, 1.9f);
        }
        // What is left glowing on the ground, and rising off it.
        Pool(g, r * 0.95f, With(tint, 0.3f * _fade * Math.Min(1f, a / 2f)), 0.1f, 1.6f, 1.6f);
        Shards(c, t, fx.Seed, N(11), 4.6f * size, 0.09f * bs, With(tint, 1f), 0.42f);
        Motes(g + Vector3.Up * (0.15f * bs), t, fx.Seed, N(8), r * 0.75f, 0.07f * bs, With(tint, 0.95f), 1.2f);
        switch (fx.Look.Stuff)
        {
            case Stuff.Fire:
                // Fire: it rolls up into smoke.
                for (int k = 0; k < N(4); k++)
                {
                    float r0 = Rand(fx.Seed, 100 + k), r1 = Rand(fx.Seed, 104 + k);
                    if (a < 9f)
                        Glow(c + new Vector3((r0 - 0.5f) * r, 0.05f * a * bs * (1f + r1), (r1 - 0.5f) * r), r * (0.55f - 0.035f * a) * (0.7f + 0.6f * r0),
                            With(Ember.Lerp(new Color(0.9f, 0.15f, 0.05f), a / 9f), 0.85f * (1f - a / 9f)), 0.5f * (1f - a / 9f), 1.6f, 0.85f);
                    if (a > 2f)
                        Puff(c + new Vector3((r0 - 0.5f) * r * 1.2f, (0.3f + 0.045f * a * (1f + r1)) * bs, (r1 - 0.5f) * r * 1.2f), r * (0.4f + 0.02f * a) * (0.7f + 0.5f * r1),
                            With(Soot, 0.34f * _fade * Math.Min(1f, (a - 2f) / 3f)), r0);
                }
                break;
            case Stuff.Water:
                Droplets(c, Flat(fx.To - fx.From), t, fx.Seed + 3, N(9), 2.3f, 0.07f * bs, fx, new Color(0.55f, 0.95f, 0.9f), new Color(0.2f, 0.6f, 0.55f));
                if (a < 8f) Puff(c, r * (0.5f + 0.06f * a), With(new Color(0.75f, 0.95f, 0.92f), 0.4f * (1f - a / 8f)), fx.Seed % 16);
                break;
            case Stuff.Gold:
                // Runes: hard bright chips of it.
                Chips(c, Vector3.Forward, t, fx.Seed + 3, N(7), 2.6f, 0.08f * bs, fx, new Color(1f, 0.85f, 0.4f), new Color(0.85f, 0.6f, 0.15f), true);
                if (a < 9f) Ring(g, r * (0.15f + 0.5f * Ease(a / 9f)), With(tint, 0.7f * (1f - a / 9f)), 0.12f, 0.8f);
                break;
            case Stuff.Charm:
                // Fey light: a scatter of little stars that hang a while.
                for (int k = 0; k < N(7); k++)
                {
                    float r0 = Rand(fx.Seed, 100 + k), r1 = Rand(fx.Seed, 108 + k), r2 = Rand(fx.Seed, 116 + k);
                    float turn = r0 * MathF.Tau, far = r * (0.3f + 0.8f * r1) * Ease(Math.Min(1f, a / 5f));
                    float twinkle = Math.Max(0f, Mathf.Sin(a * (0.9f + r2) + r0 * 20f));
                    Glint(c + new Vector3(Mathf.Cos(turn) * far, (r2 - 0.2f) * r * 0.8f + 0.015f * a, Mathf.Sin(turn) * far), 0.28f * bs * (0.6f + 0.6f * r2) * twinkle,
                        With(k % 2 == 0 ? tint : Hot, _fade), r0 * 3f + a * 0.2f);
                }
                break;
            case Stuff.Frost:
                // A second, wider ring behind the first, thin and cold.
                if (a is > 1.5f and < 10f)
                {
                    float f = (a - 1.5f) / 8.5f;
                    Ring(g, r * (0.2f + 1.15f * Ease(f)), With(Colors.White, 0.6f * (1f - f)), 0.1f, 1f);
                }
                break;
        }
        if (fx.Hit) Bleed(fx, a, 0.8f);
    }

    /// <summary>A heavy thing coming down: dust thrown out over the ground and up, and broken stone.</summary>
    private void Crash(in Fx fx, float a, bool breaks)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond, size = fx.Look.Size;
        var c = fx.To;
        var g = new Vector3(c.X, fx.Ground + Lift, c.Z);
        float r = Math.Max(fx.Radius, 1.2f * bs) * size;
        if (a < 9f)
        {
            float f = a / 9f;
            DustRing(g, r * (0.25f + 0.95f * Ease(f)), With(DustTan, 0.6f * (1f - f)), 0.42f - 0.2f * f);
        }
        if (a < 2f) Glow(g + Vector3.Up * (0.2f * bs), r * 0.6f, With(Hot, 0.35f * (1f - a / 2f)), 0.3f);
        for (int k = 0; k < N(9); k++)
        {
            float r0 = Rand(fx.Seed, 100 + k), r1 = Rand(fx.Seed, 110 + k);
            float turn = (k + r0) * MathF.Tau / 9f, far = r * (0.2f + 0.75f * Ease(Math.Min(1f, a / 12f))) * (0.6f + 0.6f * r1);
            float rise = (0.25f + 0.05f * a * (0.5f + r1)) * bs;
            Puff(g + new Vector3(Mathf.Cos(turn) * far, rise, Mathf.Sin(turn) * far), (0.36f + 0.03f * a) * bs * size * (0.7f + 0.6f * r0),
                With(DustTan.Lerp(RockDark, 0.25f * r1), 0.55f * _fade * Math.Min(1f, a + 0.3f)), r0);
        }
        Chips(g + Vector3.Up * (0.25f * bs), Vector3.Forward, t, fx.Seed, N(breaks ? 11 : 8), 3.4f * Mathf.Sqrt(size), 0.1f * bs, fx, Rock, RockDark, true);
        // The boulder itself, in three pieces.
        if (breaks) Chips(c, Vector3.Forward, t, fx.Seed + 9, 3, 1.8f, 0.24f * bs * size, fx, Rock, RockDark, true);
    }

    /// <summary>A blow that shakes the ground round it.</summary>
    private void DrawSlam(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize;
        if (fx.Shot.Blocked) Sparks(fx.From, fx.To, a, fx.Seed);
        else if (fx.Hit) Bleed(fx, a, 1.5f);
        if (fx.Look.Tint == Blight)
        {
            // Not stone: a sick light.
            var g = new Vector3(fx.To.X, fx.Ground + Lift, fx.To.Z);
            float r = Math.Max(fx.Radius, 1.2f * bs);
            if (a < 7f) Ring(g, r * (0.2f + 0.9f * Ease(a / 7f)), With(Blight, 0.85f * (1f - a / 7f)), 0.3f, 0.4f);
            Pool(g, r * 0.9f, With(Blight, 0.35f * _fade));
            for (int k = 0; k < N(5); k++)
            {
                float r0 = Rand(fx.Seed, 100 + k), r1 = Rand(fx.Seed, 110 + k);
                float turn = (k + r0) * MathF.Tau / 5f;
                Puff(g + new Vector3(Mathf.Cos(turn) * r * 0.6f * r1, (0.3f + 0.04f * a) * bs, Mathf.Sin(turn) * r * 0.6f * r1), (0.34f + 0.02f * a) * bs, With(Night, 0.6f * _fade), r0);
            }
            return;
        }
        Crash(fx, a, false);
    }

    /// <summary>Powder going up where <paramref name="fx"/> landed, <paramref name="a"/> ticks ago: the flash, the fire rolling up, the smoke it leaves, and what it throws.</summary>
    private void Explosion(in Fx fx, float a, float size)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var c = fx.To;
        uint seed = fx.Seed;
        var g = new Vector3(c.X, fx.Ground + Lift, c.Z);
        float r = 1.6f * bs * size;
        if (a < 3f)
        {
            float f = 1f - a / 3f;
            Glow(c, r * (1.1f + 0.5f * (1f - f)), With(Hot, f), 1f, 1.4f);
            Glint(c, r * 2.4f * f, With(Hot, 0.8f * f), seed % 6);
        }
        if (a < 9f) Lamp(c + Vector3.Up * (0.5f * bs), Ember, 7f * size * (1f - a / 9f), r * 5f);
        if (a < 6f) Ring(g, r * (0.4f + 1.9f * Ease(a / 6f)), With(Ember, 0.8f * (1f - a / 6f)), 0.2f, 0.6f);
        Pool(g, r * 1.2f, With(Ember, 0.4f * Math.Clamp(1f - a / 26f, 0f, 1f)), 0.3f);
        for (int k = 0; k < N(7); k++)
        {
            float r0 = Rand(seed, 100 + k), r1 = Rand(seed, 110 + k), r2 = Rand(seed, 120 + k);
            float turn = (k + r0) * MathF.Tau / 7f;
            var d = new Vector3(Mathf.Cos(turn) * (0.4f + 0.6f * r1), 0.35f + 0.9f * r2, Mathf.Sin(turn) * (0.4f + 0.6f * r1));
            if (a < 10f)
            {
                // Fire rolling out and up: yellow, then orange, then a dull red as it goes out.
                float f = a / 10f;
                var col = f < 0.4f ? Hot.Lerp(Ember, f / 0.4f) : Ember.Lerp(new Color(0.75f, 0.12f, 0.04f), (f - 0.4f) / 0.6f);
                Glow(c + d * (r * (0.25f + 0.8f * Ease(f))), r * (0.75f - 0.4f * f) * (0.7f + 0.5f * r0), With(col, 0.9f * (1f - f * f)), 0.6f * (1f - f), 1.5f, 0.85f);
            }
            if (a > 1.5f)
            {
                float f = Math.Min(1f, (a - 1.5f) / 4f);
                Puff(c + d * (r * (0.5f + 0.5f * Ease(Math.Min(1f, a / 14f)))) + Vector3.Up * (0.035f * a * bs * (1f + r2)), r * (0.5f + 0.014f * a) * (0.7f + 0.6f * r1),
                    With(Soot.Lerp(DustTan, 0.15f * r0), 0.6f * f * _fade), r0);
            }
        }
        Chips(c, Vector3.Forward, t, seed, N(10), 4.4f * Mathf.Sqrt(size), 0.1f * bs, fx, Soot, RockDark, true);
        Shards(c, t, seed, N(9), 5.5f * size, 0.08f * bs, With(Ember, 1f), 0.5f, 5f);
    }

    /// <summary>A stone dropped through a gate's murder holes: straight down, faster as it falls, and the dust where it lands.</summary>
    private void DrawDropped(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize;
        if (a < fx.Flight)
        {
            float t = a / fx.Flight;
            Tumble(fx.From.Lerp(fx.To, t * t), 0.5f * bs, Stone, a * 0.8f, fx.Seed);
            return;
        }
        a -= fx.Flight;
        float s = a / Simulation.TicksPerSecond;
        var g = new Vector3(fx.To.X, fx.Ground + Lift, fx.To.Z);
        if (a < 6f) DustRing(g, (0.3f + 0.7f * Ease(a / 6f)) * bs, With(DustTan, 0.55f * (1f - a / 6f)), 0.4f);
        for (int k = 0; k < N(4); k++)
        {
            float r0 = Rand(fx.Seed, 100 + k);
            float turn = (k + r0) * MathF.Tau / 4f, far = (0.2f + 0.5f * Ease(Math.Min(1f, a / 8f))) * bs;
            Puff(g + new Vector3(Mathf.Cos(turn) * far, (0.2f + 0.03f * a) * bs, Mathf.Sin(turn) * far), (0.26f + 0.02f * a) * bs, With(DustTan, 0.5f * _fade), r0);
        }
        Chips(fx.To, Vector3.Forward, s, fx.Seed, N(5), 2.2f, 0.12f * bs, fx, Stone, RockDark, true);
        if (fx.Hit) Bleed(fx, a, 1.2f);
    }

    /// <summary>
    /// The light a caster gathers at the head of its staff before it lets a spell go: for the casters drawn close
    /// enough to have a staff to light (see <see cref="UnitRenderer.Gathering"/>).
    /// </summary>
    private void DrawCharges()
    {
        if (_units == null) return;
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        _detail = 1f;
        for (int i = 0; i < u.Count; i++)
        {
            var def = defs[u.Def[i]];
            // A healer tending gathers the light of its heal; a caster in a fight, of its spell.
            bool tends = def.Heal > 0 && _units.Tending(u.Id[i]);
            if (!tends && (def.Role != UnitRole.Caster || !def.IsRanged)) continue;
            var look = tends ? new Look(Missile.Heal, HealLight) : LookOf(def, u.Owner[i]);
            if (look.Kind is not (Missile.Orb or Missile.Leaf or Missile.Shade or Missile.Heal)) continue;
            if (!_units.Gathering(u.Id[i], out var tip, out float charge) || charge <= 0.02f || !_fog.Shows(i)) continue;
            if (tends) _gathered++;
            uint seed = Mix((uint)u.Id[i] * 7919u);
            float size = look.Size, flick = 0.9f + 0.1f * Mathf.Sin(_time * 17f + seed % 9);
            Glow(tip, (0.3f + 0.6f * charge) * bs * size, With(look.Tint, 0.25f * charge), 0f, 2f, 2f);
            Glow(tip, (0.1f + 0.24f * charge) * bs * size * flick, With(look.Tint, 0.3f + 0.4f * charge), charge, 1.3f, 1.4f);
            if (charge > 0.6f) Glint(tip, 0.6f * bs * size * (charge - 0.6f) * 2.5f, With(look.Tint, 0.6f * (charge - 0.6f) * 2.5f), _time * 2f);
            // Motes of it drawn in to the staff as it gathers.
            for (int k = 0; k < 5; k++)
            {
                float beat = _time * 1.9f + k * 0.2f + (seed % 100) * 0.01f, phase = beat - Mathf.Floor(beat);
                uint dice = seed + (uint)Mathf.FloorToInt(beat) * 31u + (uint)k * 131u;
                var d = new Vector3(Rand(dice, 1) - 0.5f, Rand(dice, 2) - 0.35f, Rand(dice, 3) - 0.5f).Normalized();
                Glow(tip + d * ((1f - phase) * (1f - phase) * 0.85f * bs), 0.055f * bs, With(look.Tint, phase * Math.Min(1f, charge * 1.6f)), 0.9f, 1.5f);
            }
            if (charge > 0.3f) Lamp(tip, look.Tint, 1.1f * charge, 3f * bs);
        }
    }

    /// <summary>A bowstring's pale cord, and the wood of a crossbow bolt: darker than an arrow's, pale enough to show on the stock.</summary>
    private static readonly Color Bowstring = new(0.82f, 0.78f, 0.66f), BoltWood = new(0.5f, 0.38f, 0.26f), LeadRope = new(0.72f, 0.6f, 0.42f);

    /// <summary>
    /// How many times each kind of thing a shooter has ready has been drawn so far, one a frame it shows (see
    /// <see cref="DrawLoaded"/>; a bowstring is two stretches): for scripted tests.
    /// </summary>
    private readonly long[] _held = new long[Enum.GetValues<Detail.DetailedUnits.Shaft>().Length];

    /// <summary>
    /// The arrow in a bowman's draw hand and on its string, the bolt a crossbowman lays on its stock, the dart a
    /// blowpiper loads, and the bowstring itself: what each shooter drawn close up has ready (see
    /// <see cref="UnitRenderer.Shafts"/>), in the colours of what then flies, as slim as a hand holds.
    /// </summary>
    private void DrawLoaded()
    {
        if (_units == null) return;
        foreach (var s in _units.Shafts)
        {
            _held[(int)s.Kind]++;
            if (s.Kind == Detail.DetailedUnits.Shaft.String)
            {
                Stick(s.At, s.Dir, s.Length, 0.009f, Bowstring);
                continue;
            }
            if (s.Kind == Detail.DetailedUnits.Shaft.Rope)
            {
                Stick(s.At, s.Dir, s.Length, 0.02f, LeadRope);
                continue;
            }
            if (s.Kind == Detail.DetailedUnits.Shaft.Line)
            {
                Stick(s.At, s.Dir, s.Length, 0.006f, Bowstring);
                continue;
            }
            var (thick, shaft, head, tail) = s.Kind switch
            {
                Detail.DetailedUnits.Shaft.Bolt => (0.03f, BoltWood, Steel, Arrow),
                Detail.DetailedUnits.Shaft.Dart => (0.016f, Arrow, AcidGreen, default(Color)),
                _ => (0.024f, Shaft, Steel, Arrow),
            };
            // Its head and its feathers of a size with the shaft, not with how much of it is out of the quiver yet.
            float whole = s.Length;
            Stick(s.At, s.Dir, whole, thick, shaft);
            float tip = Math.Min(whole * 0.5f, thick * 3.2f);
            Stick(s.At + s.Dir * (whole * 0.5f), s.Dir, tip, thick * 1.9f, head);
            if (tail.A > 0f) Stick(s.At - s.Dir * (whole * 0.5f - thick * 3f), s.Dir, Math.Min(whole * 0.5f, thick * 5f), thick * 2.4f, tail);
        }
    }
}
