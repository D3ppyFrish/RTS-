using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Oozes (Units/CombatSystem.Oozes.cs), from Easy up: an ooze that has swallowed one of its units within OozeRescue columns
// of one of its soldiers at home is gone at by its shooters and casters there (blades only split it), and by its blades
// within OozeBlades columns: cutting it open lets the swallowed out alive. Battle sense does the rest (shots go for oozes,
// blades for the small ones), and the pool that raided it is hunted first as any raiding camp is (AiPlayer.Raided.cs).
public sealed partial class AiPlayer
{
    /// <summary>How far (columns) its shooters and casters at home go to an ooze holding one of its units.</summary>
    public const int OozeRescue = 30;
    /// <summary>How far (columns) its blades at home go to one.</summary>
    public const int OozeBlades = 10;

    /// <summary>Times it sent soldiers to cut one of its own out of an ooze.</summary>
    public int OozeRescues { get; private set; }

    private int _oozeRescued;

    private void OozeStep(Simulation sim, List<int> home, Action<Command> issue)
    {
        var c = sim.Combat;
        if (c.Swallowed.Count == 0) return;
        var u = sim.Units;
        foreach (int s in c.Swallowed)
        {
            int t = u.IndexOf(s);
            if (t < 0 || u.Owner[t] != Player || u.IndexOf(u.Engulfed[t]) is not (>= 0 and var o)) continue;
            int oid = u.Id[o], ox = u.X[o].FloorToInt(), oz = u.Z[o].FloorToInt();
            var sent = new List<int>();
            foreach (int id in home)
            {
                int j = u.IndexOf(id);
                if (j < 0 || u.Target[j] == oid || u.Aboard[j] != 0) continue;
                var def = sim.Content.Units[u.Def[j]];
                if (!def.CanAttack || def.IsBoat) continue;
                int reach = def.IsRanged || CombatSystem.Sears(def) ? OozeRescue : OozeBlades;
                if (Dist2(u.X[j].FloorToInt(), u.Z[j].FloorToInt(), ox, oz) > (long)reach * reach) continue;
                sent.Add(id);
            }
            if (sent.Count == 0) continue;
            home.RemoveAll(sent.Contains);
            if (_oozeRescued != s)
            {
                _oozeRescued = s;
                OozeRescues++;
                Note(sim, "its soldiers go to cut one of its own out of an ooze");
            }
            issue(new AttackCommand(Player, sent.ToArray(), oid));
        }
    }
}
