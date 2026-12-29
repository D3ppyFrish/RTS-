using System;
using Godot;
using Rts.Game.Detail;

namespace Rts.Game;

/// <summary>
/// The fire on a unit that burns (<see cref="UnitRenderer.Blazes"/>), drawn on its body where that is: it catches at the
/// feet and climbs, tongues of flame licking up off its limbs, its chest and its shoulders, streaming back from one that
/// runs; sparks and smoke going up from it and left hanging behind it, burning drops falling where it goes, and its light
/// on the ground and on those round it. Put out by water it goes in a burst of steam; burnt out it smokes for a while.
/// One that burns where it fell burns lower and lower along the ground.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>The heart of a flame on a body: yellow, not white, so that they run together into one fire.</summary>
    private static readonly Color FlameCore = new(1f, 0.74f, 0.30f);

    private int _onFire, _bodyFlames, _steaming, _burnLamps;

    /// <summary>For scripted tests: units drawn on fire this frame, the tongues of flame on them, how many lit up what is round them, and those put out by water that steamed so far.</summary>
    public string DescribeBurns() => $"on_fire={_onFire} body_flames={_bodyFlames} burn_lights={_burnLamps} steamed={_steaming}";

    private readonly System.Collections.Generic.HashSet<int> _steamedOut = new();

    private void DrawBurns()
    {
        (_onFire, _bodyFlames, _burnLamps) = (0, 0, 0);
        if (_units == null) return;
        var blazes = _units.Blazes();
        if (blazes.Count == 0) return;
        for (int k = 0; k < blazes.Count; k++)
        {
            var b = blazes[k];
            float d2 = _eye.DistanceSquaredTo(b.Tie.Hips);
            // Fewer to each the further off they are, and the more there are.
            _detail = (d2 > 60f * 60f ? 0.3f : d2 > 30f * 30f ? 0.55f : 1f) * Math.Clamp(26f / blazes.Count, 0.45f, 1f);
            if (b.Burn.Fire > 0f) DrawFlames(in b);
            DrawBurnSmoke(in b);
            if (!b.Burn.Doused) _steamedOut.Remove(b.Tie.Id);
            else
            {
                if (_steamedOut.Add(b.Tie.Id)) _steaming++;
                if (b.Burn.Out < 1.1f) DrawSteam(in b);
            }
        }
        _detail = 1f;
    }

    /// <summary>
    /// Where flame <paramref name="k"/> stands on the body of <paramref name="t"/>, which way is out from it there, and how
    /// big it is next to the rest: somewhere on the part of it that is its own, by <paramref name="r"/> and <paramref name="r2"/> (0..1).
    /// </summary>
    private static (Vector3 At, Vector3 Out, float Big) OnBody(in DetailedUnits.Tie t, int k, float r, float r2)
    {
        float side = (k & 1) == 0 ? -1f : 1f;
        var up = t.Beast ? Vector3.Up : (t.Breast - t.Hips).Normalized();
        if (t.Beast)
        {
            // Along its back, its neck and its flanks, and on its legs.
            side = (k / 4 & 1) == 0 ? -1f : 1f;
            if (t.Ridden && k % 4 == 1)
            {
                // Its rider burns with it.
                return (t.Seat.Lerp(t.RiderNeck, 0.1f + 1.0f * r) + t.Aside * (0.6f * side * t.Wide), t.Aside * side, 0.9f);
            }
            if (k % 4 == 3)
            {
                var (foot, knee) = t.Leg(k / 4 % 4);
                return ((knee + (t.Middle - knee) * 0.35f).Lerp(foot, 0.85f * r), t.Aside * side, 0.8f);
            }
            var withers = t.Spined ? t.Withers : t.Breast + t.Ahead * (0.5f * t.Deep);
            if (k % 8 == 4) return (withers.Lerp(t.Spined ? t.Skull : t.Head, 1.15f * r) + Vector3.Up * (0.3f * t.Deep), Vector3.Up, 1.05f);
            var spine = (t.Spined ? t.Rump : t.Hips - t.Ahead * (0.25f * t.Deep)).Lerp(withers, r2);
            var on = k % 4 == 0 ? Vector3.Up * ((t.Spined ? 0.4f : 0.75f) * t.Deep) : t.Aside * (side * 0.8f * t.Wide) + Vector3.Up * (0.3f * t.Deep);
            return (spine + on, on.Normalized(), 1.25f);
        }
        var across = t.Aside * (1.3f * t.Wide * (r2 - 0.5f));
        switch (k % 12)
        {
            case 0: return (t.Breast.Lerp(t.Hips, r) + t.Ahead * (0.8f * t.Deep) + across, t.Ahead, 1.1f);
            case 1: return (t.Breast.Lerp(t.Hips, r) - t.Ahead * (0.9f * t.Deep) + across, -t.Ahead, 1.25f);
            case 2: return (t.Breast + t.Aside * t.Wide + up * (0.05f * t.Tall), (t.Aside + up).Normalized(), 1.1f);
            case 3: return (t.Breast - t.Aside * t.Wide + up * (0.05f * t.Tall), (up - t.Aside).Normalized(), 1.1f);
            case 4: return (t.Hips.Lerp(t.Knee0, 0.25f + 0.75f * r) + t.Ahead * (0.4f * t.Deep * (r2 - 0.3f)), -t.Aside, 0.95f);
            case 5: return (t.Hips.Lerp(t.Knee1, 0.25f + 0.75f * r) + t.Ahead * (0.4f * t.Deep * (r2 - 0.3f)), t.Aside, 0.95f);
            case 6: return ((t.Breast - t.Aside * t.Wide).Lerp(t.Hand0, 0.3f + 0.55f * r), -t.Aside, 0.75f);
            case 7: return ((t.Breast + t.Aside * t.Wide).Lerp(t.Hand1, 0.3f + 0.55f * r), t.Aside, 0.75f);
            case 8: return (t.Head + up * (0.03f * t.Tall), up, 0.8f);
            case 9: return (t.Knee0.Lerp(t.Foot0, r), -t.Aside, 0.75f);
            case 10: return (t.Knee1.Lerp(t.Foot1, r), t.Aside, 0.75f);
            default: return (t.Breast.Lerp(t.Waist, r) + across + t.Ahead * (t.Deep * (r - 0.5f)), up, 1.2f);
        }
    }

    /// <summary>The flames on one that burns, the sparks off it, what falls from it and the light it gives.</summary>
    private void DrawFlames(in UnitRenderer.Blaze b)
    {
        var t = b.Tie;
        uint seed = (uint)t.Id * 2654435761u + 77u;
        float fire = b.Burn.Fire, tall = t.Tall, big = MathF.Pow(tall / 0.97f, 0.75f) * 0.97f;
        bool lies = b.Burn.Dead && b.Burn.Dying >= 1f;
        _onFire++;
        float pace = b.Way.Length();
        // The wind, and the wind of its own running, lay the flames over.
        var blown = _wind * 0.12f - b.Way * 0.2f;
        int n = N(t.Beast ? 32 : 26);
        for (int k = 0; k < n; k++)
        {
            // Each stands somewhere for a moment, and then again somewhere else.
            float lasts = 0.26f + 0.18f * Rand(seed, k + 20), life = _time / lasts + Rand(seed, k + 40);
            int turn = (int)life;
            uint now = seed + (uint)turn * 97u;
            float u = life - turn, r = Rand(now, k + 60), r2 = Rand(now, k + 80), r3 = Rand(now, k + 100);
            var (at, away, size) = OnBody(in t, k, r, r2);
            // It climbs: each place catches as the fire gets up to it.
            float high = Math.Clamp((at.Y - b.Ground) / tall, 0f, 1.2f), caught = b.Burn.Dead ? 1f : Mathf.SmoothStep(0f, 0.22f, b.Burn.Since - 0.42f * high);
            if (caught <= 0f) continue;
            float grow = MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(u, 0.62f)), 0.8f) * caught * fire;
            float length = big * size * (0.25f + 0.33f * r3 * r3) * (lies ? 0.85f : 1f) * grow;
            var lick = new Vector3(MathF.Sin(_time * 9f + k * 2.1f), 0f, MathF.Cos(_time * 8f + k * 1.7f)) * (0.12f * length);
            // Half of them on this side of it as it is seen, the rest behind.
            var near = (_eye - at).Normalized() * ((k * 7 % 5 < 3 ? 0.10f : -0.02f) * big * size + (t.Beast && k % 4 == 0 ? 0.55f * t.Wide : 0f));
            var foot = at + near + away * (0.012f * big) + Vector3.Up * (0.10f * big * u);
            var lean = (blown * 2.4f).LimitLength(1.35f) * length + lick + away * (0.10f * length);
            Tongue(foot, length * (1f - 0.35f * Math.Min(1f, pace * 0.35f)), big * size * (0.115f + 0.05f * r3), lean, 0.8f * grow, FireRed, Ember, FlameCore);
            _bodyFlames++;
        }
        // A bed of fire under the tongues, so that they are all one.
        float flick = 0.82f + 0.18f * MathF.Sin(_time * 23f + t.Id) * MathF.Sin(_time * 13.7f + t.Id * 2f);
        var middle = t.Beast ? t.Middle : t.Waist;
        Glow(middle, 0.36f * big, With(Ember, 0.34f * fire * flick), 0.25f, 1.7f, 0.25f);
        if (!lies) Glow(t.Breast, 0.27f * big, With(FireRed, 0.4f * fire * flick), 0.2f, 1.6f, 0.4f);
        // Sparks: up off it, wandering, left behind as it runs.
        int sparks = N(7);
        for (int k = 0; k < sparks; k++)
        {
            float life = _time / 0.85f + Rand(seed, k + 100);
            int turn = (int)life;
            float u = life - turn, r = Rand(seed + (uint)turn * 53u, k + 110), r2 = Rand(seed + (uint)turn * 53u, k + 130), r3 = Rand(seed + (uint)turn * 53u, k + 150);
            var from = (lies ? t.Hips : t.Waist).Lerp(t.Head, r) + (t.Aside * (r2 - 0.5f) + t.Ahead * (r3 - 0.5f)) * (1.6f * t.Wide);
            var p = from + Vector3.Up * (big * (0.15f + 0.95f * u)) - b.Way * (0.8f * u * 0.85f) + _wind * (0.35f * u)
                + new Vector3(MathF.Sin(u * 9f + r * 7f), 0f, MathF.Cos(u * 8f + r2 * 7f)) * (0.09f * big * u);
            var flies = (Vector3.Up * 1.1f - b.Way * 0.5f + new Vector3(MathF.Cos(u * 9f + r * 7f), 0f, -MathF.Sin(u * 8f + r2 * 7f)) * 0.7f) * (0.045f * big);
            Streak(p - flies, p, big * 0.020f * (1f - 0.5f * u), With(Ember.Lerp(FireRed, u), 0.95f * fire * (1f - u * u)), 0.6f, 0.9f);
        }
        // Burning drops (oil, cloth) let fall where it goes, each a little flame on the ground for a moment.
        int drops = lies ? 0 : N(4);
        for (int k = 0; k < drops; k++)
        {
            float lasts = 0.95f, life = _time / lasts + (k + Rand(seed, k + 170)) / drops;
            int turn = (int)life;
            float u = life - turn, r = Rand(seed + (uint)turn * 31u, k + 180), r2 = Rand(seed + (uint)turn * 31u, k + 190);
            float falls = 0.24f;
            var under = new Vector3(t.Hips.X, b.Ground, t.Hips.Z) + (t.Aside * (r - 0.5f) + t.Ahead * (r2 - 0.5f)) * (3.2f * t.Wide) - b.Way * (u * lasts);
            if (u < falls)
            {
                float down = u / falls;
                var p = under + Vector3.Up * ((t.Hips.Y - b.Ground) * (1f - down * down));
                Streak(p + Vector3.Up * (0.07f * big), p, 0.035f * big, With(Ember, 0.9f * fire), 0.7f, 0.8f);
            }
            else
            {
                float burns = 1f - (u - falls) / (1f - falls);
                Tongue(under, 0.13f * big * MathF.Sqrt(burns), 0.06f * big, _wind * 0.02f, 0.85f * fire * burns);
            }
        }
        // Its light on the ground, and on whoever is round it.
        Pool(new Vector3(middle.X, b.Ground + 0.03f, middle.Z), 0.95f * big, With(Ember, (0.06f + 0.2f * _airNight) * fire * flick), 0f, 2f, 0f);
        if (_burnLamps < 6)
        {
            _burnLamps++;
            Lamp(middle + Vector3.Up * (0.35f * big), new Color(1f, 0.56f, 0.22f), (lies ? 0.6f : 1f) * (0.3f + 0.9f * _airNight) * fire * flick, 2.6f * MathF.Sqrt(big));
        }
    }

    /// <summary>The smoke off one that burns or has just burnt: dark over the flames, thinner and greyer once they are out.</summary>
    private void DrawBurnSmoke(in UnitRenderer.Blaze b)
    {
        var t = b.Tie;
        float smoke = b.Burn.Smoke, fire = b.Burn.Fire, big = MathF.Pow(t.Tall / 0.97f, 0.75f) * 0.97f;
        if (smoke <= 0f) return;
        uint seed = (uint)t.Id * 40503u + 13u;
        int n = N(6);
        const float Lasts = 1.7f;
        for (int k = 0; k < n; k++)
        {
            float life = _time / Lasts + (k + 0.6f * Rand(seed, k)) / n;
            int turn = (int)life;
            float u = life - turn, r = Rand(seed + (uint)turn * 71u, k + 10), r2 = Rand(seed + (uint)turn * 71u, k + 30);
            if (!b.Burn.Dead && b.Burn.Since < u * Lasts) continue;
            var from = t.Beast ? t.Hips.Lerp(t.Breast, r) : t.Waist.Lerp(t.Head, 0.4f + 0.6f * r);
            var p = from + Vector3.Up * (big * (0.12f + 1.15f * u)) - b.Way * (u * Lasts * 0.9f) + _wind * (0.6f * u * u + 0.1f * u)
                + (t.Aside * (r2 - 0.5f) + t.Ahead * (r - 0.5f)) * (1.2f * t.Wide);
            float thick = Math.Min(1f, u * 7f) * (1f - u) * (1f - u) * (0.45f + 0.45f * fire) * smoke;
            Puff(p, big * (0.12f + 0.40f * u), Lit(Soot.Lerp(DustTan, fire > 0.1f ? 0f : 0.35f), thick), r + k);
        }
    }

    /// <summary>One plunged into water: the fire goes out of it with a burst of steam.</summary>
    private void DrawSteam(in UnitRenderer.Blaze b)
    {
        var t = b.Tie;
        float s = b.Burn.Out, big = MathF.Pow(t.Tall / 0.97f, 0.75f) * 0.97f;
        uint seed = (uint)t.Id * 7919u + 5u;
        int n = N(13);
        for (int k = 0; k < n; k++)
        {
            float u = (s - 0.12f * Rand(seed, k)) / (0.7f + 0.3f * Rand(seed, k + 20));
            if (u <= 0f || u >= 1f) continue;
            float turn = MathF.Tau * (k / (float)n + 0.1f * Rand(seed, k + 40));
            var way = new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn));
            var p = t.Waist.Lerp(t.Breast, Rand(seed, k + 60)) + way * (big * (0.12f + 0.38f * (1f - MathF.Exp(-4f * u)))) + Vector3.Up * (big * 0.8f * u) + _wind * (0.3f * u);
            Puff(p, big * (0.10f + 0.27f * u), Lit(Steam, 0.8f * Math.Min(1f, u * 8f) * (1f - u)), Rand(seed, k + 80));
        }
    }
}
