using System;
using System.Collections.Generic;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// The army's way in by undermining (<see cref="SiegeApproach.Undermine"/>, on top of <c>ArmySystem.Approach.cs</c>): up to
/// <see cref="EconomySystem.GalleryCrew"/> of its sappers dig a mine gallery under the breach (see <see cref="Gallery"/>), prop
/// it, fire the props and bring that stretch of the wall down, while the rest of the army waits <see cref="MineWaitBack"/>
/// columns back from the wall, out from under it. Once the wall is down the siege plan sees the way in and the army pours
/// through. A gallery broken into, flooded or given up is lost; another is tried <see cref="MineAgainSeconds"/> later,
/// <see cref="ArmyMines"/> at most. Left to itself the army mines a thick wall (stone) that is not a gate it has rams for,
/// before it tries ladders (see <see cref="SuitsMine"/>).
/// </summary>
public sealed partial class ArmySystem
{
    /// <summary>Galleries an army may start in one way in, the wait after one is lost, and how far back the rest wait while it is dug.</summary>
    public const int ArmyMines = 2, MineAgainSeconds = 20, MineWaitBack = 9;
    /// <summary>Seconds for the sappers sent to have a gallery to work at before the try counts as lost.</summary>
    private const int MineStartSeconds = 3;

    /// <summary>True if the breach is worth mining under: a thick wall section or tower (a gate is better rammed or hacked).</summary>
    private static bool SuitsMine(Building breach) => breach.Def.Thick && breach.Def.IsRampart;

    /// <summary>The gallery its sappers would dig under the breach (planned, not started), or null if none will do.</summary>
    private Gallery? MineFor(Army a, Building breach) => _sim.Economy.BestGallery(a.Owner, breach, a.PosX, a.PosZ);

    /// <summary>The gallery given up: another may be started from <paramref name="again"/> on.</summary>
    private static void LoseMine(Army a, long again)
    {
        a.Mine = 0;
        a.MineAt = again;
    }

    /// <summary>
    /// The mine under way: sends up to <see cref="EconomySystem.GalleryCrew"/> of its idle sappers at the breach, and keeps
    /// those at work on it out of <paramref name="body"/>. When the gallery ends it is noted: brought down (the siege plan finds
    /// the way in), or lost and another tried later.
    /// </summary>
    private void StepMine(Army a, Building breach, List<int> body)
    {
        var u = U;
        long tick = _sim.Tick;
        var eco = _sim.Economy;
        if (a.Mine > 0)
        {
            var g = eco.GalleryById(a.Mine);
            if (g == null)
            {
                // Over: brought down (the plan will see the way in), or lost.
                if (eco.GalleryEnded(a.Mine) == GalleryEnd.Brought) a.Mine = 0;
                else LoseMine(a, tick + MineAgainSeconds * Tps);
                return;
            }
            body.RemoveAll(i => u.Job[i] == UnitJob.Undermine && u.JobTarget[i] == g.Id);
            if (g.Stage != GalleryStage.Digging) return;
            // Its crew short (killed, or pulled away to fight): idle sappers of the army join it.
            if (eco.Crew(g) < EconomySystem.GalleryCrew && tick % Tps == 0) SendMiners(a, breach, body, EconomySystem.GalleryCrew - eco.Crew(g));
            return;
        }
        body.RemoveAll(i => u.Job[i] == UnitJob.Undermine);
        if (a.Mine < 0)
        {
            // Sappers sent: the gallery they started, or (none after a while) the try lost.
            foreach (var g in eco.Galleries)
                if (g.Owner == a.Owner && (g.Target == breach.Id || eco.GalleryUnder(a.Owner, breach) == g))
                {
                    a.Mine = g.Id;
                    return;
                }
            if (tick - a.MineAt > MineStartSeconds * Tps) LoseMine(a, tick + MineAgainSeconds * Tps);
            return;
        }
        if (a.MinesDug >= ArmyMines || tick < a.MineAt) return;
        if (eco.GalleryUnder(a.Owner, breach) is { } old && old.Stage == GalleryStage.Digging)
        {
            a.Mine = old.Id; // one of its own already there (a player's, or the last siege's): taken up
            return;
        }
        if (MineFor(a, breach) == null) return;
        if (SendMiners(a, breach, body, EconomySystem.GalleryCrew) == 0) return;
        a.Mine = -1;
        a.MineAt = tick;
        a.MinesDug++;
    }

    /// <summary>Sends up to <paramref name="most"/> of the army's sappers nearest the breach to undermine it; how many went.</summary>
    private int SendMiners(Army a, Building breach, List<int> body, int most)
    {
        var u = U;
        int bx = (breach.X + breach.MaxX) / 2, bz = (breach.Z + breach.MaxZ) / 2;
        var free = new List<(long D, int I)>();
        foreach (int i in body)
        {
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Role != UnitRole.Sapper || u.Rout[i] > 0 || u.Job[i] == UnitJob.Undermine) continue;
            free.Add((Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), bx, bz), i));
        }
        free.Sort();
        int n = Math.Min(most, free.Count);
        if (n == 0) return 0;
        var ids = new int[n];
        for (int k = 0; k < n; k++)
        {
            ids[k] = u.Id[free[k].I];
            body.Remove(free[k].I);
        }
        Issue(new UndermineCommand(a.Owner, ids, bx, bz));
        return n;
    }
}
