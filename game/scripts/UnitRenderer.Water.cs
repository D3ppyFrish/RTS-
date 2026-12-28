using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Units in water. The rules let anyone wade through water a block deep, up to a man's waist, and those that live in it
/// (<see cref="UnitDef.Amphibious"/>, and the merfolk) go through it as fast as on land. Here it is worked out how deep
/// each one drawn stands and what it does there: it wades (see <c>DetailedUnits.Water.cs</c>), or one that lives in water
/// and is on its way somewhere lies down in it and swims. Those in water, and those still dripping from it, are listed
/// for <see cref="SplashRenderer"/>, which draws what they do to the water. Only a look: the rules know nothing of it.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>Whether units wade and swim (<c>--wading=off</c> leaves them walking along the bottom, the water unmoved).</summary>
    public static bool Wading = true;

    /// <summary>Seconds a unit drips after it has come out of the water.</summary>
    public const float DripSeconds = 2.6f;

    /// <summary>How deep (blocks) the water has to be for a unit to wade rather than walk through it, and to swim in it.</summary>
    private const float WadeDeep = 0.3f, SwimDeep = 0.5f;

    /// <summary>One unit in the water, or just out of it, as it is drawn this frame (metres).</summary>
    public struct Wet
    {
        public int Id;
        /// <summary>Its feet, and how high over them the water stands (0 once it is out).</summary>
        public Vector3 At;
        public float Depth;
        /// <summary>How high the water is (in the world), or was where it came out of it.</summary>
        public float Surface;
        /// <summary>Which way it is going and how fast over the ground (metres a second).</summary>
        public Vector2 Way;
        public float Speed;
        /// <summary>How tall it is, and how far from its middle to its sides at the water.</summary>
        public float Height, Wide;
        /// <summary>How far it is laid out swimming (0..1), how hard it was just struck (0..1), and how much it still drips (1 as it comes out, 0 dry).</summary>
        public float Swim, Struck, Drip;
        /// <summary>Whether a wound on it bleeds, whether one is bleeding now, and whether it has just come into the water off the bank.</summary>
        public bool Bleeds, Bleeding, Entered;
    }

    /// <summary>Everyone in the water or still dripping from it, this frame.</summary>
    public readonly List<Wet> InWater = new();

    /// <summary>Those struck down in the water since last frame, where they stood.</summary>
    public readonly List<Wet> DiedInWater = new();

    private struct Water
    {
        public float Deep, Top, Wade, Swim, Dry;
        public bool Been;
    }

    private Water[] _waterById = new Water[256];
    private long _lastWetDeath = -1;
    private int _wading, _swimming, _mostWading, _mostSwimming;

    /// <summary>For the scripted <c>print</c>.</summary>
    public string DescribeWater() => $"wading={_wading} swimming={_swimming} most_wading={_mostWading} most_swimming={_mostSwimming}";

    /// <summary>Forgets last frame's units in the water.</summary>
    private void ClearWater()
    {
        InWater.Clear();
        (_mostWading, _mostSwimming) = (Math.Max(_mostWading, _wading), Math.Max(_mostSwimming, _swimming));
        (_wading, _swimming) = (0, 0);
        DiedInWater.Clear();
        if (_sim.Tick <= _lastWetDeath) _lastWetDeath = -1; // a replay rewound
        long newest = _lastWetDeath;
        foreach (var d in _sim.Combat.Deaths)
        {
            if (d.Tick <= _lastWetDeath) continue;
            newest = Math.Max(newest, d.Tick);
            if (d.Id >= _waterById.Length || _waterById[d.Id] is not { Been: true, Deep: > WadeDeep } w || d.Tick < _sim.Tick - 5
                || !_fog.Sees(d.X.FloorToInt(), d.Z.FloorToInt())) continue;
            var def = _sim.Content.Units[d.Def];
            float bs = ChunkMesher.BlockSize, tall = _detail.HeightOf(_modelByOwnerDef[d.Owner & 7][d.Def]);
            DiedInWater.Add(new Wet
            {
                Id = d.Id, At = new Vector3(d.X.ToFloat() * bs, w.Top * bs, d.Z.ToFloat() * bs), Depth = w.Deep * bs, Surface = w.Top * bs,
                Height = tall, Wide = WideOf(def, tall), Swim = w.Swim, Bleeds = def.Bleeds,
            });
        }
        _lastWetDeath = newest;
    }

    /// <summary>How far it is from the middle of one <paramref name="tall"/> metres high to its sides, at the water.</summary>
    private static float WideOf(UnitDef def, float tall) =>
        (Mounted(def.Model) || def.Machine || def.Role == UnitRole.Hauler ? 0.3f : 0.15f) * Math.Clamp(tall / 0.97f, 0.5f, 3f);

    /// <summary>
    /// How far the water runs from <paramref name="at"/> (metres) before there is a bank, <paramref name="most"/> metres at
    /// the most.
    /// </summary>
    public float WaterRoom(Vector3 at, float most)
    {
        var w = _sim.World;
        float bs = ChunkMesher.BlockSize;
        int level = (int)MathF.Floor(at.Y / bs);
        for (float far = 0.5f * bs; far < most; far += 0.5f * bs)
            for (int k = 0; k < 8; k++)
            {
                float a = k * MathF.PI / 4f;
                int x = (int)MathF.Floor((at.X + MathF.Cos(a) * far) / bs), z = (int)MathF.Floor((at.Z + MathF.Sin(a) * far) / bs);
                if (w.InBounds(x, level, z) && w.Get(x, level, z) != BlockType.Water) return far;
            }
        return most;
    }

    /// <summary>
    /// How high (blocks) the water stands where unit <paramref name="i"/> is drawn, NaN where there is none: in its own
    /// column, or, on a bank that slopes down into it, in the next.
    /// </summary>
    private float WaterOver(int i, float x, float y, float z)
    {
        var w = _sim.World;
        var u = _sim.Units;
        int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z), level = u.Y[i];
        bool In(int a, int b, int c) => w.InBounds(a, b, c) && w.Get(a, b, c) == BlockType.Water;
        if (In(cx, level, cz)) return level + 1 - LowPolyMesher.WaterDrop;
        if (u.PrevY[i] != level && In(cx, u.PrevY[i], cz)) return u.PrevY[i] + 1 - LowPolyMesher.WaterDrop;
        // The ground dips under it by the shore (see ChunkRenderer.GroundDrop): the water has come up over it.
        if (y > level - LowPolyMesher.WaterDrop - 0.02f) return float.NaN;
        int nx = x - cx < 0.5f ? cx - 1 : cx + 1, nz = z - cz < 0.5f ? cz - 1 : cz + 1;
        return In(nx, level - 1, cz) || In(cx, level - 1, nz) || In(nx, level - 1, nz) ? level - LowPolyMesher.WaterDrop : float.NaN;
    }

    /// <summary>Works out how unit <paramref name="i"/>, drawn with its feet at x, y, z (blocks), is in the water.</summary>
    private void StepWater(int i, int id, float x, float y, float z, float delta, bool elsewhere)
    {
        if (id >= _waterById.Length) Array.Resize(ref _waterById, Math.Max(id + 1, _waterById.Length * 2));
        ref var w = ref _waterById[id];
        var u = _sim.Units;
        var def = _sim.Content.Units[u.Def[i]];
        float top = !Wading || u.Aboard[i] != 0 || def.IsBoat || def.Flies ? float.NaN : WaterOver(i, x, y, z);
        float deep = float.IsNaN(top) ? 0f : Math.Max(0f, top - y);
        if (deep <= 0f && !w.Been) return;
        bool fresh = !w.Been;
        w.Been = true;
        if (deep > 0f) w.Top = top;
        // Stepping in and out goes over a few frames: the water meets it where it is drawn, not where its column says.
        w.Deep = deep > 0f ? Mathf.Lerp(deep, w.Deep, MathF.Exp(-delta * 16f)) : Mathf.MoveToward(w.Deep, 0f, delta * 5f);
        w.Dry = deep > 0f ? 0f : w.Dry + delta;
        float dx = u.X[i].ToFloat() - u.PrevX[i].ToFloat(), dz = u.Z[i].ToFloat() - u.PrevZ[i].ToFloat();
        float pace = MathF.Sqrt(dx * dx + dz * dz) * Simulation.TicksPerSecond;
        string model = _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)];
        bool going = pace > 0.6f, busy = elsewhere || u.Subdued[i] || u.Asleep[i] != 0;
        // One that lives in water swims where it is going, unless it carries something or has a foe in reach; it stands
        // up in it to fight, and where it gets too shallow to float.
        bool swims = going && !busy && deep > (w.Swim > 0f ? 0.7f * SwimDeep : SwimDeep) && u.CarryAmount[i] == 0 && FightOf(id) < 0.35f
            && (def.Amphibious || OnATail(model)) && _detail.Swims(model);
        w.Swim = Mathf.MoveToward(w.Swim, swims ? 1f : 0f, delta * (swims ? 2.6f : 3.6f));
        // Lying in wait in it (the Reptilians, a bog horror) it is sunk to its eyes, and holds nothing up.
        bool sunk = id < _sinkById.Length && _sinkById[id] > 0.1f;
        w.Wade = Mathf.MoveToward(w.Wade, deep > WadeDeep && !busy && !sunk ? 1f : 0f, delta * 3.2f);
        if (w.Wade > 0.5f && w.Swim < 0.5f) _wading++;
        if (w.Swim >= 0.5f) _swimming++;
        if (w.Deep <= 0.01f && w.Dry > DripSeconds)
        {
            w = default;
            return;
        }
        float bs = ChunkMesher.BlockSize, tall = _detail.HeightOf(model);
        bool entered = fresh && pace > 0.6f && float.IsNaN(WaterOver(i, x - dx / pace * Simulation.TicksPerSecond * 0.9f, y, z - dz / pace * Simulation.TicksPerSecond * 0.9f));
        InWater.Add(new Wet
        {
            Id = id,
            Entered = entered,
            At = new Vector3(x, y, z) * bs,
            Depth = w.Deep * bs,
            Surface = w.Top * bs,
            Way = pace > 1e-3f ? new Vector2(dx, dz).Normalized() : Vector2.Zero,
            Speed = pace * bs,
            Height = tall,
            Wide = WideOf(def, tall),
            Swim = Mathf.SmoothStep(0f, 1f, w.Swim),
            Struck = _flinches.TryGetValue(id, out var hit) ? hit.F : 0f,
            Drip = w.Dry > 0f ? Math.Max(0f, 1f - w.Dry / DripSeconds) : 0f,
            Bleeds = def.Bleeds,
            Bleeding = u.Bleeding[i] != 0,
        });
    }

    private float FightOf(int id) => id < _fightById.Length ? _fightById[id] : 0f;

    /// <summary>What the body of one in the water does (<paramref name="mo"/>).</summary>
    private void WaterMotion(int id, ref DetailedUnits.Motion mo)
    {
        (mo.Water, mo.Wade, mo.Swim, mo.Sunk) = (0f, 0f, 0f, 0f);
        if (id >= _waterById.Length || !_waterById[id].Been) return;
        ref readonly var w = ref _waterById[id];
        (mo.Water, mo.Wade, mo.Swim) = (w.Deep * ChunkMesher.BlockSize, Mathf.SmoothStep(0f, 1f, w.Wade), Mathf.SmoothStep(0f, 1f, w.Swim));
        mo.Sunk = _sinkById[id] * ChunkMesher.BlockSize;
    }
}
