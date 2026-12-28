using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

/// <summary>
/// What a boss brought down throws up (its fall itself is drawn by UnitRenderer.BossFalls.cs): as it goes over, its
/// shadow spreading on the ground it will land on; as it lands, a flash, a shock ring racing out over the ground, a
/// wall of dust rolling out from all along it and the ground thrown up round it in clods and chips, and the camera
/// jolted (the Camera shake option); then, as it lies, what it is made of: a stone giant crumbling into rubble and
/// dust, the dragon smouldering with embers going up, the hydra in a slick of swamp water and venom mist, the cave
/// wyrm's crystal light going out, a treant shedding leaves, the bone colossus coming apart, the shadow oni going up in
/// dark smoke. A colossus's dust is drawn by CombatRenderer.Colossi.cs along the strip the core lands it on; here it
/// gets the rest. Looks only: nothing here is part of the game.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>Seconds the dust of a boss's landing is drawn for, and those its debris lies for.</summary>
    private const float BossDustSeconds = 3.2f, BossDebrisSeconds = 4f;

    private int _bossDust, _bossJolts;

    /// <summary>For <c>print</c>: bosses brought down so far and landed, those drawn landing last frame, and who was moved by one.</summary>
    public string DescribeBossFalls() =>
        $"boss_felled={_units?.BossesFelled ?? 0} boss_falls={_units?.BossFalls.Count ?? 0} boss_dust={_bossDust} boss_jolts={_bossJolts} " +
        $"boss_rocked={_units?.BossRocked ?? 0} boss_cheered={_units?.BossCheered ?? 0}";

    /// <summary>Its dust, and its debris (two shades), by what it is made of.</summary>
    private static (Color Dust, Color A, Color B) FallColours(UnitRenderer.FallKind kind) => kind switch
    {
        UnitRenderer.FallKind.Stone => (new Color(0.64f, 0.62f, 0.58f, 1f), new Color(0.5f, 0.49f, 0.47f, 1f), new Color(0.38f, 0.37f, 0.36f, 1f)),
        UnitRenderer.FallKind.Iron => (new Color(0.6f, 0.56f, 0.5f, 1f), new Color(0.42f, 0.4f, 0.4f, 1f), new Color(0.7f, 0.45f, 0.22f, 1f)),
        UnitRenderer.FallKind.Fire => (new Color(0.5f, 0.45f, 0.4f, 1f), new Color(0.35f, 0.18f, 0.12f, 1f), new Color(0.55f, 0.46f, 0.36f, 1f)),
        UnitRenderer.FallKind.Swamp => (new Color(0.45f, 0.5f, 0.36f, 1f), new Color(0.3f, 0.27f, 0.18f, 1f), new Color(0.36f, 0.45f, 0.24f, 1f)),
        UnitRenderer.FallKind.Crystal => (new Color(0.55f, 0.5f, 0.6f, 1f), new Color(0.72f, 0.55f, 1f, 1f), new Color(0.4f, 0.36f, 0.42f, 1f)),
        UnitRenderer.FallKind.Bone => (new Color(0.66f, 0.63f, 0.55f, 1f), new Color(0.88f, 0.85f, 0.76f, 1f), new Color(0.5f, 0.44f, 0.36f, 1f)),
        UnitRenderer.FallKind.Wood => (new Color(0.55f, 0.5f, 0.4f, 1f), new Color(0.4f, 0.3f, 0.2f, 1f), new Color(0.32f, 0.5f, 0.22f, 1f)),
        UnitRenderer.FallKind.Shadow => (new Color(0.3f, 0.27f, 0.34f, 1f), new Color(0.2f, 0.18f, 0.24f, 1f), new Color(0.48f, 0.3f, 0.62f, 1f)),
        _ => (new Color(0.6f, 0.54f, 0.44f, 1f), new Color(0.45f, 0.36f, 0.26f, 1f), new Color(0.36f, 0.42f, 0.24f, 1f)),
    };

    private void DrawBossFalls(float alpha)
    {
        _bossDust = 0;
        if (_units == null || _units.BossFalls.Count == 0) return;
        float bs = ChunkMesher.BlockSize;
        foreach (var f in _units.BossFalls)
        {
            float t = _units.SinceFall(f, alpha), age = t - f.Lands;
            if (!_fog.Sees((int)MathF.Floor(f.MidX), (int)MathF.Floor(f.MidZ))) continue;
            int level = (int)MathF.Floor(f.Ground + 0.01f);
            var dir = new Vector3(f.DirX, 0, f.DirZ);
            var mid = new Vector3(f.MidX * bs, 0, f.MidZ * bs);
            mid.Y = GroundAt(mid.X, mid.Z, level);
            var (dust, ca, cb) = FallColours(f.Kind);
            float size = f.Size * bs, len = f.Size * 1.6f * bs;
            if (age < 0f)
            {
                // Going over: its shadow darkens and spreads along where it will land (a colossus's own is drawn already).
                if (f.Colossus || t < f.Reel) continue;
                float g = Math.Clamp((t - f.Reel) / Math.Max(0.1f, f.Lands - f.Reel), 0f, 1f);
                Pool(mid, size * (0.5f + 0.6f * g), With(Colors.Black, 0.1f + 0.3f * g * g), hot: 0f, falloff: 1.3f, body: 1f);
                continue;
            }
            if (!f.Jolted)
            {
                // Landed: the ground shakes under the camera, the more the nearer it looks and the closer in it is.
                f.Jolted = true;
                if (age < 0.5f)
                {
                    Jolt(mid, 0.35f + 0.1f * f.Size);
                    _bossJolts++;
                }
            }
            if (age < BossDustSeconds) DrawBossLanding(f, mid, dir, age, size, len, level, dust, ca, cb);
            DrawBossLying(f, mid, dir, t, age, size, len, level, dust);
        }
    }

    /// <summary>The moment it lands, <paramref name="age"/> seconds on: flash, shock ring, dust and debris.</summary>
    private void DrawBossLanding(UnitRenderer.BossFall f, Vector3 mid, Vector3 dir, float age, float size, float len, int level, Color dust, Color ca, Color cb)
    {
        float bs = ChunkMesher.BlockSize;
        float g = age / BossDustSeconds;
        _bossDust++;
        uint seed = (uint)f.Id * 2654435761u;
        var side = new Vector3(-dir.Z, 0, dir.X);
        // A flash, as the ground takes its weight.
        if (age < 0.3f) Lamp(mid + Vector3.Up * size, WarnHot.Lerp(dust, 0.6f), 4f * (1f - age / 0.3f), size * 5f);
        // The shock: a bright ring racing out over the ground, and a second, wider and fainter, behind it.
        if (age < 1f)
        {
            float s = Mathf.Sqrt(age);
            Ring(mid, size * (0.8f + 4f * s), With(new Color(1f, 0.95f, 0.85f, 1f).Lerp(dust, s), 0.95f * (1f - age)), band: 0.1f, hot: 0.8f * (1f - age), body: 0.6f);
            if (age > 0.12f) Ring(mid, size * (0.6f + 2.6f * Mathf.Sqrt(age - 0.12f)), With(dust, 0.5f * (1f - age)), band: 0.12f, hot: 0.2f, body: 0.6f);
        }
        // The ground under it scuffed and darkened.
        Pool(mid, len * 0.75f, With(dust.Darkened(0.45f), 0.55f * (1f - g * g)), hot: 0f, falloff: 1.3f, body: 1f);
        // A wall of dust rolling out from all along it, rising, swelling and thinning.
        DustRing(mid, size * (1f + 2.8f * Mathf.Sqrt(g)), Lit(dust, 0.95f * (1f - g) * (1f - g)), band: 0.4f);
        int n = N(22);
        for (int k = 0; k < n; k++)
        {
            float along = ((k + 0.5f) / n - 0.5f) * 1.3f, r0 = Rand(seed, k * 3 + 1), r1 = Rand(seed, k * 3 + 2);
            float turn = k * 2.399963f + r0;
            var out_ = (side * Mathf.Cos(turn) + dir * (0.4f * Mathf.Sin(turn))).Normalized();
            float spread = size * (0.35f + 1.6f * Mathf.Sqrt(g) * (0.6f + 0.6f * r1));
            var q = mid + dir * (along * len) + out_ * spread + Vector3.Up * (bs * (0.4f + 3.2f * g * (0.6f + 0.6f * r0)));
            Billow(q, size * (0.4f + 0.75f * Mathf.Sqrt(g)) * (0.7f + 0.5f * r1), Lit(dust, 0.92f * (1f - g * g) * Mathf.SmoothStep(0f, 0.08f, age)), k * 0.31f + f.Id * 0.1f, 0.6f);
        }
        // Clods and chips of it thrown out, tumbling, then lying where they come down.
        if (age < BossDebrisSeconds)
        {
            int m = N(f.Kind == UnitRenderer.FallKind.Stone || f.Kind == UnitRenderer.FallKind.Iron ? 30 : 20);
            for (int k = 0; k < m; k++)
            {
                float r0 = Rand(seed, 40 + k * 4), r1 = Rand(seed, 41 + k * 4), r2 = Rand(seed, 42 + k * 4), r3 = Rand(seed, 43 + k * 4);
                var from = mid + dir * ((r0 - 0.5f) * len) + Vector3.Up * (0.3f * bs);
                float turn = r1 * Mathf.Tau;
                var v = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (bs * (2f + 5f * r2)) + Vector3.Up * (bs * (3f + 4f * r3));
                float sz = bs * (f.Kind == UnitRenderer.FallKind.Stone ? 0.2f + 0.3f * r3 : 0.12f + 0.16f * r3);
                float land = 2f * v.Y / (Gravity * bs) + 0.05f;
                var c = r2 > 0.5f ? ca : cb;
                float tt = Math.Min(age, land);
                var q = from + v * tt;
                q.Y -= 0.5f * Gravity * bs * tt * tt;
                if (age >= land) q.Y = GroundAt(q.X, q.Z, level) + sz * 0.4f;
                float shrink = 1f - Mathf.SmoothStep(BossDebrisSeconds - 1f, BossDebrisSeconds, age);
                Tumble(q, sz * shrink, c, tt * (6f + 8f * r1), seed + (uint)k);
            }
        }
        // What it is made of, thrown up as it lands.
        switch (f.Kind)
        {
            case UnitRenderer.FallKind.Fire:
                Shards(mid + Vector3.Up * (0.5f * size), age, seed, N(20), size * 3f, 0.05f * bs, new Color(1f, 0.55f, 0.15f, 1f), 1.4f, fall: 1.5f);
                break;
            case UnitRenderer.FallKind.Crystal:
                Shards(mid + Vector3.Up * (0.4f * size), age, seed, N(18), size * 3.4f, 0.06f * bs, new Color(0.75f, 0.55f, 1f, 1f), 1.1f);
                break;
            case UnitRenderer.FallKind.Swamp:
            {
                int k2 = N(10);
                for (int k = 0; k < k2; k++)
                {
                    float turn = k * Mathf.Tau / k2 + Rand(seed, 80 + k);
                    var q = mid + new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (size * (0.6f + 1.2f * Math.Min(1f, age * 3f)));
                    q.Y = GroundAt(q.X, q.Z, level);
                    Splat(q, size * 0.3f, With(new Color(0.22f, 0.26f, 0.14f, 1f), 0.8f * (1f - g)), k * 0.7f);
                }
                break;
            }
            case UnitRenderer.FallKind.Iron:
                Shards(mid + Vector3.Up * (0.3f * size), age, seed, N(16), size * 2.6f, 0.04f * bs, Spark, 0.7f, fall: 4f);
                break;
        }
    }

    /// <summary>As it lies, <paramref name="t"/> seconds after its death blow: what it is made of, coming apart, until it has sunk away.</summary>
    private void DrawBossLying(UnitRenderer.BossFall f, Vector3 mid, Vector3 dir, float t, float age, float size, float len, int level, Color dust)
    {
        float bs = ChunkMesher.BlockSize;
        float left = Math.Clamp((f.Stay + 2f - t) / 2.5f, 0f, 1f); // thinning as it sinks
        if (left <= 0f) return;
        uint seed = (uint)f.Id * 2246822519u;
        float sinking = Math.Clamp((t - f.Stay) / 2f, 0f, 1f);
        switch (f.Kind)
        {
            case UnitRenderer.FallKind.Stone:
            case UnitRenderer.FallKind.Bone:
            {
                // Crumbling: dust trickling off it, now here, now there; a last cloud as it goes to rubble.
                int n = N(5);
                for (int k = 0; k < n; k++)
                {
                    float ph = Mathf.PosMod(age * 0.6f + k / (float)n, 1f), r0 = Rand(seed, k * 2 + 1);
                    var q = mid + dir * ((r0 - 0.5f) * len) + Vector3.Up * (size * (0.3f + 0.5f * ph));
                    Puff(q, size * (0.15f + 0.25f * ph), Lit(dust, 0.4f * (1f - ph) * left), k * 0.5f);
                }
                if (sinking > 0f) DustRing(mid, size * (1f + 0.8f * sinking), Lit(dust, 0.55f * (1f - sinking)), band: 0.5f);
                break;
            }
            case UnitRenderer.FallKind.Fire:
                // Smouldering: smoke going up off it, embers in it, a glow from under its scales fading.
                Smoke(mid + Vector3.Up * (0.4f * size), 0.8f, 0.7f, f.Id * 0.13f, false, fire: age < 6f, spread: size * 0.5f, fade: left);
                Motes(mid + Vector3.Up * (0.3f * size), Mathf.PosMod(age, 2.2f), seed + (uint)(age / 2.2f), N(8), size * 0.8f, 0.05f * bs, With(new Color(1f, 0.5f, 0.12f, 1f), left), 2.2f, rise: 1.2f);
                Glow(mid + Vector3.Up * (0.3f * size), size * 0.9f, With(new Color(1f, 0.35f, 0.08f, 1f), 0.35f * Math.Clamp(1f - age / 8f, 0f, 1f)), hot: 0.2f, falloff: 1.6f);
                break;
            case UnitRenderer.FallKind.Swamp:
            {
                // Lying in a slick of swamp water, venom mist curling off it.
                Pool(mid, len * 0.8f, With(new Color(0.16f, 0.2f, 0.1f, 1f), 0.5f * left), hot: 0f, falloff: 1.2f, body: 1f);
                int n = N(5);
                for (int k = 0; k < n; k++)
                {
                    float ph = Mathf.PosMod(age * 0.35f + k / (float)n, 1f), r0 = Rand(seed, k * 2 + 1);
                    var q = mid + dir * ((r0 - 0.5f) * len) + Vector3.Up * (bs * (0.2f + 1.2f * ph));
                    Puff(q, size * (0.25f + 0.35f * ph), Lit(new Color(0.5f, 0.75f, 0.35f, 1f), 0.3f * Mathf.Sin(Mathf.Pi * ph) * left), k * 0.3f);
                }
                break;
            }
            case UnitRenderer.FallKind.Crystal:
                // Its crystal light going out, flickering as it goes.
                float fade = Math.Clamp(1f - age / 7f, 0f, 1f);
                Glow(mid + Vector3.Up * (0.35f * size), size * 1.1f, With(new Color(0.7f, 0.5f, 1f, 1f), 0.5f * fade * (0.75f + 0.25f * Mathf.Sin(age * 17f))), hot: 0.4f, falloff: 1.5f);
                if (fade > 0f) Motes(mid + Vector3.Up * (0.2f * size), Mathf.PosMod(age, 1.8f), seed + (uint)(age / 1.8f), N(6), size, 0.06f * bs, With(new Color(0.8f, 0.65f, 1f, 1f), fade), 1.8f);
                break;
            case UnitRenderer.FallKind.Wood:
                // Leaves coming down off it.
                Motes(mid + Vector3.Up * (0.8f * size), Mathf.PosMod(age, 3f), seed + (uint)(age / 3f), N(6), size, 0.05f * bs, With(new Color(0.45f, 0.62f, 0.25f, 1f), 0.6f * left), 3f, rise: -0.6f);
                break;
            case UnitRenderer.FallKind.Shadow:
                Smoke(mid + Vector3.Up * (0.3f * size), 0.6f, 1f, f.Id * 0.21f, false, fire: false, spread: size * 0.5f, fade: left * Math.Clamp(1f - age / 9f, 0f, 1f));
                break;
        }
    }
}
