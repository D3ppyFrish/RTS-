using System;
using System.Collections.Generic;

namespace Rts.Sim.Units;

// Hunting the bounties (ArmyGoal.HuntBounties; see "Bounties" under Monsters and taming in docs/rules.md): an army waits at
// its spot and goes after the monsters with a bounty on them (BountySystem) within BountyReach of it, the richest it can
// beat first (ties to the nearest), one at a time. It weighs each before it goes: its soldiers that can reach the monster
// (only shots reach a flyer; a dragon wants DragonShooters of them), their hit points together times their damage a second
// together, against the monster's and the wild beasts' round it, by BountyOdds percent; once on a hunt it keeps on while it
// still outweighs them at all. It goes where it sees the monster, else where the notice says it was last seen; got there
// and seeing nothing, it gives that one up until the monster is seen doing harm somewhere else. Nothing to hunt that it
// can beat: back to its spot, as an army holding a place.
public sealed partial class ArmySystem
{
    /// <summary>How far (columns) from an army's spot a bounty's monster can be for the army to hunt it.</summary>
    public const int BountyReach = 64;

    /// <summary>An army sets out on a hunt only outweighing the monster and the beasts round it by this many percent.</summary>
    public const int BountyOdds = 150;

    /// <summary>
    /// Once on a hunt, an army keeps on while it weighs at least this many percent of the monster and the beasts round
    /// it. Turning its back on a monster at grips cuts down those who run: at 100, an army that took its first losses
    /// against a hydra walked off from a fight it was winning and was chased down.
    /// </summary>
    public const int KeepOdds = 60;

    /// <summary>How near the monster (columns) the wild beasts are counted with it.</summary>
    public const int BountyEscort = 10;

    /// <summary>
    /// For an army hunting the bounties: the monster (unit id) it goes after at this step, or 0 (see the notes at the top).
    /// </summary>
    private int BountyToHunt(Army a)
    {
        var u = U;
        int best = 0, bestGold = -1;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Bounties.Posted)
        {
            int i = u.IndexOf(b.Target);
            if (i < 0 || u.Delving[i] || u.Aboard[i] != 0) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (def.Lair?.Kraken != null || def.IsBoat) continue; // out at sea: not for soldiers on foot
            bool kept = b.Target == a.Target;
            var (x, z, seen) = WhereIs(a, b, i);
            if (!kept && Far(x, z, a.X, a.Z, BountyReach)) continue;
            // Looked where the notice says and it is not there: given up until it is seen doing harm elsewhere.
            if (!seen && !Far(x, z, a.PosX, a.PosZ, HoldRadius * 2)) continue;
            if (!CanBeat(a, i, kept ? KeepOdds : BountyOdds)) continue;
            long d = kept ? -1 : Dist2(x, z, a.PosX, a.PosZ);
            int gold = kept ? int.MaxValue : b.Gold;
            if (gold < bestGold || gold == bestGold && (d > bestD || d == bestD && b.Target > best)) continue;
            (best, bestGold, bestD) = (b.Target, gold, d);
        }
        return best;
    }

    /// <summary>Where the army goes after bounty b's monster i: where it is if the army's player sees it, else where it was last seen.</summary>
    private (int X, int Z, bool Seen) WhereIs(Army a, Bounty b, int i)
    {
        var u = U;
        return _sim.Vision.SeesUnit(a.Owner, i) ? (u.X[i].FloorToInt(), u.Z[i].FloorToInt(), true) : (b.X, b.Z, false);
    }

    /// <summary>
    /// True if the army's soldiers not off healing that can reach monster i outweigh it and the wild beasts within
    /// <see cref="BountyEscort"/> of it by <paramref name="odds"/> percent (see the notes at the top). Both sides are
    /// weighed by the blows as they land (<see cref="BlowsOn"/>): through the other's armour, with the role table and
    /// weaknesses, a sweeping blow (<see cref="UnitDef.Splash"/>) striking several soldiers in a crowd and a boss's moves
    /// striking those in their ring who cannot step out in time (<see cref="BlowsOnArmy"/>), the monsters' healing in the
    /// fight taken off the army's blows, and no more of its soldiers striking hand to hand than there is room for round
    /// them (<see cref="MeleeRoom"/> a monster). At 100 percent it is an even fight (<see cref="Weigh(IReadOnlyList{Army}, int)"/>).
    /// Weighed by the bare damage on the unit cards, a stone giant (armour 4, a sweeping blow, a ground slam) looked a fair
    /// fight for 14 spearmen; they hardly scratched it and none came home (#666). Weighed with every ring landing on everyone
    /// and the giant at grips all the fight, an army that beat it every time was weighed at a third of it (#675).
    /// </summary>
    public bool CanBeat(Army a, int i, int odds = BountyOdds)
    {
        var w = Weigh(a, i);
        return w.Why == HuntWhy.Weighed && w.Ours * 100 > w.Theirs * odds;
    }

    /// <summary>
    /// The army weighed against monster i and the beasts round it (see <see cref="CanBeat"/>): its side and theirs (hit
    /// points together times hundredths of hit points a second together), or why it does not weigh at all.
    /// </summary>
    public readonly record struct HuntWeight(HuntWhy Why, long Ours, long Theirs, long OurHp = 0, long TheirDps = 0)
    {
        /// <summary>The army's weight in percent of theirs (0 if it does not weigh at all), at most 9999.</summary>
        public int Percent => Why != HuntWhy.Weighed ? 0 : Theirs <= 0 ? 9999 : (int)Math.Min(9999, Ours * 100 / Theirs);
    }

    /// <summary>Weighs the army's soldiers that can reach monster i against it and the wild beasts round it (see <see cref="CanBeat"/>).</summary>
    public HuntWeight Weigh(Army a, int i) => Weigh(new[] { a }, i);

    /// <summary>
    /// The same for several armies fighting it together (an army and those coming to its rescue, ArmySystem.Rescue.cs): their
    /// soldiers counted as one crowd. <see cref="HuntWeight.OurHp"/> is their hit points together and
    /// <see cref="HuntWeight.TheirDps"/> the hundredths of hit points a second the monsters take off them.
    /// </summary>
    public HuntWeight Weigh(IReadOnlyList<Army> armies, int i)
    {
        var u = U;
        var def = _sim.Content.Units[u.Def[i]];
        bool flies = def.Flight != null;
        // A nemesis (NemesisSystem.cs) takes less from every blow, least of all from the troops that scarred it, and strikes harder.
        var nemesis = _sim.Nemeses.At(i);
        int shooters = 0, n = 0, melee = 0;
        long hp = 0, dps = 0, meleeDps = 0;
        var mine = new List<UnitDef>();
        foreach (var a in armies)
        foreach (var m in a.Roll)
        {
            if (m.Healing || u.IndexOf(m.Id) is not (var j and >= 0)) continue;
            var ours = _sim.Content.Units[u.Def[j]];
            if (!ours.CanAttack || ours.Damage <= 0) continue;
            bool shoots = ours.IsRanged || ours.Role == UnitRole.Siege;
            if (flies && !shoots) continue; // up in the air only shots reach it
            if (shoots) shooters++;
            n++;
            hp += u.Hp[j];
            long blows = BlowsOn(ours, def);
            if (nemesis != null) blows = blows * (100 - NemesisSystem.GuardAgainst(nemesis.Rank, nemesis.Scar, ours)) / 100;
            if (shoots) dps += blows;
            else { melee++; meleeDps += blows; }
            mine.Add(ours);
        }
        // The monsters' blows are weighed on a spread of them, not only the first on the roll (a roll led by its knights).
        if (mine.Count > WeighedAt)
        {
            var spread = new List<UnitDef>(WeighedAt);
            for (int k = 0; k < WeighedAt; k++) spread.Add(mine[k * mine.Count / WeighedAt]);
            mine = spread;
        }
        if (n == 0) return new HuntWeight(flies ? HuntWhy.CannotReach : HuntWhy.NoSoldiers, 0, 0);
        if (def.Dragon != null && shooters < DragonShooters) return new HuntWeight(HuntWhy.TooFewShooters, 0, 0);
        long theirHp = 0, theirDps = 0, regen = 0, biggest = 0;
        int them = 0;
        int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
        for (int k = 0; k < u.Count; k++)
        {
            if (u.Owner[k] != Simulation.WildPlayer || u.Town[k] != 0 || u.Hp[k] <= 0) continue;
            if (k != i && Far(u.X[k].FloorToInt(), u.Z[k].FloorToInt(), x, z, BountyEscort)) continue;
            var beast = _sim.Content.Units[u.Def[k]];
            if (!beast.CanAttack || beast.IsGame) continue;
            them++;
            theirHp += u.Hp[k];
            biggest = Math.Max(biggest, u.Hp[k]);
            long blows = BlowsOnArmy(beast, mine, n, melee, shooters);
            if (_sim.Nemeses.At(k) is { } nk) blows = blows * (100 + NemesisEdgeOn(nk, mine)) / 100;
            theirDps += blows;
            regen += (long)beast.Regen * beast.MaxHp; // percent of its hit points a second, in hundredths
            // A boss that calls up others once wounded (the cave wyrm's brood): they have to be beaten too, and strike for
            // the second half of the fight.
            if (beast.Boss is { Summon: { } brood, SummonCount: > 0 } boss && !_sim.Combat.IsWounded(k))
            {
                theirHp += (long)brood.MaxHp * boss.SummonCount;
                theirDps += BlowsOnArmy(brood, mine, n, melee, shooters) * boss.SummonCount / 2;
            }
        }
        // Only so many can stand round a monster with a blade at once: the rest of a crowd waits its turn.
        int room = MeleeRoom * Math.Max(1, them);
        dps += melee <= room ? meleeDps : meleeDps * room / melee;
        // Their healing in the fight comes off the army's blows.
        dps = Math.Max(0, dps - regen);
        // Many at once: hit points together times damage a second together (a crowd outlasts a lone giant). Each side's
        // blows fall away as its bodies fall, one at a time: n bodies strike on average (n + 1) / 2n of the fight, so a
        // crowd weighs at about half its blows and a lone monster at all of its own; at 100 it is an even fight.
        long weightOurs = hp * dps * (n + 1) / (2L * n);
        long theirs = theirHp <= 0 ? 0 : theirHp * theirDps * (theirHp + biggest) / (2 * theirHp);
        return new HuntWeight(HuntWhy.Weighed, weightOurs, theirs, hp, theirDps);
    }

    /// <summary>Percent harder nemesis n strikes the army's soldiers like <paramref name="mine"/> on average (its scar's edge on those it scarred).</summary>
    private static int NemesisEdgeOn(Nemesis n, List<UnitDef> mine)
    {
        if (mine.Count == 0) return 0;
        int sum = 0;
        foreach (var t in mine) sum += NemesisSystem.EdgeOn(n.Rank, n.Scar, t);
        return sum / mine.Count;
    }

    /// <summary>
    /// For the army's panel: every bounty the army hunting them could go after, and how it weighs up against each, in the
    /// board's order: why it is or is not going after it.
    /// </summary>
    public List<HuntNote> HuntReport(Army a)
    {
        var u = U;
        var notes = new List<HuntNote>();
        if (a.Goal != ArmyGoal.HuntBounties) return notes;
        foreach (var b in _sim.Bounties.Posted)
        {
            int i = u.IndexOf(b.Target);
            if (i < 0) continue;
            bool kept = b.Target == a.Target;
            int needed = kept ? KeepOdds : BountyOdds;
            var def = _sim.Content.Units[u.Def[i]];
            if (u.Delving[i] || u.Aboard[i] != 0 || def.Lair?.Kraken != null || def.IsBoat)
            {
                notes.Add(new HuntNote(b, HuntWhy.OutOfReach, 0, needed, false));
                continue;
            }
            var (x, z, seen) = WhereIs(a, b, i);
            if (!kept && Far(x, z, a.X, a.Z, BountyReach)) { notes.Add(new HuntNote(b, HuntWhy.TooFar, 0, needed, false)); continue; }
            if (!seen && !Far(x, z, a.PosX, a.PosZ, HoldRadius * 2)) { notes.Add(new HuntNote(b, HuntWhy.Lost, 0, needed, false)); continue; }
            var w = Weigh(a, i);
            bool beats = w.Why == HuntWhy.Weighed && w.Ours * 100 > w.Theirs * needed;
            notes.Add(new HuntNote(b, beats ? (kept ? HuntWhy.Hunting : HuntWhy.CanBeat) : w.Why == HuntWhy.Weighed ? HuntWhy.TooStrong : w.Why,
                w.Percent, needed, kept));
        }
        return notes;
    }

    /// <summary>How many soldiers fighting hand to hand can strike one monster at once (a ring round it).</summary>
    public const int MeleeRoom = 10;

    /// <summary>How many of the army's soldiers the monsters' blows are weighed against (spread along its roll).</summary>
    private const int WeighedAt = 12;

    /// <summary>
    /// Hundredths of hit points a second a unit of type <paramref name="a"/> takes off one of type <paramref name="t"/>
    /// on average: its damage with the role table, t's weakness and, for a shade, how much of a weapon passes through,
    /// landing on each part of t's body as often as blows do from level ground, less t's armour there
    /// (<see cref="Units.Body.Damage"/>), times its blows a second.
    /// </summary>
    public long BlowsOn(UnitDef a, UnitDef t)
    {
        Fix64 m = _sim.Content.Combat.Multiplier(a.Role, t.Role);
        int weak = t.WeaknessTo(a.Role);
        if (weak > 0) m = m * (100 + weak) / 100;
        if (t.Incorporeal > 0 && a.Role != UnitRole.Caster) m = m * t.Incorporeal / 100;
        int raw = Math.Max(1, (Fix64.FromInt(a.Damage) * m).RoundToInt());
        long hit = 0;
        for (int p = 0; p < Units.Body.Parts; p++)
        {
            var part = (BodyPart)p;
            int share = Units.Body.Odds(t.Body, part);
            if (share > 0) hit += (long)share * Units.Body.Damage(raw, t.Body, part, a.Attack, t.Armour[p]);
        }
        return hit * Simulation.TicksPerSecond / Math.Max(1, a.AttackTicks);
    }

    /// <summary>
    /// Hundredths of hit points a second a monster of type <paramref name="them"/> takes off an army of
    /// <paramref name="n"/> soldiers like <paramref name="mine"/>, <paramref name="melee"/> of them fighting hand to hand
    /// and <paramref name="shooters"/> shooting: its blows on them on average, while it is not winding up a boss move or
    /// standing spent after one (<see cref="BossBusyPermille"/>), on as many as a sweeping blow reaches in the crowd round
    /// it (<see cref="SplashHits"/>), and its boss moves: each on the soldiers standing in its ring (those at grips with it
    /// for a move round itself or its foe, the shooters for one at the back line) who cannot step out of it in time
    /// (<see cref="CaughtPercent"/>), as often as it comes round (those kept for when it is wounded for half the fight).
    /// </summary>
    private long BlowsOnArmy(UnitDef them, List<UnitDef> mine, int n, int melee, int shooters)
    {
        if (mine.Count == 0) return 0;
        long blows = 0;
        foreach (var t in mine) blows += BlowsOn(them, t);
        // Round it: those at grips with it, as many as there is room for; with none, the shooters it walks onto, spread out.
        int crowd = melee > 0 ? Math.Min(melee, MeleeRoom) : 0;
        int swept = crowd > 0 ? Math.Min(crowd, SplashHits(them.Splash, n)) : SpreadHits(them.Splash, n);
        int chase = ChasePercent(them, mine);
        blows = blows / mine.Count * swept * chase / 100;
        if (them.Boss is not { } boss) return blows;
        blows = blows * (1000 - BossBusyPermille(boss)) / 1000;
        foreach (var move in boss.Moves)
        {
            if (move.Damage <= 0) continue;
            long hit = 0, caught = 0;
            foreach (var t in mine)
            {
                hit += 100L * Units.Body.Damage(move.Damage, t.Body, BodyPart.Torso, move.Attack, t.Armour[(int)BodyPart.Torso]);
                caught += CaughtPercent(move, t);
            }
            int r = Math.Max(1, move.Radius.FloorToInt());
            int standing = move.At == BossAim.Far ? (shooters > 0 ? shooters : n) : (crowd > 0 ? crowd : n);
            long more = hit / mine.Count * Math.Min(standing, 1 + r * r) * caught / mine.Count / 100
                * Simulation.TicksPerSecond / Math.Max(1, move.EveryTicks);
            if (move.At != BossAim.Far) more = more * chase / 100; // it has to close with them first
            blows += move.Wounded ? more / 2 : more; // kept for its second half
        }
        return blows;
    }

    /// <summary>
    /// Percent of a fight a monster of type <paramref name="them"/> fighting hand to hand is at grips with soldiers like
    /// <paramref name="mine"/>: one slower than them on average is stepped back from and run rings round (archers skirmish,
    /// soldiers dive out of its blows and moves), so it spends much of the fight walking after them: its pace over theirs,
    /// cubed. In headless fights a stone giant (pace 3) against spearmen and archers (pace 4) swung at a fifth of its rate.
    /// A flyer, a shooter or one at least as fast as them is at grips all the fight.
    /// </summary>
    public static int ChasePercent(UnitDef them, List<UnitDef> mine)
    {
        if (them.IsRanged || them.Flight != null || mine.Count == 0) return 100;
        Fix64 pace = Fix64.Zero;
        foreach (var t in mine) pace += t.Speed;
        pace /= mine.Count;
        if (them.Speed >= pace || pace <= Fix64.Zero) return 100;
        Fix64 share = them.Speed / pace;
        return Math.Max(1, (share * share * share * 100).FloorToInt());
    }

    /// <summary>How many of n soldiers in a crowd a blow sweeping <paramref name="splash"/> columns round its target strikes.</summary>
    public static int SplashHits(Fix64 splash, int n) => splash <= Fix64.Zero ? 1 : Math.Min(n, 1 + (splash * 2).FloorToInt());

    /// <summary>How many of n shooters standing apart a blow sweeping <paramref name="splash"/> columns round its target strikes.</summary>
    public static int SpreadHits(Fix64 splash, int n) => splash <= Fix64.Zero ? 1 : Math.Min(n, 1 + splash.FloorToInt());

    /// <summary>
    /// The least percent of the soldiers in a boss move's ring weighed as caught by it: knocked down, hemmed in or holding
    /// their ground, some never get out however long the wind-up.
    /// </summary>
    public const int CaughtLeast = 25;

    /// <summary>
    /// Percent of the soldiers like <paramref name="t"/> standing anywhere in boss move <paramref name="move"/>'s ring that
    /// cannot step out of it before it lands (CombatSystem.Bosses.cs): they see the wind-up after
    /// <see cref="CombatSystem.ReactTicks"/> and walk straight out to <see cref="CombatSystem.DodgeMargin"/> past its edge,
    /// so those nearer its middle than the radius and margin less the way they walk in the time left are caught; at least
    /// <see cref="CaughtLeast"/>.
    /// </summary>
    public static int CaughtPercent(BossMoveDef move, UnitDef t)
    {
        Fix64 r = Fix64.Max(Fix64.One, move.Radius);
        Fix64 walk = t.Speed * Math.Max(0, move.WindupTicks - CombatSystem.ReactTicks) / Simulation.TicksPerSecond;
        Fix64 inner = r + CombatSystem.DodgeMargin - walk; // nearer the middle than this, it is still in the ring as it lands
        if (inner <= Fix64.Zero) return CaughtLeast;
        if (inner >= r) return 100;
        int share = (inner * inner * 100 / (r * r)).FloorToInt();
        return Math.Max(CaughtLeast, share);
    }

    /// <summary>
    /// Thousandths of a fight a boss spends winding up its moves or standing spent after them (cracked open), striking
    /// no one (the moves kept for when it is wounded for half the fight).
    /// </summary>
    public static int BossBusyPermille(BossDef boss)
    {
        long busy = 0;
        foreach (var move in boss.Moves)
        {
            long share = 1000L * (move.WindupTicks + move.ExposedTicks) / Math.Max(1, move.EveryTicks);
            busy += move.Wounded ? share / 2 : share;
        }
        return (int)Math.Min(900, busy);
    }

    /// <summary>The army hunting the bounties marches on its quarry (<see cref="Army.Target"/>), or back to its spot.</summary>
    private void HuntStep(Army a, List<int> body)
    {
        var u = U;
        if (a.Target != 0 && _sim.Bounties.On(a.Target) is { } b && u.IndexOf(a.Target) is var i and >= 0)
        {
            var (x, z, _) = WhereIs(a, b, i);
            if (body.Count > 0) March(a, body, x, z, x + x - a.PosX, z + z - a.PosZ);
            return;
        }
        var back = new List<int>();
        foreach (int j in body)
            if (Far(u.X[j].FloorToInt(), u.Z[j].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) back.Add(j);
        if (back.Count > 0) March(a, back, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
    }
}

/// <summary>Why an army hunting the bounties is or is not going after one (see <see cref="ArmySystem.HuntReport"/>).</summary>
public enum HuntWhy : byte
{
    /// <summary>Weighed up (for <see cref="ArmySystem.Weigh"/>; the report says which way it came out).</summary>
    Weighed,
    /// <summary>On the hunt for it now.</summary>
    Hunting,
    /// <summary>It outweighs it: it goes after it once it is the richest it can beat.</summary>
    CanBeat,
    /// <summary>It does not outweigh it by enough.</summary>
    TooStrong,
    /// <summary>Further from the army's spot than it hunts.</summary>
    TooFar,
    /// <summary>Not where the board says, and not seen since.</summary>
    Lost,
    /// <summary>At sea or under the ground.</summary>
    OutOfReach,
    /// <summary>A flyer, and the army has nothing that shoots.</summary>
    CannotReach,
    /// <summary>A dragon, and the army has too few shooters to bring it down.</summary>
    TooFewShooters,
    /// <summary>No soldiers fit to fight.</summary>
    NoSoldiers,
}

/// <summary>A bounty as the army hunting them sees it: why it does or does not go after it, its weight in percent of the monster's, and the percent it needs.</summary>
public readonly record struct HuntNote(Bounty Bounty, HuntWhy Why, int Percent, int Needed, bool Kept);
