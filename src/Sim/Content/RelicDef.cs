namespace Rts.Sim.Content;

/// <summary>
/// A relic: a one-of-a-kind thing a unit takes up as the prize for beating a monster (a lair's prize, see
/// <see cref="DenUse.Relic"/> and <see cref="Units.MonsterSystem"/>). Its bearer keeps it, through evolving too,
/// and it is gone with the bearer. A unit bears one, a hero up to <see cref="Simulation.HeroRelicSlots"/>. A hero relic
/// (<see cref="Hero"/>) goes only to a hero, and may have a <see cref="Power"/> that changes how its bearer fights.
/// Defined in <c>data/relics.json</c>.
/// </summary>
public sealed class RelicDef
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    /// <summary>The pixel icon's name (see the game's UiIcons).</summary>
    public string Icon { get; init; } = "";
    /// <summary>Hit points added to the bearer's most.</summary>
    public int Hp { get; init; }
    /// <summary>Damage added to each of the bearer's hits.</summary>
    public int Damage { get; init; }
    /// <summary>Armour added on every part of the bearer.</summary>
    public int Armour { get; init; }
    /// <summary>The bearer's blows web whom they strike, as a giant spider's bite does (see <see cref="Units.UnitDef.Web"/>); null for none.</summary>
    public Units.WebDef? Web { get; init; }
    /// <summary>Morale each of the bearer's blows that lands takes from whom it strikes, as a giant hornet's sting does (see <see cref="Units.UnitDef.Fear"/>); 0 for none.</summary>
    public int Fear { get; init; }
    /// <summary>Only a hero can bear it (<c>"hero": true</c>).</summary>
    public bool Hero { get; init; }
    /// <summary>What it does to how its bearer fights (<c>"power"</c>), or null for none; only on a hero relic.</summary>
    public RelicPowerDef? Power { get; init; }
    /// <summary>The wild monster whose fall drops it where it died, once a match (<c>"drops"</c>: a unit id), or null.</summary>
    public Units.UnitDef? DropsFrom { get; internal set; }
    /// <summary>Position in <see cref="ContentDb.Relics"/>.</summary>
    public int Index { get; internal set; }
}

/// <summary>What a hero relic's power is (see <see cref="RelicPowerDef"/> and CombatSystem.Relics.cs).</summary>
public enum RelicPowerKind
{
    /// <summary>A blow that fells an enemy shakes the ground round it: the enemies there are struck and staggered.</summary>
    Quake,
    /// <summary>Now and then the first blow or shot on the bearer is turned aside whole.</summary>
    Ward,
    /// <summary>The bearer and its side's units near it that are not fighting are hidden as an army lying in wait is.</summary>
    Veil,
    /// <summary>A melee blow that lands on the bearer hurts whoever struck it.</summary>
    Thorns,
    /// <summary>Going for a foe, the bearer sounds a charge: its side near it run faster and strike their first blow harder.</summary>
    Horn,
    /// <summary>The bearer's blows turn whom they strike to stone a share at a time, as a basilisk's stare does (CombatSystem.Gaze.cs).</summary>
    Petrify,
}

/// <summary>A hero relic's power (<c>"power"</c> in data/relics.json), its numbers read as its kind needs them.</summary>
public sealed class RelicPowerDef
{
    public RelicPowerKind Kind { get; init; }
    /// <summary>Blocks round the felled (quake), the bearer (veil, horn) it reaches.</summary>
    public int Radius { get; init; }
    /// <summary>Percent: of the felling blow (quake), of the blow taken (thorns), more on the charge's first blow (horn), of a whole statue each blow creeps (petrify).</summary>
    public int Percent { get; init; }
    /// <summary>Percent faster the charge runs (horn).</summary>
    public int Speed { get; init; }
    /// <summary>Ticks it lasts: the stagger (quake), the charge (horn), a statue before it breaks free (petrify).</summary>
    public int Ticks { get; init; }
    /// <summary>Ticks before it can come again (quake, ward, horn).</summary>
    public int EveryTicks { get; init; }
}
