using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// Basilisks as a look (the core's CombatSystem.Gaze.cs). As one fixes on its prey its eyes flare green and the cone of its
// stare is marked on the ground, an arc of green light out at its reach and two faint lines along its edges, brightening
// as the warning runs out, so a player who watches knows where not to stand and has the moment to step out of it. While it
// stares a beam of green fire runs from its eyes down the line, and those caught in it shed grey grit as the stone climbs
// them (the shader draws the stone itself: DetailShader.Stone). Turned wholly to stone, a grey puff settles over the unit
// and dust spreads at its feet; chipped free, the stone shell bursts off it in chips and dust; crumbled, it falls to a heap
// of stone pieces in a cloud. A soldier diving out of its eyes kicks up dust where it springs. Looks only.
public partial class CombatRenderer
{
    private static readonly Color GazeGreen = new(0.47f, 1f, 0.43f, 1f);
    private static readonly Color GazePale = new(0.82f, 1f, 0.78f, 1f);
    private static readonly Color StoneGrit = new(0.6f, 0.59f, 0.56f, 1f);
    private static readonly Color StoneGritDark = new(0.38f, 0.38f, 0.37f, 1f);
    private static readonly Color StoneDust = new(0.68f, 0.66f, 0.62f, 1f);

    /// <summary>For scripted tests: stares drawn, those caught shedding grit, and the stone shifts drawn (petrified, freed, crumbled).</summary>
    public string DescribeGazes() => $"stares_drawn={_staresDrawn} stoning_drawn={_stoningDrawn} stone_bursts={_stoneBursts} statues_crumbled_drawn={_crumblesDrawn}";
    private int _staresDrawn, _stoningDrawn, _stoneBursts, _crumblesDrawn;
    private long _lastShiftDrawn = -1;

    private void DrawBasilisks()
    {
        if (!_sim.Content.AnyGaze) return;
        var u = _sim.Units;
        var combat = _sim.Combat;
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick - 1 + _alpha;
        float tps = Simulation.TicksPerSecond;
        bool counted = false;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Gaze is { } gaze)
            {
                bool warn = combat.GazeWarning(i), stare = combat.Staring(i);
                if (!warn && !stare || !_fog.Shows(i)) continue;
                float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
                float gx = u.GlareX[i], gz = u.GlareZ[i], gl = MathF.Sqrt(gx * gx + gz * gz);
                if (gl < 1f) continue;
                var fwd = new Vector3(gx / gl, 0f, gz / gl);
                float ground = (u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z)) * bs;
                var feet = new Vector3(x * bs, ground, z * bs);
                var eyes = feet + fwd * (1.6f * bs) + Vector3.Up * (1.2f * bs);
                // How far through the warning it is (0..1), or 1 staring.
                float left = u.GazeLeft[i] - _alpha;
                float f = stare ? 1f : Math.Clamp(1f - (left - gaze.StareTicks) / Math.Max(1, gaze.WarnTicks), 0f, 1f);
                float flick = 0.85f + 0.15f * Mathf.Sin(now * 1.7f + u.Id[i]);
                // The eyes flaring, and their light on the ground round it.
                Glow(eyes, (0.35f + 0.35f * f) * bs * flick, With(GazeGreen, 0.7f + 0.3f * f), 0.9f, 2f, 0.25f);
                Lamp(eyes, GazeGreen, (0.8f + 2.2f * f) * flick, (4f + 4f * f) * bs);
                // The cone of its stare on the ground: an arc at its reach and its two edges.
                float cos = gaze.Cone / 100f, half = MathF.Acos(Math.Clamp(cos, -1f, 1f)) / MathF.PI;
                float reach = gaze.Range * bs;
                var mark = feet + Vector3.Up * (0.08f * bs);
                float a = stare ? 0.55f : 0.2f + 0.45f * f * (0.75f + 0.25f * Mathf.Sin(now * (0.6f + 1.4f * f)));
                GroundArc(mark, fwd, reach, With(GazeGreen, a), half, 0.05f, 0.5f, 0.5f);
                float side = MathF.Sqrt(Math.Max(0f, 1f - cos * cos));
                var right = new Vector3(fwd.Z, 0f, -fwd.X);
                foreach (float s in stackalloc float[] { -1f, 1f })
                {
                    var edge = (fwd * cos + right * (s * side)) * reach;
                    Streak(mark, mark + edge, 0.06f * bs, With(GazeGreen, 0.6f * a), 0.4f, 0.3f);
                }
                if (stare)
                {
                    if (!counted) { _staresDrawn++; counted = true; }
                    // The beam: green fire from its eyes down the line to the prey, or on to its reach.
                    int prey = u.IndexOf(u.GazeAt[i]);
                    Vector3 end;
                    if (prey >= 0)
                    {
                        float px = Mathf.Lerp(u.PrevX[prey].ToFloat(), u.X[prey].ToFloat(), _alpha), pz = Mathf.Lerp(u.PrevZ[prey].ToFloat(), u.Z[prey].ToFloat(), _alpha);
                        end = new Vector3(px * bs, (u.Y[prey] + ChunkRenderer.GroundDrop(px, u.Y[prey], pz) + 1f) * bs, pz * bs);
                    }
                    else end = eyes + fwd * reach;
                    float throb = 0.8f + 0.2f * Mathf.Sin(now * 2.3f + u.Id[i]);
                    Streak(eyes, end, 0.16f * bs * throb, With(GazeGreen, 0.65f), 0.8f, 0.25f);
                    Streak(eyes, end, 0.05f * bs, With(GazePale, 0.9f), 1f);
                    int n = N(6);
                    for (int k = 0; k < n; k++)
                    {
                        float t = (now / (0.45f * tps) + k / (float)n) % 1f;
                        Glow(eyes.Lerp(end, t), 0.14f * bs * (1f - 0.4f * t), With(GazePale, 0.8f * (1f - t)), 0.9f, 1.6f);
                    }
                }
                continue;
            }
            // Caught in a stare: grit falling off it as the stone climbs, a little dust.
            if (u.Stoning[i] > 0 && u.Petrified[i] == 0 && u.StonedAt[i] >= _sim.Tick - 1 && _fog.Shows(i))
            {
                _stoningDrawn++;
                float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
                float f = u.Stoning[i] / (float)CombatSystem.StoneFull;
                var p = new Vector3(x * bs, (u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z) + 0.2f + 1.6f * f) * bs, z * bs);
                int n = N(2 + (int)(4 * f));
                for (int k = 0; k < n; k++)
                {
                    float t = (now / (0.5f * tps) + k / (float)n + u.Id[i] * 0.13f) % 1f;
                    float ang = k * 2.4f + u.Id[i];
                    var q = p + new Vector3(Mathf.Cos(ang) * 0.3f * bs, -t * (0.2f + 1.4f * f) * bs, Mathf.Sin(ang) * 0.3f * bs);
                    float m = 0.05f * bs;
                    _ready.Add(Vector3.Right * m, Vector3.Up * m, Vector3.Back * m, q, k % 2 == 0 ? StoneGrit : StoneGritDark);
                }
                Glow(p, 0.5f * bs, With(GazeGreen, 0.25f + 0.2f * f), 0.4f, 1.8f);
            }
        }
        foreach (var c in combat.StoneShifts)
        {
            float age = (now - c.Tick) / tps;
            if (age < 0f || !_fog.Sees(c.X.FloorToInt(), c.Z.FloorToInt())) continue;
            bool fresh = c.Tick > _lastShiftDrawn;
            var feet = new Vector3(c.X.ToFloat() * bs, (c.Y + 0.05f) * bs, c.Z.ToFloat() * bs);
            feet.Y = GroundAt(feet.X, feet.Z, c.Y) + 0.05f * bs;
            var fx = new Fx { Level = c.Y, Ground = GroundAt(feet.X, feet.Z, c.Y) };
            uint seed = Mix((uint)c.Tick * 2654435761u ^ (uint)c.Id * 40503u ^ (uint)c.Kind);
            switch (c.Kind)
            {
                case CombatSystem.ShiftKind.Petrified:
                {
                    if (age > 1.8f) break;
                    float g = age / 1.8f;
                    // The last of it going grey: a puff that sinks over it, dust spreading at its feet, the green light going out.
                    Puff(feet + Vector3.Up * ((1.4f - 0.7f * g) * bs), (0.9f - 0.3f * g) * bs, With(StoneDust, 0.65f * (1 - g)), seed: c.Id * 0.17f);
                    DustRing(feet, (0.4f + 1.2f * g) * bs, With(StoneDust, 0.55f * (1 - g)), band: 0.3f);
                    if (age < 0.5f) Glow(feet + Vector3.Up * (1f * bs), 0.9f * bs, With(GazeGreen, 0.7f * (1 - age / 0.5f)), 0.8f, 2f);
                    break;
                }
                case CombatSystem.ShiftKind.Freed:
                {
                    if (age > 3f) break;
                    if (fresh) _stoneBursts++;
                    var chest = feet + Vector3.Up * (1.1f * bs);
                    _fade = Math.Clamp((3f - age) / 0.8f, 0f, 1f);
                    // The stone shell bursting off it all round.
                    Chips(chest, Vector3.Forward, age, seed, N(18), 3f * bs, 0.11f * bs, in fx, StoneGrit, StoneGritDark, round: true);
                    if (age < 1.3f)
                    {
                        float g = age / 1.3f;
                        Puff(chest, (0.7f + 1.3f * g) * bs, With(StoneDust, 0.75f * (1 - g) * (1 - g)), seed: c.Id * 0.23f);
                        DustRing(feet, (0.5f + 1.6f * g) * bs, With(StoneDust, 0.55f * (1 - g)), band: 0.35f);
                    }
                    _fade = 1f;
                    break;
                }
                case CombatSystem.ShiftKind.Crumbled:
                {
                    if (age > 4f) break;
                    if (fresh) _crumblesDrawn++;
                    _fade = Math.Clamp((4f - age) / 1f, 0f, 1f);
                    // It falls to pieces where it stood: big pieces tumbling down off it, a cloud, a heap of rubble.
                    Chips(feet + Vector3.Up * (1.2f * bs), Vector3.Forward, age, seed, N(10), 1.2f * bs, 0.22f * bs, in fx, StoneGrit, StoneGritDark, round: true);
                    Chips(feet + Vector3.Up * (0.6f * bs), Vector3.Forward, age, seed + 7u, N(14), 2.2f * bs, 0.1f * bs, in fx, StoneGritDark, StoneGrit, round: true);
                    if (age < 1.8f)
                    {
                        float g = age / 1.8f;
                        Billow(feet + Vector3.Up * ((0.5f + 0.5f * g) * bs), (0.8f + 1.2f * g) * bs, With(StoneDust, 0.7f * (1 - g)), seed: c.Id * 0.31f);
                        DustRing(feet, (0.6f + 2f * g) * bs, With(StoneDust, 0.6f * (1 - g)), band: 0.4f);
                    }
                    _fade = 1f;
                    break;
                }
                case CombatSystem.ShiftKind.Dodged:
                {
                    if (age > 0.9f) break;
                    float g = age / 0.9f;
                    DustRing(feet, (0.3f + 0.9f * g) * bs, With(StoopDust, 0.5f * (1 - g)), band: 0.35f);
                    Puff(feet + Vector3.Up * (0.25f * bs), (0.4f + 0.5f * g) * bs, With(StoopDust, 0.4f * (1 - g)), seed: c.Id * 0.41f);
                    break;
                }
            }
        }
        if (combat.StoneShifts.Count > 0) _lastShiftDrawn = Math.Max(_lastShiftDrawn, combat.StoneShifts[^1].Tick);
    }
}
