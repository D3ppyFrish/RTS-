using System;
using System.Collections.Generic;
using Godot;

namespace Rts.Game;

/// <summary>
/// The air over an ooze burning away (the core's <c>CombatSystem.Oozes.cs</c>: fire and magic boil it off whole): steam
/// blowing out of it in jets and rolling up off its back, little flames running over it as it dries, sparks going up as its
/// crust cracks, and a thread of black smoke off what is left. The jelly itself is <see cref="OozeRenderer"/>'s.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>How long (seconds) the last smoke of one stands over the place.</summary>
    private const float BoiledSmoke = 4.2f;

    private static readonly Color SteamPale = new(0.90f, 0.95f, 0.84f), SteamGreen = new(0.62f, 0.76f, 0.40f);

    private readonly Dictionary<int, (Vector3 At, float Size, float Born)> _boils = new();
    private readonly List<int> _boiled = new();
    private int _steamed;

    /// <summary>The oozes as drawn: what this draws the steam and fire of.</summary>
    public OozeRenderer? Oozes { get; set; }

    /// <summary>For scripted tests: oozes whose burning away was drawn in steam and sparks.</summary>
    public string DescribeOozes() => $"ooze_steamed={_steamed}";

    private void DrawOozes()
    {
        if (Oozes == null) return;
        foreach (var (at, age, size, id) in Oozes.Boiling)
            if (!_boils.ContainsKey(id))
            {
                _boils[id] = (at, size, _time - age);
                _steamed++;
            }
        foreach (var (id, (at, size, born)) in _boils)
        {
            float t = _time - born;
            if (t < 0f || t > BoiledSmoke) { _boiled.Add(id); continue; }
            uint seed = (uint)(id * 7919 + 77);
            _detail = _eye.DistanceSquaredTo(at) > 45f * 45f ? 0.5f : 1f;
            Boil(at, size, t, seed);
        }
        _detail = 1f;
        foreach (int id in _boiled) _boils.Remove(id);
        _boiled.Clear();
    }

    private void Boil(Vector3 at, float size, float t, uint seed)
    {
        const float Dry = JellyBody.BoilSeconds;
        float big = size / 0.6f, hot = Mathf.SmoothStep(0f, 0.25f, t) * (1f - Mathf.SmoothStep(Dry * 0.75f, Dry * 1.25f, t));
        // Off the whole of its back, green to begin with and then white.
        Cloud(at + Vector3.Up * (0.5f * size), t, seed, N((int)(7 + 9 * big)), 0.7f * size, 0.5f * size, 0.95f, 0.22f * size, 1.0f * size + 0.1f, 1.7f, 0.5f, SteamGreen, SteamPale, 1.1f);
        // Jets of it, through one split in its skin after another.
        int jets = N((int)(3 + 3 * big));
        for (int k = 0; k < jets; k++)
        {
            float own = t - (0.1f + 1.15f * (k + Rand(seed, 300 + k)) / jets);
            if (own is < 0f or > 0.7f) continue;
            float turn = Rand(seed, 310 + k) * MathF.Tau, lean = 0.35f + 0.75f * Rand(seed, 320 + k);
            var way = new Vector3(Mathf.Cos(turn) * lean, 1f, Mathf.Sin(turn) * lean).Normalized();
            var from = at + new Vector3(Mathf.Cos(turn) * 0.55f, 0.75f, Mathf.Sin(turn) * 0.55f) * size;
            for (int n = 0; n < 6; n++)
            {
                float u = own - 0.045f * n;
                if (u is < 0f or > 0.5f) continue;
                float w = u / 0.5f;
                Puff(from + way * (1.5f * big + 0.6f) * (1f - Mathf.Exp(-4.5f * u)) + _wind * (0.4f * u * w) + Vector3.Up * (0.25f * w), (0.05f + 0.2f * w) * (0.5f + 0.6f * big), Lit(SteamPale, 0.55f * (1f - w)), n + k);
            }
        }
        // Flames, low over it, as soon as the wet has gone out of its skin.
        if (hot > 0f)
        {
            int tongues = N((int)(4 + 6 * big));
            for (int k = 0; k < tongues; k++)
            {
                float beat = _time * 3.1f + Rand(seed, 400 + k) * 5f, u = beat - MathF.Floor(beat);
                int turnOf = (int)MathF.Floor(beat) * 31 + k;
                float turn = Rand(seed, 410 + turnOf) * MathF.Tau, r = Mathf.Sqrt(Rand(seed, 420 + turnOf)) * size * 0.85f;
                float low = 1f - 0.75f * Mathf.SmoothStep(0.4f, Dry, t);
                var p = at + new Vector3(Mathf.Cos(turn) * r, (1f - r * r / (size * size * 1.6f)) * 1.1f * size * low + 0.03f, Mathf.Sin(turn) * r);
                float a = hot * Mathf.Sin(u * MathF.PI) * Mathf.SmoothStep(0.05f, 0.45f, t);
                var fire = Ember.Lerp(FireRed, u);
                Streak(p, p + Vector3.Up * (0.10f + 0.22f * u) * (0.5f + 0.7f * big) + _wind * 0.05f, 0.075f * (0.5f + 0.7f * big) * (1.1f - u), With(fire, 0.85f * a), 0.8f, 0.5f);
            }
            Glow(at + Vector3.Up * (0.4f * size), 1.5f * size, With(Ember, 0.28f * hot), 0.1f);
            Lamp(at + Vector3.Up * (0.6f * size + 0.2f), Ember, 1.6f * hot * (0.85f + 0.15f * Mathf.Sin(_time * 23f + seed)), 1.6f + 2.4f * size);
        }
        // Sparks, thrown up as the crust splits and carried off on the heat.
        int sparks = N((int)(10 + 16 * big));
        for (int k = 0; k < sparks; k++)
        {
            float life = 0.6f + 0.9f * Rand(seed, 500 + k), own = t - (0.35f + 1.35f * Rand(seed, 540 + k));
            if (own < 0f || own > life) continue;
            float w = own / life, turn = Rand(seed, 580 + k) * MathF.Tau, r = size * 0.7f * Mathf.Sqrt(Rand(seed, 620 + k));
            float sway = 0.09f * Mathf.Sin(own * 7f + k);
            var p = at + new Vector3(Mathf.Cos(turn) * r + sway, 0.3f * size + (1.5f * own - 0.35f * own * own) * (0.6f + 0.7f * Rand(seed, 660 + k)), Mathf.Sin(turn) * r + sway) + _wind * (0.7f * own * w);
            Glow(p, 0.022f + 0.012f * Rand(seed, 700 + k), With(Ember.Lerp(FireRed, w), (1f - w) * (0.65f + 0.35f * Mathf.Sin(own * 31f + k))), 0.9f, 1.4f, 0.5f);
        }
        // Black smoke off the crust that is left, thinning to a thread.
        float s = t - 0.75f * Dry;
        if (s > 0f)
            for (int k = 0; k < N(9); k++)
            {
                float rise = Mathf.PosMod(s * 0.62f + k / 9f, 1f), born = s - rise / 0.62f;
                if (born < 0f) continue;
                float left = 1f - Mathf.SmoothStep(0f, BoiledSmoke - 0.75f * Dry - 0.8f, born);
                var p = at + Vector3.Up * (0.1f + 1.35f * rise) + new Vector3(Mathf.Sin(rise * 6f + k), 0f, Mathf.Cos(rise * 5f + k)) * (0.07f * rise) + _wind * (0.6f * rise * rise);
                Puff(p, (0.06f + 0.24f * rise) * (0.6f + 0.5f * big), Lit(SmokeBlack.Lerp(SmokeGrey, rise), 0.5f * left * Math.Min(1f, rise * 8f) * (1f - rise)), k * 1.7f);
            }
    }
}
