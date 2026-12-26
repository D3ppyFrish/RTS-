using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

/// <summary>
/// The kraken (see <c>MonsterSystem.Kraken.cs</c>), from Easy up. Its boats on their own (sea watch, fishing, shipping)
/// already sail out of its rising ring and its warships on watch go after it once it holds a boat of theirs (see
/// <c>BoatSystem</c>); on top of that, each time it thinks:
/// <list type="bullet">
/// <item><b>Out of the ring</b>: its other boats (ferries, transports, bombard ships off on a wave) caught in the ring the
/// kraken is rising in are sailed out of it.</item>
/// <item><b>To the rescue</b>: with a boat of its side's held in the kraken's arms, its warships not on watch within
/// <see cref="KrakenRescue"/> columns, and its archers, casters and siege engines at home within their reach of it plus
/// <see cref="KrakenShore"/>, are sent at it: up at the surface it takes more from every hit, and enough of them make it
/// let go.</item>
/// </list>
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>Columns from a kraken holding one of its boats within which its warships come to the rescue.</summary>
    public const int KrakenRescue = 40;
    /// <summary>Columns past their reach that its shooters on the shore walk to shoot at a kraken holding one of its boats.</summary>
    public const int KrakenShore = 4;

    /// <summary>Times it sent boats and shooters at a kraken holding one of its boats, and boats it sailed out of a kraken's ring.</summary>
    public int KrakenRescues { get; private set; }
    public int KrakenEscapes { get; private set; }

    private int _krakenGrip;

    private void KrakenStep(Simulation sim, List<int> home, Action<Command> issue)
    {
        var krakens = sim.Monsters.Krakens;
        if (krakens.Count == 0) return;
        var u = sim.Units;
        foreach (var k in krakens)
        {
            if (k.Done) continue;
            int i = u.IndexOf(k.Unit);
            if (i < 0) continue;
            var def = sim.Content.Units[u.Def[i]].Lair!.Kraken!;
            if (k.State == KrakenState.Rising) Escape(sim, k, def, issue);
            if (k.State == KrakenState.Gripping && u.IndexOf(k.Gripped) is var held && held >= 0 && !sim.Truces.Hostile(Player, u.Owner[held]))
                Rescue(sim, k, i, home, issue);
        }
    }

    // Its boats nobody else steers, caught in the ring, sail out of it.
    private void Escape(Simulation sim, Kraken k, KrakenDef def, Action<Command> issue)
    {
        var u = sim.Units;
        Fix64 r = Fix64.FromInt(def.Radius + 1);
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != Player || u.Hp[j] <= 0 || !sim.Content.Units[u.Def[j]].IsBoat) continue;
            if (sim.Boats.DutyOf(j) != SeaDuty.None || u.Job[j] is UnitJob.Fish or UnitJob.Ship) continue; // these see to themselves
            Fix64 dx = u.X[j] - k.RiseX, dz = u.Z[j] - k.RiseZ;
            if (Fix64.Abs(dx) > r || Fix64.Abs(dz) > r || dx * dx + dz * dz > r * r) continue;
            if (!sim.Boats.WayOut(k, def, j, out int x, out int z)) continue;
            if (u.Order[j] == UnitOrder.Move && u.OrderX[j] == x && u.OrderZ[j] == z) continue;
            issue(new MoveCommand(Player, new[] { u.Id[j] }, x, z));
            KrakenEscapes++;
        }
    }

    // A boat of its side's is in the kraken's arms: everything that can hit it goes at it.
    private void Rescue(Simulation sim, Kraken k, int i, List<int> home, Action<Command> issue)
    {
        var u = sim.Units;
        int kid = u.Id[i];
        var sent = new List<int>();
        long rescue2 = (long)KrakenRescue * KrakenRescue;
        int kx = u.X[i].FloorToInt(), kz = u.Z[i].FloorToInt();
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Owner[j] != Player || u.Hp[j] <= 0 || u.Target[j] == kid || u.Aboard[j] != 0) continue;
            var def = sim.Content.Units[u.Def[j]];
            if (!def.CanAttack) continue;
            long d2 = Dist2(u.X[j].FloorToInt(), u.Z[j].FloorToInt(), kx, kz);
            if (def.IsBoat)
            {
                if (sim.Boats.DutyOf(j) != SeaDuty.None || d2 > rescue2) continue; // on watch it already goes
                sent.Add(u.Id[j]);
            }
            else if ((def.IsRanged || def.Role == UnitRole.Siege) && home.Contains(u.Id[j]))
            {
                int reach = def.Range.FloorToInt() + KrakenShore;
                if (d2 > (long)reach * reach) continue;
                sent.Add(u.Id[j]);
            }
        }
        if (sent.Count == 0) return;
        home.RemoveAll(sent.Contains);
        if (_krakenGrip != k.Gripped)
        {
            _krakenGrip = k.Gripped;
            KrakenRescues++;
            Note(sim, "its ships and shooters go to the rescue of a ship in the kraken's arms");
        }
        issue(new AttackCommand(Player, sent.ToArray(), kid));
    }
}
