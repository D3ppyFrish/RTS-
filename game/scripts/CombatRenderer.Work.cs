using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// What work throws up: every stroke of a worker drawn close up (see <see cref="UnitRenderer.Strokes"/>) knocks
/// something off what it lands on, in that thing's own colours. An axe in a trunk sends pale splinters and bark
/// flying and shakes leaves down out of the crown; a pick on rock strikes a spark and chips of the stone or the
/// ore, with its dust; a spade or a hoe turns up clods; a bush gives up its leaves; a hammer at a building site
/// knocks out dust and a splinter or two. What flies comes off the side of the block the tool came down by,
/// back towards the worker, and lies at its feet a while. And a building finished stands for a moment in the
/// dust of the last of the work. Nothing here is part of the game state.
/// </summary>
public partial class CombatRenderer
{
    /// <summary>What a stroke of work lands on, which says what it throws off.</summary>
    internal enum Matter : byte
    {
        /// <summary>A trunk or timber: pale splinters and bark, sawdust.</summary>
        Wood,
        /// <summary>Rock, ore, stonework: chips of it, its dust, a spark off the pick.</summary>
        Stone,
        /// <summary>Earth, sand, mud: clods and a puff of it.</summary>
        Earth,
        /// <summary>A bush, a herb, leaves: bits of it.</summary>
        Plant,
        /// <summary>Ice: white splinters and a cold glint.</summary>
        Ice,
        /// <summary>Carpentry at a building: a knock of dust and a splinter.</summary>
        Timber,
        /// <summary>Stonework at a building: a knock of stone dust and a chip.</summary>
        Masonry,
        /// <summary>A saw through a log: sawdust trickling out from under the cut.</summary>
        Sawn,
        /// <summary>Seed broadcast over a field: grains scattered out of the hand.</summary>
        Seed,
    }

    private static readonly Color Heartwood = new(0.87f, 0.71f, 0.46f), BirchHeart = new(0.93f, 0.87f, 0.7f), Charcoal = new(0.2f, 0.18f, 0.16f),
        Sawdust = new(0.9f, 0.8f, 0.6f), Straw = new(0.86f, 0.72f, 0.34f), Grain = new(0.94f, 0.8f, 0.42f), IceWhite = new(0.93f, 0.97f, 1f);

    private long _strokes, _raised, _eventsSeen;
    private readonly int[] _strokesOf = new int[Enum.GetValues<Matter>().Length];

    /// <summary>For <c>print</c>: the strokes of work drawn so far by what they landed on, as "Wood:3,Stone:2", or "none".</summary>
    private string WorkKinds()
    {
        var parts = new List<string>();
        for (int k = 0; k < _strokesOf.Length; k++)
            if (_strokesOf[k] > 0) parts.Add($"{(Matter)k}:{_strokesOf[k]}");
        return parts.Count == 0 ? "none" : string.Join(",", parts);
    }

    /// <summary>Takes up the strokes of work that landed this frame, and the buildings finished since the last.</summary>
    private void TakeWork()
    {
        if (_units != null)
            foreach (var stroke in _units.Strokes)
                if (MakeStroke(stroke) is { } fx)
                {
                    _fx.Add(fx);
                    _strokes++;
                    _strokesOf[(int)fx.Matter]++;
                }
        var events = _sim.Events.All;
        long seen = _eventsSeen;
        for (int k = events.Count - 1; k >= 0 && events[k].Seq > seen; k--)
        {
            var e = events[k];
            _eventsSeen = Math.Max(_eventsSeen, e.Seq);
            // Only what was finished just now: not the whole of a saved game's past when it is taken up again.
            if (e.Kind != GameEventKind.BuildingFinished || e.Tick < _sim.Tick - 3 || _sim.Buildings.Get(e.Subject) is not { } b) continue;
            _fx.Add(MakeRaised(b, e));
            _raised++;
        }
    }

    internal static Matter MatterOf(BlockType b) =>
        BlockInfo.IsTrunk(b) || BlockInfo.IsDuskTree(b) || b is BlockType.CharredWood or BlockType.WoodRubble or BlockType.TreeRubble or BlockType.Planks
            or BlockType.Palisade or BlockType.Trestle or BlockType.Door or BlockType.Gate or BlockType.Floor or BlockType.Ladder or BlockType.Livewood
            or BlockType.Thatch ? Matter.Wood
        : BlockInfo.IsLeaves(b) || BlockInfo.IsBush(b) || b == BlockType.Orchard ? Matter.Plant
        : b is BlockType.Stone or BlockType.IronOre or BlockType.Coal or BlockType.Crystal or BlockType.GoldOre or BlockType.Bedrock or BlockType.StoneBrick
            or BlockType.RoofTile or BlockType.Road or BlockType.StoneRubble or BlockType.OreRubble or BlockType.CoalRubble or BlockType.Rampart
            or BlockType.Scree or BlockType.LooseRock ? Matter.Stone
        : b == BlockType.Ice ? Matter.Ice
        : Matter.Earth;

    private static Color Darker(Color c, float by) => new(c.R * (1f - by), c.G * (1f - by), c.B * (1f - by));

    /// <summary>The point nearest to p of the box of block (x, y, z), <paramref name="tall"/> blocks high (metres).</summary>
    private static Vector3 OnBlock(Vector3 p, int x, int y, int z, int tall = 1)
    {
        float bs = ChunkMesher.BlockSize;
        return new Vector3(Math.Clamp(p.X, x * bs, (x + 1) * bs), Math.Clamp(p.Y, y * bs, (y + tall) * bs), Math.Clamp(p.Z, z * bs, (z + 1) * bs));
    }

    /// <summary>The effect of stroke <paramref name="s"/>, or none for work that throws nothing up (scrubbing).</summary>
    private Fx? MakeStroke(in UnitRenderer.WorkStroke s)
    {
        var u = _sim.Units;
        var world = _sim.World;
        int i = u.IndexOf(s.Id);
        if (i < 0 && s.Id >= 0) return null; // below 0: a craftsman of the town (TownLife.Crafts.cs)
        float bs = ChunkMesher.BlockSize;
        var facing = new Vector3(Mathf.Sin(s.Yaw), 0, Mathf.Cos(s.Yaw));
        var chest = s.At + Vector3.Up * (0.9f * bs);
        // Where the tool came down: its head as drawn, or for a model with none a point before it at the height of its hands.
        var tip = s.Tipped ? s.Tip : chest + facing * (0.6f * bs);
        var job = i >= 0 ? u.Job[i] : s.Work == Detail.Strike.Hammer ? UnitJob.Mend : UnitJob.Haul;
        var fx = new Fx
        {
            Born = s.When,
            Seed = Mix((uint)s.Id * 2654435761u ^ (uint)(long)(s.When * 16.0) * 40503u),
            Look = new Look(Missile.Work, Hot),
            Way = -facing,
            Level = i >= 0 ? u.Y[i] : Mathf.RoundToInt(s.At.Y / bs),
        };
        var block = BlockType.Air;
        var at = tip;
        bool found = false;
        int bx = 0, by = 0, bz = 0;
        // A soldier digging in (CombatSystem.FieldWorks.cs): clods out of a trench, knocks of timber at the rest.
        bool trench = false;
        if (job == UnitJob.None && _sim.Combat.Digging(s.Id) is var dug and >= 0)
        {
            if (_sim.Combat.Works[dug].Kind == FieldWorkKind.Trench)
            {
                block = BlockType.Soil;
                trench = true;
            }
            else fx.Matter = Matter.Timber;
        }
        switch (job)
        {
            case UnitJob.Clean:
                return null;
            case UnitJob.Gather or UnitJob.Dig or UnitJob.Fell:
                // The block it is at: struck on the side of it the tool came down by.
                (bx, by, bz) = (u.JobX[i], u.JobY[i], u.JobZ[i]);
                block = world.Get(bx, by, bz);
                if (block == BlockType.Air && job != UnitJob.Fell) block = u.JobBlock[i];
                found = block != BlockType.Air && block != BlockType.Water;
                break;
            case UnitJob.Farm:
                block = BlockType.Farmland;
                break;
            case UnitJob.Ramp or UnitJob.Dam:
                block = BlockType.Soil;
                break;
            case UnitJob.CutRoad:
                block = BlockType.Road;
                break;
            case UnitJob.Quarry:
                // Rock at a quarry or a mine; a forester sets its saplings in earth.
                block = s.Work == Detail.Strike.Plant ? BlockType.Soil : BlockType.Stone;
                break;
            case UnitJob.Haul:
                // One waiting on a workshop, at the bench by it, or stoking the fire of a smelter.
                block = s.Work == Detail.Strike.Dig ? BlockType.Coal : BlockType.StoneBrick;
                break;
            case UnitJob.Build or UnitJob.Repair or UnitJob.Salvage or UnitJob.Sabotage:
            {
                // A building: carpentry or stonework, by what most of it is paid for in.
                int wood = 0, stone = 0;
                if (_sim.Buildings.Get(u.JobTarget[i]) is { } b)
                    foreach (var cost in b.Def.Cost)
                    {
                        if (cost.Good is Good.Stone or Good.CutStone or Good.Iron or Good.IronOre) stone += cost.Amount;
                        else wood += cost.Amount;
                    }
                fx.Matter = stone > wood ? Matter.Masonry : Matter.Timber;
                break;
            }
            case UnitJob.Mend or UnitJob.Ladder:
                fx.Matter = Matter.Timber;
                break;
        }
        if (job is UnitJob.Tunnel or UnitJob.Prospect || (job is UnitJob.Gather or UnitJob.Dig or UnitJob.Fell && !found))
        {
            // No block of its own to go by: what the tool came down on, before it or under it.
            foreach (var probe in new[] { tip + facing * (0.2f * bs), tip - Vector3.Up * (0.3f * bs), tip + facing * (0.6f * bs), s.At - Vector3.Up * (0.5f * bs) })
            {
                (bx, by, bz) = (Mathf.FloorToInt(probe.X / bs), Mathf.FloorToInt(probe.Y / bs), Mathf.FloorToInt(probe.Z / bs));
                block = world.Get(bx, by, bz);
                found = block != BlockType.Air && block != BlockType.Water;
                if (found) break;
            }
            if (!found) block = BlockType.Soil;
        }
        if (fx.Matter is not (Matter.Timber or Matter.Masonry)) fx.Matter = MatterOf(block);
        if (s.Work is Detail.Strike.Saw) fx.Matter = Matter.Sawn;
        if (s.Work is Detail.Strike.Sow) fx.Matter = Matter.Seed;
        if (s.Work is Detail.Strike.Chisel) fx.Matter = Matter.Masonry;
        bool mown = s.Work is Detail.Strike.Mow;
        if (mown) fx.Matter = Matter.Plant;
        if (found)
        {
            // A trunk goes on up: the axe bites it at the height it is swung at.
            int tall = fx.Matter == Matter.Wood && BlockInfo.IsTrunk(block) ? 4 : 1;
            var on = OnBlock(tip, bx, by, bz, tall);
            if (on.DistanceSquaredTo(tip) < 1e-6f)
            {
                // The tool's head is drawn inside the block: out to the face of it the worker stands before.
                var face = OnBlock(chest, bx, by, bz, tall);
                on = new Vector3(face.X, on.Y, face.Z);
            }
            if (on.DistanceTo(tip) < 1.3f * bs) at = on;
            var back = s.At - new Vector3(bx + 0.5f, 0, bz + 0.5f) * bs;
            back.Y = 0;
            if (back.LengthSquared() > 0.04f * bs * bs) fx.Way = back.Normalized();
        }
        if (job == UnitJob.Farm && fx.Matter != Matter.Seed || trench) at.Y = Math.Min(at.Y, s.At.Y + 0.12f * bs); // the hoe comes down into the furrow, the spade into the trench

        var own = block == BlockType.Air ? ChunkMesher.ColorOf(BlockType.Soil) : ChunkMesher.ColorOf(block);
        switch (fx.Matter)
        {
            case Matter.Wood:
                // Splinters of the pale wood inside, and bark.
                fx.Chip = block == BlockType.CharredWood ? Charcoal : block == BlockType.BirchWood ? BirchHeart : Heartwood;
                fx.Dark = own;
                if (found && BlockInfo.IsTrunk(block)) (fx.Crown, fx.Leafy) = CrownOver(bx, by, bz, at.Y);
                break;
            case Matter.Stone:
                // Ore comes away with the grey rock it sits in.
                bool ore = block is BlockType.IronOre or BlockType.GoldOre or BlockType.Crystal or BlockType.Coal;
                fx.Chip = own;
                fx.Dark = ore ? Darker(ChunkMesher.ColorOf(BlockType.Stone), 0.2f) : Darker(own, 0.3f);
                fx.Sparks = block is not (BlockType.Coal or BlockType.CoalRubble or BlockType.Scree);
                fx.Look = new Look(Missile.Work, block switch
                {
                    BlockType.GoldOre => new Color(1f, 0.85f, 0.35f),
                    BlockType.Crystal => new Color(0.8f, 0.6f, 1f),
                    _ => Hot,
                }, block is BlockType.GoldOre or BlockType.Crystal ? 1.5f : 1f);
                break;
            case Matter.Plant when mown:
                (fx.Chip, fx.Dark) = (Straw, Darker(Straw, 0.2f));
                break;
            case Matter.Plant:
                fx.Chip = BlockInfo.IsLeaves(block) ? ChunkMesher.HorizonColor(block, 2) : own;
                fx.Dark = BlockInfo.IsBush(block) ? LeafGreen : Darker(fx.Chip, 0.25f);
                break;
            case Matter.Ice:
                fx.Chip = IceWhite;
                fx.Dark = own;
                break;
            case Matter.Timber:
                fx.Chip = Heartwood;
                fx.Dark = ChunkMesher.ColorOf(BlockType.Planks);
                break;
            case Matter.Sawn:
                (fx.Chip, fx.Dark) = (Sawdust, Heartwood);
                break;
            case Matter.Seed:
                (fx.Chip, fx.Dark, fx.Way) = (Grain, Darker(Grain, 0.25f), facing); // out over the field, away from the hand
                break;
            case Matter.Masonry:
                fx.Chip = ChunkMesher.ColorOf(BlockType.StoneBrick);
                fx.Dark = Darker(fx.Chip, 0.3f);
                fx.Sparks = true;
                break;
            default:
                // Under the turf it is earth.
                fx.Chip = block is BlockType.Grass or BlockType.Gloom ? ChunkMesher.ColorOf(BlockType.Soil) : own;
                fx.Dark = Darker(fx.Chip, 0.28f);
                break;
        }
        (fx.From, fx.To) = (chest, at);
        fx.Ground = GroundAt(s.At.X, s.At.Z, fx.Level);
        fx.Life = fx.Matter switch
        {
            Matter.Wood => fx.Crown > 0f ? 58f : 40f,
            Matter.Stone or Matter.Ice => 40f,
            Matter.Timber or Matter.Masonry or Matter.Sawn => 26f,
            _ => 36f,
        };
        int cx = Mathf.FloorToInt(at.X / bs), cz = Mathf.FloorToInt(at.Z / bs);
        fx.Shot = new Shot((long)Math.Floor(s.When), s.Id, Fix64.FromInt(Mathf.FloorToInt(s.At.X / bs)), fx.Level, Fix64.FromInt(Mathf.FloorToInt(s.At.Z / bs)),
            Fix64.FromInt(cx), fx.Level, Fix64.FromInt(cz), false, false);
        return fx;
    }

    /// <summary>
    /// The crown of the tree whose trunk is block (x, y, z): how far over <paramref name="from"/> (metres) its
    /// leaves begin, and their colour; no height for a trunk with no leaves on it (a stump, a felled log).
    /// </summary>
    private (float Over, Color Leaves) CrownOver(int x, int y, int z, float from)
    {
        var world = _sim.World;
        float bs = ChunkMesher.BlockSize;
        for (int up = 1; up <= 16; up++)
            for (int k = 0; k < 8; k++)
            {
                int reach = 1 + k / 4;
                var (dx, dz) = (k % 4) switch { 0 => (reach, 0), 1 => (-reach, 0), 2 => (0, reach), _ => (0, -reach) };
                var b = world.Get(x + dx, y + up, z + dz);
                if (!BlockInfo.IsLeaves(b)) continue;
                float over = (y + up) * bs - from;
                return over > 0.2f * bs ? (over, ChunkMesher.HorizonColor(b, 2)) : (0f, default);
            }
        return (0f, default);
    }

    /// <summary>The dust of a building just finished: <paramref name="e"/> is the rules' note of it.</summary>
    private Fx MakeRaised(Building b, in GameEvent e)
    {
        float bs = ChunkMesher.BlockSize;
        float hx = b.Shape.SizeX * 0.5f * bs, hz = b.Shape.SizeZ * 0.5f * bs;
        var middle = new Vector3(b.X * bs + hx, b.Y * bs, b.Z * bs + hz);
        var fx = new Fx
        {
            Born = e.Tick,
            Seed = Mix((uint)b.Id * 2654435761u ^ (uint)e.Tick * 40503u),
            Look = new Look(Missile.Raised, DustTan, Math.Clamp((hx + hz) / (4f * bs), 0.6f, 2.5f)),
            From = middle + Vector3.Up * (b.Shape.Height * bs),
            To = middle,
            Way = new Vector3(hx, 0, hz),
            Level = b.Y,
            Ground = GroundAt(middle.X, middle.Z, b.Y),
            Life = 44f,
        };
        int cx = b.X + b.Shape.SizeX / 2, cz = b.Z + b.Shape.SizeZ / 2;
        fx.Shot = new Shot(e.Tick, 0, Fix64.FromInt(cx), b.Y, Fix64.FromInt(cz), Fix64.FromInt(cx), b.Y, Fix64.FromInt(cz), false, false);
        return fx;
    }

    /// <summary>A thin flake (a leaf, a splinter) at p, turned <paramref name="angle"/> radians about an axis picked by <paramref name="seed"/>.</summary>
    private void Flake(Vector3 p, float size, Color c, float angle, uint seed)
    {
        var axis = new Vector3(Rand(seed, 94) - 0.5f, Rand(seed, 95) - 0.5f, Rand(seed, 96) - 0.5f);
        var b = new Basis(axis.LengthSquared() > 1e-4f ? axis.Normalized() : Vector3.Up, angle);
        _shots.Add(b.X * size, b.Y * (size * 0.22f), b.Z * (size * 0.7f), p, c);
    }

    /// <summary>
    /// What the stroke of <paramref name="fx"/> threw up, <paramref name="a"/> ticks after it landed. Seen from
    /// further off its bits are drawn larger (up to twice and a half), so work still reads from where a town is
    /// usually watched.
    /// </summary>
    private void DrawStroke(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, t = a / Simulation.TicksPerSecond;
        var at = fx.To;
        var way = fx.Way;
        float big = Math.Clamp(_eye.DistanceTo(at) / 8f, 1f, 2.5f), unit = bs * big;
        switch (fx.Matter)
        {
            case Matter.Wood:
                // The bite of the axe: splinters and bark sprayed back out of the cut, sawdust hanging a moment.
                Chips(at, way, t, fx.Seed, N(6), 2.5f, 0.13f * unit, fx, fx.Chip, fx.Dark, false, 0.45f);
                if (a < 11f) Puff(at + way * (0.03f * bs * a) + Vector3.Up * (0.015f * bs * a), (0.2f + 0.06f * a) * unit, With(Sawdust, 0.6f * (1f - a / 11f)), fx.Seed % 16);
                if (fx.Crown > 0f) Leaves(fx, t, big);
                break;
            case Matter.Stone:
            case Matter.Ice:
            {
                Chips(at, way, t, fx.Seed, N(5), 2.7f, 0.11f * unit, fx, fx.Chip, fx.Dark);
                var dust = fx.Matter == Matter.Ice ? IceWhite : DustTan.Lerp(fx.Chip, 0.45f);
                if (a < 12f) Puff(at + way * (0.025f * bs * a) + Vector3.Up * (0.018f * bs * a), (0.2f + 0.065f * a) * unit, With(dust, 0.6f * (1f - a / 12f)), fx.Seed % 16);
                // Iron on stone: a spark where it lands, and now and then a few thrown off.
                if (fx.Sparks && a < 2.2f)
                {
                    float f = 1f - a / 2.2f, size = fx.Look.Size;
                    Glint(at, 0.6f * unit * size * (0.5f + 0.5f * f), With(fx.Look.Tint, 0.95f * f), fx.Seed % 6);
                    Glow(at, 0.16f * unit * size, With(fx.Look.Tint, 0.9f * f), 1f, 1.3f);
                }
                if (fx.Sparks && Rand(fx.Seed, 7) < 0.7f) Shards(at + way * (0.03f * bs), t, fx.Seed, N(5), 3.0f, 0.05f * unit, With(Spark, 0.95f), 0.26f, 6f);
                if (fx.Matter == Matter.Ice && a < 3f) Glint(at, 0.5f * unit * (1f - a / 3f), With(Frost, 0.85f * (1f - a / 3f)), fx.Seed % 6);
                break;
            }
            case Matter.Plant:
                Leafing(at, way, t, fx.Seed, N(5), 1.5f, 0.12f * unit, fx);
                break;
            case Matter.Sawn:
                // Dust out from under the teeth, falling where it is, and a little of it hanging.
                Chips(at, way, t, fx.Seed, N(9), 0.75f, 0.05f * unit, fx, fx.Chip, fx.Dark, false, 0.6f);
                if (a < 10f) Puff(at - Vector3.Up * (0.02f * bs * a), (0.11f + 0.035f * a) * unit, With(Sawdust, 0.5f * (1f - a / 10f)), fx.Seed % 16);
                break;
            case Matter.Seed:
                Chips(at, way, t, fx.Seed, N(12), 1.7f, 0.045f * unit, fx, fx.Chip, fx.Dark);
                break;
            case Matter.Timber:
            case Matter.Masonry:
            {
                // A hammer's knock: a wink off the iron, the dust it jars loose, a splinter or a chip.
                if (a < 1.8f)
                {
                    float f = 1f - a / 1.8f;
                    Glint(at, 0.4f * unit * (0.5f + 0.5f * f), With(Blow, (fx.Sparks ? 0.9f : 0.7f) * f), fx.Seed % 6);
                }
                var dust = fx.Matter == Matter.Masonry ? DustTan.Lerp(fx.Chip, 0.4f) : Sawdust;
                if (a < 9f) Puff(at + Vector3.Up * (0.015f * bs * a), (0.15f + 0.05f * a) * unit, With(dust, 0.5f * (1f - a / 9f)), fx.Seed % 16);
                if (fx.Matter == Matter.Timber) Chips(at, way, t, fx.Seed, N(3), 1.9f, 0.1f * unit, fx, fx.Chip, fx.Dark, false, 0.45f);
                else Chips(at, way, t, fx.Seed, N(3), 2.0f, 0.09f * unit, fx, fx.Chip, fx.Dark);
                break;
            }
            default:
                // Earth: clods thrown up and back, and the dust of it.
                Chips(at, way, t, fx.Seed, N(5), 2.3f, 0.13f * unit, fx, fx.Chip, fx.Dark, false, 0.85f);
                if (a < 12f) Puff(at + way * (0.02f * bs * a) + Vector3.Up * (0.022f * bs * a), (0.22f + 0.065f * a) * unit, With(fx.Chip.Lerp(DustTan, 0.7f), 0.65f * (1f - a / 12f)), fx.Seed % 16);
                break;
        }
    }

    /// <summary>Leaves shaken down out of the crown over the stroke of <paramref name="fx"/>: they let go one after another and come down swaying.</summary>
    private void Leaves(in Fx fx, float t, float big)
    {
        float bs = ChunkMesher.BlockSize;
        // Round the trunk, a little beyond the stroke.
        var trunk = fx.To - fx.Way * (0.5f * bs);
        for (int k = 0; k < N(4); k++)
        {
            float r0 = Rand(fx.Seed, k * 4 + 61), r1 = Rand(fx.Seed, k * 4 + 62), r2 = Rand(fx.Seed, k * 4 + 63), r3 = Rand(fx.Seed, k * 4 + 64);
            float s = t - (0.08f + 0.6f * r0);
            if (s < 0f) continue;
            float turn = r1 * MathF.Tau, far = (0.5f + 1.3f * r2) * bs, sink = 0.5f + 0.35f * r3;
            var p = trunk + new Vector3(Mathf.Cos(turn) * far, fx.Crown - sink * s, Mathf.Sin(turn) * far);
            float floor = fx.Ground + 0.01f;
            float size = 0.15f * bs * big * (0.7f + 0.6f * r3);
            var c = r2 > 0.5f ? fx.Leafy : Darker(fx.Leafy, 0.2f);
            if (p.Y > floor)
            {
                // Rocking from side to side as it falls, turning over.
                p += new Vector3(Mathf.Sin(s * 5.2f + r0 * 9f), 0, Mathf.Cos(s * 4.1f + r1 * 9f)) * (0.1f * bs);
                Flake(p, size, c, s * (3.5f + 3f * r1) + r0 * 6f, fx.Seed + (uint)k);
            }
            else
            {
                float lain = (fx.To.Y + fx.Crown - floor) / sink;
                p.Y = GroundAt(p.X, p.Z, fx.Level) + 0.006f;
                p += new Vector3(Mathf.Sin(lain * 5.2f + r0 * 9f), 0, Mathf.Cos(lain * 4.1f + r1 * 9f)) * (0.1f * bs);
                _shots.Add(Vector3.Right * (size * _fade), Vector3.Up * (size * 0.2f), Vector3.Back * (size * 0.7f * _fade), p, c);
            }
        }
    }

    /// <summary>Leaves and berries knocked off a bush: thrown a little way, fluttering down slower than chips fall.</summary>
    private void Leafing(Vector3 p, Vector3 dir, float t, uint seed, int n, float speed, float size, in Fx fx)
    {
        var side = dir.Cross(Vector3.Up);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(seed, k * 5 + 71), r1 = Rand(seed, k * 5 + 72), r2 = Rand(seed, k * 5 + 73), r3 = Rand(seed, k * 5 + 74);
            var v = dir * (speed * (0.2f + 0.7f * r0)) + side * (speed * (r1 - 0.5f) * 1.4f) + Vector3.Up * (speed * (0.5f + 0.8f * r2));
            // Slowed by the air: it rises, then sinks at its own slow pace.
            float drag = 3f, sink = 0.45f + 0.3f * r3;
            var q = p + new Vector3(v.X, 0, v.Z) * ((1f - Mathf.Exp(-drag * t)) / drag);
            q.Y += v.Y * (1f - Mathf.Exp(-drag * t)) / drag - sink * t;
            float floor = GroundAt(q.X, q.Z, fx.Level) + 0.006f;
            var c = r3 > 0.5f ? fx.Chip : fx.Dark;
            float sz = size * (0.7f + 0.6f * r3);
            if (q.Y > floor) Flake(q, sz, c, t * (5f + 4f * r1) + r0 * 6f, seed + (uint)k);
            else
            {
                q.Y = floor;
                _shots.Add(Vector3.Right * (sz * _fade), Vector3.Up * (sz * 0.2f), Vector3.Back * (sz * 0.7f * _fade), q, c);
            }
        }
    }

    /// <summary>
    /// A building finished <paramref name="a"/> ticks ago: the dust of the last of the work rolls out from under its
    /// walls, a ring of it running out over the ground, and settles; the ridge of its roof catches the light, and
    /// sparkles drift up off it. Seen from further off it is all drawn a little larger, as a stroke's bits are.
    /// </summary>
    private void DrawRaised(in Fx fx, float a)
    {
        float bs = ChunkMesher.BlockSize, size = fx.Look.Size;
        float hx = fx.Way.X, hz = fx.Way.Z;
        float big = Math.Clamp(_eye.DistanceTo(fx.To) / 12f, 1f, 2f);
        // Dust all along the foot of its walls, rolling outwards and thinning as it rises.
        int n = N(Math.Clamp((int)((hx + hz) * 6f / bs), 10, 30));
        float around = 4f * (hx + hz), grow = Ease(Math.Min(1f, a / 14f)), thin = 1f - 0.55f * Math.Min(1f, a / fx.Life);
        for (int k = 0; k < n; k++)
        {
            float r0 = Rand(fx.Seed, 100 + k), r1 = Rand(fx.Seed, 140 + k);
            // A point of the way round its foot, and the way out from the wall there.
            float d = (k + r0) / n * around;
            Vector3 p, outward;
            if (d < 2f * hx) (p, outward) = (new Vector3(-hx + d, 0, -hz), Vector3.Forward);
            else if (d < 2f * hx + 2f * hz) (p, outward) = (new Vector3(hx, 0, -hz + d - 2f * hx), Vector3.Right);
            else if (d < 4f * hx + 2f * hz) (p, outward) = (new Vector3(hx - (d - 2f * hx - 2f * hz), 0, hz), Vector3.Back);
            else (p, outward) = (new Vector3(-hx, 0, hz - (d - 4f * hx - 2f * hz)), Vector3.Left);
            var q = fx.To + p + outward * ((0.15f + 0.95f * grow * (0.5f + r1)) * bs);
            q.Y = fx.Ground + (0.14f + 0.024f * a * (0.5f + r0)) * bs;
            Puff(q, (0.36f + 0.55f * grow) * bs * big * (0.7f + 0.6f * r1),
                With(DustTan.Lerp(RockDark, 0.2f + 0.2f * r0), 0.56f * thin * _fade * Math.Min(1f, a / 2f)), r0);
        }
        // The ring of it running out over the ground from the foot of the walls.
        if (a < 16f)
        {
            float f = a / 16f, reach = Math.Max(hx, hz);
            DustRing(new Vector3(fx.To.X, fx.Ground + 0.02f, fx.To.Z), reach * (1.25f + 0.9f * Ease(f)) + 0.3f * bs, With(DustTan, 0.5f * (1f - f)), 0.34f - 0.14f * f);
        }
        // A wink of light off the ridge of its roof, and sparkles drifting up from it.
        if (a < 12f)
        {
            float f = 1f - a / 12f;
            Glint(fx.From + Vector3.Up * (0.3f * bs), 1.5f * bs * size * big * (0.4f + 0.6f * f), With(Hot, 0.8f * f), a * 0.12f);
        }
        Motes(fx.From, a / Simulation.TicksPerSecond, fx.Seed, N(10), Math.Max(hx, hz) * 0.9f, 0.085f * bs * big, With(Hot, 0.9f), 1.9f, 0.6f);
    }
}
