using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

// Where a model's door is: looked for in the model itself, in the middle of its front, where every building has its door.
public static partial class BuildingModels
{
    /// <summary>
    /// A door in a model's front: where its middle is (<paramref name="X"/>, blocks from the building's corner) and how far
    /// forward it lies (<paramref name="Z"/>), half its width, how high it is at the top of its arch, and the colour of its
    /// boards. One without <paramref name="Leaves"/> stands open already (a keep's gateway, a cave's mouth).
    /// </summary>
    public readonly record struct Door(float X, float Z, float Half, float High, Color Colour, bool Leaves);

    private static readonly Dictionary<string, Door?> _doors = new();

    /// <summary>The door <paramref name="b"/>'s model has in the middle of its front, or null if it is not drawn as a model or has none there.</summary>
    public static Door? DoorOf(Simulation sim, Building b)
    {
        if (!Shows(sim, b) || NameOf(sim, b) is not { } name || Get(name) is not { } m) return null;
        lock (_lock)
        {
            if (_doors.TryGetValue(name, out var known)) return known;
            // An even front has it in the middle, or in the column to the right of that, where the rules have it.
            var (door, other) = (FindDoor(m, 0.5f * b.Def.SizeX), b.Def.SizeX % 2 == 0 ? FindDoor(m, 0.5f * b.Def.SizeX + 0.5f) : null);
            return _doors[name] = other is { } o && !(door?.Half > o.Half) ? other : door;
        }
    }

    private static Door? FindDoor(Model m, float middle)
    {
        const float Widest = 0.65f, Highest = 2.4f, Flat = 0.085f, Step = 0.05f;
        // Only what lies before the middle of the front counts.
        var near = new List<int>();
        var c = m.Corners;
        for (int i = 0; i + 2 < c.Length; i += 3)
        {
            var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
            if (Math.Max(a.X, Math.Max(b.X, d.X)) < middle - Widest - Step || Math.Min(a.X, Math.Min(b.X, d.X)) > middle + Widest + Step) continue;
            if (Math.Max(a.Y, Math.Max(b.Y, d.Y)) < 0.5f || Math.Min(a.Y, Math.Min(b.Y, d.Y)) > Highest + Step) continue;
            near.Add(i);
        }
        // How far forward the front is at a point of it, and what is there.
        (float Z, int At) Front(float x, float y)
        {
            (float Z, int At) best = (float.MinValue, -1);
            foreach (int i in near)
            {
                var (a, b, d) = (c[i], c[i + 1], c[i + 2]);
                float area = (b.X - a.X) * (d.Y - a.Y) - (d.X - a.X) * (b.Y - a.Y);
                if (Math.Abs(area) < 1e-6f) continue;
                float u = ((x - a.X) * (d.Y - a.Y) - (d.X - a.X) * (y - a.Y)) / area, v = ((b.X - a.X) * (y - a.Y) - (x - a.X) * (b.Y - a.Y)) / area;
                if (u < 0f || v < 0f || u + v > 1f) continue;
                float z = a.Z + u * (b.Z - a.Z) + v * (d.Z - a.Z);
                if (z > best.Z) best = (z, i);
            }
            return best;
        }
        var (face, at) = Front(middle, 1.03f);
        if (at < 0) return null;
        float half = 0f, high = 1.03f;
        while (half + Step <= Widest && Math.Abs(Front(middle - half - Step, 1.03f).Z - face) < Flat && Math.Abs(Front(middle + half + Step, 1.03f).Z - face) < Flat) half += Step;
        while (high + Step <= Highest && Math.Abs(Front(middle, high + Step).Z - face) < Flat) high += Step;
        if (half < 0.28f || high < 1.15f) return null;
        var raw = m.Colours[at];
        var colour = raw.A8 == 255 ? new Color(raw.R, raw.G, raw.B) : DressingKit.WoodDark;
        return new Door(middle, face, half, high, colour, raw.A8 != 255 || colour.Luminance > 0.1f);
    }
}
