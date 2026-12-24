using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

/// <summary>
/// The dragon (see <c>MonsterSystem.Dragon.cs</c>), from Easy up. Up in the air only shots reach it, so:
/// <list type="bullet">
/// <item><b>Defence</b>: with a wild dragon within <see cref="DragonWatch"/> columns of its town hall, every ranged soldier
/// at home is sent at it (its shots are what bring it down), and the blades go at it only while it is grounded; until then
/// they stay where they are, out from under its breath. Those it sends are taken out of the soldiers at home.</item>
/// <item><b>Hunting it</b>: a hunting party (<see cref="HuntStep"/>) goes for a dragon's lair only when what it can spare
/// has at least <see cref="DragonShooters"/> ranged soldiers whose hit points together times their damage a second together
/// is twice the dragon's worth (not the usual odds: many shooters at once outlast it), and then it sends all it can spare,
/// the ranged first.</item>
/// </list>
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>Columns from its town hall within which a dragon is fought by the whole home guard.</summary>
    public const int DragonWatch = 48;
    /// <summary>The fewest ranged soldiers a hunting party takes to a dragon's lair.</summary>
    public const int DragonShooters = 16;

    /// <summary>Times it sent its home guard at a dragon.</summary>
    public int DragonDefences { get; private set; }

    private int _dragonFought;

    /// <summary>The home guard fights a dragon over its town: see the class notes.</summary>
    private void DragonStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        var (hx, hz) = Middle(hall);
        int dragon = -1;
        long best = (long)DragonWatch * DragonWatch + 1;
        foreach (var lair in sim.Monsters.Lairs)
        {
            if (lair.Cleared || lair.Monster.Dragon == null) continue;
            foreach (int id in lair.Pack)
            {
                int i = u.IndexOf(id);
                if (i < 0 || u.Hp[i] <= 0 || u.Owner[i] != Simulation.WildPlayer) continue;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz);
                if (d < best && (!Smart || sim.Vision.SeesUnit(Player, i))) (best, dragon) = (d, i);
            }
        }
        if (dragon < 0)
        {
            _dragonFought = 0;
            return;
        }
        int did = u.Id[dragon];
        if (_dragonFought != did)
        {
            _dragonFought = did;
            DragonDefences++;
            Note(sim, $"its home guard turns on the dragon over its town");
        }
        bool grounded = sim.Combat.Grounded(dragon);
        var shooters = new List<int>();
        var blades = new List<int>();
        foreach (int id in home)
        {
            int i = u.IndexOf(id);
            if (i < 0) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.IsRanged || def.Role == UnitRole.Siege) shooters.Add(id);
            else if (grounded) blades.Add(id);
        }
        home.RemoveAll(shooters.Contains);
        home.RemoveAll(blades.Contains);
        shooters.AddRange(blades);
        shooters.RemoveAll(id => u.Target[u.IndexOf(id)] == did);
        if (shooters.Count > 0) issue(new AttackCommand(Player, shooters.ToArray(), did));
    }

    /// <summary>
    /// True if the lair is a dragon's and <paramref name="party"/> could not bring it down (see the class notes): fewer than
    /// <paramref name="least"/> shooters, or their weight together under <paramref name="odds"/> times the dragon's. A party
    /// out at it breaks off once it is under the dragon's weight, or down to half the shooters it needs to set out.
    /// </summary>
    private static bool TooFewShooters(Simulation sim, List<int> party, Lair lair, int odds = 2, int least = DragonShooters)
    {
        if (lair.Monster.Dragon == null) return false;
        var u = sim.Units;
        var shooters = new List<int>();
        foreach (int id in party)
        {
            int i = u.IndexOf(id);
            if (i >= 0 && sim.Content.Units[u.Def[i]] is var def && (def.IsRanged || def.Role == UnitRole.Siege)) shooters.Add(id);
        }
        if (shooters.Count < least) return true;
        // Many shooting at once: their hit points together times their damage a second together, against twice the dragon.
        long hp = 0, dps = 0;
        foreach (int id in shooters)
        {
            int i = u.IndexOf(id);
            var def = sim.Content.Units[u.Def[i]];
            hp += u.Hp[i];
            dps += (long)def.Damage * Tps / Math.Max(1, def.AttackTicks);
        }
        return hp * dps < PackWorth(sim, lair) * odds;
    }

    /// <summary>Sorts the soldiers ranged first (then as they were): a dragon's hunting party is led by its shooters.</summary>
    private static void RangedFirst(Simulation sim, List<int> ids)
    {
        var u = sim.Units;
        var ranged = new List<int>();
        var rest = new List<int>();
        foreach (int id in ids)
        {
            var def = sim.Content.Units[u.Def[u.IndexOf(id)]];
            (def.IsRanged || def.Role == UnitRole.Siege ? ranged : rest).Add(id);
        }
        ids.Clear();
        ids.AddRange(ranged);
        ids.AddRange(rest);
    }
}
