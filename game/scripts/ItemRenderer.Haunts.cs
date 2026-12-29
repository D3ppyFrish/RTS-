using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The haunted ruins' wardfires (see <c>World/RuinSystem.Haunts.cs</c>), where the player has seen them: each a squat stone
/// brazier on a plinth with a ring of cold blue embers in its bowl while it is dark, faint wisps of mist curling off it. Lit,
/// it burns tall with a pale blue-white flame that flickers and throws a wide cold light, the glow in which the shades can
/// be cut down. A fire being kindled shows sparks climbing as it catches (the kindling's share of the way). Over a haunted
/// ruin whose dead still walk floats a restless shade instead of the plain ruin's tablet (see <see cref="UpdateFrame"/>).
/// </summary>
public partial class ItemRenderer
{
    private sealed class Brazier
    {
        public required Node3D Root;
        public required MeshInstance3D Embers;
        public required OmniLight3D Glow;
    }

    private readonly List<Brazier> _braziers = new();
    private static readonly Color WardFlame = new(0.62f, 0.86f, 1f), WardStone = new(0.47f, 0.47f, 0.5f);
    private static readonly Color WardStoneDark = new(0.3f, 0.3f, 0.34f), WardEmber = new(0.25f, 0.42f, 0.7f);

    /// <summary>True if the local player sees the haunted ruin's dead as still walking (the shade over it, not the tablet).</summary>
    private bool HauntWalks(AncientRuin ruin) => ruin.Haunted && !ruin.Laid && !(ruin.Searched && _fog.Sees(ruin.X, ruin.Z));

    private void DrawWardfires()
    {
        float s = ChunkMesher.BlockSize;
        int n = 0;
        foreach (var ruin in _sim.Ruins.Haunts)
        {
            if (!_fog.HasSeen(ruin.X, ruin.Z)) continue;
            for (int k = 0; k < ruin.Wardfires.Length; k++)
            {
                var f = ruin.Wardfires[k];
                if (f.Y * s > _sliceY) continue;
                if (n == _braziers.Count) _braziers.Add(MakeBrazier());
                var b = _braziers[n++];
                b.Root.Visible = true;
                b.Root.Position = new Vector3((f.X + 0.5f) * s, f.Y * s, (f.Z + 0.5f) * s);
                b.Root.Rotation = new Vector3(0, 0.7f * k + ruin.Index, 0);
                float seed = ruin.Index * 3 + k;
                float flicker = 0.82f + 0.18f * MathF.Sin(_time * 9.5f + seed) * MathF.Sin(_time * 6.1f + seed * 0.7f);
                // Kindling: the flame climbs from nothing as it catches.
                float caught = f.Lit ? 1f : f.KindledBy >= 0 ? Math.Clamp((float)f.Kindling / RuinSystem.KindleTicks, 0f, 1f) * 0.6f : 0f;
                bool burning = caught > 0.02f;
                if (burning) _burning.Add((b.Root.Position + new Vector3(0, 1.36f * s, 0), 0.3f + 0.6f * caught, seed * 0.618f % 1f, true));
                // A cold glow from the embers while dark, a wide light once lit (it is what bares the shades).
                b.Glow.LightColor = WardFlame;
                b.Glow.OmniRange = (f.Lit ? RuinSystem.WardLight : 2f) * s;
                b.Glow.LightEnergy = f.Lit ? 2.6f * flicker : 0.35f + 0.25f * MathF.Sin(_time * 1.3f + seed) + 2f * caught;
                b.Embers.Scale = new Vector3(1f, 0.6f + 0.4f * (0.5f + 0.5f * MathF.Sin(_time * 1.7f + seed)), 1f);
            }
        }
        for (int k = n; k < _braziers.Count; k++) _braziers[k].Root.Visible = false;
    }

    private Brazier MakeBrazier()
    {
        float s = ChunkMesher.BlockSize;
        var root = new Node3D();
        StandardMaterial3D Stone(Color c) => new() { AlbedoColor = c, Roughness = 0.95f };
        StandardMaterial3D Glowing(Color c, float energy) => new()
        {
            AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        // A square plinth, a stem and a wide bowl, with four corner lugs on the rim.
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.3f * s, 0.3f * s, 1.3f * s) }, MaterialOverride = Stone(WardStoneDark), Position = new Vector3(0, 0.15f * s, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.25f * s, BottomRadius = 0.38f * s, Height = 0.7f * s, RadialSegments = 8 }, MaterialOverride = Stone(WardStone), Position = new Vector3(0, 0.65f * s, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.68f * s, BottomRadius = 0.36f * s, Height = 0.36f * s, RadialSegments = 10 }, MaterialOverride = Stone(WardStone), Position = new Vector3(0, 1.15f * s, 0) });
        foreach (var (x, z) in new[] { (0.5f, 0.5f), (-0.5f, 0.5f), (0.5f, -0.5f), (-0.5f, -0.5f) })
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.18f * s, 0.26f * s, 0.18f * s) }, MaterialOverride = Stone(WardStoneDark), Position = new Vector3(x * s, 1.38f * s, z * s) });
        var embers = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.5f * s, BottomRadius = 0.5f * s, Height = 0.08f * s, RadialSegments = 10 }, MaterialOverride = Glowing(WardEmber, 1.2f), Position = new Vector3(0, 1.32f * s, 0) };
        root.AddChild(embers);
        var glow = new OmniLight3D { LightColor = WardFlame, OmniRange = 2f * s, LightEnergy = 0.5f, Position = new Vector3(0, 1.8f * s, 0) };
        root.AddChild(glow);
        AddChild(root);
        return new Brazier { Root = root, Embers = embers, Glow = glow };
    }
}
