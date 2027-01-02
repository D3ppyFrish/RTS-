using System;
using System.Linq;

namespace Rts.Sim;

/// <summary>
/// Player orders. In lockstep multiplayer only commands are sent over the network;
/// every machine applies them on the same tick and must end in the same state.
/// </summary>
public abstract record Command(int PlayerId);

public sealed record DigCommand(int PlayerId, int X, int Y, int Z) : Command(PlayerId);

public sealed record PlaceCommand(int PlayerId, int X, int Y, int Z, BlockType Block) : Command(PlayerId);

/// <summary>Base for commands that act on a set of the player's units (by id).</summary>
public abstract record UnitsCommand(int PlayerId, int[] Units) : Command(PlayerId)
{
    public virtual bool Equals(UnitsCommand? other) =>
        other is not null && other.GetType() == GetType() && PlayerId == other.PlayerId && Units.AsSpan().SequenceEqual(other.Units);

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(GetType());
        h.Add(PlayerId);
        foreach (var u in Units) h.Add(u);
        return h.ToHashCode();
    }
}

/// <summary>
/// Walk the units to block column (X, Z), standing at level Y (feet height; -1 means the top of the
/// column, which is what a click on the surface gives).
/// </summary>
public sealed record MoveCommand(int PlayerId, int[] Units, int X, int Z, int Y = -1) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(MoveCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z && Y == other.Y;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z, Y);
}

/// <summary>
/// Move the units in formation (see <see cref="Units.Formations"/>). With two different ends, they spread out
/// along the line from column (X1, Z1) to (X2, Z2), facing forward from it, melee troops in front and ranged
/// troops behind; with both ends the same, they move to that column keeping their shape. Either way they go
/// at the speed of the slowest of them, so the formation holds together. With <paramref name="Attack"/> it
/// is an attack-move: they fight what they meet on the way, then take their places. Y is the level to stand
/// at (-1 for the top of each column).
/// </summary>
public sealed record FormationMoveCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2, bool Attack = false, int Y = -1)
    : UnitsCommand(PlayerId, Units)
{
    public bool Equals(FormationMoveCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2 && Attack == other.Attack && Y == other.Y;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2, Attack, Y);
}

/// <summary>Cancel the units' orders.</summary>
public sealed record StopCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(StopCommand? other) => base.Equals(other);
    public override int GetHashCode() => base.GetHashCode();
}

/// <summary>
/// Workers dig, chop or pick block (X, Y, Z), carry what it gives to the nearest storage, and keep
/// gathering that kind of block nearby. Other units ignore it.
/// </summary>
public sealed record GatherCommand(int PlayerId, int[] Units, int X, int Y, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(GatherCommand? other) => base.Equals(other) && X == other!.X && Y == other.Y && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Y, Z);
}

/// <summary>
/// Workers clean the blood off the ground within <see cref="Economy.EconomySystem.CleanRadius"/> columns of
/// (X, Z), nearest stain first, until none is left there (see <see cref="World.BloodSystem"/>). Other units ignore it.
/// </summary>
public sealed record CleanCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(CleanCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z);
}

/// <summary>
/// Workers work at one of the player's buildings: build it if it is a site, farm a farm, supply a
/// smelter, or drop off what they carry at a storehouse.
/// </summary>
public sealed record WorkCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(WorkCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Place a building (by definition id) with its footprint's corner at column (X, Z), pay for it, and send
/// the workers among the units to build it. Y (optional) is the level to stand it at, for ground under other ground
/// (a great work in the deep caves): the standing level nearest it there; -1 for the top of the ground.
/// </summary>
public sealed record BuildCommand(int PlayerId, int[] Units, string Building, int X, int Z, int Y = -1) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BuildCommand? other) =>
        base.Equals(other) && Building == other!.Building && X == other.X && Z == other.Z && Y == other.Y;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building, X, Z, Y);
}

/// <summary>
/// Plan a building (by definition id) with its footprint's corner at column (X, Z): it is marked out but not
/// paid for or built, so it may be placed before the player can afford it. A <see cref="WorkCommand"/> on the
/// plan starts it, once the player can pay (see <see cref="Economy.BuildingState.Planned"/>). Y (optional) is the
/// level to stand it at, as for <see cref="BuildCommand"/>.
/// </summary>
public sealed record PlanCommand(int PlayerId, string Building, int X, int Z, int Y = -1) : Command(PlayerId);

/// <summary>
/// Lay a town blueprint (see <see cref="Economy.Blueprint"/>, Economy/EconomySystem.Blueprints.cs) with its middle on column
/// (X, Z), turned a quarter clockwise <paramref name="Turns"/> times: every building of it that fits is marked out as a plan,
/// and the plans are started in a sensible order as the goods come in, the workers among the units building them.
/// <paramref name="Hall"/> is the town hall whose governor laid it (0 for the player's own), which keeps the reserve.
/// </summary>
public sealed record BlueprintCommand(int PlayerId, int[] Units, Economy.Blueprint Blueprint, int X, int Z, int Turns = 0, int Hall = 0)
    : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BlueprintCommand? other) =>
        base.Equals(other) && Blueprint.Equals(other!.Blueprint) && X == other.X && Z == other.Z && Turns == other.Turns && Hall == other.Hall;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Blueprint, X, Z, Turns, Hall);
}

/// <summary>Takes away the plans of one of the player's blueprints (by its order's id) that are not yet started.</summary>
public sealed record CancelBlueprintCommand(int PlayerId, int Blueprint) : Command(PlayerId);

/// <summary>
/// The blueprints the player's town governors may build (see Automation/AutomationSystem.GovernorBlueprints.cs), in the
/// order they are tried; none to stop them.
/// </summary>
public sealed record GovernorBlueprintsCommand(int PlayerId, Economy.Blueprint[] Blueprints) : Command(PlayerId)
{
    public bool Equals(GovernorBlueprintsCommand? other) =>
        other is not null && PlayerId == other.PlayerId && Blueprints.AsSpan().SequenceEqual(other.Blueprints);
    public override int GetHashCode() => HashCode.Combine(PlayerId, Blueprints.Length);
}

/// <summary>Remove one of the player's plans (a building not yet started).</summary>
public sealed record CancelPlanCommand(int PlayerId, int Building) : Command(PlayerId);

/// <summary>The units go to an enemy storehouse and take it over, goods and all, once nobody defends it.</summary>
public sealed record CaptureCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(CaptureCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Sabotage (Clan Kage's saboteurs, see <see cref="Content.TechEffectType.Sabotage"/>): those of the units that can and
/// are ready go to the enemy building and wreck its works once no soldier of its owner's is by it; then it does no work
/// for a while and goods in it spoil (see <c>Economy/EconomySystem.Sabotage.cs</c>).
/// </summary>
public sealed record SabotageCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(SabotageCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Wall climbing (Clan Kage's climbers, see <see cref="Content.TechEffectType.WallClimbing"/>): those of the units that can
/// climb walk to the foot of the wall, gate, tower or cliff nearest column (<paramref name="X"/>, <paramref name="Z"/>)
/// and climb its face onto the top there, or down from the top to the ground clicked (see
/// <c>Economy/EconomySystem.Climb.cs</c>).
/// </summary>
public sealed record ClimbCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Cut roads (Clan Kage's road cutters, see <see cref="Content.TechEffectType.CutRoads"/>): those of the units that can
/// and are ready walk onto the road in column (<paramref name="X"/>, <paramref name="Z"/>), or the nearest road within a
/// column of it, and tear it up, and the road round it, into stone rubble (see <c>Economy/EconomySystem.CutRoads.cs</c>).
/// </summary>
public sealed record CutRoadCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>The units go to an enemy storehouse and burn it with its goods, once nobody defends it.</summary>
public sealed record BurnCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BurnCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Lay a wall (a building of kind wall or gate, by definition id) along the straight line from column
/// (X1, Z1) to (X2, Z2): a site on every column of the line that has room for one, each paid for as it is
/// placed, until the player runs out of goods. Columns with a building already on them are left as they
/// are, so a wall drawn through a gate keeps the gate. The workers among the units build the sites, a
/// column at a time, moving on along the wall as each is finished (see <see cref="Economy.EconomySystem"/>).
/// </summary>
public sealed record WallCommand(int PlayerId, int[] Units, string Building, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(WallCommand? other) =>
        base.Equals(other) && Building == other!.Building && X1 == other.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building, X1, Z1, X2, Z2);
}

/// <summary>
/// Upgrade one of the player's walls or gates (by id) to the building its type is upgraded to (see
/// <see cref="Economy.BuildingDef.Upgrade"/>), paying that building's cost; with <paramref name="Stretch"/>, every
/// wall and gate of the player's joined to it that is of the same tier too, nearest first, each paid for in
/// turn until the goods run out. A wall stands as it is until its builders have done the upgrade's work, then
/// it is the new building, whole. The workers among the units go and do the work (see <see cref="Economy.EconomySystem"/>).
/// </summary>
public sealed record UpgradeCommand(int PlayerId, int[] Units, int Building, bool Stretch = true) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(UpgradeCommand? other) => base.Equals(other) && Building == other!.Building && Stretch == other.Stretch;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building, Stretch);
}

/// <summary>
/// Post the ranged units among the units on top of one of the player's walls or gates (by id) that has a
/// walkway (see <see cref="Economy.BuildingDef.Walkway"/>): each takes the free column of walkway nearest to
/// that one, walks to its foot, climbs up and stands on top, one unit to a column. Up there it holds its
/// ground and shoots from the height; any other order brings it down again (see <see cref="Economy.EconomySystem"/>).
/// </summary>
public sealed record PostCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PostCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Lay a bridge (a building of kind bridge, by definition id) along the straight line from column (X1, Z1)
/// to (X2, Z2): a level deck at the height of the higher end, on every column of the line too low or too
/// wet to walk at that height (see <see cref="Economy.EconomySystem.PlanBridge"/>), each paid for as it is
/// placed, until the player runs out of goods. The workers among the units build it from the ends inwards,
/// each deck column from ground (or deck) beside it (see <see cref="Economy.EconomySystem"/>).
/// </summary>
public sealed record BridgeCommand(int PlayerId, int[] Units, string Building, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BridgeCommand? other) =>
        base.Equals(other) && Building == other!.Building && X1 == other.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building, X1, Z1, X2, Z2);
}

/// <summary>Lay road along the straight line from column (X1, Z1) to (X2, Z2), paying stone per block.</summary>
public sealed record RoadCommand(int PlayerId, int X1, int Z1, int X2, int Z2) : Command(PlayerId);

/// <summary>Queue a unit (by definition id) for training at one of the player's buildings, paying for it now.</summary>
public sealed record TrainCommand(int PlayerId, int Building, string Unit) : Command(PlayerId);

/// <summary>
/// Start researching a tech (by definition id) at the player's town hall, paying for it now. A player
/// researches one tech at a time, and only those whose prerequisites they have.
/// </summary>
public sealed record ResearchCommand(int PlayerId, string Tech) : Command(PlayerId);

/// <summary>
/// The research queue (issue #431): adds a tech (by definition id) to the end of the player's research queue, with
/// the techs it needs that they lack queued first; with <see cref="Remove"/>, takes it out of the queue with every
/// queued tech that needs it. Whenever nothing is being researched, the first queued tech starts as soon as it can.
/// </summary>
public sealed record QueueResearchCommand(int PlayerId, string Tech, bool Remove = false) : Command(PlayerId);

/// <summary>The units attack an enemy unit (by id), following it wherever it goes, until it dies.</summary>
public sealed record AttackCommand(int PlayerId, int[] Units, int Target) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(AttackCommand? other) => base.Equals(other) && Target == other!.Target;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Target);
}

/// <summary>The units attack an enemy building (by id), knocking out its blocks until it collapses.</summary>
public sealed record AttackBuildingCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(AttackBuildingCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Like a move to column (X, Z) at level Y (-1 for the top), but the units fight the enemies they meet on
/// the way, then carry on.
/// </summary>
public sealed record AttackMoveCommand(int PlayerId, int[] Units, int X, int Z, int Y = -1) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(AttackMoveCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z && Y == other.Y;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z, Y);
}

/// <summary>What a queued order (<see cref="QueueOrderCommand"/>) does when its turn comes.</summary>
public enum QueuedOrderKind : byte
{
    /// <summary>Walk to column (X, Z) at level Y, as a <see cref="MoveCommand"/>.</summary>
    Move = 0,
    /// <summary>Attack-move to column (X, Z) at level Y, as an <see cref="AttackMoveCommand"/>.</summary>
    AttackMove,
    /// <summary>Attack the enemy unit Target, as an <see cref="AttackCommand"/>.</summary>
    Attack,
    /// <summary>Attack the enemy building Target, as an <see cref="AttackBuildingCommand"/>.</summary>
    AttackBuilding,
}

/// <summary>
/// A queued order (Shift+right click, issue #378): added to the end of each unit's queue of orders instead of
/// replacing what it does. A unit starts the next order in its queue once it has finished the one before (arrived,
/// or its target is gone); a unit with nothing to do, or only an endless order (patrol, guard, explore, a job),
/// starts it at once. Any other order clears the queue (see <see cref="Units.OrderQueueSystem"/>).
/// X, Z and Y are the goal of a move or attack-move (Y -1 for the top of the column); Target the unit or building
/// of an attack.
/// </summary>
public sealed record QueueOrderCommand(int PlayerId, int[] Units, QueuedOrderKind Kind, int X, int Z, int Y = -1, int Target = 0)
    : UnitsCommand(PlayerId, Units)
{
    public bool Equals(QueueOrderCommand? other) =>
        base.Equals(other) && Kind == other!.Kind && X == other.X && Z == other.Z && Y == other.Y && Target == other.Target;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Kind, X, Z, Y, Target);
}

/// <summary>
/// The units patrol between where each of them stands and column (X, Z) at level Y (-1 for the top): they
/// walk there, fighting the enemies they meet on the way as on an attack-move, then walk back to where they
/// started, and so on until they are given another order.
/// </summary>
public sealed record PatrolCommand(int PlayerId, int[] Units, int X, int Z, int Y = -1) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PatrolCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z && Y == other.Y;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z, Y);
}

/// <summary>
/// The units explore on their own: each walks to the nearest ground its player has never seen, then the next,
/// keeping away from known danger and never stopping to fight, until there is nothing left to see (see
/// <see cref="Units.CombatSystem"/>, CombatSystem.Scouting.cs). Workers, traders, carts and boats are left out.
/// </summary>
public sealed record ExploreCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The units patrol the area between columns (X1, Z1) and (X2, Z2): they walk rounds of its corners and the
/// middles of its sides, fighting what they meet on the way, until they are given another order (see
/// CombatSystem.Scouting.cs). Workers, traders, carts and boats are left out.
/// </summary>
public sealed record PatrolAreaCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PatrolAreaCommand? other) => base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The units guard one of their player's units (<paramref name="Unit"/>, by id) or buildings
/// (<paramref name="Building"/>, by id; the other is 0): they keep near it, follow it where it goes, and fight
/// the enemies that come near it or hit it, until they are given another order or it is gone. Units that
/// cannot fight ignore it.
/// </summary>
public sealed record GuardCommand(int PlayerId, int[] Units, int Unit, int Building = 0) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(GuardCommand? other) => base.Equals(other) && Unit == other!.Unit && Building == other.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Unit, Building);
}

/// <summary>
/// Sappers undermine the enemy wall section, gate or tower on column (X, Z): they dig a mine gallery under it, prop the
/// wall up on timber as they go, fire the props and bring the wall down (see <see cref="Economy.Gallery"/>). Sent at a wall
/// they already have a gallery under, they join it. Other units ignore it.
/// </summary>
public sealed record UndermineCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(UndermineCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z);
}

/// <summary>
/// Sappers dig a tunnel two blocks high from where they stand to column (X, Z), ending with their feet at
/// level Y, going at most one level up or down per column. Other units ignore it.
/// </summary>
public sealed record TunnelCommand(int PlayerId, int[] Units, int X, int Y, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(TunnelCommand? other) => base.Equals(other) && X == other!.X && Y == other.Y && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Y, Z);
}

/// <summary>
/// The workers and sappers among the units dig out the area of columns (X1, Z1) to (X2, Z2) down to level Y:
/// once it is done, units there stand at level Y. It is dug a layer at a time from the top, leaving a stair
/// along one edge (see <see cref="Economy.DigArea"/>). Workers carry what they dig to storage; sappers dig
/// faster and leave it. Other units ignore it. The top is the area's highest ground; with <paramref name="Top"/>
/// (0 or more) it is that level instead, so that a room can be dug out under the land (in a cave), from level Top down
/// to level Y, leaving the rock over it.
/// </summary>
public sealed record DigAreaCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2, int Y, int Top = -1) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(DigAreaCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2 && Y == other.Y && Top == other.Top;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2, Y, Top);
}

/// <summary>
/// The workers and sappers among the units heap a ramp of earth from its foot, column (X1, Z1), up to the column
/// it leans on at the far end of the line toward (X2, Z2): a cliff, a hill or the top of a wall (see
/// <see cref="Economy.EconomySystem.PlanRamp"/>). Each block costs stone as it goes in. Other units ignore it.
/// </summary>
public sealed record RampCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(RampCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The workers and sappers among the units raise a siege ladder with its foot in column (X1, Z1), leaning on the
/// column beside it toward (X2, Z2): a wall, a tower or a cliff 2 to <see cref="Units.Walk.MaxLadder"/> levels high
/// (see <see cref="Economy.EconomySystem.PlanLadder"/>). Each rung costs wood as it goes in. Other units ignore it.
/// </summary>
public sealed record LadderCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(LadderCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The player's workers and sappers among <paramref name="Units"/> build a dam from bank column (X1, Z1) to bank
/// column (X2, Z2), across water or a dug channel (see <see cref="Economy.Dam"/>, <see cref="Economy.EconomySystem.PlanDam"/>).
/// </summary>
public sealed record DamCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(DamCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>Opens (or shuts) the sluice of the player's finished dam <paramref name="Dam"/> (see <see cref="Economy.Dam"/>).</summary>
public sealed record SluiceCommand(int PlayerId, int Dam, bool Open) : Command(PlayerId);

/// <summary>
/// The workers among the units take the nearest needed job on their own whenever they have nothing to do
/// (<paramref name="On"/>), or wait for orders (off). See <see cref="Automation.AutomationSystem"/>.
/// </summary>
public sealed record AutomateCommand(int PlayerId, int[] Units, bool On) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(AutomateCommand? other) => base.Equals(other) && On == other!.On;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), On);
}

/// <summary>Like <see cref="AutomateCommand"/> for every worker the player has, and for every worker trained from now on.</summary>
public sealed record AutomateAllCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// Auto-cast: the units cast their targeted spells on their own at good moments (<paramref name="On"/>), or only when
/// told (off). See <c>Automation/AutomationSystem.AutoCast.cs</c>.
/// </summary>
public sealed record AutoCastCommand(int PlayerId, int[] Units, bool On) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(AutoCastCommand? other) => base.Equals(other) && On == other!.On;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), On);
}

/// <summary>Like <see cref="AutoCastCommand"/> for every unit the player has, and every unit trained from now on.</summary>
public sealed record AutoCastAllCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// Sets the priority list of the workers among the units: the kinds of work they take on their own when
/// automatic, in order (see <see cref="Automation.WorkPriorities"/>). <see cref="Automation.WorkPriorities.UseDefault"/>
/// puts them back on the player's default list. Their current job goes on; the list counts from their next one.
/// </summary>
public sealed record PriorityCommand(int PlayerId, int[] Units, ulong List) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PriorityCommand? other) => base.Equals(other) && List == other!.List;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), List);
}

/// <summary>
/// Sets the player's default priority list, which every worker of theirs without a list of its own follows,
/// those trained later included. <see cref="Automation.WorkPriorities.UseDefault"/> puts back the standard one.
/// </summary>
public sealed record DefaultPriorityCommand(int PlayerId, ulong List) : Command(PlayerId);

/// <summary>
/// The building repeats its training (<paramref name="On"/>): each unit it finishes is queued again as soon
/// as the player can pay for it. Off stops that.
/// </summary>
public sealed record RepeatCommand(int PlayerId, int Building, bool On) : Command(PlayerId);

/// <summary>
/// The player trades at their finished market <paramref name="Building"/> (see <see cref="Economy.BuildingKind.Market"/>):
/// buys (<paramref name="Buy"/>) or sells <paramref name="Lots"/> lots (1 to <see cref="MaxLots"/>) of a good for gold, a
/// lot at a time at the price of the moment, stopping at the first lot they cannot pay for or do not have.
/// </summary>
public sealed record ExchangeCommand(int PlayerId, int Building, Economy.Good Good, bool Buy, int Lots = 1) : Command(PlayerId)
{
    /// <summary>The most lots one command trades.</summary>
    public const int MaxLots = 10;
}

/// <summary>
/// The player trades <paramref name="Lots"/> lots (1 to <see cref="MaxLots"/>) of offer <paramref name="Offer"/> at the
/// travelling fair open now (see <see cref="World.WorldEventSystem"/>), with a unit of theirs there, a lot at a time while
/// they can pay and the fair has any left; goods come from and go into their storage nearest the fair.
/// </summary>
public sealed record FairTradeCommand(int PlayerId, int Offer, int Lots = 1) : Command(PlayerId)
{
    /// <summary>The most lots one command trades.</summary>
    public const int MaxLots = 5;
}

/// <summary>
/// Standing market orders (issue #433): the player's market keeps their stock of a good between two levels on its own.
/// Below <paramref name="BuyBelow"/> it buys lots, above <paramref name="SellAbove"/> it sells them (0 turns either off;
/// each is 0 to <see cref="Most"/>; a sell level under the buy level is raised to it). For <see cref="Economy.Good.Gold"/>,
/// <paramref name="BuyBelow"/> is the gold to keep: buy orders never spend gold below it. Orders are per player, shared by
/// all their markets (see <c>AutomationSystem.Market.cs</c>).
/// </summary>
public sealed record MarketOrderCommand(int PlayerId, Economy.Good Good, int BuyBelow, int SellAbove) : Command(PlayerId)
{
    /// <summary>The highest level an order may name.</summary>
    public const int Most = 5000;
}

/// <summary>
/// Supply rules: sets how much of a good the player's storage building <paramref name="Building"/> should keep
/// (0 to <see cref="Economy.EconomySystem.MaxSupply"/>; 0 clears it). Workers on supply duty there carry the
/// good to it from the player's other storage, where it is not wanted as badly (see <see cref="Units.UnitJob.Supply"/>).
/// </summary>
public sealed record SupplyCommand(int PlayerId, int Building, Economy.Good Good, int Amount) : Command(PlayerId);

/// <summary>
/// Turns the player's rebuild orders on or off: with them on, each of their finished buildings that is
/// destroyed is put back where it stood, once it is safe and they can pay (see <see cref="Automation.AutomationSystem"/>).
/// </summary>
public sealed record RebuildCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// Keeps <paramref name="Amount"/> of a good in reserve for the player (0 to <see cref="Most"/>; 0 keeps none): their
/// governors, rebuild orders, the houses and farms of all-automatic workers and automatic caravans spend none of it,
/// and wait instead. The player's own orders still may.
/// </summary>
public sealed record ReserveCommand(int PlayerId, Economy.Good Good, int Amount) : Command(PlayerId)
{
    /// <summary>The most a reserve may be.</summary>
    public const int Most = 5000;
}

/// <summary>
/// Turns take cover on or off for the player (issue #439): with it on, their automatic workers run from enemies near
/// them to a safe storage building, go back to work once it is safe, and are sent into no danger (see
/// <c>Automation/AutomationSystem.Cover.cs</c>). It is on from the start.
/// </summary>
public sealed record TakeCoverCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// The player's governors research what their focus needs themselves, or only recommend it (issue #702: a town left to
/// its governor stalled for want of Farming). See AutomationSystem.Advice.cs.
/// </summary>
public sealed record GovernorResearchCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// Puts a governor in charge of the player's town hall <paramref name="Building"/>, with a focus, or takes it
/// away (<see cref="Economy.GovernorFocus.None"/>). The governor runs the settlement around the hall: it makes
/// the idle workers there automatic, trains workers, puts up houses and farms as they are needed, and then
/// builds and trains for its focus (see <see cref="Automation.AutomationSystem"/>). It acts only through the
/// commands a player could give. Its <paramref name="Mode"/> says how much it runs (issue #326): only inside the
/// zones the player paints (<see cref="Economy.GovernorMode.Zones"/>), or everything
/// (<see cref="Economy.GovernorMode.On"/>); <see cref="Economy.GovernorMode.Off"/> takes it away, as no focus does.
/// </summary>
public sealed record GovernCommand(int PlayerId, int Building, Economy.GovernorFocus Focus, Economy.GovernorMode Mode = Economy.GovernorMode.On)
    : Command(PlayerId);

/// <summary>
/// Turns the town defence of the governor of the player's town hall <paramref name="Building"/> on or off (it is on
/// by default): the governor keeps a town guard of soldiers the player can spare, gathers it on the side enemies come
/// from, and calls spare soldiers nearby to help when the town is outmatched (see AutomationSystem.TownDefence.cs).
/// </summary>
public sealed record TownDefenceCommand(int PlayerId, int Building, bool On) : Command(PlayerId);

/// <summary>
/// Paints a zone of that kind over columns [X1, X2] by [Z1, Z2] (corners in either order) for the player's
/// governors in Zones mode (issue #326, see <see cref="Economy.GovernorMode.Zones"/>): homes, farms, industry,
/// military, wall or keep clear. Painted over an older zone it takes those columns; <see cref="Economy.ZoneKind.None"/>
/// rubs zones out. At most <see cref="Economy.Zone.MaxSide"/> columns on a side.
/// </summary>
public sealed record ZoneCommand(int PlayerId, Economy.ZoneKind Kind, int X1, int Z1, int X2, int Z2) : Command(PlayerId);

/// <summary>
/// Sets where the building's trained units walk when they step out: level Y (-1 for the top) of column
/// (X, Z). An X below 0, or a spot on the building itself, clears it (they stay at the door).
/// </summary>
public sealed record RallyCommand(int PlayerId, int Building, int X, int Z, int Y = -1) : Command(PlayerId);

/// <summary>
/// Groups the command's soldiers into an army (issue #327, see <see cref="Units.ArmySystem"/>): <paramref name="Army"/> 0
/// forms a new one, the id of one of the player's armies adds them to it, and -1 takes them out of theirs. A soldier joining
/// an army leaves its old one; an army left with nobody is gone. Workers, caravans, carts and boats serve in none.
/// </summary>
public sealed record ArmyCommand(int PlayerId, int[] Units, int Army) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(ArmyCommand? other) => base.Equals(other) && Army == other!.Army;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Army);
}

/// <summary>
/// Gives the player's army its goal (see <see cref="Units.ArmyGoal"/>): attack the town at column (X1, Z1), hold the place
/// there, guard the road from there to (X2, Z2), raid the caravans passing near it, or wait there to defend the player's
/// towns, to guard their caravans or to clear the monster lairs round it; <see cref="Units.ArmyGoal.None"/>
/// stands it down. A new goal also sends a retreated army out again.
/// </summary>
public sealed record ArmyGoalCommand(int PlayerId, int Army, Units.ArmyGoal Goal, int X1, int Z1, int X2 = 0, int Z2 = 0) : Command(PlayerId);

/// <summary>
/// Sets how the player's army fights: in <paramref name="Formation"/> or not on the march, the <paramref name="Stance"/>
/// every soldier takes, and when it falls back (<paramref name="FallBack"/> percent of its strength left; 0 never).
/// </summary>
public sealed record ArmySetupCommand(int PlayerId, int Army, bool Formation, Units.UnitStance Stance, int FallBack) : Command(PlayerId);

/// <summary>A battle call to the player's army (see <see cref="Units.ArmyCall"/>): charge now, retreat, or use abilities.</summary>
public sealed record ArmyCallCommand(int PlayerId, int Army, Units.ArmyCall Call) : Command(PlayerId);

/// <summary>
/// The units the player's building trains join their army <paramref name="Army"/> and walk out to it, wherever it is
/// (in place of a rally point); 0 clears it.
/// </summary>
public sealed record ArmyRallyCommand(int PlayerId, int Building, int Army) : Command(PlayerId);

/// <summary>
/// Keeps the player's army up to strength (issue #444), or stops: on records how many soldiers of each kind it has, and the
/// buildings rallied to it then train its losses again, in kind (see <see cref="Units.ArmySystem"/>).
/// </summary>
public sealed record ArmyStrengthCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Turns reading the battle on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Sense.cs): on,
/// it falls back to regroup when outmatched or losing and goes out again when the odds are better; off, it fights on.
/// </summary>
public sealed record ArmySenseCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Turns answering calls for help on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Rescue.cs):
/// on, it weighs another of its player's armies' call and, if it can get there in time and win, marches round to the enemy's
/// flank or rear and falls on them; off, it keeps to its own goal.
/// </summary>
public sealed record ArmyAnswerCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Sends the player's army to the relief of the fight at column (X, Z) (see ArmySystem.Relief.cs): it marches round the enemy
/// there to their flank or rear without picking a fight and falls on them, as an army answering a call does; X below 0 calls it
/// off. Computer players save their parties and waves this way.
/// </summary>
public sealed record ArmyReliefCommand(int PlayerId, int Army, int X, int Z) : Command(PlayerId);

/// <summary>
/// Turns the siege plan on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Siege.cs): on, an
/// army attacking a walled town picks a breach and sets its engines, ladders and soldiers to it; off, it attacks as before.
/// </summary>
public sealed record ArmySiegeCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// How the player's army gets into a walled town under its siege plan (see <c>Units/ArmySystem.Approach.cs</c>): break
/// through, over the wall, under it, or silence the towers first; <see cref="Units.SiegeApproach.Auto"/> leaves it to the army.
/// </summary>
public sealed record ArmySiegeApproachCommand(int PlayerId, int Army, Units.SiegeApproach Approach) : Command(PlayerId);

/// <summary>
/// Turns adapting to the enemy on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Tactics.cs): on,
/// it reads the enemy in front of it and changes how it fights to suit; off, it fights the same way whatever it faces.
/// </summary>
public sealed record ArmyTacticsCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Turns learning from past battles on or off for the player's army (see <see cref="Units.ArmySystem"/>,
/// ArmySystem.Learning.cs): on, it fights a rival the way its player's lost battles against that rival taught; off, it fights
/// every rival alike.
/// </summary>
public sealed record ArmyLearnCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Turns swapping out the wounded on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Rotation.cs):
/// on, a hurt soldier at the front changes places with a fresh one and rests behind the line until it is fit; off, each fights
/// where it stands until it is badly hurt.
/// </summary>
public sealed record ArmyRotateCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>Turns holding back a reserve on or off for one of the player's armies (see <c>Units/ArmySystem.Reserve.cs</c>).</summary>
public sealed record ArmyReserveCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Marks the player's soldiers as stepped back behind the line (on) or back in it (off): one stepped back chases nobody from
/// where it rests (see ArmySystem.Rotation.cs). Computer players' waves swap out their wounded with it. Not a
/// <see cref="UnitsCommand"/>, so the wave's order filters leave it alone.
/// </summary>
public sealed record StepBackCommand(int PlayerId, int[] Ids, bool On) : Command(PlayerId);

/// <summary>
/// Gives the player's army a battle plan (see <see cref="Units.ArmySystem"/>, ArmySystem.Plans.cs): its rules, "when this
/// happens, do that", looked at in order once a second; with no rules, the rules of the ready-made <paramref name="Plan"/>,
/// or with <see cref="Units.BattlePlan.None"/> no plan at all. A plan named with rules marks which ready-made plan they are.
/// </summary>
public sealed record ArmyPlanCommand(int PlayerId, int Army, Units.BattlePlan Plan, Units.BattleRule[] Rules) : Command(PlayerId)
{
    public bool Equals(ArmyPlanCommand? other) => other is not null && PlayerId == other.PlayerId && Army == other.Army && Plan == other.Plan
                                                 && Rules.AsSpan().SequenceEqual(other.Rules);
    public override int GetHashCode() => HashCode.Combine(PlayerId, Army, Plan, Rules.Length);
}

/// <summary>
/// Gives the player's army a ready-made fighting style (see <see cref="Units.ArmyStyle"/>, ArmySystem.Styles.cs): its battle
/// plan, formation, stance, fall back and its own judgments, all at once.
/// </summary>
public sealed record ArmyStyleCommand(int PlayerId, int Army, Units.ArmyStyle Style) : Command(PlayerId);

/// <summary>
/// Turns training counters on or off for the player's army (see <see cref="Units.ArmySystem"/>, ArmySystem.Counter.cs): on,
/// it is kept up to strength and its losses are trained again as the kind that best beats the enemies the player has seen.
/// </summary>
public sealed record ArmyCounterCommand(int PlayerId, int Army, bool On) : Command(PlayerId);

/// <summary>
/// Joins the player's armies into one host that fights as one (see <see cref="Units.ArmySystem"/>, ArmySystem.Joint.cs): with
/// two or more, they agree on a target, wait on their sides and strike together, and send help to one of them that is losing.
/// With one army, it leaves its host and fights alone.
/// </summary>
public sealed record ArmyHostCommand(int PlayerId, int[] Armies) : Command(PlayerId)
{
    public bool Equals(ArmyHostCommand? other) => other is not null && PlayerId == other.PlayerId && Armies.AsSpan().SequenceEqual(other.Armies);
    public override int GetHashCode() => HashCode.Combine(PlayerId, Armies.Length);
}

/// <summary>
/// Picks the war the player's general runs (see <see cref="Units.ArmySystem"/>, ArmySystem.General.cs): defend our lands,
/// wear them down, or take the town at column (<paramref name="X"/>, <paramref name="Z"/>); <see cref="Units.WarStrategy.None"/>
/// dismisses the general, its armies keeping the goals they have.
/// </summary>
public sealed record GeneralCommand(int PlayerId, Units.WarStrategy Strategy, int X = 0, int Z = 0) : Command(PlayerId);

/// <summary>
/// Puts the player's armies under their general (<paramref name="On"/>), who then gives them their goals, or takes them out
/// from under it. A general who has none yet is appointed to defend the player's lands.
/// </summary>
public sealed record ArmyGeneralCommand(int PlayerId, int[] Armies, bool On) : Command(PlayerId)
{
    public bool Equals(ArmyGeneralCommand? other) => other is not null && PlayerId == other.PlayerId && On == other.On && Armies.AsSpan().SequenceEqual(other.Armies);
    public override int GetHashCode() => HashCode.Combine(PlayerId, On, Armies.Length);
}

/// <summary>Sets the units' stance (see <see cref="Units.UnitStance"/>). Workers, who fight only when ordered to, keep theirs.</summary>
public sealed record StanceCommand(int PlayerId, int[] Units, Units.UnitStance Stance) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(StanceCommand? other) => base.Equals(other) && Stance == other!.Stance;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Stance);
}

/// <summary>
/// The units fell the tree standing in column (<paramref name="X"/>, <paramref name="Z"/>), or the nearest one within
/// two columns of it, so that it falls the way (<paramref name="DirX"/>, <paramref name="DirZ"/>) (the larger of the two
/// picks the side): units whose player has the tech for it (see <see cref="Content.TechEffectType.Felling"/>). The tree
/// comes down on whatever is there, and a trunk that lands across a narrow gap or stream lies there as a log bridge.
/// </summary>
public sealed record FellCommand(int PlayerId, int[] Units, int X, int Z, int DirX, int DirZ) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(FellCommand? other) =>
        base.Equals(other) && X == other!.X && Z == other.Z && DirX == other.DirX && DirZ == other.DirZ;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z, DirX, DirZ);
}

/// <summary>
/// The units set the tree standing in column (<paramref name="X"/>, <paramref name="Z"/>), or the nearest one within two
/// columns of it, alight: they walk to it and work at it a moment, then it burns and the fire spreads (see
/// <see cref="World.FireSystem"/>). Workers and soldiers on foot or horseback can; machines, boats, carts and caravans
/// cannot, and nobody can in rain or a storm.
/// </summary>
/// <summary>
/// The player lights a firebrand for each of the units (soldiers on foot or horseback) for 1 wood each: for a minute their
/// blows sear, stopping a troll's wounds from closing (see <c>Units/CombatSystem.Searing.cs</c>). None are lit in rain or a storm.
/// </summary>
public sealed record FirebrandCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

public sealed record KindleCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(KindleCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z);
}

/// <summary>
/// The player marks their finished building <paramref name="Building"/> for salvage and sends the command's workers (if
/// any) to take it down; automatic workers take it as building work. Once it is down, half its cost (in proportion to
/// the hit points it has left) and the goods it held go to the player's nearest other storage. With
/// <paramref name="Stop"/>, the mark is taken off instead and the work done so far is kept. Only for a player with the
/// tech for it (see <see cref="Content.TechEffectType.Salvage"/>, Craft guilds).
/// </summary>
public sealed record SalvageCommand(int PlayerId, int[] Units, int Building, bool Stop = false) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(SalvageCommand? other) => base.Equals(other) && Building == other!.Building && Stop == other.Stop;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building, Stop);
}

/// <summary>
/// The command's workers mend the player's damaged siege machine <paramref name="Target"/> (a unit id: a catapult or a
/// battering ram) in the field, for a share of its cost in materials. Only for a player with the tech for it (see
/// <see cref="Content.TechEffectType.FieldRepairs"/>, Craft guilds).
/// </summary>
public sealed record MendCommand(int PlayerId, int[] Units, int Target) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(MendCommand? other) => base.Equals(other) && Target == other!.Target;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Target);
}

/// <summary>
/// The command's workers repair the player's damaged building <paramref name="Building"/>: they mend it a block at a time,
/// putting back lost hit points and knocked-out blocks, for half its cost over all of its hit points, taken from storage.
/// Every player can repair; no tech is needed.
/// </summary>
public sealed record RepairCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(RepairCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// The units sound the ground at column (<paramref name="X"/>, <paramref name="Z"/>): units whose player has the tech
/// for it (see <see cref="Content.TechEffectType.Prospecting"/>). After a while there, every ore, coal, gold and crystal
/// block round the spot, at any depth, shows to their player through the ground.
/// </summary>
public sealed record ProspectCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(ProspectCommand? other) => base.Equals(other) && X == other!.X && Z == other.Z;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X, Z);
}

/// <summary>
/// The units take up a shield wall (<paramref name="Raise"/>) or lower it: line infantry whose player has the tech for
/// it (see <see cref="Content.TechEffectType.ShieldWall"/>). In the wall a unit stands still facing one way; shots from
/// the front do much less and riders charging its front are thrown back (see <see cref="Units.CombatSystem"/>). Any
/// order to go somewhere or fight drops it, and the unit needs a moment before it can walk.
/// </summary>
public sealed record ShieldWallCommand(int PlayerId, int[] Units, bool Raise) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(ShieldWallCommand? other) => base.Equals(other) && Raise == other!.Raise;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Raise);
}

/// <summary>
/// The badly hurt units molt (see <see cref="Content.TechEffectType.Molt"/>, the Deepfolk's Molting): each stops,
/// sheds its shell and heals back to full over a short time, then stays soft for a while, slower and with no armour
/// (see <see cref="Units.CombatSystem"/>). Units that cannot molt, or are not hurt enough, ignore it.
/// </summary>
public sealed record MoltCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(MoltCommand? other) => base.Equals(other);
    public override int GetHashCode() => base.GetHashCode();
}

/// <summary>
/// The war drummers among the units (see <see cref="Units.UnitDef.Drums"/>) beat the charge, those that are ready to:
/// for a few seconds their own side's units within earshot walk faster and the first blow each strikes deals more
/// (see <c>Units.CombatSystem.Drums.cs</c>). Then each drummer needs a while before it can beat the next.
/// </summary>
public sealed record ChargeCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The units that can throw smoke bombs (see <see cref="Content.TechEffectType.SmokeBombs"/>, Clan Kage's) and are ready
/// to throw one at their feet: for a few seconds a cloud of smoke hangs there, and nobody in it is seen through the fog
/// of war by its enemies, nor fights or is fought unit to unit, so they can slip out of a losing fight
/// (see <c>Units/CombatSystem.Smoke.cs</c>). Then each thrower waits a while before it can throw the next. A thrower
/// already standing in a cloud of its side thrown this tick keeps its bomb.
/// </summary>
public sealed record SmokeCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The Settlers' Forced march (see <see cref="Content.TechEffectType.ForcedMarch"/>): each of the units that can march and
/// is ready sets off on a forced march where it stands, its orders kept: it walks faster for a while, then is winded,
/// walking slower and striking softer, until it gets its breath back (see <c>Units/CombatSystem.March.cs</c>).
/// </summary>
public sealed record ForcedMarchCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The units that can scatter caltrops (see <see cref="Content.TechEffectType.Caltrops"/>, Clan Kage's) and are ready
/// scatter them at their feet: for a while enemy units on them are cut and hobbled, and with fog of war on the enemy does
/// not see them (see <c>Units/CombatSystem.Caltrops.cs</c>). Then each scatterer waits a while before it can scatter
/// more. One already standing on caltrops of its side scattered this tick keeps its own. It does not stop the units.
/// </summary>
public sealed record CaltropsCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Field works (see "Field works" in docs/rules.md): the selected foot soldiers stop and each throws up a work of
/// <paramref name="Kind"/> where it stands, facing column (<paramref name="FaceX"/>, <paramref name="FaceZ"/>).
/// </summary>
public sealed record DigInCommand(int PlayerId, int[] Units, Units.FieldWorkKind Kind, int FaceX, int FaceZ) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The units that can weave illusions (see <see cref="Content.TechEffectType.Glamour"/>, the Fey's) and are ready weave
/// them round themselves: decoys that look like one of their side's units to everyone, walk and strike as it does but
/// deal no damage, and fade at the first blow or after a while (see <c>Units/CombatSystem.Glamour.cs</c>). Each weaving
/// costs mana; then the caster waits a while before the next.
/// </summary>
public sealed record GlamourCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Blinding dark (Clan Kage's shadow casters, see <see cref="Content.TechEffectType.Darkness"/>): the ready caster among
/// the units nearest column (<paramref name="X"/>, <paramref name="Z"/>) casts a pall of darkness there, in which the
/// caster's enemies see and fight nothing further than right beside them (see <c>Units/CombatSystem.Darkness.cs</c>).
/// </summary>
public sealed record DarknessCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Curse of ruin (Clan Kage's shadow casters, see <see cref="Content.TechEffectType.Curse"/>): the ready caster among
/// <see cref="UnitsCommand.Units"/> nearest the rival building curses it, if it is within reach: for a while every hit on
/// it lands harder and its owner cannot repair it (see <c>Units/CombatSystem.Curse.cs</c>).
/// </summary>
public sealed record CurseCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(CurseCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// Enchanted sleep (the Fey's enchanters, see <see cref="Content.TechEffectType.Slumber"/>): the ready enchanter among the
/// units nearest column (<paramref name="X"/>, <paramref name="Z"/>) casts a sleep there, and the enemy units round it fall
/// asleep (see <c>Units/CombatSystem.Slumber.cs</c>).
/// </summary>
public sealed record SlumberCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Runes of warding (the Dwarves' runesmiths, see <see cref="Content.TechEffectType.Ward"/>): the ready runesmith among the
/// units nearest column (<paramref name="X"/>, <paramref name="Z"/>) carves a rune of warding there, and the blows that land
/// on its side's units standing on it deal less (see <c>Units/CombatSystem.Wards.cs</c>).
/// </summary>
public sealed record WardCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Bring down the roof (the Dwarves' sappers, see <see cref="Content.TechEffectType.CaveIn"/>): the ready sapper among the
/// units nearest column (<paramref name="X"/>, <paramref name="Z"/>), standing clear of it, knocks the props out and the roof
/// of the tunnel or cave there comes down on whoever is under it (see <c>Units/CombatSystem.CaveIn.cs</c>).
/// </summary>
public sealed record CaveInCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// Fairy paths (the Fey's, see <see cref="Content.TechEffectType.FairyPaths"/>): the units standing by one of their
/// player's finished fairy rings that is ready step through it and come out round the fairy ring <paramref name="Ring"/>
/// (a building id), another of the player's, finished. Each unit costs mana; each ring they went through then rests a
/// while (see <c>Units/CombatSystem.FairyPaths.cs</c>).
/// </summary>
public sealed record FairyPathCommand(int PlayerId, int[] Units, int Ring) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The player's finished town hall <paramref name="Building"/> rings its watch bell, if they have the tech for it (see
/// <see cref="Content.TechEffectType.TownBell"/>, the Settlers' Watch bell) and the bell is not resting: their workers near
/// it are called to arms for a while and defend the town, then go back to work (see <c>Units/CombatSystem.Bell.cs</c>).
/// </summary>
public sealed record RingBellCommand(int PlayerId, int Building) : Command(PlayerId);

/// <summary>
/// While a locust swarm is announced or on, the player brings the crop of their farm or orchard <paramref name="Building"/>
/// in early: a round's food at once, and the field lies bare for a minute, nothing for the swarm to eat (see
/// <c>World/WorldEventSystem.Locusts.cs</c>).
/// </summary>
public sealed record HarvestEarlyCommand(int PlayerId, int Building) : Command(PlayerId);

/// <summary>
/// Shadow step (Clan Kage's shadow casters, see <see cref="Content.TechEffectType.ShadowStep"/>): the first ready caster
/// among the units takes itself and the others of them standing round it through the shadows to column
/// (<paramref name="X"/>, <paramref name="Z"/>), a spot its side has seen, out of the daylight (see
/// <c>Units/CombatSystem.ShadowStep.cs</c>). They come out of the shadows there at once, with no orders.
/// </summary>
public sealed record ShadowStepCommand(int PlayerId, int[] Units, int X, int Z) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The player's tamed beasts among the units (<see cref="Units.UnitDef.Pennable"/>) walk into their beast pen
/// <paramref name="Building"/> and are kept there, as many as it has room for (see <c>Units/CombatSystem.Stampede.cs</c>).
/// </summary>
public sealed record PenCommand(int PlayerId, int[] Units, int Building) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PenCommand? other) => base.Equals(other) && Building == other!.Building;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Building);
}

/// <summary>
/// The beasts kept in the player's beast pen <paramref name="Building"/> burst out as a stampede: they run to column
/// (X1, Z1) and on along the line to (X2, Z2), trampling the enemies in their way (see <c>Units/CombatSystem.Stampede.cs</c>).
/// </summary>
public sealed record StampedeCommand(int PlayerId, int Building, int X1, int Z1, int X2, int Z2) : Command(PlayerId);

/// <summary>
/// The player's crystal lens <paramref name="Building"/> gazes at column (X, Z): the land round it is in their sight for a
/// while (see <c>Economy/EconomySystem.Lens.cs</c>).
/// </summary>
public sealed record GazeCommand(int PlayerId, int Building, int X, int Z) : Command(PlayerId);

/// <summary>Call the player's faction power down on column (X, Z), once it is charged (see <see cref="Units.PowerSystem"/>).</summary>
public sealed record PowerCommand(int PlayerId, int X, int Z) : Command(PlayerId);

/// <summary>Turn auto-cast of the player's faction power on or off: called down by itself the moment it is charged (see <see cref="Units.PowerSystem"/>).</summary>
public sealed record PowerAutoCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>Work the player's faction's grand spell on column (X, Z): its nearest caster in reach channels it (see <see cref="Units.GrandSpellSystem"/>).</summary>
public sealed record GrandSpellCommand(int PlayerId, int X, int Z) : Command(PlayerId);

/// <summary>Turn auto-cast of the player's grand spell on or off: worked by itself on the best fight a caster reaches (see <see cref="Units.GrandSpellSystem"/>).</summary>
public sealed record GrandSpellAutoCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>The beasts kept in the player's beast pen <paramref name="Building"/> are let out, free to take orders again.</summary>
public sealed record UnpenCommand(int PlayerId, int Building) : Command(PlayerId);

/// <summary>
/// The units that can take the form (a unit type id that evolves from theirs) do, now. See
/// <see cref="Units.EvolutionSystem"/>.
/// </summary>
public sealed record EvolveCommand(int PlayerId, int[] Units, string Form) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(EvolveCommand? other) => base.Equals(other) && Form == other!.Form;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Form);
}

/// <summary>
/// From now on the player's units of type <paramref name="Unit"/> take the form <paramref name="Form"/> on
/// their own as soon as they can (automation evolves them); null: the player picks each time.
/// </summary>
public sealed record AutoEvolveCommand(int PlayerId, string Unit, string? Form) : Command(PlayerId);

/// <summary>The player's hero (a unit id) learns the skill (an id in heroskills.json) it is offered now. See <see cref="Units.HeroSystem"/>.</summary>
public sealed record LearnSkillCommand(int PlayerId, int Unit, string Skill) : Command(PlayerId);

/// <summary>From now on the game picks the player's heroes' skills for them (or, off, the player picks each). See <see cref="Units.HeroSystem"/>.</summary>
public sealed record AutoSkillsCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// Sets how boldly the player's heroes among the units fight on their own (see <see cref="Units.HeroBoldness"/> and
/// "Hero tactics" in docs/rules.md); units that are not heroes keep it for when they become one.
/// </summary>
public sealed record HeroBoldnessCommand(int PlayerId, int[] Units, Units.HeroBoldness Boldness) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(HeroBoldnessCommand? other) => base.Equals(other) && Boldness == other!.Boldness;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Boldness);
}

/// <summary>What a player whose faction tames monsters does with a monster their units beat (see <see cref="Units.MonsterSystem"/>).</summary>
public enum TameChoice : byte
{
    /// <summary>It joins the player's army as it is, at half its hit points (see <see cref="Units.MonsterSystem.RecruitHpPercent"/>).</summary>
    Recruit,
    /// <summary>The nearest of the player's units that can ride it climbs on and becomes its rider; the monster is gone.</summary>
    Ride,
}

/// <summary>
/// The nearest of the player's druids among the units walks up to a wild beast (a unit id) and wins it over with food
/// (Friends of the wood, see <see cref="Units.MonsterSystem"/>, befriending); the others are left be.
/// </summary>
public sealed record BefriendCommand(int PlayerId, int[] Units, int Beast) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BefriendCommand? other) => base.Equals(other) && Beast == other!.Beast;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Beast);
}

/// <summary>The player's idle druids win calm beasts near their towns over on their own, or stop (off from the start).</summary>
public sealed record AutoBefriendCommand(int PlayerId, bool On) : Command(PlayerId);

/// <summary>
/// The player's choice for the prisoners among the units (see <see cref="Units.PrisonerChoice"/> and
/// <see cref="Units.PrisonerSystem"/>): their captor chooses anything, their own side can only ransom them home.
/// </summary>
public sealed record PrisonerCommand(int PlayerId, int[] Units, Units.PrisonerChoice Choice) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(PrisonerCommand? other) => base.Equals(other) && Choice == other!.Choice;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Choice);
}

/// <summary>The player's beaten monsters among the units are recruited or ridden (see <see cref="TameChoice"/>).</summary>
public sealed record TameCommand(int PlayerId, int[] Units, TameChoice Choice) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(TameCommand? other) => base.Equals(other) && Choice == other!.Choice;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Choice);
}

/// <summary>
/// The player uses a cleared monster den (a lair, by id) as their faction's den use says (see
/// <see cref="Content.DenUse"/> and <see cref="Units.MonsterSystem"/>): one of the units has to be near it.
/// </summary>
public sealed record DenCommand(int PlayerId, int[] Units, int Lair) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(DenCommand? other) => base.Equals(other) && Lair == other!.Lair;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Lair);
}

/// <summary>
/// The units work on the map's dusk tree as the player's faction does (see <see cref="Units.DuskTreeSystem"/>):
/// those that heal tend it until it is healed, or fighting units hack it down. The warden has to be gone.
/// </summary>
public sealed record DuskTreeCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The units search one of the map's old ruins (by its index in <see cref="World.RuinSystem.Ruins"/>) for what was
/// left in it (see <see cref="World.RuinSystem"/>): they walk into it and search together until it is found.
/// </summary>
public sealed record SearchRuinCommand(int PlayerId, int[] Units, int Ruin) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(SearchRuinCommand? other) => base.Equals(other) && Ruin == other!.Ruin;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Ruin);
}

/// <summary>
/// The player's units walk to a treasure chest out in the wilds (by its index in <see cref="Units.MonsterSystem.Chests"/>)
/// and open it, unless it is a mimic, which bites the first of them to reach it (see <c>Units/MonsterSystem.Mimics.cs</c>).
/// </summary>
public sealed record OpenChestCommand(int PlayerId, int[] Units, int Chest) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(OpenChestCommand? other) => base.Equals(other) && Chest == other!.Chest;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Chest);
}

/// <summary>
/// The player hires one of the mercenary companies camped out in the wild (by its index in
/// <see cref="Units.MercenarySystem.Companies"/>), paying its price in gold (see <see cref="Units.MercenarySystem.PriceFor"/>):
/// from its camp, away from a rival who hired it, or for another contract if it is theirs already.
/// </summary>
public sealed record HireCompanyCommand(int PlayerId, int Company) : Command(PlayerId);

/// <summary>
/// The units go to one of the lost bands camped out in the wild (by its index in <see cref="World.BandSystem.Bands"/>)
/// and talk it round to join their player (see <see cref="World.BandSystem"/>).
/// </summary>
public sealed record WelcomeBandCommand(int PlayerId, int[] Units, int Band) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(WelcomeBandCommand? other) => base.Equals(other) && Band == other!.Band;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Band);
}

/// <summary>The Dusk Staff's bearer, if among the units, uses Dusk Bloom (see <see cref="Units.DuskTreeSystem"/>).</summary>
public sealed record BloomCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// One of the units that can (see <see cref="Units.SpellSystem"/>) raises a wall of earth along the line from
/// column (X1, Z1) to (X2, Z2), walking into range first if it has to.
/// </summary>
public sealed record EarthWallCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(EarthWallCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// One of the units that can (see <see cref="Units.SpellSystem"/>) freezes the water along the line from column
/// (X1, Z1) to (X2, Z2) into an ice bridge, walking into range first if it has to.
/// </summary>
public sealed record IceBridgeCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(IceBridgeCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// One of the units that can (see <see cref="Units.SpellSystem"/>) opens a chasm in the ground along the line
/// from column (X1, Z1) to (X2, Z2), walking into range first if it has to.
/// </summary>
public sealed record ChasmCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(ChasmCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The units that can (see <see cref="Units.SpellSystem"/>) flood the ground along the line from column (X1, Z1) to
/// (X2, Z2): its top block of soft ground turns to shallow water for a while, walking into range first if they have to.
/// </summary>
public sealed record FloodCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(FloodCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The units that can (see <see cref="Units.SpellSystem"/>) grow a forest along the line from column (X1, Z1) to
/// (X2, Z2): full-grown trees spring up on every other square of it, walking into range first if they have to.
/// </summary>
public sealed record GrowForestCommand(int PlayerId, int[] Units, int X1, int Z1, int X2, int Z2) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(GrowForestCommand? other) =>
        base.Equals(other) && X1 == other!.X1 && Z1 == other.Z1 && X2 == other.X2 && Z2 == other.Z2;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), X1, Z1, X2, Z2);
}

/// <summary>
/// The caravans among the units trade with a city-state's town (by id): they carry loads of the good it
/// buys there from the player's storage and bring back the good it sells, until given another order.
/// </summary>
public sealed record TradeCommand(int PlayerId, int[] Units, int City) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(TradeCommand? other) => base.Equals(other) && City == other!.City;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), City);
}

/// <summary>
/// The player, if they hold the city-state's town (see <see cref="Economy.CityStateSystem"/>), hires one of its mercenaries (a unit type id whose
/// <see cref="Units.UnitDef.HiredFrom"/> is the city-state) at its town (by id), paying the unit's cost.
/// </summary>
public sealed record HireCommand(int PlayerId, int City, string Unit) : Command(PlayerId);

/// <summary>
/// The player offers a short truce to the rival player <paramref name="Other"/>, or accepts the rival's standing
/// offer, which starts it (see <see cref="TruceSystem"/>).
/// </summary>
public sealed record TruceCommand(int PlayerId, int Other) : Command(PlayerId);

/// <summary>
/// The player breaks off the truce with <paramref name="Other"/>, which then ends after a warning, or withdraws
/// their standing offer of one (see <see cref="TruceSystem"/>).
/// </summary>
public sealed record EndTruceCommand(int PlayerId, int Other) : Command(PlayerId);

/// <summary>
/// The player offers a trade deal to the rival player <paramref name="Other"/>, or accepts the rival's standing
/// offer, which starts it (see <see cref="TradeDealSystem"/>).
/// </summary>
public sealed record TradeDealCommand(int PlayerId, int Other) : Command(PlayerId);

/// <summary>
/// The player ends the trade deal with <paramref name="Other"/> at once, or withdraws their standing offer of one
/// (see <see cref="TradeDealSystem"/>).
/// </summary>
public sealed record EndTradeDealCommand(int PlayerId, int Other) : Command(PlayerId);

/// <summary>
/// The caravans among the units trade at a trade partner's town hall (building id <paramref name="Hall"/>; see
/// <see cref="TradeDealSystem"/>): they carry loads of food there from the player's storage and bring back gold,
/// until given another order or the deal ends.
/// </summary>
public sealed record MarketCommand(int PlayerId, int[] Units, int Hall) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(MarketCommand? other) => base.Equals(other) && Hall == other!.Hall;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Hall);
}

/// <summary>
/// The player gives up the match: they are out at once, as if their last town hall had fallen (see
/// <see cref="MatchSystem"/>). Their units and buildings stay where they are.
/// </summary>
public sealed record SurrenderCommand(int PlayerId) : Command(PlayerId);

/// <summary>
/// Survival: the player holding out takes <paramref name="Boon"/> (its index in <see cref="Content.ContentDb.SurvivalBoons"/>)
/// of the boons they were dealt (see <see cref="World.SurvivalSystem.Offer"/>). Nothing happens if it is not one of them.
/// </summary>
public sealed record PickBoonCommand(int PlayerId, int Boon) : Command(PlayerId);

// ---- Test mode (see Sandbox.SandboxSystem): carried out only in a match started in test mode ----

/// <summary>Test mode: <paramref name="Count"/> units of type <paramref name="Unit"/> for <paramref name="Owner"/> (a player, or <see cref="Simulation.WildPlayer"/>) on the ground around column (X, Z).</summary>
public sealed record SandboxUnitCommand(int PlayerId, int Owner, string Unit, int X, int Z, int Count = 1) : Command(PlayerId);

/// <summary>Test mode: a finished building (by definition id) of <paramref name="Owner"/>'s with its corner at column (X, Z), free, if it fits there.</summary>
public sealed record SandboxBuildingCommand(int PlayerId, int Owner, string Building, int X, int Z) : Command(PlayerId);

/// <summary>Test mode: a tree of the kind on the ground at column (X, Z).</summary>
public sealed record SandboxTreeCommand(int PlayerId, World.TreeKind Kind, int X, int Z) : Command(PlayerId);

/// <summary>
/// Test mode: every block in the box from (X1, Y1, Z1) to (X2, Y2, Z2) becomes <paramref name="Block"/> (air
/// clears it), except the bedrock floor and buildings' blocks. Water put down at or under the sea's level runs
/// into the open ground beside and under it (see <see cref="World.PhysicsSystem"/>); higher up it stays where it is put.
/// </summary>
public sealed record SandboxBlocksCommand(int PlayerId, BlockType Block, int X1, int Y1, int Z1, int X2, int Y2, int Z2) : Command(PlayerId);

/// <summary>Test mode: a lair of the monster (a unit type id that keeps a lair) at column (X, Z), with its pack.</summary>
public sealed record SandboxLairCommand(int PlayerId, string Monster, int X, int Z) : Command(PlayerId);

/// <summary>Test mode: a treasure chest at column (x, z), or (<paramref name="Mimic"/>) a mimic posing as one (Units/MonsterSystem.Mimics.cs).</summary>
public sealed record SandboxChestCommand(int PlayerId, int X, int Z, bool Mimic) : Command(PlayerId);

/// <summary>Test mode: blood spilled on every column within <paramref name="Radius"/> of (X, Z), <paramref name="Amount"/> on each.</summary>
public sealed record SandboxBloodCommand(int PlayerId, int X, int Z, int Radius, int Amount) : Command(PlayerId);

/// <summary>
/// Test mode: the weather turns to <paramref name="Weather"/> now and stays for <paramref name="Hours"/> hours of the day;
/// a gale blows from quarter <paramref name="Wind"/> (0 north, clockwise; -1 keeps the last).
/// </summary>
public sealed record SandboxWeatherCommand(int PlayerId, Weather Weather, int Hours, int Wind = -1) : Command(PlayerId);

/// <summary>Test mode: the clock jumps to <paramref name="Minute"/> minutes into the day (0 to 1439), and the day goes on from there.</summary>
public sealed record SandboxTimeCommand(int PlayerId, int Minute) : Command(PlayerId);

/// <summary>Test mode: <paramref name="Owner"/>'s town hall (or first storage) gets <paramref name="Amount"/> more of every good.</summary>
public sealed record SandboxGoodsCommand(int PlayerId, int Owner, int Amount) : Command(PlayerId);

/// <summary>
/// Test mode: the building standing on column (X, Z) takes <paramref name="Damage"/> as from a blow there, knocking out
/// blocks as a siege would (not counted as being under fire), for trying out repairs and collapses. The blow is of
/// kind <paramref name="Kind"/> (see <see cref="Economy.HitKind"/>: what it is decides how a building it brings down
/// falls) and comes from column (<paramref name="FromX"/>, <paramref name="FromZ"/>): left out, from the column to the
/// west of (X, Z), so what is knocked out flies off east.
/// </summary>
public sealed record SandboxDamageCommand(int PlayerId, int X, int Z, int Damage, Economy.HitKind Kind = Economy.HitKind.Blow,
    int FromX = int.MinValue, int FromZ = int.MinValue) : Command(PlayerId);

/// <summary>
/// Test mode: a bolt of lightning aimed at column (X, Z) comes down now, whatever the weather, as one in a storm would
/// (see <see cref="World.LightningSystem"/>): on the tallest thing near, or a lightning rod that reaches it.
/// </summary>
public sealed record SandboxLightningCommand(int PlayerId, int X, int Z) : Command(PlayerId);

/// <summary>Test mode: the world event (its index in the data) is announced now (see <see cref="World.WorldEventSystem.Announce"/>).</summary>
public sealed record SandboxWorldEventCommand(int PlayerId, int Event) : Command(PlayerId);

/// <summary>Test mode: the omen of the waking (its index in the data) comes now (see <see cref="World.OmenSystem.Call"/>).</summary>
public sealed record SandboxOmenCommand(int PlayerId, int Omen) : Command(PlayerId);

/// <summary>Test mode: <paramref name="Owner"/> has the tech (by id) at once, or every tech with "all".</summary>
public sealed record SandboxTechCommand(int PlayerId, int Owner, string Tech) : Command(PlayerId);

/// <summary>Test mode cheats a player can have on (see <see cref="SandboxCheatCommand"/>).</summary>
public enum SandboxCheat : byte
{
    /// <summary>The player's building sites go up at once, workers or not.</summary>
    InstantBuild,
    /// <summary>The player's buildings train each queued unit at once (room and food still count).</summary>
    InstantTrain,
    /// <summary>The tech the player researches is done at once.</summary>
    InstantResearch,
    /// <summary>The player's units and buildings take no damage and do not bleed.</summary>
    Invulnerable,
}

/// <summary>Test mode: turns a cheat on or off for <paramref name="Owner"/>.</summary>
public sealed record SandboxCheatCommand(int PlayerId, int Owner, SandboxCheat Cheat, bool On) : Command(PlayerId);

/// <summary>What test mode does to the units of a <see cref="SandboxUnitsCommand"/>.</summary>
public enum SandboxAction : byte
{
    /// <summary>Back to full health, wounds and bleeding gone, morale restored.</summary>
    Heal,
    /// <summary>Struck dead this tick, as if by falling ground: they fall and leave blood, and nobody gets the kill.</summary>
    Kill,
    /// <summary>Gone, without a trace.</summary>
    Remove,
    /// <summary>Wounded in the legs and bleeding for a while (never to death on its own).</summary>
    Bleed,
    /// <summary>The most experience a unit can have (enough to evolve).</summary>
    Veteran,
    /// <summary>Down to a fifth of its most hit points (if it had more), not bleeding: badly hurt, as after a hard fight.</summary>
    Wound,
    /// <summary>
    /// Broken and running, down to its last hit point: the next enemy blow takes it prisoner if it can give up
    /// (see <see cref="Units.PrisonerSystem"/>), or kills it.
    /// </summary>
    Break,
    /// <summary>Its nerve gone but not a scratch on it: it breaks and runs by the rules at once, if it is one that can.</summary>
    Frighten,
}

/// <summary>Test mode: does the action to the units (by id), whoever owns them.</summary>
public sealed record SandboxUnitsCommand(int PlayerId, int[] Units, SandboxAction Action) : Command(PlayerId)
{
    public bool Equals(SandboxUnitsCommand? other) =>
        other is not null && PlayerId == other.PlayerId && Action == other.Action && Units.AsSpan().SequenceEqual(other.Units);
    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(PlayerId);
        h.Add(Action);
        foreach (var u in Units) h.Add(u);
        return h.ToHashCode();
    }
}

/// <summary>Test mode: every unit and building (but a city-state's totem) within <paramref name="Radius"/> columns of (X, Z) is removed.</summary>
public sealed record SandboxClearCommand(int PlayerId, int X, int Z, int Radius) : Command(PlayerId);

/// <summary>
/// The units walk aboard the player's boat <see cref="Boat"/> (see <see cref="Units.BoatSystem"/>): each walks to the
/// shore beside it and steps aboard while it has a seat free. Boats and units that cannot reach it ignore it.
/// </summary>
public sealed record BoardCommand(int PlayerId, int[] Units, int Boat) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(BoardCommand? other) => base.Equals(other) && Boat == other!.Boat;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Boat);
}

/// <summary>
/// Sea watch (see Units/BoatSystem.Watch.cs): the player's warships among the units (boats that fight) are left to act on
/// their own, on <paramref name="Duty"/>: keeping station where they are, patrolling from where they are to the water nearest
/// (<paramref name="X"/>, <paramref name="Z"/>) and back, or escorting the player's boat <paramref name="Unit"/>; or, with
/// <see cref="Units.SeaDuty.None"/>, no longer. Other units ignore it.
/// </summary>
public sealed record SeaWatchCommand(int PlayerId, int[] Units, Units.SeaDuty Duty, int X = -1, int Z = -1, int Unit = 0) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(SeaWatchCommand? other) => base.Equals(other) && Duty == other!.Duty && X == other.X && Z == other.Z && Unit == other.Unit;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Duty, X, Z, Unit);
}

/// <summary>
/// The player's boats with seats among the units grapple the enemy boat <see cref="Boat"/> (see BoatSystem.Grapple.cs):
/// each sails alongside it, throws its grapples and holds it fast, and its melee soldiers aboard cross over to fight
/// its crew on its deck and take it. Other units, and boats with no seats, ignore it.
/// </summary>
public sealed record GrappleCommand(int PlayerId, int[] Units, int Boat) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(GrappleCommand? other) => base.Equals(other) && Boat == other!.Boat;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Boat);
}

/// <summary>
/// The boats among the units put whoever is aboard ashore: each sails to the nearest water by land it can be put
/// ashore on, within <see cref="Units.BoatSystem.UnloadReach"/> columns, and lands them there (see <see cref="Units.BoatSystem"/>).
/// </summary>
public sealed record UnloadCommand(int PlayerId, int[] Units) : UnitsCommand(PlayerId, Units);

/// <summary>
/// The fishing boats among the units go fishing (see <see cref="Units.UnitDef.Catch"/>): from the player's dock
/// <see cref="Dock"/>, or with 0 from their nearest dock. Other units, and boats with no dock of theirs to fish from,
/// ignore it.
/// </summary>
public sealed record FishCommand(int PlayerId, int[] Units, int Dock = 0) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(FishCommand? other) => base.Equals(other) && Dock == other!.Dock;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Dock);
}

/// <summary>
/// The player's schooners among <see cref="UnitsCommand.Units"/> ship goods between their nearest dock (by water) and
/// the player's dock <see cref="Dock"/> (see <see cref="Economy.EconomySystem.StepShip"/>), back and forth, filling the
/// supply rules of the storage nearest each from the storage nearest the other. Other units, schooners with no other
/// dock of theirs in reach, and a dock they cannot sail to, are left alone.
/// </summary>
public sealed record ShipGoodsCommand(int PlayerId, int[] Units, int Dock) : UnitsCommand(PlayerId, Units)
{
    public bool Equals(ShipGoodsCommand? other) => base.Equals(other) && Dock == other!.Dock;
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Dock);
}

/// <summary>
/// Names the player's leader (see <see cref="LeaderSystem"/>): an index into <see cref="Content.ContentDb.Leaders"/>, or -1 for
/// none. A computer player gives it once, as it starts.
/// </summary>
public sealed record LeaderCommand(int PlayerId, int Leader) : Command(PlayerId);

/// <summary>
/// Marks the player as a computer player (see <see cref="LeaderSystem.IsComputer"/>). A computer player gives it once, as
/// it starts, so every machine and a replay know it.
/// </summary>
public sealed record ComputerCommand(int PlayerId) : Command(PlayerId);

/// <summary>
/// The player's leader says one of its lines (an index into <see cref="Content.LeaderDef.Lines"/>) to every other player in the
/// match, as an alert (see <see cref="LeaderSystem"/>).
/// </summary>
public sealed record LeaderSaysCommand(int PlayerId, int Line) : Command(PlayerId);

/// <summary>
/// A call to an ally (<paramref name="Ally"/>, or -1 for every ally): attack the town at (X, Z) with me, hold it, come and
/// help there, or send <paramref name="Amount"/> of <paramref name="Good"/> (see <see cref="AllianceSystem"/>).
/// </summary>
public sealed record AllyCallCommand(int PlayerId, int Ally, AllyCallKind Kind, int X, int Z, Economy.Good Good = Economy.Good.Food, int Amount = 0)
    : Command(PlayerId);

/// <summary>
/// The player answers an ally's call (<see cref="AllyCall.Id"/>): yes or no and why; <paramref name="Line"/> is the leader's
/// line said with it (an index into <see cref="Content.LeaderDef.Lines"/>), or -1.
/// </summary>
public sealed record AllyAnswerCommand(int PlayerId, int Call, bool Yes, AllyReason Reason, int Line = -1) : Command(PlayerId);

/// <summary>The player gives an ally (<paramref name="To"/>) some of a good from their storage (see <see cref="AllianceSystem"/>).</summary>
public sealed record GiftCommand(int PlayerId, int To, Economy.Good Good, int Amount) : Command(PlayerId);
