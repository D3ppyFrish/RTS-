using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Boiling oil (every faction, no tech; see "Boiling oil" in docs/rules.md): a unit (not a machine) standing on its side's
/// finished wall, gate or tower tips a pot of boiling oil onto the enemy at the foot of it. Once a second each such unit
/// that is ready looks at the ground within <see cref="OilRules.Reach"/> columns of its column and at least two levels
/// below it (not under a building) for the patch (<see cref="OilRules.Radius"/> columns round) where the enemy is
/// thickest: a unit counts 1, one raising a ladder 2 and a machine 3, and a patch worth less than
/// <see cref="OilRules.Least"/>, or one that oil is already falling or burning on, is passed over. It pays
/// <see cref="OilRules.Wood"/> wood from its side's storage and the pot tips (<see cref="OilRules.WindupTicks"/>); then
/// the oil lands: everyone hostile in the patch is scalded (<see cref="OilRules.Scald"/>, no armour stops it, the kill the
/// pourer's), ladders raised there by hand catch and fall, and the oil burns for <see cref="OilRules.Ticks"/>,
/// <see cref="OilRules.Burn"/> a second to anyone hostile in it. Machines (a ram, a siege tower), all timber, take
/// <see cref="OilRules.Machines"/> percent of both. In rain or a storm it scalds but does not catch.
///
/// Those caught in it who are free to (see <see cref="FreeToDodge"/>: not holding, not sent somewhere, not machines)
/// scramble out of the burning patch on their own and keep their orders, so they come back at the wall once it has
/// burnt out: a ram cannot, so oil is the answer to a ram at the gate, and the attacker's answer is to clear the walls.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A pot of oil tipping: whose, by whom (an id), from where (the pourer's column and level), onto where (the patch's middle column and its ground level), and when it lands.</summary>
    public readonly record struct OilPour(int Owner, int By, int FromX, int FromY, int FromZ, int X, int Y, int Z, long Lands);

    /// <summary>Oil that has landed: whose, by whom, where (the patch's middle column, its ground level), when it landed, the ticks it still burns, and whether it caught.</summary>
    public readonly record struct OilPool(int Owner, int By, int X, int Y, int Z, long Landed, int Left, bool Burning);

    private readonly List<OilPour> _pours = new();
    private readonly List<OilPool> _pools = new();
    // Pourers waiting for their next pot: unit id -> the tick they are ready again.
    private readonly SortedDictionary<int, long> _oilReady = new();
    private readonly List<int> _oilExpired = new();

    /// <summary>Pots tipping now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<OilPour> OilPours => _pours;
    /// <summary>Oil burning (or steaming, in the rain) at the foot of the walls now, oldest first (for the game to draw).</summary>
    public IReadOnlyList<OilPool> OilPools => _pools;

    /// <summary>Pots of oil poured since the match began.</summary>
    public long OilPoured { get; private set; }
    /// <summary>Hits units took from boiling oil since the match began: a scald as it lands, and each second burning in it.</summary>
    public long OilBurns { get; private set; }
    /// <summary>Ladders that caught and fell under boiling oil since the match began.</summary>
    public long OilLadders { get; private set; }
    /// <summary>Times a unit scrambled out of burning oil since the match began.</summary>
    public long OilScrambles { get; private set; }

    /// <summary>The tick unit i can pour oil again, if it is still waiting; 0 if ready.</summary>
    public long OilReadyAt(int i) =>
        (uint)i < (uint)U.Count && _oilReady.TryGetValue(U.Id[i], out long t) && t > _sim.Tick ? t : 0;

    /// <summary>True if unit i could pour oil from where it stands (ready or not): on a finished wall, gate or tower of its side, and able to.</summary>
    public bool CanPourOil(int i)
    {
        if ((uint)i >= (uint)U.Count) return false;
        var u = U;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Town[i] != 0 || u.Subdued[i] || u.Aboard[i] != 0
            || u.Illusion[i] > 0 || u.Rout[i] > 0 || u.Asleep[i] > 0 || u.Frozen[i] > 0) return false;
        var def = Def(i);
        if (def.Machine || def.IsBoat) return false;
        return _sim.Economy.WallUnder(i) is { } on && on.Active && on.Owner == u.Owner[i];
    }

    /// <summary>True if unit i stands in burning oil hostile to it now.</summary>
    public bool InBurningOil(int i)
    {
        if ((uint)i >= (uint)U.Count || _pools.Count == 0) return false;
        int x = U.X[i].FloorToInt(), z = U.Z[i].FloorToInt();
        foreach (var p in _pools)
            if (p.Burning && Hostile(U.Owner[i], p.Owner) && InPatch(x, U.Y[i], z, p.X, p.Y, p.Z)) return true;
        return false;
    }

    /// <summary>True if column (x, z) at level y is in the patch of oil whose middle is (cx, cz) at level cy.</summary>
    private bool InPatch(int x, int y, int z, int cx, int cy, int cz)
    {
        int r = Rules.Oil.Radius;
        return Math.Abs(x - cx) <= r && Math.Abs(z - cz) <= r && Math.Abs(y - cy) <= 1;
    }

    /// <summary>True if oil is falling or burning on a patch whose middle is within a column of (x, z).</summary>
    private bool OilCovers(int x, int z)
    {
        foreach (var p in _pours)
            if (Math.Abs(p.X - x) <= 1 && Math.Abs(p.Z - z) <= 1) return true;
        foreach (var p in _pools)
            if (p.Burning && Math.Abs(p.X - x) <= 1 && Math.Abs(p.Z - z) <= 1) return true;
        return false;
    }

    /// <summary>Each tick, after the units have moved: oil lands, burns, and those in it scramble out; once a second the walls' defenders pour.</summary>
    private void StepOil()
    {
        long tick = _sim.Tick;
        for (int k = 0; k < _pours.Count; k++)
        {
            var p = _pours[k];
            if (p.Lands > tick) continue;
            Land(p);
            _pours.RemoveAt(k--);
        }
        if (_pools.Count > 0) StepPools(tick);
        if (tick % Tps == 0) Pour(tick);
        if (tick % (30 * Tps) == 0) PruneOilWaits(tick);
    }

    /// <summary>A pot's oil lands: scalds the enemy in the patch, burns their ladders there, and lies burning (or only steaming, in the rain).</summary>
    private void Land(OilPour p)
    {
        var rules = Rules.Oil;
        bool burns = FireSystem.WeatherPercent(_sim.Conditions.Weather) > 0 && rules.Ticks > 0;
        Burn(p.Owner, p.By, p.X, p.Y, p.Z, rules.Scald);
        if (burns)
            OilLadders += _sim.Economy.BurnLadders(p.Owner, p.X - rules.Radius, p.Z - rules.Radius, p.X + rules.Radius, p.Z + rules.Radius, p.Y);
        _pools.Add(new OilPool(p.Owner, p.By, p.X, p.Y, p.Z, _sim.Tick, burns ? rules.Ticks : Tps, burns));
    }

    /// <summary>Everyone hostile to <paramref name="owner"/> in the patch loses <paramref name="damage"/> (machines their share), the kill <paramref name="by"/>'s.</summary>
    private void Burn(int owner, int by, int x, int y, int z, int damage)
    {
        if (damage <= 0) return;
        var u = U;
        int r = Rules.Oil.Radius;
        Near(Fix64.FromInt(x) + Fix64.Half, y, Fix64.FromInt(z) + Fix64.Half, Fix64.FromInt(r + 1), 1, owner, allies: false, _near);
        foreach (int j in _near)
        {
            if (Spared(j) || u.Burrowed[j] || u.Hp[j] <= 0) continue;
            if (!InPatch(u.X[j].FloorToInt(), u.Y[j], u.Z[j].FloorToInt(), x, y, z)) continue;
            int d = Def(j).Machine ? damage * Rules.Oil.Machines / 100 : damage;
            if (d <= 0) continue;
            _pending[j] += d;
            if (_hitBy[j] == 0) _hitBy[j] = by;
            Sear(j); // burning oil sears (CombatSystem.Searing.cs)
            OilBurns++;
        }
    }

    /// <summary>The oil burns once a second; every few ticks those caught in it who are free to scramble out; it burns out.</summary>
    private void StepPools(long tick)
    {
        var u = U;
        var rules = Rules.Oil;
        for (int k = _pools.Count - 1; k >= 0; k--)
        {
            var p = _pools[k];
            long age = tick - p.Landed;
            if (p.Burning && age > 0 && age % Tps == 0) Burn(p.Owner, p.By, p.X, p.Y, p.Z, rules.Burn);
            if (p.Burning && age % 4 == 1) Scramble(p);
            if (p.Left <= 1) _pools.RemoveAt(k);
            else _pools[k] = p with { Left = p.Left - 1 };
        }
    }

    /// <summary>Those hostile to the pool's owner standing in it who are free to step out walk to just past its edge, away from its middle, and stay out until it burns out.</summary>
    private void Scramble(OilPool p)
    {
        var u = U;
        int r = Rules.Oil.Radius;
        Fix64 cx = Fix64.FromInt(p.X) + Fix64.Half, cz = Fix64.FromInt(p.Z) + Fix64.Half;
        Near(cx, p.Y, cz, Fix64.FromInt(r + 1), 1, p.Owner, allies: false, _inRing);
        foreach (int j in _inRing)
        {
            if (Spared(j) || !FreeToDodge(j)) continue;
            if (!InPatch(u.X[j].FloorToInt(), u.Y[j], u.Z[j].FloorToInt(), p.X, p.Y, p.Z)) continue;
            Fix64 dx = u.X[j] - cx, dz = u.Z[j] - cz;
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            if (len < Fix64.FromRatio(1, 4)) (dx, dz, len) = ((u.Id[j] & 1) == 0 ? Fix64.One : -Fix64.One, Fix64.Zero, Fix64.One);
            if (!Dive(j, cx, cz, dx / len, dz / len, Fix64.FromInt(r + 2))) continue;
            u.Kite[j] = p.Left + 2;
            OilScrambles++;
        }
    }

    /// <summary>Once a second, each defender on the walls that is ready tips a pot onto the thickest enemy at the foot of it, if it is worth the wood.</summary>
    private void Pour(long tick)
    {
        var u = U;
        var rules = Rules.Oil;
        var econ = _sim.Economy;
        var w = _sim.World;
        var cost = rules.Wood > 0 ? new[] { new GoodAmount(Good.Wood, rules.Wood) } : Array.Empty<GoodAmount>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer) continue;
            if (_oilReady.TryGetValue(u.Id[i], out long ready) && ready > tick) continue;
            if (!CanPourOil(i)) continue;
            int px = u.X[i].FloorToInt(), pz = u.Z[i].FloorToInt(), py = u.Y[i];
            int reach = rules.Reach, r = rules.Radius;
            Near(Fix64.FromInt(px) + Fix64.Half, py, Fix64.FromInt(pz) + Fix64.Half, Fix64.FromInt(reach + r + 1), Walk.MaxLadder + 2, u.Owner[i], allies: false, _near);
            if (_near.Count == 0) continue;
            int bestX = 0, bestZ = 0, bestY = 0, best = 0, bestD = int.MaxValue;
            for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                int x = px + dx, z = pz + dz;
                if (!w.InBounds(x, 1, z) || Buildings.AtColumn(x, z) != null || OilCovers(x, z)) continue;
                int gy = Walk.GroundLevel(w, x, z);
                if (gy < 0 || py - gy < 2) continue;
                int score = 0;
                foreach (int j in _near)
                {
                    if (Spared(j) || u.Burrowed[j] || u.Hp[j] <= 0) continue;
                    if (!InPatch(u.X[j].FloorToInt(), u.Y[j], u.Z[j].FloorToInt(), x, gy, z)) continue;
                    score += Def(j).Machine ? 3 : u.Job[j] == UnitJob.Ladder ? 2 : 1;
                }
                int d = Math.Abs(dx) + Math.Abs(dz);
                if (score > best || (score == best && score > 0 && d < bestD)) (best, bestD, bestX, bestZ, bestY) = (score, d, x, z, gy);
            }
            if (best < rules.Least || !econ.TrySpend(u.Owner[i], cost, px, pz)) continue;
            _pours.Add(new OilPour(u.Owner[i], u.Id[i], px, py, pz, bestX, bestY, bestZ, tick + rules.WindupTicks));
            _oilReady[u.Id[i]] = tick + rules.WaitTicks;
            OilPoured++;
        }
    }

    /// <summary>Forgets the waits that are over (and those of the dead), so the table stays small.</summary>
    private void PruneOilWaits(long tick)
    {
        _oilExpired.Clear();
        foreach (var (id, t) in _oilReady)
            if (t <= tick || U.IndexOf(id) < 0) _oilExpired.Add(id);
        foreach (int id in _oilExpired) _oilReady.Remove(id);
    }

    private void HashOil(Action<long> mix)
    {
        mix(_pours.Count);
        foreach (var p in _pours)
        {
            mix(p.Owner); mix(p.By); mix(p.FromX); mix(p.FromY); mix(p.FromZ); mix(p.X); mix(p.Y); mix(p.Z); mix(p.Lands);
        }
        mix(_pools.Count);
        foreach (var p in _pools)
        {
            mix(p.Owner); mix(p.By); mix(p.X); mix(p.Y); mix(p.Z); mix(p.Landed); mix(p.Left); mix(p.Burning ? 1 : 0);
        }
        mix(_oilReady.Count);
        foreach (var (id, t) in _oilReady) { mix(id); mix(t); }
        mix(OilPoured); mix(OilBurns); mix(OilLadders); mix(OilScrambles);
    }
}
