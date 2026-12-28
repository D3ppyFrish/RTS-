using System;
using System.Collections.Generic;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Hard against a warlord who hunts it (Units/MonsterSystem.Warlord.cs). A warlord comes back again and again, each time
// readier for the troops that beat him, and for as long as his warband was out against it Hard kept every soldier at
// home (a big raid, see AiPlayer.Raided.cs). His camp's pack is too strong for a hunting party (one sets out only at twice
// a pack's worth), so nothing ever went after him: on one map Hard sent no wave for 17 minutes while he circled, and its
// rival's army grew from 12k to 70k meanwhile. Now:
// - his warband holds its soldiers at home only while he is out hunting it, not while he flees or goes home;
// - once he is beaten off, or back at his camp after hunting it, its wave follows him there when what it can spare
//   outweighs what is left of his pack and his warband by WarlordStrikePercent (the wave a lair's, see StepWave);
// - a foray party, an ambush party or a hunting party for a lair that has never raided it does not leave while its
//   soldiers, those already out on parties counted, are nearly a wave (see SavingForWave): those parties used to go out
//   one after another and keep home under a wave's size for good. Not before its first wave: until then its hunting
//   parties are what clear the lairs round it and find the rival's town.
public sealed partial class AiPlayer
{
    /// <summary>Hard's wave goes for a warlord's camp only when it outweighs his pack and warband there by this share (percent).</summary>
    public const int WarlordStrikePercent = 150;

    /// <summary>A wave at a warlord's camp gives up after this long (a lair's wave gives up after 3 minutes; his camp may be far).</summary>
    public const int WarlordStrikeTicks = 6 * 60 * Tps;

    /// <summary>
    /// Its soldiers are "nearly a wave" when what they can spare is worth this share (percent) of what a wave needs: no
    /// foray, ambush or idle hunting party leaves then (see <see cref="SavingForWave"/>).
    /// </summary>
    public const int SavePercent = 70;

    /// <summary>Waves it has sent at a warlord's camp.</summary>
    public int WarlordStrikes { get; private set; }

    // Set at each gathering (AiPlayer.HardArmy.cs): what it could spare is nearly a wave (see NearWave).
    private bool _nearWave;

    /// <summary>
    /// Hard: true while what it can spare is nearly a wave (see <see cref="SavePercent"/>, <see cref="NearWave"/>): a foray
    /// party, an ambush party or a hunting party for a lair that has never raided it waits.
    /// </summary>
    public bool SavingForWave => Hard && _nearWave;

    /// <summary>
    /// True if all its soldiers but a wave's, those out on parties counted, would spare (beyond the guard) at least
    /// <see cref="SavePercent"/> of a wave: <see cref="LeastHardWave"/> soldiers worth <paramref name="need"/>.
    /// Counting those on parties keeps parties from going out one after another while home never fills up.
    /// </summary>
    private bool NearWave(Simulation sim, long need)
    {
        if (Waves == 0) return false; // its early hunting parties clear the lairs round it and find the rival's town first
        var all = Able(sim);
        all.RemoveAll(_wave.Contains);
        all.RemoveAll(_joining.Contains);
        if (all.Count == 0) return false;
        int guard = Math.Max(LeastGuard, all.Count * HomeGuardPercent(sim, all) / 100);
        int spare = all.Count - guard;
        if (spare * 100 < LeastHardWave * SavePercent) return false;
        long worth = PowerOf(sim, all) * spare / all.Count;
        return worth * 100 >= need * SavePercent;
    }

    /// <summary>True if the lair is a warlord's camp whose warband is out hunting it now (a big raid, see AiPlayer.Raided.cs).</summary>
    private bool HuntedBy(Lair lair) =>
        lair.Monster.Lair?.Warlord != null && !lair.Cleared && lair.Rival == Player && lair.Warlord == WarlordState.Hunting;

    /// <summary>
    /// The warlord's camp its wave would follow him to: one that has hunted it (see <see cref="Raider"/>) and still stands,
    /// whose warlord is beaten off and fleeing, or back at his camp, not out hunting; null if none.
    /// </summary>
    private Lair? WarlordToStrike(Simulation sim)
    {
        foreach (var lair in sim.Monsters.Lairs)
        {
            if (lair.Monster.Lair?.Warlord == null || lair.Cleared || lair.Rival != Player || !Raider(lair)) continue;
            if (lair.Warlord == WarlordState.Hunting || lair.Pack.Count + lair.Band.Count == 0) continue;
            return lair;
        }
        return null;
    }

    /// <summary>What is left of a warlord's pack and warband, together (see <see cref="Power"/>).</summary>
    private static long CampWorth(Simulation sim, Lair lair)
    {
        var all = new List<int>(lair.Pack.Count + lair.Band.Count);
        all.AddRange(lair.Pack);
        foreach (int id in lair.Band)
            if (!all.Contains(id)) all.Add(id);
        return PowerOf(sim, all);
    }

    /// <summary>
    /// Hard, gathering: sends what it can spare of <paramref name="home"/> beyond <paramref name="guard"/> at a beaten-off
    /// warlord's camp (see <see cref="WarlordToStrike"/>) if it outweighs him there; true if it did.
    /// </summary>
    private bool StrikeWarlord(Simulation sim, List<int> home, int guard, Action<Command> issue)
    {
        if (!Hard || _wave.Count > 0 || WarlordToStrike(sim) is not { } lair) return false;
        int spare = home.Count - guard;
        if (spare < LeastHardWave) return false;
        var u = sim.Units;
        var ready = new List<int>(home);
        ready.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || Hurt(sim, i, HealedPercent)));
        if (ready.Count - guard < LeastHardWave) return false;
        SortNearest(sim, ready, lair.X, lair.Z);
        var wave = ready.GetRange(0, ready.Count - guard);
        long mine = PowerOf(sim, wave), camp = CampWorth(sim, lair);
        if (mine * 100 < camp * WarlordStrikePercent) return false;
        _wave.AddRange(wave);
        home.RemoveAll(_wave.Contains);
        _waveBuilding = 0;
        _waveLair = lair.Id;
        _waveSize = wave.Count;
        _waveSent = sim.Tick;
        WarlordStrikes++;
        Note(sim, $"strikes at the {lair.Monster.Name} camp at {lair.X},{lair.Z} with {wave.Count} (worth {mine / 1000}k against {camp / 1000}k), its warlord {(lair.Warlord == WarlordState.Fleeing ? "beaten off" : "back at his camp")}");
        issue(new AttackMoveCommand(Player, wave.ToArray(), lair.X, lair.Z, lair.Y));
        return true;
    }
}
