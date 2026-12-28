using System;
using System.Text;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The bounty board (see BountySystem in the core): a button under the top bar while any bounty is up ("Wanted: dragon
/// 412 gold, +2 more"), its tooltip the whole board, each click looking at the next wanted monster where it was last seen;
/// and the banner that flies when a bounty is claimed, big and gold when it is yours ("BOUNTY CLAIMED! +412 gold"),
/// small when a rival takes it. Named bounty_button and bounty_banner for scripted input.
/// </summary>
public partial class BountyBoard : Node
{
    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private int _next, _claims, _lastPosted = -1;
    private double _bannerAge = 99;
    private bool _bannerMine;

    public Button Button { get; private set; } = null!;
    public Label Banner { get; private set; } = null!;
    private Label _bannerSub = null!;
    public VBoxContainer BannerBox { get; private set; } = null!;

    /// <summary>How long the claim banner stays up (seconds), and how long it takes to fade at the end.</summary>
    private const double BannerTime = 4.5, BannerFade = 1.2;

    private static readonly Color Gold = new(1f, 0.82f, 0.25f);

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        _claims = sim.Bounties.Claims.Count;
        Button = Hud.MakeButton("");
        Button.Name = "bounty_button";
        Button.ToggleMode = false;
        Button.Visible = false;
        Button.Icon = UiIcons.Get("gold");
        Hud.Frame(Button, new Color(0.55f, 0.40f, 0.06f));
        Button.Pressed += LookAtNext;

        BannerBox = new VBoxContainer { Name = "bounty_banner_box", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        BannerBox.AddThemeConstantOverride("separation", 2);
        Banner = Hud.MakeLabel("", 46);
        Banner.Name = "bounty_banner";
        Banner.HorizontalAlignment = HorizontalAlignment.Center;
        Banner.ThemeTypeVariation = UiStyle.Heading;
        Banner.AddThemeColorOverride("font_color", Gold);
        Banner.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.09f, 0.02f));
        Banner.AddThemeConstantOverride("outline_size", 12);
        BannerBox.AddChild(Banner);
        _bannerSub = Hud.MakeLabel("", 22);
        _bannerSub.HorizontalAlignment = HorizontalAlignment.Center;
        _bannerSub.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.82f));
        _bannerSub.AddThemeColorOverride("font_outline_color", new Color(0.1f, 0.06f, 0.02f));
        _bannerSub.AddThemeConstantOverride("outline_size", 8);
        BannerBox.AddChild(_bannerSub);
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Lower(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    private string NameOf(int def) => Lower(_sim.Content.Units[def].Name);

    /// <summary>A wanted monster's name on the board: a nemesis by its own ("Gorrath the Arrow-Scarred, stone giant").</summary>
    private string WantedName(Bounty b) =>
        _sim.Nemeses.Of(b.Target) is { } n ? $"{Rts.Sim.Units.NemesisSystem.NameOf(n)}, {NameOf(b.Def)}" : NameOf(b.Def);

    private string Faction(int player) => (uint)player < Simulation.WildPlayer ? _sim.Economy.Player(player).Faction.Name : "free folk";

    /// <summary>Looks at the next bounty's monster: where it is if you see it, else where it was last seen.</summary>
    private void LookAtNext()
    {
        var posted = _sim.Bounties.Posted;
        if (posted.Count == 0) return;
        var b = posted[_next++ % posted.Count];
        int i = _sim.Units.IndexOf(b.Target);
        if (i >= 0 && _sim.Vision.SeesUnit(PlayerControl.LocalPlayer, i))
            _control.LookAt(_sim.Units.X[i].FloorToInt(), _sim.Units.Y[i], _sim.Units.Z[i].FloorToInt());
        else _control.LookAt(b.X, b.Y, b.Z);
    }

    /// <summary>Every frame: the button's text and board, and the claim banner.</summary>
    public void Refresh(double delta)
    {
        var posted = _sim.Bounties.Posted;
        Button.Visible = posted.Count > 0 && !_sim.Match.Over;
        if (Button.Visible)
        {
            Bounty top = posted[0];
            foreach (var b in posted)
                if (b.Gold > top.Gold) top = b;
            Button.Text = $"Wanted: {WantedName(top)} {top.Gold} gold" + (posted.Count > 1 ? $", +{posted.Count - 1} more" : "");
            var board = new StringBuilder("The bounty board: whoever kills a wanted monster takes its gold, into their storage nearest the kill. ");
            board.Append("A bounty grows with the harm its monster does. Armies set to Hunt the bounties go after those they can beat.\n");
            foreach (var b in posted)
            {
                long ago = Math.Max(0, (_sim.Tick - b.Seen) / Simulation.TicksPerSecond);
                board.Append($"\n  {Capital(WantedName(b))}: {b.Gold} gold" + (b.Rank > 0 ? $" (a nemesis, rank {b.Rank})" : "") +
                             (b.Kills > 0 ? $", has killed {b.Kills}" : "") + $" (last seen {ago / 60}:{ago % 60:00} ago)");
            }
            board.Append("\n\nClick to look at the next wanted monster.");
            Button.TooltipText = board.ToString();
            // A fresh posting makes the button glow for a moment.
            if (_sim.Bounties.PostedCount != _lastPosted)
            {
                _lastPosted = _sim.Bounties.PostedCount;
                Button.Modulate = new Color(1.6f, 1.35f, 0.7f);
            }
        }
        Button.Modulate = Button.Modulate.Lerp(Colors.White, (float)Math.Min(1, delta * 1.5));

        var claims = _sim.Bounties.Claims;
        if (claims.Count > _claims)
        {
            var c = claims[^1];
            _claims = claims.Count;
            _bannerAge = 0;
            _bannerMine = c.Player == PlayerControl.LocalPlayer;
            Banner.Text = _bannerMine ? $"BOUNTY CLAIMED!  +{c.Gold} gold" : $"{Faction(c.Player)} claim a bounty";
            _bannerSub.Text = _bannerMine
                ? $"Your soldiers brought down the {NameOf(c.Def)}"
                : $"The {NameOf(c.Def)} has fallen to them: {c.Gold} gold";
            Banner.AddThemeFontSizeOverride("font_size", _bannerMine ? 46 : 26);
            Banner.AddThemeColorOverride("font_color", _bannerMine ? Gold : new Color(0.92f, 0.86f, 0.74f));
        }
        _bannerAge += delta;
        BannerBox.Visible = _bannerAge < BannerTime;
        if (!BannerBox.Visible) return;
        // It pops in a little too big and settles, gleams, then fades out at the end.
        float pop = _bannerAge < 0.35 ? 1.35f - 0.35f * (float)(_bannerAge / 0.35) : 1f;
        BannerBox.PivotOffset = BannerBox.Size / 2;
        BannerBox.Scale = new Vector2(pop, pop);
        float fade = (float)Math.Clamp((BannerTime - _bannerAge) / BannerFade, 0, 1);
        float gleam = _bannerMine ? 1f + 0.25f * Mathf.Sin((float)_bannerAge * 9f) * (float)Math.Max(0, 1 - _bannerAge / 2) : 1f;
        BannerBox.Modulate = new Color(gleam, gleam, gleam, fade);
    }

    /// <summary>For scripted tests.</summary>
    public string Describe() =>
        $"bounties={_sim.Bounties.Posted.Count} bounty_top={(_sim.Bounties.Posted.Count > 0 ? _sim.Bounties.Posted[0].Gold : 0)} " +
        $"bounties_claimed={_sim.Bounties.Claims.Count} bounty_banner={(BannerBox.Visible ? 1 : 0)}";
}
