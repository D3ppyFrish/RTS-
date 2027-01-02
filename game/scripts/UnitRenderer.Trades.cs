using System;
using Godot;
using Rts.Game.Detail;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;
using Strike = Rts.Game.Detail.Strike;

namespace Rts.Game;

/// <summary>
/// Which trade a worker is at, and so which tool it takes up and how it moves (DetailedUnits.Trades.cs): by its job, and by
/// what it works at. Read from the match, never written to it.
/// </summary>
public partial class UnitRenderer
{
    /// <summary>
    /// A trade: how it moves at it, with which tool, and how: throwing what it digs on ahead (<paramref name="Heap"/>), down
    /// on one knee (<paramref name="Low"/>), with an eye over its shoulder (<paramref name="Sly"/>).
    /// </summary>
    public readonly record struct Trade(Strike Style, DetailedUnits.Tool Tool = DetailedUnits.Tool.None, bool Heap = false, bool Low = false, bool Sly = false);

    /// <summary>How long (seconds) a farmer keeps at the hoe, the seed or the scythe before it goes on to the next of them.</summary>
    private const int FieldSeconds = 24;

    /// <summary>
    /// The trade of unit <paramref name="i"/> by the job it has, at work on it or on its way there; <see cref="Strike.Jab"/>
    /// and no tool for a job that is none.
    /// </summary>
    public static Trade TradeOf(Simulation sim, int i)
    {
        var u = sim.Units;
        var job = u.Job[i];
        if (!DetailedUnits.Trades) return new(WorkOf(job));
        switch (job)
        {
            case UnitJob.Fell:
                return new(Strike.Chop, DetailedUnits.Tool.Axe);
            case UnitJob.Gather or UnitJob.Dig:
                return At(u.JobBlock[i]);
            case UnitJob.Tunnel:
            {
                var (x, y, z) = TunnelFace(sim, i);
                var block = sim.World.Get(x, y, z);
                return block == BlockType.Air || CombatRenderer.MatterOf(block) != CombatRenderer.Matter.Earth ? new(Strike.Pick, DetailedUnits.Tool.Pick) : new(Strike.Dig, DetailedUnits.Tool.Spade);
            }
            case UnitJob.Farm:
                // What its row of the field needs (FieldRenderer.cs); with no fields, one thing after the other.
                if (FieldRenderer.WorkOf(u.Id[i]) is { } row) return row.Trade;
                return ((u.Id[i] * 7 + sim.Tick / (FieldSeconds * Simulation.TicksPerSecond)) % 3) switch
                {
                    0 => new(Strike.Hoe, DetailedUnits.Tool.Hoe),
                    1 => new(Strike.Sow, DetailedUnits.Tool.Hands),
                    _ => new(Strike.Mow, DetailedUnits.Tool.Scythe),
                };
            case UnitJob.Build or UnitJob.Repair or UnitJob.Ladder:
                return new(Strike.Hammer, DetailedUnits.Tool.Hammer);
            case UnitJob.Mend:
                return new(Strike.Hammer, DetailedUnits.Tool.Hammer, Low: true);
            case UnitJob.Ramp or UnitJob.Dam:
                return new(Strike.Dig, DetailedUnits.Tool.Spade, Heap: true);
            case UnitJob.Salvage or UnitJob.CutRoad:
                return new(Strike.Pry, DetailedUnits.Tool.Crowbar);
            case UnitJob.Sabotage:
                return new(Strike.Pry, DetailedUnits.Tool.Crowbar, Sly: true);
            case UnitJob.Clean:
                return new(Strike.Scrub, DetailedUnits.Tool.Brush);
            case UnitJob.Prospect:
                return new(Strike.Sound, DetailedUnits.Tool.Hammer);
            case UnitJob.Fish:
                return new(Strike.Fish);
            case UnitJob.Quarry:
                // A hunter has its bow with it wherever it goes, and up once it is after something (UnitRenderer.Hunters.cs).
                if (Hunting && sim.Economy.Hunts(i, out _)) return new(sim.Economy.Stalks(i, out _, out _, out _) ? Strike.Hunt : Strike.Jab, DetailedUnits.Tool.Bow);
                // Out at its post, what it does there now (FieldRenderer.Posts.cs).
                if (FieldRenderer.WorkOf(u.Id[i]) is { } post) return post.Trade;
                return sim.Buildings.Get(u.JobTarget[i])?.Def is { } def ? PostTrade(def) : default;
            case UnitJob.Haul:
                // Only while it has nothing to fetch and the work goes on: at the bench, by the fire, before the shrine.
                // Someone of the town may be at it already (TownLife.Crafts.cs).
                if (!Tends(sim, i, out var b) || TownLife.IsManned(b.Id)) return new(Strike.Jab);
                return b.Def.Kind switch
                {
                    BuildingKind.Smelter => new(Strike.Dig, DetailedUnits.Tool.Spade, Heap: true),
                    BuildingKind.Shrine => new(Strike.Pray, DetailedUnits.Tool.Hands),
                    BuildingKind.Workshop when b.Def.Takes == Good.Wood => new(Strike.Saw, DetailedUnits.Tool.Saw),
                    BuildingKind.Workshop => new(Strike.Chisel, DetailedUnits.Tool.Mallet),
                    _ => new(Strike.Jab),
                };
            default:
                return new(Strike.Jab);
        }

        static Trade At(BlockType block) => CombatRenderer.MatterOf(block) switch
        {
            CombatRenderer.Matter.Wood => new(Strike.Chop, DetailedUnits.Tool.Axe),
            CombatRenderer.Matter.Plant when !BlockInfo.IsLeaves(block) => new(Strike.Pluck, DetailedUnits.Tool.Hands),
            CombatRenderer.Matter.Plant => new(Strike.Chop, DetailedUnits.Tool.Axe),
            CombatRenderer.Matter.Earth => new(Strike.Dig, DetailedUnits.Tool.Spade),
            _ => new(Strike.Pick, DetailedUnits.Tool.Pick),
        };
    }

    /// <summary>The trade of those who work at a building they bring goods in from: a quarry, a mine, a fishing hut or a forester's lodge (none for the hunters of a lodge, who are out after game: UnitRenderer.Hunters.cs).</summary>
    public static Trade PostTrade(BuildingDef def) => def.Hunts > 0 ? new(Strike.Jab)
        : def.Plants > 0 ? new(Strike.Plant, DetailedUnits.Tool.Trowel)
        : def.Shore ? new(Strike.Fish, DetailedUnits.Tool.Rod)
        : new(Strike.Pick, DetailedUnits.Tool.Pick);

    /// <summary>The block a tunneller has before it: of the two its way goes through next, the one still there.</summary>
    private static (int X, int Y, int Z) TunnelFace(Simulation sim, int i)
    {
        var u = sim.Units;
        int x = u.X[i].FloorToInt(), y = u.Y[i], z = u.Z[i].FloorToInt(), dx = u.JobX[i] - x, dz = u.JobZ[i] - z;
        if (Math.Abs(dx) >= Math.Abs(dz)) x += Math.Sign(dx);
        else z += Math.Sign(dz);
        return (x, sim.World.Get(x, y + 1, z) != BlockType.Air ? y + 1 : y, z);
    }

    /// <summary>Whether unit <paramref name="i"/> is at its work now, there being some: at it, or waiting by a workshop that works.</summary>
    public static bool AtTrade(Simulation sim, int i) =>
        sim.Units.Phase[i] == JobPhase.Working || DetailedUnits.Trades && sim.Units.Phase[i] == JobPhase.Wait && Tends(sim, i, out _);

    /// <summary>Whether unit <paramref name="i"/>, a workshop's, a smelter's or a shrine's, waits beside it while it is at work.</summary>
    private static bool Tends(Simulation sim, int i, out Building b)
    {
        var u = sim.Units;
        b = null!;
        if (u.Job[i] != UnitJob.Haul || u.Phase[i] != JobPhase.Wait || u.CarryAmount[i] > 0 || sim.Buildings.Get(u.JobTarget[i]) is not { SmeltTicks: > 0 } at) return false;
        b = at;
        float x = u.X[i].ToFloat(), z = u.Z[i].ToFloat();
        return x > b.X - 2f && z > b.Z - 2f && x < b.X + b.Shape.SizeX + 2f && z < b.Z + b.Shape.SizeZ + 2f;
    }

    /// <summary>The newest of your units at work at <paramref name="what"/>, a job (UnitJob) or a trade (<see cref="Strike"/>) by name, and how many are, for scripted input.</summary>
    public static (int Last, int Count) AtWorkOn(Simulation sim, string what, int owner)
    {
        int last = -1, count = 0;
        for (int i = 0; i < sim.Units.Count; i++)
        {
            if (sim.Units.Owner[i] != owner || sim.Units.Job[i] == UnitJob.None || !AtTrade(sim, i)
                || !what.Equals(sim.Units.Job[i].ToString(), StringComparison.OrdinalIgnoreCase) && !what.Equals(TradeOf(sim, i).Style.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            last = i;
            count++;
        }
        return (last, count);
    }

    /// <summary>--lab-trade=SECONDS: how long the lab's workers keep at a trade before they go on to the next (--lab=trades:MODELS).</summary>
    public static float LabTradeSeconds = 9f;

    /// <summary>--lab-first-trade=N: which trade the first in the lab's row begins with.</summary>
    public static int LabFirstTrade;

    /// <summary>The trades the lab goes through, in its order.</summary>
    private static readonly Trade[] LabTrades =
    {
        new(Strike.Chop, DetailedUnits.Tool.Axe), new(Strike.Pick, DetailedUnits.Tool.Pick), new(Strike.Dig, DetailedUnits.Tool.Spade), new(Strike.Dig, DetailedUnits.Tool.Spade, Heap: true),
        new(Strike.Hoe, DetailedUnits.Tool.Hoe), new(Strike.Sow, DetailedUnits.Tool.Hands), new(Strike.Mow, DetailedUnits.Tool.Scythe), new(Strike.Pluck, DetailedUnits.Tool.Hands),
        new(Strike.Hammer, DetailedUnits.Tool.Hammer), new(Strike.Hammer, DetailedUnits.Tool.Hammer, Low: true), new(Strike.Pry, DetailedUnits.Tool.Crowbar), new(Strike.Scrub, DetailedUnits.Tool.Brush),
        new(Strike.Sound, DetailedUnits.Tool.Hammer), new(Strike.Plant, DetailedUnits.Tool.Trowel), new(Strike.Fish, DetailedUnits.Tool.Rod), new(Strike.Saw, DetailedUnits.Tool.Saw),
        new(Strike.Chisel, DetailedUnits.Tool.Mallet), new(Strike.Pray, DetailedUnits.Tool.Hands),
    };

    /// <summary>The motion of the <paramref name="k"/>th in the lab's row at time <paramref name="t"/>: every trade in turn, a few steps between one and the next, the next in the row a trade on.</summary>
    private static DetailedUnits.Motion LabTrade(int k, float t)
    {
        const float walk = 1.8f;
        float each = LabTradeSeconds, u = Mathf.PosMod(t, each);
        var trade = LabTrades[((int)(t / each) + k + LabFirstTrade) % LabTrades.Length];
        var mo = new DetailedUnits.Motion { Since = 100f, Finisher = -1, Trade = trade.Tool, Heap = trade.Heap, Low = trade.Low, Sly = trade.Sly, Matter = ChunkMesher.ColorOf(BlockType.Soil) };
        float to = each - walk;
        mo.Stride = Mathf.SmoothStep(to, to + 0.2f, u) * (1f - Mathf.SmoothStep(each - 0.2f, each, u));
        mo.Speed = LabSpeed * 0.7f * mo.Stride;
        if (u >= to) return mo;
        float beat = WorkBeat(trade.Style);
        (mo.Style, mo.Period, mo.Blow, mo.Since) = (trade.Style, beat, (int)(t / beat), Mathf.PosMod(t, beat));
        mo.Until = beat - mo.Since;
        mo.Fight = Mathf.SmoothStep(0f, 0.3f, u) * (1f - Mathf.SmoothStep(to - 0.25f, to, u));
        if (trade.Style is Strike.Chop) mo.WorkY = 0.3f;
        if (trade.Style is Strike.Pick or Strike.Pluck) mo.WorkY = 0.22f;
        return mo;
    }

    /// <summary>Whether a stroke of <paramref name="work"/> throws anything up as it lands (see <see cref="Strokes"/>).</summary>
    private static bool Throws(Strike work) => work is Strike.Hammer or Strike.Chop or Strike.Hoe or Strike.Pick or Strike.Dig or Strike.Mow or Strike.Sow or Strike.Pluck or Strike.Pry
        or Strike.Saw or Strike.Chisel or Strike.Sound or Strike.Plant;

    /// <summary>
    /// Which stroke of its <paramref name="work"/> unit i is on at match time <paramref name="ticks"/>, the seconds since it
    /// began and those it takes: a steady beat (see <see cref="StrokeAt"/>), but for those whose round of work the rules
    /// count out. A fisher at its hut lands its fish with the last of four, as the round brings in its food; a forester
    /// has its sapling in the ground just as the rules plant it there.
    /// </summary>
    public static (int Stroke, float Since, float Period) BeatOf(Simulation sim, int i, Strike work, double ticks)
    {
        const int waits = 4;
        var u = sim.Units;
        float beat = WorkBeat(work);
        if (DetailedUnits.Trades && u.Job[i] == UnitJob.Quarry && work is Strike.Fish or Strike.Plant && sim.Economy.Round(i, out int done, out int needed))
        {
            double at = Math.Clamp(done + ticks - sim.Tick, 0.0, needed - 0.01);
            int round = (int)((sim.Tick - done) / Simulation.TicksPerSecond);
            if (work == Strike.Plant) return (round, Math.Max(0f, beat - (float)((needed - at) / Simulation.TicksPerSecond)), beat);
            double through = at / needed * waits;
            beat = (float)needed / waits / Simulation.TicksPerSecond;
            return (round * waits + (int)through, (float)(through - Math.Floor(through)) * beat, beat);
        }
        var (stroke, since) = StrokeAt(work, u.Id[i], ticks);
        return (stroke, since, beat);
    }

    /// <summary>Whether a stroke of unit i's <paramref name="work"/> lands in the tick up to <paramref name="tick"/>, to be heard; none of someone still walking to its row or its post.</summary>
    public static bool StrokeLands(Simulation sim, int i, Strike work, long tick)
    {
        if (FieldRenderer.WorkOf(sim.Units.Id[i]) is { AtIt: false }) return false;
        if (DetailedUnits.Trades && work == Strike.Plant && sim.Economy.Round(i, out int done, out int needed))
            return needed - done == (int)(WorkBeat(work) * 0.5f * Simulation.TicksPerSecond); // patted down as it goes in
        int stroke = BeatOf(sim, i, work, tick).Stroke;
        return stroke != BeatOf(sim, i, work, tick - 1).Stroke && (!DetailedUnits.Trades || DetailedUnits.Lands(work, stroke));
    }

    private readonly System.Collections.Generic.Dictionary<string, bool> _handy = new();

    /// <summary>Whether <paramref name="model"/> has the hands for a trade's tools (see <see cref="DetailedUnits.HasTrades"/>).</summary>
    public bool Handy(string model)
    {
        if (!_handy.TryGetValue(model, out bool has)) _handy[model] = has = _detail.HasTrades(model);
        return has;
    }

    /// <summary>Gives unit i, drawn close up standing at (x, y, z) (blocks), the tool and the marks of its <paramref name="trade"/>.</summary>
    private void Ply(int i, in Trade trade, bool working, float x, float y, float z, ref DetailedUnits.Motion mo)
    {
        const float bs = ChunkMesher.BlockSize;
        var u = _sim.Units;
        (mo.Trade, mo.Heap, mo.Low, mo.Sly) = (trade.Tool, trade.Heap, trade.Low, trade.Sly);
        if (!working) return;
        (mo.WorkY, mo.WorkAt) = (0f, Vector3.Zero);
        mo.Matter = ChunkMesher.ColorOf(BlockType.Soil);
        switch (u.Job[i])
        {
            case UnitJob.Gather or UnitJob.Fell or UnitJob.Dig or UnitJob.Tunnel:
            {
                var (jx, jy, jz) = u.Job[i] == UnitJob.Tunnel ? TunnelFace(_sim, i) : (u.JobX[i], u.JobY[i], u.JobZ[i]);
                var block = _sim.World.Get(jx, jy, jz);
                float over = jy - y;
                // At a trunk, waist high on it; at a block, at the middle of its face, or down on the top of one under it.
                mo.WorkY = trade.Style switch
                {
                    Strike.Chop when BlockInfo.IsTrunk(block) => Math.Clamp((over + 0.62f) * bs, 0.10f, 0.62f),
                    Strike.Pluck => Math.Clamp((over + 0.55f) * bs, 0.12f, 0.75f),
                    Strike.Dig => over > -0.4f ? Math.Clamp((over + 0.35f) * bs, 0f, 0.55f) : 0f,
                    _ => over > -0.4f ? Math.Clamp((over + 0.45f) * bs, 0.04f, 0.8f) : 0f,
                };
                if (trade.Style == Strike.Dig && block is not (BlockType.Air or BlockType.Grass or BlockType.Gloom)) mo.Matter = ChunkMesher.ColorOf(block);
                break;
            }
            case UnitJob.Quarry when trade.Style == Strike.Pick:
                mo.WorkY = 0.12f;
                break;
            case UnitJob.Quarry when trade.Style == Strike.Fish:
                if (WaterBy(i) is { } water) mo.WorkAt = new Vector3(water.X, water.Y, water.Z) * bs;
                break;
            case UnitJob.Quarry when trade.Style == Strike.Plant:
                if (FieldRenderer.PlantsAt(u.Id[i]) is { } spot) mo.WorkAt = new Vector3(spot.X, y, spot.Z) * bs;
                break;
            case UnitJob.Haul when trade.Style == Strike.Dig:
                mo.Matter = ChunkMesher.ColorOf(BlockType.Coal);
                break;
        }
    }

    /// <summary>Gives a craftsman of the town (<see cref="Extra.Works"/>) the beat of its work, as a unit keeps it.</summary>
    private void KeepBeat(int id, ref DetailedUnits.Motion mo, float alpha)
    {
        (mo.Blow, mo.Since) = StrokeAt(mo.Style, id, _sim.Tick - 1 + (double)alpha);
        mo.Period = WorkBeat(mo.Style);
        mo.Until = mo.Period - mo.Since;
    }

    private readonly System.Collections.Generic.Dictionary<int, int> _struckAtBench = new();

    /// <summary>Notes a craftsman's stroke that landed this frame (see <see cref="Strokes"/>).</summary>
    private void StruckBench(int id, in DetailedUnits.Motion mo, Vector3 at, float yaw, float alpha)
    {
        if (!Throws(mo.Style) || mo.Since < StrokeLag || _struckAtBench.TryGetValue(id, out int last) && last == mo.Blow) return;
        if (_struckAtBench.Count > 256) _struckAtBench.Clear();
        _struckAtBench[id] = mo.Blow;
        if (mo.Since > 0.25f || !DetailedUnits.Lands(mo.Style, mo.Blow)) return;
        bool tipped = _detail.WeaponTip(id, out var tip);
        Strokes.Add(new WorkStroke(id, mo.Style, at, yaw, tip, tipped, _sim.Tick - 1 + (double)alpha));
    }

    private (int X, int Z, Vector3? At)[] _waterBesideById = Array.Empty<(int, int, Vector3?)>();

    /// <summary>The middle of the open water nearest to unit i (blocks, on its surface), within a rod's cast of it; null for none.</summary>
    private Vector3? WaterBy(int i)
    {
        const int cast = 5;
        var u = _sim.Units;
        int id = u.Id[i];
        var off = FieldRenderer.ShiftOf(id);
        int ux = Mathf.FloorToInt(u.X[i].ToFloat() + off.X), uz = Mathf.FloorToInt(u.Z[i].ToFloat() + off.Z), uy = Mathf.RoundToInt(u.Y[i] + off.Y);
        if (id >= _waterBesideById.Length) Array.Resize(ref _waterBesideById, Math.Max(id + 1, _waterBesideById.Length * 2));
        ref var known = ref _waterBesideById[id];
        if (known.X == ux && known.Z == uz && known.At != null) return known.At;
        float best = float.MaxValue;
        Vector3? found = null;
        for (int dz = -cast; dz <= cast; dz++)
            for (int dx = -cast; dx <= cast; dx++)
            {
                // Nearest to two or three blocks off, not under its feet, and out from the shore rather than along it.
                float far = MathF.Abs(MathF.Sqrt(dx * dx + dz * dz) - 2.5f);
                if (far >= best || !_sim.World.InBounds(ux + dx, 0, uz + dz)) continue;
                for (int y = uy; y >= Math.Max(0, uy - 4); y--)
                {
                    var b = _sim.World.Get(ux + dx, y, uz + dz);
                    if (b == BlockType.Air) continue;
                    if (b != BlockType.Water) break;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = ux + dx + (k switch { 0 => 1, 1 => -1, _ => 0 }), nz = uz + dz + (k switch { 2 => 1, 3 => -1, _ => 0 });
                        if (_sim.World.InBounds(nx, 0, nz) && _sim.World.Get(nx, y, nz) != BlockType.Water) far += 0.7f;
                    }
                    if (far < best) (best, found) = (far, new Vector3(ux + dx + 0.5f, y + 0.85f, uz + dz + 0.5f));
                    break;
                }
            }
        known = (ux, uz, found);
        return found;
    }

    /// <summary>Which way unit i at (x, z) faces at a trade the old motions had none for; null where <see cref="WorkFacing"/> knows.</summary>
    private (float X, float Z)? TradeFacing(int i, float x, float z)
    {
        var u = _sim.Units;
        switch (u.Job[i])
        {
            case UnitJob.Tunnel:
            {
                var (tx, _, tz) = TunnelFace(_sim, i);
                return (tx + 0.5f - x, tz + 0.5f - z);
            }
            case UnitJob.Dig or UnitJob.Clean:
                return (u.JobX[i] + 0.5f - x, u.JobZ[i] + 0.5f - z);
            case UnitJob.CutRoad:
                return (u.JobTarget[i] / _sim.World.SizeZ + 0.5f - x, u.JobTarget[i] % _sim.World.SizeZ + 0.5f - z);
            case UnitJob.Ladder when _sim.Economy.LadderById(u.JobTarget[i]) is { } ladder:
                return (ladder.X + 0.5f - x, ladder.Z + 0.5f - z);
            case UnitJob.Ramp when _sim.Economy.RampById(u.JobTarget[i]) is { } ramp && ramp.Next(_sim.World, out int rx, out _, out int rz):
                return (rx + 0.5f - x, rz + 0.5f - z);
            case UnitJob.Dam when _sim.Economy.DamById(u.JobTarget[i]) is { } dam && dam.Next(_sim.World, out int mx, out _, out int mz, out _):
                return (mx + 0.5f - x, mz + 0.5f - z);
            case UnitJob.Quarry or UnitJob.Haul or UnitJob.Sabotage when _sim.Buildings.Get(u.JobTarget[i]) is { } b:
            {
                if (b.Def.Shore && WaterBy(i) is { } water) return (water.X - x, water.Z - z);
                var to = (X: b.X + b.Shape.SizeX * 0.5f - x, Z: b.Z + b.Shape.SizeZ * 0.5f - z);
                // A forester plants away from its lodge, and a bench stands clear of the workshop's wall.
                return b.Def.Plants > 0 || b.Def.Kind == BuildingKind.Workshop ? (-to.X, -to.Z) : to;
            }
        }
        return null;
    }
}
