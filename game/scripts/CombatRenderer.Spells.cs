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
/// off its lips, and the dust squeezed out and the seam of light that shuts as the ground comes back; the cold that
/// runs across the water ahead of an ice bridge, the frost flashing as it takes and the mist off it, and the rings
/// and the spray where its floes go under as it thaws; the swamp's light on ground about to flood, the rings where
/// the water wells up through it, and the mud it leaves as it drains; the light on the ground where a tree is about
/// to break out, the earth it throws, the motes round it as it grows and the leaves it sheds as its crown opens.
/// The light is the caster's own colour, turned toward the spell's (cold for ice, marsh green for a flood, leaf
/// green for a tree). Each is worked out from the shift's age alone, a part of it at a time as the move reaches it.
/// Nothing here is part of the game state.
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
        bool cast = false;
        var u = _sim.Units;
        foreach (int id in s.Casters)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            var look = LookOf(_sim.Content.Units[u.Def[i]], u.Owner[i]);
            if (look.Kind is Missile.Orb or Missile.Leaf or Missile.Shade) (tint, cast) = (look.Tint, true);
            break;
        }
        // Ice, water and wood have a colour of their own: the caster's turned most of the way to it.
        Color? own = s.Kind switch
        {
            SpellRenderer.Kind.IceForm or SpellRenderer.Kind.IceThaw => Frost,
            SpellRenderer.Kind.FloodSink or SpellRenderer.Kind.FloodDrain => Marsh,
            SpellRenderer.Kind.TreeGrow => Leaf,
            _ => null,
        };
        if (own is { } theirs) tint = cast ? theirs.Lerp(tint, 0.3f) : theirs;
        // What flies off it: the earth of a wall, or what the ground of a chasm was made of where it is deepest.
        var chip = ChunkMesher.ColorOf(BlockType.Soil);
        if (s.Kind is SpellRenderer.Kind.IceForm or SpellRenderer.Kind.IceThaw) chip = ChunkMesher.ColorOf(BlockType.Ice);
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
            SpellRenderer.Kind.IceForm => 2.4f,
            SpellRenderer.Kind.IceThaw => 2.2f,
            SpellRenderer.Kind.FloodSink => 2.0f,
            SpellRenderer.Kind.TreeGrow => 3.0f,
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
            case SpellRenderer.Kind.ChasmClose: ChasmClosing(fx, s, t, n, along, side, length); break;
            case SpellRenderer.Kind.IceForm: IceForming(fx, s, t, n, side); break;
            case SpellRenderer.Kind.IceThaw: IceThawing(fx, s, t, n, side); break;
            case SpellRenderer.Kind.FloodSink: FloodSinking(fx, s, t, side); break;
            case SpellRenderer.Kind.FloodDrain: FloodDraining(fx, s, t); break;
            default: TreesGrowing(fx, s, t); break;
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

    /// <summary>The pale of broken water and of frost.</summary>
    private static readonly Color Foam = new(0.86f, 0.93f, 0.97f), Rime = new(0.9f, 0.96f, 1f);

    /// <summary>
    /// Drops of water thrown up all round from p <paramref name="t"/> seconds ago: each a streak of itself in the air,
    /// gone where it comes down again.
    /// </summary>
    private void Spray(Vector3 p, float t, uint seed, int n, float speed, float size, Color c)
    {
        if (t <= 0f) return;
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 4 + 71), r1 = Rand(seed, k * 4 + 72), r2 = Rand(seed, k * 4 + 73), r3 = Rand(seed, k * 4 + 74);
            float turn = (k + r0) * MathF.Tau / n;
            var v = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (speed * (0.15f + 0.5f * r1)) + Vector3.Up * (speed * (0.55f + 0.75f * r2));
            float land = 2f * v.Y / Gravity;
            if (t >= land) continue;
            var q = p + v * t;
            q.Y -= 0.5f * Gravity * t * t;
            var vel = v;
            vel.Y -= Gravity * t;
            float sz = size * (0.6f + 0.8f * r3) * Math.Min(1f, (land - t) * 10f);
            Stick(q, vel, sz * (1.2f + vel.Length() * 0.8f), sz, c);
        }
    }

    /// <summary>A ring spreading on water at p, <paramref name="d"/> seconds old of <paramref name="life"/>.</summary>
    private void Ripple(Vector3 p, float d, float life, float from, float to, float thick)
    {
        if (d <= 0f || d >= life) return;
        float f = d / life;
        // A soft, broad band that thins as it spreads: a swell, not a drawn circle.
        DustRing(p, Mathf.Lerp(from, to, Mathf.Sqrt(f)), With(Foam, thick * Math.Min(1f, d / 0.08f) * (1f - f) * (1f - f) * Math.Min(1f, _fade * 2f)), 0.42f - 0.2f * f);
    }

    /// <summary>
    /// An ice bridge freezing: the cold runs across the water a moment ahead of the ice, frost flashes where the
    /// water takes, the new ice glows as it sets, mist rolls off it and splinters jump from its edges as it locks.
    /// </summary>
    private void IceForming(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 side)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        float run = Math.Max(0.05f, s.Wave), head = (t - s.Start + 0.05f) / run;
        if (head > 0f && head < 1.2f)
        {
            float h = Math.Min(1f, head), f = head < 1f ? 1f : 1f - (head - 1f) / 0.2f;
            var lift = Vector3.Up * (0.12f * bs);
            var at = Beside(s, h, side, 0f) + lift;
            Streak(Beside(s, Math.Max(0f, h - 0.22f), side, 0f) + lift, at, 0.3f * bs + 0.3f * s.Half, With(tint, 0.6f * f), 0.9f, 0.35f);
            Glow(at, 0.35f * bs + 0.4f * s.Half, With(tint, 0.5f * f), 0.8f, 1.8f, 0.4f);
            Glint(at, (0.6f * bs + 0.35f * s.Half) * f, With(Rime, 0.65f * f), t * 7f);
            Lamp(at + Vector3.Up * (0.5f * bs), tint, 1.5f * f, 5f * bs);
        }
        for (int k = 0; k < n; k++)
        {
            float f = (k + 0.5f) / n;
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            var on = Beside(s, f, side, 0f);
            float d = SpellRenderer.Since(s, on.X, on.Z, t);
            if (d <= -0.1f) continue;
            // Frost flashing where the water takes: glints across its width, each gone in a moment.
            for (int j = 0; j < 3; j++)
            {
                float a0 = Rand(fx.Seed, 400 + k * 5 + j), a1 = Rand(fx.Seed, 440 + k * 5 + j), dj = d + 0.08f - 0.14f * a1;
                if (dj <= 0f || dj >= 0.34f) continue;
                float g = Math.Min(1f, dj / 0.04f) * (1f - dj / 0.34f);
                var p = Beside(s, f + (a1 - 0.5f) / n, side, (a0 * 2f - 1f) * s.Half) + Vector3.Up * (0.07f * bs);
                Glint(p, (0.28f + 0.34f * a1) * bs * g * _spellBig, With(Rime, 0.9f * g), a0 * 6f + t * 3f);
            }
            if (d <= 0f) continue;
            // The ice just made, glowing cold; that fades as it sets.
            if (d < 0.8f)
            {
                float g = Math.Min(1f, d / 0.06f) * (1f - d / 0.8f);
                Pool(on + Vector3.Up * 0.04f, (s.Half + 0.2f * bs) * (0.9f + 0.2f * r0), With(tint.Lerp(Rime, 0.4f), 0.42f * g), 0.3f, 1.5f, 0.3f);
            }
            // Cold mist off it, low, drifting up and thinning.
            for (int w = -1; w <= 1; w += 2)
            {
                float own = w < 0 ? r0 : r1, dj = d - 0.05f - 0.3f * own;
                var p = Beside(s, f + (r2 - 0.5f) / n, side, w * s.Half * (0.25f + 0.85f * own)) + Vector3.Up * ((0.15f + (0.22f + 0.3f * own) * Math.Max(0f, dj)) * bs);
                EarthDust(p, (0.42f + 0.5f * Ease(Math.Min(1f, Math.Max(0f, dj) / 1.2f))) * bs * (0.8f + 0.4f * r3), dj, 1.7f + 0.8f * own, 0.24f, own, Powder.Lerp(Frost, 0.45f));
            }
            // Splinters of ice off its edges as it locks.
            if (k % 3 == 0)
            {
                float w = k % 2 == 0 ? 1f : -1f;
                Chips(Beside(s, f, side, w * s.Half) + Vector3.Up * (0.1f * bs), side * w, d, fx.Seed + (uint)k * 31u, 2, 1.5f, 0.055f * bs * _spellBig, fx, fx.Chip, Rime, false, 0.5f);
            }
        }
    }

    /// <summary>
    /// An ice bridge thawing: where each floe breaks away the water shows white, and where it goes under rings
    /// spread, a little spray jumps and a breath of mist hangs.
    /// </summary>
    private void IceThawing(in Fx fx, SpellRenderer.Shift s, float t, int n, Vector3 side)
    {
        float bs = ChunkMesher.BlockSize;
        float step = 2.4f * bs;
        int across = Math.Max(0, Mathf.FloorToInt(s.Half / step));
        n = Math.Max(2, n / 3);
        for (int k = 0; k < n; k++)
        for (int j = -across; j <= across; j++)
        {
            float f = (k + 0.5f) / n;
            uint seed = fx.Seed + (uint)(k * 97 + (j + 16) * 13);
            float r0 = Rand(seed, 1), r1 = Rand(seed, 2), r2 = Rand(seed, 3);
            var p = Beside(s, f + (r0 - 0.5f) / n, side, j * step + (r1 - 0.5f) * 0.6f * bs);
            // Only where there was ice.
            if (!s.Covers(p.X, p.Z)) continue;
            float d = SpellRenderer.Since(s, p.X, p.Z, t);
            if (d <= 0f) continue;
            var water = new Vector3(p.X, s.Level * bs - LowPolyMesher.WaterDrop * bs + 0.02f, p.Z);
            // Going under.
            float under = d - 0.5f * s.Move;
            Ripple(water, under, 1.3f, 0.4f * bs, (1.7f + 0.6f * r2) * bs, 0.34f);
            if ((k + j) % 2 == 0) Ripple(water, under - 0.35f, 1.1f, 0.3f * bs, 1.3f * bs, 0.2f);
            Spray(water, under - 0.05f, seed, N(4), 1.7f, 0.05f * bs * _spellBig, Foam);
            // A breath of mist where the ice was.
            if ((k + j) % 2 != 0)
                EarthDust(water + Vector3.Up * ((0.2f + 0.3f * d) * bs), (0.4f + 0.45f * Math.Min(1f, d)) * bs, d - 0.15f, 1.7f, 0.2f, r2, Powder.Lerp(Frost, 0.4f));
        }
    }

    /// <summary>
    /// Ground flooding: the swamp's light lies on it a moment before it gives (running the line from the caster, or
    /// out from the middle of a round pool), and where the water wells up through it rings spread and drops jump.
    /// </summary>
    private void FloodSinking(in Fx fx, SpellRenderer.Shift s, float t, Vector3 side)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        float run = Math.Max(0.05f, s.Wave), head = (t - s.Start + 0.05f) / run;
        if (head > 0f && head < 1.3f)
        {
            float f = head < 1f ? 1f : 1f - (head - 1f) / 0.3f;
            if (s.Radial)
            {
                var mid = (s.From + s.To) * 0.5f;
                mid.Y = GroundAt(mid.X, mid.Z, s.Level) + 0.03f;
                float radius = s.From.DistanceTo(s.To) * 0.5f;
                Ring(mid, radius * Math.Min(1f, head), With(tint, 0.7f * f), 0.12f, 0.7f, 0.45f);
                Lamp(mid + Vector3.Up * bs, tint, 1.3f * f, radius * 1.6f);
            }
            else
            {
                var lift = Vector3.Up * (0.06f * bs);
                var at = Beside(s, Math.Min(1f, head), side, 0f) + lift;
                Streak(Beside(s, Math.Max(0f, Math.Min(1f, head) - 0.3f), side, 0f) + lift, at, 0.22f * bs + 0.3f * s.Half, With(tint, 0.7f * f), 0.8f, 0.45f);
                Glow(at, 0.36f * bs + 0.3f * s.Half, With(tint, 0.7f * f), 0.9f, 1.6f, 0.5f);
                Lamp(at + Vector3.Up * (0.4f * bs), tint, 1.4f * f, 4.5f * bs);
            }
        }
        int count = s.Blocks.Count, n = Math.Min(count, Math.Max(4, N(Math.Min(count, 44))));
        for (int k = 0; k < n; k++)
        {
            var (bx, by, bz) = s.Blocks[(int)((long)k * count / n)];
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r2 = Rand(fx.Seed, 202 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            float x = (bx + 0.2f + 0.6f * r0) * bs, z = (bz + 0.2f + 0.6f * r1) * bs, top = (by + 1) * bs;
            float d = SpellRenderer.Since(s, x, z, t);
            // The swamp's light on it as it softens.
            if (d > -0.18f && d < 0.7f)
            {
                float g = Math.Min(1f, (d + 0.18f) / 0.1f) * (1f - Math.Max(0f, d) / 0.7f);
                Pool(new Vector3(x, top + 0.035f - Math.Max(0f, d) * 0.25f * bs, z), (0.8f + 0.4f * r2) * bs, With(tint, 0.34f * g), 0.3f, 1.5f, 0.4f);
            }
            // The water over it: rings where it welled up, and drops jumping.
            float wet = d - (SpellRenderer.WellsFrom + 0.36f) * s.Move - 0.2f * r2;
            if (wet <= 0f) continue;
            var on = new Vector3(x, top - LowPolyMesher.WaterDrop * bs - SpellRenderer.WaterDown(true, Math.Min(1f, d / Math.Max(0.01f, s.Move))) + 0.02f, z);
            if (k % 3 == 0) Ripple(on, wet - 0.5f * r1, 1.2f + 0.5f * r3, 0.2f * bs, (0.9f + 1.1f * r3) * bs, 0.3f);
            if (k % 6 == 4) Ripple(on, wet - 0.4f - 0.5f * r0, 1.1f, 0.2f * bs, (0.7f + 0.5f * r1) * bs, 0.2f);
            if (k % 2 == 0) Spray(on, wet - 0.1f * r3, fx.Seed + (uint)k * 17u, N(3), 1.4f, 0.045f * bs * _spellBig, Foam);
        }
    }

    /// <summary>A flood draining: rings close in on the last of the water, and the ground that comes up through it throws off drops and flecks of mud.</summary>
    private void FloodDraining(in Fx fx, SpellRenderer.Shift s, float t)
    {
        float bs = ChunkMesher.BlockSize;
        int count = s.Blocks.Count, n = Math.Min(count, Math.Max(4, N(Math.Min(count, 36))));
        for (int k = 0; k < n; k++)
        {
            var (bx, by, bz) = s.Blocks[(int)((long)k * count / n)];
            float r0 = Rand(fx.Seed, 200 + k * 7), r1 = Rand(fx.Seed, 201 + k * 7), r3 = Rand(fx.Seed, 203 + k * 7);
            float x = (bx + 0.2f + 0.6f * r0) * bs, z = (bz + 0.2f + 0.6f * r1) * bs, top = (by + 1) * bs;
            // The water going, all along the pool at once: a ring closing in on it as it falls away into its bed.
            float going = SpellRenderer.Draining(s, x, z, t), gone = 0.3f * SpellRenderer.DrainedBy * s.Move;
            if (going > 0f && going < gone && k % 2 == 0)
            {
                float f = going / gone;
                DustRing(new Vector3(x, top - LowPolyMesher.WaterDrop * bs - SpellRenderer.WaterDown(false, going / Math.Max(0.01f, s.Move)) + 0.02f, z),
                    Mathf.Lerp(1f, 0.25f, f) * bs, With(Foam, 0.26f * Math.Min(1f, going / 0.08f) * (1f - f * f)), 0.4f);
            }
            // The ground coming back up through the bed, each stretch in its turn: drops off it, and flecks of mud.
            float outOf = SpellRenderer.Since(s, x, z, t) - 0.35f * s.Move;
            if (outOf <= 0f) continue;
            var on = new Vector3(x, top + 0.03f, z);
            if (k % 2 == 0) Spray(on, outOf, fx.Seed + (uint)k * 17u, N(3), 1.2f, 0.04f * bs * _spellBig, Foam);
            else Chips(on, Vector3.Forward, outOf, fx.Seed + (uint)k * 31u, 2, 1.1f, 0.05f * bs * _spellBig, fx, fx.Dark, Darker(fx.Chip, 0.5f), true, 0.6f);
            // The wet of it, drying.
            if (outOf < 1.4f) Splat(on, (0.5f + 0.3f * r3) * bs, With(Darker(fx.Chip, 0.55f), 0.3f * (1f - outOf / 1.4f) * Math.Min(1f, _fade * 2f)), r3);
        }
    }

    /// <summary>
    /// Trees springing up: by magic, light gathers on the ground where each will break out and a ring of it runs out
    /// as it does, and motes of it rise round the tree as it grows; any tree throws the earth it breaks through, and
    /// sheds leaves as its crown opens.
    /// </summary>
    private void TreesGrowing(in Fx fx, SpellRenderer.Shift s, float t)
    {
        float bs = ChunkMesher.BlockSize;
        var tint = fx.Look.Tint;
        int lamps = 0;
        for (int k = 0; k < s.Trees.Count; k++)
        {
            var tree = s.Trees[k];
            float d = t - tree.Delay;
            if (d <= -0.3f) continue;
            uint seed = fx.Seed + (uint)k * 7919u;
            bool magic = tree.How != Sprout.Sapling;
            var foot = tree.Base;
            foot.Y = GroundAt(foot.X, foot.Z, s.Level);
            float u = Math.Clamp(d / Math.Max(0.01f, s.Move), 0f, 1f), rise = Math.Min(1f, SpellRenderer.Risen(u));
            if (magic)
            {
                // Light gathering where it will break out, and a ring of it running out over the ground as it does.
                if (d < 1f)
                {
                    float g = Math.Min(1f, (d + 0.3f) / 0.25f) * (1f - Math.Max(0f, d));
                    Pool(foot + Vector3.Up * 0.03f, 0.9f * bs + 0.15f * tree.Reach, With(tint, 0.6f * g), 0.4f, 1.5f, 0.45f);
                }
                if (d > 0f && d < 0.75f)
                    Ring(foot + Vector3.Up * 0.04f, (0.4f * bs + (0.5f * tree.Reach + 0.8f * bs) * Ease(d / 0.75f)), With(tint, 0.6f * (1f - d / 0.75f)), 0.14f, 0.6f, 0.4f);
                // Motes of it rising round the tree as it grows.
                if (d > 0f)
                    Motes(foot + Vector3.Up * (0.35f * tree.Height * rise + 0.2f * bs), d, seed, N(8), 0.45f * tree.Reach + 0.5f * bs, 0.075f * bs * _spellBig,
                        With(tint.Lerp(Colors.White, 0.3f), 0.85f), s.Move + 0.7f, 0.3f * tree.Height + 0.6f);
                if (d > 0f && d < s.Move && lamps++ < 3) Lamp(foot + Vector3.Up * (0.5f * tree.Height * rise + 0.4f * bs), tint, 1.2f * (1f - d / s.Move), 5f * bs);
            }
            if (d <= 0f) continue;
            // The earth it breaks through, thrown all round, and the dust of it.
            Chips(foot + Vector3.Up * (0.1f * bs), Vector3.Forward, d, seed, N(magic ? 6 : 3), 2.2f, 0.075f * bs * _spellBig, fx, fx.Chip, fx.Dark, true);
            EarthDust(foot + Vector3.Up * ((0.15f + 0.3f * d) * bs), (0.4f + 0.5f * Math.Min(1f, d / 0.6f)) * bs, d, 1.2f, 0.42f, tree.Own, DustTan.Lerp(fx.Chip, 0.3f));
            // Leaves shaken out of its crown as it opens: they come down rocking, and are gone before they land.
            float open = d - 0.45f * s.Move;
            if (open <= 0f) continue;
            var leaf = ChunkMesher.HorizonColor(tree.Leaf, 2);
            for (int j = 0; j < N(magic ? 8 : 5); j++)
            {
                float r0 = Rand(seed, j * 4 + 61), r1 = Rand(seed, j * 4 + 62), r2 = Rand(seed, j * 4 + 63), r3 = Rand(seed, j * 4 + 64);
                float since = open - 0.7f * r0, life = 1.6f + 0.8f * r3;
                if (since <= 0f || since >= life) continue;
                float turn = r1 * MathF.Tau, far = (0.3f + 0.75f * r2) * tree.Reach;
                var p = foot + new Vector3(Mathf.Cos(turn) * far, tree.Height * (0.55f + 0.35f * r3) - (0.5f + 0.5f * r2) * since - 0.5f * since * since, Mathf.Sin(turn) * far);
                if (p.Y < foot.Y + 0.02f) continue;
                p += new Vector3(Mathf.Sin(since * 5.2f + r0 * 9f), 0, Mathf.Cos(since * 4.1f + r1 * 9f)) * (0.12f * bs);
                float size = 0.1f * bs * _spellBig * (0.7f + 0.6f * r3) * Math.Min(1f, since / 0.1f) * Math.Min(1f, (life - since) / 0.35f);
                Flake(p, size, r2 > 0.5f ? leaf : Darker(leaf, 0.2f), since * (3.5f + 3f * r1) + r0 * 6f, seed + (uint)j);
            }
        }
    }
}
