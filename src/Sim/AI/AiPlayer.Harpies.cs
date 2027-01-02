using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Harpies carrying its soldiers off (Units/CombatSystem.Talons.cs), from Easy up: a flyer with one of its units in its talons
// is shot at by its shooters at home within HarpyRescue columns, and by any of its shooters out in the field within
// HarpyNear of it (a wave's archers turn on it for a moment); shot enough it lets go. Battle sense does the rest (shooters
// weigh a carrier first), and armies close ranks (Units/ArmySystem.Talons.cs).
public sealed partial class AiPlayer
{
    /// <summary>How far (columns) its shooters at home go after a flyer carrying one of its units off.</summary>
    public const int HarpyRescue = 30;
    /// <summary>How far (columns) any of its shooters turns on one.</summary>
    public const int HarpyNear = 14;

    /// <summary>Times it turned its shooters on a flyer carrying one of its own off.</summary>
    public int HarpyRescues { get; private set; }

    private int _harpyRescued;

    private void HarpyStep(Simulation sim, List<int> home, Action<Command> issue)
    {
        var c = sim.Combat;
        if (c.Taloned.Count == 0) return;
        var u = sim.Units;
        foreach (int s in c.Taloned)
        {
            int t = u.IndexOf(s);
            if (t < 0 || u.Owner[t] != Player || c.CarrierOf(t) is not (>= 0 and var o)) continue;
            int oid = u.Id[o], ox = u.X[o].FloorToInt(), oz = u.Z[o].FloorToInt();
            var sent = new List<int>();
            for (int j = 0; j < u.Count; j++)
            {
                if (u.Owner[j] != Player || u.Target[j] == oid || u.Aboard[j] != 0 || c.InTalons(j)) continue;
                var def = sim.Content.Units[u.Def[j]];
                if (!def.IsRanged || !def.CanAttack || def.IsBoat) continue;
                int reach = home.Contains(u.Id[j]) ? HarpyRescue : HarpyNear;
                if (Dist2(u.X[j].FloorToInt(), u.Z[j].FloorToInt(), ox, oz) > (long)reach * reach) continue;
                sent.Add(u.Id[j]);
            }
            if (sent.Count == 0) continue;
            home.RemoveAll(sent.Contains);
            if (_harpyRescued != s)
            {
                _harpyRescued = s;
                HarpyRescues++;
                Note(sim, "its archers shoot at a harpy carrying one of its soldiers off");
            }
            issue(new AttackCommand(Player, sent.ToArray(), oid));
        }
    }
}
