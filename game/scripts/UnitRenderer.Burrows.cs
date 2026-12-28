using System;
using System.Collections.Generic;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The burrowers (the rockmaws) as units drawn: digging themselves in, going along under the turf with the rocks on their
/// backs out of it, and coming up. What each is at comes from the core (<c>MonsterSystem.Burrows.cs</c>); the body does the
/// rest (<c>Detail/DetailedUnits.Maws.cs</c>), and the earth it throws up is <see cref="BurrowRenderer"/>'s. Seen too far off
/// for its pieces, the plain model sinks into the ground and rises out of it as before.
/// </summary>
public partial class UnitRenderer
{
    // When (the core's tick) each burrower last came up, and how.
    private readonly Dictionary<int, (double Tick, DetailedUnits.Emerge How)> _rose = new();

    /// <summary>The rockmaws drawn this frame with their bodies in the ground.</summary>
    public List<DetailedUnits.Burrowing> Grubs => _detail.Grubs;
    /// <summary>Where one has come down hard this frame, and how hard.</summary>
    public List<(Vector3 At, float Power)> GrubSlams => _detail.Slams;

    public string DescribeMaws() => _detail.DescribeMaws();

    /// <summary>Whether unit i, standing at <paramref name="at"/>, goes in and out of the ground with a body of its own.</summary>
    private bool DigsItself(int i, Vector3 at, Vector3 eye, bool detailed) =>
        detailed && _sim.Content.Units[_sim.Units.Def[i]].Lair?.Burrow != null && _modelByOwnerDef[LookOwner(i) & 7][LookDef(i)] is var model
        && _detail.IsMaw(model) && _detail.Covers(model, at.DistanceSquaredTo(eye));

    /// <summary>Unit i under the ground: its back cutting the turf over it, if it is near enough to be drawn in its pieces.</summary>
    private void DrawUnder(int i, float alpha, Vector3 eye, bool detailed)
    {
        var u = _sim.Units;
        const float bs = ChunkMesher.BlockSize;
        float x = Mathf.Lerp(u.PrevX[i].ToFloat(), u.X[i].ToFloat(), alpha), z = Mathf.Lerp(u.PrevZ[i].ToFloat(), u.Z[i].ToFloat(), alpha);
        var at = new Vector3(x, BurrowRenderer.Turf(_sim, x, z), z) * bs;
        if (!DigsItself(i, at, eye, detailed) || !InView(at)) return;
        int id = u.Id[i], owner = LookOwner(i);
        float dx = u.X[i].ToFloat() - u.PrevX[i].ToFloat(), dz = u.Z[i].ToFloat() - u.PrevZ[i].ToFloat();
        float yaw = Mathf.Atan2(u.FaceX[i].ToFloat(), u.FaceZ[i].ToFloat());
        var mo = new DetailedUnits.Motion { Finisher = -1, Since = 100f, Under = true, Stride = 1f, Speed = Mathf.Sqrt(dx * dx + dz * dz) * Simulation.TicksPerSecond * bs };
        _detail.Add(_modelByOwnerDef[owner & 7][LookDef(i)], at, at.DistanceSquaredTo(eye), yaw, TeamColors[owner & 7], in mo, _time, id);
        if (id < _yawById.Length) _yawById[id] = yaw;
    }

    /// <summary>What a burrower that is not under the ground is at with it.</summary>
    private void BurrowMotion(int i, int id, float alpha, UnitDef def, ref DetailedUnits.Motion mo)
    {
        (mo.Dig, mo.DigFor, mo.Under, mo.Dazed, mo.Rose, mo.Up) = (0f, 0f, false, false, DetailedUnits.Emerge.None, 0f);
        if (def.Lair?.Burrow is not { } burrow) return;
        double now = _sim.Tick - 1 + (double)alpha;
        if (_sim.Monsters.DelveOf(id) is { Under: false } digging)
        {
            mo.DigFor = Math.Max(1, burrow.DigTicks) / (float)Simulation.TicksPerSecond;
            mo.Dig = Math.Clamp((float)(now + 1 - digging.Since) / Math.Max(1, burrow.DigTicks), 0.001f, 1f);
            return;
        }
        if (id < _burrowedById.Length && _burrowedById[id])
        {
            // It has just come up: how, the core says for one that burst up or was driven; one at its own pit crept out.
            _burrowedById[id] = false;
            _rose[id] = (now, DetailedUnits.Emerge.Crept);
            int x = _sim.Units.X[i].FloorToInt(), z = _sim.Units.Z[i].FloorToInt(), nearest = 4;
            foreach (var (ux, _, uz, tick, burst) in _sim.Monsters.Ups)
                if (now - tick < Simulation.TicksPerSecond && Math.Max(Math.Abs(x - ux), Math.Abs(z - uz)) is var off && off < nearest)
                    (nearest, _rose[id]) = (off, (tick, burst ? DetailedUnits.Emerge.Burst : DetailedUnits.Emerge.Driven));
        }
        if (_rose.TryGetValue(id, out var rose))
        {
            mo.Up = Math.Max(0f, (float)(now - rose.Tick) / Simulation.TicksPerSecond);
            if (mo.Up < 2f) mo.Rose = rose.How;
            else _rose.Remove(id);
        }
        mo.Dazed = _sim.Units.Stunned[i] > 0;
    }

    /// <summary>For the lab (--lab=burrow): digging in, under, bursting up; then the same driven up instead and left reeling.</summary>
    private static int LabBurrow(float t, int k, ref DetailedUnits.Motion mo)
    {
        const float Dig = 1f, For = 4f, Up = 6.6f, All = 12f;
        float u = Mathf.PosMod(t, All);
        int round = (int)MathF.Floor(t / All);
        bool driven = ((round + k) & 1) == 1;
        if (u >= Dig && u < Dig + For) (mo.Dig, mo.DigFor) = (Math.Max(0.001f, (u - Dig) / For), For);
        else if (u >= Dig + For && u < Up) (mo.Under, mo.Stride, mo.Speed) = (true, 1f, 1.5f);
        else if (u >= Up)
        {
            (mo.Rose, mo.Up) = (driven ? DetailedUnits.Emerge.Driven : DetailedUnits.Emerge.Burst, u - Up);
            mo.Dazed = driven && u < All - 1.5f;
            if (!driven) mo.Flourish = Flourishing(u - Up - 1.3f);
        }
        return round;
    }
}
