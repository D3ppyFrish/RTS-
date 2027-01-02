using System;
using System.Collections.Generic;
using Rts.Sim.Economy;
using Rts.Sim.World;

namespace Rts.Sim.Units;

/// <summary>What an army is out to do (see <see cref="ArmySystem"/>, issue #327).</summary>
public enum ArmyGoal : byte
{
    /// <summary>No goal: the army gathers where it is and waits.</summary>
    None = 0,
    /// <summary>Attack the enemy town at a spot: its town hall first, then every other building of theirs round the spot.</summary>
    AttackTown,
    /// <summary>Hold a place: go there and fight whatever comes, never straying far from it.</summary>
    Hold,
    /// <summary>Guard a road: walk up and down between its two ends, fighting what it meets.</summary>
    GuardRoad,
    /// <summary>Raid caravans: wait at a spot and fall on the enemy caravans and carts that pass near it.</summary>
    RaidCaravans,
    /// <summary>
    /// Defend the towns (issue #415): wait at a spot, and march to whichever of the player's towns an enemy they can see
    /// comes into; back to the spot once every town is clear.
    /// </summary>
    DefendTowns,
    /// <summary>
    /// Guard the caravans (issue #421): wait at a spot, and march on whoever attacks one of the player's caravans or carts
    /// within reach of it; back to the spot once every caravan in reach is clear.
    /// </summary>
    GuardCaravans,
    /// <summary>
    /// Clear the lairs (issue #427): wait at a spot, and march on the monster lairs the player knows of within reach of
    /// it, one at a time, until each is cleared; back to the spot once every lair in reach is clear.
    /// </summary>
    ClearLairs,
    /// <summary>
    /// Take the ancient sites (issue #441): wait at a spot, and march on the ancient sites the player has seen within reach
    /// of it that they do not hold, one at a time, standing inside each until it is theirs; back to the spot once every
    /// site in reach is held. Only does anything while dominion is played.
    /// </summary>
    TakeSites,
    /// <summary>
    /// Set an ambush: hide in cover near a spot (the trap) where the enemy will come by, holding fire, and strike together
    /// once they are well inside it (see <c>ArmySystem.Ambush.cs</c>).
    /// </summary>
    Ambush,
    /// <summary>
    /// Hunt the bounties (see <c>ArmySystem.Bounties.cs</c>, <see cref="BountySystem"/>): wait at a spot, and march on the
    /// monsters with a bounty on them within reach of it that the army can beat, one at a time, for the gold; back to the
    /// spot once none in reach is worth the risk.
    /// </summary>
    HuntBounties,
    /// <summary>
    /// Waylay them (see <c>ArmySystem.Waylay.cs</c>): an ambush that picks its own trap. It watches the ground round a spot (its
    /// post), lays its trap where the enemy it has seen walks most (or, having seen none yet, on the way a rival would come),
    /// and moves it on its own once it is found, learned, or the enemy takes another way.
    /// </summary>
    Waylay,
}

/// <summary>The battle calls a player still gives an army that fights on its own (see <see cref="ArmySystem"/>).</summary>
public enum ArmyCall : byte
{
    /// <summary>Charge now: every soldier of the army attack-moves at the nearest enemy, drums beating.</summary>
    Charge = 0,
    /// <summary>Retreat: the army walks home to the nearest town hall without fighting, and waits there for a new goal or a charge.</summary>
    Retreat,
    /// <summary>Abilities: the army's heroes and soldiers use the abilities they have ready that need no target.</summary>
    Abilities,
}

/// <summary>Where an army stands with its goal.</summary>
public enum ArmyState : byte
{
    /// <summary>Going about its goal.</summary>
    Advancing = 0,
    /// <summary>Fell back on its own (see <see cref="Army.FallBack"/>): home to heal, then out again once it is fit.</summary>
    FallingBack,
    /// <summary>Called home by the player: it waits there until it is given a goal or a charge.</summary>
    Retreating,
}

/// <summary>A group of a player's soldiers with a goal and a fighting setup (see <see cref="ArmySystem"/>).</summary>
public sealed class Army
{
    public int Id { get; internal set; }
    public int Owner { get; internal set; }
    public ArmyGoal Goal { get; internal set; }
    /// <summary>The goal's spot (column X, Z): the town to attack, the place to hold, the road's first end, where to lie in wait or to wait for a raid.</summary>
    public int X { get; internal set; }
    public int Z { get; internal set; }
    /// <summary>
    /// Where the army stands to hold its place or wait at its post (column X, Z): the best ground near the goal's spot,
    /// high ground, if there is any (see ArmySystem.Ground.cs), otherwise the spot itself.
    /// </summary>
    public int StandX { get; internal set; }
    public int StandZ { get; internal set; }
    /// <summary>The road's other end (<see cref="ArmyGoal.GuardRoad"/> only).</summary>
    public int X2 { get; internal set; }
    public int Z2 { get; internal set; }
    /// <summary>Marches in formation (a line, melee in front and ranged behind) rather than each on its own.</summary>
    public bool Formation { get; internal set; } = true;
    /// <summary>The stance every soldier of the army takes (see <see cref="UnitStance"/>).</summary>
    public UnitStance Stance { get; internal set; }
    /// <summary>
    /// When to fall back: once the army's hit points are down to this many percent of the most it has had since its
    /// goal was set, it goes home; 0 never.
    /// </summary>
    public int FallBack { get; internal set; }
    public ArmyState State { get; internal set; }
    /// <summary>Where the army's main body stands (column), as of its last step.</summary>
    public int PosX { get; internal set; }
    public int PosZ { get; internal set; }
    /// <summary>
    /// The building it is attacking now (<see cref="ArmyGoal.AttackTown"/>), or the town hall of the town it is
    /// defending now (<see cref="ArmyGoal.DefendTowns"/>), or the caravan or cart (unit id) it is guarding now
    /// (<see cref="ArmyGoal.GuardCaravans"/>), or the lair (its <see cref="Lair.Id"/>) it is clearing now
    /// (<see cref="ArmyGoal.ClearLairs"/>), or the ancient site it is taking now, as its <see cref="AncientRuin.Index"/>
    /// plus one (<see cref="ArmyGoal.TakeSites"/>), or 0.
    /// </summary>
    public int Target { get; internal set; }
    /// <summary>The most hit points the army has had since its goal was set or it last fell back (its full strength).</summary>
    public int Peak { get; internal set; }
    /// <summary>The goal or setup changed since the last step: every soldier gets fresh orders.</summary>
    internal bool Fresh;
    /// <summary>
    /// Kept up to strength (issue #444, see <see cref="ArmyStrengthCommand"/>): the buildings rallied to it train its
    /// losses again, in kind, up to its <see cref="Makeup"/>.
    /// </summary>
    public bool Keep { get; internal set; }
    internal readonly List<ArmyKind> Kinds = new();
    /// <summary>
    /// Trains counters (see <c>ArmySystem.Counter.cs</c>, <see cref="ArmyCounterCommand"/>): its losses are trained again as
    /// the kind that best beats the enemies its player has seen, rather than in kind. Off unless the player turns it on.
    /// </summary>
    public bool Counters { get; internal set; }
    /// <summary>The kind (unit definition index) it last trained as a counter, or -1; and the enemy role it was against.</summary>
    public int CounterDef { get; internal set; } = -1;
    public UnitRole CounterFoe { get; internal set; }

    /// <summary>
    /// What a kept army is kept at: how many soldiers of each kind (unit definition index), in ascending order of kind.
    /// Empty while it is not kept.
    /// </summary>
    public IReadOnlyList<ArmyKind> Makeup => Kinds;

    /// <summary>How many soldiers a kept army is kept at, all kinds together.</summary>
    public int KeptAt
    {
        get
        {
            int n = 0;
            foreach (var k in Kinds) n += k.Count;
            return n;
        }
    }
    /// <summary>
    /// The tick before which an army that fell back outmatched stays home to regroup (see <c>ArmySystem.Sense.cs</c>); 0 when it
    /// fell back only to heal, or has not fallen back.
    /// </summary>
    public long RegroupUntil { get; internal set; }
    /// <summary>How many times the army has fallen back outmatched.</summary>
    public int Regroups { get; internal set; }
    /// <summary>Called to charge by the player: it fights on whatever the odds, until it is given a new goal or called home.</summary>
    public bool Committed { get; internal set; }
    /// <summary>
    /// Reads the battle (see <c>ArmySystem.Sense.cs</c>): falls back to regroup when outmatched or losing, and goes out
    /// again when the odds are better. On unless the player turns it off (<see cref="ArmySenseCommand"/>).
    /// </summary>
    public bool ReadsBattle { get; internal set; } = true;
    /// <summary>Where an army regrouping regroups (column X, Z), and what is there.</summary>
    public int RallyX { get; internal set; }
    public int RallyZ { get; internal set; }
    public RallyKind Rally { get; internal set; }
    /// <summary>The enemy weight an army regrouping fled from, as it last saw it (see <see cref="ArmySystem.Power"/>).</summary>
    public long Threat { get; internal set; }
    /// <summary>
    /// For an army regrouping (see <c>ArmySystem.Sense.cs</c>): when it fell back, its own weight then, and when it last saw
    /// the place it fled from (ticks).
    /// </summary>
    internal long FellTick, FellOurs, ThreatSeen;
    /// <summary>Where the enemy it fell back from stood, their middle (column X, Z): it looks again there while regrouping.</summary>
    public int FledX { get; internal set; }
    public int FledZ { get; internal set; }
    /// <summary>The army's and the enemy's weight at its last look at how the fight goes, and when that was.</summary>
    internal long StockOurs, StockTheirs, StockTick;
    /// <summary>
    /// Plans its way into a walled town when attacking one (see <c>ArmySystem.Siege.cs</c>): picks a breach, sets its rams,
    /// catapults, sappers, ladders and siege towers to it, covers them, and pours through once it opens. On unless the
    /// player turns it off (<see cref="ArmySiegeCommand"/>).
    /// </summary>
    public bool Siege { get; internal set; } = true;
    /// <summary>Where the army stands with getting into the town it attacks (see <see cref="SiegeStep"/>).</summary>
    public SiegeStep Step { get; internal set; }
    /// <summary>The wall section or gate it is breaking through (building id), or 0.</summary>
    public int Breach { get; internal set; }
    /// <summary>
    /// When it took up <see cref="Breach"/> and when one of its soldiers last stood at it to strike it (ticks), and the sections
    /// it gave up in this siege because nobody could get at them (ids).
    /// </summary>
    internal long BreachSince, BreachReached;
    public IReadOnlyList<int> Unreached => UnreachedIds;
    internal readonly List<int> UnreachedIds = new();
    /// <summary>
    /// The way into a walled town the player wants (see <c>ArmySystem.Approach.cs</c>): <see cref="SiegeApproach.Auto"/>, the
    /// default, lets the army pick by what it has and what it sees, and try another way when one fails.
    /// </summary>
    public SiegeApproach Approach { get; internal set; }
    /// <summary>The way in it is going about now (<see cref="SiegeApproach.Auto"/> while it has none), and why it picked it.</summary>
    public SiegeApproach Using { get; internal set; }
    public SiegeWhy Why { get; internal set; }
    /// <summary>The last way in it gave up in this siege and why (<see cref="SiegeWhy.None"/> for none), and how often it changed its way.</summary>
    public SiegeApproach Dropped { get; internal set; }
    public SiegeWhy DroppedWhy { get; internal set; }
    public int Changes { get; internal set; }
    /// <summary>The ways in it has given up (or finished, the towers down) in this siege, one bit each.</summary>
    internal int Tried;
    /// <summary>When it took up its way in, its main body's weight then, and the breach it was at and its health.</summary>
    internal long WayTick, WayWeight;
    internal int WayBreach, WayBreachHp;
    /// <summary>Its tunnel under the wall (<c>ArmySystem.Approach.cs</c>): how far it is, the sapper digging it, the crossing, when the leg began (or when another may), and how many it started.</summary>
    public TunnelDig Dig { get; internal set; }
    public int Digger { get; internal set; }
    public TunnelCrossing? Crossing { get; internal set; }
    internal long DigAt;
    internal int TunnelsDug;
    /// <summary>Its mine gallery under the wall (<c>ArmySystem.Undermine.cs</c>): the gallery's id (0 for none yet), when its sappers were sent, and how many it started.</summary>
    public int Mine { get; internal set; }
    internal long MineAt;
    internal int MinesDug;
    /// <summary>
    /// Adapts how it fights to the enemy in front of it (see <c>ArmySystem.Tactics.cs</c>): spreads out against area attacks,
    /// braces for a charge, hunts casters and engines with its riders, rushes archers, keeps its archers away from slow foes
    /// and gangs up on a great foe. On unless the player turns it off (<see cref="ArmyTacticsCommand"/>).
    /// </summary>
    public bool Adapts { get; internal set; } = true;
    /// <summary>The tactics it fights with now, as of its last look at the enemy.</summary>
    public ArmyTactic Tactics { get; internal set; }
    /// <summary>
    /// Learns from past battles (see <c>ArmySystem.Learning.cs</c>): against a rival whose troops of one kind did most of the
    /// killing among its player's soldiers, it meets that kind sooner. On unless the player turns it off (<see cref="ArmyLearnCommand"/>).
    /// </summary>
    public bool Learns { get; internal set; } = true;
    /// <summary>The rival it faces now as of its last look (the one with most weight in sight, or the owner of the town it attacks), or -1.</summary>
    public int Facing { get; internal set; } = -1;
    /// <summary>The kind of that rival's troops its lesson is about (the rival's bane), while a lesson changes how it fights; Worker for none.</summary>
    public UnitRole LessonFoe { get; internal set; }
    /// <summary>The tactics among <see cref="Tactics"/> it fights with only because of what it learned.</summary>
    public ArmyTactic Learned { get; internal set; }
    /// <summary>The lesson (rival &lt;&lt; 8 | role) it last told its player it acts on, or -1.</summary>
    internal int ToldLesson = -1;
    /// <summary>The kind of field works it dug in with last (see <c>ArmySystem.DigIn.cs</c>).</summary>
    public FieldWorkKind DigKind { get; internal set; }
    /// <summary>The great foe it is ganging up on (unit id), or 0.</summary>
    public int BigFoe { get; internal set; }
    /// <summary>Where the riders it braces against stand (column X, Z), as of its last look.</summary>
    public int BraceX { get; internal set; }
    public int BraceZ { get; internal set; }
    /// <summary>It locked the shields of soldiers that can for this brace: they come down when the charge is over.</summary>
    internal bool WallsUp;
    /// <summary>How many of its archers stand on the high ground over the enemy, or are on their way up (see <c>ArmySystem.Terrain.cs</c>), as of its last look.</summary>
    public int Perched { get; internal set; }
    /// <summary>The ground it draws a stronger enemy onto (column X, Z) and what makes it good (see <c>ArmySystem.Terrain.cs</c>).</summary>
    public int BaitX { get; internal set; }
    public int BaitZ { get; internal set; }
    public GroundWhy BaitWhy { get; internal set; }
    /// <summary>The enemy came on to it there, and it fights them on its ground.</summary>
    public bool BaitSprung { get; internal set; }
    /// <summary>How many times it has drawn an enemy onto good ground.</summary>
    public int Baits { get; internal set; }
    /// <summary>Until when it waits (or fights) on that ground, and before when it does not draw back again (ticks).</summary>
    internal long BaitUntil, BaitNext;
    /// <summary>Its siege tower rolling up to the wall (unit id), or 0.</summary>
    public int Tower { get; internal set; }
    /// <summary>The foot of the ladder its sappers raise (column X, Z), or -1.</summary>
    public int LadderX { get; internal set; } = -1;
    public int LadderZ { get; internal set; } = -1;
    /// <summary>When its ladder was ordered (or when another may be), and how many it has raised in this siege.</summary>
    internal long LadderAt;
    internal int LaddersRaised;
    /// <summary>Until when it shows that it is pouring through.</summary>
    internal long PourUntil;
    /// <summary>The last look at whether it can walk to its target: when, at what target and walk graph version, and the answer.</summary>
    internal long WalledTick = -1;
    internal int WalledTarget, WalledVersion;
    internal bool WalledResult;

    /// <summary>
    /// The way it plans round known dangers (see <c>ArmySystem.Route.cs</c>): where the plan goes (column X, Z), the waypoint
    /// it marches to first (-1 with none), and the dangers (their middles) it has gone round on the way.
    /// </summary>
    internal bool RouteSet;
    internal int RouteX, RouteZ;
    public int ViaX { get; internal set; } = -1;
    public int ViaZ { get; internal set; } = -1;
    internal readonly List<(int X, int Z)> Skirted = new();
    /// <summary>The nearest it has got to its waypoint (squared columns), and when it last got nearer (tick).</summary>
    internal long ViaBest, ViaTick;
    /// <summary>How many dangers its player knew of when its route was last planned (ArmySystem.Route.cs).</summary>
    internal int PerilsKnown;
    /// <summary>The toll town on its way it last chose about (its id, 0 for none), what it chose, and whether it lit firebrands for it (ArmySystem.Tolls.cs).</summary>
    public int TollTown { get; internal set; }
    public TollChoice Toll { get; internal set; }
    internal bool TollLit;
    /// <summary>Where it is closing ranks against wild beasts on the march, and until when (tick; 0 when it is not): ArmySystem.Route.cs.</summary>
    internal int BesetX, BesetZ;
    internal long BesetUntil, BesetSince = -(1L << 40);
    /// <summary>True while it is closing ranks against wild beasts on the march (ArmySystem.Route.cs).</summary>
    public bool ClosingRanks => BesetUntil > 0;

    /// <summary>Under the player's general (see <c>ArmySystem.General.cs</c>): the general gives it its goals until the player gives it one.</summary>
    public bool UnderGeneral { get; internal set; }
    /// <summary>What the general has it doing now, and at what (a town hall or a building, by id, or 0).</summary>
    public GeneralTask Task { get; internal set; }
    public int TaskTarget { get; internal set; }

    /// <summary>The host it fights as one with (see <c>ArmySystem.Joint.cs</c>, <see cref="ArmyHost.Id"/>), or 0.</summary>
    public int Host { get; internal set; }
    /// <summary>Where it stands with its host's joint attack, or with helping an ally.</summary>
    public JointStep Joint { get; internal set; }
    /// <summary>Its side of the town its host attacks together (column X, Z), where it waits for the others.</summary>
    public int SideX { get; internal set; }
    public int SideZ { get; internal set; }
    /// <summary>The army of its host it is marching to help (army id), or 0.</summary>
    public int HelpFor { get; internal set; }

    /// <summary>
    /// Answers its player's other armies' calls for help (see <c>ArmySystem.Rescue.cs</c>): on unless the player turns it off
    /// (<see cref="ArmyAnswerCommand"/>).
    /// </summary>
    public bool AnswersCalls { get; internal set; } = true;
    /// <summary>The army it is coming to the rescue of (army id), or 0; where it stands with that, and which way it comes at the enemy.</summary>
    public int RescueFor { get; internal set; }
    /// <summary>
    /// On relief (see <c>ArmySystem.Relief.cs</c>): sent to the rescue of the fight at (<see cref="ReliefX"/>, <see cref="ReliefZ"/>)
    /// rather than of an army; <see cref="Rescue"/>, <see cref="Flank"/> and the flank spot say how it goes, as for a rescue.
    /// </summary>
    public bool Relieving { get; internal set; }
    public int ReliefX { get; internal set; }
    public int ReliefZ { get; internal set; }
    /// <summary>The rivals (a bit per player) told that this relief is coming, once each.</summary>
    internal long ReliefSeen;
    public RescueStep Rescue { get; internal set; }
    public FlankSide Flank { get; internal set; }
    /// <summary>The spot round the enemy's flank or rear it marches to (column X, Z).</summary>
    public int FlankX { get; internal set; }
    public int FlankZ { get; internal set; }
    /// <summary>The way the enemy's front faced when it set out (times 1024): its flanks and rear are reckoned from it.</summary>
    internal int FaceDX, FaceDZ;
    /// <summary>Since when the army it came for has had no enemy round it (tick), or 0.</summary>
    internal long RescueClear;
    /// <summary>When it reckoned, setting out, it would get there (seconds after <see cref="RescueSince"/>), and when it set out (tick).</summary>
    public int RescueEta { get; internal set; }
    public long RescueSince { get; internal set; }
    /// <summary>Why it calls for help now (None while it does not), and what came of its call.</summary>
    public CallWhy Calling { get; internal set; }
    public CallAnswer Answer { get; internal set; }
    /// <summary>The monster it calls about (unit id), calling with <see cref="CallWhy.Beast"/>, else 0.</summary>
    public int Beast { get; internal set; }
    /// <summary>Coming to the rescue of an army at grips with a monster: the monster it marches on (unit id), else 0.</summary>
    public int RescueBeast { get; internal set; }
    /// <summary>
    /// Watching a fight with a monster (see <c>ArmySystem.Rescue.cs</c>): since when (tick, or 0), which monster (unit id), and
    /// its main body's hit points and the monster's then.
    /// </summary>
    internal long BeastWatch;
    internal int BeastWatched;
    internal long BeastOurs, BeastTheirs;
    /// <summary>From the last look at the fight with a monster: how long (seconds) the army lasts and the monster does, as it goes.</summary>
    public long BeastLasts { get; internal set; } = long.MaxValue;
    public long BeastKill { get; internal set; } = long.MaxValue;
    /// <summary>When its call was last made heard (tick).</summary>
    internal long CalledTick;

    /// <summary>
    /// The army's battle plan (see <c>ArmySystem.Plans.cs</c>): which ready-made plan its rules are, Custom for rules the player
    /// put together or changed, or None for no plan (it reads the battle and adapts on its own).
    /// </summary>
    public BattlePlan Plan { get; internal set; }
    internal readonly List<BattleRule> Rules = new();
    /// <summary>The rules of its battle plan, in the order it looks at them; empty with no plan.</summary>
    public IReadOnlyList<BattleRule> PlanRules => Rules;
    /// <summary>The rule of its plan it acts on now (index into <see cref="PlanRules"/>), or -1.</summary>
    public int Acting { get; internal set; } = -1;
    /// <summary>Where the enemy round it stood at its plan's last look (column X, Z): what a hold or a chase faces.</summary>
    internal int FaceX, FaceZ;

    /// <summary>Where it stands with its ambush (<see cref="ArmyGoal.Ambush"/>, see <c>ArmySystem.Ambush.cs</c>).</summary>
    public AmbushStep Ambush { get; internal set; }
    /// <summary>The middle of the cover it lies in by its trap (column X, Z).</summary>
    public int HideX { get; internal set; }
    public int HideZ { get; internal set; }
    /// <summary>The covered columns its soldiers lie on (x | z &lt;&lt; 16), nearest the middle first.</summary>
    internal readonly List<int> Hides = new();
    /// <summary>Its soldiers (ids, sorted) lying in wait, holding their fire, and those of them hidden in cover, as of its last look.</summary>
    internal readonly List<int> Lying = new(), Hidden = new();
    /// <summary>How many of its soldiers are hidden in cover now.</summary>
    public int HiddenCount => Ambush == AmbushStep.Waiting ? Hidden.Count : 0;

    /// <summary>How many hiding places in cover it found round its spot (0: none, it waits in the open).</summary>
    public int CoverCount => Hides.Count;
    /// <summary>When its ambush last changed step (or, sprung, when it last had an enemy round the trap); its hit points at its last look lying in wait.</summary>
    internal long AmbushTick;
    internal int AmbushHp;
    /// <summary>The enemy unit (id) that last found its ambush, or 0.</summary>
    public int Spotter { get; internal set; }
    /// <summary>How many enemies in the trap it is letting pass, too strong for it, or 0.</summary>
    public int LetPass { get; internal set; }
    /// <summary>How many times it has sprung its ambush, with the surprise, and slipped away found.</summary>
    public int Springs { get; internal set; }
    public int Surprises { get; internal set; }
    public int Slips { get; internal set; }
    /// <summary>The spot it watches over waylaying (<see cref="ArmyGoal.Waylay"/>, column X, Z); its trap (X, Z) lies within reach of it.</summary>
    public int PostX { get; internal set; }
    public int PostZ { get; internal set; }
    /// <summary>Why it laid its trap where it lies now (waylaying), and how many times it has moved it on its own.</summary>
    public WaylayWhy TrapWhy { get; internal set; }
    public int TrapMoves { get; internal set; }
    /// <summary>When it laid its trap where it lies now, and how many springs it had by then (waylaying).</summary>
    internal long TrapLaid;
    internal int TrapSprings;
    /// <summary>Traps it left (waylaying): found, learned by the enemy, or walked round; it lays the next elsewhere (x | z &lt;&lt; 16, tick).</summary>
    internal readonly List<(int At, long Tick)> Spent = new();
    /// <summary>When it last sprang its ambush (-1 never): its soldiers leap out of cover together (the look).</summary>
    public long SprangTick { get; internal set; } = -1;

    internal readonly List<ArmyMember> Roll = new();

    /// <summary>The army's soldiers (ids), in ascending order.</summary>
    public IEnumerable<int> Members
    {
        get { foreach (var m in Roll) yield return m.Id; }
    }

    public int Count => Roll.Count;

    /// <summary>True if the soldier (id) is in the army's main body; false while it is on its way out to it or home healing.</summary>
    public bool InBody(int id) => Find(id) is >= 0 and int k && Roll[k].InBody;

    /// <summary>True if the soldier (id) is on its way home to heal, or healing there.</summary>
    public bool Healing(int id) => Find(id) is >= 0 and int k && Roll[k].Healing;

    /// <summary>Where the soldier (id) rests, swapped out of the line (see <c>ArmySystem.Rotation.cs</c>); None when it is not.</summary>
    public RestKind Resting(int id) => Find(id) is >= 0 and int k && Roll[k].RestUntil > 0 ? Roll[k].Rest : RestKind.None;

    /// <summary>How many of its soldiers rest now, swapped out of the line.</summary>
    public int RestingCount
    {
        get { int n = 0; foreach (var m in Roll) if (m.RestUntil > 0) n++; return n; }
    }

    /// <summary>
    /// Swaps out its wounded (see <c>ArmySystem.Rotation.cs</c>): a hurt soldier at the front changes places with a fresh one
    /// and rests behind the line until it is fit. On unless the player turns it off (<see cref="ArmyRotateCommand"/>).
    /// </summary>
    public bool Rotates { get; internal set; } = true;
    /// <summary>How many times two of its soldiers have changed places in the line.</summary>
    public int Swaps { get; internal set; }

    /// <summary>
    /// Holds back a reserve (see <c>ArmySystem.Reserve.cs</c>): in a big fight part of the army trails the main body and
    /// falls on the enemy's flank or rear once they are drawn in. Set by <see cref="ArmyReserveCommand"/>.
    /// </summary>
    public bool HoldsReserve { get; internal set; } = ArmySystem.ReserveByDefault;
    /// <summary>What its reserve is doing.</summary>
    public ReserveStep Reserve { get; internal set; }
    /// <summary>The side its reserve comes at the enemy from, once it sets out.</summary>
    public FlankSide ReserveFlank { get; internal set; }
    /// <summary>Where its reserve is going: the spot behind the main body it trails to, or the one round the enemy's flank.</summary>
    public int ReserveX { get; internal set; }
    public int ReserveZ { get; internal set; }
    /// <summary>When (seconds from when it set out) the reserve reckoned it would get round the enemy.</summary>
    public int ReserveEta { get; internal set; }
    /// <summary>How many times its reserve has fallen on the enemy.</summary>
    public int ReserveStrikes { get; internal set; }
    // The enemy's front as the reserve reckoned it when it set out, the way the army was heading (1024 a column), when the
    // reserve's step began, and the most the main body has weighed in the fight (for wearing down).
    internal int ReserveFaceDX, ReserveFaceDZ, HeadDX, HeadDZ;
    internal long ReservePeak;
    /// <summary>The tick its reserve's step (held back, going round, striking) began, or it last rejoined the main body.</summary>
    public long ReserveSince { get; internal set; }

    /// <summary>True if the soldier (id) is in the army's reserve.</summary>
    public bool InReserve(int id) => Find(id) is >= 0 and int k && Roll[k].Reserve;

    /// <summary>How many of its soldiers are in its reserve now.</summary>
    public int ReserveCount
    {
        get { int n = 0; foreach (var m in Roll) if (m.Reserve) n++; return n; }
    }

    internal int Find(int id)
    {
        int lo = 0, hi = Roll.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            int d = Roll[mid].Id;
            if (d == id) return mid;
            if (d < id) lo = mid + 1;
            else hi = mid - 1;
        }
        return -1;
    }

    internal void Add(int id)
    {
        if (Find(id) >= 0) return;
        int k = 0;
        while (k < Roll.Count && Roll[k].Id < id) k++;
        Roll.Insert(k, new ArmyMember { Id = id });
    }
}

/// <summary>How many soldiers of one kind (unit definition index) a kept army is kept at.</summary>
public readonly record struct ArmyKind(int Def, int Count);

internal struct ArmyMember
{
    public int Id;
    public bool InBody;
    public bool Healing;
    /// <summary>Healing by a healer in the field (see <see cref="CombatSystem.StartPatchUp"/>) rather than at home.</summary>
    public bool Field;
    /// <summary>Swapped out of the line, resting until this tick (0 when it is not; see <c>ArmySystem.Rotation.cs</c>), and where.</summary>
    public long RestUntil;
    public RestKind Rest;
    /// <summary>The tick before which it does not step back out of the line again.</summary>
    public long NextSwap;
    /// <summary>Held back in the army's reserve (see <c>ArmySystem.Reserve.cs</c>).</summary>
    public bool Reserve;
}

/// <summary>
/// Armies (issue #327): the player groups soldiers into an army and gives it a goal (attack a town, hold a place, guard
/// a road, raid caravans, defend the towns, guard the caravans, clear the lairs, take the ancient sites) and a fighting setup (formation, stance, when to fall back); the army then moves and fights
/// toward its goal on its own. Once a second each army looks at its soldiers: those far from its main body walk out to
/// it (reinforcements from a building rallied to the army, and the healed coming back); those badly hurt go home to the
/// nearest town hall to heal and come back once they are fit; and the rest get the orders their goal needs whenever
/// they have none. Like automation it acts only through the commands a player could give, and an order of the
/// player's to one of its soldiers is carried out first: the army only gives orders to soldiers with nothing to do.
/// The player keeps a few battle calls (<see cref="ArmyCall"/>).
/// </summary>
public sealed partial class ArmySystem
{
    private const int Tps = Simulation.TicksPerSecond;
    /// <summary>Columns from the main body within which a soldier counts as part of it.</summary>
    public const int GatherRadius = 12;
    /// <summary>A soldier holding a place goes back to it once it is idle further than this many columns from it.</summary>
    public const int HoldRadius = 6;
    /// <summary>How far round its spot (columns) an army attacking a town looks for the enemy's buildings.</summary>
    public const int TownRadius = 24;
    /// <summary>Columns short of its target building where an army attacking a town forms up first.</summary>
    public const int StageDistance = 10;
    /// <summary>How far round its spot (columns) an army raiding caravans falls on them.</summary>
    public const int RaidRadius = 24;
    /// <summary>How far from its main body (columns) a charging army looks for the enemy to charge.</summary>
    public const int ChargeRadius = 20;
    /// <summary>A soldier home healing goes back out once it has this many percent of its hit points.</summary>
    public const int HealedPercent = 90;
    /// <summary>An army that fell back goes out again once it has this many percent of its full strength.</summary>
    public const int ResumePercent = 90;
    /// <summary>How far from one of the player's town halls (columns) an enemy counts as in the town, for an army defending the towns.</summary>
    public const int DefendRadius = 24;
    /// <summary>How far from its post (columns) an army guarding the caravans looks after the player's caravans and carts.</summary>
    public const int GuardReach = 40;
    /// <summary>How near a caravan or cart (columns) an enemy counts as attacking it, for an army guarding the caravans.</summary>
    public const int EscortRadius = 10;
    /// <summary>How far from its post (columns) an army clearing the lairs goes after the monster lairs round it.</summary>
    public const int HuntReach = 48;
    /// <summary>How far from its post (columns) an army taking the ancient sites goes after the sites round it.</summary>
    public const int SiteReach = 48;
    /// <summary>Columns from a site's middle (across) over which an army taking it spreads out, inside its walls.</summary>
    private const int SiteSpread = 2;
    /// <summary>The highest <see cref="Army.FallBack"/> a player can set.</summary>
    public const int MaxFallBack = 90;

    private readonly Simulation _sim;
    private readonly List<Army> _armies = new();
    private int _nextId = 1;

    public ArmySystem(Simulation sim)
    {
        _sim = sim;
    }

    private UnitStore U => _sim.Units;

    /// <summary>Every army, in ascending id order.</summary>
    public IReadOnlyList<Army> All => _armies;

    public Army? Get(int id)
    {
        foreach (var a in _armies) if (a.Id == id) return a;
        return null;
    }

    /// <summary>The army the unit (id) belongs to, or null.</summary>
    public Army? Of(int unitId)
    {
        foreach (var a in _armies) if (a.Find(unitId) >= 0) return a;
        return null;
    }

    /// <summary>True if the unit can serve in an army: a fighting unit, not a worker, caravan, cart or boat.</summary>
    public bool CanServe(int i)
    {
        var def = _sim.Content.Units[U.Def[i]];
        return (def.CanAttack || def.SiegeTower) && def.Role is not (UnitRole.Worker or UnitRole.Trader or UnitRole.Hauler) && !def.IsBoat;
    }

    // --- Commands ----------------------------------------------------------------------------------

    /// <summary>Forms a new army of the command's soldiers, adds them to one of the player's armies, or takes them out of theirs.</summary>
    internal void Apply(ArmyCommand c)
    {
        var units = _sim.OwnedUnits(c);
        units.RemoveAll(i => !CanServe(i));
        Army? army = null;
        if (c.Army > 0)
        {
            army = Get(c.Army);
            if (army == null || army.Owner != c.PlayerId) return;
        }
        else if (c.Army == 0)
        {
            if (units.Count == 0) return;
            army = new Army { Id = _nextId++, Owner = c.PlayerId };
            _armies.Add(army);
        }
        foreach (int i in units)
        {
            int id = U.Id[i];
            var old = Of(id);
            if (old == army) continue;
            if (old != null)
            {
                Leave(old, id);
                if (old.Keep) Count(old, U.Def[i], -1); // taken out by the player: not a loss to train again
            }
            army?.Add(id);
            if (army is { Keep: true }) Count(army, U.Def[i], 1);
        }
        if (army != null) army.Peak = Math.Max(army.Peak, Strength(army).Full);
        _armies.RemoveAll(Gone);
    }

    internal void Apply(ArmyGoalCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || !Enum.IsDefined(c.Goal)) return;
        if (c.Goal != ArmyGoal.None && !OnMap(c.X1, c.Z1)) return;
        if (c.Goal == ArmyGoal.GuardRoad && (!OnMap(c.X2, c.Z2) || c.X1 == c.X2 && c.Z1 == c.Z2)) return;
        TakeCharge(a); // the player's order wins over the general's (ArmySystem.General.cs)
        StopRescue(a); // and over a rescue (ArmySystem.Rescue.cs)
        SetGoal(a, c.Goal, c.X1, c.Z1, c.X2, c.Z2);
        ShareGoal(a); // an attack on a town goes to the whole host (ArmySystem.Joint.cs)
    }

    private void SetGoal(Army a, ArmyGoal goal, int x1, int z1, int x2, int z2)
    {
        if (goal != a.Goal || x1 != a.X || z1 != a.Z) StopRescue(a); // a new goal (the general's) ends a rescue
        if (goal != ArmyGoal.Waylay) LeaveWaylay(a); // its trap spent for the next (ArmySystem.Waylay.cs)
        a.Goal = goal;
        (a.X, a.Z) = (x1, z1);
        (a.X2, a.Z2) = goal == ArmyGoal.GuardRoad ? (x2, z2) : (0, 0);
        a.Target = 0;
        a.Committed = false;
        if (a.Joint != JointStep.Helping) a.Joint = JointStep.None;
        EndSiege(a);
        (a.StandX, a.StandZ) = Holds(goal) ? GoodGround(a.X, a.Z) : (a.X, a.Z);
        // A goal given now is the player's word: it does not draw back from it on its own for a while (ArmySystem.Terrain.cs).
        a.Tactics &= ~ArmyTactic.Bait;
        a.BaitSprung = false;
        a.BaitNext = Math.Max(a.BaitNext, _sim.Tick + (long)BaitGraceSeconds * Tps);
        Resume(a);
        SetAmbush(a); // an ambush picks its cover (ArmySystem.Ambush.cs)
    }

    internal void Apply(ArmySetupCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId || !Enum.IsDefined(c.Stance)) return;
        a.Formation = c.Formation;
        a.Stance = c.Stance;
        a.FallBack = Math.Clamp(c.FallBack, 0, MaxFallBack);
    }

    internal void Apply(ArmyCallCommand c)
    {
        var a = Get(c.Army);
        if (a == null || a.Owner != c.PlayerId) return;
        Prune(a);
        var fit = Fit(a);
        if (fit.Count == 0) return;
        if (c.Call != ArmyCall.Abilities)
        {
            TakeCharge(a); // a charge or a retreat is the player's say over where it goes
            StopRescue(a);
        }
        switch (c.Call)
        {
            case ArmyCall.Charge:
                Resume(a);
                a.Committed = true;
                a.Fresh = false;
                Charge(a, fit);
                break;
            case ArmyCall.Retreat:
                a.State = ArmyState.Retreating;
                a.Committed = false;
                a.RegroupUntil = 0;
                a.Rally = RallyKind.None;
                GoHome(a, fit);
                break;
            case ArmyCall.Abilities:
            {
                var ids = Ids(fit);
                Issue(new ChargeCommand(a.Owner, ids));
                Issue(new ForcedMarchCommand(a.Owner, ids));
                Issue(new GlamourCommand(a.Owner, ids));
                Issue(new CaltropsCommand(a.Owner, ids));
                Issue(new SmokeCommand(a.Owner, ids));
                break;
            }
        }
    }

    /// <summary>
    /// A unit (id) the player's building <paramref name="b"/> has just trained joins the army it rallies to (see
    /// <see cref="Building.RallyArmy"/>), and will walk out to it. False if it cannot (the army is gone, or the unit
    /// cannot serve in one): then it stays at the door.
    /// </summary>
    internal bool Reinforce(Building b, int id)
    {
        var a = Get(b.RallyArmy);
        int i = U.IndexOf(id);
        if (a == null || a.Owner != b.Owner || i < 0 || !CanServe(i)) return false;
        a.Add(id);
        return true;
    }

    private bool OnMap(int x, int z) => x >= 0 && z >= 0 && x < _sim.World.SizeX && z < _sim.World.SizeZ;

    private void Resume(Army a)
    {
        a.State = ArmyState.Advancing;
        a.Acting = -1;
        a.RegroupUntil = 0;
        a.Fresh = true;
        a.Peak = Strength(a).Full;
        a.Rally = RallyKind.None;
        a.Threat = 0;
        a.StockOurs = a.StockTheirs = a.StockTick = 0;
        a.RouteSet = false; // planned again from where it stands (ArmySystem.Route.cs)
        (a.ViaX, a.ViaZ) = (-1, -1);
    }

    private void Leave(Army a, int id)
    {
        int k = a.Find(id);
        if (k >= 0) a.Roll.RemoveAt(k);
    }

    // --- Step --------------------------------------------------------------------------------------

    /// <summary>Once a second for each army (spread over the ticks): its soldiers get the orders their goal needs.</summary>
    public void Step()
    {
        // A general looks at the war even with no armies left, so that it says so (ArmySystem.General.cs).
        StepGenerals();
        StepLessons(); // what each side learns from its battles (ArmySystem.Lessons.cs)
        StepTrails(); // where each side has seen its enemies walk (ArmySystem.Waylay.cs)
        if (_armies.Count == 0) return;
        StepHosts(); // joint attacks and help between armies (ArmySystem.Joint.cs)
        StepRescues(); // calls for help between a person's armies (ArmySystem.Rescue.cs)
        ReleaseReliefs(); // armies sent to the relief of a fight (ArmySystem.Relief.cs)
        StepSightings(); // enemies seen, for armies training counters (ArmySystem.Counter.cs)
        ForgetFelt(); // dangers felt on the march long enough ago (ArmySystem.Route.cs)
        long tick = _sim.Tick;
        for (int k = 0; k < _armies.Count; k++)
        {
            var a = _armies[k];
            if ((tick + a.Id) % Tps != 0 && !a.Fresh) continue;
            Prune(a);
            if (a.Count > 0) StepArmy(a);
            if (a.Keep) Refill(a); // issue #444
        }
        _armies.RemoveAll(Gone);
        CountLying(); // armies lying in wait (ArmySystem.Ambush.cs)
        foreach (var h in _hosts) h.Ids.RemoveAll(id => Get(id) == null);
        _hosts.RemoveAll(h => h.Ids.Count < 2 && Dissolve(h));
    }

    /// <summary>Drops soldiers that died or changed hands.</summary>
    private void Prune(Army a)
    {
        a.Roll.RemoveAll(m => U.IndexOf(m.Id) is var i && (i < 0 || U.Owner[i] != a.Owner));
    }

    private void StepArmy(Army a)
    {
        var u = U;
        EndRests(a); // those swapped out of the line and rested go back to it (ArmySystem.Rotation.cs)
        // Who is hurt goes home to heal, who is healed comes back.
        var healing = new List<int>();
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            int i = u.IndexOf(m.Id);
            if (m.Healing)
            {
                if (u.Hp[i] * 100 >= _sim.MaxHpOf(i) * HealedPercent) m.Healing = m.InBody = m.Field = false;
                else if (m.Field && !_sim.Combat.PatchingUp(i))
                {
                    // Its healer is gone (or it was given another order): home to heal after all, or back to the fight.
                    m.Field = false;
                    if (Home(a.Owner, u.X[i].FloorToInt(), u.Z[i].FloorToInt()) != null) healing.Add(i);
                    else m.Healing = false;
                }
            }
            else if (_sim.Combat.Hurt(i) && _sim.Combat.StartPatchUp(i))
            {
                // A healer in sight: patched up behind the line rather than the long walk home (CombatSystem.PatchUp.cs).
                m.Healing = m.Field = true;
                m.InBody = false;
            }
            else if (_sim.Combat.Hurt(i) && Home(a.Owner, u.X[i].FloorToInt(), u.Z[i].FloorToInt()) != null
                     && !(a.State == ArmyState.Advancing && _sim.Monsters.InFrontier(u.X[i].FloorToInt(), u.Z[i].FloorToInt())))
            {
                // Out in a vast map's frontier it stays with the army rather than walk home alone through the wilds
                // (MonsterSystem.Frontier.cs), where those sent home were pulled down on the way.
                m.Healing = true;
                m.InBody = false;
                healing.Add(i);
            }
            a.Roll[k] = m;
        }
        foreach (int i in healing) SendHome(a.Owner, i);

        var fit = Fit(a);
        if (fit.Count == 0) return;
        MarkBody(a, fit);
        Stances(a, fit);

        var (full, now) = Strength(a);
        if (a.State != ArmyState.Advancing) EndTactics(a); // tactics are for going about its goal (ArmySystem.Tactics.cs)
        if (!CanHoldReserve(a)) EndReserve(a); // the reserve is for going about its goal on its own (ArmySystem.Reserve.cs)
        if (a.State == ArmyState.Advancing)
        {
            a.Peak = Math.Max(a.Peak, full);
            if (a.FallBack > 0 && a.Goal != ArmyGoal.None && now * 100 <= a.FallBack * a.Peak)
            {
                a.State = ArmyState.FallingBack;
                a.RegroupUntil = 0;
                GoHome(a, fit);
                return;
            }
            // Lying in wait, or on its way into cover, it keeps hidden rather than read the battle (ArmySystem.Ambush.cs).
            if (Ambushes(a) && a.Ambush != AmbushStep.Sprung && StepAmbush(a, fit)) return;
            // A battle plan's rules (ArmySystem.Plans.cs) take over reading the battle: outmatched or losing where it
            // stands, it falls back to regroup only when a rule says so (ArmySystem.Sense.cs).
            if (a.Rules.Count > 0 ? FollowPlan(a, fit) : ReadBattle(a, fit)) return;
            // Wild beasts falling on it on the march: it closes ranks against them (ArmySystem.Route.cs).
            if (Beset(a, fit)) return;
        }
        else if (a.State == ArmyState.FallingBack && a.RegroupUntil > 0)
        {
            // Regrouping: out again once the odds are better, otherwise on to the rally point.
            if (Regrouped(a)) Resume(a);
            else
            {
                Withdraw(a, fit);
                return;
            }
        }
        else
        {
            if (a.State == ArmyState.FallingBack && now * 100 >= full * ResumePercent)
            {
                Resume(a);
            }
            else
            {
                GoHome(a, fit);
                return;
            }
        }

        // Adapting to the enemy in front of it (ArmySystem.Tactics.cs): bracing, it holds where it stands. The reserve held
        // back behind it has its own orders (ArmySystem.Reserve.cs).
        var line = a.Reserve == ReserveStep.None ? fit : fit.FindAll(i => !a.InReserve(u.Id[i]));
        bool braced = Adapt(a, line);
        // Swapping out the wounded: those resting are left be, the hurt at the front change places (ArmySystem.Rotation.cs).
        Rotate(a, line, braced);
        // The reserve trails the main body, and goes round the enemy's flank and falls on them once they are drawn in.
        StepReserve(a, fit);

        if (a.Goal == ArmyGoal.DefendTowns)
        {
            // A raid on another town (or the last one over) sends the whole main body off at once, not only the idle.
            var threat = Threat(a);
            int hall = threat?.Hall.Id ?? 0;
            if (hall != a.Target) a.Fresh = true;
            a.Target = hall;
            _raider = threat?.Raider ?? -1;
        }
        else if (a.Goal == ArmyGoal.GuardCaravans)
        {
            // The same for an attack on another caravan, or the last one over.
            var threat = CaravanThreat(a);
            int caravan = threat?.Caravan ?? 0;
            if (caravan != a.Target) a.Fresh = true;
            a.Target = caravan;
            _raider = threat?.Raider ?? -1;
        }
        else if (a.Goal == ArmyGoal.ClearLairs)
        {
            // The same for a lair cleared or a new one taken on.
            var hunt = LairToClear(a);
            int lair = hunt?.Lair.Id ?? 0;
            if (lair != a.Target) a.Fresh = true;
            a.Target = lair;
            _raider = hunt?.Beast ?? -1;
            _hunt = hunt;
        }
        else if (a.Goal == ArmyGoal.TakeSites)
        {
            // The same for a site taken (or lost) or a new one gone after.
            var site = SiteToTake(a);
            int target = site == null ? 0 : site.Index + 1;
            if (target != a.Target) a.Fresh = true;
            a.Target = target;
            _site = site;
        }
        else if (a.Goal == ArmyGoal.HuntBounties)
        {
            // The same for a bounty claimed (or given up) or a new one gone after (ArmySystem.Bounties.cs).
            var prey = BountyToHunt(a);
            if (prey != a.Target) a.Fresh = true;
            a.Target = prey;
        }
        if (a.Goal == ArmyGoal.ClearLairs && _hunt is var (haunt, _, _)) KindleWardfires(a, haunt, fit); // ArmySystem.Haunts.cs
        bool fresh = a.Fresh;
        a.Fresh = false;
        // Reinforcements and the healed walk out to the main body.
        var join = new List<int>();
        var body = new List<int>();
        foreach (int i in fit)
        {
            if (u.Id[i] == a.Tower && a.Tower != 0) continue; // a siege tower at the wall stays there (ArmySystem.Siege.cs)
            if (_taken.Contains(u.Id[i])) continue; // given its orders by a tactic (ArmySystem.Tactics.cs)
            if (a.InBody(u.Id[i])) { if (fresh || Idle(i)) body.Add(i); }
            else if (fresh || Idle(i) || Far(u.DestX[i], u.DestZ[i], a.PosX, a.PosZ, GatherRadius / 2)) join.Add(i);
        }
        if (join.Count > 0) Issue(new AttackMoveCommand(a.Owner, Ids(join), a.PosX, a.PosZ));
        // The siege plan looks every second, busy soldiers or not (ArmySystem.Siege.cs).
        if (braced) return;
        // The rule of its plan it acts on may hold it where it is, or send it after the enemy that runs (ArmySystem.Plans.cs).
        if (ActingRule(a) is { Do: BattleDo.Chase }) Chase(a, body);
        if (PlanHolds(a)) return;
        // Pay, fight or go round a toll town on the way (ArmySystem.Tolls.cs).
        if (TollStep(a, fit, body, fresh)) return;
        // Helping an ally that is losing, or gathering on its side for a joint attack (ArmySystem.Joint.cs).
        // Or coming to the rescue of another of its player's armies (ArmySystem.Rescue.cs).
        if (GoHelp(a, body) || GoRescue(a, body) || GoRelief(a, body) || Gather(a, body)) return;
        if (body.Count > 0 || a.Goal == ArmyGoal.AttackTown && a.Siege || Ambushes(a)) Pursue(a, body);
    }

    /// <summary>The army's soldiers (indexes) that are not off healing.</summary>
    private List<int> Fit(Army a)
    {
        var fit = new List<int>(a.Roll.Count);
        foreach (var m in a.Roll)
            if (!m.Healing) fit.Add(U.IndexOf(m.Id));
        return fit;
    }

    /// <summary>
    /// Finds the main body: the soldiers within <see cref="GatherRadius"/> of where it stood, or with none left there,
    /// round the soldier nearest the middle of them all; then moves its place to their middle.
    /// </summary>
    private void MarkBody(Army a, List<int> fit)
    {
        var u = U;
        bool any = false;
        foreach (int i in fit) any |= a.InBody(u.Id[i]);
        if (!any)
        {
            // Round the soldiers not held back in the reserve (all of them with none else).
            var core = fit.FindAll(i => !a.InReserve(u.Id[i]));
            if (core.Count == 0) core = fit;
            long sx = 0, sz = 0;
            foreach (int i in core) { sx += u.X[i].FloorToInt(); sz += u.Z[i].FloorToInt(); }
            int mx = (int)(sx / core.Count), mz = (int)(sz / core.Count);
            long best = long.MaxValue;
            foreach (int i in core)
            {
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), mx, mz);
                if (d >= best) continue;
                best = d;
                (a.PosX, a.PosZ) = (u.X[i].FloorToInt(), u.Z[i].FloorToInt());
            }
        }
        long bx = 0, bz = 0;
        int n = 0;
        for (int k = 0; k < a.Roll.Count; k++)
        {
            var m = a.Roll[k];
            if (m.Healing) continue;
            if (m.Reserve)
            {
                // Held back behind the main body (ArmySystem.Reserve.cs): not part of it, nor walked out to it.
                m.InBody = false;
                a.Roll[k] = m;
                continue;
            }
            int i = u.IndexOf(m.Id);
            int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
            m.InBody = !Far(x, z, a.PosX, a.PosZ, GatherRadius);
            a.Roll[k] = m;
            if (!m.InBody) continue;
            bx += x;
            bz += z;
            n++;
        }
        if (n > 0) (a.PosX, a.PosZ) = ((int)(bx / n), (int)(bz / n));
    }

    /// <summary>Every soldier of the army takes its stance.</summary>
    private void Stances(Army a, List<int> fit)
    {
        List<int>? off = null;
        foreach (int i in fit)
            if (U.Stance[i] != a.Stance) (off ??= new List<int>()).Add(i);
        if (off != null) Issue(new StanceCommand(a.Owner, Ids(off), a.Stance));
    }

    /// <summary>The army's full strength (the hit points of all its living soldiers when unhurt) and what it has now.</summary>
    private (int Full, int Now) Strength(Army a)
    {
        int full = 0, now = 0;
        foreach (var m in a.Roll)
        {
            int i = U.IndexOf(m.Id);
            if (i < 0) continue;
            full += _sim.MaxHpOf(i);
            now += U.Hp[i];
        }
        return (full, now);
    }

    /// <summary>True if the soldier has nothing to do: no order, no fight, no job, and is not running away.</summary>
    private bool Idle(int i)
    {
        var u = U;
        return u.Order[i] == UnitOrder.Idle && u.Combat[i] == CombatOrder.Auto && u.Target[i] == 0 && u.TargetBuilding[i] == 0
               && u.Job[i] == UnitJob.None && u.Rout[i] == 0;
    }

    // --- Goals -------------------------------------------------------------------------------------

    /// <summary>Gives the main body's idle soldiers (indexes) the orders the army's goal needs.</summary>
    private void Pursue(Army a, List<int> body)
    {
        var u = U;
        switch (a.Goal)
        {
            case ArmyGoal.AttackTown:
            {
                var target = PickTarget(a);
                if (target == null && !_sim.Vision.Sees(a.Owner, a.X, a.Z))
                {
                    // A town it has not seen yet (or not since it was last there): on to it, to find what to attack. (Turning
                    // to hold the place at once left a general's attack on an unscouted town standing idle by it.)
                    March(a, body, a.X, a.Z, a.X + a.X - a.PosX, a.Z + a.Z - a.PosZ);
                    break;
                }
                if (target == null)
                {
                    // Nothing of the enemy's left there: the army holds the place it took.
                    a.Goal = ArmyGoal.Hold;
                    EndSiege(a);
                    (a.StandX, a.StandZ) = GoodGround(a.X, a.Z);
                    Pursue(a, body);
                    return;
                }
                // Walled out: the siege plan works out how to get in (ArmySystem.Siege.cs).
                if (Besiege(a, target, body)) break;
                int tx = (target.X + target.MaxX) / 2, tz = (target.Z + target.MaxZ) / 2;
                var (sx, sz) = Stage(a.PosX, a.PosZ, tx, tz, StageDistance);
                var attack = new List<int>();
                var march = new List<int>();
                foreach (int i in body)
                    (target.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= StageDistance + HoldRadius && !_sim.Content.Units[u.Def[i]].SiegeTower ? attack : march).Add(i);
                // The town's defence broken: the soldiers there spread out over its buildings (ArmySystem.Sack.cs).
                if (attack.Count > 0 && !Sack(a, target, attack)) Issue(new AttackBuildingCommand(a.Owner, Ids(attack), target.Id));
                if (march.Count > 0) March(a, march, sx, sz, tx, tz);
                break;
            }
            case ArmyGoal.Hold:
            {
                // It holds the best ground by the place (ArmySystem.Ground.cs), facing on the way it came.
                var go = new List<int>();
                foreach (int i in body)
                    if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) go.Add(i);
                if (go.Count > 0) March(a, go, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
                break;
            }
            case ArmyGoal.GuardRoad:
            {
                var toB = new List<int>();
                var toA = new List<int>();
                var go = new List<int>();
                foreach (int i in body)
                {
                    int x = u.X[i].FloorToInt(), z = u.Z[i].FloorToInt();
                    if (!Far(x, z, a.X, a.Z, HoldRadius)) toB.Add(i);
                    else if (!Far(x, z, a.X2, a.Z2, HoldRadius)) toA.Add(i);
                    else go.Add(i);
                }
                if (toB.Count > 0) Issue(new PatrolCommand(a.Owner, Ids(toB), a.X2, a.Z2));
                if (toA.Count > 0) Issue(new PatrolCommand(a.Owner, Ids(toA), a.X, a.Z));
                if (go.Count > 0) March(a, go, a.X, a.Z, a.X2, a.Z2);
                break;
            }
            case ArmyGoal.DefendTowns:
            case ArmyGoal.GuardCaravans:
            {
                if (_raider >= 0)
                {
                    int rx = u.X[_raider].FloorToInt(), rz = u.Z[_raider].FloorToInt();
                    March(a, body, rx, rz, rx + rx - a.PosX, rz + rz - a.PosZ);
                    break;
                }
                // Every town (or caravan in reach) is clear: back to the post, as an army holding a place, on its best ground.
                var go = new List<int>();
                foreach (int i in body)
                    if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) go.Add(i);
                if (go.Count > 0) March(a, go, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
                break;
            }
            case ArmyGoal.ClearLairs:
            {
                if (_hunt is var (lair, beast, totem))
                {
                    if (beast >= 0)
                    {
                        int bx = u.X[beast].FloorToInt(), bz = u.Z[beast].FloorToInt();
                        March(a, body, bx, bz, bx + bx - a.PosX, bz + bz - a.PosZ);
                    }
                    else if (totem != null)
                    {
                        // A nest whose totem stands: knock the totem down, fighting the pack as it comes.
                        int tx = (totem.X + totem.MaxX) / 2, tz = (totem.Z + totem.MaxZ) / 2;
                        var hit = new List<int>();
                        var march = new List<int>();
                        foreach (int i in body)
                            (totem.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= StageDistance + HoldRadius ? hit : march).Add(i);
                        if (hit.Count > 0) Issue(new AttackBuildingCommand(a.Owner, Ids(hit), totem.Id));
                        if (march.Count > 0) March(a, march, tx, tz, tx + tx - a.PosX, tz + tz - a.PosZ);
                    }
                    else
                    {
                        // None of the pack in sight: to where it is at home.
                        var go = new List<int>();
                        foreach (int i in body)
                            if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), lair.HomeX, lair.HomeZ, HoldRadius)) go.Add(i);
                        if (go.Count > 0) March(a, go, lair.HomeX, lair.HomeZ, lair.HomeX + lair.HomeX - a.PosX, lair.HomeZ + lair.HomeZ - a.PosZ);
                    }
                    break;
                }
                // Every lair in reach is clear: the chests in reach next, looked over before anyone reaches for one (ArmySystem.Chests.cs).
                if (ChestStep(a, body)) break;
                // Every lair in reach is clear: back to the post, as an army holding a place.
                var back = new List<int>();
                foreach (int i in body)
                    if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) back.Add(i);
                if (back.Count > 0) March(a, back, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
                break;
            }
            case ArmyGoal.HuntBounties:
                HuntStep(a, body); // ArmySystem.Bounties.cs
                break;
            case ArmyGoal.TakeSites:
            {
                if (_site is { } site)
                {
                    // Into the site's walls: those near it each to a spot of their own on its floor, the rest march there.
                    var march = new List<int>();
                    int k = 0;
                    foreach (int i in body)
                    {
                        if (_sim.Ruins.InReach(site, i)) continue;
                        if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), site.X, site.Z, StageDistance + HoldRadius))
                        {
                            march.Add(i);
                            continue;
                        }
                        int side = SiteSpread * 2 + 1, spot = k++ % (side * side);
                        int sx = site.X + spot % side - SiteSpread, sz = site.Z + spot / side - SiteSpread;
                        Issue(new AttackMoveCommand(a.Owner, new[] { u.Id[i] }, sx, sz));
                    }
                    if (march.Count > 0) March(a, march, site.X, site.Z, site.X + site.X - a.PosX, site.Z + site.Z - a.PosZ);
                    break;
                }
                // Every site in reach is held: back to the post, as an army holding a place.
                var back = new List<int>();
                foreach (int i in body)
                    if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.StandX, a.StandZ, HoldRadius)) back.Add(i);
                if (back.Count > 0) March(a, back, a.StandX, a.StandZ, a.StandX + a.StandX - a.PosX, a.StandZ + a.StandZ - a.PosZ);
                break;
            }
            case ArmyGoal.Ambush:
            case ArmyGoal.Waylay:
                PursueAmbush(a, body); // sprung: it fights round the trap (ArmySystem.Ambush.cs)
                break;
            case ArmyGoal.RaidCaravans:
            {
                var go = new List<int>();
                foreach (int i in body)
                {
                    int prey = Prey(a, u.X[i].FloorToInt(), u.Z[i].FloorToInt());
                    if (prey != 0) Issue(new AttackCommand(a.Owner, new[] { u.Id[i] }, prey));
                    else if (Far(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.X, a.Z, HoldRadius)) go.Add(i);
                }
                if (go.Count > 0) March(a, go, a.X, a.Z, a.X + a.X - a.PosX, a.Z + a.Z - a.PosZ);
                break;
            }
        }
    }

    /// <summary>
    /// Sends the soldiers to column (x, z) fighting what they meet on the way: in formation, a line across the way
    /// there facing (fx, fz), if the army marches in one and there are two or more of them; else each on its own.
    /// </summary>
    private void March(Army a, List<int> ids, int x, int z, int fx, int fz, bool? spread = null)
    {
        x = Math.Clamp(x, 0, _sim.World.SizeX - 1);
        z = Math.Clamp(z, 0, _sim.World.SizeZ - 1);
        // Far off, round the dangers it knows of on the way (ArmySystem.Route.cs): to the waypoint first, facing on.
        if (Far(a.PosX, a.PosZ, x, z, RouteMin) && Route(a, x, z) is var (rx, rz) && (rx != x || rz != z))
            (x, z, fx, fz) = (rx, rz, x, z);
        // Facing area attacks, it marches spread out (ArmySystem.Tactics.cs).
        if ((spread ?? (a.Tactics & ArmyTactic.Spread) != 0) && ids.Count >= 2)
        {
            MarchSpread(a, ids, x, z, fx, fz);
            return;
        }
        if (!a.Formation || ids.Count < 2)
        {
            Issue(new AttackMoveCommand(a.Owner, Ids(ids), x, z));
            return;
        }
        // A line across the facing, about a column and a half for each soldier in the front rank.
        long dx = fx - x, dz = fz - z;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len == 0) (dx, dz, len) = (0, 1, 1);
        int half = Math.Max(1, ids.Count * 3 / 8);
        int px = (int)(-dz * half / len), pz = (int)(dx * half / len);
        int x1 = Math.Clamp(x + px, 0, _sim.World.SizeX - 1), z1 = Math.Clamp(z + pz, 0, _sim.World.SizeZ - 1);
        int x2 = Math.Clamp(x - px, 0, _sim.World.SizeX - 1), z2 = Math.Clamp(z - pz, 0, _sim.World.SizeZ - 1);
        Issue(new FormationMoveCommand(a.Owner, Ids(ids), x1, z1, x2, z2, Attack: true));
    }

    /// <summary>The column <paramref name="short"/> columns short of (tx, tz) on the way from (fromX, fromZ).</summary>
    private static (int X, int Z) Stage(int fromX, int fromZ, int tx, int tz, int @short)
    {
        long dx = fromX - tx, dz = fromZ - tz;
        long len = IntMath.ISqrt(dx * dx + dz * dz);
        if (len <= @short) return (fromX, fromZ);
        return (tx + (int)(dx * @short / len), tz + (int)(dz * @short / len));
    }

    /// <summary>
    /// The building an army attacking a town goes for: the one it is on, while it stands; else the player's enemy's town
    /// hall nearest the goal's spot within <see cref="TownRadius"/>, or failing one their building nearest it, among those
    /// the player has seen.
    /// </summary>
    private Building? PickTarget(Army a)
    {
        if (a.Target != 0 && _sim.Buildings.Get(a.Target) is { } held && !held.Planned && _sim.Truces.Hostile(a.Owner, held.Owner))
            return held;
        Building? best = null;
        bool bestHall = false;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Planned || b.Owner < 0 || !_sim.Truces.Hostile(a.Owner, b.Owner) || b.ColumnDistance(a.X, a.Z) > TownRadius) continue;
            if (_sim.Vision.At(a.Owner, (b.X + b.MaxX) / 2, (b.Z + b.MaxZ) / 2) == Sight.Unseen) continue;
            bool hall = b.Def.Kind == BuildingKind.TownHall;
            long d = b.CentreDistance2(a.X, a.Z);
            if (bestHall && !hall || bestHall == hall && d >= bestD) continue;
            best = b;
            bestHall = hall;
            bestD = d;
        }
        a.Target = best?.Id ?? 0;
        return best;
    }

    /// <summary>The enemy caravan or cart (id) nearest column (x, z) within <see cref="RaidRadius"/> of the army's spot that the player sees, or 0.</summary>
    private int Prey(Army a, int x, int z)
    {
        var u = U;
        int best = 0;
        long bestD = long.MaxValue;
        for (int t = 0; t < u.Count; t++)
        {
            var def = _sim.Content.Units[u.Def[t]];
            if (!(def.IsTrader || def.IsHauler) || u.Aboard[t] != 0 || !_sim.Truces.Hostile(a.Owner, u.Owner[t])) continue;
            int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
            if (Far(tx, tz, a.X, a.Z, RaidRadius) || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            long d = Dist2(tx, tz, x, z);
            if (d >= bestD) continue;
            best = u.Id[t];
            bestD = d;
        }
        return best;
    }

    /// <summary>The raider (index) the army defending the towns marches at this step, or -1 (set by <see cref="StepArmy"/>).</summary>
    private int _raider = -1;

    /// <summary>An army defending the towns also defends an ally's town within this many columns of its post (see <see cref="AllianceSystem"/>).</summary>
    public const int AllyReach = 120;

    /// <summary>
    /// For an army defending the towns: the player's town under attack and the raider in it to march at, or null if
    /// every town is clear. A town is under attack while an enemy unit the player can see (not a beaten monster, a
    /// neutral city-state's guard or wild game, which everyone leaves alone) is within <see cref="DefendRadius"/>
    /// columns of one of their finished town halls. The army keeps to the town it is defending while that town is
    /// under attack; otherwise it takes the town nearest its main body (ties to the lower id). The raider is the one in
    /// that town nearest the main body (ties to the lower id). With none of the player's own towns attacked, an ally's
    /// within <see cref="AllyReach"/> columns of the army's post counts too.
    /// </summary>
    private (Building Hall, int Raider)? Threat(Army a)
    {
        var u = U;
        Building? hall = null;
        int raider = -1;
        long hallD = long.MaxValue, raiderD = long.MaxValue;
        // Its own towns first; then, with none of those attacked, an ally's town within AllyReach of its post.
        for (int pass = 0; pass < 2 && hall == null; pass++)
        foreach (var b in _sim.Buildings.All)
        {
            if (!b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            if (pass == 0 ? b.Owner != a.Owner : !_sim.Allies.Allied(a.Owner, b.Owner) || b.ColumnDistance(a.X, a.Z) > AllyReach) continue;
            bool kept = b.Id == a.Target;
            long hd = kept ? -1 : b.CentreDistance2(a.PosX, a.PosZ);
            if (hd >= hallD) continue;
            int best = -1;
            long bestD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (!Raider(a.Owner, t)) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (b.ColumnDistance(tx, tz) > DefendRadius || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                long d = Dist2(tx, tz, a.PosX, a.PosZ);
                if (d > bestD || d == bestD && u.Id[t] > u.Id[best]) continue;
                best = t;
                bestD = d;
            }
            if (best < 0) continue;
            (hall, hallD, raider, raiderD) = (b, hd, best, bestD);
        }
        return hall == null ? CovenThreat(a) : (hall, raider); // with every town clear, a coven cursing one (ArmySystem.Coven.cs)
    }

    /// <summary>
    /// For an army guarding the caravans: the player's caravan or cart under attack (unit id) and the attacker to march
    /// at (index), or null if every one in reach is clear. A caravan or cart of theirs (not aboard a ship) within
    /// <see cref="GuardReach"/> columns of the army's post is under attack while an enemy the player can see (as for
    /// <see cref="Raider"/>) is within <see cref="EscortRadius"/> columns of it. The army keeps to the one it is guarding
    /// while that one is under attack, even out of reach; otherwise it takes the one nearest its main body (ties to the
    /// lower id). The attacker is the one nearest that caravan (ties to the lower id).
    /// </summary>
    private (int Caravan, int Raider)? CaravanThreat(Army a)
    {
        var u = U;
        int caravan = -1, raider = -1;
        long caravanD = long.MaxValue;
        for (int c = 0; c < u.Count; c++)
        {
            if (u.Owner[c] != a.Owner || u.Hp[c] <= 0 || u.Aboard[c] != 0) continue;
            var def = _sim.Content.Units[u.Def[c]];
            if (!(def.IsTrader || def.IsHauler)) continue;
            int cx = u.X[c].FloorToInt(), cz = u.Z[c].FloorToInt();
            bool kept = u.Id[c] == a.Target;
            if (!kept && Far(cx, cz, a.X, a.Z, GuardReach)) continue;
            long cd = kept ? -1 : Dist2(cx, cz, a.PosX, a.PosZ);
            if (cd > caravanD || cd == caravanD && u.Id[c] > u.Id[caravan]) continue;
            int best = -1;
            long bestD = long.MaxValue;
            for (int t = 0; t < u.Count; t++)
            {
                if (!Raider(a.Owner, t)) continue;
                int tx = u.X[t].FloorToInt(), tz = u.Z[t].FloorToInt();
                if (Far(tx, tz, cx, cz, EscortRadius) || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
                long d = Dist2(tx, tz, cx, cz);
                if (d > bestD || d == bestD && u.Id[t] > u.Id[best]) continue;
                best = t;
                bestD = d;
            }
            if (best < 0) continue;
            (caravan, caravanD, raider) = (c, cd, best);
        }
        return caravan < 0 ? null : (u.Id[caravan], raider);
    }

    /// <summary>The lair the army clearing the lairs goes after at this step, with what it marches at (set by <see cref="StepArmy"/>).</summary>
    private (Lair Lair, int Beast, Building? Totem)? _hunt;

    /// <summary>
    /// For an army clearing the lairs: the monster lair it goes after, the beast of its pack to march at (index, or -1)
    /// or, for a nest whose totem stands, the totem to knock down instead (the pack comes at the army anyway, and a nest
    /// hatches again until its totem is down); null if every lair in reach is clear.
    /// A lair is in reach while its den is within <see cref="HuntReach"/> columns of the army's post, and not down in a
    /// cavern or the deep caves (<see cref="LairDef.Cavern"/>), bar the guardians of a sealed vault the player knows of (see
    /// <see cref="World.RuinSystem.Knows"/>); it is still to clear while it is not cleared and some of its
    /// pack is left (not beaten), or its totem stands; and the player knows of it while they have seen its den or see
    /// one of its pack now. The army keeps to the lair it is clearing until it is clear, even out of reach; otherwise it
    /// takes the lair whose den is nearest its main body (ties to the lower id). The beast is the one of the pack the
    /// player sees nearest the main body (ties to the lower id).
    /// </summary>
    private (Lair Lair, int Beast, Building? Totem)? LairToClear(Army a)
    {
        var u = U;
        Lair? best = null;
        int beast = -1;
        Building? totem = null;
        long bestD = long.MaxValue;
        foreach (var lair in _sim.Monsters.Lairs)
        {
            bool kept = lair.Id == a.Target;
            if (!kept && Far(lair.X, lair.Z, a.X, a.Z, HuntReach)) continue;
            if (lair.Monster.Lair is not { Cavern: CavernSpot.None } def) continue; // down in a cavern or the deep caves
            // A vault's guardians: only those of a vault the player knows of, which is as good as seeing the den.
            bool vault = def.Vault;
            if (vault && !(_sim.Ruins.VaultGuardedBy(lair.Id) is { } v && _sim.Ruins.Knows(a.Owner, v))) continue;
            var standing = _sim.Monsters.TotemOf(lair);
            bool left = false, seen = false;
            int near = -1;
            long nearD = long.MaxValue;
            foreach (int id in lair.Pack)
            {
                int i = u.IndexOf(id);
                if (i < 0 || u.Hp[i] <= 0 || u.Subdued[i] || u.Aboard[i] != 0) continue;
                left = true;
                if (!_sim.Vision.SeesUnit(a.Owner, i)) continue;
                seen = true;
                long d = Dist2(u.X[i].FloorToInt(), u.Z[i].FloorToInt(), a.PosX, a.PosZ);
                if (d > nearD || d == nearD && id > u.Id[near]) continue;
                near = i;
                nearD = d;
            }
            if (!(left && !lair.Cleared) && standing == null && !DarkHaunt(lair)) continue; // a haunted ruin's dead rise again while a wardfire is dark (ArmySystem.Haunts.cs)
            // A witch coven brewing a curse on the player is known (they were told where it is) and goes first, to break the
            // ritual (MonsterSystem.Covens.cs).
            bool brewing = _sim.Monsters.BrewsAgainst(lair, a.Owner);
            if (!kept && !seen && !vault && !brewing && _sim.Vision.At(a.Owner, lair.X, lair.Z) == Sight.Unseen) continue;
            if (!kept && def.Rampage != null && lair.Monster.Dragon != null && !CanBringDown(a, lair)) continue; // knows when not to try
            // A nemesis is weighed with its scars as a bounty's monster is (ArmySystem.Bounties.cs): an army does not feed its
            // soldiers one batch after another to a beast it cannot beat.
            if (NemesisOf(lair) is var nem && nem >= 0 && !CanBeat(a, nem, kept ? KeepOdds : BountyOdds)) continue;
            long ld = brewing ? -2 : kept ? -1 : Dist2(lair.X, lair.Z, a.PosX, a.PosZ);
            if (best != null && (ld > bestD || ld == bestD && lair.Id > best.Id)) continue;
            (best, bestD, beast, totem) = standing != null ? (lair, ld, -1, standing) : (lair, ld, near, null);
        }
        return best == null ? null : (best, beast, totem);
    }

    /// <summary>The nemesis of the lair's pack (an index; the strongest if more than one), or -1.</summary>
    private int NemesisOf(Lair lair)
    {
        if (!_sim.Nemeses.Any) return -1;
        var u = U;
        int best = -1;
        foreach (int id in lair.Pack)
        {
            int i = u.IndexOf(id);
            if (i < 0 || u.Hp[i] <= 0 || _sim.Nemeses.Of(id) is not { } n) continue;
            if (best < 0 || n.Rank > _sim.Nemeses.Of(u.Id[best])!.Rank) best = i;
        }
        return best;
    }

    /// <summary>The fewest ranged soldiers and engines an army clearing the lairs takes on a dragon with.</summary>
    public const int DragonShooters = 16;

    /// <summary>
    /// True if the army could bring a dragon down and kill it: at least <see cref="DragonShooters"/> of its soldiers not off
    /// healing shoot (ranged soldiers and siege engines), and their hit points together times their damage a second
    /// together is more than the dragon's weight (see <see cref="Power"/>). Up in the air only shots reach it, so an army of blades alone leaves it be however big it is.
    /// </summary>
    public bool CanBringDown(Army a, Lair lair)
    {
        var u = U;
        int shooters = 0;
        long hp = 0, dps = 0, theirs = 0;
        foreach (var m in a.Roll)
        {
            if (m.Healing || u.IndexOf(m.Id) is not (var i and >= 0)) continue;
            var def = _sim.Content.Units[u.Def[i]];
            if (!def.IsRanged && def.Role != UnitRole.Siege) continue;
            shooters++;
            hp += u.Hp[i];
            dps += (long)def.Damage * Simulation.TicksPerSecond / System.Math.Max(1, def.AttackTicks);
        }
        foreach (int id in lair.Pack)
            if (u.IndexOf(id) is var j and >= 0) theirs += Power(j);
        // Many shooting at once: their hit points together times their damage a second together (a crowd outlasts it).
        return shooters >= DragonShooters && hp * dps > theirs;
    }

    /// <summary>The ancient site the army taking the sites goes after at this step (set by <see cref="StepArmy"/>).</summary>
    private AncientRuin? _site;

    /// <summary>
    /// For an army taking the ancient sites: the site it goes after, or null if every site in reach is held (or dominion
    /// is not played). A site is in reach while its middle is within <see cref="SiteReach"/> columns of the army's post;
    /// it is still to take while the player does not hold it; and the player knows of it once they have seen its middle.
    /// The army keeps to the site it is taking until it is theirs, even out of reach; otherwise it takes the site nearest
    /// its main body (ties to the lower index).
    /// </summary>
    private AncientRuin? SiteToTake(Army a)
    {
        if (!_sim.Sites.Active) return null;
        AncientRuin? best = null;
        long bestD = long.MaxValue;
        foreach (var site in _sim.Ruins.Sites)
        {
            if (site.Holder == a.Owner) continue;
            bool kept = site.Index + 1 == a.Target;
            if (!kept && Far(site.X, site.Z, a.X, a.Z, SiteReach)) continue;
            if (!kept && _sim.Vision.At(a.Owner, site.X, site.Z) == Sight.Unseen) continue;
            long d = kept ? -1 : Dist2(site.X, site.Z, a.PosX, a.PosZ);
            if (d >= bestD) continue;
            best = site;
            bestD = d;
        }
        return best;
    }

    /// <summary>True if unit t is an enemy of the player's worth defending a town (or a caravan) against.</summary>
    private bool Raider(int player, int t)
    {
        var u = U;
        if (u.Hp[t] <= 0 || u.Aboard[t] != 0 || u.Subdued[t] || !_sim.Truces.Hostile(player, u.Owner[t])) return false;
        if (u.Town[t] != 0 && u.Owner[t] == Simulation.WildPlayer) return false; // a neutral city-state's guard
        return !_sim.Content.Units[u.Def[t]].IsGame;
    }

    // --- Calls -------------------------------------------------------------------------------------

    /// <summary>Charge now: every fit soldier attack-moves at the enemy nearest the main body, or at the goal, drums beating.</summary>
    private void Charge(Army a, List<int> fit)
    {
        var u = U;
        MarkBody(a, fit);
        int best = -1;
        long bestD = (long)ChargeRadius * ChargeRadius + 1;
        for (int t = 0; t < u.Count; t++)
        {
            if (!_sim.Truces.Hostile(a.Owner, u.Owner[t]) || u.Hp[t] <= 0 || u.Aboard[t] != 0) continue;
            long d = Dist2(u.X[t].FloorToInt(), u.Z[t].FloorToInt(), a.PosX, a.PosZ);
            if (d >= bestD || !_sim.Vision.SeesUnit(a.Owner, t)) continue;
            best = t;
            bestD = d;
        }
        var ids = Ids(fit);
        Issue(new ChargeCommand(a.Owner, ids));
        if (best >= 0)
        {
            Issue(new AttackMoveCommand(a.Owner, ids, u.X[best].FloorToInt(), u.Z[best].FloorToInt()));
            return;
        }
        if (a.Goal == ArmyGoal.AttackTown && PickTarget(a) is { } target)
        {
            Issue(new AttackBuildingCommand(a.Owner, ids, target.Id));
            return;
        }
        if (a.Goal != ArmyGoal.None) Issue(new AttackMoveCommand(a.Owner, ids, a.X, a.Z));
    }

    /// <summary>Sends the fit soldiers home to the town hall nearest the main body, without fighting, unless there or on their way already.</summary>
    private void GoHome(Army a, List<int> fit)
    {
        var home = Home(a.Owner, a.PosX, a.PosZ);
        if (home == null || !_sim.Economy.AccessSpot(home, out int x, out int z, out int y)) return;
        var go = new List<int>();
        foreach (int i in fit)
            if (!Homeward(i, home)) go.Add(i);
        if (go.Count > 0) Issue(new MoveCommand(a.Owner, Ids(go), x, z, y));
    }

    /// <summary>Sends a hurt soldier home to the town hall nearest it to heal.</summary>
    private void SendHome(int owner, int i)
    {
        var home = Home(owner, U.X[i].FloorToInt(), U.Z[i].FloorToInt());
        if (home == null || Homeward(i, home) || !_sim.Economy.AccessSpot(home, out int x, out int z, out int y)) return;
        Issue(new MoveCommand(owner, new[] { U.Id[i] }, x, z, y));
    }

    /// <summary>True if the soldier is at the hall, or walking there without fighting.</summary>
    private bool Homeward(int i, Building home)
    {
        var u = U;
        if (home.ColumnDistance(u.X[i].FloorToInt(), u.Z[i].FloorToInt()) <= CombatSystem.HomeRadius) return true;
        return u.Order[i] == UnitOrder.Move && !u.FightsOnTheWay(i) && home.ColumnDistance(u.OrderX[i], u.OrderZ[i]) <= CombatSystem.HomeRadius;
    }

    /// <summary>The player's finished town hall nearest column (x, z) (ties to the lower id), or null.</summary>
    private Building? Home(int player, int x, int z)
    {
        Building? best = null;
        long bestD = long.MaxValue;
        foreach (var b in _sim.Buildings.All)
        {
            if (b.Owner != player || !b.Active || b.Def.Kind != BuildingKind.TownHall) continue;
            long d = b.CentreDistance2(x, z);
            if (d >= bestD) continue;
            best = b;
            bestD = d;
        }
        return best;
    }

    // --- Helpers -----------------------------------------------------------------------------------

    private void Issue(Command c) => _sim.Issue(c);

    private int[] Ids(List<int> indexes)
    {
        var ids = new int[indexes.Count];
        for (int k = 0; k < ids.Length; k++) ids[k] = U.Id[indexes[k]];
        return ids;
    }

    private static long Dist2(int x0, int z0, int x1, int z1)
    {
        long dx = x1 - x0, dz = z1 - z0;
        return dx * dx + dz * dz;
    }

    private static bool Far(int x0, int z0, int x1, int z1, int r) => Dist2(x0, z0, x1, z1) > (long)r * r;

    public ulong ComputeHash()
    {
        ulong h = 0xCBF29CE484222325UL;
        void Mix(long v) { h = (h ^ (ulong)v) * 0x100000001B3UL; }
        Mix(_nextId);
        Mix(_armies.Count);
        Mix(SackSent);
        foreach (var (p, l) in _lessons) // what the sides have learned (ArmySystem.Lessons.cs)
            foreach (var t in l.Traps) { Mix(p); Mix(t.Rival); Mix(t.X); Mix(t.Z); Mix(t.Times); Mix(t.Last); }
        MixTrails(Mix); // ArmySystem.Waylay.cs
        foreach (var a in _armies)
        {
            Mix(a.Id); Mix(a.Owner); Mix((int)a.Goal); Mix(a.X); Mix(a.Z); Mix(a.X2); Mix(a.Z2); Mix(a.StandX); Mix(a.StandZ);
            Mix(a.Formation ? 1 : 0); Mix((int)a.Stance); Mix(a.FallBack); Mix((int)a.State);
            Mix(a.PosX); Mix(a.PosZ); Mix(a.Target); Mix(a.Peak); Mix(a.Fresh ? 1 : 0); Mix(a.RegroupUntil); Mix(a.Regroups); Mix(a.FellTick); Mix(a.FellOurs); Mix(a.ThreatSeen); Mix(a.Committed ? 1 : 0);
            Mix(a.ReadsBattle ? 1 : 0); Mix(a.RallyX); Mix(a.RallyZ); Mix((int)a.Rally); Mix(a.Threat); Mix(a.FledX); Mix(a.FledZ);
            Mix(a.StockOurs); Mix(a.StockTheirs); Mix(a.StockTick);
            Mix(a.Siege ? 1 : 0); Mix((int)a.Step); Mix(a.Breach); Mix(a.Tower); Mix(a.LadderX); Mix(a.LadderZ); Mix(a.LadderAt); Mix(a.LaddersRaised); Mix(a.PourUntil);
            Mix((int)a.Approach); Mix((int)a.Using); Mix((int)a.Why); Mix((int)a.Dropped); Mix((int)a.DroppedWhy); Mix(a.Changes); Mix(a.Tried);
            Mix(a.BreachSince); Mix(a.BreachReached); Mix(a.UnreachedIds.Count); foreach (int b in a.UnreachedIds) Mix(b); Mix(a.WayTick); Mix(a.WayWeight); Mix(a.WayBreach); Mix(a.WayBreachHp); Mix((int)a.Dig); Mix(a.Digger); Mix(a.DigAt); Mix(a.TunnelsDug);
            if (a.Mine != 0 || a.MinesDug != 0) { Mix(a.Mine); Mix(a.MineAt); Mix(a.MinesDug); }
            if (a.Crossing is { } cr) { Mix(cr.Mouth.X); Mix(cr.Mouth.Z); Mix(cr.Exit.X); Mix(cr.Exit.Z); Mix(cr.Deep); }
            Mix(a.Learns ? 1 : 0); Mix(a.Facing); Mix((int)a.LessonFoe); Mix((int)a.Learned); Mix(a.ToldLesson);
            Mix(a.Adapts ? 1 : 0); Mix((int)a.Tactics); Mix((int)a.DigKind); Mix(a.BigFoe); Mix(a.BraceX); Mix(a.BraceZ); Mix(a.WallsUp ? 1 : 0);
            Mix(a.Perched); Mix(a.BaitX); Mix(a.BaitZ); Mix((int)a.BaitWhy); Mix(a.BaitSprung ? 1 : 0); Mix(a.Baits); Mix(a.BaitUntil); Mix(a.BaitNext);
            Mix(a.Host); Mix((int)a.Joint); Mix(a.SideX); Mix(a.SideZ); Mix(a.HelpFor);
            Mix((int)a.Plan); Mix(a.Acting); Mix(a.FaceX); Mix(a.FaceZ); Mix(a.Rules.Count);
            foreach (var r in a.Rules) Mix((int)r.When << 8 | (int)r.Do);
            Mix(a.Roll.Count);
            foreach (var m in a.Roll) { Mix(m.Id << 3 | (m.InBody ? 1 : 0) | (m.Healing ? 2 : 0) | (m.Field ? 4 : 0)); Mix(m.RestUntil); Mix((int)m.Rest); Mix(m.NextSwap); }
            Mix(a.Rotates ? 1 : 0); Mix(a.Swaps);
            MixReserve(a, Mix);
            Mix((int)a.Ambush); Mix(a.HideX); Mix(a.HideZ); Mix(a.AmbushTick); Mix(a.AmbushHp); Mix(a.Spotter); Mix(a.LetPass);
            Mix(a.Springs); Mix(a.Surprises); Mix(a.Slips); Mix(a.Hides.Count); Mix(a.Lying.Count); Mix(a.Hidden.Count);
            foreach (int c in a.Hides) Mix(c);
            MixWaylay(a, Mix);
            foreach (int id in a.Hidden) Mix(id);
            Mix(a.Keep ? 1 : 0); Mix(a.Counters ? 1 : 0); Mix(a.CounterDef); Mix((int)a.CounterFoe);
            Mix(a.Kinds.Count);
            foreach (var k in a.Kinds) Mix((long)k.Def << 32 | (uint)k.Count);
        }
        MixHosts(Mix);
        MixSightings(Mix);
        MixGenerals(Mix);
        MixRoutes(Mix);
        MixTolls(Mix);
        MixRescues(Mix);
        MixReliefs(Mix);
        return h;
    }
}
