using System;

namespace Rts.Sim.Units;

/// <summary>
/// Moves units each tick: following their order's flow field (or straight at the target until it is
/// ready), separation so crowds spread out, stepping across terrain (up one block, down up to three),
/// falling when the ground is dug away, and settling when a group reaches its destination. Units on a
/// road walk twice as fast. A unit posted on a wall too high to step off climbs down when an order takes it
/// somewhere it cannot walk to from up there.
/// </summary>
public sealed partial class UnitMovement
{
    /// <summary>How many times slower a unit goes pushing through an orchard's trees (<see cref="BlockType.Orchard"/>).</summary>
    public const int OrchardSlow = 2;
    /// <summary>Percent of its pace a unit keeps wading through water (the amphibious keep all of it).</summary>
    public const int WadePercent = 70;

    /// <summary>True if unit i is in an orchard's trees: its body or head among their branches.</summary>
    public bool InOrchard(UnitStore u, int i)
    {
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        return _sim.World.Get(x, u.Y[i], z) == BlockType.Orchard || _sim.World.Get(x, u.Y[i] + 1, z) == BlockType.Orchard;
    }

    /// <summary>Distance (blocks) below which two units push each other apart.</summary>
    public static readonly Fix64 SeparationRadius = Fix64.FromRatio(7, 10);
    /// <summary>Largest separation push per tick.</summary>
    public static readonly Fix64 MaxPush = Fix64.FromRatio(1, 20);
    /// <summary>Ticks a unit may be stuck before it gives up its order.</summary>
    public const int GiveUpTicks = 60;
    /// <summary>
    /// Most neighbours a unit reacts to per tick. In a pile (a pit, a jammed ford) the push is at its cap
    /// long before this, and it keeps the cost of a pile linear in its size.
    /// </summary>
    public const int MaxNeighbours = 10;

    private readonly Simulation _sim;
    private readonly SpatialGrid _grid;
    private Fix64[] _pushX = Array.Empty<Fix64>();
    private Fix64[] _pushZ = Array.Empty<Fix64>();
    private bool[] _settledNeighbour = Array.Empty<bool>();
    // Siege towers with their bridge down (see EconomySystem.TowerLadder): they neither shove nor are shoved.
    private bool[] _braced = Array.Empty<bool>();
    private bool _anyBraced;
    private byte[] _neighbours = Array.Empty<byte>();
    // The column (z * SizeX + x) of the flow-field node a unit is heading for this tick, or -1.
    private int[] _waypoint = Array.Empty<int>();
    // The unit steered this tick by keeping its place in its formation (see SteerFormation).
    private bool[] _keepingPlace = Array.Empty<bool>();
    // The field of the last unit steered; units ordered together sit next to each other in the arrays.
    private int _cachedFieldId = -1;
    private FlowField? _cachedField;

    public UnitMovement(Simulation sim)
    {
        _sim = sim;
        _grid = new SpatialGrid(sim.World.SizeX, sim.World.SizeZ);
    }

    public SpatialGrid Grid => _grid;

    public void Step()
    {
        var u = _sim.Units;
        var w = _sim.World;
        if (u.Count == 0) return;
        if (_pushX.Length < u.Capacity)
        {
            _pushX = new Fix64[u.Capacity];
            _pushZ = new Fix64[u.Capacity];
            _settledNeighbour = new bool[u.Capacity];
            _braced = new bool[u.Capacity];
            _neighbours = new byte[u.Capacity];
            _waypoint = new int[u.Capacity];
            _keepingPlace = new bool[u.Capacity];
        }

        // 1. Gravity and being buried: keep every unit on valid ground.
        // Boats and those aboard them are moved by the boat system, never here.
        var units = _sim.Content.Units;
        for (int i = 0; i < u.Count; i++)
            if (u.Aboard[i] == 0 && !u.Delving[i] && u.Engulfed[i] == 0 && u.Clutched[i] == 0 && u.Plunge[i] == 0 && !units[u.Def[i]].IsBoat && !units[u.Def[i]].Flies) Settle(w, u, i); // flyers never fall (UnitMovement.Flight.cs)

        // 2. Separation forces from current positions (computed for all units before anyone moves).
        _grid.Build(u);
        ComputeSeparation(u);

        // 3. Steering and movement, in index order.
        _cachedFieldId = -1;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Aboard[i] != 0 || units[u.Def[i]].IsBoat) continue;
            // Tunnelling under the ground: the monsters move it (MonsterSystem.Burrows.cs).
            if (u.Delving[i]) continue;
            // Swallowed by an ooze: it goes where the ooze goes (held there below).
            if (u.Engulfed[i] != 0) continue;
            // In a flyer's talons, or falling from them: carried, or falling, below (CombatSystem.Talons.cs).
            if (u.Clutched[i] != 0 || u.Plunge[i] > 0) continue;
            // In a shield wall, lowering one, or thrown back by one: it stands where it is, and is not shoved.
            if (_sim.Combat.Rooted(i)) continue;
            // Kept in a beast pen, or running in a stampede: the stampede moves it (see CombatSystem.Stampede.cs).
            if (u.Penned[i] != 0 || u.RunStage[i] != 0) continue;
            // A flyer goes straight wherever it is going, up in the air (UnitMovement.Flight.cs).
            if (units[u.Def[i]] is { Flies: true } flyer)
            {
                Fly(u, i, flyer);
                continue;
            }
            Fix64 vx = _pushX[i], vz = _pushZ[i];
            // A unit with no order is only ever nudged (by the crowd, or sliding on ice): that never drops it
            // more than a level, so a worker beside a hole is not shoved down into it.
            _waypoint[i] = u.Order[i] == UnitOrder.Idle ? NoDrop : -1;
            _keepingPlace[i] = false;
            if (u.Loose[i] > 0) u.Loose[i]--;
            if (u.Order[i] != UnitOrder.Idle) Steer(u, i, ref vx, ref vz);
            bool icy = OnIce(w, u, i);
            if (icy)
            {
                // Slippery: most of last tick's slide carries on, and only a little of where it wants to go.
                vx = u.SlideX[i] * IceKeep + vx * (Fix64.One - IceKeep);
                vz = u.SlideZ[i] * IceKeep + vz * (Fix64.One - IceKeep);
                if (Fix64.Abs(vx) + Fix64.Abs(vz) < SlideStop) vx = vz = Fix64.Zero;
            }
            u.SlideX[i] = u.SlideZ[i] = Fix64.Zero;
            if (vx == Fix64.Zero && vz == Fix64.Zero) continue;
            int wp = _waypoint[i];
            Fix64 fromX = u.X[i], fromZ = u.Z[i];
            bool moved = TryMove(w, u, i, vx, vz, wp) || TryMove(w, u, i, vx, Fix64.Zero, wp) || TryMove(w, u, i, Fix64.Zero, vz, wp);
            if (icy && moved)
            {
                // What it slid keeps going next tick (bumping into something stops that way).
                u.SlideX[i] = u.X[i] - fromX;
                u.SlideZ[i] = u.Z[i] - fromZ;
            }
            if (u.Order[i] != UnitOrder.Idle)
            {
                u.Blocked[i] = moved ? 0 : u.Blocked[i] + 1;
                if (_keepingPlace[i] && u.Blocked[i] >= LooseAfter)
                {
                    // Keeping its place in the formation walked it into something the formation's middle
                    // goes around: it finds its own way for a while.
                    u.Loose[i] = LooseTicks;
                    u.Blocked[i] = 0;
                }
                if (u.Blocked[i] >= GiveUpTicks) EndOrder(u, i);
            }
        }
        // 4. Those swallowed by an ooze are carried wherever it went (CombatSystem.Oozes.cs).
        _sim.Combat.HoldSwallowed();
        // 5. Those in a flyer's talons are carried where it flew, and those it let go fall (CombatSystem.Talons.cs).
        _sim.Combat.HoldTalons();
    }

    /// <summary>
    /// Adds a moving unit's own velocity: along its flow field toward the next node's centre, or straight
    /// at the goal when it is in the goal column or the field is not ready or does not reach it yet.
    /// Ends the order on arrival, or when the field shows there is no way to the goal. A chase does not end
    /// on arrival (the combat system stops it once the target is in reach), and close to the unit it chases
    /// it heads straight for it.
    /// </summary>
    private void Steer(UnitStore u, int i, ref Fix64 vx, ref Fix64 vz)
    {
        var full = _sim.Economy.SpeedPerTick(u.Owner[i], _sim.Content.Units[u.Def[i]]);
        int spur = Math.Max(_sim.Combat.SpurOf(i), _sim.Combat.ChargeOf(i)); // a hero leading the charge, or a drummer beating one, near it
        if (spur > 0) full = full * (100 + spur) / 100;
        int gallop = _sim.Combat.GallopOf(i); // a rider's charge gathering pace (CombatSystem.Charges.cs)
        if (gallop > 0) full = full * (100 + gallop) / 100;
        if (u.Tired[i] > 0) full = full * _sim.Combat.PaceOf(i) / 100; // tired after a stampede
        if (u.Soft[i] > 0) full = full * _sim.Combat.MoltPace(i) / 100; // soft after molting
        if (u.Webbed[i] > 0) full = full * u.WebPace[i] / 100; // caught in a giant spider's silk
        if (u.Hobbled[i] > 0) full = full * u.HobblePace[i] / 100; // bitten in the leg by a raptor
        if (u.Stoning[i] > 0) full = full * (100 - (100 - CombatSystem.StoningPace) * u.Stoning[i] / CombatSystem.StoneFull) / 100; // stone creeping over it (CombatSystem.Gaze.cs)
        if (u.HexUntil[i] > _sim.Tick) full = full * u.HexPace[i] / 100; // hexed by a witch coven (MonsterSystem.Covens.cs)
        if (u.Poisoned[i] > 0 && u.NumbPace[i] > 0) full = full * u.NumbPace[i] / 100; // numbed by the Reptilians' venom
        int dance = _sim.Combat.DanceOf(i); // caught in the Fey's Ring dance (CombatSystem.RingDance.cs)
        if (dance > 0) full = full * dance / 100;
        int stride = _sim.Combat.StrideOf(i); // the Elves' Woodland stride (CombatSystem.Stride.cs)
        if (stride > 0) full = full * (100 + stride) / 100;
        int night = _sim.Combat.NightRunOf(i); // Clan Kage's Night runners (CombatSystem.NightRun.cs)
        if (night > 0) full = full * (100 + night) / 100;
        int swim = _sim.Combat.SwimOf(i); // the Reptilians' Swift swimmers (CombatSystem.Swim.cs)
        if (swim > 0) full = full * (100 + swim) / 100;
        int trail = _sim.Combat.TrailOf(i); // the Deepfolk's Pheromone trails (CombatSystem.Trails.cs)
        if (trail > 0) full = full * (100 + trail) / 100;
        int lust = _sim.Combat.BloodlustOf(i); // the Orcs' Bloodlust (CombatSystem.Bloodlust.cs)
        if (lust > 0) full = full * (100 + lust) / 100;
        int march = _sim.Combat.MarchOf(i); // the Settlers' Forced march (CombatSystem.March.cs)
        if (march > 0) full = full * (100 + march) / 100;
        if (u.Winded[i] > 0) full = full * _sim.Combat.WindedPace(i) / 100; // winded after one
        int dash = _sim.Combat.DashOf(i); // darting off after shedding its tail (CombatSystem.ShedTail.cs)
        if (dash > 0) full = full * dash / 100;
        int dive = _sim.Combat.DiveOf(i); // diving out of harm it saw coming (CombatSystem.Dodge.cs)
        if (dive > 0) full = full * dive / 100;
        if (u.Subdued[i] && _sim.Prisoners.IsPrisoner(i)) full = full * PrisonerSystem.MarchPace / 100; // a prisoner, hands bound (PrisonerSystem.cs)
        var speed = full;
        bool formation = u.Formation[i] && u.Order[i] == UnitOrder.Move;
        // A spurred formation keeps the slowest member's pace, a spurred one's faster (riders round the hero
        // stay together).
        if (formation && u.SpeedCap[i] > Fix64.Zero)
        {
            var cap = spur > 0 ? u.SpeedCap[i] * (100 + spur) / 100 : u.SpeedCap[i];
            // A formation on a forced march, or winded after one, keeps its slowest member's pace pushed or slowed alike.
            if (march > 0) cap = cap * (100 + march) / 100;
            if (u.Winded[i] > 0) cap = cap * _sim.Combat.WindedPace(i) / 100;
            if (dash > 0) cap = cap * dash / 100;
            if (dive > 0) cap = cap * dive / 100;
            speed = Fix64.Min(speed, cap);
        }
        var underfoot = _sim.World.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt());
        if (underfoot == BlockType.Road) { speed *= 2; full *= 2; }
        else if (BlockInfo.IsRubble(underfoot)) { speed /= 2; full /= 2; } // picking a way over a heap of rubble
        else if (InOrchard(u, i)) { speed /= OrchardSlow; full /= OrchardSlow; } // pushing through an orchard's branches
        else if (underfoot == BlockType.Quicksand) { speed /= Rts.Sim.World.HazardSystem.QuicksandSlow; full /= Rts.Sim.World.HazardSystem.QuicksandSlow; } // the sand grips
        else if (_sim.Conditions.Damp && !_sim.Content.Units[u.Def[i]].Amphibious) // the Reptilians are at home in the mud
        {
            var def = _sim.Content.Units[u.Def[i]];
            int pace = _sim.Conditions.MudPace(underfoot, def.Machine || def.Role == UnitRole.Hauler);
            if (pace < 100) { speed = speed * pace / 100; full = full * pace / 100; } // wading through mud
        }
        var kind = _sim.Content.Units[u.Def[i]];
        if (kind.ColdBlooded && _sim.Combat.Chilled(i)) { speed = speed * CombatSystem.ColdPercent / 100; full = full * CombatSystem.ColdPercent / 100; } // sluggish in the cold
        if (!kind.Amphibious && kind.Role != UnitRole.Boat && _sim.World.Get(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()) == BlockType.Water)
        {
            speed = speed * WadePercent / 100; // wading: only the amphibious go through water as fast as on land
            full = full * WadePercent / 100;
        }
        if (formation)
        {
            SteerFormation(u, i, speed, full, ref vx, ref vz);
            return;
        }
        bool chase = u.Order[i] == UnitOrder.Chase;
        if (chase && CloseTarget(u, i, out var px, out var pz))
        {
            Fix64 tx = px - u.X[i], tz = pz - u.Z[i];
            Fix64 d = Fix64.Sqrt(tx * tx + tz * tz);
            if (d > ChaseStop)
            {
                vx += tx * Fix64.Min(speed, d - ChaseStop) / d;
                vz += tz * Fix64.Min(speed, d - ChaseStop) / d;
            }
            return;
        }
        if (u.Field[i] != _cachedFieldId)
        {
            _cachedFieldId = u.Field[i];
            _cachedField = _sim.Paths.Get(_cachedFieldId);
        }
        if (_cachedField is { Ready: true } field)
        {
            var g = _sim.Walkable;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int node = g.Node(x, z, u.Y[i]);
            int pathDist = node < 0 ? FlowField.Unknown : field.Distance(x, z, node & (WalkGraph.MaxLevels - 1));
            if (pathDist >= FlowField.Unreachable && node >= 0)
            {
                // The unit is stuck where it is (say it fell into a pit), or the field covers everything
                // reachable from the goal and not this unit: there is no way there, so give up. Otherwise the
                // field should grow to reach it. A complete field whose terrain changed since may have missed
                // a new way, so then wait for its update.
                if (pathDist == FlowField.Unreachable || (field.Complete && !field.Dirty))
                {
                    GiveUp(u, i);
                    return;
                }
                field.WantsMore = true;
            }
            else if (pathDist > 0 && pathDist < FlowField.Unreachable)
            {
                int d = field.NextDirection(node, x, z, out int via);
                if (via != pathDist && field.Dirty) field.Broken = true;
                if (d >= 0)
                {
                    Fix64 remaining = Fix64.FromInt(pathDist) / 10;
                    if (!chase && (remaining <= u.ArriveRadius[i] || (_settledNeighbour[i] && remaining <= u.ArriveRadius[i] * 3 / 2)))
                    {
                        EndOrder(u, i);
                        return;
                    }
                    // Head for the centre of the next node's column at full speed: it is only a waypoint.
                    _waypoint[i] = (z + WalkGraph.Dirs[d].Z) * g.SizeX + x + WalkGraph.Dirs[d].X;
                    Fix64 nx = Fix64.FromInt(x + WalkGraph.Dirs[d].X) + Fix64.Half - u.X[i];
                    Fix64 nz = Fix64.FromInt(z + WalkGraph.Dirs[d].Z) + Fix64.Half - u.Z[i];
                    Fix64 len = Fix64.Sqrt(nx * nx + nz * nz);
                    if (len > Fix64.Zero)
                    {
                        vx += nx * speed / len;
                        vz += nz * speed / len;
                    }
                    return;
                }
            }
        }

        // Straight at the goal: in the goal column, or no usable field here.
        Fix64 dx = Fix64.FromInt(u.OrderX[i]) + Fix64.Half - u.X[i];
        Fix64 dz = Fix64.FromInt(u.OrderZ[i]) + Fix64.Half - u.Z[i];
        Fix64 dist = Fix64.Sqrt(dx * dx + dz * dz);
        if (chase)
        {
            if (dist <= ChaseStop) return; // there: the combat system decides what next
        }
        else if (dist <= u.ArriveRadius[i] || (_settledNeighbour[i] && dist <= u.ArriveRadius[i] * 3 / 2))
        {
            EndOrder(u, i);
            return;
        }
        Fix64 step = Fix64.Min(speed, dist);
        vx += dx * step / dist;
        vz += dz * step / dist;
    }

    /// <summary>
    /// The share of last tick's slide a unit on ice keeps (see <see cref="BlockType.Ice"/>): the rest of its
    /// step is where it wants to go. So it takes about a second to reach full speed, swings wide on a turn,
    /// and slides on about a block and a half after it stops.
    /// </summary>
    public static readonly Fix64 IceKeep = Fix64.FromRatio(7, 8);
    /// <summary>A slide slower than this (blocks per tick, |x| + |z|) stops.</summary>
    public static readonly Fix64 SlideStop = Fix64.FromRatio(1, 64);

    /// <summary>Unit i stands on ice.</summary>
    public static bool OnIce(VoxelWorld w, UnitStore u, int i) =>
        u.Y[i] >= 1 && w.Get(u.X[i].FloorToInt(), u.Y[i] - 1, u.Z[i].FloorToInt()) == BlockType.Ice;

    /// <summary>A formation unit this close (blocks) to its place walks straight to it.</summary>
    public static readonly Fix64 FormationClose = Fix64.FromRatio(5, 2);
    /// <summary>Ticks in a row a unit keeping its formation place may be stuck before it finds its own way.</summary>
    public const int LooseAfter = 8;
    /// <summary>Ticks a formation unit that got stuck finds its own way before it tries keeping its place again.</summary>
    public const int LooseTicks = 40;
    /// <summary>A waypoint no column matches: the unit does not drop more than a level anywhere.</summary>
    private const int NoDrop = int.MaxValue;

    /// <summary>
    /// A unit on a formation move. All the formation's units share a flow field to the formation's middle
    /// (the order's column); each keeps its place relative to the middle by stepping the way the field leads
    /// from the point that place is offset from: it moves as if it were the middle, so the formation keeps
    /// its shape across open ground, at the pace of its slowest unit. It only does so while that step also
    /// takes it nearer the middle along its own way (#37): where keeping its place would lead it into a wall,
    /// round the wrong side of a gap or back the way it came, it follows the field from where it stands
    /// instead, at its own full speed so it catches up, and takes its place again once it can. Near the end
    /// (that point at the middle, or the unit about as near the middle as its place is) it walks straight to
    /// its place if the way there is clear; if not, it walks on to the middle first, and stops there if its
    /// place still cannot be reached straight from it.
    /// </summary>
    private void SteerFormation(UnitStore u, int i, Fix64 speed, Fix64 fullSpeed, ref Fix64 vx, ref Fix64 vz)
    {
        Fix64 sx = u.SlotX[i] - u.X[i], sz = u.SlotZ[i] - u.Z[i];
        Fix64 toSlot = Fix64.Sqrt(sx * sx + sz * sz);
        if (toSlot <= u.ArriveRadius[i] || (_settledNeighbour[i] && toSlot <= u.ArriveRadius[i] * 3 / 2))
        {
            EndOrder(u, i);
            return;
        }
        if (u.Field[i] != _cachedFieldId)
        {
            _cachedFieldId = u.Field[i];
            _cachedField = _sim.Paths.Get(_cachedFieldId);
        }
        if (toSlot <= FormationClose && ClearTo(u, i, u.SlotX[i], u.SlotZ[i])) goto straight;
        if (_cachedField is not { Ready: true } field) goto straight; // no way known yet: head for its place
        {
            var g = _sim.Walkable;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            int node = g.Node(x, z, u.Y[i]);
            int pathDist = node < 0 ? FlowField.Unknown : field.Distance(node);
            if (pathDist >= FlowField.Unreachable)
            {
                if (node < 0) goto straight; // between levels for a moment (falling): carry on
                if (pathDist == FlowField.Unreachable || (field.Complete && !field.Dirty))
                {
                    GiveUp(u, i);
                    return;
                }
                field.WantsMore = true;
                goto straight;
            }
            Fix64 ox = u.SlotX[i] - Fix64.FromInt(u.OrderX[i]) - Fix64.Half;
            Fix64 oz = u.SlotZ[i] - Fix64.FromInt(u.OrderZ[i]) - Fix64.Half;
            bool nearEnd = Fix64.FromInt(pathDist) / 10 <= Fix64.Sqrt(ox * ox + oz * oz) + Fix64.FromInt(2);
            // Its own way: the next column on its path to the middle.
            int dir = field.NextDirection(node, x, z, out int via);
            if (via != pathDist && field.Dirty) field.Broken = true;
            // Keep its place: step the way the field leads from where the middle would be, if that step is
            // also on its own way.
            if (u.Loose[i] == 0 && toSlot > FormationClose && !nearEnd)
            {
                Fix64 px = u.X[i] - ox, pz = u.Z[i] - oz;
                int mx = px.FloorToInt(), mz = pz.FloorToInt();
                int m = g.NearestNode(mx, mz, u.Y[i]);
                if (m >= 0 && Math.Abs(g.Level(m) - u.Y[i]) <= 1)
                {
                    int md = field.Distance(m);
                    if (md <= 10)
                    {
                        nearEnd = true; // the middle is there: time to take its place
                    }
                    else if (md < FlowField.Unreachable)
                    {
                        int d = field.NextDirection(m, mx, mz, out _);
                        int own = d < 0 ? -1 : g.Step(node, d);
                        Fix64 nx = Fix64.Zero, nz = Fix64.Zero;
                        if (d >= 0)
                        {
                            nx = Fix64.FromInt(mx + WalkGraph.Dirs[d].X) + Fix64.Half - px;
                            nz = Fix64.FromInt(mz + WalkGraph.Dirs[d].Z) + Fix64.Half - pz;
                        }
                        Fix64 len = Fix64.Sqrt(nx * nx + nz * nz);
                        // On its own way too: a step nearer the middle along its own path, no more than a
                        // right angle off the way its path goes from here.
                        if (own >= 0 && field.Distance(own) < pathDist && len > Fix64.Zero && dir >= 0
                            && WalkGraph.Dirs[d].X * WalkGraph.Dirs[dir].X + WalkGraph.Dirs[d].Z * WalkGraph.Dirs[dir].Z >= 0)
                        {
                            vx += nx * speed / len;
                            vz += nz * speed / len;
                            _waypoint[i] = g.Column(own); // a drop on its way down is fine; nowhere else
                            _keepingPlace[i] = true;
                            return;
                        }
                        // Keeping its place leads it off its way here: it goes its own way for a while rather than
                        // swinging between the two.
                        u.Loose[i] = LooseTicks;
                    }
                }
            }
            if (nearEnd && ClearTo(u, i, u.SlotX[i], u.SlotZ[i])) goto straight;
            if (pathDist == 0)
            {
                // At the middle, and no clear way from here to its place: it stops here.
                EndOrder(u, i);
                return;
            }
            // Its own way to the middle, at its own speed.
            if (dir < 0) goto straight;
            _waypoint[i] = (z + WalkGraph.Dirs[dir].Z) * g.SizeX + x + WalkGraph.Dirs[dir].X;
            Fix64 wx = Fix64.FromInt(x + WalkGraph.Dirs[dir].X) + Fix64.Half - u.X[i];
            Fix64 wz = Fix64.FromInt(z + WalkGraph.Dirs[dir].Z) + Fix64.Half - u.Z[i];
            Fix64 wl = Fix64.Sqrt(wx * wx + wz * wz);
            if (wl > Fix64.Zero)
            {
                vx += wx * fullSpeed / wl;
                vz += wz * fullSpeed / wl;
            }
            return;
        }
        straight:
        // Straight to its place.
        Fix64 step = Fix64.Min(speed, toSlot);
        vx += sx * step / toSlot;
        vz += sz * step / toSlot;
    }

    /// <summary>Longest straight walk (blocks) <see cref="ClearTo"/> checks.</summary>
    public const int ClearReach = 24;

    /// <summary>
    /// True if unit i can walk in a straight line from where it stands to (tx, tz): every column the line
    /// crosses is a step it can take (up one, or down one; corners as <see cref="TryMove"/> takes them), and
    /// none is shut to it. False past <see cref="ClearReach"/> blocks.
    /// </summary>
    private bool ClearTo(UnitStore u, int i, Fix64 tx, Fix64 tz)
    {
        var w = _sim.World;
        Fix64 dx = tx - u.X[i], dz = tz - u.Z[i];
        int steps = (int)((Fix64.Abs(dx) + Fix64.Abs(dz)) * 4).FloorToInt() + 1;
        if (steps > ClearReach * 8) return false;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt(), cy = u.Y[i];
        for (int k = 1; k <= steps; k++)
        {
            int nx = (u.X[i] + dx * k / steps).FloorToInt(), nz = (u.Z[i] + dz * k / steps).FloorToInt();
            if (nx == cx && nz == cz) continue;
            if (nx != cx && nz != cz
                && (!Walk.TryStep(w, cx, cz, cy, nx, cz, out _) || !Walk.TryStep(w, cx, cz, cy, cx, nz, out _)))
                return false;
            if (!Walk.TryStep(w, cx, cz, cy, nx, nz, out int ny) || ny < cy - 1 || Shut(w, GateSide(u, i), nx, ny, nz)) return false;
            (cx, cz, cy) = (nx, nz, ny);
        }
        return true;
    }

    /// <summary>How close (blocks) a chaser comes to the middle of its goal, or to the unit it chases.</summary>
    public static readonly Fix64 ChaseStop = Fix64.FromRatio(3, 10);
    /// <summary>A chaser this close (blocks, and a level) to the unit it chases heads straight for it.</summary>
    public static readonly Fix64 ChaseClose = Fix64.FromInt(2);

    /// <summary>Where the unit a chaser is after stands, if it is close enough to head straight for.</summary>
    private static bool CloseTarget(UnitStore u, int i, out Fix64 x, out Fix64 z)
    {
        x = z = Fix64.Zero;
        int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (t < 0 || Math.Abs(u.Y[t] - u.Y[i]) > 1) return false;
        x = u.X[t];
        z = u.Z[t];
        return Fix64.Abs(x - u.X[i]) <= ChaseClose && Fix64.Abs(z - u.Z[i]) <= ChaseClose;
    }

    /// <summary>
    /// A unit on top of a wall, gate or tower, with an order and no way on from up there (it is too high to
    /// step off), climbs down (and off any other building's roof, see <see cref="OffRoof"/>): it is set on the ground at the foot of the wall (see
    /// <see cref="Economy.EconomySystem.Foot"/>), on the side nearest to where it is going, and walks on from
    /// there. False if it stands on no wall, or the wall has no ground at its foot.
    /// </summary>
    private bool ClimbDown(UnitStore u, int i)
    {
        int x, z, y;
        if (_sim.Economy.WallUnder(i) is { } wall)
        {
            if (!_sim.Economy.Foot(wall, u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.OrderX[i], u.OrderZ[i], out x, out z, out y))
                return false;
        }
        else if (!OffRoof(u, i, out x, out z, out y)) return false;
        u.X[i] = Fix64.FromInt(x) + Fix64.Half;
        u.Z[i] = Fix64.FromInt(z) + Fix64.Half;
        u.Y[i] = y;
        u.Blocked[i] = 0;
        return true;
    }

    /// <summary>
    /// There is no way from where unit i stands to where it is going. Up on a wall it climbs down; on a ledge
    /// or in a hole it dropped into, it scrambles up out of it if the bank is low enough (see <see cref="ScrambleOut"/>);
    /// in a pit or hole it cannot walk out of, a worker or sapper digs its way out (see <see cref="CombatSystem.DigOut"/>);
    /// otherwise it stops.
    /// </summary>
    private void GiveUp(UnitStore u, int i)
    {
        if (ClimbDown(u, i) || ScrambleOut(u, i)) return;
        var field = _sim.Paths.Get(u.Field[i]);
        bool chase = u.Order[i] == UnitOrder.Chase;
        var combat = u.Combat[i];
        int patrol = u.PatrolState[i];
        EndOrder(u, i);
        if (_sim.Combat.DigOut(i) || chase || field == null || field.Fallback) return;
        // Somewhere it cannot get to (a cliff top, across deep water, up a tree): it goes as near as it can.
        if (field.FallbackNode < 0) field.FallbackNode = NearestReachable(u, i, field.GoalX, field.GoalY, field.GoalZ);
        int n = field.FallbackNode;
        if (n < 0) return;
        var g = _sim.Walkable;
        int x = g.ColumnX(n), z = g.ColumnZ(n);
        Fix64 dx = Fix64.FromInt(x) + Fix64.Half - u.X[i], dz = Fix64.FromInt(z) + Fix64.Half - u.Z[i];
        if (Fix64.Sqrt(dx * dx + dz * dz) <= u.ArriveRadius[i] + Fix64.One) return; // already about as near as it gets
        var near = _sim.Paths.Request(x, z, g.Level(n), GateSide(u, i));
        near.Fallback = true;
        // A formation that cannot get to its places gathers there as a crowd does (see Simulation.ApplyMove).
        if (u.Formation[i])
        {
            u.ClearFormation(i);
            var crowd = Fix64.FromRatio(3, 10) + (Fix64.Sqrt(Fix64.FromInt(Math.Max(1, field.Users))) - Fix64.One) * Fix64.FromRatio(55, 100);
            u.ArriveRadius[i] = Fix64.Max(u.ArriveRadius[i], crowd);
        }
        u.Order[i] = UnitOrder.Move;
        u.OrderX[i] = x;
        u.OrderZ[i] = z;
        u.Field[i] = near.Id;
        u.Blocked[i] = 0;
        // An attack-move or patrol carries on, to the new goal.
        u.Combat[i] = combat;
        u.PatrolState[i] = patrol;
    }

    /// <summary>Most nodes searched for the nearest reachable place to a goal a unit cannot get to.</summary>
    public const int NearestSearchLimit = 40_000;
    /// <summary>Traps (see <see cref="TrapLimit"/>) ruled out in turn before a unit going as near as it can stays put.</summary>
    public const int TrapTries = 8;
    private ulong[] _seen = Array.Empty<ulong>();
    // The search's nodes: every node it found, in the order it found them (to clear their bits), and the ones it
    // took off the queue, nearest the goal first as it went.
    private int[] _open = Array.Empty<int>();
    private long[] _taken = Array.Empty<long>();
    // The queue: (score << NodeBits) | node, smallest first (ties to the lowest node).
    private readonly KeyHeap _nearQueue = new();
    private const int NodeBits = 26; // 2048 x 2048 columns x 4 levels is 2^24 nodes

    /// <summary>How near node a of graph g is to the goal (gx, gy, gz): across first, then in height.</summary>
    private static long NearScore(WalkGraph g, int a, int gx, int gy, int gz)
    {
        int col = g.Column(a), az = col / g.SizeX, ax = col - az * g.SizeX;
        long dx = ax - gx, dz = az - gz, dy = g.Level(a) - gy;
        return (dx * dx + dz * dz) * 1024 + Math.Abs(dy);
    }

    /// <summary>
    /// The node unit i can walk to that is nearest to the goal (across first, then in height; ties to the
    /// lowest node number), searching at most <see cref="NearestSearchLimit"/> nodes; -1 if it stands nowhere.
    /// Every unit searches nearest the goal first (#593): a breadth-first search spent its nodes all round the
    /// unit, so one far off whose way bent round a ravine stopped where the nodes ran out, well short of where it could
    /// get to. Computer players' and the wild's units do too since #599: their marches and raids now get there whole in
    /// one go, not in hops.
    /// </summary>
    private int NearestReachable(UnitStore u, int i, int gx, int gy, int gz)
    {
        var g = _sim.Walkable;
        int start = g.Node(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.Y[i]);
        if (start < 0) return -1;
        // One bit a node: a big map's few million nodes fit in half a megabyte, which stays in cache.
        int words = (g.NodeCount + 63) >> 6;
        if (_seen.Length < words) _seen = new ulong[words]; // all clear: each search clears the bits it set
        var seen = _seen;
        var open = _open;
        if (open.Length == 0) open = _open = new int[1024];
        if (_taken.Length < NearestSearchLimit) _taken = new long[NearestSearchLimit];
        var taken = _taken;
        var queue = _nearQueue;
        queue.Clear();
        int tail = 0;
        open[tail++] = start;
        seen[start >> 6] |= 1UL << start;
        queue.Push((NearScore(g, start, gx, gy, gz) << NodeBits) | (uint)start);
        int visited = 0;
        Span<int> offsets = stackalloc int[8];
        for (int d = 0; d < 8; d++) offsets[d] = g.StepOffset(d);
        var w = _sim.World;
        int side = GateSide(u, i);
        while (queue.Count > 0 && visited < NearestSearchLimit)
        {
            long key = queue.Pop();
            int a = (int)(key & ((1L << NodeBits) - 1));
            taken[visited++] = key; // its score and the node, as it was queued
            if (tail + 8 > open.Length)
            {
                Array.Resize(ref open, open.Length * 2);
                _open = open;
            }
            uint edges = g.Edges(a);
            int slot0 = a & ~(WalkGraph.MaxLevels - 1);
            for (int d = 0; d < 8; d++, edges >>= 3)
            {
                if ((edges & 4) == 0) continue;
                int b = slot0 + offsets[d] + (int)(edges & 3); // g.Step(a, d)
                ulong bit = 1UL << b;
                if ((seen[b >> 6] & bit) != 0) continue;
                seen[b >> 6] |= bit;
                open[tail++] = b;
                // Not through someone else's gate, shut to it: what lies beyond is no nearer place it can get to. Before, a
                // unit sent from afar at a town inside a wall found the way in through its gate, took a place in there as
                // the nearest, and stood where it was (issue #614).
                // (Its column and level worked out once, for the gate and for how near it is: see NearScore.)
                int col = b >> WalkGraph.LevelBits, bz = col / g.SizeX, bx = col - bz * g.SizeX, by = g.Level(b);
                if (Shut(w, side, bx, by, bz)) continue;
                long ddx = bx - gx, ddz = bz - gz;
                queue.Push((((ddx * ddx + ddz * ddz) * 1024 + Math.Abs(by - gy)) << NodeBits) | (uint)b);
            }
        }
        queue.Clear();
        // Clear the bits this search set (every node it saw is in open), not the whole map's: this runs for
        // every unit giving up on its way, and a big map's bits are a few hundred kilobytes.
        for (int k = 0; k < tail; k++) seen[open[k] >> 6] = 0;
        // The nearest of them, but not on a ledge or in a hole it could not walk out of again (#319): a few tries,
        // each ruling out the whole trap the last one was in, then it stays where it is.
        bool startTrapped = !OutInTheOpen(start, _beyond);
        _notOut.Clear();
        for (int attempt = 0; attempt < TrapTries; attempt++)
        {
            // The least key is the least score, ties to the lowest node (a key is the score over the node: see above).
            long bestKey = long.MaxValue;
            bool skip = _notOut.Count > 0;
            for (int k = 0; k < visited; k++)
            {
                long key = taken[k];
                if (key >= bestKey || skip && _notOut.Contains((int)(key & ((1L << NodeBits) - 1)))) continue;
                bestKey = key;
            }
            int best = bestKey == long.MaxValue ? -1 : (int)(bestKey & ((1L << NodeBits) - 1));
            if (best < 0 || WalksBackFrom(best, startTrapped, _notOut)) return best;
        }
        return start;
    }

    /// <summary>Nodes found by the last pocket check (see <see cref="OffRoof"/>).</summary>
    private readonly System.Collections.Generic.HashSet<int> _reach = new();

    /// <summary>
    /// A unit stuck on the roof of some other building (a house, a hall: it got shoved up there, or was there
    /// when it was built) climbs down too: to the ground beside the building nearest to where it is going,
    /// somewhere it can walk on from. False if it is not on a building, or there is no such ground.
    /// </summary>
    private bool OffRoof(UnitStore u, int i, out int sx, out int sz, out int sy)
    {
        sx = sz = sy = -1;
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        if (_sim.Buildings.At(ux, u.Y[i] - 1, uz) is not { } b) return false;
        var g = _sim.Walkable;
        long best = long.MaxValue;
        for (int cz = b.Z - 1; cz <= b.MaxZ + 1; cz++)
        for (int cx = b.X - 1; cx <= b.MaxX + 1; cx++)
        {
            if (b.Covers(cx, cz)) continue;
            long dx = cx - u.OrderX[i], dz = cz - u.OrderZ[i], score = dx * dx + dz * dz;
            if (score >= best) continue;
            int y = Walk.NearestStandLevel(_sim.World, cx, cz, b.Y, 2);
            int n = y < 0 ? -1 : g.Node(cx, cz, y);
            if (n < 0 || !g.ReachesMoreThan(n, PathService.PocketLimit, _reach)) continue;
            best = score;
            (sx, sz, sy) = (cx, cz, y);
        }
        return best != long.MaxValue;
    }

    private static void EndOrder(UnitStore u, int i)
    {
        // The end of an attack-move's walk (arrived, or no way on) is the end of the attack-move; on a patrol it turns
        // round (see CombatSystem). Not the end of a skirmisher's step back, which keeps its orders (CombatSystem.BattleSense.cs).
        bool kite = u.Kite[i] > 0;
        if (!kite && u.Order[i] == UnitOrder.Move && u.Combat[i] == CombatOrder.AttackMove) u.Combat[i] = CombatOrder.Auto;
        if (!kite && u.Order[i] == UnitOrder.Move && u.Combat[i] == CombatOrder.Patrol) u.PatrolState[i] |= 1;
        u.Kite[i] = 0;
        u.Order[i] = UnitOrder.Idle;
        u.Blocked[i] = 0;
        u.Field[i] = 0;
    }

    /// <summary>Neighbour columns visited from each unit, so every pair of nearby units is handled once.</summary>
    private static readonly (int X, int Z)[] ForwardColumns = { (1, 0), (-1, 1), (0, 1), (1, 1) };

    /// <summary>
    /// Separation pushes for every unit from current positions. Each pair of nearby units is visited once
    /// and both get their (opposite) push, which halves the square roots compared with a per-unit scan.
    /// Pushes are sums of exact fixed-point values, so the visiting order cannot change the result.
    /// </summary>
    private void ComputeSeparation(UnitStore u)
    {
        Array.Clear(_pushX, 0, u.Count);
        Array.Clear(_pushZ, 0, u.Count);
        Array.Clear(_settledNeighbour, 0, u.Count);
        Array.Clear(_neighbours, 0, u.Count);
        Array.Clear(_braced, 0, u.Count);
        _anyBraced = false;
        foreach (var l in _sim.Economy.Ladders)
        {
            if (l.Tower == 0) continue;
            int t = u.IndexOf(l.Tower);
            if (t < 0) continue;
            _braced[t] = true;
            _anyBraced = true;
        }
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Delving[i] || u.Engulfed[i] != 0 || u.Clutched[i] != 0 || u.Plunge[i] > 0) continue; // up in talons or falling (CombatSystem.Talons.cs), under the ground (MonsterSystem.Burrows.cs), or inside an ooze
            // Units later in the same column, then every unit in the four forward columns. A unit that
            // already has its fill of neighbours stops looking, so a pile costs time linear in its size.
            for (int j = _grid.Next(i); j >= 0 && _neighbours[i] < MaxNeighbours; j = _grid.Next(j)) Separate(u, i, j);
            int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
            foreach (var (ox, oz) in ForwardColumns)
                for (int j = _grid.First(cx + ox, cz + oz); j >= 0 && _neighbours[i] < MaxNeighbours; j = _grid.Next(j))
                    Separate(u, i, j);
        }
        for (int i = 0; i < u.Count; i++)
        {
            _pushX[i] = Fix64.Clamp(_pushX[i], -MaxPush, MaxPush);
            _pushZ[i] = Fix64.Clamp(_pushZ[i], -MaxPush, MaxPush);
        }
    }

    private void Separate(UnitStore u, int i, int j)
    {
        if (Math.Abs(u.Y[j] - u.Y[i]) > 1) return;
        if (_anyBraced && (_braced[i] || _braced[j])) return; // a siege tower with its bridge down stands fast
        Fix64 r = SeparationRadius;
        Fix64 dx = u.X[i] - u.X[j], dz = u.Z[i] - u.Z[j];
        if (Fix64.Abs(dx) >= r || Fix64.Abs(dz) >= r) return;
        Fix64 d2 = dx * dx + dz * dz;
        if (d2 >= r * r) return;
        _neighbours[i]++;
        if (_neighbours[j] < MaxNeighbours) _neighbours[j]++;
        if (u.Group[i] != 0 && u.Group[j] == u.Group[i])
        {
            if (u.Order[j] == UnitOrder.Idle) _settledNeighbour[i] = true;
            if (u.Order[i] == UnitOrder.Idle) _settledNeighbour[j] = true;
        }
        Fix64 d = Fix64.Sqrt(d2);
        if (d == Fix64.Zero)
        {
            // Exactly on top of each other: split them by id so the result does not depend on order.
            Fix64 split = u.Id[i] < u.Id[j] ? -MaxPush : MaxPush;
            _pushX[i] += split;
            _pushX[j] -= split;
            return;
        }
        // Push proportional to overlap, (r - d) / 2 along the line between them. A moving unit pushing
        // into an idle one is only pushed back half as hard, so marching units shove idle ones aside.
        Fix64 k = (r - d) / (d * 2);
        Fix64 px = dx * k, pz = dz * k;
        bool iMoving = u.Order[i] != UnitOrder.Idle, jMoving = u.Order[j] != UnitOrder.Idle;
        if (iMoving && !jMoving) { _pushX[i] += px / 2; _pushZ[i] += pz / 2; }
        else { _pushX[i] += px; _pushZ[i] += pz; }
        if (jMoving && !iMoving) { _pushX[j] -= px / 2; _pushZ[j] -= pz / 2; }
        else { _pushX[j] -= px; _pushZ[j] -= pz; }
    }

    /// <summary>
    /// Moves a unit by (vx, vz) if the terrain allows it. Returns false if it could not move. A unit following
    /// its path (<paramref name="waypoint"/>, the column it heads for, or -1) does not drop more than a level
    /// into any other column, so cutting a corner along the rim of a pit does not land it in the pit. Another
    /// player's gate is shut to it, as is cutting a corner past one.
    /// </summary>
    private bool TryMove(VoxelWorld w, UnitStore u, int i, Fix64 vx, Fix64 vz, int waypoint)
    {
        if (vx == Fix64.Zero && vz == Fix64.Zero) return false;
        Fix64 nx = u.X[i] + vx, nz = u.Z[i] + vz;
        // Stay inside the world.
        if (nx < Fix64.Zero || nz < Fix64.Zero || nx >= Fix64.FromInt(w.SizeX) || nz >= Fix64.FromInt(w.SizeZ)) return false;
        int cx = u.X[i].FloorToInt(), cz = u.Z[i].FloorToInt();
        int tx = nx.FloorToInt(), tz = nz.FloorToInt();
        int ny = u.Y[i];
        if (tx != cx || tz != cz)
        {
            if (tx != cx && tz != cz)
            {
                // Diagonal: both side cells must be enterable too, so units cannot squeeze between corners.
                if (!Walk.TryStep(w, cx, cz, u.Y[i], tx, cz, out int sy) || !Walk.TryStep(w, cx, cz, u.Y[i], cx, tz, out int sy2))
                    return false;
                if (Shut(w, GateSide(u, i), tx, sy, cz) || Shut(w, GateSide(u, i), cx, sy2, tz)) return false;
            }
            if (!Walk.TryStep(w, cx, cz, u.Y[i], tx, tz, out ny)) return false;
            if (Shut(w, GateSide(u, i), tx, ny, tz)) return false;
            if (waypoint >= 0 && ny < u.Y[i] - 1 && tz * w.SizeX + tx != waypoint) return false;
        }
        u.X[i] = nx;
        u.Z[i] = nz;
        u.Y[i] = ny;
        return true;
    }

    /// <summary>
    /// The side whose gates let unit i through: its owner's, or for a skinchanger in disguise the side whose worker it
    /// looks like (the gatekeeper takes it for one of theirs; MonsterSystem.Skinchangers.cs).
    /// </summary>
    internal static int GateSide(UnitStore u, int i) => u.Guise[i] != 0 ? u.Guise[i] - 1 : u.Owner[i];

    /// <summary>True if standing at level y of column (x, z) puts a unit of the player in someone else's gate.</summary>
    private bool Shut(VoxelWorld w, int player, int x, int y, int z)
    {
        if (w.Get(x, y, z) != BlockType.Gate && w.Get(x, y + 1, z) != BlockType.Gate) return false;
        int owner = _sim.Buildings.GateOwner(x, z);
        return owner >= 0 && owner != player;
    }

    /// <summary>Falls if the ground was removed; climbs out if a block was placed into the unit.</summary>
    private static void Settle(VoxelWorld w, UnitStore u, int i)
    {
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt(), y = u.Y[i];
        if (Walk.CanStand(w, x, y, z)) return;
        if (Walk.Passable(w.Get(x, y, z)) && Walk.Headroom(w.Get(x, y + 1, z)))
        {
            // Ground gone: fall to the next floor (one block per tick looks like falling).
            if (y > 1 && Walk.Passable(w.Get(x, y - 1, z))) u.Y[i] = y - 1;
            return;
        }
        // Something is in the unit's space: move up to the nearest free level above.
        int up = -1;
        for (int d = 1; d <= 4 && up < 0; d++)
            if (Walk.CanStand(w, x, y + d, z)) up = y + d;
        if (up >= 0) u.Y[i] = up;
    }
}
