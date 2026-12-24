using System;
using System.Collections.Generic;
using Godot;
using Rts.Sim.Content;
using Rts.Sim.Units;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// The conquest map (see <see cref="ConquestRun"/>, "Conquest" in docs/rules.md), opened by the start screen's Conquest
/// button and again on coming back from a conquest battle. With no conquest under way it asks for a faction to march
/// with. Then: the map of the Sundered Realm, every region coloured by whether it is taken, can be attacked or is out of
/// reach, the roads between them; the region picked, its twist, its rivals and an Attack button; the banners left, the
/// rewards picked and the honour guard who will march into the next battle. After a region is taken it offers three
/// rewards to pick one from before the next attack. Esc or Close shuts it. Named for scripted input: conquest_panel,
/// conquest_faction_ID, conquest_region_ID, conquest_attack, conquest_boon_N (the Nth reward offered), conquest_new, conquest_abandon,
/// conquest_close.
/// </summary>
public partial class ConquestPanel : CanvasLayer
{
    private static ConquestPanel? _open;
    private ContentDb _content = null!;
    private Action<MatchSetup>? _play;
    private ConquestRegionDef? _picked;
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
        if (run == null) return $"conquest_open={(IsOpen ? 1 : 0)} conquest=none";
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
               $"conquest_boons={(boons.Count > 0 ? string.Join(",", boons) : "none")} conquest_picked={_open?._picked?.Id ?? "none"}";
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
            : $"The {run.Faction.Name}   ·   {run.TakenRegions.Count} of {_content.Regions.Count} regions taken   ·   " +
              $"banners {new string('■', run.Banners)}{new string('□', Math.Max(0, ConquestRun.StartBanners - run.Banners))}   ·   {run.Fought} battle{(run.Fought == 1 ? "" : "s")} fought";
        foreach (var c in _side.GetChildren()) c.QueueFree();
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

    private void FactionPicker()
    {
        Line("Choose who marches", 20, Gold);
        Line("Your faction for the whole conquest. Every region is a battle against the rivals who hold it; lose three and the conquest is over.", 14, dim: true);
        foreach (var f in _content.Factions)
        {
            if (f.Preview) continue; // still being made (see FactionDef.Preview)
            var faction = f;
            Action($"conquest_faction_{f.Id}", $"March with the {f.Name}", Hud.PlainColour, () =>
            {
                var run = ConquestBook.Begin(_content, faction);
                _picked = FirstAttackable(run);
                Refresh();
            }, tip: f.Description);
        }
    }

    private void Ended(ConquestRun run, bool won)
    {
        Line(won ? "The realm is yours" : "The conquest is over", 24, won ? MatchEndPanel.VictoryColor : MatchEndPanel.DefeatColor);
        Line(won ? $"The {run.Faction.Name} took the Ashen Throne in {run.Fought} battles, with {run.Banners} banner{(run.Banners == 1 ? "" : "s")} still flying."
                 : $"Every banner is lost. The {run.Faction.Name} took {run.TakenRegions.Count} of {_content.Regions.Count} regions in {run.Fought} battles.", 15);
        Action("conquest_new", "Begin a new conquest", Hud.AccentColour, () =>
        {
            ConquestBook.Abandon();
            _picked = null;
            Refresh();
        });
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
                Refresh();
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
        Line(r.Description, 14);
        foreach (var rival in r.Rivals)
            Line($"Held by the {rival.Faction.Name} ({rival.Level.ToString().ToLowerInvariant()})" + (rival.Leader != null ? $", led by {rival.Leader.Name}" : ""), 13, dim: true);
        if (run.TakenRegions.Count > 0) Line($"The realm rallies: its rivals start with {ConquestSystem.RallyGoods * run.TakenRegions.Count} more food, wood, stone and gold each.", 12, dim: true);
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
        if (run.Boons.Count == 0) Line("None yet: take a region to choose one.", 13, dim: true);
        foreach (var b in run.Boons) Line($"• {b.Name}: {b.Text}", 12);
        Line("Honour guard", 16, Gold);
        if (run.Guard.Count == 0) Line($"Your heroes and up to {ConquestRun.GuardSize} of your best veterans who live through a battle march on into the next.", 12, dim: true);
        foreach (var g in run.Guard)
        {
            if (!_content.TryGetUnit(g.Unit, out var def)) continue;
            string what = def.Hero ? $"hero, level {HeroSystem.LevelFor(g.Renown)}" : CombatSystem.RankNames[CombatSystem.RankFor(g.Valor)];
            Line($"• {def.Name} ({what})", 12);
        }
        if (run.State == ConquestState.Marching)
        {
            var abandon = Action("conquest_abandon", "Abandon this conquest", Hud.PlainColour, () =>
            {
                ConquestBook.Abandon();
                _picked = null;
                Refresh();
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
            foreach (var c in GetChildren()) c.QueueFree();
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
                    TooltipText = r.Name + (r.Twist.Length > 0 ? "\n" + r.Twist : ""),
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
                    var c = new Color(0.97f, 0.93f, 0.8f);
                    DrawLine(p + new Vector2(-10, -10), p + new Vector2(10, 10), c, 3f, true);
                    DrawLine(p + new Vector2(10, -10), p + new Vector2(-10, 10), c, 3f, true);
                }
                else
                    DrawCircle(p, 6, new Color(0.2f, 0.18f, 0.16f));
                int fs = 15;
                var w = font.GetStringSize(r.Name, HorizontalAlignment.Left, -1, fs).X;
                var tp = p + new Vector2(-w / 2, rad + 20);
                DrawRect(new Rect2(tp + new Vector2(-5, -15), new Vector2(w + 10, 20)), new Color(0.97f, 0.92f, 0.78f, 0.8f));
                DrawString(font, tp, r.Name, HorizontalAlignment.Left, -1, fs, new Color(0.2f, 0.13f, 0.06f));
            }
        }
    }
}
