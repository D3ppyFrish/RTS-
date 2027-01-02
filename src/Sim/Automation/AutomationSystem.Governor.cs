using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Town governors (<see cref="GovernCommand"/>): a player can put a governor in charge of a town hall, with
/// a focus. Every <see cref="GovernTicks"/> the governor looks over the settlement, the ground within
/// <see cref="GovernRadius"/> columns of the hall, and gives the commands the player would:
///
/// 1. Idle workers there that are not automatic, and that the player has not held with an order of their
///    own, are made automatic, so they find their own jobs.
/// 2. With no site of the player's in the settlement still being built, it places one building, the first
///    that is wanted: a house when fewer than <see cref="HouseHeadroom"/> places are free in the player's
///    housing; a farm when food runs short and every farm is fully worked; then what its focus asks for.
///    Growth wants a storehouse out at the edge of the settlement once the player has
///    <see cref="StorehouseWorkers"/> workers, then a smelter once there is iron ore to smelt. Army wants a
///    barracks. Defence wants a barracks, then a watchtower at each of the four corners
///    <see cref="TowerRing"/> columns out from the hall, those facing the most dry land first (see
///    <see cref="CornersByLand"/>). Every building is placed leaving room for upgrades (see
///    <see cref="LeavesRoomToGrow"/>). After the house and the farm, any focus wants a quarry when stone runs
///    short; with nothing else wanted, a Defence governor walls the town (see AutomationSystem.GovernorWalls.cs),
///    and once the wall is laid strengthens it a tier at a time (see AutomationSystem.GovernorStrengthen.cs). Any
///    governor with nothing else wanted also upgrades its town's buildings one at a time (see
///    AutomationSystem.GovernorUpgrades.cs).
/// 3. The hall trains a worker while the player has fewer than the focus's <see cref="WorkerTarget"/> (with more
///    than one governed town, while its own town is short: see AutomationSystem.Staffing.cs).
///    With Army or Defence, each barracks in the settlement with nothing queued trains a soldier: Army the
///    fighting type the player has fewest of, Defence the ranged type they have fewest of (or else line
///    infantry). Soldiers wait while a wanted building is waiting for goods, so the town keeps up with its
///    army. Nothing is trained without room in the houses, or without a minute's food left for everyone.
/// 4. It researches nothing unless the player lets it (<see cref="GovernorResearchCommand"/>, on in an automated start):
///    research stays the player's choice. The techs its focus needs (farming first,
///    then smelting for Growth, the barracks' soldiers' techs for Army, archery for Defence) are recommended
///    to the player in an alert instead (see <see cref="Recommend"/>, issue #329). Until archery is
///    researched, Defence trains line infantry.
///
/// A captured hall loses its governor. A player who makes all their workers automatic gets houses and
/// farms put up near their hall anyway (see <see cref="Plan"/>); with a governor in that hall, the governor
/// does it instead.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Ticks between a governor's looks at its settlement.</summary>
    public const int GovernTicks = 2 * Tps;
    /// <summary>How far (columns from the middle of the hall) a governor's settlement reaches.</summary>
    public const int GovernRadius = PlanRadius;
    /// <summary>A governor puts up a house when fewer places than this are free in the player's housing.</summary>
    public const int HouseHeadroom = 4;
    /// <summary>Workers the player has before a Growth governor puts up a storehouse.</summary>
    public const int StorehouseWorkers = 10;
    /// <summary>Columns from the hall's middle a Growth governor's storehouse stands at least.</summary>
    public const int StorehouseRing = 12;
    /// <summary>Iron ore in store before a Growth governor puts up a smelter.</summary>
    public const int SmelterOre = 20;
    /// <summary>
    /// Columns (along each axis) from the hall's middle to where a Defence governor puts each watchtower: far enough
    /// out that a stone tower there (5 by 5) keeps its column's gap from the hall grown into a citadel (13 by 13).
    /// </summary>
    public const int TowerRing = 10;
    /// <summary>How far (columns) from each corner spot a Defence governor looks for room for its watchtower.</summary>
    public const int TowerSlack = 4;
    /// <summary>How far (columns from the hall's middle) a Defence governor looks for dry land when choosing which corners get towers first.</summary>
    public const int TowerLook = 32;

    /// <summary>The workers a governor's hall trains up to, by focus.</summary>
    public static int WorkerTarget(GovernorFocus focus) => focus switch
    {
        GovernorFocus.Growth => 30,
        GovernorFocus.Army => 15,
        GovernorFocus.Defence => 20,
        _ => 0,
    };

    private static readonly (int Dx, int Dz)[] TowerCorners = { (-1, -1), (1, -1), (-1, 1), (1, 1) };

    /// <summary>Puts a governor with that focus in charge of the player's own town hall, or takes it away.</summary>
    /// <summary>
    /// The orders that start a player's match automated (issue #325), to be scheduled on the match's first
    /// tick: every worker of theirs automatic, and those trained later too (<see cref="AutomateAllCommand"/>),
    /// their governors researching what their focus needs (<see cref="GovernorResearchCommand"/>, issue #702), and a governor with the <see cref="GovernorFocus.Growth"/> focus in their first town hall (the
    /// finished one with the lowest id). Both are the player's own orders, so they turn off as always and a
    /// replay plays them back. Nothing for a player with no workers and no town hall.
    /// </summary>
    public static List<Command> AutomatedStart(Simulation sim, int player)
    {
        var orders = new List<Command> { new AutomateAllCommand(player, true), new GovernorResearchCommand(player, true) };
        Building? first = null;
        foreach (var b in sim.Buildings.All)
            if (b.Owner == player && b.Def.Kind == BuildingKind.TownHall && (b.Active || sim.Landings.Camp(player) == b)
                && (first == null || b.Id < first.Id))
                first = b;
        if (first != null) orders.Add(new GovernCommand(player, first.Id, GovernorFocus.Growth));
        return orders;
    }

    internal void Apply(GovernCommand c)
    {
        var b = Buildings.Get(c.Building);
        if (b == null || b.Owner != c.PlayerId || b.Def.Kind != BuildingKind.TownHall || b.Planned) return;
        if (!Enum.IsDefined(c.Focus) || !Enum.IsDefined(c.Mode)) return;
        bool off = c.Focus == GovernorFocus.None || c.Mode == GovernorMode.Off;
        b.Governor = off ? GovernorFocus.None : c.Focus;
        b.GovernorMode = off ? GovernorMode.Off : c.Mode;
    }

    /// <summary>True if the hall the player's houses and farms are planned around (see <see cref="Plan"/>) has a governor.</summary>
    private bool Governed(int p) => Economy.TownHall(p) is { Governor: not GovernorFocus.None };

    /// <summary>Each governed town hall, every <see cref="GovernTicks"/>.</summary>
    private void StepGovernors()
    {
        long tick = _sim.Tick;
        var all = Buildings.All;
        for (int k = 0; k < all.Count; k++)
        {
            var hall = all[k];
            if (hall.Governor == GovernorFocus.None || !hall.Active || (tick + hall.Id) % GovernTicks != 0) continue;
            Govern(hall);
        }
    }

    private void Govern(Building hall)
    {
        int p = hall.Owner;
        if (p < 0 || p >= Economy.PlayerCount) return;
        var focus = hall.Governor;
        var mode = hall.GovernorMode;
        int cx = hall.X + hall.Def.SizeX / 2, cz = hall.Z + hall.Def.SizeZ / 2;

        AutomateIdleWorkers(p, cx, cz);

        CallBuilder(p, cx, cz); // a site of the town's nobody is building calls a worker off its gathering (AutomationSystem.SiteCalls.cs)

        Refresh();
        if (p >= _stats.Count) return;
        var s = _stats[p];

        // One building at a time: none while a site of the player's in the settlement is still going up.
        // What it does is noted for the hall's panel (AutomationSystem.GovernorReport.cs); the note decides nothing.
        bool saving = false;
        if (TownRuin(hall) is { } ruin) Note(hall, s, GovernorTask.Rebuilding, ruin.Def); // put back by StepRebuild
        else Note(hall, s, GovernorTask.Watching);
        if (!SiteNear(p, cx, cz))
        {
            var (def, x, z) = Wanted(p, hall, focus, mode, s, cx, cz);
            if (def != null)
            {
                if (Economy.CanAffordKeeping(p, def.Cost))
                {
                    Issue(new BuildCommand(p, Array.Empty<int>(), def.Id, x, z));
                    Refresh();
                    Note(hall, s, GovernorTask.Building, def);
                }
                else
                {
                    saving = true;
                    Note(hall, s, GovernorTask.Saving, def);
                    // The town's gatherers are moved over to the good it is short of (AutomationSystem.GovernorGather.cs).
                    if (Shortfall(p, def.Cost) is { Need: > 0 } shortOf) GatherForPlan(p, hall, shortOf.Good, cx, cz);
                }
            }
            else if (GovernorBlueprint(p, hall, mode, cx, cz) is { } blueprint) { Refresh(); Note(hall, s, GovernorTask.Blueprint, blueprint: blueprint); } // AutomationSystem.GovernorBlueprints.cs
            else if (mode == GovernorMode.Zones ? LayWallZones(p)
                : focus == GovernorFocus.Defence ? LayWall(p, s, cx, cz)
                : NearestThreat(p, cx, cz) != null && LayWall(p, s, cx, cz, threatOnly: true)) { Refresh(); Note(hall, s, GovernorTask.Walling); }
            // A road on its turn comes before the upgrades and the wall: it is cheap, and those would spend the stone down first.
            else if ((_sim.Tick + hall.Id) % RoadTicks == 0 && LayRoad(p, hall, s)) { Refresh(); Note(hall, s, GovernorTask.Paving); } // roads (GovernorRoads)
            else if (UpgradeTown(p, hall, s, focus, mode, cx, cz)) { Refresh(); Note(hall, s, GovernorTask.Upgrading); } // issue #445
            else if (StrengthenWall(p, s, focus, mode, cx, cz)) { Refresh(); Note(hall, s, GovernorTask.Strengthening); } // issue #423
            else if (GrowSpeciality(p, hall, s, mode, cx, cz) is { } grown) { Refresh(); Note(hall, s, GovernorTask.Building, grown); } // AutomationSystem.GovernorSpeciality.cs
            else GrowTown(p, hall, s, cx, cz); // the staffed town's next upgrade, saved up for (AutomationSystem.GovernorGrowth.cs)
        }
        else if (SiteGoingUp(p, cx, cz) is { } going) Note(hall, s, GovernorTask.Building, going);

        // A worker at the hall, while the player has fewer than the focus wants (with more governed towns, while
        // this town is short: see AutomationSystem.Staffing.cs).
        if (hall.Queue.Count == 0 && WantsWorker(hall, s) && HasRoom(s))
        {
            var worker = TrainableAt(hall, p, d => d.Role == UnitRole.Worker);
            if (worker != null && CanPay(p, s, worker.Cost))
            {
                Issue(new TrainCommand(p, hall.Id, worker.Id));
                Refresh();
            }
        }

        // With nothing else to say, what the town waits for: a tech, or goods for its next worker (AutomationSystem.GovernorFood.cs).
        if (_reports.TryGetValue(hall.Id, out var said) && said.Task == GovernorTask.Watching && said.Tick == _sim.Tick
            && NoteWaiting(hall, s, cx, cz)) saving = true;

        StaffSmelter(p, hall, s, cx, cz); // a worker at the smelter while the town wants iron for its hall (AutomationSystem.GovernorGrowth.cs)

        TendForest(hall, s, cx, cz); // foresters while wood is short, and the den keeping the town from the woods (AutomationSystem.GovernorWood.cs)

        if (!saving && !(_reports.TryGetValue(hall.Id, out var now) && now.Task == GovernorTask.Saving && now.Tick == _sim.Tick))
            EaseGlut(p, hall); // gatherers off a good piled up, to one the town is short of (AutomationSystem.GovernorGather.cs)

        DefendTown(hall, focus, cx, cz); // town guard, alarm and calls for help (AutomationSystem.TownDefence.cs)

        DefendFields(hall, cx, cz); // smudge fires, early harvests and firebrands against a locust swarm (AutomationSystem.GovernorLocusts.cs)

        if (saving) return;

        bool guard = focus == GovernorFocus.Growth && mode == GovernorMode.On && s.Workers >= ThreatWorkers && NearestThreat(p, cx, cz) != null;
        if (focus is not (GovernorFocus.Army or GovernorFocus.Defence) && !guard) return;
        int soldiers = guard ? Soldiers(p) : 0;
        long r2 = (long)GovernFar * GovernFar;
        var all = Buildings.All;
        for (int k = 0; k < all.Count; k++)
        {
            var b = all[k];
            if (b.Owner != p || !b.Active || b.Def.Kind != BuildingKind.Barracks || b.Queue.Count > 0) continue;
            if (b.CentreDistance2(cx, cz) > 4 * r2) continue; // CentreDistance2 is in half-columns
            if (!HasRoom(s) || guard && soldiers >= GrowthGuard) return;
            var soldier = NextSoldier(b, p, focus);
            if (soldier == null || !CanPay(p, s, soldier.Cost)) continue;
            Issue(new TrainCommand(p, b.Id, soldier.Id));
            Refresh();
            soldiers++;
        }
    }

    /// <summary>The player's fighting units, and those queued.</summary>
    private int Soldiers(int p)
    {
        int n = 0;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Owner[i] == p && Fights(_sim.Content.Units[u.Def[i]].Role)) n++;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p) continue;
            foreach (int q in b.Queue)
                if (Fights(_sim.Content.Units[q].Role)) n++;
        }
        return n;
    }

    /// <summary>
    /// What the focus builds and trains that needs techs, in order, each with the tech it needs: what farms need,
    /// then for Growth what smelters need, for Army what each fighting unit at the barracks needs, for Defence
    /// what its ranged units need. Which techs these are comes from the data. The governor researches none of
    /// them itself: they are what <see cref="Recommend"/> recommends to the player (issue #329).
    /// </summary>
    private IEnumerable<(TechDef Tech, BuildingDef? Building, UnitDef? Unit)> TechWants(int p, GovernorFocus focus)
    {
        var farm = Wants(p, BuildingKind.Farm);
        if (farm != null)
            foreach (var t in farm.Requires) yield return (t, farm, null);
        if (focus == GovernorFocus.Growth)
        {
            var smelter = Wants(p, BuildingKind.Smelter);
            if (smelter != null)
                foreach (var t in smelter.Requires) yield return (t, smelter, null);
            if (LockedHallTier(p) is { } grow) // the hall's next tier (AutomationSystem.GovernorGrowth.cs)
                foreach (var t in grow.Requires) yield return (t, grow, null);
            yield break;
        }
        var barracks = Wants(p, BuildingKind.Barracks);
        if (barracks == null) yield break;
        foreach (var d in FightersAt(p, barracks))
        {
            if (focus == GovernorFocus.Defence && d.Role != UnitRole.Ranged) continue;
            foreach (var t in d.Requires) yield return (t, null, d);
        }
        // A Defence governor strengthens its wall (issue #423): the next tier its walls are waiting on a tech for.
        if (focus == GovernorFocus.Defence && LockedWallTier(p) is { } tier)
            foreach (var t in tier.Requires) yield return (t, tier, null);
        if (LockedHallTier(p) is { } hallTier) // the hall's next tier (AutomationSystem.GovernorGrowth.cs)
            foreach (var t in hallTier.Requires) yield return (t, hallTier, null);
    }

    /// <summary>The upgrade a finished wall or gate of the player's waits on a tech for (masonry, for stone), or null.</summary>
    private BuildingDef? LockedWallTier(int p)
    {
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Active && b.Def.IsWall && b.Def.FacingOf == null && b.Def.Upgrade is { } to && !Economy.Unlocked(p, to))
                return to;
        return null;
    }

    /// <summary>The fighting units of the player's faction the barracks trains, in its order.</summary>
    private IEnumerable<UnitDef> FightersAt(int p, BuildingDef barracks)
    {
        foreach (var id in barracks.Trains)
        {
            if (!_sim.Content.TryGetUnit(id, out var d) || !Fights(d.Role)) continue;
            if (d.Faction != null && d.Faction != Economy.Faction(p)) continue;
            yield return d;
        }
    }

    /// <summary>The first building of that kind (in data order) the player's faction could build, techs aside; null if none.</summary>
    private BuildingDef? Wants(int p, BuildingKind kind)
    {
        foreach (var d in _sim.Content.Buildings)
            if (d.Kind == kind && !d.FromDen && d.UpgradeOf == null && d.FacingOf == null && (d.Faction == null || d.Faction == Economy.Faction(p)))
                return d;
        return null;
    }

    /// <summary>The tech to research first on the way to <paramref name="want"/>: it, or one it needs; null if the player has it.</summary>
    private TechDef? FirstMissing(int p, TechDef want)
    {
        for (int depth = 0; depth < 16; depth++)
        {
            if (Economy.HasTech(p, want)) return null;
            var before = Economy.MissingTech(p, want.Requires);
            if (before == null) return want;
            want = before;
        }
        return null;
    }

    /// <summary>Makes the player's idle, manual workers in the settlement automatic (those they held are left alone).</summary>
    private void AutomateIdleWorkers(int p, int cx, int cz)
    {
        var u = U;
        List<int>? ids = null;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Auto[i] || u.Held[i] || !IsWorker(i) || !Idle(i)) continue;
            if (!InSettlement(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz)) continue;
            (ids ??= new List<int>()).Add(u.Id[i]);
        }
        if (ids != null) Issue(new AutomateCommand(p, ids.ToArray(), true));
    }

    private static bool InSettlement(int x, int z, int cx, int cz)
    {
        long dx = x - cx, dz = z - cz;
        return dx * dx + dz * dz <= (long)GovernRadius * GovernRadius;
    }

    /// <summary>True if a site of the player's (not a plan) stands in the settlement.</summary>
    private bool SiteNear(int p, int cx, int cz)
    {
        long r2 = 4L * GovernFar * GovernFar;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.State == BuildingState.Site && b.CentreDistance2(cx, cz) <= r2) return true;
        return false;
    }

    /// <summary>True if the player has a building of that kind (built or being built, not planned) within <paramref name="radius"/> columns of (cx, cz).</summary>
    private bool HasNear(int p, BuildingKind kind, int cx, int cz, int radius)
    {
        long r2 = 4L * radius * radius;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == kind && !b.Planned && b.CentreDistance2(cx, cz) <= r2) return true;
        return false;
    }

    /// <summary>
    /// The building the settlement wants next and where it goes, or (null, ..) if it wants none or there is
    /// no room for it.
    /// </summary>
    private (BuildingDef? Def, int X, int Z) Wanted(int p, Building hall, GovernorFocus focus, GovernorMode mode, Stats s, int cx, int cz)
    {
        int x, z;
        BuildingDef? def;
        if (s.Housing - (s.Population + s.Waiting) < HouseHeadroom && (def = Unlocked(p, BuildingKind.House)) != null
            && Spot(p, def, hall, mode, out x, out z))
            return (def, x, z);
        bool foodShort = s.Stock[(int)Good.Food] < FoodShort;
        if (foodShort && s.FreeFarmSlots == 0 && s.FarmSlots < Math.Max(2, s.Workers / 3)
            && (def = Unlocked(p, BuildingKind.Farm)) != null && Spot(p, def, hall, mode, out x, out z))
            return (def, x, z);
        if (WantedFoodHut(p, hall, mode, s, cx, cz) is { Def: not null } hut) return hut; // food without farms (AutomationSystem.GovernorFood.cs)
        if (WantedForest(p, hall, mode, s, cx, cz) is { Def: not null } forest) return forest; // wood grown at home (AutomationSystem.GovernorWood.cs)
        if (WantsQuarry(p, s, cx, cz, StoneWanted(p, hall, s, cx, cz), StoneAhead(p, hall)) && (def = QuarryFor(p, Good.Stone)) != null && Spot(p, def, hall, mode, out x, out z))
            return (def, x, z);
        if (WantedCamp(p, mode, cx, cz) is { Def: not null } c) return c; // a storehouse by far work (AutomationSystem.GovernorCamps.cs)
        // A smelter for the iron the town's next upgrade takes (AutomationSystem.GovernorGrowth.cs).
        if (WantsSmelterFor(p, hall, s, cx, cz) && (def = Unlocked(p, BuildingKind.Smelter)) != null && Spot(p, def, hall, mode, out x, out z))
            return (def, x, z);
        // And, in On mode, a mine for its ore before the rest (it stands by ore beyond the settlement, see WantedBeyond).
        if (mode == GovernorMode.On && WantsIronFor(p, hall, s, cx, cz) && WantedMine(p, hall, s, cx, cz, () => OreSpot(cx, cz)) is { Def: not null } mine)
            return mine;

        bool threat =mode == GovernorMode.On && s.Workers >= ThreatWorkers && NearestThreat(p, cx, cz) != null;
        switch (focus)
        {
            case GovernorFocus.Growth:
                if (s.Workers >= StorehouseWorkers && !HasNear(p, BuildingKind.Storehouse, cx, cz, GovernFar)
                    && (def = Unlocked(p, BuildingKind.Storehouse)) != null)
                {
                    var store = def;
                    if (Spot(p, store, hall, mode, out x, out z, (bx, bz) => Far(store, bx, bz, cx, cz, StorehouseRing))) return (store, x, z);
                }
                if (!s.Smelter && s.Stock[(int)Good.IronOre] >= SmelterOre && !HasNear(p, BuildingKind.Smelter, cx, cz, GovernFar)
                    && (def = Unlocked(p, BuildingKind.Smelter)) != null && Spot(p, def, hall, mode, out x, out z))
                    return (def, x, z);
                if (threat && !HasNear(p, BuildingKind.Barracks, cx, cz, GovernFar) && (def = Unlocked(p, BuildingKind.Barracks)) != null
                    && Spot(p, def, hall, mode, out x, out z))
                    return (def, x, z);
                break;
            case GovernorFocus.Army or GovernorFocus.Defence:
                if (!HasNear(p, BuildingKind.Barracks, cx, cz, GovernFar) && (def = Unlocked(p, BuildingKind.Barracks)) != null
                    && Spot(p, def, hall, mode, out x, out z))
                    return (def, x, z);
                if (focus == GovernorFocus.Defence && (def = Unlocked(p, BuildingKind.Tower)) != null)
                {
                    var corners = CornersByLand(cx, cz);
                    if (mode == GovernorMode.Zones)
                    {
                        // Each tower in turn as near the next corner as the military zones allow.
                        int n = CountNear(p, BuildingKind.Tower, cx, cz, GovernFar);
                        if (n < corners.Length && Spot(p, def, hall, mode, cx + corners[n].Dx * TowerRing, cz + corners[n].Dz * TowerRing, TowerSlack, out x, out z))
                            return (def, x, z);
                        break;
                    }
                    foreach (var (dx, dz) in corners)
                    {
                        int tx = cx + dx * TowerRing, tz = cz + dz * TowerRing;
                        if (HasNear(p, BuildingKind.Tower, tx, tz, TowerSlack + 1)) continue;
                        if (Spot(p, def, hall, mode, tx, tz, TowerSlack, out x, out z)) return (def, x, z);
                    }
                }
                break;
        }
        return mode == GovernorMode.On ? WantedBeyond(p, hall, s, cx, cz) : (null, 0, 0);
    }

    /// <summary>
    /// The four tower corners, those that face the most dry land first (see <see cref="LandBeyond"/>): enemies
    /// on foot come from there, not across water. Ties keep the order of <see cref="TowerCorners"/>.
    /// </summary>
    private (int Dx, int Dz)[] CornersByLand(int cx, int cz)
    {
        var land = new int[TowerCorners.Length];
        var order = new int[TowerCorners.Length];
        for (int k = 0; k < order.Length; k++)
        {
            order[k] = k;
            land[k] = LandBeyond(cx, cz, TowerCorners[k].Dx, TowerCorners[k].Dz);
        }
        // A stable insertion sort, most land first.
        for (int i = 1; i < order.Length; i++)
            for (int j = i; j > 0 && land[order[j]] > land[order[j - 1]]; j--)
                (order[j], order[j - 1]) = (order[j - 1], order[j]);
        var corners = new (int, int)[order.Length];
        for (int k = 0; k < order.Length; k++) corners[k] = TowerCorners[order[k]];
        return corners;
    }

    /// <summary>
    /// Columns of dry land (their top is solid ground, not water, ice or lava) in the quarter of the map
    /// that way (<paramref name="dx"/>, <paramref name="dz"/>) from the hall's middle, from
    /// <see cref="TowerRing"/> out to <see cref="TowerLook"/> columns away. Off the map counts as none.
    /// </summary>
    private int LandBeyond(int cx, int cz, int dx, int dz)
    {
        var w = World;
        int n = 0;
        long near = (long)TowerRing * TowerRing, far = (long)TowerLook * TowerLook;
        for (int a = 0; a <= TowerLook; a++)
        for (int b = 0; b <= TowerLook; b++)
        {
            long d = (long)a * a + (long)b * b;
            if (d < near || d > far) continue;
            int x = cx + dx * a, z = cz + dz * b;
            if (x < 0 || z < 0 || x >= w.SizeX || z >= w.SizeZ) continue;
            if (DryLand(w, x, z)) n++;
        }
        return n;
    }

    /// <summary>True if the column's highest block is solid ground units can walk on, not water, ice or lava.</summary>
    private static bool DryLand(VoxelWorld w, int x, int z)
    {
        for (int y = w.SizeY - 1; y >= 0; y--)
        {
            var t = w.Get(x, y, z);
            if (t == BlockType.Air || BlockInfo.IsLeaves(t)) continue;
            return t is not (BlockType.Water or BlockType.Ice or BlockType.Lava) && BlockInfo.CanStandOn(t);
        }
        return false;
    }

    /// <summary>True if a building with its corner at (x, z) has its middle at least <paramref name="ring"/> columns from (cx, cz).</summary>
    private static bool Far(BuildingDef def, int x, int z, int cx, int cz, int ring)
    {
        long dx = x + def.SizeX / 2 - cx, dz = z + def.SizeZ / 2 - cz;
        return dx * dx + dz * dz >= (long)ring * ring;
    }

    /// <summary>True if there is room in the player's housing for one more unit beyond those waiting.</summary>
    private static bool HasRoom(Stats s) => s.Population + s.Waiting < s.Housing;

    /// <summary>True if the player can pay (as repeating training checks) and keep their reserves (see <see cref="ReserveCommand"/>).</summary>
    private bool CanPay(int p, Stats s, GoodAmount[] cost)
    {
        foreach (var c in cost)
            if (s.Stock[(int)c.Good] < c.Amount + Economy.Reserve(p, c.Good)) return false;
        return true;
    }

    /// <summary>Workers queued or owed at the player's buildings.</summary>
    private int WorkersQueued(int p)
    {
        int n = 0;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p) continue;
            foreach (int q in b.Queue)
                if (_sim.Content.Units[q].Role == UnitRole.Worker) n++;
        }
        return n;
    }

    /// <summary>The first unit (in the building's list) that it trains, the player may train, and that matches.</summary>
    private UnitDef? TrainableAt(Building b, int p, Func<UnitDef, bool> match)
    {
        foreach (var id in b.Def.Trains)
            if (_sim.Content.TryGetUnit(id, out var d) && match(d) && Economy.Unlocked(p, d)) return d;
        return null;
    }

    private static bool Fights(UnitRole r) => r is UnitRole.LineInfantry or UnitRole.HeavyInfantry or UnitRole.Ranged or UnitRole.Cavalry;

    /// <summary>
    /// The soldier a governor trains next at barracks b: of the types it trains that the player may train
    /// (ranged only for Defence, if there are any; none paid for in clan honour), the one the player has fewest of; the
    /// first in the list on a tie.
    /// </summary>
    private UnitDef? NextSoldier(Building b, int p, GovernorFocus focus)
    {
        var options = new List<UnitDef>();
        foreach (var id in b.Def.Trains)
            if (_sim.Content.TryGetUnit(id, out var d) && Fights(d.Role) && d.Honour == 0 && d.Mana <= Economy.Player(p).Mana && Economy.Unlocked(p, d)) options.Add(d); // nothing paid for in honour, nor mana it has not got
        if (focus == GovernorFocus.Defence)
        {
            var ranged = options.FindAll(d => d.Role == UnitRole.Ranged);
            options = ranged.Count > 0 ? ranged : options.FindAll(d => d.Role == UnitRole.LineInfantry);
        }
        if (options.Count == 0) return null;
        var counts = new int[options.Count];
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p) continue;
            for (int k = 0; k < options.Count; k++)
                if (u.Def[i] == options[k].Index) counts[k]++;
        }
        foreach (var q in Buildings.All)
        {
            if (q.Owner != p) continue;
            foreach (int d in q.Queue)
                for (int k = 0; k < options.Count; k++)
                    if (d == options[k].Index) counts[k]++;
        }
        int best = 0;
        for (int k = 1; k < options.Count; k++)
            if (counts[k] < counts[best]) best = k;
        return options[best];
    }
}
