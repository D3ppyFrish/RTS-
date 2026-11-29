using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.AI;

// Basking stones (Basking stones, the Reptilians; see CombatSystem.Warmed), at the smart levels (Easy and up). Once it
// may lay them, has a finished barracks and its soldiers would ever be cold at home (day and night are on, or its town
// hall stands in the hills), it lays basking stones by its town hall, whose warmth takes in the hall, so the soldiers
// defending the town fight a night attack at full strength; then, while it has twice the price in hand (see Rich), a
// second lot by its barracks, where its new soldiers gather, if the first does not reach it. One at a time, MostBasking
// in all. Hard lays them out like the rest of its town, and only while its town is calm. Classic never does.
public sealed partial class AiPlayer
{
    /// <summary>Basking stones it keeps at most.</summary>
    public const int MostBasking = 2;
    /// <summary>Columns out from a building's side in which it looks for room for its basking stones.</summary>
    public const int BaskingRoom = 4;

    /// <summary>Basking stones sites it has laid out.</summary>
    public int BaskingLaid { get; private set; }

    /// <summary>The smart levels: basking stones by its town hall and barracks (see the top of this file).</summary>
    private void Basking(Simulation sim, Building hall, bool calm, Action<Command> issue)
    {
        if (!Smart || !calm || !hall.Active) return;
        var def = BaskingDef(sim);
        if (def == null) return;
        var (hx, hz) = Middle(hall);
        if (!sim.DayNight && !sim.Conditions.Cold(hx, hz)) return; // never cold at home: no need
        var stones = new List<Building>();
        Building? barracks = null;
        foreach (var b in sim.Buildings.All)
        {
            if (b.Owner != Player) continue;
            if (b.Def.Warmth > 0)
            {
                if (!b.Active) return; // one is on its way
                stones.Add(b);
            }
            else if (barracks == null && IsBarracks(sim, b.Def) && b.Active) barracks = b;
        }
        if (barracks == null || stones.Count >= MostBasking) return;
        Building? target = null;
        if (!Warm(sim, hall)) target = hall;
        else if (!Warm(sim, barracks)) target = barracks;
        if (target == null) return;
        if (target == hall ? !Affordable(sim, def.Cost) : !Rich(sim, def.Cost)) return;
        var at = Middle(target);
        int radius = Math.Max(target.Def.SizeX, target.Def.SizeZ) / 2 + BaskingRoom;
        int x, z;
        bool found = Hard
            ? Room(sim, def, at, radius, out x, out z)
            : sim.Automation.FindRoom(Player, def, at.X, at.Z, radius, out x, out z, (bx, bz) => SafeGround(sim, def, bx, bz));
        if (!found) return;
        // The stones' warmth must take in the building's middle, or they are no use where they stand.
        long dx = 2L * at.X + 1 - (2L * x + def.SizeX), dz = 2L * at.Z + 1 - (2L * z + def.SizeZ);
        if (dx * dx + dz * dz > 4L * def.Warmth * def.Warmth) return;
        issue(new BuildCommand(Player, Array.Empty<int>(), def.Id, x, z));
        if (Hard) Spend(def.Cost);
        BaskingLaid++;
        Note(sim, $"lays basking stones by its {target.Def.Name.ToLowerInvariant()} at {x},{z}");
    }

    /// <summary>True if its own finished basking stones already warm the building's middle.</summary>
    private bool Warm(Simulation sim, Building b)
    {
        var (mx, mz) = Middle(b);
        return sim.Combat.Warmed(Player, mx, mz);
    }

    /// <summary>The basking stones its faction lays, if it may lay them, or null.</summary>
    private BuildingDef? BaskingDef(Simulation sim)
    {
        foreach (var d in sim.Content.Buildings)
            if (d.Warmth > 0 && d.UpgradeOf == null && sim.Economy.Unlocked(Player, d)) return d;
        return null;
    }
}
