namespace Rts.Sim.Units;

/// <summary>
/// A ready-made fighting style for an army (see "Fighting styles" under Armies in docs/rules.md): one click that sets its
/// battle plan, how it marches and holds, when it falls back, and which of its own judgments it uses (reading the battle,
/// adapting to the enemy, learning, swapping out the wounded, the siege plan, holding a reserve). What it trains and where it goes are left alone.
/// </summary>
public enum ArmyStyle : byte
{
    /// <summary>Its settings match no style: the player put together a mix of their own.</summary>
    Own = 0,
    /// <summary>Every judgment on and no plan: the army reads the battle and adapts on its own (a new army's settings).</summary>
    Smart,
    /// <summary>The Cautious plan, holding its ground, falling back at half strength, every judgment on.</summary>
    Cautious,
    /// <summary>The Aggressive plan, chasing, never falling back, each soldier walking at its own pace and fighting where it stands.</summary>
    Aggressive,
    /// <summary>The Hold the line plan, holding its ground in its line, never falling back, swapping out the wounded.</summary>
    HoldTheLine,
    /// <summary>No plan and no judgments of its own: it marches and fights as it is told, and nothing more.</summary>
    Manual,
}

/// <summary>Everything a fighting style sets on an army.</summary>
public readonly record struct StyleSettings(BattlePlan Plan, bool Formation, UnitStance Stance, int FallBack,
    bool ReadsBattle, bool Adapts, bool Learns, bool Rotates, bool Siege, bool Reserve);

public sealed partial class ArmySystem
{
    /// <summary>The styles a player can pick, in the order the army panel shows them.</summary>
    public static readonly ArmyStyle[] Styles =
        { ArmyStyle.Smart, ArmyStyle.Cautious, ArmyStyle.Aggressive, ArmyStyle.HoldTheLine, ArmyStyle.Manual };

    /// <summary>What a style sets. All first guesses; <see cref="ArmyStyle.Smart"/> is exactly a new army's settings.</summary>
    public static StyleSettings StyleOf(ArmyStyle style) => style switch
    {
        ArmyStyle.Cautious => new(BattlePlan.Cautious, true, UnitStance.Hold, 50, true, true, true, true, true, true),
        // Aggressive throws everything in at once: no reserve held back.
        ArmyStyle.Aggressive => new(BattlePlan.Aggressive, false, UnitStance.Aggressive, 0, true, true, true, false, true, false),
        ArmyStyle.HoldTheLine => new(BattlePlan.HoldTheLine, true, UnitStance.Hold, 0, true, true, true, true, true, true),
        ArmyStyle.Manual => new(BattlePlan.None, true, UnitStance.Aggressive, 0, false, false, false, false, false, false),
        _ => new(BattlePlan.None, true, UnitStance.Aggressive, 0, true, true, true, true, true, ReserveByDefault),
    };

    /// <summary>The style the army's settings match, or <see cref="ArmyStyle.Own"/> if none (a plan whose rules were changed is its own).</summary>
    public static ArmyStyle StyleOf(Army a)
    {
        var now = new StyleSettings(a.Plan, a.Formation, a.Stance, a.FallBack, a.ReadsBattle, a.Adapts, a.Learns, a.Rotates, a.Siege, a.HoldsReserve);
        foreach (var s in Styles)
            if (StyleOf(s) == now && (a.Plan == BattlePlan.None || SameRules(a, a.Plan))) return s;
        return ArmyStyle.Own;
    }

    /// <summary>
    /// Gives the player's army a fighting style: each setting it names, changed through the same steps as its own button (so
    /// turning a judgment off ends what it was doing, and a new plan starts from its first rule). Own changes nothing.
    /// </summary>
    internal void Apply(ArmyStyleCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || c.Style == ArmyStyle.Own || !System.Enum.IsDefined(c.Style)) return;
        var s = StyleOf(c.Style);
        int p = c.PlayerId, id = a.Id;
        Apply(new ArmySetupCommand(p, id, s.Formation, s.Stance, s.FallBack));
        if (a.Plan != s.Plan || s.Plan != BattlePlan.None && !SameRules(a, s.Plan))
            Apply(new ArmyPlanCommand(p, id, s.Plan, System.Array.Empty<BattleRule>()));
        if (a.ReadsBattle != s.ReadsBattle) Apply(new ArmySenseCommand(p, id, s.ReadsBattle));
        if (a.Adapts != s.Adapts) Apply(new ArmyTacticsCommand(p, id, s.Adapts));
        if (a.Learns != s.Learns) Apply(new ArmyLearnCommand(p, id, s.Learns));
        if (a.Rotates != s.Rotates) Apply(new ArmyRotateCommand(p, id, s.Rotates));
        if (a.Siege != s.Siege) Apply(new ArmySiegeCommand(p, id, s.Siege));
        if (a.HoldsReserve != s.Reserve) Apply(new ArmyReserveCommand(p, id, s.Reserve));
    }

    private static bool SameRules(Army a, BattlePlan plan)
    {
        var preset = Preset(plan);
        if (preset.Count != a.Rules.Count) return false;
        for (int k = 0; k < preset.Count; k++)
            if (preset[k] != a.Rules[k]) return false;
        return true;
    }
}
