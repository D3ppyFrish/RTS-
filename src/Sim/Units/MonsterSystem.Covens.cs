using System;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a witch coven is doing (see <see cref="LairDef.Coven"/>).</summary>
public enum CovenState : byte
{
    /// <summary>At the cauldron, guarding it as any pack does, till it is time to brew a curse.</summary>
    Home,
    /// <summary>Round the cauldron, brewing a curse on a town or an army.</summary>
    Brewing,
}

/// <summary>
/// Witch covens (a lair with <see cref="LairDef.Coven"/>; see "Witch covens" in docs/rules.md): a pack of witches who
/// keep a ring of crooked huts round a cauldron deep in the forest and lay curses on the towns and armies near it.
/// <list type="bullet">
/// <item>From <see cref="CovenDef.FirstTicks"/>, and <see cref="CovenDef.EveryTicks"/> after each ritual, the coven picks
/// whom to curse (<see cref="PickHex"/>): an army of a player's (at least <see cref="CovenDef.Army"/> soldiers within
/// <see cref="CovenDef.Radius"/> of one of them) within <see cref="CovenDef.Range"/> of the cauldron, the biggest first;
/// else the players' storage nearest the cauldron within that range. With neither it looks again after
/// <see cref="LookTicks"/>.</item>
/// <item>The witches gather at the cauldron and brew the curse for <see cref="CovenDef.CastTicks"/>; the player it is
/// for is told at once, wherever the coven is (<see cref="GameEventKind.CurseBrewing"/>), so they can go and stop it.</item>
/// <item>The ritual is broken if the witches together lose <see cref="CovenDef.Break"/> hit points or one of them
/// falls before it is done (<see cref="GameEventKind.CurseBroken"/>); the coven brews again only after
/// <see cref="CovenDef.EveryTicks"/>.</item>
/// <item>Cast on an army, the curse hexes that player's units within <see cref="CovenDef.Radius"/> of the biggest knot of
/// their soldiers there is now within range for <see cref="CovenDef.HexTicks"/>. Cast on a town, it lies over the storage
/// that long: the player's units within <see cref="CovenDef.Radius"/> of it are hexed while they stand there (and for
/// <see cref="TownHexTicks"/> after), and every <see cref="CovenDef.RotTicks"/> <see cref="CovenDef.Rot"/> percent of
/// the food in it rots. A hexed unit's blows deal <see cref="CovenDef.Cut"/> percent less (<see cref="HexedBlow"/>) and
/// it walks at <see cref="CovenDef.Pace"/> percent of its pace. Ships and machines are not hexed.</item>
/// <item>Killing the whole coven clears the lair and lifts every curse it laid at once (<see cref="LiftCurses"/>).</item>
/// </list>
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Ticks before a coven with nobody to curse looks again.</summary>
    public const int LookTicks = 15 * Simulation.TicksPerSecond;
    /// <summary>Ticks a town's curse keeps a unit hexed after it was last within the curse.</summary>
    public const int TownHexTicks = 3 * Simulation.TicksPerSecond;
    /// <summary>Columns from the cauldron within which the witches stand while they brew.</summary>
    public const int CauldronReach = 3;

    /// <summary>How near (columns) a coven's cauldron may be to a start: deep in the forest, a march from every town.</summary>
    public const int StartGap = 140;

    /// <summary>
    /// Match setup, last of the lairs (after the mercenary camps, so every other lair is where it was without covens): the
    /// witch covens (<see cref="LairDef.Coven"/>), <see cref="LairDef.Count"/> for each 512 by 512 blocks of map
    /// (<see cref="WildCount"/>), spread as <see cref="PlaceWild()"/> spreads the rest and <see cref="WildGap"/> from the
    /// herds too; past the default map's count only out in the frontier. Returns the lairs placed.
    /// </summary>
    public System.Collections.Generic.List<Lair> PlaceCovens()
    {
        var placed = new System.Collections.Generic.List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Coven == null) continue;
            int count = WildCount(def.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x5C0FE11DUL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z)) continue;
                if (NearestStart(x, z) < StartGap) continue; // deep in the forest, not on a town's doorstep
                if (!FrontierOnly(n, def.Count, x, z)) continue;
                if (Place(monster, x, z) is { } lair) placed.Add(lair);
                break;
            }
        }
        return placed;
    }

    /// <summary>True if a curse can hex units of this type: no ship and no machine.</summary>
    public static bool CanHex(UnitDef def) => !def.Machine && !def.IsBoat;

    /// <summary>True if unit i is hexed now.</summary>
    public bool IsHexed(int i) => (uint)i < (uint)U.Count && U.HexUntil[i] > _sim.Tick;

    /// <summary>The attack of unit i, <paramref name="attack"/>, less its hex's percent if it is hexed (at least 1).</summary>
    public int HexedBlow(int i, int attack)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.HexUntil[i] <= _sim.Tick || attack <= 0) return attack;
        return Math.Max(1, attack * (100 - u.HexCut[i]) / 100);
    }

    /// <summary>True if the coven is brewing a curse on one of the player's towns or armies now.</summary>
    public bool BrewsAgainst(Lair lair, int player) =>
        !lair.Cleared && lair.Monster.Lair?.Coven != null && lair.Coven == CovenState.Brewing && lair.HexPlayer == player;

    /// <summary>True if a curse of the coven lies on one of the player's towns now.</summary>
    public bool CursesTownOf(Lair lair, int player) =>
        !lair.Cleared && lair.Monster.Lair?.Coven != null && lair.CurseUntil > _sim.Tick && lair.HexPlayer == player;

    /// <summary>The coven of unit i if it is one of a coven's witches, or null.</summary>
    public Lair? CovenOf(int i)
    {
        if ((uint)i >= (uint)U.Count || !IsWild(i) || Def(i).Lair?.Coven == null) return null;
        int id = U.Id[i];
        foreach (var lair in _lairs)
            if (lair.Monster.Lair!.Coven != null && lair.PackIds.Contains(id)) return lair;
        return null;
    }

    /// <summary>A coven brews its first curse from now on, not only from its first ritual's time (test mode).</summary>
    public void RouseCoven(Lair lair)
    {
        if (lair.Monster.Lair!.Coven != null && lair.Coven == CovenState.Home) lair.CovenTick = Math.Min(lair.CovenTick, _sim.Tick);
    }

    /// <summary>The witches' hit points, all told.</summary>
    private int CovenHp(Lair lair)
    {
        int hp = 0;
        foreach (int id in lair.PackIds)
            if (U.IndexOf(id) is var i && i >= 0) hp += Math.Max(0, U.Hp[i]);
        return hp;
    }

    /// <summary>Once a second for a coven not yet cleared: its ritual, and the curse lying on a town.</summary>
    private void Brew(Lair lair, CovenDef coven)
    {
        long tick = _sim.Tick;
        if (lair.CurseUntil > 0) CurseTown(lair, coven);
        switch (lair.Coven)
        {
            case CovenState.Home:
                if (tick < lair.CovenTick) break;
                if (!PickHex(lair, coven, out int player, out bool army, out int x, out int z, out int store))
                {
                    lair.CovenTick = tick + LookTicks;
                    break;
                }
                lair.Coven = CovenState.Brewing;
                lair.CovenTick = tick + coven.CastTicks;
                lair.BrewHp = CovenHp(lair);
                lair.BrewWitches = lair.PackIds.Count;
                (lair.HexPlayer, lair.HexArmy, lair.HexX, lair.HexZ, lair.HexTarget) = (player, army, x, z, store);
                Gather(lair);
                _sim.Events.CurseBrewing(player, lair);
                break;
            case CovenState.Brewing:
                if (lair.PackIds.Count < lair.BrewWitches || CovenHp(lair) <= lair.BrewHp - coven.Break)
                {
                    // Hurt enough, or a witch down: the ritual is broken.
                    lair.Broken++;
                    lair.Coven = CovenState.Home;
                    lair.CovenTick = tick + coven.EveryTicks;
                    if (lair.CurseUntil == 0) lair.HexTarget = 0;
                    _sim.Events.CurseBroken(lair.HexPlayer, lair);
                    break;
                }
                if (tick < lair.CovenTick)
                {
                    Gather(lair);
                    break;
                }
                Cast(lair, coven);
                lair.Coven = CovenState.Home;
                lair.CovenTick = tick + coven.EveryTicks;
                break;
        }
    }

    /// <summary>The witches with nothing to do walk to the cauldron, to brew round it.</summary>
    private void Gather(Lair lair)
    {
        var u = U;
        _risenMove.Clear();
        foreach (int id in lair.PackIds)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Target[i] != 0 || u.TargetBuilding[i] != 0) continue;
            if (Math.Abs(u.X[i].FloorToInt() - lair.X) <= CauldronReach && Math.Abs(u.Z[i].FloorToInt() - lair.Z) <= CauldronReach) continue;
            if (u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.X && u.OrderZ[i] == lair.Z) continue;
            _risenMove.Add(id);
        }
        if (_risenMove.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _risenMove.ToArray(), lair.X, lair.Z, lair.Y));
    }

    /// <summary>True if unit t is a soldier of a player's that a coven counts as an army: not a worker, cart, caravan, ship or machine.</summary>
    private bool CovenSoldier(int t)
    {
        var u = U;
        int p = u.Owner[t];
        if (p < 0 || p >= Simulation.WildPlayer || u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Town[t] != 0) return false;
        var def = Def(t);
        return def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat) && CanHex(def) && !def.IsBoat;
    }

    /// <summary>
    /// The biggest knot of soldiers of the player's (any player's for -1) within <see cref="CovenDef.Range"/> of the
    /// cauldron: the soldier with the most of their side's soldiers within <see cref="CovenDef.Radius"/> of it (itself
    /// counted; ties to the lower id), and how many. -1 with none.
    /// </summary>
    private int ArmyKnot(Lair lair, CovenDef coven, int player, out int count)
    {
        var u = U;
        count = 0;
        int best = -1;
        long range2 = (long)coven.Range * coven.Range;
        for (int t = 0; t < u.Count; t++)
        {
            if (!CovenSoldier(t) || (player >= 0 && u.Owner[t] != player)) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            long dx = tx - lair.X, dz = tz - lair.Z;
            if (dx * dx + dz * dz > range2) continue;
            int n = 0;
            for (int s = 0; s < u.Count; s++)
            {
                if (u.Owner[s] != u.Owner[t] || !CovenSoldier(s)) continue;
                if (Math.Abs(u.X[s].FloorToInt() - tx) <= coven.Radius && Math.Abs(u.Z[s].FloorToInt() - tz) <= coven.Radius) n++;
            }
            if (n > count || (n == count && best >= 0 && u.Id[t] < u.Id[best])) (count, best) = (n, t);
        }
        return best;
    }

    /// <summary>
    /// Whom the coven curses next: the biggest army within reach if it is at least <see cref="CovenDef.Army"/> strong (its
    /// player, and the soldier at its middle's column), else the players' storage nearest the cauldron within reach. False
    /// with neither.
    /// </summary>
    public bool PickHex(Lair lair, CovenDef coven, out int player, out bool army, out int x, out int z, out int store)
    {
        player = -1;
        army = false;
        x = z = store = 0;
        int knot = ArmyKnot(lair, coven, -1, out int count);
        if (knot >= 0 && count >= coven.Army)
        {
            player = U.Owner[knot];
            army = true;
            (x, z) = (U.X[knot].FloorToInt(), U.Z[knot].FloorToInt());
            return true;
        }
        var b = StorageNearest(lair.X, lair.Z, -1);
        if (b == null || b.ColumnDistance(lair.X, lair.Z) > coven.Range) return false;
        player = b.Owner;
        store = b.Id;
        (x, z) = Mid(b);
        return true;
    }

    /// <summary>
    /// The curse lands. On an army: the player's units within <see cref="CovenDef.Radius"/> of their biggest knot of soldiers
    /// within reach are hexed for <see cref="CovenDef.HexTicks"/> (with none left in reach, it falls on their nearest
    /// storage instead). On a town: it lies over the storage for that long (see <see cref="CurseTown"/>). With neither, it
    /// comes to nothing.
    /// </summary>
    private void Cast(Lair lair, CovenDef coven)
    {
        var u = U;
        long tick = _sim.Tick;
        int p = lair.HexPlayer;
        if (lair.HexArmy)
        {
            int knot = ArmyKnot(lair, coven, p, out int count);
            if (knot >= 0)
            {
                int kx = u.X[knot].FloorToInt(), kz = u.Z[knot].FloorToInt();
                int hexed = 0;
                for (int i = 0; i < u.Count; i++)
                {
                    if (u.Owner[i] != p || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
                    if (Math.Abs(u.X[i].FloorToInt() - kx) > coven.Radius || Math.Abs(u.Z[i].FloorToInt() - kz) > coven.Radius) continue;
                    if (Hex(i, lair, coven, tick + coven.HexTicks)) hexed++;
                }
                (lair.HexX, lair.HexZ) = (kx, kz);
                lair.Curses++;
                lair.Hexed += hexed;
                _sim.Events.CurseLanded(p, lair, hexed);
                return;
            }
            lair.HexArmy = false; // the army is gone from reach: the curse falls on their town
            lair.HexTarget = 0;
        }
        var b = lair.HexTarget != 0 ? _sim.Buildings.Get(lair.HexTarget) : null;
        if (b == null || b.Owner != p || !b.Active || !b.Def.Storage) b = StorageNearest(lair.X, lair.Z, p);
        if (b == null || b.ColumnDistance(lair.X, lair.Z) > coven.Range)
        {
            lair.HexTarget = 0;
            return; // nobody of theirs left in reach: it comes to nothing
        }
        lair.HexTarget = b.Id;
        (lair.HexX, lair.HexZ) = Mid(b);
        lair.CurseUntil = tick + coven.HexTicks;
        lair.Curses++;
        _sim.Events.CurseLanded(p, lair, 0);
        CurseTown(lair, coven);
    }

    /// <summary>Hexes unit i for the coven until <paramref name="until"/> (the longer hex holds). False for a ship or machine.</summary>
    private bool Hex(int i, Lair lair, CovenDef coven, long until)
    {
        var u = U;
        if (!CanHex(Def(i))) return false;
        bool fresh = u.HexUntil[i] <= _sim.Tick;
        u.HexUntil[i] = Math.Max(u.HexUntil[i], until);
        u.HexBy[i] = lair.Id;
        u.HexCut[i] = fresh ? coven.Cut : Math.Max(u.HexCut[i], coven.Cut);
        u.HexPace[i] = fresh ? coven.Pace : Math.Min(u.HexPace[i], coven.Pace);
        return fresh;
    }

    /// <summary>
    /// Once a second while a curse lies on a town: the player's units within <see cref="CovenDef.Radius"/> of the cursed
    /// storage are hexed for <see cref="TownHexTicks"/> more, and every <see cref="CovenDef.RotTicks"/> from the landing
    /// <see cref="CovenDef.Rot"/> percent of its food rots (at least 1 while there is any). The curse ends when its time is
    /// up or the storage is gone or taken.
    /// </summary>
    private void CurseTown(Lair lair, CovenDef coven)
    {
        long tick = _sim.Tick;
        var b = _sim.Buildings.Get(lair.HexTarget);
        if (tick >= lair.CurseUntil || b == null || b.Owner != lair.HexPlayer || !b.Active)
        {
            lair.CurseUntil = 0;
            if (lair.Coven != CovenState.Brewing) lair.HexTarget = 0;
            return;
        }
        var u = U;
        int hexed = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != lair.HexPlayer || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            if (b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) > coven.Radius) continue;
            if (Hex(i, lair, coven, tick + TownHexTicks)) hexed++;
        }
        lair.Hexed += hexed;
        long since = tick - (lair.CurseUntil - coven.HexTicks);
        if (since > 0 && since % coven.RotTicks < Simulation.TicksPerSecond && coven.Rot > 0)
        {
            int food = b.Stock[(int)Good.Food];
            int rot = food <= 0 ? 0 : Math.Max(1, food * coven.Rot / 100);
            b.Stock[(int)Good.Food] -= rot;
            lair.Rotted += rot;
        }
    }

    /// <summary>The coven is dead: every curse it laid lifts at once, on its town and on every unit it hexed.</summary>
    private void LiftCurses(Lair lair)
    {
        var u = U;
        long tick = _sim.Tick;
        bool any = lair.CurseUntil > tick;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.HexBy[i] != lair.Id || u.HexUntil[i] <= tick) continue;
            u.HexUntil[i] = 0;
            any = true;
        }
        lair.CurseUntil = 0;
        lair.HexTarget = 0;
        lair.Coven = CovenState.Home;
        if (any && lair.HexPlayer >= 0) _sim.Events.CurseLifted(lair.HexPlayer, lair);
    }
}
