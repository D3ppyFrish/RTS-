using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.AI;

// The lost bands camped out in the wild (see BandSystem), at the smart levels (Easy and up). Once it has seen a band's
// camp within HuntReach of its town hall, off the corrupted ground, with no rival soldier it sees within ItemDanger
// columns of it, and room in its houses for the whole band, it sends one unit from home that can talk to it (its
// nearest that is not hurt) to talk it round. One unit is out on a band at a time, and is left out of the army while it
// is (see BandStep). One that has not brought the band in within ItemGiveUpTicks (or dies, or stops) gives up, and that
// band is left alone for ShunTicks. A band that joins someone else, or for which it no longer has room, ends the errand.
public sealed partial class AiPlayer
{
    // The unit out on a band (0 if none), the band (index), and when it was sent.
    private int _bandRunner, _band = -1;
    private long _bandSent;
    // Bands left alone after a unit gave up on one, until when; in the order they were left.
    private readonly List<(int Band, long Until)> _bandShunned = new();
    // The bands whose camps it has seen, by index.
    private readonly SortedSet<int> _bandsSeen = new();

    /// <summary>The unit it sent to talk a lost band round (0 if none is out).</summary>
    public int BandRunner => _bandRunner;
    /// <summary>The lost band (index) its unit is out on, or -1.</summary>
    public int BandSought => _bandRunner != 0 ? _band : -1;
    /// <summary>Lost bands that joined it.</summary>
    public int BandsWelcomed { get; private set; }

    /// <summary>
    /// The unit on a lost band, after the dropped items: while it is out it is taken out of <paramref name="home"/>;
    /// with none out, it sends one to the band it wants (see the notes at the top).
    /// </summary>
    private void BandStep(Simulation sim, Building hall, List<int> home, Action<Command> issue)
    {
        if (!Smart || sim.Bands.Bands.Count == 0) return;
        var u = sim.Units;
        _bandShunned.RemoveAll(s => sim.Tick >= s.Until);
        if (_bandRunner != 0)
        {
            var band = sim.Bands.Bands[_band];
            int i = u.IndexOf(_bandRunner);
            if (band.Joined)
            {
                if (band.JoinedBy == Player) { BandsWelcomed++; Note(sim, $"{band.Def.Name} join it"); }
                else Note(sim, $"{band.Def.Name} joined someone else");
                EndBand(sim, shun: false);
                return;
            }
            if (i < 0 || !sim.Bands.CanTalk(i) || !sim.Bands.HasRoom(Player, band))
            {
                Note(sim, $"its unit on {band.Def.Name} stops short");
                EndBand(sim, shun: true);
                return;
            }
            home.Remove(_bandRunner);
            if (sim.Tick - _bandSent > ItemGiveUpTicks)
            {
                Note(sim, $"its unit gives up on {band.Def.Name}");
                EndBand(sim, shun: true);
                return;
            }
            // Stopped, or taken up with something else on the way: on to the band again.
            if (sim.Bands.Talking(_bandRunner) != _band) issue(new WelcomeBandCommand(Player, [_bandRunner], _band));
            return;
        }

        var (hx, hz) = Middle(hall);
        LostBand? best = null;
        int runner = 0;
        long bestD = long.MaxValue;
        foreach (var band in sim.Bands.Bands)
        {
            if (!WantsBand(sim, band, hx, hz)) continue;
            foreach (int id in home)
            {
                int i = u.IndexOf(id);
                if (i < 0 || _mending.Contains(id) || !sim.Bands.CanTalk(i) || Hurt(sim, i, HealedPercent)) continue;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), band.X, band.Z);
                if (d < bestD || (d == bestD && id < runner)) (bestD, best, runner) = (d, band, id);
            }
        }
        if (best == null) return;
        _bandRunner = runner;
        _band = best.Index;
        _bandSent = sim.Tick;
        home.Remove(runner);
        issue(new WelcomeBandCommand(Player, [runner], best.Index));
        Note(sim, $"sends a {UnitName(sim, u.IndexOf(runner))} to talk {best.Def.Name} round at {best.X},{best.Z}");
    }

    /// <summary>Notes the lost bands' camps it sees now, so that it knows of them once they are out of sight.</summary>
    private void SeeBands(Simulation sim)
    {
        foreach (var b in sim.Bands.Bands)
            if (!b.Joined && !_bandsSeen.Contains(b.Index) && sim.Vision.Sees(Player, b.X, b.Z)) _bandsSeen.Add(b.Index);
    }

    /// <summary>
    /// True if it wants the band now: still waiting, its camp seen, within <see cref="HuntReach"/> of its town hall at
    /// (hx, hz), off the corrupted ground, with no rival soldier it sees within <see cref="ItemDanger"/>, room for all
    /// of it, and not shunned.
    /// </summary>
    private bool WantsBand(Simulation sim, LostBand band, int hx, int hz)
    {
        if (band.Joined || !_bandsSeen.Contains(band.Index)) return false;
        foreach (var s in _bandShunned)
            if (s.Band == band.Index) return false;
        if (Dist2(hx, hz, band.X, band.Z) > (long)HuntReach * HuntReach || KeepsOff(sim, band.X, band.Z)) return false;
        if (!sim.Bands.HasRoom(Player, band)) return false;
        return NearestEnemy(sim, band.X, band.Z, ItemDanger, soldiersOnly: true) < 0;
    }

    /// <summary>The unit on a band is done; with <paramref name="shun"/>, that band is left alone for <see cref="ShunTicks"/>.</summary>
    private void EndBand(Simulation sim, bool shun)
    {
        if (shun) _bandShunned.Add((_band, sim.Tick + ShunTicks));
        _bandRunner = 0;
        _band = -1;
    }
}
