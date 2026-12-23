using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Faction powers (Units/PowerSystem.cs), at the smart levels (Easy and up): it calls its own down the moment it is charged
// on the best spot it sees, as auto-cast does (PowerSystem.BestSpot), from Normal up saving it for a big fight, and Hard keeping one that aids its own (the banner, the dark, the forest) for
// fights on the rivals' side of the map, pushing its attacks home (its walls and towers hold its own side). From Normal up it also answers a rival's: its units
// standing where a rival's power that strikes is coming down get out of the ring before it lands (and are left to it
// until then), and its fighters near a rival's Hour of Legends banner go to tear it down.
public sealed partial class AiPlayer
{
    /// <summary>Columns beyond a rival power's reach its units run to.</summary>
    public const int DodgeMargin = 4;
    /// <summary>Most of its fighters it sends to tear a rival's banner down.</summary>
    public const int BannerParty = 6;
    /// <summary>Columns from a rival's banner within which it sends fighters at it.</summary>
    public const int BannerCall = 24;
    /// <summary>From Normal up it saves its power for a big fight: enemy fighters a power that strikes wants in its reach.</summary>
    public const int SkilledStrikeLeast = 10;
    /// <summary>From Normal up, fighters of its own and of the enemy's each that a power that aids its own wants.</summary>
    public const int SkilledAidLeast = 7;

    // Its units getting out from under a rival's power (by id), left to it until _dodgeUntil.
    private readonly List<int> _dodging = new();
    private long _dodgeUntil;
    // Rival calls it has answered, by when they were called and who called them.
    private readonly List<(long Called, int Owner)> _answered = new();

    /// <summary>Its own power called down, and its answer to a rival's (see the top of this file).</summary>
    private void Powers(Simulation sim, Action<Command> issue)
    {
        var powers = sim.Powers;
        if (_dodging.Count > 0 && sim.Tick >= _dodgeUntil) _dodging.Clear();
        if (powers.CanCall(Player) == PowerResult.Ok && powers.BestSpot(Player, out int x, out int z, Skilled ? SkilledStrikeLeast : 0, Skilled ? SkilledAidLeast : 0)
            && !(Hard && Aids(powers.PowerOf(Player)!.Kind) && NearOwnHall(sim, x, z)))
        {
            issue(new PowerCommand(Player, x, z));
            Note(sim, $"calls down {powers.PowerOf(Player)!.Name} at {x},{z}");
        }
        if (!Skilled) return;
        _answered.RemoveAll(a => a.Called < sim.Tick - 120 * Tps);
        foreach (var c in powers.Calls)
        {
            if (!Rival(c.Owner) || _answered.Contains((c.Called, c.Owner))) continue;
            if (!c.Landed && c.Kind is not (PowerKind.Legends or PowerKind.Forest))
            {
                _answered.Add((c.Called, c.Owner));
                Dodge(sim, c, issue);
            }
            else if (c.Landed && c.Kind == PowerKind.Legends)
            {
                _answered.Add((c.Called, c.Owner));
                TearDown(sim, c, issue);
            }
        }
    }

    private static bool Aids(PowerKind kind) => kind is PowerKind.Legends or PowerKind.Night or PowerKind.Forest;

    /// <summary>True if (x, z) is nearer one of its own finished town halls than any rival's: on its own side of the map.</summary>
    private bool NearOwnHall(Simulation sim, int x, int z)
    {
        long own = long.MaxValue, rival = long.MaxValue;
        foreach (var b in sim.Buildings.All)
        {
            if (!b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long dx = b.X - x, dz = b.Z - z, d = dx * dx + dz * dz;
            if (b.Owner == Player) own = Math.Min(own, d);
            else if (Rival(b.Owner)) rival = Math.Min(rival, d);
        }
        return own <= rival;
    }

    /// <summary>Its units within the call's reach run out of it, straight away from its middle.</summary>
    private void Dodge(Simulation sim, PowerSystem.Call c, Action<Command> issue)
    {
        var u = sim.Units;
        int reach = (c.Kind == PowerKind.Quake ? PowerSystem.CrackHalf : c.Radius) + 1;
        int run = reach + DodgeMargin;
        int moved = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Hp[i] <= 0 || u.Aboard[i] != 0 || !sim.Powers.Within(c, i, reach)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.IsBoat) continue;
            int ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
            int dx = ux - c.X, dz = uz - c.Z;
            if (dx == 0 && dz == 0) dx = (u.Id[i] & 1) == 0 ? 1 : -1;
            int len = Math.Max(1, (int)IntMath.ISqrt((long)dx * dx + (long)dz * dz));
            int tx = Math.Clamp(c.X + dx * run / len, 0, sim.World.SizeX - 1), tz = Math.Clamp(c.Z + dz * run / len, 0, sim.World.SizeZ - 1);
            issue(new MoveCommand(Player, new[] { u.Id[i] }, tx, tz));
            if (!_dodging.Contains(u.Id[i])) _dodging.Add(u.Id[i]);
            moved++;
        }
        if (moved == 0) return;
        _dodgeUntil = Math.Max(_dodgeUntil, c.Lands + Tps);
        Note(sim, $"gets {moved} out from under {sim.FactionOf(c.Owner).Power?.Name}");
    }

    /// <summary>Its nearest fighters go for a rival's Hour of Legends banner, to tear it down.</summary>
    private void TearDown(Simulation sim, PowerSystem.Call c, Action<Command> issue)
    {
        var u = sim.Units;
        var near = new List<(long D, int Id)>();
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != Player || u.Hp[i] <= 0 || u.Aboard[i] != 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role is UnitRole.Worker or UnitRole.Hauler || def.IsBoat || def.Machine) continue;
            long dx = u.X[i].FloorToInt() - c.X, dz = u.Z[i].FloorToInt() - c.Z, d = dx * dx + dz * dz;
            if (d <= (long)BannerCall * BannerCall) near.Add((d, u.Id[i]));
        }
        if (near.Count == 0) return;
        near.Sort();
        var ids = new List<int>();
        for (int k = 0; k < near.Count && k < BannerParty; k++) ids.Add(near[k].Id);
        issue(new AttackMoveCommand(Player, ids.ToArray(), c.X, c.Z));
        Note(sim, $"sends {ids.Count} to tear down the banner at {c.X},{c.Z}");
    }
}
