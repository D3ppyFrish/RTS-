using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Prisoners (Units/PrisonerSystem.cs), every level. Its own prisoners: it wins them over while it has room in its houses;
// otherwise it asks a ransom of a side that can pay and is too weak for the soldier to matter, and else puts them to work. Its soldiers held by a rival: from Normal up it buys back a veteran (or any soldier, while its stores are
// full enough to pay twice over), unless that rival is down to half its soldiers or fewer (the ransom would keep it in the war).
public sealed partial class AiPlayer
{
    private readonly List<int> _prisonerIds = new();

    /// <summary>Chooses for its prisoners and buys its own soldiers back (see the top of this file).</summary>
    private void Prisoners(Simulation sim, Action<Command> issue)
    {
        var all = sim.Prisoners.All;
        if (all.Count == 0) return;
        var u = sim.Units;
        foreach (var choice in new[] { PrisonerChoice.Ransom, PrisonerChoice.WinOver, PrisonerChoice.Work })
        {
            _prisonerIds.Clear();
            foreach (var p in all)
            {
                int i = u.IndexOf(p.Id);
                if (i < 0 || p.Stage == PrisonerStage.Yielding) continue;
                if (p.Captor == Player && p.Choice == null && p.Stage is PrisonerStage.Marching or PrisonerStage.Held && ChoiceFor(sim, p, i) == choice)
                    _prisonerIds.Add(p.Id);
                else if (choice == PrisonerChoice.Ransom && p.From == Player && Smart && BuyBack(sim, p, i))
                    _prisonerIds.Add(p.Id);
            }
            if (_prisonerIds.Count > 0) issue(new PrisonerCommand(Player, _prisonerIds.ToArray(), choice));
        }
    }

    /// <summary>
    /// What it does with prisoner p (unit index i) of its own: wins it over while it has room in its houses, as that swings
    /// the war its way; else asks a ransom only of a side too weak for one soldier more to matter (half its soldiers or
    /// fewer), so ransoms do not keep a war going; else puts it to work.
    /// </summary>
    private PrisonerChoice ChoiceFor(Simulation sim, Prisoner p, int i)
    {
        if (sim.Economy.Population(Player) < sim.Economy.Housing(Player)) return PrisonerChoice.WinOver;
        if (sim.Prisoners.CanRansom(p) && Soldiers(sim, p.From).Count * 2 <= Soldiers(sim).Count) return PrisonerChoice.Ransom;
        return PrisonerChoice.Work;
    }

    /// <summary>
    /// True if it buys back its soldier held prisoner (unit index i): a veteran, or any while it can pay twice over; but
    /// never from a captor down to half its soldiers or fewer. Paying a beaten rival kept it in the war: in the seeded
    /// AI matches the long ones were those where Hard bought soldiers back from the side it was beating, and the
    /// ransoms paid for that side's next soldiers. Its army frees them instead when it takes the town.
    /// </summary>
    private bool BuyBack(Simulation sim, Prisoner p, int i)
    {
        if (Soldiers(sim, p.Captor).Count * 2 <= Soldiers(sim).Count) return false;
        var price = sim.Prisoners.Ransom(i);
        if (!sim.Economy.CanAfford(Player, price)) return false;
        if (sim.Combat.RankOf(i) > 0) return true;
        var twice = new Economy.GoodAmount[price.Length];
        for (int k = 0; k < price.Length; k++) twice[k] = new Economy.GoodAmount(price[k].Good, price[k].Amount * 2);
        return sim.Economy.CanAfford(Player, twice);
    }
}
