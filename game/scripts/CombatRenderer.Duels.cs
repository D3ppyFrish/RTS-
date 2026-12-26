using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a hero duel looks like (the core's CombatSystem.Duels.cs): a challenge flares gold over the hero that calls it
/// (or fizzles grey when refused); while the two square off a ring of gold closes in round them on the ground, split
/// in their two sides' colours, and a glint of light passes between their blades; then the ring stays, beating slowly,
/// a parry throws a burst of white sparks between them, and the finishing move lands as a red-gold blast with a shock
/// ring and a flash that lights the field. The winner stands in a column of gold light for a moment.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color DuelGold = new(1f, 0.82f, 0.38f, 1f);
    private static readonly Color DuelWhite = new(1f, 0.97f, 0.88f, 1f);
    private static readonly Color DuelBlood = new(0.95f, 0.18f, 0.1f, 1f);
    private static readonly Color DuelAsh = new(0.6f, 0.6f, 0.62f, 1f);

    private Vector3 DuelAt(int k, float lift)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        return new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + lift, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
    }

    /// <summary>The highest standing level (blocks) under a ring of <paramref name="radius"/> blocks round column (x, z), near level y.</summary>
    private float HighestUnder(float x, int y, float z, float radius)
    {
        var w = _sim.World;
        int top = y;
        for (int k = 0; k < 12; k++)
        {
            float a = k * Mathf.Tau / 12;
            int level = Walk.NearestStandLevel(w, Math.Clamp((int)(x + Mathf.Cos(a) * radius), 0, w.SizeX - 1), Math.Clamp((int)(z + Mathf.Sin(a) * radius), 0, w.SizeZ - 1), y, 2);
            if (level > top) top = level;
        }
        return top;
    }

    private void DrawDuels()
    {
        var combat = _sim.Combat;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        float tps = Simulation.TicksPerSecond;
        foreach (var d in combat.Duels)
        {
            if (!_fog.Sees(d.X.FloorToInt(), d.Z.FloorToInt())) continue;
            float r = CombatSystem.RingRadius * bs;
            // Laid on the highest ground under its edge, so a gentle slope does not bury half of it.
            var p = new Vector3(d.X.ToFloat() * bs, (HighestUnder(d.X.ToFloat(), d.Y, d.Z.ToFloat(), CombatSystem.RingRadius) + 0.1f) * bs, d.Z.ToFloat() * bs);
            float square = Math.Clamp((now - d.Began) / Math.Max(1f, d.Fights - d.Began), 0f, 1f);
            float beat = 0.5f + 0.5f * Mathf.Sin(now * 0.35f);
            // Closing in as they square off, then holding, beating slowly.
            float ring = r * (1.6f - 0.6f * Mathf.SmoothStep(0f, 1f, square));
            Ring(p, ring, With(DuelGold, 0.45f + 0.25f * beat + 0.3f * (1 - square)), band: 0.08f, hot: 0.45f, body: 0.55f);
            // Each side's colour on its own half of the ring, under its hero.
            int a = u.IndexOf(d.A), b = u.IndexOf(d.B);
            if (a >= 0 && b >= 0)
            {
                var pa = DuelAt(a, 0.08f);
                var pb = DuelAt(b, 0.08f);
                Pool(pa, 1.1f * bs, With(UnitRenderer.TeamColors[d.OwnerA & 7], 0.35f), hot: 0.15f, falloff: 1.4f, body: 0.6f);
                Pool(pb, 1.1f * bs, With(UnitRenderer.TeamColors[d.OwnerB & 7], 0.35f), hot: 0.15f, falloff: 1.4f, body: 0.6f);
                if (square < 1f)
                {
                    // A glint running from blade to blade as they size each other up.
                    var ha = DuelAt(a, 1.5f);
                    var hb = DuelAt(b, 1.5f);
                    float run = (now - d.Began) / (0.5f * tps) % 1f;
                    Glint(ha.Lerp(hb, run), (0.35f + 0.25f * Mathf.Sin(run * Mathf.Pi)) * bs, With(DuelWhite, 0.85f), turn: now * 0.2f);
                    Streak(ha, hb, 0.04f * bs, With(DuelGold, 0.35f * (1 - square)), hot: 0.6f);
                }
            }
        }
        // Parries: a burst of white sparks where the blades meet, and a ring of light thrown off.
        foreach (var s in combat.Shots)
        {
            if (!s.Blocked || s.Target == 0) continue;
            float age = now - s.Tick;
            if (age < 0 || age > 6) continue;
            int t = u.IndexOf(s.Target), by = u.IndexOf(s.Attacker);
            if (t < 0 || by < 0 || combat.DuelFoe(t) != by || !_fog.Shows(t)) continue;
            float f = age / 6f;
            var mid = DuelAt(t, 1.4f).Lerp(DuelAt(by, 1.4f), 0.4f);
            // Where the two are drawn crossing blades, if they are (UnitRenderer.Meetings.cs).
            if (_units != null && _units.MeetingOf(s) is { Stopped: true } met) mid = met.Point;
            if (age < 2) Lamp(mid, DuelWhite, 1.6f * (1 - age / 2f), 4f * bs);
            Glint(mid, (0.5f + 0.5f * f) * bs, With(DuelWhite, 1f - f), turn: s.Tick * 0.7f);
            Halo(mid, (0.3f + 0.9f * f) * bs, With(DuelGold, 0.8f * (1 - f)), band: 0.15f);
            Sparks(DuelAt(by, 1.4f), mid, age, (uint)(s.Tick * 31 + s.Attacker));
        }
        // The finishing move: a red-gold blast, a shock ring over the ground and a flash.
        foreach (var fin in combat.Finishes)
        {
            if (!fin.Duel) continue;
            float age = now - fin.Tick;
            if (age < 0 || age > 18 || !_fog.Sees(fin.X.FloorToInt(), fin.Z.FloorToInt())) continue;
            float f = age / 18f;
            var p = new Vector3(fin.X.ToFloat(), fin.Y + 1.4f, fin.Z.ToFloat()) * bs;
            var g = new Vector3(p.X, (fin.Y + 0.1f) * bs, p.Z);
            if (age < 4) Lamp(p, DuelBlood.Lerp(DuelGold, 0.4f), 4f * (1 - age / 4f), 10f * bs);
            Glow(p, (0.9f + 2f * f) * bs, With(DuelGold.Lerp(DuelBlood, f), 0.95f * (1 - f)), hot: 0.8f, body: 0.3f);
            Halo(p, (0.5f + 3f * f) * bs, With(DuelWhite, 0.9f * (1 - f)), band: 0.1f);
            Ring(g, (0.6f + 5f * f) * bs, With(DuelBlood, 0.9f * (1 - f)), band: 0.08f, hot: 0.6f, body: 0.5f);
            DustRing(g, (0.5f + 3.5f * f) * bs, With(DuelAsh, 0.7f * (1 - f * f)), band: 0.35f);
            int n = N(10);
            for (int j = 0; j < n; j++)
            {
                float ang = j * Mathf.Tau / n + fin.Target * 0.41f;
                float dd = (0.4f + 2.2f * f) * bs;
                Streak(p + new Vector3(Mathf.Cos(ang), 0.2f, Mathf.Sin(ang)) * (dd * 0.5f), p + new Vector3(Mathf.Cos(ang), 0.35f, Mathf.Sin(ang)) * dd,
                    0.06f * bs, With(DuelGold, 0.9f * (1 - f)), hot: 0.8f);
            }
        }
        // The winner, in a column of gold light; a drawn duel's ring fading grey.
        foreach (var e in combat.DuelEnds)
        {
            float age = now - e.Tick;
            float life = CombatSystem.DuelShownTicks;
            if (age < 0 || age > life || !_fog.Sees(e.X.FloorToInt(), e.Z.FloorToInt())) continue;
            float f = age / life;
            int w = e.Winner != 0 ? u.IndexOf(e.Winner) : -1;
            if (w >= 0 && _fog.Shows(w))
            {
                var foot = DuelAt(w, 0.1f);
                float fade = 1f - f * f;
                Streak(foot, foot + Vector3.Up * (6f * bs), (0.5f + 0.2f * Mathf.Sin(age * 0.5f)) * bs, With(DuelGold, 0.5f * fade), hot: 0.5f, body: 0.2f);
                Ring(foot, (0.8f + 1.2f * f) * bs, With(DuelGold, 0.8f * fade), band: 0.12f, hot: 0.5f);
                Glow(foot + Vector3.Up * (2.6f * bs), 0.9f * bs, With(DuelWhite, 0.6f * fade), hot: 0.6f);
            }
            else if (e.Outcome == DuelOutcome.Drawn)
            {
                var p = new Vector3(e.X.ToFloat() * bs, (e.Y + 0.08f) * bs, e.Z.ToFloat() * bs);
                Ring(p, CombatSystem.RingRadius * bs * (1 + 0.3f * f), With(DuelAsh, 0.6f * (1 - f)), band: 0.05f, hot: 0.1f);
            }
        }
        // A hero calling another out: a gold flare over it, a ring sent towards the other; grey if refused.
        foreach (var c in combat.Challenges)
        {
            float age = now - c.Tick;
            if (age < 0 || age > 30) continue;
            int by = u.IndexOf(c.By), to = u.IndexOf(c.To);
            if (by < 0 || !_fog.Shows(by)) continue;
            float f = age / 30f;
            var head = DuelAt(by, 3.2f);
            Glint(head, (0.7f + 0.3f * Mathf.Sin(age * 0.6f)) * bs, With(DuelGold, 0.95f * (1 - f)), turn: age * 0.1f);
            Glow(head, 0.8f * bs, With(DuelGold, 0.5f * (1 - f)), hot: 0.6f);
            if (to >= 0 && _fog.Shows(to))
            {
                var over = DuelAt(to, 3.2f);
                var col = c.Taken ? DuelGold : DuelAsh;
                float reach = Math.Clamp(age / 8f, 0f, 1f);
                Halo(head.Lerp(over, reach), (0.4f + 0.3f * reach) * bs, With(col, 0.8f * (1 - f)), band: 0.18f);
                if (!c.Taken && age > 8) Puff(over, (0.5f + 0.6f * f) * bs, With(DuelAsh, 0.6f * (1 - f)));
            }
        }
    }
}
