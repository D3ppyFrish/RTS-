using System;
using Godot;
using Rts.Sim;

namespace Rts.Game;

// Befriending beasts (the core's MonsterSystem.Befriend.cs) as a look: while a worker wins a wild beast over, a soft
// warm ring lies under the beast, widening and turning from rose to gold as the coaxing goes on, a small one under the
// worker, and little rings of light float up over the beast like the motes of a heal. The moment it is won over, a gold
// ring bursts out from it. Looks only.
public partial class CombatRenderer
{
    private static readonly Color CoaxRose = new(1f, 0.55f, 0.62f);
    private static readonly Color CoaxGold = new(1f, 0.86f, 0.35f);
    /// <summary>Ticks the gold burst of a beast just won over lasts.</summary>
    private const float BefriendBurstTicks = 1.4f * Simulation.TicksPerSecond;

    /// <summary>Beasts being won over and those just won (see the notes at the top).</summary>
    private void DrawCoaxing(float alpha, float bs)
    {
        var u = _sim.Units;
        float now = _sim.Tick + alpha;
        foreach (var c in _sim.Monsters.Coaxings)
        {
            int b = u.IndexOf(c.Beast), w = u.IndexOf(c.Coaxer);
            if (b < 0 || !_fog.Shows(b)) continue;
            float f = Math.Clamp((float)c.Ticks / Math.Max(1, c.Total), 0, 1);
            var colour = CoaxRose.Lerp(CoaxGold, f);
            float bx = Mathf.Lerp(u.PrevX[b].ToFloat(), u.X[b].ToFloat(), alpha), bz = Mathf.Lerp(u.PrevZ[b].ToFloat(), u.Z[b].ToFloat(), alpha);
            if (c.Ticks > 0)
            {
                float pulse = 1 + 0.07f * Mathf.Sin(now * 0.35f);
                float s = (1.1f + 0.9f * f) * pulse;
                _ready.Add(Vector3.Right * s, Vector3.Up, Vector3.Back * s, new Vector3(bx * bs, RingY(b, bx, bz, alpha, 0.55f * s) + 0.05f, bz * bs), colour);
                // Motes floating up over the beast, three at a time, each rising and shrinking away.
                float top = u.Y[b] + ChunkRenderer.GroundDrop(bx, u.Y[b], bz) + 1.6f;
                for (int k = 0; k < 3; k++)
                {
                    float t = (now / (1.2f * Simulation.TicksPerSecond) + k / 3f) % 1f;
                    float m = 0.35f * (1 - t) + 0.08f;
                    float ox = 0.45f * Mathf.Sin(k * 2.1f + now * 0.05f), oz = 0.45f * Mathf.Cos(k * 2.1f + now * 0.05f);
                    _ready.Add(Vector3.Right * m, Vector3.Up * m, Vector3.Back * m, new Vector3((bx + ox) * bs, (top + 1.4f * t) * bs, (bz + oz) * bs),
                        colour.Lerp(Colors.White, 0.5f * t));
                }
            }
            if (w >= 0 && _fog.Shows(w))
            {
                float wx = Mathf.Lerp(u.PrevX[w].ToFloat(), u.X[w].ToFloat(), alpha), wz = Mathf.Lerp(u.PrevZ[w].ToFloat(), u.Z[w].ToFloat(), alpha);
                _rings.Add(Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(wx * bs, RingY(w, wx, wz, alpha, 0.42f) + 0.04f, wz * bs), colour);
            }
        }
        var events = _sim.Events.All;
        for (int k = events.Count - 1; k >= 0; k--)
        {
            var e = events[k];
            float age = now - e.Tick;
            if (age > BefriendBurstTicks) break;
            if (e.Kind != GameEventKind.BeastBefriended || age < 0) continue;
            int b = u.IndexOf(e.Subject);
            if (b < 0 || !_fog.Shows(b)) continue;
            float f = age / BefriendBurstTicks, s = 1.5f + 3.5f * f;
            float bx = u.X[b].ToFloat(), bz = u.Z[b].ToFloat();
            _ready.Add(Vector3.Right * s, Vector3.Up, Vector3.Back * s, new Vector3(bx * bs, RingY(b, bx, bz, alpha, 0.5f) + 0.06f, bz * bs),
                CoaxGold.Lerp(Colors.White, f));
        }
    }
}
