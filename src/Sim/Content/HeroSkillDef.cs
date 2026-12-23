using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a hero skill does (see <see cref="HeroSystem"/>); each kind takes its own numbers.</summary>
public enum HeroSkillKind : byte
{
    /// <summary>Each blow or shot that lands on a unit also strikes up to <see cref="HeroSkillDef.Count"/> other enemies within <see cref="HeroSkillDef.Radius"/> of it, at <see cref="HeroSkillDef.Percent"/> of the damage.</summary>
    Strikes,
    /// <summary>A blow that leaves an enemy unit at or under <see cref="HeroSkillDef.Percent"/> of its hit points kills it outright (never a hero).</summary>
    Finisher,
    /// <summary>The hero gets back <see cref="HeroSkillDef.Percent"/> of the damage its blows deal to units.</summary>
    Lifesteal,
    /// <summary>Brought under <see cref="HeroSkillDef.Below"/> percent of its hit points, the hero gets <see cref="HeroSkillDef.Percent"/> percent back and full morale, once every <see cref="HeroSkillDef.Ticks"/>.</summary>
    SecondWind,
    /// <summary>Each enemy unit the hero kills gives its side's units within <see cref="HeroSkillDef.Radius"/> <see cref="HeroSkillDef.Amount"/> morale, and takes <see cref="HeroSkillDef.Amount"/> from the enemies there.</summary>
    Warcry,
    /// <summary>Each blow of the hero's that lands takes <see cref="HeroSkillDef.Amount"/> morale from the unit struck, as a giant hornet's sting does.</summary>
    Dread,
    /// <summary>The hero's own rally reaches <see cref="HeroSkillDef.Radius"/> blocks further, and what it gives (steady, inspire, volley, spur, undermine, quicken, hasten) is <see cref="HeroSkillDef.Percent"/> percent stronger.</summary>
    Aura,
}

/// <summary>
/// A skill a hero (<see cref="UnitDef.Hero"/>) can learn on reaching a hero level (see <see cref="HeroSystem"/>): at each
/// level its type offers two or three, and the player (or automation) picks one, for good. Defined in
/// <c>data/heroskills.json</c>.
/// </summary>
public sealed class HeroSkillDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>The hero type that can learn it.</summary>
    public required UnitDef Hero { get; init; }
    /// <summary>The hero level it is offered at: 2 to <see cref="HeroSystem.MaxLevel"/>.</summary>
    public int Level { get; init; }
    public HeroSkillKind Kind { get; init; }
    /// <summary>Strikes: the most other enemies struck.</summary>
    public int Count { get; init; }
    /// <summary>Strikes, warcry: the reach in blocks; aura: blocks added to the rally's reach.</summary>
    public int Radius { get; init; }
    /// <summary>Strikes: percent of the damage; finisher: percent of hit points; lifesteal, second wind: percent back; aura: percent stronger.</summary>
    public int Percent { get; init; }
    /// <summary>Second wind: percent of hit points it comes under.</summary>
    public int Below { get; init; }
    /// <summary>Second wind: ticks before it can come again.</summary>
    public int Ticks { get; init; }
    /// <summary>Warcry, dread: morale.</summary>
    public int Amount { get; init; }
    /// <summary>Position in <see cref="ContentDb.HeroSkills"/>.</summary>
    public int Index { get; internal set; }

    /// <summary>What automation weighs it as: fighting harder, staying alive, or leading.</summary>
    public HeroSkillBent Bent => Kind switch
    {
        HeroSkillKind.Lifesteal or HeroSkillKind.SecondWind => HeroSkillBent.Survival,
        HeroSkillKind.Aura or HeroSkillKind.Warcry => HeroSkillBent.Leadership,
        _ => HeroSkillBent.Offence,
    };
}

/// <summary>What a skill is for, for automation's pick (see <see cref="HeroSystem.AutoPick"/>).</summary>
public enum HeroSkillBent : byte { Offence, Survival, Leadership }
