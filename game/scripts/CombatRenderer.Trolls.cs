using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

// The trolls of the troll bridge and the fire that stops their wounds closing (the core's CombatSystem.Searing.cs and
// CityStateSystem.StepToll) as a look:
// - A firebrand: a flame of pitch on a torch in the bearer's free hand (or held up beside it), flickering and leaning back
//   as it walks, throwing sparks and a thread of smoke and lighting the ground round it at night.
// - A troll whose wounds are closing: pale green motes drawn in out of the air to its body, winding tighter as they come,
//   and a slow green breath of light over its back, so it reads from across a fight that this one has to be burned.
// - A seared troll: embers crawling over its hide and a grey smoke rising off it, a scorched dark halo at its feet, and
//   when the fire first catches it a burst of sparks; the motes stop.
// - The toll: each gold piece paid flies from the payer to the nearest troll in a spinning arc and winks in its hand; a unit
//   that cannot pay has a red ring under it and the troll nearest it a red glare.
// Looks only.
public partial class CombatRenderer
{
    private static readonly Color BrandFlame = new(1f, 0.55f, 0.16f), BrandCore = new(1f, 0.9f, 0.55f), BrandSmoke = new(0.28f, 0.26f, 0.24f, 0.45f);
    private static readonly Color MendGreen = new(0.55f, 1f, 0.6f), MendPale = new(0.85f, 1f, 0.85f);
    private static readonly Color SearEmber = new(1f, 0.42f, 0.1f), Char = new(0.08f, 0.06f, 0.05f, 0.5f), TollGold = new(1f, 0.82f, 0.3f), Owed = new(1f, 0.22f, 0.15f);

    /// <summary>Ticks a toll coin takes to fly from the payer to the troll.</summary>
    private const float CoinFlight = 0.7f * Simulation.TicksPerSecond;

    // Who was seared last frame (to burst into sparks when the fire first catches), who had paid (to throw a coin when one
    // pays), and the coins in the air: when paid, payer and troll (unit ids).
    private readonly HashSet<int> _searedSeen = new(), _searedNow = new(), _paidSeen = new(), _paidNow = new();
    private readonly List<(float Born, int From, int To)> _coins = new();
    private readonly List<(float Born, Vector3 At)> _catches = new();

    /// <summary>Firebrands, seared and mending trolls and toll coins drawn last frame: for scripted tests.</summary>
    private int _brandsDrawn, _searedDrawn, _mendingDrawn, _coinsDrawn;
    public string TrollLooks => $"brands_drawn={_brandsDrawn} seared_drawn={_searedDrawn} mending_drawn={_mendingDrawn} toll_coins={_coinsDrawn}";

    private Vector3 Body(int i, float up)
    {
        var u = _sim.Units;
        float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
        return new Vector3(x, u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z) + up, z) * ChunkMesher.BlockSize;
    }

    private void DrawTrolls(double nowD)
    {
        float bs = ChunkMesher.BlockSize;
        float now = (float)nowD;
        var u = _sim.Units;
        var combat = _sim.Combat;
        _brandsDrawn = _searedDrawn = _mendingDrawn = 0;
        _searedNow.Clear();
        int lamps = 0;
        for (int i = 0; i < u.Count; i++)
        {
            bool brand = combat.Brand(i);
            var def = _sim.Content.Units[u.Def[i]];
            bool trollish = def.SearTicks > 0;
            if (!brand && !trollish) continue;
            if (!_fog.Shows(i)) continue;
            int id = u.Id[i];
            _detail = _eye.DistanceSquaredTo(Body(i, 1f)) > 45f * 45f ? 0.5f : 1f;
            if (brand) { DrawBrand(i, id, now, ref lamps); _brandsDrawn++; }
            if (!trollish) continue;
            float tall = 2.6f;
            if (combat.Seared(i))
            {
                _searedNow.Add(id);
                _searedDrawn++;
                DrawSeared(i, id, now, tall, !_searedSeen.Contains(id));
            }
            else if (u.Hp[i] > 0 && u.Hp[i] < _sim.MaxHpOf(i) && def.Regen > 0
                     && !(def.NightRegen && _sim.Conditions.InDaylight(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt())))
            {
                _mendingDrawn++;
                DrawMending(i, id, now, tall, 1f - u.Hp[i] / (float)Math.Max(1, _sim.MaxHpOf(i)));
            }
        }
        _searedSeen.Clear();
        foreach (int id in _searedNow) _searedSeen.Add(id);
        DrawTolls(now, bs);
        _detail = 1f;
    }

    /// <summary>A firebrand's flame in the bearer's free hand, its sparks and smoke, and its light at night.</summary>
    private void DrawBrand(int i, int id, float now, ref int lamps)
    {
        float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        Vector3 head;
        if (_units != null && _units.Fists(id, out _, out var free)) head = free + Vector3.Up * 0.75f * bs;
        else
        {
            // Held up beside the shoulder (drawn far off, not on its bones).
            head = Body(i, 2.2f) + new Vector3(0.4f, 0f, 0.2f) * bs;
        }
        // Leaning back as it walks.
        float vx = (u.X[i] - u.PrevX[i]).ToFloat(), vz = (u.Z[i] - u.PrevZ[i]).ToFloat();
        var lean = new Vector3(-vx, 0f, -vz) * 4f * bs;
        float flick = 0.85f + 0.15f * Mathf.Sin(now * 1.9f + id) + 0.08f * Mathf.Sin(now * 4.7f + id * 3);
        float left = Math.Clamp(_sim.Combat.BrandFor(i) / (float)(8 * Simulation.TicksPerSecond), 0.35f, 1f); // burning low at the end
        float size = 0.34f * bs * flick * left;
        // The torch's shaft down to the hand, then the flame: a soft orange glow, three tongues licking up and wavering,
        // and a small hot heart at their root.
        Streak(head - Vector3.Up * 0.5f * bs, head, 0.05f * bs, new Color(0.25f, 0.16f, 0.08f, 0.9f), 0.2f, 0f);
        Glow(head + Vector3.Up * size * 0.5f, size * 1.5f, With(BrandFlame, 0.5f), 0.45f, 2f, 0.35f);
        for (int t = 0; t < 3; t++)
        {
            float sway = Mathf.Sin(now * (2.3f + t * 0.7f) + id + t * 2.1f);
            var side = new Vector3(Mathf.Cos(t * 2.1f + id), 0f, Mathf.Sin(t * 2.1f + id)) * size * 0.35f;
            float tall = size * (2.6f - 0.5f * t) * (0.85f + 0.15f * sway);
            var tip = head + side * (1f + 0.6f * sway) + Vector3.Up * tall + lean;
            Streak(head + side * 0.4f, tip, size * (0.75f - 0.15f * t), With(t == 0 ? BrandFlame : SearEmber, 0.75f), 0.65f, 0.25f);
        }
        Glow(head + Vector3.Up * size * 0.35f, size * 0.45f, With(BrandCore, 0.9f), 0.9f, 2f);
        int sparks = N(4);
        for (int k = 0; k < sparks; k++)
        {
            float t = (now / (0.9f * Simulation.TicksPerSecond) + Rand((uint)id, k)) % 1f;
            float turn = Rand((uint)id, k + 7) * MathF.Tau + now * 0.05f;
            var q = head + new Vector3(Mathf.Cos(turn) * 0.2f, 0.3f + 1.6f * t, Mathf.Sin(turn) * 0.2f) * bs + lean * t;
            Glow(q, 0.06f * bs * (1f - t), With(BrandCore, 0.9f * (1f - t)), 0.9f, 1.5f);
        }
        float st = (now / (2f * Simulation.TicksPerSecond) + Rand((uint)id, 31)) % 1f;
        Puff(head + Vector3.Up * (0.8f + 2f * st) * bs + lean * (1f + st), (0.18f + 0.35f * st) * bs, With(BrandSmoke, BrandSmoke.A * (1f - st)), st);
        if (lamps < 12 && _sim.Conditions.InDaylight(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) == false)
        {
            Lamp(head, BrandFlame, 0.9f * flick, 6f * bs);
            lamps++;
        }
    }

    /// <summary>A troll whose wounds are closing: motes drawn in to it, winding tighter, and a slow green breath of light.</summary>
    private void DrawMending(int i, int id, float now, float tall, float hurt)
    {
        float bs = ChunkMesher.BlockSize;
        var mid = Body(i, tall * 0.55f);
        int n = N(5 + (int)(6 * hurt));
        for (int k = 0; k < n; k++)
        {
            float t = (now / (1.4f * Simulation.TicksPerSecond) + Rand((uint)id, k + 40)) % 1f;
            float turn = Rand((uint)id, k + 60) * MathF.Tau + t * 3.5f;
            float r = (1.4f * (1f - t) + 0.25f) * bs;
            float y = (Rand((uint)id, k + 80) - 0.5f) * tall * 0.8f * bs * (1f - 0.5f * t);
            var q = mid + new Vector3(Mathf.Cos(turn) * r, y, Mathf.Sin(turn) * r);
            Glow(q, (0.07f + 0.05f * t) * bs, With(k % 3 == 0 ? MendPale : MendGreen, 0.85f * Mathf.Sin(t * MathF.PI)), 0.8f, 1.6f, 0.3f);
        }
        float breath = 0.5f + 0.5f * Mathf.Sin(now * 0.22f + id);
        Glow(mid + Vector3.Up * 0.2f * bs, (0.9f + 0.25f * breath) * bs, With(MendGreen, 0.18f + 0.2f * breath * (0.5f + hurt)), 0.3f, 2.4f, 0.25f);
    }

    /// <summary>A seared troll: embers on its hide, smoke rising off it and a scorched halo at its feet; sparks when it first catches.</summary>
    private void DrawSeared(int i, int id, float now, float tall, bool caught)
    {
        float bs = ChunkMesher.BlockSize;
        var feet = Body(i, 0.06f);
        float left = Math.Clamp(_sim.Combat.SearedFor(i) / (float)_sim.Content.Units[_sim.Units.Def[i]].SearTicks, 0f, 1f);
        int embers = N(6);
        for (int k = 0; k < embers; k++)
        {
            // Crawling over the hide: each ember glows up and dies down in turn.
            float t = (now / (0.8f * Simulation.TicksPerSecond) + Rand((uint)id, k + 100)) % 1f;
            float turn = Rand((uint)id, k + 120) * MathF.Tau + now * 0.02f;
            float y = (0.5f + Rand((uint)id, k + 140) * (tall - 0.7f)) * bs;
            var q = feet + new Vector3(Mathf.Cos(turn) * 0.55f * bs, y, Mathf.Sin(turn) * 0.55f * bs);
            Glow(q, 0.09f * bs, With(SearEmber, (0.4f + 0.6f * left) * Mathf.Sin(t * MathF.PI)), 0.85f, 1.5f, 0.4f);
        }
        int puffs = N(3);
        for (int k = 0; k < puffs; k++)
        {
            float t = (now / (2.2f * Simulation.TicksPerSecond) + k / (float)puffs + Rand((uint)id, 160)) % 1f;
            var q = feet + new Vector3((Rand((uint)id, k + 170) - 0.5f) * 0.6f, tall * 0.7f + 2.2f * t, (Rand((uint)id, k + 180) - 0.5f) * 0.6f) * bs;
            Puff(q, (0.35f + 0.6f * t) * bs, new Color(0.3f, 0.29f, 0.28f, 0.5f * (1f - t) * (0.4f + 0.6f * left)), t + k);
        }
        Pool(feet, 0.9f * bs, With(Char, Char.A * left), 0.05f, 1.2f, 0.7f);
        if (caught)
            for (int k = 0; k < N(10); k++)
            {
                float turn = k * 0.63f + id;
                var q = feet + new Vector3(Mathf.Cos(turn) * 0.7f, tall * 0.6f + 0.4f * Rand((uint)id, k + 200), Mathf.Sin(turn) * 0.7f) * bs;
                Glow(q, 0.12f * bs, With(BrandCore, 0.95f), 0.95f, 1.5f);
            }
    }

    /// <summary>Toll coins flying from payers to the trolls, the wink as one lands, and the red marks of those who cannot pay.</summary>
    private void DrawTolls(float now, float bs)
    {
        var u = _sim.Units;
        _paidNow.Clear();
        _coinsDrawn = 0;
        foreach (var town in _sim.Cities.Towns)
        {
            if (!town.Toll || !_fog.Sees(town.X, town.Z)) continue;
            for (int i = 0; i < u.Count; i++)
            {
                int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                if (Math.Min(town.ColumnDistance(x, z), town.BridgeDistance(x, z)) > town.Def.GuardReach) continue;
                int id = u.Id[i];
                if (town.PaidToll(id))
                {
                    _paidNow.Add(id);
                    if (!_paidSeen.Contains(id) && NearestGuard(town, i) is var g && g >= 0) _coins.Add((now, id, u.Id[g]));
                }
                else if (town.OwesToll(id) && _fog.Shows(i))
                {
                    float pulse = 0.6f + 0.4f * Mathf.Sin(now * 0.5f + id);
                    Ring(Body(i, 0.06f), 0.6f * bs, With(Owed, 0.5f * pulse), 0.15f, 0.5f, 0.6f);
                    if (NearestGuard(town, i) is var t && t >= 0)
                    {
                        // The troll's glare: two small red eyes burning brighter.
                        Glow(Body(t, 2.35f), 0.22f * bs, With(Owed, 0.7f * pulse), 0.9f, 1.8f, 0.2f);
                    }
                }
            }
        }
        _paidSeen.Clear();
        foreach (int id in _paidNow) _paidSeen.Add(id);
        int kept = 0;
        for (int k = 0; k < _coins.Count; k++)
        {
            var c = _coins[k];
            float f = (now - c.Born) / CoinFlight;
            int a = u.IndexOf(c.From), b = u.IndexOf(c.To);
            if (f >= 1f || f < 0f || a < 0 || b < 0)
            {
                if (f >= 1f && b >= 0) _catches.Add((now, Body(b, 1.6f)));
                continue;
            }
            _coins[kept++] = c;
            var from = Body(a, 1.4f);
            var to = Body(b, 1.6f);
            var p = from.Lerp(to, f) + Vector3.Up * (1.6f * bs * 4f * f * (1f - f));
            float spin = now * 1.3f + c.From;
            Glint(p, 0.16f * bs * (0.75f + 0.25f * Mathf.Abs(Mathf.Cos(spin))), With(TollGold, 0.95f), spin);
            Glow(p, 0.12f * bs, With(TollGold, 0.8f), 0.9f, 1.8f, 0.3f);
            _coinsDrawn++;
        }
        _coins.RemoveRange(kept, _coins.Count - kept);
        int keep = 0;
        for (int k = 0; k < _catches.Count; k++)
        {
            float f = (now - _catches[k].Born) / (0.4f * Simulation.TicksPerSecond);
            if (f >= 1f) continue;
            _catches[keep++] = _catches[k];
            Glow(_catches[k].At, (0.25f + 0.25f * f) * bs, With(TollGold, 0.9f * (1f - f)), 0.95f, 1.6f);
        }
        _catches.RemoveRange(keep, _catches.Count - keep);
    }

    /// <summary>The standing guard of the town nearest unit i, or -1.</summary>
    private int NearestGuard(CityState town, int i)
    {
        var u = _sim.Units;
        int best = -1;
        long bestD = long.MaxValue;
        foreach (int gid in town.Guards)
        {
            int g = u.IndexOf(gid);
            if (g < 0) continue;
            long dx = (u.X[g] - u.X[i]).FloorToInt(), dz = (u.Z[g] - u.Z[i]).FloorToInt();
            long d = dx * dx + dz * dz;
            if (d < bestD) (best, bestD) = (g, d);
        }
        return best;
    }
}
