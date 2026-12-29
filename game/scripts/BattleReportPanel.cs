using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The battle report (see <see cref="BattleReports"/>): opened from the Battles button in the alerts column, which lights up
/// for a while after each battle (unless battle alerts are off in the options). It shows who won, the losses on both sides,
/// your units that stood out and the enemy that did you most harm, what your armies' automation decided and when, and a
/// suggestion or two, each with a button that does it where the game has a control for it. Past battles lists the reports
/// of the match, newest first, to open again. Named battle_report, with battle_report_title, battle_advice_N,
/// battle_report_look, battle_report_list, battle_report_close and battle_list_N, for scripted input.
/// </summary>
public partial class BattleReportPanel : PanelContainer
{
    private const int Tps = Simulation.TicksPerSecond;
    private static readonly Color LossColour = new(0.95f, 0.55f, 0.5f);
    private static readonly Color KillColour = new(0.75f, 0.92f, 0.6f);

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private Label _title = null!, _subtitle = null!;
    private VBoxContainer _body = null!;
    private Button _look = null!, _list = null!;
    private CheckButton _alerts = null!;
    private BattleReport? _report;
    private bool _listing;
    private readonly HashSet<(int Report, int Advice)> _applied = new();

    /// <summary>The report showing, or null.</summary>
    public BattleReport? Showing => Visible && !_listing ? _report : null;

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        Name = "battle_report";
        Visible = false;
        CustomMinimumSize = new Vector2(660, 0);
        AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, new Color(0.55f, 0.42f, 0.14f), alpha: 0.97f, margin: 18));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        AddChild(column);

        _title = Hud.MakeLabel("", 26);
        _title.Name = "battle_report_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_title);
        _subtitle = Hud.MakeLabel("", 15);
        _subtitle.ThemeTypeVariation = UiStyle.Dim;
        _subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_subtitle);

        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(620, 0) };
        column.AddChild(scroll);
        _body = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _body.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_body);
        _scroll = scroll;

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        column.AddChild(row);
        _look = Button("battle_report_look", "Look there", Hud.AccentColour, () =>
        {
            if (_report != null) _control.LookAt(_report.X, _report.Y, _report.Z);
        });
        row.AddChild(_look);
        _list = Button("battle_report_list", "Past battles", Hud.PlainColour, () =>
        {
            if (_listing && _report != null) Open(_report);
            else ShowList();
        });
        row.AddChild(_list);
        row.AddChild(Button("battle_report_close", "Close", Hud.PlainColour, () => Visible = false));
        _alerts = new CheckButton
        {
            Name = "battle_report_alerts", Text = "Alert me after battles", FocusMode = FocusModeEnum.None,
            TooltipText = "Light up the Battles button after each battle (also in the options)",
        };
        _alerts.AddThemeFontSizeOverride("font_size", 14);
        _alerts.Toggled += on => GameSettings.SetBattleAlerts(on);
        row.AddChild(_alerts);
    }

    private ScrollContainer _scroll = null!;

    private static Button Button(string name, string text, Color colour, Action pressed)
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        Hud.Frame(b, colour);
        b.Pressed += pressed;
        return b;
    }

    /// <summary>A right-click on the panel closes it, as on an alert.</summary>
    public override void _GuiInput(InputEvent ev)
    {
        if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
        Visible = false;
        AcceptEvent();
    }

    /// <summary>Opens the report, or closes the panel if it shows that one already.</summary>
    public void Toggle(BattleReport r)
    {
        if (Showing == r) Visible = false;
        else Open(r);
    }

    /// <summary>Opens the list of past battles, or closes the panel if it shows the list already.</summary>
    public void ToggleList()
    {
        if (Visible && _listing) Visible = false;
        else ShowList();
    }

    private void Clear()
    {
        foreach (var c in _body.GetChildren()) c.QueueFree();
        _alerts.SetPressedNoSignal(GameSettings.BattleAlerts);
    }

    private Label Line(string text, int size = 15, Color? colour = null, string? name = null)
    {
        var l = Hud.MakeLabel(text, size);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(600, 0);
        if (colour is { } c) l.AddThemeColorOverride("font_color", c);
        if (name != null) l.Name = name;
        _body.AddChild(l);
        return l;
    }

    private void Section(string heading)
    {
        var l = Line(heading, 17);
        l.ThemeTypeVariation = UiStyle.Heading;
    }

    /// <summary>Shows a report.</summary>
    public void Open(BattleReport r)
    {
        _report = r;
        _listing = false;
        Clear();
        var content = _sim.Content;
        (_title.Text, var colour) = r.Outcome switch
        {
            BattleOutcome.Won => ("Victory", MatchEndPanel.VictoryColor),
            BattleOutcome.Lost => ("Defeat", MatchEndPanel.DefeatColor),
            _ => ("A bloody draw", new Color(0.85f, 0.8f, 0.7f)),
        };
        _title.AddThemeColorOverride("font_color", colour);
        _subtitle.Text = $"Battle {r.Number}, ended at {Clock(r.End)} after {Span(r.End - r.Start)}, against {Foes(r.Foes)}";

        Section("Losses");
        Line($"You lost {r.LostCount} of {r.Fought}: {Losses(r.Lost)}", colour: LossColour, name: "battle_report_lost");
        Line($"They lost {r.KilledCount} of {r.EnemyFought}: {Losses(r.Killed)}", colour: KillColour, name: "battle_report_killed");
        if (r.AlliesLost > 0) Line($"Your allies lost {r.AlliesLost}.");

        if (r.Standouts.Count > 0 || r.Bane != null)
        {
            Section("Stood out");
            foreach (var s in r.Standouts) Line(Standout(s));
            if (r.Bane is { } bane)
                Line($"Their deadliest: {A(content.Units[bane.Def].Name)} of the {Side(bane.Owner)}, who killed {bane.Kills} of yours" +
                    (bane.Alive ? " and got away." : ", and fell."), colour: LossColour);
            if (r.BaneRole != UnitRole.Worker)
                Line($"{Capital(ArmySystem.FoeWord(r.BaneRole))} did most of the killing: {r.BaneKills} of your {r.LostCount} losses.", colour: LossColour);
        }

        if (r.Armies.Count > 0)
        {
            Section("Your armies' automation");
            foreach (var a in r.Armies)
            {
                Line($"Army {a.Army}: {Setup(a)}. {a.Fought} fought, {a.Lost} fell.");
                foreach (var n in r.Notes)
                    if (n.Army == a.Army) Line($"    {Clock(n.Tick)}  {Note(n)}", 14);
                if (!r.Notes.Any(n => n.Army == a.Army))
                    Line(a.Plan == BattlePlan.None && !a.Adapts && !a.ReadsBattle
                        ? "    It fought on as it was set, deciding nothing on its own."
                        : "    No rule acted and it changed nothing: it fought as it was.", 14);
            }
        }

        Section("Next time");
        if (r.Advice.Count == 0)
            Line(r.Outcome == BattleOutcome.Won ? "Nothing to change: do it again." : "No one thing stands out to change.");
        for (int k = 0; k < r.Advice.Count; k++) AdviceRow(r, k);

        _look.Visible = true;
        _list.Text = $"Past battles ({_sim.Battles.Of(r.Player).Count})";
        Visible = true;
        _scroll.CustomMinimumSize = new Vector2(620, Math.Min(500, 40 + _body.GetChildCount() * 26));
    }

    private void AdviceRow(BattleReport r, int k)
    {
        var a = r.Advice[k];
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        _body.AddChild(row);
        var text = Hud.MakeLabel(AdviceText(a), 15);
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        text.CustomMinimumSize = new Vector2(420, 0);
        row.AddChild(text);
        var commands = _sim.Battles.Commands(r.Player, a);
        if (commands.Length == 0 || r.Player != PlayerControl.LocalPlayer) return;
        bool done = _applied.Contains((r.Number, k));
        var b = Hud.MakeButton(done ? "Done" : AdviceButton(a));
        b.Name = $"battle_advice_{k}";
        b.ToggleMode = false;
        b.Disabled = done;
        b.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        Hud.Frame(b, Hud.AccentColour);
        b.Pressed += () =>
        {
            foreach (var c in _sim.Battles.Commands(PlayerControl.LocalPlayer, a)) _sim.Schedule(_sim.Tick, c);
            _applied.Add((r.Number, k));
            b.Text = "Done";
            b.Disabled = true;
        };
        row.AddChild(b);
    }

    private void ShowList()
    {
        _listing = true;
        Clear();
        _title.Text = "Past battles";
        _title.RemoveThemeColorOverride("font_color");
        var reports = _sim.Battles.Of(PlayerControl.LocalPlayer);
        _subtitle.Text = reports.Count == 0 ? "No battles yet this match." : $"The last {reports.Count} battles of the match, newest first";
        for (int k = reports.Count - 1; k >= 0; k--)
        {
            var r = reports[k];
            var b = Hud.MakeButton($"Battle {r.Number}: {Word(r.Outcome)} at {Clock(r.End)} against {Foes(r.Foes)}. Lost {r.LostCount}, killed {r.KilledCount}");
            b.Name = $"battle_list_{reports.Count - 1 - k}";
            b.ToggleMode = false;
            b.Alignment = HorizontalAlignment.Left;
            Hud.Frame(b, r.Outcome == BattleOutcome.Won ? MatchEndPanel.VictoryColor.Darkened(0.55f)
                : r.Outcome == BattleOutcome.Lost ? MatchEndPanel.DefeatColor.Darkened(0.5f) : Hud.PlainColour);
            b.Pressed += () => Open(r);
            _body.AddChild(b);
        }
        _look.Visible = false;
        _list.Text = _report != null ? "Back to the report" : "Past battles";
        _list.Visible = _report != null;
        Visible = true;
        _scroll.CustomMinimumSize = new Vector2(620, Math.Min(440, 20 + reports.Count * 40));
    }

    // --- Words --------------------------------------------------------------------------------------

    public static string Word(BattleOutcome o) => o switch { BattleOutcome.Won => "won", BattleOutcome.Lost => "lost", _ => "drawn" };

    public static string Clock(long tick)
    {
        long s = tick / Tps;
        return $"{s / 60}:{s % 60:00}";
    }

    private static string Span(long ticks)
    {
        long s = Math.Max(1, ticks / Tps);
        return s < 60 ? $"{s} seconds" : $"{s / 60} min {s % 60:00} s";
    }

    private string Side(int player) => player >= Simulation.WildPlayer ? "wild" : _sim.Economy.Player(player).Faction.Name;

    public string Foes(IReadOnlyList<int> foes)
    {
        var names = foes.Select(p => p >= Simulation.WildPlayer ? "the wild" : "the " + _sim.Economy.Player(p).Faction.Name).ToList();
        return names.Count <= 1 ? names.FirstOrDefault() ?? "no one" : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }

    private string Losses(IReadOnlyList<BattleLoss> list)
    {
        if (list.Count == 0) return "none.";
        var parts = list.Select(l => l.Count == 1 ? A(_sim.Content.Units[l.Def].Name) : $"{l.Count} {ArmySystem.Many(_sim.Content.Units[l.Def])}");
        return string.Join(", ", parts) + ".";
    }

    private string Standout(BattleStandout s)
    {
        var def = _sim.Content.Units[s.Def];
        string who = s.Hero ? $"Your hero, the {def.Name}" : $"{(s.RankAfter > 0 ? CombatSystem.RankNames[Math.Clamp(s.RankAfter, 0, CombatSystem.MaxRank)] + " " : "")}{Lower(def.Name)}";
        if (!s.Hero) who = Capital(A(who));
        string kills = s.Kills == 1 ? "1 kill" : $"{s.Kills} kills";
        string rose = s.RankAfter > s.RankBefore ? $", rose to {CombatSystem.RankNames[Math.Clamp(s.RankAfter, 0, CombatSystem.MaxRank)]}" : "";
        string fate = s.Alive ? "" : ", and fell";
        return $"{who}: {kills}, {s.Valor} valour{rose}{fate}.";
    }

    private static string Setup(BattleArmy a)
    {
        var bits = new List<string>
        {
            a.Plan switch
            {
                BattlePlan.None => "no battle plan",
                BattlePlan.HoldTheLine => "the Hold the line plan",
                BattlePlan.Custom => "a plan of your own",
                _ => $"the {a.Plan} plan",
            },
            a.Adapts ? "adapting" : "not adapting",
        };
        if (a.Plan == BattlePlan.None) bits.Add(a.ReadsBattle ? "reading the battle" : "not reading the battle");
        if (a.Counters) bits.Add("training counters");
        return string.Join(", ", bits);
    }

    private string Note(ArmyNote n) => n.Kind switch
    {
        ArmyNoteKind.Rule => $"Rule {n.Rule + 1} acted: {Hud.WhenText(n.When)}, {Hud.DoText(n.Do)}.",
        ArmyNoteKind.FellBack => "It read the fight as going against it and fell back to regroup.",
        ArmyNoteKind.WentBackIn => "Fit again, it went back in.",
        ArmyNoteKind.Tactic => n.Tactic switch
        {
            ArmyTactic.Spread => "Area attacks: it spread out.",
            ArmyTactic.Brace => "Riders charged: it braced in a line, shields locked.",
            ArmyTactic.Hunt => "Their casters and engines: its riders went straight for them.",
            ArmyTactic.Rush => "Mostly archers: it closed on them fast.",
            ArmyTactic.Kite => "Slow melee: its archers kept out of reach and shot.",
            ArmyTactic.GangUp => "A great foe: everyone went at it from all sides.",
            ArmyTactic.Topple => "Their colossus: what hurts it most went at it, and everyone piled in when it was cracked open.",
            ArmyTactic.Escort => "Its colossus was beset: the soldiers by it turned on those at it.",
            ArmyTactic.DigIn => "Holding its ground with the enemy in sight: it dug in with works to suit them.",
            ArmyTactic.Perch => "The enemy in sight: its archers took the high ground over them.",
            ArmyTactic.Bait => "A stronger enemy came at it: it drew them onto good ground of its own rather than meet them in the open.",
            ArmyTactic.OpenGround => "Foes in the water and bog: its riders kept to the open and left those to the foot.",
            ArmyTactic.Skyward => "Harpies about: its shots went at them, the one carrying a soldier first, and its stragglers closed up.",
            ArmyTactic.Scorch => "Oozes that split under blades: its shots and casters took them, and its blades cut out the swallowed.",
            _ => "It changed how it fights.",
        },
        ArmyNoteKind.Counter => (uint)n.Def < (uint)_sim.Content.Units.Count
            ? $"It now trains {ArmySystem.Many(_sim.Content.Units[n.Def])} to replace its losses, against the {ArmySystem.FoeWord(n.Foe)}."
            : "It changed what it trains.",
        _ => "",
    };

    private string AdviceText(BattleAdvice a)
    {
        var content = _sim.Content;
        string foe = ArmySystem.FoeWord(a.Foe);
        switch (a.Kind)
        {
            case BattleAdviceKind.CounterOn:
                return $"Turn on Counter for army {a.Army}: it trains its losses again as what beats the {foe} that killed {a.Count} of yours.";
            case BattleAdviceKind.TrainCounter:
            {
                var def = content.Units[a.Unit];
                string at = _sim.Buildings.Get(a.Building) is { } b ? $" at your {Lower(b.Def.Name)}" : "";
                return $"Train {ArmySystem.Many(def)}{at} ({Hud.CostText(def.Cost)} each): they beat the {foe} that killed {a.Count} of yours.";
            }
            case BattleAdviceKind.CautiousPlan:
                return $"Army {a.Army} fought on with no plan and lost half its soldiers: the Cautious plan falls back before it is cut down.";
            case BattleAdviceKind.AdaptOn:
                return $"Army {a.Army} fights the same whatever it faces: adapting, it braces against riders, rushes archers and spreads out against area attacks.";
            case BattleAdviceKind.FormArmy:
                return "Your soldiers fought on their own: in an army they fall back when beaten, adapt to the enemy and are kept up to strength.";
            default: return "";
        }
    }

    private static string AdviceButton(BattleAdvice a) => a.Kind switch
    {
        BattleAdviceKind.CounterOn => "Turn on Counter",
        BattleAdviceKind.TrainCounter => $"Train {BattleReports.TrainCount}",
        BattleAdviceKind.CautiousPlan => "Use Cautious",
        BattleAdviceKind.AdaptOn => "Turn on adapting",
        _ => "Do it",
    };

    private static string A(string name) => ("aeiouAEIOU".Contains(name.Length > 0 ? name[0] : 'x') ? "an " : "a ") + Lower(name);
    private static string Lower(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>For scripted tests.</summary>
    public string Describe() =>
        $"battle_report={(Showing?.Number ?? 0)} battle_list={(Visible && _listing ? 1 : 0)} battles={_sim.Battles.Of(PlayerControl.LocalPlayer).Count} " +
        $"battle_outcome={(Showing?.Outcome.ToString() ?? "none")} battle_advice={(Showing?.Advice.Count ?? 0)} battle_applied={_applied.Count} " +
        $"battle_notes={(Showing?.Notes.Count ?? 0)} battle_standouts={(Showing?.Standouts.Count ?? 0)}";
}
