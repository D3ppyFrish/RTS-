using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Prisoners (Units/PrisonerSystem.cs), every level. Its own prisoners: it asks a ransom of a side that can pay; one that
// cannot, it wins over if the prisoner is worth more than a spearman's cost and it has room in its houses, and otherwise
// puts to work. Its soldiers held by a rival: from Normal up it buys back a veteran (or any soldier, while its stores are
// full enough to pay twice over).
public sealed partial class AiPlayer
{
    /// <summary>A prisoner whose training cost (all goods) is at least this is won over rather than put to work.</summary>
    public const int WinOverWorth = 80;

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
                else if (choice == PrisonerChoice.Ransom && p.From == Player && Smart && BuyBack(sim, i))
                    _prisonerIds.Add(p.Id);
            }
            if (_prisonerIds.Count > 0) issue(new PrisonerCommand(Player, _prisonerIds.ToArray(), choice));
        }
    }

    /// <summary>What it does with prisoner p (unit index i) of its own.</summary>
    private PrisonerChoice ChoiceFor(Simulation sim, Prisoner p, int i)
    {
        if (sim.Prisoners.CanRansom(p)) return PrisonerChoice.Ransom;
        int worth = 0;
        foreach (var g in sim.Content.Units[sim.Units.Def[i]].Cost) worth += g.Amount;
        bool room = sim.Economy.Population(Player) < sim.Economy.Housing(Player);
        return worth >= WinOverWorth && room ? PrisonerChoice.WinOver : PrisonerChoice.Work;
    }

    /// <summary>True if it buys back its soldier held prisoner (unit index i): a veteran, or any while it can pay twice over.</summary>
    private bool BuyBack(Simulation sim, int i)
    {
        var price = sim.Prisoners.Ransom(i);
        if (!sim.Economy.CanAfford(Player, price)) return false;
        if (sim.Combat.RankOf(i) > 0) return true;
        var twice = new Economy.GoodAmount[price.Length];
        for (int k = 0; k < price.Length; k++) twice[k] = new Economy.GoodAmount(price[k].Good, price[k].Amount * 2);
        return sim.Economy.CanAfford(Player, twice);
    }
}
