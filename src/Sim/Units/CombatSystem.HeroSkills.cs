using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// What heroes' skills do in a fight (see <see cref="HeroSystem"/> and "Hero levels and skills" in docs/rules.md):
/// strikes (a blow or shot that lands also strikes a few enemies beside the struck), finishers (a blow that leaves an
/// enemy low kills it), lifesteal (hit points back from the damage dealt), second wind (hit points and heart back when
/// brought low, now and then), warcry (each kill lifts the hero's side near it and shakes the enemies there), dread (each
/// blow takes morale, as a hornet's sting) and aura (the hero's rally reaches further and gives more).
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Extra enemies struck by heroes' strikes since the match began.</summary>
    public long HeroStrikes { get; private set; }
    /// <summary>Enemies killed outright by heroes' finishers since the match began.</summary>
    public long FinishingBlows { get; private set; }
    /// <summary>Hit points heroes drank back with lifesteal since the match began.</summary>
    public long HeroLifeDrunk { get; private set; }
    /// <summary>Second winds that came to heroes since the match began.</summary>
    public long SecondWinds { get; private set; }
    /// <summary>Warcries heroes raised (kills of a hero with the skill) since the match began.</summary>
    public long Warcries { get; private set; }

    /// <summary>A hero's finishing blow on a tick: who struck whom (unit ids), and where. For drawing; not part of the state.</summary>
    /// <see cref="Boss"/> for a crushing blow on a boss (CombatSystem.Bosses.cs) rather than a kill; <see cref="Duel"/> for a duel's finishing move (CombatSystem.Duels.cs).
    public readonly record struct Finish(long Tick, int Attacker, int Target, Fix64 X, int Y, Fix64 Z, bool Boss = false, bool Duel = false);

    private readonly List<Finish> _finishes = new();
    private readonly List<int> _struck = new();

    /// <summary>The heroes' finishing blows of the last <see cref="ShotTicks"/> ticks, oldest first (for drawing).</summary>
    public IReadOnlyList<Finish> Finishes => _finishes;

    private HeroSkillDef? HeroSkill(int i, HeroSkillKind kind) => U.Learned[i] == 0 ? null : _sim.Heroes.Skill(i, kind);

    /// <summary>
    /// Unit i's blow or shot landed on unit t: with a strikes skill, up to its count of other enemies within its radius
    /// of t (nearest first, ties to the lowest id; none already doomed) are struck too, at its percent of the damage, as
    /// a blast's splash is (no shield stops it). Returns the damage they took, for lifesteal.
    /// </summary>
    private int StrikeAround(int i, UnitDef def, int t)
    {
        if (HeroSkill(i, HeroSkillKind.Strikes) is not { Count: > 0 } s) return 0;
        var u = U;
        Near(u.X[t], u.Y[t], u.Z[t], Fix64.FromInt(Math.Max(1, s.Radius)), 2, u.Owner[i], allies: false, _struck);
        Fix64 tx = u.X[t], tz = u.Z[t];
        _struck.RemoveAll(j => j == t || u.Hp[j] - _pending[j] <= 0 || u.Illusion[j] > 0);
        _struck.Sort((a, b) =>
        {
            Fix64 da = (u.X[a] - tx) * (u.X[a] - tx) + (u.Z[a] - tz) * (u.Z[a] - tz);
            Fix64 db = (u.X[b] - tx) * (u.X[b] - tx) + (u.Z[b] - tz) * (u.Z[b] - tz);
            int c = da.CompareTo(db);
            return c != 0 ? c : u.Id[a].CompareTo(u.Id[b]);
        });
        int dealt = 0, n = 0;
        foreach (int j in _struck)
        {
            if (n++ >= s.Count) break;
            var (part, damage, blocked) = Wound(i, def, j, splash: true, percent: s.Percent);
            dealt += damage;
            HeroStrikes++;
            _shots.Add(new Shot(_sim.Tick, u.Id[i], u.X[i], u.Y[i], u.Z[i], u.X[j], u.Y[j], u.Z[j], def.IsRanged, false,
                part, damage, blocked, Target: u.Id[j]));
        }
        return dealt;
    }

    /// <summary>
    /// The damage of unit i's blow on unit t after a finisher: if the blow leaves t alive at or under the skill's percent
    /// of its hit points, it takes the rest. Heroes, machines and boats are never finished off, and a boss takes a crushing blow instead.
    /// </summary>
    private int FinishOff(int i, int t, int damage)
    {
        if (damage <= 0 || HeroSkill(i, HeroSkillKind.Finisher) is not { } s) return damage;
        var target = Def(t);
        if (target.Hero || target.Machine || target.IsBoat) return damage;
        var u = U;
        int left = u.Hp[t] - _pending[t] - damage;
        // A boss is not finished off: the finisher lands a crushing blow on it instead (CombatSystem.Bosses.cs).
        if (left > 0 && IsBoss(t)) return FinishBoss(i, t, damage, left, s.Percent);
        if (left <= 0 || (long)left * 100 > (long)_sim.MaxHpOf(t) * s.Percent) return damage;
        FinishingBlows++;
        _finishes.Add(new Finish(_sim.Tick, u.Id[i], u.Id[t], u.X[t], u.Y[t], u.Z[t]));
        return damage + left;
    }

    /// <summary>Unit i dealt this much to enemy units with a blow: with lifesteal it gets its share back at once.</summary>
    private void DrinkLife(int i, int dealt)
    {
        if (dealt <= 0 || HeroSkill(i, HeroSkillKind.Lifesteal) is not { } s) return;
        int back = dealt * s.Percent / 100;
        if (back <= 0) return;
        HealHero(i, back);
        HeroLifeDrunk += back;
    }

    /// <summary>After the tick's hits, a hero brought under its second wind's mark (and still standing) gets it, if it is ready.</summary>
    private void CatchBreath(int i)
    {
        var u = U;
        if (HeroSkill(i, HeroSkillKind.SecondWind) is not { } s || u.WindReady[i] > _sim.Tick) return;
        int max = _sim.MaxHpOf(i);
        if ((long)u.Hp[i] * 100 > (long)max * s.Below) return;
        HealHero(i, max * s.Percent / 100);
        u.Morale[i] = Math.Max(u.Morale[i], MaxMorale);
        u.WindReady[i] = _sim.Tick + Math.Max(1, s.Ticks);
        SecondWinds++;
    }

    /// <summary>Heals hero i by this much, mending its wounds, and notes it to be drawn as a heal of its own.</summary>
    private void HealHero(int i, int amount)
    {
        var u = U;
        int max = _sim.MaxHpOf(i), was = u.Hp[i];
        u.Hp[i] = Math.Min(max, u.Hp[i] + amount);
        if (u.Hp[i] == was) return;
        Mend(i, u.Hp[i] - was, u.Hp[i] >= max);
        _heals.Add(new Healing(_sim.Tick, u.Id[i], u.Id[i], u.X[i], u.Y[i], u.Z[i], u.X[i], u.Y[i], u.Z[i], u.Hp[i] - was, u.Hp[i] >= max));
    }

    /// <summary>Hero <paramref name="killer"/> killed an enemy: with a warcry its side near it takes heart and the enemies there lose it.</summary>
    private void RaiseWarcry(int killer)
    {
        if (HeroSkill(killer, HeroSkillKind.Warcry) is not { } s) return;
        var u = U;
        Warcries++;
        Fix64 r = Fix64.FromInt(Math.Max(1, s.Radius));
        Near(u.X[killer], u.Y[killer], u.Z[killer], r, MoraleHeight, u.Owner[killer], allies: true, _struck);
        foreach (int j in _struck) _cheer[j] += s.Amount;
        Near(u.X[killer], u.Y[killer], u.Z[killer], r, MoraleHeight, u.Owner[killer], allies: false, _struck);
        foreach (int j in _struck)
            if (Frightened(j)) _cheer[j] -= s.Amount;
    }

    /// <summary>Morale each blow of unit i's takes with a dread skill, else 0.</summary>
    private int DreadOf(int i) => HeroSkill(i, HeroSkillKind.Dread)?.Amount ?? 0;

    /// <summary>Hero h's rally after an aura skill: the reach and the percent stronger.</summary>
    private (Fix64 Reach, int Percent) AuraOf(int h, UnitDef def)
    {
        if (HeroSkill(h, HeroSkillKind.Aura) is not { } s) return (def.Rally, 0);
        return (def.Rally + Fix64.FromInt(s.Radius), s.Percent);
    }

    private void DropOldFinishes(long tick)
    {
        int old = 0;
        while (old < _finishes.Count && _finishes[old].Tick <= tick - ShotTicks) old++;
        _finishes.RemoveRange(0, old);
    }
}
