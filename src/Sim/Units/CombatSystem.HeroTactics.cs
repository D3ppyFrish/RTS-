using System;
using System.Collections.Generic;
using Rts.Sim.Content;
using Rts.Sim.Economy;

namespace Rts.Sim.Units;

/// <summary>
/// Hero tactics (see "Hero tactics" in docs/rules.md): a player's hero fighting on its own fights like a hero, not like
/// any soldier, as boldly as its player sets it (<see cref="UnitStore.Boldness"/>, <see cref="HeroBoldnessCommand"/>).
/// <list type="bullet">
/// <item><b>Sizing up</b> (<see cref="Beats"/>): an enemy hero or a wild boss in sight is weighed against the hero, each
/// with half of the fighters of their own side round them: one it is a match for (by its boldness) it goes for
/// (<see cref="DuelWeight"/>), one it is not it leaves to the others (<see cref="OutmatchedWeight"/>).</item>
/// <item><b>Finishing</b>: with a finishing blow learned it goes for the enemies under the blow's mark
/// (<see cref="FinishWeight"/>).</item>
/// <item><b>Guarding</b>: it, and every soldier of its side, goes for an enemy that is fighting another hero of its side (<see cref="GuardWeight"/>).</item>
/// <item><b>Pulling out</b> (<see cref="StepHeroTactics"/>): hurt to its boldness's mark (<see cref="PullOutPercent"/>;
/// higher when what hits it is a hero or boss it is no match for) with an enemy on it, a hero not in an army walks out of
/// the fight to a healer of its side in sight, else its nearest town hall, else away from the enemy, and once it is fit
/// again (<see cref="ArmySystem.HealedPercent"/>) goes back to where it left the fight, fighting on the way. A melee hero
/// with a healer in sight is patched up as any soldier (CombatSystem.PatchUp.cs), and an army's hero is sent home by its
/// army: both at the same mark (<see cref="Hurt"/>).</item>
/// </list>
/// Only on its own fights: a hero given an attack, a guard, a plain move or told to hold its ground does as it is told, and
/// any order calls off its going back. The weights are worked out from the tick's state; only the going back is kept.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy hero or boss the hero is a match for: it seeks them out.</summary>
    public const int DuelWeight = 30;

    /// <summary>Weight of an enemy hero or boss the hero is no match for: it leaves it to the others.</summary>
    public const int OutmatchedWeight = 400;

    /// <summary>Weight of an enemy under the mark of the hero's finishing blow.</summary>
    public const int FinishWeight = 30;

    /// <summary>Weight of an enemy fighting another hero of the hero's side.</summary>
    public const int GuardWeight = 50;

    /// <summary>Columns round each side's hero or boss whose fighters count, at half, when one sizes up the other.</summary>
    public const int HelpRadius = 8;

    /// <summary>Hit points (percent) more at which a hero pulls out when what hits it is a hero or boss it is no match for.</summary>
    public const int OutmatchedExtra = 20;

    /// <summary>Columns within which an enemy fighter counts as on a hurt hero.</summary>
    public const int ThreatRadius = 6;

    /// <summary>Furthest (columns) a hero pulls out to its town hall; further off it steps away from the enemy instead.</summary>
    public const int PullOutReach = 120;

    /// <summary>Columns a hero with no healer or hall near steps away from the enemy.</summary>
    public const int PullOutStep = 14;

    /// <summary>Ticks between a hero's looks at whether to pull out or go back.</summary>
    public const int TacticsTicks = Tps / 2;

    private readonly List<int> _heroNear = new();

    /// <summary>Heroes that pulled out of a fight on their own since the match began.</summary>
    public long HeroPullOuts { get; private set; }
    /// <summary>Heroes that went back to the fight once fit.</summary>
    public long HeroRejoins { get; private set; }

    /// <summary>True if unit i is a player's hero (not an illusion) fighting with hero tactics (not set to Off).</summary>
    public bool Tactical(int i)
    {
        var u = U;
        return u.Owner[i] < Simulation.WildPlayer && u.Boldness[i] != HeroBoldness.Off && u.Illusion[i] == 0 && Def(i).Hero;
    }

    /// <summary>Hit points (percent of its most) at or under which unit i counts as hurt: its boldness's mark for a hero with tactics.</summary>
    public int HurtPercent(int i)
    {
        if (!Tactical(i)) return RetreatPercent;
        var u = U;
        int mark = PullOutPercent(u.Boldness[i]);
        if (u.HitBy[i] != 0 && u.IndexOf(u.HitBy[i]) is var by and >= 0 && Sizable(by) && !Beats(i, by)) mark += OutmatchedExtra;
        return mark;
    }

    /// <summary>The hit points (percent) at which a hero of this boldness pulls out.</summary>
    public static int PullOutPercent(HeroBoldness b) => b switch
    {
        HeroBoldness.Cautious => 50,
        HeroBoldness.Bold => 20,
        _ => RetreatPercent,
    };

    /// <summary>How much stronger (percent) a hero of this boldness wants its side to be than the enemy hero or boss's.</summary>
    public static int MarginPercent(HeroBoldness b) => b switch
    {
        HeroBoldness.Cautious => 150,
        HeroBoldness.Bold => 60,
        _ => 100,
    };

    /// <summary>True if unit j is one a hero sizes up: another player's hero, a wild boss or a colossus.</summary>
    private bool Sizable(int j)
    {
        var d = Def(j);
        return U.Illusion[j] == 0 && (d.Hero ? U.Owner[j] < Simulation.WildPlayer : d.Boss != null && (U.Owner[j] == Simulation.WildPlayer || d.Colossus != null));
    }

    /// <summary>A unit's might: its hit points times its damage a second (as an army weighs a unit).</summary>
    private long Might(int i)
    {
        var def = Def(i);
        if (!def.CanAttack || def.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) return 0;
        return (long)Math.Max(0, U.Hp[i]) * def.Damage * Tps / Math.Max(1, def.AttackTicks);
    }

    /// <summary>Unit i's might and half that of the fighters of its side within <see cref="HelpRadius"/> columns.</summary>
    private long SideMight(int i)
    {
        var u = U;
        long might = Might(i), help = 0;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(HelpRadius), MeleeSearchHeight, u.Owner[i], allies: true, _heroNear);
        foreach (int k in _heroNear)
            if (k != i && u.Hp[k] > 0 && u.Rout[k] == 0 && u.Illusion[k] == 0) help += Might(k);
        return might + help / 2;
    }

    /// <summary>True if hero i, with its side round it, is a match for enemy hero or boss j by its boldness.</summary>
    public bool Beats(int i, int j) => SideMight(i) * 100 >= SideMight(j) * MarginPercent(U.Boldness[i]);

    /// <summary>The hero's own weighing of enemy j (percent), on top of battle sense; 100 for no change.</summary>
    private int HeroWeight(int i, int j, UnitDef target)
    {
        var u = U;
        int w = 100;
        if (Sizable(j))
        {
            w = w * (Beats(i, j) ? DuelWeight : OutmatchedWeight) / 100;
        }
        else if (!target.Machine && !target.IsBoat && _sim.Heroes.Skill(i, HeroSkillKind.Finisher) is { } fin
                 && (long)u.Hp[j] * 100 <= (long)_sim.MaxHpOf(j) * fin.Percent)
            w = w * FinishWeight / 100;
        return w;
    }

    /// <summary>True if enemy j is fighting a hero of unit i's side other than i.</summary>
    private bool GuardsHero(int i, int j)
    {
        var u = U;
        int t = u.IndexOf(u.Target[j]);
        return t >= 0 && t != i && u.Owner[t] == u.Owner[i] && u.Illusion[t] == 0 && Def(t).Hero;
    }

    /// <summary>
    /// Twice a second: a hurt hero not in an army with an enemy on it pulls out of the fight, and one that pulled out and
    /// is fit again goes back (see the class notes). Gives the same orders a player can.
    /// </summary>
    internal void StepHeroTactics()
    {
        if (_sim.Tick % TacticsTicks != 0) return;
        var u = U;
        for (int i = 0; i < u.Count; i++)
        {
            if (u.Hp[i] <= 0 || !Tactical(i) || u.Aboard[i] != 0 || u.Rout[i] > 0 || u.Subdued[i] || InDuel(i)) continue;
            if (u.Rejoin[i] != 0 && GoBack(i)) continue;
            PullOut(i);
        }
    }

    /// <summary>True if hero i is fighting on its own: no attack, guard or plain move of the player's, no job, not holding its ground.</summary>
    private bool OwnFight(int i)
    {
        var u = U;
        if (u.Job[i] != UnitJob.None || u.PatchingUp[i] || Holding(i)) return false;
        if (u.Combat[i] is not (CombatOrder.Auto or CombatOrder.AttackMove or CombatOrder.Patrol or CombatOrder.PatrolArea)) return false;
        return !(u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i));
    }

    private void PullOut(int i)
    {
        var u = U;
        if (!OwnFight(i) || !Hurt(i)) return;
        if (_sim.Armies.Of(u.Id[i]) != null) return; // its army sends it home or to a healer (ArmySystem)
        int foe = u.HitBy[i] != 0 ? u.IndexOf(u.HitBy[i]) : -1;
        if (foe < 0) foe = NearestThreat(i);
        if (foe < 0) return;
        var def = Def(i);
        // The enemy it fights is about to fall: it finishes it first.
        if (Winning(i)) return;
        // A melee hero with a healer in sight is patched up behind it (CombatSystem.PatchUp.cs).
        if (Patchable(i, def) && FieldHealer(i) >= 0) return;
        int owner = u.Owner[i], ux = u.X[i].FloorToInt(), uz = u.Z[i].FloorToInt();
        // Where it goes back to: where it was going, fighting, or else where it stands.
        int bx = ux, bz = uz;
        if (u.FightsOnTheWay(i)) (bx, bz) = (u.DestX[i], u.DestZ[i]);
        int x, z, y;
        int h = FieldHealer(i);
        if (h >= 0)
            (x, z, y) = (u.X[h].FloorToInt(), u.Z[h].FloorToInt(), u.Y[h]);
        else if (HeroCover(i, foe) is var (cx, cz))
            (x, z, y) = (cx, cz, u.Y[i]);
        else if (Outrun(i))
            return; // nowhere to go that the enemy on it would not run it down first: it fights on
        else if (HallNear(owner, ux, uz) is { } hall && _sim.Economy.AccessSpot(hall, out x, out z, out y))
        {
            if (hall.ColumnDistance(ux, uz) <= HomeRadius) return; // home already: it fights for it
        }
        else
        {
            Fix64 dx = u.X[i] - u.X[foe], dz = u.Z[i] - u.Z[foe];
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            if (len <= Fix64.Zero) return;
            x = Math.Clamp((u.X[i] + dx * PullOutStep / len).FloorToInt(), 0, _sim.World.SizeX - 1);
            z = Math.Clamp((u.Z[i] + dz * PullOutStep / len).FloorToInt(), 0, _sim.World.SizeZ - 1);
            y = u.Y[i];
        }
        _sim.Issue(new MoveCommand(owner, new[] { u.Id[i] }, x, z, y));
        u.Rejoin[i] = bx * 65536 + bz + 1; // after the order, which calls off any earlier going back
        HeroPullOuts++;
    }

    /// <summary>Hero i pulled out earlier: true if it is still on its way or healing, or went back now.</summary>
    private bool GoBack(int i)
    {
        var u = U;
        if (u.Order[i] != UnitOrder.Idle || u.Combat[i] != CombatOrder.Auto || u.Job[i] != UnitJob.None) return u.Order[i] == UnitOrder.Move;
        if ((long)u.Hp[i] * 100 < (long)_sim.MaxHpOf(i) * ArmySystem.HealedPercent) return u.Target[i] == 0;
        int packed = u.Rejoin[i] - 1;
        int x = packed / 65536, z = packed % 65536;
        _sim.Issue(new AttackMoveCommand(u.Owner[i], new[] { u.Id[i] }, x, z));
        u.Rejoin[i] = 0;
        HeroRejoins++;
        return true;
    }

    /// <summary>Columns round a hurt hero within which its side's fighters can cover it as it pulls out.</summary>
    public const int HeroCoverRadius = 16;

    /// <summary>Columns behind its side's fighters (away from the enemy) a hero pulls out to.</summary>
    public const int HeroCoverGap = 5;

    /// <summary>
    /// Where hero i can pull out to behind its side: <see cref="HeroCoverGap"/> columns beyond the middle of its side's
    /// fighters within <see cref="HeroCoverRadius"/> columns (two at least), on the side away from enemy foe; or null.
    /// </summary>
    private (int X, int Z)? HeroCover(int i, int foe)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(HeroCoverRadius), MeleeSearchHeight, u.Owner[i], allies: true, _heroNear);
        Fix64 sx = Fix64.Zero, sz = Fix64.Zero;
        int n = 0;
        foreach (int k in _heroNear)
        {
            if (k == i || u.Hp[k] <= 0 || u.Rout[k] > 0 || u.Illusion[k] != 0 || Might(k) == 0) continue;
            sx += u.X[k];
            sz += u.Z[k];
            n++;
        }
        if (n < 2) return null;
        Fix64 mx = sx / n, mz = sz / n;
        Fix64 dx = mx - u.X[foe], dz = mz - u.Z[foe];
        Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
        if (len <= Fix64.Zero) return null;
        int x = Math.Clamp((mx + dx * HeroCoverGap / len).FloorToInt(), 0, _sim.World.SizeX - 1);
        int z = Math.Clamp((mz + dz * HeroCoverGap / len).FloorToInt(), 0, _sim.World.SizeZ - 1);
        return (x, z);
    }

    /// <summary>True if an enemy melee fighter within <see cref="ThreatRadius"/> columns of hero i is faster than it: walking off would only give it its back.</summary>
    private bool Outrun(int i)
    {
        var u = U;
        var speed = Def(i).Speed;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(ThreatRadius), MeleeSearchHeight, u.Owner[i], allies: false, _heroNear);
        foreach (int j in _heroNear)
        {
            if (u.Hp[j] <= 0 || u.Rout[j] > 0 || u.Subdued[j] || Might(j) == 0) continue;
            var d = Def(j);
            if (!d.IsRanged && d.Speed > speed) return true;
        }
        return false;
    }

    /// <summary>A unit's damage a second, in hundredths.</summary>
    private long Dps(int i)
    {
        var def = Def(i);
        return (long)def.Damage * 100 * Tps / Math.Max(1, def.AttackTicks);
    }

    /// <summary>
    /// True if hero i's target falls in well under half the time the enemies on it (within <see cref="ThreatRadius"/>
    /// columns) take to bring it down: it finishes the fight before it pulls out.
    /// </summary>
    private bool Winning(int i)
    {
        var u = U;
        int t = u.Target[i] != 0 ? u.IndexOf(u.Target[i]) : -1;
        if (t < 0 || u.Hp[t] <= 0) return false;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(ThreatRadius), MeleeSearchHeight, u.Owner[i], allies: false, _heroNear);
        long threat = 0;
        foreach (int j in _heroNear)
            if (u.Hp[j] > 0 && u.Rout[j] == 0 && !u.Subdued[j] && Might(j) > 0) threat += Dps(j);
        if (threat == 0) return true;
        // Time to kill the target (its hit points over our blows) under half the time to fall (ours over theirs).
        return (long)u.Hp[t] * threat * 2 <= (long)u.Hp[i] * Dps(i);
    }

    /// <summary>True if hero i pulled out of a fight and is not fit yet: it holds its ground, striking only what comes in reach.</summary>
    public bool HeroRecovering(int i) => U.Rejoin[i] != 0 && (long)U.Hp[i] * 100 < (long)_sim.MaxHpOf(i) * ArmySystem.HealedPercent;

    /// <summary>The nearest enemy fighter within <see cref="ThreatRadius"/> columns of hero i, or -1.</summary>
    private int NearestThreat(int i)
    {
        var u = U;
        Near(u.X[i], u.Y[i], u.Z[i], Fix64.FromInt(ThreatRadius), MeleeSearchHeight, u.Owner[i], allies: false, _heroNear);
        int best = -1;
        Fix64 bestD = Fix64.MaxValue;
        foreach (int j in _heroNear)
        {
            if (u.Hp[j] <= 0 || u.Rout[j] > 0 || u.Subdued[j] || Might(j) == 0) continue;
            Fix64 d = Dist2(i, j);
            if (d < bestD || (d == bestD && u.Id[j] < u.Id[best])) (best, bestD) = (j, d);
        }
        return best;
    }

    /// <summary>The player's finished town hall nearest column (x, z) within <see cref="PullOutReach"/> columns (ties to the lower id), or null.</summary>
    private Building? HallNear(int player, int x, int z)
    {
        Building? best = null;
        long bestD = (long)PullOutReach * PullOutReach + 1;
        foreach (var b in Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long d = b.CentreDistance2(x, z);
            if (d >= bestD) continue;
            best = b;
            bestD = d;
        }
        return best;
    }

    /// <summary>Sets how boldly the player's units fight as heroes (see <see cref="HeroBoldness"/>).</summary>
    internal void Apply(HeroBoldnessCommand c)
    {
        if (!Enum.IsDefined(c.Boldness)) return;
        foreach (int i in _sim.OwnedUnits(c))
        {
            U.Boldness[i] = c.Boldness;
            if (c.Boldness == HeroBoldness.Off) U.Rejoin[i] = 0;
        }
    }

    /// <summary>The units were given another order: those that pulled out no longer go back on their own.</summary>
    internal void CallOffRejoin(UnitsCommand c)
    {
        var u = U;
        foreach (int id in c.Units)
            if (u.IndexOf(id) is var i and >= 0 && u.Owner[i] == c.PlayerId) u.Rejoin[i] = 0;
    }
}
