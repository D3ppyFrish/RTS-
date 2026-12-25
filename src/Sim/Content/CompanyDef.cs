using System;
using Rts.Sim.Units;

namespace Rts.Sim.Content;

/// <summary>What a mercenary company does when its contract runs out unpaid (see <see cref="Units.MercenarySystem"/>).</summary>
public enum CompanyTemper : byte
{
    /// <summary>It packs up and walks back to its camp.</summary>
    Leave = 0,
    /// <summary>It takes what it is owed: it turns on the stingy employer and raids their town before it goes home.</summary>
    Raid,
}

/// <summary>So many soldiers of one kind in a company.</summary>
public readonly record struct CompanyTroop(UnitDef Unit, int Count);

/// <summary>
/// One of the mercenary companies camped out in the wild (see <see cref="Units.MercenarySystem"/>): its name, its
/// captain, its soldiers, what it asks for a contract and for how long, how it fights for whoever hires it (the
/// battle plan, stance and setup the army it forms is given) and what it does when it is not paid again. Defined in
/// <c>data/companies.json</c>.
/// </summary>
public sealed class CompanyDef
{
    public required string Id { get; init; }
    /// <summary>The company's name ("the Iron Ravens").</summary>
    public required string Name { get; init; }
    /// <summary>The captain's name ("Captain Orla Vane").</summary>
    public required string Captain { get; init; }
    /// <summary>The captain's unit: the company breaks when the captain falls.</summary>
    public required UnitDef Leader { get; init; }
    /// <summary>The soldiers under the captain at full strength, in data order.</summary>
    public CompanyTroop[] Troops { get; init; } = Array.Empty<CompanyTroop>();
    /// <summary>Gold a contract costs (the asking price while it is free; a rival's offer must beat what was paid).</summary>
    public int Fee { get; init; }
    /// <summary>Ticks a contract runs.</summary>
    public int ContractTicks { get; init; }
    /// <summary>The battle plan the company's army fights by.</summary>
    public BattlePlan Plan { get; init; }
    /// <summary>The stance its soldiers take.</summary>
    public UnitStance Stance { get; init; }
    /// <summary>Marches in formation.</summary>
    public bool Formation { get; init; } = true;
    /// <summary>Falls back at this many percent of its strength (0 never).</summary>
    public int FallBack { get; init; }
    /// <summary>What it does when its contract runs out unpaid.</summary>
    public CompanyTemper Temper { get; init; }
    /// <summary>Its colour, for its banner and its soldiers' look ("#rrggbb"; the game reads it).</summary>
    public string Colour { get; init; } = "#888888";
    /// <summary>How it fights, in a few words ("crossbows behind a shield wall").</summary>
    public string Style { get; init; } = "";
    /// <summary>Who they are and what they tell.</summary>
    public string Lore { get; init; } = "";
    /// <summary>What the captain says on being hired.</summary>
    public string Motto { get; init; } = "";
    /// <summary>Position in <see cref="ContentDb.Companies"/>.</summary>
    public int Index { get; internal set; }

    /// <summary>Soldiers at full strength, the captain left out.</summary>
    public int Soldiers
    {
        get
        {
            int n = 0;
            foreach (var t in Troops) n += t.Count;
            return n;
        }
    }
}
