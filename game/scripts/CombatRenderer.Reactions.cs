using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What the elemental combos look like (see <see cref="CombatSystem.Reactions"/> and "Elemental combos" in docs/rules.md):
/// lightning running through the water as a jagged, flickering arc from the struck to each one jolted, with a ring
/// of light opening on the water under them; a burst of frost where a wader is frozen fast; the frozen standing in a
/// crust of pale blue ice to the knees that glints; a heavy blow shattering it in a white flare and a spray of ice
/// chunks; and fire on the ice hissing up in steam. Nothing here is part of the game state, and the dice are each
/// combo's own (its tick and the unit), so a replay looks the same.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color Charge = new(0.72f, 0.86f, 1f), ChargeCore = new(0.95f, 0.98f, 1f),
        IceLight = new(0.66f, 0.9f, 1f), IcePale = new(0.7f, 0.88f, 1f), IceDeep = new(0.35f, 0.62f, 0.92f),
        Steam = new(0.92f, 0.94f, 0.96f);

    private struct Combo
    {
        public Reaction R;
        public double Born;
        public uint Seed;
        public float Life;
    }

    private readonly List<Combo> _combos = new();
    private long _combosSeen = -1;
    /// <summary>Combos drawn so far, and frozen units drawn in their ice last frame: for scripted tests.</summary>
    private long _combosTaken;
    private int _iced;

    /// <summary>For <c>print</c>: the combos taken up as effects so far, and the frozen units drawn in their ice last frame.</summary>
    public string DescribeCombos() => $"combo_effects={_combosTaken} iced_drawn={_iced}";

    /// <summary>Takes up the combos set off since last frame.</summary>
    private void TakeCombos()
    {
        var all = _sim.Combat.Reactions;
        if (_sim.Tick < _fxTick) { _combos.Clear(); _combosSeen = -1; }
        for (int k = 0; k < all.Count; k++)
        {
            var r = all[k];
            if (r.Tick <= _combosSeen) continue;
            _combos.Add(new Combo
            {
                R = r,
                Born = r.Tick,
                Seed = Mix((uint)r.Tick * 2654435761u ^ (uint)r.Unit * 40503u ^ (uint)k * 977u ^ (uint)r.Kind * 131u),
                Life = r.Kind switch { ReactionKind.Conduct => 12f, ReactionKind.Freeze => 30f, _ => 44f },
            });
            _combosTaken++;
        }
        if (all.Count > 0) _combosSeen = Math.Max(_combosSeen, all[^1].Tick);
    }

    /// <summary>Draws the combos alive now, and the frozen in their ice; <paramref name="now"/> is the match time in ticks.</summary>
    private void DrawCombos(double now)
    {
        TakeCombos();
        float bs = ChunkMesher.BlockSize;
        int kept = 0;
        for (int k = 0; k < _combos.Count; k++)
        {
            var c = _combos[k];
            float age = (float)(now - c.Born);
            if (age >= c.Life || age < -1f) continue;
            _combos[kept++] = c;
            var r = c.R;
            if (!_fog.Sees(r.FromX.FloorToInt(), r.FromZ.FloorToInt()) && !_fog.Sees(r.ToX.FloorToInt(), r.ToZ.FloorToInt())) continue;
            var to = new Vector3(r.ToX.ToFloat(), r.ToY, r.ToZ.ToFloat()) * bs;
            var from = new Vector3(r.FromX.ToFloat(), r.FromY, r.FromZ.ToFloat()) * bs;
            float a = Math.Max(0f, age);
            _fade = Math.Clamp((c.Life - a) / 6f, 0f, 1f);
            _detail = _eye.DistanceSquaredTo(to) > 45f * 45f ? 0.5f : 1f;
            switch (r.Kind)
            {
                case ReactionKind.Conduct: DrawConduct(from, to, a, c.Seed, c.Life); break;
                case ReactionKind.Freeze: DrawFreeze(to, a / Simulation.TicksPerSecond, c.Seed); break;
                case ReactionKind.Shatter: DrawShatter(to, a / Simulation.TicksPerSecond, c.Seed); break;
                case ReactionKind.Melt: DrawMelt(to, a / Simulation.TicksPerSecond, c.Seed); break;
            }
        }
        _combos.RemoveRange(kept, _combos.Count - kept);
        DrawIced();
    }

    /// <summary>Lightning through the water: a jagged arc, flickering, from one in the water to the next, a ring on the water under it.</summary>
    private void DrawConduct(Vector3 from, Vector3 to, float age, uint seed, float life)
    {
        float bs = ChunkMesher.BlockSize;
        float left = 1f - age / life;
        // The arc runs low, over the water at the waders' knees; it jumps to a new shape every other tick.
        var a = from + Vector3.Up * (0.45f * bs);
        var b = to + Vector3.Up * (0.45f * bs);
        uint shape = seed + (uint)(age / 2f) * 7919u;
        var along = b - a;
        float length = along.Length();
        var side = along.Cross(Vector3.Up);
        side = side.LengthSquared() > 1e-6f ? side.Normalized() : Vector3.Right;
        int n = Math.Max(4, (int)(length / (0.35f * bs)));
        float jag = 0.22f * bs;
        var prev = a;
        for (int k = 1; k <= n; k++)
        {
            float f = (float)k / n;
            var p = a + along * f;
            if (k < n)
                p += side * ((Rand(shape, k * 2) - 0.5f) * 2f * jag) + Vector3.Up * ((Rand(shape, k * 2 + 1) - 0.4f) * jag);
            Streak(prev, p, 0.16f * bs, With(Charge, 0.95f * left), 1f, 0.35f);
            Streak(prev, p, 0.06f * bs, With(ChargeCore, left), 1f);
            // A short fork off now and then.
            if (k < n && Rand(shape, 40 + k) > 0.7f)
            {
                var fork = p + side * ((Rand(shape, 60 + k) - 0.5f) * 3f * jag) + Vector3.Down * (0.3f * bs);
                Streak(p, fork, 0.09f * bs, With(Charge, 0.8f * left), 0.9f, 0.3f);
            }
            prev = p;
        }
        Glow(b, 0.55f * bs * (0.8f + 0.4f * Rand(shape, 90)), With(Charge, 0.85f * left), 0.9f, 2f);
        Glow(a, 0.35f * bs, With(Charge, 0.6f * left), 0.9f, 2f);
        float t = age / life;
        Ring(new Vector3(to.X, to.Y * 1f + Lift, to.Z) + Vector3.Up * (0.95f * bs), (0.3f + 1.4f * t) * bs, With(Charge, 0.7f * left), 0.25f, 0.8f, 0.3f);
        Lamp(b, Charge, 2.4f * left, 5f * bs);
    }

    /// <summary>A wader frozen fast: frost bursting up round it, a ring of rime spreading on the ice, motes of cold light.</summary>
    private void DrawFreeze(Vector3 feet, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize;
        var mid = feet + Vector3.Up * (0.5f * bs);
        Shards(mid, t, seed, N(14), 3.2f * bs, 0.05f * bs, IcePale, 0.7f, 2f);
        float grow = 1f - Mathf.Exp(-5f * t);
        Ring(feet + Vector3.Up * Lift, (0.4f + 0.9f * grow) * bs, With(IceLight, 0.85f * _fade * (1f - t / 1.5f)), 0.35f, 0.6f, 0.6f);
        Glow(mid, 0.7f * bs * (1f - grow * 0.5f), With(IceLight, 0.8f * Math.Max(0f, 1f - t * 1.6f)), 0.8f, 2f);
        Motes(mid, t, seed, N(8), 0.6f * bs, 0.06f * bs, IcePale, 1.4f, 0.4f * bs);
        Lamp(mid, IceLight, 1.6f * Math.Max(0f, 1f - t * 1.5f), 4f * bs);
    }

    /// <summary>The ice round a frozen unit shattered by a heavy blow: a white flare, a ring of cold light, a spray of ice chunks.</summary>
    private void DrawShatter(Vector3 feet, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize;
        var mid = feet + Vector3.Up * (0.45f * bs);
        float flash = Math.Max(0f, 1f - t * 4f);
        Glint(mid, 1.1f * bs * (0.6f + 0.6f * flash), With(ChargeCore, flash), Rand(seed, 3) * 3f);
        Glow(mid, 0.9f * bs, With(IceLight, flash), 1f, 2f);
        Halo(mid, (0.3f + 2.2f * (1f - Mathf.Exp(-4f * t))) * bs, With(IceLight, 0.8f * Math.Max(0f, 1f - t * 1.4f)), 0.15f, 0.8f, 0.4f);
        Shards(mid, t, seed, N(18), 5f * bs, 0.05f * bs, IcePale, 0.6f, 3f);
        // Chunks of ice thrown out and up, tumbling, falling away and shrinking as they melt.
        int n = N(16);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 4 + 101), r1 = Rand(seed, k * 4 + 102), r2 = Rand(seed, k * 4 + 103), r3 = Rand(seed, k * 4 + 104);
            float life = 0.9f + 0.6f * r3;
            if (t >= life) continue;
            float turn = (k + r0) * MathF.Tau / n;
            var v = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (bs * (2.2f + 2.8f * r1)) + Vector3.Up * (bs * (2.5f + 3f * r2));
            var p = mid + v * t;
            p.Y -= 0.5f * Gravity * bs * 0.5f * t * t;
            p.Y = Math.Max(p.Y, feet.Y + 0.05f * bs);
            float size = bs * (0.08f + 0.12f * r3) * (1f - t / life * 0.6f);
            Tumble(p, size, r1 > 0.5f ? IcePale : IceDeep, t * (8f + 9f * r0), seed + (uint)k * 31u);
        }
        Lamp(mid, IceLight, 3.2f * flash, 6f * bs);
    }

    /// <summary>Fire on the ice: steam billowing up where it melts, a hot glow going out.</summary>
    private void DrawMelt(Vector3 at, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize;
        int n = N(18);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 4 + 201), r1 = Rand(seed, k * 4 + 202), r2 = Rand(seed, k * 4 + 203), r3 = Rand(seed, k * 4 + 204);
            float start = r3 * 0.6f, own = 1.2f + 0.8f * r2, s = t - start;
            if (s < 0f || s >= own) continue;
            float f = s / own, turn = r0 * MathF.Tau, far = bs * 2.2f * Mathf.Sqrt(r1);
            var p = at + new Vector3(Mathf.Cos(turn) * far, (0.2f + 2.6f * f) * bs, Mathf.Sin(turn) * far);
            Puff(p, bs * (0.5f + 1.3f * f), With(Steam, 0.75f * (1f - f) * Math.Min(1f, s * 6f)), r0);
        }
        float hot = Math.Max(0f, 1f - t * 1.5f);
        Glow(at + Vector3.Up * (0.3f * bs), 0.9f * bs, With(Ember, 0.7f * hot), 0.7f, 2f);
        Ring(at + Vector3.Up * Lift, (0.6f + 1.8f * (1f - Mathf.Exp(-3f * t))) * bs, With(IceLight, 0.6f * _fade * Math.Max(0f, 1f - t)), 0.3f, 0.4f, 0.5f);
        Lamp(at, Ember, 1.8f * hot, 5f * bs);
    }

    /// <summary>Each frozen unit seen stands in a crust of ice to the knees: pale blue chunks round its feet that glint, a cold glow.</summary>
    private void DrawIced()
    {
        _iced = 0;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Frozen[i] <= 0 || !_fog.Shows(i)) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
            (x, z) = UnitRenderer.DrawnAt(_sim, i, x, z, _alpha);
            var feet = new Vector3(x, u.Y[i], z) * bs;
            uint seed = Mix((uint)u.Id[i] * 2246822519u);
            _detail = _eye.DistanceSquaredTo(feet) > 45f * 45f ? 0.5f : 1f;
            // In its last second the ice cracks and settles: the chunks shrink.
            float left = Math.Min(1f, u.Frozen[i] / (float)Simulation.TicksPerSecond);
            int n = N(14);
            for (int k = 0; k < n; k++)
            {
                float r0 = Rand(seed, k * 3 + 1), r1 = Rand(seed, k * 3 + 2), r2 = Rand(seed, k * 3 + 3);
                float turn = (k + r0 * 0.6f) * MathF.Tau / (n / 2f), far = bs * (0.2f + 0.14f * r1);
                float size = bs * (0.2f + 0.12f * r2) * (0.5f + 0.5f * left);
                // Two rings of chunks, the upper one closer in: a crust up to the knees.
                float up = k < n / 2 ? size * 0.7f : size * 1.6f + 0.12f * bs;
                if (k >= n / 2) far *= 0.75f;
                var p = feet + new Vector3(Mathf.Cos(turn) * far, up, Mathf.Sin(turn) * far);
                Tumble(p, size, k % 3 == 2 ? IcePale : IceDeep, r0 * 3f, seed + (uint)k);
            }
            Glow(feet + Vector3.Up * (0.45f * bs), 0.8f * bs, With(IceLight, 0.45f), 0.4f, 1.8f, 0.25f);
            Ring(feet + Vector3.Up * Lift, 0.55f * bs, With(IceDeep, 0.7f), 0.45f, 0.3f, 0.8f);
            // A glint now and then, wandering over the ice.
            float tw = _time * 1.7f + Rand(seed, 50) * 10f, ph = tw - Mathf.Floor(tw);
            if (ph < 0.25f)
            {
                float g = Mathf.Sin(ph / 0.25f * Mathf.Pi);
                var at = feet + new Vector3((Rand(seed, (int)tw) - 0.5f) * 0.6f * bs, (0.2f + 0.5f * Rand(seed, (int)tw + 7)) * bs, (Rand(seed, (int)tw + 3) - 0.5f) * 0.6f * bs);
                Glint(at, 0.22f * bs * g, With(ChargeCore, g), tw);
            }
            _iced++;
        }
    }
}
