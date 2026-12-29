using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Sim.AI;

// The reserve (Hard; issue #681, see "Reserve" under Winning and computer players in docs/rules.md): a single wave (one not split
// into a joint attack, walking to a town it knows of) holds back ReservePercent of its soldiers, its fastest that are not machines
// or heroes. They follow the wave ReserveTrail columns behind it, on the way it came. When the wave's fight turns against it, the
// wave calls for help (AiPlayer.Relief.cs) and the reserve is the first sent: formed into an army, it comes round the enemy's
// flank or rear and falls on them, and the side it falls on hears the horn and sees it coming as for any relief. If the wave wins
// on its own (it is at the town with no rival soldier round it), the reserve joins it; if the reserve is set upon on its way by
// more than it can take, it runs to the wave; and when the wave is over, it comes home. It is there to be seen: a person who
// spots it trailing can pick it off or screen it before it gets to strike.
public sealed partial class AiPlayer
{
    /// <summary>Hard: the share (percent) of a single wave it holds back as its reserve, and the fewest soldiers that makes one.</summary>
    public const int ReservePercent = 22, LeastReserve = 3;

    /// <summary>Hard: a single wave of at least this many soldiers (a big one, as big as a joint attack takes) holds a reserve back.</summary>
    public const int ReserveFrom = 16;

    /// <summary>How far (columns) behind the wave's middle the reserve follows it.</summary>
    public const int ReserveTrail = 30;

    /// <summary>
    /// Hard: the reserve also goes in once what it follows, within <see cref="ReserveNear"/> columns of the building it was
    /// sent at, is worn down below this share (percent) of the most it has weighed: a wave bleeding under towers and walls, or
    /// to shooters it cannot see, never meets the even fight that would call it, and would die short of it.
    /// </summary>
    public const int ReserveWornPercent = 75, ReserveNear = 100;

    /// <summary>
    /// Hard: a wave with its reserve behind it calls on it as soon as the rival soldiers it is at grips with weigh this share
    /// (percent) of it, a real fight though it is winning (other groups call at <see cref="CallPercent"/>): the reserve is held
    /// back to fall on the enemy's flank once they are drawn into the fight, not to wait until the wave is in trouble (at 100%
    /// it hardly ever went, and the wave fought short of it). It goes if the wave (worn down until it gets there) and it
    /// together would weigh <see cref="ReserveMatchPercent"/> of the enemy. A wave so outweighed that it falls back
    /// (<see cref="LosingPercent"/>) does not call: its reserve comes home with it.
    /// </summary>
    public const int ReserveCallPercent = 40, ReserveMatchPercent = 75;

    /// <summary>The reserve's soldiers, by id (empty with no reserve out).</summary>
    private readonly List<int> _reserve = new();

    // Where the wave it trails was going when it set out (for the way it came), and how many reserves it has held back.
    private (int X, int Z) _reserveGoal;
    private int _reserveFor; // the building (id) the wave it follows was sent at
    private long _reservePeak; // the most what it follows has weighed since it set out
    private bool _reserveWorn; // what it follows is worn down near the building (ReserveWornPercent): it calls on the reserve
    private (int X, int Z) _reserveAt; // where that building is, for that call

    /// <summary>Hard: the soldiers of the reserve following its wave, by id.</summary>
    public IReadOnlyList<int> ReserveIds => _reserve;

    /// <summary>How many of its waves have held a reserve back.</summary>
    public int Reserves { get; private set; }

    /// <summary>
    /// Hard: takes the reserve out of a single <paramref name="wave"/> about to set out for (gx, gz) (a building it knows of), unless it is too small, its final push (which holds nothing back), or must go by ship. Those taken are left out of <paramref name="wave"/>; how many.
    /// </summary>
    private int HoldReserve(Simulation sim, List<int> wave, int gx, int gz, int building)
    {
        // Not for a wave sent to where it guesses their town is: tried, Hard's first waves on the default map are of that kind,
        // and without a fifth of them they were beaten at the town they found (the reserve never called, the blows that wore
        // them down coming from towers and walls): Hard won one match of the 20-seed check fewer.
        if (!Hard || Pushing || building == 0 || wave.Count < ReserveFrom) return 0;
        var u = sim.Units;
        var (cx, cz) = Centroid(sim, wave);
        if (ByLandFar(sim, sim.Walkable.NearestNode(cx, cz, -1), gx, gz)) return 0; // across the water: the wave goes as one
        var pick = wave.FindAll(id => u.IndexOf(id) is var i && i >= 0 && !EngineAt(sim, i) && !LeadsWave(sim, i));
        // Its fastest first (horsemen come round a flank soonest), ties to the lower id.
        pick.Sort((a, b) =>
        {
            var sa = sim.Content.Units[u.Def[u.IndexOf(a)]].Speed;
            var sb = sim.Content.Units[u.Def[u.IndexOf(b)]].Speed;
            return sa != sb ? sb.CompareTo(sa) : a.CompareTo(b);
        });
        int n = Math.Max(LeastReserve, wave.Count * ReservePercent / 100);
        if (pick.Count < n || wave.Count - n < LeastCaller) return 0;
        _reserve.Clear();
        _reserve.AddRange(pick.GetRange(0, n));
        wave.RemoveAll(_reserve.Contains);
        _reserveGoal = (gx, gz);
        _reserveFor = building;
        _reservePeak = 0;
        _reserveWorn = false;
        Reserves++;
        Note(sim, $"holds back {n} of the wave as its reserve, to follow {ReserveTrail} columns behind it");
        return n;
    }

    /// <summary>
    /// Hard, once a second before its soldiers at home are counted: the reserve follows its wave, joins it once the wave has won
    /// at their town, runs to it when set upon, and comes home when the wave is over (then it is among those at home again).
    /// </summary>
    private void ReserveStep(Simulation sim, Building hall, Action<Command> issue)
    {
        if (_reserve.Count == 0) return;
        var u = sim.Units;
        _reserve.RemoveAll(id => !u.Exists(id) || u.Owner[u.IndexOf(id)] != Player);
        if (_reserve.Count == 0)
        {
            Note(sim, "its reserve is lost");
            return;
        }
        // The soldiers it follows: the wave's, or those of the joint attack (or siege army) the wave was sent as.
        var lead = JointOut ? JointMembers(sim) : _wave;
        if (!JointOut && (_wave.Count == 0 || _waveLair != 0))
        {
            // The wave is over (beaten, called home, or gone into something else): the reserve comes home.
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, _reserve.ToArray(), rx, rz));
            Note(sim, $"its reserve of {_reserve.Count} comes home");
            _reserve.Clear();
            return;
        }
        if (lead.Count == 0) return; // its armies still being formed
        var (wx, wz) = Centroid(sim, lead);
        var (cx, cz) = Centroid(sim, _reserve);
        var (gx, gz) = JointOut ? (Target(sim, _jointBuilding) is { } jt ? (jt.AX, jt.AZ) : _jointAt)
            : Target(sim, _waveBuilding) is { } t ? (t.AX, t.AZ) : _waveGuess ?? _reserveGoal;
        string what = JointOut ? (_joint.Count == 1 && _feint == 0 ? "siege" : "joint attack") : "wave";
        // Won on its own, or nothing to fall on: the building it was sent at has fallen (or been taken; as the wave at it finds,
        // AiPlayer.StepWave), or the wave is at it (JointThere) with no rival soldier out to meet it. With nobody round the wave
        // there is no flank to fall on, and the reserve is more use in the assault than behind it (held back until the
        // building fell, it lost Hard matches its wave would have won). Set upon by more than it can take: to the wave.
        bool clear = NearestEnemy(sim, wx, wz, ArmySystem.SizeUpRadius, soldiersOnly: true) < 0;
        bool fallen = sim.Buildings.Get(_reserveFor) is not { } aim || !Rival(aim.Owner);
        bool won = clear && (fallen || Dist2(wx, wz, gx, gz) <= (long)JointThere * JointThere);
        bool beset = !won && Losing(sim, _reserve, CallPercent, out _, out _, out _, out _);
        if (won || beset)
        {
            Note(sim, won ? (fallen ? $"its {what} has won at {gx},{gz}: its reserve of {_reserve.Count} joins it" : $"its {what} is at {gx},{gz} with nobody out to meet it: its reserve of {_reserve.Count} joins it") : $"its reserve is set upon at {cx},{cz}: the {_reserve.Count} run to its {what}");
            if (JointOut && _joint.Count > 0)
            {
                // Into the host's first army, which they walk out to (as soldiers sent from home do: JointReinforce).
                issue(new ArmyCommand(Player, _reserve.ToArray(), _joint[0]));
                _jointSize += _reserve.Count;
                _jointWorth += PowerOf(sim, _reserve);
            }
            else
            {
                _joining.AddRange(_reserve); // Reinforce walks them to the wave, and they are part of it once there
                if (beset) issue(new MoveCommand(Player, _reserve.ToArray(), wx, wz));
                else issue(new AttackMoveCommand(Player, _reserve.ToArray(), wx, wz));
            }
            _reserve.Clear();
            return;
        }
        long weighs = PowerOf(sim, lead);
        _reservePeak = Math.Max(_reservePeak, weighs);
        _reserveAt = (gx, gz);
        _reserveWorn = Dist2(wx, wz, gx, gz) <= (long)ReserveNear * ReserveNear && weighs * 100 < _reservePeak * ReserveWornPercent;
        if (sim.Tick % (3 * ArmyTicks) >= ArmyTicks) return;
        // Behind the wave, on the way it came: away from where it is going.
        var w = sim.World;
        long dx = wx - gx, dz = wz - gz;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) return;
        int px = Math.Clamp(wx + (int)(dx * ReserveTrail / len), 1, w.SizeX - 2), pz = Math.Clamp(wz + (int)(dz * ReserveTrail / len), 1, w.SizeZ - 2);
        var go = Unordered(sim, _reserve, px, pz);
        if (go.Count > 0) issue(new AttackMoveCommand(Player, go.ToArray(), px, pz));
    }
}
