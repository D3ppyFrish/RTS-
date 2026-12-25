using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Hero levels and skills (see "Hero levels and skills" in docs/rules.md). A hero (<see cref="UnitDef.Hero"/>) earns
/// renown (<see cref="UnitStore.Renown"/>) from the moment it is a hero: a point for each hit point it takes off an enemy
/// unit, <see cref="RenownPerKill"/> for each enemy unit it kills, and <see cref="RenownPerBuildSecond"/> for each second
/// of building. It starts at level 1 and rises at <see cref="LevelRenown"/> to <see cref="MaxLevel"/>. At each level its
/// type offers two or three skills (<see cref="HeroSkillDef"/>, <c>data/heroskills.json</c>) and the player picks one
/// for good (<see cref="LearnSkillCommand"/>); a level's pick waits until it is made, and levels are picked in order.
/// A player who lets the game choose (<see cref="AutoSkillsCommand"/>; computer players always do) has each pick made
/// for them once a second, weighed by the fight the hero is in (see <see cref="AutoPick"/>).
/// <para>What the skills do is in the combat step: <see cref="CombatSystem"/> asks <see cref="Skill"/> for each kind.</para>
/// </summary>
public sealed class HeroSystem
{
    /// <summary>The highest hero level.</summary>
    public const int MaxLevel = 4;

    /// <summary>The renown each level needs, from level 2.</summary>
    public static readonly int[] LevelRenown = { 150, 400, 800 };

    /// <summary>Renown for each enemy unit a hero kills, on top of the hit points it took off.</summary>
    public const int RenownPerKill = 25;

    /// <summary>Renown for each second a hero spends building (the Master Builder's way to rise).</summary>
    public const int RenownPerBuildSecond = 2;

    /// <summary>The most renown a hero keeps.</summary>
    public const int MaxRenown = 1_000_000;

    /// <summary>Bits a level's skill takes in <see cref="UnitStore.Learned"/>.</summary>
    public const int SlotBits = 10;

    /// <summary>How far (blocks) automation looks round a hero to weigh its pick.</summary>
    public const int LookRadius = 10;

    private readonly Simulation _sim;
    private readonly List<bool> _auto = new();
    private readonly List<Levelled> _levelled = new();

    public HeroSystem(Simulation sim) => _sim = sim;

    private UnitStore U => _sim.Units;
    private UnitDef Def(int i) => _sim.Content.Units[U.Def[i]];

    /// <summary>Skills learned since the match began, by players and by automation.</summary>
    public long SkillsLearned { get; private set; }
    /// <summary>Hero levels reached since the match began.</summary>
    public long LevelsReached { get; private set; }

    /// <summary>A hero that reached a level on a tick: for drawing.</summary>
    public readonly record struct Levelled(long Tick, int Id, int Level);

    /// <summary>The heroes that reached a level in the last few seconds, oldest first (for drawing; not part of the state).</summary>
    public IReadOnlyList<Levelled> Recent => _levelled;

    /// <summary>Ticks a level stays in <see cref="Recent"/>.</summary>
    public const int LevelShown = 3 * Simulation.TicksPerSecond;

    /// <summary>True if unit i is a living hero of a player.</summary>
    public bool IsHero(int i)
    {
        var u = U;
        return (uint)i < (uint)u.Count && u.Owner[i] < Simulation.WildPlayer && u.Illusion[i] == 0 && Def(i).Hero;
    }

    /// <summary>The hero level that this much renown earns: 1 to <see cref="MaxLevel"/>.</summary>
    public static int LevelFor(int renown)
    {
        int level = 1;
        while (level - 1 < LevelRenown.Length && renown >= LevelRenown[level - 1]) level++;
        return level;
    }

    /// <summary>Unit i's hero level: 0 if it is not a hero.</summary>
    public int Level(int i) => IsHero(i) ? LevelFor(U.Renown[i]) : 0;

    /// <summary>The renown unit i needs for its next level, or -1 at the highest (or if it is not a hero).</summary>
    public int NextLevelRenown(int i)
    {
        int level = Level(i);
        return level > 0 && level < MaxLevel ? LevelRenown[level - 1] : -1;
    }

    /// <summary>The skill unit i learned at this level, or null.</summary>
    public HeroSkillDef? LearnedAt(int i, int level)
    {
        if ((uint)i >= (uint)U.Count || level < 2 || level > MaxLevel) return null;
        int slot = (U.Learned[i] >> ((level - 2) * SlotBits)) & ((1 << SlotBits) - 1);
        var skills = _sim.Content.HeroSkills;
        return slot > 0 && slot <= skills.Count ? skills[slot - 1] : null;
    }

    /// <summary>
    /// Unit i's learned skill of this kind, or null: what the combat step asks. A hero learns at most one of each kind
    /// that matters, but if it has two, the later level's.
    /// </summary>
    public HeroSkillDef? Skill(int i, HeroSkillKind kind)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Learned[i] == 0) return null;
        HeroSkillDef? found = null;
        for (int level = 2; level <= MaxLevel; level++)
            if (LearnedAt(i, level) is { } s && s.Kind == kind) found = s;
        return found;
    }

    /// <summary>
    /// The level whose pick unit i waits on: the lowest it has reached with skills offered and none learned, or 0 if it
    /// waits on none.
    /// </summary>
    public int PickLevel(int i)
    {
        int top = Level(i);
        for (int level = 2; level <= top; level++)
            if (LearnedAt(i, level) == null && _sim.Content.SkillsAt(Def(i), level).Count > 0) return level;
        return 0;
    }

    /// <summary>The skills unit i may pick from now, in the data's order: none unless it waits on a pick.</summary>
    public List<HeroSkillDef> Choices(int i)
    {
        int level = PickLevel(i);
        return level > 0 ? _sim.Content.SkillsAt(Def(i), level) : new List<HeroSkillDef>();
    }

    /// <summary>True if the game picks the player's heroes' skills for them.</summary>
    public bool Auto(int player) => player >= 0 && player < _auto.Count && _auto[player];

    // --- Earning ------------------------------------------------------------------------------------

    /// <summary>Unit i took this many hit points off an enemy unit: renown, if it is a hero.</summary>
    internal void Damaged(int i, int taken) => Earn(i, taken);

    /// <summary>Unit i killed an enemy unit: renown, if it is a hero.</summary>
    internal void Killed(int i) => Earn(i, RenownPerKill);

    /// <summary>Unit i spent another second building: renown, if it is a hero.</summary>
    internal void Built(int i) => Earn(i, RenownPerBuildSecond);

    /// <summary>Adds renown to unit i if it is a hero; a hero that reaches a level takes heart and is noted. Only the simulation (and tests) call it.</summary>
    public void Earn(int i, int renown)
    {
        if (renown <= 0 || !IsHero(i)) return;
        var u = U;
        int before = LevelFor(u.Renown[i]);
        u.Renown[i] = (int)Math.Min(MaxRenown, (long)u.Renown[i] + renown);
        int after = LevelFor(u.Renown[i]);
        if (after <= before) return;
        LevelsReached += after - before;
        u.Morale[i] = Math.Max(u.Morale[i], CombatSystem.MaxMorale);
        _levelled.RemoveAll(l => l.Tick < _sim.Tick - LevelShown);
        _levelled.Add(new Levelled(_sim.Tick, u.Id[i], after));
        _sim.Events.HeroLevelled(i, after);
    }

    // --- Picking ------------------------------------------------------------------------------------

    /// <summary>The player's hero learns the skill, if it is one of its choices now.</summary>
    internal void Apply(LearnSkillCommand c)
    {
        int i = U.IndexOf(c.Unit);
        if (i < 0 || U.Owner[i] != c.PlayerId || _sim.Content.HeroSkill(c.Skill) is not { } skill) return;
        if (!Choices(i).Contains(skill)) return;
        Learn(i, skill);
    }

    /// <summary>Turns the game's picking of the player's heroes' skills on or off.</summary>
    internal void Apply(AutoSkillsCommand c)
    {
        if (c.PlayerId < 0 || c.PlayerId >= Simulation.WildPlayer) return;
        while (_auto.Count <= c.PlayerId) _auto.Add(false);
        _auto[c.PlayerId] = c.On;
    }

    private void Learn(int i, HeroSkillDef skill)
    {
        U.Learned[i] |= (skill.Index + 1) << ((skill.Level - 2) * SlotBits);
        SkillsLearned++;
    }

    /// <summary>Once a second, the heroes of players who let the game choose pick what they wait on.</summary>
    public void Step()
    {
        long tick = _sim.Tick;
        if (_levelled.Count > 0 && _levelled[0].Tick < tick - LevelShown) _levelled.RemoveAll(l => l.Tick < tick - LevelShown);
        if (tick % Simulation.TicksPerSecond != 0 || !_auto.Contains(true)) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (!Auto(u.Owner[i])) continue;
            while (PickLevel(i) > 0 && AutoPick(i) is { } skill) Learn(i, skill);
        }
    }

    /// <summary>
    /// The skill automation picks for unit i from its choices now, or null if it has none: each choice weighed by the
    /// fight round the hero (within <see cref="LookRadius"/> blocks and 4 levels). Fighting harder is worth more with
    /// more enemies near, and a finisher most against a few; staying alive is worth more the more the hero is hurt;
    /// leading is worth more with more of its own side near. Ties go to the first in the data.
    /// </summary>
    public HeroSkillDef? AutoPick(int i)
    {
        var choices = Choices(i);
        if (choices.Count == 0) return null;
        var u = U;
        int owner = u.Owner[i], allies = 0, enemies = 0;
        Fix64 r2 = Fix64.FromInt(LookRadius * LookRadius);
        for (int j = 0; j < u.Count; j++)
        {
            if (j == i || u.Hp[j] <= 0 || Math.Abs(u.Y[j] - u.Y[i]) > 4) continue;
            Fix64 dx = u.X[j] - u.X[i], dz = u.Z[j] - u.Z[i];
            if (dx * dx + dz * dz > r2) continue;
            if (u.Owner[j] == owner) allies++;
            else if (_sim.Truces.Hostile(owner, u.Owner[j]) && Def(j).CanAttack) enemies++;
        }
        int max = Math.Max(1, _sim.MaxHpOf(i));
        int hurt = 100 - (int)Math.Clamp((long)u.Hp[i] * 100 / max, 0, 100);
        HeroSkillDef? best = null;
        int bestScore = int.MinValue;
        foreach (var s in choices)
        {
            int score = s.Kind switch
            {
                HeroSkillKind.Strikes => 10 + 4 * Math.Min(enemies, 8),
                HeroSkillKind.Finisher => enemies is > 0 and < 4 ? 24 : 14,
                HeroSkillKind.Dread => 12 + 2 * Math.Min(enemies, 8),
                HeroSkillKind.Lifesteal or HeroSkillKind.SecondWind => 10 + hurt / 2,
                _ => 10 + 2 * Math.Min(allies, 10),
            };
            if (score > bestScore)
            {
                best = s;
                bestScore = score;
            }
        }
        return best;
    }

    /// <summary>True once any player lets the game choose or any skill is learned: only then is this part of the state's hash.</summary>
    public bool Active => SkillsLearned > 0 || _auto.Contains(true);

    public ulong ComputeHash()
    {
        ulong h = 14695981039346656037UL;
        for (int p = 0; p < _auto.Count; p++) h = (h ^ (ulong)(_auto[p] ? p + 1 : 0)) * 1099511628211UL;
        return h ^ (ulong)SkillsLearned * 0x9E3779B97F4A7C15UL;
    }
}
