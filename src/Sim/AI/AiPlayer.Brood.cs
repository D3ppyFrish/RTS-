using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// The Reptilians' research, at every level (see Wanted). The brood leaves out what does nothing for it in this match, so
// the goods and the time go into its army and its own swamp techs instead: Horse breeding (they ride no horses: the
// scale guard stands in for the rider, and nothing of theirs needs it), Sun-warmed blood with day and night off (there is
// no daylight to warm them), and Basking stones while its soldiers are never cold at home (day and night off and its
// town hall not up in the hills, which is when it lays no stones anyway, see AiPlayer.Basking.cs). Its first swamp tech,
// Lurkers' strike, comes in the order right after Archery (see HardTechOrder and TechOrder), as it opens their hero, the
// swamp king, whom it trains at once (see AiPlayer.Honour.cs).
public sealed partial class AiPlayer
{
    /// <summary>
    /// True for a tech the Reptilians have no use for in this match (see the top of this file); always false for
    /// everyone else.
    /// </summary>
    public bool BroodHasNoUse(Simulation sim, TechDef tech)
    {
        var faction = sim.Economy.Faction(Player);
        if (!Brood(faction)) return false;
        foreach (var e in tech.Effects)
            if (e.Type == TechEffectType.SunWarmed && !sim.DayNight) return true;
        if (OpensBasking(sim, tech) && !ColdAtHome(sim)) return true;
        return tech.Effects.Count == 0 && tech.Faction == null && !OpensAnything(sim, tech, faction);
    }

    /// <summary>True for a faction whose own units are cold-blooded (the Reptilians).</summary>
    private static bool Brood(FactionDef faction)
    {
        foreach (var r in faction.UnitReplacements)
            if (r.To.ColdBlooded) return true;
        return false;
    }

    /// <summary>True if the tech opens a building that keeps cold-blooded units warm (Basking stones).</summary>
    private static bool OpensBasking(Simulation sim, TechDef tech)
    {
        foreach (var b in sim.Content.Buildings)
            if (b.Warmth > 0 && b.Requires.Contains(tech)) return true;
        return false;
    }

    /// <summary>True if its soldiers would ever be cold at home: day and night are on, or its town hall stands in the hills.</summary>
    private bool ColdAtHome(Simulation sim)
    {
        if (sim.DayNight) return true;
        var hall = sim.Economy.TownHall(Player);
        return hall != null && sim.Map.BiomeAt(hall.X + hall.Def.SizeX / 2, hall.Z + hall.Def.SizeZ / 2) == World.Biome.Hills;
    }

    /// <summary>
    /// True if the tech opens a unit or a building the faction can have (one of everyone's it does not replace, or its
    /// own), or another tech needs it.
    /// </summary>
    private static bool OpensAnything(Simulation sim, TechDef tech, FactionDef faction)
    {
        foreach (var u in sim.Content.Units)
            if ((u.Faction == null || u.Faction == faction) && !faction.Replaces(u) && u.Requires.Contains(tech)) return true;
        foreach (var b in sim.Content.Buildings)
            if ((b.Faction == null || b.Faction == faction) && !faction.Replaces(b) && b.Requires.Contains(tech)) return true;
        foreach (var t in sim.Content.Techs)
            if ((t.Faction == null || t.Faction == faction) && t.Requires.Contains(tech)) return true;
        return false;
    }
}
