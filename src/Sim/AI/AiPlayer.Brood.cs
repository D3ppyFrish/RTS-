using System;
using System.Linq;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// What the Reptilians, the Dwarves, Clan Kage and the Fey leave out of their research, at every level (see Wanted): what
// does nothing for them in this match, so the goods and the time go into their army and their own techs instead.
// - Horse breeding, for all four: they ride no horses (the scale guard, the ironshield, the shinobi and the sprite stand
//   in for the rider), and nothing of theirs needs it. Any other tech of everyone's that opens nothing they can use goes the same way.
// - Techs that only work by night or by day, with day and night off: the brood's Sun-warmed blood, the Fey's Moonlit
//   revels and Will-o'-the-wisp, unless something of theirs needs them (the Erlking, their colossus, needs Moonlit revels).
// - The brood's Basking stones while its soldiers are never cold at home (day and night off and its town hall not up in
//   the hills, which is when it lays no stones anyway, see AiPlayer.Basking.cs).
// Each faction's first own tech comes early in the orders (see HardTechOrder and TechOrder): the brood's Lurkers' strike
// right after Archery, as it opens their hero, the swamp king, whom it trains at once (see AiPlayer.Honour.cs); then Clan
// Kage's Strike from the shadows, and the Fey's Glamour.
public sealed partial class AiPlayer
{
    /// <summary>
    /// True for a tech the Reptilians, the Dwarves, Clan Kage or the Fey have no use for in this match (see the top of
    /// this file; the factions with clan honour or a wellspring, and the cold-blooded); always false for everyone else.
    /// </summary>
    public bool HasNoUse(Simulation sim, TechDef tech)
    {
        var faction = sim.Economy.Faction(Player);
        bool brood = Brood(faction);
        if (!brood && faction.Honour == null && faction.Wellspring == null) return false;
        if (!sim.DayNight && tech.Effects.Count > 0 && tech.Effects.All(e => e.Type is TechEffectType.SunWarmed or TechEffectType.Moonlight or TechEffectType.WillOWisp))
            return !OpensAnything(sim, tech, faction); // no day or night to work by, unless it opens more (the Erlking needs Moonlit revels)
        if (brood && OpensBasking(sim, tech) && !ColdAtHome(sim)) return true;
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
