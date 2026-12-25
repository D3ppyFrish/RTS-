using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Bringing a flyer down (<see cref="FlightDef.Ground"/>, the dragon; see "The dragon" in docs/rules.md). Up in the air a
/// flyer is out of reach of blows struck hand to hand. One with a <see cref="FlightDef.Ground"/> can be shot down: each
/// shot that lands on it while it is aloft counts <see cref="ShotWeight"/>, a flyer's blow <see cref="FlyerWeight"/> and a
/// siege engine's <see cref="SiegeWeight"/>, and the count wanes by a quarter every second. Once it reaches the flyer's
/// <see cref="FlightDef.Ground"/> the flyer is <b>grounded</b>: it crashes to the ground and is held there for
/// <see cref="FlightDef.GroundedTicks"/>, crawling at <see cref="GroundedPace"/> percent, taking <see cref="GroundedPercent"/>
/// percent more from every hit, and in reach of swords and spears. Then it climbs away, and cannot be grounded again
/// for <see cref="AirborneTicks"/>. The players with units near are told. So a dragon is fought with a line of archers or
/// engines to bring it down and a line of blades to pile in while it is down.
/// <para>A boss's move that burns (<see cref="BossMoveDef.Burns"/>, the dragon's breath) sets every tree in its ring
/// alight (in weather a fire can be lit in) and scorches each building in it; it is aimed at the building the boss is
/// battering when there is no foe to aim at, so a town it reaches burns.</para>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>What a shot landing on a flyer aloft counts towards grounding it.</summary>
    public const int ShotWeight = 1;
    /// <summary>What a flyer's blow on a flyer aloft counts.</summary>
    public const int FlyerWeight = 2;
    /// <summary>What a siege engine's shot on a flyer aloft counts: a bolt or a boulder through the wing.</summary>
    public const int SiegeWeight = 4;
    /// <summary>Percent more a grounded flyer takes from every hit.</summary>
    public const int GroundedPercent = 25;
    /// <summary>Percent of its pace a grounded flyer crawls at.</summary>
    public const int GroundedPace = 40;
    /// <summary>Ticks after it climbs away before a flyer can be grounded again.</summary>
    public const int AirborneTicks = 8 * Tps;
    /// <summary>Columns from a grounded flyer within which a player's units have to be for the player to be told.</summary>
    public const int GroundTellRadius = 40;

    private sealed class Grounding
    {
        public int Hits;
        /// <summary>The tick it is no longer held down.</summary>
        public long Until;
        /// <summary>The tick from which it can be grounded again.</summary>
        public long Next;
    }

    // By the flyer's unit id, so they are worked through in the same order everywhere.
    private readonly SortedDictionary<int, Grounding> _grounding = new();
    private readonly List<int> _goneGrounding = new();

    /// <summary>Times flyers were grounded since the match began.</summary>
    public int Groundings { get; private set; }
    /// <summary>Buildings scorched by bosses' fiery moves since the match began.</summary>
    public int BuildingsBurned { get; private set; }

    /// <summary>True if unit i is a flyer held down on the ground now.</summary>
    public bool Grounded(int i) =>
        _grounding.Count > 0 && (uint)i < (uint)U.Count && _grounding.TryGetValue(U.Id[i], out var g) && g.Until > _sim.Tick;

    /// <summary>The ticks left of flyer i being held down, or 0.</summary>
    public int GroundedLeft(int i) =>
        _grounding.Count > 0 && (uint)i < (uint)U.Count && _grounding.TryGetValue(U.Id[i], out var g) && g.Until > _sim.Tick
            ? (int)(g.Until - _sim.Tick) : 0;

    /// <summary>How near (0 to 100) flyer i is to being grounded, for the game's panels.</summary>
    public int GroundingPercent(int i)
    {
        if (_grounding.Count == 0 || (uint)i >= (uint)U.Count || Def(i).Flight is not { Ground: > 0 } f) return 0;
        return _grounding.TryGetValue(U.Id[i], out var g) ? Math.Min(100, g.Hits * 100 / f.Ground) : 0;
    }

    /// <summary>Unit i's hit on unit t has landed: if t is a flyer aloft that can be grounded, it counts towards it.</summary>
    private void Ground(int i, UnitDef def, int t)
    {
        var target = Def(t);
        if (target.Flight is not { Ground: > 0 } flight) return;
        int weight = def.Role == UnitRole.Siege ? SiegeWeight : def.Flies ? FlyerWeight : def.IsRanged ? ShotWeight : 0;
        if (weight == 0 || !Aloft(t)) return;
        var u = U;
        long tick = _sim.Tick;
        if (!_grounding.TryGetValue(u.Id[t], out var g)) _grounding[u.Id[t]] = g = new Grounding();
        if (tick < g.Next) return;
        g.Hits += weight;
        if (g.Hits < flight.Ground) return;
        g.Hits = 0;
        g.Until = tick + flight.GroundedTicks;
        g.Next = g.Until + AirborneTicks;
        Groundings++;
        // It crashes down: a wind-up is lost, and it is stunned a moment as it hits the ground.
        if (_bosses.TryGetValue(u.Id[t], out var b) && b.Move >= 0)
        {
            b.Move = -1;
            BossInterrupts++;
        }
        u.Stunned[t] = Math.Max(u.Stunned[t], Tps);
        u.Cooldown[t] = Math.Max(u.Cooldown[t], Tps);
        var told = new bool[Simulation.WildPlayer];
        Fix64 r = Fix64.FromInt(GroundTellRadius);
        int ground = _sim.Movement.GroundUnder(u.X[t].FloorToInt(), u.Z[t].FloorToInt());
        for (int j = 0; j < u.Count; j++)
        {
            int p = u.Owner[j];
            if (p >= Simulation.WildPlayer || told[p] || u.Hp[j] <= 0 || !Within(t, j, r)) continue;
            told[p] = true;
            _sim.Events.DragonGrounded(p, u.X[t].FloorToInt(), ground, u.Z[t].FloorToInt(), u.Id[t], u.Def[t], flight.GroundedTicks / Tps);
        }
    }

    /// <summary>A hit's damage on unit t: more while it is a flyer held down.</summary>
    private int GroundedDamage(int t, int damage) =>
        damage > 0 && _grounding.Count > 0 && Grounded(t) ? damage * (100 + GroundedPercent) / 100 : damage;

    /// <summary>Once a second: the count towards grounding each flyer wanes, and the dead are forgotten.</summary>
    private void StepGrounding()
    {
        var u = U;
        _goneGrounding.Clear();
        foreach (var (id, g) in _grounding)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0) _goneGrounding.Add(id);
            else g.Hits -= (g.Hits + 3) / 4;
        }
        foreach (int id in _goneGrounding) _grounding.Remove(id);
    }

    /// <summary>
    /// A move that burns (<see cref="BossMoveDef.Burns"/>) lands round (x, z) on level y: the trees in its ring catch alight
    /// and every building in it hostile to <paramref name="by"/> (the wild's: every player's; a colossus's: its enemies')
    /// is scorched, by <paramref name="by"/>.
    /// </summary>
    private readonly List<Building> _burning = new();

    private void Burn(BossMoveDef move, Fix64 x, int y, Fix64 z, int by)
    {
        int cx = x.FloorToInt(), cz = z.FloorToInt();
        int r = move.Radius.FloorToInt();
        long r2 = (move.Radius * move.Radius).FloorToInt();
        var w = _sim.World;
        if (_sim.Fire.CanKindle)
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (((dx + dz) & 1) != 0 || (long)dx * dx + (long)dz * dz > r2) continue; // every other column: the fire does the rest
                int bx = cx + dx, bz = cz + dz;
                if (!w.InBounds(bx, 0, bz)) continue;
                int top = _sim.Movement.GroundUnder(bx, bz) - 1;
                if (top < y - MoveHeight || top > y + 12 || !FireSystem.CanBurn(w.Get(bx, top, bz))) continue;
                _sim.Fire.IgniteAround(bx, top, bz, by);
            }
        if (move.Burns <= 0) return;
        // The buildings in the ring are gathered first: one burnt down is taken off the list being read.
        _burning.Clear();
        foreach (var b in _sim.Buildings.All)
            if (b.Owner >= 0 && b.Owner < Simulation.WildPlayer && b.Owner != by && Hostile(by, b.Owner) && b.ColumnDistance(cx, cz) <= r) _burning.Add(b);
        foreach (var b in _burning)
        {
            if (_sim.Buildings.Get(b.Id) != b) continue; // brought down with one burnt before it
            Scorch(b, move.Burns, by);
            BuildingsBurned++;
        }
        _burning.Clear();
    }

    private void HashGrounding(Action<long> mix)
    {
        mix(_grounding.Count);
        foreach (var (id, g) in _grounding)
        {
            mix(id);
            mix(g.Hits);
            mix(g.Until);
            mix(g.Next);
        }
        mix(Groundings);
        mix(BuildingsBurned);
    }
}
