using System;
using System.Collections.Generic;

namespace Rts.Sim.AI;

// Hard fights two rivals at once (issue #614). In a free-for-all a side far ahead sent nearly all it had in one wave
// (a hundred soldiers and more, with a small guard left at home) and called the whole of it home whenever a raid at its
// town outweighed that guard: a third side's party worth a twentieth of the wave walked a host of 158 back across the map,
// and the rival it was about to finish lived on. Now, when the raid would call its wave home, it sends back only a home
// party out of the wave (and those on their way to join it), the nearest to the raid first, until with those at home
// they are worth HomePartyPercent of the raid; the rest of the wave goes on. The whole wave still comes home when the
// party would take more than HomePartyMostPercent of it, or leave it fewer than HardWave soldiers. Soldiers of a home
// party stay at home (they are not sent after the wave) until the town has been quiet for HomePartyCalmTicks.
public sealed partial class AiPlayer
{
    /// <summary>A home party out of the wave is worth, with the soldiers at home, this share (percent) of the raid it is sent back for.</summary>
    public const int HomePartyPercent = 200;

    /// <summary>The whole wave comes home instead when a home party would take more than this share (percent) of it.</summary>
    public const int HomePartyMostPercent = 50;

    /// <summary>Soldiers of a home party are not sent after the wave until the town has seen no enemy for this long (ticks).</summary>
    public const int HomePartyCalmTicks = 30 * Tps;

    // The soldiers of home parties sent back from the wave, kept at home while the town is under attack.
    private readonly List<int> _homeParty = new();
    private int _homeParties;

    /// <summary>How many home parties it has sent back from its waves (see the top of this file).</summary>
    public int HomeParties => _homeParties;

    /// <summary>The soldiers of home parties back from the wave and still kept at home, by id.</summary>
    public IReadOnlyList<int> HomePartyIds => _homeParty;

    /// <summary>
    /// Hard, its wave about to be called home by a raid worth <paramref name="threat"/> at (tx, tz): sends a home party
    /// out of the wave instead if one is enough (see the top of this file), adding it to <paramref name="home"/>. False
    /// if the whole wave is to come home.
    /// </summary>
    private bool SendHomeParty(Simulation sim, List<int> home, int tx, int tz, long threat, Action<Command> issue)
    {
        var u = sim.Units;
        long need = threat * HomePartyPercent / 100 - PowerOf(sim, home);
        if (need <= 0) return false;
        // Those on their way to join the wave first (they are nearer home), then its reserve trailing it (AiPlayer.Reserve.cs),
        // then the wave's own, nearest the raid first.
        var from = new List<int>(_joining);
        from.AddRange(_reserve);
        var wave = new List<int>(_wave);
        wave.Sort((a, b) =>
        {
            int ia = u.IndexOf(a), ib = u.IndexOf(b);
            int c = Dist2(u.X[ia].FloorToInt(), u.Z[ia].FloorToInt(), tx, tz).CompareTo(Dist2(u.X[ib].FloorToInt(), u.Z[ib].FloorToInt(), tx, tz));
            return c != 0 ? c : a.CompareTo(b);
        });
        from.AddRange(wave);
        var party = new List<int>();
        long worth = 0;
        int fromWave = 0;
        foreach (int id in from)
        {
            if (worth >= need && party.Count >= 3) break;
            int i = u.IndexOf(id);
            if (i < 0 || u.Aboard[i] != 0) continue;
            party.Add(id);
            worth += Power(sim.Content.Units[u.Def[i]], u.Hp[i]);
            if (_wave.Contains(id)) fromWave++;
        }
        if (worth < need) return false;
        int left = _wave.Count - fromWave;
        if (fromWave * 100 > _wave.Count * HomePartyMostPercent || left < HardWave) return false;
        foreach (int id in party)
        {
            _wave.Remove(id);
            _joining.Remove(id);
            _reserve.Remove(id);
            if (!_homeParty.Contains(id)) _homeParty.Add(id);
            home.Add(id);
        }
        _waveSize = Math.Max(_wave.Count, _waveSize - fromWave);
        _waveWorth = Math.Max(0, _waveWorth - worth);
        _homeParties++;
        Note(sim, $"sends {party.Count} of its wave home (worth {worth / 1000}k) against soldiers worth {threat / 1000}k at {tx},{tz}; the {_wave.Count} left go on");
        issue(new AttackMoveCommand(Player, party.ToArray(), tx, tz));
        return true;
    }

    /// <summary>The soldiers of home parties stay at home while the town is under attack (see <see cref="HomePartyCalmTicks"/>).</summary>
    private void KeepHomeParty(Simulation sim)
    {
        _homeParty.RemoveAll(id => !sim.Units.Exists(id));
        if (sim.Tick - _alarm > HomePartyCalmTicks) _homeParty.Clear();
    }
}
