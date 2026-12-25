using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim;

/// <summary>One player's state at one moment of the match (see <see cref="MatchStats"/>).</summary>
public readonly record struct StatSample(
    long Tick,
    int Workers,
    int Soldiers,
    int Buildings,
    int Stored,
    int Gathered,
    int Spent,
    int Kills,
    int Losses,
    int Techs,
    int Strength = 0);

/// <summary>A town hall that fell (see <see cref="MatchStats.HallFalls"/>): when, whose, who last hit it (-1 if no one), and where its middle stood.</summary>
public readonly record struct HallFall(long Tick, int Owner, int By, int X, int Y, int Z);

/// <summary>What a statistic graph shows (see <see cref="MatchStats.Value"/>).</summary>
public enum StatKind : byte
{
    /// <summary>Soldiers alive: every fighting unit, tamed monsters included.</summary>
    Army,
    /// <summary>Workers alive.</summary>
    Workers,
    /// <summary>Goods gathered from the world so far, all goods together.</summary>
    Gathered,
    /// <summary>Units killed so far (rivals' and monsters).</summary>
    Kills,
    /// <summary>Strength: what the soldiers alive are worth, and a third of what the finished buildings are worth (see <see cref="StatSample.Strength"/>).</summary>
    Strength,
}

/// <summary>
/// Match statistics (issue #388): every <see cref="SampleTicks"/> of match time, and on the tick the match ends, a
/// <see cref="StatSample"/> of each player in the match, plus counts over the whole match of units trained, buildings
/// finished and buildings lost. It only reads the game: nothing it keeps changes what happens, so it is not part of
/// the state hash, and a replay or a saved game played back builds the same statistics again.
/// </summary>
public sealed class MatchStats
{
    /// <summary>Ticks between samples: 30 seconds.</summary>
    public const int SampleTicks = 30 * Simulation.TicksPerSecond;

    private readonly Simulation _sim;
    private readonly List<StatSample>[] _samples = new List<StatSample>[Simulation.WildPlayer];
    private readonly int[] _trained = new int[Simulation.WildPlayer];
    private readonly int[] _built = new int[Simulation.WildPlayer];
    private readonly int[] _lost = new int[Simulation.WildPlayer];
    private readonly List<HallFall> _hallFalls = new();
    private bool _ended;

    public MatchStats(Simulation sim)
    {
        _sim = sim;
        for (int p = 0; p < _samples.Length; p++) _samples[p] = new List<StatSample>();
    }

    /// <summary>The player's samples, oldest first (empty for a player not in the match).</summary>
    public IReadOnlyList<StatSample> Samples(int player) =>
        (uint)player < Simulation.WildPlayer ? _samples[player] : Array.Empty<StatSample>();

    /// <summary>Units the player trained (stepped out of a building) this match.</summary>
    public int Trained(int player) => (uint)player < Simulation.WildPlayer ? _trained[player] : 0;

    /// <summary>Buildings the player finished this match (walls, towers and bridges too).</summary>
    public int Built(int player) => (uint)player < Simulation.WildPlayer ? _built[player] : 0;

    /// <summary>Finished buildings the player lost this match: knocked down, burned, fallen in or captured.</summary>
    public int Lost(int player) => (uint)player < Simulation.WildPlayer ? _lost[player] : 0;

    /// <summary>Every finished town hall that fell this match (knocked down, burned, fallen in or captured), oldest first.</summary>
    public IReadOnlyList<HallFall> HallFalls => _hallFalls;

    /// <summary>The most soldiers the player had at once, by the samples.</summary>
    public int PeakArmy(int player)
    {
        int most = 0;
        foreach (var s in Samples(player)) most = Math.Max(most, s.Soldiers);
        return most;
    }

    /// <summary>What a graph of <paramref name="kind"/> shows for the sample.</summary>
    public static int Value(StatSample s, StatKind kind) => kind switch
    {
        StatKind.Army => s.Soldiers,
        StatKind.Workers => s.Workers,
        StatKind.Gathered => s.Gathered,
        StatKind.Strength => s.Strength,
        _ => s.Kills,
    };

    internal void UnitTrained(int player)
    {
        if ((uint)player < Simulation.WildPlayer) _trained[player]++;
    }

    internal void BuildingFinished(Building b)
    {
        if ((uint)b.Owner < Simulation.WildPlayer) _built[b.Owner]++;
    }

    internal void BuildingLost(Building b)
    {
        if (!b.Active || (uint)b.Owner >= Simulation.WildPlayer) return;
        _lost[b.Owner]++;
        if (b.Def.Kind == BuildingKind.TownHall)
            _hallFalls.Add(new HallFall(_sim.Tick, b.Owner, b.LastHitBy, b.X + b.Def.SizeX / 2, b.Y, b.Z + b.Def.SizeZ / 2));
    }

    /// <summary>After the match system's step: a sample on every <see cref="SampleTicks"/>th tick and on the tick the match ends, then none.</summary>
    internal void Step()
    {
        if (_ended) return;
        bool end = _sim.Match.Over;
        if (!end && _sim.Tick % SampleTicks != 0) return;
        _ended = end;
        foreach (int p in _sim.Match.Players)
        {
            var list = _samples[p];
            if (list.Count > 0 && list[^1].Tick == _sim.Tick) continue;
            list.Add(Take(p));
        }
    }

    /// <summary>The player's state as it stands now.</summary>
    public StatSample Take(int player)
    {
        var u = _sim.Units;
        var content = _sim.Content;
        int workers = 0, soldiers = 0, strength = 0;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != player || u.Hp[i] <= 0 || u.Town[i] != 0 || u.Illusion[i] > 0) continue;
            var def = content.Units[u.Def[i]];
            var role = def.Role;
            if (role == UnitRole.Worker) workers++;
            else if (role is not (UnitRole.Trader or UnitRole.Hauler or UnitRole.Boat))
            {
                soldiers++;
                strength += Worth(def.Cost, def.MaxHp);
            }
        }
        int buildings = 0, town = 0;
        foreach (var b in _sim.Buildings.All)
            if (b.Owner == player && b.Active)
            {
                buildings++;
                town += Worth(b.Def.Cost, 0);
            }
        strength += town / 3;
        var economy = _sim.Economy;
        int stored = 0, gathered = 0, spent = 0;
        foreach (int n in economy.Stockpile(player)) stored += n;
        var pe = economy.Player(player);
        foreach (int n in pe.Gathered) gathered += n;
        foreach (int n in pe.Spent) spent += n;
        int techs = 0;
        foreach (var t in content.Techs)
            if (economy.HasTech(player, t)) techs++;
        return new StatSample(_sim.Tick, workers, soldiers, buildings, stored, gathered, spent,
            _sim.Combat.Kills(player), _sim.Combat.Losses(player), techs, strength);
    }

    /// <summary>What a unit or building is worth to its side's strength: the goods it costs, all together (a unit that costs nothing, such as a tamed monster, half its hit points).</summary>
    private static int Worth(GoodAmount[] cost, int hp)
    {
        int n = 0;
        foreach (var c in cost) n += c.Amount;
        return n > 0 ? n : hp / 2;
    }

    /// <summary>A plain-text table of every player's statistics at their last sample (the match runner's <c>--stats</c>).</summary>
    public string Report()
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("player faction        trained  peak army  kills  losses  gathered  spent  built  lost  techs");
        foreach (int p in _sim.Match.Players)
        {
            var list = _samples[p];
            var last = list.Count > 0 ? list[^1] : Take(p);
            sb.AppendLine(string.Create(ci,
                $"p{p,-5} {_sim.FactionOf(p).Name,-14} {Trained(p),7} {PeakArmy(p),10} {last.Kills,6} {last.Losses,7} {last.Gathered,9} {last.Spent,6} {Built(p),6} {Lost(p),5} {last.Techs,6}"));
        }
        return sb.ToString();
    }
}
