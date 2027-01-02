using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What goes with soldiers' doings between fights (<see cref="UnitRenderer.HeldThings"/>, <see cref="UnitRenderer.ChoreMoments"/>):
/// the lit torch in the hand of one sent to burn a town and that torch in the air and on the roof, the linen run from the
/// hand round a wound, the splinters and dust of a door kicked in, a ruin's stones heaved up and thrown aside and the dust
/// brushed off what was under them, a flask, and the shine of a find held up.
/// </summary>
public partial class CombatRenderer
{
    private const int MostChores = 200, MostTorchLamps = 10;
    private static readonly Color LinenWhite = new(0.86f, 0.82f, 0.72f), Leather = new(0.33f, 0.2f, 0.11f), LeatherLight = new(0.5f, 0.33f, 0.18f), FindGold = new(1f, 0.79f, 0.3f), TorchWood = new(0.27f, 0.17f, 0.09f);

    private readonly List<(UnitRenderer.ChoreMoment What, int Id, Vector3 From, Vector3 At, Vector3 Way, Vector3 To, float Size, float Born, uint Seed)> _chores = new();
    private uint _choreSeed;
    private int _torchesDrawn, _torchesLanded;

    /// <summary>For scripted tests: torches drawn in a hand and come down on a roof so far.</summary>
    public string DescribeChores() => $"torches_drawn={_torchesDrawn} torches_landed={_torchesLanded}";

    private void DrawChores()
    {
        if (_units == null) return;
        float bs = ChunkMesher.BlockSize;
        int lamps = 0;
        foreach (var h in _units.HeldThings)
        {
            if (!_units.Fists(h.Id, out var weapon, out var free)) continue;
            bool far = _eye.DistanceSquaredTo(free) > 30f * 30f;
            var hand = h.Weapon ? weapon : free;
            switch (h.What)
            {
                case UnitRenderer.HeldThing.Torch:
                    HeldTorch(h.Id, free, h.Much, h.Way, h.Going, h.Size, h.Hurl, far, ref lamps);
                    break;
                case UnitRenderer.HeldThing.Stone:
                {
                    // Between its hands, or in the one.
                    var p = weapon.DistanceTo(free) < 0.45f * h.Size ? 0.5f * (weapon + free) : hand;
                    Boulder(p + h.Way * (0.05f * h.Size) - Vector3.Up * (0.02f * h.Size), 0.2f * h.Size, Basis.FromEuler(new Vector3(0.4f, h.Id, 0.2f)), (uint)(h.Id * 131 + 7));
                    break;
                }
                case UnitRenderer.HeldThing.Linen when !far:
                    HeldLinen(h.Id, hand, h.Much, h.Part, h.Size);
                    break;
                case UnitRenderer.HeldThing.Flask when !far:
                {
                    // Tipped up as it drinks.
                    var up = (Vector3.Up - h.Way * (1.5f * h.Much)).Normalized();
                    Stick(free + up * (0.03f * h.Size), up, 0.11f * h.Size, 0.075f * h.Size, Leather);
                    Stick(free + up * (0.1f * h.Size), up, 0.05f * h.Size, 0.03f * h.Size, LeatherLight);
                    break;
                }
                case UnitRenderer.HeldThing.Find:
                {
                    var p = hand + Vector3.Up * (0.09f * h.Size);
                    Tumble(p, 0.1f * h.Size, FindGold, _time * 1.4f, 5);
                    Tumble(p, 0.075f * h.Size, FindGold.Lightened(0.35f), _time * 1.4f + 0.8f, 5);
                    float glint = 0.6f + 0.4f * MathF.Sin(_time * 7f);
                    Glow(p, (0.3f + 0.1f * glint) * h.Size, With(FindGold, 0.55f * h.Much), 0.8f, 2f);
                    for (int k = 0; k < 4; k++)
                    {
                        // Four rays that turn slowly.
                        var (s, c) = MathF.SinCos(_time * 0.7f + k * MathF.PI / 2f);
                        var ray = (_right * c + _up * s) * ((0.2f + 0.16f * glint) * h.Size);
                        Streak(p + ray, p, 0.035f * h.Size, With(FindGold, 0.8f * h.Much), 0.9f);
                    }
                    Lamp(p, FindGold, 0.5f * h.Much, 2.5f);
                    break;
                }
            }
        }
        foreach (var (what, id, at, way, to, size) in _units.ChoreMoments)
        {
            if (_chores.Count >= MostChores) break;
            var from = _units.Fists(id, out _, out var hand) ? hand : at + Vector3.Up * size;
            _chores.Add((what, id, from, at, way, to, size, _time, ++_choreSeed * 6841 + 53));
        }
        for (int i = _chores.Count - 1; i >= 0; i--)
        {
            var (what, id, from, at, way, to, size, born, seed) = _chores[i];
            float t = _time - born, life = what switch
            {
                UnitRenderer.ChoreMoment.Hurled => UnitRenderer.TorchFlight(from.DistanceTo(to)) + 0.9f, UnitRenderer.ChoreMoment.StoneTossed => 3.2f, UnitRenderer.ChoreMoment.Kicked => 1.4f,
                UnitRenderer.ChoreMoment.Found => 0.9f, UnitRenderer.ChoreMoment.Brushed => 0.8f, _ => 0f,
            };
            if (t >= life || t < 0f) { _chores.RemoveAt(i); continue; }
            bool far = _eye.DistanceSquaredTo(at) > 32f * 32f;
            _detail = far ? 0.5f : 1f;
            var fx = new Fx { Ground = at.Y, Level = (int)MathF.Round(at.Y / bs) };
            switch (what)
            {
                case UnitRenderer.ChoreMoment.Hurled:
                    FlyingTorch(from, to, t, size, seed, far, ref lamps);
                    break;
                case UnitRenderer.ChoreMoment.Kicked:
                    Cloud(to - Vector3.Up * (0.3f * size), t, seed, N(5), 0.14f * size, 0.34f * size, 0.16f, 0.07f * size, 0.24f * size, 1.1f, 0.4f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.02f, -way);
                    if (far) break;
                    _fade = 1f - Math.Max(0f, t - 1f) / 0.4f;
                    Chips(to, -way, t, seed + 3, 7, 2f, 0.035f * size, in fx, Leather.Lerp(LeatherLight, 0.5f), LeatherLight, thin: 0.35f);
                    break;
                case UnitRenderer.ChoreMoment.StoneTossed:
                    TossedStone(from, at, way, t, size, id, seed, in fx, far);
                    break;
                case UnitRenderer.ChoreMoment.Brushed:
                    if (!far) Cloud(from - Vector3.Up * (0.04f * size), t, seed, 2, 0.06f * size, 0.22f * size, 0.08f, 0.04f * size, 0.13f * size, 0.8f, 0.34f, Soil.Lerp(DustTan, 0.7f), DustTan, 0.02f, way.Cross(Vector3.Up) * (seed % 2 == 0 ? 1f : -1f));
                    break;
                case UnitRenderer.ChoreMoment.Found:
                {
                    var p = from + Vector3.Up * (0.3f * size);
                    Glow(p, (0.4f + 1.4f * t) * size, With(FindGold, 0.5f * (1f - t / life)), 0.7f, 2f);
                    Shards(p, t, seed, N(9), 1.5f * size, 0.03f * size, FindGold, life);
                    break;
                }
            }
            _fade = 1f;
        }
        (_detail, _fade) = (1f, 1f);
    }

    /// <summary>A lit torch in a hand: a stick bound with tarred cloth, and a fire on the end of it that streams back as its bearer runs.</summary>
    private void HeldTorch(int id, Vector3 hand, float much, Vector3 way, Vector3 going, float size, float hurl, bool far, ref int lamps)
    {
        _torchesDrawn++;
        // Upright and a little forward; laid back over the shoulder as it is thrown, held down to what it kindles.
        var along = hurl < 0f ? way * 0.9f - Vector3.Up * 0.35f : Vector3.Up + way * 0.28f;
        if (hurl > 0f) along = along.Normalized().Lerp(-way * 0.75f + Vector3.Up * 0.6f, Mathf.SmoothStep(0f, 0.3f, hurl)).Lerp(way * 0.9f + Vector3.Up * 0.5f, Mathf.SmoothStep(0.4f, 0.5f, hurl));
        along = along.Normalized();
        Torch(hand + along * (0.12f * size), along, going, size, much, (uint)(id * 97 + 13), far);
        if (lamps < MostTorchLamps && _sim.Conditions.Part != DayPart.Day)
        {
            Lamp(hand + Vector3.Up * (0.5f * size), Ember, 0.9f * much * (0.88f + 0.12f * MathF.Sin(_time * 13f + id)), 3.6f);
            lamps++;
        }
    }

    /// <summary>A torch, its middle at <paramref name="p"/>, its burning end along <paramref name="along"/>; <paramref name="going"/>: how fast it goes through the air, which blows its flame back.</summary>
    private void Torch(Vector3 p, Vector3 along, Vector3 going, float size, float burns, uint seed, bool far)
    {
        Stick(p, along, 0.46f * size, 0.035f * size, TorchWood);
        var head = p + along * (0.24f * size);
        Stick(head, along, 0.1f * size, 0.065f * size, TorchWood.Darkened(0.55f));
        if (burns <= 0f) return;
        float flick = 0.86f + 0.1f * MathF.Sin(_time * 17f + seed) + 0.08f * MathF.Sin(_time * 29f + seed * 1.7f), high = 0.36f * size * flick * burns;
        var lean = -going * 0.085f;
        if (lean.Length() > 0.34f * size) lean = lean.Normalized() * (0.34f * size);
        float sway = 0.045f * size * MathF.Sin(_time * 9f + seed);
        lean += _right * sway;
        Tongue(head, high * (1f - 0.9f * lean.Length() / size), 0.13f * size, lean, 0.95f);
        if (!far) Tongue(head + _right * (0.03f * size), 0.62f * high, 0.09f * size, lean * 0.6f - _right * (1.6f * sway), 0.8f);
        Glow(head + Vector3.Up * (0.1f * size), 0.34f * size, With(Ember, 0.32f * burns), 0.4f, 2f);
        if (far) return;
        for (int k = 0; k < 3; k++)
        {
            float u = (_time * 1.25f + Rand(seed, k)) % 1f;
            Glow(head + lean * (1f + 2.5f * u) + new Vector3(0.07f * MathF.Sin(seed + k * 2f + u * 5f), 0.2f + 0.5f * u, 0.07f * MathF.Cos(seed + k + u * 4f)) * size, 0.016f * size, With(Hot, 0.9f * burns * (1f - u)), 1f, 1.4f);
        }
        float s = (_time * 0.8f + Rand(seed, 9)) % 1f;
        Puff(head + lean * (1.5f + 2f * s) + Vector3.Up * ((0.32f + 0.5f * s) * size), (0.05f + 0.11f * s) * size, With(Soot, 0.3f * burns * (1f - s)), s);
    }

    /// <summary>A torch end over end through the air from a hand to a roof, and the fire it bursts into there.</summary>
    private void FlyingTorch(Vector3 from, Vector3 to, float t, float size, uint seed, bool far, ref int lamps)
    {
        float flies = UnitRenderer.TorchFlight(from.DistanceTo(to)), u = t / flies, high = 0.35f + 0.12f * from.DistanceTo(to);
        var way = Flat(to - from);
        if (u < 1f)
        {
            Vector3 On(float v) => from.Lerp(to, v) + Vector3.Up * (4f * high * v * (1f - v));
            var p = On(u);
            var goes = (On(Math.Min(1f, u + 0.03f)) - On(Math.Max(0f, u - 0.03f))) / (0.06f * flies);
            float spin = 0.6f - t * 13f;
            var along = way * MathF.Cos(spin) + Vector3.Up * MathF.Sin(spin);
            // What it leaves on its way: a tail of fire, and sparks that fall out of it.
            Streak(On(Math.Max(0f, u - 0.16f)), p, 0.13f * size, With(FireRed, 0.55f), 0.2f, 0.5f);
            Streak(On(Math.Max(0f, u - 0.08f)), p, 0.08f * size, With(Ember, 0.8f), 0.8f, 0.2f);
            for (int k = 1; k <= N(5); k++)
            {
                float ago = 0.05f * k + 0.03f * Rand(seed, k);
                if (t < ago) break;
                var q = On((t - ago) / flies) + new Vector3(Rand(seed, k + 20) - 0.5f, -2.2f * ago * ago * 2f, Rand(seed, k + 30) - 0.5f) * (0.5f * size);
                Glow(q, 0.022f * size, With(Hot, 1f - ago / 0.35f), 1f, 1.4f);
            }
            Torch(p, along, goes * 0.25f, size, 1f, seed, far);
            if (lamps < MostTorchLamps && _sim.Conditions.Part != DayPart.Day) { Lamp(p, Ember, 1.1f, 4f); lamps++; }
            return;
        }
        float since = t - flies, left = Math.Max(0f, 1f - since / 0.9f);
        if (since < 0.07f && !_landedTorches.Contains(seed)) { _landedTorches.Add(seed); _torchesLanded++; if (_landedTorches.Count > 64) _landedTorches.RemoveAt(0); }
        // It breaks on the roof in a splash of fire that runs out round it.
        Shards(to, since, seed, N(10), 2.1f * size, 0.035f * size, Ember, 0.6f, 6f);
        for (int k = 0; k < N(5); k++)
        {
            float turn = (k + Rand(seed, 50 + k)) * MathF.Tau / 5f, outTo = (0.08f + 0.34f * Ease(Math.Min(1f, since / 0.35f))) * size;
            var foot = to + new Vector3(MathF.Cos(turn), 0f, MathF.Sin(turn)) * outTo;
            Tongue(foot, (0.3f + 0.3f * Rand(seed, 60 + k)) * size * left * (0.8f + 0.2f * MathF.Sin(_time * 19f + k)), 0.16f * size, _right * (0.05f * size * MathF.Sin(_time * 11f + k)), left);
        }
        Glow(to + Vector3.Up * (0.15f * size), (0.5f + 0.5f * since) * size, With(Ember, 0.5f * left), 0.5f, 2f);
        Puff(to + Vector3.Up * ((0.3f + 0.9f * since) * size), (0.2f + 0.4f * since) * size, With(Soot, 0.35f * left), 0.3f);
        Lamp(to + Vector3.Up * 0.4f, Ember, 1.6f * left, 4f);
    }

    private readonly List<uint> _landedTorches = new();

    /// <summary>Linen from the roll in its hand to the wound that is bound with it, sagging a little between the turns.</summary>
    private void HeldLinen(int id, Vector3 hand, float much, BodyPart part, float size)
    {
        // The roll, smaller with every turn.
        float roll = (0.075f - 0.035f * much) * size;
        Tumble(hand + Vector3.Up * (0.02f * size), roll, LinenWhite, 0.5f, 3);
        if (!_units!.TryWound(id, part, out var wound)) return;
        var mid = 0.5f * (hand + wound) - Vector3.Up * (0.06f * size);
        var a = mid - hand;
        var b = wound - mid;
        if (a.Length() + b.Length() > 0.9f * size) return;
        Ribbon(hand, mid, 0.05f * size, LinenWhite);
        Ribbon(mid, wound, 0.05f * size, LinenWhite.Darkened(0.07f));
    }

    /// <summary>A flat band of cloth from <paramref name="a"/> to <paramref name="b"/>.</summary>
    private void Ribbon(Vector3 a, Vector3 b, float wide, Color c)
    {
        var along = b - a;
        float far = along.Length();
        if (far < 0.01f) return;
        along /= far;
        var side = along.Cross(_back);
        side = side.LengthSquared() > 1e-5f ? side.Normalized() : Vector3.Right;
        _shots.Add(side * wide, along.Cross(side).Normalized() * 0.008f, along * (far * 1.04f), 0.5f * (a + b), c);
    }

    /// <summary>A stone of an old ruin thrown aside: over, down with a puff of dust, a roll, and there it lies a while.</summary>
    private void TossedStone(Vector3 from, Vector3 at, Vector3 way, float t, float size, int id, uint seed, in Fx fx, bool far)
    {
        var side = way.Cross(Vector3.Up) * (_units != null && _units.Fists(id, out var w, out var f) && (f - w).Dot(way.Cross(Vector3.Up)) < 0f ? -1f : 1f);
        var v = (side * 1.5f + way * 0.35f + Vector3.Up * 1.3f) * MathF.Sqrt(size);
        float h = Math.Max(0.05f, from.Y - at.Y - 0.08f * size), land = (v.Y + MathF.Sqrt(v.Y * v.Y + 2f * Gravity * h)) / Gravity;
        Vector3 p;
        float turn;
        if (t < land) (p, turn) = (from + v * t - Vector3.Up * (0.5f * Gravity * t * t), 5f * t);
        else
        {
            float u = Math.Min(0.45f, t - land), rolls = u * (1f - u);
            p = from + v * land + Flat(v) * (0.7f * rolls);
            p.Y = GroundAt(p.X, p.Z, fx.Level) + 0.06f * size + 0.05f * size * MathF.Abs(MathF.Sin(MathF.PI * Math.Min(1f, u / 0.3f))) * (1f - u / 0.45f);
            turn = 5f * land + 4f * rolls;
        }
        float gone = 1f - Math.Max(0f, t - 2.6f) / 0.6f;
        var axis = (Vector3.Up.Cross(side) + way * 0.2f).Normalized();
        Boulder(p, 0.2f * size * gone, new Basis(axis, turn), (uint)(id * 131 + 7));
        if (t <= land || far) return;
        var down = from + v * land;
        down.Y = GroundAt(down.X, down.Z, fx.Level);
        Cloud(down, t - land, seed, 4, 0.06f * size, 0.26f * size, 0.14f, 0.05f * size, 0.17f * size, 0.9f, 0.4f, Soil.Lerp(DustTan, 0.6f), DustTan, 0.02f);
    }
}
