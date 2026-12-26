using System;
using System.Collections.Generic;

namespace Rts.Sim.Content;

/// <summary>
/// How a computer player's leader plays (see <c>AI/AiPlayer.Leader.cs</c> and "Leaders" under "Winning and computer
/// players" in docs/rules.md). A temperament changes when and how it fights, never what it is given: every one plays
/// with the same town, prices and sight as its level always does.
/// </summary>
public enum Temperament : byte
{
    /// <summary>Plays as its level always has; its armies pick their battle plan by the enemy alone.</summary>
    Steady,
    /// <summary>Harasses early: smaller, earlier waves, foray parties at outlying buildings from early on, aggressive armies.</summary>
    Raider,
    /// <summary>Turtles: walls its town whatever its faction, keeps a bigger guard, goes for its great work early, attacks late and big.</summary>
    Builder,
    /// <summary>Strikes when the enemy is busy elsewhere: it waits for their army to be seen away from the town it goes for, then attacks with less.</summary>
    Schemer,
}

/// <summary>When a leader says something to its rivals (see <see cref="LeaderDef.Lines"/>).</summary>
public enum LeaderMoment : byte
{
    /// <summary>Early in the match.</summary>
    Greeting,
    /// <summary>A wave or joint attack of its sets out.</summary>
    Attack,
    /// <summary>A foray party of its sets out at an outlying building.</summary>
    Raid,
    /// <summary>A wave or joint attack of its is beaten.</summary>
    Beaten,
    /// <summary>Its town is attacked.</summary>
    Defend,
    /// <summary>It brought down a rival's town hall.</summary>
    Triumph,
    /// <summary>It lost a town hall and fights on.</summary>
    Losing,
    /// <summary>It learned one of a rival's habits (see <c>Units/ArmySystem.Lessons.cs</c>): an ambush met twice, the side raids come from, the troops that keep killing its soldiers.</summary>
    Learned,
    /// <summary>It says yes to an ally's call (see <see cref="AllianceSystem"/>); said to that ally alone, with the answer.</summary>
    Agree,
    /// <summary>It says no to an ally's call; the game adds why (<see cref="AllyReason"/>).</summary>
    Refuse,
    /// <summary>It calls its allies to help its town; shown to them with the call.</summary>
    Plea,
    /// <summary>It is far ahead and makes its final push to finish the match (Hard, see <c>AI/AiPlayer.FinalPush.cs</c>).</summary>
    Push,
}

/// <summary>A thing a leader says, and when.</summary>
public sealed record LeaderLine(LeaderMoment When, string Text);

/// <summary>
/// A named leader for a computer player (<c>data/leaders.json</c>): who they are, their temperament, and what they say. The
/// start screen picks one for each computer rival (or leaves it to chance), the computer player plays by its temperament,
/// and its lines reach the other players as alerts (see <see cref="LeaderSystem"/>).
/// </summary>
public sealed class LeaderDef
{
    /// <summary>Position in <see cref="ContentDb.Leaders"/>.</summary>
    public int Index { get; internal set; }
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>What they are called besides their name ("the Ember Fox").</summary>
    public string Title { get; init; } = "";
    public Temperament Temperament { get; init; }
    /// <summary>A line on how they play, for the start screen.</summary>
    public string Description { get; init; } = "";
    /// <summary>Everything they say, in the data's order (a <see cref="LeaderSaysCommand"/> names one by its index here).</summary>
    public IReadOnlyList<LeaderLine> Lines { get; init; } = Array.Empty<LeaderLine>();

    /// <summary>Name and title together ("Vessa Quickbrand, the Ember Fox").</summary>
    public string FullName => Title.Length > 0 ? $"{Name}, {Title}" : Name;

    /// <summary>The indexes into <see cref="Lines"/> of the lines said at <paramref name="when"/>, in order.</summary>
    public List<int> LinesAt(LeaderMoment when)
    {
        var list = new List<int>();
        for (int i = 0; i < Lines.Count; i++)
            if (Lines[i].When == when) list.Add(i);
        return list;
    }
}
