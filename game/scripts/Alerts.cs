using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The alerts column at the top left, under the top bar: an Idle workers button with how many of your
/// workers have nothing to do (each click selects the next one; the . key does the same), the Army button
/// (F2) and, once you have any, the Town guard button (Shift+F2, issue #318) and the Scouts button (Ctrl+F2, issue #345), and below them
/// your latest alerts, newest first, from the simulation's event log (see <see cref="EventLog"/>): your
/// units or buildings under attack, a building finished, research done, a tech recommended (issue #329), a
/// unit trained, a town hall lost, and an enemy town hall destroyed or taken. Clicking an alert moves the
/// camera there, or for a recommended tech opens the tech tree with it picked out; a cleared lair's also opens a
/// pop-up with what your units found there and what it gave you (see <see cref="LairClearedPopup"/>). Right-clicking an
/// alert dismisses it (issue #310). An alert goes after
/// <see cref="ShowSeconds"/> seconds on screen, not counting time paused (so it does not flash by at 4x
/// speed), or <see cref="MinorSeconds"/> for routine news (see <see cref="IsMinor"/>), which also goes first when the column is
/// full; the same alert again while it shows is counted on it instead of added, and buildings under attack near each
/// other share one alert. Units trained, buildings finished and promotions each roll up into one line (see <see cref="RollsUp"/>),
/// urgent alerts (see <see cref="IsUrgent"/>) outlast the rest when the column is full, and a long alert wraps.
/// </summary>
public partial class Alerts : VBoxContainer
{
    /// <summary>Seconds an alert stays on screen while the game runs.</summary>
    public const double ShowSeconds = 20;
    /// <summary>Alerts shown at once; older ones drop off.</summary>
    public const int MaxShown = 5;
    /// <summary>Seconds routine news (see <see cref="IsMinor"/>) stays on screen while the game runs.</summary>
    public const double MinorSeconds = 12;
    /// <summary>Alerts longer than this many characters wrap, at <see cref="WrapWidth"/> pixels wide.</summary>
    private const int WrapChars = 64;
    private const float WrapWidth = 520;
    /// <summary>Columns apart within which two of your buildings under attack are counted as one fight, on one alert.</summary>
    private const int SameFightColumns = 40;

    private static readonly Color AttackColour = new(0.62f, 0.16f, 0.14f);
    private static readonly Color GoodColour = new(0.18f, 0.45f, 0.24f);
    private static readonly Color ResearchColour = new(0.22f, 0.36f, 0.62f);
    /// <summary>The omens of the waking (see <see cref="Rts.Sim.World.OmenSystem"/>): the dark power's violet.</summary>
    private static readonly Color OmenColour = new(0.42f, 0.22f, 0.58f);
    private static readonly Color WorldEventColour = new(0.62f, 0.44f, 0.12f);
    private static readonly Color BountyColour = new(0.70f, 0.52f, 0.08f);
    // Scout reports (what your units came upon): a sandy gold, apart from the good news and the attacks.
    private static readonly Color ScoutColour = new(0.55f, 0.42f, 0.14f);
    /// <summary>A rival leader speaking (see <see cref="Rts.Sim.LeaderSystem"/>).</summary>
    private static readonly Color LeaderColour = new(0.36f, 0.30f, 0.44f);

    private sealed class Alert
    {
        public required GameEvent Event;
        public required string Text;
        public required Color Colour;
        /// <summary>Routine news (see <see cref="IsMinor"/>): shows for less time and goes first when the column is full.</summary>
        public bool Minor;
        /// <summary>More to read on hovering it (what was written in a ruin), or null.</summary>
        public string? More;
        public int Count = 1;
        public long LastTick;
        public double Age;
        /// <summary>For routine news rolled up into one line (see <see cref="RollsUp"/>): what it tells of, by name, newest first.</summary>
        public List<(string Name, int Count)>? Tally;
        /// <summary>For rolled-up scout reports: each place found, newest first, so a click can look at each in turn.</summary>
        public List<GameEvent>? Found;
        /// <summary>Which of <see cref="Found"/> the next click looks at.</summary>
        public int Cursor;
    }

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private Button _idleButton = null!;
    private Button _idleBuildingsButton = null!;
    private Button _armyButton = null!;
    private Button _townGuardButton = null!;
    private Button _scoutsButton = null!;
    private Button _battleButton = null!;
    private int _battlesSeen;
    private double _battleFresh; // seconds left that the newest battle's report is news
    private readonly List<Alert> _alerts = new(); // newest first
    private readonly List<Button> _buttons = new();
    private long _lastSeq;
    private int _scoutReports; // scout reports taken in this match (for scripted tests)
    private bool _dirty = true;

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
        // Whatever happened before the HUD came up (a replay jumped forward) is not news.
        _lastSeq = sim.Events.NextSeq - 1;

        _idleButton = Hud.MakeButton("");
        _idleButton.Name = "idle_button";
        _idleButton.ToggleMode = false;
        _idleButton.AddThemeFontSizeOverride("font_size", 14);
        _idleButton.Alignment = HorizontalAlignment.Left;
        _idleButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // as wide as its own text, not the widest alert
        _idleButton.TooltipText = "Your workers with nothing to do: click (or press .) to select the next one and look at it";
        _idleButton.Pressed += () => _control.SelectNextIdleWorker();
        AddChild(_idleButton);

        _idleBuildingsButton = Hud.MakeButton("");
        _idleBuildingsButton.Name = "idle_buildings_button";
        _idleBuildingsButton.ToggleMode = false;
        _idleBuildingsButton.AddThemeFontSizeOverride("font_size", 14);
        _idleBuildingsButton.Alignment = HorizontalAlignment.Left;
        _idleBuildingsButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // as wide as its own text, not the widest alert
        _idleBuildingsButton.Pressed += () => _control.SelectNextIdleBuilding();
        AddChild(_idleBuildingsButton);

        _armyButton = Hud.MakeButton("");
        _armyButton.Name = "army_button";
        _armyButton.ToggleMode = false;
        _armyButton.AddThemeFontSizeOverride("font_size", 14);
        _armyButton.Alignment = HorizontalAlignment.Left;
        _armyButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // as wide as its own text, not the widest alert
        _armyButton.TooltipText = "Your combat units: click (or press F2) to select them all, leaving workers and the town guard out";
        _armyButton.Pressed += () => _control.SelectArmy();
        AddChild(_armyButton);

        _townGuardButton = Hud.MakeButton("");
        _townGuardButton.Name = "town_guard_button";
        _townGuardButton.ToggleMode = false;
        _townGuardButton.AddThemeFontSizeOverride("font_size", 14);
        _townGuardButton.Alignment = HorizontalAlignment.Left;
        _townGuardButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // as wide as its own text, not the widest alert
        _townGuardButton.TooltipText = "Your soldiers set to defend a town (guarding a town hall): click (or press Shift+F2) to select them all";
        _townGuardButton.Pressed += () => _control.SelectTownGuard();
        AddChild(_townGuardButton);

        _scoutsButton = Hud.MakeButton("");
        _scoutsButton.Name = "scouts_button";
        _scoutsButton.ToggleMode = false;
        _scoutsButton.AddThemeFontSizeOverride("font_size", 14);
        _scoutsButton.Alignment = HorizontalAlignment.Left;
        _scoutsButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // as wide as its own text, not the widest alert
        _scoutsButton.TooltipText = "Your scouts (exploring or patrolling an area): click (or press Ctrl+F2) to select them all";
        _scoutsButton.Pressed += () => _control.SelectScouts();
        AddChild(_scoutsButton);

        _battleButton = Hud.MakeButton("");
        _battleButton.Name = "battle_button";
        _battleButton.ToggleMode = false;
        _battleButton.Visible = false;
        _battleButton.AddThemeFontSizeOverride("font_size", 14);
        _battleButton.Alignment = HorizontalAlignment.Left;
        _battleButton.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _battleButton.Pressed += BattleClicked;
        AddChild(_battleButton);
        _battlesSeen = sim.Battles.Of(PlayerControl.LocalPlayer).Count; // reports from before the HUD came up are not news

        for (int k = 0; k < MaxShown; k++)
        {
            var b = Hud.MakeButton("");
            b.Name = $"alert_{k}";
            b.ToggleMode = false;
            b.Visible = false;
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Alignment = HorizontalAlignment.Left;
            b.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; // each alert as wide as its own text, so a long one covers no more than it must
            b.TooltipText = "Click to look there; right-click to dismiss";
            int index = k;
            b.Pressed += () => Clicked(index);
            // Right-click dismisses it (the button only presses on the left button, so this does not look there too).
            b.GuiInput += ev =>
            {
                if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
                Dismiss(index);
                b.AcceptEvent();
            };
            AddChild(b);
            _buttons.Add(b);
        }
    }

    /// <summary>The pop-up a cleared lair's alert opens (see <see cref="LairClearedPopup"/>); set by the HUD.</summary>
    public LairClearedPopup? LairPopup { get; set; }
    /// <summary>The bounty board (for <c>print</c> only).</summary>
    public BountyBoard? Bounties { get; set; }

    /// <summary>The battle report panel the Battles button opens.</summary>
    public BattleReportPanel? BattlePanel { get; set; }

    /// <summary>The Battles button: the newest report while it is news, else the list of past battles.</summary>
    private void BattleClicked()
    {
        var reports = _sim.Battles.Of(PlayerControl.LocalPlayer);
        if (BattlePanel == null || reports.Count == 0) return;
        if (_battleFresh > 0)
        {
            _battleFresh = 0;
            BattlePanel.Toggle(reports[^1]);
        }
        else BattlePanel.ToggleList();
    }

    /// <summary>
    /// The Battles button (shown once you have a battle report): after a battle, while it is news and battle alerts are on,
    /// how it went in the colour of the outcome, opening its report; otherwise how many reports there are, opening the list.
    /// </summary>
    private void RefreshBattles(double delta, bool paused)
    {
        var reports = _sim.Battles.Of(PlayerControl.LocalPlayer);
        int count = reports.Count > 0 ? reports[^1].Number : 0;
        if (count > _battlesSeen)
        {
            _battlesSeen = count;
            if (GameSettings.BattleAlerts) _battleFresh = ShowSeconds;
        }
        else if (!paused && _battleFresh > 0) _battleFresh = Math.Max(0, _battleFresh - delta);
        if (!GameSettings.BattleAlerts) _battleFresh = 0;
        _battleButton.Visible = reports.Count > 0;
        if (reports.Count == 0) return;
        var r = reports[^1];
        if (_battleFresh > 0)
        {
            string how = r.Outcome switch { BattleOutcome.Won => "Battle won", BattleOutcome.Lost => "Battle lost", _ => "Battle drawn" };
            _battleButton.Text = $"{how}: you lost {r.LostCount}, they lost {r.KilledCount}. Click for the report";
            Hud.Frame(_battleButton, r.Outcome == BattleOutcome.Won ? GoodColour : r.Outcome == BattleOutcome.Lost ? AttackColour : ScoutColour);
            _battleButton.TooltipText = "Who won, the losses, who stood out, what your armies decided and what to try next";
        }
        else
        {
            _battleButton.Text = $"Battles: {reports.Count}";
            Hud.Frame(_battleButton, Hud.PlainColour);
            _battleButton.TooltipText = "Your battle reports this match: click to see them";
        }
    }

    private void Clicked(int index)
    {
        if (index >= _alerts.Count) return;
        var alert = _alerts[index];
        var e = alert.Event;
        // Rolled-up scout reports: each click looks at the next place found, newest first, round again after the oldest.
        if (alert.Found is { Count: > 1 } found)
        {
            e = found[alert.Cursor % found.Count];
            alert.Cursor = (alert.Cursor + 1) % found.Count;
        }
        if (e.Kind == GameEventKind.ResearchRecommended)
        {
            _control.OpenTechTreeOn(_sim.Content.Techs[e.Def]);
            return;
        }
        if (e.Kind == GameEventKind.LairCleared) LairPopup?.Toggle(e);
        // A great work stands in the deep caves: the height slice cuts the land over it away.
        if (e.Kind is GameEventKind.GreatWorkBegun or GameEventKind.GreatWorkFinished or GameEventKind.GreatWorkLost or GameEventKind.VaultFound) _control.FocusAt(e.X, e.Y, e.Z);
        else if (e.X >= 0 && e.Z >= 0) _control.LookAt(e.X, e.Y, e.Z);
    }

    /// <summary>Takes the alert at <paramref name="index"/> off the screen (a right-click on it), and closes its
    /// pop-up if it shows; the rest move up.</summary>
    public void Dismiss(int index)
    {
        if (index < 0 || index >= _alerts.Count) return;
        LairPopup?.CloseIf(_alerts[index].Event);
        _alerts.RemoveAt(index);
        _dirty = true;
    }

    /// <summary>Takes in new events, drops old alerts and updates the buttons. Call every frame.</summary>
    public void Refresh(double delta, bool paused)
    {
        int idle = _sim.Economy.IdleWorkers(PlayerControl.LocalPlayer).Count;
        _idleButton.Text = $"Idle workers: {idle}  [{KeyBindings.Text("idle_worker")}]";
        _idleButton.Disabled = idle == 0;
        int idleBuildings = _sim.Economy.IdleBuildings(PlayerControl.LocalPlayer).Count;
        string nextBuilding = KeyBindings.Text("idle_building");
        _idleBuildingsButton.Text = $"Idle buildings: {idleBuildings}  [{nextBuilding}]";
        _idleBuildingsButton.TooltipText = "Your town halls, barracks and docks training nothing (not those on repeat or run by a governor): "
            + $"click (or press {nextBuilding}) to select the next one and look at it";
        _idleBuildingsButton.Visible = idleBuildings > 0; // only while there is one, so the column stays short
        int army = _sim.Combat.ArmyUnits(PlayerControl.LocalPlayer).Count;
        _armyButton.Text = $"Army: {army}  [{KeyBindings.Text("select_army")}]";
        _armyButton.Disabled = army == 0;
        int guard = _sim.Combat.TownDefenders(PlayerControl.LocalPlayer).Count;
        _townGuardButton.Text = $"Town guard: {guard}  [{KeyBindings.Text("select_guard")}]";
        _townGuardButton.Visible = guard > 0; // only once you have handed soldiers to a town, so the column stays short
        int scouts = _sim.Combat.Scouts(PlayerControl.LocalPlayer).Count;
        _scoutsButton.Text = $"Scouts: {scouts}  [{KeyBindings.Text("select_scouts")}]";
        _scoutsButton.Visible = scouts > 0; // only once you have sent soldiers scouting
        RefreshBattles(delta, paused);

        foreach (var e in _sim.Events.After(_lastSeq, PlayerControl.LocalPlayer)) Add(e);
        _lastSeq = _sim.Events.NextSeq - 1;
        int before = _alerts.Count;
        if (!paused)
            foreach (var a in _alerts) a.Age += delta;
        _alerts.RemoveAll(a => a.Age > (a.Minor ? MinorSeconds : ShowSeconds));
        if (_alerts.Count != before) _dirty = true;
        if (!_dirty) return;
        _dirty = false;
        for (int k = 0; k < _buttons.Count; k++)
        {
            var b = _buttons[k];
            b.Visible = k < _alerts.Count;
            if (!b.Visible) continue;
            var a = _alerts[k];
            b.Text = a.Count > 1 && a.Tally is not { Count: > 1 } ? $"{a.Text}  x{a.Count}" : a.Text;
            // A long alert wraps onto a second line at WrapWidth rather than reaching across the middle of the screen.
            bool wrap = b.Text.Length > WrapChars;
            b.AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
            b.CustomMinimumSize = new Vector2(wrap ? WrapWidth : 0, 0);
            Hud.Frame(b, a.Colour);
            b.TooltipText = a.Found is { Count: > 1 } ? ScoutTooltip(a) : (a.Event.Kind == GameEventKind.LairCleared ? "Click to look there and read what your units found"
                : a.Event.Kind == GameEventKind.ResearchRecommended ? "Click to open the tech tree on it"
                : a.More != null ? $"{a.More}\nClick to look there" : "Click to look there") + "; right-click to dismiss";
            b.Disabled = a.Event.X < 0 && a.Event.Kind != GameEventKind.ResearchRecommended;
        }
    }

    private void Add(GameEvent e)
    {
        var (text, colour) = Describe(e);
        if (text == null) return;
        _dirty = true;
        if (e.Kind == GameEventKind.Sighted) _scoutReports++;
        // Routine news of one kind (units trained, buildings finished, promotions) shares one line, whatever it tells of: a
        // town run by a governor turns out dozens a minute, and a line for each pushed everything else off the column.
        string? name = RollsUp(e) ? RollName(e) : null;
        if (name != null && _alerts.Find(a => a.Event.Kind == e.Kind && a.Tally != null) is { } roll)
        {
            var tally = roll.Tally!;
            int at = tally.FindIndex(t => t.Name == name);
            int n = at >= 0 ? tally[at].Count + 1 : 1;
            if (at >= 0) tally.RemoveAt(at);
            tally.Insert(0, (name, n));
            roll.Text = tally.Count == 1 ? text : RollText(e.Kind, tally);
            roll.Count++;
            roll.LastTick = e.Tick;
            roll.Age = 0;
            roll.Event = e;
            if (roll.Found != null)
            {
                roll.Found.Insert(0, e);
                if (roll.Found.Count > MaxFound) roll.Found.RemoveAt(roll.Found.Count - 1);
                roll.Cursor = 0;
            }
            _alerts.Remove(roll);
            _alerts.Insert(0, roll);
            return;
        }
        foreach (var a in _alerts)
        {
            // The same alert again while it still shows is counted on it, not added: one fight's "under attack" stays one
            // line however long it goes on. Buildings hit near each other are one fight too, whatever buildings they are.
            bool same = a.Text == text;
            if (!same && e.Kind == GameEventKind.BuildingAttacked && a.Event.Kind == GameEventKind.BuildingAttacked && e.X >= 0 && a.Event.X >= 0
                && Math.Abs(e.X - a.Event.X) <= SameFightColumns && Math.Abs(e.Z - a.Event.Z) <= SameFightColumns)
            {
                a.Text = "Your buildings are under attack";
                same = true;
            }
            if (!same) continue;
            a.Count++;
            a.LastTick = e.Tick;
            a.Age = 0;
            a.Event = e;
            _alerts.Remove(a);
            _alerts.Insert(0, a);
            return;
        }
        _alerts.Insert(0, new Alert { Event = e, Text = text, Colour = colour, LastTick = e.Tick, More = MoreOf(e), Minor = IsMinor(e),
            Tally = name != null ? new List<(string, int)> { (name, 1) } : null,
            Found = name != null && e.Kind == GameEventKind.Sighted ? new List<GameEvent> { e } : null });
        // Over the limit, routine news (a house finished, a unit trained, a rival's taunt) goes first, oldest first, so
        // it never pushes an attack or a warning off the column (news that comes to a column full of those is left out);
        // then the oldest of the rest that is not urgent (see IsUrgent), so a storm warning or a call for help stays up
        // through a busy minute; only then the oldest of all.
        while (_alerts.Count > MaxShown)
        {
            int drop = _alerts.FindLastIndex(a => a.Minor);
            if (drop < 0) drop = _alerts.FindLastIndex(a => !IsUrgent(a.Event.Kind));
            _alerts.RemoveAt(drop >= 0 ? drop : _alerts.Count - 1);
        }
    }

    /// <summary>
    /// Routine news whose alerts of one kind share one line, counted by what they tell of (see <see cref="RollText"/>): units
    /// trained, buildings finished, promotions, and scout reports of lairs, city-states and town sites (issue #687; an enemy
    /// town found keeps a line of its own).
    /// </summary>
    public static bool RollsUp(GameEvent e) => e.Kind is GameEventKind.UnitTrained or GameEventKind.BuildingFinished or GameEventKind.UnitPromoted
        || e.Kind == GameEventKind.Sighted && (Sighting)e.Detail != Sighting.EnemyTown;

    /// <summary>Places a rolled-up scout report keeps for clicking through and its tooltip.</summary>
    private const int MaxFound = 12;

    /// <summary>What a rolled-up alert tells of: the unit trained or promoted, the building finished, or the place your
    /// scouts found ("harpy lair"); null if unknown.</summary>
    private string? RollName(GameEvent e)
    {
        var content = _sim.Content;
        if (e.Kind == GameEventKind.Sighted) return ScoutFind(e);
        return e.Kind == GameEventKind.BuildingFinished
            ? e.Def >= 0 && e.Def < content.Buildings.Count ? content.Buildings[e.Def].Name : null
            : e.Def >= 0 && e.Def < content.Units.Count ? content.Units[e.Def].Name : null;
    }

    /// <summary>A rolled-up line: "Trained: Spearman x3, Archer, Worker x2", the newest first, the rest counted.</summary>
    private static string RollText(GameEventKind kind, List<(string Name, int Count)> tally)
    {
        const int named = 3;
        var parts = new List<string>();
        for (int k = 0; k < tally.Count && k < named; k++)
            parts.Add(tally[k].Count > 1 ? $"{tally[k].Name} x{tally[k].Count}" : tally[k].Name);
        string more = tally.Count > named ? $" and {tally.Count - named} more" : "";
        string what = kind switch
        {
            GameEventKind.UnitTrained => "Trained", GameEventKind.BuildingFinished => "Finished", GameEventKind.Sighted => "Scouts found", _ => "Promoted",
        };
        return $"{what}: {string.Join(", ", parts)}{more}";
    }

    /// <summary>
    /// What must not slip off the column unseen while it is busy: attacks on you, warnings of what is coming (weather, world
    /// events, rivals' powers, omens, waves, a dragon or a colossus), your town halls lost, and offers and calls that want an answer.
    /// </summary>
    public static bool IsUrgent(GameEventKind kind) => kind is GameEventKind.UnitsAttacked or GameEventKind.BuildingAttacked
        or GameEventKind.TownHallDestroyed or GameEventKind.TownHallCaptured or GameEventKind.WeatherComing or GameEventKind.WorldEventComing
        or GameEventKind.PowerComing or GameEventKind.GrandSpellComing or GameEventKind.OmenCame or GameEventKind.WaveComing or GameEventKind.AwakeningNear
        or GameEventKind.AwakeningStage or GameEventKind.ColossusComes or GameEventKind.DragonStirs or GameEventKind.BossRampage
        or GameEventKind.CurseBrewing or GameEventKind.BasiliskStare or GameEventKind.TurnedToStone or GameEventKind.LairRaid or GameEventKind.AllyCalled or GameEventKind.TruceOffered or GameEventKind.DealOffered;

    /// <summary>
    /// Routine news: good to see, never urgent. It shows for <see cref="MinorSeconds"/> rather than <see cref="ShowSeconds"/>,
    /// and is the first to go when the column is full.
    /// </summary>
    public static bool IsMinor(GameEvent e) => IsMinor(e.Kind)
        // Scout reports of lairs, city-states and town sites (an enemy town found stays a normal alert), and a bounty a rival claimed.
        || e.Kind == GameEventKind.Sighted && (Sighting)e.Detail != Sighting.EnemyTown
        || e.Kind == GameEventKind.BountyClaimed && e.Detail != e.Player;

    /// <summary>Kinds of event that are always routine news (see <see cref="IsMinor(GameEvent)"/>).</summary>
    public static bool IsMinor(GameEventKind kind) => kind is GameEventKind.BuildingFinished or GameEventKind.UnitTrained
        or GameEventKind.UnitPromoted or GameEventKind.ResearchDone or GameEventKind.HeroLevelled or GameEventKind.LeaderSays
        or GameEventKind.WarlordTaunt or GameEventKind.BandJoined or GameEventKind.BeastBefriended or GameEventKind.CompanyLeft or GameEventKind.TributeSent or GameEventKind.OrderPosted
        or GameEventKind.OrderFilled or GameEventKind.PowerEnded or GameEventKind.WorldEventEnded or GameEventKind.ArmyLearned or GameEventKind.ArmyUsesLesson
        or GameEventKind.BountyPosted or GameEventKind.BountyWithdrawn or GameEventKind.Prospected or GameEventKind.DealStarted
        or GameEventKind.DealEnded or GameEventKind.PrisonerRansomed or GameEventKind.TownSpeciality;

    /// <summary>The troops a nemesis's scar is from, in plain words (NemesisSystem.cs).</summary>
    private static string NemesisFoe(Rts.Sim.Units.WarbandFoe scar) => Rts.Sim.Units.MonsterSystem.FoeWords(scar);

    /// <summary>A big monster lived through a fight and became a nemesis, or rose a rank (see GameEventKind.NemesisRose).</summary>
    /// <summary>How a mine gallery ended, told to the side that dug it and to the wall's owner.</summary>
    private (string, Color) GalleryText(GameEvent e)
    {
        bool ours = e.Def == e.Player;
        return (Rts.Sim.Economy.GalleryEnd)e.Detail switch
        {
            Rts.Sim.Economy.GalleryEnd.Brought => ours
                ? ("The props burnt through and the wall came down over your mine: the way in is open", GoodColour)
                : ("The enemy's mine gave way and your wall came down over it: hold the breach", AttackColour),
            Rts.Sim.Economy.GalleryEnd.Countermined => ours
                ? ("The enemy broke into your mine under their wall and spoilt the props", AttackColour)
                : ("Your diggers broke into the enemy's mine: its props are spoilt and your wall stands", GoodColour),
            Rts.Sim.Economy.GalleryEnd.Flooded => ours
                ? ("Water got into your mine and soaked the props: they will not burn", AttackColour)
                : ("The enemy's mine is flooded and its props soaked: your wall stands", GoodColour),
            _ => ours
                ? ("Your mine under the enemy's wall was left unfinished and has fallen in", Hud.PlainColour)
                : ("The enemy left their mine under your wall unfinished", GoodColour),
        };
    }

    private (string, Color) NemesisText(GameEvent e)
    {
        string kind = Lower(_sim.Content.Units[e.Def].Name);
        int rank = e.Detail / 16, grudge = e.Detail % 16 / 2;
        bool rose = e.Detail % 2 == 1;
        var n = _sim.Nemeses.Of(e.Subject);
        string name = n != null ? Rts.Sim.Units.NemesisSystem.NameOf(n) : $"the {kind}";
        string scar = n != null ? NemesisFoe(n.Scar) : "soldiers";
        if (grudge == e.Player)
            return (rank == 1 && rose
                ? $"The {kind} got away from your {scar}. It will remember: {name} is a nemesis now, harder to hurt, readier for your {scar}, and it will come back for you"
                : rose ? $"{name} lived through your {scar} again and grew stronger (rank {rank}). It will come back for you"
                : $"{name} lived through your {scar} again. It cannot grow any stronger, but it will come back for you", AttackColour);
        return ($"A {kind} lived through a fight with the {Faction(grudge)} and became {name}, a nemesis (rank {rank}): its bounty grows", Hud.PlainColour);
    }

    /// <summary>How a duel of the player's hero ended (see GameEventKind.DuelEnded).</summary>
    private string DuelText(GameEvent e)
    {
        var content = _sim.Content;
        string mine = Lower(content.Units[e.Def].Name), foe = Lower(content.Units[e.Detail % 10000].Name);
        return (e.Detail / 10000) switch
        {
            0 => $"Your {mine} won the duel: the enemy {foe} has fallen and your soldiers there take heart",
            1 => $"Your {mine} fell in a duel with the enemy {foe}: your soldiers there lose heart",
            3 => $"The enemy {foe} walked out of the duel: your {mine} wins it",
            4 => $"Your {mine} walked out of the duel: the enemy {foe} wins it and your soldiers there lose heart",
            _ => $"Your {mine} and the enemy {foe} parted, neither the winner",
        };
    }

    /// <summary>Why a toll town's guards fight the player's units: they struck it, or cannot pay its toll.</summary>
    private string TollUnpaid(GameEvent e)
    {
        var town = _sim.Cities.At(e.X, e.Z);
        string name = Lower(_sim.Content.CityStates[e.Def].Name);
        return town != null && town.FeudWith(e.Player) > 0
            ? $"The {name} is at feud with you: its guards fight your units there"
            : $"You cannot pay the {name}'s toll ({town?.Def.TollGold ?? 0} gold a unit): its guards fight your units there";
    }

    /// <summary>What an army of the player's chose at a toll town on its way: pay, storm it or go round.</summary>
    private (string, Color) ArmyTollText(GameEvent e)
    {
        string name = Lower(_sim.Content.CityStates[e.Def].Name);
        int toll = e.Detail % 100000;
        return (Rts.Sim.Units.TollChoice)(e.Detail / 100000) switch
        {
            Rts.Sim.Units.TollChoice.Fight => ($"Your army storms the {name}: strong enough to break its stone and take the crossing", AttackColour),
            Rts.Sim.Units.TollChoice.Pay => ($"Your army pays the {name}'s toll as it crosses (about {toll} gold)", Hud.PlainColour),
            _ => ($"Your army goes round the {name}: too strong to fight and its toll too dear", Hud.PlainColour),
        };
    }

    /// <summary>Survival: what the next wave is, where it comes from and how soon.</summary>
    private string WaveComingText(GameEvent e)
    {
        var (def, _) = _sim.Waves.WaveOf(e.Def);
        int seconds = (e.Detail + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond;
        string from = e.Subject >= 0 ? $" from the {Rts.Sim.World.SurvivalSystem.BearingNames[e.Subject]}" : "";
        var twists = _sim.Waves.TwistsOf(e.Def);
        string twist = twists.Count == 0 ? "" : ". " + string.Join(", ", System.Linq.Enumerable.Select(twists, t => t.Name));
        if (_sim.Waves.SecondBearing >= 0) from += $" and the {Rts.Sim.World.SurvivalSystem.BearingNames[_sim.Waves.SecondBearing]}";
        return $"{(def.Boss ? "Boss wave" : "Wave")} {e.Def} comes{from} in {seconds} seconds: {def.Name}, {_sim.Waves.Describe(e.Def)}{twist}";
    }

    /// <summary>Allies' calls and answers: a warm gold, apart from the rivals' blue offers.</summary>
    private static readonly Color AllyColour = new(0.62f, 0.5f, 0.16f);

    private static string GoodName(int good) => ((Rts.Sim.Economy.Good)good).ToString().ToLowerInvariant();

    /// <summary>An ally leader's line, if one goes with the event ("Vessa: “...”"), or "".</summary>
    private string AllyLine(int ally, int line) =>
        _sim.Leaders.Of(ally) is { } leader && line >= 0 && line < leader.Lines.Count ? $". {leader.Name}: \u201c{leader.Lines[line].Text}\u201d" : "";

    /// <summary>An ally calling on you (see <see cref="AllianceSystem"/>), its leader's plea with a call for help.</summary>
    private string AllyCallText(GameEvent e)
    {
        string them = $"Your ally the {Faction(e.Subject)}";
        var kind = (AllyCallKind)e.Def;
        string text = kind switch
        {
            AllyCallKind.Attack => $"{them} call you to attack with them: click to look (Allies in the top bar to answer)",
            AllyCallKind.Defend => $"{them} ask you to hold a place with them: click to look",
            AllyCallKind.Help => $"{them} are attacked and call for help: click to look",
            AllyCallKind.Goods => $"{them} ask you for {e.Z} {GoodName(e.X)} (Allies in the top bar to send it)",
            AllyCallKind.Join => $"{them} join your attack",
            _ => $"{them} send soldiers to help you",
        };
        if (kind == AllyCallKind.Help && _sim.Leaders.Of(e.Subject) is { } leader && leader.LinesAt(Rts.Sim.Content.LeaderMoment.Plea) is { Count: > 0 } pleas)
            text += AllyLine(e.Subject, pleas[e.Detail % pleas.Count]);
        return text;
    }

    /// <summary>An ally's answer to your call: yes or no and why, and its leader's line.</summary>
    private string AllyAnswerText(GameEvent e)
    {
        bool yes = (e.Def & 65536) != 0;
        var kind = (AllyCallKind)((e.Def >> 8) & 255);
        var reason = (AllyReason)(e.Def & 255);
        string them = $"The {Faction(e.Subject)}";
        string text = (yes, reason) switch
        {
            (true, AllyReason.Gathering) => $"{them} gather to attack with you: they strike when your army reaches the town",
            (true, AllyReason.Sending) => $"{them} send the goods you asked for",
            (true, _) => kind == AllyCallKind.Defend ? $"{them} come to hold the place with you" : $"{them} come to help you",
            (false, AllyReason.TooFew) => $"{them} cannot come: they have too few soldiers to spare",
            (false, AllyReason.UnderAttack) => $"{them} cannot come: their own town is attacked",
            (false, AllyReason.Busy) => $"{them} cannot come: their soldiers are out already",
            (false, AllyReason.TooFar) => $"{them} cannot come: there is no way there for their army",
            (false, AllyReason.Short) => $"{them} cannot spare the goods: they are short themselves",
            (false, AllyReason.OwnPlan) => $"{them} keep to their own plan",
            _ => $"{them} say no",
        };
        return text + AllyLine(e.Subject, e.Detail);
    }

    /// <summary>A rival leader's line: "Vessa Quickbrand (Orcs): “Riders out!”".</summary>
    private string? LeaderLine(GameEvent e)
    {
        var leaders = _sim.Content.Leaders;
        if (e.Def < 0 || e.Def >= leaders.Count || e.Detail < 0 || e.Detail >= leaders[e.Def].Lines.Count) return null;
        string side = e.Subject >= 0 && e.Subject < Rts.Sim.Simulation.WildPlayer ? $" ({_sim.Economy.Player(e.Subject).Faction.Name})" : "";
        return $"{leaders[e.Def].Name}{side}: \u201c{leaders[e.Def].Lines[e.Detail].Text}\u201d";
    }

    /// <summary>The warning of the weather coming (see <see cref="Conditions.WarnTicks"/>): what it is, and what to do about it.</summary>
    private static string WeatherWarning(GameEvent e)
    {
        int minutes = Math.Max(1, (int)Math.Round(e.Subject * 60.0 / Conditions.HourTicks / 15) * 15);
        string when = minutes >= 60 ? "within the hour" : $"in about {minutes} minutes";
        return (Weather)e.Def switch
        {
            Weather.Gale => $"A gale is coming from the {Conditions.Quarters[Math.Clamp(e.Detail, 0, 7)]} {when}. {Hud.GaleWords(Math.Clamp(e.Detail, 0, 7))}: put your archers upwind",
            Weather.Storm => $"A storm is coming {when}: lightning strikes the tallest things (build lightning rods), shots miss more and torches go out",
            Weather.Fog => $"Fog is rolling in {when}: units see {Conditions.FogSight}% as far and shots miss more. A time to close in or set an ambush",
            _ => $"The weather turns {when}",
        };
    }

    private (string? Text, Color Colour) Describe(GameEvent e)
    {
        var content = _sim.Content;
        return e.Kind switch
        {
            GameEventKind.UnitsAttacked => ("Your units are under attack", AttackColour),
            GameEventKind.BuildingAttacked => ($"Your {Lower(content.Buildings[e.Def].Name)} is under attack", AttackColour),
            GameEventKind.BuildingFinished => ($"{content.Buildings[e.Def].Name} finished", GoodColour),
            GameEventKind.ResearchDone => ($"Research done: {content.Techs[e.Def].Name}", ResearchColour),
            GameEventKind.ResearchRecommended => ($"Research {content.Techs[e.Def].Name}: {Advice(e)}", ResearchColour),
            GameEventKind.TechDiscovered => ($"Discovery: {content.Techs[e.Def].Name} can be researched", ResearchColour),
            GameEventKind.UnitTrained => ($"{content.Units[e.Def].Name} trained", Hud.PlainColour),
            GameEventKind.LeaderSays => (LeaderLine(e), LeaderColour),
            GameEventKind.HeroLevelled => ($"Your {content.Units[e.Def].Name} reached hero level {e.Detail}" +
                (_sim.Heroes.Auto(e.Player) ? "" : ": pick a skill"), GoodColour),
            GameEventKind.UnitPromoted => ($"Your {Lower(content.Units[e.Def].Name)} rose to {Rts.Sim.Units.CombatSystem.RankNames[System.Math.Clamp(e.Detail, 0, Rts.Sim.Units.CombatSystem.MaxRank)]}", GoodColour),
            GameEventKind.TownHallDestroyed => ("Your town hall was destroyed", AttackColour),
            GameEventKind.TownHallCaptured => ("Your town hall was captured", AttackColour),
            GameEventKind.EnemyTownHallDestroyed => ("You destroyed an enemy town hall", GoodColour),
            GameEventKind.EnemyTownHallTaken => ("You captured an enemy town hall", GoodColour),
            GameEventKind.TownConquered => ($"The {Lower(content.CityStates[e.Def].Name)} is yours", GoodColour),
            GameEventKind.BoatTaken => ($"Your boarders took an enemy {Lower(content.Units[e.Def].Name)}", GoodColour),
            GameEventKind.BoatLost => ($"Your {Lower(content.Units[e.Def].Name)} was taken by boarders", AttackColour),
            GameEventKind.TownLost => ($"Your {Lower(content.CityStates[e.Def].Name)} was taken", AttackColour),
            GameEventKind.TollUnpaid => (TollUnpaid(e), AttackColour),
            GameEventKind.ArmyToll => ArmyTollText(e),
            GameEventKind.OrderPosted => (OrderText(e, "wants", "the first to bring it by caravan gets"), ResearchColour),
            GameEventKind.OrderFilled => e.Detail == e.Player
                ? ($"You filled the {Lower(content.CityStates[e.Def].Name)}'s order: {OrderGold(e)} gold paid into your storage", GoodColour)
                : ($"The {Faction(e.Detail)} filled the {Lower(content.CityStates[e.Def].Name)}'s order first", Hud.PlainColour),
            GameEventKind.OrderLapsed => ($"The {Lower(content.CityStates[e.Def].Name)}'s order ran out unfilled", Hud.PlainColour),
            GameEventKind.TributeSent => ($"Tribute is on its way from the {Lower(content.CityStates[e.Def].Name)}", Hud.PlainColour),
            GameEventKind.UnitLostToHazard => ($"Your {Lower(content.Units[e.Def].Name)} {HazardDeath(e)}", AttackColour),
            GameEventKind.WeatherComing => (WeatherWarning(e), ResearchColour),
            GameEventKind.LightningStruck => (e.Def >= 0 ? $"Lightning struck your {Lower(content.Buildings[e.Def].Name)}" : "Lightning struck your units", AttackColour),
            GameEventKind.RuinSearched => (RuinFound(e), GoodColour),
            GameEventKind.ChestOpened => (ChestText(e, c => $"Your units opened a treasure chest: {Hud.CostText(c.Goods)}"), GoodColour),
            GameEventKind.BasiliskStare => ("A basilisk is fixing its stare on your units! Get them out of its eyes, behind a wall or a shield", AttackColour),
            GameEventKind.TurnedToStone => ("One of yours was turned to stone. Kill the basilisk or chip the statue free before it crumbles", AttackColour),
            GameEventKind.StatueCrumbled => ("A statue of one of yours crumbled away", AttackColour),
            GameEventKind.MimicSprung => ("The chest was a mimic! It bit the one who reached for it. Fight it, or run out of its reach", AttackColour),
            GameEventKind.MimicSpotted => ("Your units saw a treasure chest breathe: it is a mimic. Right-click it to strike it while it still pretends", ResearchColour),
            GameEventKind.MimicSlain => (ChestText(e, _ => $"Your units killed a mimic and took its hoard: {Hud.CostText(_sim.Content.Mimics.Count > 0 ? _sim.Content.Mimics[0].Bounty : Array.Empty<GoodAmount>())}"), GoodColour),
            GameEventKind.VaultFound => (e.Detail == 1
                ? "The writing in the ruin tells of a sealed vault in the deep caves: click to look"
                : "Your units found a sealed vault in the deep caves, its sentinels standing guard: click to look", ResearchColour),
            GameEventKind.HauntWoken => ("The restless dead of the old ruin rise: blades pass through them until its three wardfires are lit. Right-click the ruin to send a unit to each", AttackColour),
            GameEventKind.WardfireLit => (e.Detail >= 3
                ? "All three wardfires burn: the ruin's dead rise no more. Cut down the last of them and search it"
                : $"Your units lit a wardfire ({e.Detail} of 3): the shades in its glow can be cut down", ResearchColour),
            GameEventKind.BandJoined => (BandJoined(e), GoodColour),
            GameEventKind.SoldierCaptured => ($"Your {Lower(content.Units[e.Def].Name)} threw down its weapon: the {Faction(e.Detail)} march it off. Free it before it reaches their town hall, or buy it back", AttackColour),
            GameEventKind.PrisonerTaken => ($"A {Faction(e.Detail)} {Lower(content.Units[e.Def].Name)} gave up: your prisoner is marched to your town hall", GoodColour),
            GameEventKind.PrisonerRescued => _sim.Units.IndexOf(e.Subject) is int freed and >= 0 && _sim.Units.Owner[freed] != e.Player
                ? ($"The {Faction(e.Detail)} freed one of your prisoners", AttackColour)
                : ($"Your soldiers freed your {Lower(content.Units[e.Def].Name)} from the {Faction(e.Detail)}", GoodColour),
            GameEventKind.PrisonerRansomed => ($"A {Lower(content.Units[e.Def].Name)} was ransomed home", Hud.PlainColour),
            GameEventKind.PrisonerReleased => ($"A {Lower(content.Units[e.Def].Name)} held prisoner was let go", Hud.PlainColour),
            GameEventKind.PrisonerWonOver => ($"Your prisoner, a {Faction(e.Detail)} {Lower(content.Units[e.Def].Name)}, fights for you now", GoodColour),
            GameEventKind.PrisonerTurned => ($"Your {Lower(content.Units[e.Def].Name)} held by the {Faction(e.Detail)} was won over to their side", AttackColour),
            GameEventKind.BeastBefriended => ($"Your druid won over a {Lower(content.Units[e.Def].Name)}: it fights for you now", GoodColour),
            GameEventKind.CompanyHired => (CompanyText(e, d => e.Detail == 1
                ? $"You paid {d.Name} on: they fight for you a while longer"
                : $"{Capital(d.Name)} fight for you now, {d.Captain} at their head: \"{d.Motto}\""), GoodColour),
            GameEventKind.CompanyLost => (CompanyText(e, d => $"The {Faction(e.Subject)} bought {d.Name} away from you"), AttackColour),
            GameEventKind.ContractEnding => (CompanyText(e, d => $"The contract of {d.Name} is nearly up: pay them on or they {(d.Temper == CompanyTemper.Raid ? "turn on you" : "go home")}"), ResearchColour),
            GameEventKind.CompanyLeft => (CompanyText(e, d => $"{Capital(d.Name)} went home unpaid"), Hud.PlainColour),
            GameEventKind.CompanyRaids => (CompanyText(e, d => $"{Capital(d.Name)} went unpaid and turned to raiding your town"), AttackColour),
            GameEventKind.CompanyBroken => (CompanyText(e, d => $"{d.Captain} fell: {d.Name} go home to mourn"), AttackColour),
            GameEventKind.QuestTaken => (QuestText(e, q => $"Quest: {q.Def.Name}, from {q.Def.Giver}: {QuestGoal(_sim, q)}"), ResearchColour),
            GameEventKind.QuestDone => (QuestText(e, q => $"Quest done: {q.Def.Name}: {QuestReward(q.Def)}"), GoodColour),
            GameEventKind.QuestLost => (QuestText(e, q => e.Subject >= 0 && e.Subject < Simulation.WildPlayer
                ? $"{q.Def.Name} is gone: the {Faction(e.Subject)} finished it first"
                : $"{q.Def.Name} can no longer be done"), Hud.PlainColour),
            GameEventKind.DenBlocksWood => ($"The {Lower(content.Units[e.Def].Name)} den keeps your workers from the woods: clear it to cut there", AttackColour),
            GameEventKind.LairCleared => ($"You cleared a {Lower(content.Units[e.Def].Name)} lair: click to see what you found", GoodColour),
            GameEventKind.BandNeedsRoom => (e.Def >= 0 && e.Def < _sim.Bands.Bands.Count
                ? $"{Capital(_sim.Bands.Bands[e.Def].Def.Name)} will come once you have room for {_sim.Bands.Bands[e.Def].Def.Workers}: build houses"
                : "A band waits for room in your houses", Hud.PlainColour),
            GameEventKind.SiteTaken => ($"You took an ancient site: you hold {_sim.Sites.Held(e.Player)} of {_sim.Ruins.Sites.Count}", GoodColour),
            GameEventKind.SiteLost => ($"The {Faction(e.Subject)} took one of your ancient sites", AttackColour),
            GameEventKind.DominionStarted => e.Subject == e.Player
                ? ($"You hold most of the ancient sites: hold them {Minutes(e.Def)} minutes to win", GoodColour)
                : ($"The {Faction(e.Subject)} hold most of the ancient sites: they win in {Minutes(e.Def)} minutes", AttackColour),
            GameEventKind.GreatWorkBegun => e.Subject == e.Player
                ? ($"You began the {GreatWork(e)} in the deep caves", GoodColour)
                : ($"The {Faction(e.Subject)} began their {GreatWork(e)} in the deep caves", AttackColour),
            GameEventKind.GreatWorkFinished => e.Subject == e.Player
                ? ($"Your {GreatWork(e)} is finished: keep it standing {Minutes(Rts.Sim.World.AscendancySystem.AscendancyTicks)} minutes to win", GoodColour)
                : ($"The {Faction(e.Subject)} finished their {GreatWork(e)}: bring it down within {Minutes(Rts.Sim.World.AscendancySystem.AscendancyTicks)} minutes or they win", AttackColour),
            GameEventKind.GreatWorkLost => e.Subject == e.Player
                ? ($"Your {GreatWork(e)} was brought down", AttackColour)
                : ($"The {Faction(e.Subject)}' {GreatWork(e)} was brought down", GoodColour),
            GameEventKind.AwakeningNear => ("The ground trembles at the heart of the land: something below is waking", AttackColour),
            GameEventKind.AwakeningStage => (e.Def switch
            {
                1 => "The dark power stirs: corruption spreads from the Heartscar",
                2 => "The dark power grows: brutes rise with its broods",
                _ => "The dark power is fully awake",
            }, AttackColour),
            GameEventKind.TruceOffered => ($"The {Faction(e.Subject)} offer you a truce: answer within {e.Def / Simulation.TicksPerSecond} seconds (Rivals in the top bar)", ResearchColour),
            GameEventKind.TruceStarted => ($"Truce with the {Faction(e.Subject)} for {Minutes(e.Def)} minutes: neither side fights the other", GoodColour),
            GameEventKind.TruceEnding => e.Def == e.Player
                ? ($"You broke off the truce with the {Faction(e.Subject)}: it ends in {TruceSystem.WarnTicks / Simulation.TicksPerSecond} seconds", Hud.PlainColour)
                : e.Def >= 0
                    ? ($"The {Faction(e.Subject)} broke off the truce: it ends in {TruceSystem.WarnTicks / Simulation.TicksPerSecond} seconds", AttackColour)
                    : ($"The truce with the {Faction(e.Subject)} ends in {TruceSystem.WarnTicks / Simulation.TicksPerSecond} seconds", AttackColour),
            GameEventKind.TruceEnded => ($"The truce with the {Faction(e.Subject)} is over", AttackColour),
            GameEventKind.DealOffered => ($"The {Faction(e.Subject)} offer you a trade deal: answer within {e.Def / Simulation.TicksPerSecond} seconds (Rivals in the top bar)", ResearchColour),
            GameEventKind.DealStarted => ($"Trade deal with the {Faction(e.Subject)}: your caravans can trade at their town hall", GoodColour),
            GameEventKind.DealEnded => e.Def == e.Player
                ? ($"You ended the trade deal with the {Faction(e.Subject)}", Hud.PlainColour)
                : ($"The trade deal with the {Faction(e.Subject)} is over", AttackColour),
            GameEventKind.AllyCalled => (AllyCallText(e), AllyColour),
            GameEventKind.AllyAnswered => (AllyAnswerText(e), (e.Def & 65536) != 0 ? GoodColour : Hud.PlainColour),
            GameEventKind.GiftReceived => ($"Your ally the {Faction(e.Subject)} sent you {e.Detail} {GoodName(e.Def)}", GoodColour),
            GameEventKind.OmenCame => (OmenText(e), OmenColour),
            GameEventKind.WorldEventComing or GameEventKind.WorldEventBegan or GameEventKind.WorldEventEnded => (WorldEventText(e), WorldEventColour),
            GameEventKind.LocustsHeading => (LocustText(e, "The locust swarm is heading for your {0}: light a smudge fire by it, bring the crop in early, or meet it with firebrands"), AttackColour),
            GameEventKind.FieldStripped => (LocustText(e, "Locusts stripped your {0} bare: it will bring nothing in for two minutes"), AttackColour),
            GameEventKind.TownSpeciality => e.Detail > 0
                ? ($"Your town is now a {SpecialityLook.Title((Speciality)e.Def, e.Detail).ToLowerInvariant()}: {SpecialityLook.Effect((Speciality)e.Def, e.Detail)}", GoodColour)
                : ($"Your town is no longer a {SpecialityLook.Name((Speciality)e.Def).ToLowerInvariant()}: raids cost it too much", AttackColour),
            GameEventKind.TownNeedsHelp => (e.Def > 0
                ? $"Your town guard is outmatched: the governor called {e.Def} spare soldier{(e.Def == 1 ? "" : "s")} to help"
                : "Your town guard is outmatched and no spare soldiers are near: send help", AttackColour),
            GameEventKind.GeneralNews => (_sim.Armies.NewsText(e), (Rts.Sim.Units.GeneralNote)e.Def is Rts.Sim.Units.GeneralNote.TownTaken or Rts.Sim.Units.GeneralNote.Attacking or Rts.Sim.Units.GeneralNote.StrikingBack ? GoodColour : (Rts.Sim.Units.GeneralNote)e.Def is Rts.Sim.Units.GeneralNote.TookCharge or Rts.Sim.Units.GeneralNote.NoTown ? Hud.PlainColour : AttackColour),
            GameEventKind.WarlordTaunt => (_sim.Monsters.TauntText(e), e.Detail / 100 == (int)Rts.Sim.Units.WarlordMoment.Fallen ? GoodColour : AttackColour),
            GameEventKind.ColossusComes => (e.Detail == e.Player
                ? $"Your {Lower(content.Units[e.Def].Name)} has come: guard it from {ColossusBane(content.Units[e.Def])}"
                : $"The {Faction(e.Detail)} have raised a {Lower(content.Units[e.Def].Name)}: bring it down with {ColossusBane(content.Units[e.Def])}, and step out of its rings", e.Detail == e.Player ? GoodColour : AttackColour),
            GameEventKind.ColossusFalls => (e.Detail == e.Player
                ? $"Your {Lower(content.Units[e.Def].Name)} has fallen"
                : $"The {Lower(content.Units[e.Def].Name)} of the {Faction(e.Detail)} has fallen", e.Detail == e.Player ? AttackColour : GoodColour),
            GameEventKind.DuelBegun => ($"Your {Lower(content.Units[e.Def].Name)} fights a duel with the enemy {Lower(content.Units[e.Detail].Name)}", GoodColour),
            GameEventKind.DuelRefused => (e.Detail >= 10000
                ? $"Your {Lower(content.Units[e.Def].Name)} refused the enemy {Lower(content.Units[e.Detail % 10000].Name)}'s challenge: your soldiers there lose heart"
                : $"The enemy {Lower(content.Units[e.Detail % 10000].Name)} refused your {Lower(content.Units[e.Def].Name)}'s challenge: your soldiers there take heart", e.Detail >= 10000 ? AttackColour : GoodColour),
            GameEventKind.DuelEnded => (DuelText(e), e.Detail / 10000 is 0 or 3 ? GoodColour : e.Detail / 10000 == 2 ? Hud.PlainColour : AttackColour),
            GameEventKind.BossWounded => (content.Units[e.Def].Boss is { Say.Length: > 0 } boss ? boss.Say
                : $"The {Lower(content.Units[e.Def].Name)} is wounded and fights harder", AttackColour),
            GameEventKind.BossRampage => (content.Units[e.Def].Dragon != null
                ? $"The {Lower(content.Units[e.Def].Name)} has taken wing and is flying at your town: archers, towers and siege engines bring it down where blades can reach it"
                : $"The {Lower(content.Units[e.Def].Name)} has left its lair and is coming to smash your town", AttackColour),
            GameEventKind.DragonStirs => ($"The {Lower(content.Units[e.Def].Name)} stirs on its hoard: it wakes in {e.Detail} seconds and burns whatever it finds. Gather archers by your storage", AttackColour),
            GameEventKind.DragonRobbed => (e.Detail == e.Player
                ? $"Your workers stole from the {Lower(content.Units[e.Def].Name)}'s hoard and woke it: it is coming for you"
                : $"The {Faction(e.Detail)} stole from the {Lower(content.Units[e.Def].Name)}'s hoard and woke it: it is going after them", AttackColour),
            GameEventKind.DragonGrounded => ($"The {Lower(content.Units[e.Def].Name)} is brought down out of the air for {e.Detail} seconds: strike now, it takes more on the ground", GoodColour),
            GameEventKind.KrakenStirs => ($"Something vast stirs in the deep: the {Lower(content.Units[e.Def].Name)} hunts the seas in {e.Detail} seconds. Keep your boats together, near the shore and your warships", AttackColour),
            GameEventKind.KrakenHunts => ($"The {Lower(content.Units[e.Def].Name)} is hunting your {Lower(content.Units[e.Detail].Name)}: sail it for the shore or your warships", AttackColour),
            GameEventKind.KrakenRises => ($"The {Lower(content.Units[e.Def].Name)}'s arms are rising round your boat: get out of the ring in {e.Detail / 10f:0.#} seconds", AttackColour),
            GameEventKind.KrakenGrips => ($"The {Lower(content.Units[e.Def].Name)} has your boat in its arms: shoot it to beat it off within {e.Detail} seconds, or it drags it under", AttackColour),
            GameEventKind.KrakenDragsDown => ($"The {Lower(content.Units[e.Def].Name)} dragged your {Lower(content.Units[e.Detail].Name)} under with all aboard", AttackColour),
            GameEventKind.KrakenBeatenOff => (e.Detail switch
            {
                0 => $"The {Lower(content.Units[e.Def].Name)} is beaten off and lets go, thrashing: strike while it is up",
                1 => $"The {Lower(content.Units[e.Def].Name)}'s arms closed on empty water",
                _ => $"The {Lower(content.Units[e.Def].Name)} is badly hurt and sinks back to its deep to heal",
            }, GoodColour),
            GameEventKind.LairRaid => (content.Units[e.Def].Lair?.Barrow != null
                ? $"{e.Detail} barrow wights rise from their barrow in the dark and walk on your town"
                : content.Units[e.Def].Lair?.Sea != null
                ? $"A {Lower(content.Units[e.Def].Lair!.Sea!.Ship.Name)} is making for your shore with {e.Detail} {Lower(content.Units[e.Def].Name)}s aboard"
                : content.Units[e.Def].Lair?.Burrow != null
                ? $"{e.Detail} {Many(content.Units[e.Def].Name)} have dug in at their pit and are tunnelling at your town under the walls: watch for churned earth, and listening posts drive them up"
                : content.Units[e.Def].Ooze != null
                ? $"{e.Detail} {Many(content.Units[e.Def].Name)} have crept out of their pool at your town: they eat through walls and swallow whoever they catch. Fire and magic burn them away; blades only split them"
                : content.Units[e.Def].Flies
                ? $"{e.Detail} {Many(content.Units[e.Def].Name)} from an eyrie are flying at your town: they come over the walls, so keep archers and towers by your storage"
                : $"{e.Detail} {Lower(content.Units[e.Def].Name)}s from a war camp are coming to raid your town", AttackColour),
            GameEventKind.Swallowed => ($"An ooze has swallowed one of your {Many(content.Units[e.Def].Name)} whole and is digesting it: kill the ooze to cut it out alive", AttackColour),
            GameEventKind.Snatched => ($"A {Lower(content.Units[e.Detail].Name)} has snatched your {Lower(content.Units[e.Def].Name)} up into the air: shoot it so it lets go, and keep your soldiers together", AttackColour),
            GameEventKind.SwallowedFreed => ($"Your {Lower(content.Units[e.Def].Name)} was cut out of the ooze alive", GoodColour),
            GameEventKind.BountyPosted => ($"Wanted: a bounty of {e.Detail} gold is posted on a {Lower(content.Units[e.Def].Name)}. Whoever kills it takes the gold, and it grows with the harm it does", BountyColour),
            GameEventKind.BountyClaimed => (e.Detail == e.Player
                ? $"Bounty claimed! Your soldiers brought down the {Lower(content.Units[e.Def].Name)}: {e.Subject} gold is yours"
                : $"The {Faction(e.Detail)} claimed the bounty on the {Lower(content.Units[e.Def].Name)}: {e.Subject} gold", e.Detail == e.Player ? BountyColour : Hud.PlainColour),
            GameEventKind.NemesisRose => NemesisText(e),
            GameEventKind.NemesisVendetta => (_sim.Nemeses.Of(e.Subject) is { } vn
                ? $"{Rts.Sim.Units.NemesisSystem.NameOf(vn)}, the {Lower(content.Units[e.Def].Name)}, has come back for you: it is marching on your storage, stronger and readier for your {NemesisFoe(vn.Scar)} than before"
                : $"A nemesis {Lower(content.Units[e.Def].Name)} has come back for you", AttackColour),
            GameEventKind.BountyWithdrawn => ($"The bounty on the {Lower(content.Units[e.Def].Name)} is withdrawn: nobody claimed it", Hud.PlainColour),
            GameEventKind.GalleryHeard => ("Digging under your wall! Enemy sappers are mining a gallery beneath it to bring it down: send sappers to tunnel into it, let water in, or strike at its mouth outside", AttackColour),
            GameEventKind.GalleryFired => (e.Def == e.Player
                ? $"Your sappers have fired the props under the wall: it comes down in {e.Detail} seconds. Make ready to go through"
                : $"Smoke is pouring out of the ground under your wall: the props of an enemy mine are burning, and the wall comes down in {e.Detail} seconds. Mass your soldiers behind it", e.Def == e.Player ? GoodColour : AttackColour),
            GameEventKind.GalleryEnded => GalleryText(e),
            GameEventKind.Rumbling => ($"The ground rumbles under your town: {e.Detail} {Many(content.Units[e.Def].Name)} are about to burst up by your storage. Hold your ground there", AttackColour),
            GameEventKind.BurstUp => (e.Detail > 0
                ? $"A {Lower(content.Units[e.Def].Name)} burst up out of the ground and threw down {e.Detail} of yours"
                : $"A {Lower(content.Units[e.Def].Name)} burst up out of the ground among yours, and none were thrown down", AttackColour),
            GameEventKind.StrangerSeen => ("One of your workers is walking in from the wilds, but you never sent one out there: keep an eye on it, or have a soldier stand by it", AttackColour),
            GameEventKind.Mischief => (e.Detail == (int)MischiefKind.Stole
                ? "Goods are gone from your storehouse, taken by someone who looked like one of your workers: soldiers near it now will catch the thief"
                : "Someone who looked like one of your workers has wrecked a workshop's works: it stands idle, and goods in it are spoiled. Soldiers near it now will catch them", AttackColour),
            GameEventKind.Unmasked => (e.Detail switch
            {
                0 => $"Your soldier saw through a {Lower(content.Units[e.Def].Name)} posing as one of your workers: it shows its true shape",
                1 => $"A {Lower(content.Units[e.Def].Name)} posing as one of your workers was caught in the act",
                _ => $"Struck, one of your workers shows its true shape: a {Lower(content.Units[e.Def].Name)}",
            }, GoodColour),
            GameEventKind.DrivenUp => ($"Your listening post heard a {Lower(content.Units[e.Def].Name)} tunnelling and drove it up, dazed: strike now", GoodColour),
            GameEventKind.Ambushed => ($"{content.Units[e.Def].Name}s ambushed your {Lower(content.Units[e.Detail].Name)} on the road: send an escort, or find their hideout in the woods", AttackColour),
            GameEventKind.DeadRaised => (e.Detail == 0
                ? "A necromancer is raising the dead of an old battlefield near your town"
                : $"{e.Detail} {Lower(content.Units[e.Def].Name)} raised by a necromancer are marching on your town: hunt him down in the swamp", AttackColour),
            GameEventKind.CurseBrewing => (e.Detail == 1
                ? "A witch coven is brewing a curse on your army: strike the witches at their cauldron to break the ritual"
                : "A witch coven is brewing a curse on your town: strike the witches at their cauldron to break the ritual", AttackColour),
            GameEventKind.CurseLanded => (e.Detail < 0
                ? "A witch's curse has fallen on your town: your folk there are hexed and its food is rotting. Kill the coven to lift it"
                : $"A witch's curse has fallen on your army: {e.Detail} of your units are hexed, weaker and slower. Kill the coven to lift it", AttackColour),
            GameEventKind.CurseBroken => ("You broke the witches' ritual: their curse came to nothing", GoodColour),
            GameEventKind.CurseLifted => ("The witch coven is slain and its curses lift", GoodColour),
            GameEventKind.AmbushSpotted => ($"Your scouts spotted {e.Detail} {Lower(content.Units[e.Def].Name)}s lying in wait by the road", ScoutColour),
            GameEventKind.WaveComing => (WaveComingText(e), OmenColour),
            GameEventKind.WaveCame => ($"Wave {e.Def}{(e.Subject >= 0 ? $" comes out of the wild from the {Rts.Sim.World.SurvivalSystem.BearingNames[e.Subject]}" : " comes")}: {e.Detail} of them, making for your town hall", AttackColour),
            GameEventKind.MissionStage when _sim.Mission is { } m && e.Def >= 0 && e.Def < m.Stages.Count => ($"New objective: {m.Stages[e.Def].Text}", OmenColour),
            GameEventKind.MissionStageDone when _sim.Mission is { } m && e.Def >= 0 && e.Def < m.Stages.Count => ($"Objective done: {m.Stages[e.Def].Text}", GoodColour),
            GameEventKind.MissionForce when _sim.Mission is { } m && e.Def >= 0 && e.Def < m.Stages.Count && e.Subject >= 0 && e.Subject < m.Stages[e.Def].Forces.Count =>
                (m.Stages[e.Def].Forces[e.Subject].Text is { Length: > 0 } t ? $"{t}: {e.Detail} of them" : $"{e.Detail} enemies come out of the wild", AttackColour),
            // A story line said partway through a stage (the panel shows it too): who says it, and what.
            GameEventKind.MissionLine when _sim.Mission is { } m && e.Def >= 0 && Rts.Sim.World.CampaignSystem.LineOf(m, e.Def, e.Detail) is { } line && (e.Detail >= 1000 || line.At > 0) =>
                ($"{_sim.Campaign.Speaker(line)}: \u201c{line.Text}\u201d", LeaderColour),
            GameEventKind.MissionLost when _sim.Mission is { } m => ("Mission failed: " + MissionPanel.LossText((Rts.Sim.World.MissionLoss)e.Def, m), AttackColour),
            GameEventKind.BoonOffered => (e.Subject == 1 ? "The boss is down: take a rare boon from the cards at the top" : "Take a boon from the cards at the top: it lasts the rest of the run", GoodColour),
            GameEventKind.BoonTaken => ($"Boon taken: {_sim.Content.SurvivalBoons[e.Def].Name}", GoodColour),
            GameEventKind.WaveBeaten => ($"Wave {e.Def} beaten: its spoils are in your town hall, and the next comes in {(e.Detail + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond} seconds", GoodColour),
            GameEventKind.ArmyAmbush => ((ArmyAmbushNews)e.Def switch
            {
                ArmyAmbushNews.Sprung => $"Army {e.Subject} sprang its ambush on {e.Detail} enemies",
                ArmyAmbushNews.LetPass => $"Army {e.Subject} lets {e.Detail} enemies pass its ambush: too strong for it",
                ArmyAmbushNews.Found => $"Army {e.Subject}'s ambush was found: it fights",
                ArmyAmbushNews.Moved => $"Army {e.Subject} moves its ambush to {e.X},{e.Z}: " + ((WaylayMove)e.Detail switch
                {
                    WaylayMove.Found => "found at the last one",
                    WaylayMove.Learned => "the enemy has learned the last one",
                    _ => "the enemy walks this way",
                }),
                _ => $"Army {e.Subject}'s ambush was found: it slips away",
            }, (ArmyAmbushNews)e.Def is ArmyAmbushNews.Sprung ? GoodColour : (ArmyAmbushNews)e.Def is ArmyAmbushNews.LetPass or ArmyAmbushNews.Moved ? ScoutColour : AttackColour),
            GameEventKind.ArmyAmbushFound => ($"Your scouts found {e.Detail} enemy soldiers lying in wait", ScoutColour),
            GameEventKind.ArmyLearned when (ArmyLesson)e.Def == ArmyLesson.Trap =>
                ($"Your armies learned: {Possessive(_sim.FactionOf(e.Subject).Name)} soldiers lie in wait here (met twice). They march round it now", ScoutColour),
            GameEventKind.ArmyLearned when (ArmyLesson)e.Def == ArmyLesson.Bane && ArmySystem.Teaches((UnitRole)e.Detail) =>
                ($"Your armies learned: {Possessive(_sim.FactionOf(e.Subject).Name).Replace("The ", "the ")} {ArmySystem.FoeWord((UnitRole)e.Detail)} did most of the killing. " +
                 $"Armies that learn meet them sooner now", ScoutColour),
            GameEventKind.ArmyUsesLesson => ($"Army {e.Subject} remembers {Possessive(_sim.FactionOf(e.Def).Name).Replace("The ", "the ")} " +
                $"{ArmySystem.FoeWord((UnitRole)(e.Detail / 1000))} (they killed {e.Detail % 1000} of yours): " +
                $"{ArmySystem.LessonDoes((UnitRole)(e.Detail / 1000))}", ScoutColour),
            GameEventKind.ArmySiegeChange => ($"Army {e.Subject} changes its way in: {ArmySystem.DropText((SiegeWhy)(e.Detail % 256))}, " +
                $"so it stops {ArmySystem.WayName((SiegeApproach)(e.Detail / 256))} and tries {ArmySystem.WayName((SiegeApproach)e.Def)}", ScoutColour),
            GameEventKind.ArmyBackIn => ($"Army {e.Subject} goes back in: {ArmySystem.BackInText((BackInWhy)e.Def)}" +
                (e.Detail > 0 ? $" (at {e.Detail}% of the enemy it fled)" : " (the enemy it fled is gone)"), ScoutColour),
            GameEventKind.ArmyCallsHelp => (CallText(e), (CallAnswer)(e.Def % 16) == CallAnswer.Coming ? ScoutColour : AttackColour),
            GameEventKind.ArmyReserve => ((ReserveNews)(e.Def / 16)) switch
            {
                ReserveNews.Goes => ($"Army {e.Subject} sends its reserve of {e.Detail} round the enemy's " +
                    ((FlankSide)(e.Def % 16) switch { FlankSide.Rear => "rear", FlankSide.Left => "left flank", _ => "right flank" }), ScoutColour),
                ReserveNews.Strikes => ($"Army {e.Subject}'s reserve falls on the enemy {ArmySystem.FlankWords((FlankSide)(e.Def % 16))}: they waver", GoodColour),
                _ => ($"Army {e.Subject}'s reserve is caught on its way round and falls on the enemy where it is", ScoutColour),
            },
            GameEventKind.ArmyFlankStrike => ($"Army {e.Subject} falls on the enemy {ArmySystem.FlankWords((FlankSide)e.Def)} " +
                (e.Detail > 0 ? $"to save army {e.Detail}" : "to relieve your soldiers there"), GoodColour),
            // A rival's relief (ArmySystem.Relief.cs): the horn, the first sight of it, and its blow, so that it comes as no surprise.
            GameEventKind.EnemyReliefHorn => ($"An enemy horn sounds at the fight at {e.X},{e.Z}: {Possessive(_sim.FactionOf(e.Def).Name).Replace("The ", "the ")} " +
                "soldiers are coming to help their own. Watch your flanks", AttackColour),
            GameEventKind.EnemyReliefSighted => ($"Enemy help in sight: {Possessive(_sim.FactionOf(e.Def).Name).Replace("The ", "the ")} relief is marching on the fight at " +
                $"{e.Detail / 4096},{e.Detail % 4096} from the {Compass(e.Detail / 4096, e.Detail % 4096, e.X, e.Z)}, to come round your flank", AttackColour),
            GameEventKind.EnemyFlankStrike => ($"{Possessive(_sim.FactionOf(e.Detail).Name)} relief falls on your soldiers {ArmySystem.FlankWords((FlankSide)e.Def)}", AttackColour),
            GameEventKind.ArmyRescued => ($"Army {e.Def} saved army {e.Subject}: the enemy is beaten off, and army {e.Def} goes back to its goal", GoodColour),
            GameEventKind.ArmyGround => ($"Army {e.Subject} is outnumbered by the enemy coming at it, so it draws back to " +
                $"{ArmySystem.GroundName((GroundWhy)e.Def)} at {e.X},{e.Z}: {ArmySystem.GroundWords((GroundWhy)e.Def)}", ScoutColour),
            GameEventKind.ArmyCounters => ($"Army {e.Subject} now trains {ArmySystem.Many(content.Units[e.Def])} to replace its losses: " +
                $"they beat the {e.Detail % 1000} {ArmySystem.FoeWord((UnitRole)(e.Detail / 1000))} you have met", ScoutColour),
            GameEventKind.PowerComing when e.Subject != e.Player =>
                ($"{Possessive(_sim.FactionOf(e.Subject).Name)} {_sim.FactionOf(e.Subject).Power?.Name ?? "power"} is coming down in " +
                 $"{(e.Detail + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond} seconds: get clear of the ring", AttackColour),
            GameEventKind.PowerLanded => (PowerText(e), e.Detail < 0 ? ScoutColour : GoodColour),
            GameEventKind.GrandSpellComing when e.Subject != e.Player =>
                ($"{Possessive(_sim.FactionOf(e.Subject).Name)} caster is working {_sim.FactionOf(e.Subject).GrandSpell?.Name ?? "a grand spell"}: it lands in " +
                 $"{(e.Detail + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond} seconds. Cut the caster down to break it, or get clear of the ring", AttackColour),
            GameEventKind.GrandSpellComing => ($"Your caster channels {_sim.FactionOf(e.Player).GrandSpell?.Name ?? "the grand spell"}: keep it alive for " +
                $"{(e.Detail + Rts.Sim.Simulation.TicksPerSecond - 1) / Rts.Sim.Simulation.TicksPerSecond} seconds", ScoutColour),
            GameEventKind.GrandSpellLanded => (GrandSpellText(e), GoodColour),
            GameEventKind.GrandSpellBroken when e.Subject == e.Player =>
                ($"Your {_sim.FactionOf(e.Player).GrandSpell?.Name ?? "grand spell"} was broken: its caster was cut down, and half the mana is lost", AttackColour),
            GameEventKind.GrandSpellBroken => ($"{Possessive(_sim.FactionOf(e.Subject).Name)} {_sim.FactionOf(e.Subject).GrandSpell?.Name ?? "grand spell"} was broken before it landed", GoodColour),
            GameEventKind.PowerEnded => ($"The enemy tore your {_sim.FactionOf(e.Player).Power?.Name ?? "power"} banner down", AttackColour),
            GameEventKind.BroodRising => ($"A brood of {e.Def} corrupted beasts rises from the Heartscar and comes for you", AttackColour),
            GameEventKind.Sighted => (Sighted(e), ScoutColour),
            GameEventKind.Prospected => (e.Def > 0 ? $"Your prospector sounded the ground: {e.Def} blocks of ore, coal, gold and crystal show through it"
                : "Your prospector sounded the ground: no new ore there", GoodColour),
            _ => (null, Hud.PlainColour),
        };
    }

    /// <summary>"Orcs'", "Clan Kage's".</summary>
    /// <summary>An army's call for help (ArmySystem.Rescue.cs): why it calls, and who comes and when, or why nobody does.</summary>
    private static string CallText(GameEvent e)
    {
        var why = (CallWhy)(e.Def / 16);
        string head = $"Army {e.Subject} {ArmySystem.CallText(why)} and calls for help: ";
        int lead = e.Detail / 10000, count = e.Detail / 1000 % 10, eta = e.Detail % 1000;
        return head + (CallAnswer)(e.Def % 16) switch
        {
            CallAnswer.Coming when lead > 0 => $"army {lead} is coming" + (count > 1 ? $" with {count - 1} more" : "") +
                                               (eta > 0 ? $", there in about {eta}s" : "") + (why == CallWhy.Beast ? ", straight at the monster" : ", round the enemy's flank"),
            CallAnswer.TooLate => "none of your armies could get there in time",
            CallAnswer.TooWeak => "those that could come would be no match for the enemy",
            _ => "no army of yours that answers calls is free and near enough",
        };
    }

    /// <summary>The way from (x, z) to (tx, tz) as a point of the compass: "north", "south-east" (north is toward z 0).</summary>
    private static string Compass(int x, int z, int tx, int tz)
    {
        int dx = tx - x, dz = tz - z;
        string ns = Math.Abs(dz) * 5 < Math.Abs(dx) * 2 ? "" : dz < 0 ? "north" : "south";
        string ew = Math.Abs(dx) * 5 < Math.Abs(dz) * 2 ? "" : dx > 0 ? "east" : "west";
        return ns.Length > 0 && ew.Length > 0 ? $"{ns}-{ew}" : ns + ew is { Length: > 0 } w ? w : "near by";
    }

    private static string Possessive(string name) => name.EndsWith('s') ? $"The {name}'" : $"{name}'s";

    /// <summary>What the player's power did where it landed.</summary>
    /// <summary>What the player's grand spell did as it landed.</summary>
    private string GrandSpellText(GameEvent e)
    {
        string name = _sim.FactionOf(e.Player).GrandSpell?.Name ?? "grand spell";
        int n = Math.Max(0, e.Detail);
        return (GrandSpellKind)e.Def switch
        {
            GrandSpellKind.Meteors => $"{name}: the stones are falling",
            GrandSpellKind.Storm => $"{name}: the storm breaks",
            GrandSpellKind.Acid => $"{name}: the acid rain falls",
            GrandSpellKind.Grasp => $"{name}: {n} enemies held fast by the roots",
            GrandSpellKind.Rune => $"{name}: {n} of yours under the rune",
            GrandSpellKind.Mark => $"{name}: {n} enemies marked for death",
            GrandSpellKind.Beasts => $"{name}: {n} trolls burst out of the ground",
            GrandSpellKind.Hunt => $"{name}: {n} huntsmen ride out",
            _ => $"{name}: {n} enemies reaped",
        };
    }

    private string PowerText(GameEvent e)
    {
        string name = _sim.FactionOf(e.Player).Power?.Name ?? "power";
        int n = e.Detail;
        if (n < 0) return $"Your {name} found nothing to work on there: its charge is back";
        return (PowerKind)e.Def switch
        {
            PowerKind.Legends => $"{name}: {n} of yours rallied round the banner",
            PowerKind.Roar => $"{name}: {n} enemies broke and ran",
            PowerKind.Brood => $"{name}: {n} of the brood burst out of the ground",
            PowerKind.Forest => $"{name}: {n} treants woke",
            PowerKind.Quake => $"{name}: the earth split in {n} places",
            PowerKind.Swamp => $"{name}: the swamp rose over {n} columns",
            PowerKind.Night => $"{name}: {n} enemies blinded",
            PowerKind.Graves => $"{name}: {n} of the dead clawed up out of the ground",
            _ => $"{name}: {n} enemies fell asleep",
        };
    }

    /// <summary>Why a tech is recommended: "your barracks' archers need it", "your Growth governor wants smelters".</summary>
    private string Advice(GameEvent e)
    {
        int unit = EventLog.AdviceUnit(e), building = EventLog.AdviceBuilding(e);
        string what = unit >= 0 && unit < _sim.Content.Units.Count ? Lower(_sim.Content.Units[unit].Name) + "s"
            : building >= 0 && building < _sim.Content.Buildings.Count ? Lower(_sim.Content.Buildings[building].Name) + "s"
            : "it";
        if (e.Subject != 0) return $"your {(Rts.Sim.Economy.GovernorFocus)e.Subject} governor wants {what}";
        return unit >= 0 ? $"your barracks' {what} need it" : $"{what} need it";
    }

    private string GreatWork(GameEvent e) => e.Def >= 0 ? _sim.Content.Buildings[e.Def].Name : "great work";

    /// <summary>A scout report: what your units came upon.</summary>
    private string Sighted(GameEvent e)
    {
        var content = _sim.Content;
        return (Sighting)e.Detail switch
        {
            Sighting.EnemyTown => _sim.Buildings.Get(e.Subject) is { } hall
                ? $"Scouts found an enemy town: the {Faction(hall.Owner)}"
                : "Scouts found an enemy town",
            Sighting.Lair => $"Scouts found a {Lower(content.Units[e.Def].Name)} lair",
            Sighting.BossLair => $"Scouts found the {Lower(content.Units[e.Def].Name)}'s lair: keep clear until you are strong",
            Sighting.CityState => $"Scouts found the {Lower(content.CityStates[e.Def].Name)}",
            Sighting.TownSite => "Scouts found good ground for a new town",
            _ => "Scouts found something",
        };
    }

    /// <summary>A scout report's find in a few words, for a rolled-up line: "harpy lair", "the hydra's lair", "the troll bridge".</summary>
    private string ScoutFind(GameEvent e)
    {
        var content = _sim.Content;
        return (Sighting)e.Detail switch
        {
            Sighting.Lair => $"{Lower(content.Units[e.Def].Name)} lair",
            Sighting.BossLair => $"the {Lower(content.Units[e.Def].Name)}'s lair",
            Sighting.CityState => $"the {Lower(content.CityStates[e.Def].Name)}",
            Sighting.TownSite => "a town site",
            _ => "something",
        };
    }

    /// <summary>The tooltip of a rolled-up scout report: every place it holds, newest first, and how to look at each.</summary>
    private string ScoutTooltip(Alert a)
    {
        var lines = new List<string> { "Your scouts found, newest first:" };
        foreach (var e in a.Found!)
        {
            string what = Sighted(e);
            lines.Add("  " + (what.StartsWith("Scouts found ") ? what["Scouts found ".Length..] : what));
        }
        int next = a.Cursor % a.Found!.Count;
        lines.Add($"Click to look at each in turn (next: {ScoutFind(a.Found[next])}); right-click to dismiss");
        return string.Join('\n', lines);
    }

    private string Faction(int player) => _sim.Economy.Player(player).Faction.Name;

    private static int Minutes(int ticks) => ticks / (60 * Simulation.TicksPerSecond);

    /// <summary>What your units found in a ruin: "Found a sealed granary in the ruin: 200 food, 60 wood".</summary>
    private string? RuinFound(GameEvent e)
    {
        if (e.Def < 0 || e.Def >= _sim.Ruins.Ruins.Count || _sim.Ruins.Ruins[e.Def].Find is not { } find) return "Your units searched the ruin";
        var parts = new List<string>();
        if (find.Goods.Length > 0) parts.Add(Hud.CostText(find.Goods));
        if (find.Relic is { } relic) parts.Add($"the {relic.Name}");
        if (find.Shades > 0) parts.Add($"{find.Shades} shades sworn to you");
        if (find.Vaults) parts.Add("the way to every sealed vault");
        var ruin = _sim.Ruins.Ruins[e.Def];
        return $"Found {find.Name} in the {(ruin.Deep ? "sealed vault" : ruin.Haunted ? "haunted ruin" : "ruin")}: {string.Join(" and ", parts)}";
    }

    private string ChestText(GameEvent e, Func<Rts.Sim.Units.TreasureChest, string> text) =>
        e.Def >= 0 && e.Def < _sim.Monsters.Chests.Count ? text(_sim.Monsters.Chests[e.Def]) : "A treasure chest";

    /// <summary>Who joined you: "A band of woodcutters joined you: 3 workers, 60 wood".</summary>
    private string BandJoined(GameEvent e)
    {
        if (e.Def < 0 || e.Def >= _sim.Bands.Bands.Count) return "A band joined you";
        var def = _sim.Bands.Bands[e.Def].Def;
        string goods = def.Goods.Length > 0 ? ", " + Hud.CostText(def.Goods) : "";
        return $"{Capital(def.Name)} joined you: {def.Workers} workers{goods}";
    }

    private string CompanyText(GameEvent e, Func<CompanyDef, string> text) =>
        e.Def >= 0 && e.Def < _sim.Mercs.Companies.Count ? text(_sim.Mercs.Companies[e.Def].Def) : "A mercenary company";

    private string QuestText(GameEvent e, Func<Rts.Sim.World.Quest, string> text) =>
        e.Def >= 0 && e.Def < _sim.Quests.Quests.Count ? text(_sim.Quests.Quests[e.Def]) : "A quest";

    /// <summary>What a quest asks, in a few words: "clear the Wolf den to the east".</summary>
    public static string QuestGoal(Simulation sim, Rts.Sim.World.Quest q) => q.Def.Kind switch
    {
        QuestKind.Lair => $"clear the {Lower(sim.Quests.LairOf(q)?.Monster.Name ?? "beasts'")} den to the {q.Way}",
        QuestKind.Caravan => $"drive the {Plural(Lower(q.Def.Guards?.Name ?? "beast"))} off the caravan to the {q.Way} and reach its wagon",
        _ => $"bring the {q.Def.Relic?.Name ?? "relic"} back from the {q.Way}",
    };

    private static string Plural(string name) => name.EndsWith("f") ? name[..^1] + "ves" : name + "s";

    /// <summary>A quest's reward: "100 food, 20 gold and 2 workers".</summary>
    public static string QuestReward(QuestDef def)
    {
        var parts = new List<string>();
        if (def.Goods.Length > 0) parts.Add(Hud.CostText(def.Goods));
        if (def.Joins != null && def.Count > 0) parts.Add($"{def.Count} {Lower(def.Joins.Name)}{(def.Count > 1 ? "s" : "")} join you");
        if (def.Relic != null) parts.Add($"the {def.Relic.Name} is yours to keep");
        return parts.Count == 0 ? "thanks" : string.Join(", ", parts);
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>
    /// What an omen did: "Omen: a star falls from the sky: 10 blocks of crystal lie in its crater", "Omen: beasts flee the
    /// heart of the land: a pack of 5 wolves makes a new den".
    /// </summary>
    private string OmenText(GameEvent e)
    {
        var omens = _sim.Content.Omens;
        if (e.Def < 0 || e.Def >= omens.Count) return "An omen: the land stirs";
        var def = omens[e.Def];
        string what = def.Kind switch
        {
            OmenKind.Star => $"{e.Detail} blocks of crystal lie in its crater",
            OmenKind.Flight => $"a pack of {e.Detail} {Beasts(e)} makes a new den",
            OmenKind.Refugees => $"{e.Detail} of them wait by their fire to be taken in",
            _ => $"for {e.Detail} seconds it is night",
        };
        return $"Omen: {Lower(def.Name)}: {what}";
    }

    /// <summary>
    /// A world event's alert (see <see cref="Rts.Sim.World.WorldEventSystem"/>): "In 90 seconds: a great star falls: it will
    /// leave gold and crystal in its crater...", then what began, then that it is over.
    /// </summary>
    private string WorldEventText(GameEvent e)
    {
        var defs = _sim.Content.WorldEvents;
        if (e.Def < 0 || e.Def >= defs.Count) return "Something stirs across the land";
        var def = defs[e.Def];
        if (e.Kind == GameEventKind.WorldEventComing) return $"In {e.Detail} seconds: {Lower(def.Name)}: {def.Hint}";
        if (e.Kind == GameEventKind.WorldEventEnded) return def.Kind switch
        {
            WorldEventKind.Starfall => "The great star's crater is dug out or gone cold",
            WorldEventKind.Migration => "The great herd has passed",
            WorldEventKind.BloodMoon => "The blood moon sets: the wild calms",
            WorldEventKind.Wreck => "The treasure wreck is stripped bare or gone under for good",
            WorldEventKind.Locusts => SwarmEndText(e),
            _ => "The travelling fair packs up and moves on",
        };
        return def.Kind switch
        {
            WorldEventKind.Starfall => "The great star has fallen: dig the gold and crystal out of its crater",
            WorldEventKind.Migration => "The great herd is on the move: hunt it as it passes, but mind its temper",
            WorldEventKind.BloodMoon => "The blood moon is up: the wild strikes harder and its lairs pay double",
            WorldEventKind.Wreck => "The galleon has foundered: lie boats with a deck at the wreck to haul up its gold, and drive off enemy warships",
            WorldEventKind.Locusts => "The locust swarm has risen: it will settle on the nearest field it finds. Smoke turns it, fire burns it, arrows and blades barely touch it",
            _ => "The travelling fair is open: bring a unit to its tents to trade (top bar)",
        };
    }

    /// <summary>A locust swarm's alert about one of the player's fields ({0} is the field's name).</summary>
    private string LocustText(GameEvent e, string text)
    {
        var field = _sim.Buildings.Get(e.Detail);
        return string.Format(text, field == null ? "field" : Lower(field.Def.Name));
    }

    /// <summary>How a locust swarm ended, in words.</summary>
    private string SwarmEndText(GameEvent e)
    {
        var past = _sim.Happenings.Past;
        if (e.Subject < 0 || e.Subject >= past.Count) return "The locust swarm has gone";
        var w = past[e.Subject];
        int burned = e.Player >= 0 && e.Player < w.Burned.Length ? w.Burned[e.Player] : 0;
        string yours = burned > 0 ? $" (your fire burned {burned * 100 / Math.Max(1, w.Def.Strength)}% of it)" : "";
        return w.Outcome switch
        {
            SwarmEnd.Burned => $"The locust swarm is burned and scattered{yours}, after stripping {w.Fields} fields",
            SwarmEnd.Gorged => $"The locust swarm has eaten its fill of {w.Fields} fields and flies off gorged{yours}",
            SwarmEnd.Starved => $"The locust swarm found nothing more to eat and flies off hungry, after {w.Fields} fields{yours}",
            _ => $"The locust swarm rises and flies on, after stripping {w.Fields} fields{yours}",
        };
    }

    /// <summary>The beasts of a fleeing pack, as a plural ("wolves", "wild boars").</summary>
    private string Beasts(GameEvent e)
    {
        var past = _sim.Omens.Past;
        if (e.Subject < 0 || e.Subject >= past.Count) return "beasts";
        foreach (var lair in _sim.Monsters.Lairs)
            if (lair.Id == past[e.Subject].Subject)
            {
                string name = Lower(lair.Monster.Name);
                return name.EndsWith("f") ? name[..^1] + "ves" : name + "s";
            }
        return "beasts";
    }

    /// <summary>What to read on hovering the event's alert: the words found in a ruin, a band's tale, an omen's line.</summary>
    private string? MoreOf(GameEvent e) =>
        e.Kind is GameEventKind.QuestTaken or GameEventKind.QuestDone && e.Def >= 0 && e.Def < _sim.Quests.Quests.Count
            ? (e.Kind == GameEventKind.QuestTaken ? _sim.Quests.Quests[e.Def].Story : _sim.Quests.Quests[e.Def].Def.Thanks) is { Length: > 0 } words ? words : null
        :
        e.Kind == GameEventKind.OmenCame && e.Def >= 0 && e.Def < _sim.Content.Omens.Count
            ? (_sim.Content.Omens[e.Def].Lore is { Length: > 0 } omenLore ? omenLore : null)
        : e.Kind is GameEventKind.WorldEventComing or GameEventKind.WorldEventBegan && e.Def >= 0 && e.Def < _sim.Content.WorldEvents.Count
            ? (_sim.Content.WorldEvents[e.Def].Lore is { Length: > 0 } eventLore ? eventLore : null)
        : e.Kind == GameEventKind.CompanyHired && e.Detail == 0 && e.Def >= 0 && e.Def < _sim.Mercs.Companies.Count
            ? (_sim.Mercs.Companies[e.Def].Def.Lore is { Length: > 0 } companyLore ? companyLore : null)
        : (e.Kind is GameEventKind.BandJoined or GameEventKind.BandNeedsRoom) && e.Def >= 0 && e.Def < _sim.Bands.Bands.Count
            ? (_sim.Bands.Bands[e.Def].Def.Lore is { Length: > 0 } lore ? lore : null)
        : e.Kind == GameEventKind.RuinSearched && e.Def >= 0 && e.Def < _sim.Ruins.Ruins.Count
        && _sim.Ruins.Ruins[e.Def].Find is { Lore.Length: > 0 } find ? find.Lore : null;

    /// <summary>What the ground did, read from where the unit died: water over its head means a flood, stone rubble on it falling rocks, the crust gone a sinkhole.</summary>
    private string HazardDeath(GameEvent e)
    {
        var below = _sim.World.Get(e.X, e.Y - 1, e.Z);
        if (_sim.Lightning.StruckNear(e.X, e.Z, e.Tick)) return "was struck by lightning";
        if (_sim.World.Get(e.X, e.Y + 1, e.Z) == BlockType.Water) return "drowned in a flood";
        for (int dz = -2; dz <= 2; dz++)
        for (int dx = -2; dx <= 2; dx++)
        for (int dy = -1; dy <= 3; dy++)
            if (_sim.Fire.Burning(e.X + dx, e.Y + dy, e.Z + dz) || _sim.World.Get(e.X + dx, e.Y + dy, e.Z + dz) == BlockType.CharredWood)
                return "burned in a forest fire";
        for (int dz = -1; dz <= 1; dz++)
        for (int dx = -1; dx <= 1; dx++)
        for (int dy = -1; dy <= 1; dy++)
            if (_sim.World.Get(e.X + dx, e.Y + dy, e.Z + dz) == BlockType.StoneRubble) return "was crushed by falling rocks";
        if (below == BlockType.Bog) return "died in the poison bog";
        if (below == BlockType.Quicksand) return "was dragged under by quicksand";
        if (Rts.Sim.World.HazardSystem.DamageAt(_sim.World, e.X, e.Y, e.Z) >= Rts.Sim.World.HazardSystem.LavaDamage) return "burned beside the lava";
        return "fell into a sinkhole";
    }

    /// <summary>A town order's alert: "The goblin town wants 40 planks: the first to bring it by caravan gets 50 gold".</summary>
    private string OrderText(GameEvent e, string verb, string reward)
    {
        var def = _sim.Content.CityStates[e.Def];
        if (e.Detail < 0 || e.Detail >= def.Wants.Count) return $"The {Lower(def.Name)} posted an order";
        var w = def.Wants[e.Detail];
        return $"The {Lower(def.Name)} {verb} {w.Amount} {Goods.Name(w.Good).ToLowerInvariant()}: {reward} {w.Gold} gold";
    }

    /// <summary>The reward of the town's order an <see cref="GameEventKind.OrderFilled"/> event is about (the last one it posted).</summary>
    private int OrderGold(GameEvent e)
    {
        foreach (var town in _sim.Cities.Towns)
            if (town.Id == e.Subject && town.LastOrderIndex >= 0) return town.Def.Wants[town.LastOrderIndex].Gold;
        return 0;
    }
    /// <summary>More than one of a unit, lower case: a harpy, harpies; a wolf, wolves.</summary>
    private static string Many(string name)
    {
        string l = Lower(name);
        return l.EndsWith('y') && l.Length > 1 && !"aeiou".Contains(l[^2]) ? l[..^1] + "ies"
            : l.EndsWith('f') ? l[..^1] + "ves"
            : l.EndsWith('s') || l.EndsWith("sh") || l.EndsWith("ch") ? l + "es" : l + "s";
    }


    private static string Lower(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>
    /// For the minimap: where each alert of the last <paramref name="seconds"/> happened, in its colour, and how
    /// many seconds ago it came in (or was last counted again). Alerts with no place are left out.
    /// </summary>
    public IEnumerable<(int X, int Z, Color Colour, double Age)> Recent(double seconds)
    {
        foreach (var a in _alerts)
            if (a.Age < seconds && a.Event.X >= 0 && a.Event.Z >= 0)
                yield return (a.Event.X, a.Event.Z, a.Colour, a.Age);
    }

    /// <summary>For scripted tests: each player's leader id (none for none), in player order.</summary>
    private string LeadersNow()
    {
        var ids = new List<string>();
        foreach (int p in _sim.Match.Players) ids.Add(_sim.Leaders.Of(p)?.Id ?? "none");
        return ids.Count > 0 ? string.Join(',', ids) : "none";
    }

    /// <summary>For scripted tests: the button of the newest alert of this kind on the column, or null.</summary>
    public Button? ButtonOf(GameEventKind kind)
    {
        int at = _alerts.FindIndex(a => a.Event.Kind == kind);
        return at >= 0 && at < _buttons.Count && _buttons[at].Visible ? _buttons[at] : null;
    }

    /// <summary>For scripted tests: how many alerts show, and the newest one's kind.</summary>
    public string Describe() =>
        $"alerts={_alerts.Count} alert0={(_alerts.Count > 0 ? _alerts[0].Event.Kind.ToString() : "none")} " +
        $"alert_kinds={(_alerts.Count > 0 ? string.Join(',', _alerts.ConvertAll(a => a.Event.Kind.ToString())) : "none")} " +
        $"scout_reports={_scoutReports} scout_roll={(_alerts.Find(a => a.Found != null)?.Found!.Count ?? 0)} " +
        $"leaders={LeadersNow()} " +
        (LairPopup?.Describe() ?? "lair_popup=0") +
        $" battle_button={(_battleButton.Visible ? _battleFresh > 0 ? 2 : 1 : 0)} " + (BattlePanel?.Describe() ?? "battle_report=0") +
        " " + (Bounties?.Describe() ?? "bounties=0");

    /// <summary>What a colossus is weak to, in words: the roles that hurt it more, then the kinds of blow (for the alerts).</summary>
    private static string ColossusBane(Rts.Sim.Units.UnitDef d)
    {
        var bane = new System.Collections.Generic.List<(int, string)>();
        foreach (var role in Enum.GetValues<Rts.Sim.Units.UnitRole>())
            if (d.WeaknessTo(role) > 0) bane.Add((d.WeaknessTo(role), role switch
            {
                Rts.Sim.Units.UnitRole.Sapper => "sappers",
                Rts.Sim.Units.UnitRole.Siege => "siege engines",
                Rts.Sim.Units.UnitRole.LineInfantry => "spears",
                Rts.Sim.Units.UnitRole.HeavyInfantry => "heavy infantry",
                Rts.Sim.Units.UnitRole.Ranged => "archers",
                Rts.Sim.Units.UnitRole.Cavalry => "riders",
                Rts.Sim.Units.UnitRole.Caster => "mages",
                _ => Lower(role.ToString()),
            }));
        string[] blows = { "blades", "arrows", "hammers and clubs" };
        if (d.Colossus is { } c)
            for (int k = 0; k < c.Brittle.Length && k < blows.Length; k++)
                if (c.Brittle[k] > 0) bane.Add((c.Brittle[k], blows[k]));
        bane.Sort((a, b) => b.Item1.CompareTo(a.Item1));
        return bane.Count == 0 ? "everything you have" : string.Join(" and ", bane.ConvertAll(b => b.Item2));
    }

}
