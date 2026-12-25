using System.Collections.Generic;
using System.Linq;
using Godot;
using Rts.Sim;
using Rts.Sim.Content;
using Rts.Sim.World;

namespace Rts.Game;

/// <summary>
/// Survival's boons and twists on screen (see <see cref="SurvivalSystem"/>): when a wave is beaten, three boon cards across
/// the top of the screen to take one from (gold-framed after a boss wave: the rare ones); the boons
/// held, a row of icons under the top bar with how many of each; and the next wave's twists once you are told of it.
/// Named survival_panel, boon_pick_1 to boon_pick_3, boon_held and wave_twists, for scripted input.
/// </summary>
public partial class SurvivalPanel : CanvasLayer
{
    private const float CardWidth = 300;
    private static readonly Color Rare = new(1f, 0.78f, 0.3f), Twist = new(1f, 0.68f, 0.42f);

    private Simulation _sim = null!;
    private int _player;
    private PanelContainer _offer = null!;
    private Label _offerTitle = null!;
    private HBoxContainer _cards = null!;
    private HBoxContainer _held = null!;
    private Label _twists = null!;
    private string _shownOffer = "", _shownHeld = "", _shownTwists = "";

    public void Init(Simulation sim, int player)
    {
        _sim = sim;
        _player = player;
        Layer = 3;
        var root = new Control { Name = "survival_panel", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // Under the top bar's middle: the next wave's twists, the held boons, and the boons dealt.
        var middle = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        middle.AddThemeConstantOverride("separation", 6);
        middle.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        middle.GrowHorizontal = Control.GrowDirection.Both;
        middle.OffsetTop = 134;
        root.AddChild(middle);
        _twists = Hud.MakeLabel("", 14);
        _twists.Name = "wave_twists";
        _twists.AddThemeColorOverride("font_color", Twist);
        _twists.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0));
        _twists.AddThemeConstantOverride("outline_size", 5);
        _twists.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _twists.HorizontalAlignment = HorizontalAlignment.Center;
        _twists.CustomMinimumSize = new Vector2(760, 0);
        _twists.MouseFilter = Control.MouseFilterEnum.Ignore;
        _twists.Visible = false;
        middle.AddChild(_twists);
        _held = new HBoxContainer { Name = "boon_held", Alignment = BoxContainer.AlignmentMode.Center };
        _held.AddThemeConstantOverride("separation", 3);
        middle.AddChild(_held);
        _offer = new PanelContainer { Name = "boon_offer", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        middle.AddChild(_offer);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        _offer.AddChild(column);
        _offerTitle = Hud.MakeLabel("", 20);
        _offerTitle.ThemeTypeVariation = UiStyle.Heading;
        _offerTitle.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_offerTitle);
        _cards = new HBoxContainer();
        _cards.AddThemeConstantOverride("separation", 10);
        column.AddChild(_cards);
        Refresh();
    }

    public override void _Process(double delta) => Refresh();

    private bool Picking => _sim.Survival == _player && !_sim.Match.Over && _sim.Waves.Offer.Count > 0;

    private void Take(SurvivalBoonDef boon) => _sim.Schedule(_sim.Tick, new PickBoonCommand(_player, boon.Index));

    /// <summary>What it shows now, for scripted checks.</summary>
    public string Describe() =>
        $"boons_offered={(_offer.Visible ? _sim.Waves.Offer.Count : 0)} boons_held={_sim.Waves.Held.Count} twists_shown={(_twists.Text.Length > 0 ? 1 : 0)}";

    private void Refresh()
    {
        var waves = _sim.Waves;
        bool on = _sim.Survival >= 0 && !_sim.Match.Over;
        Visible = on;
        if (!on) return;

        string offer = Picking ? string.Join(",", waves.Offer.Select(b => b.Index)) + ":" + waves.OfferedAfter : "";
        if (offer != _shownOffer)
        {
            _shownOffer = offer;
            BuildOffer();
        }

        string held = string.Join(",", waves.Held.Select(b => b.Index));
        if (held != _shownHeld)
        {
            _shownHeld = held;
            BuildHeld();
        }

        int next = waves.Came + 1;
        var twists = waves.Warned ? waves.TwistsOf(next) : System.Array.Empty<WaveTwistDef>();
        var lines = twists.Select(t => $"{t.Name}. {t.Text}").ToList();
        int hard = waves.Warned ? waves.HardenedOf(next) : 0;
        if (hard > 0)
            lines.Add($"Hardened{(hard > 1 ? $" x{hard}" : "")}. The horde has grown as big as it can: it strikes {hard * SurvivalSystem.HardenEdge}% harder and takes {System.Math.Min(SurvivalSystem.MostGuard, hard * SurvivalSystem.HardenGuard)}% less.");
        string text = lines.Count == 0 ? "" : $"Wave {next}: " + string.Join("  ·  ", lines)
            + (waves.SecondBearing >= 0 ? $" (from the {SurvivalSystem.BearingNames[waves.NextBearing]} and the {SurvivalSystem.BearingNames[waves.SecondBearing]})" : "");
        if (text != _shownTwists)
        {
            _shownTwists = text;
            _twists.Text = text;
            _twists.Visible = text.Length > 0;
        }
    }

    private void BuildOffer()
    {
        foreach (var c in _cards.GetChildren()) c.QueueFree();
        var waves = _sim.Waves;
        _offer.Visible = _shownOffer.Length > 0;
        if (!_offer.Visible) return;
        bool rare = waves.Offer.Any(b => b.Rare);
        _offer.AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, rare ? Rare : new Color(0.75f, 0.62f, 0.4f), alpha: 0.95f, margin: 12));
        _offerTitle.Text = rare ? $"The boss of wave {waves.OfferedAfter} falls: take a rare boon" : $"Wave {waves.OfferedAfter} beaten: take a boon for the rest of the run";
        _offerTitle.AddThemeColorOverride("font_color", rare ? Rare : new Color(0.95f, 0.9f, 0.78f));
        for (int k = 0; k < waves.Offer.Count; k++)
        {
            var boon = waves.Offer[k];
            int have = waves.HeldOf(boon);
            var card = Hud.MakeButton($"{boon.Name}{(have > 0 ? $"  (held {have})" : "")}\n{boon.Text}");
            card.Name = $"boon_pick_{k + 1}";
            card.ToggleMode = false;
            card.CustomMinimumSize = new Vector2(CardWidth, 92);
            card.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            card.Alignment = HorizontalAlignment.Left;
            card.VerticalIconAlignment = VerticalAlignment.Top;
            if (boon.Icon.Length > 0 && UiIcons.Has(boon.Icon)) card.Icon = UiIcons.Get(boon.Icon);
            card.ExpandIcon = false;
            card.TooltipText = $"{boon.Name}: {boon.Text}\nIt lasts the rest of the run; boons of a kind add up.";
            Hud.Frame(card, boon.Rare ? Rare.Darkened(0.35f) : Hud.PlainColour);
            card.Pressed += () => Take(boon);
            _cards.AddChild(card);
        }
    }

    private void BuildHeld()
    {
        foreach (var c in _held.GetChildren()) c.QueueFree();
        var counts = new List<(SurvivalBoonDef Boon, int N)>();
        foreach (var b in _sim.Waves.Held)
        {
            int at = counts.FindIndex(e => e.Boon == b);
            if (at >= 0) counts[at] = (b, counts[at].N + 1);
            else counts.Add((b, 1));
        }
        foreach (var (b, n) in counts)
        {
            var chip = Hud.MakeButton(n > 1 ? $"x{n}" : "");
            chip.ToggleMode = false;
            chip.FocusMode = Control.FocusModeEnum.None;
            if (b.Icon.Length > 0 && UiIcons.Has(b.Icon)) chip.Icon = UiIcons.Get(b.Icon);
            chip.TooltipText = $"{b.Name}{(n > 1 ? $" (x{n})" : "")}: {b.Text}";
            Hud.Frame(chip, b.Rare ? Rare.Darkened(0.4f) : Hud.PlainColour);
            _held.AddChild(chip);
        }
    }
}
