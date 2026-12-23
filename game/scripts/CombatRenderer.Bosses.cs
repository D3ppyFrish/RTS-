using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a boss fight looks like (the core's CombatSystem.Bosses.cs): while a boss winds up a move, a ring on the ground
/// shows where it will land, with a glow filling it from the middle out as the moment comes, and light gathering on the
/// boss; as it lands, a flash, a ring of dust thrown out and the ground lit for a moment; a boss cracked open after a
/// move glows from its cracks; a hero's crushing blow on a boss bursts gold.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color WarnRed = new(1f, 0.25f, 0.1f, 1f);
    private static readonly Color WarnHot = new(1f, 0.75f, 0.3f, 1f);
    private static readonly Color CrackGold = new(1f, 0.7f, 0.25f, 1f);
    private static readonly Color Earth = new(0.55f, 0.47f, 0.38f, 1f);
    private static readonly Color Venom = new(0.45f, 0.9f, 0.3f, 1f);
    private static readonly Color Crystal = new(0.6f, 0.85f, 1f, 1f);

    /// <summary>Ticks a boss's move that landed is drawn for.</summary>
    private const float LandingTicks = CombatSystem.LandingTicks - 2;

    /// <summary>The colour a move's blast and dust take: by what it is.</summary>
    private static Color MoveColour(BossMoveDef move) => move.Id switch
    {
        "venom" => Venom,
        "crystal" => Crystal,
        _ => move.Attack == AttackKind.Crush ? Earth : new Color(0.9f, 0.9f, 0.85f, 1f),
    };

    private void DrawBossMoves()
    {
        var combat = _sim.Combat;
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        foreach (var w in combat.Windups)
        {
            if (!_fog.Sees(w.X.FloorToInt(), w.Z.FloorToInt())) continue;
            float f = Math.Clamp((now - w.Began) / Math.Max(1f, w.Lands - w.Began), 0f, 1f);
            float r = w.Move.Radius.ToFloat() * bs;
            var p = new Vector3(w.X.ToFloat() * bs, (w.Y + 0.08f) * bs, w.Z.ToFloat() * bs);
            // The edge: a steady red ring, beating faster and brighter as the moment comes.
            float beat = 0.6f + 0.4f * Mathf.Sin(now * (0.5f + 1.5f * f));
            Ring(p, r, With(WarnRed.Lerp(WarnHot, f * f), 0.55f + 0.4f * beat), band: 0.08f, hot: 0.3f + 0.5f * f, body: 0.6f);
            // The fill: a glow spreading out from the middle to the edge as it winds up.
            Pool(p, r * (0.15f + 0.85f * f), With(WarnRed, 0.18f + 0.3f * f), hot: 0.1f, falloff: 1.2f, body: 0.5f);
            // Light gathering on the boss as it draws back.
            int k = u.IndexOf(w.Boss);
            if (k >= 0 && _fog.Shows(k))
            {
                var at = new Vector3(Mathf.Lerp(u.PrevX[k].ToFloat(), u.X[k].ToFloat(), _alpha), u.Y[k] + 2.2f, Mathf.Lerp(u.PrevZ[k].ToFloat(), u.Z[k].ToFloat(), _alpha)) * bs;
                Glow(at, (0.4f + 0.8f * f) * bs, With(WarnHot, 0.35f + 0.5f * f), hot: 0.5f);
            }
        }
        foreach (var l in combat.Landings)
        {
            float age = now - l.Tick;
            if (age < 0 || age > LandingTicks || !_fog.Sees(l.X.FloorToInt(), l.Z.FloorToInt())) continue;
            float f = age / LandingTicks;
            float r = l.Move.Radius.ToFloat() * bs;
            var p = new Vector3(l.X.ToFloat() * bs, (l.Y + 0.1f) * bs, l.Z.ToFloat() * bs);
            var c = MoveColour(l.Move);
            // A flash, a ring of dust thrown out past the edge, and puffs round it settling.
            if (age < 6) Lamp(p + Vector3.Up * bs, WarnHot.Lerp(c, 0.5f), 4f * (1 - age / 6f), r * 3f);
            // The ground under it scorched and scuffed for a moment, fading as the dust settles.
            Pool(p, r * 0.95f, With(c.Darkened(0.35f), 0.55f * (1 - f)), hot: 0f, falloff: 1.4f, body: 1f);
            Ring(p, r * (0.5f + 0.8f * f), With(WarnHot.Lerp(c, f), 0.9f * (1 - f)), band: 0.12f, hot: 0.7f * (1 - f), body: 0.4f);
            DustRing(p, r * (0.4f + 0.9f * f), With(c, 0.9f * (1 - f * f)), band: 0.4f);
            int n = N(14);
            for (int j = 0; j < n; j++)
            {
                float a = j * Mathf.Tau / n + l.Boss * 0.37f;
                float d = r * (0.3f + 0.75f * f);
                var q = p + new Vector3(Mathf.Cos(a) * d, (0.2f + 1.1f * f) * bs, Mathf.Sin(a) * d);
                Puff(q, (0.5f + 0.8f * f) * bs, With(c, 0.8f * (1 - f * f)), seed: j * 0.13f);
            }
        }
        // A boss cracked open: a slow gold glow from inside it while it stands spent.
        for (int i = 0; i < u.Count; i++)
        {
            if (!combat.IsBoss(i) || !combat.IsOpen(i) || !_fog.Shows(i)) continue;
            var at = new Vector3(Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), u.Y[i] + 1.6f, Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha)) * bs;
            float beat = 0.5f + 0.5f * Mathf.Sin(now * 0.6f);
            // Drawn a little out toward the camera, so the boss's own body does not hide it.
            Glow(at + _back * (1.1f * bs), (1.6f + 0.4f * beat) * bs, With(CrackGold, 0.6f + 0.3f * beat), hot: 0.5f, body: 0.55f);
            Ring(new Vector3(at.X, (u.Y[i] + 0.08f) * bs, at.Z), (2.2f + 0.2f * beat) * bs, With(CrackGold, 0.75f), band: 0.18f, hot: 0.4f, body: 0.6f);
        }
        // A hero's crushing blow on a boss: a gold burst where it lands.
        foreach (var fin in combat.Finishes)
        {
            if (!fin.Boss) continue;
            float age = now - fin.Tick;
            if (age < 0 || age > 10 || !_fog.Sees(fin.X.FloorToInt(), fin.Z.FloorToInt())) continue;
            float f = age / 10f;
            var p = new Vector3(fin.X.ToFloat(), fin.Y + 1.5f, fin.Z.ToFloat()) * bs;
            if (age < 3) Lamp(p, CrackGold, 2.5f * (1 - age / 3f), 6f * bs);
            Glow(p, (0.8f + 1.6f * f) * bs, With(CrackGold.Lerp(Colors.White, 0.4f * (1 - f)), 0.9f * (1 - f)), hot: 0.8f);
            Halo(p, (0.6f + 2.2f * f) * bs, With(CrackGold, 0.8f * (1 - f)), band: 0.12f);
        }
    }
}
