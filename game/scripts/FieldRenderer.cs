using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The fields of the farms: ploughed in rows, sown, green, tall and golden, mown and ploughed again, by the farmers who go
/// up and down them. Each row goes round by itself: it sprouts where it was sown, grows for <see cref="GrowSeconds"/> of the
/// match, and stands ripe until a farmer mows it, a swath with every stroke of the scythe, the wheat falling where it
/// stood; then it is hoed, and sown again. A farmer at work is drawn out on the row it works instead of at the edge of the
/// farm, where the rules have it (two of them on one spot), walks there and comes back as it goes off with its harvest;
/// with no row that needs it, it hoes the weeds out of a young one. A scarecrow in its owner's colours stands over it all.
///
/// A look only: the rules know a farm and the food its farmers bring in, and nothing of rows or wheat, so no field is the
/// same in a replay seen from elsewhere. Farms show as the other buildings do: where the player has seen them.
/// --fields=off leaves farms the bare soil they are in the rules, their farmers at the edge.
/// </summary>
public partial class FieldRenderer : Node3D
{
    /// <summary>--fields=off: no crops, and farmers stay at the edge of the farm.</summary>
    public static bool On = true;

    /// <summary>Seconds of the match from seed to ripe wheat.</summary>
    public const float GrowSeconds = 90f;

    /// <summary>Blocks: what a stroke of the scythe and one of the hoe does of a row, how far behind it the farmer stands, and its walk to and from it.</summary>
    private const float Swath = 0.9f, Furrow = 0.6f, Behind = 0.62f, WalkPace = 2.3f, StepPace = 1.3f, SowPace = 0.75f, ComePace = 4.5f;

    private enum Need : byte { Grow, Mow, Hoe, Sow }

    private sealed class Row
    {
        public Need Need;
        /// <summary>How much of it (blocks) the work it needs is done, from the end it was begun at.</summary>
        public float Done;
        public bool Back;
        /// <summary>The farmer on it, 0 for none.</summary>
        public int By;
        /// <summary>For each half block along it: the second of the match it was sown, and cut.</summary>
        public float[] Sown = Array.Empty<float>(), Cut = Array.Empty<float>();
    }

    private sealed class Field
    {
        public int Id, X, Z, Y, Long, Wide, Owner;
        /// <summary>Whether its rows run along z rather than x.</summary>
        public bool Turned;
        public Row[] Rows = Array.Empty<Row>();
        public int Frame;
        public bool Worked;
        public float Redraw;
        /// <summary>Locusts (see <c>WorldEventSystem.Locusts.cs</c>): the share of its rows eaten now (1 once stripped bare), whether it lies bare harvested early, and whether it lay bare at the last look.</summary>
        public float Eaten;
        public bool Harvested, WasBare;
        public MultiMesh Green = null!, Ripe = null!, Ridges = null!, Post = null!, Cloth = null!;
        public readonly List<MultiMeshInstance3D> Nodes = new();
    }

    /// <summary>A farmer out on a field, or on its way to it or back.</summary>
    private sealed class Hand
    {
        public int Id, Field, Row = -1, Stroke = int.MinValue, Frame;
        public float X, Z, Along, Pace, FaceX, FaceZ;
        public bool Home, AtWork, Weeds;
        /// <summary>Out at a post by a building, or on its way back from one (FieldRenderer.Posts.cs): where, the way still to go, and the level it is drawn at.</summary>
        public bool Posted, Back, Digs;
        public int PostX, PostZ, Planted = -1, Hp;
        public float Y, Shy, Look;
        public readonly List<Vector2> Way = new();
        public Vector3 Shift;
        public UnitRenderer.Trade Trade;
    }

    private Simulation _sim = null!;
    private FogOfWar _fog = null!;
    private Material _material = null!;
    private readonly Dictionary<int, Field> _fields = new();
    private static readonly Dictionary<int, Hand> Hands = new();
    private readonly List<int> _gone = new();
    private float _sliceY = 100000f, _now;
    private int _frame, _rowsSown, _rowsHoed, _rowsMown, _tuftsCut, _mostHands;
    private bool _first = true;

    /// <summary>For scripted tests: fields drawn and farmers out on them now, the most at once; rows mown, hoed and sown and tufts cut so far; and of the rows, those ripe and green now.</summary>
    public string Describe()
    {
        int ripe = 0, green = 0, out_ = 0;
        foreach (var f in _fields.Values)
            foreach (var r in f.Rows)
            {
                if (r.Need == Need.Mow) ripe++;
                else if (r.Need == Need.Grow) green++;
            }
        foreach (var h in Hands.Values) if (!h.Home && !h.Posted) out_++;
        return $"fields={_fields.Count} field_hands={out_} most_field_hands={_mostHands} rows_mown={_rowsMown} rows_hoed={_rowsHoed} rows_sown={_rowsSown} wheat_cut={_tuftsCut} rows_ripe={ripe} rows_green={green} {DescribePosts()}";
    }

    public void Init(Simulation sim, FogOfWar fog, Material material)
    {
        (_sim, _fog, _material) = (sim, fog, material);
        Hands.Clear();
        MakeMeshes();
    }

    /// <summary>Fields above the height slice are hidden, as the ground there is.</summary>
    public void SetSlice(float y) => _sliceY = y;

    // --- Farmers ------------------------------------------------------------------------------------------------

    /// <summary>
    /// Where the farmer <paramref name="id"/> is drawn (blocks): out on its row, or on its way there or back. False for
    /// anyone else, drawn where they stand.
    /// </summary>
    public static bool OutAt(int id, ref float x, ref float z, ref float pace, out float faceX, out float faceZ)
    {
        (faceX, faceZ) = (0f, 0f);
        if (Hands.Count == 0 || !Hands.TryGetValue(id, out var h)) return false;
        (x, z, pace, faceX, faceZ) = (h.X, h.Z, h.Pace, h.FaceX, h.FaceZ);
        return true;
    }

    /// <summary>What the farmer <paramref name="id"/> does on its row, and whether it is at it now rather than walking; null for one not out on a field.</summary>
    public static (UnitRenderer.Trade Trade, bool AtIt)? WorkOf(int id) =>
        Hands.Count > 0 && Hands.TryGetValue(id, out var h) && !h.Home ? (h.Trade, h.AtWork) : null;

    /// <summary>How far farmer <paramref name="id"/> is drawn from where the rules have it (blocks).</summary>
    public static Vector3 ShiftOf(int id) => Hands.Count > 0 && Hands.TryGetValue(id, out var h) ? h.Shift : Vector3.Zero;

    /// <summary>Ripens every field there is, its rows one after the other, for scripted input.</summary>
    public void Ripen()
    {
        foreach (var f in _fields.Values)
            for (int k = 0; k < f.Rows.Length; k++)
            {
                var r = f.Rows[k];
                Array.Fill(r.Sown, _now - GrowSeconds * (1.05f - 0.06f * k));
                (r.Need, r.Done) = (Ripe(r) ? Need.Mow : Need.Grow, 0f);
            }
    }

    /// <summary>A frame: <paramref name="delta"/> in seconds of the match (none while it is paused).</summary>
    public void UpdateFrame(float delta, float alpha)
    {
        if (!On && !Posts) return;
        _frame++;
        _now = (_sim.Tick - 1 + alpha) / Simulation.TicksPerSecond;
        if (On) FindFields();
        StepHands(delta, alpha);
        foreach (var f in _fields.Values)
        {
            if (Locusts(f)) f.Worked = true;
            foreach (var r in f.Rows)
                if (r.Need == Need.Grow && Ripe(r)) (r.Need, r.Done) = (Need.Mow, 0f);
            bool shown = f.Y * ChunkMesher.BlockSize <= _sliceY;
            foreach (var n in f.Nodes) n.Visible = shown;
            f.Redraw -= delta;
            if (!shown || !f.Worked && f.Redraw > 0f) continue;
            f.Redraw = 0.5f;
            f.Worked = false;
            Draw(f);
        }
        _first = false;
    }

    /// <summary>
    /// A locust swarm at the field: the rows it is eating go one after another while it feeds, all once stripped; a field
    /// harvested early stands as stubble; once it may grow again it is sown afresh. True if how it looks changed.
    /// </summary>
    private bool Locusts(Field f)
    {
        var b = _sim.Buildings.Get(f.Id);
        if (b == null) return false;
        bool bare = b.Bare(_sim.Tick);
        float eaten = bare && b.Stripped ? 1f : 0f;
        if (!bare && _sim.Happenings.SwarmUp is { } e && e.Target == f.Id)
            eaten = Math.Clamp((float)e.Feeding / Rts.Sim.World.WorldEventSystem.FeedTicks, 0f, 1f);
        bool harvested = bare && !b.Stripped;
        bool changed = Math.Abs(eaten - f.Eaten) > 0.02f || harvested != f.Harvested || bare != f.WasBare;
        if (f.WasBare && !bare)
            foreach (var r in f.Rows)
            {
                Array.Fill(r.Sown, _now);
                Array.Fill(r.Cut, -1000f);
                (r.Need, r.Done) = (Need.Grow, 0f);
            }
        (f.Eaten, f.Harvested, f.WasBare) = (eaten, harvested, bare);
        return changed;
    }

    private bool Ripe(Row r)
    {
        foreach (float s in r.Sown) if (_now - s < GrowSeconds) return false;
        return true;
    }

    private void FindFields()
    {
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Kind != BuildingKind.Farm || !b.Active) continue;
            if (!_fog.HasSeen(b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) || _fog.Hidden(b)) continue;
            if (_fields.TryGetValue(b.Id, out var f) && f.Long * f.Wide == b.Shape.SizeX * b.Shape.SizeZ && f.X == b.X && f.Z == b.Z)
            {
                (f.Frame, f.Owner) = (_frame, b.Owner);
                continue;
            }
            if (f != null) Forget(f);
            bool turned = b.Shape.SizeZ > b.Shape.SizeX;
            f = new Field
            {
                Id = b.Id, X = b.X, Z = b.Z, Y = b.Y, Owner = b.Owner, Turned = turned, Frame = _frame,
                Long = turned ? b.Shape.SizeZ : b.Shape.SizeX, Wide = turned ? b.Shape.SizeX : b.Shape.SizeZ,
            };
            // One just built was sown as it was laid out; one that was there before is somewhere in its round.
            f.Rows = new Row[f.Wide];
            for (int k = 0; k < f.Wide; k++)
            {
                var r = f.Rows[k] = new Row { Sown = new float[f.Long * 2], Cut = new float[f.Long * 2], Back = (k & 1) != 0 };
                float age = _first ? Hash(b.Id, k, 1) * 1.25f : 0.10f + 0.05f * (f.Wide - k) * 0.6f;
                Array.Fill(r.Sown, _now - age * GrowSeconds);
                Array.Fill(r.Cut, -1000f);
            }
            MakeNodes(f);
            _fields[b.Id] = f;
        }
        _gone.Clear();
        foreach (var f in _fields.Values) if (f.Frame != _frame) _gone.Add(f.Id);
        foreach (int id in _gone) Forget(_fields[id]);
    }

    private void Forget(Field f)
    {
        foreach (var n in f.Nodes) n.QueueFree();
        _fields.Remove(f.Id);
    }

    private void StepHands(float delta, float alpha)
    {
        var u = _sim.Units;
        int out_ = 0, posted = 0;
        for (int i = 0; i < u.Count; i++)
        {
            int id = u.Id[i];
            bool farms = u.Job[i] == UnitJob.Farm && u.Phase[i] == JobPhase.Working && u.Target[i] == 0 && u.Rout[i] == 0 && u.Asleep[i] == 0
                && _fields.ContainsKey(u.JobTarget[i]) && _fog.Shows(i);
            // At a fishing hut, a forester's lodge, a quarry or a mine: out at its post (FieldRenderer.Posts.cs).
            var post = farms ? null : PostOf(i);
            Hand? h = null;
            if (!farms && post == null && (Hands.Count == 0 || !Hands.TryGetValue(id, out h))) continue;
            float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha), y = Mathf.Lerp(u.PrevY[i], u.Y[i], alpha);
            if (h == null && !Hands.TryGetValue(id, out h)) Hands[id] = h = new Hand { Id = id, X = x, Z = z, Y = y, Hp = u.Hp[i] };
            h.Frame = _frame;
            float bx = h.X, bz = h.Z;
            // One that is struck runs back to where it is struck, and is in no hurry to go out again.
            if (u.Hp[i] < h.Hp) h.Shy = ShyOf;
            (h.Hp, h.Shy) = (u.Hp[i], h.Shy - delta);
            if (h.Posted && (post == null || h.Shy > 0f || h.Field != post.Id)) (h.Posted, h.Back, h.Look) = (false, true, 0f);
            if (farms)
            {
                out_++;
                if (h.Home || h.Field != u.JobTarget[i]) Leave(h);
                (h.Home, h.Field, h.Y) = (false, u.JobTarget[i], y);
                Farm(h, _fields[h.Field], delta, alpha);
            }
            else if (post != null && h.Shy <= 0f && Post(h, i, post, delta))
            {
                posted++;
                if (h.Row >= 0) Leave(h);
                (h.Home, h.Field) = (false, post.Id);
                Settle(h, delta);
            }
            else
            {
                // Its harvest is in, or it is sent elsewhere: back to where the rules have it, at a run if it must.
                if (!h.Home) Leave(h);
                (h.Home, h.AtWork) = (true, false);
                float far = MathF.Sqrt((x - h.X) * (x - h.X) + (z - h.Z) * (z - h.Z));
                float step = MathF.Max(ComePace, far * 1.6f) * delta;
                if (far <= step + 0.02f && MathF.Abs(y - h.Y) < 0.1f && h.Shy <= 0f || far > 2 * PostReach)
                {
                    Hands.Remove(id);
                    continue;
                }
                if (h.Back && WalksBack(h, x, z, far, step, delta)) Settle(h, delta);
                else
                {
                    step = Math.Min(step, far);
                    if (far > 1e-4f) (h.X, h.Z) = (h.X + (x - h.X) / far * step, h.Z + (z - h.Z) / far * step);
                    h.Y = Mathf.MoveToward(h.Y, y, 6f * delta);
                }
            }
            h.Shift = new Vector3(h.X - x, h.Y - y, h.Z - z);
            float mx = h.X - bx, mz = h.Z - bz, moved = MathF.Sqrt(mx * mx + mz * mz);
            if (delta > 1e-5f) h.Pace = moved / delta;
            if (!h.AtWork && moved > 1e-4f) (h.FaceX, h.FaceZ) = (mx / moved, mz / moved);
        }
        (_mostHands, _mostPosted) = (Math.Max(_mostHands, out_), Math.Max(_mostPosted, posted));
        if (Hands.Count == 0) return;
        _gone.Clear();
        foreach (var h in Hands.Values) if (h.Frame != _frame) _gone.Add(h.Id);
        foreach (int id in _gone)
        {
            Leave(Hands[id]);
            Hands.Remove(id);
        }
    }

    /// <summary>It lets go of its row, for another to go on with.</summary>
    private void Leave(Hand h)
    {
        if (h.Row >= 0 && _fields.TryGetValue(h.Field, out var f) && h.Row < f.Rows.Length && f.Rows[h.Row].By == h.Id) f.Rows[h.Row].By = 0;
        (h.Row, h.AtWork, h.Stroke) = (-1, false, int.MinValue);
    }

    /// <summary>The place on <paramref name="f"/> (blocks), <paramref name="along"/> its row from its one end and <paramref name="across"/> from its first row's edge.</summary>
    private static (float X, float Z) At(Field f, float along, float across) => f.Turned ? (f.X + across, f.Z + along) : (f.X + along, f.Z + across);

    private void Farm(Hand h, Field f, float delta, float alpha)
    {
        if (h.Row >= f.Rows.Length) h.Row = -1;
        if (h.Row < 0 && !Pick(h, f)) return;
        var r = f.Rows[h.Row];
        float done = h.Weeds ? h.Along : r.Done;
        // It stands behind what it does next, on what is done, and moves up as that gets on.
        float ahead = done - Behind;
        var (gx, gz) = At(f, r.Back ? f.Long - ahead : ahead, h.Row + 0.5f);
        float dx = gx - h.X, dz = gz - h.Z, far = MathF.Sqrt(dx * dx + dz * dz);
        float pace = h.AtWork ? h.Trade.Style == Strike.Sow ? SowPace * 1.3f : StepPace : WalkPace;
        float step = Math.Min(far, pace * delta);
        if (far > 1e-4f) (h.X, h.Z) = (h.X + dx / far * step, h.Z + dz / far * step);
        if (!h.AtWork)
        {
            if (far - step > 0.06f) return;
            (h.AtWork, h.Stroke) = (true, int.MinValue);
        }
        var (fx, fz) = f.Turned ? (0f, 1f) : (1f, 0f);
        (h.FaceX, h.FaceZ) = r.Back ? (-fx, -fz) : (fx, fz);
        if (h.Trade.Style == Strike.Sow)
        {
            // Seed falls as it walks.
            float before = r.Done;
            r.Done += SowPace * delta;
            for (int k = 0; k < r.Sown.Length; k++)
                if (Along(f, r, k) is float a && a >= before && a < r.Done) r.Sown[k] = _now + Hash(f.Id, h.Row, k) * 4f;
        }
        else
        {
            int stroke = UnitRenderer.StrokeAt(h.Trade.Style, h.Id, _sim.Tick - 1 + (double)alpha).Stroke;
            if (h.Stroke == int.MinValue) h.Stroke = stroke;
            if (stroke == h.Stroke) return;
            h.Stroke = stroke;
            float before = done;
            done += h.Trade.Style == Strike.Mow ? Swath : Furrow;
            if (h.Weeds)
            {
                h.Along = done;
                // The weeds can wait once there is a row with more to do on it.
                if (Array.Exists(f.Rows, o => o.By == 0 && o.Need != Need.Grow))
                {
                    Leave(h);
                    return;
                }
            }
            else r.Done = done;
            if (h.Trade.Style == Strike.Mow)
                for (int k = 0; k < r.Cut.Length; k++)
                    if (Along(f, r, k) is float a && a >= before && a < done)
                    {
                        // Across its sweep, one after the other.
                        r.Cut[k] = _now + (a - before) * 0.08f;
                        _tuftsCut += 2;
                    }
        }
        f.Worked = true;
        if ((h.Weeds ? h.Along : r.Done) < f.Long) return;
        if (!h.Weeds)
        {
            (r.Need, r.Done) = (r.Need switch { Need.Mow => Need.Hoe, Need.Hoe => Need.Sow, _ => Need.Grow }, 0f);
            if (r.Need == Need.Hoe) _rowsMown++;
            else if (r.Need == Need.Sow) _rowsHoed++;
            else _rowsSown++;
            // On with the same row from the end it stands at, while there is more to do on it.
            if (r.Need != Need.Grow)
            {
                r.Back = !r.Back;
                Take(h, r);
                return;
            }
        }
        Leave(h);
    }

    /// <summary>How far along row r, from the end its work began at, its half block <paramref name="k"/> is (blocks).</summary>
    private static float Along(Field f, Row r, int k) => r.Back ? f.Long - (k + 0.5f) * 0.5f : (k + 0.5f) * 0.5f;

    /// <summary>The next row for a farmer: one left half done, one that is ripe, one to sow or hoe, the nearest first; else the weeds in the youngest.</summary>
    private bool Pick(Hand h, Field f)
    {
        int best = -1;
        float least = float.MaxValue;
        for (int k = 0; k < f.Rows.Length; k++)
        {
            var r = f.Rows[k];
            if (r.By != 0) continue;
            var (ex, ez) = At(f, f.Long * 0.5f, k + 0.5f);
            float near = MathF.Abs(f.Turned ? ex - h.X : ez - h.Z);
            float cost = r.Need switch { Need.Mow => 10f, Need.Sow => 12f, Need.Hoe => 14f, _ => 100f + Age(r) * 50f } - (r.Done > 0f ? 9f : 0f) + near * 0.5f;
            // Not elbow to elbow with another.
            if (k > 0 && f.Rows[k - 1].By != 0 || k + 1 < f.Rows.Length && f.Rows[k + 1].By != 0) cost += 1.5f;
            if (cost < least) (least, best) = (cost, k);
        }
        if (best < 0) return false;
        var row = f.Rows[best];
        h.Row = best;
        row.By = h.Id;
        h.Weeds = row.Need == Need.Grow;
        h.Along = 0f;
        if (h.Weeds || row.Done <= 0f)
        {
            // From the end nearer to it.
            var (ax, az) = At(f, 0f, best + 0.5f);
            var (bx, bz) = At(f, f.Long, best + 0.5f);
            row.Back = (bx - h.X) * (bx - h.X) + (bz - h.Z) * (bz - h.Z) < (ax - h.X) * (ax - h.X) + (az - h.Z) * (az - h.Z);
        }
        Take(h, row);
        return true;
    }

    private static void Take(Hand h, Row r)
    {
        h.Trade = r.Need switch
        {
            Need.Mow => new(Strike.Mow, DetailedUnits.Tool.Scythe),
            Need.Sow => new(Strike.Sow, DetailedUnits.Tool.Hands),
            _ => new(Strike.Hoe, DetailedUnits.Tool.Hoe),
        };
        (h.AtWork, h.Stroke) = (false, int.MinValue);
    }

    private float Age(Row r) => Math.Clamp((_now - r.Sown[r.Sown.Length / 2]) / GrowSeconds, 0f, 1f);

    private static float Hash(int a, int b, int c)
    {
        uint h = (uint)a * 2654435761u ^ (uint)b * 1597334677u ^ (uint)c * 3812015801u;
        h = (h ^ h >> 15) * 2246822519u;
        h = (h ^ h >> 13) * 3266489917u;
        return ((h ^ h >> 16) & 0xffffff) / 16777216f;
    }

    // --- Drawing ------------------------------------------------------------------------------------------------

    private static ArrayMesh _greenMesh = null!, _ripeMesh = null!, _ridgeMesh = null!, _postMesh = null!, _clothMesh = null!;

    /// <summary>The marks of the terrain's shader (TerrainMaterials.cs) for what sways in the wind and for flat colour.</summary>
    private const float Sways = LowPolyFoliage.GrassMark, Flat = 0.9375f;

    private static void MakeMeshes()
    {
        if (_greenMesh != null) return;
        float s = ChunkMesher.BlockSize;
        // Tufts a block high, in near white: each is tinted by how ripe it is.
        var green = new Triangles();
        var ripe = new Triangles();
        for (int k = 0; k < 6; k++)
        {
            float a = k * 2.4f + 0.3f, r = 0.05f + 0.13f * Hash(k, 1, 7), lean = 0.10f + 0.12f * Hash(k, 2, 7), h = 0.78f + 0.22f * Hash(k, 3, 7);
            var foot = new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r);
            var tip = foot + new Vector3(MathF.Cos(a) * lean, h, MathF.Sin(a) * lean);
            float shade = 0.82f + 0.24f * Hash(k, 4, 7);
            green.Blade(foot * s, tip * s, 0.075f * s, new Color(shade, shade, shade, Sways));
            if (k == 5) continue;
            // A stalk with its ear, heavy enough to nod.
            var neck = foot + new Vector3(MathF.Cos(a) * lean * 0.5f, h * 0.8f, MathF.Sin(a) * lean * 0.5f);
            ripe.Blade(foot * s, neck * s, 0.05f * s, new Color(shade * 0.8f, shade * 0.84f, shade * 0.72f, Sways), stem: true);
            ripe.Ear(neck * s, (neck + new Vector3(MathF.Cos(a) * 0.14f, 0.26f, MathF.Sin(a) * 0.14f)) * s, 0.055f * s, new Color(Math.Min(1f, shade * 1.1f), Math.Min(1f, shade * 1.06f), shade, Sways));
        }
        _greenMesh = green.Mesh();
        _ripeMesh = ripe.Mesh();
        // A ridge of turned earth, a block long along x.
        var ridge = new Triangles();
        ridge.Ridge(s, 0.44f * s, 0.11f * s, new Color(1f, 1f, 1f, Flat));
        _ridgeMesh = ridge.Mesh();
        // The scarecrow: a post and a crossbar with a sack for a head, straw for hands and a battered hat; its shirt by itself, in its owner's colours.
        var post = new Triangles();
        Color wood = new(0.42f, 0.29f, 0.17f, Flat), sack = new(0.78f, 0.66f, 0.44f, Flat), straw = new(0.88f, 0.72f, 0.34f, Flat), dark = new(0.16f, 0.12f, 0.09f, Flat), felt = new(0.4f, 0.27f, 0.17f, Flat);
        post.Box(new Vector3(0, 1.0f, 0) * s, new Vector3(0.1f, 2f, 0.1f) * s, wood);
        post.Box(new Vector3(0, 1.62f, 0) * s, new Vector3(2.1f, 0.09f, 0.09f) * s, wood);
        post.Box(new Vector3(0, 2.13f, 0) * s, new Vector3(0.38f, 0.4f, 0.34f) * s, sack);
        post.Box(new Vector3(-0.09f, 2.18f, 0.175f) * s, new Vector3(0.07f, 0.07f, 0.02f) * s, dark);
        post.Box(new Vector3(0.09f, 2.18f, 0.175f) * s, new Vector3(0.07f, 0.07f, 0.02f) * s, dark);
        post.Box(new Vector3(0, 2.03f, 0.175f) * s, new Vector3(0.2f, 0.035f, 0.02f) * s, dark);
        // A battered dark hat, so nobody takes it for one of the farmers.
        post.Cone(new Vector3(0, 2.29f, 0) * s, 0.38f * s, 0.08f * s, felt);
        post.Cone(new Vector3(0.02f, 2.32f, 0) * s, 0.25f * s, 0.34f * s, felt);
        for (int side = -1; side <= 1; side += 2)
            for (int k = 0; k < 5; k++)
            {
                var wrist = new Vector3(side * 0.92f, 1.62f, 0);
                post.Blade(wrist * s, (wrist + new Vector3(side * (0.2f + 0.05f * k), 0.16f - 0.12f * k, (k - 2f) * 0.08f)) * s, 0.07f * s, straw with { A = Sways });
            }
        _postMesh = post.Mesh();
        var cloth = new Triangles();
        var white = new Color(1f, 1f, 1f, Flat);
        cloth.Box(new Vector3(0, 1.48f, 0) * s, new Vector3(0.52f, 0.66f, 0.28f) * s, white);
        for (int side = -1; side <= 1; side += 2)
        {
            cloth.Box(new Vector3(side * 0.56f, 1.62f, 0) * s, new Vector3(0.66f, 0.24f, 0.2f) * s, white);
            cloth.Rag(new Vector3(side * 0.14f, 1.16f, 0.1f) * s, 0.28f * s, 0.42f * s, new Color(0.9f, 0.9f, 0.9f, Sways));
            cloth.Rag(new Vector3(side * 0.6f, 1.51f, 0.02f) * s, 0.5f * s, 0.34f * s, new Color(0.84f, 0.84f, 0.84f, Sways));
        }
        _clothMesh = cloth.Mesh();
    }

    private void MakeNodes(Field f)
    {
        float s = ChunkMesher.BlockSize;
        MultiMesh Make(Mesh mesh, bool shadow)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh };
            var node = new MultiMeshInstance3D
            {
                Multimesh = mm, MaterialOverride = _material, Position = new Vector3(f.X, f.Y, f.Z) * s,
                CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                CustomAabb = new Aabb(new Vector3(-1, -1, -1) * s, new Vector3((f.Turned ? f.Wide : f.Long) + 2, 5f, (f.Turned ? f.Long : f.Wide) + 2) * s),
            };
            AddChild(node);
            f.Nodes.Add(node);
            return mm;
        }
        (f.Green, f.Ripe, f.Ridges) = (Make(_greenMesh, false), Make(_ripeMesh, true), Make(_ridgeMesh, false));
        (f.Post, f.Cloth) = (Make(_postMesh, true), Make(_clothMesh, true));
    }

    private static readonly Color Seedling = new(0.48f, 0.68f, 0.2f), Leaf = new(0.3f, 0.52f, 0.15f), Gold = new(0.93f, 0.72f, 0.27f), Stubble = new(0.8f, 0.66f, 0.34f),
        Chewed = new(0.42f, 0.36f, 0.2f),
        Dry = new(0.38f, 0.27f, 0.15f), Turned = new(0.27f, 0.18f, 0.1f);

    private readonly List<float> _greenBuffer = new(), _ripeBuffer = new(), _ridgeBuffer = new();

    private void Draw(Field f)
    {
        _greenBuffer.Clear();
        _ripeBuffer.Clear();
        _ridgeBuffer.Clear();
        float s = ChunkMesher.BlockSize;
        for (int k = 0; k < f.Rows.Length; k++)
        {
            var r = f.Rows[k];
            for (int c = 0; c < r.Sown.Length; c++)
            {
                float a = Along(f, r, c);
                bool past = a < r.Done;
                bool stands = r.Need is Need.Grow or Need.Mow && !(r.Need == Need.Mow && past) || r.Need == Need.Sow && past;
                bool lies = r.Need == Need.Mow && past || r.Need == Need.Hoe && !past;
                // Eaten by locusts row by row, or brought in early: ragged stalks, or stubble.
                bool eaten = f.Eaten > 0f && (k + 0.5f) / f.Rows.Length <= f.Eaten;
                if (eaten || f.Harvested) stands = lies = false;
                float grown = stands ? Math.Clamp((_now - r.Sown[c]) / GrowSeconds, 0f, 1f) : 0f;
                for (int line = 0; line < 2; line++)
                {
                    int seed = k * 64 + c * 2 + line;
                    float j1 = Hash(f.Id, seed, 1), j2 = Hash(f.Id, seed, 2), j3 = Hash(f.Id, seed, 3);
                    float along = (c + 0.5f) * 0.5f + (j1 - 0.5f) * 0.2f, across = k + 0.27f + line * 0.46f + (j2 - 0.5f) * 0.1f;
                    if (!Soil(f, along, across)) continue;
                    var at = Ground(f, along, across, 0.07f) * s;
                    var turn = new Basis(Vector3.Up, j3 * Mathf.Tau);
                    if (eaten) Add(_greenBuffer, turn.Scaled(new Vector3(0.3f + 0.2f * j1, 0.12f + 0.22f * j2, 0.3f)), at, Chewed * (0.85f + 0.3f * j3));
                    else if (f.Harvested) Add(_greenBuffer, turn.Scaled(new Vector3(0.9f, 0.16f, 0.9f)), at, Stubble);
                    else if (stands)
                    {
                        float g = Math.Clamp(grown * (0.94f + 0.12f * j1), 0f, 1f);
                        if (g < 0.02f) continue;
                        float tall = (0.16f + 0.94f * Mathf.SmoothStep(0f, 0.72f, g)) * (0.9f + 0.2f * j2), wide = 0.55f + 0.6f * Mathf.SmoothStep(0f, 0.5f, g);
                        var tint = g < 0.35f ? Seedling.Lerp(Leaf, g / 0.35f) : Leaf.Lerp(Gold, Mathf.SmoothStep(0.55f, 0.95f, g));
                        tint = tint * (0.92f + 0.16f * j3);
                        Add(g < 0.6f ? _greenBuffer : _ripeBuffer, turn.Scaled(new Vector3(wide, tall, wide)), at, tint);
                    }
                    else if (lies)
                    {
                        // Cut: it topples over to the side it was mown to and lies in its swath, its stubble left standing.
                        float t = Math.Clamp((_now - r.Cut[c]) / 0.35f, 0f, 1f);
                        float fall = t * t * 1.42f;
                        var axis = f.Turned ? Vector3.Back : Vector3.Right;
                        var down = new Basis(axis, fall) * new Basis(Vector3.Up, (j3 - 0.5f) * 0.9f);
                        Add(_ripeBuffer, down.Scaled(new Vector3(1.05f, 0.96f, 1.05f)), at + Vector3.Up * (0.05f * t * s), Gold * (0.9f + 0.14f * j1));
                        if (t > 0f) Add(_greenBuffer, turn.Scaled(new Vector3(0.9f, 0.16f, 0.9f)), at, Stubble);
                    }
                }
            }
            for (int c = 0; c < f.Long; c++)
                for (int line = 0; line < 2; line++)
                {
                    float along = c + 0.5f, across = k + 0.27f + line * 0.46f, a = r.Back ? f.Long - along : along;
                    if (!Soil(f, along, across)) continue;
                    bool turned = r.Need == Need.Hoe && a < r.Done || r.Need == Need.Sow || r.Need == Need.Grow && Age(r) < 0.3f;
                    var basis = f.Turned ? new Basis(Vector3.Up, Mathf.Pi / 2f) : Basis.Identity;
                    float high = turned ? 1.15f : 0.8f;
                    Add(_ridgeBuffer, basis.Scaled(new Vector3(1f, high, 1f)), Ground(f, along, across, 0f) * s, (turned ? Turned : Dry) * (0.94f + 0.12f * Hash(f.Id, k * 32 + c, line + 5)));
                }
        }
        Send(f.Green, _greenBuffer);
        Send(f.Ripe, _ripeBuffer);
        Send(f.Ridges, _ridgeBuffer);
        // The scarecrow, between two rows a third of the way along.
        float sa = MathF.Floor(f.Long * 0.66f) + 0.5f, sc = MathF.Floor(f.Wide * 0.5f);
        _ridgeBuffer.Clear();
        if (Soil(f, sa, sc))
        {
            var look = new Basis(Vector3.Up, -0.3f + Hash(f.Id, 3, 3) * 0.7f) * new Basis(Vector3.Back, 0.06f);
            Add(_ridgeBuffer, look, Ground(f, sa, sc, 0f) * s, Colors.White);
        }
        Send(f.Post, _ridgeBuffer);
        if (_ridgeBuffer.Count > 0)
        {
            // Faded by the sun and the rain.
            var team = UnitRenderer.TeamColors[f.Owner & 7].Lerp(new Color(0.52f, 0.42f, 0.32f), 0.4f);
            (_ridgeBuffer[12], _ridgeBuffer[13], _ridgeBuffer[14]) = (team.R, team.G, team.B);
        }
        Send(f.Cloth, _ridgeBuffer);
    }

    /// <summary>Whether there is still soil of the farm there, rather than a hole or a heap.</summary>
    private bool Soil(Field f, float along, float across)
    {
        var (x, z) = At(f, along, across);
        int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
        return _sim.World.InBounds(ix, f.Y - 1, iz) && _sim.World.Get(ix, f.Y - 1, iz) == BlockType.Farmland;
    }

    /// <summary>The place on the drawn ground there, from the field's corner (blocks).</summary>
    private static Vector3 Ground(Field f, float along, float across, float up)
    {
        var (x, z) = At(f, along, across);
        float swell = ChunkRenderer.LowPoly ? LowPolyMesher.SwellAt(x, z) : 0f;
        return new Vector3(x - f.X, up + swell, z - f.Z);
    }

    private static void Add(List<float> to, Basis b, Vector3 at, Color c)
    {
        to.Add(b.X.X); to.Add(b.Y.X); to.Add(b.Z.X); to.Add(at.X);
        to.Add(b.X.Y); to.Add(b.Y.Y); to.Add(b.Z.Y); to.Add(at.Y);
        to.Add(b.X.Z); to.Add(b.Y.Z); to.Add(b.Z.Z); to.Add(at.Z);
        to.Add(c.R); to.Add(c.G); to.Add(c.B); to.Add(1f);
    }

    private static void Send(MultiMesh mm, List<float> buffer)
    {
        int n = buffer.Count / 16;
        if (mm.InstanceCount != n) mm.InstanceCount = n;
        if (n > 0) mm.Buffer = buffer.ToArray();
    }

    /// <summary>A small mesh of flat triangles with a colour each, lit mostly from above as the grass is.</summary>
    private sealed class Triangles
    {
        private readonly List<Vector3> _at = new(), _normals = new();
        private readonly List<Color> _colors = new();
        private readonly List<Vector2> _sway = new();

        private void Tri(Vector3 a, Vector3 b, Vector3 c, Color color, float sa, float sb, float sc, bool soft, bool both)
        {
            var n = (c - a).Cross(b - a).Normalized();
            var lit = soft ? (n * 0.45f + Vector3.Up).Normalized() : n;
            void Put(Vector3 p, float sway, Vector3 normal) { _at.Add(p); _normals.Add(normal); _colors.Add(color); _sway.Add(new Vector2(sway, 0)); }
            Put(a, sa, lit); Put(b, sb, lit); Put(c, sc, lit);
            if (!both) return;
            var other = soft ? (-n * 0.45f + Vector3.Up).Normalized() : -n;
            Put(a, sa, other); Put(c, sc, other); Put(b, sb, other);
        }

        /// <summary>A blade from its foot to its tip, three-sided, swaying at the tip; a <paramref name="stem"/> does not come to a point.</summary>
        public void Blade(Vector3 foot, Vector3 tip, float wide, Color c, bool stem = false)
        {
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.Tau / 3f, b = (k + 1) * Mathf.Tau / 3f;
                Vector3 pa = new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * wide * 0.5f, pb = new Vector3(MathF.Cos(b), 0, MathF.Sin(b)) * wide * 0.5f;
                Tri(foot + pa, tip, foot + pb, c, 0f, 1f, 0f, true, false);
                if (stem) Tri(foot + pa, tip + pa * 0.5f, tip, c, 0f, 1f, 1f, true, false);
            }
        }

        /// <summary>An ear of wheat: thick in the middle, to a point at both ends.</summary>
        public void Ear(Vector3 from, Vector3 to, float wide, Color c)
        {
            var mid = from.Lerp(to, 0.42f);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.Tau / 4f, b = (k + 1) * Mathf.Tau / 4f;
                Vector3 pa = mid + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * wide, pb = mid + new Vector3(MathF.Cos(b), 0, MathF.Sin(b)) * wide;
                Tri(pa, to, pb, c, 1f, 1.15f, 1f, true, false);
                Tri(pa, pb, from, new Color(c.R * 0.86f, c.G * 0.86f, c.B * 0.86f, c.A), 1f, 1f, 1f, true, false);
            }
        }

        /// <summary>A three-cornered ridge along x, <paramref name="length"/> long, round the middle of its foot.</summary>
        public void Ridge(float length, float wide, float high, Color c)
        {
            float l = length * 0.5f, w = wide * 0.5f;
            Vector3 a = new(-l, 0, w), b = new(l, 0, w), t0 = new(-l, high, 0), t1 = new(l, high, 0), d = new(-l, 0, -w), e = new(l, 0, -w);
            Tri(a, t1, b, c, 0, 0, 0, false, false);
            Tri(a, t0, t1, c, 0, 0, 0, false, false);
            Tri(e, t0, d, c, 0, 0, 0, false, false);
            Tri(e, t1, t0, c, 0, 0, 0, false, false);
        }

        public void Box(Vector3 middle, Vector3 size, Color c)
        {
            var h = size * 0.5f;
            void Side(Vector3 n, Vector3 r, Vector3 up)
            {
                Vector3 o = middle + n * h, x = r * h, y = up * h;
                Tri(o - x - y, o - x + y, o + x + y, c, 0, 0, 0, false, false);
                Tri(o - x - y, o + x + y, o + x - y, c, 0, 0, 0, false, false);
            }
            Side(Vector3.Right, Vector3.Forward, Vector3.Up);
            Side(Vector3.Left, Vector3.Back, Vector3.Up);
            Side(Vector3.Back, Vector3.Right, Vector3.Up);
            Side(Vector3.Forward, Vector3.Left, Vector3.Up);
            Side(Vector3.Up, Vector3.Right, Vector3.Forward);
            Side(Vector3.Down, Vector3.Right, Vector3.Back);
        }

        public void Cone(Vector3 foot, float radius, float high, Color c)
        {
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.Tau / 8f, b = (k + 1) * Mathf.Tau / 8f;
                Vector3 pa = foot + new Vector3(MathF.Cos(a), 0, MathF.Sin(a)) * radius, pb = foot + new Vector3(MathF.Cos(b), 0, MathF.Sin(b)) * radius;
                Tri(pa, foot + Vector3.Up * high, pb, c, 0, 0, 0, false, true);
            }
        }

        /// <summary>A rag hanging from a line <paramref name="wide"/> across its top, loose at the bottom.</summary>
        public void Rag(Vector3 top, float wide, float drop, Color c)
        {
            Vector3 a = top - Vector3.Right * wide * 0.5f, b = top + Vector3.Right * wide * 0.5f;
            Tri(a, b, top + new Vector3(-wide * 0.2f, -drop, 0), c, 0f, 0f, 1.4f, false, true);
            Tri(top, b, top + new Vector3(wide * 0.34f, -drop * 0.8f, 0), c, 0f, 0f, 1.4f, false, true);
        }

        public ArrayMesh Mesh()
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = _at.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Color] = _colors.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = _sway.ToArray();
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }
}
