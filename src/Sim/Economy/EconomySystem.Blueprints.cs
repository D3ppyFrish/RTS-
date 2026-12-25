using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>Where one building of a blueprint would go: its corner, level, whether it fits there and why not, and its place in the building order (-1 if it does not fit).</summary>
public readonly record struct BlueprintSpot(BuildingDef Def, int X, int Z, int Y, PlaceResult Result, bool Shifted, int Step)
{
    /// <summary>True if it would be laid: it fits, paid for now or not.</summary>
    /// <summary>It goes in: it fits the ground (a building not yet researched is planned, waiting for it: <see cref="PlaceResult.Locked"/>).</summary>
    public bool Fits => Result is PlaceResult.Ok or PlaceResult.CannotAfford or PlaceResult.Locked;
}

/// <summary>A blueprint laid out as plans (<see cref="BlueprintCommand"/>), still being built.</summary>
public sealed class BlueprintOrder
{
    public int Id { get; internal init; }
    public int Player { get; internal init; }
    public string Name { get; internal init; } = "";
    /// <summary>The town hall whose governor laid it (it then keeps the player's reserve), or 0 for the player's own.</summary>
    public int Hall { get; internal init; }
    /// <summary>The workers sent with it (unit ids): each goes on to its next building as it starts.</summary>
    internal List<int> Builders { get; } = new();
}

/// <summary>
/// Town blueprints (see <see cref="Blueprint"/>): a blueprint is laid out at a spot, turned as the player likes, every
/// building that fits there marked out as a plan at once, each at its own ground level (the shape follows uneven
/// ground), and a building that does not fit where it is drawn (a slope, a rock, a tree) moved up to
/// <see cref="BlueprintShift"/> columns to the nearest spot that fits. Walls, gates and towers are never moved, so a
/// wall stays shut. What fits nowhere is left out, and the preview says why.
///
/// The plans are then started for the player in a sensible order as the goods come in (<see cref="StepBlueprints"/>):
/// storage first, then homes, farms, workshops, the buildings of war, towers, gates, walls and lights last, the
/// nearest the town hall first within each. Strictly in that order: while the next cannot be paid for, nothing after it
/// starts, so a cheap wall never eats the wood the storehouse waits on. At most <see cref="BlueprintSites"/> buildings
/// and <see cref="BlueprintWallSites"/> columns of wall are going up at a time. The workers sent with it go on from
/// each building to the next; automatic workers build them as any site. One laid by a governor keeps the reserve.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>How far (columns) a building of a blueprint is moved, at most, to find ground it fits.</summary>
    public const int BlueprintShift = 2;
    /// <summary>Buildings (not walls) of one blueprint going up at a time.</summary>
    public const int BlueprintSites = 2;
    /// <summary>Columns of wall and gates of one blueprint going up at a time.</summary>
    public const int BlueprintWallSites = 8;
    /// <summary>Ticks between looks at the blueprints being built.</summary>
    public const int BlueprintTicks = 10;

    private readonly List<BlueprintOrder> _blueprints = new();
    private int _nextBlueprint = 1;

    /// <summary>The blueprints being built, oldest first.</summary>
    public IReadOnlyList<BlueprintOrder> Blueprints => _blueprints;

    /// <summary>The blueprint order with that id, or null once it is done.</summary>
    public BlueprintOrder? BlueprintOf(int id)
    {
        foreach (var o in _blueprints)
            if (o.Id == id) return o;
        return null;
    }

    /// <summary>
    /// Where each building of the blueprint would go for the player with the blueprint's middle on column (cx, cz),
    /// turned a quarter clockwise <paramref name="turns"/> times: the player's faction's own building in place of
    /// everyone's. Buildings of unknown ids are left out. With <paramref name="quick"/> it stops at the first building that does not fit.
    /// </summary>
    public List<BlueprintSpot> LayOut(int player, Blueprint bp, int cx, int cz, int turns, bool quick = false)
    {
        var spots = new List<BlueprintSpot>(bp.Pieces.Count);
        var (w, d) = bp.Size(_sim.Content);
        var faction = Faction(player);
        foreach (var piece in bp.Pieces)
        {
            if (!_sim.Content.TryGetBuilding(piece.Building, out var everyone)) continue;
            var def = faction.Own(everyone);
            var (x, z) = Blueprint.Turn(piece.X, piece.Z, everyone.SizeX, everyone.SizeZ, w, d, cx, cz, turns);
            var r = Fit(player, def, x, z, spots, out int y);
            bool shifted = false;
            if (!IsFit(r) && !def.IsRampart && r is PlaceResult.Uneven or PlaceResult.Blocked or PlaceResult.Crowded or PlaceResult.NoWater)
            {
                for (int dist = 1; dist <= BlueprintShift && !shifted; dist++)
                for (int dz = -dist; dz <= dist && !shifted; dz++)
                for (int dx = -dist; dx <= dist && !shifted; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != dist) continue;
                    var r2 = Fit(player, def, x + dx, z + dz, spots, out int y2);
                    if (!IsFit(r2)) continue;
                    (x, z, y, r, shifted) = (x + dx, z + dz, y2, r2, true);
                }
            }
            spots.Add(new BlueprintSpot(def, x, z, y, r, shifted, -1));
            if (quick && !IsFit(r)) return spots;
        }
        // The building order: storage, homes, farms, work, war, towers, gates, walls, lights; nearest the hall first.
        var hall = TownHall(player);
        long hx = hall != null ? 2L * hall.X + hall.Def.SizeX : 2L * cx, hz = hall != null ? 2L * hall.Z + hall.Def.SizeZ : 2L * cz;
        var order = new List<int>();
        for (int k = 0; k < spots.Count; k++)
            if (spots[k].Fits) order.Add(k);
        long Dist(BlueprintSpot s)
        {
            long dx = 2L * s.X + s.Def.SizeX - hx, dz = 2L * s.Z + s.Def.SizeZ - hz;
            return dx * dx + dz * dz;
        }
        order.Sort((a, b) =>
        {
            int c = BuildRank(spots[a].Def).CompareTo(BuildRank(spots[b].Def));
            if (c == 0) c = Dist(spots[a]).CompareTo(Dist(spots[b]));
            return c != 0 ? c : a.CompareTo(b);
        });
        for (int n = 0; n < order.Count; n++) spots[order[n]] = spots[order[n]] with { Step = n };
        return spots;
    }

    private static bool IsFit(PlaceResult r) => r is PlaceResult.Ok or PlaceResult.CannotAfford or PlaceResult.Locked;

    /// <summary>Where a kind of building comes in a blueprint's building order (lowest first).</summary>
    public static int BuildRank(BuildingDef def) => def.Kind switch
    {
        _ when def.Storage => 0,
        BuildingKind.House => 1,
        BuildingKind.Farm or BuildingKind.Orchard => 2,
        BuildingKind.Barracks => 4,
        BuildingKind.Tower => 5,
        BuildingKind.Gate => 6,
        BuildingKind.Wall => 7,
        BuildingKind.Light => 8,
        _ => 3,
    };

    /// <summary>Whether the building fits at (x, z), also clear of the blueprint's buildings laid out before it.</summary>
    private PlaceResult Fit(int player, BuildingDef def, int x, int z, List<BlueprintSpot> before, out int y)
    {
        var r = CanPlace(player, def, x, z, out y);
        if (r == PlaceResult.Locked)
        {
            // Not yet researched: planned all the same if the ground takes it, the ground's reason if not.
            var ground = CanPlace(player, def, x, z, out y, checkPlayer: false);
            if (!IsFit(ground)) return ground;
        }
        if (!IsFit(r)) return r;
        int x1 = x + def.SizeX - 1, z1 = z + def.SizeZ - 1;
        foreach (var s in before)
        {
            if (!s.Fits) continue;
            int gap = def.IsRampart && s.Def.IsRampart ? 0 : 1;
            int sx1 = s.X + s.Def.SizeX - 1, sz1 = s.Z + s.Def.SizeZ - 1;
            if (x > sx1 + gap || x1 < s.X - gap || z > sz1 + gap || z1 < s.Z - gap) continue;
            return PlaceResult.Crowded;
        }
        return r;
    }

    internal void Apply(BlueprintCommand c)
    {
        var bp = c.Blueprint;
        if (bp.Pieces.Count == 0 || bp.Pieces.Count > Blueprint.MaxPieces) return;
        var (w, d) = bp.Size(_sim.Content);
        if (w > Blueprint.MaxSide || d > Blueprint.MaxSide) return;
        if (c.Hall != 0 && (Buildings.Get(c.Hall) is not { } hall || hall.Owner != c.PlayerId || hall.Def.Kind != BuildingKind.TownHall)) return;
        var spots = LayOut(c.PlayerId, bp, c.X, c.Z, c.Turns);
        if (!spots.Exists(s => s.Fits)) return;
        var order = new BlueprintOrder { Id = _nextBlueprint++, Player = c.PlayerId, Name = bp.Name, Hall = c.Hall };
        var look = LookOf(c.PlayerId);
        foreach (var s in spots)
        {
            if (!s.Fits || s.Result == PlaceResult.Locked && c.Hall != 0) continue; // a governor waits for nothing
            var b = Buildings.Add(c.PlayerId, s.Def, s.X, s.Y, s.Z, look);
            b.State = BuildingState.Planned;
            b.Blueprint = order.Id;
            b.BlueprintStep = s.Step;
        }
        foreach (int i in Workers(c)) order.Builders.Add(U.Id[i]);
        order.Builders.Sort();
        _blueprints.Add(order);
        StepBlueprint(order);
    }

    /// <summary>Takes away the plans of one of the player's blueprints not yet started; what is going up stays.</summary>
    internal void Apply(CancelBlueprintCommand c)
    {
        var all = Buildings.All;
        for (int k = all.Count - 1; k >= 0; k--)
            if (all[k].Blueprint == c.Blueprint && all[k].Owner == c.PlayerId && all[k].Planned) Buildings.Remove(all[k]);
    }

    /// <summary>Every <see cref="BlueprintTicks"/>: each blueprint starts what it can, in its order, and is done once nothing of it is left to build.</summary>
    private void StepBlueprints()
    {
        if (_blueprints.Count == 0 || _sim.Tick % BlueprintTicks != 0) return;
        for (int k = 0; k < _blueprints.Count; k++)
            if (!StepBlueprint(_blueprints[k])) _blueprints.RemoveAt(k--);
    }

    /// <summary>Starts the order's next plans as goods allow; false if nothing of it is left to build.</summary>
    private bool StepBlueprint(BlueprintOrder o)
    {
        var plans = new List<Building>();
        int sites = 0, wallSites = 0;
        foreach (var b in Buildings.All)
        {
            if (b.Blueprint != o.Id || b.Owner != o.Player) continue;
            if (b.Planned) plans.Add(b);
            else if (b.State == BuildingState.Site) { if (b.Def.IsWall) wallSites++; else sites++; }
        }
        if (plans.Count == 0) return sites + wallSites > 0;
        plans.Sort((a, b) => a.BlueprintStep != b.BlueprintStep ? a.BlueprintStep.CompareTo(b.BlueprintStep) : a.Id.CompareTo(b.Id));
        foreach (var plan in plans)
        {
            bool wall = plan.Def.IsWall;
            if (wall ? wallSites >= BlueprintWallSites : sites >= BlueprintSites) continue;
            var r = CanStart(plan);
            if (r == PlaceResult.CannotAfford || r == PlaceResult.Ok && o.Hall != 0 && !CanAffordKeeping(o.Player, plan.Def.Cost)) break; // wait for the goods
            if (r != PlaceResult.Ok || !StartPlan(plan)) continue; // the ground changed under it: it stays a plan
            if (wall) wallSites++; else sites++;
            SendBuilders(o, plan);
        }
        return true;
    }

    /// <summary>The order's workers with nothing to do go to build its building that has just started.</summary>
    private void SendBuilders(BlueprintOrder o, Building site)
    {
        for (int k = 0; k < o.Builders.Count; k++)
        {
            int i = U.IndexOf(o.Builders[k]);
            if (i < 0 || U.Owner[i] != o.Player)
            {
                o.Builders.RemoveAt(k--);
                continue;
            }
            if (U.Job[i] == UnitJob.None && U.Order[i] == UnitOrder.Idle) StartJob(i, UnitJob.Build, site.Id);
        }
    }

    /// <summary>The player's building of blueprint <paramref name="blueprint"/> going up with the fewest builders on it (then the nearest to (x, z), then the lowest id), or null.</summary>
    private Building? NextBlueprintSite(int player, int blueprint, int x, int z)
    {
        Building? best = null;
        int bestWorkers = 0, bestD = 0;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || b.Blueprint != blueprint || !b.WantsBuilders) continue;
            int workers = WorkersAt(b, UnitJob.Build), d = b.ColumnDistance(x, z);
            if (best != null && (workers > bestWorkers || workers == bestWorkers && d >= bestD)) continue;
            (best, bestWorkers, bestD) = (b, workers, d);
        }
        return best;
    }

    private void MixBlueprints(ref ulong h)
    {
        void Mix(ref ulong hh, long v) => hh = (hh ^ (ulong)v) * 1099511628211UL;
        Mix(ref h, _nextBlueprint);
        foreach (var o in _blueprints)
        {
            Mix(ref h, o.Id);
            Mix(ref h, o.Player);
            Mix(ref h, o.Hall);
            foreach (int id in o.Builders) Mix(ref h, id);
        }
    }
}
