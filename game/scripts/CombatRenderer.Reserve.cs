using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// An army's reserve (the core's ArmySystem.Reserve.cs) as a look. While your own reserve goes round the enemy, a line of faint
// gold chevrons runs along the ground from it to the spot on their flank it makes for, so you can see where it is going
// before it gets there (the selected army's gold flag marks the spot itself). When it falls on them, a gold shock ring bursts
// out over the enemy it strikes, with an arrowhead driving in from the side it came and a bright arc on that side, and for a
// few seconds each soldier of the reserve kicks up dust as it charges and trails a streak of gold. Looks only.
public partial class CombatRenderer
{
    private static readonly Color ReserveGold = new(1f, 0.78f, 0.25f);
    /// <summary>Ticks the burst over the enemy lasts, and the charge's dust and streaks.</summary>
    private const float ReserveBurstTicks = 1.8f * Simulation.TicksPerSecond, ReserveChargeTicks = 3f * Simulation.TicksPerSecond;

    private void DrawReserves()
    {
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick + _alpha;
        var u = _sim.Units;
        foreach (var a in _sim.Armies.All)
        {
            if (a.Reserve is not (ReserveStep.Flanking or ReserveStep.Striking)) continue;
            // The reserve's soldiers, and their middle.
            float sx = 0, sz = 0;
            int n = 0;
            foreach (int id in a.Members)
            {
                if (!a.InReserve(id) || u.IndexOf(id) is var i && i < 0) continue;
                sx += Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha);
                sz += Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
                n++;
            }
            if (n == 0) continue;
            var mid = new Vector2(sx / n, sz / n);
            var spot = new Vector2(a.ReserveX + 0.5f, a.ReserveZ + 0.5f);
            if (a.Reserve == ReserveStep.Flanking)
            {
                // Your own reserve's way round: chevrons flowing along the ground to the spot.
                if (a.Owner != PlayerControl.LocalPlayer) continue;
                var way = spot - mid;
                float len = way.Length();
                if (len < 2f) continue;
                var dir = way / len;
                float shift = now / Simulation.TicksPerSecond * 2f % 3f;
                for (float d = 2f + shift; d < len - 1f; d += 3f)
                {
                    var at = mid + dir * d;
                    int ax = (int)at.X, az = (int)at.Y;
                    if (!_fog.Sees(ax, az)) continue;
                    // The ground's top (the highest solid block's top face), where the chunks draw it.
                    int top = _sim.World.SurfaceHeight(ax, az) + 1;
                    float y = top + ChunkRenderer.GroundDrop(at.X, top, at.Y) + 0.08f;
                    float fade = Math.Min(1f, Math.Min(d / 3f, (len - d) / 3f));
                    Arrowmark(new Vector3(at.X, y, at.Y) * bs, new Vector3(dir.X, 0, dir.Y), 1.0f * bs, With(ReserveGold, 0.75f * fade), 0.26f, 0.6f, 0.6f);
                }
                continue;
            }
            float age = now - a.ReserveSince;
            if (age < 0 || age > ReserveChargeTicks) continue;
            float f = age / ReserveChargeTicks;
            // The charge: dust kicked up behind each soldier, and a streak of gold behind it.
            foreach (int id in a.Members)
            {
                if (!a.InReserve(id) || u.IndexOf(id) is var i && i < 0 || !_fog.Shows(i)) continue;
                float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
                float foot = u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z);
                var back = new Vector2(x, z) - spot;
                var heading = new Vector2(x - u.PrevX[i].ToFloat(), z - u.PrevZ[i].ToFloat());
                var behind = heading.LengthSquared() > 1e-6f ? -heading.Normalized() : back.LengthSquared() > 1e-6f ? back.Normalized() : Vector2.Zero;
                for (int k = 0; k < N(3); k++)
                {
                    float r = Rand((uint)id, k + (int)(age / 4f));
                    var p = new Vector3(x + behind.X * (0.6f + 0.8f * k), foot + 0.3f + 0.25f * k, z + behind.Y * (0.6f + 0.8f * k)) * bs;
                    Puff(p, (0.35f + 0.25f * k + 0.2f * r) * bs, With(DustTan, 0.45f * (1f - f) * (1f - k * 0.25f)), r);
                }
                var chest = new Vector3(x, foot + 1.1f, z) * bs;
                Streak(chest + new Vector3(behind.X, 0, behind.Y) * 1.8f * bs, chest, 0.12f * bs, With(ReserveGold, 0.6f * (1f - f)), 0.7f);
            }
        }
        // The blow: a gold shock ring over the enemy, an arrowhead driving in from the side it came, an arc on that side.
        var events = _sim.Events.All;
        for (int k = events.Count - 1; k >= 0; k--)
        {
            var e = events[k];
            float age = now - e.Tick;
            if (age > ReserveBurstTicks) break;
            if (e.Kind != GameEventKind.ArmyReserve || e.Def / 16 == (int)ReserveNews.Goes || age < 0 || !_fog.Sees(e.X, e.Z)) continue;
            float f = age / ReserveBurstTicks;
            bool full = e.Def / 16 == (int)ReserveNews.Strikes;
            // e.Y is the highest solid block: the ground's top is a block up, where the chunks draw it.
            float ground = e.Y + 1 + ChunkRenderer.GroundDrop(e.X + 0.5f, e.Y + 1, e.Z + 0.5f) + 0.1f;
            var p = new Vector3(e.X + 0.5f, ground, e.Z + 0.5f) * bs;
            Ring(p, (2f + 10f * Ease(f)) * bs, With(ReserveGold, (full ? 0.9f : 0.55f) * (1f - f)), 0.18f, 0.8f, 0.5f);
            if (full) Ring(p, (1f + 6f * Ease(Math.Min(1f, f * 1.6f))) * bs, With(Hot, 0.7f * (1f - f)), 0.12f, 0.9f, 0.3f);
            Glow(p + Vector3.Up * 1.2f * bs, (2.2f - 1.2f * f) * bs, With(ReserveGold, 0.75f * (1f - f)), 0.9f, 2f, 0.2f);
            Lamp(p + Vector3.Up * 2f * bs, ReserveGold, 3.5f * (1f - f), 14f * bs);
            if (_sim.Armies.Get(e.Subject) is not { } army) continue;
            var from = new Vector2(army.ReserveX - e.X, army.ReserveZ - e.Z);
            if (from.LengthSquared() < 1e-4f) continue;
            var dir = -from.Normalized();
            var side = new Vector3(-dir.X, 0, -dir.Y);
            float push = 6f * Ease(f);
            Arrowmark(p + side * (5f - push) * bs, new Vector3(dir.X, 0, dir.Y), (1.4f + 0.4f * f) * bs, With(ReserveGold, 0.85f * (1f - f)), 0.26f, 0.7f, 0.6f);
            GroundArc(p, side, (3.5f + 2f * f) * bs, With(ReserveGold, 0.8f * (1f - f)), 0.3f, 0.2f, 0.7f, 0.5f);
        }
    }
}
