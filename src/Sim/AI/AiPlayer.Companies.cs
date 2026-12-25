using System;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Mercenary companies (see Units/MercenarySystem.cs), from Normal up. Every CompanyTicks it looks at the companies whose
// camps it has seen. One of its own whose contract runs out within RenewSeconds it pays on while it is threatened (a rival
// soldier it sees within ThreatReach of its town hall) or has the fee twice over in hand. With fewer than it wants under
// contract (one; two at Hard), it hires the cheapest company it can: when threatened as soon as it has the price, and
// otherwise once it has the price and RichGold more besides. Hard also buys a rival's company away when that company is
// within ThreatReach of its hall, so the swords at its door change sides. The company then fights as the army it forms
// (set to defend its towns) unless a wave takes its soldiers along. First guesses for playtesting.
public sealed partial class AiPlayer
{
    private const int CompanyTicks = 5 * Simulation.TicksPerSecond;
    private const int RenewSeconds = 30;
    private const int ThreatReach = 48;
    private const int RichGold = 150;

    /// <summary>Times it hired a mercenary company (renewals and buy-outs among them).</summary>
    public int CompaniesHired { get; private set; }

    private void Companies(Simulation sim, Building hall, Action<Command> issue)
    {
        if (!Skilled || sim.Mercs.Companies.Count == 0 || (sim.Tick + Player * 13) % CompanyTicks != 0) return;
        var mercs = sim.Mercs;
        var (hx, hz) = Middle(hall);
        bool threatened = NearestEnemy(sim, hx, hz, ThreatReach, soldiersOnly: true) >= 0;
        int gold = sim.Economy.Stockpile(Player)[(int)Good.Gold];
        int mine = 0;
        foreach (var co in mercs.Companies)
        {
            if (co.State != CompanyState.Hired || co.Holder != Player) continue;
            mine++;
            int fee = mercs.PriceFor(Player, co);
            if (fee <= 0 || mercs.SecondsLeft(co) > RenewSeconds || gold < fee || !(threatened || gold >= 2 * fee)) continue;
            issue(new HireCompanyCommand(Player, co.Index));
            CompaniesHired++;
            Note(sim, $"pays {co.Def.Name} on for {fee} gold");
            return;
        }
        if (mine >= (Hard ? 2 : 1)) return;
        MercCompany? best = null;
        int bestPrice = int.MaxValue;
        foreach (var co in mercs.Companies)
        {
            if (co.Holder == Player && co.State == CompanyState.Hired) continue;
            int price = mercs.PriceFor(Player, co);
            if (price <= 0 || price > gold) continue;
            bool rivals = co.State == CompanyState.Hired;
            if (rivals && !(Hard && Near(sim, co, hx, hz))) continue; // only Hard buys a rival's company away, at its door
            if (!rivals && !threatened && gold < price + RichGold) continue;
            if (price < bestPrice || price == bestPrice && co.Index < (best?.Index ?? int.MaxValue)) (best, bestPrice) = (co, price);
        }
        if (best == null) return;
        issue(new HireCompanyCommand(Player, best.Index));
        CompaniesHired++;
        Note(sim, best.State == CompanyState.Hired ? $"buys {best.Def.Name} away from a rival for {bestPrice} gold" : $"hires {best.Def.Name} for {bestPrice} gold");
    }

    // True if any of the company's units out in the field stands within ThreatReach of its hall at (hx, hz).
    private static bool Near(Simulation sim, MercCompany co, int hx, int hz)
    {
        var u = sim.Units;
        foreach (int id in co.Out)
            if (u.IndexOf(id) is >= 0 and var i && Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz) <= (long)ThreatReach * ThreatReach) return true;
        return false;
    }
}
