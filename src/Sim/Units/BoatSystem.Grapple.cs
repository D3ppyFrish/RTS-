using System;

namespace Rts.Sim.Units;

/// <summary>
/// Boarding actions (<see cref="GrappleCommand"/>, <see cref="UnitJob.Grapple"/>): a boat with seats sails alongside
/// an enemy boat, throws its grapples and holds it fast, and the melee soldiers aboard cross over and fight its crew on
/// its own deck (<see cref="CombatSystem.StepDeckFights"/>). A boat whose crew is all dead, with boarders aboard, is
/// taken: it is the boarders' owner's now, with whatever it carries, and the boarders are its crew.
///
/// <list type="bullet">
/// <item><b>Closing</b>: the grappler sails to the water <see cref="GrappleSail"/> columns off the enemy boat's side
/// nearer it (else the other side, else as near the boat as it gets), following it as it moves; it gives up after
/// <see cref="GrappleTries"/> stops short of it.</item>
/// <item><b>Grapples</b>: alongside (<see cref="Alongside"/>, and within a level), it swings round to lie alongside (facing the way the
/// enemy faces), and the grapples are thrown and hauled tight over <see cref="GrappleTicks"/>; from then on the enemy boat is held fast (it does not sail) for as long as the
/// grappler lies alongside.</item>
/// <item><b>Boarders</b> (<see cref="IsBoarder"/>): melee fighters aboard the grappler cross once the grapples hold,
/// as many as the enemy boat has seats (enemy boarders already there count); archers and the like stay and shoot from
/// their own deck.</item>
/// <item><b>Taken</b>: a boat with boarders aboard and none of its own crew left alive is the boarders' owner's
/// (the first boarder's, if several players boarded it). A boat with no seats (a fishing boat, a bombard ship) has no
/// deck to fight on: it strikes its colours as soon as the grapples hold, if the grappler has a boarder aboard.</item>
/// </list>
/// All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class BoatSystem
{
    /// <summary>How far (blocks) off an enemy boat's side, across the way it faces, a boat lies alongside it (see <see cref="Alongside"/>).</summary>
    public static readonly Fix64 GrappleReach = Fix64.FromInt(6);
    /// <summary>How near (blocks, from middle to middle, whichever way) a boat is alongside an enemy boat however it lies.</summary>
    public static readonly Fix64 CloseAboard = Fix64.FromRatio(5, 2);
    /// <summary>Columns from the enemy boat a grappler sails to.</summary>
    public const int GrappleSail = 5;
    /// <summary>Ticks from coming alongside to the grapples holding: 2 seconds.</summary>
    public const int GrappleTicks = 2 * Simulation.TicksPerSecond;
    /// <summary>Times a grappler stops short of the enemy boat before it gives up.</summary>
    public const int GrappleTries = 30;

    /// <summary>Boats taken by boarding since the match began.</summary>
    public long BoatsTaken { get; private set; }

    /// <summary>Boarders who have crossed onto an enemy deck since the match began.</summary>
    public long BoardersCrossed { get; private set; }

    // This tick: whether each boat is held fast by enemy grapples.
    private bool[] _held = Array.Empty<bool>();
    // This tick: each boat's crew alive aboard, and the first enemy boarder aboard it (an index, -1 for none).
    private int[] _crew = Array.Empty<int>();
    private int[] _boarder = Array.Empty<int>();

    /// <summary>True if unit i is a melee fighter, one that crosses onto an enemy deck in a boarding action.</summary>
    public bool IsBoarder(int i)
    {
        var u = U;
        var def = Def(i);
        return def.CanAttack && !def.IsRanged && !def.Machine && !def.IsBoat && u.Hp[i] > 0 && !u.Subdued[i] && u.Illusion[i] == 0;
    }

    /// <summary>True if boat i is held fast by an enemy's grapples this tick.</summary>
    public bool Held(int i) => (uint)i < (uint)_held.Length && i < U.Count && _held[i];

    /// <summary>
    /// The enemy boat boat i has its grapples on (an index), or -1 if it is not grappling one or has not got
    /// alongside and the grapples have not yet held.
    /// </summary>
    public int GrappledTo(int i)
    {
        var u = U;
        if ((uint)i >= (uint)u.Count || u.Job[i] != UnitJob.Grapple || u.JobX[i] < GrappleTicks) return -1;
        return u.IndexOf(u.JobTarget[i]);
    }

    /// <summary>How many units of the boat's owner (and allies) are alive aboard boat b, and how many enemy boarders.</summary>
    public (int Crew, int Boarders) Deck(int b)
    {
        var u = U;
        int crew = 0, boarders = 0, id = u.Id[b];
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Aboard[j] != id || u.Hp[j] <= 0) continue;
            if (_sim.Truces.Hostile(u.Owner[j], u.Owner[b])) boarders++;
            else crew++;
        }
        return (crew, boarders);
    }

    internal void Apply(GrappleCommand c)
    {
        var u = U;
        int t = u.IndexOf(c.Boat);
        if (t < 0 || !Def(t).IsBoat || Def(t).Lair?.Kraken != null || !_sim.Truces.Hostile(c.PlayerId, u.Owner[t])) return; // nobody boards a kraken
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!Def(i).IsBoat || Def(i).Seats == 0 || i == t) continue;
            u.ClearJob(i);
            u.ClearCombat(i);
            u.ClearFormation(i);
            u.Job[i] = UnitJob.Grapple;
            u.JobTarget[i] = c.Boat;
            u.Order[i] = UnitOrder.Idle;
        }
    }

    // Boats taken, then every grappler: closing, throwing its grapples, holding fast and sending its boarders over.
    private void StepGrapples()
    {
        var u = U;
        if (_held.Length < u.Capacity)
        {
            _held = new bool[u.Capacity];
            _crew = new int[u.Capacity];
            _boarder = new int[u.Capacity];
        }
        Array.Clear(_held, 0, u.Count);
        bool contested = false;
        for (int i = 0; i < u.Count; i++)
        {
            _crew[i] = 0;
            _boarder[i] = -1;
        }
        for (int j = 0; j < u.Count; j++)
        {
            if (u.Aboard[j] == 0 || u.Hp[j] <= 0) continue;
            int b = u.IndexOf(u.Aboard[j]);
            if (b < 0) continue;
            if (!_sim.Truces.Hostile(u.Owner[j], u.Owner[b])) _crew[b]++;
            else if (_boarder[b] < 0)
            {
                _boarder[b] = j;
                contested = true;
            }
        }
        if (contested)
            for (int b = 0; b < u.Count; b++)
                if (_boarder[b] >= 0 && _crew[b] == 0) Take(b, u.Owner[_boarder[b]]);
        for (int i = 0; i < u.Count; i++)
            if (u.Job[i] == UnitJob.Grapple) StepGrapple(i);
    }

    private void StepGrapple(int i)
    {
        var u = U;
        int t = u.IndexOf(u.JobTarget[i]);
        if (t < 0 || t == i || !Def(t).IsBoat || Def(t).Lair?.Kraken != null || !_sim.Truces.Hostile(u.Owner[i], u.Owner[t]))
        {
            // Sunk, taken, or at peace now: the grapples are cast off.
            u.ClearJob(i);
            if (u.Order[i] == UnitOrder.Chase) u.Order[i] = UnitOrder.Idle;
            return;
        }
        if (Alongside(i, t) && Math.Abs(u.Y[i] - u.Y[t]) <= 1)
        {
            // Alongside: it lies still, throws its grapples and hauls them tight; then the enemy is held fast.
            if (u.Order[i] != UnitOrder.Idle) u.Order[i] = UnitOrder.Idle;
            u.JobRetry[i] = 0;
            // It swings round to lie alongside, bow to bow.
            // (A boat that has never moved faces east: see Facing.)
            (u.FaceX[t], u.FaceZ[t]) = Facing(t);
            u.FaceX[i] = u.FaceX[t];
            u.FaceZ[i] = u.FaceZ[t];
            if (u.JobX[i] < GrappleTicks && ++u.JobX[i] < GrappleTicks) return;
            _held[t] = true;
            if (Def(t).Seats == 0)
            {
                // No deck to fight on: it strikes its colours to a boarder.
                if (HasBoarder(i)) Take(t, u.Owner[i]);
                return;
            }
            Cross(i, t);
            return;
        }
        // Not alongside (or it slipped away): the grapples are hauled in, and it closes again.
        u.JobX[i] = 0;
        bool idle = u.Order[i] == UnitOrder.Idle;
        if (idle && ++u.JobRetry[i] > GrappleTries)
        {
            u.ClearJob(i);
            return;
        }
        if (idle || (_sim.Tick + u.Id[i]) % BoardRecheck == 0)
        {
            // To the water beside it, on the side nearer; with none there (a narrow river), as near it as it gets.
            if (Beside(i, t, out int bx, out int bz) && !(idle && u.JobRetry[i] > GrappleTries / 2))
            {
                u.Order[i] = UnitOrder.Move;
                u.OrderX[i] = bx;
                u.OrderZ[i] = bz;
            }
            else
            {
                u.Order[i] = UnitOrder.Chase;
                u.OrderX[i] = u.X[t].FloorToInt();
                u.OrderZ[i] = u.Z[t].FloorToInt();
            }
            u.Blocked[i] = 0;
            u.Field[i] = 0;
        }
    }

    // The way boat t faces (east if it has not moved yet), and across it.
    private (Fix64 Fx, Fix64 Fz) Facing(int t)
    {
        var u = U;
        Fix64 fx = u.FaceX[t], fz = u.FaceZ[t];
        if (fx == Fix64.Zero && fz == Fix64.Zero) fx = Fix64.One;
        return (fx, fz);
    }

    /// <summary>
    /// True if boat i lies alongside boat t: within <see cref="GrappleSail"/> columns and a half of t's middle, and no
    /// more than <see cref="GrappleSail"/> blocks before or behind it the way t faces; or right beside it, within
    /// <see cref="CloseAboard"/> blocks, whichever way.
    /// </summary>
    public bool Alongside(int i, int t)
    {
        var u = U;
        Fix64 dx = u.X[i] - u.X[t], dz = u.Z[i] - u.Z[t];
        if (Fix64.Max(Fix64.Abs(dx), Fix64.Abs(dz)) <= CloseAboard) return true;
        var (fx, fz) = Facing(t);
        Fix64 along = dx * fx + dz * fz, across = dz * fx - dx * fz;
        return Fix64.Abs(along) <= Fix64.FromInt(2) && Fix64.Abs(across) <= GrappleReach;
    }

    // The water column GrappleSail columns off boat t's side nearer boat i, where i can float; false if neither side.
    private bool Beside(int i, int t, out int x, out int z)
    {
        var u = U;
        var (fx, fz) = Facing(t);
        Fix64 across = (u.Z[i] - u.Z[t]) * fx - (u.X[i] - u.X[t]) * fz;
        int first = across >= Fix64.Zero ? 1 : -1;
        var def = Def(i);
        foreach (int side in stackalloc[] { first, -first })
        {
            Fix64 off = Fix64.FromInt(GrappleSail * side);
            x = (u.X[t] - fz * off).FloorToInt();
            z = (u.Z[t] + fx * off).FloorToInt();
            if (_sim.World.InBounds(x, 0, z) && Floats(def, x, z)) return true;
        }
        x = z = -1;
        return false;
    }

    private bool HasBoarder(int i)
    {
        var u = U;
        int id = u.Id[i];
        for (int j = 0; j < u.Count; j++)
            if (u.Aboard[j] == id && u.Owner[j] == u.Owner[i] && IsBoarder(j)) return true;
        return false;
    }

    // Grappler i's boarders cross onto enemy boat t, as many as t has seats (enemy boarders already there count).
    private void Cross(int i, int t)
    {
        var u = U;
        int id = u.Id[i], tid = u.Id[t];
        int room = Def(t).Seats;
        for (int j = 0; j < u.Count; j++)
            if (u.Aboard[j] == tid && u.Hp[j] > 0 && _sim.Truces.Hostile(u.Owner[j], u.Owner[t])) room--;
        for (int j = 0; j < u.Count && room > 0; j++)
        {
            if (u.Aboard[j] != id || u.Owner[j] != u.Owner[i] || u.Rout[j] > 0 || !IsBoarder(j)) continue;
            u.Aboard[j] = tid;
            u.ClearCombat(j);
            u.Order[j] = UnitOrder.Idle;
            _load[i]--;
            _load[t]++;
            room--;
            BoardersCrossed++;
        }
    }

    /// <summary>
    /// Boarders aboard boat b who are of boat <paramref name="home"/>'s owner cross back onto it, as many as it has seats
    /// free (pirates leaving a prize they mean to scuttle, see MonsterSystem.Pirates.cs). Returns how many crossed.
    /// </summary>
    internal int Recall(int b, int home)
    {
        var u = U;
        int bid = u.Id[b], hid = u.Id[home];
        int room = Def(home).Seats - Load(home);
        int n = 0;
        for (int j = 0; j < u.Count && room > 0; j++)
        {
            if (u.Aboard[j] != bid || u.Hp[j] <= 0 || u.Owner[j] != u.Owner[home]) continue;
            u.Aboard[j] = hid;
            u.ClearCombat(j);
            u.Order[j] = UnitOrder.Idle;
            room--;
            n++;
        }
        return n;
    }

    // Boat b is taken by player p: it is theirs now, with whatever it carries, and stops whatever it was doing.
    private void Take(int b, int p)
    {
        var u = U;
        int old = u.Owner[b];
        u.Owner[b] = p;
        u.ClearJob(b);
        u.ClearCombat(b);
        u.ClearFormation(b);
        u.Order[b] = UnitOrder.Idle;
        u.Group[b] = 0;
        u.Blocked[b] = 0;
        u.Field[b] = 0;
        u.HitBy[b] = 0;
        u.Auto[b] = u.Held[b] = false;
        BoatsTaken++;
        _sim.Events.BoatTaken(b, p, old);
    }
}
