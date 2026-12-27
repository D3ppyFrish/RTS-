using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>
/// Torches (sacking a town, see "Sacking a town" in docs/rules.md): a soldier on foot (not a machine, not an illusion)
/// that lands a blow on a finished building of a rival's with timber or thatch in it (<see cref="FireSystem.Flammable"/>,
/// its walls or its roof), while none of the building owner's fighters (nor an ally's) stands within
/// <see cref="TorchGuard"/> columns of it, puts a torch to it: the building is <b>ablaze</b> (<see cref="Building.Ablaze"/>)
/// for <see cref="BurnSeconds"/>. Fires are not lit in rain or a storm, nor within a finished well's reach. Once a second a
/// building ablaze:
/// <list type="bullet">
/// <item>goes out in rain with a chance of <see cref="FireSystem.RainDouse"/> percent (a storm <see cref="FireSystem.StormDouse"/>),
/// and within a finished well's reach with <see cref="FireSystem.WellDouse"/>;</item>
/// <item>otherwise burns: it is scorched (<see cref="Scorch"/>) by <see cref="BurnPercent"/> percent of its full health,
/// at least <see cref="FireSystem.BuildingScorch"/> and at most <see cref="BurnMost"/>, by whoever lit it, so a fire left
/// alone brings a house or a barracks down in about half a minute, and takes a third of a town hall (twice as sturdy)
/// while the army goes on;</item>
/// <item>sets alight each other finished building with timber or thatch whose nearest column is within
/// <see cref="SpreadReach"/> columns of it, with a chance of <see cref="SpreadChance"/> percent, unless a fighter of that
/// building's owner stands by it (fire leaps along a street of houses).</item>
/// </list>
/// A building that has burnt for <see cref="BurnSeconds"/> goes out, and may be lit again. Stone, hive earth and the like
/// do not burn, and walls and gates of stone are left to the breach. A fire is a hash of the tick, the building and the
/// seed, and part of the state hash, so every machine and replay agrees. The numbers are first guesses.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>A building with a fighter of its side within this many columns is defended: no torch is put to it.</summary>
    public const int TorchGuard = 10;
    /// <summary>Seconds a building burns once lit before the fire goes out.</summary>
    public const int BurnSeconds = 40;
    /// <summary>Percent of its full health a burning building loses a second, at most <see cref="BurnMost"/>.</summary>
    public const int BurnPercent = 3, BurnMost = 25;
    /// <summary>Columns a fire leaps to another timber building, and its chance (percent a second).</summary>
    public const int SpreadReach = 2, SpreadChance = 12;

    /// <summary>Buildings set alight by torches since the match began, and those a fire leapt to.</summary>
    public long TorchesLit { get; private set; }
    public long FiresSpread { get; private set; }

    // The second for which _guards was built (see Defended), and the fighters of the players then, by square.
    private long _guardsAt = -1;
    private CoarseGrid? _guards;
    private readonly List<Building> _torchNear = new();

    /// <summary>True if building b has timber or thatch in it, so a torch takes.</summary>
    public static bool Burnable(Building b)
    {
        // Torches are for a town's buildings, not for breaching it: walls, gates, towers, bridges, posts and fields
        // never take one (fire there would decide sieges, which rams, sappers and ladders are for).
        var d = b.Shape;
        if (d.Mound || d.Kind is BuildingKind.Wall or BuildingKind.Gate or BuildingKind.Tower or BuildingKind.Light
            or BuildingKind.Totem or BuildingKind.Bridge or BuildingKind.Farm or BuildingKind.Orchard or BuildingKind.Pen
            or BuildingKind.Quarry) return false;
        return FireSystem.Flammable(d.Wall) || FireSystem.Flammable(d.Roof);
    }

    /// <summary>
    /// True if a player's soldier could put a torch to building b now (who is near it aside): finished, a rival's (not the
    /// wild's), timber or thatch, not a totem, not burning already, fair weather and no well in reach.
    /// </summary>
    public bool Torchable(int player, Building b) =>
        b.Active && b.Ablaze == 0 && (uint)b.Owner < Simulation.WildPlayer && Hostile(player, b.Owner)
        && b.Def.Kind != BuildingKind.Totem && Burnable(b) && _sim.Fire.CanKindle
        && _sim.Fire.WellFor((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) == null;

    /// <summary>True if one of the fighters of building b's owner (or an ally of theirs) stands within <see cref="TorchGuard"/> of it.</summary>
    public bool Defended(Building b)
    {
        var u = U;
        long second = _sim.Tick / Simulation.TicksPerSecond;
        if (_guards == null || _guardsAt != second)
        {
            _guards ??= new CoarseGrid(_sim.World.SizeX, _sim.World.SizeZ);
            _guards.Build(u, Guards);
            _guardsAt = second;
        }
        var (cx0, cz0, cx1, cz1) = _guards.Cells(b.X - TorchGuard, b.Z - TorchGuard, b.MaxX + TorchGuard, b.MaxZ + TorchGuard);
        for (int cz = cz0; cz <= cz1; cz++)
        for (int cx = cx0; cx <= cx1; cx++)
            for (int i = _guards.First(cx, cz); i >= 0; i = _guards.Next(i))
            {
                if (u.Owner[i] != b.Owner && !_sim.Allies.Allied(u.Owner[i], b.Owner)) continue;
                if (b.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= TorchGuard) return true;
            }
        return false;
    }

    /// <summary>A unit that can defend its side's buildings from a torch: a player's fighter, alive, free and standing its ground.</summary>
    private bool Guards(int i)
    {
        var u = U;
        if (u.Hp[i] <= 0 || u.Owner[i] >= Simulation.WildPlayer || u.Subdued[i] || u.Rout[i] > 0 || u.Illusion[i] > 0 || u.Aboard[i] != 0) return false;
        var role = Def(i).Role;
        return role is not (UnitRole.Worker or UnitRole.Monster or UnitRole.Boat or UnitRole.Hauler) && !Def(i).IsTrader;
    }

    /// <summary>Unit i has just struck building b: on an undefended timber building of a rival's, its torch takes.</summary>
    /// <summary>
    /// Whether soldiers put torches to buildings (true in every match). Tests of other rules about blows on buildings
    /// turn it off, so a house falls to the blows they measure alone.
    /// </summary>
    public bool Torching { get; set; } = true;

    private void Torch(int i, UnitDef def, Building b)
    {
        if (!Torching) return;
        var u = U;
        if (def.Machine || def.IsRanged || u.Illusion[i] > 0 || u.Owner[i] >= Simulation.WildPlayer) return;
        if (_sim.Buildings.Get(b.Id) == null || !Torchable(u.Owner[i], b) || Defended(b)) return;
        Light(b, u.Owner[i]);
        TorchesLit++;
    }

    private static void Light(Building b, int by)
    {
        b.Ablaze = BurnSeconds * Simulation.TicksPerSecond;
        b.AblazeBy = by;
    }

    /// <summary>Each tick: buildings ablaze burn once a second, go out, or spread (see the top of this file).</summary>
    private void StepTorches()
    {
        int tps = Simulation.TicksPerSecond;
        bool second = _sim.Tick % tps == 0;
        List<Building>? burning = null;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Ablaze <= 0) continue;
            b.Ablaze--;
            if (b.Ablaze == 0) b.AblazeBy = -1;
            else if (second) (burning ??= new()).Add(b);
        }
        if (burning == null) return;
        ulong seed = _sim.Seed ^ (ulong)_sim.Tick * 0x9E3779B97F4A7C15UL;
        int douse = _sim.Conditions.Weather switch { Weather.Rain => FireSystem.RainDouse, Weather.Storm => FireSystem.StormDouse, _ => 0 };
        foreach (var b in burning)
        {
            if (_sim.Buildings.Get(b.Id) == null) continue; // brought down by a fire beside it this second
            int by = b.AblazeBy;
            if (douse > 0 && Roll(b.Id, 1, seed) < douse || _sim.Fire.WellFor((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) != null
                && Roll(b.Id, 2, seed) < FireSystem.WellDouse)
            {
                b.Ablaze = 0;
                b.AblazeBy = -1;
                continue;
            }
            _torchNear.Clear();
            _sim.Buildings.Near(b.X - SpreadReach, b.Z - SpreadReach, b.MaxX + SpreadReach, b.MaxZ + SpreadReach, _torchNear);
            Scorch(b, BurnDamage(b), by);
            if (douse > 0 || by < 0) continue;
            foreach (var n in _torchNear)
            {
                if (n == b || n.ColumnDistance((b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) > SpreadReach + Math.Max(b.Def.SizeX, b.Def.SizeZ) / 2 || !Torchable(by, n) || Roll(n.Id, 3 + b.Id, seed) >= SpreadChance || Defended(n)) continue;
                Light(n, by);
                FiresSpread++;
            }
        }
    }

    /// <summary>What a fire takes from building b a second (see <see cref="BurnPercent"/>).</summary>
    public static int BurnDamage(Building b) => Math.Clamp(b.MaxHealth * BurnPercent / 100, FireSystem.BuildingScorch, BurnMost);

    private static int Roll(int id, int salt, ulong seed) => (int)(DeterministicRandom.Hash(id, salt * 0x2F1B, seed) % 100);

    private void HashTorches(Action<long> mix)
    {
        mix(TorchesLit);
        mix(FiresSpread);
    }
}
