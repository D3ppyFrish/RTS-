using System;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>
/// Unit jobs. Each job is a small cycle of phases (see <see cref="JobPhase"/>): walk to the work, work,
/// walk to storage, unload, and back. Walking uses ordinary move orders; a unit counts as arrived as soon
/// as it is in reach of its work, wherever the walk would have ended.
/// </summary>
public sealed partial class EconomySystem
{
    private enum Travel
    {
        Arrived,
        Walking,
        /// <summary>Not there and not walking: the caller sends the unit (again) to a spot by the work.</summary>
        NeedSpot,
        /// <summary>The last walks all ended short of the work.</summary>
        Failed,
    }

    private void StepJob(int i)
    {
        switch (U.Job[i])
        {
            case UnitJob.Gather: StepGather(i); break;
            case UnitJob.Build: StepBuild(i); break;
            case UnitJob.Farm: StepFarm(i); break;
            case UnitJob.Haul: StepHaul(i); break;
            case UnitJob.Deliver: StepDeliver(i); break;
            case UnitJob.Capture:
            case UnitJob.Burn: StepRaider(i); break;
            case UnitJob.Sabotage: StepSaboteur(i); break;
            case UnitJob.Climb: StepClimb(i); break;
            case UnitJob.CutRoad: StepCutRoad(i); break;
            case UnitJob.Trade: StepTrade(i); break;
            case UnitJob.Market: StepMarket(i); break;
            case UnitJob.Dig: StepDig(i); break;
            case UnitJob.Clean: StepClean(i); break;
            case UnitJob.Post: StepPost(i); break;
            case UnitJob.Supply: StepSupply(i); break;
            case UnitJob.Quarry: StepQuarry(i); break;
            case UnitJob.Ramp: StepRamp(i); break;
            case UnitJob.Dam: StepDam(i); break;
            case UnitJob.Ladder: StepLadder(i); break;
            case UnitJob.Undermine: StepUndermine(i); break;
            case UnitJob.Fell: StepFell(i); break;
            case UnitJob.Prospect: StepProspect(i); break;
            case UnitJob.Bring: StepBring(i); break;
            case UnitJob.Repair: StepRepair(i); break;
            case UnitJob.Salvage: StepSalvage(i); break;
            case UnitJob.Mend: StepMend(i); break;
            case UnitJob.Fish: StepFish(i); break;
            case UnitJob.Ship: StepShip(i); break;
            case UnitJob.Kindle: StepKindle(i); break;
        }
    }

    // --- Gathering ---------------------------------------------------------------------------------

    private void StepGather(int i)
    {
        var u = U;
        switch (u.Phase[i])
        {
            case JobPhase.ToStore:
                if (StepToStore(i)) AfterUnload(i);
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) Resume(i);
                return;
        }

        int x = u.JobX[i], y = u.JobY[i], z = u.JobZ[i];
        var kind = u.JobBlock[i];
        var block = World.Get(x, y, z);
        if (!Harvest.Matches(kind, block))
        {
            if (_sim.Physics.TreeFallingFrom(x, y, z)) return; // the tree it felled is coming down

            // Someone else took it: on to the next one, or home with what it has.
            if (Harvest.Repeats(kind) && NextTarget(i)) SetPhase(i, JobPhase.ToWork);
            else if (u.CarryAmount[i] > 0) GoToStorage(i);
            else EndJob(i);
            return;
        }
        var (baseY, topY) = Harvest.Span(World, x, y, z);
        bool there = Harvest.InReach(u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(), x, baseY, topY, z);
        // Stone, ore and coal are only dug from where the worker can still walk out once the block is gone: in
        // reach on top of it, or down in a hole beside it, it walks on to a spot that leaves it a way out.
        if (there && u.Phase[i] == JobPhase.ToWork && Harvest.Quarried(kind)
            && !Harvest.LeavesWayOut(World, x, baseY, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt()))
            there = false;

        if (u.Phase[i] == JobPhase.ToWork)
        {
            switch (Approach(i, there))
            {
                case Travel.Arrived:
                    u.JobMisses[i] = 0;
                    SetPhase(i, JobPhase.Working);
                    return;
                case Travel.NeedSpot:
                    // Prefer standing beside a quarried block over standing on it (and dropping into the hole). A
                    // quarried block is only worked from a spot the worker can walk out of again afterwards.
                    bool quarry = Harvest.Quarried(kind);
                    if (Harvest.WorkSpot(World, x, baseY, topY, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(),
                            out int sx, out int sy, out int sz, allowOnTop: !quarry, wayOut: quarry)
                        || (!quarry && Harvest.WorkSpot(World, x, baseY, topY, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt(),
                            out sx, out sy, out sz)))
                    {
                        _sim.SendUnit(i, sx, sz, sy);
                        return;
                    }
                    break; // nowhere to stand: as if the walk failed
                case Travel.Walking:
                    return;
            }
            // Cannot get there: try another block of the kind, or give up (after MaxMisses blocks in a row).
            if (++u.JobMisses[i] < MaxMisses && Harvest.Repeats(kind) && NextTarget(i)) SetPhase(i, JobPhase.ToWork);
            else if (u.CarryAmount[i] > 0) GoToStorage(i);
            else EndJob(i);
            return;
        }

        // Working.
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (++u.JobTimer[i] < ByWork(i, GatherWork(u.Owner[i], block, baseY, topY))) return;
        u.JobTimer[i] = 0;
        if (BlockInfo.IsTrunk(block))
        {
            // Felled: it topples away from the worker, who waits for it to land and then clears its rubble.
            _sim.Physics.FellTree(x, baseY, topY, z, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            return;
        }
        if (Harvest.Quarried(kind) && ShutsIn(i, x, y, z))
        {
            // The ground changed while it worked (others dug nearby): taking this block now would leave it, or
            // somebody else close by, in a hole with no way out. It leaves the block and moves on.
            if (NextTarget(i)) SetPhase(i, JobPhase.ToWork);
            else if (u.CarryAmount[i] > 0) GoToStorage(i);
            else EndJob(i);
            return;
        }
        World.Set(x, y, z, BlockType.Air);
        if (block == BlockType.Crystal) Discover(u.Owner[i], Rts.Sim.Content.Discovery.Crystal);
        if (Harvest.Yields(block, out var good)) AddCarry(i, good, Harvest.Amount(block));
        if (!Harvest.Repeats(kind)) EndJob(i);
        else if (u.CarryAmount[i] >= Capacity(u.Owner[i]) || Harvest.Bulk(block) || !NextTarget(i)) GoToStorage(i);
        else SetPhase(i, JobPhase.ToWork);
    }

    /// <summary>
    /// True if digging block (x, y, z) now would shut someone in: the worker at it (see
    /// <see cref="Harvest.LeavesWayOut"/>), or any other unit standing close by that can walk out to open ground
    /// now and could not with the block gone. Checked as the block is taken, since workers digging side by side
    /// each see the quarry as it was when they picked their blocks.
    /// </summary>
    private bool ShutsIn(int i, int x, int y, int z)
    {
        var u = U;
        if (!Harvest.LeavesWayOut(World, x, y, z, u.X[i].FloorToInt(), u.Y[i], u.Z[i].FloorToInt())) return true;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i) continue;
            int jx = u.X[j].FloorToInt(), jz = u.Z[j].FloorToInt();
            if (Math.Max(Math.Abs(jx - x), Math.Abs(jz - z)) > ShutInReach || Math.Abs(u.Y[j] - y) > ShutInReach) continue;
            if (Harvest.ShutsIn(World, x, y, z, jx, u.Y[j], jz)) return true;
        }
        return false;
    }

    /// <summary>How near (columns, and levels) to a dug block a unit must stand for <see cref="ShutsIn"/> to look out for it.</summary>
    public const int ShutInReach = 4;

    /// <summary>Moves the gatherer on to the nearest unclaimed block of its kind near the last one. False if none.</summary>
    private bool NextTarget(int i)
    {
        EnsureClaims();
        if (!Harvest.FindNext(World, U.JobBlock[i], U.JobX[i], U.JobY[i], U.JobZ[i], _claimed,
                out int x, out int y, out int z))
            return false;
        Claim(i, x, y, z);
        return true;
    }

    private void Claim(int i, int x, int y, int z)
    {
        U.JobX[i] = x;
        U.JobY[i] = y;
        U.JobZ[i] = z;
        _claimed.Add(Harvest.Key(World, x, y, z));
    }

    /// <summary>The claimed gather targets are built again the next time they are needed (at the start of every tick).</summary>
    internal void ForgetClaims() => _claimedTick = -1;

    /// <summary>Rebuilds the set of claimed gather targets, once per tick and only when something needs it.</summary>
    private void EnsureClaims()
    {
        if (_claimedTick == _sim.Tick) return;
        _claimedTick = _sim.Tick;
        _claimed.Clear();
        for (int i = 0; i < U.Count; i++)
            if (U.Job[i] is UnitJob.Gather or UnitJob.Dig) _claimed.Add(Harvest.Key(World, U.JobX[i], U.JobY[i], U.JobZ[i]));
    }

    /// <summary>True if the worker should drop off what it carries before gathering this kind of block.</summary>
    private bool MustUnloadFirst(int i, BlockType kind)
    {
        if (U.CarryAmount[i] == 0 || !Harvest.Yields(kind, out var good)) return false;
        return Harvest.Bulk(kind) || good != U.Carry[i] || U.CarryAmount[i] >= Capacity(U.Owner[i]);
    }

    private void AddCarry(int i, Good good, int amount)
    {
        if (U.CarryAmount[i] == 0) U.Carry[i] = good;
        U.CarryAmount[i] += amount;
        Player(U.Owner[i]).Gathered[(int)good] += amount;
    }

    // --- Building, farming, hauling, raiding -------------------------------------------------------

    private void StepBuild(int i)
    {
        var b = Buildings.Get(U.JobTarget[i]);
        if (b != null && b.Owner == U.Owner[i] && (b.Def.IsWall || b.Def.IsBridge || b.Blueprint != 0) && !b.WantsBuilders)
        {
            // That stretch of wall (or bridge) is up, or upgraded: on to the next one along. A building of a blueprint:
            // on to the next of the blueprint's going up (EconomySystem.Blueprints.cs).
            var next = b.Blueprint != 0 ? NextBlueprintSite(U.Owner[i], b.Blueprint, b.X, b.Z) : null;
            next ??= b.Def.IsBridge ? NextBridgeSite(U.Owner[i], b.X, b.Z) : b.Def.IsWall ? NextWallSite(U.Owner[i], b.X, b.Z) : null;
            if (next != null)
            {
                StartJob(i, UnitJob.Build, next.Id);
                b = next;
            }
        }
        if (b == null || b.Owner != U.Owner[i] || !b.WantsBuilders)
        {
            // Goods it was bringing out to a site that is gone or up go back to storage.
            if (U.JobStore[i] != 0) ToStorageOrEnd(i);
            else EndJob(i);
            return;
        }
        var u = U;
        if (u.Phase[i] == JobPhase.Fetch)
        {
            StepFetchFor(i, b);
            return;
        }
        if (WalkToBuilding(i, b, out bool there)) return;
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        // A far site's goods (see EconomySystem.Ponies.cs): what it fetched goes in, and with no more work possible
        // until more is carried out, it goes for some itself (unless all that is missing is on its way already).
        int most = b.Def.BuildTicks;
        if (b.Upgrade == null && b.HasDue)
        {
            HandOver(i, b);
            most = MaxWork(b);
            if (b.Work >= most)
            {
                StartFetch(i, b);
                return;
            }
        }
        // A tick of work for each 100 of the unit's work speed (JobTimer keeps the rest): on the site, or on
        // the upgrade of a building that stands.
        u.JobTimer[i] += WorkOf(i);
        for (; u.JobTimer[i] >= 100; u.JobTimer[i] -= 100)
        {
            if (b.Upgrade != null) b.UpgradeWork = Math.Min(b.UpgradeWork + 1, b.Upgrade.BuildTicks);
            else if (b.Work < most) b.Work++;
        }
        if ((_sim.Tick + u.Id[i]) % Tps == 0) _sim.Evolution.Built(i);
    }

    private void StepFarm(int i)
    {
        var u = U;
        var farm = Buildings.Get(u.JobTarget[i]);
        if (farm == null || farm.Owner != u.Owner[i] || !farm.Active)
        {
            EndJob(i);
            return;
        }
        switch (u.Phase[i])
        {
            case JobPhase.ToStore:
                if (StepToStore(i)) AfterUnload(i);
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) Resume(i);
                return;
        }
        if (WalkToBuilding(i, farm, out bool there)) return;
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        // A field stripped by locusts, or harvested early, has nothing on it to bring in until it grows again.
        if (farm.Bare(_sim.Tick)) return;
        // Wet fields grow more; a Farm town's fields faster (EconomySystem.Specialities.cs).
        if (++u.JobTimer[i] < ByWork(i, FarmTicks * 100 / _sim.Conditions.FieldPercent * 100 / (100 + farm.TownBonus))) return;
        AddCarry(i, Good.Food, FarmYieldOf(u.Owner[i]));
        farm.TownWork += FarmTicks / FarmShare;
        GoToStorage(i);
    }

    /// <summary>
    /// A worker at a quarry or mine: a round of work there, at its work speed and with its player's gathering techs,
    /// gives the next good of the building's list (see <see cref="BuildingDef.Works"/>), which it carries to storage.
    /// </summary>
    private void StepQuarry(int i)
    {
        var u = U;
        var quarry = Buildings.Get(u.JobTarget[i]);
        if (quarry == null || quarry.Owner != u.Owner[i] || !quarry.Active || !quarry.Def.IsQuarry)
        {
            EndJob(i);
            return;
        }
        switch (u.Phase[i])
        {
            case JobPhase.ToStore:
                if (StepToStore(i)) AfterUnload(i);
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) Resume(i);
                return;
        }
        if (quarry.Def.Hunts > 0)
        {
            StepHunt(i, quarry);
            return;
        }
        if (WalkToBuilding(i, quarry, out bool there)) return;
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (++u.JobTimer[i] < ByWork(i, QuarryTicks(u.Owner[i], quarry.Def))) return;
        if (quarry.Def.Plants > 0)
        {
            // A forester: the round plants a sapling, and the next begins (or, with no room left, after a wait).
            u.JobTimer[i] = 0;
            if (!Plant(quarry)) Wait(i);
            return;
        }
        var works = quarry.Def.Works;
        var next = works[u.JobX[i] % works.Length];
        u.JobX[i] = (u.JobX[i] + 1) % works.Length;
        int amount = next.Amount;
        // A fishing hut's catch is bigger while its owner holds the merfolk's cove (CityStateDef.FishingBonus).
        if (quarry.Def.Shore && next.Good == Good.Food) amount += amount * _sim.Cities.FishingBonusOf(u.Owner[i]) / 100;
        if (PileOf(quarry) < QuarryPile && HasPony(u.Owner[i]))
        {
            // A pack pony carries it in: it goes on the pile at the building, and the next round begins.
            quarry.Stock[(int)next.Good] += amount;
            Player(u.Owner[i]).Gathered[(int)next.Good] += amount;
            u.JobTimer[i] = 0;
            return;
        }
        AddCarry(i, next.Good, amount);
        GoToStorage(i);
    }

    /// <summary>
    /// A smelter's hauler: brings its iron to storage, and keeps it supplied with ore and coal from storage
    /// (enough for two ingots), one load at a time. A workshop's worker does the same with what it takes and
    /// makes (wood and planks at a sawmill, stone and cut stone at a mason's yard; <see cref="WorkshopStock"/> at a time). A shrine's keeper keeps it supplied with crystal the same
    /// way (<see cref="ShrineCrystal"/> at a time); a shrine makes no goods to carry back. At an orchard a worker or a cart
    /// carries the baskets of fruit waiting there to storage, a load at a time, and is done once none are left.
    /// </summary>
    private void StepHaul(int i)
    {
        var u = U;
        var smelter = Buildings.Get(u.JobTarget[i]);
        if (smelter == null || smelter.Owner != u.Owner[i] || !smelter.Active)
        {
            EndJob(i);
            return;
        }
        switch (u.Phase[i])
        {
            case JobPhase.ToStore:
                // A pony is free again once it has unloaded: the next run may be to a site.
                if (StepToStore(i)) { if (IsPony(i)) EndJob(i); else DecideHaul(i, smelter); }
                return;
            case JobPhase.Wait:
                if (--u.JobTimer[i] <= 0) DecideHaul(i, smelter);
                return;
            case JobPhase.Fetch:
                StepFetch(i, smelter);
                return;
        }
        if (WalkToBuilding(i, smelter, out bool there)) return;
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        // At the smelter: drop off ore or coal (wood at a sawmill), or pick up iron (planks).
        var made = Piled(smelter);
        if (u.CarryAmount[i] > 0 && Feeds(smelter, u.Carry[i]))
        {
            smelter.Stock[(int)u.Carry[i]] += u.CarryAmount[i];
            u.CarryAmount[i] = 0;
        }
        else if (u.CarryAmount[i] == 0 && made is { } good)
        {
            int take = System.Math.Min(LoadOf(i), smelter.Stock[(int)good]);
            smelter.Stock[(int)good] -= take;
            u.Carry[i] = good;
            u.CarryAmount[i] = take;
        }
        DecideHaul(i, smelter);
    }

    /// <summary>Crystal a shrine's keeper keeps in it: one load.</summary>
    public const int ShrineCrystal = CarryCapacity;

    /// <summary>What a workshop's worker keeps in it of what it takes: two loads.</summary>
    public const int WorkshopStock = 2 * CarryCapacity;

    /// <summary>
    /// The workshop's worker would fetch more for it: its player has less than its <see cref="BuildingDef.Keep"/> of
    /// what it makes in storage, so a workshop left running does not work up all of a town's wood or stone.
    /// </summary>
    public bool WorkshopWants(Building b) => b.Def.Kind == BuildingKind.Workshop && Stock(b.Owner, b.Def.Makes) < b.Def.Keep;

    /// <summary>The good goes into the building to be worked: ore and coal into a smelter, crystal into a shrine, what a workshop takes into it.</summary>
    private static bool Feeds(Building b, Good g) => b.Def.Kind switch
    {
        BuildingKind.Shrine => g == Good.Crystal,
        BuildingKind.Workshop => g == b.Def.Takes,
        BuildingKind.Orchard or BuildingKind.Quarry => false,
        _ => g is Good.IronOre or Good.Coal,
    };

    /// <summary>The good a building of this kind makes for its hauler to carry to storage: iron, a workshop's good, or none (a shrine).</summary>
    public static Good? Makes(BuildingDef def) => def.Kind switch
    {
        BuildingKind.Smelter => Good.Iron,
        BuildingKind.Workshop => def.Makes,
        BuildingKind.Orchard when def.Yield.Length > 0 => def.Yield[0].Good,
        _ => null,
    };

    private void DecideHaul(int i, Building smelter)
    {
        var u = U;
        if (u.CarryAmount[i] > 0)
        {
            if (Feeds(smelter, u.Carry[i])) SetPhase(i, JobPhase.ToWork);
            else GoToStorage(i);
            return;
        }
        if (Piled(smelter) != null)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        if (smelter.Def.Kind is BuildingKind.Orchard or BuildingKind.Quarry)
        {
            // An orchard's baskets are all carried away: on to other work (automation sends it back for the next).
            EndJob(i);
            return;
        }
        int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        Building? from = null;
        var need = Good.IronOre;
        if (smelter.Def.Kind == BuildingKind.Shrine)
        {
            need = Good.Crystal;
            if (smelter.Stock[(int)Good.Crystal] < ShrineCrystal) from = NearestStorage(u.Owner[i], ux, uz, Good.Crystal);
        }
        else if (smelter.Def.Kind == BuildingKind.Workshop)
        {
            need = smelter.Def.Takes;
            if (smelter.Stock[(int)need] < WorkshopStock && WorkshopWants(smelter))
                from = NearestStorage(u.Owner[i], ux, uz, need);
        }
        else if (smelter.Stock[(int)Good.IronOre] < 2 * OrePerIngot)
            from = NearestStorage(u.Owner[i], ux, uz, Good.IronOre);
        if (from == null && smelter.Def.Kind == BuildingKind.Smelter && smelter.Stock[(int)Good.Coal] < 2 * CoalPerIngot)
        {
            need = Good.Coal;
            from = NearestStorage(u.Owner[i], ux, uz, Good.Coal);
        }
        if (from == null)
        {
            // Nothing to fetch: a pony goes on to other work (it is sent back when there is some).
            if (IsPony(i)) EndJob(i);
            else Wait(i);
            return;
        }
        u.JobStore[i] = from.Id;
        u.JobX[i] = (int)need;
        SetPhase(i, JobPhase.Fetch);
    }

    private void StepFetch(int i, Building smelter)
    {
        var u = U;
        var good = (Good)u.JobX[i];
        var s = Buildings.Get(u.JobStore[i]);
        if (s == null || s.Owner != u.Owner[i] || !s.Active || !s.Def.Storage || s.Stock[(int)good] == 0)
        {
            DecideHaul(i, smelter);
            return;
        }
        switch (Approach(i, AtBuilding(i, s)))
        {
            case Travel.Arrived:
                int take = System.Math.Min(LoadOf(i), s.Stock[(int)good]);
                s.Stock[(int)good] -= take;
                u.Carry[i] = good;
                u.CarryAmount[i] = take;
                DecideHaul(i, smelter);
                return;
            case Travel.NeedSpot:
                if (AccessSpot(s, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
                else Wait(i);
                return;
            case Travel.Failed:
                Wait(i);
                return;
        }
    }

    private void StepDeliver(int i)
    {
        switch (U.Phase[i])
        {
            case JobPhase.Wait:
                if (--U.JobTimer[i] <= 0) Resume(i);
                return;
            default:
                if (StepToStore(i)) EndJob(i);
                return;
        }
    }

    private void StepRaider(int i)
    {
        var b = Buildings.Get(U.JobTarget[i]);
        if (b == null || !_sim.Truces.Hostile(U.Owner[i], b.Owner) || !b.Def.Raidable)
        {
            EndJob(i);
            return;
        }
        if (WalkToBuilding(i, b, out bool there)) return;
        if (!there)
        {
            SetPhase(i, JobPhase.ToWork);
            return;
        }
        _raiders.Add((b.Id, i));
    }

    /// <summary>
    /// The ToWork phase of a job at a building: walks there and switches to Working on arrival (or ends
    /// the job if it cannot get there). Returns true if this tick was spent walking; otherwise the unit is
    /// Working and <paramref name="there"/> says whether it is still at the building.
    /// </summary>
    private bool WalkToBuilding(int i, Building b, out bool there)
    {
        there = AtBuilding(i, b);
        if (U.Phase[i] != JobPhase.ToWork) return false;
        switch (Approach(i, there))
        {
            case Travel.Arrived:
                SetPhase(i, JobPhase.Working);
                break;
            case Travel.NeedSpot:
                // A wall has no door: its builder goes to the side of it it is on (and tries the other after).
                if (b.Def.IsWall && U.JobRetry[i] == 1 && SpotBeside(b, U.X[i].FloorToInt(), U.Z[i].FloorToInt(), out int x, out int z, out int y))
                    _sim.SendUnit(i, x, z, y);
                else if (AccessSpot(b, out x, out z, out y)) _sim.SendUnit(i, x, z, y);
                else EndJob(i);
                break;
            case Travel.Failed:
                EndJob(i);
                break;
        }
        return true;
    }

    // --- Storage trips -----------------------------------------------------------------------------

    /// <summary>Heads for the nearest storage to unload; waits if the player has none.</summary>
    private void GoToStorage(int i)
    {
        var s = NearestStorage(U.Owner[i], U.X[i].FloorToInt(), U.Z[i].FloorToInt());
        if (s == null)
        {
            Wait(i);
            return;
        }
        SetPhase(i, JobPhase.ToStore);
        U.JobStore[i] = s.Id;
    }

    /// <summary>Walks to storage <see cref="UnitStore.JobStore"/>; true on the tick it unloads there.</summary>
    private bool StepToStore(int i)
    {
        var u = U;
        var s = Buildings.Get(u.JobStore[i]);
        if (s == null || s.Owner != u.Owner[i] || !s.Active || !s.Def.Storage)
        {
            GoToStorage(i);
            return false;
        }
        switch (Approach(i, AtBuilding(i, s)))
        {
            case Travel.Arrived:
                if (u.CarryAmount[i] > 0) s.Stock[(int)u.Carry[i]] += u.CarryAmount[i];
                u.CarryAmount[i] = 0;
                return true;
            case Travel.NeedSpot:
                if (AccessSpot(s, out int x, out int z, out int y)) _sim.SendUnit(i, x, z, y);
                else Wait(i);
                return false;
            case Travel.Failed:
                Wait(i);
                return false;
            default:
                return false;
        }
    }

    /// <summary>After unloading: back to the job's work, or done.</summary>
    private void AfterUnload(int i)
    {
        switch (U.Job[i])
        {
            case UnitJob.Gather:
                var kind = U.JobBlock[i];
                if (Harvest.Matches(kind, World.Get(U.JobX[i], U.JobY[i], U.JobZ[i])) || (Harvest.Repeats(kind) && NextTarget(i)))
                    SetPhase(i, JobPhase.ToWork);
                else EndJob(i);
                return;
            case UnitJob.Farm:
            case UnitJob.Quarry:
                SetPhase(i, JobPhase.ToWork);
                return;
            case UnitJob.Dig:
                var area = DigAreaById(U.JobTarget[i]);
                if (area == null) EndJob(i);
                else if (area.Wants(World, U.JobX[i], U.JobY[i], U.JobZ[i]) && World.Get(U.JobX[i], U.JobY[i], U.JobZ[i]) == U.JobBlock[i])
                    SetPhase(i, JobPhase.ToWork);
                else PickDig(i, area);
                return;
            default:
                EndJob(i);
                return;
        }
    }

    /// <summary>The end of a wait (for storage to exist or to be reachable): try to unload again, or carry on.</summary>
    private void Resume(int i)
    {
        if (U.CarryAmount[i] > 0) GoToStorage(i);
        else AfterUnload(i);
    }

    // --- Phase bookkeeping -------------------------------------------------------------------------

    private void StartJob(int i, UnitJob job, int target)
    {
        U.ClearJob(i);
        U.ClearCombat(i);
        Halt(i);
        if (U.Illusion[i] > 0) return; // an illusion works, captures and burns nothing (CombatSystem.Glamour.cs)
        U.Job[i] = job;
        U.JobTarget[i] = target;
    }

    private void EndJob(int i)
    {
        U.ClearJob(i);
        Halt(i);
    }

    /// <summary>Ticks of work that take unit i, at its work speed, what take others <paramref name="ticks"/>.</summary>
    private int ByWork(int i, int ticks) => Math.Max(1, ticks * 100 / WorkOf(i));

    /// <summary>
    /// Ticks of work at a usual worker's pace to gather a block of a player's: a trunk the whole of it at once, from
    /// <paramref name="baseY"/> to <paramref name="topY"/>, and longer in a storm's wind.
    /// </summary>
    private int GatherWork(int player, BlockType block, int baseY, int topY)
    {
        int work = WorkTicks(player, block) * (topY - baseY + 1);
        if (BlockInfo.IsTrunk(block) && _sim.Conditions.Weather == Weather.Storm) work = work * (100 + Conditions.StormFelling) / 100; // felling in the wind
        return work;
    }

    /// <summary>
    /// How far unit i is through its round of work at a quarry, a mine, a fishing hut or a forester's lodge: the ticks it
    /// has put in (<paramref name="done"/>) of those the round takes it (<paramref name="needed"/>). False while it is not
    /// working there. Changes nothing: it is for showing the work.
    /// </summary>
    public bool Round(int i, out int done, out int needed)
    {
        done = needed = 0;
        var u = U;
        if (u.Job[i] != UnitJob.Quarry || u.Phase[i] != JobPhase.Working || Buildings.Get(u.JobTarget[i]) is not { } b || b.Def.Hunts > 0) return false;
        (done, needed) = (u.JobTimer[i], ByWork(i, QuarryTicks(u.Owner[i], b.Def)));
        return true;
    }

    /// <summary>
    /// How far unit i is through the tree it is cutting down: the ticks of work it has put in at the trunk
    /// (<paramref name="done"/>) of those the tree takes it (<paramref name="needed"/>), gathering its wood or
    /// felling it the way it was told to (see <see cref="FellCommand"/>). The tree comes down on the tick after
    /// <paramref name="done"/> is one short of <paramref name="needed"/>. False while it is not at a trunk, working.
    /// Changes nothing: it is for showing the cut (each worker at a tree counts its own).
    /// </summary>
    public bool Felling(int i, out int done, out int needed)
    {
        done = needed = 0;
        var u = U;
        if (u.Phase[i] != JobPhase.Working || u.Job[i] is not (UnitJob.Gather or UnitJob.Fell)) return false;
        int x = u.JobX[i], y = u.JobY[i], z = u.JobZ[i];
        var block = World.Get(x, y, z);
        if (!BlockInfo.IsTrunk(block)) return false;
        if (u.Job[i] == UnitJob.Gather)
        {
            if (!Harvest.Matches(u.JobBlock[i], block)) return false;
            var (baseY, topY) = Harvest.Span(World, x, y, z);
            needed = ByWork(i, GatherWork(u.Owner[i], block, baseY, topY));
        }
        else needed = FellTicksOf(i) * Rts.Sim.World.Trees.Footprint(World, x, z).Size;
        if (needed <= 0) return false;
        done = Math.Min(u.JobTimer[i], needed);
        return true;
    }

    /// <summary>
    /// Unit i's work speed in percent: its own (<see cref="UnitDef.WorkPercent"/>), driven faster near a hero that
    /// drives the work (see <see cref="CombatSystem.HasteOf"/>, as the hero stood last tick).
    /// </summary>
    public int WorkOf(int i) => Content.Units[U.Def[i]].WorkPercent * (100 + _sim.Combat.HasteOf(i)) / 100;

    private void SetPhase(int i, JobPhase phase)
    {
        Halt(i);
        U.Phase[i] = phase;
        U.JobRetry[i] = 0;
        U.JobTimer[i] = 0;
    }

    private void Wait(int i)
    {
        SetPhase(i, JobPhase.Wait);
        U.JobTimer[i] = WaitTicks;
    }

    private void Halt(int i)
    {
        U.Order[i] = UnitOrder.Idle;
        U.Blocked[i] = 0;
        U.Field[i] = 0;
    }

    /// <summary>One tick of a walk to the work: arrived (stopped), still walking, or needing a (new) walk.</summary>
    private Travel Approach(int i, bool there)
    {
        if (there)
        {
            Halt(i);
            U.JobRetry[i] = 0;
            return Travel.Arrived;
        }
        if (U.Order[i] == UnitOrder.Move) return Travel.Walking;
        if (U.JobRetry[i] >= MaxRetries) return Travel.Failed;
        U.JobRetry[i]++;
        return Travel.NeedSpot;
    }
}
