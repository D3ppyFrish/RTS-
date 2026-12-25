using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

/// <summary>
/// Veteran ranks (see "Veteran ranks" in docs/rules.md): every faction's soldiers earn valour
/// (<see cref="UnitStore.Valor"/>) in battle, a point for each hit point they take off an enemy unit (by a blow, a shot or
/// the bleeding of a wound they cut) and
/// <see cref="ValorPerKill"/> more for each enemy unit they kill, and rise through the ranks at
/// <see cref="RankValor"/>: Veteran, Elite, Champion. Each rank strikes <see cref="RankAttack"/> percent harder (on
/// units and buildings alike) and takes <see cref="RankGuard"/> percent less from every hit on it, after armour and
/// everything else. A soldier that rises takes heart: its morale is full again. Valour is never lost while the unit
/// lives, and a Settlers unit keeps it when it evolves (it is the same unit), so keeping an army alive pays.
/// <para>
/// A soldier is a unit of a player (not the wild) that can attack and is not a worker, a machine or a boat. Illusions
/// earn nothing. Valour is apart from the Settlers' experience, which is for evolving: a Settlers soldier earns both.
/// </para>
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>The ranks' names, from 0 (a recruit, no rank).</summary>
    public static readonly string[] RankNames = { "Recruit", "Veteran", "Elite", "Champion" };

    /// <summary>The valour each rank needs, from rank 1 (Veteran).</summary>
    public static readonly int[] RankValor = { 120, 320, 700 };

    /// <summary>The highest rank.</summary>
    public static int MaxRank => RankValor.Length;

    /// <summary>Valour a soldier earns for each enemy unit it kills, on top of the hit points it took off.</summary>
    public const int ValorPerKill = 25;

    /// <summary>Percent harder a soldier strikes for each rank.</summary>
    public const int RankAttack = 5;

    /// <summary>Percent less a soldier takes from a hit for each rank.</summary>
    public const int RankGuard = 5;

    /// <summary>The most valour a unit keeps.</summary>
    public const int MaxValor = 1_000_000;

    /// <summary>Soldiers that rose a rank since the match began.</summary>
    public long Promotions { get; private set; }

    /// <summary>A soldier that rose a rank on a tick: for drawing.</summary>
    public readonly record struct Promotion(long Tick, int Id, int Rank);

    private readonly List<Promotion> _promoted = new();

    /// <summary>The soldiers that rose a rank in the last few seconds, oldest first (for drawing; not part of the state).</summary>
    public IReadOnlyList<Promotion> Promoted => _promoted;

    /// <summary>The rank that this much valour earns: 0 (a recruit) to <see cref="MaxRank"/>.</summary>
    public static int RankFor(int valor)
    {
        int rank = 0;
        while (rank < RankValor.Length && valor >= RankValor[rank]) rank++;
        return rank;
    }

    /// <summary>Unit i's veteran rank: 0 (a recruit, or not a soldier) to <see cref="MaxRank"/>.</summary>
    public int RankOf(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || !Soldier(i)) return 0;
        return RankFor(u.Valor[i]);
    }

    /// <summary>The valour unit i needs for its next rank, or -1 if it has the highest (or is not a soldier).</summary>
    public int NextRankValor(int i)
    {
        int rank = RankOf(i);
        return Soldier(i) && rank < MaxRank ? RankValor[rank] : -1;
    }

    /// <summary>True if unit i earns valour and ranks: a player's unit that can attack and is no worker, machine, boat or illusion.</summary>
    public bool Soldier(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Owner[i] >= Simulation.WildPlayer || u.Illusion[i] > 0) return false;
        var def = Def(i);
        return def.CanAttack && def.Role != UnitRole.Worker && !def.Machine && !def.IsBoat;
    }

    /// <summary>Unit i's attack after its rank (see <see cref="RankAttack"/>).</summary>
    private int RankedAttack(int i, int attack)
    {
        int rank = RankOf(i);
        return rank > 0 ? attack * (100 + rank * RankAttack) / 100 : attack;
    }

    /// <summary>The damage of a hit on unit t after its rank (see <see cref="RankGuard"/>); a hit always deals 1.</summary>
    private int RankedGuard(int t, int damage)
    {
        if (damage <= 1) return damage;
        int rank = RankOf(t);
        return rank > 0 ? Math.Max(1, damage * (100 - rank * RankGuard) / 100) : damage;
    }

    /// <summary>Unit i took this many hit points off enemy unit t: valour for it.</summary>
    private void EarnValor(int i, int t, int damage)
    {
        if (damage <= 0 || U.Owner[t] == U.Owner[i]) return;
        _sim.Powers.Dealt(i, t, damage); // faction powers' charge (PowerSystem.cs)
        AddValor(i, damage);
        _sim.Heroes.Damaged(i, damage); // hero renown (HeroSystem.cs)
    }

    /// <summary>Unit i killed an enemy unit: valour for it.</summary>
    private void ValorForKill(int i) => AddValor(i, ValorPerKill);

    /// <summary>Adds valour to unit i if it is a soldier; a soldier that rises a rank takes heart and is noted. Only the simulation (and tests) call it.</summary>
    public void AddValor(int i, int valor)
    {
        if (valor <= 0 || !Soldier(i)) return;
        var u = U;
        int before = RankFor(u.Valor[i]);
        u.Valor[i] = (int)Math.Min(MaxValor, (long)u.Valor[i] + valor);
        int after = RankFor(u.Valor[i]);
        if (after <= before) return;
        Promotions++;
        u.Morale[i] = Math.Max(u.Morale[i], MaxMorale);
        _promoted.RemoveAll(p => p.Tick < _sim.Tick - PromotionShown);
        _promoted.Add(new Promotion(_sim.Tick, u.Id[i], after));
        _sim.Events.UnitPromoted(i, after);
    }

    /// <summary>Ticks a promotion stays in <see cref="Promoted"/>.</summary>
    public const int PromotionShown = 3 * Simulation.TicksPerSecond;
}
