using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.World;

/// <summary>
/// A conquest battle in the match (see <see cref="Simulation.Conquest"/>, <see cref="ConquestRun"/> and "Conquest" in
/// docs/rules.md). On the first tick it gives <see cref="Player"/> the honour guard carried over, each with the valour,
/// experience, renown and skills it had, and every boon picked so far (goods in the town hall; units beside it, at their
/// veteran rank); and it gives each rival the region's <see cref="ConquestRegionDef.RivalGoods"/> and
/// <see cref="RallyGoods"/> for each region already taken (the realm rallies against the conqueror). The battle is won
/// as any match is (every rival out, or the ancient sites held); <see cref="Survivors"/> is who carries over after.
/// </summary>
public sealed class ConquestSystem
{
    /// <summary>The player who conquers: the west start.</summary>
    public const int Player = 0;

    /// <summary>Of each of food, wood, stone and gold, what every rival starts with besides for each region already taken.</summary>
    public const int RallyGoods = 40;

    private readonly Simulation _sim;
    private readonly List<int> _guardIds = new();
    private bool _begun;

    internal ConquestSystem(Simulation sim) => _sim = sim;

    /// <summary>The battle played, or null (not a conquest battle).</summary>
    public ConquestBattle? Battle { get; internal set; }

    /// <summary>The honour guard given at the start (ids), as they were given.</summary>
    public IReadOnlyList<int> GuardIds => _guardIds;

    /// <summary>Units the boons gave at the start.</summary>
    public int BoonUnits { get; private set; }

    internal void Step()
    {
        if (Battle is not { } battle || _begun) return;
        _begun = true;
        int p = Player;
        int sx = _sim.World.SizeX / 2, sz = _sim.World.SizeZ / 2;
        foreach (var s in _sim.Map.Starts)
            if (s.Player == p) (sx, sz) = (s.X, s.Z);
        var faction = _sim.FactionOf(p);
        var u = _sim.Units;
        int k = 0;
        int Place(string unit)
        {
            // In rows north of the start (the usual units stand to the south).
            for (int tries = 0; tries < 40; tries++, k++)
            {
                int x = Math.Clamp(sx - 5 + k % 10, 0, _sim.World.SizeX - 1);
                int z = Math.Clamp(sz - 6 - k / 10, 0, _sim.World.SizeZ - 1);
                if (_sim.Buildings.At(x, Math.Max(0, Walk.GroundLevel(_sim.World, x, z)), z) != null) continue;
                k++;
                return _sim.SpawnUnit(p, unit, x, z);
            }
            return -1;
        }
        foreach (var c in battle.Guard)
        {
            int id = Place(c.Unit);
            int i = id > 0 ? u.IndexOf(id) : -1;
            if (i < 0) continue;
            u.Valor[i] = Math.Min(c.Valor, CombatSystem.MaxValor);
            u.Xp[i] = c.Xp;
            u.Renown[i] = c.Renown;
            u.Learned[i] = c.Learned;
            _guardIds.Add(id);
        }
        var hall = _sim.Economy.TownHall(p);
        foreach (var boon in battle.Boons)
        {
            if (hall != null)
                foreach (var g in boon.Goods) hall.Stock[(int)g.Good] += g.Amount;
            foreach (var (unit, n) in boon.Units)
                for (int c = 0; c < n; c++)
                {
                    int id = Place(faction.Own(unit).Id);
                    int i = id > 0 ? u.IndexOf(id) : -1;
                    if (i < 0) continue;
                    BoonUnits++;
                    if (boon.Valor > 0 && _sim.Combat.Soldier(i)) u.Valor[i] = boon.Valor;
                }
        }
        for (int r = 0; r < Simulation.WildPlayer; r++)
        {
            if (r == p || _sim.Economy.TownHall(r) is not { } theirs) continue;
            foreach (var g in battle.Region.RivalGoods) theirs.Stock[(int)g.Good] += g.Amount;
            foreach (var good in new[] { Good.Food, Good.Wood, Good.Stone, Good.Gold })
                theirs.Stock[(int)good] += RallyGoods * battle.Taken;
        }
    }

    /// <summary>
    /// Who carries over from this match as the honour guard: every hero of the player's still alive, then up to
    /// <paramref name="most"/> of their other soldiers with the most valour (more than none), the oldest first on a tie.
    /// </summary>
    public static IReadOnlyList<CarriedUnit> Survivors(Simulation sim, int player, int most = ConquestRun.GuardSize)
    {
        var u = sim.Units;
        var heroes = new List<CarriedUnit>();
        var soldiers = new List<(int Valor, int Id, CarriedUnit Unit)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || u.Hp[i] <= 0 || u.Illusion[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            var c = new CarriedUnit(def.Id, u.Valor[i], u.Xp[i], u.Renown[i], u.Learned[i]);
            if (sim.Heroes.IsHero(i)) heroes.Add(c);
            else if (sim.Combat.Soldier(i) && u.Valor[i] > 0) soldiers.Add((u.Valor[i], u.Id[i], c));
        }
        soldiers.Sort((a, b) => a.Valor != b.Valor ? b.Valor.CompareTo(a.Valor) : a.Id.CompareTo(b.Id));
        var list = new List<CarriedUnit>(heroes);
        for (int k = 0; k < soldiers.Count && k < most; k++) list.Add(soldiers[k].Unit);
        return list;
    }

    public ulong ComputeHash()
    {
        ulong h = 0x84CAA73B6A09E667UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(Battle?.Region.Index ?? -1); Mix(Battle?.Taken ?? 0); Mix(_begun ? 1 : 0); Mix(BoonUnits);
        foreach (int id in _guardIds) Mix(id);
        return h;
    }
}
