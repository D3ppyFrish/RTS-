using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// Keeping a governed town in wood (issue #720). Automatic workers keep clear of dens the player knows of
/// (AutomationSystem.Dens.cs), so once the woods by a town were cut and the only trees in reach lay past a den, the
/// town ran out of wood for good: on seed 3 up to 18 workers stood idle for 20 minutes and nothing more was built.
///
/// So a governor grows its own wood. While the town has less than <see cref="ForestWoodShort"/> wood and a den keeps its
/// workers from the woods (see <see cref="DenBlockingWood"/>: a worker was turned back from wood by it and none has
/// found wood since), it puts up a forester's lodge (the faction's first building that plants) after houses and food: at
/// least <see cref="ForestFrom"/> columns from the hall, with the way there clear of known dens, and room round it for
/// <see cref="ForestRoomLeast"/> saplings; a second once the first is fully worked (at most <see cref="ForestLodges"/>).
/// Woods merely far off are left to the workers, who walk out to them. A lodge's rounds give no goods, so automatic workers
/// leave it alone: the governor sends the town's workers to it itself, one a look (idle ones first, then a gatherer it
/// can spare, as in AutomationSystem.GovernorGather.cs), while wood is short, and lets them go back to other work once
/// the town has <see cref="ForestWoodPlenty"/>. The trees grow up by the town, and the town's wood cutters fell them.
///
/// The player is told: the governor's report names the den that keeps the workers from the woods (see
/// <see cref="GovernorReport.Den"/>), says when the town is planting trees, and a
/// <see cref="GameEventKind.DenBlocksWood"/> alert (once per den) points at the den, as clearing it opens the woods.
/// The governor does not send soldiers at the den: a pack guarding its den fights hard, and a Growth town has few.
/// The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Wood in hand under which a governor plants (lays out a lodge, sends foresters).</summary>
    public const int ForestWoodShort = 200;
    /// <summary>Wood in hand at which a governor lets its foresters go.</summary>
    public const int ForestWoodPlenty = 600;
    /// <summary>Columns from the hall's middle a forester's lodge stands at least: out of the town's way.</summary>
    public const int ForestFrom = 10;
    /// <summary>Fewest saplings a lodge's ground must have room for.</summary>
    public const int ForestRoomLeast = 6;
    /// <summary>Forester's lodges a town has at most.</summary>
    public const int ForestLodges = 2;
    /// <summary>How long (ticks) a worker turned back from wood by a den, with nobody finding wood since, counts as the den blocking the woods.</summary>
    public const int DenWoodTicks = 20 * Tps;
    /// <summary>Ticks a governor waits after finding no room for a lodge before looking again.</summary>
    public const int ForestLookTicks = 60 * Tps;

    // By player: the last den that turned a worker back from wood and when, and when a worker last found wood. Only looked up.
    private readonly Dictionary<int, (int Lair, long Tick)> _denWood = new();
    private readonly Dictionary<int, long> _woodFound = new();
    // By hall: no lodge looked for before this tick (no room last time). Only looked up.
    private readonly Dictionary<int, long> _forestLook = new();
    // Dens (player * 2^32 + lair id) the player was told of as blocking the woods. Only looked up.
    private readonly HashSet<long> _denTold = new();

    /// <summary>Notes that one of the player's automatic workers was turned back from wood by the den (from FindGather).</summary>
    private void NoteDenWood(int p, Lair den) => _denWood[p] = (den.Id, _sim.Tick);

    /// <summary>
    /// The den that keeps the player's automatic workers from the woods: one turned a worker back from a wood block
    /// within the last <see cref="DenWoodTicks"/>, and no worker of theirs found wood to cut since. Null if none, or if
    /// it is no longer shunned (cleared, its pack gone).
    /// </summary>
    public Lair? DenBlockingWood(int p)
    {
        if (!_denWood.TryGetValue(p, out var d) || d.Tick < _sim.Tick - DenWoodTicks) return null;
        if (_woodFound.TryGetValue(p, out long found) && found >= d.Tick - DenWoodTicks / 2) return null;
        var lair = _sim.Monsters.GetLair(d.Lair);
        if (lair == null || lair.Cleared || lair.Pack.Count == 0 || Economy.SparesWorkers(p)) return null;
        return lair;
    }

    /// <summary>The forester's lodge the player's faction can build (the first building in the data that plants), or null.</summary>
    private BuildingDef? ForesterLodge(int p)
    {
        foreach (var d in _sim.Content.Buildings)
            if (d.Plants > 0 && d.UpgradeOf == null && Economy.Unlocked(p, d)) return d;
        return null;
    }

    /// <summary>The forester's lodge the town wants, and where it goes; (null, ..) if none (see above).</summary>
    private (BuildingDef? Def, int X, int Z) WantedForest(int p, Building hall, GovernorMode mode, Stats s, int cx, int cz)
    {
        if (s.Stock[(int)Good.Wood] >= ForestWoodShort || ForesterLodge(p) is not { } def) return (null, 0, 0);
        if (DenBlockingWood(p) == null) return (null, 0, 0);
        int lodges = 0;
        bool free = false;
        foreach (var b in TownLodges(p, hall, cx, cz, built: false))
        {
            lodges++;
            if (!b.Active || Foresters(p, b, null) < b.Def.WorkerSlots) free = true;
        }
        if (free || lodges >= ForestLodges) return (null, 0, 0);
        if (_forestLook.TryGetValue(hall.Id, out long next) && _sim.Tick < next) return (null, 0, 0);
        if (Spot(p, def, hall, mode, out int x, out int z, (bx, bz) => ForestGround(p, def, cx, cz, bx, bz))) return (def, x, z);
        _forestLook[hall.Id] = _sim.Tick + ForestLookTicks;
        return (null, 0, 0);
    }

    /// <summary>
    /// Ground for a lodge with its corner at (x, z): its middle <see cref="ForestFrom"/> or more from the hall's middle
    /// (cx, cz), the straight way there past no den the workers shun, and room for <see cref="ForestRoomLeast"/> saplings.
    /// </summary>
    private bool ForestGround(int p, BuildingDef def, int cx, int cz, int x, int z)
    {
        int mx = x + def.SizeX / 2, mz = z + def.SizeZ / 2;
        if (!Far(def, x, z, cx, cz, ForestFrom) || PastDen(p, cx, cz, mx, mz)) return false;
        return Economy.PlantingRoom(def, x, z, ForestRoomLeast) >= ForestRoomLeast;
    }

    /// <summary>The player's forester's lodges in the hall's town (finished only, or sites too), in building order.</summary>
    private IEnumerable<Building> TownLodges(int p, Building hall, int cx, int cz, bool built)
    {
        long r2 = 4L * GovernFar * GovernFar;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || b.Def.Plants <= 0 || b.Planned || built && !b.Active || b.CentreDistance2(cx, cz) > r2) continue;
            if (GoverningHall(p, b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) != hall.Id) continue;
            yield return b;
        }
    }

    /// <summary>The player's workers at the lodge, counting only automatic ones when <paramref name="ids"/> is given (and adding their ids to it).</summary>
    private int Foresters(int p, Building lodge, List<int>? ids)
    {
        var u = U;
        int n = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || u.Job[i] != UnitJob.Quarry || u.JobTarget[i] != lodge.Id) continue;
            if (ids != null)
            {
                if (!u.Auto[i]) continue;
                ids.Add(u.Id[i]);
            }
            n++;
        }
        return n;
    }

    /// <summary>
    /// The governor's foresters, on each look: while the town is short of wood, one more of its workers to each lodge
    /// with a free place; once it has plenty, the automatic ones go back to other work. Notes the town's planting in the
    /// report when it has nothing else to say, and the den keeping it from the woods (with an alert, once per den).
    /// </summary>
    private void TendForest(Building hall, Stats s, int cx, int cz)
    {
        int p = hall.Owner;
        int wood = s.Stock[(int)Good.Wood];
        var den = DenBlockingWood(p);
        if (den != null && wood < ForestWoodShort && _denTold.Add(((long)p << 32) | (uint)den.Id)) _sim.Events.DenBlocksWood(p, den);

        Building? planting = null;
        foreach (var lodge in TownLodges(p, hall, cx, cz, built: true))
        {
            var auto = new List<int>();
            int at = Foresters(p, lodge, auto);
            if (wood >= ForestWoodPlenty)
            {
                if (auto.Count == 0) continue;
                var ids = auto.ToArray();
                Issue(new StopCommand(p, ids));
                Issue(new AutomateCommand(p, ids, true));
                continue;
            }
            if (at < lodge.Def.WorkerSlots && (at > 0 || wood < ForestWoodShort) && SpareWorker(p, hall, s, cx, cz) is int w)
            {
                Issue(new WorkCommand(p, new[] { U.Id[w] }, lodge.Id));
                if (U.Job[w] == UnitJob.Quarry && U.JobTarget[w] == lodge.Id) { at++; ForestersSent++; }
            }
            if (at > 0) planting ??= lodge;
        }

        if (_reports.TryGetValue(hall.Id, out var said) && said.Task == GovernorTask.Watching && said.Tick == _sim.Tick)
        {
            if (planting != null) Note(hall, s, GovernorTask.Planting, planting.Def);
            else if (den != null && wood < ForestWoodShort) Note(hall, s, GovernorTask.Blocked);
        }
    }

    /// <summary>Workers governors sent to plant trees, so far. Bookkeeping: it decides nothing.</summary>
    public int ForestersSent { get; private set; }

    /// <summary>
    /// A worker of the hall's town the governor can send to a lodge (its index), or null: the idle automatic one nearest
    /// the hall, else the automatic gatherer with empty hands nearest it that gathers what is needed (a food gatherer only
    /// while food is not short), as <see cref="GatherForPlan"/> picks. Workers the player holds, taking cover or on their
    /// way to another town are left alone.
    /// </summary>
    private int? SpareWorker(int p, Building hall, Stats s, int cx, int cz)
    {
        var u = U;
        long r2 = 4L * GovernFar * GovernFar;
        int idle = -1, gatherer = -1;
        long idleD = 0, gatherD = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Hp[i] <= 0 || !IsWorker(i) || u.Illusion[i] != 0 || !u.Auto[i] || u.Held[i] || u.Aboard[i] != 0) continue;
            int id = u.Id[i];
            if (u.Called[i] > 0 || u.Rout[i] != 0 || _braving.Contains(id) || _cover.ContainsKey(id) || _posting.ContainsKey(id)) continue;
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            long d = hall.CentreDistance2(x, z);
            if (d > r2 || GoverningHall(p, x, z) != hall.Id) continue;
            if (Idle(i))
            {
                if (idle < 0 || d < idleD) (idle, idleD) = (i, d);
                continue;
            }
            if (u.Job[i] != UnitJob.Gather || u.CarryAmount[i] > 0 || u.Order[i] != UnitOrder.Idle || !GathersAsNeeded(PrioritiesOf(i))) continue;
            if (Harvest.Yields(u.JobBlock[i], out var g) && g == Good.Food && s.Stock[(int)Good.Food] < PlanFoodSpare) continue;
            if (gatherer < 0 || d < gatherD) (gatherer, gatherD) = (i, d);
        }
        return idle >= 0 ? idle : gatherer >= 0 ? gatherer : null;
    }
}
