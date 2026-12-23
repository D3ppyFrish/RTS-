using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The Settlers' signature: units that earn experience and evolve. A unit whose faction has
/// <see cref="FactionDef.Experience"/> earns it by dealing damage to enemy units and buildings, by killing
/// enemy units, by building, and by staying alive. At each level (<see cref="ExperienceRules.Levels"/>) it
/// can take its next form: one of the unit types that evolve from its own (<see cref="UnitDef.Forms"/>),
/// picked by the player (<see cref="EvolveCommand"/>) or by automation, on a standing choice the player
/// made for that unit type (<see cref="AutoEvolveCommand"/>). A form is a unit type of its own with its own
/// numbers, and most simply grow stronger; some give something and take something: less speed, or a
/// weakness to one role's attacks.
///
/// Evolving is immediate and free. The unit keeps its id, place, orders, experience and the same share of
/// its hit points. A worker that becomes a soldier stops working: it drops its job and what it carries, and
/// is no longer automatic. Experience is never spent, so a form of a form needs only the next level.
/// </summary>
public sealed class EvolutionSystem
{
    /// <summary>The most experience a unit keeps.</summary>
    public const int MaxXp = 1_000_000;

    private readonly Simulation _sim;

    public EvolutionSystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;
    private EconomySystem Economy => _sim.Economy;
    private UnitDef Def(int i) => _sim.Content.Units[U.Def[i]];

    /// <summary>How the player's units earn experience, or null if they earn none.</summary>
    public ExperienceRules? Rules(int player) => Economy.Faction(player).Experience;

    /// <summary>Unit i's level: 0 until it has the experience for the first.</summary>
    public int Level(int i) => Rules(U.Owner[i])?.Level(U.Xp[i]) ?? 0;

    /// <summary>The experience unit i needs for its next level, or -1 if there is no next level.</summary>
    public int NextLevelXp(int i)
    {
        if (Rules(U.Owner[i]) is not { } rules) return -1;
        int level = rules.Level(U.Xp[i]);
        return level < rules.Levels.Count ? rules.Levels[level] : -1;
    }

    /// <summary>
    /// True if unit i can take the form now: the form evolves from its type, it has a level for the step,
    /// its player may have the form (it is their faction's, and they have the techs it needs), and for a hero
    /// (<see cref="UnitDef.Hero"/>), its player has none of that hero already.
    /// </summary>
    public bool CanEvolve(int i, UnitDef form)
    {
        var def = Def(i);
        return form.EvolvesFrom == def && !form.FromDen && Level(i) > def.Tier && Economy.Unlocked(U.Owner[i], form)
               && !(form.Hero && HasHero(U.Owner[i], form));
    }

    /// <summary>
    /// True if unit i has the level for a hero form of its type but cannot take it only because its player
    /// has that hero already (for the game, to say why).
    /// </summary>
    public bool WaitsForHero(int i)
    {
        var def = Def(i);
        foreach (var form in def.Forms)
            if (form.Hero && Level(i) > def.Tier && Economy.Unlocked(U.Owner[i], form) && HasHero(U.Owner[i], form)) return true;
        return false;
    }

    /// <summary>True if the player has a living unit of this hero type, so none of theirs can become it now.</summary>
    public bool HasHero(int player, UnitDef hero)
    {
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (u.Def[i] == hero.Index && u.Owner[i] == player && u.Hp[i] > 0) return true;
        return false;
    }

    /// <summary>True if unit i can take one of its forms now.</summary>
    public bool CanEvolve(int i)
    {
        foreach (var form in Def(i).Forms)
            if (CanEvolve(i, form)) return true;
        return false;
    }

    /// <summary>The form the player's units of this type take on their own once they can, or null if the player picks.</summary>
    public UnitDef? AutoForm(int player, UnitDef from)
    {
        if (Economy.Find(player) is not { } p) return null;
        int form = p.AutoForm[from.Index];
        return form >= 0 ? _sim.Content.Units[form] : null;
    }

    /// <summary>True if some player has chosen a form for some unit type.</summary>
    internal bool AnyAutoForms()
    {
        for (int p = 0; p < Economy.PlayerCount; p++)
        {
            var player = Economy.Find(p);
            if (player == null) continue;
            foreach (int form in player.AutoForm)
                if (form >= 0) return true;
        }
        return false;
    }

    // --- Earning experience ------------------------------------------------------------------------

    /// <summary>
    /// The experience a unit of this type the player trains comes out with: their Veterans' school's
    /// (<see cref="EconomySystem.VeteranXp"/>) if their units earn experience and the type can evolve, else 0.
    /// </summary>
    public int TrainedXp(int player, UnitDef def)
    {
        if (def.Forms.Count == 0 || Rules(player) == null) return 0;
        return Math.Min(MaxXp, Economy.VeteranXp(player));
    }

    /// <summary>Ticks in a minute: how often units earn experience for staying alive.</summary>
    public const int Minute = 60 * Simulation.TicksPerSecond;

    /// <summary>Once a minute, every unit that earns experience earns some for staying alive.</summary>
    public void Step()
    {
        long tick = _sim.Tick;
        if (tick == 0 || tick % Minute != 0) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
            if (Rules(u.Owner[i]) is { PerMinute: > 0 } rules) Add(i, rules.PerMinute);
    }

    /// <summary>Unit i dealt this much damage to an enemy unit or building.</summary>
    internal void Damaged(int i, int damage)
    {
        if (damage > 0 && Rules(U.Owner[i]) is { PerDamage: > 0 } rules) Add(i, damage * rules.PerDamage);
    }

    /// <summary>Unit i killed an enemy unit: it earns experience, and so do the units near it under Shared glory.</summary>
    internal void Killed(int i)
    {
        if (Rules(U.Owner[i]) is { PerKill: > 0 } rules) Add(i, rules.PerKill);
        ShareGlory(i);
    }

    /// <summary>Unit i spent another second building.</summary>
    internal void Built(int i)
    {
        _sim.Heroes.Built(i); // hero renown (HeroSystem.cs)
        if (Rules(U.Owner[i]) is { PerBuildSecond: > 0 } rules) Add(i, rules.PerBuildSecond);
    }

    /// <summary>Adds experience to unit i: more of it while a mentor of its side stands near it (see <see cref="Mentored"/>).</summary>
    private void Add(int i, int xp)
    {
        if (Economy.Mentors(U.Owner[i]) is { } mentors && Mentored(i)) xp = (int)Math.Min(MaxXp, (long)xp * (100 + mentors.Percent) / 100);
        U.Xp[i] = (int)Math.Min(MaxXp, (long)U.Xp[i] + xp);
    }

    // --- Mentors (the Settlers' Mentors tech) -------------------------------------------------------

    // Where the mentors stood: each living unit that is a form (it evolved from another type) of a player with Mentors,
    // gathered at the start of every tick, after its commands (see Simulation.Step), so the same in every run whoever
    // else asks, and kept in unit order.
    private readonly List<(int Owner, int Id, Fix64 X, int Y, Fix64 Z)> _mentors = new();
    private long _mentorTick = -1;

    /// <summary>
    /// True if unit i would learn from a mentor now: its player has Mentors (<see cref="EconomySystem.Mentors"/>), its type
    /// can still evolve (it has forms), and another living unit of its player that is a form stands within the tech's
    /// radius in columns (and <see cref="CombatSystem.MoraleHeight"/> levels). A veteran does not teach itself.
    /// </summary>
    public bool Mentored(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Hp[i] <= 0 || Def(i).Forms.Count == 0) return false;
        if (Economy.Mentors(u.Owner[i]) is not { } rule) return false;
        if (_mentorTick != _sim.Tick) GatherMentors(); // asked before the tick's step (a test, the game before the first)
        Fix64 range = Fix64.FromInt(rule.Radius);
        foreach (var m in _mentors)
        {
            if (m.Owner != u.Owner[i] || m.Id == u.Id[i] || Math.Abs(u.Y[i] - m.Y) > CombatSystem.MoraleHeight) continue;
            Fix64 dx = u.X[i] - m.X, dz = u.Z[i] - m.Z;
            if (Fix64.Abs(dx) > range || Fix64.Abs(dz) > range) continue;
            if (dx * dx + dz * dz <= range * range) return true;
        }
        return false;
    }

    /// <summary>Gathers where the mentors stand now, for this tick's <see cref="Mentored"/>.</summary>
    internal void GatherMentors()
    {
        _mentorTick = _sim.Tick;
        _mentors.Clear();
        bool any = false;
        for (int p = 0; p < Economy.PlayerCount && !any; p++) any = Economy.Mentors(p) != null;
        if (!any) return;
        var u = U;
        for (int m = 0; m < u.Count; m++)
            if (u.Hp[m] > 0 && Def(m).EvolvesFrom != null && Economy.Mentors(u.Owner[m]) != null)
                _mentors.Add((u.Owner[m], u.Id[m], u.X[m], u.Y[m], u.Z[m]));
    }

    // --- Shared glory (the Settlers' Shared glory tech) ----------------------------------------------

    /// <summary>Kills since the match began that taught the units near the killer under Shared glory.</summary>
    public long GloryKills { get; private set; }

    /// <summary>Experience units earned from their side's kills under Shared glory since the match began (before Mentors).</summary>
    public long GloryXp { get; private set; }

    /// <summary>
    /// The units that would learn from killer k's kill under its owner's Shared glory (<see cref="EconomySystem.Glory"/>),
    /// in unit order: every other living unit of k's owner (not an illusion) whose type can still evolve (it has forms),
    /// within the tech's radius in columns and <see cref="CombatSystem.MoraleHeight"/> levels of the killer. Empty if the
    /// owner has no Shared glory or earns no experience.
    /// </summary>
    public List<int> GloryOf(int k)
    {
        var near = new List<int>();
        var u = U;
        if ((uint)k >= (uint)u.Count) return near;
        int owner = u.Owner[k];
        if (owner >= Simulation.WildPlayer || Rules(owner) == null || Economy.Glory(owner) is not { } rule) return near;
        Fix64 range = Fix64.FromInt(rule.Radius);
        for (int j = 0; j < u.Count; j++)
        {
            if (j == k || u.Owner[j] != owner || u.Hp[j] <= 0 || u.Illusion[j] > 0 || Def(j).Forms.Count == 0) continue;
            if (Math.Abs(u.Y[j] - u.Y[k]) > CombatSystem.MoraleHeight) continue;
            Fix64 dx = u.X[j] - u.X[k], dz = u.Z[j] - u.Z[k];
            if (Fix64.Abs(dx) > range || Fix64.Abs(dz) > range) continue;
            if (dx * dx + dz * dz <= range * range) near.Add(j);
        }
        return near;
    }

    /// <summary>Killer k has just killed an enemy unit: the units near it learn from it (see <see cref="GloryOf"/>).</summary>
    private void ShareGlory(int k)
    {
        if (U.Owner[k] >= Simulation.WildPlayer || Economy.Glory(U.Owner[k]) is not { } rule) return;
        var near = GloryOf(k);
        if (near.Count == 0) return;
        foreach (int j in near) Add(j, rule.Amount);
        GloryKills++;
        GloryXp += (long)rule.Amount * near.Count;
    }

    // --- Heirs of the fallen (the Settlers' Heirs of the fallen tech) -------------------------------

    /// <summary>Fallen units since the match began whose experience passed in part to an heir.</summary>
    public long Bequests { get; private set; }

    /// <summary>Experience passed on to heirs since the match began.</summary>
    public long BequeathedXp { get; private set; }

    /// <summary>
    /// The unit that would take up dying unit d's experience for its owner's Heirs of the fallen
    /// (<see cref="EconomySystem.Heirs"/>), and how much it would gain; (-1, 0) if none would. The heir is the nearest other
    /// living unit of d's owner (not an illusion) whose type can still evolve (it has forms), within the tech's radius in
    /// columns and <see cref="CombatSystem.MoraleHeight"/> levels; ties go to the lowest id. It gains the tech's percent of
    /// d's experience, rounded down. Nothing passes from an illusion or from a unit with no experience.
    /// </summary>
    public (int Heir, int Xp) HeirOf(int d)
    {
        var u = U;
        if ((uint)d >= (uint)u.Count || u.Xp[d] <= 0 || u.Illusion[d] > 0) return (-1, 0);
        int owner = u.Owner[d];
        if (owner >= Simulation.WildPlayer || Rules(owner) == null || Economy.Heirs(owner) is not { } rule) return (-1, 0);
        int xp = (int)((long)u.Xp[d] * rule.Percent / 100);
        if (xp <= 0) return (-1, 0);
        Fix64 range = Fix64.FromInt(rule.Radius), best = Fix64.Zero;
        int heir = -1;
        for (int j = 0; j < u.Count; j++)
        {
            if (j == d || u.Owner[j] != owner || u.Hp[j] <= 0 || u.Illusion[j] > 0 || Def(j).Forms.Count == 0) continue;
            if (Math.Abs(u.Y[j] - u.Y[d]) > CombatSystem.MoraleHeight) continue;
            Fix64 dx = u.X[j] - u.X[d], dz = u.Z[j] - u.Z[d];
            if (Fix64.Abs(dx) > range || Fix64.Abs(dz) > range) continue;
            Fix64 d2 = dx * dx + dz * dz;
            if (d2 > range * range) continue;
            if (heir < 0 || d2 < best || (d2 == best && u.Id[j] < u.Id[heir]))
            {
                heir = j;
                best = d2;
            }
        }
        return heir < 0 ? (-1, 0) : (heir, xp);
    }

    /// <summary>Unit d has just died: its heir takes up part of its experience (see <see cref="HeirOf"/>).</summary>
    internal void Bequeath(int d)
    {
        var (heir, xp) = HeirOf(d);
        if (heir < 0) return;
        U.Xp[heir] = (int)Math.Min(MaxXp, (long)U.Xp[heir] + xp);
        Bequests++;
        BequeathedXp += xp;
    }

    // --- Commands ----------------------------------------------------------------------------------

    /// <summary>The command's units that can take the form do.</summary>
    internal void Apply(EvolveCommand c)
    {
        if (!_sim.Content.TryGetUnit(c.Form, out var form)) return;
        foreach (int i in _sim.OwnedUnits(c))
            if (CanEvolve(i, form)) Evolve(i, form);
    }

    /// <summary>Sets (or clears) the form the player's units of a type take on their own.</summary>
    internal void Apply(AutoEvolveCommand c)
    {
        if (!_sim.Content.TryGetUnit(c.Unit, out var from) || !Economy.HasPlayer(c.PlayerId)) return;
        var player = Economy.Player(c.PlayerId);
        if (c.Form == null)
        {
            player.AutoForm[from.Index] = -1;
            return;
        }
        if (!_sim.Content.TryGetUnit(c.Form, out var form) || form.EvolvesFrom != from || form.FromDen || Rules(c.PlayerId) == null) return;
        if (form.Faction != null && form.Faction != Economy.Faction(c.PlayerId)) return;
        player.AutoForm[from.Index] = form.Index;
    }

    /// <summary>Unit i takes the form (see the class notes); also how a unit takes a den's form (see <see cref="MonsterSystem"/>).</summary>
    internal void Evolve(int i, UnitDef form)
    {
        var u = U;
        var old = Def(i);
        int owner = u.Owner[i];
        long oldMax = Math.Max(1, Economy.MaxHp(owner, old)), newMax = Math.Max(1, Economy.MaxHp(owner, form));
        u.Def[i] = form.Index;
        u.Hp[i] = (int)Math.Clamp(u.Hp[i] * newMax / oldMax, 1, newMax);
        if (old.Role != UnitRole.Worker || form.Role == UnitRole.Worker) return;
        if (u.Job[i] != UnitJob.None)
        {
            u.ClearJob(i);
            u.Order[i] = UnitOrder.Idle;
            u.Blocked[i] = 0;
            u.Field[i] = 0;
        }
        u.CarryAmount[i] = 0;
        u.Auto[i] = u.Held[i] = false;
    }
}
