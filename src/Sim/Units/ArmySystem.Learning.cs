using System;
using System.Collections.Generic;
using Rts.Sim.Content;

namespace Rts.Sim.Units;

/// <summary>
/// Learning from past battles (see "Learning from past battles" under Armies in docs/rules.md): an army of a player's
/// that learns (<see cref="Army.Learns"/>, on for a new army) fights each rival the way its side's losses to that rival
/// taught. The lesson is the rival's bane (<see cref="Bane"/>, ArmySystem.Lessons.cs): the kind of their troops that did
/// most of the killing among the player's soldiers, as the side remembers it (only what it saw, fading). Facing that rival
/// (the one with most weight among the enemy it sees, or the owner of the town it attacks) it meets that kind sooner than
/// adapting alone would (ArmySystem.Tactics.cs): it rushes archers at <see cref="LessonRushPercent"/> of the enemy rather
/// than <see cref="RushPercent"/>, braces for riders at <see cref="LessonBracePercent"/>, keeps its archers away from slow
/// foot at <see cref="LessonKitePercent"/>, and against mages or engines goes spread out before any is in sight. A counter
/// army that learns counts the soldiers lost to each rival's bane as met, so it trains against the bane even once it is
/// out of sight. The player's own battle plan comes first (a rule that forces a tactic, or keeps one off, wins), the
/// lessons work only through adapting (an army with fixed tactics fights as before), and the player can turn learning off
/// for an army (<see cref="ArmyLearnCommand"/>). The player is told once for each rival and lesson when an army first
/// fights that way (<see cref="GameEventKind.ArmyUsesLesson"/>), and the army panel says what it learned and why. Like
/// the rest, it acts only through the commands a player could give. All numbers are first guesses.
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>The share (percent) of the enemy weight that is ranged at which an army that learned their archers are its bane rushes them.</summary>
    public const int LessonRushPercent = 35;

    /// <summary>The share (percent) of the enemy weight in riders at which an army that learned their riders are its bane braces.</summary>
    public const int LessonBracePercent = 15;

    /// <summary>The share (percent) of the enemy weight in area attackers at which an army that learned their mages or engines are its bane spreads.</summary>
    public const int LessonSpreadPercent = 10;

    /// <summary>The share (percent) of the enemy weight in slow melee at which an army that learned their foot are its bane keeps its archers away.</summary>
    public const int LessonKitePercent = 40;

    /// <summary>True if <paramref name="part"/> is at least <paramref name="percent"/> of <paramref name="total"/>.</summary>
    private static bool Holds(long part, long total, int percent) => part > 0 && part * 100 >= total * percent;

    /// <summary>True if a lesson about troops of this role changes how an army fights.</summary>
    public static bool Teaches(UnitRole role) => role is UnitRole.Ranged or UnitRole.Cavalry or UnitRole.Caster or UnitRole.Siege
        or UnitRole.LineInfantry or UnitRole.HeavyInfantry;

    /// <summary>Turns learning from past battles on or off for the player's army; off, it forgets the lesson it was using.</summary>
    internal void Apply(ArmyLearnCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        a.Learns = c.On;
        if (!c.On)
        {
            a.Learned = ArmyTactic.None;
            a.LessonFoe = UnitRole.Worker;
        }
    }

    /// <summary>
    /// The rival the army faces now: the player with the most weight among the enemy it sees (<see cref="EnemyMix.Lead"/>),
    /// or with none in sight the hostile owner of the building it attacks; -1 for none.
    /// </summary>
    private int RivalFaced(Army a, EnemyMix mix)
    {
        if (mix.Lead >= 0) return mix.Lead;
        if (a.Goal == ArmyGoal.AttackTown && a.Target != 0 && _sim.Buildings.Get(a.Target) is { } b
            && APlayer(b.Owner) && b.Owner != a.Owner && _sim.Truces.Hostile(a.Owner, b.Owner)) return b.Owner;
        return -1;
    }

    /// <summary>
    /// The kind of troops the army has learned to meet sooner against the rival it faces (that rival's bane, if a lesson
    /// about it changes how an army fights), or null: none learned, learning off for the army or the match.
    /// Notes the rival in <see cref="Army.Facing"/>.
    /// </summary>
    private UnitRole? LessonFoeFor(Army a, EnemyMix mix)
    {
        a.Facing = RivalFaced(a, mix);
        if (!Learns || !a.Learns || a.Facing < 0) return null;
        return Bane(a.Owner, a.Facing) is { } bane && Teaches(bane) ? bane : null;
    }

    /// <summary>
    /// Notes what the army learned and fights with because of it (<paramref name="learned"/>: the tactics only the lesson
    /// brought on), and tells the player the first time an army acts on a lesson about a rival.
    /// </summary>
    private void UseLesson(Army a, UnitRole? foe, ArmyTactic learned)
    {
        a.LessonFoe = foe ?? UnitRole.Worker;
        a.Learned = foe == null ? ArmyTactic.None : learned;
        if (a.Learned == ArmyTactic.None || foe == null) return;
        int key = a.Facing << 8 | (int)foe.Value;
        if (key == a.ToldLesson) return;
        a.ToldLesson = key;
        _sim.Events.ArmyUsesLesson(a.Owner, a.Id, a.PosX, a.PosZ, a.Facing, foe.Value, BaneLosses(a.Owner, a.Facing, foe.Value));
    }

    /// <summary>How many of the player's soldiers troops of <paramref name="role"/> of <paramref name="rival"/>'s killed, as remembered (fading).</summary>
    public int BaneLosses(int player, int rival, UnitRole role) =>
        APlayer(rival) && _lessons.TryGetValue(player, out var l) ? l.Banes[rival, (int)role] / 2 : 0;

    /// <summary>
    /// What a counter army weighs in what to train against (ArmySystem.Counter.cs): the enemies its player has seen lately,
    /// and, if it learns, the soldiers lost to each hostile rival's bane.
    /// </summary>
    public int[] CounterSeen(Army a)
    {
        var seen = Seen(a.Owner);
        if (!Learns || !a.Learns) return seen;
        for (int r = 0; r < Simulation.WildPlayer; r++)
        {
            if (r == a.Owner || !_sim.Truces.Hostile(a.Owner, r) || Bane(a.Owner, r) is not { } bane) continue;
            seen[(int)bane] += BaneLosses(a.Owner, r, bane);
        }
        return seen;
    }

    /// <summary>
    /// For test mode, tests and scripted screenshots: the player's side remembers <paramref name="losses"/> more of its
    /// soldiers killed by <paramref name="rival"/>'s troops of <paramref name="role"/>, as if it had seen them fall.
    /// </summary>
    public void Teach(int player, int rival, UnitRole role, int losses)
    {
        if (!APlayer(player) || !APlayer(rival) || player == rival || losses <= 0) return;
        var l = LessonsOf(player);
        l.Banes[rival, (int)role] += losses * 2;
        if (Bane(player, rival) is { } bane && l.ToldBane[rival] != (int)bane)
        {
            l.ToldBane[rival] = (int)bane;
            var hall = FirstHall(player);
            _sim.Events.ArmyLearned(player, rival, ArmyLesson.Bane, hall.X, hall.Z, (int)bane);
        }
    }

    /// <summary>Where the player's first town hall stands (for news with no place of its own), or (0, 0).</summary>
    private (int X, int Z) FirstHall(int player)
    {
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == player && b.Def.Kind == Economy.BuildingKind.TownHall) return Centre(b);
        return (0, 0);
    }

    /// <summary>What an army that learned troops of this role are its bane does about them, in plain words.</summary>
    public static string LessonDoes(UnitRole role) => role switch
    {
        UnitRole.Ranged => "it closes on their archers sooner",
        UnitRole.Cavalry => "it braces for their riders' charge sooner",
        UnitRole.Caster => "it goes spread out against them, before their casters are in sight",
        UnitRole.Siege => "it goes spread out against them, before their engines are in sight",
        UnitRole.LineInfantry or UnitRole.HeavyInfantry => "its archers keep out of their reach sooner",
        _ => "it watches for them",
    };

    /// <summary>"The Orcs'", "Clan Kage's": the rival's faction, owning.</summary>
    public string Possessive(int player)
    {
        string name = _sim.FactionOf(player).Name;
        return name.EndsWith('s') ? $"the {name}'" : $"{name}'s";
    }

    /// <summary>
    /// What the army panel says about what the army learned, in plain words, or null with nothing learned to say:
    /// "Learned: the Orcs' riders killed 9 of yours, so it braces for their riders' charge sooner (doing so now)".
    /// </summary>
    public string? LearningText(Army a)
    {
        if (!Learns) return null;
        var lines = new List<string>();
        for (int r = 0; r < Simulation.WildPlayer; r++)
        {
            if (r == a.Owner || !_sim.Truces.Hostile(a.Owner, r) || Bane(a.Owner, r) is not { } bane || !Teaches(bane)) continue;
            int n = BaneLosses(a.Owner, r, bane);
            string what = $"{Possessive(r)} {FoeWord(bane)} killed {n} of yours";
            if (!a.Learns) lines.Add($"{what} (lessons off: it fights them as any other)");
            else if (r == a.Facing && a.Learned != ArmyTactic.None) lines.Add($"{what}, so {LessonDoes(bane)} (doing so now)");
            else lines.Add($"{what}, so {LessonDoes(bane)}");
        }
        if (lines.Count == 0) return null;
        return "Learned: " + string.Join("; ", lines);
    }
}
