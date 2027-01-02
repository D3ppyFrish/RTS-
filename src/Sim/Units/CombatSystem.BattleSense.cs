namespace Rts.Sim.Units;

/// <summary>
/// Battle sense (see "Battle sense" in docs/rules.md): how a player's soldier picks whom to fight on its own. It does
/// not simply take the nearest enemy it sees; it weighs each by how near it is (<see cref="TargetWeight"/>): an enemy it
/// can hit from where it stands, one its role is strong against and one nearly dead count as nearer, and one that
/// cannot fight back (a worker, a caravan) or has broken and runs as further, so soldiers fight soldiers first, finish the wounded and go for
/// the enemies they beat. A soldier chasing a target out of its reach turns on an enemy it can hit now
/// (<see cref="BetterTarget"/>) instead of walking past it. Wild monsters keep to the nearest. All is worked out from
/// the state of the tick, so there is nothing to keep.
/// </summary>
public sealed partial class CombatSystem
{
    /// <summary>Weight (percent of the squared distance) of an enemy unit i can hit from where it stands.</summary>
    public const int InReachWeight = 25;

    /// <summary>Weight of an enemy whose role unit i's role is strong against (see <c>data/roles.json</c>).</summary>
    public const int StrongWeight = 50;

    /// <summary>
    /// Weight of an enemy caster channelling a grand spell, or of an enemy marked for death by the unit's side's Mark of a
    /// Thousand Blades: everyone in reach goes for it first.
    /// </summary>
    public const int RitualWeight = 30;

    /// <summary>Weight of an enemy down to a third of its hit points or less: finish it off.</summary>
    public const int WoundedWeight = 50;

    /// <summary>Weight of an enemy that cannot fight back (a worker, a caravan, a cart): soldiers fight soldiers first.</summary>
    public const int HarmlessWeight = 300;

    /// <summary>Weight of an enemy that has broken and runs: let it go and fight those still fighting.</summary>
    public const int RoutingWeight = 400;

    /// <summary>
    /// Weight of an enemy flyer up in the air, for a unit that shoots: only shots reach it there, so archers and towers
    /// turn on flyers first and leave the enemy on foot to their own melee (see "Flyers" under Combat in docs/rules.md).
    /// </summary>
    public const int SkyWeight = 25;

    /// <summary>True if unit i weighs its targets (a player's unit), false if it takes the nearest (wild monsters).</summary>
    private bool Sensible(int i) => U.Owner[i] < Simulation.WildPlayer && U.Town[i] == 0;

    /// <summary>
    /// The squared distance d from unit i to enemy j, weighed for battle sense: lower is a better target. Weights
    /// multiply, so a wounded enemy i is strong against, within its reach, counts as very near indeed.
    /// </summary>
    public Fix64 TargetWeight(int i, UnitDef def, int j, Fix64 d)
    {
        var u = U;
        var target = Def(j);
        int w = 100;
        Fix64 reach = Reach(i, def, j);
        if (d <= reach * reach && (def.IsRanged || System.Math.Abs(u.Y[i] - u.Y[j]) <= MeleeHeight)) w = w * InReachWeight / 100;
        if (Rules.StrongAgainst(def.Role, target.Role)) w = w * StrongWeight / 100;
        // Guarding the back line: a melee soldier peels an enemy off its side's archers, casters and healers (CombatSystem.BackLine.cs).
        if (!def.IsRanged && ThreatensBackLine(i, j)) w = w * BackLineWeight / 100;
        // Fighting as a group (CombatSystem.Tactics.cs): archers shoot what their side already shoots, riders go for the back line.
        if (Focuses(def) && Focused(i, j)) w = w * FocusWeight / 100;
        if (Flanks(def) && InBackLine(j)) w = w * FlankWeight / 100;
        // A rider picks its charge: around braced spears, onto the wavering and the open flank (CombatSystem.Charges.cs).
        if (Flanks(def)) w = w * ChargeWeight(i, j) / 100;
        // An enemy to set off an elemental combo on: lightning into the water, a heavy blow on the frozen, fire on the ice (CombatSystem.Elements.cs).
        if (Combo(i, def, j)) w = w * ComboWeight / 100;
        // A rival's caster channelling a grand spell (cut it down and the spell breaks), or an enemy its side marked for death (GrandSpellSystem.cs).
        if (_sim.GrandSpells.Any && _sim.GrandSpells.Exposed(i, j)) w = w * RitualWeight / 100;
        // An ooze: shots, fire and magic go for it, blades leave one that splits, everyone frees their own (CombatSystem.Oozes.cs).
        if (target.Ooze != null) w = w * OozePercent(i, def, j, target) / 100;
        // A flyer carrying one of its side off: shoot it down so it lets go (CombatSystem.Talons.cs).
        if (u.Clutch[j] != 0 && CarriesOneOf(j, u.Owner[i])) w = w * (def.IsRanged ? CarrierWeight : CarrierMeleeWeight) / 100;
        // An enemy that has left itself open or stands alone (CombatSystem.Openings.cs).
        w = w * OpeningPercent(j) / 100;
        // A hero sizes up enemy heroes and bosses, finishes the wounded and guards its side's other heroes (CombatSystem.HeroTactics.cs).
        if (def.Hero && Tactical(i)) w = w * HeroWeight(i, j, target) / 100;
        // Everyone covers their heroes: an enemy fighting one counts as nearer.
        if (u.Target[j] != 0 && GuardsHero(i, j)) w = w * GuardWeight / 100;
        if (u.Rout[j] > 0) w = w * RoutingWeight / 100;
        else if (u.Hp[j] * 3 <= _sim.MaxHpOf(j)) w = w * WoundedWeight / 100;
        if (def.IsRanged && target.Flies && Aloft(j)) w = w * SkyWeight / 100;
        // In a gale, a shooter turns on the enemy its shots fly to with the wind (CombatSystem.Wind.cs).
        if (def.IsRanged && _sim.Conditions.Windy) w = w * WindWeight(i, def, j) / 100;
        // A flyer is a raider: it goes over the line for the workers, carts and caravans as readily as for soldiers.
        if (def.Role != UnitRole.Flyer && (!target.CanAttack || target.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler)) w = w * HarmlessWeight / 100;
        return w == 100 ? d : d * w / 100;
    }

    /// <summary>
    /// For a unit chasing target t it cannot reach yet: an enemy it can hit from where it stands, worth turning on
    /// instead (the best by <see cref="TargetWeight"/>), or -1. Only on its own fights (not an attack order, a guard
    /// or holding its ground), a few times a second.
    /// </summary>
    private int BetterTarget(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Sensible(i) || (_sim.Tick + u.Id[i]) % AcquireInterval != 0) return -1;
        if (u.Combat[i] is CombatOrder.Attack or CombatOrder.Guard || HoldsGround(i, u.Combat[i])) return -1;
        if (Within(i, t, Reach(i, def, t)) && (def.IsRanged || System.Math.Abs(u.Y[i] - u.Y[t]) <= MeleeHeight)) return -1;
        int n = Nearest(i, def);
        if (n < 0 || n == t || TooClose(i, def, n)) return -1;
        // A rider riding round the line for the enemy's archers does not stop for the soldiers it passes (CombatSystem.Tactics.cs).
        if (Flanks(def) && InBackLine(t) && !InBackLine(n)) return -1;
        int dy = u.Y[i] - u.Y[n];
        if (!def.IsRanged && System.Math.Abs(dy) > MeleeHeight) return -1;
        return Within(i, n, Reach(i, def, n)) ? n : -1;
    }

    /// <summary>How near (columns) a melee enemy comes before a skirmisher steps back from it.</summary>
    public const int KiteRadius = 3;

    /// <summary>How far (columns) a skirmisher steps back.</summary>
    public const int KiteStep = 4;

    /// <summary>
    /// Skirmishing: unit i has just shot unit t. A player's unit of the ranged role (not casters, not a machine, not on a wall, not
    /// holding its ground, guarding or in a shield wall) with a melee enemy within <see cref="KiteRadius"/> columns
    /// that is no faster than it (its target, or the one that last hit it) steps <see cref="KiteStep"/> columns
    /// straight away from it while it readies the next shot, then shoots again. It does not step down or up more than a
    /// block, and keeps its orders.
    /// </summary>
    private void StepBack(int i, UnitDef def, int t)
    {
        var u = U;
        if (!Sensible(i) || def.Role != UnitRole.Ranged || def.Machine || def.IsBoat || def.Lobs || def.MinRange > Fix64.Zero) return;
        if (u.ShieldWall[i] || u.Combat[i] == CombatOrder.Guard || HoldsGround(i, u.Combat[i]) || _sim.Economy.WallUnder(i) != null) return;
        int th = Menace(i, def, t);
        if (th < 0 && u.HitBy[i] != 0) th = Menace(i, def, u.IndexOf(u.HitBy[i]));
        if (th < 0) return;
        int gx, gz;
        if (Cover(i, th, out var cx, out var cz))
        {
            // Behind the nearest melee soldier of its side, so the enemy has to go through the line (CombatSystem.BackLine.cs).
            (gx, gz) = (cx.FloorToInt(), cz.FloorToInt());
        }
        else
        {
            Fix64 dx = u.X[i] - u.X[th], dz = u.Z[i] - u.Z[th];
            Fix64 len = Fix64.Sqrt(dx * dx + dz * dz);
            if (len <= Fix64.Zero) return;
            (gx, gz) = ((u.X[i] + dx * KiteStep / len).FloorToInt(), (u.Z[i] + dz * KiteStep / len).FloorToInt());
        }
        if (gx < 0 || gz < 0 || gx >= _sim.World.SizeX || gz >= _sim.World.SizeZ) return;
        var (sx, sz, sy) = _sim.StandingGoal(gx, gz, u.Y[i]);
        if (System.Math.Abs(sy - u.Y[i]) > 1 || System.Math.Abs(sx - gx) > 1 || System.Math.Abs(sz - gz) > 1) return;
        _sim.SendUnit(i, sx, sz, sy);
        u.Kite[i] = def.AttackTicks;
    }

    /// <summary>Unit j if it is a melee enemy of unit i still fighting, within <see cref="KiteRadius"/> and no faster than i; else -1.</summary>
    private int Menace(int i, UnitDef def, int j)
    {
        var u = U;
        if (j < 0 || u.Hp[j] <= 0 || !Hostile(u.Owner[i], u.Owner[j]) || u.Subdued[j] || u.Rout[j] > 0) return -1;
        var d = Def(j);
        if (!d.CanAttack || d.IsRanged || d.BuildingsOnly || d.Role is UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler || d.Speed > def.Speed) return -1;
        return Within(i, j, Fix64.FromInt(KiteRadius)) ? j : -1;
    }
}
