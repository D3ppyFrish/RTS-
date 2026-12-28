namespace Rts.Sim.Units;

/// <summary>
/// A gale's wind and the shots that fly in it (see "Day, night and weather" in docs/rules.md and <see cref="Conditions.Wind"/>):
/// a ranged shot at a unit with the wind behind it strikes <see cref="Conditions.TailwindDamage"/> percent harder, one into
/// the wind misses <see cref="Conditions.GaleMiss"/> percent more often. A player's archers weigh it when they pick their
/// targets on their own (battle sense): an enemy they would shoot with the wind counts as nearer
/// (<see cref="DownwindWeight"/>), one they would shoot into it as further (<see cref="UpwindWeight"/>), so they turn on
/// the enemy the wind carries their shots to. Nothing to keep: all from the tick's state.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Battle sense weight (percent of the squared distance) of an enemy a shooter would shoot with a gale behind it.</summary>
    public const int DownwindWeight = 60;

    /// <summary>Battle sense weight of an enemy a shooter would shoot into a gale.</summary>
    public const int UpwindWeight = 160;

    /// <summary>How unit i's shot at unit t flies in the wind: 1 with a gale behind it, -1 into it, 0 across it or no gale.</summary>
    private int WindOn(int i, int t)
    {
        var cond = _sim.Conditions;
        if (!cond.Windy) return 0;
        var u = U;
        return cond.Wind(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), u.X[t].FloorToInt(), u.Z[t].FloorToInt());
    }

    /// <summary>Percent of the damage of unit i's ranged shot at unit t: <see cref="Conditions.TailwindDamage"/> more with a gale behind it.</summary>
    private int TailwindPercent(UnitDef def, int wind) => def.IsRanged && wind > 0 ? 100 + Conditions.TailwindDamage : 100;

    /// <summary>Battle sense weight (percent) of enemy j for shooter i in a gale; 100 with no gale or for melee.</summary>
    private int WindWeight(int i, UnitDef def, int j)
    {
        if (!def.IsRanged) return 100;
        int wind = WindOn(i, j);
        return wind > 0 ? DownwindWeight : wind < 0 ? UpwindWeight : 100;
    }

    /// <summary>Shots that flew with a gale behind them since the match began.</summary>
    public long TailwindShots { get; private set; }

    /// <summary>Shots that flew into a gale since the match began.</summary>
    public long HeadwindShots { get; private set; }

    private void CountWind(int wind)
    {
        if (wind > 0) TailwindShots++;
        else if (wind < 0) HeadwindShots++;
    }
}
