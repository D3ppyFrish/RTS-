using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The blood of a lizard's shed tail (<c>UnitRenderer.Tails.cs</c>): out along it as it is torn off, and in a few last spurts
/// where it falls. Look only.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>Takes up the tails torn off this frame.</summary>
    private void TakeTails()
    {
        if (_units == null) return;
        float bs = ChunkMesher.BlockSize;
        foreach (var torn in _units.TornTails)
        {
            int x = Mathf.FloorToInt(torn.At.X / bs), y = Mathf.FloorToInt(torn.At.Y / bs), z = Mathf.FloorToInt(torn.At.Z / bs);
            _fx.Add(new Fx
            {
                Born = torn.When,
                Seed = Mix((uint)torn.Id * 2654435761u ^ (uint)(long)torn.When * 40503u),
                Look = new Look(Missile.Tail, BloodRed),
                From = torn.At,
                To = torn.At + torn.Way * (0.5f * bs),
                Way = torn.Way,
                Level = y,
                Ground = GroundAt(torn.At.X, torn.At.Z, y),
                Life = 60f,
                Shot = new Shot((long)torn.When, 0, Fix64.FromInt(x), y, Fix64.FromInt(z), Fix64.FromInt(x), y, Fix64.FromInt(z), false, false),
            });
        }
    }

    private void DrawTail(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        // Torn off: a burst of it back along the tail, and a little on after its owner.
        Droplets(fx.From, fx.Way, t, fx.Seed, N(16), 1.7f, 0.05f * bs, fx, BloodRed, BloodDark);
        Droplets(fx.From, -fx.Way, t, fx.Seed + 91u, N(5), 0.9f, 0.04f * bs, fx, BloodRed, BloodDark);
        if (a < 6f)
        {
            float f = 1f - a / 6f;
            Puff(fx.From + fx.Way * (0.08f * bs * a), (0.22f + 0.06f * a) * bs, With(BloodRed, 0.75f * f), fx.Seed % 16);
            Puff(fx.From + fx.Way * (0.03f * bs * a) + Vector3.Up * (0.04f * bs * a), (0.16f + 0.04f * a) * bs, With(BloodDark, 0.6f * f), fx.Seed % 16 + 5);
        }
        // Pumped out of the end of it as it thrashes on the ground.
        for (int k = 0; k < 3; k++)
        {
            float since = t - (0.42f + 0.4f * k);
            if (since < 0f) continue;
            float round = Rand(fx.Seed, 300 + k) * Mathf.Tau;
            Droplets(fx.To with { Y = fx.Ground + 0.12f * bs }, new Vector3(Mathf.Sin(round), 0f, Mathf.Cos(round)), since, fx.Seed + 17u * (uint)(k + 1), N(5 - k), 0.85f - 0.2f * k, 0.035f * bs, fx, BloodRed, BloodDark);
        }
    }
}
