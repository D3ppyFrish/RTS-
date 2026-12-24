using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What faction powers look like (the core's Units/PowerSystem.cs). While one comes down, everyone who sees the spot sees
/// a ring on the ground in the power's colour where it will land, beating faster as the moment comes, a glow filling it
/// from the middle out and a column of light over its middle. As it lands, a flash, a shockwave rolling out past the
/// edge, and each power's own look: the Hour of Legends' banner standing gold in a ring of light while it works; the
/// Beast-King's roar a ring of dust and red thrown out twice; the hive's brood bursting up in clods of earth; the forest's
/// leaves whirling green; the quake's dust and stones thrown up along its cracks; the swamp's spray; the night's dark
/// gathering (the pall itself is the smoke renderer's); the dream's drifting motes of fey light. With the power tool out,
/// the ring it would take follows the mouse.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>The player's controls, for the power tool's ring under the mouse.</summary>
    public PlayerControl? Control { get; set; }

    /// <summary>Ticks a power's landing is drawn for.</summary>
    private const float PowerLandTicks = 2.5f * Simulation.TicksPerSecond;

    /// <summary>The colour each power takes.</summary>
    internal static Color PowerColour(PowerKind kind) => kind switch
    {
        PowerKind.Legends => new Color(1f, 0.8f, 0.3f),
        PowerKind.Roar => new Color(0.95f, 0.3f, 0.15f),
        PowerKind.Brood => new Color(0.6f, 0.85f, 0.35f),
        PowerKind.Forest => new Color(0.35f, 0.95f, 0.45f),
        PowerKind.Quake => new Color(0.85f, 0.6f, 0.35f),
        PowerKind.Swamp => new Color(0.3f, 0.75f, 0.7f),
        PowerKind.Night => new Color(0.55f, 0.35f, 0.95f),
        PowerKind.Graves => new Color(0.72f, 0.45f, 1f),
        _ => new Color(1f, 0.6f, 0.95f),
    };

    private void DrawPowers()
    {
        var powers = _sim.Powers;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        _detail = 1f;
        foreach (var c in powers.Calls) DrawCall(c, now, bs);
        foreach (var c in powers.Ended) DrawCall(c, now, bs);
        // The ring the power would take, under the mouse with its tool out.
        if (Control != null && Control.Tool == PlayerControl.ToolMode.Power && powers.PowerOf(PlayerControl.LocalPlayer) is { } def
            && Control.MouseGround(out int mx, out int my, out int mz))
        {
            var col = PowerColour(def.Kind);
            bool ok = powers.CanCall(PlayerControl.LocalPlayer, mx, mz) == PowerResult.Ok;
            var p = new Vector3((mx + 0.5f) * bs, (my + 0.08f) * bs, (mz + 0.5f) * bs);
            float beat = 0.7f + 0.3f * Mathf.Sin(now * 0.4f);
            Ring(p, Reach(def) * bs, With(ok ? col : new Color(0.6f, 0.6f, 0.6f), 0.5f * beat), band: 0.05f, hot: 0.3f, body: 0.5f);
            Pool(p, Reach(def) * bs, With(col, ok ? 0.12f : 0.05f), hot: 0f, falloff: 0.8f, body: 0.4f);
        }
    }

    /// <summary>Columns a power reaches, as drawn: the quake's cracks reach their length.</summary>
    private static float Reach(PowerDef def) => def.Kind == PowerKind.Quake ? PowerSystem.CrackHalf : def.Radius;

    private void DrawCall(PowerSystem.Call c, float now, float bs)
    {
        if (!_fog.Sees(c.X, c.Z)) return;
        var col = PowerColour(c.Kind);
        float r = (c.Kind == PowerKind.Quake ? PowerSystem.CrackHalf : c.Radius) * bs;
        var p = new Vector3((c.X + 0.5f) * bs, (c.Y + 0.08f) * bs, (c.Z + 0.5f) * bs);
        uint seed = (uint)(c.Called * 7919 + c.Owner * 104729);
        if (!c.Landed)
        {
            float f = Math.Clamp((now - c.Called) / Math.Max(1f, c.Lands - c.Called), 0f, 1f);
            float beat = 0.6f + 0.4f * Mathf.Sin(now * (0.35f + 1.6f * f));
            // The edge, beating faster and hotter; the fill spreading from the middle; a column of light over it.
            Ring(p, r, With(col.Lerp(Colors.White, f * 0.5f), 0.55f + 0.4f * beat), band: 0.06f, hot: 0.3f + 0.5f * f, body: 0.6f);
            Ring(p, r * (1f - f), With(col, 0.4f + 0.4f * f), band: 0.1f, hot: 0.6f, body: 0.3f);
            Pool(p, r * (0.1f + 0.9f * f), With(col, 0.12f + 0.25f * f), hot: 0.1f, falloff: 1.2f, body: 0.5f);
            float tall = (3f + 9f * f) * bs;
            Streak(p, p + Vector3.Up * tall, (0.25f + 0.5f * f) * bs, With(col.Lerp(Colors.White, 0.4f), 0.35f + 0.5f * f), hot: 0.8f);
            Glow(p + Vector3.Up * tall, (0.6f + 1.2f * f) * bs, With(col, 0.4f + 0.5f * f), hot: 0.7f);
            // Motes drawn in to the middle as it gathers.
            int n = N(16);
            for (int j = 0; j < n; j++)
            {
                float a = j * Mathf.Tau / n + now * 0.03f + Rand(seed, j) * 0.6f;
                float d = r * (1f - ((now * 0.02f + Rand(seed, j + 50)) % 1f));
                var q = p + new Vector3(Mathf.Cos(a) * d, (0.3f + 1.5f * Rand(seed, j + 99)) * bs, Mathf.Sin(a) * d);
                Glow(q, 0.18f * bs, With(col, 0.7f * f + 0.2f), hot: 0.8f);
            }
            if (f > 0.85f) Lamp(p + Vector3.Up * (2f * bs), col, 2f * (f - 0.85f) / 0.15f, r * 1.5f);
            return;
        }
        float age = now - c.Lands;
        if (age >= 0 && age < PowerLandTicks)
        {
            float f = age / PowerLandTicks;
            if (age < 8) Lamp(p + Vector3.Up * bs, col.Lerp(Colors.White, 0.3f), 6f * (1 - age / 8f), r * 2.5f);
            Ring(p, r * (0.3f + 1.0f * f), With(col.Lerp(Colors.White, 0.5f * (1 - f)), 0.95f * (1 - f)), band: 0.1f, hot: 0.8f * (1 - f), body: 0.4f);
            if (c.Kind == PowerKind.Roar) Ring(p, r * (0.1f + 1.3f * Math.Max(0f, f - 0.2f)), With(col, 0.8f * (1 - f)), band: 0.08f, hot: 0.5f, body: 0.5f);
            DustRing(p, r * (0.4f + 0.8f * f), With(c.Kind is PowerKind.Quake or PowerKind.Roar or PowerKind.Brood or PowerKind.Graves ? Earth : col, 0.8f * (1 - f * f)), band: 0.35f);
            Pool(p, r, With(col, 0.4f * (1 - f)), hot: 0.2f, falloff: 1.3f, body: 0.6f);
            int n = N(c.Kind is PowerKind.Quake or PowerKind.Brood ? 28 : 18);
            for (int j = 0; j < n; j++)
            {
                float a = Rand(seed, j) * Mathf.Tau, d = r * Mathf.Sqrt(Rand(seed, j + 200));
                var at = p + new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                float rise = f * (2f + 3f * Rand(seed, j + 300)) * bs;
                switch (c.Kind)
                {
                    case PowerKind.Quake or PowerKind.Brood:
                        // Clods and stones thrown up and falling back, dust rolling over them.
                        float t = f * 2.5f, up = (3f + 3f * Rand(seed, j + 400)) * t - 4.9f * t * t;
                        if (up > -0.2f) Tumble(at + Vector3.Up * Math.Max(0f, up) * bs, 0.18f * bs, Earth.Darkened(0.2f * Rand(seed, j + 500)), t * 6f, seed + (uint)j);
                        Puff(at + Vector3.Up * (0.4f + f) * bs, (0.6f + 1.2f * f) * bs, With(Earth, 0.7f * (1 - f)), seed: j * 0.1f);
                        break;
                    case PowerKind.Forest:
                        Tumble(at + new Vector3(Mathf.Cos(a + f * 6f), 0, Mathf.Sin(a + f * 6f)) * bs + Vector3.Up * rise, 0.12f * bs, col.Darkened(0.3f * Rand(seed, j + 600)), f * 9f + j, seed + (uint)j, thin: 0.3f);
                        break;
                    case PowerKind.Swamp:
                        Puff(at + Vector3.Up * (0.3f + 0.8f * f) * bs, (0.4f + 0.7f * f) * bs, With(new Color(0.75f, 0.9f, 0.95f), 0.6f * (1 - f)), seed: j * 0.1f);
                        break;
                    case PowerKind.Night:
                        Puff(at + Vector3.Up * (0.5f + 2f * f) * bs, (0.8f + 1.4f * f) * bs, With(new Color(0.08f, 0.05f, 0.14f), 0.8f * (1 - f)), seed: j * 0.1f);
                        break;
                    default:
                        Glow(at + Vector3.Up * rise, 0.22f * bs, With(col, 0.9f * (1 - f)), hot: 0.8f);
                        break;
                }
            }
        }
        // While it works: the banner, standing gold in its ring of light; the dream's motes drifting down.
        if (c.Landed && now < c.Ends)
        {
            float beat = 0.75f + 0.25f * Mathf.Sin(now * 0.15f);
            if (c.Kind == PowerKind.Legends)
            {
                Ring(p, r, With(col, 0.35f * beat), band: 0.04f, hot: 0.4f, body: 0.4f);
                Ring(p, PowerSystem.BannerReach * bs, With(col, 0.5f * beat), band: 0.15f, hot: 0.5f, body: 0.5f);
                var team = UnitRenderer.TeamColors[c.Owner & 7];
                var foot = p + Vector3.Up * (0.1f * bs);
                Stick(foot + Vector3.Up * (2.2f * bs), Vector3.Up, 4.4f * bs, 0.16f * bs, new Color(0.45f, 0.3f, 0.15f));
                float wave = Mathf.Sin(now * 0.25f) * 0.15f;
                var side = new Vector3(Mathf.Cos(wave), 0, Mathf.Sin(wave));
                for (int k = 0; k < 4; k++)
                {
                    float sway = Mathf.Sin(now * 0.3f + k * 0.9f) * 0.12f * k;
                    Stick(foot + Vector3.Up * ((3.6f - 0.5f * k) * bs) + side * (0.7f * bs) + new Vector3(0, 0, sway * bs), side, 1.3f * bs, 0.45f * bs, k == 0 ? col : team);
                }
                Glow(foot + Vector3.Up * (4.6f * bs), 0.5f * bs, With(col, 0.8f * beat), hot: 0.9f);
            }
            else if (c.Kind == PowerKind.Roar || c.Kind == PowerKind.Night)
                Ring(p, r, With(col, 0.2f * beat), band: 0.03f, hot: 0.3f, body: 0.3f);
        }
    }
}
