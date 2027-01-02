using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What a cavalry charge looks like (the core's CombatSystem.Charges.cs):
/// <list type="bullet">
/// <item>The run-up: a rider whose next blow is a charge throws up dust and clods behind it as it gallops, thicker the
/// faster it goes, and a low streak of its side's colour runs along the ground under it.</item>
/// <item>The impact: a white flash and a short hard light where it struck, a shock wave of dust thrown forward along the
/// charge, clods and stones kicked out ahead, a ring of pale dust rolling out, and the word "Charge!" (or "Ridden
/// down!" when the blow kills).</item>
/// <item>Bowled over: a smaller burst of dust under each foe beside the struck that goes down, thrown the way the
/// charge went.</item>
/// </list>
/// The bodies thrown back and down are UnitRenderer's (its combo knocks). Nothing here is part of the game state, and its
/// dice are each charge's own, so a replay looks the same.
/// </summary>
public partial class CombatRenderer
{
    private static readonly Color ChargeDust = new(0.7f, 0.62f, 0.5f, 1f);
    private static readonly Color ChargeClod = new(0.36f, 0.27f, 0.18f, 1f);
    private int _chargeTrails;

    /// <summary>For scripted checks: riders drawn galloping into a charge this frame.</summary>
    public string DescribeCharges() => $"charge_trails={_chargeTrails} charges={_sim.Combat.ChargeImpacts} bowled={_sim.Combat.BowledOver} " +
        $"charges_stopped={_sim.Combat.ChargesStopped} wheels={_sim.Combat.Wheels}";

    /// <summary>Riders galloping with a charge ready: dust and clods kicked up behind them.</summary>
    private void DrawGallops()
    {
        var u = _sim.Units;
        var combat = _sim.Combat;
        float bs = ChunkMesher.BlockSize;
        _chargeTrails = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Order[i] != UnitOrder.Chase || !_fog.Shows(i)) continue;
            int gallop = combat.GallopOf(i);
            if (gallop <= 0) continue;
            var foot = TeamFoot(i);
            if (_eye.DistanceSquaredTo(foot) > 90f * 90f) continue;
            var was = new Vector3(u.PrevX[i].ToFloat(), 0, u.PrevZ[i].ToFloat()) * bs;
            var dir = Flat(new Vector3(u.X[i].ToFloat(), 0, u.Z[i].ToFloat()) * bs - was);
            if (dir.LengthSquared() < 1e-6f) continue;
            _chargeTrails++;
            float pace = gallop / (float)CombatSystem.GallopPercent, ready = combat.ChargeReady(i) ? 1f : 0.5f;
            var team = UnitRenderer.TeamColors[u.Owner[i] & 7];
            // A low streak of its colour along the ground under it, longer the faster it goes.
            Streak(foot - dir * ((0.6f + 1.8f * pace) * bs), foot + dir * (0.3f * bs), 0.18f * bs, With(team.Lerp(TeamGold, 0.3f), (0.15f + 0.3f * pace) * ready), hot: 0.4f);
            // Dust kicked up behind, drifting and thinning: a few puffs at fixed points behind the hooves.
            for (int k = 0; k < 4; k++)
            {
                float f = (_time * 3.2f + k / 4f + u.Id[i] * 0.31f) % 1f;
                float side = (k % 2 == 0 ? 1f : -1f) * 0.25f * bs;
                var p = foot - dir * ((0.4f + 1.6f * f) * bs) + dir.Cross(Vector3.Up) * side + Vector3.Up * ((0.15f + 0.6f * f) * bs);
                Puff(p, (0.35f + 0.6f * f) * bs, With(ChargeDust, (0.3f + 0.4f * pace) * (1f - f)), k * 0.21f + u.Id[i] * 0.07f);
            }
            // A clod now and then, flung up and back.
            float c = (_time * 2.1f + u.Id[i] * 0.53f) % 1f;
            if (ready > 0.9f)
            {
                var q = foot - dir * ((0.3f + 1.2f * c) * bs) + Vector3.Up * ((1.1f * c - 1.2f * c * c) * bs);
                Glow(q, 0.07f * bs, With(ChargeClod, 0.9f * (1f - c)), hot: 0f, falloff: 1f);
            }
        }
    }

    /// <summary>A charge landing: the flash, the shock thrown forward, clods and the rolling dust.</summary>
    private void DrawImpact(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by, int foe, Color team)
    {
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        float f = age / CombatSystem.ComboShownTicks, fade = 1f - f;
        var struck = foe >= 0 ? TeamAt(foe, 1.2f) : at;
        var rider = by >= 0 ? TeamAt(by, 1.2f) : struck - Vector3.Right * bs;
        var dir = Flat(struck - rider);
        if (dir.LengthSquared() < 1e-6f) dir = new Vector3(Mathf.Cos(seed), 0, Mathf.Sin(seed));
        var side = dir.Cross(Vector3.Up);
        var ground = OnGround(struck, c.Y);
        if (age < 6f)
        {
            float g = 1f - age / 6f;
            Glow(struck, (0.5f + 0.9f * (1f - g)) * bs, With(Colors.White, g * g), hot: 1f, falloff: 1.5f);
            Glint(struck, (0.9f + 1.2f * (1f - g)) * bs, With(team.Lerp(TeamSpark, 0.6f), g), turn: seed * 0.001f);
            if (age < 3f) Lamp(struck, TeamSpark, 4f * (1f - age / 3f), 8f * bs);
        }
        // The shock thrown forward along the charge: a fan of dust streaks out ahead of the struck.
        int n = N(9);
        for (int k = 0; k < n; k++)
        {
            float turn = ((k + 0.5f) / n - 0.5f) * 1.6f + (Rand(seed, k) - 0.5f) * 0.2f;
            float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
            var way = new Vector3(dir.X * cs - dir.Z * sn, 0, dir.X * sn + dir.Z * cs);
            float len = (1.2f + 2.2f * Rand(seed, k + 10)) * bs * Ease(Math.Min(1f, age / 5f));
            var from = ground + way * (0.3f * bs) + Vector3.Up * (0.2f * bs);
            StreakOn(_puffs, from, from + way * len + Vector3.Up * (0.25f * bs), (0.35f + 0.3f * f) * bs, With(ChargeDust, 0.55f * fade * fade), 0f);
        }
        // Clods and stones kicked out ahead and up.
        Shards(ground + Vector3.Up * (0.2f * bs), t, seed, N(10), 6f * bs, 0.08f * bs, With(ChargeClod, 0.95f), 0.7f, fall: 9f);
        // The ring of dust rolling out, pushed forward.
        DustRing(ground + dir * (0.6f * bs * Ease(f)), (0.5f + 2.6f * Ease(f)) * bs, With(ChargeDust, 0.6f * fade * fade), band: 0.45f);
        Ring(ground, (0.4f + 2.2f * Ease(Math.Min(1f, f * 1.6f))) * bs, With(team.Lerp(TeamSpark, 0.5f), 0.7f * fade * fade), band: 0.08f, hot: 0.6f, body: 0.4f);
        for (int k = 0; k < N(5); k++)
        {
            float r = Rand(seed, k + 60);
            var p = ground + dir * ((0.4f + 1.4f * r) * (0.4f + f) * bs) + side * ((Rand(seed, k + 70) - 0.5f) * 1.6f * bs) + Vector3.Up * ((0.3f + 1.1f * f * r) * bs);
            Puff(p, (0.35f + 0.6f * f) * bs, With(ChargeDust, 0.5f * fade * fade), r);
        }
    }

    /// <summary>A foe beside the struck bowled over: a smaller burst of dust under it, thrown the way the charge went.</summary>
    private void DrawBowled(in CombatSystem.ComboMove c, Vector3 at, float age, uint seed, int by, int foe)
    {
        float bs = ChunkMesher.BlockSize, t = age / Simulation.TicksPerSecond;
        float f = age / CombatSystem.ComboShownTicks, fade = 1f - f;
        var down = foe >= 0 ? TeamAt(foe, 0.6f) : at;
        var rider = by >= 0 ? TeamAt(by, 0.6f) : down - Vector3.Right * bs;
        var dir = Flat(down - rider);
        if (dir.LengthSquared() < 1e-6f) dir = Vector3.Right;
        var ground = OnGround(down, c.Y);
        if (age < 4f) Glow(down, 0.5f * bs, With(TeamSpark, 0.6f * (1f - age / 4f)), hot: 0.8f);
        Shards(ground + Vector3.Up * (0.15f * bs), t, seed, N(5), 4f * bs, 0.06f * bs, With(ChargeClod, 0.9f), 0.55f, fall: 9f);
        DustRing(ground + dir * (0.4f * bs * Ease(f)), (0.3f + 1.4f * Ease(f)) * bs, With(ChargeDust, 0.5f * fade * fade), band: 0.4f);
        for (int k = 0; k < N(3); k++)
        {
            float r = Rand(seed, k + 80);
            Puff(ground + dir * ((0.3f + 0.8f * r) * bs) + Vector3.Up * ((0.2f + 0.6f * f) * bs), (0.3f + 0.4f * f) * bs, With(ChargeDust, 0.45f * fade * fade), r);
        }
    }
}
