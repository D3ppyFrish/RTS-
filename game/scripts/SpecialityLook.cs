using Godot;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>How a town's speciality (see EconomySystem.Specialities.cs) is named, described and coloured in the game.</summary>
public static class SpecialityLook
{
    /// <summary>"Forge town".</summary>
    public static string Name(Speciality s) => s switch
    {
        Speciality.Forge => "Forge town",
        Speciality.Farm => "Farm town",
        Speciality.Trade => "Trade town",
        Speciality.War => "War town",
        Speciality.Magic => "Magic town",
        _ => "Town",
    };

    /// <summary>"Renowned Forge town" at rank 2, the name at rank 1.</summary>
    public static string Title(Speciality s, int rank) => rank >= 2 ? $"Renowned {Name(s).ToLowerInvariant()}" : Name(s);

    /// <summary>What its buildings of the kind get: "smelters and workshops work 20% faster".</summary>
    public static string Effect(Speciality s, int rank)
    {
        int b = EconomySystem.BonusOf(rank);
        return s switch
        {
            Speciality.Forge => $"smelters and workshops work {b}% faster",
            Speciality.Farm => $"farms harvest {b}% faster",
            Speciality.Trade => $"markets sell for {b}% more gold",
            Speciality.War => $"barracks train {b}% faster",
            Speciality.Magic => $"shrines channel {b}% faster",
            _ => "",
        };
    }

    /// <summary>The kind of work that counts toward it: "smelting and sawing".</summary>
    public static string Work(Speciality s) => s switch
    {
        Speciality.Forge => "smelting and workshop work",
        Speciality.Farm => "farming",
        Speciality.Trade => "market trading",
        Speciality.War => "training soldiers",
        Speciality.Magic => "channelling mana",
        _ => "",
    };

    /// <summary>The banner's colour.</summary>
    public static Color Colour(Speciality s) => s switch
    {
        Speciality.Forge => new Color(0.95f, 0.45f, 0.12f),
        Speciality.Farm => new Color(0.93f, 0.8f, 0.25f),
        Speciality.Trade => new Color(0.22f, 0.55f, 0.85f),
        Speciality.War => new Color(0.78f, 0.12f, 0.12f),
        Speciality.Magic => new Color(0.62f, 0.32f, 0.92f),
        _ => new Color(0.8f, 0.8f, 0.8f),
    };
}
