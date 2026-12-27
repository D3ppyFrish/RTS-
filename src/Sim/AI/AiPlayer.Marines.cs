using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// Marines at the smart levels (see Units/BoatSystem.Grapple.cs and BoatSystem.Fleet.cs): a warship on sea watch with melee
// fighters aboard boards the enemy boats it can take instead of shooting them, and a deck with fighters on it is a deck
// boarders have to fight for. So from Normal up, every MarineLookTicks while no ferry is under way, one of its cruisers
// (schooners, a taken sloop) with nobody aboard and in good repair puts in at the shore by its dock and takes MarinesWanted
// melee soldiers from home aboard (as many as it has seats, and only while at least MarineHomeKeep soldiers stay at home);
// it waits BoardWaitTicks for them, and then goes back to its watch (see AiPlayer.SeaWatch.cs). Marines are not home
// soldiers: no wave or party takes them while they are aboard a boat, or on their way to one.
public sealed partial class AiPlayer
{
    /// <summary>Melee soldiers each of its cruisers takes aboard as marines.</summary>
    public const int MarinesWanted = 2;
    /// <summary>Soldiers that stay at home besides the marines: with fewer it sends none.</summary>
    public const int MarineHomeKeep = 4;
    /// <summary>Ticks between its looks for a cruiser to man.</summary>
    public const int MarineLookTicks = 30 * Tps;

    // The marines (unit ids, in the order they were picked): aboard a boat, or walking aboard one.
    private readonly List<int> _marines = new();
    // The cruiser putting in to take marines aboard (a unit id), or 0; whether they have been sent aboard yet, and when it set out.
    private int _marineShip;
    private bool _marineIn;
    private long _marineSince, _marineNext;

    /// <summary>The cruiser putting in for marines (a unit id), or 0.</summary>
    public int MarineShip => _marineShip;

    /// <summary>Its marines: soldiers aboard its cruisers (or a boat they boarded), or on their way to one.</summary>
    public IReadOnlyList<int> Marines => _marines;

    /// <summary>The smart levels, every army look: manning its cruisers with marines (see the top of this file).</summary>
    private void ManMarines(Simulation sim, List<int> home, int hx, int hz, Action<Command> issue)
    {
        if (!Skilled) return;
        var u = sim.Units;
        // Marines put ashore (or fallen) are home soldiers again; those waiting for their cruiser to put in, or walking
        // aboard it, are not.
        bool waiting = _marineShip != 0 && !_marineIn;
        _marines.RemoveAll(id => u.IndexOf(id) is var i && (i < 0 || u.Owner[i] != Player
            || u.Aboard[i] == 0 && !waiting && !(u.Job[i] == UnitJob.Board && u.JobTarget[i] == _marineShip && _marineShip != 0)));
        home.RemoveAll(_marines.Contains);
        if (_marineShip != 0)
        {
            int s = u.IndexOf(_marineShip);
            if (s < 0 || u.Owner[s] != Player || u.Hp[s] <= 0 || sim.Tick - _marineSince > FerryTicks)
            {
                _marineShip = 0;
                return;
            }
            if (!_marineIn)
            {
                // Putting in at the shore by the dock: out on the water nobody can walk aboard.
                if (u.Order[s] != UnitOrder.Idle) return;
                var crew = new List<int>();
                foreach (int id in _marines)
                    if (u.IndexOf(id) is var i && u.Aboard[i] == 0) crew.Add(id);
                if (crew.Count > 0) issue(new BoardCommand(Player, crew.ToArray(), _marineShip));
                _marineIn = true;
                _marineSince = sim.Tick;
                return;
            }
            foreach (int id in _marines)
                if (u.IndexOf(id) is var i && u.Job[i] == UnitJob.Board && u.JobTarget[i] == _marineShip && sim.Tick - _marineSince <= BoardWaitTicks) return;
            // Those that did not get aboard are home soldiers again; the cruiser goes back to its watch.
            _marines.RemoveAll(id => u.IndexOf(id) is var i && u.Aboard[i] == 0);
            _marineShip = 0;
            _watchLook = 0;
            return;
        }
        if (_ferry != null || sim.Tick < _marineNext) return;
        _marineNext = sim.Tick + MarineLookTicks;

        // The cruiser nearest home with nobody aboard, in good repair and not in a fight.
        int ship = -1;
        long best = long.MaxValue;
        foreach (int id in Own(sim, Cruiser))
        {
            int i = u.IndexOf(id);
            var def = sim.Content.Units[u.Def[i]];
            if (def.Seats == 0 || sim.Boats.Load(i) > 0 || u.Hp[i] * 100 < sim.MaxHpOf(i) * (100 - ShipHurtPercent)) continue;
            if (u.Target[i] != 0 || u.Job[i] == UnitJob.Grapple || sim.Boats.Held(i) || sim.Boats.PullingBack(i)) continue;
            long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz);
            if (d < best) (ship, best) = (i, d);
        }
        if (ship < 0) return;
        int want = Math.Min(MarinesWanted, sim.Content.Units[u.Def[ship]].Seats);
        if (home.Count < want + MarineHomeKeep) return;
        var picks = new List<(long D, int Id)>();
        foreach (int id in home)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Aboard[i] != 0 || u.Rout[i] > 0 || u.Target[i] != 0 || !sim.Boats.IsBoarder(i)) continue;
            var def = sim.Content.Units[u.Def[i]];
            if (def.OneOfAKind || def.Role is UnitRole.Monster or UnitRole.Cavalry || def.SiegeTower) continue;
            picks.Add((Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), hx, hz), id));
        }
        if (picks.Count < want) return;
        picks.Sort();
        for (int k = 0; k < want; k++) _marines.Add(picks[k].Id);
        home.RemoveAll(_marines.Contains);
        _marineShip = u.Id[ship];
        _marineIn = false;
        _marineSince = sim.Tick;
        issue(new MoveCommand(Player, new[] { _marineShip }, hx, hz));
        Note(sim, $"puts in a warship at its dock to take {want} marines aboard");
    }
}
