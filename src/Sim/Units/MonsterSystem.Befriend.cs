using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>One of the player's druids winning a wild beast over (see <see cref="MonsterSystem.Coaxings"/>).</summary>
public readonly record struct Coaxing(int Coaxer, int Beast, int Player, int Ticks, int Total, bool Paid);

/// <summary>
/// Befriending beasts (Friends of the wood, the Elves' tech; the Orcs beat beasts and keep them instead): the Elves' druids
/// win a wild beast of the wood over without a fight. Once the player has a <see cref="TechEffectType.Befriend"/> tech,
/// the beasts with <see cref="BefriendDef"/> in the data leave the tech's units (<see cref="EconomySystem.BefriendBy"/>,
/// the druids) alone (<see cref="Spares"/>), and one of those units is sent to such a beast (<see cref="BefriendCommand"/>,
/// or on its own with <see cref="AutoBefriendCommand"/>). It walks up to within <see cref="CoaxReach"/> of it, sets out
/// the beast's food (paid from the storage nearest it when the coaxing starts) and sings to it while the beast is calm:
/// not fighting, not struck and not under the ground. A beast that is not calm makes the druid wait; a druid that is struck
/// breaks off and the food is lost. After <see cref="BefriendDef.Ticks"/> of calm coaxing the beast is the player's, at the
/// hit points it has, as a recruited beast is: it fights, scouts and guards for them, and counts as one of their tamed
/// beasts (at most <see cref="BefriendMost"/>).
///
/// Automatic befriending (<see cref="AutoBefriendCommand"/>, off from the start; computer players from Normal up send
/// their own): every <see cref="AutoTicks"/> a player with room for another beast, no coaxing under way and the food to
/// spare (the price and <see cref="AutoReserve"/> more) sends their idle druid nearest the calm beast they see nearest one
/// of their town halls, within <see cref="AutoReach"/> of it. All numbers are first guesses for playtesting.
/// </summary>
public sealed partial class MonsterSystem
{
    /// <summary>Columns from the beast within which a druid coaxes it.</summary>
    public const int CoaxReach = 3;
    /// <summary>Levels above or below the beast a coaxing druid may stand.</summary>
    public const int CoaxHeight = 2;
    /// <summary>Ticks a coaxing may take, walking included, before the druid gives up: 60 seconds.</summary>
    public const int CoaxGiveUp = 60 * Simulation.TicksPerSecond;
    /// <summary>Columns the beast may walk from where its coaxer is headed before the coaxer turns after it.</summary>
    private const int Follow = 2;
    /// <summary>Ticks between automatic befriending looks: 5 seconds.</summary>
    public const int AutoTicks = 5 * Simulation.TicksPerSecond;
    /// <summary>Columns from one of the player's town halls an idle druid is sent to befriend a beast.</summary>
    public const int AutoReach = 40;
    /// <summary>Food automatic befriending leaves in the player's storage after paying for a beast.</summary>
    public const int AutoReserve = 100;

    private sealed class Coaxer
    {
        public int Id;
        public int Beast;
        public int Player;
        public int Ticks;
        public int Age;
        public bool Paid;
        public int SpotX, SpotY, SpotZ;
    }

    // Druids winning beasts over, in the order they were sent.
    private readonly List<Coaxer> _coaxers = new();

    /// <summary>
    /// True if a druid of unit j's side is winning beast i (an index) over: the beast leaves that side be while it is
    /// coaxed, and that side's units leave it be (see <see cref="Spares"/>, <see cref="LeavesBe"/>).
    /// </summary>
    private bool Coaxed(int i, int j)
    {
        if (_coaxers.Count == 0) return false;
        var u = U;
        foreach (var c in _coaxers)
            if (c.Beast == u.Id[i] && c.Player == u.Owner[j]) return true;
        return false;
    }

    /// <summary>How many coaxings are under way.</summary>
    public int CoaxingCount => _coaxers.Count;

    /// <summary>The druids winning beasts over now, in the order they were sent (for the HUD and the look).</summary>
    public IEnumerable<Coaxing> Coaxings
    {
        get
        {
            foreach (var c in _coaxers)
            {
                int b = U.IndexOf(c.Beast);
                yield return new Coaxing(c.Id, c.Beast, c.Player, c.Ticks, b >= 0 && Def(b).Befriend is { } f ? f.Ticks : 1, c.Paid);
            }
        }
    }

    /// <summary>The coaxing the unit (an id) is doing, or null if it is winning no beast over.</summary>
    public Coaxing? CoaxingBy(int unitId)
    {
        foreach (var c in Coaxings)
            if (c.Coaxer == unitId) return c;
        return null;
    }

    /// <summary>The coaxing of the beast (an id), or null if nobody is winning it over.</summary>
    public Coaxing? CoaxingOf(int beastId)
    {
        foreach (var c in Coaxings)
            if (c.Beast == beastId) return c;
        return null;
    }

    /// <summary>True if the unit (an id) is winning a beast over: automation and the computer players leave it be.</summary>
    internal bool Coaxes(int unitId)
    {
        foreach (var c in _coaxers)
            if (c.Id == unitId) return true;
        return false;
    }

    /// <summary>
    /// The most beasts the player keeps at once when befriending: their Friends of the wood's. 0 if they cannot befriend
    /// beasts.
    /// </summary>
    public int BefriendMost(int player) => Math.Max(0, Economy.BefriendMost(player));

    /// <summary>True if unit b is a wild beast that can be befriended at all (whoever tries).</summary>
    public bool Befriendable(int b)
    {
        var u = U;
        return b >= 0 && b < u.Count && IsWild(b) && Def(b).Befriend != null && u.Town[b] == 0 && !u.Subdued[b] && !Untamed(b);
    }

    /// <summary>
    /// True if the player can send a druid to befriend unit b now: it can be befriended, nobody else is winning it
    /// over, the player has Friends of the wood and room for another beast (counting those being won over).
    /// </summary>
    public bool CanBefriend(int player, int b)
    {
        if (!Befriendable(b) || player < 0 || player >= Simulation.WildPlayer) return false;
        int most = BefriendMost(player);
        if (most <= 0) return false;
        int id = U.Id[b], pending = 0;
        foreach (var c in _coaxers)
        {
            if (c.Beast == id) return false;
            if (c.Player == player) pending++;
        }
        return Tamed(player) + pending < most;
    }

    /// <summary>
    /// True if unit i can go and coax a beast: one of the type its side befriends beasts with (the Elves' druids, see
    /// <see cref="EconomySystem.BefriendBy"/>), no illusion or impostor, not beaten, running away or aboard.
    /// </summary>
    public bool CanCoax(int i)
    {
        var u = U;
        return i >= 0 && i < u.Count && !IsWild(i) && Def(i) == Economy.BefriendBy(u.Owner[i]) && !u.Subdued[i] && u.Rout[i] == 0 && u.Aboard[i] == 0 && u.Illusion[i] == 0
            && u.Guise[i] == 0 && !IsWild(i) && u.Town[i] == 0;
    }

    /// <summary>The nearest of the player's druids among the command's goes to win the beast over (see the class notes).</summary>
    internal void Apply(BefriendCommand c)
    {
        int b = U.IndexOf(c.Beast);
        if (!CanBefriend(c.PlayerId, b)) return;
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int i in _sim.OwnedUnits(c))
        {
            if (!CanCoax(i)) continue;
            Fix64 d = Dist2(i, b);
            if (d < bestD || (d == bestD && U.Id[i] < U.Id[best]))
            {
                best = i;
                bestD = d;
            }
        }
        if (best >= 0) StartCoaxing(best, b, c.PlayerId);
    }

    /// <summary>The player's idle druids befriend beasts on their own, or stop.</summary>
    internal void Apply(AutoBefriendCommand c)
    {
        if (!Economy.HasPlayer(c.PlayerId)) return;
        Economy.Player(c.PlayerId).AutoBefriend = c.On;
    }

    /// <summary>The player's units among the command's stop coaxing (they were given another order).</summary>
    internal void ReleaseCoaxers(UnitsCommand c)
    {
        if (_coaxers.Count == 0) return;
        foreach (int i in _sim.OwnedUnits(c))
            _coaxers.RemoveAll(k => k.Id == U.Id[i]);
    }

    private Fix64 Dist2(int i, int j)
    {
        Fix64 dx = U.X[i] - U.X[j], dz = U.Z[i] - U.Z[j];
        return dx * dx + dz * dz;
    }

    private void StartCoaxing(int i, int b, int player)
    {
        var u = U;
        _coaxers.RemoveAll(k => k.Id == u.Id[i]);
        u.ClearJob(i);
        u.ClearCombat(i);
        u.ClearFormation(i);
        var c = new Coaxer { Id = u.Id[i], Beast = u.Id[b], Player = player };
        _coaxers.Add(c);
        if (InCoaxReach(i, b)) u.Order[i] = UnitOrder.Idle;
        else WalkTo(c, i, b);
    }

    /// <summary>Unit i stands near enough beast b to coax it.</summary>
    public bool InCoaxReach(int i, int b)
    {
        var u = U;
        int dx = Math.Abs(u.X[i].FloorToInt() - u.X[b].FloorToInt()), dz = Math.Abs(u.Z[i].FloorToInt() - u.Z[b].FloorToInt());
        return dx <= CoaxReach && dz <= CoaxReach && Math.Abs(u.Y[i] - u.Y[b]) <= CoaxHeight;
    }

    private void WalkTo(Coaxer c, int i, int b)
    {
        var u = U;
        c.SpotX = u.X[b].FloorToInt();
        c.SpotZ = u.Z[b].FloorToInt();
        c.SpotY = u.Y[b];
        _sim.SendUnit(i, c.SpotX, c.SpotZ, c.SpotY);
    }

    /// <summary>True if beast b is calm enough to be coaxed: not fighting, not struck, not under the ground.</summary>
    private bool Calm(int b) => U.Target[b] == 0 && U.HitBy[b] == 0 && !U.Delving[b];

    /// <summary>Coaxers walk to their beast and coax it; idle druids are sent (see the class notes).</summary>
    private void StepBefriend()
    {
        if (_coaxers.Count > 0) StepCoaxers();
        if (_sim.Tick % AutoTicks == 0)
            for (int p = 0; p < Economy.PlayerCount && p < Simulation.WildPlayer; p++)
                if (Economy.AutoBefriends(p)) AutoBefriend(p);
    }

    private void StepCoaxers()
    {
        var u = U;
        for (int k = 0; k < _coaxers.Count; k++)
        {
            var c = _coaxers[k];
            int i = u.IndexOf(c.Id), b = u.IndexOf(c.Beast);
            c.Age++;
            bool walking = i >= 0 && u.Order[i] == UnitOrder.Move && u.OrderX[i] == c.SpotX && u.OrderZ[i] == c.SpotZ;
            bool stays = i >= 0 && b >= 0 && u.Owner[i] == c.Player && CanCoax(i) && Befriendable(b) && u.Target[i] == 0
                && u.Job[i] == UnitJob.None && u.HitBy[i] == 0 && c.Age <= CoaxGiveUp && (walking || u.Order[i] == UnitOrder.Idle);
            if (!stays)
            {
                _coaxers.RemoveAt(k--);
                continue;
            }
            if (!InCoaxReach(i, b))
            {
                // The beast walked off, or the druid got where it was going and the beast is not there: after it.
                if (!walking || Math.Abs(u.X[b].FloorToInt() - c.SpotX) > Follow || Math.Abs(u.Z[b].FloorToInt() - c.SpotZ) > Follow)
                    WalkTo(c, i, b);
                continue;
            }
            if (walking) u.Order[i] = UnitOrder.Idle;
            if (!Calm(b)) continue;
            var def = Def(b).Befriend!;
            if (!c.Paid)
            {
                if (Tamed(c.Player) >= BefriendMost(c.Player)) { _coaxers.RemoveAt(k--); continue; }
                var food = new[] { new GoodAmount(Good.Food, def.Food) };
                if (!Economy.TrySpend(c.Player, food, u.X[b].FloorToInt(), u.Z[b].FloorToInt())) continue; // waits for the food
                c.Paid = true;
            }
            // The beast stays where it is fed.
            if (u.Order[b] == UnitOrder.Move) u.Order[b] = UnitOrder.Idle;
            if (++c.Ticks < def.Ticks) continue;
            _coaxers.RemoveAt(k--); // one coaxer to a beast (see CanBefriend)
            Befriend(b, c.Player, c.Id);
        }
    }

    /// <summary>Beast b is the player's now, won over by the druid (an id).</summary>
    private void Befriend(int b, int player, int druid)
    {
        var u = U;
        int id = u.Id[b];
        foreach (var lair in _lairs)
            if (!lair.Cleared && lair.PackIds.Contains(id))
            {
                lair.LastBeatenBy = player;
                lair.LastBeatenByLair = 0;
            }
        u.Owner[b] = player;
        u.ClearJob(b);
        u.ClearCombat(b);
        u.ClearFormation(b);
        u.Order[b] = UnitOrder.Idle;
        u.OrderX[b] = u.OrderZ[b] = 0;
        u.Group[b] = 0;
        u.Blocked[b] = 0;
        u.Field[b] = 0;
        u.Cooldown[b] = u.Rout[b] = u.HitBy[b] = 0;
        u.Morale[b] = CombatSystem.MaxMorale;
        u.Stance[b] = UnitStance.Aggressive;
        u.Auto[b] = u.Held[b] = false;
        u.Asleep[b] = 0;
        Befriended++;
        _sim.Powers.Tamed(player);
        _sim.Events.BeastBefriended(player, b, druid);
    }

    /// <summary>Beasts won over with food this match, by every side.</summary>
    public int Befriended { get; private set; }

    /// <summary>
    /// The player's idle druid nearest the beast they would befriend goes to win it over (see <see cref="BeastToBefriend"/>):
    /// one standing with no order, nothing to fight, no job and no army.
    /// </summary>
    private void AutoBefriend(int p)
    {
        int beast = BeastToBefriend(p);
        if (beast < 0) return;
        var u = U;
        int druid = -1;
        Fix64 wd = Fix64.MaxValue;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Owner[i] != p || u.Held[i] || !CanCoax(i) || !Idle(i)) continue;
            Fix64 d = Dist2(i, beast);
            if (d < wd) { wd = d; druid = i; }
        }
        if (druid >= 0) StartCoaxing(druid, beast, p);
    }

    /// <summary>True if unit i stands idle: no order, nothing to fight, no job, in no army (for automatic befriending).</summary>
    public bool Idle(int i)
    {
        var u = U;
        return u.Order[i] == UnitOrder.Idle && u.Target[i] == 0 && u.Job[i] == UnitJob.None && _sim.Armies.Of(u.Id[i]) == null;
    }

    /// <summary>
    /// The beast (an index) the player would send a druid to befriend now, or -1: with room for another beast, no
    /// coaxing of theirs under way and the food for it and <paramref name="reserve"/> more, the calm beast they see
    /// nearest one of their town halls, within <see cref="AutoReach"/> of it (ties to the lowest index). Changes nothing.
    /// </summary>
    public int BeastToBefriend(int p, int reserve = AutoReserve)
    {
        int most = BefriendMost(p);
        if (most <= 0 || Tamed(p) >= most) return -1;
        foreach (var c in _coaxers)
            if (c.Player == p) return -1; // one at a time
        var u = U;
        int food = Economy.Stockpile(p)[(int)Good.Food];
        var halls = new List<Building>();
        foreach (var h in _sim.Buildings.All)
            if (h.Owner == p && h.Def.Kind == BuildingKind.TownHall && h.Active) halls.Add(h);
        if (halls.Count == 0) return -1;
        long reach2 = (long)AutoReach * AutoReach;
        int beast = -1;
        long bestD = long.MaxValue;
        for (int b = 0; b < u.Count; b++)
        {
            if (!Befriendable(b) || Def(b).Befriend!.Food + reserve > food || !Calm(b) || !CanBefriend(p, b)) continue;
            if (!_sim.Vision.SeesUnit(p, b)) continue;
            int bx = u.X[b].FloorToInt(), bz = u.Z[b].FloorToInt();
            long d = long.MaxValue;
            foreach (var h in halls)
                d = Math.Min(d, (long)(h.X - bx) * (h.X - bx) + (long)(h.Z - bz) * (h.Z - bz));
            if (d > reach2 || d >= bestD) continue;
            bestD = d;
            beast = b;
        }
        return beast;
    }

    private void HashBefriend(Action<long> mix)
    {
        if (_coaxers.Count == 0 && Befriended == 0) return;
        mix(_coaxers.Count);
        foreach (var c in _coaxers)
        {
            mix(c.Id); mix(c.Beast); mix(c.Player); mix(c.Ticks); mix(c.Age); mix(c.Paid ? 1 : 0);
            mix(c.SpotX); mix(c.SpotY); mix(c.SpotZ);
        }
        mix(Befriended);
    }
}
