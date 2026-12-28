using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Units;

namespace Rts.Sim.Economy;

/// <summary>Why a player cannot start researching a tech.</summary>
public enum ResearchResult : byte
{
    Ok,
    /// <summary>The player already has it.</summary>
    Researched,
    /// <summary>Only another faction can research it.</summary>
    OtherFaction,
    /// <summary>The player lacks a tech it requires.</summary>
    NeedsTechs,
    /// <summary>The player is researching another tech (one at a time).</summary>
    Busy,
    /// <summary>The player has no finished town hall to research at.</summary>
    NoTownHall,
    CannotAfford,
    /// <summary>A discovery tech whose discovery the player has not made yet (see <see cref="TechDef.Discovery"/>).</summary>
    NotDiscovered,
}

/// <summary>
/// Techs: each player researches them one at a time at their town hall, paying when research starts.
/// A researched tech unlocks the units, buildings and techs that require it and applies its effects
/// (faster gathering, bigger loads, richer farms, more housing, tougher or faster units, roads).
/// </summary>
public sealed partial class EconomySystem
{
    private ContentDb Content => _sim.Content;

    /// <summary>
    /// The player's faction (see <see cref="Simulation.FactionOf"/>): the one chosen for them, else the factions in
    /// data order; wild monsters are the wild side (<see cref="ContentDb.Wild"/>).
    /// </summary>
    public FactionDef Faction(int player) => _sim.FactionOf(player);

    public bool HasTech(int player, TechDef tech) => Find(player)?.Researched[tech.Index] ?? false;

    /// <summary>The tech the player is researching, or null.</summary>
    public TechDef? Researching(int player) => Find(player) is { Researching: >= 0 } p ? Content.Techs[p.Researching] : null;

    /// <summary>Ticks of research done on <see cref="Researching"/>.</summary>
    public int ResearchTicks(int player) => Find(player)?.ResearchTicks ?? 0;

    /// <summary>True if the player may train this unit: it is not another faction's, and they have the techs it needs.</summary>
    public bool Unlocked(int player, UnitDef def) => !Faction(player).Replaces(def) && Unlocked(player, def.Requires, def.Faction);

    /// <summary>
    /// True if the player may build this from the build menu: it is not another faction's, a city-state's totem
    /// or built only on a den, and they have the techs it needs.
    /// </summary>
    public bool Unlocked(int player, BuildingDef def) =>
        def.Kind != BuildingKind.Totem && !def.FromDen && !Faction(player).Replaces(def) && Unlocked(player, def.Requires, def.Faction);

    /// <summary>The first tech the player still needs for something, or null if they need none.</summary>
    public TechDef? MissingTech(int player, IReadOnlyList<TechDef> requires)
    {
        foreach (var t in requires)
            if (!HasTech(player, t)) return t;
        return null;
    }

    private bool Unlocked(int player, IReadOnlyList<TechDef> requires, FactionDef? faction) =>
        (faction == null || faction == Faction(player)) && MissingTech(player, requires) == null;

    /// <summary>True if the player can lay roads: they have a tech that allows it, or no tech is needed.</summary>
    public bool CanLayRoads(int player) => !Content.RoadsNeedTech || (Find(player)?.Roads ?? false);

    /// <summary>Whether the player can start researching the tech now (checking the cost too, unless told not to).</summary>
    public ResearchResult CanResearch(int player, TechDef tech, bool checkCost = true)
    {
        if (HasTech(player, tech)) return ResearchResult.Researched;
        if (tech.Faction != null && tech.Faction != Faction(player)) return ResearchResult.OtherFaction;
        if (!Discovered(player, tech.Discovery)) return ResearchResult.NotDiscovered;
        if (MissingTech(player, tech.Requires) != null) return ResearchResult.NeedsTechs;
        if (Researching(player) != null) return ResearchResult.Busy;
        if (TownHall(player) == null) return ResearchResult.NoTownHall;
        if (checkCost && (!CanAfford(player, tech.Cost) || !HasHonour(player, tech.Honour))) return ResearchResult.CannotAfford;
        return ResearchResult.Ok;
    }

    /// <summary>True if the player has made the discovery (always true for <see cref="Discovery.None"/>).</summary>
    public bool Discovered(int player, Discovery d) =>
        d == Discovery.None || ((Find(player)?.Discoveries ?? 0) & (1 << (int)d)) != 0;

    /// <summary>
    /// The player made the discovery (searched a ruin, cleared a lair, took a town, beat a pass's giant, set foot in the
    /// deep caves, dug crystal): the discovery techs it opens
    /// can be researched from now on, and the player hears of each one their faction can research. Once a match.
    /// </summary>
    public void Discover(int player, Discovery d)
    {
        if (d == Discovery.None || player < 0 || player >= Simulation.WildPlayer || Discovered(player, d)) return;
        Player(player).Discoveries |= (byte)(1 << (int)d);
        foreach (var t in Content.Techs)
            if (t.Discovery == d && (t.Faction == null || t.Faction == Faction(player)) && !HasTech(player, t))
                _sim.Events.TechDiscovered(player, t.Index);
    }

    /// <summary>True if wild monsters leave the player's workers alone (a <see cref="TechEffectType.SpareWorkers"/> tech).</summary>
    public bool SparesWorkers(int player) => Find(player)?.SpareWorkers ?? false;
    /// <summary>True if the player's towers have gargoyles carved on them (a <see cref="TechEffectType.WallGargoyles"/> tech).</summary>
    public bool HasWallGargoyles(int player) => Find(player)?.WallGargoyles ?? false;

    /// <summary>
    /// How near a tree trunk (columns) the player's units standing still are hidden, 0 if they are not (a
    /// <see cref="TechEffectType.Veil"/> tech, the Elves' Forest veil).
    /// </summary>
    public int VeilRadius(int player) => Find(player)?.VeilRadius ?? 0;

    /// <summary>
    /// The player's Shoulder to shoulder (a <see cref="TechEffectType.Stubborn"/> tech: <see cref="TechEffect.Radius"/>
    /// columns, <see cref="TechEffect.Amount"/> kin), null if they have none.
    /// </summary>
    public TechEffect? Stubborn(int player) => Find(player)?.Stubborn;

    /// <summary>
    /// The player's Mentors (a <see cref="TechEffectType.Mentors"/> tech: units that can evolve earn
    /// <see cref="TechEffect.Percent"/> more experience within <see cref="TechEffect.Radius"/> columns of one of the
    /// player's forms), or null if they have none.
    /// </summary>
    public TechEffect? Mentors(int player) => Find(player)?.Mentors;

    /// <summary>
    /// The player's Heirs of the fallen (a <see cref="TechEffectType.Heirs"/> tech: a fallen unit's experience passing in
    /// part to the nearest unit of theirs that can still evolve), or null if they have none.
    /// </summary>
    public TechEffect? Heirs(int player) => Find(player)?.Heirs;

    /// <summary>
    /// The player's Shared glory (a <see cref="TechEffectType.Glory"/> tech: a kill earning experience for the units of
    /// theirs near the killer that can still evolve), or null if they have none.
    /// </summary>
    public TechEffect? Glory(int player) => Find(player)?.Glory;

    /// <summary>
    /// How far (columns) from one of the player's carts their units out of the fight heal as at home (a
    /// <see cref="TechEffectType.CampFollowers"/> tech, the Settlers' Camp followers); 0 if they have none.
    /// </summary>
    public int CampRadius(int player) => Find(player)?.CampRadius ?? 0;

    /// <summary>
    /// The player's Blood rage (a <see cref="TechEffectType.BloodRage"/> tech: at or below <see cref="TechEffect.Amount"/>
    /// percent of its hit points a unit strikes <see cref="TechEffect.Percent"/> harder), null if they have none.
    /// </summary>
    public TechEffect? BloodRage(int player) => Find(player)?.BloodRage;

    /// <summary>
    /// How many percent more a melee blow of the player's unit in the water deals on an enemy in the water who is not
    /// amphibious (a <see cref="TechEffectType.DeathRoll"/> tech, the Reptilians' Death roll), 0 if they have none.
    /// </summary>
    public int DeathRollPercent(int player) => Find(player)?.DeathRollPercent ?? 0;

    /// <summary>
    /// How many columns from a unit of the player's standing in the water a bleeding enemy is scented (a
    /// <see cref="TechEffectType.BloodScent"/> tech, the Reptilians' Blood in the water), 0 if they have none.
    /// </summary>
    public int ScentRadius(int player) => Find(player)?.ScentRadius ?? 0;

    /// <summary>
    /// The player's Woodland stride (a <see cref="TechEffectType.Stride"/> tech: within <see cref="TechEffect.Radius"/>
    /// columns of a tree trunk their units move <see cref="TechEffect.Percent"/> faster), null if they have none.
    /// </summary>
    public TechEffect? Stride(int player) => Find(player)?.Stride;

    /// <summary>
    /// The player's Ring dance (a <see cref="TechEffectType.RingDance"/> tech: an enemy within
    /// <see cref="TechEffect.Radius"/> columns of one of their finished fairy rings walks at <see cref="TechEffect.Percent"/>
    /// of its pace), null if they have none.
    /// </summary>
    public TechEffect? RingDance(int player) => Find(player)?.RingDance;

    /// <summary>
    /// The player's Acid blood (a <see cref="TechEffectType.AcidBlood"/> tech: a fighting unit of theirs that dies in a fight
    /// splashes the enemies within <see cref="TechEffect.Radius"/> columns with acid), null if they have none.
    /// </summary>
    public TechEffect? AcidBlood(int player) => Find(player)?.AcidBlood;

    /// <summary>
    /// The player's Terror from below (a <see cref="TechEffectType.Terror"/> tech: a unit of theirs bursting up out of the
    /// ground takes morale from the enemies within <see cref="TechEffect.Radius"/> columns), null if they have none.
    /// </summary>
    public TechEffect? Terror(int player) => Find(player)?.Terror;

    /// <summary>
    /// The player's Barkskin (a <see cref="TechEffectType.Barkskin"/> tech: within <see cref="TechEffect.Radius"/> columns
    /// of a tree trunk their units take <see cref="TechEffect.Percent"/> less from every hit), null if they have none.
    /// </summary>
    public TechEffect? Barkskin(int player) => Find(player)?.Barkskin;

    /// <summary>
    /// The player's Heartwood (a <see cref="TechEffectType.Heartwood"/> tech: within <see cref="TechEffect.Radius"/>
    /// columns of a tree trunk their units heal <see cref="TechEffect.Percent"/> of their most hit points a second, even in
    /// a fight), null if they have none.
    /// </summary>
    public TechEffect? Heartwood(int player) => Find(player)?.Heartwood;

    /// <summary>
    /// The player's Hearth and home (a <see cref="TechEffectType.Hearth"/> tech: within <see cref="TechEffect.Radius"/>
    /// columns of one of their finished town halls or houses their units take <see cref="TechEffect.Percent"/> less from
    /// every hit), null if they have none.
    /// </summary>
    public TechEffect? Hearth(int player) => Find(player)?.Hearth;

    /// <summary>
    /// The player's Pheromone trails (a <see cref="TechEffectType.Trails"/> tech: their units on a column another of theirs
    /// scented in the last <see cref="TechEffect.Ticks"/> move <see cref="TechEffect.Percent"/> faster), null if they have none.
    /// </summary>
    public TechEffect? Trails(int player) => Find(player)?.Trails;

    /// <summary>
    /// The experience the player's trained units come out with for their Veterans' school (a
    /// <see cref="TechEffectType.Veterans"/> tech), 0 if they have none.
    /// </summary>
    public int VeteranXp(int player) => Find(player)?.VeteranXp ?? 0;

    /// <summary>
    /// Percent of its most hit points a unit of the player's heals a second by night under the open sky, for their
    /// Moonlit revels (a <see cref="TechEffectType.Moonlight"/> tech); 0 if they have none.
    /// </summary>
    public int MoonlightPercent(int player) => Find(player)?.MoonlightPercent ?? 0;

    /// <summary>
    /// How many percent more morale an enemy killed by a unit of the player's costs its friends near it, for their
    /// Grisly trophies (a <see cref="TechEffectType.Trophies"/> tech); 0 if they have none.
    /// </summary>
    public int TrophyPercent(int player) => Find(player)?.TrophyPercent ?? 0;

    /// <summary>
    /// Percent of its most hit points a unit of the player's gets back for each enemy it kills, for their Feast of the
    /// fallen (a <see cref="TechEffectType.Feast"/> tech); 0 if they have none.
    /// </summary>
    public int FeastPercent(int player) => Find(player)?.FeastPercent ?? 0;

    /// <summary>
    /// Percent of the goods an enemy building cost that the player carries off when it falls to their blows, for their
    /// Plunder (a <see cref="TechEffectType.Plunder"/> tech); 0 if they have none.
    /// </summary>
    public int PlunderPercent(int player) => Find(player)?.PlunderPercent ?? 0;

    /// <summary>
    /// Percent of the food one of it cost that a unit of the player's gives back when it dies in a fight, for their Hive
    /// larder (a <see cref="TechEffectType.Larder"/> tech); 0 if they have none.
    /// </summary>
    public int LarderPercent(int player) => Find(player)?.LarderPercent ?? 0;

    /// <summary>
    /// Percent faster the player's shadowborn units move out of the daylight, for their Night runners (a
    /// <see cref="TechEffectType.NightRun"/> tech); 0 if they have none.
    /// </summary>
    public int NightRunPercent(int player) => Find(player)?.NightRunPercent ?? 0;

    /// <summary>
    /// Percent of its most hit points a hiding unit of the player's heals a second, for their Lick their wounds (a
    /// <see cref="TechEffectType.LickWounds"/> tech); 0 if they have none.
    /// </summary>
    public int LickPercent(int player) => Find(player)?.LickPercent ?? 0;

    /// <summary>
    /// Percent of the blows and shots on a unit of the player's with camouflage out of the daylight that miss, for their
    /// Shadow dance (a <see cref="TechEffectType.ShadowDance"/> tech); 0 if they have none.
    /// </summary>
    public int DancePercent(int player) => Find(player)?.DancePercent ?? 0;

    /// <summary>
    /// Percent further a hiding unit of the player's sees, for their Watchers in the dark (a
    /// <see cref="TechEffectType.Watchers"/> tech); 0 if they have none.
    /// </summary>
    public int WatchPercent(int player) => Find(player)?.WatchPercent ?? 0;

    /// <summary>
    /// Percent more the player's units' hits on routing enemy units deal, for their Run them down (a
    /// <see cref="TechEffectType.RunDown"/> tech); 0 if they have none.
    /// </summary>
    public int RunDownPercent(int player) => Find(player)?.RunDownPercent ?? 0;

    /// <summary>
    /// The player's Lone blade (a <see cref="TechEffectType.LoneBlade"/> tech: a unit of theirs with no other of theirs
    /// within <see cref="TechEffect.Radius"/> columns strikes <see cref="TechEffect.Percent"/> harder), null if they have none.
    /// </summary>
    public TechEffect? LoneBlade(int player) => Find(player)?.LoneBlade;

    /// <summary>
    /// The player's The horde (a <see cref="TechEffectType.Horde"/> tech: a unit of theirs with at least
    /// <see cref="TechEffect.Amount"/> others of theirs within <see cref="TechEffect.Radius"/> columns strikes
    /// <see cref="TechEffect.Percent"/> harder), null if they have none.
    /// </summary>
    public TechEffect? Horde(int player) => Find(player)?.Horde;

    /// <summary>
    /// The player's Combined arms (a <see cref="TechEffectType.CombinedArms"/> tech: a fighting unit of theirs with units of
    /// theirs of <see cref="TechEffect.Amount"/> other fighting roles within <see cref="TechEffect.Radius"/> columns strikes
    /// <see cref="TechEffect.Percent"/> harder), null if they have none.
    /// </summary>
    public TechEffect? CombinedArms(int player) => Find(player)?.CombinedArms;

    /// <summary>
    /// The player's Avenge the fallen (a <see cref="TechEffectType.Vengeance"/> tech: when a unit of theirs falls, every unit
    /// of theirs within <see cref="TechEffect.Radius"/> columns strikes <see cref="TechEffect.Percent"/> harder for
    /// <see cref="TechEffect.Ticks"/>), null if they have none.
    /// </summary>
    public TechEffect? Vengeance(int player) => Find(player)?.Vengeance;

    /// <summary>
    /// The player's Bloodlust (a <see cref="TechEffectType.Bloodlust"/> tech: a unit of theirs that kills an enemy unit
    /// moves <see cref="TechEffect.Percent"/> faster for <see cref="TechEffect.Ticks"/>), null if they have none.
    /// </summary>
    public TechEffect? Bloodlust(int player) => Find(player)?.Bloodlust;

    /// <summary>
    /// The player's Giant-slayers (a <see cref="TechEffectType.GiantSlayer"/> tech: their hits on an enemy unit whose kind
    /// has <see cref="TechEffect.Amount"/> or more hit points deal <see cref="TechEffect.Percent"/> more), null if they have none.
    /// </summary>
    public TechEffect? GiantSlayer(int player) => Find(player)?.GiantSlayer;

    /// <summary>
    /// Mana the player gets for each enemy unit their units kill, for their Fairy tithe (a
    /// <see cref="TechEffectType.Tithe"/> tech); 0 if they have none.
    /// </summary>
    public int TitheMana(int player) => Find(player)?.TitheMana ?? 0;

    /// <summary>The player's Soul-mending (a <see cref="TechEffectType.SoulMending"/> tech), or null.</summary>
    public TechEffect? SoulMendingOf(int player) => Find(player)?.SoulMending;

    /// <summary>The player's Rise again (a <see cref="TechEffectType.RiseAgain"/> tech), or null.</summary>
    public TechEffect? RiseAgainOf(int player) => Find(player)?.RiseAgain;

    /// <summary>Percent further the player's harvest of souls reaches (a <see cref="TechEffectType.Reaping"/> tech).</summary>
    public int ReapPercent(int player) => Find(player)?.ReapPercent ?? 0;

    /// <summary>
    /// How many percent more the player's units' hits on enemy units deal from underground (a
    /// <see cref="TechEffectType.TunnelFight"/> tech); 0 if they have none.
    /// </summary>
    public int TunnelFightPercent(int player) => Find(player)?.TunnelFightPercent ?? 0;

    /// <summary>
    /// Percent less every hit on the player's buildings deals (their Deep-hewn stone, a <see cref="TechEffectType.HewnStone"/>
    /// tech); 0 if they have none.
    /// </summary>
    public int HewnStonePercent(int player) => Find(player)?.HewnStonePercent ?? 0;

    /// <summary>
    /// How many percent harder the player's cold-blooded units strike in the daylight, for their Sun-warmed blood (a
    /// <see cref="TechEffectType.SunWarmed"/> tech); 0 if they have none.
    /// </summary>
    public int SunWarmedPercent(int player) => Find(player)?.SunWarmedPercent ?? 0;

    /// <summary>
    /// Percent less a shot landing on one of the player's amphibious units in the water deals, for their Low in the water
    /// (a <see cref="TechEffectType.LowWater"/> tech); 0 if they have none.
    /// </summary>
    public int LowWaterPercent(int player) => Find(player)?.LowWaterPercent ?? 0;

    /// <summary>
    /// Percent less a shot landing on one of the player's units deals, for their Thick hides (a
    /// <see cref="TechEffectType.ThickHides"/> tech); 0 if they have none.
    /// </summary>
    public int ThickHidesPercent(int player) => Find(player)?.ThickHidesPercent ?? 0;

    /// <summary>
    /// Percent less a blow or shot landing on one of the player's chilled cold-blooded units deals, for their Torpor (a
    /// <see cref="TechEffectType.Torpor"/> tech); 0 if they have none.
    /// </summary>
    public int TorporPercent(int player) => Find(player)?.TorporPercent ?? 0;

    /// <summary>
    /// Percent harder a blow struck close up by one of the player's units at an enemy building lands, for their Gnawing jaws
    /// (a <see cref="TechEffectType.Gnaw"/> tech); 0 if they have none.
    /// </summary>
    public int GnawPercent(int player) => Find(player)?.GnawPercent ?? 0;

    /// <summary>
    /// Percent faster the player's amphibious units move with their feet in the water, for their Swift swimmers (a
    /// <see cref="TechEffectType.Swim"/> tech); 0 if they have none.
    /// </summary>
    public int SwimPercent(int player) => Find(player)?.SwimPercent ?? 0;

    /// <summary>
    /// How many units one training of <paramref name="def"/> gives the player: its batch (<see cref="UnitDef.Batch"/>),
    /// and for a unit that hatches several at once, as many more as their Teeming brood gives (a
    /// <see cref="TechEffectType.Teeming"/> tech). A unit trained one at a time stays one.
    /// </summary>
    public int BatchOf(int player, UnitDef def) =>
        def.Batch > 1 ? def.Batch + (Find(player)?.TeemingExtra ?? 0) : def.Batch;

    /// <summary>Units hatched since the match began over their batch's usual number, for a Teeming brood.</summary>
    public long TeemingHatched { get; private set; }

    /// <summary>
    /// The pace (percent of its own) an enemy poisoned by the player's units walks at while the poison lasts, for their
    /// Numbing venom (a <see cref="TechEffectType.Numbing"/> tech); 0 if their poison does not numb.
    /// </summary>
    public int NumbPace(int player) => Find(player)?.NumbPace ?? 0;

    /// <summary>
    /// The player's Shed tail (a <see cref="TechEffectType.ShedTail"/> tech): its dash's ticks and pace (percent of the
    /// unit's own) and the ticks until a shed tail grows back; null if the player's units shed none.
    /// </summary>
    public TechEffect? ShedTail(int player) => Find(player)?.ShedTail;

    /// <summary>
    /// The player's Corrosive spit for units of this type (a <see cref="TechEffectType.Acid"/> tech): how many percent more
    /// hits deal on a unit its shots splash, and for how many ticks; (0, 0) if its shots carry no acid.
    /// </summary>
    public (int Percent, int Ticks) AcidOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.AcidPercent[def.Index], p.AcidTicks[def.Index]) : (0, 0);

    /// <summary>
    /// The player's Staggering blows for units of this type (a <see cref="TechEffectType.Stagger"/> tech): for how many
    /// ticks a blow of theirs staggers the struck, and for how many ticks from then the struck cannot be staggered again;
    /// (0, 0) if their blows do not stagger.
    /// </summary>
    public (int Ticks, int Every) StaggerOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.StaggerTicks[def.Index], p.StaggerEvery[def.Index]) : (0, 0);

    /// <summary>
    /// The player's Grasping roots for units of this type (a <see cref="TechEffectType.Entangle"/> tech): for how many ticks
    /// a hit of theirs roots the struck to the spot, and for how many ticks from then the struck cannot be rooted again;
    /// (0, 0) if their hits do not root.
    /// </summary>
    public (int Ticks, int Every) EntangleOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.EntangleTicks[def.Index], p.EntangleEvery[def.Index]) : (0, 0);

    /// <summary>
    /// The player's Faerie fire for units of this type (a <see cref="TechEffectType.FaerieFire"/> tech): for how many ticks
    /// a shot of theirs outlines the struck in witchfire; 0 if their shots do not.
    /// </summary>
    public int GlowOf(int player, UnitDef def) => Find(player) is { } p ? p.GlowTicks[def.Index] : 0;

    /// <summary>
    /// The player's Braced crossbows for units of this type (a <see cref="TechEffectType.Brace"/> tech): how many ticks one
    /// must stand unmoved to be braced, and how many percent more its shots then deal; (0, 0) if it never braces.
    /// </summary>
    public (int Ticks, int Percent) BraceOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.BraceTicks[def.Index], p.BracePercent[def.Index]) : (0, 0);

    /// <summary>
    /// The player's Far shot for units of this type (a <see cref="TechEffectType.FarShot"/> tech): how far (columns) a shot
    /// must fly, and how many percent more it then deals; (0, 0) if it gains nothing.
    /// </summary>
    public (int Range, int Percent) FarShotOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.FarRange[def.Index], p.FarPercent[def.Index]) : (0, 0);

    /// <summary>
    /// The player's Mischief for units of this type (a <see cref="TechEffectType.Mischief"/> tech): how many percent more
    /// its blows deal on an enemy unit fighting another unit; 0 if it gains nothing.
    /// </summary>
    public int MischiefOf(int player, UnitDef def) => Find(player) is { } p ? p.MischiefPercent[def.Index] : 0;

    /// <summary>
    /// How many percent more the player's units of this type deal with their shots by night (a
    /// <see cref="TechEffectType.WillOWisp"/> tech); 0 if none.
    /// </summary>
    public int WillOWispOf(int player, UnitDef def) => Find(player) is { } p ? p.WispPercent[def.Index] : 0;

    /// <summary>
    /// The player's quarry for units of this type (a <see cref="TechEffectType.HuntQuarry"/> tech): at or below what percent
    /// of its hit points an enemy unit is quarry to it, and how many percent more its blows then deal; (0, 0) if none.
    /// </summary>
    public (int Below, int Percent) HuntQuarryOf(int player, UnitDef def) =>
        Find(player) is { } p ? (p.HuntBelow[def.Index], p.HuntPercent[def.Index]) : (0, 0);

    /// <summary>True if the player's units cut themselves out of webs (a <see cref="TechEffectType.CutWebs"/> tech).</summary>
    public bool CutsWebs(int player) => Find(player)?.CutWebs ?? false;

    /// <summary>The most beasts the player's workers may win over and keep at once (a <see cref="TechEffectType.Befriend"/> tech), 0 if they cannot.</summary>
    public int BefriendMost(int player) => Find(player)?.BefriendMost ?? 0;

    /// <summary>The type of the player's units that win beasts over (the Elves' druids), or null if none can.</summary>
    public UnitDef? BefriendBy(int player) => Find(player)?.BefriendBy;

    /// <summary>True if the player's automatic workers win beasts over on their own (see <see cref="AutoBefriendCommand"/>; off from the start).</summary>
    public bool AutoBefriends(int player) => Find(player)?.AutoBefriend ?? false;

    /// <summary>
    /// Ticks out of the fight after which the player's units bind their own wounds (a <see cref="TechEffectType.BindWounds"/>
    /// tech, Field dressings), or 0 if they cannot.
    /// </summary>
    public int BindTicks(int player) => Find(player)?.BindTicks ?? 0;

    /// <summary>
    /// How much more (percent) the player's units deal the units they bear a grudge against, 0 if the player keeps no
    /// grudges (a <see cref="TechEffectType.Grudges"/> tech, the Dwarves' Book of Grudges).
    /// </summary>
    public int GrudgePercent(int player) => Find(player)?.GrudgePercent ?? 0;

    /// <summary>
    /// How much more (percent) the first blow of the player's units lying in wait in the water deals, 0 if none of
    /// theirs lie in wait (a <see cref="TechEffectType.Ambush"/> tech, the Reptilians' Lurkers' strike).
    /// </summary>
    public int AmbushPercent(int player) => Find(player)?.AmbushPercent ?? 0;

    /// <summary>True if the player's buildings with thorns prick those who strike them (a <see cref="TechEffectType.Thorns"/> tech).</summary>
    public bool HasThorns(int player) => Find(player)?.Thorns ?? false;

    /// <summary>True if the player's units can step from one of their fairy rings to another (a <see cref="TechEffectType.FairyPaths"/> tech).</summary>
    public bool HasFairyPaths(int player) => Find(player)?.FairyPaths ?? false;

    /// <summary>True if the player's gates with murder holes drop stones (a <see cref="TechEffectType.MurderHoles"/> tech).</summary>
    public bool HasMurderHoles(int player) => Find(player)?.MurderHoles ?? false;

    /// <summary>The player's watch bell, null if their town halls have none (a <see cref="TechEffectType.TownBell"/> tech).</summary>
    public TechEffect? TownBell(int player) => Find(player)?.Bell;

    /// <summary>True if the player's fighting units can be pushed on a forced march (a <see cref="TechEffectType.ForcedMarch"/> tech).</summary>
    public bool CanForceMarch(int player) => Find(player)?.ForcedMarch ?? false;

    /// <summary>True if the player's fallen leave a tree where they lay (a <see cref="TechEffectType.ReturnToWood"/> tech).</summary>
    public bool ReturnsToWood(int player) => Find(player)?.ReturnToWood ?? false;

    /// <summary>True if the player's units see and aim in the dark as by day (a <see cref="TechEffectType.Starsight"/> tech).</summary>
    public bool Starsight(int player) => Find(player)?.Starsight ?? false;

    /// <summary>True if the player's workers can salvage their buildings (a <see cref="TechEffectType.Salvage"/> tech).</summary>
    public bool CanSalvage(int player) => Find(player)?.Salvage ?? false;

    /// <summary>True if the player's workers can mend their siege machines in the field (a <see cref="TechEffectType.FieldRepairs"/> tech).</summary>
    public bool CanFieldRepair(int player) => Find(player)?.FieldRepairs ?? false;

    /// <summary>True if the player's units of this type can take up a shield wall (a <see cref="TechEffectType.ShieldWall"/> tech).</summary>
    public bool CanShieldWall(int player, UnitDef def) => Find(player)?.ShieldWall[def.Index] ?? false;

    /// <summary>True if the player's units of this type can molt (a <see cref="TechEffectType.Molt"/> tech).</summary>
    public bool CanMolt(int player, UnitDef def) => Find(player)?.Molt[def.Index] ?? false;

    /// <summary>True if the player's units of this type can throw smoke bombs (a <see cref="TechEffectType.SmokeBombs"/> tech).</summary>
    public bool CanSmoke(int player, UnitDef def) => Find(player)?.Smoke[def.Index] ?? false;

    /// <summary>True if the player's units of this type can scatter caltrops (a <see cref="TechEffectType.Caltrops"/> tech).</summary>
    public bool CanCaltrop(int player, UnitDef def) => Find(player)?.Caltrops[def.Index] ?? false;

    /// <summary>True if the player's units of this type can step through the shadows (a <see cref="TechEffectType.ShadowStep"/> tech).</summary>
    public bool CanShadowStep(int player, UnitDef def) => Find(player)?.ShadowStep[def.Index] ?? false;

    /// <summary>True if the player's units of this type can weave illusions (a <see cref="TechEffectType.Glamour"/> tech).</summary>
    public bool CanGlamour(int player, UnitDef def) => Find(player)?.Glamour[def.Index] ?? false;

    /// <summary>True if the player's units of this type carry the plague in their blows (a <see cref="TechEffectType.Plague"/> tech).</summary>
    public bool CanPlague(int player, UnitDef def) => Find(player)?.Plague[def.Index] ?? false;

    /// <summary>True if the player's units of this type can cast darkness (a <see cref="TechEffectType.Darkness"/> tech).</summary>
    public bool CanDarken(int player, UnitDef def) => Find(player)?.Darkness[def.Index] ?? false;

    /// <summary>True if the player's units of this type can curse buildings (a <see cref="TechEffectType.Curse"/> tech).</summary>
    public bool CanCurse(int player, UnitDef def) => Find(player)?.Curse[def.Index] ?? false;

    /// <summary>True if the player's units of this type can cast an enchanted sleep (a <see cref="TechEffectType.Slumber"/> tech).</summary>
    public bool CanSlumber(int player, UnitDef def) => Find(player)?.Slumber[def.Index] ?? false;

    /// <summary>True if the player's units of this type can carve runes of warding (a <see cref="TechEffectType.Ward"/> tech).</summary>
    public bool CanWard(int player, UnitDef def) => Find(player)?.Ward[def.Index] ?? false;

    /// <summary>True if the player's units of this type can bring down the roof of a tunnel or cave (a <see cref="TechEffectType.CaveIn"/> tech).</summary>
    public bool CanCaveIn(int player, UnitDef def) => Find(player)?.CaveIn[def.Index] ?? false;

    /// <summary>True if the player's units of this type swarm (a <see cref="TechEffectType.Swarm"/> tech, the Deepfolk's Swarm frenzy).</summary>
    public bool Swarms(int player, UnitDef def) => Find(player) is { SwarmPercent: > 0 } p && p.Swarm[def.Index];

    /// <summary>
    /// The player's swarm numbers (a <see cref="TechEffectType.Swarm"/> tech): percent more for each of their swarming units
    /// near, the most percent, and how many columns off they count; all 0 if theirs do not swarm.
    /// </summary>
    public (int Percent, int Most, int Radius) SwarmRule(int player) =>
        Find(player) is { } p ? (p.SwarmPercent, p.SwarmMost, p.SwarmRadius) : (0, 0, 0);

    // Which factions (by index) have a plague tech of their own: their units carry it and never sicken of it.
    private bool[]? _plagueFactions;

    /// <summary>
    /// True if the player's units never catch the plague: their faction has a <see cref="TechEffectType.Plague"/> tech of
    /// its own (Clan Kage carries it), researched or not.
    /// </summary>
    public bool PlagueFree(int player)
    {
        if (Find(player) is not { } p) return false;
        if (_plagueFactions == null)
        {
            var free = new bool[Content.Factions.Count];
            foreach (var t in Content.Techs)
                foreach (var e in t.Effects)
                    if (t.Faction != null && e.Type == TechEffectType.Plague) free[t.Faction.Index] = true;
            _plagueFactions = free;
        }
        return (uint)p.Faction.Index < (uint)_plagueFactions.Length && _plagueFactions[p.Faction.Index];
    }

    /// <summary>True if the player's units of this type can sabotage enemy buildings (a <see cref="TechEffectType.Sabotage"/> tech).</summary>
    public bool CanSabotage(int player, UnitDef def) => Find(player)?.Sabotage[def.Index] ?? false;

    /// <summary>True if the player's units of this type can climb walls and cliffs (a <see cref="TechEffectType.WallClimbing"/> tech).</summary>
    public bool CanClimb(int player, UnitDef def) => Find(player)?.Climb[def.Index] ?? false;

    /// <summary>True if the player's units of this type can cut roads (a <see cref="TechEffectType.CutRoads"/> tech).</summary>
    public bool CanCutRoads(int player, UnitDef def) => Find(player)?.CutRoads[def.Index] ?? false;

    /// <summary>The player's first finished town hall, where research happens; null if they have none.</summary>
    public Building? TownHall(int player)
    {
        foreach (var b in Buildings.All)
            if (b.Owner == player && b.Active && b.Def.Kind == BuildingKind.TownHall) return b;
        return null;
    }

    /// <summary>Gives the player a tech at once, with its effects (match setup and tests).</summary>
    public void Grant(int player, TechDef tech) => Complete(player, tech);

    internal void Apply(ResearchCommand c)
    {
        if (Content.TryGetTech(c.Tech, out var tech)) StartResearch(c.PlayerId, tech);
    }

    /// <summary>Starts researching the tech if the player can now, paying for it; false if they cannot.</summary>
    private bool StartResearch(int player, TechDef tech)
    {
        if (CanResearch(player, tech) != ResearchResult.Ok) return false;
        var hall = TownHall(player)!;
        if (!TrySpend(player, tech.Cost, hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2)) return false;
        var p = Player(player);
        p.Honour -= tech.Honour;
        p.Researching = tech.Index;
        p.ResearchTicks = 0;
        return true;
    }

    /// <summary>The most techs a player's research queue holds (issue #431).</summary>
    public const int MaxResearchQueue = 12;

    /// <summary>The player's research queue (issue #431): the techs to research next, first one first.</summary>
    public IReadOnlyList<TechDef> ResearchQueue(int player)
    {
        if (Find(player) is not { } p || p.ResearchQueue.Count == 0) return Array.Empty<TechDef>();
        var list = new TechDef[p.ResearchQueue.Count];
        for (int i = 0; i < list.Length; i++) list[i] = Content.Techs[p.ResearchQueue[i]];
        return list;
    }

    /// <summary>Where the tech stands in the player's research queue, from 1; 0 if it is not queued.</summary>
    public int QueuePlace(int player, TechDef tech) => (Find(player)?.ResearchQueue.IndexOf(tech.Index) ?? -1) + 1;

    /// <summary>
    /// The techs that adding this one to the player's research queue would queue, in order: the techs it needs that
    /// they neither have, research nor have queued (theirs first, depth first in data order), then the tech itself.
    /// Empty if it cannot be queued: they have it, research it or have it queued already, it is another faction's,
    /// or it or a tech it needs is a discovery they have not made.
    /// </summary>
    public IReadOnlyList<TechDef> QueuePath(int player, TechDef tech)
    {
        var path = new List<TechDef>();
        return Find(player) is { } p && Planned(player, p, tech) == false && AddPath(player, p, tech, path) ? path : Array.Empty<TechDef>();
    }

    // True if the player has the tech or will without queueing it (researching or queued); null if it can never be
    // theirs (another faction's, or a discovery not made); false if it still has to be queued.
    private bool? Planned(int player, PlayerEconomy p, TechDef tech) =>
        p.Researched[tech.Index] || p.Researching == tech.Index || p.ResearchQueue.Contains(tech.Index) ? true
        : (tech.Faction != null && tech.Faction != p.Faction) || !Discovered(player, tech.Discovery) ? null
        : false;

    private bool AddPath(int player, PlayerEconomy p, TechDef tech, List<TechDef> path)
    {
        foreach (var need in tech.Requires)
        {
            var planned = Planned(player, p, need);
            if (planned == null) return false;
            if (planned == false && !path.Contains(need) && !AddPath(player, p, need, path)) return false;
        }
        path.Add(tech);
        return true;
    }

    internal void Apply(QueueResearchCommand c)
    {
        if (!Content.TryGetTech(c.Tech, out var tech) || c.PlayerId < 0 || c.PlayerId >= Simulation.WildPlayer) return;
        var p = Player(c.PlayerId);
        if (c.Remove)
        {
            Unqueue(p, tech);
            return;
        }
        var path = QueuePath(c.PlayerId, tech);
        if (path.Count == 0 || p.ResearchQueue.Count + path.Count > MaxResearchQueue) return;
        foreach (var t in path) p.ResearchQueue.Add(t.Index);
    }

    // Takes the tech out of the queue, with every queued tech that needs it (directly or through others).
    private void Unqueue(PlayerEconomy p, TechDef tech)
    {
        int at = p.ResearchQueue.IndexOf(tech.Index);
        if (at < 0) return;
        p.ResearchQueue.RemoveAt(at);
        for (int i = p.ResearchQueue.Count - 1; i >= at; i--)
        {
            if (i >= p.ResearchQueue.Count) continue;
            var later = Content.Techs[p.ResearchQueue[i]];
            foreach (var need in later.Requires)
                if (need == tech) { Unqueue(p, later); break; }
        }
    }

    /// <summary>
    /// The research queue (issue #431): a player researching nothing starts the first queued tech as soon as they
    /// can. One they have meanwhile (or can never have) leaves the queue; while goods are short, a tech it needs is
    /// missing or they have no finished town hall, the queue waits in its order.
    /// </summary>
    private void StepResearchQueue()
    {
        for (int player = 0; player < _players.Count; player++)
        {
            var p = _players[player];
            while (p.Researching < 0 && p.ResearchQueue.Count > 0)
            {
                var tech = Content.Techs[p.ResearchQueue[0]];
                var can = CanResearch(player, tech, checkCost: false);
                if (can is ResearchResult.Researched or ResearchResult.OtherFaction or ResearchResult.NotDiscovered)
                {
                    p.ResearchQueue.RemoveAt(0);
                    continue;
                }
                if (can == ResearchResult.Ok && StartResearch(player, tech)) p.ResearchQueue.RemoveAt(0);
                break;
            }
        }
    }

    /// <summary>
    /// What holds up the first tech in the player's research queue, or <see cref="ResearchResult.Ok"/> if nothing does
    /// (or the queue is empty): <see cref="ResearchResult.Busy"/> while another is researched,
    /// <see cref="ResearchResult.CannotAfford"/> while goods are short, <see cref="ResearchResult.NoTownHall"/>.
    /// </summary>
    public ResearchResult QueueWait(int player)
    {
        var queue = ResearchQueue(player);
        return queue.Count == 0 ? ResearchResult.Ok : Researching(player) != null ? ResearchResult.Busy : CanResearch(player, queue[0]);
    }

    /// <summary>Research goes on while the player has a finished town hall, and pauses while they have none.</summary>
    private void StepResearch()
    {
        for (int player = 0; player < _players.Count; player++)
        {
            var p = _players[player];
            if (p.Researching < 0 || TownHall(player) is not { } hall || Stalled(hall)) continue; // a sabotaged hall researches nothing
            var tech = Content.Techs[p.Researching];
            if (++p.ResearchTicks < tech.ResearchTicks) continue;
            Complete(player, tech);
            _sim.Events.ResearchDone(player, tech.Index);
        }
        StepResearchQueue(); // the next queued tech starts the tick the last one ends
    }

    private void Complete(int player, TechDef tech)
    {
        var p = Player(player);
        if (p.Researched[tech.Index]) return;
        p.Researched[tech.Index] = true;
        if (p.Researching == tech.Index)
        {
            p.Researching = -1;
            p.ResearchTicks = 0;
        }
        UpdateBonuses(p);
        foreach (var e in tech.Effects)
            if (e.Type == TechEffectType.Reveal) Reveal(player, e.Reveal);
        // More hit points reach the units already alive as well as those trained later.
        foreach (var e in tech.Effects)
        {
            if (e.Type != TechEffectType.UnitHp) continue;
            for (int i = 0; i < U.Count; i++)
                if (U.Owner[i] == player && e.AppliesTo(Content.Units[U.Def[i]])) U.Hp[i] += e.HpFor(Content.Units[U.Def[i]]);
        }
    }

    /// <summary>Recomputes the player's bonuses from the techs they have, in data order.</summary>
    private void UpdateBonuses(PlayerEconomy p)
    {
        var units = Content.Units;
        p.Roads = p.SpareWorkers = p.WallGargoyles = p.MurderHoles = p.Salvage = p.FieldRepairs = p.CutWebs = p.Thorns = p.FairyPaths = p.ForcedMarch = p.ReturnToWood = p.Starsight = false;
        p.BefriendBy = null;
        p.BindTicks = p.BefriendMost = p.GrudgePercent = p.AmbushPercent = p.WildWoodsPercent = p.VeilRadius = 0;
        p.Bell = null;
        p.Stubborn = null;
        p.Mentors = null;
        p.Heirs = null;
        p.Glory = null;
        p.CampRadius = 0;
        p.BloodRage = null;
        p.DeathRollPercent = 0;
        p.ScentRadius = 0;
        p.Stride = null;
        p.RingDance = null;
        p.AcidBlood = null;
        p.Terror = null;
        p.Barkskin = null;
        p.Heartwood = null;
        p.Hearth = null;
        p.Trails = null;
        p.MoonlightPercent = 0;
        p.TrophyPercent = 0;
        p.FeastPercent = 0;
        p.PlunderPercent = 0;
        p.LarderPercent = 0;
        p.NightRunPercent = 0;
        p.LickPercent = 0;
        p.DancePercent = 0;
        p.WatchPercent = 0;
        p.RunDownPercent = 0;
        p.LoneBlade = null;
        p.Horde = null;
        p.CombinedArms = null;
        p.Vengeance = null;
        p.Bloodlust = null;
        p.GiantSlayer = null;
        p.TitheMana = 0;
        p.ReapPercent = 0;
        p.SoulMending = null;
        p.RiseAgain = null;
        p.TunnelFightPercent = 0;
        p.HewnStonePercent = 0;
        p.SunWarmedPercent = 0;
        p.LowWaterPercent = 0;
        p.ThickHidesPercent = 0;
        p.TorporPercent = 0;
        p.GnawPercent = 0;
        p.SwimPercent = 0;
        p.TeemingExtra = 0;
        p.ShedTail = null;
        p.NumbPace = 0;
        p.VeteranXp = 0;
        Array.Clear(p.HousingBonus);
        Array.Clear(p.HpBonus);
        Array.Clear(p.ShieldWall);
        Array.Clear(p.Molt);
        Array.Clear(p.Smoke);
        Array.Clear(p.Caltrops);
        Array.Clear(p.ShadowStep);
        Array.Clear(p.Glamour);
        Array.Clear(p.Sabotage);
        Array.Clear(p.Climb);
        Array.Clear(p.CutRoads);
        Array.Clear(p.Plague);
        Array.Clear(p.Darkness);
        Array.Clear(p.Curse);
        Array.Clear(p.Slumber);
        Array.Clear(p.Ward);
        Array.Clear(p.CaveIn);
        Array.Clear(p.Swarm);
        Array.Clear(p.AcidPercent);
        Array.Clear(p.StaggerTicks);
        Array.Clear(p.StaggerEvery);
        Array.Clear(p.EntangleTicks);
        Array.Clear(p.EntangleEvery);
        Array.Clear(p.GlowTicks);
        Array.Clear(p.BraceTicks);
        Array.Clear(p.BracePercent);
        Array.Clear(p.FarRange);
        Array.Clear(p.FarPercent);
        Array.Clear(p.MischiefPercent);
        Array.Clear(p.WispPercent);
        Array.Clear(p.HuntBelow);
        Array.Clear(p.HuntPercent);
        Array.Clear(p.AcidTicks);
        p.SwarmPercent = p.SwarmMost = p.SwarmRadius = 0;
        Array.Clear(p.FellTicks);
        Array.Clear(p.ProspectTicks);
        p.FellCrush = p.ProspectRadius = 0;
        foreach (var t in Content.Techs)
        {
            if (!p.Researched[t.Index]) continue;
            foreach (var e in t.Effects)
            {
                switch (e.Type)
                {
                    case TechEffectType.Housing: p.HousingBonus[e.Building!.Index] += e.Amount + e.Building.Housing * e.Percent / 100; break;
                    case TechEffectType.Roads: p.Roads = true; break;
                    case TechEffectType.SpareWorkers: p.SpareWorkers = true; break;
                    case TechEffectType.WallGargoyles: p.WallGargoyles = true; break;
                    case TechEffectType.MurderHoles: p.MurderHoles = true; break;
                    case TechEffectType.Salvage: p.Salvage = true; break;
                    case TechEffectType.ForcedMarch: p.ForcedMarch = true; break;
                    case TechEffectType.ReturnToWood: p.ReturnToWood = true; break;
                    case TechEffectType.Starsight: p.Starsight = true; break;
                    case TechEffectType.FieldRepairs: p.FieldRepairs = true; break;
                    case TechEffectType.CutWebs: p.CutWebs = true; break;
                    case TechEffectType.Thorns: p.Thorns = true; break;
                    case TechEffectType.FairyPaths: p.FairyPaths = true; break;
                    case TechEffectType.TownBell: p.Bell ??= e; break;
                    case TechEffectType.Grudges: p.GrudgePercent = Math.Max(p.GrudgePercent, e.Percent); break;
                    case TechEffectType.Befriend: p.BefriendMost = Math.Max(p.BefriendMost, e.Most); p.BefriendBy = e.Unit; break;
                    case TechEffectType.WildWoods: p.WildWoodsPercent = Math.Max(p.WildWoodsPercent, e.Percent); break;
                    case TechEffectType.Veil: p.VeilRadius = Math.Max(p.VeilRadius, e.Radius); break;
                    case TechEffectType.Stubborn: p.Stubborn ??= e; break;
                    case TechEffectType.Mentors: p.Mentors ??= e; break;
                    case TechEffectType.Heirs: p.Heirs ??= e; break;
                    case TechEffectType.Glory: p.Glory ??= e; break;
                    case TechEffectType.CampFollowers: p.CampRadius = Math.Max(p.CampRadius, e.Radius); break;
                    case TechEffectType.DeathRoll: p.DeathRollPercent = Math.Max(p.DeathRollPercent, e.Percent); break;
                    case TechEffectType.BloodScent: p.ScentRadius = Math.Max(p.ScentRadius, e.Radius); break;
                    case TechEffectType.Trails:
                        // Several trail techs: the quicker one, then the one whose scent lasts longer.
                        if (p.Trails == null || e.Percent > p.Trails.Percent || (e.Percent == p.Trails.Percent && e.Ticks > p.Trails.Ticks)) p.Trails = e;
                        break;
                    case TechEffectType.RingDance:
                        // Several ring dances: the slower pace, then the one that reaches further from the ring.
                        if (p.RingDance == null || e.Percent < p.RingDance.Percent || (e.Percent == p.RingDance.Percent && e.Radius > p.RingDance.Radius)) p.RingDance = e;
                        break;
                    case TechEffectType.Stride:
                        // Several stride techs: the quicker one, then the one that reaches further from the trees.
                        if (p.Stride == null || e.Percent > p.Stride.Percent || (e.Percent == p.Stride.Percent && e.Radius > p.Stride.Radius)) p.Stride = e;
                        break;
                    case TechEffectType.Barkskin:
                        // Several barkskin techs: the one that turns more, then the one that reaches further from the trees.
                        if (p.Barkskin == null || e.Percent > p.Barkskin.Percent || (e.Percent == p.Barkskin.Percent && e.Radius > p.Barkskin.Radius)) p.Barkskin = e;
                        break;
                    case TechEffectType.Heartwood:
                        // Several heartwood techs: the one that heals more, then the one that reaches further from the trees.
                        if (p.Heartwood == null || e.Percent > p.Heartwood.Percent || (e.Percent == p.Heartwood.Percent && e.Radius > p.Heartwood.Radius)) p.Heartwood = e;
                        break;
                    case TechEffectType.Hearth:
                        // Several hearth techs: the one that turns more, then the one that reaches further from home.
                        if (p.Hearth == null || e.Percent > p.Hearth.Percent || (e.Percent == p.Hearth.Percent && e.Radius > p.Hearth.Radius)) p.Hearth = e;
                        break;
                    case TechEffectType.BloodRage:
                        // Several blood rage techs: the one that strikes harder, then the one that starts sooner.
                        if (p.BloodRage == null || e.Percent > p.BloodRage.Percent || (e.Percent == p.BloodRage.Percent && e.Amount > p.BloodRage.Amount)) p.BloodRage = e;
                        break;
                    case TechEffectType.Veterans: p.VeteranXp = Math.Max(p.VeteranXp, e.Amount); break;
                    case TechEffectType.Moonlight: p.MoonlightPercent = Math.Max(p.MoonlightPercent, e.Percent); break;
                    case TechEffectType.Trophies: p.TrophyPercent = Math.Max(p.TrophyPercent, e.Percent); break;
                    case TechEffectType.Feast: p.FeastPercent = Math.Max(p.FeastPercent, e.Percent); break;
                    case TechEffectType.Plunder: p.PlunderPercent = Math.Max(p.PlunderPercent, e.Percent); break;
                    case TechEffectType.Larder: p.LarderPercent = Math.Max(p.LarderPercent, e.Percent); break;
                    case TechEffectType.NightRun: p.NightRunPercent = Math.Max(p.NightRunPercent, e.Percent); break;
                    case TechEffectType.LickWounds: p.LickPercent = Math.Max(p.LickPercent, e.Percent); break;
                    case TechEffectType.ShadowDance: p.DancePercent = Math.Max(p.DancePercent, e.Percent); break;
                    case TechEffectType.Watchers: p.WatchPercent = Math.Max(p.WatchPercent, e.Percent); break;
                    case TechEffectType.RunDown: p.RunDownPercent = Math.Max(p.RunDownPercent, e.Percent); break;
                    case TechEffectType.LoneBlade:
                        // The hardest blow wins; of two as hard, the one that asks the least room.
                        if (p.LoneBlade == null || e.Percent > p.LoneBlade.Percent || (e.Percent == p.LoneBlade.Percent && e.Radius < p.LoneBlade.Radius)) p.LoneBlade = e;
                        break;
                    case TechEffectType.Horde:
                        // The hardest blow wins; of two as hard, the one that asks the fewest beside it.
                        if (p.Horde == null || e.Percent > p.Horde.Percent || (e.Percent == p.Horde.Percent && e.Amount < p.Horde.Amount)) p.Horde = e;
                        break;
                    case TechEffectType.CombinedArms:
                        // The hardest blow wins; of two as hard, the one that asks fewer kinds beside it.
                        if (p.CombinedArms == null || e.Percent > p.CombinedArms.Percent || (e.Percent == p.CombinedArms.Percent && e.Amount < p.CombinedArms.Amount)) p.CombinedArms = e;
                        break;
                    case TechEffectType.Vengeance:
                        // The hardest blow wins; of two as hard, the one that reaches further.
                        if (p.Vengeance == null || e.Percent > p.Vengeance.Percent || (e.Percent == p.Vengeance.Percent && e.Radius > p.Vengeance.Radius)) p.Vengeance = e;
                        break;
                    case TechEffectType.Bloodlust:
                        // The fastest wins; of two as fast, the one that lasts longer.
                        if (p.Bloodlust == null || e.Percent > p.Bloodlust.Percent || (e.Percent == p.Bloodlust.Percent && e.Ticks > p.Bloodlust.Ticks)) p.Bloodlust = e;
                        break;
                    case TechEffectType.GiantSlayer:
                        // Several giant-slayer techs: the one that strikes harder, then the one that takes smaller giants.
                        if (p.GiantSlayer == null || e.Percent > p.GiantSlayer.Percent || (e.Percent == p.GiantSlayer.Percent && e.Amount < p.GiantSlayer.Amount)) p.GiantSlayer = e;
                        break;
                    case TechEffectType.Tithe: p.TitheMana = Math.Max(p.TitheMana, e.Amount); break;
                    case TechEffectType.Reaping: p.ReapPercent = Math.Max(p.ReapPercent, e.Percent); break;
                    case TechEffectType.SoulMending: if (p.SoulMending == null || e.Amount > p.SoulMending.Amount) p.SoulMending = e; break;
                    case TechEffectType.RiseAgain: if (p.RiseAgain == null || e.Radius > p.RiseAgain.Radius) p.RiseAgain = e; break;
                    case TechEffectType.TunnelFight: p.TunnelFightPercent = Math.Max(p.TunnelFightPercent, e.Percent); break;
                    case TechEffectType.HewnStone: p.HewnStonePercent = Math.Max(p.HewnStonePercent, e.Percent); break;
                    case TechEffectType.SunWarmed: p.SunWarmedPercent = Math.Max(p.SunWarmedPercent, e.Percent); break;
                    case TechEffectType.LowWater: p.LowWaterPercent = Math.Max(p.LowWaterPercent, e.Percent); break;
                    case TechEffectType.ThickHides: p.ThickHidesPercent = Math.Max(p.ThickHidesPercent, e.Percent); break;
                    case TechEffectType.Torpor: p.TorporPercent = Math.Max(p.TorporPercent, e.Percent); break;
                    case TechEffectType.Gnaw: p.GnawPercent = Math.Max(p.GnawPercent, e.Percent); break;
                    case TechEffectType.Swim: p.SwimPercent = Math.Max(p.SwimPercent, e.Percent); break;
                    case TechEffectType.Terror:
                        // Several: the one that takes the most morale at once, then the one that takes the most from each.
                        if (p.Terror == null || e.Most > p.Terror.Most || (e.Most == p.Terror.Most && e.Amount > p.Terror.Amount)) p.Terror = e;
                        break;
                    case TechEffectType.AcidBlood:
                        // Several: the stronger acid, then the wider splash.
                        if (p.AcidBlood == null || e.Percent > p.AcidBlood.Percent || (e.Percent == p.AcidBlood.Percent && e.Radius > p.AcidBlood.Radius)) p.AcidBlood = e;
                        break;
                    case TechEffectType.Teeming: p.TeemingExtra = Math.Max(p.TeemingExtra, e.Amount); break;
                    case TechEffectType.ShedTail: p.ShedTail ??= e; break;
                    case TechEffectType.Numbing: p.NumbPace = p.NumbPace == 0 ? e.Percent : Math.Min(p.NumbPace, e.Percent); break;
                    case TechEffectType.Ambush: p.AmbushPercent = Math.Max(p.AmbushPercent, e.Percent); break;
                    case TechEffectType.BindWounds: p.BindTicks = p.BindTicks == 0 ? e.Ticks : Math.Min(p.BindTicks, e.Ticks); break;
                    case TechEffectType.UnitHp:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.HpBonus[d.Index] += e.HpFor(d);
                        break;
                    case TechEffectType.ShieldWall:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.ShieldWall[d.Index] = true;
                        break;
                    case TechEffectType.Molt:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Molt[d.Index] = true;
                        break;
                    case TechEffectType.SmokeBombs:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Smoke[d.Index] = true;
                        break;
                    case TechEffectType.Caltrops:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Caltrops[d.Index] = true;
                        break;
                    case TechEffectType.Glamour:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Glamour[d.Index] = true;
                        break;
                    case TechEffectType.ShadowStep:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.ShadowStep[d.Index] = true;
                        break;
                    case TechEffectType.Sabotage:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Sabotage[d.Index] = true;
                        break;
                    case TechEffectType.WallClimbing:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Climb[d.Index] = true;
                        break;
                    case TechEffectType.CutRoads:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.CutRoads[d.Index] = true;
                        break;
                    case TechEffectType.Plague:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Plague[d.Index] = true;
                        break;
                    case TechEffectType.Darkness:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Darkness[d.Index] = true;
                        break;
                    case TechEffectType.Curse:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Curse[d.Index] = true;
                        break;
                    case TechEffectType.Slumber:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Slumber[d.Index] = true;
                        break;
                    case TechEffectType.Swarm:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Swarm[d.Index] = true;
                        // Several swarm techs: the best of each number.
                        p.SwarmPercent = Math.Max(p.SwarmPercent, e.Percent);
                        p.SwarmMost = Math.Max(p.SwarmMost, e.Most);
                        p.SwarmRadius = Math.Max(p.SwarmRadius, e.Radius);
                        break;
                    case TechEffectType.Acid:
                        // Several acid techs on one type: the best of each number.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.AcidPercent[d.Index] = Math.Max(p.AcidPercent[d.Index], e.Percent);
                                p.AcidTicks[d.Index] = Math.Max(p.AcidTicks[d.Index], e.Ticks);
                            }
                        break;
                    case TechEffectType.Stagger:
                        // Several stagger techs on one type: the longest stagger, and the shortest wait after it.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.StaggerTicks[d.Index] = Math.Max(p.StaggerTicks[d.Index], e.Ticks);
                                p.StaggerEvery[d.Index] = p.StaggerEvery[d.Index] == 0 ? e.Wait : Math.Min(p.StaggerEvery[d.Index], e.Wait);
                            }
                        break;
                    case TechEffectType.FarShot:
                        // Several far shot techs on one type: the most it gains, and the shortest flight that gains it.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.FarPercent[d.Index] = Math.Max(p.FarPercent[d.Index], e.Percent);
                                p.FarRange[d.Index] = p.FarRange[d.Index] == 0 ? e.Radius : Math.Min(p.FarRange[d.Index], e.Radius);
                            }
                        break;
                    case TechEffectType.HuntQuarry:
                        // Several quarry techs on one type: the most it gains, and the highest share of hit points it hunts.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.HuntPercent[d.Index] = Math.Max(p.HuntPercent[d.Index], e.Percent);
                                p.HuntBelow[d.Index] = Math.Max(p.HuntBelow[d.Index], e.Amount);
                            }
                        break;
                    case TechEffectType.WillOWisp:
                        // Several will-o'-the-wisp techs on one type: the most it gains.
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.WispPercent[d.Index] = Math.Max(p.WispPercent[d.Index], e.Percent);
                        break;
                    case TechEffectType.Mischief:
                        // Several mischief techs on one type: the most it gains.
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.MischiefPercent[d.Index] = Math.Max(p.MischiefPercent[d.Index], e.Percent);
                        break;
                    case TechEffectType.Brace:
                        // Several brace techs on one type: the most it gains, and the shortest wait to brace.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.BracePercent[d.Index] = Math.Max(p.BracePercent[d.Index], e.Percent);
                                p.BraceTicks[d.Index] = p.BraceTicks[d.Index] == 0 ? e.Ticks : Math.Min(p.BraceTicks[d.Index], e.Ticks);
                            }
                        break;
                    case TechEffectType.FaerieFire:
                        // Several faerie fire techs on one type: the longest glow.
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.GlowTicks[d.Index] = Math.Max(p.GlowTicks[d.Index], e.Ticks);
                        break;
                    case TechEffectType.Entangle:
                        // Several root techs on one type: the longest hold, and the shortest wait after it.
                        foreach (var d in units)
                            if (e.AppliesTo(d))
                            {
                                p.EntangleTicks[d.Index] = Math.Max(p.EntangleTicks[d.Index], e.Ticks);
                                p.EntangleEvery[d.Index] = p.EntangleEvery[d.Index] == 0 ? e.Wait : Math.Min(p.EntangleEvery[d.Index], e.Wait);
                            }
                        break;
                    case TechEffectType.Ward:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.Ward[d.Index] = true;
                        break;
                    case TechEffectType.CaveIn:
                        foreach (var d in units)
                            if (e.AppliesTo(d)) p.CaveIn[d.Index] = true;
                        break;
                    case TechEffectType.Felling:
                    case TechEffectType.Prospecting:
                    {
                        if (e.Faction != null && e.Faction != p.Faction) break;
                        var ticks = e.Type == TechEffectType.Felling ? p.FellTicks : p.ProspectTicks;
                        foreach (var d in units)
                            if (e.AppliesTo(d) && (ticks[d.Index] == 0 || e.Ticks < ticks[d.Index])) ticks[d.Index] = e.Ticks;
                        if (e.Type == TechEffectType.Felling) p.FellCrush = Math.Max(p.FellCrush, e.Amount);
                        else p.ProspectRadius = Math.Max(p.ProspectRadius, e.Amount);
                        break;
                    }
                }
            }
        }
    }

    /// <summary>How far round each ruin, lair or town a reveal effect shows the ground, in columns.</summary>
    public const int RevealRadius = 8;

    /// <summary>Puts the ground round every feature of that kind on the map in the player's fog as seen.</summary>
    private void Reveal(int player, MapFeature what)
    {
        var vision = _sim.Vision;
        switch (what)
        {
            case MapFeature.Ruins:
                foreach (var r in _sim.Ruins.Sites) vision.Reveal(player, r.X, r.Z, RevealRadius);
                break;
            case MapFeature.Lairs:
                foreach (var l in _sim.Monsters.Lairs)
                    if (!l.Used && l.Monster.Lair is not { Vault: true }) vision.Reveal(player, l.X, l.Z, RevealRadius);
                break;
            case MapFeature.Towns:
                foreach (var t in _sim.Cities.Towns) vision.Reveal(player, t.X, t.Z, RevealRadius);
                break;
        }
    }

    // --- Numbers that techs change -----------------------------------------------------------------

    /// <summary>Most goods one of the player's workers carries.</summary>
    public int Capacity(int player) => CarryCapacity;

    /// <summary>
    /// Most goods unit i carries on a supply run: a cart's load (<see cref="Units.UnitDef.Carry"/>, which techs do
    /// not change), otherwise what one of its player's workers carries.
    /// </summary>
    public int LoadOf(int i)
    {
        int carry = _sim.Content.Units[U.Def[i]].Carry;
        return carry > 0 ? carry : Capacity(U.Owner[i]);
    }

    /// <summary>
    /// How much faster than <see cref="Harvest.WorkTicks"/> (and a quarry's or mine's round) everyone gathers, in percent:
    /// Craft guilds gives repair in place of 15% faster gathering (issue #150), and this keeps the economy's pace.
    /// </summary>
    public const int BaseGatherPercent = 15;

    /// <summary>Ticks of work for one of the player's workers to take one block of this kind.</summary>
    public int WorkTicks(int player, BlockType kind) =>
        Math.Max(1, Harvest.WorkTicks(kind) * 100 / (100 + BaseGatherPercent));

    /// <summary>Ticks of one round of work at a quarry or mine of the player's, with their gathering techs.</summary>
    public int QuarryTicks(int player, BuildingDef def) =>
        Math.Max(1, def.WorkTicks * 100 / (100 + BaseGatherPercent));

    /// <summary>Food from one harvest at one of the player's farms.</summary>
    public int FarmYieldOf(int player) => FarmYield;

    /// <summary>People the building houses, with its owner's techs.</summary>
    public int HousingOf(Building b) => b.Def.Housing + (Find(b.Owner)?.HousingBonus[b.Def.Index] ?? 0);

    /// <summary>Hit points a unit of this type has when the player trains it.</summary>
    public int MaxHp(int player, UnitDef def) => def.MaxHp + (Find(player)?.HpBonus[def.Index] ?? 0);

    /// <summary>Blocks per tick a unit of this type walks for the player (before roads).</summary>
    public Fix64 SpeedPerTick(int player, UnitDef def) => def.SpeedPerTick;

    /// <summary>The player's state if it exists; queries use this so that asking never creates (and so hashes) a player.</summary>
    internal PlayerEconomy? Find(int player) => player >= 0 && player < _players.Count ? _players[player] : null;
}
