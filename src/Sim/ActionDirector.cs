using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim;

/// <summary>What kind of moment an <see cref="ActionShot"/> is, most dramatic last.</summary>
public enum ActionKind : byte
{
    /// <summary>Units of two hostile sides trading blows.</summary>
    Battle,
    /// <summary>A fight at a town's buildings: walls, gates, towers or a town hall being hit or brought down.</summary>
    Siege,
    /// <summary>Heroes of two hostile sides fighting in the same place.</summary>
    Duel,
    /// <summary>A mine gallery's props burning under a wall, smoke pouring up (see <see cref="Economy.Gallery"/>).</summary>
    Mine,
    /// <summary>A harpy carrying a soldier off in its talons (see <c>Units/CombatSystem.Talons.cs</c>).</summary>
    Snatch,
    /// <summary>A boss winding up one of its moves (see <see cref="CombatSystem.Windups"/>).</summary>
    Boss,
    /// <summary>A faction power coming down or working (see <see cref="PowerSystem.Calls"/>).</summary>
    Power,
    /// <summary>A grand spell being channelled or landing (see <see cref="GrandSpellSystem.Rituals"/>).</summary>
    GrandSpell,
}

/// <summary>
/// One moment worth watching: where it is (the middle of it, in columns, and the ground's level there), how far across it
/// reaches (<see cref="Span"/>, columns, for framing), how exciting it is (<see cref="Score"/>, higher is better), how many
/// units are fighting there (<see cref="Fighting"/>) and what it is about: the boss's or hero's unit type, or the power's
/// owner, in <see cref="Subject"/> (-1 for none).
/// </summary>
public readonly record struct ActionShot(ActionKind Kind, int X, int Y, int Z, int Span, int Score, int Fighting, int Subject = -1);

/// <summary>
/// The action camera's eye (see "Action camera" in docs/playing.md): it looks over the match for the most exciting
/// moments (big fights, boss attacks, sieges and breaches, faction powers, hero duels) and picks one to watch, holding
/// a shot long enough to see it and cutting away when something much better starts. It only reads the game, never
/// changes it, and is not part of the state hash, so a match plays exactly the same whether it is watched or not.
/// The game asks it a couple of times a second and glides the camera (game/scripts/ActionCamera.cs).
/// <para>
/// Moments are found on a grid of <see cref="Cell"/> columns. Each unit that hit or was hit in the last
/// <see cref="FightSeconds"/> seconds, each death in the last <see cref="DeathSeconds"/> and each building hit in the last
/// <see cref="FightSeconds"/> adds weight to its cell (heroes and bosses more; walls, gates and town halls make it a
/// siege). A cell with weight from at least two hostile sides is a battle, summed with its eight neighbours; the best
/// cells are taken greedily, each hiding the cells round it. Bosses winding up and powers coming down are moments of
/// their own, worth more than all but the biggest battles. Only what <c>sees</c> lets through counts, so with fog of
/// war the camera never gives away what the player cannot see.
/// </para>
/// </summary>
public sealed class ActionDirector
{
    private const int Tps = Simulation.TicksPerSecond;

    /// <summary>Columns on a side of a grid cell.</summary>
    public const int Cell = 12;
    /// <summary>Seconds since a unit last fought (or a building was hit) for it to count as fighting now.</summary>
    public const int FightSeconds = 2;
    /// <summary>Seconds a death keeps adding to its place.</summary>
    public const int DeathSeconds = 4;
    /// <summary>The least weight a battle needs to be worth a shot (a couple of soldiers on each side).</summary>
    public const int MinBattle = 4;
    /// <summary>Columns within which a new shot is the same moment as the one being watched (it moved, or grew).</summary>
    public const int SameReach = 24;

    /// <summary>Weights: a fighting unit, a hero, a boss, a death, a building being hit, a rampart or town hall being hit.</summary>
    public const int UnitWeight = 1, HeroWeight = 6, BossWeight = 8, DeathWeight = 3, BuildingWeight = 2, KeyBuildingWeight = 5;
    /// <summary>The score of a boss winding up and of a power coming down, on top of the fighting round them.</summary>
    public const int BossScore = 40, PowerScore = 60;
    /// <summary>The score of a grand spell being channelled or landing, of a soldier carried off by a harpy and of a mine's props burning under a wall.</summary>
    public const int GrandSpellScore = 80, SnatchScore = 30, MineScore = 30;
    /// <summary>Seconds after a grand spell lands it is still a moment of its own (its storm falling, its beasts bursting up).</summary>
    public const int GrandSpellSeconds = 6;

    /// <summary>Real time a shot is held before a better one may cut in (unless the new one is a boss or power and the old one is not).</summary>
    public const int MinHoldMs = 5000;
    /// <summary>Real time after which a shot gives way to any other worth at least half as much (so a long siege doesn't hog it).</summary>
    public const int MaxHoldMs = 22000;
    /// <summary>Real time a shot is kept after its moment went quiet, to see the end of it.</summary>
    public const int LingerMs = 3500;
    /// <summary>How much better (percent) another shot must be to cut away from one held at least <see cref="MinHoldMs"/>.</summary>
    public const int BetterPercent = 150;

    private readonly Simulation _sim;

    private sealed class Spot
    {
        public int Weight, Units, SumX, SumZ, MinX = int.MaxValue, MaxX = int.MinValue, MinZ = int.MaxValue, MaxZ = int.MinValue, Y;
        public int Sides; // a bit for each player (and the wild) with weight here
        public int Heroes; // a bit for each side with a hero fighting here
        public int Key; // weight from walls, gates, towers and town halls
        public int Best = -1, BestWeight; // the hero or boss weighing most here (unit type)

        public void Add(int x, int y, int z, int weight, int side, bool unit)
        {
            Weight += weight;
            if (unit) Units++;
            SumX += x * weight; SumZ += z * weight;
            if (x < MinX) MinX = x;
            if (x > MaxX) MaxX = x;
            if (z < MinZ) MinZ = z;
            if (z > MaxZ) MaxZ = z;
            Y = y;
            Sides |= 1 << side;
        }
    }

    public ActionDirector(Simulation sim) => _sim = sim;

    /// <summary>
    /// The moments worth watching now, best first. <paramref name="sees"/> says whether column (x, z) may be shown (null
    /// for all of it, as in a replay or with fog of war off).
    /// </summary>
    public List<ActionShot> Find(Func<int, int, bool>? sees = null)
    {
        long tick = _sim.Tick;
        long fought = tick - FightSeconds * Tps, died = tick - DeathSeconds * Tps;
        var cells = new SortedDictionary<long, Spot>();
        var u = _sim.Units;
        var defs = _sim.Content.Units;

        Spot At(int x, int z)
        {
            long key = (long)Math.Max(0, x / Cell) << 20 | (uint)Math.Max(0, z / Cell);
            if (!cells.TryGetValue(key, out var s)) cells[key] = s = new Spot();
            return s;
        }

        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.LastFight[i] <= 0 || u.LastFight[i] < fought || u.Illusion[i] > 0) continue;
            var def = defs[u.Def[i]];
            if (def.IsGame) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            if (sees != null && !sees(x, z)) continue;
            int side = Math.Clamp(u.Owner[i], 0, Simulation.WildPlayer);
            int w = def.Boss != null ? BossWeight : def.Hero ? HeroWeight : UnitWeight;
            var s = At(x, z);
            s.Add(x, u.Y[i], z, w, side, unit: true);
            if (def.Hero) s.Heroes |= 1 << side;
            if (w > UnitWeight && w > s.BestWeight) { s.Best = u.Def[i]; s.BestWeight = w; }
        }
        foreach (var f in _sim.Combat.Deaths)
        {
            if (f.Tick < died || defs[f.Def].IsGame) continue;
            int x = f.X.FloorToInt(), z = f.Z.FloorToInt();
            if (sees != null && !sees(x, z)) continue;
            At(x, z).Add(x, f.Y, z, DeathWeight, Math.Clamp(f.Owner, 0, Simulation.WildPlayer), unit: false);
        }
        foreach (var b in _sim.Buildings.All)
        {
            if (b.LastHit < 0 || b.LastHit < fought) continue;
            int x = b.X + b.Def.SizeX / 2, z = b.Z + b.Def.SizeZ / 2;
            if (sees != null && !sees(x, z)) continue;
            bool key = b.Def.IsRampart || b.Def.Kind == Economy.BuildingKind.TownHall;
            var s = At(x, z);
            int w = key ? KeyBuildingWeight : BuildingWeight;
            s.Add(x, b.Y, z, w, Math.Clamp(b.Owner, 0, Simulation.WildPlayer), unit: false);
            if (key) s.Key += w;
            // The building's side is hit by someone: count the hitter's side too, if it is known.
            if (b.LastHitBy >= 0) s.Sides |= 1 << Math.Clamp(b.LastHitBy, 0, Simulation.WildPlayer);
        }

        var shots = new List<ActionShot>();
        Battles(cells, shots);
        foreach (var w in _sim.Combat.Windups)
        {
            int x = w.X.FloorToInt(), z = w.Z.FloorToInt();
            if (sees != null && !sees(x, z)) continue;
            int boss = u.IndexOf(w.Boss);
            int def = boss >= 0 ? u.Def[boss] : -1;
            shots.Add(new ActionShot(ActionKind.Boss, x, w.Y, z, Math.Max(10, w.Move.Radius.FloorToInt() * 2 + 6), BossScore + Near(shots, x, z), Fighting(shots, x, z), def));
        }
        // A hero duel being fought: a moment of its own, close on the two (CombatSystem.Duels.cs).
        foreach (var d in _sim.Combat.Duels)
        {
            int x = d.X.FloorToInt(), z = d.Z.FloorToInt();
            if (sees != null && !sees(x, z)) continue;
            int a = u.IndexOf(d.A);
            shots.Add(new ActionShot(ActionKind.Duel, x, d.Y, z, CombatSystem.RingRadius * 2 + 6, BossScore + 10 + Near(shots, x, z), Fighting(shots, x, z), a >= 0 ? u.Def[a] : -1));
        }
        foreach (var c in _sim.Powers.Calls)
        {
            // Coming down, and the first seconds after it lands; then it is just part of the fight round it.
            if (c.Landed && tick > c.Lands + 3 * Tps) continue;
            if (sees != null && !sees(c.X, c.Z)) continue;
            shots.Add(new ActionShot(ActionKind.Power, c.X, c.Y, c.Z, Math.Max(12, c.Radius * 2 + 4), PowerScore + Near(shots, c.X, c.Z), Fighting(shots, c.X, c.Z), c.Owner));
        }
        // A grand spell: while it is channelled (the ring, the beam) and its first seconds once it lands.
        foreach (var r in _sim.GrandSpells.Rituals)
        {
            if (r.Broken || r.Landed && tick > Math.Min(r.Ends, r.Lands + GrandSpellSeconds * Tps)) continue;
            if (sees != null && !sees(r.X, r.Z) && !sees(r.CasterX, r.CasterZ)) continue;
            shots.Add(new ActionShot(ActionKind.GrandSpell, r.X, r.Y, r.Z, Math.Max(14, r.Radius * 2 + 6), GrandSpellScore + Near(shots, r.X, r.Z), Fighting(shots, r.X, r.Z), r.Owner));
        }
        // A soldier carried off in a harpy's talons: close on the two as they climb away.
        foreach (int id in _sim.Combat.Taloned)
        {
            int t = u.IndexOf(id);
            if (t < 0 || u.Clutched[t] == 0 || u.Hp[t] <= 0) continue;
            int x = u.X[t].FloorToInt(), z = u.Z[t].FloorToInt();
            if (sees != null && !sees(x, z)) continue;
            shots.Add(new ActionShot(ActionKind.Snatch, x, u.Y[t], z, 10, SnatchScore + Near(shots, x, z) / 2, Fighting(shots, x, z), u.Def[t]));
        }
        // A mine's props alight under a wall: smoke pouring up, the wall about to go.
        foreach (var g in _sim.Economy.Galleries)
        {
            if (g.Stage != Economy.GalleryStage.Burning) continue;
            var (hx, hy, hz) = g.Heart;
            if (sees != null && !sees(hx, hz)) continue;
            int score = MineScore + (int)Math.Min(20, (tick - g.FiredAt) * 20 / Math.Max(1, g.BurnsAt - g.FiredAt));
            shots.Add(new ActionShot(ActionKind.Mine, hx, hy, hz, 18, score + Near(shots, hx, hz), Fighting(shots, hx, hz), g.Against));
        }
        // Best first; ties by place, so the pick never depends on the order things were found in.
        shots.Sort((a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score)
            : a.Kind != b.Kind ? b.Kind.CompareTo(a.Kind) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
        return shots;
    }

    /// <summary>The battles among the cells: the heaviest first, each taking its neighbours.</summary>
    private void Battles(SortedDictionary<long, Spot> cells, List<ActionShot> shots)
    {
        var taken = new HashSet<long>();
        while (true)
        {
            long best = -1;
            int bestWeight = 0;
            foreach (var (key, s) in cells)
            {
                if (taken.Contains(key) || s.Weight <= bestWeight) continue;
                best = key; bestWeight = s.Weight;
            }
            if (best < 0) break;
            int cx = (int)(best >> 20), cz = (int)(best & 0xFFFFF);
            var sum = new Spot();
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (cx + dx < 0 || cz + dz < 0) continue;
                    long key = (long)(cx + dx) << 20 | (uint)(cz + dz);
                    if (taken.Contains(key) || !cells.TryGetValue(key, out var s)) continue;
                    taken.Add(key);
                    sum.Weight += s.Weight; sum.Units += s.Units; sum.SumX += s.SumX; sum.SumZ += s.SumZ;
                    sum.MinX = Math.Min(sum.MinX, s.MinX); sum.MaxX = Math.Max(sum.MaxX, s.MaxX);
                    sum.MinZ = Math.Min(sum.MinZ, s.MinZ); sum.MaxZ = Math.Max(sum.MaxZ, s.MaxZ);
                    sum.Sides |= s.Sides; sum.Heroes |= s.Heroes; sum.Key += s.Key;
                    if (dx == 0 && dz == 0) sum.Y = s.Y;
                    if (s.BestWeight > sum.BestWeight) { sum.Best = s.Best; sum.BestWeight = s.BestWeight; }
                }
            // One side alone (units hit by a hazard, a lone fight's leftovers) or too small: not worth a shot.
            if (Bits(sum.Sides) < 2 || sum.Weight < MinBattle) continue;
            var kind = Bits(sum.Heroes) >= 2 ? ActionKind.Duel : sum.Key * 3 >= sum.Weight ? ActionKind.Siege : ActionKind.Battle;
            int score = sum.Weight + (kind == ActionKind.Duel ? 20 : kind == ActionKind.Siege ? 6 : 0);
            int span = Math.Max(Math.Max(sum.MaxX - sum.MinX, sum.MaxZ - sum.MinZ) + 8, 12);
            shots.Add(new ActionShot(kind, sum.SumX / sum.Weight, sum.Y, sum.SumZ / sum.Weight, span, score, sum.Units, sum.Best));
        }
    }

    private static int Bits(int v)
    {
        int n = 0;
        for (; v != 0; v &= v - 1) n++;
        return n;
    }

    /// <summary>The fighting round (x, z): the score of the battle there, if any (it is part of the boss's or power's moment).</summary>
    private static int Near(List<ActionShot> shots, int x, int z)
    {
        foreach (var s in shots)
            if (s.Kind <= ActionKind.Duel && Math.Abs(s.X - x) <= SameReach && Math.Abs(s.Z - z) <= SameReach) return s.Score;
        return 0;
    }

    private static int Fighting(List<ActionShot> shots, int x, int z)
    {
        foreach (var s in shots)
            if (s.Kind <= ActionKind.Duel && Math.Abs(s.X - x) <= SameReach && Math.Abs(s.Z - z) <= SameReach) return s.Fighting;
        return 0;
    }

    /// <summary>True if the two shots are of the same moment: near each other (it moved or grew).</summary>
    public static bool Same(ActionShot a, ActionShot b) =>
        Math.Abs(a.X - b.X) <= SameReach && Math.Abs(a.Z - b.Z) <= SameReach;

    /// <summary>
    /// What to watch next, given what is watched now (<paramref name="current"/>, null for nothing), how long it has been
    /// held (real milliseconds, <paramref name="heldMs"/>), how long its moment has been quiet (<paramref name="quietMs"/>)
    /// and the moments found now (<see cref="Find"/>, best first). Returns the shot to watch (the current moment followed
    /// where it moved to, or a new one) and whether it is a cut to a new moment; null to watch nothing new.
    /// <list type="bullet">
    /// <item>The current moment, still going, is followed, and kept for at least <see cref="MinHoldMs"/>.</item>
    /// <item>A boss winding up or a power coming down cuts in at once, unless one already is being watched.</item>
    /// <item>After <see cref="MinHoldMs"/> a moment <see cref="BetterPercent"/> as good cuts in; after <see cref="MaxHoldMs"/>
    /// any moment half as good does, for variety.</item>
    /// <item>A moment gone quiet is kept for <see cref="LingerMs"/> (the end of the fight), then the best other one takes over.</item>
    /// </list>
    /// </summary>
    public static (ActionShot? Shot, bool Cut) Choose(ActionShot? current, int heldMs, int quietMs, IReadOnlyList<ActionShot> found)
    {
        if (current is not { } now) return found.Count > 0 ? (found[0], true) : (null, false);
        // The current moment as it is now: the best shot of the same place.
        ActionShot? still = null;
        foreach (var s in found)
            if (Same(s, now) && (still == null || s.Score > still.Value.Score)) { still = s; }
        ActionShot? other = null;
        foreach (var s in found)
            if (!Same(s, now)) { other = s; break; }
        bool urgent(ActionShot s) => s.Kind is ActionKind.Boss or ActionKind.Power or ActionKind.GrandSpell;

        if (still is not { } here)
        {
            if (quietMs < LingerMs) return (now, false);
            return other is { } next ? (next, true) : (null, false);
        }
        // A boss or a power in the place watched: it becomes the shot, with no cut (the camera is there already).
        if (other is not { } o) return (here, false);
        if (urgent(o) && !urgent(here)) return (o, true);
        if (heldMs >= MinHoldMs && o.Score * 100 >= here.Score * BetterPercent) return (o, true);
        if (heldMs >= MaxHoldMs && o.Score * 2 >= here.Score) return (o, true);
        return (here, false);
    }

    /// <summary>A few words on a shot, for the action camera's caption: "Battle: 14 fighting", "Boss: Stone giant", "Faction power: Crack the Earth".</summary>
    public string Caption(ActionShot s)
    {
        var defs = _sim.Content.Units;
        string Unit(int def) => (uint)def < (uint)defs.Count ? defs[def].Name : "";
        switch (s.Kind)
        {
            case ActionKind.Boss: return s.Subject >= 0 ? $"Boss: {Unit(s.Subject)} winds up" : "Boss attack";
            case ActionKind.Power: return _sim.Powers.PowerOf(s.Subject) is { } p ? $"Faction power: {p.Name}" : "Faction power";
            case ActionKind.GrandSpell: return _sim.Plays(s.Subject) && _sim.FactionOf(s.Subject).GrandSpell is { } g ? $"Grand spell: {g.Name}" : "Grand spell";
            case ActionKind.Snatch: return s.Subject >= 0 ? $"A {Unit(s.Subject).ToLowerInvariant()} carried off by a harpy" : "Carried off by a harpy";
            case ActionKind.Mine: return "A mine fired under the walls";
            case ActionKind.Duel: return "Hero duel" + (s.Subject >= 0 ? $": {Unit(s.Subject)}" : "");
            case ActionKind.Siege: return s.Fighting > 0 ? $"Siege: {s.Fighting} fighting" : "Siege";
            default: return s.Fighting >= 30 ? $"Great battle: {s.Fighting} fighting" : $"Battle: {s.Fighting} fighting";
        }
    }
}
