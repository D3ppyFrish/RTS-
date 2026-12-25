using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What goes with ground that magic moves (see <see cref="SpellRenderer"/>, which draws the ground itself moving):
/// the light that runs along an earth wall's line before the ground breaks, the dust rolling off its foot and the
/// clods it throws as it heaves up, and the dust it goes down in when it crumbles; the crack of light that runs
/// ahead of a chasm, the light from below as its ground caves in, the dust blown up out of it and the stones thrown
/// off its lips, and the dust squeezed out and the seam of light that shuts as the ground comes back. The light is
/// the caster's own colour. Each is worked out from the shift's age alone, a part of the line at a time as the move
/// reaches it. Nothing here is part of the game state.
/// </summary>
public partial class CombatRenderer
{
    private SpellRenderer? _spells;
    private long _spellSeen;

    /// <summary>Shifts of the ground taken up as effects so far: for scripted tests.</summary>
    private long _spellFx;

    /// <summary>Lets the effects draw the dust and the light of ground that magic moves.</summary>
    public void Follow(SpellRenderer spells) => _spells = spells;

    /// <summary>Takes up the shifts of the ground begun since last frame.</summary>
    private void TakeSpells()
    {
        if (_spells == null) return;
        var shifts = _spells.Shifts;
        for (int k = 0; k < shifts.Count; k++)
        {
            if (shifts[k].Serial <= _spellSeen) continue;
            _spellSeen = shifts[k].Serial;
            _fx.Add(MakeSpell(shifts[k]));
            _spellFx++;
        }
    }

    private Fx MakeSpell(SpellRenderer.Shift s)
    {
        float bs = ChunkMesher.BlockSize;
        var mid = (s.From + s.To) * 0.5f;
        // The light of it: that of the first of its casters' own spells.
        var tint = Arcane;
        var u = _sim.Units;
        foreach (int id in s.Casters)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            var look = LookOf(_sim.Content.Units[u.Def[i]], u.Owner[i]);
            if (look.Kind is Missile.Orb or Missile.Leaf or Missile.Shade) tint = look.Tint;
            break;
        }
        // What flies off it: the earth of a wall, or what the ground of a chasm was made of where it is deepest.
        var chip = ChunkMesher.ColorOf(BlockType.Soil);
        if (s.Kind is SpellRenderer.Kind.ChasmOpen or SpellRenderer.Kind.ChasmClose)
        {
            int deepest = int.MaxValue;
            foreach (var (x, y, z) in s.Blocks)
            {
                if (y >= deepest) continue;
                var b = _sim.World.Get(x, y - 1, z);
                if (!BlockInfo.IsSolid(b)) continue;
                (deepest, chip) = (y, b is BlockType.Grass or BlockType.Gloom ? ChunkMesher.ColorOf(BlockType.Soil) : ChunkMesher.ColorOf(b));
            }
        }
        float after = s.Kind switch
        {
            SpellRenderer.Kind.WallRise => 2.6f,
            SpellRenderer.Kind.WallFall => 2.8f,
            SpellRenderer.Kind.ChasmOpen => 2.6f,
            _ => 2.0f,
        };
        return new Fx
        {
            Born = s.Born,
            Seed = Mix(s.Seed ^ (uint)s.Serial * 2654435761u),
            Look = new Look(Missile.Terrain, tint),
            Spell = s,
            From = s.From,
            To = mid,
            Level = s.Level,
            Ground = GroundAt(mid.X, mid.Z, s.Level),
            Life = (s.Seconds + after) * Simulation.TicksPerSecond,
            Chip = chip,
            Dark = Darker(chip, 0.3f),
            // For the fog: seen from either end.
            Shot = new Shot(s.Born, 0, Fix64.FromInt(Mathf.FloorToInt(s.From.X / bs)), s.Level, Fix64.FromInt(Mathf.FloorToInt(s.From.Z / bs)),
                Fix64.FromInt(Mathf.FloorToInt(s.To.X / bs)), s.Level, Fix64.FromInt(Mathf.FloorToInt(s.To.Z / bs)), true, false),
        };
    }

    /// <summary>The shift of <paramref name="fx"/>, <paramref name="a"/> ticks after the tick it happened in.</summary>
    private void DrawSpell(in Fx fx, float a)
    {
        var s = fx.Spell!;
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var line = s.To - s.From;
        float length = line.Length();
        var along = length > 1e-4f ? line / length : Vector3.Right;
        var side = new Vector3(along.Z, 0, -along.X);
        // A station every half block or so of its line: what happens along it happens at each as the move reaches it.
        int n = Math.Max(3, N(Math.Clamp(Mathf.RoundToInt(length / (0.5f * bs)), 5, 44)));
        _spellBig = Math.Clamp(_eye.DistanceTo(fx.To) / 9f, 1f, 2.2f);
        switch (s.Kind)
        {
            case SpellRenderer.Kind.WallRise: WallRising(fx, s, t, n, along, side, length); break;
            case SpellRenderer.Kind.WallFall: WallFalling(fx, s, t, n, along, side, length); break;
            case SpellRenderer.Kind.ChasmOpen: ChasmOpening(fx, s, t, n, along, side, length); break;
            default: ChasmClosing(fx, s, t, n, along, side, length); break;
        }
    }

    /// <summary>A place on the ground by a shift's line: <paramref name="f"/> of the way along it, <paramref name="across"/> metres to one side.</summary>
    private static Vector3 Beside(SpellRenderer.Shift s, float f, Vector3 side, float across)
    {
        var p = s.From.Lerp(s.To, f) + side * across;
        p.Y = GroundAt(p.X, p.Z, s.Level);
        return p;
    }

    /// <summary>Seen from further off, the dust and the bits of a shift are drawn a little larger, as a worker's stroke is: this many times.</summary>
    private float _spellBig = 1f;

    /// <summary>A puff of the dust the ground gives off, <paramref name="d"/> seconds old of <paramref name="life"/>.</summary>
    private void EarthDust(Vector3 p, float radius, float d, float life, float thick, float r, Color tone)
    {
        if (d <= 0f || d >= life) return;
        float left = 1f - d / life;
        Puff(p, radius * (0.8f + 0.2f * _spellBig), With(tone, thick * Math.Min(1f, d / 0.07f) * left * Mathf.Sqrt(left) * Math.Min(1f, _fade * 2f)), r);
    }

    /// <summary>
    /// An earth wall heaving up: light runs along its line a moment ahead of the ground, dust rolls off its foot to
    /// both sides as each stretch breaks out, clods are thrown from it, and a little more shakes off its top as it
    /// stops.
    /// </summary>
    private void WallRising(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 along, Vector3 side, float length)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        // The light: its head runs the line as fast as the wall will follow it, a seam of it left on the ground behind.
        float run = Math.Max(0.05f, s.Wave), head = (t + 0.02f) / run;
        if (head < 1.25f)
        {
            float h = Math.Min(1f, head), f = head < 1f ? 1f : 1f - (head - 1f) / 0.25f;
            var at = Beside(s, h, side, 0f) + Vector3.Up * (0.05f * bs);
            Streak(Beside(s, Math.Max(0f, h - 0.3f), side, 0f) + Vector3.Up * (0.05f * bs), at, 0.2f * bs, With(tint, 0.85f * f), 0.8f, 0.5f);
            Glow(at, 0.34f * bs, With(tint, 0.8f * f), 0.9f, 1.6f, 0.6f);
            Glint(at, 0.7f * bs * f, With(tint.Lerp(Colors.White, 0.4f), 0.7f * f), t * 9f);
            Lamp(at + Vector3.Up * (0.4f * bs), tint, 1.6f * f, 4.5f * bs);
        }
        for (int k = 0; k < n; k++)
        {
            float f = (k + 0.5f) / n, begins = s.Begins(f), d = t - begins;
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            // The seam: lit as the head passes, bright as the ground breaks, gone as the wall stands.
            float lit = t - run * f;
            if (lit > 0f && d < 0.5f)
            {
                float glow = Math.Min(1f, lit / 0.05f) * (d < 0f ? 0.65f : 1f - d / 0.5f);
                Pool(Beside(s, f, side, 0f) + Vector3.Up * 0.03f, (s.Half + 0.3f * bs) * (0.9f + 0.2f * r0), With(tint, 0.6f * glow), 0.35f, 1.5f, 0.55f);
            }
            if (d <= 0f) continue;
            // Dust off its foot, rolling out to both sides and rising as it thins.
            float grow = Ease(Math.Min(1f, d / 0.8f));
            for (int w = -1; w <= 1; w += 2)
            {
                float own = w < 0 ? r0 : r1, far = s.Half + (0.1f + (0.5f + 0.7f * own) * grow) * bs;
                var p = Beside(s, f + (r2 - 0.5f) / n, side, w * far) + Vector3.Up * ((0.12f + (0.2f + 0.5f * own) * d) * bs);
                EarthDust(p, (0.36f + 0.55f * grow) * bs * (0.75f + 0.5f * r3), d, 1.5f + 0.9f * own, 0.62f, own, DustTan.Lerp(fx.Chip, 0.15f + 0.2f * r2));
            }
            // Clods thrown off it as it breaks out, every other station to one side and the rest to the other.
            if (k % 2 == 0)
            {
                var from = Beside(s, f, side, 0f) + Vector3.Up * (0.35f * bs);
                Chips(from, side * (k % 4 == 0 ? 1f : -1f), d, fx.Seed + (uint)k * 31u, 3, 2.6f, 0.085f * bs * _spellBig, fx, fx.Chip, r3 > 0.5f ? fx.Dark : LeafGreen);
            }
            // Its top, as it stops: a last shake of dust off it.
            float top = d - s.Move * 0.5f;
            if (top > 0f && k % 2 == 1)
            {
                var p = s.From.Lerp(s.To, f) + Vector3.Up * (s.Travel + (0.1f + 0.5f * top) * bs) + side * ((r0 - 0.5f) * 0.3f * bs);
                EarthDust(p, (0.22f + 0.3f * Math.Min(1f, top)) * bs, top, 1.1f, 0.32f, r1, DustTan);
            }
        }
    }

    /// <summary>An earth wall crumbling: each stretch goes down in its own dust, clods rolling out from under it.</summary>
    private void WallFalling(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 along, Vector3 side, float length)
    {
        float bs = ChunkMesher.BlockSize;
        for (int k = 0; k < n; k++)
        {
            float f = (k + 0.5f) / n;
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            // As the ground there goes (see SpellRenderer: its stretches at their own time), a little into its fall.
            var on = s.From.Lerp(s.To, f);
            float lag = s.Lag * (0.75f * LowPolyMesher.Noise(Mathf.RoundToInt(on.X / bs), Mathf.RoundToInt(on.Z / bs), 3, s.Seed) + 0.125f);
            float d = t - s.Start - lag - s.Move * 0.35f;
            if (d <= 0f) continue;
            float grow = Ease(Math.Min(1f, d / 0.9f));
            // The dust it goes down in: billowing up over where it stood, highest along its middle, and rolling out from its foot.
            for (int j = 0; j < 3; j++)
            {
                float a0 = Rand(fx.Seed, 400 + k * 5 + j), a1 = Rand(fx.Seed, 440 + k * 5 + j), dj = d - 0.06f * j;
                float across = a0 * 2f - 1f, middle = 1f - Math.Abs(across);
                var p = Beside(s, f + (r2 - 0.5f) / n, side, across * (s.Half + (0.25f + 1.1f * a1 * grow) * bs))
                    + Vector3.Up * ((0.18f + middle * (0.5f + 0.9f * a1) * (0.6f + 0.8f * Math.Min(1f, dj))) * bs);
                EarthDust(p, (0.44f + 0.5f * grow) * bs * (0.75f + 0.5f * a1), dj, 1.6f + 0.9f * a0, 0.62f, a0, DustTan.Lerp(fx.Chip, 0.15f + 0.25f * r1));
            }
            if (k % 2 == 0)
            {
                var from = Beside(s, f, side, 0f) + Vector3.Up * ((0.3f + 0.9f * r3) * bs);
                Chips(from, side * (k % 4 == 0 ? 1f : -1f), d, fx.Seed + (uint)k * 31u, 3, 1.7f, 0.09f * bs * _spellBig, fx, fx.Chip, r3 > 0.5f ? fx.Dark : LeafGreen);
            }
        }
    }

    /// <summary>Where the crack of a chasm lies at a station of its line: to and fro across it, its two ends on it.</summary>
    private static Vector3 CrackAt(SpellRenderer.Shift s, uint seed, int k, int n, Vector3 side)
    {
        float f = Math.Clamp(k / (float)n, 0f, 1f), off = k <= 0 || k >= n ? 0f : (Rand(seed, 300 + k) - 0.5f) * 0.9f * s.Half;
        return Beside(s, f, side, off) + Vector3.Up * 0.04f;
    }

    /// <summary>
    /// A chasm opening: a crack of light runs its length, the ground caves in behind it with light coming up from
    /// below, dust is blown up out of it and stones are thrown off its lips.
    /// </summary>
    private void ChasmOpening(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 along, Vector3 side, float length)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        float run = Math.Max(0.05f, s.Wave);
        uint seed = fx.Seed;
        Vector3 Crack(int k) => CrackAt(s, seed, k, n, side);
        for (int k = 0; k < n; k++)
        {
            float f = (k + 0.5f) / n, begins = s.Begins(f), d = t - begins;
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            // The crack: lit as its head passes this stretch, and out as the ground under it goes.
            float lit = t + 0.06f - run * (k / (float)n);
            if (lit > 0f && lit < 0.4f)
            {
                float glow = Math.Min(1f, lit / 0.03f) * (1f - lit / 0.4f);
                // Each stretch drawn a little past its ends, so the crack is one line and not a row of dashes.
                Vector3 c0 = Crack(k), c1 = Crack(k + 1), over = (c1 - c0) * 0.3f;
                Streak(c0 - over, c1 + over, 0.2f * bs, With(tint.Lerp(Colors.White, 0.35f), 0.95f * glow), 0.9f, 0.7f);
                if (k % 4 == 0) Lamp(c0 + Vector3.Up * (0.4f * bs), tint, 0.7f * glow, 3.5f * bs);
            }
            if (d <= 0f) continue;
            var on = s.From.Lerp(s.To, f);
            // Light from below, through the dust, gone again before the dust is.
            if (d < 0.8f && k % 2 == 0)
            {
                float glow = Math.Min(1f, d / 0.1f) * (1f - d / 0.8f);
                Glow(on + Vector3.Up * ((s.Level - 2.2f) * bs - on.Y) + side * ((r2 - 0.5f) * s.Half), (0.45f + 0.25f * r0) * bs + s.Half * 0.4f, With(tint, 0.3f * glow), 0.6f, 1.8f);
            }
            // Dust blown up out of it: fast at first, slowing, drifting and thinning over the lips.
            for (int j = 0; j < 2; j++)
            {
                float own = j == 0 ? r0 : r1, dj = d - 0.08f - 0.1f * j;
                if (dj <= 0f) continue;
                float rise = (2.9f + 1.5f * own) * (1f - Mathf.Exp(-2.4f * dj)) - 1.2f;
                var p = on + Vector3.Up * ((s.Level + rise) * bs - on.Y) + side * ((own - 0.5f) * 1.3f * s.Half * (1f + dj)) + along * ((r2 - 0.5f) * 0.5f * bs);
                EarthDust(p, (0.34f + 0.5f * Ease(Math.Min(1f, dj / 0.9f))) * bs * (0.8f + 0.5f * r3), dj, 1.5f + 0.9f * own, 0.55f, own, DustTan.Lerp(fx.Dark, 0.25f + 0.25f * r2));
            }
            // Stones thrown off its lips as it goes.
            if (k % 2 == 0)
            {
                float w = k % 4 == 0 ? 1f : -1f;
                var from = Beside(s, f, side, w * s.Half) + Vector3.Up * (0.15f * bs);
                Chips(from, side * w, d, fx.Seed + (uint)k * 31u, 3, 2.9f, 0.085f * bs * _spellBig, fx, fx.Chip, fx.Dark);
            }
        }
    }

    /// <summary>
    /// A chasm closing: dust is squeezed up along its lips as the ground comes back, and where it shuts a seam of
    /// light runs out and a few stones jump.
    /// </summary>
    private void ChasmClosing(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 along, Vector3 side, float length)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        for (int k = 0; k < n; k++)
        {
            float f = (k + 0.5f) / n, d = t - s.Begins(f);
            if (d <= 0f) continue;
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            // Dust pushed up out of it ahead of the ground, spilling over both lips.
            for (int j = 0; j < 3; j++)
            {
                float a0 = Rand(fx.Seed, 400 + k * 5 + j), a1 = Rand(fx.Seed, 440 + k * 5 + j), dj = d - 0.05f * j;
                float across = a0 * 2f - 1f;
                var p = Beside(s, f + (r2 - 0.5f) / n, side, across * (s.Half * (0.6f + 0.5f * Math.Min(1f, dj)) + 0.6f * a1 * dj * bs))
                    + Vector3.Up * ((0.12f + (0.4f + 0.7f * a1) * dj) * bs);
                EarthDust(p, (0.32f + 0.42f * Ease(Math.Min(1f, dj / 0.8f))) * bs * (0.75f + 0.5f * r3), dj, 1.3f + 0.7f * a0, 0.48f, a0, DustTan.Lerp(fx.Dark, 0.15f + 0.2f * r2));
            }
            // Shut: the seam of it lit a moment, and what lay loose on it jumps.
            float shut = d - s.Move * 0.55f - s.Lag;
            if (shut <= 0f) continue;
            if (shut < 0.45f)
            {
                // The crack it shut along, as jagged as the one it opened by, each stretch drawn a little past its ends.
                float glow = Math.Min(1f, shut / 0.04f) * (1f - shut / 0.45f);
                Vector3 s0 = CrackAt(s, fx.Seed, k, n, side), s1 = CrackAt(s, fx.Seed, k + 1, n, side), over = (s1 - s0) * 0.3f;
                Streak(s0 - over, s1 + over, 0.18f * bs, With(tint.Lerp(Colors.White, 0.25f), 0.8f * glow), 0.85f, 0.6f);
                if (k % 4 == 0) Lamp(s0 + Vector3.Up * (0.3f * bs), tint, 0.6f * glow, 3.5f * bs);
            }
            if (k % 3 == 0)
            {
                var from = Beside(s, f, side, (r0 - 0.5f) * s.Half) + Vector3.Up * (0.1f * bs);
                Chips(from, Vector3.Forward, shut, fx.Seed + (uint)k * 31u, 2, 1.6f, 0.07f * bs * _spellBig, fx, fx.Chip, fx.Dark, true);
            }
        }
    }
}
