using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Mine galleries at Hard (see Economy/EconomySystem.Galleries.cs).
// Attacking: a wave within SiegeReach of its target, with sappers that do not burrow, knowing of a thick enemy wall
// section or tower within RamLook, sends up to GalleryCrew of them to undermine the one nearest the wave that a gallery can
// be dug under (MineCommand), and raises no ladder while the gallery is dug; the rest of the wave goes on as it would.
// Once the wall falls the wave walks in through the gap. A gallery lost (broken into, flooded) is tried again after
// MineAgainTicks, MinesPerWave a wave.
// Defending: a gallery dug under a wall of its own that it has heard (a listening post or a unit of its near enough) is
// fought: up to CounterDiggers of its sappers not in a wave dig in to the gallery from inside (a TunnelCommand to its
// nearest dug column under the wall), which spoils it; with no sapper to spare, up to CounterGuards idle soldiers go for
// the mouth if it is seen. Normal and Easy leave galleries to their listening posts' alerts.
public sealed partial class AiPlayer
{
    /// <summary>Galleries a wave digs at most, and the wait after one is lost.</summary>
    public const int MinesPerWave = 2, MineAgainTicks = 20 * Tps;
    /// <summary>Sappers sent to dig into an enemy gallery, and soldiers sent at its mouth when it has none.</summary>
    public const int CounterDiggers = 2, CounterGuards = 4;

    // The wave's gallery (its id; -1 while the sappers were just sent; 0 for none), when it was started, and how many.
    private int _mine;
    private long _mineAt;
    private int _minesDug;
    private readonly List<int> _mineCrew = new();
    // Galleries against it it has sent diggers or guards at, by gallery id, and when.
    private readonly SortedDictionary<int, long> _countered = new();

    /// <summary>The wave's gallery id (0 for none), for the tests.</summary>
    public int WaveMine => _mine > 0 ? _mine : 0;

    /// <summary>Galleries against it it has fought (sent diggers or guards at), for the tests and the match runner.</summary>
    public int Countermines { get; private set; }

    /// <summary>
    /// Hard, a wave setting out: up to <see cref="EconomySystem.GalleryCrew"/> sappers (not burrowers) left at home go with it,
    /// each in place of the soldier last picked (not a machine, a hero or a sapper), so the wave has a crew to undermine a thick
    /// wall (and ladders to raise, and blows that do a building full damage). Picked nearest the target first, the sappers
    /// standing by the town hall were always the ones kept home, and waves met walls they had not seen yet with no crew at all.
    /// The rest stay home to dig in to a rival's mine.
    /// </summary>
    private void TakeMiners(Simulation sim, List<int> home, List<int> wave)
    {
        if (!Hard) return;
        var u = sim.Units;
        bool Miner(int id) => u.IndexOf(id) is var i && i >= 0 && sim.Content.Units[u.Def[i]] is var d && d.Role == UnitRole.Sapper && !Burrows(d);
        int have = wave.FindAll(Miner).Count;
        if (have >= EconomySystem.GalleryCrew) return;
        for (int k = wave.Count; k < home.Count && have < EconomySystem.GalleryCrew; k++)
        {
            int id = home[k];
            if (!Miner(id) || wave.Contains(id)) continue;
            int out_ = wave.FindLastIndex(w => u.IndexOf(w) is var j && j >= 0 && !Miner(w) && !EngineAt(sim, j) && !LeadsWave(sim, j));
            if (out_ < 0) return;
            wave[out_] = id;
            have++;
        }
    }

    /// <summary>A new wave: no gallery yet.</summary>
    private void ResetMines()
    {
        _mine = 0;
        _mineAt = 0;
        _minesDug = 0;
        _mineCrew.Clear();
    }

    /// <summary>
    /// Hard, a wave within <see cref="SiegeReach"/> of its target: undermines a known thick enemy wall near the wave (see the
    /// top of this file). True while its gallery is being dug, so the wave raises no ladder.
    /// </summary>
    private bool Mine(Simulation sim, Foe foe, int cx, int cz, Action<Command> issue)
    {
        if (!Hard) return false;
        var u = sim.Units;
        var eco = sim.Economy;
        _mineCrew.RemoveAll(id => !u.Exists(id) || !_wave.Contains(id) || u.Job[u.IndexOf(id)] != UnitJob.Undermine);
        if (_mine != 0)
        {
            var g = _mine > 0 ? eco.GalleryById(_mine) : null;
            if (_mine < 0)
            {
                foreach (var h in eco.Galleries)
                    if (h.Owner == Player && _mineCrew.Exists(id => u.JobTarget[u.IndexOf(id)] == h.Id)) { _mine = h.Id; g = h; }
                if (g == null)
                {
                    if (sim.Tick - _mineAt > 3 * Tps) { _mine = 0; _mineAt = sim.Tick + MineAgainTicks; }
                    return _mine != 0;
                }
            }
            if (g != null) return true;
            var end = eco.GalleryEnded(_mine);
            Note(sim, end == GalleryEnd.Brought ? "brought the wall down with its mine" : $"lost its mine ({end})");
            _mine = 0;
            _mineCrew.Clear();
            if (end != GalleryEnd.Brought) _mineAt = sim.Tick + MineAgainTicks;
            return false;
        }
        if (_minesDug >= MinesPerWave || sim.Tick < _mineAt) return false;
        var crew = new List<(long D, int Id)>();
        foreach (int id in _wave)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Rout[i] > 0 || Crewed(id)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.Role != UnitRole.Sapper || Burrows(def)) continue;
            crew.Add((Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), cx, cz), id));
        }
        if (crew.Count == 0) return false;
        // The known thick wall nearest the wave that a gallery can be dug under from its side.
        Building? best = null;
        long bestD = long.MaxValue, reach = (long)RamLook * RamLook;
        foreach (var k in _known.Values)
        {
            if (k.Kind is not (BuildingKind.Wall or BuildingKind.Tower) || !Rival(k.Owner)) continue;
            long d = Dist2(k.X, k.Z, cx, cz);
            if (d > reach || d >= bestD) continue;
            if (sim.Buildings.Get(k.Id) is not { } b || b.Owner != k.Owner || !b.Def.Thick || !eco.Underminable(Player, b)) continue;
            if (eco.BestGallery(Player, b, cx, cz) == null) continue;
            (best, bestD) = (b, d);
        }
        if (best == null) return false;
        crew.Sort();
        var send = new int[Math.Min(EconomySystem.GalleryCrew, crew.Count)];
        for (int k = 0; k < send.Length; k++) send[k] = crew[k].Id;
        issue(new UndermineCommand(Player, send, (best.X + best.MaxX) / 2, (best.Z + best.MaxZ) / 2));
        _mineCrew.Clear();
        _mineCrew.AddRange(send);
        _mine = -1;
        _mineAt = sim.Tick;
        _minesDug++;
        Note(sim, $"sends {send.Length} sappers to undermine the wall at {best.X},{best.Z}");
        return true;
    }

    // A gallery against it it is digging in to: its diggers, whether they are on their way to the spot inside or digging in, and since when.
    private sealed class Counter
    {
        public int[] Diggers = Array.Empty<int>();
        public bool Digging;
        public long At;
        public int X, Z;
    }
    private readonly SortedDictionary<int, Counter> _counters = new();

    /// <summary>True if the unit (an id) is one of those sent to dig in to an enemy gallery: its other orders leave it be.</summary>
    private bool CounterDigger(int id)
    {
        foreach (var c in _counters.Values)
            if (Array.IndexOf(c.Diggers, id) >= 0) return true;
        return false;
    }

    /// <summary>Hard: fights the enemy galleries it has heard under its walls (see the top of this file).</summary>
    private void Countermine(Simulation sim, Action<Command> issue)
    {
        if (!Hard) return;
        var eco = sim.Economy;
        if (_counters.Count > 0)
        {
            var gone = new List<int>();
            foreach (var id in _counters.Keys) if (eco.GalleryById(id) == null) gone.Add(id);
            foreach (int id in gone) { _counters.Remove(id); _countered.Remove(id); }
        }
        if (eco.Galleries.Count == 0) return;
        var u = sim.Units;
        foreach (var g in eco.Galleries)
        {
            if (g.Against != Player || g.Stage != GalleryStage.Digging || !g.Heard(Player)) continue;
            // The dug column under the wall nearest its side of it: the last done step under the wall, else the first.
            GalleryStep? aim = null;
            foreach (var s in g.Steps)
                if (s.Under && s.StandX == s.X - g.DirX && s.StandZ == s.Z - g.DirZ && (aim == null || s.Done)) aim = s;
            if (aim == null) continue;
            if (_counters.TryGetValue(g.Id, out var c))
            {
                int alive = 0, lead = -1;
                foreach (int id in c.Diggers)
                    if (u.IndexOf(id) is var i and >= 0 && u.Hp[i] > 0) { alive++; if (lead < 0) lead = i; }
                if (alive == 0 || sim.Tick - c.At > 60 * Tps) { _counters.Remove(g.Id); continue; } // tried again next time
                if (c.Digging) continue;
                int lx = u.X[lead].FloorToInt(), lz = u.Z[lead].FloorToInt();
                if (Math.Abs(lx - c.X) + Math.Abs(lz - c.Z) <= 1 || u.Order[lead] == UnitOrder.Idle && sim.Tick - c.At > 3 * Tps)
                {
                    issue(new TunnelCommand(Player, c.Diggers, aim.X, g.Deep, aim.Z));
                    c.Digging = true;
                    c.At = sim.Tick;
                    Note(sim, $"digs in to the enemy mine under its wall at {aim.X},{aim.Z}");
                }
                continue;
            }
            if (_countered.TryGetValue(g.Id, out long at) && sim.Tick - at < 20 * Tps) continue;
            _countered[g.Id] = sim.Tick;
            // From inside: past the wall's inner face on its side, far enough for the tunnel to get down to the gallery's
            // depth before it is under the wall (a level a column).
            int ix = aim.X, iz = aim.Z;
            for (int k = 0; k < EconomySystem.GalleryThick && sim.Buildings.AtColumn(ix + g.DirX, iz + g.DirZ) is { } on && on.Def.IsRampart; k++)
            { ix += g.DirX; iz += g.DirZ; }
            ix += g.DirX * (EconomySystem.GalleryDepth + 1);
            iz += g.DirZ * (EconomySystem.GalleryDepth + 1);
            var diggers = new List<(long D, int Id)>();
            var guards = new List<(long D, int Id)>();
            for (int i = 0; i < u.Count; i++)
            {
                if (u.Owner[i] != Player || u.Hp[i] <= 0 || u.Rout[i] > 0 || _wave.Contains(u.Id[i])) continue;
                var def = sim.Content.Units[u.Def[i]];
                if (def.Machine || !def.CanAttack && def.Role != UnitRole.Sapper) continue;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), ix, iz);
                if (d > 60L * 60) continue;
                if (def.Role == UnitRole.Sapper) { if (u.Job[i] == UnitJob.None) diggers.Add((d, u.Id[i])); }
                else if (def.Role != UnitRole.Worker && u.Order[i] == UnitOrder.Idle && u.Target[i] == 0) guards.Add((d, u.Id[i]));
            }
            if (diggers.Count > 0)
            {
                diggers.Sort();
                var send = new int[Math.Min(CounterDiggers, diggers.Count)];
                for (int k = 0; k < send.Length; k++) send[k] = diggers[k].Id;
                issue(new MoveCommand(Player, send, ix, iz));
                _counters[g.Id] = new Counter { Diggers = send, At = sim.Tick, X = ix, Z = iz };
                Countermines++;
                Note(sim, $"sends {send.Length} sappers to dig in to the enemy mine under its wall at {aim.X},{aim.Z}");
                continue;
            }
            if (guards.Count > 0 && sim.Vision.Sees(Player, g.MouthX, g.MouthZ))
            {
                guards.Sort();
                var send = new int[Math.Min(CounterGuards, guards.Count)];
                for (int k = 0; k < send.Length; k++) send[k] = guards[k].Id;
                issue(new AttackMoveCommand(Player, send, g.MouthX, g.MouthZ));
                Countermines++;
                Note(sim, $"sends {send.Length} at the mouth of the enemy mine at {g.MouthX},{g.MouthZ}");
            }
        }
    }
}
