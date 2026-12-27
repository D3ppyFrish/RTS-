using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// The mana spells cast at a stroke (see <see cref="CastWatch"/>), drawn from the first gesture to the last spark. A
/// thrown spell (the Fey's enchanted sleep, Clan Kage's blinding dark and curse of ruin): a circle of the spell's light
/// turning on the ground under the caster and its light gathering at the staff as it draws back, a flash as it throws,
/// a bolt arcing to the mark with a trail, and where it lands a flash that lights the ground, a shock ring running out
/// as far as the spell reaches and what the spell is made of: fey glitter drifting down over the sleepers, the light
/// drawn in and swallowed by a dark that billows out, violet sigils and motes climbing the cursed walls. A rune of
/// warding: the staff driven down, a line of gold running along the ground to the spot, the rune's ring racing out and
/// a column of gold going up. A glamour: rings of pale light rising round the caster and each illusion flashing in
/// with mirror-bright shards. A shadow step: the dark sucked in where they went and a shadow racing along the ground,
/// then bursting out round each of them where they came out. What lies on the ground after (the swirl, the pall, the
/// rune, the motes: <see cref="SmokeRenderer"/>) swells as the spell lands. Nothing here is part of the game state.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>The colours of the mana spells.</summary>
    private static readonly Color SleepLight = new(1f, 0.62f, 0.9f), SleepDust = new(0.75f, 1f, 0.8f), DarkEdge = new(0.62f, 0.3f, 1f),
        HexLight = new(0.78f, 0.32f, 1f), WardGold = new(1f, 0.8f, 0.32f), GlamourLight = new(0.85f, 0.88f, 1f), StepShadow = new(0.5f, 0.22f, 0.9f);

    /// <summary>Casts drawn so far (frames with one in view), for <c>print</c>.</summary>
    private long _castsDrawn;

    /// <summary>Draws the mana spells cast in the last few seconds.</summary>
    private void DrawCasts(double now)
    {
        if (_spells == null) return;
        var casts = _spells.Casts.Casts;
        bool any = false;
        for (int k = 0; k < casts.Count; k++)
        {
            var c = casts[k];
            float t = (float)((now - c.Tick) / Simulation.TicksPerSecond);
            if (t < 0f || t > CastWatch.KeepSeconds) continue;
            if (!SeesSpot(c.From) && !SeesSpot(c.To)) continue;
            any = true;
            _fade = Math.Clamp((CastWatch.KeepSeconds - t) / 0.8f, 0f, 1f);
            _detail = _eye.DistanceSquaredTo(c.To) > 45f * 45f ? 0.5f : 1f;
            uint seed = Mix((uint)c.Tick * 2654435761u ^ (uint)c.Caster * 40503u);
            switch (c.Kind)
            {
                case CastWatch.Kind.Sleep: Thrown(c, t, seed, SleepLight); SleepLands(c, t - CastWatch.LandsAfter(c.Kind), seed); break;
                case CastWatch.Kind.Darkness: Thrown(c, t, seed, DarkEdge); DarkLands(c, t - CastWatch.LandsAfter(c.Kind), seed); break;
                case CastWatch.Kind.Curse: Thrown(c, t, seed, HexLight); CurseLands(c, t - CastWatch.LandsAfter(c.Kind), seed); break;
                case CastWatch.Kind.Ward: WardCarved(c, t, seed); break;
                case CastWatch.Kind.Glamour: GlamourWoven(c, t, seed); break;
                case CastWatch.Kind.Step: ShadowStepped(c, t, seed); break;
            }
        }
        if (any) _castsDrawn++;
        _detail = 1f;
        _fade = 1f;
    }

    private bool SeesSpot(Vector3 p)
    {
        float bs = ChunkMesher.BlockSize;
        return _fog.Sees(Mathf.FloorToInt(p.X / bs), Mathf.FloorToInt(p.Z / bs));
    }

    /// <summary>Where the caster's staff is now, or over its head if it is not drawn close enough to have one.</summary>
    private Vector3 StaffOf(CastWatch.Cast c)
    {
        if (_units != null && _units.WeaponTip(c.Caster, out var tip)) return tip;
        float bs = ChunkMesher.BlockSize;
        int i = _sim.Units.IndexOf(c.Caster);
        var at = i >= 0 ? new Vector3(_sim.Units.X[i].ToFloat(), _sim.Units.Y[i], _sim.Units.Z[i].ToFloat()) * bs : c.From;
        return at + Vector3.Up * (1.5f * bs);
    }

    /// <summary>Where the caster stands now, on the ground.</summary>
    private Vector3 FeetOf(CastWatch.Cast c)
    {
        float bs = ChunkMesher.BlockSize;
        int i = _sim.Units.IndexOf(c.Caster);
        var at = i >= 0 ? new Vector3(_sim.Units.X[i].ToFloat(), _sim.Units.Y[i], _sim.Units.Z[i].ToFloat()) * bs : c.From;
        return at + Vector3.Up * Lift;
    }

    /// <summary>
    /// The circle of the spell under the caster's feet: a sight turning on the ground and a ring round it, coming up
    /// with the cast and going out after it.
    /// </summary>
    private void CasterCircle(CastWatch.Cast c, float t, Color tint, float lasts)
    {
        if (t > lasts) return;
        float bs = ChunkMesher.BlockSize;
        var feet = FeetOf(c);
        float up = Ease(Math.Min(1f, t / 0.12f)), f = up * (1f - Seg01(t, lasts * 0.55f, lasts));
        Reticle(feet, 0.95f * bs * (0.6f + 0.4f * up), t * 3.2f, With(tint, 0.85f * f), 0.14f, 0.28f, 0.7f, 0.6f);
        Ring(feet, 1.25f * bs * (0.7f + 0.3f * up), With(tint, 0.6f * f), 0.08f, 0.6f, 0.5f);
        Pool(feet, 1.1f * bs, With(tint, 0.35f * f), 0.3f);
    }

    private static float Seg01(float x, float a, float b) => Math.Clamp((x - a) / (b - a), 0f, 1f);

    /// <summary>
    /// A spell thrown at its mark: the light gathering at the staff as the caster draws back, the flash of the throw,
    /// the bolt arcing to the mark and the flash, the light and the shock ring where it lands.
    /// </summary>
    private void Thrown(CastWatch.Cast c, float t, uint seed, Color tint)
    {
        float bs = ChunkMesher.BlockSize;
        float release = CastWatch.Release, land = release + CastWatch.Flight;
        var staff = StaffOf(c);
        CasterCircle(c, t, tint, 1.2f);
        if (t < release)
        {
            // Drawing back: the light swelling at the staff, motes of it pulled in from round about.
            float g = t / release;
            Glow(staff, (0.25f + 0.55f * g) * bs, With(tint, 0.35f + 0.4f * g), g, 1.8f, 1.2f);
            Glint(staff, 0.7f * bs * g, With(tint.Lerp(Colors.White, 0.5f), 0.7f * g), t * 6f);
            for (int k = 0; k < N(8); k++)
            {
                var d = new Vector3(Rand(seed, 200 + k) - 0.5f, Rand(seed, 210 + k) - 0.3f, Rand(seed, 220 + k) - 0.5f).Normalized();
                float far = (1f - g) * (1f - g) * (1.4f + 0.6f * Rand(seed, 230 + k)) * bs;
                Glow(staff + d * far, 0.07f * bs, With(tint, g), 0.9f, 1.5f);
            }
            Lamp(staff, tint, 1.5f * g, 4f * bs);
            return;
        }
        // The throw: a flash at the staff.
        float since = t - release;
        if (since < 0.18f)
        {
            float f = 1f - since / 0.18f;
            Glow(staff, 0.85f * bs * (0.6f + 0.4f * f), With(tint, 0.8f * f), 0.9f, 1.6f, 0.8f);
            Glint(staff, 1.6f * bs * f, With(tint.Lerp(Colors.White, 0.5f), f), seed % 7);
        }
        var from = c.From + Vector3.Up * (1.5f * bs);
        float length = from.DistanceTo(c.To);
        float arc = 0.6f * bs + 0.12f * length;
        Vector3 Path(float s) => from.Lerp(c.To, s) + Vector3.Up * (4f * arc * s * (1f - s));
        if (t < land)
        {
            // In flight: a hot head with the spell's light round it, its trail, and sparks shed behind.
            float s = since / CastWatch.Flight;
            var head = Path(s);
            Glow(head, 0.9f * bs, With(tint, 0.45f), 0f, 1.8f, 1.5f);
            Glow(head, 0.38f * bs, With(tint, 0.95f), 1f, 1.2f, 1f);
            Glint(head, 0.9f * bs, With(tint.Lerp(Colors.White, 0.4f), 0.7f), t * 9f);
            Streak(Path(Math.Max(0f, s - 0.45f)), head, 0.5f * bs, With(tint, 0.7f), 0.6f, 1.2f);
            for (int k = 0; k < N(6); k++)
            {
                float at = s - 0.1f * (k + 1);
                if (at <= 0f) break;
                var q = Path(at) + new Vector3(Rand(seed, 240 + k) - 0.5f, Rand(seed, 250 + k) - 0.7f, Rand(seed, 260 + k) - 0.5f) * (0.5f * bs * (s - at) * 4f);
                Glow(q, 0.08f * bs, With(tint, 1f - (s - at) * 2.5f), 0.9f, 1.5f);
            }
            Lamp(head, tint, 2.2f, 5f * bs);
            return;
        }
        // Landed: the flash, the light thrown over the ground and the shock ring running out as far as it reaches.
        float a = t - land;
        var g0 = new Vector3(c.To.X, c.To.Y + Lift, c.To.Z);
        float r = Math.Max(c.Reach, 1.2f * bs);
        if (a < 0.25f)
        {
            float f = 1f - a / 0.25f;
            Glow(c.To + Vector3.Up * (0.6f * bs), r * (0.6f + 0.5f * (1f - f)), With(tint, 0.7f * f), 0.3f, 1.5f, 1.2f);
            Glint(c.To + Vector3.Up * (0.6f * bs), r * 1.2f * f, With(tint.Lerp(Colors.White, 0.5f), f), seed % 5);
        }
        if (a < 0.7f) Lamp(c.To + Vector3.Up * bs, tint, 6f * (1f - a / 0.7f), r * 3f);
        if (a < 0.9f)
        {
            float f = a / 0.9f;
            Ring(g0, r * (0.15f + 1.0f * Ease(f)), With(tint, 0.8f * (1f - f)), 0.22f - 0.12f * f, 0.7f, 1.2f);
            Ring(g0, r * (0.1f + 0.75f * Ease(Math.Min(1f, f * 1.4f))), With(Colors.White, 0.4f * (1f - f)), 0.06f, 1f, 0f);
        }
        Shards(c.To + Vector3.Up * (0.4f * bs), a, seed, N(10), 5.5f, 0.08f * bs, With(tint, 1f), 0.5f);
    }

    /// <summary>An enchanted sleep landed <paramref name="a"/> seconds ago: fey glitter drifting down over the sleepers, twinkling out.</summary>
    private void SleepLands(CastWatch.Cast c, float a, uint seed)
    {
        if (a < 0f) return;
        float bs = ChunkMesher.BlockSize, r = c.Reach;
        var g = new Vector3(c.To.X, c.To.Y + Lift, c.To.Z);
        Pool(g, r * 1.05f, With(SleepLight, 0.28f * _fade * Math.Min(1f, a / 0.3f)), 0.15f);
        for (int k = 0; k < N(22); k++)
        {
            float r0 = Rand(seed, 300 + k), r1 = Rand(seed, 330 + k), r2 = Rand(seed, 360 + k);
            float turn = r0 * MathF.Tau + a * (0.4f + 0.3f * r2), far = r * Mathf.Sqrt(r1);
            // Each speck its own drop: falling from over the heads, swaying as it comes.
            float fall = Mathf.PosMod(a * (0.35f + 0.25f * r2) + r1, 1f);
            var q = new Vector3(c.To.X + Mathf.Cos(turn) * far, c.To.Y + (2.6f - 2.3f * fall) * bs, c.To.Z + Mathf.Sin(turn) * far);
            float twinkle = Math.Max(0f, Mathf.Sin(a * (7f + 4f * r0) + r2 * 20f));
            float rise = Math.Min(1f, a / 0.25f) * _fade * (1f - fall * 0.5f);
            Glint(q, 0.22f * bs * (0.5f + 0.5f * twinkle), With(k % 3 == 0 ? SleepDust : SleepLight, rise * (0.35f + 0.65f * twinkle)), r0 * 3f + a);
        }
        // Soft rings of it settling, one after another.
        for (int k = 0; k < 2; k++)
        {
            float f = Mathf.PosMod(a / 1.6f + k * 0.5f, 1f);
            Ring(g, r * (0.3f + 0.7f * f), With(SleepLight, 0.35f * (1f - f) * _fade), 0.1f, 0.4f, 0.4f);
        }
    }

    /// <summary>A pall of darkness landed <paramref name="a"/> seconds ago: the light drawn in and swallowed, and the dark billowing out with a violet edge.</summary>
    private void DarkLands(CastWatch.Cast c, float a, uint seed)
    {
        if (a < 0f) return;
        float bs = ChunkMesher.BlockSize, r = c.Reach;
        var g = new Vector3(c.To.X, c.To.Y + Lift, c.To.Z);
        // Drawn in: a violet ring shrinking onto the middle, then gone.
        if (a < 0.5f) Halo(c.To + Vector3.Up * bs, r * (1.2f - 1.1f * Ease(a / 0.5f)), With(DarkEdge, 0.8f * (1f - a / 0.5f)), 0.18f, 0.6f, 0.6f);
        // The dark rolling out over the ground, its edge lit violet as it goes.
        float out_ = Ease(Math.Min(1f, a / 0.9f));
        for (int k = 0; k < N(14); k++)
        {
            float r0 = Rand(seed, 400 + k), r1 = Rand(seed, 420 + k);
            float turn = (k + r0) * MathF.Tau / 14f, far = r * (0.15f + 0.85f * out_) * (0.6f + 0.4f * r1);
            var q = new Vector3(c.To.X + Mathf.Cos(turn) * far, c.To.Y + (0.4f + 0.9f * r1 * out_) * bs, c.To.Z + Mathf.Sin(turn) * far);
            Puff(q, (0.6f + 0.5f * r0) * bs * (0.5f + 0.5f * out_), With(Night, 0.85f * _fade * (1f - 0.5f * Seg01(a, 1.5f, 3.5f))), r0);
        }
        if (a < 1.2f)
        {
            float f = a / 1.2f;
            GroundArc(g, Vector3.Right, r * (0.3f + 0.8f * Ease(f)), With(DarkEdge, 0.7f * (1f - f)), 1f, 0.12f, 0.6f, 0.4f);
        }
        // Violet sparks of what light it caught, guttering out in it.
        Motes(g + Vector3.Up * (0.3f * bs), a, seed, N(10), r * 0.8f, 0.07f * bs, With(DarkEdge, 0.9f * _fade), 2.2f, 0.4f);
    }

    /// <summary>A curse of ruin landed on its building <paramref name="a"/> seconds ago: sigils round its foot and violet motes climbing its walls.</summary>
    private void CurseLands(CastWatch.Cast c, float a, uint seed)
    {
        if (a < 0f) return;
        var b = _sim.Buildings.Get(c.Building);
        if (b == null) return;
        float bs = ChunkMesher.BlockSize;
        var foot = new Vector3((b.X + b.MaxX + 1) * 0.5f * bs, b.Y * bs + Lift, (b.Z + b.MaxZ + 1) * 0.5f * bs);
        float r = c.Reach * 1.25f, high = Math.Max(2, b.Shape.Height) * bs;
        float up = Ease(Math.Min(1f, a / 0.4f)), f = up * _fade;
        Reticle(foot, r * (0.8f + 0.2f * up), -a * 0.9f, With(HexLight, 0.75f * f), 0.08f, 0.22f, 0.7f, 0.5f);
        Ring(foot, r * 1.12f, With(HexLight, 0.5f * f), 0.05f, 0.6f, 0.4f);
        // Motes climbing the walls, thick at first.
        for (int k = 0; k < N(16); k++)
        {
            float r0 = Rand(seed, 500 + k), r1 = Rand(seed, 520 + k);
            float turn = r0 * MathF.Tau, climb = Mathf.PosMod(a * (0.5f + 0.4f * r1) + r1, 1f);
            var q = foot + new Vector3(Mathf.Cos(turn) * c.Reach * 1.05f, climb * high * 1.2f, Mathf.Sin(turn) * c.Reach * 1.05f);
            Glow(q, 0.12f * bs, With(HexLight, f * (1f - climb)), 0.8f, 1.5f, 0.4f);
        }
        if (a < 0.6f) Lamp(foot + Vector3.Up * (high * 0.5f), HexLight, 3f * (1f - a / 0.6f), r * 3f);
    }

    /// <summary>A rune of warding carved <paramref name="t"/> seconds ago: the staff driven down, gold running to the spot, the ring racing out and a column of gold going up.</summary>
    private void WardCarved(CastWatch.Cast c, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize, lands = CastWatch.LandsAfter(c.Kind);
        var staff = StaffOf(c);
        CasterCircle(c, t, WardGold, 1.0f);
        if (t < lands)
        {
            float g = t / lands;
            Glow(staff, (0.3f + 0.4f * g) * bs, With(WardGold, 0.6f * g), g, 1.8f, 1f);
            Lamp(staff, WardGold, 1.5f * g, 4f * bs);
            return;
        }
        float a = t - lands, r = c.Reach;
        var feet = FeetOf(c);
        var g0 = new Vector3(c.To.X, c.To.Y + Lift, c.To.Z);
        // The line of gold along the ground from the staff's foot to the rune, racing there and fading.
        if (a < 0.8f)
        {
            float run = Ease(Math.Min(1f, a / 0.15f)), f = 1f - Seg01(a, 0.3f, 0.8f);
            var head = feet.Lerp(g0, run);
            StreakOn(_lights, feet, head + Vector3.Up * 0.02f, 0.3f * bs, With(WardGold, 0.9f * f), 0.8f);
            StreakOn(_puffs, feet, head, 0.3f * bs, With(WardGold, 0.4f * f), 0f);
            Glint(head + Vector3.Up * (0.2f * bs), 0.6f * bs * f, With(Colors.White, f), a * 8f);
        }
        float hit = a - 0.15f;
        if (hit < 0f) return;
        // The rune taking: its ring racing out to the edge of what it wards, a column of gold, sparks.
        if (hit < 0.6f)
        {
            float f = hit / 0.6f;
            Ring(g0, r * (0.1f + 0.95f * Ease(f)), With(WardGold, 0.9f * (1f - f)), 0.18f, 0.8f, 0.9f);
            Streak(g0, g0 + Vector3.Up * ((2f + 4f * Ease(f)) * bs), 0.9f * bs * (1f - f), With(WardGold, 0.75f * (1f - f)), 0.8f, 0.5f);
        }
        if (hit < 0.25f)
        {
            float f = 1f - hit / 0.25f;
            Glow(g0 + Vector3.Up * (0.5f * bs), r * 0.7f, With(WardGold, 0.6f * f), 0.5f, 1.6f, 0.8f);
            Glint(g0 + Vector3.Up * (0.5f * bs), r * f, With(Colors.White, f), seed % 5);
        }
        if (hit < 0.8f) Lamp(g0 + Vector3.Up * bs, WardGold, 5f * (1f - hit / 0.8f), r * 3f);
        // A bright point at each quarter of the ring, flaring as the ring reaches it.
        for (int q = 0; q < 4; q++)
        {
            float turn = q * MathF.PI * 0.5f + MathF.PI * 0.25f, f = Math.Max(0f, 1f - Math.Abs(hit - 0.35f) / 0.3f);
            Glint(g0 + new Vector3(Mathf.Cos(turn) * r, 0.25f * bs, Mathf.Sin(turn) * r), 0.7f * bs * f, With(WardGold, f), hit * 4f);
        }
        Shards(g0 + Vector3.Up * (0.2f * bs), hit, seed, N(10), 4.5f, 0.07f * bs, With(WardGold, 1f), 0.55f);
        Motes(g0, hit, seed, N(10), r * 0.8f, 0.07f * bs, With(WardGold, 0.95f * _fade), 2.4f, 0.7f);
    }

    /// <summary>A glamour woven <paramref name="t"/> seconds ago: rings rising round the caster and each illusion flashing into being.</summary>
    private void GlamourWoven(CastWatch.Cast c, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize;
        var staff = StaffOf(c);
        var feet = FeetOf(c);
        CasterCircle(c, t, GlamourLight, 1.4f);
        // Rings of pale light going up round the caster, one after another.
        for (int k = 0; k < 3; k++)
        {
            float s = t - 0.12f * k;
            if (s < 0f || s > 0.9f) continue;
            float f = s / 0.9f;
            Ring(feet + Vector3.Up * (f * 2.4f * bs), (1.1f - 0.4f * f) * bs, With(k == 1 ? Charm : GlamourLight, 0.8f * (1f - f)), 0.12f, 0.7f, 0.4f);
        }
        if (t < 0.5f)
        {
            float g = Math.Min(1f, t / 0.3f) * (1f - Seg01(t, 0.3f, 0.5f));
            Glow(staff, 0.6f * bs, With(GlamourLight, 0.7f * g), 0.8f, 1.6f, 0.6f);
            Glint(staff, 1.2f * bs * g, With(Colors.White, g), t * 5f);
            Lamp(staff, GlamourLight, 2f * g, 5f * bs);
        }
        // The illusions: each a flash, a shimmer standing up through it and shards like broken glass.
        for (int k = 0; k < c.Spots.Count; k++)
        {
            float s = t - 0.25f - 0.07f * k;
            if (s < 0f) continue;
            var p = c.Spots[k];
            var mid = p + Vector3.Up * (0.8f * bs);
            uint own = seed + (uint)k * 977u;
            // A thread of light from the caster's staff to where it comes.
            if (s < 0.2f) Streak(staff, staff.Lerp(mid, Ease(s / 0.2f)), 0.15f * bs, With(GlamourLight, 0.8f), 0.8f, 0.3f);
            if (s < 0.35f)
            {
                float f = 1f - s / 0.35f;
                Glow(mid, 0.9f * bs, With(GlamourLight, 0.8f * f), 0.8f, 1.6f, 0.6f);
                Glint(mid, 1.4f * bs * f, With(Colors.White, f), own % 7);
                Streak(p, p + Vector3.Up * (2.4f * bs), 0.6f * bs * f, With(Charm, 0.6f * f), 0.7f, 0.3f);
            }
            Shards(mid, s, own, N(7), 3.6f, 0.06f * bs, With(GlamourLight, 1f), 0.45f, 3f, false);
            Motes(p + Vector3.Up * (0.1f * bs), s, own, N(5), 0.5f * bs, 0.06f * bs, With(Charm, 0.9f * _fade), 1.6f, 0.9f);
        }
    }

    /// <summary>A shadow step made <paramref name="t"/> seconds ago: the dark sucked in where they went, a shadow racing along the ground, and bursting out round each where they came out.</summary>
    private void ShadowStepped(CastWatch.Cast c, float t, uint seed)
    {
        float bs = ChunkMesher.BlockSize;
        var from = c.From + Vector3.Up * Lift;
        var to = c.To + Vector3.Up * Lift;
        // Where they went: a ring of violet shrinking in on the spot and the dark drawn after it.
        if (t < 0.45f)
        {
            float f = t / 0.45f;
            Halo(from + Vector3.Up * (0.8f * bs), (1.6f - 1.5f * Ease(f)) * bs, With(StepShadow, 0.85f * (1f - f)), 0.2f, 0.5f, 0.6f);
            for (int k = 0; k < N(8); k++)
            {
                float turn = (k + Rand(seed, 600 + k)) * MathF.Tau / 8f, far = (1.8f * (1f - Ease(f))) * bs;
                Puff(from + new Vector3(Mathf.Cos(turn) * far, (0.5f + 0.6f * Rand(seed, 610 + k)) * bs, Mathf.Sin(turn) * far), 0.45f * bs * (1f - f * 0.5f),
                    With(Night, 0.8f * (1f - f)), k);
            }
        }
        // The shadow racing along the ground from one to the other, low and fast.
        float run = Seg01(t, 0.05f, 0.3f);
        if (t < 0.6f && run > 0f)
        {
            float f = 1f - Seg01(t, 0.3f, 0.6f);
            var head = from.Lerp(to, Ease(run));
            var tail = from.Lerp(to, Ease(Math.Max(0f, run - 0.35f)));
            StreakOn(_puffs, tail + Vector3.Up * (0.3f * bs), head + Vector3.Up * (0.3f * bs), 0.9f * bs, With(Night, 0.75f * f), 0f);
            Streak(tail + Vector3.Up * (0.35f * bs), head + Vector3.Up * (0.35f * bs), 0.35f * bs, With(StepShadow, 0.8f * f), 0.4f);
        }
        // Where they came out: each bursting up out of a puff of dark with a violet flash.
        float a = t - 0.28f;
        if (a < 0f) return;
        var spots = c.Spots.Count > 0 ? c.Spots : new[] { c.To };
        for (int k = 0; k < spots.Count; k++)
        {
            var p = spots[k] + Vector3.Up * Lift;
            uint own = seed + (uint)k * 131u;
            if (a < 0.3f)
            {
                float f = 1f - a / 0.3f;
                Glow(p + Vector3.Up * (0.7f * bs), 0.9f * bs, With(StepShadow, 0.7f * f), 0.5f, 1.6f, 0.8f);
                if (k == 0) Glint(p + Vector3.Up * (0.7f * bs), 1.3f * bs * f, With(DarkEdge.Lerp(Colors.White, 0.3f), f), own % 5);
            }
            if (a < 0.7f) Ring(p, (0.3f + 1.4f * Ease(a / 0.7f)) * bs, With(StepShadow, 0.7f * (1f - a / 0.7f)), 0.18f, 0.4f, 0.8f);
            for (int j = 0; j < N(5); j++)
            {
                float turn = (j + Rand(own, 700 + j)) * MathF.Tau / 5f, far = (0.3f + 1.2f * Ease(Math.Min(1f, a / 0.8f))) * bs;
                Puff(p + new Vector3(Mathf.Cos(turn) * far, (0.4f + 0.5f * a) * bs, Mathf.Sin(turn) * far), (0.45f + 0.15f * a) * bs,
                    With(Night, 0.75f * (1f - Seg01(a, 0.4f, 1.6f))), j);
            }
        }
        if (a < 0.5f) Lamp(to + Vector3.Up * bs, StepShadow, 2.5f * (1f - a / 0.5f), 6f * bs);
    }
}
