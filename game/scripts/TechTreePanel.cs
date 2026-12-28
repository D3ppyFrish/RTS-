using System;
using System.Collections.Generic;
using System.Text;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.Economy;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The tech tree screen (K): the local player's techs (shared ones and their faction's) in columns by
/// how many techs lead up to them, with a line from each tech to the techs it opens up. Researched techs
/// are green, the one being researched shows its progress, techs that can be started now are bright, and
/// the rest are dim. Clicking one researches it at the town hall; Shift+click, or a click on one that cannot start
/// now, adds it to the research queue with the techs it needs first, and right-click takes a queued one out (issue
/// #431). Queued techs show their place in the queue. Each tech's button is named
/// <c>tech_ID</c> so scripted input can click it.
/// </summary>
public partial class TechTreePanel : PanelContainer
{
    public const float ButtonWidth = 206, ButtonHeight = 54, ColumnGap = 54, RowGap = 12;

    private enum State { Researched, Researching, Available, Queued, Unaffordable, Locked }

    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private TechLines _lines = null!;
    private Label _status = null!;
    private readonly List<(TechDef Tech, Button Button)> _buttons = new();
    private readonly Dictionary<State, StyleBox> _styles = new();
    private readonly Dictionary<State, StyleBox> _hover = new();
    private StyleBox _picked = null!, _pickedHover = null!;

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        AddThemeStyleboxOverride("panel", UiStyle.Panel(0.97f, 18));
        MakeStyles();

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 14);
        column.AddChild(header);
        var faction = _sim.Economy.Faction(PlayerControl.LocalPlayer);
        var title = MakeLabel($"Techs: {faction.Name}", 24);
        title.ThemeTypeVariation = UiStyle.Heading;
        header.AddChild(title);
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _status = MakeLabel("", 15);
        _status.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        header.AddChild(_status);
        var close = new Button { Text = "Close  [K]", FocusMode = FocusModeEnum.None, Name = "techs_close" };
        close.Pressed += _control.ToggleTechTree;
        header.AddChild(close);

        _lines = new TechLines { MouseFilter = MouseFilterEnum.Pass };
        column.AddChild(_lines);
        LayOut(faction);

        var hint = MakeLabel("Click a tech to research it. Shift+click, or click one that cannot start yet, to queue it with what it needs; right-click to unqueue. Lines lead to what each opens up.", 13);
        hint.ThemeTypeVariation = UiStyle.Dim;
        column.AddChild(hint);
        Refresh();
    }

    /// <summary>Places a button per tech: a column per depth, each tech in the row nearest the average of its prerequisites' rows.</summary>
    private void LayOut(FactionDef faction)
    {
        var techs = new List<TechDef>();
        int maxDepth = 0;
        foreach (var t in _sim.Content.Techs)
        {
            if (t.Faction != null && t.Faction != faction) continue;
            techs.Add(t);
            maxDepth = Math.Max(maxDepth, t.Depth);
        }
        var rowOf = new Dictionary<TechDef, int>();
        int rows = 0;
        for (int d = 0; d <= maxDepth; d++)
        {
            var col = techs.FindAll(t => t.Depth == d);
            var wanted = new Dictionary<TechDef, float>();
            foreach (var t in col)
            {
                float sum = 0;
                int n = 0;
                foreach (var r in t.Requires)
                    if (rowOf.TryGetValue(r, out int row)) { sum += row; n++; }
                wanted[t] = n > 0 ? sum / n : 0;
            }
            if (d > 0) col.Sort((a, b) => wanted[a] != wanted[b] ? wanted[a].CompareTo(wanted[b]) : a.Index.CompareTo(b.Index));
            var taken = new HashSet<int>();
            int next = 0;
            foreach (var t in col)
            {
                int row = d == 0 ? next++ : NearestFree(taken, (int)Math.Round(wanted[t]));
                taken.Add(row);
                rowOf[t] = row;
                rows = Math.Max(rows, row + 1);
            }
        }
        foreach (var t in techs)
        {
            var tech = t;
            var b = new Button
            {
                Name = "tech_" + t.Id,
                FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
                Position = new Vector2(t.Depth * (ButtonWidth + ColumnGap), rowOf[t] * (ButtonHeight + RowGap)),
                Size = new Vector2(ButtonWidth, ButtonHeight),
                ClipText = true,
            };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Icon = UiIcons.Get(t.Icon.Length > 0 ? t.Icon : t.Id);
            bool shift = false;
            b.GuiInput += e =>
            {
                if (e is not InputEventMouseButton { Pressed: true } mb) return;
                if (mb.ButtonIndex == MouseButton.Left) shift = mb.ShiftPressed;
                else if (mb.ButtonIndex == MouseButton.Right && _sim.Economy.QueuePlace(PlayerControl.LocalPlayer, tech) > 0)
                {
                    _control.Unqueue(tech);
                    b.AcceptEvent();
                }
            };
            b.Pressed += () => _control.Research(tech, shift);
            _lines.AddChild(b);
            _buttons.Add((t, b));
        }
        _lines.Sim = _sim;
        _lines.Buttons = _buttons;
        _lines.CustomMinimumSize = new Vector2((maxDepth + 1) * (ButtonWidth + ColumnGap) - ColumnGap, rows * (ButtonHeight + RowGap) - RowGap);
    }

    private static int NearestFree(HashSet<int> taken, int row)
    {
        for (int k = 0; ; k++)
        {
            if (!taken.Contains(row + k)) return row + k;
            if (row - k >= 0 && !taken.Contains(row - k)) return row - k;
        }
    }

    /// <summary>Updates every button's text, colour and whether it can be clicked.</summary>
    public void Refresh()
    {
        var econ = _sim.Economy;
        int player = PlayerControl.LocalPlayer;
        var current = econ.Researching(player);
        _status.Text = current != null
            ? $"Researching {current.Name}: {100L * econ.ResearchTicks(player) / current.ResearchTicks}%"
            : econ.TownHall(player) == null ? "You need a town hall to research" : "Nothing being researched";
        var queue = econ.ResearchQueue(player);
        if (queue.Count > 0) _status.Text += $"   Next: {queue[0].Name}{QueueWaitText(econ.QueueWait(player), queue[0])}" + (queue.Count > 1 ? $" (+{queue.Count - 1} more)" : "");
        var picked = _control.PickedTech;
        if (picked != null && current == null && queue.Count == 0 && !econ.HasTech(player, picked)) _status.Text += $"   Recommended: {picked.Name}";
        bool roomInQueue = queue.Count < EconomySystem.MaxResearchQueue;
        foreach (var (tech, button) in _buttons)
        {
            var can = econ.CanResearch(player, tech);
            int place = econ.QueuePlace(player, tech);
            var state = econ.HasTech(player, tech) ? State.Researched
                : tech == current ? State.Researching
                : place > 0 ? State.Queued
                : can == ResearchResult.Ok ? State.Available
                : can is ResearchResult.CannotAfford or ResearchResult.Busy or ResearchResult.NoTownHall ? State.Unaffordable
                : State.Locked;
            string second = state switch
            {
                State.Researched => "Researched",
                State.Researching => $"Researching {100L * econ.ResearchTicks(player) / tech.ResearchTicks}%",
                State.Queued => $"Queued {place} of {queue.Count}",
                _ when can == ResearchResult.NotDiscovered => DiscoveryText(tech.Discovery),
                _ => $"{Hud.CostText(tech.Cost, tech.Honour)}   {tech.ResearchTicks / Simulation.TicksPerSecond} s",
            };
            bool pick = tech == picked && state is State.Available or State.Unaffordable;
            button.Text = pick ? $"{tech.Name}: recommended\n{second}" : $"{tech.Name}\n{second}";
            // A tech that cannot start now can still be queued, with what it needs, while it fits in the queue.
            int path = state is State.Unaffordable or State.Locked ? econ.QueuePath(player, tech).Count : 0;
            button.Disabled = !(state is State.Available or State.Queued || (path > 0 && queue.Count + path <= EconomySystem.MaxResearchQueue));
            if (state == State.Locked && !button.Disabled) state = State.Unaffordable; // queueable: not dimmed
            // The tech a research alert recommended is framed in gold until it is started (issue #329).
            foreach (var slot in new[] { "normal", "disabled", "pressed", "focus" }) button.AddThemeStyleboxOverride(slot, pick ? _picked : _styles[state]);
            button.AddThemeStyleboxOverride("hover", pick ? _pickedHover : _hover[state]);
            var text = state == State.Locked ? UiStyle.Current.DimText with { A = 0.75f } : UiStyle.Current.Text;
            button.AddThemeColorOverride("font_color", text);
            button.AddThemeColorOverride("font_disabled_color", text);
            button.AddThemeColorOverride("font_hover_color", Colors.White);
            button.AddThemeColorOverride("font_pressed_color", Colors.White);
            button.SelfModulate = state == State.Locked ? new Color(1, 1, 1, 0.8f) : Colors.White;
            button.TooltipText = Tooltip(tech, can);
        }
        _lines.QueueRedraw();
    }

    private string Tooltip(TechDef tech, ResearchResult can)
    {
        var text = new StringBuilder(tech.Description);
        foreach (var e in tech.Effects) text.Append('\n').Append(EffectText(e));
        var unlocks = _sim.Content.UnlockedBy(tech);
        foreach (var t in _sim.Content.LeadsTo(tech))
            if (t.Faction == null || t.Faction == _sim.Economy.Faction(PlayerControl.LocalPlayer)) unlocks.Add(t.Name);
        if (unlocks.Count > 0) text.Append("\nOpens up: ").Append(string.Join(", ", unlocks));
        if (tech.Requires.Count > 0)
        {
            var needs = new List<string>();
            foreach (var r in tech.Requires) needs.Add(r.Name);
            text.Append("\nNeeds: ").Append(string.Join(", ", needs));
        }
        string? why = can switch
        {
            _ when _sim.Economy.QueuePlace(PlayerControl.LocalPlayer, tech) > 0 => "Queued: right-click to take it out of the queue.",
            ResearchResult.Busy => "Another tech is being researched: click to queue it.",
            ResearchResult.NoTownHall => "You need a finished town hall.",
            ResearchResult.CannotAfford => "Not enough goods: click to queue it, and it starts once you have them.",
            ResearchResult.NeedsTechs => "Click to queue it after the techs it needs.",
            ResearchResult.NotDiscovered => $"A discovery: {DiscoveryText(tech.Discovery)} to research it.",
            _ => null,
        };
        if (why != null) text.Append('\n').Append(why);
        return text.ToString();
    }

    /// <summary>What the first queued tech waits on, as a few words after its name ("" if nothing).</summary>
    private string QueueWaitText(ResearchResult wait, TechDef next)
    {
        switch (wait)
        {
            case ResearchResult.NoTownHall: return ", waiting for a town hall";
            case ResearchResult.CannotAfford:
                var short_ = new List<string>();
                foreach (var c in next.Cost)
                {
                    int have = _sim.Economy.Stock(PlayerControl.LocalPlayer, c.Good);
                    if (have < c.Amount) short_.Add($"{c.Amount - have} {Goods.Name(c.Good).ToLowerInvariant()}");
                }
                return short_.Count > 0 ? $", waiting for {string.Join(", ", short_)}" : ", waiting for goods";
            default: return "";
        }
    }

    /// <summary>One line saying what an effect does.</summary>
    public static string EffectText(TechEffect e) => e.Type switch
    {
        TechEffectType.Housing => e.Percent > 0 ? $"Each {e.Building?.Name.ToLowerInvariant()} houses {e.Percent}% more" : $"Each {e.Building?.Name.ToLowerInvariant()} houses {e.Amount} more",
        TechEffectType.UnitHp => e.Percent > 0 ? $"{Who(e)} have {e.Percent}% more hit points" : $"{Who(e)} have {e.Amount} more hit points",
        TechEffectType.Roads => $"Roads can be laid ({KeyBindings.Text("road")})",
        TechEffectType.ForcedMarch => "Push your soldiers on a forced march: faster for a while, then winded",
        TechEffectType.Salvage => "Workers take down your own buildings for half their cost back",
        TechEffectType.FieldRepairs => "Workers mend your catapults and rams in the field (right-click)",
        TechEffectType.Reveal => e.Reveal switch
        {
            MapFeature.Ruins => "Shows every old ruin on the map",
            MapFeature.Lairs => "Shows every monster lair on the map",
            _ => "Shows every city-state town on the map",
        },
        TechEffectType.SpareWorkers => "Wild monsters leave your workers alone",
        TechEffectType.CutWebs => "Your units are never caught in webs",
        TechEffectType.BindWounds => $"Your units bind their own wounds {e.Ticks / Simulation.TicksPerSecond} seconds out of the fight",
        TechEffectType.FaerieFire => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' shots outline the struck in faerie fire for {e.Ticks / Simulation.TicksPerSecond} seconds: it cannot hide, and you see it through the fog",
        TechEffectType.Entangle => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' hits root the struck to the spot for {e.Ticks * 10 / Simulation.TicksPerSecond / 10m:0.#} seconds, once every {e.Wait / Simulation.TicksPerSecond} seconds at most",
        TechEffectType.Stagger => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' blows stagger the struck for {e.Ticks * 10 / Simulation.TicksPerSecond / 10m:0.#} seconds, once every {e.Wait / Simulation.TicksPerSecond} seconds at most",
        TechEffectType.RingDance => $"Enemies within {e.Radius} blocks of your finished fairy rings are caught in the dance and walk at {e.Percent}% pace",
        TechEffectType.WillOWisp => $"By night, your {(e.Unit?.Name.ToLowerInvariant() ?? "unit")}s' shots on enemies strike {e.Percent}% harder",
        TechEffectType.HuntQuarry => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' blows on enemies at {e.Amount}% of their hit points or less strike {e.Percent}% harder",
        TechEffectType.Mischief => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' blows on enemies fighting someone else strike {e.Percent}% harder",
        TechEffectType.FarShot => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' shots on enemies {e.Radius} or more blocks away strike {e.Percent}% harder",
        TechEffectType.Brace => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s that have not moved for {e.Ticks * 10 / Simulation.TicksPerSecond / 10m:0.#} seconds shoot {e.Percent}% harder",
        TechEffectType.Acid => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")}s' shots splash acid: hits on the struck deal {e.Percent}% more for {e.Ticks / Simulation.TicksPerSecond} seconds",
        TechEffectType.Veterans => $"Your trained units that can evolve start with {e.Amount} experience",
        TechEffectType.Moonlight => $"By night, your units under the open sky heal {e.Percent}% of their hit points a second, even in a fight",
        TechEffectType.DeathRoll => $"Your units' blows in the water strike {e.Percent}% harder on enemies in the water who are not amphibious",
        TechEffectType.ShedTail => $"A blow that would kill one of your brood takes only its tail: it darts off at {e.Percent}% pace for {e.Ticks / Simulation.TicksPerSecond}s, and the tail grows back in {e.Wait / Simulation.TicksPerSecond}s",
        TechEffectType.Numbing => $"Enemies your units poison walk at {e.Percent}% of their pace while the poison lasts",
        TechEffectType.LowWater => $"Shots on your amphibious units standing in the water deal {e.Percent}% less",
        TechEffectType.SunWarmed => $"Your cold-blooded units out in the daylight (not chilled) strike {e.Percent}% harder",
        TechEffectType.HewnStone => $"Every hit on your buildings deals {e.Percent}% less",
        TechEffectType.TunnelFight => $"Your units fighting underground (rock over their heads) strike {e.Percent}% harder",
        TechEffectType.ShadowDance => $"Blows and shots on your shinobi, kunoichi and master ninja out of the daylight miss {e.Percent}% of the time",
        TechEffectType.Watchers => $"Your units hiding see {e.Percent}% further",
        TechEffectType.LickWounds => $"Your units hiding heal {e.Percent}% of their hit points a second, at once",
        TechEffectType.CombinedArms => $"Your fighting units with yours of {e.Amount} other kinds within {e.Radius} blocks strike {e.Percent}% harder",
        TechEffectType.CaveIn => $"{Who(e)} can bring down the roof of a tunnel or cave on whoever is under it",
        TechEffectType.Vengeance => $"When a unit of yours falls, yours within {e.Radius} blocks strike {e.Percent}% harder for {e.Ticks / Simulation.TicksPerSecond} seconds",
        TechEffectType.Horde => $"Your units with at least {e.Amount} of yours within {e.Radius} blocks strike {e.Percent}% harder",
        TechEffectType.LoneBlade => $"Your units with none of yours within {e.Radius} blocks strike {e.Percent}% harder",
        TechEffectType.NightRun => $"Your units out of the daylight (night, underground, the wilds, the dark) move {e.Percent}% faster",
        TechEffectType.AcidBlood => $"Your fighters that die in a fight burst: enemies within {e.Radius} columns take {e.Percent}% more from every hit for {e.Ticks / Simulation.TicksPerSecond} seconds",
        TechEffectType.Terror => $"Your units bursting up out of the ground cost every enemy within {e.Radius} columns {e.Amount} morale, up to {e.Most} at once",
        TechEffectType.Teeming => $"Every batch your units hatch in has {e.Amount} more in it, for the same cost and wait",
        TechEffectType.Larder => $"Your units that die in a fight give back {e.Percent}% of the food they cost, into your nearest storehouse",
        TechEffectType.Bloodlust => $"Your units that kill an enemy move {e.Percent}% faster for {e.Ticks / Simulation.TicksPerSecond} seconds",
        TechEffectType.Feast => $"Your units that kill an enemy get back {e.Percent}% of their hit points at once",
        TechEffectType.Plunder => $"An enemy building your units knock down gives you {e.Percent}% of what it cost",
        TechEffectType.Tithe => $"Every enemy your units kill pays you a tithe of {e.Amount} mana",
        TechEffectType.GiantSlayer => $"Your units' hits on enemies of {e.Amount} hit points or more deal {e.Percent}% more",
        TechEffectType.ThickHides => $"Shots on your units deal {e.Percent}% less",
        TechEffectType.Gnaw => $"Your units' blows close up at enemy buildings land {e.Percent}% harder",
        TechEffectType.Torpor => $"Your units sluggish in the cold take {e.Percent}% less from every hit",
        TechEffectType.Swim => $"Your amphibious units in the water move {e.Percent}% faster",
        TechEffectType.RunDown => $"Your units' hits on routing enemies deal {e.Percent}% more",
        TechEffectType.Trophies => $"Enemies your units kill cost their friends near them {e.Percent}% more morale",
        TechEffectType.BloodRage => $"Your units at {e.Amount}% of their hit points or less strike {e.Percent}% harder",
        TechEffectType.CampFollowers => $"Your units out of the fight within {e.Radius} blocks of one of your carts heal as at home",
        TechEffectType.Heirs => $"When one of your units dies, {e.Percent}% of its experience passes to the nearest of your units within {e.Radius} blocks that can still evolve",
        TechEffectType.Glory => $"When one of your units kills an enemy unit, each other unit of yours within {e.Radius} blocks that can still evolve earns {e.Amount} experience",
        TechEffectType.Mentors => $"Your units that can evolve earn {e.Percent}% more experience within {e.Radius} blocks of one of your evolved units",
        TechEffectType.Stubborn => $"Your units with {e.Amount} others of yours within {e.Radius} blocks do not break",
        TechEffectType.BloodScent => $"Bleeding enemies within {e.Radius} blocks of your units in the water are seen through the fog, and your units lying in wait go after them",
        TechEffectType.Trails => $"Your units walking where another of yours went in the last {(e.Ticks + Simulation.TicksPerSecond - 1) / Simulation.TicksPerSecond} seconds move {e.Percent}% faster",
        TechEffectType.Stride => $"Your units within {e.Radius} blocks of a tree trunk move {e.Percent}% faster",
        TechEffectType.Starsight => "Your units see and aim at night as by day",
        TechEffectType.ReturnToWood => "A unit of yours that falls in the open leaves a full-grown tree where it lay",
        TechEffectType.Hearth => $"Your units within {e.Radius} blocks of one of your town halls or houses take {e.Percent}% less from every hit",
        TechEffectType.Heartwood => $"Your units within {e.Radius} blocks of a tree trunk heal {e.Percent}% of their hit points a second, even in a fight",
        TechEffectType.Barkskin => $"Your units within {e.Radius} blocks of a tree trunk take {e.Percent}% less from every hit",
        TechEffectType.Veil => $"Your units standing still within {e.Radius} blocks of a tree trunk are hidden",
        TechEffectType.CutRoads => $"Your {(e.Unit?.Name.ToLowerInvariant() ?? "units")} can tear up roads into stone rubble",
        _ => e.Type.ToString(),
    };

    /// <summary>What the player has to do to make the discovery: "Search an old ruin".</summary>
    public static string DiscoveryText(Discovery d) => d switch
    {
        Discovery.Ruin => "Search an old ruin",
        Discovery.Lair => "Clear a monster lair",
        Discovery.Town => "Take a city-state town",
        Discovery.Giant => "Beat a stone giant in a mountain pass",
        Discovery.Deeps => "Set foot in the deep caves",
        Discovery.Crystal => "Dig a block of crystal",
        Discovery.Gargoyles => "Clear a gargoyle roost",
        _ => "",
    };

    private static string Who(TechEffect e)
    {
        if (e.Unit != null) return e.Unit.Name + "s";
        if (e.Role is not { } role) return e.Fighters ? "All fighting units" : "All units";
        string name = ContentLoader.SnakeName(role).Replace('_', ' ');
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>A box per state in the current look: green when researched, gold while researching, the highlight when it can be.</summary>
    private void MakeStyles()
    {
        var look = UiStyle.Current;
        void Add(State s, Color fill, Color frame, bool sunken = false)
        {
            _styles[s] = UiStyle.Box(fill, frame, sunken, 1f, 10, 6);
            _hover[s] = UiStyle.Box(fill.Lightened(0.12f), frame.Lightened(0.25f), sunken, 1f, 10, 6);
        }
        Add(State.Researched, look.ButtonFill.Lerp(new Color(0.2f, 0.5f, 0.24f), 0.65f), new Color(0.42f, 0.78f, 0.45f), sunken: true);
        Add(State.Researching, look.ButtonFill.Lerp(new Color(0.55f, 0.42f, 0.1f), 0.65f), new Color(0.95f, 0.75f, 0.3f));
        Add(State.Available, look.ButtonFill, look.Highlight);
        Add(State.Queued, look.ButtonFill.Lerp(new Color(0.18f, 0.32f, 0.6f), 0.6f), new Color(0.5f, 0.68f, 1f)); // the research queue: blue
        Add(State.Unaffordable, look.ButtonFill.Darkened(0.15f), look.Frame);
        Add(State.Locked, look.Fill.Darkened(0.3f), look.Frame.Darkened(0.35f));
        var gold = new Color(1f, 0.82f, 0.3f);
        var warm = look.ButtonFill.Lerp(new Color(0.72f, 0.5f, 0.08f), 0.75f);
        _picked = UiStyle.Box(warm, gold, false, 1f, 10, 6);
        _pickedHover = UiStyle.Box(warm.Lightened(0.12f), gold.Lightened(0.25f), false, 1f, 10, 6);
        foreach (var box in new[] { _picked, _pickedHover })
            if (box is StyleBoxFlat flat) flat.SetBorderWidthAll(4);
    }

    private static Label MakeLabel(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }
}

/// <summary>Holds the tech tree's buttons and draws the lines between them, under the buttons.</summary>
public partial class TechLines : Control
{
    public Simulation Sim = null!;
    public List<(TechDef Tech, Button Button)> Buttons = new();

    public override void _Draw()
    {
        var at = new Dictionary<TechDef, Button>();
        foreach (var (t, b) in Buttons) at[t] = b;
        var done = new Color(0.42f, 0.78f, 0.45f, 0.95f);
        var open = UiStyle.Current.DimText with { A = 0.6f };
        foreach (var (t, b) in Buttons)
        foreach (var r in t.Requires)
        {
            if (!at.TryGetValue(r, out var from)) continue;
            var a = from.Position + new Vector2(TechTreePanel.ButtonWidth, TechTreePanel.ButtonHeight / 2);
            var z = b.Position + new Vector2(0, TechTreePanel.ButtonHeight / 2);
            // Each tech's lines turn at their own distance into the gap, so lines from different techs never share a stretch.
            int row = Mathf.RoundToInt(from.Position.Y / (TechTreePanel.ButtonHeight + TechTreePanel.RowGap));
            float mid = z.X - TechTreePanel.ColumnGap + 12 + row % 3 * 15;
            var color = Sim.Economy.HasTech(PlayerControl.LocalPlayer, r) ? done : open;
            DrawPolyline(new[] { a, new Vector2(mid, a.Y), new Vector2(mid, z.Y), z }, color, 2f, antialiased: true);
        }
    }
}
