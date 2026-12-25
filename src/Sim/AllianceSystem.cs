using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim;

/// <summary>What a player asks of an ally (see <see cref="AllyCallCommand"/>).</summary>
public enum AllyCallKind : byte
{
    /// <summary>Attack the enemy town at the spot with me: gather short of it and strike when I do.</summary>
    Attack,
    /// <summary>Hold the spot: go there and fight whatever comes, for a while.</summary>
    Defend,
    /// <summary>Come and help: my town (the spot) is under attack.</summary>
    Help,
    /// <summary>Send me some of a good (<see cref="AllyCall.Good"/>, <see cref="AllyCall.Amount"/>).</summary>
    Goods,
    /// <summary>No ask, news: I join your attack on the town at the spot (a computer ally that saw your army set out).</summary>
    Join,
    /// <summary>No ask, news: I am coming to help you at the spot (a computer ally that saw your town attacked).</summary>
    Aid,
}

/// <summary>
/// An ally's answer to a call (see <see cref="AllyAnswerCommand"/>): yes and what it does, or no and why. The game shows
/// it with the ally leader's own line for agreeing or refusing.
/// </summary>
public enum AllyReason : byte
{
    /// <summary>Yes: soldiers are on their way (to the spot, or to your town).</summary>
    Coming,
    /// <summary>Yes: they gather short of the town and strike when you do.</summary>
    Gathering,
    /// <summary>Yes: the goods are sent (<see cref="GameEvent.Detail"/> of the gift alert says how many).</summary>
    Sending,
    /// <summary>No: it has too few soldiers to spare beyond its own guard.</summary>
    TooFew,
    /// <summary>No: its own town is under attack.</summary>
    UnderAttack,
    /// <summary>No: its army is out already (on an attack of its own, or helping another).</summary>
    Busy,
    /// <summary>No: its soldiers cannot walk there (across the water, or a long way round).</summary>
    TooFar,
    /// <summary>No: it has none of that good to spare.</summary>
    Short,
    /// <summary>No: this computer player keeps to its own plan (the Classic level answers no calls to arms).</summary>
    OwnPlan,
}

/// <summary>A call from one ally to another (see <see cref="AllianceSystem"/>).</summary>
public sealed class AllyCall
{
    public int Id { get; internal init; }
    public int From { get; internal init; }
    public int To { get; internal init; }
    public AllyCallKind Kind { get; internal init; }
    /// <summary>The spot (column X, Z): the town to attack, the place to hold, the town in need; unused for goods.</summary>
    public int X { get; internal init; }
    public int Z { get; internal init; }
    public Good Good { get; internal init; }
    public int Amount { get; internal init; }
    /// <summary>The tick it was made on.</summary>
    public long Tick { get; internal init; }
    /// <summary>True once the ally has answered (or for news, which needs no answer).</summary>
    public bool Answered { get; internal set; }
    public bool Yes { get; internal set; }
    public AllyReason Reason { get; internal set; }
}

/// <summary>
/// Teams and allies (see "Allies" under Winning and computer players in docs/rules.md). Before the first tick each player
/// can be put on a team (<see cref="SetTeam"/>; by default every player is on a team of their own, a free-for-all). Players
/// on one team are allies: their units, towers and spells never fight each other (<see cref="TruceSystem.Hostile"/>), they
/// share their sight under the fog of war (<see cref="VisionSystem"/>), they cannot agree truces with each other (they need
/// none), and they win together: the match ends once everyone left in it is on one team (<see cref="MatchSystem"/>).
/// <para>
/// Allies talk through calls (<see cref="AllyCallCommand"/>): attack the town at a spot with me, hold a spot, come and help
/// my town, send me some goods. A call to one ally, or to every ally at once, stands for <see cref="CallTicks"/> for an
/// answer (<see cref="AllyAnswerCommand"/>): yes, with what they do, or no and why (<see cref="AllyReason"/>). Computer
/// allies answer their calls themselves (see <c>AI/AiPlayer.Allies.cs</c>) and make their own: help when their town is
/// overrun, and news when they set out on an attack or join one of yours. A person sees every call to them as an alert,
/// and every answer to theirs. Allies can also give each other goods (<see cref="GiftCommand"/>), taken from the giver's
/// storage nearest their town hall and put at once in the storage nearest the other's.
/// </para>
/// </summary>
public sealed class AllianceSystem
{
    /// <summary>How long a call stands for an answer (ticks): 30 seconds.</summary>
    public const int CallTicks = 30 * Simulation.TicksPerSecond;
    /// <summary>How long a call is kept once made (answered or not), for the game to show (ticks): 2 minutes.</summary>
    public const int KeepTicks = 2 * 60 * Simulation.TicksPerSecond;
    /// <summary>The most of one good asked or given at a time.</summary>
    public const int MostGoods = 1000;

    private const int N = Simulation.WildPlayer;
    private readonly Simulation _sim;
    private readonly int[] _team = new int[N];
    private readonly List<AllyCall> _calls = new();
    private int _nextCall = 1;

    public AllianceSystem(Simulation sim)
    {
        _sim = sim;
        for (int p = 0; p < N; p++) _team[p] = p;
    }

    private static bool IsPlayer(int p) => (uint)p < N;

    /// <summary>The player's team: by default their own number (everyone alone).</summary>
    public int Team(int player) => IsPlayer(player) ? _team[player] : -1;

    /// <summary>
    /// Puts the player on a team (0 to <see cref="Simulation.WildPlayer"/> - 1), before the first tick; players on one team
    /// are allies.
    /// </summary>
    public void SetTeam(int player, int team)
    {
        if (!IsPlayer(player) || !IsPlayer(team)) throw new ArgumentOutOfRangeException(nameof(team), "A team is 0 to 6");
        if (_team[player] != team && _sim.Tick != 0) throw new InvalidOperationException("Teams are set before the first tick");
        _team[player] = team;
    }

    /// <summary>True if the two are different players on one team.</summary>
    public bool Allied(int a, int b) => a != b && IsPlayer(a) && IsPlayer(b) && _team[a] == _team[b];

    /// <summary>True if any two players of the match are allies.</summary>
    public bool Any
    {
        get
        {
            var players = _sim.Match.Players;
            for (int i = 0; i < players.Count; i++)
                for (int j = i + 1; j < players.Count; j++)
                    if (Allied(players[i], players[j])) return true;
            return false;
        }
    }

    /// <summary>The player's allies still in the match, in player order.</summary>
    public List<int> AlliesOf(int player)
    {
        var list = new List<int>();
        foreach (int p in _sim.Match.Players)
            if (Allied(player, p) && _sim.Match.InPlay(p)) list.Add(p);
        return list;
    }

    /// <summary>Calls made, answered yes and answered no, goods gifts given and goods given in all, this match (a tally; it changes nothing).</summary>
    public int CallsMade { get; private set; }
    public int Agreed { get; private set; }
    public int Refused { get; private set; }
    public int Gifts { get; private set; }
    public int GoodsGiven { get; private set; }

    /// <summary>The calls made lately (the last <see cref="KeepTicks"/>), oldest first.</summary>
    public IReadOnlyList<AllyCall> Calls => _calls;

    /// <summary>The call with this id, if it is still kept.</summary>
    public AllyCall? Call(int id)
    {
        foreach (var c in _calls)
            if (c.Id == id) return c;
        return null;
    }

    /// <summary>The calls to the player still waiting for their answer, oldest first.</summary>
    public List<AllyCall> Waiting(int player)
    {
        var list = new List<AllyCall>();
        foreach (var c in _calls)
            if (c.To == player && !c.Answered && _sim.Tick - c.Tick < CallTicks) list.Add(c);
        return list;
    }

    /// <summary>The player's latest call of this kind to that ally, if still kept.</summary>
    public AllyCall? Latest(int from, int to, AllyCallKind kind)
    {
        for (int k = _calls.Count - 1; k >= 0; k--)
            if (_calls[k].From == from && _calls[k].To == to && _calls[k].Kind == kind) return _calls[k];
        return null;
    }

    internal void Apply(AllyCallCommand c)
    {
        int from = c.PlayerId;
        if (!IsPlayer(from) || _sim.Match.Over || _sim.Match.Players.Count > 0 && !_sim.Match.InPlay(from)) return;
        if (c.Kind == AllyCallKind.Goods && (c.Amount <= 0 || (uint)c.Good >= Goods.Count)) return;
        if (c.Kind != AllyCallKind.Goods && ((uint)c.X >= (uint)_sim.World.SizeX || (uint)c.Z >= (uint)_sim.World.SizeZ)) return;
        var to = new List<int>();
        if (c.Ally < 0) to.AddRange(AlliesOf(from));
        else if (Allied(from, c.Ally) && (_sim.Match.Players.Count == 0 || _sim.Match.InPlay(c.Ally))) to.Add(c.Ally);
        foreach (int p in to)
        {
            // A new call of the same kind to the same ally takes the place of one still waiting.
            if (Latest(from, p, c.Kind) is { Answered: false } old) old.Answered = true;
            var call = new AllyCall
            {
                Id = _nextCall++, From = from, To = p, Kind = c.Kind, X = c.X, Z = c.Z,
                Good = c.Good, Amount = Math.Min(c.Amount, MostGoods), Tick = _sim.Tick, Answered = c.Kind is AllyCallKind.Join or AllyCallKind.Aid,
            };
            _calls.Add(call);
            CallsMade++;
            _sim.Events.AllyCalled(p, call);
        }
    }

    internal void Apply(AllyAnswerCommand c)
    {
        if (Call(c.Call) is not { } call || call.To != c.PlayerId || call.Answered || _sim.Tick - call.Tick >= CallTicks) return;
        call.Answered = true;
        call.Yes = c.Yes;
        call.Reason = c.Reason;
        if (c.Yes) Agreed++;
        else Refused++;
        _sim.Events.AllyAnswered(call, c.Line);
    }

    internal void Apply(GiftCommand c)
    {
        int from = c.PlayerId, to = c.To;
        if (!Allied(from, to) || c.Amount <= 0 || (uint)c.Good >= Goods.Count || _sim.Match.Over) return;
        if (_sim.Match.Players.Count > 0 && (!_sim.Match.InPlay(from) || !_sim.Match.InPlay(to))) return;
        var economy = _sim.Economy;
        var theirs = economy.TownHall(to);
        if (theirs == null) return;
        var (tx, tz) = ((theirs.X + theirs.MaxX) / 2, (theirs.Z + theirs.MaxZ) / 2);
        var store = economy.NearestStorage(to, tx, tz);
        if (store == null) return;
        var mine = economy.TownHall(from);
        var (mx, mz) = mine != null ? ((mine.X + mine.MaxX) / 2, (mine.Z + mine.MaxZ) / 2) : (tx, tz);
        int given = economy.TakeNear(from, c.Good, Math.Min(c.Amount, MostGoods), mx, mz);
        if (given <= 0) return;
        store.Stock[(int)c.Good] += given;
        Gifts++;
        GoodsGiven += given;
        _sim.Events.GiftReceived(to, from, c.Good, given, store);
    }

    /// <summary>Calls older than <see cref="KeepTicks"/> are forgotten.</summary>
    internal void Step()
    {
        if (_calls.Count == 0) return;
        long now = _sim.Tick;
        int drop = 0;
        while (drop < _calls.Count && now - _calls[drop].Tick >= KeepTicks) drop++;
        if (drop > 0) _calls.RemoveRange(0, drop);
    }

    /// <summary>True once teams were set or a call made: only then is it part of the state hash.</summary>
    public bool Used
    {
        get
        {
            if (_nextCall > 1) return true;
            for (int p = 0; p < N; p++)
                if (_team[p] != p) return true;
            return false;
        }
    }

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        for (int p = 0; p < N; p++) h = (h ^ (ulong)_team[p]) * 0x100000001B3UL;
        foreach (var c in _calls)
            h = (h ^ (ulong)c.Id ^ (ulong)c.To << 20 ^ (c.Answered ? 1UL << 30 : 0) ^ (c.Yes ? 1UL << 31 : 0) ^ (ulong)c.Reason << 32) * 0x100000001B3UL;
        return h ^ (ulong)_nextCall << 40;
    }
}
