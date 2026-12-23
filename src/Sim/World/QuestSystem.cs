using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>One of the quests given out in the wild (see <see cref="QuestSystem.Quests"/>).</summary>
public sealed class Quest
{
    /// <summary>Position in <see cref="QuestSystem.Quests"/>.</summary>
    public int Index { get; init; }
    /// <summary>What it asks, its words and its reward.</summary>
    public required QuestDef Def { get; init; }
    /// <summary>Where the giver stands (the column a unit hears them out by), and the level of the ground there.</summary>
    public int X { get; init; }
    public int Y { get; init; }
    public int Z { get; init; }
    /// <summary>
    /// The lair the quest is about: for a lair quest the one to clear, for a caravan or relic quest the den of the
    /// pack that guards the goal.
    /// </summary>
    public int Lair { get; init; }
    /// <summary>
    /// The goal at the start: the lair's den, the stranded wagon (where a unit must stand) or where the relic was left.
    /// </summary>
    public int GoalX { get; init; }
    public int GoalY { get; init; }
    public int GoalZ { get; init; }
    /// <summary>The player who finished it first, or -1.</summary>
    public int DoneBy { get; internal set; } = -1;
    /// <summary>The tick it was finished, or -1.</summary>
    public long DoneAt { get; internal set; } = -1;
    /// <summary>It can no longer be done by anyone (the lair was cleared by someone who had not taken it, the relic is gone).</summary>
    public bool Failed { get; internal set; }
    /// <summary>The tick each player took it, or -1 for one who has not.</summary>
    internal readonly long[] TakenAt = Filled(-1);
    /// <summary>Ticks each player's units have stood by the giver hearing it out (of <see cref="QuestSystem.TalkTicks"/>).</summary>
    internal readonly int[] Talk = new int[Simulation.WildPlayer + 1];
    /// <summary>A caravan quest: ticks each player's units have stood at the wagon once the beasts are gone (of <see cref="QuestSystem.RescueTicks"/>).</summary>
    internal readonly int[] Rescue = new int[Simulation.WildPlayer + 1];

    private static long[] Filled(long v)
    {
        var a = new long[Simulation.WildPlayer + 1];
        Array.Fill(a, v);
        return a;
    }

    /// <summary>Nobody has finished it, and it can still be done.</summary>
    public bool Open => DoneBy < 0 && !Failed;
    /// <summary>The player took it (finished or not).</summary>
    public bool Has(int player) => player >= 0 && player <= Simulation.WildPlayer && TakenAt[player] >= 0;
    /// <summary>The tick the player took it, or -1.</summary>
    public long Taken(int player) => player >= 0 && player <= Simulation.WildPlayer ? TakenAt[player] : -1;
    /// <summary>The way from the giver to the goal, as a compass point ("north-east").</summary>
    public string Way => QuestSystem.Way(GoalX - X, GoalZ - Z);
    /// <summary>The giver's story with the way to the goal filled in.</summary>
    public string Story => Def.Story.Replace("{way}", Way);
}

/// <summary>
/// Quests out in the wild: people met in the open country (a shepherd, a merchant's daughter, the last warden) who
/// ask for something done, each with a few lines of story, a goal and a reward (<c>data/quests.json</c>,
/// <see cref="QuestDef"/>). A usual match puts <see cref="GiversPer512"/> givers for every 512 by 512 blocks of map on
/// open ground, away from the starts (<see cref="Place"/>), each with one quest, dealt in an order shuffled by the
/// map's seed (a quest whose goal cannot be found on the map gives way to the next).
///
/// A player takes a quest by having a unit stand by its giver (within <see cref="Reach"/>) for
/// <see cref="TalkTicks"/>; the talk done stays with the player. Any number of players can take the same quest; the
/// first to finish it gets the reward, once a match, and the others are told it is gone. The goals:
/// <list type="bullet">
/// <item>Lair: the giver's nearest lair of the quest's <see cref="QuestDef.Beasts"/>, within <see cref="LairRange"/>,
/// on the surface. Done when it is cleared by a player who took the quest; cleared by anyone else, the quest is gone.</item>
/// <item>Caravan: a stranded wagon out in the wild, <see cref="MinGoal"/> to <see cref="MaxGoal"/> columns from the
/// giver, with a den of the quest's <see cref="QuestDef.Guards"/> and its usual pack beside it. Once that pack is gone
/// (killed, or beaten and tamed), a unit of a player who took the quest standing at the wagon for
/// <see cref="RescueTicks"/> rescues it.</item>
/// <item>Relic: the quest's <see cref="QuestDef.Relic"/> lies out in the wild as a caravan's wagon does, by a den of
/// guards. A fighting unit takes it up as any dropped relic; done when a unit of a player who took the quest bears it
/// to the giver (it keeps it). If the relic is gone from the match (its bearer taken off the map with it), so is the quest.</item>
/// </list>
/// The reward: the quest's goods into the player's storage nearest the giver, and its <see cref="QuestDef.Joins"/>
/// (their own faction's) standing round the giver. All numbers are first guesses for playtesting.
/// </summary>
public sealed class QuestSystem
{
    /// <summary>Givers for every 512 by 512 blocks of map.</summary>
    public const int GiversPer512 = 3;
    /// <summary>Smallest map (blocks across) that has givers: test and scripted maps have none.</summary>
    public const int MinMapSize = 256;
    /// <summary>Nearest a giver is to a start (columns).</summary>
    public const int StartGap = 72;
    /// <summary>Nearest a giver is to another giver (columns).</summary>
    public const int GiverGap = 100;
    /// <summary>Nearest a giver or a quest's goal is to a lair, a herd, a town, a ruin or a lost band (columns).</summary>
    public const int FeatureGap = 24;
    /// <summary>Farthest a lair quest's lair is from its giver (columns).</summary>
    public const int LairRange = 200;
    /// <summary>Nearest a lair quest's lair is to its giver (columns).</summary>
    public const int LairNearest = 24;
    /// <summary>Nearest and farthest a caravan's wagon or a relic is from its giver (columns).</summary>
    public const int MinGoal = 48, MaxGoal = 120;
    /// <summary>Nearest a caravan's wagon or a relic is to a start (columns).</summary>
    public const int GoalStartGap = 96;
    /// <summary>Columns from the guards' den to the wagon, and to the relic.</summary>
    public const int WagonOffset = 4, RelicOffset = 2;
    /// <summary>Ticks a player's unit stands by a giver to take their quest: 3 seconds.</summary>
    public const int TalkTicks = 3 * Simulation.TicksPerSecond;
    /// <summary>Ticks a player's unit stands at the wagon, once its beasts are gone, to rescue the caravan: 4 seconds.</summary>
    public const int RescueTicks = 4 * Simulation.TicksPerSecond;
    /// <summary>Columns from the giver (or the wagon) within which a unit counts as standing by them.</summary>
    public const int Reach = 3;
    /// <summary>Levels above or below a unit may stand.</summary>
    public const int ReachHeight = 2;
    /// <summary>Ticks between looks at who stands where (the talk and rescue grow by this much at each).</summary>
    public const int Every = 5;
    /// <summary>Columns of open, fairly level ground round a giver on each side.</summary>
    public const int SpotHalf = 1;
    private const int Tries = 400;

    private readonly Simulation _sim;
    private readonly List<Quest> _quests = new();
    // Scratch: the players with a unit by the spot being looked at.
    private readonly bool[] _near = new bool[Simulation.WildPlayer + 1];

    public QuestSystem(Simulation sim) => _sim = sim;

    private UnitStore U => _sim.Units;

    /// <summary>The map's quests, in the order their givers were placed.</summary>
    public IReadOnlyList<Quest> Quests => _quests;

    /// <summary>The open quest whose giver stands at column (x, z) (within a column), or null.</summary>
    public Quest? At(int x, int z)
    {
        foreach (var q in _quests)
            if (q.Open && Math.Abs(x - q.X) <= SpotHalf + 1 && Math.Abs(z - q.Z) <= SpotHalf + 1) return q;
        return null;
    }

    /// <summary>Ticks the player's units have spent hearing the quest out, of <see cref="TalkTicks"/>.</summary>
    public int TalkProgress(int player, Quest q) => player >= 0 && player <= Simulation.WildPlayer ? q.Talk[player] : 0;

    /// <summary>A caravan quest: ticks the player's units have stood at the wagon once its beasts are gone, of <see cref="RescueTicks"/>.</summary>
    public int RescueProgress(int player, Quest q) => player >= 0 && player <= Simulation.WildPlayer ? q.Rescue[player] : 0;

    /// <summary>The lair the quest is about (see <see cref="Quest.Lair"/>), or null if it is gone.</summary>
    public Lair? LairOf(Quest q) => _sim.Monsters.GetLair(q.Lair);

    /// <summary>True if the lair is the den a caravan or relic quest put by its goal (not one of the map's own).</summary>
    public bool IsGuardDen(Lair lair)
    {
        foreach (var q in _quests)
            if (q.Def.Kind != QuestKind.Lair && q.Lair == lair.Id) return true;
        return false;
    }

    /// <summary>A caravan or relic quest: the pack guarding the goal is gone (killed, or beaten and tamed).</summary>
    public bool GuardsGone(Quest q) => LairOf(q) is not { } lair || lair.Cleared;

    /// <summary>
    /// Where the quest's goal is now, for its marker: the lair's den, the wagon, or the relic (where it lies, or its
    /// bearer); for a relic a player's own unit bears, the giver it goes back to.
    /// </summary>
    public (int X, int Y, int Z) Goal(Quest q, int player)
    {
        if (q.Def.Kind != QuestKind.Relic || q.Def.Relic is not { } relic) return (q.GoalX, q.GoalY, q.GoalZ);
        int i = Bearer(relic);
        var u = U;
        if (i >= 0) return u.Owner[i] == player ? (q.X, q.Y, q.Z) : (u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt());
        foreach (var item in _sim.Items.Items)
            if (item.Relic == relic) return (item.X, item.Y, item.Z);
        return (q.GoalX, q.GoalY, q.GoalZ);
    }

    /// <summary>The unit (index) bearing the relic, or -1.</summary>
    public int Bearer(RelicDef relic)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Relic[i] == relic.Index + 1 && u.Hp[i] > 0) return i;
        return -1;
    }

    /// <summary>The way along (dx, dz) as a compass point: north is toward the map's top edge (smaller z).</summary>
    public static string Way(int dx, int dz)
    {
        if (dx == 0 && dz == 0) return "here";
        // Each of the eight points covers the directions within 22.5 degrees of it: tan(22.5) is about 5/12.
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        string ns = dz < 0 ? "north" : "south", ew = dx > 0 ? "east" : "west";
        if (12L * ax <= 5L * az) return ns;
        if (12L * az <= 5L * ax) return ew;
        return ns + "-" + ew;
    }

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211UL; }
        Mix(_quests.Count);
        foreach (var q in _quests)
        {
            Mix(q.X); Mix(q.Y); Mix(q.Z); Mix(q.Def.Index); Mix(q.Lair); Mix(q.GoalX); Mix(q.GoalY); Mix(q.GoalZ);
            Mix(q.DoneBy); Mix(q.DoneAt); Mix(q.Failed ? 1 : 0);
            foreach (long t in q.TakenAt) Mix(t);
            foreach (int t in q.Talk) Mix(t);
            foreach (int t in q.Rescue) Mix(t);
        }
        return h;
    }

    // --- Setup -------------------------------------------------------------------------------------

    /// <summary>
    /// Match setup (the usual start, last of the wild's features, so the others are where they would be without
    /// quests): <see cref="GiversPer512"/> givers for every 512 by 512 blocks of map, on open dry ground at least
    /// <see cref="StartGap"/> from every start, <see cref="GiverGap"/> from each other and <see cref="FeatureGap"/> from
    /// the lairs, herds, towns, ruins and lost bands. Each is dealt the next quest whose goal can be found from there
    /// (see <see cref="Add"/>). The spots and the order of the quests come from a random stream of their own; once
    /// every quest is out, none is dealt twice. A map smaller than <see cref="MinMapSize"/> across has none. Returns the
    /// quests placed.
    /// </summary>
    public List<Quest> Place()
    {
        var placed = new List<Quest>();
        var world = _sim.World;
        if (_sim.Content.Quests.Count == 0 || world.SizeX < MinMapSize || world.SizeZ < MinMapSize) return placed;
        var defs = new List<QuestDef>(_sim.Content.Quests);
        var rng = new DeterministicRandom(_sim.Map.Seed ^ 0x9E57C0DE5UL);
        for (int k = defs.Count - 1; k > 0; k--)
        {
            int j = rng.Range(0, k + 1);
            (defs[k], defs[j]) = (defs[j], defs[k]);
        }
        int want = (int)((long)GiversPer512 * world.SizeX * world.SizeZ / (512L * 512L));
        for (int t = 0; t < want * Tries && placed.Count < want && defs.Count > 0; t++)
        {
            int x = rng.Range(SpotHalf + 8, world.SizeX - SpotHalf - 8), z = rng.Range(SpotHalf + 8, world.SizeZ - SpotHalf - 8);
            if (!GiverFits(x, z, out int y)) continue;
            for (int k = 0; k < defs.Count; k++)
            {
                if (Add(x, y, z, defs[k], rng.NextULong()) is not { } q) continue;
                placed.Add(q);
                defs.RemoveAt(k);
                break;
            }
        }
        return placed;
    }

    /// <summary>
    /// Puts a giver of the quest at (x, z), standing at level y, and finds or makes its goal: for a lair quest the
    /// nearest surface lair of its beasts, from <see cref="LairNearest"/> to <see cref="LairRange"/> columns away, that
    /// no other quest asks for; for a caravan or relic quest a spot <see cref="MinGoal"/> to <see cref="MaxGoal"/> away
    /// (tried in turn from the salt) where its guards can make a den, with the wagon or the relic beside it. Null, and
    /// nothing placed, if there is none.
    /// </summary>
    public Quest? Add(int x, int y, int z, QuestDef def, ulong salt = 0)
    {
        if (def.Kind == QuestKind.Lair)
        {
            Lair? best = null;
            long bestD = long.MaxValue;
            foreach (var lair in _sim.Monsters.Lairs)
            {
                if (lair.Cleared || Array.IndexOf(def.Beasts, lair.Monster) < 0 || Asked(lair.Id)) continue;
                long d = IntMath.Distance(x, z, lair.X, lair.Z);
                if (d < LairNearest || d > LairRange || d >= bestD) continue;
                int ground = Walk.GroundLevel(_sim.World, lair.X, lair.Z);
                if (ground < 0 || lair.Y < ground - 3) continue; // a cave's lair: not one to send people to from up here
                best = lair;
                bestD = d;
            }
            if (best == null) return null;
            return Added(new Quest { Index = _quests.Count, Def = def, X = x, Y = y, Z = z, Lair = best.Id, GoalX = best.X, GoalY = best.Y, GoalZ = best.Z });
        }
        if (def.Guards == null) return null;
        var rng = new DeterministicRandom(_sim.Map.Seed ^ salt ^ 0x5A17C0FFEEUL);
        for (int t = 0; t < Tries; t++)
        {
            int gx = x + rng.Range(-MaxGoal, MaxGoal + 1), gz = z + rng.Range(-MaxGoal, MaxGoal + 1);
            int dist = IntMath.Distance(x, z, gx, gz);
            if (dist < MinGoal || dist > MaxGoal) continue;
            if (!GoalFits(gx, gz)) continue;
            var lair = _sim.Monsters.Place(def.Guards, gx, gz);
            if (lair == null) continue;
            int ox = gx + (def.Kind == QuestKind.Caravan ? WagonOffset : RelicOffset);
            int oy = Walk.NearestStandLevel(_sim.World, ox, gz, lair.Y, ReachHeight);
            if (oy < 0) oy = lair.Y;
            if (def.Kind == QuestKind.Relic && def.Relic != null) _sim.Items.Drop(def.Relic, ox, oy, gz, Simulation.WildPlayer);
            return Added(new Quest { Index = _quests.Count, Def = def, X = x, Y = y, Z = z, Lair = lair.Id, GoalX = ox, GoalY = oy, GoalZ = gz });
        }
        return null;
    }

    private Quest Added(Quest q)
    {
        _quests.Add(q);
        return q;
    }

    private bool Asked(int lair)
    {
        foreach (var q in _quests)
            if (q.Def.Kind == QuestKind.Lair && q.Lair == lair) return true;
        return false;
    }

    private bool NearFeature(int x, int z, int gap)
    {
        var map = _sim.Map;
        foreach (var r in map.Ruins)
            if (IntMath.Distance(x, z, r.X, r.Z) < gap) return true;
        foreach (var l in _sim.Monsters.Lairs)
            if (IntMath.Distance(x, z, l.X, l.Z) < gap) return true;
        foreach (var l in _sim.Monsters.Herds)
            if (IntMath.Distance(x, z, l.X, l.Z) < gap) return true;
        foreach (var town in _sim.Cities.Towns)
            if (IntMath.Distance(x, z, town.X, town.Z) < gap) return true;
        foreach (var b in _sim.Bands.Bands)
            if (IntMath.Distance(x, z, b.X, b.Z) < gap) return true;
        foreach (var q in _quests)
            if (IntMath.Distance(x, z, q.X, q.Z) < gap || IntMath.Distance(x, z, q.GoalX, q.GoalZ) < gap) return true;
        return false;
    }

    private bool GoalFits(int x, int z)
    {
        var w = _sim.World;
        if (x < 8 || z < 8 || x >= w.SizeX - 8 || z >= w.SizeZ - 8) return false;
        if (!_sim.Monsters.FleeDenFits(x, z, GoalStartGap) || NearFeature(x, z, FeatureGap)) return false;
        if (_sim.Awakening && _sim.DarkPower.Corrupt(x, z)) return false;
        int g = Walk.GroundLevel(w, x, z);
        // The wagon (or the relic) beside the den on ground a unit can reach from the den's.
        int o = Walk.NearestStandLevel(w, x + WagonOffset, z, g, 1);
        return o >= 0 && w.Get(x + WagonOffset, o - 1, z) is not (BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand);
    }

    private bool GiverFits(int x, int z, out int y)
    {
        y = -1;
        var map = _sim.Map;
        if (map.BiomeAt(x, z) is not (Biome.Grassland or Biome.Forest or Biome.Hills)) return false;
        foreach (var s in map.Starts)
            if (IntMath.Distance(x, z, s.X, s.Z) < StartGap) return false;
        foreach (var q in _quests)
            if (IntMath.Distance(x, z, q.X, q.Z) < GiverGap) return false;
        if (NearFeature(x, z, FeatureGap)) return false;
        var w = _sim.World;
        int g = Walk.GroundLevel(w, x, z);
        if (g < 0) return false;
        for (int dz = -SpotHalf; dz <= SpotHalf; dz++)
        for (int dx = -SpotHalf; dx <= SpotHalf; dx++)
        {
            int cx = x + dx, cz = z + dz;
            int cy = Walk.NearestStandLevel(w, cx, cz, g, 1);
            if (cy < 0 || cy != Walk.GroundLevel(w, cx, cz)) return false; // under a tree's crown, or a cliff
            if (w.Get(cx, cy - 1, cz) is BlockType.Water or BlockType.Lava or BlockType.Bog or BlockType.Quicksand) return false;
            if (HazardSystem.IsHazard(w, cx, cy, cz)) return false;
        }
        y = g;
        return true;
    }

    // --- Each tick ---------------------------------------------------------------------------------

    /// <summary>
    /// After the lost bands, every <see cref="Every"/> ticks: units by an open quest's giver hear it out (a player whose
    /// talk reaches <see cref="TalkTicks"/> takes it), and each open quest's goal is looked at (see the class notes),
    /// in quest order.
    /// </summary>
    public void Step()
    {
        if (_quests.Count == 0 || _sim.Tick % Every != 0) return;
        foreach (var q in _quests)
        {
            if (!q.Open) continue;
            Near(q.X, q.Y, q.Z);
            for (int p = 0; p < Simulation.WildPlayer; p++)
            {
                if (!_near[p] || q.Has(p)) continue;
                q.Talk[p] = Math.Min(TalkTicks, q.Talk[p] + Every);
                if (q.Talk[p] < TalkTicks) continue;
                q.TakenAt[p] = _sim.Tick;
                _sim.Events.QuestTaken(p, q);
            }
            switch (q.Def.Kind)
            {
                case QuestKind.Lair: StepLair(q); break;
                case QuestKind.Caravan: StepCaravan(q); break;
                case QuestKind.Relic: StepRelic(q); break;
            }
        }
    }

    /// <summary>Fills <see cref="_near"/>: the players with a unit that can talk (see <see cref="BandSystem.CanTalk"/>) within <see cref="Reach"/> of (x, y, z).</summary>
    private void Near(int x, int y, int z)
    {
        Array.Clear(_near);
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            int p = u.Owner[i];
            if (p < 0 || p >= Simulation.WildPlayer || _near[p]) continue;
            if (Math.Abs(u.X[i].FloorToInt() - x) > Reach || Math.Abs(u.Z[i].FloorToInt() - z) > Reach || Math.Abs(u.Y[i] - y) > ReachHeight) continue;
            if (_sim.Bands.CanTalk(i)) _near[p] = true;
        }
    }

    private void StepLair(Quest q)
    {
        var lair = LairOf(q);
        if (lair != null && !lair.Cleared) return;
        int p = lair?.ClearedBy ?? -1;
        if (p >= 0 && q.Has(p)) Finish(q, p, 0);
        else Fail(q, p);
    }

    private void StepCaravan(Quest q)
    {
        if (!GuardsGone(q)) return;
        Near(q.GoalX, q.GoalY, q.GoalZ);
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            if (!_near[p] || !q.Has(p)) continue;
            q.Rescue[p] = Math.Min(RescueTicks, q.Rescue[p] + Every);
            if (q.Rescue[p] < RescueTicks) continue;
            Finish(q, p, 0);
            return;
        }
    }

    private void StepRelic(Quest q)
    {
        if (q.Def.Relic is not { } relic) return;
        int i = Bearer(relic);
        if (i < 0)
        {
            foreach (var item in _sim.Items.Items)
                if (item.Relic == relic) return;
            Fail(q, -1);
            return;
        }
        var u = U;
        int p = u.Owner[i];
        if (!q.Has(p) || !_sim.Bands.CanTalk(i)) return;
        if (Math.Abs(u.X[i].FloorToInt() - q.X) > Reach || Math.Abs(u.Z[i].FloorToInt() - q.Z) > Reach || Math.Abs(u.Y[i] - q.Y) > ReachHeight) return;
        Finish(q, p, u.Id[i]);
    }

    /// <summary>The player finished the quest: the reward is theirs, and everyone else who took it is told it is gone.</summary>
    private void Finish(Quest q, int p, int unitId)
    {
        q.DoneBy = p;
        q.DoneAt = _sim.Tick;
        var def = q.Def;
        if (def.Goods.Length > 0 && _sim.Economy.NearestStorage(p, q.X, q.Z) is { } store)
            foreach (var g in def.Goods) store.Stock[(int)g.Good] += g.Amount;
        if (def.Joins != null && def.Count > 0)
        {
            var unit = _sim.FactionOf(p).Own(def.Joins);
            var u = U;
            int placed = 0;
            for (int ring = 1; ring <= SpotHalf + 3 && placed < def.Count; ring++)
            for (int dz = -ring; dz <= ring && placed < def.Count; dz++)
            for (int dx = -ring; dx <= ring && placed < def.Count; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                int y = Walk.NearestStandLevel(_sim.World, q.X + dx, q.Z + dz, q.Y, ReachHeight);
                if (y < 0) continue;
                int id = _sim.SpawnUnit(p, unit.Id, q.X + dx, q.Z + dz, y);
                if (id < 0) continue;
                if (unit.Role == UnitRole.Worker) u.Auto[u.IndexOf(id)] = _sim.Economy.AutoWorkers(p);
                placed++;
            }
        }
        _sim.Events.QuestDone(p, q, unitId);
        for (int o = 0; o < Simulation.WildPlayer; o++)
            if (o != p && q.Has(o)) _sim.Events.QuestLost(o, q, p);
    }

    /// <summary>The quest can no longer be done; those who took it are told (<paramref name="by"/> is who ended it, or -1).</summary>
    private void Fail(Quest q, int by)
    {
        q.Failed = true;
        for (int o = 0; o < Simulation.WildPlayer; o++)
            if (q.Has(o)) _sim.Events.QuestLost(o, q, by);
    }
}
