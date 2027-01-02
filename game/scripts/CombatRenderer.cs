using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// Draws the fighting: a health bar over every hurt or selected unit and every damaged building, what flies
/// and what a hit throws up (from <see cref="CombatSystem.Shots"/>; the looks are in CombatRenderer.Effects.cs),
/// a white ring under units that have broken and are running away, and a wider gold ring under your units that
/// wait for a choice: those that can evolve (see <see cref="EvolutionSystem"/>) and the monsters you beat (see
/// <see cref="MonsterSystem"/>), and a veteran's gold chevrons over its head with a gold ring when it rises a rank
/// (see CombatSystem.Veterancy.cs). Bars and chevrons face the camera.
/// </summary>
public partial class CombatRenderer : Node3D
{
    private const int FloatsPerInstance = 16; // 12 transform + 4 colour

    private static readonly Color BarBack = new(0.07f, 0.07f, 0.08f);
    private static readonly Color Healthy = new(0.3f, 0.9f, 0.35f);
    private static readonly Color Hurt = new(0.95f, 0.8f, 0.2f);
    private static readonly Color Dying = new(0.95f, 0.25f, 0.2f);
    private static readonly Color Arrow = new(0.95f, 0.9f, 0.75f);
    private static readonly Color Silk = new(0.92f, 0.92f, 0.9f);
    // A stone dropped through a gate's murder holes.
    private static readonly Color Stone = new(0.55f, 0.53f, 0.5f);
    private static readonly Color Blow = new(1f, 1f, 0.8f);
    private static readonly Color Routing = new(0.95f, 0.95f, 0.95f);
    private static readonly Color Evolvable = new(1f, 0.78f, 0.2f);

    /// <summary>Ticks an arrow, a spell or a boulder, and a stone dropped from a gate take to fly (see <see cref="Flight"/>).</summary>
    public const float ArrowTicks = 4;
    private const float BlastTicks = 6, DropTicks = 5;
    /// <summary>The sparks off a shield that stops a hit.</summary>
    private static readonly Color Spark = new(1f, 0.85f, 0.4f);

    private sealed class Batch
    {
        public required MultiMesh Mesh;
        public float[] Buffer = Array.Empty<float>();
        public int Count;

        public void Reserve(int n)
        {
            int needed = Math.Max(16, n);
            if (Mesh.InstanceCount >= needed) return;
            int cap = 1 << (int)Math.Ceiling(Math.Log2(needed));
            Mesh.InstanceCount = cap;
            var grown = new float[cap * FloatsPerInstance];
            Array.Copy(Buffer, grown, Math.Min(Buffer.Length, grown.Length));
            Buffer = grown;
        }

        /// <summary>Adds an instance with basis columns bx, by, bz at origin o.</summary>
        public void Add(Vector3 bx, Vector3 by, Vector3 bz, Vector3 o, Color c)
        {
            Reserve(Count + 1);
            int k = Count++ * FloatsPerInstance;
            var b = Buffer;
            b[k + 0] = bx.X; b[k + 1] = by.X; b[k + 2] = bz.X; b[k + 3] = o.X;
            b[k + 4] = bx.Y; b[k + 5] = by.Y; b[k + 6] = bz.Y; b[k + 7] = o.Y;
            b[k + 8] = bx.Z; b[k + 9] = by.Z; b[k + 10] = bz.Z; b[k + 11] = o.Z;
            b[k + 12] = c.R; b[k + 13] = c.G; b[k + 14] = c.B; b[k + 15] = 1;
        }

        public void Upload()
        {
            // Nothing was ever added: there is no buffer yet, and the Forward+ renderer logs an error for setting none.
            if (Mesh.InstanceCount == 0) return;
            RenderingServer.MultimeshSetBuffer(Mesh.GetRid(), Buffer);
            Mesh.VisibleInstanceCount = Count;
        }
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Camera3D _camera = null!;
    private ShaderMaterial _material = null!;
    private Batch _bars = null!, _fills = null!, _shots = null!, _rings = null!, _ready = null!;
    private readonly HashSet<int> _selected = new();

    public ShaderMaterial Material => _material;

    public void Init(Simulation sim, Camera3D camera, Shader shader, FogOfWar fog)
    {
        _sim = sim;
        _fog = fog;
        _camera = camera;
        _material = new ShaderMaterial { Shader = shader };
        var worldBox = new Aabb(new Vector3(-8, -8, -8),
            new Vector3(sim.World.SizeX + 16, sim.World.SizeY + 16, sim.World.SizeZ + 16) * ChunkMesher.BlockSize);
        InitEffects(worldBox);
        Batch Make(Mesh mesh, ShaderMaterial? material = null)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
            AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = material ?? _material, CustomAabb = worldBox, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            return new Batch { Mesh = mm };
        }
        _bars = Make(Quad());
        _fills = Make(Quad());
        _shots = Make(new BoxMesh { Size = Vector3.One }, _solidMaterial);
        _rings = Make(SelectionRenderer.Ring(0.32f, 0.42f, 24));
        _ready = Make(SelectionRenderer.Ring(0.47f, 0.55f, 32)); // outside the selection ring, so both show
    }

    /// <summary>Where unit <paramref name="i"/> is drawn (blocks): on its way up a ladder, in its seat aboard, a step aside to make room (<see cref="UnitRenderer.DrawnAt"/>).</summary>
    private (float X, float Z) Drawn(int i, float alpha)
    {
        var u = _sim.Units;
        return UnitRenderer.DrawnAt(_sim, i, Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha), alpha);
    }

    /// <summary>The same, <paramref name="up"/> blocks over the level it stands on, in metres.</summary>
    private Vector3 DrawnOver(int i, float up)
    {
        var (x, z) = Drawn(i, _alpha);
        return new Vector3(x, _sim.Units.Y[i] + up, z) * ChunkMesher.BlockSize;
    }

    /// <summary>The height (metres) of the ground a ring <paramref name="radius"/> metres across lies on under unit <paramref name="i"/> at (x, z) (blocks).</summary>
    private float RingY(int i, float x, float z, float alpha, float radius)
    {
        var u = _sim.Units;
        float bs = ChunkMesher.BlockSize;
        return SpellRenderer.Carried(x, z, u.Y[i], Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z, radius / bs)) * bs;
    }

    /// <summary>Rebuilds everything for this frame; <paramref name="alpha"/> is how far we are between ticks.</summary>
    public void UpdateFrame(float alpha, IReadOnlyList<int> selected)
    {
        _bars.Count = _fills.Count = _shots.Count = _rings.Count = _ready.Count = 0;
        _selected.Clear();
        foreach (int id in selected) _selected.Add(id);
        var basis = _camera.GlobalTransform.Basis;
        Vector3 right = basis.X.Normalized(), up = basis.Y.Normalized(), back = basis.Z.Normalized();
        float bs = ChunkMesher.BlockSize;

        var u = _sim.Units;
        var defs = _sim.Content.Units;
        var evolution = _sim.Evolution;
        var combat = _sim.Combat;
        // A soldier that just rose a rank: a gold ring swells out from under it (CombatSystem.Veterancy.cs).
        foreach (var p in combat.Promoted)
        {
            float f = (_sim.Tick - p.Tick + alpha) / PromotionTicks;
            int k = u.IndexOf(p.Id);
            if (f < 0 || f > 1 || k < 0 || !_fog.Shows(k)) continue;
            var (px, pz) = Drawn(k, alpha);
            float grow = 1f + 1.3f * f, lift = 0.05f + 1.6f * f * bs;
            var colour = RankGold.Lerp(Colors.White, 0.35f * (1 - f));
            _ready.Add(Vector3.Right * grow, Vector3.Up, Vector3.Back * grow, new Vector3(px * bs, RingY(k, px, pz, alpha, 0.55f) + lift, pz * bs), colour);
        }
        // A hero that just reached a hero level: two gold-white rings swell out one after the other, wider than a rank's (HeroSystem).
        foreach (var l in _sim.Heroes.Recent)
        {
            int k = u.IndexOf(l.Id);
            if (k < 0 || !_fog.Shows(k)) continue;
            var (px, pz) = Drawn(k, alpha);
            for (int wave = 0; wave < 2; wave++)
            {
                float f = (_sim.Tick - l.Tick + alpha - wave * 8) / (PromotionTicks * 1.4f);
                if (f < 0 || f > 1) continue;
                float grow = 1.2f + 2.4f * f, lift = 0.05f + 2.2f * f * bs;
                var colour = ChampionGold.Lerp(Colors.White, 0.6f * (1 - f));
                _ready.Add(Vector3.Right * grow, Vector3.Up, Vector3.Back * grow, new Vector3(px * bs, RingY(k, px, pz, alpha, 0.55f) + lift, pz * bs), colour);
            }
        }
        // A hero's finishing blow: a red ring snaps shut where the struck fell (CombatSystem.HeroSkills.cs).
        foreach (var fin in combat.Finishes)
        {
            float f = (_sim.Tick - fin.Tick + alpha) / 8f;
            if (f < 0 || f > 1) continue;
            float fx = fin.X.ToFloat(), fz = fin.Z.ToFloat();
            if (_fog.SightAt((int)fx, (int)fz) != Rts.Sim.Sight.Visible) continue;
            float grow = 1.8f - 1.2f * f;
            _ready.Add(Vector3.Right * grow, Vector3.Up, Vector3.Back * grow, new Vector3(fx * bs, (fin.Y + 0.1f) * bs, fz * bs), FinishRed.Lerp(Colors.White, 0.4f * (1 - f)));
        }
        bool evolves = evolution.Rules(PlayerControl.LocalPlayer) != null;
        for (int i = 0; i < u.Count; i++)
        {
            if (!_fog.Shows(i)) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha);
            float z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
            float y = SpellRenderer.Carried(x, z, u.Y[i], Mathf.Lerp(u.PrevY[i], u.Y[i], alpha) + ChunkRenderer.GroundDrop(x, u.Y[i], z));
            // Climbing or falling, all of it goes along with the unit on its way (UnitRenderer.Climbs.cs).
            var shift = UnitRenderer.ShiftAt(_sim, i);
            // A ring lies on the highest ground it reaches over, so a lowered step's whole neighbour does not hide it.
            if (u.Rout[i] > 0)
                _rings.Add(Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(x * bs, RingY(i, x, z, alpha, 0.42f) + 0.04f, z * bs) + shift * bs, Routing);
            if (u.Owner[i] == PlayerControl.LocalPlayer && (u.Subdued[i] || (evolves && evolution.CanEvolve(i)) || _sim.Heroes.PickLevel(i) > 0))
                _ready.Add(Vector3.Right, Vector3.Up, Vector3.Back, new Vector3(x * bs, RingY(i, x, z, alpha, 0.55f) + 0.05f, z * bs) + shift * bs, Evolvable);
            (x, y, z) = (x + shift.X, y + shift.Y, z + shift.Z);
            int rank = combat.RankOf(i);
            if (rank > 0) Chevrons(new Vector3(x, y + 3.05f, z) * bs, rank, Promoting(u.Id[i], alpha), right, up, back);
            int max = _sim.MaxHpOf(i);
            if (u.Hp[i] >= max && !_selected.Contains(u.Id[i])) continue;
            // A prisoner is kept on its last hit points: its bound hands say it is out of the fight, and a row of
            // near-empty bars over every prisoner at the town hall only cluttered the town. Shown when selected.
            if (u.Subdued[i] && _sim.Prisoners.IsPrisoner(i) && !_selected.Contains(u.Id[i])) continue;
            Bar(new Vector3(x, y + 2.5f, z) * bs, 1.2f * bs, 0.18f * bs, (float)u.Hp[i] / Math.Max(1, max), right, up, back);
        }
        foreach (var b in _sim.Buildings.All)
        {
            if (b.MaxHealth <= 0 || b.Health >= b.MaxHealth || !_fog.Shows(b)) continue;
            var top = new Vector3(b.X + b.Def.SizeX / 2f, b.Y + b.Shape.Height + 1.5f, b.Z + b.Def.SizeZ / 2f) * bs;
            Bar(top, Math.Max(2f, b.Def.SizeX * 0.8f) * bs, 0.22f * bs, (float)b.Health / b.MaxHealth, right, up, back);
        }

        DrawCoaxing(alpha, bs); // beasts being won over with food (CombatRenderer.Befriend.cs)
        DrawEffects(alpha);

        _bars.Upload();
        _fills.Upload();
        _shots.Upload();
        _rings.Upload();
        _ready.Upload();
    }

    /// <summary>Ticks the flash of a soldier rising a rank lasts.</summary>
    private const float PromotionTicks = 1.5f * Simulation.TicksPerSecond;

    private static readonly Color RankGold = new(1f, 0.8f, 0.25f);
    private static readonly Color ChampionGold = new(1f, 0.93f, 0.55f);
    private static readonly Color FinishRed = new(0.9f, 0.15f, 0.1f);

    /// <summary>How far through the flash of rising a rank unit <paramref name="id"/> is (0..1), or -1 if it did not just rise.</summary>
    private float Promoting(int id, float alpha)
    {
        var promoted = _sim.Combat.Promoted;
        for (int k = promoted.Count - 1; k >= 0; k--)
        {
            if (promoted[k].Id != id) continue;
            float f = (_sim.Tick - promoted[k].Tick + alpha) / PromotionTicks;
            return f >= 0 && f <= 1 ? f : -1;
        }
        return -1;
    }

    /// <summary>
    /// A soldier's rank over its head, facing the camera: one gold chevron a rank, stacked upward, on a dark edging so
    /// it reads on grass and snow alike; a Champion's are paler gold. Just after a rise they pop up larger and settle.
    /// </summary>
    private void Chevrons(Vector3 p, int rank, float promoting, Vector3 right, Vector3 up, Vector3 back)
    {
        float bs = ChunkMesher.BlockSize;
        float scale = promoting >= 0 ? 1f + 0.8f * (1 - promoting) * (1 - promoting) : 1f;
        float arm = 0.32f * bs * scale, thick = 0.09f * bs * scale, gap = 0.17f * bs * scale;
        var colour = rank >= CombatSystem.MaxRank ? ChampionGold : RankGold;
        if (promoting >= 0) colour = colour.Lerp(Colors.White, 0.5f * (1 - promoting));
        const float c = 0.7071f;
        Vector3 downLeft = (-right - up) * c, downRight = (right - up) * c;
        Vector3 perpL = (-right + up) * c, perpR = (right + up) * c;
        for (int k = 0; k < rank; k++)
        {
            var apex = p + up * (k * gap);
            var l = apex + downLeft * (arm / 2);
            var r = apex + downRight * (arm / 2);
            _bars.Add(downLeft * (arm + 0.05f), perpL * (thick + 0.05f), back, l, BarBack);
            _bars.Add(downRight * (arm + 0.05f), perpR * (thick + 0.05f), back, r, BarBack);
            _fills.Add(downLeft * arm, perpL * thick, back, l + back * 0.01f, colour);
            _fills.Add(downRight * arm, perpR * thick, back, r + back * 0.01f, colour);
        }
    }

    /// <summary>A bar of the given width and height centred at p, facing the camera, filled to f (0..1) from the left.</summary>
    /// <summary>No hit point bars and no words over the fighting: the intro film shows the battle bare (IntroCinematic.cs).</summary>
    public static bool Plain { get; set; }

    private void Bar(Vector3 p, float width, float height, float f, Vector3 right, Vector3 up, Vector3 back)
    {
        if (Plain) return;
        f = Mathf.Clamp(f, 0, 1);
        _bars.Add(right * (width + 0.04f), up * (height + 0.04f), back, p, BarBack);
        if (f <= 0) return;
        var color = f > 0.6f ? Healthy : f > 0.3f ? Hurt : Dying;
        var fill = p - right * (width * (1 - f) / 2) + back * 0.01f;
        _fills.Add(right * (width * f), up * height, back, fill, color);
    }

    private void Cube(Vector3 p, float size, Color c) =>
        _shots.Add(Vector3.Right * size, Vector3.Up * size, Vector3.Back * size, p, c);

    /// <summary>A thin box of the given length along dir, centred at p.</summary>
    private void Stick(Vector3 p, Vector3 dir, float length, float thickness, Color c)
    {
        var d = dir.LengthSquared() > 1e-8f ? dir.Normalized() : Vector3.Forward;
        var side = d.Cross(Vector3.Up);
        side = side.LengthSquared() > 1e-6f ? side.Normalized() : Vector3.Right;
        var up = side.Cross(d).Normalized();
        _shots.Add(side * thickness, up * thickness, d * length, p, c);
    }

    /// <summary>A 1 by 1 square in the XY plane, centred on the origin and facing +Z.</summary>
    private static ArrayMesh Quad()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        st.SetNormal(Vector3.Back);
        var a = new Vector3(-0.5f, -0.5f, 0);
        var b = new Vector3(0.5f, -0.5f, 0);
        var c = new Vector3(0.5f, 0.5f, 0);
        var d = new Vector3(-0.5f, 0.5f, 0);
        st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
        st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
        return st.Commit();
    }
}
