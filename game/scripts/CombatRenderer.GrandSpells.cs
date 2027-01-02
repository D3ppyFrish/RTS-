using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What grand spells look like (the core's Units/GrandSpellSystem.cs). While a caster channels one, a circle of runes in the
/// spell's colour turns under its feet, light winds up round it into its raised staff and a beam goes up from it into the
/// sky; over the spot everyone sees the ring where it will land, a turning sigil inside it and a column of light coming down
/// to meet the ground, all beating faster as the moment comes. If the caster is cut down the light bursts apart and the ring
/// goes out. As it lands, a flash and a shockwave, then each spell's own look while it works: meteors falling burning out of
/// the sky on slanting trails and bursting where they land; storm clouds over the ring and jagged bolts striking, arcs
/// jumping through the water; a green cloud of acid with drops falling and the ground fizzing; the old wood's ring of
/// leaves (the roots themselves are the snares' renderer's); the great rune's circles and glyphs turning gold on the ground
/// with its own glinting under it; a blood-red sigil turning over each marked enemy; trolls bursting out of the earth and
/// the Wild Hunt flashing out of silver light; and the reaping's souls streaming out of the struck to the caster. With the
/// grand spell tool out, the ring it would take follows the mouse. Nothing here is part of the game state.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>Frames a grand spell was drawn in (for scripted tests).</summary>
    public static long GrandSpellsDrawn { get; private set; }

    /// <summary>Ticks a meteor takes to fall out of the sky, as drawn.</summary>
    private const float MeteorFall = 18f;
    /// <summary>Ticks a meteor's or a bolt's landing is drawn for.</summary>
    private const float StrikeShow = 24f;

    /// <summary>The colour each grand spell takes.</summary>
    internal static Color GrandColour(GrandSpellKind kind) => kind switch
    {
        GrandSpellKind.Meteors => new Color(1f, 0.55f, 0.18f),
        GrandSpellKind.Beasts => new Color(0.9f, 0.4f, 0.2f),
        GrandSpellKind.Acid => new Color(0.6f, 1f, 0.25f),
        GrandSpellKind.Grasp => new Color(0.4f, 0.9f, 0.35f),
        GrandSpellKind.Rune => new Color(1f, 0.82f, 0.38f),
        GrandSpellKind.Storm => new Color(0.6f, 0.85f, 1f),
        GrandSpellKind.Mark => new Color(1f, 0.15f, 0.2f),
        GrandSpellKind.Hunt => new Color(0.82f, 0.9f, 1f),
        _ => new Color(0.65f, 0.4f, 1f),
    };

    private void DrawGrandSpells()
    {
        var g = _sim.GrandSpells;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        _detail = 1f;
        bool any = false;
        foreach (var r in g.Rituals) any |= DrawRitual(r, now, bs);
        foreach (var r in g.Ended) any |= DrawRitual(r, now, bs);
        if (g.Any) DrawMarks(now, bs);
        if (any) GrandSpellsDrawn++;
        // The ring it would take, under the mouse with its tool out.
        if (Control != null && Control.Tool == PlayerControl.ToolMode.GrandSpell && g.SpellOf(PlayerControl.LocalPlayer) is { } def
            && Control.MouseGround(out int mx, out int my, out int mz))
        {
            var col = GrandColour(def.Kind);
            bool ok = g.CanCast(PlayerControl.LocalPlayer, mx, mz) == GrandSpellResult.Ok;
            var p = new Vector3((mx + 0.5f) * bs, (my + 0.08f) * bs, (mz + 0.5f) * bs);
            float beat = 0.7f + 0.3f * Mathf.Sin(now * 0.4f);
            Ring(p, def.Radius * bs, With(ok ? col : new Color(0.6f, 0.6f, 0.6f), 0.5f * beat), band: 0.05f, hot: 0.3f, body: 0.5f);
            Reticle(p, def.Radius * 0.55f * bs, now * 0.02f, With(ok ? col : new Color(0.6f, 0.6f, 0.6f), 0.35f), band: 0.08f);
            Pool(p, def.Radius * bs, With(col, ok ? 0.12f : 0.05f), hot: 0f, falloff: 0.8f, body: 0.4f);
            // And the caster that would lead it, ringed.
            int c = g.CasterFor(PlayerControl.LocalPlayer, mx, mz);
            if (c >= 0) Ring(Body(c, 0.08f), 1.3f * bs, With(col, 0.7f * beat), band: 0.15f, hot: 0.6f, body: 0.5f);
        }
    }

    /// <summary>True if it drew anything of the ritual.</summary>
    private bool DrawRitual(GrandSpellSystem.Ritual r, float now, float bs)
    {
        bool seesSpot = _fog.Sees(r.X, r.Z), seesCaster = _fog.Sees(r.CasterX, r.CasterZ);
        if (!seesSpot && !seesCaster) return false;
        var col = GrandColour(r.Kind);
        var p = new Vector3((r.X + 0.5f) * bs, (r.Y + 0.08f) * bs, (r.Z + 0.5f) * bs);
        float rad = r.Radius * bs;
        uint seed = (uint)(r.Started * 7919 + r.Owner * 104729 + 13);
        int ci = _sim.Units.IndexOf(r.Caster);
        var foot = ci >= 0 ? Body(ci, 0.08f) : new Vector3((r.CasterX + 0.5f) * bs, (r.CasterY + 0.08f) * bs, (r.CasterZ + 0.5f) * bs);
        if (r.Broken)
        {
            // Cut down: the light it held bursts apart and the ring goes out.
            float a = now - r.Ends;
            if (a < 0 || a > 30) return false;
            float f = a / 30f;
            if (seesCaster)
            {
                Glow(foot + Vector3.Up * (2f * bs), (0.8f + 2f * f) * bs, With(col, 0.9f * (1 - f)), hot: 0.9f);
                Shards(foot + Vector3.Up * (2f * bs), a / Simulation.TicksPerSecond, seed, N(18), 5f, 0.12f * bs, With(col, 1f - f), 1.5f, fall: 2f);
                if (a < 6) Lamp(foot + Vector3.Up * (2f * bs), col, 3f * (1 - a / 6f), 8f * bs);
            }
            if (seesSpot) Ring(p, rad * (1f + 0.2f * f), With(col, 0.5f * (1 - f)), band: 0.05f, hot: 0.2f, body: 0.4f);
            return true;
        }
        if (!r.Landed)
        {
            float f = Math.Clamp((now - r.Started) / Math.Max(1f, r.Lands - r.Started), 0f, 1f);
            float beat = 0.6f + 0.4f * Mathf.Sin(now * (0.3f + 1.8f * f));
            if (seesCaster)
            {
                // The circle of runes turning under the caster, the light winding up into its staff, the beam into the sky.
                Ring(foot, (1.4f + 0.4f * f) * bs, With(col, 0.6f + 0.3f * beat), band: 0.12f, hot: 0.6f, body: 0.5f);
                Reticle(foot, (1.0f + 0.3f * f) * bs, now * 0.08f, With(col.Lerp(Colors.White, 0.3f), 0.7f), band: 0.14f, open: 0.25f);
                Sweep(foot, 1.7f * bs, -now * 0.05f, With(col, 0.4f + 0.3f * f), half: 0.25f);
                var staff = foot + Vector3.Up * (2.4f * bs);
                Glow(staff, (0.35f + 0.6f * f) * bs * (0.85f + 0.15f * beat), With(col.Lerp(Colors.White, 0.4f), 0.75f + 0.25f * f), hot: 0.9f);
                Streak(staff, staff + Vector3.Up * ((6f + 18f * f) * bs), (0.12f + 0.3f * f) * bs, With(col, 0.3f + 0.5f * f), hot: 0.9f);
                int n = N(14);
                for (int j = 0; j < n; j++)
                {
                    float a = j * Mathf.Tau / n + now * 0.12f + Rand(seed, j) * 0.5f;
                    float up = (now * 0.03f + Rand(seed, j + 40)) % 1f;
                    float d = (1.8f - 1.4f * up) * bs;
                    Glow(foot + new Vector3(Mathf.Cos(a) * d, up * 2.4f * bs, Mathf.Sin(a) * d), 0.12f * bs, With(col, 0.8f), hot: 0.9f);
                }
                Lamp(staff, col, 0.8f + 2f * f, (4f + 6f * f) * bs);
            }
            if (seesSpot)
            {
                // The ring where it will land, a sigil turning in it, a column of light coming down to meet the ground.
                Ring(p, rad, With(col.Lerp(Colors.White, f * 0.5f), 0.55f + 0.4f * beat), band: 0.05f, hot: 0.3f + 0.5f * f, body: 0.6f);
                Reticle(p, rad * 0.6f, now * (0.01f + 0.04f * f), With(col, 0.3f + 0.4f * f), band: 0.06f, open: 0.2f);
                Reticle(p, rad * 0.35f, -now * (0.02f + 0.05f * f), With(col, 0.3f + 0.4f * f), band: 0.08f, open: 0.35f);
                Pool(p, rad * (0.15f + 0.85f * f), With(col, 0.1f + 0.25f * f), hot: 0.1f, falloff: 1.2f, body: 0.5f);
                float top = (28f - 20f * f) * bs;
                Streak(p + Vector3.Up * top, p + Vector3.Up * (top + 10f * bs), (0.3f + 0.6f * f) * bs, With(col, 0.2f + 0.6f * f), hot: 0.8f);
                if (f > 0.8f) Lamp(p + Vector3.Up * (2f * bs), col, 3f * (f - 0.8f) / 0.2f, rad * 1.5f);
            }
            return true;
        }
        if (!seesSpot) return false;
        float age = now - r.Lands;
        if (age >= 0 && age < 40)
        {
            float f = age / 40f;
            if (age < 8) Lamp(p + Vector3.Up * bs, col.Lerp(Colors.White, 0.3f), 7f * (1 - age / 8f), rad * 2.5f);
            Ring(p, rad * (0.2f + 1.1f * f), With(col.Lerp(Colors.White, 0.5f * (1 - f)), 0.95f * (1 - f)), band: 0.1f, hot: 0.8f * (1 - f), body: 0.4f);
            Pool(p, rad, With(col, 0.35f * (1 - f)), hot: 0.2f, falloff: 1.3f, body: 0.6f);
            Streak(p, p + Vector3.Up * (20f * bs), (1.2f * (1 - f)) * bs, With(col.Lerp(Colors.White, 0.5f), 0.8f * (1 - f)), hot: 0.9f);
        }
        float left = r.Ends - now;
        float fade = Math.Clamp(left / 20f, 0f, 1f);
        switch (r.Kind)
        {
            case GrandSpellKind.Meteors: DrawMeteors(r, now, bs, seed); break;
            case GrandSpellKind.Storm: DrawStorm(r, now, bs, p, rad, seed, fade); break;
            case GrandSpellKind.Acid: DrawAcid(r, now, bs, p, rad, seed, fade, col); break;
            case GrandSpellKind.Grasp:
                if (left > 0) Ring(p, rad, With(col, 0.25f * fade), band: 0.04f, hot: 0.3f, body: 0.4f);
                if (age < 30) DrawLeaves(p, rad, age / 30f, seed, col);
                break;
            case GrandSpellKind.Rune: DrawRune(r, now, bs, p, rad, seed, fade, col); break;
            case GrandSpellKind.Mark:
                if (left > 0) Ring(p, rad, With(col, 0.2f * fade), band: 0.03f, hot: 0.4f, body: 0.3f);
                break;
            case GrandSpellKind.Beasts or GrandSpellKind.Hunt: DrawMade(r, age, bs, seed, col); break;
            case GrandSpellKind.Reaping: DrawReaping(r, age, bs, p, foot, seed, col); break;
        }
        return true;
    }

    /// <summary>Each meteor: falling burning on its slanting trail, then bursting where it lands.</summary>
    private void DrawMeteors(GrandSpellSystem.Ritual r, float now, float bs, uint seed)
    {
        var fire = new Color(1f, 0.55f, 0.15f);
        for (int k = 0; k < r.Strikes.Count; k++)
        {
            var s = r.Strikes[k];
            float t = now - s.Tick;
            if (t < -MeteorFall || t > StrikeShow) continue;
            var at = new Vector3((s.X + 0.5f) * bs, s.Y * bs, (s.Z + 0.5f) * bs);
            if (t < 0)
            {
                // Coming down out of the sky on a slant, a trail of fire and smoke behind it.
                float f = 1f + t / MeteorFall;
                var from = at + new Vector3(10f, 34f, -7f) * bs;
                var head = from.Lerp(at, f * f);
                var back = head + (from - at).Normalized() * (4f * bs);
                Streak(back, head, 0.7f * bs, With(fire, 0.85f), hot: 0.9f);
                Glow(head, 0.9f * bs, With(new Color(1f, 0.85f, 0.5f), 1f), hot: 1f);
                Glow(head, 1.8f * bs, With(fire, 0.5f), hot: 0.6f);
                for (int j = 0; j < 3; j++)
                    Puff(head + (from - at).Normalized() * ((2f + 2f * j) * bs), (0.6f + 0.4f * j) * bs, With(new Color(0.25f, 0.2f, 0.18f), 0.4f), seed: k + j * 0.3f);
                if (f > 0.7f) Lamp(head, fire, 2f, 8f * bs);
                continue;
            }
            float g = t / StrikeShow;
            if (t < 5) Lamp(at + Vector3.Up * bs, fire, 6f * (1 - t / 5f), 12f * bs);
            Glow(at + Vector3.Up * (0.5f * bs), (1.5f + 2f * g) * bs, With(new Color(1f, 0.8f, 0.4f), 0.9f * (1 - g)), hot: 1f);
            Ring(at, (0.5f + 3.5f * g) * bs, With(fire, 0.8f * (1 - g)), band: 0.15f, hot: 0.7f, body: 0.5f);
            DustRing(at, (1f + 3f * g) * bs, With(Earth, 0.7f * (1 - g * g)), band: 0.4f);
            int n = N(10);
            for (int j = 0; j < n; j++)
            {
                float a = Rand(seed + (uint)k * 31u, j) * Mathf.Tau, sp = 2f + 3f * Rand(seed + (uint)k * 31u, j + 20);
                float tt = t / Simulation.TicksPerSecond * 1.6f, up = (4f + 2f * Rand(seed, j + 40)) * tt - 4.9f * tt * tt;
                if (up < -0.2f) continue;
                var q = at + new Vector3(Mathf.Cos(a) * sp * tt, Math.Max(0f, up), Mathf.Sin(a) * sp * tt) * bs;
                Tumble(q, 0.2f * bs, j % 3 == 0 ? fire : Earth.Darkened(0.3f * Rand(seed, j + 60)), tt * 8f, seed + (uint)(k * 17 + j));
            }
            Puff(at + Vector3.Up * ((0.6f + 1.5f * g) * bs), (1f + 2f * g) * bs, With(new Color(0.3f, 0.26f, 0.22f), 0.6f * (1 - g)), seed: k * 0.7f);
        }
    }

    /// <summary>Clouds over the ring, jagged bolts striking down out of them, and arcs jumping through the water.</summary>
    private void DrawStorm(GrandSpellSystem.Ritual r, float now, float bs, Vector3 p, float rad, uint seed, float fade)
    {
        var cloud = new Color(0.2f, 0.22f, 0.28f);
        var bolt = new Color(0.8f, 0.92f, 1f);
        if (now < r.Ends)
        {
            int n = N(10);
            for (int j = 0; j < n; j++)
            {
                float a = Rand(seed, j) * Mathf.Tau, d = rad * Mathf.Sqrt(Rand(seed, j + 10));
                Billow(p + new Vector3(Mathf.Cos(a + now * 0.004f) * d, 16f * bs, Mathf.Sin(a + now * 0.004f) * d), (3f + 2f * Rand(seed, j + 20)) * bs, With(cloud, 0.7f * fade), seed: j * 0.4f);
            }
        }
        var u = _sim.Units;
        for (int k = 0; k < r.Strikes.Count; k++)
        {
            var s = r.Strikes[k];
            if (s.X < 0) continue;
            float t = now - s.Tick;
            if (t < 0 || t > 8) continue;
            var at = new Vector3((s.X + 0.5f) * bs, (s.Y + 1f) * bs, (s.Z + 0.5f) * bs);
            var top = at + new Vector3(Rand(seed, k) * 4f - 2f, 16f, Rand(seed, k + 5) * 4f - 2f) * bs;
            float flick = t < 2 ? 1f : (t % 2 < 1 ? 0.6f : 0.25f);
            var prev = top;
            const int Segs = 7;
            for (int j = 1; j <= Segs; j++)
            {
                float f = j / (float)Segs;
                var q = top.Lerp(at, f);
                if (j < Segs) q += new Vector3(Rand(seed + (uint)k * 13u, j) - 0.5f, 0f, Rand(seed + (uint)k * 13u, j + 9) - 0.5f) * (2.2f * bs);
                Streak(prev, q, 0.18f * bs, With(bolt, flick), hot: 1f);
                prev = q;
            }
            Glow(at, 1.2f * bs, With(bolt, 0.9f * flick), hot: 1f);
            Ring(at + Vector3.Down * (0.9f * bs), (0.5f + t * 0.3f) * bs, With(bolt, 0.8f * (1 - t / 8f)), band: 0.15f, hot: 0.8f);
            if (t < 3) Lamp(at, bolt, 7f * (1 - t / 3f), 14f * bs);
            // The arcs it runs on to those wading near.
            foreach (int id in r.Struck)
            {
                int i = u.IndexOf(id);
                if (i < 0 || !_fog.Shows(i)) continue;
                var b = Body(i, 0.4f);
                if (b.DistanceSquaredTo(at) > (GrandSpellSystem.ConductReach + 1) * (GrandSpellSystem.ConductReach + 1) * bs * bs) continue;
                var mid = at.Lerp(b, 0.5f) + new Vector3(Rand(seed, k + id) - 0.5f, 0.3f, Rand(seed, k + id + 3) - 0.5f) * bs;
                Streak(at + Vector3.Down * (0.6f * bs), mid, 0.08f * bs, With(bolt, 0.8f * flick), hot: 1f);
                Streak(mid, b, 0.08f * bs, With(bolt, 0.8f * flick), hot: 1f);
            }
        }
    }

    /// <summary>The acid cloud over the ring, drops falling out of it, the ground fizzing green and the burnt fizzing.</summary>
    private void DrawAcid(GrandSpellSystem.Ritual r, float now, float bs, Vector3 p, float rad, uint seed, float fade, Color col)
    {
        if (now >= r.Ends) return;
        var murk = new Color(0.35f, 0.5f, 0.12f);
        Pool(p, rad, With(col, 0.18f * fade), hot: 0.1f, falloff: 1f, body: 0.6f);
        int n = N(12);
        for (int j = 0; j < n; j++)
        {
            float a = Rand(seed, j) * Mathf.Tau, d = rad * 0.9f * Mathf.Sqrt(Rand(seed, j + 10));
            Billow(p + new Vector3(Mathf.Cos(a - now * 0.006f) * d, 9f * bs, Mathf.Sin(a - now * 0.006f) * d), (2.5f + 1.5f * Rand(seed, j + 20)) * bs, With(murk, 0.65f * fade), seed: j * 0.3f);
        }
        int drops = N(40);
        for (int j = 0; j < drops; j++)
        {
            float a = Rand(seed, j + 100) * Mathf.Tau, d = rad * Mathf.Sqrt(Rand(seed, j + 200));
            float fall = (now * 0.06f + Rand(seed, j + 300)) % 1f;
            var top = p + new Vector3(Mathf.Cos(a) * d, (8.5f - 8.5f * fall) * bs, Mathf.Sin(a) * d);
            Streak(top + Vector3.Up * (0.6f * bs), top, 0.06f * bs, With(col, 0.8f * fade), hot: 0.7f);
            if (fall > 0.92f) Glow(top, 0.25f * bs, With(col, 0.7f * fade), hot: 0.8f);
        }
        var u = _sim.Units;
        foreach (int id in r.Struck)
        {
            int i = u.IndexOf(id);
            if (i < 0 || !_fog.Shows(i) || u.Corroded[i] <= 0) continue;
            var b = Body(i, 1f);
            Puff(b + Vector3.Up * (0.3f + (now * 0.05f % 1f)) * bs, 0.5f * bs, With(col, 0.4f), seed: id * 0.1f);
            Glow(b, 0.6f * bs, With(col, 0.35f + 0.2f * Mathf.Sin(now * 0.7f + id)), hot: 0.6f);
        }
    }

    /// <summary>Leaves whirling out over the ring as the old wood wakes.</summary>
    private void DrawLeaves(Vector3 p, float rad, float f, uint seed, Color col)
    {
        float bs = ChunkMesher.BlockSize;
        int n = N(30);
        for (int j = 0; j < n; j++)
        {
            float a = Rand(seed, j) * Mathf.Tau + f * 5f, d = rad * Mathf.Sqrt(Rand(seed, j + 200)) * (0.3f + 0.7f * f);
            var at = p + new Vector3(Mathf.Cos(a) * d, (0.5f + 3f * f * Rand(seed, j + 300)) * bs, Mathf.Sin(a) * d);
            Tumble(at, 0.14f * bs, col.Darkened(0.35f * Rand(seed, j + 600)), f * 12f + j, seed + (uint)j, thin: 0.3f);
        }
    }

    /// <summary>The great rune's circles and glyphs on the ground, turning gold, and a glint over each of its own under it.</summary>
    private void DrawRune(GrandSpellSystem.Ritual r, float now, float bs, Vector3 p, float rad, uint seed, float fade, Color col)
    {
        if (now >= r.Ends) return;
        float beat = 0.75f + 0.25f * Mathf.Sin(now * 0.15f);
        float grow = Math.Clamp((now - r.Lands) / 16f, 0f, 1f);
        var blue = new Color(0.55f, 0.8f, 1f);
        Ring(p, rad, With(col, 0.6f * beat * fade), band: 0.035f, hot: 0.6f, body: 0.5f);
        Ring(p, rad * 0.86f, With(col, 0.45f * beat * fade), band: 0.03f, hot: 0.5f, body: 0.5f);
        Reticle(p, rad * 0.72f * grow, now * 0.004f, With(col, 0.5f * fade), band: 0.05f, open: 0.15f);
        Reticle(p, rad * 0.45f * grow, -now * 0.007f, With(blue, 0.45f * fade), band: 0.07f, open: 0.3f);
        Emblem(p, rad * 0.22f * grow, With(col, 0.6f * beat * fade));
        Pool(p, rad, With(col, 0.1f * fade), hot: 0.05f, falloff: 0.7f, body: 0.4f);
        const int Glyphs = 8;
        for (int k = 0; k < Glyphs; k++)
        {
            float a = k * Mathf.Tau / Glyphs + now * 0.004f;
            var g = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (rad * 0.93f);
            Emblem(g, 0.7f * bs * grow, With(k % 2 == 0 ? col : blue, (0.55f + 0.35f * Mathf.Sin(now * 0.2f + k)) * fade));
        }
        var u = _sim.Units;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != r.Owner || u.Hp[i] <= 0 || !_fog.Shows(i) || !_sim.GrandSpells.Within(r, i)) continue;
            Glint(Body(i, 1.2f), 0.5f * bs, With(col, (0.4f + 0.3f * Mathf.Sin(now * 0.3f + u.Id[i])) * fade), now * 0.05f);
        }
    }

    /// <summary>A blood-red sigil turning over each enemy marked for death by a Mark of a Thousand Blades.</summary>
    private void DrawMarks(float now, float bs)
    {
        var g = _sim.GrandSpells;
        var u = _sim.Units;
        var col = GrandColour(GrandSpellKind.Mark);
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !g.Marked(i) || !_fog.Shows(i)) continue;
            var over = Body(i, 2.6f);
            float beat = 0.7f + 0.3f * Mathf.Sin(now * 0.4f + u.Id[i]);
            Reticle(over, 0.45f * bs, now * 0.1f, With(col, 0.85f * beat), band: 0.22f, open: 0.25f, hot: 0.8f);
            Glow(over, 0.3f * bs, With(col, 0.6f * beat), hot: 0.9f);
            Ring(Body(i, 0.06f), 0.7f * bs, With(col, 0.45f * beat), band: 0.18f, hot: 0.6f);
        }
    }

    /// <summary>The made coming out: trolls bursting up in clods of earth, huntsmen flashing out of silver light and mist.</summary>
    private void DrawMade(GrandSpellSystem.Ritual r, float age, float bs, uint seed, Color col)
    {
        if (age < 0 || age > 36) return;
        float f = age / 36f;
        var u = _sim.Units;
        bool hunt = r.Kind == GrandSpellKind.Hunt;
        for (int k = 0; k < r.Made.Count; k++)
        {
            int i = u.IndexOf(r.Made[k]);
            if (i < 0 || !_fog.Shows(i)) continue;
            var at = Body(i, 0.1f);
            if (hunt)
            {
                Glow(at + Vector3.Up * (1.2f * bs), (1.5f * (1 - f) + 0.4f) * bs, With(col, 0.9f * (1 - f)), hot: 1f);
                Motes(at + Vector3.Up * bs, age / Simulation.TicksPerSecond, seed + (uint)k, N(10), 1.4f * bs, 0.1f * bs, With(col, 1f - f), 1.8f, rise: 0.8f);
                Puff(at + Vector3.Up * (0.4f * bs), (1.2f + 1.5f * f) * bs, With(new Color(0.75f, 0.82f, 0.95f), 0.45f * (1 - f)), seed: k * 0.5f);
                if (age < 6) Lamp(at + Vector3.Up * bs, col, 3f * (1 - age / 6f), 7f * bs);
            }
            else
            {
                DustRing(at, (0.8f + 2.5f * f) * bs, With(Earth, 0.8f * (1 - f)), band: 0.4f);
                int n = N(12);
                for (int j = 0; j < n; j++)
                {
                    float a = Rand(seed + (uint)k * 7u, j) * Mathf.Tau, sp = 1.5f + 2.5f * Rand(seed + (uint)k * 7u, j + 30);
                    float tt = age / Simulation.TicksPerSecond * 1.8f, up = (5f + 2f * Rand(seed, j + 50)) * tt - 4.9f * tt * tt;
                    if (up < -0.2f) continue;
                    Tumble(at + new Vector3(Mathf.Cos(a) * sp * tt, Math.Max(0f, up), Mathf.Sin(a) * sp * tt) * bs, 0.22f * bs, Earth.Darkened(0.3f * Rand(seed, j)), tt * 7f, seed + (uint)(j + k * 19));
                }
                Puff(at + Vector3.Up * ((0.5f + f) * bs), (1f + 1.5f * f) * bs, With(Earth, 0.6f * (1 - f)), seed: k * 0.3f);
            }
        }
    }

    /// <summary>Souls torn out of the struck streaming up and in to the caster, and a dark mist where the dead rise.</summary>
    private void DrawReaping(GrandSpellSystem.Ritual r, float age, float bs, Vector3 p, Vector3 foot, uint seed, Color col)
    {
        if (age < 0 || age > 50) return;
        var u = _sim.Units;
        var to = foot + Vector3.Up * (2.4f * bs);
        int k = 0;
        foreach (int id in r.Struck)
        {
            k++;
            int i = u.IndexOf(id);
            Vector3 from;
            if (i >= 0) from = Body(i, 1.2f);
            else from = p; // gone: from the ring's middle
            float t = Math.Clamp((age - Rand(seed, k) * 10f) / 32f, 0f, 1f);
            if (t <= 0f || t >= 1f) continue;
            // Up out of the body, then curving in to the caster.
            var mid = from.Lerp(to, 0.5f) + Vector3.Up * (5f * bs);
            var a = from.Lerp(mid, t);
            var b = mid.Lerp(to, t);
            var q = a.Lerp(b, t);
            Glow(q, 0.35f * bs, With(col.Lerp(Colors.White, 0.3f), 0.9f), hot: 1f);
            var a2 = from.Lerp(mid, Math.Max(0f, t - 0.08f));
            var b2 = mid.Lerp(to, Math.Max(0f, t - 0.08f));
            Streak(a2.Lerp(b2, Math.Max(0f, t - 0.08f)), q, 0.15f * bs, With(col, 0.6f), hot: 0.8f);
        }
        if (age < 20) Glow(to, (0.8f + 0.6f * age / 20f) * bs, With(col, 0.8f), hot: 1f);
        foreach (int id in r.Made)
        {
            int i = u.IndexOf(id);
            if (i < 0 || !_fog.Shows(i) || age > 30) continue;
            Puff(Body(i, 0.5f), (0.8f + age / 20f) * bs, With(new Color(0.15f, 0.08f, 0.2f), 0.7f * (1 - age / 30f)), seed: id * 0.2f);
        }
    }
}
