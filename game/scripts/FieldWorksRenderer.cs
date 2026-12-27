using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws soldiers' field works (see <see cref="CombatSystem.Works"/>), each going up piece by piece as the work is done,
/// so a line digging in is a line of works rising (a look only: the rules know a work's ticks of work and nothing of its
/// pieces). Stakes swing up off the ground one by one to their slant at the enemy, bounce as they are driven in and are
/// lashed with a rail at the last; a trench is dug along from one end, its floor dark with turned earth, the bank in front
/// heaping up lump by lump; a barricade's posts go in, then its wicker is woven up between them, braced behind; a camp's
/// ring of pegs goes in, its tent is hauled up, and last its fire is lit, flickering. Each piece lands in a puff of dust.
/// A work worn down loses pieces (stakes knocked flat, the bank slumping), and a work in its last seconds sinks away.
/// Shown where you can see it, and always your side's and your allies'; hidden above the height slice.
/// </summary>
public partial class FieldWorksRenderer : Node3D
{
    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private float _sliceY = 100000f, _time;
    private Pieces _stakes = null!, _timber = null!, _earth = null!, _wicker = null!, _canvas = null!, _fire = null!, _dust = null!;

    private static readonly Color Wood = new(0.48f, 0.33f, 0.19f), PaleWood = new(0.74f, 0.6f, 0.4f), Soil = new(0.42f, 0.3f, 0.2f),
        DarkSoil = new(0.25f, 0.18f, 0.12f), Wicker = new(0.62f, 0.5f, 0.3f), Canvas = new(0.86f, 0.82f, 0.7f),
        Flame = new(1f, 0.6f, 0.18f), Ember = new(1f, 0.3f, 0.08f), Dust = new(0.72f, 0.64f, 0.52f);

    /// <summary>Stakes in a row, pegs round a camp, earth lumps in a bank, wicker panels in a barricade.</summary>
    private const int RowStakes = 5, CampPegs = 10, BankLumps = 6, Panels = 3;

    /// <summary>Seconds a piece takes to swing or rise into place, and that the dust of its landing hangs.</summary>
    private const float Settle = 0.45f, DustTime = 0.6f;

    /// <summary>For <c>print</c>: the works drawn and the pieces of them last frame.</summary>
    public int Drawn { get; private set; }
    public int PiecesDrawn { get; private set; }

    private sealed class Pieces
    {
        public MultiMesh Mesh = null!;
        public readonly List<(Transform3D At, Color Color)> At = new();

        public void Add(Transform3D at, Color color) => At.Add((at, color));

        public void Fill()
        {
            Mesh.InstanceCount = At.Count;
            for (int k = 0; k < At.Count; k++)
            {
                Mesh.SetInstanceTransform(k, At[k].At);
                Mesh.SetInstanceColor(k, At[k].Color);
            }
            At.Clear();
        }
    }

    public void Init(Simulation sim, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        float s = ChunkMesher.BlockSize;
        // A sharpened stake: a post narrowing to a point at its top end.
        _stakes = Make(new CylinderMesh { TopRadius = 0.015f * s, BottomRadius = 0.09f * s, Height = 1.2f * s, RadialSegments = 6, Rings = 1 }, Solid());
        _timber = Make(new BoxMesh { Size = new Vector3(1f, 1f, 1f) * s }, Solid());
        _earth = Make(new SphereMesh { Radius = 0.5f * s, Height = 1f * s, RadialSegments = 8, Rings = 4 }, Solid(0.98f));
        _wicker = Make(new BoxMesh { Size = new Vector3(1f, 1f, 0.12f) * s }, Solid());
        _canvas = Make(new PrismMesh { Size = new Vector3(1.4f, 1f, 1.6f) * s }, Solid(0.9f));
        _fire = Make(new BoxMesh { Size = Vector3.One * 0.18f * s }, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true, Emission = Flame, EmissionEnergyMultiplier = 2f,
        }, shadows: false);
        _dust = Make(new BoxMesh { Size = Vector3.One * 0.22f * s }, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        }, shadows: false);
    }

    private static StandardMaterial3D Solid(float roughness = 0.95f) => new() { VertexColorUseAsAlbedo = true, Roughness = roughness };

    private Pieces Make(Mesh mesh, Material material, bool shadows = true)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = mm,
            MaterialOverride = material,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        return new Pieces { Mesh = mm };
    }

    /// <summary>Works above the height slice are hidden, as the ground there is.</summary>
    public void SetSlice(float y) => _sliceY = y;

    public void UpdateFrame(float delta, float alpha)
    {
        _time += delta;
        float s = ChunkMesher.BlockSize;
        int drawn = 0;
        var rules = _sim.Content.Combat.FieldWorks;
        foreach (var w in _sim.Combat.Works)
        {
            int cx = w.X.FloorToInt(), cz = w.Z.FloorToInt();
            if (w.Y * s > _sliceY) continue;
            if (!Own(w.Owner) && !_fog.Sees(cx, cz)) continue;
            drawn++;
            // How far along it is as drawn: the ticks of work, and the part of a tick since the last while it goes on.
            float work = w.Built + (w.By != 0 && !w.Finished ? alpha : 0f);
            float p = Math.Clamp(work / Math.Max(1, w.Need), 0f, 1f);
            float secs = w.Need / (float)Simulation.TicksPerSecond; // the whole work's time, for how long each piece takes
            float worn = Math.Clamp(w.Hp / (float)Math.Max(1, rules.Hp), 0f, 1f);
            // Its last seconds: it sinks away.
            float sink = w.Left < 3 * Simulation.TicksPerSecond ? (1f - w.Left / (3f * Simulation.TicksPerSecond)) * 0.6f * s : 0f;
            float fx = w.Dx, fz = w.Dz;
            float yaw = Mathf.Atan2(fx, fz);
            var basis = new Basis(Vector3.Up, yaw);
            float x = w.X.ToFloat(), z = w.Z.ToFloat();
            float y = w.Y + ChunkRenderer.GroundDrop(x, w.Y, z);
            var origin = new Vector3(x * s, y * s - sink, z * s);
            var frame = new Transform3D(basis, origin);
            uint seed = (uint)w.Id * 2654435761u;
            switch (w.Kind)
            {
                case FieldWorkKind.Stakes: DrawStakes(frame, p, secs, worn, seed, s); break;
                case FieldWorkKind.Trench: DrawTrench(frame, p, secs, worn, seed, s); break;
                case FieldWorkKind.Barricade: DrawBarricade(frame, p, secs, worn, seed, s); break;
                default: DrawCamp(frame, p, secs, seed, s, rules.CampRadius, w.Owner); break;
            }
        }
        Drawn = drawn;
        PiecesDrawn = _stakes.At.Count + _timber.At.Count + _earth.At.Count + _wicker.At.Count + _canvas.At.Count + _fire.At.Count;
        _stakes.Fill();
        _timber.Fill();
        _earth.Fill();
        _wicker.Fill();
        _canvas.Fill();
        _fire.Fill();
        _dust.Fill();
    }

    /// <summary>True if works of <paramref name="owner"/> are drawn through the fog: your side's and your allies'.</summary>
    private bool Own(int owner) => owner == PlayerControl.LocalPlayer || !_sim.Truces.Hostile(PlayerControl.LocalPlayer, owner);

    /// <summary>
    /// How far piece k of n has come (0 to 1, past 1 once in place) with the whole work <paramref name="p"/> of the way
    /// along: each piece takes its share of the work in turn. <paramref name="since"/> is the seconds since it was in place
    /// (negative before), the whole work taking <paramref name="secs"/>.
    /// </summary>
    private static float PieceAt(float p, int k, int n, float secs, out float since)
    {
        float share = 1f / n, start = k * share;
        since = (p - start - share) * secs;
        return Math.Clamp((p - start) / share, 0f, 1f);
    }

    /// <summary>An overshooting ease out: rises past 1 a little and settles back, like a stake swung up and jarred into place.</summary>
    private static float Spring(float t)
    {
        const float c = 1.9f;
        t = Math.Clamp(t, 0f, 1f) - 1f;
        return 1f + (c + 1f) * t * t * t + c * t * t;
    }

    private static float Hash(uint seed, int k) => ((seed ^ (uint)(k * 0x9E3779B9)) * 0x85EBCA6Bu >> 8) / (float)(1 << 24);

    /// <summary>A puff of dust where a piece landed, for <see cref="DustTime"/> after it did (<paramref name="since"/>).</summary>
    private void Puff(Vector3 at, float since, uint seed, int k)
    {
        if (since < 0f || since > DustTime) return;
        float t = since / DustTime, s = ChunkMesher.BlockSize;
        for (int d = 0; d < 5; d++)
        {
            float a = Hash(seed, k * 7 + d) * Mathf.Tau, r = (0.15f + 0.45f * t) * s;
            var p = at + new Vector3(Mathf.Cos(a) * r, (0.08f + 0.25f * t * (0.5f + Hash(seed, k * 13 + d))) * s, Mathf.Sin(a) * r);
            float size = 0.6f + 1.2f * t;
            _dust.Add(new Transform3D(Basis.FromScale(Vector3.One * size), p), new Color(Dust, 0.55f * (1f - t)));
        }
    }

    /// <summary>
    /// A row of stakes across the facing: each in turn swung up off the ground to its slant at the enemy, jarred into place
    /// and driven a little deeper; a rail lashed along them once all are in.
    /// </summary>
    private void DrawStakes(Transform3D frame, float p, float secs, float worn, uint seed, float s)
    {
        int standing = Math.Max(1, (int)Math.Ceiling(RowStakes * worn));
        for (int k = 0; k < RowStakes; k++)
        {
            float t = PieceAt(p, k, RowStakes + 1, secs, out float since);
            if (t <= 0f) continue;
            float across = (k - (RowStakes - 1) / 2f) * 0.62f + (Hash(seed, k) - 0.5f) * 0.15f;
            float lean = Mathf.DegToRad(38f + 10f * Hash(seed, k + 50)); // slanted forward at the enemy
            float swing = Spring(Math.Min(1f, t * 1.15f)); // swung up from lying flat
            bool knocked = k >= standing;
            float tilt = knocked ? Mathf.DegToRad(84f) : Mathf.Lerp(Mathf.DegToRad(88f), lean, swing);
            float driven = t >= 1f ? 0.12f : 0.12f * Math.Clamp(t * 3f - 2f, 0f, 1f); // hammered down the last bit
            var local = new Basis(Vector3.Right, tilt) * new Basis(Vector3.Up, Hash(seed, k + 9) * 2f);
            // Its foot stays at the ground; its middle half its length up along its slant.
            var up = local * Vector3.Up;
            var foot = new Vector3(across * s, -driven * s, -0.1f * s);
            var mid = foot + up * (0.6f * s);
            _stakes.Add(frame * new Transform3D(local, mid), Hash(seed, k + 30) < 0.5f ? Wood : Wood.Lerp(PaleWood, 0.25f));
            // The sharpened end: pale fresh-cut wood at the tip.
            _timber.Add(frame * new Transform3D(local.Scaled(new Vector3(0.07f, 0.12f, 0.07f)), foot + up * (1.12f * s)), PaleWood);
            Puff(frame * foot, since + (1f / (RowStakes + 1)) * secs * 0.75f, seed, k);
        }
        // The rail lashing them together, last.
        float rt = PieceAt(p, RowStakes, RowStakes + 1, secs, out float rs);
        if (rt > 0f && worn > 0.4f)
        {
            float lift = Spring(rt);
            var rail = new Basis(Vector3.Up, 0f).Scaled(new Vector3(RowStakes * 0.62f * lift, 0.09f, 0.09f));
            var at = new Vector3(0, 0.38f * s, 0.18f * s);
            _timber.Add(frame * new Transform3D(rail, at), Wood);
            Puff(frame * new Vector3(0, 0.05f * s, 0.2f * s), rs, seed, 99);
        }
    }

    /// <summary>
    /// A trench across the facing, dug along it from one end: its floor of dark turned earth widening as it goes, and the
    /// bank of its earth heaped up lump by lump in front.
    /// </summary>
    private void DrawTrench(Transform3D frame, float p, float secs, float worn, uint seed, float s)
    {
        const float width = 3f;
        // The floor: as long as the digging has got along.
        float dug = Math.Clamp(p * 1.15f, 0f, 1f);
        if (dug > 0f)
        {
            var floor = Basis.Identity.Scaled(new Vector3(width * dug, 0.06f, 1.2f));
            _timber.Add(frame * new Transform3D(floor, new Vector3((-width / 2f + width * dug / 2f) * s, 0.02f * s, 0f)), DarkSoil);
        }
        // The bank, lump by lump, each heaped up as its stretch is dug.
        int lumps = BankLumps;
        for (int k = 0; k < lumps; k++)
        {
            float t = PieceAt(p, k, lumps, secs, out float since);
            if (t <= 0f) continue;
            float slump = worn < 0.5f && k % 2 == 1 ? 0.5f : 1f;
            float h = (0.35f + 0.5f * Spring(t)) * slump * (0.85f + 0.3f * Hash(seed, k));
            float across = (k + 0.5f) / lumps * width - width / 2f;
            var lump = Basis.Identity.Scaled(new Vector3(0.75f + 0.2f * Hash(seed, k + 3), h, 0.9f));
            var at = new Vector3(across * s, h * 0.35f * s, 0.85f * s);
            _earth.Add(frame * new Transform3D(lump, at), Soil.Lerp(DarkSoil, 0.25f * Hash(seed, k + 7)));
            // A loose clod or two thrown up beside it.
            if (t > 0.3f)
                _earth.Add(frame * new Transform3D(Basis.Identity.Scaled(Vector3.One * 0.22f), at + new Vector3((Hash(seed, k + 11) - 0.5f) * 0.6f * s, -h * 0.25f * s, -0.45f * s)), Soil);
            Puff(frame * new Vector3(across * s, 0.1f * s, 0.6f * s), since, seed, k);
        }
    }

    /// <summary>
    /// A barricade across the facing: its posts driven in first, then its wicker woven up between them, panel by panel,
    /// each rising from the ground; braces behind once it stands.
    /// </summary>
    private void DrawBarricade(Transform3D frame, float p, float secs, float worn, uint seed, float s)
    {
        const float width = 3f;
        int pieces = Panels + 2; // the posts, the panels, the braces
        float posts = PieceAt(p, 0, pieces, secs, out float ps);
        if (posts <= 0f) return;
        var back = new Basis(Vector3.Right, Mathf.DegToRad(-8f)); // leaning back a touch, away from the enemy
        for (int k = 0; k <= Panels; k++)
        {
            float across = k / (float)Panels * width - width / 2f;
            float h = 1.25f * Spring(posts);
            _timber.Add(frame * new Transform3D(back.Scaled(new Vector3(0.14f, h, 0.14f)), new Vector3(across * s, h * 0.5f * s, 0)), Wood);
            Puff(frame * new Vector3(across * s, 0.05f * s, 0), ps, seed, k);
        }
        int standing = Math.Max(1, (int)Math.Ceiling(Panels * worn));
        for (int k = 0; k < Panels; k++)
        {
            float t = PieceAt(p, k + 1, pieces, secs, out float since);
            if (t <= 0f) continue;
            float across = (k + 0.5f) / Panels * width - width / 2f;
            bool down = k >= standing;
            float h = 1.0f * Math.Clamp(t * 1.1f, 0f, 1f);
            var lean = down ? new Basis(Vector3.Right, Mathf.DegToRad(-70f)) : back;
            var panel = lean.Scaled(new Vector3(width / Panels * 0.97f, h, 1f));
            var at = new Vector3(across * s, (h * 0.5f + 0.05f) * s, 0.02f * s);
            _wicker.Add(frame * new Transform3D(panel, at), Wicker.Lerp(Wood, 0.2f * Hash(seed, k)));
            // The weave: a darker withy across it every so often.
            for (int r = 1; r <= 3 && r * 0.28f < h; r++)
                _timber.Add(frame * new Transform3D(back.Scaled(new Vector3(width / Panels, 0.05f, 0.16f)), new Vector3(across * s, r * 0.28f * s, 0.02f * s)), Wood);
            Puff(frame * new Vector3(across * s, 0.08f * s, 0.1f * s), since, seed, k + 10);
        }
        float bt = PieceAt(p, pieces - 1, pieces, secs, out _);
        if (bt > 0f)
            foreach (float across in new[] { -width / 3f, width / 3f })
            {
                var brace = new Basis(Vector3.Right, Mathf.DegToRad(-50f) * Spring(bt)).Scaled(new Vector3(0.1f, 1.3f, 0.1f));
                _timber.Add(frame * new Transform3D(brace, new Vector3(across * s, 0.45f * s, -0.4f * s)), Wood);
            }
    }

    /// <summary>
    /// A camp: a ring of pegs driven in round it one by one, the tent hauled up in its middle, and last its fire lit,
    /// flickering, with a spark rising now and then.
    /// </summary>
    private void DrawCamp(Transform3D frame, float p, float secs, uint seed, float s, int radius, int owner)
    {
        int pieces = CampPegs + 2;
        float r = radius * 0.85f;
        for (int k = 0; k < CampPegs; k++)
        {
            float t = PieceAt(p, k, pieces, secs, out float since);
            if (t <= 0f) continue;
            float a = k / (float)CampPegs * Mathf.Tau + Hash(seed, k) * 0.2f;
            var foot = new Vector3(Mathf.Sin(a) * r * s, 0, Mathf.Cos(a) * r * s);
            float h = 0.7f * Spring(t);
            var tilt = new Basis(Vector3.Up, -a) * new Basis(Vector3.Right, Mathf.DegToRad(30f)); // leaning outwards
            var up = tilt * Vector3.Up;
            _stakes.Add(frame * new Transform3D(tilt.Scaled(new Vector3(1f, h / 1.2f, 1f)), foot + up * (h * 0.5f * s)), Wood);
            Puff(frame * foot, since, seed, k);
        }
        // The tent, hauled up out of a heap of canvas, in the side's colour along its ridge.
        float tt = PieceAt(p, CampPegs, pieces, secs, out float ts);
        if (tt > 0f)
        {
            float rise = Spring(tt);
            var tent = new Basis(Vector3.Up, 0.4f).Scaled(new Vector3(1f + 0.3f * (1f - tt), Math.Max(0.15f, rise), 1f));
            var at = new Vector3(-1.1f * s, 0.5f * Math.Max(0.15f, rise) * s, 0.4f * s);
            _canvas.Add(frame * new Transform3D(tent, at), Canvas);
            var team = UnitRenderer.TeamColors[owner & 7];
            _timber.Add(frame * new Transform3D(new Basis(Vector3.Up, 0.4f).Scaled(new Vector3(0.08f, 0.08f, 1.65f)), at + new Vector3(0, 0.5f * rise * s, 0)), team);
            Puff(frame * new Vector3(-1.1f * s, 0.05f * s, 0.4f * s), ts, seed, 70);
        }
        // The fire: logs laid, then flames that flicker, and sparks.
        float ft = PieceAt(p, CampPegs + 1, pieces, secs, out _);
        if (ft > 0f)
        {
            var hearth = new Vector3(0.9f * s, 0.05f * s, -0.5f * s);
            for (int k = 0; k < 3; k++)
            {
                var log = new Basis(Vector3.Up, k * 2.1f).Scaled(new Vector3(0.12f, 0.1f, 0.7f));
                _timber.Add(frame * new Transform3D(log, hearth), Wood.Lerp(DarkSoil, 0.4f));
            }
            if (ft >= 1f)
            {
                float lit = Math.Min(1f, ft);
                for (int k = 0; k < 6; k++)
                {
                    float f = 0.5f + 0.5f * Mathf.Sin(_time * (7f + k) + k * 1.7f + seed % 13);
                    float size = (0.9f + 0.9f * f) * lit * (k < 3 ? 1.4f : 0.9f);
                    float a = k * 1.3f;
                    var at = hearth + new Vector3(Mathf.Cos(a) * 0.1f * s, (0.1f + 0.12f * k / 6f + 0.08f * f) * s, Mathf.Sin(a) * 0.1f * s);
                    _fire.Add(frame * new Transform3D(Basis.FromScale(Vector3.One * size), at), k < 3 ? Ember : Flame);
                }
                // A spark rising now and then.
                float sp = Mathf.PosMod(_time * 0.9f + seed % 7, 1f);
                _fire.Add(frame * new Transform3D(Basis.FromScale(Vector3.One * 0.35f), hearth + new Vector3(0.05f * s, (0.3f + sp * 1.2f) * s, 0)), Flame);
            }
        }
    }
}
