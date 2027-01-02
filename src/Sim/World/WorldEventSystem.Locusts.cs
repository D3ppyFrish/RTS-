using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

// A locust swarm (WorldEventKind.Locusts; "Locust swarms" in docs/rules.md): a living cloud rises on the marked spot (as
// fair to every side as a fair's camp, see FairSpot) when the warning is up, and drifts from field to field.
//
// - Hunting: once a second it makes for the nearest field (a finished farm or orchard of any player's) within HuntReach
//   that has a crop on it (not bare, see Building.Bare) and that no smoke covers (see Smoked). It flies at SwarmSpeed,
//   and in a gale the wind carries it along too (GaleDrift).
// - Feeding: settled over its field, it feeds FeedTicks, then the field is stripped: bare for StripTicks, its farmers
//   bringing nothing (an orchard bearing nothing) until it grows again. The swarm grows by FieldGain. On its way it eats
//   the berry bushes and saplings under its middle (BushReach), a few a second, growing by BushGain each.
// - Fire: every second each unit of a player's under it (within its radius) whose blows sear (fire, lightning or magic
//   of its kind, or a lit firebrand, see CombatSystem.SearsWith) burns BrandBurn of its strength; other soldiers swat at
//   it to little effect (SwatBurn for every SwatSoldiers of them). Arrows and blows barely touch a million insects.
// - Smoke: a finished smudge fire (BuildingDef.Smudge) smokes while a swarm is announced or on, over its reach (its middle
//   shifted downwind by a third of it in a gale); a burning building (BurningSmoke) and burning trees (TreeSmoke) smoke
//   too. The swarm never settles on a field the smoke covers, and one whose cloud drifts into smoke (its middle within the
//   smoke's reach and half its own radius) is driven off, straight away from it, burning SmokeBurn a second for each
//   smoke it is in (up to SmokeMost): it drops its field and finds another.
// - It never hurts a unit or a building: it takes the food off the land, no more.
// - Over once burned away (SwarmEnd.Burned), gorged on its count of fields (Gorged), after StarveSeconds with no field to
//   make for (Starved), or when its time is up (Passed).
//
// HarvestEarlyCommand: while a swarm is announced or on, a player may bring a field's crop in early: they get a round's
// food (EarlyRounds rounds of a farmer's harvest; an orchard's basket) at once, and it lies bare for EarlyTicks, nothing
// to a swarm. Town governors and the computer players use this, smudge fires and firebrands (see
// Automation/AutomationSystem.GovernorLocusts.cs and AI/AiPlayer.Locusts.cs).
public sealed partial class WorldEventSystem
{
    /// <summary>The swarm's speed: 64ths of a block a tick (3 blocks a second).</summary>
    public const int SwarmSpeed = 10;
    /// <summary>64ths of a block a tick a gale carries the swarm along with it.</summary>
    public const int GaleDrift = 4;
    /// <summary>64ths of a block a tick the swarm drifts while it feeds over its field.</summary>
    public const int FeedDrift = 2;
    /// <summary>Furthest (columns) the swarm looks for a field.</summary>
    public const int HuntReach = 256;
    /// <summary>Columns from a field's middle at which the swarm has settled on it.</summary>
    public const int SettleReach = 2;
    /// <summary>Ticks the swarm feeds on a field before it is stripped: 8 seconds.</summary>
    public const int FeedTicks = 8 * Tps;
    /// <summary>Ticks a stripped field lies bare: 2 minutes.</summary>
    public const int StripTicks = 120 * Tps;
    /// <summary>Ticks a field harvested early lies bare: 1 minute.</summary>
    public const int EarlyTicks = 60 * Tps;
    /// <summary>Rounds of a farmer's harvest that a farm harvested early gives at once.</summary>
    public const int EarlyRounds = 2;
    /// <summary>Strength the swarm gains for each field it strips.</summary>
    public const int FieldGain = 20;
    /// <summary>Strength the swarm gains for each berry bush or sapling it eats.</summary>
    public const int BushGain = 2;
    /// <summary>Columns round its middle that the swarm eats berry bushes and saplings in.</summary>
    public const int BushReach = 3;
    /// <summary>Most berry bushes and saplings it eats a second.</summary>
    public const int BushesPerSecond = 4;
    /// <summary>The swarm grows to this share (percent) of its strength at most.</summary>
    public const int MostPercent = 200;
    /// <summary>Strength a second each unit with fire under the swarm burns.</summary>
    public const int BrandBurn = 5;
    /// <summary>Strength a second every <see cref="SwatSoldiers"/> other soldiers under it swat away.</summary>
    public const int SwatBurn = 1;
    public const int SwatSoldiers = 4;
    /// <summary>Strength a second each smoke the swarm is in burns, up to <see cref="SmokeMost"/> of them.</summary>
    public const int SmokeBurn = 8;
    public const int SmokeMost = 3;
    /// <summary>Reach (columns) of the smoke from a burning building, and from burning trees.</summary>
    public const int BurningSmoke = 5;
    public const int TreeSmoke = 3;
    /// <summary>Most burning tree blocks counted as smoke (every so many of them, when more burn).</summary>
    private const int TreeSmokeMost = 96;
    /// <summary>Seconds with no field to make for after which the swarm flies off hungry.</summary>
    public const int StarveSeconds = 30;

    // The smoke this second (middle and reach), worked out once a second while a swarm is on.
    private readonly List<(int X, int Z, int Reach)> _smoke = new();

    /// <summary>The locust swarm announced or on now, or null.</summary>
    public WorldEvent? Swarm => Current is { Def.Kind: WorldEventKind.Locusts } e ? e : null;

    /// <summary>The locust swarm on now (risen), or null.</summary>
    public WorldEvent? SwarmUp => Current is { On: true, Def.Kind: WorldEventKind.Locusts } e ? e : null;

    /// <summary>True while a locust swarm is announced or on: smudge fires are lit and fields may be harvested early.</summary>
    public bool SwarmAbout => Swarm != null;

    private bool SwarmFits(int x, int z) => Open(x, z, 3);

    /// <summary>True if a smudge fire is lit now (finished, and a swarm announced or on).</summary>
    public bool Smoking(Building b) => b.Def.Smudge > 0 && b.Active && SwarmAbout;

    /// <summary>The middle of a smudge fire's smoke: its own middle, shifted downwind by a third of its reach in a gale.</summary>
    public (int X, int Z) SmokeMiddle(Building b)
    {
        int x = b.X + b.Def.SizeX / 2, z = b.Z + b.Def.SizeZ / 2;
        if (_sim.Conditions.Windy)
        {
            var (wx, wz) = _sim.Conditions.WindTo;
            x += wx * b.Def.Smudge / 3;
            z += wz * b.Def.Smudge / 3;
        }
        return (x, z);
    }

    /// <summary>
    /// True if a smudge fire's smoke (lit or not: where it would smoke) covers the column, so a swarm never settles
    /// there. Burning buildings and trees smoke too, but only while they burn (see <see cref="Smoked"/>).
    /// </summary>
    public bool Covered(int x, int z, int player = -1)
    {
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Def.Smudge <= 0 || b.State is not (BuildingState.Active or BuildingState.Site)) continue;
            if (player >= 0 && b.Owner != player) continue;
            var (sx, sz) = SmokeMiddle(b);
            if (Dist2(sx, sz, x, z) <= (long)b.Def.Smudge * b.Def.Smudge) return true;
        }
        return false;
    }

    /// <summary>True if smoke covers the column now (a lit smudge fire, a burning building or burning trees).</summary>
    public bool Smoked(int x, int z)
    {
        if (SwarmUp == null) GatherSmoke();
        foreach (var (sx, sz, r) in _smoke)
            if (Dist2(sx, sz, x, z) <= (long)r * r) return true;
        return false;
    }

    private static long Dist2(int ax, int az, int bx, int bz) => (long)(ax - bx) * (ax - bx) + (long)(az - bz) * (az - bz);

    /// <summary>True for a field a swarm feeds on: a finished farm, or a grown orchard, of a player's, with a crop on it now.</summary>
    public bool Crop(Building b) =>
        b.Active && (uint)b.Owner < Simulation.WildPlayer && !b.Bare(_sim.Tick)
        && (b.Def.Kind == BuildingKind.Farm || b.Def.Kind == BuildingKind.Orchard && b.Grown);

    private static (int X, int Z) Mid(Building b) => (b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2);

    // Once a second while a swarm is on: the smoke over the land now.
    private void GatherSmoke()
    {
        _smoke.Clear();
        foreach (var b in _sim.Buildings.All)
        {
            if (Smoking(b))
            {
                var (x, z) = SmokeMiddle(b);
                _smoke.Add((x, z, b.Def.Smudge));
            }
            else if (b.Ablaze > 0)
            {
                var (x, z) = Mid(b);
                _smoke.Add((x, z, BurningSmoke + Math.Max(b.Def.SizeX, b.Def.SizeZ) / 2));
            }
        }
        int n = _sim.Fire.Count;
        if (n == 0) return;
        int every = Math.Max(1, n / TreeSmokeMost), k = 0;
        foreach (var (x, _, z) in _sim.Fire.All())
            if (k++ % every == 0) _smoke.Add((x, z, TreeSmoke));
    }

    // The swarm rises on the marked spot.
    private void Rise(WorldEvent e)
    {
        e.Swarm64X = e.X * 64 + 32;
        e.Swarm64Z = e.Z * 64 + 32;
        e.Strength = e.Def.Strength;
        e.Target = -1;
        e.Left = e.Strength;
    }

    // Every tick while the swarm is on: it flies, feeds, is burned and driven off (see the top of this file).
    private void StepSwarm(WorldEvent e)
    {
        if (e.Outcome != SwarmEnd.None) return;
        long t = _sim.Tick;
        bool second = (t - e.StartsAt) % Tps == 0;
        if (second)
        {
            GatherSmoke();
            Burn(e);
            if (e.Outcome != SwarmEnd.None) return;
        }
        var target = e.Target >= 0 ? _sim.Buildings.Get(e.Target) : null;
        if (target != null && (!Crop(target) || Smoked(Mid(target).X, Mid(target).Z))) target = null;
        if (target == null && e.Target >= 0) { e.Target = -1; e.Feeding = 0; }
        if (second && target == null && !e.Smoked)
        {
            target = Hunt(e);
            if (target == null)
            {
                if (++e.Lost >= StarveSeconds) { e.Outcome = SwarmEnd.Starved; return; }
            }
            else
            {
                e.Lost = 0;
                e.Target = target.Id;
                e.Feeding = 0;
                if (e.HeadedFor != target.Owner) _sim.Events.SwarmField(target.Owner, GameEventKind.LocustsHeading, e, target);
                e.HeadedFor = target.Owner;
            }
        }
        // Where it goes this tick: away from the smoke it is in, to its field, or where the wind takes it.
        int mx = 0, mz = 0, speed = SwarmSpeed;
        if (e.Smoked && SmokeAt(e) is { } smoke)
        {
            (mx, mz) = (e.Swarm64X - (smoke.X * 64 + 32), e.Swarm64Z - (smoke.Z * 64 + 32));
            if (mx == 0 && mz == 0) mx = 64;
        }
        else if (target != null)
        {
            var (fx, fz) = Mid(target);
            (mx, mz) = (fx * 64 + 32 - e.Swarm64X, fz * 64 + 32 - e.Swarm64Z);
            if ((long)mx * mx + (long)mz * mz <= (long)SettleReach * SettleReach * 64 * 64)
            {
                speed = FeedDrift;
                if (++e.Feeding >= FeedTicks) Strip(e, target);
            }
        }
        long d = IntMath.ISqrt((long)mx * mx + (long)mz * mz);
        if (d > 0)
        {
            int step = (int)Math.Min(speed, d);
            e.Swarm64X += (int)(mx * step / d);
            e.Swarm64Z += (int)(mz * step / d);
        }
        if (_sim.Conditions.Windy)
        {
            var (wx, wz) = _sim.Conditions.WindTo;
            e.Swarm64X += wx * GaleDrift;
            e.Swarm64Z += wz * GaleDrift;
        }
        var w = _sim.World;
        e.Swarm64X = Math.Clamp(e.Swarm64X, 0, w.SizeX * 64 - 1);
        e.Swarm64Z = Math.Clamp(e.Swarm64Z, 0, w.SizeZ * 64 - 1);
        if (second) EatBushes(e);
        e.Left = e.Strength;
    }

    // The nearest smoke the swarm's cloud is in, or null.
    private (int X, int Z)? SmokeAt(WorldEvent e)
    {
        (int, int)? best = null;
        long bestD = long.MaxValue;
        int half = e.Def.Radius / 2;
        foreach (var (sx, sz, r) in _smoke)
        {
            long d = Dist2(sx, sz, e.SwarmX, e.SwarmZ), reach = r + half;
            if (d > reach * reach || d >= bestD) continue;
            bestD = d;
            best = (sx, sz);
        }
        return best;
    }

    // Once a second: fire and smoke burn the swarm; in smoke it is driven off.
    private void Burn(WorldEvent e)
    {
        int half = e.Def.Radius / 2, smokes = 0;
        foreach (var (sx, sz, r) in _smoke)
        {
            long reach = r + half;
            if (Dist2(sx, sz, e.SwarmX, e.SwarmZ) <= reach * reach) smokes++;
        }
        bool was = e.Smoked;
        e.Smoked = smokes > 0;
        if (e.Smoked && !was && e.Target >= 0) { e.Target = -1; e.Feeding = 0; }
        int burn = Math.Min(smokes, SmokeMost) * SmokeBurn;
        // The units under it: fire burns it, other soldiers swat at it.
        var u = _sim.Units;
        var content = _sim.Content;
        long r2 = (long)e.Def.Radius * e.Def.Radius;
        Span<int> swatters = stackalloc int[Simulation.WildPlayer];
        Span<int> fire = stackalloc int[Simulation.WildPlayer];
        for (int i = 0; i < u.Count; i++)
        {
            int p = u.Owner[i];
            if (u.Hp[i] <= 0 || (uint)p >= Simulation.WildPlayer) continue;
            if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), e.SwarmX, e.SwarmZ) > r2) continue;
            var def = content.Units[u.Def[i]];
            if (def.IsBoat || def.Machine && !def.Ignites) continue;
            if (_sim.Combat.SearsWith(i, def)) fire[p]++;
            else if (def.Damage > 0 && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler)) swatters[p]++;
        }
        for (int p = 0; p < Simulation.WildPlayer; p++)
        {
            int by = fire[p] * BrandBurn + swatters[p] / SwatSoldiers * SwatBurn;
            if (by <= 0) continue;
            by = Math.Min(by, e.Strength - burn);
            if (by <= 0) break;
            e.Burned[p] += by;
            burn += by;
        }
        e.Strength = Math.Max(0, e.Strength - burn);
        if (e.Strength == 0) e.Outcome = SwarmEnd.Burned;
    }

    // The nearest field with a crop on it, not covered by smoke, within the swarm's hunting reach.
    private Building? Hunt(WorldEvent e)
    {
        Building? best = null;
        long bestD = (long)HuntReach * HuntReach;
        foreach (var b in _sim.Buildings.All)
        {
            if (!Crop(b)) continue;
            var (x, z) = Mid(b);
            long d = Dist2(x, z, e.SwarmX, e.SwarmZ);
            if (d > bestD || d == bestD && best != null) continue;
            if (Smoked(x, z)) continue;
            bestD = d;
            best = b;
        }
        return best;
    }

    // The swarm has fed its fill on the field: it is stripped bare.
    private void Strip(WorldEvent e, Building field)
    {
        field.BareUntil = _sim.Tick + StripTicks;
        field.Stripped = true;
        e.Fields++;
        e.Target = -1;
        e.Feeding = 0;
        e.Strength = Math.Min(e.Strength + FieldGain, e.Def.Strength * MostPercent / 100);
        _sim.Events.SwarmField(field.Owner, GameEventKind.FieldStripped, e, field);
        if (e.Fields >= e.Def.Count) e.Outcome = SwarmEnd.Gorged;
    }

    // Once a second: the berry bushes and saplings under its middle are eaten, a few at a time.
    private void EatBushes(WorldEvent e)
    {
        var w = _sim.World;
        int eaten = 0;
        for (int dz = -BushReach; dz <= BushReach && eaten < BushesPerSecond; dz++)
        for (int dx = -BushReach; dx <= BushReach && eaten < BushesPerSecond; dx++)
        {
            int x = e.SwarmX + dx, z = e.SwarmZ + dz;
            if (dx * dx + dz * dz > BushReach * BushReach || !w.InBounds(x, 0, z)) continue;
            int g = Walk.GroundLevel(w, x, z);
            for (int y = g - 1; y <= g + 1; y++)
            {
                if (!w.InBounds(x, y, z)) continue;
                var block = w.Get(x, y, z);
                if (block != BlockType.BerryBush && !Sapling(x, y, z, block)) continue;
                w.Set(x, y, z, BlockType.Air);
                eaten++;
                e.Bushes++;
                e.Strength = Math.Min(e.Strength + BushGain, e.Def.Strength * MostPercent / 100);
                break;
            }
        }
    }

    // True if the block is a forester's sapling (a leaf block standing where one was planted).
    private bool Sapling(int x, int y, int z, BlockType block)
    {
        if (!BlockInfo.IsLeaves(block)) return false;
        foreach (var s in _sim.Economy.Saplings)
            if (s.X == x && s.Y == y && s.Z == z) return true;
        return false;
    }

    /// <summary>
    /// Brings the field's crop in early (see <see cref="HarvestEarlyCommand"/>): only while a swarm is announced or on,
    /// and for the player's own field with a crop on it. A farm gives <see cref="EarlyRounds"/> rounds of a farmer's harvest
    /// at once, an orchard a basket, into the storage nearest it; then it lies bare for <see cref="EarlyTicks"/>.
    /// </summary>
    internal void Apply(HarvestEarlyCommand c)
    {
        if (!SwarmAbout) return;
        var b = _sim.Buildings.Get(c.Building);
        if (b == null || b.Owner != c.PlayerId || !Crop(b)) return;
        var (x, z) = Mid(b);
        if (_sim.Economy.NearestStorage(c.PlayerId, x, z) is not { } store) return;
        if (b.Def.Kind == BuildingKind.Farm) store.Stock[(int)Good.Food] += EarlyRounds * _sim.Economy.FarmYieldOf(c.PlayerId);
        else
            foreach (var g in b.Def.Yield) store.Stock[(int)g.Good] += g.Amount;
        b.BareUntil = _sim.Tick + EarlyTicks;
        b.Stripped = false;
        HarvestedEarly++;
    }

    /// <summary>Fields harvested early since the match began.</summary>
    public int HarvestedEarly { get; private set; }

    /// <summary>The field (building) the swarm on now is making for or settled on, or null.</summary>
    public Building? SwarmField => SwarmUp is { Target: >= 0 } e ? _sim.Buildings.Get(e.Target) : null;
}
