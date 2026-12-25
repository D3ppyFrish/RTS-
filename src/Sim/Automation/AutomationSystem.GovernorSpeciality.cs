using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Automation;

/// <summary>
/// A governor grows its town's speciality (see EconomySystem.Specialities.cs). Its aim is the speciality the town has,
/// or else the kind of work the town has done most, or else what its focus leans to: Growth a Forge town once the
/// player has a smelter (a Farm town before), Army and Defence a War town; the hall's panel shows it. Once the town has
/// earned its speciality, the player has <see cref="SpecialityWorkers"/> workers and the town wants nothing more pressing
/// (no building, wall, upgrade or strengthening), it puts up one more building of that kind out of spare goods only (as
/// for upgrades: it never saves up for it), up to <see cref="SpecialityMost"/> of them in the town: a smelter
/// while iron ore waits in store (Forge), a farm while every farm place is worked (Farm), a market (Trade), a barracks
/// (War), or a shrine once crystal waits in store (Magic). The numbers are first guesses for playtesting.
/// </summary>
public sealed partial class AutomationSystem
{
    /// <summary>Workers the player has before a governor builds for its town's speciality.</summary>
    public const int SpecialityWorkers = 12;
    /// <summary>Crystal in store before a governor growing a Magic town puts up a shrine.</summary>
    public const int ShrineCrystal = 10;

    /// <summary>How many buildings of the aim's kind a governor grows its town to.</summary>
    public static int SpecialityMost(Speciality aim) => aim switch
    {
        Speciality.Forge => 2,
        Speciality.Farm => 6,
        Speciality.War => 2,
        _ => 1,
    };

    /// <summary>The speciality the governor of <paramref name="hall"/> grows its town toward (see the top of this file).</summary>
    public Speciality SpecialityAim(Building hall)
    {
        if (hall.Speciality != Speciality.None) return hall.Speciality;
        var (lead, seconds) = EconomySystem.LeadingWork(hall);
        if (seconds > 0) return lead;
        return hall.Governor switch
        {
            GovernorFocus.Army or GovernorFocus.Defence => Speciality.War,
            GovernorFocus.Growth => HasAny(hall.Owner, BuildingKind.Smelter) ? Speciality.Forge : Speciality.Farm,
            _ => Speciality.None,
        };
    }

    private bool HasAny(int p, BuildingKind kind)
    {
        foreach (var b in Buildings.All)
            if (b.Owner == p && b.Def.Kind == kind && !b.Planned) return true;
        return false;
    }

    /// <summary>Puts up the building the town's speciality wants next, if it can be spared; the building, or null.</summary>
    private BuildingDef? GrowSpeciality(int p, Building hall, Stats s, GovernorMode mode, int cx, int cz)
    {
        if (hall.Speciality == Speciality.None || s.Workers < SpecialityWorkers) return null;
        var aim = hall.Speciality;
        BuildingKind kind;
        switch (aim)
        {
            case Speciality.Forge when s.Stock[(int)Good.IronOre] >= SmelterOre: kind = BuildingKind.Smelter; break;
            case Speciality.Farm when s.FreeFarmSlots == 0: kind = BuildingKind.Farm; break;
            case Speciality.Trade: kind = BuildingKind.Market; break;
            case Speciality.War: kind = BuildingKind.Barracks; break;
            case Speciality.Magic when s.Stock[(int)Good.Crystal] >= ShrineCrystal: kind = BuildingKind.Shrine; break;
            default: return null;
        }
        if (CountNear(p, kind, cx, cz, GovernFar) >= SpecialityMost(aim)) return null;
        if (Unlocked(p, kind) is not { } def || !Spare(p, def.Cost) || !Spot(p, def, hall, mode, out int x, out int z)) return null;
        Issue(new BuildCommand(p, System.Array.Empty<int>(), def.Id, x, z));
        return def;
    }
}
