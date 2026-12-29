using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.Automation;

/// <summary>
/// A tech recommended to a player (issue #329): <see cref="Tech"/> to research now, and why. <see cref="Focus"/>
/// is the focus of the governor the recommendation follows (<see cref="GovernorFocus.None"/> if none);
/// <see cref="Building"/> or <see cref="Unit"/> is what the tech leads to: farms, smelters, or a soldier the
/// barracks trains. The tech may be one on the way to what that needs.
/// </summary>
public readonly record struct TechAdvice(TechDef Tech, GovernorFocus Focus, BuildingDef? Building, UnitDef? Unit);

/// <summary>
/// Research recommendations (issue #329): research is the player's decision, so no governor researches by
/// itself. Instead, every <see cref="AdviceTicks"/>, a player with a town hall and nothing being researched
/// hears of the tech worth getting next (see <see cref="Recommend"/>) through a
/// <see cref="GameEventKind.ResearchRecommended"/> alert, at most once per tech every
/// <see cref="AdviceRepeatTicks"/>. Only events come of it: nothing in the match changes. Unless the player lets their
/// governors research (<see cref="GovernorResearchCommand"/>, on in an automated start; issue #702): then a tech that
/// follows a governor's focus is researched once the player can pay for it, keeping their reserves, instead.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Ticks between looks at what each player should research.</summary>
    public const int AdviceTicks = 5 * Tps;
    /// <summary>Ticks before the same tech is recommended to the same player again.</summary>
    public const int AdviceRepeatTicks = 3 * 60 * Tps;

    // When each tech was last recommended to each player: key player * 65536 + tech index.
    private readonly SortedDictionary<long, long> _advised = new();

    /// <summary>
    /// The tech the player should research next, or null: none while they research one, have one queued (issue #431)
    /// or have no town hall.
    /// With a governor (in their main town hall, else their first governed hall) it follows the governor's
    /// focus: what farms need, then for Growth what smelters need, for Army what the barracks' soldiers need,
    /// for Defence what its ranged soldiers need. Without one: what farms need, then what the soldiers of the
    /// barracks the player has built need. A tech that needs another first gives that one; techs another
    /// faction's, not yet discovered or already researched are passed over. The cost is not checked: the
    /// player may save up for it.
    /// </summary>
    public TechAdvice? Recommend(int p)
    {
        if (Economy.Researching(p) != null || Economy.ResearchQueue(p).Count > 0 || Economy.TownHall(p) == null) return null;
        var focus = GovernedFocus(p);
        foreach (var (want, building, unit) in focus != GovernorFocus.None ? TechWants(p, focus) : PlayerWants(p))
        {
            var tech = FirstMissing(p, want);
            if (tech == null || Economy.CanResearch(p, tech, checkCost: false) != ResearchResult.Ok) continue;
            return new TechAdvice(tech, focus, building, unit);
        }
        return null;
    }

    /// <summary>The focus of the governor in the player's main town hall, else of their first governed hall; None if none.</summary>
    private GovernorFocus GovernedFocus(int p)
    {
        if (Economy.TownHall(p) is { Governor: not GovernorFocus.None } main) return main.Governor;
        Building? first = null;
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Active && b.Def.Kind == BuildingKind.TownHall && b.Governor != GovernorFocus.None
                && (first == null || b.Id < first.Id)) first = b;
        return first?.Governor ?? GovernorFocus.None;
    }

    /// <summary>With no governor: what farms need, then what the soldiers at each kind of barracks the player has built need.</summary>
    private IEnumerable<(TechDef Tech, BuildingDef? Building, UnitDef? Unit)> PlayerWants(int p)
    {
        var farm = Wants(p, BuildingKind.Farm);
        if (farm != null)
            foreach (var t in farm.Requires) yield return (t, farm, null);
        var seen = new List<BuildingDef>();
        foreach (var b in Buildings.All)
        {
            if (b.Owner != p || !b.Active || b.Def.Kind != BuildingKind.Barracks || seen.Contains(b.Def)) continue;
            seen.Add(b.Def);
            foreach (var d in FightersAt(p, b.Def))
                foreach (var t in d.Requires) yield return (t, null, d);
        }
    }

    /// <summary>True if the player's governors research what their focus needs themselves (see <see cref="GovernorResearchCommand"/>).</summary>
    public bool GovernorResearches(int p) => Economy.HasPlayer(p) && Economy.Player(p).GovernorResearch;

    /// <summary>Techs governors have researched by themselves so far. Bookkeeping: it decides nothing.</summary>
    public int GovernorResearched { get; private set; }

    internal void Apply(GovernorResearchCommand c)
    {
        if (Economy.HasPlayer(c.PlayerId)) Economy.Player(c.PlayerId).GovernorResearch = c.On;
    }

    /// <summary>Recommends research to each player whose turn it is, unless that tech was recommended to them lately.</summary>
    private void StepAdvice()
    {
        long tick = _sim.Tick;
        for (int p = 0; p < Economy.PlayerCount; p++)
        {
            if ((tick + p * 13) % AdviceTicks != 0) continue;
            if (Recommend(p) is not { } advice) continue;
            // A player who lets their governors research gets the tech, once they can pay for it, instead of the alert.
            if (advice.Focus != GovernorFocus.None && GovernorResearches(p))
            {
                if (Economy.CanResearch(p, advice.Tech) == ResearchResult.Ok && Economy.CanAffordKeeping(p, advice.Tech.Cost))
                {
                    Issue(new ResearchCommand(p, advice.Tech.Id));
                    GovernorResearched++;
                }
                continue;
            }
            long key = p * 65536L + advice.Tech.Index;
            if (_advised.TryGetValue(key, out long last) && tick - last < AdviceRepeatTicks) continue;
            _advised[key] = tick;
            _sim.Events.ResearchRecommended(p, advice);
        }
    }
}
