using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The conquest map (see <see cref="ConquestRun"/>, "Conquest" in docs/rules.md), opened by the start screen's Conquest
/// button and again on coming back from a conquest battle. With no conquest under way it asks how hard and for a faction
/// to march with, over the chronicle of past conquests. Then: the map of the Sundered Realm as this run dealt it, every
/// region coloured by whether it is taken, can be attacked or is out of reach, its twist's icon beside it, the roads between
/// them; the region picked, its twists, its rivals and an Attack button; the banners left, the rewards picked and the
/// honour guard who will march into the next battle. After a region is taken it offers three rewards (four with some
/// twists) to pick one from before the next attack. Esc or Close shuts it. Named for scripted input: conquest_panel,
/// conquest_difficulty_ID, conquest_faction_ID, conquest_region_ID, conquest_attack, conquest_boon_N (the Nth reward offered),
/// conquest_new, conquest_abandon, conquest_close.
/// </summary>
public partial class ConquestPanel : CanvasLayer
{
    private static ConquestPanel? _open;
    private ContentDb _content = null!;
    private Action<MatchSetup>? _play;
    private ConquestRegionDef? _picked;
    private static ConquestDifficulty _difficulty = ConquestDifficulty.Captain;
    private VBoxContainer _side = null!;
    private MapView _map = null!;
    private Label _header = null!;

    /// <summary>Set at the end of a conquest battle: the start screen opens the map again when it comes back.</summary>
    public static bool ReopenOnMenu { get; set; }

    public static bool IsOpen => _open is { Visible: true } && IsInstanceValid(_open);

    private static readonly Color Gold = new(0.95f, 0.76f, 0.3f);
    private static readonly Color Locked = new(0.42f, 0.4f, 0.37f);

    /// <summary>Opens the conquest map, or shuts it if it is open; <paramref name="play"/> starts the battle picked.</summary>
    public static void Toggle(Node from, ContentDb content, Action<MatchSetup> play)
    {
        if (IsOpen)
        {
            _open!.QueueFree();
            _open = null;
            return;
        }
        _open = new ConquestPanel { Name = "ConquestPanel", _content = content, _play = play };
        var tree = from.GetTree();
        (tree.CurrentScene ?? tree.Root).AddChild(_open);
    }

    /// <summary>For scripted tests: whether it is open, and how the conquest stands.</summary>
    public static string Describe(ContentDb content)
    {
        var run = ConquestBook.Run(content);
        int chronicle = ConquestBook.Chronicle(content).Count;
        if (run == null) return $"conquest_open={(IsOpen ? 1 : 0)} conquest=none conquest_chronicle={chronicle} conquest_difficulty={_difficulty.ToString().ToLowerInvariant()}";
        var open = new List<string>();
        foreach (var r in content.Regions)
            if (run.CanAttack(r)) open.Add(r.Id);
        var offer = new List<string>();
        foreach (var b in run.Offer) offer.Add(b.Id);
        var boons = new List<string>();
        foreach (var b in run.Boons) boons.Add(b.Id);
        return $"conquest_open={(IsOpen ? 1 : 0)} conquest={run.State.ToString().ToLowerInvariant()} conquest_faction={run.Faction.Id} " +
               $"conquest_taken={run.TakenRegions.Count} conquest_banners={run.Banners} conquest_fought={run.Fought} conquest_guard={run.Guard.Count} " +
               $"conquest_attackable={(open.Count > 0 ? string.Join(",", open) : "none")} conquest_offer={(offer.Count > 0 ? string.Join(",", offer) : "none")} " +
               $"conquest_boons={(boons.Count > 0 ? string.Join(",", boons) : "none")} conquest_picked={_open?._picked?.Id ?? "none"} " +
               $"conquest_difficulty={run.Difficulty.ToString().ToLowerInvariant()} conquest_dealt={(run.Dealt ? 1 : 0)} conquest_chronicle={chronicle} " +
               $"conquest_picked_twist={(_open?._picked is { } p ? run.TwistOf(p)?.Id ?? "none" : "none")} " +
               $"conquest_picked_rivals={(_open?._picked is { } q ? RivalIds(run, q) : "none")}";
    }

    private static string RivalIds(ConquestRun run, ConquestRegionDef r)
    {
        var ids = new List<string>();
        foreach (var v in run.RivalsOf(r)) ids.Add(v.Faction.Id);
        return string.Join(",", ids);
    }

    public override void _Ready()
    {
        Layer = 30;
        var guard = new ColorRect { Color = new Color(0, 0, 0, 0.45f), MouseFilter = Control.MouseFilterEnum.Stop };
        guard.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(guard);
        var center = new CenterContainer { Theme = UiStyle.Theme, MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { Name = "conquest_panel" };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Panel(0.98f, 20));
        center.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        panel.AddChild(column);

        var title = Hud.MakeLabel("Conquest: The Sundered Realm", 26);
        title.ThemeTypeVariation = UiStyle.Heading;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(title);
        _header = Hud.MakeLabel("", 15);
        _header.Name = "conquest_header";
        _header.ThemeTypeVariation = UiStyle.Dim;
        _header.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_header);

        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 16);
        column.AddChild(body);
        var view = GetViewport().GetVisibleRect().Size;
        var mapSize = new Vector2(Mathf.Clamp(view.X - 620, 560, 860), Mathf.Clamp(view.Y - 260, 380, 560));
        _map = new MapView { Host = this, CustomMinimumSize = mapSize };
        body.AddChild(_map);
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            CustomMinimumSize = new Vector2(430, mapSize.Y),
        };
        body.AddChild(scroll);
        _side = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _side.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_side);

        var close = Hud.MakeButton("Close");
        close.Name = "conquest_close";
        close.ToggleMode = false;
        close.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        close.CustomMinimumSize = new Vector2(140, 0);
        close.TooltipText = "[Esc] Back";
        Hud.Frame(close, Hud.PlainColour);
        close.Pressed += () => Toggle(this, _content, _play!);
        column.AddChild(close);

        var run = ConquestBook.Run(_content);
        _picked = run?.Last ?? FirstAttackable(run);
        if (run != null && _picked != null && !run.CanAttack(_picked)) _picked = FirstAttackable(run) ?? _picked;
        Refresh();
    }

    private ConquestRegionDef? FirstAttackable(ConquestRun? run)
    {
        if (run == null) return null;
        foreach (var r in _content.Regions)
            if (run.CanAttack(r)) return r;
        return null;
    }

    /// <summary>Picks a region on the map.</summary>
    internal void Pick(ConquestRegionDef r)
    {
        _picked = r;
        Refresh();
    }

    internal ConquestRegionDef? Picked => _picked;
    internal ContentDb Content => _content;

    private void Refresh()
    {
        var run = ConquestBook.Run(_content);
        _header.Text = run == null
            ? "Pick a faction and take the realm one region at a time. Each region taken gives a lasting reward, and your heroes and best veterans march on."
            : $"The {run.Faction.Name}, {DifficultyName(run.Difficulty)}   ·   {run.TakenRegions.Count} of {_content.Regions.Count} regions taken   ·   " +
              $"banners {new string('■', run.Banners)}{new string('□', Math.Max(0, run.StartingBanners - run.Banners))}   ·   {run.Fought} battle{(run.Fought == 1 ? "" : "s")} fought";
        // Taken out at once, so the new controls get their names (the old ones are only freed at the frame's end).
        foreach (var c in _side.GetChildren())
        {
            _side.RemoveChild(c);
            c.QueueFree();
        }
        if (run == null) FactionPicker();
        else if (run.State == ConquestState.Won) Ended(run, true);
        else if (run.State == ConquestState.Lost) Ended(run, false);
        else if (run.Offer.Count > 0) OfferRow(run);
        else RegionInfo(run);
        if (run != null) Army(run);
        _map.QueueRedraw();
        _map.Rebuild(run);
    }

    private Label Line(string text, int size, Color? color = null, bool dim = false)
    {
        var l = Hud.MakeLabel(text, size);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(400, 0);
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (dim) l.ThemeTypeVariation = UiStyle.Dim;
        _side.AddChild(l);
        return l;
    }

    private Button Action(string name, string text, Color frame, Action pressed, bool disabled = false, string tip = "")
    {
        var b = Hud.MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        b.Disabled = disabled;
        b.CustomMinimumSize = new Vector2(400, 44);
        b.TooltipText = tip;
        Hud.Frame(b, frame);
        b.Pressed += pressed;
        _side.AddChild(b);
        return b;
    }

    internal static string DifficultyName(ConquestDifficulty d) => d switch
    {
        ConquestDifficulty.Squire => "Squire",
        ConquestDifficulty.Warlord => "Warlord",
        _ => "Captain",
    };

    private static string DifficultyText(ConquestDifficulty d) => d switch
    {
        ConquestDifficulty.Squire => "5 banners, every rival a level easier, the realm slow to rally against you.",
        ConquestDifficulty.Warlord => "2 banners, every rival a level harder, the realm quick to rally against you.",
        _ => "3 banners and the rivals as the realm holds them.",
    };

    private void FactionPicker()
    {
        Line("How hard a road", 20, Gold);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        _side.AddChild(row);
        foreach (var d in new[] { ConquestDifficulty.Squire, ConquestDifficulty.Captain, ConquestDifficulty.Warlord })
        {
            var level = d;
            var b = Hud.MakeButton(DifficultyName(d));
            b.Name = $"conquest_difficulty_{d.ToString().ToLowerInvariant()}";
            b.ToggleMode = false;
            b.CustomMinimumSize = new Vector2(130, 38);
            b.TooltipText = DifficultyText(d);
            Hud.Frame(b, d == _difficulty ? Hud.AccentColour : Hud.PlainColour);
            b.Pressed += () =>
            {
                _difficulty = level;
                Callable.From(Refresh).CallDeferred();
            };
            row.AddChild(b);
        }
        Line(DifficultyText(_difficulty), 13, dim: true);
        Line("Choose who marches", 20, Gold);
        Line("Your faction for the whole conquest. The realm is dealt afresh for every conquest: who holds each region, and the twist that waits there.", 14, dim: true);
        foreach (var f in _content.Factions)
        {
            if (f.Preview) continue; // still being made (see FactionDef.Preview)
            var faction = f;
            int wins = 0;
            foreach (var rec in ConquestBook.Chronicle(_content))
                if (rec.Won && rec.Faction == f.Id) wins++;
            Action($"conquest_faction_{f.Id}", $"March with the {f.Name}" + (wins > 0 ? $"   ♛ {wins}" : ""), Hud.PlainColour, () =>
            {
                var run = ConquestBook.Begin(_content, faction, _difficulty);
                _picked = FirstAttackable(run);
                Callable.From(Refresh).CallDeferred();
            }, tip: f.Description + (wins > 0 ? $"\nConquered the realm {wins} time{(wins == 1 ? "" : "s")}." : ""));
        }
        Chronicle();
    }

    /// <summary>The chronicle of past conquests, the latest first.</summary>
    private void Chronicle()
    {
        var chronicle = ConquestBook.Chronicle(_content);
        _side.AddChild(new HSeparator());
        Line("The chronicle", 16, Gold);
        if (chronicle.Count == 0)
        {
            Line("No conquest has ended yet. Win or lose, every one is written here.", 12, dim: true);
            return;
        }
        int won = 0;
        foreach (var r in chronicle)
            if (r.Won) won++;
        Line($"{chronicle.Count} conquest{(chronicle.Count == 1 ? "" : "s")}, {won} won.", 12, dim: true);
        for (int k = 0; k < chronicle.Count && k < 8; k++) Line("• " + RecordText(chronicle[k]), 12, chronicle[k].Won ? MatchEndPanel.VictoryColor : null);
    }

    private string RecordText(ConquestRecord r)
    {
        string who = _content.TryGetFaction(r.Faction, out var f) ? f.Name : r.Faction;
        string how = r.Won
            ? $"won the realm in {r.Battles} battles, {r.Banners} banner{(r.Banners == 1 ? "" : "s")} left"
            : $"fell after {r.Regions} region{(r.Regions == 1 ? "" : "s")} in {r.Battles} battles";
        string guard = r.Heroes + r.Veterans > 0 ? $"; {r.Heroes} hero{(r.Heroes == 1 ? "" : "es")} and {r.Veterans} veteran{(r.Veterans == 1 ? "" : "s")} lived to the end" : "";
        return $"The {who} ({DifficultyName(r.Difficulty)}): {how}{guard}.";
    }

    private void Ended(ConquestRun run, bool won)
    {
        Line(won ? "The realm is yours" : "The conquest is over", 24, won ? MatchEndPanel.VictoryColor : MatchEndPanel.DefeatColor);
        Line(won ? $"The {run.Faction.Name} took the Ashen Throne in {run.Fought} battles, with {run.Banners} banner{(run.Banners == 1 ? "" : "s")} still flying."
                 : $"Every banner is lost. The {run.Faction.Name} took {run.TakenRegions.Count} of {_content.Regions.Count} regions in {run.Fought} battles.", 15);
        if (run.Record() is { } record) Line("Written in the chronicle: " + RecordText(record), 13, dim: true);
        Action("conquest_new", "Begin a new conquest", Hud.AccentColour, () =>
        {
            ConquestBook.Abandon(_content);
            _picked = null;
            Callable.From(Refresh).CallDeferred();
        }, tip: "The realm is dealt afresh: new holders, new twists.");
    }

    private void OfferRow(ConquestRun run)
    {
        Line(run.Last != null ? $"{run.Last.Name} is taken!" : "A region is taken!", 22, MatchEndPanel.VictoryColor);
        Line("Choose a lasting reward: it is given at the start of every battle from now on.", 14, dim: true);
        for (int k = 0; k < run.Offer.Count; k++)
        {
            var b = run.Offer[k];
            var boon = b;
            var button = Action($"conquest_boon_{k + 1}", $"{b.Name}\n{b.Text}", Hud.AccentColour, () =>
            {
                ConquestBook.Choose(_content, boon);
                _picked = FirstAttackable(ConquestBook.Run(_content));
                Callable.From(Refresh).CallDeferred();
            });
            button.CustomMinimumSize = new Vector2(400, 66);
            button.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            button.Alignment = HorizontalAlignment.Left;
            if (b.Icon.Length > 0 && UiIcons.Has(b.Icon)) button.Icon = UiIcons.Get(b.Icon);
            button.ExpandIcon = false;
        }
    }

    private void RegionInfo(ConquestRun run)
    {
        if (run.Last is { } last)
            Line(run.LastWon ? $"Last battle: {last.Name} taken." : $"Last battle: driven back from {last.Name}. A banner was lost.", 13,
                run.LastWon ? MatchEndPanel.VictoryColor : MatchEndPanel.DefeatColor);
        if (_picked is not { } r)
        {
            Line("Pick a region on the map.", 16);
            return;
        }
        bool taken = run.Taken(r);
        bool can = run.CanAttack(r);
        Line(r.Name + (r.Final ? "  (the last battle)" : ""), 22, taken ? MatchEndPanel.VictoryColor : can ? Gold : null);
        if (r.Twist.Length > 0) Line(r.Twist, 15, new Color(1f, 0.86f, 0.55f));
        if (run.TwistOf(r) is { } twist)
        {
            var t = Line($"This time: {twist.Name}. {twist.Text}", 14, new Color(1f, 0.7f, 0.45f));
            t.Name = "conquest_twist";
        }
        Line(r.Description, 14);
        foreach (var rival in run.RivalsOf(r))
            Line($"Held by the {rival.Faction.Name} ({rival.Level.ToString().ToLowerInvariant()})" + (rival.Leader != null ? $", led by {rival.Leader.Name}" : ""), 13, dim: true);
        int rally = ConquestSystem.RallyGoods * run.TakenRegions.Count * ConquestRun.RallyFor(run.Difficulty) / 100;
        if (rally > 0) Line($"The realm rallies: its rivals start with {rally} more food, wood, stone and gold each.", 12, dim: true);
        string why = taken ? "Taken." : can ? "" : "Out of reach: take a region that borders it first.";
        if (why.Length > 0) Line(why, 13, dim: true);
        Action("conquest_attack", taken ? "Taken" : $"Attack {r.Name}", can ? Hud.AccentColour : Hud.PlainColour, () =>
        {
            var setup = MatchSetup.ForConquest(run, r);
            var play = _play;
            Toggle(this, _content, _play!);
            play?.Invoke(setup);
        }, disabled: !can, tip: can ? "Start the battle for this region." : why);
    }

    private void Army(ConquestRun run)
    {
        _side.AddChild(new HSeparator());
        Line("Rewards", 16, Gold);
        if (run.Boons.Count == 0) Line(run.Offer.Count > 0 ? "None yet: choose your first above." : "None yet: take a region to choose one.", 13, dim: true);
        foreach (var b in run.Boons) Line($"• {b.Name}: {b.Text}", 12);
        Line("Honour guard", 16, Gold);
        if (run.Guard.Count == 0) Line($"Your heroes and up to {ConquestRun.GuardSize} of your best veterans who live through a battle march on into the next.", 12, dim: true);
        foreach (var g in run.Guard)
        {
            if (!_content.TryGetUnit(g.Unit, out var def)) continue;
            string what = def.Hero ? $"hero, level {HeroSystem.LevelFor(g.Renown)}" : CombatSystem.RankNames[CombatSystem.RankFor(g.Valor)];
            var relics = new List<string>();
            foreach (var relic in g.RelicDefs(_content)) relics.Add(relic.Name);
            Line($"• {def.Name} ({what})" + (relics.Count > 0 ? $", bearing {string.Join(", ", relics)}" : ""), 12);
        }
        if (run.State == ConquestState.Marching)
        {
            var abandon = Action("conquest_abandon", "Abandon this conquest", Hud.PlainColour, () =>
            {
                ConquestBook.Abandon(_content);
                _picked = null;
                Callable.From(Refresh).CallDeferred();
            }, tip: "Give up the conquest under way and pick a faction again.");
            abandon.CustomMinimumSize = new Vector2(400, 32);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Toggle(this, _content, _play!);
        }
    }

    /// <summary>The map: parchment, the roads between regions, a marker for each with its name; click one to pick it.</summary>
    private sealed partial class MapView : Control
    {
        internal ConquestPanel Host = null!;
        private ConquestRun? _run;
        private float _time;
        private const float Radius = 24f;

        public override void _Ready()
        {
            ClipContents = true;
        }

        internal void Rebuild(ConquestRun? run)
        {
            _run = run;
            foreach (var c in GetChildren())
            {
                RemoveChild(c);
                c.QueueFree();
            }
            foreach (var r in Host.Content.Regions)
            {
                var region = r;
                var b = new Button
                {
                    Name = $"conquest_region_{r.Id}",
                    Flat = true,
                    FocusMode = FocusModeEnum.None,
                    Size = new Vector2(Radius * 2 + 8, Radius * 2 + 8),
                    Position = At(r) - new Vector2(Radius + 4, Radius + 4),
                    TooltipText = r.Name + (r.Twist.Length > 0 ? "\n" + r.Twist : "") + (run?.TwistOf(r) is { } twist ? $"\nThis time: {twist.Name}" : ""),
                    MouseDefaultCursorShape = CursorShape.PointingHand,
                };
                b.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
                b.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
                b.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
                b.Pressed += () => Host.Pick(region);
                AddChild(b);
            }
        }

        private Vector2 At(ConquestRegionDef r) =>
            new(Size.X * (0.06f + 0.88f * r.X / 100f), Size.Y * (0.08f + 0.8f * r.Y / 100f));

        public override void _Process(double delta)
        {
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Notification(int what)
        {
            if (what == NotificationResized && _run != null) Rebuild(_run);
        }

        public override void _Draw()
        {
            var size = Size;
            // Parchment, darker at the edges, with a sea in the south-east corner.
            DrawRect(new Rect2(Vector2.Zero, size), new Color(0.78f, 0.69f, 0.52f));
            for (int k = 0; k < 6; k++)
            {
                float inset = k * 6f;
                DrawRect(new Rect2(new Vector2(inset, inset), size - new Vector2(inset * 2, inset * 2)), new Color(0.35f, 0.25f, 0.12f, 0.05f), false, 6f);
            }
            var rng = new RandomNumberGenerator { Seed = 1234 };
            // Hills and trees scattered as a mapmaker would ink them.
            for (int k = 0; k < 70; k++)
            {
                var p = new Vector2(rng.RandfRange(20, size.X - 20), rng.RandfRange(20, size.Y - 20));
                if (rng.Randf() < 0.5f)
                    DrawPolyline(new[] { p + new Vector2(-9, 4), p + new Vector2(0, -6), p + new Vector2(9, 4) }, new Color(0.42f, 0.32f, 0.18f, 0.45f), 2f, true);
                else
                {
                    DrawCircle(p, 4.5f, new Color(0.33f, 0.42f, 0.2f, 0.45f));
                    DrawLine(p, p + new Vector2(0, 6), new Color(0.35f, 0.25f, 0.12f, 0.45f), 1.5f);
                }
            }
            var font = UiStyle.HeadingFont;
            var regions = Host.Content.Regions;
            var faction = _run != null ? UnitRenderer.TeamColors[0] : Gold;
            // Roads.
            for (int a = 0; a < regions.Count; a++)
                for (int b = a + 1; b < regions.Count; b++)
                {
                    if (!regions[a].Borders(regions[b])) continue;
                    bool ta = _run?.Taken(regions[a]) ?? false, tb = _run?.Taken(regions[b]) ?? false;
                    bool live = ta && (tb || _run!.CanAttack(regions[b])) || tb && _run!.CanAttack(regions[a]);
                    var from = At(regions[a]);
                    var to = At(regions[b]);
                    var col = ta && tb ? faction.Darkened(0.2f) : live ? new Color(0.62f, 0.35f, 0.12f) : new Color(0.38f, 0.3f, 0.2f, 0.55f);
                    float len = from.DistanceTo(to);
                    int dashes = Mathf.Max(2, (int)(len / 14));
                    for (int d = 0; d < dashes; d += ta && tb ? 1 : 2)
                        DrawLine(from.Lerp(to, d / (float)dashes), from.Lerp(to, Mathf.Min(1f, (d + 1) / (float)dashes)), col, live || ta && tb ? 4f : 2.5f, true);
                }
            // Regions.
            foreach (var r in regions)
            {
                var p = At(r);
                bool taken = _run?.Taken(r) ?? false;
                bool can = _run?.CanAttack(r) ?? r.Start;
                bool picked = Host.Picked == r;
                float rad = r.Final ? Radius * 1.2f : Radius;
                var fill = taken ? faction : can ? new Color(0.55f, 0.18f, 0.12f) : Locked;
                DrawCircle(p + new Vector2(3, 4), rad, new Color(0, 0, 0, 0.3f));
                DrawCircle(p, rad, fill);
                DrawArc(p, rad, 0, Mathf.Tau, 40, new Color(0.2f, 0.13f, 0.06f), 3f, true);
                if (can)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(_time * 3f);
                    DrawArc(p, rad + 5 + pulse * 4, 0, Mathf.Tau, 48, new Color(Gold, 0.5f + 0.5f * pulse), 3f, true);
                }
                if (picked) DrawArc(p, rad + 13, 0, Mathf.Tau, 48, new Color(1, 1, 1, 0.9f), 2.5f, true);
                // A banner on each region taken, crossed swords on each that can be attacked, a crown on the last.
                if (taken)
                {
                    DrawLine(p + new Vector2(-4, 12), p + new Vector2(-4, -14), new Color(0.2f, 0.13f, 0.06f), 2.5f);
                    DrawColoredPolygon(new[] { p + new Vector2(-3, -14), p + new Vector2(12, -9), p + new Vector2(-3, -4) }, new Color(0.97f, 0.93f, 0.8f));
                }
                else if (r.Final)
                    DrawColoredPolygon(new[] { p + new Vector2(-12, 7), p + new Vector2(-12, -6), p + new Vector2(-6, 1), p + new Vector2(0, -10),
                        p + new Vector2(6, 1), p + new Vector2(12, -6), p + new Vector2(12, 7) }, Gold);
                else if (can)
                {
                    // Two swords crossed, points up (a plain X read as "closed" in the playtest).
                    DrawSword(p + new Vector2(10, 11), p + new Vector2(-11, -12));
                    DrawSword(p + new Vector2(-10, 11), p + new Vector2(11, -12));
                }
                else
                    DrawCircle(p, 6, new Color(0.2f, 0.18f, 0.16f));
                // This run's twist, as a badge on the region's shoulder.
                if (_run?.TwistOf(r) is { } twist && !taken && twist.Icon.Length > 0 && UiIcons.Has(twist.Icon))
                {
                    var at = p + new Vector2(rad * 0.75f, -rad * 0.75f);
                    DrawCircle(at, 12, new Color(0.97f, 0.92f, 0.78f));
                    DrawArc(at, 12, 0, Mathf.Tau, 24, new Color(0.62f, 0.35f, 0.12f), 2f, true);
                    DrawTextureRect(UiIcons.Get(twist.Icon), new Rect2(at - new Vector2(8, 8), new Vector2(16, 16)), false);
                }
                int fs = 15;
                var w = font.GetStringSize(r.Name, HorizontalAlignment.Left, -1, fs).X;
                var tp = p + new Vector2(-w / 2, rad + 20);
                DrawRect(new Rect2(tp + new Vector2(-5, -15), new Vector2(w + 10, 20)), new Color(0.97f, 0.92f, 0.78f, 0.8f));
                DrawString(font, tp, r.Name, HorizontalAlignment.Left, -1, fs, new Color(0.2f, 0.13f, 0.06f));
            }
        }
            /// <summary>A sword from its pommel to its point: a pale blade, a gold crossguard and a dark grip.</summary>
        private void DrawSword(Vector2 pommel, Vector2 tip)
        {
            var along = (tip - pommel).Normalized();
            var across = new Vector2(-along.Y, along.X);
            var guard = pommel + (tip - pommel) * 0.3f;
            var dark = new Color(0.2f, 0.13f, 0.06f);
            DrawLine(guard, tip, dark, 5f, true); // an outline, so the blade stands out on the red
            DrawColoredPolygon(new[] { guard + across * 1.8f, tip - along * 3f + across * 1.4f, tip, tip - along * 3f - across * 1.4f, guard - across * 1.8f },
                new Color(0.93f, 0.93f, 0.9f));
            DrawLine(guard + across * 5.5f, guard - across * 5.5f, dark, 4.5f, true);
            DrawLine(guard + across * 5f, guard - across * 5f, Gold, 2.5f, true);
            DrawLine(pommel, guard, new Color(0.38f, 0.22f, 0.1f), 3f, true);
            DrawCircle(pommel, 2.6f, Gold);
        }
    }
}
