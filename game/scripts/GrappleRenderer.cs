using System;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the grappling lines of a boarding action (see BoatSystem.Grapple.cs): three hemp lines from the grappling
/// boat's rail to the enemy's, an iron hook at each far end. While the grapples are going over the lines fly out on a
/// high arc and fall onto the enemy's rail; once they hold they hang between the two hulls, sagging a little and
/// swaying with the swell, and a cleated boarding plank is run out from rail to rail. Only a look: the simulation does not know about it.
/// </summary>
public partial class GrappleRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour
    private const int Lines = 3;
    private const int Segments = 10;

    private static readonly Color Hemp = new(0.55f, 0.43f, 0.27f);
    private static readonly Color HempDark = new(0.38f, 0.29f, 0.18f);
    private static readonly Color Iron = new(0.22f, 0.22f, 0.24f);
    private static readonly Color Plank = new(0.62f, 0.45f, 0.28f);

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private MultiMesh _mesh = null!;
    private float[] _buffer = Array.Empty<float>();
    private int _count;

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        var material = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.9f,
        };
        _mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new BoxMesh { Size = Vector3.One },
        };
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = _mesh, MaterialOverride = material, CustomAabb = worldBox,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Lines for every grappling boat you can see (or whose enemy you can see).</summary>
    public void UpdateFrame(float alpha)
    {
        var u = _sim.Units;
        var defs = _sim.Content.Units;
        float bs = ChunkMesher.BlockSize;
        _count = 0;
        float time = Time.GetTicksMsec() * 0.001f;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Job[i] != UnitJob.Grapple || u.JobX[i] <= 0) continue;
            int t = u.IndexOf(u.JobTarget[i]);
            if (t < 0 || !(_fog.Shows(i) || _fog.Shows(t))) continue;
            // How far the throw has got: 0 as the grapples leave the hand, 1 once they hold.
            float thrown = Math.Clamp(u.JobX[i] / (float)BoatSystem.GrappleTicks, 0f, 1f);
            var a = At(i, alpha);
            var b = At(t, alpha);
            float deckA = (u.Y[i] + UnitRenderer.DeckOffset(_sim, i)) * bs;
            float deckB = (u.Y[t] + UnitRenderer.DeckOffset(_sim, t)) * bs;
            var flat = new Vector2(b.X - a.X, b.Y - a.Y);
            float gap = flat.Length();
            if (gap < 1e-3f) continue;
            var dir = flat / gap;
            var side = new Vector2(-dir.Y, dir.X);
            // From just inside each hull's rail, nearest the other boat.
            float railA = Math.Min(gap * 0.4f, HalfWidth(defs[u.Def[i]].Model) * 0.85f);
            float railB = Math.Min(gap * 0.4f, HalfWidth(defs[u.Def[t]].Model) * 0.85f);
            if (thrown >= 1f)
            {
                // Once the grapples hold, a boarding plank is run out from rail to rail for the boarders to cross.
                var p0 = new Vector3((a + dir * railA * 0.8f).X, deckA + 0.12f, (a + dir * railA * 0.8f).Y);
                var p1 = new Vector3((b - dir * railB * 0.8f).X, deckB + 0.12f, (b - dir * railB * 0.8f).Y);
                AddPlank(p0, p1, 0.45f, 0.06f);
            }
            for (int line = 0; line < Lines; line++)
            {
                float along = (line - 1) * 0.55f;
                var from2 = a + dir * railA + side * along;
                var to2 = b - dir * railB + side * (along * 1.15f);
                var from = new Vector3(from2.X, deckA + 0.35f, from2.Y);
                var to = new Vector3(to2.X, deckB + 0.15f, to2.Y);
                float span = from.DistanceTo(to);
                // Flying: a high arc out to where the hook has got. Holding: a hanging line with a little sag and sway.
                float sway = 0.04f * Mathf.Sin(time * 1.7f + i * 0.9f + line * 1.3f);
                float sag = thrown < 1f ? -(0.5f + 0.6f * span) * (1f - thrown) * 1.2f : 0.12f * span + sway;
                float reach = thrown < 1f ? Mathf.Lerp(0.15f, 1f, thrown) : 1f;
                var prev = from;
                for (int k = 1; k <= Segments; k++)
                {
                    float s = reach * k / Segments;
                    var p = from.Lerp(to, s);
                    p.Y -= sag * 4f * s * (1f - s);
                    AddSegment(prev, p, 0.06f, k % 2 == 0 ? Hemp : HempDark);
                    prev = p;
                }
                // The hook at the far end: a small iron claw.
                AddBox(prev, new Vector3(0.18f, 0.14f, 0.18f), Iron);
            }
        }
        Flush();
    }

    private (float X, float Z) DrawnMiddle(int i, float alpha)
    {
        var u = _sim.Units;
        return (Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha));
    }

    private Vector2 At(int i, float alpha)
    {
        var (x, z) = DrawnMiddle(i, alpha);
        return new Vector2(x, z) * ChunkMesher.BlockSize;
    }

    // Half a hull's drawn width (metres), from its model's size.
    private static readonly System.Collections.Generic.Dictionary<string, float> HalfWidths = new();

    private static float HalfWidth(string model)
    {
        if (HalfWidths.TryGetValue(model, out float w)) return w;
        var box = UnitModels.Build(model).GetAabb();
        return HalfWidths[model] = Math.Min(box.Size.X, box.Size.Z) / 2f;
    }

    private void AddSegment(Vector3 from, Vector3 to, float thick, Color colour)
    {
        var d = to - from;
        float len = d.Length();
        if (len < 1e-4f) return;
        var z = d / len;
        var up = Math.Abs(z.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        var x = up.Cross(z).Normalized();
        var y = z.Cross(x);
        var basis = new Basis(x * thick, y * thick, z * len);
        Put(new Transform3D(basis, (from + to) / 2f), colour);
    }

    // A flat board from one point to the other, width across, thick deep, with cleats across it.
    private void AddPlank(Vector3 from, Vector3 to, float width, float thick)
    {
        var d = to - from;
        float len = d.Length();
        if (len < 1e-3f) return;
        var z = d / len;
        var x = Vector3.Up.Cross(z).Normalized();
        var y = z.Cross(x);
        Put(new Transform3D(new Basis(x * width, y * thick, z * len), (from + to) / 2f), Plank);
        int cleats = Math.Max(2, (int)(len / 0.35f));
        for (int k = 1; k < cleats; k++)
        {
            var at = from.Lerp(to, k / (float)cleats) + y * thick;
            Put(new Transform3D(new Basis(x * width * 0.9f, y * thick * 0.6f, z * 0.05f), at), HempDark);
        }
    }

    private void AddBox(Vector3 at, Vector3 size, Color colour) =>
        Put(new Transform3D(Basis.Identity.Scaled(size), at), colour);

    private void Put(Transform3D t, Color colour)
    {
        int need = (_count + 1) * FloatsPerInstance;
        if (_buffer.Length < need)
        {
            int cap = Math.Max(64, 1 << (int)Math.Ceiling(Math.Log2(_count + 1)));
            Array.Resize(ref _buffer, cap * FloatsPerInstance);
        }
        int o = _count * FloatsPerInstance;
        var b = t.Basis;
        _buffer[o + 0] = b.X.X; _buffer[o + 1] = b.Y.X; _buffer[o + 2] = b.Z.X; _buffer[o + 3] = t.Origin.X;
        _buffer[o + 4] = b.X.Y; _buffer[o + 5] = b.Y.Y; _buffer[o + 6] = b.Z.Y; _buffer[o + 7] = t.Origin.Y;
        _buffer[o + 8] = b.X.Z; _buffer[o + 9] = b.Y.Z; _buffer[o + 10] = b.Z.Z; _buffer[o + 11] = t.Origin.Z;
        _buffer[o + 12] = colour.R; _buffer[o + 13] = colour.G; _buffer[o + 14] = colour.B; _buffer[o + 15] = 1f;
        _count++;
    }

    private void Flush()
    {
        int cap = _buffer.Length / FloatsPerInstance;
        if (_mesh.InstanceCount != cap) _mesh.InstanceCount = cap;
        if (cap > 0) RenderingServer.MultimeshSetBuffer(_mesh.GetRid(), _buffer);
        _mesh.VisibleInstanceCount = _count;
    }
}
