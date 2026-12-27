using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

// Witch covens (the core's MonsterSystem.Covens.cs) as a look. While the witches brew a curse their cauldron boils over in
// green light: a column of witch-fire climbs out of it and turns into a slow whirl of violet and green motes over the
// clearing, a ring of runes on the ground round the coven tightens and brightens as the brew comes on, and a thread of
// light runs from each witch's staff to the cauldron, so it reads from far off that something is being made there and how
// far along it is. A curse landing comes down out of the sky as a violet bolt on its target and bursts in a ring; a curse
// lying on a town is a slow violet ring round the storage with a sickly haze and motes falling through it like ash; a
// hexed unit has a few violet motes circling its head. A broken ritual goes off in a puff of grey smoke at the cauldron.
// Looks only.
public partial class CombatRenderer
{
    private static readonly Color HexViolet = new(0.62f, 0.3f, 0.95f);
    private static readonly Color HexGreen = new(0.45f, 1f, 0.38f);
    private static readonly Color HexHaze = new(0.3f, 0.18f, 0.36f, 0.35f);
    /// <summary>Ticks a curse's bolt and burst, and a broken ritual's smoke, last.</summary>
    private const float CurseBurstTicks = 1.6f * Simulation.TicksPerSecond;

    private void DrawCovens()
    {
        float bs = ChunkMesher.BlockSize;
        float now = _sim.Tick + _alpha;
        var u = _sim.Units;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            if (lair.Monster.Lair?.Coven is not { } coven || lair.Cleared) continue;
            if (lair.Coven == CovenState.Brewing && _fog.Sees(lair.X, lair.Z))
            {
                float f = Math.Clamp(1f - (lair.CovenTick - now) / Math.Max(1, coven.CastTicks), 0f, 1f);
                var pot = new Vector3(lair.X + 0.5f, lair.Y + 0.9f, lair.Z + 0.5f) * bs;
                // The column of witch-fire out of the cauldron, taller as the brew comes on.
                float tall = (2.5f + 5f * f) * bs;
                Streak(pot, pot + Vector3.Up * tall, (0.35f + 0.25f * f) * bs, With(HexGreen, 0.55f + 0.3f * f), 0.7f, 0.3f);
                Glow(pot + Vector3.Up * 0.3f * bs, (1.1f + 0.6f * f) * bs, With(HexGreen, 0.8f), 0.8f, 2f, 0.3f);
                Lamp(pot + Vector3.Up * bs, HexGreen, 1.2f + 1.5f * f, 7f * bs);
                // The whirl over the clearing: motes turning round the column, rising and falling back in.
                int n = N(18);
                for (int k = 0; k < n; k++)
                {
                    float t = (now / (2.2f * Simulation.TicksPerSecond) + k / (float)n) % 1f;
                    float turn = k * 2.399f + now * (0.05f + 0.04f * f);
                    float r = (0.8f + 2.6f * (1f - t)) * bs * (0.7f + 0.5f * f);
                    var q = pot + new Vector3(Mathf.Cos(turn) * r, (0.6f + t * tall / bs) * bs, Mathf.Sin(turn) * r);
                    Glow(q, (0.18f + 0.12f * f) * bs, With(k % 3 == 0 ? HexGreen : HexViolet, 0.85f * (1f - 0.6f * t)), 0.9f, 1.6f);
                }
                // The ring of runes, tightening and brightening, and the glyphs turning in it.
                float ringR = (7.5f - 3f * f) * bs;
                var ground = new Vector3(lair.X + 0.5f, lair.Y + 0.08f, lair.Z + 0.5f) * bs;
                Ring(ground, ringR, With(HexViolet, 0.5f + 0.4f * f), 0.12f, 0.6f, 0.6f);
                Ring(ground, ringR * 0.8f, With(HexGreen, 0.25f + 0.35f * f), 0.06f, 0.5f, 0.4f);
                int glyphs = N(8);
                for (int k = 0; k < glyphs; k++)
                {
                    float turn = k * MathF.Tau / glyphs - now * 0.02f;
                    Glint(ground + new Vector3(Mathf.Cos(turn), 0.3f, Mathf.Sin(turn)) * ringR * 0.9f, 0.35f * bs, With(HexViolet, 0.6f + 0.4f * f), turn);
                }
                // A thread of light from each witch's staff to the cauldron.
                foreach (int id in lair.Pack)
                {
                    int i = u.IndexOf(id);
                    if (i < 0) continue;
                    float wx = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), wz = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
                    var staff = new Vector3(wx, u.Y[i] + 2.1f, wz) * bs;
                    float flicker = 0.55f + 0.25f * Mathf.Sin(now * 0.7f + id);
                    Streak(staff, pot + Vector3.Up * 0.6f * bs, 0.08f * bs, With(HexGreen, flicker), 0.8f);
                    Glow(staff, 0.4f * bs, With(HexGreen, 0.9f), 0.9f);
                }
            }
            // A curse lying on a town: the slow ring round the storage, the haze over it and motes falling like ash.
            if (lair.CurseUntil > _sim.Tick && _fog.Sees(lair.HexX, lair.HexZ))
            {
                var mid = new Vector3(lair.HexX + 0.5f, _sim.World.SurfaceHeight(lair.HexX, lair.HexZ) + 0.1f, lair.HexZ + 0.5f) * bs;
                float r = coven.Radius * bs, pulse = 1f + 0.04f * Mathf.Sin(now * 0.12f);
                Ring(mid, r * pulse, With(HexViolet, 0.55f), 0.05f, 0.4f, 0.5f);
                Pool(mid, r * 0.9f, HexHaze, 0.05f, 1.2f, 0.7f);
                int n = N(16);
                for (int k = 0; k < n; k++)
                {
                    float t = (now / (3f * Simulation.TicksPerSecond) + Rand((uint)lair.Id, k * 3 + 1)) % 1f;
                    float turn = Rand((uint)lair.Id, k * 3 + 2) * MathF.Tau, far = r * Mathf.Sqrt(Rand((uint)lair.Id, k * 3 + 3));
                    var q = mid + new Vector3(Mathf.Cos(turn) * far, (6f * (1f - t)) * bs, Mathf.Sin(turn) * far);
                    Glow(q, 0.2f * bs, With(HexViolet, 0.7f * Mathf.Sin(t * MathF.PI)), 0.6f, 1.6f);
                }
            }
        }
        // Units hexed: a few violet motes circling the head.
        int drawn = 0;
        for (int i = 0; i < u.Count && drawn < 400; i++)
        {
            if (!_sim.Monsters.IsHexed(i) || !_fog.Shows(i)) continue;
            drawn++;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), _alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), _alpha);
            float top = u.Y[i] + ChunkRenderer.GroundDrop(x, u.Y[i], z) + 2f;
            for (int k = 0; k < 3; k++)
            {
                float turn = now * 0.15f + k * MathF.Tau / 3f + u.Id[i];
                var q = new Vector3(x + 0.5f * Mathf.Cos(turn), top + 0.15f * Mathf.Sin(turn * 2f), z + 0.5f * Mathf.Sin(turn)) * bs;
                Glow(q, 0.22f * bs, With(k == 0 ? HexGreen : HexViolet, 0.9f), 0.8f, 1.6f, 0.4f);
            }
            Halo(new Vector3(x, top + 0.05f, z) * bs, 0.5f * bs, With(HexViolet, 0.5f), 0.15f, 0.12f, 0.45f);
        }
        // A curse landing (a bolt out of the sky and a burst), and a broken ritual's smoke.
        var events = _sim.Events.All;
        for (int k = events.Count - 1; k >= 0; k--)
        {
            var e = events[k];
            float age = now - e.Tick;
            if (age > CurseBurstTicks) break;
            if (age < 0 || !_fog.Sees(e.X, e.Z)) continue;
            float f = age / CurseBurstTicks;
            var p = new Vector3(e.X + 0.5f, e.Y + 0.2f, e.Z + 0.5f) * bs;
            if (e.Kind == GameEventKind.CurseLanded)
            {
                if (f < 0.35f) Streak(p + Vector3.Up * 30f * bs * (1f - f / 0.35f), p + Vector3.Up * 40f * bs, 0.6f * bs, With(HexViolet, 0.95f), 0.9f, 0.3f);
                Ring(p, (2f + 12f * f) * bs, With(HexViolet, 0.9f * (1f - f)), 0.15f, 0.7f, 0.5f);
                Glow(p + Vector3.Up * bs, (3f - 2f * f) * bs, With(HexGreen, 0.9f * (1f - f)), 0.9f, 2f, 0.2f);
                Lamp(p + Vector3.Up * 2f * bs, HexViolet, 4f * (1f - f), 14f * bs);
            }
            else if (e.Kind == GameEventKind.CurseBroken)
            {
                for (int s = 0; s < N(6); s++)
                    Puff(p + new Vector3(Mathf.Cos(s * 1.1f) * f * 2f, 1f + 2.5f * f, Mathf.Sin(s * 1.1f) * f * 2f) * bs, (0.8f + 1.2f * f) * bs,
                        new Color(0.35f, 0.33f, 0.38f, 0.6f * (1f - f)), s);
                Glow(p + Vector3.Up * bs, 1.5f * bs, With(HexGreen, 0.8f * (1f - f) * (1f - f)), 0.9f);
            }
        }
    }
}
