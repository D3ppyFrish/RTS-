using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>What a necromancer is doing (see <see cref="LairDef.Necro"/>).</summary>
public enum NecroState : byte
{
    /// <summary>At his lair, guarding it as any pack does, till it is time to raise the dead again.</summary>
    Home,
    /// <summary>Walking to the battlefield he picked, his guard of the dead round him.</summary>
    Going,
    /// <summary>Standing over the battlefield, raising its dead.</summary>
    Raising,
    /// <summary>Going home to his lair: the dead are raised, or he gave up, or he is hurt and flees.</summary>
    Returning,
}

/// <summary>
/// Necromancers (a lair with <see cref="LairDef.Necro"/>; see "Necromancers" in docs/rules.md): a robed sorcerer of the dead
/// who keeps a ring of grave-stones out in the swamps, its pack himself alone, and raises the dead of the battles fought
/// near it.
/// <list type="bullet">
/// <item>He rises with the map (as the barrows' dead, see <see cref="Lair.Unrisen"/>) with a guard of
/// <see cref="NecroDef.Guards"/> of the dead (<see cref="NecroDef.Risen"/>) from the graves round his lair. The guard goes
/// after intruders at the lair as any pack does and keeps by him wherever he walks.</item>
/// <item>From <see cref="NecroDef.FirstTicks"/>, and <see cref="NecroDef.EveryTicks"/> after each raising, he looks for a
/// battlefield within <see cref="NecroDef.Range"/> columns of his lair: the spot with the most blood on the ground
/// (<see cref="World.BloodSystem"/>: where units fell and bled) within <see cref="NecroDef.Field"/> columns of it
/// (<see cref="FindField"/>). With at least <see cref="NecroDef.Blood"/> there, he walks to it, and with fewer than
/// <see cref="NecroDef.Most"/> of his dead standing.</item>
/// <item>Within <see cref="RaiseReach"/> of it he stands and raises the dead for <see cref="NecroDef.CastTicks"/>, and the
/// players he can be seen by are told (<see cref="GameEventKind.DeadRaised"/>, by the player whose town they march on). One
/// of the dead rises for each <see cref="RisenBlood"/> of blood (a body's worth, <see cref="World.BloodSystem.Pool"/>), on the
/// stains themselves, the most blood first, up to <see cref="NecroDef.Party"/>; the blood there is gone, so a field rises
/// once. The dead do not bleed, so their own fall raises nothing.</item>
/// <item>The first of them make up his guard again; the rest march on the players' storage nearest the battlefield within
/// <see cref="NecroDef.March"/> columns, fighting whatever they meet (as the barrows' dead walk), and batter it; one knocked
/// down sends them on to the next. With none in reach they come to guard him.</item>
/// <item>Hurt to half his hit points or worse away from home, he gives up the raising and flees home.</item>
/// <item>Killing him clears the lair (its reward to whoever got him; the undead cannot be tamed, see
/// <see cref="UnitDef.Undead"/>) and every one of the dead he raised falls where it stands.</item>
/// </list>
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from the battlefield within which the necromancer stands and raises its dead.</summary>
    public const int RaiseReach = 3;
    /// <summary>Blood on the ground (a body's worth, <see cref="World.BloodSystem.Pool"/>) for each of the dead that rises.</summary>
    public const int RisenBlood = Rts.Sim.World.BloodSystem.Pool;
    /// <summary>Columns of each square the blood is summed over when looking for a battlefield.</summary>
    public const int FieldCell = 8;
    /// <summary>The longest the necromancer takes to reach a battlefield before he gives it up (ticks).</summary>
    public const int FieldTicks = 120 * Simulation.TicksPerSecond;
    /// <summary>Ticks before a necromancer with no battlefield to raise looks again.</summary>
    public const int FieldLookTicks = 15 * Simulation.TicksPerSecond;
    /// <summary>Columns from the necromancer within which his guard keeps by him while he is out.</summary>
    public const int GuardKeep = 3;

    private readonly List<int> _risenMove = new(), _risenAttack = new();

    /// <summary>
    /// Match setup, after the bandit hideouts: the necromancers' lairs (<see cref="LairDef.Necro"/>), <see cref="LairDef.Count"/>
    /// of each monster's for each 512 by 512 blocks of map (<see cref="WildCount"/>), spread as <see cref="PlaceWild()"/> spreads
    /// the rest and <see cref="WildGap"/> from the herds too. The necromancer and his guard rise at the lair's first step (as the
    /// barrows' dead, see <see cref="Lair.Unrisen"/>). Returns the lairs placed.
    /// </summary>
    public List<Lair> PlaceNecromancers()
    {
        var placed = new List<Lair>();
        var monsters = _sim.Content.WildMonsters;
        long area = (long)World.SizeX * World.SizeZ;
        for (int k = 0; k < monsters.Count; k++)
        {
            var monster = monsters[k];
            var def = monster.Lair!;
            if (def.Necro == null) continue;
            int count = WildCount(def.Count, area);
            var rng = new DeterministicRandom(_sim.Seed ^ 0x2EC40A3DUL ^ (ulong)(k + 1) * 0x9E3779B97F4A7C15UL);
            for (int n = 0; n < count; n++)
            for (int t = 0; t < WildTries; t++)
            {
                int x = rng.Range(0, World.SizeX), z = rng.Range(0, World.SizeZ);
                if (_sim.Map.BiomeAt(x, z) != def.Biome || !WildSiteFits(x, z) || NearHerd(x, z)) continue;
                if (!FrontierOnly(n, def.Count, x, z)) continue; // past the default map's count, only out in the frontier
                if (Place(monster, x, z, pack: false) is { } lair)
                {
                    lair.Unrisen = true;
                    placed.Add(lair);
                }
                break;
            }
        }
        return placed;
    }

    /// <summary>The necromancer's guard of the dead rises from the graves round his lair, up to <see cref="NecroDef.Guards"/>.</summary>
    private void RaiseGuards(Lair lair, NecroDef necro)
    {
        int want = Math.Min(necro.Guards, necro.Most);
        // The pack's spots nearest the den are the necromancer's own; his guard stands on the next ones out.
        for (int k = lair.PackIds.Count; k < PackSpots.Length && lair.RisenIds.Count < want; k++)
        {
            var (ox, oz) = PackSpots[k];
            int px = lair.X + ox, pz = lair.Z + oz;
            if (!World.InBounds(px, 0, pz)) continue;
            int py = Walk.GroundLevel(World, px, pz);
            if (py < 0 || Math.Abs(py - lair.Y) > GuardHeight) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, necro.Risen.Id, px, pz, py);
            if (id > 0) lair.RisenIds.Add(id);
        }
    }

    /// <summary>The necromancer's dead that fell (or were taken) are forgotten.</summary>
    private void ForgetRisen(Lair lair)
    {
        lair.RisenIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
        lair.MarchIds.RemoveAll(id => U.IndexOf(id) is var i && (i < 0 || !IsWild(i)));
    }

    /// <summary>The necromancer is dead: every one of the dead he raised falls where it stands.</summary>
    private void Unraise(Lair lair)
    {
        var u = U;
        foreach (int id in lair.RisenIds)
        {
            int i = u.IndexOf(id);
            if (i >= 0) _sim.Combat.Crush(i, Math.Max(1, u.Hp[i]));
        }
        lair.Necro = NecroState.Home;
        lair.MarchTarget = 0;
    }

    /// <summary>A necromancer looks for a battlefield from now on, not only from his first raising's time (test mode).</summary>
    public void RouseNecromancer(Lair lair)
    {
        if (lair.Monster.Lair!.Necro != null) lair.NextRaise = Math.Min(lair.NextRaise, _sim.Tick);
    }

    /// <summary>True if unit i is one of a necromancer's dead (see <see cref="NecroDef.Risen"/>); <paramref name="marching"/> if it marches on a town.</summary>
    public bool RaisedDead(int i, out bool marching)
    {
        marching = false;
        if ((uint)i >= (uint)U.Count || !IsWild(i)) return false;
        int id = U.Id[i];
        foreach (var lair in _lairs)
        {
            if (lair.RisenIds.Count == 0 || !lair.RisenIds.Contains(id)) continue;
            marching = lair.MarchIds.Contains(id);
            return true;
        }
        return false;
    }

    /// <summary>The necromancer's lair of unit i if it is the necromancer, or null.</summary>
    public Lair? NecromancerLair(int i)
    {
        if ((uint)i >= (uint)U.Count || !IsWild(i) || Def(i).Lair?.Necro == null) return null;
        int id = U.Id[i];
        foreach (var lair in _lairs)
            if (lair.PackIds.Contains(id)) return lair;
        return null;
    }

    /// <summary>Once a second for a necromancer's lair not yet cleared: what he does, his guard, and his marching dead.</summary>
    private void Necromance(Lair lair, NecroDef necro)
    {
        var u = U;
        int n = u.IndexOf(lair.PackIds[0]);
        long tick = _sim.Tick;
        bool hurt = u.Hp[n] * 2 <= _sim.MaxHpOf(n);
        switch (lair.Necro)
        {
            case NecroState.Home:
                if (tick < lair.NextRaise) break;
                if (lair.RisenIds.Count >= necro.Most || !FindField(lair, necro, out int fx, out int fy, out int fz))
                {
                    lair.NextRaise = tick + FieldLookTicks;
                    break;
                }
                (lair.FieldX, lair.FieldY, lair.FieldZ) = (fx, fy, fz);
                lair.Necro = NecroState.Going;
                lair.RaiseTick = tick + FieldTicks;
                GoTo(n, fx, fy, fz);
                break;
            case NecroState.Going:
                if (hurt || tick >= lair.RaiseTick || BloodAround(lair.FieldX, lair.FieldZ, necro.Field) < necro.Blood)
                {
                    GoHome(lair, n); // hurt, too long on the way, or the blood is gone (rain, a cleaner, another necromancer)
                    break;
                }
                if (NearField(lair, n))
                {
                    lair.Necro = NecroState.Raising;
                    lair.RaiseTick = tick + necro.CastTicks;
                    u.Order[n] = UnitOrder.Idle;
                    u.Field[n] = 0;
                    if (DeadRaisedTo(lair, necro) is { } b) _sim.Events.DeadRaised(b.Owner, lair, necro, 0);
                }
                else if (u.Target[n] == 0 && !(u.Order[n] == UnitOrder.Move && u.OrderX[n] == lair.FieldX && u.OrderZ[n] == lair.FieldZ))
                    GoTo(n, lair.FieldX, lair.FieldY, lair.FieldZ); // fought on the way: on again
                break;
            case NecroState.Raising:
                if (hurt)
                {
                    GoHome(lair, n);
                    break;
                }
                if (tick < lair.RaiseTick) break;
                if (NearField(lair, n)) Raise(lair, necro);
                else
                {
                    // He was drawn off: back to the battlefield to begin again.
                    lair.Necro = NecroState.Going;
                    lair.RaiseTick = tick + FieldTicks;
                    break;
                }
                GoHome(lair, n);
                break;
            case NecroState.Returning:
                if (DenDistance2(n, lair) <= Fix64.FromInt(HomeRadius * HomeRadius))
                {
                    lair.Necro = NecroState.Home;
                    lair.NextRaise = tick + necro.EveryTicks;
                }
                else if (u.Target[n] == 0 && !(u.Order[n] == UnitOrder.Move && u.OrderX[n] == lair.X && u.OrderZ[n] == lair.Z))
                    GoTo(n, lair.X, lair.Y, lair.Z);
                break;
        }
        KeepGuard(lair, n);
        if (lair.MarchIds.Count > 0) MarchOnTown(lair, necro);
    }

    private bool NearField(Lair lair, int n) =>
        Math.Abs(U.X[n].FloorToInt() - lair.FieldX) <= RaiseReach && Math.Abs(U.Z[n].FloorToInt() - lair.FieldZ) <= RaiseReach;

    private void GoTo(int n, int x, int y, int z) => _sim.Issue(new MoveCommand(Simulation.WildPlayer, new[] { U.Id[n] }, x, z, y));

    private void GoHome(Lair lair, int n)
    {
        lair.Necro = NecroState.Returning;
        U.ClearCombat(n);
        GoTo(n, lair.X, lair.Y, lair.Z);
    }

    /// <summary>
    /// The battlefield the necromancer goes to raise: of the blood on the ground within <see cref="NecroDef.Range"/> of his
    /// lair, summed in squares of <see cref="FieldCell"/> columns, the square that with the eight round it holds the most
    /// (ties to the lower row, then column); in it, the stain with the most blood (ties likewise) is the battlefield's
    /// middle, if at least <see cref="NecroDef.Blood"/> lies within <see cref="NecroDef.Field"/> of it. False if none does.
    /// </summary>
    public bool FindField(Lair lair, NecroDef necro, out int x, out int y, out int z)
    {
        x = y = z = 0;
        var blood = _sim.Blood;
        if (blood.Count == 0) return false;
        int r = necro.Range, cells = 2 * r / FieldCell + 1;
        int ox = lair.X - r, oz = lair.Z - r;
        var sum = new int[cells * cells];
        bool any = false;
        for (int s = 0; s < blood.Count; s++)
        {
            var st = blood[s];
            int dx = st.X - lair.X, dz = st.Z - lair.Z;
            if ((long)dx * dx + (long)dz * dz > (long)r * r) continue;
            sum[(st.Z - oz) / FieldCell * cells + (st.X - ox) / FieldCell] += st.Amount;
            any = true;
        }
        if (!any) return false;
        int best = -1, bestSum = 0;
        for (int cz = 0; cz < cells; cz++)
        for (int cx = 0; cx < cells; cx++)
        {
            if (sum[cz * cells + cx] == 0) continue;
            int t = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = cx + dx, nz = cz + dz;
                if (nx >= 0 && nz >= 0 && nx < cells && nz < cells) t += sum[nz * cells + nx];
            }
            if (t > bestSum) (best, bestSum) = (cz * cells + cx, t);
        }
        if (best < 0 || bestSum < necro.Blood) return false;
        int bx = best % cells, bz = best / cells, most = 0;
        for (int s = 0; s < blood.Count; s++)
        {
            var st = blood[s];
            int dx = st.X - lair.X, dz = st.Z - lair.Z;
            if ((long)dx * dx + (long)dz * dz > (long)r * r) continue;
            if ((st.X - ox) / FieldCell != bx || (st.Z - oz) / FieldCell != bz) continue;
            if (st.Amount > most || (st.Amount == most && (st.Z < z || (st.Z == z && st.X < x))))
                (most, x, z) = (st.Amount, st.X, st.Z);
        }
        if (BloodAround(x, z, necro.Field) < necro.Blood) return false;
        y = Walk.GroundLevel(World, x, z);
        return y >= 0;
    }

    /// <summary>The blood on the ground within <paramref name="radius"/> columns of (x, z).</summary>
    public int BloodAround(int x, int z, int radius)
    {
        var blood = _sim.Blood;
        int total = 0;
        for (int s = 0; s < blood.Count; s++)
        {
            var st = blood[s];
            if (Math.Abs(st.X - x) <= radius && Math.Abs(st.Z - z) <= radius) total += st.Amount;
        }
        return total;
    }

    /// <summary>
    /// The dead of the battlefield rise: one for each <see cref="RisenBlood"/> of blood within <see cref="NecroDef.Field"/>,
    /// at least one, up to <see cref="NecroDef.Party"/> and <see cref="NecroDef.Most"/> standing; on the stains, the most blood
    /// first (ties to the lower row, then column), round again if there are fewer. The blood there is gone. The first fill
    /// his guard up to <see cref="NecroDef.Guards"/>; the rest march.
    /// </summary>
    private void Raise(Lair lair, NecroDef necro)
    {
        var blood = _sim.Blood;
        int r = necro.Field;
        var stains = new List<Rts.Sim.World.Stain>();
        for (int s = 0; s < blood.Count; s++)
        {
            var st = blood[s];
            if (Math.Abs(st.X - lair.FieldX) <= r && Math.Abs(st.Z - lair.FieldZ) <= r) stains.Add(st);
        }
        int total = 0;
        foreach (var st in stains) total += st.Amount;
        stains.Sort((a, b) => a.Amount != b.Amount ? b.Amount.CompareTo(a.Amount) : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
        int count = Math.Min(Math.Max(1, total / RisenBlood), Math.Min(necro.Party, necro.Most - lair.RisenIds.Count));
        int raised = 0;
        for (int k = 0; k < count * 2 && raised < count && stains.Count > 0; k++)
        {
            var st = stains[k % stains.Count];
            int py = Walk.GroundLevel(World, st.X, st.Z);
            if (py < 0) continue;
            int id = _sim.SpawnUnit(Simulation.WildPlayer, necro.Risen.Id, st.X, st.Z, py);
            if (id <= 0) continue;
            raised++;
            lair.RisenIds.Add(id);
            if (lair.RisenIds.Count - lair.MarchIds.Count > necro.Guards) lair.MarchIds.Add(id);
        }
        foreach (var st in stains) blood.Clean(st.X, st.Z);
        lair.Raisings++;
        lair.Raised += raised;
        if (lair.MarchIds.Count > 0) lair.MarchTarget = 0; // pick the town to march on afresh, from this battlefield
    }

    /// <summary>The storage the dead raised at the necromancer's battlefield would march on: the players' nearest it within <see cref="NecroDef.March"/>, or null.</summary>
    private Building? DeadRaisedTo(Lair lair, NecroDef necro)
    {
        var b = StorageNearest(lair.FieldX, lair.FieldZ, -1);
        return b != null && b.ColumnDistance(lair.FieldX, lair.FieldZ) <= necro.March ? b : null;
    }

    /// <summary>
    /// The necromancer's guard: at home, those with nothing to do go after the intruder nearest the lair, or walk back to it
    /// (past the leash too); while he is out, they keep within <see cref="GuardKeep"/> of him, fighting what they meet.
    /// </summary>
    private void KeepGuard(Lair lair, int n)
    {
        var u = U;
        _risenMove.Clear();
        _risenAttack.Clear();
        int intruder = -2;
        Fix64 leash = Fix64.FromInt(lair.Monster.Lair!.Leash), home = Fix64.FromInt(HomeRadius);
        int nx = u.X[n].FloorToInt(), nz = u.Z[n].FloorToInt();
        foreach (int id in lair.RisenIds)
        {
            if (lair.MarchIds.Contains(id)) continue;
            int i = u.IndexOf(id);
            if (lair.Necro == NecroState.Home)
            {
                Fix64 d2 = DenDistance2(i, lair);
                bool goingHome = u.Order[i] == UnitOrder.Move && u.OrderX[i] == lair.X && u.OrderZ[i] == lair.Z;
                if (d2 > leash * leash)
                {
                    if (!goingHome) _risenMove.Add(id);
                    continue;
                }
                if (u.Target[i] != 0 || (u.Order[i] != UnitOrder.Idle && !goingHome)) continue;
                if (intruder == -2) intruder = Intruder(lair);
                if (intruder >= 0) Attack(i, intruder);
                else if (!goingHome && d2 > home * home) _risenMove.Add(id);
            }
            else
            {
                if (u.Target[i] != 0) continue;
                int dx = u.X[i].FloorToInt() - nx, dz = u.Z[i].FloorToInt() - nz;
                bool headed = u.Order[i] == UnitOrder.Move && Math.Abs(u.OrderX[i] - nx) <= 1 && Math.Abs(u.OrderZ[i] - nz) <= 1;
                if ((Math.Abs(dx) > GuardKeep || Math.Abs(dz) > GuardKeep) && !headed) _risenAttack.Add(id);
            }
        }
        if (_risenMove.Count > 0) _sim.Issue(new MoveCommand(Simulation.WildPlayer, _risenMove.ToArray(), lair.X, lair.Z, lair.Y));
        if (_risenAttack.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _risenAttack.ToArray(), nx, nz));
    }

    /// <summary>
    /// The necromancer's marching dead go for the players' storage nearest the battlefield within <see cref="NecroDef.March"/>
    /// (the one they went for while it stands and is still that player's), attack-moving, and batter it once within
    /// <see cref="ArriveReach"/>; its owner hears of it when they set out. With none in reach they come to guard him.
    /// </summary>
    private void MarchOnTown(Lair lair, NecroDef necro)
    {
        var u = U;
        var b = lair.MarchTarget != 0 ? _sim.Buildings.Get(lair.MarchTarget) : null;
        if (b == null || b.Owner != lair.MarchPlayer || !b.Active || !b.Def.Storage)
        {
            b = DeadRaisedTo(lair, necro);
            if (b == null)
            {
                // Nothing in reach: they come to guard him.
                lair.MarchTarget = 0;
                lair.MarchIds.Clear();
                return;
            }
            lair.MarchTarget = b.Id;
            lair.MarchPlayer = b.Owner;
            _sim.Events.DeadRaised(b.Owner, lair, necro, lair.MarchIds.Count);
        }
        var (mx, mz) = Mid(b);
        _risenMove.Clear();
        _risenAttack.Clear();
        foreach (int id in lair.MarchIds)
        {
            int i = u.IndexOf(id);
            if (u.Target[i] != 0 || u.TargetBuilding[i] == b.Id) continue; // fighting, or battering it already
            bool headed = u.Order[i] == UnitOrder.Move && u.FightsOnTheWay(i) && u.OrderX[i] == mx && u.OrderZ[i] == mz;
            if (u.TargetBuilding[i] != 0 || (u.Order[i] != UnitOrder.Idle && !headed)) continue;
            if (b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= ArriveReach) _risenAttack.Add(id);
            else if (!headed) _risenMove.Add(id);
        }
        if (_risenMove.Count > 0) _sim.Issue(new AttackMoveCommand(Simulation.WildPlayer, _risenMove.ToArray(), mx, mz));
        if (_risenAttack.Count > 0) _sim.Issue(new AttackBuildingCommand(Simulation.WildPlayer, _risenAttack.ToArray(), b.Id));
    }
}
