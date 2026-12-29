using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.Automation;

/// <summary>
/// Food without farms (issue #702). Farms need a tech (Farming), and a governor researches nothing (research is the
/// player's choice, see <see cref="Recommend"/>). A governed town whose player never researched Farming used to stop
/// growing once the berries round it were picked: food sat too low to train another worker, every worker cut wood, and
/// the hall's report said all was well.
///
/// So, while food is short (less than <see cref="FoodShort"/>) and no farm can be built, a governor puts up the food
/// buildings that need no tech: a hunter's lodge by the den of the nearest herd of wild game the player has seen within
/// <see cref="GovernFar"/> columns of the hall (with game to spare, more than <see cref="EconomySystem.HerdKeep"/>, and
/// no lodge of theirs already hunting it), else, every <see cref="FishLookTicks"/>, a fishing hut at the water's edge in
/// the town; and a storehouse by one standing <see cref="CampFar"/> columns or more from storage (as for a work camp,
/// see AutomationSystem.GovernorCamps.cs). One at a time, none while a food building of the town still has a free
/// place (or is going up), and no
/// more than <see cref="FoodHuts"/> in all. Automatic workers staff them as they would any quarry when food is wanted.
///
/// Whatever it builds, its report says plainly what the town is waiting for (see <see cref="GovernorTask.Waiting"/>):
/// the tech farms need, while food is short and no farm can be built; else, saving for the next worker the hall
/// wants (see <see cref="GovernorTask.Saving"/> with a unit), with the town's gatherers moved over to the good it is
/// short of (AutomationSystem.GovernorGather.cs). The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Most food buildings without farms (hunter's lodges and fishing huts) a governor puts up in its town.</summary>
    public const int FoodHuts = 3;
    /// <summary>How far (columns) from a herd's den a governor looks for room for its hunter's lodge.</summary>
    public const int LodgeSlack = 8;
    /// <summary>Ticks between a governor's looks for room for a fishing hut (a costly search along the shore).</summary>
    public const int FishLookTicks = 15 * GovernTicks;

    /// <summary>True if the town is short of food and no farm can be built: farms are locked, or the faction has none.</summary>
    private bool FoodShortNoFarms(int p, Stats s) =>
        s.Stock[(int)Good.Food] < FoodShort && Unlocked(p, BuildingKind.Farm) == null;

    /// <summary>The food building without farms the town wants next and where (see above), or (null, ..).</summary>
    private (BuildingDef? Def, int X, int Z) WantedFoodHut(int p, Building hall, GovernorMode mode, Stats s, int cx, int cz)
    {
        if (!FoodShortNoFarms(p, s)) return (null, 0, 0);
        int huts = 0;
        Building? farOff = null;
        long r2 = 4L * GovernFar * GovernFar;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || b.Planned || !b.Def.IsQuarry || !b.Def.Gives(Good.Food) || b.CentreDistance2(cx, cz) > r2) continue;
            huts++;
            if (!b.Active) return (null, 0, 0); // one going up already
            if (farOff == null && Economy.NearestStorage(p, b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) is var store
                && (store == null || store.ColumnDistance(b.X + b.Def.SizeX / 2, b.Z + b.Def.SizeZ / 2) >= CampFar)) farOff = b;
            bool game = b.Def.Hunts <= 0 || Economy.GameInReach(b) > EconomySystem.HerdKeep;
            if (game && _working.GetValueOrDefault(b.Id) < b.Def.WorkerSlots) return (null, 0, 0); // a free place to fill first
        }
        // A storehouse by a food building far from storage, so its catch is not walked all the way home.
        if (farOff != null && !StoreSiteNear(p, farOff) && Unlocked(p, BuildingKind.Storehouse) is { } storehouse
            && CountNear(p, BuildingKind.Storehouse, cx, cz, GovernFar) < CampMost
            && Spot(p, storehouse, hall, mode, farOff.X + farOff.Def.SizeX / 2, farOff.Z + farOff.Def.SizeZ / 2, CampSlack, out int sx, out int sz))
            return (storehouse, sx, sz);
        if (huts >= FoodHuts) return (null, 0, 0);

        if (FoodHutDef(p, shore: false) is { } lodge && HerdToHunt(p, lodge, cx, cz) is { } herd
            && Spot(p, lodge, hall, mode, herd.X, herd.Z, LodgeSlack, out int x, out int z, (bx, bz) => Within(lodge, bx, bz, cx, cz, GovernFar)))
            return (lodge, x, z);
        if ((_sim.Tick + hall.Id) % FishLookTicks == 0 && FoodHutDef(p, shore: true) is { } hut
            && Spot(p, hut, hall, mode, out x, out z))
            return (hut, x, z);
        return (null, 0, 0);
    }

    /// <summary>The first building (in data order) the player may build that is a quarry giving food, at the shore or not; null if none.</summary>
    private BuildingDef? FoodHutDef(int p, bool shore)
    {
        foreach (var d in _sim.Content.Buildings)
            if (d.IsQuarry && d.UpgradeOf == null && d.Shore == shore && d.Gives(Good.Food) && Economy.Unlocked(p, d)
                && (d.Hunts > 0 || shore) && (d.Faction == null || d.Faction == Economy.Faction(p)))
                return d;
        return null;
    }

    /// <summary>
    /// The herd of wild game nearest the hall's middle (cx, cz), its den within <see cref="GovernFar"/>, that the player
    /// has seen, with game to spare and no lodge of theirs within reach of its den; or null.
    /// </summary>
    private Lair? HerdToHunt(int p, BuildingDef lodge, int cx, int cz)
    {
        var u = U;
        Lair? best = null;
        long bestD = (long)GovernFar * GovernFar + 1;
        foreach (var herd in _sim.Monsters.Herds)
        {
            if (herd.Cleared || herd.PackIds.Count <= EconomySystem.HerdKeep) continue;
            long dx = herd.X - cx, dz = herd.Z - cz, d = dx * dx + dz * dz;
            if (d >= bestD || HasHunterNear(p, herd.X, herd.Z, lodge.Hunts)) continue;
            bool seen = _sim.Vision.At(p, herd.X, herd.Z) != Sight.Unseen;
            foreach (int id in herd.PackIds)
            {
                if (seen) break;
                int i = u.IndexOf(id);
                seen = i >= 0 && _sim.Vision.At(p, u.X[i].FloorToInt(), u.Z[i].FloorToInt()) != Sight.Unseen;
            }
            if (!seen) continue;
            best = herd;
            bestD = d;
        }
        return best;
    }

    /// <summary>True if a storage site of the player's is going up within <see cref="CampFar"/> columns of the building.</summary>
    private bool StoreSiteNear(int p, Building b)
    {
        long r2 = 4L * CampFar * CampFar;
        int mx = b.X + b.Def.SizeX / 2, mz = b.Z + b.Def.SizeZ / 2;
        foreach (var o in Buildings.All)
            if (o.Owner == p && o.State == BuildingState.Site && o.Def.Storage && o.CentreDistance2(mx, mz) <= r2) return true;
        return false;
    }

    /// <summary>True if the player has a hunter's lodge (built or going up) within <paramref name="reach"/> columns of (x, z).</summary>
    private bool HasHunterNear(int p, int x, int z, int reach)
    {
        long r2 = 4L * reach * reach;
        foreach (var b in Buildings.All)
            if (b.Owner == p && !b.Planned && b.Def.Hunts > 0 && b.CentreDistance2(x, z) <= r2) return true;
        return false;
    }

    /// <summary>
    /// With nothing else to report, what the town is waiting for (see above): the tech farms need while food is short
    /// and no farm can be built, else the goods for the worker the hall wants. False if it waits for nothing.
    /// </summary>
    private bool NoteWaiting(Building hall, Stats s, int cx, int cz)
    {
        int p = hall.Owner;
        if (FoodShortNoFarms(p, s) && Wants(p, BuildingKind.Farm) is { } farm && FarmTech(p, farm) is { } tech)
        {
            Note(hall, s, GovernorTask.Waiting, farm, tech: tech);
            GatherForPlan(p, hall, Good.Food, cx, cz); // any food in reach, before more wood
            return true;
        }
        if (hall.Queue.Count > 0 || !WantsWorker(hall, s) || !HasRoom(s)) return false;
        var worker = TrainableAt(hall, p, d => d.Role == UnitRole.Worker);
        if (worker == null || CanPay(p, s, worker.Cost)) return false;
        Note(hall, s, GovernorTask.Saving, unit: worker);
        if (Shortfall(p, worker.Cost) is { Need: > 0 } shortOf) GatherForPlan(p, hall, shortOf.Good, cx, cz);
        return true;
    }

    /// <summary>The tech to research first on the way to the farm (it, or one it needs); null if none can be researched.</summary>
    private TechDef? FarmTech(int p, BuildingDef farm)
    {
        foreach (var want in farm.Requires)
            if (FirstMissing(p, want) is { } t) return t;
        return null;
    }
}
