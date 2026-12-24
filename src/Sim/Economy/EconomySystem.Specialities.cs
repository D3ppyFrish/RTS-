using System;
using System.Collections.Generic;

namespace Rts.Sim.Economy;

/// <summary>What a town has grown good at (see <see cref="EconomySystem"/>'s town specialities): earned by the work done in it.</summary>
public enum Speciality : byte
{
    None,
    /// <summary>Smelters and workshops (sawmills, mason's yards): they work faster.</summary>
    Forge,
    /// <summary>Farms (orchards count toward it too): a round of farm work takes less time.</summary>
    Farm,
    /// <summary>Markets: a lot sold there brings more gold.</summary>
    Trade,
    /// <summary>Barracks (docks, siege workshops, brood chambers): they train faster.</summary>
    War,
    /// <summary>Shrines (and fairy rings): they channel faster.</summary>
    Magic,
}

/// <summary>
/// Town specialities: a town grows good at what it actually does. A town is a finished town hall and its owner's
/// buildings within <see cref="SpecialityReach"/> columns of it (the nearer hall where two reach, as on the empire
/// panel). The work done at its buildings is counted for the hall, by kind (<see cref="SpecialityOf"/>): the ticks a
/// smelter or workshop works (Forge), a barracks trains (War) or a shrine channels (Magic); a round of farm work, or an
/// orchard's basket, counts an eighth of its time (<see cref="FarmShare"/>, since a town has many farmers) toward Farm;
/// and a lot traded at a market counts <see cref="TradeLotWork"/> toward Trade.
///
/// Every <see cref="SpecialityTicks"/> each hall looks at its counts, in seconds of work. Once the most of one kind
/// reaches <see cref="RankOneWork"/> that is its speciality, rank 1; at <see cref="RankTwoWork"/> rank 2. It keeps it
/// until another kind has half again as much (<see cref="SwitchPercent"/>). Its buildings of that kind then work
/// <see cref="RankOneBonus"/> or <see cref="RankTwoBonus"/> percent faster (a market's sales bring that much more gold
/// instead), noted on each building as <see cref="Building.TownBonus"/>.
///
/// A reason to raid it: every finished building of the town that is lost (burned, captured or knocked down; walls and
/// bridges aside) takes <see cref="LostPercent"/> percent of all its counts, and with the hall knocked down the whole
/// speciality is gone. A town that falls below rank 1 loses its speciality. Its owner hears when a town earns, grows or loses one. All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class EconomySystem
{
    /// <summary>Ticks between the halls' looks at their counts.</summary>
    public const int SpecialityTicks = 10 * Tps;
    /// <summary>Columns from a hall's middle its town reaches.</summary>
    public const int SpecialityReach = 48;
    /// <summary>Seconds of work of one kind for a speciality (rank 1).</summary>
    public const int RankOneWork = 600;
    /// <summary>Seconds of work of its kind for rank 2.</summary>
    public const int RankTwoWork = 2400;
    /// <summary>Percent faster its buildings work at rank 1.</summary>
    public const int RankOneBonus = 20;
    /// <summary>Percent faster at rank 2.</summary>
    public const int RankTwoBonus = 35;
    /// <summary>A round of farm work (or an orchard's basket) counts this fraction of its time toward Farm.</summary>
    public const int FarmShare = 8;
    /// <summary>Ticks of work a lot traded at a market counts toward Trade.</summary>
    public const int TradeLotWork = 10 * Tps;
    /// <summary>Percent of every count a town loses for each finished building of it lost.</summary>
    public const int LostPercent = 15;
    /// <summary>Another kind takes over once it has this percent of the speciality's work.</summary>
    public const int SwitchPercent = 150;

    private const int Kinds = 6;
    private readonly List<Building> _specialHalls = new();

    /// <summary>The speciality a building's work counts toward; None for buildings that count for none.</summary>
    public static Speciality SpecialityOf(BuildingKind kind) => kind switch
    {
        BuildingKind.Smelter or BuildingKind.Workshop => Speciality.Forge,
        BuildingKind.Farm or BuildingKind.Orchard => Speciality.Farm,
        BuildingKind.Market => Speciality.Trade,
        BuildingKind.Barracks => Speciality.War,
        BuildingKind.Shrine => Speciality.Magic,
        _ => Speciality.None,
    };

    /// <summary>True if buildings of that kind get their town's bonus (an orchard counts toward Farm but is not sped up).</summary>
    public static bool Boosted(BuildingKind kind) => kind != BuildingKind.Orchard && SpecialityOf(kind) != Speciality.None;

    /// <summary>The bonus, in percent, of a speciality of that rank.</summary>
    public static int BonusOf(int rank) => rank >= 2 ? RankTwoBonus : rank == 1 ? RankOneBonus : 0;

    /// <summary>The rank that many seconds of work earn: 0, 1 or 2.</summary>
    public static int RankOf(int seconds) => seconds >= RankTwoWork ? 2 : seconds >= RankOneWork ? 1 : 0;

    /// <summary>Seconds of work of that kind counted for the town of hall <paramref name="hall"/>.</summary>
    public static int SpecialityWork(Building hall, Speciality kind) =>
        hall.SpecialityTicks is { } w && (int)kind < w.Length ? w[(int)kind] / Tps : 0;

    /// <summary>The kind with the most work counted for the hall's town, and its seconds (None and 0 with none).</summary>
    public static (Speciality Kind, int Seconds) LeadingWork(Building hall)
    {
        var best = Speciality.None;
        int most = 0;
        for (int k = 1; k < Kinds; k++)
        {
            int s = SpecialityWork(hall, (Speciality)k);
            if (s > most) (best, most) = ((Speciality)k, s);
        }
        return (best, most);
    }

    /// <summary>The finished town hall whose town building b is in, or null (see the top of this file).</summary>
    public Building? TownHallOf(Building b)
    {
        if (b.Def.Kind == BuildingKind.TownHall) return b.Active ? b : null;
        int x = (b.X + b.MaxX) / 2, z = (b.Z + b.MaxZ) / 2;
        Building? best = null;
        long bestD = 4L * SpecialityReach * SpecialityReach;
        foreach (var h in Buildings.All)
        {
            if (h.Owner != b.Owner || h.Def.Kind != BuildingKind.TownHall || !h.Active) continue;
            long d = h.CentreDistance2(x, z);
            if (d < bestD || d == bestD && best == null) (best, bestD) = (h, d);
        }
        return best;
    }

    /// <summary>Worker-free work done at b this tick: its steps (see <see cref="Steps"/>), counted toward its town's speciality.</summary>
    private int Worked(Building b)
    {
        int s = Steps(b);
        b.TownWork += s;
        return s;
    }

    /// <summary>Every <see cref="SpecialityTicks"/>: each town's counts, speciality and rank, and its buildings' bonus.</summary>
    private void StepSpecialities()
    {
        if (_sim.Tick % SpecialityTicks != SpecialityTicks - 1) return;
        var all = Buildings.All;
        int players = PlayerCount;
        _specialHalls.Clear();
        foreach (var b in all)
            if (b.Def.Kind == BuildingKind.TownHall && b.Active && b.Owner >= 0 && b.Owner < players) _specialHalls.Add(b);

        // The work done since the last look, to each building's town; and whose town each boosted building is in.
        foreach (var b in all)
        {
            var kind = SpecialityOf(b.Def.Kind);
            if (kind == Speciality.None || _specialHalls.Count == 0)
            {
                b.TownWork = 0;
                b.TownBonus = 0;
                continue;
            }
            var hall = HallFor(b);
            int work = b.TownWork;
            b.TownWork = 0;
            b.TownHall = hall?.Id ?? 0;
            if (hall == null || work <= 0 || !b.Active) continue;
            var w = hall.SpecialityTicks ??= new int[Kinds];
            w[(int)kind] = (int)Math.Min(int.MaxValue, (long)w[(int)kind] + work);
        }

        foreach (var hall in _specialHalls) Settle(hall);

        foreach (var b in all)
        {
            if (!Boosted(b.Def.Kind) || b.TownHall == 0) { b.TownBonus = 0; continue; }
            var hall = Buildings.Get(b.TownHall);
            b.TownBonus = hall != null && hall.Owner == b.Owner && hall.Speciality == SpecialityOf(b.Def.Kind) ? BonusOf(hall.SpecialityRank) : 0;
        }
    }

    /// <summary>The hall (of <see cref="_specialHalls"/>) whose town b is in, or null.</summary>
    private Building? HallFor(Building b)
    {
        int x = (b.X + b.MaxX) / 2, z = (b.Z + b.MaxZ) / 2;
        Building? best = null;
        long bestD = 4L * SpecialityReach * SpecialityReach + 1;
        foreach (var h in _specialHalls)
        {
            if (h.Owner != b.Owner) continue;
            long d = h.CentreDistance2(x, z);
            if (d < bestD) (best, bestD) = (h, d);
        }
        return best;
    }

    /// <summary>The hall's speciality and rank from its counts (see the top of this file); its owner hears of a change.</summary>
    private void Settle(Building hall)
    {
        var (lead, most) = LeadingWork(hall);
        var spec = hall.Speciality;
        int have = spec == Speciality.None ? 0 : SpecialityWork(hall, spec);
        if (spec == Speciality.None || RankOf(have) == 0 || (long)most * 100 >= (long)have * SwitchPercent && lead != spec)
            spec = RankOf(most) > 0 ? lead : Speciality.None;
        int rank = spec == Speciality.None ? 0 : RankOf(SpecialityWork(hall, spec));
        if (spec == hall.Speciality && rank == hall.SpecialityRank) return;
        var was = hall.Speciality;
        hall.Speciality = spec;
        hall.SpecialityRank = rank;
        _sim.Events.TownSpeciality(hall, spec == Speciality.None ? was : spec, rank);
    }

    /// <summary>Test mode: every finished town hall of the player's has the work of a renowned town of that kind, at once.</summary>
    internal void MakeSpecial(int player, Speciality kind)
    {
        foreach (var hall in Buildings.All)
        {
            if (hall.Owner != player || hall.Def.Kind != BuildingKind.TownHall || !hall.Active) continue;
            var w = hall.SpecialityTicks ??= new int[Kinds];
            w[(int)kind] = Math.Max(w[(int)kind], RankTwoWork * Tps);
            Settle(hall);
        }
    }

    /// <summary>
    /// Building b is lost to its owner (burned, captured or knocked down): its town loses <see cref="LostPercent"/> of
    /// its counts (the hall itself goes with them all).
    /// </summary>
    private void TownStruck(Building b)
    {
        if (!b.Active || b.Def.IsRampart || b.Def.IsBridge || b.Owner < 0 || b.Owner >= PlayerCount) return;
        if (b.Def.Kind == BuildingKind.TownHall || TownHallOf(b) is not { SpecialityTicks: { } w } hall) return;
        for (int k = 0; k < w.Length; k++) w[k] = (int)((long)w[k] * (100 - LostPercent) / 100);
        if (hall.Speciality != Speciality.None) Settle(hall);
    }
}
