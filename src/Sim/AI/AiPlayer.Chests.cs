using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Sim.AI;

/// <summary>
/// Treasure chests (issue #686; the chests and their mimics are <c>Units/MonsterSystem.Mimics.cs</c>): the smart levels send a
/// party of soldiers after the treasure chests they have seen, a rival to the player for them. Each level goes about it its own
/// way (<see cref="ChestPlan"/>): Easy sends a pair late and lets known mimics be; Normal sends three a little sooner; Hard sends
/// four sooner still and further out, and halts <see cref="ArmySystem.ChestLookOff"/> columns short of a chest it has not looked
/// over yet, inside the reach of its eyes and out of the reach of a mimic's jaws, to look it over first.
/// <list type="bullet">
/// <item>It plays fair: it knows a chest is a mimic only once its own units have found it out (<see cref="TreasureChest.Knows"/>),
/// or once the mimic springs. Easy and Normal walk straight up to a chest, the party sent together, so the first there waits for
/// the rest and looks the chest over while it waits (PR #684); a party that arrives together reaches for the lid at once and can
/// be bitten.</item>
/// <item>A party sets out like a ruin party (see <c>AiPlayer.Ruins.cs</c>): once the match is old enough, not while its town is
/// under attack, with soldiers to spare beyond the guard, for the seen chest nearest its town hall within reach, on ground it does
/// not keep off, where what it sees round the chest does not outweigh the party.</item>
/// <item>A known mimic, posing or awake, Normal and Hard fall on (its hoard is worth more than a chest) if the party outweighs it,
/// else they leave it alone for <see cref="ShunTicks"/>; a mimic that springs on the party is fought the same way. The errand
/// ends when the chest is opened or its mimic killed (by it or anyone, as far as it sees), after <see cref="ChestGiveUpTicks"/>,
/// or when what it sees there outweighs it.</item>
/// </list>
/// The classic level leaves chests be.
/// </summary>
public sealed partial class AiPlayer
{
    /// <summary>A chest party comes home after this many ticks; after one ends the next may set out this many ticks later.</summary>
    public const int ChestGiveUpTicks = 3 * 60 * Tps, ChestRetryTicks = 20 * Tps;
    /// <summary>Columns round a chest in which it counts the hostile units it sees.</summary>
    public const int ChestDangerRadius = 20;
    /// <summary>Ticks at most Hard's party stands looking a chest over before it goes to open it all the same.</summary>
    public const int ChestLookOverTicks = 12 * Tps;

    /// <summary>
    /// How a level goes after chests: the first party no earlier than <c>From</c>, of <c>Party</c> soldiers, to chests within
    /// <c>Reach</c> columns of the town hall; <c>LookFirst</c> if it halts short of an unknown chest to look it over, and
    /// <c>FightMimics</c> if it falls on a mimic it knows of. Null for a level that leaves chests be.
    /// </summary>
    public static (int From, int Party, int Reach, bool LookFirst, bool FightMimics)? ChestPlan(AiLevel level) => level switch
    {
        AiLevel.Easy => (9 * 60 * Tps, 2, 160, false, false),
        AiLevel.Normal => (6 * 60 * Tps, 3, 200, false, true),
        AiLevel.Hard => (5 * 60 * Tps, 4, 240, true, true),
        _ => null,
    };

    /// <summary>The soldiers out after a chest, by id.</summary>
    public IReadOnlyList<int> ChestPartyIds => _chestParty;
    /// <summary>The chest (index in <see cref="MonsterSystem.Chests"/>) the chest party is after, or -1.</summary>
    public int ChestTarget => _chestParty.Count > 0 ? _chestTarget : -1;
    /// <summary>Chests its parties opened, mimics they killed, mimics that sprang on them, mimics they found out before reaching for the lid, and parties that broke off.</summary>
    public int ChestsTaken { get; private set; }
    public int MimicsKilled { get; private set; }
    public int MimicsFellFor { get; private set; }
    public int MimicsSeenThrough { get; private set; }
    public int ChestsBrokenOff { get; private set; }

    private readonly List<int> _chestParty = new();
    private int _chestTarget = -1;
    private long _chestSent, _chestAt = -1, _chestLookSince = -1;
    private bool _chestFooled, _chestSeenThrough;
    private readonly List<(int Chest, long Until)> _shunnedChests = new();
    // The chests it has seen lying open (by chest index, in the order seen): empty for good, whether it still sees them or not.
    private readonly List<int> _emptyChests = new();

    /// <summary>Remembers that the chest lies open: no party goes after it again.</summary>
    private void KnownEmpty(TreasureChest chest)
    {
        if (!_emptyChests.Contains(chest.Index)) _emptyChests.Add(chest.Index);
    }

    /// <summary>The chest party: with one out it keeps it going (see <see cref="StepChest"/>); with none it may send one. The party is taken out of <paramref name="home"/>.</summary>
    private void ChestStep(Simulation sim, Building hall, List<int> home, int guardPercent, Action<Command> issue)
    {
        if (ChestPlan(Level) is not { } plan || sim.Monsters.Chests.Count == 0) return;
        var u = sim.Units;
        _chestParty.RemoveAll(id => !u.Exists(id));
        _shunnedChests.RemoveAll(s => sim.Tick >= s.Until);
        if (_chestTarget >= 0)
        {
            home.RemoveAll(_chestParty.Contains);
            StepChest(sim, hall, plan.LookFirst, plan.FightMimics, issue);
            return;
        }
        if (_chestAt < 0) _chestAt = plan.From;
        if (sim.Tick < _chestAt) return;

        var (hx, hz) = Middle(hall);
        if (NearestEnemy(sim, hx, hz, 2 * DefendRadius, soldiersOnly: true) >= 0 || (Hard && sim.Tick - _alarm <= AlarmTicks)) return;
        var ready = new List<int>(home);
        ready.RemoveAll(_mending.Contains);
        ready.RemoveAll(id => id == _scout || id == _explorer);
        ready.RemoveAll(id => Hurt(sim, u.IndexOf(id), HealedPercent) || !sim.Ruins.CanSearch(u.IndexOf(id)));
        ready.RemoveAll(id => LeadsWave(sim, u.IndexOf(id)));
        int guard = Math.Max(LeastGuard, home.Count * guardPercent / 100);
        if (ready.Count - guard < plan.Party) return;

        TreasureChest? best = null;
        long bestD = (long)plan.Reach * plan.Reach + 1;
        foreach (var chest in sim.Monsters.Chests)
        {
            if (!ChestWorthIt(sim, chest, plan.FightMimics)) continue;
            var (cx, cz) = ChestSpot(sim, chest);
            long d = Dist2(hx, hz, cx, cz);
            if (d >= bestD) continue;
            SortNearest(sim, ready, cx, cz);
            if (!ChestSafe(sim, chest, PowerOf(sim, ready.GetRange(0, plan.Party)))) continue;
            (bestD, best) = (d, chest);
        }
        if (best == null) return;

        var (bx, bz) = ChestSpot(sim, best);
        SortNearest(sim, ready, bx, bz);
        _chestParty.AddRange(ready.GetRange(0, plan.Party));
        home.RemoveAll(_chestParty.Contains);
        _chestTarget = best.Index;
        _chestSent = sim.Tick;
        _chestLookSince = -1;
        _chestFooled = _chestSeenThrough = false;
        Note(sim, $"sends {_chestParty.Count} after the treasure chest at {bx},{bz}");
        ChestOrders(sim, best, plan.LookFirst, plan.FightMimics, _chestParty, issue);
    }

    /// <summary>The chest's column now (its mimic's feet while it lives).</summary>
    private static (int X, int Z) ChestSpot(Simulation sim, TreasureChest chest)
    {
        var (fx, _, fz) = sim.Monsters.ChestAt(chest);
        return (fx.FloorToInt(), fz.FloorToInt());
    }

    /// <summary>
    /// A chest a party may go after: seen, not shunned, still shut as far as it knows (it never saw it lying open), and not a known
    /// mimic unless it fights them. It never uses what it does not know: an unknown mimic is just a chest to it.
    /// </summary>
    private bool ChestWorthIt(Simulation sim, TreasureChest chest, bool fightMimics)
    {
        if (sim.Vision.At(Player, chest.X, chest.Z) == Sight.Unseen) return false;
        bool visible = sim.Vision.At(Player, chest.X, chest.Z) == Sight.Visible;
        if (chest.Opened && (chest.OpenedBy == Player || visible))
        {
            KnownEmpty(chest);
            return false;
        }
        if (_emptyChests.Contains(chest.Index)) return false; // seen open, though out of sight now
        bool awake = chest.IsMimic && !sim.Monsters.LooksShut(chest) && !chest.Opened;
        if (awake) return false; // a mimic roaming about its spot is a monster, not a chest: it waits for it to pose again
        if (chest.IsMimic && chest.Knows(Player) && !fightMimics) return false;
        foreach (var s in _shunnedChests)
            if (s.Chest == chest.Index && sim.Tick < s.Until) return false;
        if (KeepsOff(sim, chest.X, chest.Z)) return false;
        foreach (int id in _chestParty) // not one it is after already
            if (sim.Monsters.OpeningChest(sim.Units.IndexOf(id)) == chest.Index) return false;
        return true;
    }

    /// <summary>
    /// True if soldiers worth <paramref name="force"/> outweigh what it sees round the chest: the hostile fighters there (an awake
    /// mimic among them), and a mimic it has found out, posing or not.
    /// </summary>
    private bool ChestSafe(Simulation sim, TreasureChest chest, long force)
    {
        var (x, z) = ChestSpot(sim, chest);
        long worth = HostileWorthNear(sim, x, z, ChestDangerRadius);
        if (chest.IsMimic && chest.Knows(Player) && sim.Monsters.LooksShut(chest) && sim.Units.IndexOf(chest.Mimic) is var m && m >= 0)
            worth += Power(sim.Content.Units[sim.Units.Def[m]], sim.Units.Hp[m]) * 2 / 3; // caught napping: hits on it deal 150%
        return force > worth;
    }

    /// <summary>The party out: see <see cref="ChestStep"/>.</summary>
    private void StepChest(Simulation sim, Building hall, bool lookFirst, bool fightMimics, Action<Command> issue)
    {
        var chest = sim.Monsters.Chests[_chestTarget];
        var (x, z) = ChestSpot(sim, chest);
        bool seen = sim.Vision.At(Player, chest.X, chest.Z) == Sight.Visible;
        if (chest.IsMimic && chest.SprungAt >= _chestSent && !_chestFooled && !_chestSeenThrough)
        {
            _chestFooled = true;
            MimicsFellFor++;
            Note(sim, $"its chest party was bitten: the chest at {chest.X},{chest.Z} was a mimic");
        }
        if (chest.IsMimic && chest.Knows(Player) && !_chestFooled && !_chestSeenThrough)
        {
            _chestSeenThrough = true;
            MimicsSeenThrough++;
            Note(sim, $"its chest party sees through the chest at {chest.X},{chest.Z}: a mimic");
        }
        if (chest.Opened && (seen || chest.OpenedBy == Player))
        {
            if (chest.OpenedBy == Player)
            {
                if (chest.IsMimic) MimicsKilled++;
                else ChestsTaken++;
            }
            Note(sim, $"its chest party is done: the chest at {chest.X},{chest.Z} is {(chest.OpenedBy == Player ? (chest.IsMimic ? "a dead mimic" : "opened") : "taken by another")}");
            // Seen open by another: it knows the chest is empty from now on, in sight or not (else it would send a party to the
            // empty chest again as soon as its party had walked home out of sight of it).
            if (chest.OpenedBy != Player) KnownEmpty(chest);
            EndChest(sim, hall, issue, home: true, shun: false);
            return;
        }
        bool knownMimic = chest.IsMimic && (chest.Knows(Player) || !sim.Monsters.LooksShut(chest));
        if (_chestParty.Count == 0 || (knownMimic && !fightMimics) || !ChestSafe(sim, chest, PowerOf(sim, _chestParty)))
        {
            ChestsBrokenOff++;
            Note(sim, $"its chest party breaks off from the chest at {chest.X},{chest.Z}");
            EndChest(sim, hall, issue, home: true, shun: true);
            return;
        }
        if (sim.Tick - _chestSent > ChestGiveUpTicks)
        {
            Note(sim, "its chest party gives up and comes home");
            EndChest(sim, hall, issue, home: true, shun: true);
            return;
        }
        if (sim.Tick % (5 * ArmyTicks) >= ArmyTicks) return;
        if (lookFirst && !chest.Knows(Player) && sim.Monsters.LooksShut(chest))
        {
            // Hard: stand off and look it over, for a while at most.
            var (cx, cz) = Centroid(sim, _chestParty);
            if (_chestLookSince < 0 && Dist2(cx, cz, x, z) <= (long)(ArmySystem.ChestLookOff + 3) * (ArmySystem.ChestLookOff + 3))
                _chestLookSince = sim.Tick;
        }
        _scratch.Clear();
        foreach (int id in NotFighting(sim, _chestParty)) _scratch.Add(id);
        if (_scratch.Count > 0) ChestOrders(sim, chest, lookFirst, fightMimics, _scratch, issue);
    }

    /// <summary>
    /// Orders for those of the party given (ids, not fighting): fall on a known mimic; else, for Hard, halt short of a chest not
    /// looked over yet (until it has stood looking for <see cref="ChestLookOverTicks"/>); else go and open it, all together.
    /// </summary>
    private void ChestOrders(Simulation sim, TreasureChest chest, bool lookFirst, bool fightMimics, List<int> who, Action<Command> issue)
    {
        var u = sim.Units;
        var mon = sim.Monsters;
        bool shut = mon.LooksShut(chest);
        if (chest.IsMimic && (chest.Knows(Player) || !shut))
        {
            if (fightMimics && u.Exists(chest.Mimic)) issue(new AttackCommand(Player, who.ToArray(), chest.Mimic));
            return;
        }
        if (!shut) return;
        var (x, z) = ChestSpot(sim, chest);
        if (lookFirst && !chest.Knows(Player) && (_chestLookSince < 0 || sim.Tick - _chestLookSince < ChestLookOverTicks))
        {
            var (cx, cz) = Centroid(sim, who);
            int dx = cx - x, dz = cz - z;
            int len = Math.Max(1, IntMath.Distance(x, z, cx, cz));
            int sx = x + dx * ArmySystem.ChestLookOff / len, sz = z + dz * ArmySystem.ChestLookOff / len;
            var go = new List<int>();
            foreach (int id in who)
            {
                int i = u.IndexOf(id);
                if (mon.OpeningChest(i) == chest.Index) continue;
                if (Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), x, z) > (long)(ArmySystem.ChestLookOff + 2) * (ArmySystem.ChestLookOff + 2)
                    && !(u.Order[i] == UnitOrder.Move && Dist2(u.OrderX[i], u.OrderZ[i], sx, sz) <= 4))
                    go.Add(id);
            }
            if (go.Count > 0) issue(new MoveCommand(Player, go.ToArray(), sx, sz));
            return;
        }
        var open = new List<int>();
        foreach (int id in who)
        {
            int i = u.IndexOf(id);
            if (mon.OpeningChest(i) != chest.Index && sim.Ruins.CanSearch(i)) open.Add(id);
        }
        // Sent together, so that the first there waits for the rest (and looks the chest over while it waits).
        if (open.Count > 0) issue(new OpenChestCommand(Player, open.ToArray(), chest.Index));
    }

    /// <summary>The errand is over: the hurt go home to heal, all of them home if <paramref name="home"/>; with <paramref name="shun"/> the chest is left alone for a while.</summary>
    private void EndChest(Simulation sim, Building hall, Action<Command> issue, bool home, bool shun)
    {
        var u = sim.Units;
        if (shun) _shunnedChests.Add((_chestTarget, sim.Tick + ShunTicks));
        foreach (int id in _chestParty)
            if (Hurt(sim, u.IndexOf(id), HealedPercent) && !_mending.Contains(id)) _mending.Add(id);
        if (home && _chestParty.Count > 0)
        {
            var (rx, rz) = RallyAt(sim, hall, null);
            issue(new MoveCommand(Player, _chestParty.ToArray(), rx, rz));
        }
        _chestParty.Clear();
        _chestTarget = -1;
        _chestAt = sim.Tick + ChestRetryTicks;
    }
}
